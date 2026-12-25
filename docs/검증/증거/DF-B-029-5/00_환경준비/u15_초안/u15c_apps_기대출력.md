# u15c_apps.ps1 기대 출력 (세움 3/5 · API + 스키마 · 웹 · C1 · C3) · 실측팀

| 칸 | 값 |
|---|---|
| 근거 | 실측계획 §3 C1 · C3 · §7 P1 · P6 · API `Program.cs:161-172`(자동 스키마) · 웹 `Program.cs:33`(DP 키 경로) · `:104`(API 주소) |
| 입력 | `-Root` · `-DbPort 3317` · `-ApiPort 5258` · `-WebPort 5171` · `-DbName` |
| 쓰는 것 | `C:\R1\u15\log\{api,web}_{stdout,stderr}.log` · `run\{api,web}.pid` · `run\dpkeys\` · dotnet 프로세스 2(127.0.0.1 만) |
| 값 다루기 | 접속 문자열(비밀번호 칸 없음 · 조각 이음) · JWT 비밀 · 페퍼 2 = 이 창 **프로세스 범위**에만 넣고 두 프로그램 띄운 뒤 바로 지움 · 출력 = 이름만 |
| 🔴 방화벽 허용 창 | 뜨면 누르지 말고 회신 |

| 키 | 기대 꼴 | 멈춤 |
|---|---|---|
| `C0_db_pid_alive` · `C0_dlls_present` · `C0_dotnet` | True · True · path | 하나라도 아니면 HALT |
| `C0_port_5258/5171_listen_before` | 0 · 0 | >0 → HALT |
| `C1_<이름>_<범위>` 9 줄 · `C1_set_count` · `C1_HALT` | unset ×9 · 0 · no | **set 하나라도 → 멈춤 ⑦ → PM → 대표(P6) · 지우지 않음** |
| `E1_<이름>=set:<범위>` | 나오면 그 이름만(값 0) | 멈춤 이름 8(스키마 폴더 · 시드 해시 · 접속 문자열 2 · Cloudflare BaseDomain · 시작 훅 3) 중 set → `HALT reason=env_name_set` · 알림 이름(JWT · URL 등)은 이 덩어리가 프로세스 범위에서 덮으므로 관찰만 (개발 PC 흉내 때 `E1_HITPAN_BO_JWT_SECRET=set:Process+User` 가 나옴 = 개발 PC 사용자 범위 · 실측 PC 와 무관) |
| `E1_halt_name_set_count` | 0 | — |
| `C2b_process_env_names` | 12 이름 | 값 0 |
| `C3a_api_pid` · `C3a_healthz_200_after_sec` | 숫자 · ≤90 | 안 뜨면 `HALT reason=api_not_up`(로그는 남음) |
| `C3b_web_pid` · `C3b_login_page_200_after_sec` | 숫자 · ≤90 | 안 뜨면 HALT |
| `C3b_admin_tenants_no_cookie_code` | 관찰값(쿠키 없이 보호 주소 · 302 예상되나 **기대값 아님**) | — |
| `C_env_cleared_count` | 12 | — |
| `C4_listen_3317/5258/5171` | 127.0.0.1 | 밖 주소 → HALT + 자기 dotnet 끔 |
| `C4_3306_listen_count` | 1 | 관찰 |
| `C5_mig_applied_lines` · `C5_mig_skip_lines` · `C5_mig_file_names_seen` | 15 · 0 · 00 ~ 90 파일 이름(91 은 경고 줄에만) | 관찰 — 91_seed_admin 은 `${HITPAN_BO_SEED_ADMIN_HASH}` 미설정이라 건너뜀(`SchemaMigrator.cs:121-123`) = P4(시드 관리자 안 씀)와 같음 |
| `C5_api/web_crit_lines` · `_fail_lines` | 0 기대 아님 · 관찰 | — |
| `C3_cloudflare_lines` · `C3_cloudflare_lines_token_shape` | 관찰 · 0 | 계획 §3 C3 |
| `ERR_count` · `HALT_final` · `DONE exit=0` | 0 · False | — |

- 줄 수: HALT 없을 때 43 줄 + `E1_` 줄 수.
- 미확인: 실측 창 셸이 명령 끝에 자식 프로세스를 같이 끄는지(끄면 `u15d` 의 D0 에서 DB 연결 실패로 드러남) · `Start-Process -WindowStyle Hidden` + 출력 돌림 조합에서 콘솔 창이 보이는지(보이면 닫지 말 것).
