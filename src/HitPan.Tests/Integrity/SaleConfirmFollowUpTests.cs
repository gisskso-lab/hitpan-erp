using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HitPan.API.Controllers;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Interfaces;
using HitPan.Web.Models;
using HitPan.Web.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261229 결함 41 · 42 · 34 — 판매를 확정하거나 반품을 연 뒤 화면이 묻고 알리는 것. DB 를 쓰지 않는다.</summary>
public sealed partial class SaleConfirmFollowUpTests
{
    [Fact(DisplayName = "결함 41 확정된 건과 재고가 모자라 실패한 건의 후보를 묻고, 다른 까닭으로 실패한 건은 안 물음")]
    public void AutoOrder_AsksForConfirmedAndShortage()
    {
        var response = new BulkConfirmApiResponse
        {
            Success = new List<string> { "A", "B" },
            Failed = new List<BulkConfirmFailedItem>
            {
                new() { Id = "C", Reason = "재고가 부족합니다." },
                new() { Id = "D", Reason = "마감된 기간입니다." },
                new() { Id = null, Reason = "재고가 부족합니다." },
            },
        };
        Assert.Equal(new[] { "A", "B", "C" }, AutoOrderPrompt.TargetIds(response));
        Assert.Equal(new[] { "C" }, AutoOrderPrompt.StockShortageIds(response));
    }

    [Fact(DisplayName = "결함 41 두 전표에 같은 품목이 있어도 한 번만 묻고 한 번만 발주함")]
    public void AutoOrder_MergesSameItem()
    {
        static AutoOrderCandidateModel C(string id, string reason) => new() { ItemId = id, ItemName = "상품" + id, Reason = reason };
        var merged = AutoOrderPrompt.Merge(new[]
        {
            new[] { C("1", "below_safety"), C("2", "out_of_stock") },
            new[] { C("2", "out_of_stock"), C("3", "below_safety") },
        });

        Assert.Equal(new[] { "1", "2", "3" }, merged.Select(x => x.ItemId));
        var text = AutoOrderPrompt.BuildText(merged);
        Assert.Contains("재고가 없는 품목: 1건", text);
        Assert.Contains("안전재고 이하 품목: 2건", text);
        Assert.DoesNotContain("확정 실패", text);
        Assert.Contains("확정 실패한 거래명세서 1건", AutoOrderPrompt.BuildText(merged, 1));
    }

    // ── 결함 42 ────────────────────────────────────────────

    private static SalesController Api(Mock<ISalesService> sales)
    {
        var context = new ControllerContext { HttpContext = new DefaultHttpContext() };
        context.HttpContext.Items["TenantId"] = "T";
        return new SalesController(sales.Object) { ControllerContext = context };
    }

    private static List<string> WarningsOf(IActionResult result)
    {
        var body = Assert.IsType<OkObjectResult>(result).Value!;
        return Assert.IsType<List<string>>(body.GetType().GetProperty("warnings")!.GetValue(body));
    }

    [Fact(DisplayName = "결함 42 한 건 · 일괄 확정 응답 — 확정하기 전에 읽은 창고 모자람이 실리고, 확정하지 못한 건의 것은 안 실림")]
    public async Task Confirm_ReturnsWarehouseShortages()
    {
        var calls = new List<string>();
        var sales = new Mock<ISalesService>();
        sales.Setup(x => x.GetWarehouseShortagesAsync(It.IsAny<string>(), "T", It.IsAny<CancellationToken>()))
            .Callback((string id, string _, CancellationToken _) => calls.Add("읽기" + id))
            .ReturnsAsync((string id, string _, CancellationToken _) => id == "넉넉"
                ? new List<WarehouseShortageDto>()
                : new List<WarehouseShortageDto> { new() { ItemName = id, WarehouseName = "본사 창고", ShortQty = 3m, OtherQty = 7m } });
        sales.Setup(x => x.ConfirmDeliveryAsync(It.IsAny<string>(), It.IsAny<ConfirmDeliveryRequest>(), It.IsAny<CancellationToken>()))
            .Returns((string id, ConfirmDeliveryRequest _, CancellationToken _) =>
            {
                calls.Add("확정" + id);
                return id == "실패" ? Task.FromException(new InvalidOperationException("마감")) : Task.CompletedTask;
            });
        const string expected = "본사 창고에 A 3개가 모자랍니다. 다른 창고에서 옮기세요.";

        Assert.Equal(new[] { expected }, WarningsOf(await Api(sales).ConfirmDelivery("A", new(), default)));
        Assert.Equal(new[] { "읽기A", "확정A" }, calls);
        Assert.Empty(WarningsOf(await Api(sales).ConfirmDelivery("넉넉", new(), default)));
        Assert.Equal(new[] { expected }, WarningsOf(await Api(sales).BulkConfirmDeliveries(new() { DeliveryIds = new() { "A", "넉넉", "실패" } }, default)));
    }

    [Fact(DisplayName = "결함 42 창고 모자람을 읽다가 오류가 나도 확정은 됨")]
    public async Task Confirm_ShortageReadFails_StillConfirms()
    {
        var sales = new Mock<ISalesService>();
        sales.Setup(x => x.GetWarehouseShortagesAsync("A", "T", It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("x"));
        Assert.Empty(WarningsOf(await Api(sales).ConfirmDelivery("A", new(), default)));
        sales.Verify(x => x.ConfirmDeliveryAsync("A", It.IsAny<ConfirmDeliveryRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact(DisplayName = "결함 42 다른 창고에도 없으면 옮기라는 말을 안 함 · 화면 글은 확정했다는 말로 시작")]
    public void ShortageText()
    {
        Assert.Equal("본사 창고에 A 1.5개가 모자랍니다.", new WarehouseShortageDto { ItemName = "A", WarehouseName = "본사 창고", ShortQty = 1.5m }.Message);
        Assert.Equal("확정했습니다. 가 / 나", WarehouseShortageText.Build(new[] { "가", "나" }));
        Assert.EndsWith("외 1건", WarehouseShortageText.Build(new[] { "1", "2", "3", "4", "5", "6" }));
    }

    [Fact(DisplayName = "결함 42 화면 서비스 — 확정 응답의 알림 글을 돌려주고, 본문이 비어도 확정된 것으로 봄")]
    public async Task ConfirmAsync_ReturnsWarnings()
    {
        async Task<List<string>> Run(string body) => await new DeliveryService(
            new HttpClient(new Reply(body)) { BaseAddress = new Uri("http://localhost/") }, NullLogger<DeliveryService>.Instance)
            .ConfirmAsync(new DeliveryDraftModel { Id = "A" });
        Assert.Equal(new[] { "가" }, await Run("""{"id":"A","warnings":["가"]}"""));
        Assert.Empty(await Run("""{"id":"A"}"""));
        Assert.Empty(await Run(""));
    }

    private sealed class Reply(string body, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Seen { get; } = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Seen.Add(request);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
