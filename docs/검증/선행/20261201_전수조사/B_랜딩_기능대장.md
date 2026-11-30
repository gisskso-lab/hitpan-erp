# B. 랜딩 기능 대장 — 전수조사 갈래 B (`src/HitPan.Landing`)

> 루틴 [1-V] 선행검증 재료 · 대표 오더 2026-12-01 「처음부터 지금까지 구현된 것을 전수조사해 기능정의를 세워라」
> 잰 자리: 체크아웃 `HEAD a7f735b5` · `origin/main 1b8233f7` (둘 사이 `src/HitPan.Landing` · `src/HitPan.Backoffice.API` 코드 차 0 — `git diff --stat 1b8233f7 HEAD -- …` 빈 출력) · 센 시각 2026-12-01 06:21 KST
> 잰 방법: **정적 열람만.** 빌드 · 실행 · DB 접속 · 운영 접속 0 · 코드와 기존 문서 수정 0 · 커밋 0
> 줄임 표기: `L/` = `src/HitPan.Landing/Components/Pages/Landing/` · `BO/` = `src/HitPan.Backoffice.API/Controllers/` · 「본사 DB」 = 백오피스 DB(NCP)
> 고침안 · 설계안은 적지 않았다. 사실 대장이다.

## §0 카드

- **기능 40줄** — 🟢 10 · 🟡 10 · 🎭 7 · ⬜ 11 · ❔ 2
- 🔴 **한계: 「코드에 있다」 ≠ 「된다」.** 이 대장의 🟢 은 「화면 → 호출 → 저장이 코드로 이어져 있다」는 뜻이지 동작을 잰 값이 아니다. 동작 실측 0.
- **발견 1 — 랜딩에는 자기 저장소가 없다.** DB · 파일 · 쿠키 · 로그인 0건. 저장은 전부 백오피스 API 호출(가입 · 번호 검증 · 주소 확인 · 요금 조회)로만 일어난다(§1 바탕 사실 grep).
- **발견 2 — 등록증 이미지는 랜딩 서버 메모리까지 온다.** 가입 화면이 InteractiveServer 라서, 이미지(JPG · PNG)를 고르면 바이트가 서버에서 읽혀 base64 로 회로 상태에 들어간다(`L/Components/BizLicenseUploader.razor:112~116`). 디스크 · DB · 백오피스 전송은 0. 선행검증서 20261201 §5 ㉥ 「파일이 서버로 안 간다」는 이 점에서 틀렸다.
- **발견 3 — 화면 흉내가 7줄.** 등록증 「OCR → 검증」 · 이메일 인증 완료 · 재발송 · 설치 준비 5단계 · 결제 · 계정 복구 접수 · OTP 서버 입구. 전부 지연 또는 타이머 뒤 성공 표시이고 실제 처리가 없다.
- **발견 4 — 손으로 친 값 중 대표자명은 어디에도 안 남는다.** 백오피스가 필수값으로 받기만 하고 INSERT 칸에 없다(`BO/LandingSignupController.cs:477` 선언 1줄이 전부). 아이디 · 비밀번호는 가입 폼에 칸 자체가 없다. 동의는 4종 중 2종만 서버로 가고 버전 · IP · 시각 칸이 없다.
- **발견 5 — 가입 동선에 결제도 시리얼도 없다.** 동선은 가입 → 인증 화면 → 설치 준비 화면 → 다운로드. `/payment` 는 들어오는 링크 0 · 부르는 서버 입구는 등록 해제 상태. 시리얼은 본사 승인(갈래 C) 뒤 메일로만 간다. 그런데 설치 준비 화면은 「결제가 완료되었습니다」를 보여 준다.
- 시험 근거: 랜딩 프로젝트를 직접 재는 자동 시험 **0건**(배포 워크플로의 빌드뿐). 받는 쪽 백오피스 입구에는 게이트 시험 3파일이 있다.

## §1 기능 대장 표

**바탕 사실 (표 전체에 걸림)**

| 칸 | 값 | 근거 |
|---|---|---|
| 렌더 설정 | 서버 대화형만 등록(`AddInteractiveServerComponents` · `AddInteractiveServerRenderMode`). 웹어셈블리 0 | `src/HitPan.Landing/Program.cs:12~13,36~37` |
| 화면별 지시 | 라우트 있는 랜딩 화면 9개 중 8개가 `@rendermode InteractiveServer` · 홈(`HomePage.razor`)만 지시 없음(정적 서버 렌더) · 홈 안의 요금 구역 컴포넌트만 따로 대화형 | `grep -rn "@rendermode" src/HitPan.Landing/Components` = 9건(화면 8 + 요금 구역 1) |
| 사전 렌더 | 끄는 지시 0건 ⇒ 기본값(켜짐) | `grep -rni "prerender" src/HitPan.Landing`(bin · obj 제외) = 0건 |
| 자기 저장소 | 0 | `git grep -n -i -E 'MySql\|DbContext\|ConnectionString\|Dapper\|File\.Write\|SaveAs\|IWebHostEnvironment\|ProtectedSessionStorage\|localStorage\|Cookie\|AddAuth\|Authorize' -- src/HitPan.Landing`(lib 제외) = 0건 |
| 밖으로 나가는 호출 | 백오피스 API 6종 + 업데이트 서버 manifest 1종. 전부 **랜딩 서버가** 부른다(브라우저가 아님) | `grep -rn -E 'Http\.\|HttpFactory\|GetFromJson\|PostAsJson\|GetStringAsync' src/HitPan.Landing/Components` |
| 백오피스 주소 | 설정 키 `BackofficeApi:BaseUrl` · 레포 값은 개발용 로컬 주소 · 운영 값은 레포에 없음(§4) | `Program.cs:18~20` · `appsettings.json` |
| 로컬 포트 | 5082 | `Properties/launchSettings.json:8` |

상태: 🟢 화면+호출+저장 이어짐 / 🟡 일부만 / 🎭 화면 흉내만 / ⬜ 문서(또는 링크)엔 있는데 코드에 없음 / ❔ 못 봄

| 번호 | 업무 기능 | 화면(.razor · 주소 · 렌더) | 호출하는 API(파일:줄) | 저장되는 곳 | 상태 | 시험 근거 | 기존 문서 대응 | 비고 |
|---|---|---|---|---|---|---|---|---|
| REQ-L-001 | 홈 대문(소개 문구 · 특징 3장 · 가입 유도) | `L/HomePage.razor` · `/` `/landing` · **정적 서버 렌더** | 없음 | 없음(문구가 코드에 고정) | 🟢 | 없음. 옛 점검 스크립트가 상태코드만 봄(`scripts/playwright-audit/audit-three-system-e2e-20260605.js:67`) | PRD 「/ (홈)」 · 범위표 P1 | 문구는 자리표시라고 주석이 적음(`HomePage.razor:19`). 「본사는 업무 데이터 0건」 문구(`L/Components/FeatureSection.razor:25`) |
| REQ-L-002 | 홈 요금 요약 3장 | `L/Components/PricingSection.razor` · 홈 안 · **InteractiveServer**(`:5`) | 백오피스 `GET api/landing/pricing/public`(`PricingSection.razor:48` → `BO/LandingPublicController.cs:48`) | 읽기만 — 본사 DB `pricing_plans`(`LandingPublicController.cs:65`) | 🟢 | 없음 | PRD 「요금제 간략 비교표」 · P1 · P2 | 호출 실패 또는 0행이면 코드 고정 숫자 3개로 대체(`:42,101~106`). 빈 catch 1곳(`:70`) |
| REQ-L-003 | 요금제 화면 | `L/PricingPage.razor` · `/pricing` `/landing/pricing` · **InteractiveServer** | 같은 API(`PricingPage.razor:82`) | 읽기만 — `pricing_plans` | 🟢 | 없음(`tests/e2e/integration-20260615.spec.ts:48` 은 `test.skip`) | PRD 「/pricing」 · P2 | PRD 표(59,000 · 스탠다드/프리미엄)와 코드 대체값(49,000 · 프로/엔터프라이즈)이 다름. 「기기 추가 월 요금」 문구 고정(`:22`) |
| REQ-L-004 | 요금제 → 가입 전달 | 요금제 카드 링크 `/signup?plan=…`(`PricingPage.razor:51` · `PricingSection.razor:35`) → `L/SignupPage.razor:395~408` | 가입 payload 의 `PlanType`(`SignupPage.razor:460`) | 본사 DB `landing_signups.plan_type` | 🟡 | 없음 | PRD 「선택 요금제 파라미터 전달」 · F1 · W-G1-25 | 요금제 없이 들어오면 화면은 「프로」(`:406`) · 서버로는 `basic`(`:460`). 인증 화면이 뒤로 넘길 때 `plan=basic` 고정(`L/VerifyPage.razor:62`). `tenants` INSERT 칸에는 요금제가 없다(`BO/LandingSignupController.cs:288~291`) |
| REQ-L-005 | 가입 신청 접수(폼 제출 → 신청서 + 회사 대기행) | `L/SignupPage.razor` · `/signup` `/landing/signup` · **InteractiveServer**(`:3`) | 백오피스 `POST api/landing/signup`(`SignupPage.razor:472` → `BO/LandingSignupController.cs:51`) | 본사 DB `landing_signups` 1행(`:237~254`) + `tenants` 1행 `status='pending'`(`:287~302`) + `tenants.owner_email`(`:311~313`) | 🟢 | `src/HitPan.Tests/Integrity/BackofficeAnonymousEntrySealGateTests.cs:146`(정상가입) · `:339`(입구 등록) — 받는 쪽만. 화면 시험 0 | PRD 「/signup」 · P3 · A-1 | 두 INSERT 사이 트랜잭션 0(`grep BeginTransaction` 0건). 같은 번호의 미승인 옛 신청은 DELETE(`:228~230`). 가입서에 회사 키를 쓰는 것은 승인 때(`BO/SignupsAdminController.cs:187`) |
| REQ-L-006 | 사업자번호 「검증」 버튼 | `SignupPage.razor:37~45` · 같은 화면 | 백오피스 `POST api/landing/biz-no/verify`(`SignupPage.razor:217` → `BO/BizNoVerifyController.cs:38`) → 국세청 상태조회(외부 · `:88~95`) | 저장 없음(판정만 · 로그는 가린 번호) | 🟢 | 없음 | PRD 에 없음 · A-2 | 키 없으면 체크섬만으로 「유효」(`BizNoVerifyController.cs:71~79`). 국세청 무응답이면 체크섬 통과를 유효로 돌려줌(`:96~` 주석과 분기) |
| REQ-L-007 | 제출 시 서버 재확인(국세청 · 중복 · 5분 내 재신청) | 화면 없음(서버 안) | `BO/LandingSignupController.cs:81~180`(국세청) · `:193~225`(중복) | 판정만. 건너뛴 사유 변수는 저장 0 | 🟡 | 없음 | A-2 · 선행검증서 20261201 §4 | 선행검증서 §4 인용: 키 없으면 블록 전체 건너뜀 · `ntsSkippedReason` 대입 3건 · 읽는 곳 0(재확인: `grep -n ntsSkippedReason` = `:91,130,173`) |
| REQ-L-008 | ERP 주소(별칭) 중복 확인 · 추천 | `SignupPage.razor:53~80` · 같은 화면 | 백오피스 `GET api/landing/domain-alias/check`(`SignupPage.razor:274~276` → `BO/DomainAliasController.cs:30`) · 제출 때 재검증(`LandingSignupController.cs:68~79`) | 읽기 — `tenants` · `landing_signups`(`src/HitPan.Backoffice.API/Services/DomainAliasService.cs:79,88`) · 제출 시 `landing_signups.desired_domain` · `tenants.domain_alias` | 🟢 | 없음 | PRD 는 「자동 생성」 · A-4 | 화면 안내 주소는 `{입력}.hitpan.kr`(`:59`) · PRD 는 `hitpan-{계정명}.kr` |
| REQ-L-009 | 가입 경로 · 대리점 코드 | `SignupPage.razor:87~103` | 가입 payload `ResellerCode`(`:462~468`) | `landing_signups.reseller_code`. `tenants.reseller_id` 는 NULL 로 INSERT(`LandingSignupController.cs:294`) | 🟡 | 없음 | A-23 · P9 | 가입 시점에 코드를 대조하는 줄은 이 컨트롤러에 없음. 본사 직원 · 마케팅 선택은 고정 글자 2종으로 바뀌어 같은 칸에 들어감 |
| REQ-L-010 | 사업자등록증 업로드 | `L/Components/BizLicenseUploader.razor` · 가입 · 복구 화면 안 · **부모 따라 InteractiveServer** | 없음 | **랜딩 서버 메모리뿐**(이미지: 바이트 → base64 → 필드 `_previewUrl` · `:112~116`). PDF 는 읽지 않음(`:123~126`). 디스크 · DB · 백오피스 0 | 🎭 | 없음 | P3 · A-3 · 선행검증서 §5 ㉥ | 「업로드 → OCR → 검증」 3칩은 지연 600ms · 800ms 뒤 켜짐(`:131~135`). 콜백은 파일명 · 크기 · 형식만(`:140`) · 받는 쪽은 깃발 1개(`SignupPage.razor:390~393`). 가입은 이 깃발 없이는 막힘(`:423`). 화면 문구는 「본사에서 사업자등록증 … 검토」(`VerifyPage.razor:16`) |
| REQ-L-011 | 약관 전문 열람 관문 · 동의 4종 | `SignupPage.razor:110~175` · `wwwroot/js/hitpan-signup.js` · 약관 창의 동의 버튼이 가입 창으로 알림(`wwwroot/legal/service.html:121` 등) | 가입 payload `AgreeTerms` · `AgreePrivacy` 2개(`:469~470`) | `landing_signups.agree_terms` · `agree_privacy` — 값은 상수 1(`LandingSignupController.cs:243`) | 🟡 | 없음(`integration-20260615.spec.ts:56` skip) | PRD 「약관 동의」 · L3 · L4 · F2 · W-G1-23 | 위탁 동의는 화면 관문만(`:413,418`) · 마케팅 동의는 미전송. 버전 · IP · 동의 시각 칸 없음(`installer/backoffice/00_backoffice_core.sql:147~160`). 「위탁 동의」가 여는 문서는 `data-ownership.html`(`:151`) |
| REQ-L-012 | 약관 문서 게시(5종) | 정적 파일 `wwwroot/legal/{service,privacy,data-ownership,marketing,subscription}.html` | 없음 | 없음 | 🟢 | 없음 | L1~L5 | `subscription.html` 로 가는 링크 0건(주소 직접 입력으로만 열림). 4종에 동의 버튼 스크립트 |
| REQ-L-013 | 가입 접수 안내 메일 | 화면 없음 | 백오피스 안에서 발송(`LandingSignupController.cs:332~336`) | 발송 결과 로그 · 주석상 `bo_email_send_history`(`:539~541` · 표는 못 봄) | 🟢 | 없음(이 메일 전용) | PRD 「이메일 발송 목록」 · A-7 | 발송 실패해도 가입은 성공으로 응답(`:528~549`) |
| REQ-L-014 | 이메일 인증 완료 화면 | `L/VerifyPage.razor` · `/signup/verify` · **InteractiveServer** | 없음 | 없음 | 🎭 | 없음 | PRD 「/signup/verify」 · P4 · A-6 · W-G1-30 | 들어오면 바로 「이메일 인증이 완료되었습니다」(`:10`). 확인 절차 0. 이메일은 주소창 쿼리로 받음(`:51~52`) |
| REQ-L-015 | 인증 메일 재발송(60초 대기) | `VerifyPage.razor:25~34,65~83` | 없음 | 없음 | 🎭 | 없음 | PRD 「재발송 버튼」 · P4 | 지연 300ms 뒤 초읽기만. 버튼 글자에 「(데모)」「시뮬레이션」 |
| REQ-L-016 | OTP 발송 · 검증 서버 입구 | 부르는 화면 0 | 백오피스 `POST api/landing/signup/otp/send` · `/otp/verify`(`BO/LandingPublicController.cs:131,138`) | 없음(로그만) | 🎭 | 없음 | P4 §2 · A-6 | 익명 입구. 발송은 「접수」만 돌려주고 검증은 항상 미확인을 돌려줌(`:134,141~145`) |
| REQ-L-017 | 가입 완료 · 설치 준비 5단계 | `L/WelcomePage.razor` · `/signup/welcome` · **InteractiveServer** | 없음 | 없음 | 🎭 | 없음(spec `:72` skip) | PRD 「/welcome」(주소 다름) · P6 · A-10 · W-G1-30 | 1.5초 타이머로 5단계가 순서대로 완료(`:84~92`). 「결제가 완료되었습니다」(`:12`) · 「안내 메일 … 발송했습니다」(`:50`) · `{고객사ID}` 글자 그대로(`:21`) |
| REQ-L-018 | 시리얼 키 화면 표시 · 복사 | `WelcomePage.razor:41~49` · `L/DownloadPage.razor:18~26` · 쿼리 `key` | 없음 | 없음(주소창 쿼리 → 화면) | 🟡 | 없음 | PRD 「/download 라이선스 키 표시」 · P6 · P7 | `key` 를 채워 넘기는 곳은 결제 화면 1곳뿐(`L/PaymentPage.razor:191`)이고 그 서버 입구는 등록 해제 ⇒ 지금 가입 동선에서는 `key` 없이 도착 |
| REQ-L-019 | 결제 화면 | `L/PaymentPage.razor` · `/payment` · **InteractiveServer** | 백오피스 `GET api/payments/toss/config`(`:94` → `BO/TossPaymentsController.cs:42`) · `GET api/landing/pricing/public`(`:105`) · `POST api/landing/confirm-payment`(`:179` → `BO/LandingSignupController.cs:359~362` **`[NonAction]`**) | 없음 | 🎭 | `BackofficeAnonymousEntrySealGateTests.cs:71,318`(그 입구가 404) · `src/HitPan.Tests/Integrity/BackofficeSignupTokenLogGateTests.cs:46,81,108` | PRD 「/payment」 · P5 · A-8 · W-S-06 | 결제창 호출 0 · 결제수단 3버튼은 값만 바뀌고 미전송(`:40~48`) · 쿼리 `token` 없으면 API 0회로 설치 준비 화면 이동(`:190~192`). 이 화면으로 오는 링크 0건(`git grep -n -E 'payment\?\|"/payment' -- src/HitPan.Landing` = 라우트 선언 1줄) |
| REQ-L-020 | 토스 결제 승인 서버 입구 | 부르는 화면 0 | 백오피스 `POST api/payments/toss/confirm`(`BO/TossPaymentsController.cs:61` · 익명) | 본사 DB `tenant_payments`(`:127~`) | 🟡 | `src/HitPan.Tests/Integrity/BackofficeRoleScopeGateTests.cs:280`(config 권한 표) | PRD 「토스페이먼츠」 · A-9 | `git grep -n 'toss/confirm' -- src` = 주석 1줄 ⇒ 호출자 0. 서버만 있음 |
| REQ-L-021 | 설치 파일 받기(최신 판 자동 결정) | `L/DownloadPage.razor` · `/download` `/landing/download` · **InteractiveServer** | 업데이트 서버 manifest 조회(`:148~151` · 주소는 설정 `Release:ManifestUrl` 또는 기본값 `:132~133`) · 파일 링크는 브라우저가 직접(`:36,140~141`) | 없음 | 🟢 | 없음. `.github/workflows/deploy-update.yml:491` 이 파일명 규칙을 주석으로 맞춤 | PRD 「/download」 · P7 · A-18 | manifest 실패 시 설정값 `Release:InstallerVersion`(레포 값 있음)으로 대체(`:168~169`) · 그것도 없으면 「준비 중」 문구. 다운로드 완료 기록 0 |
| REQ-L-022 | 설치 5단계 · 지원 안내 문구 | `DownloadPage.razor:52~79` | 없음 | 없음 | 🟡 | 없음 | PRD 「설치 가이드 3단계 이미지」 | 문구만 있고 연결 0: 콜센터 「준비 중」 · 챗봇 · 원격 지원 링크 없음. 헌법 #23 금지 낱말(영문 두 글자)이 고객 노출 문구에 있음(`:71` · `PricingPage.razor:68` · `wwwroot/legal/data-ownership.html:68`). `{고객사ID}` 글자 그대로(`:58`) |
| REQ-L-023 | 계정 분실 · 복구 요청 | `L/RecoveryPage.razor` · `/recover` `/recovery` `/landing/recovery` · **InteractiveServer** | 없음 | 없음(입력 4칸 · 등록증 모두 서버 메모리에서 끝) | 🎭 | 없음 | PRD 에 없음 · P8 | 지연 800ms 뒤 「복구 요청이 접수되었습니다 · 24시간 이내 안내」(`:117~118,30~31`). 주석이 「실제 API 는 후속」(`:13`) |
| REQ-L-024 | 협력업체 가입 → 백오피스로 넘김 | `L/ResellerSignupPage.razor` · `/reseller/signup` · **InteractiveServer** | 없음(1.5초 뒤 주소 이동 `:40~41`) | 없음 | 🟡 | 없음 | PRD 「대리점 신청」 · P9 | 설정 키 `BackofficeWeb:BaseUrl` 이 레포 설정에 없음 ⇒ 없으면 랜딩 자기 주소의 `/backoffice/reseller-apply`(`:32,36~38`) · 랜딩에 그 라우트 0 |
| REQ-L-025 | 베타 신청 접수 | 랜딩 프로젝트에 화면 0. ERP 프로젝트 정적 파일 `src/HitPan.Web/wwwroot/landing-sns.html:679` 이 부름 | 백오피스 `POST api/landing/beta-signup`(`BO/LandingPublicController.cs:91` · 익명) | 본사 DB `beta_signups`(회사명 · 담당자 · 전화 · 이메일 · 직원수 · 메시지 · IP — `:107~118`) | 🟡 | 없음 | D1 | 범위표 D1 은 「호출 화면 0」이라 적었으나 ERP 쪽 정적 파일 1개가 본사 주소로 부른다(`landing-sns.html:628`). 그 파일을 가리키는 링크는 `src` · `.github` · `installer` 에서 0건 |
| REQ-L-026 | 공통 머리 · 바닥글 | `src/HitPan.Landing/Components/Layout/LandingLayout.razor` · `L/Components/LandingFooter.razor` | 없음 | 없음 | 🟡 | 없음 | F3 | 받는 화면이 없는 링크 5개: `/login`(`SignupPage.razor:187` · `RecoveryPage.razor:82`) · `/cs` · `/cs/faq` · `/cs/manual` · `/legal/youth.html`(`LandingFooter.razor:26~28,37`). 바닥글 사업자번호 · 대표가 자리표시 값(`:43`) |
| REQ-L-027 | 오류 · 없는 주소 화면 | `Components/Pages/Error.razor` `/Error` · `NotFound.razor` `/not-found` · 정적 | 없음 | 없음 | 🟢 | 없음 | 없음 | 기본 틀(`MainLayout` · `NavMenu`)이 프로젝트 생성 때 것 그대로(`NavMenu.razor:18,24` 에 없는 주소 2개) |
| REQ-L-028 | 본사 승인 → 시리얼 발급 · 메일(랜딩 화면이 약속하는 뒷단) | 백오피스 화면(갈래 C) | `BO/SignupsAdminController.cs:116`(승인) · `:293`(재발급) · `:394`(반려) | `landing_signups.status` · `tenant_id` · `tenants.license_key_hash` | ❔ | `src/HitPan.Tests/Integrity/BoSignupTenantKeyGateTests.cs:239~434` | A-11~A-17 | 갈래 C 소관. 이음 자리만 적음 |
| REQ-L-029 | 로그인 | 링크만 2곳(026 참조) | — | — | ⬜ | — | F3 | `grep -rn '@page' src/HitPan.Landing/Components` 에 `/login` 0 |
| REQ-L-030 | 문의(CS 센터 · 자주 묻는 질문 · 매뉴얼) | 링크만 3곳 | — | — | ⬜ | — | F3 | 문의 폼 0. 남은 길은 메일 주소 글자 3개(`LandingFooter.razor:29` · `DownloadPage.razor:68` · `RecoveryPage.razor:32`) |
| REQ-L-031 | 청소년 보호정책 문서 | 링크만 1곳 | — | — | ⬜ | — | F3 | `wwwroot/legal/` 에 파일 5개 · 그 이름 없음 |
| REQ-L-032 | 가입 때 비밀번호(및 로그인 아이디) 받기 | — | — | — | ⬜ | — | PRD 「/signup 필수 입력: 비밀번호」 | 가입 폼 모델에 칸 없음(`SignupPage.razor:492~506`) · 서버 DTO 에도 없음(`LandingSignupController.cs:472~489`). 부모계정 생성 입구는 ERP 쪽(`src/HitPan.API/Controllers/CompanyBootstrapController.cs:92` · 갈래 A) |
| REQ-L-033 | 휴대폰 본인인증 | — | — | — | ⬜ | — | `API_SPEC_LANDING.md` §2 | `git grep -n 'verify-phone' -- src` 0건 |
| REQ-L-034 | 사업자등록증 서버 제출 | — | — | — | ⬜ | — | `API_SPEC_LANDING.md` §1.2 | `git grep -n 'business-license' -- src` 0건. 010 과 한 쌍 |
| REQ-L-035 | 결제 의도 생성 · 결제 웹훅(랜딩 쪽) | — | — | — | ⬜ | — | `API_SPEC_LANDING.md` §4.1 · §4.3 | `git grep -n 'payment/intent' -- src` 0건. 웹훅 컨트롤러는 ERP 프로젝트에 1개(`src/HitPan.API/Controllers/TossWebhookController.cs:30` · 갈래 밖) |
| REQ-L-036 | 라이선스 토큰으로 다운로드 진입 | — | — | — | ⬜ | — | `API_SPEC_LANDING.md` §5.1 · PRD 「이메일 링크로 진입」 | 다운로드 화면은 쿼리 `key` 글자를 그대로 보여 줄 뿐(018) |
| REQ-L-037 | 다운로드 완료 기록 | — | — | — | ⬜ | — | `API_SPEC_LANDING.md` §5.3 | `git grep -n 'download/complete' -- src` 0건 |
| REQ-L-038 | 가입 유도 버튼 누름 기록 | — | — | — | ⬜ | — | `API_SPEC_LANDING.md` §6.4 | `git grep -n 'cta-event' -- src` 0건 |
| REQ-L-039 | 홈의 대리점 신청 링크 · 고객 후기 | — | — | — | ⬜ | — | PRD 「/ (홈)」 끝 2줄 | 홈 5구역 어디에도 `/reseller` 링크 없음(링크 전수: `grep -rn -o -E 'href="[^"]*"' src/HitPan.Landing/Components`) |
| REQ-L-040 | 설치 완료 메일(시작 가이드) | — | — | — | ❔ | — | PRD 「이메일 발송 목록」 3행 | 랜딩 범위에는 없음. 백오피스 · ERP 쪽은 이 갈래에서 안 봄 |

로그인 뒤 화면(마이페이지 · 구독 관리)은 문서에도 코드에도 없다(`git grep -n -E 'mypage|MyPage|마이페이지' -- src` 0건) — 줄을 세우지 않았다.

## §2 가입 한 건 관통 — 값이 어디로 가서 어디에 남나

동선(코드 그대로): `/signup` 제출 → 백오피스 `POST api/landing/signup` → 성공이면 `/signup/verify?email=…`(`SignupPage.razor:479`) → 「완료」 버튼 → `/signup/welcome?plan=basic&beta=phase1&email=…`(`VerifyPage.razor:62`) → 타이머 끝 → `/download?key=`(`WelcomePage.razor:51` · 값 빔).
모든 입력은 먼저 **랜딩 서버의 회로 메모리**(`_form` · `SignupPage.razor:192`)에 놓인다. 화면이 InteractiveServer 이기 때문이다.
아래 표에서 줄번호만 적힌 칸은 「화면 칸」「랜딩 → 백오피스」 열은 `SignupPage.razor`, 「백오피스에서」「남는 곳」 열은 `BO/LandingSignupController.cs` 의 줄이다.

| 값 | 화면 칸 | 랜딩 → 백오피스 | 백오피스에서 | 남는 곳 | 남지 않는 곳 · 새는 곳 |
|---|---|---|---|---|---|
| 사업자번호 | `:37` | ① 검증 버튼 `:217` ② 제출 `:456` | ① `BizNoVerifyController.cs:38~` 정규화 → 국세청 전송 `:88~95` ② `:63` 숫자만 → 국세청 `:97~102` → HMAC 해시 `:182~183` | `landing_signups.biz_no_hash`(해시만 · `:239~247`) | 평문은 본사 DB 0. 외부 전송 = 국세청 상태조회. 로그는 가린 값. `tenants` 에는 번호 칸 없음(주석 `:279~286`) |
| 대표자명 | `:31` | `CeoName` `:457` | DTO 필수(`:477`)로 받기만 함 | **없음** | 백오피스 메모리에서 끝. INSERT 2개 어디에도 칸 없음(`grep -n CeoName` = 선언 1줄) |
| 상호(회사명) | `:26` | `:455` | — | `landing_signups.company_name` · `tenants.company_name`(`:293,300`) · 접수 메일 본문(`:334`) | — |
| 이메일 | `:21` | `:458` | — | `landing_signups.email` · `tenants.owner_email`(`:311~313` · 칸 없으면 경고만) · 접수 메일 수신 주소(`:332`) | 로그에 원문(`:199,219,324,347,535,541`). 브라우저 주소창 쿼리로 2번 실림(`SignupPage.razor:479` · `VerifyPage.razor:62`) |
| 전화 | `:50` | `:459` | — | `landing_signups.phone` · `tenants.tel`(`:289,301`) | — |
| ERP 주소 | `:56` | 확인 `:274~276` · 제출 `:461` | 재검증 `:68~79` | `landing_signups.desired_domain` · `tenants.domain_alias` | — |
| 요금제 | 쿼리 `plan` → 읽기 전용 칸 `:84` | `:460`(없으면 `basic`) | — | `landing_signups.plan_type` | `tenants` 에는 안 들어감 |
| 가입 경로 · 대리점 코드 | `:89~101` | `:462~468` | — | `landing_signups.reseller_code` | `tenants.reseller_id` = NULL(`:294`) |
| 아이디 | **칸 없음** | — | — | — | 가입 경로 전체에 없음(REQ-L-032) |
| 비밀번호 | **칸 없음** | — | — | — | 같음 |
| 등록증 이미지 | `BizLicenseUploader.razor:11` | **안 보냄** | — | **랜딩 서버 메모리**: 이미지면 `BizLicenseUploader.razor:112` 열기 → `:113~114` 메모리 복사 → `:115` base64 → `:116` 필드 → `:27` 미리보기로 브라우저에 되돌려 보냄. 회로가 끝나면 사라짐 | 디스크 · DB · 백오피스 0. PDF 는 바이트를 읽지 않고 파일명 · 크기 · 형식만 서버가 앎(`:103~104,123~126`). 가입 payload 에 파일 칸 0(`SignupPage.razor:453~471`) |
| 약관 동의 4종 | `:121,135,149,163` | 이용약관 · 처리방침 2개만(`:469~470`) | 둘 다 참인지 검사(`:57`) | `agree_terms=1` · `agree_privacy=1`(상수 · `:243`) | 위탁 동의 · 마케팅 동의 = 랜딩 서버 메모리에서 끝. 약관 버전 · IP · 동의 시각 칸 없음(신청 시각 `submitted_at` 만) |
| 결제 정보 | 가입 동선에 결제 화면 없음(`VerifyPage.razor:60~62` 주석) | — | — | — | `/payment` 에도 카드 입력 칸 0 · 결제수단 선택값 미전송(REQ-L-019) |
| (서버 생성) 가입 토큰 | — | — | `:235` 생성 → 응답 `:342` | `landing_signups.signup_token` | 랜딩은 응답 본문을 읽지 않음(`SignupPage.razor:472~479` — 성공 여부만) ⇒ 토큰은 고객에게도 다음 화면에도 안 감 |
| (서버 생성) 회사 키 · 코드 | — | — | `:257,273~277` | `tenants.tenant_id` · `tenant_code` · `status='pending'` | 가입서(`landing_signups`)에는 가입 시점에 회사 키가 안 적힘(승인 때 `SignupsAdminController.cs:187`) |

## §3 기존 문서와 어긋난 것

| # | 문서가 적은 것 | 코드 사실 | 근거 |
|---|---|---|---|
| 1 | 선행검증서 20261201 §5 ㉥ 「파일이 서버로 가나 — 안 간다」 · 범위표 P3 · A-3 「파일이 서버로 안 간다」 | **랜딩 서버까지는 간다**(이미지 바이트가 서버 메모리에서 읽힘). 안 가는 곳은 백오피스 · 디스크 · DB | `BizLicenseUploader.razor:112~116` · `SignupPage.razor:3` |
| 2 | 범위표 D1 「받는 서버 입구 … 호출 화면 0」 | ERP 프로젝트 정적 파일 1개가 본사 주소로 부름(그 파일로 가는 링크는 0) | `src/HitPan.Web/wwwroot/landing-sns.html:628,679` |
| 3 | PRD 흐름: 가입 → 인증 → **결제** → `/welcome` | 가입 → 인증 화면 → `/signup/welcome`. 결제 화면은 동선 밖 · 주소도 다름 | `VerifyPage.razor:62` · 선행검증서 §1 ⒜-1(인용) |
| 4 | PRD 가입 필수: 이메일 · **비밀번호** · 회사명 · 대표자명 · 연락처 | 비밀번호 칸 없음. 대신 사업자번호 · 등록증 · ERP 주소 · 가입 경로가 필수 | `SignupPage.razor:18~108,423~452` |
| 5 | PRD 「계정명 자동 생성 · `hitpan-{계정명}.kr`」 · 프로젝트 지침서의 원클릭 설치 줄도 같은 규칙 | 고객이 직접 고름 · 화면 표기 `{입력}.hitpan.kr` | `SignupPage.razor:54~59` |
| 6 | PRD 요금: 29,000 / 59,000 / 100,000 · 베이직/스탠다드/프리미엄 | 대체값 29,000 / 49,000 / 100,000 · 베이직/프로/엔터프라이즈 · 실제 값은 본사 DB | `PricingPage.razor:139~144` |
| 7 | PRD 이메일 3종(인증 링크 · 설치 준비 완료 · 시작 가이드) | 가입 경로가 보내는 것은 「가입 신청 접수 완료」 1종. 인증 링크 메일 0 | `LandingSignupController.cs:332~336` |
| 8 | `API_SPEC_LANDING.md` 20개 입구(가입 4 · 휴대폰 2 · 베타 3 · 결제 3 · 라이선스 4 · 공개 4) | 그 이름 그대로인 입구 0. 실제 입구는 다른 이름 6종(`signup` · `biz-no/verify` · `domain-alias/check` · `pricing/public` · `beta-signup` · `signup/otp/*`) + 등록 해제 1(`confirm-payment`) | §1 표 033~038 grep |
| 9 | `Program.cs:17` 주석 「운영: appsettings.Production.json」 | 그 파일은 레포에 없음. 배포 워크플로에서 랜딩용 설정 주입 줄을 찾지 못함 | `git ls-files src/HitPan.Landing` 중 설정 파일 1개 · `.github/workflows/deploy-ncp.yml` |
| 10 | 헌법 요약 「랜딩 = 가입 · 결제 · 다운로드만」 | 랜딩 프로젝트에 계정 복구 화면 · 협력업체 넘김 화면이 더 있음. ERP 프로젝트에 랜딩 재료가 남아 있음(모델 5 · 서비스 1 · css · js · 정적 페이지 1) | `git ls-files src/HitPan.Web` 중 이름에 landing · signup 든 9개 |
| 11 | 헌법 요약 「첫 로그인 약관: 동의 일시 · IP · 약관 버전 DB 기록」 | 랜딩 가입 동의에는 그 세 칸이 없음(ERP 첫 로그인 약관은 갈래 A) | `00_backoffice_core.sql:147~160` |

## §4 못 본 것

| # | 못 본 것 | 사유 |
|---|---|---|
| 1 | 모든 줄의 실제 동작 | 실행 · 접속 금지. 🟢 도 코드 이음만 본 값 |
| 2 | 운영 랜딩의 설정값(`BackofficeApi:BaseUrl` · `BackofficeWeb:BaseUrl` · `Release:*`)과 운영 국세청 키 유무 | 레포에 운영 설정 파일 없음 · 운영 접촉 금지 |
| 3 | 운영에 지금 배포된 랜딩이 어느 커밋인지 | 같음 |
| 4 | 사전 렌더 때문에 호출이 화면당 두 번 나가는지 | 끄는 지시가 없다는 것만 봄. 실제 호출 수는 실행해야 나옴 |
| 5 | 등록증 바이트가 서버 메모리에 머무는 시간 · 회로 종료 시점 | 실행해야 나옴 |
| 6 | `bo_email_send_history` 표 · 발송기 본문 · 메일 HTML 본문 | 갈래 C 소관으로 두고 안 엶 |
| 7 | 백오피스 승인 · 재발급 · 반려 · 삭제의 안쪽(`SignupsAdminController.cs`) | 입구 줄번호만 봄(REQ-L-028) |
| 8 | 약관 5종의 본문 내용 | 제목 · 스크립트 줄만 봄. 내용 판정은 범위표 L1~L5 인용 |
| 9 | `docs/설계/랜딩/` 중 `WIREFRAME` · `DOMAIN_MODEL` · `CONTROLLER_SKELETON` · `EIGHT_PROPOSITIONS` · `01~04` | 목록만 봄. PRD · API 명세 목차 · 범위표 2건 · 선행검증서만 읽음 |
| 10 | ERP 프로젝트의 랜딩 재료(`LandingContentService` 등)가 어느 화면에서 쓰이는지 | 갈래 A 소관. 등록 1줄(`src/HitPan.Web/Program.cs:118`)만 봄 |
| 11 | `css` · 옛 레이아웃 css · `wwwroot/lib` | 기능 아님으로 보고 안 엶 |
| 12 | 익명 입구의 호출 제한(속도 제한) 유무 | 가입 · 번호 검증 · 주소 확인 세 컨트롤러 파일 안에는 그 속성 0건. 전역 설정은 안 봄 |
