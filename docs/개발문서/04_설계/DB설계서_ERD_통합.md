# DB 설계서 · ERD — 통합 (두 DB 를 잇는 식별자)

> 세움 PM 브라운킴 · 2026-12-01 · 상태 🟡 1판(두 ERD 의 칸 이름을 기계로 맞대고, 오가는 길은 통합 기능정의서의 연결에서 옮김 · 독립 검증 전 · 동작 미측정)
> 🔴 **두 DB 사이에 외래 키는 없다.** 고객 PC 의 MariaDB 와 본사의 MySQL 8 은 서로 닿지 않고, 아래 식별자를 **연결(FN-X)이 실어 나를 때만** 같은 값이 된다. 랜딩은 저장소가 없다.
> 🔴 **이름이 같다고 같은 칸이 아니다** — 두 DB 에 같은 이름의 칸이 120여 개 있으나 대부분 우연이다(`approved_at` · `email` · `order_id` …). 이어지는 것은 §2 뿐이다.

## §1 그림

```mermaid
erDiagram
  HQ_landing_signups {
    bigint signup_id PK
    string signup_token UK
    string tenant_id FK
  }
  HQ_tenants {
    string tenant_id PK
    string tenant_code UK
    string license_key_hash
    string domain_alias
    string owner_account_id
    string reseller_id
  }
  HQ_webhook_outbox {
    string tenant_id
  }
  HQ_tenant_update_state {
    string tenant_id_hash
  }
  HQ_bo_cs_tickets {
    string tenant_id
    string client_ticket_uid
  }
  ERP_local_company {
    string tenant_id PK
    string tenant_code
  }
  ERP_local_subscription {
    string tenant_id PK
    string reseller_id
    string reseller_tier
    int extra_accounts
  }
  ERP_users {
    string user_id PK
    string tenant_id
  }
  ERP_cs_requests {
    string cs_request_id PK
  }
  ERP_cs_replies {
    string reply_id
  }
  HQ_landing_signups }o--|| HQ_tenants : "승인 때 이음 B-022"
  HQ_tenants ||..|| ERP_local_company : "X-010 · 011 (tenant_id · code)"
  HQ_tenants ||..|| ERP_local_subscription : "X-026 (구독 14칸)"
  ERP_users }o..|| HQ_tenants : "X-016 (대표 아이디만)"
  HQ_tenants ||--o{ HQ_webhook_outbox : "발송함"
  ERP_cs_requests ||..|| HQ_bo_cs_tickets : "X-012 (cs_request_id = client_ticket_uid)"
  HQ_bo_cs_tickets ||..o{ ERP_cs_replies : "X-014 (reply_id)"
  ERP_local_company ||..o{ HQ_tenant_update_state : "X-020 (회사 식별 해시)"
```

굵은 선 = 같은 DB 안 · 점선 = 연결이 실어 나르는 값(DB 가 강제하지 않는다). 표 앞 `HQ_` = 본사, `ERP_` = 고객 PC.
🟢 고침([4] 검증 12-01): `landing_signups` 의 기본 키는 `signup_id` 이고 가입 열쇠 `signup_token` 은 유일 키(`uk_signup_token`)다 — 앞 그림은 열쇠를 기본 키로 그렸다(`installer/backoffice/00_backoffice_core.sql:148 · 161 · 162`).

## §2 두 DB 를 잇는 식별자 (이것뿐이다)

| 식별자 | 본사 자리 | 고객 PC 자리 | 누가 만드나 | 실어 나르는 연결 | 지켜야 할 것 |
|---|---|---|---|---|---|
| 회사 번호 `tenant_id` | `tenants` (기본 키) | `local_company` · `local_subscription` · 업무 표 147개의 회사 칸 | 본사(가입 접수) | X-011(증표 안) | 🔴 ERP 는 **로그인 정보(JWT)에서만** 읽는다(헌법 #2) |
| 회사 코드 `tenant_code` | `tenants`(유일) | `local_company` · 설정 파일 | 본사 | X-010 | 도메인 · 구독 알림 목적지가 이 값에서 나온다(FN-X-026 ⑴ — 식이 둘이라 어긋남) |
| 시리얼(해시 `license_key_hash`) | `tenants` — **해시만** | 설정 파일(원문) · 증표 | 본사(승인) | 메일 X-039 → 사람 → X-010 | 원문은 본사에 안 남는다(대리점 시리얼 보관은 FN-B-065 문제 ⑴) |
| 도메인 별칭 `domain_alias` | `tenants` · `tenant_domains` | 설정 파일의 ERP 주소 | 가입 신청 | X-010 · 038 | 이름 규칙이 지침 안에서 두 꼴(통합 §8) |
| 대표 아이디 `owner_account_id` | `tenants` | `users` 의 대표 계정 | 고객(설치기) | X-016(첫 로그인 뒤 보고) | 🔴 **비밀번호는 본사에 0건**(헌법 #40) |
| 대리점 번호 · 등급 `reseller_id` · `reseller_tier` | `tenants` · `resellers` | `local_subscription`(받아 두기만) | 본사 | X-011 · 026 | 🔴 **칸을 지우지 말 것**(헌법 #37 · DC-131) — 지금 채우는 코드 0 |
| 구독 값 14칸(등급 · 상태 · 체험 끝 · 최대 사용자 · 추가 계정 …) | `tenants` | `local_subscription` | 본사 | X-026 | 본사가 정본. ERP 는 캐시 |
| 쪽지 번호 — 고객 PC `cs_request_id` = 본사 `client_ticket_uid`(이름이 다르다) | `bo_cs_tickets`(회사 + 번호 유일) · `bo_cs_replies` | `cs_requests`(기본 키) · `cs_outbox` · `cs_replies` | 고객 PC | X-012 | 같은 번호를 두 번 보내도 한 줄(200 「이미 받음」) |
| 답 번호 `reply_id` | `bo_cs_replies` · `bo_cs_outbound` | `cs_replies` | 본사 | X-014 · 015 | 고객 PC 가 **가져간다**(본사가 걸지 않는다) |
| 회사 식별 해시 | `tenant_update_state` · `tenant_update_history` | 워치독이 만듦 | 고객 PC | X-020 | 열린 P0 W-X-67(세부 = 비공개 보안 칸 S-08) |
| 가입 열쇠 `signup_token` | `landing_signups` · `tenant_payments` | — (랜딩 화면 기억만) | 본사 | X-002 · 006 | 랜딩에 저장 0 |

## §3 이름이 같지만 **이어지지 않는** 것 (오독하기 쉬운 순)

| 칸 | 왜 다른가 |
|---|---|
| `tenants` 표(두 DB 에 다 있다) | ERP 쪽 `tenants` 는 옛 구조의 자리 — 코드에 쓰는 문장이 없다(DB 설계서 ERP §1 「쓰는 쪽 없음」). 고객 PC 의 회사 정본은 `local_company` · `local_subscription` |
| `tenant_devices`(두 DB 에 다 있다) | 같은 이름의 다른 표. ERP = 접속기기 기록, 본사 = 설치 기기(지금 들어오는 길 0 — FN-X-017) |
| `tenant_etax_settings`(두 DB 에 다 있다) | 세금계산서 설정이 양쪽에 있으나 오가는 연결 0 |
| `users` ↔ `bo_users` · `platform_admins` · `reseller_accounts` | 고객 직원과 본사 · 대리점 사람. 절대 섞지 않는다(헌법 #7 · #38) |
| `email` · `phone` · `biz_no` · `ceo_name` | 본사 = 가입 때 받은 운영 정보 / ERP = 고객 업무 자료. **ERP 값은 본사로 가지 않는다**(헌법 #18 · #22) |

## §4 표 수

| DB | 표 | 칸 | 문서 |
|---|---|---|---|
| 고객 PC(MariaDB) | 154 | 2,204 | [`DB설계서_ERD_ERP.md`](DB설계서_ERD_ERP.md) |
| 본사(MySQL 8) | 41 | 491 | [`DB설계서_ERD_백오피스.md`](DB설계서_ERD_백오피스.md) |
| 랜딩 | 0 | 0 | — |
