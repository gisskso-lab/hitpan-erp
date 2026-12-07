# R1 T-01 실행 전 관문 P16 — 운영 백오피스 DB DESCRIBE(#13) 원문 기록 · 실측팀 2026-12-07

> 관찰값만 적는다. 맞다 · 틀리다 판정 없음(판정 = 검증팀장). 입회 = 이 폴더의 원문 출력을 그대로 남기는 것으로 갈음(PM 지시).
> 근거: 결정 대장 DC-684(실측팀장이 치고 검증팀장 입회 · 대표 보고) · DC-693(기존 운영 계정으로 읽기만 · 세션 READ ONLY · 고정 명령만 · 새 계정 · 방화벽 · 포트 · 키 0) · `docs/검증/병렬이슈/20261207_R1_T-01_P16_운영읽기질의_검증팀.md` §3 · `20261207_R1_T-01_P16_질의4칸뺌_검증팀.md` §4 표

## 1. 실행 기록

| 칸 | 값 |
|---|---|
| 손 | 실측팀장(보안상무 안철수 관점 · hp-measurer) |
| 일시 | 회차 1 = 2026-12-07T19:49:58+09:00 (실패 · 아래) · 회차 2 = 시작 2026-12-07T19:50:34+09:00 · 끝 2026-12-07T19:50:35+09:00 |
| 길 | 개발 PC → 10/11 승인 때 쓴 NCP SSH 그대로(`root@` 백오피스 서버 · 기존 키 `~/.ssh/id_ed25519` · 기존 `known_hosts` 항목) · 서버 안 `mysql --default-character-set=utf8mb4 -t` 를 유닉스 소켓 · 비밀번호 없이 부름 · 고정 글은 표준 입력으로만 보냄(서버에 파일 올림 0) · 주소는 이 기록에 새로 적지 않음 |
| 클라이언트 | Git Bash `ssh` (OpenSSH_10.2p1) |
| 작업 폴더 바탕 | wt94 HEAD `cf2ab83db588ac77fb1341593be508c6669972e4` |
| 고정 글 | `describe_fixed.sql` · sha256 `42d1dd6ffced9b8764dae9ec5ebfebd0432af3cbb7c539b965a2f44d54ce69df` · LF · BOM 없음(첫 3 바이트 `SET`) · CR 0 · 첫 줄 `SET SESSION TRANSACTION READ ONLY;` · 둘째 줄 `START TRANSACTION READ ONLY;` · 끝 줄 `ROLLBACK;` · 회차 1 · 2 같은 글(회차 2 직전 sha256 다시 잼 = 같음) |
| 원문 출력 | `describe_out.txt` · sha256 `b64089f90d161ec65dfbc1a789f8cb270e66d481f421a67e7ab055b54d3113ab` · 22,660 바이트 · 114 줄 · 고친 것 0 |
| 표준 오류 | `describe_err.txt` · 0 바이트(sha256 = 빈 파일 `e3b0c442…b855`) |
| 끝 코드 | 회차 2 = **0** (`run2_meta.txt` · sha256 `d47f0abff1305ba7786cc4102915d60758d2bee85ea7a8e324f682e33b3acbb0`) |

### 1-1. 회차 1 실패 사유(다시 치기 전 적음)

- 끝 코드 255 · 표준 오류 `Host key verification failed.` (`try1_describe_err.txt` · sha256 `a963a69eebf728ac9186fe4b1f1b671e17d6ae1278cebffff104047265b5e8cd` · `try1_describe_out.txt` 0 바이트). 서버 인증 전 단계에서 끊김 = 서버에서 실행된 명령 0.
- 원인 관찰(연결 없이 `ssh -G` 로 확인): Git Bash `ssh` 가 `userknownhostsfile` 을 한글 사용자 폴더 이름이 깨진 경로로 풀었다(`/c/Users/<깨진 글자>/.ssh/known_hosts`). 실제 `~/.ssh/known_hosts` 에는 그 서버 항목(ed25519 · rsa · ecdsa) 이 이미 있다(`ssh-keygen -F` 로 확인 · 파일 바꿈 0).
- 회차 2 = 같은 고정 글 · 같은 키 · 같은 서버 · 명령줄에 `-o UserKnownHostsFile="$HOME/.ssh/known_hosts" -o StrictHostKeyChecking=yes` 만 덧붙임(기존 파일을 가리킴 · 새 키 수락 0 · 설정 파일 바꿈 0). 비밀번호 질문 없음.

## 2. 바뀐 것 0 확인 — 무엇으로

| 확인 | 결과 |
|---|---|
| 고정 글에 쓰기 낱말 | `insert|update|delete|drop|alter|create|grant |replace|truncate|load|into` grep 0 줄 — 글 안 문장 = `SET SESSION TRANSACTION READ ONLY` · `START TRANSACTION READ ONLY` · `SELECT`(@@변수 · `DATABASE()` · `CURRENT_USER()` · `information_schema` 만) · `SHOW GRANTS` · `ROLLBACK` |
| 세션 읽기 전용 | `@@session.transaction_read_only` = 1 (처음 · 끝 두 번 다 · 출력 4 째 · 마지막 표) |
| 오류 0 | 표준 오류 0 바이트 · 끝 코드 0 = 모든 문장이 돌았고 거절된 문장 0 |
| 서버에 보낸 것 | 원격 명령 = `mysql --default-character-set=utf8mb4 -t` 하나 · 입력 = 표준 입력 · systemctl · 파일 쓰기 · 설정 바꿈 · 재시작 0 |
| 데이터 줄 읽기 | 업무 표에서 줄을 읽는 SELECT 0 (`TABLE_ROWS` 도 고르지 않음) |
| 못 한 확인 | 서버 쪽 전후 대조(binlog 위치 등)는 고정 글 밖이라 치지 않음 |

## 3. 관찰값 요약(판정 없음 · 원문 = `describe_out.txt`)

| 칸 | 관찰값 | 출력 줄 |
|---|---|---|
| 서버 판 | `8.0.45-0ubuntu0.24.04.1` · comment `(Ubuntu)` | 4 |
| 접속 글자판 | client · connection · results = `utf8mb4` · `collation_connection` = `utf8mb4_0900_ai_ci` | 9 |
| `DATABASE()` | `NULL` (명령줄에 DB 지정 안 함) · 그 때 `@@character_set_database` = `utf8mb4` · `@@collation_database` = `utf8mb4_0900_ai_ci` | 14 |
| 시스템 4 개 밖 스키마 | `hitpan_backoffice` 하나 · 기본 `utf8mb4` / `utf8mb4_unicode_ci` | 31 |
| 표 4 존재 | 4 개 모두 `hitpan_backoffice` 안 · 모두 InnoDB · 표 맞춤 모두 `utf8mb4_unicode_ci` · 다른 스키마에 같은 이름 표 0 | 36 ~ 39 |
| 칸 수 | `bo_email_send_history` 9 · `landing_signups` 14 · `serial_verify_attempts` 7 · `tenants` 35 | 44 ~ 108 |
| 접속 계정 | `root@localhost` | 19 |
| 권한 요약 | `SHOW GRANTS` 3 줄 — ① 정적 권한 다수 `ON *.* TO root@localhost WITH GRANT OPTION` ② 동적 권한 다수(`…_ADMIN` 류) `WITH GRANT OPTION` ③ `GRANT PROXY ON ''@'' … WITH GRANT OPTION` · 비밀번호 · 해시 모양 0 (`IDENTIFIED` · `*`+40 hex · `$A$` grep 0) | 22 ~ 26 |

### 3-1. §3 칸마다 있음 / 없음

| 표 | 칸 | 있음/없음 | 차례 · 형 · NULL · 기본값(QUOTE) · 맞춤 |
|---|---|---|---|
| landing_signups | signup_id | 있음 | 1 · bigint unsigned · NO · NULL · — |
| | company_name | 있음 | 4 · varchar(120) · NO · NULL · utf8mb4_unicode_ci |
| | email | 있음 | 5 · varchar(100) · NO · NULL · utf8mb4_unicode_ci |
| | desired_domain | 있음 | 8 · varchar(255) · YES · NULL · utf8mb4_unicode_ci |
| | agree_terms | 있음 | 10 · tinyint(1) · NO · `'0'` · — |
| | agree_privacy | 있음 | 11 · tinyint(1) · NO · `'0'` · — |
| | status | 있음 | 12 · varchar(20) · NO · `'submitted'` · utf8mb4_unicode_ci |
| | tenant_id | 있음 | 14 · varchar(36) · YES · NULL · utf8mb4_unicode_ci |
| tenants | tenant_id | 있음 | 1 · varchar(36) · NO · NULL · utf8mb4_unicode_ci |
| | company_name | 있음 | 4 · varchar(100) · NO · NULL · utf8mb4_unicode_ci |
| | domain_alias | 있음 | 7 · varchar(255) · YES · NULL · utf8mb4_unicode_ci |
| | status | 있음 | 11 · varchar(20) · NO · `'trial'` · utf8mb4_unicode_ci |
| | license_key_hash | 있음 | 17 · varchar(256) · NO · `''`(빈 글자) · utf8mb4_unicode_ci |
| | owner_account_id | 있음 | 32 · varchar(100) · YES · NULL · utf8mb4_unicode_ci |
| bo_email_send_history | (표) | 있음 | InnoDB · utf8mb4_unicode_ci |
| | to_email | 있음 | 2 · varchar(200) · NO · NULL · utf8mb4_unicode_ci |
| | result | 있음 | 4 · varchar(20) · NO · NULL · utf8mb4_unicode_ci |
| serial_verify_attempts | tenant_id | 있음 | 2 · varchar(36) · YES · NULL · utf8mb4_unicode_ci |
| | result | 있음 | 6 · varchar(20) · NO · NULL · utf8mb4_unicode_ci |

- 글자 칸 맞춤: 위 §3 글자 칸 15 개 모두 `utf8mb4_unicode_ci`. 표 4 개의 글자 칸 전체(43 개)도 모두 `utf8mb4_unicode_ci`(기계 셈 `uniq -c` = 43). 「글자 칸 6」이 어느 여섯인지는 §3 글에 이름이 없어 15 개 전부를 적었다.
- 비밀번호 · 평문 꼴 칸: 표 4 개 칸 이름에 `pass|pwd|_pw|plain|secret` grep = **0**. 열쇠 · 해시 · 토큰 이름 칸(참고 · 판정 없음) = `landing_signups.signup_token` · `.biz_no_hash` · `serial_verify_attempts.submitted_hash` · `tenants.license_key_hash` · `.anthropic_api_key_encrypted` · `.anthropic_api_key_last4` · `.anthropic_key_status` · `.ai_token_monthly_limit` · `.ai_token_extra`.
- 고정 글은 검증팀 §4 표 5 의 `SHOW FULL COLUMNS` 대신 PM 지시대로 `information_schema.COLUMNS` 를 썼다 — 형 · NULL · 기본값 · 글자판 · 맞춤은 같이 나오고, `Key` · `Extra` · `Privileges` · `Comment` 칸은 이 출력에 없다.

## 4. 파일

| 파일 | sha256 |
|---|---|
| `describe_fixed.sql` | `42d1dd6ffced9b8764dae9ec5ebfebd0432af3cbb7c539b965a2f44d54ce69df` |
| `describe_out.txt` | `b64089f90d161ec65dfbc1a789f8cb270e66d481f421a67e7ab055b54d3113ab` |
| `describe_err.txt` | `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855` (0 바이트) |
| `run2_meta.txt` | `d47f0abff1305ba7786cc4102915d60758d2bee85ea7a8e324f682e33b3acbb0` |
| `try1_describe_out.txt` | `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855` (0 바이트) |
| `try1_describe_err.txt` | `a963a69eebf728ac9186fe4b1f1b671e17d6ae1278cebffff104047265b5e8cd` |

- 커밋 · 푸시 0(PM 이 성적서 PR 에 올림 · 커밋 SHA 전에는 판정 근거로 세지 않음). 자격증명 · 개인정보 원문 0 · 서버 주소 0.
