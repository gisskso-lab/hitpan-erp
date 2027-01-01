# DB 설계서 · ERD — 히트판 ERP

> 세움 PM 브라운킴 · 2026-12-01 · 상태 🟡 2판([4] 독립 검증 조건부 — 표 · 칸 · 열쇠 전부 일치 · 점선은 이 판에서 고침) · 대표 지시 「설계에 데이터베이스 ERD도 추가」
> 재료 = `installer/hitpan_db_clean.sql`(신규 설치의 단 하나의 정본 — 헌법 #36) 을 **기계로 풀어** 만들었다. 칸 · 열쇠 · 설명은 손으로 다시 치지 않았다. 바닥 main `eb05fe48`.
> 🟢 고침([4] 검증 2026-12-01): 이름으로 이은 관계에서 틀린 것 1 을 지우고(`local_update_attempts.consent_id` 는 약관 동의가 아니라 업데이트 동의) 역할 이름 칸 · 후보 둘짜리를 손으로 이었다. 회사 칸(`tenant_id`)은 **일부러 안 그렸다**(거의 모든 표에 있다). `esign_records.device_id` 는 못 가름.
> 🔴 **한계** — 출하 DDL 이다. 이미 설치된 고객 PC 는 `src/HitPan.API/Migrations/SQL`(117개)로 같은 모양이 되어야 하지만 **실제 설치본과 맞대어 보지 않았다.** 출하 DDL 머리 글의 「137 테이블 + 8 트리거」는 낡은 글이다(지금 154).
> 묶음 = 그 표를 가장 많이 말하는 기능정의서 대메뉴(자동). 한 표가 여러 대메뉴에 닿으면 가장 많은 쪽에 두고 「닿는 기능」에 전부 적었다.

## §1 숫자

| 칸 | 값 |
|---|---|
| 표 | **154** |
| 칸 | **2204** |
| 외래 키(DB 가 강제) | 31 |
| 이름으로 이은 관계(코드가 지킴 · DB 강제 아님) | 136 |
| 유일 키 | 92 |
| 보조 인덱스 | 320 |
| 코드에 쓰는 문장이 없는 표 | 24 |
| 코드에 읽는 문장이 없는 표 | 24 |
| 둘 다 없는 표 | 16 |

### 트리거 3 · 뷰 9

- 트리거(DB 가 스스로 막거나 채우는 것): `trg_psp_ratio_insert`(BEFORE INSERT `partner_special_prices`) · `trg_psp_ratio_update`(BEFORE UPDATE `partner_special_prices`) · `trg_tax_invoices_issued_lock`(BEFORE UPDATE `tax_invoices`)
- 뷰: `v_partner_aging_buckets` · `v_partner_balance` · `v_partner_balance_calc` · `v_partner_collections_total` · `v_partner_payments_total` · `v_partner_purchase_orders_total` · `v_partner_receipts_total` · `v_partner_sales_orders_total` · `v_stock_integrity_check`

## §2 ERD — 묶음마다 (그림)

굵은 선(`||--o{`) = DB 외래 키 · 점선(`||..o{`) = 칸 이름으로 이은 것(DB 가 강제하지 않는다). 그림에는 열쇠 칸만 넣었다. 다른 묶음의 표로 가는 선은 그 표 이름만 보인다.

### 2-01 설정관리 (표 16)

```mermaid
erDiagram
  tenant_devices ||..o{ device_login_logs : "device_id"
  users ||..o{ device_login_logs : "user_id"
  partners ||..o{ email_send_history : "partner_id"
  users ||..o{ force_edit_logs : "user_id"
  users ||..o{ refresh_tokens : "user_id"
  user_sessions ||..o{ refresh_tokens : "session_id"
  users ||..o{ security_alerts : "user_id"
  users ||..o{ user_permissions : "user_id"
  users ||..o{ user_sessions : "user_id"
  departments ||..o{ users : "dept_id"
  device_login_logs {
    bigint log_id PK
    varchar device_id FK
    varchar user_id FK
  }
  email_send_history {
    varchar email_id PK
    varchar partner_id FK
  }
  email_settings {
    varchar tenant_id PK
  }
  force_edit_logs {
    varchar log_id PK
    varchar user_id FK
  }
  form_templates {
    char template_id PK
  }
  print_common_settings {
    char tenant_id PK
  }
  refresh_tokens {
    varchar token_id PK
    varchar user_id FK
    varchar session_id FK
  }
  security_alerts {
    varchar alert_id PK
    varchar user_id FK
  }
  device_register_tokens {
    char token_id PK
  }
  device_slot_policy_settings {
    varchar policy_id PK
  }
  tenant_settings {
    varchar tenant_id PK
  }
  tenants {
    varchar tenant_id PK
  }
  user_permissions {
    varchar perm_id PK
    varchar user_id FK
  }
  user_sessions {
    varchar session_id PK
    varchar user_id FK
  }
  users {
    varchar user_id PK
    varchar dept_id FK
  }
  workflow_settings {
    varchar setting_id PK
  }
```

### 2-02 그룹웨어 (표 25)

```mermaid
erDiagram
  approval_documents ||..o{ approval_history : "approval_id"
  approval_lines ||..o{ approval_line_steps : "approval_line_id"
  positions ||..o{ approval_line_steps : "position_id"
  employees ||..o{ approval_line_steps : "employee_id"
  employees ||..o{ attendance : "employee_id"
  departments ||..o{ departments : "parent_dept_id"
  users ||..o{ employees : "user_id"
  departments ||..o{ employees : "dept_id"
  users ||--o{ esign_records : "user_id"
  tenant_devices ||..o{ esign_records : "device_id"
  employees ||..o{ annual_leave_grants : "employee_id"
  employees ||..o{ employee_leave_of_absence : "employee_id"
  approval_documents ||..o{ employee_leave_of_absence : "approval_id"
  employees ||..o{ hr_reports : "employee_id"
  employees ||..o{ labor_contracts : "employee_id"
  esign_records ||..o{ labor_contracts : "esign_id"
  employees ||..o{ resignation_letters : "employee_id"
  approval_documents ||..o{ resignation_letters : "approval_id"
  employees ||..o{ leave_requests : "employee_id"
  employees ||..o{ overtime : "employee_id"
  employees ||..o{ payroll_slips : "employee_id"
  employee_leave_of_absence ||..o{ payroll_slips : "absence_id"
  departments ||..o{ chat_rooms : "dept_id"
  chat_rooms ||..o{ chat_room_members : "room_id"
  employees ||..o{ chat_room_members : "employee_id"
  chat_rooms ||..o{ chat_messages : "room_id"
  chat_rooms ||..o{ chat_files : "room_id"
  chat_messages ||..o{ chat_files : "message_id"
  approval_doc_lines {
    varchar line_id PK
  }
  approval_documents {
    varchar approval_id PK
  }
  approval_history {
    varchar history_id PK
    varchar approval_id FK
  }
  approval_line_steps {
    varchar step_id PK
    varchar approval_line_id FK
    varchar position_id FK
    varchar employee_id FK
  }
  approval_lines {
    varchar approval_line_id PK
  }
  approval_settings {
    varchar setting_id PK
  }
  attendance {
    varchar attendance_id PK
    varchar employee_id FK
  }
  departments {
    varchar dept_id PK
    varchar parent_dept_id FK
  }
  employees {
    varchar employee_id PK
    varchar user_id FK
    varchar dept_id FK
  }
  esign_records {
    varchar esign_id PK
    varchar user_id FK
    varchar device_id FK
  }
  labor_policy_settings {
    varchar policy_id PK
  }
  annual_leave_grants {
    varchar grant_id PK
    varchar employee_id FK
  }
  employee_leave_of_absence {
    varchar absence_id PK
    varchar employee_id FK
    varchar approval_id FK
  }
  hr_reports {
    varchar report_id PK
    varchar employee_id FK
  }
  labor_contracts {
    varchar contract_id PK
    varchar employee_id FK
    varchar esign_id FK
  }
  resignation_letters {
    varchar resignation_id PK
    varchar employee_id FK
    varchar approval_id FK
  }
  leave_requests {
    varchar request_id PK
    varchar employee_id FK
  }
  overtime {
    varchar overtime_id PK
    varchar employee_id FK
  }
  payroll_slips {
    varchar slip_id PK
    varchar employee_id FK
    varchar absence_id FK
  }
  positions {
    varchar position_id PK
  }
  chat_rooms {
    varchar room_id PK
    varchar dept_id FK
  }
  chat_room_members {
    varchar member_id PK
    varchar room_id FK
    varchar employee_id FK
  }
  chat_messages {
    varchar message_id PK
    varchar room_id FK
  }
  chat_files {
    varchar file_id PK
    varchar room_id FK
    varchar message_id FK
  }
  chat_file_settings {
    varchar tenant_id PK
  }
```

### 2-03 업체관리 (표 5)

```mermaid
erDiagram
  items ||..o{ item_special_prices : "item_id"
  partners ||..o{ item_special_prices : "partner_id"
  partners ||..o{ partner_contacts : "partner_id"
  partners ||..o{ partner_legacy_balances : "partner_id"
  partners ||..o{ partner_special_prices : "partner_id"
  items ||..o{ partner_special_prices : "item_id"
  employees ||..o{ partner_special_prices : "employee_id"
  item_special_prices {
    varchar price_id PK
    varchar item_id FK
    varchar partner_id FK
  }
  partner_contacts {
    varchar contact_id PK
    varchar partner_id FK
  }
  partner_legacy_balances {
    varchar balance_id PK
    varchar partner_id FK
  }
  partner_special_prices {
    varchar id PK
    varchar partner_id FK
    varchar item_id FK
    varchar employee_id FK
  }
  partners {
    varchar partner_id PK
  }
```

### 2-04 상품관리 (표 9)

```mermaid
erDiagram
  items ||..o{ bom_cost_cache : "product_item_id"
  items ||..o{ bom_headers : "product_item_id"
  bom_headers ||--o{ bom_items : "bom_id"
  items ||..o{ bom_items : "material_item_id"
  items ||..o{ item_specs : "item_id"
  items ||..o{ item_stock : "item_id"
  warehouses ||..o{ item_stock : "warehouse_id"
  warehouses ||..o{ items : "default_warehouse_id"
  partners ||..o{ items : "auto_order_partner_id"
  items ||..o{ stock_adjust_logs : "item_id"
  warehouses ||..o{ stock_adjust_logs : "warehouse_id"
  users ||..o{ stock_adjust_logs : "user_id"
  items ||..o{ stock_alerts : "item_id"
  partners ||..o{ stock_alerts : "partner_id"
  bom_headers ||..o{ stock_alerts : "bom_id"
  bom_cost_cache {
    varchar cache_id PK
    varchar product_item_id FK
  }
  bom_headers {
    varchar bom_id PK
    varchar product_item_id FK
  }
  bom_items {
    varchar bom_item_id PK
    varchar bom_id FK
    varchar material_item_id FK
  }
  item_groups {
    varchar group_id PK
  }
  item_specs {
    char spec_id PK
    char item_id FK
  }
  item_stock {
    varchar stock_id PK
    varchar item_id FK
    varchar warehouse_id FK
  }
  items {
    varchar item_id PK
    varchar auto_order_partner_id FK
    varchar default_warehouse_id FK
  }
  stock_adjust_logs {
    varchar adjust_id PK
    varchar item_id FK
    varchar warehouse_id FK
    varchar user_id FK
  }
  stock_alerts {
    varchar alert_id PK
    varchar item_id FK
    varchar partner_id FK
    varchar bom_id FK
  }
```

### 2-05 판매관리 (표 14)

```mermaid
erDiagram
  email_send_history ||..o{ email_attachment_history : "email_id"
  partners ||..o{ fax_send_history : "partner_id"
  partners ||..o{ partner_balance : "partner_id"
  quotations ||..o{ quotation_items : "quote_id"
  items ||..o{ quotation_items : "item_id"
  partners ||..o{ quotations : "partner_id"
  employees ||..o{ quotations : "employee_id"
  sales_orders ||..o{ quotations : "converted_order_id"
  partners ||--o{ sales_deliveries : "partner_id"
  sales_orders ||..o{ sales_deliveries : "order_id"
  employees ||..o{ sales_deliveries : "employee_id"
  sales_deliveries ||--o{ sales_delivery_items : "delivery_id"
  sales_order_items ||..o{ sales_delivery_items : "order_item_id"
  items ||..o{ sales_delivery_items : "item_id"
  warehouses ||..o{ sales_delivery_items : "warehouse_id"
  sales_orders ||--o{ sales_order_items : "order_id"
  items ||..o{ sales_order_items : "item_id"
  partners ||--o{ sales_orders : "partner_id"
  employees ||..o{ sales_orders : "employee_id"
  quotations ||..o{ sales_orders : "quotation_id"
  sales_delivery_items ||--o{ sales_return_items : "delivery_item_id"
  items ||--o{ sales_return_items : "item_id"
  sales_returns ||--o{ sales_return_items : "return_id"
  warehouses ||--o{ sales_return_items : "warehouse_id"
  sales_deliveries ||--o{ sales_returns : "delivery_id"
  partners ||--o{ sales_returns : "partner_id"
  items ||..o{ stock_ledger : "item_id"
  warehouses ||..o{ stock_ledger : "warehouse_id"
  partners ||..o{ stock_ledger : "partner_id"
  employees ||..o{ stock_ledger : "employee_id"
  email_attachment_history {
    varchar attachment_id PK
    varchar email_id FK
  }
  fax_send_history {
    varchar fax_id PK
    varchar partner_id FK
  }
  fax_settings {
    varchar tenant_id PK
  }
  monthly_summary {
    varchar summary_id PK
  }
  partner_balance {
    varchar balance_id PK
    varchar partner_id FK
  }
  quotation_items {
    varchar id PK
    varchar quote_id FK
    varchar item_id FK
  }
  quotations {
    varchar quote_id PK
    varchar partner_id FK
    varchar employee_id FK
    varchar converted_order_id FK
  }
  sales_deliveries {
    varchar delivery_id PK
    varchar order_id FK
    varchar partner_id FK
    varchar employee_id FK
  }
  sales_delivery_items {
    varchar delivery_item_id PK
    varchar delivery_id FK
    varchar order_item_id FK
    varchar item_id FK
    varchar warehouse_id FK
  }
  sales_order_items {
    varchar order_item_id PK
    varchar order_id FK
    varchar item_id FK
  }
  sales_orders {
    varchar order_id PK
    varchar partner_id FK
    varchar employee_id FK
    varchar quotation_id FK
  }
  sales_return_items {
    varchar return_item_id PK
    varchar return_id FK
    varchar delivery_item_id FK
    varchar item_id FK
    varchar warehouse_id FK
  }
  sales_returns {
    varchar return_id PK
    varchar delivery_id FK
    varchar partner_id FK
  }
  stock_ledger {
    bigint ledger_id PK
    varchar item_id FK
    varchar warehouse_id FK
    varchar partner_id FK
    varchar employee_id FK
  }
```

### 2-06 매입관리 (표 7)

```mermaid
erDiagram
  purchase_orders ||--o{ purchase_order_items : "po_id"
  items ||..o{ purchase_order_items : "item_id"
  warehouses ||..o{ purchase_order_items : "warehouse_id"
  partners ||--o{ purchase_orders : "partner_id"
  employees ||..o{ purchase_orders : "employee_id"
  purchase_receipts ||--o{ purchase_receipt_items : "receipt_id"
  purchase_order_items ||..o{ purchase_receipt_items : "po_item_id"
  items ||..o{ purchase_receipt_items : "item_id"
  warehouses ||..o{ purchase_receipt_items : "warehouse_id"
  partners ||--o{ purchase_receipts : "partner_id"
  purchase_orders ||..o{ purchase_receipts : "po_id"
  items ||..o{ purchase_return_items : "item_id"
  warehouses ||..o{ purchase_return_items : "warehouse_id"
  purchase_returns ||..o{ purchase_return_items : "return_id"
  purchase_receipts ||..o{ purchase_returns : "receipt_id"
  partners ||..o{ purchase_returns : "partner_id"
  monthly_summary_sources {
    bigint id PK
  }
  purchase_order_items {
    varchar po_item_id PK
    varchar po_id FK
    varchar item_id FK
    varchar warehouse_id FK
  }
  purchase_orders {
    varchar po_id PK
    varchar partner_id FK
    varchar employee_id FK
  }
  purchase_receipt_items {
    varchar receipt_item_id PK
    varchar receipt_id FK
    varchar po_item_id FK
    varchar item_id FK
    varchar warehouse_id FK
  }
  purchase_receipts {
    varchar receipt_id PK
    varchar po_id FK
    varchar partner_id FK
  }
  purchase_return_items {
    varchar return_item_id PK
    varchar return_id FK
    varchar item_id FK
    varchar warehouse_id FK
  }
  purchase_returns {
    varchar return_id PK
    varchar receipt_id FK
    varchar partner_id FK
  }
```

### 2-07 계산서관리 (표 2)

```mermaid
erDiagram
  sales_deliveries ||--o{ tax_invoices : "delivery_id"
  tax_invoices {
    varchar invoice_id PK
    varchar delivery_id FK
  }
  tenant_certificates {
    varchar cert_id PK
  }
```

### 2-08 재고관리 (표 1)

```mermaid
erDiagram
  warehouses {
    varchar warehouse_id PK
  }
```

### 2-09 회계관리 (표 14)

```mermaid
erDiagram
  partners ||..o{ bank_transactions : "partner_id"
  partners ||..o{ bills : "partner_id"
  card_payments ||..o{ card_payment_lines : "card_payment_id"
  partners ||..o{ card_payment_lines : "partner_id"
  partners ||..o{ cashbook : "partner_id"
  employees ||..o{ expenses : "employee_id"
  approval_documents ||..o{ expenses : "approval_id"
  employees ||..o{ hr_expense_requests : "employee_id"
  accounts ||--o{ journal_lines : "tenant_id,account_code"
  journal_entries ||--o{ journal_lines : "entry_id"
  partners ||..o{ journal_lines : "partner_id"
  payroll_slips ||..o{ payroll_slip_lines : "slip_id"
  employees ||..o{ severance_payments : "employee_id"
  partners ||..o{ payments : "partner_id"
  purchase_receipts ||..o{ payments : "ref_order_id"
  accounts {
    varchar account_code PK
    varchar tenant_id PK
  }
  bank_transactions {
    varchar bank_tx_id PK
    varchar partner_id FK
  }
  bills {
    varchar bill_id PK
    varchar partner_id FK
  }
  card_payment_lines {
    varchar line_id PK
    varchar card_payment_id FK
    varchar partner_id FK
  }
  card_payments {
    varchar card_payment_id PK
  }
  cashbook {
    varchar cashbook_id PK
    varchar partner_id FK
  }
  expenses {
    varchar expense_id PK
    varchar employee_id FK
    varchar approval_id FK
  }
  hr_expense_requests {
    varchar request_id PK
    varchar employee_id FK
  }
  journal_entries {
    varchar entry_id PK
  }
  journal_lines {
    bigint line_id PK
    varchar entry_id FK
    varchar partner_id FK
  }
  monthly_closing {
    varchar closing_id PK
  }
  payroll_slip_lines {
    varchar line_id PK
    varchar slip_id FK
  }
  severance_payments {
    varchar severance_id PK
    varchar employee_id FK
  }
  payments {
    varchar payment_id PK
    varchar partner_id FK
    varchar ref_order_id FK
  }
```

### 2-10 자료관리 (표 12)

```mermaid
erDiagram
  users ||..o{ audit_logs : "user_id"
  users ||..o{ audit_trail : "user_id"
  legacy_unposted_documents ||..o{ legacy_unposted_document_lines : "doc_id"
  items ||..o{ legacy_unposted_document_lines : "item_id"
  partners ||..o{ legacy_unposted_documents : "partner_id"
  migration_jobs ||--o{ migration_checkpoints : "job_id"
  audit_logs {
    varchar log_id PK
    varchar user_id FK
  }
  audit_trail {
    varchar log_id PK
    varchar user_id FK
  }
  backup_history {
    varchar backup_id PK
  }
  backup_settings {
    varchar tenant_id PK
  }
  legacy_unposted_document_lines {
    varchar line_id PK
    varchar doc_id FK
    varchar item_id FK
  }
  legacy_unposted_documents {
    varchar doc_id PK
    varchar partner_id FK
  }
  login_attempts {
    varchar attempt_id PK
  }
  migration_checkpoints {
    char checkpoint_id PK
    char job_id FK
  }
  migration_jobs {
    char job_id PK
  }
  restore_history {
    varchar restore_id PK
  }
  subscriptions {
    varchar subscription_id PK
  }
  tenant_etax_settings {
    varchar tenant_id PK
  }
```

### 2-11 고객지원센터 (표 5)

```mermaid
erDiagram
  cs_requests ||..o{ cs_outbox : "cs_request_id"
  cs_requests ||..o{ cs_replies : "cs_request_id"
  cs_requests ||..o{ cs_rating_outbox : "cs_request_id"
  cs_requests {
    varchar cs_request_id PK
  }
  cs_outbox {
    bigint outbox_id PK
    varchar cs_request_id FK
  }
  cs_replies {
    varchar reply_id PK
    varchar cs_request_id FK
  }
  cs_forbidden_rejects {
    bigint reject_id PK
  }
  cs_rating_outbox {
    bigint outbox_id PK
    varchar cs_request_id FK
  }
```

### 2-12 메뉴 밖 (표 18)

```mermaid
erDiagram
  users ||--o{ ai_conversations : "user_id"
  ai_conversations ||..o{ ai_usage_logs : "conv_id"
  billing_payment_methods ||..o{ billing_invoices : "payment_method_id"
  billing_subscriptions ||..o{ billing_invoices : "subscription_id"
  billing_payment_methods ||..o{ billing_payment_attempts : "payment_method_id"
  billing_invoices ||..o{ billing_payment_attempts : "invoice_id"
  billing_payment_methods ||..o{ billing_subscriptions : "payment_method_id"
  partners ||..o{ collections : "partner_id"
  users ||..o{ local_update_consents : "user_id"
  partners ||..o{ schedules : "partner_id"
  users ||--o{ tenant_devices : "user_id"
  users ||..o{ user_terms_consent : "user_id"
  ai_conversations {
    varchar conv_id PK
    varchar user_id FK
  }
  ai_usage_logs {
    bigint usage_id PK
    varchar conv_id FK
  }
  billing_invoices {
    varchar invoice_id PK
    varchar subscription_id FK
    varchar payment_method_id FK
  }
  billing_payment_attempts {
    varchar attempt_id PK
    varchar invoice_id FK
    varchar payment_method_id FK
  }
  billing_payment_methods {
    varchar payment_method_id PK
  }
  billing_settings {
    varchar setting_id PK
  }
  billing_subscriptions {
    varchar subscription_id PK
    varchar payment_method_id FK
  }
  collections {
    varchar collection_id PK
    varchar partner_id FK
  }
  hitpan_knowledge {
    varchar article_id PK
  }
  idempotency_keys {
    bigint id PK
  }
  local_company {
    varchar tenant_id PK
  }
  local_subscription {
    char tenant_id PK
  }
  local_update_consents {
    bigint id PK
    varchar user_id FK
  }
  local_update_status {
    bigint id PK
  }
  schedules {
    varchar schedule_id PK
    varchar partner_id FK
  }
  sync_tokens {
    char token_id PK
  }
  tenant_devices {
    varchar device_id PK
    varchar user_id FK
  }
  user_terms_consent {
    char consent_id PK
    char user_id FK
  }
```

### 2-99 기능 본문에 안 나온 표 (ERP_기능정의서 §6-2 에서 하나씩 가름) (표 26)

```mermaid
erDiagram
  sales_orders ||--o{ custom_order_specs : "order_id"
  sales_order_items ||..o{ custom_order_specs : "order_item_id"
  partners ||..o{ delivery_tracking : "partner_id"
  tax_invoices ||--o{ etax_send_history : "tax_invoice_id"
  employees ||..o{ evaluations : "employee_id"
  employees ||..o{ haccp_logs : "checker_employee_id"
  items ||--o{ inventory_lots : "item_id"
  warehouses ||..o{ inventory_lots : "warehouse_id"
  partners ||..o{ inventory_lots : "supplier_partner_id"
  local_update_consents ||..o{ local_update_attempts : "consent_id"
  items ||--o{ material_price_history : "item_id"
  migration_jobs ||--o{ migration_errors : "job_id"
  migration_checkpoints ||..o{ migration_errors : "checkpoint_id"
  items ||--o{ mold_assets : "product_item_id"
  partners ||..o{ mold_assets : "supplier_partner_id"
  mold_assets ||--o{ mold_production_log : "mold_id"
  partners ||..o{ service_tickets : "partner_id"
  items ||..o{ service_tickets : "item_id"
  tax_invoices ||--o{ tax_invoice_items : "invoice_id"
  tenant_devices ||..o{ tenant_devices_snapshot : "device_id"
  employees ||..o{ tenant_employees_snapshot : "employee_id"
  items ||--o{ work_in_process : "item_id"
  sales_order_items ||..o{ work_in_process : "order_item_id"
  employees ||..o{ work_in_process : "operator_employee_id"
  __efmigrationshistory {
    varchar MigrationId PK
  }
  ai_export_consents {
    bigint id PK
  }
  common_codes {
    char code_id PK
  }
  custom_order_specs {
    varchar spec_id PK
    varchar order_id FK
    varchar order_item_id FK
  }
  delivery_tracking {
    varchar tracking_id PK
    varchar partner_id FK
  }
  document_conversions {
    varchar conversion_id PK
  }
  geocoding_settings {
    varchar tenant_id PK
  }
  etax_send_history {
    char history_id PK
    char tax_invoice_id FK
  }
  evaluations {
    varchar eval_id PK
    varchar employee_id FK
  }
  events {
    varchar event_id PK
  }
  haccp_logs {
    bigint haccp_id PK
    varchar checker_employee_id FK
  }
  inventory_lots {
    varchar lot_id PK
    varchar item_id FK
    varchar warehouse_id FK
    varchar supplier_partner_id FK
  }
  ledger_balance_snapshot {
    varchar snapshot_id PK
  }
  local_update_apply_status {
    bigint id PK
  }
  local_update_attempts {
    bigint id PK
    bigint consent_id FK
  }
  material_price_history {
    varchar history_id PK
    varchar item_id FK
  }
  migration_errors {
    char error_id PK
    char job_id FK
    char checkpoint_id FK
  }
  mold_assets {
    varchar mold_id PK
    varchar product_item_id FK
    varchar supplier_partner_id FK
  }
  mold_production_log {
    bigint log_id PK
    varchar mold_id FK
  }
  schema_migrations {
    bigint id PK
  }
  service_tickets {
    varchar ticket_id PK
    varchar partner_id FK
    varchar item_id FK
  }
  status_history {
    varchar id PK
  }
  tax_invoice_items {
    varchar tax_invoice_item_id PK
    varchar invoice_id FK
  }
  tenant_devices_snapshot {
    char snapshot_id PK
    char device_id FK
  }
  tenant_employees_snapshot {
    char snapshot_id PK
    char employee_id FK
  }
  work_in_process {
    varchar wip_id PK
    varchar order_item_id FK
    varchar item_id FK
    varchar operator_employee_id FK
  }
```

## §3 표 목록 — 쓰는 쪽 · 읽는 쪽 · 닿는 기능

쓰는 쪽 · 읽는 쪽 = 코드에서 `INSERT · REPLACE · UPDATE · DELETE · TRUNCATE` / `FROM · JOIN` 뒤에 그 표 이름이 오는 파일(시험 제외). 문자열을 이어 만든 문장 · 자료 묶음 적재(임시 표 경유)는 안 잡힐 수 있다.

### 3-01 설정관리

| 표 | 칸 | 쓰는 쪽 | 읽는 쪽 | 닿는 기능 |
|---|---|---|---|---|
| `device_login_logs` | 7 | `TenantDeviceService` | **없음** | 325 · 334 |
| `device_register_tokens` | 8 | `TenantDeviceService` | `TenantDeviceService` | 325 · 328 |
| `device_slot_policy_settings` | 11 | `CompanyBootstrapProvisioner` | `CompanyBootstrapProvisioner` · `TenantDeviceService` | 325 |
| `email_send_history` | 17 | `EmailService` · `PayslipMailService` | `EmailService` | 021 · 219 |
| `email_settings` | 15 | `EmailService` | `EmailService` | 021 |
| `force_edit_logs` | 11 | `SettingsService` | **없음** | 017 · 334 |
| `form_templates` | 29 | `FormTemplateService` | `FormTemplateService` | 020 |
| `print_common_settings` | 8 | `SettingsService` | `PdfRenderService` · `SettingsService` | 019 |
| `refresh_tokens` | 9 | `AuthController` · `AuthService` · `CooltimeEngine` · `EmployeeService` · `UserService` | `AuthService` | 003 · 004 · 304 · 012 · 334 · 320 |
| `security_alerts` | 8 | `AuthService` | `TenantDeviceService` | 326 · 334 · 320 |
| `tenant_settings` | 36 | `SettingsService` | `AuthService` · `CooltimeEngine` · `SessionValidityMiddleware` · `SettingsService` | 016 · 017 · 304 · 093 · 334 · 321 |
| `tenants` | 43 | **없음** | `AuthController` · `CompanyBootstrapProvisioner` | 001 · 334 |
| `user_permissions` | 11 | `PermissionService` | `ApprovalService` · `EmployeeService` · `PermissionService` · `UserService` | 009 · 334 |
| `user_sessions` | 12 | `AuthController` · `AuthService` · `CooltimeEngine` · `EmployeeService` · `SettingsService` · `UserService` | `AuthService` · `CooltimeEngine` · `SessionLimitMiddleware` · `SessionValidityMiddleware` · `TenantDeviceService` | 003 · 004 · 016 · 304 · 326 · 012 · 334 · 320 · 321 |
| `users` | 28 | `CompanyBootstrapProvisioner` · `EmployeeService` · `UserService` | `AccountSeatGuard` · `ApprovalService` · `ChatService` · `CompanyBootstrapProvisioner` · `CsOutboxSenderWorker` · `DataResetService` 외 5 | 003 · 004 · 005 · 006 · 007 · 008 · 009 · 010 · 012 · 302 · 334 · 320 · 352 · 371 |
| `workflow_settings` | 6 | **없음** | `FinanceService` · `PurchaseService` | 017 · 093 · 259 |

### 3-02 그룹웨어

| 표 | 칸 | 쓰는 쪽 | 읽는 쪽 | 닿는 기능 |
|---|---|---|---|---|
| `annual_leave_grants` | 19 | `AnnualLeaveService` | `AnnualLeaveService` | 292 |
| `approval_doc_lines` | 14 | `ApprovalService` · `EmployeeService` | `ApprovalService` · `ApprovalTriggerHelper` · `EmployeeService` · `FinanceService` · `PayslipMailService` · `WorkReportService` | 012 · 280 · 281 |
| `approval_documents` | 19 | `ApprovalService` · `ApprovalTriggerHelper` · `EmployeeService` · `LeaveBalanceHelper` | `AbsenceService` · `ApprovalService` · `ApprovalTriggerHelper` · `ChatService` · `EmployeeService` · `FinanceService` 외 4 | 012 · 282 · 284 · 240 |
| `approval_history` | 11 | `ApprovalService` | `ApprovalService` | 284 |
| `approval_line_steps` | 7 | `ApprovalLineService` | `ApprovalLineService` · `PositionService` | 014 · 281 |
| `approval_lines` | 8 | `ApprovalLineService` | `ApprovalLineService` · `ApprovalTriggerHelper` | 281 |
| `approval_settings` | 11 | `ApprovalService` | `ApprovalService` · `ApprovalTriggerHelper` · `PayslipMailService` | 280 |
| `attendance` | 12 | `CooltimeEngine` · `HrService` | `CooltimeEngine` · `HrService` | 304 · 288 · 289 |
| `attendance_closing` | 11 | `AttendanceClosingService` | `ApprovalContentReader` · `ApprovalLinkHelper` · `AttendanceClosingService` | 288 · 289 |
| `chat_file_settings` | 6 | `ChatService` | `ChatService` | 296 |
| `chat_files` | 10 | `ChatService` | `ChatService` | 296 |
| `chat_messages` | 11 | `ChatService` | `ChatService` | 296 |
| `chat_room_members` | 7 | `ChatService` | `ChatService` | 296 |
| `chat_rooms` | 9 | `ChatService` | `ChatService` | 296 |
| `departments` | 9 | `DepartmentDtos` · `DepartmentService` · `EmployeeService` | `AbsenceService` · `ChatService` · `DepartmentService` · `EmployeeService` · `PayrollService` · `PayslipMailService` 외 3 | 011 · 024 · 286 |
| `employee_leave_of_absence` | 23 | `AbsenceService` · `ApprovalService` | `AbsenceService` · `ApprovalService` · `PayrollService` | 284 · 293 · 271 |
| `employees` | 58 | `AbsenceService` · `AnnualLeaveService` · `ApprovalService` · `CompanyBootstrapProvisioner` · `EmployeeLoginIdSync` · `EmployeeService` 외 3 | `AbsenceService` · `AnnualLeaveService` · `ApprovalLineService` · `ApprovalService` · `ChatService` · `CompanyBootstrapProvisioner` 외 24 | 003 · 006 · 007 · 011 · 012 · 013 · 284 · 287 · 291 · 293 · 071 · 088 · 241 · 350 |
| `esign_records` | 23 | `ESignatureService` | `ESignatureService` · `LaborContractService` | 300 |
| `hr_reports` | 20 | `ApprovalService` · `MdbMigrationService` · `WorkReportService` | `ChatService` · `MdbReconciliationService` · `WorkReportService` | 284 · 294 |
| `labor_contracts` | 23 | `LaborContractService` | `ChatService` · `LaborContractService` | 300 |
| `labor_policy_settings` | 14 | `AnnualLeaveService` · `CompanyBootstrapProvisioner` | `AnnualLeaveService` · `CompanyBootstrapProvisioner` | 292 |
| `leave_requests` | 14 | `ApprovalService` · `LeaveRequestService` | `ChatService` · `LeaveBalanceHelper` · `LeaveRequestService` · `UnifiedCalendarController` | 284 · 291 · 241 |
| `overtime` | 14 | `ApprovalService` · `HrService` | `HrService` | 284 · 290 |
| `payroll_slips` | 17 | `PayrollService` | `ChatService` · `FinanceService` · `PayrollService` · `PayslipMailService` · `PdfRenderService` | 270 · 267 |
| `positions` | 10 | `CompanyBootstrapProvisioner` · `EmployeeService` · `PositionService` | `ApprovalLineService` · `CompanyBootstrapProvisioner` · `EmployeeService` · `PositionService` | 011 · 014 · 287 |
| `resignation_letters` | 24 | `ResignationService` | `ResignationService` | 302 |

### 3-03 업체관리

| 표 | 칸 | 쓰는 쪽 | 읽는 쪽 | 닿는 기능 |
|---|---|---|---|---|
| `item_special_prices` | 12 | `ItemService` | `ItemService` · `PartnerService` | 037 · 045 |
| `partner_contacts` | 14 | `MdbMigrationService` · `PotherRepositories` | `PotherRepositories` | 034 |
| `partner_legacy_balances` | 10 | `MdbLegacyPartnerBalance` | `LegacyBalanceMatching` · `MdbLegacyPartnerBalance` · `MdbReconciliationService` · `PartnerBalanceRepository` · `PartnerController` · `PartnerService` | 030 · 039 · 254 · 329 · 331 · 240 |
| `partner_special_prices` | 21 | `PartnerService` | `PartnerService` | 035 · 036 · 037 |
| `partners` | 52 | `MdbLegacyPartnerBalance` · `MdbMigrationService` · `PartnerService` | `BillsCardsBankService` · `BomService` · `CollectionService` · `DocumentController` · `EmailController` · `FinanceService` 외 15 | 030 · 031 · 032 · 035 · 036 · 037 · 038 · 039 · 071 · 088 · 240 · 241 |

### 3-04 상품관리

| 표 | 칸 | 쓰는 쪽 | 읽는 쪽 | 닿는 기능 |
|---|---|---|---|---|
| `bom_cost_cache` | 7 | `BomService` | **없음** | 041 · 048 |
| `bom_headers` | 11 | `BomService` · `MdbMigrationService` | `BomService` · `ItemService` · `MdbMigrationService` · `MdbReconciliationService` · `SalesService` | 047 · 048 |
| `bom_items` | 10 | `BomService` · `MdbMigrationService` | `BomService` · `FinanceService` · `MdbReconciliationService` · `SalesService` | 047 · 048 |
| `item_groups` | 6 | **없음** | `ItemService` | 043 |
| `item_specs` | 9 | `ItemSpecService` | `ItemSpecService` | 044 |
| `item_stock` | 7 | `BomService` · `MdbLegacyFinalStock` · `MdbMigrationService` · `PurchaseService` · `SalesService` · `StockService` | `BomService` · `FinanceService` · `IntegrityCheckService` · `ItemService` · `MdbReconciliationService` · `ReportService` 외 3 | 040 · 041 · 047 · 049 · 050 · 051 · 207 · 208 · 209 · 211 · 075 · 079 · 084 · 085 외 7 |
| `items` | 41 | `BomService` · `ItemService` · `ItemSpecService` · `MdbMigrationService` | `BomService` · `DeliveryBatchService` · `DocumentController` · `FinanceService` · `ItemService` · `ItemTenantGuard` 외 13 | 037 · 040 · 041 · 042 · 043 · 044 · 045 · 046 · 047 · 048 · 049 · 075 · 088 · 240 외 1 |
| `stock_adjust_logs` | 12 | `BomService` | `ReportService` | 050 · 051 · 054 · 056 |
| `stock_alerts` | 13 | `BomService` · `PurchaseService` · `SyncEventPublisher` | `BomService` · `SyncEventPublisher` | 052 · 207 · 079 · 242 |

### 3-05 판매관리

| 표 | 칸 | 쓰는 쪽 | 읽는 쪽 | 닿는 기능 |
|---|---|---|---|---|
| `email_attachment_history` | 7 | `EmailService` | **없음** | 219 |
| `fax_send_history` | 16 | `FaxService` | `FaxService` | 220 |
| `fax_settings` | 13 | `FaxService` | `FaxService` | 220 |
| `monthly_summary` | 9 | `ApprovalTriggerHelper` · `MonthlySummaryGuard` | `IntegrityCheckService` · `MonthlyClosingService` | 207 · 209 · 211 · 079 · 084 · 085 · 252 · 367 |
| `partner_balance` | 10 | `CollectionService` · `PurchaseService` · `SalesService` · `SyncEventPublisher` | `PartnerService` | 030 · 039 · 207 · 209 · 211 · 079 · 084 · 085 · 228 · 252 · 253 |
| `quotation_items` | 12 | `QuotationService` | `PdfRenderService` · `QuotationService` · `ReportService` | 200 |
| `quotations` | 18 | `QuotationService` | `PdfRenderService` · `QuotationService` · `ReportService` | 200 · 201 · 202 · 232 · 231 |
| `sales_deliveries` | 23 | `DeliveryBatchService` · `MdbMigrationService` · `SalesService` · `TaxInvoiceService` | `AutoJournalHelper` · `CollectionService` · `DeliveryBatchService` · `DocumentController` · `FinanceService` · `LegacyBalanceMatching` 외 10 | 039 · 204 · 206 · 207 · 209 · 230 · 221 · 222 · 256 · 331 · 240 |
| `sales_delivery_items` | 13 | `DeliveryBatchService` · `MdbMigrationService` · `SalesService` | `DocumentController` · `MdbReconciliationService` · `PartnerService` · `PdfRenderService` · `ReportService` · `SalesService` | 037 · 206 · 230 |
| `sales_order_items` | 10 | `MdbMigrationService` · `QuotationService` · `SalesService` | `DocumentController` · `FinanceService` · `PdfRenderService` · `ReportService` · `SalesService` | 201 · 203 · 206 · 207 |
| `sales_orders` | 19 | `MdbMigrationService` · `QuotationService` · `SalesService` | `DocumentController` · `MdbMigrationService` · `MdbReconciliationService` · `PdfRenderService` · `QuotationService` · `ReportService` 외 1 | 201 · 203 · 206 · 207 |
| `sales_return_items` | 13 | `SalesService` | `FinanceService` · `PdfRenderService` · `ReportService` · `SalesService` | 211 |
| `sales_returns` | 18 | `SalesService` | `FinanceService` · `PdfRenderService` · `ReportService` · `SalesService` · `TaxInvoiceService` | 211 · 256 |
| `stock_ledger` | 20 | `BomService` · `MdbLegacyFinalStock` · `MdbMigrationService` · `PurchaseService` · `SalesService` · `StockService` | `FinanceService` · `MdbLegacyFinalStock` · `MdbMigrationService` · `MdbReconciliationService` · `PurchaseService` · `ReportService` 외 2 | 038 · 046 · 050 · 051 · 207 · 208 · 209 · 211 · 079 · 084 · 085 · 054 · 055 · 056 외 1 |

### 3-06 매입관리

| 표 | 칸 | 쓰는 쪽 | 읽는 쪽 | 닿는 기능 |
|---|---|---|---|---|
| `monthly_summary_sources` | 8 | `MonthlySummaryGuard` | **없음** | 079 |
| `purchase_order_items` | 11 | `BomService` · `MdbMigrationService` · `SalesService` | `DocumentController` · `FinanceService` · `PdfRenderService` · `PurchaseService` · `ReportService` · `SalesService` | 052 · 210 · 070 · 071 · 074 · 079 |
| `purchase_orders` | 18 | `BomService` · `MdbMigrationService` · `PurchaseService` · `SalesService` | `DocumentController` · `FinanceService` · `MdbMigrationService` · `MdbReconciliationService` · `PdfRenderService` · `PurchaseService` 외 2 | 052 · 210 · 070 · 071 · 073 · 075 · 079 |
| `purchase_receipt_items` | 13 | `MdbMigrationService` · `PurchaseService` | `DocumentController` · `FinanceService` · `MdbReconciliationService` · `PartnerService` · `PdfRenderService` · `PurchaseService` 외 1 | 037 · 074 · 076 · 081 · 088 |
| `purchase_receipts` | 17 | `MdbMigrationService` · `PurchaseService` | `AutoJournalHelper` · `CollectionService` · `DocumentController` · `FinanceService` · `LegacyBalanceMatching` · `MdbMigrationService` 외 7 | 074 · 076 · 079 · 081 · 088 · 254 · 256 · 331 · 240 |
| `purchase_return_items` | 10 | `PurchaseService` | `CollectionService` · `DocumentController` · `FinanceService` · `LegacyBalanceMatching` · `MdbReconciliationService` · `PdfRenderService` 외 2 | 082 · 083 · 086 · 088 |
| `purchase_returns` | 17 | `PurchaseService` | `CollectionService` · `DocumentController` · `FinanceService` · `LegacyBalanceMatching` · `MdbReconciliationService` · `PdfRenderService` 외 2 | 082 · 083 · 084 · 085 · 086 · 087 · 088 · 254 · 256 · 240 |

### 3-07 계산서관리

| 표 | 칸 | 쓰는 쪽 | 읽는 쪽 | 닿는 기능 |
|---|---|---|---|---|
| `tax_invoices` | 34 | `MdbMigrationService` · `TaxInvoiceService` | `DocumentController` · `MdbMigrationService` · `MdbReconciliationService` · `MigrationController` · `PdfRenderService` · `SalesService` 외 1 | 221 · 222 · 223 · 257 |
| `tenant_certificates` | 16 | `TenantCertificateService` | `TenantCertificateService` | 225 · 334 |

### 3-08 재고관리

| 표 | 칸 | 쓰는 쪽 | 읽는 쪽 | 닿는 기능 |
|---|---|---|---|---|
| `warehouses` | 12 | `CompanyBootstrapProvisioner` · `MdbMigrationService` · `WarehouseController` | `BomService` · `CompanyBootstrapProvisioner` · `DeliveryBatchService` · `MdbMigrationService` · `PurchaseService` · `ReportService` 외 4 | 053 · 057 |

### 3-09 회계관리

| 표 | 칸 | 쓰는 쪽 | 읽는 쪽 | 닿는 기능 |
|---|---|---|---|---|
| `accounts` | 8 | `CompanyBootstrapProvisioner` · `FinanceService` · `MdbMigrationService` | `CompanyBootstrapProvisioner` · `FinanceService` | 250 · 251 · 263 |
| `bank_transactions` | 18 | `BillsCardsBankService` · `MdbMigrationService` | `BillsCardsBankService` · `MdbReconciliationService` · `MigrationController` · `UnifiedCalendarController` | 260 · 241 |
| `bills` | 19 | `BillsCardsBankService` · `MdbMigrationService` | `BillsCardsBankService` | 260 |
| `card_payment_lines` | 9 | `BillsCardsBankService` · `MdbMigrationService` | `BillsCardsBankService` | 260 |
| `card_payments` | 17 | `BillsCardsBankService` · `MdbMigrationService` | `BillsCardsBankService` | 260 |
| `cashbook` | 21 | `FinanceService` · `MdbMigrationService` | `FinanceService` · `MdbReconciliationService` · `MigrationController` | 255 |
| `expenses` | 20 | `ApprovalService` · `FinanceService` · `MdbMigrationService` | `ChatService` · `FinanceService` · `MdbReconciliationService` · `MigrationController` | 284 · 250 · 258 · 259 |
| `expense_receipts` | 10 | `ExpenseReceiptService` | `ExpenseReceiptService` · `FinanceService` · `HrService` | 258 · 295 |
| `hr_expense_requests` | 14 | `ApprovalService` · `FinanceService` · `HrService` | `FinanceService` · `HrService` | 284 · 295 · 250 · 258 · 259 |
| `journal_entries` | 13 | `AutoJournalHelper` · `MdbMigrationService` | `AutoJournalHelper` · `FinanceService` · `IntegrityCheckService` · `MdbReconciliationService` · `PayrollService` · `PurchaseService` 외 1 | 050 · 207 · 079 · 084 · 228 · 250 · 251 · 253 · 258 · 267 |
| `journal_lines` | 10 | `AutoJournalHelper` · `MdbMigrationService` | `FinanceService` · `IntegrityCheckService` · `MdbMigrationService` · `MdbReconciliationService` | 050 · 207 · 079 · 084 · 228 · 250 · 251 · 253 · 258 · 267 · 367 |
| `monthly_closing` | 16 | `MonthlyClosingService` | `ApprovalTriggerHelper` · `CollectionService` · `MonthlyClosingService` | 264 · 265 |
| `payments` | 17 | `CollectionService` · `MdbMigrationService` | `CollectionService` · `FinanceService` · `LegacyBalanceMatching` · `MdbReconciliationService` · `MigrationController` | 253 · 254 · 260 · 331 · 240 |
| `payroll_slip_lines` | 11 | `PayrollService` | `PayrollService` · `PdfRenderService` | 267 |
| `severance_payments` | 20 | `PayrollService` | `PayrollService` | 268 |

### 3-10 자료관리

| 표 | 칸 | 쓰는 쪽 | 읽는 쪽 | 닿는 기능 |
|---|---|---|---|---|
| `audit_logs` | 10 | `AuditLogMiddleware` | `LogController` | 334 · 335 |
| `audit_trail` | 10 | `AuditService` · `HrService` · `IntegrityCheckService` · `SessionAccessTrail` | `HrService` · `LogController` · `TenantDeviceService` | 289 · 334 · 335 · 367 |
| `backup_history` | 10 | `BackupService` | `BackupService` | 332 |
| `backup_settings` | 10 | `BackupService` | `BackupService` | 332 |
| `legacy_unposted_document_lines` | 15 | `MdbLegacyUnpostedArchive` | `LegacyUnpostedDocumentService` · `MdbReconciliationService` | 330 |
| `legacy_unposted_documents` | 17 | `MdbLegacyUnpostedArchive` | `LegacyUnpostedDocumentService` · `MdbReconciliationService` | 330 |
| `login_attempts` | 5 | **없음** | **없음** | 334 |
| `migration_checkpoints` | 18 | `MdbMigrationService` | `MdbMigrationService` · `MigrationJobStore` | 329 |
| `migration_jobs` | 21 | `MigrationJobStore` | `MdbMigrationService` · `MigrationJobStore` | 329 |
| `restore_history` | 9 | `BackupService` | `BackupService` | 333 |
| `subscriptions` | 17 | **없음** | **없음** | 334 |
| `tenant_etax_settings` | 12 | **없음** | **없음** | 334 |

### 3-11 고객지원센터

| 표 | 칸 | 쓰는 쪽 | 읽는 쪽 | 닿는 기능 |
|---|---|---|---|---|
| `cs_forbidden_rejects` | 4 | `CsOutboxSenderWorker` · `CsRequestController` | **없음** | 344 |
| `cs_outbox` | 11 | `CsOutboxSenderWorker` · `CsRequestController` | `CsOutboxSenderWorker` · `CsRequestController` | 344 |
| `cs_rating_outbox` | 12 | `CsOutboxSenderWorker` · `CsRequestController` | `CsOutboxSenderWorker` · `CsRequestController` | 344 |
| `cs_replies` | 8 | `CsOutboxSenderWorker` · `CsRequestController` | `CsRequestController` | 344 · 345 |
| `cs_requests` | 14 | `CsOutboxSenderWorker` · `CsRequestController` | `CsOutboxSenderWorker` · `CsRequestController` | 344 · 345 |

### 3-12 메뉴 밖

| 표 | 칸 | 쓰는 쪽 | 읽는 쪽 | 닿는 기능 |
|---|---|---|---|---|
| `ai_conversations` | 12 | `ChatbotService` | `ChatbotService` | 346 |
| `ai_usage_logs` | 14 | `ChatbotService` | `ChatbotService` | 346 |
| `billing_invoices` | 26 | `BillingService` · `RefundService` · `TossWebhookService` | `BillingService` · `RefundService` · `TossWebhookService` | 305 |
| `billing_payment_attempts` | 10 | `BillingService` · `RefundService` · `TossWebhookService` | `TossWebhookService` | 305 |
| `billing_payment_methods` | 18 | `BillingService` | `BillingService` | 305 |
| `billing_settings` | 11 | `BillingService` | `BillingService` | 305 |
| `billing_subscriptions` | 15 | **없음** | `BillingService` | 305 |
| `collections` | 17 | `CollectionService` · `MdbMigrationService` · `SalesService` | `CollectionService` · `FinanceService` · `LegacyBalanceMatching` · `MdbReconciliationService` · `MigrationController` · `PartnerController` 외 2 | 039 · 209 · 228 · 331 · 240 · 241 |
| `hitpan_knowledge` | 13 | `ChatbotService` | `ChatbotService` | 346 |
| `idempotency_keys` | 9 | `IdempotencyCleanupService` · `IdempotencyMiddleware` | `IdempotencyMiddleware` | 321 |
| `local_company` | 32 | `CompanyBootstrapProvisioner` · `CompanyService` · `SettingsService` | `AccountSeatGuard` · `AnnualLeaveService` · `BackupService` · `CompanyBootstrapProvisioner` · `CompanyService` · `MainPcRegistrationService` 외 5 | 001 · 002 · 334 · 348 · 353 · 370 · 371 |
| `local_subscription` | 32 | `ChatbotService` · `CompanyBootstrapProvisioner` · `WebhookInboundController` | `AccountSeatGuard` · `ChatbotService` · `CompanyBootstrapProvisioner` · `SessionLimitMiddleware` · `SlotPolicyDefaults` · `TenantDeviceService` 외 1 | 003 · 008 · 334 · 346 · 348 · 351 · 352 · 370 · 371 |
| `local_update_consents` | 7 | `AuthController` | `AuthController` · `UpdateIssueJudge` · `WatchdogConsentReader` | 336 · 373 |
| `local_update_status` | 9 | `WatchdogStatusWriter` | `AuthController` · `WatchdogConsentReader` | 336 · 340 · 341 |
| `schedules` | 16 | `UnifiedCalendarController` | `UnifiedCalendarController` | 241 |
| `sync_tokens` | 7 | `SyncTokenService` | `SyncTokenService` | 350 |
| `tenant_devices` | 22 | `MainPcProofService` · `MainPcRegistrationService` · `TenantDeviceService` | `DeviceAuthMiddleware` · `MainPcProofService` · `MainPcRegistrationService` · `SyncService` · `TenantDeviceService` | 325 · 334 · 327 · 328 · 350 |
| `user_terms_consent` | 12 | `TermsConsentController` · `TermsConsentService` | `TermsConsentController` · `TermsConsentMiddleware` · `TermsConsentService` | 334 · 323 · 324 |

### 3-99 기능 본문에 안 나온 표 (ERP_기능정의서 §6-2 에서 하나씩 가름)

| 표 | 칸 | 쓰는 쪽 | 읽는 쪽 | 닿는 기능 |
|---|---|---|---|---|
| `__efmigrationshistory` | 2 | **없음** | **없음** | — |
| `ai_export_consents` | 7 | **없음** | `ExternalAiGate` | — |
| `common_codes` | 8 | `CommonCodeSeeder` | `CommonCodeSeeder` | — |
| `custom_order_specs` | 17 | **없음** | **없음** | — |
| `delivery_tracking` | 11 | `MdbMigrationService` · `PotherRepositories` | `PotherRepositories` | — |
| `document_conversions` | 10 | **없음** | **없음** | — |
| `etax_send_history` | 20 | **없음** | **없음** | — |
| `evaluations` | 10 | **없음** | **없음** | — |
| `events` | 9 | `MdbMigrationService` · `PotherRepositories` | `PotherRepositories` | — |
| `geocoding_settings` | 9 | **없음** | `KakaoGeocodingService` | — |
| `haccp_logs` | 10 | **없음** | **없음** | — |
| `inventory_lots` | 14 | **없음** | **없음** | — |
| `ledger_balance_snapshot` | 6 | **없음** | **없음** | — |
| `local_update_apply_status` | 7 | `WatchdogStatusWriter` | `FormTemplateService` | — |
| `local_update_attempts` | 8 | `WatchdogStatusWriter` | `UpdateIssueJudge` · `WatchdogConsentReader` | — |
| `material_price_history` | 11 | **없음** | **없음** | — |
| `migration_errors` | 20 | `MdbMigrationService` | **없음** | — |
| `mold_assets` | 18 | **없음** | **없음** | — |
| `mold_production_log` | 11 | **없음** | **없음** | — |
| `schema_migrations` | 6 | `MigrationRunner` | `MigrationRunner` · `WatchdogStatusWriter` | — |
| `service_tickets` | 13 | `MdbMigrationService` · `PotherRepositories` | `PotherRepositories` | — |
| `status_history` | 10 | **없음** | **없음** | — |
| `tax_invoice_items` | 10 | `MdbMigrationService` | **없음** | — |
| `tenant_devices_snapshot` | 6 | **없음** | `TenantSnapshotService` | — |
| `tenant_employees_snapshot` | 8 | **없음** | `TenantSnapshotService` | — |
| `work_in_process` | 11 | **없음** | **없음** | — |

## §4 표 정의 — 칸 전부

### 4-01 설정관리

#### `device_login_logs` — 기기 로그인 이력

- 기본 키 `log_id` · 인덱스 `tenant_id,device_id` / `login_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `log_id` | bigint(20) · 자동 증가 | 불가 |  |  |
| `device_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `user_id` | varchar(36) | 불가 |  |  |
| `ip_address` | varchar(50) | 가능 |  |  |
| `login_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `login_result` | varchar(20) | 불가 |  | success / denied_limit / denied_revoked |

#### `device_register_tokens` — 모바일기기 등록 QR 토큰 — 10분 만료·1회용, 해시만 저장

- 기본 키 `token_id` · 유일 `token_hash` · 인덱스 `tenant_id,used_at,expires_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `token_id` | char(36) | 불가 |  | UUID |
| `tenant_id` | char(36) | 불가 |  | 테넌트 ID |
| `token_hash` | varchar(128) | 불가 |  | SHA-256 hash — 평문 토큰은 저장하지 않는다(sync_tokens 와 같은 원칙) |
| `issued_by` | varchar(36) | 가능 |  | 발급한 대표계정 user_id — QR 을 띄운 사람이 곧 승인자다 |
| `issued_at` | datetime(6) | 불가 | current_timestamp(6) | 발급 시각 |
| `expires_at` | datetime(6) | 불가 |  | 만료 시각 (발급 + 10분). 짧게 두는 이유: QR 이 화면에 떠 있는 동안만 유효해야 한다 |
| `used_at` | datetime(6) | 가능 |  | 사용 시각 — 1회용. 한 번 쓰면 다시 못 쓴다 |
| `used_device_id` | varchar(36) | 가능 |  | 이 토큰으로 등록된 기기 |

#### `device_slot_policy_settings` — 2026-10-05 폐기 · 읽지 않음(계정 과금 전환 · D-12 · DB-136). 옛 뜻: 기기 슬롯 기준값(DB-104)

- 기본 키 `policy_id` · 유일 `tenant_id,policy_key` · 인덱스 `tenant_id,policy_key`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `policy_id` | varchar(36) | 불가 |  | PK |
| `tenant_id` | varchar(36) | 불가 |  | 테넌트(헌법 #2 — JWT 클레임에서만 온다) |
| `policy_key` | varchar(60) | 불가 |  | 기준값 열쇠. 예: tier.basic.pc_limit |
| `policy_value` | int(11) | 불가 |  | 값. 대수·금액 모두 정수 하나로 담는다 |
| `value_unit` | varchar(20) | 불가 | 'count' | 단위: count(대)\|krw(원) |
| `label` | varchar(100) | 불가 |  | 사람이 읽는 이름. 화면에 그대로 보여준다 |
| `description` | varchar(300) | 가능 |  | 무엇을 뜻하는 값인지 |
| `updated_by` | varchar(36) | 가능 |  | 누가 고쳤나 |
| `updated_reason` | varchar(200) | 가능 |  | 왜 고쳤나 — 요금이라 수정 이력이 필수다 |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `email_send_history`

- 기본 키 `email_id` · 인덱스 `tenant_id,sent_atDESC` / `tenant_id,document_type,document_no` / `tenant_id,partner_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `email_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `sent_at` | datetime | 불가 |  |  |
| `sent_by_user` | varchar(36) | 가능 |  |  |
| `document_type` | varchar(20) | 불가 |  |  |
| `document_no` | varchar(40) | 불가 |  |  |
| `document_id` | varchar(36) | 가능 |  |  |
| `partner_id` | varchar(36) | 가능 |  |  |
| `recipient_email` | varchar(120) | 불가 |  |  |
| `cc_email` | varchar(255) | 가능 |  |  |
| `bcc_email` | varchar(255) | 가능 |  |  |
| `subject` | varchar(200) | 불가 |  |  |
| `body_text` | text | 가능 |  |  |
| `has_attachment` | tinyint(1) | 불가 | 0 |  |
| `status` | varchar(20) | 불가 |  |  |
| `error_message` | text | 가능 |  |  |
| `smtp_response` | varchar(500) | 가능 |  |  |

#### `email_settings`

- 기본 키 `tenant_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `tenant_id` | varchar(36) | 불가 |  |  |
| `smtp_host` | varchar(100) | 불가 |  |  |
| `smtp_port` | int(11) | 불가 | 587 |  |
| `smtp_user` | varchar(120) | 불가 |  |  |
| `smtp_password_enc` | varbinary(512) | 가능 |  |  |
| `use_ssl` | tinyint(1) | 불가 | 1 |  |
| `from_address` | varchar(120) | 불가 |  |  |
| `from_name` | varchar(60) | 가능 |  |  |
| `bcc_self` | tinyint(1) | 불가 | 0 |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `last_test_at` | datetime | 가능 |  |  |
| `last_test_result` | varchar(20) | 가능 |  |  |
| `last_test_error` | text | 가능 |  |  |
| `created_at` | datetime | 불가 | current_timestamp() |  |
| `updated_at` | datetime | 불가 | current_timestamp() |  |

#### `force_edit_logs`

- 기본 키 `log_id` · 인덱스 `tenant_id` / `table_name,record_id` / `created_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `log_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `user_id` | varchar(36) | 불가 |  |  |
| `table_name` | varchar(50) | 불가 |  |  |
| `record_id` | varchar(36) | 불가 |  |  |
| `field_name` | varchar(50) | 불가 |  |  |
| `before_value` | text | 가능 |  |  |
| `after_value` | text | 가능 |  |  |
| `reason` | varchar(200) | 가능 |  |  |
| `ip_address` | varchar(50) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `form_templates` — 양식정보설정 — paper_mode 분기 박제 (사장님 헌법 2026-05-31)

- 기본 키 `template_id` · 유일 `tenant_id,form_type,default_key` · 인덱스 `tenant_id,form_type,is_active,is_default`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `template_id` | char(36) | 불가 |  |  |
| `tenant_id` | char(36) | 불가 |  |  |
| `form_type` | varchar(30) | 불가 |  | estimate, sales_order, delivery, purchase_order, receipt, purchase_return, sales_return, tax_invoice |
| `template_name` | varchar(100) | 불가 |  |  |
| `paper_mode` | varchar(10) | 불가 | 'plain' | plain=A4 순백지 / preprint=양식용지 구입 |
| `paper_size` | varchar(10) | 불가 | 'A4' | A4·A5·Letter |
| `orientation` | varchar(10) | 불가 | 'portrait' | portrait·landscape |
| `margin_top_mm` | decimal(5,2) | 불가 | 15 |  |
| `margin_left_mm` | decimal(5,2) | 불가 | 15 |  |
| `margin_right_mm` | decimal(5,2) | 불가 | 15 |  |
| `margin_bottom_mm` | decimal(5,2) | 불가 | 15 |  |
| `field_coords_json` | longtext | 가능 |  | preprint 모드 좌표: [{"key":"partner_name","x_mm":30,"y_mm":40,"font_pt":10}] |
| `background_image_url` | varchar(500) | 가능 |  | 미리보기용 (HITWIN JPG 참조) |
| `show_company_logo` | tinyint(1) | 불가 | 1 | 순백지 모드에서만 적용 |
| `show_company_seal` | tinyint(1) | 불가 | 1 |  |
| `show_border` | tinyint(1) | 불가 | 1 | 순백지 = 1, 양식용지 = 0 |
| `print_copy_mode` | varchar(10) | 불가 | 'recipient' | both=공급자+공급받는자 2장 / recipient=공급받는자만 / supplier=공급자만 (DB-90) |
| `style_key` | varchar(20) | 불가 | 'basic' | 디자인 스타일 (DB-90). basic·formal·simple·large — 빈 A4 순백지이고 양식 그림이 없는 양식에만 쓰임(그 밖은 basic 모양) |
| `show_tear_line` | tinyint(1) | 불가 | 0 | 1=한 장에 두 벌+가운데 자르는 선 / 0=벌마다 한 쪽씩 (DB-147). print_copy_mode=both 일 때만 쓰인다 |
| `print_background` | tinyint(1) | 불가 | 0 | 1=양식지 그림을 실제 종이에도 찍는다 / 0=안 찍는다(기본, DB-148). paper_mode 와 다른 축 — 곱해진다 |
| `show_watermark` | tinyint(1) | 가능 |  | 1=이 양식만 켠다 / 0=이 양식만 끈다 / NULL=공통(print_common_settings)을 따른다(기본, DB-148). 재료는 local_company.logo_url |
| `watermark_opacity` | decimal(3,2) | 가능 |  | 워터마크 명도 0.00~1.00. NULL=공통값(print_common_settings)을 따른다 (DB-148) |
| `watermark_saturate` | decimal(3,2) | 가능 |  | 워터마크 채도 0.00~1.00 (0=흑백). NULL=공통값을 따른다 (DB-148) |
| `watermark_scale_pct` | smallint(5) unsigned | 가능 |  | 워터마크 크기 — 용지 짧은 변 대비 %. NULL=공통값을 따른다 (DB-148) |
| `is_default` | tinyint(1) | 불가 | 0 | 1=신규 발행 시 기본 적용 |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `created_at` | datetime(3) | 불가 | current_timestamp(3) |  |
| `updated_at` | datetime(3) | 불가 | current_timestamp(3) |  |
| `default_key` | tinyint(4) · 계산 칸 | 가능 |  | 활성 기본 하나 보장용 (DB-150). 활성 기본일 때만 1, 아니면 NULL — 값을 직접 쓰지 않는다 |

#### `print_common_settings` — 인쇄 공통 설정 (DB-148)

- 기본 키 `tenant_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `tenant_id` | char(36) | 불가 |  | tenants.tenant_id — JWT 클레임에서만 채운다 (#2) |
| `watermark_enabled` | tinyint(1) | 불가 | 0 | 1=기본으로 워터마크를 깐다 — form_templates.show_watermark 가 NULL 인 양식(기본)에 그대로 먹고, 양식마다 켜거나 끌 수 있다 |
| `watermark_opacity` | decimal(3,2) | 불가 | 0 | 명도 제안값 0.12 — 2026-10-26 실측(중앙픽셀 R=255 G=223 B=223). 고객이 바꾼다 |
| `watermark_saturate` | decimal(3,2) | 불가 | 0 | 채도 제안값 0.15 — 색이 옅은 회색에 가까워져 본문과 안 다툰다. 고객이 바꾼다 |
| `watermark_scale_pct` | smallint(5) unsigned | 불가 | 60 | 크기 제안값 60% (용지 짧은 변 대비) — 「정중앙 크게」. 고객이 바꾼다 |
| `print_background_default` | tinyint(1) | 불가 | 0 | [예약 - 2026-10-26 기준 읽는 코드 0건] 새 양식의 print_background 초기값으로 쓸 자리. 쓰는 차수에 배선한다 |
| `created_at` | datetime(3) | 불가 | current_timestamp(3) |  |
| `updated_at` | datetime(3) | 불가 | current_timestamp(3) |  |

#### `refresh_tokens`

- 기본 키 `token_id` · 인덱스 `user_id` / `token_hash(250)` / `expires_at` / `user_id,session_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `token_id` | varchar(36) | 불가 |  |  |
| `user_id` | varchar(36) | 불가 |  |  |
| `token_hash` | varchar(256) | 불가 |  |  |
| `ip_address` | varchar(50) | 가능 |  |  |
| `user_agent` | varchar(500) | 가능 |  |  |
| `expires_at` | datetime(6) | 불가 |  |  |
| `is_revoked` | tinyint(1) | 불가 | 0 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `session_id` | varchar(36) | 가능 |  | 이 refresh 토큰을 낳은 로그인의 세션 번호(JWT sid). 로그아웃·죽은 PC 정리가 이 로그인만 가른다. NULL=sid 미탑재·옛 행 (DB-130) |

#### `security_alerts`

- 기본 키 `alert_id` · 인덱스 `tenant_id` / `alert_type` / `created_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `alert_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 가능 |  |  |
| `user_id` | varchar(36) | 가능 |  |  |
| `alert_type` | varchar(50) | 불가 |  |  |
| `description` | varchar(500) | 가능 |  |  |
| `ip_address` | varchar(50) | 가능 |  |  |
| `is_resolved` | tinyint(1) | 불가 | 0 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `tenant_settings`

- 기본 키 `tenant_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `tenant_id` | varchar(36) | 불가 |  |  |
| `allow_force_price_input` | tinyint(1) | 불가 | 1 |  |
| `allow_force_vat_input` | tinyint(1) | 불가 | 0 |  |
| `allow_zero_price` | tinyint(1) | 불가 | 0 |  |
| `allow_past_edit` | tinyint(1) | 불가 | 0 |  |
| `past_edit_password_hash` | varchar(100) | 가능 |  |  |
| `allow_force_stock_adjust` | tinyint(1) | 불가 | 1 |  |
| `allow_credit_override` | tinyint(1) | 불가 | 0 |  |
| `price_deviation_limit` | int(11) | 불가 | 50 |  |
| `force_edit_require_password` | tinyint(1) | 불가 | 1 |  |
| `stock_eval_method` | varchar(20) | 불가 | 'fifo' | 재고평가방법: fifo/lifo/avg |
| `use_multi_warehouse` | tinyint(1) | 불가 | 0 | 다중창고 사용여부 |
| `stock_shortage_alert` | tinyint(1) | 불가 | 1 | 재고부족 알림 |
| `allow_minus_stock` | tinyint(1) | 불가 | 0 | 마이너스 재고 허용 |
| `price_input_type` | varchar(10) | 불가 | 'vat_in' | 단가입력방식: vat_in/vat_out |
| `auto_vat_adjust` | tinyint(1) | 불가 | 1 | 부가세 자동계산 |
| `vat_round_type` | varchar(10) | 불가 | 'round' | 부가세 반올림방식: round/ceil/floor |
| `price_a_rate` | decimal(5,2) | 불가 | 0 | 단가A 할인율 |
| `price_b_rate` | decimal(5,2) | 불가 | 0 | 단가B 할인율 |
| `price_c_rate` | decimal(5,2) | 불가 | 0 | 단가C 할인율 |
| `price_d_rate` | decimal(5,2) | 불가 | 0 | 단가D 할인율 |
| `price_e_rate` | decimal(5,2) | 불가 | 0 | 단가E 할인율 |
| `use_credit_limit` | tinyint(1) | 불가 | 0 | 여신한도 사용여부 |
| `credit_limit_amount` | decimal(18,2) | 불가 | 0 | 기본 여신한도금액 |
| `show_purchase_price` | tinyint(1) | 불가 | 0 | 매입단가 표시여부 |
| `use_sales_by_employee` | tinyint(1) | 불가 | 0 | 담당자별 매출 집계 |
| `use_personal_info_protect` | tinyint(1) | 불가 | 0 | 개인정보보호모드 |
| `industry_type` | varchar(30) | 불가 | 'general' | 업종: general/food/elec/plastic/wood |
| `enforce_tenant_session_limit` | tinyint(1) | 불가 | 0 | 축A 테넌트 총량 동시세션 제한(SessionLimitMiddleware) 사용 여부. 0=끔(기본). 켜기 전 테넌트별 활성 사용자 수 실측 필수 (DB-127) |
| `enforce_single_pc_login` | tinyint(1) | 불가 | 0 | 축B 같은 계정 PC 동시로그인 차단 사용 여부. 0=끔(기본 · DB-128). 켜는 것은 별도 결재. 모바일은 대상 아님 (DB-127 신설 · DB-128 기본 OFF) |
| `enforce_session_validity` | tinyint(1) | 불가 | 1 | 세션 생존 확인(로그아웃·밀어내기 즉시 반영). 0=비상 끔. 축B(enforce_single_pc_login)와 별개 스위치 (DB-129) |
| `enforce_one_pc_login` | tinyint(1) | 불가 | 1 | 같은 계정 PC 동시로그인 차단(PC 1대 · 모바일 FREE · 먼저 들어온 PC 가 이긴다). 1=켬(기본) · 0=비상 끔. 행 없음도 켬으로 읽는다 (DB-131) |
| `cooltime_enabled` | tinyint(1) | 불가 | 0 | 설정 시각 자동 로그아웃(PC 만). 0=끔(기본) · 1=켬. 행 없음도 끔 (DB-132) |
| `cooltime_at` | time | 가능 |  | 자동 로그아웃 시각(서버 PC 로컬 시각 · 00:00~23:59). NULL=미설정 — 켜려면 필수 (DB-132) |
| `regular_leave_time` | time | 가능 |  | 정시 퇴근 시각(로컬). 자동 로그아웃으로 끝난 사람의 퇴근을 이 시각으로 적는다. NULL=미설정 (DB-132) |
| `cooltime_changed_at` | datetime(6) | 가능 |  | 자동 로그아웃을 켜거나 시각을 바꾼 저장 순간(UTC). 이 순간 이전의 설정 시각에서는 묻지도 끝내지도 않는다(저장 뒤 첫 설정 시각부터). NULL=기록 없음 (DB-132) |

#### `tenants`

- 기본 키 `tenant_id` · 유일 `tenant_code`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `tenant_id` | varchar(36) | 불가 |  |  |
| `platform_id` | varchar(36) | 가능 |  |  |
| `tenant_code` | varchar(20) | 불가 |  |  |
| `company_name` | varchar(100) | 불가 |  |  |
| `biz_no` | varchar(100) | 불가 |  |  |
| `ceo_name` | varchar(50) | 불가 |  |  |
| `tel` | varchar(100) | 가능 |  |  |
| `address` | varchar(200) | 가능 |  |  |
| `reseller_id` | varchar(36) | 가능 |  |  |
| `max_users` | tinyint(3) unsigned | 불가 | 5 |  |
| `status` | varchar(20) | 불가 | 'trial' |  |
| `is_locked_from_landing` | tinyint(1) | 불가 | 0 | 1=랜딩에서 들어온 회사정보, ERP 내 수정 금지 (헌법 #35) |
| `bootstrap_at` | datetime(6) | 가능 |  | ERP 첫 부팅 자동 반영 시점 (헌법 #20 워크플로우 검증용) |
| `trial_ends_at` | datetime(6) | 가능 |  |  |
| `db_host` | varchar(100) | 불가 |  |  |
| `db_name` | varchar(50) | 불가 |  |  |
| `license_key_hash` | varchar(256) | 불가 |  |  |
| `reseller_tier` | tinyint(3) unsigned | 불가 |  |  |
| `created_at` | datetime(6) | 불가 |  |  |
| `updated_at` | datetime(6) | 불가 |  |  |
| `biz_type` | varchar(50) | 가능 |  |  |
| `biz_item` | varchar(100) | 가능 |  |  |
| `fax` | varchar(20) | 가능 |  |  |
| `zip_code` | varchar(10) | 가능 |  |  |
| `logo_url` | varchar(200) | 가능 |  |  |
| `email` | varchar(100) | 가능 |  |  |
| `tax_type` | varchar(20) | 불가 | 'taxable' |  |
| `fiscal_month` | int(11) | 불가 | 12 |  |
| `corp_no` | varchar(13) | 가능 |  |  |
| `subsidiary_no` | varchar(4) | 가능 |  |  |
| `ai_mode` | varchar(20) | 불가 | 'hitpan_pool' | hitpan_pool / byok / hybrid |
| `ai_token_monthly_limit` | int(11) | 불가 | 100000 | 월 토큰 한도 (티어 기본값: basic 100K, pro 500K, enterprise 3M) |
| `ai_token_extra` | int(11) | 불가 | 0 | 추가 구매 토큰 |
| `anthropic_api_key_encrypted` | varchar(512) | 가능 |  | BYOK 모드에서 고객사 Anthropic 키 (AES-256 암호화) |
| `anthropic_api_key_last4` | varchar(8) | 가능 |  | BYOK 키 마지막 4자리 (UI 표시용) |
| `anthropic_key_status` | varchar(20) | 불가 | 'none' | none / valid / invalid / expired |
| `subscription_tier` | varchar(20) | 불가 | 'basic' | basic / pro / enterprise (subscriptions.plan_type 미러) |
| `extra_device_slots` | int(11) | 불가 | 0 | 2026-10-05 폐기 · 읽지 않음(계정 과금 전환 · D-12 · DB-136). 옛 뜻: 추가 구매 디바이스 슬롯 |
| `homepage` | varchar(200) | 가능 |  |  |
| `initial_date` | date | 가능 |  |  |
| `e_invoice_server` | varchar(200) | 가능 |  |  |
| `e_invoice_id` | varchar(100) | 가능 |  |  |
| `e_invoice_enabled` | tinyint(1) | 불가 | 0 |  |

#### `user_permissions`

- 기본 키 `perm_id` · 유일 `tenant_id,user_id,menu_code` · 인덱스 `tenant_id` / `tenant_id,user_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `perm_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `user_id` | varchar(36) | 불가 |  |  |
| `menu_code` | varchar(30) | 불가 |  |  |
| `can_view` | tinyint(1) | 불가 | 0 |  |
| `can_create` | tinyint(1) | 불가 | 0 |  |
| `can_update` | tinyint(1) | 불가 | 0 |  |
| `can_delete` | tinyint(1) | 불가 | 0 |  |
| `can_export` | tinyint(1) | 불가 | 0 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `user_sessions`

- 기본 키 `session_id` · 인덱스 `user_id` / `tenant_id` / `is_active` / `user_id,device_kind,expires_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `session_id` | varchar(36) | 불가 |  |  |
| `user_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 가능 |  |  |
| `ip_address` | varchar(50) | 가능 |  |  |
| `user_agent` | varchar(500) | 가능 |  |  |
| `login_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `last_active_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `expires_at` | datetime(6) | 가능 |  | 세션 만료일시 |
| `device_kind` | enum('pc','mobile') | 불가 | 'mobile' | 세션을 만든 기기 종류. pc=축B 동시로그인 차단 대상, mobile=대상 아님(FREE). 서버 판정값(UA 추론 아님). 기본 mobile=모르는 것은 싼 칸으로 (DB-127) |
| `cooltime_asked_at` | datetime(6) | 가능 |  | 자동 로그아웃 물은 순간(UTC). NULL=안 물음. 65초 안에 [계속]이 없으면 서버가 끝낸다 (DB-133) |
| `cooltime_snooze_until` | datetime(6) | 가능 |  | 이 순간(UTC) 전에는 다시 묻지 않는다([계속] = 지금 + 1시간). NULL=없음 (DB-133) |

#### `users`

- 기본 키 `user_id` · 유일 `tenant_id,email` · 인덱스 `account_type` / `reseller_id` / `tenant_id,is_active` / `email` / `tenant_id,is_parent,is_deleted`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `user_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `email` | varchar(100) | 불가 |  |  |
| `password_hash` | varchar(256) | 불가 |  |  |
| `user_name` | varchar(50) | 불가 |  |  |
| `role` | longtext | 불가 |  |  |
| `account_type` | varchar(20) | 불가 | 'tenant_user' | platform_admin/reseller_admin/tenant_admin/tenant_user |
| `is_parent` | tinyint(1) | 불가 | 0 | 1=부모계정 (랜딩 가입자, tenant당 1명) / 0=자식계정 (ERP 내 생성) |
| `reseller_id` | varchar(36) | 가능 |  |  |
| `platform_id` | varchar(36) | 가능 |  |  |
| `dept_id` | varchar(36) | 가능 |  |  |
| `phone` | varchar(20) | 가능 |  |  |
| `is_active` | tinyint(1) | 불가 |  |  |
| `failed_login_count` | int(11) | 불가 | 0 |  |
| `lockout_end` | datetime(6) | 가능 |  |  |
| `last_login_at` | datetime(6) | 가능 |  |  |
| `password_changed_at` | datetime(6) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 |  |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 |  |  |
| `updated_by` | varchar(36) | 가능 |  |  |
| `is_deleted` | tinyint(1) | 불가 | 0 |  |
| `deleted_at` | datetime(6) | 가능 |  |  |
| `emp_name` | varchar(50) | 가능 |  |  |
| `department` | varchar(50) | 가능 |  |  |
| `position` | varchar(50) | 가능 |  |  |
| `hire_date` | date | 가능 |  |  |
| `memo` | varchar(200) | 가능 |  |  |

#### `workflow_settings`

- 기본 키 `setting_id` · 유일 `tenant_id,setting_key`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `setting_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `setting_key` | varchar(60) | 불가 |  |  |
| `setting_value` | varchar(200) | 불가 |  |  |
| `value_type` | varchar(20) | 불가 |  |  |
| `is_active` | tinyint(1) | 불가 |  |  |

### 4-02 그룹웨어

#### `annual_leave_grants` — 연차 부여 이력 — 제안→수정→확정 3단과 근거를 남긴다. DB-97

- 기본 키 `grant_id` · 유일 `tenant_id,employee_id,grant_year,grant_type` · 인덱스 `tenant_id,employee_id,grant_year` / `tenant_id,status`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `grant_id` | varchar(36) | 불가 |  | PK |
| `tenant_id` | varchar(36) | 불가 |  | 테넌트(헌법 #2) |
| `employee_id` | varchar(36) | 불가 |  | 누구 연차인가 |
| `grant_year` | smallint(6) | 불가 |  | 귀속 연도 |
| `period_start` | date | 불가 |  | 이 연차가 쓰이는 기간 시작 |
| `period_end` | date | 불가 |  | 기간 끝 |
| `suggested_days` | decimal(5,1) | 불가 |  | ① 자동 계산이 제안한 일수 |
| `granted_days` | decimal(5,1) | 불가 |  | ② 사람이 확정한 일수 |
| `is_adjusted` | tinyint(1) | 불가 | 0 | 제안과 확정이 다른가 |
| `adjust_reason` | varchar(300) | 가능 |  | 왜 고쳤나 — 고쳤으면 반드시 남긴다 |
| `grant_type` | varchar(30) | 불가 | 'annual' | annual\|monthly\|adjust\|carryover |
| `service_years` | decimal(5,2) | 가능 |  | 계산 당시 근속 연수 |
| `calc_basis` | varchar(500) | 가능 |  | 어떤 기준값으로 계산했는지 |
| `status` | varchar(20) | 불가 | 'draft' | draft\|confirmed\|cancelled |
| `confirmed_by` | varchar(36) | 가능 |  | ③ 누가 확정했나 |
| `confirmed_at` | datetime(6) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `approval_doc_lines`

- 기본 키 `line_id` · 인덱스 `tenant_id,doc_type,seq_no`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `line_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `doc_type` | varchar(30) | 불가 |  |  |
| `seq_no` | int(11) | 불가 |  |  |
| `approver_id` | varchar(36) | 불가 |  |  |
| `approver_name` | varchar(50) | 불가 |  |  |
| `role_label` | varchar(30) | 가능 |  |  |
| `delegate_id` | varchar(36) | 가능 |  |  |
| `delegate_name` | varchar(50) | 가능 |  |  |
| `delegate_start` | date | 가능 |  |  |
| `delegate_end` | date | 가능 |  |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `approval_documents` — 결재 문서 — 결재 요청 건별 상태 관리

- 기본 키 `approval_id` · 유일 `tenant_id,doc_type,ref_id` · 인덱스 `tenant_id,status` / `tenant_id,requester_id,status`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `approval_id` | varchar(36) | 불가 |  | 결재문서 PK |
| `tenant_id` | varchar(36) | 불가 |  | 테넌트 ID |
| `doc_type` | varchar(30) | 불가 |  | 문서유형 |
| `ref_id` | varchar(36) | 불가 |  | 원본 문서 ID (quotations.quotation_id 등) |
| `ref_no` | varchar(30) | 가능 |  | 원본 문서번호 |
| `title` | varchar(200) | 불가 |  | 결재 제목 |
| `amount` | decimal(15,2) | 불가 | 0 | 금액 |
| `status` | varchar(20) | 불가 | 'pending' | 상태 (pending, approved, rejected, cancelled) |
| `current_seq` | int(11) | 불가 | 1 | 현재 결재 순서 |
| `total_lines` | int(11) | 불가 | 1 | 총 결재라인 수 |
| `requester_id` | varchar(36) | 불가 |  | 기안자 사원 ID |
| `requester_name` | varchar(50) | 불가 |  | 기안자 이름 |
| `requested_at` | datetime(6) | 불가 | current_timestamp(6) | 기안일시 |
| `completed_at` | datetime(6) | 가능 |  | 최종 결재완료/반려 일시 |
| `memo` | varchar(500) | 가능 |  | 기안 메모 |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_by` | varchar(36) | 가능 |  |  |

#### `approval_history` — 결재 이력 — INSERT ONLY, 수정/삭제 절대 금지

- 기본 키 `history_id` · 인덱스 `tenant_id,approval_id` / `tenant_id,approver_id,action`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `history_id` | varchar(36) | 불가 |  | 이력 PK |
| `tenant_id` | varchar(36) | 불가 |  | 테넌트 ID |
| `approval_id` | varchar(36) | 불가 |  | 결재문서 FK |
| `seq_no` | int(11) | 불가 |  | 결재 순서 |
| `approver_id` | varchar(36) | 불가 |  | 실제 결재자 사원 ID (위임결재 시 위임자) |
| `approver_name` | varchar(50) | 불가 |  | 실제 결재자 이름 |
| `is_delegated` | tinyint(1) | 불가 | 0 | 위임결재 여부 |
| `original_approver_id` | varchar(36) | 가능 |  | 원래 결재자 (위임 시) |
| `action` | varchar(20) | 불가 |  | 결재 액션 (approved, rejected) |
| `comment` | varchar(500) | 가능 |  | 결재 의견 |
| `acted_at` | datetime(6) | 불가 | current_timestamp(6) | 결재일시 |

#### `approval_line_steps`

- 기본 키 `step_id` · 인덱스 `tenant_id,approval_line_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `step_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `approval_line_id` | varchar(36) | 불가 |  |  |
| `step_order` | int(11) | 불가 |  | 결재 단계 순서 |
| `position_id` | varchar(36) | 가능 |  | 직책 ID |
| `employee_id` | varchar(36) | 가능 |  | 사원 ID |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `approval_lines`

- 기본 키 `approval_line_id` · 인덱스 `tenant_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `approval_line_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `name` | varchar(100) | 불가 |  | 결재라인 이름 |
| `description` | varchar(200) | 가능 |  | 설명 |
| `sort_order` | int(11) | 불가 | 0 | 정렬순서 |
| `is_active` | tinyint(1) | 불가 | 1 | 사용여부 |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `approval_settings` — 결재 설정 — 문서유형별 결재 ON/OFF 및 기준금액

- 기본 키 `setting_id` · 유일 `tenant_id,doc_type`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `setting_id` | varchar(36) | 불가 |  | 설정 PK |
| `tenant_id` | varchar(36) | 불가 |  | 테넌트 ID |
| `doc_type` | varchar(30) | 불가 |  | 문서유형 (quotation, sales_order, delivery, purchase_order, receipt, sales_return, purchase_return, expense, leave, overtime) |
| `is_enabled` | tinyint(1) | 불가 | 0 | 결재 사용 여부 (0=OFF, 1=ON) |
| `threshold_amount` | decimal(15,2) | 불가 | 0 | 기준금액 (이 금액 이상이면 결재 필요, 0=항상) |
| `auto_approve_below` | tinyint(1) | 불가 | 0 | 기준금액 미만 자동승인 여부 |
| `max_lines` | int(11) | 불가 | 3 | 최대 결재라인 수 |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_by` | varchar(36) | 가능 |  |  |

#### `attendance`

- 기본 키 `attendance_id` · 유일 `tenant_id,employee_id,work_date` · 인덱스 `tenant_id,employee_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `attendance_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `employee_id` | varchar(36) | 불가 |  |  |
| `work_date` | date | 불가 |  |  |
| `check_in` | datetime(6) | 가능 |  |  |
| `check_out` | datetime(6) | 가능 |  |  |
| `work_hours` | decimal(4,1) | 가능 |  | ?ٹ??ð? |
| `status` | varchar(20) | 불가 | 'normal' | normal/late/early_leave/absent/leave |
| `memo` | varchar(200) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `check_out_source` | varchar(20) | 가능 |  | 퇴근 기록 출처. NULL=사람 · cooltime=자동 로그아웃(정시 퇴근) · cooltime_blank=자동 로그아웃·퇴근 빈칸 · edited=인사담당 고침 (DB-134) |

#### `attendance_closing` — 근태 월마감(회계 월마감과 다르다)

- 기본 키 `closing_id` · 유일 `tenant_id,close_month`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `closing_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `close_month` | char(6) | 불가 |  | 마감하는 달 yyyyMM |
| `status` | varchar(20) | 불가 | 'pending' | pending/closed/rejected |
| `requested_by` | varchar(36) | 불가 |  | 올린 사원 |
| `requested_at` | datetime(6) | 불가 |  |  |
| `decided_by` | varchar(36) | 가능 |  | 마감 또는 반려한 사원 |
| `decided_at` | datetime(6) | 가능 |  |  |
| `reject_reason` | varchar(500) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `chat_file_settings` — 메신저 파일 한도 — 파일이 ERP를 넘어뜨리지 못하게. 업무 데이터는 무관

- 기본 키 `tenant_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `tenant_id` | varchar(36) | 불가 |  |  |
| `max_file_mb` | int(11) | 불가 | 20 | 파일 한 개 (사장님 확정 20MB) |
| `max_room_mb` | int(11) | 불가 | 500 | 방 하나 누적 |
| `max_tenant_mb` | int(11) | 불가 | 5120 | 회사 전체 누적 (5GB) |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `chat_files` — 메신저 파일 — 실제 파일은 디스크, 여기엔 경로만

- 기본 키 `file_id` · 인덱스 `tenant_id,room_id` / `message_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `file_id` | varchar(36) | 불가 |  | PK. 저장 파일명도 이것 — 원래 이름 쓰면 경로 조작 |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `room_id` | varchar(36) | 불가 |  |  |
| `message_id` | varchar(36) | 불가 |  |  |
| `original_name` | varchar(255) | 불가 |  | 보여주기용만 |
| `stored_path` | varchar(500) | 불가 |  | chat-files/{tenant_id}/{yyyyMM}/{file_id}.{ext} |
| `content_type` | varchar(100) | 불가 | 'application/octet-stream' |  |
| `file_size` | bigint(20) | 불가 |  | 20MB 한도 |
| `uploaded_by` | varchar(36) | 불가 |  |  |
| `uploaded_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `chat_messages` — 메신저 메시지 — 문서는 참조만, 삭제는 숨김만

- 기본 키 `message_id` · 인덱스 `tenant_id,room_id,sent_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `message_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `room_id` | varchar(36) | 불가 |  |  |
| `sender_id` | varchar(36) | 불가 |  | 보낸 사원. 결재 안내도 결재한 사람 ID |
| `msg_kind` | varchar(10) | 불가 | 'text' | 딱지 — text(메시지)·approval(결재)·file(파일) |
| `body` | varchar(2000) | 불가 |  |  |
| `ref_type` | varchar(20) | 가능 |  | approval·leave·expense·payroll·contract·report |
| `ref_id` | varchar(36) | 가능 |  | 원본 문서 ID — 누르면 그 화면으로 |
| `ref_title` | varchar(200) | 가능 |  | 미리보기용 제목만. 내용 아님 |
| `sent_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `deleted_at` | datetime(6) | 가능 |  | 숨김만. 원문은 남는다 |

#### `chat_room_members` — 메신저 방 참여자 — last_read_at 하나로 읽음 판정

- 기본 키 `member_id` · 유일 `room_id,employee_id` · 인덱스 `tenant_id,employee_id,left_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `member_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `room_id` | varchar(36) | 불가 |  |  |
| `employee_id` | varchar(36) | 불가 |  | 사원 ID (user_id 아님 — 알림·결재와 같은 축) |
| `last_read_at` | datetime(6) | 가능 |  | 읽음의 유일한 근거 |
| `joined_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `left_at` | datetime(6) | 가능 |  | NULL=참여중. 나가도 줄을 지우지 않는다 |

#### `chat_rooms` — 사내 메신저 방 — 1:1·부서·단체 3종

- 기본 키 `room_id` · 유일 `tenant_id,direct_key` · 인덱스 `tenant_id,room_type`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `room_id` | varchar(36) | 불가 |  | 방 PK |
| `tenant_id` | varchar(36) | 불가 |  | 테넌트 (헌법 #2) |
| `room_type` | varchar(10) | 불가 |  | direct(1:1) · dept(부서) · group(단체) |
| `room_name` | varchar(100) | 가능 |  | 단체방만. 1:1 은 NULL |
| `dept_id` | varchar(36) | 가능 |  | 부서방만. 부서 0건이어도 정상(고객사가 설정할 일) |
| `direct_key` | varchar(80) | 가능 |  | 1:1 중복 방지 — 사원ID 2개 정렬 결합 |
| `created_by` | varchar(36) | 불가 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `departments`

- 기본 키 `dept_id` · 인덱스 `tenant_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `dept_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `parent_dept_id` | varchar(36) | 가능 |  |  |
| `dept_name` | varchar(50) | 불가 |  |  |
| `dept_code` | varchar(20) | 가능 |  |  |
| `sort_order` | smallint(6) | 불가 |  |  |
| `is_active` | tinyint(1) | 불가 |  |  |
| `created_at` | datetime(6) | 불가 |  |  |
| `updated_at` | datetime(6) | 불가 |  |  |

#### `employee_leave_of_absence` — 휴직 — 기간이 있는 부재. 휴가와 다르다. DB-98

- 기본 키 `absence_id` · 인덱스 `tenant_id,employee_id,start_date` / `tenant_id,status` / `tenant_id,status,start_date,end_date`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `absence_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `employee_id` | varchar(36) | 불가 |  |  |
| `absence_type` | varchar(30) | 불가 | 'other' | 휴직 종류. 화면에서 고르지 않는다(사장님: 사유를 글로 받는다) — 기본 other. DB-102 |
| `absence_label` | varchar(60) | 가능 |  | 회사가 부르는 이름 |
| `start_date` | date | 불가 |  |  |
| `end_date` | date | 불가 |  |  |
| `actual_return_date` | date | 가능 |  | 실제 복직일 — 예정과 다를 수 있어 따로 남긴다 |
| `status` | varchar(20) | 불가 | 'draft' | draft/pending/approved/active/returned/rejected/cancelled |
| `reason` | varchar(500) | 가능 |  |  |
| `exceeds_standard` | tinyint(1) | 불가 | 0 | 1=회사·법정 기준을 넘김 |
| `exceed_reason` | varchar(300) | 가능 |  | 넘겼는데 왜 승인했나 |
| `calc_basis` | varchar(500) | 가능 |  | 판정 근거를 글로 남긴다 |
| `pay_type` | varchar(20) | 불가 | 'unpaid' | unpaid/paid/partial (표기용. 정본은 pay_amount) |
| `pay_amount` | decimal(15,2) | 불가 | 0 | 휴직 중 지급 금액. 사람이 직접 넣는다. 0=무급. DB-99 |
| `pay_note` | varchar(200) | 가능 |  | 급여 메모. DB-99 |
| `approval_id` | varchar(36) | 가능 |  |  |
| `approved_by` | varchar(36) | 가능 |  |  |
| `approved_at` | datetime(6) | 가능 |  |  |
| `reject_reason` | varchar(500) | 가능 |  | 폭 500 — 단계3 P0-2(ERROR 1406) 재발 방지 |
| `created_by` | varchar(36) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `employees`

- 기본 키 `employee_id` · 유일 `tenant_id,emp_no` / `tenant_id,user_id` · 인덱스 `tenant_id,is_resigned` / `tenant_id,department` / `tenant_id,work_status`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `employee_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `user_id` | varchar(36) | 가능 |  |  |
| `login_id` | varchar(100) | 가능 |  | 사원계정 — users.email 사본 · 계정 없으면 NULL · DB-137 |
| `emp_no` | varchar(20) | 불가 |  |  |
| `emp_name` | varchar(50) | 불가 |  |  |
| `dept_id` | varchar(36) | 가능 |  |  |
| `position` | varchar(30) | 가능 |  |  |
| `job_title` | varchar(30) | 가능 |  |  |
| `emp_type` | longtext | 불가 |  |  |
| `weekly_hours` | decimal(4,1) | 가능 |  | 주당 소정근로시간(약정). NULL=미정 — 반자동 원칙상 임의로 채우지 않는다. DB-94 |
| `join_date` | datetime(6) | 불가 |  |  |
| `resign_date` | datetime(6) | 가능 |  |  |
| `birth_date` | varchar(200) | 가능 |  |  |
| `id_no_hash` | varchar(256) | 가능 |  |  |
| `phone` | varchar(20) | 가능 |  |  |
| `email` | varchar(100) | 가능 |  |  |
| `bank_name` | varchar(30) | 가능 |  |  |
| `bank_account` | varchar(200) | 가능 |  |  |
| `base_salary` | varchar(200) | 가능 |  |  |
| `is_active` | tinyint(1) | 불가 |  |  |
| `work_status` | varchar(20) | 불가 | 'active' | active=재직 · absence=휴직 · leave=연차. DB-99 |
| `created_at` | datetime(6) | 불가 |  |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 |  |  |
| `updated_by` | varchar(36) | 가능 |  |  |
| `role` | varchar(30) | 불가 | 'sales_user' | ???? ???? Role |
| `annual_leave_total` | decimal(5,1) | 불가 | 0 | ???? ?ο? ???ϼ? |
| `annual_leave_used` | decimal(5,1) | 불가 | 0 | ???? ???? ?ϼ? |
| `address` | varchar(120) | 가능 |  | ?? (SW_ADDR) |
| `zip_code` | varchar(10) | 가능 |  | ???? (SW_POSTNO) |
| `birth_calendar` | tinyint(4) | 가능 | 1 | 1=??, 2=?? |
| `birth_lunar_converted` | tinyint(4) | 가능 | 0 | ?? ?? |
| `home_phone` | varchar(20) | 가능 |  | ??? (SW_TEL) |
| `emergency_contact` | varchar(30) | 가능 |  | ????? (SW_TELem) |
| `memo` | text | 가능 |  | ?? (SW_REM) |
| `resident_no_encrypted` | varbinary(255) | 가능 |  | ???? AES-256 (SW_JUMIN, ???? ?127??164 + 4????) |
| `salary_encrypted` | varbinary(255) | 가능 |  | ?? AES-256 (SW_PAY, ????? ?48 + ??????? ?29) |
| `salary_type` | tinyint(4) | 가능 |  | ?? ?? (SW_PAYgu) |
| `salary_category` | tinyint(4) | 가능 |  | ?? ?? (SW_PAYeuy) |
| `salary_extra_encrypted` | varbinary(500) | 가능 |  | ?? ?? AES-256 (SW_PAYoth) |
| `department` | varchar(50) | 가능 |  | ?? (SW_BU) |
| `marriage_status` | varchar(2) | 가능 |  | ?? ?? (SW_MARRY) |
| `business_type` | varchar(50) | 가능 |  | ?? ?? (SW_WORK) |
| `is_resigned` | tinyint(4) | 가능 | 0 | ?? ?? (SW_OUT) |
| `resign_reason` | varchar(80) | 가능 |  | ?? ?? (SW_OUTREM) |
| `nationality` | varchar(30) | 가능 |  | ?? (SW_NATION) |
| `legacy_bal1` | varchar(150) | 가능 |  |  |
| `legacy_bal2` | varchar(150) | 가능 |  |  |
| `legacy_bal3` | varchar(150) | 가능 |  |  |
| `legacy_bal4` | varchar(150) | 가능 |  |  |
| `legacy_bal5` | varchar(150) | 가능 |  |  |
| `legacy_bal6` | varchar(150) | 가능 |  |  |
| `legacy_bal7` | varchar(150) | 가능 |  |  |
| `legacy_bal8` | varchar(150) | 가능 |  |  |
| `legacy_bal9` | varchar(150) | 가능 |  |  |
| `legacy_bal10` | varchar(150) | 가능 |  |  |
| `salary_country` | tinyint(4) | 가능 |  | ?? ?? ?? (SW_PAYkuk) |

#### `esign_records` — 전자서명 이력 — 5년 보관 의무, hard-delete 금지

- 기본 키 `esign_id` · 인덱스 `tenant_id,document_type,document_id` / `user_id,signed_at` / `tenant_id,provider`
- 외래 키 `user_id` → `users(user_id)`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `esign_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `user_id` | varchar(36) | 불가 |  | 서명한 본인 |
| `document_type` | varchar(30) | 불가 |  | labor_contract / approval / resignation / leave ... |
| `document_id` | varchar(36) | 불가 |  | 원본 문서 ID |
| `document_title` | varchar(200) | 가능 |  | 문서명 (감사 추적용) |
| `document_hash` | varchar(64) | 불가 |  | PDF SHA-256 (위변조 방지) |
| `provider` | varchar(20) | 불가 |  | kakao/toss/finance/pass/manual_upload/handwritten/admin_verified |
| `provider_tx_id` | varchar(100) | 가능 |  | 외부 인증 거래 ID (간편인증 4종) |
| `signer_name` | varchar(100) | 불가 |  |  |
| `signer_phone_enc` | varchar(500) | 가능 |  | 암호화된 휴대폰 번호 |
| `signer_birth_enc` | varchar(500) | 가능 |  | 암호화된 생년월일 |
| `signed_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `ip_address` | varchar(50) | 가능 |  |  |
| `user_agent` | varchar(500) | 가능 |  |  |
| `device_id` | varchar(36) | 가능 |  |  |
| `signature_blob` | longblob | 가능 |  | 손글씨 PNG or 수동 업로드 원본 |
| `raw_response` | longtext | 가능 |  | 인증사 원본 응답 JSON |
| `is_void` | tinyint(1) | 불가 | 0 | 무효화 여부 (hard-delete 금지) |
| `void_reason` | varchar(500) | 가능 |  |  |
| `voided_at` | datetime(6) | 가능 |  |  |
| `voided_by` | varchar(36) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `hr_reports`

- 기본 키 `report_id` · 유일 `tenant_id,source_type,source_id` · 인덱스 `tenant_id,employee_id,report_type,period_start` / `tenant_id,report_type,period_start` / `tenant_id,status`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `report_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `employee_id` | varchar(36) | 불가 |  | 사원 기준(설계서 §3-5 축 확정) — 계정 없어도 작성 가능 |
| `report_type` | varchar(20) | 불가 |  | daily/weekly/monthly/incident |
| `period_start` | date | 불가 |  |  |
| `period_end` | date | 불가 |  |  |
| `title` | varchar(200) | 불가 |  |  |
| `content` | text | 불가 |  | text — varchar 로는 월간보고서·경위서가 잘린다 |
| `cause` | text | 가능 |  | 경위서 전용 — 원인 |
| `action_plan` | text | 가능 |  | 경위서 전용 — 재발방지 대책 |
| `status` | varchar(20) | 불가 | 'draft' | draft/pending/approved/rejected |
| `submitted_at` | datetime(6) | 가능 |  |  |
| `approved_by` | varchar(36) | 가능 |  |  |
| `approved_at` | datetime(6) | 가능 |  |  |
| `reject_reason` | varchar(200) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `source_type` | varchar(30) | 가능 |  | 이관 식별 - migration (DB-119, 20260909작22) |
| `source_id` | varchar(80) | 가능 |  | 이관 원본 식별자 - docme-{ME_DATE}-{sha8(TRIM(ME_SAWON))} (DB-119) |
| `migrated_source_hash` | char(64) | 가능 |  | WS-11 축 2: 본문 SHA256 (DB-119) |

#### `labor_contracts` — 전자근로계약서

- 기본 키 `contract_id` · 인덱스 `tenant_id,employee_id` / `tenant_id,status`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `contract_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `employee_id` | varchar(36) | 불가 |  |  |
| `employee_name` | varchar(100) | 불가 |  |  |
| `contract_type` | varchar(20) | 불가 | 'regular' | regular/contract/part_time/daily |
| `start_date` | date | 불가 |  |  |
| `end_date` | date | 가능 |  | 정규직은 NULL |
| `work_place` | varchar(200) | 가능 |  |  |
| `job_description` | varchar(500) | 가능 |  |  |
| `working_hours` | varchar(100) | 가능 |  | 예: 09:00~18:00 주5일 |
| `salary_amount` | decimal(15,2) | 가능 |  |  |
| `salary_type` | varchar(20) | 가능 |  | monthly/hourly/daily/annual |
| `pay_day` | varchar(20) | 가능 |  | 급여일 |
| `social_insurance` | varchar(100) | 가능 |  | 4대보험 적용 여부 |
| `annual_leave` | varchar(100) | 가능 |  |  |
| `extra_terms` | text | 가능 |  | 특약 사항 |
| `status` | varchar(20) | 불가 | 'draft' | draft/sent/signed/voided |
| `sent_at` | datetime(6) | 가능 |  |  |
| `signed_at` | datetime(6) | 가능 |  |  |
| `esign_id` | varchar(36) | 가능 |  | esign_records FK |
| `pdf_blob` | longblob | 가능 |  | 서명 완료 PDF |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `created_by` | varchar(36) | 불가 |  |  |

#### `labor_policy_settings` — 노무 기준값 — 법이 바뀌면 값만 갈아끼운다. DB-96

- 기본 키 `policy_id` · 유일 `tenant_id,policy_key,effective_from` · 인덱스 `tenant_id,policy_key,effective_from,effective_to`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `policy_id` | varchar(36) | 불가 |  | PK |
| `tenant_id` | varchar(36) | 불가 |  | 테넌트(헌법 #2 — JWT 클레임에서만 온다) |
| `policy_key` | varchar(60) | 불가 |  | 기준값 열쇠. 예: annual_leave_base_days |
| `policy_value` | decimal(12,4) | 불가 |  | 값. 일수·시간·비율 모두 숫자 하나로 담는다 |
| `value_unit` | varchar(20) | 불가 | 'day' | 단위: day\|hour\|rate\|count |
| `effective_from` | date | 불가 |  | 적용 시작일. 과거분은 옛 값으로 계산한다 |
| `effective_to` | date | 가능 |  | 적용 종료일. NULL=현재 유효 |
| `label` | varchar(100) | 불가 |  | 사람이 읽는 이름 |
| `description` | varchar(300) | 가능 |  | 무엇을 뜻하는 값인지 |
| `is_statutory` | tinyint(1) | 불가 | 1 | 1=법정 기준(줄이면 위법) 0=회사 규정 |
| `updated_by` | varchar(36) | 가능 |  |  |
| `updated_reason` | varchar(200) | 가능 |  | 왜 고쳤나 — 반자동은 수정 이력이 필수 |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `leave_requests`

- 기본 키 `request_id` · 인덱스 `tenant_id,employee_id` / `tenant_id,status`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `request_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `employee_id` | varchar(36) | 불가 |  |  |
| `leave_type` | varchar(20) | 불가 | 'annual' | ????/????/????/???? |
| `leave_days` | decimal(3,1) | 불가 | 1 | ?????ϼ?(????=0.5) |
| `start_date` | date | 불가 |  |  |
| `end_date` | date | 불가 |  |  |
| `reason` | varchar(200) | 가능 |  |  |
| `status` | varchar(20) | 불가 | 'pending' | pending/approved/rejected |
| `approved_by` | varchar(36) | 가능 |  | ?????? employee_id |
| `approved_at` | datetime(6) | 가능 |  |  |
| `reject_reason` | varchar(200) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `overtime`

- 기본 키 `overtime_id` · 인덱스 `tenant_id,employee_id` / `tenant_id,work_date`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `overtime_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `employee_id` | varchar(36) | 불가 |  |  |
| `work_date` | date | 불가 |  |  |
| `start_time` | time | 불가 |  |  |
| `end_time` | time | 불가 |  |  |
| `hours` | decimal(4,1) | 불가 |  |  |
| `overtime_type` | varchar(20) | 불가 | 'weekday' |  |
| `reason` | varchar(200) | 가능 |  |  |
| `status` | varchar(20) | 불가 | 'pending' |  |
| `approved_by` | varchar(36) | 가능 |  |  |
| `approved_at` | datetime(6) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `payroll_slips` — 급여 명세 — 금액을 사람이 직접 넣는다. DB-100

- 기본 키 `slip_id` · 유일 `tenant_id,employee_id,pay_year,pay_month` · 인덱스 `tenant_id,pay_year,pay_month` / `tenant_id,status`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `slip_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `employee_id` | varchar(36) | 불가 |  |  |
| `pay_year` | int(11) | 불가 |  | 귀속 연도 |
| `pay_month` | int(11) | 불가 |  | 귀속 월(1~12) |
| `pay_date` | date | 가능 |  | 실제 지급일. 귀속월과 다를 수 있다 |
| `total_payment` | decimal(15,2) | 불가 | 0 | 총지급액 |
| `total_deduct` | decimal(15,2) | 불가 | 0 | 총공제액 |
| `net_payment` | decimal(15,2) | 불가 | 0 | 실지급액 |
| `status` | varchar(20) | 불가 | 'draft' | draft/confirmed/paid/cancelled |
| `confirmed_by` | varchar(36) | 가능 |  |  |
| `confirmed_at` | datetime(6) | 가능 |  |  |
| `absence_id` | varchar(36) | 가능 |  | 이 달에 휴직이 있으면 그 건(DB-98 연동) |
| `memo` | varchar(500) | 가능 |  |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `positions` — 직급 마스터 — 회사별 어드민이 추가/삭제

- 기본 키 `position_id` · 유일 `tenant_id,code` · 인덱스 `tenant_id,is_active,sort_order`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `position_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `code` | varchar(40) | 불가 |  | 코드 (예: CEO, MANAGER) — 영문 대문자 |
| `name` | varchar(60) | 불가 |  | 표시명 (예: 대표이사, 팀장) |
| `sort_order` | int(11) | 불가 | 0 | 정렬 (높을수록 상위직급) |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `created_by` | varchar(60) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_by` | varchar(60) | 가능 |  |  |

#### `resignation_letters` — 전자 퇴직서(사직서) — 직원이 올리는 문서. 관리자 퇴사처리(employees)와 다른 자리다. DB-106

- 기본 키 `resignation_id` · 인덱스 `tenant_id,employee_id` / `tenant_id,status` / `approval_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `resignation_id` | varchar(36) | 불가 |  | 사직서 ID |
| `tenant_id` | varchar(36) | 불가 |  | 테넌트 (JWT 클레임에서만 — 헌법 #2) |
| `employee_id` | varchar(36) | 불가 |  | 사직하는 사원 |
| `employee_name` | varchar(100) | 불가 |  | 작성 시점 이름 (사원명이 바뀌어도 문서는 그대로여야 한다) |
| `dept_name` | varchar(100) | 가능 |  | 작성 시점 부서 (같은 이유로 문자열로 넣는다) |
| `position_name` | varchar(50) | 가능 |  | 작성 시점 직급 |
| `resign_type` | varchar(20) | 불가 | 'voluntary' | 자발(voluntary) · 권고사직(recommended) · 계약만료(expired) · 정년(retirement) |
| `desired_date` | date | 불가 |  | 희망 퇴사일 (직원이 적는 날) |
| `actual_date` | date | 가능 |  | 실제 퇴사일 (회사가 수리하며 정한 날 — 다를 수 있다) |
| `reason` | varchar(500) | 가능 |  | 사직 사유 |
| `handover_to` | varchar(100) | 가능 |  | 인수인계 받을 사람 |
| `handover_note` | text | 가능 |  | 인수인계 내용 |
| `return_items` | varchar(500) | 가능 |  | 반납물 (사원증·노트북·차량 등) |
| `status` | varchar(20) | 불가 | 'draft' | draft · pending · approved · rejected · completed · withdrawn |
| `approval_id` | varchar(36) | 가능 |  | approval_documents.approval_id — 결재는 그쪽이 돈다 |
| `submitted_at` | datetime(6) | 가능 |  | 제출(상신) 시각 |
| `approved_at` | datetime(6) | 가능 |  | 수리 시각 |
| `reject_reason` | varchar(500) | 가능 |  | 반려 사유 |
| `signed_at` | datetime(6) | 가능 |  | 직원이 서명한 시각 |
| `signature_data` | longtext | 가능 |  | 서명 이미지 (data URI) |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_by` | varchar(36) | 가능 |  |  |

### 4-03 업체관리

#### `item_special_prices`

- 기본 키 `price_id` · 유일 `tenant_id,item_id,partner_id` · 인덱스 `tenant_id` / `tenant_id,item_id` / `tenant_id,partner_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `price_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `item_id` | varchar(36) | 불가 |  |  |
| `partner_id` | varchar(36) | 불가 |  |  |
| `price_type` | varchar(20) | 불가 | 'fixed' |  |
| `unit_price` | decimal(15,2) | 불가 |  |  |
| `discount_rate` | decimal(5,2) | 가능 |  | 할인율(%) — price_type=discount 일 때만, 고정모드는 NULL (17차 P0-1) |
| `start_date` | date | 가능 |  |  |
| `end_date` | date | 가능 |  |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `partner_contacts` — POTHER.DOCNM 명함/연락처 (WS-11 축 5)

- 기본 키 `contact_id` · 유일 `tenant_id,migrated_source_hash` · 인덱스 `tenant_id,partner_id` / `tenant_id,contact_name`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `contact_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `partner_id` | varchar(36) | 가능 |  | 연결된 업체(있을 때만) |
| `contact_name` | varchar(100) | 불가 |  |  |
| `company_name` | varchar(200) | 가능 |  |  |
| `tel` | varchar(30) | 가능 |  | 대표 전화 (마스킹 X, 영업용) |
| `hp_encrypted` | varbinary(255) | 가능 |  | 개인전화 AES-256 (헌법 #5) |
| `email_encrypted` | varbinary(255) | 가능 |  | 이메일 AES-256 (헌법 #5) |
| `address` | varchar(300) | 가능 |  |  |
| `memo` | varchar(500) | 가능 |  |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `migrated_source_hash` | char(64) | 가능 |  | WS-11 축 2: SHA256 멱등 키 |

#### `partner_legacy_balances` — 거래처 이전 프로그램 이월잔액 — 이관만 INSERT (DB-123)

- 기본 키 `balance_id` · 유일 `tenant_id,source_id` / `tenant_id,partner_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `balance_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `partner_id` | varchar(36) | 불가 |  | 히트판 거래처 · FK 없음 |
| `legacy_buy_code` | bigint(20) | 가능 |  | 레거시 거래처 코드 S_BUY — 표시·추적용 |
| `base_date` | date | 불가 |  | 기준일 (설계 §14) |
| `balance_amount` | decimal(15,2) | 불가 | 0 | + 미수 / - 미지급 (F3) |
| `source_type` | varchar(20) | 불가 | 'migration' |  |
| `source_id` | varchar(80) | 불가 |  | 멱등 키 (DB-123) |
| `migrated_source_hash` | char(64) | 가능 |  | SHA256 (DB-123) |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `partner_special_prices`

- 기본 키 `id` · 유일 `partner_id,item_id` · 인덱스 `employee_id` / `partner_id` / `item_id` / `tenant_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `partner_id` | varchar(36) | 불가 |  |  |
| `item_id` | varchar(36) | 불가 |  |  |
| `spec` | varchar(100) | 가능 |  | ?԰? |
| `unit` | varchar(20) | 가능 |  | ???? |
| `special_price` | decimal(15,2) | 불가 |  | ??ǰ ?????ܰ? |
| `std_price` | decimal(15,2) | 가능 |  | ǥ???ǸŴܰ? |
| `vs_ratio` | decimal(6,2) | 가능 |  | ????% |
| `last_supply_date` | date | 가능 |  | ??????ǰ?? |
| `employee_id` | varchar(36) | 가능 |  | ???????? |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_by` | varchar(36) | 가능 |  |  |
| `price_type` | varchar(20) | 불가 | 'fixed' |  |
| `unit_price` | decimal(15,2) | 가능 |  |  |
| `discount_rate` | decimal(5,2) | 가능 |  | 할인율(%) — price_type=discount 일 때만, 고정모드는 NULL (19차 업체특별단가 할인율 봉합) |
| `start_date` | date | 가능 |  |  |
| `end_date` | date | 가능 |  |  |

#### `partners`

- 기본 키 `partner_id` · 유일 `tenant_id,partner_code` / `tenant_id,migrated_source_hash` · 인덱스 `tenant_id,partner_name` / `tenant_id,is_active` / `tenant_id,price_grade` / `tenant_id,sales_employee`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `partner_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `partner_code` | varchar(20) | 불가 |  |  |
| `partner_name` | varchar(100) | 불가 |  |  |
| `partner_type` | longtext | 불가 |  |  |
| `biz_no` | varchar(12) | 가능 |  |  |
| `ceo_name` | varchar(50) | 가능 |  |  |
| `biz_type` | varchar(50) | 가능 |  |  |
| `biz_item` | varchar(50) | 가능 |  |  |
| `tel` | varchar(20) | 가능 |  |  |
| `fax` | varchar(20) | 가능 |  |  |
| `email` | varchar(100) | 가능 |  |  |
| `address` | varchar(200) | 가능 |  |  |
| `address_detail` | varchar(200) | 가능 |  |  |
| `latitude` | decimal(10,7) | 가능 |  | DB-105 kakao map/navi latitude |
| `longitude` | decimal(10,7) | 가능 |  | DB-105 kakao map/navi longitude |
| `credit_limit` | decimal(15,2) | 가능 |  |  |
| `payment_terms` | tinyint(3) unsigned | 가능 |  |  |
| `bank_name` | varchar(30) | 가능 |  |  |
| `bank_account` | varchar(200) | 가능 |  |  |
| `account_holder` | varchar(30) | 가능 |  |  |
| `is_active` | tinyint(1) | 불가 |  |  |
| `memo` | varchar(500) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 |  |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 |  |  |
| `updated_by` | varchar(36) | 가능 |  |  |
| `is_deleted` | tinyint(1) | 불가 | 0 |  |
| `deleted_at` | datetime(6) | 가능 |  |  |
| `zip_code` | varchar(10) | 가능 |  |  |
| `manager_name` | varchar(50) | 가능 |  |  |
| `manager_tel` | varchar(20) | 가능 |  |  |
| `price_grade` | char(1) | 불가 | 'A' |  |
| `tax_type` | varchar(20) | 불가 | 'taxable' |  |
| `row_version` | int(11) | 불가 | 0 |  |
| `card_commission_rate` | decimal(5,2) | 가능 | 0 | ?? ???? (buy_cardyul) |
| `classification_code` | varchar(30) | 가능 |  | ?? ?? (buy_ccode) |
| `manager_department` | varchar(30) | 가능 |  | ?? ?? (buy_damdangbu) |
| `price_grade_code` | varchar(10) | 가능 |  | ???? ?? (buy_DOSCODE) |
| `legacy_extra` | varchar(30) | 가능 |  | ??? ?? (buy_fil) |
| `discount_rate` | decimal(5,2) | 가능 | 0 | ??? (buy_halyul) |
| `keyman_birth` | varchar(10) | 가능 |  | ?? ?? (buy_keybirth) |
| `keyman_name` | varchar(50) | 가능 |  | ?? ?? (buy_keyname) |
| `keyman_phone` | varchar(20) | 가능 |  | ?? ??? (buy_keytel) |
| `margin_rate` | decimal(5,2) | 가능 | 0 | ??? (buy_mayul) |
| `sales_employee` | varchar(30) | 가능 |  | ?? ???? (buy_sawon) |
| `trade_start_date` | date | 가능 |  | ?? ??? (buy_startdt) |
| `business_registration_date` | date | 가능 |  | ?????? (buy_taxdt) |
| `tel_secondary` | varchar(20) | 가능 |  | ?? 2? (buy_tel1) |
| `tax_classification` | varchar(10) | 가능 |  | ?? ?? (buy_taxgubun) |
| `ceo_resident_no_encrypted` | varbinary(255) | 가능 |  | ?? ???? AES-256 (buy_topjumin) |
| `migrated_source_hash` | char(64) | 가능 |  | WS-11 축 2: SHA256 멱등 키 |

### 4-04 상품관리

#### `bom_cost_cache`

- 기본 키 `cache_id` · 유일 `tenant_id,product_item_id` · 인덱스 `tenant_id,is_dirty`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `cache_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `product_item_id` | varchar(36) | 불가 |  |  |
| `calculated_cost` | decimal(15,2) | 불가 | 0 |  |
| `material_count` | int(11) | 불가 | 0 |  |
| `is_dirty` | tinyint(1) | 불가 | 0 |  |
| `last_calculated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `bom_headers`

- 기본 키 `bom_id` · 유일 `tenant_id,source_id` · 인덱스 `tenant_id` / `tenant_id,product_item_id` / `tenant_id,is_active`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `bom_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `product_item_id` | varchar(36) | 불가 |  |  |
| `bom_name` | varchar(100) | 불가 |  |  |
| `bom_version` | int(11) | 불가 | 1 |  |
| `is_default` | tinyint(1) | 불가 | 1 |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `memo` | text | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `source_id` | varchar(80) | 가능 |  | #82 봉합 |

#### `bom_items`

- 기본 키 `bom_item_id` · 유일 `tenant_id,source_id` · 인덱스 `bom_id` / `tenant_id` / `tenant_id,material_item_id`
- 외래 키 `bom_id` → `bom_headers(bom_id)` · ON DELETE CASCADE

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `bom_item_id` | varchar(36) | 불가 |  |  |
| `bom_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `seq_no` | int(11) | 불가 | 1 |  |
| `material_item_id` | varchar(36) | 불가 |  |  |
| `qty` | decimal(10,2) | 불가 | 1 |  |
| `unit` | varchar(20) | 불가 | 'EA' |  |
| `loss_rate` | decimal(5,2) | 불가 | 0 |  |
| `memo` | varchar(200) | 가능 |  |  |
| `source_id` | varchar(80) | 가능 |  | #82 봉합 |

#### `item_groups`

- 기본 키 `group_id` · 유일 `tenant_id,group_name` · 인덱스 `tenant_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `group_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `group_name` | varchar(50) | 불가 |  |  |
| `sort_order` | int(11) | 불가 | 0 |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `item_specs` — 상품 규격 1:N (그리드 콤보박스 옵션)

- 기본 키 `spec_id` · 유일 `tenant_id,item_id,spec_value` · 인덱스 `tenant_id,item_id,is_active,display_order`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `spec_id` | char(36) | 불가 |  | UUID |
| `tenant_id` | char(36) | 불가 |  |  |
| `item_id` | char(36) | 불가 |  |  |
| `spec_value` | varchar(100) | 불가 |  | 예: 100×200×3mm, 1.0T, M8×30 |
| `display_order` | int(11) | 불가 | 0 | 콤보박스 정렬 순서 |
| `is_default` | tinyint(1) | 불가 | 0 | 1=신규 라인 기본 선택 |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `created_at` | datetime(3) | 불가 | current_timestamp(3) |  |
| `updated_at` | datetime(3) | 불가 | current_timestamp(3) |  |

#### `item_stock`

- 기본 키 `stock_id` · 유일 `tenant_id,item_id,warehouse_id` · 인덱스 `tenant_id` / `tenant_id,current_qty`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `stock_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `item_id` | varchar(36) | 불가 |  |  |
| `warehouse_id` | varchar(36) | 불가 | 'default' |  |
| `current_qty` | decimal(10,2) | 불가 | 0 |  |
| `avg_cost` | decimal(19,6) | 불가 | 0 |  |
| `last_updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `items`

- 기본 키 `item_id` · 유일 `tenant_id,item_code` · 인덱스 `tenant_id,item_name` / `tenant_id,is_active` / `tenant_id,supplier_default_id` / `tenant_id,default_warehouse_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `item_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `item_code` | varchar(30) | 불가 |  |  |
| `item_name` | varchar(100) | 불가 |  |  |
| `item_type` | longtext | 불가 |  |  |
| `category_id` | varchar(36) | 가능 |  |  |
| `unit` | varchar(10) | 불가 |  |  |
| `std_price` | decimal(15,2) | 가능 |  |  |
| `price_a` | decimal(15,2) | 가능 |  |  |
| `price_b` | decimal(15,2) | 가능 |  |  |
| `price_c` | decimal(15,2) | 가능 |  |  |
| `price_d` | decimal(15,2) | 가능 |  |  |
| `price_e` | decimal(15,2) | 가능 |  |  |
| `cost_price` | decimal(15,2) | 가능 |  |  |
| `tax_type` | varchar(20) | 불가 | 'taxable' |  |
| `safe_stock` | decimal(15,3) | 가능 |  |  |
| `is_active` | tinyint(1) | 불가 |  |  |
| `memo` | varchar(500) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 |  |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 |  |  |
| `updated_by` | varchar(36) | 가능 |  |  |
| `is_deleted` | tinyint(1) | 불가 | 0 |  |
| `deleted_at` | datetime(6) | 가능 |  |  |
| `item_group` | varchar(50) | 가능 |  |  |
| `spec` | varchar(100) | 가능 |  |  |
| `purchase_price` | decimal(15,2) | 불가 | 0 |  |
| `sale_price` | decimal(15,2) | 불가 | 0 |  |
| `standard_price` | decimal(15,2) | 불가 | 0 |  |
| `safety_stock` | decimal(10,2) | 불가 | 0 |  |
| `barcode` | varchar(50) | 가능 |  |  |
| `row_version` | int(11) | 불가 | 0 |  |
| `auto_order_enabled` | tinyint(1) | 불가 | 0 |  |
| `auto_order_partner_id` | varchar(36) | 가능 |  |  |
| `auto_order_qty` | decimal(10,2) | 불가 | 0 |  |
| `auto_receive_on_order` | tinyint(1) | 불가 | 0 |  |
| `spec_detail` | varchar(80) | 가능 |  | ?? ?? (S_SPEC) |
| `unit_secondary` | varchar(10) | 가능 |  | 2? ?? (S_UNIT2) |
| `reorder_point` | decimal(15,3) | 가능 | 0 | ??? ?? (S_REORD) |
| `supplier_default_id` | char(36) | 가능 |  | ?? ??? (S_VENDOR FK) |
| `default_warehouse_id` | varchar(36) | 가능 |  | DB-105 item default warehouse |

#### `stock_adjust_logs`

- 기본 키 `adjust_id` · 인덱스 `tenant_id` / `tenant_id,item_id` / `created_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `adjust_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `item_id` | varchar(36) | 불가 |  |  |
| `warehouse_id` | varchar(36) | 불가 |  |  |
| `before_qty` | decimal(10,2) | 불가 |  |  |
| `after_qty` | decimal(10,2) | 불가 |  |  |
| `adjust_qty` | decimal(10,2) | 불가 |  |  |
| `before_cost` | decimal(15,2) | 불가 |  |  |
| `after_cost` | decimal(15,2) | 불가 |  |  |
| `reason` | varchar(200) | 가능 |  |  |
| `user_id` | varchar(36) | 불가 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `stock_alerts`

- 기본 키 `alert_id` · 인덱스 `tenant_id` / `tenant_id,item_id` / `tenant_id,status`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `alert_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `item_id` | varchar(36) | 불가 |  |  |
| `alert_type` | varchar(20) | 불가 |  |  |
| `current_qty` | decimal(10,2) | 불가 | 0 |  |
| `safety_qty` | decimal(10,2) | 불가 | 0 |  |
| `shortage_qty` | decimal(10,2) | 불가 | 0 |  |
| `partner_id` | varchar(36) | 가능 |  |  |
| `order_qty` | decimal(10,2) | 불가 | 0 |  |
| `bom_id` | varchar(36) | 가능 |  |  |
| `status` | varchar(20) | 불가 | 'pending' |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

### 4-05 판매관리

#### `email_attachment_history`

- 기본 키 `attachment_id` · 인덱스 `tenant_id,email_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `attachment_id` | varchar(36) | 불가 |  |  |
| `email_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `filename` | varchar(200) | 불가 |  |  |
| `file_path` | varchar(500) | 가능 |  |  |
| `file_size_bytes` | bigint(20) | 가능 |  |  |
| `mime_type` | varchar(60) | 불가 | 'application/pdf' |  |

#### `fax_send_history`

- 기본 키 `fax_id` · 인덱스 `tenant_id,sent_atDESC` / `tenant_id,document_type,document_no` / `tenant_id,partner_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `fax_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `sent_at` | datetime | 불가 |  |  |
| `sent_by_user` | varchar(36) | 가능 |  |  |
| `document_type` | varchar(20) | 불가 |  |  |
| `document_no` | varchar(40) | 불가 |  |  |
| `document_id` | varchar(36) | 가능 |  |  |
| `partner_id` | varchar(36) | 가능 |  |  |
| `recipient_fax_no` | varchar(20) | 불가 |  |  |
| `recipient_name` | varchar(60) | 가능 |  |  |
| `page_count` | int(11) | 가능 |  |  |
| `provider` | varchar(30) | 불가 | 'mock' |  |
| `provider_job_id` | varchar(100) | 가능 |  |  |
| `status` | varchar(20) | 불가 |  |  |
| `error_message` | text | 가능 |  |  |
| `provider_response` | varchar(500) | 가능 |  |  |

#### `fax_settings`

- 기본 키 `tenant_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `tenant_id` | varchar(36) | 불가 |  |  |
| `provider` | varchar(30) | 불가 | 'mock' |  |
| `api_endpoint` | varchar(200) | 가능 |  |  |
| `api_key_enc` | varbinary(512) | 가능 |  |  |
| `api_secret_enc` | varbinary(512) | 가능 |  |  |
| `sender_fax_no` | varchar(20) | 가능 |  |  |
| `sender_name` | varchar(60) | 가능 |  |  |
| `is_active` | tinyint(1) | 불가 | 0 |  |
| `last_test_at` | datetime | 가능 |  |  |
| `last_test_result` | varchar(20) | 가능 |  |  |
| `last_test_error` | text | 가능 |  |  |
| `created_at` | datetime | 불가 | current_timestamp() |  |
| `updated_at` | datetime | 불가 | current_timestamp() |  |

#### `monthly_summary`

- 기본 키 `summary_id` · 유일 `tenant_id,year_month` · 인덱스 `tenant_id` / `tenant_id,year_month`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `summary_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `year_month` | char(6) | 불가 |  |  |
| `total_sales` | decimal(15,2) | 불가 | 0 |  |
| `total_purchase` | decimal(15,2) | 불가 | 0 |  |
| `total_receipt` | decimal(15,2) | 불가 | 0 |  |
| `total_payment` | decimal(15,2) | 불가 | 0 |  |
| `last_updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `gross_profit` | decimal(15,2) · 계산 칸 | 가능 |  |  |

#### `partner_balance`

- 기본 키 `balance_id` · 유일 `tenant_id,partner_id` · 인덱스 `tenant_id` / `tenant_id,balance`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `balance_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `partner_id` | varchar(36) | 불가 |  |  |
| `total_sales` | decimal(15,2) | 불가 | 0 |  |
| `total_receipt` | decimal(15,2) | 불가 | 0 |  |
| `total_purchase` | decimal(15,2) | 불가 | 0 |  |
| `total_payment` | decimal(15,2) | 불가 | 0 |  |
| `last_updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `balance` | decimal(15,2) · 계산 칸 | 가능 |  |  |
| `payable` | decimal(15,2) · 계산 칸 | 가능 |  |  |

#### `quotation_items`

- 기본 키 `id` · 인덱스 `item_id` / `quote_id` / `quote_id` / `item_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `id` | varchar(36) | 불가 |  |  |
| `quote_id` | varchar(36) | 불가 |  |  |
| `item_id` | varchar(36) | 불가 |  |  |
| `spec` | varchar(100) | 가능 |  |  |
| `unit` | varchar(10) | 가능 |  |  |
| `qty` | decimal(15,3) | 불가 |  |  |
| `unit_price` | decimal(15,2) | 불가 |  |  |
| `discount_rate` | decimal(5,2) | 불가 | 0 |  |
| `amount` | decimal(15,2) | 불가 |  |  |
| `vat_amount` | decimal(15,2) | 불가 | 0 |  |
| `memo` | varchar(200) | 가능 |  |  |
| `sort_order` | int(11) | 불가 | 0 |  |

#### `quotations`

- 기본 키 `quote_id` · 유일 `tenant_id,quote_no` · 인덱스 `employee_id` / `partner_id` / `status` / `tenant_id` / `tenant_id,quote_date` / `tenant_id,partner_id` / `tenant_id,status` / `tenant_id,quote_date`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `quote_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `quote_no` | varchar(20) | 불가 |  |  |
| `partner_id` | varchar(36) | 불가 |  |  |
| `employee_id` | varchar(36) | 가능 |  |  |
| `quote_date` | date | 불가 |  |  |
| `valid_until` | date | 가능 |  |  |
| `status` | enum('draft','submitted','accepted','rejected','expired','converted') | 불가 | 'draft' |  |
| `total_amount` | decimal(15,2) | 불가 | 0 |  |
| `vat_amount` | decimal(15,2) | 불가 | 0 |  |
| `memo` | varchar(500) | 가능 |  |  |
| `converted_order_id` | varchar(36) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_by` | varchar(36) | 가능 |  |  |
| `is_deleted` | tinyint(1) | 불가 | 0 |  |
| `deleted_at` | datetime(6) | 가능 |  |  |

#### `sales_deliveries`

- 기본 키 `delivery_id` · 유일 `tenant_id,delivery_no` / `tenant_id,source_id` · 인덱스 `tenant_id,delivery_date` / `tenant_id,partner_id` / `tenant_id,status` / `tenant_id,delivery_date` / `tax_invoice_id` / `partner_id` / `tenant_id,legacy_tax_no`
- 외래 키 `partner_id` → `partners(partner_id)` · ON DELETE NO ACTION

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `delivery_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `delivery_no` | varchar(32) | 불가 |  |  |
| `order_id` | varchar(36) | 가능 |  |  |
| `partner_id` | varchar(36) | 불가 |  |  |
| `employee_id` | varchar(36) | 가능 |  |  |
| `delivery_date` | date | 불가 |  |  |
| `source_type` | varchar(20) | 불가 |  |  |
| `status` | varchar(20) | 불가 | 'draft' |  |
| `total_amount` | decimal(15,2) | 불가 |  |  |
| `vat_amount` | decimal(15,2) | 불가 |  |  |
| `memo` | varchar(500) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 |  |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 |  |  |
| `updated_by` | varchar(36) | 가능 |  |  |
| `is_deleted` | tinyint(1) | 불가 | 0 |  |
| `deleted_at` | datetime(6) | 가능 |  |  |
| `tax_invoice_id` | varchar(36) | 가능 |  | 발행된 세금계산서 ID (tax_invoices.invoice_id 역참조). 미발행 시 NULL. 취소 시 NULL로 환원. |
| `source_id` | varchar(80) | 가능 |  | WS-F: 마이그 멱등 키 (mig-docfb-IJ_DT-IJ_IO-IJ_SEQ-IJ_BUY) |
| `legacy_tax_no` | int(11) | 가능 |  | WS-F: DOCFB.IJ_TAXNO (tax_invoices.tax_no 연결 키) |
| `legacy_buy_code` | int(11) | 가능 |  | WS-F: DOCFB.IJ_BUY (사장님 결재 Q4: 음수값 그대로 이관) |
| `migrated_source_hash` | char(64) | 가능 |  | WS-F: SHA256 무결성 해시 |

#### `sales_delivery_items`

- 기본 키 `delivery_item_id` · 유일 `tenant_id,source_id` · 인덱스 `delivery_id` / `tenant_id,item_id`
- 외래 키 `delivery_id` → `sales_deliveries(delivery_id)` · ON DELETE CASCADE

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `delivery_item_id` | varchar(36) | 불가 |  |  |
| `delivery_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `order_item_id` | varchar(36) | 가능 |  |  |
| `item_id` | varchar(36) | 가능 |  | WS-F: 마이그 매핑 실패 시 NULL 허용 (헌법 #20) |
| `warehouse_id` | varchar(36) | 가능 |  | WS-F: 마이그 매핑 실패 시 NULL 허용 |
| `qty` | decimal(15,3) | 불가 |  |  |
| `unit_price` | decimal(15,2) | 불가 |  |  |
| `supply_amount` | decimal(15,2) | 불가 |  |  |
| `vat_amount` | decimal(15,2) | 불가 |  |  |
| `legacy_pum` | varchar(100) | 가능 |  | WS-F: DOCFB.IJ_PUM (원본 품목명) |
| `legacy_ku` | varchar(100) | 가능 |  | WS-F: DOCFB.IJ_KU (원본 규격) |
| `source_id` | varchar(80) | 가능 |  | WS-F: 마이그 멱등 키 (라인) |

#### `sales_order_items`

- 기본 키 `order_item_id` · 인덱스 `tenant_id,item_id` / `order_id`
- 외래 키 `order_id` → `sales_orders(order_id)` · ON DELETE CASCADE

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `order_item_id` | varchar(36) | 불가 |  |  |
| `order_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `item_id` | varchar(36) | 불가 |  |  |
| `ordered_qty` | decimal(15,3) | 불가 |  |  |
| `delivered_qty` | decimal(15,3) | 불가 |  |  |
| `unit_price` | decimal(15,2) | 불가 |  |  |
| `supply_amount` | decimal(15,2) | 불가 |  |  |
| `vat_amount` | decimal(15,2) | 불가 |  |  |
| `item_status` | varchar(20) | 불가 |  |  |

#### `sales_orders`

- 기본 키 `order_id` · 유일 `tenant_id,order_no` · 인덱스 `tenant_id,quotation_id` / `status` / `partner_id,status` / `tenant_id,order_date` / `tenant_id,partner_id` / `tenant_id,status`
- 외래 키 `partner_id` → `partners(partner_id)` · ON DELETE NO ACTION

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `order_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `order_no` | varchar(20) | 불가 |  |  |
| `partner_id` | varchar(36) | 불가 |  |  |
| `employee_id` | varchar(36) | 가능 |  |  |
| `order_date` | date | 불가 |  |  |
| `delivery_date` | date | 가능 |  |  |
| `status` | enum('draft','quotation','order','confirmed','partial','closed','invoiced','cancelled') | 불가 | 'draft' |  |
| `total_amount` | decimal(15,2) | 불가 |  |  |
| `vat_amount` | decimal(15,2) | 불가 |  |  |
| `memo` | varchar(500) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 |  |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 |  |  |
| `updated_by` | varchar(36) | 가능 |  |  |
| `is_deleted` | tinyint(1) | 불가 | 0 |  |
| `deleted_at` | datetime(6) | 가능 |  |  |
| `is_auto` | tinyint(1) | 불가 | 0 | ???̷?Ʈ ?Ǹ? ?? ?ڵ????? ???? (???? ǥ?? ????) |
| `quotation_id` | varchar(36) | 가능 |  | 원 견적서 quote_id (20260827작10) |

#### `sales_return_items`

- 기본 키 `return_item_id` · 인덱스 `return_id` / `tenant_id,item_id` / `warehouse_id` / `delivery_item_id` / `item_id`
- 외래 키 `delivery_item_id` → `sales_delivery_items(delivery_item_id)`
- 외래 키 `item_id` → `items(item_id)`
- 외래 키 `return_id` → `sales_returns(return_id)` · ON DELETE CASCADE
- 외래 키 `warehouse_id` → `warehouses(warehouse_id)`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `return_item_id` | varchar(36) | 불가 |  |  |
| `return_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `delivery_item_id` | varchar(36) | 가능 |  | 원 거래명세서 라인 FK — 원단가 보존 추적 |
| `item_id` | varchar(36) | 불가 |  |  |
| `qty` | decimal(15,3) | 불가 |  |  |
| `unit_price` | decimal(15,2) | 불가 |  | 반품 당시 환불 단가 (원거래 단가 보존) |
| `original_unit_price` | decimal(15,2) | 가능 |  | 원거래 단가 복사본 (I-012 정합성) |
| `supply_amount` | decimal(15,2) | 불가 |  |  |
| `vat_amount` | decimal(15,2) | 불가 |  |  |
| `warehouse_id` | varchar(36) | 가능 |  |  |
| `is_loss` | tinyint(1) | 불가 | 0 | 파손 로스 여부 — 1이면 재고 미반영(팔 수 없는 물건). 매출·미수 차감은 그대로 |
| `memo` | varchar(200) | 가능 |  |  |

#### `sales_returns`

- 기본 키 `return_id` · 유일 `tenant_id,return_no` · 인덱스 `tenant_id` / `partner_id` / `tenant_id,return_date` / `delivery_id`
- 외래 키 `delivery_id` → `sales_deliveries(delivery_id)`
- 외래 키 `partner_id` → `partners(partner_id)`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `return_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `return_no` | varchar(20) | 불가 |  |  |
| `delivery_id` | varchar(36) | 가능 |  | 원 거래명세서(판매) FK |
| `partner_id` | varchar(36) | 불가 |  |  |
| `return_date` | date | 불가 |  |  |
| `return_reason` | varchar(30) | 불가 | 'customer_return' | customer_return/defect/exchange |
| `status` | varchar(20) | 불가 | 'draft' | draft/confirmed/cancelled |
| `total_amount` | decimal(15,2) | 불가 | 0 |  |
| `vat_amount` | decimal(15,2) | 불가 | 0 |  |
| `memo` | varchar(500) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_by` | varchar(36) | 가능 |  |  |
| `is_deleted` | tinyint(1) | 불가 | 0 |  |
| `deleted_at` | datetime(6) | 가능 |  |  |
| `return_reason_memo` | varchar(500) | 가능 |  |  |

#### `stock_ledger`

- 기본 키 `ledger_id` · 유일 `tenant_id,source_type,source_id,item_id,move_type,warehouse_id` / `tenant_id,migrated_source_hash` · 인덱스 `tenant_id,item_id,ledger_date` / `tenant_id,ledger_date`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `ledger_id` | bigint(20) · 자동 증가 | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `item_id` | varchar(36) | 불가 |  |  |
| `warehouse_id` | varchar(36) | 불가 |  |  |
| `partner_id` | varchar(36) | 가능 |  |  |
| `employee_id` | varchar(36) | 가능 |  |  |
| `ledger_date` | date | 불가 |  |  |
| `ym` | varchar(7) | 불가 |  |  |
| `move_type` | varchar(10) | 불가 |  |  |
| `source_type` | varchar(30) | 불가 |  | sales_delivery/sales_cancel/sales_return/sales_return_cancel/purchase_receipt/direct_purchase/purchase_return/purchase_return_cancel/bom_explosion/bom_explosion_cancel/bom_production/bom_disassemble/adjust/transfer/migration (16차 P3 정합) |
| `source_id` | varchar(36) | 불가 |  |  |
| `doc_no` | varchar(20) | 가능 |  |  |
| `qty_in` | decimal(15,3) | 불가 |  |  |
| `qty_out` | decimal(15,3) | 불가 |  |  |
| `unit_cost` | decimal(15,4) | 가능 |  |  |
| `supply_amount` | decimal(15,2) | 가능 |  |  |
| `memo` | varchar(200) | 가능 |  |  |
| `migrated_source_hash` | char(64) | 가능 |  | WS-11 축 2: SHA256 멱등 키 |
| `created_by` | varchar(36) | 가능 |  | 봉합 2026-06-22 8차 DB-P0-01-REGRESS: 실사조정·이송 추적자(StockService AdjustStock/Transfer INSERT). 헌법 #36 코드↔출하DDL 정합 |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) | 봉합 2026-06-22 8차 DB-P0-01-REGRESS: 원장 기록 시각. 재고원장 조회 SELECT(StockService:146)·조정·이송 INSERT 정합 |

### 4-06 매입관리

#### `monthly_summary_sources` — monthly_summary 멱등 추적 — 같은 source의 같은 field 중복 가산 차단

- 기본 키 `id` · 유일 `tenant_id,source_type,source_id,field_name` · 인덱스 `tenant_id,year_month`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `id` | bigint(20) unsigned · 자동 증가 | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `year_month` | char(6) | 불가 |  |  |
| `source_type` | varchar(32) | 불가 |  | 예: sales_delivery_confirm, purchase_receipt_confirm, purchase_return_confirm |
| `source_id` | varchar(64) | 불가 |  | delivery_id / receipt_id / return_id 등 |
| `field_name` | varchar(32) | 불가 |  | total_sales \| total_purchase \| total_receipt \| total_payment |
| `amount_delta` | decimal(15,2) | 불가 |  | 실제 가산된 금액 (감사 추적용, 음수 = 감산) |
| `applied_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `purchase_order_items`

- 기본 키 `po_item_id` · 인덱스 `po_id` / `tenant_id,item_id`
- 외래 키 `po_id` → `purchase_orders(po_id)` · ON DELETE CASCADE

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `po_item_id` | varchar(36) | 불가 |  |  |
| `po_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `item_id` | varchar(36) | 불가 |  |  |
| `ordered_qty` | decimal(15,3) | 불가 |  |  |
| `received_qty` | decimal(15,3) | 불가 |  |  |
| `unit_price` | decimal(15,2) | 불가 |  |  |
| `supply_amount` | decimal(15,2) | 불가 |  |  |
| `vat_amount` | decimal(15,2) | 불가 |  |  |
| `warehouse_id` | varchar(36) | 가능 |  |  |
| `item_status` | varchar(20) | 불가 |  |  |

#### `purchase_orders`

- 기본 키 `po_id` · 유일 `tenant_id,po_no` · 인덱스 `status` / `tenant_id,po_date` / `tenant_id,partner_id` / `tenant_id,status` / `tenant_id,po_date` / `partner_id`
- 외래 키 `partner_id` → `partners(partner_id)` · ON DELETE NO ACTION

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `po_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `po_no` | varchar(20) | 불가 |  |  |
| `partner_id` | varchar(36) | 불가 |  |  |
| `employee_id` | varchar(36) | 가능 |  |  |
| `po_date` | date | 불가 |  |  |
| `expected_date` | date | 가능 |  |  |
| `status` | enum('draft','ordered','partial','received','cancelled') | 불가 | 'draft' |  |
| `total_amount` | decimal(15,2) | 불가 |  |  |
| `vat_amount` | decimal(15,2) | 불가 |  |  |
| `memo` | varchar(500) | 가능 |  |  |
| `is_auto` | tinyint(1) | 불가 | 0 |  |
| `created_at` | datetime(6) | 불가 |  |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 |  |  |
| `updated_by` | varchar(36) | 가능 |  |  |
| `is_deleted` | tinyint(1) | 불가 | 0 |  |
| `deleted_at` | datetime(6) | 가능 |  |  |

#### `purchase_receipt_items`

- 기본 키 `receipt_item_id` · 유일 `tenant_id,source_id` · 인덱스 `tenant_id,item_id` / `receipt_id`
- 외래 키 `receipt_id` → `purchase_receipts(receipt_id)` · ON DELETE CASCADE

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `receipt_item_id` | varchar(36) | 불가 |  |  |
| `receipt_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `po_item_id` | varchar(36) | 가능 |  |  |
| `item_id` | varchar(36) | 가능 |  | WS-F: 마이그 매핑 실패 NULL (헌법 #20) |
| `warehouse_id` | varchar(36) | 가능 |  | WS-F: 마이그 매핑 실패 NULL |
| `qty` | decimal(15,3) | 불가 |  |  |
| `unit_price` | decimal(15,2) | 불가 |  |  |
| `supply_amount` | decimal(15,2) | 불가 |  |  |
| `vat_amount` | decimal(15,2) | 불가 |  |  |
| `legacy_pum` | varchar(100) | 가능 |  |  |
| `legacy_ku` | varchar(100) | 가능 |  |  |
| `source_id` | varchar(80) | 가능 |  |  |

#### `purchase_receipts`

- 기본 키 `receipt_id` · 유일 `tenant_id,receipt_no` / `tenant_id,source_id` · 인덱스 `tenant_id,receipt_date` / `partner_id` / `tenant_id,legacy_tax_no`
- 외래 키 `partner_id` → `partners(partner_id)` · ON DELETE NO ACTION

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `receipt_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `receipt_no` | varchar(32) | 불가 |  |  |
| `po_id` | varchar(36) | 가능 |  |  |
| `partner_id` | varchar(36) | 불가 |  |  |
| `receipt_date` | date | 불가 |  |  |
| `source_type` | varchar(20) | 불가 |  |  |
| `status` | varchar(20) | 불가 | 'draft' |  |
| `total_amount` | decimal(15,2) | 불가 |  |  |
| `vat_amount` | decimal(15,2) | 불가 |  |  |
| `memo` | varchar(500) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 |  |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `source_id` | varchar(80) | 가능 |  | WS-F: 마이그 멱등 키 |
| `legacy_tax_no` | int(11) | 가능 |  | WS-F: DOCFB.IJ_TAXNO |
| `legacy_buy_code` | int(11) | 가능 |  | WS-F: DOCFB.IJ_BUY (Q4 그대로) |
| `migrated_source_hash` | char(64) | 가능 |  | WS-F: SHA256 무결성 |

#### `purchase_return_items`

- 기본 키 `return_item_id` · 인덱스 `return_id` / `tenant_id,item_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `return_item_id` | varchar(36) | 불가 |  |  |
| `return_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `item_id` | varchar(36) | 불가 |  |  |
| `qty` | decimal(15,3) | 불가 |  |  |
| `unit_price` | decimal(15,2) | 불가 |  |  |
| `supply_amount` | decimal(15,2) | 불가 |  |  |
| `vat_amount` | decimal(15,2) | 불가 |  |  |
| `warehouse_id` | varchar(36) | 가능 |  |  |
| `memo` | varchar(200) | 가능 |  |  |

#### `purchase_returns`

- 기본 키 `return_id` · 유일 `tenant_id,return_no` · 인덱스 `tenant_id` / `partner_id` / `tenant_id,return_date` / `tenant_id,return_reason,return_date`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `return_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `return_no` | varchar(20) | 불가 |  |  |
| `receipt_id` | varchar(36) | 가능 |  |  |
| `partner_id` | varchar(36) | 불가 |  |  |
| `return_date` | date | 불가 |  |  |
| `return_type` | varchar(20) | 불가 | 'purchase_return' |  |
| `status` | varchar(20) | 불가 | 'draft' |  |
| `total_amount` | decimal(15,2) | 불가 | 0 |  |
| `vat_amount` | decimal(15,2) | 불가 | 0 |  |
| `memo` | varchar(500) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `is_deleted` | tinyint(1) | 불가 | 0 |  |
| `created_by` | varchar(36) | 가능 |  | 작성자 user_id — employees.user_id 조인(DB-109, 20260825작16) |
| `return_reason` | varchar(30) | 가능 |  | 반품 사유 — 자유입력(20260825작16). 코드가 아니라 고객사가 쓴 말이 그대로 들어간다 |
| `return_reason_memo` | varchar(500) | 가능 |  | 반품 사유 상세 (자유 입력) |

### 4-07 계산서관리

#### `tax_invoices` — 3계층 세금계산서 1계층 — 내부 마킹 (DESIGN_PRINCIPLES §7)

- 기본 키 `invoice_id` · 유일 `tenant_id,invoice_no` / `tenant_id,migrated_source_hash` / `tenant_id,direction,tax_no` / `tenant_id,source_type,source_id` · 인덱스 `tenant_id,issued_at` / `tenant_id,etax_status` / `status,etax_scheduled_at` / `amendment_of` / `delivery_id`
- 외래 키 `delivery_id` → `sales_deliveries(delivery_id)` · ON UPDATE CASCADE

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `invoice_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `delivery_id` | varchar(36) | 가능 |  |  |
| `invoice_no` | varchar(32) | 불가 |  | 계산서 번호 (테넌트별 고유) |
| `issued_at` | datetime(6) | 불가 |  |  |
| `issued_by` | varchar(36) | 불가 |  | 발행자 user_id (감사 추적) |
| `amount_total` | decimal(15,2) | 불가 |  | 공급가액 |
| `vat_total` | decimal(15,2) | 불가 |  | 부가세 |
| `status` | varchar(16) | 불가 | 'issued' | issued \| canceled |
| `etax_status` | varchar(16) | 불가 | 'pending' | pending \| issued \| failed |
| `etax_issued_at` | datetime(6) | 가능 |  |  |
| `idempotency_key` | varchar(64) | 가능 |  | 발행 요청 시 사용된 Idempotency-Key 헤더 값 |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `etax_scheduled_at` | datetime(6) | 가능 |  | ② 전자발행 예약 시각 |
| `etax_mode` | varchar(20) | 가능 | 'scheduled' | scheduled(기본)/immediate(즉시발행) |
| `etax_confirmed_at` | datetime(6) | 가능 |  | ③ 전자발행 확정 시각 (홈택스 전송 완료) |
| `hometax_approval_no` | varchar(50) | 가능 |  | 홈택스 승인번호 |
| `hometax_response` | text | 가능 |  | 홈택스 응답 원문 (감사용) |
| `amendment_of` | varchar(36) | 가능 |  | 수정계산서일 경우 원본 PK |
| `amendment_reason` | varchar(200) | 가능 |  | 수정계산서 사유 |
| `migrated_source_hash` | char(64) | 가능 |  | WS-11 축 2: SHA256 멱등 키 |
| `direction` | char(1) | 가능 |  | S=????, B=???? (TX_IO) |
| `tax_no` | char(8) | 가능 |  | TX_NO ???ݰ??꼭 ??ȣ |
| `issue_date_yyyymmdd` | char(8) | 가능 |  | TX_PDT ?????? |
| `partner_code` | int(11) | 가능 |  | TX_BUY ???Ž? ?ŷ?ó ?ڵ? |
| `seq_no` | smallint(6) | 가능 |  | TX_SEQ ???? |
| `sent_at_yyyymmdd` | char(8) | 가능 |  | TX_SENDDT ?߼??? |
| `read_at_yyyymmdd` | char(8) | 가능 |  | TX_READDT Ȯ???? |
| `reported_at_yyyymmdd` | char(8) | 가능 |  | TX_REPORTDT ?Ű??? |
| `remark1` | varchar(100) | 가능 |  | TX_REM ????1 |
| `remark2` | varchar(100) | 가능 |  | TX_REM1 ????2 |
| `source_type` | varchar(30) | 가능 |  | ???? ???? |
| `source_id` | varchar(80) | 가능 |  | ???Ž? PK (TX_IO+TX_NO) |

#### `tenant_certificates` — 범용인증서 보관소 (PFX=AES-256, PW=DPAPI 이중 보호)

- 기본 키 `cert_id` · 인덱스 `tenant_id,status` / `tenant_id,is_primary` / `tenant_id,valid_until`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `cert_id` | varchar(36) | 불가 |  | 인증서 UUID |
| `tenant_id` | varchar(36) | 불가 |  | 테넌트 UUID (멀티테넌시) |
| `cert_type` | varchar(20) | 불가 | 'general' | general/financial/tax |
| `subject_name` | varchar(200) | 불가 |  | 주체명 (사업자명) |
| `issuer_name` | varchar(200) | 가능 |  | 발급기관 |
| `serial_no` | varchar(100) | 가능 |  | 시리얼번호 |
| `valid_from` | date | 불가 |  | 유효기간 시작 |
| `valid_until` | date | 불가 |  | 유효기간 종료 |
| `cert_file_encrypted` | longblob | 불가 |  | PFX 파일 (AES-256 암호화) |
| `password_ref` | text | 불가 |  | DPAPI 보호된 비밀번호 |
| `is_primary` | tinyint(1) | 불가 | 0 | 기본 인증서 여부 |
| `status` | varchar(20) | 불가 | 'active' | active/expired/revoked |
| `last_used_at` | datetime(6) | 가능 |  |  |
| `uploaded_by` | varchar(36) | 불가 |  | 업로드 사용자 ID |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

### 4-08 재고관리

#### `warehouses`

- 기본 키 `warehouse_id` · 유일 `tenant_id,wh_code`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `warehouse_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `wh_code` | varchar(20) | 불가 |  |  |
| `wh_name` | varchar(50) | 불가 |  |  |
| `wh_type` | longtext | 불가 |  |  |
| `location` | varchar(100) | 가능 |  |  |
| `zip_code` | varchar(10) | 가능 |  | 우편번호 (DB-110, 20260825작19) |
| `address` | varchar(255) | 가능 |  | 주소 — 우편번호 찾기로 채운다 (DB-110) |
| `address_detail` | varchar(255) | 가능 |  | 상세주소 — 사람이 입력한다 (DB-110) |
| `is_active` | tinyint(1) | 불가 |  |  |
| `created_at` | datetime(6) | 불가 |  |  |
| `updated_at` | datetime(6) | 불가 |  |  |

### 4-09 회계관리

#### `accounts`

- 기본 키 `tenant_id, account_code` · 인덱스 `tenant_id,account_type` / `tenant_id,parent_code`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `account_code` | varchar(10) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `account_name` | varchar(100) | 불가 |  |  |
| `account_type` | varchar(20) | 불가 |  | asset/liability/equity/revenue/expense |
| `parent_code` | varchar(10) | 가능 |  |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `sort_order` | int(11) | 불가 | 0 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `bank_transactions`

- 기본 키 `bank_tx_id` · 유일 `tenant_id,source_type,source_id` · 인덱스 `tenant_id,account_no,tx_date` / `tenant_id,tx_date` / `tenant_id,partner_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `bank_tx_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `account_no` | varchar(30) | 불가 |  |  |
| `bank_name` | varchar(40) | 가능 |  |  |
| `tx_date` | date | 불가 |  |  |
| `tx_type` | varchar(1) | 불가 |  |  |
| `amount` | decimal(15,2) | 불가 |  |  |
| `balance_after` | decimal(15,2) | 가능 |  |  |
| `partner_id` | varchar(36) | 가능 |  |  |
| `partner_name_legacy` | varchar(50) | 가능 |  |  |
| `description` | varchar(50) | 가능 |  |  |
| `remark` | varchar(40) | 가능 |  |  |
| `imported_from` | varchar(20) | 불가 | 'manual' |  |
| `legacy_source` | varchar(20) | 가능 |  |  |
| `created_at` | datetime | 불가 | current_timestamp() |  |
| `source_type` | varchar(30) | 가능 |  |  |
| `source_id` | varchar(80) | 가능 |  |  |
| `migrated_source_hash` | varchar(64) | 가능 |  |  |

#### `bills`

- 기본 키 `bill_id` · 유일 `tenant_id,source_id` · 인덱스 `tenant_id,bill_type,status` / `tenant_id,maturity_date` / `tenant_id,partner_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `bill_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `bill_type` | varchar(1) | 불가 |  |  |
| `bill_no` | varchar(30) | 불가 |  |  |
| `bank_name` | varchar(40) | 가능 |  |  |
| `issue_place` | varchar(40) | 가능 |  |  |
| `partner_id` | varchar(36) | 가능 |  |  |
| `partner_name_legacy` | varchar(50) | 가능 |  |  |
| `issue_date` | date | 불가 |  |  |
| `maturity_date` | date | 가능 |  |  |
| `discount_date` | date | 가능 |  |  |
| `settled_date` | date | 가능 |  |  |
| `amount` | decimal(15,2) | 불가 |  |  |
| `status` | varchar(20) | 불가 | 'issued' |  |
| `remark` | varchar(100) | 가능 |  |  |
| `legacy_source` | varchar(20) | 가능 |  |  |
| `created_at` | datetime | 불가 | current_timestamp() |  |
| `updated_at` | datetime | 불가 | current_timestamp() |  |
| `source_id` | varchar(80) | 가능 |  | #82 봉합: 마이그 멱등 키 |

#### `card_payment_lines`

- 기본 키 `line_id` · 인덱스 `tenant_id,card_payment_id` / `tenant_id,partner_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `line_id` | varchar(36) | 불가 |  |  |
| `card_payment_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `seq` | int(11) | 불가 |  |  |
| `partner_id` | varchar(36) | 가능 |  |  |
| `partner_name_legacy` | varchar(50) | 가능 |  |  |
| `tx_date` | date | 불가 |  |  |
| `amount` | decimal(15,2) | 불가 |  |  |
| `remark` | varchar(60) | 가능 |  |  |

#### `card_payments`

- 기본 키 `card_payment_id` · 유일 `tenant_id,source_id` · 인덱스 `tenant_id,payment_date` / `tenant_id,status`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `card_payment_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `card_no` | varchar(20) | 불가 |  |  |
| `card_company` | varchar(20) | 가능 |  |  |
| `holder_name` | varchar(20) | 가능 |  |  |
| `payment_date` | date | 불가 |  |  |
| `bank_settle_date` | date | 가능 |  |  |
| `total_amount` | decimal(15,2) | 불가 |  |  |
| `installment_amount` | decimal(15,2) | 불가 | 0 |  |
| `installment_months` | int(11) | 불가 | 0 |  |
| `settled_amount` | decimal(15,2) | 불가 | 0 |  |
| `status` | varchar(20) | 불가 | 'pending' |  |
| `remark` | varchar(60) | 가능 |  |  |
| `legacy_source` | varchar(20) | 가능 |  |  |
| `created_at` | datetime | 불가 | current_timestamp() |  |
| `updated_at` | datetime | 불가 | current_timestamp() |  |
| `source_id` | varchar(80) | 가능 |  | #82 봉합 |

#### `cashbook`

- 기본 키 `cashbook_id` · 유일 `tenant_id,source_type,source_id` · 인덱스 `tenant_id,tx_date`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `cashbook_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `tx_date` | date | 불가 |  |  |
| `tx_type` | varchar(20) | 불가 | 'income' |  |
| `category` | varchar(50) | 가능 |  |  |
| `partner_id` | varchar(36) | 가능 |  |  |
| `description` | varchar(200) | 불가 |  |  |
| `income_amount` | decimal(15,2) | 불가 | 0 |  |
| `expense_amount` | decimal(15,2) | 불가 | 0 |  |
| `balance` | decimal(15,2) | 불가 | 0 |  |
| `payment_method` | varchar(20) | 불가 | 'cash' |  |
| `ref_doc_type` | varchar(30) | 가능 |  |  |
| `ref_doc_id` | varchar(36) | 가능 |  |  |
| `memo` | varchar(500) | 가능 |  |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `source_type` | varchar(30) | 가능 |  |  |
| `source_id` | varchar(80) | 가능 |  |  |
| `migrated_source_hash` | varchar(64) | 가능 |  |  |

#### `expenses`

- 기본 키 `expense_id` · 유일 `tenant_id,source_type,source_id` · 인덱스 `tenant_id,expense_date` / `tenant_id,employee_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `expense_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `expense_date` | date | 불가 |  |  |
| `employee_id` | varchar(36) | 불가 |  |  |
| `category` | varchar(50) | 불가 |  |  |
| `description` | varchar(200) | 불가 |  |  |
| `amount` | decimal(15,2) | 불가 |  |  |
| `vat_amount` | decimal(15,2) | 불가 | 0 |  |
| `payment_method` | varchar(20) | 불가 | 'card' |  |
| `receipt_yn` | tinyint(1) | 불가 | 1 |  |
| `approval_status` | varchar(20) | 불가 | 'pending' |  |
| `approval_id` | varchar(36) | 가능 |  |  |
| `memo` | varchar(500) | 가능 |  |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `source_type` | varchar(30) | 가능 |  |  |
| `source_id` | varchar(80) | 가능 |  |  |
| `migrated_source_hash` | varchar(64) | 가능 |  |  |

#### `expense_receipts` — 경비 영수증 파일. 경비 한 건에 한 장

- 기본 키 `receipt_id` · 유일 `tenant_id,source,expense_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `receipt_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `source` | varchar(10) | 불가 |  | hr = hr_expense_requests, acc = expenses |
| `expense_id` | varchar(36) | 불가 |  |  |
| `original_name` | varchar(255) | 불가 |  |  |
| `content_type` | varchar(50) | 불가 |  |  |
| `file_size` | int(11) | 불가 |  |  |
| `content` | longblob | 불가 |  | 파일 그대로. 한 장 3MB 까지 |
| `uploaded_by` | varchar(36) | 불가 |  | 올린 사원 |
| `uploaded_at` | datetime(6) | 불가 |  |  |

#### `hr_expense_requests`

- 기본 키 `request_id` · 인덱스 `tenant_id,employee_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `request_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `employee_id` | varchar(36) | 불가 |  |  |
| `request_date` | date | 불가 |  |  |
| `category` | varchar(50) | 불가 |  |  |
| `description` | varchar(200) | 불가 |  |  |
| `amount` | decimal(15,2) | 불가 |  |  |
| `receipt_url` | varchar(500) | 가능 |  |  |
| `status` | varchar(20) | 불가 | 'pending' |  |
| `approved_by` | varchar(36) | 가능 |  |  |
| `approved_at` | datetime(6) | 가능 |  |  |
| `reject_reason` | varchar(200) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `journal_entries` — 복식부기 분개 헤더 — INSERT ONLY (updated_at 없음)

- 기본 키 `entry_id` · 유일 `tenant_id,entry_no` / `tenant_id,source_type,source_id` · 인덱스 `tenant_id,entry_date` / `tenant_id,ym` / `source_type,source_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `entry_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `entry_no` | varchar(32) | 불가 |  |  |
| `entry_date` | date | 불가 |  |  |
| `ym` | varchar(7) | 불가 |  |  |
| `description` | varchar(200) | 불가 |  |  |
| `source_type` | varchar(30) | 불가 | 'manual' | sales/sales_cancel/sales_delivery_cancel/sales_return_cancel/purchase/purchase_return/purchase_return_cancel/bom_production/bom_disassemble/collection/payment/manual/adjustment/migration (16차 P3 정합) |
| `source_id` | varchar(36) | 가능 |  |  |
| `is_confirmed` | tinyint(1) | 불가 | 0 |  |
| `confirmed_at` | datetime(6) | 가능 |  |  |
| `confirmed_by` | varchar(36) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `created_by` | varchar(36) | 가능 |  |  |

#### `journal_lines` — 복식부기 분개 라인 — INSERT ONLY, CHECK로 차변·대변 배타

- 기본 키 `line_id` · 유일 `tenant_id,source_id` · 인덱스 `entry_id` / `tenant_id,account_code` / `tenant_id,partner_id` / `tenant_id,entry_id`
- 외래 키 `tenant_id,account_code` → `accounts(tenant_id,account_code)`
- 외래 키 `entry_id` → `journal_entries(entry_id)`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `line_id` | bigint(20) · 자동 증가 | 불가 |  |  |
| `entry_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `account_code` | varchar(10) | 불가 |  |  |
| `debit_amount` | decimal(15,2) | 불가 | 0 |  |
| `credit_amount` | decimal(15,2) | 불가 | 0 |  |
| `partner_id` | varchar(36) | 가능 |  |  |
| `memo` | varchar(200) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `source_id` | varchar(80) | 가능 |  | WS-F: 라인 멱등 키 (entry source_id + SC_KCODE + SUN) |

#### `monthly_closing`

- 기본 키 `closing_id` · 유일 `tenant_id,year_month`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `closing_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `year_month` | char(6) | 불가 |  |  |
| `status` | varchar(20) | 불가 | 'open' |  |
| `closed_at` | datetime(6) | 가능 |  |  |
| `closed_by` | varchar(36) | 가능 |  |  |
| `reopened_at` | datetime(6) | 가능 |  |  |
| `reopened_by` | varchar(36) | 가능 |  |  |
| `reopen_reason` | varchar(500) | 가능 |  |  |
| `sales_amount` | decimal(15,2) | 불가 | 0 |  |
| `purchase_amount` | decimal(15,2) | 불가 | 0 |  |
| `receipt_amount` | decimal(15,2) | 불가 | 0 |  |
| `payment_amount` | decimal(15,2) | 불가 | 0 |  |
| `memo` | varchar(500) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `payments`

- 기본 키 `payment_id` · 유일 `tenant_id,source_type,source_id` · 인덱스 `partner_id` / `payment_date` / `payment_type` / `tenant_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `payment_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `partner_id` | varchar(36) | 불가 |  |  |
| `payment_type` | varchar(20) | 불가 |  | receipt:???? payment:???? |
| `amount` | decimal(15,2) | 불가 |  |  |
| `payment_date` | date | 불가 |  |  |
| `payment_method` | varchar(20) | 불가 | 'cash' | cash/card/transfer/check |
| `ref_order_id` | varchar(36) | 가능 |  | ???? ?ֹ?ID |
| `memo` | varchar(500) | 가능 |  |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_by` | varchar(36) | 가능 |  |  |
| `source_type` | varchar(30) | 가능 |  | 이관 출처 - migration/manual (DB-118, 20260904작21) |
| `source_id` | varchar(80) | 가능 |  | 이관 원본 식별자 - mig-{S_BUY}-{S_YMD}-{S_SUN}-{S_GU} (DB-118) |
| `migrated_source_hash` | char(64) | 가능 |  | WS-11 축 2: SHA256 멱등 키 (DB-118) |

#### `payroll_slip_lines` — 급여 항목 — 이름도 사람이 적는다. DB-100

- 기본 키 `line_id` · 인덱스 `tenant_id,slip_id,line_type,sort_order`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `line_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `slip_id` | varchar(36) | 불가 |  |  |
| `line_type` | varchar(20) | 불가 |  | payment=지급 · deduct=공제 |
| `item_name` | varchar(60) | 불가 |  | 항목 이름. 사람이 적는다(기본급·식대·국민연금 등) |
| `amount` | decimal(15,2) | 불가 | 0 | 금액. 사람이 직접 넣는다 |
| `sort_order` | int(11) | 불가 | 0 |  |
| `is_taxable` | tinyint(1) | 불가 | 1 | 1=과세 0=비과세. 사람이 고른다 |
| `memo` | varchar(200) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `severance_payments` — 퇴직금 — 금액을 사람이 직접 넣는다. DB-100

- 기본 키 `severance_id` · 인덱스 `tenant_id,employee_id` / `tenant_id,status`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `severance_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `employee_id` | varchar(36) | 불가 |  |  |
| `join_date` | date | 불가 |  |  |
| `resign_date` | date | 불가 |  |  |
| `service_days` | int(11) | 불가 | 0 | 재직일수 |
| `avg_wage` | decimal(15,2) | 불가 | 0 | 평균임금(1일). 사람이 넣는다 |
| `severance_amount` | decimal(15,2) | 불가 | 0 | 퇴직금. 사람이 넣는다 |
| `tax_amount` | decimal(15,2) | 불가 | 0 | 퇴직소득세 등 공제액 |
| `net_amount` | decimal(15,2) | 불가 | 0 | 실지급액 |
| `pay_type` | varchar(20) | 불가 | 'direct' | direct/db/dc/irp |
| `pay_date` | date | 가능 |  |  |
| `status` | varchar(20) | 불가 | 'draft' | draft/confirmed/paid/cancelled |
| `confirmed_by` | varchar(36) | 가능 |  |  |
| `confirmed_at` | datetime(6) | 가능 |  |  |
| `calc_basis` | varchar(500) | 가능 |  | 산정 근거. 분쟁 시 설명해야 한다 |
| `memo` | varchar(500) | 가능 |  |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

### 4-10 자료관리

#### `audit_logs`

- 기본 키 `log_id` · 인덱스 `tenant_id` / `user_id` / `created_at` / `ip_address`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `log_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 가능 |  |  |
| `user_id` | varchar(36) | 가능 |  |  |
| `account_type` | varchar(50) | 가능 |  |  |
| `ip_address` | varchar(50) | 가능 |  |  |
| `method` | varchar(10) | 가능 |  |  |
| `endpoint` | varchar(500) | 가능 |  |  |
| `status_code` | int(11) | 가능 |  |  |
| `user_agent` | varchar(500) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `audit_trail`

- 기본 키 `log_id` · 인덱스 `tenant_id,entity_type,entity_id` / `tenant_id,created_at` / `tenant_id,user_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `log_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `user_id` | varchar(36) | 가능 |  |  |
| `action_type` | varchar(30) | 불가 |  |  |
| `entity_type` | varchar(50) | 불가 |  |  |
| `entity_id` | varchar(36) | 가능 |  |  |
| `before_value` | longtext | 가능 |  |  |
| `after_value` | longtext | 가능 |  |  |
| `reason` | varchar(500) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `backup_history`

- 기본 키 `backup_id` · 인덱스 `tenant_id,started_atDESC`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `backup_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `started_at` | datetime | 불가 |  |  |
| `finished_at` | datetime | 가능 |  |  |
| `primary_file` | varchar(500) | 가능 |  |  |
| `mirror_file` | varchar(500) | 가능 |  |  |
| `file_size_bytes` | bigint(20) | 가능 |  |  |
| `status` | varchar(20) | 불가 |  |  |
| `error_message` | text | 가능 |  |  |
| `triggered_by` | varchar(20) | 불가 | 'manual' |  |

#### `backup_settings`

- 기본 키 `tenant_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `tenant_id` | varchar(36) | 불가 |  |  |
| `primary_path` | varchar(500) | 불가 |  |  |
| `mirror_path` | varchar(500) | 가능 |  |  |
| `schedule_mode` | varchar(20) | 불가 | 'manual' |  |
| `retention_count` | int(11) | 불가 | 30 |  |
| `last_run_at` | datetime | 가능 |  |  |
| `last_status` | varchar(20) | 가능 |  |  |
| `last_error` | text | 가능 |  |  |
| `created_at` | datetime | 불가 | current_timestamp() |  |
| `updated_at` | datetime | 불가 | current_timestamp() |  |

#### `legacy_unposted_document_lines` — 이전 프로그램 장부 미반영 명세서 줄 — 이관 보관·읽기 전용 (DB-123)

- 기본 키 `line_id` · 유일 `tenant_id,migrated_source_hash` · 인덱스 `tenant_id,doc_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `line_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `doc_id` | varchar(36) | 불가 |  | legacy_unposted_documents.doc_id · FK 없음 |
| `line_no` | int(11) | 불가 | 0 |  |
| `item_id` | varchar(36) | 가능 |  | 히트판 상품 — 품명 없는 줄은 NULL · FK 없음 |
| `item_name` | varchar(200) | 가능 |  |  |
| `spec` | varchar(200) | 가능 |  |  |
| `qty` | decimal(15,3) | 불가 | 0 |  |
| `unit_price` | decimal(15,4) | 불가 | 0 |  |
| `supply_amount` | decimal(15,2) | 불가 | 0 |  |
| `vat_amount` | decimal(15,2) | 불가 | 0 |  |
| `memo` | varchar(500) | 가능 |  |  |
| `stock_source_id` | varchar(80) | 가능 |  | 재고원장 stock_ledger 연결 키 (mb-…) |
| `migrated_source_hash` | char(64) | 불가 |  | SHA256 줄 해시 — 멱등 키 (DB-123) |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `legacy_unposted_documents` — 이전 프로그램 장부 미반영 명세서 — 이관 보관·읽기 전용 (DB-123)

- 기본 키 `doc_id` · 유일 `tenant_id,source_id` · 인덱스 `tenant_id,doc_date` / `tenant_id,partner_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `doc_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `io_type` | varchar(10) | 불가 |  | sales / purchase |
| `doc_date` | date | 불가 |  | 명세서 날짜 — 날짜 없는 묶음은 기준일 (설계 §14) |
| `legacy_dt` | varchar(8) | 가능 |  | 레거시 IJ_DT 원문 (00000000 포함) |
| `legacy_seq` | int(11) | 가능 |  | 레거시 IJ_SEQ |
| `legacy_buy_code` | bigint(20) | 가능 |  | 레거시 거래처 코드 IJ_BUY — 표시·추적용 |
| `partner_id` | varchar(36) | 가능 |  | 히트판 거래처 — 못 찾으면 NULL · FK 없음 |
| `reason` | varchar(30) | 가능 |  | 보관 사유 (갈래 A 판정 결과) |
| `supply_amount` | decimal(15,2) | 불가 | 0 |  |
| `vat_amount` | decimal(15,2) | 불가 | 0 |  |
| `line_count` | int(11) | 불가 | 0 |  |
| `memo` | varchar(500) | 가능 |  |  |
| `source_type` | varchar(20) | 불가 | 'migration' |  |
| `source_id` | varchar(80) | 불가 |  | 멱등 키 mig-docfb-{dt}-{io}-{seq}-{buy} (DB-123) |
| `migrated_source_hash` | char(64) | 가능 |  | SHA256 본문 해시 (DB-123) |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `login_attempts`

- 기본 키 `attempt_id` · 인덱스 `email,ip_address` / `attempted_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `attempt_id` | varchar(36) | 불가 |  |  |
| `email` | varchar(200) | 불가 |  |  |
| `ip_address` | varchar(50) | 불가 |  |  |
| `is_success` | tinyint(1) | 불가 | 0 |  |
| `attempted_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `migration_checkpoints`

- 기본 키 `checkpoint_id` · 유일 `job_id,table_name` · 인덱스 `tenant_id` / `job_id,status,table_order`
- 외래 키 `job_id` → `migration_jobs(job_id)` · ON DELETE CASCADE

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `checkpoint_id` | char(36) | 불가 |  |  |
| `job_id` | char(36) | 불가 |  |  |
| `tenant_id` | char(36) | 불가 |  |  |
| `mdb_file` | varchar(50) | 불가 |  |  |
| `table_name` | varchar(50) | 불가 |  |  |
| `table_order` | smallint(5) unsigned | 불가 |  |  |
| `status` | enum('pending','running','done','failed','skipped') | 불가 | 'pending' |  |
| `total_rows` | int(10) unsigned | 가능 | 0 |  |
| `processed_count` | int(10) unsigned | 가능 | 0 |  |
| `last_pk_value` | longtext | 가능 |  |  |
| `chunk_size` | smallint(5) unsigned | 가능 | 1000 |  |
| `started_at` | datetime | 가능 |  |  |
| `completed_at` | datetime | 가능 |  |  |
| `avg_commit_ms` | int(10) unsigned | 가능 | 0 |  |
| `last_error` | text | 가능 |  |  |
| `retry_count` | tinyint(3) unsigned | 가능 | 0 |  |
| `created_at` | datetime | 불가 | current_timestamp() |  |
| `updated_at` | datetime | 불가 | current_timestamp() |  |

#### `migration_jobs`

- 기본 키 `job_id` · 인덱스 `tenant_id,status` / `tenant_id,created_atDESC`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `job_id` | char(36) | 불가 |  |  |
| `tenant_id` | char(36) | 불가 |  |  |
| `initiated_by` | char(36) | 불가 |  |  |
| `source_folder` | varchar(500) | 불가 |  |  |
| `status` | enum('pending','preview','running','paused','completed','failed','canceled') | 불가 | 'pending' |  |
| `total_tables` | smallint(5) unsigned | 가능 | 0 |  |
| `completed_tables` | smallint(5) unsigned | 가능 | 0 |  |
| `total_rows` | int(10) unsigned | 가능 | 0 |  |
| `processed_rows` | int(10) unsigned | 가능 | 0 |  |
| `skipped_rows` | int(10) unsigned | 가능 | 0 |  |
| `error_rows` | int(10) unsigned | 가능 | 0 |  |
| `preview_at` | datetime | 가능 |  |  |
| `started_at` | datetime | 가능 |  |  |
| `paused_at` | datetime | 가능 |  |  |
| `completed_at` | datetime | 가능 |  |  |
| `error_summary` | text | 가능 |  |  |
| `checkpoint_data` | longtext | 가능 |  |  |
| `client_ip` | varchar(45) | 가능 |  |  |
| `user_agent` | varchar(255) | 가능 |  |  |
| `created_at` | datetime | 불가 | current_timestamp() |  |
| `updated_at` | datetime | 불가 | current_timestamp() |  |

#### `restore_history`

- 기본 키 `restore_id` · 인덱스 `tenant_id,started_atDESC`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `restore_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `started_at` | datetime | 불가 |  |  |
| `finished_at` | datetime | 가능 |  |  |
| `source_file` | varchar(500) | 불가 |  |  |
| `pre_restore_backup` | varchar(500) | 가능 |  |  |
| `status` | varchar(20) | 불가 |  |  |
| `error_message` | text | 가능 |  |  |
| `triggered_by_user` | varchar(36) | 가능 |  |  |

#### `subscriptions`

- 기본 키 `subscription_id` · 인덱스 `reseller_id` / `status`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `subscription_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `reseller_id` | varchar(36) | 가능 |  | ???? ???? ?븮?? |
| `platform_id` | varchar(36) | 가능 |  | ???? |
| `plan_type` | varchar(20) | 불가 | 'basic' | basic/pro/enterprise |
| `base_users` | tinyint(3) unsigned | 불가 |  |  |
| `extra_users` | tinyint(3) unsigned | 불가 |  |  |
| `base_fee` | int(11) | 불가 |  |  |
| `extra_fee_per_user` | int(11) | 불가 |  |  |
| `annual_discount_rate` | decimal(5,2) | 불가 | 0 | ???????? ?????? |
| `billing_cycle` | varchar(20) | 불가 |  |  |
| `started_at` | date | 불가 |  |  |
| `ends_at` | date | 가능 |  |  |
| `next_billing_at` | date | 불가 |  |  |
| `status` | varchar(20) | 불가 | 'trial' | trial/active/suspended/cancelled |
| `created_at` | datetime(6) | 불가 |  |  |
| `updated_at` | datetime(6) | 불가 |  |  |

#### `tenant_etax_settings` — 테넌트별 전자세금계산서 발행 설정

- 기본 키 `tenant_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `tenant_id` | varchar(36) | 불가 |  | 테넌트 ID (PK) |
| `issue_mode` | varchar(20) | 불가 | 'scheduled' | scheduled(예약)/manual(건별수동) |
| `batch_time` | time | 불가 | '18:00:00' | 매일 일괄발행 시각 (HH:MM) |
| `batch_weekdays` | varchar(20) | 불가 | '1,2,3,4,5' | 발행 요일 CSV (1=월..7=일) |
| `exclude_holidays` | tinyint(1) | 불가 | 1 | 공휴일 발행 제외 (1=제외/0=발행) |
| `notify_before_min` | int(11) | 가능 | 30 | 발행 N분 전 알림 (NULL=알림없음) |
| `notify_manager_id` | varchar(36) | 가능 |  | 알림 수신 담당자 (employees.employee_id) |
| `retry_count` | int(11) | 불가 | 3 | 전송 실패 시 재시도 횟수 |
| `retry_interval_min` | int(11) | 불가 | 60 | 재시도 간격 (분) |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_by` | varchar(36) | 가능 |  |  |

### 4-11 고객지원센터

#### `cs_forbidden_rejects` — 금지필드 거부 기록 — 규칙코드·시각만 · INSERT ONLY(작14 B-4)

- 기본 키 `reject_id` · 인덱스 `tenant_id,occurred_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `reject_id` | bigint(20) · 자동 증가 | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `rule_code` | varchar(30) | 불가 |  | resident_no/card_no/account_no/biz_no/tag_not_allowed — 값은 저장 안 함 |
| `occurred_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `cs_outbox` — CS 쪽지 송신 큐 — 유실 0 · 삭제 금지 · 멱등키 = cs_request_id(작14 B-2)

- 기본 키 `outbox_id` · 유일 `cs_request_id` · 인덱스 `sent_at,next_attempt_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `outbox_id` | bigint(20) · 자동 증가 | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `cs_request_id` | varchar(36) | 불가 |  | 무엇을 보내나(cs_requests PK) |
| `payload_json` | varchar(4000) | 불가 |  | 화이트리스트 필드만 담긴 완성 몸통(자식계정 제외 · 교정③) |
| `attempt_count` | int(11) | 불가 | 0 |  |
| `next_attempt_at` | datetime(6) | 불가 | current_timestamp(6) | 지수백오프 시각 |
| `sent_at` | datetime(6) | 가능 |  | NULL = 아직 안 갔다 — 워커는 이 칸만 보고 집는다 |
| `last_status_code` | int(11) | 가능 |  | 4xx/5xx 구분 |
| `last_error` | varchar(500) | 가능 |  |  |
| `terminal_reason` | varchar(30) | 가능 |  | rejected/failed — 비면 아직 살아 있다 · 행 삭제 금지 |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `cs_rating_outbox` — CS 만족도 평가 송신 큐 — 유실 0 · 삭제 금지 · 멱등키 = cs_request_id(작15 E-1)

- 기본 키 `outbox_id` · 유일 `cs_request_id` · 인덱스 `sent_at,next_attempt_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `outbox_id` | bigint(20) · 자동 증가 | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  | JWT 유래만(#2) — 파라미터 수신 0 |
| `cs_request_id` | varchar(36) | 불가 |  | 어느 쪽지의 평가인가(cs_requests PK) · 멱등의 자리 |
| `rating` | tinyint(4) | 불가 |  | 1 아쉬워요 / 2 보통 / 3 좋아요 — 본사 계약(정수 1~3)과 같은 축 |
| `comment` | varchar(500) | 가능 |  | 한 줄 평 · 상한은 본사 저장 상한과 같은 500 ⇒ 잘림 0 |
| `attempt_count` | int(11) | 불가 | 0 |  |
| `next_attempt_at` | datetime(6) | 불가 | current_timestamp(6) | 지수백오프 시각 · INSERT 는 UTC 명시로 넣는다 |
| `sent_at` | datetime(6) | 가능 |  | NULL = 아직 안 갔다 — 워커는 이 칸만 보고 집는다 |
| `last_status_code` | int(11) | 가능 |  | 4xx/5xx 구분 |
| `last_error` | varchar(500) | 가능 |  | 2xx 인데 본사에 티켓이 없었으면 duplicated 로 남는다 — 조용히 사라진 평가의 유일한 흔적 |
| `terminal_reason` | varchar(30) | 가능 |  | rejected/failed — 비면 아직 살아 있다 · 행 삭제 금지 |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `cs_replies` — CS 답 — Pull 수신 · reply_id 멱등 · 전용 화면 결-6(작14 B-2)

- 기본 키 `reply_id` · 인덱스 `tenant_id,cs_request_id,replied_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `reply_id` | varchar(36) | 불가 |  | 본사 발급 ID 그대로 — 멱등 |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `cs_request_id` | varchar(36) | 불가 |  |  |
| `body` | varchar(4000) | 불가 |  | 본사가 쓴 답(고객에게 보일 글) |
| `replied_by_kind` | varchar(10) | 불가 |  | 본사/대리점 — 사람 이름은 안 받는다 |
| `replied_at` | datetime(6) | 불가 |  |  |
| `received_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `read_at` | datetime(6) | 가능 |  | N-8 「안 읽은 답 N」 의 재료 |

#### `cs_requests` — CS 쪽지 로컬 원본 — 자식계정 작성 · 부모계정 파이프로 송신(작14 B-2)

- 기본 키 `cs_request_id` · 인덱스 `tenant_id,created_at` / `tenant_id,status` / `tenant_id,origin,created_at` / `tenant_id,origin,purpose,created_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `cs_request_id` | varchar(36) | 불가 |  | ERP 가 발급(UUID) — 멱등키의 몸통 |
| `tenant_id` | varchar(36) | 불가 |  | JWT 유래만 (#2) |
| `created_by` | varchar(36) | 불가 |  | 쓴 사원(자식계정) — 로컬 전용 · 송신 payload 밖(#22) |
| `category` | varchar(20) | 불가 |  | 유형(7모양 콤보 고정 목록 — 화이트리스트 밖 거부) |
| `sub_tag` | varchar(30) | 불가 |  | 세부태그 — 사전정의 목록만 |
| `body` | varchar(2000) | 가능 |  | 자유 본문(결-5 ㉯) — 저장 전 금지필드 검사(문①) |
| `screen_code` | varchar(40) | 가능 |  | 어느 화면에서 났나(자동) |
| `erp_version` | varchar(20) | 불가 |  | 어느 판인가(자동) |
| `status` | varchar(10) | 불가 | '접수' | 접수/전송중/전송완료/거부/답변도착/종결 |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `origin` | varchar(10) | 불가 | 'local' | local = 고객(자식계정) 문의 · hq = 본사가 먼저 보낸 안내(DB-144 · 작3 B-1) |
| `hq_status` | varchar(10) | 가능 |  | 본사 진행 상태(접수/처리중/보류/완료) — NULL = 본사 미착수 · status 와 다른 축(DB-145 · 작4 B-2) |
| `hq_status_at` | datetime(6) | 가능 |  | 본사가 그 상태로 바꾼 시각(UTC) — 뒤로 가는 반영을 막는 근거(DB-145 · 작4 B-2) |
| `purpose` | varchar(20) | 가능 |  | 본사 발신 종류(update/notice/promo/etc/event/billing) — NULL = 작3 이전에 내려온 옛 쪽지(종류를 모른다) · 고객 문의(origin=local)는 늘 NULL (DB-146 · 작3 T-1) |

### 4-12 메뉴 밖

#### `ai_conversations` — AI 대화 이력 + 학습 자산 축적

- 기본 키 `conv_id` · 인덱스 `tenant_id,user_id,created_at` / `intent,was_helpful` / `user_id`
- 외래 키 `user_id` → `users(user_id)` · ON DELETE CASCADE

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `conv_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `user_id` | varchar(36) | 불가 |  |  |
| `intent` | varchar(30) | 불가 | 'usage_question' | usage_question/functional_issue/remote_support |
| `user_message` | text | 불가 |  |  |
| `ai_response` | text | 가능 |  |  |
| `matched_article_ids` | varchar(500) | 가능 |  | KB 매칭된 article_id JSON 배열 |
| `confidence_score` | decimal(3,2) | 가능 |  | AI 확신도 0.00~1.00 |
| `was_helpful` | tinyint(1) | 가능 |  | NULL=미평가, 1=도움됨, 0=도움안됨 |
| `escalated_to_support` | tinyint(1) | 불가 | 0 |  |
| `led_to_kb_article` | tinyint(1) | 불가 | 0 | 이 대화로 KB 새 문서 생성됐는지 |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `ai_usage_logs`

- 기본 키 `usage_id` · 인덱스 `tenant_id,created_at` / `tenant_id,ym`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `usage_id` | bigint(20) · 자동 증가 | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `conv_id` | varchar(36) | 가능 |  |  |
| `ai_provider` | varchar(30) | 불가 | 'none' |  |
| `input_tokens` | int(11) | 불가 | 0 |  |
| `output_tokens` | int(11) | 불가 | 0 |  |
| `cached_tokens` | int(11) | 불가 | 0 |  |
| `total_tokens` | int(11) | 불가 | 0 |  |
| `cost_krw` | decimal(10,2) | 불가 | 0 |  |
| `charge_krw` | decimal(10,2) | 불가 | 0 |  |
| `charge_mode` | varchar(20) | 불가 | 'hitpan_pool' |  |
| `usage_type` | varchar(30) | 불가 | 'chat' |  |
| `ym` | char(7) | 불가 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `billing_invoices` — 구독 인보이스 — INSERT ONLY

- 기본 키 `invoice_id` · 유일 `tenant_id,invoice_no` · 인덱스 `tenant_id,status,issued_at` / `tenant_id,subscription_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `invoice_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `invoice_no` | varchar(40) | 불가 |  | 인보이스 번호 (HP-20260429-001) |
| `subscription_id` | varchar(36) | 가능 |  |  |
| `plan_code` | varchar(40) | 불가 |  |  |
| `plan_name` | varchar(80) | 불가 |  |  |
| `billing_period_start` | date | 불가 |  |  |
| `billing_period_end` | date | 불가 |  |  |
| `amount` | decimal(14,2) | 불가 |  | 공급가액 |
| `vat` | decimal(14,2) | 불가 |  | 부가세 |
| `total_amount` | decimal(14,2) | 불가 |  | 합계 |
| `status` | varchar(20) | 불가 | 'pending' | pending / paid / failed / refunded / cancelled |
| `issued_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `due_date` | date | 가능 |  |  |
| `paid_at` | datetime(6) | 가능 |  |  |
| `payment_method_id` | varchar(36) | 가능 |  | 결제 시 사용된 수단 |
| `provider` | varchar(20) | 가능 |  | toss / manual |
| `provider_payment_key` | varchar(120) | 가능 |  | 토스 paymentKey |
| `receipt_url` | varchar(500) | 가능 |  |  |
| `tax_invoice_issued` | tinyint(1) | 불가 | 0 |  |
| `tax_invoice_no` | varchar(40) | 가능 |  |  |
| `memo` | varchar(500) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `created_by` | varchar(60) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_by` | varchar(60) | 가능 |  |  |

#### `billing_payment_attempts` — 결제 시도 로그 — 감사·디버깅

- 기본 키 `attempt_id` · 인덱스 `tenant_id,invoice_id,attempted_at` / `tenant_id,status,attempted_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `attempt_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `invoice_id` | varchar(36) | 불가 |  |  |
| `payment_method_id` | varchar(36) | 가능 |  |  |
| `provider` | varchar(20) | 불가 |  |  |
| `attempted_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `status` | varchar(20) | 불가 |  | success / failed / pending |
| `error_code` | varchar(60) | 가능 |  |  |
| `error_message` | varchar(500) | 가능 |  |  |
| `provider_response_json` | longtext | 가능 |  | 토스 응답 원본 (디버깅용) |

#### `billing_payment_methods` — 결제수단 — 토스 빌링키 / 무통장입금

- 기본 키 `payment_method_id` · 인덱스 `tenant_id,is_active,is_default` / `tenant_id,provider`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `payment_method_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `provider` | varchar(20) | 불가 |  | toss / manual |
| `method_type` | varchar(20) | 불가 |  | card / bank_transfer |
| `provider_billing_key` | varbinary(512) | 가능 |  | 토스 빌링키 (AES-256 암호화) |
| `customer_key` | varchar(100) | 가능 |  | 토스 customerKey (테넌트별 고정) |
| `display_name` | varchar(120) | 불가 |  | 표시명 (예: 신한카드 ****1234) |
| `card_brand` | varchar(40) | 가능 |  |  |
| `card_last4` | varchar(4) | 가능 |  |  |
| `card_owner_type` | varchar(20) | 가능 |  | corporate / personal |
| `is_default` | tinyint(1) | 불가 | 0 |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `registered_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `last_used_at` | datetime(6) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `created_by` | varchar(60) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_by` | varchar(60) | 가능 |  |  |

#### `billing_settings` — 구독결제 운영 설정 — 본사 입금계좌·자동결제일·알림

- 기본 키 `setting_id` · 유일 `tenant_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `setting_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `head_office_bank` | varchar(60) | 가능 |  | 본사 입금 은행명 |
| `head_office_account` | varchar(60) | 가능 |  | 본사 입금 계좌번호 |
| `head_office_holder` | varchar(60) | 가능 |  | 본사 입금 예금주 |
| `auto_billing_day` | tinyint(4) | 불가 | 1 | 자동결제일 (1~28) |
| `grace_period_days` | tinyint(4) | 불가 | 7 | 연체 유예일 |
| `notify_email` | varchar(120) | 가능 |  | 결제 알림 이메일 |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_by` | varchar(60) | 가능 |  |  |

#### `billing_subscriptions` — 활성 구독 — 플랜·금액·다음 결제일

- 기본 키 `subscription_id` · 인덱스 `tenant_id,status` / `next_billing_date,status`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `subscription_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `plan_code` | varchar(40) | 불가 |  | starter / business / pro |
| `plan_name` | varchar(80) | 불가 |  |  |
| `monthly_amount` | decimal(14,2) | 불가 |  | 월 구독료 (VAT 별도) |
| `license_count` | int(11) | 불가 | 1 |  |
| `payment_method_id` | varchar(36) | 가능 |  | 연결된 결제수단 (NULL=미연결) |
| `started_at` | datetime(6) | 불가 |  |  |
| `next_billing_date` | date | 가능 |  | 다음 결제 예정일 |
| `expires_at` | datetime(6) | 가능 |  | 구독 만료일 |
| `status` | varchar(20) | 불가 | 'active' | active / past_due / cancelled / paused |
| `cancelled_at` | datetime(6) | 가능 |  |  |
| `cancel_reason` | varchar(255) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `collections` — 수금 — 거래처로부터 받은 돈 기록

- 기본 키 `collection_id` · 유일 `tenant_id,source_type,source_id` / `tenant_id,migrated_source_hash` · 인덱스 `tenant_id,partner_id` / `tenant_id,collection_date` / `tenant_id,is_active,collection_dateDESC`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `collection_id` | varchar(36) | 불가 |  | 수금 PK |
| `tenant_id` | varchar(36) | 불가 |  | 테넌트 ID |
| `partner_id` | varchar(36) | 불가 |  | 거래처 ID |
| `collection_date` | date | 불가 |  | 수금일 |
| `amount` | decimal(15,2) | 불가 |  | 수금액 |
| `collection_method` | varchar(20) | 불가 | 'cash' | 수금수단 (cash, bank_transfer, check, card, note) |
| `ref_doc_type` | varchar(30) | 가능 |  | 관련 문서유형 (delivery, tax_invoice 등) |
| `ref_doc_id` | varchar(36) | 가능 |  | 관련 문서 ID |
| `memo` | varchar(500) | 가능 |  | 비고 |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_by` | varchar(36) | 가능 |  |  |
| `source_type` | varchar(30) | 가능 |  | ???̱? ???? Ű?? - migration/manual |
| `source_id` | varchar(50) | 가능 |  | ???̱? ???? ?ĺ??? |
| `migrated_source_hash` | char(64) | 가능 |  | WS-11 축 2: SHA256 멱등 키 |

#### `hitpan_knowledge` — 히트판 AI 지식 자산 (우리가 만든 답변 DB)

- 기본 키 `article_id` · 인덱스 `category,is_public` / `title,question_keywords,content_markdown`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `article_id` | varchar(36) | 불가 |  |  |
| `category` | varchar(30) | 불가 |  | menu_guide/faq/error_fix/workflow/feature |
| `title` | varchar(200) | 불가 |  |  |
| `question_keywords` | varchar(500) | 가능 |  | 쉼표 구분 검색 키워드 |
| `content_markdown` | longtext | 불가 |  |  |
| `related_menu_url` | varchar(200) | 가능 |  | 클릭 시 이동할 메뉴 경로 |
| `source_file` | varchar(200) | 가능 |  | 관련 소스 파일 (AI 학습용) |
| `hit_count` | int(11) | 불가 | 0 |  |
| `usage_rating` | decimal(3,2) | 불가 | 0 | 평균 도움됨 점수 |
| `is_public` | tinyint(1) | 불가 | 1 |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `idempotency_keys` — Idempotency-Key 헤더 처리 캐시 (DESIGN_PRINCIPLES §5.3)

- 기본 키 `id` · 유일 `tenant_id,idempotency_key` · 인덱스 `expires_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `id` | bigint(20) unsigned · 자동 증가 | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `idempotency_key` | varchar(64) | 불가 |  |  |
| `endpoint` | varchar(128) | 불가 |  | METHOD + path, 예: POST /api/sales/tax-invoices |
| `request_hash` | char(64) | 불가 |  | SHA-256 of request body — 같은 키+다른 본문 차단 |
| `status_code` | int(11) | 불가 |  | 캐시된 HTTP 상태 코드 |
| `response_body` | mediumtext | 불가 |  | 캐시된 응답 JSON (민감 시 액션에서 SkipCacheBody) |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `expires_at` | datetime(6) | 불가 |  | TTL 24h, IdempotencyCleanupService가 1h 주기 정리 |

#### `local_company`

- 기본 키 `tenant_id` · 유일 `tenant_code`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `tenant_id` | varchar(36) | 불가 |  | tenants.tenant_id 와 동일값 박제 |
| `tenant_code` | varchar(20) | 불가 |  |  |
| `company_name` | varchar(100) | 불가 |  |  |
| `biz_no` | varchar(12) | 가능 |  |  |
| `ceo_name` | varchar(50) | 가능 |  |  |
| `biz_type` | varchar(50) | 가능 |  |  |
| `biz_item` | varchar(100) | 가능 |  |  |
| `tel` | varchar(20) | 가능 |  |  |
| `fax` | varchar(20) | 가능 |  |  |
| `address` | varchar(200) | 가능 |  |  |
| `address_detail` | varchar(200) | 가능 |  | 상세주소(동·호수 등). DB-85 — 기본주소와 분리 저장 |
| `zip_code` | varchar(10) | 가능 |  |  |
| `email` | varchar(100) | 가능 |  |  |
| `logo_url` | varchar(200) | 가능 |  |  |
| `seal_url` | varchar(200) | 가능 |  | 인장 이미지 경로. DB-85 — 거래명세서·견적서 출력용 |
| `header_url` | varchar(200) | 가능 |  | 출력 헤더 이미지 경로. DB-85 |
| `corp_no` | varchar(20) | 가능 |  |  |
| `regular_employee_count` | int(11) | 가능 |  | 상시근로자수. NULL=미정 — 자동계산 금지(연인원/가동일수, 사람이 확정). DB-95 |
| `business_entity_type` | varchar(20) | 가능 |  | 법인/개인 구분: corporate\|individual. NULL=미정. DB-95 |
| `employee_count_asof` | date | 가능 |  | 상시근로자수 기준일. 이 숫자가 언제 기준인지. DB-95 |
| `subsidiary_no` | varchar(20) | 가능 |  |  |
| `homepage` | varchar(200) | 가능 |  |  |
| `initial_date` | date | 가능 |  |  |
| `e_invoice_server` | varchar(100) | 가능 |  |  |
| `e_invoice_id` | varchar(100) | 가능 |  |  |
| `e_invoice_enabled` | tinyint(1) | 불가 | 0 |  |
| `tax_type` | varchar(20) | 불가 | 'taxable' |  |
| `fiscal_month` | int(11) | 불가 | 12 |  |
| `is_locked_from_landing` | tinyint(1) | 불가 | 0 | 랜딩 가입 자동 반영 잠금 |
| `bootstrap_at` | datetime | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `local_subscription`

- 기본 키 `tenant_id` · 인덱스 `status` / `reseller_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `tenant_id` | char(36) | 불가 |  |  |
| `subscription_tier` | varchar(20) | 불가 | 'basic' | basic / pro / enterprise |
| `status` | varchar(20) | 불가 | 'active' | active / suspended / trial / inactive |
| `trial_ends_at` | datetime | 가능 |  |  |
| `ai_mode` | varchar(20) | 불가 | 'hitpan_pool' | hitpan_pool / byok / hybrid |
| `ai_token_monthly_limit` | int(11) | 불가 | 100000 |  |
| `ai_token_extra` | int(11) | 불가 | 0 |  |
| `anthropic_api_key_encrypted` | varchar(512) | 가능 |  | BYOK 모드 AES-256 암호화 |
| `anthropic_api_key_last4` | varchar(8) | 가능 |  |  |
| `anthropic_key_status` | varchar(20) | 불가 | 'none' |  |
| `anthropic_key_saved_at` | datetime | 가능 |  | BYOK 키 저장 시각 (P0 봉합 2026-06-23: ChatbotService SaveApiKey/GetAiSettings 사용) |
| `anthropic_key_verified_at` | datetime | 가능 |  | BYOK 키 연결확인 시각 (P0 봉합 2026-06-23) |
| `openai_api_key_encrypted` | varchar(512) | 가능 |  | BYOK 챗GPT 키 AES-256 암호화 (DB-91) |
| `openai_api_key_last4` | varchar(8) | 가능 |  | 챗GPT 키 마지막 4자리 (UI 표시용) |
| `openai_key_status` | varchar(20) | 불가 | 'none' | none / valid / invalid / expired |
| `openai_key_saved_at` | datetime | 가능 |  | 챗GPT 키 저장 시각 |
| `openai_key_verified_at` | datetime | 가능 |  | 챗GPT 키 연결확인 시각 (실제 외부 호출 성공 시각) |
| `google_api_key_encrypted` | varchar(512) | 가능 |  | BYOK 제미나이 키 AES-256 암호화 (DB-91) |
| `google_api_key_last4` | varchar(8) | 가능 |  | 제미나이 키 마지막 4자리 (UI 표시용) |
| `google_key_status` | varchar(20) | 불가 | 'none' | none / valid / invalid / expired |
| `google_key_saved_at` | datetime | 가능 |  | 제미나이 키 저장 시각 |
| `google_key_verified_at` | datetime | 가능 |  | 제미나이 키 연결확인 시각 (실제 외부 호출 성공 시각) |
| `ai_provider` | varchar(20) | 불가 | 'anthropic' | 현재 사용 AI 공급자: anthropic(클로드AI) / openai(챗GPT) / google(제미나이) |
| `max_users` | tinyint(3) unsigned | 불가 | 5 | 기본 제공 총 계정 수 — 대표 포함(베이직 5 · 프로 8 · 본사가 보냄). 한도 = max_users + extra_accounts (DB-136) |
| `extra_device_slots` | int(11) | 불가 | 0 | 2026-10-05 폐기 · 읽지 않음(계정 과금 전환 · D-12 · DB-136). 본사가 보내면 받아 적기만 한다 |
| `extra_accounts` | int(11) | 불가 | 0 | 추가 구매 계정 수(본사가 보냄 · 10/5 작3 · DB-136) |
| `reseller_id` | varchar(36) | 가능 |  |  |
| `reseller_tier` | tinyint(3) unsigned | 불가 | 0 |  |
| `last_sync_at` | datetime(6) | 가능 |  | 백오피스→ERP 마지막 동기화 시각 |
| `sync_source` | varchar(64) | 불가 | 'bootstrap' |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `local_update_consents`

- 기본 키 `id` · 인덱스 `update_version`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `id` | bigint(20) · 자동 증가 | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  | 로컬 테넌트 식별자(local_company.tenant_id 와 동일값) |
| `user_id` | varchar(64) | 불가 |  | 동의한 ERP 로컬 사용자 식별자 |
| `update_version` | varchar(20) | 불가 |  | 동의 대상 업데이트 버전 |
| `action` | enum('approve','reject') | 불가 |  | 고리2 Y/N 동의 결과 |
| `consented_at` | datetime(3) | 불가 |  | 고객이 ERP에서 동의/거부한 시각 |
| `created_at` | datetime(3) | 불가 | current_timestamp(3) | 로컬 적재 시각 |

#### `local_update_status`

- 기본 키 `id` · 인덱스 `discovered_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `id` | bigint(20) · 자동 증가 | 불가 |  |  |
| `tenant_id` | varchar(36) | 가능 |  | 로컬 테넌트 식별자(local_company.tenant_id). 워치독 단일 테넌트라 NULL 허용 |
| `latest_version` | varchar(20) | 불가 |  | 워치독이 발견한 새버전(SemVer Major.Minor.Build) |
| `update_channel` | varchar(20) | 불가 | 'Major' | 업데이트 채널(Major/Normal/Emergency). 로그인 팝업은 Major 위주 |
| `consent_message` | text | 가능 |  | Major 동의 팝업 안내 문구(manifest.ConsentMessage) |
| `download_url` | varchar(500) | 가능 |  | manifest.DownloadUrl(참고용 — 적용은 워치독) |
| `requires_migration` | tinyint(1) | 불가 | 0 | DB 스키마 마이그 동반 여부(manifest.RequiresMigration) |
| `discovered_at` | datetime(3) | 불가 |  | 워치독이 새버전을 발견·적재한 시각 |
| `created_at` | datetime(3) | 불가 | current_timestamp(3) | 로컬 적재 시각 |

#### `schedules` — 통합 캘린더 일정 — 미팅/todo/리마인더/이슈

- 기본 키 `schedule_id` · 인덱스 `tenant_id,start_at` / `tenant_id,partner_id` / `tenant_id,participant_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `schedule_id` | varchar(36) | 불가 |  | 일정 PK |
| `tenant_id` | varchar(36) | 불가 |  | 테넌트 ID |
| `title` | varchar(200) | 불가 |  | 일정 제목 |
| `schedule_type` | varchar(30) | 불가 | 'issue' | meeting/todo/reminder/issue |
| `start_at` | datetime(6) | 불가 |  | 시작 시각 |
| `end_at` | datetime(6) | 가능 |  | 종료 시각 |
| `partner_id` | varchar(36) | 가능 |  | 거래처 연결 (선택) |
| `partner_name` | varchar(100) | 가능 |  | 거래처명 (조회 편의) |
| `participant_id` | varchar(36) | 가능 |  | 관련 직원 (선택) |
| `participant_name` | varchar(50) | 가능 |  | 관련 직원명 |
| `memo` | text | 가능 |  | 메모 |
| `is_completed` | tinyint(1) | 불가 | 0 | 완료 여부 |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_by` | varchar(36) | 가능 |  |  |

#### `sync_tokens` — [헌법 #5·#23] Sync 토큰 — SHA-256 해시만 저장, 회전 정책

- 기본 키 `token_id` · 유일 `token_hash` · 인덱스 `tenant_id,revoked_at,expires_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `token_id` | char(36) | 불가 |  | UUID |
| `tenant_id` | char(36) | 불가 |  | 테넌트 ID |
| `token_hash` | varchar(128) | 불가 |  | SHA-256 hash (평문 토큰 미저장) |
| `issued_at` | timestamp | 불가 | current_timestamp() | 발급 시각 |
| `expires_at` | timestamp | 불가 |  | 만료 시각 (issued_at + 24h) |
| `revoked_at` | timestamp | 가능 |  | 회수 시각 (회전 시 INSERT) |
| `last_used_at` | timestamp | 가능 |  | 마지막 사용 시각 |

#### `tenant_devices` — 테넌트 기기 목록 — 기기 대수 과금 + 접근 제어

- 기본 키 `device_id` · 유일 `tenant_id,fingerprint` / `tenant_id,hardware_id` / `main_pc_key` · 인덱스 `tenant_id,device_type,status` / `auth_key_hash` / `user_id`
- 외래 키 `user_id` → `users(user_id)` · ON DELETE SET NULL

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `device_id` | varchar(36) | 불가 |  | 기기 UUID (클라이언트 localStorage 저장) |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `user_id` | varchar(36) | 가능 |  | 최근 로그인 사용자 |
| `device_type` | varchar(10) | 불가 |  | pc / mobile / tablet |
| `device_name` | varchar(100) | 가능 |  | 기기 별명 (예: 홍길동 사무실 PC) |
| `fingerprint` | varchar(64) | 불가 |  | [옛 기기 호환 전용] 브라우저 환경해시(HFPv2-)·메인PC(MAINPC-). 새 기기는 hardware_id 로 잡는다 (DB-103 격하) |
| `hardware_id` | varchar(128) | 가능 |  | 장비넘버(하드웨어 식별값). 서버가 읽는 변하지 않는 값. NULL=아직 못 받은 옛 기기 (DB-103) |
| `ip_address` | varchar(50) | 가능 |  |  |
| `user_agent` | varchar(500) | 가능 |  |  |
| `status` | varchar(20) | 불가 | 'approved' | pending/approved/revoked |
| `auth_key_hash` | varchar(64) | 가능 |  | 기기 인증키 SHA-256 (원문 미저장). NULL=아직 발급 안 됨 (DB-88) |
| `auth_key_issued_at` | datetime(6) | 가능 |  | 인증키 발급 시각 (DB-88) |
| `registered_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `approved_by` | varchar(36) | 가능 |  |  |
| `approved_at` | datetime(6) | 가능 |  |  |
| `last_seen_at` | datetime(6) | 가능 |  |  |
| `revoked_at` | datetime(6) | 가능 |  |  |
| `revoked_reason` | varchar(200) | 가능 |  |  |
| `is_main_pc` | tinyint(1) | 불가 | 0 | 메인PC(히트판 본체·DB 보유) 여부. 회사당 1대 — DB 가 보장한다 (DB-120: main_pc_key + uq_tenant_main_pc). 코드도 함께 막는다 |
| `mainpc_sealed_key` | varbinary(1024) | 가능 |  | 메인PC 인증키 — TPM/DPAPI 로 그 PC 에 봉인된 상태. 원문 미저장. NULL=미등록 (DB-126) |
| `mainpc_key_issued_at` | datetime(6) | 가능 |  | 메인PC 인증키 발급(= 메인PC 등록·변경) 시각 (DB-126) |
| `main_pc_key` | char(36) · 계산 칸 | 가능 |  | 메인PC 1대 보장용 (DB-120). 메인PC 일 때만 tenant_id, 아니면 NULL |

#### `user_terms_consent` — 첫 로그인 약관 4건 강제 동의 INSERT ONLY (헌법 #24)

- 기본 키 `consent_id` · 인덱스 `tenant_id,user_id,terms_version` / `agreed_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `consent_id` | char(36) | 불가 |  | UUID |
| `tenant_id` | char(36) | 불가 |  |  |
| `user_id` | char(36) | 불가 |  |  |
| `terms_version` | varchar(20) | 불가 |  | v2.0.0 등 |
| `agree_service` | tinyint(1) | 불가 | 0 |  |
| `agree_privacy` | tinyint(1) | 불가 | 0 |  |
| `agree_subscription` | tinyint(1) | 불가 | 0 |  |
| `agree_data_ownership` | tinyint(1) | 불가 | 0 | 헌법 #22·#24 |
| `agree_marketing` | tinyint(1) | 가능 |  | 선택 |
| `agreed_at` | datetime(3) | 불가 |  |  |
| `client_ip` | varchar(45) | 불가 |  | IPv4/IPv6 |
| `user_agent` | varchar(500) | 가능 |  |  |

### 4-99 기능 본문에 안 나온 표 (ERP_기능정의서 §6-2 에서 하나씩 가름)

#### `__efmigrationshistory`

- 기본 키 `MigrationId`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `MigrationId` | varchar(150) | 불가 |  |  |
| `ProductVersion` | varchar(32) | 불가 |  |  |

#### `ai_export_consents` — 외부 AI 반출 동의 기록 — 존재=게이트 열림 · 0건=닫힘(fail-closed) · INSERT ONLY · 시드 0건 (DB-138 · 20261006작9)

- 기본 키 `id` · 인덱스 `tenant_id,agreed_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `id` | bigint(20) · 자동 증가 | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  | 동의 주체 테넌트(서버 게이트가 JWT 유래 tenant_id 로 조회 · 헌법 #2) |
| `terms_version` | varchar(50) | 불가 |  | 동의한 이용 안내(약관) 버전 — 법무 체계 확정 시 그 버전 체계를 그대로 쓴다 |
| `agreed_by` | varchar(64) | 불가 |  | 동의한 사용자 식별자(대표 계정) |
| `agreed_at` | datetime(6) | 불가 | current_timestamp(6) | 동의 시각 |
| `agreed_ip` | varchar(45) | 불가 | '' | 동의 당시 접속 IP(IPv6 수용 45자) |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) | 적재 시각 |

#### `common_codes` — ???? ?ڵ?

- 기본 키 `code_id` · 인덱스 `tenant_id,code_group`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `code_id` | char(36) | 불가 |  |  |
| `tenant_id` | char(36) | 가능 |  | NULL=?ý??? ???? |
| `code_group` | varchar(30) | 불가 |  |  |
| `code_value` | varchar(30) | 불가 |  |  |
| `code_label` | varchar(50) | 불가 |  |  |
| `sort_order` | smallint(6) | 불가 | 0 |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `created_at` | datetime | 불가 | current_timestamp() |  |

#### `custom_order_specs` — 맞춤 가구 주문 사양

- 기본 키 `spec_id` · 인덱스 `tenant_id,order_id` / `order_id`
- 외래 키 `order_id` → `sales_orders(order_id)`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `spec_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `order_id` | varchar(36) | 불가 |  |  |
| `order_item_id` | varchar(36) | 가능 |  |  |
| `width_mm` | int(11) | 가능 |  |  |
| `height_mm` | int(11) | 가능 |  |  |
| `depth_mm` | int(11) | 가능 |  |  |
| `wood_type` | varchar(50) | 가능 |  | oak/walnut/pine 등 |
| `color_code` | varchar(30) | 가능 |  |  |
| `finish_type` | varchar(30) | 가능 |  | matte/glossy/satin |
| `drawing_url` | varchar(500) | 가능 |  | 도면 파일 |
| `special_requirements` | text | 가능 |  |  |
| `customer_signature_hash` | varchar(100) | 가능 |  |  |
| `revision_no` | int(11) | 불가 | 1 |  |
| `status` | varchar(20) | 불가 | 'confirmed' | draft/confirmed/changed/cancelled |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `delivery_tracking` — POTHER.DELIVERY 배송 추적 (WS-11 축 5)

- 기본 키 `tracking_id` · 유일 `tenant_id,migrated_source_hash` · 인덱스 `tenant_id,delivery_date` / `tenant_id,partner_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `tracking_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `delivery_date` | date | 불가 |  |  |
| `partner_id` | varchar(36) | 가능 |  | 배송 대상 |
| `address` | varchar(300) | 가능 |  |  |
| `status` | varchar(30) | 불가 | 'pending' | pending/shipped/delivered/canceled |
| `memo` | varchar(500) | 가능 |  |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `migrated_source_hash` | char(64) | 가능 |  | WS-11 축 2: SHA256 멱등 키 |

#### `document_conversions`

- 기본 키 `conversion_id` · 인덱스 `tenant_id,source_type,source_id` / `tenant_id,target_type,target_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `conversion_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `source_type` | varchar(30) | 불가 |  |  |
| `source_id` | varchar(36) | 불가 |  |  |
| `source_no` | varchar(30) | 가능 |  |  |
| `target_type` | varchar(30) | 불가 |  |  |
| `target_id` | varchar(36) | 불가 |  |  |
| `target_no` | varchar(30) | 가능 |  |  |
| `converted_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `converted_by` | varchar(36) | 가능 |  |  |

#### `etax_send_history`

- 기본 키 `history_id` · 인덱스 `tenant_id,tax_invoice_id` / `tenant_id,status,created_atDESC` / `tenant_id,sent_atDESC` / `asp_provider,asp_transaction_id` / `tax_invoice_id`
- 외래 키 `tax_invoice_id` → `tax_invoices(invoice_id)` · ON DELETE CASCADE

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `history_id` | char(36) | 불가 |  |  |
| `tenant_id` | char(36) | 불가 |  |  |
| `tax_invoice_id` | char(36) | 불가 |  |  |
| `issue_date` | date | 가능 |  |  |
| `sent_at` | datetime | 가능 |  |  |
| `nts_read_date` | date | 가능 |  |  |
| `nts_report_date` | date | 가능 |  |  |
| `nts_approval_no` | varchar(50) | 가능 |  |  |
| `nts_response_code` | varchar(20) | 가능 |  |  |
| `nts_response_message` | varchar(500) | 가능 |  |  |
| `asp_provider` | varchar(20) | 가능 |  |  |
| `asp_transaction_id` | varchar(100) | 가능 |  |  |
| `status` | enum('legacy','pending','sent','approved','rejected','failed','canceled') | 불가 | 'pending' |  |
| `attempt_no` | tinyint(3) unsigned | 불가 | 1 |  |
| `is_retry` | tinyint(1) | 불가 | 0 |  |
| `raw_request` | longtext | 가능 |  |  |
| `raw_response_encrypted` | varbinary(4096) | 가능 |  |  |
| `created_by` | char(36) | 가능 |  |  |
| `created_at` | datetime | 불가 | current_timestamp() |  |
| `updated_at` | datetime | 불가 | current_timestamp() |  |

#### `evaluations`

- 기본 키 `eval_id` · 인덱스 `tenant_id,employee_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `eval_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `employee_id` | varchar(36) | 불가 |  |  |
| `eval_period` | varchar(20) | 불가 |  | 2025-H1, 2025-H2 ?? |
| `eval_grade` | varchar(5) | 불가 |  | A+/A/B+/B/C ?? |
| `score` | decimal(5,2) | 가능 |  | ????(0~100) |
| `evaluator_id` | varchar(36) | 가능 |  | ?????? employee_id |
| `comment` | varchar(500) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `events` — POTHER.CALENDAR 일정/달력 (WS-11 축 5)

- 기본 키 `event_id` · 유일 `tenant_id,migrated_source_hash` · 인덱스 `tenant_id,event_date`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `event_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `event_date` | date | 불가 |  |  |
| `title` | varchar(200) | 불가 |  |  |
| `memo` | varchar(1000) | 가능 |  |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `migrated_source_hash` | char(64) | 가능 |  | WS-11 축 2: SHA256 멱등 키 |

#### `geocoding_settings`

- 기본 키 `tenant_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `tenant_id` | varchar(36) | 불가 |  |  |
| `provider` | varchar(30) | 불가 | 'kakao' |  |
| `api_key_enc` | varbinary(512) | 가능 |  |  |
| `is_active` | tinyint(1) | 불가 | 0 |  |
| `last_test_at` | datetime | 가능 |  |  |
| `last_test_result` | varchar(20) | 가능 |  |  |
| `last_test_error` | text | 가능 |  |  |
| `created_at` | datetime | 불가 | current_timestamp() |  |
| `updated_at` | datetime | 불가 | current_timestamp() |  |

#### `haccp_logs` — HACCP 일일 점검 로그 — INSERT ONLY

- 기본 키 `haccp_id` · 인덱스 `tenant_id,check_date` / `tenant_id,check_type`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `haccp_id` | bigint(20) · 자동 증가 | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `check_date` | date | 불가 |  |  |
| `check_type` | varchar(30) | 불가 |  | temperature/cleanliness/pest/cross_contamination |
| `check_location` | varchar(50) | 가능 |  |  |
| `check_value` | varchar(50) | 가능 |  |  |
| `pass_fail` | varchar(10) | 불가 | 'pass' |  |
| `checker_employee_id` | varchar(36) | 가능 |  |  |
| `memo` | varchar(500) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `inventory_lots` — 식품 로트 관리 (유통기한·원산지·HACCP)

- 기본 키 `lot_id` · 유일 `tenant_id,lot_no` · 인덱스 `tenant_id,item_id` / `tenant_id,expiry_date,status` / `item_id`
- 외래 키 `item_id` → `items(item_id)`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `lot_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `item_id` | varchar(36) | 불가 |  |  |
| `warehouse_id` | varchar(36) | 불가 |  |  |
| `lot_no` | varchar(50) | 불가 |  |  |
| `manufacture_date` | date | 불가 |  |  |
| `expiry_date` | date | 불가 |  |  |
| `initial_qty` | decimal(15,3) | 불가 |  |  |
| `current_qty` | decimal(15,3) | 불가 |  |  |
| `origin_country` | varchar(30) | 가능 | 'KR' |  |
| `supplier_partner_id` | varchar(36) | 가능 |  |  |
| `status` | varchar(20) | 불가 | 'active' | active/expired/depleted/recalled |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `ledger_balance_snapshot`

- 기본 키 `snapshot_id` · 유일 `tenant_id,year_month,account_code` · 인덱스 `tenant_id` / `tenant_id,year_month`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `snapshot_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `year_month` | char(6) | 불가 |  | YYYYMM |
| `account_code` | varchar(40) | 불가 |  |  |
| `ending_balance` | decimal(15,2) | 불가 | 0 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `local_update_apply_status`

- 기본 키 `id` · 유일 `applied_version` · 인덱스 `applied_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `id` | bigint(20) · 자동 증가 | 불가 |  |  |
| `tenant_id` | varchar(36) | 가능 |  | 로컬 테넌트 식별자(local_company.tenant_id). 워치독 단일 테넌트라 NULL 허용 |
| `applied_version` | varchar(20) | 불가 |  | 적용 시도한 버전(SemVer Major.Minor.Build). 멱등키 — 버전당 1행 UPSERT |
| `result` | varchar(20) | 불가 |  | 적용 결과: success\|rolled_back\|rollback_failed\|blocked(마이그게이트 차단 등) |
| `detail` | text | 가능 |  | 실패 사유·CS 안내 등 상세(선택) |
| `applied_at` | datetime(3) | 불가 |  | 적용 완료/실패 확정 시각 |
| `created_at` | datetime(3) | 불가 | current_timestamp(3) | 로컬 적재 시각 |

#### `local_update_attempts`

- 기본 키 `id` · 유일 `consent_id` · 인덱스 `update_version,consent_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `id` | bigint(20) · 자동 증가 | 불가 |  |  |
| `consent_id` | bigint(20) | 불가 |  | 이 시도를 연 [예](local_update_consents.id) — 한 [예] = 한 시도 |
| `update_version` | varchar(20) | 불가 |  | 시도한 버전(local_update_consents.update_version 과 같은 형) |
| `result` | varchar(20) | 불가 |  | in_progress\|success\|blocked\|rolled_back\|rollback_failed\|failed |
| `detail` | text | 가능 |  | 워치독 고정 문구 머리(ERP 판정용 · 화면 비노출) |
| `started_at` | datetime(3) | 불가 |  | 시작 시각(DB NOW(3)) — 진행 중 경과는 이 칸 |
| `ended_at` | datetime(3) | 가능 |  | 끝난 시각(DB NOW(3)) · NULL=진행 중 |
| `created_at` | datetime(3) | 불가 | current_timestamp(3) | 로컬 적재 시각 |

#### `material_price_history` — 원자재 단가 월별 변동 이력 (반도체 등락 추적)

- 기본 키 `history_id` · 유일 `tenant_id,item_id,ym` · 인덱스 `tenant_id,item_id` / `item_id`
- 외래 키 `item_id` → `items(item_id)`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `history_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `item_id` | varchar(36) | 불가 |  |  |
| `ym` | varchar(7) | 불가 |  | YYYY-MM |
| `avg_price` | decimal(15,2) | 불가 |  |  |
| `min_price` | decimal(15,2) | 가능 |  |  |
| `max_price` | decimal(15,2) | 가능 |  |  |
| `change_rate` | decimal(6,2) | 가능 |  | 전월 대비 변동률(%) |
| `source` | varchar(30) | 가능 | 'auto' | auto/manual/market_feed |
| `memo` | varchar(500) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `migration_errors`

- 기본 키 `error_id` · 인덱스 `job_id,error_severity,occurred_at` / `tenant_id` / `is_resolved,occurred_at` / `job_id,error_severity,occurred_atDESC`
- 외래 키 `job_id` → `migration_jobs(job_id)` · ON DELETE CASCADE

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `error_id` | char(36) | 불가 |  |  |
| `job_id` | char(36) | 불가 |  |  |
| `tenant_id` | char(36) | 불가 |  |  |
| `checkpoint_id` | char(36) | 가능 |  |  |
| `mdb_file` | varchar(50) | 불가 |  |  |
| `table_name` | varchar(50) | 불가 |  |  |
| `row_pk_value` | longtext | 가능 |  |  |
| `row_offset` | int(10) unsigned | 가능 |  |  |
| `error_type` | enum('encoding','fk_missing','duplicate','schema','constraint','timeout','other') | 불가 |  |  |
| `error_severity` | enum('warning','error','critical') | 불가 | 'error' |  |
| `error_code` | varchar(20) | 가능 |  |  |
| `error_message` | longblob | 불가 |  |  |
| `error_detail` | longblob | 가능 |  |  |
| `raw_data` | longblob | 가능 |  | AES-256-CBC ??ȣȭ ???̱? ???? row ???? (???? #5) |
| `is_resolved` | tinyint(3) unsigned | 가능 | 0 |  |
| `resolved_at` | datetime | 가능 |  |  |
| `resolved_by` | char(36) | 가능 |  |  |
| `resolution_note` | text | 가능 |  |  |
| `occurred_at` | datetime | 불가 |  |  |
| `created_at` | datetime | 불가 | current_timestamp() |  |

#### `mold_assets` — 플라스틱 사출 금형 자산 관리

- 기본 키 `mold_id` · 유일 `tenant_id,mold_code` · 인덱스 `tenant_id,product_item_id` / `product_item_id`
- 외래 키 `product_item_id` → `items(item_id)`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `mold_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `mold_code` | varchar(30) | 불가 |  |  |
| `mold_name` | varchar(100) | 불가 |  |  |
| `product_item_id` | varchar(36) | 불가 |  | 생산 대상 완제품 |
| `supplier_partner_id` | varchar(36) | 가능 |  | 금형 제작업체 |
| `acquisition_date` | date | 불가 |  |  |
| `acquisition_cost` | decimal(15,2) | 불가 |  |  |
| `max_shots` | int(11) | 불가 | 1000000 |  |
| `current_shots` | int(11) | 불가 | 0 |  |
| `cycle_time_sec` | int(11) | 불가 | 30 |  |
| `status` | varchar(20) | 불가 | 'active' | active/maintenance/retired |
| `customer_prepaid_amount` | decimal(15,2) | 불가 | 0 | 고객 선불 금형비 |
| `amortization_per_unit` | decimal(10,2) | 불가 | 0 | 제품당 상각액 |
| `amortized_cumulative` | decimal(15,2) | 불가 | 0 |  |
| `memo` | varchar(500) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `mold_production_log` — 금형별 생산 실적 (샷 카운트 누적) — INSERT ONLY

- 기본 키 `log_id` · 인덱스 `tenant_id,mold_id` / `tenant_id,production_date` / `mold_id`
- 외래 키 `mold_id` → `mold_assets(mold_id)`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `log_id` | bigint(20) · 자동 증가 | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `mold_id` | varchar(36) | 불가 |  |  |
| `production_date` | date | 불가 |  |  |
| `shot_count` | int(11) | 불가 |  |  |
| `good_count` | int(11) | 불가 |  |  |
| `defect_count` | int(11) | 불가 | 0 |  |
| `source_type` | varchar(30) | 가능 | 'production' |  |
| `source_id` | varchar(36) | 가능 |  |  |
| `memo` | varchar(200) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `schema_migrations`

- 기본 키 `id` · 유일 `migration_id` · 인덱스 `applied_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `id` | bigint(20) · 자동 증가 | 불가 |  |  |
| `migration_id` | varchar(100) | 불가 |  | 적용된 마이그 식별자(예: "DB-84"). MigrationRunner 가 파일명에서 추출 |
| `app_version` | varchar(20) | 가능 |  | 이 마이그를 적용한 앱 버전(SemVer). 수동 적용 시 NULL |
| `checksum` | varchar(64) | 가능 |  | 마이그 .sql 내용의 SHA-256(무결성). 미산출 시 NULL |
| `success` | tinyint(1) | 불가 | 1 | 적용 성공 여부. 1=성공(skip 대상), 0=실패(재적용 대상) |
| `applied_at` | datetime(3) | 불가 | current_timestamp(3) | 적용 시각 |

#### `service_tickets` — POTHER.DOCAS AS 티켓 (WS-11 축 5)

- 기본 키 `ticket_id` · 유일 `tenant_id,migrated_source_hash` · 인덱스 `tenant_id,service_date` / `tenant_id,partner_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `ticket_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `service_date` | date | 불가 |  |  |
| `partner_id` | varchar(36) | 가능 |  | 대상 업체 |
| `item_id` | varchar(36) | 가능 |  | 대상 상품 |
| `problem_desc` | varchar(1000) | 가능 |  | AS 접수 내용 |
| `fix_desc` | varchar(1000) | 가능 |  | AS 처리 내용 |
| `fee` | decimal(15,2) | 불가 | 0 |  |
| `memo` | varchar(500) | 가능 |  |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `migrated_source_hash` | char(64) | 가능 |  | WS-11 축 2: SHA256 멱등 키 |

#### `status_history`

- 기본 키 `id` · 인덱스 `changed_by` / `table_name,record_id` / `changed_at` / `tenant_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `table_name` | varchar(50) | 불가 |  | ???? ???̺??? |
| `record_id` | varchar(36) | 불가 |  | ???? ???ڵ? ID |
| `from_status` | varchar(50) | 가능 |  |  |
| `to_status` | varchar(50) | 불가 |  |  |
| `changed_by` | varchar(36) | 불가 |  |  |
| `changed_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `reason` | varchar(500) | 가능 |  |  |
| `ip_address` | varchar(45) | 가능 |  |  |

#### `tax_invoice_items`

- 기본 키 `tax_invoice_item_id` · 유일 `invoice_id,line_no` · 인덱스 `tenant_id`
- 외래 키 `invoice_id` → `tax_invoices(invoice_id)` · ON DELETE CASCADE

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `tax_invoice_item_id` | varchar(36) | 불가 |  |  |
| `invoice_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `line_no` | smallint(6) | 불가 |  |  |
| `item_name` | varchar(100) | 불가 |  |  |
| `quantity` | decimal(15,2) | 불가 | 0 |  |
| `unit_price` | decimal(15,2) | 불가 | 0 |  |
| `supply_amount` | decimal(15,2) | 불가 | 0 |  |
| `vat_amount` | decimal(15,2) | 불가 | 0 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `tenant_devices_snapshot` — [헌법 #18·#22] 백오피스 Pull 복사본 — 3개 컬럼만

- 기본 키 `snapshot_id` · 유일 `tenant_id,device_id` · 인덱스 `tenant_id,synced_at` / `synced_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `snapshot_id` | char(36) | 불가 |  | UUID |
| `tenant_id` | char(36) | 불가 |  | 테넌트 ID |
| `device_id` | char(36) | 불가 |  | 기기 ID (원본 tenant_devices 참조) |
| `device_name` | varchar(100) | 가능 |  | 기기명 |
| `registered_at` | timestamp | 불가 |  | 등록일 |
| `synced_at` | timestamp | 불가 | current_timestamp() | 마지막 Pull 시각 |

#### `tenant_employees_snapshot` — [헌법 #18·#22] 백오피스 Pull 복사본 — 5개 컬럼만. 업무 데이터 절대 금지

- 기본 키 `snapshot_id` · 유일 `tenant_id,employee_id` · 인덱스 `tenant_id,synced_at` / `synced_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `snapshot_id` | char(36) | 불가 |  | UUID |
| `tenant_id` | char(36) | 불가 |  | 테넌트 ID (원본 tenants.tenant_id 참조) |
| `employee_id` | char(36) | 불가 |  | 직원 ID (원본 employees.employee_id 참조) |
| `name` | varchar(50) | 불가 |  | 이름 |
| `email` | varchar(100) | 불가 |  | 이메일 |
| `position` | varchar(30) | 가능 |  | 직급 |
| `is_active` | tinyint(1) | 불가 | 1 | 재직여부 |
| `synced_at` | timestamp | 불가 | current_timestamp() | 마지막 Pull 시각 |

#### `work_in_process` — 재공품 (재단→조립→도장 3단계)

- 기본 키 `wip_id` · 인덱스 `tenant_id,stage` / `tenant_id,item_id` / `item_id`
- 외래 키 `item_id` → `items(item_id)`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `wip_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `order_item_id` | varchar(36) | 가능 |  |  |
| `item_id` | varchar(36) | 불가 |  |  |
| `stage` | varchar(20) | 불가 |  | cut/assemble/paint/finished |
| `qty` | decimal(15,3) | 불가 |  |  |
| `started_at` | datetime(6) | 가능 |  |  |
| `completed_at` | datetime(6) | 가능 |  |  |
| `operator_employee_id` | varchar(36) | 가능 |  |  |
| `memo` | varchar(200) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
