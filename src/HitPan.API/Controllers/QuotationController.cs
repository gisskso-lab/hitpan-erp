using HitPan.API.Authorization;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Interfaces;
using HitPan.Contracts.Idempotency;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

/// <summary>
/// 견적서 API를 제공한다.
/// </summary>
[ApiController]
[Route("api/quotations")]
// 20261230 결함 97 — 권한 확인은 함수마다 붙인 표식이 한다. 새 함수에도 반드시 붙인다(전수표 시험이 본다).
[Authorize(Policy = "TenantOnly")]
public class QuotationController : ControllerBase
{
    // 견적서 서비스다.
    private readonly IQuotationService _quotationService;

    /// <summary>
    /// 생성자를 초기화한다.
    /// </summary>
    /// <param name="quotationService">견적서 서비스다.</param>
    public QuotationController(IQuotationService quotationService)
    {
        _quotationService = quotationService;
    }

    /// <summary>
    /// 견적서 목록을 조회한다.
    /// </summary>
    /// <param name="from">시작일 필터다.</param>
    /// <param name="to">종료일 필터다.</param>
    /// <param name="partner">거래처명 필터다.</param>
    /// <param name="status">상태 필터다.</param>
    /// <param name="ct">취소 토큰이다.</param>
    /// <returns>견적서 목록이다.</returns>
    [HttpGet]
    [RequirePermission("QUOTATION", "view")]
    public async Task<IActionResult> GetList(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] string? partner,
        [FromQuery] string? status,
        CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var result = await _quotationService.GetListAsync(tenantId, from, to, partner, status, ct);
        return Ok(result);
    }

    /// <summary>
    /// 견적서 상세를 조회한다.
    /// </summary>
    /// <param name="id">견적서 식별자다.</param>
    /// <param name="ct">취소 토큰이다.</param>
    /// <returns>견적서 상세다.</returns>
    [HttpGet("{id}")]
    [RequirePermission("QUOTATION", "view")]
    public async Task<IActionResult> Get(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var result = await _quotationService.GetAsync(tenantId, id, ct);
        if (result is null)
        {
            return NotFound();
        }

        return Ok(result);
    }

    /// <summary>
    /// 견적서를 생성한다.
    /// </summary>
    /// <param name="request">생성 요청 데이터다.</param>
    /// <param name="ct">취소 토큰이다.</param>
    /// <returns>생성된 견적서 식별자다.</returns>
    [HttpPost]
    [IdempotencyKey]   // 20270101 — 답이 끊긴 뒤 다시 누르거나 겹쳐 와도 한 장
    [RequirePermission("QUOTATION", "create")]
    public async Task<IActionResult> Create([FromBody] CreateQuotationRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        try
        {
            request.SaveKey = Request.Headers[IdempotencyConstants.HeaderName].ToString();   // 20270101 — 키 기록이 없어도 같은 저장은 한 장
            var id = await _quotationService.CreateAsync(tenantId, request, ct);
            return Created($"/api/quotations/{id}", new { id });
        }
        catch (Exception ex) when (BusyDocument.IsDeadlock(ex))
        {
            return BadRequest(new { message = BusyDocument.Message });
        }
    }

    /// <summary>
    /// 견적서를 수정한다.
    /// </summary>
    /// <param name="id">견적서 식별자다.</param>
    /// <param name="request">수정 요청 데이터다.</param>
    /// <param name="ct">취소 토큰이다.</param>
    /// <returns>수정 결과다.</returns>
    [HttpPut("{id}")]
    [RequirePermission("QUOTATION", "update")]
    public async Task<IActionResult> Update(string id, [FromBody] UpdateQuotationRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        try
        {
            await _quotationService.UpdateAsync(tenantId, id, request, ct);
            return Ok();
        }
        catch (Exception ex) when (BusyDocument.IsDeadlock(ex))
        {
            return BadRequest(new { message = BusyDocument.Message });
        }
    }

    /// <summary>
    /// 견적서를 소프트 삭제한다.
    /// </summary>
    /// <param name="id">견적서 식별자다.</param>
    /// <param name="ct">취소 토큰이다.</param>
    /// <returns>삭제 결과다.</returns>
    [HttpDelete("{id}")]
    [RequirePermission("QUOTATION", "delete")]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        try
        {
            await _quotationService.DeleteAsync(tenantId, id, ct);
            return Ok();
        }
        catch (Exception ex) when (BusyDocument.IsDeadlock(ex))
        {
            return BadRequest(new { message = BusyDocument.Message });
        }
    }

    /// <summary>
    /// 견적서를 수주서로 전환한다.
    /// </summary>
    /// <param name="id">견적서 식별자다.</param>
    /// <param name="ct">취소 토큰이다.</param>
    /// <returns>전환된 수주서 식별자다.</returns>
    [HttpPost("{id}/convert")]
    [RequirePermission("SALES_ORDER", "create")]
    public async Task<IActionResult> ConvertToSalesOrder(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        try
        {
            var convertedOrderId = await _quotationService.ConvertToSalesOrderAsync(tenantId, id, ct);
            return Ok(new { id, convertedOrderId, status = "converted" });
        }
        catch (Exception ex) when (BusyDocument.IsDeadlock(ex))
        {
            return BadRequest(new { message = BusyDocument.Message });
        }
    }
}
