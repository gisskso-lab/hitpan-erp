# R1 T-01 실행 전 관문 P15 — §7 ⓒ NCP 백오피스 운영 서버 실물 대조 원문 기록 · 실측팀 2026-12-08

> 관찰값만 적는다. 맞다 · 틀리다 판정 없음(판정 = 검증팀장). 입회 = 이 폴더의 원문 출력을 그대로 남기는 것으로 갈음(지시문 머리 · P16 DESCRIBE 와 같은 꼴).
> 근거: 지시문 `../관문_PM/20261208_P15_서버대조_실측팀장지시.md`(sha256 `40ae9eb6a85a914604251523a3977c1f1c48b0736652f1285c4ec1b3de98f28c`) §2 · §3 · §4 · 지시문 `docs/운영기록/20261204작3_R1_T-01회차1_실측지시문.md` §7 ⓒ · DC-684 · DC-693 · #39
> 칸 이름 = **SQL 일치 · 실행 파일 미대조** (지시문 §4 · ⑸ — 아래 표는 「같음 n / 다름 n」 사실만 적고, 일치 · 불일치 판정 문구는 쓰지 않는다 · DLL 등 실행 파일은 대조 기준이 없어 대조하지 않았다)

## 1. 실행 기록

| 칸 | 값 |
|---|---|
| 손 | 실측팀장(보안상무 안철수 관점 · hp-measurer) |
| 시도 수 | **1** (다시 시도 0) |
| 일시 | 시작 2026-12-08T01:21:50+09:00 · 끝 2026-12-08T01:21:51+09:00 (`try1_meta.txt`) |
| 끝 코드 | **0** |
| 길 | P16 DESCRIBE 회차 2 와 같음 — 개발 PC Git Bash `ssh`(OpenSSH_10.2p1, OpenSSL 3.5.5) · 기존 키 `~/.ssh/id_ed25519` · 기존 `known_hosts` · `root@` 백오피스 서버 · `-o BatchMode=yes -o UserKnownHostsFile="$HOME/.ssh/known_hosts" -o StrictHostKeyChecking=yes` · 비밀번호 질문 없음 |
| 서버 주소 | 기존 출처(PM 자동 메모리 안 기존 NCP 접속 기록 · `root@` 뒤 주소 1 종류 · 기존 `known_hosts` 에 항목 있음을 `ssh-keygen -F` 로 확인)에서 셸 변수로만 넘김 · 이 기록 · 출력 파일 어디에도 적지 않음 |
| 원격 명령 | `remote_cmd.txt` 네 줄 그대로(지시문 §2 와 글자 같음) · 한 번의 `ssh` 로 보냄 · 그 밖 원격 명령 0 · 쓰기 · 재시작 · 설정 바꿈 · 새 키 · 계정 · 방화벽 · 포트 0 |
| 작업 폴더 바탕 | wt97 HEAD `854f47de47f5f5660f14cb514622133390cc9470` |
| 원문 출력 | `try1_out.txt` · 9,168 바이트 · 87 줄 · CR 0 · 고친 것 0 |
| 표준 오류 | `try1_err.txt` · 0 바이트 |
| 가린 것 | 0 — 출력에서 서버 주소 grep 0 · IPv4 꼴 grep 0 · `pass|secret|token|key` grep 3 줄은 모두 DLL 파일 이름(`…JsonWebTokens.dll` · `…Tokens.dll` · `…Tokens.Jwt.dll` · 24 · 28 · 33 줄) · 파일 내용은 읽지 않았고 이름 · 크기 · 시각만 나옴 |

## 2. 관찰 표 — SQL 일치 · 실행 파일 미대조

| 칸 | 관찰값 | 출력 줄 |
|---|---|---|
| `WorkingDirectory` (`hitpan-backoffice-api`) | `/opt/hitpan/backoffice-api` — 지시문 §1 ⑴ 값과 글자 같음 | 1 |
| 서버 `.sql` 수 (`installer/backoffice`) | ls 16 · stat 16 · sha256sum 16 · 그 폴더의 `.sql` 아닌 파일 0 | 36 ~ 87 |
| `.sql` 이름 | 지시문 §3 16 이름과 견줌 — 서버에만 있는 이름 0 · 기대에만 있는 이름 0 (`diff` 빈 결과) | 56 ~ 87 |
| 파일별 sha256 vs 지시문 §3 기대값 | **같음 16 / 다름 0** (이름으로 짝지어 64자 글자 비교 · 아래 §2-1) | 72 ~ 87 |
| stat 수정 시각 (`.sql` 16) | 서로 다른 값 2 개 — `2026-11-07 16:37:46.670891503 +0900` 1 개(`00_backoffice_core.sql`) · `2026-11-07 16:37:46.671891494 +0900` 15 개 | 56 ~ 71 |
| 2026-11-07T07:26Z 와의 앞뒤 | 16 개 모두 **뒤** — UTC 로 2026-11-07T07:37:46.67Z · 07:26:00Z 보다 11 분 46 초 뒤 · 앞 0 · 16 개 사이 차이 1 ms 미만 | 56 ~ 71 |
| 「몇 분을 넘어 늦은 파일」 수 | 지시문 §1 ⑶ · §4 의 「몇 분」에 수치가 없어 셈 기준 없음 — 위 시각 사실만 적음(판정 = 검증팀장) | — |

### 2-1. 파일별 (서버 sha256 = 지시문 §3 기대값과 같은 글자인지)

| 이름 | 크기(바이트) | 서버 sha256 앞 12 | 기대값과 |
|---|---|---|---|
| 00_backoffice_core.sql | 49162 | ddc836372239 | 같음 |
| 10_backoffice_payment.sql | 3635 | e527361a5274 | 같음 |
| 11_backoffice_payment_z3_approved_at.sql | 2582 | bc3644b65ba5 | 같음 |
| 20_backoffice_telemetry.sql | 6829 | 09c21542d28e | 같음 |
| 30_backoffice_tenants_extra_accounts.sql | 1984 | 528bbdd93b04 | 같음 |
| 31_backoffice_z2_landing_signups_tenant_fk.sql | 10294 | f63b2369f9d6 | 같음 |
| 32_backoffice_s2_owner.sql | 1927 | 977ba94ec79c | 같음 |
| 40_backoffice_cs.sql | 6220 | 66f40889db0b | 같음 |
| 41_backoffice_cs_kb.sql | 6158 | 070ae03ae25a | 같음 |
| 42_backoffice_cs_stages.sql | 2471 | e693d15df36a | 같음 |
| 43_backoffice_promotion_legacy_align.sql | 4976 | 5f44476062f0 | 같음 |
| 44_backoffice_pricing_plan_columns.sql | 4617 | 562388b62514 | 같음 |
| 45_backoffice_cs_outbound_retention.sql | 7590 | 7fb8e89a93fa | 같음 |
| 46_backoffice_email_send_history.sql | 5277 | ba2f00e24d32 | 같음 |
| 90_seed_permissions.sql | 9185 | 3f39911270d7 | 같음 |
| 91_seed_admin.sql | 2277 | ad455f53e818 | 같음 |

- 비교는 64 자 전체로 했다(위 표는 앞 12 자만 옮김 · 전체 = `try1_out.txt` 72 ~ 87 줄). 기대값은 지시문 35 ~ 50 줄을 그대로 뽑아 이름순으로 짝지음.

### 2-2. 참고 관찰 (대조 기준 없음 · 판정 없음)

- `/opt/hitpan/backoffice-api` 최상위 항목 31 줄(`.` · `..` 포함). 대부분 `2026-11-07 16:37:45 ~ 16:37:47 +0900`.
- 그 시각대 밖 항목: `appsettings.Development.json` `2026-06-04 16:31:36 +0900` · `appsettings.Production.json` `2026-06-11 17:41:22 +0900`(권한 `-rw-------`) · `..`(= `/opt/hitpan`) `2026-11-07 16:38:03 +0900`.
- 실행 파일(DLL · `HitPan.Backoffice.API` 등)은 크기 · 시각만 나옴 · 해시 대조 안 함(지시문 §4 ⑸ 「실행 파일 미대조」).

## 3. 파일

| 파일 | sha256 |
|---|---|
| `remote_cmd.txt` | `b5d87212c842f4d55de566ac012bbde2533393a183221c61823de158bbd71875` |
| `try1_out.txt` | `31dcfe5e97825adf70b4cc98e491bfaf10a56690e7afe752c0ef828fc69ef71f` |
| `try1_err.txt` | `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855` (0 바이트) |
| `try1_meta.txt` | `331486c78aba8b5947fb3a4e672e76de19d66fcb392bbeb1a3d394caeaf713f3` |

- 커밋 · 푸시 0(PM 이 성적서 PR 에 올림 · 커밋 SHA 전에는 판정 근거로 세지 않음). 자격증명 · 개인정보 원문 0 · 서버 주소 0.
