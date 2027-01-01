using HitPan.API.Security;
using HitPan.Application.DTOs.ESign;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

/// <summary>
/// 전자서명 API 컨트롤러.
/// - 간편인증 4종 (kakao/toss/finance/pass): 현재 Mock 모드로 동작
/// - 수동 3종 (manual_upload/handwritten/admin_verified): 파일/이미지/사유 기반 기록
/// </summary>
[ApiController]
[Route("api/esign")]
[Authorize(Policy = "TenantOnly")]
public sealed class ESignController : ControllerBase
{
    private const string Menu = "RESIGNATION";   // 「입사/퇴사」

    private readonly IESignatureService _esign;
    private readonly ILaborContractService _labor;
    private readonly IPermissionService _permission;
    private readonly ILogger<ESignController> _logger;

    // ⬛ 이전 생성자: public ESignController(IESignatureService esign)
    public ESignController(IESignatureService esign, ILaborContractService labor, IPermissionService permission,
        ILogger<ESignController> logger)
    {
        _esign = esign;
        _labor = labor;
        _permission = permission;
        _logger = logger;
    }

    // 20261229 DC-773 결함 1 — 권한 확인
    private Task<StaffScope> ScopeAsync(CancellationToken ct) =>
        StaffScope.ResolveAsync(HttpContext, _permission, Menu, _logger, ct);

    private string? CallerUserId() => HttpContext.Items["UserId"]?.ToString();

    private ObjectResult Denied(string message) =>
        StatusCode(StatusCodes.Status403Forbidden, new { message });

    /// <summary>전자서명 기록 목록 조회.</summary>
    [HttpGet]
    public async Task<IActionResult> GetList(
        [FromQuery] string? documentType,
        [FromQuery] string? documentId,
        CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var scope = await ScopeAsync(ct).ConfigureAwait(false);
        var list = await _esign.GetListAsync(tenantId, documentType, documentId,
            scope.SeesAll, CallerUserId(), scope.EmployeeId, ct).ConfigureAwait(false);
        return Ok(list);
    }

    /// <summary>전자서명 기록 상세 조회.</summary>
    [HttpGet("{id}")]
    public async Task<IActionResult> Get(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var dto = await _esign.GetAsync(id, tenantId, ct).ConfigureAwait(false);
        if (dto is null) return NotFound();

        // 20261229 결함 1 — 권한 확인
        var scope = await ScopeAsync(ct).ConfigureAwait(false);
        if (!scope.SeesAll
            && !await _esign.IsOwnRecordAsync(id, tenantId, CallerUserId(), scope.EmployeeId, ct).ConfigureAwait(false))
            return Denied("볼 권한이 없습니다.");

        return Ok(dto);
    }

    /// <summary>전자서명 기록 생성.</summary>
    [HttpPost("sign")]
    public async Task<IActionResult> Sign([FromBody] ESignRequestDto req, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        var userId = HttpContext.Items["UserId"]?.ToString() ?? User.FindFirst("sub")?.Value ?? "";
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        // 20261229 결함 1 — 권한 확인
        var scope = await ScopeAsync(ct).ConfigureAwait(false);
        if (!scope.IsOwner)
        {
            if (!string.Equals(req.DocumentType, "labor_contract", StringComparison.Ordinal))
                return Denied("서명할 권한이 없습니다.");
            if (string.Equals(req.Provider, "admin_verified", StringComparison.OrdinalIgnoreCase))
                return Denied("관리자 대리확인은 대표 계정에서만 할 수 있습니다.");

            var contract = await _labor.GetAsync(req.DocumentId, tenantId, ct).ConfigureAwait(false);
            if (contract is null || scope.EmployeeId is null
                || !string.Equals(contract.EmployeeId, scope.EmployeeId, StringComparison.OrdinalIgnoreCase))
                return Denied("본인 계약서에만 서명할 수 있습니다.");
            if (contract.Status != "sent")
                return BadRequest(new { message = "발송된 계약서에만 서명할 수 있습니다." });
        }

        // 네트워크 메타 수집 (감사·위변조 방지)
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "";
        var ua = HttpContext.Request.Headers.UserAgent.ToString();
        var deviceId = HttpContext.Request.Headers["X-Device-Id"].ToString();

        try
        {
            var result = await _esign.SignAsync(req, tenantId, userId, ip, ua, deviceId, ct).ConfigureAwait(false);
            return Ok(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>전자서명 무효화 (TenantAdmin 전용).</summary>
    [HttpPost("{id}/void")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Void(string id, [FromBody] VoidESignRequest req, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        var userId = HttpContext.Items["UserId"]?.ToString() ?? User.FindFirst("sub")?.Value ?? "";
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        try
        {
            await _esign.VoidAsync(id, tenantId, userId, req.Reason, ct).ConfigureAwait(false);
            return Ok();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
