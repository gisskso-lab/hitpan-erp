using System.Security.Claims;
using HitPan.API.Authorization;
using HitPan.Application.Common;
using HitPan.Application.DTOs.Partner;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

[ApiController]
[Route("api/partners")]
[Authorize]
public class PartnerController : ControllerBase
{
    private readonly IPartnerService _partnerService;
    private readonly IPermissionService _permission;
    private readonly ILogger<PartnerController> _logger;

    // ⬛ 이전 생성자: public PartnerController(IPartnerService partnerService)
    public PartnerController(IPartnerService partnerService, IPermissionService permission, ILogger<PartnerController> logger)
    {
        _partnerService = partnerService;
        _permission = permission;
        _logger = logger;
    }

    /// <summary>
    /// 20261225 DC-753 · DF-E-030-⑵ — 거래처 잔액을 누가 보나 = 「수금」 보기(미수금 연체와 같은 권한). 대표는 늘 참.
    /// 403 으로 막지 않는다 — 여러 화면이 이 목록으로 업체를 고른다. 잔액 값만 빠진다.
    /// 판정이 던지면 잔액을 빼고 기록만 남긴다(#15) — 응답은 200(달력 <c>GetVisibleMoneyAxesAsync</c> 와 같은 방식).
    /// </summary>
    private async Task<bool> CanSeeBalanceAsync(string tenantId, CancellationToken ct)
    {
        var userId = HttpContext.Items["UserId"]?.ToString();
        if (string.IsNullOrEmpty(userId)) return false;
        try
        {
            return await _permission.HasPermissionAsync(userId, tenantId, "COLLECTION", "view", ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "[Partner] 잔액 권한 판정 실패 — 잔액을 빼고 보낸다 tenant={TenantId}", tenantId);
            return false;
        }
    }

    [HttpGet]
    [Authorize(Policy = "TenantOnly")]
    public async Task<IActionResult> GetList([FromQuery] string? search, [FromQuery] string? type, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var canSeeBalance = await CanSeeBalanceAsync(tenantId, ct).ConfigureAwait(false);
        var list = await _partnerService.GetPartnerListAsync(tenantId, canSeeBalance, search, type, ct).ConfigureAwait(false);
        return Ok(list);
    }

    /// <summary>
    /// 서버 페이지네이션 버전 (2026-05-13 야간 신규, 헌법 #25 정공법).
    /// 기존 GetList(/) 유지 — Razor가 ServerData 패턴으로 전환 시 이 엔드포인트 사용.
    /// </summary>
    [HttpGet("paged")]
    [Authorize(Policy = "TenantOnly")]
    public async Task<IActionResult> GetListPaged(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        [FromQuery] string? search = null,
        [FromQuery] string? type = null,
        CancellationToken ct = default)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var req = new PagedRequest { Page = page, PageSize = pageSize, Search = search };
        var canSeeBalance = await CanSeeBalanceAsync(tenantId, ct).ConfigureAwait(false);
        var result = await _partnerService.GetPartnerListPagedAsync(tenantId, canSeeBalance, req, type, ct).ConfigureAwait(false);
        return Ok(result);
    }

    // 20261230 결함 97 — 권한 확인(찾기 값만 준다 · 업체 목록과 같은 문)
    [HttpGet("search")]
    [Authorize(Policy = "TenantOnly")]
    public async Task<IActionResult> SearchPartners([FromQuery] string q, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var result = await _partnerService.SearchPartnersAsync(tenantId, q, ct).ConfigureAwait(false);
        return Ok(result);
    }

    [HttpGet("{id}")]
    [Authorize(Policy = "TenantOnly")]
    public async Task<IActionResult> GetDetail(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var canSeeBalance = await CanSeeBalanceAsync(tenantId, ct).ConfigureAwait(false);
        var row = await _partnerService.GetPartnerDetailAsync(id, tenantId, canSeeBalance, ct).ConfigureAwait(false);
        if (row is null)
        {
            return NotFound();
        }

        return Ok(row);
    }

    [HttpPost]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Create([FromBody] CreatePartnerDto dto, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        try
        {
            var newId = await _partnerService.CreatePartnerAsync(dto, tenantId, ct).ConfigureAwait(false);
            return Ok(new { partnerId = newId });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("{id}")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Update(string id, [FromBody] UpdatePartnerDto dto, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        try
        {
            await _partnerService.UpdatePartnerAsync(id, dto, tenantId, ct).ConfigureAwait(false);
            return Ok();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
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

        await _partnerService.DeletePartnerAsync(id, tenantId, ct).ConfigureAwait(false);
        return Ok();
    }

    [HttpGet("{id}/master-special-prices")]
    [Authorize(Policy = "TenantOnly")]
    [RequireAnyPermission("QUOTATION:view", "SALES_ORDER:view", "DELIVERY:view", "PURCHASE_ORDER:view", "PURCHASE:view", "PARTNER:update", "PARTNER:delete")] // 20261230 결함 97
    public async Task<IActionResult> GetMasterSpecialPrices(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var list = await _partnerService.GetPartnerSpecialPricesAsync(id, tenantId, ct).ConfigureAwait(false);
        return Ok(list);
    }

    [HttpPost("{id}/master-special-prices")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> UpsertMasterSpecialPrice(string id, [FromBody] PartnerSpecialPriceDto dto, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        await _partnerService.UpsertPartnerSpecialPriceAsync(id, dto, tenantId, ct).ConfigureAwait(false);
        return Ok();
    }

    [HttpDelete("master-special-prices/{priceId}")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> DeleteMasterSpecialPrice(string priceId, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        await _partnerService.DeletePartnerSpecialPriceByIdAsync(priceId, tenantId, ct).ConfigureAwait(false);
        return Ok();
    }

    /// <summary>AR Aging 연체 버킷 — 전 거래처 or 특정 거래처 연체 현황.</summary>
    // 20261225 DC-753 · DF-E-009-④ — 미수금은 수금 화면과 같은 숫자라 「수금」 보기로 연다(역할이 아니라 권한 표)
    // ⬛ 이전 문: [Authorize(Policy = "SalesOnly")]
    [HttpGet("aging")]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("COLLECTION", "view")]
    public async Task<IActionResult> GetAging([FromServices] System.Data.IDbConnection db, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        // 🔴 20260915작1 갈래 E (설계 §17 · R-A2 (나)) — 종전 v_partner_aging_buckets 뷰 조회를 같은 식의 인라인 SQL 로 옮기고
        //   ① 이월잔액 행이 있는 회사는 이관 명세서(source_type='migration')를 빼고 ② 「이전 프로그램 이월」 미수(+ 잔액)를 기준일 나이로 한 번 더한다.
        //   뷰는 source_type 을 내놓지 않아 뷰 밖에서 이관 행을 뺄 수 없다(뷰 DDL 은 이 갈래 파일 밖 · 뷰 자체는 무수정).
        //   이월잔액 행이 없는 회사는 종전 뷰와 결과가 같다(뷰 식: 확정 명세서 중 연결된 활성 수금이 하나도 없는 것).
        // 🔴 20260915작1 3판 R2 (설계 §20 #8) — 이월 부분 amt = R(P)>0 · 나이 = base_date. 종전 hc 서브쿼리(사람 수금 → 이관 명세서)는
        //   공용 파생표 LegacyBalanceMatching.ReceivableRemainingSql 의 M(갈래 E 호환분) 안에 있고, 이월 수금(legacy_balance)도 함께 빠진다.
        // 20261230 결함 55 — 명세서 부분은 「수금이 하나도 없는 명세서의 전액」에서 수금 화면과 같은 전표 식(반품과 일부 수금을 뺀 남은 돈)으로 바꿨다.
        var sql = $$"""
            SELECT x.partner_id AS PartnerId, p.partner_name AS PartnerName,
                   SUM(x.cnt) AS OpenInvoices,
                   SUM(CASE WHEN x.age <= 30 THEN x.amt ELSE 0 END) AS Bucket0_30,
                   SUM(CASE WHEN x.age BETWEEN 31 AND 60 THEN x.amt ELSE 0 END) AS Bucket31_60,
                   SUM(CASE WHEN x.age BETWEEN 61 AND 90 THEN x.amt ELSE 0 END) AS Bucket61_90,
                   SUM(CASE WHEN x.age > 90 THEN x.amt ELSE 0 END) AS Bucket90Plus,
                   SUM(x.amt) AS TotalUnpaid
            FROM (
                SELECT d8.PartnerId AS partner_id, 1 AS cnt, TO_DAYS(CURDATE()) - TO_DAYS(d8.DeliveryDate) AS age,
                       d8.Outstanding AS amt
                  FROM ({{HitPan.Application.Services.PartnerMoneyFormula.ReceivableDocBaseSql}}) d8
                 WHERE d8.Outstanding > 0
                UNION ALL
                SELECT r8.partner_id, 1 AS cnt, TO_DAYS(CURDATE()) - TO_DAYS(r8.base_date) AS age,
                       r8.remaining_amount AS amt
                  FROM ({{HitPan.Application.Services.LegacyBalanceMatching.ReceivableRemainingSql}}) r8
                 WHERE r8.remaining_amount > 0
            ) x
            JOIN partners p ON p.tenant_id = @TenantId AND p.partner_id = x.partner_id
            GROUP BY x.partner_id, p.partner_name
            ORDER BY TotalUnpaid DESC
            """;

        var rows = await Dapper.SqlMapper.QueryAsync(db, new Dapper.CommandDefinition(sql, new { TenantId = tenantId }, cancellationToken: ct));
        return Ok(rows);
    }

    // 20261229 DC-773 결함 8 — 권한 확인
    [HttpGet("{id}/balance")]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("COLLECTION", "view")]
    [RequirePermission("PAYMENT", "view")]
    public async Task<IActionResult> GetBalance(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var balance = await _partnerService.GetBalanceAsync(id, ct);
        if (balance is null)
        {
            return NotFound();
        }

        return Ok(balance);
    }

    [HttpGet("{id}/special-prices")]
    [Authorize(Policy = "TenantOnly")]
    [RequireAnyPermission("QUOTATION:view", "SALES_ORDER:view", "DELIVERY:view", "PURCHASE_ORDER:view", "PURCHASE:view", "PARTNER:update", "PARTNER:delete")] // 20261230 결함 97
    public async Task<IActionResult> GetSpecialPrices(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var role = User.FindFirst(ClaimTypes.Role)?.Value;
        var employeeId = User.FindFirst("employee_id")?.Value;
        if (role == "sales_user")
        {
            var ok = await _partnerService.IsAssignedPartnerAsync(employeeId, id, tenantId, ct);
            if (!ok) return Forbid();
        }

        var result = await _partnerService.GetSpecialPricesAsync(id, tenantId, ct);
        return Ok(result);
    }

    [HttpPost("{id}/special-prices")]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("PARTNER", "update")] // 20261230 결함 97
    public async Task<IActionResult> UpsertSpecialPrice(string id, [FromBody] SpecialPriceUpsertDto dto, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var userId = User.FindFirst("employee_id")?.Value ?? string.Empty;
        await _partnerService.UpsertSpecialPriceAsync(id, dto, tenantId, userId, ct);
        return Ok();
    }

    /// <summary>
    /// 단가 참고값 4종을 읽는다 — 명세서 화면 말풍선용 (20260820작4 · 설계2).
    /// </summary>
    /// <remarks>
    /// 🔴 사장님 설계: <i>"마우스 커서 갖다대면, 업체특별단가·최종단가·표준단가·혹은
    /// 상품특별단가를 고객이 볼 수 있도록"</i>
    ///
    /// <para>
    /// ⚠️ <paramref name="purchase"/> 는 <b>최종단가의 출처</b>를 가른다 —
    /// 발주·매입·반품은 <c>true</c>(산 값), 견적·수주·판매는 <c>false</c>(판 값).
    /// </para>
    ///
    /// <para>
    /// 🔴 권한은 <b>그 단가를 쓰는 전표의 조회</b>로 둔다(20261230 결함 97) — 판 값은 견적 · 수주 · 명세서 가운데 하나,
    /// 산 값은 발주 · 매입 가운데 하나. 이 값은 전표를 쓰는 실무자가 <b>보기만</b> 하는 것이라
    /// 등록 권한을 요구하면 <b>정작 쓸 사람이 못 본다.</b>
    /// ⚠️ 담당업체 제한(<c>sales_user</c>)은 위 조회 API 와 <b>똑같이</b> 건다 — 남의 업체 단가는 못 본다.
    /// </para>
    /// </remarks>
    [HttpGet("{id}/price-hint/{itemId}")]
    [Authorize(Policy = "TenantOnly")]
    [RequireAnyPermission("QUOTATION:view", "SALES_ORDER:view", "DELIVERY:view", "PURCHASE_ORDER:view", "PURCHASE:view")] // 20261230 결함 97
    public async Task<IActionResult> GetPriceHint(
        string id, string itemId, [FromQuery] bool purchase, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        // 20261230 결함 97 — 위 표식은 「전표 하나라도」까지만 본다. 묻는 값의 쪽은 여기서 가른다.
        var mine = purchase ? PurchasePriceViewers : SalesPriceViewers;
        if (!await HasAnyViewAsync(tenantId, mine, ct).ConfigureAwait(false))
            return PermissionDenied.Result(mine.Select(m => (m, "view")).ToArray());

        var role = User.FindFirst(ClaimTypes.Role)?.Value;
        var employeeId = User.FindFirst("employee_id")?.Value;
        if (role == "sales_user")
        {
            var ok = await _partnerService.IsAssignedPartnerAsync(employeeId, id, tenantId, ct);
            if (!ok) return Forbid();
        }

        var hint = await _partnerService.GetPriceHintAsync(id, itemId, tenantId, purchase, ct)
            .ConfigureAwait(false);
        return Ok(hint);
    }

    private static readonly string[] SalesPriceViewers = { "QUOTATION", "SALES_ORDER", "DELIVERY" };
    private static readonly string[] PurchasePriceViewers = { "PURCHASE_ORDER", "PURCHASE" };

    private async Task<bool> HasAnyViewAsync(string tenantId, string[] menus, CancellationToken ct)
    {
        var userId = HttpContext.Items["UserId"]?.ToString();
        if (string.IsNullOrEmpty(userId)) return false;
        foreach (var menu in menus)
        {
            if (await _permission.HasPermissionAsync(userId, tenantId, menu, "view", ct).ConfigureAwait(false)) return true;
        }
        return false;
    }

    [HttpDelete("{id}/special-prices/{itemId}")]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("PARTNER", "delete")] // 20261230 결함 97
    public async Task<IActionResult> DeleteSpecialPrice(string id, string itemId, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        await _partnerService.DeleteSpecialPriceAsync(id, itemId, tenantId, ct);
        return Ok();
    }
}
