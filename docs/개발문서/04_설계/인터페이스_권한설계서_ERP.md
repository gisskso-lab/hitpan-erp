# 인터페이스 · 권한 설계서 — 히트판 ERP 서버 입구 전수

> 세움 PM 브라운킴 · 2026-12-01 · 상태 🟡 2판(코드에서 기계로 뽑음 · 🟢 [4] 검증이 잡은 닫힌 입구 14 를 갈라 냄 — 살아 있는 입구 443 · 나머지는 독립 검증 전)
> 잰 자리 = 바닥 main `eb05fe48` 의 `src/HitPan.API/Controllers`. 동작 미측정.
> 🟢 고침 2026-12-25(DC-753) — 직원 권한 문 12컨트롤러의 「막는 것」 · 줄 번호와 §2 표식 수(수금 · 회계 · 인사) · §3 숫자를 다시 셌다(코드에서 기계로). 나머지 줄은 `eb05fe48` 그대로. 닫은 번호 = `DF-E-009-④` · `DF-E-009-⑤` · `DF-E-253-⑴` · `DF-E-260-⑴` · `DF-E-241-⑶` · `DF-E-291-⑵`(이번 범위만) · `DF-E-030-⑵`(업체 잔액 칸).
> 🟢 고침 2026-12-27(DC-753 · A-2) — 상품 · 규격 · BOM 세 컨트롤러의 「막는 것」 · 줄 번호와 §2 두 줄(상품마스터 · BOM 자재명세서 = 보임), §3 숫자를 코드에서 다시 셌다. 닫은 번호 = `DF-E-048-⑵` · `DF-E-044-—`(고침 · 직원 실측 전 · 세부는 비공개).
> 〔12-30 고침〕 결함 97 — 견적 · 수주 · 명세서 · 계산서 · 재고 · 업체 특별단가 · 현황 입구의 「막는 것」을 권한 설정의 칸으로 고쳤다(58줄). 줄 번호와 §2 · §3의 숫자는 다시 세지 않았다.
> 🔴 **읽는 법** — 「막는 것」 = 클래스 표식 + 메서드 표식. 표식이 없다고 열린 것이 아니다: 입구 안에서 서버가 다시 판정하는 것(급여의 「본인 것만」 등)은 여기 안 보인다 — 기능정의서의 「업무 규칙」 칸을 본다. 「부르는 화면」 = 화면 · 워치독 · 설치기 소스에서 같은 주소 글자를 찾은 것. **「못 찾음」은 「없다」가 아니다**(조각을 이어 만든 주소는 안 잡힌다).
> 시스템 사이 인터페이스(랜딩 · 백오피스 · 설치기 · 워치독)는 [`../02_기능정의/통합_기능정의서.md`](../02_기능정의/통합_기능정의서.md), 백오피스 입구 127은 [`../02_기능정의/백오피스_기능정의서.md`](../02_기능정의/백오피스_기능정의서.md) C-6.

## §1 권한이 정해지는 값 셋

| 값 | 어디에 | 누가 정하나 | 무엇을 가르나 |
|---|---|---|---|
| 계정 종류 `account_type`(`tenant_admin` 대표 · `tenant_user`) | `users` | 계정 등록 | 정책 `TenantOnly` · `TenantProfile` · `TenantAdminOnly` |
| 사원 역할 `role` | `employees` | 사원관리 | 정책 `SalesOnly` · `SalesManager` · `PurchaseOnly` · `AccountOnly` · `HROnly` · `AdminOnly` |
| 메뉴 권한(코드 × 보기·등록·수정·삭제·내보내기) | `user_permissions` | 권한 설정(대표가 직접 — 헌법 #11) | `[RequirePermission]` · `[RequireUsersLevel]`. 대표는 늘 전권(`PermissionService.cs:260~265`) |

정책의 정의 = `src/HitPan.API/Program.cs:379~417`. 메뉴 코드의 정본 = `src/HitPan.Application/Services/PermissionService.cs:20~63`(화면 쪽 짝 `PermissionPage.razor.cs:39~66` · CI 가 둘의 코드 집합을 비교).

## §2 메뉴 코드 25 — 서버가 읽나 · 화면에 보이나

| 코드 | 이름 | 서버가 강제 | 권한 화면에 보임 |
|---|---|---|---|
| `DELIVERY` | 거래명세서 | 없음 | 감춤(대표 결재 2026-08-14 — DC-230) |
| `QUOTATION` | 견적서 | 없음 | 감춤(대표 결재 2026-08-14 — DC-230) |
| `PURCHASE_ORDER` | 발주서 | 없음 | 감춤(대표 결재 2026-08-14 — DC-230) |
| `SALES_ORDER` | 수주서 | 없음 | 감춤(대표 결재 2026-08-14 — DC-230) |
| `PURCHASE` | 매입명세서 | 없음 | 감춤(대표 결재 2026-08-14 — DC-230) |
| `ITEM` | 상품마스터 | 표식 10 | 보임 |
| `PARTNER` | 업체마스터 | 없음 | 감춤(대표 결재 2026-08-14 — DC-230) |
| `BOM` | BOM 자재명세서 | 표식 14 | 보임 |
| `STOCK` | 재고현황 | 없음 | 감춤(대표 결재 2026-08-14 — DC-230) |
| `LEDGER` | 원장 | 없음 | 감춤(대표 결재 2026-08-14 — DC-230) |
| `COLLECTION` | 수금 | 표식 6 | 보임 |
| `PAYMENT` | 지급 | 표식 4 | 보임 |
| `ACCOUNTING` | 회계 | 표식 24 | 보임 |
| `APPROVAL` | 결재 | 표식 10 | 보임 |
| `HR` | 인사 | 표식 11 | 보임 |
| `HR_PROXY` | 근태 대리입력 | 표식 3 | 보임 |
| `ANNUAL_LEAVE_GRANT` | 연차 부여 | 표식 2 | 보임 |
| `RESIGNATION` | 입사/퇴사 | 표식 1 | 보임 |
| `MONTHLY_CLOSING` | 월마감 | 표식 2 | 보임 |
| `CERTIFICATE` | 범용인증서 | 표식 6 | 보임 |
| `DASHBOARD` | 대시보드 | 없음 | 감춤(대표 결재 2026-08-14 — DC-230) |
| `SETTINGS` | 사용환경설정 | 없음 | 감춤(대표 결재 2026-08-14 — DC-230) |
| `USERS` | 사용자관리 | 표식 3 | 보임 |
| `USERS_ACCOUNT` | 계정설정 | 표식 4 | 보임 |
| `USERS_SEAT` | 구독계정추가 | 표식 1 | 보임 |
| `PAYROLL` | (목록에 없음) | 표식 10 | 🔴 줄 화면이 없다 — 대표 · 관리자만 통과. **결정(DC-209 · DC-075)과 다르다**(FN-E-270 · [4] 재확인) |

## §3 숫자

| 막는 것 | 입구 |
|---|---|
| 대표 · 관리자 | 120 |
| 로그인만 | 57 |
| 회사 사람 누구나 | 65 |
| 권한 표식(메뉴 코드) | 106 |
| 판매 역할 | 40 |
| 구매 역할 | 19 |
| 익명 | 18 |
| 닫힘(NonAction) | 14 |
| 판매 관리 역할 | 10 |
| 직원 계정 관리 단계 | 8 |
| **합** | **457** |
| 부르는 화면을 글자로 못 찾은 입구 | 44 |
| 컨트롤러 | 67 |

## §4 입구 전수

### AbsenceController — `AbsenceController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/absence` | `List` :34 | Authorize | `AbsenceService.cs` | 293 |
| GET `/api/absence/{absenceId}` | `Get` :49 | Authorize | `AbsenceService.cs` | 293 (컨트롤러) |
| GET `/api/absence/pay` | `Pay` :73 | Authorize + Authorize(TenantAdminOnly) | 못 찾음 | 271 · 293 |
| GET `/api/absence/statuses` | `Statuses` :87 | Authorize | 못 찾음 | 271 |
| POST `/api/absence` | `Save` :92 | Authorize | `AbsenceService.cs` | 293 (컨트롤러) |
| POST `/api/absence/{absenceId}/submit` | `Submit` :121 | Authorize | `AbsenceService.cs` | 293 (컨트롤러) |
| POST `/api/absence/{absenceId}/approve` | `Approve` :146 | Authorize + Authorize(TenantAdminOnly) | `AbsenceService.cs` | 293 |
| POST `/api/absence/{absenceId}/reject` | `Reject` :166 | Authorize + Authorize(TenantAdminOnly) | `AbsenceService.cs` | 293 |
| POST `/api/absence/{absenceId}/cancel` | `Cancel` :179 | Authorize | `AbsenceService.cs` | 293 (컨트롤러) |
| POST `/api/absence/return` | `Return` :203 | Authorize + Authorize(TenantAdminOnly) | `AbsenceService.cs` | 293 |
| POST `/api/absence/sync` | `Sync` :223 | Authorize + Authorize(TenantAdminOnly) | `AbsenceService.cs` | 293 |

### AccessStatusController — `AccessStatusController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/access-status/current` | `GetCurrent` :46 | Authorize(TenantOnly) | `DeviceManagePage.razor` | 326 |
| GET `/api/access-status/alerts` | `GetAlerts` :56 | Authorize(TenantOnly) | `DeviceManagePage.razor` | 326 |

### AiSettingsController — `AiSettingsController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/ai-settings` | `Get` :34 | ⬛ 닫힘 — 서버에 등록 안 됨(`[NonAction]`) | `ChatbotService.cs` | 347 |
| PUT `/api/ai-settings/apikey` | `SaveApiKey` :52 | ⬛ 닫힘 — 서버에 등록 안 됨(`[NonAction]`) | `ChatbotService.cs` | 347 |
| DELETE `/api/ai-settings/apikey` | `DeleteApiKey` :81 | Authorize(TenantAdminOnly) | `ChatbotService.cs` | 347 |
| PUT `/api/ai-settings/apikey/{providerId}` | `SaveApiKeyForProvider` :103 | ⬛ 닫힘 — 서버에 등록 안 됨(`[NonAction]`) | `ChatbotService.cs` | 347 |
| DELETE `/api/ai-settings/apikey/{providerId}` | `DeleteApiKeyForProvider` :131 | Authorize(TenantAdminOnly) | `ChatbotService.cs` | 347 |
| PUT `/api/ai-settings/provider/{providerId}` | `SetActiveProvider` :147 | ⬛ 닫힘 — 서버에 등록 안 됨(`[NonAction]`) | `ChatbotService.cs` | 347 |
| POST `/api/ai-settings/check/{providerId}` | `CheckConnection` :174 | ⬛ 닫힘 — 서버에 등록 안 됨(`[NonAction]`) | `ChatbotService.cs` | 347 |

### AnnualLeaveController — `AnnualLeaveController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/annual-leave/suggest` | `Suggest` :49 | Authorize(TenantOnly) + RequirePermission(ANNUAL_LEAVE_GRANT, view) | `AnnualLeaveService.cs` | 292 |
| POST `/api/annual-leave/confirm` | `Confirm` :69 | Authorize(TenantOnly) + RequirePermission(ANNUAL_LEAVE_GRANT, view) + RequirePermission(ANNUAL_LEAVE_GRANT, update) | `AnnualLeaveService.cs` | 292 |
| GET `/api/annual-leave/grants` | `Grants` :91 | Authorize(TenantOnly) + RequirePermission(ANNUAL_LEAVE_GRANT, view) | `AnnualLeaveService.cs` | 292 |
| GET `/api/annual-leave/policies` | `Policies` :103 | Authorize(TenantOnly) + RequirePermission(ANNUAL_LEAVE_GRANT, view) | `AnnualLeaveService.cs` | 292 |
| POST `/api/annual-leave/policies` | `SavePolicy` :114 | Authorize(TenantOnly) + RequirePermission(ANNUAL_LEAVE_GRANT, view) | `AnnualLeaveService.cs` | 292 |

### AppVersionController — `AppVersionController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/app-version` | `Get` :40 | 익명(클래스) | `RollbackWatch.cs` · `UpdateProgressOverlay.razor` | 339 |

### ApprovalController — `ApprovalController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/approval/settings` | `GetSettings` :35 | Authorize(TenantOnly) + RequirePermission(APPROVAL, view) | `ApprovalService.cs` | 280 |
| POST `/api/approval/settings` | `SaveSetting` :45 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `ApprovalService.cs` | 280 |
| GET `/api/approval/lines/{docType}` | `GetLines` :59 | Authorize(TenantOnly) + RequirePermission(APPROVAL, view) | `ApprovalService.cs` | 280 |
| POST `/api/approval/lines` | `SaveLines` :69 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `ApprovalService.cs` | 280 |
| POST `/api/approval/documents` | `CreateApproval` :85 | Authorize(TenantOnly) + Authorize(TenantOnly) + RequirePermission(APPROVAL, create) | `ApprovalService.cs` | 282 |
| GET `/api/approval/pending` | `GetPending` :106 | Authorize(TenantOnly) + Authorize(TenantOnly) + RequirePermission(APPROVAL, view) | `ApprovalService.cs` | 283 |
| GET `/api/approval/sent` | `GetSent` :119 | Authorize(TenantOnly) + Authorize(TenantOnly) + RequirePermission(APPROVAL, view) | `ApprovalService.cs` | 283 |
| GET `/api/approval/completed` | `GetCompleted` :132 | Authorize(TenantOnly) + Authorize(TenantOnly) + RequirePermission(APPROVAL, view) | `ApprovalService.cs` | 283 |
| GET `/api/approval/documents` | `GetDocuments` :161 | Authorize(TenantOnly) + Authorize(TenantOnly) + RequirePermission(APPROVAL, view) | `ApprovalService.cs` | 283 |
| GET `/api/approval/doc-types` | `GetFilterDocTypes` :192 | Authorize(TenantOnly) + Authorize(TenantOnly) + RequirePermission(APPROVAL, view) | `ApprovalService.cs` | 283 |
| GET `/api/approval/documents/{approvalId}` | `GetDetail` :203 | Authorize(TenantOnly) + Authorize(TenantOnly) + RequirePermission(APPROVAL, view) | `ApprovalService.cs` | 283 |
| POST `/api/approval/documents/{approvalId}/process` | `Process` :216 | Authorize(TenantOnly) + Authorize(TenantOnly) + RequirePermission(APPROVAL, update) | `ApprovalService.cs` | 284 |

### ApprovalLineController — `ApprovalLineController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/approval-lines` | `GetList` :22 | Authorize(TenantAdminOnly) | `ApprovalLineService.cs` | 281 |
| GET `/api/approval-lines/{id}` | `Get` :31 | Authorize(TenantAdminOnly) | `ApprovalLineService.cs` | 281 |
| POST `/api/approval-lines` | `Create` :41 | Authorize(TenantAdminOnly) | `ApprovalLineService.cs` | 281 |
| PUT `/api/approval-lines/{id}` | `Update` :50 | Authorize(TenantAdminOnly) | `ApprovalLineService.cs` | 281 |
| DELETE `/api/approval-lines/{id}` | `Delete` :59 | Authorize(TenantAdminOnly) | `ApprovalLineService.cs` | 281 |

### AuthController — `AuthController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| POST `/api/auth/login` | `Login` :46 | 익명 | `AuthService.cs` · `HitPanApiAuthHandler.cs` | 320 |
| POST `/api/auth/logout` | `Logout` :355 | Authorize | `AuthService.cs` | 320 |
| POST `/api/auth/refresh` | `Refresh` :473 | 익명 | `AuthTokenRefresher.cs` · `HitPanApiAuthHandler.cs` | 288 · 320 |
| POST `/api/auth/verify-password` | `VerifyPassword` :524 | Authorize | `StepUpDialog.razor` | 322 |
| POST `/api/auth/update-consent` | `UpdateConsent` :553 | Authorize(TenantOnly) | `AuthService.cs` · `MainPcRetryCoordinator.cs` | 336 |
| GET `/api/auth/update-status` | `GetUpdateStatus` :677 | Authorize(TenantOnly) | `Sidebar.razor` · `UpdateConsentGate.razor` | 336 |
| GET `/api/auth/update-status-local` | `GetUpdateStatusLocal` :707 | 익명 | `Login.razor` | 336 |
| POST `/api/auth/update-consent-local` | `UpdateConsentLocal` :764 | 익명 | `Login.razor` · `MainPcRetryCoordinator.cs` | 336 |

### BackupController — `BackupController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/backup/settings` | `GetSettings` :34 | Authorize(TenantAdminOnly) | `BackupService.cs` | 332 |
| PUT `/api/backup/settings` | `UpdateSettings` :42 | Authorize(TenantAdminOnly) | `BackupService.cs` | 332 |
| GET `/api/backup/history` | `GetHistory` :50 | Authorize(TenantAdminOnly) | `BackupService.cs` | 332 |
| POST `/api/backup/run` | `RunBackup` :58 | Authorize(TenantAdminOnly) | `BackupService.cs` | 332 |
| POST `/api/backup/restore` | `Restore` :66 | Authorize(TenantAdminOnly) | `BackupService.cs` | 333 |
| GET `/api/backup/restore-history` | `GetRestoreHistory` :74 | Authorize(TenantAdminOnly) | `BackupService.cs` | 333 (컨트롤러) |

### BillingController — `BillingController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/billing/settings` | `GetSettings` :23 | Authorize(TenantAdminOnly) | `BillingService.cs` | 305 |
| PUT `/api/billing/settings` | `UpdateSettings` :32 | Authorize(TenantAdminOnly) | `BillingService.cs` | 305 |
| GET `/api/billing/payment-methods` | `GetPaymentMethods` :42 | Authorize(TenantAdminOnly) | `BillingService.cs` | 305 |
| POST `/api/billing/payment-methods` | `RegisterPaymentMethod` :51 | Authorize(TenantAdminOnly) | `BillingService.cs` | 305 (컨트롤러) |
| POST `/api/billing/payment-methods/{id}/default` | `SetDefault` :61 | Authorize(TenantAdminOnly) | `BillingService.cs` | 305 (컨트롤러) |
| DELETE `/api/billing/payment-methods/{id}` | `DeletePaymentMethod` :70 | Authorize(TenantAdminOnly) | `BillingService.cs` | 305 |
| GET `/api/billing/subscription` | `GetSubscription` :80 | Authorize(TenantAdminOnly) | `BillingService.cs` | 305 |
| GET `/api/billing/invoices` | `GetInvoices` :91 | Authorize(TenantAdminOnly) | `BillingService.cs` | 305 |
| GET `/api/billing/invoices/{id}` | `GetInvoice` :100 | Authorize(TenantAdminOnly) | `BillingService.cs` | 305 |
| POST `/api/billing/invoices/{id}/pay` | `Pay` :110 | Authorize(TenantAdminOnly) | 못 찾음 | 305 |
| POST `/api/billing/invoices/{id}/mark-paid` | `MarkPaid` :119 | Authorize(TenantAdminOnly) | 못 찾음 | 305 |

### BillsCardsBankController — `BillsCardsBankController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/finance/bills` | `ListBills` :29 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, view) | `BillsCardsBankService.cs` | 260 |
| POST `/api/finance/bills` | `CreateBill` :41 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, create) | `BillsCardsBankService.cs` | 260 |
| PUT `/api/finance/bills/{billId}/status` | `UpdateBillStatus` :50 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, update) | `BillsCardsBankService.cs` | 260 |
| GET `/api/finance/card-payments` | `ListCardPayments` :60 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, view) | `BillsCardsBankService.cs` | 260 |
| GET `/api/finance/card-payments/{cardPaymentId}` | `GetCardPayment` :70 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, view) | `BillsCardsBankService.cs` | 260 |
| POST `/api/finance/card-payments` | `CreateCardPayment` :79 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, create) | `BillsCardsBankService.cs` | 260 |
| GET `/api/finance/bank-transactions` | `ListBankTx` :89 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, view) | `BillsCardsBankService.cs` | 260 |
| POST `/api/finance/bank-transactions` | `CreateBankTx` :103 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, create) | `BillsCardsBankService.cs` | 260 |

### BomController — `BomController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/bom` | `GetList` :23 | Authorize(TenantOnly) + RequirePermission(BOM, view) | `BomService.cs` | 047~052 (컨트롤러) |
| GET `/api/bom/by-item/{itemId}` | `GetByItem` :32 | Authorize(TenantOnly) + RequirePermission(BOM, view) | `BomService.cs` | 047~052 (컨트롤러) |
| GET `/api/bom/{id:guid}/auto-order-candidates` | `GetAssembleAutoOrderCandidates` :47 | Authorize(TenantOnly) + RequirePermission(BOM, view) | `BomService.cs` | 047~052 (컨트롤러) |
| GET `/api/bom/{id:guid}` | `Get` :62 | Authorize(TenantOnly) + RequirePermission(BOM, view) | `BomService.cs` | 049 · 050 |
| POST `/api/bom` | `Create` :73 | Authorize(TenantOnly) + RequirePermission(BOM, create) | `BomService.cs` | 048 |
| PUT `/api/bom/{id:guid}` | `Update` :90 | Authorize(TenantOnly) + RequirePermission(BOM, update) | `BomService.cs` | 048 |
| DELETE `/api/bom/{id:guid}` | `Delete` :108 | Authorize(TenantOnly) + RequirePermission(BOM, delete) | `BomService.cs` | 048 |
| POST `/api/bom/{id:guid}/register-item` | `RegisterBomAsItem` :118 | Authorize(TenantOnly) + RequirePermission(BOM, create) | `BomService.cs` | 049 |
| POST `/api/bom/{id:guid}/check-assemble` | `CheckAssemble` :140 | Authorize(TenantOnly) + RequirePermission(BOM, view) | `BomService.cs` | 050 |
| POST `/api/bom/assemble` | `Assemble` :153 | Authorize(TenantOnly) + RequirePermission(BOM, create) | `BomService.cs` | 050 |
| POST `/api/bom/disassemble` | `Disassemble` :173 | Authorize(TenantOnly) + RequirePermission(BOM, create) | `BomService.cs` | 051 |
| GET `/api/bom/alerts` | `GetAlerts` :191 | Authorize(TenantOnly) + RequirePermission(BOM, view) | `BomService.cs` | 052 · 242 |
| POST `/api/bom/alerts/{alertId}/dismiss` | `Dismiss` :200 | Authorize(TenantOnly) + RequirePermission(BOM, update) | `BomService.cs` | 052 |
| POST `/api/bom/alerts/{alertId}/order` | `Order` :217 | Authorize(TenantOnly) + RequirePermission(BOM, create) + PURCHASE_ORDER:create (12-30 · 결함 97) | `BomService.cs` | 052 |

### CertificateController — `CertificateController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/certificates` | `GetAll` :24 | Authorize(TenantOnly) + RequirePermission(CERTIFICATE, view) | `CertificatePage.razor` | 225 |
| GET `/api/certificates/{certId}` | `Get` :33 | Authorize(TenantOnly) + RequirePermission(CERTIFICATE, view) | `CertificatePage.razor` | 225 |
| POST `/api/certificates/upload` | `Upload` :45 | Authorize(TenantOnly) + RequirePermission(CERTIFICATE, create) | `CertificateUploadDialog.razor` | 225 |
| PUT `/api/certificates/{certId}/status` | `UpdateStatus` :86 | Authorize(TenantOnly) + RequirePermission(CERTIFICATE, update) | 못 찾음 | 225 |
| PUT `/api/certificates/{certId}/primary` | `SetPrimary` :97 | Authorize(TenantOnly) + RequirePermission(CERTIFICATE, update) | `CertificatePage.razor` | 225 |
| DELETE `/api/certificates/{certId}` | `Delete` :115 | Authorize(TenantOnly) + RequirePermission(CERTIFICATE, delete) | `CertificatePage.razor` | 225 |

### ChatController — `ChatController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/chat/rooms` | `GetRooms` :49 | Authorize | `ChatService.cs` | 296 |
| POST `/api/chat/rooms` | `CreateRoom` :62 | Authorize | `ChatService.cs` | 296 |
| POST `/api/chat/rooms/{roomId}/leave` | `LeaveRoom` :81 | Authorize | `ChatService.cs` | 296 |
| GET `/api/chat/rooms/{roomId}/messages` | `GetMessages` :94 | Authorize | `ChatService.cs` | 296 |
| POST `/api/chat/rooms/{roomId}/messages` | `SendMessage` :125 | Authorize | `ChatService.cs` | 296 |
| POST `/api/chat/rooms/{roomId}/read` | `MarkRead` :152 | Authorize | `ChatService.cs` | 296 |
| DELETE `/api/chat/messages/{messageId}` | `HideMessage` :168 | ⬛ 닫힘 — 서버에 등록 안 됨(`[NonAction]`) | `ChatService.cs` | 296 |
| GET `/api/chat/employees` | `GetEmployees` :181 | Authorize | `ChatService.cs` | 296 |
| GET `/api/chat/documents` | `GetDocuments` :193 | Authorize | `ChatService.cs` | 296 |
| POST `/api/chat/rooms/{roomId}/files` | `SendFile` :210 | Authorize | `ChatService.cs` | 296 |
| GET `/api/chat/files/{fileId}` | `DownloadFile` :245 | Authorize | `ChatPage.razor` · `ChatPopup.razor` | 296 |
| GET `/api/chat/storage` | `GetStorage` :275 | ⬛ 닫힘 — 서버에 등록 안 됨(`[NonAction]`) | `ChatService.cs` | 296 |
| GET `/api/chat/unread-count` | `GetUnreadCount` :290 | Authorize | `ChatService.cs` | 296 |

### ChatbotController — `ChatbotController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| POST `/api/chatbot/ask` | `Ask` :29 | Authorize(TenantOnly) | `ChatbotService.cs` | 346 |
| POST `/api/chatbot/approve-action` | `ApproveAction` :97 | TenantOnly + DELIVERY:update (12-30 · 결함 97) | `ChatbotService.cs` | 346 |
| POST `/api/chatbot/feedback` | `Feedback` :123 | Authorize(TenantOnly) | `ChatbotService.cs` | 346 |
| GET `/api/chatbot/quota` | `Quota` :144 | Authorize(TenantOnly) | `ChatbotService.cs` | 346 |
| GET `/api/chatbot/usage` | `Usage` :160 | Authorize(TenantOnly) | `ChatbotService.cs` | 346 |
| GET `/api/chatbot/kb` | `SearchKb` :176 | Authorize(TenantOnly) | 못 찾음 | 346 |
| GET `/api/chatbot/kb/popular` | `PopularKb` :196 | Authorize(TenantOnly) | `ChatbotService.cs` | 346 |

### CollectionController — `CollectionController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/collections` | `GetCollections` :30 | Authorize(TenantOnly) + RequirePermission(COLLECTION, view) | `CollectionPaymentService.cs` | 228 (컨트롤러) |
| GET `/api/collections/paged` | `GetCollectionsPaged` :44 | Authorize(TenantOnly) + RequirePermission(COLLECTION, view) | `CollectionPaymentService.cs` | 228 (컨트롤러) |
| POST `/api/collections` | `CreateCollection` :63 | Authorize(TenantOnly) + RequirePermission(COLLECTION, create) | `CollectionPaymentService.cs` | 228 (컨트롤러) |
| DELETE `/api/collections/{id}` | `DeleteCollection` :75 | Authorize(TenantOnly) + RequirePermission(COLLECTION, delete) | `CollectionPaymentService.cs` | 228 (컨트롤러) |
| GET `/api/payments` | `GetPayments` :88 | Authorize(TenantOnly) + RequirePermission(PAYMENT, view) | `CollectionPaymentService.cs` | 253 |
| POST `/api/payments` | `CreatePayment` :99 | Authorize(TenantOnly) + RequirePermission(PAYMENT, create) | `CollectionPaymentService.cs` | 253 |
| DELETE `/api/payments/{id}` | `DeletePayment` :111 | Authorize(TenantOnly) + RequirePermission(PAYMENT, delete) | `CollectionPaymentService.cs` | 253 |
| GET `/api/finance/receivables` | `GetReceivables` :124 | Authorize(TenantOnly) + RequirePermission(COLLECTION, view) | `CollectionPaymentService.cs` | 229 |
| GET `/api/finance/payables` | `GetPayables` :134 | Authorize(TenantOnly) + RequirePermission(PAYMENT, view) | `CollectionPaymentService.cs` | 254 |

### CompanyBootstrapController — `CompanyBootstrapController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| POST `/api/setup/bootstrap` | `Bootstrap` :44 | 익명(클래스) | `LicenseSetupPage.razor` | 348 |
| POST `/api/setup/create-parent` | `CreateParent` :93 | 익명(클래스) | `LicenseSetupPage.razor` | 348 |

### CompanyController — `CompanyController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/company` | `Get` :21 | Authorize | 못 찾음 | 001 (컨트롤러) |
| PUT `/api/company` | `Update` :40 | Authorize + Authorize(TenantAdminOnly) | 못 찾음 | 001 (컨트롤러) |

### CooltimeController — `CooltimeController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| POST `/api/auth/cooltime/continue` | `Continue` :39 | Authorize | `CooltimeScreenRules.cs` | 304 |
| POST `/api/auth/cooltime/logout` | `Logout` :61 | Authorize | `CooltimeScreenRules.cs` | 304 |
| GET `/api/auth/cooltime/state` | `State` :93 | Authorize | `CooltimeScreenRules.cs` | 304 |

### CsRequestController — `CsRequestController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| POST `/api/cs/requests` | `Create` :175 | Authorize | `CsNoticePage.razor` · `CsRequestPage.razor` | 344 |
| GET `/api/cs/requests` | `List` :274 | Authorize | `CsNoticePage.razor` · `CsRequestPage.razor` | 345 |
| GET `/api/cs/requests/{id}/replies` | `Replies` :458 | Authorize | `CsInboxPage.razor` | 344 · 345 (컨트롤러) |
| POST `/api/cs/requests/{id}/rating` | `Rate` :502 | Authorize | `CsInboxPage.razor` | 344 · 345 (컨트롤러) |
| GET `/api/cs/replies/unread-count` | `UnreadCount` :651 | Authorize | `CsReplyBadge.razor` · `Sidebar.razor` | 345 |
| POST `/api/cs/replies/{id}/read` | `MarkRead` :680 | Authorize | `CsInboxPage.razor` | 344 · 345 (컨트롤러) |

### DataResetController — `DataResetController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| POST `/api/data-reset` | `ResetAll` :46 | Authorize(TenantAdminOnly) | `DataResetService.cs` · `MainPcRetryCoordinator.cs` | 334 |

### DeliveryBatchController — `DeliveryBatchController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| POST `/api/delivery/batch` | `BatchSave` :21 | TenantOnly + DELIVERY:create (12-30 · 결함 97) | 못 찾음 | 230 |

### DepartmentController — `DepartmentController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/departments` | `GetList` :38 | Authorize(TenantOnly) + Authorize(TenantOnly) | `DepartmentService.cs` | 024 · 286 |
| POST `/api/departments` | `Create` :49 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `DepartmentService.cs` | 286 |
| PUT `/api/departments/{id}` | `Update` :69 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `DepartmentService.cs` | 286 |
| DELETE `/api/departments/{id}` | `Delete` :90 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `DepartmentService.cs` | 286 |

### DeviceController — `DeviceController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/devices` | `GetAll` :39 | Authorize(TenantOnly) | `DeviceAuthGate.razor` · `DeviceManagePage.razor` | 325 |
| GET `/api/devices/admin-contact` | `GetAdminContact` :75 | Authorize(TenantOnly) | 못 찾음 | 325 |
| GET `/api/devices/is-main-pc` | `IsMainPc` :115 | Authorize(TenantOnly) | `MainPcOnly.razor` · `MdbMigration.razor` | 327 |
| GET `/api/devices/gate-status` | `GateStatus` :144 | Authorize(TenantOnly) | `DeviceAuthGate.razor` | 325 |
| POST `/api/devices/revoke/{id}` | `Revoke` :194 | Authorize(TenantOnly) | 못 찾음 | 015 · 325 |
| POST `/api/devices/approve/{id}` | `Approve` :223 | Authorize(TenantOnly) | `DeviceAuthGate.razor` | 015 · 325 |
| POST `/api/devices/reject/{id}` | `Reject` :266 | Authorize(TenantOnly) | 못 찾음 | 015 · 325 |
| POST `/api/devices/mobile-token` | `IssueMobileToken` :298 | ⬛ 닫힘 — 서버에 등록 안 됨(`[NonAction]`) | 못 찾음 | 015 · 328 |
| POST `/api/devices/mobile-register` | `RegisterMobile` :337 | ⬛ 닫힘 — 서버에 등록 안 됨(`[NonAction]`) | `MobileDeviceRegisterPage.razor` | 015 · 328 |
| POST `/api/devices/verify-key` | `VerifyKey` :383 | Authorize(TenantOnly) | `DeviceAuthGate.razor` | 325 |
| POST `/api/devices/reissue-key/{id}` | `ReissueKey` :444 | Authorize(TenantOnly) | `DeviceAuthGate.razor` | 015 · 325 |
| POST `/api/devices/mainpc-challenge` | `IssueMainPcChallenge` :528 | Authorize(TenantOnly) | `MainPcGate.razor` · `MainPcProofRunner.cs` · `MainPcRetryCoordinator.cs` | 327 |
| POST `/api/devices/mainpc-proof` | `ConfirmMainPcLocal` :568 | 익명 | 못 찾음 | 327 |
| POST `/api/devices/mainpc-verify` | `VerifyMainPc` :587 | Authorize(TenantOnly) | `MainPcProofRunner.cs` · `MainPcRetryCoordinator.cs` | 327 |
| POST `/api/devices/mainpc-register` | `RegisterMainPc` :622 | Authorize(TenantOnly) | `MainPcGate.razor` | 327 |

### DocumentController — `DocumentController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| POST `/api/documents/{type}/{id}/download-token` | `IssueDownloadToken` :54 | Authorize | `DocumentService.cs` | 218 |
| GET `/api/documents/{type}/{id}/excel` | `DownloadExcel` :97 | 익명 | 못 찾음 | 218 |
| GET `/api/documents/{type}/{id}/pdf` | `DownloadPdf` :149 | 익명 | 못 찾음 | 218 |
| POST `/api/documents/import/excel` | `ImportExcel` :220 | Authorize + Authorize | `ExcelImportPage.razor` | 217 |
| POST `/api/documents/import/confirm` | `ConfirmImport` :241 | Authorize + Authorize | `ExcelImportPage.razor` | 217 |
| POST `/api/documents/{type}/{id}/preview-pdf` | `PreviewPdf` :818 | Authorize + Authorize | `DocumentPrintPreviewDialog.razor` · `RenderedPdfDownload.cs` | 218 |
| GET `/api/documents/{type}/print-notice` | `PrintNotice` :877 | Authorize + Authorize | `DocumentPrintPreviewDialog.razor` · `RenderedPdfDownload.cs` | 218 |

### ESignController — `ESignController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/esign` | `GetList` :27 | Authorize(TenantOnly) | `ESignService.cs` | 300 |
| GET `/api/esign/{id}` | `Get` :41 | Authorize(TenantOnly) | `ESignService.cs` | 300 |
| POST `/api/esign/sign` | `Sign` :53 | Authorize(TenantOnly) | `ESignService.cs` | 300 |
| POST `/api/esign/{id}/void` | `Void` :78 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `ESignService.cs` | 300 |

### EmailController — `EmailController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/email/settings` | `GetSettings` :27 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `EmailClientService.cs` | 021 |
| PUT `/api/email/settings` | `UpdateSettings` :36 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `EmailClientService.cs` | 021 |
| POST `/api/email/settings/test` | `TestSmtp` :45 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `EmailClientService.cs` | 021 |
| POST `/api/email/send` | `Send` :53 | Authorize(TenantOnly) | `EmailClientService.cs` | 219 |
| GET `/api/email/history` | `GetHistory` :61 | Authorize(TenantOnly) | `EmailClientService.cs` | 219 |
| GET `/api/email/preview-pdf` | `PreviewPdf` :91 | Authorize(TenantOnly) | `EmailClientService.cs` | 219 |
| GET `/api/email/partner-email` | `GetPartnerEmail` :108 | Authorize(TenantOnly) | `EmailClientService.cs` | 219 |

### EmployeeController — `EmployeeController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/employees` | `GetList` :44 | Authorize(TenantOnly) + Authorize(TenantOnly) + RequirePermission(HR, view) | `EmployeeService.cs` | 011 |
| GET `/api/employees/departments` | `GetDepartments` :88 | Authorize(TenantOnly) + Authorize(TenantOnly) | `EmployeeService.cs` | 011 |
| GET `/api/employees/approver-candidates` | `GetApproverCandidates` :123 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `EmployeeService.cs` | 011 |
| GET `/api/employees/{id}` | `Get` :137 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `EmployeeService.cs` | 011 · 012 · 013 |
| POST `/api/employees` | `Create` :156 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `EmployeeService.cs` | 011 (컨트롤러) |
| PUT `/api/employees/{id}` | `Update` :170 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `EmployeeService.cs` | 011 · 012 · 013 |
| DELETE `/api/employees/{id}` | `Delete` :184 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `EmployeeService.cs` | 012 |
| GET `/api/employees/{id}/resign-precheck` | `ResignPrecheck` :202 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `EmployeeService.cs` | 012 |
| POST `/api/employees/{id}/resign` | `Resign` :225 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `EmployeeService.cs` | 012 |
| PUT `/api/employees/{id}/annual-leave` | `UpdateAnnualLeave` :248 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `EmployeeService.cs` | 013 |

### FaxController — `FaxController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/fax/settings` | `GetSettings` :24 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `FaxClientService.cs` | 220 |
| PUT `/api/fax/settings` | `UpdateSettings` :33 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `FaxClientService.cs` | 220 |
| POST `/api/fax/settings/test` | `TestConnection` :42 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `FaxClientService.cs` | 220 |
| POST `/api/fax/send` | `Send` :55 | Authorize(TenantOnly) | `FaxClientService.cs` | 220 |
| GET `/api/fax/history` | `GetHistory` :63 | Authorize(TenantOnly) | `FaxClientService.cs` | 220 |

### FinanceController — `FinanceController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/finance/cashbook` | `GetCashbook` :25 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, view) | `FinanceService.cs` | 255 |
| POST `/api/finance/cashbook` | `CreateCashbook` :34 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, create) | `FinanceService.cs` | 255 |
| DELETE `/api/finance/cashbook/{id}` | `DeleteCashbook` :45 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, delete) | `FinanceService.cs` | 255 |
| GET `/api/finance/purchase-sales-ledger` | `GetPurchaseSalesLedger` :57 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, view) | `FinanceService.cs` | 255 · 256 |
| GET `/api/finance/vat` | `GetVat` :68 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, view) | `FinanceService.cs` | 257 |
| GET `/api/finance/expenses` | `GetExpenses` :81 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, view) | `FinanceService.cs` | 258 |
| POST `/api/finance/expenses` | `CreateExpense` :91 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, create) | `FinanceService.cs` | 258 |
| POST `/api/finance/expenses/{id}/process` | `ProcessExpense` :106 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, update) | `FinanceService.cs` | 255 · 258 |
| GET `/api/finance/integrity-check` | `CheckIntegrity` :119 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, view) | `IntegrityCheckPage.razor.cs` | 252 · 256 |
| GET `/api/finance/profit` | `GetProfit` :130 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, view) | `FinanceService.cs` | 259 |
| GET `/api/finance/dashboard` | `GetDashboard` :143 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, view) | `Dashboard.razor` | 240 |
| GET `/api/finance/trial-balance` | `GetTrialBalance` :162 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, view) | `AccountService.cs` | 250 |
| GET `/api/finance/accounts` | `GetAccounts` :172 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, view) | `AccountService.cs` | 263 |
| POST `/api/finance/accounts` | `CreateAccount` :181 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, create) | `AccountService.cs` | 263 |
| PUT `/api/finance/accounts/{code}` | `UpdateAccount` :191 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, update) | `AccountService.cs` | 263 |
| DELETE `/api/finance/accounts/{code}` | `DeleteAccount` :201 | Authorize(TenantOnly) + RequirePermission(ACCOUNTING, delete) | `AccountService.cs` | 257 · 263 |

### FormTemplateController — `FormTemplateController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/settings/form-templates` | `List` :25 | Authorize | `FormTemplateEditorDialog.razor` · `FormTemplatesPage.razor` | 020 (컨트롤러) |
| GET `/api/settings/form-templates/default/{formType}` | `GetDefault` :35 | Authorize | `FormTemplateEditorDialog.razor` | 020 (컨트롤러) |
| POST `/api/settings/form-templates` | `Create` :47 | Authorize + Authorize(역할 system_admin,tenant_admin) | `FormTemplateEditorDialog.razor` · `FormTemplatesPage.razor` | 020 |
| PUT `/api/settings/form-templates/{templateId}` | `Update` :66 | Authorize + Authorize(역할 system_admin,tenant_admin) | `FormTemplateEditorDialog.razor` · `FormTemplatesPage.razor` | 020 (컨트롤러) |
| POST `/api/settings/form-templates/{templateId}/y-template` | `CreateYTemplate` :94 | Authorize + Authorize(역할 system_admin,tenant_admin) | `FormTemplateEditorDialog.razor` | 020 (컨트롤러) |
| DELETE `/api/settings/form-templates/{templateId}` | `Deactivate` :113 | Authorize + Authorize(역할 system_admin,tenant_admin) | `FormTemplateEditorDialog.razor` · `FormTemplatesPage.razor` | 020 (컨트롤러) |
| POST `/api/settings/form-templates/seed-defaults` | `SeedDefaults` :124 | Authorize + Authorize(역할 system_admin,tenant_admin) | `FormTemplatesPage.razor` | 020 (컨트롤러) |
| POST `/api/settings/form-templates/preview-pdf` | `PreviewPdf` :156 | Authorize + Authorize(역할 system_admin,tenant_admin) | `FormTemplateEditorDialog.razor` | 020 (컨트롤러) |
| POST `/api/settings/form-templates/background` | `UploadBackground` :207 | Authorize + Authorize(역할 system_admin,tenant_admin) | `FormTemplateEditorDialog.razor` | 020 (컨트롤러) |
| DELETE `/api/settings/form-templates/background` | `DeleteBackground` :238 | Authorize + Authorize(역할 system_admin,tenant_admin) | `FormTemplateEditorDialog.razor` | 020 (컨트롤러) |

### GridExportController — `GridExportController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| POST `/api/export/excel` | `ExportExcel` :60 | Authorize | `GridExportService.cs` | 033 · 243 |

### HealthController — `HealthController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/health` | `Get` :34 | 익명(클래스) | 못 찾음 | 343 |

### HrController — `HrController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/hr/attendance` | `GetAttendance` :22 | Authorize(TenantOnly) + RequirePermission(HR, view) | `HrService.cs` | 288 |
| POST `/api/hr/check-in` | `CheckIn` :35 | Authorize(TenantOnly) + RequirePermission(HR, create) | `HrService.cs` | 288 |
| POST `/api/hr/check-out` | `CheckOut` :46 | Authorize(TenantOnly) + RequirePermission(HR, update) | `HrService.cs` | 288 |
| POST `/api/hr/attendance/proxy/check-in` | `CheckInProxy` :72 | Authorize(TenantOnly) + RequirePermission(HR_PROXY, create) | `HrService.cs` | 289 |
| POST `/api/hr/attendance/proxy/check-out` | `CheckOutProxy` :86 | Authorize(TenantOnly) + RequirePermission(HR_PROXY, update) | `HrService.cs` | 289 |
| PUT `/api/hr/attendance/{attendanceId}/check-out` | `EditCheckOut` :106 | Authorize(TenantOnly) + RequirePermission(HR_PROXY, update) | `HrService.cs` | 289 |
| GET `/api/hr/attendance/{attendanceId}/history` | `GetCheckOutHistory` :124 | Authorize(TenantOnly) + RequirePermission(HR, view) | `HrService.cs` | 289 |
| GET `/api/hr/overtime` | `GetOvertime` :137 | Authorize(TenantOnly) + RequirePermission(HR, view) | `HrService.cs` | 290 |
| POST `/api/hr/overtime` | `CreateOvertime` :146 | Authorize(TenantOnly) + RequirePermission(HR, create) | `HrService.cs` | 289 · 290 |
| POST `/api/hr/overtime/{id}/approve` | `ApproveOvertime` :158 | Authorize(TenantOnly) + RequirePermission(HR, update) | `HrService.cs` | 290 |
| GET `/api/hr/expense-requests` | `GetHrExpenses` :205 | Authorize(TenantOnly) + RequirePermission(HR, view) | `HrService.cs` | 295 |
| POST `/api/hr/expense-requests` | `CreateHrExpense` :230 | Authorize(TenantOnly) + RequirePermission(HR, create) | `HrService.cs` | 295 |

### InstallController — `InstallController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| POST `/api/install/provision-tunnel` | `ProvisionTunnel` :33 | 익명 | 못 찾음 | 349 |

### ItemController — `ItemController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/items` | `GetList` :26 | Authorize(TenantOnly) | `ItemMasterService.cs` | 040 |
| GET `/api/items/groups` | `GetGroups` :45 | Authorize(TenantOnly) | 못 찾음 | 043 |
| GET `/api/items/{id}/special-prices` | `GetSpecialPrices` :60 | Authorize(TenantOnly) + RequirePermission(ITEM, view) | `ItemMasterService.cs` | 045 |
| PUT `/api/items/{id}/special-prices` | `UpsertSpecialPrice` :75 | Authorize(TenantOnly) + RequirePermission(ITEM, update) | `ItemMasterService.cs` | 045 |
| DELETE `/api/items/{id}/special-prices/{priceId}` | `DeleteSpecialPrice` :90 | Authorize(TenantOnly) + RequirePermission(ITEM, delete) | `ItemMasterService.cs` | 045 |
| GET `/api/items/{id}` | `Get` :106 | Authorize(TenantOnly) + RequirePermission(ITEM, view) | `ItemMasterService.cs` | 040 |
| POST `/api/items` | `Create` :126 | Authorize(TenantOnly) + RequirePermission(ITEM, create) | `ItemMasterService.cs` | 041 |
| PUT `/api/items/{id}` | `Update` :148 | Authorize(TenantOnly) + RequirePermission(ITEM, update) | `ItemMasterService.cs` | 041 |
| DELETE `/api/items/{id}` | `Delete` :170 | Authorize(TenantOnly) + RequirePermission(ITEM, delete) | `ItemMasterService.cs` | 042 |

### ItemSpecController — `ItemSpecController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/items/{itemId}/specs` | `Get` :30 | Authorize(TenantOnly) | `ItemSpecAutocomplete.razor` · `ItemSpecManager.razor` | 044 (컨트롤러) |
| POST `/api/items/{itemId}/specs` | `Create` :42 | Authorize(TenantOnly) + RequirePermission(ITEM, create) | `ItemSpecAutocomplete.razor` · `ItemSpecManager.razor` | 044 (컨트롤러) |
| PUT `/api/items/{itemId}/specs/{specId}` | `Update` :62 | Authorize(TenantOnly) + RequirePermission(ITEM, update) | `ItemSpecManager.razor` | 044 (컨트롤러) |
| DELETE `/api/items/{itemId}/specs/{specId}` | `Deactivate` :86 | Authorize(TenantOnly) + RequirePermission(ITEM, delete) | `ItemSpecManager.razor` | 044 (컨트롤러) |

### LaborContractController — `LaborContractController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/labor-contracts` | `GetList` :28 | Authorize(TenantOnly) | `LaborContractService.cs` | 300 |
| GET `/api/labor-contracts/{id}` | `Get` :42 | Authorize(TenantOnly) | `LaborContractService.cs` | 300 |
| POST `/api/labor-contracts` | `Create` :55 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `LaborContractService.cs` | 300 |
| POST `/api/labor-contracts/{id}/send` | `Send` :75 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `LaborContractService.cs` | 300 |
| POST `/api/labor-contracts/{id}/sign` | `AttachSignature` :94 | Authorize(TenantOnly) | `LaborContractService.cs` | 300 |

### LeaveRequestController — `LeaveRequestController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/leave-requests` | `GetList` :31 | Authorize | `LeaveRequestService.cs` | 291 |
| GET `/api/leave-requests/calendar` | `GetCalendar` :67 | Authorize + RequirePermission(HR, view) | `LeaveRequestService.cs` | 291 |
| POST `/api/leave-requests` | `Create` :84 | Authorize | `LeaveRequestService.cs` | 291 |
| POST `/api/leave-requests/{id}/approve` | `Approve` :116 | Authorize + Authorize(TenantAdminOnly) | `LeaveRequestService.cs` | 291 |
| POST `/api/leave-requests/{id}/reject` | `Reject` :139 | Authorize + Authorize(TenantAdminOnly) | `LeaveRequestService.cs` | 291 |

### LegacyUnpostedDocumentsController — `LegacyUnpostedDocumentsController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/migration/legacy-unposted` | `GetList` :32 | Authorize(TenantAdminOnly) | `LegacyUnpostedDocumentsPage.razor` | 330 |
| GET `/api/migration/legacy-unposted/{docId}` | `GetDetail` :63 | Authorize(TenantAdminOnly) | `LegacyUnpostedDocumentsPage.razor` | 330 |

### LocalRollbackController — `LocalRollbackController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/system/local-rollback` | `GetStatus` :31 | Authorize(TenantAdminOnly) | `LocalSwapUiText.cs` | 338 (컨트롤러) |
| POST `/api/system/local-rollback` | `Start` :40 | Authorize(TenantAdminOnly) | `LocalSwapUiText.cs` | 338 (컨트롤러) |

### LogController — `LogController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/logs/audit-trail` | `GetAuditTrail` :29 | Authorize(TenantAdminOnly) | 못 찾음 | 335 |
| GET `/api/logs/api-requests` | `GetApiRequests` :66 | Authorize(TenantAdminOnly) | 못 찾음 | 335 |

### ManualUpdateController — `ManualUpdateController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/manual-update/check` | `Check` :36 | Authorize(TenantAdminOnly) | `LocalSwapUiText.cs` | 337 (컨트롤러) |
| POST `/api/manual-update/apply` | `Apply` :45 | Authorize(TenantAdminOnly) | `LocalSwapUiText.cs` | 337 (컨트롤러) |
| GET `/api/manual-update/status` | `Status` :58 | Authorize(TenantAdminOnly) | `LocalSwapUiText.cs` | 337 (컨트롤러) |

### MigrationController — `MigrationController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| POST `/api/migration/legacy-mdb/preview` | `PreviewLegacyMdb` :69 | Authorize(TenantAdminOnly) | `MdbMigration.razor` | 329 |
| POST `/api/migration/legacy-mdb/reconcile` | `ReconcileLegacyMdb` :151 | Authorize(TenantAdminOnly) | `MdbMigration.razor` | 329 |
| POST `/api/migration/legacy-mdb` | `MigrateLegacyMdb` :226 | Authorize(TenantAdminOnly) | 못 찾음 | 329 (컨트롤러) |
| POST `/api/migration/legacy-mdb/start` | `StartMigrationJob` :301 | Authorize(TenantAdminOnly) | `MdbMigration.razor` | 329 |
| POST `/api/migration/legacy-mdb/{jobId}/continue` | `ContinueMigrationJob` :345 | Authorize(TenantAdminOnly) | `MdbMigration.razor` | 329 (컨트롤러) |
| GET `/api/migration/legacy-mdb/current` | `GetCurrentMigrationJob` :389 | Authorize(TenantAdminOnly) | `MdbMigration.razor` | 329 (컨트롤러) |
| GET `/api/migration/legacy-mdb/browse` | `BrowseFolders` :439 | Authorize(TenantAdminOnly) | `MdbFolderBrowseDialog.razor` | 329 |
| GET `/api/migration/legacy-mdb/overwrite-impact` | `GetOverwriteImpact` :594 | Authorize(TenantAdminOnly) | `MdbMigration.razor` | 329 (컨트롤러) |
| GET `/api/migration/legacy-mdb/status/{jobId}` | `GetMigrationJobStatus` :854 | Authorize(TenantAdminOnly) | `MdbMigration.razor` | 329 (컨트롤러) |

### MonthlyClosingController — `MonthlyClosingController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/monthly-closing` | `GetStatus` :25 | Authorize(TenantOnly) + Authorize(TenantOnly) + RequirePermission(MONTHLY_CLOSING, view) | `MonthlyClosingService.cs` | 264 |
| POST `/api/monthly-closing/close` | `Close` :35 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `MonthlyClosingService.cs` | 264 |
| POST `/api/monthly-closing/reopen` | `Reopen` :47 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `MonthlyClosingService.cs` | 264 |
| GET `/api/monthly-closing/check` | `Check` :60 | Authorize(TenantOnly) + Authorize(TenantOnly) + RequirePermission(MONTHLY_CLOSING, view) | 못 찾음 | 264 |

### PartnerController — `PartnerController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/partners` | `GetList` :50 | Authorize + Authorize(TenantOnly) · 잔액 칸은 COLLECTION 보기만(DC-753) | `PartnerMasterService.cs` · `SpecialPriceService.cs` | 030 |
| GET `/api/partners/paged` | `GetListPaged` :69 | Authorize + Authorize(TenantOnly) · 잔액 칸은 COLLECTION 보기만(DC-753) | `PartnerMasterService.cs` | 030 |
| GET `/api/partners/search` | `SearchPartners` :87 | TenantOnly (12-30 · 결함 97) | `DeliveryService.cs` | 030 · 035 |
| GET `/api/partners/{id}` | `GetDetail` :101 | Authorize + Authorize(TenantOnly) · 잔액 칸은 COLLECTION 보기만(DC-753) | `PartnerMasterService.cs` · `PriceHintService.cs` | 030 |
| POST `/api/partners` | `Create` :121 | Authorize + Authorize(TenantAdminOnly) | `PartnerMasterService.cs` · `SpecialPriceService.cs` | 031 |
| PUT `/api/partners/{id}` | `Update` :142 | Authorize + Authorize(TenantAdminOnly) | `PartnerMasterService.cs` · `PriceHintService.cs` | 031 |
| DELETE `/api/partners/{id}` | `Delete` :163 | Authorize + Authorize(TenantAdminOnly) | `PartnerMasterService.cs` · `PriceHintService.cs` | 032 |
| GET `/api/partners/{id}/master-special-prices` | `GetMasterSpecialPrices` :177 | TenantOnly + ANY(전표 다섯 view 또는 PARTNER:update 또는 PARTNER:delete) (12-30 · 결함 97) | 못 찾음 | 036 |
| POST `/api/partners/{id}/master-special-prices` | `UpsertMasterSpecialPrice` :191 | Authorize + Authorize(TenantAdminOnly) | 못 찾음 | 035 · 036 |
| DELETE `/api/partners/master-special-prices/{priceId}` | `DeleteMasterSpecialPrice` :205 | Authorize + Authorize(TenantAdminOnly) | 못 찾음 | 036 |
| GET `/api/partners/aging` | `GetAging` :223 | Authorize + Authorize(TenantOnly) + RequirePermission(COLLECTION, view) | `PartnerMasterService.cs` | 039 |
| GET `/api/partners/{id}/balance` | `GetBalance` :269 | TenantOnly + COLLECTION:view 그리고 PAYMENT:view (12-29 · 결함 8) | 못 찾음 | 039 |
| GET `/api/partners/{id}/special-prices` | `GetSpecialPrices` :285 | TenantOnly + ANY(전표 다섯 view 또는 PARTNER:update 또는 PARTNER:delete) (12-30 · 결함 97) | 못 찾음 | 035 |
| POST `/api/partners/{id}/special-prices` | `UpsertSpecialPrice` :304 | TenantOnly + PARTNER:update (12-30 · 결함 97) | 못 찾음 | 035 |
| GET `/api/partners/{id}/price-hint/{itemId}` | `GetPriceHint` :335 | TenantOnly + ANY(전표 다섯 view) (12-30 · 결함 97) | 못 찾음 | 037 |
| DELETE `/api/partners/{id}/special-prices/{itemId}` | `DeleteSpecialPrice` :356 | TenantOnly + PARTNER:delete (12-30 · 결함 97) | 못 찾음 | 035 |

### PayrollController — `PayrollController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/payroll/slips` | `GetSlips` :120 | Authorize | `PayrollService.cs` | 267 · 270 |
| GET `/api/payroll/slips/{slipId}` | `GetSlip` :142 | Authorize | `PayrollService.cs` | 267 · 270 |
| GET `/api/payroll/context` | `GetContext` :173 | Authorize + RequirePermission(Menu, view) | `PayrollService.cs` | 267 |
| POST `/api/payroll/slips` | `SaveSlip` :187 | Authorize + RequirePermission(Menu, create) | `PayrollService.cs` | 267 |
| POST `/api/payroll/slips/{slipId}/confirm` | `ConfirmSlip` :208 | Authorize + RequirePermission(Menu, update) | `PayrollService.cs` | 267 |
| POST `/api/payroll/slips/{slipId}/pay` | `MarkPaid` :227 | Authorize + RequirePermission(Menu, update) | `PayrollService.cs` | 267 · 269 |
| POST `/api/payroll/slips/{slipId}/cancel` | `CancelSlip` :248 | Authorize + RequirePermission(Menu, delete) | `PayrollService.cs` | 267 · 269 |
| GET `/api/payroll/severance` | `GetSeverance` :276 | Authorize | `PayrollService.cs` | 268 |
| POST `/api/payroll/severance` | `SaveSeverance` :291 | Authorize + RequirePermission(Menu, create) | `PayrollService.cs` | 268 |
| POST `/api/payroll/severance/{severanceId}/confirm` | `ConfirmSeverance` :312 | Authorize + RequirePermission(Menu, update) | `PayrollService.cs` | 268 |
| GET `/api/payroll/codes` | `Codes` :332 | Authorize + RequirePermission(Menu, view) | 못 찾음 | 267 |
| GET `/api/payroll/slips/{slipId}/pdf` | `GetSlipPdf` :376 | Authorize | `PayrollService.cs` | 269 · 270 |
| GET `/api/payroll/slips/send-mail/preview` | `GetSendMailPreview` :426 | Authorize + RequirePermission(Menu, update) | `PayrollService.cs` | 269 |
| POST `/api/payroll/slips/send-mail` | `SendMail` :451 | Authorize + RequirePermission(Menu, update) | `PayrollService.cs` | 269 |

### PermissionController — `PermissionController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/permissions` | `GetAll` :21 | Authorize(TenantAdminOnly) | `PermissionService.cs` | 009 (컨트롤러) |
| GET `/api/permissions/{userId}` | `Get` :33 | Authorize(TenantAdminOnly) | `PermissionService.cs` | 009 (컨트롤러) |
| POST `/api/permissions` | `Save` :51 | Authorize(TenantAdminOnly) | `PermissionService.cs` | 009 (컨트롤러) |

### PositionController — `PositionController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/positions` | `GetList` :28 | Authorize(TenantOnly) + Authorize(TenantOnly) | `PositionService.cs` | 014 |
| POST `/api/positions` | `Create` :38 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `PositionService.cs` | 014 (컨트롤러) |
| PUT `/api/positions/{id}` | `Update` :48 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `PositionService.cs` | 014 (컨트롤러) |
| DELETE `/api/positions/{id}` | `Delete` :58 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `PositionService.cs` | 014 (컨트롤러) |

### PurchaseController — `PurchaseController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/purchase/orders` | `GetOrders` :22 | Authorize(PurchaseOnly) | `DeliveryService.cs` · `PurchaseOrderPage.razor.cs` | 070 |
| POST `/api/purchase/orders` | `CreateOrder` :36 | Authorize(PurchaseOnly) | `DeliveryService.cs` · `PurchaseOrderPage.razor.cs` | 070 |
| GET `/api/purchase/orders/{id}` | `GetOrder` :46 | Authorize(PurchaseOnly) | `DeliveryService.cs` · `PurchaseOrderPage.razor.cs` | 070 |
| DELETE `/api/purchase/orders/{id}` | `DeleteOrder` :57 | Authorize(PurchaseOnly) | `DeliveryService.cs` · `PurchaseOrderPage.razor.cs` | 070 |
| GET `/api/purchase/returns/reasons` | `GetPurchaseReturnReasons` :80 | Authorize(PurchaseOnly) | `PurchaseReturnGrid.razor` | 070 |
| GET `/api/purchase/returns/{id}` | `GetReturn` :90 | Authorize(PurchaseOnly) | `DeliveryService.cs` | 070 |
| POST `/api/purchase/orders/{id}/convert-to-receipt` | `ConvertOrderToReceipt` :101 | Authorize(PurchaseOnly) | `DeliveryService.cs` | 070 · 076 |
| GET `/api/purchase/receipts` | `GetReceipts` :118 | Authorize(PurchaseOnly) | `DeliveryService.cs` · `PurchaseReceiptPage.razor.cs` | 076 · 079 |
| GET `/api/purchase/returns` | `GetReturns` :136 | Authorize(PurchaseOnly) | `DeliveryService.cs` · `ReturnPage.razor.cs` · `SalesReturnPage.razor.cs` | 076 · 079 |
| POST `/api/purchase/returns/{id}/confirm` | `ConfirmReturn` :147 | Authorize(PurchaseOnly) | `DeliveryService.cs` | 076 · 084 |
| POST `/api/purchase/returns/{id}/cancel` | `CancelReturn` :165 | Authorize(PurchaseOnly) | `DeliveryService.cs` | 076 · 084 · 085 |
| DELETE `/api/purchase/returns/{id}` | `DeleteReturn` :182 | Authorize(PurchaseOnly) | `DeliveryService.cs` | 076 · 085 |
| POST `/api/purchase/returns` | `CreateReturn` :199 | Authorize(PurchaseOnly) | `DeliveryService.cs` · `ReturnPage.razor.cs` · `SalesReturnPage.razor.cs` | 076 · 079 |
| PUT `/api/purchase/returns/{id}` | `UpdateReturn` :216 | Authorize(PurchaseOnly) | `DeliveryService.cs` | 079 |
| POST `/api/purchase/receipts/{id}/convert-to-return` | `ConvertReceiptToReturn` :232 | Authorize(PurchaseOnly) | `DeliveryService.cs` | 079 |
| POST `/api/purchase/receipts` | `CreateReceipt` :248 | Authorize(PurchaseOnly) | `DeliveryService.cs` · `PurchaseReceiptPage.razor.cs` | 076 · 079 |
| GET `/api/purchase/receipts/{id}` | `GetReceipt` :258 | Authorize(PurchaseOnly) | `DeliveryService.cs` · `PurchaseReceiptList.razor.cs` · `PurchaseReceiptPage.razor.cs` | 079 |
| DELETE `/api/purchase/receipts/{id}` | `DeleteReceipt` :269 | Authorize(PurchaseOnly) | `DeliveryService.cs` · `PurchaseReceiptList.razor.cs` · `PurchaseReceiptPage.razor.cs` | 079 |
| POST `/api/purchase/receipts/{id}/confirm` | `ConfirmReceipt` :286 | Authorize(PurchaseOnly) | `PurchaseReceiptList.razor.cs` · `PurchaseReceiptPage.razor.cs` | 079 |

### QuotationController — `QuotationController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/quotations` | `GetList` :38 | TenantOnly + QUOTATION:view (12-30 · 결함 97) | `QuotationService.cs` | 200 (컨트롤러) |
| GET `/api/quotations/{id}` | `Get` :62 | TenantOnly + QUOTATION:view (12-30 · 결함 97) | `QuotationService.cs` | 201 |
| POST `/api/quotations` | `Create` :86 | TenantOnly + QUOTATION:create (12-30 · 결함 97) | `QuotationService.cs` | 200 (컨트롤러) |
| PUT `/api/quotations/{id}` | `Update` :106 | TenantOnly + QUOTATION:update (12-30 · 결함 97) | `QuotationService.cs` | 201 |
| DELETE `/api/quotations/{id}` | `Delete` :125 | TenantOnly + QUOTATION:delete (12-30 · 결함 97) | `QuotationService.cs` | 201 |
| POST `/api/quotations/{id}/convert` | `ConvertToSalesOrder` :144 | TenantOnly + SALES_ORDER:create (12-30 · 결함 97) | `QuotationService.cs` | 201 |

### ReportController — `ReportController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/reports/quotations` | `GetQuotationReport` :24 | TenantOnly + QUOTATION:view (12-30 · 결함 97) | `QuotationStatusPage.razor` | 202 · 294 |
| GET `/api/reports/sales-orders` | `GetSalesOrderReport` :47 | TenantOnly + SALES_ORDER:view (12-30 · 결함 97) | `SalesOrderStatusPage.razor` | 205 |
| GET `/api/reports/sales` | `GetSalesReport` :70 | TenantOnly + DELIVERY:view (12-30 · 결함 97) | `SalesSummaryPage.razor` | 213 · 294 |
| GET `/api/reports/purchase-orders` | `GetPurchaseOrderReport` :93 | Authorize + Authorize(TenantOnly) | `PurchaseOrderStatusPage.razor` | 075 |
| GET `/api/reports/purchases` | `GetPurchaseReport` :116 | Authorize + Authorize(TenantOnly) | `PurchaseStatusPage.razor` | 088 |
| GET `/api/reports/returns` | `GetReturnReport` :139 | Authorize + Authorize(TenantOnly) | `ReturnStatusPage.razor` | 089 |
| GET `/api/reports/sales-returns` | `GetSalesReturnReport` :167 | TenantOnly + DELIVERY:view (12-30 · 결함 97) | `SalesReturnStatusPage.razor` | 212 |
| GET `/api/reports/sales-ranking` | `GetSalesRanking` :189 | TenantOnly + DELIVERY:view (12-30 · 결함 97) | `SalesRankingPage.razor` | 213 |
| GET `/api/reports/sales-profitability` | `GetSalesProfitability` :217 | ⬛ 닫힘 — 서버에 등록 안 됨(`[NonAction]`) | `SalesProfitabilityPage.razor` | 215 · 294 |
| GET `/api/reports/sales-statistics` | `GetSalesStatistics` :240 | TenantOnly + DELIVERY:view (12-30 · 결함 97) | `SalesStatisticsPage.razor` | 213 |
| GET `/api/reports/purchase-ranking` | `GetPurchaseRanking` :263 | Authorize + Authorize(TenantOnly) | `PurchaseRankingPage.razor` | 088 · 089 (컨트롤러) |
| GET `/api/reports/purchase-statistics` | `GetPurchaseStatistics` :286 | Authorize + Authorize(TenantOnly) | `PurchaseStatisticsPage.razor` | 088 · 089 (컨트롤러) |
| GET `/api/reports/stock-ledger` | `GetStockLedger` :309 | TenantOnly + STOCK:view (12-30 · 결함 97) | `ItemLedgerPage.razor` · `PartnerLedgerPage.razor` · `StockLedgerPage.razor` | 038 · 046 · 056 |
| GET `/api/reports/stock-status` | `GetStockStatus` :334 | TenantOnly + STOCK:view (12-30 · 결함 97) | `Stock.razor` | 056 |

### ResignationController — `ResignationController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/resignations` | `GetList` :51 | Authorize(TenantOnly) | `ResignationService.cs` | 302 |
| GET `/api/resignations/{resignationId}` | `Get` :63 | Authorize(TenantOnly) | `ResignationService.cs` | 302 |
| POST `/api/resignations` | `Save` :87 | Authorize(TenantOnly) | `ResignationService.cs` | 302 |
| POST `/api/resignations/{resignationId}/submit` | `Submit` :121 | Authorize(TenantOnly) | `ResignationService.cs` | 302 |
| POST `/api/resignations/{resignationId}/withdraw` | `Withdraw` :146 | Authorize(TenantOnly) | `ResignationService.cs` | 302 |
| POST `/api/resignations/{resignationId}/accept` | `Accept` :177 | Authorize(TenantOnly) + RequirePermission(RESIGNATION, update) | `ResignationService.cs` | 302 |

### SalesController — `SalesController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| POST `/api/sales/orders` | `CreateOrder` :22 | TenantOnly + SALES_ORDER:create (12-30 · 결함 97) | `DeliveryService.cs` | 204 |
| GET `/api/sales/orders` | `GetOrders` :32 | TenantOnly + SALES_ORDER:view (12-30 · 결함 97) | `DeliveryService.cs` | 204 |
| GET `/api/sales/deliveries/{id}/auto-order-candidates` | `GetAutoOrderCandidates` :46 | TenantOnly + DELIVERY:view (12-30 · 결함 97) | `DeliveryService.cs` | 210 |
| POST `/api/sales/auto-orders` | `CreateAutoOrders` :56 | TenantOnly + PURCHASE_ORDER:create (12-30 · 결함 97) | `DeliveryService.cs` | 207 · 210 |
| GET `/api/sales/orders/{id}` | `GetOrder` :69 | TenantOnly + SALES_ORDER:view (12-30 · 결함 97) | `DeliveryService.cs` | 204 |
| PUT `/api/sales/orders/{id}` | `UpdateOrder` :83 | TenantOnly + SALES_ORDER:update (12-30 · 결함 97) | `DeliveryService.cs` | 204 |
| DELETE `/api/sales/orders/{id}` | `DeleteOrder` :104 | TenantOnly + SALES_ORDER:delete (12-30 · 결함 97) | `DeliveryService.cs` | 204 |
| POST `/api/sales/orders/{id}/convert-to-delivery` | `ConvertOrderToDelivery` :120 | TenantOnly + DELIVERY:create (12-30 · 결함 97) | `DeliveryService.cs` | 204 |
| POST `/api/sales/deliveries` | `CreateDelivery` :136 | TenantOnly + DELIVERY:create (12-30 · 결함 97) | `DeliveryService.cs` | 206 |
| POST `/api/sales/deliveries/{id}/confirm` | `ConfirmDelivery` :157 | TenantOnly + DELIVERY:update (12-30 · 결함 97) | `DeliveryService.cs` | 207 |
| POST `/api/sales/deliveries/bulk-confirm` | `BulkConfirmDeliveries` :169 | TenantOnly + DELIVERY:update (12-30 · 결함 97) | `DeliveryService.cs` | 207 |
| GET `/api/sales/deliveries` | `GetDeliveries` :195 | TenantOnly + DELIVERY:view (12-30 · 결함 97) | `DeliveryService.cs` | 206 · 207 |
| GET `/api/sales/deliveries/{id}` | `GetDelivery` :213 | TenantOnly + DELIVERY:view (12-30 · 결함 97) | `DeliveryService.cs` | 206 |
| PUT `/api/sales/deliveries/{id}` | `UpdateDelivery` :232 | TenantOnly + DELIVERY:update (12-30 · 결함 97) | `DeliveryService.cs` | 206 |
| DELETE `/api/sales/deliveries/{id}` | `DeleteDelivery` :247 | TenantOnly + DELIVERY:delete (12-30 · 결함 97) | `DeliveryService.cs` | 206 |
| POST `/api/sales/deliveries/{id}/cancel` | `CancelConfirmedDelivery` :265 | TenantOnly + DELIVERY:delete (12-30 · 결함 97) | `DeliveryService.cs` | 209 |
| GET `/api/sales/returns` | `GetSalesReturns` :290 | TenantOnly + DELIVERY:view (12-30 · 결함 97) | `DeliveryService.cs` · `ReturnPage.razor.cs` · `SalesReturnPage.razor.cs` | 211 |
| GET `/api/sales/returns/reasons` | `GetSalesReturnReasons` :304 | TenantOnly + DELIVERY:view (12-30 · 결함 97) | `SalesReturnGrid.razor` | 211 |
| GET `/api/sales/returns/{id}` | `GetSalesReturnDetail` :313 | TenantOnly + DELIVERY:view (12-30 · 결함 97) | `DeliveryService.cs` | 211 |
| POST `/api/sales/returns` | `CreateSalesReturn` :339 | TenantOnly + DELIVERY:create (12-30 · 결함 97) | `DeliveryService.cs` · `ReturnPage.razor.cs` · `SalesReturnPage.razor.cs` | 211 |
| PUT `/api/sales/returns/{id}` | `UpdateSalesReturn` :365 | TenantOnly + DELIVERY:update (12-30 · 결함 97) | `DeliveryService.cs` | 211 |
| POST `/api/sales/returns/{id}/confirm` | `ConfirmSalesReturn` :391 | TenantOnly + DELIVERY:update (12-30 · 결함 97) | `DeliveryService.cs` | 211 |
| POST `/api/sales/returns/{id}/cancel` | `CancelSalesReturn` :436 | TenantOnly + DELIVERY:delete (12-30 · 결함 97) | `DeliveryService.cs` | 211 |
| DELETE `/api/sales/returns/{id}` | `DeleteSalesReturn` :471 | TenantOnly + DELIVERY:delete (12-30 · 결함 97) | `DeliveryService.cs` | 211 |

### SettingsController — `SettingsController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/settings` | `Get` :30 | ⬛ 닫힘 — 서버에 등록 안 됨(`[NonAction]`) | `SettingsService.cs` | 017 · 347 |
| PUT `/api/settings` | `Save` :46 | ⬛ 닫힘 — 서버에 등록 안 됨(`[NonAction]`) | `SettingsService.cs` | 347 |
| GET `/api/settings/company` | `GetCompany` :75 | Authorize + Authorize(TenantAdminOnly) | `PrintSettingsPage.razor` · `SettingsService.cs` | 001 · 002 |
| PUT `/api/settings/company` | `SaveCompany` :97 | Authorize + Authorize(TenantAdminOnly) | `PrintSettingsPage.razor` · `SettingsService.cs` | 001 · 347 |
| POST `/api/settings/validate-unit-price` | `ValidateUnitPrice` :132 | ⬛ 닫힘 — 서버에 등록 안 됨(`[NonAction]`) | 못 찾음 | 017 · 347 |
| POST `/api/settings/verify-force-edit-password` | `VerifyForceEditPassword` :155 | ⬛ 닫힘 — 서버에 등록 안 됨(`[NonAction]`) | `SettingsService.cs` | 018 (컨트롤러) |
| GET `/api/settings/print-common` | `GetPrintCommon` :184 | Authorize + Authorize(TenantAdminOnly) | `FormTemplateEditorDialog.razor` · `PrintSettingsPage.razor` | 019 |
| PUT `/api/settings/print-common` | `SavePrintCommon` :202 | Authorize + Authorize(TenantAdminOnly) | `FormTemplateEditorDialog.razor` · `PrintSettingsPage.razor` | 019 |
| GET `/api/settings/cooltime` | `GetCooltime` :223 | Authorize + Authorize(TenantAdminOnly) | `SettingsService.cs` | 016 · 304 |
| PUT `/api/settings/cooltime` | `SaveCooltime` :238 | Authorize + Authorize(TenantAdminOnly) | `SettingsService.cs` | 016 · 304 |
| POST `/api/settings/company-image` | `UploadCompanyImage` :289 | Authorize + Authorize(TenantAdminOnly) | `PrintSettingsPage.razor` · `SettingsService.cs` | 002 |
| GET `/api/settings/company-image-state` | `GetCompanyImageState` :346 | Authorize + Authorize(TenantAdminOnly) | `FormTemplateEditorDialog.razor` · `PrintSettingsPage.razor` | 002 · 016 · 304 |
| DELETE `/api/settings/company-image` | `DeleteCompanyImage` :403 | Authorize + Authorize(TenantAdminOnly) | `PrintSettingsPage.razor` · `SettingsService.cs` | 002 |

### StockController — `StockController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/stock/balance` | `GetBalance` :21 | TenantOnly + STOCK:view (12-30 · 결함 97) | `StockTransferPage.razor` | 056 |
| POST `/api/stock/ledger` | `GetLedger` :31 | TenantOnly + STOCK:view (12-30 · 결함 97) | 못 찾음 | 056 |
| POST `/api/stock/adjust` | `AdjustStock` :44 | TenantOnly + STOCK:create (12-30 · 결함 97) | `StockAdjustPage.razor` | 054 |
| GET `/api/stock/adjust/history` | `GetAdjustHistory` :56 | TenantOnly + STOCK:view (12-30 · 결함 97) | `StockAdjustPage.razor` | 054 |
| POST `/api/stock/transfer` | `TransferStock` :69 | TenantOnly + STOCK:create (12-30 · 결함 97) | `StockTransferPage.razor` | 055 |
| GET `/api/stock/transfer/history` | `GetTransferHistory` :81 | TenantOnly + STOCK:view (12-30 · 결함 97) | `StockTransferPage.razor` · `StockTransferStatusPage.razor` | 055 |
| GET `/api/stock/warehouse-split` | `GetWarehouseSplit` :94 | TenantOnly + STOCK:view (12-30 · 결함 97) | `WarehouseSplitPage.razor` | 057 |

### SyncController — `SyncController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| POST `/api/sync/token` | `IssueToken` :42 | Authorize(역할 system_admin,tenant_admin) | 못 찾음 | 350 |
| GET `/api/sync/employees` | `GetEmployees` :66 | 익명 | 못 찾음 | 350 |
| GET `/api/sync/devices` | `GetDevices` :80 | 익명 | 못 찾음 | 350 |

### TaxInvoiceCertController — `TaxInvoiceCertController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/settings/tax-invoice-cert/watchdog` | `GetWatchdogReport` :51 | Authorize(TenantAdminOnly) | `TaxInvoiceCertClientService.cs` | 225 · 343 |
| GET `/api/settings/tax-invoice-cert` | `GetInfo` :62 | Authorize(TenantAdminOnly) | `TaxInvoiceCertClientService.cs` | 225 |
| GET `/api/settings/tax-invoice-cert/security-status` | `GetSecurityStatus` :87 | Authorize(TenantAdminOnly) | `TaxInvoiceCertClientService.cs` | 225 |
| POST `/api/settings/tax-invoice-cert/register` | `Register` :104 | Authorize(TenantAdminOnly) | `TaxInvoiceCertClientService.cs` | 225 |
| DELETE `/api/settings/tax-invoice-cert` | `Remove` :167 | Authorize(TenantAdminOnly) | `TaxInvoiceCertClientService.cs` | 225 |

### TaxInvoiceController — `TaxInvoiceController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| POST `/api/sales/tax-invoices` | `Issue` :29 | TenantOnly + TAX_INVOICE:create (12-30 · 결함 97) | `TaxInvoiceApiService.cs` · `TaxInvoiceHistoryPage.razor` | 221 |
| POST `/api/sales/tax-invoices/credit-notes` | `IssueCreditNote` :63 | TenantOnly + TAX_INVOICE:create (12-30 · 결함 97) | 못 찾음 | 223 |
| GET `/api/sales/tax-invoices/{id}` | `Get` :93 | TenantOnly + TAX_INVOICE:view (12-30 · 결함 97) | `TaxInvoiceApiService.cs` · `TaxInvoiceHistoryPage.razor` | 222 |
| GET `/api/sales/tax-invoices` | `List` :106 | TenantOnly + TAX_INVOICE:view (12-30 · 결함 97) | `TaxInvoiceApiService.cs` · `TaxInvoiceHistoryPage.razor` | 222 |
| POST `/api/sales/tax-invoices/{id}/cancel` | `Cancel` :122 | TenantOnly + TAX_INVOICE:delete (12-30 · 결함 97) | `TaxInvoiceHistoryPage.razor` | 222 |

### TenantsController — `TenantsController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/tenants/me` | `Me` :30 | Authorize + Authorize(TenantProfile) | `TenantProfileService.cs` | 353 |

### TermsConsentController — `TermsConsentController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/auth/terms/status` | `GetStatus` :21 | Authorize | `Terms.razor` · `TermsConsentBanner.razor` | 323 |
| POST `/api/auth/terms/agree` | `Agree` :58 | Authorize | `Terms.razor` | 323 (컨트롤러) |

### TossWebhookController — `TossWebhookController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| POST `/api/billing/webhook/toss` | `ReceiveToss` :32 | 익명 | 못 찾음 | 305 |

### UnifiedCalendarController — `UnifiedCalendarController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/dashboard/unified-calendar` | `GetMonthly` :57 | Authorize | `UnifiedCalendarService.cs` | 241 |
| GET `/api/dashboard/day-detail` | `GetDayDetail` :199 | Authorize | `UnifiedCalendarService.cs` | 241 |
| POST `/api/dashboard/schedules` | `CreateSchedule` :308 | Authorize | `UnifiedCalendarService.cs` | 241 |
| PUT `/api/dashboard/schedules/{id}` | `UpdateSchedule` :359 | Authorize | `UnifiedCalendarService.cs` | 241 |
| DELETE `/api/dashboard/schedules/{id}` | `DeleteSchedule` :408 | Authorize | `UnifiedCalendarService.cs` | 241 |
| PATCH `/api/dashboard/schedules/{id}/complete` | `ToggleComplete` :435 | Authorize | `UnifiedCalendarService.cs` | 241 |

### UserController — `UserController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/users` | `GetList` :26 | Authorize + RequireUsersLevel(1) | `AccountLinkApi.cs` · `AccountSeatApi.cs` · `UserService.cs` | 003 |
| GET `/api/users/{id}` | `Get` :41 | Authorize + RequireUsersLevel(1) | `AccountSeatApi.cs` · `UserService.cs` | 008 |
| POST `/api/users` | `Create` :61 | Authorize + Authorize(TenantAdminOnly) | `AccountLinkApi.cs` · `AccountSeatApi.cs` · `UserService.cs` | 003 |
| PUT `/api/users/{id}` | `Update` :108 | Authorize + Authorize(TenantAdminOnly) | `AccountSeatApi.cs` · `UserService.cs` | 003 |
| GET `/api/users/seats` | `GetSeats` :139 | Authorize + RequireUsersLevel(1) | `AccountSeatApi.cs` | 008 · 352 |
| POST `/api/users/{id}/suspend` | `Suspend` :152 | Authorize + RequireUsersLevel(2) | `AccountSeatApi.cs` | 003 · 004 |
| POST `/api/users/{id}/resume` | `Resume` :180 | Authorize + RequireUsersLevel(2) | `AccountSeatApi.cs` | 003 · 004 |
| DELETE `/api/users/{id}` | `Delete` :219 | Authorize + Authorize(TenantAdminOnly) | `AccountSeatApi.cs` · `UserService.cs` | 003 · 004 |
| POST `/api/users/{id}/reset-password` | `ResetPassword` :244 | Authorize + Authorize(TenantAdminOnly) | `UserService.cs` | 005 |
| GET `/api/users/bulk/template` | `GetBulkTemplate` :267 | Authorize + Authorize(TenantAdminOnly) | `UserService.cs` | 006 |
| POST `/api/users/bulk` | `BulkCreate` :306 | Authorize + Authorize(TenantAdminOnly) | `AccountSeatApi.cs` · `UserService.cs` | 006 |
| GET `/api/users/my-level` | `GetMyLevel` :363 | Authorize + Authorize(TenantOnly) | `AccountLinkApi.cs` | 372 (컨트롤러) |
| GET `/api/users/linkable-employees` | `GetLinkableEmployees` :414 | Authorize + RequireUsersLevel(2) | `AccountLinkApi.cs` | 007 |
| POST `/api/users/for-employee` | `CreateForEmployee` :426 | Authorize + RequireUsersLevel(2) | `AccountLinkApi.cs` | 007 |
| GET `/api/users/seat-subscription` | `GetSeatSubscription` :465 | Authorize + RequireUsersLevel(3) | `AccountLinkApi.cs` | 008 · 352 |
| POST `/api/users/children` | `CreateChild` :495 | Authorize + Authorize(TenantAdminOnly) | 못 찾음 | 008 |
| PUT `/api/users/children/{id}/status` | `UpdateChildStatus` :514 | Authorize + Authorize(TenantAdminOnly) | 못 찾음 | 004 · 008 |

### WarehouseController — `WarehouseController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/warehouses` | `GetList` :30 | Authorize(TenantOnly) + Authorize(TenantOnly) | `DeliveryBulkEditDialog.razor` · `ItemDetail.razor` · `PurchaseReceiptPage.razor.cs` · `StockAdjustPage.razor` 외 2 | 053 |
| POST `/api/warehouses` | `Create` :63 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `DeliveryBulkEditDialog.razor` · `ItemDetail.razor` · `PurchaseReceiptPage.razor.cs` · `StockAdjustPage.razor` 외 2 | 053 |
| PUT `/api/warehouses/{id}` | `Update` :90 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `WarehouseManagePage.razor` | 053 |
| DELETE `/api/warehouses/{id}` | `Delete` :124 | Authorize(TenantOnly) + Authorize(TenantAdminOnly) | `WarehouseManagePage.razor` | 053 |

### WebhookInboundController — `WebhookInboundController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| POST `/api/internal/webhook/subscription` | `Subscription` :46 | 익명(클래스) | 못 찾음 | 351 |
| POST `/api/internal/webhook/account-count` | `AccountCount` :62 | 익명(클래스) | 못 찾음 | 351 |
| POST `/api/internal/webhook/device-slot` | `DeviceSlot` :108 | 익명(클래스) | 못 찾음 | 351 |

### WorkReportController — `WorkReportController.cs`

| 방식 · 주소 | 메서드 | 막는 것 | 부르는 화면 · 프로그램 | 기능 |
|---|---|---|---|---|
| GET `/api/work-reports` | `GetList` :36 | Authorize | `WorkReportService.cs` | 294 |
| GET `/api/work-reports/{id}` | `Get` :74 | Authorize | `WorkReportService.cs` | 294 |
| POST `/api/work-reports` | `Create` :109 | Authorize | `WorkReportService.cs` | 294 |
| PUT `/api/work-reports/{id}` | `Update` :148 | Authorize | `WorkReportService.cs` | 294 |
| POST `/api/work-reports/{id}/submit` | `Submit` :181 | Authorize | `WorkReportService.cs` | 294 |
| DELETE `/api/work-reports/{id}` | `Delete` :214 | Authorize | `WorkReportService.cs` | 294 |
