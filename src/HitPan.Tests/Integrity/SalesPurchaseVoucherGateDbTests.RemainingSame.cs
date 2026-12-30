using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Purchase;
using Xunit;

namespace HitPan.Tests.Integrity;

// 남은 수량을 보여 주는 자리(미입고 · 납기별 · 발주예상량 · 발주 상태, 미출고 · 수주 납기별 · 수주 상태)와 전환이 내는 수량이 모두 같은지.
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Theory(DisplayName = "발주 10 — 안 이어진 줄이 있든 없든 미입고 · 납기별 · 발주예상량 · 발주 상태가 전환이 내는 남은 수량과 같음")]
    [InlineData(7, 0, 3, "partial")]
    [InlineData(5, 2, 3, "partial")]
    [InlineData(10, 0, 0, "received")]
    [InlineData(6, 4, 0, "received")]
    public async Task PurchaseRemaining_SameEverywhere(int linked, int unlinked, int left, string status)
    {
        await using var w = await World.OpenAsync(_fx, nameof(PurchaseRemaining_SameEverywhere));
        if (w is null) return;
        var item = await w.SafeItemAsync("상품가", 1_000m, 0m);
        var (po, _) = await w.PurchaseOrderAsync(item, 10m);
        if (unlinked == 0) await w.ConvertAndConfirmAsync(po, item, linked);
        else await w.ConvertAddLineConfirmAsync(po, (item, linked), (item, unlinked));

        var back = await w.Report.GetPurchaseOrderReportAsync("backorder", w.T, Nov1, Nov30);
        var due = await w.Report.GetPurchaseOrderReportAsync("delivery", w.T, Nov1, Nov30);
        var forecast = Assert.Single(await w.Report.GetPurchaseOrderReportAsync("forecast", w.T, Nov1, Nov30));
        Assert.Equal((left, left, left, status),
            (back.Sum(r => r.Qty), due.Sum(r => r.Qty), forecast.TotalAmount, await w.PurchaseOrderStatusAsync(po)));
        // 미입고 화면의 받은 수량 · 미입고 금액도 같은 셈
        Assert.Equal(left == 0 ? (0m, 0m) : (10m - left, left * 100m), (back.Sum(r => r.TotalAmount), back.Sum(r => r.SupplyAmount)));
        await w.ReceiveRestAsync(po, left);
    }

    [Theory(DisplayName = "수주 10 — 안 이어진 줄이 있든 없든 미출고 · 납기별 · 수주 상태가 전환이 내는 남은 수량과 같고, 매출취소하면 처음으로")]
    [InlineData(7, 0, 3, "partial")]
    [InlineData(5, 2, 3, "partial")]
    [InlineData(10, 0, 0, "closed")]
    [InlineData(6, 4, 0, "closed")]
    public async Task SalesRemaining_SameEverywhere(int linked, int unlinked, int left, string status)
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesRemaining_SameEverywhere));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (order, orderLine) = await w.OrderAsync(item, 10m);
        string delivery;
        if (unlinked == 0)
        {
            (delivery, _) = await w.DeliveryAsync(order, orderLine, item, linked, w.Main);
            await w.ConfirmDeliveryAsync(delivery);
        }
        else delivery = await w.DeliverAddLineConfirmAsync(order, (item, linked), (item, unlinked));

        async Task<(decimal, decimal, string?)> SeenAsync() => (
            (await w.Report.GetSalesOrderReportAsync("backorder", w.T, Nov1, Nov30)).Sum(r => r.Qty),
            (await w.Report.GetSalesOrderReportAsync("delivery", w.T, Nov1, Nov30)).Sum(r => r.Qty),
            await w.OrderStatusAsync(order));

        Assert.Equal((left, left, status), await SeenAsync());
        await w.Sales.CancelConfirmedDeliveryAsync(delivery, w.T, "u");
        Assert.Equal((10m, 10m, "confirmed"), await SeenAsync());

        await w.DeliverRestAsync(order, 10m);
        Assert.Equal((0m, 0m, "closed"), await SeenAsync());
    }

    [Fact(DisplayName = "같은 품목 두 줄(6 · 4)에 안 이어진 3 — 발주 미입고는 줄마다 세지 않고 모두 합쳐 1, 전환도 1")]
    public async Task PurchaseRemaining_TwoLines_Same()
    {
        await using var w = await World.OpenAsync(_fx, nameof(PurchaseRemaining_TwoLines_Same));
        if (w is null) return;
        var item = await w.SafeItemAsync("상품가", 1_000m, 0m);
        var (po, _) = await w.PurchaseOrderAsync(item, 6m);
        await w.AddOrderLineAsync(po, item, 4m);
        var (receipt, _) = await w.Purchase.ConvertOrderToReceiptAsync(po, w.T);
        var six = await w.Db.ExecuteScalarAsync<string>("SELECT receipt_item_id FROM purchase_receipt_items WHERE receipt_id = @Id AND qty = 6", new { Id = receipt });
        await w.Purchase.UpdatePurchaseReceiptAsync(receipt, w.ReceiptBody((six, item, 6m, w.Main), (null, item, 3m, w.Main)), w.T);
        await w.Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());

        var back = Assert.Single(await w.Report.GetPurchaseOrderReportAsync("backorder", w.T, Nov1, Nov30));
        Assert.Equal((1m, 4m, 3m), (back.Qty, back.VatAmount, back.TotalAmount));   // 남은 줄 하나(4개 가운데 3개 받음)
        Assert.Equal("partial", await w.PurchaseOrderStatusAsync(po));
        await w.ReceiveRestAsync(po, 1m);
        Assert.Equal("received", await w.PurchaseOrderStatusAsync(po));
    }
}
