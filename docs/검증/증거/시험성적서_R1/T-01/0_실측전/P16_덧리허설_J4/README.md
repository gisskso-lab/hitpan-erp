# R1 T-01 실행 전 P16 — J-4 §4 #1-덧 「§3 바이트 한 벌 로컬 덧 리허설」 원문 기록 · 실측팀 2026-12-07

> 관찰값만 적는다. 맞다 · 틀리다 판정 없음(판정 = 검증팀 · CTO). 설명 `.md` · 질의 `.sql` · J-4 고침 0 · 커밋 0(PM 몫).
> 근거: `docs/검증/병렬이슈/20261207_R1_T-01_P16_리허설_J4_CTO판정.md` §3(바이트 한 벌) · §4 #1-덧(시도 넷 · 바꾸는 곳 하나) · §6 ② ③ ⑦ · 「확인 필요」 실측팀 줄 / J-3 §2-1 꼴 조건 / 앞 리허설 `../P16_리허설_비대화형/`

## 1. 실행 기록

| 칸 | 값 |
|---|---|
| 손 | 실측팀장(보안상무 안철수 관점 · hp-measurer) |
| 일시 | 2026-12-07T21:53:55+09:00 ~ 21:57:42+09:00(시도마다 `<시도>_drv/drv.log` · `<시도>/meta.txt`) |
| 자리 | 앞 리허설 `00_` ~ `11_` 와 같은 개발 PC · Git Bash · 서버 = 로컬 MariaDB 11.4(`127.0.0.1:3306`) · 계정 = 개발 계정(비밀번호 = 구동기 호출 때 환경 변수 `MYSQL_PWD` 로만 · 명령줄 · 파일 · 증거에 없음 · 끝에 grep 0) |
| 클라이언트 | `mysql.exe Ver 8.4.8 for Win64`(`C:/Program Files/MySQL/MySQL Server 8.4/bin/` · 각 `drv.log` 첫 줄) |
| 바탕 | wt94 머리 `e8055ad7dbadf1c4fa2bac949fd27ec6558c4e8e` · 질의 sha256 `2d9a45c0d5557110fa9ab1e8a905088f66c3f5613a35ad2c1bb24e4e5f61fc50` · CR 0 — 시작 전(`03_`) · 끝(`07_`) 같음 |
| DB 문장 | `SET @co` · `SELECT @co` · `SELECT 1` · `SELECT 1 … FROM DUAL WHERE 1=0`(0 줄) · `SELECT SLEEP(5)` · `SELECT 2` · `ROLLBACK` · 일부러 낸 없는 표(`no_such_tbl_rehearsal`) — 쓰기 0 · hitpan_erp 표 읽기 0 · DB 이름 = `information_schema`(R-b2 만 DB 이름 없음 · §4 ①) · R-c · R-d = DB 안 부름 |
| 안 한 것 | ssh 0 · 운영 서버 · 운영 DB 0 · 실측 PC 0 · 설치 · 서비스 · 포트 · 설정 파일 바꿈 0 · git 쓰기 0(읽기 `git log` 한 번) |
| 경로 | 증거 안 경로 글은 `/tmp/claude/s/…/scratchpad/wt94/…`(Git Bash `/tmp` = 같은 폴더) — PC 사용자 폴더 이름이 증거에 들어가지 않게(grep 0) |
| HOME | H0 · H1 = 시도마다 빈 폴더 `R-*_home/`(이 폴더 안) · 개발 PC 실제 홈 = 손 0 · 실제 홈 `.mysql_history` 전 · 후 없음(`drv.log` · `08_`) |

## 2. 파일

| 파일 | 내용 |
|---|---|
| `00_j4_s3_lines.txt` | J-4 §3 바이트(줄 번호 :70 · :71 · :72 · :73-76 · :85 · :93 · :99 · :100 · :101 · :109 · :115 · :123 · :129 그대로 뽑음) |
| `01_gen.py` | 위 줄에 자리표(`<시도 폴더>` · `<질의>` · `<시험회사>`=`리허설시험사`)만 채우고 H0 · A1 · H1 의 ssh 구간만 로컬 부름으로 바꿔 `<시도>_drv/steps/NN_KEY.sh`(한 걸음 = 한 파일 = 돈 바이트)를 씀 · B02 · B03 = B01 줄의 범위 · 이름만 J-4 :104 목록대로 |
| `02_drv.sh` | 구동기 — 걸음 파일을 차례로 `bash` 로 돌림(A1 = 배경 · 단말 A 갈음 · 나머지 = 앞 · 단말 B 갈음) · 덧붙임 뒤 1 초 표본 · `kill` 뒤 30 초 안 `rc=` 기다림 · 프로세스 수 |
| `03_diffcheck.py` → `04_diff_result.txt` | 돈 바이트 ↔ J-4 §3 바이트 기계 맞댐(§3) |
| `05_mutation_check.txt` | 맞댐 도구 되돌림 시험(J-4 사본 :99 한 글자 바꿈 → 빨강 9) |
| `06_compare_prior.txt` | 앞 리허설 `03_` · `05b_` 와 견줌(§4 반증 ②) |
| `03_query_sha_before.txt` · `07_query_sha_after.txt` · `08_procs_after.txt` | 질의 sha256 · CR 전 · 후 · 끝 프로세스 |
| `R-a/` `R-b1/` `R-b2/` `R-c1/` `R-c2/` `R-d/` | J-4 바이트가 만든 시도 폴더 그대로(P0 `mkdir` 가 만듦) — `input.sql` · `out.txt` · `err.txt` · `meta.txt` · `hist_before.txt` · `hist_after.txt` · `sha256sums.txt`(Z 줄) · `tail.pid` |
| `R-*_drv/` | `steps/`(돈 바이트) · 걸음마다 `.stdout` · `.stderr` · `drv.log`(시각 · 끝 코드 · 표본 · 클라이언트 판) |
| `src/` | R-a · R-b 용 리허설 원본(`<질의>` 자리) — J-4 줄 범위(1-20 · 22-78 · 80-136 · 138-194)가 바이트 그대로 돌게 그 줄에 문장을 둠 · 나머지 빈 줄 |

## 3. 돈 바이트 ↔ J-4 §3 바이트 — 기계 맞댐(`04_diff_result.txt`)

- 방법: 걸음 파일에서 자리표 값을 자리표 글로 되돌린 뒤 J-4 줄과 바이트 비교 · 다르면 같은 앞 · 같은 뒤를 떼고 남은 가운데가 J-4 줄의 `ssh -T … root@<주소> '…'` 구간 안에 드나 봄.
- 결과: **걸음 66 · 같음 53 · 다름 13 · ssh 구간 밖 다름 0**. 다름 13 = H0 · A1 · H1 만(R-a · R-b1 · R-b2 각 3 · R-c1 · R-c2 각 2 · R-d 0).
- 가운데(A1): J-4 `ssh -T -o UserKnownHostsFile="<known_hosts 경로>" -o StrictHostKeyChecking=yes root@<주소> 'mysql --default-character-set=utf8mb4 --skip-reconnect -B -n -v hitpan_backoffice'` → 돈 `"/c/Program Files/MySQL/MySQL Server 8.4/bin/mysql.exe" --host=127.0.0.1 --port=3306 --user=hitpan --default-character-set=utf8mb4 --skip-reconnect -B -n -v information_schema`(R-b2 = 끝 ` information_schema` 없음).
- 가운데(H0 · H1): J-4 `ssh -T … root@<주소> 'mysql` → 돈 `HOME="<빈 HOME>" sh -c '"/c/Program Files/MySQL/MySQL Server 8.4/bin/mysql.exe"` · 원격 글의 나머지(`--version; stat -c "%n|%s|%Y" -- "${MYSQL_HISTFILE:-$HOME/.mysql_history}"'`)는 같은 바이트. 결과 파일에 `<시도 폴더>_home` 으로 보이는 것은 되돌림 치환의 겉모양(HOME 값 = `…/P16_덧리허설_J4/R-x_home`).
- P0 heredoc 의 `cmd=` 줄은 J-4 대로 자리표(ssh 꼴) 그대로 남음 — 실제로 돈 로컬 줄은 `R-*_drv/steps/05_A1.sh`.
- 되돌림 시험: 맞댐 도구에 J-4 사본(:99 `tail -n 3` → `tail -n 4`)을 주면 `diff_outside_ssh_span=9`(BCHK 걸음 9 개) — 도구가 다른 곳을 잡는 것을 봄(`05_`).

## 4. 시도 넷 — 관찰

| 시도 | 관찰(원문 자리) |
|---|---|
| **R-a** 블록 셋 | H0 끝 코드 1(`No such file`) → A1 배경 · 2 초 뒤 `mysql.exe` 1 · `tail` 1 · `out.txt` 0 B → B00 덧붙임 +1 초 282 B → R 줄 `b00_revert_cmp=0` → B01(`SELECT 1` + 0 줄 SELECT) +1 초 430 B → B02(`SLEEP(5)` + `SELECT 2`) +1 ~ +4 초 430 B 그대로 · **+5 초 575 B**(SLEEP 문장 되울림도 결과와 함께 그때 나옴 — 돌기 전에 되울림이 먼저 남지 않음 · 앞 리허설 `03_` 표본도 같은 꼴) → B03(`ROLLBACK`) +1 초 619 B → 블록마다 덧붙이기 전 B 확인 줄 `err.txt` 0 · `tail -n 3` = 앞 블록 끝 되울림(`ROLLBACK` / `--------------` / 빈 줄) → K `kill` → 1 초 안 meta `rc=0 end=…`(A1 줄 자기 바이트가 씀) · `mysql.exe` 0 · `tail` 0 → H1 `stat` 줄 = H0 와 같음(`cmp` 0 · 둘 다 없음) → Z 끝 코드 0 · `out.txt` CR 40(Windows 클라이언트) · `input.sql` · `err.txt` CR 0 |
| R-a — 0 줄 SELECT · `ROLLBACK` 꼴(`-B -n -v`) | 둘 다 같은 넉 줄: `--------------` / 문장 글(끝 `;` 없음) / `--------------` / 빈 줄 — 머리 줄 · 값 줄 0. 값이 있는 SELECT 는 그 뒤에 머리 줄 + 값 줄이 붙음. 🔎 덧: 원본 1 줄의 `-- …` 주석 줄도 같은 넉 줄 꼴로 되울림이 남음(실제 질의의 주석 줄 · 운영 클라이언트에서는 안 돌림) |
| **R-b1** 오류(J-4 바이트 그대로 · DB = `information_schema`) | `err.txt` = `ERROR 1109 (42S02) at line 2: Unknown table 'no_such_tbl_rehearsal' in information_schema` — **1046 아님**(DB 이름이 있어 1046 이 날 수 없음) · `out.txt` = 1 줄 결과 + 실패 문장 되울림까지 · 3 줄(`SELECT 2`) 안 돎 · 덧붙인 뒤 4 초 표본 끝 `mysql.exe` 0 · `tail` 1 남음 · 다음 B 줄 끝 코드 1 · `input.sql` 146 → 146 B(안 덧붙임) · K → meta `rc=1` |
| **R-b2** 1046(ssh 구간 안에서 DB 이름 뺌) | `err.txt` = `ERROR 1046 (3D000) at line 2: No database selected` — 앞 리허설 `05b_` `err.txt` 와 `cmp` 0 · 나머지 R-b1 과 같은 꼴(3 줄 안 돎 · B 줄 끝 코드 1 · `input.sql` 146 그대로 · K → `rc=1` · 끝 프로세스 0) · `at line N` 의 N = `input.sql` 누적 줄 번호(원본 22 줄째 블록이 `line 1` 부터 셈) |
| **R-c1** H0 꼴 — 없음 | H0 · H1 끝 코드 1 · `stat: cannot stat '…/R-c1_home/.mysql_history': No such file or directory` · 두 줄 같음(`cmp` 0) · 🔎 이 PC 로캘에서 `stat` 오류 글이 한글 경로를 `$'\…'` 로 깨서 적음(경로 표시만 · 서버 경로는 영문) |
| **R-c2** H0 꼴 — 있음 | 빈 HOME 에 빈 파일을 만든 뒤 H0 · (2 초) · H1 둘 다 끝 코드 0 · `…/R-c2_home/.mysql_history\|0\|1796648167` · 두 줄 같음(`cmp` 0) · 첫 줄 = 클라이언트 판 |
| **R-d** 실제 질의 P0 · B00 · R(DB 안 부름) | P0 sha256 `2d9a45c0…fc50` · CR `0` · B00 → `input.sql` 20 줄 · 질의 1-20 줄과 diff = `4c4`(`SET @co = '리허설시험사';`) 하나 · R 줄 → `b00_revert_cmp=0` · `err.txt` 가 없어 `[ ! -s err.txt ]` 는 참으로 지남 |
| Z 줄(R-c1 · R-c2 · R-d) | 그 시도에 없는 파일(`out.txt` · `err.txt` · R-d 는 `hist_*` 도) 때문에 끝 코드 1 · `sha256sums.txt` 는 있는 파일만 적힘 · 🔎 없는 파일도 meta 에 `out.txt cr=0` 처럼 `cr=0` 으로 적힘(`tr < 없는파일` 오류는 표준 오류로 · 값 칸은 0) |

## 5. J-4 §6 반증 ② ③ 에 견준 관찰(판정 아님)

- ② `-B`: 오류 글 = `05b_` 와 `cmp` 0(1046) · 되울림 꼴 = `03_` 와 diff 0(`SELECT 1` · `SLEEP` 여섯 줄씩) · 결과 줄 = `05b_` 와 diff 0 · 오류에 끝남(끝 코드 1 · 뒤 줄 안 돎) 같음 — 다른 곳을 못 봄(`06_`). 단 이번 실행은 바이트가 고정이라 `-B` 있음 · 없음을 같은 자리에서 맞돌리지 않았다(앞 원문과 견줌뿐).
- ③ `-v`: 0 줄 SELECT · `ROLLBACK` 둘 다 `out.txt` 에 넉 줄 흔적이 남음(§4 R-a) — 「흔적 0」을 못 봄.
- ⑦: 돈 바이트 ↔ §3 바이트 = ssh 구간 밖 다름 0(§3). 「고친 설명 바이트」 칸은 설명이 아직 안 고쳐져 맞댈 것 없음(PM · 검증팀 몫).

## 6. J-3 §2-1 꼴 조건 ① ~ ⑦ 칸

| # | 칸 | 근거 |
|---|---|---|
| ① 서버에 가는 것 = `mysql` 한 줄 + 표준 입력 | 로컬 쪽 채움 · ssh 구간 갈음 | 돈 바이트에 `--tee` · `--pager` · `tee` · `script` 0 · `>` `2>` 는 PC 셸 쪽 |
| ② 비대화형 | 로컬 채움 · 서버 못 채움(자리 차이) | 표준 입력 = 관 · 프롬프트 0 · 오류에 끝남 |
| ③ 기록 = PC 파일 | 채움(로컬) | `out.txt` · `err.txt` · `meta.txt` · `hist_*` 모두 시도 폴더 |
| ④ 입력 기록 · §3 ② 반증 | 채움 | R-a · R-d `b00_revert_cmp=0` |
| ⑤ 길 | 갈음 · 새로 친 것 0 | ssh 안 돌림(J-4 §1 ⓑ 갈음) |
| ⑥ 선택값 | 채움(로컬) | `--skip-reconnect` · `utf8mb4` · DB 이름 · `-n` · `--force` 0 |
| ⑦ meta 에 명령줄 · 시각 · 끝 코드 | 채움(꼴) | `cmd=` 자리표 줄 · `start=` · `rc=` 를 A1 줄 자기 바이트가 씀(J-4 새로 찾은 것 ④ 의 「그 바이트로 돈 적 없음」 → 이번에 돎) |

## 7. 못 채움 · CTO 행

1. **R-b 「1046」을 J-4 바이트 그대로는 못 냄** — J-4 가 DB 이름을 `information_schema` 로 정해 두어 1046(DB 안 고름)이 날 수 없음 → J-4 바이트(R-b1)는 1109 로 관찰 · 1046 은 ssh 구간 안에서 DB 이름만 뺀 R-b2 로 관찰(구간 밖 다름 0 은 그대로). 어느 쪽을 R-b 로 셀지 = CTO.
2. 서버 리눅스 클라이언트 · `ssh -T` · 서버 HOME 의 기록 파일 행동 = 이번에도 안 돎(자리 차이 · J-4 §1 ⓑ 갈음 그대로) — H0 · H1 「같음」은 로컬 Windows 클라이언트 · 빈 HOME 에서 본 꼴뿐.
3. 단말 A · B = 구동기의 배경 · 앞 실행으로 갈음(사람 손 두 단말 아님) · B04 ~ B11 범위 줄은 이번에 안 돎(범위 12 개는 앞 `08_` 가 봄).
4. Z 줄이 없는 파일을 `cr=0` 으로 적는 꼴(§4) — 설명에 넣을지 = CTO · PM.

## 8. 끝 상태

- `mysql.exe` 0 · `tail` 0(`08_procs_after.txt` 21:57:42) · 로컬 서버 프로세스는 손 안 댐.
- 질의 sha256 끝 = 시작과 같음(`07_`) · 비밀번호 글 grep 0 · PC 사용자 폴더 이름 grep 0 · 10MB 넘는 파일 0.
- `sha256sums.txt` = 이 폴더 모든 파일(자기 빼고).
