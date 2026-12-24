using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Dapper;
using HitPan.Backoffice.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;

namespace HitPan.Backoffice.API.Controllers;

// 랜딩 가입 API — 헌법 #35 정합 이식 (사장님 결재 2026-06-04)
//
// 이식 배경:
//   - 기존 HitPan.API(ERP)에 저장돼 있던 /api/landing/* 일체를 백오피스 API로 이식
//   - 헌법 #35: 랜딩(가입) → 백오피스(워크스페이스) 흐름. ERP는 고객사 업무 전용
//   - 옵션 B(Dapper 직접) — Application/Infrastructure 의존성 0
//
// 헌법 정합:
//   #18·#22 — 평문 사업자번호 0건 DB 저장, HMAC-SHA256 해시만
//   #15 — 빈 catch 금지, ILogger 저장
//   #20 — 가입 → 백오피스 워크플로우 끊김 0건 (tenants 즉시 INSERT)
//   #25 — 쉽게·정확하게·안전하게
[ApiController]
[Route("api/landing")]
public class LandingSignupController : ControllerBase
{
    private readonly IConfiguration _config;
    private readonly IEmailSender _email;
    private readonly IWebhookOutboundService _webhook;
    private readonly IDomainAliasService _domainAlias;
    private readonly ICloudflareDomainService _cfDomain;
    private readonly ILogger<LandingSignupController> _logger;

    public LandingSignupController(
        IConfiguration config,
        IEmailSender email,
        IWebhookOutboundService webhook,
        IDomainAliasService domainAlias,
        ICloudflareDomainService cfDomain,
        ILogger<LandingSignupController> logger)
    {
        _config = config;
        _email = email;
        _webhook = webhook;
        _domainAlias = domainAlias;
        _cfDomain = cfDomain;
        _logger = logger;
    }

    [HttpPost("signup")]
    [AllowAnonymous]
    public async Task<IActionResult> Signup([FromBody] SignupRequest req, CancellationToken ct)
    {
        if (req is null)
            return BadRequest(new { success = false, message = "요청 비어 있음" });
        if (!req.AgreeTerms || !req.AgreePrivacy)
            return BadRequest(new { success = false, message = "필수 약관 동의가 필요합니다" });
        if (string.IsNullOrWhiteSpace(req.CompanyName) || string.IsNullOrWhiteSpace(req.Email))
            return BadRequest(new { success = false, message = "회사명·이메일 필수" });

        // 숫자만 추출 (하이픈·공백·점 등 모두 제거)
        var bizNoNormalized = new string((req.BizNo ?? "").Where(char.IsDigit).ToArray());
        if (bizNoNormalized.Length != 10)
            return BadRequest(new { success = false, message = "사업자번호는 숫자 10자리여야 합니다." });

        // 사장님 결재 2026-06-09 — 도메인 별칭 가입 시점 재검증 (race condition 차단)
        var desiredDomain = (req.DesiredDomain ?? "").Trim().ToLowerInvariant();
        var domainCheck = await _domainAlias.ValidateAsync(desiredDomain, ct);
        if (!domainCheck.Available)
        {
            return BadRequest(new
            {
                success = false,
                code = domainCheck.Code,
                message = domainCheck.Message,
                suggestions = domainCheck.Suggestions
            });
        }

        // 국세청 진위확인 (헌법 #25 정합 — 정확하게)
        // 환경변수 우선 (운영), 그 다음 appsettings (개발) — appsettings 빈 문자열 차단
        var ntsKey = Environment.GetEnvironmentVariable("NTS_API_KEY");
        if (string.IsNullOrWhiteSpace(ntsKey))
        {
            var cfgKey = _config["BizVerify:NtsApiKey"];
            if (!string.IsNullOrWhiteSpace(cfgKey)) ntsKey = cfgKey;
        }
        // 국세청 확인을 건너뛴 사유. 비어 있으면 정상 확인됐다는 뜻.
        //   승인 화면이 이 값을 보고 "사람이 직접 확인해야 함"을 알 수 있어야 한다(2026-08-02).
        string? ntsSkippedReason = null;

        if (!string.IsNullOrWhiteSpace(ntsKey))
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                using var msg = new HttpRequestMessage(HttpMethod.Post,
                    $"https://api.odcloud.kr/api/nts-businessman/v1/status?serviceKey={Uri.EscapeDataString(ntsKey)}");
                msg.Content = new StringContent($"{{\"b_no\":[\"{bizNoNormalized}\"]}}",
                    Encoding.UTF8, "application/json");
                using var res = await http.SendAsync(msg, ct);
                if (!res.IsSuccessStatusCode)
                {
                    // 2026-08-02 봉합: 종전엔 status 코드만 남겨 원인을 못 좁혔다.
                    //   odcloud 는 실패 사유를 본문(JSON)에 담아 보낸다 —
                    //   키 만료/일일한도/파라미터 오류가 전부 여기서 갈린다.
                    //   본문 없이는 "국세청 장애"인지 "우리 키 문제"인지 영원히 알 수 없다(헌법 #15).
                    //   ⚠ 본문에 serviceKey 는 들어가지 않는다(쿼리스트링에만 있음) — 시크릿 유출 없음.
                    var errBody = await res.Content.ReadAsStringAsync(ct);
                    if (errBody.Length > 500) errBody = errBody[..500];
                    _logger.LogError("[LandingSignup] nts api fail status={Status} body={Body}",
                        (int)res.StatusCode, errBody);

                    // 🔴 P0 봉합 (2026-08-02): 국세청이 응답을 못 주면 '가입 전면 차단'이었다.
                    //   실제 발생 — 공공데이터포털 전환 작업(7/29 19:00 ~ 8/02 18:00)으로
                    //   기존 키가 -5("API 서버 오류")를 받아 신규 가입이 통째로 막혔다.
                    //   우리 잘못도, 고객 잘못도 아닌 사유로 영업이 멈추는 구조다.
                    //
                    //   ⇒ 체크섬(오프라인 계산, 외부 의존 0)으로 최소 관문은 통과시키고
                    //      그 사실을 반드시 기록한다. 체크섬은 휴업·폐업을 못 거른다 —
                    //      그건 국세청만 안다. 따라서 이건 '대체'가 아니라 '유예'다.
                    //      복구 후 백오피스 승인 단계에서 사람이 다시 본다(승인=사람 결재).
                    if (BizNoChecksum.IsValid(bizNoNormalized))
                    {
                        _logger.LogWarning(
                            "[LandingSignup] 국세청 무응답 → 체크섬 통과로 가입 진행 bizNo={Masked} status={Status}. " +
                            "⚠️ 휴업·폐업 여부 미확인 상태다. 백오피스 승인 시 반드시 사람이 확인할 것.",
                            BizNoChecksum.Mask(bizNoNormalized), (int)res.StatusCode);
                        ntsSkippedReason = $"국세청 무응답(HTTP {(int)res.StatusCode})";
                    }
                    else
                    {
                        // 체크섬조차 틀리면 명백한 오입력이다. 이건 국세청 없이도 판정된다.
                        return BadRequest(new { success = false, message = "올바르지 않은 사업자등록번호입니다. 번호를 다시 확인해주세요." });
                    }
                }
                else
                {
                    // 정상 응답 — 국세청이 판정한 사업 상태를 그대로 따른다.
                    var body = await res.Content.ReadAsStringAsync(ct);
                    using var doc = System.Text.Json.JsonDocument.Parse(body);
                    if (!doc.RootElement.TryGetProperty("data", out var arr) || arr.GetArrayLength() == 0)
                        return BadRequest(new { success = false, message = "국세청 응답 확인 실패. 잠시 후 다시 시도해주세요." });
                    var item = arr[0];
                    var bSttCd = item.TryGetProperty("b_stt_cd", out var e) ? e.GetString() ?? "" : "";
                    if (bSttCd != "01")
                    {
                        var msg2 = bSttCd switch
                        {
                            "02" => "휴업 상태 사업자입니다. 정상 사업자만 가입 가능합니다.",
                            "03" => "폐업 상태 사업자입니다. 정상 사업자만 가입 가능합니다.",
                            _ => "국세청에 등록되지 않은 사업자번호입니다."
                        };
                        return BadRequest(new { success = false, message = msg2 });
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[LandingSignup] nts api 호출 실패 bizNo={Masked}",
                    BizNoChecksum.Mask(bizNoNormalized));

                // 위 HTTP 실패 분기와 같은 이유의 폴백 — 타임아웃·DNS·TLS 등 예외 경로.
                //   2026-08-02 실측: 포털 전환 작업 중 -5 와 25초 타임아웃이 번갈아 났다.
                //   HTTP 오류만 막고 예외를 안 막으면 절반은 여전히 가입이 차단된다.
                if (BizNoChecksum.IsValid(bizNoNormalized))
                {
                    _logger.LogWarning(
                        "[LandingSignup] 국세청 호출 예외 → 체크섬 통과로 가입 진행 bizNo={Masked}. " +
                        "⚠️ 휴업·폐업 여부 미확인 상태다. 백오피스 승인 시 반드시 사람이 확인할 것.",
                        BizNoChecksum.Mask(bizNoNormalized));
                    ntsSkippedReason = "국세청 호출 실패(응답 없음)";
                }
                else
                {
                    return BadRequest(new { success = false, message = "올바르지 않은 사업자등록번호입니다. 번호를 다시 확인해주세요." });
                }
            }
        }

        var pepper = _config["Backoffice:BizNoPepper"] ?? throw new InvalidOperationException("Backoffice:BizNoPepper 미설정");
        var bizNoHash = ComputeHmacSha256(bizNoNormalized, pepper);

        try
        {
            await using var db = await OpenAsync(ct);

            // 가입 가능 요금제 확인 (DF-L-004-⑸ F1 · DC-742 · DC-745 · 작업지시서 20261223작2 §3 줄 1).
            //   가입 가능 = 본사 요금표의 「사용 중 + 보이기」 행 − 서비스 준비중. 이 자리가 마지막 관문이다.
            //   🔴 모든 쓰기(아래 옛 신청 DELETE 포함)보다 앞에 둔다 — 거절된 요청이 옛 신청을 지우면 안 된다.
            //   요금표를 못 읽으면 아래 catch 가 받아 기존 500 으로 끝난다(대체값으로 통과시키지 않는다).
            var signupPlan = await db.QueryFirstOrDefaultAsync<SignupPlanRow>(@"
                SELECT plan_id AS PlanId,
                       max_users AS MaxUsers
                FROM pricing_plans
                WHERE plan_id = @PlanId AND is_active = 1 AND is_visible = 1",
                new { PlanId = req.PlanType });
            // DB 정렬(utf8mb4_unicode_ci)은 대소문자 · 끝 공백을 안 가리므로 여기서 글자 그대로 한 번 더 맞댄다.
            if (signupPlan is null
                || !string.Equals(signupPlan.PlanId, req.PlanType, StringComparison.Ordinal)
                // ⬛ || ComingSoonPlanIds.Contains(signupPlan.PlanId, StringComparer.Ordinal))
                || ComingSoonPlanIds.Contains(signupPlan.PlanId, StringComparer.OrdinalIgnoreCase))
            {
                // 받은 값 원문은 남기지 않는다 — 길이만.
                _logger.LogWarning("[LandingSignup] 가입할 수 없는 요금제 — 거절(쓰기 0) planIdLength={Length}",
                    req.PlanType.Length);
                return BadRequest(new
                {
                    success = false,
                    message = "가입 처리 중 오류가 발생했습니다. 잠시 후 다시 시도해주세요."
                });
            }

            // 중복 가입 차단 — 사장님 결재 2026-06-08:
            //   "반려의 의미는 재가입 영구차단이 아니지. 가입조건 불충족이니 충족되면 가입이 되야지."
            //   "반려된 사업자는 중복체크에서 제외되야지. 승인된 사업자 번호가 아닌데."
            //   → approved·active 상태만 중복 차단. rejected는 재가입 허용.
            var existing = await db.QueryFirstOrDefaultAsync<long?>(
                "SELECT COUNT(*) FROM landing_signups WHERE biz_no_hash = @Hash AND status IN ('approved','active')",
                new { Hash = bizNoHash });

            if (existing.HasValue && existing.Value > 0)
            {
                _logger.LogInformation("[LandingSignup] duplicate active biz_no_hash email={Email}", req.Email);
                return BadRequest(new
                {
                    success = false,
                    message = "이미 활성 상태로 가입된 사업자번호입니다. 계정 분실은 '계정 분실/문의' 메뉴로 이동해주세요."
                });
            }

            // 봉합 v1.2.4 (2026-06-11): 5분 안 중복 저장 차단
            //   사장님 의중: "백오피스에 시리얼 요청 1건인데 왜 여러 건?"
            //   진범: 가입 폼 영역 중복 클릭 또는 race condition 영역
            //   봉합: 같은 사업자번호 + 5분 안 submitted 영역 있으면 차단
            var recentSubmitted = await db.QueryFirstOrDefaultAsync<long?>(@"
                SELECT COUNT(*) FROM landing_signups
                WHERE biz_no_hash = @Hash
                  AND status = 'submitted'
                  AND submitted_at > DATE_SUB(UTC_TIMESTAMP(), INTERVAL 5 MINUTE)",
                new { Hash = bizNoHash });
            if (recentSubmitted.HasValue && recentSubmitted.Value > 0)
            {
                _logger.LogWarning("[LandingSignup] duplicate within 5min biz_no_hash email={Email}", req.Email);
                return BadRequest(new
                {
                    success = false,
                    message = "이미 가입 신청이 진행 중입니다. 잠시 후 다시 시도해주세요."
                });
            }

            // 같은 사업자번호로 이전 신청(반려·미처리)이 있으면 정리 저장하기 — UNIQUE 충돌 방지
            await db.ExecuteAsync(
                "DELETE FROM landing_signups WHERE biz_no_hash = @Hash AND status NOT IN ('approved','active')",
                new { Hash = bizNoHash });

            // 가입 경로의 DNS 정리 호출은 뺐다 (결재 2026-10-27 · 같은 결재문 §7 (B) 「가입에서 DNS 삭제 제거」).
            //   남은 레코드 정리는 본사가 손으로 한다(#29) — 승인 때 오류로 드러난다.

            var signupToken = $"sgn-{Guid.NewGuid():N}";

            await db.ExecuteAsync(@"
                INSERT INTO landing_signups
                  (signup_token, biz_no_hash, company_name, email, phone, plan_type, desired_domain, reseller_code,
                   agree_terms, agree_privacy, status, submitted_at)
                VALUES
                  (@SignupToken, @BizNoHash, @CompanyName, @Email, @Phone, @PlanType, @DesiredDomain, @ResellerCode,
                   1, 1, 'submitted', UTC_TIMESTAMP())",
                new
                {
                    SignupToken = signupToken,
                    BizNoHash = bizNoHash,
                    req.CompanyName,
                    req.Email,
                    req.Phone,
                    req.PlanType,
                    DesiredDomain = desiredDomain,
                    req.ResellerCode
                });

            // 헌법 #20·#22 정합 — 가입 즉시 tenants에 메타 저장 (업무 데이터 0, status=pending)
            var tenantId = Guid.NewGuid().ToString();

            // 🔴 P0 봉합 (2026-08-02, DB 매니저 적발 — 삭제 기능의 선행 조건):
            //   종전: SELECT COUNT(*) + 1 FROM tenants  → T-{seq:D3}
            //   이건 시퀀스가 아니라 '현재 행 수'다. uq_tenant_code(00_backoffice_core.sql:136)는 UNIQUE 다.
            //
            //   왜 지금 고치나 — 삭제 기능과 공존이 불가능하기 때문이다:
            //     T-001~T-005 가 있는 상태에서 T-003 을 지우면 COUNT=4 → 다음 가입이 T-005 를 시도
            //     → 이미 존재 → uq_tenant_code 위반 → INSERT 실패 → catch → HTTP 500.
            //     그런데 landing_signups INSERT(:206)는 이 위에서 '이미 끝난' 뒤이고 트랜잭션도 없다.
            //     ⇒ 회사(tenants)는 안 만들어졌는데 신청서만 남는다. 그리고 그 다음 가입도 계속 실패한다.
            //        가입 흐름이 영구히 막힌다(헌법 #20 — 워크플로우는 절대 안 끊긴다).
            //
            //   봉합: 실제 발급된 최대 번호 + 1. 행을 지워도 번호가 되돌아가지 않는다(단조증가).
            //     SUBSTRING(tenant_code, 3) = 'T-' 접두사 제거. 형식이 다른 값은 CAST 가 0 이 되어 무해.
            //     COALESCE — 테이블이 비면 MAX 가 NULL 이므로 0 으로 떨어뜨려 첫 코드가 T-001 이 되게 한다.
            var maxSeq = await db.QueryFirstOrDefaultAsync<int>(
                @"SELECT COALESCE(MAX(CAST(SUBSTRING(tenant_code, 3) AS UNSIGNED)), 0)
                  FROM tenants
                  WHERE tenant_code LIKE 'T-%'");
            var tenantCode = $"T-{maxSeq + 1:D3}";

            // 데이터 흐름도 정정 (사장님 결재 2026-06-18 "길 B — 백오피스 평문 0건"):
            //   [이전] biz_no·ceo_name 평문을 tenants에 저장(2026-06-08 결재) → 헌법 #22 위반으로 회수.
            //   [현재] 백오피스는 사업자번호 평문을 1바이트도 보유·전달하지 않는다.
            //     - 사업자번호 검증은 landing_signups.biz_no_hash(HMAC) 매칭으로만 수행 (위 INSERT).
            //     - 사업자등록증 정보(사업자번호·대표자명)는 ERP 설치 시 고객사 로컬 local_company에만 저장.
            //       (ERP /setup/license Step1에서 사용자가 입력한 biz_no를 그대로 ERP가 보관 → 길 B)
            //   백오피스 tenants 보유 = 계정·연락처·구독 메타만 (헌법 #22 본사 데이터 최소주의 정합).
            //   개인정보보호법 리스크 차단: 본사가 사업자번호·대표자명을 안 가지면 본사가 털릴 일 없다.
            // 요금제 · 기본 계정 수 (D-1 · DC-747 · DC-753) — 위에서 가입 가능을 확인한 바로 그 요금표 행의 값을 적는다.
            //   적지 않으면 칸 기본값(basic · 3)이 들어가 고른 요금제와 다른 값이 설치 증표를 타고 ERP 까지 간다.
            //   담을 수 없는 계정 수는 여기서 막지 않고 요금표 저장 입구(PricingAdminController)가 막는다.
            // ⬛ [D-1 전]
            // INSERT INTO tenants
            //   (tenant_id, tenant_code, domain_alias, company_name, tel,
            //    reseller_id, status, trial_ends_at, db_host, db_name, license_key_hash,
            //    reseller_tier, created_at, updated_at)
            // VALUES
            //   (@TenantId, @TenantCode, @DomainAlias, @CompanyName, @Phone,
            //    NULL, 'pending', NULL, '', '', '', 0, UTC_TIMESTAMP(), UTC_TIMESTAMP())
            await db.ExecuteAsync(@"
                INSERT INTO tenants
                  (tenant_id, tenant_code, domain_alias, company_name, tel,
                   reseller_id, status, trial_ends_at, db_host, db_name, license_key_hash,
                   reseller_tier, max_users, subscription_tier, created_at, updated_at)
                VALUES
                  (@TenantId, @TenantCode, @DomainAlias, @CompanyName, @Phone,
                   NULL, 'pending', NULL, '', '', '', 0, @MaxUsers, @PlanId, UTC_TIMESTAMP(), UTC_TIMESTAMP())",
                new
                {
                    TenantId = tenantId,
                    TenantCode = tenantCode,
                    DomainAlias = desiredDomain,
                    req.CompanyName,
                    req.Phone,
                    signupPlan.MaxUsers,
                    signupPlan.PlanId
                });

            // S-2 대표 이메일 수집 (작14 B-0 · F-10 — 「가입 시 이메일」 칸 · 10/5 사장님 「명심」).
            //   🔴 INSERT 에 합치지 않고 별도 UPDATE + catch 인 이유: 칸(32_backoffice_s2_owner.sql)이
            //   운영에 아직 적용 전일 수 있다(HITPAN_BO_AUTO_MIGRATE 는 사장님이 켜는 값 — 켜짐 여부를
            //   이 코드가 보증 못 한다). 칸이 없다고 가입이 끊기면 안 된다(#20) — 그 경우 경고 로그만
            //   남기고 가입은 그대로 진행한다(#15 빈 catch 금지 — 한 줄 이상 기록).
            try
            {
                await db.ExecuteAsync(
                    "UPDATE tenants SET owner_email = @Email WHERE tenant_id = @TenantId",
                    new { req.Email, TenantId = tenantId });
            }
            catch (MySqlException ex)
            {
                _logger.LogWarning(ex,
                    "[LandingSignup] S-2 owner_email 기록 실패 — 가입은 계속 (칸 미적용 가능성 · 32_backoffice_s2_owner.sql 적용 여부 확인)");
            }

            // 🔴 20261015작B1 B-5 (G3) — 가입 토큰은 **원문을 로그에 남기지 않는다**.
            //   선례(같은 레포·같은 규범): TelemetryController.cs:106 주석 "원문은 여기서만 쓰고 절대 저장·로깅하지 않는다"
            //   + :118 이 해시만 남긴다. 이 줄도 그 규범을 따른다.
            _logger.LogInformation("[LandingSignup] submitted token={Token} tenant={TenantCode} email={Email} plan={Plan}",
                MaskToken(signupToken), tenantCode, req.Email, req.PlanType);

            // 신청 접수 안내 메일 (헌법 #20·#22·#35 정합 — 고객사 코드는 백오피스 PK 영역, 고객 노출 절대 금지)
            // 사장님 결재 2026-06-08: tenantCode 메일에 저장하지 않음. 시리얼 키는 백오피스 승인 후 별도 발송.
            // 🔴 20261015작B1 B-4 (G2) — `_ = …` 로 버리던 자리. 발송기는 미설정이면 정직하게 false 를
            //   돌려주는데 그 false 를 버려서 **아무도 메일 실패를 몰랐다**. 이제 기다리고 결과를 남긴다.
            //   가입 흐름은 끊지 않는다(#20) — 메일이 안 가도 가입은 접수된다.
            await ReportMailAsync(_email.SendAsync(req.Email,
                    "[히트판] 가입 신청 접수 완료",
                    BuildSignupReceivedHtml(req.CompanyName),
                    ct),
                "가입 신청 접수 완료", req.Email);

            return Ok(new
            {
                success = true,
                message = "가입 신청이 접수되었습니다. 인증 단계로 이동합니다.",
                signupToken
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[LandingSignup] submit failed email={Email}", req.Email);
            return StatusCode(500, new
            {
                success = false,
                message = "가입 처리 중 오류가 발생했습니다. 잠시 후 다시 시도해주세요."
            });
        }
    }

    // 입구 비활성 (결재 2026-10-27 · docs/운영기록/20261027_결재_베타로드맵_사장님최종_기준선_G0착수.md §7 ①).
    //   [NonAction] — 서버 라우트에 등록하지 않는다. 활성·시리얼은 본사 승인(SignupsAdminController) 경로에서만 나간다.
    //   아래 속성·본문은 보존한다(#1 · 되돌림 1줄).
    [NonAction]
    [HttpPost("confirm-payment")]
    [AllowAnonymous]
    public async Task<IActionResult> ConfirmPayment([FromBody] ConfirmPaymentRequest req, CancellationToken ct)
    {
        if (req is null || string.IsNullOrWhiteSpace(req.SignupToken))
            return BadRequest(new { success = false, message = "signup_token 누락" });

        try
        {
            await using var db = await OpenAsync(ct);

            var signup = await db.QueryFirstOrDefaultAsync<SignupRow>(
                @"SELECT company_name AS CompanyName, status AS Status, email AS Email
                  FROM landing_signups WHERE signup_token = @Token",
                new { Token = req.SignupToken });

            if (signup is null)
                return BadRequest(new { success = false, message = "유효하지 않은 signup_token" });

            await db.ExecuteAsync(
                "UPDATE landing_signups SET status = 'paid' WHERE signup_token = @Token",
                new { Token = req.SignupToken });

            // 라이선스 키 저장 (HITP-XXXX-XXXX-XXXX-XXXX, Crockford Base32)
            // 헌법 #22 — tenants에는 HMAC 해시만, 평문은 응답 1회 (헌법 정합)
            var licenseKey = GenerateLicenseKey();
            var licensePepper = _config["License:Pepper"] ?? throw new InvalidOperationException("License:Pepper 미설정");
            var licenseHash = ComputeHmacSha256(licenseKey, licensePepper);

            var affected = await db.ExecuteAsync(
                @"UPDATE tenants
                  SET status = 'active', license_key_hash = @Hash, updated_at = UTC_TIMESTAMP()
                  WHERE company_name = @CompanyName AND status = 'pending'",
                new { Hash = licenseHash, signup.CompanyName });

            // 🔴 20261015작B1 B-5 (G3 · 경보 1665 의 바로 그 줄) — 토큰 원문 → 마스킹.
            _logger.LogInformation("[LandingSignup] payment confirmed token={Token} tenants_updated={Cnt} license_issued=1",
                MaskToken(req.SignupToken), affected);

            // 저장 완료 2026-06-08 (브라운킴 PM) — 결제 완료 저장 저장한 영역 ERP 저장할 영역 webhook 저장.
            // 사장님 결재 저장 = 카운트 저장 저장한 영역 = 결제 완료 저장 영역. 헌법 #20·#35 정합.
            var tenantIdForWebhook = await db.QueryFirstOrDefaultAsync<string?>(
                "SELECT CAST(tenant_id AS CHAR) FROM tenants WHERE company_name = @CompanyName AND status = 'active' ORDER BY created_at DESC LIMIT 1",
                new { signup.CompanyName });
            if (!string.IsNullOrEmpty(tenantIdForWebhook))
            {
                await _webhook.EmitSubscriptionChangedAsync(tenantIdForWebhook, ct);
                _logger.LogInformation("[LandingSignup] webhook 저장 tenant={Tid}", tenantIdForWebhook);
            }

            // 라이선스 키(부모계정ID) 이메일 송부 (헌법 #35 — 본사 백오피스가 직접 부여)
            // SMTP 미저장 시 로그만, 가입 흐름은 중단 없음
            if (!string.IsNullOrWhiteSpace(signup.Email))
            {
                // 🔴 20261015작B1 B-4 (G2) — 여기가 가장 아픈 자리였다. 라이선스 키 메일이 안 가면
                //   고객은 설치를 시작할 수 없는데, 버려진 false 때문에 본사도 몰랐다.
                //   이제 결과를 남긴다. 결제 확인 흐름은 끊지 않는다(#20).
                await ReportMailAsync(_email.SendAsync(signup.Email,
                        "[히트판] 가입 완료 — 부모 계정ID(라이선스 키)",
                        BuildLicenseHtml(signup.CompanyName, licenseKey),
                        ct),
                    "가입 완료 라이선스 키", signup.Email);
            }

            return Ok(new
            {
                success = true,
                message = "결제가 확인되었습니다.",
                licenseKey
            });
        }
        catch (Exception ex)
        {
            // 🔴 20261015작B1 B-5 (G3) — 실패 경로도 원문을 남기지 않는다.
            //   실패 로그가 가장 많이 복사·전달된다 ⇒ 여기 원문이 남으면 가장 멀리 퍼진다.
            _logger.LogError(ex, "[LandingSignup] confirm payment failed token={Token}", MaskToken(req.SignupToken));
            return StatusCode(500, new { success = false, message = "결제 확인 중 오류가 발생했습니다." });
        }
    }

    private async Task<MySqlConnection> OpenAsync(CancellationToken ct)
    {
        var cs = _config.GetConnectionString("BackofficeDb")
                 ?? _config.GetConnectionString("Default")
                 ?? throw new InvalidOperationException("ConnectionStrings:BackofficeDb 미설정");
        var c = new MySqlConnection(cs);
        await c.OpenAsync(ct);
        return c;
    }

    private static string ComputeHmacSha256(string data, string key)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string GenerateLicenseKey()
    {
        // I·L·O·U·0·1 제외 (오인 방지) — Crockford Base32 변형
        const string alphabet = "ABCDEFGHJKMNPQRSTVWXYZ23456789";
        Span<byte> buf = stackalloc byte[16];
        RandomNumberGenerator.Fill(buf);
        var sb = new StringBuilder("HITP", 24);
        for (int i = 0; i < 16; i++)
        {
            if (i % 4 == 0) sb.Append('-');
            sb.Append(alphabet[buf[i] % alphabet.Length]);
        }
        return sb.ToString();
    }

    // 서비스 준비중 요금제 id (DC-745) — 랜딩 PricingPage.razor.cs 의 같은 이름 목록과 늘 같아야 한다.
    //   둘이 어긋나면 SignupPlanMatchGateTests 가 빨강이 된다. 서비스를 시작하면 두 곳에서 함께 뺀다.
    //   두 철자를 두고 대소문자를 가리지 않는 까닭도 그 파일에 적었다.
    // ⬛ private static readonly string[] ComingSoonPlanIds = { "enterprise" };
    private static readonly string[] ComingSoonPlanIds = { "enterprise", "enterprice" };

    // 가입 가능 확인이 읽은 요금표 행. 두 값 모두 회사 대기행에 그대로 적는다(D-1 · 두 번 읽지 않음 · 설계 §4 · §8).
    private class SignupPlanRow
    {
        public string PlanId { get; set; } = "";
        public int MaxUsers { get; set; }
    }

    public class SignupRequest
    {
        [Required] public string CompanyName { get; set; } = "";
        // 사용자 편의: 하이픈·공백·점 등 구분자 허용. 컨트롤러에서 숫자 10자리로 정규화 후 길이 검증.
        [Required] public string BizNo { get; set; } = "";
        [Required] public string CeoName { get; set; } = "";
        [Required, EmailAddress] public string Email { get; set; } = "";
        [Required] public string Phone { get; set; } = "";
        [Required] public string PlanType { get; set; } = "basic";

        // 사장님 결재 2026-06-09 — 고객 입력 ERP 주소 별칭. 헌법 #22 정합 (테넌트 코드 노출 금지).
        // 형식·중복·예약어 검증은 DomainAliasController와 동일 로직, 가입 시 재검증.
        [Required] public string DesiredDomain { get; set; } = "";

        public string? ResellerCode { get; set; }
        [Required] public bool AgreeTerms { get; set; }
        [Required] public bool AgreePrivacy { get; set; }
    }

    public record ConfirmPaymentRequest(string SignupToken);

    private class SignupRow
    {
        public string CompanyName { get; set; } = "";
        public string Status { get; set; } = "";
        public string Email { get; set; } = "";
    }

    // ══════════════════════════════════════════════════════════════════════════
    // 🔴 20261015작B1 B-5 (G3) — 가입 토큰 로그 마스킹
    //
    // 왜 「앞 4자」가 아니라 해시인가:
    //   토큰 모양이 `sgn-` + GUID("N") 32자다. 앞 4자는 전부 `sgn-` 이라 **구별값이 0** 이고,
    //   그 뒤를 조금 남기면 남긴 만큼 그대로 유출이다. 조사에 필요한 것은 「같은 토큰이냐」뿐이다.
    //   ⇒ 같은 레포의 정반대 선례를 따른다: TelemetryController.cs:106 주석
    //      "원문은 여기서만 쓰고 절대 저장·로깅하지 않는다" + :118 이 해시만 남긴다.
    //
    // 🔴 Pepper 를 쓰지 않는다(HMAC 아님): 이 값은 대조용 표식일 뿐 인증에 쓰이지 않고,
    //   Pepper 미설정 시 예외를 던지면 **로그 한 줄이 가입 흐름을 깨뜨린다**(#20).
    //   토큰 자체가 128bit 난수라 사전공격 대상이 아니다.
    private static string MaskToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return "(없음)";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return "sha256:" + Convert.ToHexString(hash)[..12].ToLowerInvariant();
    }

    // ══════════════════════════════════════════════════════════════════════════
    // 🔴 20261015작B1 B-4 (G2) — 버려지던 발송 결과를 받아 남긴다
    //
    // 발송기는 자격증명 미저장이면 **정직하게 false** 를 돌려준다(EmailSender.cs:60-66).
    // 그런데 호출자가 `_ = _email.SendAsync(…)` 로 버려서 「메일이 안 갔다」를 아무도 몰랐다.
    //
    // 🔴 흐름은 끊지 않는다(#20): 메일이 실패해도 가입·결제확인은 그대로 성공으로 돌려준다.
    //   그래서 await 를 try 로 감싼다 — 발송기 안에서 예상 못 한 예외가 나와도
    //   바깥 catch(롤백·500)로 번지면 **이미 커밋된 가입이 실패로 보고된다**.
    private async Task ReportMailAsync(Task<bool> sending, string what, string toEmail)
    {
        try
        {
            var ok = await sending;
            if (ok)
            {
                _logger.LogInformation("[LandingSignup] 메일 발송 성공 what={What} to={To}", what, toEmail);
            }
            else
            {
                // 🔴 이 한 줄이 이 차수의 요점이다. 표(bo_email_send_history)에도 같은 사실이 1행 남는다.
                _logger.LogWarning(
                    "[LandingSignup] 메일 발송 실패 what={What} to={To} — 가입 흐름은 계속한다. 사유는 bo_email_send_history 를 보라.",
                    what, toEmail);
            }
        }
        catch (Exception ex)
        {
            // #15 — 삼키지 않는다. #20 — 그래도 흐름은 안 깬다.
            _logger.LogWarning(ex, "[LandingSignup] 메일 발송 중 예외 what={What} to={To} — 가입 흐름은 계속한다.", what, toEmail);
        }
    }

    // 사장님 결재 2026-06-08 — 고객사 코드(tenantCode)는 백오피스 PK 영역, 고객 메일 노출 절대 금지.
    // 베타1 정합 — 결제 안내 제거. 본사 검토 후 시리얼 키 이메일 자동 발송.
    private static string BuildSignupReceivedHtml(string companyName) => $@"
<div style='font-family:-apple-system,BlinkMacSystemFont,Pretendard,Segoe UI,Roboto,sans-serif;max-width:560px;margin:0 auto;padding:32px;color:#1A2B4A;'>
  <h2 style='color:#0F6E56;margin:0 0 16px;'>가입 신청이 접수되었습니다</h2>
  <p>안녕하세요, <b>{System.Net.WebUtility.HtmlEncode(companyName)}</b> 담당자님.</p>
  <p>히트판 ERP 가입 신청이 정상 접수되었습니다.</p>
  <div style='background:#F0FAF6;border:1px solid #C7E9D9;border-radius:12px;padding:16px;margin:20px 0;'>
    <p style='margin:0;color:#0F6E56;font-size:14px;line-height:1.7;'>
      본사에서 사업자등록증과 입력 정보를 검토한 뒤, 본 이메일 주소로 <b>시리얼 키</b>를 즉시 발송해 드립니다.<br/>
      보통 영업시간 내 1시간 이내 처리됩니다.
    </p>
  </div>
  <p style='margin-top:24px;color:#6B7280;font-size:13px;'>이 메일은 발신 전용입니다. 문의는 support@hitpan.kr 로 부탁드립니다.</p>
</div>";

    private static string BuildLicenseHtml(string companyName, string licenseKey) => $@"
<div style='font-family:-apple-system,BlinkMacSystemFont,Pretendard,Segoe UI,Roboto,sans-serif;max-width:560px;margin:0 auto;padding:32px;color:#1A2B4A;'>
  <h2 style='color:#0F6E56;margin:0 0 16px;'>가입이 완료되었습니다</h2>
  <p>안녕하세요, <b>{System.Net.WebUtility.HtmlEncode(companyName)}</b> 담당자님.</p>
  <p>결제가 확인되어 히트판 ERP 부모 계정ID(라이선스 키)가 발급되었습니다.</p>
  <div style='background:#0F6E56;color:#fff;border-radius:12px;padding:20px;margin:20px 0;text-align:center;'>
    <div style='font-size:13px;opacity:0.85;margin-bottom:6px;'>부모 계정ID (라이선스 키)</div>
    <div style='font-size:22px;font-weight:700;letter-spacing:2px;font-family:Consolas,Monaco,monospace;'>{licenseKey}</div>
  </div>
  <p><b>중요:</b> 이 키는 <u>한 번만 발급</u>되며, 분실 시 본인확인 후 재발급됩니다. 안전한 곳에 보관해주세요.</p>
  <p>다음 단계에서 히트판 ERP 설치 프로그램을 다운로드하시고, 설치 중 이 키를 입력하시면 자동으로 회사 정보가 반영됩니다.</p>
  <p style='margin-top:24px;color:#6B7280;font-size:13px;'>이 메일은 발신 전용입니다. 문의는 support@hitpan.kr 로 부탁드립니다.</p>
</div>";
}
