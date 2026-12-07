# R1 T-01 실행 전 P16 — 비대화형 `mysql` 리허설(J-3 §3 #1) 원문 기록 · 실측팀 2026-12-07

> 관찰값만 적는다. 맞다 · 틀리다 판정 없음(판정 = 검증팀 · CTO). 설명 `.md` · 질의 `.sql` 고침 0 · 커밋 0(PM 몫).
> 근거: `docs/검증/병렬이슈/20261207_R1_T-01_P16_DESCRIBE대조_J3_CTO판정.md` §2-1 꼴 조건 ① ~ ⑦ · §2-2 볼 것 넷 · §5 확인 필요 · DESCRIBE 원문 `../P16_DESCRIBE/`(README.md · run2_meta.txt)

## 1. 실행 기록

| 칸 | 값 |
|---|---|
| 손 | 실측팀장(보안상무 안철수 관점 · hp-measurer) |
| 일시 | 2026-12-07T20:13:34+09:00 ~ 20:17:58+09:00 (시도마다 `meta.txt` 의 start · end) |
| 자리 | 개발 PC(운영 아님 · #39 닿음 0) · Git Bash · 서버 = 로컬 MariaDB 11.4.10 `127.0.0.1:3306` · 계정 = 개발 계정(비밀번호 = 환경 변수 `MYSQL_PWD` 를 그 명령에만 · 명령줄 · 파일에 없음 · 증거 grep 0) |
| 클라이언트 | 주 = MySQL `mysql.exe Ver 8.4.8 for Win64`(8.4 클라이언트가 MariaDB 에 붙음 — `00_connect` rc 0 · 갈음 불필요) · 견줌 1 회 = MariaDB `mysql.exe 11.4.10 client 15.2`(`07_`) |
| 바탕 | wt94 가지 `docs/20261207-06-R1-P16질의4칸뺌` 머리 `d44bd169` · 질의 sha256 `2d9a45c0d5557110fa9ab1e8a905088f66c3f5613a35ad2c1bb24e4e5f61fc50` · CR 0(`08_/meta.txt`) |
| DB 문장 | `SELECT 1` 류 · `SELECT SLEEP(5)` · `DATABASE()` · `VERSION()` · 일부러 낸 1046(`no_such_tbl_rehearsal`) · 명령줄 없는 DB(`no_such_db_rehearsal`) 뿐 · 쓰기 0 · hitpan_erp 표 읽기 0 · DB 이름 고를 때 `information_schema` |
| 안 한 것 | ssh 0 · 운영 서버 · 운영 DB 0 · 실측 PC 0 · 설치 · 서비스 · 포트 · 설정 파일(my.ini · ~/.my.cnf) 바꿈 0 · `--force` · `--tee` · `--pager` 0 |
| 구동기 | `11_drv.sh`(이 폴더에 사본 · 비밀번호 없음) — 시도 하나 = 폴더 하나(`input.sql` 입력 · `out.txt` 표준 출력 · `err.txt` 표준 오류 · `meta.txt` 명령줄 원문 · 시각 · 끝 코드 · 표본) |
| 덜어 낸 것 | 시도마다 생긴 `tail.pid`(PID 숫자 하나 · 값은 `meta.txt` 에 남음) 는 지움 |

## 2. 볼 것 넷 — 관찰

| # | 볼 것 | 관찰(원문) |
|---|---|---|
| ① | 쿼리마다 출력이 PC 파일에 바로 남나 | **`-n`(`--unbuffered`) 없음**(`01_`): 덧붙인 뒤 16 초 동안 `out.txt` = 0 바이트 · tail 멈춘 뒤에야 74 바이트 한 번에 · **`-n` 있음**(`02_`): 블록 1 덧붙임 +1 초 11 B(`SELECT 1` 결과) → +5 초 37 B(`SLEEP(5)` · `SELECT 2`) · 블록 2 +1 초 48 B → +5 초 74 B — 쿼리마다 늘어남 · `-n -B`(`02b_`) = `02_` 와 출력 바이트 같음(cmp 0) · `-n -v`(`03_`): 같은 때 늘어나고 문장 되울림(`--------------` 사이 문장 글) 붙음 · 선택값 이름 = `-n, --unbuffered  Flush buffer after each query.`(8.4 · 11.4 `--help` 둘 다 · `10_`) |
| ② | 입력 기록이 꼴 조건 ④ 를 채우나 | `01_` ~ `03_` · `02b_`: `input.sql`(PC 입력 파일) = 덧붙인 원 블록과 `cmp` 0 · `08_`(DB 안 부름): 실제 질의를 §2 표 줄 범위 12 덩어리로 `sed -n` 덧붙임(B00 = `sed -n '4s/{시험회사}/리허설시험사/;1,20p'`) → 되돌리기 전 diff = 4 줄 하나뿐(`4c4`) → 4 줄 자리표 되돌림 → 같은 범위 원문과 `cmp` 0 · 656 줄 · CR 0 · 떼인 사이 줄 21 · 79 · … · 601 = 모두 빈 줄 |
| ③ | SQL 오류 하나에 클라이언트가 끝나나(`--force` 없이) | 1046(`04_` 파일 입력 · `05_` · `05b_` tail 꼴): `before_err` 출력 뒤 `ERROR 1046 (3D000) at line 2: No database selected` · 3 줄 `SELECT 2` 안 돎 · 끝 코드 1 · `mysql.exe` 프로세스 0(`05b_` 20:15:53) · **tail 은 남음** → 다음 덧붙임(probe 한 줄) 뒤 3 초 안에 끝남 · probe 줄은 `input.sql` 에 남았으나 안 돎 · 「at line N」 = `input.sql` 줄 번호와 같음 · 명령줄 없는 DB(`06_`): 접속 단계에서 끝(출력 0 · 끝 코드 1) — **코드는 1049 가 아니라 `ERROR 1044 (42000): Access denied … to database 'no_such_db_rehearsal'`**(개발 계정 권한이 좁아 · 1049 자체는 못 봄) |
| ④ | 비대화형 뒤 홈 폴더에 입력 기록 파일이 안 생기나 | 이 PC `%USERPROFILE%` 전 · 후: `.mysql_history` · `.mariadb_history` · `.my.cnf` · `.mylogin.cnf` 모두 없음 · 이름에 history 든 것 = `.bash_history` 하나 그대로 · `MYSQL_HISTFILE` 없음(`09_`) — 🔴 **자리 차이로 못 채움**: Windows 클라이언트는 원래 기록 파일을 쓰지 않으므로 리눅스 서버 쪽 행동의 근거가 못 된다. 설명서 글(안 돌림): MySQL 8.0 Reference Manual §6.5.1.3 mysql Client Logging(https://dev.mysql.com/doc/refman/8.0/en/mysql-logging.html) 「On Unix, mysql writes the statements to a history file. By default, this file is named .mysql_history in your home directory.」 · 「Statements are logged only when executed interactively. Statements are noninteractive, for example, when read from a file or a pipe. It is also possible to suppress statement logging by using the --batch or --execute option.」 · `--batch` 설명(mysql-command-options.html) 「With this option, mysql does not use the history file.」 · 8.4 · 11.4 `--help`: `-B, --batch  Don't use history file.`(`10_`) |

덧 — 끝내는 손: `kill $(cat tail.pid)`(tail 만 멈춤) → 표준 입력 끝 → `mysql` 정상 끝 · 끝 코드 0(`01_` ~ `03_` · `02b_`) · 남은 `mysql.exe` · `tail` 0.

## 3. 꼴 조건 ① ~ ⑦ (J-3 §2-1)

| # | 조건 | 칸 | 근거 |
|---|---|---|---|
| ① | 서버에 가는 것 = `mysql` 한 줄 + 표준 입력 · `--tee` · `--pager` · `>` · `tee` · `script` 0 · 입력에 `tee` · `\T` 0 | **채움(꼴) · ssh 구간 갈음** | 아래 §4 후보의 원격 글 = `mysql …` 한 줄 · `>` · `2>` 는 PC 쪽 셸에서만 · 입력 = 질의 줄 범위만(`08_`) · ssh 로 원격에 가는지는 안 돌림 → DESCRIBE README §1 :12 · §2 :33(원격 명령 하나 · 표준 입력 · 파일 쓰기 0) 갈음 |
| ② | 비대화형 — `ssh -T` · 원격 `mysql` 표준 입력 ≠ 단말 | **로컬 쪽 채움 · 서버 쪽 못 채움(자리 차이)** | 로컬 표준 입력 = 관(tail) — 비대화형으로 돎(프롬프트 0 · 오류에 끝남) · 서버 홈 폴더 기록 파일 없음은 설명서 글(볼 것 ④) · `-T` 는 안 돌림 · 덧 후보 `-B` 는 돌려 봄(`02b_` 출력 같음) |
| ③ | 증거 기록 = 치는 PC 쪽 파일로만 | **채움(로컬)** | 표준 출력 → `out.txt` · 표준 오류 → `err.txt` · 둘 다 PC 파일 · 쿼리마다 바로 남음은 `-n` 있을 때만(볼 것 ①) |
| ④ | 입력 기록도 PC 쪽 · §3 ② 반증이 그 기록으로 섬 | **채움** | `input.sql` = 친 글 그대로 · `08_` 4 줄 되돌림 뒤 `cmp` 0 · 🔴 오류로 끝난 뒤 덧붙인 블록도 `input.sql` 에 남으나 안 돈 것(`05b_` probe) — 「돈 글」 끝은 `err.txt` 의 「at line N」 으로 가름 |
| ⑤ | 길 = DESCRIBE 회차 2 그대로 · 기존 키 · `UserKnownHostsFile` · `StrictHostKeyChecking=yes` · 새 키 0 · 주소 기록 0 | **갈음 근거만 · 새로 친 것 0** | DESCRIBE README §1 :12(기존 키 `~/.ssh/id_ed25519` · 기존 known_hosts) · :24(회차 2 덧 `-o UserKnownHostsFile="$HOME/.ssh/known_hosts" -o StrictHostKeyChecking=yes`) · 🔴 `run2_meta.txt` 에는 `rc=0 start end` 뿐 — **명령줄 원문이 없다**(갈음 근거 = README 글) |
| ⑥ | `--skip-reconnect` · `--default-character-set=utf8mb4` · DB 이름 · 출력 비움 · `--force` 0 | **채움(로컬)** | 모든 시도에 앞 둘 · DB 이름 = 명령줄 끝 자리(`information_schema`) · 출력 비움 = `-n`(볼 것 ①) · `--force` 0 · 오류에 끝남(볼 것 ③) · `--skip-reconnect` 의 끊김 행동은 안 봄 |
| ⑦ | 명령줄 원문(자리표) · 시작 · 끝 시각 · 끝 코드를 PC meta 에 | **채움(꼴)** | 시도마다 `meta.txt` = `cmd=` · `start=` · `end=` · `rc=` · 비밀번호 `<자리표>` |

못 채움 · 갈음(→ CTO): ② 서버 쪽 기록 파일 없음 = 리눅스 자리 없어 설명서 글뿐 · ⑤ ssh 구간 = 안 돌림(DESCRIBE README 글 갈음 · run2_meta 에 명령줄 없음) · ③ 볼 것의 1049 = 1044 로 나와 1049 못 봄.

## 4. 고른 명령 바이트 후보(설명서 들어갈 꼴 · 판정 아님)

PC 증거 폴더(`docs/검증/증거/시험성적서_R1/T-01/{회차}/`)에서 단말 둘.

단말 A(세션 · 한 번):

```
sh -c 'echo $$ > tail.pid; exec tail -n +1 -f input.sql' | ssh -T -o UserKnownHostsFile="$HOME/.ssh/known_hosts" -o StrictHostKeyChecking=yes root@<주소> 'mysql --default-character-set=utf8mb4 --skip-reconnect -n hitpan_backoffice' > out.txt 2> err.txt; echo "rc=$? end=$(date +%FT%T%:z)" >> meta.txt
```

단말 B(시점마다 · `<질의>` = sha256 `2d9a45c0…fc50` 을 다시 잰 LF 파일):

```
sed -n '4s/{시험회사}/<시험회사>/;1,20p' <질의> >> input.sql      # B00
sed -n '22,78p' <질의> >> input.sql                               # B01 (§2 표 범위 그대로 · B02 ~ B11 같은 꼴)
kill $(cat tail.pid)                                               # 끝(B11 뒤) — 표준 입력 끝 → mysql 정상 끝
```

- 리허설에서 돈 바이트 = 왼쪽 `sh -c '…tail -n +1 -f input.sql'` · `sed -n` 덧붙임 · `kill $(cat tail.pid)` · `mysql` 선택값 `--default-character-set=utf8mb4 --skip-reconnect -n <DB>` 그대로(로컬 판은 `--host --port --user` 가 더 붙음). **ssh 앞부분 = DESCRIBE 회차 2 글 꼴(키 경로는 기본 키라 명령줄에 없음 · 주소 = 자리표) · `-T` 와 함께 안 돌림.**
- `-n` 은 빠지면 끝날 때까지 PC 파일 0 바이트(`01_`) · `-v` 는 돌려 봄 · 넣고 빼기는 PM · CTO 몫(입력 기록은 `input.sql` 이 맡음) · `-B` 도 돌려 봄(출력 같음) · `-t`(DESCRIBE 때 씀)는 이 꼴로 안 돌림.
- `tail -n +1`: 빈 파일로 시작하면 차이 없으나 GNU `tail -f` 기본은 끝 10 줄부터라 붙임.
- 회사 이름에 `/` · `&` · `'` · `\` 가 들면 sed · SQL 글이 바뀜 — 리허설은 한글 `리허설시험사` 만 봄.

## 5. 기대와 다른 것 · 못 본 것 · 8.0 리눅스 클라이언트와 다른 점

- 명령줄 없는 DB → `1044 Access denied`(개발 계정) · 서버 root(유닉스 소켓)라면 1049 일 것이나 안 봄.
- 오류 뒤 `tail` 이 살아 있음 — ssh 꼴이면 원격 `mysql` 끝 → ssh 끝 → 단말 A 줄은 돌아오지만 `tail` 은 다음 덧붙임 때(관 끊김) 끝남(`05b_` 로컬 관찰). 그 블록 글은 `input.sql` 에 남고 안 돎.
- MariaDB 클라이언트(`07_`): 같은 1046 · 끝 코드 1 · 3 줄 안 돎 · 다른 점 = 표준 오류에 실패한 문장 되울림(`--------------`) + `WARNING: option --ssl-verify-server-cert is disabled …` 한 줄.
- Windows `mysql.exe` 출력 줄끝 = CRLF(`03_` `cat -A`) — 리눅스 클라이언트는 LF 일 것(안 봄) · 바이트 원문은 그대로 둠.
- `kill` 로 tail 을 멈춘 뒤 원격 `mysql` 까지 EOF 가 가는지 · `ssh -T` · 끊김 때 `--skip-reconnect` 행동 · `-t` 와 `-n` 함께 = 안 봄.
- 8.4 클라이언트 `MYSQL_PWD` 사용 시 경고 줄 0(`00_` · `err.txt` 0 바이트).

## 6. sha256

`sha256sums.txt`(이 폴더 모든 파일 · README 포함 · `sha256sum` 꼴 · 작업 파일 바이트 기준 — 🔴 `core.autocrlf=true` 라 커밋 뒤 대조는 blob 으로).
