using Dapper;
using HitPan.Application.DTOs.Bom;
using HitPan.Application.Events;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Infrastructure.Events;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 결함 94 — 안전재고 알림(만들 때 · 보일 때 · 발주할 때)과 첫 화면이 모두 상품 전체의 지금 수량을 본다. 출하 DDL 로 만든 빈 DB.
/// </summary>
/// <remarks>알림이 줄어드는 고침이라 「진짜 모자란 것이 사라지지 않는가」를 먼저 잰다(94-1).</remarks>
[Collection("DeviceAndKeyGate")]
public sealed class StockAlertNowQtyGateTests(LegacyBalanceMatchDbFixture fx) : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private bool Skip(string name) => !fx.Available && DbGateEnvironment.SkipOrFail("StockAlertNowQtyGate " + name);

    private static BomService Bom(StockStatusSeed s) => new(s.Db, Mock.Of<IEventPublisher>(), Mock.Of<IAuditService>());

    private static async Task<string> ItemAsync(StockStatusSeed s, string name, decimal safety, bool active = true, bool deleted = false, decimal orderQty = 0)
    {
        var id = await s.ItemAsync(name, safety, active: active, deleted: deleted);
        await s.Db.ExecuteAsync("""
            INSERT IGNORE INTO partners (partner_id, tenant_id, partner_code, partner_name, partner_type, is_active, created_at, updated_at)
            VALUES (@T, @T, 'P', '공급처', 'supplier', 1, NOW(6), NOW(6));
            UPDATE items SET auto_order_enabled = 1, auto_order_partner_id = @T, auto_order_qty = @orderQty, purchase_price = 100 WHERE item_id = @id
            """, new { id, orderQty, s.T });
        return id;
    }

    /// <summary>첫 화면은 회사마다 30초 동안 앞의 값을 다시 쓴다 — 시험에서는 비우고 읽는다.</summary>
    private static async Task<(int Count, List<string> Names)> FrontAsync(StockStatusSeed s)
    {
        var cache = typeof(FinanceService).GetField("_dashCache", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        ((System.Collections.IDictionary)cache).Remove(s.T);
        var dto = await new FinanceService(s.Db, Mock.Of<IAuditService>(), Mock.Of<INotificationService>()).GetDashboardAsync(s.T);
        return (dto.LowStockCount, dto.LowStockItems.Select(i => i.ItemName!).Order().ToList());
    }

    private static async Task<List<StockAlertDto>> PendingAsync(StockStatusSeed s) =>
        (await Bom(s).GetAlertsAsync(s.T)).Where(a => a.Status == "pending").ToList();

    private static Task InAsync(StockStatusSeed s, string item, string wh, decimal qty) =>
        s.MoveAsync(item, wh, qty, qty > 0 ? "purchase_receipt" : "sales_delivery", StockStatusSeed.Today);

    [Fact(DisplayName = "94-1 🔴 진짜 모자란 것은 안 사라진다 — 창고 하나 0인데 합도 모자람 · 재고 = 안전재고 · 재고 줄 없음 · 마이너스 → 알림과 첫 화면 모두 넷")]
    public async Task RealShortage_StaysVisible()
    {
        if (Skip("94-1")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var (a, b) = (await s.WarehouseAsync("본사"), await s.WarehouseAsync("둘째"));
        var split = await ItemAsync(s, "1나뉨", 5);
        await InAsync(s, split, a, 4); await InAsync(s, split, b, 1); await InAsync(s, split, b, -1);
        await InAsync(s, await ItemAsync(s, "2같음", 5), a, 5);
        await ItemAsync(s, "3줄없음", 40);
        await InAsync(s, await ItemAsync(s, "4마이너스", 1), a, -2);

        var names = new[] { "1나뉨", "2같음", "3줄없음", "4마이너스" };
        for (var i = 0; i < 2; i++)   // 두 번 읽어도 같다(닫는 문장이 진짜를 닫지 않는다)
        {
            var rows = (await PendingAsync(s)).OrderBy(r => r.ItemName).ToList();
            Assert.Equal(names, rows.Select(r => r.ItemName));
            Assert.Equal(new[] { (4m, 5m, 1m), (5m, 5m, 0m), (0m, 40m, 40m), (-2m, 1m, 3m) }, rows.Select(r => (r.CurrentQty, r.SafetyQty, r.ShortageQty)));
        }
        var front = await FrontAsync(s);
        Assert.Equal(4, front.Count);
        Assert.Equal(names, front.Names);
        Assert.Equal(4, await s.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM stock_alerts WHERE tenant_id = @T", new { s.T }));
    }

    [Fact(DisplayName = "94-2 두 창고 4 + 9 = 13이면 안전재고 5는 넉넉하다 — 알림 0 · 첫 화면 0, 두 창고 1 + 2면 상품 하나에 알림 한 줄 · 첫 화면 1")]
    public async Task CountsItems_NotWarehouses()
    {
        if (Skip("94-2")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var (a, b) = (await s.WarehouseAsync("본사"), await s.WarehouseAsync("둘째"));
        var enough = await ItemAsync(s, "넉넉", 5);
        await InAsync(s, enough, a, 4); await InAsync(s, enough, b, 9);
        Assert.Empty(await PendingAsync(s));
        Assert.Equal(0, (await FrontAsync(s)).Count);

        var few = await ItemAsync(s, "모자람", 5);
        await InAsync(s, few, a, 1); await InAsync(s, few, b, 2);
        Assert.Equal(3m, Assert.Single(await PendingAsync(s)).CurrentQty);
        Assert.Equal(1, (await FrontAsync(s)).Count);
    }

    [Fact(DisplayName = "94-3 4개에서 알림이 뜬 뒤 13개가 되면 닫히고(줄은 남음), 다시 모자라면 새로 뜬다")]
    public async Task Refilled_Closes_ThenReopens()
    {
        if (Skip("94-3")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var (a, b) = (await s.WarehouseAsync("본사"), await s.WarehouseAsync("둘째"));
        var item = await ItemAsync(s, "가", 5);
        await InAsync(s, item, a, 4);
        var alert = Assert.Single(await PendingAsync(s));
        await InAsync(s, item, b, 9);

        // 화면을 열어 둔 채 [발주] — 사지 않는다
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Bom(s).OrderAlertAsync(alert.AlertId, s.T));
        Assert.Equal("이제 재고가 충분합니다. 지금 13개, 안전재고 5개.", ex.Message);
        Assert.Equal(0, await s.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM purchase_orders WHERE tenant_id = @T", new { s.T }));

        Assert.Empty(await PendingAsync(s));
        Assert.Equal("dismissed", await s.Db.ExecuteScalarAsync<string>("SELECT status FROM stock_alerts WHERE tenant_id = @T", new { s.T }));
        await InAsync(s, item, b, -9);
        Assert.NotEqual(alert.AlertId, Assert.Single(await PendingAsync(s)).AlertId);
    }

    [Fact(DisplayName = "94-4 발주는 지금 모자란 만큼 산다 · 재고가 안전재고와 같아 살 양이 0이면 0개 발주서를 안 만들고 까닭을 말함")]
    public async Task Order_UsesNowQty()
    {
        if (Skip("94-4")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var a = await s.WarehouseAsync("본사");
        var item = await ItemAsync(s, "가", 10);
        await InAsync(s, item, a, 8);
        var alert = Assert.Single(await PendingAsync(s));   // 적힌 부족 = 2
        await InAsync(s, item, a, -5);                      // 지금 3개 → 부족 7
        await Bom(s).OrderAlertAsync(alert.AlertId, s.T);
        Assert.Equal(7m, await s.Db.ExecuteScalarAsync<decimal>("SELECT ordered_qty FROM purchase_order_items WHERE tenant_id = @T", new { s.T }));

        var same = await ItemAsync(s, "나", 10);
        await InAsync(s, same, a, 10);
        var sameAlert = Assert.Single(await PendingAsync(s));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Bom(s).OrderAlertAsync(sameAlert.AlertId, s.T));
        Assert.Contains("기본 발주수량", ex.Message);
        Assert.Equal(1, await s.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM purchase_orders WHERE tenant_id = @T", new { s.T }));
        await s.Db.ExecuteAsync("UPDATE items SET auto_order_qty = 20 WHERE item_id = @same", new { same });
        await Bom(s).OrderAlertAsync(sameAlert.AlertId, s.T);
        Assert.Equal(20m, await s.Db.ExecuteScalarAsync<decimal>("SELECT ordered_qty FROM purchase_order_items WHERE tenant_id = @T AND item_id = @same", new { s.T, same }));
    }

    [Fact(DisplayName = "94-5 겹친 대기 알림은 한 줄만 남고, 발주한 알림은 넉넉해져도 매입할 때까지 남으며, 중지 · 삭제한 상품은 빠진다(다시 쓰면 다시 뜬다)")]
    public async Task Duplicates_Ordered_Stopped()
    {
        if (Skip("94-5")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var a = await s.WarehouseAsync("본사");
        var (dup, ordered, stopped, deleted) = (await ItemAsync(s, "겹침", 5), await ItemAsync(s, "발주함", 5), await ItemAsync(s, "중지", 5), await ItemAsync(s, "삭제", 5));
        foreach (var i in new[] { dup, ordered, stopped, deleted }) await InAsync(s, i, a, 1);
        await using var x = await StockStatusSeed.OpenAsync(fx);
        await ItemAsync(x, "남의것", 5);
        Assert.Single(await PendingAsync(x));
        await s.Db.ExecuteAsync("""
            INSERT INTO stock_alerts (alert_id, tenant_id, item_id, alert_type, current_qty, safety_qty, shortage_qty, status) VALUES
              (UUID(), @T, @dup, 'safety_stock', 1, 5, 4, 'pending'), (UUID(), @T, @dup, 'safety_stock', 0, 5, 5, 'pending'),
              (UUID(), @T, @ordered, 'safety_stock', 1, 5, 4, 'ordered')
            """, new { s.T, dup, ordered });
        Assert.Equal(4, (await FrontAsync(s)).Count);
        Assert.Equal(new[] { "겹침", "삭제", "중지" }, (await PendingAsync(s)).Select(r => r.ItemName).Order());

        await s.Db.ExecuteAsync("UPDATE items SET is_active = 0 WHERE item_id = @stopped; UPDATE items SET is_deleted = 1 WHERE item_id = @deleted", new { stopped, deleted });
        await InAsync(s, ordered, a, 20);
        var rows = await Bom(s).GetAlertsAsync(s.T);
        Assert.Equal(new[] { ("겹침", "pending", 1m), ("발주함", "ordered", 21m) }, rows.OrderBy(r => r.ItemName).Select(r => (r.ItemName, r.Status, r.CurrentQty)));
        Assert.Equal(0m, rows.Single(r => r.Status == "ordered").ShortageQty);
        Assert.Equal((1, "겹침"), ((await FrontAsync(s)).Count, (await FrontAsync(s)).Names.Single()));

        await s.Db.ExecuteAsync("UPDATE items SET is_active = 1 WHERE item_id = @stopped", new { stopped });
        Assert.Contains(await PendingAsync(s), r => r.ItemName == "중지");
        Assert.Equal("pending", await s.Db.ExecuteScalarAsync<string>("SELECT status FROM stock_alerts WHERE tenant_id = @T", new { x.T }));   // 남의 회사 알림은 그대로
    }

    [Fact(DisplayName = "94-6 발주했다 취소 · 삭제한 상품 — 첫 화면은 계속 모자람으로 세고 알림도 목록에 남는다(지금 동작 기록: 상태는 「발주함」)")]
    public async Task OrderedThenCancelled_NotLost()
    {
        if (Skip("94-6")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var item = await ItemAsync(s, "가", 5);
        await Bom(s).OrderAlertAsync(Assert.Single(await PendingAsync(s)).AlertId, s.T);
        foreach (var set in new[] { "status = 'cancelled'", "is_deleted = 1" })
        {
            await s.Db.ExecuteAsync($"UPDATE purchase_orders SET {set} WHERE tenant_id = @T", new { s.T });
            Assert.Equal(1, (await FrontAsync(s)).Count);
            var row = Assert.Single(await Bom(s).GetAlertsAsync(s.T));
            Assert.Equal((item, "ordered", 5m), (row.ItemId, row.Status, row.ShortageQty));
        }
    }

    [Fact(DisplayName = "94-7 확정 뒤 바로 만드는 알림도 같은 식 — 두 창고 합이 넉넉하면 0 · 모자라면 1(지금 합계) · 중지한 상품 0")]
    public async Task EventAlert_SameRule()
    {
        if (Skip("94-7")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var (a, b) = (await s.WarehouseAsync("본사"), await s.WarehouseAsync("둘째"));
        var (enough, few, stopped) = (await ItemAsync(s, "넉넉", 5), await ItemAsync(s, "모자람", 5), await ItemAsync(s, "중지", 5, active: false));
        await InAsync(s, enough, a, 4); await InAsync(s, enough, b, 9);
        await InAsync(s, few, a, 1); await InAsync(s, few, b, 2);
        await InAsync(s, stopped, a, 1);
        var check = typeof(SyncEventPublisher).GetMethod("CheckSafetyStockAsync", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        await (Task)check.Invoke(new SyncEventPublisher(s.Db), [s.T, new List<string> { enough, few, stopped }, CancellationToken.None])!;

        var row = await s.Db.QuerySingleAsync<(string Item, decimal Now, decimal Short)>("SELECT item_id, current_qty, shortage_qty FROM stock_alerts WHERE tenant_id = @T", new { s.T });
        Assert.Equal((few, 3m, 2m), row);
    }
}

/// <summary>결함 94 — DB 없이 재는 화면 몫.</summary>
public sealed class StockAlertScreenTests
{
    [Fact(DisplayName = "94-8 첫 화면의 「안전재고 위」는 모자란 것이 0일 때만 · 알림 발주가 거절되면 두 화면이 서버의 까닭을 보임")]
    public void Screen_Text()
    {
        Assert.Matches(@"@if \(_data\.LowStockCount == 0\)\s*\{\s*<span class=""hp-kpi-delta hp-up"">▲ 안전재고 위</span>", StockTransferScreenTests.Web("Pages", "Dashboard.razor"));
        Assert.Contains("reasons.Add($\"{a.ItemName}: {r.FailReason}\");", StockTransferScreenTests.Web("Pages", "Items.razor"));
        Assert.Contains(": r.FailReason, Severity.Warning);", StockTransferScreenTests.Web("Pages", "Bom.razor"));
        Assert.Contains("FailReason = ApiErrorText.Extract(body, (int)res.StatusCode)", StockTransferScreenTests.Web("Services", "BomService.cs"));
    }
}
