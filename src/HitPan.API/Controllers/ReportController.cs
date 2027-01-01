using HitPan.API.Authorization;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

[ApiController]
[Route("api/reports")]
[Authorize]
public class ReportController : ControllerBase
{
    private readonly IReportService _reportService;
    private readonly IStockStatusQuery _stockStatus;

    public ReportController(IReportService reportService, IStockStatusQuery stockStatus)
    {
        _reportService = reportService;
        _stockStatus = stockStatus;
    }

    /// <summary>
    /// 견적 현황을 조회한다.
    /// </summary>
    [HttpGet("quotations")]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("QUOTATION", "view")] // 20261230 결함 97
    public async Task<IActionResult> GetQuotationReport(
        [FromQuery] string view = "period",
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? partner = null,
        CancellationToken ct = default)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var rows = await _reportService.GetQuotationReportAsync(view, tenantId, from, to, partner, ct)
            .ConfigureAwait(false);
        return Ok(rows);
    }

    /// <summary>
    /// 수주 현황을 조회한다.
    /// </summary>
    [HttpGet("sales-orders")]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("SALES_ORDER", "view")] // 20261230 결함 97
    public async Task<IActionResult> GetSalesOrderReport(
        [FromQuery] string view = "period",
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? partner = null,
        CancellationToken ct = default)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var rows = await _reportService.GetSalesOrderReportAsync(view, tenantId, from, to, partner, ct)
            .ConfigureAwait(false);
        return Ok(rows);
    }

    /// <summary>
    /// 판매(거래명세서) 현황을 조회한다.
    /// </summary>
    [HttpGet("sales")]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("DELIVERY", "view")] // 20261230 결함 97
    public async Task<IActionResult> GetSalesReport(
        [FromQuery] string view = "period",
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? partner = null,
        CancellationToken ct = default)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var rows = await _reportService.GetSalesReportAsync(view, tenantId, from, to, partner, ct)
            .ConfigureAwait(false);
        return Ok(rows);
    }

    /// <summary>
    /// 발주 현황을 조회한다.
    /// </summary>
    [HttpGet("purchase-orders")]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("PURCHASE_ORDER", "view")] // 20261229 결함 3
    public async Task<IActionResult> GetPurchaseOrderReport(
        [FromQuery] string view = "period",
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? partner = null,
        CancellationToken ct = default)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var rows = await _reportService.GetPurchaseOrderReportAsync(view, tenantId, from, to, partner, ct)
            .ConfigureAwait(false);
        return Ok(rows);
    }

    /// <summary>
    /// 매입 현황을 조회한다.
    /// </summary>
    [HttpGet("purchases")]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("PURCHASE", "view")] // 20261229 결함 3
    public async Task<IActionResult> GetPurchaseReport(
        [FromQuery] string view = "period",
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? partner = null,
        CancellationToken ct = default)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var rows = await _reportService.GetPurchaseReportAsync(view, tenantId, from, to, partner, ct)
            .ConfigureAwait(false);
        return Ok(rows);
    }

    /// <summary>
    /// 반품 현황을 조회한다.
    /// </summary>
    [HttpGet("returns")]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("PURCHASE", "view")] // 20261229 결함 3
    public async Task<IActionResult> GetReturnReport(
        [FromQuery] string view = "period",
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? partner = null,
        CancellationToken ct = default)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var rows = await _reportService.GetReturnReportAsync(view, tenantId, from, to, partner, ct)
            .ConfigureAwait(false);
        return Ok(rows);
    }


    /// <summary>
    /// 매출반품(반품확인서) 현황을 조회한다 (20260825작6).
    /// </summary>
    /// <remarks>
    /// 사장님 정의(2026-08-25): <i>"매출에 있는 반품 = 사용자의 고객사가 반품처리한 품목관리"</i>.
    /// 매입반품(<c>GET returns</c>)과 방향이 반대인 별개 업무라 경로를 나눈다.
    /// </remarks>
    [HttpGet("sales-returns")]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("DELIVERY", "view")] // 20261230 결함 97
    public async Task<IActionResult> GetSalesReturnReport(
        [FromQuery] string view = "period",
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? partner = null,
        CancellationToken ct = default)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var rows = await _reportService.GetSalesReturnReportAsync(view, tenantId, from, to, partner, ct)
            .ConfigureAwait(false);
        return Ok(rows);
    }
    /// <summary>
    /// 판매 순위표를 조회한다.
    /// </summary>
    [HttpGet("sales-ranking")]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("DELIVERY", "view")] // 20261230 결함 97
    public async Task<IActionResult> GetSalesRanking(
        [FromQuery] string view = "partner",
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? partner = null,
        CancellationToken ct = default)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var rows = await _reportService.GetSalesRankingAsync(view, tenantId, from, to, partner, ct)
            .ConfigureAwait(false);
        return Ok(rows);
    }

    /// <summary>
    /// 판매 수익성 분석을 조회한다.
    /// </summary>
    // 🔴 W-S-01 갈래 A (2026-11-27 · 작업지시서 20261127작 §2 · 설계 §2-3 · PM 결재 P4) — 01b-06 판매수익성분석 서버 닫음.
    //   [NonAction] — 서버 라우트에 등록하지 않는다(부르면 404 가 아니다 — 실측(M-5a): GET 은 화면 첫 장 200 HTML · 그 밖 방법은 405 빈 본문 · 처리기에 닿지 않음). 같은 보고서 함수를 부르는 나머지 두 곳
    //   (SalesProfitabilityTool · AiEmployeeAnalysisService)은 각 클래스 안 깃발로 닫는다.
    //   아래 속성·본문은 보존한다(#1 · 다시 열 때 = [NonAction] 한 줄 뗌 · 정식 판).
    [NonAction]
    [HttpGet("sales-profitability")]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("DELIVERY", "view")] // 20261230 결함 97 — 둘 다 있어야 한다(다시 열 때를 위해 붙여 둔다)
    [RequirePermission("PURCHASE", "view")]
    public async Task<IActionResult> GetSalesProfitability(
        [FromQuery] string view = "partner",
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? partner = null,
        CancellationToken ct = default)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var rows = await _reportService.GetSalesProfitabilityAsync(view, tenantId, from, to, partner, ct)
            .ConfigureAwait(false);
        return Ok(rows);
    }

    /// <summary>
    /// 판매 통계를 조회한다.
    /// </summary>
    [HttpGet("sales-statistics")]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("DELIVERY", "view")] // 20261230 결함 97
    public async Task<IActionResult> GetSalesStatistics(
        [FromQuery] string view = "item-monthly",
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? partner = null,
        CancellationToken ct = default)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var rows = await _reportService.GetSalesStatisticsAsync(view, tenantId, from, to, partner, ct)
            .ConfigureAwait(false);
        return Ok(rows);
    }

    /// <summary>
    /// 매입 순위표를 조회한다.
    /// </summary>
    [HttpGet("purchase-ranking")]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("PURCHASE", "view")] // 20261229 결함 3
    public async Task<IActionResult> GetPurchaseRanking(
        [FromQuery] string view = "item",
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? partner = null,
        CancellationToken ct = default)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var rows = await _reportService.GetPurchaseRankingAsync(view, tenantId, from, to, partner, ct)
            .ConfigureAwait(false);
        return Ok(rows);
    }

    /// <summary>
    /// 매입 통계를 조회한다.
    /// </summary>
    [HttpGet("purchase-statistics")]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("PURCHASE", "view")] // 20261229 결함 3
    public async Task<IActionResult> GetPurchaseStatistics(
        [FromQuery] string view = "item-monthly",
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? partner = null,
        CancellationToken ct = default)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var rows = await _reportService.GetPurchaseStatisticsAsync(view, tenantId, from, to, partner, ct)
            .ConfigureAwait(false);
        return Ok(rows);
    }

    /// <summary>
    /// 수불부(원장)를 조회한다. (상품별 / 업체별)
    /// </summary>
    [HttpGet("stock-ledger")]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("STOCK", "view")] // 20261230 결함 97
    public async Task<IActionResult> GetStockLedger(
        [FromQuery] string view = "item",
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? partner = null,
        [FromQuery] string? item = null,
        [FromQuery] string? itemId = null,
        [FromQuery] string? partnerId = null,
        CancellationToken ct = default)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        // 봉합 (2026-06-23, 19차): 상품별 수불부는 item= 로 분리 — 종전엔 품목명을 partner= 로 보내 0건이었다.
        var rows = await _reportService.GetStockLedgerAsync(view, tenantId, from, to, partner, ct, item, itemId, partnerId)
            .ConfigureAwait(false);
        return Ok(rows);
    }

    /// <summary>
    /// 재고현황 7종을 조회한다. 기간(from · to)은 기간별에서만, 해(year)는 년간월별에서만 쓴다.
    /// </summary>
    [HttpGet("stock-status")]
    [Authorize(Policy = "TenantOnly")]
    [RequirePermission("STOCK", "view")] // 20261230 결함 97
    public async Task<IActionResult> GetStockStatus(
        [FromQuery] string view = "current",
        [FromQuery] string? keyword = null,
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] int? year = null,
        CancellationToken ct = default)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        // 결함 88: 유형마다 제 칸을 가진 새 조회를 부른다. 옛 GetStockStatusAsync 는 남겨 두되 여기서 안 부른다.
        var rows = await _stockStatus.GetAsync(view, tenantId, keyword, from, to, year, ct)
            .ConfigureAwait(false);
        return Ok(rows);
    }
}
