# =====================================================================
#  R1 실측용 PC 「실행 전 상태」 사전 점검 — 읽기 전용 (2026-12-03)
#  근거 = 작업지시서 docs/운영기록/20261203작2_R1실측PC_실행전상태_실측지시문.md · DC-677 · DC-678
#  볼 자리 출처 = installer/HitPan-Universal.iss · installer/scripts/{FirewallRules,AntivirusExceptions,InstallWatchdog}.ps1
#
#  [사용법]
#   관리자 PowerShell 에서:
#     powershell -NoProfile -ExecutionPolicy Bypass -File <이 파일> -OutDir <증거 폴더> -Label <실측PC|대조군> -Measurer <실측자>
#
#  🔴 이 스크립트는 읽기만 한다 — 설치 · 삭제 · 중지 · 시작 · 설정 변경 0 (헌법 #29 · #39).
#     쓰는 곳은 -OutDir 폴더 안 파일 세 개(00_요약.md · raw_probe.txt · SHA256SUMS.txt)뿐이다.
#  🔴 자격증명을 읽지 않는다 — 서비스 실행 경로(ImagePath · PathName) · 프로세스 명령줄 · *.conf · registry.json 내용 ·
#     cloudflared 설정은 읽지도 적지도 않는다(관리형 터널 실행형 `tunnel run --token` 이 서비스 실행 경로에 들어 있다).
#     *.conf 는 있음 · 크기 · 수정 시각만, registry.json 은 tenants 개수만 적는다.
#  🔴 판정하지 않는다 — 칸 값은 「없음 / 있음: 무엇 / 확인 불가: 사유」 셋뿐이다. 「깨끗함」 · 「통과」 같은 말을 쓰지 않는다.
#  사용자 이름 · 컴퓨터 이름 · 사용자 폴더는 <USER> · <PC> · <USERPROFILE> 로 바꿔 적는다.
#  PowerShell 5.1 호환 · 한글이 들어 있으므로 UTF-8 BOM 으로 저장한다.
# =====================================================================
param(
    [Parameter(Mandatory = $true)][string]$OutDir,
    [string]$Label = '실측PC',
    [string]$Measurer = '(적지 않음)'
)

# 'Stop' 로 두지 않는다 — 한 칸이 실패해도 뒤 칸은 계속 돈다(실패 칸은 「확인 불가」로 남는다).
$ErrorActionPreference = 'Continue'
$ProgressPreference = 'SilentlyContinue'

$startedKst = [System.TimeZoneInfo]::ConvertTimeBySystemTimeZoneId([DateTime]::UtcNow, 'Korea Standard Time').ToString('yyyy-MM-dd HH:mm:ss')
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

# ---------- 가림 ----------
$maskPairs = New-Object System.Collections.Generic.List[object]
if ($env:USERPROFILE) { $maskPairs.Add(@($env:USERPROFILE, '<USERPROFILE>')) }
if ($env:COMPUTERNAME) { $maskPairs.Add(@($env:COMPUTERNAME, '<PC>')) }
if ($env:USERNAME -and $env:USERNAME.Length -ge 2) { $maskPairs.Add(@($env:USERNAME, '<USER>')) }

function Hide-Id([string]$s) {
    if ($null -eq $s) { return '' }
    foreach ($p in $maskPairs) {
        $s = [regex]::Replace($s, [regex]::Escape([string]$p[0]), [string]$p[1], [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
    }
    return $s
}

# ---------- 칸 기록 ----------
$Rows = New-Object System.Collections.Generic.List[object]
$Raw = New-Object System.Collections.Generic.List[string]

function Add-Row([string]$Sec, [string]$Id, [string]$Item, [string]$State, [string]$Detail, [string]$How) {
    $Rows.Add([pscustomobject]@{ Sec = $Sec; Id = $Id; Item = $Item; State = $State; Detail = (Hide-Id $Detail); How = $How })
    $Raw.Add(("[{0}] {1} | {2} | {3} | 명령: {4}" -f $Id, $Item, $State, (Hide-Id $Detail), $How))
}

# $Block 은 찾은 것(문자열)만 내보낸다. 하나라도 나오면 「있음」, 오류 없이 0 이면 「없음」, 예외면 「확인 불가」.
function Invoke-Probe {
    param([string]$Sec, [string]$Id, [string]$Item, [string]$How, [scriptblock]$Block, [switch]$NeedsAdmin)
    if ($NeedsAdmin -and -not $isAdmin) {
        Add-Row $Sec $Id $Item '확인 불가' '관리자 아님 — 이 자리는 관리자 셸에서만 온전히 보인다(비관리자는 오류 없이 빼먹는다)' $How
        return
    }
    try {
        $found = @(& $Block | Where-Object { $null -ne $_ -and "$_" -ne '' } | ForEach-Object { "$_" })
        # C(환경) 칸은 흔적이 아니라 값이다 — 「있음」 대신 「값」으로 적는다
        if ($found.Count -gt 0) { Add-Row $Sec $Id $Item $(if ($Sec -eq 'C') { '값' } else { '있음' }) ($found -join ' ; ') $How }
        else { Add-Row $Sec $Id $Item '없음' '' $How }
    } catch {
        Add-Row $Sec $Id $Item '확인 불가' ('오류: ' + $_.Exception.Message) $How
    }
}

function Get-FileFact([string]$p) {
    # 내용은 읽지 않는다 — 경로 · 크기 · 수정 시각만
    $f = Get-Item -LiteralPath $p -Force -ErrorAction Stop
    if ($f.PSIsContainer) { return ('{0} (폴더 · 수정 {1:yyyy-MM-dd HH:mm})' -f $f.FullName, $f.LastWriteTime) }
    return ('{0} ({1} B · 수정 {2:yyyy-MM-dd HH:mm})' -f $f.FullName, $f.Length, $f.LastWriteTime)
}

$appDirs = @('C:\Program Files\HitPan', 'C:\Program Files (x86)\HitPan')
$uninstRoots = @(
    'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall',
    'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall',
    'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall'
)
$appIdKey = '{F4E2A1D0-7BC8-4F31-9E5A-6D8C4B1E2F36}_is1'   # HitPan-Universal.iss:77 AppId
$ports = @(3306, 5234, 5257, 5357, 5457, 5557, 5657)          # iss:236-237 슬롯 1~5 · FirewallRules.ps1:38-48

# ================= A. 설치기가 걸음을 건너뛰는 조건 (설치기 판정식 그대로) =================
$S = 'A'
Invoke-Probe $S 'A1' 'NeedsMariaDB — 있으면 MariaDB 설치를 건너뜀(iss:269-275 판정 · :2057 msiexec 게이트 · :115 파일)' 'Test-Path 세 경로' {
    foreach ($p in @('C:\Program Files\MariaDB 11.4\bin\mysql.exe', 'C:\Program Files\MariaDB 10.11\bin\mysql.exe', 'C:\Program Files\MySQL\MySQL Server 8.4\bin\mysql.exe')) {
        if (Test-Path -LiteralPath $p) { $p }
    }
}
Invoke-Probe $S 'A2' 'NeedsDotNet — 있으면 .NET Hosting 설치를 건너뜀(iss:252-259 · sharedhost 키는 있기만 해도 건너뜀)' 'Get-ItemProperty · Test-Path (64비트 보기 · iss:101 x64 모드)' {
    $fx = 'HKLM:\SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.AspNetCore.App'
    if (Test-Path -LiteralPath $fx) {
        $v = Get-ItemProperty -LiteralPath $fx -ErrorAction Stop
        if ($v.PSObject.Properties.Name -contains '8.0.0') { 'sharedfx\Microsoft.AspNetCore.App 값 8.0.0 있음' }
    }
    if (Test-Path -LiteralPath 'HKLM:\SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedhost') { 'sharedhost 키 있음' }
}
Invoke-Probe $S 'A3' 'NeedsVCRedist — 있으면 VC++ 설치를 건너뜀(iss:261-267 · Installed=1)' 'Get-ItemProperty Installed' {
    $k = 'HKLM:\SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64'
    if (Test-Path -LiteralPath $k) {
        $v = Get-ItemProperty -LiteralPath $k -ErrorAction Stop
        if ($v.Installed -eq 1) { ('VC\Runtimes\x64 Installed=1 · Version={0}' -f $v.Version) }
    }
}
Invoke-Probe $S 'A4' 'IsPreviouslyInstalled — 있으면 재설치 분기(iss:1790-1794 · db.conf/hitpan-keys.conf · 내용 안 읽음)' 'Test-Path · Get-Item(크기 · 시각만)' {
    $dirs = New-Object System.Collections.Generic.List[string]
    foreach ($d in $appDirs) { $dirs.Add($d) }
    foreach ($r in $uninstRoots) {
        $k = Join-Path $r $appIdKey
        if (Test-Path -LiteralPath $k) {
            $loc = (Get-ItemProperty -LiteralPath $k -ErrorAction Stop).InstallLocation
            if ($loc) { $dirs.Add($loc.TrimEnd('\')) }
        }
    }
    foreach ($d in ($dirs | Select-Object -Unique)) {
        foreach ($n in @('db.conf', 'hitpan-keys.conf', 'bootstrap.conf')) {
            $p = Join-Path $d $n
            if (Test-Path -LiteralPath $p) { Get-FileFact $p }
        }
    }
}
Invoke-Probe $S 'A5' 'registry.json — tenants 가 슬롯(포트)을 바꿈(iss:479-526 · :568 · 개수만 적음)' 'Test-Path · ConvertFrom-Json(개수만)' {
    $p = 'C:\ProgramData\HitPan\registry.json'
    if (Test-Path -LiteralPath $p) {
        $fact = Get-FileFact $p
        $n = '세지 못함'
        try { $j = Get-Content -LiteralPath $p -Raw -ErrorAction Stop | ConvertFrom-Json; $n = @($j.tenants).Count } catch { $n = '세지 못함(형식 오류)' }
        ('{0} · tenants {1} 개' -f $fact, $n)
    }
}
Invoke-Probe $S 'A6' '이전 설치 기록 — Uninstall AppId 키(iss:77 · UsePreviousAppDir iss:98)' 'Test-Path · Get-ItemProperty(DisplayName · DisplayVersion · InstallLocation)' {
    foreach ($r in $uninstRoots) {
        $k = Join-Path $r $appIdKey
        if (Test-Path -LiteralPath $k) {
            $v = Get-ItemProperty -LiteralPath $k -ErrorAction Stop
            ('{0} → {1} · DisplayVersion v{2} · 자리 {3}' -f $k, $v.DisplayName, $v.DisplayVersion, $v.InstallLocation)
        }
    }
}

# ================= B. 흔적 =================
$S = 'B'
Invoke-Probe $S 'B1' '폴더 · 바로 가기' 'Test-Path · Get-ChildItem(이름만)' {
    foreach ($p in ($appDirs + @('C:\ProgramData\HitPan', 'C:\Program Files\MySQL', "$env:USERPROFILE\.cloudflared",
                'C:\Users\Public\Desktop\HitPan ERP.lnk', 'C:\ProgramData\Microsoft\Windows\Start Menu\Programs\HitPan ERP'))) {
        if (Test-Path -LiteralPath $p) { Get-FileFact $p }
    }
    if (Test-Path -LiteralPath 'C:\Program Files') {
        Get-ChildItem -LiteralPath 'C:\Program Files' -Directory -Filter 'MariaDB*' -ErrorAction Stop | ForEach-Object { Get-FileFact $_.FullName }
    }
}
Invoke-Probe $S 'B1s' '워치독(LocalSystem) 자리 — systemprofile 아래 .cloudflared · AppData\Local\HitPan(WS28C · UpdateOrchestrator.cs:86-88)' 'Test-Path(관리자)' -NeedsAdmin {
    foreach ($p in @('C:\Windows\System32\config\systemprofile\.cloudflared', 'C:\Windows\System32\config\systemprofile\AppData\Local\HitPan')) {
        if (Test-Path -LiteralPath $p) { Get-FileFact $p }
    }
}
Invoke-Probe $S 'B2' '서비스 — 이름에 HitPan · MariaDB · MySQL · cloudflared (이름 · 상태 · 시작 유형만)' 'Get-Service' {
    Get-Service -ErrorAction Stop | Where-Object { $_.Name -match 'HitPan|MariaDB|MySQL|cloudflared' -or $_.DisplayName -match 'HitPan|MariaDB|MySQL|cloudflared' } |
        ForEach-Object { '{0} ({1} · {2})' -f $_.Name, $_.Status, $_.StartType }
}
Invoke-Probe $S 'B3' '예약 작업 — 이름에 HitPan (설치기는 /RU SYSTEM 으로 만든다 · iss:2990 등)' 'Get-ScheduledTask(관리자)' -NeedsAdmin {
    Get-ScheduledTask -ErrorAction Stop | Where-Object { $_.TaskName -like '*HitPan*' } |
        ForEach-Object { '{0}{1} ({2})' -f $_.TaskPath, $_.TaskName, $_.State }
}
Invoke-Probe $S 'B4' '방화벽 규칙 — 표시 이름에 HitPan (FirewallRules.ps1:35-48)' 'Get-NetFirewallRule' {
    Get-NetFirewallRule -ErrorAction Stop | Where-Object { $_.DisplayName -like '*HitPan*' } |
        ForEach-Object { '{0} ({1} · {2})' -f $_.DisplayName, $_.Direction, $_.Enabled }
}
Invoke-Probe $S 'B4p' '방화벽 규칙 — 포트로 찾기(UDP 7844 · UDP 443 · TCP 3306 · 5234 · 5257 ~ 5657)' 'Get-NetFirewallPortFilter → Get-NetFirewallRule(관리자)' -NeedsAdmin {
    $tcp = $ports | ForEach-Object { "$_" }
    Get-NetFirewallPortFilter -ErrorAction Stop | Where-Object {
        $lp = @($_.LocalPort | ForEach-Object { "$_" }); $rp = @($_.RemotePort | ForEach-Object { "$_" })
        (($_.Protocol -eq 'UDP') -and (($lp + $rp) | Where-Object { $_ -eq '7844' -or $_ -eq '443' })) -or
        (($_.Protocol -eq 'TCP') -and ($lp | Where-Object { $tcp -contains $_ }))
    } | ForEach-Object {
        $r = $_ | Get-NetFirewallRule -ErrorAction Stop
        '{0} ({1} · {2} · {3} 로컬 {4} 원격 {5})' -f $r.DisplayName, $r.Direction, $r.Enabled, $_.Protocol, ($_.LocalPort -join ','), ($_.RemotePort -join ',')
    }
}
Invoke-Probe $S 'B5' '레지스트리 키(있음만 · 값은 읽지 않음) — Services\cloudflared · EventLog 원본 HitPanSetup · HitPanWatchdog · Cloudflared' 'Test-Path' {
    foreach ($k in @('HKLM:\SYSTEM\CurrentControlSet\Services\cloudflared',
                     'HKLM:\SYSTEM\CurrentControlSet\Services\EventLog\Application\HitPanSetup',
                     'HKLM:\SYSTEM\CurrentControlSet\Services\EventLog\Application\HitPanWatchdog',
                     'HKLM:\SYSTEM\CurrentControlSet\Services\EventLog\Application\Cloudflared')) {
        if (Test-Path -LiteralPath $k) { $k }
    }
}
Invoke-Probe $S 'B5u' '「프로그램 추가/제거」 목록 — HitPan · MariaDB · MySQL · cloudflared (64 · 32 · 사용자)' 'Get-ItemProperty Uninstall\*(DisplayName · DisplayVersion)' {
    foreach ($r in $uninstRoots) {
        if (Test-Path -LiteralPath $r) {
            # 판 번호 앞에 v 를 붙인다 — 네 마디 판 번호(예 11.4.10.0)가 푸시 점검의 IP 모양에 걸리지 않게
            Get-ItemProperty -Path (Join-Path $r '*') -ErrorAction SilentlyContinue |
                Where-Object { $_.DisplayName -match 'HitPan|MariaDB|MySQL|cloudflared' } |
                ForEach-Object { '{0} v{1} ({2})' -f $_.DisplayName, $_.DisplayVersion, ($r -replace '^HK(LM|CU):\\SOFTWARE\\', '') }
        }
    }
}
Invoke-Probe $S 'B5x' '참고 — HKLM:\SOFTWARE\HitPan (설치기는 이 키를 쓰지 않는다 · 근거 없음 · 참고로만)' 'Test-Path' {
    if (Test-Path -LiteralPath 'HKLM:\SOFTWARE\HitPan') { 'HKLM:\SOFTWARE\HitPan' }
}
Invoke-Probe $S 'B6d' '백신 예외 — Defender ExclusionPath · ExclusionProcess 중 HitPan · cloudflared · mysqld · MariaDB (AntivirusExceptions.ps1:38-42)' 'Get-MpPreference(관리자)' -NeedsAdmin {
    $m = Get-MpPreference -ErrorAction Stop
    $all = @($m.ExclusionPath) + @($m.ExclusionProcess)
    if (($all | Where-Object { "$_" -like 'N/A*' }).Count -gt 0) { throw '예외 목록이 N/A 로 나왔다(권한 부족)' }
    $all | Where-Object { "$_" -match 'HitPan|cloudflared|mysqld|MariaDB' }
}
Invoke-Probe $S 'B6k' '백신 예외 — V3 Lite · 알약 · 네이버 백신 Exclusions 키의 HitPan 값 (AntivirusExceptions.ps1:50-81 · 값 내용은 안 적음)' 'Get-ItemProperty(이름만)' {
    foreach ($k in @('HKLM:\SOFTWARE\AhnLab\V3Lite\Exclusions', 'HKLM:\SOFTWARE\ESTsoft\ALYac\Exclusions', 'HKLM:\SOFTWARE\NAVER\Vaccine\Exclusions')) {
        if (Test-Path -LiteralPath $k) {
            $v = Get-ItemProperty -LiteralPath $k -ErrorAction Stop
            if ($v.PSObject.Properties.Name -contains 'HitPan') { "$k\HitPan" }
        }
    }
}
Invoke-Probe $S 'B7' "듣는 TCP 포트 — $($ports -join ' · ') (웹 서버 web-server.ps1 은 http.sys 로 들어 System(pid 4) 로 잡힐 수 있다 · 🔴 5357 은 Windows 장치 검색(WSD)이 기본으로 System(pid 4) 로 듣는 포트라 그것만으로는 히트판 흔적이 아닐 수 있다 — 판정은 검증팀)" 'Get-NetTCPConnection -State Listen · Get-Process(이름만)' {
    Get-NetTCPConnection -State Listen -ErrorAction Stop | Where-Object { $ports -contains [int]$_.LocalPort } | ForEach-Object {
        $pn = (Get-Process -Id $_.OwningProcess -ErrorAction SilentlyContinue).ProcessName
        # 주소 값은 적지 않는다(공개 증거에 IP 모양을 남기지 않음 · CTO 전결판정 ① 축 ③) — 갈래만 적는다
        $a = "$($_.LocalAddress)"
        $kind = if ($a -eq '0.0.0.0' -or $a -eq '::') { '모든 주소' } elseif ($a -eq '127.0.0.1' -or $a -eq '::1') { '루프백' } else { '그 밖 주소' }
        '{0}({1}) ← {2}(pid {3})' -f $_.LocalPort, $kind, $pn, $_.OwningProcess
    } | Select-Object -Unique
}
Invoke-Probe $S 'B8' '프로세스 — HitPan* · mysqld · mariadbd · cloudflared (이름 · pid 만)' 'Get-Process' {
    Get-Process -ErrorAction Stop | Where-Object { $_.ProcessName -match '^(HitPan|mysqld$|mariadbd$|cloudflared$)' } |
        ForEach-Object { '{0}(pid {1})' -f $_.ProcessName, $_.Id }
}

# ================= C. 환경 (흔적이 아니라 「고객 PC 와 다른 점」) =================
$S = 'C'
Invoke-Probe $S 'E1' 'Windows · CPU · 메모리 · C: 남은 양' 'Get-CimInstance Win32_OperatingSystem · Win32_Processor · Win32_LogicalDisk' {
    $os = Get-CimInstance Win32_OperatingSystem -ErrorAction Stop
    $cpu = (Get-CimInstance Win32_Processor -ErrorAction Stop | Select-Object -First 1).Name
    $c = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='C:'" -ErrorAction Stop
    '{0} · {1} · 빌드 {2} · {3}' -f $os.Caption, $os.Version, $os.BuildNumber, $os.OSArchitecture
    'CPU {0}' -f $cpu.Trim()
    '메모리 {0:N1} GB' -f ($os.TotalVisibleMemorySize / 1MB)
    'C: 남은 {0:N1} GB / 전체 {1:N1} GB' -f ($c.FreeSpace / 1GB), ($c.Size / 1GB)
}
Invoke-Probe $S 'E2' 'Defender 상태 · 보안 센터에 등록된 백신' 'Get-MpComputerStatus · root/SecurityCenter2 AntiVirusProduct' {
    try {
        $s = Get-MpComputerStatus -ErrorAction Stop
        'Defender 서비스 {0} · 백신 {1} · 실시간 보호 {2}' -f $s.AMServiceEnabled, $s.AntivirusEnabled, $s.RealTimeProtectionEnabled
    } catch { 'Defender 상태 못 읽음: ' + $_.Exception.Message }
    Get-CimInstance -Namespace root/SecurityCenter2 -ClassName AntiVirusProduct -ErrorAction Stop | ForEach-Object { '보안 센터 백신: ' + $_.displayName }
}
Add-Row $S 'E2e' 'EDR 설치 여부' '확인 불가' '보안 센터에 안 잡히는 EDR 은 이 스크립트로 알 수 없다 — 대표 확인 몫' '(없음)'
Invoke-Probe $S 'E3' '런타임 · 도구 — dotnet 런타임 · SDK · Node · git · Claude Code · VC++ 재배포 목록' 'dotnet --list-runtimes/--list-sdks · node/git/claude --version · Uninstall 목록' {
    if (Get-Command dotnet -ErrorAction SilentlyContinue) {
        $rt = @(& dotnet --list-runtimes 2>$null); 'dotnet 런타임 ' + $(if ($rt.Count) { $rt -join ' | ' } else { '없음' })
        $sd = @(& dotnet --list-sdks 2>$null);     'dotnet SDK ' + $(if ($sd.Count) { $sd -join ' | ' } else { '없음' })
    } else { 'dotnet 명령 없음' }
    foreach ($t in @('node', 'git', 'claude')) {
        if (Get-Command $t -ErrorAction SilentlyContinue) { '{0} {1}' -f $t, ((& $t --version 2>$null) -join ' ') } else { "$t 명령 없음" }
    }
    foreach ($r in $uninstRoots) {
        if (Test-Path -LiteralPath $r) {
            Get-ItemProperty -Path (Join-Path $r '*') -ErrorAction SilentlyContinue |
                Where-Object { $_.DisplayName -like 'Microsoft Visual C++*Redistributable*' } |
                ForEach-Object { 'VC++ ' + $_.DisplayName + ' v' + $_.DisplayVersion }
        }
    }
}
Invoke-Probe $S 'E4' '레포 자리 · HEAD(판정용 아님 · 기록만)' 'git rev-parse' {
    $top = (& git -C $PSScriptRoot rev-parse --show-toplevel 2>$null)
    if ($top) {
        '레포 {0}' -f $top
        'HEAD {0} · 가지 {1}' -f (& git -C $PSScriptRoot rev-parse HEAD 2>$null), (& git -C $PSScriptRoot rev-parse --abbrev-ref HEAD 2>$null)
    }
}
Invoke-Probe $S 'E5' '인터넷 — landing.hitpan.kr TCP 443 연결 한 번(운영 접속 1회 · 데이터 송수신 없음 · ICMP 안 보냄)' 'System.Net.Sockets.TcpClient 5초' {
    $c = New-Object System.Net.Sockets.TcpClient
    try {
        $ok = $c.ConnectAsync('landing.hitpan.kr', 443).Wait(5000)
        if ($ok -and $c.Connected) { '연결 됨' } else { '연결 안 됨(5초)' }
    } catch { '연결 안 됨: ' + $_.Exception.InnerException.Message } finally { $c.Close() }
}

# ================= 쓰기 — OutDir 안 파일 세 개뿐 =================
[void][System.IO.Directory]::CreateDirectory($OutDir)
# 스크립트 지문 = 줄끝 CR(0x0D)을 뺀 내용의 SHA256 — git 줄끝 변환(autocrlf)이 PC 마다 달라도 같은 판이면 같은 값이 나온다
$scriptBytes = [System.IO.File]::ReadAllBytes($PSCommandPath)
$scriptNorm = New-Object System.Collections.Generic.List[byte]($scriptBytes.Length)
foreach ($b in $scriptBytes) { if ($b -ne 13) { $scriptNorm.Add($b) } }
$sha = [System.Security.Cryptography.SHA256]::Create()
$scriptHash = (($sha.ComputeHash($scriptNorm.ToArray()) | ForEach-Object { $_.ToString('x2') }) -join '')
$trace = @($Rows | Where-Object { $_.Sec -eq 'B' -and $_.State -eq '있음' }).Count
$skip = @($Rows | Where-Object { $_.Sec -eq 'A' -and $_.State -eq '있음' }).Count
$unk = @($Rows | Where-Object { $_.State -eq '확인 불가' }).Count

$md = New-Object System.Collections.Generic.List[string]
$md.Add("# 실행 전 상태 — $Label")
$md.Add('')
$md.Add("- 시각(KST) = $startedKst · 실측자 = $Measurer · 관리자 셸 = $isAdmin · PowerShell = $($PSVersionTable.PSVersion)")
$md.Add("- 스크립트 = scripts/readonly/20261203_r1_preinstall_state.ps1 · 지문 SHA256(줄끝 CR 뺀 내용) = $scriptHash")
$md.Add('- A 「있음」 = 설치기가 그 걸음을 건너뛴다는 뜻(A1 MariaDB · A2 .NET · A3 VC++ · A4 재설치 분기 · A5 슬롯 · A6 이전 설치 자리)')
$md.Add("- 🔴 흔적(B 있음) $trace 건 · 설치기 건너뛰기 조건 걸림(A 있음) $skip 건 · 확인 불가 $unk 건 — 판정 아님(판정 = 검증팀)")
$md.Add('')
foreach ($sec in @(@('A', '설치기가 걸음을 건너뛰는 조건'), @('B', '흔적'), @('C', '환경 — 고객 컴퓨터와 다른 점'))) {   # 「PC」 낱말을 쓰지 않는다 — 사용자 이름이 pc 면 가림 점검에 헛걸린다(R2-P1-2)
    $md.Add("## $($sec[0]). $($sec[1])")
    $md.Add('')
    $md.Add('| 칸 | 자리 | 값 | 무엇 / 사유 |')
    $md.Add('|---|---|---|---|')
    foreach ($r in ($Rows | Where-Object { $_.Sec -eq $sec[0] })) {
        $d = ($r.Detail -replace '\|', '/' -replace "`r?`n", ' ')
        $md.Add("| $($r.Id) | $($r.Item -replace '\|', '/') | $($r.State) | $d |")
    }
    $md.Add('')
}

$sumPath = Join-Path $OutDir '00_요약.md'
$rawPath = Join-Path $OutDir 'raw_probe.txt'
$rawText = @("시각(KST) $startedKst · $Label · 관리자 $isAdmin · 스크립트 지문 SHA256(줄끝 CR 뺀 내용) $scriptHash", '') + $Raw
[System.IO.File]::WriteAllLines($rawPath, [string[]]$rawText, (New-Object System.Text.UTF8Encoding($true)))

# 가림 점검 — 자격증명 모양 · 사용자/컴퓨터 이름이 증거 파일에 남았나(남았으면 커밋 · 푸시하지 않는다)
# 2026-12-04 개정(검증팀 재검토 2 R2-P1-2): 자리표 <USER> · <PC> · <USERPROFILE> 을 지운 뒤 센다 ·
#   ASCII 이름은 낱말 경계로만(이름이 user · pc 같은 흔한 낱말이어도 「Users」 · 「실측PC」 에 헛걸리지 않게) · 비 ASCII 이름은 경계 없이
#   — 푸시 점검(20261203_r1_evidence_push_scan.ps1)과 같은 판정식
$pat = New-Object System.Collections.Generic.List[string]
foreach ($x in @('--token', 'eyJ', 'PASSWORD', 'TUNNEL_TOKEN', 'TunnelToken')) { $pat.Add([regex]::Escape($x)) }
foreach ($x in @($env:USERNAME, $env:COMPUTERNAME)) {
    if ($x -and $x.Length -ge 2) {
        if ($x -match '^[\x00-\x7F]+$') { $pat.Add('(?<![\p{L}\p{N}_])' + [regex]::Escape($x) + '(?![\p{L}\p{N}_])') } else { $pat.Add([regex]::Escape($x)) }
    }
}
$rx = '(?i)(' + ($pat -join '|') + ')'
$hits = @(($md + $rawText) | Where-Object { ($_ -replace '<(USER|PC|USERPROFILE)>', '') -match $rx }).Count
$md.Add('## 가림 점검')
$md.Add('')
$md.Add("- 자격증명 모양 5종(스크립트 안 목록) · 사용자 이름 · 컴퓨터 이름이 걸린 줄 = **$hits** 줄 (0 이 아니면 커밋 · 푸시하지 않는다 · 이 줄은 낱말을 적지 않아 다시 걸리지 않는다)")
[System.IO.File]::WriteAllLines($sumPath, [string[]]$md, (New-Object System.Text.UTF8Encoding($true)))

$sums = foreach ($p in @($sumPath, $rawPath)) { '{0}  {1}' -f (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLower(), (Split-Path $p -Leaf) }
[System.IO.File]::WriteAllLines((Join-Path $OutDir 'SHA256SUMS.txt'), [string[]]$sums, (New-Object System.Text.UTF8Encoding($false)))

Write-Output ("OK label={0} admin={1} trace={2} skip={3} unknown={4} maskhits={5}" -f $Label, $isAdmin, $trace, $skip, $unk, $hits)
if ($hits -gt 0) { exit 2 }
exit 0
