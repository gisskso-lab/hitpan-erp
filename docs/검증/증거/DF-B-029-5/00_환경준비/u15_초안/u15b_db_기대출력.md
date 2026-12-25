# u15b_db.ps1 기대 출력 (세움 2/5 · 시험 MariaDB 프로세스) · 실측팀

| 칸 | 값 |
|---|---|
| 판 | **고친2 판** sha256 `c17627526d99aa8847e2ae8c43c2d59d6d36e0d9fb8507c5211efdce0fe174bd`(BOM · LF · 227 줄 · `-ExpectSelfSha` 없음 · 클라이언트 `--raw` + `B3_nonlocal_users` · 설계메모 §12) · 앞 판 `eab656ddf15bc41cb2b18f00586e57b4eb31d8be6034add63f0ca744475c62d0`(1c4fb232 · 실측 PC 둘째 실행 = stderr 0 인데 HALT reason=q1 · datadir — 값 escape) · ~~고친 판 `eab656dd…`(219 줄)~~ · 옛 판 `6f90039a7e94f9db254e9ea0b38faa24ab0a9289354f41750cc36c9d45fce3ca`(dd83738a · 실측 PC 첫 실행 = HALT reason=q1 · 설계메모 §11) |
| 🔴 다시 돌리기 전 | 첫 실행이 남긴 시험 DB(pid 파일 · `C:\R1\u15\db`)가 있으면 이 덩어리는 B0 에서 멈춤(`mariadbd_already_running` · `port_busy` · `dbdir_exists`) → **먼저 `u15b_reset.ps1`**(기대 = `u15b_reset_기대출력.md`) |
| 근거 | 실측계획 §2 ⓒ · §7 P1 · #29 · #39 |
| 입력 | `-Root C:\R1\u15` · `-MariaBin 'C:\Program Files\MariaDB 11.4\bin'` · `-Port 3317` · `-DbName hitpan_bo_u15` |
| 쓰는 것 | `C:\R1\u15\db\`(datadir · 로그) · `C:\R1\u15\run\mariadbd.pid` · 시험 DB 프로세스 1(서비스 아님 · 127.0.0.1:3317) |
| 🔴 방화벽 허용 창 | 뜨면 **누르지 말고** 그대로 두고 회신 — 덩어리는 창을 못 봄 |
| 안 하는 것 | `--service` · 레지스트리 · 방화벽 규칙 · 3306 접속 · 고객 datadir · 고객 my.ini 읽기(모든 클라이언트 `--no-defaults`) |
| 클라이언트 호출 (고친 것) | stdout 과 stderr 를 나눠 받음 — 값 파싱 = stdout 만 · stderr = 줄 수 + 첫 단어만 찍음 · `--skip-ssl-verify-server-cert` 더함(11.4 클라이언트가 비밀번호 없는 TCP 로그인에 찍는 경고를 없앰 · 시험 서버 127.0.0.1 · 비밀번호 없음 · 설계 Q3 · 고객 설치본 · 운영과 무관) |

| 클라이언트 호출 (고친2) | `--raw` 더함 — 출력이 파이프면 클라이언트가 값 속 탭을 글자 `\t` · 역슬래시를 `\\` 로 바꿔 냄(개발 PC 11.4.10 실물 바이트 · `u15b_fix2_개발PC_batch_escape_관찰.txt`) → 앞 판은 q1 1 칸 · datadir 거짓 no |

| 키 | 기대 꼴 | 멈춤 |
|---|---|---|
| `B_port` | 3317 | 3306 이면 `HALT reason=port_3306_forbidden` |
| `B0_installdb/server/client/admin` | `mariadb-install-db.exe` · `mariadbd.exe` · `mariadb.exe` · `mariadb-admin.exe` | 앞 셋 중 `none` → HALT |
| `B0_proc_mariadbd_before` | 0 (u14: 고객 서비스는 `mysqld`) | >0 → HALT |
| `B0_port_listen_before` | 0 | >0 → HALT |
| `B0_3306_listen_count` | ~~1~~ → **1 이상**(고객 설치본 · 읽기만 · 첫 실행 관찰 = 2 · IPv4 · IPv6 두 줄 공산) | 관찰 |
| `B0_3306_listen_addrs` (새) | 듣는 주소 목록(예 `0.0.0.0,::` · 순서 = 정렬) | 관찰 — 「2 = 두 주소」 가설을 여기서 확인 |
| `B0_dbdir_exists_before` | False | True → HALT |
| `B1_installdb_exit` · `B1_installdb_log_lines` · `B1_myini_keys` | 0 · 숫자 · `[mysqld],datadir,port,[client],port,plugin-dir`(첫 실행 관찰 · 키 이름만) | exit≠0 → HALT |
| `B2_pid` · `B2_listen_after_sec` · `B2_listen_addr` | 숫자 · ≤60(첫 실행 1) · `127.0.0.1` | 60초 안 안 들음 → `HALT reason=db_not_listening` · 127.0.0.1 밖 주소 → HALT + 자기 프로세스만 끔(`B2_own_process_ended=yes`) |
| `B3_q1_exit` | 0 | — |
| `B3_q1_stderr_lines` (새) | `0 first=none`(옵션이 경고를 없앤 경우) · 경고가 나도 파싱은 stdout 만이라 아래 칸 그대로 | 관찰 |
| `B3_q1_stdout_lines` (새) | 1 | 관찰 |
| `B3_version` · `B3_port` · `B3_bind_address` · `B3_skip_networking` · `B3_charset_server` | `11.4.4-MariaDB…` · 3317 · 127.0.0.1 · ~~0~~ → `OFF`(개발 PC 실물 11.4.10 관찰) · 값(개발 PC 실물 `latin1` · install-db my.ini 에 서버 문자셋 줄 없음 · DB 는 utf8mb4 로 만듦) | 파싱 안 됨 → `B3_q1_parse=no` + `HALT reason=q1` · port≠3317 → HALT |
| `B3_datadir_is_u15` | yes | no → HALT |
| `B3_nonlocal_user_count` | 0 · 관찰값 = 실측 PC 둘째 실행 1 · 개발 PC 실물 2 | 관찰(원격 root 0) · 이번 판 판정 안 바꿈 |
| `B3_nonlocal_users` (고친2 새) | `사용자@[호스트]` 목록(쉼표) · 없으면 `none` · 이 PC 이름 = `=COMPUTERNAME` 으로 가림 · 개발 PC 실물 = `PUBLIC@[],root@[=COMPUTERNAME]`(PUBLIC = MariaDB 역할 · host 빈 글자 · is_role=Y / root@PC이름 = install-db 가 만든 줄 · `--skip-name-resolve` 라 이름 줄은 안 맞음 · 듣기 127.0.0.1 뿐) | 관찰 — 실측 PC 1 의 정체를 여기서 봄 |
| `B3_create_db_exit` · `B3_db_exists` · `B3_db_table_count` | 0 · 1 · 0 | 관찰 |
| `B9_3306_listen_count` · `B9_svc_MariaDB` | B0 과 같은 수 · run | 앞과 같아야 함(고객 설치본 안 건드림) |
| `B9_3306_same_as_B0` (새) | yes(수 · 주소 목록 둘 다 같음) | no → 회신 |
| `B9_client_stderr_lines_total` (새) | `0 first_words=none` | 0 아니면 첫 단어(`WARNING:` · `ERROR` 등)로 회신 — 판정은 exit · 값 칸으로 |
| `ERR_count` · `HALT_final` · `DONE exit=0` | 0 · False | — |

- 줄 수: HALT 없을 때 ~~**38 줄**(옛 33 + 새 키 5) — 개발 PC 흉내 `u15b_fix_정적점검_흉내실행_결과.txt` 의 A2 · A3 · C0 경우.~~ → **39 줄**(+ `B3_nonlocal_users`) — 흉내 `u15b_fix2_정적점검_흉내실행_결과.txt` 의 A2 · A3 · C0 · E3 경우 + 개발 PC 실물 MariaDB 11.4.10 에 새 판을 돌린 출력(`u15b_fix2_개발PC_batch_escape_관찰.txt` 방법 2-b · 3392 · 스크래치).
- 첫 실행 관찰로 풀린 미확인(§6-1): `mariadb-install-db.exe` 가 `--service` 없이 exit 0 · datadir 안 `my.ini`(키 `[mysqld],datadir,port,[client],port,plugin-dir`) · 127.0.0.1 듣기 1 초. 남은 미확인 = 그 `my.ini` 기동이 고객 기본 파일을 안 읽는지(`B3_datadir_is_u15` · `B3_port` 로 드러남 · 첫 실행은 파싱 실패로 못 봄).
