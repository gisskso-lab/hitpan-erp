<#
  출하 DDL 정본 「후보」 생성 도구 — 2026-11-30 신설 (W-X-18 ⒝ · 12월 6일 묶음 갈래 ③)

  왜 있나:
    출하 DDL 정본(installer/hitpan_db_clean.sql)을 **다시 만드는 절차가 레포에 0건**이었다.
    에러 문구에는 `mariadb-dump --no-data --triggers` 만 적혀 있어, 글자대로 따라 하면
    시드 138행(common_codes 21 + schema_migrations 117)이 전부 날아가
    scripts/ddl-smoke-test.sh §5 가 서고 → 2026-07-22 「신규 고객 첫 자동업데이트 영구 차단」 사고가 재발한다.
    절차가 없으니 사람이 **살아 있는 DB** 를 덤프하고 손으로 시드를 되붙인다 —
    그 손질이 바로 고객 행이 얹히는 자리다(헌법 #18 · #22).

  무엇을 하나 (설계문서 §3 ⒝):
    ① 🔴 원본은 **빈 DB 뿐** — 표마다 행 0 을 실측으로 확인하고, 아니면 멈춘다(fail-closed).
    ② 구조만 덤프한다(--no-data --triggers --skip-add-drop-table --single-transaction) · DEFINER 제거.
    ③ 🔴 `schema_migrations` 시드는 **마이그 파일 목록에서 만든다** — 살아 있는 DB 를 안 거친다
       (규칙 = scripts/ddl-smoke-test.sh §5 · MigrationRunner 정규화형: DB-<번호 2자리 패딩><접미사>).
    ④ 🔴 `common_codes` 시드는 **정본의 그 문장을 글자 그대로 옮긴다**(코드성 시드) — DB 에서 뽑지 않는다.
    ⑤ 산출은 artifacts/clean-ddl-candidate/hitpan_db_clean.candidate.sql —
       🔴 **정본을 덮지 않는다**(헌법 #36 단일 진실원). 사람이 PR diff 로 보고 결재한다.
    ⑥ 끝에 공용 게이트 입구(installer/tools/Invoke-ShipDdlGate.ps1)를 스스로 돌려, 통과 못 하면 비0 으로 끝낸다.

  쓰는 법 (레포 뿌리에서 · 손 도구):
    powershell -NoProfile -ExecutionPolicy Bypass -File installer/tools/New-CleanDdlCandidate.ps1 -SourceDb hitpan_clean_build

  🔴 하지 말 것:
    · CI 에서 부르기 금지(DB 의존). 이 스크립트는 CI 환경을 감지하면 스스로 멈춘다.
    · 살아 있는 고객·개발 DB 를 원본으로 쓰기 금지(아래 금지 목록 + 행 0 실측으로 막는다).
    · 정본을 이 도구로 덮기 금지(경로 가드로 막는다).

  절차서: docs/개발/erp/20261130_출하DDL_정본_재생성_절차서.md
#>
[CmdletBinding()]
param(
    # 구조를 떠 올 **빈** DB 이름. 정본과 같은 마이그를 모두 적용한 **갓 만든 빈 DB** 여야 한다.
    [Parameter(Mandatory = $true)] [string] $SourceDb,
    [string] $DbHost  = '127.0.0.1',
    [string] $DbPort  = '3306',
    [string] $DbUser  = 'root',
    # 비번은 인자로만 받는다(글·기본값에 자격증명 「모양」을 적지 않는다).
    [string] $DbPass  = '',
    [string] $OutDir  = 'artifacts/clean-ddl-candidate',
    [string] $MariaExe     = "$env:ProgramFiles\MariaDB 11.4\bin\mariadb.exe",
    [string] $MariaDumpExe = "$env:ProgramFiles\MariaDB 11.4\bin\mariadb-dump.exe"
)
$ErrorActionPreference = 'Stop'

# ── 0) 🔴 CI 에서는 돌지 않는다 (설계 §3 ⒝ 5 · 지시서 §5 금지) ───────────────────────
if ($env:GITHUB_ACTIONS -eq 'true' -or $env:CI -eq 'true' -or $env:TF_BUILD -eq 'True') {
    throw "이 도구는 CI 에서 부르지 않는다(DB 의존 · 손 도구). 사람이 빈 DB 를 띄워 손으로 돌린다."
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$shipDdl  = Join-Path $repoRoot 'installer\hitpan_db_clean.sql'
$migDir   = Join-Path $repoRoot 'src\HitPan.API\Migrations\SQL'
$gateEntry = Join-Path $PSScriptRoot 'Invoke-ShipDdlGate.ps1'

if (-not (Test-Path $shipDdl))      { throw "출하 DDL 정본 없음: $shipDdl — common_codes 시드를 옮겨 올 원본이 없다. 중단." }
if (-not (Test-Path $migDir))       { throw "마이그 폴더 없음: $migDir — schema_migrations 시드를 만들 근거가 없다. 중단." }
if (-not (Test-Path $MariaExe))     { throw "mariadb 클라이언트 없음: $MariaExe (-MariaExe 로 경로를 주라)" }
if (-not (Test-Path $MariaDumpExe)) { throw "mariadb-dump 없음: $MariaDumpExe (-MariaDumpExe 로 경로를 주라)" }

# 정본은 **읽기만** 한다. 시작 해시를 들고 있다가 끝에 다시 재서 「손 0」을 증거로 찍는다.
$shipHashBefore = (Get-FileHash -Path $shipDdl -Algorithm SHA256).Hash

# ── 1) 🔴 원본 DB 금지 목록 — 살아 있는 DB 로는 정본을 다시 만들지 않는다 (#18 · #22) ──
$deniedDbs = @('hitpan_erp', 'hitpan', 'hitpan_backoffice', 'hitpan_bo', 'mysql', 'information_schema', 'performance_schema', 'sys')
if ($deniedDbs -contains $SourceDb.ToLowerInvariant()) {
    throw "원본 DB 로 쓸 수 없는 이름이다: $SourceDb — 살아 있는(또는 시스템) DB 를 덤프 원본으로 쓰면 고객 행이 얹힌다. 빈 DB 를 새로 만들어 쓰라."
}
if ($SourceDb -match '(?i)(prod|live|real|운영|고객)') {
    throw "원본 DB 이름에 운영을 가리키는 글자가 있다: $SourceDb — 빈 DB 만 쓴다. 중단."
}

$conn = @("--host=$DbHost", "--port=$DbPort", "--user=$DbUser")
if ($DbPass -ne '') { $conn += "-p$DbPass" }

function Invoke-MariaQuery {
    param([Parameter(Mandatory = $true)][string] $Sql)
    $global:LASTEXITCODE = 0
    $out = & $MariaExe @conn '--batch' '--skip-column-names' "--execute=$Sql" 2>&1
    if ($LASTEXITCODE -ne 0) {
        throw ("DB 질의 실패(끝 코드 {0}) — 접속·권한을 확인하라. 출력: {1}" -f $LASTEXITCODE, (($out | Out-String).Trim()))
    }
    return @($out)
}

Write-Host "── 1) 원본 DB 가 정말 비었나 (표마다 행 0 실측) ──" -ForegroundColor Yellow
$tableRows = Invoke-MariaQuery ("SELECT table_name FROM information_schema.tables WHERE table_schema='{0}' AND table_type='BASE TABLE' ORDER BY table_name;" -f $SourceDb)
$tables = @($tableRows | Where-Object { "$_".Trim() -ne '' } | ForEach-Object { "$_".Trim() })
if ($tables.Count -eq 0) {
    throw "원본 DB($SourceDb)에 표가 0개다 — 마이그를 다 적용한 빈 DB 인지 확인하라. 중단."
}
# 헌법 #16 — 표마다 따로 묻지 않고 UNION ALL 한 번으로 센다.
$countParts = @($tables | ForEach-Object { "SELECT COUNT(*) c FROM ``$SourceDb``.``$_``" })
$sumSql = "SELECT SUM(c) FROM (" + ($countParts -join ' UNION ALL ') + ") x;"
$sumOut = Invoke-MariaQuery $sumSql
$totalRows = 0
if (-not [int64]::TryParse(("$($sumOut | Select-Object -First 1)").Trim(), [ref]$totalRows)) {
    throw "원본 DB 행 수를 못 읽었다(출력: $($sumOut -join ' ')) — 비었는지 확인 못 하면 진행하지 않는다. 중단."
}
if ($totalRows -ne 0) {
    throw "🔴 원본 DB($SourceDb)가 비어 있지 않다 — 표 $($tables.Count)개에 행 $totalRows 건. 살아 있는 DB 로는 정본을 다시 만들지 않는다(#18 · #22). 중단."
}
Write-Host ("  ✅ 빈 DB 확인 — 표 {0}개 · 행 합계 0" -f $tables.Count) -ForegroundColor Green

# ── 2) 구조만 덤프 (--no-data) + DEFINER 제거 ───────────────────────────────────
Write-Host "── 2) 구조 덤프 (--no-data --triggers) ──" -ForegroundColor Yellow
$dumpArgs = @("--host=$DbHost", "--port=$DbPort", "--user=$DbUser")
if ($DbPass -ne '') { $dumpArgs += "-p$DbPass" }
$dumpArgs += @('--no-data', '--triggers', '--skip-add-drop-table', '--single-transaction', '--default-character-set=utf8mb4', $SourceDb)
$global:LASTEXITCODE = 0
$dumpLines = & $MariaDumpExe @dumpArgs 2>&1
if ($LASTEXITCODE -ne 0) {
    throw ("mariadb-dump 실패(끝 코드 {0}). 출력: {1}" -f $LASTEXITCODE, (($dumpLines | Out-String).Trim()))
}
$structure = (@($dumpLines) -join "`n")
if ($structure.Trim() -eq '') { throw "덤프 산출이 비었다 — 중단." }

# DEFINER 는 회사별 DB 이식에서 깨진다(게이트2 가 차단한다) ⇒ 여기서 지운다.
$structure = [regex]::Replace($structure, '(?i)/\*!5000[0-9]\s+DEFINER\s*=\s*`[^`]*`@`[^`]*`\s*\*/', '')
$structure = [regex]::Replace($structure, '(?i)\s*DEFINER\s*=\s*`[^`]*`@`[^`]*`', '')
if ($structure -match '(?i)DEFINER\s*=\s*`') {
    throw "DEFINER 를 다 지우지 못했다 — 게이트2 에서 차단될 글이 남았다. 중단(사람이 보라)."
}
$dumpTableCount = @([regex]::Matches($structure, '(?im)^\s*CREATE TABLE')).Count
Write-Host ("  ✅ 구조 덤프 — CREATE TABLE {0}건 · DEFINER 0건" -f $dumpTableCount) -ForegroundColor Green

# ── 3) 🔴 schema_migrations 시드 = **마이그 파일 목록**에서 생성 (살아 있는 DB 안 거침) ──
Write-Host "── 3) schema_migrations 시드 (마이그 파일 목록에서 생성) ──" -ForegroundColor Yellow
$migFiles = @(Get-ChildItem -Path $migDir -Filter 'DB-*.sql' -File)
if ($migFiles.Count -eq 0) { throw "마이그 파일이 0개다($migDir) — 시드를 만들 근거가 없다. 중단." }
$migIds = @()
foreach ($f in $migFiles) {
    $m = [regex]::Match($f.Name, '^DB-([0-9]+)([a-zA-Z]*)_')
    if (-not $m.Success) {
        # 🔴 fail-closed — 규칙에 안 맞는 이름을 **조용히 건너뛰면** 시드가 파일보다 적어져
        #   ddl-smoke-test.sh §5 가 서고, 신규 고객 자동업데이트가 전량 막힌다.
        throw "마이그 파일 이름이 규칙과 다르다: $($f.Name) — 규칙 = DB-<번호><접미사>_<설명>.sql (ddl-smoke-test.sh §5 · MigrationRunner 정규화형). 중단."
    }
    $migIds += ('DB-{0:D2}{1}' -f [int]$m.Groups[1].Value, $m.Groups[2].Value)
}
$migIds = @($migIds | Sort-Object -Unique)
if ($migIds.Count -eq 0) { throw "마이그 id 집합이 비었다 — 중단." }
$migTuples = @($migIds | ForEach-Object { "('{0}','clean-ddl',1)" -f $_ })
# 정본과 같은 꼴로 한 줄에 4 튜플씩 적는다(사람이 PR diff 에서 읽기 쉽게).
$migValueLines = @()
for ($i = 0; $i -lt $migTuples.Count; $i += 4) {
    $end = [Math]::Min($i + 3, $migTuples.Count - 1)
    $migValueLines += (($migTuples[$i..$end]) -join ',')
}
$migSeed = "INSERT INTO ``schema_migrations`` (``migration_id``, ``app_version``, ``success``) VALUES`n" + (($migValueLines -join ",`n") + ';')
Write-Host ("  ✅ 시드 생성 — 마이그 파일 {0}개 → 고유 id {1}개 → 값 튜플 {1}개" -f $migFiles.Count, $migIds.Count) -ForegroundColor Green

# ── 4) 🔴 common_codes 시드 = **정본 문장을 글자 그대로 옮김** (DB 에서 뽑지 않는다) ──
Write-Host "── 4) common_codes 시드 (정본 문장 그대로 옮김) ──" -ForegroundColor Yellow
$shipLines = @(Get-Content -Path $shipDdl -Encoding UTF8)
$ccStart = -1
for ($i = 0; $i -lt $shipLines.Count; $i++) {
    if ($shipLines[$i] -match '^\s*INSERT\s+INTO\s+`?common_codes`?\s*\(') {
        if ($ccStart -ge 0) {
            throw "정본에 common_codes 데이터 문장이 2건 이상이다(줄 $($ccStart + 1) · $($i + 1)) — 어느 것을 옮길지 사람이 정해야 한다. 중단."
        }
        $ccStart = $i
    }
}
if ($ccStart -lt 0) {
    throw '정본에서 common_codes 시드 문장을 못 찾았다 — 컬럼 목록을 쓴 INSERT INTO common_codes ( ... ) 꼴이어야 한다. 중단.'
}
$ccEnd = -1
for ($j = $ccStart; $j -lt $shipLines.Count; $j++) {
    if ($shipLines[$j] -match ';\s*$') { $ccEnd = $j; break }
}
if ($ccEnd -lt 0) { throw "정본 common_codes 문장의 끝(;)을 못 찾았다 — 중단." }
$ccSeed = (($shipLines[$ccStart..$ccEnd]) -join "`n")
# 참고 셈(로그용) — 권위는 게이트다. 여기 숫자로 문을 세우지 않는다(행 수 상한 금지 · 「125 꼴」 재발 방지).
$ccTupleHint = @([regex]::Matches($ccSeed, '\)\s*,\s*\(')).Count + 1
Write-Host ("  ✅ 정본 {0}~{1}줄 그대로 옮김 — 참고 셈 값 튜플 약 {2}개 (권위는 게이트)" -f ($ccStart + 1), ($ccEnd + 1), $ccTupleHint) -ForegroundColor Green

# ── 5) 후보 파일 조립 · 🔴 정본은 덮지 않는다 ───────────────────────────────────
$outRoot = $OutDir
if (-not [System.IO.Path]::IsPathRooted($outRoot)) { $outRoot = Join-Path $repoRoot $OutDir }
$outFile = Join-Path $outRoot 'hitpan_db_clean.candidate.sql'
$outFull  = [System.IO.Path]::GetFullPath($outFile)
$shipFull = [System.IO.Path]::GetFullPath($shipDdl)
if ($outFull -eq $shipFull -or [System.IO.Path]::GetFileName($outFull) -eq 'hitpan_db_clean.sql') {
    throw "🔴 후보 산출 경로가 정본을 가리킨다($outFull) — 정본은 이 도구로 덮지 않는다(헌법 #36). 중단."
}
if (-not (Test-Path $outRoot)) { New-Item -ItemType Directory -Path $outRoot -Force | Out-Null }

$stamp = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss')
$header = @(
    '-- =============================================================',
    '-- 히트판 ERP 출하 빈 스키마 **후보** (정본 아님)',
    ("-- 생성: installer/tools/New-CleanDdlCandidate.ps1 / {0}" -f $stamp),
    ('-- 원본: 빈 DB [{0}] (표 {1}개 · 행 0 실측 확인)' -f $SourceDb, $tables.Count),
    '-- 절차: docs/개발/erp/20261130_출하DDL_정본_재생성_절차서.md',
    '--',
    '-- 🔴 이 파일은 후보다. 사람이 PR diff 로 정본과 대조하고 결재한 뒤에만 정본이 된다(헌법 #36 단일 진실원).',
    ("-- 🔴 시드: schema_migrations {0}행 = 마이그 파일 목록에서 생성(살아 있는 DB 안 거침) · common_codes = 정본 문장 그대로 옮김" -f $migIds.Count),
    '-- 🔴 허용 표 INSERT 는 컬럼 목록을 반드시 쓴다(게이트 4-2 가 못 읽으면 차단한다).',
    '-- =============================================================',
    ''
) -join "`n"

$body = @(
    $header,
    $structure,
    '',
    '--',
    '-- 시드 1/2 — schema_migrations (마이그 파일 목록에서 생성 · app_version 은 clean DDL 유래 표시)',
    '--',
    $migSeed,
    '',
    '--',
    '-- 시드 2/2 — common_codes (정본 문장 그대로 옮김 · 코드성 시드 · tenant_id 전부 NULL)',
    '--',
    $ccSeed,
    ''
) -join "`n"

# .sql 은 BOM 없이 쓴다 — BOM 이 붙으면 mysql 클라이언트가 1줄에서 import 에러를 낸다.
[System.IO.File]::WriteAllText($outFull, $body, (New-Object System.Text.UTF8Encoding($false)))
Write-Host ("── 5) 후보 씀 — {0} ({1} KB) ──" -f $outFull, [Math]::Round((Get-Item $outFull).Length / 1KB, 0)) -ForegroundColor Yellow

# ── 6) 🔴 자기 게이트 — 공용 입구로 후보를 잰다. 통과 못 하면 비0 ────────────────
if (-not (Test-Path $gateEntry)) {
    throw "출하 DDL 게이트 공용 입구 없음: $gateEntry — 후보를 재지 않은 채로 끝내지 않는다(fail-closed). 중단."
}
Write-Host "── 6) 후보를 공용 게이트로 잰다 ──" -ForegroundColor Yellow
$global:LASTEXITCODE = 0
& $gateEntry -DdlPath $outFull
if ($LASTEXITCODE -ne 0) {
    throw ("후보가 출하 DDL 게이트를 통과하지 못했다(끝 코드 {0}) — 위 게이트 출력을 보고 고쳐라. 후보 파일은 남겨 둔다: {1}" -f $LASTEXITCODE, $outFull)
}

# ── 7) 정본 손 0 증거 ─────────────────────────────────────────────────────────
$shipHashAfter = (Get-FileHash -Path $shipDdl -Algorithm SHA256).Hash
if ($shipHashAfter -ne $shipHashBefore) {
    throw "🔴 정본이 바뀌었다 — 이 도구는 정본을 건드리지 않아야 한다(헌법 #36). 즉시 사람에게 알리고 git 으로 되돌려라."
}
$candTableCount = @([regex]::Matches((Get-Content -Path $outFull -Raw -Encoding UTF8), '(?im)^\s*CREATE TABLE')).Count
Write-Host ''
Write-Host ("  ✅ 후보 생성 끝 — 표 {0} · schema_migrations 시드 {1}행 · common_codes 시드 정본 그대로 · 게이트 통과" -f $candTableCount, $migIds.Count) -ForegroundColor Green
Write-Host ("  ✅ 정본 손 0 (SHA256 그대로: {0})" -f $shipHashBefore.Substring(0, 12)) -ForegroundColor Green
Write-Host ("  ▸ 다음: 후보와 정본을 사람이 대조 → 결재 → 정본 갱신. 절차 = docs/개발/erp/20261130_출하DDL_정본_재생성_절차서.md") -ForegroundColor Cyan
exit 0
