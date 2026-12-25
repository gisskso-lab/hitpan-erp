using System.Data;
using Dapper;
using HitPan.Application.DTOs.Auth;
using HitPan.Application.Interfaces;
using HitPan.Contracts.Legal;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

// 첫 로그인 약관 4건 강제 동의 (헌법 #24·#22·#27 정합)
// 미들웨어 영역 = JWT 인증 직후 동의 여부 검증 → 미동의 시 /api/* 차단
[ApiController]
[Route("api/auth/terms")]
[Authorize]
public class TermsConsentController : ControllerBase
{
    // 서버 차단(TermsConsentMiddleware) · 로그인(AuthController)과 같은 판. 셋이 갈리면 약관 화면과 본 화면을 되풀이해 오간다
    //   (TermsConsentGateDbTests 가 상태 답과 서버 차단을 같은 기록으로 함께 잰다).
    private const string CurrentTermsVersion = RequiredTerms.Version;

    /// <summary>동의 저장이 실패했을 때 고객이 읽는 글.</summary>
    public const string SaveFailedMessage =
        "약관 동의를 저장하지 못했습니다. 잠시 후 다시 눌러 주세요. 계속 안 되면 고객센터로 연락 주세요.";

    /// <summary>
    /// 지금 판이 아닌 판으로 동의를 보냈을 때 고객이 읽는 글. 업데이트 전에 열어 둔 화면이 옛 판을 보낸다.
    /// 저장하면 서버 차단이 그대로 막아 약관 화면을 되풀이하게 되므로 저장하지 않는다.
    /// </summary>
    public const string StaleVersionMessage = "화면을 새로고침한 뒤 다시 동의해 주세요.";

    private readonly IDbConnection _db;
    private readonly ITermsConsentService _terms;
    private readonly ILogger<TermsConsentController> _logger;

    // ⬛ [낡은 줄 · DF-E-323-⑷] public TermsConsentController(IDbConnection db) => _db = db;
    public TermsConsentController(IDbConnection db, ITermsConsentService terms, ILogger<TermsConsentController> logger)
    {
        _db = db;
        _terms = terms;
        _logger = logger;
    }

    [HttpGet("status")]
    public async Task<IActionResult> GetStatus(CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        var userId = HttpContext.Items["UserId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId) || string.IsNullOrEmpty(userId)) return Forbid();

        // ⬛ [낡은 몸 · DF-E-323-⑷] 서버 차단과 기준이 다르던 옛 조회 — 지금은 TermsConsentService 하나를 쓴다.
        // ⬛ if (_db.State != ConnectionState.Open) _db.Open();
        // ⬛ var row = await _db.QueryFirstOrDefaultAsync<dynamic>(… SELECT consent_id, terms_version, agreed_at FROM user_terms_consent
        // ⬛     WHERE tenant_id=@Tid AND user_id=@Uid ORDER BY agreed_at DESC LIMIT 1 …);
        // ⬛ row is null → HasAgreed=false · 있으면 HasAgreed=true
        // ⬛ catch (Exception) { return Ok(new TermsConsentStatus { HasAgreed = false }); }
        try
        {
            return Ok(await _terms.GetStatusAsync(tenantId, userId, CurrentTermsVersion, ct));
        }
        catch (Exception ex)
        {
            // 못 읽으면 「미동의」로 답하지 않는다 — 서버 차단도 이때는 통과시킨다. 미동의로 답하면 갈 곳이 약관 화면뿐이 된다.
            _logger.LogWarning(ex, "약관 동의 상태 조회 실패: tenant={Tenant} user={User}", tenantId, userId);
            return Ok(new TermsConsentStatus { HasAgreed = false, CheckFailed = true });
        }
    }

    [HttpPost("agree")]
    public async Task<IActionResult> Agree([FromBody] TermsConsentRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        var userId = HttpContext.Items["UserId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId) || string.IsNullOrEmpty(userId)) return Forbid();

        // 필수 4건 검증 (전자상거래법 정합)
        if (!request.AgreeService || !request.AgreePrivacy ||
            !request.AgreeSubscription || !request.AgreeDataOwnership)
        {
            return BadRequest(new { message = "필수 약관 4건 모두 동의해야 합니다." });
        }

        // 지금 판이 아닌 동의는 저장하지 않는다 — 업데이트 전에 열어 둔 화면이 옛 판을 보낸다(DC-755).
        if (!string.Equals(request.TermsVersion, CurrentTermsVersion, StringComparison.Ordinal))
        {
            return BadRequest(new { message = StaleVersionMessage });
        }

        var consentId = Guid.NewGuid().ToString();
        var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
        var agreedAt = DateTime.UtcNow;

        // ⬛ [낡은 줄 · DF-E-323-⑷] if (_db.State != ConnectionState.Open) _db.Open();  — 연결 실패도 저장 실패로 답하려고 아래 try 안으로 옮김

        try
        {
            if (_db.State != ConnectionState.Open) _db.Open();

            await _db.ExecuteAsync(
                @"INSERT INTO user_terms_consent
                    (consent_id, tenant_id, user_id, terms_version,
                     agree_service, agree_privacy, agree_subscription, agree_data_ownership,
                     agree_marketing, client_ip, agreed_at)
                  VALUES
                    (@Cid, @Tid, @Uid, @Ver,
                     @S, @P, @Sub, @D,
                     @M, @Ip, @At)",
                new
                {
                    Cid = consentId, Tid = tenantId, Uid = userId, Ver = request.TermsVersion,
                    S = request.AgreeService, P = request.AgreePrivacy,
                    Sub = request.AgreeSubscription, D = request.AgreeDataOwnership,
                    M = request.AgreeMarketing ?? false,
                    Ip = clientIp, At = agreedAt
                });
        }
        catch (Exception ex)
        {
            // ⬛ [낡은 몸 · DF-E-323-⑷] 테이블 부재 환경 = audit skip + 동의 처리는 OK (베타 1주차 정합)
            // ⬛ return Ok(new TermsConsentResponse { ConsentId = consentId, AgreedAt = agreedAt, ClientIp = clientIp, TermsVersion = request.TermsVersion });
            // 저장이 안 됐으면 안 됐다고 답한다. 화면은 그 자리에 남아 다시 누를 수 있다.
            _logger.LogWarning(ex, "약관 동의 저장 실패: tenant={Tenant} user={User}", tenantId, userId);
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = SaveFailedMessage });
        }

        return Created($"/api/auth/terms/{consentId}", new TermsConsentResponse
        {
            ConsentId = consentId,
            AgreedAt = agreedAt,
            ClientIp = clientIp,
            TermsVersion = request.TermsVersion
        });
    }
}
