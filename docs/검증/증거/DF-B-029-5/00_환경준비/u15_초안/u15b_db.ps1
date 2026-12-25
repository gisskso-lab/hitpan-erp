# u15b_db.ps1 - 작4 순서 2 세움 2/5 : 시험 전용 MariaDB 프로세스 (별 datadir , 별 포트 , 127.0.0.1 만) + 빈 DB 하나 (실측 PC)
# 근거 = 실측계획 2절 후보 c , 7절 P1 (서비스 등록 0 , 로컬호스트만 , 방화벽 창이 뜨면 그 자리 멈춤)
# 하는 일 : 이미 깔린 MariaDB 11.4 실행 파일로 Root\db\data 를 새로 초기화 -> 일반 프로세스로 띄움 -> 빈 DB 를 만든다
# 안 하는 것 : 서비스 등록(--service 0) , 레지스트리 , 방화벽 규칙 , DNS , 시스템 환경 변수 , 3306 접속 , 고객 설치본 datadir 접근 , exit
# 모든 클라이언트 호출 = --no-defaults 첫 인자 + 127.0.0.1 + 이 덩어리의 포트만 (고객 설치본 my.ini 를 읽지 않음)
# 방화벽 허용 창이 뜨면 : 누르지 말고 그대로 두고 회신 (이 덩어리는 창을 알 수 없음 . 창 = 대표 손 , #29)
# 고침 12-23 (u15b 첫 실행 HALT reason=q1) : 클라이언트 stderr 를 stdout 과 나눠 받음 (파싱 = stdout 만 , stderr = 줄 수 + 첫 단어만 찍음)
#   + 클라이언트에 --skip-ssl-verify-server-cert (11.4 클라이언트가 비밀번호 없는 TCP 로그인에 찍는 경고를 없앰 . 시험 서버 127.0.0.1 , 비밀번호 없음 , 설계 Q3)
#   + 3306 듣는 주소 목록 , 전후 같음 칸 . 옛 줄은 지우지 않고 주석으로 남김 (#1)
# 고침2 12-23 (고친 판 eab656dd 도 HALT reason=q1 , stderr 0 , stdout 1 줄) : 클라이언트에 --raw 더함
#   (출력이 파이프면 클라이언트가 값 속 탭을 글자 \t , 역슬래시를 \\ 로 바꿔 냄 -> 탭 나누기 1 칸 , datadir 경로 거짓 no . 개발 PC 11.4.10 실물 바이트 관찰)
#   + 원격 사용자 목록 칸 B3_nonlocal_users (사용자@[호스트] 만 , 이 PC 이름은 =COMPUTERNAME 으로 가림 , 판정 안 바꿈)
param(
    [string]$Root = 'C:\R1\u15',
    [string]$MariaBin = 'C:\Program Files\MariaDB 11.4\bin',
    [int]$Port = 3317,
    [string]$DbName = 'hitpan_bo_u15',
    [int]$WaitSec = 60
)
$ErrorActionPreference = 'Continue'
$rbErrCount = 0
$rbHalt = $false
$rbInv = [Globalization.CultureInfo]::InvariantCulture

function Write-RbErr {
    param([string]$ErrKey, $ErrRec)
    $rbMsg = ''
    try { $rbMsg = [string]$ErrRec.Exception.GetType().Name } catch { $rbMsg = 'type-unreadable' }
    Write-Output ('ERR ' + $ErrKey + '=' + $rbMsg)
    $script:rbErrCount++
}

function Get-RbFirstExe {
    param([string[]]$Names)
    foreach ($rbN in $Names) {
        $rbP = Join-Path $MariaBin $rbN
        if (Test-Path -LiteralPath $rbP -PathType Leaf) { return $rbP }
    }
    return $null
}

function Invoke-RbSql {
    param([string]$Sql, [string]$Db = '')
    # $rbArgs = @('--no-defaults', '--host=127.0.0.1', ('--port=' + $Port), '--protocol=TCP', '--user=root', '--batch', '--skip-column-names', '--default-character-set=utf8mb4', '--connect-timeout=5')
    # $rbArgs = @('--no-defaults', '--host=127.0.0.1', ('--port=' + $Port), '--protocol=TCP', '--user=root', '--skip-ssl-verify-server-cert', '--batch', '--skip-column-names', '--default-character-set=utf8mb4', '--connect-timeout=5')
    $rbArgs = @('--no-defaults', '--host=127.0.0.1', ('--port=' + $Port), '--protocol=TCP', '--user=root', '--skip-ssl-verify-server-cert', '--batch', '--raw', '--skip-column-names', '--default-character-set=utf8mb4', '--connect-timeout=5')
    if ($Db) { $rbArgs += ('--database=' + $Db) }
    $rbArgs += ('--execute=' + $Sql)
    # $rbOut = @(& $script:rbClient @rbArgs 2>&1 | ForEach-Object { [string]$_ })
    $rbOutList = New-Object 'System.Collections.Generic.List[string]'
    $rbStdErrList = New-Object 'System.Collections.Generic.List[string]'
    & $script:rbClient @rbArgs 2>&1 | ForEach-Object {
        if ($_ -is [System.Management.Automation.ErrorRecord]) { $rbStdErrList.Add([string]$_) } else { $rbOutList.Add([string]$_) }
    }
    $script:rbLastExit = $LASTEXITCODE
    $script:rbLastStdErrLines = $rbStdErrList.Count
    $script:rbLastStdErrFirst = 'none'
    if ($rbStdErrList.Count -gt 0) {
        $rbW = @(([string]$rbStdErrList[0]).Trim().Split(' '))
        $script:rbLastStdErrFirst = [string]$rbW[0]
        if (-not ($script:rbStdErrFirstWords -ccontains $script:rbLastStdErrFirst)) { $script:rbStdErrFirstWords += $script:rbLastStdErrFirst }
    }
    $script:rbStdErrTotal += $rbStdErrList.Count
    $rbOut = @($rbOutList.ToArray())
    return $rbOut
}

function Get-RbListen {
    param([int]$LPort)
    @(Get-NetTCPConnection -State Listen -LocalPort $LPort -ErrorAction SilentlyContinue)
}

$rbNow = [DateTime]::UtcNow
Write-Output ('U15B_begin_utc=' + $rbNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", $rbInv))
Write-Output ('U15B_begin_kst=' + $rbNow.AddHours(9).ToString("yyyy-MM-dd'T'HH:mm:ss'+09:00'", $rbInv))
Write-Output ('B_port=' + $Port)
if ($Port -eq 3306) { $rbHalt = $true; Write-Output 'HALT=yes reason=port_3306_forbidden' }

$rbDbDir = Join-Path $Root 'db'
$rbData = Join-Path $rbDbDir 'data'
$rbRun = Join-Path $Root 'run'
$rbPidFile = Join-Path $rbRun 'mariadbd.pid'
$rbErrLog = Join-Path $rbDbDir 'mariadbd_err.log'
$rbClient = $null
$rbLastExit = 0
$rbLastStdErrLines = 0
$rbLastStdErrFirst = 'none'
$rbStdErrTotal = 0
$rbStdErrFirstWords = @()
$rb3306AddrBefore = ''

# ---- B0 : 실행 전 상태 ----
if (-not $rbHalt) {
    try {
        $rbInstall = Get-RbFirstExe @('mariadb-install-db.exe', 'mysql_install_db.exe')
        $rbServer = Get-RbFirstExe @('mariadbd.exe')
        $rbClient = Get-RbFirstExe @('mariadb.exe', 'mysql.exe')
        $rbAdmin = Get-RbFirstExe @('mariadb-admin.exe', 'mysqladmin.exe')
        Write-Output ('B0_installdb=' + $(if ($rbInstall) { Split-Path -Leaf $rbInstall } else { 'none' }))
        Write-Output ('B0_server=' + $(if ($rbServer) { Split-Path -Leaf $rbServer } else { 'none' }))
        Write-Output ('B0_client=' + $(if ($rbClient) { Split-Path -Leaf $rbClient } else { 'none' }))
        Write-Output ('B0_admin=' + $(if ($rbAdmin) { Split-Path -Leaf $rbAdmin } else { 'none' }))
        if (-not ($rbInstall -and $rbServer -and $rbClient)) { $rbHalt = $true; Write-Output 'HALT=yes reason=maria_exe_missing' }
        $rbProcBefore = @(Get-Process -Name 'mariadbd' -ErrorAction SilentlyContinue)
        Write-Output ('B0_proc_mariadbd_before=' + $rbProcBefore.Count)
        if ($rbProcBefore.Count -gt 0) { $rbHalt = $true; Write-Output 'HALT=yes reason=mariadbd_already_running' }
        # $rbL0 = Get-RbListen $Port
        $rbL0 = @(Get-RbListen $Port)
        Write-Output ('B0_port_listen_before=' + $rbL0.Count)
        if ($rbL0.Count -gt 0) { $rbHalt = $true; Write-Output 'HALT=yes reason=port_busy' }
        $rbHas3306 = @(Get-RbListen 3306).Count
        Write-Output ('B0_3306_listen_count=' + $rbHas3306)
        $rb3306AddrBefore = (@(Get-RbListen 3306 | ForEach-Object { [string]$_.LocalAddress } | Sort-Object -Unique -CaseSensitive) -join ',')
        Write-Output ('B0_3306_listen_addrs=' + $rb3306AddrBefore)
        $rbDataExists = Test-Path -LiteralPath $rbDbDir
        Write-Output ('B0_dbdir_exists_before=' + $rbDataExists)
        if ($rbDataExists) { $rbHalt = $true; Write-Output 'HALT=yes reason=dbdir_exists' }
    } catch { Write-RbErr 'B0' $_; $rbHalt = $true }
}

# ---- B1 : 새 datadir 초기화 (서비스 옵션 0 , root 원격 0) ----
if (-not $rbHalt) {
    try {
        New-Item -ItemType Directory -Path $rbDbDir -Force | Out-Null
        New-Item -ItemType Directory -Path $rbRun -Force | Out-Null
        $rbInitLog = Join-Path $rbDbDir 'install_db.log'
        & $rbInstall ('--datadir=' + $rbData) ('--port=' + $Port) *> $rbInitLog
        $rbInitExit = $LASTEXITCODE
        Write-Output ('B1_installdb_exit=' + $rbInitExit)
        Write-Output ('B1_installdb_log_lines=' + @(Get-Content -LiteralPath $rbInitLog -ErrorAction SilentlyContinue).Count)
        $rbIni = Join-Path $rbData 'my.ini'
        if (Test-Path -LiteralPath $rbIni -PathType Leaf) {
            $rbIniKeys = @(Get-Content -LiteralPath $rbIni | ForEach-Object {
                $rbT = $_.Trim()
                if ($rbT -like '`[*`]') { $rbT }
                elseif ($rbT -like '*=*') { ($rbT.Split('=')[0]).Trim() }
            })
            Write-Output ('B1_myini_keys=' + ($rbIniKeys -join ','))
        } else { Write-Output 'B1_myini_keys=none' }
        if ($rbInitExit -ne 0) { $rbHalt = $true; Write-Output 'HALT=yes reason=installdb_exit' }
    } catch { Write-RbErr 'B1' $_; $rbHalt = $true }
}

# ---- B2 : 일반 프로세스로 기동 (127.0.0.1 만) ----
$rbProc = $null
if (-not $rbHalt) {
    try {
        $rbIniPath = Join-Path $rbData 'my.ini'
        $rbSArgs = @()
        if (Test-Path -LiteralPath $rbIniPath -PathType Leaf) { $rbSArgs += ('--defaults-file=' + $rbIniPath) } else { $rbSArgs += '--no-defaults' }
        $rbSArgs += @(('--datadir=' + $rbData), ('--port=' + $Port), '--bind-address=127.0.0.1', '--skip-name-resolve', ('--log-error=' + $rbErrLog), '--innodb-buffer-pool-size=134217728')
        $rbProc = Start-Process -FilePath $rbServer -ArgumentList $rbSArgs -WorkingDirectory $rbDbDir -WindowStyle Hidden -PassThru
        [IO.File]::WriteAllText($rbPidFile, [string]$rbProc.Id)
        Write-Output ('B2_pid=' + $rbProc.Id)
        $rbUp = $false
        for ($rbI = 1; $rbI -le $WaitSec; $rbI++) {
            Start-Sleep -Seconds 1
            $rbLs = @(Get-RbListen $Port | Where-Object { $_.OwningProcess -eq $rbProc.Id })
            if ($rbLs.Count -gt 0) { $rbUp = $true; Write-Output ('B2_listen_after_sec=' + $rbI); break }
            if ($rbProc.HasExited) { break }
        }
        if (-not $rbUp) { $rbHalt = $true; Write-Output ('B2_up=no exited=' + $rbProc.HasExited); Write-Output 'HALT=yes reason=db_not_listening' }
        else {
            $rbAddrs = @(Get-RbListen $Port | ForEach-Object { [string]$_.LocalAddress } | Sort-Object -Unique)
            Write-Output ('B2_listen_addr=' + ($rbAddrs -join ','))
            $rbForeign = @($rbAddrs | Where-Object { $_ -cne '127.0.0.1' })
            if ($rbForeign.Count -gt 0) {
                $rbHalt = $true
                Write-Output 'HALT=yes reason=listen_not_loopback_only'
                Stop-Process -Id $rbProc.Id -Force -ErrorAction SilentlyContinue
                Write-Output 'B2_own_process_ended=yes'
            }
        }
    } catch { Write-RbErr 'B2' $_; $rbHalt = $true }
}

# ---- B3 : 서버 확인 + 빈 DB ----
if (-not $rbHalt) {
    try {
        $rbV = Invoke-RbSql 'SELECT CONCAT_WS(0x09, VERSION(), @@port, @@bind_address, @@skip_networking, @@character_set_server)'
        Write-Output ('B3_q1_exit=' + $rbLastExit)
        Write-Output ('B3_q1_stderr_lines=' + $rbLastStdErrLines + ' first=' + $rbLastStdErrFirst)
        Write-Output ('B3_q1_stdout_lines=' + @($rbV).Count)
        $rbF = ([string]($rbV | Select-Object -First 1)).Split("`t")
        if ($rbF.Count -ge 5) {
            Write-Output ('B3_version=' + $rbF[0])
            Write-Output ('B3_port=' + $rbF[1])
            Write-Output ('B3_bind_address=' + $rbF[2])
            Write-Output ('B3_skip_networking=' + $rbF[3])
            Write-Output ('B3_charset_server=' + $rbF[4])
            if ($rbF[1] -cne [string]$Port) { $rbHalt = $true; Write-Output 'HALT=yes reason=connected_wrong_port' }
        } else { $rbHalt = $true; Write-Output 'B3_q1_parse=no'; Write-Output 'HALT=yes reason=q1' }
        $rbDd = Invoke-RbSql 'SELECT @@datadir'
        $rbDdPath = ([string]($rbDd | Select-Object -First 1)).TrimEnd('\', '/')
        if ($rbDdPath.Replace('/', '\') -like ($rbData + '*')) { Write-Output 'B3_datadir_is_u15=yes' } else { $rbHalt = $true; Write-Output 'B3_datadir_is_u15=no'; Write-Output 'HALT=yes reason=datadir' }
        $rbU = Invoke-RbSql "SELECT COUNT(*) FROM mysql.user WHERE host NOT IN ('localhost','127.0.0.1','::1')"
        Write-Output ('B3_nonlocal_user_count=' + ([string]($rbU | Select-Object -First 1)))
        $rbUl = @(Invoke-RbSql "SELECT CONCAT(user, '@[', host, ']') FROM mysql.user WHERE host NOT IN ('localhost','127.0.0.1','::1') ORDER BY user, host")
        $rbPcName = [string]$env:COMPUTERNAME
        $rbUl2 = @($rbUl | ForEach-Object { $rbLn = [string]$_; if ($rbPcName.Length -gt 0) { $rbLn = $rbLn.Replace(('@[' + $rbPcName.ToLowerInvariant() + ']'), '@[=COMPUTERNAME]').Replace(('@[' + $rbPcName + ']'), '@[=COMPUTERNAME]') }; $rbLn })
        Write-Output ('B3_nonlocal_users=' + $(if ($rbUl2.Count -gt 0) { $rbUl2 -join ',' } else { 'none' }))
    } catch { Write-RbErr 'B3_check' $_; $rbHalt = $true }
}
if (-not $rbHalt) {
    try {
        $rbC = Invoke-RbSql ('CREATE DATABASE `' + $DbName + '` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci')
        Write-Output ('B3_create_db_exit=' + $rbLastExit)
        $rbS = Invoke-RbSql ("SELECT COUNT(*) FROM information_schema.schemata WHERE schema_name='" + $DbName + "'")
        Write-Output ('B3_db_exists=' + ([string]($rbS | Select-Object -First 1)))
        $rbT = Invoke-RbSql ("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='" + $DbName + "'")
        Write-Output ('B3_db_table_count=' + ([string]($rbT | Select-Object -First 1)))
    } catch { Write-RbErr 'B3_create' $_; $rbHalt = $true }
}

try {
    $rbAfter3306 = @(Get-RbListen 3306).Count
    Write-Output ('B9_3306_listen_count=' + $rbAfter3306)
    $rb3306AddrAfter = (@(Get-RbListen 3306 | ForEach-Object { [string]$_.LocalAddress } | Sort-Object -Unique -CaseSensitive) -join ',')
    Write-Output ('B9_3306_same_as_B0=' + $(if (($rbAfter3306 -eq $rbHas3306) -and ($rb3306AddrAfter -ceq $rb3306AddrBefore)) { 'yes' } else { 'no' }))
    $rbSvc = Get-Service -Name 'MariaDB' -ErrorAction SilentlyContinue
    if ($rbSvc) { Write-Output ('B9_svc_MariaDB=' + $(if ([string]$rbSvc.Status -ceq 'Running') { 'run' } else { 'other' })) } else { Write-Output 'B9_svc_MariaDB=none' }
} catch { Write-RbErr 'B9' $_ }

Write-Output ('B9_client_stderr_lines_total=' + $rbStdErrTotal + ' first_words=' + $(if ($rbStdErrFirstWords.Count -gt 0) { $rbStdErrFirstWords -join ',' } else { 'none' }))
Write-Output ('ERR_count=' + $rbErrCount)
Write-Output ('HALT_final=' + $rbHalt)
Write-Output 'DONE exit=0'
