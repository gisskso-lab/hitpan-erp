using HitPan.API.Security;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

/// <summary>20261230 결함 71 — 경비 영수증. <c>source</c> = hr(직원 경비 신청) · acc(회계 경비).</summary>
/// <remarks>
/// 직원이 자기 경비에 올리는 길이라 메뉴 권한 표식을 달지 않는다. 대신 부를 때마다 서비스가 그 경비의 사람과 권한을 본다.
/// 회사는 로그인 정보에서만 얻는다.
/// </remarks>
[ApiController]
[Route("api/expense-receipts/{source}/{expenseId}")]
[Authorize(Policy = "TenantOnly")]
public class ExpenseReceiptController : ControllerBase
{
    /// <summary>파일 3MB 에 보내는 겉봉을 더한 크기.</summary>
    private const int RequestLimit = ExpenseReceiptService.MaxBytes + 64 * 1024;

    private readonly IExpenseReceiptService _svc;
    private readonly IPermissionService _permission;
    private readonly ILogger<ExpenseReceiptController> _logger;

    public ExpenseReceiptController(IExpenseReceiptService svc, IPermissionService permission, ILogger<ExpenseReceiptController> logger)
    {
        _svc = svc;
        _permission = permission;
        _logger = logger;
    }

    [HttpGet]
    public Task<IActionResult> Get(string source, string expenseId, CancellationToken ct) => RunAsync(async tenantId =>
    {
        var file = await _svc.GetAsync(tenantId, source, expenseId, await ActorAsync(tenantId, ct), ct);
        // 브라우저가 형식을 짐작해 열거나 이 PC 에 남겨 두지 않게 한다.
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Cache-Control"] = "no-store";
        return File(file.Content, file.ContentType, file.OriginalName);
    });

    [HttpPost]
    [RequestSizeLimit(RequestLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = RequestLimit)]
    public Task<IActionResult> Upload(string source, string expenseId, IFormFile file, CancellationToken ct) => RunAsync(async tenantId =>
    {
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        await _svc.SaveAsync(tenantId, source, expenseId, await ActorAsync(tenantId, ct), file.FileName, buffer.ToArray(), ct);
        return Ok(new { message = "영수증을 올렸습니다." });
    });

    [HttpDelete]
    public Task<IActionResult> Delete(string source, string expenseId, CancellationToken ct) => RunAsync(async tenantId =>
    {
        await _svc.DeleteAsync(tenantId, source, expenseId, await ActorAsync(tenantId, ct), ct);
        return Ok(new { message = "영수증을 지웠습니다." });
    });

    private async Task<IActionResult> RunAsync(Func<string, Task<IActionResult>> work)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        try { return await work(tenantId); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (UnauthorizedAccessException ex) { return StatusCode(StatusCodes.Status403Forbidden, new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    private async Task<ExpenseReceiptActor> ActorAsync(string tenantId, CancellationToken ct)
    {
        var scope = await StaffScope.ResolveAsync(HttpContext, _permission, "ACCOUNTING", _logger, ct);
        var canUpdate = scope.IsOwner;
        var userId = HttpContext.Items["UserId"]?.ToString();
        if (!canUpdate && !string.IsNullOrEmpty(userId))
        {
            try { canUpdate = await _permission.HasPermissionAsync(userId, tenantId, "ACCOUNTING", "update", ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "[영수증] 회계 수정 권한을 읽지 못해 없는 것으로 봅니다");
            }
        }
        return new ExpenseReceiptActor(scope.EmployeeId, scope.SeesAll, canUpdate);
    }
}
