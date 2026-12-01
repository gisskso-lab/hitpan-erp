# DB 설계서 · ERD — 백오피스

> 세움 PM 브라운킴 · 2026-12-01 · 상태 🟡 2판([4] 독립 검증 조건부 — 표 · 칸 · 열쇠 전부 일치 · 점선은 이 판에서 고침) · 대표 지시 「설계에 데이터베이스 ERD도 추가」
> 재료 = `installer/backoffice/*.sql` 16개를 **번호 순으로 접어**(만들기 → 칸 더하기) 기계로 풀었다. MySQL 8(ERP 는 MariaDB). 바닥 main `eb05fe48`.
> 🟢 고침([4] 검증 2026-12-01): 회사 칸(`tenant_id`)을 통째로 뺀 그림이라 표들이 외딴섬이었다 → 점선으로 그렸다 · CS / 지식 / 결제 이음 5 를 더했다.
> 🔴 **한계** — 파일을 접은 값이다. 운영 DB 와 맞대어 보지 않았다(운영은 읽기 전용 · 이번에는 접속 0). 저장 프로시저 꼴로 감싼 칸 더하기는 안 잡힐 수 있다.
> 닿는 기능 번호 = 전수조사 대장 C 의 `REQ-B-` 줄에 표 이름이 나온 것(= `FN-B-`).

## §1 숫자

| 칸 | 값 |
|---|---|
| 표 | **41** |
| 칸 | **491** |
| 외래 키(DB 가 강제) | 10 |
| 이름으로 이은 관계(코드가 지킴 · DB 강제 아님) | 21 |
| 유일 키 | 18 |
| 보조 인덱스 | 74 |
| 코드에 쓰는 문장이 없는 표 | 3 |
| 코드에 읽는 문장이 없는 표 | 6 |
| 둘 다 없는 표 | 1 |

## §2 ERD — 묶음마다 (그림)

굵은 선(`||--o{`) = DB 외래 키 · 점선(`||..o{`) = 칸 이름으로 이은 것(DB 가 강제하지 않는다). 그림에는 열쇠 칸만 넣었다. 다른 묶음의 표로 가는 선은 그 표 이름만 보인다.

### 2-A 운영 기반 (로그인 · 권한 · 결재 · 감사 · 메일) (표 8)

```mermaid
erDiagram
  resellers ||--o{ bo_users : "reseller_id"
  bo_users ||--o{ bo_user_mfa : "user_id"
  platforms {
    varchar platform_id PK
  }
  platform_admins {
    char admin_id PK
  }
  bo_users {
    char user_id PK
    char reseller_id FK
  }
  bo_user_mfa {
    char user_id PK
  }
  bo_permissions {
    varchar permission_key PK
  }
  bo_audit_log {
    bigint log_id PK
  }
  bo_approval_queue {
    bigint approval_id PK
  }
  bo_email_send_history {
    varchar send_id PK
  }
```

### 2-B 고객 (가입 · 테넌트 · 결제 · 알림) (표 6)

```mermaid
erDiagram
  resellers ||--o{ tenants : "reseller_id"
  platforms ||..o{ tenants : "platform_id"
  tenants ||--o{ landing_signups : "tenant_id"
  tenants ||..o{ tenant_etax_settings : "tenant_id"
  tenants ||..o{ webhook_outbox : "tenant_id"
  landing_signups ||..o{ tenant_payments : "signup_token"
  tenants {
    varchar tenant_id PK
    varchar platform_id FK
    varchar reseller_id FK
  }
  landing_signups {
    bigint signup_id PK
    varchar tenant_id FK
  }
  tenant_etax_settings {
    varchar tenant_id PK
  }
  webhook_outbox {
    bigint outbox_id PK
    char tenant_id FK
  }
  beta_signups {
    varchar signup_id PK
  }
  tenant_payments {
    char payment_id PK
    varchar signup_token FK
  }
```

### 2-C 시리얼 · 설치 · 기기 · 업데이트 · 도메인 (표 6)

```mermaid
erDiagram
  tenants ||..o{ tenant_domains : "tenant_id"
  tenants ||..o{ serial_verify_attempts : "tenant_id"
  tenants ||--o{ tenant_devices : "tenant_id"
  tenants ||..o{ tenant_update_history : "tenant_id"
  tenants ||..o{ tenant_update_state : "tenant_id"
  tenant_domains {
    bigint domain_id PK
    char tenant_id FK
  }
  serial_verify_attempts {
    bigint attempt_id PK
    varchar tenant_id FK
  }
  serial_verify_locks {
    bigint lock_id PK
  }
  tenant_devices {
    varchar device_id PK
    varchar tenant_id FK
  }
  tenant_update_history {
    bigint history_id PK
    varchar tenant_id FK
  }
  tenant_update_state {
    varchar tenant_id_hash PK
    varchar tenant_id FK
  }
```

### 2-D 요금 · 프로모션 (표 6)

```mermaid
erDiagram
  tenants ||..o{ tenant_rewards : "tenant_id"
  promotions_legacy ||--o{ promotion_usages : "promotion_id"
  tenants ||..o{ promotion_usages : "tenant_id"
  promotions {
    varchar promotion_id PK
  }
  pricing_plans {
    varchar plan_id PK
  }
  pricing_history {
    bigint history_id PK
  }
  tenant_rewards {
    bigint reward_id PK
    varchar tenant_id FK
  }
  promotions_legacy {
    bigint promotion_id PK
  }
  promotion_usages {
    bigint usage_id PK
    bigint promotion_id FK
    char tenant_id FK
  }
```

### 2-E 대리점 (표 6)

```mermaid
erDiagram
  resellers ||--o{ reseller_accounts : "reseller_id"
  resellers ||--o{ reseller_serials : "reseller_id"
  resellers ||--o{ reseller_settlements : "reseller_id"
  reseller_settlements ||--o{ reseller_settlement_lines : "settlement_id"
  tenants ||..o{ reseller_settlement_lines : "tenant_id"
  resellers {
    char reseller_id PK
  }
  reseller_accounts {
    char account_id PK
    char reseller_id FK
  }
  reseller_applications {
    char application_id PK
  }
  reseller_serials {
    bigint serial_id PK
    char reseller_id FK
  }
  reseller_settlements {
    bigint settlement_id PK
    char reseller_id FK
  }
  reseller_settlement_lines {
    bigint line_id PK
    bigint settlement_id FK
    char tenant_id FK
  }
```

### 2-F 고객지원 · 지식 문서 (표 9)

```mermaid
erDiagram
  resellers ||..o{ bo_cs_tickets : "reseller_id"
  bo_kb_docs ||..o{ bo_cs_tickets : "kb_doc_id"
  tenants ||..o{ bo_cs_tickets : "tenant_id"
  bo_cs_tickets ||..o{ bo_cs_ticket_logs : "ticket_id"
  bo_cs_tickets ||..o{ bo_cs_replies : "ticket_id"
  tenants ||..o{ bo_cs_replies : "tenant_id"
  bo_cs_tickets ||..o{ bo_kb_docs : "source_ticket_id"
  bo_kb_docs ||..o{ bo_kb_doc_logs : "doc_id"
  tenants ||..o{ bo_ai_export_consents : "tenant_id"
  tenants ||..o{ bo_cs_outbound : "tenant_id"
  bo_cs_tickets {
    bigint id PK
    varchar tenant_id FK
    varchar reseller_id FK
    bigint kb_doc_id FK
  }
  bo_cs_ticket_logs {
    bigint id PK
    bigint ticket_id FK
  }
  bo_cs_replies {
    varchar reply_id PK
    bigint ticket_id FK
    varchar tenant_id FK
  }
  bo_cs_reject_logs {
    bigint id PK
  }
  bo_kb_docs {
    bigint doc_id PK
    bigint source_ticket_id FK
  }
  bo_kb_doc_logs {
    bigint id PK
    bigint doc_id FK
  }
  bo_ai_export_consents {
    bigint id PK
    varchar tenant_id FK
  }
  bo_cs_outbound {
    varchar outbound_id PK
    varchar tenant_id FK
  }
  bo_cs_retention_policy {
    tinyint policy_id PK
  }
```

## §3 표 목록 — 쓰는 쪽 · 읽는 쪽 · 닿는 기능

쓰는 쪽 · 읽는 쪽 = 코드에서 `INSERT · REPLACE · UPDATE · DELETE · TRUNCATE` / `FROM · JOIN` 뒤에 그 표 이름이 오는 파일(시험 제외). 문자열을 이어 만든 문장 · 자료 묶음 적재(임시 표 경유)는 안 잡힐 수 있다.

### 3-A 운영 기반 (로그인 · 권한 · 결재 · 감사 · 메일)

| 표 | 칸 | 쓰는 쪽 | 읽는 쪽 | 닿는 기능 |
|---|---|---|---|---|
| `bo_approval_queue` | 15 | `OwnerApprovalController` · `OwnerBoUsersController` | `OwnerApprovalController` | 006 · 007 |
| `bo_audit_log` | 11 | `BoAuditService` · `CsAdminController` · `SignupsAdminController` | **없음** | 010 · 025 · 080 |
| `bo_email_send_history` | 9 | `EmailSender` | **없음** | 085 |
| `bo_permissions` | 7 | `BoPermissionService` | `BoPermissionService` | 005 |
| `bo_user_mfa` | 8 | `OwnerMfaController` | `OwnerMfaController` | 008 |
| `bo_users` | 11 | `OwnerApprovalController` · `OwnerBoUsersController` | `BoLiveAccountReader` · `OwnerBoUsersController` | 004 · 006 · 007 |
| `platform_admins` | 10 | **없음** | `BackofficeAuthController` · `BoLiveAccountReader` | 001 · 004 |
| `platforms` | 8 | **없음** | **없음** | — |

### 3-B 고객 (가입 · 테넌트 · 결제 · 알림)

| 표 | 칸 | 쓰는 쪽 | 읽는 쪽 | 닿는 기능 |
|---|---|---|---|---|
| `beta_signups` | 10 | `LandingPublicController` | **없음** | 016 |
| `landing_signups` | 14 | `LandingSignupController` · `SignupsAdminController` · `TenantsAdminController` | `DeviceRegistrationController` · `DomainAliasService` · `InstallerBootstrapController` · `LandingPublicController` · `LandingSignupController` · `ResellerSettlementCalculator` 외 3 | 014 · 015 · 020 · 021 · 022 · 024 · 025 · 027 · 037 · 040 |
| `tenant_etax_settings` | 12 | `TenantsAdminController` | **없음** | — |
| `tenant_payments` | 12 | `TenantsAdminController` · `TossPaymentsController` | `ResellerSettlementCalculator` · `TenantsAdminController` | 019 · 027 |
| `tenants` | 35 | `LandingSignupController` · `SerialVerifyController` · `SignupsAdminController` · `TelemetryController` · `TenantsAdminController` | `CsAdminController` · `CsInboundController` · `DeviceRegistrationController` · `DomainAliasService` · `InstallerBootstrapController` · `LandingPublicController` 외 11 | 014 · 015 · 020 · 021 · 022 · 023 · 025 · 026 · 027 · 028 · 029 · 033 · 034 · 035 외 10 |
| `webhook_outbox` | 13 | `SignupsAdminController` · `WebhookAdminController` · `WebhookDispatcher` · `WebhookOutboundService` | `WebhookAdminController` · `WebhookDispatcher` | 025 · 028 · 031 · 032 |

### 3-C 시리얼 · 설치 · 기기 · 업데이트 · 도메인

| 표 | 칸 | 쓰는 쪽 | 읽는 쪽 | 닿는 기능 |
|---|---|---|---|---|
| `serial_verify_attempts` | 7 | `InstallerBootstrapController` · `SerialVerifyController` · `TenantsAdminController` | `TenantInstallStateReader` | 026 · 037 · 042 |
| `serial_verify_locks` | 10 | `InstallerBootstrapController` · `SerialVerifyController` | `InstallerBootstrapController` · `SerialVerifyController` | 038 · 042 · 043 |
| `tenant_devices` | 18 | `DeviceRegistrationController` · `TenantsAdminController` | `DeviceRegistrationController` | 035 · 044 |
| `tenant_domains` | 11 | `SignupsAdminController` · `TenantDomainController` | `TenantDomainController` | 025 · 050 |
| `tenant_update_history` | 10 | `TelemetryController` | `TelemetryController` | 045 |
| `tenant_update_state` | 9 | `TelemetryController` | `TenantInstallStateReader` | 026 · 045 |

### 3-D 요금 · 프로모션

| 표 | 칸 | 쓰는 쪽 | 읽는 쪽 | 닿는 기능 |
|---|---|---|---|---|
| `pricing_history` | 10 | `PricingAdminController` | `PricingAdminController` | 051 · 052 |
| `pricing_plans` | 17 | `PricingAdminController` | `DeviceRegistrationController` · `LandingPublicController` · `PricingAdminController` · `PromotionsAdminController` | 033 · 051 · 053 · 054 |
| `promotion_usages` | 8 | `PromotionController` | `PromotionController` | 056 · 057 |
| `promotions` | 17 | `PromotionsAdminController` | `PromotionsAdminController` | 055 · 058 · 088 |
| `promotions_legacy` | 14 | `PromotionController` | `PromotionController` | 055 · 057 · 058 |
| `tenant_rewards` | 10 | `PromotionsAdminController` · `TenantsAdminController` | `PromotionsAdminController` | 058 |

### 3-E 대리점

| 표 | 칸 | 쓰는 쪽 | 읽는 쪽 | 닿는 기능 |
|---|---|---|---|---|
| `reseller_accounts` | 11 | `ResellerApplicationsAdminController` | `BackofficeAuthController` · `BoLiveAccountReader` | 002 · 004 · 063 |
| `reseller_applications` | 16 | `ResellerApplicationController` · `ResellerApplicationsAdminController` | `ResellerApplicationsAdminController` | 062 · 063 |
| `reseller_serials` | 14 | `ResellerSerialController` | `ResellerSerialController` | 065 |
| `reseller_settlement_lines` | 8 | `ResellerSettlementCalculator` | `ResellerSettlementController` | 066 |
| `reseller_settlements` | 16 | `ResellerSettlementCalculator` · `ResellerSettlementController` | `ResellerPortalController` · `ResellerSettlementCalculator` · `ResellerSettlementController` | 066 · 067 |
| `resellers` | 18 | `ResellerApplicationsAdminController` | `BackofficeAuthController` · `ResellerApplicationsAdminController` · `ResellerSerialController` · `ResellerSettlementController` · `ResellersAdminController` · `TenantsAdminController` | 002 · 027 · 063 · 064 · 069 · 071 · 088 |

### 3-F 고객지원 · 지식 문서

| 표 | 칸 | 쓰는 쪽 | 읽는 쪽 | 닿는 기능 |
|---|---|---|---|---|
| `bo_ai_export_consents` | 5 | **없음** | `BoExternalAiGate` | 083 |
| `bo_cs_outbound` | 13 | `CsAdminController` · `CsInboundController` | `CsAdminController` · `CsInboundController` | 073 · 074 · 079 · 080 |
| `bo_cs_reject_logs` | 4 | `CsInboundController` | `CsInboundController` | 072 |
| `bo_cs_replies` | 10 | `CsAdminController` · `CsInboundController` | `CsAdminController` · `CsInboundController` | 073 · 076 |
| `bo_cs_retention_policy` | 4 | `CsAdminController` | `CsAdminController` | 080 |
| `bo_cs_ticket_logs` | 6 | `CsAdminController` | `CsAdminController` | 076 |
| `bo_cs_tickets` | 31 | `CsAdminController` · `CsInboundController` | `CsAdminController` · `CsInboundController` · `KbController` | 072 · 075 · 076 · 077 · 078 · 080 · 084 |
| `bo_kb_doc_logs` | 7 | `KbController` | **없음** | 082 |
| `bo_kb_docs` | 12 | `KbController` | `KbController` | 082 |

## §4 표 정의 — 칸 전부

### 4-A 운영 기반 (로그인 · 권한 · 결재 · 감사 · 메일)

#### `bo_approval_queue` — 백오피스 4-eyes 승인 큐

- 기본 키 `approval_id` · 인덱스 `status,expires_at` / `requester_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `approval_id` | bigint · 자동 증가 | 불가 |  |  |
| `requester_id` | char(36) | 불가 |  |  |
| `requester_email` | varchar(255) | 불가 |  |  |
| `action` | varchar(64) | 불가 |  |  |
| `target_type` | varchar(40) | 가능 |  |  |
| `target_id` | varchar(64) | 가능 |  |  |
| `payload_json` | text | 불가 |  |  |
| `status` | varchar(20) | 불가 | 'pending' |  |
| `approver_id` | char(36) | 가능 |  |  |
| `approver_email` | varchar(255) | 가능 |  |  |
| `rejection_reason` | varchar(500) | 가능 |  |  |
| `requested_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `decided_at` | datetime(6) | 가능 |  |  |
| `executed_at` | datetime(6) | 가능 |  |  |
| `expires_at` | datetime(6) | 불가 |  |  |

#### `bo_audit_log` — 백오피스 감사 로그

- 기본 키 `log_id` · 인덱스 `actor_user_id,created_at` / `action,created_at` / `target_type,target_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `log_id` | bigint · 자동 증가 | 불가 |  |  |
| `actor_user_id` | char(36) | 불가 |  |  |
| `actor_email` | varchar(255) | 불가 |  |  |
| `actor_role` | varchar(32) | 불가 |  |  |
| `action` | varchar(64) | 불가 |  |  |
| `target_type` | varchar(40) | 가능 |  |  |
| `target_id` | varchar(64) | 가능 |  |  |
| `detail_json` | text | 가능 |  |  |
| `ip_address` | varchar(45) | 가능 |  |  |
| `user_agent` | varchar(255) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `bo_email_send_history` — 백오피스 메일 발송기록 — 성공·실패 둘 다 1행 (20261015작B1 B-1)

- 기본 키 `send_id` · 인덱스 `sent_at` / `result,sent_at` / `to_email,sent_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `send_id` | varchar(36) | 불가 |  | 발송기가 발급(GUID) — 로그와 표를 맞추는 열쇠 |
| `to_email` | varchar(200) | 불가 |  | 받는이 — 가입 신청자·협력업체 신청자·본사 담당자 |
| `subject` | varchar(200) | 가능 |  | 제목(머리만) — 본문은 담지 않는다(#22) |
| `result` | varchar(20) | 불가 |  | 결과 — sent / failed. 이 두 값뿐 |
| `reason_code` | varchar(40) | 가능 |  | 사유 코드 — ok / not_configured / smtp_error |
| `reason` | varchar(500) | 가능 |  | 사유 사람말 — 실패 원인 요약(예외 메시지 앞부분). 자격증명 값은 담지 않는다 |
| `sent_at` | datetime(6) | 불가 |  | 발송 시도 시각 — 쓰기 경로가 UTC 를 명시한다 |
| `caller` | varchar(120) | 가능 |  | 호출출처 — 예: LandingSignupController.Submit. 못 가리면 unknown |
| `has_attachment` | tinyint(1) | 불가 | 0 | 첨부 1건 흐름(협력업체 계약서 PDF) 구분 |

#### `bo_permissions` — 백오피스 권한 시드

- 기본 키 `permission_key` · 인덱스 `category`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `permission_key` | varchar(80) | 불가 |  |  |
| `display_name` | varchar(100) | 불가 |  |  |
| `description` | text | 가능 |  |  |
| `category` | varchar(40) | 불가 |  |  |
| `allowed_roles` | varchar(200) | 불가 |  |  |
| `updated_at` | datetime | 불가 | current_timestamp() |  |
| `updated_by` | char(36) | 가능 |  |  |

#### `bo_user_mfa` — 백오피스 MFA

- 기본 키 `user_id`
- 외래 키 `user_id` → `bo_users(user_id)` · ON DELETE CASCADE

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `user_id` | char(36) | 불가 |  |  |
| `secret_encrypted` | varbinary(255) | 불가 |  |  |
| `is_enabled` | tinyint(1) | 불가 | 0 |  |
| `enrolled_at` | datetime(6) | 가능 |  |  |
| `last_used_at` | datetime(6) | 가능 |  |  |
| `backup_codes_hash` | text | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `bo_users` — 백오피스 운영자

- 기본 키 `user_id` · 유일 `email` · 인덱스 `role,is_active` / `reseller_id`
- 외래 키 `reseller_id` → `resellers(reseller_id)` · ON DELETE SET NULL

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `user_id` | char(36) | 불가 |  |  |
| `email` | varchar(255) | 불가 |  |  |
| `password_hash` | varchar(255) | 불가 |  |  |
| `name` | varchar(100) | 불가 |  |  |
| `role` | varchar(32) | 불가 |  |  |
| `reseller_id` | char(36) | 가능 |  |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `failed_login_cnt` | int(11) | 불가 | 0 |  |
| `last_login_at` | datetime | 가능 |  |  |
| `created_at` | datetime | 불가 | current_timestamp() |  |
| `updated_at` | datetime | 가능 |  |  |

#### `platform_admins` — 본사 관리자 계정

- 기본 키 `admin_id` · 유일 `email` · 인덱스 `role,is_active`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `admin_id` | char(36) | 불가 |  |  |
| `email` | varchar(100) | 불가 |  |  |
| `password_hash` | varchar(256) | 불가 |  |  |
| `admin_name` | varchar(50) | 불가 |  |  |
| `role` | enum('super_admin','billing_admin','cs_admin','readonly') | 불가 |  |  |
| `department` | varchar(50) | 가능 |  |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `last_login_at` | datetime | 가능 |  |  |
| `created_at` | datetime | 불가 | current_timestamp() |  |
| `updated_at` | datetime | 불가 | current_timestamp() |  |

#### `platforms` — 플랫폼 마스터

- 기본 키 `platform_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `platform_id` | varchar(36) | 불가 |  |  |
| `platform_name` | varchar(100) | 불가 |  |  |
| `domain` | varchar(100) | 가능 |  |  |
| `contact_email` | varchar(100) | 가능 |  |  |
| `contact_tel` | varchar(20) | 가능 |  |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

### 4-B 고객 (가입 · 테넌트 · 결제 · 알림)

#### `beta_signups` — 베타 신청

- 기본 키 `signup_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `signup_id` | varchar(36) | 불가 |  |  |
| `company_name` | varchar(100) | 불가 |  |  |
| `contact_name` | varchar(50) | 불가 |  |  |
| `phone` | varchar(20) | 불가 |  |  |
| `email` | varchar(100) | 불가 |  |  |
| `employee_cnt` | varchar(20) | 가능 |  |  |
| `message` | text | 가능 |  |  |
| `status` | varchar(20) | 불가 | 'pending' |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `ip_address` | varchar(45) | 가능 |  |  |

#### `landing_signups` — 가입 신청 (biz_no 해시만)

- 기본 키 `signup_id` · 유일 `signup_token` · 인덱스 `biz_no_hash` / `email` / `status` / `submitted_at`
- 외래 키 `tenant_id` → `tenants(tenant_id)` · ON DELETE SET NULL ON UPDATE CASCADE

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `signup_id` | bigint(20) unsigned · 자동 증가 | 불가 |  |  |
| `signup_token` | varchar(64) | 불가 |  |  |
| `biz_no_hash` | varchar(128) | 불가 |  |  |
| `company_name` | varchar(120) | 불가 |  |  |
| `email` | varchar(100) | 불가 |  |  |
| `phone` | varchar(30) | 불가 |  |  |
| `plan_type` | varchar(20) | 불가 | 'basic' |  |
| `desired_domain` | varchar(255) | 가능 |  |  |
| `reseller_code` | varchar(20) | 가능 |  |  |
| `agree_terms` | tinyint(1) | 불가 | 0 |  |
| `agree_privacy` | tinyint(1) | 불가 | 0 |  |
| `status` | varchar(20) | 불가 | 'submitted' |  |
| `submitted_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `tenant_id` | varchar(36) | 가능 |  | Z2 키 연결(승인 시 기록) — NULL = 옛 행(글자 조인 폴백) 또는 모호·고아 |

#### `tenant_etax_settings` — 전자세금계산서 발행 스케줄

- 기본 키 `tenant_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `tenant_id` | varchar(36) | 불가 |  |  |
| `issue_mode` | varchar(20) | 불가 | 'scheduled' |  |
| `batch_time` | time | 불가 | '18:00:00' |  |
| `batch_weekdays` | varchar(20) | 불가 | '1,2,3,4,5' |  |
| `exclude_holidays` | tinyint(1) | 불가 | 1 |  |
| `notify_before_min` | int(11) | 가능 | 30 |  |
| `notify_manager_id` | varchar(36) | 가능 |  |  |
| `retry_count` | int(11) | 불가 | 3 |  |
| `retry_interval_min` | int(11) | 불가 | 60 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_by` | varchar(36) | 가능 |  |  |

#### `tenant_payments` — 결제 메타 (카드원본 0건, 모듈 독립)

- 기본 키 `payment_id` · 유일 `order_id` · 인덱스 `signup_token` / `status,created_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `payment_id` | char(36) | 불가 |  |  |
| `order_id` | varchar(64) | 불가 |  |  |
| `signup_token` | varchar(64) | 가능 |  |  |
| `payment_key` | varchar(255) | 불가 |  |  |
| `amount` | bigint | 불가 |  |  |
| `method` | varchar(32) | 가능 |  |  |
| `status` | varchar(32) | 불가 | 'pending' |  |
| `approved_at` | varchar(32) | 가능 |  |  |
| `raw_status` | varchar(32) | 가능 |  |  |
| `created_at` | datetime | 불가 | current_timestamp() |  |
| `updated_at` | datetime | 가능 |  |  |
| `approved_at_dt` | datetime | 가능 |  | 승인 시각 DATETIME (작8 Z3 — varchar approved_at 병행 보존) |

#### `tenants` — 고객사 마스터 (다이어트: 민감정보 제외)

- 기본 키 `tenant_id` · 유일 `tenant_code` · 인덱스 `reseller_id` / `domain_alias`
- 외래 키 `reseller_id` → `resellers(reseller_id)` · ON DELETE SET NULL ON UPDATE CASCADE

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `tenant_id` | varchar(36) | 불가 |  |  |
| `platform_id` | varchar(36) | 가능 |  |  |
| `tenant_code` | varchar(20) | 불가 |  |  |
| `company_name` | varchar(100) | 불가 |  |  |
| `tel` | varchar(100) | 가능 |  |  |
| `email` | varchar(100) | 가능 |  |  |
| `domain_alias` | varchar(255) | 가능 |  |  |
| `reseller_id` | varchar(36) | 가능 |  |  |
| `reseller_tier` | tinyint(3) unsigned | 불가 | 0 |  |
| `max_users` | tinyint(3) unsigned | 불가 | 3 |  |
| `status` | varchar(20) | 불가 | 'trial' |  |
| `is_locked_from_landing` | tinyint(1) | 불가 | 0 |  |
| `bootstrap_at` | datetime(6) | 가능 |  |  |
| `trial_ends_at` | datetime(6) | 가능 |  |  |
| `db_host` | varchar(100) | 불가 | '' |  |
| `db_name` | varchar(50) | 불가 | '' |  |
| `license_key_hash` | varchar(256) | 불가 | '' |  |
| `serial_verified` | tinyint(1) | 불가 | 0 |  |
| `serial_verified_at` | datetime | 가능 |  |  |
| `serial_verified_fingerprint` | varchar(128) | 가능 |  |  |
| `ai_mode` | varchar(20) | 불가 | 'hitpan_pool' |  |
| `ai_token_monthly_limit` | int(11) | 불가 | 100000 |  |
| `ai_token_extra` | int(11) | 불가 | 0 |  |
| `anthropic_api_key_encrypted` | varchar(512) | 가능 |  |  |
| `anthropic_api_key_last4` | varchar(8) | 가능 |  |  |
| `anthropic_key_status` | varchar(20) | 불가 | 'none' |  |
| `subscription_tier` | varchar(20) | 불가 | 'basic' |  |
| `extra_device_slots` | int(11) | 불가 | 0 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `extra_accounts` | int(11) | 불가 | 0 | 추가 구매 계정 수(계정 과금 · 20261006작8 Z5) — 웹훅 ExtraAccounts 로 ERP local_subscription.extra_accounts 에 간다 |
| `owner_account_id` | varchar(100) | 가능 |  | ERP 부모계정 로그인 아이디 — 개통 후 첫 보고(S-2)로 수집 · 비번류 절대 금지(#40) |
| `owner_email` | varchar(255) | 가능 |  | 가입 시 대표 이메일 — 랜딩 가입 입력값 · 죽은 칸 email(K-2)과 별개 |
| `owner_collected_at` | datetime | 가능 |  | 대표 아이디 수집 시각 |
| `owner_collect_path` | varchar(30) | 가능 |  | 대표 아이디 수집 경로 (erp_first_report 등) |

#### `webhook_outbox` — ERP 동기화 웹훅 아웃박스

- 기본 키 `outbox_id` · 유일 `nonce` · 인덱스 `status,next_retry_at` / `tenant_id,created_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `outbox_id` | bigint · 자동 증가 | 불가 |  |  |
| `tenant_id` | char(36) | 불가 |  |  |
| `event_type` | varchar(40) | 불가 |  |  |
| `target_url` | varchar(255) | 불가 |  |  |
| `payload_json` | text | 불가 |  |  |
| `signature` | varchar(128) | 불가 |  |  |
| `nonce` | varchar(36) | 불가 |  |  |
| `status` | varchar(20) | 불가 | 'pending' |  |
| `retry_count` | int(11) | 불가 | 0 |  |
| `last_error` | varchar(500) | 가능 |  |  |
| `next_retry_at` | datetime(6) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `sent_at` | datetime(6) | 가능 |  |  |

### 4-C 시리얼 · 설치 · 기기 · 업데이트 · 도메인

#### `serial_verify_attempts` — 시리얼 검증 시도

- 기본 키 `attempt_id` · 인덱스 `tenant_id,attempted_at` / `client_fingerprint,attempted_at` / `result,attempted_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `attempt_id` | bigint · 자동 증가 | 불가 |  |  |
| `tenant_id` | varchar(36) | 가능 |  |  |
| `submitted_hash` | varchar(64) | 불가 |  |  |
| `client_ip` | varchar(45) | 가능 |  |  |
| `client_fingerprint` | varchar(128) | 가능 |  |  |
| `result` | varchar(20) | 불가 |  |  |
| `attempted_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `serial_verify_locks` — 시리얼 검증 잠금

- 기본 키 `lock_id` · 유일 `client_fingerprint` · 인덱스 `is_locked,last_failed_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `lock_id` | bigint · 자동 증가 | 불가 |  |  |
| `client_fingerprint` | varchar(128) | 불가 |  |  |
| `failed_count` | int(11) | 불가 | 0 |  |
| `first_failed_at` | datetime(6) | 불가 |  |  |
| `last_failed_at` | datetime(6) | 불가 |  |  |
| `is_locked` | tinyint(1) | 불가 | 0 |  |
| `locked_at` | datetime | 가능 |  |  |
| `unlocked_at` | datetime | 가능 |  |  |
| `unlocked_by` | varchar(36) | 가능 |  |  |
| `unlock_reason` | varchar(500) | 가능 |  |  |

#### `tenant_devices` — 등록 기기 (users FK 제거: 자립형)

- 기본 키 `device_id` · 유일 `tenant_id,fingerprint` · 인덱스 `tenant_id,device_type,status` / `user_id` / `device_token_hash`
- 외래 키 `tenant_id` → `tenants(tenant_id)` · ON DELETE CASCADE

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `device_id` | varchar(36) | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `user_id` | varchar(36) | 가능 |  |  |
| `device_type` | varchar(10) | 불가 |  |  |
| `device_name` | varchar(100) | 가능 |  |  |
| `fingerprint` | varchar(64) | 불가 |  |  |
| `device_token_hash` | varchar(128) | 가능 |  |  |
| `issued_at` | datetime | 가능 |  |  |
| `ip_address` | varchar(50) | 가능 |  |  |
| `user_agent` | varchar(500) | 가능 |  |  |
| `os_info` | varchar(200) | 가능 |  |  |
| `status` | varchar(20) | 불가 | 'approved' |  |
| `registered_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `approved_by` | varchar(36) | 가능 |  |  |
| `approved_at` | datetime(6) | 가능 |  |  |
| `last_seen_at` | datetime(6) | 가능 |  |  |
| `revoked_at` | datetime(6) | 가능 |  |  |
| `revoked_reason` | varchar(200) | 가능 |  |  |

#### `tenant_domains` — 고객사 도메인/터널

- 기본 키 `domain_id` · 유일 `domain` · 인덱스 `tenant_id` / `status`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `domain_id` | bigint unsigned · 자동 증가 | 불가 |  |  |
| `tenant_id` | char(36) | 불가 |  |  |
| `domain` | varchar(255) | 불가 |  |  |
| `cf_zone_id` | varchar(64) | 가능 |  |  |
| `cf_record_id` | varchar(64) | 가능 |  |  |
| `cf_tunnel_id` | varchar(64) | 가능 |  |  |
| `status` | varchar(20) | 불가 | 'pending' |  |
| `issued_at` | datetime(6) | 가능 |  |  |
| `last_error` | varchar(500) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `tenant_update_history` — 고객사 업데이트 이력(INSERT ONLY, 운영 메타만)

- 기본 키 `history_id` · 인덱스 `tenant_id,occurred_at` / `tenant_id_hash,occurred_at` / `result,occurred_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `history_id` | bigint · 자동 증가 | 불가 |  |  |
| `tenant_id` | varchar(36) | 가능 |  |  |
| `tenant_id_hash` | varchar(80) | 불가 |  |  |
| `from_version` | varchar(20) | 가능 |  |  |
| `to_version` | varchar(20) | 가능 |  |  |
| `channel` | varchar(20) | 가능 |  |  |
| `result` | varchar(20) | 불가 |  |  |
| `failure_reason` | varchar(500) | 가능 |  |  |
| `occurred_at` | datetime(6) | 불가 |  |  |
| `received_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `tenant_update_state` — 고객사 업데이트 현황(현재버전·마지막보고·CS비고)

- 기본 키 `tenant_id_hash` · 인덱스 `tenant_id` / `last_reported_at` / `current_version`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `tenant_id_hash` | varchar(80) | 불가 |  |  |
| `tenant_id` | varchar(36) | 가능 |  |  |
| `current_version` | varchar(20) | 가능 |  |  |
| `last_result` | varchar(20) | 가능 |  |  |
| `last_channel` | varchar(20) | 가능 |  |  |
| `last_reported_at` | datetime(6) | 가능 |  |  |
| `cs_note` | varchar(500) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 가능 |  |  |

### 4-D 요금 · 프로모션

#### `pricing_history` — 가격/프로모션 변경 이력

- 기본 키 `history_id` · 인덱스 `entity_type,entity_id,changed_at` / `changed_by,changed_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `history_id` | bigint · 자동 증가 | 불가 |  |  |
| `entity_type` | varchar(20) | 불가 |  |  |
| `entity_id` | varchar(36) | 불가 |  |  |
| `action` | varchar(20) | 불가 |  |  |
| `before_json` | text | 가능 |  |  |
| `after_json` | text | 가능 |  |  |
| `reason` | varchar(500) | 가능 |  |  |
| `changed_by` | varchar(36) | 불가 |  |  |
| `changed_by_name` | varchar(50) | 가능 |  |  |
| `changed_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `pricing_plans` — 요금제

- 기본 키 `plan_id` · 인덱스 `is_active,is_visible`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `plan_id` | varchar(20) | 불가 |  |  |
| `plan_name` | varchar(50) | 불가 |  |  |
| `description` | text | 가능 |  |  |
| `monthly_price` | decimal(10,0) | 불가 | 0 |  |
| `yearly_price` | decimal(10,0) | 불가 | 0 |  |
| `price_display` | varchar(50) | 불가 | 'number' |  |
| `max_pc_devices` | int(11) | 가능 |  |  |
| `max_mobile_devices` | int(11) | 가능 |  |  |
| `max_users` | int(11) | 불가 | 3 |  |
| `max_devices` | int(11) | 불가 | 3 |  |
| `ai_token_monthly` | int(11) | 불가 | 0 |  |
| `features_json` | text | 가능 |  |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `is_visible` | tinyint(1) | 불가 | 1 |  |
| `display_order` | int(11) | 불가 | 0 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `promotion_usages` — 프로모션 사용 이력

- 기본 키 `usage_id` · 인덱스 `promotion_id` / `tenant_id` / `signup_token` / `applied_at`
- 외래 키 `promotion_id` → `promotions_legacy(promotion_id)` · ON DELETE RESTRICT

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `usage_id` | bigint unsigned · 자동 증가 | 불가 |  |  |
| `promotion_id` | bigint unsigned | 불가 |  |  |
| `promo_code` | varchar(40) | 불가 |  |  |
| `tenant_id` | char(36) | 가능 |  |  |
| `signup_token` | varchar(64) | 가능 |  |  |
| `applied_amount` | decimal(14,2) | 불가 | 0 |  |
| `applied_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `source` | varchar(40) | 불가 | 'landing_signup' |  |

#### `promotions` — 프로모션 (Admin: 가격관리 세트)

- 기본 키 `promotion_id` · 유일 `promotion_code` · 인덱스 `is_active,starts_at,ends_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `promotion_id` | varchar(36) | 불가 |  |  |
| `promotion_code` | varchar(40) | 불가 |  |  |
| `promotion_name` | varchar(100) | 불가 |  |  |
| `description` | text | 가능 |  |  |
| `discount_type` | varchar(20) | 불가 | 'percent' |  |
| `discount_value` | decimal(10,2) | 불가 |  |  |
| `target_plan_id` | varchar(20) | 가능 |  |  |
| `target_scope` | varchar(20) | 불가 | 'all' |  |
| `target_filter` | text | 가능 |  |  |
| `starts_at` | datetime | 불가 |  |  |
| `ends_at` | datetime | 불가 |  |  |
| `max_uses` | int(11) | 불가 | 0 |  |
| `used_count` | int(11) | 불가 | 0 |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `created_by` | varchar(36) | 불가 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `promotions_legacy` — 프로모션(legacy, PromotionController). 통합 별건 todo

- 기본 키 `promotion_id` · 유일 `promo_code` · 인덱스 `status,starts_at,ends_at` / `target_plan`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `promotion_id` | bigint unsigned · 자동 증가 | 불가 |  |  |
| `promo_code` | varchar(40) | 불가 |  |  |
| `title` | varchar(200) | 불가 |  |  |
| `discount_type` | varchar(20) | 불가 | 'percent' |  |
| `discount_value` | decimal(10,2) | 불가 |  |  |
| `starts_at` | datetime(6) | 불가 |  |  |
| `ends_at` | datetime(6) | 불가 |  |  |
| `max_uses` | int(11) | 불가 | 0 |  |
| `use_count` | int(11) | 불가 | 0 |  |
| `target_plan` | varchar(40) | 가능 |  |  |
| `status` | varchar(20) | 불가 | 'active' |  |
| `created_by` | varchar(36) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `tenant_rewards` — 고객사 리워드

- 기본 키 `reward_id` · 인덱스 `tenant_id,is_consumed` / `granted_by,granted_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `reward_id` | bigint · 자동 증가 | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `reward_type` | varchar(20) | 불가 |  |  |
| `reward_value` | decimal(10,2) | 불가 |  |  |
| `reason` | varchar(500) | 가능 |  |  |
| `expires_at` | datetime | 가능 |  |  |
| `is_consumed` | tinyint(1) | 불가 | 0 |  |
| `consumed_at` | datetime | 가능 |  |  |
| `granted_by` | varchar(36) | 불가 |  |  |
| `granted_at` | datetime(6) | 불가 | current_timestamp(6) |  |

### 4-E 대리점

#### `reseller_accounts` — 대리점 계정

- 기본 키 `account_id` · 유일 `reseller_id,email` · 인덱스 `reseller_id` / `is_active`
- 외래 키 `reseller_id` → `resellers(reseller_id)` · ON UPDATE CASCADE

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `account_id` | char(36) | 불가 |  |  |
| `reseller_id` | char(36) | 불가 |  |  |
| `email` | varchar(100) | 불가 |  |  |
| `password_hash` | varchar(256) | 불가 |  |  |
| `account_name` | varchar(50) | 불가 |  |  |
| `role` | enum('reseller_admin','reseller_user','reseller_readonly') | 불가 |  |  |
| `phone` | varchar(20) | 가능 |  |  |
| `is_active` | tinyint(1) | 불가 | 1 |  |
| `last_login_at` | datetime | 가능 |  |  |
| `created_at` | datetime | 불가 | current_timestamp() |  |
| `updated_at` | datetime | 불가 | current_timestamp() |  |

#### `reseller_applications` — 대리점 신청

- 기본 키 `application_id` · 인덱스 `status,submitted_at` / `contact_email`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `application_id` | char(36) | 불가 |  |  |
| `company_name` | varchar(120) | 불가 |  |  |
| `representative_name` | varchar(50) | 불가 |  |  |
| `contact_name` | varchar(50) | 불가 |  |  |
| `contact_email` | varchar(100) | 불가 |  |  |
| `contact_phone` | varchar(30) | 불가 |  |  |
| `business_no` | varchar(20) | 가능 |  |  |
| `region` | varchar(50) | 가능 |  |  |
| `sales_channel` | varchar(100) | 가능 |  |  |
| `expected_customers` | int(11) | 가능 |  |  |
| `motivation` | text | 가능 |  |  |
| `status` | enum('pending','reviewing','approved','rejected') | 불가 | 'pending' |  |
| `submitted_at` | timestamp | 불가 | current_timestamp() |  |
| `reviewed_at` | timestamp | 가능 |  |  |
| `reviewed_by` | varchar(36) | 가능 |  |  |
| `rejection_reason` | varchar(500) | 가능 |  |  |

#### `reseller_serials` — 대리점 시리얼 풀

- 기본 키 `serial_id` · 유일 `serial_code` · 인덱스 `reseller_id,status` / `status`
- 외래 키 `reseller_id` → `resellers(reseller_id)` · ON DELETE RESTRICT

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `serial_id` | bigint · 자동 증가 | 불가 |  |  |
| `serial_code` | varchar(40) | 불가 |  |  |
| `serial_hash` | varchar(255) | 불가 |  |  |
| `reseller_id` | char(36) | 불가 |  |  |
| `issued_by` | char(36) | 불가 |  |  |
| `subscription_tier` | varchar(20) | 불가 | 'basic' |  |
| `max_users` | tinyint unsigned | 불가 | 3 |  |
| `valid_until` | datetime | 가능 |  |  |
| `status` | varchar(20) | 불가 | 'available' |  |
| `claimed_tenant_id` | char(36) | 가능 |  |  |
| `claimed_at` | datetime(6) | 가능 |  |  |
| `revoked_at` | datetime(6) | 가능 |  |  |
| `revoked_reason` | varchar(255) | 가능 |  |  |
| `issued_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `reseller_settlement_lines` — 대리점 정산 상세

- 기본 키 `line_id` · 인덱스 `settlement_id`
- 외래 키 `settlement_id` → `reseller_settlements(settlement_id)` · ON DELETE CASCADE

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `line_id` | bigint · 자동 증가 | 불가 |  |  |
| `settlement_id` | bigint | 불가 |  |  |
| `tenant_id` | char(36) | 불가 |  |  |
| `tenant_code` | varchar(40) | 불가 |  |  |
| `company_name` | varchar(255) | 불가 |  |  |
| `payment_amount` | decimal(14,2) | 불가 | 0 |  |
| `commission_amount` | decimal(14,2) | 불가 | 0 |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `reseller_settlements` — 대리점 정산

- 기본 키 `settlement_id` · 유일 `reseller_id,settlement_month` · 인덱스 `settlement_month,status`
- 외래 키 `reseller_id` → `resellers(reseller_id)` · ON DELETE RESTRICT

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `settlement_id` | bigint · 자동 증가 | 불가 |  |  |
| `reseller_id` | char(36) | 불가 |  |  |
| `settlement_month` | char(7) | 불가 |  |  |
| `tenant_count` | int(11) | 불가 | 0 |  |
| `gross_amount` | decimal(14,2) | 불가 | 0 |  |
| `commission_rate` | decimal(5,4) | 불가 | 0 |  |
| `commission_amount` | decimal(14,2) | 불가 | 0 |  |
| `incentive_amount` | decimal(14,2) | 불가 | 0 |  |
| `total_payable` | decimal(14,2) | 불가 | 0 |  |
| `status` | varchar(20) | 불가 | 'draft' |  |
| `confirmed_by` | char(36) | 가능 |  |  |
| `confirmed_at` | datetime(6) | 가능 |  |  |
| `paid_at` | datetime(6) | 가능 |  |  |
| `memo` | varchar(500) | 가능 |  |  |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `resellers` — 대리점 마스터

- 기본 키 `reseller_id` · 유일 `reseller_code` / `biz_no` · 인덱스 `status` / `join_date`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `reseller_id` | char(36) | 불가 |  |  |
| `reseller_code` | varchar(20) | 불가 |  |  |
| `reseller_name` | varchar(100) | 불가 |  |  |
| `biz_no` | varchar(12) | 불가 |  |  |
| `ceo_name` | varchar(50) | 불가 |  |  |
| `tel` | varchar(20) | 가능 |  |  |
| `address` | varchar(200) | 가능 |  |  |
| `bank_name` | varchar(30) | 가능 |  |  |
| `bank_account` | varchar(500) | 가능 |  |  |
| `account_holder` | varchar(30) | 가능 |  |  |
| `contact_person` | varchar(50) | 가능 |  |  |
| `contact_phone` | varchar(20) | 가능 |  |  |
| `contact_email` | varchar(100) | 가능 |  |  |
| `join_date` | date | 불가 |  |  |
| `status` | enum('active','suspended','inactive','terminated') | 불가 | 'active' |  |
| `created_at` | datetime | 불가 | current_timestamp() |  |
| `updated_at` | datetime | 불가 | current_timestamp() |  |
| `created_by` | char(36) | 가능 |  |  |

### 4-F 고객지원 · 지식 문서

#### `bo_ai_export_consents` — 외부 AI 반출 동의 — INSERT ONLY · 행 존재가 유일한 개방 조건(fail-closed)

- 기본 키 `id` · 인덱스 `tenant_id,granted_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `id` | bigint · 자동 증가 | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  | 테넌트 단위 — 전역 스위치 없음(한 곳 동의가 다른 곳을 열지 않는다) |
| `granted_by` | varchar(36) | 불가 |  | 동의를 받은 사람(본사 담당) — 누가 열었나 |
| `granted_at` | datetime(6) | 불가 | CURRENT_TIMESTAMP(6) |  |
| `legal_ref` | varchar(100) | 가능 |  | 약관·계약 판 식별(법무 4건 뒤 채움) |

#### `bo_cs_outbound` — 본사 → 고객사 선발신 쪽지 큐 (20261011작2 C-1)

- 기본 키 `outbound_id` · 인덱스 `delivered_at,created_at` / `tenant_id,created_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `outbound_id` | varchar(36) | 불가 |  | 본사가 발급 — ERP 전달 시 멱등 열쇠가 된다 |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `purpose` | varchar(20) | 불가 | 'etc' | 용도 — promo/event/billing/etc (사장님 오더 3종 + 기타) |
| `title` | varchar(100) | 가능 |  | 한 줄 제목(선택) |
| `body` | varchar(2000) | 가능 |  | 금지필드 검사 통과분만 저장(BoForbiddenFieldScanner) · 폐기 시 NULL |
| `created_by` | varchar(36) | 불가 |  | 쓴 사람(본사 어드민 id) |
| `created_at` | datetime(6) | 불가 | current_timestamp(6) |  |
| `delivered_at` | datetime(6) | 가능 |  | NULL = 전달 대기 · 값 = ERP 가 가져간 시각 |
| `canceled_at` | datetime(6) | 가능 |  | 보내기 전 취소 |
| `canceled_by` | varchar(36) | 가능 |  |  |
| `purged_at` | datetime(6) | 가능 |  | 폐기 시각 — 값이 있으면 본문은 비워져 있다 |
| `purged_by` | varchar(36) | 가능 |  | 폐기한 사람 |
| `purge_reason` | varchar(200) | 가능 |  | 폐기 사유 — 입력 필수(화면·서버 양쪽이 강제) |

#### `bo_cs_reject_logs` — CS 수신 거부 기록 — INSERT ONLY · 연속 실패 잠금과 남용 게이트가 이 표를 읽는다

- 기본 키 `id` · 인덱스 `occurred_at` / `tenant_code,occurred_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `id` | bigint · 자동 증가 | 불가 |  |  |
| `tenant_code` | varchar(20) | 가능 |  | 주장된 테넌트넘버(대조 실패여도 코드 자체는 기록 — 공격 관찰) |
| `rule_code` | varchar(40) | 불가 |  | auth_mismatch/forbidden_field/rate_limited/locked/body_too_long/bad_payload … |
| `occurred_at` | datetime(6) | 불가 | CURRENT_TIMESTAMP(6) |  |

#### `bo_cs_replies` — CS 답 — 승인 없인 행 불생성(반자동 ②겹) · reply_id = ERP 멱등키

- 기본 키 `reply_id` · 인덱스 `tenant_id,created_at` / `ticket_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `reply_id` | varchar(36) | 불가 |  | 본사 발급 — ERP 가 이 값 그대로 멱등 수신 |
| `ticket_id` | bigint | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `client_ticket_uid` | varchar(36) | 불가 |  | ERP cs_request_id — Pull 응답이 이 값으로 연결 |
| `body` | varchar(4000) | 불가 |  |  |
| `replied_by_kind` | varchar(10) | 불가 |  | hq/reseller — 사람 이름은 안 내보낸다(설계 §5-3) |
| `approved_by` | varchar(36) | 불가 |  | 🔴 NOT NULL — 사람 확정 없인 행이 안 생긴다 |
| `approved_at` | datetime(6) | 불가 |  |  |
| `created_at` | datetime(6) | 불가 | CURRENT_TIMESTAMP(6) |  |
| `delivered_at` | datetime(6) | 가능 |  | ERP Pull 이 가져간 시각(전달 관찰용 · 멱등과 무관) |

#### `bo_cs_retention_policy` — CS 쪽지 보관기한 — 자동삭제 없음(20261011작2 C-6)

- 기본 키 `policy_id`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `policy_id` | tinyint | 불가 | 1 | 전역 1행 고정 |
| `retain_days` | int | 가능 |  | NULL = 무기한(기본값) · n = n일 지난 쪽지는 폐기 후보 |
| `updated_by` | varchar(36) | 가능 |  |  |
| `updated_at` | datetime(6) | 불가 | current_timestamp(6) |  |

#### `bo_cs_ticket_logs` — 티켓 상태 전이 — INSERT ONLY

- 기본 키 `id` · 인덱스 `ticket_id,acted_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `id` | bigint · 자동 증가 | 불가 |  |  |
| `ticket_id` | bigint | 불가 |  |  |
| `from_status` | varchar(10) | 불가 |  |  |
| `to_status` | varchar(10) | 불가 |  |  |
| `actor_id` | varchar(36) | 불가 |  |  |
| `acted_at` | datetime(6) | 불가 | CURRENT_TIMESTAMP(6) |  |

#### `bo_cs_tickets` — CS 티켓 — ERP 쪽지·전화 접수 공용 · 멱등 = (tenant, client_ticket_uid)

- 기본 키 `id` · 유일 `tenant_id,client_ticket_uid` · 인덱스 `tenant_id` / `reseller_id,status` / `status,received_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `id` | bigint · 자동 증가 | 불가 |  |  |
| `tenant_id` | varchar(36) | 불가 |  |  |
| `reseller_id` | varchar(36) | 가능 |  | NULL = 직판 → 본사 1차(F-14 결재 조건ⓐ) |
| `client_ticket_uid` | varchar(36) | 불가 |  | ERP 발급 cs_request_id — 멱등의 유일한 근거(설계 §3-2) |
| `received_channel` | varchar(20) | 불가 | 'phone' | phone/erp_message — 쪽지가 전화를 줄였나를 세는 재료 |
| `category` | varchar(20) | 불가 |  | 8종 정본(use/set/net/dat/upd/bug/ins/etc — 결-9) · 사람이 재분류 가능 |
| `sub_tag` | varchar(30) | 불가 |  | 사전정의 목록만 — 자유입력 불가(쟁점-3) |
| `shape_tag` | varchar(20) | 가능 |  | 7모양 보조 태그(결-9 보조축) — ERP 가 보낸 고객 언어 |
| `body` | varchar(2000) | 가능 |  | 결-5 ㉯ 본문 — 문③ 통과분만 저장(금지필드 게이트 같은 커밋) |
| `status` | varchar(10) | 불가 | '접수' | 접수/처리중/보류/완료 + 고객답대기(결-1) |
| `handler_type` | varchar(10) | 가능 |  | 대리점1차/본사2차 |
| `handler_id` | varchar(36) | 가능 |  |  |
| `screen_code` | varchar(40) | 가능 |  |  |
| `erp_version` | varchar(20) | 가능 |  |  |
| `kb_doc_id` | bigint | 가능 |  |  |
| `auto_class` | varchar(20) | 가능 |  | 규칙 기반 1차 분류(F-21 · 외부 호출 0) |
| `auto_confidence` | decimal(5,2) | 가능 |  |  |
| `rework_of_id` | bigint | 가능 |  |  |
| `incident_id` | bigint | 가능 |  |  |
| `received_at` | datetime(6) | 불가 | CURRENT_TIMESTAMP(6) |  |
| `completed_at` | datetime(6) | 가능 |  |  |
| `promised_at` | datetime(6) | 가능 |  | 답 약속 시각 — 서버 제안 후 사람 조정 가능(C-2 · N-1) |
| `read_at` | datetime(6) | 가능 |  | 본사·대리점이 처음 열어 본 시각 — NULL = 아직 아무도 안 봄(①단계) |
| `read_by` | varchar(36) | 가능 |  | 처음 열어 본 사람 — 덮어쓰지 않는다(최초 1회만) |
| `handled_via` | varchar(20) | 가능 |  | 응대 유형 message/phone/remote — 완료로 넘길 때 필수(사장님 3단계) |
| `rating` | tinyint | 가능 |  | 만족도 1 아쉬워요 / 2 보통 / 3 좋아요 — 고객이 ERP 에서 고름(강제 아님) |
| `rated_at` | datetime(6) | 불가 |  | 평가 받은 시각 — NOT NULL 이면 ④ CS평가 완료 단계 |
| `rating_comment` | varchar(500) | 가능 |  | 고객 한 줄 — 금지필드 검사 통과분만(수신측 문③ 그대로) |
| `purged_at` | datetime(6) | 가능 |  | 폐기 시각 — 값이 있으면 본문은 비워져 있다 (20261011작2 C-10) |
| `purged_by` | varchar(36) | 가능 |  | 폐기한 사람 |
| `purge_reason` | varchar(200) | 가능 |  | 폐기 사유 — 입력 필수(화면이 강제) |

#### `bo_kb_doc_logs` — 누리집 기록 — INSERT ONLY · 승인 거부도 남는다

- 기본 키 `id` · 인덱스 `doc_id,acted_at` / `action,acted_at`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `id` | bigint · 자동 증가 | 불가 |  |  |
| `doc_id` | bigint | 가능 |  | 초안 생성 시점엔 행이 없다 — 그래서 NULL 허용 |
| `issue_code` | varchar(20) | 가능 |  |  |
| `action` | varchar(20) | 불가 |  | promote_draft/save_draft/approve/reject/revise/discard |
| `actor_id` | varchar(36) | 불가 |  |  |
| `rule_code` | varchar(40) | 가능 |  | 거부 사유코드만 — 걸린 값은 저장 안 함(#22·#40) |
| `acted_at` | datetime(6) | 불가 | CURRENT_TIMESTAMP(6) |  |

#### `bo_kb_docs` — CS 누리집 정본 — version 증가로 이력 보존 · 승인 판만 재사용 재료

- 기본 키 `doc_id` · 유일 `issue_code,version` · 인덱스 `status,category` / `issue_code,version`

| 칸 | 꼴 | 빈 값 | 기본 | 설명(DDL 주석) |
|---|---|---|---|---|
| `doc_id` | bigint · 자동 증가 | 불가 |  |  |
| `issue_code` | varchar(20) | 불가 |  | 이슈코드 USE/SET/NET/DAT/UPD/BUG/INS/ETC-번호(C-3) |
| `category` | varchar(20) | 불가 |  | 8종 정본(use/set/net/dat/upd/bug/ins/etc — 결-9) |
| `title` | varchar(200) | 불가 |  |  |
| `body_md` | text | 불가 |  | 문제점/해결점 PRD 틀(AI수석 실물) — md 가 저장 형식 |
| `status` | varchar(10) | 불가 | '초안' | 초안/승인/폐기 |
| `version` | int | 불가 | 1 | UPDATE 금지 — 고치면 version+1 새 행 |
| `approved_by` | varchar(36) | 가능 |  | 🔴 승인 판은 NULL 불가(아래 CHECK) — 사람 확정의 증거 |
| `approved_at` | datetime(6) | 가능 |  |  |
| `source_ticket_id` | bigint | 가능 |  | 승격 출처 티켓 — 원 티켓 행은 보존(C-3 병합 원칙) |
| `created_by` | varchar(36) | 불가 |  |  |
| `created_at` | datetime(6) | 불가 | CURRENT_TIMESTAMP(6) |  |
