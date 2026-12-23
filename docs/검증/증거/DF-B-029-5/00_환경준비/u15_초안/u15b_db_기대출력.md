# u15b_db.ps1 기대 출력 (세움 2/5 · 시험 MariaDB 프로세스) · 실측팀

| 칸 | 값 |
|---|---|
| 근거 | 실측계획 §2 ⓒ · §7 P1 · #29 · #39 |
| 입력 | `-Root C:\R1\u15` · `-MariaBin 'C:\Program Files\MariaDB 11.4\bin'` · `-Port 3317` · `-DbName hitpan_bo_u15` |
| 쓰는 것 | `C:\R1\u15\db\`(datadir · 로그) · `C:\R1\u15\run\mariadbd.pid` · 시험 DB 프로세스 1(서비스 아님 · 127.0.0.1:3317) |
| 🔴 방화벽 허용 창 | 뜨면 **누르지 말고** 그대로 두고 회신 — 덩어리는 창을 못 봄 |
| 안 하는 것 | `--service` · 레지스트리 · 방화벽 규칙 · 3306 접속 · 고객 datadir · 고객 my.ini 읽기(모든 클라이언트 `--no-defaults`) |

| 키 | 기대 꼴 | 멈춤 |
|---|---|---|
| `B_port` | 3317 | 3306 이면 `HALT reason=port_3306_forbidden` |
| `B0_installdb/server/client/admin` | `mariadb-install-db.exe` · `mariadbd.exe` · `mariadb.exe` · `mariadb-admin.exe` | 앞 셋 중 `none` → HALT |
| `B0_proc_mariadbd_before` | 0 (u14: 고객 서비스는 `mysqld`) | >0 → HALT |
| `B0_port_listen_before` | 0 | >0 → HALT |
| `B0_3306_listen_count` | 1 (고객 설치본 · 읽기만) | 관찰 |
| `B0_dbdir_exists_before` | False | True → HALT |
| `B1_installdb_exit` · `B1_installdb_log_lines` · `B1_myini_keys` | 0 · 숫자 · `[mysqld],datadir,port,…` (키 이름만) | exit≠0 → HALT |
| `B2_pid` · `B2_listen_after_sec` · `B2_listen_addr` | 숫자 · ≤60 · `127.0.0.1` | 60초 안 안 들음 → `HALT reason=db_not_listening` · 127.0.0.1 밖 주소 → HALT + 자기 프로세스만 끔(`B2_own_process_ended=yes`) |
| `B3_q1_exit` · `B3_version` · `B3_port` · `B3_bind_address` · `B3_skip_networking` · `B3_charset_server` | 0 · `11.4.4-MariaDB…` · 3317 · 127.0.0.1 · 0 · 값 | port≠3317 → HALT |
| `B3_datadir_is_u15` | yes | no → HALT |
| `B3_nonlocal_user_count` | 0 | 관찰(원격 root 0) |
| `B3_create_db_exit` · `B3_db_exists` · `B3_db_table_count` | 0 · 1 · 0 | 관찰 |
| `B9_3306_listen_count` · `B9_svc_MariaDB` | 1 · run | 앞과 같아야 함(고객 설치본 안 건드림) |
| `ERR_count` · `HALT_final` · `DONE exit=0` | 0 · False | — |

- 줄 수: HALT 없을 때 33 줄. 미확인: `mariadb-install-db.exe` 가 root 비밀번호 없이 `--port` 를 받아 datadir 안 `my.ini` 를 쓰는 동작(MariaDB 문서 기준 · 실측 PC 첫 실행이 첫 관찰).
