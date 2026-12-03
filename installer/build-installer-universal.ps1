# ============================================================
# HitPan ERP 범용 인스톨러 빌드 스크립트
# 사장님 결재 Plan 2026-06-09
#
# 기존 build-installer.ps1과의 차이:
#   - 기존  : 고객 1명당 EXE 1개 (TenantId·Token 빌드 시점 주입)
#   - 범용  : 모든 고객 동일 EXE, 시리얼 입력으로 자동 설정 ⭐ Plan 정합
#
# 사용법:
#   .\build-installer-universal.ps1
#   .\build-installer-universal.ps1 -Version 1.1.1 -BackofficeApi https://back.hitpan.kr
#
# CI/CD 정합:
#   GitHub Actions에서 호출: build-installer-universal.ps1 -Version $env:GITHUB_REF_NAME
# ============================================================

param(
    [string]$Version = "1.1.0",
    [string]$BackofficeApi = "https://back.hitpan.kr",
    [string]$OutputDir = "dist",
    [string]$BundleDir = "installer-build/bundle",
    [switch]$SkipBundleDownload,
    [switch]$SkipErpBuild,
    [switch]$SkipWatchdog
)

$ErrorActionPreference = "Stop"
$startTime = Get-Date

Write-Host ""
Write-Host "============================================" -ForegroundColor Cyan
Write-Host "  HitPan ERP 범용 인스톨러 빌드 v$Version" -ForegroundColor Cyan
Write-Host "============================================" -ForegroundColor Cyan
Write-Host ""

# Inno Setup 6 탐색
$isccCandidates = @(
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
)
$isccPath = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $isccPath) {
    Write-Error "Inno Setup 6가 설치되어 있지 않습니다.`n  https://jrsoftware.org/isdl.php 에서 설치 후 재시도."
    exit 1
}
Write-Host "  ISCC:           $isccPath"
Write-Host "  Version:        $Version"
Write-Host "  BackofficeApi:  $BackofficeApi"
Write-Host "  BundleDir:      $BundleDir"
Write-Host "  OutputDir:      $OutputDir"
Write-Host ""

$projectRoot = Split-Path -Parent $PSScriptRoot
Set-Location $projectRoot

# ─── 1. 의존성 번들 ───────────────────────────────
Write-Host "[1/5] 의존성 번들 확인..." -ForegroundColor Yellow

if (-not (Test-Path $BundleDir)) {
    New-Item -ItemType Directory -Path $BundleDir -Force | Out-Null
}

if (-not $SkipBundleDownload) {
    $bundleScript = Join-Path $PSScriptRoot "download-bundle.ps1"
    if (Test-Path $bundleScript) {
        Write-Host "  → download-bundle.ps1 실행 중..."
        & $bundleScript -BundleDir $BundleDir
        if ($LASTEXITCODE -ne 0) {
            Write-Error "번들 다운로드 실패."
            exit 1
        }
    } else {
        Write-Warning "  download-bundle.ps1 존재하지 않음. -SkipBundleDownload로 우회."
    }
}

$requiredBundle = @("dotnet-hosting.exe", "mariadb.msi", "vc_redist.x64.exe", "cloudflared.exe")
$missing = $requiredBundle | Where-Object { -not (Test-Path "$BundleDir/$_") }
if ($missing.Count -gt 0) {
    Write-Error "번들에 존재하지 않는 파일:`n  $($missing -join "`n  ")"
    exit 1
}
Write-Host "  ✅ 의존성 번들 OK (4개 파일)" -ForegroundColor Green

# ─── 2. ERP 산출물 빌드 ──────────────────────────
Write-Host ""
Write-Host "[2/5] ERP 산출물 빌드..." -ForegroundColor Yellow

if (-not $SkipErpBuild) {
    # 봉합 (2026-07-06, 종단설치 P0 — setup 화면 실종 진범): 종전엔 publish 출력을 `| Out-Null`
    #   로 버려 $LASTEXITCODE 가 파이프 마지막(Out-Null=항상0)을 봤다. Web publish 가 중간에
    #   깨져도(오늘 아침 PC 크래시) 게이트를 통과해 LicenseSetupPage 빠진 불완전 WASM 이 출하됐고,
    #   /setup/license 가 NotFound → 부모계정 생성 불가 → 로그인 401(헌법 #20 워크플로우 차단).
    #   → Out-Null 제거(출력 보존)하고 publish 직후 exit code 를 명시 변수로 잡는다.
    # ── W2 (2026-07-07): publish 전 bundle/api 청소 (작업지시서 20260706작-v2, CTO 승인) ──
    #   `dotnet publish -o` 는 출력 폴더를 완전 청소하지 않아, 과거 산출물(옛 wwwroot 5/18~20 잔재)이
    #   새 dll 과 섞여 그대로 출하됐다(진범). publish 전 폴더를 비워 잔재 재유입을 원천 차단한다.
    #   (소스트리 src/HitPan.API/wwwroot 옛 잔재도 별도 삭제+.gitignore 등재 — 재오염원 제거, CTO 지목.)
    if (Test-Path "$BundleDir/api") { Remove-Item -Recurse -Force "$BundleDir/api" }
    # ── W4-0 (2026-07-16, 검증팀 F-1 적발): publish 에 -p:HitPanVersion 주입 ──
    #   종전엔 -Version 이 /DAppVersion(인스톨러)에만 갔고 어셈블리엔 안 갔다. 그래서 EXE 이름은
    #   1.2.33 인데 그 안의 dll 은 Directory.Build.props 폴백(그 이전엔 아예 없어서 1.0.0)이었다.
    #   업데이트 판정·/health·본사 메타핑이 전부 어셈블리 버전을 읽으므로, 이 주입이 빠지면
    #   "인스톨러는 새 버전 / 프로그램은 옛 버전" 으로 갈라져 자동 업데이트가 무한 재적용에 빠진다.
    Write-Host "  → HitPan.API publish (v$Version)..."
    dotnet publish src/HitPan.API/HitPan.API.csproj -c Release -o "$BundleDir/api" -p:HitPanVersion=$Version --nologo
    if ($LASTEXITCODE -ne 0) { Write-Error "HitPan.API publish 실패 (exit $LASTEXITCODE)."; exit 1 }

    Write-Host "  → HitPan.Web publish (v$Version)..."
    dotnet publish src/HitPan.Web/HitPan.Web.csproj -c Release -o "$BundleDir/web" -p:HitPanVersion=$Version --nologo
    if ($LASTEXITCODE -ne 0) { Write-Error "HitPan.Web publish 실패 (exit $LASTEXITCODE)."; exit 1 }

    # ── Web 산출물 완전성 게이트 (2026-07-06 신설, 헌법 #36 실측 스모크의 Web판) ──
    #   빌드 성공(exit 0)이어도 산출물이 완전하다는 보장이 아니다. setup 화면(부모계정 생성 =
    #   신규/재설치 필수 관문)이 WASM 에 실제 담겼는지 라우트 문자열로 실측한다. 없으면 출하 차단.
    $webWasm = "$BundleDir/web/wwwroot/_framework/HitPan.Web.wasm"
    if (-not (Test-Path $webWasm)) {
        Write-Error "  ❌ Web게이트 실패: HitPan.Web.wasm 미생성 ($webWasm). 출시 차단."; exit 1
    }
    $wasmText = [System.Text.Encoding]::UTF8.GetString([System.IO.File]::ReadAllBytes($webWasm))
    foreach ($needle in @('setup/license', 'LicenseSetup')) {
        if ($wasmText -notmatch [regex]::Escape($needle)) {
            Write-Error "  ❌ Web게이트 실패: WASM 에 '$needle' 라우트/컴포넌트 실종 — setup 화면 빠진 불완전 빌드. 출시 차단 (종단 P0 재발)."; exit 1
        }
    }
    Write-Host "  ✅ Web 완전성 게이트 통과 — setup/license 라우트 담김" -ForegroundColor Green

    # ── W1 (2026-07-07, 종단 P0 진범 봉합 — 작업지시서 20260706작-v2, 4인 만장일치+CTO 조건부승인) ──
    #   진범: 터널(test1.hitpan.kr)은 ingress origin=http://localhost:5257(API) 직결이라(3중 실측:
    #   /health 200=API전용·ingress 코드값 5257·WASM바이트=API옛것 일치), 터널로 오는 실고객은
    #   오직 api\wwwroot 의 WASM 으로 화면을 받는다. 그런데 빌드는 web\wwwroot 만 최신 publish 하고
    #   api\wwwroot 는 소스트리 옛 잔재(5/18~20, setup 라우트 없음)를 그대로 실어 → 터널 setup NotFound
    #   → 부모계정 생성 불가 → 로그인 401(헌법 #20 차단). web-server.ps1(5234)은 로컬 전용이라 로컬만 정상.
    #   봉합: API 서빙 제거(v1)는 터널 화면 백지 크래시 P0 오답 — 제거가 아니라 web publish 최신 WASM 을
    #   api\wwwroot 에 복사(갱신)한다. 터널·ingress·포트는 손대지 않는다(헌법 #29 통신 무결성 무손상).
    Write-Host "  → API wwwroot 최신화 (web publish → api\wwwroot 복사)..."
    $apiWwwroot = "$BundleDir/api/wwwroot"
    if (Test-Path $apiWwwroot) { Remove-Item -Recurse -Force $apiWwwroot }
    Copy-Item -Recurse -Force "$BundleDir/web/wwwroot" $apiWwwroot

    # ── W3: api\wwwroot == web\wwwroot 정합 강제 게이트 (CTO 조건, 2벌 드리프트 차단) ──
    #   설치본은 api\wwwroot(5257 서빙)+web\wwwroot(5234 서빙) 2벌 WASM 을 함께 출하(.iss L88·89).
    #   한쪽만 갱신되면 오늘 사고 재발. 두 WASM 의 SHA256 이 다르면 빌드 실패시켜 드리프트를 원천 차단.
    #   (근본 제거=web-server 5234 폐기+5257 단일서빙 one-served-copy 는 P1 백로그 별건.)
    $apiWasm = "$apiWwwroot/_framework/HitPan.Web.wasm"
    if (-not (Test-Path $apiWasm)) {
        Write-Error "  ❌ api정합게이트 실패: api\wwwroot 복사 후 HitPan.Web.wasm 없음. 출시 차단."; exit 1
    }
    $hashWeb = (Get-FileHash $webWasm -Algorithm SHA256).Hash
    $hashApi = (Get-FileHash $apiWasm -Algorithm SHA256).Hash
    if ($hashWeb -ne $hashApi) {
        Write-Error "  ❌ api정합게이트 실패: web\wwwroot($hashWeb) ≠ api\wwwroot($hashApi) — 2벌 드리프트. 출시 차단 (종단 P0 재발)."; exit 1
    }
    Write-Host "  ✅ api\wwwroot 정합 게이트 통과 — web=api WASM 동일($($hashApi.Substring(0,12)))" -ForegroundColor Green

    Write-Host "  ✅ ERP 산출물 빌드 완료" -ForegroundColor Green
} else {
    Write-Host "  ⏭ ERP 빌드 건너뜀 (-SkipErpBuild)"
}

# ─── 3. 워치독 빌드 (Day 7에 추가될 영역, 미존재 시 건너뜀) ─────
Write-Host ""
Write-Host "[3/5] 워치독 빌드..." -ForegroundColor Yellow

if (-not $SkipWatchdog -and (Test-Path "src/HitPan.Watchdog/HitPan.Watchdog.csproj")) {
    Write-Host "  → HitPan.Watchdog publish (v$Version)..."
    # 봉합 (2026-07-06): Out-Null 제거 — $LASTEXITCODE 가 publish 실제 결과를 보게 한다(위 API/Web 동일 사유).
    # 봉합 (2026-07-16, W4-0 검증팀 F-1): -p:HitPanVersion 주입. 워치독 버전은 본사 메타핑이 보는 값이자
    #   업데이트 판정의 "현재 버전"이라, 여기가 빠지면 워치독이 자기를 1.0.0 으로 알고
    #   모든 manifest 를 "새 버전"으로 받아들인다(다운그레이드 방어까지 통째로 무력화).
    dotnet publish src/HitPan.Watchdog/HitPan.Watchdog.csproj `
        -c Release -o "$BundleDir/watchdog" -r win-x64 --self-contained true `
        -p:HitPanVersion=$Version `
        --nologo
    if ($LASTEXITCODE -ne 0) { Write-Error "HitPan.Watchdog publish 실패 (exit $LASTEXITCODE)."; exit 1 }
    Write-Host "  ✅ 워치독 빌드 완료" -ForegroundColor Green
} else {
    Write-Host "  ⏭ 워치독 프로젝트 없음 (Day 7에 추가될 영역)"
    # placeholder 생성 (Inno Setup이 Source 라인을 건너뜀)
    if (-not (Test-Path "$BundleDir/watchdog")) {
        New-Item -ItemType Directory -Path "$BundleDir/watchdog" -Force | Out-Null
    }
}

# ─── 4. DB 덤프 ──────────────────────────────────
Write-Host ""
Write-Host "[4/5] DB 덤프..." -ForegroundColor Yellow

# 봉합 (2026-06-23, 5차 전수조사 SHIP-DDL-01 P1→P0급): 종전엔 universal 본류 빌드가 소스로
#   installer/hitpan_db.sql(38MB 실데이터 덤프 — 재고원장·users·본사 bo_permissions·거래명세서 등
#   헌법 #18/#22 출하 금지 데이터)을 쓰고 게이트는 금지구문(DB명/DEFINER) 1개뿐이라, 본사·실데이터가
#   고객 PC로 출하될 수 있었다. build-installer.ps1(구세대)에만 있던 무결성 게이트 4단을 본류로 이식하고,
#   소스를 검증된 빈 스키마 정본(hitpan_db_clean.sql)으로 통일한다(단일 진실원, 헌법 #19/#35).
$dbDumpSrc = "installer/hitpan_db_clean.sql"   # 124 구조 + 데이터0 + common_codes 시드 (git 추적 정본, 2026-06-29 schema_migrations 편입 123→124 고리4 ①)
# 🔴 2026-11-29 실측 덧 — 윗줄 글의 「124 구조」는 2026-06-29 값이다. 지금 정본 실측 = 테이블 154 · 트리거 3 · 시드 INSERT 2건(common_codes · schema_migrations).
#   글만 낡았고 파일은 그대로다(#36 단일 진실원 · `hitpan_db_clean.sql` 손 0).
$dbDumpDst = "$BundleDir/hitpan_db.sql"

if (-not (Test-Path $dbDumpSrc)) {
    throw "  ❌ installer/hitpan_db_clean.sql 없음. 빈 스키마 정본부터 준비하라 (mariadb-dump --no-data --triggers)."
}

$sql = Get-Content $dbDumpSrc -Raw -Encoding UTF8

# ── 게이트 1: 백도어 테스트계정 0건 ──
$backdoorHits = ([regex]::Matches($sql, 'admin@hitpan\.kr|reseller@hitpan\.kr|tenant@hitpan\.kr|Admin1234')).Count
if ($backdoorHits -gt 0) { throw "  ❌ 게이트1 실패: 백도어 테스트계정 $backdoorHits 건. 출시 차단." }

# 🔴 고침 15 칸 E (2026-11-30 · [3-V] P0-3 · PM 직접대조 §5 · 지시서 §2 ⒞) — 줄끝을 **한 번 정규화**한다.
#   적발: 아래 `DELIMITER` 걷기와 `(?m)^…$` 꼴 검사들은 `\r` 을 못 넘는다. 그래서 정본이 CRLF 로 체크아웃되면
#   그 검사들이 **조용히 죽는다**(기계에 따라 꺼지는 침묵 고장 · 끝 경로는 mariadb CLI 라 해석차는 **새는 쪽으로만** 난다).
#   🔴 이 작업나무 실측(2026-11-30) — `git ls-files --eol` = `i/lf w/crlf` · 레포 `core.autocrlf` = **true** ·
#      작업나무 정본 **5,081줄 전부 CR 있음**. [3-V] 가 걱정한 「CRLF 체크아웃」은 가정이 아니라 **지금 이 체크아웃의 사실**이다
#      (PM 직접대조 §5 의 「CR 0건」은 PM 이 본 체크아웃의 값이고, 기계가 바뀌면 값이 바뀐다 = 그래서 침묵 고장이다).
#   ⇒ ㉠ 여기서 줄끝을 LF 로 한 번 모으고 ㉡ `.gitattributes` 에 `installer/*.sql text eol=lf` 를 박아 **들어오는 쪽도** 묶는다(#36 단일 진실원).
#   자리: 게이트1 **바로 뒤**(= 변이 묶음이 떼어내는 블록 **안**)에 둔다. 읽는 줄(`Get-Content`)은 블록 밖이라
#     거기서 정규화하면 묶음이 그 고침을 **잴 수 없다**(= 묶음에 칸이 0개인 축이 또 생긴다 — 고침 12·13·14 가 세 판 내리 그래서 샜다).
#   게이트1 이 이 줄 위인 까닭: 백도어 검사는 줄끝과 무관한 글자 셈이고, 떼어내는 **시작 닻이 게이트1 첫 줄**이다(닻 글자는 적지 않는다).
$sql = ($sql -replace "`r`n", "`n") -replace "`r", "`n"

# 🔴 고침 18 걸음 ⓐ · 칸 ③ (2026-11-30 · [4] 반려 ③ · 설계 §5) — 루틴 낱말 목록을 **쓰임마다 이름 하나**로 모은다.
#   적발: 같은 뜻의 목록이 **세 벌**로 흩어져 있고 이미 갈라져 있었다(설계 §5-1 실측 · 내가 다시 쟀다 — 명세서 §2):
#     `:415` 덩이 깊이(구조 · `EVENT` **있음** · 머리 닻 있음) · `:542` `$routineDef`(면제 · `EVENT` **없음**) · `:914` 인라인(면제 · `EVENT` **있음**).
#   🔴 `:542` 와 `:914` 는 **같은 일(면제)** 인데 `EVENT` 가 갈렸다 — 고침 16 B3 가 `EVENT` 를 뺄 때 **한쪽만** 고쳤고,
#     바로 그 판이 `:803` 에 스스로 적은 「목록을 **두 벌로 적지 않는다**」를 **같은 판에서** 어겼다.
#   ⇒ 쓰임마다 이름 **하나**로 모은다. 🔴 **왜 한 벌이 아니라 두 이름인가**: 구조와 면제는 **다른 질문**이다.
#     · 구조(덩이 깊이)는 `CREATE EVENT … DO BEGIN … END` 가 **덩이가 맞으므로** `EVENT` 가 **있어야** 한다.
#     · 면제(데이터 동사 검사에서 빼기)는 `EVENT` 가 **있으면 안 된다** — 이벤트는 호출자 없이 **스스로 도는** 루틴이라
#       「몸 안 INSERT 는 import 때 안 돈다」 전제가 **거짓**이다(고침 16 B3 가 적은 까닭 그대로).
#     억지로 한 벌로 묶으면 둘 중 한쪽에서 `EVENT` 를 틀리게 쓴다 ⇒ **둘로 두되 각자 한 자리에만** 적는다.
#   🔴 `\b` 를 값에 함께 담는다 — 묶음 `$needCode` 가 고침 16 표지로 `'(?:TRIGGER|PROCEDURE|FUNCTION)\b'` 를
#     **코드 줄에서** 찾으므로(⬛ 주석으로는 안 채워진다) 그 글자가 코드에 남아 있어야 한다.
$routineWordsStruct = '(?:TRIGGER|PROCEDURE|FUNCTION|EVENT)\b'   # 구조 전용 — 덩이 깊이(`:415`). `EVENT` **유지**
$routineWordsExempt = '(?:TRIGGER|PROCEDURE|FUNCTION)\b'         # 면제 전용 — `$routineDef`·대조 셈. `EVENT` **빠진다**
# 🔴 고침 18 걸음 ⓑ · 칸 ① (2026-11-30 · [4] 반려 P0-ㄱ · 설계 §2·§3) — 조건부 주석 **속에서 온 글자**를 표지로 적는다.
#   적발(설계가 돌려서 반증했고 내가 다시 쟀다 — 명세서 §3): 지시서 앞 판의 「`$routineDef` 에 머리 닻(`^\s*`)을 둔다」는
#     **이 축에 손도 못 댄다.** 아래 조건부 끼워 넣기(`:348` 집안)가 속을 **제자리에** 끼우므로 벡터의 문장 글자는
#     ` CREATE TRIGGER zz   INSERT INTO …` 가 되어 **진짜로 `CREATE` 로 시작한다** ⇒ 닻은 그냥 맞는다.
#   🔴 물어야 할 것은 「문장 안 어디냐」가 아니라 「**주석 속에서 왔나**」다. 게이트가 그것을 **안 기억한 것**이 뿌리다.
#   ⇒ 끼워 넣을 때 표지 문자로 감싸고(글자 **길이 보존** — `' '` 한 자리를 표지 한 자리로 바꾼다),
#     문장마다 **두 몫**(진짜 코드 몫 · 조건부 속 몫)으로 갈라 **각 몫 안에서만** 면제를 받게 한다.
#   표지 글자를 제어문자로 쓰는 까닭: 정상 SQL 글에 올 수 없고(아래 자가 방어가 센다) **한 자리 길이**라 모든 셈이 안 흔들린다.
$zMarkOpen  = [char]1
$zMarkClose = [char]2
$script:sqlMarkerInInput = $false   # 🔴 자가 방어 — 입력 DDL 에 표지 글자가 이미 있으면 깃발을 세운다(표지 위조 금지)

# 🔴 고침 12 #1 (2026-11-30 · [4-X] HQA ② · 지시서 §2-1) — `Get-SqlStatementList` 정의를 **여기로 옮겼다**(옮김만 · 함수 글자 손 0).
#   까닭: 게이트2 도 **문장 목록**(문자열 속 비움 · 주석 걷음)에서 금지 구문을 세야 하는데, 정의가 게이트3 자리(종전 255행)에 있어 게이트2 가 쓸 수 없었다.
#   자리: 지시서는 「게이트1 앞」이었지만, 변이 묶음이 떼어내는 **시작 닻이 게이트1 첫 줄**(바로 아래 `$backdoorHits` 셈 줄)이다.
#     🔴 이 글에 그 닻 글자를 **그대로 적으면** 묶음의 「닻이 하나가 아니다」 점검이 선다(고침 12 때 실제로 한 번 섰다) ⇒ 닻 글자는 안 적는다.
#     그 앞에 두면 함수가 떼어낸 블록 **밖**으로 나가 표지 `Get-SqlStatementList` 가 빠져 묶음이 선다(지시서 §6 「닻·표지 깨뜨리기 금지」).
#     ⇒ 닻을 지키는 **가장 앞자리 = 게이트1 바로 뒤**. 함수 안에서 고친 것은 아래 고침 12 #2(미종료 블록 주석 깃발 · 안전한 Substring) 두 자리뿐이다.
function Get-SqlStatementList {
    param([string]$Body)
    # 🔴 고침 18 걸음 ⓑ ⒎ 자가 방어 — 입력 글에 **표지 글자가 이미 있으면** 깃발을 세운다(아래 게이트2 가 막는다).
    #   까닭: 표지를 위조해 넣으면 「진짜 코드 몫」을 「조건부 속 몫」으로 둔갑시켜 면제를 훔칠 수 있다.
    #   정상 SQL 글에 제어문자 `0x01`·`0x02` 는 올 수 없다(정본 실측 0건 — 명세서 §3) ⇒ 있으면 **못 읽는 꼴**로 보아 막는 쪽.
    if ($Body.IndexOf($zMarkOpen) -ge 0 -or $Body.IndexOf($zMarkClose) -ge 0) { $script:sqlMarkerInInput = $true }
    $out = New-Object System.Collections.ArrayList
    $buf = New-Object System.Text.StringBuilder
    # 🔴 고침 7([4] 5차 P3 5-2) — `DELIMITER xx` 는 **SQL 이 아니라 클라이언트 지시**다. 줄째 남겨 두면
    #   손으로 쓴 `DELIMITER $$ CREATE PROCEDURE … BEGIN …` 에서 `$$` 가 덩이 머리에 남아 `BEGIN` 의 「머리가 CREATE…PROCEDURE」 조건이 깨져
    #   적법한 루틴이 **거짓 차단**됐다(정본은 `;;` 라 지금 영향 0 · 그래도 사고 꼴이라 받는다). ⇒ 가름 전에 그 줄만 지운다.
    # 🔴 고침 8([3-V] 6차 6-C) — 지우는 조건을 **홀로 있는 줄**로 좁힌다. 종전은 줄 끝까지 지워
    #   `DELIMITER ; INSERT INTO users …;` 한 줄이면 **데이터 문장까지 함께 사라졌다**(그 꼴은 실제로 돌지 않지만 의심은 남긴다).
    # ⬛ [낡은 줄 · 고침 8 전] $Body = [regex]::Replace($Body, '(?im)^[ \t]*DELIMITER\b.*$', ' ')
    # 🔴 고침 15 칸 E — 줄끝 글자(`\r`)를 넘긴다. 위에서 `$sql` 을 LF 로 모았으므로 지금은 영향 0 이지만,
    #   이 함수는 `$Body` 를 **인자로** 받는다(다른 길로 CRLF 가 들어올 수 있다) ⇒ 두 자리 다 묶는다(막는 쪽 · 더하기만).
    # ⬛ [낡은 줄 · 고침 15 전 · `[ \t]` 에 `\r` 이 없어 **CRLF 줄에서는 안 걸렸다**([3-V] P0-3)] $Body = [regex]::Replace($Body, '(?im)^[ \t]*DELIMITER[ \t]+\S+[ \t]*$', ' ')
    $Body = [regex]::Replace($Body, '(?im)^[ \t\r]*DELIMITER[ \t]+\S+[ \t\r]*$', ' ')
    $txt = $Body; $i = 0; $depth = 0
    while ($i -lt $txt.Length) {
        $ch = $txt[$i]
        $nx = if ($i + 1 -lt $txt.Length) { $txt[$i + 1] } else { [char]0 }
        # `#` 주석 · 줄끝 `--` 주석 → 줄 끝까지 버린다(MySQL 은 `--` 뒤에 공백·줄끝이 와야 주석이다)
        if ($ch -eq '#' -or ($ch -eq '-' -and $nx -eq '-' -and ($i + 2 -ge $txt.Length -or [char]::IsWhiteSpace($txt[$i + 2])))) {
            while ($i -lt $txt.Length -and $txt[$i] -ne "`n") { $i++ }
            [void]$buf.Append(' '); continue
        }
        if ($ch -eq '/' -and $nx -eq '*') {
            # 🔴 고침 12 #2 (2026-11-30 · [4] 독립실측 ⒜ A4·A5·A7·A8) — 닫는 표지(`*/`)를 **못 찾은 사실을 적는다.**
            #   종전은 조용히 글 끝으로 닫아 버려(`$close = $txt.Length - 2`) **그 뒤 글이 통째로 사라졌다**:
            #   미종료 민 `/*` 다음의 `INSERT INTO users`(A4) · `LOAD DATA`(A5) · `CREATE TABLE`(A8) 이 게이트 눈에서 없어져 **전부 PASS** 했다.
            #   문자열 미종료(`$sqlUnterminated`)와 BEGIN 짝(`$sqlDepthLeft`)은 적어 막는데 **블록 주석 미종료만 깃발이 없었다**
            #   = 이 게이트가 스스로 적은 「못 읽으면 막는 쪽」과 **반대 방향**. ⇒ 같은 대접으로 적고, 게이트2 가 막는다(위 고침 12 #3).
            #   또 글이 `/*!` 로 **끝나면** `$close` 가 `$j` 보다 앞서 .NET Substring 날 예외가 났다(A7 = 묶음 「장치오류」)
            #   ⇒ 길이를 거꾸로 잡지 않게 가두고, 꼬리가 글 밖이면 빈 글로 받는다(예외 0 · 게이트 문장으로 선다).
            # ⬛ [낡은 줄 · 고침 12 전 · 못 찾은 사실을 적지 않았다] if ($close -lt 0) { $close = $txt.Length - 2 }
            # 🔴 고침 14 #1 (2026-11-30 · [3-V] 반려 요건 1 · 신-1 P0) — `/*M!NNNNN … */` 를 `/*!NNNNN … */` 와 **같은 대접**으로 본다.
            #   적발: 아래 판정이 `/*` 다음 **한 글자가 `!` 인지만** 보아 `/*M!` 는 이 분기를 타지 못하고 **민 주석으로 떨어져 속이 통째로 버려졌다.**
            #   그러나 `/*M!NNNNN … */` 는 **MariaDB 전용 실행 구문**이다 — 판 번호가 맞으면 서버가 **실행한다**.
            #   🔴 정본 자신이 그 꼴을 **3곳** 쓴다(`hitpan_db_clean.sql:10` · `:26` · `:5079`). `:26`·`:5079` 는 우리 서버(11.4.10 = 110410 ≥ 100616)에서 **실제로 도는 문장**이다.
            #   그래서 이 꼴이 실행된다는 것은 가정이 아니라 **정본의 사실**이고, 게이트 2·3·4 는 그 안을 **눈이 아예 없이** 지나쳤다:
            #   `/*M!100000 INSERT INTO `users` … */;` · `CREATE DATABASE` · `USE` · `LOAD DATA` · `DEFINER=` 가 **전부 PASS** 했고
            #   게이트 숫자는 정본과 **한 자리도 다르지 않았다**([3-V] §3 · 내 손 재현 — 고침 14 전 11벡터 실측).
            #   ⇒ 판정을 **한 자리**에서 한다: 조건부 실행 구문의 `!` 자리를 먼저 찾고(`/*!` 면 `i+2` · `/*M!` 면 `i+3`), 그 뒤는 **종전 글 그대로**.
            #   이 게이트가 스스로 적은 원칙(고침 3 ㉠ 「`/*! … */` 는 주석이 아니라 실행 구문이다」)과 같은 방향이다.
            # ⬛ [낡은 줄 · 고침 14 전 · `/*M!` 를 못 보았다] if ($i + 2 -lt $txt.Length -and $txt[$i + 2] -eq '!') {
            # ⬛ [낡은 줄 · 고침 14 전 · 머리글에 `/*M!NNNNN` 이 빠져 있었다] # 조건부 실행 구문 — 머리(`/*!NNNNN`)만 버리고 **속을 그대로 흘려보낸다**
            # ⬛ [낡은 줄 · 고침 14 전]                          $j = $i + 3
            $close = $txt.IndexOf('*/', $i + 2)
            if ($close -lt 0) { $script:sqlUnterminatedComment = $true; $close = $txt.Length - 2 }
            $bangAt = -1
            if ($i + 2 -lt $txt.Length -and $txt[$i + 2] -eq '!') { $bangAt = $i + 2 }
            elseif ($i + 3 -lt $txt.Length -and ($txt[$i + 2] -eq 'M' -or $txt[$i + 2] -eq 'm') -and $txt[$i + 3] -eq '!') { $bangAt = $i + 3 }
            if ($bangAt -ge 0) {
                # 조건부 실행 구문 — 머리(`/*!NNNNN` · `/*M!NNNNN`)만 버리고 **속을 그대로 흘려보낸다**
                $j = $bangAt + 1
                while ($j -lt $txt.Length -and [char]::IsDigit($txt[$j])) { $j++ }
                if ($close -lt $j) { $close = $j }   # 🔴 고침 12 #2 — 음수 길이 막기(A7 · 글 끝이 `/*!`)
                # 🔴 고침 15 칸 C (2026-11-30 · 지시서 §2 ⒝) — **판 번호를 견준다.** 종전은 숫자를 건너뛰기만 하고 **한 번도 보지 않았다**:
                #   `/*M!999999`(어떤 서버도 안 닿는 수 · 정본 `hitpan_db_clean.sql:10` 자신이 쓴다)와
                #   `/*M!100616`(11.4.10 = 110410 ≥ 100616 이라 **우리 서버에서 도는 수** · 정본 `:26` · `:5079`)를 똑같이 다뤘다.
                #   ⇒ 둘 다 **속을 검사한다**(어느 쪽이든 막는 쪽으로 틀린다 — 해석차가 새는 쪽으로만 나기 때문).
                #     닿는 수 = 우리 서버가 **실행한다** · 안 닿는 수 = 다른 서버·다음 판에서 **실행될 수 있다** ⇒ 검사 대상에서 빼는 근거가 없다.
                #   그리고 **읽을 수 없는 판번호는 막는다**: MariaDB·MySQL 판번호는 5~6자리다(`mariadb-dump` 실측 = 5자리 `/*!40101` · 6자리 `/*M!100616`).
                #     7자리 이상이면 어느 서버에서 도는지 **우리가 셀 수 없다** ⇒ 이 게이트가 스스로 적은 「못 읽으면 막는 쪽」으로 받는다.
                #   정본 영향 0 실측(2026-11-30): 조건부 표지 **649곳** 전부 5~6자리(`/*!40101` 468 · `/*!50001` 126 · `/*!50003` 42 ·
                #     `/*!40014` 4 · `/*!50017` 3 · `/*!40103` 3 · `/*M!100616` 2 · `/*M!999999` 1) · **7자리 이상 0건**.
                # 🔴 고침 17 (2026-11-30 · `Z01` · 본표 **W-X-40** 의 안 닫힌 부분 · 지시서 §4) — 판 번호를 **「삼킴 판단」에까지** 들이댄다.
                #   여기서 판 번호를 **세고도** 그 값을 아래 덩이(BEGIN…END) 모으기에는 **안 썼다**(고침 15·16 은 금지 구문 검사에만 썼다).
                #   아래 `$condFutureHere` 가 그 값을 **덩이 판단까지 나르는 유일한 끈**이다.
                $condFutureHere = $false
                $condDigits = $j - ($bangAt + 1)
                if ($condDigits -gt 6) { $script:sqlCondUnreadable = $true }
                elseif ($condDigits -eq 0) { $script:sqlCondAlways++ }
                elseif ([int64]$txt.Substring($bangAt + 1, $condDigits) -le $script:sqlServerVerId) { $script:sqlCondReach++ }
                # ⬛ [낡은 줄 · 고침 17 전 · 안 닿는 수를 **세기만** 하고 덩이 판단에 안 썼다 — 줄 그대로 보존]
                # ⬛ else { $script:sqlCondFuture++ }
                else { $script:sqlCondFuture++; $condFutureHere = $true }
                $tailAfter = ''
                if ($close + 2 -lt $txt.Length) { $tailAfter = $txt.Substring($close + 2) }
                # 🔴 고침 15 칸 B (2026-11-30 · PM 직접대조 §2 `N5`·`N5b`·`N5c` — **P0 되돌림 + P0 선재**) — 속에 `/*` 가 **또 열리면 막는다.**
                #   적발: `/*M!999999 /* */` 는 우리 눈과 서버의 해석이 **갈린다**.
                #     우리: 첫 `*/` 로 닫고 속(` /* `)을 흘려보낸다 ⇒ 그 ` /* ` 가 **다시 주석을 열어** 뒤 문장(실 `tenant_id` INSERT)을 삼킨다.
                #       삼키고도 뒤에 `/* pad */` 가 있으면 닫는 표지를 찾으므로 `sqlUnterminatedComment` 깃발이 **서지 않는다** ⇒ 조용히 PASS.
                #     서버: MariaDB·MySQL 은 주석을 **중첩하지 않는다** ⇒ 판번호가 안 닿으면 통째로 건너뛰고 **그 다음 INSERT 를 실행한다.**
                #   ⇒ 해석이 갈리는 꼴은 **읽을 수 없는 꼴**이다. `$sqlUnterminated` 집안과 **같은 원칙**으로 막는다(지시서 칸 B).
                #   🔴 고침 13 은 이 꼴을 BLOCK 했고(`/*M!` 를 몰라 통째로 버려서 INSERT 가 문장 머리에 섰다) 고침 14 가 **열었다**
                #     = 「눈이 생기자 눈먼 곳이 옮겨 갔다」(지시서 §2 ⒜). 눈을 끄지 않고 **갈림 자체를 막아** 양쪽을 닫는다.
                #   정본 영향 — 아래 묶음 `P01`(정본 그대로) PASS 로 센다(조건부 속에 `/*` 든 곳 0건).
                $condInside = $txt.Substring($j, $close - $j)
                # 🔴 고침 16 (A6·A7) 2026-11-30 — 칸 B 의 **거짓 차단을 좁힌다**(지시서 §3 A · [4] D-2 · PM 직접대조 §10).
                #   적발: `$condInside.Contains('/*')` 는 **날 글자**를 본다 ⇒ 조건부 주석 속에 `/*` 가 **적법하게** 오는 두 길을 함께 막았다
                #     ㉠ 옵티마이저 힌트 `/*+ … */`(A6) ㉡ **문자열 안**의 `/*`(A7 — `/*!40101 SET @x='/*' */`).
                #   🔴 무게: `mariadb-dump` 는 루틴(트리거·프로시저·함수) 몸을 **글자째** `/*!50003 … */` 안에 담는다
                #     ⇒ 조건부 주석 **속에 `/*` 가 오는 길이 정상 덤프에 실재한다**(정본 트리거 3개가 그 꼴 · `hitpan_db_clean.sql:2800`·`:2815`·`:3996`).
                #     누가 트리거 몸에 `/* 설명 */` 한 줄을 넣거나 **정본을 다시 뽑는 순간** 출하가 선다 = 거짓 차단은 사업을 멈춘다(이 문이 넉 달 죽은 뿌리).
                #   ⇒ 막는 쪽은 그대로 두고 **두 길만 이름으로 뺀다**: ㉠ 문자열 속을 비운 사본에서 보고 ㉡ `/*+`(힌트)는 세지 않는다.
                #     느슨해지지 않는 까닭: 참 양성 두 꼴은 둘 다 남는다 — `B27`(`/*!40000 /*!40000 …`)은 `/*!` 라 `(?!\+)` 에 걸리고,
                #     `H05`(`/*M!999999 /* */`)는 민 `/*` 라 그대로 걸린다. **문자열이 안 닫히면** 사본 regex 가 안 맞아 `/*` 가 남아 **막는 쪽**으로 떨어진다.
                # ⬛ [낡은 줄 · 고침 16 전 · 날 글자를 보아 적법한 두 길(힌트 · 문자열 속)을 함께 막았다 — 줄 그대로 보존]
                # ⬛ if ($condInside.Contains('/*')) { $script:sqlCondUnreadable = $true }
                $condProbe = [regex]::Replace($condInside, "'(?:\\.|''|[^'])*'", "''")
                $condProbe = [regex]::Replace($condProbe, '"(?:\\.|""|[^"])*"', '""')
                if ($condProbe -match '/\*(?!\+)') { $script:sqlCondUnreadable = $true }
                # 🔴 고침 17 (2026-11-30 · `Z01` · 본표 **W-X-40** · 지시서 §4 가설을 내가 실측으로 확인했다 — 명세서 §4) —
                #   **닿지 않는 판 번호의 조건부 주석 속 글은 「덩이 머리」로 읽지 않는다.**
                #   적발(세 판 14·15·16 내리 PASS · 내 손 실측):
                #     `/*M!999999 CREATE PROCEDURE BEGIN */;` + `INSERT INTO users …;` + `/*M!999999 END */;`
                #     ⇒ 🔴 **서버는 실행하고 게이트는 안 본다.** `999999` 는 어떤 서버 판도 안 닿는 수라 서버는 주석을 **통째로 건너뛰고**
                #        가운데 INSERT 를 **그냥 실행한다**([3-V] 가 실 MariaDB 11.4.10 에서 **읽기만** 으로 쟀다 — 두 문장 독립 실행).
                #        게이트는 거꾸로 속의 `CREATE PROCEDURE … BEGIN` 을 **루틴 머리로 믿어** `END` 까지 한 덩이로 삼키고,
                #        그 덩이는 `$routineDef` **면제**에 걸려 데이터 동사 검사에서 빠진다(고침 16 의 `CREATE TABLE` 가드도 머리가 달라 안 걸린다).
                #   ⇒ 고침: 안 닿는 수일 때만 속의 **덩이 기계 두 낱말(`BEGIN`·`END`)** 을 비운다. 그러면 `;` 가 문장을 제대로 쪼개
                #     가운데 INSERT 가 **홀로 드러나** 종전 데이터 동사 검사(게이트4)에 걸린다.
                #   🔴 **반대쪽을 안 깼다** — `mariadb-dump` 는 루틴 몸을 **닿는 판 번호**(`/*!50003 …*/`)에 담고 정본 트리거 3개가 그 꼴이다.
                #     이 고침은 `$condFutureHere`(= **안 닿는 수**)일 때만 돌므로 **닿는 수는 지금처럼 읽는다**(정본 실측 = §4 표).
                #   🔴 **판 번호 기준을 새로 세우지 않았다**(지시서 §4 ⚠️) — 이미 쓰던 `$script:sqlServerVerId`(서버 판) · 5~6자리 규칙을 **그대로** 썼다.
                #   왜 두 낱말만 비우나(좁힘의 근거): `CREATE`·`TRIGGER`·`DATABASE` 따위를 같이 비우면 **안 닿는 조건부 속 `CREATE DATABASE`·`USE` 가
                #     게이트2 눈에서 사라진다** = 되돌림. `BEGIN`·`END` 는 **덩이 깊이에만** 쓰이는 낱말이라 비워도 다른 판정이 눈을 안 잃는다
                #     (동적 SQL 자리 닻의 `BEGIN` 은 고침 16 의 `$dynStmtShape` 문법 꼴이 받친다 — 묶음 `Z02` 가 PASS 아닌 BLOCK 으로 받친다).
                #   정본 영향 0 실측(2026-11-30 · 내 손): 정본의 **안 닿는** 조건부는 `/*M!999999` **1곳**(`:10`)뿐이고 그 줄에 `BEGIN`·`END` **0건**.
                if ($condFutureHere) { $condInside = [regex]::Replace($condInside, '(?i)\b(?:BEGIN|END)\b', ' ') }
                # ⬛ [낡은 줄 · 고침 12 전 · 꼬리를 늘 Substring 해 글 끝 꼴에서 터졌다] $txt = $txt.Substring(0, $i) + ' ' + $txt.Substring($j, $close - $j) + ' ' + $txt.Substring($close + 2)
                # ⬛ [낡은 줄 · 고침 15 전 · 속을 꺼내 쓰기만 하고 **중첩을 보지 않았다**] $txt = $txt.Substring(0, $i) + ' ' + $txt.Substring($j, $close - $j) + ' ' + $tailAfter
                # 🔴 고침 18 걸음 ⓑ ⒈ (2026-11-30 · [4] 반려 P0-ㄱ · 설계 §3-2 ⒈) — 끼워 넣는 속을 **표지로 감싼다.**
                #   종전은 앞뒤에 **공백 한 자리**를 두었다 ⇒ 끼운 뒤에는 그 글자가 「조건부 속에서 왔다」는 사실이 **사라졌다**
                #   = 속의 `CREATE`+`TRIGGER` 가 **면제증**이 되어 밖의 데이터 문장·`CALL` 을 덮었다(P0-ㄱ 본체).
                #   🔴 **글자 길이를 그대로 지킨다** — 공백 한 자리를 표지 한 자리로 바꾼다. 아래에서 문장마다 표지를
                #     **공백으로 되돌린 몫**(`$stmtList`)을 만들므로 종전 판정은 **글자가 한 자리도 안 바뀐다**(값 불변).
                # ⬛ [위 한 줄 = 낡은 글 · 글자 그대로 보존 · 고침 19 ⓚ 정정 — **「값 불변」은 조건부다**:
                #    `$stmtList` **글자**는 같지만 `$txt` 를 직접 읽는 길(`:277` 줄끝 `--` 가름 · `:472` `END` 닻)은 표지에 걸린다.
                #    까닭·실측은 아래 `$bufHead` 자리의 고침 19 ⓚ 절에 적었다]
                # ⬛ [낡은 줄 · 고침 18 전 · 속을 **표지 없이** 끼워 넣어 「어디서 왔나」를 잃었다 — 줄 그대로 보존]
                # ⬛ $txt = $txt.Substring(0, $i) + ' ' + $condInside + ' ' + $tailAfter
                $txt = $txt.Substring(0, $i) + $zMarkOpen + $condInside + $zMarkClose + $tailAfter
                continue
            }
            $i = $close + 2; [void]$buf.Append(' '); continue
        }
        if ($ch -eq "'" -or $ch -eq '"') {
            # 문자열 — 속을 비운다(값이 있었다는 자리만 남긴다). 겹친 따옴표 · 역슬래시 피함 처리.
            # 🔴 고침 5([3-V] 4차 4-D) — 짝이 안 맞아 **글 끝까지 닫히지 않으면** 「못 읽음」으로 적어 둔다(= 막는 쪽).
            $q = $ch; $i++; $closed = $false
            while ($i -lt $txt.Length) {
                if ($txt[$i] -eq '\') { $i += 2; continue }
                if ($txt[$i] -eq $q) {
                    if ($i + 1 -lt $txt.Length -and $txt[$i + 1] -eq $q) { $i += 2; continue }
                    $i++; $closed = $true; break
                }
                $i++
            }
            if (-not $closed) { $script:sqlUnterminated = $true }
            [void]$buf.Append("''"); continue
        }
        if ($ch -eq '`') {
            # 백틱 이름 — 이름이 필요하므로 **그대로** 둔다(속의 `;` 는 이 안에서 소비되므로 문장을 쪼개지 않는다)
            # 🔴 고침 5([4] 4차 P2 4-4) — 겹친 백틱(``)은 **이름 안의 백틱**이다(MySQL 정규 이스케이프).
            #   종전은 쌍의 첫 백틱에서 끊어 남은 백틱이 **새 구역을 열어 뒤 문장을 삼켰다**(새는 쪽) ⇒ 한 글자로 건너뛴다.
            # 🔴 고침 14 #3 (2026-11-30 · [3-V] 반려 요건 3 · 신-3 P1) — **미종료 백틱에 네 번째 깃발**을 세운다.
            #   적발: 게이트는 「못 읽으면 막는 쪽」을 세 번 적었다(미종료 문자열 · 짝 안 맞는 `BEGIN` · 미종료 블록 주석).
            #   그런데 **백틱 고리에만 `$closed` 판정이 아예 없어** 짝 없는 백틱이 글 끝까지 조용히 먹고 **깃발을 안 세웠다**
            #   ⇒ `` SELECT `x `` 뒤에 붙인 `INSERT INTO `users` SET … tenant_id='t-real-004'` 가 머리를 `SELECT` 로 바꿔 달고
            #      **데이터 문장으로 세어지지 않은 채 PASS** 했다(고침 14 전 내 손 실측 = PASS).
            #   ⇒ 다른 세 깃발과 **같은 꼴**로 적는다(아래 게이트2 `throw` + 게이트3·4 `throw` = **두 겹**).
            # ⬛ [낡은 줄 · 고침 14 전 · 닫힘 여부를 아무 곳에도 적지 않았다] [void]$buf.Append($ch); $i++
            # ⬛ [낡은 줄 · 고침 14 전 · 닫는 백틱을 먹고도 「닫혔다」를 안 적었다] [void]$buf.Append('`'); $i++; break
            [void]$buf.Append($ch); $i++; $btClosed = $false
            while ($i -lt $txt.Length) {
                if ($txt[$i] -eq '`') {
                    if ($i + 1 -lt $txt.Length -and $txt[$i + 1] -eq '`') { [void]$buf.Append('``'); $i += 2; continue }
                    [void]$buf.Append('`'); $i++; $btClosed = $true; break
                }
                [void]$buf.Append($txt[$i]); $i++
            }
            if (-not $btClosed) { $script:sqlUnterminatedBacktick = $true }
            continue
        }
        if ([char]::IsLetter($ch) -or $ch -eq '_') {
            $k = $i
            while ($k -lt $txt.Length -and ([char]::IsLetterOrDigit($txt[$k]) -or $txt[$k] -eq '_')) { $k++ }
            $word = $txt.Substring($i, $k - $i)
            # ⬛ [낡은 줄 · 고침 5 전 · 낱말 `BEGIN` 이면 무조건 깊이를 올렸다] if ($word -ieq 'BEGIN') { $depth++ }
            # 🔴 고침 5([4] 4차 P1 4-1 · 4-2) — `BEGIN;` **홀로는 트랜잭션 시작**(= START TRANSACTION)이고 정규 SQL 이다.
            #   종전은 그것도 덩이로 보아 깊이를 올리고 짝 `END` 를 못 만나 **그 뒤의 모든 `;` 를 안 쪼갰다** ⇒ 뒤 문장 전부가 한 덩이가 되어
            #   데이터 문장이 **안 보였다**(손으로 쓴 시드 SQL 의 가장 흔한 꼴). ⇒ 덩이로 보는 것은 **문장 머리가 `CREATE … TRIGGER/PROCEDURE/FUNCTION/EVENT` 일 때만**.
            # 🔴 고침 16 (B1·B2) 2026-11-30 — **삼킴을 뿌리에서 막는다**(지시서 §3 B · [3-V] 고침 15 반려 P0-1 · PM 직접대조 §9-2).
            #   적발: 조건부 주석 속이 흘러 들어오므로 `CREATE TABLE zz (…) ENGINE=InnoDB /*M!999999 PROCEDURE BEGIN */;` 가
            #     모은 글로는 `CREATE … PROCEDURE … BEGIN` 이 되어 **아래 조건이 참**이 된다 ⇒ `$depth` 가 서고 **뒤의 `;` 가 문장을 안 쪼갠다**
            #     ⇒ `CREATE TABLE` + `INSERT INTO users …` + `END` 이 **한 문장**이 되고, 그 머리가 `CREATE TABLE` 이라
            #        게이트3·4 루프의 `$tableHead` 가 맞아 **`continue`** 로 빠진다 = 데이터 동사 검사에 **닿지도 못한다**.
            #        (`/*M!999999 END */` 로 `END` 를 흘려보내 깊이를 0 으로 되돌리므로 `$sqlDepthLeft` 깃발도 **안 선다** = 조용히 PASS.)
            #   🔴 서버 쪽 교차근거([3-V] 가 실 MariaDB 11.4.10 에서 **읽기만** 으로 쟀다): `/*M!999999 …*/` 는 판번호 미달이라 서버가 **건너뛰고**
            #     뒤 문장을 **독립 실행**한다 ⇒ 게이트는 한 문장으로 삼키고 서버는 두 문장으로 돈다. **해석차가 새는 쪽으로만** 난다.
            #   ⇒ 고침: **`CREATE TABLE` 머리는 덩이(BEGIN…END)를 열 수 없다.** 표 정의에 `BEGIN…END` 몸은 없다(SQL 문법).
            #     이 자리가 `continue` **앞**이다 — 고침 15 는 같은 병을 `continue` **뒤**에서 고쳐 안 들었다(PM §9-2 「문 앞에서 돌아서 나가는 길」).
            #     거짓 차단 0 인 까닭: 적법한 루틴 머리(`CREATE PROCEDURE`·`CREATE TRIGGER`·`CREATE FUNCTION`·`CREATE EVENT`)는 이 되보기에 안 걸린다
            #       (묶음 `P07`·`P08`·`P11`·`P13`·`P44`·`P45`·`K02` 가 PASS 로 받친다) · 백틱 칸 이름 속 `BEGIN` 은 훑는 장치가 낱말로 안 읽는다.
            # ⬛ [낡은 줄 · 고침 16 전 · `CREATE TABLE` 머리도 덩이를 열 수 있었다(삼킴) — 줄 그대로 보존]
            # ⬛ if ($buf.ToString() -match '(?is)^\s*CREATE\b.*\b(TRIGGER|PROCEDURE|FUNCTION|EVENT)\b') { $depth++ }
            if ($word -ieq 'BEGIN') {
                # 🔴 고침 18 걸음 ⓑ ⒈ 의 **되돌림을 막는 한 줄** (2026-11-30 · 🔴 **묶음이 내 첫 판을 4칸으로 잡았다** — 명세서 §6-4)
                #   적발: 표지(`0x01`·`0x02`)는 .NET `\s` 에 **들어가지 않는다**(`\s` = `[\f\n\r\t\v\x85\p{Z}]`).
                #     그래서 표지를 넣자 **아래 머리 닻 `^\s*CREATE` 가 안 맞게 됐고** `BEGIN` 이 `$depth` 를 못 올렸다 ⇒
                #     `mariadb-dump` 꼴 트리거(`/*!50003 CREATE*/ /*!50003 TRIGGER … BEGIN … ; … END */`)의 몸이 `;` 로 **쪼개져**
                #     ㉠ 몸 안 `INSERT INTO stock_ledger` 가 홀로 선 문장이 되어 **적법 덤프가 거짓 차단**됐고(묶음 `P07`·`P08`)
                #     ㉡ 짝 없는 `BEGIN` 깃발(`$sqlDepthLeft`)이 **아예 안 서서** 막던 꼴이 열렸다(묶음 `B46`·`H03` = 되돌림).
                #   🔴 이 자리가 **고침 18 전체에서 머리 닻이 유일하게 일을 하는 곳**이다(다른 닻은 전부 몫·`Plain` 글자에 걸린다).
                #   ⇒ 표지를 **공백으로 되돌린 사본**으로 판정한다. 표지는 **종전에 공백이던 자리**이므로
                #     이 사본은 고침 18 전 글자와 **한 자리도 다르지 않다** ⇒ 아래 두 판정은 **값 불변**(묶음 181/181 로 받친다).
                # ⬛ [위 세 줄 = 낡은 글 · **글자 그대로 보존**(원칙 #1) · 고침 19 ⓚ 가 조건을 붙여 정정했다 — 아래 다섯 줄]
                # 🔴 고침 19 걸음 ⓚ (2026-11-30 · [4] P1-1 · 지시서 §2 ⓚ) — 🔴 **「유일하게」는 거짓이다.**
                #   [4] 가 실측으로 반증했고 PM 이 코드에서 확인했다: 표지는 `\s` 뿐 아니라 **`[char]::IsWhiteSpace` 에도 안 들어간다**
                #   ⇒ **표지가 든 날 `$txt` 를 직접 읽는 판정 경로가 적어도 둘 더 있다**:
                #     ㉠ `:277` 줄끝 `--` 주석 가름(`IsWhiteSpace($txt[$i+2])`) — 🔴 **verdict 가 실제로 뒤집혔다**
                #        (`/*!50003 SELECT 1 --*/ INSERT INTO employees … VALUES (…)` = 고침 18 BLOCK ↔ 종전 PASS).
                #        🔴 **방향이 안전 쪽이다** — 실 MariaDB 는 `--*/` 를 줄 주석으로 보지 않으므로 **고침 18 쪽이 서버와 같다**
                #        ⇒ 🔴 **코드를 종전으로 되돌리지 않는다**(되돌리면 구멍이 되살아난다 · PM 결재 §7 ⒟). 글만 고친다.
                #     ㉡ `:472` `END` 닻(`$rest = $txt.Substring($k)` + `^\s*(IF|WHILE|…)`) — 🔴 **미확정**이다
                #        ([4] 가 벡터 2개로 못 흔들었고 **「안전하다고 안 적었다」**) ⇒ 열린 채로 적어 둔다(대장 거리).
                #   ⇒ 🔴 **「값 불변」은 조건부로만 참이다**: `$stmtList` **글자**는 종전과 같으나(참),
                #     위 ㉠·㉡ 처럼 **`$txt` 를 직접 읽는 길**에서는 갈린다 ⇒ **「길이 안 갈리는 입력에서만 값 불변」**이라 읽어야 한다.
                #   regex 가 아니라 날 글자 바꾸기로 한다(제어문자를 문자 묶음에 넣으면 글꼴 사고가 난다 — 이 PC 에서 겪은 집안).
                # ⬛ [낡은 줄 · 이 판 안에서 고친 것 · 표지가 든 날 글로 판정해 머리 닻이 죽었다] $bufHead = $buf.ToString()
                $bufHead = $buf.ToString().Replace([string]$zMarkOpen, ' ').Replace([string]$zMarkClose, ' ')
                # 🔴 고침 18 걸음 ⓐ · 칸 ③ — 낱말 목록을 **구조 전용 단일 진실원**(`$routineWordsStruct`)에서 가져온다.
                #   `EVENT` 는 **그대로 있다**(구조 판정이므로 있어야 한다 — 위 정의 자리의 까닭). 글자는 한 자리도 안 바뀐다
                #   (`(TRIGGER|PROCEDURE|FUNCTION|EVENT)` → `(?:TRIGGER|PROCEDURE|FUNCTION|EVENT)` = **잡는 묶음만 비잡기로**, 이 판정은 참·거짓만 쓴다).
                # ⬛ [낡은 줄 · 고침 18 전 · 목록을 **여기에도** 적어 세 벌이 됐다 — 줄 그대로 보존]
                # ⬛ if (($bufHead -match '(?is)^\s*CREATE\b.*\b(TRIGGER|PROCEDURE|FUNCTION|EVENT)\b') -and ($bufHead -notmatch '(?is)^\s*CREATE\s+(?:OR\s+REPLACE\s+)?(?:TEMPORARY\s+)?TABLE\b')) { $depth++ }
                if (($bufHead -match ('(?is)^\s*CREATE\b.*\b' + $routineWordsStruct)) -and ($bufHead -notmatch '(?is)^\s*CREATE\s+(?:OR\s+REPLACE\s+)?(?:TEMPORARY\s+)?TABLE\b')) { $depth++ }
            }
            elseif ($word -ieq 'END') {
                $rest = $txt.Substring($k)
                if ($rest -notmatch '^\s*(IF|WHILE|LOOP|CASE|REPEAT)\b') { if ($depth -gt 0) { $depth-- } }
            }
            [void]$buf.Append($word); $i = $k; continue
        }
        if ($ch -eq ';' -and $depth -eq 0) {
            [void]$out.Add($buf.ToString()); $buf = New-Object System.Text.StringBuilder; $i++; continue
        }
        [void]$buf.Append($ch); $i++
    }
    if ($buf.Length -gt 0) { [void]$out.Add($buf.ToString()) }
    # 🔴 고침 5([4] 4차 P1) — 짝을 못 맞춘 깊이는 **못 읽음**으로 본다(이름을 못 읽을 때와 같은 원칙 = 막는 쪽).
    $script:sqlDepthLeft = $depth
    return $out
}

# 🔴 고침 18 걸음 ⓑ ⒉ (2026-11-30 · 설계 §3-2 ⒉·⒊) — 한 문장을 **두 몫**으로 가른다(길이 보존 · 표지 자리는 공백).
#   · `Real` = **진짜 코드 몫** — 조건부 주석 속은 전부 공백
#   · `Cond` = **조건부 속 몫** — 진짜 코드는 전부 공백
#   · `Plain` = 표지만 공백으로 되돌린 몫 ⇒ 🔴 **고침 18 전 `$stmtList` 와 글자가 한 자리도 다르지 않다**(종전 판정 값 불변).
# ⬛ [위 한 줄 = 낡은 글 · 글자 그대로 보존 · 고침 19 ⓚ 정정 — 「값 불변」은 **글자**에 대해서만 참이다.
#    `$txt` 를 직접 읽는 판정 경로(`:277`·`:472`)는 표지에 걸려 **verdict 가 갈린다**(한 자리는 실측으로 뒤집혔다).
#    🔴 그리고 고침 19 부터는 이 `Plain` 몫이 **판정에 쓰인다**(`Get-ZJudgeShares` 아래) — 담아만 두는 몫이 아니다]
#   🔴 깊이를 **문장 사이로 나른다**(`$script:zShareDepth`) — 조건부 속에 깊이 0 의 `;` 가 있으면 표지가 문장 경계를 넘어
#     한 문장엔 여는 표지만, 다음 문장엔 닫는 표지만 남는다. 문장마다 0 으로 되돌리면 그 자리에서 몫 판정이 뒤집힌다.
#   🔴 **왜 「몫」이 정본을 안 막나**(거짓 차단 점검 · 설계 §3-3): 정본 트리거 3개는 머리(`/*!50003 CREATE*/`)와 몸이
#     **통째로 조건부 주석 속**이라 **같은 몫(`Cond`)** 에 있다 ⇒ 그 몫 안에서 면제가 그대로 선다.
#     공격 벡터는 머리가 `Cond`, 짐(데이터·`CALL`)이 `Real` ⇒ **면제증과 짐이 다른 몫** ⇒ 막힌다.
#   🔴 **한쪽 몫만 가리면 거짓 차단이 난다**(설계가 먼저 틀린 안을 실측으로 버렸다) ⇒ **두 몫을 각자 판정**한다.
$script:zShareDepth = 0
function Get-CondShare {
    param([string]$One)
    $zReal = New-Object System.Text.StringBuilder
    $zCond = New-Object System.Text.StringBuilder
    $zPlain = New-Object System.Text.StringBuilder
    foreach ($zc in $One.ToCharArray()) {
        if ($zc -eq $zMarkOpen) { $script:zShareDepth++; [void]$zReal.Append(' '); [void]$zCond.Append(' '); [void]$zPlain.Append(' '); continue }
        if ($zc -eq $zMarkClose) { if ($script:zShareDepth -gt 0) { $script:zShareDepth-- }; [void]$zReal.Append(' '); [void]$zCond.Append(' '); [void]$zPlain.Append(' '); continue }
        [void]$zPlain.Append($zc)
        if ($script:zShareDepth -gt 0) { [void]$zCond.Append($zc); [void]$zReal.Append(' ') }
        else { [void]$zReal.Append($zc); [void]$zCond.Append(' ') }
    }
    return @{ Real = $zReal.ToString(); Cond = $zCond.ToString(); Plain = $zPlain.ToString() }
}

# 🔴 고침 19 걸음 ⓖ (2026-11-30 · [3-V] 반려 P0-S · 지시서 §2 ⓖ) — 판정에 쓰는 **몫 집합을 여기 한 곳에서만** 만든다.
#   적발(바닥 판보다 약해진 자리): 고침 18 은 데이터 그물과 대조 셈을 **`Real`·`Cond` 두 몫만** 돌렸고
#     `Plain`(= 고침 18 전 문장 글자)은 `$stmtList` 에 담기기만 하고 **두 고리 어디에서도 판정에 안 들어갔다.**
#   ⇒ **동사는 `Real` 에, 값 꼴은 `Cond` 에** 갈린 문장(`INSERT INTO ``employees`` /*M!999999 (``id``) VALUES (…) */;`)은
#     `Real` 에서 값 꼴이 없어 `continue` · `Cond` 에서 동사가 없어 안 들어옴 ⇒ **두 몫 모두에서 안 세졌다**
#     = 바닥 판 `32467940` 에서 **BLOCK 이던 `employees` 행 혼입이 머리 판에서 PASS**(헌법 #18·#22 직결).
#   🔴 **고침 = `Plain` 을 세 번째 몫으로 더한다**(더하기만 · 지우기 0 · 원칙 #1).
#     왜 「각각 세 몫」이 아니라 「세 번째 몫으로 합쳐」인가(지시서 §7 ⒞ 가 내게 맡긴 가름):
#       ㉠ 두 고리가 **같은 집합**을 돌아야 한다. 집합을 두 자리에 따로 적으면 갈라지는 날 한쪽 눈이 조용히 꺼진다
#          — 이 게이트가 **세 번** 겪은 꼴이다(고침 15·16 의 「같은 뜻 정규식 두 벌」 · 고침 18 칸 ③ 의 「면제 낱말 셋째 벌」).
#       ㉡ `Plain` 은 **고침 18 전 글자**다 ⇒ 이 집합을 돌면 판정이 바닥 판 판정의 **상위 집합**이 된다
#          = 「몫 가름 때문에 바닥 판보다 약해지는」 **되돌림이 한 벡터가 아니라 집안째로** 닫힌다.
#   🔴 **중복 셈 0** — `Plain` 은 `Real` 과 **글자가 다를 때만** 더한다. 조건부 주석이 없는 문장은 `Plain` 이 `Real` 과
#     한 자리도 다르지 않으므로(위 `Get-CondShare`: 표지가 없으면 두 몫이 같은 글자) 더하면 **같은 문장을 두 번 세는 것**뿐이고,
# ⬛ [바로 아래 한 줄은 **낡은 글**이다 · 고침 19 CTO 조건 ① 전 · 🔴 **글자 하나 안 고치고 그대로 둔다**(원칙 #1) — 정본은 그 아래 고친 글]
#     그 두 번 셈이 `$insertCount`·`$crossNet` 양쪽을 부풀려 **거짓 차단을 만든다**(실측: 쪼갠 허용 표 문장 `P55` 가 그 꼴).
#   🔴 고침 19 CTO 조건 ① 고친 글([4] §5 새-ㄷ · 2026-12-01) — 위 줄의 `P55` 는 **존재하지 않는 칸**이었다(묶음 `P` 계열 최고가 `P54`).
#     🔴 실제로 받치는 칸은 **`X06`**(쪼갠 허용 표 데이터 문장 = 거짓 차단 되돌림 칸 · `E='PASS'`)이다.
#     받침: [4] 가 되돌림 `ha`(이 중복 셈 0 처리를 되돌림)로 **`X06` 하나를 빨갛게** 해 확인했다.
#     ⇒ 고쳐 읽을 글 = 「실측: 쪼갠 허용 표 문장 **`X06`** 이 그 꼴」. 🔴 코드 손 0 — 글만이다.
#   🔴 정본 영향 0 실측(2026-11-30 · 나무 `wt-f19`): 정본 `P01` **PASS 유지** · 묶음 `PASS` 기대 전건 유지(명세서 §4).
function Get-ZJudgeShares {
    param([int]$Idx)
    $zOut = @($zRealList[$Idx], $zCondList[$Idx])
    if ($stmtList[$Idx] -ne $zRealList[$Idx]) { $zOut += $stmtList[$Idx] }
    return $zOut
}

# ── 게이트 2·3·4 의 공통 몸 — 줄 **전체**가 `--` 인 줄을 걷는다 (종전 게이트2 첫 줄 · 글자 손 0 · 자리만 위로 옮김)
# ⬛ [낡은 줄 · 고침 14 전 · 블록 주석 **안인지 밖인지 모르고** 걷어 닫는 표지(`*/`)를 지웠다]
# ⬛ $sqlNoComments = ($sql -split "`n" | Where-Object { $_ -notmatch '^\s*--' }) -join "`n"
# 🔴 고침 14 #2 (2026-11-30 · [3-V] 반려 요건 2 · 신-2 P0) — 이 거름이 **블록 주석의 닫는 표지를 지웠다.**
#   적발(내 손 재현 — 고침 14 전 두 꼴 모두 PASS):
#     `/* zz` ⏎ `-- */` ⏎ `INSERT INTO `users` SET id=1, tenant_id='t-real-003';` ⏎ `/* pad */`
#   MySQL 은 `-- */` 의 `*/` 에서 블록 주석을 **닫고 뒤 문장을 실행**하는데, 이 거름은 그 줄을 **통째로 지워**
#   주석이 다음 `*/` 까지 늘어나 **그 사이 INSERT 를 삼켰다.** 삼키고도 닫는 표지를 찾았으므로
#   `sqlUnterminatedComment` 깃발이 **서지 않는다** ⇒ 게이트 숫자가 **정본과 전 자리 같은 채** 실데이터가 실려 나간다([3-V] §3 V17).
#   둘째 꼴 `--*/`(공백 0)이 더 무겁다: MySQL 은 `--` 뒤에 **공백·줄끝을 요구**하므로 그것은 **줄 주석이 아예 아니다**
#   (이 게이트의 훑는 장치 자신이 그 규칙을 적어 두었다) ⇒ **게이트만** 주석으로 보고 지운다 = 해석 차이가 **새는 쪽으로만** 난다.
#   🔴 묶음 `B63` 이 바로 이 꼴의 부모인데, 거기에 두 줄만 더하면 깃발이 꺼지고 `B63` 의 받침이 사라졌다.
#   ⇒ **고침 방향**: 지울 줄에 `*/`·`/*`·홑따옴표가 있으면 **걷지 않고 남긴다**(= 막는 쪽).
#     남겨도 느슨해지지 않는 까닭: 훑는 장치가 `#`·줄끝 `--`·`/* … */` 를 **이미 다 걷는다**.
#     남은 줄이 참 줄 주석(`--` + 공백)이면 장치가 그 줄을 **스스로 버리고**, `--*/` 꼴이면 장치가 `*/` 를 **닫는 표지로 읽어** MySQL 과 해석이 맞는다.
#   정본 영향 실측(2026-11-30): `^\s*--` 줄 **679개** 중 이 조건에 걸려 남는 줄은 **10개**(전부 홑따옴표 든 설명 줄 ·
#     `*/`·`/*` 든 줄은 **0개**)이고, 10개 모두 `--` 뒤가 공백이라 장치가 버린다 ⇒ **게이트 값 전 자리 불변**(아래 §19 숫자 세 판 대조).
$sqlNoComments = ($sql -split "`n" | Where-Object { $_ -notmatch '^\s*--' -or $_ -match '\*/|/\*|''' }) -join "`n"
$script:sqlDepthLeft = 0
$script:sqlUnterminated = $false
$script:sqlUnterminatedComment = $false
$script:sqlUnterminatedBacktick = $false   # 🔴 고침 14 #3 — 네 번째 깃발(미종료 백틱)
# 🔴 고침 15 칸 B·C — **다섯 번째 깃발**(읽을 수 없는 조건부 실행 구문 = 중첩 `/*` · 7자리 이상 판번호).
#   앞 네 깃발과 같은 꼴로 **두 겹**(게이트2 + 게이트3·4)으로 세운다. 판번호 셈 셋은 사유 글에 실어 **무엇을 봤는지** 적는다.
$script:sqlCondUnreadable = $false
$script:sqlCondReach  = 0     # 닿는 판번호(≤ 서버 판) — 우리 서버가 실행한다
$script:sqlCondFuture = 0     # 안 닿는 판번호(> 서버 판) — 다른 서버·다음 판에서 실행될 수 있다
$script:sqlCondAlways = 0     # 판번호 0자리(`/*!` 뒤 바로 글) — 늘 실행된다
$script:sqlServerVerId = 110410   # 우리 서버 11.4.10 (= MariaDB version_id) · 하한을 올리는 일은 별건 결재
# ⬛ [낡은 줄 · 고침 18 전 · 몫 가름이 없어 조건부 주석 속 글자가 **면제증**이 됐다(P0-ㄱ) — 줄 그대로 보존]
# ⬛ $stmtList   = Get-SqlStatementList -Body $sqlNoComments
# 🔴 고침 18 걸음 ⓑ ⒉·⒊ — 문장 목록을 **몫 세 벌**로 받는다.
#   🔴 **손 0 보장**: `$stmtList` 는 표지를 공백으로 되돌린 몫이라 **글자가 종전과 같다** ⇒ 표 셈(`$tableHead`) ·
#     트리거 셈 · `$seedTrgHead` · `LOAD DATA` · 게이트 1·2·3 의 다른 판정은 **값이 안 바뀐다**(명세서 §7 세 판 대조).
$stmtRawList = Get-SqlStatementList -Body $sqlNoComments
$stmtList = New-Object System.Collections.ArrayList
$zRealList = New-Object System.Collections.ArrayList
$zCondList = New-Object System.Collections.ArrayList
$script:zShareDepth = 0
foreach ($zOne in $stmtRawList) {
    $zSh = Get-CondShare -One $zOne
    [void]$stmtList.Add($zSh.Plain); [void]$zRealList.Add($zSh.Real); [void]$zCondList.Add($zSh.Cond)
}
# 🔴 고침 12 #3 (지시서 §2-3 · [4] 독립실측 2) — 문장을 **못 읽는 꼴**은 게이트2 에서 **막는 쪽**으로 끝낸다.
#   게이트2 가 이제 문장 목록을 믿고 세므로, 목록을 믿을 수 없으면 **게이트2 부터** 서야 한다(종전엔 게이트3·4 자리에서만 섰다).
#   [4] 실측: 미종료 민 `/*` 뒤의 `INSERT INTO users` · `LOAD DATA` · `CREATE TABLE` 이 **게이트 눈에서 사라져 통째로 PASS** 했다
#   (닫는 표지를 못 찾으면 글 끝까지 주석으로 먹었고, 그 사실을 **아무 곳에도 적지 않았다**). 문자열 미종료와 BEGIN 짝은 적어 막는데
#   **블록 주석 미종료만 깃발이 없었다** — 이 게이트가 스스로 적은 「못 읽으면 막는 쪽」과 반대 방향이었다.
if ($script:sqlUnterminatedComment) { throw "  ❌ 게이트2 실패: 미종료 블록 주석 — 닫는 표지(*/)가 없는 블록·조건부 구문이 있다. 그 뒤 글이 통째로 주석으로 먹혀 금지 구문·데이터 문장이 숨는다. 출시 차단." }
if ($script:sqlUnterminated) { throw "  ❌ 게이트2 실패: 미종료 문자열 — 닫히지 않은 문자열이 있다. 문장 가름을 믿을 수 없어 금지 구문·데이터 문장이 숨을 수 있다. 출시 차단." }
if ($script:sqlDepthLeft -gt 0) { throw "  ❌ 게이트2 실패: 열린 덩이 $($script:sqlDepthLeft)개 — BEGIN…END 짝이 안 맞아 문장 가름을 믿을 수 없다. 출시 차단." }
# 🔴 고침 14 #3 — 네 번째 깃발의 **앞 그물**(두 겹 중 첫 겹 · 뒤 그물은 게이트3·4 자리에 나란히 더했다)
if ($script:sqlUnterminatedBacktick) { throw "  ❌ 게이트2 실패: 미종료 백틱 식별자 — 닫히지 않은 백틱(``)이 있어 이름·문장 가름을 믿을 수 없다(문장이 머리를 바꿔 달고 숨는다). 출시 차단." }
# 🔴 고침 15 칸 B·C — 다섯 번째 깃발의 **앞 겹**(뒤 겹은 게이트3·4 자리에 나란히 더했다 · 칸 H 가 두 겹을 실측한다)
# 🔴 고침 18 걸음 ⓑ ⒎ — **여섯 번째 깃발**(표지 위조). 앞 다섯 깃발과 같은 꼴로 세운다(못 읽으면 막는 쪽).
#   표지를 위조해 넣으면 「진짜 코드 몫」을 「조건부 속 몫」으로 둔갑시켜 면제를 훔칠 수 있다 ⇒ 있으면 막는다.
#   정본 영향 0 실측(2026-11-30 · 명세서 §3): 정본에 `0x01`·`0x02` **0건**(대조군 — 같은 셈이 `0x09`(탭)은 찾아낸다).
if ($script:sqlMarkerInInput) { throw "  ❌ 게이트2 실패: 조건부 영역 표지 글자(0x01·0x02)가 입력 DDL 에 이미 있다 — 조건부 주석 속·밖 가름을 위조할 수 있어 면제 판정을 믿을 수 없다. 출시 차단." }
if ($script:sqlCondUnreadable) { throw "  ❌ 게이트2 실패: 읽을 수 없는 조건부 실행 구문 — 속에 블록주석 여는 표지가 또 열리거나 판번호가 5~6자리가 아니다. 서버와 해석이 갈려(서버는 주석을 중첩하지 않는다) 그 뒤 데이터 문장·금지 구문이 숨는다. 출시 차단(판번호 셈 — 닿는 $($script:sqlCondReach) · 안 닿는 $($script:sqlCondFuture) · 늘 $($script:sqlCondAlways))." }

# ── 게이트 2: 금지 구문(USE/CREATE DATABASE/DEFINER) 0건 (회사별 DB import 깨짐 방지, 로그인 500 진범) ──
# 🔴 고침 12 #4 (2026-11-30 · [4-X] HQA ② · PM 실측 + [4] 독립실측 1) — 금지 구문을 **문장마다** 센다.
#   적발: 종전은 ㉠ 줄 **전체가** `--` 인 줄만 걷고 ㉡ 금지 글자를 **아무 자리에서나** 셌다.
#   문자열 속을 비우는 장치(`Get-SqlStatementList`)는 **게이트4 만** 썼으므로 게이트2 는 **설명·문자열 글자에 그대로 닿았다** = 거짓 차단.
#   이 게이트가 넉 달 죽어 있던 뿌리가 **거짓 차단**이었으니 같은 집안의 사고다.
#   [4] 독립실측 — 적법 DDL **10꼴 중 9꼴**이 `게이트2 실패: 금지 구문 … 1 건` 으로 막혔다(통과한 것은 줄머리 `--` 하나뿐):
#     ① 열 COMMENT 안 CREATE DATABASE ② 열 COMMENT 안 DEFINER= ③ 열 COMMENT 안 DROP DATABASE ④ 표 COMMENT 안 ALTER DATABASE
#     ⑤ 민 블록 주석 안 금지 글자 ⑥ **줄끝 `--` 주석** 안 금지 글자(정본에 줄끝 `--` 가 58곳) ⑦ `#` 주석 안 금지 글자
#     ⑧ 여러 줄 COMMENT 안 **줄머리 `USE `** ⑨ 트리거·손 SQL 의 적법 변수명 `SET @row_definer = 1`
#   ⇒ ㉠ 문장 **머리 낱말**이 `USE` 인가 ㉡ 머리가 `CREATE|DROP|ALTER` 이고 **첫 `(` 앞에** `DATABASE` 가 있나
#      (6-B 와 같은 원칙 — 칸 이름 `database` 에 안 부푼다) ㉢ 문장 안에 `DEFINER\s*=` 가 있나.
#      문자열 속은 장치가 비웠으니 ①~⑧ 의 설명·주석 글자는 판정에 **아예 닿지 않는다**.
#   ㉢ 의 낱말 경계 — `@row_definer =`(⑨)처럼 **이름의 끝 조각**으로 들어온 꼴은 금지 구문이 아니다.
#      앞 글자가 글자·숫자·`_`·`@`·`$` 면 금지 구문으로 세지 않는다. 참 양성 `/*!50017 DEFINER=`u`@`h`*/` 는 앞이 공백이라 그대로 걸린다.
# ⬛ [낡은 글 · 고침 13 전 · **사실이 아니었다**([3-V] 조건 ⓐ · [4] §3-2 실측)]
# ⬛   느슨해짐 0: 위 고침 12 #3 이 「못 읽으면 막는다」 로 받는다. 정본 실측 = 금지 구문 **0건**(변함 없음 · 묶음 P01 PASS).
# 🔴 고침 13 (2026-11-30 · [4] 짧은 재확인 §3 · [3-V] §2 · §6 조건 ⓐ) — 위 ⬛ 글을 **실측으로 바로잡는다**(판정 로직은 아래 #6 에서 따로 고친다).
#   바로잡은 사실: 고침 12 는 **느슨해졌다.** main 이 막던 꼴이 고침 12 에서 통과했다 — 두 검증이 각각 센 되돌림:
#     ㉠ `CREATE` + **공백·줄바꿈 260개** + `DATABASE` ([4] 3꼴) — `[^(]{0,200}?` 의 **200자 상한**을 그냥 넘는다.
#     ㉡ 프로시저·트리거 **몸 안**의 `CREATE DATABASE` · `DROP DATABASE` · `USE` — 머리의 `(` 와 「문장 머리만 보는 `USE`」 때문에 **몸을 아예 못 봤다**.
#     ㉢ **동적 SQL** — `SET @x='DROP DATABASE hitpan'; PREPARE s FROM @x; EXECUTE s;` · `EXECUTE IMMEDIATE '…'` ([3-V] 새-1·2·5).
#        이것은 「못 읽는 꼴」이 아니라 **「안 보이는 꼴」**이다 — 문자열 속을 비우는 것이 장치의 설계이므로 그 안의 금지 구문은 영원히 안 보인다.
#   까닭 한 줄: 고침 12 는 「거짓 차단 9꼴」을 없애려고 「되돌림 5꼴」을 받았다 — 고침 3 → 고침 4 때와 **같은 모양의 거래**였다.
#   그래서 고침 13 은 거래를 되돌리지 않고 **양쪽을 다 닫는다**(아래 #6).
# ⬛ [낡은 줄 · 고침 12 전 · 자리를 위로 옮겼다(글자 손 0)] $sqlNoComments = ($sql -split "`n" | Where-Object { $_ -notmatch '^\s*--' }) -join "`n"
# ⬛ [낡은 줄 · 고침 12 전 · **글자 셈**이라 설명·문자열·주석에 닿아 적법 DDL 9꼴을 거짓 차단했다]
# ⬛ $banHits = ([regex]::Matches($sqlNoComments, '(?im)^\s*USE\s|CREATE\s+DATABASE|DROP\s+DATABASE|ALTER\s+DATABASE|DEFINER\s*=')).Count
# ⬛ [낡은 줄 · 고침 12 전] if ($banHits -gt 0) { throw "  ❌ 게이트2 실패: 금지 구문(USE/CREATE DATABASE/DEFINER) $banHits 건. 출시 차단." }
# 🔴 고침 13 #6 (2026-11-30 · [4] §3-3 ㉠~㉤ · [3-V] §2 · PM 지시 A·B) — 되돌림 5꼴 + 선재 3꼴을 막고, 새 거짓차단 2꼴 + 선재 1꼴을 푼다.
#   ⒜ **200자 상한을 없앤다** — SQL 에서 공백·줄바꿈은 자유라 상한은 그냥 넘어간다(공백 260개면 통과했다).
#      상한을 왜 썼나: 6-B(칸 이름 `` `trigger` `` 에 트리거 셈이 부푼 사고)를 막은 「첫 `(` 앞까지」 방식을 그대로 따온 것이고, **근거 기록은 없다**([4] §7-4 확인 청).
#      왜 없애나: 상한은 **막는 쪽으로 틀리는 설계가 아니다**(길면 놓친다). `CREATE|DROP|ALTER` 와 `DATABASE|SCHEMA` 사이에는 **공백류만**(`\s+`) 오면 되므로 상한이 필요 없다.
#   ⒝ **첫 `(` 앞까지만 보는 것을 버린다** — `CREATE PROCEDURE p()` 처럼 머리에 `(` 가 있으면 그 뒤 **몸을 아예 못 봤다**(되돌림 ㉡).
#      넓혀도 거짓 차단이 안 나는 까닭: 게이트2 가 보는 몸은 **문자열 속이 비워지고 주석이 걷힌 문장**이다 — 거짓 차단의 뿌리였던 설명·주석 글자가 **구조로 이미 없다**.
#      넓혀서 새로 걸리는 적법한 꼴은 **이름으로 뺀다**: ㉠ 백틱 식별자(아래 ⒞) ㉡ `NEW.definer` 꼴(아래 ⒠).
#   ⒞ **백틱 식별자는 금지 낱말로 세지 않는다** — 고침 12 가 `\bDATABASE\b` 를 백틱 안까지 보아 **이름이 `database` 인 표**를 거짓 차단했다([4] 13·14꼴).
#      판정 전에 백틱 식별자 속을 **비운다**(겹친 백틱 = 이름 안 백틱이므로 함께 먹는다). `$stmtList` 는 게이트4 가 이름을 읽으니 **건드리지 않고**, 판정용 사본만 만든다.
#   ⒟ **`USE` 를 문장 머리뿐 아니라 `;`·`BEGIN` 뒤까지 본다** — 루틴 몸은 한 문장이라 그 안의 `USE` 는 문장 머리가 아니었다(main 은 **줄머리**를 봐서 잡혔다 = 되돌림).
#   ⒠ **`SCHEMA` 를 `DATABASE` 의 동의어로 더한다** — MariaDB 에서 `CREATE SCHEMA` = `CREATE DATABASE`. main 도 못 막던 **선재 구멍**이고, 금지 구문 판정을 다시 쓰는 이 판에서 같이 닫는다.
#      `DEFINER` 되보기에 **`.` 을 더한다** — 적법한 트리거 몸 `SET NEW.definer = 1` 이 막혔다(선재 거짓차단 · [4] 15꼴).
#   ⒡ 🔴 **동적 SQL 은 낱말 자체를 금지한다** — 문자열 속을 비우는 탓에 그 안의 금지 구문은 **설계상 영원히 안 보인다**([3-V] 새-1·2·5·8).
#      ⇒ 글을 읽어 막는 대신 **실행 장치를 막는다**. 출하 DDL 정본에 `PREPARE`·`EXECUTE`(`EXECUTE IMMEDIATE` 포함)는 **있을 이유가 없다**.
#      정본 전수 실측(2026-11-30) = `PREPARE` **0건** · `EXECUTE` **0건** · `EXECUTE IMMEDIATE` **0건** · `DEALLOCATE` **0건** ⇒ 정본 영향 0.
#   ⒢ `CREATE OR REPLACE DATABASE`·`SCHEMA` (MariaDB 정규 꼴)를 **같은 한 줄에 함께 더한다** — 같은 금지 문장의 다른 적음일 뿐이고 **막는 쪽으로만** 넓어진다.
#      정본 실측 `OR REPLACE` **0건** ⇒ 영향 0. 묶음 칸 `B82` 로 눈에 보이게 세워 뒀다(선언 없는 넓힘 아님).
#   정본 실측 영향 — 금지 구문 **0건 유지**: `CREATE|DROP|ALTER` + `SCHEMA` 0건 · `+ DATABASE` 0건 · 백틱 `` `database` `` 0건 · `NEW.definer` 0건 ·
#      날 `SCHEMA` 낱말 1건(4811행 enum 글귀 `'schema'` = **문자열 속** → 장치가 비운다) · 날 `definer` 1건(7행 **줄머리 `--`**) · `DEFINER=` 0건.
# ⬛ [낡은 줄 · 고침 13 전 · ㉠ 200자 상한을 넘겼고 ㉡ 첫 `(` 앞만 보아 루틴 몸을 못 봤고 ㉢ `USE` 를 문장 머리만 보았고 ㉣ `SCHEMA`·동적 SQL 을 안 셌고 ㉤ 백틱 이름을 셌다]
# ⬛ $banHits = 0
# ⬛ $banWhat = @()
# ⬛ foreach ($stmtBan in $stmtList) {
# ⬛     if ([string]::IsNullOrWhiteSpace($stmtBan)) { continue }
# ⬛     if ($stmtBan -match '(?is)^\s*USE\b') { $banHits++; $banWhat += 'USE' }
# ⬛     if ($stmtBan -match '(?is)^\s*(?:CREATE|DROP|ALTER)\b[^(]{0,200}?\bDATABASE\b') { $banHits++; $banWhat += 'CREATE/DROP/ALTER DATABASE' }
# ⬛     if ($stmtBan -match '(?i)(?<![A-Za-z0-9_@$])DEFINER\s*=') { $banHits++; $banWhat += 'DEFINER=' }
# ⬛ }
# 🔴 고침 16 (A1·A2·B3) 2026-11-30 — `$routineDef` 정의를 **여기로 옮겼다**(종전 자리는 게이트3·4 머리 · 아래 ⬛ 로 남겼다).
#   까닭 둘: ㉠ 게이트2 의 `CALL` 판정이 「루틴 정의 문장인가」를 되봐야 하는데 정의가 **아래**에 있어 쓸 수 없었다(PS 는 그때 `$null` 이다).
#           ㉡ 🔴 **면제 목록에서 `EVENT` 를 뺀다**([3-V] 고침 15 반려 P0-2) — 네 낱말 가운데 **EVENT 만** 「import 때 안 돈다」 전제가 **거짓**이다.
#              이벤트는 호출자가 필요 없는 **스스로 도는** 루틴이다(`AT CURRENT_TIMESTAMP` = 만들자마자 · `EVERY` = 되풀이)
#              ⇒ 칸 F 가 `CALL`(프로시저의 호출자)을 막는 길로는 **영원히 못 닫는다**. 스케줄러가 꺼져 있어도 **DB 안에 남아** 켜지는 날 돈다.
#   정본 영향 0 실측(2026-11-30 · 내 손): 정본의 `EVENT` 낱말 **1건**이고 그 자리는 `:4971` 열 `COMMENT '…event…'` **문자열 속**이다
#     ⇒ 훑는 장치가 비우므로 판정에 **아예 닿지 않는다**. 정본에 `CREATE EVENT` **0건**.
# ⬛ [낡은 줄 · 고침 16 전 · 자리가 게이트3·4 머리였고 면제 목록에 `EVENT` 가 있었다 — 줄 그대로 보존]
# ⬛ $routineDef  = '(?is)\bCREATE\b[\s\S]{0,300}?\b(?:TRIGGER|PROCEDURE|FUNCTION|EVENT)\b'
# 🔴 고침 18 걸음 ⓐ · 칸 ③ — 면제 낱말 목록을 **단일 진실원**(`$routineWordsExempt`)에서 조립한다.
#   `:542`(여기) · `:625` `$callOutside` · `:842` 둘째 겹 · **대조 셈**이 전부 이 하나를 쓴다 ⇒ 갈라질 자리가 없어진다.
#   글자는 한 자리도 안 바뀐다(조립 결과 = 종전 글자 그대로 · 명세서 §2 에서 글자 대조로 쟀다).
# ⬛ [낡은 줄 · 고침 18 전 · 면제 목록을 **여기에 직접** 적어 `:914` 인라인과 **갈라졌다**(`EVENT` 가 한쪽에만) — 줄 그대로 보존]
# ⬛ $routineDef  = '(?is)\bCREATE\b[\s\S]{0,300}?\b(?:TRIGGER|PROCEDURE|FUNCTION)\b'
$routineDef  = '(?is)\bCREATE\b[\s\S]{0,300}?\b' + $routineWordsExempt
$banHits = 0
$banWhat = @()
# ⬛ [낡은 줄 · 고침 18 전 · 몫을 몰라 `$callOutside` 가 **조건부 속 면제증**에 그대로 속았다(P0-ㄱ `V5`) — 줄 그대로 보존]
# ⬛ foreach ($stmtBan in $stmtList) {
# 🔴 고침 18 걸음 ⓑ ⒋ — 몫을 쓰려면 **문장 차례**가 필요하다 ⇒ 차례 고리로 바꾼다(문장 글자·판정 순서는 그대로).
for ($zi = 0; $zi -lt $stmtList.Count; $zi++) {
    $stmtBan = $stmtList[$zi]
    if ([string]::IsNullOrWhiteSpace($stmtBan)) { continue }
    # ⒞ 판정용 사본 — 백틱 식별자 속을 비운다(`$stmtList` 원본은 손 0 · 게이트4 가 이름을 읽는다)
    $stmtJudge = [regex]::Replace($stmtBan, '`(?:``|[^`])*`', '``')
    # 🔴 고침 15 칸 D (2026-11-30 · 지시서 §2 ⒜ · §3 칸 D) — `USE` 의 **자리 닻을 걷는다.**
    #   적발: 자리 닻(`^` · `;` · `BEGIN` 뒤)은 조건부 주석과 만나면 무력해진다.
    #     `/*!999999 ZZ */USE hitpan;` ⇒ 속을 흘려보내면 문장이 ` ZZ USE hitpan` 이 되어 **머리가 `ZZ` 로 바뀐다** ⇒ 닻이 안 걸려 PASS.
    #     머리로 올 수 있는 글자는 **아무 낱말이나**이므로 닻 목록을 늘리는 길로는 영원히 못 닫는다(고침 13·14 가 그 길로 갔다 = 지시서 §2 ⒜).
    #   ⇒ 자리를 보지 말고 **문장 어디서나** 본다. 거짓 차단이 안 나는 까닭: 이 판정이 보는 몸은
    #     ㉠ 문자열 속이 비워지고 ㉡ 주석이 걷히고 ㉢ 백틱 식별자 속이 비워진 사본(`$stmtJudge`)이다
    #     — 거짓 차단의 뿌리였던 설명·주석·이름 글자가 **구조로 이미 없다**(고침 13 ⒝ 와 같은 근거).
    #   넓혀서 새로 걸릴 적법한 꼴 하나는 **이름으로 뺀다**: `USE INDEX` · `USE KEY`(옵티마이저 힌트 = 금지 구문이 아니다).
    #   `USE` 는 MySQL·MariaDB **예약어**라 따옴표 없는 칸 이름으로 올 수 없고, 백틱 이름은 위에서 비워졌다.
    #   정본 영향 0 실측(2026-11-30): 날 `USE` 낱말 **0건** · `USE INDEX|KEY` **0건**(묶음 `P27` = 여러 줄 COMMENT 안 줄머리 USE 가 PASS 로 받친다).
    # ⬛ [낡은 줄 · 고침 15 전 · **머리 닻**이라 조건부 주석이 머리를 바꾸면 안 보였다(PM 직접대조 §2 집안)] if ($stmtJudge -match '(?is)(?:^|;|\bBEGIN\b)\s*USE\b') { $banHits++; $banWhat += 'USE' }
    if ($stmtJudge -match '(?is)\bUSE\b(?!\s+(?:INDEX|KEY)\b)') { $banHits++; $banWhat += 'USE' }
    if ($stmtJudge -match '(?is)\b(?:CREATE|DROP|ALTER)\s+(?:OR\s+REPLACE\s+)?(?:DATABASE|SCHEMA)\b') { $banHits++; $banWhat += 'CREATE/DROP/ALTER DATABASE·SCHEMA' }
    if ($stmtJudge -match '(?i)(?<![A-Za-z0-9_@$.])DEFINER\s*=') { $banHits++; $banWhat += 'DEFINER=' }
    # ⬛ [낡은 줄 · 고침 14 전 · **자리를 안 보아** 적법 DDL 2꼴을 거짓 차단했다([4] 조건 1 · V1 · V2)]
    # ⬛ if ($stmtJudge -match '(?i)(?<![A-Za-z0-9_@$.])(?:PREPARE|EXECUTE)\b') { $banHits++; $banWhat += '동적 SQL(PREPARE/EXECUTE)' }
    # 🔴 고침 14 #4 (2026-11-30 · [4] 짧은 재확인 조건 1 · 1-안) — 동적 SQL 낱말 금지에 **자리 조건**을 준다.
    #   적발: 이 줄만 **자리를 안 봤다**(나머지 셋은 본다 — `USE` 는 `^`·`;`·`BEGIN` 뒤 · `DATABASE·SCHEMA` 는 `CREATE|DROP|ALTER` 뒤 · `DEFINER` 는 `=` 동반).
    #   그래서 **칸 이름**과 **권한 이름**까지 세어 적법 DDL 2꼴을 막았다(고침 14 전 내 손 실측 = 둘 다 BLOCK):
    #     ⓐ `CREATE TABLE zz_v1 (id int, prepare int, execute int) ENGINE=InnoDB;` — 둘 다 MariaDB **비예약어** = 적법
    #     ⓑ `GRANT EXECUTE ON PROCEDURE hitpan.p_calc TO 'u'@'localhost';` — 적법 덤프 줄
    #   ⇒ **실행 장치로 쓰이는 자리**에서만 센다: 문장 머리(`^`) · `;` 뒤 · `BEGIN`·`THEN`·`ELSE`·`DO` 뒤.
    #     그 밖에 **자리와 무관하게** 세야 하는 두 꼴은 따로 적는다 — 적법한 DDL 에 있을 수 없는 낱말 짝이기 때문이다:
    #       ㉠ `EXECUTE IMMEDIATE` ([3-V] 새-2 · 묶음 `B76`)  ㉡ `DEALLOCATE PREPARE` ([3-V] §1 이 BLOCK 으로 추인한 꼴 = **되돌림 대조 칸** `B92`)
    #     ㉡ 를 따로 적지 않으면 `DEALLOCATE` 뒤의 `PREPARE` 가 자리 조건에 안 걸려 **고침 13 이 막던 꼴이 열린다**(되돌림) — 실측으로 확인하고 더했다.
    #   정본 영향 0(정본 `PREPARE`·`EXECUTE`·`DEALLOCATE` **0건** · [4] 조건 2 의 마이그 숫자는 §19-6).
    #   🔴 기존 BLOCK 칸 유지: 묶음 `B75`·`B76`·`B77`·`B83` 는 전부 `;` 뒤·문장 머리의 `PREPARE`/`EXECUTE` 라 그대로 막힌다(§19-4 실측).
    # 🔴 고침 15 칸 F (2026-11-30 · PM 직접대조 §2 `N7` **P1 되돌림** · 지시서 §3 칸 F) — 자리 닻에 **루틴 흐름 낱말**을 더한다.
    #   적발: 자리 목록에 `LOOP` 가 없어 `BEGIN LOOP PREPARE s FROM @z; END LOOP;` 가 **고침 13 은 막고 고침 14 는 열었다.**
    #   ⇒ `LOOP` · `REPEAT` · `UNTIL` · `WHEN` · `ELSEIF` 를 더한다(모두 **문장을 잇는 자리** = 실행 장치가 올 수 있는 자리).
    # 🔴 고침 15 칸 D·F — 그런데 **닻 목록을 늘리는 길만으로는 못 닫는다**(머리로 올 글자는 아무 낱말이나다 · 지시서 §2 ⒜).
    #   ⇒ **둘째 겹**을 더한다: 적법한 DDL 이 이 낱말을 쓸 수 있는 **문장 꼴을 이름으로 빼고**(머리가
    #     `CREATE TABLE` · `ALTER TABLE` · `GRANT` · `REVOKE` 인 문장 = 칸 이름 · 권한 이름이 오는 자리),
    #     그 밖 문장에서는 **자리와 무관하게** 낱말을 막는다. 고침 14 가 푼 거짓 차단 2꼴은 바로 이 두 머리였다:
    #       ⓐ `CREATE TABLE zz_v1 (id int, prepare int, execute int)` (묶음 `P37`)  ⓑ `GRANT EXECUTE ON PROCEDURE …` (묶음 `P38`)
    #     ⇒ 거짓 차단을 되돌리지 않고 **양쪽을 다 닫는다**(고침 13 이 쓴 방식과 같은 꼴 · 지시서 「막는 쪽으로 틀리되 적법은 PASS」).
    #   🔴 `CALL` 을 같은 줄에 더한다 (PM 직접대조 §2 `N6` **P1 선재**):
    #     묶음 `K02` 가 「프로시저 몸 안 INSERT 는 import 때 안 돈다」로 PASS 를 적어 뒀는데, 그 전제는 **`CALL` 이 없을 때만** 참이다.
    #     `CREATE PROCEDURE … BEGIN INSERT INTO users … END; CALL zz_p();` 는 **import 때 진짜 돈다** ⇒ `K02` 의 받침이 무너진다.
    #     출하 DDL 정본에 `CALL` 은 있을 이유가 없다(고침 13 ⒡ 가 `PREPARE`·`EXECUTE` 에 쓴 것과 같은 근거 = 글이 아니라 **실행 장치를 막는다**).
    #   정본 영향 0 실측(2026-11-30 · 날 낱말 셈): `PREPARE` **0건** · `EXECUTE` **0건** · `CALL` **0건** · `DEALLOCATE` **0건**.
    # ⬛ [낡은 줄 · 고침 15 전 · 자리 목록에 `LOOP`·`REPEAT`·`UNTIL`·`WHEN`·`ELSEIF` 가 없고 `CALL` 을 안 봤다 · 세 줄 그대로 보존]
    # ⬛     if ($stmtJudge -match '(?is)(?:^|;|\bBEGIN\b|\bTHEN\b|\bELSE\b|\bDO\b)\s*(?:PREPARE|EXECUTE)\b' `
    # ⬛         -or $stmtJudge -match '(?i)\bEXECUTE\s+IMMEDIATE\b' `
    # ⬛         -or $stmtJudge -match '(?i)\bDEALLOCATE\s+PREPARE\b') { $banHits++; $banWhat += '동적 SQL(PREPARE/EXECUTE)' }
    # 🔴 고침 16 (A1~A5) 2026-11-30 — 칸 F **둘째 겹의 낱말 금지를 버리고 「문장 꼴」로 가른다**(지시서 §3 A · [4] D-1 · PM §10 · §10-3).
    #   적발: 둘째 겹은 머리가 `$dynHeadOk` 4꼴이 **아닌 모든 문장**에서 `PREPARE`·`EXECUTE`·`CALL` **낱말**만 보고 막았다.
    #     그 셋은 MariaDB **예약어가 아니어서 따옴표 없는 칸 이름으로 적법하다** ⇒ 적법 DDL 5꼴이 막혔다(PM 실측 BLOCK/2):
    #       A1 `CREATE PROCEDURE … BEGIN CALL zz_other(); END;` · A2 트리거가 프로시저 `CALL` · A3 `INSERT INTO common_codes (id, prepare)`
    #       A4 `CREATE VIEW … SELECT prepare` · A5 `CREATE INDEX … (prepare)`
    #     🔴 A1 은 **고침 15 지시서 칸 F 의 끝 조건(「적법 프로시저 PASS」) 정면 위반**이다 ⇒ 고침 15 가 반려된 사유 1.
    #     🔴 「칸 이름은 낱말이 아니다」 — 이 저장소에서 **다섯 번째**다(고침 8 6-B `trigger` · 고침 13 ⒞ `prepare`·`execute` · 고침 15 칸 D 백틱 · 이번 A3·A4·A5).
    #   🔴 좁혀도 새지 않는 근거(실측으로 이미 나와 있다 · [4] ⓓ 무게): `N6`(루틴 몸 INSERT + 맨 위 `CALL`)은 **첫 겹이 이미 잡는다** —
    #     문장이 `;` 로 갈려 `CALL zz_p8();` 가 **홀로 선 문장**이 되기 때문이다(묶음 `B107`). ⇒ 둘째 겹의 `CALL` 낱말 금지는 **N6 에 필요하지 않다.**
    #   ⇒ 세 갈래로 다시 쓴다(낱말이 아니라 **자리·문법 꼴·문맥**):
    #     ㉠ `$dynPosAnchor` — 종전 첫 겹 그대로(실행 장치가 올 수 있는 **자리**) · `CALL` 은 ㉢ 으로 옮긴다.
    #     ㉡ `$dynStmtShape` — **문법 꼴**로 본다(`PREPARE <이름> FROM` · `EXECUTE <이름> [USING]`). 자리와 무관해 머리를 바꿔 다는 우회로
    #        (`/*M!999999 ZZ */PREPARE s FROM @x;`)까지 잡으면서, 칸 이름 `prepare`·`execute` 는 **뒤따르는 꼴이 없어** 안 걸린다
    #        (A3 `, prepare)` · A4 `SELECT prepare FROM` · A5 `(prepare)` · 묶음 `P37`·`P42`·`P38`·`P43` 가 PASS 로 받친다).
    #     ㉢ `$callOutside` — `CALL` 은 **루틴 정의 문장 밖**에서만 막는다. 루틴 몸 안의 `CALL` 은 다른 루틴을 부르는 **흔하고 적법한 꼴**이고,
    #        import 때 실제로 도는 꼴은 **홀로 선 `CALL` 문장**이다(그것은 루틴 정의 문장이 아니므로 여기서 걸린다 · `B107`).
    #   정본 영향 0 실측(2026-11-30 · 내 손 날 낱말 셈): `PREPARE` **0건** · `EXECUTE` **0건** · `CALL` **0건** · `DEALLOCATE` **0건**.
    # ⬛ [낡은 줄 · 고침 16 전 · 둘째 겹이 **낱말**을 보아 적법 DDL 5꼴을 거짓 차단했다 — 다섯 줄 그대로 보존]
    # ⬛     $dynHeadOk = '(?is)^\s*(?:CREATE\s+TABLE|ALTER\s+TABLE|GRANT|REVOKE)\b'
    # ⬛     if ($stmtJudge -match '(?is)(?:^|;|\bBEGIN\b|\bTHEN\b|\bELSE\b|\bDO\b|\bLOOP\b|\bREPEAT\b|\bUNTIL\b|\bWHEN\b|\bELSEIF\b)\s*(?:PREPARE|EXECUTE|CALL)\b' `
    # ⬛         -or $stmtJudge -match '(?i)\bEXECUTE\s+IMMEDIATE\b' `
    # ⬛         -or $stmtJudge -match '(?i)\bDEALLOCATE\s+PREPARE\b' `
    # ⬛         -or (($stmtJudge -notmatch $dynHeadOk) -and ($stmtJudge -match '(?i)\b(?:PREPARE|EXECUTE|CALL)\b'))) { $banHits++; $banWhat += '동적 SQL(PREPARE/EXECUTE/CALL)' }
    $dynPosAnchor = '(?is)(?:^|;|\bBEGIN\b|\bTHEN\b|\bELSE\b|\bDO\b|\bLOOP\b|\bREPEAT\b|\bUNTIL\b|\bWHEN\b|\bELSEIF\b)\s*(?:PREPARE|EXECUTE)\b'
    #   ㉡ 의 꼴을 **더 좁힌다**(내 손으로 되보며 찾은 거짓차단 두 자리 · 넣기 전에 막았다):
    #     · `\bEXECUTE\s+<이름>\s*$` 로 적으면 `ALTER TABLE t ADD COLUMN execute int;` 처럼 **문장 끝이 칸 이름**인 적법 꼴이 막힌다 ⇒ `USING` 을 **요구**한다.
    #       홀로 선 `EXECUTE s;` 는 ㉠ 의 `^`·`;` 자리 닻이 이미 잡는다(묶음 `B75`·`B83` 가 그 꼴).
    #     · `\bPREPARE\s+<이름>\s+FROM\b` 로 적으면 `CREATE VIEW v AS SELECT prepare p FROM t` 처럼 **칸 별명(alias)** 꼴이 막힌다
    #       ⇒ `FROM` 뒤에 **변수(`@`)나 글귀(비워진 `''`)** 가 올 때만 센다 = `PREPARE … FROM` 의 실제 문법.
    #     🔴 글꼴 주의: 이 줄은 **홑따옴표 문자열**이다(겹따옴표로 적으면 `[A-Za-z0-9_$]` 의 `$` 를 PS 가 집어삼킬 수 있다 — 이 PC 에서 겪은 집안).
    $dynStmtShape = '(?is)\bPREPARE\s+[A-Za-z0-9_$]+\s+FROM\s*(?:@|'''')|\bEXECUTE\s+[A-Za-z0-9_$]+\s+USING\b'
    # 🔴 고침 18 걸음 ⓑ ⒋ (2026-11-30 · [4] 반려 P0-ㄱ `V5` · 설계 §3-2 ⒌) — **면제 쪽만** 진짜 코드 몫으로 본다.
    #   적발: `/*M!999999 CREATE TRIGGER zz */ CALL zz_evil();` 는 속의 `CREATE`+`TRIGGER` 가 `$routineDef` 에 맞아
    #     **「루틴 정의 문장이니 몸 안 `CALL` 은 적법」** 으로 읽혔다 ⇒ 밖의 홀로 선 `CALL` 이 그대로 PASS 했다.
    #   ⇒ 「루틴 정의 문장인가」(= **면제**)는 **진짜 코드 몫**(`$zRealList`)에서만 묻는다.
    #     `CALL` 찾기는 **지금처럼 문장 전체**(`$stmtJudge`)에서 한다 — 조건부 속 `CALL` 도 서버가 실행하므로 눈을 좁히지 않는다.
    #   거짓 차단 0 인 까닭: 적법 꼴은 머리와 `CALL` 이 **같은 몫**에 있다 — 민 `CREATE PROCEDURE … BEGIN CALL … END`(묶음 `P47`)는
    #     통째로 진짜 코드 몫이고, 덤프 꼴 `/*!50003 CREATE*/ … /*!50003 TRIGGER … CALL … */` 는 통째로 조건부 속 몫이다.
    # ⬛ [낡은 줄 · 고침 18 전 · 면제를 **문장 전체**에서 물어 조건부 속 머리가 면제증이 됐다 — 줄 그대로 보존]
    # ⬛ $callOutside  = (($stmtJudge -notmatch $routineDef) -and ($stmtJudge -match '(?i)\bCALL\b'))
    $zRealJudge   = [regex]::Replace($zRealList[$zi], '`(?:``|[^`])*`', '``')
    $callOutside  = (($zRealJudge -notmatch $routineDef) -and ($stmtJudge -match '(?i)\bCALL\b'))
    if ($stmtJudge -match $dynPosAnchor `
        -or $stmtJudge -match $dynStmtShape `
        -or $stmtJudge -match '(?i)\bEXECUTE\s+IMMEDIATE\b' `
        -or $stmtJudge -match '(?i)\bDEALLOCATE\s+PREPARE\b' `
        -or $callOutside) { $banHits++; $banWhat += '동적 SQL(PREPARE/EXECUTE/CALL)' }
}
if ($banHits -gt 0) {
    # ⬛ [낡은 줄 · 고침 13 전 · 머리글이 재는 것을 다 안 적었다(`SCHEMA`·동적 SQL 이 빠졌다)]
    # ⬛ throw ("  ❌ 게이트2 실패: 금지 구문(USE/CREATE DATABASE/DEFINER) {0} 건(꼴: {1}) — 회사별 DB import 가 깨진다. 출시 차단." -f $banHits, ((@($banWhat) | Sort-Object -Unique) -join ' · '))
    # 🔴 고침 14 #7 (2026-11-30 · [4] 짧은 재확인 조건 3) — **인과를 바로잡는다.**
    #   적발: 「회사별 DB import 가 깨진다」는 `USE`·`CREATE/DROP/ALTER DATABASE·SCHEMA`·`DEFINER=` 의 사유다.
    #   **동적 SQL 과는 인과가 없다** — `PREPARE`/`EXECUTE` 가 있어도 import 는 깨지지 않는다.
    #   동적 SQL 을 막는 사유는 「**읽을 수 없는 실행 장치**라 막는다」다(문자열 속을 비우는 것이 이 장치의 설계이므로 그 안의 금지 구문은 영원히 안 보인다 — 고침 13 ⒡).
    #   글 ↔ 실측 어긋남 0 으로 맞춘다(고침 13 이 §18-1 에서 바로잡겠다고 한 바로 그 병).
    # ⬛ [낡은 줄 · 고침 14 전 · 동적 SQL 까지 「import 가 깨진다」로 적어 **인과가 틀렸다**]
    # ⬛ throw ("  ❌ 게이트2 실패: 금지 구문(USE / CREATE·DROP·ALTER DATABASE·SCHEMA / DEFINER= / 동적 SQL) {0} 건(꼴: {1}) — 회사별 DB import 가 깨진다. 출시 차단." -f $banHits, ((@($banWhat) | Sort-Object -Unique) -join ' · '))
    throw ("  ❌ 게이트2 실패: 금지 구문(USE / CREATE·DROP·ALTER DATABASE·SCHEMA / DEFINER= / 동적 SQL) {0} 건(꼴: {1}) — USE·DATABASE·SCHEMA·DEFINER= 는 회사별 DB import 가 깨진다(로그인 500 진범) · 동적 SQL 은 읽을 수 없는 실행 장치라 막는다. 출시 차단." -f $banHits, ((@($banWhat) | Sort-Object -Unique) -join ' · '))
}

# ── 게이트 3: 구조 보존 — 테이블 수 하한(154 이상) + 트리거(3) ──
# ⬛ [낡은 줄 · 2026-11-29 고침 전] # ── 게이트 3: 구조 보존 — 테이블 수(125) + 트리거(3) ── (2026-06-29 schema_migrations 편입 123→124 고리4 ① / 2026-07-20 local_update_apply_status 편입 124→125 고리4 §W4-6)
# ⬛ [낡은 줄 · 2026-11-29 고침 전] if ($tableCount -ne 125) { throw "  ❌ 게이트3 실패: 구조 불일치 — 기대 125 테이블 ≠ $tableCount. 출시 차단." }
#   까닭(설계 `docs/설계/erp/머지전판_시험PC올리기_설계_20261129.md` §2-2) — 기대값 125 는 2026-07-20 이 마지막 손질이고 그 뒤 출하 DDL 은 154 까지 자랐다.
#   그래서 이 줄은 넉 달째 손 실행을 **전부** 세워(죽은 문) 아무것도 막지 못했고, 실출하는 이 문을 안 지나는 경로로 나갔다.
# 🔴 2026-11-29 대표 결재(결재 기록 §334 · 「154 이상으로」) — **하한 한 줄**. 줄면 차단 · 늘면 통과(테이블 1개 늘 때마다 다시 서지 않는다 · PR #1021 가지 155 도 그대로 지나간다).
#   하한을 올리는 일은 **별건 결재로만** 한다 — [4] 는 PR diff 에서 이 숫자를 눈으로 센다.
# ⬛ [낡은 글 · 고침 1 전 · [3-V] V-5 — 실측과 어긋났다] 「줄면 **무조건** 차단」 · 「느슨해지는 길 0」
#   바로잡음: 고침 1 뒤에도 **무조건은 아니다.** 사고로 줄면 잡고(실측 M2 · M4 · 중복 표 차단), 여러 줄 문자열을 일부러 꾸며
#   줄머리에 distinct 이름을 심으면 아직 통과할 수 있다. 그 자리는 DDL diff 를 [4] 가 보는 길과 CI DDL Smoke 가 받는다.
# 🔴 고침 1 (2026-11-29 · [3-V] 보안상무 V-1 · V-2 적발 · 실측 12변이) — **세는 법**을 고친다. 하한 값(154)은 그대로이므로 대표 결재 범위 안이다.
#   적발: 종전은 주석을 안 거른 `$sql` 에서 `'CREATE TABLE'` **글자**를 세어, 표 2개를 통째로 지우고 ① 주석 2줄 또는
#   ② 컬럼 `COMMENT 'CREATE TABLE …'` 2곳으로 154 를 채우면 통과했다(②는 문법 적법 = **사고로도 난다**). 같은 표를 두 번 적어도 통과했다.
#   ⇒ ㉠ 주석 거른 몸(`$sqlNoComments`)에서 ㉡ **줄머리 문장**만 보고 ㉢ **표 이름 distinct** 로 센다.
# 🔴 고침 2 (2026-11-29 · [4] 검증팀장 적-5 적발) — 줄 주석만 거른 몸으로는 `INSERT /*!40000*/ INTO users` 처럼
#   **블록 주석을 끼워** 문장 꼴을 깨면 셈을 빠져나간다. ⇒ 게이트3·4 는 `/* … */` 까지 걷어낸 몸(`$sqlData`)으로 센다. ⬛ [고침 3 이 이 방식을 버렸다 — `/*! … */` 는 실행 구문이라 걷어내면 샌다]
#   트리거는 `/*!50003 … */` 안에 있으므로 **트리거 셈만** 종전처럼 날 `$sql` 을 쓴다(실측: 트리거 몸에 INSERT 0건).
# 🔴 고침 3 (2026-11-29 · [4] 재확인 P1 재-1·재-2 · P2 재-3·재-4 · [3-V] 재확인 재-A) — **문장 단위**로 센다.
#   ㉠ `/*!NNNNN … */` 는 주석이 **아니다** — MariaDB 가 판 번호를 보고 **실행하는 구문**이다(이 DDL 의 트리거 3개가 그 안에서 돈다).
#      고침 2 처럼 걷어내면 `/*!40000 INSERT INTO users … */;` · `/*!40000 LOAD DATA … */;` 가 셈에서 **사라져 통과**했다(실측) ⇒ 걷어내지 말고 **속을 꺼낸다**.
#   ㉡ 그냥 블록 주석(`/* … */`)은 실행되지 않으니 지운다.
#   ㉢ `;` 로 **문장**을 쪼개 **머리 낱말**만 본다 ⇒ 한 줄에 둘(적-3)도 세고, 설명·문자열 안 글자는 문장 머리가 아니라 **거짓 차단 0**.
#      ([3-V] 재-A 가 걱정한 자리 — 정본에 `COMMENT='… INSERT ONLY …'` 가 **14곳** 있다. 글로 때우지 않고 **구조로** 없앴다.)
#   ㉣ `INTO` 는 MySQL·MariaDB 에서 **선택**이다(재-3 `INSERT \`users\` …` · 재-4 `REPLACE \`users\` …`) ⇒ 없는 꼴도 센다.
#      값 꼴(`(` · `VALUES` · `VALUE` · `SET` · `SELECT`)이 뒤따를 때만 **데이터 문장**으로 본다(설명 글 `INSERT ONLY 원장` 같은 꼴을 안 센다).
# ⬛ [낡은 줄 · 고침 1 전] $tableCount = ([regex]::Matches($sql, 'CREATE TABLE')).Count
# ⬛ [낡은 줄 · 고침 2 전 · 몸이 `$sqlNoComments` 였다] $tableNames = [regex]::Matches($sqlNoComments, …)
# ⬛ [낡은 줄 · 고침 3 전 · `/*! … */` 를 걷어내 버렸다] $sqlData = [regex]::Replace($sqlNoComments, '(?s)/\*.*?\*/', ' ')
# ⬛ [낡은 줄 · 고침 4 전 · 정규식으로 쪼갰다 — 문자열·주석·`BEGIN…END` 를 못 가려 새는 길 3개와 거짓 차단 2개가 남았다]
# ⬛   $sqlExec = [regex]::Replace($sqlNoComments, '(?s)/\*!\d*\s?(.*?)\*/', ' $1 ') · $stmtList = $sqlExec -split ';' · $dataHead = '… \s+`?([A-Za-z0-9_$]+)`?\s*(?:\(|VALUES…)'
# 🔴 고침 4 (2026-11-29 · [3-V] 3차 **반려** 3-A·3-B·3-C·3-D + [4] 3차 P1 3건·P2 2건) — **글자 가름을 버리고 훑는 장치(scanner)로 바꾼다.**
#   고침 3 의 거래가 잘못됐다: 거짓 차단 1개를 없애려고 **데이터가 새는 길 3개**를 받았다([3-V] 실측 · `users` 에 실데이터 1건이 게이트 4단을 통과했다 · #18 · #22 직결).
#   ─ 새던 길: 3-A `INSERT INTO \`db\`.\`users\` …`(수식 이름) · 3-B `INSERT INTO \`users\` PARTITION (p0) …` · 3-C `INSERT INTO\`users\`(\`id\`)VALUES(1)`(공백 0)
#     3-D `LOAD XML … INTO TABLE users` · [4] 3-1 `# 주석` 다음 줄 · [4] 3-2 줄끝 `--` 다음 줄(정본에 줄머리 아닌 `--` 가 58곳)
#   ─ 거짓 차단: [4] 3-8 **문장이 둘인 새 트리거 몸**(`BEGIN SET …; INSERT INTO stock_ledger …; END`) · [4] 3-10 `COMMENT 'rule; INSERT INTO …'`(문자열 안 `;`)
#   ⇒ 훑는 장치가 ① 문자열(`'…'` `"…"`)은 **속을 비우고**(그래서 설명·주석 글자가 판정에 아예 닿지 않는다 = 거짓 차단의 뿌리를 없앤다)
#      ② `#` · 줄끝 `--` · `/* … */` 를 걷고, `/*!NNNNN … */` 는 **속을 꺼내고**(실행 구문)
#      ③ `;` 는 **문자열 밖 · `BEGIN…END` 밖에서만** 문장 가름으로 센다(트리거 몸이 쪼개지지 않는다)
#      ④ 이름은 **수식 이름의 마지막 조각**으로 읽고, **못 읽으면 「허용 아님」으로 센다**(= 막는 쪽으로 틀린다 · 3-A · 3-C 의 뿌리)
#      ⑤ 값 꼴(`(`·VALUES·VALUE·SET·SELECT)은 **문장 안 어디든** 있으면 된다(3-B PARTITION 절)
# ⬛ [낡은 자리 · 고침 12 전 · 여기에 `Get-SqlStatementList` 정의가 있었다 — 게이트2 가 쓰도록 **게이트1 바로 뒤로 옮겼다**(위 고침 12 #1 · 옮김만 · 글자 손 0)]
function Get-SqlLastNameSegment {
    param([string]$Raw)
    $seg = ($Raw -split '\.')[-1]
    return $seg.Trim().Trim('`').Trim('"').ToLowerInvariant()
}
# ⬛ [낡은 줄 · 고침 12 전 · 게이트2 가 문장 목록을 쓰므로 **위로 옮겼다**] $script:sqlDepthLeft = 0 · $script:sqlUnterminated = $false · $stmtList = Get-SqlStatementList -Body $sqlNoComments
# ⬛ [낡은 글 · 고침 13 전 · **사실이 아니었다** — 깃발 셋 중 둘만 두 겹이었다([3-V] §3 V11 실측)]
# ⬛ 🔴 아래 두 줄은 고침 12 뒤로는 **게이트2 가 먼저** 세운다(같은 깃발을 본다). 2중 그물로 그대로 남긴다(원칙 #1 — 지우지 않는다).
# 🔴 고침 13 #7 (2026-11-30 · [3-V] §3 조건 ⓒ) — 깃발 **셋을 같은 꼴로** 만든다(두 겹 그물).
#   [3-V] 실측: 게이트2 자리의 `throw` 를 한 줄씩 지워 보니 `sqlUnterminated`·`sqlDepthLeft` 는 **아래 두 줄이 다시 막았는데**(두 겹),
#   고침 12 가 새로 만든 `sqlUnterminatedComment` 는 **게이트2 만 보아 한 겹**이었다 ⇒ 그 한 줄을 지우면
#   `/* zz` + `INSERT INTO users …` 가 **통째로 통과**한다(A4·A5·A8 이 그대로 되돌아온다). 되돌림을 막으려 만든 판에 되돌림 자리가 한 줄 남았다.
#   ⇒ 아래에 같은 깃발의 뒤 그물을 **더한다**(더하기만 · 지우기 0 · 원칙 #1).
if ($script:sqlUnterminatedComment) { throw "  ❌ 게이트3·4 실패: 미종료 블록 주석 — 닫는 표지(*/)가 없어 그 뒤 글이 통째로 주석으로 먹힌다(데이터 문장·금지 구문이 숨을 수 있다). 출시 차단." }
if ($script:sqlDepthLeft -gt 0) { throw "  ❌ 게이트3·4 실패: 문장 가름이 짝을 못 맞춤(열린 덩이 $($script:sqlDepthLeft)개) — 데이터 문장이 숨을 수 있다. 출시 차단." }
if ($script:sqlUnterminated) { throw "  ❌ 게이트3·4 실패: 닫히지 않은 문자열이 있다 — 문장 가름을 믿을 수 없다(데이터 문장이 숨을 수 있다). 출시 차단." }
# 🔴 고침 14 #3 — 네 번째 깃발의 **뒤 그물**([3-V] 반려 요건 3 「두 겹」 · 더하기만 · 지우기 0 · 원칙 #1).
#   앞 그물(게이트2) 한 줄을 지워도 여기서 다시 막혀야 깃발이 두 겹이다 — §19 에서 변이로 보인다.
if ($script:sqlUnterminatedBacktick) { throw "  ❌ 게이트3·4 실패: 미종료 백틱 식별자 — 닫히지 않은 백틱(``)이 있어 이름을 믿을 수 없다(데이터 문장이 머리를 바꿔 달고 숨을 수 있다). 출시 차단." }
# 🔴 고침 15 칸 B·C — 다섯 번째 깃발의 **뒤 겹**(앞 겹 한 줄을 지워도 여기서 다시 막혀야 두 겹이다 · 더하기만 · 지우기 0 · 원칙 #1).
#   🔴 고침 14 는 「두 겹으로 닫았다」고 **글로만** 적었다 — [3-V]·PM 실측은 뒤 겹을 내려도 묶음이 **0/120 그대로**(= 뒤 겹에 잡는 칸이 0개)였다.
#   ⇒ 이 판은 묶음 **칸 H** 가 「앞 겹을 끈 판」을 만들어 뒤 겹이 실제로 잡는지 센다(글이 아니라 동작으로).
if ($script:sqlCondUnreadable) { throw "  ❌ 게이트3·4 실패: 읽을 수 없는 조건부 실행 구문 — 서버와 해석이 갈려 데이터 문장이 숨을 수 있다. 출시 차단." }
# 🔴 고침 5([4] 4차 P2 4-5) — `SQL_MODE` 에 `NO_BACKSLASH_ESCAPES` 가 있으면 **문자열 가름이 달라진다**(`'x\'` 가 닫힌 문자열이 된다).
#   이 게이트는 역슬래시 피함이 늘 켜진 것으로 읽으므로, 그 모드가 나오면 **읽기 전제가 깨진 것**이다 ⇒ 막는 쪽으로 끝낸다.
#   정본 실측 = `NO_AUTO_VALUE_ON_ZERO` 뿐이라 지금 영향 0.
# ⬛ [낡은 줄 · 고침 7 전 · [4] 5차 P3 5-1 — 파일 **전체 글자**를 봐서, 적법한 열 주석이 모드 이름을 **글로 언급**만 해도 차단됐다
#   (`COMMENT 'do not use NO_BACKSLASH_ESCAPES in sql_mode'` → 차단 · 우리는 주석에 규칙을 적는 버릇이 있다 = 거짓 차단 꼴)]
# ⬛ if ($sqlNoComments -match '(?i)NO_BACKSLASH_ESCAPES') { throw … }
# 🔴 고침 7([4] 5차 P3 5-1) — **모드를 세우는 자리**(`SQL_MODE = <값>`)의 **값**만 본다. 글로 언급한 주석은 `=` 가 없어 걸리지 않는다.
#   한계(정직히): 주석 안에 `sql_mode='NO_BACKSLASH_ESCAPES'` 를 **그대로** 적으면 아직 걸린다 — 드물고 **막는 쪽**이라 그대로 둔다.
# 🔴 고침 8([3-V] 6차 6-D) — 모드를 **함수로** 세우면 비켜 갔다(`SET @@sql_mode = CONCAT(@@sql_mode, ',NO_BACKSLASH_ESCAPES')`).
#   ⇒ 이 게이트가 이미 고른 원칙 그대로 **값을 못 읽으면 차단**한다: 값이 홑따옴표 글귀도, 쉼표로 이은 이름도 아니면(= `(` 가 끼면) 막는다.
#   정본 실측: `SQL_MODE=` 자리의 값은 `'NO_AUTO_VALUE_ON_ZERO'` 꼴 글귀와 `@saved_sql_mode` 꼴 이름뿐이라 거짓 차단 0.
# ⬛ [낡은 줄 · 고침 9 전 · CTO L3 — 문자열·블록주석이 살아 있는 몸에서 돌아 **적법 DDL 2꼴을 거짓 차단**했다
#   (열 `COMMENT '…sql_mode=CONCAT(…)…'` · 블록 주석 `/* …CONCAT(…) 금지 */`). 고침 7 이 풀어 준 자리를 고침 8 이 다시 좁힌 것 = **되돌림 3회째의 씨**]
# ⬛ $modeHits = [regex]::Matches($sqlNoComments, "(?is)\bSQL_MODE\b\s*=\s*(.{0,200}?)(?:;|\*/|`r|`n|$)")
# 🔴 고침 9(CTO 판정 L3 · 발행 전 필수) — **모드를 세우는 문장**(문장 머리가 `SET`, 조건부 구문 `/*!NNNNN SET …*/` 포함)만 본다.
#   설명 글·주석 안의 같은 글자는 문장 머리가 `SET` 이 아니라 **닿지 않는다**(거짓 차단 0).
# 🔴 고침 15 칸 G (2026-11-30 · 지시서 §3 칸 G) — 이 검사의 `/*M!` **눈먼 자리**를 닫는다.
#   적발: 머리 자리의 조건부 표지를 `/\*!\d*` 로만 보아 **`/*M!NNNNN SET … SQL_MODE=… */` 는 이 눈에 아예 안 들어왔다**
#     (고침 14 가 가름 장치에서는 `/*M!` 를 보게 했는데, **이 검사만 손이 안 갔다** — 같은 판에서 한 자리가 남은 꼴).
#     무게: `SQL_MODE` 전제가 깨지면 문자열 가름이 달라져 **데이터 문장이 숨는다**(고침 5 가 이 검사를 세운 까닭 그대로).
#   ⇒ 표지를 `/\*[Mm]?!\d*` 로 넓힌다(`/*m!` 소문자까지 · 가름 장치의 `$bangAt` 판정과 **같은 꼴**로 맞춘다).
#   정본 영향 0 실측(2026-11-30): 정본의 `/*M!` 3곳은 `/*M!999999 \- enable the sandbox mode */`(SET 없음) ·
#     `/*M!100616 SET @OLD_NOTE_VERBOSITY=… */`(SQL_MODE 아님) · `/*M!100616 SET NOTE_VERBOSITY=… */`(SQL_MODE 아님) ⇒ 새로 걸리는 것 0건.
#     `SQL_MODE=` 를 세우는 정본 줄은 종전처럼 `/*!40101 SET @OLD_SQL_MODE=@@SQL_MODE, SQL_MODE='NO_AUTO_VALUE_ON_ZERO' */;` 뿐이고 값에 `(` 가 없다.
# ⬛ [낡은 줄 · 고침 15 전 · 머리 표지가 `/\*!\d*` 라 `/*M!` · `/*m!` 를 **못 봤다**]
# ⬛ $modeHits = [regex]::Matches($sqlNoComments, "(?is)(?:^|;)\s*(?:/\*!\d*\s*)?SET\b[^;]{0,400}?\bSQL_MODE\b\s*=\s*([^;]{0,200}?)(?=;|\*/|$)")
# 🔴 고침 16 (B5) 2026-11-30 — 칸 G 의 **닻 앞 주석 한 조각**을 닫는다(지시서 §3 B · [3-V] 고침 15 반려 P1-1 · PM §9 `X7`).
#   적발: 닻은 `(?:^|;)\s*` 인데 ㉠ `$sqlNoComments` 는 **줄머리 `--` 줄만** 걷으므로 `/* … */` 와 `#` 줄은 **그대로 남고**
#     ㉡ `(?is)` 에 `m` 이 없어 `^` 는 **글 전체 맨 앞 한 자리**뿐이다(실질 닻은 `;` 하나) ㉢ `\s*` 는 `/*` 도 `#` 도 못 넘는다
#     ⇒ `;` 와 `SET` 사이에 **주석 한 조각**만 있으면 이 검사가 그 문장을 **아예 못 본다**(PM 실측: 민 꼴은 BLOCK/3 인데 `/* pad */` 가 붙으면 PASS).
#   🔴 무게: `mariadb-dump` 산출물은 `/* … */` 로 가득하다 — 이 우회로는 **꾸미지 않아도 자연히 생기는 모양**이다. 그리고 막히는 대상이
#     `NO_BACKSLASH_ESCAPES`·`ANSI_QUOTES` = **문자열·이름 가름 전제**다 ⇒ 전제가 깨지면 데이터 문장이 숨는다(칸 G 가 선 까닭 그대로).
#   ⇒ 이 검사만 쓰는 몸을 따로 만든다: **민 블록 주석**(`/*! `·`/*M!` 조건부 **실행 구문은 남긴다**)과 **줄머리 `#`·`--` 줄**을 걷는다.
#     판정 regex 는 **한 글자도 안 바꿨다**(몸만 바꿨다) · 걷기는 **막는 쪽으로만** 넓어진다(주석이 사라져 닻이 `SET` 에 닿는다).
#   정본 영향 0 실측(2026-11-30 · 내 손): 정본의 `/*` **전건이 `/*!`·`/*M!`**(민 블록 주석 **0건**) ⇒ 첫 걷기는 정본에서 **아무것도 안 지운다**.
#     `SQL_MODE` 가 선 정본 줄은 `:25` `/*!40101 SET @OLD_SQL_MODE=@@SQL_MODE, SQL_MODE='NO_AUTO_VALUE_ON_ZERO' */;` 와 `:5073` 되돌림 줄 **둘뿐**이고 둘 다 조건부라 남는다.
# ⬛ [낡은 줄 · 고침 16 전 · 몸이 `$sqlNoComments` 라 닻 앞 주석 한 조각으로 검사가 죽었다 — 줄 그대로 보존]
# ⬛ $modeHits = [regex]::Matches($sqlNoComments, "(?is)(?:^|;)\s*(?:/\*[Mm]?!\d*\s*)?SET\b[^;]{0,400}?\bSQL_MODE\b\s*=\s*([^;]{0,200}?)(?=;|\*/|$)")
$sqlModeBody = [regex]::Replace($sqlNoComments, '(?s)/\*(?![Mm]?!)(?:(?!\*/)[\s\S])*?\*/', ' ')
$sqlModeBody = [regex]::Replace($sqlModeBody, '(?m)^[ \t]*(?:\#|--).*$', ' ')
$modeHits = [regex]::Matches($sqlModeBody, "(?is)(?:^|;)\s*(?:/\*[Mm]?!\d*\s*)?SET\b[^;]{0,400}?\bSQL_MODE\b\s*=\s*([^;]{0,200}?)(?=;|\*/|$)")
foreach ($modeHit in $modeHits) {
    $modeVal = $modeHit.Groups[1].Value
    if ($modeVal -match '\(') {
        throw "  ❌ 게이트3·4 실패: SQL_MODE 를 식·함수로 세운다($($modeVal.Trim())) — 값을 읽을 수 없어 문자열 가름 전제를 믿을 수 없다. 출시 차단."
    }
    if ($modeVal -match '(?i)NO_BACKSLASH_ESCAPES') {
        throw "  ❌ 게이트3·4 실패: SQL_MODE 에 NO_BACKSLASH_ESCAPES 를 세운다 — 문자열 가름 전제가 달라져 데이터 문장이 숨을 수 있다. 출시 차단."
    }
    # 🔴 고침 15 칸 G — 목록에 **ANSI_QUOTES** 를 더한다(지시서 §3 칸 G).
    #   까닭: `ANSI_QUOTES` 가 켜지면 겹따옴표(")가 **문자열이 아니라 식별자 인용**이 된다.
    #     이 게이트의 가름 장치는 `'…'` 와 `"…"` 를 **둘 다 문자열로 보아 속을 비운다** ⇒ 그 모드에서는
    #     `"…"` 안의 글자가 실제로는 **이름**인데 우리는 비워 버리고, 반대로 이름 안의 `;` 를 문장 가름으로 세지 않는다
    #     = `NO_BACKSLASH_ESCAPES` 와 **똑같이 읽기 전제가 깨진 것**이므로 같은 대접으로 막는다(막는 쪽).
    #   정본 영향 0 실측(2026-11-30): 정본에 `ANSI_QUOTES` 글자 **0건**(모드 값은 `NO_AUTO_VALUE_ON_ZERO` 뿐).
    if ($modeVal -match '(?i)ANSI_QUOTES') {
        throw "  ❌ 게이트3·4 실패: SQL_MODE 에 ANSI_QUOTES 를 세운다 — 겹따옴표가 이름 인용이 되어 문자열·이름 가름 전제가 달라져 데이터 문장이 숨을 수 있다. 출시 차단."
    }
}
$tableHead  = '(?is)^\s*CREATE\s+TABLE\s+(?:IF\s+NOT\s+EXISTS\s+)?((?:`[^`]+`|[A-Za-z0-9_$]+)(?:\s*\.\s*(?:`[^`]+`|[A-Za-z0-9_$]+))*)'
$dataVerb   = '(?is)^\s*(?:INSERT|REPLACE)\b(?:\s+(?:LOW_PRIORITY|DELAYED|HIGH_PRIORITY|IGNORE))*\s*(?:INTO\b)?\s*'
$dataName   = '((?:`[^`]+`|[A-Za-z0-9_$]+)(?:\s*\.\s*(?:`[^`]+`|[A-Za-z0-9_$]+))*)'
$valueShape = '(?is)(\(|\bVALUES\b|\bVALUE\b|\bSET\b|\bSELECT\b)'
# 🔴 고침 15 칸 D (2026-11-30 · PM 직접대조 §2 `N5`·`N5c` 집안 · 지시서 §2 ⒜ · §3 칸 D) — 데이터 문장의 **머리 닻을 걷는다.**
#   적발: `$dataVerb` 의 `^\s*` 때문에 **머리가 바뀌면 같은 INSERT 가 안 보인다**:
#     `/*M!999999 ZZ */INSERT INTO ` + 백틱 users + ` …` ⇒ 속을 흘려보내면 문장이 ` ZZ INSERT INTO …` 이 되어 머리가 `ZZ` ⇒ **PASS**.
#     같은 꼴로 `REPLACE` 도 샌다. 머리로 올 글자는 **아무 낱말이나**라 닻 목록으로는 영원히 못 닫는다(지시서 §2 ⒜ 「병은 주석이 아니라 머리 닻이다」).
#   ⇒ 머리 닻 없는 `$dataVerbAny` 를 **둘째 겹**으로 더한다(머리 닻 판정은 **그대로 먼저** 본다 · 더하기만 · 지우기 0 · 원칙 #1).
#   🔴 거짓 차단을 같이 재야 하는 자리다(고침 13 이 이 자리에서 2꼴을 거짓 차단했다) ⇒ **루틴 정의 문장은 둘째 겹에서 뺀다**:
#     `CREATE … TRIGGER|PROCEDURE|FUNCTION|EVENT` 몸 안의 `INSERT` 는 import 때 돌지 않는다(묶음 `P07`·`P08`·`P11`·`P13`·`K02` 가 PASS 로 받친다).
#     그 전제가 깨지는 꼴(`CALL` 로 실제로 돌리는 꼴 = `N6`)은 위 칸 F 가 게이트2 에서 막는다 — **두 칸이 한 벌**이다.
#   거짓 차단이 안 나는 까닭(머리 닻을 걷어도): 이 판정이 보는 몸은 문자열 속이 **비워지고** 주석이 **걷힌** 문장이다
#     ⇒ 정본 `COMMENT='… INSERT ONLY …'` 14곳 · 줄머리·줄끝 주석의 `INSERT` 글자는 **구조로 이미 없다**(묶음 `P04`·`P06`·`P25`·`P31` 가 받친다).
#   정본 영향 0 실측(2026-11-30 · 날 낱말 셈): `insert` **23건** 전부 ㉠ 주석 줄 ㉡ `COMMENT '…'` 글귀 ㉢ 트리거 정의(`… BEFORE/AFTER INSERT ON …`)
#     ⇒ 둘째 겹에 새로 걸리는 정본 문장 **0건**(묶음 `P01` 정본 그대로 PASS 로 센다).
$dataVerbAny = '(?is)(?:INSERT|REPLACE)\b(?:\s+(?:LOW_PRIORITY|DELAYED|HIGH_PRIORITY|IGNORE))*\s*(?:INTO\b)?\s*'
# ⬛ [낡은 줄 · 고침 16 전 · 이 자리에 정의가 있었다 — **게이트2 가 쓰도록 위로 옮겼고** 면제 목록에서 `EVENT` 를 뺐다(위 고침 16 참조) · 줄 그대로 보존]
# ⬛ $routineDef  = '(?is)\bCREATE\b[\s\S]{0,300}?\b(?:TRIGGER|PROCEDURE|FUNCTION|EVENT)\b'
# 🔴 고침 16 (A8) — 둘째 겹에서 **머리가 `GRANT`·`REVOKE` 인 문장을 뺀다**(지시서 §3 A · [4] D-3).
#   적발: `GRANT INSERT (id) ON hitpan.common_codes TO 'u'@'localhost';` 는 **적법한 칸 수준 권한 문장**인데
#     둘째 겹이 낱말 `INSERT` 를 보고 데이터 문장으로 세었다 ⇒ `$valueShape` 의 `(` 가 **칸 목록 괄호**에 맞고
#     이름 자리에 `(` 가 와서 `(이름을 읽지 못함)` 으로 세어져 게이트4 가 섰다(PM 실측 BLOCK/4).
#   ⇒ 권한 문장은 **데이터를 넣지 않는다**(문법상 불가) ⇒ 머리 이름으로 뺀다. 묶음 `P38`·`P43`·`P54` 가 PASS 로 받친다.
$grantHead   = '(?is)^\s*(?:GRANT|REVOKE)\b'
# 🔴 고침 16 (B4) — **허용 시드 표에 건 트리거**의 몸을 본다(지시서 §3 B · [3-V] 고침 15 반려 P0-3).
#   적발: 루틴 면제의 받침은 「루틴 몸 안 `INSERT` 는 import 때 돌지 않는다」인데, **허용 시드 표**(`common_codes`·`schema_migrations`)에
#     건 `AFTER INSERT` 트리거는 **정본에 그 표의 시드 INSERT 가 실재하므로**(`hitpan_db_clean.sql:3662`·`:4811`) import 때 **반드시 돈다**
#     — `CALL` 도, 스케줄러도, 사람 손도 필요 없다. 🔴 **게이트 자신이 허용한 바구니가 방아쇠**다.
#   ⇒ 그 트리거만 **몸(`FOR EACH ROW` 뒤)** 을 데이터 문장으로 센다. 🔴 **넓히면 A2 가 걸린다**(같은 시드 표 트리거가 `CALL` 만 하는 적법 꼴 = 묶음 `P48`)
#     ⇒ 트리거 정의 머리(`AFTER INSERT ON …` 의 낱말 `INSERT`)는 **범위 밖**으로 두고 **몸만** 본다 — 그래야 A2 가 PASS 로 남는다.
#   그 밖 표(정본 트리거 3개는 `partner_special_prices`·`tax_invoices`)의 트리거는 **종전 그대로 면제**다(묶음 `P07`·`P08`·`P11`·`P13`·`K02`).
$seedTrgHead = '(?is)^\s*CREATE\b[^(]{0,200}?\bTRIGGER\b[\s\S]{0,400}?\bON\s+((?:`[^`]+`|[A-Za-z0-9_$]+)(?:\s*\.\s*(?:`[^`]+`|[A-Za-z0-9_$]+))*)[\s\S]*?\bFOR\s+EACH\s+ROW\b([\s\S]*)$'
# 🔴 고침 16 — 허용 표 목록 정의를 **여기로 옮겼다**(종전 자리는 게이트4 머리 · 그 자리에 ⬛ 로 남겼다 · 글자 손 0).
#   까닭: 위 `$seedTrgHead` 판정이 「이 트리거가 **허용 시드 표** 위인가」를 물어야 하는데 목록이 아래에 있어 쓸 수 없었다(PS 는 그때 `$null` 이다).
#   🔴 목록을 **두 벌로 적지 않는다** — 적으면 둘이 갈라지는 날 트리거 쪽 눈이 조용히 꺼진다(이 게이트가 세 번 겪은 꼴).
$allowInsertTables = @('common_codes', 'schema_migrations')
# 🔴 고침 18 걸음 ⓒ · 칸 ② (2026-11-30 · [3-V] 반려 P0-ㄴ · 설계 §4) — `CALL` 대상 루틴의 **몸까지 따라 읽는다.**
#   적발: 고침 16 B4 는 **허용 시드 표 트리거의 몸**을 보게 했지만 그 몸이 `CALL p1()` 로 끝나면 **거기서 눈이 멈췄다.**
#     `CREATE TRIGGER t AFTER INSERT ON common_codes FOR EACH ROW CALL p1();` + `CREATE PROCEDURE p1() BEGIN INSERT INTO employees … END;`
#     ⇒ 🔴 **정본에 `common_codes` 시드 INSERT 가 실재하므로 import 때 반드시 돈다**(`hitpan_db_clean.sql:3662`·`:4811`)
#        = 게이트 자신이 허용한 바구니가 방아쇠인데, 데이터는 **프로시저 몸**에 있어 아무 그물에도 안 걸렸다(P0-ㄴ 본체).
#   ⇒ 이 파일 안에 **선언된 프로시저·함수 몸의 표**(이름 → 문장)를 **루프보다 먼저** 한 번 만든다.
#     🔴 **루프보다 먼저**인 것이 핵이다 — 트리거가 프로시저보다 **앞에 와도** 잡힌다(자리 바꾸기 방어).
#   🔴 **깊이 숫자를 쓰지 않는다**(설계 §4-2) — 멈춤은 「선언 집합이 유한 + 본 이름 재방문 금지」(전이 닫힘)로 선다
#     ⇒ 깊이 1·2·3… 어디든 같고 **순환(`A→B→A`)도 멈춘다**(묶음 `W2`·`W3` 축).
#   🔴 **`CALL` 을 다 막는 길이 아니다** — 고침 16 이 되돌린 거짓 차단이고 `:608` 집안이 적법 꼴을 적어 뒀다.
#     사슬의 뿌리는 **허용 시드 표 트리거 하나**뿐이고, 그 밖 트리거의 `CALL` 은 종전대로 면제다(설계 §4-1).
$zRoutineHead = '(?is)\bCREATE\b[\s\S]{0,300}?\b(?:PROCEDURE|FUNCTION)\s+' + $dataName
$zCallName    = '(?i)\bCALL\s+' + $dataName
$zRoutineBody = @{}
foreach ($zDecl in $stmtList) {
    if ([string]::IsNullOrWhiteSpace($zDecl)) { continue }
    $zmDecl = [regex]::Match($zDecl, $zRoutineHead)
    if ($zmDecl.Success) {
        $zDeclKey = (Get-SqlLastNameSegment $zmDecl.Groups[1].Value)
        if (-not $zRoutineBody.ContainsKey($zDeclKey)) { $zRoutineBody[$zDeclKey] = $zDecl }
    }
}
$tableNames = @(); $dataTables = @(); $loadDataCount = 0
# 🔴 고침 19 걸음 ⓗ (2026-11-30 · [3-V] P1-T · 지시서 §2 ⓗ) — **문장 차례마다** 「데이터 문장으로 세졌나」를 적어 둔다.
#   까닭: 아래 `:1113` 대조 셈은 **합계 비교**(`$crossNet -gt $insertCount`)라 **다른 문장의 빚으로 메워진다**
#     — 허용 표의 적법한 `INSERT … SET …` 한 줄이 `$insertCount` 만 +1 해서(값 꼴 `SET` 은 `VALUES (` 가 아니다)
#     쪼갠 혼입 한 건을 **정확히 상쇄**했다([3-V] P0-S `X2` 가 그 빚으로 2건을 통과시켰다).
#   ⇒ 합계 말고 **문장 단위 짝 맞추기**를 더한다: 「값 꼴은 있는데 그 문장에서 데이터 문장이 하나도 안 세졌다」 = 삼킴.
# ⬛ [바로 아래 한 줄은 **낡은 글**이다 · 고침 19 CTO 조건 ② 전 · 🔴 **글자 하나 안 고치고 그대로 둔다**(원칙 #1) — 정본은 그 아래 고친 글]
#     🔴 짝 맞추기는 **문장마다 닫히므로 다른 문장의 빚으로 메울 수 없다**(상쇄 불가가 구조다 · 합계의 뿌리 병을 끊는다).
#   🔴 고침 19 CTO 조건 ② 고친 글([3-V] §8 · 2026-12-01) — 위 괄호 안 「**상쇄 불가가 구조다**」는 **근거보다 넓었다 = 거짓이다.**
#     🔴 참인 것은 **「문장 사이 빚으로는 못 메운다」**뿐이고, 그 받침은 묶음 `X08` 과 [3-V] `A3` 실측이다(그 둘은 참이다).
#     🔴 안 끊은 길이 둘 있다:
#       ⒜ `D2` 꼴 = **한 문장 안 상쇄** — 자기 문장의 허용 `INSERT` 가 `$zDataSeen[$zi]` 를 세워 짝 맞추기를 무력화한다
#          ⇒ 상쇄가 없어진 것이 아니라 **문장 사이에서 문장 안으로 옮겨 갔을** 뿐이다.
#       ⒝ `H2`·`H4`·`H7`·`H12` 꼴 = **면제 낱말 하나로** `$zShapeHere` 가 `false` 가 되어 짝 맞추기에 **아예 닿지 않는다**.
#     🔴 ⒝ 집안(면제 낱말 위조)을 못 박는 봉인칸 `X13`~`X16` 은 **대표 결재(본표 새 행) 뒤**로 묶였다(CTO 조건 ⑤) — 이 판에 넣지 않았다.
#     🔴 코드 손 0 — 이 정정은 **글만**이다(판정 한 줄도 안 바뀌었다).
$zDataSeen = @{}
# ⬛ [낡은 줄 · 고침 18 전 · 차례를 몰라 몫을 쓸 수 없었다 — 줄 그대로 보존]
# ⬛ foreach ($stmtOne in $stmtList) {
for ($zi = 0; $zi -lt $stmtList.Count; $zi++) {
    $stmtOne = $stmtList[$zi]
    if ([string]::IsNullOrWhiteSpace($stmtOne)) { continue }
    if ($stmtOne -match '(?is)\bLOAD\s+(?:DATA|XML)\b') { $loadDataCount++; continue }
    # 🔴 고침 16 (B4) — **허용 시드 표 트리거의 몸**을 먼저 센다. 🔴 자리가 `continue` **앞**인 것이 핵이다
    #   (고침 15 는 같은 병을 `continue` **뒤**에서 고쳐 안 들었다 — PM §9-2 「문 앞에서 돌아서 나가는 길이 있으면 안 듣는다」).
    #   몸만 보므로 트리거 머리의 `AFTER INSERT ON …` 은 판정에 닿지 않는다 ⇒ A2(`… FOR EACH ROW CALL zz_other()`)는 **PASS 로 남는다**.
    $mSeedTrg = [regex]::Match($stmtOne, $seedTrgHead)
    if ($mSeedTrg.Success -and ($allowInsertTables -contains (Get-SqlLastNameSegment $mSeedTrg.Groups[1].Value))) {
        $trgBody = $mSeedTrg.Groups[2].Value
        if (($trgBody -match $dataVerbAny) -and ($trgBody -match $valueShape)) {
            $mTrgName = [regex]::Match($trgBody, $dataVerbAny + $dataName)
            if ($mTrgName.Success) {
                $trgRaw  = $mTrgName.Groups[1].Value
                $trgNoWs = ($trgRaw -replace '\s', '')
                if ($trgNoWs -match '\.') { $dataTables += $trgNoWs.Trim('`').ToLowerInvariant() }
                else { $dataTables += (Get-SqlLastNameSegment $trgRaw) }
            }
            else { $dataTables += '(이름을 읽지 못함)' }   # 🔴 못 읽으면 허용 아님으로 센다 = 막는 쪽
            $zDataSeen[$zi] = $true   # 🔴 고침 19 ⓗ — 시드 트리거 몸으로도 **세졌다**(짝 맞추기 쪽에서 쓴다)
        }
        # 🔴 고침 18 걸음 ⓒ ⒉·⒊ — 이 트리거 몸의 `CALL` 에서 **사슬을 따라간다**(선언 집합에 대한 닫힘 · 깊이 숫자 0).
        $zQueue = New-Object System.Collections.ArrayList
        foreach ($zmc in [regex]::Matches($trgBody, $zCallName)) { [void]$zQueue.Add($zmc.Groups[1].Value) }
        $zSeen = @{}
        while ($zQueue.Count -gt 0) {
            $zCallee = (Get-SqlLastNameSegment $zQueue[0]); $zQueue.RemoveAt(0)
            if ($zSeen.ContainsKey($zCallee)) { continue }   # 🔴 본 이름은 다시 안 본다 ⇒ 순환도 멈춘다(`W3`)
            $zSeen[$zCallee] = $true
            if (-not $zRoutineBody.ContainsKey($zCallee)) {
                # 🔴 ⒊ 못 찾으면 **막는 쪽**으로 센다 — 게이트가 안전함을 **증명할 수 없다.**
                #   빈 출하 DDL 에서 트리거가 **그 파일에 없는** 루틴을 부르는 것은 그 자체로 깨진 설치본이다.
                #   🔴 묶음 `P48 (A2)` 가 바로 이 꼴이고, 그래서 그 칸의 기대값을 `PASS` → `BLOCK` 으로 바꿨다(PM 결재 ⒜).
                $dataTables += '(불러온 루틴을 못 찾음)'
                $zDataSeen[$zi] = $true   # 🔴 고침 19 ⓗ
                continue
            }
            $zCalleeBody = $zRoutineBody[$zCallee]
            foreach ($zmc2 in [regex]::Matches($zCalleeBody, $zCallName)) { [void]$zQueue.Add($zmc2.Groups[1].Value) }
            if (($zCalleeBody -match $dataVerbAny) -and ($zCalleeBody -match $valueShape)) {
                $zmCallName = [regex]::Match($zCalleeBody, $dataVerbAny + $dataName)
                if ($zmCallName.Success) {
                    $zcRaw  = $zmCallName.Groups[1].Value
                    $zcNoWs = ($zcRaw -replace '\s', '')
                    if ($zcNoWs -match '\.') { $dataTables += $zcNoWs.Trim('`').ToLowerInvariant() }
                    else { $dataTables += (Get-SqlLastNameSegment $zcRaw) }
                }
                else { $dataTables += '(이름을 읽지 못함)' }
                $zDataSeen[$zi] = $true   # 🔴 고침 19 ⓗ — `CALL` 사슬로도 **세졌다**
            }
        }
    }
    $mTable = [regex]::Match($stmtOne, $tableHead)
    if ($mTable.Success) { $tableNames += (Get-SqlLastNameSegment $mTable.Groups[1].Value); continue }
    # 🔴 고침 18 걸음 ⓑ ⒌ (2026-11-30 · [4] 반려 P0-ㄱ `V1`~`V4`·`V6`·`V7` · 설계 §3-2 ⒋) — 데이터 문장 판정을 **몫마다 한 번씩** 돌린다.
    #   적발: 종전은 문장 **전체** 글자로 판정해 「조건부 속 루틴 머리」가 **밖의 데이터 문장**까지 면제했다
    #     (`/*M!999999 CREATE TRIGGER zz */ INSERT INTO employees … VALUES (…)` ⇒ 머리 닻 겹도 머리가 바뀌어 못 보고,
    #      둘째 겹은 `$routineDef` 면제에 걸려 빠졌다 = **두 겹이 함께 꺼졌다**).
    #   ⇒ 동사·값 꼴·이름·`$grantHead`·면제를 **전부 그 몫 글자로** 본다. 면제는 **자기 몫 안**에서만 받는다.
    #   🔴 **두 몫을 각자** 돈다(한쪽만 보면 정본이 막힌다 — 설계가 실측으로 버린 안).
    # ⬛ [낡은 줄 · 고침 19 전 · **두 몫만** 돌아 `Plain`(종전 글자) 몫을 아무도 판정하지 않았다([3-V] P0-S) — 줄 그대로 보존]
    # ⬛ foreach ($zShare in @($zRealList[$zi], $zCondList[$zi])) {
    # 🔴 고침 19 ⓖ — 몫 집합을 `Get-ZJudgeShares` **한 곳**에서 받는다(`Plain` 포함 · 위 함수 자리의 까닭).
    foreach ($zShare in (Get-ZJudgeShares $zi)) {
    if ([string]::IsNullOrWhiteSpace($zShare)) { continue }
    # 🔴 고침 15 칸 D — 어느 겹으로 잡았는지 기억해 **이름도 그 겹으로 읽는다**(머리 닻으로 잡은 것은 종전 그대로).
    $verbUsed = ''
    # ⬛ [낡은 줄 · 고침 18 전 · 문장 **전체** 글자로 보아 조건부 속 머리가 밖의 데이터 문장을 면제했다 — 줄 그대로 보존]
    # ⬛ if ($stmtOne -match $dataVerb) { $verbUsed = $dataVerb }
    if ($zShare -match $dataVerb) { $verbUsed = $dataVerb }
    # 🔴 고침 15 칸 D — 루틴 정의 되보기는 **백틱 식별자 속을 비운 사본**에서 한다(게이트2 의 `$stmtJudge` 와 같은 꼴).
    #   내 손 적발(이 판을 쓰면서 스스로 찾았다): 되보기를 날 `$stmtOne` 에서 하면 **칸 이름이 우회로가 된다** —
    #     `/*M!999999 ZZ */INSERT INTO `users`(`CREATE zz TRIGGER`) VALUES (1);`
    #   처럼 백틱 **이름 안에** `CREATE … TRIGGER` 를 적어 넣으면 「루틴 정의」로 읽혀 둘째 겹에서 빠지고,
    #   머리는 `ZZ` 라 첫 겹(머리 닻)에도 안 걸려 **PASS** 한다 = 내가 닫으러 온 구멍을 같은 자리에 다시 여는 꼴이었다.
    #   (고침 8 6-B 가 트리거 셈에서, 고침 13 ⒞ 가 금지 구문 셈에서 **이미 두 번** 잡은 집안이다 — 칸 이름은 낱말이 아니다.)
    #   ⇒ 비운 사본으로 되본다. 적법한 루틴은 `CREATE`·`TRIGGER` 같은 **낱말이 백틱 밖**에 있으므로 그대로 빠진다
    #     (묶음 `P07`·`P08`·`P11`·`P13`·`K02` 가 PASS 로 받친다) · 새 칸 `B110` 이 이 우회로를 센다.
    # ⬛ [낡은 줄 · 이 판 안에서 고친 것 · 날 문장으로 되보아 백틱 칸 이름이 우회로였다] elseif (($stmtOne -notmatch $routineDef) -and ($stmtOne -match $dataVerbAny)) { $verbUsed = $dataVerbAny }
    # ⬛ [낡은 줄 · 고침 16 전 · 머리가 `GRANT`·`REVOKE` 인 적법 권한 문장을 데이터 문장으로 세었다([4] D-3) — 줄 그대로 보존]
    # ⬛ elseif ((([regex]::Replace($stmtOne, '`(?:``|[^`])*`', '``')) -notmatch $routineDef) -and ($stmtOne -match $dataVerbAny)) { $verbUsed = $dataVerbAny }
    # ⬛ [낡은 줄 · 고침 18 전 · 문장 **전체** 글자로 보았다 — 줄 그대로 보존]
    # ⬛ elseif (($stmtOne -notmatch $grantHead) -and (([regex]::Replace($stmtOne, '`(?:``|[^`])*`', '``')) -notmatch $routineDef) -and ($stmtOne -match $dataVerbAny)) { $verbUsed = $dataVerbAny }
    elseif (($zShare -notmatch $grantHead) -and (([regex]::Replace($zShare, '`(?:``|[^`])*`', '``')) -notmatch $routineDef) -and ($zShare -match $dataVerbAny)) { $verbUsed = $dataVerbAny }
    # ⬛ [낡은 줄 · 고침 15 전 · **머리 닻**이라 조건부 주석이 머리를 바꾸면 안 보였다] if ($stmtOne -match $dataVerb) {
    if ($verbUsed -ne '') {
        # 데이터 문장 — 값 꼴은 문장 **안 어디든** 있으면 된다(PARTITION 절 따위가 끼어도 센다)
        # ⬛ [낡은 줄 · 고침 18 전] if ($stmtOne -notmatch $valueShape) { continue }
        if ($zShare -notmatch $valueShape) { continue }
        # ⬛ [낡은 줄 · 고침 15 전 · 이름도 **머리 닻**으로만 읽어 둘째 겹으로 잡은 문장의 이름을 못 읽었다] $mName = [regex]::Match($stmtOne, $dataVerb + $dataName)
        # ⬛ [낡은 줄 · 고침 18 전] $mName = [regex]::Match($stmtOne, $verbUsed + $dataName)
        $mName = [regex]::Match($zShare, $verbUsed + $dataName)
        if ($mName.Success) {
            # 🔴 고침 9(CTO 판정 ⒠ · 실측) — 허용 판정이 **마지막 이름 조각만** 보던 탓에 `otherdb.common_codes` 가 통과했다.
            #   ⇒ **수식 이름(`a.b`)은 허용으로 세지 않는다** — 수식째로 넣어 허용 목록에 안 걸리게 한다(막는 쪽 · 정본은 수식 이름 0건이라 거짓 차단 0).
            # ⬛ [낡은 줄 · 고침 11 전 · [3-V] 9-A 🔴 — **공백 지운 사본으로 이름을 세어 허용 바구니가 넓어졌다**]
            # ⬛   $rawName = ($mName.Groups[1].Value -replace '\s', ''); if ($rawName -match '\.') {…} else { $dataTables += (Get-SqlLastNameSegment $rawName) }
            # 🔴 고침 11([3-V] 9-A · 발행 전 필수) — 백틱 이름 **안의 공백**까지 지운 사본으로 세어
            #   `` `common _codes` `` · `` `common_codes ` `` · 백틱 안 줄바꿈이 **허용 표로 읽혔다** ⇒ `tenant_id` 든 고객 행이 게이트 4단을 통과했다(#18 · #22 직결 · 허용 바구니 안이라 대조 셈도 못 잡는다).
            #   아홉 판 중 **허용 목록이 넓어진 것은 이번이 처음**이고, 이 게이트가 스스로 적은 원칙(「못 읽으면 허용 아님 = 막는 쪽」)과 **반대 방향**이었다.
            #   ⇒ 공백 지운 사본은 **수식 이름 가름(`.`)에만** 쓰고, **이름은 원문으로 센다.**
            $nameRaw  = $mName.Groups[1].Value
            $nameNoWs = ($nameRaw -replace '\s', '')
            # 🔴 고침 19 걸음 ⓙ ⒝ (2026-11-30 · [3-V] P1-U · 지시서 §2 ⓙ ⒝) — **차단 사유 글만** 고친다(판정 손 0).
            #   적발: `INSERT INTO /*M!999999 ``employees`` */ (``id``) VALUES (9);` 를 막기는 하는데
            #     사유 글에 표 이름을 **`[into]`** 로 적었다. `$dataVerb` 의 `(?:INTO\b)?` 가 **마음대로 안 먹는** 자리라
            #     되돌아와 이름 자리에서 낱말 `INTO` 를 집기 때문이다(이름이 공백이 된 꼴).
            #   ⇒ 날 낱말 `INTO` 는 **표 이름이 아니다** ⇒ 종전부터 쓰던 `(이름을 읽지 못함)` 으로 적는다.
            #   🔴 **판정은 한 자리도 안 바뀐다**: `into` 도 `(이름을 읽지 못함)` 도 허용 목록 밖이라 **같은 게이트·같은 사유·같은 건수**다
            #     (백틱 든 `` `into` `` 는 이 조건에 안 걸린다 — 글자에 백틱이 남아 있다 ⇒ 진짜 `into` 표는 그대로 이름으로 적힌다).
            #   사람이 로그를 읽고 **엉뚱한 표를 뒤지는** 자리라 고친다(묶음 `P57` 가 사유 낱말로 받친다).
            if ($nameRaw -match '(?i)^\s*INTO\s*$') { $dataTables += '(이름을 읽지 못함)' }
            # ⬛ [낡은 줄 · 고침 19 전 · 위 조건이 없어 날 낱말 `INTO` 가 표 이름으로 적혔다 — 두 줄 그대로 보존]
            # ⬛ if ($nameNoWs -match '\.') { $dataTables += $nameNoWs.Trim('`').ToLowerInvariant() }
            # ⬛ else { $dataTables += (Get-SqlLastNameSegment $nameRaw) }
            elseif ($nameNoWs -match '\.') { $dataTables += $nameNoWs.Trim('`').ToLowerInvariant() }
            else { $dataTables += (Get-SqlLastNameSegment $nameRaw) }
            $zDataSeen[$zi] = $true   # 🔴 고침 19 ⓗ — 이 문장은 데이터 문장으로 **세졌다**(짝 맞추기 쪽에서 쓴다)
        }
        else { $dataTables += '(이름을 읽지 못함)'; $zDataSeen[$zi] = $true }   # 🔴 못 읽으면 허용 아님으로 센다 = 막는 쪽
    }
    }   # 🔴 고침 18 걸음 ⓑ ⒌ — 몫 고리 닫기
}
$tableCount   = (@($tableNames) | Sort-Object -Unique).Count
# ⬛ [낡은 글 · 고침 6 전 · [3-V] 5차 5-A — 고침 2 시절 글이고 지금은 **틀렸다**] 트리거는 `/*!50003 … */` 지시 블록 안에 있어 주석 거른 몸에서는 사라진다 ⇒ 종전처럼 `$sql` 에서 센다(손 0).
# ⬛ [낡은 줄 · 고침 6 전] $triggerCount = ([regex]::Matches($sql, '(?im)CREATE.*TRIGGER|50003 .*TRIGGER')).Count
# 🔴 고침 6 ([3-V] 5차 5-A · **사고 꼴**) — 트리거 칸만 손 0 으로 남아 **날 `$sql`(주석 포함)에서 글자**를 셌다.
#   그래서 트리거 1개가 **사라졌는데** `-- ⬛ [낡은 줄] /*!50003 CREATE*/ … TRIGGER …` 주석 한 줄만 있으면 셈이 3 으로 남아 통과했다(실측).
#   이 저장소의 공식 관습(⬛ 낡은 줄 보존 · 이 PR 자신이 20줄 넘게 더했다)이 곧 우회로였다 — 표 쪽은 이미 닫혔는데 트리거 쪽만 열려 있었다.
#   무게: 트리거가 조용히 빠진 DDL = 원장 자동계산(`trg_psp_ratio_*`) · 세금계산서 잠금(`trg_tax_invoices_issued_lock`)이 **없는 채로 고객 PC 에 깔린다.**
#   ⇒ 트리거도 **이미 가른 `$stmtList` 의 문장 머리**로 센다(고침 4·5 가 `/*! … */` 속을 꺼내므로 트리거 문장이 목록 안에 있다 · 정본 실측 글자셈 3 = 문장머리셈 3).
# 🔴 고침 8([3-V] 6차 6-B) — `[\s\S]{0,200}?` 는 `CREATE TABLE … (… `trigger` …)` 처럼 **칸 이름이 `trigger` 인 표**까지 세어
#   트리거 수를 부풀렸다(5-A 와 같은 집안 · 훨씬 좁다). ⇒ **첫 `(` 앞까지만** 본다. 정본은 `CREATE` ~ `TRIGGER` 사이 `(` 가 0건이라 값이 안 바뀐다(실측 3).
# ⬛ [낡은 줄 · 고침 8 전] $triggerCount = @($stmtList | Where-Object { $_ -match '(?is)^\s*CREATE\b[\s\S]{0,200}?\bTRIGGER\b' }).Count
$triggerCount = @($stmtList | Where-Object { $_ -match '(?is)^\s*CREATE\b[^(]{0,200}?\bTRIGGER\b' }).Count
$minTables    = 154   # main 실측 2026-11-29 (줄머리 `CREATE TABLE` 154 · distinct 이름 154 · 트리거 3)
if ($tableCount -lt $minTables) { throw "  ❌ 게이트3 실패: 테이블 수 부족($tableCount < $minTables 하한) — DDL 일부 실종 의심. 출시 차단." }
if ($triggerCount -lt 3) { throw "  ❌ 게이트3 실패: 트리거 누락 — 기대 3 ≠ $triggerCount. 출시 차단." }

# ── 게이트 4: 데이터 0 — 개발/실데이터 미혼입 (코드성 시드 표만 허용) ──
# ⬛ [낡은 줄 · 2026-11-29 고침 전 · common_codes 하나만 허용해 2026-06-29 편입된 schema_migrations 시드 1건에 걸렸다]
# ⬛ [낡은 줄 · 2026-11-29 고침 전] $ccInsert    = ([regex]::Matches($sql, '(?im)INSERT\s+INTO\s+`?common_codes')).Count
# ⬛ [낡은 줄 · 2026-11-29 고침 전] if (($insertCount - $ccInsert) -gt 0) { throw "  ❌ 게이트4 실패: common_codes 외 데이터 INSERT … " }
# 🔴 2026-11-29(지시서 `docs/운영기록/20261129작_머지전판_시험PC올리기_작업지시서.md` §4 A) — 허용 표 **목록**으로 바꾼다.
#   목록 밖 INSERT 는 1건이라도 종전처럼 차단(느슨해진 칸 = schema_migrations 1건뿐 · 코드성 시드이고 고객 데이터가 아니다).
# 🔴 고침 1 (2026-11-29 · [3-V] V-3 적발 · 헌법 #18 · #22 직결) — `INSERT INTO` 글자만 보던 탓에
#   `REPLACE INTO employees` · `INSERT IGNORE INTO employees` 로 **실데이터를 실어도 그대로 통과**했다(실측 M5 · M6).
#   ⇒ 데이터를 넣는 문장 꼴(`INSERT`/`REPLACE` + `LOW_PRIORITY`/`DELAYED`/`HIGH_PRIORITY`/`IGNORE` 수식어)을 모두 센다.
# ⬛ [낡은 줄 · 고침 16 전 · 이 자리에 정의가 있었다 — **게이트3·4 루프의 시드 트리거 판정이 쓰도록 위로 옮겼다**(글자 손 0) · 줄 그대로 보존]
# ⬛ $allowInsertTables = @('common_codes', 'schema_migrations')
# ⬛ [낡은 줄 · 고침 3 전] $insertVerb ='(?:INSERT|REPLACE)(?:\s+(?:…))*\s+INTO'  ← `INTO` 를 필수로 요구해 `INSERT \`users\` …` 꼴이 샜다(재-3 · 재-4)
# 🔴 고침 2 (2026-11-29 · [4] 적-3 · 적-5 · 적-6 적발) — 세 자리를 더 막는다.
#   ㉠ **줄머리만 세던 탓에** 한 줄에 둘(`… common_codes …; INSERT INTO users …`)이면 뒤 문장이 안 세어졌다 ⇒ **줄머리 닻을 뺀다**(어디에 있든 센다).
#     이 방향은 **막는 쪽으로 틀린다**(문자열 안 글자까지 세면 차단) — 정본 실측은 그대로 2건이라 거짓 차단 0.
#   ㉡ 블록 주석 끼우기는 `$sqlData`(위 고침 2)로 막힌다. ⬛ [고침 3 에서 `$sqlExec` 문장 가르기로 바뀜]
#   ㉢ `LOAD DATA … INTO TABLE users` 는 INSERT 가 아니라 아예 안 걸렸다 ⇒ 1건이라도 있으면 차단(게이트2 는 손 0 · 이 게이트 안에서 받는다).
# ⬛ [낡은 줄 · 고침 1 전] $insertCount = ([regex]::Matches($sql, '(?im)^\s*INSERT\s+INTO')).Count
# ⬛ [낡은 줄 · 고침 2 전 · 줄머리 닻 `^\s*` 이 있었다] $insertCount = ([regex]::Matches($sqlNoComments, '(?im)^\s*' + $insertVerb)).Count
# ⬛ [낡은 줄 · 고침 3 전 · 글자 셈이었다] $insertCount = ([regex]::Matches($sqlData, '(?i)' + $insertVerb)).Count · $allowInsert = foreach(…)
# 🔴 고침 3 — 위에서 **문장 머리**로 가른 결과($dataTables)를 그대로 쓴다. 허용 표 이름과 **정확히 같은** 것만 허용으로 센다.
$insertCount = @($dataTables).Count
$allowInsert = @($dataTables | Where-Object { $allowInsertTables -contains $_ }).Count
# 🔴 고침 5([3-V] 4차 ㉤ 「대조 셈」 청) — 가르기 **한 해석만 믿으면, 가르기가 틀렸을 때 조용히 0건**이 된다(되돌림이 두 판 내리 난 뿌리).
#   그래서 가르기와 **다른 길**로 한 번 더 센다: 루틴 몸(`CREATE … TRIGGER/PROCEDURE/FUNCTION/EVENT`)이 아닌 문장 가운데
#   `VALUES (` 를 품은 문장 수(문장마다 1 로 셈 — `=VALUES(col)` 꼴에 부풀지 않게)를 세어 **데이터 문장 수보다 많으면 차단**한다.
#   정본 실측 = 둘 다 2 로 같다. 삼킴이 생기면(머리가 데이터 문장이 아닌 덩이 안에 `VALUES (` 가 들어가면) 이 셈이 더 커져 잡힌다.
#   한계(정직히): `INSERT … SET` · `INSERT … SELECT` 꼴은 이 그물에 안 걸린다(`SET` 은 정본에 수백 곳이라 그물로 못 쓴다).
$crossNet = 0
$zShapeOrphan = @()   # 🔴 고침 19 ⓗ — 「값 꼴만 있고 데이터 문장이 0」인 문장 차례(짝 없는 값 꼴)
# ⬛ [낡은 줄 · 고침 18 전 · 차례를 몰라 몫을 쓸 수 없었다 — 줄 그대로 보존]
# ⬛ foreach ($stmtOne in $stmtList) {
for ($zi = 0; $zi -lt $stmtList.Count; $zi++) {
    # 🔴 고침 18 걸음 ⓑ ⒍ — 대조 셈도 **몫마다** 한다(루틴 건너뛰기와 `VALUES (` 셈을 **같은 몫 안**에서).
    #   까닭: 종전은 문장 전체를 보아 「조건부 속 루틴 머리」 하나로 **밖의 `VALUES (` 까지 그물에서 빠졌다** ⇒ 2겹도 함께 꺼졌다.
    # ⬛ [낡은 줄 · 고침 19 전 · **두 몫만** 돌았고 `Plain`(종전 글자)을 안 보았다([3-V] P0-S) — 줄 그대로 보존]
    # ⬛ foreach ($zShare in @($zRealList[$zi], $zCondList[$zi])) {
    # 🔴 고침 19 ⓖ·ⓗ — 몫 집합은 `Get-ZJudgeShares`(= 데이터 그물과 **같은 한 벌** · `Plain` 포함)이고
    #   셈은 **문장마다 한 번**이다(아래 `$zShapeHere`). 두 자리에 따로 적지 않는다.
    $zShapeHere = $false
    foreach ($zShare in (Get-ZJudgeShares $zi)) {
    # 🔴 루틴(트리거·프로시저·함수·이벤트) 몸은 그물에서 뺀다 — 몸 안 `INSERT … VALUES` 는 **import 때 돌지 않는다**(데이터 0).
    #   머리만 보면 `DELIMITER $$` 가 앞에 붙은 꼴을 놓쳐 **적법한 프로시저를 거짓 차단**했다(변이 묶음 K02 가 잡아낸 자리) ⇒ 문장 **안에 있으면** 뺀다.
    # 🔴 고침 18 걸음 ⓐ · 칸 ③ — 여기가 **갈라진 셋째 벌**이었다: 같은 「면제」인데 `EVENT` 가 **있었다**(`:542` 에는 없다).
    #   고침 16 B3 가 `EVENT` 를 뺄 때 한쪽만 고쳤고, 그 판이 `:803` 에 스스로 적은 「두 벌로 적지 않는다」를 같은 판에서 어겼다.
    #   ⇒ `$routineDef`(= `$routineWordsExempt` 조립) **하나**를 쓴다. 🔴 **이 줄에서 `EVENT` 가 빠지는 것**이 칸 ③ 의 실체다
    #     — 조건부 속 `CREATE EVENT` 로 대조 셈 눈을 끄는 꼴이 막힌다(묶음 ③ 축 칸이 되돌림으로 받친다).
    # ⬛ [낡은 줄 · 고침 18 전 · 면제 목록을 **여기에 또** 적고 `EVENT` 를 넣어 `$routineDef` 와 갈라졌다 — 줄 그대로 보존]
    # ⬛ if ($stmtOne -match '(?is)\bCREATE\b[\s\S]{0,300}?\b(TRIGGER|PROCEDURE|FUNCTION|EVENT)\b') { continue }
    # ⬛ [낡은 줄 · 고침 18 전] if ($stmtOne -match '(?i)\bVALUES\s*\(') { $crossNet++ }
    if ($zShare -match $routineDef) { continue }
    # ⬛ [낡은 줄 · 고침 19 전 · **몫마다** 올려 한 문장이 두 번 세졌다 — 쪼갠 **허용 표** 데이터 문장이
    #    `$crossNet` 2 ↔ `$insertCount` 1 로 **거짓 차단**된 뿌리다([3-V] P1-S `S7`) · 줄 그대로 보존]
    # ⬛ if ($zShare -match '(?i)\bVALUES\s*\(') { $crossNet++ }
    if ($zShare -match '(?i)\bVALUES\s*\(') { $zShapeHere = $true }
    }
    # 🔴 고침 19 ⓗ — 문장마다 **한 번만** 센다(= 바닥 판 `32467940` 의 셈 단위 그대로 · 합계 비교의 뜻이 그 단위다).
    if ($zShapeHere) { $crossNet++ }
    # 🔴 고침 19 ⓗ — **짝 맞추기**: 값 꼴은 있는데 이 문장에서 데이터 문장이 **하나도 안 세졌다** = 가름이 동사를 삼켰다.
    #   🔴 합계가 아니라 **문장마다** 닫히므로 다른 문장의 빚(허용 표 `SET`·`SELECT` 한 줄)으로 **메울 수 없다**.
    if ($zShapeHere -and (-not $zDataSeen.ContainsKey($zi))) { $zShapeOrphan += $zi }
}
if ($crossNet -gt $insertCount) { throw "  ❌ 게이트4 실패: 대조 셈 어긋남(값 꼴 품은 문장 $crossNet > 데이터 문장 $insertCount) — 문장 가름이 무엇을 삼켰다. 출시 차단." }
if (($insertCount - $allowInsert) -gt 0) {
    # 🔴 고침 12 #5 ([4] 독립실측 ⒞ B56 · P3) — 사유 글이 `표: common_codes` 로 나와 **허용 표와 구별이 안 됐다**
    #   (백틱 이름 **끝 공백**은 로그에서 안 보인다 ⇒ 사람이 「허용 표인데 왜 막혔지」로 읽는다).
    #   ⇒ 이름을 대괄호로 싸 공백이 **눈에 보이게** 하고, 「허용 밖」임을 글에 적는다. **판정 로직 손 0 · 글만 조인다.**
    # ⬛ [낡은 줄 · 고침 12 전] $badTables = (@($dataTables | Where-Object { $allowInsertTables -notcontains $_ }) | Sort-Object -Unique) -join ' · '
    # ⬛ [낡은 줄 · 고침 12 전] throw "  ❌ 게이트4 실패: 허용 표($($allowInsertTables -join ' · ')) 외 데이터 문장 $($insertCount - $allowInsert) 건 혼입(표: $badTables · 실데이터 의심). 출시 차단."
    $badTables = (@($dataTables | Where-Object { $allowInsertTables -notcontains $_ } | ForEach-Object { '[' + $_ + ']' }) | Sort-Object -Unique) -join ' · '
    throw "  ❌ 게이트4 실패: 허용 표($($allowInsertTables -join ' · ')) 외 데이터 문장 $($insertCount - $allowInsert) 건 혼입(허용 밖 표: $badTables · 실데이터 의심). 출시 차단."
}
# 🔴 고침 19 걸음 ⓗ (2026-11-30 · [3-V] P1-T 「대조 셈이 빚을 살 수 있는 셈이다」 · 지시서 §2 ⓗ)
#   위 `$crossNet -gt $insertCount` 는 **합계 비교**라 허용 표의 적법한 한 줄로 **빚을 사면 상쇄**된다.
#   ⇒ **문장 단위 짝 맞추기**를 더한다(더하기만 · 위 두 검사 글자 손 0 · 자리는 둘 **뒤** — 종전 사유 글이 안 바뀐다).
#   🔴 왜 뒤인가: 앞에 두면 종전에 「대조 셈 어긋남」·「허용 밖 표」로 막던 꼴의 **사유 글이 바뀐다**(묶음 `Y11` 이 그 칸이다).
#     사유가 바뀌면 그 칸은 **그 검사를 더 이상 안 재는 것**이므로(묶음 고침 12 `G`·`R` 의 까닭) 뒤에 둔다.
# ⬛ [바로 아래 한 줄은 **낡은 글**이다 · 고침 19 CTO 조건 ① 전 · 🔴 **글자 하나 안 고치고 그대로 둔다**(원칙 #1) — 정본은 그 아래 고친 글]
#   🔴 새로 막는 것: 값 꼴은 있는데 **어느 몫에서도 데이터 문장으로 안 세진** 문장 — 빚으로 못 메운다(묶음 `P56` 가 받친다).
#   🔴 고침 19 CTO 조건 ① 고친 글([4] §5 새-ㄷ · 2026-12-01) — 위 줄의 `P56` 은 **존재하지 않는 칸**이었다(묶음 `P` 계열 최고가 `P54`).
#     🔴 실제로 받치는 칸은 **`X08`**(허용 표 빚 1 + `CREATE EVENT` 몸 값 꼴 = 짝 없는 값 꼴)이다.
#     받침: [4] 가 되돌림 `hb`(이 짝 맞추기를 되돌림)로 **`X08` 하나를 빨갛게** 해 확인했다.
#     🔴 그리고 고침 19 CTO 조건 ④ 로 칸이 둘 늘었다 — 이 검사가 **비(非)데이터 문장**에서 서는 자리를 `X10`·`X11` 이 받친다
#       (`CREATE TABLE … AS SELECT FROM (VALUES …)` · `CREATE VIEW … AS SELECT FROM (VALUES …)` · 🔴 **바닥·고침18 은 PASS 였다**).
#     ⇒ 고쳐 읽을 글 = 「묶음 **`X08`·`X10`·`X11`** 이 받친다」. 🔴 코드 손 0 — 글만이다.
if (@($zShapeOrphan).Count -gt 0) {
    # 🔴 사유 글에 **백틱을 쓰지 않는다** — 겹따옴표 글 안에서 백틱은 PowerShell 의 벗김 문자라 글자가 먹힌다.
    throw "  ❌ 게이트4 실패: 짝 없는 값 꼴 $(@($zShapeOrphan).Count) 건(문장 차례 $(($zShapeOrphan | Select-Object -First 5) -join ' · ')) — 값 꼴(VALUES 뒤 여는 괄호)은 있는데 그 문장에서 데이터 문장이 하나도 안 세졌다(문장 가름이 동사를 삼켰다 · 다른 문장의 빚으로 못 메운다). 출시 차단."
}
# ⬛ [낡은 줄 · 고침 3 전 · `$sqlData` 가 `/*! … */` 를 걷어내 `/*!40000 LOAD DATA … */` 가 샜다] $loadDataCount = ([regex]::Matches($sqlData, '(?i)LOAD\s+DATA')).Count
# 🔴 고침 3 — `$loadDataCount` 는 위 문장 가르기에서 **문장 머리**로 센다(조건부 실행 구문 속까지 본다).
if ($loadDataCount -gt 0) { throw "  ❌ 게이트4 실패: LOAD DATA · LOAD XML 문장 $loadDataCount 건 — 파일에서 데이터를 싣는 길(실데이터 의심). 출시 차단." }
# 🔴 남는 구멍 (고침 1 로도 안 막힌다 · [3-V] V-4 · 베타 전 자리로 올림)
#   허용 표(`common_codes`)의 INSERT **문장 안에** 고객 행을 이어 붙이면 이 게이트는 통과한다 — 문장 수만 세고 **행 내용은 안 본다**.
#   `common_codes` 에는 `tenant_id` 컬럼이 있어 `schema_migrations`(그 컬럼 자체가 없음)보다 위험한 바구니다.
#   막는 길 = 행 수 상한 + `tenant_id` 가 전부 NULL 인지 검사. 범위 밖(별건)으로 두고 대장에 올린다.

Copy-Item $dbDumpSrc $dbDumpDst -Force
$size = (Get-Item $dbDumpDst).Length
# ⬛ [낡은 줄 · 고침 9 전 · CTO 판정 L2 — 코드가 스스로 「데이터0」 을 찍으면 문서에서 금지한 **과장된 합격 문구**가 그 로그로 인용된다]
# ⬛ Write-Host "  ✅ DB 빈 스키마 게이트 4/4 통과 — 구조보존(테이블 $tableCount·트리거 $triggerCount), 데이터0, 백도어0 (… KB)"
# 🔴 고침 9(CTO L2) — 이 게이트가 **실제로 잰 것만** 적는다. 「데이터0」 은 이 게이트가 보증할 수 없다
#   (허용 표 INSERT 의 **행 안 내용**을 안 보고, 루틴 몸 안 문장도 안 센다 · 대장 W-X-18).
# ⬛ [낡은 줄 · 고침 11 전 · [3-V] ④ — 「백도어 0」 은 과장이다(게이트1 이 세는 것은 **알려진 글자 4꼴**뿐) · 「재지 않는 것」 에 ⓒ ⓓ 가 빠졌다]
# 🔴 고침 11 — **보안상무가 써 준 문장을 그대로** 넣는다.
Write-Host ("  ✅ DB 빈 스키마 게이트 4/4 통과 — 표 {0}(하한 {1}) · 트리거 {2} · 허용 표 밖 데이터 문장 0 · LOAD DATA·XML 0 · 알려진 시험계정 글자 4꼴 0 ({3} KB)" -f $tableCount, $minTables, $triggerCount, [Math]::Round($size/1KB, 0)) -ForegroundColor Green
Write-Host "     (이 게이트가 재지 않는 것: 허용 표 행 안 내용 · 루틴 몸 안 문장 · 표 수가 같은 채 다른 표로 바뀜 · 하한 숫자를 낮춘 코드 사본 · 실출하 워크플로 경로 — 대장 W-X-17 · W-X-18 · W-X-19)" -ForegroundColor DarkGray

# ─── 5. Inno Setup 컴파일 ────────────────────────
Write-Host ""
Write-Host "[5/5] Inno Setup 컴파일..." -ForegroundColor Yellow

if (-not (Test-Path $OutputDir)) {
    New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
}

# ── 버전 정합 게이트 (2026-07-16, 작1 W4-0 — 검증팀 F-1·F-2 적발) ────────────────
#   왜 필요한가: 종전엔 "인스톨러 버전(EXE 이름·AppVersion)"과 "어셈블리 버전(프로그램이 실제로
#   자기를 뭐라고 말하는지)"이 각각 따로 정해졌다. 그래서 EXE 이름은 1.2.33 인데 그 안의 dll 은
#   1.0.0 인 채로 출하됐고, 본사 메타핑·/health·업데이트 판정이 전부 거짓을 말했다.
#   주석으로 "같아야 한다"고 적는 건 사람의 약속이라 언젠가 갈라진다 — 코드가 막는다.
#   구워진 산출물을 실제로 열어보고 다르면 여기서 세운다(헌법 #19 "그냥 되어야 한다").
Write-Host ""
Write-Host "  → 버전 정합 게이트 (산출물 실측)..." -ForegroundColor Yellow
$expectedVer = "$Version.0"   # AssemblyVersion 은 Directory.Build.props 에서 x.y.z.0 으로 스탬핑된다
$versionTargets = @(
    @{ Name = "API";      Path = "$BundleDir/api/HitPan.API.dll" },
    @{ Name = "Watchdog"; Path = "$BundleDir/watchdog/HitPan.Watchdog.dll" }
)
foreach ($t in $versionTargets) {
    if (-not (Test-Path $t.Path)) {
        # 봉합 (2026-07-16, 검증팀 재검증 Q2 적발): 종전엔 조용히 continue 했다.
        #   그런데 -SkipErpBuild 로 돌리면 옛 산출물이 그대로 재사용되는데, 그게 바로 이 게이트가
        #   잡아야 할 상황이다. 산출물이 없으면 "검사했다"가 아니라 "검사 못 했다"이므로 경고로 올린다.
        Write-Warning "$($t.Name): 산출물이 없어 버전 정합을 검사하지 못했습니다 — $($t.Path)`n" +
                      "  (-SkipErpBuild/-SkipWatchdog 로 돌렸다면, 담기는 파일이 v$Version 이 맞는지 직접 확인하세요.)"
        continue
    }
    $actual = (Get-Item $t.Path).VersionInfo.FileVersion
    if ($actual -ne $expectedVer) {
        Write-Error @"
버전 정합 게이트 실패 — $($t.Name) 어셈블리가 요청한 버전과 다릅니다.
  요청(-Version):  $Version  (기대 FileVersion: $expectedVer)
  실제 산출물:     $actual
  파일:            $($t.Path)

원인 후보: publish 단계에 -p:HitPanVersion=`$Version 주입이 빠졌거나, 옛 산출물이 남아 있습니다.
이대로 출하하면 EXE 이름은 $Version 인데 프로그램은 자기를 $actual 이라 말해,
본사 모니터링·자동 업데이트 판정이 전부 어긋납니다(무한 재적용 위험). 출하를 차단합니다.
"@
        exit 1
    }
    Write-Host "    ✅ $($t.Name): $actual" -ForegroundColor Green
}

$outputName = "HitPan-ERP-Setup-$Version"
$bundleAbsPath = (Resolve-Path $BundleDir).Path
$outputAbsPath = (Resolve-Path $OutputDir).Path

$isccArgs = @(
    "installer/HitPan-Universal.iss",
    "/DAppVersion=$Version",
    "/DBackofficeApi=$BackofficeApi",
    "/DOutputName=$outputName",
    "/DOutputDir=`"$outputAbsPath`"",
    "/DBundleDir=`"$bundleAbsPath`"",
    "/Q"
)

Write-Host "  → ISCC.exe 호출..."
& $isccPath $isccArgs

if ($LASTEXITCODE -ne 0) {
    Write-Error "Inno Setup 컴파일 실패."
    exit 1
}

$outputExe = Join-Path $outputAbsPath "$outputName.exe"
if (-not (Test-Path $outputExe)) {
    Write-Error "출력 EXE 존재하지 않음: $outputExe"
    exit 1
}

$exeSize = [Math]::Round((Get-Item $outputExe).Length / 1MB, 1)
$elapsed = ((Get-Date) - $startTime).TotalSeconds

Write-Host ""
Write-Host "============================================" -ForegroundColor Green
Write-Host "  ✅ 빌드 완료 ($($elapsed.ToString('F1'))초)" -ForegroundColor Green
Write-Host "============================================" -ForegroundColor Green
Write-Host ""
Write-Host "  EXE:        $outputExe"
Write-Host "  크기:       $exeSize MB"
Write-Host "  Version:    $Version"
Write-Host "  Type:       범용 (모든 고객 사용 가능)"
Write-Host ""
Write-Host "  ⚠ 다음 단계:"
Write-Host "  1. 클린 PC에서 EXE 시험"
Write-Host "  2. 시리얼 입력 → 자동 설정 확인"
Write-Host "  3. CI/CD = GitHub Releases 업로드"
Write-Host ""
Write-Host "  ⚠ EXE를 Git에 커밋하지 마세요"
Write-Host ""
