# DB 설계서 · ERD — 랜딩

> 세움 PM 브라운킴 · 2026-12-02 · 상태 🟡 1판(소스를 직접 열어 읽음 · 독립 검증 전 · 동작 미측정) · 오더 **PL-083** · 바닥 main `0288caa5`
> 대표 지시(2026-12-02): 「X 다섯장 만들어」 — 1차본 v1.0 에 없던 설계서 다섯 장(통합 화면 · 랜딩 권한 · 통합 권한 · 랜딩 DB · 랜딩 인터페이스) 가운데 하나.
> 🔴 **랜딩은 자기 DB 가 없다.** 이 장은 「랜딩 화면에 들어온 값이 **어디에 남고 어디에 안 남는가**」를 적는다. 남는 표의 정의(칸 · 열쇠 · 형)의 정본은 [DB설계서_ERD_백오피스](DB설계서_ERD_백오피스.md) 다 — 여기서는 랜딩이 닿는 칸만 옮긴다.
> 「자리」 = 파일:줄. `L/` = `src/HitPan.Landing/Components/Pages/Landing/` · `BO/` = `src/HitPan.Backoffice.API/Controllers/` · `BOS/` = `src/HitPan.Backoffice.API/Services/`

## §0 한 장

| 칸 | 값 | 근거 |
|---|---|---|
| 랜딩 자기 DB | **없음** — DB 연결 · ORM · 연결 문자열 0 | `grep -rl -E 'MySqlConnection\|DbContext\|ConnectionStrings\|Dapper' src/HitPan.Landing` 빈 출력 |
| 랜딩 앱 코드의 브라우저 저장소 · 쿠키 쓰기 | **0** | `grep -rn -E 'localStorage\|sessionStorage\|document.cookie\|ProtectedSessionStorage\|ProtectedLocalStorage' src/HitPan.Landing` 빈 출력 · 위변조 방지 미들웨어는 켜져 있다(`src/HitPan.Landing/Program.cs:34`) — 그 쿠키가 실제로 나가는지는 동작 미측정 |
| 랜딩이 값을 **영속**시키는 곳 | 본사 MySQL 8 의 표 **2** — `landing_signups` · `tenants` (쓰기) | §2 |
| 랜딩이 **읽기만** 하는 본사 표 | `pricing_plans` · `tenants.domain_alias` · `landing_signups`(중복 확인) | §3 |
| 랜딩이 닿지 않는 DB | 고객 PC 의 ERP MariaDB — 닿는 길 0 | [DB설계서_ERD_통합](DB설계서_ERD_통합.md) |
| 값이 랜딩에 잠깐 머무는 곳 | 랜딩 서버의 화면 메모리 · 브라우저 주소창 · 클립보드 | §4 |

## §1 그림 — 랜딩 화면 값이 닿는 본사 표

```mermaid
erDiagram
  LANDING_SignupPage ||..o| HQ_landing_signups : "가입 제출 INSERT (FN-X-002)"
  LANDING_SignupPage ||..o| HQ_tenants : "가입 제출 INSERT pending + owner_email UPDATE"
  LANDING_PricingScreens }o..|| HQ_pricing_plans : "요금 조회 SELECT (FN-X-001)"
  LANDING_SignupPage }o..|| HQ_tenants : "주소 중복 SELECT domain_alias (FN-X-004)"
  HQ_tenants ||--o{ HQ_landing_signups : "tenant_id — 본사 승인 때 이음"
  HQ_landing_signups {
    string signup_token UK
    string biz_no_hash
    string company_name
    string email
    string phone
    string plan_type
    string desired_domain
    string reseller_code
    bool agree_terms
    bool agree_privacy
    string status
    datetime submitted_at
  }
  HQ_tenants {
    string tenant_id PK
    string tenant_code UK
    string domain_alias
    string company_name
    string tel
    string status
    string owner_email
  }
  HQ_pricing_plans {
    string plan_id PK
    string plan_name
    decimal monthly_price
    decimal yearly_price
    string price_display
    int display_order
  }
```

- 점선 = 랜딩 서버가 본사 API 를 거쳐 닿는다(랜딩이 DB 에 직접 붙지 않는다). 실선 = 본사 안의 관계.
- `LANDING_…` 은 표가 아니라 화면이다(그림 도구가 상자로 그릴 뿐).

## §2 가입 화면 칸 → 본사 칸 (쓰기)

보내는 자리 = `L/SignupPage.razor:453~471`(본문) · `:472`(호출) → 받는 자리 = `BO/LandingSignupController.cs:51`(입구) · `:238~254`(`landing_signups` INSERT) · `:288~300`(`tenants` INSERT) · `:312`(`tenants.owner_email` UPDATE).

| 화면 칸 | 보내는 이름 | `landing_signups` | `tenants` | 비고 |
|---|---|---|---|---|
| 회사명 | `CompanyName` | `company_name` | `company_name` | 둘 다 같은 값 |
| 사업자번호 | `BizNo` | `biz_no_hash` (해시만) | — | 🔴 평문은 본사 어느 표에도 안 남는다(`:274~283` 주석 · DC 「길 B — 백오피스 평문 0건」) |
| 대표자명 | `CeoName` | — | — | 🔴 보내지만 **어느 INSERT 에도 안 들어간다**(결함 후보 DF-L-005-⑵) |
| 이메일 | `Email` | `email` | `owner_email`(따로 UPDATE · 칸이 없으면 경고 로그만 `:304~318`) | |
| 전화 | `Phone` | `phone` | `tel` | |
| 요금제 | `PlanType` | `plan_type` | — | |
| 원하는 ERP 주소 | `DesiredDomain` (소문자 · 앞뒤 공백 제거) | `desired_domain` | `domain_alias` | |
| 가입 경로 · 대리점 코드 | `ResellerCode` (본사 영업 = 고정 코드 2종 · 대리점 = 입력값) | `reseller_code` | `reseller_id` = NULL | 대리점 연결은 가입 때 하지 않는다 |
| 이용약관 · 처리방침 동의 | `AgreeTerms` · `AgreePrivacy` | `agree_terms` = 1 · `agree_privacy` = 1 (고정) | — | 둘 중 하나라도 거짓이면 본사가 400(`:57~58`) |
| 위탁 동의 · 마케팅 동의 | **안 보냄** | — | — | 화면 관문(`L/SignupPage.razor:413~421`)에서만 본다 |
| 사업자등록증 이미지 | **안 보냄** | — | — | 랜딩 서버 메모리에서 미리보기 글자로 바꿔 화면에 되돌릴 뿐(`L/Components/BizLicenseUploader.razor:112~116`) |

**본사가 스스로 만드는 값**

| 표 | 칸 | 값 | 자리 |
|---|---|---|---|
| `landing_signups` | `signup_token` · `status` · `submitted_at` | 새 토큰(`:235`) · `'submitted'` · 지금 시각(UTC) | `:238~242` |
| `tenants` | `tenant_id` | 새 GUID | `:257` |
| `tenants` | `tenant_code` | 이미 발급된 `T-` 번호의 최댓값 + 1 | `:274~281` |
| `tenants` | `status` · 그 밖 | `'pending'` · 접속 · 라이선스 칸은 빈 값 | `:288~294` |

- 응답의 `signupToken`(`:338~343`)은 **랜딩이 쓰지 않는다** — 다음 화면으로는 이메일만 주소창에 실어 넘긴다(`L/SignupPage.razor:479`).
- 🔴 두 표의 쓰기는 **한 트랜잭션이 아니다** — 가운데서 실패하면 신청서만 남을 수 있다(랜딩 기능정의서 FN-L-005 알려진 문제 ⑴).

## §3 읽기만 하는 것 · 지우는 것

| 언제 | 표 · 칸 | 무엇을 | 자리 |
|---|---|---|---|
| 요금 화면 · 결제 화면 열 때 | `pricing_plans` | 켜져 있고 보이는 요금제만, 표시 순서대로 | `BO/LandingPublicController.cs:54~67` |
| ERP 주소 칸 입력 때 | `tenants.domain_alias` | 같은 이름이 있나 | `BOS/DomainAliasService.cs:78~79` |
| ERP 주소 칸 입력 때 | `landing_signups.desired_domain` | 반려 · 삭제 아닌 신청이 그 이름을 쓰나 | `BOS/DomainAliasService.cs:85~90` |
| 가입 제출 때 | `landing_signups.biz_no_hash` | 승인 · 활성 신청이 이미 있나 → 있으면 400 | `BO/LandingSignupController.cs:193~205` |
| 가입 제출 때 | `landing_signups.biz_no_hash` · `submitted_at` | 5분 안 같은 번호 신청이 있나 → 있으면 400 | `:211~225` |
| 가입 제출 때 | `landing_signups` | 🔴 **같은 사업자번호의 승인 · 활성 아닌 앞 신청을 지운다**(DELETE) | `:228~230` |

## §4 랜딩에 잠깐 머무는 값 (영속 아님)

| 자리 | 값 | 머무는 동안 | 자리 |
|---|---|---|---|
| 랜딩 서버 화면 메모리 | 가입 화면의 입력 값 전부 | 화면 연결이 끊길 때까지 | `L/SignupPage.razor` 의 `SignupForm` |
| 랜딩 서버 화면 메모리 | 사업자등록증 이미지 파일 전부(이미지일 때 · 5MB 까지) | 같음 — 머무는 시간은 미측정 | `L/Components/BizLicenseUploader.razor:90~116` |
| 브라우저 주소창 | `email` | 가입 → 인증 → 완료 화면 | `L/SignupPage.razor:479` · `L/VerifyPage.razor:62` |
| 브라우저 주소창 | `plan` · `beta` · `key` | 인증 · 결제 → 완료 → 내려받기 화면 | `L/VerifyPage.razor:62` · `L/PaymentPage.razor:187~192` · `L/WelcomePage.razor:51` |
| 클립보드 | 시리얼(`key`) | 「복사」를 누를 때 | `L/WelcomePage.razor:74` · `L/DownloadPage.razor:181` |

- `key` 를 주소창에 채우던 코드 길(결제 확정 응답)은 본사 입구가 닫혀 있다(`BO/LandingSignupController.cs:356~360` `[NonAction]`). 지금 흐름(인증 → 완료)은 `key` 없이 간다.
- 계정 분실 화면(`L/RecoveryPage.razor:99~120`)은 입력을 **어디에도 보내지 않는다**(800ms 기다린 뒤 안내 화면으로만 바뀐다) ⇒ 남는 값 0.

## §5 이 장이 다루지 않는 것

- 정적 베타 신청 페이지 3장(`src/HitPan.Web/wwwroot/landing*.html`)이 쓰는 `beta_signups` — **랜딩 프로젝트가 아니라 ERP 프로젝트의 정적 파일**이다(FN-X-009 · [인터페이스_설계서_통합](인터페이스_설계서_통합.md) §2).
- 승인 · 시리얼 발급 · 도메인 발급 뒤의 칸(`license_key_hash` · `tenant_id` 잇기 등) — 백오피스가 쓴다([DB설계서_ERD_백오피스](DB설계서_ERD_백오피스.md)).

## §6 한계

- 🔴 **코드 글자다 · 돌려 보지 않았다.** 운영 DB 와 맞대지 않았다.
- 표 정의의 정본은 설치 SQL 을 접은 [DB설계서_ERD_백오피스](DB설계서_ERD_백오피스.md) 다. 여기 그림의 칸은 랜딩이 닿는 것만이다.
