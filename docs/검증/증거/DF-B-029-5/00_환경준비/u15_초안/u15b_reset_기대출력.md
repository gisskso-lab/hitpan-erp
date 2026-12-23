# u15b_reset.ps1 기대 출력 (세움 2/5 다시 세우기 전 되돌림) · 실측팀

| 칸 | 값 |
|---|---|
| 판 | sha256 `6d9b14bd9bff04fffc68fce2298197d265f586933097fc081832d1fa138baa74`(BOM · LF · 257 줄) → 실측 창은 `-ExpectSelfSha` 에 그 커밋의 git 객체(LF) 판 해시를 넘김(§10 PM 결정 ⑥) |
| 언제 | u15b 첫 실행(옛 판 · HALT reason=q1)이 남긴 시험 DB 를 치운 뒤 고친 u15b 를 다시 돌리기 전 1 회 |
| 근거 | 설계메모 §11 · 실측계획 §7 P1 · #29 · #39 |
| 입력 | `-Root C:\R1\u15` · `-MariaBin 'C:\Program Files\MariaDB 11.4\bin'` · `-Port 3317` · `-ExpectSelfSha <git 객체 판 sha256>` (`-MockMode` = 개발 PC 흉내 전용 · 실측 PC 에서 쓰지 않음) |
| 끄는 조건 (모두) | ① `C:\R1\u15\run\mariadbd.pid` 있음 · 숫자 ② 그 pid 살아 있음 · 이름 `mariadbd` ③ 실행 파일 = `<MariaBin>\mariadbd.exe`(글자 그대로 · `-ceq`) ④ 명령줄에 `C:\R1\u15\db` ⑤ 3317 을 듣는 프로세스가 그 pid 뿐 — 하나라도 어긋나면 **끄기 0 · 지우기 0 · HALT** |
| 끄는 길 | `mariadb-admin --no-defaults --host=127.0.0.1 --port=3317 --protocol=TCP --user=root --skip-ssl-verify-server-cert shutdown` → 30 초 안 안 꺼지면 같은 조건 다시 본 뒤 그 pid 만 `Stop-Process` |
| 지우는 것 | `C:\R1\u15\db`(datadir · install_db.log · mariadbd_err.log) · `C:\R1\u15\run\mariadbd.pid` 둘뿐 — 3317 듣기 0 확인 뒤에만 |
| 안 하는 것 | `pub` · `build` · `sdk` · `dl` · `src` · `repo`(있음/없음만 찍음) · `run` 폴더 자체 · 고객 MariaDB 서비스 · 3306 접속 · 다른 mariadbd · 서비스 · 방화벽 · 레지스트리 · `exit` |

| 키 | 기대 꼴 (정상 길) | 멈춤 · 뜻 |
|---|---|---|
| `U15BR_begin_utc` · `U15BR_begin_kst` · `ENV_psver` · `ENV_mock` · `R_port` | 시각 · `5.1.…` · False · 3317 | 3306 → `HALT reason=port_3306_forbidden` |
| `R0_self_sha256` · `R0_self_sha_match` | 해시 · yes | no → `HALT reason=self_sha` · 안 넘기면 `not_given`(멈추지 않음) |
| `G1_root` · `G1_root_ok` | `C:\R1\u15` · yes | 다르면 `HALT reason=root_not_C_R1_u15` · 포트 3317 아니면 `port_not_3317` |
| `R1_3306_listen_count` · `R1_3306_listen_addrs` · `R1_svc_MariaDB` | 2(첫 실행 관찰) · 주소 목록 · run | 관찰(뒤 R6 와 대조) |
| `R1_port_listen_count` · `R1_port_listen_owner_pids` | 1 · pid 파일의 pid(첫 실행 = 21072 공산) | 관찰 |
| `R1_proc_mariadbd_count` · `R1_dbdir_exists` · `R1_pidfile_exists` | 1 · yes · yes | 관찰 |
| `R1_keep` | `pub:yes,build:yes,sdk:yes,dl:…,src:…,repo:…`(①′ 길 따라) | 관찰(뒤 R6 와 대조) |
| `R2_pid` · `R2_state` | 숫자 · own | `gone` · `name_differs` · `exe_differs` · `cmdline_differs` · `cim_none` → `HALT reason=not_own_db_<값>` · `exe_differs` 면 `R2_exe_case_only_diff=yes|no` 더 찍음 · pid 파일 없음 → `no_pid_file` · 숫자 아님 → `pid_file_not_number` |
| `R2_port_other_owner_count` · `R2_port_nonloopback_count` | 0 · 0 | 다른 pid 가 3317 을 들으면 `HALT reason=port_listened_by_other_process` |
| `R3_admin_shutdown_exit` · `R3_admin_stdout_lines` | 0 · `0 stderr_lines=0 first=none` | 관찰 — exit≠0 이면 아래 강제 길 |
| `R3_db_gone_after_sec` | ≤30 | 안 꺼지면 `R3_state_before_force=own` → `R3_db_forced=yes gone=True` · own 아니면 `HALT reason=force_refused_<값>` · 끝내 안 꺼지면 `db_not_stopped` |
| `R4_port_listen_after` | 0 | 0 아니면 `HALT reason=port_still_listening`(지우지 않음) |
| `R5_dbdir_removed` · `R5_pidfile_removed` | yes · yes | 멈춘 길이면 `R5_remove=skipped` · 남으면 `remove_left_<칸>` |
| `R6_3306_listen_count` · `R6_3306_listen_addrs` · `R6_svc_MariaDB` | R1 과 같음 | — |
| `R6_3306_same` · `R6_svc_same` · `R6_keep` · `R6_keep_same` | yes · yes · R1 과 같음 · yes | no → `HALT reason=customer_3306_changed` · `customer_service_changed` · `keep_folders_changed`(회신) |
| `R6_dbdir_exists` · `R6_pidfile_exists` · `R6_port_listen_count` · `R6_proc_mariadbd_count` | no · no · 0 · 0 | 관찰 |
| `R_stopped` · `ERR_count` · `HALT_final` · `DONE exit=0 code=` | True · 0 · `False reasons=none` · OK | 멈춤이면 `code=HALT` · 예외면 `code=ERR`(형식 이름만) |

- 줄 수: 정상 길 **42 줄**(실측 PC 는 `G1_root` 한 줄 더 = 43 · 흉내는 `-MockMode` 라 `G1_root` 줄 없음). 멈춤 길 33 ~ 38 줄.
- 흉내(개발 PC · `u15b_fix_정적점검_흉내실행_결과.txt`): 정상 R1 · R1b(admin stderr 1 줄 나눠 셈) · R3(admin 실패 → 그 pid 만 강제) = `code=OK` · 멈춤 R2(pid 파일 없음) · R4(실행 파일 다름) · R5(명령줄 다름) · R6(3317 다른 주인) · R7(자기 sha 다름) · R8(pid 죽음) · R9(pid 숫자 아님) · R10(흉내 가드) = `code=HALT` 이고 POST 줄에서 db 폴더 · pid 파일 · 시험 DB 프로세스 그대로(R8 은 이미 죽은 상태 그대로).
- 다 끝난 뒤 = 고친 `u15b_db.ps1` 을 처음처럼 돌림(B0 이 `dbdir_exists_before=False` · `proc_mariadbd_before=0` 으로 열림).
