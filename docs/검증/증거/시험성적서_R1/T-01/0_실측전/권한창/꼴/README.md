# ㉻ 권한 창 확인: 꼴(표본 서버 · fetch 시험) — 검증팀 고정 2026-12-07

| 칸 | 값 |
|---|---|
| 근거 | CTO 고름 `docs/검증/병렬이슈/20261207_R1_T-01_재검토14_P2_CTO고름.md` §3 ㉻ 열 · §3-1 · §5 차례 1 (가지 `docs/20261205-03-작3-일괄고침` 머리 `060c69da`) |
| 꼴 고정 | 검증팀(데이비드 박 관점) · 근거 문서 = `docs/검증/병렬이슈/20261207_R1_T-01_㉻_꼴고정_검증팀.md` |
| 실행 · 원본 증거 | **실측팀** (§3-1 단락) · 판정 ⒜ ⒝ ⒞ = **검증팀** (SoD) |
| 검증팀이 한 것 | 글 쓰기 + `node --check` 문법 확인(개발 PC Node v22.14.0)뿐 · **아무것도 실행하지 않음**(표본 서버 · 브라우저 · 접속 0) |

## 1. 파일 · sha256

| 파일 | 줄 수 | sha256 (LF · 이 작업 폴더 바이트 = 깃 객체 바이트) | sha256 (CRLF · `core.autocrlf=true` 로 꺼낸 사본) |
|---|---|---|---|
| `sample-server.mjs` | 107 | `a7b320a109b9807be044f4b3228b03d6878b080b5c77ab57b12c0e1914195441` | `eba5a0bf8fe9139f09ff0c8d2e85d41027e62ec43bc368aa51ca890c03c79ad8` |
| `probe.mjs` | 124 | `33f9e48926e1151b13368291969e5f63223c35e89aa2bc65c1109f92edae9d11` | `a8d8ecacc68aae7224b7223e3e1af96b59f8416fd32b844722b627dc2ccf3784` |

- 이 PC 는 `core.autocrlf=true`(system 범위 `C:/Program Files/Git/etc/gitconfig`)라 꺼낸 사본이 CRLF 일 수 있음 → 두 값 중 하나와 맞으면 같은 꼴. 둘 다 아니면 실행 0 → 검증팀.
- 커밋 뒤 정본 = 그 커밋 SHA 의 깃 객체(LF) 해시. PM 이 커밋 SHA 를 성적서에 적음.

## 2. 실행 순서 (실측팀 · 개발 PC · PowerShell · 명령은 ASCII 만)

> 장소 = 개발 PC 스크래치 **새 폴더**(레포 · worktree · `C:\R1` 밖) · 그 폴더에 Playwright 1.65.2 가 깔려 있고 chromium-1255 를 씀(P17 과 같은 판). 실측 PC · 시험 PC · 운영 · DB · 5234 · 5257 · 우리 도메인 · 터널 접속 0 · 로그인 0 · 아르고스 호출 0. 화면에서 다른 창이 브라우저 창 자리와 겹치지 않게 둔다(사진 = 창 사각형을 화면에서 그대로 떠냄).

| # | 할 일 | 명령 꼴 | 남길 줄 |
|---|---|---|---|
| 1 | 두 파일을 스크래치 폴더로 복사 · 해시 대조 | `Get-FileHash -Algorithm SHA256 .\sample-server.mjs, .\probe.mjs` | 해시 두 줄(§1 과 같음) |
| 2 | 도구 판 | `node --version` · `node -e "console.log(require('playwright/package.json').version)"` | `v26.14.0` · `1.65.2` |
| 3 | 18419 비었나 | `[bool](Get-NetTCPConnection -LocalPort 18419 -State Listen -ErrorAction SilentlyContinue)` | `False` (True 면 멈춤) |
| 4 | 표본 서버 띄움(240 초 뒤 스스로 끝남) | `Start-Process -FilePath node -ArgumentList 'sample-server.mjs' -WorkingDirectory (Get-Location).Path -WindowStyle Hidden -RedirectStandardError .\server-err.txt` | 서버 기록 = `.\server-log.jsonl` 첫 줄 `"event":"listen"` |
| 5 | listen 확인 | 3 과 같은 명령 | `True` |
| 6 | fetch 시험(4 뒤 240 초 안에) | `node .\probe.mjs` | 출력 원문 = `.\out\probe-out.txt` · 사진 = `.\out\shot_02s.png` · `.\out\shot_12s.png` |
| 7 | 창이 떠도 **누르지 않음** · 끊김(10 초 × 2) 뒤 스크립트가 브라우저를 닫음 | — | `[FETCH-END]` · `[END]` 줄 |
| 8 | 서버 끝남 기다림(4 뒤 240 초 · 끝 줄 `"event":"exit"`) | `Get-Content -LiteralPath .\server-log.jsonl -Tail 1` | `"event":"exit"` |
| 9 | 고아 셈 — 표본 서버 · node | `@(Get-CimInstance Win32_Process -Filter "Name='node.exe'" \| Where-Object { $_.CommandLine -match 'sample-server\.mjs\|probe\.mjs' }).Count` | `0` |
| 10 | 고아 셈 — chrome(Playwright 판만) | `@(Get-CimInstance Win32_Process -Filter "Name='chrome.exe'" \| Where-Object { $_.ExecutablePath -match 'chromium-1255' }).Count` | `0` |
| 11 | 18419 listen False | 3 과 같은 명령 | `False` |
| 12 | 증거 옮김 | `docs/검증/증거/시험성적서_R1/T-01/0_실측전/권한창/` 에 `probe-out.txt` · `server-log.jsonl` · `server-err.txt` · 사진 둘 · 스크립트 사본 둘 + sha256 · 1 ~ 11 의 출력 줄 | 사진 · 출력에 사용자 경로(`C:\Users\…`) · 다른 창이 찍혔으면 깃 전 검증팀에 알림 |

- 9 · 10 의 `\|` 는 표 칸 때문에 쓴 것 — 실제 명령은 `|` 하나.
- 4 의 표본 서버 표준 출력도 기록과 같은 JSON 줄이라 따로 받지 않음(기록 파일 = 스크립트가 UTF-8 로 직접 씀).
- `probe.mjs` 는 `./out/probe-out.txt` 가 이미 있으면 멈춤(`[STOP]`) — 새 폴더에서만 다시.

## 3. 줄마다 근거 (파일:줄@SHA)

### 3-1. fetch 꼴 = 앱 두드림 js

앱 두드림 js = `src/HitPan.Web/wwwroot/js/hitpan-mainpc-proof.js` — 블롭 `6ab6c3035eb8` · main `7a937e87` = 지시문 가지 `060c69da` = PR #1174 머리 `3c0fa77d` 같은 블롭 · 마지막 바뀜 `ddaccbfe`. 지시문 :320 덧-6 · 검토서 :1216 · :2335 · :2344 · :2394 가 같은 파일을 가리킴.

| probe.mjs 자리 | 앱 줄 @7a937e87 | 같은 것 |
|---|---|---|
| `TIMEOUT_MS = 10000` | `:57` | 10 초 |
| `new AbortController()` · `setTimeout(… ac.abort() …, timeoutMs)` | `:61-62` | 10 초 끊음 |
| `fetch(origin + '/api/devices/mainpc-proof', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ challenge }), signal, credentials: 'omit', cache: 'no-store' })` | `:64-71` | 옵션 글자 그대로 (표 값만 `r1-t01-lna-probe` 고정 · 앱 = 서버가 준 표) |
| `finally { clearTimeout(timer) }` | `:78-80` | 같음 |
| 두 주소 차례 `127.0.0.1` → `localhost` | `:35` · `:118-120` | 차례 같음 · 포트만 5257 → 18419 (P17 규칙 · 실물 접속 0) |
| 둘째 주소를 늘 부름 | `:119` `if (ok) return true;` · `:74` `!!(body && body.confirmed)` | 표본 서버 답 `{"confirmed":false}` → 앱도 둘째를 늘 부름 = 같은 차례 |
| 결과에 실패 이름 · ms 기록 | 앱 `:75-78` 은 조용히 삼킴 | 기록만 더함 · 요청 꼴 바뀜 0 |

### 3-2. launch · newContext = 지시문 전문

| probe.mjs 자리 | 근거 | 같은 것 |
|---|---|---|
| `browser = await chromium.launch({ headless: false }); context = await browser.newContext(); page = await context.newPage();` | 실측지시문 `docs/운영기록/20261204작3_R1_T-01회차1_실측지시문.md:287` @`060c69da` | 글자 그대로 · 권한 · 인자 더함 0 |
| `const { chromium } = require('playwright');` | 같은 파일 `:265` | `.mjs` 라 `createRequire(import.meta.url)` 로 같은 `require` 를 만듦 |
| `browser.version()` 한 줄 | CTO 고름 §3 ㉻ 「`chromium.version()` 줄」 | Playwright `BrowserType` 에는 `version()` 이 없음(이 레포 `node_modules/playwright-core/types/types.d.ts` 1.62.1 · `interface BrowserType` :16821 안에 없음 · `interface Browser` :10821 의 `:11568 version()`) → `browser.version()` 으로 남김 · 「확인 필요」 ① |

### 3-3. 표본 서버 응답 머리 = 실물 API 꼴

| 표본 서버 | 실물 근거 @7a937e87 (블롭 = 지시문 가지 `060c69da` 와 같음) |
|---|---|
| 모든 응답 `X-Content-Type-Options: nosniff` · `X-Frame-Options: DENY` · `Referrer-Policy: strict-origin-when-cross-origin` | `src/HitPan.API/Program.cs:686-691` (블롭 `6c0ead8e303a`) |
| Origin 있으면 `Access-Control-Allow-Origin: <그 Origin>` · `Access-Control-Allow-Credentials: true` · `Vary: Origin` | `Program.cs:467-477` `SetIsOriginAllowed(_ => true)` · `.AllowAnyHeader()` · `.AllowAnyMethod()` · `.AllowCredentials()` · `:783` `app.UseCors("BlazorWasmDev")` |
| 사전 요청(OPTIONS + Origin + `Access-Control-Request-Method`) = 경로 무관 204 · `Access-Control-Allow-Methods` = 요청 메서드 되돌림 · `Access-Control-Allow-Headers` = 요청 머리 목록 되돌림 · 본문 0 | 같은 `:783`(라우팅 · 인증 `:807` 앞) · ASP.NET Core 8 CORS 미들웨어 동작 = **D**(내 지식 · 레포 원문 아님) → 「확인 필요」 ③ |
| `Access-Control-Allow-Private-Network` 머리 **0** | `git grep -i "private.?network\|Allow-Private"` src · installer @7a937e87 = 0 건(js 주석 `loopback_network` 1 건뿐) |
| `POST /api/devices/mainpc-proof` → 200 · `application/json; charset=utf-8` · `{"confirmed":false}` | `src/HitPan.API/Controllers/DeviceController.cs:566-577`(블롭 `e6a82265abba`) — 엉터리 표 = `NotProven` → `confirmed = false` · `[AllowAnonymous]` `:567` · 테넌트 미들웨어 통과 `src/HitPan.API/Middleware/TenantMiddleware.cs:65` |
| 그 밖 경로 404 | D (기록용 · 판정에 안 씀) |
| 넣지 않음 = `Content-Security-Policy` · `Strict-Transport-Security` | `Program.cs:692-775` 운영(`!isDevelopment`)에서만 붙음 · R1 설치 = 운영(`installer/hitpan-start.bat:25` `ASPNETCORE_ENVIRONMENT=Production`) — fetch 응답(문서 아님)의 CSP 는 부르는 쪽을 막지 않고 http 응답의 HSTS 는 브라우저가 무시함(D) → 판정 ⒞ 의 뜻에 영향 0 이라 뺌 · 「확인 필요」 ④ |

### 3-4. 열 페이지 = 공개 주소 공간 https 하나

`https://example.com/` — IANA 가 문서 예시로 잡아 둔 공개 도메인(RFC 2606 · RFC 6761 예약 이름) · 로그인 0 · 사용자 입력 0 · 우리 도메인 · 터널 · 운영 아님 · loopback · 사설 출처 아님. 이 페이지가 응답에 CSP 머리를 보내면 fetch 가 페이지 정책에 막혀 ⒝ 꼴로 보일 수 있어 `[PAGE]` 줄에 `csp-header yes/no`(이름 있음뿐) · `isSecureContext` 를 남김 — yes 면 판정 보류.

## 4. 출력 줄 꼴 (판정 때 읽는 줄)

| 줄머리 | 뜻 |
|---|---|
| `[START]` · `[VER]` | node 판 · playwright 판 · `browser.version()` · 실행 파일 폴더 이름(`chromium-NNNN` 만 · 사용자 경로 0) |
| `[PAGE]` | 연 주소 · 응답 상태 · CSP 머리 있음/없음 · `isSecureContext` |
| `[FETCH-START]` | T0 = 사진 2 초 · 12 초의 기준 |
| `[REQ]` · `[RESP]` · `[REQFAILED]` | 18419 로 간 요청 · 응답 상태 · 실패 글(`errorText` · 예 `net::ERR_…`) |
| `[SHOT]` | 찍은 때(+ms) · 창 사각형 · dpr · 창 상태 · ok/fail |
| `[FETCH]` | 주소마다 성공(status · ok · confirmed) / 실패(이름 예 `AbortError` · `TypeError`) · 걸린 ms |
| `[CONSOLE]` · `[PAGEERROR]` | 콘솔 줄 원문 |
| `[STOP]` · `[CLOSE-FAIL]` · `[END]` | 멈춤 · 끝 |
| `server-log.jsonl` | `{"t","method","path","status","pre":{이름: true/false}}` · `listen` · `exit` 줄 |
