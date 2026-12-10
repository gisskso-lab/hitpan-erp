# R1 T-01 회차 2 — 실행 전 관문 P15 · §7 ⓒ NCP 백오피스 운영 서버 SQL 실물 대조 원문 기록 · 실측팀 2026-12-11

> 관찰값만 적는다. 맞다 · 틀리다 판정 없음(판정 = 검증팀장). 입회 = 이 폴더의 원문 출력을 그대로 남기는 것으로 갈음(회차 1 과 같은 꼴).
> 근거: 지시 `../../관문_PM/20261208_P15_서버대조_실측팀장지시.md`(지금 sha256 `02e899a764e37f19f1697e6cfae3712cf02315302334b44b8226321cf5075c7d` · 회차 1 때 `40ae9eb6…` 에서 §5 · §6 덧붙음) §2 · §3 · §4 · §6 · 회차 1 원문 기록 `../README.md` · DC-684 · DC-693 · #39
> 칸 이름 = **SQL 일치 · 실행 파일 미대조** (아래 표는 「같음 n / 다름 n」 사실만 적고, 일치 · 불일치 판정 문구는 쓰지 않는다 · DLL 등 실행 파일은 대조 기준이 없어 대조하지 않았다)

## 1. 실행 기록

| 칸 | 값 |
|---|---|
| 손 | 실측팀장(보안상무 안철수 관점 · hp-measurer) |
| 치기 전 대표 보고 (DC-684) | PM 이 드림(2026-12-11 06:05 +09:00 경 · 무엇 = 네 줄 읽기만 · 언제 = P12 뒤 걸음 1 앞 · 누가 = 실측팀장) — PM 전언 |
| 시도 수 | **1** (다시 시도 0) |
| 일시 | 시작 2026-12-11T06:13:58+09:00 · 끝 2026-12-11T06:13:59+09:00 (`try1_meta.txt`) |
| 끝 코드 | **0** |
| 길 | 회차 1 과 같음 — 개발 PC Git Bash `ssh`(OpenSSH_10.2p1, OpenSSL 3.5.5) · 기존 키 `~/.ssh/id_ed25519` · 기존 `known_hosts` · `root@` 백오피스 서버 · `-o BatchMode=yes -o UserKnownHostsFile="$HOME/.ssh/known_hosts" -o StrictHostKeyChecking=yes` · 비밀번호 질문 없음 |
| 서버 주소 | 회차 1 과 같은 기존 출처(PM 자동 메모리 안 기존 NCP 접속 기록 · `root@` 뒤 주소 1 종류 · 기존 `known_hosts` 에 항목 있음을 `ssh-keygen -F` 로 확인)에서 셸 변수로만 넘김 · 이 기록 · 출력 파일 어디에도 적지 않음 |
| 원격 명령 | `remote_cmd.txt` = 지시 §2 23 ~ 26 줄을 `sed -n` 으로 그대로 뽑음(회차 1 `../remote_cmd.txt` 와 `cmp` 바이트 같음) · 한 번의 `ssh` 로 보냄 · 그 밖 원격 명령 0 · 쓰기 · 재시작 · 설정 바꿈 · 새 키 · 계정 · 방화벽 · 포트 0 |
| 작업 폴더 바탕 | `C:/wt/p15r2` HEAD `c7d10df72da957b13360b0e628cc05ebe25f3ef4` (origin/main) |
| 원문 출력 | `try1_out.txt` · 9,168 바이트 · 87 줄 · CR 0 · 고친 것 0 |
| 표준 오류 | `try1_err.txt` · 0 바이트 |
| 가린 것 | 0 — 출력 · 오류에서 서버 주소 grep 0 · IPv4 꼴 grep 0 · `pass|secret|token|key` grep 3 줄은 모두 DLL 파일 이름(`…JsonWebTokens.dll` · `…Tokens.dll` · `…Tokens.Jwt.dll`) · 파일 내용은 읽지 않았고 이름 · 크기 · 시각 · 해시만 나옴 |
| 회차 1 출력과 | `cmp` 로 견줌 — `try1_out.txt` 가 회차 1 `../try1_out.txt` 와 바이트 같음(sha256 둘 다 `31dcfe5e…f71f`) |
| 배포 런 | deploy-ncp 런 목록 맨 위 = `42351296814`(createdAt 2026-11-07T07:26:34Z · updatedAt 2026-11-07T07:38:16Z · success) — 2026-12-11T06:14+09:00 `gh run list --repo gisskso-lab/hitpan-erp --workflow deploy-ncp.yml --limit 1` · 배포 런 새로 0 |

## 2. 관찰 표 — SQL 일치 · 실행 파일 미대조

| 칸 | 관찰값 | 출력 줄 |
|---|---|---|
| `WorkingDirectory` (`hitpan-backoffice-api`) | `/opt/hitpan/backoffice-api` — 지시 §1 ⑴ 값과 글자 같음 | 1 |
| 서버 `.sql` 수 (`installer/backoffice`) | ls 16 · stat 16 · sha256sum 16 · 그 폴더의 `.sql` 아닌 파일 0 | 36 ~ 87 |
| `.sql` 이름 | 지시 §3 16 이름과 견줌 — 서버에만 있는 이름 0 · 기대에만 있는 이름 0 (`diff` 빈 결과) | 56 ~ 87 |
| 파일별 sha256 vs 지시 §3 기대값 | **같음 16 / 다름 0** (이름으로 짝지어 64자 글자 비교 · `join` 후 견줌) | 72 ~ 87 |
| stat 수정 시각 (`.sql` 16) | 서로 다른 값 2 개 — `2026-11-07 16:37:46.670891503 +0900` 1 개 · `2026-11-07 16:37:46.671891494 +0900` 15 개 (UTC 07:37:46.67Z) | 56 ~ 71 |
| stat 시각이 2026-11-07T07:38:16Z(런 `42351296814` 끝 · 지시 §6) 뒤인 파일 수 | **0** (16 개 모두 07:38:16Z 보다 29 초 앞) | 56 ~ 71 |

- 파일별 크기 · sha256 은 회차 1 `../README.md` §2-1 표와 같은 출력(바이트 같음)이라 옮기지 않음 · 전체 = `try1_out.txt` 56 ~ 87 줄.

### 2-1. 참고 관찰 (대조 기준 없음 · 판정 없음)

- `/opt/hitpan/backoffice-api` 최상위 항목의 시각대 밖 항목은 회차 1 과 같음: `appsettings.Development.json` `2026-06-04 16:31:36 +0900` · `appsettings.Production.json` `2026-06-11 17:41:22 +0900`(권한 `-rw-------`) · `..` `2026-11-07 16:38:03 +0900` (출력 5 ~ 8 줄).
- 실행 파일(DLL 등)은 크기 · 시각만 나옴 · 해시 대조 안 함.

## 3. 파일

| 파일 | sha256 |
|---|---|
| `remote_cmd.txt` | `b5d87212c842f4d55de566ac012bbde2533393a183221c61823de158bbd71875` |
| `try1_out.txt` | `31dcfe5e97825adf70b4cc98e491bfaf10a56690e7afe752c0ef828fc69ef71f` |
| `try1_err.txt` | `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855` (0 바이트) |
| `try1_meta.txt` | `f9fca0afb06cddccb2ae9fe128ab7036a5187959a1bbf1ea1186a93168ada74e` |

- 커밋 · 푸시 0(PM 이 성적서 PR 에 올림 · 커밋 SHA 전에는 판정 근거로 세지 않음). 자격증명 · 개인정보 원문 0 · 서버 주소 0.
