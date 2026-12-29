using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Sales;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261229 — 임시저장 수주서 고쳐 저장이 그 수주의 명세서 확정과 겹치거나 이어질 때 나간 수량이 0으로 돌아가지 않는가.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Theory(DisplayName = "임시저장 수주서 고쳐 저장과 명세서 4 확정이 겹침 — 어느 쪽이 먼저든 나간 수량 4 · 일부 출고, 확정이 먼저면 고치기는 거절되고 줄 그대로")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateOrderAndConfirm_Overlap_KeepsDeliveredQty(bool confirmFirst)
    {
        await using var w = await World.OpenAsync(_fx, nameof(UpdateOrderAndConfirm_Overlap_KeepsDeliveredQty));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (order, orderLine) = await w.DraftOrderAsync(item, 10m);
        var (delivery, _) = await w.DeliveryAsync(order, orderLine, item, 4m, w.Main);
        var update = await w.WithSalesAsync(s => s.UpdateOrderAsync(order, w.OrderBody(item, 8m), w.T));
        var confirm = await w.ConfirmLaterAsync(purchase: false, delivery);

        // 확정이 먼저면 창고 재고에서, 고치기가 먼저면 수주 줄에서 멈춰 세운다. 둘 다 수주 머리를 이미 쥔 뒤다.
        var hold = confirmFirst
            ? w.HoldStock(item)
            : ("SELECT order_item_id FROM sales_order_items WHERE order_item_id = @Line FOR UPDATE", (object)new { Line = orderLine });
        var (first, second) = await w.OverlapAsync(hold, confirmFirst ? confirm : update, confirmFirst ? update : confirm);

        Assert.Null(first);
        if (confirmFirst) Assert.Contains(Taken, second?.Message ?? "(고쳐짐)");
        else Assert.Null(second);
        Assert.Equal((4m, "partial"), await w.OrderLineAsync(orderLine));
        Assert.Equal("partial", await w.OrderStatusAsync(order));
        Assert.Equal((1L, confirmFirst ? 10m : 8m), await w.Db.QuerySingleAsync<(long, decimal)>(
            "SELECT COUNT(*), SUM(ordered_qty) FROM sales_order_items WHERE order_id = @Id", new { Id = order }));
        Assert.Equal(96m, await w.StockOfAsync(item, w.Main));
    }

    private sealed partial class World
    {
        public async Task<(string OrderId, string LineId)> DraftOrderAsync(string item, decimal qty)
        {
            var made = await OrderAsync(item, qty);
            await Db.ExecuteAsync("UPDATE sales_orders SET status = 'draft' WHERE order_id = @Id", new { Id = made.OrderId });
            return made;
        }

        public UpdateSalesOrderRequest OrderBody(string item, decimal qty) => new()
        {
            PartnerId = Partner, OrderDate = Day,
            Items = new List<UpdateSalesOrderItemRequest>
            {
                new() { ItemId = item, OrderedQty = qty, UnitPrice = 100m, SupplyAmount = qty * 100m, VatAmount = qty * 10m },
            },
        };
    }
}
