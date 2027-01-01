using HitPan.API.Authorization;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.Interfaces;
using HitPan.Contracts.Idempotency;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

[ApiController]
[Route("api/purchase")]
// 20261229 결함 3 — 권한 확인은 함수마다 붙인 표식이 한다. 새 함수에도 반드시 붙인다(전수표 시험이 본다).
[Authorize(Policy = "TenantOnly")]
public class PurchaseController : ControllerBase
{
    private readonly IPurchaseService _purchaseService;

    public PurchaseController(IPurchaseService purchaseService)
    {
        _purchaseService = purchaseService;
    }

    [HttpGet("orders")]
    [RequirePermission("PURCHASE_ORDER", "view")]
    public async Task<IActionResult> GetOrders(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] string? status,
        CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var result = await _purchaseService.GetOrdersAsync(tenantId, from, to, status, ct);
        return Ok(result);
    }

    [HttpPost("orders")]
    [IdempotencyKey]   // 20270101 — 답이 끊긴 뒤 다시 누르거나 겹쳐 와도 한 장
    [RequirePermission("PURCHASE_ORDER", "create")]
    public async Task<IActionResult> CreateOrder([FromBody] CreatePurchaseOrderRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        request.SaveKey = Request.Headers[IdempotencyConstants.HeaderName].ToString();   // 20270101 — 키 기록이 없어도 같은 저장은 한 장
        var id = await _purchaseService.CreateOrderAsync(request, ct);
        return Created($"/api/purchase/orders/{id}", new { id });
    }

    [HttpGet("orders/{id}")]
    [RequirePermission("PURCHASE_ORDER", "view")]
    public async Task<IActionResult> GetOrder(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var detail = await _purchaseService.GetOrderDetailAsync(id, tenantId, ct);
        if (detail is null) return NotFound();
        return Ok(detail);
    }

    // 20261229 결함 30 — 임시저장 발주서를 고쳐 저장한다. 번호는 그대로다.
    [HttpPut("orders/{id}")]
    [RequirePermission("PURCHASE_ORDER", "update")]
    public async Task<IActionResult> UpdateOrder(string id, [FromBody] UpdatePurchaseOrderRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        try
        {
            await _purchaseService.UpdatePurchaseOrderAsync(id, request, tenantId, ct);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpDelete("orders/{id}")]
    [RequirePermission("PURCHASE_ORDER", "delete")]
    public async Task<IActionResult> DeleteOrder(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        try
        {
            await _purchaseService.DeletePurchaseOrderAsync(id, tenantId, ct);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>
    /// 지금까지 쓰인 매입반품 사유 목록을 조회한다 — 자율 입력값의 재사용 (20260825작16).
    /// </summary>
    /// <remarks>
    /// 🔴 이 라우트는 <c>returns/{id}</c> 보다 <b>먼저</b> 와야 한다.
    ///   뒤에 두면 "reasons" 가 id 로 잡혀 상세 조회로 새어 404 가 난다.
    /// </remarks>
    [HttpGet("returns/reasons")]
    [RequirePermission("PURCHASE", "view")]
    public async Task<IActionResult> GetPurchaseReturnReasons(CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var reasons = await _purchaseService.GetPurchaseReturnReasonsAsync(tenantId, ct);
        return Ok(reasons);
    }

    [HttpGet("returns/{id}")]
    [RequirePermission("PURCHASE", "view")]
    public async Task<IActionResult> GetReturn(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var detail = await _purchaseService.GetReturnDetailAsync(id, tenantId, ct);
        if (detail is null) return NotFound();
        return Ok(detail);
    }

    [HttpPost("orders/{id}/convert-to-receipt")]
    [RequirePermission("PURCHASE", "create")]
    public async Task<IActionResult> ConvertOrderToReceipt(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        try
        {
            var (receiptId, receiptNo) = await _purchaseService.ConvertOrderToReceiptAsync(id, tenantId, ct);
            return Ok(new { receiptId, receiptNo });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("receipts")]
    [RequirePermission("PURCHASE", "view")]
    public async Task<IActionResult> GetReceipts(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] string? status,
        CancellationToken ct,
        // 🔴 20260827작1 §8-B (사장님 결재) — 「반품포함」 조회.
        //   기본 false ⇒ 이 파라미터를 안 보내는 기존 호출은 종전과 완전히 같다.
        [FromQuery] bool includeReturns = false,
        // 20270101 — 업체 거르기. 안 보내면 모든 업체로 전과 같다.
        [FromQuery] string? partnerId = null)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var result = await _purchaseService.GetReceiptsAsync(
            tenantId, from, to, status, ct, includeReturns, partnerId);
        return Ok(result);
    }

    [HttpGet("returns")]
    [RequirePermission("PURCHASE", "view")]
    public async Task<IActionResult> GetReturns([FromQuery] string? from, [FromQuery] string? to, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        DateTime? fromDate = DateTime.TryParse(from, out var fd) ? fd : null;
        DateTime? toDate = DateTime.TryParse(to, out var td) ? td : null;
        var result = await _purchaseService.GetReturnsAsync(tenantId, fromDate, toDate, ct);
        return Ok(result);
    }

    [HttpPost("returns/{id}/confirm")]
    [RequirePermission("PURCHASE", "update")]
    public async Task<IActionResult> ConfirmReturn(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        var employeeId = HttpContext.Items["EmployeeId"]?.ToString();
        try
        {
            await _purchaseService.ConfirmPurchaseReturnAsync(id, tenantId, employeeId, ct);
            return Ok();
        }
        catch (Exception ex) when (BusyDocument.IsDeadlock(ex))   // 20270101
        {
            return BadRequest(new { message = BusyDocument.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // 매입반품 취소 — confirmed → canceled (15차 적대검증 15-P1 봉합). confirm 대칭.
    [HttpPost("returns/{id}/cancel")]
    [RequirePermission("PURCHASE", "delete")]
    public async Task<IActionResult> CancelReturn(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        var employeeId = HttpContext.Items["EmployeeId"]?.ToString();
        try
        {
            await _purchaseService.CancelPurchaseReturnAsync(id, tenantId, employeeId, ct);
            return Ok();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (MySqlConnector.MySqlException ex) when (ex.Number == BusyDocument.DeadlockNumber)
        {
            return BadRequest(new { message = BusyDocument.Message });
        }
    }

    [HttpDelete("returns/{id}")]
    [RequirePermission("PURCHASE", "delete")]
    public async Task<IActionResult> DeleteReturn(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        try
        {
            await _purchaseService.DeletePurchaseReturnAsync(id, tenantId, ct);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // P0 #1 — 매입반품 신규 작성 (receipt_id 없이도 가능)
    [HttpPost("returns")]
    [RequirePermission("PURCHASE", "create")]
    public async Task<IActionResult> CreateReturn([FromBody] CreatePurchaseReturnRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        try
        {
            var (returnId, returnNo) = await _purchaseService.CreatePurchaseReturnAsync(request, tenantId, ct);
            return Created($"/api/purchase/returns/{returnId}", new { returnId, returnNo });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // P0 #1 — draft 상태 매입반품 수정
    [HttpPut("returns/{id}")]
    [RequirePermission("PURCHASE", "update")]
    public async Task<IActionResult> UpdateReturn(string id, [FromBody] UpdatePurchaseReturnRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        try
        {
            await _purchaseService.UpdatePurchaseReturnAsync(id, request, tenantId, ct);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("receipts/{id}/convert-to-return")]
    [RequirePermission("PURCHASE", "create")]
    public async Task<IActionResult> ConvertReceiptToReturn(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        try
        {
            var (returnId, returnNo) = await _purchaseService.ConvertReceiptToReturnAsync(id, tenantId, ct);
            return Ok(new { returnId, returnNo });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("receipts")]
    [RequirePermission("PURCHASE", "create")]
    public async Task<IActionResult> CreateReceipt([FromBody] CreateReceiptRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var id = await _purchaseService.CreateReceiptAsync(request, ct);
        return Created($"/api/purchase/receipts/{id}", new { id });
    }

    [HttpGet("receipts/{id}")]
    [RequirePermission("PURCHASE", "view")]
    public async Task<IActionResult> GetReceipt(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var detail = await _purchaseService.GetReceiptDetailAsync(id, tenantId, ct);
        if (detail is null) return NotFound();
        return Ok(detail);
    }

    // 20261229 결함 30 — 임시저장 매입명세서를 고쳐 저장한다. 번호는 그대로다.
    [HttpPut("receipts/{id}")]
    [RequirePermission("PURCHASE", "update")]
    public async Task<IActionResult> UpdateReceipt(string id, [FromBody] UpdateReceiptRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        try
        {
            await _purchaseService.UpdatePurchaseReceiptAsync(id, request, tenantId, ct);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpDelete("receipts/{id}")]
    [RequirePermission("PURCHASE", "delete")]
    public async Task<IActionResult> DeleteReceipt(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        try
        {
            await _purchaseService.DeletePurchaseReceiptAsync(id, tenantId, ct);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("receipts/{id}/confirm")]
    [IdempotencyKey]
    [RequirePermission("PURCHASE", "update")]
    public async Task<IActionResult> ConfirmReceipt(string id, [FromBody] ConfirmReceiptRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        try
        {
            await _purchaseService.ConfirmReceiptAsync(id, request, ct);
            return Ok(new { id, status = "confirmed" });
        }
        catch (Exception ex) when (BusyDocument.IsDeadlock(ex))
        {
            return BadRequest(new { message = BusyDocument.Message });
        }
    }
}
