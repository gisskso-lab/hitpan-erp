# u16_measure.ps1 - 작4 고치기 전 빨강 실측 : L3-1 -> L3-3 -> (C1 9 줄 다시) -> L4-2 -> L4-1 (실측 PC , u15 시험 백오피스 127.0.0.1 만)
# 근거 = 실측계획 docs/검증/선행/20261223_작4_고치기전빨강_실측계획_실측팀.md 4절 (입력 , 실행 전 상태 , 관찰 지점 , 증거 파일 꼴) , 3절 C1 C4 , 7절 P1 ~ P8
# 하는 일 : 앞 점검 (자기 sha , js sha , 범위 , 시험 앱 살아 있음) -> node + Playwright 로 A 마당 (L3-1 , L3-3) -> C1 9 줄 -> 시험 DB 행 수 (읽기만)
#           -> B 마당 (L4-2 , L4-1 삭제 누름) -> 시험 DB 행 수 , API / 웹 로그 줄 수 -> 시험별 증거 폴더 (00_입력 ~ 06_시각 , 03_원본) -> 세션 놓기 확인
# 안 하는 것 : 판정 글자 , 비밀번호 , 쿠키 값 , 머리 값 , 응답 본문 통째 출력 , 운영 주소 접속 , 3306 접속 , 시험 DB 쓰기 (화면 삭제 누름 말고) ,
#              시험 DB , API , 웹 끄기 (폐기 = u15e_v2) , 서비스 , 레지스트리 , 방화벽 , 시스템 / 사용자 환경 변수 , exit
# 쓰는 곳 : Root\ev 아래 (증거 , 작업 폴더) + Root 아래 새 브라우저 프로필 폴더 (끝에 지움 , -KeepProfile 이면 남김)
# 방화벽 허용 창이 뜨면 : 누르지 말고 그대로 두고 회신 (#29)
param(
    [string]$Root = 'C:\R1\u15',
    [string]$MariaBin = 'C:\Program Files\MariaDB 11.4\bin',
    [int]$DbPort = 3317,
    [string]$DbName = 'hitpan_bo_u15',
    [int]$ApiPort = 5258,
    [int]$WebPort = 5171,
    [string]$NodeExe = 'C:\R1\tools\node-v26.14.0-win-x64\node.exe',
    [string]$PwDir = 'C:\R1\pwr1\scripts\playwright-r1\node_modules\playwright',
    [string]$SecretFile = '',
    [string]$JsFile = '',
    [string]$ExpectSelfSha = '',
    [string]$ExpectJsSha = '',
    [string]$TargetSha = '355837e90ecad72aca83ec68d50a646422c9f3e4',
    [int]$PhaseTimeoutSec = 300,
    [switch]$Headless,
    [switch]$KeepProfile,
    [switch]$MockMode
)
$ErrorActionPreference = 'Continue'
$uwErrCount = 0
$uwHalt = $false
$uwHaltReasons = @()
$uwInv = [Globalization.CultureInfo]::InvariantCulture
$uwUtf8 = New-Object System.Text.UTF8Encoding($false)
$uwHide = @($env:USERNAME, (Split-Path -Leaf $env:USERPROFILE), $env:COMPUTERNAME) | Where-Object { $_ } | Sort-Object -Unique
if (-not $SecretFile) { $SecretFile = Join-Path $env:LOCALAPPDATA 'R1_u15_secret\u15_accounts.txt' }
if (-not $JsFile) { $JsFile = Join-Path (Split-Path -Parent $PSCommandPath) 'u16_bo.js' }

function Write-UwErr {
    param([string]$ErrKey, $ErrRec)
    $uwMsg = ''
    try { $uwMsg = [string]$ErrRec.Exception.GetType().Name } catch { $uwMsg = 'type-unreadable' }
    Write-Output ('ERR ' + $ErrKey + '=' + $uwMsg)
    $script:uwErrCount++
}
function Set-UwHalt {
    param([string]$Reason)
    $script:uwHalt = $true
    $script:uwHaltReasons += $Reason
    Write-Output ('HALT=yes reason=' + $Reason)
}
function Get-UwSha {
    param([string]$FilePath)
    (Get-FileHash -LiteralPath $FilePath -Algorithm SHA256).Hash.ToLowerInvariant()
}
function Get-UwTimes {
    $uwT = [DateTime]::UtcNow
    return ($uwT.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", $uwInv) + ' / ' + $uwT.AddHours(9).ToString("yyyy-MM-dd'T'HH:mm:ss'+09:00'", $uwInv))
}
function Hide-UwText {
    param([string]$Text)
    $uwS = [string]$Text
    foreach ($uwH in $script:uwHide) { if ($uwH) { $uwS = $uwS.Replace([string]$uwH, '<U>') } }
    $uwS = $uwS.Replace('a15a0000-0000-4000-8000-000000000001', '<ACT01>').Replace('a15a0000-0000-4000-8000-000000000002', '<TRL01>')
    $uwS = [regex]::Replace($uwS, '[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+', '<email>')
    $uwS = [regex]::Replace($uwS, 'eyJ[A-Za-z0-9_.-]{10,}', '<jwt>')
    $uwS = [regex]::Replace($uwS, '[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}', '<uuid>')
    return $uwS
}
function Write-UwFile {
    param([string]$FilePath, [string[]]$Lines)
    [IO.File]::WriteAllText($FilePath, ((@($Lines) -join "`n") + "`n"), $script:uwUtf8)
}
function Read-UwLines {
    param([string]$LogPath)
    if (-not (Test-Path -LiteralPath $LogPath -PathType Leaf)) { return @() }
    $uwFs = [IO.File]::Open($LogPath, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
    $uwTxt = ''
    try {
        $uwSr = New-Object System.IO.StreamReader($uwFs, $script:uwUtf8)
        $uwTxt = $uwSr.ReadToEnd()
        $uwSr.Dispose()
    } finally { $uwFs.Dispose() }
    $uwArr = $uwTxt.Replace("`r`n", "`n").Split("`n")
    return $uwArr
}
function Invoke-UwSql {
    param([string]$Sql)
    $uwArgs = @('--no-defaults', '--host=127.0.0.1', ('--port=' + $DbPort), '--protocol=TCP', '--user=root', '--skip-ssl-verify-server-cert', '--batch', '--raw', '--skip-column-names', '--default-character-set=utf8mb4', '--connect-timeout=5', ('--database=' + $DbName), ('--execute=' + $Sql))
    $uwOutList = New-Object 'System.Collections.Generic.List[string]'
    $uwErrList = New-Object 'System.Collections.Generic.List[string]'
    & $script:uwClient @uwArgs 2>&1 | ForEach-Object {
        if ($_ -is [System.Management.Automation.ErrorRecord]) { $uwErrList.Add([string]$_) } else { $uwOutList.Add([string]$_) }
    }
    $script:uwSqlExit = $LASTEXITCODE
    $script:uwSqlErrTotal += $uwErrList.Count
    return @($uwOutList.ToArray())
}
function Get-UwRows {
    param([string]$Tag)
    $uwRes = New-Object 'System.Collections.Generic.List[string]'
    $uwLabels = @(
        @{ L = 'ACT01'; T = 'a15a0000-0000-4000-8000-000000000001'; S = 'u15-sig-act01'; N = 'U15 SYNTH ACTIVE 01' },
        @{ L = 'TRL01'; T = 'a15a0000-0000-4000-8000-000000000002'; S = 'u15-sig-trl01'; N = 'U15 SYNTH TRIAL 01' }
    )
    foreach ($uwLb in $uwLabels) {
        $uwQ = "SELECT CONCAT_WS(0x09," +
            "(SELECT COUNT(*) FROM tenants WHERE tenant_id='" + $uwLb.T + "')," +
            "(SELECT IFNULL(MAX(status),'none') FROM tenants WHERE tenant_id='" + $uwLb.T + "')," +
            "(SELECT COUNT(*) FROM tenant_devices WHERE tenant_id='" + $uwLb.T + "')," +
            "(SELECT COUNT(*) FROM tenant_etax_settings WHERE tenant_id='" + $uwLb.T + "')," +
            "(SELECT COUNT(*) FROM tenant_rewards WHERE tenant_id='" + $uwLb.T + "')," +
            "(SELECT COUNT(*) FROM serial_verify_attempts WHERE tenant_id='" + $uwLb.T + "')," +
            "(SELECT COUNT(*) FROM tenant_payments WHERE signup_token='" + $uwLb.S + "')," +
            "(SELECT COUNT(*) FROM landing_signups WHERE company_name='" + $uwLb.N + "'))"
        $uwF = ([string]((Invoke-UwSql $uwQ) | Select-Object -First 1)).Split("`t")
        if ($uwF.Count -ge 8) {
            $uwRes.Add('DB_' + $Tag + '_' + $uwLb.L + ' tenants=' + $uwF[0] + ' status=' + $uwF[1] + ' devices=' + $uwF[2] + ' etax=' + $uwF[3] + ' rewards=' + $uwF[4] + ' serial_attempts=' + $uwF[5] + ' payments=' + $uwF[6] + ' signups=' + $uwF[7] + ' exit=' + $script:uwSqlExit)
        } else { $uwRes.Add('DB_' + $Tag + '_' + $uwLb.L + '=parse_no exit=' + $script:uwSqlExit) }
    }
    $uwT = ([string]((Invoke-UwSql 'SELECT COUNT(*) FROM tenants') | Select-Object -First 1)).Trim()
    $uwRes.Add('DB_' + $Tag + '_tenants_total=' + $uwT + ' exit=' + $script:uwSqlExit)
    return @($uwRes.ToArray())
}
function Invoke-UwNode {
    param([string]$Phase)
    $uwRet = @{ Exit = 'none'; TimedOut = $false; Sec = 0; Started = $false }
    $uwOutDir = Join-Path $script:uwWork $Phase
    $uwHl = '0'
    if ($Headless) { $uwHl = '1' }
    $uwArgList = @(('"' + $script:uwJsFull + '"'), $Phase, ('"' + $uwOutDir + '"'), ('"' + $PwDir + '"'), ('"' + $SecretFile + '"'), ('"http://127.0.0.1:' + $WebPort + '"'), ('"' + $script:uwProfBase + '"'), $uwHl, [string]$PhaseTimeoutSec)
    $uwSw = [Diagnostics.Stopwatch]::StartNew()
    $uwP = Start-Process -FilePath $NodeExe -ArgumentList $uwArgList -WorkingDirectory $script:uwWork -RedirectStandardOutput (Join-Path $script:uwWork ('node_' + $Phase + '_stdout.txt')) -RedirectStandardError (Join-Path $script:uwWork ('node_' + $Phase + '_stderr.txt')) -WindowStyle Minimized -PassThru
    $uwRet.Started = [bool]$uwP
    if ($uwP) {
        $null = $uwP.Handle
        $uwDone = $uwP.WaitForExit(($PhaseTimeoutSec + 60) * 1000)
        if (-not $uwDone) {
            $uwRet.TimedOut = $true
            try { Stop-Process -Id $uwP.Id -Force -ErrorAction Stop } catch { Write-UwErr ('N_' + $Phase + '_stop') $_ }
            Start-Sleep -Seconds 2
        } else { $uwRet.Exit = [string]$uwP.ExitCode }
    }
    $uwRet.Sec = [int]$uwSw.Elapsed.TotalSeconds
    return $uwRet
}

$uwBegin = Get-UwTimes
Write-Output ('U16_begin=' + $uwBegin)

# ---- M0 : 자기 sha , js sha ----
$uwSelf = ''
$uwJsSha = ''
$uwJsFull = ''
try {
    $uwSelf = Get-UwSha $PSCommandPath
    Write-Output ('M0_self_sha256=' + $uwSelf)
    if ($ExpectSelfSha) {
        if ($uwSelf -ceq $ExpectSelfSha.ToLowerInvariant()) { Write-Output 'M0_self_sha_match=yes' } else { Write-Output 'M0_self_sha_match=no'; Set-UwHalt 'self_sha' }
    } else { Write-Output 'M0_self_sha_match=not_given' }
    $uwJsFull = [IO.Path]::GetFullPath($JsFile)
    if (Test-Path -LiteralPath $uwJsFull -PathType Leaf) {
        $uwJsSha = Get-UwSha $uwJsFull
        Write-Output ('M0_js_sha256=' + $uwJsSha)
        if ($ExpectJsSha -and ($uwJsSha -ceq $ExpectJsSha.ToLowerInvariant())) { Write-Output 'M0_js_sha_match=yes' }
        else { Write-Output 'M0_js_sha_match=no_or_not_given'; Set-UwHalt 'js_sha' }
    } else { Write-Output 'M0_js_exists=no'; Set-UwHalt 'js_missing' }
} catch { Write-UwErr 'M0' $_; Set-UwHalt 'self_read' }

# ---- G1 : 범위 (실측 PC = Root 는 C:\R1\u15 만 , 흉내 = TEMP 아래만) , 관리자 셸 ----
$uwFullRoot = ''
try {
    $uwFullRoot = [IO.Path]::GetFullPath($Root).TrimEnd('\')
    if ($MockMode) {
        $uwTempFull = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
        if ($uwFullRoot.StartsWith($uwTempFull + '\', [StringComparison]::Ordinal)) { Write-Output 'G1_root=mock_under_temp' } else { Write-Output 'G1_root=mock_outside_temp'; Set-UwHalt 'root_scope' }
    } else {
        if ($uwFullRoot -ceq 'C:\R1\u15') { Write-Output 'G1_root=C:\R1\u15' } else { Write-Output 'G1_root=other'; Set-UwHalt 'root_scope' }
    }
    $uwAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    Write-Output ('G1_admin_shell=' + $uwAdmin)
    if ($uwAdmin) { Set-UwHalt 'admin_shell' }
} catch { Write-UwErr 'G1' $_; Set-UwHalt 'root_read' }

$uwEv = Join-Path $uwFullRoot 'ev'
$uwWork = Join-Path $uwEv '_u16_work'
$uwStamp = [DateTime]::UtcNow.ToString('yyyyMMddHHmmss', $uwInv)
$uwProfBase = Join-Path $uwFullRoot ('bp_u16_' + $uwStamp)
$uwTests = @(
    @{ Id = 'L3-1'; Df = 'DF-B-003-4'; Ph = 'A'; In = '본사 실측 계정(hq-u15 · super_admin)으로 시험 백오피스 로그인 -> 위 띠 프로필 -> [로그아웃] 누름 -> 보호 주소 /admin/tenants 새 요청 (브라우저 새 프로필)' },
    @{ Id = 'L3-3'; Df = 'DF-B-003-4'; Ph = 'A'; In = '대리점 실측 계정(rs-u15 · reseller_admin)으로 로그인 -> 대리점 화면(ResellerLayout · /reseller/customers)에서 로그아웃 단추 찾기 (DOM 글자 덤프 · 아무것도 누르지 않음)' },
    @{ Id = 'L4-2'; Df = 'DF-B-029-5'; Ph = 'B'; In = '본사 실측 계정 -> 체험(trial) 고객 TRL01 상세 /admin/tenants/<TRL01> -> [삭제] -> 확인 대화 [완전 삭제]' },
    @{ Id = 'L4-1'; Df = 'DF-B-029-5'; Ph = 'B'; In = '같은 로그인 · 활성(active) 고객 ACT01 상세 /admin/tenants/<ACT01> -> [삭제] -> 확인 대화 [완전 삭제]' }
)

# ---- P1 : 도구 · 비밀 파일 있음 (값 읽기 0) ----
$uwNodeVer = 'none'
$uwPwVer = 'none'
$uwClient = $null
if (-not $uwHalt) {
    try {
        if (Test-Path -LiteralPath $NodeExe -PathType Leaf) { $uwNodeVer = [string](& $NodeExe --version 2>$null); Write-Output ('P1_node=yes version=' + $uwNodeVer) } else { Write-Output 'P1_node=no'; Set-UwHalt 'node_missing' }
        $uwPwPkg = Join-Path $PwDir 'package.json'
        if (Test-Path -LiteralPath $uwPwPkg -PathType Leaf) { $uwPwVer = [string]((Get-Content -LiteralPath $uwPwPkg -Raw | ConvertFrom-Json).version); Write-Output ('P1_playwright=yes version=' + $uwPwVer) } else { Write-Output 'P1_playwright=no'; Set-UwHalt 'playwright_missing' }
        Write-Output ('P1_ms_playwright_dir=' + (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'ms-playwright')))
        Write-Output ('P1_node_procs_before=' + @(Get-Process -Name node -ErrorAction SilentlyContinue).Count)
        if (Test-Path -LiteralPath $SecretFile -PathType Leaf) { Write-Output 'P1_secret_file=yes' } else { Write-Output 'P1_secret_file=no'; Set-UwHalt 'secret_missing' }
        foreach ($uwCn in @('mariadb.exe', 'mysql.exe')) { $uwCp = Join-Path $MariaBin $uwCn; if ((-not $uwClient) -and (Test-Path -LiteralPath $uwCp -PathType Leaf)) { $uwClient = $uwCp } }
        if ($uwClient) { Write-Output ('P1_db_client=' + (Split-Path -Leaf $uwClient)) } else { Write-Output 'P1_db_client=none'; Set-UwHalt 'db_client_missing' }
    } catch { Write-UwErr 'P1' $_; Set-UwHalt 'p1' }
}

# ---- P2 : 시험 앱 살아 있음 (pid 파일 · 듣기 주소 · 코드) ----
if (-not $uwHalt) {
    try {
        foreach ($uwAp in @(@{ N = 'api'; P = $ApiPort; U = ('http://127.0.0.1:' + $ApiPort + '/healthz') }, @{ N = 'web'; P = $WebPort; U = ('http://127.0.0.1:' + $WebPort + '/backoffice/login') })) {
            $uwPidFile = Join-Path (Join-Path $uwFullRoot 'run') ($uwAp.N + '.pid')
            $uwAlive = 'no'
            if (Test-Path -LiteralPath $uwPidFile) {
                $uwPidN = 0
                if ([int]::TryParse(([IO.File]::ReadAllText($uwPidFile)).Trim(), [ref]$uwPidN)) { if (Get-Process -Id $uwPidN -ErrorAction SilentlyContinue) { $uwAlive = 'yes' } }
            }
            $uwAddrs = @(Get-NetTCPConnection -State Listen -LocalPort $uwAp.P -ErrorAction SilentlyContinue | ForEach-Object { [string]$_.LocalAddress } | Sort-Object -Unique) -join ','
            $uwCode = 0
            try { $uwR = Invoke-WebRequest -Uri $uwAp.U -UseBasicParsing -TimeoutSec 10 -MaximumRedirection 0 -ErrorAction Stop; $uwCode = [int]$uwR.StatusCode; $uwR = $null }
            catch { $uwResp = $null; try { $uwResp = $_.Exception.Response } catch { $uwResp = $null }; if ($uwResp) { $uwCode = [int]$uwResp.StatusCode } }
            Write-Output ('P2_' + $uwAp.N + ' pid_alive=' + $uwAlive + ' listen=' + $(if ($uwAddrs) { $uwAddrs } else { 'none' }) + ' code=' + $uwCode)
            if ($uwAlive -cne 'yes') { Set-UwHalt ($uwAp.N + '_not_alive') }
            if ($uwCode -ne 200) { Set-UwHalt ($uwAp.N + '_code') }
        }
    } catch { Write-UwErr 'P2' $_; Set-UwHalt 'p2' }
}

# ---- P3 : 증거 폴더 · 작업 폴더 · 프로필이 새것인지 ----
if (-not $uwHalt) {
    try {
        $uwExist = 0
        foreach ($uwTt in $uwTests) { if (Test-Path -LiteralPath (Join-Path $uwEv ($uwTt.Df + '\' + $uwTt.Id + '\1'))) { $uwExist++ } }
        if (Test-Path -LiteralPath $uwWork) { $uwExist++ }
        if (@(Get-ChildItem -LiteralPath $uwFullRoot -Directory -Filter 'bp_u16_*' -ErrorAction SilentlyContinue).Count -gt 0) { $uwExist++ }
        Write-Output ('P3_existing_targets=' + $uwExist)
        if ($uwExist -gt 0) { Set-UwHalt 'evidence_or_profile_exists' }
    } catch { Write-UwErr 'P3' $_; Set-UwHalt 'p3' }
}

# ---- P4 : 실행 전 시험 DB (읽기만) ----
$uwPreA = @()
$uwPreB = @()
$uwPostB = @()
$uwSqlErrTotal = 0
$uwSqlExit = 0
if (-not $uwHalt) {
    try {
        $uwAc = ([string]((Invoke-UwSql "SELECT CONCAT_WS(0x09,(SELECT COUNT(*) FROM platform_admins WHERE is_active=1 AND role='super_admin'),(SELECT COUNT(*) FROM reseller_accounts WHERE is_active=1),(SELECT COUNT(*) FROM tenants))") | Select-Object -First 1)).Split("`t")
        if ($uwAc.Count -ge 3) { $uwPreA += ('DB_preA super_admin_active=' + $uwAc[0] + ' reseller_accounts_active=' + $uwAc[1] + ' tenants_total=' + $uwAc[2] + ' exit=' + $uwSqlExit) } else { $uwPreA += ('DB_preA=parse_no exit=' + $uwSqlExit) }
        foreach ($uwL in $uwPreA) { Write-Output $uwL }
    } catch { Write-UwErr 'P4' $_ }
}

$uwApiLog = Join-Path $uwFullRoot 'log\api_stdout.log'
$uwWebLog = Join-Path $uwFullRoot 'log\web_stdout.log'
$uwNodeA = $null
$uwNodeB = $null
$uwC1 = @()
$uwWebA = @()
$uwApiB = @()
$uwWebB = @()
$uwTimeA = ''
$uwTimeB = ''

# ---- A 마당 : L3-1 , L3-3 ----
if (-not $uwHalt) {
    try {
        New-Item -ItemType Directory -Path $uwWork -Force | Out-Null
        $uwWebOff = @(Read-UwLines $uwWebLog).Count
        $uwTimeA = 'A_begin=' + (Get-UwTimes)
        $uwNodeA = Invoke-UwNode 'A'
        $uwTimeA += ' | A_end=' + (Get-UwTimes) + ' | sec=' + $uwNodeA.Sec
        Write-Output ('NA_exit=' + $uwNodeA.Exit + ' timed_out=' + $uwNodeA.TimedOut + ' sec=' + $uwNodeA.Sec)
        Start-Sleep -Seconds 2
        $uwWebAll = @(Read-UwLines $uwWebLog)
        if ($uwWebAll.Count -gt $uwWebOff) { $uwWebA = @($uwWebAll[$uwWebOff..($uwWebAll.Count - 1)] | ForEach-Object { Hide-UwText $_ }) }
        if ($uwNodeA.TimedOut) { Set-UwHalt 'node_A_timeout' }
    } catch { Write-UwErr 'NA' $_; Set-UwHalt 'node_A' }
}

# ---- C1 : Cloudflare 세 이름 x 세 범위 (set / unset 만 , 값 0) ----
$uwCfSet = 0
if (-not $uwHalt) {
    foreach ($uwCfN in @('CLOUDFLARE_API_TOKEN', 'CLOUDFLARE_ZONE_ID', 'CLOUDFLARE_ACCOUNT_ID')) {
        foreach ($uwCfS in @('Process', 'User', 'Machine')) {
            try {
                $uwBlank = [string]::IsNullOrWhiteSpace([Environment]::GetEnvironmentVariable($uwCfN, [EnvironmentVariableTarget]$uwCfS))
                if ($uwBlank) { $uwC1 += ('C1_' + $uwCfN + '_' + $uwCfS + '=unset') } else { $uwCfSet++; $uwC1 += ('C1_' + $uwCfN + '_' + $uwCfS + '=set') }
            } catch { Write-UwErr ('C1_' + $uwCfN + '_' + $uwCfS) $_ }
        }
    }
    $uwC1 += ('C1_set_count=' + $uwCfSet + ' at=' + (Get-UwTimes))
    foreach ($uwL in $uwC1) { Write-Output $uwL }
    if ($uwCfSet -gt 0) { Set-UwHalt 'cloudflare_env_set' }
}

# ---- B 마당 : L4-2 , L4-1 (실행 전 · 뒤 시험 DB 읽기 , 로그 줄) ----
if (-not $uwHalt) {
    try {
        $uwPreB = @(Get-UwRows 'preB')
        foreach ($uwL in $uwPreB) { Write-Output $uwL }
        $uwApiOff = @(Read-UwLines $uwApiLog).Count
        $uwWebOff2 = @(Read-UwLines $uwWebLog).Count
        $uwTimeB = 'B_begin=' + (Get-UwTimes)
        $uwNodeB = Invoke-UwNode 'B'
        $uwTimeB += ' | B_end=' + (Get-UwTimes) + ' | sec=' + $uwNodeB.Sec
        Write-Output ('NB_exit=' + $uwNodeB.Exit + ' timed_out=' + $uwNodeB.TimedOut + ' sec=' + $uwNodeB.Sec)
        Start-Sleep -Seconds 3
        $uwApiAll = @(Read-UwLines $uwApiLog)
        if ($uwApiAll.Count -gt $uwApiOff) { $uwApiB = @($uwApiAll[$uwApiOff..($uwApiAll.Count - 1)] | ForEach-Object { Hide-UwText $_ }) }
        $uwWebAll2 = @(Read-UwLines $uwWebLog)
        if ($uwWebAll2.Count -gt $uwWebOff2) { $uwWebB = @($uwWebAll2[$uwWebOff2..($uwWebAll2.Count - 1)] | ForEach-Object { Hide-UwText $_ }) }
        $uwPostB = @(Get-UwRows 'postB')
        foreach ($uwL in $uwPostB) { Write-Output $uwL }
        if ($uwNodeB.TimedOut) { Set-UwHalt 'node_B_timeout' }
    } catch { Write-UwErr 'NB' $_; Set-UwHalt 'node_B' }
}

# ---- C4 : API 로그 DNS 줄 · 삭제 줄 , 웹 로그 DELETE 상태 (B 마당 사이 줄만 , 가린 판) ----
$uwC4 = @()
try {
    $uwC4 += ('C4_api_delta_lines=' + $uwApiB.Count)
    $uwC4 += ('C4_api_lines_DNS=' + @($uwApiB | Where-Object { ([string]$_).Contains('DNS') }).Count)
    $uwC4 += ('C4_api_lines_Cloudflare=' + @($uwApiB | Where-Object { ([string]$_).Contains('Cloudflare') }).Count)
    $uwC4 += ('C4_api_lines_dnsRevoked=' + @($uwApiB | Where-Object { ([string]$_).Contains('dnsRevoked') }).Count)
    $uwC4 += ('C4_api_lines_fail_or_crit=' + @($uwApiB | Where-Object { ([string]$_).Contains('fail:') -or ([string]$_).Contains('crit:') }).Count)
    foreach ($uwLab in @('TRL01', 'ACT01')) {
        $uwDel = @($uwApiB | Where-Object { ([string]$_).Contains('[TenantsAdmin] deleted id=<' + $uwLab + '>') })
        $uwDv = 'none'
        if ($uwDel.Count -gt 0) { $uwMm = [regex]::Match([string]$uwDel[0], 'dnsRevoked=(\S+)'); if ($uwMm.Success) { $uwDv = $uwMm.Groups[1].Value } }
        $uwC4 += ('C4_api_deleted_line_' + $uwLab + '=' + $uwDel.Count + ' dnsRevoked=' + $uwDv)
    }
    $uwLast = ''
    $uwPairs = New-Object 'System.Collections.Generic.List[string]'
    foreach ($uwWl in $uwWebB) {
        $uwM1 = [regex]::Match([string]$uwWl, 'HTTP request (GET|POST|PUT|PATCH|DELETE) (\S+)')
        if ($uwM1.Success) { $uwLast = $uwM1.Groups[1].Value + ' ' + $uwM1.Groups[2].Value; continue }
        $uwM2 = [regex]::Match([string]$uwWl, 'after [0-9.]+ ?ms - ([0-9]{3})')
        if ($uwM2.Success -and $uwLast.StartsWith('DELETE ', [StringComparison]::Ordinal)) { $uwPairs.Add($uwLast + ' -> ' + $uwM2.Groups[1].Value) }
    }
    $uwC4 += ('C4_web_delete_status=' + $(if ($uwPairs.Count -gt 0) { ($uwPairs.ToArray() | Select-Object -Unique) -join ' ; ' } else { 'none' }))
    foreach ($uwL in $uwC4) { Write-Output $uwL }
} catch { Write-UwErr 'C4' $_ }

# ---- E : 시험별 증거 폴더 ----
$uwPreDb = @()
$uwEnv = @()
$uwTgt = @()
$uwSumm = New-Object 'System.Collections.Generic.List[string]'
if ($uwNodeA -or $uwNodeB) {
    try {
        $uwOs = Get-CimInstance -ClassName Win32_OperatingSystem -ErrorAction SilentlyContinue
        $uwPcFp = ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($uwUtf8.GetBytes([string]$env:COMPUTERNAME))).Replace('-', '')).ToLowerInvariant().Substring(0, 12)
        $uwBrowser = @()
        foreach ($uwPh in @('A', 'B')) { $uwBf = Join-Path $uwWork ($uwPh + '\_browser.txt'); if (Test-Path -LiteralPath $uwBf) { $uwBrowser += @(Get-Content -LiteralPath $uwBf -Encoding UTF8 | ForEach-Object { Hide-UwText $_ }) } }
        $uwEnv = @(('os=' + [string]$uwOs.Caption + ' ' + [string]$uwOs.Version), ('powershell=' + [string]$PSVersionTable.PSVersion), ('pc_fingerprint_sha256_12=' + $uwPcFp), ('node=' + $uwNodeVer), ('playwright=' + $uwPwVer), ('headless=' + [bool]$Headless), ('web=http://127.0.0.1:' + $WebPort), ('api=http://127.0.0.1:' + $ApiPort), ('db=127.0.0.1:' + $DbPort + ' ' + $DbName), ('mock_mode=' + [bool]$MockMode)) + $uwBrowser
        $uwPub = Join-Path $uwFullRoot 'pub'
        $uwTgt = @(('target_sha=' + $TargetSha), ('u16_measure.ps1 sha256=' + $uwSelf), ('u16_bo.js sha256=' + $uwJsSha))
        foreach ($uwRel in @('api\HitPan.Backoffice.API.dll', 'web\HitPan.Backoffice.dll', 'MANIFEST.sha256')) {
            $uwFp = Join-Path $uwPub $uwRel
            if (Test-Path -LiteralPath $uwFp -PathType Leaf) { $uwTgt += ('pub\' + $uwRel + ' sha256=' + (Get-UwSha $uwFp)) } else { $uwTgt += ('pub\' + $uwRel + '=none') }
        }
        $uwSqlFiles = @(Get-ChildItem -LiteralPath (Join-Path $uwPub 'api\installer\backoffice') -Filter '*.sql' -File -ErrorAction SilentlyContinue | Sort-Object Name)
        $uwTgt += ('schema_sql_count=' + $uwSqlFiles.Count)
        foreach ($uwSf in $uwSqlFiles) { $uwTgt += ('schema ' + $uwSf.Name + ' sha256=' + (Get-UwSha $uwSf.FullName)) }

        foreach ($uwTt in $uwTests) {
            $uwD = Join-Path $uwEv ($uwTt.Df + '\' + $uwTt.Id + '\1')
            $uwRaw = Join-Path $uwD '03_원본'
            New-Item -ItemType Directory -Path $uwRaw -Force | Out-Null
            $uwSrc = Join-Path $uwWork ($uwTt.Ph + '\' + $uwTt.Id)
            $uwNodeObs = @()
            if (Test-Path -LiteralPath $uwSrc) {
                foreach ($uwSf2 in @(Get-ChildItem -LiteralPath $uwSrc -File)) {
                    $uwName = $uwSf2.Name
                    if ($uwName -ceq 'obs.txt') { $uwName = 'node_obs.txt'; $uwNodeObs = @(Get-Content -LiteralPath $uwSf2.FullName -Encoding UTF8) }
                    Copy-Item -LiteralPath $uwSf2.FullName -Destination (Join-Path $uwRaw $uwName)
                }
            }
            if ($uwTt.Id -ceq 'L4-2') { $uwSe = Join-Path $uwWork 'B\L4-1\session_end.txt'; if (Test-Path -LiteralPath $uwSe) { Copy-Item -LiteralPath $uwSe -Destination (Join-Path $uwRaw 'session_end_shared_with_L4-1.txt') } }
            foreach ($uwPf in @('_start.txt', '_browser.txt', '_end.txt', '_fatal.txt')) { $uwPp = Join-Path $uwWork ($uwTt.Ph + '\' + $uwPf); if (Test-Path -LiteralPath $uwPp) { Copy-Item -LiteralPath $uwPp -Destination (Join-Path $uwRaw ('phase' + $uwTt.Ph + $uwPf)) } }
            foreach ($uwNf in @('stdout', 'stderr')) { $uwNp = Join-Path $uwWork ('node_' + $uwTt.Ph + '_' + $uwNf + '.txt'); if (Test-Path -LiteralPath $uwNp) { Copy-Item -LiteralPath $uwNp -Destination (Join-Path $uwRaw ('node_' + $uwTt.Ph + '_' + $uwNf + '.txt')) } }
            if ($uwTt.Ph -ceq 'A') { Write-UwFile (Join-Path $uwRaw 'web_log_phaseA_masked.txt') $uwWebA }
            else {
                Write-UwFile (Join-Path $uwRaw 'api_log_phaseB_masked.txt') $uwApiB
                Write-UwFile (Join-Path $uwRaw 'web_log_phaseB_masked.txt') $uwWebB
                Write-UwFile (Join-Path $uwRaw 'db_rows.txt') (@($uwPreB) + @($uwPostB))
            }
            foreach ($uwBig in @(Get-ChildItem -LiteralPath $uwRaw -File | Where-Object { $_.Length -gt 10MB })) {
                Write-UwFile ($uwBig.FullName + '.summary.txt') @(('bytes=' + $uwBig.Length), ('sha256=' + (Get-UwSha $uwBig.FullName)), 'over 10MB -> summary + hash only (DC-657)')
                Remove-Item -LiteralPath $uwBig.FullName -Force
            }
            $uwNodeRef = Join-Path $uwWork $uwTt.Ph
            Write-UwFile (Join-Path $uwD '00_입력.txt') @(('test=' + $uwTt.Id), ('defect=' + $uwTt.Df), ('input=' + $uwTt.In), ('base=http://127.0.0.1:' + $WebPort), 'accounts=실측 전용 (시험 DB 안 새 계정 · 비밀번호 값 0 · 증거 0)', 'login_attempt_cap=계정당 마당당 1 회 · 다시 시도 0', ('runner=node u16_bo.js phase ' + $uwTt.Ph))
            $uwPre = @(('profile=새 폴더 (bp_u16_' + $uwStamp + '_' + $(if ($uwTt.Ph -ceq 'A') { $uwTt.Id } else { 'L4' }) + ')'), 'cookies_at_start=node_obs.txt 의 cookies_start 줄') + @($uwPreA)
            if ($uwTt.Id -ceq 'L3-1') { $uwPre += 'target_code_fact=Program.cs:47 LogoutPath=/backoffice/auth/signout · PlatformTopBar.razor:122-126 로그아웃 = NavigateTo(/backoffice/login, forceLoad) (355837e9 판 · 개발 PC 에서 읽음)' }
            if ($uwTt.Ph -ceq 'B') { $uwPre += @($uwC1) + @($uwPreB) }
            Write-UwFile (Join-Path $uwD '01_실행전.txt') $uwPre
            $uwObs = @('# node 관찰 (u16_bo.js · 가린 판)') + @($uwNodeObs) + @('# 감싸개 관찰 (u16_measure.ps1)')
            if ($uwTt.Ph -ceq 'A') { $uwObs += ('node_A exit=' + $uwNodeA.Exit + ' timed_out=' + $uwNodeA.TimedOut); $uwObs += ('web_log_phaseA_lines=' + $uwWebA.Count) }
            else { $uwObs += ('node_B exit=' + $(if ($uwNodeB) { $uwNodeB.Exit + ' timed_out=' + $uwNodeB.TimedOut } else { 'not_run' })); $uwObs += @($uwPostB) + @($uwC4) }
            Write-UwFile (Join-Path $uwD '02_관찰.txt') $uwObs
            Write-UwFile (Join-Path $uwD '04_대상.txt') $uwTgt
            Write-UwFile (Join-Path $uwD '05_환경.txt') $uwEnv
            Write-UwFile (Join-Path $uwD '06_시각.txt') @(('run_begin=' + $uwBegin), $(if ($uwTt.Ph -ceq 'A') { $uwTimeA } else { $uwTimeB }), 'per_step_times=node_obs.txt 각 줄 앞 (UTC)')
            Write-Output ('E_' + $uwTt.Id + '_files=' + @(Get-ChildItem -LiteralPath $uwD -File -Recurse).Count)
            foreach ($uwKey in @('login_', 'cookies_before_logout', 'logout_click', 'cookies_after_logout', 'protected_request', 'state_after_protected', 'logout_word_text_nodes', 'detail_shows_synthetic', 'snackbar_count', 'state_after_delete', 'cookies_after_protected')) {
                foreach ($uwOl in @($uwNodeObs | Where-Object { ([string]$_).Contains(' | ' + $uwKey) })) { $uwSumm.Add('S_' + $uwTt.Id + ' ' + ([string]$uwOl).Substring([Math]::Min(27, ([string]$uwOl).Length)).Trim()) }
            }
        }
        $uwPhotoSrc = Join-Path $uwWork 'A\_photo'
        if (Test-Path -LiteralPath $uwPhotoSrc) {
            $uwPhotoDst = Join-Path $uwEv '_photo_not_for_carry'
            New-Item -ItemType Directory -Path $uwPhotoDst -Force | Out-Null
            foreach ($uwPng in @(Get-ChildItem -LiteralPath $uwPhotoSrc -File)) { Move-Item -LiteralPath $uwPng.FullName -Destination (Join-Path $uwPhotoDst $uwPng.Name) -Force }
            Write-Output ('E_photo_moved_to=ev\_photo_not_for_carry count=' + @(Get-ChildItem -LiteralPath $uwPhotoDst -File).Count)
        }
    } catch { Write-UwErr 'E' $_ }
}
foreach ($uwSl in $uwSumm) { if ($uwSl.Length -gt 300) { Write-Output ($uwSl.Substring(0, 300) + '...') } else { Write-Output $uwSl } }

# ---- Z : 세션 놓기 확인 · 남은 브라우저 · 프로필 · 작업 폴더 ----
try {
    $uwLeft = @(Get-CimInstance -ClassName Win32_Process -ErrorAction SilentlyContinue | Where-Object { $_.CommandLine -and ([string]$_.CommandLine).Contains($uwProfBase) })
    Write-Output ('Z_browser_procs_left=' + $uwLeft.Count)
    foreach ($uwLp in $uwLeft) { try { Stop-Process -Id $uwLp.ProcessId -Force -ErrorAction Stop } catch { Write-UwErr 'Z_stop' $_ } }
    $uwSeCount = @(Get-ChildItem -LiteralPath $uwWork -Recurse -Filter 'session_end.txt' -ErrorAction SilentlyContinue).Count
    $uwClosed = @(Get-ChildItem -LiteralPath $uwWork -Recurse -Filter 'session_end.txt' -ErrorAction SilentlyContinue | Where-Object { (Get-Content -LiteralPath $_.FullName -Raw).Contains('browser_closed=yes') }).Count
    Write-Output ('Z_session_end_files=' + $uwSeCount + ' browser_closed=' + $uwClosed)
    $uwProfLeft = 0
    foreach ($uwPd in @(Get-ChildItem -LiteralPath $uwFullRoot -Directory -Filter ('bp_u16_' + $uwStamp + '_*') -ErrorAction SilentlyContinue)) {
        if ($KeepProfile) { $uwProfLeft++; continue }
        for ($uwI = 1; $uwI -le 3; $uwI++) { try { Remove-Item -LiteralPath $uwPd.FullName -Recurse -Force -ErrorAction Stop; break } catch { if ($uwI -eq 3) { Write-UwErr 'Z_profile_rm' $_ } else { Start-Sleep -Seconds 2 } } }
        if (Test-Path -LiteralPath $uwPd.FullName) { $uwProfLeft++ }
    }
    Write-Output ('Z_profile_dirs_left=' + $uwProfLeft + ' keep=' + [bool]$KeepProfile)
    if ((Test-Path -LiteralPath $uwWork) -and ($uwNodeA -or $uwNodeB)) {
        try { Remove-Item -LiteralPath $uwWork -Recurse -Force -ErrorAction Stop } catch { Write-UwErr 'Z_work_rm' $_ }
    }
    Write-Output ('Z_work_dir_left=' + (Test-Path -LiteralPath $uwWork))
    Write-Output ('Z_node_procs_after=' + @(Get-Process -Name node -ErrorAction SilentlyContinue).Count)
    Write-Output ('Z_db_client_stderr_lines_total=' + $uwSqlErrTotal)
} catch { Write-UwErr 'Z' $_ }

$uwCodeOut = 'OK'
if ($uwHalt) { $uwCodeOut = 'HALT' }
if ($uwErrCount -gt 0) { $uwCodeOut = 'ERR' }
Write-Output ('U16_end=' + (Get-UwTimes))
Write-Output ('ERR_count=' + $uwErrCount)
Write-Output ('HALT_final=' + $uwHalt + ' reasons=' + $(if ($uwHaltReasons.Count -gt 0) { $uwHaltReasons -join ',' } else { 'none' }))
Write-Output ('DONE exit=0 code=' + $uwCodeOut)
