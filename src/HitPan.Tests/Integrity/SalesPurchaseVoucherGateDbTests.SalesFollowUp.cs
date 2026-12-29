using System;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using Xunit;

namespace HitPan.Tests.Integrity;

// 판매 전표 뒤처리 — 결함 40(지운 수주) · 42(창고 모자람 알림)
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Fact(DisplayName = "결함 40 지운 수주는 수주 목록에 안 나오고, 안 지운 수주는 그대로 나옴")]
    public async Task GetOrders_ExcludesDeleted()
    {
        await using var w = await World.OpenAsync(_fx, nameof(GetOrders_ExcludesDeleted));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (kept, _) = await w.DraftOrderAsync(item, 1m);
        var (gone, _) = await w.DraftOrderAsync(item, 2m);
        await w.Sales.DeleteSalesOrderAsync(gone, w.T);

        Assert.Equal(new[] { kept }, (await w.Sales.GetOrdersAsync(w.T)).Select(x => x.OrderId));
    }

    [Fact(DisplayName = "결함 42 두 창고 합은 넉넉하고 한 창고만 모자람 — 그 창고 · 품목 · 수량을 알리고, 확정은 됨")]
    public async Task WarehouseShortage_OneWarehouse_ReportedAndConfirmed()
    {
        await using var w = await World.OpenAsync(_fx, nameof(WarehouseShortage_OneWarehouse_ReportedAndConfirmed));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 2m);
        await w.StockAsync(item, w.Second, 10m);
        var (delivery, _) = await w.DeliveryAsync(null, null, item, 5m, w.Main);
        await w.Db.ExecuteAsync("INSERT INTO sales_delivery_items (delivery_item_id, delivery_id, tenant_id, item_id, warehouse_id, qty, unit_price, supply_amount, vat_amount) VALUES (UUID(), @D, @T, @Item, @Second, 4, 100, 400, 40)", new { D = delivery, w.T, Item = item, w.Second });

        var one = Assert.Single(await w.Sales.GetWarehouseShortagesAsync(delivery, w.T));
        Assert.Equal(("본사 창고", 3m, 10m), (one.WarehouseName, one.ShortQty, one.OtherQty));
        Assert.EndsWith("3개가 모자랍니다. 다른 창고에서 옮기세요.", one.Message);

        await w.ConfirmDeliveryAsync(delivery);
        Assert.Equal((-3m, 6m), (await w.StockOfAsync(item, w.Main), await w.StockOfAsync(item, w.Second)));
    }

    [Fact(DisplayName = "결함 42 창고마다 넉넉하면(딱 맞아도) 알림이 없음 · 같은 창고 두 줄은 더해서 봄")]
    public async Task WarehouseShortage_Enough_Empty()
    {
        await using var w = await World.OpenAsync(_fx, nameof(WarehouseShortage_Enough_Empty));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 5m);
        var (delivery, _) = await w.DeliveryAsync(null, null, item, 5m, w.Main);
        Assert.Empty(await w.Sales.GetWarehouseShortagesAsync(delivery, w.T));

        await w.Db.ExecuteAsync("UPDATE item_stock SET current_qty = 9 WHERE tenant_id = @T", new { w.T });
        await w.Db.ExecuteAsync("INSERT INTO sales_delivery_items (delivery_item_id, delivery_id, tenant_id, item_id, warehouse_id, qty, unit_price, supply_amount, vat_amount) VALUES (UUID(), @D, @T, @Item, @Main, 5, 100, 500, 50)", new { D = delivery, w.T, Item = item, w.Main });
        Assert.Equal(1m, Assert.Single(await w.Sales.GetWarehouseShortagesAsync(delivery, w.T)).ShortQty);
    }
}
