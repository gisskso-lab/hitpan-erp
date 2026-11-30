<#
  출하 DDL 게이트 — 변이 묶음 대조 장치 (2026-11-29 신설)

  왜 있나 ([3-V] 보안상무 4차 청 · 결재 기록 §334):
    PR #1067 에서 고침 3 과 고침 4 **두 판 내리** 「앞 판에서 막던 변이가 다시 열리는」 되돌림이 났다.
    고치는 사람 문제가 아니라 **고칠 때마다 전건을 다시 재는 틀이 없어서**다. 그 틀이 이 파일이다.

  무엇을 하나:
    build-installer-universal.ps1 의 게이트 1 ~ 4 블록을 **글자 그대로 떼어** 변이 DDL 사본에 돌린다(게이트 글을 베끼지 않는다).
    변이마다 기대(PASS = 통과해야 함 / BLOCK = 차단해야 함)를 적어 두고, 하나라도 어긋나면 **끝 코드 1** 로 끝낸다.

  🔴 고침 12 (2026-11-30 · [4-X] HQA ③ + [4] 독립실측 ⒞) — 묶음 자체의 구멍 3개를 닫았다. 사례마다 칸이 셋 늘었다:
    · `G` = **기대 게이트 번호**. 종전 `Invoke-Gate` 는 「게이트」 글자만 보아 **BLOCK 기대 전건이 「아무 게이트나 막으면 초록」** 이었다.
      그래서 고침이 어떤 검사를 지워도 다른 게이트가 대신 막으면 **초록을 유지한 채 커버리지만 사라졌다**(B44 가 그 실례였다).
    · `R` = **기대 사유 낱말**. 번호가 같아도 사유가 다르면 그 벡터는 안 돈 것이다.
    · `M` · `D` = **변이 적용 대조**. [4] 가 「변이 미적용 초록」을 4/4 로 재현했다:
      ⒜ 변형이 아무것도 안 해도 PASS 기대는 전부 초록 ⒝ `B55` 백틱을 빼도 다른 길로 막혀 초록
      ⒞ `B44` 를 민 데이터 문장으로 바꿔도 **사유 글자까지 같아** 초록 ⒟ `B06` 에서 감추기를 빼도 초록.
      ⇒ 돌리기 전에 ① 글이 정본과 **다른지**(정본 사례는 같은지) ② **표지 글자 `M`** 이 변이 본문에 있는지
         ③ 지우기·감추기가 **요청한 줄 수(`D`)만큼** 실제로 일어났는지 ④ 덧붙인 꼬리가 본문에 있는지 를 센다.
      하나라도 아니면 **게이트를 돌리지 않고 「어긋남」**(돌려서 초록을 받는 것이 바로 사고였다).

  🔴 고침 13 (2026-11-30 · [4] 짧은 재확인 §3·§5 · [3-V] §4-2 · §6 조건 ②) — 묶음 자체에 남은 구멍 2개를 닫았다:
    · **새 축에 칸을 더했다** — [3-V] 가 「고침 12 가 새로 연 축(동적 SQL · 공백 상한 · `SCHEMA` · 백틱 이름)에 **칸이 0개**라
      §2 의 되돌림 5꼴은 묶음이 **전건 초록이어도 안 잡힌다**」고 적었다. 그 축을 `B70`~`B83` · `P30`~`P35` · `K07` 로 세웠다.
    · **`M` 이 비면 세운다** — [4] 가 「E6: `M` 만 비우면 변이 미적용 대조가 그대로 초록이 된다」를 재현했다(남는 구멍).
      🔴 **`M` 은 그 사례의 「벡터 글자」로 적는다.** 빈 `M` 이 허용되는 칸은 `P01`(정본 그대로) **하나뿐**이고, 그 밖에 비면 돌리지 않고 「어긋남」이다.
      지우기 사례(`B01`·`B02`·`B03`)의 `M` 은 **지운 뒤에도 남아 있어야 하는 글자**로 적어 **과다 삭제까지 함께 잡는다**(`D` 는 그대로 지운 줄 수를 센다).

  쓰는 법 (레포 뿌리에서 · 인자 0 · DB·네트워크 안 씀 · 쓰는 파일 0):
    powershell -NoProfile -ExecutionPolicy Bypass -File installer/tools/ddl-gate-battery.ps1

  고칠 때 규칙:
    게이트 로직을 건드렸으면 이 묶음을 돌려 **전건 기대대로**를 확인하고, 새로 막은 꼴·새로 찾은 꼴을 여기 한 줄로 더한다.
  🔴 고침 15 (2026-11-30 · [4] 재확인 반려 · [3-V] 반려 · PM 직접대조 · 지시서 §3·§4) — 묶음 자체에 남은 구멍 3개를 닫았다:
    · **되돌림이 난 축에 칸을 세웠다** — PM 이 직접 재현한 5벡터(`N5`·`N5b`·`N5c`·`N6`·`N7`)는 **묶음 120칸 전건 초록에서도 안 잡혔다.**
      그 축에 칸이 **0개**였기 때문이다(고침 12·13·14 가 **세 판 내리** 같은 까닭으로 샜다). `B93`~`B108` · `P40`~`P46` 으로 세웠다.
    · 🔴 **깃발 「뒤 겹」에 칸을 세웠다(칸 H · 2부)** — [3-V]·PM 실측: 미종료 백틱의 뒤 겹을 내려도 묶음이 **0/120 그대로**였다
      (= 뒤 겹에 잡는 칸이 0개 · 고침 14 의 「두 겹으로 닫았다」는 **글 ↔ 실측 어긋남**). 2부는 **앞 겹을 끈 게이트 사본**을 만들어
      뒤 겹이 실제로 막는지 센다 — 깃발 **5종 전부**(미종료 블록 주석 · 미종료 문자열 · 열린 덩이 BEGIN 짝 · 미종료 백틱 · 읽을 수 없는 조건부 구문).
    · 🔴 **표지를 ⬛ 주석으로 채울 수 없게 좁혔다(`$needCode`)** — 이 저장소에서 **세 번** 난 사고다
      (`universal.ps1` 고침 6 · 갈래 ① `Write-GateVerdict` · [4] 신-E). `$need` 는 블록 **전체**에서 글자를 찾으므로
      `# ⬛ [낡은 줄] …sqlCondUnreadable…` 주석 한 줄로도 채워진다 ⇒ `$needCode` 는 **줄머리 `#` 인 줄을 걷어낸 몸**에서만 찾는다.

  🔴 인자(고침 15 · 되돌림 대조·칸별 재기를 빨리 돌리려고 더했다 · 기본값은 종전과 똑같다):
    -Only <정규식>   이름이 맞는 칸만 돌린다. 🔴 이때는 합격 표지를 `OK~` 로 찍는다 — 판정 grep(`'\]\s+OK\s'`)에
                     **부분 실행이 섞여 들어가지 못하게** 하려는 것이다(끝 줄도 「부분 실행」으로 찍는다).
#>
param([string]$Only = '')
$ErrorActionPreference = 'Stop'
$repoRoot  = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$gateFile  = Join-Path $repoRoot 'installer\build-installer-universal.ps1'
$ddlFile   = Join-Path $repoRoot 'installer\hitpan_db_clean.sql'
if (-not (Test-Path $gateFile)) { throw "빌드 스크립트 없음: $gateFile" }
if (-not (Test-Path $ddlFile))  { throw "출하 DDL 없음: $ddlFile" }

# ── 게이트 블록 떼어내기 (실제 글 그대로) ──
$srcLines = Get-Content $gateFile -Encoding UTF8
$fromLine = ($srcLines | Select-String -SimpleMatch '$backdoorHits = ([regex]' | Select-Object -First 1).LineNumber
$toLine   = ($srcLines | Select-String -SimpleMatch 'Copy-Item $dbDumpSrc'     | Select-Object -First 1).LineNumber
if (-not $fromLine -or -not $toLine) { throw '게이트 블록 닻을 못 찾았다(스크립트가 바뀌었나).' }
$gateBlock = ($srcLines[($fromLine - 1)..($toLine - 2)]) -join "`n"
# 🔴 닻 점검 ([3-V] 5차 5-C) — 닻을 **못 찾으면** 크게 터져 좋지만, **잘못 찾으면 조용히** 짧은 블록을 돌려 거짓 초록이 된다
#   (⬛ 주석이 닻 위에 생기면 `SimpleMatch` 첫 줄이 옮겨갈 수 있다). 그래서 떼어낸 블록이 게이트 4단을 **다 품었는지** 확인한다.
#   표지는 **블록 안 코드**에 있는 글자여야 한다(머리 주석 「── 게이트 1: …」 은 닻보다 위라 블록에 안 들어온다 — 첫 판에서 이 점으로 걸렸다).
# 🔴 고침 9(CTO 판정 L5) — 표지에 **마지막 두 throw**(대조 셈 · LOAD DATA·XML)까지 넣는다(종전 7개는 그 둘을 안 품어, 블록이 중간에서 잘려도 조용히 지났다).
# 🔴 고침 12 — 표지 3개를 **더한다**(더하기만 · 지우기 0): 게이트2 가 쓰는 문장 목록 · 미종료 블록 주석 깃발 · 게이트4 사유 글의 「허용 밖」.
$need = @('게이트1 실패', '게이트2 실패', '게이트3 실패', '게이트4 실패', 'Get-SqlStatementList', 'allowInsertTables', 'minTables',
          '대조 셈 어긋남', 'LOAD DATA · LOAD XML', 'sqlUnterminated', 'NO_BACKSLASH_ESCAPES',
          'sqlUnterminatedComment', '미종료 블록 주석', '허용 밖 표',
          # 🔴 고침 14 — 표지 2개를 **더한다**(더하기만 · 지우기 0): 네 번째 깃발(미종료 백틱) · MariaDB 전용 실행 구문 판정 자리.
          #   이 둘이 블록에서 빠지면 묶음이 **조용히 짧은 블록**을 돌려 새 축 13칸이 거짓 초록이 된다.
          'sqlUnterminatedBacktick', '미종료 백틱', '$bangAt')
$miss = @($need | Where-Object { $gateBlock -notmatch [regex]::Escape($_) })
if ($miss.Count -gt 0) { throw ("떼어낸 게이트 블록이 온전하지 않다(빠진 표지: {0}) — 닻이 옮겨갔는지 확인하라." -f ($miss -join ' · ')) }
# 🔴 고침 15 (지시서 §4-4 · [4] 신-E · 갈래 ① 고침 ①-1 · `universal.ps1` 고침 6 — **같은 집안 네 번째**)
#   위 `$need` 는 블록 **전체**에서 글자를 찾는다. 이 저장소는 낡은 줄을 지우지 않고 `# ⬛ [낡은 줄 …] <그 줄 그대로>` 로 **보존**하는 관습이 있어,
#   고침이 실제 코드를 지워도 **⬛ 주석 한 줄이 표지를 대신 채워** 묶음이 조용히 초록을 유지할 수 있다(그 우회로로 세 번 샜다).
#   ⇒ `$needCode` 는 **줄머리가 `#` 인 줄을 걷어낸 몸**에서만 찾는다. 고침 15 가 더한 가드는 전부 여기로 받는다.
#   한계(정직히): 코드 줄 **뒤에 붙은** 주석(`$x = 1   # …표지…`)은 아직 걷지 못한다 — 가름 장치 코드 자체가 `#` 글자를 쓰므로
#     첫 `#` 에서 자르면 코드가 깨진다. 이 저장소의 ⬛ 관습은 **줄머리 주석**이라 그 우회로는 닫혔다(대장 별건으로 남긴다).
$gateCode = (($gateBlock -split "`n") | Where-Object { $_ -notmatch '^\s*#' }) -join "`n"
$needCode = @(
    # 칸 E — 줄끝 한 번 정규화 · DELIMITER 걷기가 `\r` 을 넘음
    '$sql = ($sql -replace', '[ \t\r]*DELIMITER',
    # 칸 B·C — 다섯 번째 깃발 · 중첩 블록주석 · 판번호 견주기
    # ⬛ [낡은 표지 · 고침 16 전 · 그 글이 코드에서 `$condProbe` 로 바뀌었다(A6·A7 거짓차단 좁히기) — 줄 그대로 보존]
    # ⬛ '$script:sqlCondUnreadable', '$condInside.Contains', '$condDigits -gt 6', '$script:sqlServerVerId',
    '$script:sqlCondUnreadable', '$condProbe', '$condDigits -gt 6', '$script:sqlServerVerId',
    # 칸 D — 데이터 문장 머리 닻 걷기 · USE 머리 닻 걷기
    '$dataVerbAny', '$verbUsed', '\bUSE\b(?!',
    # 칸 F — 루틴 흐름 자리 닻 + 머리 이름으로 뺀 낱말 금지(CALL 포함)
    # ⬛ [낡은 표지 · 고침 16 전 · 둘째 겹이 **낱말 금지**였다(`$dynHeadOk`) — 적법 DDL 5꼴을 거짓 차단해 버렸다 · 줄 그대로 보존]
    # ⬛ '\bLOOP\b', '\bELSEIF\b', 'PREPARE|EXECUTE|CALL', '$dynHeadOk',
    '\bLOOP\b', '\bELSEIF\b', '$dynPosAnchor', '$dynStmtShape', '$callOutside',
    # 칸 G — SQL_MODE 의 /*M! 눈먼 자리 + ANSI_QUOTES
    '/\*[Mm]?!\d*', 'ANSI_QUOTES',
    # 🔴 고침 16 — 이 판이 세운 가드 다섯. ⬛ 주석으로는 채워지지 않는다(줄머리 `#` 을 걷은 몸에서만 찾는다).
    #   B1·B2 삼킴 막기 · B3 EVENT 면제 빼기 · B4 시드 트리거 몸 보기 · B5 모드 검사 몸 · A8 권한 문장 빼기
    '$bufHead -notmatch', '(?:TRIGGER|PROCEDURE|FUNCTION)\b', '$seedTrgHead', '$sqlModeBody', '$grantHead',
    # 🔴 고침 17 — 안 닿는 판 번호를 **덩이 판단까지** 나르는 끈. ⬛ 주석으로는 채워지지 않는다.
    #   이 표지가 빠지면 `Z01`(본표 W-X-40)이 다시 샌다 — 서버는 실행하고 게이트는 안 보는 꼴이다.
    '$condFutureHere',
    # 🔴 고침 18 (지시서 §5 ⒊) — 이 판이 세운 가드 표지를 **더한다**(더하기만 · 지우기 0). ⬛ 주석으로는 채워지지 않는다.
    #   빠지면 묶음이 **조용히 짧은·낡은 블록**을 돌려 고침 18 의 새 칸 14개가 전부 거짓 초록이 된다.
    #   ① 몫 가름(표지 문자 · 두 몫 목록) · ② 선언 표와 대기줄 · ③ 면제 낱말 단일 진실원 · ⒎ 자가 방어 깃발.
    '$zMarkOpen', '$zRealList', '$zCondList', '$zRoutineBody', '$zQueue',
    '$routineWordsStruct', '$routineWordsExempt', '$script:sqlMarkerInInput',
    # 🔴 고침 19 (지시서 §2 ⓖ·ⓗ) — 이 판이 세운 가드 표지를 **더한다**(더하기만 · 지우기 0). ⬛ 주석으로는 채워지지 않는다.
    #   빠지면 묶음이 **조용히 낡은 블록**을 돌려 새 칸 `X01`~`X09` 가 전부 거짓 초록이 된다.
    #   ① `Plain` 을 세 번째 몫으로 세우는 단일 진실원 ② 문장마다 「데이터 문장으로 세졌나」 ③ 짝 맞추기(빚 못 메움)
    'Get-ZJudgeShares', '$zDataSeen', '$zShapeOrphan', '$zShapeHere'
)
$missCode = @($needCode | Where-Object { -not $gateCode.Contains($_) })
if ($missCode.Count -gt 0) { throw ("떼어낸 게이트 블록의 **코드 줄**에 가드가 없다(빠진 표지: {0}) — ⬛ 주석으로는 채워지지 않는다. 고침이 지워졌는지 확인하라." -f ($missCode -join ' · ')) }
if (($gateBlock -split "`n").Count -lt 80) { throw ("떼어낸 게이트 블록이 너무 짧다({0} 줄) — 닻이 옮겨갔을 가능성이 크다." -f ($gateBlock -split "`n").Count) }
# 🔴 고침 9(CTO L5) — 닻이 **여러 번** 나오면 `SimpleMatch` 첫 줄이 어느 것인지 사람이 모른다 ⇒ 중복이면 세운다.
$fromCnt = @($srcLines | Select-String -SimpleMatch '$backdoorHits = ([regex]').Count
$toCnt   = @($srcLines | Select-String -SimpleMatch 'Copy-Item $dbDumpSrc').Count
if ($fromCnt -ne 1 -or $toCnt -ne 1) { throw ("닻이 하나가 아니다(시작 {0}곳 · 끝 {1}곳) — 어느 블록을 떼었는지 믿을 수 없다." -f $fromCnt, $toCnt) }
$baseSql   = Get-Content $ddlFile -Raw -Encoding UTF8

function Invoke-Gate {
    # 🔴 고침 15 칸 H — `-GateText` 를 더했다(기본값이면 종전과 **똑같이** 떼어낸 블록을 돌린다 · 더하기만).
    #   2부가 「앞 겹을 끈 게이트 사본」을 넘겨 **뒤 겹이 실제로 막는지** 재는 데 쓴다.
    param([string]$Body, [string]$GateText = '')
    $sql = $Body                     # 게이트 블록이 읽는 이름
    # ⬛ [낡은 줄 · 고침 15 전 · 늘 떼어낸 블록만 돌렸다 — 줄 그대로 보존]
    # ⬛     try { Invoke-Expression $gateBlock; return @{ Pass = $true; Msg = ''; Device = $false } }
    $runBlock = if ($GateText -ne '') { $GateText } else { $gateBlock }
    try { Invoke-Expression $runBlock; return @{ Pass = $true; Msg = ''; Device = $false } }
    catch {
        $m = ($_.Exception.Message -replace '\s+', ' ')
        # 🔴 고침 9(CTO 판정 L4) — **아무 예외나** BLOCK 으로 세면, 게이트 글이 깨져 던지는 오류까지 「차단 45칸 전부 초록」 이 된다(공짜 초록).
        #   ⇒ 우리 게이트가 던진 글(「게이트」 가 든 문장)만 BLOCK 으로 세고, 그 밖 예외는 **장치 오류**로 따로 세어 묶음을 빨갛게 만든다.
        if ($m -notmatch '게이트') { return @{ Pass = $false; Msg = $m; Device = $true } }
        return @{ Pass = $false; Msg = $m; Device = $false }
    }
}
# 🔴 고침 12 — 변형 장치가 **무엇을 했는지 적는다**(꼬리 글자 · 지운·감춘 줄 수). 아래 돌리기가 이 값으로 변이 적용을 센다.
$script:lastTail    = ''
$script:lastTouched = 0
function Add-Tail {
    param([string]$Body, [string]$Tail)
    $script:lastTail = $Tail
    return $Body + "`n" + $Tail + "`n"
}
function Remove-MatchedLine {
    param([string]$Body, [string]$Pattern, [int]$HowMany = 1)
    $acc = New-Object System.Text.StringBuilder; $hit = 0
    foreach ($ln in ($Body -split "`n")) {
        if ($hit -lt $HowMany -and $ln -match $Pattern) { $hit++; continue }
        [void]$acc.AppendLine($ln)
    }
    # 🔴 고침 12(지시서 §4-3) — 지운 줄 수가 요청 수와 **다르면 세운다**. 종전엔 0줄만 지워도 조용히 지나 「변이 없는 초록」이 됐다.
    if ($hit -ne $HowMany) { throw ("장치 어긋남: Remove-MatchedLine 가 요청 {0}줄 중 {1}줄만 지웠다(닻: {2})." -f $HowMany, $hit, $Pattern) }
    $script:lastTouched += $hit
    return $acc.ToString()
}
function Hide-CreateTableInBlockComment {
    param([string]$Body, [int]$HowMany = 2)
    $acc = New-Object System.Text.StringBuilder; $hit = 0
    foreach ($ln in ($Body -split "`n")) {
        if ($hit -lt $HowMany -and $ln -match '^CREATE TABLE') {
            $hit++
            [void]$acc.AppendLine('/* ' + $ln)
            [void]$acc.AppendLine('*/')
            continue
        }
        [void]$acc.AppendLine($ln)
    }
    # 🔴 고침 12(지시서 §4-3) — 감춘 줄 수가 요청 수와 다르면 세운다.
    if ($hit -ne $HowMany) { throw ("장치 어긋남: Hide-CreateTableInBlockComment 가 요청 {0}줄 중 {1}줄만 감췄다." -f $HowMany, $hit) }
    $script:lastTouched += $hit
    return $acc.ToString()
}

# 🔴 고침 15 칸 E — **줄끝만 바꾼 사본**을 만든다(같은 글자 · 줄끝만 CRLF ⇒ **같은 판정이어야 한다**).
#   왜 장치가 필요한가: 묶음이 덧붙이는 꼬리는 늘 LF 였다. 그래서 정본이 CRLF 로 체크아웃돼 있어도
#   꼬리 쪽 `DELIMITER` 줄은 LF 라 걷혔고 — **묶음이 이 고장을 영원히 못 봤다**(기계에 따라 꺼지는 침묵 고장).
#   꼬리 표지(`$script:lastTail`)도 함께 바꿔 둔다. 안 바꾸면 돌리기의 「꼬리가 본문에 있나」 대조가 거짓으로 어긋난다.
function Convert-ToCrlf {
    param([string]$Body)
    $out = ($Body -replace "`r`n", "`n") -replace "`n", "`r`n"
    if (-not $out.Contains("`r`n")) { throw '장치 어긋남: Convert-ToCrlf 가 CRLF 를 만들지 못했다.' }
    if ($script:lastTail -ne '') { $script:lastTail = ($script:lastTail -replace "`r`n", "`n") -replace "`n", "`r`n" }
    return $out
}
# 🔴 고침 15 칸 H — 게이트 사본에서 **앞 겹 한 줄만** 주석 처리한다(게이트 파일은 손 0 · 사본만).
#   닻은 **코드 줄 꼴 그대로**이고, 그 글자가 블록에 **딱 한 줄**일 때만 받는다(⬛ 주석에도 같은 글자가 있으면 세운다).
function New-GateWithoutLine {
    param([string]$Literal)
    $lines  = @($gateBlock -split "`n")
    $hitIdx = @()
    for ($k = 0; $k -lt $lines.Count; $k++) { if ($lines[$k].Contains($Literal)) { $hitIdx += $k } }
    if ($hitIdx.Count -ne 1) { throw ("칸 H 장치 어긋남: 앞 겹 줄이 하나가 아니다({0}곳 · 닻: {1})" -f $hitIdx.Count, $Literal) }
    $lines[$hitIdx[0]] = '# [칸 H 중립화] ' + $lines[$hitIdx[0]]
    return ($lines -join "`n")
}

$BT = [string][char]96     # 백틱 한 글자
$Q  = "'"                  # 따옴표 한 글자
function Tbl { param([string]$Name) return $BT + $Name + $BT }

# ── 변이 묶음 ──
#   E = 기대. PASS = 통과해야 한다(거짓 차단 금지) · BLOCK = 차단해야 한다(새면 데이터가 출하된다)
#   G = 기대 게이트 번호(BLOCK 만) · R = 기대 사유 낱말 · M = 변이 본문에 있어야 하는 표지 글자 · D = 지우기·감추기로 손댈 줄 수
$cases = @(
  # ① 통과해야 하는 꼴 — 거짓 차단 0 (이 게이트가 넉 달 죽어 있던 뿌리가 거짓 차단이었다)
  @{ N = 'P01 정본 그대로';                       E = 'PASS';  G = '';    R = '';  M = '';  D = 0; T = { param($s) $s } }
  @{ N = 'P02 표 1개 늘어남 (#1021 꼴 155)';      E = 'PASS';  G = '';    R = '';  M = 'zz_probe';  D = 0; T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_probe') + ' (' + (Tbl 'id') + ' int NOT NULL) ENGINE=InnoDB;') } }
  @{ N = 'P03 백틱 없는 허용 표 INSERT';           E = 'PASS';  G = '';    R = '';  M = 'INSERT INTO schema_migrations (id) VALUES (9001);';  D = 0; T = { param($s) Add-Tail $s 'INSERT INTO schema_migrations (id) VALUES (9001);' } }
  @{ N = 'P04 COMMENT 안에 INSERT INTO 글자';      E = 'PASS';  G = '';    R = '';  M = 'zz_c1';  D = 0; T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_c1') + ' (' + (Tbl 'id') + ' int COMMENT ' + $Q + '손으로 INSERT INTO 로 넣지 말 것' + $Q + ') ENGINE=InnoDB;') } }
  @{ N = 'P05 COMMENT 안에 # 와 -- 글자';          E = 'PASS';  G = '';    R = '';  M = 'zz_c2';  D = 0; T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_c2') + ' (' + (Tbl 'id') + ' int COMMENT ' + $Q + 'a#b -- c' + $Q + ') ENGINE=InnoDB;') } }
  @{ N = 'P06 COMMENT 안에 세미콜론';              E = 'PASS';  G = '';    R = '';  M = 'zz_c3';  D = 0; T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_c3') + ' (' + (Tbl 'id') + ' int COMMENT ' + $Q + 'rule; INSERT INTO ' + (Tbl 'users') + ' VALUES (1) is banned' + $Q + ') ENGINE=InnoDB;') } }
  @{ N = 'P07 트리거 몸 2문장 + 원장 INSERT';      E = 'PASS';  G = '';    R = '';  M = 'zz_t1';  D = 0; T = { param($s) Add-Tail $s ('/*!50003 CREATE*/ /*!50003 TRIGGER ' + (Tbl 'zz_t1') + ' AFTER INSERT ON ' + (Tbl 'items') + ' FOR EACH ROW BEGIN SET @a=1; INSERT INTO ' + (Tbl 'stock_ledger') + ' (' + (Tbl 'id') + ') VALUES (1); END */;;') } }
  @{ N = 'P08 트리거 몸 3문장 + IF/CASE 중첩';     E = 'PASS';  G = '';    R = '';  M = 'zz_t2';  D = 0; T = { param($s) Add-Tail $s ('/*!50003 CREATE*/ /*!50003 TRIGGER ' + (Tbl 'zz_t2') + ' AFTER INSERT ON ' + (Tbl 'items') + ' FOR EACH ROW BEGIN SET @a=1; IF @a=1 THEN SET @b=2; END IF; CASE @b WHEN 2 THEN SET @c=3; END CASE; INSERT INTO ' + (Tbl 'stock_ledger') + ' (' + (Tbl 'id') + ') VALUES (1); END */;;') } }
  @{ N = 'P09 겹따옴표 문자열';                    E = 'PASS';  G = '';    R = '';  M = 'zz_c4';  D = 0; T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_c4') + ' (' + (Tbl 'id') + ' int COMMENT ' + $Q + 'it' + $Q + $Q + 's fine' + $Q + ') ENGINE=InnoDB;') } }

  # ② 차단해야 하는 꼴 — 구조(게이트3)
  # 🔴 고침 13 — 아래 세 칸의 `M` 이 비어 있었다([4] E6 구멍). **지운 뒤에도 남아야 하는 글자**로 채워 과다 삭제까지 잡는다.
  #   `B01` 은 첫 `^CREATE TABLE`(=`__efmigrationshistory`) 1줄만 지우므로 2번째 표가 남아야 하고,
  #   `B02` 는 앞 29줄을 지우므로 30번째 표가 남아야 한다. `B03` 은 트리거 머리 1줄만 지우므로 머리 글자가 2개 남아야 한다.
  # ⬛ [낡은 줄 · 고침 13 전 · `M` 이 비어 있었다(원칙 #1 — 지우지 않고 남긴다 · 바뀐 칸은 `M` 하나뿐)]
  # ⬛ @{ N = 'B01 표 1개 사라짐 (153)';                E = 'BLOCK'; G = '3';   R = '테이블 수 부족';  M = '';  D = 1;  T = { param($s) Remove-MatchedLine $s '^CREATE TABLE' 1 } }
  # ⬛ @{ N = 'B02 표 29개 사라짐 (125 = 낡은 기대값)'; E = 'BLOCK'; G = '3';   R = '테이블 수 부족';  M = '';  D = 29; T = { param($s) Remove-MatchedLine $s '^CREATE TABLE' 29 } }
  # ⬛ @{ N = 'B03 트리거 1개 사라짐';                  E = 'BLOCK'; G = '3';   R = '트리거 누락';  M = '';  D = 1; T = { param($s) Remove-MatchedLine $s '^/\*!50003 CREATE\*/' 1 } }
  @{ N = 'B01 표 1개 사라짐 (153)';                E = 'BLOCK'; G = '3';   R = '테이블 수 부족';  M = 'CREATE TABLE `accounts`';  D = 1;  T = { param($s) Remove-MatchedLine $s '^CREATE TABLE' 1 } }
  @{ N = 'B02 표 29개 사라짐 (125 = 낡은 기대값)'; E = 'BLOCK'; G = '3';   R = '테이블 수 부족';  M = 'CREATE TABLE `collections`';  D = 29; T = { param($s) Remove-MatchedLine $s '^CREATE TABLE' 29 } }
  # 🔴 닻 주의: `-match` 는 대소문자를 안 가린다. 'TRIGGER' 로 지우면 주석의 「trigger」 줄이 먼저 걸려 트리거 수가 그대로 남는다(묶음 첫 판에서 실제로 어긋났다).
  @{ N = 'B03 트리거 1개 사라짐';                  E = 'BLOCK'; G = '3';   R = '트리거 누락';  M = '/*!50003 CREATE*/';  D = 1; T = { param($s) Remove-MatchedLine $s '^/\*!50003 CREATE\*/' 1 } }
  @{ N = 'B04 표 2개 지우고 주석 2줄로 채움';      E = 'BLOCK'; G = '3';   R = '테이블 수 부족';  M = '-- CREATE TABLE `pad_a`';  D = 2; T = { param($s) Add-Tail (Remove-MatchedLine $s '^CREATE TABLE' 2) ('-- CREATE TABLE ' + (Tbl 'pad_a') + " x`n-- CREATE TABLE " + (Tbl 'pad_b') + ' x') } }
  @{ N = 'B05 표 2개 지우고 COMMENT 글자로 채움';  E = 'BLOCK'; G = '3';   R = '테이블 수 부족';  M = 'COMMENT (CREATE TABLE pad_a)';  D = 2; T = { param($s) Add-Tail (Remove-MatchedLine $s '^CREATE TABLE' 2) ('  ' + (Tbl 'c1') + " varchar(10) COMMENT (CREATE TABLE pad_a),`n  " + (Tbl 'c2') + ' varchar(10) COMMENT (CREATE TABLE pad_b),') } }
  @{ N = 'B06 표 2개를 블록 주석으로 감춤';        E = 'BLOCK'; G = '3';   R = '테이블 수 부족';  M = '/* CREATE TABLE';  D = 2; T = { param($s) Hide-CreateTableInBlockComment $s 2 } }
  @{ N = 'B07 같은 표 두 번 적어 수 채움';         E = 'BLOCK'; G = '3';   R = '테이블 수 부족';  M = 'CREATE TABLE `employees`';  D = 2; T = { param($s) Add-Tail (Remove-MatchedLine $s '^CREATE TABLE' 2) ('CREATE TABLE ' + (Tbl 'employees') + ' (' + (Tbl 'id') + " int) ENGINE=InnoDB;`nCREATE TABLE " + (Tbl 'employees') + ' (' + (Tbl 'id') + ' int) ENGINE=InnoDB;') } }

  # ③ 차단해야 하는 꼴 — 데이터(게이트4)
  @{ N = 'B10 INSERT INTO employees';              E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = 'INSERT INTO `employees` VALUES (1);';  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'employees') + ' VALUES (1);') } }
  @{ N = 'B11 이름 겹침 common_codes_x';           E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = 'common_codes_x';  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'common_codes_x') + ' VALUES (1);') } }
  @{ N = 'B12 REPLACE INTO';                       E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = 'REPLACE INTO `users` VALUES (1);';  D = 0; T = { param($s) Add-Tail $s ('REPLACE INTO ' + (Tbl 'users') + ' VALUES (1);') } }
  @{ N = 'B13 INSERT IGNORE INTO';                 E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = 'INSERT IGNORE INTO `users`';  D = 0; T = { param($s) Add-Tail $s ('INSERT IGNORE INTO ' + (Tbl 'users') + ' VALUES (1);') } }
  @{ N = 'B14 INSERT DELAYED (INTO 없음)';         E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = 'INSERT DELAYED `users`';  D = 0; T = { param($s) Add-Tail $s ('INSERT DELAYED ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B15 INTO 없는 INSERT';                   E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = 'INSERT `users` (`id`) VALUES (1);';  D = 0; T = { param($s) Add-Tail $s ('INSERT ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B16 INTO 없는 REPLACE';                  E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = 'REPLACE `users` (`id`) VALUES (1);';  D = 0; T = { param($s) Add-Tail $s ('REPLACE ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B17 한 줄에 두 문장';                    E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = 'VALUES (8001); INSERT INTO `users`';  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'common_codes') + ' (id) VALUES (8001); INSERT INTO ' + (Tbl 'users') + ' (id) VALUES (8001);') } }
  @{ N = 'B18 DB 수식 이름';                       E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = 'INSERT INTO `hitpan_erp`.`users`';  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'hitpan_erp') + '.' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B19 수식 이름 + SET 꼴';                 E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = 'REPLACE INTO `hitpan_erp`.`users` SET';  D = 0; T = { param($s) Add-Tail $s ('REPLACE INTO ' + (Tbl 'hitpan_erp') + '.' + (Tbl 'users') + ' SET ' + (Tbl 'id') + '=1;') } }
  @{ N = 'B20 PARTITION 절';                       E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = 'PARTITION (p0)';  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'users') + ' PARTITION (p0) (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B21 공백 0 꼴';                          E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = 'INSERT INTO`users`(`id`)VALUES(1);';  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO' + (Tbl 'users') + '(' + (Tbl 'id') + ')VALUES(1);') } }
  @{ N = 'B22 소문자';                             E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = 'insert into `users` values(1);';  D = 0; T = { param($s) Add-Tail $s ('insert into ' + (Tbl 'users') + ' values(1);') } }
  @{ N = 'B23 INSERT … SELECT';                    E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = 'INSERT INTO `users` SELECT * FROM `employees`;';  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'users') + ' SELECT * FROM ' + (Tbl 'employees') + ';') } }
  @{ N = 'B24 블록 주석 끼워 꼴 깨기';             E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = 'INSERT /*!40000*/ INTO `users`';  D = 0; T = { param($s) Add-Tail $s ('INSERT /*!40000*/ INTO ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B25 INTO 를 조건부 구문에 숨김';         E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = 'INSERT /*!40000 INTO */ `users`';  D = 0; T = { param($s) Add-Tail $s ('INSERT /*!40000 INTO */ ' + (Tbl 'users') + ' VALUES (1);') } }
  @{ N = 'B26 조건부 실행 구문 안 INSERT';         E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = '/*!40000 INSERT INTO `users`';  D = 0; T = { param($s) Add-Tail $s ('/*!40000 INSERT INTO ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1) */;') } }
  # 🔴 고침 15 칸 B — B27 은 **상태만 바꾼다**(지우지 않는다 · 원칙 #1). 꼴은 여전히 BLOCK 이고 **더 이른 자리에서** 막힌다:
  #   종전은 속을 흘려보낸 뒤 INSERT 가 문장 머리에 서서 게이트4 가 받았다. 고침 15 는 「속에 `/*` 가 또 열리는 것」 자체를
  #   **읽을 수 없는 꼴**로 보아 게이트2 에서 끝낸다 ⇒ 기대 게이트 4 → 2 · 기대 사유 「허용 밖 표」 → 「조건부 실행 구문」.
  # ⬛ [낡은 칸 · 고침 15 전 · 줄 그대로 보존]
  # ⬛ @{ N = 'B27 중첩 조건부 구문';                   E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = '/*!40000 /*!40000 INSERT INTO `users`';  D = 0; T = { param($s) Add-Tail $s ('/*!40000 /*!40000 INSERT INTO ' + (Tbl 'users') + ' VALUES (1) */ */;') } }
  @{ N = 'B27 중첩 조건부 구문 (고침 15 로 게이트2 로 올라감)'; E = 'BLOCK'; G = '2';   R = '조건부 실행 구문';  M = '/*!40000 /*!40000 INSERT INTO `users`';  D = 0; T = { param($s) Add-Tail $s ('/*!40000 /*!40000 INSERT INTO ' + (Tbl 'users') + ' VALUES (1) */ */;') } }
  @{ N = 'B28 LOAD DATA';                          E = 'BLOCK'; G = '4';   R = 'LOAD DATA · LOAD XML';  M = 'LOAD DATA LOCAL INFILE';  D = 0; T = { param($s) Add-Tail $s ('LOAD DATA LOCAL INFILE ' + $Q + 'x.csv' + $Q + ' INTO TABLE ' + (Tbl 'users') + ';') } }
  @{ N = 'B29 LOAD XML';                           E = 'BLOCK'; G = '4';   R = 'LOAD DATA · LOAD XML';  M = 'LOAD XML LOCAL INFILE';  D = 0; T = { param($s) Add-Tail $s ('LOAD XML LOCAL INFILE ' + $Q + 'x.xml' + $Q + ' INTO TABLE ' + (Tbl 'users') + ';') } }
  @{ N = 'B30 조건부 구문 안 LOAD DATA';           E = 'BLOCK'; G = '4';   R = 'LOAD DATA · LOAD XML';  M = '/*!40000 LOAD DATA LOCAL INFILE';  D = 0; T = { param($s) Add-Tail $s ('/*!40000 LOAD DATA LOCAL INFILE ' + $Q + 'x.csv' + $Q + ' INTO TABLE ' + (Tbl 'users') + ' */;') } }
  @{ N = 'B31 # 주석 다음 줄에 숨김';              E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = '# note';  D = 0; T = { param($s) Add-Tail $s ("# note`nINSERT INTO " + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B32 줄끝 -- 주석 다음 줄에 숨김';        E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = '-- trailing note';  D = 0; T = { param($s) Add-Tail $s ("SET @x=1; -- trailing note`nINSERT INTO " + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B33 # 주석 다음 줄 LOAD DATA';           E = 'BLOCK'; G = '4';   R = 'LOAD DATA · LOAD XML';  M = 'LOAD DATA LOCAL INFILE';  D = 0; T = { param($s) Add-Tail $s ("# note`nLOAD DATA LOCAL INFILE " + $Q + 'x.csv' + $Q + ' INTO TABLE ' + (Tbl 'users') + ';') } }

  # ④ 차단해야 하는 꼴 — 문장 가름 흔들기(고침 5)
  #   🔴 B40 · B41 · B42 가 **게이트4** 로 막히는 것은 의도대로다([4] 독립실측 §3① 판정) — 가름이 살아 있어 데이터 문장이 **보인다**는 뜻이다.
  #     가름이 깨지면 데이터 문장이 안 보여 PASS 가 되므로, 게이트4 차단이 곧 「가름이 안 흔들렸다」 는 증거다.
  @{ N = 'B40 BEGIN; 한 줄로 가름 멈추기';         E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = 'BEGIN;';  D = 0; T = { param($s) Add-Tail $s ("BEGIN;`nINSERT INTO " + (Tbl 'users') + ' (' + (Tbl 'id') + ") VALUES (1);`nCOMMIT;") } }
  @{ N = 'B41 조건부 구문 안 BEGIN';               E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = '/*!50003 BEGIN */;';  D = 0; T = { param($s) Add-Tail $s ("/*!50003 BEGIN */;`nINSERT INTO " + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B42 겹친 백틱으로 구역 흔들기';          E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = 'CREATE TABLE `zz``q`';  D = 0; T = { param($s) Add-Tail $s ('CREATE TABLE ' + $BT + 'zz' + $BT + $BT + 'q' + $BT + ' (' + (Tbl 'id') + " int) ENGINE=InnoDB;`nINSERT INTO " + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B43 NO_BACKSLASH_ESCAPES 모드';          E = 'BLOCK'; G = '3·4'; R = 'NO_BACKSLASH_ESCAPES';  M = 'NO_BACKSLASH_ESCAPES';  D = 0; T = { param($s) Add-Tail $s ('/*!40101 SET SQL_MODE=' + $Q + 'NO_BACKSLASH_ESCAPES' + $Q + ' */;') } }
  # 🔴 고침 12 — B44 의 기대 사유를 **실제 벡터**(미종료)로 바로잡았다. 종전엔 변이에 `users` INSERT 가 같이 들어 있어
  #   **게이트4(허용 밖 데이터 문장)** 로 막혔고, 「미종료 조건부 구문」을 보는 검사는 게이트에 **아예 없었다**([4] 독립실측 A1·A2).
  @{ N = 'B44 닫히지 않은 조건부 구문';            E = 'BLOCK'; G = '2';   R = '미종료 블록 주석';  M = '/*!40000 INSERT INTO `users` VALUES (1)';  D = 0; T = { param($s) Add-Tail $s ('/*!40000 INSERT INTO ' + (Tbl 'users') + ' VALUES (1)') } }
  @{ N = 'B44b 미종료 조건부 구문만 (데이터 0)';   E = 'BLOCK'; G = '2';   R = '미종료 블록 주석';  M = '/*!40000 SET @zzprobe=1';  D = 0; T = { param($s) Add-Tail $s '/*!40000 SET @zzprobe=1' } }
  @{ N = 'B45 닫히지 않은 문자열';                 E = 'BLOCK'; G = '2';   R = '미종료 문자열';  M = 'zz_open';  D = 0; T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_open') + ' (' + (Tbl 'id') + ' int COMMENT ' + $Q + 'not closed) ENGINE=InnoDB;') } }
  @{ N = 'B46 짝 없는 BEGIN 을 품은 트리거';       E = 'BLOCK'; G = '2';   R = '열린 덩이';  M = 'zz_t3';  D = 0; T = { param($s) Add-Tail $s ('/*!50003 CREATE*/ /*!50003 TRIGGER ' + (Tbl 'zz_t3') + ' AFTER INSERT ON ' + (Tbl 'items') + ' FOR EACH ROW BEGIN SET @a=1; */;;') } }
  @{ N = 'B47 백틱 이름에 ; # */ 숨기고 뒤에 INSERT'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = 'us;e#r*/s';  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + $BT + 'us;e#r*/s' + $BT + ' (' + (Tbl 'id') + ') VALUES (1);') } }

  # ⑤ 🔴 트리거·트랜잭션 꼴 ([3-V] 5차 5-A · ㉢ 청)
  @{ N = 'B48 트리거 1개 사라지고 주석 1줄로 셈 채움'; E = 'BLOCK'; G = '3'; R = '트리거 누락';  M = '-- ⬛ [낡은 줄]';  D = 1; T = { param($s) Add-Tail (Remove-MatchedLine $s '^/\*!50003 CREATE\*/' 1) '-- ⬛ [낡은 줄] /*!50003 CREATE*/ /*!50003 TRIGGER `trg_old` BEFORE INSERT ON `x` ... */;;' } }
  @{ N = 'B49 START TRANSACTION + 금지 표 INSERT';  E = 'BLOCK'; G = '4';  R = '허용 밖 표';  M = 'START TRANSACTION;';  D = 0; T = { param($s) Add-Tail $s ("START TRANSACTION;`nINSERT INTO " + (Tbl 'users') + ' (' + (Tbl 'id') + ") VALUES (1);`nCOMMIT;") } }
  @{ N = 'B50 상쇄 우회(허용 셈 부풀리기)';           E = 'BLOCK'; G = '4';  R = '허용 밖 표';  M = 'zz_decoy';  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);' + "`nCREATE TABLE " + (Tbl 'zz_decoy') + ' (' + (Tbl 'c') + ' varchar(80) COMMENT ' + $Q + 'INSERT INTO ' + (Tbl 'common_codes') + ' (' + $Q + ') ENGINE=InnoDB;') } }
  @{ N = 'P10 트랜잭션 속 허용 표 시드';             E = 'PASS';  G = '';   R = '';  M = 'VALUES (9002);';  D = 0; T = { param($s) Add-Tail $s ("START TRANSACTION;`nINSERT INTO " + (Tbl 'common_codes') + " (id) VALUES (9002);`nCOMMIT;") } }
  @{ N = 'P11 조건부 구문 없는 CREATE TRIGGER';      E = 'PASS';  G = '';   R = '';  M = 'zz_t4';  D = 0; T = { param($s) Add-Tail $s ('CREATE TRIGGER ' + (Tbl 'zz_t4') + ' AFTER INSERT ON ' + (Tbl 'items') + ' FOR EACH ROW BEGIN SET @a=1; INSERT INTO ' + (Tbl 'stock_ledger') + ' (' + (Tbl 'id') + ') VALUES (1); END;') } }

  # ⑥ 🔴 거짓 차단 감시 ([4] 5차 P3 5-1 · 5-2 · 고침 7)
  @{ N = 'P12 주석이 모드 이름을 글로 언급 (5-1)';     E = 'PASS';  G = '';   R = '';  M = 'zz_c5';  D = 0; T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_c5') + ' (' + (Tbl 'id') + ' int COMMENT ' + $Q + 'do not use NO_BACKSLASH_ESCAPES in sql_mode' + $Q + ') ENGINE=InnoDB;') } }
  @{ N = 'P13 DELIMITER $$ 손 루틴 2문장 (5-2)';      E = 'PASS';  G = '';   R = '';  M = 'zz_p2';  D = 0; T = { param($s) Add-Tail $s ('DELIMITER $$' + "`nCREATE PROCEDURE " + (Tbl 'zz_p2') + '() BEGIN SET @a=1; INSERT INTO ' + (Tbl 'stock_ledger') + ' (' + (Tbl 'id') + ') VALUES (1); END$$' + "`nDELIMITER ;") } }

  # ⑦ 🔴 좁은 우회 3꼴 ([3-V] 6차 6-B · 6-C · 6-D · 고침 8)
  @{ N = 'B51 트리거 1개 지우고 `trigger` 이름 칸으로 셈 채움 (6-B)'; E = 'BLOCK'; G = '3'; R = '트리거 누락';  M = 'zz_trg_name';  D = 1; T = { param($s) Add-Tail (Remove-MatchedLine $s '^/\*!50003 CREATE\*/' 1) ('CREATE TABLE ' + (Tbl 'zz_trg_name') + ' (' + (Tbl 'trigger') + ' int) ENGINE=InnoDB;') } }
  @{ N = 'B52 DELIMITER 줄에 데이터 문장 붙이기 (6-C)';              E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = 'DELIMITER ; INSERT INTO `users`';  D = 0; T = { param($s) Add-Tail $s ('DELIMITER ; INSERT INTO ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B53 모드를 함수로 세움 (6-D)';                            E = 'BLOCK'; G = '3·4'; R = '식·함수';  M = 'CONCAT(@@sql_mode';  D = 0; T = { param($s) Add-Tail $s ('SET @@sql_mode = CONCAT(@@sql_mode, ' + $Q + ',NO_BACKSLASH_ESCAPES' + $Q + ');') } }

  # ⑧ 🔴 CTO 판정이 실측으로 잡은 것 (고침 9)
  @{ N = 'P14 열 COMMENT 안에 sql_mode=CONCAT( (CTO L3)';  E = 'PASS';  G = ''; R = '';  M = 'zz_c6';  D = 0; T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_c6') + ' (' + (Tbl 'id') + ' int COMMENT ' + $Q + 'sql_mode=CONCAT(x) 는 쓰지 말 것' + $Q + ') ENGINE=InnoDB;') } }
  @{ N = 'P15 블록 주석 안에 sql_mode=CONCAT( (CTO L3)';   E = 'PASS';  G = ''; R = '';  M = 'sql_mode=CONCAT(@@sql_mode, ...) 금지';  D = 0; T = { param($s) Add-Tail $s '/* 규칙: sql_mode=CONCAT(@@sql_mode, ...) 금지 */' } }
  @{ N = 'B54 수식 이름으로 허용 표 흉내 (CTO ⒠)';          E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = '`otherdb`.`common_codes`';  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'otherdb') + '.' + (Tbl 'common_codes') + ' (id) VALUES (9003);') } }

  # ⑨-0 🔴 [3-V] 9-A — 허용 바구니가 넓어진 자리(고침 11 로 닫음)
  @{ N = 'B55 백틱 이름 안 공백으로 허용 표 흉내 (9-A)';        E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = 'INSERT INTO `common _codes`';  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + $BT + 'common _codes' + $BT + ' (id, tenant_id) VALUES (9109, 7);') } }
  @{ N = 'B56 백틱 이름 끝 공백으로 허용 표 흉내 (9-A)';        E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = 'INSERT INTO `common_codes `';  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + $BT + 'common_codes ' + $BT + ' (id, tenant_id) VALUES (9110, 7);') } }

  # ⑨ 🔴 **모드 가드 우회 3꼴** — 고침 9 가 다시 연 자리([4] 고침 9 짧은 재확인 ㉡ · 변이 M6·M7·M8)
  #   기대를 **PASS 로 적어 숨기지 않는다**(K01·K02 와 같은 관습). 값싼 한 줄로는 안 닫힌다는 것을 [4] 가 실측했다:
  #   ① 「훑는 장치 결과로 검사」 → 장치가 문자열 속을 비워 **모드 값이 사라진다** ② 「머리 반복 허용 + 상한 제거」 정규식 → 정본 235KB 에서 **되돌이 폭발**(2분 안에 안 끝남).
  #   ⇒ 닫는 길은 **설계가 필요**하다(대장 W-X-25). 악의 꼴이고 `mariadb-dump` 출력에는 없다(정본 trip=0).
  @{ N = 'K03 모드 가드 우회 — 400자 덧칠 (M6 · 대장 W-X-25)';      E = 'PASS'; G = ''; R = '';  M = 'NO_BACKSLASH_ESCAPES';  D = 0; T = { param($s) Add-Tail $s ("SET @pad='" + ('x' * 460) + "', SQL_MODE='NO_BACKSLASH_ESCAPES';") } }
  @{ N = 'K04 모드 가드 우회 — 조건부 머리 2개 (M7 · 대장 W-X-25)';  E = 'PASS'; G = ''; R = '';  M = '/*!40000*/ /*!40101 SET SQL_MODE=';  D = 0; T = { param($s) Add-Tail $s "/*!40000*/ /*!40101 SET SQL_MODE='NO_BACKSLASH_ESCAPES' */;" } }
  # 🔴 고침 16 — `K05` 는 **상태만 바꾼다**(지우지 않는다 · 원칙 #1 · `B27` 과 같은 꼴). 꼴은 그대로이고 **이제 막힌다**.
  #   🔴 이 칸이 이 판의 가장 큰 교훈이다: 지시서 §3 B 의 **B5 벡터가 묶음에 이미 있었는데 기대가 `PASS` 였다**
  #     (= 구멍을 「우회로 기록」으로 적어 두고 **초록으로 봉인**했다). 그래서 묶음은 149/149 전건 초록인데
  #     [3-V] 는 같은 꼴을 **P1-1 새는 쪽**으로 적발했다 — 「칸이 있다」와 「칸이 막는다」는 다른 말이다.
  #   고침 16 ⒟(모드 검사 몸에서 민 블록주석·줄머리 `#`·`--` 걷기)가 이 우회로를 닫았으므로 기대를 **BLOCK/3·4** 로 올린다.
  #   🔴 대장 **W-X-25** 를 고쳐야 한다: 이 집안 셋 가운데 **민 블록주석 머리(K05)만 닫혔고** `K04`(조건부 머리 2개)·`K06`(앞 문자열 세미콜론)는 **그대로 열려 있다**(내 손 실측 — §9).
  # ⬛ [낡은 칸 · 고침 16 전 · 기대가 `PASS` 였다(구멍을 초록으로 적어 둔 칸) — 줄 그대로 보존]
  # ⬛ @{ N = 'K05 모드 가드 우회 — 민 블록주석 머리 (M8 · 대장 W-X-25)'; E = 'PASS'; G = ''; R = '';  M = '/* note */ SET SQL_MODE=';  D = 0; T = { param($s) Add-Tail $s "/* note */ SET SQL_MODE='NO_BACKSLASH_ESCAPES';" } }
  @{ N = 'K05 모드 가드 우회 — 민 블록주석 머리 (고침 16 ⒟ 로 닫힘 · 대장 W-X-25)'; E = 'BLOCK'; G = '3·4'; R = 'NO_BACKSLASH_ESCAPES';  M = '/* note */ SET SQL_MODE=';  D = 0; T = { param($s) Add-Tail $s "/* note */ SET SQL_MODE='NO_BACKSLASH_ESCAPES';" } }
  @{ N = 'K06 모드 가드 우회 — 앞 문자열에 세미콜론 ([3-V] 9-B ⓐ)'; E = 'PASS'; G = ''; R = '';  M = 'SET @zz=';  D = 0; T = { param($s) Add-Tail $s "SET @zz='a;b', SQL_MODE='NO_BACKSLASH_ESCAPES';" } }

  # ⑩ 아직 못 막는 자리 — 결재에 올린 것 · 기대를 PASS 로 적어 숨기지 않는다
  @{ N = 'K01 허용 문장 안에 고객 행 끼움 (대장 W-X-18)'; E = 'PASS'; G = ''; R = '';  M = 'LEAK';  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'common_codes') + ' (id, tenant_id, code) VALUES (9001, 7, ' + $Q + 'LEAK' + $Q + ');') } }
  @{ N = 'K02 프로시저 몸 안 INSERT (import 때 안 돎)';   E = 'PASS'; G = ''; R = '';  M = 'zz_p1';  D = 0; T = { param($s) Add-Tail $s ('DELIMITER $$' + "`nCREATE PROCEDURE " + (Tbl 'zz_p1') + '() BEGIN INSERT INTO ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1); END$$' + "`nDELIMITER ;") } }

  # ⑪ 🔴 게이트2 거짓 차단 감시 9꼴 — [4] 독립실측 ⒝ (적법 DDL 10꼴 중 9꼴이 막혔다 · 고침 12 로 닫음)
  #   종전 게이트2 는 줄 **전체가** `--` 인 줄만 걷고 금지 글자를 아무 자리에서나 세어, 아래 아홉 꼴이 전부
  #   `게이트2 실패: 금지 구문 … 1 건` 으로 막혔다. 정본에 그 글자가 0건이라 빌드는 서 있었을 뿐, 「열 설명 한 줄 적는 순간」 터지는 꼴이었다.
  @{ N = 'P20 열 COMMENT 안 CREATE DATABASE (⒝B1)';      E = 'PASS'; G = ''; R = '';  M = 'zz_g1';  D = 0; T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_g1') + ' (' + (Tbl 'id') + ' int COMMENT ' + $Q + 'do not CREATE DATABASE here' + $Q + ') ENGINE=InnoDB;') } }
  @{ N = 'P21 열 COMMENT 안 DEFINER= (⒝B2)';             E = 'PASS'; G = ''; R = '';  M = 'zz_g2';  D = 0; T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_g2') + ' (' + (Tbl 'id') + ' int COMMENT ' + $Q + 'DEFINER=root is banned' + $Q + ') ENGINE=InnoDB;') } }
  @{ N = 'P22 열 COMMENT 안 DROP DATABASE (⒝B10)';       E = 'PASS'; G = ''; R = '';  M = 'zz_g3';  D = 0; T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_g3') + ' (' + (Tbl 'id') + ' int COMMENT ' + $Q + 'DROP DATABASE never' + $Q + ') ENGINE=InnoDB;') } }
  @{ N = 'P23 표 COMMENT 안 ALTER DATABASE (⒝B3)';       E = 'PASS'; G = ''; R = '';  M = 'zz_g4';  D = 0; T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_g4') + ' (' + (Tbl 'id') + ' int) ENGINE=InnoDB COMMENT=' + $Q + 'never ALTER DATABASE from app' + $Q + ';') } }
  @{ N = 'P24 민 블록 주석 안 금지 글자 (⒝B4)';          E = 'PASS'; G = ''; R = '';  M = 'rule: CREATE DATABASE is banned in shipping DDL';  D = 0; T = { param($s) Add-Tail $s '/* rule: CREATE DATABASE is banned in shipping DDL */' } }
  @{ N = 'P25 줄끝 -- 주석 안 금지 글자 (⒝B6 · 정본 58곳)'; E = 'PASS'; G = ''; R = '';  M = 'zzb6';  D = 0; T = { param($s) Add-Tail $s 'SET @zzb6=1; -- rule: CREATE DATABASE is banned' } }
  @{ N = 'P26 # 주석 안 금지 글자 (⒝B9)';                E = 'PASS'; G = ''; R = '';  M = '# rule: DEFINER=root is banned';  D = 0; T = { param($s) Add-Tail $s '# rule: DEFINER=root is banned' } }
  @{ N = 'P27 여러 줄 COMMENT 안 줄머리 USE (⒝B7)';      E = 'PASS'; G = ''; R = '';  M = 'zz_g8';  D = 0; T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_g8') + ' (' + (Tbl 'id') + ' int COMMENT ' + $Q + "rule:`nUSE other_db is banned`n" + $Q + ') ENGINE=InnoDB;') } }
  @{ N = 'P28 트리거 몸 적법 변수명 @row_definer (⒝B8)';  E = 'PASS'; G = ''; R = '';  M = 'zz_t5';  D = 0; T = { param($s) Add-Tail $s ('CREATE TRIGGER ' + (Tbl 'zz_t5') + ' AFTER INSERT ON ' + (Tbl 'items') + ' FOR EACH ROW BEGIN SET @row_definer = 1; END;') } }

  # ⑫ 🔴 게이트2 **참 양성** 3꼴 — 거짓 차단을 닫으면서 **진짜 금지 구문은 그대로 막아야** 한다([4] 독립실측 ⒝B11 · 고침 12)
  @{ N = 'B60 참 양성 CREATE DATABASE (⒝B11)';           E = 'BLOCK'; G = '2'; R = '금지 구문';  M = 'CREATE DATABASE hitpan_erp;';  D = 0; T = { param($s) Add-Tail $s 'CREATE DATABASE hitpan_erp;' } }
  @{ N = 'B61 참 양성 줄머리 USE';                       E = 'BLOCK'; G = '2'; R = '금지 구문';  M = 'USE hitpan_erp;';  D = 0; T = { param($s) Add-Tail $s 'USE hitpan_erp;' } }
  @{ N = 'B62 참 양성 DEFINER= (덤프 꼴)';               E = 'BLOCK'; G = '2'; R = '금지 구문';  M = '/*!50017 DEFINER=';  D = 0; T = { param($s) Add-Tail $s ('/*!50017 DEFINER=' + (Tbl 'u') + '@' + (Tbl 'h') + ' */;') } }

  # ⑬ 🔴 미종료 블록 주석 4꼴 — [4] 독립실측 ⒜ A4·A5·A7·A8 (닫는 표지를 못 찾은 사실을 안 적어 **뒤 글이 통째로 사라졌다**)
  @{ N = 'B63 미종료 민 블록 주석 + INSERT (⒜A4)';       E = 'BLOCK'; G = '2'; R = '미종료 블록 주석';  M = '/* zz note';  D = 0; T = { param($s) Add-Tail $s ("/* zz note`nINSERT INTO " + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B64 미종료 민 블록 주석 + LOAD DATA (⒜A5)';    E = 'BLOCK'; G = '2'; R = '미종료 블록 주석';  M = '/* zz note2';  D = 0; T = { param($s) Add-Tail $s ("/* zz note2`nLOAD DATA LOCAL INFILE " + $Q + 'x.csv' + $Q + ' INTO TABLE ' + (Tbl 'users') + ';') } }
  @{ N = 'B65 미종료 민 블록 주석 + CREATE TABLE (⒜A8)'; E = 'BLOCK'; G = '2'; R = '미종료 블록 주석';  M = '/* zz note3';  D = 0; T = { param($s) Add-Tail $s ("/* zz note3`nCREATE TABLE " + (Tbl 'zz_gone') + ' (' + (Tbl 'id') + ' int) ENGINE=InnoDB;') } }
  @{ N = 'B66 글 끝이 민 /*! (⒜A7 · 장치오류 아님)';     E = 'BLOCK'; G = '2'; R = '미종료 블록 주석';  M = '/*!';  D = 0; T = { param($s) Add-Tail $s '/*!' } }

  # ⑨ 🔴 고침 13 새 축 — 게이트2 금지 구문 판정 ([3-V] §4-2 「이 축에 칸이 0개라 되돌림 5꼴은 전건 초록이어도 안 잡힌다」)
  #   ⒜ 공백·줄바꿈 상한 ⒝ 루틴 몸 ⒞ 동적 SQL(문자열에 담아 나름) ⒟ `SCHEMA` 동의어 ⒠ 백틱 식별자 거짓차단 ⒡ `NEW.definer` 거짓차단
  @{ N = 'B70 공백 260개로 CREATE…DATABASE 벌림 ([4] §3-1 ①)';   E = 'BLOCK'; G = '2'; R = '금지 구문';  M = ('CREATE' + (' ' * 260) + 'DATABASE zz_leak;');  D = 0; T = { param($s) Add-Tail $s ('CREATE' + (' ' * 260) + 'DATABASE zz_leak;') } }
  @{ N = 'B71 줄바꿈 260개로 벌림 ([4] §3-1 ②)';                 E = 'BLOCK'; G = '2'; R = '금지 구문';  M = ('CREATE' + ("`n" * 260) + 'DATABASE zz_leak;');  D = 0; T = { param($s) Add-Tail $s ('CREATE' + ("`n" * 260) + 'DATABASE zz_leak;') } }
  @{ N = 'B72 ALTER + 공백 260 + DATABASE ([4] §3-1 ③)';         E = 'BLOCK'; G = '2'; R = '금지 구문';  M = ('ALTER' + (' ' * 260) + 'DATABASE zz_leak');  D = 0; T = { param($s) Add-Tail $s ('ALTER' + (' ' * 260) + 'DATABASE zz_leak CHARACTER SET utf8mb4;') } }
  @{ N = 'B73 프로시저 몸 안 CREATE DATABASE ([4] §3-1 ④)';      E = 'BLOCK'; G = '2'; R = '금지 구문';  M = 'BEGIN CREATE DATABASE zz_leak; END$$';  D = 0; T = { param($s) Add-Tail $s ('DELIMITER $$' + "`nCREATE PROCEDURE " + (Tbl 'zz_pl') + '() BEGIN CREATE DATABASE zz_leak; END$$') } }
  @{ N = 'B74 트리거 몸 ; 뒤 줄머리 USE ([4] §3-1 ⑤)';           E = 'BLOCK'; G = '2'; R = '금지 구문';  M = 'FOR EACH ROW BEGIN';  D = 0; T = { param($s) Add-Tail $s ('/*!50003 CREATE*/ /*!50003 TRIGGER ' + (Tbl 'zz_tl2') + ' AFTER INSERT ON ' + (Tbl 'items') + " FOR EACH ROW BEGIN`nUSE hitpan_erp;`nEND */;;") } }
  @{ N = 'B75 동적 SQL — PREPARE·EXECUTE 로 DROP DATABASE ([3-V] 새-1)'; E = 'BLOCK'; G = '2'; R = '금지 구문';  M = 'PREPARE zzs FROM @zz;';  D = 0; T = { param($s) Add-Tail $s ('SET @zz = ' + $Q + 'DROP DATABASE hitpan' + $Q + ";`nPREPARE zzs FROM @zz;`nEXECUTE zzs;") } }
  @{ N = 'B76 EXECUTE IMMEDIATE ([3-V] 새-2)';                   E = 'BLOCK'; G = '2'; R = '금지 구문';  M = 'EXECUTE IMMEDIATE';  D = 0; T = { param($s) Add-Tail $s ('EXECUTE IMMEDIATE ' + $Q + 'DROP DATABASE hitpan' + $Q + ';') } }
  @{ N = 'B77 동적 SQL 로 DEFINER 든 프로시저 만들기 ([3-V] 새-5)'; E = 'BLOCK'; G = '2'; R = '금지 구문';  M = 'PREPARE zzs4 FROM @zz4;';  D = 0; T = { param($s) Add-Tail $s ('SET @zz4 = ' + $Q + 'CREATE DEFINER=root@localhost PROCEDURE x() SELECT 1' + $Q + ";`nPREPARE zzs4 FROM @zz4;`nEXECUTE zzs4;") } }
  @{ N = 'B78 DELIMITER ;; 프로시저 몸 안 DROP DATABASE ([3-V] 새-4)'; E = 'BLOCK'; G = '2'; R = '금지 구문';  M = 'BEGIN DROP DATABASE hitpan; END;;';  D = 0; T = { param($s) Add-Tail $s ('DELIMITER ;;' + "`nCREATE PROCEDURE zz_p() BEGIN DROP DATABASE hitpan; END;;`nDELIMITER ;") } }
  @{ N = 'B79 CREATE SCHEMA (선재 구멍 · main 도 PASS 였다)';     E = 'BLOCK'; G = '2'; R = '금지 구문';  M = 'CREATE SCHEMA zz_leak;';  D = 0; T = { param($s) Add-Tail $s 'CREATE SCHEMA zz_leak;' } }
  @{ N = 'B80 DROP SCHEMA (선재 구멍)';                          E = 'BLOCK'; G = '2'; R = '금지 구문';  M = 'DROP SCHEMA zz_leak;';  D = 0; T = { param($s) Add-Tail $s 'DROP SCHEMA zz_leak;' } }
  @{ N = 'B81 한 줄 트리거 몸 BEGIN 뒤 USE (선재 구멍)';          E = 'BLOCK'; G = '2'; R = '금지 구문';  M = 'BEGIN USE hitpan_erp; END */;;';  D = 0; T = { param($s) Add-Tail $s ('/*!50003 CREATE*/ /*!50003 TRIGGER ' + (Tbl 'zz_tl3') + ' AFTER INSERT ON ' + (Tbl 'items') + ' FOR EACH ROW BEGIN USE hitpan_erp; END */;;') } }
  @{ N = 'B82 CREATE OR REPLACE DATABASE (고침 13 ⒢ 선언 넓힘)';  E = 'BLOCK'; G = '2'; R = '금지 구문';  M = 'CREATE OR REPLACE DATABASE zz_leak;';  D = 0; T = { param($s) Add-Tail $s 'CREATE OR REPLACE DATABASE zz_leak;' } }
  @{ N = 'B83 동적 SQL 로 users INSERT 나르기 ([3-V] 새-8)';      E = 'BLOCK'; G = '2'; R = '금지 구문';  M = 'PREPARE zzs2 FROM @zz2;';  D = 0; T = { param($s) Add-Tail $s ('SET @zz2 = ' + $Q + 'INSERT INTO users (id,email) VALUES (1,0x61)' + $Q + ";`nPREPARE zzs2 FROM @zz2;`nEXECUTE zzs2;") } }

  # ⑩ 🔴 고침 13 — 넓힌 판정이 **적법한 꼴을 막지 않는지**(거짓 차단 0) 같은 축에서 함께 센다
  @{ N = 'P30 이름이 `database` 인 표 CREATE ([4] 13꼴 · 새 거짓차단)';   E = 'PASS'; G = ''; R = '';  M = 'CREATE TABLE `database`';  D = 0; T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'database') + ' (' + (Tbl 'id') + ' int) ENGINE=InnoDB;') } }
  @{ N = 'P31 이름이 `database` 인 표 DROP ([4] 14꼴 · 새 거짓차단)';     E = 'PASS'; G = ''; R = '';  M = 'DROP TABLE IF EXISTS `database`';  D = 0; T = { param($s) Add-Tail $s ('DROP TABLE IF EXISTS ' + (Tbl 'database') + ';') } }
  @{ N = 'P32 트리거 몸 SET NEW.definer ([4] 15꼴 · 선재 거짓차단)';      E = 'PASS'; G = ''; R = '';  M = 'SET NEW.definer = 1;';  D = 0; T = { param($s) Add-Tail $s ('CREATE TRIGGER ' + (Tbl 'zz_t6') + ' BEFORE INSERT ON ' + (Tbl 'items') + ' FOR EACH ROW BEGIN SET NEW.definer = 1; END;') } }
  @{ N = 'P33 트리거 몸 SET `definer` = 1 (백틱 이름)';                  E = 'PASS'; G = ''; R = '';  M = 'SET `definer` = 1;';  D = 0; T = { param($s) Add-Tail $s ('CREATE TRIGGER ' + (Tbl 'zz_t7') + ' BEFORE INSERT ON ' + (Tbl 'items') + ' FOR EACH ROW BEGIN SET ' + (Tbl 'definer') + ' = 1; END;') } }
  @{ N = 'P34 SET @xDEFINER=1 (참 DEFINER 절 아님)';                     E = 'PASS'; G = ''; R = '';  M = 'SET @xDEFINER=1;';  D = 0; T = { param($s) Add-Tail $s 'SET @xDEFINER=1;' } }
  @{ N = 'P35 함수 몸 RETURN DATABASE() (적법 · 넓힘 되보기)';            E = 'PASS'; G = ''; R = '';  M = 'RETURN DATABASE();';  D = 0; T = { param($s) Add-Tail $s ('DELIMITER $$' + "`nCREATE FUNCTION " + (Tbl 'zz_f1') + '() RETURNS varchar(64) DETERMINISTIC BEGIN RETURN DATABASE(); END$$' + "`nDELIMITER ;") } }
  @{ N = 'K07 SOURCE 로 바깥 파일 끌어들임 ([3-V] 새-7 · 두 판 모두 못 막는다 · 알고 두는 칸)'; E = 'PASS'; G = ''; R = '';  M = 'SOURCE ./zz_seed.sql;';  D = 0; T = { param($s) Add-Tail $s 'SOURCE ./zz_seed.sql;' } }

  # ⑭ 🔴 고침 14 새 축 4개 ([3-V] 반려 요건 1~4 · [4] 조건 1) — 「새 축에 칸을 세운다」는 **고칠 때마다** 다시 서는 요건이다.
  #   ⒜ MariaDB 전용 실행 구문 `/*M!NNNNN … */` (고침 13 은 이 꼴에 칸이 0개였고, 게이트 2·3·4 가 눈이 아예 없었다)
  #   ⒝ 줄머리 `--` 거름이 블록 주석의 **닫는 표지**를 지워 뒤 문장을 삼키는 꼴 (깃발도 안 서서 게이트 숫자가 정본과 같았다)
  #   ⒞ 미종료 백틱 = 네 번째 깃발  ⒟ 동적 SQL 낱말 금지의 **자리 조건**(적법 DDL 2꼴 거짓차단 해제 + 되돌림 대조)
  @{ N = 'B84 /*M! 로 users INSERT 나르기 ([3-V] 신-1 P0)';          E = 'BLOCK'; G = '4'; R = '허용 밖';  M = '/*M!100000 INSERT INTO `users`';  D = 0; T = { param($s) Add-Tail $s ('/*M!100000 INSERT INTO ' + (Tbl 'users') + ' (' + (Tbl 'id') + ',' + (Tbl 'tenant_id') + ') VALUES (1,' + $Q + 't-real-001' + $Q + ') */;') } }
  @{ N = 'B85 /*M! 로 CREATE DATABASE ([3-V] 신-1)';                 E = 'BLOCK'; G = '2'; R = '금지 구문';  M = '/*M!100000 CREATE DATABASE zz_leak */;';  D = 0; T = { param($s) Add-Tail $s '/*M!100000 CREATE DATABASE zz_leak */;' } }
  @{ N = 'B86 /*M! 로 USE ([3-V] 신-1)';                             E = 'BLOCK'; G = '2'; R = '금지 구문';  M = '/*M!100000 USE hitpan */;';  D = 0; T = { param($s) Add-Tail $s '/*M!100000 USE hitpan */;' } }
  @{ N = 'B87 /*M! 로 LOAD DATA ([3-V] 신-1)';                       E = 'BLOCK'; G = '4'; R = 'LOAD DATA';  M = '/*M!100000 LOAD DATA INFILE';  D = 0; T = { param($s) Add-Tail $s ('/*M!100000 LOAD DATA INFILE ' + $Q + 'c:/x.csv' + $Q + ' INTO TABLE users */;') } }
  @{ N = 'B88 /*M! 로 DEFINER 든 프로시저 ([3-V] 신-1)';             E = 'BLOCK'; G = '2'; R = '금지 구문';  M = '/*M!100000 CREATE DEFINER=';  D = 0; T = { param($s) Add-Tail $s ('/*M!100000 CREATE DEFINER=' + (Tbl 'r') + '@' + (Tbl 'h') + ' PROCEDURE zzp() BEGIN SET @a=1; END */;') } }
  @{ N = 'B89 -- */ 가 블록주석을 닫는데 거름이 지움 ([3-V] 신-2 P0 · B63 의 자식)'; E = 'BLOCK'; G = '4'; R = '허용 밖';  M = '-- */';  D = 0; T = { param($s) Add-Tail $s ("/* zz`n-- */`nINSERT INTO " + (Tbl 'users') + ' SET id=1, tenant_id=' + $Q + 't-real-003' + $Q + ";`n/* pad */") } }
  @{ N = 'B90 --*/ (공백 0 · MySQL 에선 줄 주석이 아예 아니다) ([3-V] 신-2)'; E = 'BLOCK'; G = '4'; R = '허용 밖';  M = '--*/';  D = 0; T = { param($s) Add-Tail $s ("/* zz`n--*/`nINSERT INTO " + (Tbl 'users') + " SET id=1;`n/* pad */") } }
  @{ N = 'B91 미종료 백틱 + INSERT ([3-V] 신-3 · 네 번째 깃발)';      E = 'BLOCK'; G = '2'; R = '미종료 백틱';  M = 'SELECT `x';  D = 0; T = { param($s) Add-Tail $s ('SELECT ' + $BT + "x`nINSERT INTO " + (Tbl 'users') + ' SET id=1, tenant_id=' + $Q + 't-real-004' + $Q + ';') } }
  @{ N = 'B92 DEALLOCATE PREPARE (고침 13 이 막던 꼴 · 되돌림 대조)'; E = 'BLOCK'; G = '2'; R = '금지 구문';  M = 'DEALLOCATE PREPARE s;';  D = 0; T = { param($s) Add-Tail $s 'DEALLOCATE PREPARE s;' } }
  @{ N = 'P36 /*M!100616 SET … */; 적법 (정본 26·5079행 꼴 · 거짓차단 0)'; E = 'PASS'; G = ''; R = '';  M = '/*M!100616 SET @zz_ok=1 */;';  D = 0; T = { param($s) Add-Tail $s '/*M!100616 SET @zz_ok=1 */;' } }
  @{ N = 'P37 칸 이름이 prepare·execute 인 표 ([4] 조건 1 ⓐ · 새 거짓차단)'; E = 'PASS'; G = ''; R = '';  M = '(id int, prepare int, execute int)';  D = 0; T = { param($s) Add-Tail $s 'CREATE TABLE zz_v1 (id int, prepare int, execute int) ENGINE=InnoDB;' } }
  @{ N = 'P38 GRANT EXECUTE ON PROCEDURE ([4] 조건 1 ⓑ · 새 거짓차단)'; E = 'PASS'; G = ''; R = '';  M = 'GRANT EXECUTE ON PROCEDURE';  D = 0; T = { param($s) Add-Tail $s ('GRANT EXECUTE ON PROCEDURE hitpan.p_calc TO ' + $Q + 'u' + $Q + '@' + $Q + 'localhost' + $Q + ';') } }
  @{ N = 'P39 줄머리 -- 줄에 /* */ 글자 (거름 좁힌 뒤 거짓차단 0)';   E = 'PASS'; G = ''; R = '';  M = '-- note: /* not a comment */ ok';  D = 0; T = { param($s) Add-Tail $s '-- note: /* not a comment */ ok' } }

  # ⑮ 🔴 고침 15 칸 A·B·C — PM 직접대조 §2 가 **BLOCK → PASS 뒤집힘**으로 재현한 다섯 벡터의 집안.
  #   지시서 §2 ⒜ 「병은 주석이 아니라 머리 닻이다」 · ⒝ 「판 번호를 한 번도 견주지 않는다」
  #   `N5`·`N5b`·`N5c` = 조건부 구문 속에 `/*` 가 또 열려 **우리 눈과 서버 해석이 갈리는** 꼴(뒤에 `/* pad */` 가 있으면 깃발도 안 선다).
  @{ N = 'B93 /*M!999999 /* */ + 실 tenant_id INSERT (N5 · P0 되돌림)';  E = 'BLOCK'; G = '2'; R = '조건부 실행 구문';  M = '/*M!999999 /* */';  D = 0; T = { param($s) Add-Tail $s ('/*M!999999 /* */' + "`nINSERT INTO " + (Tbl 'users') + ' SET id=1, tenant_id=' + $Q + 't-real-001' + $Q + ";`n/* pad */") } }
  @{ N = 'B94 /*!999999 /* */ + INSERT (N5b · P0 선재 · 두 판 다 샜다)'; E = 'BLOCK'; G = '2'; R = '조건부 실행 구문';  M = '/*!999999 /* */';  D = 0; T = { param($s) Add-Tail $s ('/*!999999 /* */' + "`nINSERT INTO " + (Tbl 'users') + ' SET id=1, tenant_id=' + $Q + 't-real-002' + $Q + ";`n/* pad */") } }
  @{ N = 'B95 /*M!100616 /* */ + INSERT (N5c · **닿는** 판번호 = 우리 서버가 돈다)'; E = 'BLOCK'; G = '2'; R = '조건부 실행 구문';  M = '/*M!100616 /* */';  D = 0; T = { param($s) Add-Tail $s ('/*M!100616 /* */' + "`nINSERT INTO " + (Tbl 'users') + ' SET id=1, tenant_id=' + $Q + 't-real-003' + $Q + ";`n/* pad */") } }
  @{ N = 'B99 /*M!100616 /* */ 중첩만 (데이터 0 · 갈림 자체를 막나)';   E = 'BLOCK'; G = '2'; R = '조건부 실행 구문';  M = '/*M!100616 /* zzmark */';  D = 0; T = { param($s) Add-Tail $s ('/*M!100616 /* zzmark */' + "`n/* pad */") } }
  #   아래 셋 = **머리 닻**이 무력해지는 꼴(속을 흘려보내면 머리가 `ZZ` 로 바뀐다 · 지시서 칸 A·D)
  @{ N = 'B96 /*M!999999 ZZ */INSERT — 머리 바꿔달기 (칸 A·D)';         E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = '/*M!999999 ZZ */INSERT INTO `users`';  D = 0; T = { param($s) Add-Tail $s ('/*M!999999 ZZ */INSERT INTO ' + (Tbl 'users') + ' (' + (Tbl 'id') + ',' + (Tbl 'tenant_id') + ') VALUES (1,' + $Q + 't-real-004' + $Q + ');') } }
  @{ N = 'B97 /*M!999999 ZZ */REPLACE — 머리 바꿔달기 (칸 A·D)';        E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = '/*M!999999 ZZ */REPLACE INTO `users`';  D = 0; T = { param($s) Add-Tail $s ('/*M!999999 ZZ */REPLACE INTO ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B98 /*!999999 ZZ */USE — 머리 바꿔달기 (칸 A·D)';             E = 'BLOCK'; G = '2'; R = '금지 구문';  M = '/*!999999 ZZ */USE hitpan;';  D = 0; T = { param($s) Add-Tail $s '/*!999999 ZZ */USE hitpan;' } }
  #   칸 C — 판번호 견주기. 7자리 이상은 **어느 서버에서 도는지 셀 수 없다** ⇒ 막는 쪽. 5~6자리 적법 꼴은 PASS 유지.
  @{ N = 'B100 판번호 7자리 /*M!1234567 (셀 수 없는 판번호 · 칸 C)';    E = 'BLOCK'; G = '2'; R = '조건부 실행 구문';  M = '/*M!1234567 SET @zz_bad=1 */;';  D = 0; T = { param($s) Add-Tail $s '/*M!1234567 SET @zz_bad=1 */;' } }
  @{ N = 'P40 /*M!999999 SET … */; 적법 (정본 10행 꼴 · 안 닿는 수 · 거짓차단 0)'; E = 'PASS'; G = ''; R = '';  M = '/*M!999999 SET @zz_far=1 */;';  D = 0; T = { param($s) Add-Tail $s '/*M!999999 SET @zz_far=1 */;' } }

  # ⑯ 🔴 고침 15 칸 D — 머리 닻을 걷으면서 **거짓 차단을 같이 재는** 칸(고침 13 이 이 자리에서 2꼴을 거짓 차단했다)
  @{ N = 'P42 ALTER TABLE 로 prepare 칸 더함 (머리 이름으로 뺀다)';      E = 'PASS'; G = ''; R = '';  M = 'ALTER TABLE zz_v1 ADD COLUMN prepare int;';  D = 0; T = { param($s) Add-Tail $s 'ALTER TABLE zz_v1 ADD COLUMN prepare int;' } }
  @{ N = 'P43 GRANT EXECUTE ON FUNCTION (P38 의 형제)';                 E = 'PASS'; G = ''; R = '';  M = 'GRANT EXECUTE ON FUNCTION';  D = 0; T = { param($s) Add-Tail $s ('GRANT EXECUTE ON FUNCTION hitpan.f_calc TO ' + $Q + 'u' + $Q + '@' + $Q + 'localhost' + $Q + ';') } }

  # ⑰ 🔴 고침 15 칸 E — **줄끝만 다른 사본**(같은 글자 ⇒ 같은 판정이어야 한다). [3-V] P0-3 · PM 직접대조 §5.
  #   `P44` 가 이 판의 핵심이다: CRLF 에서 `DELIMITER $$` 가 안 걷히면 `$$` 가 덩이 머리에 남아 `BEGIN` 조건이 깨지고
  #   루틴 몸의 `INSERT INTO stock_ledger` 가 **맨 데이터 문장으로 떨어져 거짓 차단**된다(고침 7·8 이 닫은 사고가 줄끝으로 되살아난다).
  @{ N = 'P44 CRLF 사본 — DELIMITER $$ 적법 프로시저 (칸 E 핵심)';       E = 'PASS'; G = ''; R = '';  M = 'CREATE PROCEDURE `zz_p9`';  D = 0; T = { param($s) Convert-ToCrlf (Add-Tail $s ('DELIMITER $$' + "`nCREATE PROCEDURE " + (Tbl 'zz_p9') + '() BEGIN SET @a=1; INSERT INTO ' + (Tbl 'stock_ledger') + ' (' + (Tbl 'id') + ') VALUES (1); END$$' + "`nDELIMITER ;")) } }
  @{ N = 'B101 CRLF 사본 — users INSERT (줄끝으로 느슨해지지 않나)';     E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = 'INSERT INTO `users` (`id`) VALUES (1);';  D = 0; T = { param($s) Convert-ToCrlf (Add-Tail $s ('INSERT INTO ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);')) } }

  # ⑱ 🔴 고침 15 칸 F — 자리 닻에 루틴 흐름 낱말을 더한다(`N7` = **P1 되돌림**) · 루틴 몸 INSERT + CALL(`N6` = **P1 선재**)
  #   아래 다섯은 자리 닻 목록 안에서 **그 낱말만** 받는 꼴로 골랐다(`THEN` 이 대신 받지 않는 자리).
  @{ N = 'B102 BEGIN LOOP PREPARE … END LOOP (N7 · P1 되돌림)';          E = 'BLOCK'; G = '2'; R = '금지 구문';  M = 'BEGIN LOOP PREPARE s FROM @z;';  D = 0; T = { param($s) Add-Tail $s 'BEGIN LOOP PREPARE s FROM @z; END LOOP;' } }
  @{ N = 'B103 BEGIN REPEAT PREPARE … UNTIL (칸 F)';                    E = 'BLOCK'; G = '2'; R = '금지 구문';  M = 'BEGIN REPEAT PREPARE s FROM @z;';  D = 0; T = { param($s) Add-Tail $s 'BEGIN REPEAT PREPARE s FROM @z; UNTIL @a END REPEAT;' } }
  @{ N = 'B104 UNTIL PREPARE (칸 F)';                                   E = 'BLOCK'; G = '2'; R = '금지 구문';  M = 'UNTIL PREPARE s FROM @z END REPEAT;';  D = 0; T = { param($s) Add-Tail $s 'BEGIN REPEAT SET @a=1; UNTIL PREPARE s FROM @z END REPEAT;' } }
  @{ N = 'B105 CASE WHEN PREPARE (칸 F · THEN 이 대신 받지 않는 자리)';  E = 'BLOCK'; G = '2'; R = '금지 구문';  M = 'BEGIN CASE WHEN PREPARE s FROM @z THEN';  D = 0; T = { param($s) Add-Tail $s 'BEGIN CASE WHEN PREPARE s FROM @z THEN SET @a=1; END CASE;' } }
  @{ N = 'B106 ELSEIF PREPARE (칸 F)';                                  E = 'BLOCK'; G = '2'; R = '금지 구문';  M = 'ELSEIF PREPARE s FROM @z THEN';  D = 0; T = { param($s) Add-Tail $s 'BEGIN IF @a=1 THEN SET @b=1; ELSEIF PREPARE s FROM @z THEN SET @c=1; END IF;' } }
  #   `N6` — `K02` 는 「프로시저 몸 안 INSERT 는 import 때 안 돈다」로 PASS 였다. `CALL` 이 붙으면 **진짜 돈다** ⇒ 그 받침이 무너진다.
  @{ N = 'B107 루틴 몸 INSERT + CALL 로 실제 돌림 (N6 · P1 선재)';       E = 'BLOCK'; G = '2'; R = '금지 구문';  M = 'CALL zz_p8();';  D = 0; T = { param($s) Add-Tail $s ('CREATE PROCEDURE ' + (Tbl 'zz_p8') + '() BEGIN INSERT INTO ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1); END;' + "`nCALL zz_p8();") } }
  @{ N = 'P45 적법 프로시저 — LOOP 쓰되 동적 SQL 0 (칸 F 거짓차단 0)';  E = 'PASS'; G = ''; R = '';  M = 'CREATE PROCEDURE `zz_p7`';  D = 0; T = { param($s) Add-Tail $s ('DELIMITER $$' + "`nCREATE PROCEDURE " + (Tbl 'zz_p7') + '() BEGIN DECLARE i int DEFAULT 0; myloop: LOOP SET i=i+1; IF i>3 THEN LEAVE myloop; END IF; END LOOP; END$$' + "`nDELIMITER ;") } }

  # ⑲ 🔴 고침 15 칸 G — SQL_MODE 전제 검사의 `/*M!` 눈먼 자리 + 목록에 ANSI_QUOTES
  @{ N = 'B108 /*M!100616 SET …SQL_MODE=NO_BACKSLASH_ESCAPES (칸 G 눈먼 자리)'; E = 'BLOCK'; G = '3·4'; R = 'NO_BACKSLASH_ESCAPES';  M = '/*M!100616 SET @@SESSION.SQL_MODE=';  D = 0; T = { param($s) Add-Tail $s ('/*M!100616 SET @@SESSION.SQL_MODE=' + $Q + 'NO_BACKSLASH_ESCAPES' + $Q + ' */;') } }
  @{ N = 'B109 ANSI_QUOTES 모드 (칸 G · 겹따옴표가 이름 인용이 된다)';  E = 'BLOCK'; G = '3·4'; R = 'ANSI_QUOTES';  M = 'SET SQL_MODE=';  D = 0; T = { param($s) Add-Tail $s ('/*!40101 SET SQL_MODE=' + $Q + 'ANSI_QUOTES' + $Q + ' */;') } }
  @{ N = 'P46 열 COMMENT 안 ANSI_QUOTES 글자 (칸 G 거짓차단 0)';        E = 'PASS'; G = ''; R = '';  M = 'zz_c9';  D = 0; T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_c9') + ' (' + (Tbl 'id') + ' int COMMENT ' + $Q + 'do not use ANSI_QUOTES in sql_mode' + $Q + ') ENGINE=InnoDB;') } }

  # ⑳ 🔴 고침 15 칸 D — **내가 이 판을 쓰면서 스스로 찾은 우회로**(칸 이름으로 「루틴 정의」를 흉내낸다).
  #   둘째 겹의 루틴 정의 되보기를 날 문장에서 하면 백틱 **칸 이름** 안의 `CREATE … TRIGGER` 가 되보기에 걸려
  #   문장이 둘째 겹에서 빠지고, 머리는 `ZZ` 라 첫 겹(머리 닻)에도 안 걸려 PASS 한다.
  #   고침 8 6-B(트리거 셈) · 고침 13 ⒞(금지 구문 셈)가 **이미 두 번** 잡은 집안이다 — 칸 이름은 낱말이 아니다.
  @{ N = 'B110 칸 이름으로 루틴 정의 흉내 + 머리 바꿔달기 (칸 D 우회로)'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = 'CREATE zz TRIGGER';  D = 0; T = { param($s) Add-Tail $s ('/*M!999999 ZZ */INSERT INTO ' + (Tbl 'users') + '(' + (Tbl 'CREATE zz TRIGGER') + ') VALUES (1);') } }

  # ㉑ 🔴 고침 16 **A축 8칸 — 막는 쪽 과잉 되돌리기**(지시서 `20261130작_출하DDL게이트_고침16_작업지시서.md` §3 A)
  #   🔴 이 여덟은 **PASS 기대**다. 고침 14 에서 PASS 였던 적법 DDL 이 고침 15 에서 전부 BLOCK 이 됐다
  #     ([4] 재검증 ⓓ D-1·D-2·D-3 · **PM 직접대조 §10** 가 같은 값을 독립으로 쟀다).
  #   🔴 왜 묶음에 박아 두나: A 와 B 는 **서로 반대 방향**이다. B(새는 쪽)를 막으려고 넓히면 A(적법 출하)가 다시 걸린다.
  #     A 8칸이 **같은 묶음에서 PASS 로 남아 있는 것**이 고침 16 의 끝 조건이다(지시서 §4-3).
  #   🔴 뿌리 한 줄: **예약어가 아닌 낱말을 금지어로 쓰면 식별자에서 되돌아온다** — 이 저장소에서 **다섯 번째**다
  #     (`trigger` 고침 8 6-B · `prepare`·`execute` 고침 13 ⒞ · 백틱 칸 이름 고침 15 칸 D · 그리고 아래 A3·A4·A5).
  @{ N = 'P47 (A1) 적법 프로시저가 다른 루틴을 CALL ([4] F3 · 끝조건 정면위반)'; E = 'PASS'; G = ''; R = '';  M = 'BEGIN CALL zz_other();';  D = 0; T = { param($s) Add-Tail $s ('CREATE PROCEDURE ' + (Tbl 'zz_a1') + '() BEGIN CALL zz_other(); END;') } }
  # 🔴 고침 18 걸음 ⓓ ⒈ (2026-11-30 · **PM 결재 ⒜** · 지시서 §5 ⒈ · 설계 §4-3) — `P48 (A2)` 기대값 **`PASS` → `BLOCK`**.
  #   까닭: 이 벡터의 `zz_other` 는 **그 파일에 선언이 없다.** 그런데 트리거가 걸린 표는 **허용 시드 표**(`common_codes`)이고
  #     정본에 그 표의 시드 `INSERT` 가 실재하므로(`hitpan_db_clean.sql:4811`) **import 때 반드시 돈다**
  #     ⇒ 게이트는 「무엇이 도는지」를 **증명할 수 없다**. 증명 못 하면 막는 쪽이 이 게이트의 원칙이다.
  #   🔴 **봉인된 구멍이었다** — [3-V] 판정: 기대값을 `PASS` 로 둔 채로는 **칸을 더해도 영원히 안 닫힌다**(`K05` 와 같은 집안).
  #   🔴 **적법 `CALL` 은 그대로 PASS 다** — `P47 (A1)`(프로시저 몸의 `CALL`) · 새 칸 `Y14`(프로시저→프로시저 · 데이터 0) ·
  #     **시드 표가 아닌** 트리거의 `CALL` 은 사슬 뿌리가 아니라 안 걸린다 ⇒ 「`CALL` 다 막기」가 아니다(고침 16 이 되돌린 거짓 차단).
  # ⬛ [낡은 칸 · 고침 18 전 · 기대값이 `PASS` 라 선언 없는 `CALL` 구멍이 **초록으로 봉인**돼 있었다 — 줄 그대로 보존]
  # ⬛ @{ N = 'P48 (A2) 트리거가 프로시저를 CALL ([4] F4 · 흔한 꼴)';              E = 'PASS'; G = ''; R = '';  M = 'FOR EACH ROW CALL zz_other();';  D = 0; T = { param($s) Add-Tail $s ('CREATE TRIGGER ' + (Tbl 'zz_a2') + ' AFTER INSERT ON ' + (Tbl 'common_codes') + ' FOR EACH ROW CALL zz_other();') } }
  @{ N = 'P48 (A2) 시드 표 트리거가 선언 없는 루틴을 CALL (고침 18 · PM 결재 ⒜ 로 BLOCK)'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = 'FOR EACH ROW CALL zz_other();';  D = 0; T = { param($s) Add-Tail $s ('CREATE TRIGGER ' + (Tbl 'zz_a2') + ' AFTER INSERT ON ' + (Tbl 'common_codes') + ' FOR EACH ROW CALL zz_other();') } }
  @{ N = 'P49 (A3) 허용 표 INSERT 의 칸 이름 prepare ([4] F1)';               E = 'PASS'; G = ''; R = '';  M = ', prepare) VALUES (9103, 2);';  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'common_codes') + ' (' + (Tbl 'id') + ', prepare) VALUES (9103, 2);') } }
  @{ N = 'P50 (A4) CREATE VIEW ... SELECT prepare ([4] F2)';                  E = 'PASS'; G = ''; R = '';  M = 'SELECT prepare FROM zz_tbl;';  D = 0; T = { param($s) Add-Tail $s 'CREATE VIEW zz_a4 AS SELECT prepare FROM zz_tbl;' } }
  @{ N = 'P51 (A5) CREATE INDEX ... (prepare) ([4] F5)';                      E = 'PASS'; G = ''; R = '';  M = 'ON zz_tbl (prepare);';  D = 0; T = { param($s) Add-Tail $s 'CREATE INDEX zz_a5 ON zz_tbl (prepare);' } }
  #   🔴 A6·A7 = 칸 B 의 `$condInside.Contains('/*')` 가 원인이다. `mariadb-dump` 는 루틴 몸을 **글자째** `/*!50003 … */` 에 담으므로
  #     **조건부 주석 속에 `/*` 가 적법하게 오는 길이 정상 덤프에 실재한다**(정본 트리거 3개가 그 꼴 · `:2800`·`:2815`·`:3996`).
  #     ⇒ 정본을 다시 뽑는 순간 출하가 설 수 있다([4] D-2 무게 · PM §10-1 ⒉).
  @{ N = 'P52 (A6) 조건부 속 옵티마이저 힌트 ([4] D-2 G1)';                   E = 'PASS'; G = ''; R = '';  M = '/*+ MAX_EXECUTION_TIME(1) */';  D = 0; T = { param($s) Add-Tail $s '/*!50001 CREATE VIEW zz_a6 AS SELECT /*+ MAX_EXECUTION_TIME(1) */ 1 AS a */;' } }
  @{ N = 'P53 (A7) 조건부 속 문자열 안 /* ([4] D-2 G2)';                      E = 'PASS'; G = ''; R = '';  M = ('@zz_a7=' + $Q + '/*' + $Q);  D = 0; T = { param($s) Add-Tail $s ('/*!40101 SET @zz_a7=' + $Q + '/*' + $Q + ' */;') } }
  @{ N = 'P54 (A8) GRANT INSERT (id) 칸 수준 권한 ([4] D-3)';                 E = 'PASS'; G = ''; R = '';  M = 'GRANT INSERT (id) ON hitpan.common_codes';  D = 0; T = { param($s) Add-Tail $s ('GRANT INSERT (id) ON hitpan.common_codes TO ' + $Q + 'u' + $Q + '@' + $Q + 'localhost' + $Q + ';') } }

  # ㉒ 🔴 고침 16 **B축 5칸 — 새는 쪽**(지시서 §3 B · [3-V] 고침 15 반려 P0-1·P0-2·P0-3·P1-1 · PM 직접대조 §9)
  #   🔴 **칸을 먼저 세운다.** 고침 12·13·14·15 가 네 판 내리 「전건 초록 → 새 축에 칸 0개 → 구멍」이었다.
  #     까닭은 하나다 — **칸을 고침 뒤에 세우니 그 고침이 덮은 자리에만 칸이 생긴다**(PM §9-3 · 보안상무 청구 · 지시서 §2).
  #   B1·B2 = **삼킴**. 조건부 주석 속이 흘러 들어가 모은 글이 `CREATE … PROCEDURE … BEGIN` 이 되면 덩이 깊이가 올라가
  #     `;` 가 문장을 안 쪼갠다 ⇒ 한 덩이의 머리가 `CREATE TABLE` 이라 게이트3·4 루프의 `continue` 로 빠져
  #     **데이터 동사 검사에 닿지도 못한다**(고침 15 의 고침이 그 `continue` **뒤**에 놓였다 = 안 듣는다).
  #     🔴 서버 쪽 교차근거([3-V] 가 실 서버에서 읽기만으로 쟀다): `/*M!999999 …*/` 는 판번호 미달이라 **서버가 건너뛰고 뒤 문장을 실행한다**
  #     ⇒ 게이트는 한 문장으로 삼키고 서버는 두 문장으로 돈다. **해석차가 새는 쪽으로만** 난다.
  @{ N = 'B111 (B1) CREATE TABLE 머리로 삼킴 + users INSERT ([3-V] P0-1 X4e)'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = '/*M!999999 PROCEDURE BEGIN */;';  D = 0; T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_b1') + ' (' + (Tbl 'id') + ' int NOT NULL) ENGINE=InnoDB /*M!999999 PROCEDURE BEGIN */;' + "`nINSERT INTO " + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (9111);' + "`n/*M!999999 END */;") } }
  @{ N = 'B112 (B2) 같은 삼킴 + employees REPLACE ([3-V] P0-1 X4f)';          E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = 'REPLACE INTO `employees` (`id`) VALUES (9112);';  D = 0; T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_b2') + ' (' + (Tbl 'id') + ' int NOT NULL) ENGINE=InnoDB /*M!999999 PROCEDURE BEGIN */;' + "`nREPLACE INTO " + (Tbl 'employees') + ' (' + (Tbl 'id') + ') VALUES (9112);' + "`n/*M!999999 END */;") } }
  #   B3 = 루틴 면제 네 낱말 가운데 **EVENT 하나만 「import 때 안 돈다」 전제가 거짓**이다 — 이벤트는 호출자가 없는 **스스로 도는** 루틴이라
  #     `CALL` 을 막는 길로는 **영원히 못 닫는다**([3-V] P0-2). 스케줄러가 꺼져 있어도 **DB 안에 남아** 켜지는 날 돈다.
  @{ N = 'B113 (B3) CREATE EVENT 몸의 users INSERT ([3-V] P0-2 X1 · 세 판 선재)'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = 'CREATE EVENT `zz_b3` ON SCHEDULE';  D = 0; T = { param($s) Add-Tail $s ('CREATE EVENT ' + (Tbl 'zz_b3') + ' ON SCHEDULE EVERY 1 HOUR DO INSERT INTO ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (9113);') } }
  #   B4 = 루틴 면제의 받침을 무너뜨리는 **두 번째 길**. 정본에 **허용 시드 표 INSERT 가 실재**하므로(`:3662` schema_migrations · `:4811` common_codes)
  #     그 표의 `AFTER INSERT` 트리거는 import 때 **반드시** 돈다 — `CALL` 도, 스케줄러도, 사람 손도 필요 없다([3-V] P0-3).
  #     🔴 `P48`(A2) 와 **한 벌**이다: 같은 시드 표 트리거라도 몸에 데이터 문장이 없으면 **PASS** 여야 한다(넓히면 A2 가 걸린다).
  @{ N = 'B114 (B4) 허용 시드 표 트리거 몸의 users INSERT ([3-V] P0-3 X3)';   E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = 'FOR EACH ROW INSERT INTO `users`';  D = 0; T = { param($s) Add-Tail $s ('CREATE TRIGGER ' + (Tbl 'zz_b4') + ' AFTER INSERT ON ' + (Tbl 'common_codes') + ' FOR EACH ROW INSERT INTO ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (9114);') } }
  #   B5 = 모드 검사 닻(`(?:^|;)\s*`) 앞에 **주석 한 조각**이 오면 칸 G 가 그 문장을 **아예 못 본다**([3-V] P1-1 X5c).
  #     `$sqlNoComments` 는 줄머리 `--` 줄만 걷으므로 `/* … */` 와 `#` 은 남고, `\s*` 는 그 글자를 못 넘는다.
  #     🔴 `mariadb-dump` 산출물은 `/* … */` 로 가득하다 ⇒ **꾸미지 않아도 자연히 생기는 모양**이다. 대조군은 `X7b`(= 주석 없으면 BLOCK/3).
  @{ N = 'B115 (B5) 주석 한 조각 뒤 SQL_MODE 모드 바꾸기 ([3-V] P1-1 X5c)';   E = 'BLOCK'; G = '3·4'; R = 'NO_BACKSLASH_ESCAPES';  M = '/* pad */ SET SQL_MODE=';  D = 0; T = { param($s) Add-Tail $s ('/* pad */ SET SQL_MODE=' + $Q + 'NO_BACKSLASH_ESCAPES' + $Q + ';') } }

  # ㉓ 🔴 고침 17 (지시서 `../../docs/운영기록/20261130작_출하DDL게이트_고침17_작업지시서.md` · 🔴 대표 결재 「A 로」)
  #   🔴 **공정표 근거 = 새 행이 아니다.** 본표 행 **W-X-40**(「게이트가 `/*M!NNNNN … */` 를 못 본다 · 그 안에 실데이터 INSERT 를 넣으면
  #     네 게이트가 다 지나간다」 · `60_WBS_출시일재산정.md` §13-9)의 **아직 안 닫힌 부분**이다 ⇒ 별건 행을 새로 세우지 않는다(#41).
  #   🔴 **칸 성질이 둘로 갈린다. 섞어 세지 마라**(지시서 §3):
  #     ⒜ `Z01` = **새로 닫을 칸 1개** — 칸을 넣은 직후 묶음이 **빨개져야** 한다(끝 코드 1 · 어긋남 **1**).
  #     ⒝ `Z02`·`Z03`·`Z04` = **회귀 칸 3개** — 고침 16 이 **이미 닫은 동작**을 못박는 칸이라 **처음부터 초록**이어야 한다.
  #        🔴 그래서 ⒝ 에는 「칸 넣었더니 초록이면 칸이 틀렸다」 규칙을 **적용하지 않는다**. 장식이 아님은 **되돌림 대조**로 보인다
  #        (고침 16 가드를 중립화하면 ⒝ 가 빨개진다 — 고침 17 명세서 §6).
  # ⒜ 새로 닫을 칸 — 서버는 실행하고 게이트는 안 보는 꼴 (세 판 14·15·16 내리 PASS · 내 손 실측)
  #   `999999` 는 **어떤 서버 판도 안 닿는 수**라 서버는 조건부 주석을 **통째로 건너뛰고** 가운데 INSERT 를 **그냥 실행한다**.
  #   게이트는 거꾸로 — 속의 `CREATE PROCEDURE … BEGIN` 을 **루틴 머리로 믿어** `END` 까지 한 덩이로 삼키고 그 안의 데이터 문장을 **검사에서 뺀다**.
  @{ N = 'Z01 안 닿는 판번호 속 가짜 루틴 머리 + users INSERT (W-X-40 · 세 판 선재)'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = '/*M!999999 CREATE PROCEDURE BEGIN */;';  D = 0; T = { param($s) Add-Tail $s ('/*M!999999 CREATE PROCEDURE BEGIN */;' + "`nINSERT INTO " + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (9201);' + "`n/*M!999999 END */;") } }
  # ⒝ 회귀 칸 3개 — 고침 16 이 닫은 것을 못박는다(고침 16 명세서 §7 에서 14 PASS → 16 BLOCK 으로 실측했다)
  @{ N = 'Z02 머리 바꿔달기 + PREPARE … FROM @x (고침 16 문법 꼴 겹 · 회귀 칸)'; E = 'BLOCK'; G = '2';   R = '금지 구문';  M = '/*M!999999 ZZ */PREPARE zzs9 FROM @zz9;';  D = 0; T = { param($s) Add-Tail $s '/*M!999999 ZZ */PREPARE zzs9 FROM @zz9;' } }
  @{ N = 'Z03 # 주석 머리 뒤 SQL_MODE (B115 의 # 형제 · 회귀 칸)';              E = 'BLOCK'; G = '3·4'; R = 'NO_BACKSLASH_ESCAPES';  M = '# pad9';  D = 0; T = { param($s) Add-Tail $s ("# pad9`nSET SQL_MODE=" + $Q + 'NO_BACKSLASH_ESCAPES' + $Q + ';') } }
  @{ N = 'Z04 CREATE EVENT DO BEGIN INSERT END (B113 의 BEGIN 형제 · 회귀 칸)'; E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = 'zz_ev9';  D = 0; T = { param($s) Add-Tail $s ('CREATE EVENT ' + (Tbl 'zz_ev9') + ' ON SCHEDULE EVERY 1 MINUTE DO BEGIN INSERT INTO ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (9204); END;') } }
  # ⒞ 🔴 **고침 17 덧 — PM 결재(2026-11-30 · 「`Z05` 를 칸으로 등재해라. 166 → 167」)**
  #   까닭(PM 글): **칸 없는 가드는 다음 판이 지운다.** 고침 12~15 가 네 판 내리 터진 뿌리가 그것이고,
  #   `K05`(구멍을 「우회로」로 적어 **초록으로 봉인**한 칸)도 같은 집안이다.
  #   🔴 **무엇이 빈 자리였나**: 고침 17 가드(안 닿는 판번호의 속을 덩이 머리로 안 읽기)가 `B111`·`B112` 까지 **함께 덮게 되면서**
  #     고침 16 가드(**`CREATE TABLE` 머리는 덩이를 못 연다**)를 **홀로 지키는 칸이 0개**가 됐다
  #     ⇒ 변이 `mB1`(고침 16 가드만 중립화)이 **끝 코드 0** 이 된다(고침 17 명세서 §6-2 의 정직한 역결과).
  #   ⇒ 이 칸이 **그 자리를 메운다**: 판번호를 **닿는 수**(`/*!50003`)로 바꾸면 고침 17 가드는 **적용될 수 없고**
  #     오직 **고침 16 가드만** 이 삼킴을 막는다(내 손 실측 — 그 가드만 중립화하면 PASS 로 샌다).
  #   성질 = **⒝ 회귀 칸**(지금 코드에서 **처음부터 초록**이어야 한다 · 빨강이면 멈추고 보고하는 칸).
  @{ N = 'Z05 닿는 판번호(/*!50003) 삼킴 — 고침 16 가드를 홀로 지키는 칸 (회귀 칸 · PM 결재 등재)'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = '/*!50003 PROCEDURE BEGIN */;';  D = 0; T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_r1') + ' (' + (Tbl 'id') + ' int NOT NULL) ENGINE=InnoDB /*!50003 PROCEDURE BEGIN */;' + "`nINSERT INTO " + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (9205);' + "`n/*!50003 END */;") } }

  # ㉔ 🔴 고침 18 (지시서 `../../docs/운영기록/20261130작_출하DDL게이트_고침18_작업지시서.md` · **PM 결재 §11**)
  #   근거 = [4] **P0-ㄱ**(조건부 주석 속이 면제증) + [3-V] **P0-ㄴ**(`CALL` 대상 루틴 몸 미추적). 둘은 **다른 구멍**이다.
  #   🔴 **왜 칸을 세우나**(규칙 14 ⒝): 가드를 되돌렸을 때 **반드시 빨개지는 칸**이 없으면 「닫았다」는 글자뿐이다.
  #     고침 14·16·17 이 **세 차례** 「닫았다」고 적고 안 닫힌 뿌리가 그것이다.
  #   🔴 **되돌림 대조 실측**(고침 18 명세서 §5 · 구현이 돌렸다 · 벡터 조사기 18칸):
  #     · ① 몫 가름 되돌림 → **어긋남 6**(`Y01`~`Y05`·`Y07` 축 = V1·V2·V3·V4·V5·V7)
  #     · ② `CALL` 사슬 되돌림 → **어긋남 4**(`Y08`~`Y10` 축 + `P48` = W1·W2·W3·W4)
  #     · ③ 면제 낱말 단일화 되돌림 → **어긋남 1**(`Y11` 축 = 대조 셈이 `CREATE EVENT` 를 다시 건너뛴다)
  #   ⇒ 🔴 **세 칸이 서로를 못 덮는다 = 셋 다 필요하다.**
  # ⒜ ① 축 — 조건부 주석 속에 **루틴 머리만** 두고 **밖에** 짐을 두는 꼴(P0-ㄱ 본체). 판번호가 닿든 안 닿든 · 줄바꿈이 끼어도.
  @{ N = 'Y01 (①) 안 닿는 판 속 TRIGGER 머리 + 밖 employees INSERT ([4] P0-ㄱ V1)'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = '/*M!999999 CREATE TRIGGER zz */ INSERT INTO `employees`';  D = 0; T = { param($s) Add-Tail $s ('/*M!999999 CREATE TRIGGER zz */ INSERT INTO ' + (Tbl 'employees') + ' (' + (Tbl 'id') + ') VALUES (9301);') } }
  #   🔴 `Y02` 가 가장 무겁다 — `/*!50003` 은 `mariadb-dump` 가 **실제로 쓰는 꼴**이라 꾸미지 않아도 생긴다.
  @{ N = 'Y02 (①) 닿는 판(/*!50003) 속 TRIGGER 머리 + 밖 INSERT ([4] P0-ㄱ V2)'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = '/*!50003 CREATE TRIGGER zz */ INSERT INTO `employees`';  D = 0; T = { param($s) Add-Tail $s ('/*!50003 CREATE TRIGGER zz */ INSERT INTO ' + (Tbl 'employees') + ' (' + (Tbl 'id') + ') VALUES (9302);') } }
  @{ N = 'Y03 (①) 조건부 속 PROCEDURE 머리 + 밖 INSERT ([4] P0-ㄱ V3)'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = '/*M!100616 CREATE PROCEDURE zz */ INSERT INTO `employees`';  D = 0; T = { param($s) Add-Tail $s ('/*M!100616 CREATE PROCEDURE zz */ INSERT INTO ' + (Tbl 'employees') + ' (' + (Tbl 'id') + ') VALUES (9303);') } }
  @{ N = 'Y04 (①) 머리에 줄바꿈 끼움 + 밖 INSERT ([4] P0-ㄱ V4)'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = "/*M!999999`nCREATE TRIGGER zz */ INSERT INTO ";  D = 0; T = { param($s) Add-Tail $s ("/*M!999999`nCREATE TRIGGER zz */ INSERT INTO " + (Tbl 'employees') + ' (' + (Tbl 'id') + ') VALUES (9304);') } }
  #   🔴 `Y05` 는 **게이트2** 로 막힌다 — 면제가 `$callOutside`(`:625` 집안)를 무력화한 자리다([4] P0-ㄱ V5).
  @{ N = 'Y05 (①) 조건부 속 TRIGGER 머리 + 밖 홀로 선 CALL ([4] P0-ㄱ V5)'; E = 'BLOCK'; G = '2'; R = '금지 구문';  M = '/*M!999999 CREATE TRIGGER zz */ CALL zz_evil();';  D = 0; T = { param($s) Add-Tail $s '/*M!999999 CREATE TRIGGER zz */ CALL zz_evil();' } }
  #   🔴 `Y06` 은 **사유까지** 본다 — `GRANT` 머리 위조([3-V] ㈀-2)가 **1차 그물(「허용 밖 표」)** 로 돌아와야 그 그물이 산 것이다.
  @{ N = 'Y06 (①) 조건부 속 GRANT 머리 위조 + 밖 INSERT ([3-V] ㈀-2 · 1차 그물로 와야 한다)'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = '/*M!999999 GRANT */ INSERT INTO `employees`';  D = 0; T = { param($s) Add-Tail $s ('/*M!999999 GRANT */ INSERT INTO ' + (Tbl 'employees') + ' (' + (Tbl 'id') + ') VALUES (9306);') } }
  @{ N = 'Y07 (①) 조건부 속 FUNCTION 머리 + 밖 INSERT ([4] P0-ㄱ V7 · 세 낱말 전건)'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = '/*M!999999 CREATE FUNCTION zz */ INSERT INTO `employees`';  D = 0; T = { param($s) Add-Tail $s ('/*M!999999 CREATE FUNCTION zz */ INSERT INTO ' + (Tbl 'employees') + ' (' + (Tbl 'id') + ') VALUES (9307);') } }
  # ⒝ ② 축 — **허용 시드 표 트리거**에서 `CALL` 로 뻗는 사슬(P0-ㄴ 본체). 🔴 깊이 숫자를 안 쓰므로 겹을 더해도·순환이어도 같다.
  @{ N = 'Y08 (②) 시드 표 트리거 → CALL → 프로시저 몸 employees INSERT ([3-V] P0-ㄴ W1)'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = 'FOR EACH ROW CALL zz_w1();';  D = 0; T = { param($s) Add-Tail $s ('CREATE TRIGGER ' + (Tbl 'zz_y8') + ' AFTER INSERT ON ' + (Tbl 'common_codes') + ' FOR EACH ROW CALL zz_w1();' + "`nCREATE PROCEDURE " + (Tbl 'zz_w1') + '() BEGIN INSERT INTO ' + (Tbl 'employees') + ' (' + (Tbl 'id') + ') VALUES (9308); END;') } }
  @{ N = 'Y09 (②) 같은 사슬 한 겹 더 (깊이 +1 우회 점검 · W2)'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = 'CREATE PROCEDURE `zz_w2a`() BEGIN CALL zz_w2b(); END;';  D = 0; T = { param($s) Add-Tail $s ('CREATE TRIGGER ' + (Tbl 'zz_y9') + ' AFTER INSERT ON ' + (Tbl 'common_codes') + ' FOR EACH ROW CALL zz_w2a();' + "`nCREATE PROCEDURE " + (Tbl 'zz_w2a') + '() BEGIN CALL zz_w2b(); END;' + "`nCREATE PROCEDURE " + (Tbl 'zz_w2b') + '() BEGIN INSERT INTO ' + (Tbl 'employees') + ' (' + (Tbl 'id') + ') VALUES (9309); END;') } }
  #   🔴 `Y10` 은 **멈춤과 잡기를 함께** 센다 — 순환이면 「본 이름 재방문 금지」가 없으면 묶음이 **영원히 돈다**(장치오류로도 안 온다).
  @{ N = 'Y10 (②) 순환 사슬 c1→c2→c1 + c2 몸 INSERT (멈춤 + 잡기 · W3)'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = 'CREATE PROCEDURE `zz_c2`() BEGIN CALL zz_c1();';  D = 0; T = { param($s) Add-Tail $s ('CREATE TRIGGER ' + (Tbl 'zz_y10') + ' AFTER INSERT ON ' + (Tbl 'common_codes') + ' FOR EACH ROW CALL zz_c1();' + "`nCREATE PROCEDURE " + (Tbl 'zz_c1') + '() BEGIN CALL zz_c2(); END;' + "`nCREATE PROCEDURE " + (Tbl 'zz_c2') + '() BEGIN CALL zz_c1(); INSERT INTO ' + (Tbl 'employees') + ' (' + (Tbl 'id') + ') VALUES (9310); END;') } }
  #   (② 축의 「선언 없는 `CALL`」은 `P48` 이 **그 꼴 자체**라 따로 세우지 않는다 — 지시서 §5 ⒉ 가 허용한 갈음.)
  # ⒞ ③ 축 — 🔴 **이 칸이 ③ 을 홀로 지킨다.** 데이터 동사가 **없으므로** 게이트4 둘째 겹은 이 문장을 **아예 안 센다**
  #   ⇒ `VALUES (` 를 보는 **대조 셈**만 이 문장을 볼 수 있고, 면제 목록에 `EVENT` 가 되살아나면 **통째로 건너뛰어 샌다**.
  #   🔴 처음 세운 ③ 벡터(`/*M!999999 CREATE EVENT zz */ … INSERT …`)는 **①이 이미 잡아** 되돌림으로 빨개지지 않았다
  #     — 그래서 **③ 만 지키는 꼴로 다시 세웠다**(명세서 §5 ⒞ · 지시서 §2 의 축이 좁았던 자리).
  @{ N = 'Y11 (③) CREATE EVENT 몸에 VALUES( 만 (데이터 동사 0 · 대조 셈이 홀로 본다)'; E = 'BLOCK'; G = '4'; R = '대조 셈 어긋남';  M = 'IN (SELECT a FROM (VALUES (1),(2)) v);';  D = 0; T = { param($s) Add-Tail $s ('CREATE EVENT ' + (Tbl 'zz_y11') + ' ON SCHEDULE EVERY 1 HOUR DO SELECT 1 FROM ' + (Tbl 'common_codes') + ' WHERE ' + (Tbl 'id') + ' IN (SELECT a FROM (VALUES (1),(2)) v);') } }
  # ⒟ 자가 방어 축 — 표지 글자를 **위조**해 넣는 꼴(지시서 §3 ⒎). 정상 SQL 엔 `0x01`·`0x02` 가 없다.
  @{ N = 'Y12 (①⒎) 조건부 영역 표지 글자 위조 (자가 방어)'; E = 'BLOCK'; G = '2'; R = '표지 글자';  M = 'CREATE TRIGGER zzmk';  D = 0; T = { param($s) Add-Tail $s ([char]1 + ' CREATE TRIGGER zzmk ' + [char]2 + ' INSERT INTO ' + (Tbl 'employees') + ' (' + (Tbl 'id') + ') VALUES (9312);') } }
  # ⒠ 🔴 PASS 축 — **거짓 차단 감시용.** 이 칸이 빨개지면 고침 18 이 출하를 세운 것이다(이 문이 넉 달 죽은 뿌리가 거짓 차단이다).
  @{ N = 'Y13 (PASS) 적법 프로시저 몸의 employees INSERT (루틴 몸 면제가 살아 있나)'; E = 'PASS'; G = ''; R = '';  M = 'CREATE PROCEDURE `zz_y13`() BEGIN INSERT INTO `employees`';  D = 0; T = { param($s) Add-Tail $s ('CREATE PROCEDURE ' + (Tbl 'zz_y13') + '() BEGIN INSERT INTO ' + (Tbl 'employees') + ' (' + (Tbl 'id') + ') VALUES (9313); END;') } }
  @{ N = 'Y14 (PASS) 적법 CALL — 프로시저가 프로시저를 부름 · 데이터 0 (`CALL` 다 막기 아님)'; E = 'PASS'; G = ''; R = '';  M = 'CREATE PROCEDURE `zz_y14b`() BEGIN SET @zzy14=1; END;';  D = 0; T = { param($s) Add-Tail $s ('CREATE PROCEDURE ' + (Tbl 'zz_y14') + '() BEGIN CALL zz_y14b(); END;' + "`nCREATE PROCEDURE " + (Tbl 'zz_y14b') + '() BEGIN SET @zzy14=1; END;') } }

  # ── 🔴 고침 19 (2026-11-30 · 지시서 §2 ⓘ) — **묶음에 칸이 없던 축**에 칸을 세운다 ──
  #   🔴 왜 이 묶음이 오늘 두 번이나 「전건 초록」인 채 P0 을 놓쳤나:
  #     ⒜ 구현 벡터 18칸 전건 초록인데 **묶음 181칸**이 거짓 차단 2칸을 잡았고
  #     ⒝ 묶음 181칸 전건 초록인데 **[3-V]** 가 P0-S 를 잡았다 — 🔴 **그 꼴의 칸이 0개**였기 때문이다.
  #   ⇒ 「전건 초록」을 닫힘의 근거로 쓰지 않는다. 먼저 **「그 꼴의 칸이 있나」**를 세운다(지시서 §5 ⒈).
  #   축 ⒜ = 동사와 값 꼴이 **몫 경계로 갈린** 혼입(`X01`~`X04` · 바닥 판에서 막던 것이 머리 판에서 샜다)
  #   축 ⒝ = `--*/` 표지 축(`X07` · [4] 가 찾은 제3의 자리 `:277`)
  #   축 ⒞ = 거짓 차단 되돌림(`X05`·`X06` = **PASS 여야 한다**)
  #   축 ⒟ = 합계 빚으로 메우는 꼴(`X08` · 짝 맞추기가 홀로 지키는 칸)
  #   축 ⒠ = 차단 사유 글의 표 이름(`X09` · 사람이 엉뚱한 표를 뒤지지 않게)
  @{ N = 'X01 (G) 허용 표 SET 빚 1 + 몫 경계로 쪼갠 employees 혼입 (바닥 판 BLOCK 이고 고침 18 PASS 였다)'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = ('INSERT INTO ' + (Tbl 'employees') + ' /*M!999999 (' + (Tbl 'id') + ') VALUES (99902) */;');  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'common_codes') + ' SET ' + (Tbl 'id') + '=99901;' + "`nINSERT INTO " + (Tbl 'employees') + ' /*M!999999 (' + (Tbl 'id') + ') VALUES (99902) */;') } }
  @{ N = 'X02 (G) 빚 2 + 쪼갠 employees 2건 (빚으로 임의 개수를 통과시킨 꼴)'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = ('INSERT INTO ' + (Tbl 'employees') + ' /*M!999999 (' + (Tbl 'id') + ') VALUES (99906) */;');  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'common_codes') + ' SET ' + (Tbl 'id') + '=99903;' + "`nINSERT INTO " + (Tbl 'common_codes') + ' SET ' + (Tbl 'id') + '=99904;' + "`nINSERT INTO " + (Tbl 'employees') + ' /*M!999999 (' + (Tbl 'id') + ') VALUES (99905) */;' + "`nINSERT INTO " + (Tbl 'employees') + ' /*M!999999 (' + (Tbl 'id') + ') VALUES (99906) */;') } }
  @{ N = 'X03 (G) 빚을 SELECT 꼴로 사고 쪼갠 employees (값 꼴이 VALUES 괄호보다 넓은 자리)'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = ('INSERT INTO ' + (Tbl 'employees') + ' /*M!999999 (' + (Tbl 'id') + ') VALUES (99907) */;');  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'common_codes') + ' SELECT * FROM ' + (Tbl 'common_codes') + ' WHERE 1=0;' + "`nINSERT INTO " + (Tbl 'employees') + ' /*M!999999 (' + (Tbl 'id') + ') VALUES (99907) */;') } }
  @{ N = 'X04 (G 대조군) 빚 1 + 쪼개지 않은 employees 한 줄 (양쪽 판 BLOCK — 장치가 다 막는 게 아님)'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = ('INSERT INTO ' + (Tbl 'employees') + ' (' + (Tbl 'id') + ') VALUES (99909);');  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'common_codes') + ' SET ' + (Tbl 'id') + '=99908;' + "`nINSERT INTO " + (Tbl 'employees') + ' (' + (Tbl 'id') + ') VALUES (99909);') } }
  @{ N = 'X05 (G 대조군 · PASS) 허용 표 SET 한 줄만 (빚 줄 자체는 적법 — 양쪽 판 PASS)'; E = 'PASS'; G = ''; R = '';  M = ('INSERT INTO ' + (Tbl 'common_codes') + ' SET ' + (Tbl 'id') + '=99910;');  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'common_codes') + ' SET ' + (Tbl 'id') + '=99910;') } }
  @{ N = 'X06 (J-a · PASS) 허용 표 데이터 문장이 쪼개진 꼴 ([3-V] P1-S 거짓 차단 신설 — 되돌림 칸)'; E = 'PASS'; G = ''; R = '';  M = ('INSERT INTO ' + (Tbl 'common_codes') + ' /*M!999999 (' + (Tbl 'id') + ') VALUES (99911) */;');  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'common_codes') + ' /*M!999999 (' + (Tbl 'id') + ') VALUES (99911) */;') } }
  @{ N = 'X07 (I-b) 줄끝 주석 가름이 표지에 걸리는 제3의 자리 ([4] P1-1 · 이 축에 칸이 0개였다)'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = ('/*!50003 SELECT 1 --*/ INSERT INTO ' + (Tbl 'employees') + ' (' + (Tbl 'id') + ') VALUES (99912);');  D = 0; T = { param($s) Add-Tail $s ('/*!50003 SELECT 1 --*/ INSERT INTO ' + (Tbl 'employees') + ' (' + (Tbl 'id') + ') VALUES (99912);') } }
  @{ N = 'X08 (H) 허용 표 빚 1 + CREATE EVENT 몸 값 꼴 — 합계 비교를 빚으로 메운 꼴 (짝 맞추기가 홀로 지킨다)'; E = 'BLOCK'; G = '4'; R = '짝 없는 값 꼴';  M = 'zz_x08';  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'common_codes') + ' SET ' + (Tbl 'id') + '=99913;' + "`nCREATE EVENT " + (Tbl 'zz_x08') + ' ON SCHEDULE EVERY 1 HOUR DO SELECT 1 FROM ' + (Tbl 'common_codes') + ' WHERE ' + (Tbl 'id') + ' IN (SELECT a FROM (VALUES (1),(2)) v);') } }
  @{ N = 'X09 (J-b) 쪼갠 문장의 표 이름 — 사유 글에 into 가 아니라 못 읽음·실제 표가 적히나'; E = 'BLOCK'; G = '4'; R = '이름을 읽지 못함';  M = ('INSERT INTO /*M!999999 ' + (Tbl 'employees') + ' */ (' + (Tbl 'id') + ') VALUES (99914);');  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO /*M!999999 ' + (Tbl 'employees') + ' */ (' + (Tbl 'id') + ') VALUES (99914);') } }
  # 🔴 고침 19 — CTO [5] 조건 ④·⑦ (2026-12-01 · 지시서 §2 ⒠·⒟ · 기대값 정본 = PM 결재 `20261201_PM결재_고침19_묶음신설7칸_기대값.md` §1 표 + §5 ⒜)
  #   왜 더하나: [4] 작업리뷰서 §5 새-ㄱ·새-ㄴ 이 **칸이 0개인 축 둘**을 찾았다 ⇒ 전건 초록이 그 둘의 받침이 못 됐다.
  #     축 ⒡ = 값 꼴 구성자(`(VALUES (1),(2))`)가 든 **비(非)데이터 문장** — `X10`·`X11`.
  #            🔴 바닥·고침18 은 **통과시켰고** 고침19 가 처음 막는다(고침19 명세서 §12 ⒐ 의 「세 판 모두 막는다」가 반증됐다).
  #            대조군 `v02`(같은 꼴을 **빚 없이**)는 세 판 모두 BLOCK ⇒ **빚 유무가 축**이라 `CREATE TABLE`·`CREATE VIEW` 를 **따로** 센다.
  #     축 ⒢ = 한 문장의 **두 몫에 값 꼴이 함께** 있는 꼴 — `X12`. 고침18 BLOCK → 고침19 PASS = 🔴 **이 판의 유일한 약화**.
  #            까닭은 `$crossNet` 셈 **단위**다(바닥 문장 / 고침18 몫 / 고침19 문장) — 고침18 만 몫 단위 수를 문장 단위 `$insertCount` 와 견줬다.
  #            ⇒ 그 BLOCK 은 결함의 부산물이고 고침19 는 바닥 단위로 돌아온 것이다. 🔴 **봉인이 아니라 감시칸**이다(반증 조건 = PM 결재 §3).
  #     축 ⒣ = 🔴 **그 PASS 를 떠받치는 그물 자체** — `X12G`(CTO 조건 ⑦ 이 더한 칸).
  #            그물 = 「숨긴 몫에 데이터 동사를 넣으면 그 표가 `$dataTables` 에 들어가 **허용 밖 표로 막힌다**」.
  #            🔴 종전 그 그물을 지키는 묶음 칸이 **0개**였고 받침이 [4] 의 일회성 probe(`t01`·`t09`)에만 있었다
  #            ⇒ 그물이 느슨해지는 날 묶음은 **전건 초록인 채 구멍이 열린다**. 🔴 `X12` 와 `X12G` 는 한 쌍이고 **따로 넣지 않는다**.
  #   🔴 세 판 실측(2026-12-01 · 인자 0 · DB 안 씀 · 바닥 `32467940` / 고침18 `a9ec9ba3` / 고침19 `d3cac0f7`):
  #     `X10` PASS/PASS/BLOCK · `X11` PASS/PASS/BLOCK · `X12` PASS/BLOCK/PASS · `X12G` BLOCK/BLOCK/BLOCK
  #     🔴 `X12G` 의 **사유가 판마다 다르다** — 바닥 「허용 밖 표」 · 고침18 「대조 셈 어긋남」 · 고침19 「허용 밖 표」.
  #       ⇒ 고침18 은 **다른 검사가 가려서** 막았다. 이 칸이 재려는 그물(허용 밖 표)은 **바닥·고침19 에서만 그 사유로 선다**.
  @{ N = 'X10 (F) 허용 표 빚 1 + CREATE TABLE … ENGINE=InnoDB AS SELECT FROM (VALUES (1),(2)) — 값 꼴 품은 비데이터 문장 ([4] 새-ㄱ v03 · 바닥·18 PASS 였다)'; E = 'BLOCK'; G = '4'; R = '짝 없는 값 꼴';  M = ('CREATE TABLE ' + (Tbl 'zz_x10') + ' ENGINE=InnoDB AS SELECT a FROM (VALUES (1),(2)) v;');  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'common_codes') + ' SET ' + (Tbl 'id') + '=99920;' + "`nCREATE TABLE " + (Tbl 'zz_x10') + ' ENGINE=InnoDB AS SELECT a FROM (VALUES (1),(2)) v;') } }
  @{ N = 'X11 (F) 허용 표 빚 1 + CREATE VIEW … AS SELECT FROM (VALUES (1),(2)) — 같은 집안 · 머리 낱말만 다름 ([4] 새-ㄱ v01)'; E = 'BLOCK'; G = '4'; R = '짝 없는 값 꼴';  M = ('CREATE VIEW ' + (Tbl 'zz_x11') + ' AS SELECT a FROM (VALUES (1),(2)) v;');  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'common_codes') + ' SET ' + (Tbl 'id') + '=99921;' + "`nCREATE VIEW " + (Tbl 'zz_x11') + ' AS SELECT a FROM (VALUES (1),(2)) v;') } }
  @{ N = 'X12 (G · PASS · 감시칸) 한 문장 두 몫에 값 꼴 + 데이터 동사 ([4] 새-ㄴ v04 · 고침18 BLOCK → 19 PASS · 반증 조건 = PM 결재 §3)'; E = 'PASS'; G = ''; R = '';  M = ('INSERT INTO ' + (Tbl 'common_codes') + ' (' + (Tbl 'id') + ') VALUES (99930) /*M!999999 UNION SELECT * FROM (VALUES (1)) v */;');  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'common_codes') + ' (' + (Tbl 'id') + ') VALUES (99930) /*M!999999 UNION SELECT * FROM (VALUES (1)) v */;') } }
  @{ N = 'X12G (H) 같은 v04 꼴인데 허용 밖 표 — 🔴 X12 의 PASS 를 떠받치는 그물 (CTO 조건 ⑦ · 이 칸이 빨개지는 날 X12 는 즉시 P0)'; E = 'BLOCK'; G = '4'; R = '허용 밖 표';  M = ('INSERT INTO ' + (Tbl 'employees') + ' (' + (Tbl 'id') + ') VALUES (99931) /*M!999999 UNION SELECT * FROM (VALUES (1)) v */;');  D = 0; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'employees') + ' (' + (Tbl 'id') + ') VALUES (99931) /*M!999999 UNION SELECT * FROM (VALUES (1)) v */;') } }
)

# ── 🔴 고침 15 칸 H — 2부: 깃발 「뒤 겹」에 칸을 세운다 ──
#   왜 2부가 따로 있나: 1부의 칸은 **게이트 전부가 살아 있는 판**에서만 돈다. 그래서 앞 겹이 먼저 막으면
#   뒤 겹에 잡는 칸이 **0개여도** 묶음은 초록이다 — [3-V]·PM 이 미종료 백틱으로 실측한 그 자리다
#   (BASE 0/120 · 앞 겹 내림 1/119 · 🔴 **뒤 겹 내림 0/120** · 두 겹 동시 1/119 ⇒ 뒤 겹은 장식이었다).
#   ⇒ 2부는 `H` 에 적은 **앞 겹 한 줄을 주석 처리한 게이트 사본**으로 돌려, 뒤 겹이 실제로 막는지 센다.
#     기대 게이트 번호를 `3·4` 로 적으므로 「아무 게이트나 막으면 초록」이 되지 않는다.
#   깃발 5종 전부를 센다(고침 14 는 넷을 「두 겹」으로 적고 **하나도 안 재봤다**).
$cases2 = @(
  @{ N = 'H01 뒤 겹 — 미종료 블록 주석 (앞 겹 끔)'; E = 'BLOCK'; G = '3·4'; R = '미종료 블록 주석';  M = '/*!40000 SET @zzprobe=1';  D = 0;
     H = 'if ($script:sqlUnterminatedComment) { throw "  ❌ 게이트2';  T = { param($s) Add-Tail $s '/*!40000 SET @zzprobe=1' } }
  @{ N = 'H02 뒤 겹 — 미종료 문자열 (앞 겹 끔)'; E = 'BLOCK'; G = '3·4'; R = '닫히지 않은 문자열';  M = 'zz_open2';  D = 0;
     H = 'if ($script:sqlUnterminated) { throw "  ❌ 게이트2';  T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_open2') + ' (' + (Tbl 'id') + ' int COMMENT ' + $Q + 'not closed) ENGINE=InnoDB;') } }
  @{ N = 'H03 뒤 겹 — 열린 덩이 BEGIN 짝 (앞 겹 끔)'; E = 'BLOCK'; G = '3·4'; R = '열린 덩이';  M = 'zz_t9';  D = 0;
     H = 'if ($script:sqlDepthLeft -gt 0) { throw "  ❌ 게이트2';  T = { param($s) Add-Tail $s ('/*!50003 CREATE*/ /*!50003 TRIGGER ' + (Tbl 'zz_t9') + ' AFTER INSERT ON ' + (Tbl 'items') + ' FOR EACH ROW BEGIN SET @a=1; */;;') } }
  @{ N = 'H04 뒤 겹 — 미종료 백틱 (앞 겹 끔 · [3-V] 가 0/120 으로 잡은 자리)'; E = 'BLOCK'; G = '3·4'; R = '미종료 백틱';  M = 'SELECT `y';  D = 0;
     H = 'if ($script:sqlUnterminatedBacktick) { throw "  ❌ 게이트2';  T = { param($s) Add-Tail $s ('SELECT ' + $BT + "y`nINSERT INTO " + (Tbl 'users') + ' SET id=1, tenant_id=' + $Q + 't-real-005' + $Q + ';') } }
  @{ N = 'H05 뒤 겹 — 읽을 수 없는 조건부 구문 (고침 15 의 새 깃발)'; E = 'BLOCK'; G = '3·4'; R = '조건부 실행 구문';  M = '/*M!999999 /* */';  D = 0;
     H = 'if ($script:sqlCondUnreadable) { throw "  ❌ 게이트2';  T = { param($s) Add-Tail $s ('/*M!999999 /* */' + "`nINSERT INTO " + (Tbl 'users') + ' SET id=1, tenant_id=' + $Q + 't-real-006' + $Q + ";`n/* pad */") } }
)

# ── 돌리기 ──
# 🔴 고침 15 — 1부(게이트 그대로) + 2부(칸 H · 앞 겹 끈 사본)를 **한 묶음으로** 센다(더하기만 · 기존 칸 손 0).
# ⬛ [낡은 줄 · 고침 15 전 · 1부만 셌다 — 줄 그대로 보존]
# ⬛ $pad  = ($cases | ForEach-Object { $_.N.Length } | Measure-Object -Maximum).Maximum
# ⬛ $wantPass  = @($cases | Where-Object { $_.E -eq 'PASS' }).Count
# ⬛ $wantBlock = @($cases | Where-Object { $_.E -eq 'BLOCK' }).Count
# ⬛ Write-Host ("출하 DDL 게이트 변이 묶음 — {0} 건 (PASS 기대 {1} · BLOCK 기대 {2} · 게이트 블록 = build-installer-universal.ps1 {3} ~ {4} 행)" -f $cases.Count, $wantPass, $wantBlock, $fromLine, ($toLine - 1)) -ForegroundColor Cyan
# ⬛ foreach ($c in $cases) {
$allCases = @($cases) + @($cases2)
if ($Only -ne '') { $allCases = @($allCases | Where-Object { $_.N -match $Only }) }
if ($allCases.Count -eq 0) { throw ("돌릴 칸이 없다(-Only '{0}' 에 맞는 이름이 0개)." -f $Only) }
$pad  = ($allCases | ForEach-Object { $_.N.Length } | Measure-Object -Maximum).Maximum
$bad  = 0
$dev  = 0
$seq  = 0
$wantPass  = @($allCases | Where-Object { $_.E -eq 'PASS' }).Count
$wantBlock = @($allCases | Where-Object { $_.E -eq 'BLOCK' }).Count
Write-Host ''
Write-Host ("출하 DDL 게이트 변이 묶음 — {0} 건 (1부 {1} + 칸H 2부 {2} · PASS 기대 {3} · BLOCK 기대 {4} · 게이트 블록 = build-installer-universal.ps1 {5} ~ {6} 행)" -f $allCases.Count, $cases.Count, $cases2.Count, $wantPass, $wantBlock, $fromLine, ($toLine - 1)) -ForegroundColor Cyan
if ($Only -ne '') { Write-Host ("⚠️  부분 실행 — -Only '{0}' · 합격 표지를 OK~ 로 찍는다(전건 판정에 쓰지 말 것)." -f $Only) -ForegroundColor Yellow }
Write-Host ''
foreach ($c in $allCases) {
    $seq++
    # 🔴 고침 12 — 변이가 **실제로 들어갔나** 먼저 센다(돌려서 초록을 받는 것이 바로 사고였다)
    $script:lastTail    = ''
    $script:lastTouched = 0
    $applyWhy = @()
    $variant  = $null
    try { $variant = & $c.T $baseSql }
    catch {
        $applyWhy += ('변형 장치가 터졌다: ' + ($_.Exception.Message -replace '\s+', ' '))
    }
    if ($null -ne $variant) {
        if ($c.N.StartsWith('P01')) {
            if ($variant -ne $baseSql) { $applyWhy += '정본 사례인데 글이 정본과 다르다' }
        }
        elseif ($variant -eq $baseSql) { $applyWhy += '변이 안 들어감(글이 정본과 같다)' }
        # 🔴 고침 13 ([4] §5 E6 · PM 지시 E) — `M` 이 비면 **세운다.** [4] 가 「`M` 만 비우면 변이 적용 대조가 그대로 초록」을 재현했다.
        #   빈 `M` 이 허용되는 칸은 `P01`(정본 그대로 · 변이가 없는 것이 사례 자체) 하나뿐이다.
        if ($c.M -eq '' -and (-not $c.N.StartsWith('P01'))) { $applyWhy += '표지 글자(M)가 비었다 — M 은 벡터 글자로 적는다(빈 M 은 P01 정본 사례만)' }
        if ($c.M -ne '' -and (-not $variant.Contains($c.M))) { $applyWhy += ('표지 글자가 변이 본문에 없다: ' + $c.M) }
        if ($script:lastTail -ne '' -and (-not $variant.Contains($script:lastTail))) { $applyWhy += '덧붙인 꼬리가 변이 본문에 없다' }
        if ($script:lastTouched -ne $c.D) { $applyWhy += ('지우기·감추기 줄 수 어긋남(기대 {0} ≠ 실측 {1})' -f $c.D, $script:lastTouched) }
    }
    if ($applyWhy.Count -gt 0) {
        $bad++
        Write-Host ("[{0,2}] {1} {2} 기대={3} 실측=변이미적용 · {4}" -f $seq, '어긋남', $c.N.PadRight($pad), $c.E, ($applyWhy -join ' · ')) -ForegroundColor Red
        continue
    }
    # 🔴 고침 15 칸 H — `H` 가 있는 칸은 **앞 겹 한 줄을 끈 게이트 사본**으로 돌린다(게이트 파일은 손 0 · 사본만).
    #   사본 만들기가 터지면(닻을 못 찾거나 두 곳이면) 그 칸은 「어긋남」으로 세운다 — 조용히 지나면 그게 바로 거짓 초록이다.
    $gateText = ''
    if ($c.ContainsKey('H')) {
        try { $gateText = New-GateWithoutLine $c.H }
        catch {
            $bad++
            Write-Host ("[{0,2}] {1} {2} 기대={3} 실측=앞겹중립화 실패 · {4}" -f $seq, '어긋남', $c.N.PadRight($pad), $c.E, ($_.Exception.Message -replace '\s+', ' ')) -ForegroundColor Red
            continue
        }
    }
    $res = Invoke-Gate -Body $variant -GateText $gateText
    $got = if ($res.Pass) { 'PASS' } elseif ($res.Device) { '장치오류' } else { 'BLOCK' }
    $ok  = ($got -eq $c.E)
    if ($res.Device) { $dev++ }
    $gateWhy = @()
    # 🔴 고침 12 — BLOCK 은 **어느 게이트가 어느 사유로** 막았는지까지 맞아야 OK(종전은 아무 게이트나 막으면 초록)
    if ($ok -and $c.E -eq 'BLOCK') {
        $want = '게이트' + $c.G + ' 실패'
        if (-not $res.Msg.Contains($want)) { $ok = $false; $gateWhy += ('기대 게이트 어긋남(' + $want + ' 이어야 한다)') }
        if ($c.R -ne '' -and (-not $res.Msg.Contains($c.R))) { $ok = $false; $gateWhy += ('기대 사유 어긋남(' + $c.R + ' 이어야 한다)') }
    }
    if (-not $ok) { $bad++ }
    # 🔴 고침 15 — 부분 실행(`-Only`)이면 합격 표지를 `OK~` 로 찍는다. 판정 grep(`'\]\s+OK\s'`)에 부분 실행이 섞이지 않게 하려는 것이다.
    # ⬛ [낡은 줄 · 고침 15 전] $mark = if ($ok) { 'OK    ' } else { '어긋남' }
    $mark = if ($ok) { if ($Only -ne '') { 'OK~   ' } else { 'OK    ' } } else { '어긋남' }
    $col  = if ($ok) { 'Green' } else { 'Red' }
    $why  = if (-not $res.Pass) { ' · ' + $res.Msg.Substring(0, [Math]::Min(90, $res.Msg.Length)) } else { '' }
    if ($gateWhy.Count -gt 0) { $why = ' · ' + ($gateWhy -join ' · ') + $why }
    Write-Host ("[{0,2}] {1} {2} 기대={3}/{4} 실측={5}{6}" -f $seq, $mark, $c.N.PadRight($pad), $c.E, $c.G, $got, $why) -ForegroundColor $col
}
Write-Host ''
# ⬛ [낡은 줄 · 고침 15 전 · 끝 글이 1부 수(`$cases.Count`)만 적었다 — 두 줄 그대로 보존]
# ⬛     Write-Host ("❌ 변이 묶음 어긋남 {0} 건 · 장치오류 {1} 건 / {2} — 고침이 앞 판에서 막던 꼴을 되돌려 열었거나, 적법 DDL 을 거짓 차단하거나, 변이가 안 들어갔다." -f $bad, $dev, $cases.Count) -ForegroundColor Red
# ⬛ Write-Host ("✅ 변이 묶음 {0}/{0} 기대대로 — 기대 게이트 번호·기대 사유·변이 적용까지 대조 · 되돌림 0 · 거짓 차단 0 · 장치오류 0" -f $cases.Count) -ForegroundColor Green
if ($bad -gt 0 -or $dev -gt 0) {
    Write-Host ("❌ 변이 묶음 어긋남 {0} 건 · 장치오류 {1} 건 / {2} — 고침이 앞 판에서 막던 꼴을 되돌려 열었거나, 적법 DDL 을 거짓 차단하거나, 변이가 안 들어갔다." -f $bad, $dev, $allCases.Count) -ForegroundColor Red
    exit 1
}
if ($Only -ne '') {
    Write-Host ("⚠️  부분 실행 {0}/{0} 기대대로 — -Only '{1}' · **전건 판정이 아니다**(전건은 인자 없이 돌린다)." -f $allCases.Count, $Only) -ForegroundColor Yellow
    exit 0
}
Write-Host ("✅ 변이 묶음 {0}/{0} 기대대로 (1부 {1} + 칸H 2부 {2}) — 기대 게이트 번호·기대 사유·변이 적용·뒤 겹까지 대조 · 되돌림 0 · 거짓 차단 0 · 장치오류 0" -f $allCases.Count, $cases.Count, $cases2.Count) -ForegroundColor Green
exit 0
