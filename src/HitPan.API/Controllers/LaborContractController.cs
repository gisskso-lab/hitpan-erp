using HitPan.API.Security;
using HitPan.Application.DTOs.ESign;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

/// <summary>
/// 전자근로계약서 API 컨트롤러.
/// 워크플로우: 생성(draft) → 발송(sent) → 서명첨부(signed)
/// - 생성/발송: TenantAdmin 전용
/// - 목록/상세: TenantOnly (본인 계약서는 일반 사원도 조회 가능)
/// </summary>
[ApiController]
[Route("api/labor-contracts")]
[Authorize(Policy = "TenantOnly")]
public sealed class LaborContractController : ControllerBase
{
    private const string Menu = "RESIGNATION";   // 「입사/퇴사」

    private readonly ILaborContractService _labor;
    private readonly IPermissionService _permission;
    private readonly ILogger<LaborContractController> _logger;

    // ⬛ 이전 생성자: public LaborContractController(ILaborContractService labor)
    public LaborContractController(ILaborContractService labor, IPermissionService permission,
        ILogger<LaborContractController> logger)
    {
        _labor = labor;
        _permission = permission;
        _logger = logger;
    }

    // 20261229 DC-773 결함 1 — 권한 확인
    private Task<StaffScope> ScopeAsync(CancellationToken ct) =>
        StaffScope.ResolveAsync(HttpContext, _permission, Menu, _logger, ct);

    private ObjectResult Denied(string message) =>
        StatusCode(StatusCodes.Status403Forbidden, new { message });

    /// <summary>근로계약서 목록 조회 (?employeeId=&status=).</summary>
    [HttpGet]
    public async Task<IActionResult> GetList(
        [FromQuery] string? employeeId,
        [FromQuery] string? status,
        CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var scope = await ScopeAsync(ct).ConfigureAwait(false);
        var list = await _labor.GetListAsync(tenantId, scope.SeesAll ? employeeId : null, status,
            scope.SeesAll, scope.EmployeeId, ct).ConfigureAwait(false);
        return Ok(list);
    }

    /// <summary>근로계약서 상세 조회.</summary>
    [HttpGet("{id}")]
    public async Task<IActionResult> Get(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var dto = await _labor.GetAsync(id, tenantId, ct).ConfigureAwait(false);
        if (dto is null) return NotFound();

        // 20261229 결함 1 — 권한 확인
        var scope = await ScopeAsync(ct).ConfigureAwait(false);
        if (!scope.SeesAll && (!IsMine(dto, scope) || dto.Status == "draft"))
            return Denied("볼 권한이 없습니다.");

        return Ok(dto);
    }

    private static bool IsMine(LaborContractDto dto, StaffScope scope) =>
        scope.EmployeeId is not null && string.Equals(dto.EmployeeId, scope.EmployeeId, StringComparison.OrdinalIgnoreCase);

    /// <summary>근로계약서 생성 (TenantAdmin 전용).</summary>
    [HttpPost]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Create([FromBody] CreateLaborContractRequest req, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        var userId = HttpContext.Items["UserId"]?.ToString() ?? User.FindFirst("sub")?.Value ?? "";
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        try
        {
            var contractId = await _labor.CreateAsync(req, tenantId, userId, ct).ConfigureAwait(false);
            return Ok(new { contractId });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>근로계약서 발송 (TenantAdmin 전용).</summary>
    [HttpPost("{id}/send")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Send(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        var userId = HttpContext.Items["UserId"]?.ToString() ?? User.FindFirst("sub")?.Value ?? "";
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        try
        {
            await _labor.SendAsync(id, tenantId, userId, ct).ConfigureAwait(false);
            return Ok();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>전자서명 기록 첨부 (서명 완료 처리).</summary>
    [HttpPost("{id}/sign")]
    public async Task<IActionResult> AttachSignature(string id, [FromBody] AttachSignatureRequest req, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        // 20261229 결함 1 — 권한 확인
        var scope = await ScopeAsync(ct).ConfigureAwait(false);
        if (!scope.IsOwner)
        {
            var dto = await _labor.GetAsync(id, tenantId, ct).ConfigureAwait(false);
            if (dto is null) return NotFound();
            if (!IsMine(dto, scope)) return Denied("본인 계약서에만 서명할 수 있습니다.");
        }

        try
        {
            await _labor.AttachSignatureAsync(id, req.EsignId, tenantId, scope.IsOwner, scope.EmployeeId, ct).ConfigureAwait(false);
            return Ok();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
