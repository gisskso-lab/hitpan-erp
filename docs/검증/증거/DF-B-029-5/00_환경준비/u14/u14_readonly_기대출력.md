# u14_readonly.ps1 기대 출력 (작4 순서 ① · 읽기만 덩어리) · 실측팀

| 칸 | 값 |
|---|---|
| 근거 | `docs/검증/선행/20261223_작4_고치기전빨강_실측계획_실측팀.md` §6 U1 ~ U3 · §3 C1 · §7 순서 ① · P6 |
| 대상 파일 | `u14_readonly.ps1` · UTF-8 BOM · LF · 188 줄 · sha256 `ebf71832947e4dc97c060f8f260750cf7dc189f7cc49a95952b316e487d6ba38` |
| 실행 | 0 (이 문서 · 덩어리 작성까지) · 정적 점검 = 구문 해석 오류 0 · 변수 이름 대소문자 변형 0 · `-match` 0 · 빈 catch 0 · `\uXXXX` 0 |
| 부르는 명령 | `Get-Command` · `Test-Path` · `Join-Path` · `Get-ChildItem` · `Get-Process` · `Get-NetTCPConnection` · `Get-Service` · `Get-NetFirewallProfile` · `Write-Output` · `Select/Sort/Where/ForEach-Object` + 외부 실행 1 = `dotnet --list-runtimes` · `dotnet --list-sdks`(호스트 명령 · SDK 첫 실행 아님) · `FileVersionInfo` 읽기 · `DriveInfo` 읽기 |
| 안 하는 것 | 쓰기 · 설치 · 서비스 · 방화벽 · 레지스트리 쓰기 · 재부팅 · 네트워크 듣기 · 환경 변수 바꿈 · `exit` 0 (붙여 넣은 창을 닫지 않음) |
| U4 | 이 덩어리 밖 — 보호 주소 · 대리점 로그인 길은 고정한 SHA 의 라우트에서 개발 PC 글자 대조로 뽑음(계획 §6 U4) |

## 줄 수

- 고정 39 줄 + 가변 = `N`(런타임) + `M`(SDK) + `K`(Program Files 의 MariaDB*/MySQL* 폴더) + `L`(DB 프로세스 듣는 포트) + `S`(maria/mysql 서비스) + `E`(ERR 줄).
- 가변 개수는 바로 앞 `*_count` 줄 값과 같아야 한다. `ERR_count` = `E`.
- 어떤 칸에서 ERR 가 나면 그 칸의 고정 줄이 빠질 수 있다(빠진 키 = ERR 키로 확인).

## 줄별 뜻 (나오는 차례)

| # | 키 | 값 꼴 | 뜻 |
|---|---|---|---|
| 1 | `U14_begin_utc` | `yyyy-MM-ddTHH:mm:ssZ` | 시작 시각 UTC |
| 2 | `U14_begin_kst` | `…+09:00` | 시작 시각 KST |
| 3 | `ENV_psver` | `5.1.x` | PowerShell 판 |
| 4 | `ENV_osver` | `10.0.x.x` | OS 판 |
| 5 | `U1_dotnet_on_path` | yes/no | PATH 에 `dotnet` 실행 파일 있음 |
| 6 | `U1_dotnet_programfiles` | yes/no | `Program Files\dotnet\dotnet.exe` 있음 |
| 7 | `U1_dotnet_used` | path/programfiles/none | 아래 두 명령에 쓴 것 · `none` = dotnet 「없음」 |
| 8 | `U1_runtime_exit` | 숫자/na | `--list-runtimes` 끝 코드 · `na` = dotnet 없음 |
| 9 | `U1_runtime_count` | N | 런타임 줄 수(0 = 없음) |
| +N | `U1_runtime_i` | `이름 버전` | 예 `Microsoft.AspNetCore.App 8.0.x` · `[경로]` 부분 잘라 냄 |
| 10 | `U1_sdk_exit` | 숫자/na | `--list-sdks` 끝 코드 |
| 11 | `U1_sdk_count` | M | SDK 줄 수(0 = 없음) |
| +M | `U1_sdk_i` | 버전 | `[경로]` 잘라 냄 |
| 12 | `U2_pf114_dir` | yes/no | `Program Files\MariaDB 11.4\bin` 있음(설치기 `HitPan-Universal.iss:457` 자리) |
| 13 | `U2_pf114_mariadbd` | yes/no | `mariadbd.exe` 있음 |
| 14 | `U2_pf114_mysqld` | yes/no | `mysqld.exe` 있음 |
| 15 | `U2_pf114_installdb` | yes/no | `mariadb-install-db.exe` 또는 `mysql_install_db.exe` 있음(별 datadir 초기화 재료) |
| 16 | `U2_pf114_client` | yes/no | `mariadb.exe` 또는 `mysql.exe` 있음 |
| 17 | `U2_pf114_version` | 버전/none/empty | 서버 실행 파일 버전 자원(ProductVersion) · 실행하지 않고 읽음 |
| 18 | `U2_pfdir_count` | K | Program Files · Program Files (x86) 바로 아래 `MariaDB*` · `MySQL*` 폴더 수 |
| +K | `U2_pfdir_i` | 폴더 이름 | 예 `MariaDB 11.4` (이름만 · 경로 0) |
| 19 | `U2_proc_mysqld` | 숫자 | 떠 있는 `mysqld` 프로세스 수 |
| 20 | `U2_proc_mariadbd` | 숫자 | 떠 있는 `mariadbd` 프로세스 수 |
| 21 | `U2_listen_count` | L | 위 프로세스가 듣는 (포트:이름) 수 |
| +L | `U2_listen_i` | `포트:프로세스이름` | 예 `3306:mariadbd` · 주소 · PID 0 |
| 22 | `U2_svc_count` | S | 이름에 maria/mysql 든 서비스 수 |
| +S | `U2_svc_i` | `이름,상태,시작유형` | 상태 = run · down · pause · start_pend · down_pend · cont_pend · pause_pend · other (영문 상태 낱말을 바꿔 찍음 — 멈춤 낱말 검사와 안 섞임) |
| 23 ~ 25 | `U3_fw_Domain` · `U3_fw_Private` · `U3_fw_Public` | True/False | 방화벽 프로필 켜짐(ActiveStore = 실효 값) · 규칙 바꿈 0 |
| 26 ~ 34 | `C1_{이름}_{범위}` | set/unset | 이름 3(`CLOUDFLARE_API_TOKEN` · `CLOUDFLARE_ZONE_ID` · `CLOUDFLARE_ACCOUNT_ID`) × 범위 3(Process · User · Machine) · `IsNullOrWhiteSpace` 결과만 · 값 · 길이 출력 0 · 값을 변수에 담지 않음 |
| 35 | `C1_set_count` | 0 ~ 9 | set 개수 |
| 36 | `C1_HALT` | yes/no | `C1_set_count` > 0 이면 yes |
| 37 | `DISK_sys_free_GB` | 정수 | 시스템 드라이브 남은 용량(GB · 내림) |
| 38 | `ERR_count` | E | ERR 줄 수 |
| 39 | `DONE exit=0` | 고정 | 덩어리 끝까지 옴 |
| 중간 | `ERR {키}=메시지첫줄` | — | catch 에서만 · 홈 경로 → `<home>` · 사용자 이름 → `<user>` · 대소문자 무관 `stop` → `st_p` · 120 자 자름 |

## 멈춤 조건

| 조건 | 처리 |
|---|---|
| 🔴 `C1_` 아홉 줄 중 `set` 하나라도 (= `C1_HALT=yes`) | **멈춤 ⑦ → PM → 대표 보고**(계획 §7 P6) · 실측 창에서 `$env:` 로 비우는 것도 하지 않음 · 다음 순서 ② 세움 진행 0 |
| `C1_` 줄이 9 줄 미만(그 자리에 `ERR C1_…`) | 「모두 unset」이 서지 않음 → 관찰값 그대로 PM 가름(실측팀 판정 0) |
| `DONE exit=0` 줄이 안 나옴 | 덩어리 중간 끊김 → 받은 줄까지 증거 · PM 에 돌려줌 |
| 실행 중 방화벽 · UAC · 그 밖 승인 창이 뜸 | 누르지 않고 그 자리 멈춤(#29) — 이 덩어리는 듣기 0 이라 뜨지 않아야 함 · 뜨면 관찰값으로 남김 |

## 판단 재료로만 쓰는 곳 (실측팀 판정 0 · 기대값 아님)

- U1: `Microsoft.AspNetCore.App 8.*` 줄 유무 → 없으면 자체 포함 게시본(계획 §6 U1).
- U2: `U2_pf114_*` · `installdb` · 듣는 포트 → 별 datadir · 별 포트 시험 DB 가능 여부 · 없으면 포터블 zip 대안(§6 U2).
- U3: 프로필 켜짐만 봄. 창이 뜰지 더 가까운 재료(`NotifyOnListen` · 기본 들어옴 동작)는 지시 범위(Name · Enabled) 밖이라 넣지 않음 — PM 이 원하면 같은 읽기 cmdlet 의 칸만 더하면 됨.
