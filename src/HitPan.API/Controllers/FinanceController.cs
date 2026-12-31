using HitPan.API.Authorization;
using HitPan.API.Services;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

/// <summary>경리·세무 API — 현금출납장, 매입매출장, 부가세, 경비, 손익</summary>
[ApiController]
[Route("api/finance")]
// 20261225 DC-753 · DF-E-009-④ — 클래스 문을 회사 직원으로 내리고 함수마다 권한을 본다(역할이 아니라 권한 표)
// ⬛ 이전 클래스 문: [Authorize(Policy = "SalesOnly")]
[Authorize(Policy = "TenantOnly")]
public class FinanceController : ControllerBase
{
    private readonly IFinanceService _svc;

    public FinanceController(IFinanceService svc) => _svc = svc;

    // ── 현금출납장 ──

    [HttpGet("cashbook")]
    [RequirePermission("ACCOUNTING", "view")]
    public async Task<IActionResult> GetCashbook([FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        return Ok(await _svc.GetCashbookAsync(tid, from, to, ct));
    }

    /// <summary>「무슨 돈」에서 고를 수 있는 것(20261231 결함 48-나). 권한은 출납장 조회와 같다.</summary>
    [HttpGet("cashbook/accounts")]
    [RequirePermission("ACCOUNTING", "view")]
    public async Task<IActionResult> GetCashbookAccounts([FromQuery] string txType, [FromQuery] string? method, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        return Ok(await _svc.GetCashbookAccountsAsync(tid, txType, method, ct));
    }

    [HttpPost("cashbook")]
    [RequirePermission("ACCOUNTING", "create")]
    public async Task<IActionResult> CreateCashbook([FromBody] CreateCashbookRequest req,
        [FromServices] IPermissionService permission, [FromServices] ILogger<FinanceController> logger, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        var uid = HttpContext.Items["UserId"]?.ToString();
        if (string.IsNullOrEmpty(tid) || string.IsNullOrEmpty(uid)) return Forbid();
        var result = await _svc.CreateCashbookAsync(req, tid, uid, ct);
        // 20261229 결함 48 — 이미 장부에 적힌 돈일 수 있으면 저장하지 않고 후보를 돌려준다. 화면이 묻는다.
        if (result.Candidates.Count > 0)
            return Conflict(new
            {
                error = "같은 날 같은 금액이 회계장부에 이미 적혀 있습니다. 같은 돈인지 확인해 주세요.",
                candidates = result.Candidates
            });
        // 20261231 — 안 갚은 직원 경비가 있거나 카드 대금인 듯하면 먼저 묻는다.
        if (result.UnpaidExpenses.Count > 0)
        {
            if (!await CanSeeEmployeeNamesAsync(permission, logger, uid, tid, ct))
                foreach (var expense in result.UnpaidExpenses) expense.EmployeeName = null;
            return Conflict(new
            {
                error = "아직 안 갚은 직원 경비가 있습니다. 이 돈이 그 경비를 갚은 돈인지 확인해 주세요.",
                unpaidExpenses = result.UnpaidExpenses
            });
        }
        if (result.AskCardBill)
            return Conflict(new { error = "카드 대금인지 확인해 주세요.", askCardBill = true });
        return Created($"/api/finance/cashbook/{result.Id}", new { id = result.Id });
    }

    /// <summary>직원 이름을 함께 보내도 되는가 — 경비 목록과 같은 「회계」 조회(권한 확인). 판정이 실패하면 이름을 뺀다.</summary>
    private static async Task<bool> CanSeeEmployeeNamesAsync(IPermissionService permission, ILogger logger, string userId, string tenantId, CancellationToken ct)
    {
        try { return await permission.HasPermissionAsync(userId, tenantId, "ACCOUNTING", "view", ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "[Finance] 직원 이름 권한 판정 실패 — 이름을 빼고 보낸다 tenant={TenantId}", tenantId);
            return false;
        }
    }

    [HttpDelete("cashbook/{id}")]
    [RequirePermission("ACCOUNTING", "delete")]
    public async Task<IActionResult> DeleteCashbook(string id, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        await _svc.DeleteCashbookAsync(id, tid, ct);
        return Ok(new { message = "삭제됨" });
    }

    // ── 매입매출장 ──

    [HttpGet("purchase-sales-ledger")]
    [RequirePermission("ACCOUNTING", "view")]
    public async Task<IActionResult> GetPurchaseSalesLedger([FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        return Ok(await _svc.GetPurchaseSalesLedgerAsync(tid, from, to, ct));
    }

    // ── 부가세 신고자료 ──

    [HttpGet("vat")]
    [RequirePermission("ACCOUNTING", "view")]
    public async Task<IActionResult> GetVat([FromQuery] int? year, [FromQuery] int? half, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        var y = year ?? DateTime.Today.Year;
        var h = half ?? (DateTime.Today.Month <= 6 ? 1 : 2);
        return Ok(await _svc.GetVatSummaryAsync(tid, y, h, ct));
    }

    // ── 경비 ──

    [HttpGet("expenses")]
    [RequirePermission("ACCOUNTING", "view")]
    public async Task<IActionResult> GetExpenses([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? limit, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        // 헌법 #19 정합 — limit 미지정 시 500 (5/26 진범 #4·#7: 27,640건 폭탄 봉합)
        return Ok(await _svc.GetExpensesAsync(tid, from, to, limit ?? 500, ct, HttpContext.Items["EmployeeId"]?.ToString(), HttpContext.Items["UserId"]?.ToString()));
    }

    [HttpPost("expenses")]
    [RequirePermission("ACCOUNTING", "create")]
    public async Task<IActionResult> CreateExpense([FromBody] CreateExpenseRequest req, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        // 봉합 (2026-06-21, A-P0-1 연장): expenses.employee_id 는 employees FK(목록 LEFT JOIN 으로 직원명 표시),
        //   결재 트리거 requester_id 도 employee_id 체계여야 기안 목록(GetSent)에 뜬다. 종전 user_id 를 넘겨
        //   경비 직원명이 비고 자동 결재가 "내가 보낸 결재"에서 누락됐다. employee_id 클레임으로 교체.
        var eid = HttpContext.Items["EmployeeId"]?.ToString();
        if (string.IsNullOrEmpty(tid) || string.IsNullOrEmpty(eid)) return Forbid();
        var id = await _svc.CreateExpenseAsync(req, tid, eid, ct);
        return Created($"/api/finance/expenses/{id}", new { id });
    }

    /// <summary>경비 승인/반려</summary>
    [HttpPost("expenses/{id}/process")]
    [RequirePermission("ACCOUNTING", "update")]
    public async Task<IActionResult> ProcessExpense(string id, [FromBody] ProcessExpenseRequest req,
        [FromServices] ApprovalResultNotifier resultNotifier, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        var actor = HttpContext.Items["EmployeeId"]?.ToString();
        await _svc.ApproveExpenseAsync(id, tid, req.Action, ct, actor, HttpContext.Items["UserName"]?.ToString(), req.Reason, HttpContext.Items["UserId"]?.ToString());
        await resultNotifier.NotifyAsync(tid, "expense", id, actor, approved: req.Action == "approved");   // 결함 22
        return Ok(new { message = req.Action == "approved" ? "승인됨" : "반려됨" });
    }

    // ── 정합성 검증 ──

    /// <summary>데이터 정합성 자동 검증 (8개 항목)</summary>
    [HttpGet("integrity-check")]
    [RequirePermission("ACCOUNTING", "view")]
    public async Task<IActionResult> CheckIntegrity(CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        return Ok(await _svc.CheckIntegrityAsync(tid, ct));
    }

    /// <summary>결재는 끝났는데 업무에 안 이어진 옛 자료 목록(20261229 결함 17)</summary>
    [HttpGet("approval-gaps")]
    [RequirePermission("ACCOUNTING", "view")]
    public async Task<IActionResult> GetApprovalGaps(CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        return Ok(await _svc.GetApprovalGapsAsync(tid, ct));
    }

    /// <summary>승인됐는데 장부에 없는 경비 한 건을 장부에 반영</summary>
    [HttpPost("expenses/{id}/post-journal")]
    [RequirePermission("ACCOUNTING", "update")]
    public async Task<IActionResult> PostExpenseJournal(string id, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        await _svc.PostApprovedExpenseAsync(id, tid, HttpContext.Items["EmployeeId"]?.ToString(), ct);
        return Ok(new { message = "장부에 반영했습니다." });
    }

    // ── 손익현황 ──

    [HttpGet("profit")]
    [RequirePermission("ACCOUNTING", "view")]
    public async Task<IActionResult> GetProfit([FromQuery] int? year, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        return Ok(await _svc.GetProfitAsync(tid, year ?? DateTime.Today.Year, ct));
    }

    /// <summary>그해에 승인하거나 지급했는데 장부에 없어 손익에서 빠진 것의 건수(20261230 결함 83).</summary>
    [HttpGet("profit/unposted")]
    [RequirePermission("ACCOUNTING", "view")]
    public async Task<IActionResult> GetProfitUnposted([FromQuery] int? year, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        return Ok(await _svc.GetProfitUnpostedAsync(tid, year ?? DateTime.Today.Year, ct));
    }

    // ── 대시보드 ──

    /// <summary>대시보드 요약 데이터 (KPI, 차트, 최근거래)</summary>
    // 20261225 DC-753 · DF-E-009-④ — 첫 화면 매출 · 매입 숫자. 클래스 문을 내리면서 「회계」 보기 표식을 붙인다(빠지면 전 직원에게 열림)
    [HttpGet("dashboard")]
    [RequirePermission("ACCOUNTING", "view")]
    public async Task<IActionResult> GetDashboard(CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        return Ok(await _svc.GetDashboardAsync(tid, ct));
    }

    // ── 계정과목 ──

    /// <summary>
    /// 🔴 20260827작4 — <b>합계잔액시산표</b> (회계장부 1차).
    /// </summary>
    /// <remarks>
    /// 사장님 오더: <i>"13개의 모든 돈 흐름이 모이는 회계장부"</i>.
    /// ⚠️ 읽기 전용 — 원장을 쓰지 않는다(헌법 #3).
    /// ⚠️ <c>tenant_id</c> 는 JWT 클레임에서만(헌법 #2) — 파라미터로 받지 않는다.
    /// </remarks>
    [HttpGet("trial-balance")]
    [RequirePermission("ACCOUNTING", "view")]
    public async Task<IActionResult> GetTrialBalance(
        [FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        return Ok(await _svc.GetTrialBalanceAsync(tid, from, to, ct));
    }

    [HttpGet("accounts")]
    [RequirePermission("ACCOUNTING", "view")]
    public async Task<IActionResult> GetAccounts(CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        return Ok(await _svc.GetAccountsAsync(tid, ct));
    }

    [HttpPost("accounts")]
    [RequirePermission("ACCOUNTING", "create")]
    public async Task<IActionResult> CreateAccount([FromBody] CreateAccountRequest req, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        var code = await _svc.CreateAccountAsync(tid, req, ct);
        return Created($"/api/finance/accounts/{code}", new { code });
    }

    [HttpPut("accounts/{code}")]
    [RequirePermission("ACCOUNTING", "update")]
    public async Task<IActionResult> UpdateAccount(string code, [FromBody] UpdateAccountRequest req, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        await _svc.UpdateAccountAsync(tid, code, req, ct);
        return Ok(new { message = "수정됨" });
    }

    [HttpDelete("accounts/{code}")]
    [RequirePermission("ACCOUNTING", "delete")]
    public async Task<IActionResult> DeleteAccount(string code, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid)) return Forbid();
        await _svc.DeleteAccountAsync(tid, code, ct);
        return Ok(new { message = "삭제됨" });
    }
}
