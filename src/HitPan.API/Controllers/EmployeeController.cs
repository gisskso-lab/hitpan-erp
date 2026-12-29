using HitPan.API.Authorization;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

/// <summary>
/// 사원관리 CRUD API 컨트롤러이다.
/// </summary>
[ApiController]
[Route("api/employees")]
// 20261225 DC-753 · DF-E-009-⑤ — 클래스 「대표만」 + 함수 「직원도」는 둘 다 지나야 해서 조회까지 막혔다. 클래스는 회사 직원, 쓰기는 함수마다 대표만
// ⬛ 이전 클래스 문: [Authorize(Policy = "TenantAdminOnly")]
[Authorize(Policy = "TenantOnly")]
public sealed class EmployeeController : ControllerBase
{
    private readonly IEmployeeService _employeeService;

    public EmployeeController(IEmployeeService employeeService)
    {
        _employeeService = employeeService;
    }

    // 🔴 봉합 (2026-08-14, 1.2.74 실사용 P0): 사원 목록 조회는 직원에게 연다.
    //    사장님: "권한설정으로 모든걸 풀었지만 ... 아무것도 못함."
    //    직원 목록은 **메신저 상대 찾기·조직도·결재 상신**의 선행조건이다.
    //    종전엔 클래스 레벨 TenantAdminOnly 가 조회까지 막아, 자식계정은 화면을 열어도
    //    빈 목록만 봤다(웹 서비스가 403 을 빈 배열로 삼켜 "0명" 으로 보였다).
    //    ⚠️ 등록·수정·삭제·퇴사처리는 그대로 관리자 전용이다(클래스 정책 유지).
    /// <param name="includeResigned">
    /// 퇴사자까지 함께 볼지 여부(작 2026-08-14). <b>기본은 <c>false</c> — 퇴사자를 감춘다.</b>
    /// 사장님 지시: <i>"사원관리 메뉴에서 퇴사직원 숨김처리 될 수 있도록"</i>
    /// <para>
    /// 🔴 <b>기본값이 감추기</b>인 것이 중요하다. 화면이 이 값을 안 보내도 퇴사자가 안 나온다 —
    /// 새 화면을 만들며 깜빡해도 사고가 나지 않는 쪽으로 기울여 둔다.
    /// </para>
    /// </param>
    // 20261225 DC-753 · DF-E-009-⑤ — 응답에 동료의 전화 · 이메일 · 연차가 있어 「인사」 보기 권한자만(대표는 늘 통과)
    [Authorize(Policy = "TenantOnly")]
    [HttpGet]
    [RequirePermission("HR", "view")]
    public async Task<IActionResult> GetList([FromQuery] bool includeResigned,
        [FromServices] IPermissionService permission, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var list = await _employeeService.GetListAsync(tenantId, includeResigned, ct).ConfigureAwait(false);

        // 🔴 20261005작5 [3-V] P2-02 — 사원계정(로그인 아이디)·계정 상태는 대표·관리자·hr(사원관리 화면 인가와 같은 조건)
        //   또는 「직원 계정 관리」 1단계 이상에게만 싣는다. 아니면 비운다(아이디 목록이 모든 직원에게 가지 않게).
        //   사원관리 인가 자체는 무변경(P2-03).
        if (!await CanSeeAccountColumnsAsync(permission, tenantId, ct).ConfigureAwait(false))
        {
            foreach (var row in list)
            {
                row.LoginId = null;
                row.AccountStatus = string.Empty;
            }
        }

        return Ok(list);
    }

    // 사원관리 화면 인가(EmployeePage.razor:4 Roles = system_admin,tenant_admin,TenantAdmin,hr_manager)와 같은 조건 + USERS 1단계 이상
    private async Task<bool> CanSeeAccountColumnsAsync(IPermissionService permission, string tenantId, CancellationToken ct)
    {
        if (User.HasClaim("account_type", "tenant_admin")) return true;
        if (User.IsInRole("system_admin") || User.IsInRole("tenant_admin") || User.IsInRole("TenantAdmin") || User.IsInRole("hr_manager"))
            return true;
        var userId = HttpContext.Items["UserId"]?.ToString();
        if (string.IsNullOrEmpty(userId)) return false;
        return await permission.GetUsersLevelAsync(userId, tenantId, ct).ConfigureAwait(false) >= 1;
    }

    /// <summary>
    /// 봉합 (2026-06-22, 10차 P1-1): 부서 드롭다운 목록 (읽기 전용).
    /// 사원 부서는 dept_id 로 저장되므로 화면이 부서를 선택할 수 있게 (dept_id, dept_name) 목록을 제공한다.
    /// </summary>
    // 조회는 직원에게 연다(위 GetList 와 같은 이유 — 부서는 메신저 부서방의 선행조건).
    [Authorize(Policy = "TenantOnly")]
    [HttpGet("departments")]
    public async Task<IActionResult> GetDepartments(CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var list = await _employeeService.GetDepartmentsAsync(tenantId, ct).ConfigureAwait(false);
        return Ok(list);
    }

    /// <summary>
    /// 작20260822작1 G1-[B] — 결재선에 넣을 수 있는 사람 목록.
    /// <para>사장님 결재(2026-08-23): <b>"부모계정, 그리고 권한자만"</b></para>
    /// </summary>
    /// <remarks>
    /// 🔴 <b>사원 목록(<c>GET /api/employees</c>)과 반드시 갈라 둔다.</b>
    /// 사원 목록은 메신저·조직도가 함께 쓰므로 전원이 나와야 한다.
    /// 결재자 후보는 <b>골라선 안 되는 사람을 아예 안 보여주는 것</b>이 목적이라
    /// 같은 조회를 돌려 쓰면 둘 중 하나가 반드시 틀린다.
    /// <para>
    /// 🔴 라우트 자리 주의 — <c>[HttpGet("{id}")]</c> <b>앞</b>에 둔다.
    /// 뒤에 두면 <c>approver-candidates</c> 가 <c>{id}</c> 로 먹혀 사원 조회로 샌다.
    /// </para>
    /// <para>
    /// 조회 권한은 사원 목록과 같은 <c>TenantOnly</c> 다 — 결재선을 <b>보는</b> 것은
    /// 직원도 한다(자기 문서가 누구에게 가는지 알아야 한다).
    /// 결재선을 <b>고치는</b> 것은 종전대로 관리자 전용이다(클래스 정책).
    /// </para>
    /// </remarks>
    // 20261225 DC-753 · DF-E-009-⑤ — 클래스 문을 내려도 지금처럼 대표만(동료 개인정보가 응답에 있음)
    // ⬛ 이전 함수 문(클래스 「대표만」에 막혀 실제로는 대표만 됐다): [Authorize(Policy = "TenantOnly")]
    [Authorize(Policy = "TenantAdminOnly")]
    [HttpGet("approver-candidates")]
    public async Task<IActionResult> GetApproverCandidates(CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var list = await _employeeService.GetApproverCandidatesAsync(tenantId, ct).ConfigureAwait(false);
        return Ok(list);
    }

    /// <summary>
    /// 20261229 DC-773 결함 5 — 내 연차 한 줄. 직원 누구나, 본인 것만(사원번호는 로그인 정보에서만 얻는다).
    /// <c>{id}</c> 주소보다 앞에 둔다.
    /// </summary>
    [HttpGet("me")]
    [Authorize(Policy = "TenantOnly")]
    public async Task<IActionResult> GetMe(CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var employeeId = User.FindFirst("employee_id")?.Value;
        var me = string.IsNullOrWhiteSpace(employeeId)
            ? null
            : await _employeeService.GetMyLeaveSummaryAsync(tenantId, employeeId, ct).ConfigureAwait(false);
        return me is null ? NotFound(new { message = "연결된 직원 정보가 없습니다." }) : Ok(me);
    }

    [HttpGet("{id}")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Get(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var dto = await _employeeService.GetAsync(tenantId, id, ct).ConfigureAwait(false);
        if (dto is null)
        {
            return NotFound();
        }

        return Ok(dto);
    }

    [HttpPost]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Create([FromBody] CreateEmployeeRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var employeeId = await _employeeService.CreateAsync(tenantId, request, ct).ConfigureAwait(false);
        return Ok(new { employeeId });
    }

    [HttpPut("{id}")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Update(string id, [FromBody] UpdateEmployeeRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        await _employeeService.UpdateAsync(tenantId, id, request, ct).ConfigureAwait(false);
        return Ok();
    }

    [HttpDelete("{id}")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        await _employeeService.DeleteAsync(tenantId, id, ct).ConfigureAwait(false);
        return Ok();
    }

    /// <summary>
    /// 작(2026-08-12) 그룹웨어 단계0 P0-B: 퇴사 처리 사전 점검.
    /// 퇴사시키면 무슨 일이 벌어지는지 <b>미리 알려준다</b>. 막지는 않는다(반자동 원칙).
    /// </summary>
    [HttpGet("{id}/resign-precheck")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> ResignPrecheck(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var result = await _employeeService.GetResignPrecheckAsync(tenantId, id, ct).ConfigureAwait(false);
        return Ok(result);
    }

    /// <summary>
    /// 작(2026-08-12) 그룹웨어 단계0 P0-A·C: 퇴사 처리.
    /// </summary>
    /// <remarks>
    /// 기존 <c>DELETE</c> 는 <c>employees.is_active</c> 만 껐고 <b>로그인 계정은 살아 있었다</b>
    /// (로그인은 <c>users.IsActive</c> 를 본다 — 다른 표의 다른 칸).
    /// 이 경로는 계정 차단 + 퇴사 사유·<b>실제 퇴사일</b> 기록까지 한다.
    /// 퇴사일을 받는 이유는 처리한 날과 실제 퇴사일이 다를 수 있기 때문이다(소급 처리).
    /// </remarks>
    [HttpPost("{id}/resign")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Resign(string id,
        [FromBody] ResignEmployeeRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        // 계정을 실제로 껐는지 화면에 알려준다. 계정이 없는 사원(실측 12명 중 11명)에게도
        // "계정도 차단했다"고 안내하던 거짓 표시를 없애기 위해서다(검증팀 P1-5).
        var accountBlocked = await _employeeService.ResignAsync(
            tenantId, id, request.ResignDate, request.ResignReason, ct).ConfigureAwait(false);
        return Ok(new { accountBlocked });
    }

    /// <summary>
    /// 작20260429 연차 관리 (사장님 결재): 부여·사용 일수 단독 저장.
    /// 사원관리 그리드의 연차 컬럼 인라인 편집 후 호출된다.
    /// 다른 사원 정보는 변경하지 않는다 (워크플로우 영향 0건).
    /// </summary>
    [HttpPut("{id}/annual-leave")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> UpdateAnnualLeave(string id,
        [FromBody] UpdateAnnualLeaveRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        await _employeeService.UpdateAnnualLeaveAsync(tenantId, id,
            request.AnnualLeaveTotal, request.AnnualLeaveUsed, ct).ConfigureAwait(false);
        return Ok();
    }
}
