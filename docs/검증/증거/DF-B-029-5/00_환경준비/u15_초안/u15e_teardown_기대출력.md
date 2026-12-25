# u15e_teardown.ps1 기대 출력 (세움 5/5 · 끄기 + 시험 DB 통째 폐기) · 실측팀

| 칸 | 값 |
|---|---|
| 근거 | 실측계획 §4 공통(끝 = 시험 DB 프로세스 멈춤 · datadir 폐기 · 흔적 0) · §7 P4 |
| 언제 | 시험 4 건 · 증거 옮김이 끝난 뒤. 로그(`C:\R1\u15\log`)는 남김 → 증거로 옮긴 뒤 `-RemoveLogsAndPub` 로 한 번 더 |
| 끄는 것 | pid 파일 3 개의 프로세스 중 **이름(dotnet · mariadbd) + 명령줄에 `C:\R1\u15`** 둘 다 맞는 것만 · 시험 DB 는 `mariadb-admin shutdown`(127.0.0.1:3317) 먼저 · 30 초 안 끝나면 그 pid 만 강제 |
| 안 하는 것 | 고객 MariaDB 서비스 · 3306 · 다른 dotnet · 서비스 · 방화벽 · 레지스트리 · `exit` |

| 키 | 기대 꼴 | 뜻 |
|---|---|---|
| `E1_web_state_before` · `E1_web_gone_after` · `E1_api_*` | own · True | `name_differs` · `cmdline_differs` · `gone` 이면 끄지 않고 그 값만 찍음 → 회신 |
| `E2_db_state_before` · `E2_admin_shutdown_exit` · `E2_db_gone_after_sec` | own · 0 · ≤30 | 강제면 `E2_db_forced=yes gone=True`(흉내 실행은 가짜 exe 라 이 길로 감) |
| `E3_listen_3317/5258/5171` · `E3_proc_mariadbd_left` | 0 · 0 · 0 · 0 | — |
| `E4_db_removed` · `E4_dpkeys_removed` · `E4_secret_removed` · `E4_logs_pub` | True · True · True · kept | 3317 이 아직 들으면 `E4_db=kept_port_still_listening`(지우지 않음) |
| `E5_3306_listen_count` · `E5_svc_MariaDB` | 1 · run | 고객 설치본 그대로(읽기) |
| `ERR_count` · `DONE exit=0` | 0 | — |

- 줄 수: 21 줄(`-RemoveLogsAndPub` 면 +4).
