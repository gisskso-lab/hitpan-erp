# A1 · ERP 설정·마스터·매입 기능 대장 (전수조사 갈래 A1)

> **상태**: 🟢 1차 작성 끝 + 이어쓰기 대조 끝 · 2026-12-01 · 줄번호 기준 커밋 `a7f735b5` · 이어쓰기 때 HEAD `9a696dd7` = `origin/main`(`git rev-parse` 두 값 같음) · 두 커밋 사이 `src`·`installer` 차이 0(`git diff --stat a7f735b5 9a696dd7 -- src installer` 빈 출력) ⇒ 줄번호 그대로 유효
> **성격**: 사실 대장(읽기 전용). 고침안·설계안 없음. 코드·기존 문서 수정 0 · DB 접속 0 · 앱 실행 0.
> **짝 문서**: 같은 폴더 `A2_ERP_판매현황재무그외_기능대장.md` (판매·현황·재무·그룹웨어 — 다른 갈래)
> **경로 줄임**: `C/` = `src/HitPan.API/Controllers/` · `S/` = `src/HitPan.Application/Services/` · `W/` = `src/HitPan.Web/` · `Tests/` = `src/HitPan.Tests/` · DDL = `installer/hitpan_db_clean.sql`

## §0 카드

| 칸 | 값 |
|---|---|
| 기능 수 | **77** (설정 24 · 마스터 28 · 매입 25) — 표의 `REQ-E-` 줄을 센 값 |
| 상태별 | 🟢 57 · 🟡 13 · ⬜ 5 · ❔ 2 — 표의 상태 칸을 센 값(앞 판 카드의 54·14·5·3 은 표와 안 맞았다) |
| 이어쓰기에서 한 일 | 빠진 줄 1개 더함(REQ-E-024 부서 관리) · 컨트롤러 68개와 설정·업체·상품·매입·재고 화면 폴더를 이 문서 글자와 대조(§4 14번) · 발견 1 의 줄번호 3곳 다시 열어 대조(글자 그대로 있음 · 발행기 등록 `src/HitPan.API/Program.cs:331`) |
| 🔴 한계 | **🟢 는 「화면 → API → 테이블이 코드 글자로 이어진다」는 뜻일 뿐, 「된다」가 아니다.** 이 조사는 한 번도 돌려 보지 않았다. |
| 발견 1 | **매입 확정 때 미지급(`partner_balance.total_purchase`)을 두 자리에서 더한다** — 트랜잭션 안 `S/PurchaseService.cs:445`(공급가) + 커밋 뒤 이벤트 `src/HitPan.Infrastructure/Events/SyncEventPublisher.cs:117-126`(공급가+부가세 · 넘기는 값 `PurchaseService.cs:476`). 코드 읽기뿐 · 실측 0 · `docs/` 에 이 함수 이름 0건. |
| 발견 2 | **발주서·매입 전표의 「수정」과 매입 「확정취소」는 서버 길이 없다.** `PurchaseController` 에 PUT 은 반품 하나 · 매입 취소 문 0. 그런데 삭제 거절 문구는 「확정취소 후 삭제하세요」라고 안내한다(`PurchaseService.cs:2007`). 서비스 주석도 같은 사실을 적었다(`:1962`). |
| 발견 3 | **권한 설정(`user_permissions`)을 보는 표식이 이 갈래 컨트롤러 11개에 0곳.** 전체 67곳은 결재·수금 등 다른 컨트롤러에 있다. 설정·마스터·매입 API 는 역할 정책(`PurchaseOnly` 등 · `src/HitPan.API/Program.cs:381-416`)만 본다. |
| 발견 4 | **초과입고 허용 · 마이너스재고 허용 값은 읽는 표(`workflow_settings`)에 쓰는 코드가 0** — 읽기 `PurchaseService.cs:232`·`:1324` · 사용환경 설정 화면은 `tenant_settings` 에 쓴다(그 화면도 지금 닫힘). |
| 발견 5 | **기존 개발 문서(01·02·05·16)가 낡았다** — 회사정보 표(`tenants` → 실제 `local_company`) · 발주 상태 낱말 · 없는 표(`adjust_history`) · 없는 API 주소(`/api/purchase-orders`) · 「업체원장 = 매입·매출·수금·지급 + 잔액」(실제 = 수불 합계) 등 §3-1 에 15건. |
| 시험 근거의 질 | 매입 확정을 **실제 DB 에 돌려** 원장 행을 세는 자동 시험은 못 찾았다. 있는 것은 ① 모의객체 시험(서비스 본체가 안 돈다) ② 소스 글자 읽기 게이트 ③ 저장 단계 DB 시험. |

## §1 기능 대장 표

- 상태: 🟢 화면+API+테이블이 코드상 이어짐 / 🟡 일부만 / ⬜ 문서·화면 문구엔 있는데 코드에 없음 / ❔ 판단 못 함
- 「기존 문서 대응」: 05 = `docs/개발/erp/05_기능정의서.md` 절 번호(01 요구사항정의서는 번호가 없고 §3 Stage 묶음뿐이라 Stage 로 적음) · 범위표 = `docs/검증/G0_범위동결_20261028/11·12` 조각 행 ID(12 조각은 번호만 21~40 으로 적혀 있어 `01a-21` 꼴로 이어 적음)
- 시험 근거 낱말: **모의** = 모의객체라 서비스 본체 안 돎 · **글자** = 소스 파일 글자를 읽는 게이트 · **DB** = DB 붙여 도는 시험(이 조사에서 돌려 보지 않음)

### 1-1 설정 (REQ-E-001 ~ 024)

| 임시번호 | 업무 기능 | 메뉴 경로 | 화면 | API (파일:줄) | 주 테이블 | 상태 | 시험 근거 | 기존 문서 대응 | 비고 |
|---|---|---|---|---|---|---|---|---|---|
| REQ-E-001 | 회사 정보 조회·수정 | 설정관리 > 회사 정보 `/company` | `W/Pages/Settings/UserInfoPage.razor` | `SettingsController.GetCompany` `C/SettingsController.cs:73` · `UpdateCompany` `:95` · (별도 `CompanyController` `C/CompanyController.cs:20`·`:38`) | `local_company` | 🟢 | 없음 | 01 Stage1 · 05 §1.1 · 01a-2 | 같은 화면이 `/settings/user-info` 주소도 받는다. 회사정보 API 가 두 벌(`api/settings/company` · `api/company`) |
| REQ-E-002 | 회사 직인·로고 이미지 올리기·상태·삭제 | 설정관리 > 양식(인쇄)정보 설정 | `W/Pages/Settings/PrintSettingsPage.razor` | `SettingsController` `:286` · `:344` · `:401` | 파일 저장소(`S/CompanyImageStore.cs`) | 🟢 | `Tests/Integrity/CompanyImageStoreGateTests.cs` | 05 §1.1(로고) · 01a-7 | |
| REQ-E-003 | 직원 계정 목록·등록·수정·폐기 | 설정관리 > 직원 계정 관리 `/users` | `W/Pages/Users.razor` | `UserController` `C/UserController.cs:23`·`:58`·`:105`·`:216` | `users` | 🟢 | `Tests/Integrity/AccountEmployeeLinkGuardTests.cs` · `EmployeeAccountLinkGateDbTests*.cs`(DB) · 대표 실측 통과 기록(1.3.53 — 범위표 01a-3 칸) | 01 Stage1 · 01a-3 | 05 에는 `/users` 절이 없다 |
| REQ-E-004 | 계정 일시정지·재개 | 〃 | 〃 | `UserController` `:148` · `:176` | `users` | 🟢 | 〃 | 01a-3 | 호출 `W/Services/UserService.cs:101`·`:116` |
| REQ-E-005 | 계정 비밀번호 초기화 | 〃 | 〃 | `UserController` `:241` | `users` | 🟢 | 없음(직접 재는 시험 못 찾음) | 01a-3 | |
| REQ-E-006 | 계정 엑셀 일괄 등록(양식 받기·올리기) | 〃 | 〃 | `UserController` `:264` · `:303` | `users` | 🟢 | 없음 | 01a-3 | |
| REQ-E-007 | 사원 ↔ 계정 연결(연결 가능 사원 조회 · 사원에게 계정 만들기) | 직원 계정 관리 · 사원관리 | `W/Pages/Users.razor` · `W/Pages/Settings/EmployeePage.AccountLink.cs` | `UserController` `:412` · `:424` | `users` · `employees` | 🟢 | `Tests/Integrity/EmployeeAccountLinkGateTests.cs` · `EmployeeAccountLinkSeal2GateTests.cs` · `EmployeeAccountLinkGateDbTests.Link.cs`(DB) | 01a-3 · 01a-11 | |
| REQ-E-008 | 계정 좌석(과금 슬롯) 조회 · 자식 계정 만들기·상태 변경 | 직원 계정 관리 | `W/Pages/Users.razor` | `UserController` `:136` · `:463` · `:493` · `:512` | `users`(좌석 표는 미확인) | ❔ | 미확인 | 01a-3 · 01a-5 | 호출 `W/Services/AccountSeatApi.cs:57-76` 까지만 봄. 과금 쪽은 다른 갈래와 겹침 |
| REQ-E-009 | 사용자별 권한 설정 조회·저장 | 설정관리 > 권한 설정 `/users/permissions` | `W/Pages/Settings/PermissionPage.razor` | `PermissionController` `C/PermissionController.cs:20`·`:32`·`:50` | `user_permissions` | 🟡 | `Tests/Integrity/PermissionEnforcementGuardTests.cs`(글자) · `MainPcLocalPermissionGateTests.cs` | 01 Stage1 · 05 §1.4 · 01a-4 | 저장·조회는 이어짐. **이 갈래 컨트롤러 11개에는 권한 표식 0곳**(§0 발견 3) — 저장한 권한이 설정·마스터·매입 API 에 걸리는 자리를 못 찾음 |
| REQ-E-010 | 옛 권한 화면 | 메뉴 없음 `/users/permissions-old` | `W/Pages/UserPermissions.razor` | `PermissionController`(같음) | `user_permissions` | 🟡 | 없음 | 문서 미등재 | 주소만 살아 있는 옛 화면 |
| REQ-E-011 | 사원 목록·등록·수정·삭제 | 그룹웨어 > 사원관리 `/employees` | `W/Pages/Settings/EmployeePage.razor` | `EmployeeController` `C/EmployeeController.cs:38`·`:128`·`:146`·`:159`·`:172` | `employees` | 🟢 | `Tests/Integrity/DeptPositionAutoCreateGuardTests.cs` · 대표 실측 통과 기록(1.3.53 — 01a-11 칸) | 01 Stage1 · 05 §1.3 · 01a-11 | 메뉴 자리는 「설정관리」가 아니라 「그룹웨어」(`W/Layout/Sidebar.razor:110`) |
| REQ-E-012 | 사원 퇴사 사전 점검·퇴사 처리 | 〃 | 〃 | `EmployeeController` `:189` · `:211` | `employees` · `users` · `user_sessions` · `approval_documents` | 🟢 | 미확인 | 01a-11 | HR 갈래와 겹침 |
| REQ-E-013 | 사원 연차 일수 수정 | 〃 | 〃 | `EmployeeController` `:233` | `employees` | 🟢 | 미확인 | — | HR 갈래와 겹침 |
| REQ-E-014 | 직급(직책) 목록·등록·수정·삭제 | 사이드 메뉴 없음 · 모바일 「더보기」 `W/Pages/More.razor:241` · `/settings/positions` | `W/Pages/Settings/PositionsPage.razor` | `PositionController` `C/PositionController.cs:25`·`:34`·`:43`·`:52` | `positions` | 🟡 | `Tests/Integrity/OwnerPositionGuardTests.cs` | 05 §1.5 | 사이드 메뉴에서 내림(주석 `Sidebar.razor:153-154`) · 주소는 유지 |
| REQ-E-015 | 접속기기 확인 | 설정관리 > 접속기기 확인 `/settings/devices` | `W/Pages/Settings/DeviceManagePage.razor` | `DeviceController` `C/DeviceController.cs:18` 이하(문 낱낱은 안 엶) · `api/access-status/*` | 미확인 | 🟢 | 대표 실측 통과 기록(1.3.52 — 01a-5 칸) | 05 §1.8 · 01a-5 | 05 는 「기기 등록 · 티어별 한도」로 적음(옛 이름·옛 과금 꼴) |
| REQ-E-016 | 자동 로그아웃(쿨타임) 설정 | 설정관리 > 자동 로그아웃 설정 `/settings/auto-logout` | `W/Pages/Settings/AutoLogoutSettingsPage.razor` | `SettingsController` `:221` · `:236` | `tenant_settings` | 🟢 | `Tests/Integrity/CooltimeSettingsPlaceGateTests.cs` · `CooltimeDbGateTests.SettingsPlace.cs`(DB) | 문서 미등재(01·02·05 에 없음) | |
| REQ-E-017 | 사용환경 설정(마이너스재고·단가·여신 등 여러 칸) | 설정관리 > 사용환경 설정 `/settings` | 주소는 `W/Pages/BetaClosedNoticePage.razor:1` 이 받음 · 원래 화면 `W/Pages/Settings.razor` 는 `@page` 없음 | `SettingsController.Get` `:28` · `Put` `:44` (서버 문은 살아 있음) | `tenant_settings` | 🟡 | 없음 | 01a-6 | 메뉴는 보이고 누르면 「닫힘 안내」 화면. 서버 저장 문은 그대로 |
| REQ-E-018 | 단가 검증 · 강제수정 비밀번호 확인 | 화면 없음 | — | `SettingsController` `:131` · `:153` | `force_edit_logs` | 🟡 | 없음 | 01a-6 딸린 줄 | 단가 검증은 화면 호출 0(grep `validate-unit-price` → `W/` 0건). 강제수정 확인은 `W/Services/SettingsService.cs:311` 한 곳 |
| REQ-E-019 | 인쇄 공통 설정 | 설정관리 > 양식(인쇄)정보 설정 `/print-settings` | `W/Pages/Settings/PrintSettingsPage.razor` | `SettingsController` `:182` · `:200` | `print_common_settings` | 🟢 | `Tests/Integrity/PrintWork3RecurrenceGateTests.cs` · `DocumentPrintPreviewGateTests.cs` | 01 Stage1 · 05 §1.10 · 01a-7 | 범위표에 대표 실측 「반려」 기록(10/26)이 있다. 그 뒤 고쳐졌는지는 이 조사에서 안 봄 |
| REQ-E-020 | 양식 템플릿 목록·등록·수정·삭제·기본값 넣기·미리보기 PDF·배경 올리기 | 설정관리 > 양식 템플릿 `/settings/form-templates` | `W/Pages/Settings/FormTemplatesPage.razor` | `FormTemplateController` `C/FormTemplateController.cs:24`·`:34`·`:45`·`:64`·`:92`·`:111`·`:122`·`:154`·`:204`·`:236` | `form_templates` | 🟢 | `Tests/Workflow/FormTemplateServiceTests.cs` · `Tests/Integrity/Form*GateTests.cs` 10여 개 · `FormYMigrationNoCoordsGateDbTests.cs`(DB) | 05 §1.11 · 01a-8 | |
| REQ-E-021 | 이메일(SMTP) 설정 | 설정관리 > 이메일(SMTP) 설정 `/settings/email` | `W/Pages/Settings/EmailSettingsPage.razor` | `EmailController` `C/EmailController.cs:13` 이하 | `email_settings` · `email_send_history` | 🟢 | `Tests/Integrity/ReturnEmailKeyGateTests.cs`(반품 메일 키만) | 05 §1.9 · 01a-9 | 비밀번호 칸 암호화 적용 여부는 안 봄(§4) |
| REQ-E-022 | 외부 도우미 연동 | 설정관리 > 도우미 연동 `/settings/ai-assistant` | `W/Pages/BetaClosedNoticePage.razor:2`(닫힘 안내) | (다른 갈래) | — | 🟡 | — | 01a-10 | 메뉴는 보이고 화면은 닫힘 안내 |
| REQ-E-023 | 본인 정보·비밀번호 변경(「사용자정보」) | `/settings/user-info` | `UserInfoPage.razor`(회사 정보 화면과 같은 파일) | 못 찾음 | — | ⬜ | — | 05 §1.2 · 02 §2.1 | 05 는 「이름·이메일·전화·비밀번호 변경」이라 적었으나 이 화면 파일에 「비밀번호」 글자 0건(grep `비밀번호\|password` -i). `change-password` 도 `C/AuthController.cs`·`C/UserController.cs`·`W/` 에서 0건 |
| REQ-E-024 | 부서 목록·등록·수정·삭제(쓰는 사원이 있으면 끄기) · 사원 등록 때 부서 자동 만들기 | 그룹웨어 > 부서 관리 `/hr/departments`(회사 관리자에게만 보임 `W/Layout/Sidebar.razor:156-158`) | `W/Pages/HR/HrDepartmentsPage.razor` · 호출 `W/Services/DepartmentService.cs:27`·`:43`·`:66`·`:93` | `DepartmentController` `C/DepartmentController.cs:35`·`:45`·`:64`·`:84` → `S/DepartmentService.cs:31`·`:68`(INSERT `:94`)·`:119`(UPDATE `:155`)·`:183`(끄기 `:204` · DELETE `:234`) · 자동 만들기 `S/EmployeeService.cs:344` | `departments` | 🟢 | `Tests/Integrity/GroupwareStage4GuardTests.cs`(글자) · `DeptPositionAutoCreateGuardTests.cs`(글자) | 05 §7.2 · 범위표 14 조각 01b-28 | 이어쓰기에서 더한 줄. 메뉴 자리는 그룹웨어라 A2 갈래와 겹칠 수 있으나 A2 문서에 「부서」 글자 0건(grep `부서\|departments`)이라 여기 적음. 사원관리(REQ-E-011)·직원 계정(REQ-E-003) 화면이 이 표를 읽는다(`api/employees/departments` · `W/Services/EmployeeService.cs:97`) |

### 1-2 마스터 (REQ-E-030 ~ 057)

| 임시번호 | 업무 기능 | 메뉴 경로 | 화면 | API (파일:줄) | 주 테이블 | 상태 | 시험 근거 | 기존 문서 대응 | 비고 |
|---|---|---|---|---|---|---|---|---|---|
| REQ-E-030 | 업체 목록·검색·쪽 나눠 보기·단건 조회 | 업체관리 > 업체 마스터 `/partners` | `W/Pages/Partners.razor` | `PartnerController` `C/PartnerController.cs:22`·`:40`·`:57`·`:71` | `partners` | 🟢 | 없음 | 01 Stage2 · 05 §2.1 · 01a-13 | |
| REQ-E-031 | 업체 등록·수정 | 〃 `/partners/new` · `/partners/{Id}` | `W/Pages/PartnerDetail.razor` | `PartnerController` `:90` · `:111` → `S/PartnerService.cs:394`·`:499` | `partners` | 🟢 | 없음 | 05 §2.1 · 01a-13 | |
| REQ-E-032 | 업체 삭제(지움 표시) | 〃 | `Partners.razor` · `PartnerDetail.razor` | `PartnerController` `:132` → `PartnerService.cs:583-599` | `partners`(is_deleted=1) | 🟢 | 없음 | 01a-13 | 지우기 전 잔액·진행 전표를 보는 줄 없음(583~599행이 UPDATE 하나) — 범위표 01a-13 적발과 지금 코드가 같다 |
| REQ-E-033 | 업체 목록 엑셀 내보내기 | 〃 | `Partners.razor`(`GridExportService`) | `C/GridExportController.cs`(줄 미확인) | — | 🟢 | `Tests/Integrity/GridExcelFormatGuardTests.cs` | 문서 미등재 | |
| REQ-E-034 | 업체 연락처(명함) 관리 | 없음 | 없음 | 없음 | `partner_contacts`(DDL 2706행 있음) | ⬜ | — | 05 §2.1 「연락처 (partner_contacts)」 | 쓰는 코드는 레거시 이관뿐(`S/MdbMigrationService.cs:6538`). 화면·API 0(grep `partner_contacts` → API·Application·Infrastructure 에서 이관 파일만) |
| REQ-E-035 | 업체×품목 특별단가 조회·저장·삭제 | 업체관리 > 업체 특별단가 `/partners/special-prices` | `W/Pages/Partners/SpecialPricePage.razor` | `PartnerController` `:251` · `:270` · `:322` → `PartnerService.cs:60`·`:97`·`:161` · 호출 `W/Services/SpecialPriceService.cs:23-54` | `partner_special_prices` | 🟢 | `Tests/Integrity/SpecialPriceEntryGateTests.cs`(글자) | 05 §2.3 · 01a-14 | 저장·삭제 정책 = `SalesManager` |
| REQ-E-036 | 업체 특별단가 — 「마스터용」 두 번째 문 | 화면 호출 못 찾음 | — | `PartnerController` `:146` · `:160` · `:174` → `PartnerService.cs:601`·`:631`·`:725` | `partner_special_prices` | 🟡 | 없음 | 문서 미등재 | grep `master-special-prices` → `W/` 0건. 같은 표에 쓰는 문이 두 벌 |
| REQ-E-037 | 전표 입력 때 단가 힌트(특별단가·최근 단가) | 전표 화면 안 | (판매·매입 전표 화면) | `PartnerController` `:301` → `PartnerService.cs:793` | `partner_special_prices` · `item_special_prices` · `purchase_receipt_items` · `sales_delivery_items` | 🟢 | `SpecialPriceEntryGateTests.cs`(글자) | 05 §2.3 「우선순위」 | |
| REQ-E-038 | 업체별 원장 | 업체관리 > 업체별 원장 `/partners/ledger` | `W/Pages/Partners/PartnerLedgerPage.razor` | `ReportController` `C/ReportController.cs:307`(`stock-ledger`) | `stock_ledger` | 🟡 | 없음 | 05 §2.2 · 01a-15 | 화면 칸 = 업체명·입고/출고 수량·잔량·입고/출고 금액(`PartnerLedgerPage.razor:51-56`). 05 가 말한 「매입·매출·수금·지급 내역 + 잔액(partner_balance)」은 이 화면에 없다 |
| REQ-E-039 | 업체 미수·미지급 잔액 · 연령 분석 조회 | (판매·재무 화면) | — | `PartnerController` `:189` · `:235` | `partner_balance` | ❔ | — | — | 호출 `W/Services/PartnerMasterService.cs:180` 까지만. 화면 자리는 다른 갈래 |
| REQ-E-040 | 상품 목록·검색·단건 조회 | 상품관리 > 상품 마스터 `/items` | `W/Pages/Items.razor` | `ItemController` `C/ItemController.cs:20`·`:96` | `items` · `item_stock` | 🟢 | `Tests/Workflow/ItemMasterDtoTests.cs`(자료 꼴만) | 01 Stage2 · 05 §2.4 · 01a-16 | |
| REQ-E-041 | 상품 등록·수정 | 〃 `/items/new` · `/items/{Id}` | `W/Pages/ItemDetail.razor` | `ItemController` `:115` · `:136` → `S/ItemService.cs:141`·`:244` | `items` | 🟢 | `ItemMasterDtoTests.cs` | 05 §2.4 · 01a-16 | |
| REQ-E-042 | 상품 삭제(지움 표시) | 〃 | `Items.razor` | `ItemController` `:157` → `ItemService.cs:348-366` | `items`(is_deleted=1) | 🟢 | 없음 | 01a-16 | 지우기 전 재고·BOM 자재 여부를 보는 줄 없음 — 범위표 01a-16 적발과 지금 코드가 같다 |
| REQ-E-043 | 상품 분류(그룹) | 상품 화면 안 | `Items.razor` | `ItemController.GetGroups` `:39` → `ItemService.cs:473` | `item_groups` | 🟡 | 없음 | 05 §2.4 「카테고리 (item_groups)」 | 조회만 있다. 분류를 만들거나 고치는 SQL 0(grep `INSERT INTO item_groups\|UPDATE item_groups` → 0건) |
| REQ-E-044 | 상품 규격 목록·등록·수정·끄기 | 상품 화면·전표 화면 안 | `W/Components/Common/ItemSpecManager.razor` · `ItemSpecAutocomplete.razor` | `ItemSpecController` `C/ItemSpecController.cs:25`·`:36`·`:55`·`:74` | `item_specs` | 🟢 | `Tests/Workflow/ItemSpecServiceTests.cs` · `ItemSpecDtoTests.cs` | 05 §3.1 「규격 콤보」 한 줄뿐 | 02·05 마스터 절에는 없는 기능 |
| REQ-E-045 | 상품 특별단가 조회·저장·삭제 | 상품관리 > 상품 특별단가 `/items/special-prices` | `W/Pages/Items/ItemSpecialPricePage.razor` | `ItemController` `:53` · `:67` · `:81` → `ItemService.cs:369`·`:401`·`:459` | `item_special_prices` | 🟢 | 없음 | 05 §2.6 · 01a-18 | |
| REQ-E-046 | 상품별 원장(수불) | 상품관리 > 상품별 원장 `/items/ledger` | `W/Pages/Items/ItemLedgerPage.razor` | `ReportController` `:307` | `stock_ledger` | 🟢 | `Tests/Integrity/LedgerDuplicateGateTests.cs`(글자) | 05 §2.5 · 01a-19 | |
| REQ-E-047 | BOM 목록·상세 조회 | 상품관리 > BOM 자재명세서 `/bom` | `W/Pages/Bom.razor` | `BomController` `C/BomController.cs:18`·`:26`·`:54` | `bom_headers` · `bom_items` | 🟢 | `Tests/Workflow/BomWorkflowTests.cs`(모의) | 01 Stage2 · 05 §2.7 · 01a-17 | |
| REQ-E-048 | BOM 등록·수정·삭제 | 〃 `/bom/new` · `/bom/{Id}` | `W/Pages/BomDetail.razor` | `BomController` `:64` · `:80` · `:96` → `S/BomService.cs:242`·`:355`·`:393` | `bom_headers` · `bom_items` · `bom_cost_cache` | 🟢 | `BomWorkflowTests.cs`(모의) | 05 §2.8 · 01a-17 | 등록·수정 메서드 구간에 트랜잭션 여는 줄 없음(이 파일의 `BeginTransaction` 은 563·823·1156행 = 조립·해체·알림 발주뿐) — 범위표 01a-17 적발과 지금 코드가 같다 |
| REQ-E-049 | BOM 을 상품으로 등록 | 〃 | `Bom.razor` · `BomDetail.razor` | `BomController` `:106` → `BomService.cs:411` | `items` | 🟢 | 없음 | 문서 미등재 | |
| REQ-E-050 | BOM 조립(생산) — 가능 점검 · 조립 | 〃 | 〃 | `BomController` `:127` · `:138` → `BomService.cs:469`·`:514`(트랜잭션 `:563`) | `stock_ledger` · `item_stock` · `stock_adjust_logs` · 분개 | 🟢 | `Tests/Integrity/BomLevelProducibleGateTests.cs` · `BomWarehouseResolutionGateTests.cs` | 01 Stage2 「동일 트랜잭션」 · 01a-40 | 흐름 깊이는 안 따라감(§4) |
| REQ-E-051 | BOM 해체 | 〃 | 〃 | `BomController` `:157` → `BomService.cs:788`(트랜잭션 `:823`) | 〃 | 🟢 | 없음 | 01a-40 | |
| REQ-E-052 | 안전재고 알림 조회·무시 · 알림에서 바로 발주 | BOM·상품 화면 | `Bom.razor` · `Items.razor` | `BomController` `:175` · `:183` · `:199` → `BomService.cs:995`·`:1075`·`:1083` | `stock_alerts` · `purchase_orders`(is_auto=1 · 상태 'draft' — `BomService.cs:1172-1174`) | 🟢 | `Tests/Integrity/StockAlertIdempotencyGateTests.cs` · `AutoChainPolicyGateTests.cs` | 05 §2.4 「안전재고, 자동발주」 · 01a-20 | |
| REQ-E-053 | 창고 목록·등록·수정·삭제 | 재고관리 > 창고 관리 `/stock/warehouse-manage` | `W/Pages/Stock/WarehouseManagePage.razor` | `WarehouseController` `C/WarehouseController.cs:26`·`:59`·`:85`·`:118` | `warehouses` | 🟢 | `Tests/Integrity/WarehousePickingGateTests.cs` | 05 §5.6 · 01a-31 | 서비스 층 없이 컨트롤러가 SQL 을 직접 쓴다 |
| REQ-E-054 | 재고 실사·조정 · 조정 이력 | 재고관리 > 재고 실사·조정 `/stock/adjust` | `W/Pages/Stock/StockAdjustPage.razor` | `StockController` `C/StockController.cs:43`·`:55` → `S/StockService.cs:186`(트랜잭션 `:209`)·`:297` | `stock_ledger` · `item_stock` | 🟢 | `src/HitPan.IntegrationTests/Stock/StockNegativeGuardTests.cs`(DB) · `Tests/Workflow/StockIntegrityTests.cs`(모의) | 05 §5.3 · 01a-28 | A2 갈래(현황·재고)와 겹칠 수 있음 |
| REQ-E-055 | 재고 이송 · 이송 현황 | 재고관리 > 재고 이송 · 재고 이송 현황 | `W/Pages/Stock/StockTransferPage.razor` · `StockTransferStatusPage.razor` | `StockController` `:68` · `:80` → `StockService.cs:326`(트랜잭션 `:352`)·`:442` | `stock_ledger` · `item_stock` | 🟢 | `StockNegativeGuardTests.cs`(DB) | 05 §5.4·§5.5 · 01a-29 · 01a-30 | 〃 |
| REQ-E-056 | 재고 현황 · 각종 수불부 | 재고관리 > 재고 현황 `/stock` · 각종 수불부 `/stock/ledger` | `W/Pages/Stock.razor` · `W/Pages/Stock/StockLedgerPage.razor` | `ReportController` `:332` · `:307` (`StockController` `:20`·`:30` 은 이송 화면 등에서 씀) | `item_stock` · `stock_ledger` | 🟢 | `Tests/Integrity/StockWarehouseIntegrityGateTests.cs`(DB) · `src/HitPan.IntegrationTests/Integrity/StockLedgerInsertOnlyTests.cs`(DB) | 05 §5.1·§5.2 · 01a-26 · 01a-27 | 〃 |
| REQ-E-057 | 창고분리(자사/3PL) 보기 | 재고관리 > 창고분리 `/stock/warehouse-split` | `W/Pages/Stock/WarehouseSplitPage.razor` | `StockController` `:93` → `StockService.cs:477` | `item_stock` · `warehouses` | 🟢 | 없음 | 05 §5.7 · 01a-32 | 05 는 「창고 → 위치(랙·층) 세분화」라 적었고 메뉴 이름은 「자사/3PL」 |

### 1-3 매입 (REQ-E-070 ~ 094)

| 임시번호 | 업무 기능 | 메뉴 경로 | 화면 | API (파일:줄) | 주 테이블 | 상태 | 시험 근거 | 기존 문서 대응 | 비고 |
|---|---|---|---|---|---|---|---|---|---|
| REQ-E-070 | 발주서 등록(임시저장) | 매입관리 > 발주서(작업 탭 · `/purchase-orders`) | `W/Pages/Purchase/PurchaseOrderPage.razor`(+`.razor.cs:297`) | `PurchaseController.CreateOrder` `C/PurchaseController.cs:35` → `S/PurchaseService.cs:33`(머리 `:70` · 줄 `:89` · 저장 `:92`) | `purchase_orders` · `purchase_order_items` | 🟢 | `Tests/Integrity/VoucherSaveItemTenantGateDbTests.cs`(DB · 저장 단계의 타 회사 품목 차단) | 01 Stage3 · 05 §3.1 · 01a-39 | 번호 꼴 「발-yyyyMMdd-」(`:45`). 범위표에 발주서 화면 단독 행은 없고 흐름 행 01a-39 가 덮는다 |
| REQ-E-071 | 발주서 목록·단건 조회 | 〃 | 〃 | `PurchaseController` `:21` · `:45` → `PurchaseService.cs:513`·`:1767` | 〃 | 🟢 | 없음 | 05 §3.1 | |
| REQ-E-072 | 발주서 수정 | — | 화면엔 「복사 후 새로 저장」만(`PurchaseOrderPage.razor.cs:227`) | **없음** | — | ⬜ | — | 05 §3.1(수정 언급 없음) | grep `UpdatePurchaseOrder\|UpdateOrderAsync` → 판매 쪽만 걸림 · `PurchaseController` 의 PUT 은 반품 하나(`:215`) |
| REQ-E-073 | 발주서 삭제(지움 표시 · 입고가 걸려 있으면 거절) | 〃 | `PurchaseOrderPage.razor.cs:465` | `PurchaseController` `:56` → `PurchaseService.cs:1824`(UPDATE `:1890`) | `purchase_orders`(is_deleted=1) | 🟢 | `Tests/Integrity/PurchaseChainGuardGateTests.cs`(글자) | — | |
| REQ-E-074 | 발주 → 매입 전환(미입고 잔량으로 매입 초안 만들기) | 발주서 화면 · 발주현황 | `W/Services/DeliveryService.cs:560` | `PurchaseController` `:100` → `PurchaseService.cs:707` | `purchase_receipts`(draft) · `purchase_receipt_items` | 🟢 | `PurchaseChainGuardGateTests.cs`(글자) · `Tests/Workflow/PurchaseWorkflowTests.cs:73`(모의) | 05 §3.3 「발주에서 가져오기」 · 01a-39 | |
| REQ-E-075 | 발주현황(목록·발주예상량) | 매입관리 > 발주현황 `/purchase-order-status` | `W/Pages/Purchase/PurchaseOrderStatusPage.razor` | `ReportController` `:91` | `purchase_orders` · `purchase_order_items` | 🟢 | 없음 | 05 §3.2 · 01a-20 | 05 의 상태 낱말은 DDL 과 다르다(§3-1 #7) |
| REQ-E-076 | 매입(입고) 전표 등록(임시저장) | 매입관리 > 매입 처리(작업 탭 · `/purchases`) | `W/Pages/Purchase/PurchaseReceiptPage.razor`(+`.razor.cs:366`) | `PurchaseController.CreateReceipt` `:247` → `PurchaseService.cs:101`(머리 `:138` · 줄 `:189` · 저장 `:192`) | `purchase_receipts` · `purchase_receipt_items` | 🟢 | `VoucherSaveItemTenantGateDbTests.cs`(DB) | 01 Stage3 · 05 §3.3 · 01a-39 | 번호 꼴 「매-yyyyMMdd-」(`:113`) · draft 로 저장(`:129`) — 이 구간에 원장에 쓰는 줄 없음 |
| REQ-E-077 | 매입 전표 목록·단건 조회 | 〃 | `W/Components/Purchase/PurchaseReceiptList.razor.cs` | `PurchaseController` `:117` · `:257` → `PurchaseService.cs:577`·`:1704` | 〃 | 🟢 | `Tests/Integrity/PurchaseReceiptReturnStatusGateTests.cs` | 05 §3.3 | |
| REQ-E-078 | 매입 전표 수정 | — | — | **없음** | — | ⬜ | — | — | 서비스 주석이 직접 적음: 「매입명세서 수정·확정취소는 서버 경로가 없다」(`PurchaseService.cs:1962`) |
| REQ-E-079 | **매입 확정 → 재고 입고 · 수불 원장 · 분개 · 미지급 반영** | 매입 처리 화면 「확정」 | `PurchaseReceiptPage.razor.cs:609` | `PurchaseController.ConfirmReceipt` `:284` → `PurchaseService.ConfirmReceiptAsync` `:201-512` | `stock_ledger` · `item_stock` · `purchase_order_items` · `purchase_orders` · `monthly_summary` · `stock_alerts` · `journal_entries`/`journal_lines` · `partner_balance` | 🟢 | `PurchaseWorkflowTests.cs:17-55`(모의 — 본체 안 돎) · `PurchaseChainGuardGateTests.cs` · `PurchaseParityGateTests.cs`(글자) · **DB 로 확정을 돌리는 시험 못 찾음** | 01 Stage3 · 05 §3.3 · 01a-39 | §2-1 표가 줄 단위로 따라감. §0 발견 1(미지급 두 번 가산) |
| REQ-E-080 | 매입 확정취소 | — | — | **없음** | — | ⬜ | — | 서버 안내 문구에만 있음 | 삭제 거절 문구가 「확정취소 후 삭제하세요」(`PurchaseService.cs:2007`)라 안내하지만 그 문이 없다. grep `receipts/.*cancel\|CancelReceipt\|CancelPurchaseReceipt` → `src/` 0건 |
| REQ-E-081 | 매입 전표 삭제(임시저장만 · 반품·원장·분개가 걸려 있으면 거절) | 〃 | `PurchaseReceiptPage.razor.cs:533` · `DeliveryService.cs:535` | `PurchaseController` `:268` → `PurchaseService.cs:1952`(DELETE `:2038`·`:2042`) | `purchase_receipts` · `purchase_receipt_items` | 🟢 | `PurchaseChainGuardGateTests.cs`(글자) | — | 임시저장분은 행을 실제로 지운다(지움 표시 아님) |
| REQ-E-082 | 매입 → 반품 전환 | 매입 처리 화면 | `DeliveryService.cs:747` | `PurchaseController` `:231` → `PurchaseService.cs:932`(트랜잭션 `:942` · INSERT `:1018`·`:1037`) | `purchase_returns`(draft) · `purchase_return_items` | 🟢 | `Tests/Integrity/PurchaseReturnConvertGateTests.cs` | 05 §3.5 「매입에서 가져오기」 | |
| REQ-E-083 | 매입반품 등록·수정(임시저장) | 매입관리 > 반품 처리(작업 탭 · `/returns`) | `W/Pages/Purchase/ReturnPage.razor`(+`.razor.cs:231-341`) | `PurchaseController` `:198` · `:215` → `PurchaseService.cs:1064`·`:1204` | `purchase_returns` · `purchase_return_items` | 🟢 | `Tests/Workflow/PurchaseReturnTests.cs`(모의) · `PurchaseReturnDtoTests.cs` · `VoucherSaveItemTenantGateDbTests.cs`(DB) | 01 Stage3 · 05 §3.5 | `W/Pages/Sales/SalesReturnPage.razor.cs:281-453` 도 같은 매입반품 주소를 부른다(판매 갈래에서 볼 것) |
| REQ-E-084 | **매입반품 확정 → 재고 차감 · 수불 원장 · 역분개 · 미지급 차감** | 반품 처리 화면 「확정」 | `DeliveryService.cs:778` | `PurchaseController.ConfirmReturn` `:146` → `PurchaseService.ConfirmPurchaseReturnAsync` `:1287-1498` | `stock_ledger` · `item_stock` · `monthly_summary` · `partner_balance` · 분개 · `purchase_returns` | 🟢 | `PurchaseWorkflowTests.cs:59`(모의) · `Tests/Integrity/ReturnReportConfirmedOnlyGateTests.cs` · `ReturnDoubleClickGuardTests.cs` | 05 §3.5 「재고 차감」 · 01a-39 | §2-2 |
| REQ-E-085 | 매입반품 확정 취소(거꾸로 넣기) | 반품 처리 화면 | `DeliveryService.cs:797` | `PurchaseController` `:164` → `PurchaseService.cs:1507`(원장 `:1563` · 재고 `:1581` · 미지급 `:1600` · 분개 `:1615` · 상태 `:1621`) | 〃 | 🟢 | 없음(직접 재는 시험 못 찾음) | 01a-22 「취소는 역 INSERT」 | 원장은 지우지 않고 반대 방향 행을 더 넣는다 |
| REQ-E-086 | 매입반품 삭제(임시저장만) | 〃 | `DeliveryService.cs:717` | `PurchaseController` `:181` → `PurchaseService.cs:1637`(DELETE `:1684`·`:1688`) | `purchase_returns` · `purchase_return_items` | 🟢 | 없음 | — | |
| REQ-E-087 | 반품 사유 목록(고객사가 써 온 말 되불러오기) | 반품 화면 안 | `W/Components/Purchase/PurchaseReturnGrid.razor:94` | `PurchaseController` `:79` → `PurchaseService.cs:836` | `purchase_returns.return_reason` | 🟢 | `Tests/Workflow/PurchaseReturnReasonTests.cs` | 05 §3.5 「6종 사유 + 메모」 | DDL 주석은 「자유입력 — 코드가 아니라 고객사가 쓴 말」 — 05 의 「6종」과 다르다 |
| REQ-E-088 | 매입현황 | 매입관리 > 매입현황 `/purchase-status` | `W/Pages/Purchase/PurchaseStatusPage.razor` | `ReportController` `:114` | `purchase_receipts` 외 | 🟢 | `Tests/Integrity/PurchaseReturnInReportsGateTests.cs` | 05 §3.4 · 01a-21 | |
| REQ-E-089 | 반품현황 | 매입관리 > 반품현황 `/return-status` | `W/Pages/Purchase/ReturnStatusPage.razor` | `ReportController` `:137` | `purchase_returns` 외 | 🟢 | `ReturnReportConfirmedOnlyGateTests.cs` · `PurchaseReturnListSqlGateTests.cs` · `PurchaseReturnListParityGateTests.cs` | 05 §3.6 · 01a-22 | |
| REQ-E-090 | 매입순위표 · 매입통계 | 매입관리 > 매입순위표 · 매입통계 | `W/Pages/Purchase/PurchaseRankingPage.razor` · `PurchaseStatisticsPage.razor` | `ReportController` `:261` · `:284` | `purchase_receipts` 외 | 🟢 | 없음 | 05 §3.4 · 01a-23 · 01a-24 | |
| REQ-E-091 | 매입 요약 | 메뉴 없음 `/purchases/summary` | `W/Pages/Purchase/PurchaseSummaryPage.razor`(24줄) | 없음 | — | 🟡 | — | 02 §2.3 · 05 §3.4 | 기간 고르는 칸 하나와 「데이터는 준비중입니다」 안내뿐. API 호출 0 |
| REQ-E-092 | 「매입」 머리 화면 | 메뉴 없음 `/purchase` | `W/Pages/Purchase.razor`(5줄) | 없음 | — | 🟡 | — | 문서 미등재 | 제목 한 줄뿐인 빈 화면 |
| REQ-E-093 | 초과입고 허용 · 마이너스재고 허용 규칙 | 설정할 화면 못 찾음 | — | 읽기만: `PurchaseService.cs:232`(초과입고) · `:1324`(마이너스재고) | `workflow_settings` | 🟡 | `src/HitPan.IntegrationTests/Stock/StockNegativeGuardTests.cs`(DB — 값을 시험이 직접 넣는지 미확인) | 01a-6(「22칸이 흐름에 안 이어짐」) | 이 표에 쓰는 코드 0(grep `INSERT INTO workflow_settings\|UPDATE workflow_settings` → `src/` 0건 · DDL 에 표 정의만) ⇒ 코드상 늘 「허용 안 함」 쪽으로 읽힌다 |
| REQ-E-094 | 매입·반품 확정 뒤 결재 문서 자동 만들기 | (그룹웨어 결재함) | — | `PurchaseService.cs:501`(매입) · `:1488`(반품) → `S/ApprovalTriggerHelper.cs` | 결재 표(미확인) | 🟡 | 없음 | 05 §3.1 「결재 라인 통합」 · 01a-12 | 커밋 뒤에 돌고 실패해도 경고만 남긴다. 05 는 발주서에 결재가 붙는다고 적었으나 발주 저장 구간(`:33-99`)에는 결재 부르는 줄 없음 |

## §2 업무 흐름 관통 — 매입

### 2-0 한눈에

| 단계 | 상태 값 | 원장·재고에 쓰나 | 근거 |
|---|---|---|---|
| 발주 저장 | `purchase_orders.status='draft'` | 안 씀 | `PurchaseService.cs:33-99` — `stock_ledger`·`item_stock` 낱말 없음 |
| 발주 → 매입 전환 | 매입 전표 draft 생성 | 안 씀 | `:707-835` |
| 매입 저장 | `purchase_receipts.status='draft'` | 안 씀 | `:101-199` |
| **매입 확정** | `confirmed` | **씀** — 아래 2-1 | `:201-512` |
| **매입 수정 · 확정취소** | — | **길 없음** | `:1962` 주석 · §1 REQ-E-078·080 |
| 반품 저장 | `purchase_returns.status='draft'` | 안 씀 | `:1064-1202` |
| **반품 확정** | `confirmed` | **씀** — 아래 2-2 | `:1287-1498` |
| 반품 확정취소 | `canceled` | 씀(반대 방향 행 추가) | `:1507-1630` |
| 미지급 지급 처리 | — | 다른 갈래(A2 · 지급) | 안 따라감 |

draft 단계에서 원장에 손대는 줄은 못 찾았다(헌법 #6 과 코드 글자가 맞는다).

### 2-1 매입 확정 (`PurchaseService.ConfirmReceiptAsync`)

| 순서 | 줄 | 무엇을 | 어느 표에 | 트랜잭션 | 메모 |
|---|---|---|---|---|---|
| 0 | `:212` | draft 가 아니면 거절 | — | 밖(사전) | |
| 0 | `:219` | 합계 0원 이하 거절 | — | 밖 | |
| 0 | `:225` | 월마감된 달이면 거절 | 읽기 | 밖 | `ApprovalTriggerHelper.EnsureNotClosedAsync` |
| 0 | `:228-246` | 발주 잔량 초과 입고 검사 | 읽기 `workflow_settings` · `purchase_order_items` | 밖 | 설정 값을 쓰는 코드 0(§0 발견 4) |
| 1 | `:257-283` | 수불 원장 **입고 행 추가**(품목 단위로 합쳐 1행 · 창고는 그 품목 첫 줄 것 · 종류 `purchase_receipt` 또는 `direct_purchase`) | `stock_ledger` INSERT | 안(저장은 `:321`) | **재고(3번)는 품목+창고 단위로 묶는다 — 묶는 단위가 서로 다르다**(`:258` ↔ `:332`). 범위표 01a-39 적발과 지금 코드가 같다. DDL 유일 키에는 창고가 들어 있다(`uq_stock_ledger_source`) — 코드 주석(`:253`)의 키 설명과 다름 |
| 2 | `:286-309` | 발주 줄의 입고 수량 누적 · 줄 상태(pending/partial/closed) | `purchase_order_items` UPDATE | 안 | 발주에서 온 매입일 때만 |
| 2 | `:312-313` | 매입 전표 상태 → confirmed | `purchase_receipts` UPDATE | 안 | |
| — | `:317` · `:321` | 트랜잭션 시작 · 1~2번 저장 | | | |
| 3 | `:332-357`(SQL `:339`) | 현재고 증가 · 평균단가 = 이번 입고 묶음 단가로 **덮어씀** | `item_stock` UPSERT | 안 | 주석이 직접 「정확한 이동평균 아님 · 근사」라 적음(`:324-329`) |
| 4 | `:362-370` | 월 매입 합계 가산(같은 전표를 두 번 안 더하게 막는 가드) | `monthly_summary` | 안 | 금액 = 공급가(`receipt.TotalAmount`) |
| 5 | `:381-401` | 발주 머리 상태 맞춤(received/partial/ordered) | `purchase_orders` UPDATE | 안 | |
| 6 | `:417-424` | 이 품목들의 안전재고 알림 닫기 | `stock_alerts` UPDATE | 안 | |
| 7 | `:430-440` | 분개 자동 기표(차 매입+부가세대급금 / 대 외상매입금) | `journal_entries` · `journal_lines` INSERT(`S/AutoJournalHelper.cs:248` → 쓰는 자리 `:824`·`:849`) | 안 | 사원 칸은 null 로 넘김 |
| 8 | `:445-458` | **미지급 가산 ①** — 공급가 | `partner_balance.total_purchase` | 안 | |
| — | `:460` | 커밋 | | | |
| 9 | `:463` | 감사 기록 | (감사 표) | 밖 | |
| 10 | `:470-482` → `SyncEventPublisher.cs:108-136` | 이벤트 `purchase.confirmed` — **미지급 가산 ②**(공급가+부가세 · `:117-126`) + 안전재고 점검 | `partner_balance.total_purchase` · `stock_alerts` | **밖** | **①과 ②가 같은 칸에 둘 다 더한다. 금액 기준도 다르다(① 공급가 · ② 공급가+부가세).** 보내는 쪽 주석은 「이벤트는 안전재고 알림만 책임」, 받는 쪽 주석(`SyncEventPublisher.cs:112`)은 「여기서는 partner_balance · 안전재고 알림만 담당」 — 두 주석이 서로 어긋난다. 이벤트가 실패하면 감사 기록만 남기고 넘어간다(`:487`). **실측 0 — 실제로 두 번 더해지는지는 돌려 봐야 안다** |
| 11 | `:501-505` | 결재 문서 만들기 시도 | (결재 표) | 밖 | 실패해도 경고만 |

### 2-2 매입반품 확정 (`PurchaseService.ConfirmPurchaseReturnAsync`)

| 순서 | 줄 | 무엇을 | 어느 표에 | 메모 |
|---|---|---|---|---|
| 0 | `:1294` · `:1301` | draft 아니면 거절 · 월마감 검사 | — | |
| 0 | `:1324-1327` · `:1359-1371` | 마이너스재고 검사(허용 값이 아니면 품목 합산 잔량으로) | 읽기 `workflow_settings` · `stock_ledger` | 잔량은 **회사 전체 합산**(창고 조건 없음) |
| 0 | `:1336-1345` | 줄에 창고가 없으면 기본 창고(MAIN 우선) 찾기 · 없으면 거절 | 읽기 `warehouses` | |
| 1 | `:1378` | 수불 원장 **출고 행 추가**(종류 `purchase_return` · 품목 단위 합산) | `stock_ledger` INSERT | |
| 2 | `:1406` | 현재고 감소 | `item_stock` UPSERT | |
| 3 | `:1425-1433` | 월 매입 합계 차감 | `monthly_summary` | |
| 4 | `:1438-1452` | 미지급 차감 — 공급가 | `partner_balance.total_purchase` | 반품 쪽은 이벤트를 안 낸다 ⇒ 차감은 **한 번**. 2-1 의 10번이 참이라면 매입 확정(두 번 가산) → 반품 확정(한 번 차감)으로는 원래 값으로 안 돌아온다 |
| 5 | `:1455-1466` | 역분개 | 분개 표 | |
| 6 | `:1470` | 반품 상태 → confirmed | `purchase_returns` UPDATE | |
| — | `:1475` · `:1477` | 커밋 · 감사 기록 | | |
| 7 | `:1488` | 결재 문서 만들기 시도 | (결재 표) | 트랜잭션 밖 |
| — | (없음) | 원 발주 줄의 입고 수량·발주 상태 되돌림 | — | 이 메서드에 `purchase_order_items`·`purchase_orders` 낱말 없음. 의도인지는 판단 못 함 |

### 2-3 끊겼거나 어긋난 자리 (사실만)

1. **매입 확정을 되돌리는 길이 없다** — 확정된 매입은 수정·취소·삭제 모두 안 되고(`:2007`), 안내 문구는 없는 기능을 가리킨다. 코드상 되돌리는 방법은 반품 전표뿐이다.
2. **미지급 두 번 가산 의심**(2-1 의 8번·10번) — 코드 글자로는 둘 다 실행된다. 실측 필요.
3. **수불 원장과 현재고의 묶는 단위가 다르다**(2-1 의 1번·3번) — 한 전표에 같은 품목이 창고를 달리해 두 줄이면 원장은 첫 줄 창고에 합쳐지고 재고는 창고별로 갈린다.
4. **허용 설정 두 개에 값을 넣는 길이 없다**(2-1 의 0번 · 2-2 의 0번).
5. **발주 저장에는 「발주함」 단계가 없다** — 앱이 만드는 발주는 `draft` 로 남고, 상태가 바뀌는 자리는 매입 확정(`:381`)뿐이다. (범위표 01a-20 「발주예상량이 작성중 발주를 안 센다」와 이어지는 사실)

## §3 기존 문서와 어긋난 것

### 3-1 낡은 기술 (문서 ≠ 지금 코드)

| # | 문서 · 자리 | 문서의 말 | 지금 코드 |
|---|---|---|---|
| 1 | 05 §1.1 | 회사정보 연결 표 = `tenants` · 권한 = system_admin | `local_company`(`S/CompanyService.cs` · `S/SettingsService.cs`) · 정책 `TenantAdminOnly` |
| 2 | 05 §1.2 · 02 §2.1 | 「사용자정보」 = 이름·이메일·전화·비밀번호 변경 | `/settings/user-info` 는 회사 정보 화면과 같은 파일. 비밀번호 변경 자리 못 찾음(REQ-E-023) |
| 3 | 05 §1.3 | 사원관리 권한 = system_admin | 컨트롤러 정책 `TenantAdminOnly`(조회 일부 `TenantOnly`) · 메뉴 자리는 그룹웨어 |
| 4 | 05 §1.8 | 「기기 등록 · 티어별 한도」 | 메뉴 이름 「접속기기 확인」(`Sidebar.razor:57`) · 계정 좌석 API 가 따로 있음(`UserController:136`·`:463`) |
| 5 | 05 §2.2 | 업체원장 = 매입·매출·수금·지급 내역 + 잔액 | 수불 원장 합계 화면(REQ-E-038) |
| 6 | 05 §2.1 | 연락처(`partner_contacts`) | 화면·API 없음(REQ-E-034) |
| 7 | 05 §3.2 | 발주 상태 = draft·confirmed·partial·completed·cancelled | DDL enum = draft·ordered·partial·received·cancelled(`purchase_orders` 표) |
| 8 | 05 §3.5 | 반품 사유 6종 | 자유입력(DDL 주석 · REQ-E-087) |
| 9 | 05 §5.2 | 입출고 유형 = purchase, sale, adjust, transfer, bom_in, bom_out | `move_type` = in/out + `source_type`(purchase_receipt · direct_purchase · purchase_return …) |
| 10 | 05 §5.3 | `adjust_history` 별도 추적 | DDL 에 그 표 없음(`adjust_history`·`stock_adjust_history` 둘 다 0건) · 있는 것은 `stock_adjust_logs` |
| 11 | 05 §5.7 | 창고분할 = 랙·층 세분화 | 메뉴 「창고분리 (자사/3PL)」 |
| 12 | 16 §3.1 · 12 | `GET /api/purchase-orders` · `/api/purchases` · `/api/stock` · `POST /api/returns` | 그런 경로는 컨트롤러에 없다(grep `Route("api/purchase-orders` 등 0건). 실제는 `api/purchase/orders` · `api/purchase/receipts` · `api/purchase/returns` · `api/stock/balance` |
| 13 | 16 §2 | 매입 9/9 · 마스터 8/8 「100%」 | 화면 진입을 센 값이다(같은 문서 §3 끝줄이 「CRUD 클릭 시나리오 미완」이라 스스로 적음). 그중 `/purchases/summary` 는 「준비중」 안내뿐인 화면 |
| 14 | `docs/검증/erp/13` 머리 | 컨트롤러 47개 · `PurchaseController` 221줄 · `PartnerController` 268줄 | 지금 68개 파일 · 294줄 · 332줄 |
| 15 | `docs/검증/erp/15` 머리 · 02 | 화면 107개 · 라우트 87~89개 | 지금 `.razor` 142개. `/settings` 는 닫힘 안내 화면으로 바뀜 |

### 3-2 문서에만 있는 기능 (코드에 없음)

- 본인 정보·비밀번호 변경 화면(05 §1.2) — REQ-E-023
- 업체 연락처 관리(05 §2.1) — REQ-E-034
- 업체원장의 수금·지급 내역과 잔액(05 §2.2) — REQ-E-038
- 발주서 결재 라인 연결(05 §3.1) — 발주 저장 구간에 결재 부르는 줄 없음(REQ-E-094)
- 매입 요약 화면의 집계(02 §2.3 · 05 §3.4) — REQ-E-091
- 재고조정 별도 이력 표(05 §5.3)

### 3-3 코드에만 있는 기능 (01·02·05 미등재)

- 직원 계정 관리 `/users` 일체(일시정지·재개·비밀번호 초기화·엑셀 일괄·사원 연결·좌석) — REQ-E-003~008
- 자동 로그아웃 설정 — REQ-E-016
- 회사 직인·로고 이미지 — REQ-E-002
- 상품 규격 관리 — REQ-E-044
- BOM 을 상품으로 등록 · 조립·해체 · 안전재고 알림에서 발주 — REQ-E-049~052
- 업체 특별단가 두 번째 문(`master-special-prices`) · 단가 힌트 — REQ-E-036·037
- 발주 → 매입 전환 · 매입 → 반품 전환의 서버 문 — REQ-E-074·082
- 매입반품 확정취소 — REQ-E-085
- 목록 엑셀 내보내기 — REQ-E-033
- 옛 권한 화면 · 「매입」 빈 머리 화면 — REQ-E-010·092

## §4 못 본 것

1. **동작 전부.** 앱·DB 를 한 번도 안 돌렸다. §0 발견 1(미지급 두 번 가산)도 코드 글자만 읽은 것이다.
2. **기준 나무가 `origin/main` 과 같은지 안 쟀다.** 작업 나무가 분리 HEAD(`a7f735b5`)이고 수정된 문서 2건·추적 안 된 파일이 있었다. 줄번호는 이 나무 기준이다.
3. **`docs/개발/erp/09_프로그램목록.md` · `12_통합테스트시나리오.md` 는 머리와 매입 줄만**, `docs/검증/erp/12_DB_전체스키마_전수.md` 는 열지 않았다(DDL 을 직접 봄). `03`·`04`·`06`~`08`·`11`·`14` 도 안 엶.
4. **마이그 폴더**(`src/HitPan.API/Migrations/SQL` 117개)와 출하 DDL 의 정합은 안 봤다. 표가 「있다/없다」는 출하 DDL 기준이다.
5. **화면 안쪽.** 각 `.razor` 는 부르는 API 주소와 표 머리 정도만 봤다. 버튼·검증·권한 숨김은 안 봤다. 화면 호출 「0건」은 `src/HitPan.Web` 을 확장자 거름 없이 grep 한 결과다(`bin`·`obj` 만 뺌).
6. **시험이 지금 초록인지** 안 돌렸다. 시험 근거 칸은 「그런 파일이 있다」까지다. 모의·글자·DB 구분은 파일 안 낱말 수로 가른 것이라 시험을 낱낱이 읽은 것은 아니다.
7. **암호화(#5)** — 이메일 설정 비밀번호·회사 정보 민감 칸의 변환기 적용 여부를 안 봤다.
8. **접속기기 · 좌석 · 구독결제 · 결재 설정/결재라인 · 백업/이관/초기화/업데이트** — 메뉴는 「설정관리·자료관리」 아래지만 과금·그룹웨어·설치 갈래 몫이라 낱낱 안 따라갔다(REQ-E-008·015 는 겉만).
9. **BOM 조립·해체 흐름**(REQ-E-050·051)과 **재고 조정·이송**(REQ-E-054·055)은 들머리 줄번호와 트랜잭션 유무만 봤다. 쓰는 행을 줄 단위로 안 따라갔다.
10. **전표 인쇄·메일 발송**(발주서·매입·반품)은 문서 출력 갈래로 보고 뺐다.
11. **레거시 이관분 전표**가 이 흐름에서 어떻게 잠기는지(`S/MigratedDocumentLock.cs`)는 안 봤다.
12. **판매 확정 쪽에도 같은 꼴(트랜잭션 안 + 이벤트)이 있는지**는 A2 갈래 몫이라 안 봤다. 받는 쪽 파일에 판매용 가산 줄(`SyncEventPublisher.cs:68-77`)이 있다는 것까지만 봤다.
13. 범위표 12 조각의 행 번호를 `01a-21` 꼴로 이어 적은 것은 이 문서의 표기다(원문은 21~40 숫자만).
14. **이어쓰기 대조에서 이 문서에 이름이 안 나온 것**(범위 밖으로 보고 줄을 안 만든 것 — 다른 갈래가 적었는지는 안 봄).
    - 컨트롤러 68개 중 이 문서에 글자가 없는 것 49개. 그중 설정·자료관리 메뉴와 닿는 것: `LogController`(`api/logs` · 화면 `W/Pages/Settings/LogPage.razor` `/data/logs`) · `CooltimeController`(`api/auth/cooltime` — 자동 로그아웃의 실행 쪽 · REQ-E-016 은 설정 저장만 적음) · `CompanyBootstrapController`(`api/setup` — 설치 갈래) · `AccessStatusController` · `ApprovalLineController` · `BackupController` · `DataResetController` · `LocalRollbackController` · `ManualUpdateController` · `MigrationController` · `LegacyUnpostedDocumentsController` · `TaxInvoiceCertController` · `BillingController` · `AiSettingsController`.
    - `W/Pages/Settings/` 화면 중 글자가 없는 것 14개: `AiAssistantPage` · `ApprovalLinesPage` · `ApprovalSettingsPage` · `BackupPage` · `DataResetPage` · `EmployeeResignDialog` · `LegacyUnpostedDocumentsPage` · `LocalRollbackPage` · `LogPage` · `ManualUpdatePage` · `MdbFolderBrowseDialog` · `RestoreConfirmDialog` · `SubscriptionBillingPage` · `TaxInvoiceCertPage`. `W/Pages/Partners`·`Items`·`Purchase`·`Stock` 폴더의 `.razor` 는 전부 이 문서에 이름이 있다.
    - 대조 방법 = `git ls-files` 로 낸 파일 이름이 이 문서에 글자로 있는지 본 것. 이름이 있다고 그 파일의 문을 낱낱이 적었다는 뜻은 아니다.
15. **REQ-E-024(부서)** 는 컨트롤러 표식·서비스 SQL 줄번호·화면 호출 줄까지만 봤다. 삭제 때 「쓰는 사원이 있으면 끄기」 갈림의 조건식은 안 읽었다(줄 `:204`·`:234` 두 SQL 이 있다는 것까지).
