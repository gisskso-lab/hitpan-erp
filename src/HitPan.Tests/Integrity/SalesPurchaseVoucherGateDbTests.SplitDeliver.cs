using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Sales;
using Xunit;

namespace HitPan.Tests.Integrity;

// 수주 한 장을 나눠 내보내기 — SplitReceive(발주 → 매입)와 짝. 이미 나간 것이 다시 전환할 때 또 나오지 않는지를 진짜 재고로 잰다.
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Theory(DisplayName = "수주 10을 전환해 줄 하나를 고치고 같은 품목 줄을 새로 더해 확정 — 더한 줄도 나간 것으로 셈해 남은 만큼만 다시 전환")]
    [InlineData(6, 4, 0)]
    [InlineData(5, 2, 3)]
    [InlineData(10, 3, 0)]
    public async Task ConvertSalesOrder_AddedSameItemLine_CountsAsDelivered(int kept, int added, int left)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertSalesOrder_AddedSameItemLine_CountsAsDelivered));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (order, _) = await w.OrderAsync(item, 10m);
        await w.DeliverAddLineConfirmAsync(order, (item, kept), (item, added));
        Assert.Equal(100m - kept - added, await w.StockOfAsync(item, w.Main));

        await w.DeliverRestAsync(order, left);
        Assert.Equal(100m - Math.Max(10m, kept + added), await w.StockOfAsync(item, w.Main));
        Assert.Equal(100m - Math.Max(10m, kept + added), await w.LedgerQtyAsync(item));
    }

    [Theory(DisplayName = "같은 품목이 두 줄인 수주(6 · 4)도 같음 — 안 이어진 줄은 덜 나간 수주 줄부터 채움")]
    [InlineData(4, 0)]
    [InlineData(3, 1)]
    public async Task ConvertSalesOrder_AddedLine_TwoOrderLinesOfSameItem(int added, int left)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertSalesOrder_AddedLine_TwoOrderLinesOfSameItem));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (order, _) = await w.OrderAsync(item, 6m);
        await w.AddSalesOrderLineAsync(order, item, 4m);

        var (delivery, _) = await w.Sales.ConvertOrderToDeliveryAsync(order, w.T);
        var six = await w.Db.ExecuteScalarAsync<string>("SELECT delivery_item_id FROM sales_delivery_items WHERE delivery_id = @Id AND qty = 6", new { Id = delivery });
        await w.Sales.UpdateDeliveryAsync(delivery, w.UpdateBody((six, item, 6m, w.Main), (null, item, added, w.Main)), w.T, "u");
        await w.ConfirmDeliveryAsync(delivery);

        await w.DeliverRestAsync(order, left);
        Assert.Equal(90m, await w.StockOfAsync(item, w.Main));
    }

    [Fact(DisplayName = "더한 줄이 수주에 없는 다른 품목이면 — 수주의 남은 수량은 그대로")]
    public async Task ConvertSalesOrder_AddedOtherItem_NoEffect()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertSalesOrder_AddedOtherItem_NoEffect));
        if (w is null) return;
        var (item, other) = (await w.ItemAsync(stock: 100m), await w.ItemAsync(stock: 100m));
        var (order, _) = await w.OrderAsync(item, 10m);
        await w.DeliverAddLineConfirmAsync(order, (item, 6m), (other, 4m));
        await w.DeliverRestAsync(order, 4m);
        Assert.Equal(90m, await w.StockOfAsync(item, w.Main));
    }

    [Fact(DisplayName = "더한 줄까지 다 나간 명세서를 매출취소 — 수주 10을 처음처럼 다시 전환(결함 31을 지킴)")]
    public async Task ConvertSalesOrder_AfterCancel_FullAgain()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertSalesOrder_AfterCancel_FullAgain));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (order, orderLine) = await w.OrderAsync(item, 10m);
        var delivery = await w.DeliverAddLineConfirmAsync(order, (item, 6m), (item, 4m));
        await w.Sales.CancelConfirmedDeliveryAsync(delivery, w.T, "u");
        Assert.Equal((0m, "pending"), await w.OrderLineAsync(orderLine));

        await w.DeliverRestAsync(order, 10m);
        Assert.Equal(90m, await w.StockOfAsync(item, w.Main));
    }

    [Fact(DisplayName = "6을 내고 2를 판매반품한 수주 10 — 남은 수량은 그대로 4, 재고는 100 − 6 + 2 − 4 = 92")]
    public async Task ConvertSalesOrder_AfterReturn_RemainingUnchanged()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertSalesOrder_AfterReturn_RemainingUnchanged));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (order, _) = await w.OrderAsync(item, 10m);
        var (delivery, _) = await w.Sales.ConvertOrderToDeliveryAsync(order, w.T);
        var line = (await w.DeliveryLineAsync(delivery)).LineId;
        await w.Sales.UpdateDeliveryAsync(delivery, w.UpdateBody((line, item, 6m, w.Main)), w.T, "u");
        await w.ConfirmDeliveryAsync(delivery);
        var back = await w.CreateSalesReturnAsync(delivery, (item, line, 2m, false));
        await w.Sales.ConfirmSalesReturnAsync(back, w.T, null);

        await w.DeliverRestAsync(order, 4m);
        Assert.Equal(92m, await w.StockOfAsync(item, w.Main));
    }

    [Theory(DisplayName = "다시 전환한 명세서를 고칠 때도 같은 남은 수량으로 막음 — 「넘게 내보내기」를 켜면 안 막음")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateDelivery_AfterAddedLine_SameRemaining(bool overAllow)
    {
        await using var w = await World.OpenAsync(_fx, nameof(UpdateDelivery_AfterAddedLine_SameRemaining));
        if (w is null) return;
        if (overAllow) await w.AllowOverDeliveryAsync();
        var item = await w.ItemAsync(stock: 100m);
        var (order, _) = await w.OrderAsync(item, 10m);
        await w.DeliverAddLineConfirmAsync(order, (item, 5m), (item, 2m));

        var (second, _) = await w.Sales.ConvertOrderToDeliveryAsync(order, w.T);
        var line = await w.DeliveryLineAsync(second);
        var ex = await Record.ExceptionAsync(() => w.Sales.UpdateDeliveryAsync(second, w.UpdateBody((line.LineId, item, 4m, w.Main)), w.T, "u"));
        if (overAllow) Assert.Null(ex);
        else Assert.Contains("남은 수량이 3개", Assert.IsType<InvalidOperationException>(ex).Message);
        Assert.Equal(overAllow ? 4m : 3m, (await w.DeliveryLineAsync(second)).Qty);
    }

    [Fact(DisplayName = "수주 번호로 새 명세서를 저장하는 길도 같은 남은 수량을 씀 — 안 이어진 6이 나간 수주 10에 5는 거절, 4는 됨")]
    public async Task CreateDelivery_ForOrder_CountsUnlinked()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CreateDelivery_ForOrder_CountsUnlinked));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (order, _) = await w.OrderAsync(item, 10m);
        var (six, _) = await w.DeliveryAsync(order, null, item, 6m, w.Main);
        await w.ConfirmDeliveryAsync(six);

        var ex = await Rejects(() => w.Sales.CreateDeliveryAsync(w.ForOrderBody(order, item, 5m)));
        Assert.Contains("기출고 6 · 잔량 4", ex.Message);
        await w.Sales.CreateDeliveryAsync(w.ForOrderBody(order, item, 4m));
        Assert.Equal(2, await w.DeliveryCountAsync(order));
    }

    [Fact(DisplayName = "두 사람이 같은 수주를 동시에 전환 — 명세서는 한 장, 늦은 쪽은 그 번호를 대며 거절")]
    public async Task ConvertSalesOrder_Twice_Overlap_OnlyOne()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertSalesOrder_Twice_Overlap_OnlyOne));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (order, _) = await w.OrderAsync(item, 10m);
        Task<Func<Task>> Convert() => w.WithSalesAsync(s => s.ConvertOrderToDeliveryAsync(order, w.T));

        // 거래처 줄을 쥐면 먼저 온 전환이 명세서 머리를 넣다가 멈춘다. 검사는 이미 지난 뒤다.
        var (first, second) = await w.OverlapAsync(w.HoldPartner(), await Convert(), await Convert());

        Assert.Null(first);
        Assert.IsType<InvalidOperationException>(second);
        Assert.Contains("확정하지 않은 거래명세서(", second!.Message);
        Assert.Equal(1, await w.DeliveryCountAsync(order));
    }

    [Fact(DisplayName = "앞 명세서 6을 확정하는 사이에 전환 — 확정을 기다렸다가 남은 4로 만듦")]
    public async Task ConvertSalesOrder_DuringConfirm_UsesNewRemaining()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertSalesOrder_DuringConfirm_UsesNewRemaining));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (order, orderLine) = await w.OrderAsync(item, 10m);
        var (six, _) = await w.DeliveryAsync(order, orderLine, item, 6m, w.Main);

        var made = "";
        var (first, second) = await w.OverlapAsync(w.HoldStock(item), await w.ConfirmLaterAsync(purchase: false, six),
            await w.WithSalesAsync(async s => made = (await s.ConvertOrderToDeliveryAsync(order, w.T)).DeliveryId));

        Assert.Null(first);
        Assert.Null(second);
        Assert.Equal(4m, (await w.DeliveryLineAsync(made)).Qty);
    }

    [Fact(DisplayName = "전환하는 사이에 그 수주를 지움 — 전환을 기다렸다가 거절하고 수주는 그대로")]
    public async Task DeleteSalesOrder_DuringConvert_Rejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(DeleteSalesOrder_DuringConvert_Rejected));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (order, _) = await w.OrderAsync(item, 10m);

        var (first, second) = await w.OverlapAsync(w.HoldPartner(),
            await w.WithSalesAsync(s => s.ConvertOrderToDeliveryAsync(order, w.T)), await w.WithSalesAsync(s => s.DeleteSalesOrderAsync(order, w.T)));

        Assert.Null(first);
        Assert.Contains("삭제할 수 없습니다", Assert.IsType<InvalidOperationException>(second).Message);
        Assert.False(await w.Db.ExecuteScalarAsync<bool>("SELECT is_deleted FROM sales_orders WHERE order_id = @Id", new { Id = order }));
    }

    [Fact(DisplayName = "지운 수주는 전환도 고쳐 저장도 되지 않음")]
    public async Task ConvertSalesOrder_Deleted_Rejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertSalesOrder_Deleted_Rejected));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (order, _) = await w.DraftOrderAsync(item, 10m);
        await w.Sales.DeleteSalesOrderAsync(order, w.T);
        Assert.Contains("찾을 수 없습니다", (await Rejects(() => w.Sales.ConvertOrderToDeliveryAsync(order, w.T))).Message);
        Assert.Contains("찾을 수 없습니다", (await Rejects(() => w.Sales.UpdateOrderAsync(order, w.OrderBody(item, 3m), w.T))).Message);
        Assert.Equal(0, await w.DeliveryCountAsync(order));
    }

    [Theory(DisplayName = "수주 줄과 안 이어진 거래명세서만 있어도 — 수주를 못 지움. 명세서를 지우면(취소) 지워짐")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeleteSalesOrder_UnlinkedDelivery_Rejected(bool confirmed)
    {
        await using var w = await World.OpenAsync(_fx, nameof(DeleteSalesOrder_UnlinkedDelivery_Rejected));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (order, _) = await w.OrderAsync(item, 10m);
        var (delivery, _) = await w.DeliveryAsync(order, null, item, 10m, w.Main);
        if (confirmed) await w.ConfirmDeliveryAsync(delivery);

        Assert.Contains("삭제할 수 없습니다", (await Rejects(() => w.Sales.DeleteSalesOrderAsync(order, w.T))).Message);
        if (confirmed) await w.Sales.CancelConfirmedDeliveryAsync(delivery, w.T, "u");
        else await w.Sales.DeleteDeliveryAsync(delivery, w.T);
        await w.Sales.DeleteSalesOrderAsync(order, w.T);
    }

    private sealed partial class World
    {
        /// <summary>전환한 명세서의 줄을 고치고, 줄 번호 없는 새 줄을 하나 더해 확정한다.</summary>
        public async Task<string> DeliverAddLineConfirmAsync(string order, (string Item, decimal Qty) kept, (string Item, decimal Qty) added)
        {
            var (delivery, _) = await Sales.ConvertOrderToDeliveryAsync(order, T);
            var line = await DeliveryLineAsync(delivery);
            await Sales.UpdateDeliveryAsync(delivery, UpdateBody((line.LineId, kept.Item, kept.Qty, Main), (null, added.Item, added.Qty, Main)), T, "u");
            await ConfirmDeliveryAsync(delivery);
            return delivery;
        }

        /// <summary>다시 전환해 확정한다. 남은 수량이 0이면 거절되는지, 아니면 꼭 그만큼인지 본다.</summary>
        public async Task DeliverRestAsync(string order, decimal left)
        {
            if (left == 0m)
            {
                var ex = await Rejects(() => Sales.ConvertOrderToDeliveryAsync(order, T));
                Assert.Contains("이미 출고가 완료된 수주서입니다", ex.Message);
                return;
            }

            var (rest, _) = await Sales.ConvertOrderToDeliveryAsync(order, T);
            Assert.Equal(left, (await DeliveryLineAsync(rest)).Qty);
            await ConfirmDeliveryAsync(rest);
        }

        public Task<(string LineId, string? OrderItemId, decimal Qty)> DeliveryLineAsync(string delivery)
            => Db.QuerySingleAsync<(string, string?, decimal)>("SELECT delivery_item_id, order_item_id, qty FROM sales_delivery_items WHERE delivery_id = @D", new { D = delivery });

        public Task AddSalesOrderLineAsync(string order, string item, decimal qty) => Db.ExecuteAsync("""
            INSERT INTO sales_order_items (order_item_id, order_id, tenant_id, item_id, ordered_qty, delivered_qty, unit_price, supply_amount, vat_amount, item_status)
            VALUES (UUID(), @Order, @T, @Item, @Qty, 0, 100, @Qty * 100, @Qty * 10, 'pending')
            """, new { Order = order, T, Item = item, Qty = qty });

        public Task AllowOverDeliveryAsync() => Db.ExecuteAsync(
            "INSERT INTO workflow_settings (setting_id, tenant_id, setting_key, setting_value, value_type, is_active) VALUES (UUID(), @T, 'sales.over_delivery_allow', 'true', 'bool', 1)", new { T });

        public Task<int> DeliveryCountAsync(string order)
            => Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sales_deliveries WHERE tenant_id = @T AND order_id = @Id", new { T, Id = order });

        public (string Sql, object Arg) HoldPartner() => ("SELECT partner_id FROM partners WHERE partner_id = @Partner FOR UPDATE", new { Partner });

        /// <summary>수주 번호만 있고 줄은 안 이어진 새 명세서.</summary>
        public CreateDeliveryRequest ForOrderBody(string order, string item, decimal qty) => new()
        {
            OrderId = order, PartnerId = Partner, DeliveryDate = Day,
            Items = new List<CreateDeliveryItemRequest>
            {
                new() { ItemId = item, Qty = qty, UnitPrice = 100m, SupplyAmount = qty * 100m, VatAmount = qty * 10m, WarehouseId = Main },
            },
        };
    }
}
