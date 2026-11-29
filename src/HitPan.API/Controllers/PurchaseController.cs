using HitPan.Application.DTOs.Purchase;
using HitPan.Application.Interfaces;
using HitPan.Contracts.Idempotency;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

[ApiController]
[Route("api/purchase")]
[Authorize(Policy = "PurchaseOnly")]
public class PurchaseController : ControllerBase
{
    private readonly IPurchaseService _purchaseService;

    public PurchaseController(IPurchaseService purchaseService)
    {
        _purchaseService = purchaseService;
    }

    [HttpGet("orders")]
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

    // 🔴 2026-11-29 §17 고침 4 ① (PR #1058 · [4] 재확인 P1-A) — 저장 입구 멱등.
    //   화면의 _isSaving 막음은 한 호출 안의 둘째 클릭만 막는다. 서버가 전표를 만들고 응답만 잃으면 화면에는
    //   「저장하지 못했습니다」 가 뜨고 사용자는 실패로 믿어 반드시 다시 누른다 → 전표 2장. 발주는 매입전환의
    //   머리라 중복 발주가 중복 매입·중복 재고로 이어진다(헌법 #20). 아래 확정 입구와 같은 꼴로 서버에서 막는다.
    //   키는 화면이 보낸다 — PurchaseOrderPage.SaveAsync 가 "po-save-" + 초안 Id 로 만든다.
    [HttpPost("orders")]
    [IdempotencyKey]
    public async Task<IActionResult> CreateOrder([FromBody] CreatePurchaseOrderRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var id = await _purchaseService.CreateOrderAsync(request, ct);
        return Created($"/api/purchase/orders/{id}", new { id });
    }

    [HttpGet("orders/{id}")]
    public async Task<IActionResult> GetOrder(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var detail = await _purchaseService.GetOrderDetailAsync(id, tenantId, ct);
        if (detail is null) return NotFound();
        return Ok(detail);
    }

    [HttpDelete("orders/{id}")]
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
    public async Task<IActionResult> GetPurchaseReturnReasons(CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var reasons = await _purchaseService.GetPurchaseReturnReasonsAsync(tenantId, ct);
        return Ok(reasons);
    }

    [HttpGet("returns/{id}")]
    public async Task<IActionResult> GetReturn(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var detail = await _purchaseService.GetReturnDetailAsync(id, tenantId, ct);
        if (detail is null) return NotFound();
        return Ok(detail);
    }

    [HttpPost("orders/{id}/convert-to-receipt")]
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
    public async Task<IActionResult> GetReceipts(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] string? status,
        CancellationToken ct,
        // 🔴 20260827작1 §8-B (사장님 결재) — 「반품포함」 조회.
        //   기본 false ⇒ 이 파라미터를 안 보내는 기존 호출은 종전과 완전히 같다.
        [FromQuery] bool includeReturns = false)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var result = await _purchaseService.GetReceiptsAsync(
            tenantId, from, to, status, ct, includeReturns);
        return Ok(result);
    }

    [HttpGet("returns")]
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
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // 매입반품 취소 — confirmed → canceled (15차 적대검증 15-P1 봉합). confirm 대칭.
    [HttpPost("returns/{id}/cancel")]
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
    }

    [HttpDelete("returns/{id}")]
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

    // 🔴 2026-11-29 §17 고침 4 ① (PR #1058 · [4] 재확인 P1-A) — 저장 입구 멱등. 아래 확정 입구와 같은 꼴.
    //   매입은 확정 때 재고에 반영되고(헌법 #20) 수정 API 가 없어 중복 전표를 되돌리기 어렵다. 응답만 잃은 재클릭을
    //   화면 표시로는 막을 수 없다 — 그때 _isSaving 은 이미 풀려 있다. 키는 화면이 보낸다 —
    //   PurchaseReceiptPage.SaveAsync 가 "rc-save-" + 초안 Id 로 만든다.
    [HttpPost("receipts")]
    [IdempotencyKey]
    public async Task<IActionResult> CreateReceipt([FromBody] CreateReceiptRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var id = await _purchaseService.CreateReceiptAsync(request, ct);
        return Created($"/api/purchase/receipts/{id}", new { id });
    }

    [HttpGet("receipts/{id}")]
    public async Task<IActionResult> GetReceipt(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var detail = await _purchaseService.GetReceiptDetailAsync(id, tenantId, ct);
        if (detail is null) return NotFound();
        return Ok(detail);
    }

    [HttpDelete("receipts/{id}")]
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
    public async Task<IActionResult> ConfirmReceipt(string id, [FromBody] ConfirmReceiptRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        await _purchaseService.ConfirmReceiptAsync(id, request, ct);
        return Ok(new { id, status = "confirmed" });
    }
}
