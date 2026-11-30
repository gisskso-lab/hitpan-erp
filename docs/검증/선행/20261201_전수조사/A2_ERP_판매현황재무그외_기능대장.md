# A2 — ERP 판매·현황·재무·그룹웨어·그 밖 기능 대장 (전수조사 2026-12-01)

> **상태**: 🟢 1차 작성 끝 · 2026-12-01 · 작업 나무 HEAD `9a696dd7`(§2 는 앞 조사자가 `a7f735b5` 에서 잰 줄번호 그대로 · `origin/main` 과 같은지는 안 쟀다)
> **성격**: 사실 대장(읽기 전용). 고침안·설계안 없음. 코드·다른 문서 수정 0 · DB 접속 0 · 앱 실행 0.
> **짝 문서**: 같은 폴더 `A1_ERP_설정마스터매입_기능대장.md` (설정·마스터·매입 — REQ-E-001 ~ 094)
> **경로 줄임**: `C/` = `src/HitPan.API/Controllers/` · `S/` = `src/HitPan.Application/Services/` · `I/` = `src/HitPan.Infrastructure/` · `W/` = `src/HitPan.Web/` · `Tests/` = `src/HitPan.Tests/` · DDL = `installer/hitpan_db_clean.sql`

## §0 카드

| 칸 | 값 |
|---|---|
| 기능 수 | **124** (판매 33 · 현황 5 · 재무 22 · 그룹웨어/HR 26 · 그 밖 38) — 번호 REQ-E-200 ~ 357(영역마다 띄움) |
| 상태별 | 🟢 92 · 🟡 22 · ⬜ 3 · ❔ 7 |
| 🔴 한계 | **🟢 는 「화면 → API → 테이블이 코드 글자로 이어진다」는 뜻일 뿐, 「된다」가 아니다.** 한 번도 돌려 보지 않았다. 시험 근거도 파일 이름으로 맞춘 것이다(§4 #8). |
| 빠짐 점검 | 컨트롤러 67개 전부 줄에 배정(§5 · 빠진 것 0 · A1 로만 넘긴 것 12) · 화면 폴더 대조표 포함 |
| 대표가 든 예 | **판매 확정 → 재고·분개·거래처 잔액은 한 트랜잭션에 실린다(코드상 끊긴 자리 없음 · §2-2).** 그러나 **「미수」를 재는 자리가 넷이고 부가세 포함이 다르다** — 미수금 화면·분개·보기 = 공급가+부가세 / `partner_balance.total_sales` = 공급가만(§2-3) |
| 발견 1 | **세금계산서는 로컬 행만 만든다. 국세청 전송 구간이 없다** — 전송 공급자는 등록만 되고 주입받는 자리 0(§2-3) · 메뉴 2칸 「준비 중」(227) · 인증서 화면은 두 벌(225 · 226) |
| 발견 2 | **서버는 살아 있는데 들어가는 길이 없는 기능 7** — 판매반품 전 과정(211 · 212) · 수정세금계산서(223) · 명세서 일괄 저장(230) · 엑셀 일괄 등록(217) · 구독 결제(305) · 옛 결재라인 설정(281) |
| 발견 3 | **명세서별 미수 잔액은 판매반품액과 「명세서를 지정하지 않은 수금」을 빼지 않는다**(§2-3) — 장부·거래처 잔액 쪽은 뺀다 |
| 발견 4 | **보조장부 넷은 분개와 안 이어진다** — 현금출납장(255) · 어음(260) · 카드(261) · 은행 거래(262). 뒤 셋은 월마감 검사·권한 표식도 0. 급여·세금계산서 서비스에도 월마감 검사 0(265) |
| 발견 5 | **팩스는 모의 공급자 하나**(220 — 실제 송출 안 함) · 챗봇은 화면·메뉴만 닫히고 상단바 띠와 서버 문 14개는 등록돼 있음(346 · 347) |
| 발견 6 | **05 기능정의서에 절이 아예 없는 것**: 세금계산서 · 급여 · 판매반품 · 메신저 · 휴직 · 보고서 · 퇴직서 · CS · 업데이트 팝업 · 워치독 · 기기 관문(§3-3) / 낡은 기술 14건(§3-1) |
| 수동 분개 | 분개를 쓰는 길은 자동 분개 16개뿐 — 손으로 넣는 화면·API 없음(251) |
| 못 본 것 | 서비스·미들웨어·워치독 본문 대부분 · 화면 본문 · 본사로 나가는 값 · 시험의 질(§4 15건) |

## §1 기능 대장 표

- 상태: 🟢 화면+API+테이블이 코드 글자로 이어짐 / 🟡 일부만(입구가 닫혔거나 · 한쪽 끝이 없음) / ⬜ 문서·메뉴 문구엔 있는데 코드에 없음 / ❔ 판단 못 함
- 🔴 **🟢 는 「글자로 이어진다」는 뜻이지 「된다」가 아니다. 한 번도 돌려 보지 않았다.**
- 「기존 문서 대응」: 05 = `docs/개발/erp/05_기능정의서.md` 절 번호(01 요구사항정의서는 번호 없이 Stage 묶음뿐이라 `01 Stage4` 꼴) · 범위표 = `docs/검증/G0_범위동결_20261028/` 조각 행 ID(`01a-`=11·12 · `01b-`=13·14 · `S`=17 · `06-`=19 · `07-`=1A)
- 시험 근거 낱말: **글자** = 소스 글자를 읽는 게이트 · **모의** = 모의객체 시험 · **DB** = DB 붙여 도는 시험(이 조사에서 돌리지 않음). 파일은 `Tests/Integrity/…GateTests.cs` 꼴이며 이름만 적는다.
- API 칸의 `:숫자` 는 해당 컨트롤러 파일의 줄(HTTP 특성 줄).

### 1-1 판매 (REQ-E-200 ~ 232)

정책: `SalesController` · `QuotationController` · `TaxInvoiceController` · `CollectionController` 모두 클래스에 `SalesOnly`(각 파일 :11 · :13 · :16 · :13).

| 임시번호 | 업무 기능 | 메뉴 경로 | 화면 | API (파일:줄) | 주 테이블 | 상태 | 시험 근거 | 기존 문서 대응 | 비고 |
|---|---|---|---|---|---|---|---|---|---|
| REQ-E-200 | 견적서 등록·수정·삭제·조회 | 판매관리 > 견적서(작업 탭) `/quotations` | `W/Pages/Sales/QuotationPage.razor`(+`.cs`) | `C/QuotationController.cs` :37 · :61 · :85 · :105 · :124 → `S/QuotationService.cs:150` | `quotations` · `quotation_items` | 🟢 | SalesChainLink · SalesChainNoDuplicate(글자) | 01 Stage4 · 05 §4.1 · 01b-01 | 수정 = 품목 지우고 다시 넣음(§2-1 #1) |
| REQ-E-201 | 견적 → 수주 전환 | 견적서 화면 버튼 | 〃 | `QuotationController` :143 → `QuotationService.cs:302` | `sales_orders` · `sales_order_items` · `quotations.status` | 🟢 | SalesChainDupGuard(글자) | 05 §4.1 · 01b-01 | 전환된 견적은 삭제 차단 |
| REQ-E-202 | 견적현황 | 판매관리 > 견적현황 `/quotation-status` | `W/Pages/Sales/QuotationStatusPage.razor` | `C/ReportController.cs:22` → `S/ReportService.cs` | `quotations` | 🟢 | 없음 | 05 §4.2 · 01b-02 | |
| REQ-E-203 | 수주서 등록·수정·삭제·조회 | 판매관리 > 수주서(작업 탭) `/sales-orders` | `W/Pages/Sales/SalesOrderPage.razor`(+`.cs`) | `C/SalesController.cs` :21 · :31 · :68 · :82 · :103 → `S/SalesService.cs:48` | `sales_orders` · `sales_order_items` | 🟢 | `Tests/Workflow/SalesOrderDtoTests`(모의) · SalesStatusVocabulary(글자) | 01 Stage4 · 05 §4.3 · 01b-01 | 수정은 draft 만 · 삭제 = `is_deleted=1` |
| REQ-E-204 | 수주 → 거래명세서 전환(잔량만큼) | 수주서 화면 버튼 | 〃 | `SalesController` :119 → `SalesService.cs:1502` | `sales_deliveries` · `sales_delivery_items` | 🟢 | SalesRemainingQty(글자) | 05 §4.3 · 01b-01 | 잔량 0 이면 거절 |
| REQ-E-205 | 수주현황 | 판매관리 > 수주현황 `/sales-order-status` | `W/Pages/Sales/SalesOrderStatusPage.razor` | `ReportController` :45 | `sales_orders` 외 | 🟢 | 없음 | 05 §4.4 · 01b-03 | |
| REQ-E-206 | 거래명세서 등록·수정·삭제(draft)·조회 | 판매관리 > 거래명세서(작업 탭) `/deliveries` · `/sales` | `W/Pages/Sales/DeliveryPage.razor`(1,506줄) · `W/Pages/Sales.razor` | `SalesController` :134 · :194 · :212 · :230 · :245 → `SalesService.cs:112` | `sales_deliveries` · `sales_delivery_items` | 🟢 | DeliveryUpdateRowCount · P0DeliveryPath · SalesViewTypeReload(글자) | 01 Stage4 · 05 §4.5 · 01b-01 | 수주 없이 등록하면 수주를 `Closed`·자동 표시로 함께 만든다(§2-1 #5) · 수정·삭제 = `SalesManager` |
| REQ-E-207 | **거래명세서 확정 → 재고 차감 · 수불 원장 · 분개 · 거래처 잔액 · 월 집계** | 거래명세서 화면 「확정」 · 목록 일괄 확정 | 〃 (`W/Services/DeliveryService.cs:221`) | `SalesController` :155 · :168 → `SalesService.cs:406` → `S/AutoJournalHelper.cs:54` | `stock_ledger` · `item_stock` · `journal_entries` · `journal_lines` · `partner_balance` · `monthly_summary` · `sales_order_items` | 🟢 | `Tests/Workflow/SalesWorkflowTests`(모의) · MoneyFlowJournal · StockWarehouseIntegrity(글자) · `src/HitPan.IntegrationTests/Stock/StockNegativeGuardTests`·`Integrity/StockLedgerInsertOnlyTests`·`MonthlySummaryIdempotencyTests`(DB) | 01 Stage4 · 05 §4.5 · 01b-01 | 한 트랜잭션(§2-2). **확정 입구에는 `SalesManager` 정책이 없다**(삭제·취소에는 있음 — 컨트롤러 주석 :150 이 스스로 적음) |
| REQ-E-208 | 판매 확정 때 조립품 BOM 자재 자동 출고 | (확정 안) | — | `SalesService.cs:544` → `:1620`~ | `stock_ledger`(`bom_explosion`) · `item_stock` | 🟢 | BomWarehouseResolution · BomLevelProducible(글자) | 01b-01 · 01a-40 | |
| REQ-E-209 | 확정 거래명세서 취소(재고·분개·잔액 되돌림) | 거래명세서 화면 「확정취소」 | 〃 | `SalesController` :263 → `SalesService.cs:1205` | 위와 같음(역방향 INSERT) | 🟢 | ReturnDeliveryLink(글자) | 05 §4.5 · 01b-01 | 거래처 잔액은 증분이 아니라 다시 셈(§2-4) |
| REQ-E-210 | 부족 자재 자동 발주 후보 보기 · 자동 발주 만들기 | 거래명세서 화면 | `W/Services/DeliveryService.cs:604` · `:624` | `SalesController` :45 · :55 | `purchase_orders` 외(서비스 안은 안 엶) | ❔ | AutoChainPolicy · OrderAutoCreateAndCreatedBy(글자) | 문서 미등재 | 서버 쪽 쓰기 줄은 안 읽었다(§4) |
| REQ-E-211 | 판매반품 등록·수정·확정·취소·삭제 | **메뉴 없음**(Sidebar.razor 주석 「20260825작15 반품확인서 제거」) | `W/Pages/Sales/SalesReturnPage.razor` — `@page` 가 주석(:5) | `SalesController` :289 · :303 · :312 · :337 · :363 · :389 · :434 · :469 → `SalesService.cs:2601` · `:2801` | `sales_returns` · `sales_return_items` · `stock_ledger` · `item_stock` · `partner_balance` · `journal_*` | 🟡 | SalesReturnSeparation · SalesReturnSaveRouting · SalesReturnJournalSourceType · SalesReturnVisibleInList(글자) · SalesReturnDetailItemTenantGateDb(DB) | 01 Stage4(「판매반품」) · 01b-01 | **서버는 살아 있고 화면 주소만 닫힘.** 대체 길 = 확정취소 또는 마이너스 전표(사이드바 주석) |
| REQ-E-212 | 판매반품 현황 | 메뉴 없음 | `W/Pages/Sales/SalesReturnStatusPage.razor` — `@page` 주석 | `ReportController` :165 | `sales_returns` 외 | 🟡 | 없음 | 문서 미등재 | 211 과 같은 사유 |
| REQ-E-213 | 판매현황 | 판매관리 > 판매현황 `/sales/summary` | `W/Pages/Sales/SalesSummaryPage.razor` | `ReportController` :68 | `sales_deliveries` · `sales_delivery_items` | 🟢 | 없음 | 05 §4.6 · 01b-04 | |
| REQ-E-214 | 판매순위표 | 판매관리 > 판매순위표 `/sales/ranking` | `W/Pages/Sales/SalesRankingPage.razor` | `ReportController` :187 | 〃 | 🟢 | 없음 | 05 §4.6 · 01b-05 | |
| REQ-E-215 | 판매수익성분석 | 메뉴 감춤(`BetaClosedRoutes` · Sidebar :265 부근) | `W/Pages/Sales/SalesProfitabilityPage.razor`(주소는 `BetaClosedNoticePage` 가 받음) | `ReportController` :215 | 〃 | 🟡 | BetaClosedRoutes · BetaClosedServer(글자) | 05 §4.6 · 01b-06 | 닫힌 화면 — 서버 문은 그대로 |
| REQ-E-216 | 판매통계 | 판매관리 > 판매통계 `/sales/statistics` | `W/Pages/Sales/SalesStatisticsPage.razor` | `ReportController` :238 | 〃 | 🟢 | 없음 | 05 §4.6 · 01b-07 | |
| REQ-E-217 | 엑셀 올려서 전표 일괄 등록 | **메뉴 없음** · 직접 주소 `/sales/import` | `W/Pages/ExcelImportPage.razor`(:93 · :132) | `C/DocumentController.cs:218` · `:240` | 미확인 | ❔ | 없음 | 05 §4.7 | 화면으로 가는 링크를 `W/` 에서 못 찾음(`git grep -n 'sales/import' -- src/HitPan.Web` = `@page` 한 줄) |
| REQ-E-218 | 전표 PDF · 엑셀 내려받기 · 인쇄 미리보기(견적·수주·명세서 등) | 각 전표 화면 버튼 | 각 전표 화면 | `DocumentController` :53(내려받기 표) · :95(엑셀) · :143(PDF) · :816(미리보기) · :875(인쇄 안내) | 읽기 | 🟢 | DocumentPrintPreview · PdfConcurrentGeneration · TaxInvoicePdfRender · WatermarkRender(글자) | 05 §1.10 · 01a-7 | 양식 설정 쪽은 A1 |
| REQ-E-219 | 전표 메일 발송 · 발송 이력 · 거래처 메일 주소 불러오기 | 각 전표 화면 「메일」 | 각 전표 화면 | `C/EmailController.cs` :52 · :60 · :90 · :107 → `S/EmailService.cs` | `email_send_history` · `email_attachment_history` | 🟢 | ErpMailStubHonest · ReturnEmailKey(글자) | 05 §1.9 · 01a-9 | SMTP 설정(:25 · :34 · :43)은 A1 REQ-E-021 |
| REQ-E-220 | 전표 팩스 발송 · 팩스 설정 · 이력 | 전표 화면 팩스 대화창 | `W/Components/Common/FaxSendDialog.razor` | `C/FaxController.cs` :22 · :31 · :40 · :54 · :62 → `S/FaxService.cs` | `fax_settings` · `fax_send_history` | 🟡 | 없음 | 문서 미등재 | **공급자가 `MockFaxProvider` 하나 — 실제 송출 안 함**(`src/HitPan.API/Program.cs:168`~:171 주석이 스스로 적음) |
| REQ-E-221 | 세금계산서 발행(확정 명세서에서) | 계산서관리 > 전자세금계산서 발행 `/tax-invoice` | `W/Pages/Sales/TaxInvoicePage.razor` · `W/Services/TaxInvoiceApiService.cs:13` | `C/TaxInvoiceController.cs:27` → `S/TaxInvoiceService.cs:46` | `tax_invoices` · `sales_deliveries.tax_invoice_id` | 🟡 | `Tests/Workflow/TaxInvoiceWorkflowTests`(모의) · TaxInvoiceMigratedLock(글자) | 01 Stage4 · 01b-09 | **로컬 행만 만든다. 국세청 전송 구간 없음**(§2-3) — 05 에는 계산서 절이 없다 |
| REQ-E-222 | 세금계산서 발행이력 조회 · 취소 | 계산서관리 > 세금계산서 발행이력 `/sales/tax-invoice-history` | `W/Pages/Sales/TaxInvoiceHistoryPage.razor`(:107 · :180) | `TaxInvoiceController` :105 · :92 · :120 → `TaxInvoiceService.cs:433` | `tax_invoices` | 🟢 | 없음 | 01b-08 | |
| REQ-E-223 | 수정세금계산서 발행 | **부르는 화면 0** | — | `TaxInvoiceController` :61 → `TaxInvoiceService.cs:297` | `tax_invoices` | 🟡 | CreditNoteChain(글자) | 문서 미등재 | `git grep -n 'credit-notes' -- src/HitPan.Web` = 0건 |
| REQ-E-224 | 세금계산서 통계 | 메뉴 감춤(`BetaClosedRoutes`) `/tax-invoice-stats` | `W/Pages/Sales/TaxInvoiceStatsPage.razor`(닫힘) | (매입매출장 API 공유 — 화면 머리 주석) | `sales_deliveries` 외 | 🟡 | BetaClosedRoutes(글자) | 01b-11 | |
| REQ-E-225 | 범용인증서 올리기·대표 지정·상태·삭제 | 계산서관리 > 범용인증서 관리 `/tax/certificate` | `W/Pages/Tax/CertificatePage.razor` · `CertificateUploadDialog.razor` | `C/CertificateController.cs` :20 · :29 · :41 · :82 · :93 · :111 → `I/Services/TenantCertificateService.cs` | `tenant_certificates` | 🟡 | 없음 | 01b-10 | 인증서를 쓰는 전송 구간이 없다(221) |
| REQ-E-226 | 전자세금계산서 인증서 등록·삭제·보안 상태 | 계산서관리 > 전자세금계산서 인증서 `/settings/tax-invoice-cert` | `W/Pages/Settings/TaxInvoiceCertPage.razor` | `C/TaxInvoiceCertController.cs` :50 · :61 · :86 · :103 · :166 | 미확인(컨트롤러에 SQL 낱말 0) | 🟡 | PlatformKspEnvironment(글자 · 연관 추정) | 01a-25(12 조각 25행) | 225 와 인증서 화면이 **두 벌** |
| REQ-E-227 | 「전자세금계산서 관리」 · 「홈택스 연동 설정」 | 계산서관리 — 메뉴 줄에 `Disabled` + 「준비 중」(Sidebar :290 · :294) | 없음 | 없음 | — | ⬜ | — | 01b-09 주변 | 메뉴 글자만 있음 |
| REQ-E-228 | 수금 등록·삭제·목록(쪽 나눔) | 회계관리 > 수금 `/collections` | `W/Pages/Finance/CollectionPage.razor` | `C/CollectionController.cs` :26 · :40 · :59 · :71 → `S/CollectionService.cs:123` · `:198` | `collections` · `partner_balance` · `journal_*` | 🟢 | MoneyFlowJournal · P0EnvCollection(글자) | 01 Stage6 · 05 §6.13 · 01b-14 | 권한 표식 `COLLECTION` view/create/delete(:27~:72) |
| REQ-E-229 | 미수금 목록(명세서별 잔액) | 수금 화면 안 | 〃 | `CollectionController` :120 → `CollectionService.cs:432` | `sales_deliveries` − `collections`(읽을 때 계산) | 🟢 | LegacyBalanceFormula · LegacyBalanceMatch(글자) | 05 §6.13 · 01b-14 | **「미수」를 재는 자리가 넷이고 부가세 포함이 다르다**(§2-3) |
| REQ-E-230 | 거래명세서 여러 장 한 번에 저장 | **부르는 화면 0** | — | `C/DeliveryBatchController.cs:20` → `IDeliveryBatchService`(`Program.cs:99`) | `sales_deliveries` 외 | 🟡 | 없음 | 문서 미등재 | `git grep -n 'delivery/batch' -- src tests` = 0건 |
| REQ-E-231 | 모바일 판매 조회(견적·수주·거래명세서 목록/상세·계산서) | 휴대폰 너비 자동 진입 `/m/quotations` · `/m/sales-orders` · `/m/sales` · `/m/sales/{Id}` · `/m/tax-invoice` · `/more` | `W/Pages/Mobile/Mobile*.razor` · `W/Pages/More.razor` | 데스크톱과 같은 API | 읽기 | 🟢 | 없음 | 05 §10 · 07-6 · 07-8 ~ 07-11 | 조회 위주(작성 입구 없음 — 범위표 07-6 기록) |
| REQ-E-232 | 옛 주소 `/quotes` | 메뉴 없음 | `W/Pages/Quotes.razor`(5줄 · 제목만) | 없음 | — | ⬜ | — | — | 빈 화면 |

### 1-2 현황 (REQ-E-240 ~ 244)

> 현황 화면 중 **재고 현황·수불부·재고 조정·이송·창고분리**(A1 REQ-E-054 ~ 057) · **발주현황·매입현황·반품현황·매입순위표·매입통계**(A1 REQ-E-075 · 088 ~ 090)는 A1 대장에 있어 여기 다시 적지 않는다. **견적·수주·판매 현황/순위/통계**는 위 1-1 의 202 · 205 · 213 ~ 216, **세금계산서 이력·통계**는 222 · 224.

| 임시번호 | 업무 기능 | 메뉴 경로 | 화면 | API (파일:줄) | 주 테이블 | 상태 | 시험 근거 | 기존 문서 대응 | 비고 |
|---|---|---|---|---|---|---|---|---|---|
| REQ-E-240 | 대시보드 요약(매출·매입·재고·결재 대기 등 카드) | 로그인 뒤 첫 화면 `/` · `/dashboard` | `W/Pages/Dashboard.razor`(718줄) | `C/FinanceController.cs:138` → `S/FinanceService.cs:831` | 읽기: `sales_deliveries` · `purchase_receipts` · `purchase_returns` · `item_stock` · `items` · `partners` · `approval_documents` | 🟢 | LoginStock(글자 · 연관) | 05 §9.1 · 01a-1 | 대시보드 API 가 `FinanceController`(클래스 정책 `SalesOnly` :12) 안에 있다. :138 줄에는 `ACCOUNTING` 권한 표식이 없다(표식 줄 목록 :22 ~ :196 에 :139 없음) |
| REQ-E-241 | 통합 캘린더 — 월 보기 · 날짜별 상세 · 일정 등록·수정·삭제·완료 | 대시보드 안 | `Dashboard.razor` · `W/Services/UnifiedCalendarService.cs:16` ~ `:130` | `C/UnifiedCalendarController.cs` :30 · :157 · :258 · :309 · :358 · :385 (SQL 이 컨트롤러 안에 있음) | `schedules` · 읽기: `collections` · `bank_transactions` · `leave_requests` · `partners` · `employees` | 🟢 | 없음 | 05 §9.4 | |
| REQ-E-242 | 재고 부족 알림 기록 | (화면 못 찾음) | — | 쓰기 `I/Events/SyncEventPublisher.cs`(`stock_alerts` 2곳) · 읽는 API 못 찾음 | `stock_alerts` | ❔ | StockAlertIdempotency(글자) | 문서 미등재 | `git grep -n 'stock_alerts' -- src/HitPan.API src/HitPan.Application` = 마이그레이션 SQL 뿐 |
| REQ-E-243 | 목록 화면 엑셀 내보내기(공통) | 각 목록 화면 버튼 | `W/Services/GridExportService.cs` | `C/GridExportController.cs:59` | — | 🟢 | GridExcelFormat · GridBorderRender(글자) | 문서 미등재 | A1 REQ-E-033 과 같은 API |
| REQ-E-244 | 옛 주소 `/accounting` | 메뉴 없음 | `W/Pages/Accounting.razor`(5줄) | 없음 | — | ⬜ | — | 05 §6.1 | 05 §6.1 은 이 주소를 「회계」 화면으로 적었다 — 실제 회계장부는 `/accounting/ledger`(250) |

### 1-3 재무 (REQ-E-250 ~ 271)

정책: `FinanceController` 클래스 `SalesOnly`(:12) + 문마다 권한 표식 `ACCOUNTING`(:22 ~ :196) · `BillsCardsBankController` 는 `TenantOnly`(:14)뿐이고 권한 표식 0 · `MonthlyClosingController` 클래스 `TenantAdminOnly`(:12 — 조회 2문만 `TenantOnly` + `MONTHLY_CLOSING` :21 · :54) · `PayrollController` 는 `[Authorize]` + 문마다 `PAYROLL` 표식(조회 일부는 일부러 뺌 — 주석 :57 ~ :116).

| 임시번호 | 업무 기능 | 메뉴 경로 | 화면 | API (파일:줄) | 주 테이블 | 상태 | 시험 근거 | 기존 문서 대응 | 비고 |
|---|---|---|---|---|---|---|---|---|---|
| REQ-E-250 | 회계장부(시산표 · 분개 모아 보기) | 회계관리 > 회계장부 `/accounting/ledger` | `W/Pages/Finance/TrialBalancePage.razor` · `W/Services/AccountService.cs` | `C/FinanceController.cs:156` → `S/FinanceService.cs:1036` | 읽기 `journal_entries` · `journal_lines` · `accounts` | 🟢 | TrialBalance(글자) | 01 Stage6 · 05 §6.1 · 01b-12 | 기표 안 된 전표를 되짚는 `NOT EXISTS` 조회 포함(:1120 ~ :1152) |
| REQ-E-251 | **자동 분개** — 판매 확정·취소 · 판매반품 · 매입 확정 · 매입반품 · BOM 생산·분해 · 수금·지급(+취소) · 경비 · 급여 | (각 전표 확정 안) | — | `S/AutoJournalHelper.cs` — 판매 :54 · 판매취소 :109 · :201 · 매입 :248 · 매입반품 :155 · :402 · 판매반품 :304 · :354 · BOM :452 · :483 · 수금 :570 · :637 · 지급 :601 · :669 · 경비 :722 · 급여 :770 (16개) | `journal_entries` · `journal_lines`(INSERT ONLY) | 🟢 | MoneyFlowJournal · SalesReturnJournalSourceType(글자) | 01 Stage6 · 01b-12 | 부르는 곳: Sales · Purchase · Bom · Collection · Finance · Payroll · TaxInvoice 서비스(16개 모두 부르는 곳 있음). **수동 분개 입력 화면·API 는 없다**(`FinanceController` 16문에 분개 쓰기 문 0) |
| REQ-E-252 | 정합성 검사(음수 재고 · `item_stock` 누락 · 원장 불일치 · 미기표 전표 등) | 회계관리 > 정합성 검사 `/accounting/integrity` | `W/Pages/Finance/IntegrityCheckPage.razor`(+`.cs`) | `FinanceController` :115 → `FinanceService.cs:543` | 읽기 전용 | 🟢 | ChainIntegrityCheck(글자) | 01b-13 | 05 에 없음 |
| REQ-E-253 | 지급 등록·삭제·목록 | 회계관리 > 지급 `/payments` | `W/Pages/Finance/PaymentPage.razor` · `W/Services/CollectionPaymentService.cs` | `C/CollectionController.cs` :84 · :95 · :107 → `S/CollectionService.cs:299`~ · `:380`~ | `payments` · `partner_balance` · `journal_*` | 🟢 | MoneyFlowJournal(글자) | 01 Stage6 · 05 §6.14 · 01b-15 | 월마감 검사(:299 · :380) · 분개 `RecordPaymentAsync`(:346) · 취소(:407) · 권한 표식 `PAYMENT` |
| REQ-E-254 | 미지급 목록 | 지급 화면 안 | 〃 | `CollectionController` :130 | 읽기 `purchase_receipts` · `purchase_returns` · `payments` | 🟢 | LegacyBalanceFormula(글자) | 05 §6.14 · 01b-15 | |
| REQ-E-255 | 현금출납장 등록·삭제·조회 | 회계관리 > 현금출납장 `/accounting/cashbook` | `W/Pages/Finance/CashbookPage.razor` | `FinanceController` :21 · :30 · :41 → `FinanceService.cs:29` · `:57` · `:98` | `cashbook` | 🟡 | 없음 | 05 §6.12 · 01b-16 | 등록은 월마감 검사(:60)+트랜잭션(:61). **`FinanceService` 안에서 분개를 부르는 곳은 경비(:446) 하나뿐 — 출납장 등록은 분개를 만들지 않는다** |
| REQ-E-256 | 매입매출장 | 회계관리 > 매입매출장 `/accounting/purchase-sales` | `W/Pages/Finance/PurchaseSalesLedgerPage.razor` | `FinanceController` :53 → `FinanceService.cs:113` | 읽기 `sales_deliveries` · `purchase_receipts` · `purchase_returns` | 🟢 | PurchaseReturnInReports(글자) | 05 §6.6 · 01b-17 | |
| REQ-E-257 | 부가세 신고자료(매출·매입 세액 집계) | 회계관리 > 부가세 신고자료 `/accounting/vat` | `W/Pages/Finance/VatReportPage.razor` | `FinanceController` :64 → `FinanceService.cs:199` | 읽기 | 🟢 | 없음 | 05 §6.7 · 01b-18 | |
| REQ-E-258 | 경비 등록 · 처리(승인 시 분개) | 회계관리 > 경비 처리 `/accounting/expenses` | `W/Pages/Finance/ExpensesPage.razor` | `FinanceController` :77 · :87 · :102 → `FinanceService.cs:306` · `:373`(분개 :446) | `expenses` · `journal_*` | 🟢 | ExpenseLink · HrExpenseScope(글자) | 01 Stage6 · 05 §6.3 · 01b-20 | 같은 경비 두 번 기표 방지(:415) · 비목 → 계정 맵(:365 ~ :370) |
| REQ-E-259 | 손익 현황 | 회계관리 > 손익 현황 `/accounting/profit` | `W/Pages/Finance/ProfitPage.razor` | `FinanceController` :126 → `FinanceService.cs:463` | 읽기 | 🟢 | 없음 | 05 §6.5 · 01b-21 | |
| REQ-E-260 | 어음 등록 · 상태 변경 · 목록 | 회계관리 > 어음 관리 `/accounting/bills` | `W/Pages/Finance/BillsPage.razor` | `C/BillsCardsBankController.cs` :25 · :36 · :44 → `S/BillsCardsBankService.cs:26` · `:52` · `:72` | `bills` | 🟡 | 없음 | 05 §6.11 · 01b-22 | **분개·월마감·권한 표식 모두 0**(`BillsCardsBankService.cs` 에 `AutoJournalHelper`·`EnsureNotClosed` 0건) — 혼자 서는 보조장부 |
| REQ-E-261 | 카드 결제 등록 · 조회 | 회계관리 > 카드 결제 `/accounting/card-payments` | `W/Pages/Finance/CardPaymentsPage.razor` | 〃 :53 · :62 · :70 → `:89` · `:110` · `:141` | `card_payments` · `card_payment_lines` | 🟡 | 없음 | 05 §6.10 · 01b-23 | 260 과 같음 |
| REQ-E-262 | 은행 거래내역 등록 · 조회 | 회계관리 > 은행 거래내역 `/accounting/bank-transactions` | `W/Pages/Finance/BankTransactionsPage.razor` | 〃 :79 · :92 → `:190` · `:220` | `bank_transactions` | 🟡 | 없음 | 05 §6.9 · 01b-24 | 260 과 같음(통합 캘린더 241 이 읽음) |
| REQ-E-263 | 계정과목 조회·등록·수정·삭제 | 회계관리 > 계정과목 `/accounting/accounts` | `W/Pages/Finance/AccountsPage.razor` | `FinanceController` :166 · :175 · :185 · :195 → `FinanceService.cs:1191` ~ `:1245` | `accounts` | 🟢 | 없음 | 05 §6.2 · 01b-25 | |
| REQ-E-264 | 월마감 · 마감 풀기 · 마감 상태·점검 | 회계관리 > 월마감 `/accounting/monthly-closing` | `W/Pages/Finance/MonthlyClosingPage.razor` | `C/MonthlyClosingController.cs` :20 · :31 · :42 · :53 → `S/MonthlyClosingService.cs:29` · `:93` · `:151` | `monthly_closing` · `monthly_summary` | 🟢 | MonthlySummary(글자) · `IntegrationTests/Integrity/MonthlySummaryIdempotencyTests`(DB) | 01 Stage6 · 05 §6.4 · 01b-26 | 마감·풀기는 `TenantAdminOnly` |
| REQ-E-265 | 마감된 달 전표 차단 | (각 전표 저장·확정 안) | — | `S/ApprovalTriggerHelper.cs`(`EnsureNotClosedAsync`) — 부르는 곳: Sales 3 · Purchase 3 · Collection 7 · Finance 2 · Hr 1 | `monthly_closing` 읽기 | 🟢 | 없음 | 05 §6.4 | **`PayrollService.cs` · `BillsCardsBankService.cs` · `TaxInvoiceService.cs` 에는 0건**(`git grep -cE 'EnsureNotClosed(InTx)?Async\(' -- src/HitPan.Application`) |
| REQ-E-266 | 세무사 자료 보내기 | 메뉴 감춤(`BetaClosedRoutes`) `/accounting/export` | `W/Pages/Finance/TaxExportPage.razor`(390줄 · 닫힘) | 못 찾음(화면 안에 `api/` · 서비스 호출 낱말 0) | — | ❔ | BetaClosedRoutes(글자) | 05 §6.8 · 01b-27 | |
| REQ-E-267 | 급여 명세 작성 · 확정 · 지급 처리(분개) · 취소 | 회계관리 > 급여 관리 `/accounting/payroll` | `W/Pages/Finance/PayrollManagePage.razor`(858줄) · `W/Services/PayrollService.cs` | `C/PayrollController.cs` :119 · :141 · :171 · :185 · :206 · :225 · :246 · :330 → `S/PayrollService.cs:248` · `:511` · `:576`(분개 :656) · `:669` | `payroll_slips` · `payroll_slip_lines` · `journal_*` | 🟢 | Payroll · PayrollScreenSeparation(글자) | 01 Stage6 · 01b-19 | 금액은 손으로 넣는다(자동 계산 아님 — 서비스 주석). 지급 처리 때만 분개. 같은 명세 두 번 기표 방지(:629). 05 에는 급여 절이 없다 |
| REQ-E-268 | 퇴직금 작성 · 확정 | 급여 관리 화면 안 | 〃 | `PayrollController` :275 · :289 · :310 → `PayrollService.cs:697` · `:748` · `:859` | `severance_payments` | 🟢 | Payroll(글자) | 문서 미등재 | |
| REQ-E-269 | 급여명세서 PDF 내려받기 · 메일 발송(미리보기 포함) | 급여 관리 화면 | 〃 | `PayrollController` :375 · :424 · :449 → `S/PayslipMailService.cs` | `payroll_slips` · `email_send_history` | 🟢 | PayslipDownload · PayslipMail · PayslipSendPopup · PayslipSendScreen(글자) | 문서 미등재 | |
| REQ-E-270 | 급여 조회(직원 본인 것) | 그룹웨어 > 급여 조회 `/hr/payroll` | `W/Pages/HR/PayrollPage.razor` | `PayrollController` :119 · :141 · :375 | `payroll_slips` | 🟢 | PayrollScreenSeparation(글자) | 01b-29 | 조회 문에는 권한 표식을 일부러 안 걸고 서버가 본인 것만 준다(주석 :57 ~ :116) |
| REQ-E-271 | 휴직 급여 반영 자료 | 급여 관리 화면(문맥) | 〃 | `C/AbsenceController.cs:71`(`pay`) | `employee_leave_of_absence` | 🟢 | Absence(글자) | 문서 미등재 | `PayrollService` 도 같은 표를 읽음 |

### 1-4 그룹웨어 · HR (REQ-E-280 ~ 305)

> 사원관리 `/employees` · 직급 `/settings/positions` · 직원 계정은 A1(REQ-E-003 ~). 여기는 결재 · 부서 · 근태 · 휴가 · 보고서 · 경비 신청 · 메신저 · 계약/퇴직.

| 임시번호 | 업무 기능 | 메뉴 경로 | 화면 | API (파일:줄) | 주 테이블 | 상태 | 시험 근거 | 기존 문서 대응 | 비고 |
|---|---|---|---|---|---|---|---|---|---|
| REQ-E-280 | 결재 설정(문서 종류별 켬/끔 · 결재선 = 사람 지정) | 그룹웨어 > 결재 설정 `/settings/approval` | `W/Pages/Settings/ApprovalSettingsPage.razor` · `W/Services/ApprovalService.cs` | `C/ApprovalController.cs` :33 · :44 · :57 · :68 → `S/ApprovalService.cs` | `approval_settings` · `approval_lines` | 🟢 | ApproverCandidate · ApprovalDocTypeWiring · OwnerPosition(글자) | 05 §1.7 · 01a-12 | 클래스 정책 `TenantOnly`(:14 부근) |
| REQ-E-281 | 결재라인 설정(옛 화면) | **메뉴에서 내림** · 직접 주소 `/settings/approval-lines` | `W/Pages/Settings/ApprovalLinesPage.razor` | `C/ApprovalLineController.cs` :21 · :30 · :40 · :49 · :58 → `S/ApprovalLineService.cs` | `approval_lines` · `approval_line_steps` | 🟡 | 없음 | 05 §1.6 | 사이드바 주석(2026-08-09): 「그 화면이 저장하던 표는 실제 결재 흐름이 읽지 않아 … 결재가 걸리지 않았다」 — 화면·주소·API 는 살아 있음 |
| REQ-E-282 | 결재 올리기(상신) | 각 신청 화면 · 결재관리 [결재 올리기] | 각 신청 화면 | `ApprovalController` :83 → `ApprovalService.cs` · `S/ApprovalTriggerHelper.cs` | `approval_documents` · `approval_doc_lines` | 🟢 | GroupwareStage4 · ErpApprovalSeparation(글자) | 05 §8 · 01b-37 | **ERP 전표 7종(견적·수주·명세서·발주·매입·판매반품·매입반품)은 결재 대상에서 뺀다**(`ApprovalService.cs:211` `ErpDocTypes` · `:272` · `:1193`) |
| REQ-E-283 | 결재관리 — 대기 · 보낸 · 완료 목록 · 문서 상세 · 문서 종류 거름 | 그룹웨어 > 결재관리 `/approval`(대기 건수 배지) · 옛 주소 `/approval/pending` · `/sent` · `/completed` | `W/Pages/Approval/ApprovalManagePage.razor` · `ApprovalRedirectPage.razor`(옛 3주소) · `ApprovalPendingPage` · `ApprovalSentPage` · `ApprovalCompletedPage`(주소 없음) | `ApprovalController` :104 · :117 · :130 · :159 · :190 · :201 | `approval_documents` · `approval_doc_lines` · `approval_history` | 🟢 | MyLevelApprovalView · ApprovalRetiredAccess(글자) · ApprovalRetiredAccessGateDb(DB) | 05 §8.1 ~ 8.3 · 01b-37 | 05 는 세 화면으로 적음 — 지금은 한 화면 + 콤보 2개 |
| REQ-E-284 | 결재 처리(승인·반려) → 연결 문서 상태 반영 | 결재관리 화면 | 〃 | `ApprovalController` :214 → `ApprovalService.cs` — 연차 :835 · :842 · 휴직 :876 · :894 · 초과근무 :933 · :940 · 보고서 :958 · :965 · 경비 신청 :1004 · 경비 :1024 | `approval_doc_lines` · `approval_history` · `leave_requests` · `employee_leave_of_absence` · `overtime` · `hr_reports` · `hr_expense_requests` · `expenses` | 🟢 | ApprovalDocTypeWiring · ResignApprovalLine(글자) | 05 §8 · 01b-37 | |
| REQ-E-285 | 실시간 알림(알림 종) — 결재 · 메신저 · 전표 이벤트 등 | 상단바 알림 아이콘 | `W/Services/NotificationClient.cs` | 허브 `/hubs/notify`(`src/HitPan.API/Program.cs:844` · `src/HitPan.API/Hubs/NotificationHub.cs:37`) · 보내기 `src/HitPan.API/Services/SignalRNotificationService.cs:41` | **저장 표 못 찾음**(`git grep -ohE '(FROM\|INTO\|UPDATE)\s+notifications?[a-z_]*' -- src` = 0건) | 🟢 | ApprovalNotify · ChatNotificationRoute · DeviceApprovalNotify(글자) | 06-14 · 06-19 · 06-27 | 알림을 부르는 서비스: Approval · Absence · Chat · Finance · Hr · LeaveRequest · Purchase · Sales · WorkReport · `AuthController`. 접속 중일 때만 가는 구조로 읽힌다(저장 표 없음 — 돌려 보지 않음) |
| REQ-E-286 | 부서 관리(등록·수정·삭제·목록) | 그룹웨어 > 부서 관리 `/hr/departments`(관리자에게만 보임) | `W/Pages/HR/HrDepartmentsPage.razor` | `C/DepartmentController.cs` :35 · :45 · :64 · :84 → `S/DepartmentService.cs` | `departments` | 🟢 | DeptPositionAutoCreate(글자) | 05 §7.2 · 01b-28 | 클래스 `TenantAdminOnly` |
| REQ-E-287 | 직원 현황(조회 전용) · 직위 화면 | **메뉴에서 내림** · `/hr/employees` · `/hr/positions` | `W/Pages/HR/HrEmployeesPage.razor`(152줄) · `HrPositionsPage.razor`(179줄) | 사원·직급 API(A1) | `employees` · `positions` | 🟡 | 없음 | 05 §7.1 · §7.3 | 사이드바 주석: 목록 API 가 관리자 전용이라 일반 직원은 빈 화면 → 메뉴에서 내림 |
| REQ-E-288 | 근태 — 출근·퇴근 찍기 · 목록(기간) | 그룹웨어 > 근태 관리 `/hr/attendance`(옛 `/hr/attendance-calendar`) | `W/Pages/HR/HrAttendancePage.razor` · `W/Services/HrService.cs` | `C/HrController.cs` :20 · :33 · :44 → `S/HrService.cs` | `attendance` | 🟢 | GroupwareStage0(글자) | 05 §7.4 · §7.5 · 01b-30 | 클래스 `TenantOnly` |
| REQ-E-289 | 근태 대리 입력 · 퇴근 시각 정정 · 정정 이력 | 근태 관리 화면 | 〃 | `HrController` :70 · :84 · :104 · :122 | `attendance` · `audit_trail` | 🟢 | AttendanceProxy(글자) | 01b-30 | |
| REQ-E-290 | 초과근무 신청 · 목록 · 승인 | 그룹웨어 > 초과근무 `/hr/overtime` | `W/Pages/HR/HrOvertimePage.razor` | `HrController` :135 · :144 · :156 | `overtime` · `approval_documents` | 🟢 | OvertimeApproverGate(글자) | 05 §7.7 · 01b-31 | |
| REQ-E-291 | 연차 신청 · 승인 · 반려 · 휴가 달력 · 전사 현황 | 그룹웨어 > 연차신청 `/hr/leave`(옛 `/hr/leave-status` · `/hr/leave-calendar` · `/hr/leave-request`) | `W/Pages/HR/HrLeavePage.razor` · `HrLeaveCreateDialog` · `HrLeaveRejectDialog` · `HrLeaveRequestPage.razor`(주소 없음) | `C/LeaveRequestController.cs` :23 · :39 · :56 · :87 · :110 → `S/LeaveRequestService.cs` · `LeaveBalanceHelper.cs` | `leave_requests` · `employees` | 🟢 | GroupwareStage4(글자) | 05 §7.6 · 01b-32 | |
| REQ-E-292 | 연차 부여 — 제안값 → 확정 · 부여 내역 · 회사 연차 정책 | 사원관리 화면 탭 · 직접 주소 `/hr/annual-leave` | `W/Pages/HR/AnnualLeaveGrantPage.razor` · `W/Services/AnnualLeaveService.cs` | `C/AnnualLeaveController.cs` :48 · :67 · :90 · :102 · :113 → `S/AnnualLeaveService.cs` | `annual_leave_grants` · `labor_policy_settings` | 🟢 | AnnualLeaveEngine(글자) | 05 §7.6 | 제안 → 사람이 확정하는 꼴 |
| REQ-E-293 | 휴직 신청 · 상신 · 승인 · 반려 · 취소 · 복직 처리 · 사원 상태 동기화 | 그룹웨어 > 휴직신청 `/hr/absence` | `W/Pages/HR/AbsencePage.razor` · `W/Services/AbsenceService.cs` | `C/AbsenceController.cs` :33 · :48 · :86 · :91 · :120 · :144 · :164 · :178 · :201 · :221 → `S/AbsenceService.cs` | `employee_leave_of_absence` · `employees`(재직/휴직 상태) | 🟢 | Absence(글자) | 01b-33 | 승인·반려·복직·동기화 = `TenantAdminOnly` |
| REQ-E-294 | 보고서관리(일일·주간·월간·경위서·출장/외근) 작성·수정·제출·삭제 | 그룹웨어 > 보고서관리 `/hr/reports` | `W/Pages/HR/WorkReportPage.razor` | `C/WorkReportController.cs` :35 · :73 · :108 · :147 · :180 · :213 → `S/WorkReportService.cs` | `hr_reports` · `approval_documents` | 🟢 | WorkReport(글자) | 01b-34 | 05 에 없음 |
| REQ-E-295 | 경비 신청(직원) · 내 신청 현황 | 그룹웨어 > 경비처리 `/hr/expense-request`(옛 `/hr/expense-status`) | `W/Pages/HR/HrExpenseRequestPage.razor` | `HrController` :203 · :228 | `hr_expense_requests` | 🟢 | HrExpenseScope · ExpenseLink(글자) | 05 §7.8 · 01b-35 | 결재 승인 때 `hr_expense_requests` 와 `expenses` 를 함께 고침(`ApprovalService.cs:1004` · `:1024`) → 회계 경비(258)로 이어지는 자리 |
| REQ-E-296 | 메신저 — 방 목록 · 1:1/부서/단체 방 만들기 · 나가기 · 대화 상대 후보 | 상단바 메신저 버튼(팝업창) · `/chat` · `/chat-window` | `W/Pages/HR/ChatPage.razor` · `ChatWindowPage.razor` · `ChatNewRoomDialog.razor` · `W/Layout/ChatPopup.razor` | `C/ChatController.cs` :48 · :61 · :80 · :180 → `S/ChatService.cs` | `chat_rooms` · `chat_room_members` | 🟢 | Chat · ChatWindow(글자) · BetaClosedChat · BetaClosedChatHttp | 06-1 ~ 06-7 · 06-20 · 06-26 | 메뉴에서 내리고 아이콘으로만(사이드바 주석 2026-08-24). 05 에 메신저 절 없음 |
| REQ-E-297 | 메신저 — 메시지 불러오기 · 보내기 · 읽음 처리 · 안 읽은 수 · 내 메시지 숨기기 | 〃 | 〃 | `ChatController` :93 · :124 · :151 · :289 · :167 | `chat_messages` · `chat_room_members` | 🟢 | Chat(글자) | 06-8 ~ 06-13 · 06-21 · 06-25 | |
| REQ-E-298 | 메신저 — 파일 보내기 · 내려받기 · 사용량 조회 | 〃 | 〃 | `ChatController` :208 · :244 · :274 | `chat_files` · `chat_file_settings` | 🟢 | `Tests/LocalSwap/LocalSwapChatFiles…`(글자) | 06-15 · 06-16 · 06-22 ~ 06-24 | |
| REQ-E-299 | 메신저 — 그룹웨어 문서 연결(고르기 → 보내기) | 〃 | `W/Pages/HR/ChatDocPickerDialog.razor` | `ChatController` :192 | 읽기 `payroll_slips` · `leave_requests` · `labor_contracts` · `hr_reports` 외 | 🟢 | ChatDocumentColumn(글자) | 06-17 · 06-18 | |
| REQ-E-300 | 근로계약서 작성 · 발송 · 서명 | 그룹웨어 > 입사/퇴사 `/hr/labor-contracts` · `/create` · `/{Id}/sign` | `W/Pages/HR/LaborContractListPage.razor` · `LaborContractCreatePage.razor` · `LaborContractSignPage.razor` | `C/LaborContractController.cs` :27 · :41 · :53 · :73 · :93 → `I/Services/LaborContractService.cs` | `labor_contracts` · `esign_records` | 🟢 | 없음 | 05 §7.9 · 01b-36 | |
| REQ-E-301 | 전자서명 이력 조회 · 서명 · 무효화 | 입사/퇴사 화면 「서명 이력」 탭 · `/hr/esign-history` | `W/Pages/HR/ESignHistoryPage.razor` · `W/Services/ESignService.cs` | `C/ESignController.cs` :26 · :40 · :52 · :76 → `I/Services/ESignatureService.cs` | `esign_records` | 🟢 | 없음 | 05 §7.10 · 01b-36 | |
| REQ-E-302 | 전자 퇴직서 작성 · 제출 · 철회 · 수리 | 입사/퇴사 화면 「전자 퇴직서」 탭 | `W/Pages/HR/ResignationPanel.razor` · `W/Services/ResignationService.cs` | `C/ResignationController.cs` :50 · :62 · :86 · :120 · :145 · :175 → `S/ResignationService.cs` | `resignation_letters` | 🟢 | ResignApprovalLine · ResignedLoginGate(글자) | 01b-36 | 05 에 없음 |
| REQ-E-303 | 간편 인증 대화창 | (서명 화면 안 추정) | `W/Pages/HR/EasyAuthDialog.razor` | 못 찾음(파일 안에 `api/` · 서비스 호출 낱말 0) | — | ❔ | — | 05 §7.9 주변 | 무엇에 연결되는지 못 봄 |
| REQ-E-304 | 자동 로그아웃 · 「계속 쓰시겠습니까」(쿨타임) | 설정관리 > 자동 로그아웃 설정 `/settings/auto-logout` + 화면 위 알림 | `W/Pages/Settings/AutoLogoutSettingsPage.razor` · `W/Services/CooltimeScreenRules.cs` | `C/CooltimeController.cs` :38 · :60 · :92 · 설정값 `C/SettingsController.cs:221` · `:236` · 밀어 보내기 `src/HitPan.API/Services/Cooltime/CooltimePusher.cs` | `tenant_settings` · `user_sessions` | 🟢 | CooltimeRule · CooltimeSettingsPlace(글자) · CooltimeDb(DB) | 문서 미등재 | A1 이 설정값 쪽을 적었을 수 있음 — 여기는 세션 쪽 문 3개 |
| REQ-E-305 | 구독 결제(결제수단 · 청구서 · 수동 납부 표시) · 결제 대행사 통지 수신 | **메뉴 없음** · 직접 주소 `/settings/subscription-billing` | `W/Pages/Settings/SubscriptionBillingPage.razor` · `W/Services/BillingService.cs` | `C/BillingController.cs` :22 ~ :118(11문) · `C/TossWebhookController.cs:30` → `S/BillingService.cs` · `TossWebhookService.cs` · `RefundService.cs` | `billing_settings` · `billing_payment_methods` · `billing_invoices` · `billing_subscriptions` · `billing_payment_attempts` | 🟡 | `Tests/Workflow/TossWebhookDtoTests` · `RefundDtoTests`(모의) | 05 §1.12 | 3시스템 설계는 결제를 랜딩 몫으로 둔다(CLAUDE.md 「역할 혼용 금지」) — ERP 안에 한 벌이 더 있다. 통지 문은 익명 입구 |

### 1-5 그 밖 — 로그인 · 약관 · 기기 · 자료이관 · 백업 · 업데이트 · 워치독 · CS · 본사 연결 (REQ-E-320 ~ 357)

| 임시번호 | 업무 기능 | 메뉴 경로 | 화면 | API (파일:줄) | 주 테이블 | 상태 | 시험 근거 | 기존 문서 대응 | 비고 |
|---|---|---|---|---|---|---|---|---|---|
| REQ-E-320 | 로그인(아이디 방식) · 로그아웃 · 토큰 갱신 | `/login` | `W/Pages/Login.razor` · `W/Services/AuthService.cs` · `AuthTokenRefresher.cs` | `C/AuthController.cs:44`(익명) · `:353` · `:471`(익명) → `S/AuthService.cs`(1,472줄) | `users` · `user_sessions` · `refresh_tokens` · `security_alerts` | 🟢 | LoginInFlightSafetyNet · ResignedLoginGate · SessionValidityLegacyToken · SessionRecordConcurrentPc(글자) · `Tests/Security/MultiTenantIsolationTests` | S15 · S25 | 05 에 로그인 절 없음 |
| REQ-E-321 | 세션 유효성 검사(매 요청) · 접속 제한 · 요청 횟수 제한 · 중복 요청 방지 | (공통) | — | `src/HitPan.API/Program.cs` :811(`RateLimitMiddleware`) · :812(`TenantMiddleware`) · :817(`SessionValidityMiddleware`) · :837(`IdempotencyMiddleware`) · 청소 `IdempotencyCleanupService`(상주) | `user_sessions` 외 | 🟢 | SessionValidityLegacyToken · ForbidSchemeMisuse(글자) | 01 §4.2 | 미들웨어 본문은 안 엶(§4) |
| REQ-E-322 | 중요 작업 전 비밀번호 다시 확인 | 여러 화면(대화창) | `W/Components/Common/StepUpDialog.razor` | `AuthController` :522 | `users` | 🟢 | 없음 | 문서 미등재 | |
| REQ-E-323 | 첫 로그인 약관 동의(상태 조회 · 동의 저장) | `/terms` · 화면 위 띠 | `W/Pages/Terms.razor` · `W/Components/Common/TermsConsentBanner.razor` | `C/TermsConsentController.cs` :20 · :57 → `S/TermsConsentService.cs` | `user_terms_consent` | 🟢 | `Tests/Security/TermsConsentDtoTests`(모의) | 05 §1.16 · S16 | |
| REQ-E-324 | 약관 미동의 사용자 API 차단 | (공통) | — | `Program.cs:830`(`TermsConsentMiddleware`) | `user_terms_consent` 읽기 | 🟢 | 없음 | S17 | 본문은 안 엶 |
| REQ-E-325 | 기기 확인 관문 — 기기 인증 상태 · 인증 키 확인 · 키 다시 받기 · 승인 · 거절 · 회수 · 관리자 연락처 | 로그인 뒤 관문 화면 · 설정관리 > 접속기기 확인 | `W/Components/Common/DeviceAuthGate.razor` · `W/Pages/Settings/DeviceManagePage.razor` | `C/DeviceController.cs` :38 · :74 · :143 · :193 · :222 · :265 · :382 · :443 + `Program.cs:835`(`DeviceAuthMiddleware`) → `I/Services/TenantDeviceService.cs`(2,258줄) | `tenant_devices` · `device_login_logs` · `device_register_tokens` · `device_slot_policy_settings` | 🟢 | DeviceAndKey · DeviceApproval · DeviceSlot · BetaClosedDeviceCaller · BetaClosedDeviceHttp(글자) | 05 §1.8 · 01a-5 | 화면 목록 쪽은 A1 REQ-E-015. 옛 화면 `DeviceManagePage.retired-20261005.razor.txt` 가 폴더에 남아 있음 |
| REQ-E-326 | 접속 현황 · 접속 경보 보기 | 접속기기 확인 화면 | `DeviceManagePage.razor` | `C/AccessStatusController.cs` :45 · :55 | 미확인 | 🟢 | 없음 | 01a-5 | |
| REQ-E-327 | 자료 보관 컴퓨터(메인PC) 지정 · 증명 · 확인 | 첫 사용 때 관문 · 자료이관/백업/초기화/업데이트 화면의 「메인PC 전용」 가드 | `W/Components/Common/MainPcGate.razor` · `MainPcOnly.razor` · `W/Services/MainPcProofRunner.cs` | `DeviceController` :114 · :527 · :566(익명) · :586 · :621 → `I/Services/MainPcProofService.cs` · 상주 `MainPcRegistrationService` | `tenant_devices` | 🟢 | MainPcProofRoundTrip · MainPcSealProvider · MainPcSealRegistry · MainPcLocalConsole · MainPcLocalPermission · MainPcRestartMark(글자) | S21 | |
| REQ-E-328 | 휴대폰 기기 등록(토큰 발급 · 등록) | `/m/device-register` | `W/Pages/Mobile/MobileDeviceRegisterPage.razor`(404줄) | `DeviceController` :297 · :336(익명) | `device_register_tokens` · `tenant_devices` | 🟡 | DeviceTypeQr(글자) | 07-1 | 범위표 07-1 은 「폐기된 기기슬롯 경로」로 적음 — 서버 문은 있음 |
| REQ-E-329 | 자료이관(구 히트판 MDB) — 폴더 고르기 · 미리보기 · 대조 · 시작 · 이어 하기 · 진행 상태 · 덮어쓰기 영향 보기 | 자료관리 > 자료이관 `/settings/mdb-migration` | `W/Pages/Settings/MdbMigration.razor` · `MdbFolderBrowseDialog.razor` | `C/MigrationController.cs` :68 · :150 · :225 · :300 · :344 · :388 · :437 · :593 · :853 → `S/MdbMigrationService.cs` · `MdbReconciliationService.cs` · `LegacyMdbMapping.cs` · `S/MigrationJobStore.cs` · 진행 허브 `/hubs/migration`(`Program.cs:841`) | `migration_jobs` · `migration_checkpoints` · 업무 표 전반 · `partner_legacy_balances` | 🟢 | Mdb* 12종(MdbMigrationV2Mapping · MdbReconPosting · MdbPostingAllPaths · MdbLegacyBalance · MdbOverwriteReseed 등 · 글자) | 05 §1.15 · 01a-34(12 조각 34행) | 클래스 `TenantAdminOnly` + 메인PC 가드(화면). 서비스 본문은 안 엶(§4) |
| REQ-E-330 | 이관 때 기표 안 된 옛 전표 보관함 보기 | 자료이관 화면에서 들어감 `/settings/mdb-migration/unposted` | `W/Pages/Settings/LegacyUnpostedDocumentsPage.razor` | `C/LegacyUnpostedDocumentsController.cs` :31 · :62 → `S/LegacyUnpostedDocumentService.cs` | `legacy_unposted_documents` · `legacy_unposted_document_lines` | 🟢 | LegacyUnpostedDdl · LegacyUnpostedViewTenant(글자) | 문서 미등재 | |
| REQ-E-331 | 이관 전표 잠금 · 이관 잔액 맞추기 | (서버 규칙) | — | `S/MigratedDocumentLock.cs` · `S/LegacyBalanceMatching.cs` | `sales_deliveries` · `purchase_receipts` · `partner_legacy_balances` · `collections` · `payments` | 🟢 | TaxInvoiceMigratedLock · LegacyBalanceMatch · LegacyBalanceLabelParity(글자) | 문서 미등재 | 수금·지급 트랜잭션이 이 규칙의 격리 수준을 씀(`CollectionService.cs:132`) |
| REQ-E-332 | 자료 백업 — 설정 · 지금 백업 · 이력 | 자료관리 > 자료 백업·복구 `/data/backup` | `W/Pages/Settings/BackupPage.razor` · `W/Services/BackupService.cs` | `C/BackupController.cs` :33 · :41 · :49 · :57 → `S/BackupService.cs`(1,051줄) | `backup_settings` · `backup_history` | 🟢 | BackupCredential(글자) | 05 §1.13 · 01a-33(12 조각 33행) | |
| REQ-E-333 | 자료 복구 · 복구 이력 | 같은 화면 | `BackupPage.razor` · `RestoreConfirmDialog.razor` | `BackupController` :65 · :73 | `restore_history` | 🟡 | 없음 | 01a-33 | 범위표 12 조각 2-2 기록: 「서비스 맨 앞에서 상수로 거절」 — 이 조사에서 그 줄을 다시 확인하지는 않았다(§4) |
| REQ-E-334 | 모든 데이터 초기화 | 자료관리 > 모든데이터 초기화 `/data/reset`(대표 계정에게만 줄이 보임) | `W/Pages/Settings/DataResetPage.razor` | `C/DataResetController.cs:45` → `S/DataResetService.cs` | 업무 표 전반(`users` · 회사정보 · 로그 제외 — 사이드바 주석) | 🟢 | DataResetParentOnly(글자) · DataResetParentOnlyGateDb(DB) | 01a-36(12 조각 36행) | |
| REQ-E-335 | ERP 로그 기록 — 감사 이력 · API 요청 기록 보기 | 자료관리 > ERP 로그 기록 `/data/logs` | `W/Pages/Settings/LogPage.razor` | `C/LogController.cs` :28 · :65 · 쌓기 `Program.cs:805`(`AuditLogMiddleware`) · `S/AuditService.cs` | `audit_trail` 외 | 🟢 | 없음 | 05 §1.14 · 01a-35 | |
| REQ-E-336 | **업데이트 Y/N 팝업** — 새 판 있음 알림 → 예/아니오 저장 → 워치독이 읽음 | 로그인 화면(로그인 전) · 로그인 뒤 관문 · 사이드바 아래 안내 | `Login.razor` · `W/Components/Common/UpdateConsentGate.razor` · `UpdateProgressOverlay.razor` · `Sidebar.razor`(:463 부근) | `AuthController` :550 · :675 · :705(익명·로컬) · :762(익명·로컬) → `src/HitPan.API/Services/UpdateIssueJudge.cs` | `local_update_consents` · `local_update_status` | 🟢 | UpdatePrompt · PreLoginUpdate · LoginUpdatePromptOrder · UpdateConsentMainPc · UpdateIssueJudge · UpdateStatusDdl(글자) | 문서 미등재(헌법 #43) | 워치독 쪽 읽기 = `src/HitPan.Watchdog/AutoUpdate/WatchdogConsentReader.cs` |
| REQ-E-337 | 수동 업데이트 — 새 판 확인 · 적용 · 진행 상태 | 고객지원센터 > (업데이트 줄 · 대표만) `/data/update` | `W/Pages/Settings/ManualUpdatePage.razor` · `W/Services/LocalSwapUiText.cs` | `C/ManualUpdateController.cs` :35 · :44 · :57 → `src/HitPan.API/Services/ManualUpdate/ManualUpdateService.cs` · `LocalSwap/LocalSwapLauncher.cs` | 파일(설치 폴더 · 장부 `InstalledVersionLedger`) | 🟢 | `Tests/LocalSwap/*` 20여 종 · `Tests/ManualUpdateSelfCheck` · `Tests/LocalSwapUi` | 01a-37(12 조각 37행) | |
| REQ-E-338 | 이전 판으로 되돌리기 | 고객지원센터 > (되돌리기 줄 · 대표만) `/data/rollback` | `W/Pages/Settings/LocalRollbackPage.razor` | `C/LocalRollbackController.cs` :30 · :39 → `src/HitPan.API/Services/LocalRollback/LocalRollbackService.cs` | 파일 | 🟢 | LocalSwapRevert · LocalSwapPrevFetch · RollbackWatch(글자) | 01a-38(12 조각 38행) | |
| REQ-E-339 | 현재 판 번호 보기 | 사이드바 맨 아래 작은 글씨 | `Sidebar.razor` · `W/Services/RollbackWatch.cs` | `C/AppVersionController.cs:39`(익명) | — | 🟢 | BuildManifest(글자) | 문서 미등재 | |
| REQ-E-340 | 워치독 — 상주 감시 · 4 프로세스 살리기 · 터널 자가 복구(Windows Update 뒤 포함) | (화면 없음 · Windows 서비스) | — | `src/HitPan.Watchdog/Worker.cs`(1,123줄) · `Stages/WS28A` ~ `WS28I`(7단) · `AutoUpdate/TunnelTokenRecovery.cs` · 진단 `HealthProbe.cs` | 파일 · `local_update_status` 등 | 🟢 | `src/HitPan.Watchdog.Tests`(21파일) · WatchdogApplyStatusDdl · WatchdogSuccessRecordCoupling | 01 §4.3(가용성) · S10 | 본문은 머리말만 봄(§4) |
| REQ-E-341 | 워치독 자동 업데이트 — 새 판 확인 · 서명 검증 · 디스크 여유 검사 · 백업 뒤 교체 · 잠금 · 폴더 복구 | (화면 없음) | — | `src/HitPan.Watchdog/AutoUpdate/UpdateOrchestrator.cs`(1,571줄) · `UpdateSignatureVerifier.cs` · `UpdateManifestSigning.cs` · `UpdateDiskSpaceGuard.cs` · `WatchdogBackupRunner.cs` · `UpdateLockFile.cs` · `UpdateFolderRecovery.cs` | 파일 | 🟢 | 〃 | 문서 미등재(헌법 #43) | `VelopackUpdaterStub.cs` 가 같은 폴더에 있음(쓰임은 안 봄) |
| REQ-E-342 | 텔레메트리 — 워치독이 본사로 상태 신호 · 업데이트 이력 전송 | (화면 없음) | — | `src/HitPan.Watchdog/Telemetry/MetaPingClient.cs:74` · `:112`(긴급) · `MetaPingPayload.cs` · `UpdateHistoryClient.cs` | — | 🟢 | 〃 | 문서 미등재 | 싣는 칸(속성 이름): 테넌트 ID 해시 · 시각 · 상태 · 최근 복구 횟수 · 워치독 판 · 마지막 복구 · 최신 판 · 채널 · 동의 문구 · 단계 · 사유 — **업무 데이터 칸은 이름상 없음**(값은 안 봄) |
| REQ-E-343 | 상태 점검 문(`/health`) + 접근 IP 제한 · 워치독 전용 문 인증 | (화면 없음) | — | `C/HealthController.cs:33`(익명) · `Program.cs:781` · `:782` · 상주 `IntegrityCheckService` | — | 🟢 | 없음 | S12 | |
| REQ-E-344 | 고객지원 요청 — 쪽지 보내기 · 내 문의 목록 · 답변 보기 · 답변 읽음 · 만족도 평가 | 고객지원센터 > 고객지원 요청 `/support/cs` · `/support/cs/{RequestId}` | `W/Pages/Support/CsRequestPage.razor` · `CsInboxPage.razor` · `W/Components/Common/CsReplyBadge.razor` | `C/CsRequestController.cs` :174 · :270 · :457 · :501 · :650 · :679 (SQL 이 컨트롤러 안) · 보내기 `src/HitPan.API/Services/CsAutoDispatchService.cs` · `Messaging/OutboxPublisherService.cs` | `cs_requests` · `cs_replies` · `cs_outbox` · `cs_rating_outbox` · `cs_forbidden_rejects` | 🟢 | CsMessagePipeline · CsPipelineRoundTrip · CsRatingPipeline · CsInbound · CsStage · CsSupportCenterSeal · ErpCsOriginQuery(글자) | 01b-38 | 본사(백오피스)와 오가는 자리 — 왕복은 D 대장 몫 |
| REQ-E-345 | 본사공지사항 보기(읽기 전용 · 안 읽은 수) | 고객지원센터 > 본사공지사항 `/support/notice` | `W/Pages/Support/CsNoticePage.razor` | `CsRequestController` :270(같은 목록 문을 목적으로 거름) · :650 | `cs_requests` · `cs_replies` | 🟢 | CsNoticeScreenModel · ErpCsNoticeScreen · ErpCsPurposeFilter · ErpSupportCenterMenu(글자) | 01b-39 | |
| REQ-E-346 | CS 챗봇 「히트판에게 물어보세요」 — 묻기 · 실행 승인 · 평가 · 사용량·한도 · 지식 목록 | 상단바 입력 띠 | `W/Layout/ChatbotBar.razor`(`TopHeader.razor:9`) · `W/Services/ChatbotService.cs` | `C/ChatbotController.cs` :28 · :95 · :122 · :143 · :159 · :175 · :195 → `I/Services/ChatbotService.cs`(1,541줄) | `hitpan_knowledge` · `ai_conversations` · `ai_usage_logs` · `local_subscription` | ❔ | CsKb · ExternalAiExport · AiProviderRouting · AiProvider3Way(글자) · ExternalAiExportGateDb(DB) | 05 §11 · 01a-10 | 범위표는 01a-10 을 「서버 비활성」으로 분류. 띠는 상단바에 그대로 있고 서버 문 7개도 등록돼 있다 — 서버 쪽에서 닫는 장치는 못 찾음(`git grep -n BetaClosed -- src/HitPan.API` = 0건 · 게이트 `BetaClosedServer` 본문은 안 봄 §4) |
| REQ-E-347 | 챗봇 외부 연동 설정 — 키 등록·삭제 · 공급자 고르기 · 연결 점검 | 설정관리 > (도우미 연동 줄 · 닫힘) `/settings/ai-assistant` | `W/Pages/Settings/AiAssistantPage.razor`(닫힘 · 주소는 `BetaClosedNoticePage`) | `C/AiSettingsController.cs` :33 · :51 · :80 · :102 · :130 · :146 · :173 · 동의 관문 `I/Services/Ai/ExternalAiGate.cs` | `ai_export_consents` 외 | 🟡 | 〃 | 01a-10 | 메뉴 줄은 `BetaClosedRoutes.IsOpen` 조건문 안(Sidebar :76 ~ :79) — 닫힌 동안 안 보임. 서버 문 7개는 등록돼 있음 |
| REQ-E-348 | 나중에 라이선스 넣기 · 대표 계정 만들기(설치 뒤 구제) | 직접 주소 `/setup/license` | `W/Pages/Setup/LicenseSetupPage.razor` | `C/CompanyBootstrapController.cs` :43 · :92(클래스 익명) → `src/HitPan.API/Services/CompanyBootstrapProvisioner.cs` · `SeedParentCommand.cs` · `SerialProofVerifier.cs` | `local_company` · `users` | 🟡 | `Tests/Installer/InstallerBootstrapMessage` · InstallerBootstrapPreverify · SeedMigrationLocalTenant(글자) | S19 · S8 | 범위표 S19 = 「제안 보류」. 주소는 살아 있음 |
| REQ-E-349 | 설치기 → 터널 설정 받기 | (설치기) | — | `C/InstallController.cs:31`(익명 · 주석 「HMAC 검증」) | 파일 | 🟢 | InstallerSqlComment(글자 · 연관) | S9 | 설치기 본체는 이 대장 범위 밖(D · G 대장) |
| REQ-E-350 | 본사가 직원 수 · 기기 목록 가져가기(5분 주기 Pull) — 토큰 발급 포함 | (화면 없음) | — | `C/SyncController.cs` :40(관리자) · :64 · :78(익명 + 토큰) → `S/SyncService.cs` · `SyncTokenService.cs` · `TenantSnapshotService.cs` | `sync_tokens` · `employees` · `tenant_devices` · `tenant_*_snapshot` | 🟢 | `Tests/Workflow/SyncTokenDtoTests`(모의) | 3시스템 PRD(「직원·기기 = ERP → 백오피스 Pull」) | 나가는 칸이 무엇인지는 안 엶(§4) |
| REQ-E-351 | 본사 통지 받기 — 구독 상태 · 계정 수 · 기기 슬롯 | (화면 없음) | — | `C/WebhookInboundController.cs` :45 · :61 · :107(클래스 익명 :28) | `local_subscription` · `local_company` | 🟢 | WebhookAccountVocab(글자) | 헌법 #37(수신 캐시) | 서명 검증 방식은 안 엶(§4) |
| REQ-E-352 | 계정 수 한도(좌석) 지키기 | 직원 계정 관리 화면 | (A1) | `S/AccountSeatGuard.cs` · `C/UserController.cs` :136 · :463 | `local_subscription` · `users` | 🟢 | AccountSeat · AccountSeatGateSeal1(글자) | A1 REQ-E-003 주변 | A1 몫과 겹침 — 수신 캐시를 읽는 자리라 여기 한 줄 |
| REQ-E-353 | 내 회사 정보 한 줄(화면 머리용) | (공통) | `W/Services/TenantProfileService.cs` | `C/TenantsController.cs:28` → `S/TenantService.cs` | `local_company` | 🟢 | 없음 | — | |
| REQ-E-354 | 닫힌 화면 안내(베타 동안 닫은 6주소) | `/settings` · `/settings/ai-assistant` · `/sales/profitability` · `/tax-invoice-stats` · `/accounting/export` · `/welcome` | `W/Pages/BetaClosedNoticePage.razor` · 규칙 `W/Services/BetaClosedRoutes.cs:26` ~ `:41` | — | — | 🟢 | BetaClosedRoutes · BetaClosedServer(글자) | 01a-6 · 01a-10 · 01b-06 · 01b-11 · 01b-27 · S18 | |
| REQ-E-355 | 첫 방문 환영 화면 | 닫힘 `/welcome` | `W/Pages/Welcome.razor`(9줄 · `@page` 뗌) | — | — | 🟡 | BetaClosedRoutes(글자) | 05 §9.2 · S18 | |
| REQ-E-356 | 문자 · 메일 알림 보내기(서버 공통) | (화면 없음) | — | `src/HitPan.API/Services/Notifications/NotificationDispatcher.cs` · `EmailSenderService.cs` · `SmsSenderService.cs` | — | ❔ | 없음 | 문서 미등재 | 누가 부르는지 · 실제 발송인지 안 봄(§4) |
| REQ-E-357 | 옛 첫 화면 · 없는 주소 안내 | `/home-old` · `/not-found` | `W/Pages/Home.razor`(60줄) · `NotFound.razor` | — | — | 🟢 | EscapeRoute(글자 · 연관 추정) | — | |

## §2 업무 흐름 관통 — 판매 흐름이 「확정 시점에 어느 테이블에 무엇을 쓰는가」

> 읽은 자리: `src/HitPan.Application/Services/SalesService.cs` · `QuotationService.cs` · `TaxInvoiceService.cs` · `CollectionService.cs` · `AutoJournalHelper.cs` · `MonthlySummaryGuard.cs` · `src/HitPan.API/Controllers/SalesController.cs`. 줄번호는 2026-12-01 작업 나무(HEAD `a7f735b5`) 기준. **코드를 읽은 것이지 돌려 본 것이 아니다.**

### §2-1 단계별 쓰기 표

| # | 단계 | 입구(API) | 서비스 줄 | 쓰는 테이블 · 값 | 원장 반영 | 비고 |
|---|---|---|---|---|---|---|
| 1 | 견적 등록 | `POST api/quotations` (`QuotationController.Create` :85) | `QuotationService.CreateAsync` :150 | `quotations` INSERT(:165) · `quotation_items` INSERT(:460) | 없음 | 수정 = 품목 DELETE 후 재INSERT(:257) |
| 2 | 견적 → 수주 전환 | `POST api/quotations/{id}/convert` (:143) | `ConvertToSalesOrderAsync` :302 | `sales_orders` INSERT(:341) · `sales_order_items` INSERT(:367) · `quotations.status='converted'` + `converted_order_id`(:383) | 없음 | 전환된 견적은 삭제 차단(:275) |
| 3 | 수주 등록(직접) | `POST api/sales/orders` (`SalesController.CreateOrder` :21) | `SalesService.CreateOrderAsync` :48 | `sales_orders` · `sales_order_items`(EF 저장소) · 합계 = 공급가 합(:76) · 부가세 따로(:77) | 없음 | 수정은 draft 만(:1797 · :1825) · 삭제 = `is_deleted=1`(:1930) |
| 4 | 수주 → 거래명세서 전환 | `POST api/sales/orders/{id}/convert-to-delivery` (:119) | `ConvertOrderToDeliveryAsync` :1502 → `CreateDeliveryAsync`(:1597) | `sales_deliveries`(draft) · `sales_delivery_items` | 없음 | 잔량 0 이면 거절(:1579~) |
| 5 | 거래명세서 등록(직접) | `POST api/sales/deliveries` (:134) | `CreateDeliveryAsync` :112 | `sales_deliveries`(draft) · `sales_delivery_items` · **수주 없이 들어오면 `sales_orders` 를 `Closed`·`IsAuto=true` 로 자동 생성**(:268~:296) | 없음 | 품목 테넌트 검사(:124) · 수주 잔량 검사(주석 :127~) |
| 6 | **거래명세서 확정** | `POST api/sales/deliveries/{id}/confirm` (:155) · 일괄 `deliveries/bulk-confirm`(:168) | `ConfirmDeliveryAsync` :406 | 아래 §2-2 | **여기서만** | 입구에 개별 권한 정책 없음(컨트롤러 주석 :147~:154 가 스스로 적어 둠) |
| 7 | 세금계산서 발행 | `POST api/sales/tax-invoices` (`TaxInvoiceController.Issue` :27) | `TaxInvoiceService.IssueAsync` :46 | `tax_invoices` INSERT(:149 · `status='issued'` · `etax_status='pending'`) · `sales_deliveries.tax_invoice_id` UPDATE(:176) | **분개 0 · 재고 0**(설계상 — 주석 :497~) | 확정 명세서만(:77) · 이관 명세서 발행 잠금(:86) · 중복 발행은 SELECT 하나로만 막음(DB UNIQUE 없음 — 주석 :100~:104) |
| 8 | 수금 등록 | `POST api/collections` (`CollectionController.CreateCollection` :59) | `CollectionService.CreateCollectionAsync` :123 | `collections` INSERT(:141) · `partner_balance.total_receipt += 금액`(:165) · 분개 `RecordCollectionAsync`(:179) = 차 현금/예금(결제수단별) · 대 외상매출금 10800 | 분개 | 월마감 검사(:129) · 한 트랜잭션(:132~:183) |

### §2-2 「거래명세서 확정」 한 번에 일어나는 일 (`SalesService.ConfirmDeliveryAsync` :406~:760)

| 순 | 줄 | 무엇 | 테이블 · 값 | 같은 트랜잭션? |
|---|---|---|---|---|
| ① | :416 | draft 가 아니면 거절 | — | 검사 |
| ② | :422 | 공급가+부가세 ≤ 0 이면 거절 | — | 검사 |
| ③ | :428 | 월마감 검사 `ApprovalTriggerHelper.EnsureNotClosedAsync` | `monthly_closing` 읽기 | 검사 |
| ④ | :440~:450 | 수주 연결 줄의 잔량 초과 출고 거절 | `sales_order_items` 읽기 | 검사 |
| ⑤ | :454~:490 | 재고 부족 검사 — 설정 `stock.negative_stock_allow` 가 꺼져 있으면 **회사 전체 잔량**(`stock_ledger` 의 `SUM(qty_in)-SUM(qty_out)`)이 모자랄 때 「재고가 부족합니다」로 거절. **창고 단위 잔량 부족은 거절이 아니라 오류 로그 한 줄**(:476~:484) | `stock_ledger` 읽기 | 검사 |
| ⑥ | :514~:537 | **재고 원장 출고** — 품목별로 묶어 `stock_ledger` INSERT(`move_type=out` · `source_type='sales_delivery'` · `source_id=명세서` · `qty_out` · 금액=공급가 합) | `stock_ledger`(INSERT ONLY) | 예(:579 트랜잭션의 SaveChanges :582) |
| ⑦ | :544 → :1620~ | **조립품 BOM 전개** — `item_type='assembly'` 품목이면 자재를 `source_type='bom_explosion'` 으로 `stock_ledger` 출고(:1688) · 자재 부족 시 「조립 자재 재고가 부족합니다」(:1684 부근) | `stock_ledger` | 예 |
| ⑧ | :546~:571 | 수주 줄 `delivered_qty` 누적 · 줄 상태 pending/partial/closed | `sales_order_items` | 예 |
| ⑨ | :573 | 명세서 `status = confirmed` | `sales_deliveries` | 예 |
| ⑩ | :586~:610 | **현재고 차감** — 줄마다 `item_stock.current_qty -= 수량`(없으면 음수 행 INSERT) | `item_stock` | 예 |
| ⑪ | :620~:634 | BOM 자재분 현재고 차감(원장의 bom_explosion 합을 그대로 반영) | `item_stock` | 예 |
| ⑫ | :641~:664 | 수주 헤더 상태 재계산(closed / partial / confirmed) | `sales_orders` | 예 |
| ⑬ | :667~:675 | 월 집계 매출 누적 — 금액 = `delivery.TotalAmount`(**공급가**) · 같은 전표 두 번 반영 방지 | `monthly_summary`(+ 가드 기록) | 예 |
| ⑭ | :678~:688 → `AutoJournalHelper.RecordSalesConfirmAsync` :54 | **분개** — `journal_entries`(source_type `sales`) 1건 + `journal_lines` 차 외상매출금 10800 = **공급가+부가세** / 대 상품매출 40100 = 공급가 / 대 부가세예수금 25500 = 부가세. 이관 전표(이미 기표됨)는 건너뜀(:71) | `journal_entries` · `journal_lines`(INSERT ONLY) | 예 |
| ⑮ | :692~:706 | **거래처 잔액 누적** — `partner_balance.total_sales += delivery.TotalAmount`(**공급가 · 부가세 뺀 값**) | `partner_balance` | 예 |
| ⑯ | :709 | 커밋 → 감사 로그(:710) → 이벤트 발행(:712~) | 감사 로그 등 | 커밋 뒤 |

**확정 한 번 = ⑥~⑮ 가 한 트랜잭션(:579~:709)** 으로 묶여 있고 실패하면 롤백(:744)한다. 재고(원장+현재고) · 분개 · 거래처 잔액이 같은 커밋에 실린다 — 확정 자체에는 코드상 끊긴 자리가 없다.

### §2-3 대표가 든 예 — 「판매 확정 후 재고와 미수금이 각각 정확히 반영되는가」를 코드로 따라간 결과

| 물음 | 코드가 하는 일 | 사실 |
|---|---|---|
| 재고가 줄어드나 | `stock_ledger` 출고 INSERT(:520) + `item_stock.current_qty` 차감(:592)이 같은 트랜잭션 | 🟢 이어짐. 자동 시험: `src/HitPan.IntegrationTests/Stock/StockNegativeGuardTests.cs` · `Integrity/StockLedgerInsertOnlyTests.cs` · `src/HitPan.Tests/Integrity/StockWarehouseIntegrityGateTests.cs` |
| 미수금 화면(`/collections` 의 미수 목록)은 무엇을 읽나 | `CollectionService.GetReceivablesAsync` :432 — **`partner_balance` 를 읽지 않는다.** `sales_deliveries`(status=`confirmed` · `is_deleted=0`)의 `total_amount + vat_amount` 에서 그 명세서에 붙은 `collections`(`ref_doc_type='sales_delivery'` · `ref_doc_id`) 합을 뺀다 | 🟢 확정 즉시 미수로 잡히는 구조(별도 쓰기 없음 · 읽을 때 계산) |
| **미수의 「수」가 한 가지인가** | ① 미수금 화면 = 명세서별 **공급가+부가세** − 명세서에 붙은 수금 ② `partner_balance.total_sales` = **공급가만** 누적(:705 · 취소 재집계 주석 :1367 「증분 = 확정 시 +공급가」) ③ 분개 외상매출금 10800 = **공급가+부가세** ④ 보기 `v_partner_balance_calc`(출하 DDL :4697) = **공급가+부가세** | **같은 「거래처가 줘야 할 돈」을 재는 자리가 넷이고 부가세 포함 여부가 다르다(②만 공급가).** 어느 것이 정본인지 코드만으로는 판단 못 함 → §4 |
| 판매반품이 미수금 화면에서 빠지나 | `CollectionService.cs` 안에 `sales_return` 낱말 0건(`grep -c 'sales_return'` = 0). 반품 확정은 `partner_balance.total_sales` 차감(:2738) · 역분개(:2752) · 재고 입고(:2701 · :2719)는 한다 | **미수금 화면의 명세서별 잔액은 반품액을 빼지 않는다**(장부·거래처 잔액은 뺌). 단 판매반품 화면은 지금 닫혀 있음(§1 판매반품 줄) |
| 세금계산서 발행이 미수·재고를 또 건드리나 | `IssueAsync` 에 `AutoJournalHelper` 호출 0 · 재고 쓰기 0 | 🟢 이중 계상 없음(설계 의도 주석 :497~) |
| 세금계산서가 국세청으로 가나 | `ITaxInvoiceProvider`(`DirectHometaxProvider`)는 `Program.cs:211` 에 등록만 돼 있고 **주입받는 자리 0**(`grep -rn 'ITaxInvoiceProvider'` → `Services/TaxInvoice/` 와 `Program.cs` 뿐). 발행 = 로컬 `tax_invoices` 행 + `etax_status='pending'` | **전송 구간 없음(끊긴 자리).** 사이드바도 계산서관리의 2칸이 `Disabled`(Sidebar.razor :290 · :294) |
| 명세서가 `invoiced` 상태로 넘어가나 | `'invoiced'` 를 쓰는 코드 0(`grep "status *= *'invoiced'"` 0건) — 읽는 쪽(`v_partner_balance_calc` · 취소 재집계 :1375)만 있음 | 전이 경로 0. 발행 여부는 `sales_deliveries.tax_invoice_id` 로만 표시 |
| 수금하면 미수가 줄어드나 | `collections` INSERT + `partner_balance.total_receipt` 누적 + 분개(차 현금·예금 / 대 10800) 한 트랜잭션(:132~:183) · 미수금 화면은 `ref_doc_id` 가 그 명세서인 수금만 뺀다 | 🟢 이어짐. **명세서를 지정하지 않은 수금은 `partner_balance`·분개에는 반영되나 명세서별 미수 잔액에서는 빠지지 않는다**(:454~:459 조인 조건) |

### §2-4 되돌림(취소) 쪽

| 동작 | 입구 | 서비스 줄 | 쓰는 것 |
|---|---|---|---|
| 확정 명세서 취소 | `POST api/sales/deliveries/{id}/cancel` (:263) | `CancelConfirmedDeliveryAsync` :1205 | `stock_ledger` 역방향 INSERT(:1255 · :1281) · `item_stock` 복원(:1303 · :1317) · 붙은 수금 역분개(:1351) · `partner_balance` **재집계**(:1373 · 증분이 아니라 다시 셈) · 분개 역기표 `RecordSalesDeliveryCancelAsync`(:1393) · 월 집계(:1418) · `status='cancelled'`(:1430) |
| draft 명세서 삭제 | `DELETE api/sales/deliveries/{id}` (:245) | `DeleteDeliveryAsync` :1151 | draft → cancelled 표시(:1192) |
| 판매반품 확정 | `POST api/sales/returns/{id}/confirm` (:389) | `ConfirmSalesReturnAsync` :2601 | 월마감 검사(:2639) · `stock_ledger` 입고(:2701) · `item_stock` 증가(:2719) · 월 집계 −(:2730) · `partner_balance.total_sales −`(:2738) · 분개 `RecordSalesReturnAsync`(:2752) · `status='confirmed'`(:2758) |
| 판매반품 확정 취소 | `POST api/sales/returns/{id}/cancel` (:434) | `CancelSalesReturnAsync` :2801 | 위의 거울(:2869 · :2887 · :2906 · :2920 · `status='canceled'` :2926) |
| 계산서 취소 | `POST api/sales/tax-invoices/{id}/cancel` (:120) | `TaxInvoiceService.CancelAsync` :433 | `tax_invoices.status='canceled'`(:485) · `sales_deliveries.tax_invoice_id=NULL`(:493) · 자기 분개가 실재할 때만 역분개(:505~:531) |
| 수정세금계산서 | `POST api/sales/tax-invoices/credit-notes` (:61) | `IssueCreditNoteAsync` :297 | `tax_invoices` INSERT(:391) |
| 수금 삭제 | `DELETE api/collections/{id}` (:71) | `DeleteCollectionAsync` :198 | `collections.is_active=0`(:224) · `partner_balance` 차감(:235) · 역분개(:243) · 월마감 잠금 읽기(:745) |

낱말 차이 하나: 명세서 취소 상태값은 `cancelled`(:1430) · 판매반품 취소는 `canceled`(:2926) · 계산서 취소는 `canceled`(TaxInvoiceService :485).

---

## §3 기존 문서와 어긋난 것

> 견준 문서: `docs/개발/erp/01_요구사항정의서.md`(Stage 묶음) · `docs/개발/erp/05_기능정의서.md` · 범위표 조각 13·14·17·19·1A · `Sidebar.razor` 주석. 사실만 적는다.

### 3-1 낡은 기술 (문서 ≠ 지금 코드)

| # | 문서가 적은 것 | 지금 코드 | 근거 |
|---|---|---|---|
| 1 | 01 Stage4 그림 「거래명세서 → 재고 차감 → 세금계산서 → 매출·경리·세무」 | 매출 분개·거래처 잔액·월 집계는 **명세서 확정 때** 다 쓴다. 세금계산서 발행은 분개 0 · 재고 0 | §2-2 ⑬ ~ ⑮ · `TaxInvoiceService.cs:46`~ |
| 2 | 05 §4.6 판매현황 주소에 `/sales` 포함 | `/sales` 는 거래명세서 화면을 그대로 여는 7줄짜리 껍데기 | `W/Pages/Sales.razor` |
| 3 | 05 §4.6 「수익성」을 현행 기능으로 나열 | 화면 닫힘(안내 화면이 주소를 받음) · 서버 문은 있음 | REQ-E-215 |
| 4 | 05 §4.7 엑셀임포트 「견적·수주·거래명세 일괄 등록」 | 화면·API 는 있으나 메뉴·링크 0 | REQ-E-217 |
| 5 | 05 §6.1 회계 `/accounting` 「분개 일람 + 계정 잔액」 | `/accounting` 은 5줄 빈 화면. 회계장부는 `/accounting/ledger` | REQ-E-244 · 250 |
| 6 | 05 §6.4 월마감 「마감 처리 → `monthly_summary` INSERT」 | `monthly_summary` 는 전표 **확정 때** 누적(`SalesService.cs:667`~ · 가드 `MonthlySummaryGuard.cs`). 마감이 쓰는 표는 `monthly_closing` | REQ-E-264 |
| 7 | 05 §6.8 세무신고 「세무사 자동 전송(수동/자동/반자동 3모드)」 | 화면 닫힘 · 화면 안에서 API 호출을 못 찾음 | REQ-E-266 |
| 8 | 05 §6.11 어음수표 「`bills_cards_bank` 통합」 | 그 이름의 표는 출하 DDL 에 없다. 표는 `bills` · `card_payments` · `card_payment_lines` · `bank_transactions` 넷(서비스 파일 이름만 `BillsCardsBankService`) | DDL `CREATE TABLE` 154개 대조 |
| 9 | 05 §8 결재 3화면(대기·완료·발신) | 한 화면 `/approval` + 콤보 2개. 옛 3주소는 넘겨 주는 화면이 받음 | REQ-E-283 |
| 10 | 05 §7.5 근태달력 · §7.6 연차 「신청·현황·달력」 따로 | 각각 한 화면으로 합쳐짐(옛 주소는 같은 화면이 받음) | REQ-E-288 · 291 |
| 11 | 05 §1.6 결재라인 `/settings/approval-lines` 을 현행 설정으로 적음 | 메뉴에서 내림 — 사이드바 주석이 「실제 결재 흐름이 읽지 않는 표」라고 적음 | REQ-E-281 |
| 12 | 05 §1.12 구독결제 화면 | 화면·API 있으나 메뉴 0 | REQ-E-305 |
| 13 | 범위표 01a-10 「서버 비활성」 분류 | 화면·메뉴는 닫혔으나 챗봇 띠(`TopHeader.razor:9`)와 서버 문 7 + 7개는 등록돼 있음 | REQ-E-346 · 347 |
| 14 | 상태 낱말 | 명세서 취소 `cancelled` · 판매반품·계산서 취소 `canceled` · 명세서 `invoiced` 는 읽는 곳만 있고 쓰는 곳 0 | §2-3 · §2-4 |

### 3-2 문서·메뉴에만 있는 기능 (코드에 없음)

| # | 무엇 | 어디에 적혀 있나 | 코드 |
|---|---|---|---|
| 1 | 세금계산서 국세청 전송 | 메뉴 이름 「전자세금계산서 발행」 · 01 Stage4 | 전송 공급자는 등록만 되고 주입받는 자리 0(§2-3) |
| 2 | 「전자세금계산서 관리」 · 「홈택스 연동 설정」 | 사이드바 메뉴 줄(「준비 중」) | 화면·API 0 — REQ-E-227 |
| 3 | 팩스 실제 송출 | 전표 화면 팩스 대화창 | 공급자 = 모의 하나 — REQ-E-220 |
| 4 | 수동 분개 입력 | 05 §6.1 「분개 일람」(입력 여부는 문서도 불분명) | 분개를 쓰는 길은 자동 분개 16개뿐 — REQ-E-251 |
| 5 | `/quotes` · `/accounting` | 주소만 있음 | 빈 화면 — REQ-E-232 · 244 |

### 3-3 코드에만 있는 기능 (01·05 미등재)

판매반품 전 과정(211 · 212 — 입구는 닫힘) · 수정세금계산서(223) · 거래명세서 일괄 저장(230) · 부족 자재 자동 발주(210) · 세금계산서 발행·이력·인증서 두 벌(221 ~ 226 — 05 에 계산서 절 자체가 없다) · 정합성 검사(252) · 급여·퇴직금·명세서 메일(267 ~ 270) · 휴직(293) · 보고서관리(294) · 전자 퇴직서(302) · 메신저 전부(296 ~ 299) · 실시간 알림(285) · 자동 로그아웃(304) · 기기 관문·메인PC(325 ~ 328) · 이관 미기표 보관함·이관 잠금(330 · 331) · 모든 데이터 초기화(334) · 업데이트 팝업·수동 업데이트·되돌리기·워치독·텔레메트리(336 ~ 342) · 고객지원 요청·본사공지(344 · 345) · 본사 Pull·통지 수신(350 · 351) · 닫힌 화면 안내(354).

### 3-4 한 기능이 두 벌인 자리

| # | 무엇 | 두 자리 |
|---|---|---|
| 1 | 「거래처가 줘야 할 돈」 | 미수금 화면 계산 · `partner_balance.total_sales` · 분개 외상매출금 · 보기 `v_partner_balance_calc` — 부가세 포함이 서로 다름(§2-3) |
| 2 | 세금계산서 인증서 화면 | `/tax/certificate`(225) · `/settings/tax-invoice-cert`(226) |
| 3 | 급여 화면 | `/accounting/payroll`(관리 · 267) · `/hr/payroll`(본인 조회 · 270) — 같은 API, 의도된 분리(게이트 `PayrollScreenSeparation`) |
| 4 | 경비 | `/hr/expense-request`(직원 신청 · 295) · `/accounting/expenses`(회계 처리 · 258) — 결재 승인이 두 표를 함께 고침 |
| 5 | 결재선 저장 | 결재 설정(280) · 옛 결재라인 설정(281) |
| 6 | 결제 | ERP 안 구독 결제(305) ↔ 3시스템 설계의 랜딩 결제 |

---

## §4 못 본 것

| # | 못 본 것 | 왜 | 영향받는 줄 |
|---|---|---|---|
| 1 | **동작 전부** — 앱 · DB · 시험을 한 번도 돌리지 않았다 | 읽기 전용 조사 | 전 행. 🟢 = 글자로 이어짐 |
| 2 | 「미수」 네 자리 중 어느 것이 정본인가 | 코드만으로 판단 불가(결재 사항) | §2-3 · 229 |
| 3 | 화면 `.razor` 본문 대부분 — 버튼·칸이 실제로 무엇을 하는지 | 주소(`@page`)와 부르는 API 머리만 봄 | 전 행의 「화면」 칸 |
| 4 | 서비스 본문을 안 연 것: `MdbMigrationService` · `BackupService`(복구 차단 상수 줄 포함) · `TenantDeviceService` · `ChatService` · `ChatbotService` · `ApprovalService` 대부분 · `ReportService`(2,787줄) · `AuthService` · `DeliveryBatchService` · 자동 발주 쪽 | 범위·분량 | 210 · 230 · 296 ~ 299 · 320 · 325 · 329 · 332 · 333 · 346 |
| 5 | 미들웨어 7개 본문(세션 · 약관 · 기기 · 요청 제한 · 중복 요청 · 감사 기록 · 워치독 인증) | 등록 줄만 봄 | 321 · 324 · 325 · 335 · 343 |
| 6 | 워치독 본문(`Worker.cs` 1,123줄 · `UpdateOrchestrator.cs` 1,571줄 · 7단계) · `src/HitPan.Watchdog.Tests` 21파일의 내용 | 파일 목록·머리말만 봄 | 340 ~ 342 |
| 7 | 본사로 나가는 값(텔레메트리 · Pull 응답)과 본사에서 들어오는 통지의 서명 검증 | 속성 이름만 봄 | 342 · 350 · 351 |
| 8 | 시험 근거의 **질** — 적은 게이트가 그 기능을 정말 재는지 | 파일 이름으로만 맞춤(「연관 추정」 표시 포함). 대부분이 소스 글자를 읽는 게이트로 보이나 하나하나 열지 않음 | 「시험 근거」 칸 전부 |
| 9 | `tests/` 폴더(시나리오 20 · 통신 무결성 7 · 업데이트 피드 4 · 보안 2 등) · `scripts/playwright-audit` 이 어느 기능을 덮는지 | 폴더별 개수만 셈 | — |
| 10 | 권한 표식(`RequirePermission`)이 붙은/안 붙은 문의 전수 | 재무 · 수금 · 급여 · 월마감만 봄 | 1-1 ~ 1-5 정책 줄 |
| 11 | 모바일 화면 11개 본문 | 주소·줄 수만 봄 | 231 · 328 |
| 12 | `EasyAuthDialog` · `NotificationDispatcher`/문자 발송 · `TaxExportPage` · 재고 부족 알림을 읽는 자리 | 부르는 곳을 못 찾음 | 242 · 266 · 303 · 356 |
| 13 | `src/HitPan.Web/Components/` 아래 공용 부품 전수(전표 격자 · 대화창) | 이름이 걸린 것만 | — |
| 14 | 출하 DDL 과 코드의 칸(컬럼) 단위 대조 | 표 이름 존재만 대조(인용한 표 전부 `CREATE TABLE` 있음) | 「주 테이블」 칸 |
| 15 | 작업 나무가 `origin/main` 과 같은지 | 안 쟀다(HEAD `9a696dd7` · 앞 조사자 기준 `a7f735b5` — §2 줄번호는 앞 조사자가 잰 것 그대로) | §2 줄번호 |

---

## §5 컨트롤러 67개 → 기능 줄 대조표

> `git ls-files src/HitPan.API/Controllers` = 68파일. `HitPanControllerBase.cs`(HTTP 문 0 · 바탕 클래스)를 빼면 **67개**. 괄호 안 숫자 = HTTP 문 수.

| # | 컨트롤러 | 들어간 줄 | # | 컨트롤러 | 들어간 줄 |
|---|---|---|---|---|---|
| 1 | Absence (11) | 293 · 271 | 35 | Item (9) | A1 |
| 2 | AccessStatus (2) | 326 | 36 | ItemSpec (4) | A1 |
| 3 | AiSettings (7) | 347 | 37 | LaborContract (5) | 300 |
| 4 | AnnualLeave (5) | 292 | 38 | LeaveRequest (5) | 291 |
| 5 | AppVersion (1) | 339 | 39 | LegacyUnpostedDocuments (2) | 330 |
| 6 | Approval (12) | 280 · 282 ~ 284 | 40 | LocalRollback (2) | 338 |
| 7 | ApprovalLine (5) | 281 | 41 | Log (2) | 335 |
| 8 | Auth (8) | 320 · 322 · 336 | 42 | ManualUpdate (3) | 337 |
| 9 | Backup (6) | 332 · 333 | 43 | Migration (9) | 329 |
| 10 | Billing (11) | 305 | 44 | MonthlyClosing (4) | 264 |
| 11 | BillsCardsBank (8) | 260 ~ 262 | 45 | Partner (16) | A1 |
| 12 | Bom (14) | A1 | 46 | Payroll (14) | 267 ~ 270 |
| 13 | Certificate (6) | 225 | 47 | Permission (3) | A1 |
| 14 | Chat (13) | 296 ~ 299 | 48 | Position (4) | A1 |
| 15 | Chatbot (7) | 346 | 49 | Purchase (19) | A1 |
| 16 | Collection (9) | 228 · 229 · 253 · 254 | 50 | Quotation (6) | 200 · 201 |
| 17 | CompanyBootstrap (2) | 348 | 51 | Report (14) | 202 · 205 · 212 ~ 216 + A1(발주·매입·반품 현황 · 순위 · 통계 · 수불 · 재고) |
| 18 | Company (2) | A1 | 52 | Resignation (6) | 302 |
| 19 | Cooltime (3) | 304 | 53 | Sales (24) | 203 ~ 211 |
| 20 | CsRequest (6) | 344 · 345 | 54 | Settings (13) | A1 (쿨타임 2문 = 304) |
| 21 | DataReset (1) | 334 | 55 | Stock (7) | A1 |
| 22 | DeliveryBatch (1) | 230 | 56 | Sync (3) | 350 |
| 23 | Department (4) | 286 | 57 | TaxInvoiceCert (5) | 226 |
| 24 | Device (16) | 325 · 327 · 328 + A1(목록) | 58 | TaxInvoice (5) | 221 ~ 223 |
| 25 | Document (7) | 217 · 218 | 59 | Tenants (1) | 353 |
| 26 | ESign (4) | 301 | 60 | TermsConsent (2) | 323 |
| 27 | Email (7) | 219 + A1(설정 3문) | 61 | TossWebhook (1) | 305 |
| 28 | Employee (11) | A1 | 62 | UnifiedCalendar (6) | 241 |
| 29 | Fax (5) | 220 | 63 | User (17) | A1 (좌석 2문 = 352) |
| 30 | Finance (16) | 240 · 250 · 252 · 255 ~ 259 · 263 | 64 | Warehouse (4) | A1 |
| 31 | FormTemplate (10) | A1 | 65 | WebhookInbound (3) | 351 |
| 32 | GridExport (1) | 243 + A1 | 66 | WorkReport (6) | 294 |
| 33 | Health (1) | 343 | 67 | Hr (12) | 288 ~ 290 · 295 |
| 34 | Install (1) | 349 | | | |

**빠진 컨트롤러 0.** A1 로만 넘긴 것 12개(Bom · Company · Employee · FormTemplate · Item · ItemSpec · Partner · Permission · Position · Purchase · Stock · Warehouse + Settings·User 는 일부만 여기). A1 대장이 `DepartmentController` 를 적지 않아 부서 관리는 여기(286)에 넣었다.

컨트롤러가 없는 기능 줄(서버 공통 · 상주 · 워치독 · 화면만): 208 · 227 · 231 · 232 · 242 · 244 · 251 · 265 · 266 · 285 · 287 · 303 · 321 · 324 · 331 · 340 ~ 342 · 352(서비스) · 354 ~ 357.

### 화면 폴더 대조 (`src/HitPan.Web/Pages`)

| 폴더 | 파일 수(.razor) | 이 대장 | A1 |
|---|---|---|---|
| `Sales/` | 14 | 200 ~ 216 · 221 ~ 224 | — |
| `Finance/` | 16 | 228 · 250 ~ 267 | — |
| `HR/` | 24 | 270 · 286 ~ 303 | — |
| `Approval/` | 5 | 283 | — |
| `Support/` | 3 | 344 · 345 | — |
| `Tax/` | 2 | 225 | — |
| `Setup/` | 1 | 348 | — |
| `Mobile/` | 11 | 231 · 328 | 품목·업체·발주·매입·반품 5개 |
| `Settings/` | 24 | 226 · 280 · 281 · 304 · 305 · 329 · 330 · 332 ~ 338 · 347 | 나머지 |
| `Stock/` · `Purchase/` · `Partners/` · `Items/` | — | — | 전부 |
| 뿌리 | `Dashboard` 240 · `Login` 320 · `Terms` 323 · `ExcelImportPage` 217 · `Sales` 206 · `Quotes` 232 · `Accounting` 244 · `More` 231 · `Welcome` 355 · `BetaClosedNoticePage` 354 · `Home` · `NotFound` 357 | | `Bom*` · `Item*` · `Partner*` · `Purchase` · `Stock` · `Settings` · `Users` · `UserPermissions` |

