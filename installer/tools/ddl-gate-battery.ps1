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
#>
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
if (($gateBlock -split "`n").Count -lt 80) { throw ("떼어낸 게이트 블록이 너무 짧다({0} 줄) — 닻이 옮겨갔을 가능성이 크다." -f ($gateBlock -split "`n").Count) }
# 🔴 고침 9(CTO L5) — 닻이 **여러 번** 나오면 `SimpleMatch` 첫 줄이 어느 것인지 사람이 모른다 ⇒ 중복이면 세운다.
$fromCnt = @($srcLines | Select-String -SimpleMatch '$backdoorHits = ([regex]').Count
$toCnt   = @($srcLines | Select-String -SimpleMatch 'Copy-Item $dbDumpSrc').Count
if ($fromCnt -ne 1 -or $toCnt -ne 1) { throw ("닻이 하나가 아니다(시작 {0}곳 · 끝 {1}곳) — 어느 블록을 떼었는지 믿을 수 없다." -f $fromCnt, $toCnt) }
$baseSql   = Get-Content $ddlFile -Raw -Encoding UTF8

function Invoke-Gate {
    param([string]$Body)
    $sql = $Body                     # 게이트 블록이 읽는 이름
    try { Invoke-Expression $gateBlock; return @{ Pass = $true; Msg = ''; Device = $false } }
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
  @{ N = 'B27 중첩 조건부 구문';                   E = 'BLOCK'; G = '4';   R = '허용 밖 표';  M = '/*!40000 /*!40000 INSERT INTO `users`';  D = 0; T = { param($s) Add-Tail $s ('/*!40000 /*!40000 INSERT INTO ' + (Tbl 'users') + ' VALUES (1) */ */;') } }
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
  @{ N = 'K05 모드 가드 우회 — 민 블록주석 머리 (M8 · 대장 W-X-25)'; E = 'PASS'; G = ''; R = '';  M = '/* note */ SET SQL_MODE=';  D = 0; T = { param($s) Add-Tail $s "/* note */ SET SQL_MODE='NO_BACKSLASH_ESCAPES';" } }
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
)

# ── 돌리기 ──
$pad  = ($cases | ForEach-Object { $_.N.Length } | Measure-Object -Maximum).Maximum
$bad  = 0
$dev  = 0
$seq  = 0
$wantPass  = @($cases | Where-Object { $_.E -eq 'PASS' }).Count
$wantBlock = @($cases | Where-Object { $_.E -eq 'BLOCK' }).Count
Write-Host ''
Write-Host ("출하 DDL 게이트 변이 묶음 — {0} 건 (PASS 기대 {1} · BLOCK 기대 {2} · 게이트 블록 = build-installer-universal.ps1 {3} ~ {4} 행)" -f $cases.Count, $wantPass, $wantBlock, $fromLine, ($toLine - 1)) -ForegroundColor Cyan
Write-Host ''
foreach ($c in $cases) {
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
    $res = Invoke-Gate -Body $variant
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
    $mark = if ($ok) { 'OK    ' } else { '어긋남' }
    $col  = if ($ok) { 'Green' } else { 'Red' }
    $why  = if (-not $res.Pass) { ' · ' + $res.Msg.Substring(0, [Math]::Min(90, $res.Msg.Length)) } else { '' }
    if ($gateWhy.Count -gt 0) { $why = ' · ' + ($gateWhy -join ' · ') + $why }
    Write-Host ("[{0,2}] {1} {2} 기대={3}/{4} 실측={5}{6}" -f $seq, $mark, $c.N.PadRight($pad), $c.E, $c.G, $got, $why) -ForegroundColor $col
}
Write-Host ''
if ($bad -gt 0 -or $dev -gt 0) {
    Write-Host ("❌ 변이 묶음 어긋남 {0} 건 · 장치오류 {1} 건 / {2} — 고침이 앞 판에서 막던 꼴을 되돌려 열었거나, 적법 DDL 을 거짓 차단하거나, 변이가 안 들어갔다." -f $bad, $dev, $cases.Count) -ForegroundColor Red
    exit 1
}
Write-Host ("✅ 변이 묶음 {0}/{0} 기대대로 — 기대 게이트 번호·기대 사유·변이 적용까지 대조 · 되돌림 0 · 거짓 차단 0 · 장치오류 0" -f $cases.Count) -ForegroundColor Green
exit 0
