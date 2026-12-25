# u15d_seed.ps1 - 작4 순서 2 세움 4/5 : 실측 전용 계정 (본사 1 , 대리점 1) + 시험 고객 행 적재 (실측 PC , 시험 DB 3317 만)
# 근거 = 실측계획 4절 L3-1 L3-3 L4-1 L4-2 실행 전 상태 , 7절 P4 (계정 = 시험 DB 안 새 계정 , 값 0) , P5 (직접 INSERT , 합성 값) , #13
# 하는 일 : 칸 확인(information_schema) -> 시험 행 SQL (tools\u15_test_rows.sql) -> 비밀번호를 이 PC 에서 무작위 8 자리로 만들어
#           사용자 프로필 아래 파일에만 둠 -> BCrypt 해시만 DB 에 넣음 -> 표지별 행 수
# 안 하는 것 : 비밀번호 , 해시 , 접속 문자열 출력 , 시드 관리자(91_seed_admin) 사용 , 3306 접속 , 운영 접속 , exit
# 고침 12-23 (u15b 첫 실행 HALT reason=q1 과 같은 꼴) : 클라이언트 stderr 를 stdout 과 나눠 받음 (파싱 = stdout 만 , stderr = 총 줄 수 + 첫 단어만)
#   + --skip-ssl-verify-server-cert (시험 서버 127.0.0.1 , 비밀번호 없음 , 설계 Q3) . 옛 줄은 주석으로 남김 (#1)
# 고침2 12-23 (u15b eab656dd HALT reason=q1 과 같은 뿌리) : --raw 더함 (파이프 출력에서 값 속 탭이 글자 \t 로 와서 D4 CONCAT_WS 두 곳이 parse_no 로 조용히 지나감)
param(
    [string]$Root = 'C:\R1\u15',
    [string]$MariaBin = 'C:\Program Files\MariaDB 11.4\bin',
    [int]$DbPort = 3317,
    [string]$DbName = 'hitpan_bo_u15',
    [int]$ApiPort = 5258,
    [string]$SecretDir = '',
    [string]$HqEmail = 'hq-u15@example.invalid',
    [string]$RsEmail = 'rs-u15@example.invalid',
    [switch]$SkipLoginCheck
)
$ErrorActionPreference = 'Continue'
$rdErrCount = 0
$rdHalt = $false
$rdInv = [Globalization.CultureInfo]::InvariantCulture
if (-not $SecretDir) { $SecretDir = Join-Path $env:LOCALAPPDATA 'R1_u15_secret' }

function Write-RdErr {
    param([string]$ErrKey, $ErrRec)
    $rdMsg = ''
    try { $rdMsg = [string]$ErrRec.Exception.GetType().Name } catch { $rdMsg = 'type-unreadable' }
    Write-Output ('ERR ' + $ErrKey + '=' + $rdMsg)
    $script:rdErrCount++
}

function Invoke-RdSql {
    param([string]$Sql)
    # $rdArgs = @('--no-defaults', '--host=127.0.0.1', ('--port=' + $DbPort), '--protocol=TCP', '--user=root', '--batch', '--skip-column-names', '--default-character-set=utf8mb4', '--connect-timeout=5', ('--database=' + $DbName), ('--execute=' + $Sql))
    # $rdArgs = @('--no-defaults', '--host=127.0.0.1', ('--port=' + $DbPort), '--protocol=TCP', '--user=root', '--skip-ssl-verify-server-cert', '--batch', '--skip-column-names', '--default-character-set=utf8mb4', '--connect-timeout=5', ('--database=' + $DbName), ('--execute=' + $Sql))
    $rdArgs = @('--no-defaults', '--host=127.0.0.1', ('--port=' + $DbPort), '--protocol=TCP', '--user=root', '--skip-ssl-verify-server-cert', '--batch', '--raw', '--skip-column-names', '--default-character-set=utf8mb4', '--connect-timeout=5', ('--database=' + $DbName), ('--execute=' + $Sql))
    # $rdOut = @(& $script:rdClient @rdArgs 2>&1 | ForEach-Object { [string]$_ })
    $rdOutList = New-Object 'System.Collections.Generic.List[string]'
    $rdStdErrList = New-Object 'System.Collections.Generic.List[string]'
    & $script:rdClient @rdArgs 2>&1 | ForEach-Object {
        if ($_ -is [System.Management.Automation.ErrorRecord]) { $rdStdErrList.Add([string]$_) } else { $rdOutList.Add([string]$_) }
    }
    $script:rdLastExit = $LASTEXITCODE
    if ($rdStdErrList.Count -gt 0) {
        $rdW = @(([string]$rdStdErrList[0]).Trim().Split(' '))
        if (-not ($script:rdStdErrFirstWords -ccontains [string]$rdW[0])) { $script:rdStdErrFirstWords += [string]$rdW[0] }
    }
    $script:rdStdErrTotal += $rdStdErrList.Count
    $rdOut = @($rdOutList.ToArray())
    return $rdOut
}

function New-RdDigits8 {
    $rdBuf = New-Object byte[] 8
    $rdRng = [Security.Cryptography.RNGCryptoServiceProvider]::new()
    $rdRng.GetBytes($rdBuf)
    $rdRng.Dispose()
    return (-join ($rdBuf | ForEach-Object { [string]($_ % 10) }))
}

function Get-RdLoginCode {
    param([string]$Path, [string]$Mail, [string]$Pw)
    $rdBody = (@{ email = $Mail; ('pass' + 'word') = $Pw } | ConvertTo-Json -Compress)
    try {
        $rdR = Invoke-WebRequest -Uri ('http://127.0.0.1:' + $ApiPort + $Path) -Method Post -ContentType 'application/json' -Body $rdBody -UseBasicParsing -TimeoutSec 10 -ErrorAction Stop
        $rdCode = [int]$rdR.StatusCode
        $rdR = $null
        return $rdCode
    } catch {
        $rdResp = $null
        try { $rdResp = $_.Exception.Response } catch { $rdResp = $null }
        if ($rdResp) { return [int]$rdResp.StatusCode }
        return 0
    } finally { $rdBody = $null }
}

$rdNow = [DateTime]::UtcNow
Write-Output ('U15D_begin_utc=' + $rdNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", $rdInv))
Write-Output ('U15D_begin_kst=' + $rdNow.AddHours(9).ToString("yyyy-MM-dd'T'HH:mm:ss'+09:00'", $rdInv))
if ($DbPort -eq 3306) { $rdHalt = $true; Write-Output 'HALT=yes reason=port_3306_forbidden' }

$rdClient = $null
foreach ($rdCn in @('mariadb.exe', 'mysql.exe')) { $rdCp = Join-Path $MariaBin $rdCn; if ((-not $rdClient) -and (Test-Path -LiteralPath $rdCp -PathType Leaf)) { $rdClient = $rdCp } }
$rdLastExit = 0
$rdStdErrTotal = 0
$rdStdErrFirstWords = @()
$rdTools = Join-Path $Root 'pub\tools'
$rdRowsSql = Join-Path $rdTools 'u15_test_rows.sql'
$rdBcrypt = Join-Path $rdTools 'BCrypt.Net-Next.dll'

# ---- D0 : 스키마 적용됨 , 계정 0 , 시험 행 0 ----
if (-not $rdHalt) {
    try {
        if (-not $rdClient) { $rdHalt = $true; Write-Output 'HALT=yes reason=client_missing' }
        $rdM = Invoke-RdSql 'SELECT COUNT(*) FROM _schema_migrations'
        Write-Output ('D0_schema_migrations_rows=' + ([string]($rdM | Select-Object -First 1)))
        $rdPa = Invoke-RdSql 'SELECT COUNT(*) FROM platform_admins'
        Write-Output ('D0_platform_admins_rows=' + ([string]($rdPa | Select-Object -First 1)))
        $rdTn = Invoke-RdSql 'SELECT COUNT(*) FROM tenants'
        Write-Output ('D0_tenants_rows=' + ([string]($rdTn | Select-Object -First 1)))
        if (([string]($rdPa | Select-Object -First 1)) -cne '0' -or ([string]($rdTn | Select-Object -First 1)) -cne '0') { $rdHalt = $true; Write-Output 'HALT=yes reason=db_not_empty' }
        if (Test-Path -LiteralPath $SecretDir) { $rdHalt = $true; Write-Output 'D0_secret_dir_exists_before=yes'; Write-Output 'HALT=yes reason=secret_dir_exists' } else { Write-Output 'D0_secret_dir_exists_before=no' }
    } catch { Write-RdErr 'D0' $_; $rdHalt = $true }
}

# ---- D1 : 칸 확인 (#13 · 이 덩어리와 시험 행 SQL 이 쓰는 칸) ----
if (-not $rdHalt) {
    try {
        $rdCols = @(
            'platform_admins.admin_id', 'platform_admins.email', 'platform_admins.password_hash', 'platform_admins.admin_name', 'platform_admins.role', 'platform_admins.is_active',
            'reseller_accounts.account_id', 'reseller_accounts.reseller_id', 'reseller_accounts.email', 'reseller_accounts.password_hash', 'reseller_accounts.account_name', 'reseller_accounts.role', 'reseller_accounts.is_active',
            'resellers.reseller_id', 'resellers.reseller_code', 'resellers.reseller_name', 'resellers.biz_no', 'resellers.ceo_name', 'resellers.contact_email', 'resellers.join_date', 'resellers.status',
            'tenants.tenant_id', 'tenants.platform_id', 'tenants.tenant_code', 'tenants.company_name', 'tenants.email', 'tenants.domain_alias', 'tenants.reseller_id', 'tenants.status', 'tenants.trial_ends_at', 'tenants.owner_email',
            'tenant_devices.device_id', 'tenant_devices.tenant_id', 'tenant_devices.device_type', 'tenant_devices.device_name', 'tenant_devices.fingerprint', 'tenant_devices.status', 'tenant_devices.registered_at',
            'tenant_etax_settings.tenant_id',
            'tenant_rewards.tenant_id', 'tenant_rewards.reward_type', 'tenant_rewards.reward_value', 'tenant_rewards.reason', 'tenant_rewards.granted_by',
            'serial_verify_attempts.tenant_id', 'serial_verify_attempts.submitted_hash', 'serial_verify_attempts.client_ip', 'serial_verify_attempts.client_fingerprint', 'serial_verify_attempts.result',
            'landing_signups.signup_token', 'landing_signups.biz_no_hash', 'landing_signups.company_name', 'landing_signups.email', 'landing_signups.phone', 'landing_signups.plan_type', 'landing_signups.desired_domain', 'landing_signups.agree_terms', 'landing_signups.agree_privacy', 'landing_signups.status', 'landing_signups.tenant_id',
            'tenant_payments.payment_id', 'tenant_payments.order_id', 'tenant_payments.signup_token', 'tenant_payments.payment_key', 'tenant_payments.amount', 'tenant_payments.method', 'tenant_payments.status', 'tenant_payments.approved_at', 'tenant_payments.approved_at_dt'
        )
        $rdIn = (($rdCols | ForEach-Object { "'" + $_ + "'" }) -join ',')
        $rdQ = "SELECT COUNT(*) FROM information_schema.columns WHERE table_schema='" + $DbName + "' AND CONCAT(table_name,'.',column_name) IN (" + $rdIn + ")"
        $rdFound = [string]((Invoke-RdSql $rdQ) | Select-Object -First 1)
        Write-Output ('D1_columns_expected=' + $rdCols.Count)
        Write-Output ('D1_columns_found=' + $rdFound)
        if ($rdFound -cne [string]$rdCols.Count) { $rdHalt = $true; Write-Output 'HALT=yes reason=column_mismatch' }
    } catch { Write-RdErr 'D1' $_; $rdHalt = $true }
}

# ---- D2 : 시험 행 (합성 값 SQL 파일 그대로) ----
if (-not $rdHalt) {
    try {
        Write-Output ('D2_rows_sql_sha256=' + (Get-FileHash -LiteralPath $rdRowsSql -Algorithm SHA256).Hash.ToLowerInvariant())
        $rdSrc = Invoke-RdSql ('source ' + $rdRowsSql.Replace('\', '/'))
        Write-Output ('D2_rows_sql_exit=' + $rdLastExit)
        Write-Output ('D2_rows_sql_out_lines=' + $rdSrc.Count)
        if ($rdLastExit -ne 0) { $rdHalt = $true; Write-Output 'HALT=yes reason=rows_sql' }
    } catch { Write-RdErr 'D2' $_; $rdHalt = $true }
}

# ---- D3 : 계정 (비밀번호 = 이 PC 무작위 8 자리 , 사용자 프로필 파일에만 , DB = 해시만) ----
$rdHqPw = $null
$rdRsPw = $null
if (-not $rdHalt) {
    try {
        Add-Type -Path $rdBcrypt
        New-Item -ItemType Directory -Path $SecretDir -Force | Out-Null
        $rdHqPw = New-RdDigits8
        $rdRsPw = New-RdDigits8
        $rdSecretFile = Join-Path $SecretDir 'u15_accounts.txt'
        [IO.File]::WriteAllText($rdSecretFile, ('hq_email=' + $HqEmail + "`n" + 'hq_p8=' + $rdHqPw + "`n" + 'rs_email=' + $RsEmail + "`n" + 'rs_p8=' + $rdRsPw + "`n"), (New-Object System.Text.UTF8Encoding($false)))
        Write-Output 'D3_secret_file_written=yes'
        $rdHqHash = [BCrypt.Net.BCrypt]::HashPassword($rdHqPw, 11)
        $rdRsHash = [BCrypt.Net.BCrypt]::HashPassword($rdRsPw, 11)
        Write-Output ('D3_hash_len=' + $rdHqHash.Length + ',' + $rdRsHash.Length)
        $rdAcctSql = Join-Path $SecretDir 'u15_accounts_insert.sql'
        $rdSqlText = "INSERT INTO platform_admins (admin_id, email, password_hash, admin_name, role, is_active) VALUES ('a15a0000-0000-4000-8000-0000000000a1', '" + $HqEmail + "', '" + $rdHqHash + "', 'U15 HQ MEASURE', 'super_admin', 1);`n" +
                     "INSERT INTO reseller_accounts (account_id, reseller_id, email, password_hash, account_name, role, is_active) VALUES ('a15a0000-0000-4000-8000-0000000000a2', 'a15a0000-0000-4000-8000-0000000000f1', '" + $RsEmail + "', '" + $rdRsHash + "', 'U15 RS MEASURE', 'reseller_admin', 1);`n"
        [IO.File]::WriteAllText($rdAcctSql, $rdSqlText, (New-Object System.Text.UTF8Encoding($false)))
        $rdSqlText = $null
        $rdHqHash = $null
        $rdRsHash = $null
        $rdA = Invoke-RdSql ('source ' + $rdAcctSql.Replace('\', '/'))
        Write-Output ('D3_accounts_sql_exit=' + $rdLastExit)
        Remove-Item -LiteralPath $rdAcctSql -Force
        Write-Output ('D3_accounts_sql_file_removed=' + (-not (Test-Path -LiteralPath $rdAcctSql)))
        if ($rdLastExit -ne 0) { $rdHalt = $true; Write-Output 'HALT=yes reason=accounts_sql' }
    } catch { Write-RdErr 'D3' $_; $rdHalt = $true }
}

# ---- D4 : 표지별 행 수 (id 출력 0) ----
try {
    $rdLabels = @(
        @{ L = 'ACT01'; T = 'a15a0000-0000-4000-8000-000000000001'; S = 'u15-sig-act01'; N = 'U15 SYNTH ACTIVE 01' },
        @{ L = 'TRL01'; T = 'a15a0000-0000-4000-8000-000000000002'; S = 'u15-sig-trl01'; N = 'U15 SYNTH TRIAL 01' }
    )
    foreach ($rdLb in $rdLabels) {
        $rdQ2 = "SELECT CONCAT_WS(0x09," +
            "(SELECT COUNT(*) FROM tenants WHERE tenant_id='" + $rdLb.T + "')," +
            "(SELECT IFNULL(MAX(status),'none') FROM tenants WHERE tenant_id='" + $rdLb.T + "')," +
            "(SELECT COUNT(*) FROM tenant_devices WHERE tenant_id='" + $rdLb.T + "')," +
            "(SELECT COUNT(*) FROM tenant_etax_settings WHERE tenant_id='" + $rdLb.T + "')," +
            "(SELECT COUNT(*) FROM tenant_rewards WHERE tenant_id='" + $rdLb.T + "')," +
            "(SELECT COUNT(*) FROM serial_verify_attempts WHERE tenant_id='" + $rdLb.T + "')," +
            "(SELECT COUNT(*) FROM tenant_payments WHERE signup_token='" + $rdLb.S + "')," +
            "(SELECT COUNT(*) FROM landing_signups WHERE company_name='" + $rdLb.N + "'))"
        $rdF = ([string]((Invoke-RdSql $rdQ2) | Select-Object -First 1)).Split("`t")
        if ($rdF.Count -ge 8) {
            Write-Output ('D4_' + $rdLb.L + ' tenants=' + $rdF[0] + ' status=' + $rdF[1] + ' devices=' + $rdF[2] + ' etax=' + $rdF[3] + ' rewards=' + $rdF[4] + ' serial_attempts=' + $rdF[5] + ' payments=' + $rdF[6] + ' signups=' + $rdF[7])
        } else { Write-Output ('D4_' + $rdLb.L + '=parse_no') }
    }
    $rdAc = ([string]((Invoke-RdSql "SELECT CONCAT_WS(0x09,(SELECT COUNT(*) FROM platform_admins),(SELECT COUNT(*) FROM platform_admins WHERE is_active=1 AND role='super_admin'),(SELECT COUNT(*) FROM resellers),(SELECT COUNT(*) FROM reseller_accounts WHERE is_active=1),(SELECT COUNT(*) FROM tenants),(SELECT COUNT(*) FROM tenants WHERE status='trial'))") | Select-Object -First 1)).Split("`t")
    if ($rdAc.Count -ge 6) { Write-Output ('D4_accounts platform_admins=' + $rdAc[0] + ' super_admin_active=' + $rdAc[1] + ' resellers=' + $rdAc[2] + ' reseller_accounts_active=' + $rdAc[3] + ' tenants_total=' + $rdAc[4] + ' tenants_trial=' + $rdAc[5]) }
} catch { Write-RdErr 'D4' $_ }

# ---- D5 : 계정이 실제로 들어가지나 (API 상태 코드만 , 응답 본문 · 토큰 버림) ----
if ((-not $rdHalt) -and (-not $SkipLoginCheck)) {
    try {
        Write-Output ('D5_admin_login_code=' + (Get-RdLoginCode '/api/backoffice/auth/admin/login' $HqEmail $rdHqPw))
        Write-Output ('D5_reseller_login_code=' + (Get-RdLoginCode '/api/backoffice/auth/reseller/login' $RsEmail $rdRsPw))
    } catch { Write-RdErr 'D5' $_ }
} else { Write-Output 'D5_login_check=skipped' }
$rdHqPw = $null
$rdRsPw = $null

Write-Output ('D9_client_stderr_lines_total=' + $rdStdErrTotal + ' first_words=' + $(if ($rdStdErrFirstWords.Count -gt 0) { $rdStdErrFirstWords -join ',' } else { 'none' }))
Write-Output ('ERR_count=' + $rdErrCount)
Write-Output ('HALT_final=' + $rdHalt)
Write-Output 'DONE exit=0'
