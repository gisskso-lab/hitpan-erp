using HitPan.API.Authorization;
using HitPan.API.Security;
using HitPan.API.Services;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

/// <summary>
/// 연차 신청/승인/반려 API 컨트롤러이다.
/// </summary>
[ApiController]
[Route("api/leave-requests")]
[Authorize]
public sealed class LeaveRequestController : ControllerBase
{
    private readonly ILeaveRequestService _leaveRequestService;
    private readonly IPermissionService _permission;
    private readonly ILogger<LeaveRequestController> _logger;

    // ⬛ 이전 생성자: public LeaveRequestController(ILeaveRequestService leaveRequestService)
    public LeaveRequestController(ILeaveRequestService leaveRequestService, IPermissionService permission,
        ILogger<LeaveRequestController> logger)
    {
        _leaveRequestService = leaveRequestService;
        _permission = permission;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> GetList([FromQuery] string? employeeId, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        // 20261229 DC-773 결함 2 — 권한 확인
        var scope = await StaffScope.ResolveAsync(HttpContext, _permission, "HR", _logger, ct).ConfigureAwait(false);
        var list = await _leaveRequestService.GetListAsync(
            tenantId, scope.SeesAll ? employeeId : null, scope.SeesAll, scope.EmployeeId, ct, UserId()).ConfigureAwait(false);
        return Ok(list);
    }

    /// <summary>
    /// 작20260429 (사장님 결재): 대시보드 월간 연차 캘린더.
    /// </summary>
    // 20261225 DC-753 · DF-E-291-⑵ — 전 직원의 부여 · 사용 연차를 주는 주소. 「인사」 보기 권한자만(부르는 화면 0)
    [HttpGet("calendar")]
    [RequirePermission("HR", "view")]
    public async Task<IActionResult> GetCalendar([FromQuery] int? year, [FromQuery] int? month, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var y = year ?? DateTime.Today.Year;
        var m = month ?? DateTime.Today.Month;
        if (m < 1 || m > 12) return BadRequest(new { message = "month must be 1~12" });

        var result = await _leaveRequestService.GetCalendarAsync(tenantId, y, m, ct).ConfigureAwait(false);
        return Ok(result);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateLeaveRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        // 봉합 (2026-06-23, 5차 전수조사 LV-W-03 P2): 종전엔 request.EmployeeId 를 그대로 신뢰해
        //   타인 명의 연차 신청이 가능했다. 본인 확인은 user_id 가 아니라 employee_id 클레임으로 해야 한다
        //   (user_id≠employee_id 별개 체계). 부모계정(tenant_admin)은 대리신청을 허용하고,
        //   일반 사용자(tenant_user)는 자기 employee_id 로 강제 치환해 위조를 차단한다.
        // 죽은 분기 청소 (2026-06-22, 헌법 #38): platform_admin 은 ERP 토큰에 발급 안 되는 본사 계층이라
        //   제거(격벽 2026-06-18). ERP 관리자 = 부모계정(tenant_admin) 뿐.
        var myEmployeeId = User.FindFirst("employee_id")?.Value;
        var accountType = User.FindFirst("account_type")?.Value;
        var isAdmin = accountType is "tenant_admin";
        if (!isAdmin)
        {
            if (string.IsNullOrEmpty(myEmployeeId))
            {
                return Forbid();
            }
            request.EmployeeId = myEmployeeId; // 일반 사용자는 본인 신청만 — 서버가 강제
        }

        try
        {
            var requestId = await _leaveRequestService.CreateAsync(tenantId, request, ct).ConfigureAwait(false);
            // 20261230 결함 72 — 남은 일수를 넘어도 신청은 된다. 넘었다는 알림만 함께 준다.
            var notice = await _leaveRequestService.GetOverRemainingNoticeAsync(
                tenantId, request.EmployeeId, request.LeaveType, request.LeaveDays, ct).ConfigureAwait(false);
            return Ok(new { requestId, notice });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id}/approve")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Approve(string id, [FromBody] ApproveLeaveRequest request,
        [FromServices] ApprovalResultNotifier resultNotifier, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        // P1-3 봉합: 실제 승인자를 로그인 정보에서 얻어 기록한다.
        //   20261229 결함 21 — 결재관리와 같은 사원 번호로 적는다. 20261231 — 사원에 안 이어진 계정이면 비우고, 계정 번호는 따로 넘긴다.
        var approverId = ActorId();
        request.RequestId = id;
        request.Approved = true;
        // LV-01 봉합(2026-06-20): 처리 대상이 없으면(미존재/이미 처리) 무음 Ok 대신 409로 정직하게 알린다.
        var done = await _leaveRequestService.ApproveAsync(tenantId, approverId, request, ct, UserId()).ConfigureAwait(false);
        if (!done)
        {
            return Conflict(new { error = "이미 처리되었거나 존재하지 않는 연차 신청입니다." });
        }
        await resultNotifier.NotifyAsync(tenantId, "leave", id, approverId, approved: true).ConfigureAwait(false);   // 결함 22
        return Ok();
    }

    [HttpPost("{id}/reject")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Reject(string id, [FromBody] ApproveLeaveRequest request,
        [FromServices] ApprovalResultNotifier resultNotifier, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        // P1-3 봉합: 실제 반려자. 승인과 같은 번호를 적는다.
        var approverId = ActorId();
        request.RequestId = id;
        request.Approved = false;
        // LV-01 봉합(2026-06-20): 처리 대상이 없으면 409로 정직하게 알린다.
        var done = await _leaveRequestService.RejectAsync(tenantId, approverId, request, ct, UserId()).ConfigureAwait(false);
        if (!done)
        {
            return Conflict(new { error = "이미 처리되었거나 존재하지 않는 연차 신청입니다." });
        }
        await resultNotifier.NotifyAsync(tenantId, "leave", id, approverId, approved: false).ConfigureAwait(false);   // 결함 22
        return Ok();
    }

    /// <summary>처리한 사람의 사원 번호. 사원에 안 이어진 계정이면 비운다.</summary>
    private string? ActorId()
    {
        var employeeId = HttpContext.Items["EmployeeId"]?.ToString();
        return string.IsNullOrEmpty(employeeId) ? null : employeeId;
    }

    /// <summary>누른 계정 번호(로그인 정보).</summary>
    private string? UserId() => HttpContext.Items["UserId"]?.ToString();
}
