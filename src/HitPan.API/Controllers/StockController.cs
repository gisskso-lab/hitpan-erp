using HitPan.API.Authorization;
using HitPan.Application.DTOs.Stock;
using HitPan.Application.Interfaces;
using HitPan.Contracts.Idempotency;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

[ApiController]
[Route("api/stock")]
// 20261230 결함 97 — 권한 확인은 함수마다 붙인 표식이 한다. 새 함수에도 반드시 붙인다(전수표 시험이 본다).
[Authorize(Policy = "TenantOnly")]
public class StockController : ControllerBase
{
    private readonly IStockService _stockService;

    public StockController(IStockService stockService)
    {
        _stockService = stockService;
    }

    [HttpGet("balance")]
    [RequirePermission("STOCK", "view")]
    public async Task<IActionResult> GetBalance(CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var result = await _stockService.GetBalanceAsync(ct);
        return Ok(result);
    }

    [HttpPost("ledger")]
    [RequirePermission("STOCK", "view")]
    public async Task<IActionResult> GetLedger([FromBody] StockLedgerQueryRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var result = await _stockService.GetLedgerAsync(request, ct);
        return Ok(result);
    }

    // ── 재고 실사·조정 ──

    /// <summary>재고 실사 조정 실행</summary>
    [HttpPost("adjust")]
    [IdempotencyKey(StockSource = StockSources.Adjust)]   // 답이 끊긴 뒤 다시 눌러도 한 번만
    [RequirePermission("STOCK", "create")]
    public async Task<IActionResult> AdjustStock([FromBody] StockAdjustRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        var userId = HttpContext.Items["UserId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId) || string.IsNullOrEmpty(userId)) return Forbid();

        request.WorkId = HttpContext.Items[IdempotencyConstants.StockWorkIdItem] as string;   // 20270101 — 키 기록이 없어도 원장이 두 번째를 알아본다
        var result = await _stockService.AdjustStockAsync(tenantId, userId, request, ct);
        return Ok(result);
    }

    /// <summary>재고 조정 이력 조회</summary>
    [HttpGet("adjust/history")]
    [RequirePermission("STOCK", "view")]
    public async Task<IActionResult> GetAdjustHistory([FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var result = await _stockService.GetAdjustHistoryAsync(tenantId, from, to, ct);
        return Ok(result);
    }

    // ── 재고 이송 ──

    /// <summary>재고 이송 실행</summary>
    [HttpPost("transfer")]
    [IdempotencyKey(StockSource = StockSources.Transfer)]
    [RequirePermission("STOCK", "create")]
    public async Task<IActionResult> TransferStock([FromBody] StockTransferRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        var userId = HttpContext.Items["UserId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId) || string.IsNullOrEmpty(userId)) return Forbid();

        request.WorkId = HttpContext.Items[IdempotencyConstants.StockWorkIdItem] as string;   // 20270101 — 키 기록이 없어도 원장이 두 번째를 알아본다
        await _stockService.TransferStockAsync(tenantId, userId, request, ct);
        return Ok(new { message = "이송 완료" });
    }

    /// <summary>재고 이송 이력 조회</summary>
    [HttpGet("transfer/history")]
    [RequirePermission("STOCK", "view")]
    public async Task<IActionResult> GetTransferHistory([FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var result = await _stockService.GetTransferHistoryAsync(tenantId, from, to, ct);
        return Ok(result);
    }

    // ── 창고 분리 현황 ──

    /// <summary>창고 분리(자사/위탁) 현황 조회</summary>
    [HttpGet("warehouse-split")]
    [RequirePermission("STOCK", "view")]
    public async Task<IActionResult> GetWarehouseSplit(CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var result = await _stockService.GetWarehouseSplitAsync(tenantId, ct);
        return Ok(result);
    }
}
