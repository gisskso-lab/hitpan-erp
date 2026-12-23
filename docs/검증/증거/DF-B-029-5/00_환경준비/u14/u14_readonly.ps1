# u14_readonly.ps1 - 작4 순서 1 : U1 ~ U3 , C1 미리보기 , 디스크 (읽기만)
# 근거 = docs/검증/선행/20261223_작4_고치기전빨강_실측계획_실측팀.md 6절 U1 ~ U3 , 3절 C1 , 7절 순서 1
# 쓰기 0 , 설치 0 , 서비스 , 방화벽 , 레지스트리 쓰기 0 , 재부팅 0 , 네트워크 듣기 0
# 출력 = 줄마다 키=값 , C1 은 set/unset 만(값 , 길이 0) , 경로는 yes/no 로만
# 서비스 상태는 run/down 등 짧은 낱말로 바꿔 찍음(멈춤 낱말 검사와 섞이지 않게)
$ErrorActionPreference = 'Continue'
$u14ErrCount = 0
$u14Inv = [Globalization.CultureInfo]::InvariantCulture

function Write-U14Err {
    param([string]$ErrKey, $ErrRec)
    $u14Msg = ''
    try { $u14Msg = [string]$ErrRec.Exception.Message } catch { $u14Msg = 'message-unreadable' }
    $u14Msg = ($u14Msg -split "`r?`n")[0]
    if ($env:USERPROFILE) { $u14Msg = $u14Msg.Replace($env:USERPROFILE, '<home>') }
    if ($env:USERNAME -and $env:USERNAME.Length -ge 3) { $u14Msg = $u14Msg.Replace($env:USERNAME, '<user>') }
    $u14Msg = $u14Msg -creplace '[Ss][Tt][Oo][Pp]', 'st_p'
    if ($u14Msg.Length -gt 120) { $u14Msg = $u14Msg.Substring(0, 120) }
    Write-Output ('ERR ' + $ErrKey + '=' + $u14Msg)
    $script:u14ErrCount++
}

function Get-U14SvcState {
    param($SvcStatus)
    switch ([string]$SvcStatus) {
        'Running'         { 'run' }
        'Stopped'         { 'down' }
        'Paused'          { 'pause' }
        'StartPending'    { 'start_pend' }
        'StopPending'     { 'down_pend' }
        'ContinuePending' { 'cont_pend' }
        'PausePending'    { 'pause_pend' }
        default           { 'other' }
    }
}

# ---- 머리 ----
try {
    $u14Now = [DateTime]::UtcNow
    Write-Output ('U14_begin_utc=' + $u14Now.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", $u14Inv))
    Write-Output ('U14_begin_kst=' + $u14Now.AddHours(9).ToString("yyyy-MM-dd'T'HH:mm:ss'+09:00'", $u14Inv))
    Write-Output ('ENV_psver=' + $PSVersionTable.PSVersion.ToString())
    Write-Output ('ENV_osver=' + [Environment]::OSVersion.Version.ToString())
} catch { Write-U14Err 'HEAD' $_ }

# ---- U1 : dotnet ----
$u14DotPath = $null
$u14DotExe = $null
try {
    $u14DotCmd = Get-Command -Name 'dotnet' -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($u14DotCmd) { $u14DotPath = [string]$u14DotCmd.Source }
    $u14DotPf = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'
    $u14DotPfHas = Test-Path -LiteralPath $u14DotPf -PathType Leaf
    if ($u14DotPath) { Write-Output 'U1_dotnet_on_path=yes' } else { Write-Output 'U1_dotnet_on_path=no' }
    if ($u14DotPfHas) { Write-Output 'U1_dotnet_programfiles=yes' } else { Write-Output 'U1_dotnet_programfiles=no' }
    if ($u14DotPath) { $u14DotExe = $u14DotPath; Write-Output 'U1_dotnet_used=path' }
    elseif ($u14DotPfHas) { $u14DotExe = $u14DotPf; Write-Output 'U1_dotnet_used=programfiles' }
    else { Write-Output 'U1_dotnet_used=none' }
} catch { Write-U14Err 'U1_dotnet' $_ }

if ($u14DotExe) {
    try {
        $u14RtRaw = @(& $u14DotExe '--list-runtimes')
        $u14RtExit = $LASTEXITCODE
        $u14Rt = @($u14RtRaw | Where-Object { $_ -and ([string]$_).Trim() } | ForEach-Object { (([string]$_) -replace '\s*\[.*$', '').Trim() })
        Write-Output ('U1_runtime_exit=' + $u14RtExit)
        Write-Output ('U1_runtime_count=' + $u14Rt.Count)
        $u14Idx = 0
        foreach ($u14RtLine in $u14Rt) { $u14Idx++; Write-Output ('U1_runtime_' + $u14Idx + '=' + $u14RtLine) }
    } catch { Write-U14Err 'U1_runtime' $_ }
    try {
        $u14SdkRaw = @(& $u14DotExe '--list-sdks')
        $u14SdkExit = $LASTEXITCODE
        $u14Sdk = @($u14SdkRaw | Where-Object { $_ -and ([string]$_).Trim() } | ForEach-Object { (([string]$_) -replace '\s*\[.*$', '').Trim() })
        Write-Output ('U1_sdk_exit=' + $u14SdkExit)
        Write-Output ('U1_sdk_count=' + $u14Sdk.Count)
        $u14Idx = 0
        foreach ($u14SdkLine in $u14Sdk) { $u14Idx++; Write-Output ('U1_sdk_' + $u14Idx + '=' + $u14SdkLine) }
    } catch { Write-U14Err 'U1_sdk' $_ }
} else {
    Write-Output 'U1_runtime_exit=na'
    Write-Output 'U1_runtime_count=0'
    Write-Output 'U1_sdk_exit=na'
    Write-Output 'U1_sdk_count=0'
}

# ---- U2 : MariaDB 바이너리 , 프로세스 , 듣는 포트 , 서비스 ----
try {
    $u14Mdir = Join-Path $env:ProgramFiles 'MariaDB 11.4\bin'
    $u14MdirHas = Test-Path -LiteralPath $u14Mdir -PathType Container
    if ($u14MdirHas) { Write-Output 'U2_pf114_dir=yes' } else { Write-Output 'U2_pf114_dir=no' }
    $u14ExeMariadbd = Join-Path $u14Mdir 'mariadbd.exe'
    $u14ExeMysqld = Join-Path $u14Mdir 'mysqld.exe'
    $u14HasMariadbd = Test-Path -LiteralPath $u14ExeMariadbd -PathType Leaf
    $u14HasMysqld = Test-Path -LiteralPath $u14ExeMysqld -PathType Leaf
    $u14HasInstDb = (Test-Path -LiteralPath (Join-Path $u14Mdir 'mariadb-install-db.exe') -PathType Leaf) -or (Test-Path -LiteralPath (Join-Path $u14Mdir 'mysql_install_db.exe') -PathType Leaf)
    $u14HasClient = (Test-Path -LiteralPath (Join-Path $u14Mdir 'mariadb.exe') -PathType Leaf) -or (Test-Path -LiteralPath (Join-Path $u14Mdir 'mysql.exe') -PathType Leaf)
    if ($u14HasMariadbd) { Write-Output 'U2_pf114_mariadbd=yes' } else { Write-Output 'U2_pf114_mariadbd=no' }
    if ($u14HasMysqld) { Write-Output 'U2_pf114_mysqld=yes' } else { Write-Output 'U2_pf114_mysqld=no' }
    if ($u14HasInstDb) { Write-Output 'U2_pf114_installdb=yes' } else { Write-Output 'U2_pf114_installdb=no' }
    if ($u14HasClient) { Write-Output 'U2_pf114_client=yes' } else { Write-Output 'U2_pf114_client=no' }
    $u14VerFile = $null
    if ($u14HasMariadbd) { $u14VerFile = $u14ExeMariadbd } elseif ($u14HasMysqld) { $u14VerFile = $u14ExeMysqld }
    if ($u14VerFile) {
        $u14Ver = [string]([System.Diagnostics.FileVersionInfo]::GetVersionInfo($u14VerFile).ProductVersion)
        if (-not $u14Ver) { $u14Ver = 'empty' }
        Write-Output ('U2_pf114_version=' + $u14Ver.Trim())
    } else { Write-Output 'U2_pf114_version=none' }
} catch { Write-U14Err 'U2_pf114' $_ }

try {
    $u14PfRoots = @($env:ProgramFiles, ${env:ProgramFiles(x86)}) | Where-Object { $_ }
    $u14PfDirs = @()
    foreach ($u14Root in $u14PfRoots) {
        if (Test-Path -LiteralPath $u14Root -PathType Container) {
            $u14PfDirs += @(Get-ChildItem -LiteralPath $u14Root -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -like 'MariaDB*' -or $_.Name -like 'MySQL*' } | ForEach-Object { $_.Name })
        }
    }
    Write-Output ('U2_pfdir_count=' + $u14PfDirs.Count)
    $u14Idx = 0
    foreach ($u14DirName in $u14PfDirs) { $u14Idx++; Write-Output ('U2_pfdir_' + $u14Idx + '=' + $u14DirName) }
} catch { Write-U14Err 'U2_pfdir' $_ }

$u14ProcMy = @()
$u14ProcMa = @()
try {
    $u14ProcMy = @(Get-Process -Name 'mysqld' -ErrorAction SilentlyContinue)
    $u14ProcMa = @(Get-Process -Name 'mariadbd' -ErrorAction SilentlyContinue)
    Write-Output ('U2_proc_mysqld=' + $u14ProcMy.Count)
    Write-Output ('U2_proc_mariadbd=' + $u14ProcMa.Count)
} catch { Write-U14Err 'U2_proc' $_ }

try {
    $u14PidName = @{}
    foreach ($u14P in (@($u14ProcMy) + @($u14ProcMa))) { if ($u14P) { $u14PidName[[int]$u14P.Id] = [string]$u14P.ProcessName } }
    $u14ListenOut = @()
    if ($u14PidName.Count -gt 0) {
        $u14Conns = @(Get-NetTCPConnection -State Listen -ErrorAction Stop | Where-Object { $u14PidName.ContainsKey([int]$_.OwningProcess) })
        $u14ListenOut = @($u14Conns | ForEach-Object { ([string]$_.LocalPort) + ':' + $u14PidName[[int]$_.OwningProcess] } | Sort-Object -Unique)
    }
    Write-Output ('U2_listen_count=' + $u14ListenOut.Count)
    $u14Idx = 0
    foreach ($u14L in $u14ListenOut) { $u14Idx++; Write-Output ('U2_listen_' + $u14Idx + '=' + $u14L) }
} catch { Write-U14Err 'U2_listen' $_ }

try {
    $u14Svcs = @(Get-Service -Name '*maria*', '*mysql*' -ErrorAction SilentlyContinue | Sort-Object -Property Name -Unique)
    Write-Output ('U2_svc_count=' + $u14Svcs.Count)
    $u14Idx = 0
    foreach ($u14Sv in $u14Svcs) {
        $u14Idx++
        $u14StartType = [string]$u14Sv.StartType
        if (-not $u14StartType) { $u14StartType = 'na' }
        Write-Output ('U2_svc_' + $u14Idx + '=' + $u14Sv.Name + ',' + (Get-U14SvcState $u14Sv.Status) + ',' + $u14StartType)
    }
} catch { Write-U14Err 'U2_svc' $_ }

# ---- U3 : 방화벽 프로필 켜짐 여부(읽기) ----
try {
    $u14Fw = @(Get-NetFirewallProfile -PolicyStore ActiveStore -ErrorAction Stop)
    foreach ($u14FwP in $u14Fw) { Write-Output ('U3_fw_' + [string]$u14FwP.Name + '=' + [string]$u14FwP.Enabled) }
} catch { Write-U14Err 'U3_fw' $_ }

# ---- C1 미리보기 : Cloudflare 세 이름 x 세 범위 = set/unset 만 ----
# 값은 변수에 담지 않음 : IsNullOrWhiteSpace 결과(참/거짓)만 받음
$u14CfSet = 0
$u14CfNames = @('CLOUDFLARE_API_TOKEN', 'CLOUDFLARE_ZONE_ID', 'CLOUDFLARE_ACCOUNT_ID')
$u14CfScopes = @('Process', 'User', 'Machine')
foreach ($u14CfN in $u14CfNames) {
    foreach ($u14CfS in $u14CfScopes) {
        try {
            $u14CfBlank = [string]::IsNullOrWhiteSpace([Environment]::GetEnvironmentVariable($u14CfN, [EnvironmentVariableTarget]$u14CfS))
            if ($u14CfBlank) { Write-Output ('C1_' + $u14CfN + '_' + $u14CfS + '=unset') }
            else { $u14CfSet++; Write-Output ('C1_' + $u14CfN + '_' + $u14CfS + '=set') }
        } catch { Write-U14Err ('C1_' + $u14CfN + '_' + $u14CfS) $_ }
    }
}
Write-Output ('C1_set_count=' + $u14CfSet)
if ($u14CfSet -gt 0) { Write-Output 'C1_HALT=yes' } else { Write-Output 'C1_HALT=no' }

# ---- 디스크 : 시스템 드라이브 남은 GB(정수 , 내림) ----
try {
    $u14Drv = [System.IO.DriveInfo]::new([string]$env:SystemDrive)
    Write-Output ('DISK_sys_free_GB=' + [string][math]::Floor($u14Drv.AvailableFreeSpace / 1GB))
} catch { Write-U14Err 'DISK' $_ }

Write-Output ('ERR_count=' + $u14ErrCount)
Write-Output 'DONE exit=0'
