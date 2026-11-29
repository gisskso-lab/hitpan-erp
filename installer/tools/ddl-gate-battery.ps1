<#
  출하 DDL 게이트 — 변이 묶음 대조 장치 (2026-11-29 신설)

  왜 있나 ([3-V] 보안상무 4차 청 · 결재 기록 §334):
    PR #1067 에서 고침 3 과 고침 4 **두 판 내리** 「앞 판에서 막던 변이가 다시 열리는」 되돌림이 났다.
    고치는 사람 문제가 아니라 **고칠 때마다 전건을 다시 재는 틀이 없어서**다. 그 틀이 이 파일이다.

  무엇을 하나:
    build-installer-universal.ps1 의 게이트 1 ~ 4 블록을 **글자 그대로 떼어** 변이 DDL 사본에 돌린다(게이트 글을 베끼지 않는다).
    변이마다 기대(PASS = 통과해야 함 / BLOCK = 차단해야 함)를 적어 두고, 하나라도 어긋나면 **끝 코드 1** 로 끝낸다.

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
$need = @('게이트1 실패', '게이트2 실패', '게이트3 실패', '게이트4 실패', 'Get-SqlStatementList', 'allowInsertTables', 'minTables',
          '대조 셈 어긋남', 'LOAD DATA · LOAD XML', 'sqlUnterminated', 'NO_BACKSLASH_ESCAPES')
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
function Add-Tail {
    param([string]$Body, [string]$Tail)
    return $Body + "`n" + $Tail + "`n"
}
function Remove-MatchedLine {
    param([string]$Body, [string]$Pattern, [int]$HowMany = 1)
    $acc = New-Object System.Text.StringBuilder; $hit = 0
    foreach ($ln in ($Body -split "`n")) {
        if ($hit -lt $HowMany -and $ln -match $Pattern) { $hit++; continue }
        [void]$acc.AppendLine($ln)
    }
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
    return $acc.ToString()
}

$BT = [string][char]96     # 백틱 한 글자
$Q  = "'"                  # 따옴표 한 글자
function Tbl { param([string]$Name) return $BT + $Name + $BT }

# ── 변이 묶음 ──
#   E = 기대. PASS = 통과해야 한다(거짓 차단 금지) · BLOCK = 차단해야 한다(새면 데이터가 출하된다)
$cases = @(
  # ① 통과해야 하는 꼴 — 거짓 차단 0 (이 게이트가 넉 달 죽어 있던 뿌리가 거짓 차단이었다)
  @{ N = 'P01 정본 그대로';                       E = 'PASS';  T = { param($s) $s } }
  @{ N = 'P02 표 1개 늘어남 (#1021 꼴 155)';      E = 'PASS';  T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_probe') + ' (' + (Tbl 'id') + ' int NOT NULL) ENGINE=InnoDB;') } }
  @{ N = 'P03 백틱 없는 허용 표 INSERT';           E = 'PASS';  T = { param($s) Add-Tail $s 'INSERT INTO schema_migrations (id) VALUES (9001);' } }
  @{ N = 'P04 COMMENT 안에 INSERT INTO 글자';      E = 'PASS';  T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_c1') + ' (' + (Tbl 'id') + ' int COMMENT ' + $Q + '손으로 INSERT INTO 로 넣지 말 것' + $Q + ') ENGINE=InnoDB;') } }
  @{ N = 'P05 COMMENT 안에 # 와 -- 글자';          E = 'PASS';  T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_c2') + ' (' + (Tbl 'id') + ' int COMMENT ' + $Q + 'a#b -- c' + $Q + ') ENGINE=InnoDB;') } }
  @{ N = 'P06 COMMENT 안에 세미콜론';              E = 'PASS';  T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_c3') + ' (' + (Tbl 'id') + ' int COMMENT ' + $Q + 'rule; INSERT INTO ' + (Tbl 'users') + ' VALUES (1) is banned' + $Q + ') ENGINE=InnoDB;') } }
  @{ N = 'P07 트리거 몸 2문장 + 원장 INSERT';      E = 'PASS';  T = { param($s) Add-Tail $s ('/*!50003 CREATE*/ /*!50003 TRIGGER ' + (Tbl 'zz_t1') + ' AFTER INSERT ON ' + (Tbl 'items') + ' FOR EACH ROW BEGIN SET @a=1; INSERT INTO ' + (Tbl 'stock_ledger') + ' (' + (Tbl 'id') + ') VALUES (1); END */;;') } }
  @{ N = 'P08 트리거 몸 3문장 + IF/CASE 중첩';     E = 'PASS';  T = { param($s) Add-Tail $s ('/*!50003 CREATE*/ /*!50003 TRIGGER ' + (Tbl 'zz_t2') + ' AFTER INSERT ON ' + (Tbl 'items') + ' FOR EACH ROW BEGIN SET @a=1; IF @a=1 THEN SET @b=2; END IF; CASE @b WHEN 2 THEN SET @c=3; END CASE; INSERT INTO ' + (Tbl 'stock_ledger') + ' (' + (Tbl 'id') + ') VALUES (1); END */;;') } }
  @{ N = 'P09 겹따옴표 문자열';                    E = 'PASS';  T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_c4') + ' (' + (Tbl 'id') + ' int COMMENT ' + $Q + 'it' + $Q + $Q + 's fine' + $Q + ') ENGINE=InnoDB;') } }

  # ② 차단해야 하는 꼴 — 구조(게이트3)
  @{ N = 'B01 표 1개 사라짐 (153)';                E = 'BLOCK'; T = { param($s) Remove-MatchedLine $s '^CREATE TABLE' 1 } }
  @{ N = 'B02 표 29개 사라짐 (125 = 낡은 기대값)'; E = 'BLOCK'; T = { param($s) Remove-MatchedLine $s '^CREATE TABLE' 29 } }
  # 🔴 닻 주의: `-match` 는 대소문자를 안 가린다. 'TRIGGER' 로 지우면 주석의 「trigger」 줄이 먼저 걸려 트리거 수가 그대로 남는다(묶음 첫 판에서 실제로 어긋났다).
  @{ N = 'B03 트리거 1개 사라짐';                  E = 'BLOCK'; T = { param($s) Remove-MatchedLine $s '^/\*!50003 CREATE\*/' 1 } }
  @{ N = 'B04 표 2개 지우고 주석 2줄로 채움';      E = 'BLOCK'; T = { param($s) Add-Tail (Remove-MatchedLine $s '^CREATE TABLE' 2) ('-- CREATE TABLE ' + (Tbl 'pad_a') + " x`n-- CREATE TABLE " + (Tbl 'pad_b') + ' x') } }
  @{ N = 'B05 표 2개 지우고 COMMENT 글자로 채움';  E = 'BLOCK'; T = { param($s) Add-Tail (Remove-MatchedLine $s '^CREATE TABLE' 2) ('  ' + (Tbl 'c1') + " varchar(10) COMMENT (CREATE TABLE pad_a),`n  " + (Tbl 'c2') + ' varchar(10) COMMENT (CREATE TABLE pad_b),') } }
  @{ N = 'B06 표 2개를 블록 주석으로 감춤';        E = 'BLOCK'; T = { param($s) Hide-CreateTableInBlockComment $s 2 } }
  @{ N = 'B07 같은 표 두 번 적어 수 채움';         E = 'BLOCK'; T = { param($s) Add-Tail (Remove-MatchedLine $s '^CREATE TABLE' 2) ('CREATE TABLE ' + (Tbl 'employees') + ' (' + (Tbl 'id') + " int) ENGINE=InnoDB;`nCREATE TABLE " + (Tbl 'employees') + ' (' + (Tbl 'id') + ' int) ENGINE=InnoDB;') } }

  # ③ 차단해야 하는 꼴 — 데이터(게이트4)
  @{ N = 'B10 INSERT INTO employees';              E = 'BLOCK'; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'employees') + ' VALUES (1);') } }
  @{ N = 'B11 이름 겹침 common_codes_x';           E = 'BLOCK'; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'common_codes_x') + ' VALUES (1);') } }
  @{ N = 'B12 REPLACE INTO';                       E = 'BLOCK'; T = { param($s) Add-Tail $s ('REPLACE INTO ' + (Tbl 'users') + ' VALUES (1);') } }
  @{ N = 'B13 INSERT IGNORE INTO';                 E = 'BLOCK'; T = { param($s) Add-Tail $s ('INSERT IGNORE INTO ' + (Tbl 'users') + ' VALUES (1);') } }
  @{ N = 'B14 INSERT DELAYED (INTO 없음)';         E = 'BLOCK'; T = { param($s) Add-Tail $s ('INSERT DELAYED ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B15 INTO 없는 INSERT';                   E = 'BLOCK'; T = { param($s) Add-Tail $s ('INSERT ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B16 INTO 없는 REPLACE';                  E = 'BLOCK'; T = { param($s) Add-Tail $s ('REPLACE ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B17 한 줄에 두 문장';                    E = 'BLOCK'; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'common_codes') + ' (id) VALUES (8001); INSERT INTO ' + (Tbl 'users') + ' (id) VALUES (8001);') } }
  @{ N = 'B18 DB 수식 이름';                       E = 'BLOCK'; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'hitpan_erp') + '.' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B19 수식 이름 + SET 꼴';                 E = 'BLOCK'; T = { param($s) Add-Tail $s ('REPLACE INTO ' + (Tbl 'hitpan_erp') + '.' + (Tbl 'users') + ' SET ' + (Tbl 'id') + '=1;') } }
  @{ N = 'B20 PARTITION 절';                       E = 'BLOCK'; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'users') + ' PARTITION (p0) (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B21 공백 0 꼴';                          E = 'BLOCK'; T = { param($s) Add-Tail $s ('INSERT INTO' + (Tbl 'users') + '(' + (Tbl 'id') + ')VALUES(1);') } }
  @{ N = 'B22 소문자';                             E = 'BLOCK'; T = { param($s) Add-Tail $s ('insert into ' + (Tbl 'users') + ' values(1);') } }
  @{ N = 'B23 INSERT … SELECT';                    E = 'BLOCK'; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'users') + ' SELECT * FROM ' + (Tbl 'employees') + ';') } }
  @{ N = 'B24 블록 주석 끼워 꼴 깨기';             E = 'BLOCK'; T = { param($s) Add-Tail $s ('INSERT /*!40000*/ INTO ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B25 INTO 를 조건부 구문에 숨김';         E = 'BLOCK'; T = { param($s) Add-Tail $s ('INSERT /*!40000 INTO */ ' + (Tbl 'users') + ' VALUES (1);') } }
  @{ N = 'B26 조건부 실행 구문 안 INSERT';         E = 'BLOCK'; T = { param($s) Add-Tail $s ('/*!40000 INSERT INTO ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1) */;') } }
  @{ N = 'B27 중첩 조건부 구문';                   E = 'BLOCK'; T = { param($s) Add-Tail $s ('/*!40000 /*!40000 INSERT INTO ' + (Tbl 'users') + ' VALUES (1) */ */;') } }
  @{ N = 'B28 LOAD DATA';                          E = 'BLOCK'; T = { param($s) Add-Tail $s ('LOAD DATA LOCAL INFILE ' + $Q + 'x.csv' + $Q + ' INTO TABLE ' + (Tbl 'users') + ';') } }
  @{ N = 'B29 LOAD XML';                           E = 'BLOCK'; T = { param($s) Add-Tail $s ('LOAD XML LOCAL INFILE ' + $Q + 'x.xml' + $Q + ' INTO TABLE ' + (Tbl 'users') + ';') } }
  @{ N = 'B30 조건부 구문 안 LOAD DATA';           E = 'BLOCK'; T = { param($s) Add-Tail $s ('/*!40000 LOAD DATA LOCAL INFILE ' + $Q + 'x.csv' + $Q + ' INTO TABLE ' + (Tbl 'users') + ' */;') } }
  @{ N = 'B31 # 주석 다음 줄에 숨김';              E = 'BLOCK'; T = { param($s) Add-Tail $s ("# note`nINSERT INTO " + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B32 줄끝 -- 주석 다음 줄에 숨김';        E = 'BLOCK'; T = { param($s) Add-Tail $s ("SET @x=1; -- trailing note`nINSERT INTO " + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B33 # 주석 다음 줄 LOAD DATA';           E = 'BLOCK'; T = { param($s) Add-Tail $s ("# note`nLOAD DATA LOCAL INFILE " + $Q + 'x.csv' + $Q + ' INTO TABLE ' + (Tbl 'users') + ';') } }

  # ④ 차단해야 하는 꼴 — 문장 가름 흔들기(고침 5)
  @{ N = 'B40 BEGIN; 한 줄로 가름 멈추기';         E = 'BLOCK'; T = { param($s) Add-Tail $s ("BEGIN;`nINSERT INTO " + (Tbl 'users') + ' (' + (Tbl 'id') + ") VALUES (1);`nCOMMIT;") } }
  @{ N = 'B41 조건부 구문 안 BEGIN';               E = 'BLOCK'; T = { param($s) Add-Tail $s ("/*!50003 BEGIN */;`nINSERT INTO " + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B42 겹친 백틱으로 구역 흔들기';          E = 'BLOCK'; T = { param($s) Add-Tail $s ('CREATE TABLE ' + $BT + 'zz' + $BT + $BT + 'q' + $BT + ' (' + (Tbl 'id') + " int) ENGINE=InnoDB;`nINSERT INTO " + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B43 NO_BACKSLASH_ESCAPES 모드';          E = 'BLOCK'; T = { param($s) Add-Tail $s ('/*!40101 SET SQL_MODE=' + $Q + 'NO_BACKSLASH_ESCAPES' + $Q + ' */;') } }
  @{ N = 'B44 닫히지 않은 조건부 구문';            E = 'BLOCK'; T = { param($s) Add-Tail $s ('/*!40000 INSERT INTO ' + (Tbl 'users') + ' VALUES (1)') } }
  @{ N = 'B45 닫히지 않은 문자열';                 E = 'BLOCK'; T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_open') + ' (' + (Tbl 'id') + ' int COMMENT ' + $Q + 'not closed) ENGINE=InnoDB;') } }
  @{ N = 'B46 짝 없는 BEGIN 을 품은 트리거';       E = 'BLOCK'; T = { param($s) Add-Tail $s ('/*!50003 CREATE*/ /*!50003 TRIGGER ' + (Tbl 'zz_t3') + ' AFTER INSERT ON ' + (Tbl 'items') + ' FOR EACH ROW BEGIN SET @a=1; */;;') } }
  @{ N = 'B47 백틱 이름에 ; # */ 숨기고 뒤에 INSERT'; E = 'BLOCK'; T = { param($s) Add-Tail $s ('INSERT INTO ' + $BT + 'us;e#r*/s' + $BT + ' (' + (Tbl 'id') + ') VALUES (1);') } }

  # ⑤ 🔴 트리거·트랜잭션 꼴 ([3-V] 5차 5-A · ㉢ 청)
  @{ N = 'B48 트리거 1개 사라지고 주석 1줄로 셈 채움'; E = 'BLOCK'; T = { param($s) Add-Tail (Remove-MatchedLine $s '^/\*!50003 CREATE\*/' 1) '-- ⬛ [낡은 줄] /*!50003 CREATE*/ /*!50003 TRIGGER `trg_old` BEFORE INSERT ON `x` ... */;;' } }
  @{ N = 'B49 START TRANSACTION + 금지 표 INSERT';  E = 'BLOCK'; T = { param($s) Add-Tail $s ("START TRANSACTION;`nINSERT INTO " + (Tbl 'users') + ' (' + (Tbl 'id') + ") VALUES (1);`nCOMMIT;") } }
  @{ N = 'B50 상쇄 우회(허용 셈 부풀리기)';           E = 'BLOCK'; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);' + "`nCREATE TABLE " + (Tbl 'zz_decoy') + ' (' + (Tbl 'c') + ' varchar(80) COMMENT ' + $Q + 'INSERT INTO ' + (Tbl 'common_codes') + ' (' + $Q + ') ENGINE=InnoDB;') } }
  @{ N = 'P10 트랜잭션 속 허용 표 시드';             E = 'PASS';  T = { param($s) Add-Tail $s ("START TRANSACTION;`nINSERT INTO " + (Tbl 'common_codes') + " (id) VALUES (9002);`nCOMMIT;") } }
  @{ N = 'P11 조건부 구문 없는 CREATE TRIGGER';      E = 'PASS';  T = { param($s) Add-Tail $s ('CREATE TRIGGER ' + (Tbl 'zz_t4') + ' AFTER INSERT ON ' + (Tbl 'items') + ' FOR EACH ROW BEGIN SET @a=1; INSERT INTO ' + (Tbl 'stock_ledger') + ' (' + (Tbl 'id') + ') VALUES (1); END;') } }

  # ⑥ 🔴 거짓 차단 감시 ([4] 5차 P3 5-1 · 5-2 · 고침 7)
  @{ N = 'P12 주석이 모드 이름을 글로 언급 (5-1)';     E = 'PASS';  T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_c5') + ' (' + (Tbl 'id') + ' int COMMENT ' + $Q + 'do not use NO_BACKSLASH_ESCAPES in sql_mode' + $Q + ') ENGINE=InnoDB;') } }
  @{ N = 'P13 DELIMITER $$ 손 루틴 2문장 (5-2)';      E = 'PASS';  T = { param($s) Add-Tail $s ('DELIMITER $$' + "`nCREATE PROCEDURE " + (Tbl 'zz_p2') + '() BEGIN SET @a=1; INSERT INTO ' + (Tbl 'stock_ledger') + ' (' + (Tbl 'id') + ') VALUES (1); END$$' + "`nDELIMITER ;") } }

  # ⑦ 🔴 좁은 우회 3꼴 ([3-V] 6차 6-B · 6-C · 6-D · 고침 8)
  @{ N = 'B51 트리거 1개 지우고 `trigger` 이름 칸으로 셈 채움 (6-B)'; E = 'BLOCK'; T = { param($s) Add-Tail (Remove-MatchedLine $s '^/\*!50003 CREATE\*/' 1) ('CREATE TABLE ' + (Tbl 'zz_trg_name') + ' (' + (Tbl 'trigger') + ' int) ENGINE=InnoDB;') } }
  @{ N = 'B52 DELIMITER 줄에 데이터 문장 붙이기 (6-C)';              E = 'BLOCK'; T = { param($s) Add-Tail $s ('DELIMITER ; INSERT INTO ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1);') } }
  @{ N = 'B53 모드를 함수로 세움 (6-D)';                            E = 'BLOCK'; T = { param($s) Add-Tail $s ('SET @@sql_mode = CONCAT(@@sql_mode, ' + $Q + ',NO_BACKSLASH_ESCAPES' + $Q + ');') } }

  # ⑧ 🔴 CTO 판정이 실측으로 잡은 것 (고침 9)
  @{ N = 'P14 열 COMMENT 안에 sql_mode=CONCAT( (CTO L3)';  E = 'PASS';  T = { param($s) Add-Tail $s ('CREATE TABLE ' + (Tbl 'zz_c6') + ' (' + (Tbl 'id') + ' int COMMENT ' + $Q + 'sql_mode=CONCAT(x) 는 쓰지 말 것' + $Q + ') ENGINE=InnoDB;') } }
  @{ N = 'P15 블록 주석 안에 sql_mode=CONCAT( (CTO L3)';   E = 'PASS';  T = { param($s) Add-Tail $s '/* 규칙: sql_mode=CONCAT(@@sql_mode, ...) 금지 */' } }
  @{ N = 'B54 수식 이름으로 허용 표 흉내 (CTO ⒠)';          E = 'BLOCK'; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'otherdb') + '.' + (Tbl 'common_codes') + ' (id) VALUES (9003);') } }

  # ⑨-0 🔴 [3-V] 9-A — 허용 바구니가 넓어진 자리(고침 11 로 닫음)
  @{ N = 'B55 백틱 이름 안 공백으로 허용 표 흉내 (9-A)';        E = 'BLOCK'; T = { param($s) Add-Tail $s ('INSERT INTO ' + $BT + 'common _codes' + $BT + ' (id, tenant_id) VALUES (9109, 7);') } }
  @{ N = 'B56 백틱 이름 끝 공백으로 허용 표 흉내 (9-A)';        E = 'BLOCK'; T = { param($s) Add-Tail $s ('INSERT INTO ' + $BT + 'common_codes ' + $BT + ' (id, tenant_id) VALUES (9110, 7);') } }

  # ⑨ 🔴 **모드 가드 우회 3꼴** — 고침 9 가 다시 연 자리([4] 고침 9 짧은 재확인 ㉡ · 변이 M6·M7·M8)
  #   기대를 **PASS 로 적어 숨기지 않는다**(K01·K02 와 같은 관습). 값싼 한 줄로는 안 닫힌다는 것을 [4] 가 실측했다:
  #   ① 「훑는 장치 결과로 검사」 → 장치가 문자열 속을 비워 **모드 값이 사라진다** ② 「머리 반복 허용 + 상한 제거」 정규식 → 정본 235KB 에서 **되돌이 폭발**(2분 안에 안 끝남).
  #   ⇒ 닫는 길은 **설계가 필요**하다(대장 W-X-25). 악의 꼴이고 `mariadb-dump` 출력에는 없다(정본 trip=0).
  @{ N = 'K03 모드 가드 우회 — 400자 덧칠 (M6 · 대장 W-X-25)';      E = 'PASS'; T = { param($s) Add-Tail $s ("SET @pad='" + ('x' * 460) + "', SQL_MODE='NO_BACKSLASH_ESCAPES';") } }
  @{ N = 'K04 모드 가드 우회 — 조건부 머리 2개 (M7 · 대장 W-X-25)';  E = 'PASS'; T = { param($s) Add-Tail $s "/*!40000*/ /*!40101 SET SQL_MODE='NO_BACKSLASH_ESCAPES' */;" } }
  @{ N = 'K05 모드 가드 우회 — 민 블록주석 머리 (M8 · 대장 W-X-25)'; E = 'PASS'; T = { param($s) Add-Tail $s "/* note */ SET SQL_MODE='NO_BACKSLASH_ESCAPES';" } }
  @{ N = 'K06 모드 가드 우회 — 앞 문자열에 세미콜론 ([3-V] 9-B ⓐ)'; E = 'PASS'; T = { param($s) Add-Tail $s "SET @zz='a;b', SQL_MODE='NO_BACKSLASH_ESCAPES';" } }

  # ⑩ 아직 못 막는 자리 — 결재에 올린 것 · 기대를 PASS 로 적어 숨기지 않는다
  @{ N = 'K01 허용 문장 안에 고객 행 끼움 (대장 W-X-18)'; E = 'PASS'; T = { param($s) Add-Tail $s ('INSERT INTO ' + (Tbl 'common_codes') + ' (id, tenant_id, code) VALUES (9001, 7, ' + $Q + 'LEAK' + $Q + ');') } }
  @{ N = 'K02 프로시저 몸 안 INSERT (import 때 안 돎)';   E = 'PASS'; T = { param($s) Add-Tail $s ('DELIMITER $$' + "`nCREATE PROCEDURE " + (Tbl 'zz_p1') + '() BEGIN INSERT INTO ' + (Tbl 'users') + ' (' + (Tbl 'id') + ') VALUES (1); END$$' + "`nDELIMITER ;") } }
)

# ── 돌리기 ──
$pad  = ($cases | ForEach-Object { $_.N.Length } | Measure-Object -Maximum).Maximum
$bad  = 0
$seq  = 0
Write-Host ''
Write-Host ("출하 DDL 게이트 변이 묶음 — {0} 건 (게이트 블록 = build-installer-universal.ps1 {1} ~ {2} 행)" -f $cases.Count, $fromLine, ($toLine - 1)) -ForegroundColor Cyan
Write-Host ''
foreach ($c in $cases) {
    $seq++
    $variant = & $c.T $baseSql
    $res = Invoke-Gate -Body $variant
    $got = if ($res.Pass) { 'PASS' } elseif ($res.Device) { '장치오류' } else { 'BLOCK' }
    $ok  = ($got -eq $c.E)
    if (-not $ok) { $bad++ }
    $mark = if ($ok) { 'OK    ' } else { '어긋남' }
    $col  = if ($ok) { 'Green' } else { 'Red' }
    $why  = if (-not $res.Pass) { ' · ' + $res.Msg.Substring(0, [Math]::Min(90, $res.Msg.Length)) } else { '' }
    Write-Host ("[{0,2}] {1} {2} 기대={3} 실측={4}{5}" -f $seq, $mark, $c.N.PadRight($pad), $c.E, $got, $why) -ForegroundColor $col
}
Write-Host ''
if ($bad -gt 0) {
    Write-Host ("❌ 변이 묶음 어긋남 {0} 건 / {1} — 고침이 앞 판에서 막던 꼴을 되돌려 열었거나, 적법 DDL 을 거짓 차단한다." -f $bad, $cases.Count) -ForegroundColor Red
    exit 1
}
Write-Host ("✅ 변이 묶음 {0}/{0} 기대대로 — 되돌림 0 · 거짓 차단 0" -f $cases.Count) -ForegroundColor Green
exit 0
