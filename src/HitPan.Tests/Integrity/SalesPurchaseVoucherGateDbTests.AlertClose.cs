using Dapper;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Contracts;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>결함 96 — 매입을 확정할 때 안전재고 알림을 닫는 말. 「발주 → 매입이 끝났다」는 자동발주한 것에만 뜬다.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Fact(DisplayName = "결함 96 🔴 매입 확정 — 직접 산 상품의 부족 알림은 그냥 닫히고, 자동발주한 알림만 「매입까지 끝남」이 된다 · 다른 상품 · 다른 회사 알림은 그대로")]
    public async Task ReceiptConfirm_ClosesAlerts()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ReceiptConfirm_ClosesAlerts));
        if (w is null) return;
        var (direct, ordered, other) = (await w.ItemAsync(), await w.ItemAsync(), await w.ItemAsync());
        foreach (var (tenant, item, status) in new[] { (w.T, direct, "pending"), (w.T, ordered, "ordered"), (w.T, other, "pending"), ("남의-회사", direct, "pending") })
            await w.Db.ExecuteAsync("""
                INSERT INTO stock_alerts (alert_id, tenant_id, item_id, alert_type, current_qty, safety_qty, shortage_qty, status)
                VALUES (UUID(), @Tenant, @Item, 'safety_stock', 0, 50, 50, @Status)
                """, new { Tenant = tenant, Item = item, Status = status });

        foreach (var item in new[] { direct, ordered })
            await w.Purchase.ConfirmReceiptAsync((await w.ReceiptAsync(item, 5m, w.Main)).ReceiptId, new ConfirmReceiptRequest());

        Task<string?> StatusAsync(string tenant, string item) => w.Db.ExecuteScalarAsync<string?>(
            "SELECT GROUP_CONCAT(status) FROM stock_alerts WHERE tenant_id = @Tenant AND item_id = @Item", new { Tenant = tenant, Item = item });
        Assert.Equal("dismissed", await StatusAsync(w.T, direct));
        Assert.Equal("received", await StatusAsync(w.T, ordered));
        Assert.Equal("pending", await StatusAsync(w.T, other));
        Assert.Equal("pending", await StatusAsync("남의-회사", direct));
        await w.Db.ExecuteAsync("DELETE FROM stock_alerts WHERE tenant_id = '남의-회사'");
    }

    [Fact(DisplayName = "결함 96 🔴 직접 산 뒤에도 아직 모자라면 다음 조회 때 새 부족 알림이 뜨고 「매입까지 끝남」은 안 보인다 · 넉넉해졌으면 아무것도 안 뜬다")]
    public async Task DirectPurchase_StillShort_AlertsAgain()
    {
        await using var w = await World.OpenAsync(_fx, nameof(DirectPurchase_StillShort_AlertsAgain));
        if (w is null) return;
        var bom = new BomService(w.Db, Mock.Of<IEventPublisher>(), Mock.Of<IAuditService>());
        async Task<string> ShownAsync() => string.Join(",", (await bom.GetAlertsAsync(w.T)).Select(a => $"{a.Status}:{a.ShortageQty:0}"));

        var item = await w.ItemAsync();
        await w.Db.ExecuteAsync("UPDATE items SET safety_stock = 50, auto_order_enabled = 1 WHERE item_id = @Item", new { Item = item });
        Assert.Equal("pending:50", await ShownAsync());

        await w.Purchase.ConfirmReceiptAsync((await w.ReceiptAsync(item, 5m, w.Main)).ReceiptId, new ConfirmReceiptRequest());
        Assert.Equal("pending:45", await ShownAsync());

        await w.Purchase.ConfirmReceiptAsync((await w.ReceiptAsync(item, 100m, w.Main)).ReceiptId, new ConfirmReceiptRequest());
        Assert.Equal("", await ShownAsync());
    }
}
