# u16_measure.ps1 기대 출력 (작4 고치기 전 빨강 실측 4 건 · 실측 PC) · 실측팀

| 칸 | 값 |
|---|---|
| 덩어리 | `u16_measure.ps1`(PS 5.1 · BOM · LF) + `u16_bo.js`(node · ASCII · LF) — 두 파일을 같은 폴더(`C:\R1\u15_in\...`)에 받음 · sha 는 회신 표 · 실행 = `-ExpectSelfSha <ps git 객체 sha> -ExpectJsSha <js sha>` (둘 다 안 맞으면 M0 HALT · 아무것도 안 함) |
| 근거 | 실측계획 `docs/검증/선행/20261223_작4_고치기전빨강_실측계획_실측팀.md` §4 · §3 C1 · C4 · §7 P1 ~ P8 |
| 차례 | L3-1 → L3-3 (A 마당 · node 1 회) → C1 9 줄 → 시험 DB 읽기 → L4-2 → L4-1 (B 마당 · node 1 회 · 로그인 1 회) → 시험 DB 읽기 · 로그 줄 → 증거 폴더 → 세션 놓기 확인 |
| 로그인 상한 | 계정당 마당당 1 회 · 다시 시도 0 → 전체 3 회(본사 2 · 대리점 1) · 틀린 비밀번호 0 |
| 쓰는 곳 | `C:\R1\u15\ev\{DF-B-003-4\L3-1, DF-B-003-4\L3-3, DF-B-029-5\L4-2, DF-B-029-5\L4-1}\1\` · 사진 = `C:\R1\u15\ev\_photo_not_for_carry\`(운반 가지 0 · P7) · 작업 폴더 `ev\_u16_work`(끝에 지움) · 브라우저 프로필 `C:\R1\u15\bp_u16_<UTC>_{L3-1,L3-3,L4}`(끝에 지움) |
| 끄지 않음 | 시험 DB · API · 웹(폐기 = u15e_v2) |

## 기대(고치기 전 · 설계 §7) — 실측계획 §4 글자 그대로 · 덩어리 출력에는 판정 글자 0

| 시험 | 기대(고치기 전 · 설계 §7) | 덩어리에서 보는 줄 |
|---|---|---|
| L3-1 | 쿠키 남음 · 200 (R1 `T-20/3/s07` · 옛 [4] M0) | `S_L3-1 cookies_after_logout …` · `S_L3-1 protected_request GET /admin/tenants final_status=…` · `S_L3-1 state_after_protected …` |
| L3-3 | 단추 없음 | `S_L3-3 logout_word_text_nodes=… controls_with_logout_word=… logout_icons=… signout_forms=… …` |
| L4-1 | 200 · 행 사라짐 (자식 표 칸은 §7 에 「고친 뒤」만 있으므로 **관찰만** · 기대값 아님) | `C4_web_delete_status=… <ACT01> -> NNN` · `DB_postB_ACT01 …` · `S_L4-1 snackbar_count=…` · `C4_api_deleted_line_ACT01=… dnsRevoked=…` |
| L4-2 | 지워짐 | `C4_web_delete_status=… <TRL01> -> NNN` · `DB_postB_TRL01 …` · `S_L4-2 snackbar_count=…` |

## 줄별 기대 꼴

| 키 | 기대 꼴 | 멈춤 |
|---|---|---|
| `M0_self_sha_match` · `M0_js_sha_match` | yes · yes | 아니면 HALT(아무것도 안 함) |
| `G1_root` · `G1_admin_shell` | `C:\R1\u15` · False | 아니면 HALT |
| `P1_node` · `P1_playwright` · `P1_secret_file` · `P1_db_client` | yes(버전) · yes(버전) · yes · mariadb.exe | 없으면 HALT · `P1_ms_playwright_dir` · `P1_node_procs_before` = 관찰 |
| `P2_api` · `P2_web` | `pid_alive=yes listen=127.0.0.1 code=200` | alive no / code≠200 → HALT |
| `P3_existing_targets` | 0 | 아니면 HALT(덮어쓰기 0) |
| `DB_preA` | super_admin_active=1 reseller_accounts_active=1 tenants_total=2 | 관찰 |
| `NA_exit` | 0 · timed_out=False · sec 30 ~ 60 공산 | timeout → HALT(B 마당 안 함) |
| `C1_…` 9 줄 · `C1_set_count` | 모두 unset · 0 | set ≥ 1 → HALT(B 마당 안 함 · P6 → PM → 대표) |
| `DB_preB_ACT01` · `DB_preB_TRL01` | u15d D4 와 같은 꼴(각 1 · active / trial) | 관찰 = L4 실행 전 상태 |
| `NB_exit` | 0 · timed_out=False | timeout → HALT |
| `DB_postB_*` · `C4_*` | 관찰값 | — |
| `E_<시험>_files` | 15 ~ 20 | — |
| `S_<시험> …` | node 관찰 요약(가린 판) | — |
| `Z_browser_procs_left` · `Z_session_end_files` · `browser_closed` · `Z_profile_dirs_left` · `Z_work_dir_left` | 0 · 3 · 3 · 0 · False | 관찰(세션 놓기) |
| `Z_db_client_stderr_lines_total` | 0 | 관찰 |
| `ERR_count` · `HALT_final` · 마지막 줄 | 0 · False · `DONE exit=0 code=OK` | — |

- 줄 수: HALT 없을 때 약 70 줄(흉내 run2 · run3 와 같은 꼴).
- 세션 놓기: 본사 = 위 띠 로그아웃 누름(이 판은 화면 이동뿐 · 쿠키 남음 = L3-1 관찰 대상) → 쿠키 지움 → 브라우저 닫음 → 프로필 폴더 지움. 대리점 = 로그아웃 단추 0 이면 누름 0 → 쿠키 지움 → 닫음.
- 방화벽 허용 창이 뜨면 누르지 않고 회신(#29) — node · 크로미움은 듣는 포트 0(파이프) 공산.
