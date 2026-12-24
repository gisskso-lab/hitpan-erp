using HitPan.API.Authorization;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

/// <summary>월마감 API — 마감/재오픈/조회</summary>
[ApiController]
[Route("api/monthly-closing")]
// 20261225 DC-753 · DF-E-009-⑤ — 클래스 「대표만」 + 함수 「직원도」는 둘 다 지나야 해서 조회까지 막혔다. 클래스는 회사 직원, 쓰기는 함수마다 대표만
// ⬛ 이전 클래스 문: [Authorize(Policy = "TenantAdminOnly")]
[Authorize(Policy = "TenantOnly")]
public class MonthlyClosingController : ControllerBase
{
    private readonly IMonthlyClosingService _svc;

    public MonthlyClosingController(IMonthlyClosingService svc) => _svc = svc;

    /// <summary>최근 12개월 마감 현황</summary>
    [HttpGet]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("MONTHLY_CLOSING", "view")]
    public async Task<IActionResult> GetStatus(CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        return Ok(await _svc.GetStatusAsync(tenantId, ct));
    }

    /// <summary>월마감 처리</summary>
    [HttpPost("close")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Close([FromBody] CloseMonthRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        var userId = HttpContext.Items["UserId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId) || string.IsNullOrEmpty(userId)) return Forbid();
        await _svc.CloseAsync(request, tenantId, userId, ct);
        return Ok(new { message = $"{request.YearMonth} 마감 완료" });
    }

    /// <summary>월마감 재오픈 (관리자 전용)</summary>
    [HttpPost("reopen")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Reopen([FromBody] ReopenMonthRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        var userId = HttpContext.Items["UserId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId) || string.IsNullOrEmpty(userId)) return Forbid();
        await _svc.ReopenAsync(request, tenantId, userId, ct);
        return Ok(new { message = $"{request.YearMonth} 재오픈 완료" });
    }

    /// <summary>특정 날짜가 마감 상태인지 확인</summary>
    [HttpGet("check")]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("MONTHLY_CLOSING", "view")]
    public async Task<IActionResult> Check([FromQuery] DateTime date, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        var closed = await _svc.IsClosedAsync(tenantId, date, ct);
        return Ok(new { date, closed });
    }
}
