# 화면 설계서(현행) — 히트판 ERP

> 세움 PM 브라운킴 · 2026-12-01 · 상태 🟡 1판(화면 파일에서 기계로 뽑음 · 화면 수 · 주소 140 은 [4] 독립 검증이 재현 · 나머지 칸은 검증 전) · 바닥 main `eb05fe48`
> 🔴 **지금 있는 화면의 설계서다** — 「이렇게 바꾸자」가 아니다. 글자로 뽑은 것이라 칸 · 단추 수는 어림이고, 열어 보거나 눌러 보지 않았다. 「막는 것」은 화면 표식이고 진짜 관문은 서버다(권한 설계서).
> 화면을 고칠 때는 이 표가 아니라 기능정의서의 그 칸을 먼저 본다(「의도된 설계 — 건드리지 말 것」).

## §1 숫자

| 칸 | 값 |
|---|---|
| 주소가 있는 화면 파일 | 120 |
| 화면 주소 | 140 |
| 주소 없는 부품 · 대화상자 · 틀 | 93 |
| 그 가운데 부르는 곳을 글자로 못 찾은 것 | 24 |
| 기능 번호가 닿은 화면 파일 | 115 / 120 |

## §2 화면

### Pages

| 화면(파일) | 제목 | 주소 | 화면 표식 | 표 · 입력 칸 | 단추(글자로 뽑힌 것) | 대화상자 | 부르는 서버 입구 | 기능 |
|---|---|---|---|---|---|---|---|---|
| `Accounting` 6줄 | 회계 | `/accounting` | Authorize | 0 · 0 | — | — | (서비스 경유) | 244 |
| `BetaClosedNoticePage` 42줄 | @BetaClosedRoutes.NoticeTitle | `/settings` · `/settings/ai-assistant` · `/sales/profitability` · `/tax-invoice-stats` · `/accounting/export` · `/welcome` | Authorize | 0 · 0 | — | — | (서비스 경유) | 017 · 022 · 347 · 354 · 215 |
| `Bom` 553줄 | BOM 자재명세서 | `/bom` | Authorize | 1 · 3 | 검색 · 초기화 · 생산 실행 | — | (서비스 경유) | 047 |
| `BomDetail` 708줄 | @(_isNew ? "BOM 등록" : "BOM 수정") | `/bom/new` · `/bom/{Id}` | Authorize | 1 · 14 | 저장 · 조립 실행 · 조립 해체 · 삭제 · + 자재 추가 · 나중에 · 상품 등록 · 실행 | — | (서비스 경유) | 047 · 048 |
| `Dashboard` 719줄 | 대시보드 — 히트판 ERP | `/` · `/dashboard` | Authorize | 0 · 1 | — | — | `api/finance/dashboard` | 039 · 240 · 241 · 378 |
| `ExcelImportPage` 174줄 | 품명 | `/sales/import` | Authorize | 1 · 0 | 미리보기 · 확인 후 저장 | — | `api/documents/import/excel` · `api/documents/import/confirm` | 217 |
| `Home` 61줄 | 대시보드 · 히트판 ERP | `/home-old` | Authorize | 0 · 0 | 거래명세서 작성하기 | — | (서비스 경유) | 357 |
| `ItemDetail` 215줄 | @(_isNew ? "상품 등록" : "상품 수정") | `/items/new` · `/items/{Id}` | Authorize | 0 · 18 | 저장 · 삭제 · 목록으로 | — | `api/warehouses` | 041 |
| `Items` 491줄 | 상품 마스터 | `/items` | Authorize | 1 · 2 | + 상품 등록 · 검색 · 엑셀 · 인쇄 | — | (서비스 경유) | 040 · 052 |
| `Login` 679줄 | 로그인 — 히트판 ERP | `/login` | — | 0 · 2 | — | — | `api/auth/update-status-local` · `api/auth/update-consent-local` | 320 · 323 · 336 · 355 |
| `More` 248줄 | 전체 메뉴 | `/more` | Authorize | 0 · 0 | — | — | (서비스 경유) | 014 · 231 · 360 · 362 |
| `NotFound` 6줄 |  | `/not-found` | — | 0 · 0 | — | — | (서비스 경유) | 357 |
| `PartnerDetail` 399줄 | @(_isNew ? "업체 등록" : "업체 수정") | `/partners/new` · `/partners/{Id}` | Authorize | 0 · 21 | 저장 · 삭제 · 목록으로 · 우편번호 찾기 · 메일 보내기 · 팩스 보내기 | — | (서비스 경유) | 031 · 036 |
| `Partners` 286줄 | 업체 마스터 | `/partners` | Authorize | 1 · 2 | 조회 · 엑셀 · 인쇄 | — | (서비스 경유) | 030 · 033 · 039 |
| `Purchase` 6줄 | 매입 | `/purchase` | Authorize | 0 · 0 | — | — | (서비스 경유) | 092 |
| `Quotes` 6줄 | 견적 | `/quotes` | Authorize | 0 · 0 | — | — | (서비스 경유) | 232 |
| `Sales` 8줄 | 판매 | `/sales` | Authorize | 0 · 0 | — | — | (서비스 경유) | 206 |
| `Stock` 194줄 | 재고 현황 | `/stock` | Authorize | 1 · 2 | 조회 · 인쇄 | — | `api/reports/stock-status` | 056 |
| `Terms` 155줄 | 약관 동의 — 히트판 ERP | `/terms` | — | 0 · 5 | — | — | `api/auth/terms/status` · `api/auth/terms/agree` | 323 |
| `UserPermissions` 153줄 | 사용자 권한 설정 | `/users/permissions-old` | Authorize | 1 · 5 | — | — | (서비스 경유) | 010 |
| `Users` 1204줄 | 사용자 추가·관리 | `/users` | Authorize | 3 · 17 | 엑셀 일괄등록 · 구독계정추가 · 사용자 추가 · 첫 사용자 추가 · 랜덤생성 · 다른 사람입니다 · 템플릿 다운로드 · 닫기 | — | (서비스 경유) | 003 |

### Pages/Approval

| 화면(파일) | 제목 | 주소 | 화면 표식 | 표 · 입력 칸 | 단추(글자로 뽑힌 것) | 대화상자 | 부르는 서버 입구 | 기능 |
|---|---|---|---|---|---|---|---|---|
| `ApprovalManagePage` 387줄 | 결재관리 | `/approval` | Authorize | 1 · 3 | 다시 시도 · 반려 | — | (서비스 경유) | 283 |
| `ApprovalRedirectPage` 43줄 |  | `/approval/pending` · `/approval/sent` · `/approval/completed` | Authorize | 0 · 0 | — | — | (서비스 경유) | 283 |

### Pages/Finance

| 화면(파일) | 제목 | 주소 | 화면 표식 | 표 · 입력 칸 | 단추(글자로 뽑힌 것) | 대화상자 | 부르는 서버 입구 | 기능 |
|---|---|---|---|---|---|---|---|---|
| `AccountsPage` 248줄 | 계정과목 | `/accounting/accounts` | Authorize | 1 · 8 | 계정과목 추가 · 저장 | — | (서비스 경유) | 263 |
| `BankTransactionsPage` 160줄 | 은행 거래내역 | `/accounting/bank-transactions` | Authorize | 1 · 11 | 거래 등록 · 조회 · 등록 | — | (서비스 경유) | 260 |
| `BillsPage` 195줄 | 어음 관리 | `/accounting/bills` | Authorize | 1 · 12 | 새 어음 · 조회 · 등록 | — | (서비스 경유) | 260 |
| `CardPaymentsPage` 133줄 | 카드 결제 | `/accounting/card-payments` | Authorize | 1 · 9 | 새 결제 · 조회 · 등록 | — | (서비스 경유) | 260 |
| `CashbookPage` 137줄 | 현금출납장 | `/accounting/cashbook` | Authorize | 1 · 7 | 엑셀 · 인쇄 · 등록 · 조회 | — | (서비스 경유) | 255 |
| `CollectionPage` 714줄 | 수금 | `/collections` | Authorize | 4 · 13 | 새로고침 · 엑셀 · 인쇄 · 수금 · 일괄 수금처리 · 닫기 · 취소 · 수금 처리 | — | (서비스 경유) | 228 |
| `ExpensesPage` 140줄 | 경비 처리 | `/accounting/expenses` | Authorize | 1 · 7 | 등록 · 영수증 고르기 · 영수증 보기 | — | (서비스 경유) | 258 |
| `IntegrityCheckPage` 110줄 | 정합성 검사 | `/accounting/integrity` | — | 1 · 0 | — | — | `api/finance/integrity-check` | 252 |
| `MonthlyClosingPage` 178줄 | 월마감 | `/accounting/monthly-closing` | Authorize | 2 · 2 | 재오픈 · 마감 확정 | — | (서비스 경유) | 264 |
| `PaymentPage` 676줄 | 지급 | `/payments` | Authorize | 4 · 13 | 새로고침 · 엑셀 · 인쇄 · 지급 · 일괄 지급처리 · 닫기 · 취소 · 지급 처리 | — | (서비스 경유) | 253 |
| `PayrollManagePage` 859줄 | 급여 관리 — 회계 | `/accounting/payroll` | Authorize | 3 · 10 | 조회 · 명세서 메일발송 · 다시 시도 · 이 금액으로 지급 항목 추가 · 저장 · 닫기 | — | (서비스 경유) | 267 |
| `ProfitPage` 111줄 | 손익 현황 | `/accounting/profit` | Authorize | 1 · 1 | 조회 · 엑셀 · 인쇄 | — | (서비스 경유) | 259 |
| `PurchaseSalesLedgerPage` 107줄 | 매입매출장 | `/accounting/purchase-sales` | Authorize | 1 · 2 | 조회 · 엑셀 · 인쇄 | — | (서비스 경유) | 256 |
| `TrialBalancePage` 185줄 | 회계장부 | `/accounting/ledger` | Authorize | 1 · 2 | 조회 · 다시 시도 | — | (서비스 경유) | 250 |
| `VatReportPage` 262줄 | 부가세 신고자료 | `/accounting/vat` | Authorize | 2 · 2 | 조회 · PDF (시각화+텍스트) · 엑셀 (텍스트) · 인쇄 | — | (서비스 경유) | 257 |

### Pages/HR

| 화면(파일) | 제목 | 주소 | 화면 표식 | 표 · 입력 칸 | 단추(글자로 뽑힌 것) | 대화상자 | 부르는 서버 입구 | 기능 |
|---|---|---|---|---|---|---|---|---|
| `AbsencePage` 498줄 | 휴직 관리 | `/hr/absence` | Authorize | 1 · 7 | 조회 · 상태 맞추기 · 다시 시도 | — | (서비스 경유) | 293 |
| `AnnualLeaveGrantPage` 374줄 | 연차 부여 | `/hr/annual-leave` | Authorize | 3 · 6 | 계산하기 · 다시 시도 · 저장 | — | (서비스 경유) | 292 |
| `ChatPage` 562줄 | 메신저 | `/chat` · `/chat/{RoomId}` | — | 0 · 1 | 새 대화 · 다시 시도 · 나가기 · 보내기 | `ChatDocPickerDialog` · `ChatNewRoomDialog` | `api/chat/files/{}` | 296 |
| `ChatWindowPage` 51줄 | 메신저 — 히트판 | `/chat-window` · `/chat-window/{RoomId}` | Authorize | 0 · 0 | — | — | (서비스 경유) | 296 |
| `ESignHistoryPage` 220줄 | 전자서명 이력 — 히트판 ERP | `/hr/esign-history` | Authorize | 1 · 3 | 조회 | — | (서비스 경유) | 300 |
| `HrAttendancePage` 479줄 | 근태 관리 | `/hr/attendance` · `/hr/attendance-calendar` | Authorize | 1 · 7 | 출근 · 퇴근 · 대신 출근 · 대신 퇴근 · 조회 · 닫기 · 저장 · 마감 올리기 · 승인 · 반려 | — | (서비스 경유) | 288 |
| `HrDepartmentsPage` 286줄 | 부서 관리 | `/hr/departments` | Authorize | 1 · 5 | 다시 시도 · 저장 | — | (서비스 경유) | 024 · 286 |
| `HrEmployeesPage` 153줄 | 직원 현황 | `/hr/employees` | Authorize | 1 · 2 | 사원관리로 이동 | — | (서비스 경유) | 287 |
| `HrExpenseRequestPage` 164줄 | 경비 | `/hr/expense-request` · `/hr/expense-status` | Authorize | 1 · 4 | 신청 · 영수증 고르기 · 영수증 보기 | — | (서비스 경유) | 295 |
| `HrLeavePage` 613줄 | 휴가·연차 관리 | `/hr/leave` · `/hr/leave-status` · `/hr/leave-calendar` · `/hr/leave-request` | Authorize | 4 · 8 | 조회 · 연차 신청 · 신청 | `HrLeaveCreateDialog` · `HrLeaveRejectDialog` | (서비스 경유) | 291 |
| `HrOvertimePage` 118줄 | 초과근무 | `/hr/overtime` | Authorize | 1 · 3 | 신청 | — | (서비스 경유) | 290 |
| `HrPositionsPage` 180줄 | 직급 관리 | `/hr/positions` | Authorize | 1 · 4 | 취소 | — | (서비스 경유) | 014 · 287 |
| `LaborContractCreatePage` 256줄 | 근로계약서 작성 — 히트판 ERP | `/hr/labor-contracts/create` | Authorize | 0 · 16 | 목록으로 | — | (서비스 경유) | 300 |
| `LaborContractListPage` 334줄 | 입사/퇴사 — 히트판 ERP | `/hr/labor-contracts` | Authorize | 1 · 2 | 신규 계약서 작성 · 새로고침 | — | (서비스 경유) | 300 |
| `LaborContractSignPage` 607줄 | 근로계약서 서명 — 히트판 ERP | `/hr/labor-contracts/{Id}/sign` | AllowAnonymous | 0 · 10 | — | `EasyAuthDialog` | (서비스 경유) | 300 |
| `PayrollPage` 179줄 | 급여조회 | `/hr/payroll` | Authorize | 1 · 2 | 조회 · 다시 시도 | — | (서비스 경유) | 270 |
| `WorkReportPage` 416줄 | 보고서관리 | `/hr/reports` | Authorize | 1 · 6 | 취소 | — | (서비스 경유) | 294 |

### Pages/Items

| 화면(파일) | 제목 | 주소 | 화면 표식 | 표 · 입력 칸 | 단추(글자로 뽑힌 것) | 대화상자 | 부르는 서버 입구 | 기능 |
|---|---|---|---|---|---|---|---|---|
| `ItemLedgerPage` 148줄 | 상품별 원장 | `/items/ledger` | Authorize | 1 · 4 | 조회 · 인쇄 | — | `api/reports/stock-ledger` | 038 · 046 |
| `ItemSpecialPricePage` 231줄 | 상품 특별단가 | `/items/special-prices` | Authorize | 1 · 8 | 추가 · 저장 | — | (서비스 경유) | 045 |

### Pages/Mobile

| 화면(파일) | 제목 | 주소 | 화면 표식 | 표 · 입력 칸 | 단추(글자로 뽑힌 것) | 대화상자 | 부르는 서버 입구 | 기능 |
|---|---|---|---|---|---|---|---|---|
| `MobileDeviceRegisterPage` 405줄 | 히트판 휴대폰 로그인 안내 | `/m/device-register` → 🆕 12-25 닫힘(`BetaClosedNoticePage` 가 받아 `/` 로) | AllowAnonymous | 0 · 0 | 로그인 | — | `api/devices/mobile-register` | 328 |
| `MobileItemsPage` 179줄 | 상품마스터 | `/m/items` | Authorize | 0 · 1 | — | — | (서비스 경유) | 360 |
| `MobilePartnersPage` 181줄 | 업체마스터 | `/m/partners` | Authorize | 0 · 1 | — | — | (서비스 경유) | 360 |
| `MobilePurchaseOrderPage` 48줄 | 발주서 | `/m/purchase-orders` | Authorize | 0 · 0 | — | — | (서비스 경유) | 362 |
| `MobilePurchaseReceiptPage` 48줄 | 매입처리 | `/m/purchases` | Authorize | 0 · 0 | — | — | (서비스 경유) | 362 |
| `MobileQuotationPage` 48줄 | 견적서 | `/m/quotations` | Authorize | 0 · 0 | — | — | (서비스 경유) | — |
| `MobileReturnPage` 48줄 | 반품처리 | `/m/returns` | Authorize | 0 · 0 | — | — | (서비스 경유) | 362 |
| `MobileSalesDetailPage` 167줄 | 거래명세서 | `/m/sales/{Id}` | Authorize | 0 · 0 | 돌아가기 | — | (서비스 경유) | — |
| `MobileSalesOrderPage` 48줄 | 수주서 | `/m/sales-orders` | Authorize | 0 · 0 | — | — | (서비스 경유) | — |
| `MobileSalesPage` 198줄 | 판매 현황 | `/m/sales` | Authorize | 0 · 1 | — | — | (서비스 경유) | — |
| `MobileTaxInvoicePage` 55줄 | 세금계산서 | `/m/tax-invoice` | Authorize | 0 · 0 | — | — | (서비스 경유) | — |

### Pages/Partners

| 화면(파일) | 제목 | 주소 | 화면 표식 | 표 · 입력 칸 | 단추(글자로 뽑힌 것) | 대화상자 | 부르는 서버 입구 | 기능 |
|---|---|---|---|---|---|---|---|---|
| `PartnerLedgerPage` 131줄 | 업체별 원장 | `/partners/ledger` | Authorize | 1 · 4 | 조회 · 인쇄 | — | `api/reports/stock-ledger` | 038 |
| `SpecialPricePage` 358줄 | 품목명 | `/partners/special-prices` | Authorize | 1 · 7 | 추가 · 저장 | — | (서비스 경유) | 035 |

### Pages/Purchase

| 화면(파일) | 제목 | 주소 | 화면 표식 | 표 · 입력 칸 | 단추(글자로 뽑힌 것) | 대화상자 | 부르는 서버 입구 | 기능 |
|---|---|---|---|---|---|---|---|---|
| `PurchaseOrderPage` 95줄 | 발주서 | `/purchase-orders` | Authorize | 0 · 4 | 추가 · 저장 · 취소 · 삭제 · 복사 · 매입전환 · 인쇄 · 엑셀 | `EmailSendDialog` · `PurchaseOrderList` | `api/purchase/orders` · `api/purchase/orders/{}` | 070 · 071 · 072 · 073 · 074 |
| `PurchaseOrderStatusPage` 253줄 | 발주현황 | `/purchase-order-status` | Authorize | 1 · 6 | 조회 · 엑셀 · 인쇄 | — | `api/reports/purchase-orders` | 075 |
| `PurchaseRankingPage` 206줄 | 매입순위표 | `/purchase/ranking` | Authorize | 1 · 6 | 조회 · 엑셀 · 인쇄 | — | `api/reports/purchase-ranking` | 090 |
| `PurchaseReceiptPage` 113줄 | 매입명세서 | `/purchases` | Authorize | 0 · 4 | 추가 · 저장 · 취소 · 삭제 · 복사 · 확정 · 반품전환 · 인쇄 | `EmailSendDialog` · `PurchaseReceiptList` | `api/warehouses` · `api/purchase/receipts` · `api/purchase/receipts/{}` · `api/purchase/receipts/{}/confirm` | 076 · 077 · 078 · 079 · 081 · 082 |
| `PurchaseStatisticsPage` 245줄 | 매입통계 | `/purchase/statistics` | Authorize | 2 · 6 | 조회 · 엑셀 · 인쇄 | — | `api/reports/purchase-statistics` | 090 |
| `PurchaseStatusPage` 318줄 | 매입현황 | `/purchase-status` | Authorize | 2 · 6 | 조회 · 엑셀 · 인쇄 | — | `api/reports/purchases` | 088 |
| `PurchaseSummaryPage` 25줄 | 매입 현황 | `/purchases/summary` | Authorize | 0 · 1 | — | — | (서비스 경유) | 091 |
| `ReturnPage` 121줄 | 반품 처리 | `/returns` | Authorize | 0 · 4 | 추가 · 매입불러오기 · 저장 · 취소 · 삭제 · 복사 · 반품확정 · 반품취소 | `EmailSendDialog` · `PurchaseReceiptList` · `PurchaseReturnList` | `api/sales/returns` · `api/purchase/returns` | 211 · 083 · 084 · 085 |
| `ReturnStatusPage` 313줄 | 반품현황 | `/return-status` | Authorize | 2 · 6 | 조회 · 엑셀 · 인쇄 | — | `api/reports/returns` | 089 |

### Pages/Sales

| 화면(파일) | 제목 | 주소 | 화면 표식 | 표 · 입력 칸 | 단추(글자로 뽑힌 것) | 대화상자 | 부르는 서버 입구 | 기능 |
|---|---|---|---|---|---|---|---|---|
| `DeliveryPage` 1507줄 |  | `/deliveries` | Authorize | 0 · 5 | 추가 · 저장 · 취소 · 삭제 · 매출취소 · 복사 · 인쇄 · 엑셀 | `DeliveryBulkEditDialog` · `EmailSendDialog` · `SalesListDialog` | (서비스 경유) | 206 · 211 |
| `QuotationPage` 88줄 |  | `/quotations` | Authorize | 0 · 4 | 추가 · 저장 · 취소 · 삭제 · 복사 · 인쇄 · 엑셀 · PDF | `EmailSendDialog` · `QuotationList` | (서비스 경유) | 200 |
| `QuotationStatusPage` 210줄 | 견적현황 | `/quotation-status` | Authorize | 1 · 6 | 조회 · 엑셀 · 인쇄 | — | `api/reports/quotations` | 202 |
| `SalesOrderPage` 90줄 |  | `/sales-orders` · `/sales-orders/new` | Authorize / Authorize | 0 · 3 | 추가 · 저장 · 취소 · 삭제 · 복사 · 판매전환 · 인쇄 · 엑셀 | `EmailSendDialog` · `SalesOrderList` | (서비스 경유) | 203 |
| `SalesOrderStatusPage` 239줄 | 수주현황 | `/sales-order-status` | Authorize | 1 · 6 | 조회 · 엑셀 · 인쇄 | — | `api/reports/sales-orders` | 205 |
| `SalesRankingPage` 205줄 | 판매순위표 | `/sales/ranking` | Authorize | 1 · 6 | 조회 · 엑셀 · 인쇄 | — | `api/reports/sales-ranking` | 213 |
| `SalesStatisticsPage` 250줄 | 판매통계 | `/sales/statistics` | Authorize | 2 · 6 | 조회 · 엑셀 · 인쇄 | — | `api/reports/sales-statistics` | 213 |
| `SalesSummaryPage` 276줄 | 판매현황 | `/sales/summary` | Authorize | 1 · 6 | 조회 · 엑셀 · 인쇄 | — | `api/reports/sales` | 213 |
| `TaxInvoiceHistoryPage` 259줄 | 전자세금계산서 발행 이력 | `/sales/tax-invoice-history` | Authorize | 1 · 0 | 새로고침 · 취소 · 상세 | — | `api/sales/tax-invoices` · `api/sales/tax-invoices/{}/cancel` | 222 |
| `TaxInvoicePage` 384줄 | 세금계산서 | `/tax-invoice` | Authorize | 2 · 6 | 조회 · 인쇄 · 엑셀 · PDF · 이메일 · 팩스 | `EmailSendDialog` | (서비스 경유) | 221 |

### Pages/Settings

| 화면(파일) | 제목 | 주소 | 화면 표식 | 표 · 입력 칸 | 단추(글자로 뽑힌 것) | 대화상자 | 부르는 서버 입구 | 기능 |
|---|---|---|---|---|---|---|---|---|
| `ApprovalLinesPage` 135줄 | 결재라인 설정(사용하지 않음) | `/settings/approval-lines` | Authorize | 1 · 0 | 결재 설정으로 이동 | — | (서비스 경유) | 281 |
| `ApprovalSettingsPage` 525줄 | 결재 설정 | `/settings/approval` | Authorize | 2 · 7 | 추가 · 권한설정으로 이동 · 라인 저장 · 닫기 | — | (서비스 경유) | 280 |
| `AutoLogoutSettingsPage` 178줄 | 자동 로그아웃 설정 | `/settings/auto-logout` | Authorize(Roles = system_admin,tenant_admin,TenantAdmin) | 0 · 0 | — | — | (서비스 경유) | 016 · 304 |
| `BackupPage` 253줄 | 자료 백업·복원 | `/data/backup` | Authorize(Roles = system_admin,tenant_admin,TenantAdmin) | 2 · 4 | 지금 백업 · 설정 저장 | `RestoreConfirmDialog` | (서비스 경유) | 332 |
| `DataResetPage` 126줄 | 모든데이터 초기화 | `/data/reset` | Authorize(Roles = system_admin,tenant_admin,TenantAdmin) | 0 · 2 | — | — | (서비스 경유) | 334 |
| `DeviceManagePage` 330줄 | 접속기기 확인 — 히트판 ERP | `/settings/devices` | Authorize | 1 · 0 | 설치 파일 받으러 가기 | — | `api/access-status/current` · `api/access-status/alerts` · `api/devices` | 015 · 326 |
| `EmailSettingsPage` 114줄 | 이메일(SMTP) 설정 | `/settings/email` | Authorize(Roles = system_admin,tenant_admin,TenantAdmin) | 0 · 8 | SMTP 테스트 · 저장 | — | (서비스 경유) | 021 |
| `EmployeePage` 476줄 | 사원관리 | `/employees` | Authorize(Roles = system_admin,tenant_admin,TenantAdmin,hr_manager) | 2 · 28 | 권한 설정 · 추가 · 저장 · 취소 · 퇴사 처리 · 계정 만들기 · 직원계정 화면으로 · 권한설정에서 바꾸기 | `EmployeeResignDialog` | (서비스 경유) | 009 · 011 |
| `FormTemplatesPage` 287줄 | 양식정보설정 — 히트판 ERP | `/settings/form-templates` | Authorize(Roles = system_admin,tenant_admin) | 1 · 1 | 새로고침 · 기본 양식 만들기 · 신규 양식 | `FormTemplateEditorDialog` | `api/settings/form-templates` · `api/settings/form-templates/seed-defaults` · `api/settings/form-templates/{}` | 020 |
| `LegacyUnpostedDocumentsPage` 362줄 | 장부 미반영 명세서 | `/settings/mdb-migration/unposted` | Authorize | 2 · 5 | 조회 | — | `api/migration/legacy-unposted` · `api/migration/legacy-unposted/{}` | 330 |
| `LocalRollbackPage` 361줄 | 이전 버전으로 되돌리기 | `/data/rollback` | Authorize | 1 · 0 | 다시 확인 | — | (서비스 경유) | 338 |
| `LogPage` 163줄 | ERP 로그 기록 | `/data/logs` | Authorize(Roles = system_admin,tenant_admin,TenantAdmin) | 2 · 2 | — | — | (서비스 경유) | 335 |
| `ManualUpdatePage` 293줄 | 최신 버전 확인/업데이트 | `/data/update` | Authorize | 1 · 0 | 최신 버전 확인 · 업데이트 하기 | — | (서비스 경유) | 337 |
| `MdbMigration` 1589줄 | 데이터 이관 | `/settings/mdb-migration` | Authorize | 6 · 5 | 찾아보기 · 미리보기 · 이관 시작 · 이어서 가져오기 · 다시 맞춰보기 | `MdbFolderBrowseDialog` · `MudMessageBox` | `api/devices/is-main-pc` · `api/migration/legacy-mdb/current` · `api/migration/legacy-mdb/preview` · `api/migration/legacy-mdb/start` · `api/migration/legacy-mdb/{}/continue` 외 3 | 329 |
| `PermissionPage` 172줄 | 권한설정 | `/users/permissions` | Authorize(Roles = system_admin,tenant_admin,TenantAdmin) | 1 · 6 | 직원 계정 관리 · 직원계정 만들러 가기 · 저장 | — | (서비스 경유) | 009 |
| `PositionsPage` 211줄 | 직급 관리 | `/settings/positions` | Authorize | 1 · 4 | 취소 | — | (서비스 경유) | 014 |
| `PrintSettingsPage` 624줄 | 양식(인쇄)정보 설정 | `/print-settings` | Authorize(Roles = system_admin,tenant_admin,TenantAdmin) | 1 · 12 | 파일 선택 · 삭제 · 저장 | — | `api/settings/company` · `api/settings/company-image-state` · `api/settings/print-common` · `api/settings/company-image` | 002 · 019 |
| `SubscriptionBillingPage` 335줄 | 구독결제 관리 | `/settings/subscription-billing` | Authorize | 2 · 7 | 결제수단 등록 · 등록 | — | (서비스 경유) | 305 |
| `TaxInvoiceCertPage` 293줄 | 전자세금계산서 인증서 등록 | `/settings/tax-invoice-cert` | Authorize | 0 · 1 | 발급 가이드 · 인증서 재등록 (갱신) · 인증서 삭제 | — | (서비스 경유) | 225 |
| `UserInfoPage` 404줄 | 사용자정보설정 | `/settings/user-info` · `/company` | Authorize(Roles = system_admin,tenant_admin,TenantAdmin) | 0 · 27 | 기본 사업장 정보 변경 요청 · 우편번호 찾기 · 닫기 | — | `api/landing/device/register` | 001 · 023 · 305 |

### Pages/Setup

| 화면(파일) | 제목 | 주소 | 화면 표식 | 표 · 입력 칸 | 단추(글자로 뽑힌 것) | 대화상자 | 부르는 서버 입구 | 기능 |
|---|---|---|---|---|---|---|---|---|
| `LicenseSetupPage` 494줄 | 히트판 ERP 첫 설치 — 라이선스 등록 | `/setup/license` | AllowAnonymous | 0 · 14 | — | — | `api/setup/bootstrap` · `api/setup/create-parent` | 348 |

### Pages/Stock

| 화면(파일) | 제목 | 주소 | 화면 표식 | 표 · 입력 칸 | 단추(글자로 뽑힌 것) | 대화상자 | 부르는 서버 입구 | 기능 |
|---|---|---|---|---|---|---|---|---|
| `StockAdjustPage` 257줄 | 재고 실사·조정 | `/stock/adjust` | Authorize | 1 · 6 | 조정 · 조회 | — | `api/warehouses` · `api/stock/adjust` · `api/stock/adjust/history` | 054 |
| `StockLedgerPage` 162줄 | 각종 수불부 | `/stock/ledger` | Authorize | 1 · 5 | 조회 · 인쇄 | — | `api/reports/stock-ledger` | 056 |
| `StockTransferPage` 348줄 | 재고이송 | `/stock/transfer` | Authorize | 1 · 5 | 이송 | — | `api/warehouses` · `api/stock/balance` · `api/stock/transfer` · `api/stock/transfer/history` | 055 |
| `StockTransferStatusPage` 154줄 | 재고이송 현황 | `/stock/transfer-status` | Authorize | 1 · 3 | 조회 · 엑셀 · 인쇄 | — | `api/stock/transfer/history` | 055 |
| `WarehouseManagePage` 312줄 | 창고 관리 | `/stock/warehouse-manage` | Authorize | 1 · 7 | 창고 추가 · 우편번호 찾기 · 취소 · 저장 | — | `api/warehouses` · `api/warehouses/{}` | 053 |
| `WarehouseSplitPage` 207줄 | 창고분리 (자사/위탁) | `/stock/warehouse-split` | Authorize | 1 · 0 | — | — | `api/stock/warehouse-split` | 053 · 057 |

### Pages/Support

| 화면(파일) | 제목 | 주소 | 화면 표식 | 표 · 입력 칸 | 단추(글자로 뽑힌 것) | 대화상자 | 부르는 서버 입구 | 기능 |
|---|---|---|---|---|---|---|---|---|
| `CsInboxPage` 332줄 | @(_isHq ? "본사 안내" : "CS 답변") | `/support/cs/{RequestId}` | Authorize | 0 · 1 | 평가 보내기 | — | `api/cs/requests/{}/replies` · `api/cs/replies/{}/read` · `api/cs/requests/{}/rating` | 344 |
| `CsNoticePage` 256줄 | 본사공지사항 | `/support/notice` | Authorize | 0 · 0 | — | — | `api/cs/requests` | 345 |
| `CsRequestPage` 271줄 | 고객지원 요청 | `/support/cs` | Authorize | 0 · 3 | — | — | `api/cs/requests` | 344 |

### Pages/Tax

| 화면(파일) | 제목 | 주소 | 화면 표식 | 표 · 입력 칸 | 단추(글자로 뽑힌 것) | 대화상자 | 부르는 서버 입구 | 기능 |
|---|---|---|---|---|---|---|---|---|
| `CertificatePage` 233줄 | 범용인증서 관리 — 히트판 ERP | `/tax/certificate` | Authorize | 1 · 0 | 인증서 등록 | `CertificateUploadDialog` | `api/certificates` · `api/certificates/{}/primary` · `api/certificates/{}` | 225 |

## §3 부품 · 대화상자 · 틀 (주소 없음)

| 파일 | 줄 | 쓰는 곳 | 기능 |
|---|---|---|---|
| `App.razor` | 69 | 못 찾음 | — |
| `Components/Common/CommsRecoveryBanner.razor` | 186 | `MainLayout` | 379 |
| `Components/Common/ConfirmDialog.razor` | 119 | 못 찾음 | — |
| `Components/Common/CooltimePrompt.razor` | 410 | `MainLayout` | 304 |
| `Components/Common/CsReplyBadge.razor` | 106 | `MainLayout` | 344 |
| `Components/Common/DailyBriefingModal.razor` | 392 | `Dashboard` | 378 |
| `Components/Common/DeviceAuthGate.razor` | 814 | `Login` · `MainLayout` | 325 |
| `Components/Common/DocumentPrintPreviewDialog.razor` | 330 | 못 찾음 | 218 |
| `Components/Common/EmailSendDialog.razor` | 203 | `DeliveryPage` · `PurchaseOrderPage` · `PurchaseReceiptPage` · `QuotationPage` · `ReturnPage` · `SalesOrderPage` 외 2 | — |
| `Components/Common/EmptyState.razor` | 80 | `BackupPage` · `BankTransactionsPage` · `BillsPage` · `CardPaymentsPage` · `CollectionPage` · `ESignHistoryPage` 외 6 | — |
| `Components/Common/FaxSendDialog.razor` | 162 | 못 찾음 | 220 |
| `Components/Common/FormTemplateEditorDialog.razor` | 1923 | `FormTemplatesPage` | 020 |
| `Components/Common/ItemSpecAutocomplete.razor` | 109 | `DeliveryGrid` · `PurchaseOrderGrid` · `PurchaseReceiptGrid` · `PurchaseReturnGrid` · `QuotationGrid` · `SalesOrderGrid` 외 1 | 044 |
| `Components/Common/ItemSpecManager.razor` | 176 | `ItemDetail` | 044 |
| `Components/Common/ItemTypeChip.razor` | 26 | `DeliveryGrid` | — |
| `Components/Common/KpiCard.razor` | 79 | `BankTransactionsPage` · `BillsPage` · `CardPaymentsPage` · `CertificatePage` · `CollectionPage` · `PaymentPage` 외 4 | — |
| `Components/Common/LeaveCalendar.razor` | 215 | `Dashboard` | — |
| `Components/Common/LoadFailedState.razor` | 83 | `AiAssistantPage` · `ApprovalSettingsPage` · `AutoLogoutSettingsPage` · `PermissionPage` · `PositionsPage` · `Settings` 외 1 | — |
| `Components/Common/MainPcGate.razor` | 266 | `DeviceAuthGate` · `MainLayout` | 327 |
| `Components/Common/MainPcOnly.razor` | 103 | `BackupPage` · `DataResetPage` · `LocalRollbackPage` · `ManualUpdatePage` | 327 |
| `Components/Common/PageHeader.razor` | 48 | `AbsencePage` · `AccountsPage` · `AiAssistantPage` · `AnnualLeaveGrantPage` · `BackupPage` · `BankTransactionsPage` 외 40 | — |
| `Components/Common/PartnerAgingBadge.razor` | 35 | `Partners` | — |
| `Components/Common/PriceHintCell.razor` | 119 | `DeliveryGrid` · `PurchaseOrderGrid` · `PurchaseReceiptGrid` · `PurchaseReturnGrid` · `QuotationGrid` · `SalesOrderGrid` 외 1 | — |
| `Components/Common/RollbackProgressOverlay.razor` | 203 | `LocalRollbackPage` | — |
| `Components/Common/ScheduleEditModal.razor` | 407 | `Dashboard` | — |
| `Components/Common/SectionCard.razor` | 61 | `AiAssistantPage` · `BackupPage` · `BankTransactionsPage` · `BillsPage` · `CardPaymentsPage` · `CollectionPage` 외 7 | — |
| `Components/Common/SettingToggleRow.razor` | 38 | `AutoLogoutSettingsPage` · `Settings` | — |
| `Components/Common/StepUpDialog.razor` | 123 | 못 찾음 | 322 |
| `Components/Common/SwapDoneNotice.razor` | 140 | `LocalRollbackPage` · `ManualUpdatePage` | — |
| `Components/Common/TermsConsentBanner.razor` | 85 | `MainLayout` | 323 |
| `Components/Common/UnifiedCalendar.razor` | 301 | `Dashboard` | — |
| `Components/Common/UnifiedDayDetailModal.razor` | 396 | `Dashboard` | — |
| `Components/Common/UpdateConsentGate.razor` | 240 | `Login` · `MainLayout` | 336 |
| `Components/Common/UpdateProgressOverlay.razor` | 326 | `UpdateConsentGate` | 336 |
| `Components/Mobile/MobileDocList.razor` | 213 | `MobilePurchaseOrderPage` · `MobilePurchaseReceiptPage` · `MobileQuotationPage` · `MobileReturnPage` · `MobileSalesOrderPage` · `MobileTaxInvoicePage` | 362 |
| `Components/Purchase/PurchaseOrderGrid.razor` | 115 | `PurchaseOrderPage` | — |
| `Components/Purchase/PurchaseOrderList.razor` | 100 | `PurchaseOrderPage` | — |
| `Components/Purchase/PurchaseReceiptGrid.razor` | 105 | `PurchaseReceiptPage` | — |
| `Components/Purchase/PurchaseReceiptList.razor` | 163 | `PurchaseReceiptPage` · `ReturnPage` | 077 |
| `Components/Purchase/PurchaseReturnGrid.razor` | 173 | `ReturnPage` | 087 |
| `Components/Purchase/PurchaseReturnList.razor` | 103 | `ReturnPage` · `SalesReturnPage` | 084 |
| `Components/RedirectToLogin.razor` | 9 | `App` · `MainLayout` | — |
| `Components/Sales/DeliveryBulkEditDialog.razor` | 102 | `DeliveryPage` | — |
| `Components/Sales/DeliveryFooter.razor` | 85 | 못 찾음 | — |
| `Components/Sales/DeliveryForm.razor` | 103 | 못 찾음 | — |
| `Components/Sales/DeliveryGrid.razor` | 123 | `DeliveryPage` | — |
| `Components/Sales/QuotationGrid.razor` | 71 | `QuotationPage` | — |
| `Components/Sales/QuotationList.razor` | 70 | `QuotationPage` | — |
| `Components/Sales/SalesListDialog.razor` | 643 | `DeliveryPage` · `SalesReturnPage` | 212 |
| `Components/Sales/SalesOrderGrid.razor` | 104 | `SalesOrderPage` | — |
| `Components/Sales/SalesOrderList.razor` | 100 | `SalesOrderPage` | — |
| `Components/Sales/SalesReturnGrid.razor` | 180 | `SalesReturnPage` | — |
| `Components/Sales/TransactionGrid.razor` | 70 | 못 찾음 | — |
| `Components/Sales/TransactionList.razor` | 82 | 못 찾음 | — |
| `Components/Sales/WorkflowBreadcrumb.razor` | 39 | `DeliveryPage` · `PurchaseOrderPage` · `PurchaseReceiptPage` · `QuotationPage` · `ReturnPage` · `SalesOrderPage` 외 1 | — |
| `Components/Users/AccountSeatNoticeDialog.razor` | 90 | `EmployeePage` · `Users` | — |
| `Layout/AccountBadge.razor` | 118 | `TopHeader` | — |
| `Layout/ChatButton.razor` | 119 | `Sidebar` · `TopHeader` | — |
| `Layout/ChatPopup.razor` | 397 | `TopHeader` | 296 |
| `Layout/ChatbotBar.razor` | 478 | `TopHeader` | 346 |
| `Layout/EmptyLayout.razor` | 6 | `App` | — |
| `Layout/MainLayout.razor` | 127 | `App` | 304 · 325 · 323 · 327 · 336 · 379 |
| `Layout/MobileBottomNav.razor` | 104 | `MainLayout` | — |
| `Layout/MobileHeaderActions.razor` | 32 | `MainLayout` | — |
| `Layout/MultiTabBar.razor` | 154 | `TopHeader` | 380 |
| `Layout/NavLinkItem.razor` | 23 | 못 찾음 | — |
| `Layout/NotificationBell.razor` | 205 | `TopHeader` | 285 |
| `Layout/Sidebar.razor` | 765 | `MainLayout` | 001 · 009 · 015 · 016 · 017 · 021 |
| `Layout/TopHeader.razor` | 83 | `MainLayout` | 296 · 346 · 380 |
| `Pages/Approval/ApprovalCompletedPage.razor` | 120 | 못 찾음 | — |
| `Pages/Approval/ApprovalPendingPage.razor` | 177 | 못 찾음 | — |
| `Pages/Approval/ApprovalSentPage.razor` | 138 | 못 찾음 | — |
| `Pages/Finance/TaxExportPage.razor` | 391 | 못 찾음 | 266 |
| `Pages/HR/ChatDocPickerDialog.razor` | 137 | `ChatPage` | 296 |
| `Pages/HR/ChatNewRoomDialog.razor` | 185 | `ChatPage` | 296 |
| `Pages/HR/EasyAuthDialog.razor` | 82 | `LaborContractSignPage` | 300 |
| `Pages/HR/HrLeaveCreateDialog.razor` | 105 | `HrLeavePage` | — |
| `Pages/HR/HrLeaveRejectDialog.razor` | 55 | `HrLeavePage` | — |
| `Pages/HR/HrLeaveRequestPage.razor` | 232 | 못 찾음 | 291 |
| `Pages/HR/ResignationPanel.razor` | 306 | `LaborContractListPage` | 302 |
| `Pages/Sales/SalesProfitabilityPage.razor` | 192 | 못 찾음 | 215 |
| `Pages/Sales/SalesReturnPage.razor` | 155 | 못 찾음 | 211 · 083 |
| `Pages/Sales/SalesReturnStatusPage.razor` | 209 | 못 찾음 | 212 |
| `Pages/Sales/TaxInvoiceStatsPage.razor` | 227 | 못 찾음 | 224 |
| `Pages/Settings.razor` | 661 | 못 찾음 | 017 |
| `Pages/Settings/AiAssistantPage.razor` | 382 | 못 찾음 | — |
| `Pages/Settings/EmployeeResignDialog.razor` | 118 | `EmployeePage` | 012 |
| `Pages/Settings/MdbFolderBrowseDialog.razor` | 226 | `MdbMigration` | 329 |
| `Pages/Settings/RestoreConfirmDialog.razor` | 51 | `BackupPage` | 333 |
| `Pages/Tax/CertificateUploadDialog.razor` | 202 | `CertificatePage` | 225 |
| `Pages/Welcome.razor` | 10 | 못 찾음 | 355 |
| `Shared/Security/VirtualKeypad.razor` | 138 | 못 찾음 | — |
| `_Imports.razor` | 23 | 못 찾음 | — |
