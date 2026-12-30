using HitPan.API.Authorization;
using HitPan.Application.DTOs.Item;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

[ApiController]
[Route("api/items")]
// 20261227 DC-753 · DF-E-048-⑵ · DF-E-044-—
// ⬛ 이전 문은 깃 이력
[Authorize(Policy = "TenantOnly")]
public sealed class ItemController : ControllerBase
{
    private readonly IItemService _svc;

    public ItemController(IItemService svc)
    {
        _svc = svc;
    }

    // 상품 찾기 — 견적 · 수주 · 발주 · 매입 화면이 함께 쓴다(권한 줄을 보지 않음 · 20261227)
    [HttpGet]
    [Authorize(Policy = "TenantOnly")]
    public async Task<IActionResult> GetList(
        [FromQuery] string? search,
        [FromQuery] string? group,
        [FromQuery] string? type,
        [FromQuery] bool excludeBom,
        CancellationToken ct,
        [FromQuery] bool includeDeletedStocked = false)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid))
        {
            return Forbid();
        }

        var result = await _svc.GetListAsync(tid, search, group, type, excludeBom, ct).ConfigureAwait(false);
        // 결함 91 — 삭제했지만 재고가 남은 상품은 재고 실사에서만 부른다. 매입 · 판매 화면은 이 표시를 붙이지 않는다.
        if (includeDeletedStocked) result.AddRange(await _svc.GetDeletedStockedAsync(tid, ct).ConfigureAwait(false));
        return Ok(result);
    }

    [HttpGet("groups")]
    [Authorize(Policy = "TenantOnly")]
    public async Task<IActionResult> GetGroups(CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid))
        {
            return Forbid();
        }

        var result = await _svc.GetGroupsAsync(tid, ct).ConfigureAwait(false);
        return Ok(result);
    }

    [HttpGet("{id}/special-prices")]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("ITEM", "view")]
    public async Task<IActionResult> GetSpecialPrices(string id, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid))
        {
            return Forbid();
        }

        var result = await _svc.GetSpecialPricesAsync(id, tid, ct).ConfigureAwait(false);
        return Ok(result);
    }

    [HttpPut("{id}/special-prices")]
    // ⬛ 이전 문(20261227): [Authorize(Policy = "TenantAdminOnly")]
    [RequirePermission("ITEM", "update")]
    public async Task<IActionResult> UpsertSpecialPrice(string id, [FromBody] ItemSpecialPriceDto dto, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid))
        {
            return Forbid();
        }

        await _svc.UpsertSpecialPriceAsync(id, dto, tid, ct).ConfigureAwait(false);
        return Ok();
    }

    [HttpDelete("{id}/special-prices/{priceId}")]
    // ⬛ 이전 문(20261227): [Authorize(Policy = "TenantAdminOnly")]
    [RequirePermission("ITEM", "delete")]
    public async Task<IActionResult> DeleteSpecialPrice(string id, string priceId, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid))
        {
            return Forbid();
        }

        _ = id;
        await _svc.DeleteSpecialPriceAsync(priceId, tid, ct).ConfigureAwait(false);
        return Ok();
    }

    [HttpGet("{id}")]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("ITEM", "view")]
    public async Task<IActionResult> Get(string id, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid))
        {
            return Forbid();
        }

        var result = await _svc.GetAsync(id, tid, ct).ConfigureAwait(false);
        if (result is null)
        {
            return NotFound();
        }

        return Ok(result);
    }

    [HttpPost]
    // ⬛ 이전 문(20261227): [Authorize(Policy = "TenantAdminOnly")]
    [RequirePermission("ITEM", "create")]
    public async Task<IActionResult> Create([FromBody] CreateItemDto dto, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid))
        {
            return Forbid();
        }

        try
        {
            var id = await _svc.CreateAsync(dto, tid, ct).ConfigureAwait(false);
            return CreatedAtAction(nameof(Get), new { id }, new { id });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("{id}")]
    // ⬛ 이전 문(20261227): [Authorize(Policy = "TenantAdminOnly")]
    [RequirePermission("ITEM", "update")]
    public async Task<IActionResult> Update(string id, [FromBody] UpdateItemDto dto, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid))
        {
            return Forbid();
        }

        try
        {
            await _svc.UpdateAsync(id, dto, tid, ct).ConfigureAwait(false);
            return Ok();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpDelete("{id}")]
    // ⬛ 이전 문(20261227): [Authorize(Policy = "TenantAdminOnly")]
    [RequirePermission("ITEM", "delete")]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        var tid = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tid))
        {
            return Forbid();
        }

        await _svc.DeleteAsync(id, tid, ct).ConfigureAwait(false);
        return Ok();
    }
}
