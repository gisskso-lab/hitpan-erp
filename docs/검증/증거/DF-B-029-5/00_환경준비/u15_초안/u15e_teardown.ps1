# u15e_teardown.ps1 - 작4 순서 2 세움 5/5 : 끄기 + 시험 DB 통째 폐기 (실측 PC) . 시험 4 건 , 증거 운반이 끝난 뒤에만
# 근거 = 실측계획 4절 공통 (끝 = 시험 DB 프로세스 멈춤 , datadir 폐기 , 흔적 0) , 7절 P4 (시험 DB 통째 폐기)
# 하는 일 : 이 세움이 띄운 세 프로세스만 (pid 파일 + 이름 + 명령줄에 Root 경로) 끔 -> 포트 확인 -> datadir , dpkeys , 비밀 파일 폴더 지움
# 안 하는 것 : 고객 설치본 MariaDB 서비스 , 3306 , 다른 dotnet 프로세스 , 레지스트리 , 방화벽 , 서비스 , exit
# 로그 (Root\log) 는 남김 : 증거로 옮긴 뒤 -RemoveLogsAndPub 로 따로 지움
param(
    [string]$Root = 'C:\R1\u15',
    [string]$MariaBin = 'C:\Program Files\MariaDB 11.4\bin',
    [int]$DbPort = 3317,
    [int]$ApiPort = 5258,
    [int]$WebPort = 5171,
    [string]$SecretDir = '',
    [switch]$RemoveLogsAndPub
)
$ErrorActionPreference = 'Continue'
$reErrCount = 0
$reInv = [Globalization.CultureInfo]::InvariantCulture
if (-not $SecretDir) { $SecretDir = Join-Path $env:LOCALAPPDATA 'R1_u15_secret' }

function Write-ReErr {
    param([string]$ErrKey, $ErrRec)
    $reMsg = ''
    try { $reMsg = [string]$ErrRec.Exception.GetType().Name } catch { $reMsg = 'type-unreadable' }
    Write-Output ('ERR ' + $ErrKey + '=' + $reMsg)
    $script:reErrCount++
}

function Get-ReListen {
    param([int]$LPort)
    @(Get-NetTCPConnection -State Listen -LocalPort $LPort -ErrorAction SilentlyContinue)
}

function Test-ReOwnProcess {
    param([int]$ProcId, [string[]]$Names)
    $reP = Get-Process -Id $ProcId -ErrorAction SilentlyContinue
    if (-not $reP) { return 'gone' }
    if (-not ($Names -ccontains [string]$reP.ProcessName)) { return 'name_differs' }
    $reCim = Get-CimInstance -ClassName Win32_Process -Filter ('ProcessId=' + $ProcId) -ErrorAction SilentlyContinue
    $reCmd = ''
    if ($reCim) { $reCmd = [string]$reCim.CommandLine }
    if ($reCmd -like ('*' + $Root + '*')) { return 'own' }
    return 'cmdline_differs'
}

$reNow = [DateTime]::UtcNow
Write-Output ('U15E_begin_utc=' + $reNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", $reInv))
Write-Output ('U15E_begin_kst=' + $reNow.AddHours(9).ToString("yyyy-MM-dd'T'HH:mm:ss'+09:00'", $reInv))
if ($DbPort -eq 3306) { Write-Output 'HALT=yes reason=port_3306_forbidden' }
$reRun = Join-Path $Root 'run'

# ---- E1 : 웹 -> API 끄기 ----
foreach ($reItem in @(@{ K = 'web'; F = 'web.pid' }, @{ K = 'api'; F = 'api.pid' })) {
    try {
        $rePf = Join-Path $reRun $reItem.F
        if (-not (Test-Path -LiteralPath $rePf)) { Write-Output ('E1_' + $reItem.K + '=no_pid_file'); continue }
        $reId = [int](([IO.File]::ReadAllText($rePf)).Trim())
        $reState = Test-ReOwnProcess $reId @('dotnet')
        Write-Output ('E1_' + $reItem.K + '_state_before=' + $reState)
        if ($reState -ceq 'own') {
            Stop-Process -Id $reId -Force -ErrorAction SilentlyContinue
            Start-Sleep -Seconds 2
            Write-Output ('E1_' + $reItem.K + '_gone_after=' + (-not [bool](Get-Process -Id $reId -ErrorAction SilentlyContinue)))
        }
    } catch { Write-ReErr ('E1_' + $reItem.K) $_ }
}

# ---- E2 : 시험 DB 끄기 (먼저 정상 종료 , 30 초 안 끝나면 그 pid 만 강제) ----
try {
    $reDbPf = Join-Path $reRun 'mariadbd.pid'
    if (Test-Path -LiteralPath $reDbPf) {
        $reDbId = [int](([IO.File]::ReadAllText($reDbPf)).Trim())
        $reDbState = Test-ReOwnProcess $reDbId @('mariadbd')
        Write-Output ('E2_db_state_before=' + $reDbState)
        if ($reDbState -ceq 'own') {
            $reAdmin = $null
            foreach ($reAn in @('mariadb-admin.exe', 'mysqladmin.exe')) { $reAp = Join-Path $MariaBin $reAn; if ((-not $reAdmin) -and (Test-Path -LiteralPath $reAp -PathType Leaf)) { $reAdmin = $reAp } }
            if ($reAdmin) {
                & $reAdmin '--no-defaults' '--host=127.0.0.1' ('--port=' + $DbPort) '--protocol=TCP' '--user=root' '--connect-timeout=5' 'shutdown' *> $null
                Write-Output ('E2_admin_shutdown_exit=' + $LASTEXITCODE)
            } else { Write-Output 'E2_admin=none' }
            $reGone = $false
            for ($reI = 1; $reI -le 30; $reI++) {
                Start-Sleep -Seconds 1
                if (-not (Get-Process -Id $reDbId -ErrorAction SilentlyContinue)) { $reGone = $true; Write-Output ('E2_db_gone_after_sec=' + $reI); break }
            }
            if (-not $reGone) {
                Stop-Process -Id $reDbId -Force -ErrorAction SilentlyContinue
                Start-Sleep -Seconds 2
                Write-Output ('E2_db_forced=yes gone=' + (-not [bool](Get-Process -Id $reDbId -ErrorAction SilentlyContinue)))
            }
        }
    } else { Write-Output 'E2_db=no_pid_file' }
} catch { Write-ReErr 'E2' $_ }

# ---- E3 : 포트 , 남은 mariadbd ----
try {
    foreach ($reLp in @($DbPort, $ApiPort, $WebPort)) { Write-Output ('E3_listen_' + $reLp + '=' + @(Get-ReListen $reLp).Count) }
    Write-Output ('E3_proc_mariadbd_left=' + @(Get-Process -Name 'mariadbd' -ErrorAction SilentlyContinue).Count)
} catch { Write-ReErr 'E3' $_ }

# ---- E4 : 시험 DB 통째 폐기 + 비밀 파일 + dpkeys (모두 이 세움이 만든 폴더) ----
$reAnyLeft = @(Get-ReListen $DbPort).Count
foreach ($reDel in @(@{ K = 'db'; P = (Join-Path $Root 'db') }, @{ K = 'dpkeys'; P = (Join-Path $reRun 'dpkeys') }, @{ K = 'secret'; P = $SecretDir })) {
    try {
        if ($reDel.K -ceq 'db' -and $reAnyLeft -gt 0) { Write-Output 'E4_db=kept_port_still_listening'; continue }
        if (Test-Path -LiteralPath $reDel.P) {
            Remove-Item -LiteralPath $reDel.P -Recurse -Force
            Write-Output ('E4_' + $reDel.K + '_removed=' + (-not (Test-Path -LiteralPath $reDel.P)))
        } else { Write-Output ('E4_' + $reDel.K + '=absent') }
    } catch { Write-ReErr ('E4_' + $reDel.K) $_ }
}
if ($RemoveLogsAndPub) {
    foreach ($reDel2 in @('log', 'pub', 'run', 'in')) {
        try {
            $reP2 = Join-Path $Root $reDel2
            if (Test-Path -LiteralPath $reP2) { Remove-Item -LiteralPath $reP2 -Recurse -Force; Write-Output ('E4_' + $reDel2 + '_removed=' + (-not (Test-Path -LiteralPath $reP2))) }
        } catch { Write-ReErr ('E4_' + $reDel2) $_ }
    }
} else { Write-Output 'E4_logs_pub=kept' }

# ---- E5 : 고객 설치본 읽기 확인 (안 건드렸음) ----
try {
    Write-Output ('E5_3306_listen_count=' + @(Get-ReListen 3306).Count)
    $reSvc = Get-Service -Name 'MariaDB' -ErrorAction SilentlyContinue
    if ($reSvc) { Write-Output ('E5_svc_MariaDB=' + $(if ([string]$reSvc.Status -ceq 'Running') { 'run' } else { 'other' })) } else { Write-Output 'E5_svc_MariaDB=none' }
} catch { Write-ReErr 'E5' $_ }

Write-Output ('ERR_count=' + $reErrCount)
Write-Output 'DONE exit=0'
