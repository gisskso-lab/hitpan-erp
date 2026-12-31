using Dapper;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>판매 확정 뒤 만드는 자동발주도 안전재고 알림을 「발주함」으로 바꾼다 — 상품 화면에서 발주할 때와 같은 규칙.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    private static Task AlertAsync(World w, string tenant, string item, string status = "pending") => w.Db.ExecuteAsync("""
        INSERT INTO stock_alerts (alert_id, tenant_id, item_id, alert_type, current_qty, safety_qty, shortage_qty, status)
        VALUES (UUID(), @Tenant, @Item, 'safety_stock', 0, 50, 50, @Status)
        """, new { Tenant = tenant, Item = item, Status = status });

    private static Task<string?> AlertStatusAsync(World w, string tenant, string item) => w.Db.ExecuteScalarAsync<string?>(
        "SELECT GROUP_CONCAT(status) FROM stock_alerts WHERE tenant_id = @Tenant AND item_id = @Item", new { Tenant = tenant, Item = item });

    private static AutoOrderCandidateDto Want(string item, string? partner) => new() { ItemId = item, PartnerId = partner, SuggestedOrderQty = 60m, UnitPrice = 100m };

    [Fact(DisplayName = "판매 자동발주 🔴 발주한 상품의 부족 알림만 「발주함」이 되고, 매입을 확정하면 「매입까지 끝남」이 뜬다 · 발주 안 한 상품 · 무시한 알림 · 다른 회사 알림은 그대로")]
    public async Task SalesAutoOrder_AlertFollows()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesAutoOrder_AlertFollows));
        if (w is null) return;
        var foreign = Guid.NewGuid().ToString();
        var (bought, ignored, noSupplier, other) = (await w.ItemAsync(), await w.ItemAsync(), await w.ItemAsync(), await w.ItemAsync());
        await w.Db.ExecuteAsync("UPDATE items SET safety_stock = 50, auto_order_enabled = 1 WHERE item_id = @bought", new { bought });
        foreach (var (tenant, item, status) in new[] { (w.T, bought, "pending"), (w.T, ignored, "dismissed"), (w.T, noSupplier, "pending"), (w.T, other, "pending"), (foreign, bought, "pending") })
            await AlertAsync(w, tenant, item, status);
        try
        {
            var made = Assert.Single(await w.Sales.CreateAutoOrdersAsync(new[] { Want(bought, w.Partner), Want(ignored, w.Partner), Want(noSupplier, null) }, w.T), r => r.PoId is not null);
            Assert.True(made.Success, made.Reason);

            Assert.Equal("ordered", await AlertStatusAsync(w, w.T, bought));
            Assert.Equal("dismissed", await AlertStatusAsync(w, w.T, ignored));
            Assert.Equal("pending", await AlertStatusAsync(w, w.T, noSupplier));
            Assert.Equal("pending", await AlertStatusAsync(w, w.T, other));
            Assert.Equal("pending", await AlertStatusAsync(w, foreign, bought));

            var (receipt, _) = await w.Purchase.ConvertOrderToReceiptAsync(made.PoId!, w.T);
            await w.Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());
            Assert.Equal("received", await AlertStatusAsync(w, w.T, bought));
            var shown = await new BomService(w.Db, Mock.Of<IEventPublisher>(), Mock.Of<IAuditService>()).GetAlertsAsync(w.T);
            Assert.Equal("received", Assert.Single(shown, a => a.ItemId == bought).Status);
        }
        finally { await w.Db.ExecuteAsync("DELETE FROM stock_alerts WHERE tenant_id = @foreign", new { foreign }); }
    }

    [Fact(DisplayName = "판매 자동발주 🔴 발주를 취소하면 다시 부족으로 알린다")]
    public async Task SalesAutoOrder_Cancelled_ShortAgain()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesAutoOrder_Cancelled_ShortAgain));
        if (w is null) return;
        var bom = new BomService(w.Db, Mock.Of<IEventPublisher>(), Mock.Of<IAuditService>());
        async Task<string> ShownAsync() => string.Join(",", (await bom.GetAlertsAsync(w.T)).Select(a => a.Status));
        var item = await w.ItemAsync();
        await w.Db.ExecuteAsync("UPDATE items SET safety_stock = 50, auto_order_enabled = 1 WHERE item_id = @item", new { item });
        Assert.Equal("pending", await ShownAsync());

        var made = Assert.Single(await w.Sales.CreateAutoOrdersAsync(new[] { Want(item, w.Partner) }, w.T));
        Assert.Equal("ordered", await ShownAsync());

        await w.Db.ExecuteAsync("UPDATE purchase_orders SET status = 'cancelled' WHERE po_id = @PoId", new { made.PoId });
        Assert.Equal("pending", await ShownAsync());
    }

    [Fact(DisplayName = "판매 자동발주 🔴 알림을 바꾸지 못하면 발주도 남지 않는다 — 발주만 남거나 알림만 바뀌는 일이 없다. 막힌 것이 풀리면 다시 된다")]
    public async Task SalesAutoOrder_AlertBlocked_NothingLeft()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesAutoOrder_AlertBlocked_NothingLeft));
        if (w is null) return;
        var item = await w.ItemAsync();
        await AlertAsync(w, w.T, item);
        await w.Db.ExecuteAsync("SET SESSION innodb_lock_wait_timeout = 1");
        await using (var other = new MySqlConnection(_fx.DbConnString()))
        {
            await other.OpenAsync();
            await using var hold = await other.BeginTransactionAsync();
            await other.ExecuteAsync("SELECT alert_id FROM stock_alerts WHERE tenant_id = @T AND item_id = @item FOR UPDATE", new { w.T, item }, hold);
            var blocked = Assert.Single(await w.Sales.CreateAutoOrdersAsync(new[] { Want(item, w.Partner) }, w.T));
            Assert.False(blocked.Success);
            await hold.RollbackAsync();
        }
        Assert.Equal(0, await w.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM purchase_orders WHERE tenant_id = @T", new { w.T }));
        Assert.Equal("pending", await AlertStatusAsync(w, w.T, item));

        Assert.True(Assert.Single(await w.Sales.CreateAutoOrdersAsync(new[] { Want(item, w.Partner) }, w.T)).Success);
        Assert.Equal("ordered", await AlertStatusAsync(w, w.T, item));
    }
}
