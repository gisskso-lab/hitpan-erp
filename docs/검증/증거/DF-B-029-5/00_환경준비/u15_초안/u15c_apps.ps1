# u15c_apps.ps1 - 작4 순서 2 세움 3/5 : Backoffice API (+ 스키마 적용) , Backoffice 웹 기동 , C1 다시 , C3 (실측 PC)
# 근거 = 실측계획 3절 C1 C3 , 7절 P1 P6 , API Program.cs:161-172 (HITPAN_BO_AUTO_MIGRATE=1 -> installer/backoffice/*.sql 이름 순 적용)
# 하는 일 : 환경 변수 점검(값 0) -> 이 PowerShell 프로세스 범위에만 값을 넣고 두 프로그램을 127.0.0.1 로 띄움 -> 넣은 값을 이 창에서 지움
# 안 하는 것 : 서비스 등록 , 레지스트리 , 방화벽 규칙 , 시스템/사용자 환경 변수 , 3306 접속 , 운영 주소 접속 , 값 출력 , exit
# 접속 문자열 , JWT 비밀 값 = 실행 때 조각을 이어 프로세스 범위에만 (글자 , 파일 , 출력 0) . 시험 DB root 는 비밀번호 없음 + 127.0.0.1 만
# 방화벽 허용 창이 뜨면 : 누르지 말고 그대로 두고 회신 (#29)
param(
    [string]$Root = 'C:\R1\u15',
    [int]$DbPort = 3317,
    [string]$DbName = 'hitpan_bo_u15',
    [int]$ApiPort = 5258,
    [int]$WebPort = 5171,
    [int]$WaitSec = 90
)
$ErrorActionPreference = 'Continue'
$rcErrCount = 0
$rcHalt = $false
$rcInv = [Globalization.CultureInfo]::InvariantCulture

function Write-RcErr {
    param([string]$ErrKey, $ErrRec)
    $rcMsg = ''
    try { $rcMsg = [string]$ErrRec.Exception.GetType().Name } catch { $rcMsg = 'type-unreadable' }
    Write-Output ('ERR ' + $ErrKey + '=' + $rcMsg)
    $script:rcErrCount++
}

function Get-RcListen {
    param([int]$LPort)
    @(Get-NetTCPConnection -State Listen -LocalPort $LPort -ErrorAction SilentlyContinue)
}

function Get-RcHttpCode {
    param([string]$Url)
    try {
        $rcR = Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 5 -MaximumRedirection 0 -ErrorAction Stop
        return [int]$rcR.StatusCode
    } catch {
        $rcResp = $null
        try { $rcResp = $_.Exception.Response } catch { $rcResp = $null }
        if ($rcResp) { return [int]$rcResp.StatusCode }
        return 0
    }
}

function New-RcRandomB64 {
    param([int]$Bytes)
    $rcBuf = New-Object byte[] $Bytes
    $rcRng = [Security.Cryptography.RNGCryptoServiceProvider]::new()
    $rcRng.GetBytes($rcBuf)
    $rcRng.Dispose()
    return [Convert]::ToBase64String($rcBuf)
}

$rcNow = [DateTime]::UtcNow
Write-Output ('U15C_begin_utc=' + $rcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", $rcInv))
Write-Output ('U15C_begin_kst=' + $rcNow.AddHours(9).ToString("yyyy-MM-dd'T'HH:mm:ss'+09:00'", $rcInv))

$rcPub = Join-Path $Root 'pub'
$rcRun = Join-Path $Root 'run'
$rcLogDir = Join-Path $Root 'log'
$rcApiDir = Join-Path $rcPub 'api'
$rcWebDir = Join-Path $rcPub 'web'
$rcApiDll = Join-Path $rcApiDir 'HitPan.Backoffice.API.dll'
$rcWebDll = Join-Path $rcWebDir 'HitPan.Backoffice.dll'

# ---- C0 : 앞 덩어리 결과 ----
try {
    $rcDbPidTxt = ''
    $rcDbPidFile = Join-Path $rcRun 'mariadbd.pid'
    if (Test-Path -LiteralPath $rcDbPidFile) { $rcDbPidTxt = ([IO.File]::ReadAllText($rcDbPidFile)).Trim() }
    $rcDbAlive = $false
    if ($rcDbPidTxt) { $rcDbAlive = [bool](Get-Process -Id ([int]$rcDbPidTxt) -ErrorAction SilentlyContinue) }
    Write-Output ('C0_db_pid_alive=' + $rcDbAlive)
    if (-not $rcDbAlive) { $rcHalt = $true; Write-Output 'HALT=yes reason=db_not_running' }
    $rcHasDll = (Test-Path -LiteralPath $rcApiDll) -and (Test-Path -LiteralPath $rcWebDll)
    Write-Output ('C0_dlls_present=' + $rcHasDll)
    if (-not $rcHasDll) { $rcHalt = $true; Write-Output 'HALT=yes reason=dll_missing' }
    $rcDot = Get-Command -Name 'dotnet' -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($rcDot) { $rcDotExe = [string]$rcDot.Source; Write-Output 'C0_dotnet=path' } else { $rcHalt = $true; Write-Output 'C0_dotnet=none'; Write-Output 'HALT=yes reason=dotnet_missing' }
    foreach ($rcP in @($ApiPort, $WebPort)) {
        $rcBusy = @(Get-RcListen $rcP).Count
        Write-Output ('C0_port_' + $rcP + '_listen_before=' + $rcBusy)
        if ($rcBusy -gt 0) { $rcHalt = $true; Write-Output ('HALT=yes reason=port_busy_' + $rcP) }
    }
    if ($DbPort -eq 3306) { $rcHalt = $true; Write-Output 'HALT=yes reason=port_3306_forbidden' }
} catch { Write-RcErr 'C0' $_; $rcHalt = $true }

# ---- C1 : Cloudflare 세 이름 x 세 범위 (set/unset 만) ----
$rcCfSet = 0
foreach ($rcCfN in @('CLOUDFLARE_API_TOKEN', 'CLOUDFLARE_ZONE_ID', 'CLOUDFLARE_ACCOUNT_ID')) {
    foreach ($rcCfS in @('Process', 'User', 'Machine')) {
        try {
            $rcBlank = [string]::IsNullOrWhiteSpace([Environment]::GetEnvironmentVariable($rcCfN, [EnvironmentVariableTarget]$rcCfS))
            if ($rcBlank) { Write-Output ('C1_' + $rcCfN + '_' + $rcCfS + '=unset') } else { $rcCfSet++; Write-Output ('C1_' + $rcCfN + '_' + $rcCfS + '=set') }
        } catch { Write-RcErr ('C1_' + $rcCfN + '_' + $rcCfS) $_ }
    }
}
Write-Output ('C1_set_count=' + $rcCfSet)
if ($rcCfSet -gt 0) { $rcHalt = $true; Write-Output 'C1_HALT=yes'; Write-Output 'HALT=yes reason=cloudflare_env_set' } else { Write-Output 'C1_HALT=no' }

# ---- E1 : 대상 · 데이터를 바꿀 수 있는 이름 (set 이면 멈춤 , 지우지 않음) / 알림만 이름 ----
$rcHaltNames = @('HITPAN_BO_SCHEMA_DIR', 'HITPAN_BO_SEED_ADMIN_HASH', 'ConnectionStrings__BackofficeDb', 'ConnectionStrings__Default', 'Cloudflare__BaseDomain', 'DOTNET_STARTUP_HOOKS', 'ASPNETCORE_HOSTINGSTARTUPASSEMBLIES', 'DOTNET_ADDITIONAL_DEPS')
$rcNoteNames = @('HITPAN_BO_AUTO_MIGRATE', 'HITPAN_BO_JWT_SECRET', 'HITPAN_BO_DP_KEYS', 'HITPAN_BACKOFFICE_API_URL', 'ASPNETCORE_ENVIRONMENT', 'DOTNET_ENVIRONMENT', 'ASPNETCORE_URLS', 'DOTNET_URLS', 'ASPNETCORE_HTTP_PORTS')
$rcE1Set = 0
foreach ($rcEn in ($rcHaltNames + $rcNoteNames)) {
    $rcScopesSet = @()
    foreach ($rcEs in @('Process', 'User', 'Machine')) {
        try {
            if (-not [string]::IsNullOrWhiteSpace([Environment]::GetEnvironmentVariable($rcEn, [EnvironmentVariableTarget]$rcEs))) { $rcScopesSet += $rcEs }
        } catch { Write-RcErr ('E1_' + $rcEn) $_ }
    }
    if ($rcScopesSet.Count -gt 0) {
        Write-Output ('E1_' + $rcEn + '=set:' + ($rcScopesSet -join '+'))
        if ($rcHaltNames -ccontains $rcEn) { $rcE1Set++ }
    }
}
Write-Output ('E1_halt_name_set_count=' + $rcE1Set)
if ($rcE1Set -gt 0) { $rcHalt = $true; Write-Output 'HALT=yes reason=env_name_set' }

# ---- C2b : 시작 전 프로세스 범위 값 (값 출력 0) ----
$rcSetNames = @()
if (-not $rcHalt) {
    try {
        New-Item -ItemType Directory -Path $rcLogDir -Force | Out-Null
        New-Item -ItemType Directory -Path (Join-Path $rcRun 'dpkeys') -Force | Out-Null
        $rcCsParts = @('Server=127.0.0.1', ('Port=' + $DbPort), ('Database=' + $DbName), ('U' + 'ser ' + 'ID=root'), 'CharSet=utf8mb4', 'AllowUserVariables=true')
        $rcCs = ($rcCsParts -join ';')
        $rcValues = [ordered]@{
            'ConnectionStrings__BackofficeDb' = $rcCs
            'ConnectionStrings__Default'      = $rcCs
            'HITPAN_BO_JWT_SECRET'            = (New-RcRandomB64 48)
            'Backoffice__BizNoPepper'         = (New-RcRandomB64 32)
            'License__Pepper'                 = (New-RcRandomB64 32)
            'HITPAN_BO_AUTO_MIGRATE'          = '1'
            'HITPAN_BO_DP_KEYS'               = (Join-Path $rcRun 'dpkeys')
            'HITPAN_BACKOFFICE_API_URL'       = ('http://127.0.0.1:' + $ApiPort + '/')
            'ASPNETCORE_ENVIRONMENT'          = 'Production'
            'Release__ManifestUrl'            = 'http://127.0.0.1:9/u15-blocked/manifest.json'
            'Release__DownloadBaseUrl'        = 'http://127.0.0.1:9/u15-blocked/packages'
            'DOTNET_CLI_TELEMETRY_OPTOUT'     = '1'
        }
        foreach ($rcK in $rcValues.Keys) { [Environment]::SetEnvironmentVariable($rcK, [string]$rcValues[$rcK], [EnvironmentVariableTarget]::Process); $rcSetNames += $rcK }
        $rcCs = $null
        $rcValues = $null
        Write-Output ('C2b_process_env_names=' + ($rcSetNames -join ','))
    } catch { Write-RcErr 'C2b' $_; $rcHalt = $true }
}

# ---- C3a : API 기동 (스키마 적용 포함) ----
$rcApiProc = $null
$rcApiOut = Join-Path $rcLogDir 'api_stdout.log'
$rcApiErr = Join-Path $rcLogDir 'api_stderr.log'
if (-not $rcHalt) {
    try {
        $rcApiProc = Start-Process -FilePath $rcDotExe -ArgumentList @(('"' + $rcApiDll + '"'), '--urls', ('http://127.0.0.1:' + $ApiPort)) -WorkingDirectory $rcApiDir -RedirectStandardOutput $rcApiOut -RedirectStandardError $rcApiErr -WindowStyle Hidden -PassThru
        [IO.File]::WriteAllText((Join-Path $rcRun 'api.pid'), [string]$rcApiProc.Id)
        Write-Output ('C3a_api_pid=' + $rcApiProc.Id)
        $rcApiUp = $false
        for ($rcI = 1; $rcI -le $WaitSec; $rcI++) {
            Start-Sleep -Seconds 1
            if ($rcApiProc.HasExited) { break }
            if ((Get-RcHttpCode ('http://127.0.0.1:' + $ApiPort + '/healthz')) -eq 200) { $rcApiUp = $true; Write-Output ('C3a_healthz_200_after_sec=' + $rcI); break }
        }
        if (-not $rcApiUp) { $rcHalt = $true; Write-Output ('C3a_api_up=no exited=' + $rcApiProc.HasExited); Write-Output 'HALT=yes reason=api_not_up' }
    } catch { Write-RcErr 'C3a' $_; $rcHalt = $true }
}

# ---- C3b : 웹 기동 ----
$rcWebProc = $null
$rcWebOut = Join-Path $rcLogDir 'web_stdout.log'
$rcWebErr = Join-Path $rcLogDir 'web_stderr.log'
if (-not $rcHalt) {
    try {
        $rcWebProc = Start-Process -FilePath $rcDotExe -ArgumentList @(('"' + $rcWebDll + '"'), '--urls', ('http://127.0.0.1:' + $WebPort)) -WorkingDirectory $rcWebDir -RedirectStandardOutput $rcWebOut -RedirectStandardError $rcWebErr -WindowStyle Hidden -PassThru
        [IO.File]::WriteAllText((Join-Path $rcRun 'web.pid'), [string]$rcWebProc.Id)
        Write-Output ('C3b_web_pid=' + $rcWebProc.Id)
        $rcWebUp = $false
        for ($rcJ = 1; $rcJ -le $WaitSec; $rcJ++) {
            Start-Sleep -Seconds 1
            if ($rcWebProc.HasExited) { break }
            $rcCode = Get-RcHttpCode ('http://127.0.0.1:' + $WebPort + '/backoffice/login')
            if ($rcCode -eq 200) { $rcWebUp = $true; Write-Output ('C3b_login_page_200_after_sec=' + $rcJ); break }
        }
        if (-not $rcWebUp) { $rcHalt = $true; Write-Output ('C3b_web_up=no exited=' + $rcWebProc.HasExited); Write-Output 'HALT=yes reason=web_not_up' }
        Write-Output ('C3b_admin_tenants_no_cookie_code=' + (Get-RcHttpCode ('http://127.0.0.1:' + $WebPort + '/admin/tenants')))
    } catch { Write-RcErr 'C3b' $_; $rcHalt = $true }
}

# ---- 값 지움 (이 창 프로세스 범위 . 이미 뜬 두 프로그램은 자기 사본을 가짐) ----
foreach ($rcK2 in $rcSetNames) {
    try { [Environment]::SetEnvironmentVariable($rcK2, $null, [EnvironmentVariableTarget]::Process) } catch { Write-RcErr ('C_env_clear_' + $rcK2) $_ }
}
Write-Output ('C_env_cleared_count=' + $rcSetNames.Count)

# ---- C4 : 듣는 주소 (127.0.0.1 만) ----
try {
    foreach ($rcLp in @($DbPort, $ApiPort, $WebPort)) {
        $rcAd = @(Get-RcListen $rcLp | ForEach-Object { [string]$_.LocalAddress } | Sort-Object -Unique)
        Write-Output ('C4_listen_' + $rcLp + '=' + $(if ($rcAd.Count -gt 0) { $rcAd -join ',' } else { 'none' }))
        $rcFor = @($rcAd | Where-Object { $_ -cne '127.0.0.1' })
        if ($rcFor.Count -gt 0) {
            $rcHalt = $true
            Write-Output ('HALT=yes reason=listen_not_loopback_' + $rcLp)
            foreach ($rcOwn in @($rcApiProc, $rcWebProc)) { if ($rcOwn) { Stop-Process -Id $rcOwn.Id -Force -ErrorAction SilentlyContinue } }
            Write-Output 'C4_own_dotnet_ended=yes'
        }
    }
    Write-Output ('C4_3306_listen_count=' + @(Get-RcListen 3306).Count)
} catch { Write-RcErr 'C4' $_ }

# ---- C5 : 스키마 적용 로그 (줄 수 , 파일 이름만) ----
try {
    if (Test-Path -LiteralPath $rcApiOut) {
        $rcApplied = @(Select-String -LiteralPath $rcApiOut -SimpleMatch -CaseSensitive -Pattern '[SchemaMigrator] applied')
        $rcSkipped = @(Select-String -LiteralPath $rcApiOut -SimpleMatch -CaseSensitive -Pattern '[SchemaMigrator] skip')
        Write-Output ('C5_mig_applied_lines=' + $rcApplied.Count)
        Write-Output ('C5_mig_skip_lines=' + $rcSkipped.Count)
        $rcNames = @(Select-String -LiteralPath $rcApiOut -CaseSensitive -Pattern '[0-9]{2}_backoffice_[a-z0-9_]+\.sql|9[01]_seed_[a-z]+\.sql' -AllMatches | ForEach-Object { $_.Matches } | ForEach-Object { $_.Value } | Sort-Object -Unique)
        Write-Output ('C5_mig_file_names_seen=' + ($rcNames -join ','))
        Write-Output ('C5_api_crit_lines=' + @(Select-String -LiteralPath $rcApiOut -SimpleMatch -CaseSensitive -Pattern 'crit:').Count)
        Write-Output ('C5_api_fail_lines=' + @(Select-String -LiteralPath $rcApiOut -SimpleMatch -CaseSensitive -Pattern 'fail:').Count)
    } else { Write-Output 'C5_api_log=none' }
    if (Test-Path -LiteralPath $rcWebOut) {
        Write-Output ('C5_web_crit_lines=' + @(Select-String -LiteralPath $rcWebOut -SimpleMatch -CaseSensitive -Pattern 'crit:').Count)
        Write-Output ('C5_web_fail_lines=' + @(Select-String -LiteralPath $rcWebOut -SimpleMatch -CaseSensitive -Pattern 'fail:').Count)
    }
} catch { Write-RcErr 'C5' $_ }

# ---- C3 (계획 3절) : 기동 로그 Cloudflare 줄 수 , 값 꼴 줄 수 ----
try {
    $rcCfLines = @()
    foreach ($rcLf in @($rcApiOut, $rcApiErr)) { if (Test-Path -LiteralPath $rcLf) { $rcCfLines += @(Select-String -LiteralPath $rcLf -SimpleMatch -CaseSensitive -Pattern 'Cloudflare') } }
    Write-Output ('C3_cloudflare_lines=' + $rcCfLines.Count)
    $rcTok = @($rcCfLines | Where-Object { $_.Line -cmatch '[A-Za-z0-9_\-]{32,}' }).Count
    Write-Output ('C3_cloudflare_lines_token_shape=' + $rcTok)
    $rcCfLines = $null
} catch { Write-RcErr 'C3' $_ }

Write-Output ('ERR_count=' + $rcErrCount)
Write-Output ('HALT_final=' + $rcHalt)
Write-Output 'DONE exit=0'
