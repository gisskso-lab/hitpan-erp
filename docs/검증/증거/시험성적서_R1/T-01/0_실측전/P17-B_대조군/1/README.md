# R1 T-01 P17-B 대조군 — 회차 1 (실측팀 · 관찰값만 · 판정 없음)

| 칸 | 값 |
|---|---|
| 대상 판 | `2ec2fde5` (B3 에서 스크래치 worktree 로 쓸 판 · B3 까지 못 감 → worktree 안 만듦) |
| 초안 | `docs/운영기록/20261208작4_R1_T-01_지시문개정15_걸음1-4PW전문_초안.md` @ `03f74065` (507 줄) · §4-2 B0 ~ B9 |
| 넘김 근거 | `docs/검증/병렬이슈/20261208_R1_T-01_개정15고침4_검증팀판정.md` 「P17-B 넘김」 |
| 환경 | 개발 PC (대조군 · 시험 PC 아님 · 실측 유효 조건 밖 = 성적서 시험 결과로 세지 않음) · Windows 11 Pro 10.0.26300 · PowerShell 5.1.26100.9818 · MySQL 8.4.8 (`C:\Program Files\MySQL\MySQL Server 8.4`) · 로컬 main = `582258ab` |
| `$S` | `C:\Users\소순근\AppData\Local\Temp\claude\s\620591431686\scratchpad\p17b` (레포 밖 · 세션이 새로 만듦 · 만들기 전 없음 · 만든 뒤 비었음 True) |
| `$G` | `C:\Users\소순근\Desktop\hitpan-erp` |
| 시각 | 2026-12-08 10:16 ~ 10:2x +09:00 |
| 실행 전 상태 | `C:\R1` 없음 · B0 출력 = `B0_out.txt` |
| 패키지 해시 | 해당 없음 (publish 전 멈춤) |
| 결과 | **B2 에서 멈춤** — 다음 걸음 0 (B3 ~ B9 · B8 갈래 모두 미실행) |

## B 단계별 관찰값

| 단계 | 관찰값 | 파일 |
|---|---|---|
| B0 (앞) | MariaDB · MariaDBssk Running · 듣는 자리 3306 = 2 · 3307 = 2 · 3319 / 5391 / 5392 / 33060 = 0 · node 1 · chrome 0 · dotnet 0 · mysqld 2 · 스크래치 비었음 True · MySQL 8.4 True | `B0_cmd.txt` · `B0_out.txt` |
| B1 | Process · User 걸린 이름 = `HITPAN_BO_JWT_SECRET, HITPAN_BO_MFA_KEY, HITPAN_BOOTSTRAP_TOKEN_KEY` · 두 범위 모두 고정 목록 밖 수 = 0 · 앞머리 수 Process 1 (HITPAN_) · User 1 (HITPAN_) · Machine 0 | `B1_cmd.txt` · `B1_out.txt` |
| B2 | 초기화 끝 코드 0 · DB PID 19544 · **3319 = 0** (60 초 기다림 뒤) · 루프백만 True · 주인 True(빈 집합) · mysql `ERROR 2003 … 127.0.0.1:3319 (10061)` · DB 만듦 끝 코드 1 → **멈춤** | `B2_cmd.txt` · `B2_out.txt` · `raw_log/` |
| B3 ~ B7 · B5 · B6 · B6b · B7 | 미실행 (B2 멈춤) | — |
| B8 갈래 ⒜ ~ ⒮ | 미실행 · 원판 0 · 되돌린 판 0 | — |
| B9 | **안 돌림** — 초안에 멈춤 뒤 B9 허용 글 없음(작업 지시 4 「초안상 허용되는 경우만」) | — |
| B0 (뒤 · 글자 그대로) | 앞과 다른 줄 = 「스크래치 비었음」 True → False 하나뿐 · 나머지 같음 | `B0_after_out.txt` |

## 멈춤 자리 · 출력

- 자리: B2 셋째 줄(기동 → 3319 기다림) · 출력 `[B2] 3319 = 0 · 루프백만 = True · 주인 = 이 PID True` · 넷째 줄 `[B2] DB 만듦 끝 코드 = 1`
- 서버 로그(`raw_log/db.txt`): `Can't create test file C:\Users\mysqld_tmp_file_case_insensitive_test.lower-test` ×2 · `Could not open file 'C:\Users\DESKTOP-58D4SDM.err' for error logging: Permission denied` · `Aborting` — 기동 때 서버가 쓰려 한 자리 = `C:\Users\` (지정 datadir 은 `$S\db` · `$S` 에 한글 경로 글자 있음). 초기화 때는 `$S\db` 에 22 항목 씀(`raw_log/db_init.txt` 끝 코드 0). 원인 미확정 — 판정 · 고친 명령 재실행 0.
- 방화벽 · 보안 경고 창 제목 0 · `C:\Users` 최근 15분 새 항목 0.

## 갈래별 원판 / 되돌린 판 표지

| 갈래 | 원판 | 되돌린 판 |
|---|---|---|
| ⒜ ~ ⒮ (19) | 미실행 | 미실행 |

## 남은 것

| 항목 | 상태 |
|---|---|
| 이 실행이 띄운 프로세스 | 0 (mysqld PID 19544 는 스스로 끝남 · 초기화 PID 7940 끝 코드 0) |
| 버림 DB 자료 | `$S\db` (22 항목) · `$S\log` · `$S\out`(빈) 남음 — B9 안 돌림 |
| worktree | 안 만듦 (B3 미실행) |
| `C:\R1` | 없음 (안 만듦) |
| 3306 · 3307 · 히트판 서비스 · 방화벽 · 레지스트리 · 환경 변수 | 손 0 |

## 원본 해시 (sha256 앞 16)

| 파일 | 바이트 | sha256 앞 16 |
|---|---|---|
| raw_log/db.txt | 1004 | 7F8880D3EA52219A |
| raw_log/db_init.txt | 743 | 667166E9067A481D |
| raw_log/db_out.txt | 0 | E3B0C44298FC1C14 |
| raw_log/db_init_out.txt | 0 | E3B0C44298FC1C14 |
| raw_log/pids.txt | 14 | 0DA80AD3E2353DEA |
