using System;
using System.Threading.Tasks;
using HitPan.Application.Common;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.DTOs.Sales;
using Xunit;

namespace HitPan.Tests.Integrity;

// 결함 60 — 거래명세서 · 매입의 새로 저장 · 전환 · 지우기, 매입 → 반품 전환. 나머지 전표 함수는 그 함수의 시험 파일에 있다.
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Fact(DisplayName = "결함 60 마감된 달 — 거래명세서 · 매입 새로 저장과 매입 지우기는 거절되고 전표 수 그대로")]
    public async Task ClosedMonth_SaveAndDelete_Rejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ClosedMonth_SaveAndDelete_Rejected));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (receipt, _) = await w.ReceiptAsync(item, 10m, w.Main);
        await w.CloseMonthAsync($"{Day:yyyyMM}");
        var before = await w.VoucherCountAsync();

        foreach (var act in new Func<Task>[]
                 {
                     () => w.CreateDirectDeliveryAsync(item),
                     () => w.CreateReceiptAsync(item),
                     () => w.Purchase.DeletePurchaseReceiptAsync(receipt, w.T),
                 })
        {
            Assert.Contains("마감된 기간", (await Rejects(act)).Message);
        }

        Assert.Equal(before, await w.VoucherCountAsync());
        await w.ReopenMonthAsync();
        await w.Purchase.DeletePurchaseReceiptAsync(receipt, w.T);
        await w.CreateReceiptAsync(item);
        await w.CreateDirectDeliveryAsync(item);
    }

    [Fact(DisplayName = "결함 60 이번 달이 마감됐으면 전환 셋(수주 → 명세서 · 발주 → 매입 · 매입 → 반품)은 거절되고 전표 수 그대로 — 다시 열면 됨")]
    public async Task ClosedMonth_Convert_Rejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ClosedMonth_Convert_Rejected));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var ((order, _), (po, _)) = (await w.OrderAsync(item, 10m), await w.PurchaseOrderAsync(item, 10m));
        var receipt = await w.ConfirmedReceiptAsync(item, 10m, w.Main);
        await w.CloseMonthAsync($"{BusinessDate.Today:yyyyMM}");
        var before = await w.VoucherCountAsync();
        var acts = new Func<Task>[]
        {
            () => w.Sales.ConvertOrderToDeliveryAsync(order, w.T),
            () => w.Purchase.ConvertOrderToReceiptAsync(po, w.T),
            () => w.Purchase.ConvertReceiptToReturnAsync(receipt, w.T),
        };

        foreach (var act in acts) Assert.Contains("마감된 기간", (await Rejects(act)).Message);
        Assert.Equal(before, await w.VoucherCountAsync());

        await w.ReopenMonthAsync();
        foreach (var act in acts) await act();
    }

    [Fact(DisplayName = "결함 60 수주 · 발주는 월마감 금액에 안 들어가므로 마감된 달에도 저장 · 고쳐 저장 · 지우기가 됨")]
    public async Task ClosedMonth_OrderFunctions_Allowed()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ClosedMonth_OrderFunctions_Allowed));
        if (w is null) return;
        var item = await w.ItemAsync();
        await w.CloseMonthAsync($"{Day:yyyyMM}");

        await w.Sales.CreateOrderAsync(new CreateSalesOrderRequest
        {
            PartnerId = w.Partner, OrderDate = Day,
            Items = { new CreateSalesOrderItemRequest { ItemId = item, OrderedQty = 1m, UnitPrice = 100m, SupplyAmount = 100m, VatAmount = 10m } },
        });
        var (order, _) = await w.DraftOrderAsync(item, 1m);
        await w.Sales.UpdateOrderAsync(order, w.OrderBody(item, 2m), w.T);
        await w.Sales.DeleteSalesOrderAsync(order, w.T);

        await w.Purchase.CreateOrderAsync(new CreatePurchaseOrderRequest
        {
            PartnerId = w.Partner, PoDate = Day,
            Items = { new CreatePurchaseOrderItemRequest { ItemId = item, OrderedQty = 1m, UnitPrice = 100m, SupplyAmount = 100m, VatAmount = 10m } },
        });
        var (po, line) = await w.PurchaseOrderAsync(item, 1m);
        await w.Purchase.UpdatePurchaseOrderAsync(po, w.OrderBody((line, item, 2m)), w.T);
        await w.Purchase.DeletePurchaseOrderAsync(po, w.T);
    }

    private sealed partial class World
    {
        public Task<string?> VoucherCountAsync() => Dapper.SqlMapper.ExecuteScalarAsync<string?>(Db, """
            SELECT CONCAT_WS('|', (SELECT COUNT(*) FROM sales_orders WHERE tenant_id = @T), (SELECT COUNT(*) FROM sales_deliveries WHERE tenant_id = @T),
                (SELECT COUNT(*) FROM purchase_receipts WHERE tenant_id = @T), (SELECT COUNT(*) FROM purchase_returns WHERE tenant_id = @T))
            """, new { T });

        public Task ReopenMonthAsync() => Dapper.SqlMapper.ExecuteAsync(Db, "UPDATE monthly_closing SET status = 'open' WHERE tenant_id = @T", new { T });
    }
}
