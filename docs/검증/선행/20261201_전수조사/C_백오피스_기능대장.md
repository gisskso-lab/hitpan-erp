# 갈래 C — 백오피스 기능 대장 (전수조사 2026-12-01)

> 오더 = 대표 「처음부터 지금까지 구현된 것을 전수조사해 기능정의를 세워라」 · 근거 문서 = [`docs/운영기록/20261201_오더접수_전수조사_기능정의_추적표_루틴재정의.md`](../../../운영기록/20261201_오더접수_전수조사_기능정의_추적표_루틴재정의.md)
> 작성 = 조사 에이전트(읽기 전용) · 2026-12-01 06:3x · 기준판 = 작업 트리 `a7f735b5`(HEAD 분리 상태 · origin/main 과의 차이는 재지 않음)
> 범위 = `src/HitPan.Backoffice.API`(컨트롤러 31개) · `src/HitPan.Backoffice`(화면) · 스키마 `installer/backoffice/*.sql` 16개
> 🔴 **사실 대장이다. 고침안 · 설계안 없음.** 코드 수정 0 · 커밋 0 · DB 접속 0 · 앱 실행 0 · 운영 접속 0.
> **이어 쓴 조사**(앞 조사자가 사용 한도로 멈춘 뒤 · 2026-12-01 · 기준판 `9a696dd7` — 앞 판과 백오피스 세 경로 차이 0): 더한 것 = §2-0(표별 칸 수) · §2-6(방향) · §3-4 X-8~X-10 · §4 앞 3줄 · §5 · 이 카드. 고친 것 = REQ-B-015 비고 줄 번호 · `tenants` 상태 칸 비고 · 라우트 수 139 → 125. **그 밖의 앞 조사자 줄은 다시 조사하지 않았다.**

## §0 카드

- **기능 88행**(REQ-B-001~088 · 번호 빠짐 · 겹침 0) = 🟢 47 · 🟡 24 · 🎭 10 · ⬜ 7 · ❔ 0 (다시 셈 · 합 88). 컨트롤러 31개 파일 전부 1행 이상에 대응(§5 · 빠짐 0) · 라우트 속성 125줄 · API 컨트롤러에 대응하지 않는 행 24개.
- **스키마**: 표 **41개 · 칸 491개**(`installer/backoffice/*.sql` 16개를 번호 순으로 접은 값 — §2-0). 칸이 늘어난 표 4개: `tenants` 30 → **35** · `landing_signups` 13 → 14 · `tenant_payments` 11 → 12 · `bo_cs_tickets` 21 → 31. 칸 삭제 · 이름 바꿈 0건. 🔴 조사 지시의 「`tenants` 34 → 36」은 **이 폴더에서 재현되지 않았다**(원천 미대조 · §4).
- **다시 확인한 세 가지**: ① 대표자명 = 요청 DTO `LandingSignupController.cs:477` 에서 받지만 INSERT 두 곳(`:238-244` · `:288-294`)에 없음 → **영속 0** ② `tenants.is_locked_from_landing` = 읽는 코드 2줄(`TenantsAdminController.cs:70,107`) · **쓰는 코드 0곳** ③ 「당겨 가는」 흐름은 ERP 가 본사 답변 · 공지를 가져가는 **한 종류**(`CsInboundController.cs:143-146`)뿐 · 설치 시도 · 판 보고 · 대표 아이디 · 쪽지는 전부 고객 PC 쪽이 먼저 거는 Push(§2-6).
- 🔴 **한계**: 상태는 「코드에 화면 · API · 표가 **이어져 있나**」만 본 것이다. **동작은 재지 않았다**(실행 0). 🟢 = 「된다」가 아니다. 시험 칸은 **시험 파일이 있다**는 것까지이고 돌려 보지 않았다. 운영 DB 에 표가 실제로 있는지도 안 봤다.
- **발견 ①** 본사가 **실제로 갖는 고객 유래 칸**은 §2 표대로다 — 회사명 · 전화 · 메일 · 사업자번호 **해시** · 시리얼 **해시** · PC 지문 **해시** · 접속 IP · 도메인 별칭 · 대표 아이디 · 판 보고 · CS 본문 · 결제 메타. **대표자명 · 사업자번호 평문 · 시리얼 평문 · 직원 정보는 고객사 분으로는 표에 없다**(대리점 분은 평문으로 있다).
- **발견 ②** 🔴 **직원 · 기기 Pull(5분)** 은 백오피스 쪽 코드가 **0** 이다 — 스케줄러 · 호출 · 받는 표 전부 없음(ERP 쪽 문 `SyncController` 만 있음). PRD 와 「본사가 받아가는 것」 문서는 받는다고 적었다.
- **발견 ③** 🔴 **기기 표(`tenant_devices`)는 있으나 지금 넣는 길이 없다** — 등록 API 의 유일한 호출부(ERP `UserInfoPage.razor.cs:122`)가 같은 파일 조기 return 에 걸려 도달하지 않는다고 그 파일 주석이 적고 있다. 본사 기기 조회 · 회수 API 는 화면이 0.
- **발견 ④** 🔴 **업데이트 판 보고는 쌓이기만 한다** — `tenant_update_history` · `tenant_update_state` 를 받아 적지만, **판(버전)을 보여 주는 화면 · 조회 API 가 0**. 읽는 곳은 「보고가 있었나」 존재 여부(설치 유무 표시)와 60초 중복 판정뿐. 워치독 상주 점검(`/watchdog/ping`)은 **받는 라우트 자체가 없다**.
- **발견 ⑤** 🔴 **화면이 부르는데 서버에 없는 주소 4묶음**(`api/admin/watchdog/*` · `api/admin/issue/*` · `api/reseller/v2/*` · `api/auth/verify-password`) + **서버에 있는데 부르는 곳이 없는 입구 13개**(브라우저 시리얼 검증 · 기기 확인 · 토스 승인 · 프로모션 사용 · 리워드 · 웹훅 발송함 등 — §3-2).
- 그 밖: 고객사의 **계정 수 · 기기 슬롯 · 등급 · 대리점 귀속을 바꾸는 코드가 0**(`tenants` 의 그 칸에 UPDATE 0건) · **본사 운영 계정(`bo_users`)은 만들 수 있으나 로그인 SQL 이 그 표를 안 읽는다** · MFA 는 등록만 있고 로그인이 안 본다 · 감사 로그는 쓰기만 있고 조회 0.

## §1 기능 대장 표

읽는 법 — API 칸의 파일은 `src/HitPan.Backoffice.API/Controllers/` 기준, 화면 칸은 `src/HitPan.Backoffice/Components/Pages/` 기준. 「서비스」는 `src/HitPan.Backoffice.API/Services/`. 범위표 행 ID = [`15_범위표조각_백오피스.md`](../../G0_범위동결_20261028/15_범위표조각_백오피스.md) `02-A1~A19`, 본사행 = [`50_본사행경로_쓰임별결재안.md`](../../G0_범위동결_20261028/50_본사행경로_쓰임별결재안.md) `E-01~E-12`, PRD = [`PRD_BACKOFFICE.md`](../../../설계/백오피스/PRD_BACKOFFICE.md) 절 제목. 시험 칸의 파일은 `src/HitPan.Tests/` 아래(실행 안 함).

### A. 로그인 · 세션 · 권한 · 운영 기반

| 임시번호 | 업무 기능 | 메뉴/화면(경로) | API(컨트롤러.메서드 · 파일:줄) | 누가 부르나 | 주 테이블 | 상태 | 시험 근거 | 기존 문서 대응 | 비고 |
|---|---|---|---|---|---|---|---|---|---|
| REQ-B-001 | 본사 로그인 | `/backoffice/login` (`Auth/BackofficeLogin.razor`) → 화면 쪽 `Controllers/BackofficeAuthController.cs:40` signin | `BackofficeAuthController` admin/login `:32` | 본사 직원 화면 | `platform_admins` | 🟢 | `BackofficeAnonymousAdminApiGateTests` · `BackofficeSessionGuardGateTests` | PRD 「계정 체계」 | 로그인 SQL 은 `platform_admins` 만 읽는다(`:45`) |
| REQ-B-002 | 대리점 로그인 | 같은 화면 | 같은 파일 reseller/login `:85` | 대리점 화면 | `reseller_accounts` · `resellers` | 🟢 | `BackofficeRoleScopeGateTests` | PRD 「계정 체계」 | — |
| REQ-B-003 | 세션(쿠키) · 로그아웃 · 만료 토큰 버림 | 전 화면 | 화면 쪽 `Program.cs:43-88` · signout `Controllers/BackofficeAuthController.cs:103` · `Services/BackofficeSessionGuard.cs` | 본사 · 대리점 화면 | — | 🟢 | `BackofficeSessionGuardGateTests` | — | 토큰 수명 기본 8시간(`BackofficeAuthController.cs:171`) |
| REQ-B-004 | 요청마다 계정 활성 · 역할 재확인(끈 계정 즉시 차단) · 대리점 행 범위 | (화면 없음 — 서버 필터) | `Filters/BoAccessGuard.cs` · 서비스 `BoLiveAccountReader.cs:88-105` · `ResellerScope.cs` · `Filters/ResellerScopeArgumentFilter.cs` | 모든 인증 요청 | `platform_admins` · `bo_users` · `reseller_accounts` | 🟢 | `BackofficeRoleDowngradeGateTests` · `BackofficeGuardStartupGateTests` · `BackofficeRoleScopeGateTests` | 02-A18(행 범위) | — |
| REQ-B-005 | 권한 관리(권한 키별 허용 역할 편집) | `/owner/permissions` (`Owner/OwnerPermissionsPage.razor`) | `BoPermissionsController` Get `:27` · Put `:37` · 서비스 `BoPermissionService.cs:104,191` | 본사 직원 화면 | `bo_permissions`(시드 32행 — `90_seed_permissions.sql`) | 🟡 | `BackofficeOwnerPolicyGateTests` · `BackofficeOwnerPolicyGateApiTests` | 02-A15 | 메뉴는 「설정 OWNER」 묶음 안 — 노출 조건 `account_type == platform_owner`(`BackofficeSidebar.razor:135`). 사이드바 주석 `:76-84` 는 「그 값은 토큰에 들어가지 않아 아무에게도 안 보인다」고 적고, 정책 쪽 주석(`Auth/BackofficePolicies.cs:48-54`)은 뒤에 고쳤다고 적는다 — **지금 보이는지는 못 쟀다** |
| REQ-B-006 | 본사 운영 계정 관리(목록 · 생성 요청 · 삭제 요청 · 켜기/끄기) | `/admin/bo-users` (`Owner/OwnerBoUsersPage.razor` · `BoUserCreateDialog.razor`) | `OwnerBoUsersController` List `:45` · request-create `:75` · request-delete `:132` · activate `:172` · deactivate `:176` | 본사 직원 화면 | `bo_users` · `bo_approval_queue` | 🟡 | — | 02-A12 | 🔴 로그인 SQL 이 `bo_users` 를 안 읽는다(REQ-B-001 비고) ⇒ 여기서 만든 계정의 **로그인 길이 코드에 없다** |
| REQ-B-007 | 4-eyes 결재함(대기 목록 · 승인 · 반려 → 승인 시 계정 생성/삭제 실행) | `/admin/approvals` (`Owner/OwnerApprovalsPage.razor` · `ApprovalRejectDialog.razor`) | `OwnerApprovalController` List `:36` · approve `:79` · reject `:137` | 본사 직원 화면 | `bo_approval_queue` · `bo_users`(INSERT `:183`) | 🟢 | — | 02-A13 | 006 과 한 쌍 |
| REQ-B-008 | MFA 등록(상태 · 등록 시작 · 확인 · 검증) | `/admin/mfa-setup` (`Owner/OwnerMfaSetupPage.razor`) | `OwnerMfaController` status `:37` · enroll-start `:63` · enroll-confirm `:81` · verify `:129` · 서비스 `MfaService.cs` | 본사 직원 화면 | `bo_user_mfa` | 🟡 | — | 02-A14 | 로그인 경로가 MFA 를 보지 않는다 — `bo_user_mfa` · `IMfaService` 를 참조하는 파일 = `OwnerMfaController.cs` · `MfaService.cs` · `Program.cs` 뿐(`grep -rn "IMfaService\|bo_user_mfa"`). verify `:129` 는 화면 호출 0 |
| REQ-B-009 | 자격증명 상태 · 상태 점검 · 시험 메일 | `/owner/credentials-status` (`Owner/OwnerCredentialsStatusPage.razor`) | `CredentialsStatusController` status `:36` · healthz `:101` · test-mail `:306` | 본사 직원 화면 | — (환경값 판독 · 항목 키 `smtp` · `nts`) | 🟢 | `BackofficeSmtpHealthzParityGateTests` | 02-A16 | — |
| REQ-B-010 | 감사 로그 적재 | (화면 없음) | 서비스 `BoAuditService.cs:42` — 호출 7개 컨트롤러 16곳(Owner 3종 · 대리점 시리얼 · 정산 · 도메인 · 프로모션) + 직접 INSERT `CsAdminController.cs:1044,1098` · `SignupsAdminController.cs:573` | 서버 내부 | `bo_audit_log` | 🟡 | — | — | **쓰기만 있다** — `FROM bo_audit_log` 0건(조회 API · 화면 없음) |
| REQ-B-011 | 민감 동작 전 비밀번호 재확인 대화상자 | `Components/Common/StepUpDialog.razor` | 부르는 주소 `api/auth/verify-password`(`:73`) — **백오피스 API 에 그 라우트 0** | — | — | 🎭 | — | — | 이 대화상자를 여는 화면도 0(`grep -rn StepUpDialog` = 자기 파일뿐) |
| REQ-B-012 | 백오피스 스키마 적용(기동 시 SQL 번호순 적용 · MySQL 8 호환 보정) | (화면 없음) | 서비스 `SchemaMigrator.cs` · 켜는 곳 `Program.cs:161`(환경값이 켜져 있을 때만) | 서버 기동 | `_schema_migrations` | 🟢 | `BackofficeSchemaMysql8GateTests` · `BackofficeSchemaShipGateTests` · `Db3960BackofficeNoOpGateTests` | `20261011_스키마적용기_MySQL8호환_설계문서.md` | 기본은 꺼짐 |

### B. 가입 · 결제 · 고객(테넌트)

| 임시번호 | 업무 기능 | 메뉴/화면(경로) | API(컨트롤러.메서드 · 파일:줄) | 누가 부르나 | 주 테이블 | 상태 | 시험 근거 | 기존 문서 대응 | 비고 |
|---|---|---|---|---|---|---|---|---|---|
| REQ-B-013 | 사업자번호 확인(체크섬 + 국세청 상태 조회 · 무응답 시 체크섬 폴백) | 랜딩 가입 화면 | `BizNoVerifyController` Verify `:38` | 랜딩 (`SignupPage.razor:217`) | — (저장 0) | 🟢 | — | E-10 | — |
| REQ-B-014 | 희망 도메인 별칭 사용 가능 확인 | 랜딩 가입 화면 | `DomainAliasController` Check `:30` → 서비스 `DomainAliasService.cs:38` | 랜딩 (`SignupPage.razor:275`) | `tenants`(읽기 `:79`) · `landing_signups`(읽기 `:88`) | 🟢 | — | — | — |
| REQ-B-015 | 가입 신청 접수(가입서 + 승인대기 고객사 행 생성 + 접수 메일) | 랜딩 가입 화면 | `LandingSignupController` Signup `:51` | 랜딩 (`SignupPage.razor:472`) | `landing_signups`(INSERT `:238`) · `tenants`(INSERT `:288` 상태 pending · `owner_email` `:312`) | 🟢 | `BackofficeAnonymousEntrySealGateTests` · `BoSignupTenantKeyGateTests` · `BackofficeSignupTokenLogGateTests` | PRD 「랜딩 → 백오피스 (Push)」 · E-10 | 요청에 대표자명 칸이 있으나(DTO `CeoName` `:477` · 필수값) **INSERT 두 곳(`landing_signups` `:238-244` · `tenants` `:288-294`) 어디에도 안 들어간다 — 영속 0**(같은 파일 `:283-286` 주석이 「본사가 안 가진다」고 적는다) · 사업자번호는 해시로만 저장(`:181-182`) |
| REQ-B-016 | 베타 신청 접수 | (ERP 웹 폴더의 옛 랜딩 정적 화면) | `LandingPublicController` BetaSignup `:91` | `src/HitPan.Web/wwwroot/landing.html:513` · `landing-web.html:875` · `landing-sns.html:679` | `beta_signups`(INSERT `:107`) | 🟡 | — | E-10 | **쓰기만** — 조회 API · 화면 0 |
| REQ-B-017 | 가입 본인 확인(OTP 발송 · 검증) | — | 같은 파일 SendOtp `:131` · VerifyOtp `:138` | 호출자 0 | — | 🎭 | — | E-11 | 고정 응답만 돌려준다(검증 결과 항상 거짓) |
| REQ-B-018 | 결제 설정 조회(결제 모듈 준비 여부) | 랜딩 결제 화면 | `TossPaymentsController` ClientConfig `:42` | 랜딩 (`PaymentPage.razor:94`) | — | 🟢 | `BackofficeRoleScopeGateTests`(공개 입구 목록) | E-12 | — |
| REQ-B-019 | 결제 승인(결제 대행사 확인 → 결제 기록) | — | 같은 파일 Confirm `:61` | **호출자 0**(`git grep "payments/toss"` = config 만) | `tenant_payments`(INSERT `:127`) | 🟡 | — | E-12 | 서버 입구만 있다 |
| REQ-B-020 | 결제 확인 즉시 활성 · 시리얼 발급 | 랜딩 결제 화면 | `LandingSignupController` ConfirmPayment `:360` — `[NonAction]`(`:358`) 으로 **라우트 비등록** | 랜딩 `PaymentPage.razor:179` 가 **여전히 부른다** | `landing_signups` · `tenants` | 🟡 | `BackofficeAnonymousEntrySealGateTests` | 결재 2026-10-27(같은 파일 주석 `:355-357`) | 본문은 보존 · 활성과 시리얼은 본사 승인(REQ-B-022)에서만 나간다 |
| REQ-B-021 | 고객 신청 목록 | 고객 관리 › 고객 신청 `/admin/signups` (`Platform/AdminSignups.razor`) | `SignupsAdminController` List `:66` | 본사 직원 화면 | `landing_signups` · `tenants` | 🟢 | `BoSignupTenantKeyGateTests` | 02-A6 | 삭제 처리분은 목록에서 뺀다 |
| REQ-B-022 | 고객 신청 승인(= 고객사 활성 + **시리얼 발급** + DNS 발급 + ERP 웹훅 + 안내 메일) | 같은 화면 | 같은 파일 Approve `:116` | 본사 직원 화면 | `landing_signups`(`:187`) · `tenants`(`license_key_hash` `:202`) | 🟢 | `BoSignupTenantKeyGateTests` · `BackofficeMailHistoryGateTests` | 02-A6 · PRD 「프로비저닝 엔드포인트」 | 시리얼 평문은 응답 1회 + 메일 본문에만 · DB 는 해시 |
| REQ-B-023 | 시리얼 **재발급** · 재발송 | 같은 화면 | 같은 파일 ResendLicense `:293` | 본사 직원 화면 | `tenants`(`license_key_hash` 덮어씀 `:352`) | 🟢 | — | 02-A6 | 🔴 새 키를 만들어 해시를 **덮어쓴다** — 옛 해시 · 재발급 횟수 · 사유를 남기는 표는 없다(서버 로그 한 줄뿐) |
| REQ-B-024 | 고객 신청 반려 | 같은 화면(`RejectReasonDialog.razor`) | 같은 파일 Reject `:394` | 본사 직원 화면 | `landing_signups`(`:401`) | 🟢 | — | 02-A6 | — |
| REQ-B-025 | 고객 신청 삭제(논리삭제 + 승인대기 고객사 · 도메인 · 웹훅 행 삭제 + 감사 로그) | 같은 화면 | 같은 파일 Delete `:444` | 본사 직원 화면 | `landing_signups`(`:589`) · `tenants`(`:524`) · `tenant_domains`(`:522`) · `webhook_outbox`(`:523`) · `bo_audit_log`(`:573`) | 🟢 | — | 02-A6 | — |
| REQ-B-026 | 고객 목록(상태 · 검색 · **ERP 설치 유무 표시**) | 고객 관리 › 고객 목록 `/admin/tenants` (`Platform/AdminTenantsV2.razor`) | `TenantsAdminController` List `:44` + 서비스 `TenantInstallStateReader.cs:34-45` | 본사 직원 화면 | `tenants` · `tenant_update_state`(존재 여부) · `serial_verify_attempts`(존재 여부) | 🟢 | `BackofficeInstallStateGateTests` | 02-A5 · `20261102_설치유무표시_설계문서.md` | 설치 판정 재료 = 대표 아이디 수신 시각 · 판 보고 유무 · 설치 통과 기록 유무 |
| REQ-B-027 | 고객 상세(기본 · 구독 · 대리점 · 결제 이력 10건) | `/admin/tenants/{id}` (`Platform/AdminTenantDetailV2.razor`) | 같은 파일 Get `:93` | 본사 직원 화면 | `tenants` · `resellers` · `landing_signups` · `tenant_payments` | 🟢 | — | PRD 「/backoffice/tenants/{id}」 | 화면에 **쓰는 판(버전) · 기기 · 도메인 칸은 없다**. 결제 이력 연결 = 회사명 글자(`:146`) |
| REQ-B-028 | 고객 정지 · 활성 복구(→ ERP 웹훅) | 목록 · 상세 화면(`TenantSuspendDialog.razor`) | 같은 파일 suspend `:165` · activate `:194` | 본사 직원 화면 | `tenants`(`:176`,`:202`) · `webhook_outbox` | 🟢 | — | 02-A5 | — |
| REQ-B-029 | 고객 삭제(기기 · 리워드 · 시도 기록 · 결제 · 가입서 · 고객사 행 삭제 + DNS 회수) | 목록 · 상세 화면 | 같은 파일 Delete `:224` | 본사 직원 화면 | `tenants`(`:270`) 외 6표(`:245-272`) | 🟢 | — | 02-A5(P0-5) | 권한 키는 정지와 같은 것을 쓴다(`:225`) |
| REQ-B-030 | 주인 없는 DNS 레코드 정리 | — | 같은 파일 cleanup-orphan-dns `:301` | **화면 호출 0** | (외부 DNS) | 🟡 | — | 02-A17 주변 | — |
| REQ-B-031 | 구독 상태 변경 알림(백오피스 → ERP 웹훅 · 재시도 발송) | (화면 없음) | 서비스 `WebhookOutboundService.cs:60-160` · `WebhookDispatcher.cs`(상주 발송 · `Program.cs:49`) → ERP `api/internal/webhook/{subscription\|device-slot}` | 서버 내부(승인 `SignupsAdminController.cs:212` · 정지/활성 `TenantsAdminController.cs:183,209`) | `webhook_outbox`(INSERT `:146`) | 🟢 | `WebhookAccountVocabGateTests` | PRD 「구독결제 = 즉시 Push」 | 받는 주소 = `{tenant_code}.hitpan.kr`(`:94`). 계정 변경 · 기기 슬롯 변경 발행 함수(`:46-57`)는 **부르는 곳 0** |
| REQ-B-032 | 웹훅 발송함 조회 · 재시도 | — | `WebhookAdminController` outbox `:26` · retry `:65` | **화면 호출 0** | `webhook_outbox` | 🟡 | — | — | — |
| REQ-B-033 | 고객사 **계정 수 · 기기 슬롯 · 등급 · 대리점 귀속 변경** | — | 없음 — `tenants` 의 `max_users` · `extra_accounts` · `extra_device_slots` · `subscription_tier` · `reseller_id` 에 값을 넣는 UPDATE 0건(`grep -rn -E "reseller_id\s*=\s*@\|extra_accounts\s*=\|max_users\s*=\s*@\|subscription_tier\s*=\s*@"` → `pricing_plans` 쪽 1건뿐) | — | `tenants` | ⬜ | — | PRD 「/backoffice/tenants/{id}/subscription」 · 요구사항 R-3 6단계 「변경」 | 칸은 있고 읽는 곳(웹훅 · claim · 대리점 포털)도 있다. **쓰는 곳이 없다** |
| REQ-B-034 | 고객사 **직원 조회**(ERP → 백오피스 Pull 5분) | — | 없음 — 백오피스 쪽 스케줄러 · 호출 · 받는 표 0(`grep -rn -i -E "employee\|/api/sync\|PeriodicTimer\|BackgroundService"` → 웹훅 발송기 1건뿐) | — | — | ⬜ | — | PRD 「/backoffice/tenants/{id}/employees」 · 「Pull 동기화 스케줄러」 · E-01 | ERP 쪽에는 내주는 문이 있다(`src/HitPan.API/Controllers/SyncController.cs:19`) |
| REQ-B-035 | 고객사 기기 조회 · 회수(본사) | — | `DeviceRegistrationController.cs` 둘째 컨트롤러 tenant/{id} `:342` · revoke `:367` | **화면 호출 0**(시험 `BackofficeAnonymousAdminApiGateTests` 만) | `tenant_devices` | 🟡 | `BackofficeAnonymousAdminApiGateTests` | PRD 「/backoffice/tenants/{id}/devices」 | — |
| REQ-B-036 | 프로비저닝 현황 · 재시도 화면 | — | 없음(라우트 0) | — | — | ⬜ | — | PRD 「/backoffice/provisioning」 | 프로비저닝 동작 자체는 REQ-B-022 · REQ-B-037 안에 있다 |

### C. 시리얼 · 설치 · 기기 · 업데이트 · 도메인

| 임시번호 | 업무 기능 | 메뉴/화면(경로) | API(컨트롤러.메서드 · 파일:줄) | 누가 부르나 | 주 테이블 | 상태 | 시험 근거 | 기존 문서 대응 | 비고 |
|---|---|---|---|---|---|---|---|---|---|
| REQ-B-037 | 설치 부트스트랩(시리얼 대조 → 도메인 · 터널 발급 → 회사 기본값 공급) | (화면 없음) | `InstallerBootstrapController` Bootstrap `:69` → 서비스 `CloudflareDomainService.cs:68,142,177,252` | ERP 설치기(`installer/HitPan-Universal.iss:632`) | `tenants`(읽기 `:105`) · `landing_signups`(읽기) · `serial_verify_attempts`(INSERT `:294` 성공 · `:452` 실패) | 🟢 | `Integrity/InstallerBootstrapPreverifyGateTests` · `Installer/InstallerBootstrapMessageGateTests` | E-02 · `20261007_설계_작12_1차수_설치부트스트랩_선검증.md` | 응답 = 테넌트코드 · 회사명 · 전화 · 메일 · 요금제 · 도메인 · 터널 값. 요청의 컴퓨터 이름 · OS 판 · 설치기 판은 **저장하지 않는다**(DTO 에만 있음 `:494-502`). 터널 ID · 터널 값도 본사 표에 안 남는다 |
| REQ-B-038 | 설치 시도 제한(PC 지문 단위 5회 · 60분 뒤 자동 해제 · 유효 키는 잠금과 무관 통과) | (화면 없음) | 같은 파일 `:39-40` · `:136-190` | ERP 설치기 · 워치독 | `serial_verify_locks`(`:286`,`:421`) | 🟢 | `InstallerBootstrapPreverifyGateTests` | E-02 | — |
| REQ-B-039 | 터널 자가 복구용 재호출(축소 응답) | (화면 없음) | 같은 파일 `:47` · 축소 응답 `:300-317` | ERP 실행 중(워치독 `src/HitPan.Watchdog/AutoUpdate/TunnelTokenRecovery.cs:85`) | 위와 같음 | 🟢 | `HitPan.Watchdog.Tests/InstallerBootstrapReducedResponseGateTests` | E-09 | — |
| REQ-B-040 | 라이선스 + 사업자번호 대조 → 설치 증표 · 구독 스냅샷 발급 | (화면 없음) | `LandingPublicController` ClaimLicense `:149` · 서비스 `SerialSignatureService.cs:83` | ERP 설치기(`HitPan-Universal.iss:773`) | `tenants`(읽기 `:177`,`:236`) · `landing_signups.biz_no_hash`(읽기 `:197`) | 🟢 | — | E-03 | 저장 0(읽기만). 사업자번호는 받아 해시로 바꿔 대조한다 |
| REQ-B-041 | 시리얼 서명 공개키 공개 | — | 같은 파일 GetSerialPublicKey `:295` | 호출자 = 시험뿐 | — | 🟡 | `BackofficeRoleScopeGateTests` | — | — |
| REQ-B-042 | 브라우저 시리얼 검증(지문 잠금 5회 · 검증 지문 기록) | — | `SerialVerifyController` Verify `:38` | **호출자 0**(`git grep "serial/verify" -- src installer` 컨트롤러 밖 0건) | `tenants`(`serial_verified` · `_at` · `_fingerprint` UPDATE `:125`) · `serial_verify_locks` · `serial_verify_attempts`(`:209`) | 🟡 | — | — | 🔴 `tenants.serial_verified_fingerprint` 를 쓰는 유일한 길 — 부르는 곳이 없으니 **그 칸은 지금 채워지지 않는다** |
| REQ-B-043 | 시리얼 잠금 목록 · 해제 | — | 같은 파일 둘째 컨트롤러 List `:290` · Unlock `:315` | **화면 호출 0** | `serial_verify_locks` | 🟡 | `BackofficeAnonymousAdminApiGateTests` | — | — |
| REQ-B-044 | 기기 등록(요금제별 PC · 모바일 한도) · 기기 확인 | — | `DeviceRegistrationController` Register `:41` · Check `:205` | ERP 화면 `src/HitPan.Web/Pages/Settings/UserInfoPage.razor.cs:122` — 🔴 같은 파일 주석 `:124-128` 이 「조기 return 에 항상 걸려 이 요청은 나가지 않는다」고 적음 · Check 는 호출자 0 | `tenant_devices`(INSERT `:163`) | 🟡 | `DeviceAndKeyGateTests` 등(ERP 쪽) | PRD 「기기 조회」 | ⇒ 본사 기기 표에 **넣는 길이 지금 없다** |
| REQ-B-045 | 업데이트 결과 수신(이전 판 → 새 판 · 채널 · 성공/실패 · 사유) | (화면 없음) | `TelemetryController` ReportUpdateHistory `:65` | ERP 실행 중(워치독 — 주소 기본값 `src/HitPan.Watchdog/WatchdogOptions.cs:18`) | `tenant_update_history`(INSERT `:142`) · `tenant_update_state`(upsert `:164`) | 🟡 | `WatchdogSuccessRecordCouplingGateTests` | E-07 | 🔴 **쌓기만 한다** — 판을 보여 주는 화면 · 조회 API 0. `current_version` 을 읽는 SQL 0건. 읽는 곳 = 존재 여부(`TenantInstallStateReader.cs:37`) · 60초 중복 판정(`:124`) |
| REQ-B-046 | 대표 아이디 수신(ERP 첫 보고) | (화면 없음) | 같은 파일 ReportOwnerAccount `:209` | ERP 실행 중(`src/HitPan.API/Services/Headquarters/HeadquartersClient.cs:75`) | `tenants`(`owner_account_id` · `owner_collected_at` · `owner_collect_path` UPDATE `:270`) | 🟢 | `BackofficeS2OwnerReportGateTests` | E-08 | 허용 칸 2개 밖이면 거부 · 자격증명 모양 값 거부. 이 시각이 REQ-B-026 설치 유무의 첫째 재료 |
| REQ-B-047 | 워치독 상주 점검 수신(5분 주기 · 긴급) | — | 없음 — `/watchdog/ping` · `/watchdog/emergency` 라우트 0(`grep -rn -i "watchdog/ping\|watchdog/emergency"` 백오피스 = 주석 1줄 `TelemetryController.cs:20`) | ERP 실행 중(워치독 기본 주소 `WatchdogOptions.cs:12-13`) | — | ⬜ | — | E-06 | `TelemetryController.cs:16-22` 주석이 「수신부 0건 · 라우트 자체가 없었다」고 적는다 |
| REQ-B-048 | 워치독 모니터 화면 | `/admin/watchdog` (`Platform/AdminWatchdogMonitor.razor`) — 사이드바에 없음 | 화면이 부르는 `api/admin/watchdog/summary` · `emergencies`(`:139`,`:141`) — **라우트 0** | 본사 직원 화면 | — | 🎭 | — | — | — |
| REQ-B-049 | 업데이트 **게시** · 배포 관리 | — | 없음 — 컨트롤러 31개에 게시 · 배포 입구 0 | — | — | ⬜ | — | — | 게시는 이 갈래 밖(저장소 워크플로). 백오피스는 **결과 보고만 받는다**(REQ-B-045) |
| REQ-B-050 | 도메인 발급 이력 · 수동 발급 · 회수 | 설정 OWNER › 도메인 자동 발급 `/admin/tenant-domains` (`Platform/AdminTenantDomains.razor`) | `TenantDomainController` List `:39` · issue `:70` · revoke `:146` | 본사 직원 화면 | `tenant_domains`(INSERT `:108`,`:120` · UPDATE `:178`) | 🟢 | — | 02-A17 | 🔴 `tenant_domains` 에 넣는 곳은 **이 화면 길뿐**이다 — 승인(REQ-B-022) · 설치(REQ-B-037) 때의 발급은 이 표에 안 남는다 |

### D. 요금 · 프로모션 · 통계

| 임시번호 | 업무 기능 | 메뉴/화면(경로) | API(컨트롤러.메서드 · 파일:줄) | 누가 부르나 | 주 테이블 | 상태 | 시험 근거 | 기존 문서 대응 | 비고 |
|---|---|---|---|---|---|---|---|---|---|
| REQ-B-051 | 요금제 관리(목록 · 상세 · 등록 · 수정 · 켜기/끄기) | 결제·구독 › 요금제 `/admin/pricing` (`Platform/AdminPricing.razor`) | `PricingAdminController` plans `:43` · `:69` · POST `:115` · PUT `:249` · toggle `:334` | 본사 직원 화면 | `pricing_plans` · `pricing_history`(INSERT `:224`,`:310`,`:351`) | 🟢 | `BackofficePricingCreateGateTests` · `BackofficePromotionPricingDbGateTests` | 02-A10 | — |
| REQ-B-052 | 요금제 변경 이력 조회 | — | 같은 파일 history `:373` | **화면 호출 0** | `pricing_history` | 🟡 | — | — | — |
| REQ-B-053 | 공개 요금표 | 랜딩 요금 화면 3곳 | `LandingPublicController` GetPublicPricing `:48` | 랜딩 (`PricingPage.razor:82` · `PaymentPage.razor:105` · `Components/PricingSection.razor:48`) | `pricing_plans`(읽기 `:65`) | 🟢 | — | 02-A10 | — |
| REQ-B-054 | 공개 요금표(둘째 입구) | — | `PromotionsAdminController.cs` 셋째 컨트롤러 plans `:279` | **호출자 0** | `pricing_plans` | 🟡 | — | — | 같은 일의 입구가 둘 |
| REQ-B-055 | 프로모션 관리(목록 · 생성 · 켜기/끄기) | 마케팅 › 프로모션 관리 `/admin/promotions` (`Platform/AdminPromotions.razor` · `PromotionCreateDialog.razor`) | `PromotionController` List `:54` · POST `:96` · toggle `:159` | 본사 직원 화면 | `promotions_legacy` | 🟢 | `BackofficePromotionPricingDbGateTests` | 02-A11 | — |
| REQ-B-056 | 프로모션 사용 이력 조회 | — | 같은 파일 usages `:192` | **화면 호출 0** | `promotion_usages` | 🟡 | — | 02-A11 | — |
| REQ-B-057 | 프로모션 코드 사용(검증 · 차감) | — | 같은 파일 redeem `:225`(익명) | **호출자 0** | `promotion_usages`(INSERT `:267`) · `promotions_legacy`(`:271`) | 🟡 | — | 02-A11 | — |
| REQ-B-058 | 프로모션(둘째 판) · 고객사 리워드 지급 | — | `PromotionsAdminController` promotions-v2 `:32` · `:59` · `:118` / rewards `:185` · grant `:207` | **화면 · 호출자 0** | `promotions`(INSERT `:77`) · `tenant_rewards`(INSERT `:219`) | 🟡 | — | 02-A11 | 프로모션 표가 둘(`promotions` · `promotions_legacy`) |
| REQ-B-059 | 결제 · 환불 처리 화면 | `/admin/billing` (`Platform/AdminBillingPage.razor`) — 사이드바에 없음 | 화면의 서버 호출 0 | 본사 직원 화면 | — | 🎭 | — | — | 빈 목록 틀만 |
| REQ-B-060 | 전체 통계 화면 | `/admin/stats` (`Platform/AdminStatsDashboardPage.razor`) — 사이드바에 없음 | 화면의 서버 호출 0 | 본사 직원 화면 | — | 🎭 | — | PRD 「대시보드」 | 빈 값 틀만 |
| REQ-B-061 | 본사 대시보드 | `/admin/dashboard` (`Platform/AdminDashboard.razor`) — 사이드바에 없음 | 화면의 서버 호출 0 | 본사 직원 화면 | — | 🎭 | — | PRD 「/backoffice/dashboard」 | 「준비 중」 안내 + 이동 단추 |

### E. 대리점

| 임시번호 | 업무 기능 | 메뉴/화면(경로) | API(컨트롤러.메서드 · 파일:줄) | 누가 부르나 | 주 테이블 | 상태 | 시험 근거 | 기존 문서 대응 | 비고 |
|---|---|---|---|---|---|---|---|---|---|
| REQ-B-062 | 대리점 가입 신청(공개) | `/backoffice/reseller-apply` (`Auth/ResellerApplyPage.razor`) | `ResellerApplicationController` POST `:46` | 누구나(익명 · 랜딩 「협력업체」 안내가 이 주소를 가리킴) | `reseller_applications`(INSERT `:74`) | 🟢 | — | 02-A2 · 요구사항 R-3 1단계 | 사업자번호 · 대표자명이 **평문**으로 들어간다 |
| REQ-B-063 | 대리점 신청 심사(목록 · 상세 · 승인 → 대리점 + 계정 생성 + 안내 메일 · 반려) | 대리점 관리 › 대리점 신청 `/admin/reseller-applications` (`Platform/AdminResellerApplications.razor`) | `ResellerApplicationsAdminController` List `:47` · Get `:88` · approve `:126` · reject `:247` | 본사 직원 화면 | `resellers`(INSERT `:165`) · `reseller_accounts`(INSERT `:192`) · `reseller_applications`(`:209`,`:272`) | 🟢 | `BackofficeResellerMailTruthGateTests` | 02-A2 | 승인 시 임시 비밀번호를 만들어 메일로 보낸다(DB 는 해시) |
| REQ-B-064 | 대리점 목록 · 상세 | 대리점 관리 › 대리점 목록 `/admin/resellers` · `/admin/resellers/{id}` (`AdminResellersV2.razor` · `AdminResellerDetailV2.razor`) | `ResellersAdminController` List `:34` · Get `:82` | 본사 직원 화면 | `resellers` · `tenants`(건수) | 🟢 | `BackofficeResellerScreenTruthGateTests` | 02-A1 | 대리점 정지 · 수정 입구는 없다(조회 2개뿐) |
| REQ-B-065 | 대리점 시리얼 발급 · 회수 | 대리점 관리 › 대리점 시리얼 `/admin/reseller-serials` (`AdminResellerSerials.razor` · `SerialIssueDialog.razor`) | `ResellerSerialController` List `:37` · issue `:79` · revoke `:146` | 본사 직원 화면 | `reseller_serials`(INSERT `:108` · UPDATE `:158`) | 🟡 | — | 02-A3 | 🔴 발급 · 회수뿐 — 「쓰였다」로 바꾸는 코드 0(`claimed_tenant_id` · `claimed_at` 은 읽기 `:59-60` 만). 가입 · 설치 · claim 길이 이 표를 **읽지 않는다** |
| REQ-B-066 | 대리점 정산(월별 산출 · 확정 · 송금 완료) | 대리점 관리 › 대리점 정산 `/admin/reseller-settlements` (`AdminResellerSettlements.razor` · `SettlementCalcDialog.razor`) | `ResellerSettlementController` List `:41` · Get `:86` · calculate `:135` · confirm `:154` · paid `:183` → 서비스 `ResellerSettlementCalculator.cs` | 본사 직원 화면 | `reseller_settlements`(`:91`) · `reseller_settlement_lines`(`:107`) | 🟢 | `BackofficeSettlementStatusGateTests` | 02-A4 | 수수료율 = 코드 상수(`ResellerSettlementCalculator.cs:34`,`:65`) · 결제 연결 = 회사명 글자(`:75`) |
| REQ-B-067 | 대리점 포털(요약 · 내 고객사 · 내 정산) | 고객 관리 › 내 고객사 `/reseller/customers` · 정산 › 내 정산 `/reseller/settlement` | `ResellerPortalController` summary `:51` · settlements `:82` · customers `:128` | 대리점 화면 | `tenants`(`reseller_id` 조건) · `reseller_settlements` | 🟢 | `BackofficeRoleScopeGateTests` · `BackofficeRoleDowngradeGateTests` | 02-A18 · 02-A19 | 🔴 `tenants.reseller_id` 를 **넣는 코드가 0**(REQ-B-033) ⇒ 대리점 귀속 고객은 코드로는 생기지 않는다. summary 는 화면 호출 0 |
| REQ-B-068 | 대리점 둘째 판 화면(대시보드 · 고객 목록 · CS) | `/reseller/v2/dashboard` · `/reseller/v2/tenants` · `/reseller/v2/cs` — 사이드바에 없음 | 화면이 부르는 `api/reseller/v2/*` — **라우트 0** | 대리점 화면 | — | 🎭 | — | 요구사항 R-3 5단계(대리점 1차 응대) | — |
| REQ-B-069 | 시리얼 발급 화면(고객용 · 대리점용 · 2인 결재 대화상자) | `/admin/tenants/issue` · `/admin/resellers/issue` (`AdminTenantIssuePage.razor` · `AdminResellerIssuePage.razor` · `IssueFourEyesDialog.razor`) — 사이드바에 없음 | 대화상자가 부르는 `api/admin/issue/*`(`IssueFourEyesDialog.razor:63`) — **라우트 0** · 목록은 더미(`AdminTenantIssuePage.razor:95` 주석) | 본사 직원 화면 | — | 🎭 | — | — | 실제 고객 시리얼 발급은 REQ-B-022 · 023 이다 |
| REQ-B-070 | 대리점 수수료 현황 화면 | `/reseller/revenue` (`Reseller/ResellerRevenue.razor`) — 사이드바에 없음 | 서버 호출 0 | 대리점 화면 | — | 🎭 | — | PRD 「영업이익」 | 안내 글만 |
| REQ-B-071 | 대리점 영업 실적 · 순위 | — | 없음 | — | — | ⬜ | — | 요구사항 R-3 2 · 7단계 · PRD 「/resellers/{id}/sales」 | — |

### F. CS · 지식 문서 · 메일

| 임시번호 | 업무 기능 | 메뉴/화면(경로) | API(컨트롤러.메서드 · 파일:줄) | 누가 부르나 | 주 테이블 | 상태 | 시험 근거 | 기존 문서 대응 | 비고 |
|---|---|---|---|---|---|---|---|---|---|
| REQ-B-072 | 문의 쪽지 수신(인증 · 허용 칸 밖 거부 · 본문 검사 · 시간당 한도) | (화면 없음) | `CsInboundController` ReceiveMessage `:54` | ERP 실행 중(`src/HitPan.API/BackgroundServices/CsOutboxSenderWorker.cs:133`) | `bo_cs_tickets`(INSERT `:115`) · `bo_cs_reject_logs`(INSERT `:490`) | 🟢 | `CsInboundGateTests` · `CsMessagePipelineGateTests` | E-04 | 받는 칸 6개(식별자 · 유형 · 태그 · **본문 자유글** · 화면 코드 · ERP 판). 봉투에 테넌트 코드 · 시리얼 · 대표 아이디 |
| REQ-B-073 | 답변 · 공지 내려주기(ERP 가 당겨 감) | (화면 없음) | 같은 파일 replies/pull `:146` | ERP 실행 중(`CsOutboxSenderWorker.cs:292`) | `bo_cs_replies`(전달 시각 `:169`) · `bo_cs_outbound`(읽기 `:211`,`:243`) | 🟢 | `CsPipelineRoundTripGateTests` | E-08 | — |
| REQ-B-074 | 공지 수신 확인(ack) | (화면 없음) | 같은 파일 outbound/ack `:297` | ERP 실행 중(`CsOutboxSenderWorker.cs:596`) | `bo_cs_outbound`(`:332`) | 🟢 | `BackofficeCsOutboundGateTests` | — | — |
| REQ-B-075 | 상담 평가 수신(점수 · 의견) | (화면 없음) | 같은 파일 ratings `:359` | ERP 실행 중(`CsOutboxSenderWorker.cs:209`) | `bo_cs_tickets`(`rating` · `rating_comment` `:395`) | 🟢 | `CsRatingPipelineGateTests` | E-05 | — |
| REQ-B-076 | 고객A/S창구(목록 · 상세 · 답변 · 상태 · 분류 · 담당 · 약속 시각 · 처리 경로) | 고객지원센터 › 고객A/S창구 `/admin/cs` (`Platform/AdminCsListPage.razor` · `Components/CsTicketDetailPanel.razor`) | `CsAdminController` List `:173` · Get `:235` · reply `:308` · status `:338` · handled-via `:479` · category `:522` · assign `:548` · promise `:573` | 본사 직원 화면 | `bo_cs_tickets` · `bo_cs_replies`(INSERT `:328`) · `bo_cs_ticket_logs` | 🟢 | `CsAdminGateTests` · `CsStageGateTests` · `CsAsCounterStatusGateTests` · `CsSupportCenterScreenModelGateTests` | 02-A7 | — |
| REQ-B-077 | 전화 문의 수기 접수(고객사 찾기 포함) | 같은 화면(`CsManualIntakeDialog.razor`) | 같은 파일 phone `:598` · tenant-lookup `:677` | 본사 직원 화면 | `bo_cs_tickets`(INSERT `:640`) · `tenants`(읽기) | 🟢 | `CsAdminGateTests` | 02-A7 | — |
| REQ-B-078 | 안 읽은 CS 수(전체 · 고객사별) — 사이드바 빨간 숫자 · 아래 띠 | 전 화면(`Layout/CsStatusBar.razor`) | 같은 파일 counts `:426` · counts/tenant `:448` | 본사 직원 화면(`Services/CsCountsService.cs:37` · `CsTenantCountsService.cs:89`) | `bo_cs_tickets` | 🟢 | `CsBarScopeTests` | 02-A7 | — |
| REQ-B-079 | 히트판공지 전송(전체 · 개별 · 대상 수 미리보기 · 목록 · 취소) | 고객지원센터 › 히트판공지 전송 `/admin/cs/notice` (`AdminCsNoticePage.razor` · `CsNoticeComposeDialog.razor`) | 같은 파일 target-count `:701` · outbound POST `:711` · GET `:822` · cancel `:866` | 본사 직원 화면 | `bo_cs_outbound`(INSERT `:777`,`:804`) | 🟢 | `BackofficeCsOutboundGateTests` · `CsNoticeScreenModelGateTests` | 02-A8 | — |
| REQ-B-080 | CS 보관 기간 정책 · 파기(본문 지움 + 감사 로그) | 같은 화면(`CsNoticeRetentionDialog.razor`) · A/S 창구 파기 단추 | 같은 파일 retention `:890`,`:908` · purge-candidates `:935` · 쪽지 purge `:993` · 공지 purge `:1065` | 본사 직원 화면 | `bo_cs_retention_policy` · `bo_cs_tickets`(`purged_*`) · `bo_cs_outbound`(`purged_*`) · `bo_audit_log` | 🟢 | `BackofficeCsOutboundGateTests` | 02-A8 | — |
| REQ-B-081 | CS 표 준비 단추(공지 · 보관 표가 아직 없을 때) | 같은 화면(`AdminCsNoticePage.razor:310`) | 같은 파일 schema/prepare `:1284` | 본사 직원 화면 | (DDL 실행) | 🟢 | — | — | 표가 없으면 목록 응답이 「준비 전」 표시를 돌려준다(`:828`,`:897`,`:941`) |
| REQ-B-082 | 고객지원처리조회(지식 문서: 목록 · 상세 · 초안 · 개정/승인/폐기 · 쪽지에서 승격 · 파일 미러 내보내기) | 고객지원센터 › 고객지원처리조회 `/admin/kb` (`AdminKbPage.razor` · `KbDraftDialog.razor` · `KbExportDialog.razor`) | `KbController` docs `:60` · `:87` · reference `:102` · promote `:123` · POST docs `:165` · revise `:219` · export `:272` | 본사 직원 화면 | `bo_kb_docs`(INSERT `:199`,`:252`) · `bo_kb_doc_logs`(`:337`) | 🟢 | `CsKbGateTests` | 02-A9 | reference `:102` 는 화면 호출 0 |
| REQ-B-083 | 외부 반출 동의 게이트(고객사 동의 기록이 있어야 통과) | (화면 없음) | `Security/BoExternalAiGate.cs:58`(DI 등록 `Program.cs:68`) | **쓰는 곳 0**(`grep -rn "IBoExternalAiGate"` = 등록 1줄 + 자기 파일) | `bo_ai_export_consents`(읽기) | 🟡 | `ExternalAiExportGateTests` · `CsKbGateTests` | 본사행 E-13 주변 | 동의를 **넣는 코드 0**(INSERT 는 시험 `CsKbGateTests.cs:263` 뿐) |
| REQ-B-084 | CS 챗봇(본사 쪽 자동 응답 · 자동 분류) | — | 없음 — 응답을 만들어 내는 코드 0. `bo_cs_tickets.auto_class` 에는 규칙 분류값이 그대로 들어간다(`CsInboundController.cs:115-128`) | — | (`bo_cs_tickets` 의 `auto_class` · `auto_confidence` · `handler_type` 칸만 있음) | ⬜ | — | `20261007_설계서_CS쪽지_AI3사자동화_대소메뉴별.md` · `20261008_AI수석_CSAI_프롬프트품질설계.md` | 문서 파일명은 원문 그대로 옮긴 것 |
| REQ-B-085 | 메일 발송 + 발송 이력 적재 | (화면 없음) | 서비스 `EmailSender.cs:39,42` · 이력 INSERT `:161` | 서버 내부(가입 접수 · 승인 · 재발송 · 대리점 승인 · 시험 메일) | `bo_email_send_history` | 🟡 | `BackofficeMailHistoryGateTests` | 02-A6 비고(K16) | **쓰기만** — 이력 조회 API · 화면 0. 본문은 담지 않는다(받는 주소 · 제목 · 결과 · 사유) |
| REQ-B-086 | 대리점 계약서 PDF 생성(신청 접수 때) | 대리점 신청 화면 | `ResellerApplicationController.cs:125` → 서비스 `ContractPdfGenerator.cs` | 익명 신청 길 | — | 🟢 | — | — | 생성물의 전달 · 보관 자리는 열어 보지 않았다(§4) |
| REQ-B-087 | OWNER 안내 허브 3장 | `/owner/users` · `/owner/platform-users` · `/owner/system-config` · `/owner/test-flow` — 사이드바에 없음 | 서버 호출 0 | 본사 직원 화면 | — | 🎭 | — | — | 안내 글 + 다른 화면으로 가는 단추 |
| REQ-B-088 | 옛 주소 넘김 8장 | `/platform/dashboard` · `tenants` · `resellers` · `promotions` · `revenue` · `commission` / `/admin/commission` / `/reseller/payout` | 서버 호출 0(다른 화면으로 넘기기만) | — | — | 🟡 | — | — | `/platform/revenue` 는 틀뿐인 `/admin/billing` 으로, `/platform/dashboard` 는 「준비 중」으로 넘어간다 |

### 컨트롤러 31개 ↔ 행 대조 (빠짐 0 확인)

| 컨트롤러 파일 | 행 | 컨트롤러 파일 | 행 |
|---|---|---|---|
| `BackofficeAuthController` | 001 · 002 | `PromotionController` | 055 · 056 · 057 |
| `BizNoVerifyController` | 013 | `PromotionsAdminController`(클래스 3개) | 054 · 058 |
| `BoPermissionsController` | 005 | `ResellerApplicationController` | 062 · 086 |
| `CredentialsStatusController` | 009 | `ResellerApplicationsAdminController` | 063 |
| `CsAdminController` | 076~081 | `ResellerPortalController` | 067 |
| `CsInboundController` | 072~075 | `ResellerSerialController` | 065 |
| `DeviceRegistrationController`(클래스 2개) | 035 · 044 | `ResellerSettlementController` | 066 |
| `DomainAliasController` | 014 | `ResellersAdminController` | 064 |
| `InstallerBootstrapController` | 037 · 038 · 039 | `SerialVerifyController`(클래스 2개) | 042 · 043 |
| `KbController` | 082 | `SignupsAdminController` | 021~025 |
| `LandingPublicController` | 016 · 017 · 040 · 041 · 053 | `TelemetryController` | 045 · 046 |
| `LandingSignupController` | 015 · 020 | `TenantDomainController` | 050 |
| `OwnerApprovalController` | 007 | `TenantsAdminController` | 026~030 |
| `OwnerBoUsersController` | 006 | `TossPaymentsController` | 018 · 019 |
| `OwnerMfaController` | 008 | `WebhookAdminController` | 032 |
| `PricingAdminController` | 051 · 052 | (화면 쪽) `HitPan.Backoffice/Controllers/BackofficeAuthController` | 001 · 003 |

라우트 수 = `[Http…]` 속성 **125줄**(`git grep -c -E "^\s*\[Http(Get|Post|Put|Delete|Patch)" -- src/HitPan.Backoffice.API/Controllers` 파일별 합 · 2026-12-01 이어 쓴 조사에서 다시 셈 — 앞 조사가 적은 139 는 재현되지 않았다) + `/healthz` 1개(`Program.cs:155`). 이 표의 정본 대조는 §5.

## §2 본사가 실제로 갖는 데이터 전수

기준 = 출하 스키마 `installer/backoffice/*.sql` 의 표 **41개**(`00` 28 · `10` 1 · `20` 2 · `40` 4 · `41` 3 · `45` 2 · `46` 1) + 적용기가 만드는 `_schema_migrations`. 🔴 **이 절은 「칸이 있고 코드가 거기에 쓴다」까지다. 운영 DB 에 실제 몇 행이 있는지는 안 봤다.** 파일 경로는 `src/HitPan.Backoffice.API/` 기준.

### 2-0 표별 최종 칸 수 — 16개 파일을 번호 순서대로 접은 값 (이어 쓴 조사 · 2026-12-01)

**센 방법**: `installer/backoffice/*.sql` 16개를 파일 이름 순(= 적용기 `Services/SchemaMigrator.cs:93` 이 적용하는 순서)으로 읽어 ① 주석을 걷고 ② `CREATE TABLE` 괄호 안을 맨 바깥 쉼표로 쪼개 `PRIMARY · UNIQUE · KEY · INDEX · CONSTRAINT · FOREIGN · CHECK` 로 시작하지 않는 조각을 칸으로 세고 ③ 뒤 파일의 `ALTER TABLE … ADD COLUMN` 을 더하고(같은 이름이 이미 있으면 0) `DROP COLUMN` 을 뺐다. 같은 표를 다시 `CREATE TABLE IF NOT EXISTS` 하는 자리는 칸 목록이 같은지 대조만 했다. 🔴 **파일을 접어 센 것이지 운영 DB 를 `DESCRIBE` 한 것이 아니다.** `tenants` 는 눈으로 한 번 더 셌다(`00_backoffice_core.sql:105-134` = 30줄).

**결과**: 표 **41개 · 칸 491개**. `DROP COLUMN` · `CHANGE` · `MODIFY` · `RENAME` · `DROP TABLE` = **0건**(`git grep -n -i -E "DROP COLUMN|CHANGE COLUMN|MODIFY|RENAME|DROP TABLE" -- installer/backoffice` → 0). 칸이 늘어난 표는 4개뿐이다.

| 표 | 첫 정의(파일 · 칸) | 뒤 파일이 더한 칸 | 최종 |
|---|---|---|---|
| `tenants` | `00` · 30 | `30` +`extra_accounts` / `32` +`owner_account_id` · `owner_email` · `owner_collected_at` · `owner_collect_path` | **35** |
| `landing_signups` | `00` · 13 | `31` +`tenant_id` | **14** |
| `tenant_payments` | `10` · 11 | `11` +`approved_at_dt` | **12** |
| `bo_cs_tickets` | `40` · 21 | `41` +`promised_at` / `42` +`read_at` · `read_by` · `handled_via` · `rating` · `rated_at` · `rating_comment` / `45` +`purged_at` · `purged_by` · `purge_reason` | **31** |

나머지 37개(첫 정의 = 최종): `platforms` 8 · `platform_admins` 10 · `resellers` 18 · `reseller_accounts` 11 · `reseller_applications` 16 · `bo_users` 11 · `bo_user_mfa` 8 · `bo_permissions` 7 · `bo_audit_log` 11 · `bo_approval_queue` 15 · `tenant_domains` 11 · `tenant_etax_settings` 12 · `promotions` 17 · `pricing_plans` 17 · `pricing_history` 10 · `tenant_rewards` 10 · `serial_verify_attempts` 7 · `serial_verify_locks` 10 · `promotions_legacy` 14 · `promotion_usages` 8 · `webhook_outbox` 13 · `beta_signups` 10 · `reseller_serials` 14 · `reseller_settlements` 16 · `reseller_settlement_lines` 8 · `tenant_devices` 18 (이상 `00`) · `tenant_update_history` 10 · `tenant_update_state` 9 (`20`) · `bo_cs_ticket_logs` 6 · `bo_cs_replies` 10 · `bo_cs_reject_logs` 4 (`40`) · `bo_kb_docs` 12 · `bo_kb_doc_logs` 7 · `bo_ai_export_consents` 5 (`41`) · `bo_cs_outbound` 13 · `bo_cs_retention_policy` 4 (`45`) · `bo_email_send_history` 9 (`46`).

덧붙임:
- **칸을 더하지 않는 뒤 파일** — `43` 은 `promotions_legacy` · `promotion_usages` 를, `90` 은 `bo_permissions` 를 `IF NOT EXISTS` 로 다시 정의한다(칸 목록 차이 0). `44` 의 `pricing_plans` 세 칸(`price_display` · `max_pc_devices` · `max_mobile_devices`)은 `00` 의 첫 정의에 이미 들어 있어 새 설치에서는 더해지는 칸이 0 이다(`00_backoffice_core.sql:409` 주석이 그렇게 적는다).
- 🔴 **조사 지시에 적힌 값과 다르다** — 지시는 「`tenants` 첫 파일 34칸 · 접으면 36칸」이라 했으나 이 저장소 `installer/backoffice` 에서 센 값은 **30칸 · 35칸**이다. 34 · 36 이 어느 원천(예: `db/migrations/20260604_backoffice_db_split.sql` · `src/HitPan.API/Migrations/SQL/DB-39_backoffice_schema.sql` · `DB-60_backoffice_v1.sql` · 운영 DB 실물)에서 나온 값인지는 대조하지 않았다(§4).
- 코드 안에서 표를 만들거나 고치는 문장은 `_schema_migrations` 하나뿐이다(`SchemaMigrator.cs:86` · `git grep -n -i -E "ALTER TABLE|CREATE TABLE" -- src/HitPan.Backoffice.API src/HitPan.Backoffice` 주석 제외 1건). CS 표 준비 단추(REQ-B-081)가 실행하는 문장의 출처는 열어 보지 않았다(§4).

### 2-1 고객사(테넌트) 식별 · 유래 칸

| 표 | 칸 | 무엇 | 누가 쓰나(파일:줄) | 누가 읽나 | 비고 |
|---|---|---|---|---|---|
| `tenants` | `tenant_id` · `tenant_code` | 본사가 붙인 식별값 | `Controllers/LandingSignupController.cs:288` | 거의 모든 컨트롤러 | 코드 = `T-` + 순번 |
| `tenants` | `company_name` | 회사명(평문) | 같은 곳 `:288` | 목록 · 상세 · 설치 응답 · CS · 정산 줄 | 가입서 · 결제와의 연결 열쇠로도 쓰인다(`TenantsAdminController.cs:146` · `DeviceRegistrationController.cs:68` · `ResellerSettlementCalculator.cs:75`) |
| `tenants` | `tel` | 전화(평문) | 같은 곳 `:288` | 목록 · 상세 · 설치 응답(`InstallerBootstrapController.cs:105`) | — |
| `tenants` | `email` | 메일 | **쓰는 코드 0** | 읽는 코드 0 | 칸만 있다(메일은 `landing_signups.email` 에서 읽는다) |
| `tenants` | `owner_email` | 대표 메일 | `LandingSignupController.cs:312` | 읽는 코드 0 | 가입 때 적은 메일 |
| `tenants` | `owner_account_id` · `owner_collected_at` · `owner_collect_path` | 대표(부모계정) 아이디 · 받은 시각 · 받은 길 | `Controllers/TelemetryController.cs:270` | `CsInboundController.cs:451`(쪽지 인증) · `Services/TenantInstallStateReader.cs:35`(설치 유무) | ERP 첫 보고로 받는다 |
| `tenants` | `domain_alias` | 고객이 고른 도메인 별칭 | `LandingSignupController.cs:288` | 승인 · 설치 · 삭제 · 별칭 중복 확인 | `{별칭}.hitpan.kr` |
| `tenants` | `license_key_hash` | 시리얼 **해시** | `SignupsAdminController.cs:202`(발급) · `:352`(재발급 덮어씀) · `LandingSignupController.cs:390`(비활성 입구) | 설치 · claim · 기기 · 판 보고 · CS 인증 · 상세(앞 12자 `TenantsAdminController.cs:112`) | **평문 칸 없음**. 옛 해시 이력 없음 |
| `tenants` | `serial_verified` · `serial_verified_at` · `serial_verified_fingerprint` | 브라우저 검증 통과 여부 · 시각 · 그때의 **PC 지문 해시** | `Controllers/SerialVerifyController.cs:125` | 읽는 코드 0(`serial_verified` 만 `:86` 에서 SELECT) | 🔴 쓰는 입구의 호출자가 0(REQ-B-042) ⇒ **지금은 안 채워진다** |
| `tenants` | `status` · `is_locked_from_landing` · `trial_ends_at` · `bootstrap_at` | 상태 · 잠금 · 체험 끝 · 설치 시각 | `status`: 가입 `:288` · 승인 `SignupsAdminController.cs:202` · 정지/활성 `TenantsAdminController.cs:176,202` / 나머지 셋: **쓰는 코드 0** | 목록 · 상세 · 웹훅 · claim | `bootstrap_at` 은 읽기만 있다(`TenantsAdminController.cs:68,104`) — 설치 부트스트랩이 이 칸을 **안 쓴다**. `is_locked_from_landing` 도 읽기만 있다(`TenantsAdminController.cs:70,107` → 화면 `AdminTenantsV2.razor:288` · `AdminTenantDetailV2.razor:360`) — 백오피스 쪽에서 이 칸에 쓰는 코드 0곳(`git grep -n "is_locked_from_landing" -- . ':!docs' ':!*.md'` 의 백오피스 적중 = 읽기 2줄 + 주석 1줄 `Services/TenantInstallStateReader.cs:10` 「쓰는 코드가 0곳」 + 시험 1줄). ERP 쪽 같은 이름 칸(`local_company`)은 다른 DB 의 다른 표다 |
| `tenants` | `reseller_id` · `reseller_tier` | 대리점 귀속 | 가입 때 NULL · 0 고정(`LandingSignupController.cs:288-292`) · **바꾸는 코드 0** | 대리점 포털 · 정산 · 웹훅 · claim · CS(`CsInboundController.cs:120`) | REQ-B-033 |
| `tenants` | `max_users` · `extra_accounts` · `extra_device_slots` · `subscription_tier` | 계정 수 · 추가 계정 · 추가 기기 슬롯 · 등급 | **쓰는 코드 0**(스키마 기본값) | 웹훅 `Services/WebhookOutboundService.cs:66-78` · claim `LandingPublicController.cs:236` | REQ-B-033 |
| `tenants` | `ai_mode` · `ai_token_monthly_limit` · `ai_token_extra` · `anthropic_api_key_encrypted` · `anthropic_api_key_last4` · `anthropic_key_status` | 고객사 외부 연동 방식 · 한도 · 고객사 키(암호화) · 끝 4자 · 상태 | **쓰는 코드 0** | 웹훅 · claim · 상세(앞 셋) · `_last4` · `_status` 는 claim 만 | 칸만 있고 채우는 길이 없다(`anthropic_api_key_encrypted` 는 읽는 코드도 0) |
| `tenants` | `db_host` · `db_name` · `platform_id` | (옛 설계 칸) | 가입 때 빈 값 | 읽는 코드 0 | — |
| `landing_signups` | `signup_token` | 가입 접수 번호 | `LandingSignupController.cs:238` | 결제 · 프로모션 사용 · 상세 결제 이력 | — |
| `landing_signups` | `biz_no_hash` | **사업자번호 해시** | 같은 곳 | 중복 가입 확인(`:194,212`) · claim 대조(`LandingPublicController.cs:197`) | **평문 칸 없음**. 대표자명 칸도 없다(요청으로는 받는다 — REQ-B-015) |
| `landing_signups` | `company_name` · `email` · `phone` | 회사명 · 메일 · 전화(평문) | 같은 곳 | 신청 목록 · 승인 메일 · 설치 응답(메일) | — |
| `landing_signups` | `plan_type` · `desired_domain` · `reseller_code` | 고른 요금제 · 희망 도메인 · 대리점 코드 | 같은 곳 | 신청 목록 · 기기 한도(`DeviceRegistrationController.cs:69`) · 설치 응답 | `reseller_code` 를 `tenants.reseller_id` 로 옮기는 코드는 없다 |
| `landing_signups` | `agree_terms` · `agree_privacy` · `status` · `submitted_at` · `tenant_id` | 동의 여부(1 고정) · 상태 · 시각 · 고객사 연결 | 같은 곳 · 승인 `SignupsAdminController.cs:187` | 목록 · 승인 | 동의 **일시 · IP · 약관 판**을 남기는 칸은 이 표에 없다 |
| `beta_signups` | `company_name` · `contact_name` · `phone` · `email` · `employee_cnt` · `message` · `ip_address` | 베타 신청자 연락처 · 직원 수(글자) · 남긴 글 · **접속 IP** | `LandingPublicController.cs:107` | **읽는 코드 0** | REQ-B-016 |
| `tenant_payments` | `order_id` · `signup_token` · `payment_key` · `amount` · `method` · `status` · `approved_at` · `raw_status` | 결제 메타(주문 번호 · 결제 대행사 식별값 · 금액 · 수단 · 결과) | `TossPaymentsController.cs:127` | 상세(`TenantsAdminController.cs:144`) · 정산(`ResellerSettlementCalculator.cs:76`) · 삭제(`:266`) | 🔴 쓰는 입구의 호출자가 0(REQ-B-019). 카드 번호 칸은 없다 |
| `tenant_rewards` | `tenant_id` · 종류 · 값 · 사유 | 고객사 리워드 | `PromotionsAdminController.cs:219` | 같은 파일 `:196` · 삭제 | 입구 호출자 0(REQ-B-058) |
| `promotion_usages` | `tenant_id` · `signup_token` · `applied_amount` | 프로모션 사용 기록 | `PromotionController.cs:267`(`tenant_id` 는 안 넣음) | 같은 파일 `:210` | 입구 호출자 0(REQ-B-057) |
| `tenant_etax_settings` | `tenant_id` · 발행 방식 · 일괄 시각 등 | (옛 설계 표) | **쓰는 코드 0** | 삭제(`TenantsAdminController.cs:246`) 뿐 | 칸만 있다 |

### 2-2 시리얼 · PC 지문 · 기기 · 도메인 · 판 보고

| 표 | 칸 | 무엇 | 누가 쓰나(파일:줄) | 누가 읽나 | 비고 |
|---|---|---|---|---|---|
| `serial_verify_attempts` | `tenant_id` · `submitted_hash` · `client_fingerprint` · `client_ip` · `result` · `attempted_at` | **설치 · 검증 시도 기록** — 고객사 · 낸 시리얼의 해시 · **PC 지문 해시** · **접속 IP** · 결과 · 시각 | `Controllers/InstallerBootstrapController.cs:294`(성공 `installer-bootstrap`) · `:452`(실패 · 잠금) · `SerialVerifyController.cs:209` | `Services/TenantInstallStateReader.cs:39`(성공 기록 **존재 여부**만) · 삭제(`TenantsAdminController.cs:248`) | 🔴 **「어느 PC 에서 언제 설치를 통과했나」가 여기 쌓인다** — 설치 · 터널 복구 때마다 한 줄. 실패 줄은 `tenant_id` 가 빈다. 목록으로 보여 주는 화면 · API 는 0 |
| `serial_verify_locks` | `client_fingerprint` · `failed_count` · 시각들 · `is_locked` · `unlocked_by` · `unlock_reason` | PC 지문 해시별 실패 누적 · 잠금 | `InstallerBootstrapController.cs:286,421` · `SerialVerifyController.cs:134,180,325` | 같은 두 파일 · 본사 목록 `SerialVerifyController.cs:302` | 지문 하나에 한 줄 |
| `tenant_devices` | `tenant_id` · `device_type` · `device_name` · `fingerprint`(해시) · `device_token_hash` · `ip_address` · `user_agent` · `os_info` · `status` · `registered_at` · `last_seen_at` · `revoked_*` | 기기 등록부 | `Controllers/DeviceRegistrationController.cs:163`(등록) · `:234`(마지막 접속) · `:377`(회수) | 같은 파일 `:100,131,136,221,342` · 삭제 | 🔴 등록 입구의 유일한 호출부가 도달하지 않는다고 그 파일이 적는다(REQ-B-044) ⇒ **지금 넣는 길이 없다**. `user_id` · `approved_by` · `approved_at` 은 쓰는 코드 0 |
| `tenant_domains` | `tenant_id` · `domain` · `cf_zone_id` · `cf_record_id` · `cf_tunnel_id` · `status` · `issued_at` · `last_error` | 도메인 발급 이력 | `Controllers/TenantDomainController.cs:108,120,178` | 같은 파일 `:58,94,167` · 삭제 `SignupsAdminController.cs:522` | 🔴 본사 화면에서 **손으로 발급한 것만** 남는다. 승인 · 설치 때 자동 발급분은 이 표에 없다(REQ-B-050) |
| `tenant_update_history` | `tenant_id` · `tenant_id_hash` · `from_version` · `to_version` · `channel` · `result` · `failure_reason`(500자) · `occurred_at` · `received_at` | **업데이트 이력**(한 번에 한 줄) | `Controllers/TelemetryController.cs:142` | 같은 파일 `:124`(60초 중복 판정)뿐 | 실패 사유는 자유글 — 금지 낱말 12개가 들어 있으면 거부(`:310-316`) |
| `tenant_update_state` | `tenant_id_hash` · `tenant_id` · `current_version` · `last_result` · `last_channel` · `last_reported_at` · `cs_note` | **고객사별 현재 판**(한 고객사 한 줄) | 같은 파일 `:164` | `TenantInstallStateReader.cs:37`(**존재 여부**만) | `current_version` · `cs_note` 를 읽는 코드 0 |
| `reseller_serials` | `serial_code` · `serial_hash` · `reseller_id` · `subscription_tier` · `max_users` · `valid_until` · `status` · `claimed_tenant_id` · `claimed_at` | 대리점용 시리얼 | `Controllers/ResellerSerialController.cs:108,158` | 같은 파일 `:64` | `serial_code` 칸에 무엇이 들어가는지(평문인지 가린 값인지)는 열어 보지 않았다(§4). `claimed_*` 는 쓰는 코드 0 |
| `webhook_outbox` | `tenant_id` · `target_url` · `payload_json` · `signature` · `nonce` · `status` | ERP 로 보낸 구독 알림 사본 | `Services/WebhookOutboundService.cs:146` · `WebhookDispatcher.cs:112,136,147` | `WebhookDispatcher.cs:81` · `WebhookAdminController.cs:52` | 본문 = 구독 칸 14개(업무 자료 아님) |

### 2-3 CS

| 표 | 칸 | 무엇 | 누가 쓰나(파일:줄) | 누가 읽나 | 비고 |
|---|---|---|---|---|---|
| `bo_cs_tickets` | `tenant_id` · `reseller_id` · `client_ticket_uid` · `received_channel` · `category` · `sub_tag` · `shape_tag` · **`body`(2000자 자유글)** · `screen_code` · `erp_version` · `auto_class` | 문의 쪽지 | `Controllers/CsInboundController.cs:115`(ERP 쪽지) · `CsAdminController.cs:640`(전화 수기 접수) | `CsAdminController.cs:143~263` · `KbController.cs:136` | 🔴 **본문은 고객이 적은 자유글 그대로 본사 DB 에 있다** — 검사기(`Security/BoForbiddenFieldScanner.cs`)는 본문을 걸러 거부할 뿐 지우지 않는다. 검사 규칙의 범위는 열어 보지 않았다(§4) |
| `bo_cs_tickets` | `status` · `handler_type` · `handler_id` · `read_at` · `read_by` · `handled_via` · `promised_at` · `completed_at` | 처리 상태 · 담당 · 읽은 시각 · 처리 경로 · 약속 시각 | `CsAdminController.cs:298,388,411,510,539,564,587` | 같은 파일 | — |
| `bo_cs_tickets` | `rating` · `rated_at` · **`rating_comment`(500자 자유글)** | 상담 평가 | `CsInboundController.cs:395` | `CsAdminController.cs:256` | — |
| `bo_cs_tickets` | `purged_at` · `purged_by` · `purge_reason` | 파기 기록 | `CsAdminController.cs:1014` | 같은 파일 | 파기 = 본문을 비운다(`:1015`) |
| `bo_cs_replies` | `ticket_id` · `tenant_id` · `client_ticket_uid` · **`body`(4000자)** · `replied_by_kind` · `approved_by` · `delivered_at` | 본사가 쓴 답변 | `CsAdminController.cs:328` · 전달 시각 `CsInboundController.cs:169` · 파기 `CsAdminController.cs:1037` | `CsAdminController.cs:207,281` · `CsInboundController.cs:160` | — |
| `bo_cs_ticket_logs` | `ticket_id` · 앞뒤 상태 · `actor_id` · 시각 | 처리 이력 | `CsAdminController.cs:398,417,514,540,565,588` | 같은 파일 `:292` | — |
| `bo_cs_reject_logs` | `tenant_code` · `rule_code` · 시각 | 수신 거부 기록(본문 없음) | `CsInboundController.cs:490` | 같은 파일 `:441`(인증 실패 누적) | — |
| `bo_cs_outbound` | `tenant_id` · `purpose` · `title` · `body` · `created_by` · `delivered_at` · `canceled_*` · `purged_*` | 본사가 먼저 보낸 공지 | `CsAdminController.cs:777,804,877,1081` · `CsInboundController.cs:332` | `CsAdminController.cs:850,958` · `CsInboundController.cs:211,243` | 본사가 쓴 글 |
| `bo_cs_retention_policy` | `retain_days` | 보관 기간 | `CsAdminController.cs:922` | 같은 파일 `:900,943` | 한 줄 |
| `bo_kb_docs` · `bo_kb_doc_logs` | 제목 · 본문 · 판 · 상태 · `source_ticket_id` | 지식 문서 | `KbController.cs:199,252,337` | 같은 파일 | 쪽지에서 승격할 때 **쪽지 본문 인용이 문서 초안으로 들어간다**(`:123-160` · 틀 `:300` 부근) |
| `bo_ai_export_consents` | `tenant_id` · `granted_by` · `granted_at` · `legal_ref` | 외부 반출 동의 | **쓰는 코드 0**(시험만) | `Security/BoExternalAiGate.cs:58` | REQ-B-083 |

### 2-4 대리점 · 본사 계정 · 메일 · 감사

| 표 | 칸 | 무엇 | 누가 쓰나(파일:줄) | 누가 읽나 | 비고 |
|---|---|---|---|---|---|
| `reseller_applications` | `company_name` · `representative_name` · `contact_name` · `contact_email` · `contact_phone` · **`business_no`(평문)** · `region` · `sales_channel` · `expected_customers` · `motivation` | 대리점 신청서 | `Controllers/ResellerApplicationController.cs:74` | `ResellerApplicationsAdminController.cs:67,113,148,261` | 고객사가 아니라 **대리점(협력업체)** 정보. `sales_channel` 칸에 담당자 직책이, `expected_customers` 칸에 영업 연수가 들어간다(`:91-93`) |
| `resellers` | `reseller_name` · **`biz_no`(평문)** · **`ceo_name`** · `tel` · `contact_person` · `contact_phone` · `contact_email` | 대리점 마스터 | `ResellerApplicationsAdminController.cs:165` | `ResellersAdminController.cs:67,107` · 정산 · 시리얼 · 로그인 | `address` 는 NULL 로 넣는다. `bank_name` · `bank_account` · `account_holder` 는 **쓰는 코드 0**(상세가 `bank_name` · `account_holder` 를 읽기만 함) |
| `reseller_accounts` | `email` · `password_hash` · `account_name` · `phone` · `role` | 대리점 로그인 계정 | `ResellerApplicationsAdminController.cs:192` | `BackofficeAuthController.cs:99` · `Services/BoLiveAccountReader.cs:96` | `last_login_at` 쓰는 코드는 확인 안 함 |
| `reseller_settlements` · `reseller_settlement_lines` | 월 · 금액 · 수수료 / **줄마다 `tenant_id` · `tenant_code` · `company_name` · 결제 금액** | 정산 | `Services/ResellerSettlementCalculator.cs:91,107` · 상태 `ResellerSettlementController.cs:163,192` | 본사 정산 화면 · 대리점 포털 | 줄에 고객사 회사명 사본이 남는다 |
| `platform_admins` · `bo_users` · `bo_user_mfa` · `bo_permissions` · `bo_approval_queue` | 본사 직원 계정 · MFA · 권한 · 결재 큐 | 본사 내부 | §1 A 절 | §1 A 절 | 고객 유래 아님. `bo_approval_queue.payload_json` 에 새 계정 요청 내용이 담긴다 |
| `bo_audit_log` | `actor_*` · `action` · `target_type` · `target_id` · `detail_json` · `ip_address` | 본사 직원 행위 기록 | `Services/BoAuditService.cs:42` · `CsAdminController.cs:1044,1098` · `SignupsAdminController.cs:573` | **읽는 코드 0** | 가입 삭제 때 `detail_json` 에 지운 가입서의 스냅샷이 들어간다(`SignupsAdminController.cs:455-470` SELECT → `:573`) — 스냅샷에 어떤 칸이 담기는지 끝까지는 안 열었다(§4) |
| `bo_email_send_history` | `to_email` · `subject` · `result` · `reason_code` · `reason` · `sent_at` · `caller` · `has_attachment` | 메일 발송 이력 | `Services/EmailSender.cs:161` | **읽는 코드 0** | 받는 주소 = 고객 · 대리점 메일. 본문 없음 |
| `platforms` · `promotions` · `promotions_legacy` · `pricing_plans` · `pricing_history` | 본사 기준 자료 | §1 D 절 | §1 D 절 | 고객 유래 아님. `platforms` 는 쓰는 코드 · 읽는 코드 모두 0 |

### 2-5 한눈에 — 오더가 물은 항목별 「본사 표에 있나」

| 항목 | 표에 있나 | 어디 | 지금 채워지는 길 |
|---|---|---|---|
| 테넌트(고객사) | 있다 | `tenants` | 가입 접수 |
| 사업자번호 | **해시만** | `landing_signups.biz_no_hash` | 가입 접수. (대리점 분은 평문 — `resellers.biz_no` · `reseller_applications.business_no`) |
| 대표자명 | **없다**(고객사) | — | 요청으로는 받으나 저장 안 함. (대리점 분은 있다 — `resellers.ceo_name`) |
| 연락처(전화 · 메일) | 있다 | `tenants.tel` · `owner_email` · `landing_signups.email` · `phone` · `beta_signups` | 가입 접수 · 베타 신청 |
| 대표 아이디 | 있다 | `tenants.owner_account_id` | ERP 첫 보고 |
| 시리얼 | **해시만** | `tenants.license_key_hash` | 승인 · 재발급(덮어씀 · 이력 없음) |
| PC 지문 | **해시로 있다** | `serial_verify_attempts.client_fingerprint` · `serial_verify_locks` (+ `tenants.serial_verified_fingerprint` · `tenant_devices.fingerprint`) | 🟢 설치 · 터널 복구 때마다 시도 기록 / 🔴 뒤 두 칸은 지금 채우는 길 없음 |
| 접속 IP | 있다 | `serial_verify_attempts.client_ip` · `beta_signups.ip_address` · `tenant_devices.ip_address` · `bo_audit_log.ip_address`(본사 직원) | 설치 시도 · 베타 신청 |
| 도메인 | 있다 | `tenants.domain_alias` · `tenant_domains` | 가입 접수 / 수동 발급분만 이력 |
| 기기 | 표는 있다 | `tenant_devices` | 🔴 지금 넣는 길 없음 |
| 직원 수 · 직원 정보 | **없다** | (`beta_signups.employee_cnt` 글자 한 칸 · `tenants.max_users` 기본값뿐) | Pull 코드 0 |
| 계정 수(과금) | 칸만 | `tenants.max_users` · `extra_accounts` | 쓰는 코드 0 |
| 업데이트 이력 | 있다 | `tenant_update_history` · `tenant_update_state` | 워치독 판 보고 |
| 오류 로그 | **전용 표 없다** | (업데이트 실패 사유 한 칸 `failure_reason` · 도메인 `last_error`) | 판 보고의 실패 사유뿐 |
| CS 본문 | 있다(자유글) | `bo_cs_tickets.body` · `rating_comment` · `bo_cs_replies.body` | ERP 쪽지 · 전화 수기 접수 |
| 결제 | 표는 있다(메타) | `tenant_payments` | 🔴 쓰는 입구 호출자 0 |
| 업무 자료(전표 · 재고 · 원장 · 거래처) | **표 없다** | — | 표 이름 41개에 해당 없음. 자유글 칸(CS 본문 · 평가 의견 · 베타 남긴 글 · 업데이트 실패 사유)으로 사람이 적어 넣는 것은 구조상 열려 있다 |

### 2-6 자료가 오가는 방향 — 누가 먼저 거나 (이어 쓴 조사 · 2026-12-01)

「Pull」이라는 낱말이 문서마다 다른 뜻으로 쓰여 방향만 따로 적는다. 연결을 **먼저 거는 쪽**이 기준이다.

| 방향(먼저 거는 쪽 → 받는 쪽) | 무엇 | 백오피스 쪽 자리 | 행 |
|---|---|---|---|
| ERP 설치기 → 백오피스 | 설치 시도(시리얼 대조 · 지문 해시 · IP) | `InstallerBootstrapController.cs:69` → `serial_verify_attempts` INSERT `:294`,`:452` | REQ-B-037 · 038 |
| 워치독 → 백오피스 | 터널 복구 재호출 | 같은 파일 `:47` | REQ-B-039 |
| 워치독 → 백오피스 | 업데이트 결과(판 · 성공/실패 · 사유) | `TelemetryController.cs:65` → `tenant_update_history` `:142` · `tenant_update_state` `:164` | REQ-B-045 |
| ERP → 백오피스 | 대표 아이디 첫 보고 | 같은 파일 `:209` → `tenants` UPDATE `:270` | REQ-B-046 |
| ERP → 백오피스 | 문의 쪽지 · 상담 평가 · 공지 수신 확인 | `CsInboundController.cs:54` · `:359` · `:297` | REQ-B-072 · 075 · 074 |
| ERP → 백오피스(**당겨 감**) | 본사 답변 · 공지 — **저장소 안에서 「Pull」이라 이름 붙은 유일한 입구** | `CsInboundController.cs:143-146`(`replies/pull`) | REQ-B-073 |
| ERP → 백오피스 | 기기 등록 · 확인 | `DeviceRegistrationController.cs:163` — 호출부가 도달하지 않음 | REQ-B-044 |
| 백오피스 → ERP | 구독 상태 알림(웹훅) | `Services/WebhookDispatcher.cs:98` | REQ-B-031 |
| 백오피스 → ERP(**당겨 옴**) | 직원 · 기기 | **없음** — 백오피스가 ERP 를 부르는 코드는 웹훅 발송 하나뿐 | REQ-B-034 |

- 백오피스 서버가 밖으로 거는 호출 전수(`git grep -n -E "HttpClient|GetAsync\(|PostAsync\(|PostAsJsonAsync\(|GetFromJsonAsync" -- src/HitPan.Backoffice.API` · 주석 제외): 사업자 상태 조회(`BizNoVerifyController` · `LandingSignupController.cs:97`) · 결제 승인(`TossPaymentsController.cs:100`) · 도메인 · 터널(`CloudflareDomainService.cs:95~333` · `TenantsAdminController.cs:326`) · 판 목록 조회(`SignupsAdminController.cs:47`) · ERP 웹훅(`WebhookDispatcher.cs:98`). **ERP 의 직원 · 기기 · 설치 이력을 가지러 가는 호출은 0.**
- ⇒ 본사 표에 있는 설치 시도 · 판 보고 · 대표 아이디 · 쪽지는 전부 **고객 PC 쪽이 먼저 걸어 밀어 넣은 것(Push)** 이다. 「당겨 가는」 흐름은 ERP 가 본사의 답변 · 공지를 가져가는 한 종류뿐이고, 그 방향은 본사 → 고객이다.

## §3 기존 문서와 어긋난 것

### 3-1 문서가 「있다 · 받는다」고 적었는데 코드에 없는 것

| # | 문서 | 문서가 적은 것 | 코드 사실 |
|---|---|---|---|
| D-1 | `PRD_BACKOFFICE.md` 「백오피스 → ERP (Pull, 5분 주기)」 · 「Pull 동기화 스케줄러」 · `CLAUDE.md` 3시스템 요약 「직원·기기 = ERP 로컬 → 백오피스 Pull (5분)」 | 5분마다 직원 · 기기를 당겨 백오피스 DB 에 넣는다 | 백오피스 쪽 스케줄러 · 호출 · 받는 표 0(REQ-B-034). ERP 쪽 문만 있다 |
| D-2 | `20261020_K0-7_본사가받아가는것…초안.md` §2① | 본사가 받는 것 = 「직원 정보 — 이름, 사내 메일, 직급, 재직 여부, 사원 번호」 · 「기기 정보 — 기기 이름, 기기 번호, 등록일」 | 직원 정보를 담는 표가 백오피스 스키마에 없다. 기기 표는 있으나 넣는 길이 지금 없다(REQ-B-044). ⇒ 이 두 줄은 「받을 수 있게 ERP 가 문을 열어 둔 것」이지 「본사가 갖고 있는 것」이 아니다 |
| D-3 | 같은 문서 §2② | 「히트판이 켜져 있는지 · 끊겼다가 저절로 돌아왔는지」를 받는다 | 받는 라우트 0(REQ-B-047). 워치독은 보내지만 본사에는 받는 문이 없다 |
| D-4 | 같은 문서 §2② · `50_본사행경로` E-02 · E-09 | 「설치하신 컴퓨터의 이름과 윈도우 로그인 이름」을 받는다 | 본사 표에 컴퓨터 이름 칸이 없다. 설치 요청의 컴퓨터 이름 칸(`Hostname`)은 DTO 에만 있고 저장하지 않는다(`InstallerBootstrapController.cs:494-502`). 저장되는 것은 지문 값의 **해시**다. 지문 값을 무엇으로 만드는지는 설치기 쪽이라 이 갈래에서 안 열었다 |
| D-5 | 같은 문서 §2④ · `50_본사행경로` E-12 | 결제 내역을 받는다 | 표와 입구는 있으나 부르는 곳이 0(REQ-B-019). 결제 확인 입구는 비활성(REQ-B-020) |
| D-6 | `50_본사행경로` E-11 | 본인 확인(전화/메일 인증)을 받는다 | 고정 응답뿐(REQ-B-017) |
| D-7 | `PRD_BACKOFFICE.md` 페이지 목록 | `/backoffice/dashboard` · `tenants/{id}/employees` · `devices` · `subscription` · `/backoffice/provisioning` · `resellers/{id}/sales` · `promotions` · `profits` · `/backoffice/settings` | 실제 주소 체계가 다르다(`/admin/*` · `/owner/*` · `/reseller/*`). 대시보드는 안내 틀 · 직원/기기/구독/프로비저닝/영업실적 화면은 없다(REQ-B-033~036 · 061 · 071) |
| D-8 | `PRD_BACKOFFICE.md` 「랜딩 → 백오피스 (Push)」 `POST /backoffice/api/tenants` · `/subscriptions` · 「프로비저닝 엔드포인트」 `/backoffice/api/provision*` | 그 주소들 | 그 주소는 없다. 같은 일을 `api/landing/signup`(REQ-B-015) · 승인(REQ-B-022) · 설치 부트스트랩(REQ-B-037)이 한다 |
| D-9 | `20261006_요구사항정의서` R-3 8단계 | 2 영업현황 · 6 변경(계정 추가·갱신·해지) · 7 실적 집계 · 5 대리점 1차 응대 | 2 · 7 = 코드 없음(REQ-B-071) · 6 = 쓰는 코드 0(REQ-B-033) · 5 대리점 CS 화면은 서버 라우트 0(REQ-B-068) |

### 3-2 코드에 있는데 문서(범위표 19행)에 없는 것 — 서버 입구는 살아 있고 부르는 곳이 없다

범위표 `15_범위표조각_백오피스.md` 의 분모는 사이드바 메뉴 19줄이다. 아래는 그 밖이다.

| 입구 | 행 | 인증 |
|---|---|---|
| `api/landing/serial/verify` | REQ-B-042 | 익명 |
| `api/landing/device/check` · `register` | REQ-B-044 | 익명(시리얼 대조) |
| `api/payments/toss/confirm` | REQ-B-019 | 익명 |
| `api/backoffice/promotions/redeem` | REQ-B-057 | 익명 |
| `api/landing/signup/otp/send` · `verify` | REQ-B-017 | 익명 |
| `api/landing/pricing/plans` | REQ-B-054 | 익명 |
| `api/landing/license/public-key` | REQ-B-041 | 익명 |
| `api/admin/serial-locks` · `api/admin/devices` | REQ-B-043 · 035 | 본사 |
| `api/admin/promotions-v2` · `api/admin/rewards` | REQ-B-058 | 본사 |
| `api/backoffice/webhook/outbox` | REQ-B-032 | 본사 |
| `api/backoffice/tenants/cleanup-orphan-dns` | REQ-B-030 | 본사 |
| `api/admin/pricing/plans/{id}/history` · `api/backoffice/promotions/{id}/usages` · `api/admin/kb/reference` · `api/backoffice/owner/mfa/verify` · `api/reseller-portal/summary` | REQ-B-052 · 056 · 082 · 008 · 067 | 본사 · 대리점 |

판정 근거 식(공통): `git grep -n -F "<주소 조각>" -- src installer scripts tests ':!src/HitPan.Backoffice.API/Controllers' ':!*.md'` — 확장자 거름 없음 · 주석 줄 제외. 「호출자 0」은 **이 저장소 안**에서의 0 이다(이미 나간 옛 설치본 · 저장소 밖 스크립트는 못 본다).

### 3-3 화면이 부르는데 서버에 없는 것

| 화면 | 부르는 주소 | 서버 |
|---|---|---|
| `Platform/AdminWatchdogMonitor.razor:139,141` | `api/admin/watchdog/summary` · `emergencies` | 라우트 0 |
| `Platform/IssueFourEyesDialog.razor:63` | `api/admin/issue/tenant` · `reseller` | 라우트 0 |
| `Reseller/ResellerDashboardPage.razor:96` · `ResellerTenantListPage.razor:101` · `ResellerCsListPage.razor:129,157` | `api/reseller/v2/sales` · `tenants` · `cs/tickets` | 라우트 0 |
| `Components/Common/StepUpDialog.razor:73` | `api/auth/verify-password` | 라우트 0 |
| 랜딩 `PaymentPage.razor:179` | `api/landing/confirm-payment` | 비활성(`[NonAction]`) |

근거 식: `grep -rn -F "<조각>" src/HitPan.Backoffice.API src/HitPan.API/Controllers src/HitPan.Landing`(bin · obj 제외) → 0건.

### 3-4 문서 안에서 서로 다르거나, 코드가 문서 설명과 다른 자리

| # | 자리 | 사실 |
|---|---|---|
| X-1 | 범위표 02-A14(MFA) 「로그인 강제 여부 미확인」 | 로그인 컨트롤러는 MFA 표 · 서비스를 참조하지 않는다(REQ-B-008). 등록만 된다 |
| X-2 | 범위표 02-A12 · A13(운영 계정 · 결재함) | 결재로 만든 `bo_users` 계정을 로그인 SQL 이 읽지 않는다(REQ-B-006) |
| X-3 | 범위표 02-A3(대리점 시리얼) 「발급 시리얼이 랜딩 검증에서 읽히는지 고리 미추적」 | 가입 · 설치 · claim · 브라우저 검증 어느 길도 `reseller_serials` 를 읽지 않는다(REQ-B-065) |
| X-4 | 범위표 02-A17(도메인) | 발급 이력 표는 수동 발급분만 담는다. 승인 · 설치 때의 자동 발급은 이력에 없다(REQ-B-050) |
| X-5 | 사이드바 주석 `BackofficeSidebar.razor:76-84` ↔ 정책 주석 `Auth/BackofficePolicies.cs:48-54` | 「설정 OWNER 묶음은 아무에게도 안 보인다」(10/8) 와 「통과 불가여서 고쳤다」(10/18 뒤)가 같이 남아 있다. 사이드바 **노출** 조건 줄(`:135`)이 지금 참이 되는지는 못 쟀다 |
| X-6 | 웹훅 받는 주소 | `{tenant_code}.hitpan.kr`(`WebhookOutboundService.cs:94`) — 설치 때 내주는 주소는 `{domain_alias}.hitpan.kr` 이 먼저다(`InstallerBootstrapController.cs:199-203`). 두 값이 다른 고객사에서 어디로 가는지는 안 쟀다 |
| X-7 | 🔴 직전 PM 기록 「본사는 발급 이력을 아직 안 갖는다」 | 갖는 것 = 시리얼 **현재 해시 한 칸**(`tenants.license_key_hash`) · 설치 통과/실패 **시도 기록**(`serial_verify_attempts` — 지문 해시 · IP · 시각) · 도메인 별칭 · 수동 발급 도메인 이력 · 업데이트 이력. **안 갖는 것** = 시리얼 재발급 이력(옛 해시 · 횟수 · 사유) · 자동 발급 도메인/터널 이력 · 지금 살아 있는 기기 목록 |
| X-8 | 고객사 화면의 「잠금」 표시(`AdminTenantsV2.razor:288` · `AdminTenantDetailV2.razor:360` 의 `IsLocked`) | 서버가 `tenants.is_locked_from_landing` 을 읽어 내려주지만(`TenantsAdminController.cs:70,107`) 그 칸에 쓰는 코드가 0곳이라 값은 스키마 기본값 0 에서 바뀌지 않는다. 화면이 이 값을 어디에 그리는지는 안 열었다 |
| X-9 | `PRD_BACKOFFICE.md` · `CLAUDE.md` 3시스템 요약의 「Pull」 | 문서의 Pull = 백오피스가 ERP 에서 직원 · 기기를 당겨 오는 것. 코드에서 Pull 이라 이름 붙은 것은 ERP 가 본사 답변을 당겨 가는 입구 하나(`CsInboundController.cs:143-146`)뿐이고 방향이 반대다(§2-6) |
| X-10 | 이 대장의 앞 판이 적은 라우트 수 139 | 다시 세면 125(§5). 앞 판의 식에는 `Patch` 가 빠져 있었으나 `Patch` 를 넣어 센 값이 125 이므로 차이의 원인은 확인하지 못했다 |

## §4 못 본 것

- **(이어 쓴 조사)** 조사 지시의 「`tenants` 34칸 → 36칸」이 어느 원천의 값인지 — 이 대장은 `installer/backoffice` 만 접었다(30 → 35 · §2-0). `db/migrations/20260604_backoffice_db_split.sql` · `20260604_backoffice_webhook_outbox.sql` · `src/HitPan.API/Migrations/SQL/DB-39_backoffice_schema.sql` · `DB-60_backoffice_v1.sql` 과 운영 DB 실물은 대조하지 않았다.
- **(이어 쓴 조사)** 앞 조사자가 적은 §1 88행 · §2-1~2-5 · §3-1~3-4 의 파일:줄은 **다시 열어 보지 않았다**(지시대로). 다시 확인한 것은 REQ-B-015 대표자명 · `is_locked_from_landing` · Pull 방향 · 표별 칸 수 · 컨트롤러 31개 대조 · 라우트 수뿐이다. 기준판도 앞 판은 `a7f735b5`, 이어 쓴 부분은 `9a696dd7` 이다(두 판 사이 `src/HitPan.Backoffice.API` · `src/HitPan.Backoffice` · `installer/backoffice` 차이 = 0 — `git diff --stat a7f735b5 9a696dd7 -- <세 경로>` 빈 출력).
- **(이어 쓴 조사)** CS 표 준비 단추(REQ-B-081)가 실행하는 문장이 `installer/backoffice/45` 파일을 읽는 것인지 별도 문장인지.

- **동작 전부** — 실행 · DB 접속 · 운영 접속 0. 표가 운영(MySQL 8)에 실제로 있는지, 몇 행인지, 스키마 적용기가 켜져 있는지 모른다.
- **이 판이 origin/main 과 같은지** — HEAD 분리 상태(`a7f735b5`)에서 읽었다. 열린 PR 의 변경분은 반영 안 됨.
- **저장소 밖 호출자** — 이미 나간 옛 설치본 · 옛 워치독이 부르는 주소. §3-2 의 「호출자 0」은 저장소 안 한정이다.
- **PC 지문의 원재료** — 설치기 · 워치독이 지문 값을 무엇으로 만드는지(컴퓨터 이름 · 로그인 이름 포함 여부). 백오피스는 받은 값을 해시해 저장한다는 것까지만 봤다.
- **CS 본문 검사기의 규칙 범위**(`Security/BoForbiddenFieldScanner.cs`) · **지식 문서 승격 때 본문이 얼마나 옮겨지나**(`KbController.cs` 틀 함수).
- **`reseller_serials.serial_code` 에 들어가는 값**(평문 여부) · **가입 삭제 감사 로그 스냅샷에 담기는 칸** · **대리점 계약서 PDF 의 전달 · 보관 자리**.
- **컨트롤러 본문 끝까지 안 읽은 파일** — `CsAdminController`(1,365줄 중 SQL · 속성 줄 위주) · `KbController` · `PricingAdminController` · `CredentialsStatusController` · `OwnerMfaController` · `OwnerBoUsersController` · `ResellerSettlementController`. 이 행들의 🟢 는 「화면이 그 주소를 부르고, 그 메서드가 그 표에 쓴다」를 grep 으로 맞춘 것이다.
- **화면 쪽 낱장 대화상자의 동작 조건**(버튼이 어떤 권한에서 보이는지) · **사이드바 OWNER 묶음이 지금 보이는지**(X-5).
- **권한 키 ↔ 역할 실제 값** — 시드 32행의 허용 역할 목록 전문은 옮기지 않았다.
- **기능정의서 · DB명세서 · 아키텍처명세서(10/6 재설계 3종) · 메뉴구성 9대5대 설계서와의 행 단위 대조** — 요구사항정의서 R-3 과 PRD 만 대조했다. 직전 조사서 [`02_백오피스_조사서.md`](../../전수조사_20261027/02_백오피스_조사서.md)(10/27)와의 줄 단위 차이도 안 봤다.
- **시험 실행** — 시험 칸은 파일 이름만 확인했다. 그 시험이 필수 검사에 올라 있는지도 안 봤다.

## §5 컨트롤러 31개 → 기능 줄 대조표 (이어 쓴 조사 · 2026-12-01 · 기준판 `9a696dd7`)

분모 = `git ls-files src/HitPan.Backoffice.API/Controllers` **31개 파일**(클래스는 35개 — 한 파일에 클래스가 둘 이상인 것 3개). 라우트 수 = 파일별 `[Http…]` 속성 줄(`git grep -c -E "^\s*\[Http(Get|Post|Put|Delete|Patch)" -- src/HitPan.Backoffice.API/Controllers`). 행 = §1 의 임시번호. 🔴 **「행이 1개 이상 있다」까지 대조했다. 그 파일의 라우트 하나하나가 어느 행에 들어갔는지는 대조하지 않았다.**

| # | 컨트롤러 파일 | 라우트 | §1 행 | 빠짐 |
|---|---|---|---|---|
| 1 | `BackofficeAuthController` | 2 | 001 · 002 | 0 |
| 2 | `BizNoVerifyController` | 1 | 013 | 0 |
| 3 | `BoPermissionsController` | 2 | 005 | 0 |
| 4 | `CredentialsStatusController` | 3 | 009 | 0 |
| 5 | `CsAdminController` | 22 | 076 · 077 · 078 · 079 · 080 · 081 | 0 |
| 6 | `CsInboundController` | 4 | 072 · 073 · 074 · 075 | 0 |
| 7 | `DeviceRegistrationController`(클래스 2개) | 4 | 035 · 044 | 0 |
| 8 | `DomainAliasController` | 1 | 014 | 0 |
| 9 | `InstallerBootstrapController` | 1 | 037 · 038 · 039 | 0 |
| 10 | `KbController` | 7 | 082 | 0 |
| 11 | `LandingPublicController` | 6 | 016 · 017 · 040 · 041 · 053 | 0 |
| 12 | `LandingSignupController` | 2 | 015 · 020 | 0 |
| 13 | `OwnerApprovalController` | 3 | 007 | 0 |
| 14 | `OwnerBoUsersController` | 5 | 006 | 0 |
| 15 | `OwnerMfaController` | 4 | 008 | 0 |
| 16 | `PricingAdminController` | 6 | 051 · 052 | 0 |
| 17 | `PromotionController` | 5 | 055 · 056 · 057 | 0 |
| 18 | `PromotionsAdminController`(클래스 3개) | 6 | 054 · 058 | 0 |
| 19 | `ResellerApplicationController` | 1 | 062 · 086 | 0 |
| 20 | `ResellerApplicationsAdminController` | 4 | 063 | 0 |
| 21 | `ResellerPortalController` | 3 | 067 | 0 |
| 22 | `ResellerSerialController` | 3 | 065 | 0 |
| 23 | `ResellerSettlementController` | 5 | 066 | 0 |
| 24 | `ResellersAdminController` | 2 | 064 | 0 |
| 25 | `SerialVerifyController`(클래스 2개) | 3 | 042 · 043 | 0 |
| 26 | `SignupsAdminController` | 5 | 021 · 022 · 023 · 024 · 025 | 0 |
| 27 | `TelemetryController` | 2 | 045 · 046 | 0 |
| 28 | `TenantDomainController` | 3 | 050 | 0 |
| 29 | `TenantsAdminController` | 6 | 026 · 027 · 028 · 029 · 030 | 0 |
| 30 | `TossPaymentsController` | 2 | 018 · 019 | 0 |
| 31 | `WebhookAdminController` | 2 | 032 | 0 |
| | **합** | **125** | 컨트롤러에 대응하는 행 64개 | **0** |
| (밖) | 화면 쪽 `src/HitPan.Backoffice/Controllers/BackofficeAuthController` | — | 001 · 003 | — |

- **대조 방법**: 파일 31개 이름을 §1 끝 대조표의 이름 칸에 하나씩 찾아 0건인 것을 걸렀다 → 0건.
- **API 컨트롤러 31개에 대응하지 않는 행 24개**(88 − 64 · 위 표의 번호를 모아 1~88 에서 뺀 값): 003 · 004 · 010 · 011 · 012 · 031 · 033 · 034 · 036 · 047 · 048 · 049 · 059 · 060 · 061 · 068 · 069 · 070 · 071 · 083 · 084 · 085 · 087 · 088 — 화면 쪽 컨트롤러(003) · 화면만 있는 행 · 서버 내부 서비스(031 · 083 · 085) · 「없음」으로 적힌 행이다.
