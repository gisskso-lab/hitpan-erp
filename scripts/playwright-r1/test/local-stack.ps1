# =====================================================================
#  R2 갈래 A ⑦ — 로컬 자리 띄우기 / 확인 / 끄기 (개발 PC 전용 · 버리는 DB)
#  근거 = docs/운영기록/20261224작1_R2자동시험스크립트_3중잠금_작업지시서.md §3 ⑦ · §5-1 · 조리법 = .github/workflows/ui-browser.yml S0 ~ S6
#
#  쓰는 법 (powershell -NoProfile -ExecutionPolicy Bypass -File local-stack.ps1 ...):
#     -Action Up     버림 MariaDB(13306) → 출하 DDL → 부모 계정 → API(18080) → 자식 계정 → 확인
#     -Action Check  떠 있는 자리가 규칙대로인지 다시 봄(아니면 바로 끔 · 끝 코드 3)
#     -Action Down   띄운 프로세스를 번호로 끄고 자료 폴더 · 비밀 파일을 지움(-KeepBuild 면 빌드 산물은 남김)
#
#  🔴 §5-1: 실물 3306 · 5257 · 5234 · *.hitpan.kr 에 접속하지 않는다(확인용으로도) · DB 다섯 값은 자식 프로세스에 모두 넘긴다 ·
#     db.conf · hitpan-keys.conf · .env 가 읽히는 자리에 없음을 띄우기 전에 본다 · 끄기는 띄운 번호로만(이름으로 끄지 않음).
#  🔴 서비스 · 방화벽 · 레지스트리 조작 0. 비밀 값은 띄울 때 만들고 -Root 안 local-secret.json 한 곳에만 둔다(끌 때 지움 · 출력 0).
#  끝 코드: 0 됨 / 1 실패 / 2 띄우기 전 조건 어긋남 / 3 띄운 뒤 확인 어긋남(바로 끔)
#  PowerShell 5.1 · UTF-8 BOM
# =====================================================================
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter(Mandatory = $true)][ValidateSet('Up', 'Check', 'Down')][string]$Action,
    [string]$Root = 'C:\hpr2a',
    [string]$MariaBin = 'C:\Program Files\MariaDB 11.4\bin',
    [int]$MinFreeGB = 4,
    [switch]$KeepBuild
)
$ErrorActionPreference = 'Stop'
$DbPort = 13306
$WebPort = 18080
$DbName = 'hitpan_ui'
$DbUser = 'hpr2'
$Repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$ApiDir = Join-Path $Root 'api'
$ApiExe = Join-Path $ApiDir 'HitPan.API.exe'
$DataDir = Join-Path $Root 'db'
$TmpDir = Join-Path $Root 'tmp'
$OutDir = Join-Path $Root 'out'
$SecretFile = Join-Path $Root 'local-secret.json'
$PidFile = Join-Path $Root 'stack-pids.json'
$ReadConf = Join-Path $Root 'read\r2read.conf'

# Write-Host 로 낸다 — 돌려주는 값이 있는 함수(Test-Stack) 안에서 줄로 내면 그 줄이 참으로 읽혀 어긋남을 놓친다
function Say([string]$m) { Write-Host ('[local-stack] ' + $m) }
function New-Hex([int]$n) {
    $b = New-Object byte[] $n
    $r = [Security.Cryptography.RandomNumberGenerator]::Create()
    $r.GetBytes($b); $r.Dispose()
    return -join ($b | ForEach-Object { $_.ToString('x2') })
}
function Test-Listening([int]$p) { return @(Get-NetTCPConnection -State Listen -LocalPort $p -ErrorAction SilentlyContinue).Count -gt 0 }
function Assert-Disk([string]$what) {
    $g = [math]::Round((Get-PSDrive ($Root.Substring(0, 1))).Free / 1GB, 2)
    Say "남은 용량 $g GB ($what 앞)"
    if ($g -lt $MinFreeGB) { Say "용량이 $MinFreeGB GB 아래 — 멈춤"; exit 2 }
}
# PS 5.1 의 ConvertFrom-Json 은 배열을 한 덩어리로 내므로 한 줄씩 풀어 준다
function Read-Pids { if (Test-Path -LiteralPath $PidFile) { Get-Content -LiteralPath $PidFile -Raw -Encoding UTF8 | ConvertFrom-Json | ForEach-Object { $_ } } }
# 번호 + 시작 시각 + 실행 파일 경로가 다 맞을 때만 우리 것으로 본다(번호 재사용으로 남의 것을 끄지 않게)
function Stop-Ours {
    if (-not (Test-Path -LiteralPath $PidFile)) { return }
    $list = @(Read-Pids)
    foreach ($e in @($list | Sort-Object order -Descending)) {
        $pr = Get-Process -Id $e.id -ErrorAction SilentlyContinue
        if (-not $pr) { Say ($e.name + ' 이미 꺼짐'); continue }
        if ($pr.Path -ne $e.path -or $pr.StartTime.ToString('o') -ne $e.start) { Say ($e.name + ' 번호가 다른 프로그램이 됨 — 끄지 않음'); continue }
        Stop-Process -Id $e.id -Force
        [void]$pr.WaitForExit(20000)
        Say ($e.name + ' 끔 (번호 ' + $e.id + ')')
    }
    Remove-Item -LiteralPath $PidFile -Force
}
function Add-Pid([string]$name, $proc) {
    $list = @(Read-Pids)
    $list += [pscustomobject]@{ order = $list.Count; name = $name; id = $proc.Id; path = $proc.Path; start = $proc.StartTime.ToString('o') }
    ConvertTo-Json -InputObject @($list) | Out-File -LiteralPath $PidFile -Encoding utf8
}
function Get-Ours([string]$name) {
    return (Read-Pids | Where-Object { $_.name -eq $name } | Select-Object -First 1)
}
# 버림 DB 에만 — 자격은 환경 변수로, 포트는 늘 13306
function Invoke-Sql([string]$sql, [string]$user, [string]$pass, [string]$db) {
    $env:MYSQL_PWD = $pass
    try {
        $a = @('--no-defaults', '-h', '127.0.0.1', '-P', "$DbPort", '--protocol=tcp', '--disable-ssl', '-u', $user, '--default-character-set=utf8mb4', '-N', '-B')
        if ($db) { $a += $db }
        $r = $sql | & (Join-Path $MariaBin 'mariadb.exe') @a
        if ($LASTEXITCODE -ne 0) { throw "버림 DB 질의 실패(끝 코드 $LASTEXITCODE)" }
        return $r
    } finally { $env:MYSQL_PWD = $null }
}

# ── §5-1 규칙 3 — 띄운 뒤 확인. 하나라도 아니면 바로 끈다 ──
function Test-Stack {
    $bad = New-Object System.Collections.Generic.List[string]
    $api = Get-Ours 'api'; $dbp = Get-Ours 'mariadb'
    if (-not $api -or -not (Get-Process -Id $api.id -ErrorAction SilentlyContinue)) { $bad.Add('API 가 떠 있지 않음') }
    if (-not $dbp -or -not (Get-Process -Id $dbp.id -ErrorAction SilentlyContinue)) { $bad.Add('버림 DB 가 떠 있지 않음') }
    if ($bad.Count -eq 0) {
        $c = @(Get-NetTCPConnection -OwningProcess $api.id -ErrorAction SilentlyContinue)
        $n3306 = @($c | Where-Object { $_.RemotePort -eq 3306 }).Count
        $nOurs = @($c | Where-Object { $_.RemotePort -eq $DbPort -and $_.State -eq 'Established' }).Count
        Say "API 의 3306 연결 $n3306 · 13306 연결 $nOurs"
        if ($n3306 -ne 0) { $bad.Add('API 가 3306 에 이어져 있음') }
        if ($nOurs -lt 1) { $bad.Add('API 가 13306 에 이어져 있지 않음') }
        $own = @(Get-NetTCPConnection -State Listen -LocalPort $DbPort -ErrorAction SilentlyContinue | Select-Object -ExpandProperty OwningProcess -Unique)
        if ($own.Count -ne 1 -or $own[0] -ne $dbp.id) { $bad.Add('13306 을 듣는 것이 버림 DB 가 아님') }
        $s = Get-Content -LiteralPath $SecretFile -Raw -Encoding UTF8 | ConvertFrom-Json
        $r = [string](Invoke-Sql 'SELECT CONCAT(@@port,''|'',@@datadir)' $DbUser $s.db '')
        $p = $r.Split('|')
        $dd = [IO.Path]::GetFullPath($p[1].Replace('\\', '\').TrimEnd('\', '/'))
        $same = ($dd -eq [IO.Path]::GetFullPath($DataDir))
        Say ('이어진 DB 포트 ' + $p[0] + ' · 자료 폴더가 버림 자리 = ' + $same)
        if ($p[0] -ne "$DbPort" -or -not $same) { $bad.Add('이어진 DB 가 버림 DB 가 아님') }
    }
    if ($bad.Count -gt 0) {
        foreach ($b in $bad) { Say ('어긋남: ' + $b) }
        Stop-Ours
        return $false
    }
    return $true
}

if ($Action -eq 'Check') { if (Test-Stack) { Say '확인 됨'; exit 0 } else { exit 3 } }

if ($Action -eq 'Down') {
    Stop-Ours
    foreach ($d in @($DataDir, $TmpDir, $OutDir, (Join-Path $Root 'read'))) { if (Test-Path -LiteralPath $d) { Remove-Item -LiteralPath $d -Recurse -Force } }
    if (Test-Path -LiteralPath $SecretFile) { Remove-Item -LiteralPath $SecretFile -Force }
    if (-not $KeepBuild) { foreach ($d in @($ApiDir, (Join-Path $Root 'web'))) { if (Test-Path -LiteralPath $d) { Remove-Item -LiteralPath $d -Recurse -Force } } }
    Say '끔 · 자료 폴더와 비밀 파일 지움'
    exit 0
}

# ───────────── Up ─────────────
if ($Root -notmatch '^[A-Za-z]:\\[A-Za-z0-9_\\-]+$') { Say '-Root 는 영문 경로'; exit 2 }
if (Test-Path -LiteralPath $PidFile) { Say '앞서 띄운 기록이 남음 — 먼저 -Action Down'; exit 2 }
if (-not (Test-Path -LiteralPath $ApiExe)) { Say "API 실행 파일 없음: $ApiExe (README 의 빌드 두 줄 먼저)"; exit 2 }
if (-not (Test-Path -LiteralPath (Join-Path $ApiDir 'wwwroot\index.html'))) { Say 'api\wwwroot\index.html 없음(README 의 빌드 두 줄 먼저)'; exit 2 }
foreach ($p in @($DbPort, $WebPort)) { if (Test-Listening $p) { Say "포트 $p 를 이미 누가 씀 — 멈춤"; exit 2 } }
# 규칙 2 ⒜ — 설정 파일이 읽히는 자리(TenantConfigReader 후보 셋) + .env(실행 파일 자리에서 위로 끝까지)
foreach ($d in @($ApiDir, $Root, (Split-Path $Root -Parent))) {
    foreach ($f in @('db.conf', 'hitpan-keys.conf')) { if (Test-Path -LiteralPath (Join-Path $d $f)) { Say "$f 가 읽히는 자리에 있음 — 멈춤"; exit 2 } }
}
$cur = [IO.DirectoryInfo]$ApiDir
while ($cur) { if (Test-Path -LiteralPath (Join-Path $cur.FullName '.env')) { Say '.env 가 읽히는 자리에 있음 — 멈춤'; exit 2 }; $cur = $cur.Parent }
Say '설정 파일(db.conf · hitpan-keys.conf · .env) 읽히는 자리에 없음'
if (Test-Path -LiteralPath $DataDir) { Say '자료 폴더가 남아 있음 — 먼저 -Action Down'; exit 2 }
Assert-Disk '버림 DB 만들기'

$ok = $false
try {
    foreach ($d in @($TmpDir, $OutDir, (Join-Path $OutDir 'main'), (Join-Path $OutDir 'api-logs'), (Join-Path $Root 'read'))) { [void](New-Item -ItemType Directory -Force -Path $d) }
    $sec = [ordered]@{
        db = New-Hex 24; jwt = New-Hex 32; enc = New-Hex 32; boot = New-Hex 32
        accounts = [ordered]@{
            '대표' = @{ u = 'ci-parent'; p = 'Ui#' + (New-Hex 16) }
            '가'   = @{ u = 'ci-ga'; p = 'Ui#' + (New-Hex 16) }
            '나'   = @{ u = 'ci-na'; p = 'Ui#' + (New-Hex 16) }
            '다'   = @{ u = 'ci-da'; p = 'Ui#' + (New-Hex 16) }
        }
    }
    $sec | ConvertTo-Json -Depth 5 | Out-File -LiteralPath $SecretFile -Encoding utf8
    & icacls.exe $SecretFile /inheritance:r /grant:r "$($env:USERNAME):F" | Out-Null

    # S1 버림 DB
    & (Join-Path $MariaBin 'mariadb-install-db.exe') "--datadir=$DataDir" | Out-File -LiteralPath (Join-Path $OutDir 'install-db.log') -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw 'mariadb-install-db 실패' }
    $ini = Join-Path $TmpDir 'my.ini'
    @('[mysqld]', ('datadir=' + $DataDir.Replace('\', '/')), "port=$DbPort", 'bind-address=127.0.0.1', 'character-set-server=utf8mb4', 'collation-server=utf8mb4_unicode_ci',
        'innodb_buffer_pool_size=128M', 'innodb_log_file_size=16M', 'skip-log-bin', 'performance_schema=OFF') | Out-File -LiteralPath $ini -Encoding ascii
    $dbProc = Start-Process -FilePath (Join-Path $MariaBin 'mariadbd.exe') -ArgumentList "--defaults-file=$ini", '--console' -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $OutDir 'db.out.log') -RedirectStandardError (Join-Path $OutDir 'db.err.log')
    Start-Sleep -Milliseconds 500
    Add-Pid 'mariadb' $dbProc
    for ($i = 0; $i -lt 60 -and -not (Test-Listening $DbPort); $i++) { if ($dbProc.HasExited) { throw '버림 DB 가 뜨다 끝남' }; Start-Sleep 1 }
    $q = "CREATE DATABASE $DbName CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci; CREATE USER '$DbUser'@'%' IDENTIFIED BY '$($sec.db)'; GRANT ALL PRIVILEGES ON *.* TO '$DbUser'@'%' WITH GRANT OPTION; ALTER USER 'root'@'localhost' IDENTIFIED BY '$($sec.db)'; DELETE FROM mysql.global_priv WHERE User='' OR (User='root' AND Host<>'localhost'); FLUSH PRIVILEGES;"
    [void](Invoke-Sql $q 'root' '' '')
    Say "버림 DB 뜸 (번호 $($dbProc.Id) · 127.0.0.1:$DbPort)"

    # S3 출하 DDL (#36) — 글자 바꿈이 없게 파일을 표준입력으로 바이트 그대로
    $env:MYSQL_PWD = $sec.db
    $ddl = Join-Path $Repo 'installer\hitpan_db_clean.sql'
    $load = Start-Process -FilePath (Join-Path $MariaBin 'mariadb.exe') -ArgumentList '--no-defaults', '-h', '127.0.0.1', '-P', "$DbPort", '--protocol=tcp', '--disable-ssl', '-u', $DbUser, '--default-character-set=utf8mb4', $DbName `
        -RedirectStandardInput $ddl -RedirectStandardError (Join-Path $OutDir 'ddl.err.log') -WindowStyle Hidden -PassThru -Wait
    $rc = $load.ExitCode; $env:MYSQL_PWD = $null
    if ($rc -ne 0) { throw '출하 DDL 적재 실패' }
    $n = [int](Invoke-Sql "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$DbName'" $DbUser $sec.db '')
    Say "적재된 표 $n"
    if ($n -eq 0) { throw '적재된 표 0' }

    # 표 읽기 도구용 설정(이름이 db.conf 가 아니고 API 가 읽는 자리도 아님)
    @('DB_HOST=127.0.0.1', "DB_PORT=$DbPort", "DB_NAME=$DbName", "DB_USER=$DbUser", "DB_PASSWORD=$($sec.db)") | Out-File -LiteralPath $ReadConf -Encoding ascii
    & icacls.exe $ReadConf /inheritance:r /grant:r "$($env:USERNAME):F" | Out-Null

    # S0 — 자식 프로세스가 받는 값. DB 다섯 값을 모두 넣고, 개발 PC 에 있던 값은 덮거나 비운다
    $child = [ordered]@{
        DB_HOST = '127.0.0.1'; DB_PORT = "$DbPort"; DB_NAME = $DbName; DB_USER = $DbUser; DB_PASSWORD = $sec.db
        HITPAN_DB_CONF = $null; JWT_SECRET = $sec.jwt; JWT_ISSUER = $null; JWT_AUDIENCE = $null; ERP_ENCRYPTION_KEY = $sec.enc; HITPAN_BOOTSTRAP_TOKEN_KEY = $sec.boot
        HITPAN_BO_JWT_SECRET = $null; HITPAN_BO_MFA_KEY = $null; LICENSE_KEY = $null; SLOT_INDEX = $null; TENANT_CODE = 'CIUI'
        CLOUDFLARE_API_TOKEN = $null; CLOUDFLARE_ACCOUNT_ID = $null; CLOUDFLARE_ZONE_ID = $null
        HITPAN_HQ_API_URL = 'http://127.0.0.1:9'; ASPNETCORE_ENVIRONMENT = 'Production'; ASPNETCORE_URLS = "http://127.0.0.1:$WebPort"
        HITPAN_LOG_DIR = (Join-Path $OutDir 'api-logs')
        UI_OUT = $OutDir; UI_API_DIR = $ApiDir; UI_API_EXE = $ApiExe; UI_BASE = "http://127.0.0.1:$WebPort"; RUNNER_TEMP = $TmpDir; GITHUB_ACTIONS = $null
        GITHUB_ENV = (Join-Path $TmpDir 'child-env.txt')
        UI_LOGIN_PARENT = 'ci-parent'; UI_LOGIN_GA = 'ci-ga'; UI_LOGIN_NA = 'ci-na'; UI_LOGIN_DA = 'ci-da'
        UI_PW_PARENT = $sec.accounts['대표'].p; UI_PW_GA = $sec.accounts['가'].p; UI_PW_NA = $sec.accounts['나'].p; UI_PW_DA = $sec.accounts['다'].p
    }
    foreach ($k in $child.Keys) { [Environment]::SetEnvironmentVariable($k, $child[$k], 'Process') }
    foreach ($k in @('DB_HOST', 'DB_PORT', 'DB_NAME', 'DB_USER', 'DB_PASSWORD')) { if (-not [Environment]::GetEnvironmentVariable($k, 'Process')) { throw "$k 가 비어 있음 — 띄우지 않음" } }

    # S5 ① 부모 계정 (실물 길 seed-parent)
    $ci = Join-Path $Repo 'scripts\playwright-audit\ci'
    & node.exe (Join-Path $ci 'seed-parent.js') | Out-File -LiteralPath (Join-Path $OutDir 'seed-parent.log') -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw '부모 계정 심기 실패(out\seed-parent.log)' }
    Say '부모 계정 심음'

    # S6 API
    $apiProc = Start-Process -FilePath $ApiExe -WorkingDirectory $ApiDir -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $OutDir 'main\api-stdout.log') -RedirectStandardError (Join-Path $OutDir 'main\api-stderr.log')
    Start-Sleep -Milliseconds 500
    Add-Pid 'api' $apiProc
    $code = 0
    for ($i = 0; $i -lt 90 -and $code -ne 200; $i++) {
        if ($apiProc.HasExited) { throw 'API 가 뜨다 끝남(out\main\api-stdout.log)' }
        Start-Sleep 1
        try { $code = [int](Invoke-WebRequest -UseBasicParsing -Uri "http://127.0.0.1:$WebPort/index.html" -TimeoutSec 5).StatusCode } catch { Write-Verbose ('아직 안 뜸: ' + $_.Exception.GetType().Name); $code = 0 }
    }
    if ($code -ne 200) { throw 'API 90초 안에 안 뜸' }
    Say "API 뜸 (번호 $($apiProc.Id) · 127.0.0.1:$WebPort)"
    if (-not (Test-Stack)) { exit 3 }

    # S5 ② 자식 계정 → 두 번째 사람 권한 · 심으며 연 세션 놓기
    & node.exe (Join-Path $ci 'seed-children.js') | Out-File -LiteralPath (Join-Path $OutDir 'seed-children.log') -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw '자식 계정 심기 실패(out\seed-children.log)' }
    & node.exe (Join-Path $PSScriptRoot 'local-accounts.js')
    if ($LASTEXITCODE -ne 0) { throw '계정 뒷손질 실패' }
    Remove-Item -LiteralPath (Join-Path $TmpDir 'child-env.txt') -Force -ErrorAction SilentlyContinue
    $open = [int](Invoke-Sql 'SELECT COUNT(*) FROM user_sessions WHERE is_active=1' $DbUser $sec.db $DbName)
    Say "심은 뒤 열린 세션 $open"
    if (-not (Test-Stack)) { exit 3 }
    Assert-Disk '시험'
    $ok = $true
    Say "됨 · 비밀 파일 $SecretFile · 표 읽기 설정 $ReadConf"
} catch {
    Say ('실패: ' + $_.Exception.Message)
} finally {
    if (-not $ok) { Stop-Ours }
}
if ($ok) { exit 0 } else { exit 1 }
