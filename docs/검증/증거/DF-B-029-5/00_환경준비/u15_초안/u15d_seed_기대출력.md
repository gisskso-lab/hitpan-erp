# u15d_seed.ps1 기대 출력 (세움 4/5 · 실측 계정 2 + 시험 고객 행) · 실측팀

| 칸 | 값 |
|---|---|
| 판 | **고친2 판** sha256 `0b804cde392500ee6eb0e095291dc927642e1ac8dc5172417834fcb1813a1487`(BOM · LF · 211 줄 · 클라이언트 `--raw` · 설계메모 §12) · 앞 판 `8435c5744cc5640e85caf125e8fdb9d9e05934dd0394c6c57451c9c59c81ce07`(1c4fb232 · 실물 꼴 흉내 E4 = `D4_ACT01=parse_no` · `D4_TRL01=parse_no` 인데 `HALT_final=False` — 조용히 지나감) · ~~고친 판 `8435c574…`(209 줄)~~ · 옛 판 `26d102ad15b73891d8e629934749a3ce4d935ed8f4d4d477709974ecec56ae58`(dd83738a · u15b 와 같은 꼴 결함 — 흉내 A4 에서 `D0_schema_migrations_rows=WARNING: …` → `HALT reason=db_not_empty` 재현 · 설계메모 §11) |
| 클라이언트 호출 (고친 것) | stdout · stderr 나눠 받음(파싱 = stdout 만) · `--skip-ssl-verify-server-cert`(시험 서버 127.0.0.1 · 비밀번호 없음 · 설계 Q3) · 고친2 = `--raw`(파이프 출력에서 값 속 탭 → 글자 `\t` 막음 · D4 두 곳 CONCAT_WS 8 칸 · 6 칸) |
| 🔴 D4 읽는 법 (고친2) | `D4_ACT01=parse_no` · `D4_TRL01=parse_no` 는 HALT 를 걸지 않음(앞 판부터 그대로) — 나오면 값 칸 못 읽음으로 회신 |
| 근거 | 실측계획 §4(L3-1 · L3-3 · L4-1 · L4-2 실행 전 상태) · §7 P4 · P5 · #13 · 로그인 표 = API `BackofficeAuthController.cs:43-45`(platform_admins) · `:96-101`(reseller_accounts + resellers) · 삭제 길 = `TenantsAdminController.cs:224-272`(별칭 빈 고객은 404 → 시험 행 별칭 채움) |
| 입력 | `pub\tools\u15_test_rows.sql`(합성 값 · ASCII · sha256 `3e4b04fc…210d`) · `pub\tools\BCrypt.Net-Next.dll`(nuget 4.1.0 net35 · `79aba09d…86fa`) |
| 비밀번호 | 이 PC 에서 무작위 8 자리 2 개 → `%LOCALAPPDATA%\R1_u15_secret\u15_accounts.txt` 에만(사용자 프로필 · 깃 · 증거 폴더 밖) · DB = BCrypt 해시만 · 해시 넣는 SQL 임시 파일은 곧바로 지움 · 출력 0 |
| 계정 | 본사 `hq-u15@example.invalid`(super_admin) · 대리점 `rs-u15@example.invalid`(reseller_admin · 대리점 `U15RS01`) — 시드 관리자 안 씀 |

| 키 | 기대 꼴 | 멈춤 |
|---|---|---|
| `D0_schema_migrations_rows` | 15 | 관찰 |
| `D0_platform_admins_rows` · `D0_tenants_rows` | 0 · 0 | 아니면 `HALT reason=db_not_empty` |
| `D0_secret_dir_exists_before` | no | yes → HALT |
| `D1_columns_expected` · `D1_columns_found` | 69 · 69 | 다르면 `HALT reason=column_mismatch`(INSERT 전) |
| `D2_rows_sql_sha256` · `D2_rows_sql_exit` · `D2_rows_sql_out_lines` | `3e4b04fc…` · 0 · 0 | exit≠0 → HALT |
| `D3_secret_file_written` · `D3_hash_len` · `D3_accounts_sql_exit` · `D3_accounts_sql_file_removed` | yes · 60,60 · 0 · True | exit≠0 → HALT |
| `D4_ACT01 …` | tenants=1 status=active devices=1 etax=1 rewards=1 serial_attempts=1 payments=1 signups=1 | L4-1 실행 전 상태 |
| `D4_TRL01 …` | 같은 꼴 · status=trial | L4-2 실행 전 상태 |
| `D4_accounts …` | platform_admins=1 super_admin_active=1 resellers=1 reseller_accounts_active=1 tenants_total=2 tenants_trial=1 | — |
| `D5_admin_login_code` · `D5_reseller_login_code` | 관찰값(200 이면 계정이 들어가짐) · 응답 본문 · 토큰 버림 | `-SkipLoginCheck` 면 `D5_login_check=skipped` |
| `D9_client_stderr_lines_total` (새) | `0 first_words=none` | 0 아니면 첫 단어로 회신 — 판정은 exit · 값 칸으로 |
| `ERR_count` · `HALT_final` · `DONE exit=0` | 0 · False | — |

- 줄 수: **24 줄**(옛 23 + `D9_client_stderr_lines_total`) — 흉내 A5 · A5b. D5 는 API 로그인만(브라우저 쿠키 0) — L3-1 실행 전 상태 「쿠키 0」 안 깸 · 넣을지 = PM 결정 칸 Q4.
