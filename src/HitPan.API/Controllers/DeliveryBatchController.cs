using HitPan.API.Authorization;
using HitPan.API.Services;
using HitPan.Application.DTOs.Sales;
using HitPan.Contracts.Idempotency;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

[ApiController]
[Route("api/delivery")]
// 20261230 결함 97 — 권한 확인은 함수마다 붙인 표식이 한다. 새 함수에도 반드시 붙인다(전수표 시험이 본다).
[Authorize(Policy = "TenantOnly")]
public class DeliveryBatchController : ControllerBase
{
    private readonly IDeliveryBatchService _batchService;

    public DeliveryBatchController(IDeliveryBatchService batchService)
    {
        _batchService = batchService;
    }

    [HttpPost("batch")]
    [IdempotencyKey]   // 20270101 — 답이 끊긴 뒤 다시 누르거나 겹쳐 와도 한 장
    [RequirePermission("DELIVERY", "create")]
    public async Task<ActionResult<List<BatchSaveResult>>> BatchSave(
        [FromBody] List<CreateDeliveryRequest> requests,
        CancellationToken ct)
    {
        // 20270101 — 키 기록이 없어도 같은 묶음은 한 번만. 한 키에 여러 장이라 차례를 붙인다.
        var key = Request.Headers[IdempotencyConstants.HeaderName].ToString();
        if (key.Length > 0) for (var i = 0; i < requests.Count; i++) requests[i].SaveKey = $"{key.Trim()}#{i}";
        var result = await _batchService.SaveBatchAsync(requests, ct);
        return Ok(result);
    }
}
