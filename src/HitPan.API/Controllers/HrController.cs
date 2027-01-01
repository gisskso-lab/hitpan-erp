using HitPan.API.Authorization;
using HitPan.API.Security;
using HitPan.API.Services;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

/// <summary>인사·근태 API — 출퇴근, 초과근무, HR경비</summary>
[ApiController]
[Route("api/hr")]
[Authorize(Policy = "TenantOnly")]
public class HrController : ControllerBase
{
    private readonly IHrService _svc;
    private readonly IPermissionService _permission;
    private readonly ILogger<HrController> _logger;

    public HrController(IHrService svc, IPermissionService permission, ILogger<HrController> logger)
    {
        _svc = svc;
        _permission = permission;
        _logger = logger;
    }

    // ── 20261229 DC-773 결함 4 · 6 — 권한 확인 ──
    // 자기 출퇴근 · 초과근무 · 경비는 권한 없이 된다. 그래서 이 일곱 함수는 표식 대신 함수 안에서 범위를 정한다.
    //   목록 = StaffScope(「인사」 조회면 모두, 아니면 본인) · 쓰기와 경비 목록 = 로그인 정보의 사원번호만.
    // 표식을 떼는 것과 범위를 정하는 것은 한 몸이다 — 하나만 바꾸면 시험(StaffPermissionDoorGateTests.OwnRecords)이 막는다.

    /// <summary>이어진 사원이 없는 계정의 답. 까닭과 할 일을 함께 알린다.</summary>
    private BadRequestObjectResult NoEmployee() =>
        BadRequest(new { message = "이 계정에 연결된 사원이 없어 할 수 없습니다. 「사원관리」에서 사원과 계정을 연결하면 쓸 수 있습니다." });

    // ── 출퇴근 ──

    [HttpGet("attendance")]
    public async Task<IActionResult> GetAttendance([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? employeeId, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        var scope = await StaffScope.ResolveAsync(HttpContext, _permission, "HR", _logger, ct);
        return Ok(await _svc.GetAttendanceAsync(tid, from, to, scope.SeesAll ? employeeId : null, scope.SeesAll, scope.EmployeeId, ct));
    }

    // 봉합 (2026-06-22, 13차 축7 P1 — 7차 A-P0-1 HR 모듈 누락분): HR 근태/초과근무/경비는 employee_id
    //   체계(attendance·overtime·hr_expense_requests.employee_id → employees.employee_id JOIN)인데 종전엔
    //   Items["UserId"](user_id, employee_id 와 별개 GUID)를 넘겨, 목록 조회 JOIN 영구 미매치 → 사원명 NULL,
    //   CheckOut 본인조회 "출근 기록 없음" 오류였다. 결재 모듈(7차 봉합)과 동일하게 Items["EmployeeId"] 사용.
    [HttpPost("check-in")]
    public async Task<IActionResult> CheckIn([FromBody] CheckInOutRequest req, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        var eid = HttpContext.Items["EmployeeId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        if (string.IsNullOrEmpty(eid)) return NoEmployee();
        try
        {
            var id = await _svc.CheckInAsync(tid, eid, req, ct);
            return Ok(new { id, message = "출근 완료" });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });   // 「오늘 이미 출근 처리되었습니다.」 같은 까닭을 그대로 전한다
        }
    }

    [HttpPost("check-out")]
    public async Task<IActionResult> CheckOut(CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        var eid = HttpContext.Items["EmployeeId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        if (string.IsNullOrEmpty(eid)) return NoEmployee();
        try
        {
            await _svc.CheckOutAsync(tid, eid, ct);
            return Ok(new { message = "퇴근 완료" });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // ── 🔴 대리 근태 (작10 A) ──────────────────────────────────────────────
    //
    // 사장님(2026-08-21): "사원등록만 되있고 계정이 없는 직원은 인사담당자가 수동으로
    //   근퇴처리 할 수 있는 장치를 만들어야 됨" / "남의 근퇴 넣는건 권한설정에 넣자."
    //
    // 🔴 권한을 HR 이 아니라 ★HR_PROXY★ 로 가른다. HR 5축은 "내 데이터에 무엇을 하나" 축이고
    //    대리입력은 "남의 데이터를 건드리나" 축이다. HR update 에 얹으면 자기 근태 고치라고
    //    준 권한이 남의 근태까지 연다.
    //
    // 🔴 역할("인사담당자")을 코드에 박지 않는다 — 누구에게 줄지는 고객사가 정한다(헌법 #11).
    //    사장님: "이건 고객사 마음이지" / "우리가 정할게 아님"
    //
    // 🚨 employeeId 를 파라미터로 받는 첫 경로다. tenantId 는 여전히 JWT 에서만 오고(#2),
    //    서비스가 대상 사원의 소속을 검증한다.

    /// <summary>20261229 결함 13 — 대신 넣을 직원 고르기. 이름과 부서만 준다.</summary>
    [HttpGet("attendance/proxy/candidates")]
    [RequirePermission("HR_PROXY", "create")]
    public async Task<IActionResult> GetProxyCandidates(CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        return Ok(await _svc.GetProxyCandidatesAsync(tid, ct));
    }

    [HttpPost("attendance/proxy/check-in")]
    [RequirePermission("HR_PROXY", "create")]
    public async Task<IActionResult> CheckInProxy([FromBody] ProxyCheckInRequest req, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        var actor = HttpContext.Items["EmployeeId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();   // 사원과 안 이어진 계정이 대표인지는 서비스가 본다(20261231)
        if (string.IsNullOrWhiteSpace(req.EmployeeId)) return BadRequest(new { message = "대상 직원을 선택해 주세요." });

        try
        {
            var id = await _svc.CheckInProxyAsync(tid, req.EmployeeId, actor,
                new CheckInOutRequest { Memo = req.Memo }, ct, HttpContext.Items["UserId"]?.ToString());
            return Ok(new { id, message = "출근 처리했습니다." });
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
    }

    [HttpPost("attendance/proxy/check-out")]
    [RequirePermission("HR_PROXY", "update")]
    public async Task<IActionResult> CheckOutProxy([FromBody] ProxyCheckOutRequest req, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        var actor = HttpContext.Items["EmployeeId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();   // 사원과 안 이어진 계정이 대표인지는 서비스가 본다(20261231)
        if (string.IsNullOrWhiteSpace(req.EmployeeId)) return BadRequest(new { message = "대상 직원을 선택해 주세요." });

        try
        {
            await _svc.CheckOutProxyAsync(tid, req.EmployeeId, actor, ct, HttpContext.Items["UserId"]?.ToString());
            return Ok(new { message = "퇴근 처리했습니다." });
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
    }

    // ── 🆕 20260928작4 쿨타임 §6 · C-5 — 퇴근 고치기 · 고치기 이력 (추가 · #1) ──────────
    //
    // 사장님 Q1 「수정 여지」 — 자동 로그아웃이 정시 퇴근으로 적은 기록을 사람이 고친다(반자동 · 제안값→수정→확정).
    // 🔴 권한 = 대리 근태와 같은 HR_PROXY update(C-5 ㉮) — 남의 근태를 건드리는 축이다. 새 권한 0(#11).
    // 🔴 회사 = JWT(Items["TenantId"]) · 고친 사람 = JWT(Items["UserId"]). 주소의 attendanceId 는 서비스가
    //    WHERE tenant_id 로 가둔다 — 다른 회사 행 = 404 · 행 변경 0(#2 · G-C12).

    [HttpPut("attendance/{attendanceId}/check-out")]
    [RequirePermission("HR_PROXY", "update")]
    public async Task<IActionResult> EditCheckOut(string attendanceId, [FromBody] EditCheckOutRequest req, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        var uid = HttpContext.Items["UserId"]?.ToString();
        if (string.IsNullOrEmpty(tid) || string.IsNullOrEmpty(uid)) return Forbid();

        var result = await _svc.EditCheckOutAsync(tid, attendanceId, uid, req ?? new EditCheckOutRequest(), ct);
        return result.Outcome switch
        {
            EditCheckOutOutcome.Saved => Ok(new { message = result.Message }),
            EditCheckOutOutcome.NotFound => NotFound(new { message = result.Message }),
            EditCheckOutOutcome.NotEditable => Conflict(new { message = result.Message }),
            _ => BadRequest(new { message = result.Message })
        };
    }

    // ── 20261230 결함 70 — 지각 · 결근 표시. 남의 근태를 고치는 일이라 퇴근 고치기와 같은 권한을 쓴다. ──
    [HttpPut("attendance/mark")]
    [RequirePermission("HR_PROXY", "update")]
    public async Task<IActionResult> MarkAttendance([FromBody] MarkAttendanceRequest req, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        var uid = HttpContext.Items["UserId"]?.ToString();
        if (string.IsNullOrEmpty(tid) || string.IsNullOrEmpty(uid)) return Forbid();

        var result = await _svc.MarkAttendanceAsync(tid, uid, req ?? new MarkAttendanceRequest(), ct);
        return result.Outcome switch
        {
            EditCheckOutOutcome.Saved => Ok(new { message = result.Message }),
            EditCheckOutOutcome.NotFound => NotFound(new { message = result.Message }),
            _ => BadRequest(new { message = result.Message })
        };
    }

    // ── 20261230 결함 69 — 근태 월마감. 올리는 권한은 근태 대리의 「수정」이고, 승인 · 반려는 서비스가 대표인지 본다. ──
    [HttpGet("attendance/closing")]
    [RequirePermission("HR_PROXY", "update")]
    public async Task<IActionResult> GetAttendanceClosing(
        [FromQuery] string month, [FromServices] IAttendanceClosingService closing, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        try { return Ok(await closing.GetAsync(tid, month, HttpContext.Items["EmployeeId"]?.ToString(), ct, HttpContext.Items["UserId"]?.ToString())); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("attendance/closing")]
    [RequirePermission("HR_PROXY", "update")]
    public async Task<IActionResult> SubmitAttendanceClosing(
        [FromBody] SubmitAttendanceClosingRequest req, [FromServices] IAttendanceClosingService closing, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        var eid = HttpContext.Items["EmployeeId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        if (string.IsNullOrEmpty(eid)) return NoEmployee();
        try { return Ok(new { message = await closing.SubmitAsync(tid, req.Month, eid, ct) }); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("attendance/closing/decide")]
    [RequirePermission("HR_PROXY", "update")]
    public async Task<IActionResult> DecideAttendanceClosing(
        [FromBody] DecideAttendanceClosingRequest req, [FromServices] IAttendanceClosingService closing,
        [FromServices] ApprovalResultNotifier resultNotifier, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        var eid = HttpContext.Items["EmployeeId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        // 사원과 이어지지 않은 대표도 처리한다. 대표인지는 서비스가 본다(20261231).
        try
        {
            var message = await closing.DecideAsync(tid, req, eid, HttpContext.Items["UserName"]?.ToString(), ct, HttpContext.Items["UserId"]?.ToString());
            // 저장이 끝난 뒤 올린 사람에게 한 번 알린다. 본인이 올린 것이면 보내지 않는다(메신저가 거른다).
            try
            {
                if (await closing.FindIdAsync(tid, req.Month, CancellationToken.None) is { } id)
                    await resultNotifier.NotifyAsync(tid, "attendance_closing", id, eid, approved: req.Action == "approved");
            }
            catch (Exception ex)
            {
                // 처리는 이미 저장됐다. 알리지 못한 것을 처리 실패로 보이지 않는다(20261231).
                _logger.LogWarning(ex, "근태 마감 결과를 알리지 못했습니다 — {Month} 처리는 저장됨", req.Month);
            }
            return Ok(new { message });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("attendance/{attendanceId}/history")]
    [RequirePermission("HR", "view")]
    public async Task<IActionResult> GetCheckOutHistory(string attendanceId, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();

        var list = await _svc.GetCheckOutHistoryAsync(tid, attendanceId, ct);
        return list is null ? NotFound(new { message = "근태 기록을 찾을 수 없습니다." }) : Ok(list);
    }

    // ── 초과근무 ──

    [HttpGet("overtime")]
    public async Task<IActionResult> GetOvertime([FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        var scope = await StaffScope.ResolveAsync(HttpContext, _permission, "HR", _logger, ct);
        var list = await _svc.GetOvertimeAsync(tid, from, to, scope.SeesAll, scope.EmployeeId, ct, HttpContext.Items["UserId"]?.ToString());

        // 20261230 결함 66 — 권한 확인. 남의 수당 금액은 급여를 볼 수 있는 사람에게만 싣는다.
        var others = list.Where(o => o.EmployeeId != scope.EmployeeId).ToList();
        if (others.Count > 0 && !(await StaffScope.ResolveAsync(HttpContext, _permission, "PAYROLL", _logger, ct)).SeesAll)
            others.ForEach(o => o.Amount = null);
        return Ok(list);
    }

    [HttpPost("overtime")]
    public async Task<IActionResult> CreateOvertime([FromBody] CreateOvertimeRequest req, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        var eid = HttpContext.Items["EmployeeId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        if (string.IsNullOrEmpty(eid)) return NoEmployee();
        try
        {
            var id = await _svc.CreateOvertimeAsync(req, tid, eid, ct);
            return Created($"/api/hr/overtime/{id}", new { id });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });   // 「시작 시각과 종료 시각이 같습니다」 같은 까닭을 그대로 전한다
        }
    }

    // 봉합 (2026-06-23, 19차): 초과근무 승인/반려 — 신청만 되고 승인 경로가 없던 워크플로우 끊김 봉합.
    [HttpPost("overtime/{id}/approve")]
    [Authorize(Policy = "TenantAdminOnly")]   // 20261229 결함 6 — 연차 승인과 같은 문
    public async Task<IActionResult> ApproveOvertime(string id, [FromBody] OvertimeApproveRequest req,
        [FromServices] ApprovalResultNotifier resultNotifier, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        // 20261229 결함 21 — 누가 처리했는지 초과근무와 결재 이력에 함께 남긴다.
        try
        {
            var actor = HttpContext.Items["EmployeeId"]?.ToString();
            var ok = await _svc.ApproveOvertimeAsync(id, tid, req.Action, ct, actor, HttpContext.Items["UserName"]?.ToString(), HttpContext.Items["UserId"]?.ToString());
            if (ok) await resultNotifier.NotifyAsync(tid, "overtime", id, actor, approved: req.Action == "approved");   // 결함 22
            const string gone = "이미 처리되었거나 대상을 찾을 수 없습니다.";
            return ok ? Ok() : BadRequest(new { error = gone, message = gone });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });   // 마감한 달이면 무엇을 해야 하는지까지 알린다(20261230 결함 66)
        }
    }

    /// <summary>초과근무 승인/반려 요청 — action: approved | rejected.</summary>
    public sealed class OvertimeApproveRequest
    {
        public string Action { get; set; } = "approved";
    }

    // ── HR 경비신청 ──

    /// <summary>
    /// 내가 올린 경비 목록. 🔴 <b>본인 것만 나온다 — 예외 없다.</b>
    /// </summary>
    /// <remarks>
    /// 🔴 <b>사장님 결재 (2026-08-26)</b>:
    /// <i>"그룹웨어에서의 경비는 직원들이 경비처리 결재올리는 칸이야."</i> ·
    /// <i>"그룹웨어 화면은 경리든 직원이든 본인 것만으로 막는 게 깔끔합니다 — 이게 맞음."</i>
    ///
    /// <para>
    /// [무엇이 문제였나] 종전엔 화면이 보내온 <c>employeeId</c> 를 <b>그대로 서비스에 넘겼다.</b>
    /// 안 보내면 <c>WHERE</c> 에 조건이 안 붙어 <b>전 직원 경비가 다 나왔다</b>
    /// (<c>HrService.GetHrExpensesAsync</c> 는 <c>employeeId</c> 가 비면 필터를 안 건다).
    /// </para>
    /// <para>
    /// 메뉴 권한은 <b>"화면을 볼 수 있나"</b> 이지 <b>"누구 것을 볼 수 있나"</b> 가 아니다.
    /// 그래서 20261229(결함 4)부터 권한 표식 없이, 범위만 본인으로 고정한다.
    /// </para>
    /// <para>
    /// 🔴 <b>급여는 진작 막고 있었다</b>(<c>PayrollController.ResolveScopeAsync</c>, 8/13 사장님 지시
    /// <i>"a직원 급여를 b직원이 볼수 없어야해"</i>). <b>같은 회사에서 급여는 막고 경비는 뚫린 비대칭</b>이었다.
    /// </para>
    /// <para>
    /// ⚠️ 급여와 <b>다른 점</b>: 급여는 경리(<c>PAYROLL</c> 권한)가 전 직원을 봐야 해서 세 갈래로 갈랐지만,
    /// 여기는 <b>가르지 않는다.</b> 경리가 전건을 보는 자리는 <b>회계 「경비 처리」 화면</b>이다
    /// (<c>FinanceService.GetExpensesAsync</c> 가 두 표를 <c>UNION ALL</c> 로 합쳐 보여준다 — 그건 그대로 둔다).
    /// ⇒ <b>권한을 보지 않는다. 무조건 본인이다.</b>
    /// </para>
    /// </remarks>
    [HttpGet("expense-requests")]
    public async Task<IActionResult> GetHrExpenses(CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        var eid = HttpContext.Items["EmployeeId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        if (string.IsNullOrEmpty(eid)) return Ok(Array.Empty<HrExpenseRequestDto>());   // 이어진 사원이 없으면 내 것도 없다

        // 🔴 화면이 보내온 값을 아예 받지 않는다. 파라미터 자체를 없앴다 —
        //   받아서 무시하면 다음 사람이 "왜 안 먹지" 하고 되살릴 수 있다.
        //   주소창에 남의 id 를 넣을 자리를 남기지 않는 것이 요점이다.
        return Ok(await _svc.GetHrExpensesAsync(tid, eid, ct));
    }

    /// <summary>
    /// 경비 신청. 작(2026-08-13) 단계7 — <b>결재가 실제로 올라갔는지 사실대로 돌려준다.</b>
    /// </summary>
    /// <remarks>
    /// 🔴 단계3 P0-1 교훈: 종전엔 무조건 <c>201 Created</c> 만 돌려줬다. 결재 설정이 꺼져 있으면
    /// 결재 생성이 조용히 건너뛰는데, 화면은 "신청했습니다" 를 띄우고 직원은 올라간 줄 안다.
    /// 그러면 문서는 <c>pending</c> 에 갇히고 결재함엔 안 뜬다 — <b>되는 척</b>이다.
    ///
    /// ⚠️ 결재가 안 올라가도 <b>신청 자체는 성공</b>이다(201 유지). 경비 행은 이미 저장됐고,
    /// 결재를 안 쓰는 회사도 정상 운영이다. 다만 <b>그 사실을 감추지 않는다.</b>
    /// </remarks>
    [HttpPost("expense-requests")]
    public async Task<IActionResult> CreateHrExpense([FromBody] CreateHrExpenseRequest req, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        var eid = HttpContext.Items["EmployeeId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        if (string.IsNullOrEmpty(eid)) return NoEmployee();

        try
        {
            var id = await _svc.CreateHrExpenseAsync(req, tid, eid, ct);

            var (approvalCreated, skipReason) = await _svc
                .CheckHrExpenseApprovalAsync(tid, id, ct).ConfigureAwait(false);

            return Created($"/api/hr/expense-requests/{id}",
                new { id, approvalCreated, approvalSkipReason = skipReason });
        }
        catch (InvalidOperationException ex)
        {
            // "마감된 기간입니다" 같은 이유를 그대로 전한다.
            return BadRequest(new { message = ex.Message });
        }
    }
}
