# u15b_reset.ps1 - 작4 순서 2 세움 2/5 다시 세우기 전 되돌림 (실측 PC) : u15b 첫 실행 (HALT reason=q1) 이 남긴 시험 DB 프로세스 하나 + Root\db + run\mariadbd.pid 만 치움
# 근거 = 00_설계메모 11절 (u15b 첫 실행 관찰 , 원인 판정 , 되돌림) , 실측계획 7절 P1 , #29 (서비스 , 방화벽 , 레지스트리 0) , #39 (고객 설치본 손대지 않음)
# 끄는 조건 (셋 다 + 3317 듣는 쪽 = 그 pid) : run\mariadbd.pid 의 pid 가 살아 있음 , 그 프로세스 실행 파일 = MariaBin\mariadbd.exe , 명령줄에 Root\db 가 들어 있음
#   하나라도 안 맞으면 아무것도 끄거나 지우지 않고 HALT
# 끄는 길 : mariadb-admin shutdown (127.0.0.1:3317 , --no-defaults) 먼저 -> 안 꺼지면 같은 pid 를 다시 확인한 뒤 그 pid 만 Stop-Process
# 지우는 것 : Root\db (datadir , 로그) , Root\run\mariadbd.pid 둘뿐 . pub , build , sdk , dl , src , repo 는 있음 / 없음만 찍음 (손대지 않음)
# 안 하는 것 : 고객 MariaDB 서비스 , 3306 접속 , 다른 mariadbd , 서비스 , 방화벽 , 레지스트리 , 시스템 환경 변수 , exit
# 출력 = 키=값 , 비밀 값 0 , 예외는 형식 이름만 , 마지막 줄 = DONE exit=0 code=OK|HALT|ERR
param(
    [string]$Root = 'C:\R1\u15',
    [string]$MariaBin = 'C:\Program Files\MariaDB 11.4\bin',
    [int]$Port = 3317,
    [int]$WaitSec = 30,
    [string]$ExpectSelfSha = '',
    [switch]$MockMode
)
$ErrorActionPreference = 'Continue'
$rrErrCount = 0
$rrHalt = $false
$rrHaltReasons = @()
$rrInv = [Globalization.CultureInfo]::InvariantCulture

function Write-RrErr {
    param([string]$ErrKey, $ErrRec)
    $rrMsg = ''
    try { $rrMsg = [string]$ErrRec.Exception.GetType().Name } catch { $rrMsg = 'type-unreadable' }
    Write-Output ('ERR ' + $ErrKey + '=' + $rrMsg)
    $script:rrErrCount++
}

function Set-RrHalt {
    param([string]$Reason)
    $script:rrHalt = $true
    $script:rrHaltReasons += $Reason
    Write-Output ('HALT=yes reason=' + $Reason)
}

function Get-RrListen {
    param([int]$LPort)
    @(Get-NetTCPConnection -State Listen -LocalPort $LPort -ErrorAction SilentlyContinue)
}

function Get-RrAddrs {
    param([int]$LPort)
    (@(Get-RrListen $LPort | ForEach-Object { [string]$_.LocalAddress } | Sort-Object -Unique -CaseSensitive) -join ',')
}

function Get-RrSvcState {
    $rrSvc = Get-Service -Name 'MariaDB' -ErrorAction SilentlyContinue
    if (-not $rrSvc) { return 'none' }
    if ([string]$rrSvc.Status -ceq 'Running') { return 'run' }
    return 'other'
}

# 그 pid 가 이 세움의 시험 DB 인지 (살아 있음 + 이름 + 실행 파일 + 명령줄) . 결과 = own / gone / name_differs / exe_differs / cmdline_differs / cim_none
function Test-RrOwnDb {
    param([int]$ProcId)
    $rrP = Get-Process -Id $ProcId -ErrorAction SilentlyContinue
    if (-not $rrP) { return 'gone' }
    if (-not ([string]$rrP.ProcessName -ceq 'mariadbd')) { return 'name_differs' }
    $rrCim = Get-CimInstance -ClassName Win32_Process -Filter ('ProcessId=' + $ProcId) -ErrorAction SilentlyContinue
    if (-not $rrCim) { return 'cim_none' }
    $rrExe = [string]$rrCim.ExecutablePath
    $script:rrSeenExeCiEqual = ($rrExe.ToLowerInvariant() -ceq $script:rrExpectExe.ToLowerInvariant())
    if (-not ($rrExe -ceq $script:rrExpectExe)) { return 'exe_differs' }
    $rrCmd = [string]$rrCim.CommandLine
    if (-not $rrCmd.Contains($script:rrDbDir)) { return 'cmdline_differs' }
    return 'own'
}

$rrNow = [DateTime]::UtcNow
Write-Output ('U15BR_begin_utc=' + $rrNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", $rrInv))
Write-Output ('U15BR_begin_kst=' + $rrNow.AddHours(9).ToString("yyyy-MM-dd'T'HH:mm:ss'+09:00'", $rrInv))
Write-Output ('ENV_psver=' + $PSVersionTable.PSVersion.ToString())
Write-Output ('ENV_mock=' + [bool]$MockMode)
Write-Output ('R_port=' + $Port)
if ($Port -eq 3306) { Set-RrHalt 'port_3306_forbidden' }

# ---- R0 : 자기 sha (PM 이 알려 준 값과 대조 , 비어 있으면 찍기만) ----
try {
    $rrSelf = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-Output ('R0_self_sha256=' + $rrSelf)
    if ($ExpectSelfSha) {
        if ($rrSelf -ceq $ExpectSelfSha.ToLowerInvariant()) { Write-Output 'R0_self_sha_match=yes' }
        else { Write-Output 'R0_self_sha_match=no'; Set-RrHalt 'self_sha' }
    } else { Write-Output 'R0_self_sha_match=not_given' }
} catch { Write-RrErr 'R0_self' $_; Set-RrHalt 'self_sha_read' }

# ---- G1 : 범위 가드 (실측 PC = Root 는 C:\R1\u15 만 , 흉내 = TEMP 아래만) ----
$rrFullRoot = ''
try {
    $rrFullRoot = [IO.Path]::GetFullPath($Root).TrimEnd('\')
    if ($MockMode) {
        $rrTempFull = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
        $rrUnderTemp = $rrFullRoot.StartsWith($rrTempFull + '\', [StringComparison]::OrdinalIgnoreCase)
        $rrUnderR1 = $rrFullRoot.StartsWith('C:\R1', [StringComparison]::OrdinalIgnoreCase)
        if ((-not $rrUnderTemp) -or $rrUnderR1) { Set-RrHalt 'mock_root_not_under_temp' } else { Write-Output 'G1_root_ok=mock_under_temp' }
    } else {
        Write-Output ('G1_root=' + $rrFullRoot)
        if ($rrFullRoot -cne 'C:\R1\u15') { Set-RrHalt 'root_not_C_R1_u15' } else { Write-Output 'G1_root_ok=yes' }
        if ($Port -ne 3317) { Set-RrHalt 'port_not_3317' }
    }
} catch { Write-RrErr 'G1' $_; Set-RrHalt 'guard' }

$rrDbDir = Join-Path $rrFullRoot 'db'
$rrRun = Join-Path $rrFullRoot 'run'
$rrPidFile = Join-Path $rrRun 'mariadbd.pid'
$rrExpectExe = Join-Path $MariaBin 'mariadbd.exe'
$rrSeenExeCiEqual = $false
$rrKeep = @('pub', 'build', 'sdk', 'dl', 'src', 'repo')
$rrKeepBefore = ''
$rr3306CountBefore = -1
$rr3306AddrBefore = ''
$rrSvcBefore = ''
$rrPid = 0
$rrStopped = $false

# ---- R1 : 실행 전 상태 (읽기만) ----
try {
    $rr3306CountBefore = @(Get-RrListen 3306).Count
    $rr3306AddrBefore = Get-RrAddrs 3306
    $rrSvcBefore = Get-RrSvcState
    Write-Output ('R1_3306_listen_count=' + $rr3306CountBefore)
    Write-Output ('R1_3306_listen_addrs=' + $rr3306AddrBefore)
    Write-Output ('R1_svc_MariaDB=' + $rrSvcBefore)
    $rrL = @(Get-RrListen $Port)
    Write-Output ('R1_port_listen_count=' + $rrL.Count)
    Write-Output ('R1_port_listen_owner_pids=' + (@($rrL | ForEach-Object { [string]$_.OwningProcess } | Sort-Object -Unique) -join ','))
    Write-Output ('R1_proc_mariadbd_count=' + @(Get-Process -Name 'mariadbd' -ErrorAction SilentlyContinue).Count)
    Write-Output ('R1_dbdir_exists=' + $(if (Test-Path -LiteralPath $rrDbDir) { 'yes' } else { 'no' }))
    Write-Output ('R1_pidfile_exists=' + $(if (Test-Path -LiteralPath $rrPidFile -PathType Leaf) { 'yes' } else { 'no' }))
    $rrKeepBefore = (@($rrKeep | ForEach-Object { $_ + ':' + $(if (Test-Path -LiteralPath (Join-Path $rrFullRoot $_)) { 'yes' } else { 'no' }) }) -join ',')
    Write-Output ('R1_keep=' + $rrKeepBefore)
} catch { Write-RrErr 'R1' $_; Set-RrHalt 'before_state' }

# ---- R2 : 끄는 조건 (하나라도 안 맞으면 HALT , 끄기 0 , 지우기 0) ----
if (-not $rrHalt) {
    try {
        if (-not (Test-Path -LiteralPath $rrPidFile -PathType Leaf)) { Set-RrHalt 'no_pid_file' }
        else {
            $rrPidText = ([IO.File]::ReadAllText($rrPidFile)).Trim()
            if (-not ($rrPidText -cmatch '^[0-9]{1,9}$')) { Set-RrHalt 'pid_file_not_number' }
            else {
                $rrPid = [int]$rrPidText
                Write-Output ('R2_pid=' + $rrPid)
                $rrState = Test-RrOwnDb $rrPid
                Write-Output ('R2_state=' + $rrState)
                if ($rrState -ceq 'exe_differs') { Write-Output ('R2_exe_case_only_diff=' + $(if ($rrSeenExeCiEqual) { 'yes' } else { 'no' })) }
                if ($rrState -cne 'own') { Set-RrHalt ('not_own_db_' + $rrState) }
                else {
                    $rrOther = @(Get-RrListen $Port | Where-Object { [int]$_.OwningProcess -ne $rrPid })
                    Write-Output ('R2_port_other_owner_count=' + $rrOther.Count)
                    if ($rrOther.Count -gt 0) { Set-RrHalt 'port_listened_by_other_process' }
                    $rrNonLoop = @(Get-RrListen $Port | Where-Object { [string]$_.LocalAddress -cne '127.0.0.1' })
                    Write-Output ('R2_port_nonloopback_count=' + $rrNonLoop.Count)
                }
            }
        }
    } catch { Write-RrErr 'R2' $_; Set-RrHalt 'condition_check' }
}

# ---- R3 : 끄기 (그 pid 하나만) ----
if (-not $rrHalt) {
    try {
        $rrAdmin = $null
        foreach ($rrAn in @('mariadb-admin.exe', 'mysqladmin.exe')) { $rrAp = Join-Path $MariaBin $rrAn; if ((-not $rrAdmin) -and (Test-Path -LiteralPath $rrAp -PathType Leaf)) { $rrAdmin = $rrAp } }
        if ($rrAdmin) {
            $rrAOut = 0
            $rrAErr = 0
            $rrAErrFirst = 'none'
            & $rrAdmin '--no-defaults' '--host=127.0.0.1' ('--port=' + $Port) '--protocol=TCP' '--user=root' '--skip-ssl-verify-server-cert' '--connect-timeout=5' 'shutdown' 2>&1 | ForEach-Object {
                if ($_ -is [System.Management.Automation.ErrorRecord]) {
                    if ($rrAErr -eq 0) { $rrAErrFirst = [string](@(([string]$_).Trim().Split(' '))[0]) }
                    $rrAErr++
                } else { $rrAOut++ }
            }
            Write-Output ('R3_admin_shutdown_exit=' + $LASTEXITCODE)
            Write-Output ('R3_admin_stdout_lines=' + $rrAOut + ' stderr_lines=' + $rrAErr + ' first=' + $rrAErrFirst)
        } else { Write-Output 'R3_admin=none' }
        for ($rrI = 1; $rrI -le $WaitSec; $rrI++) {
            Start-Sleep -Seconds 1
            if (-not (Get-Process -Id $rrPid -ErrorAction SilentlyContinue)) { $rrStopped = $true; Write-Output ('R3_db_gone_after_sec=' + $rrI); break }
        }
        if (-not $rrStopped) {
            $rrState2 = Test-RrOwnDb $rrPid
            Write-Output ('R3_state_before_force=' + $rrState2)
            if ($rrState2 -ceq 'own') {
                Stop-Process -Id $rrPid -Force -ErrorAction SilentlyContinue
                for ($rrJ = 1; $rrJ -le 10; $rrJ++) {
                    Start-Sleep -Seconds 1
                    if (-not (Get-Process -Id $rrPid -ErrorAction SilentlyContinue)) { $rrStopped = $true; break }
                }
                Write-Output ('R3_db_forced=yes gone=' + $rrStopped)
            } elseif ($rrState2 -ceq 'gone') { $rrStopped = $true; Write-Output 'R3_db_gone_late=yes' }
            else { Set-RrHalt ('force_refused_' + $rrState2) }
        }
        if (-not $rrStopped) { Set-RrHalt 'db_not_stopped' }
    } catch { Write-RrErr 'R3' $_; Set-RrHalt 'stop' }
}

# ---- R4 : 3317 듣기 0 확인 (0 이 아니면 지우지 않음) ----
if (-not $rrHalt) {
    try {
        $rrLeft = -1
        for ($rrK = 1; $rrK -le 10; $rrK++) {
            $rrLeft = @(Get-RrListen $Port).Count
            if ($rrLeft -eq 0) { break }
            Start-Sleep -Seconds 1
        }
        Write-Output ('R4_port_listen_after=' + $rrLeft)
        if ($rrLeft -ne 0) { Set-RrHalt 'port_still_listening' }
    } catch { Write-RrErr 'R4' $_; Set-RrHalt 'port_check' }
}

# ---- R5 : 지우기 (Root\db , run\mariadbd.pid 둘뿐) ----
if (-not $rrHalt) {
    foreach ($rrDel in @(@{ K = 'dbdir'; P = $rrDbDir; R = $true }, @{ K = 'pidfile'; P = $rrPidFile; R = $false })) {
        try {
            if (Test-Path -LiteralPath $rrDel.P) {
                if ($rrDel.R) { Remove-Item -LiteralPath $rrDel.P -Recurse -Force -ErrorAction Stop } else { Remove-Item -LiteralPath $rrDel.P -Force -ErrorAction Stop }
                Write-Output ('R5_' + $rrDel.K + '_removed=' + $(if (Test-Path -LiteralPath $rrDel.P) { 'no' } else { 'yes' }))
                if (Test-Path -LiteralPath $rrDel.P) { Set-RrHalt ('remove_left_' + $rrDel.K) }
            } else { Write-Output ('R5_' + $rrDel.K + '=absent') }
        } catch { Write-RrErr ('R5_' + $rrDel.K) $_ }
    }
} else { Write-Output 'R5_remove=skipped' }

# ---- R6 : 실행 뒤 상태 (고객 설치본 , 남길 폴더 = 전과 같아야 함) ----
try {
    $rr3306CountAfter = @(Get-RrListen 3306).Count
    $rr3306AddrAfter = Get-RrAddrs 3306
    $rrSvcAfter = Get-RrSvcState
    Write-Output ('R6_3306_listen_count=' + $rr3306CountAfter)
    Write-Output ('R6_3306_listen_addrs=' + $rr3306AddrAfter)
    Write-Output ('R6_svc_MariaDB=' + $rrSvcAfter)
    $rr3306Same = (($rr3306CountAfter -eq $rr3306CountBefore) -and ($rr3306AddrAfter -ceq $rr3306AddrBefore))
    Write-Output ('R6_3306_same=' + $(if ($rr3306Same) { 'yes' } else { 'no' }))
    Write-Output ('R6_svc_same=' + $(if ($rrSvcAfter -ceq $rrSvcBefore) { 'yes' } else { 'no' }))
    $rrKeepAfter = (@($rrKeep | ForEach-Object { $_ + ':' + $(if (Test-Path -LiteralPath (Join-Path $rrFullRoot $_)) { 'yes' } else { 'no' }) }) -join ',')
    Write-Output ('R6_keep=' + $rrKeepAfter)
    Write-Output ('R6_keep_same=' + $(if ($rrKeepAfter -ceq $rrKeepBefore) { 'yes' } else { 'no' }))
    Write-Output ('R6_dbdir_exists=' + $(if (Test-Path -LiteralPath $rrDbDir) { 'yes' } else { 'no' }))
    Write-Output ('R6_pidfile_exists=' + $(if (Test-Path -LiteralPath $rrPidFile -PathType Leaf) { 'yes' } else { 'no' }))
    Write-Output ('R6_port_listen_count=' + @(Get-RrListen $Port).Count)
    Write-Output ('R6_proc_mariadbd_count=' + @(Get-Process -Name 'mariadbd' -ErrorAction SilentlyContinue).Count)
    if (-not $rr3306Same) { Set-RrHalt 'customer_3306_changed' }
    if ($rrSvcAfter -cne $rrSvcBefore) { Set-RrHalt 'customer_service_changed' }
    if ($rrKeepAfter -cne $rrKeepBefore) { Set-RrHalt 'keep_folders_changed' }
} catch { Write-RrErr 'R6' $_ }

$rrCode = 'OK'
if ($rrHalt) { $rrCode = 'HALT' }
if ($rrErrCount -gt 0) { $rrCode = 'ERR' }
Write-Output ('R_stopped=' + $rrStopped)
Write-Output ('ERR_count=' + $rrErrCount)
Write-Output ('HALT_final=' + $rrHalt + ' reasons=' + $(if ($rrHaltReasons.Count -gt 0) { $rrHaltReasons -join ',' } else { 'none' }))
Write-Output ('DONE exit=0 code=' + $rrCode)
