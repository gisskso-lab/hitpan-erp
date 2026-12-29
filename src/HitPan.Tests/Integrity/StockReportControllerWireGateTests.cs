using HitPan.API.Controllers;
using HitPan.Application.DTOs.Report;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 결함 93 · 88 — 서버 문(ReportController)이 받은 값을 조회에 그대로 넘기는지 본다. DB 없이 컨트롤러를 직접 부른다.
/// </summary>
public sealed class StockReportControllerWireGateTests
{
    private const string Tenant = "wire-tenant";
    private static readonly DateTime From = new(2026, 3, 2);
    private static readonly DateTime To = new(2026, 4, 5);

    private static ReportController Controller(Mock<IReportService> reports, Mock<IStockStatusQuery> stock)
    {
        var http = new DefaultHttpContext();
        http.Items["TenantId"] = Tenant;
        return new ReportController(reports.Object, stock.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };
    }

    [Fact(DisplayName = "93-6 수불부 문이 상품 번호 · 업체 번호를 제자리에 넘기고 그 결과를 돌려준다")]
    public async Task StockLedger_PassesItemIdAndPartnerId()
    {
        var rows = new List<StockLedgerRow> { new() };
        var reports = new Mock<IReportService>(MockBehavior.Strict);
        reports.Setup(r => r.GetStockLedgerAsync("item", Tenant, From, To, "업체 이름", It.IsAny<CancellationToken>(),
                "상품 이름", "item-no-1", "partner-no-2"))
            .ReturnsAsync(rows);

        // 값이 하나라도 빠지거나 자리가 바뀌면 Strict 가짜가 예외를 던진다.
        var result = await Controller(reports, new Mock<IStockStatusQuery>(MockBehavior.Strict))
            .GetStockLedger("item", From, To, "업체 이름", "상품 이름", "item-no-1", "partner-no-2");

        Assert.Same(rows, Assert.IsType<OkObjectResult>(result).Value);
    }

    [Fact(DisplayName = "88-13 재고현황 문이 새 조회를 기간 · 해까지 넘겨 부르고 옛 함수는 안 부른다")]
    public async Task StockStatus_CallsNewQueryWithPeriodAndYear()
    {
        var rows = new List<StockStatusRow> { new() };
        var stock = new Mock<IStockStatusQuery>(MockBehavior.Strict);
        stock.Setup(s => s.GetAsync("period", Tenant, "찾을 말", From, To, 2025, It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows);

        // 옛 함수(IReportService.GetStockStatusAsync)를 부르면 Strict 가짜가 예외를 던진다.
        var result = await Controller(new Mock<IReportService>(MockBehavior.Strict), stock)
            .GetStockStatus("period", "찾을 말", From, To, 2025);

        Assert.Same(rows, Assert.IsType<OkObjectResult>(result).Value);
    }
}
