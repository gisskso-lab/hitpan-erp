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
        await OrderRowAsync(s, ordered, "ordered");   // 12-31 — 「발주함」은 살아 있는 발주서가 있을 때다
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

    [Fact(DisplayName = "94-6 🔴 발주했다 취소 · 삭제한 상품은 다시 「부족」으로 알리고, 그 알림으로 또 발주할 수 있다")]
    public async Task OrderedThenCancelled_ShortAgain()
    {
        if (Skip("94-6")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var item = await ItemAsync(s, "가", 5);
        foreach (var set in new[] { "status = 'cancelled'", "is_deleted = 1" })
        {
            await Bom(s).OrderAlertAsync(Assert.Single(await PendingAsync(s)).AlertId, s.T);
            Assert.Equal("ordered", Assert.Single(await Bom(s).GetAlertsAsync(s.T)).Status);
            await s.Db.ExecuteAsync($"UPDATE purchase_orders SET {set} WHERE tenant_id = @T", new { s.T });
            Assert.Equal(1, (await FrontAsync(s)).Count);
            var row = Assert.Single(await Bom(s).GetAlertsAsync(s.T));
            Assert.Equal((item, "pending", 5m), (row.ItemId, row.Status, row.ShortageQty));
            Assert.Equal("pending", await s.Db.ExecuteScalarAsync<string>("SELECT status FROM stock_alerts WHERE alert_id = @AlertId", new { row.AlertId }));
        }
    }

    private static async Task OrderRowAsync(StockStatusSeed s, string item, string status, bool auto = true, bool deleted = false) =>
        await s.Db.ExecuteAsync("""
            INSERT INTO purchase_orders (po_id, tenant_id, po_no, partner_id, po_date, status, total_amount, vat_amount, is_auto, is_deleted, created_at, updated_at)
            VALUES (@id, @T, LEFT(@id, 20), @T, CURDATE(), @status, 0, 0, @auto, @deleted, NOW(6), NOW(6));
            INSERT INTO purchase_order_items (po_item_id, po_id, tenant_id, item_id, ordered_qty, received_qty, unit_price, supply_amount, vat_amount, item_status)
            VALUES (UUID(), @id, @T, @item, 5, 0, 0, 0, 0, 'pending')
            """, new { id = Guid.NewGuid().ToString(), s.T, item, status, auto, deleted });

    [Fact(DisplayName = "94-9 「발주함」은 살아 있는 자동발주(저장 · 발주 · 일부 입고)가 있을 때만 — 판매 쪽 자동발주 후보와 같은 조건. 넉넉한 것 · 중지한 것은 부족으로 안 되돌린다")]
    public async Task Ordered_OnlyWhileAutoOrderLives()
    {
        if (Skip("94-9")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        await using var x = await StockStatusSeed.OpenAsync(fx);
        await ItemAsync(x, "남의것", 5);
        var a = await s.WarehouseAsync("본사");
        async Task<string> OrderedAsync(string name, bool active = true)
        {
            var id = await ItemAsync(s, name, 5, active: active);
            await s.Db.ExecuteAsync("INSERT INTO stock_alerts (alert_id, tenant_id, item_id, alert_type, current_qty, safety_qty, shortage_qty, status) VALUES (UUID(), @T, @id, 'safety_stock', 0, 5, 5, 'ordered')", new { s.T, id });
            return id;
        }
        foreach (var live in new[] { "draft", "ordered", "partial" }) await OrderRowAsync(s, await OrderedAsync("산 " + live), live);
        await OrderRowAsync(s, await OrderedAsync("받음"), "received");
        await OrderRowAsync(s, await OrderedAsync("손으로"), "ordered", auto: false);
        await OrderRowAsync(x, await OrderedAsync("남의 발주"), "ordered");
        var off = await OrderedAsync("자동발주 끔");   // 확정 뒤 만드는 알림은 이런 상품에도 생긴다. 잃으면 안 된다.
        await s.Db.ExecuteAsync("UPDATE items SET auto_order_enabled = 0 WHERE item_id = @off", new { off });
        await InAsync(s, await OrderedAsync("넉넉"), a, 20);
        await OrderedAsync("중지", active: false);

        var rows = (await Bom(s).GetAlertsAsync(s.T)).ToLookup(r => r.Status, r => r.ItemName);
        Assert.Equal(new[] { "남의 발주", "받음", "손으로", "자동발주 끔" }, rows["pending"].Order());
        Assert.Equal(new[] { "넉넉", "산 draft", "산 ordered", "산 partial", "중지" }, rows["ordered"].Order());

        // 판매 쪽 자동발주 후보가 쓰는 조건이 바뀌면 여기도 같이 바뀌어야 한다.
        static string Flat(string sql) => System.Text.RegularExpressions.Regex.Replace(sql, @"\s+", " ");
        var root = StockTransferScreenTests.Web("Pages", "Bom.razor").Length > 0 ? AppContext.BaseDirectory : "";
        while (!Directory.Exists(Path.Combine(root, "src", "HitPan.Application"))) root = Path.GetDirectoryName(root)!;
        foreach (var file in new[] { "SalesService.cs", "BomService.cs" })
            Assert.Contains("AND po.is_auto = 1 AND po.is_deleted = 0 AND po.status IN ('draft','ordered','partial')", Flat(File.ReadAllText(Path.Combine(root, "src", "HitPan.Application", "Services", file))));
    }

    [Fact(DisplayName = "94-10 🔴 다른 연결이 알림 줄을 잡고 있어도(매입확정 중) 목록은 읽고, 이제 넉넉한 것은 안 보인다. 새로 모자란 것을 못 적으면 빼고 보이지 않고 못 읽었다고 한다")]
    public async Task Locked_ListStillReads()
    {
        if (Skip("94-10")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        await using var other = await StockStatusSeed.OpenAsync(fx);
        var a = await s.WarehouseAsync("본사");
        var (enough, few, cancelled) = (await ItemAsync(s, "이제 넉넉", 5), await ItemAsync(s, "모자람", 5), await ItemAsync(s, "발주 취소", 5));
        Assert.Equal(3, (await PendingAsync(s)).Count);
        await InAsync(s, enough, a, 20);
        await s.Db.ExecuteAsync("UPDATE stock_alerts SET status = 'ordered' WHERE item_id = @cancelled", new { cancelled });
        await s.Db.ExecuteAsync("SET SESSION innodb_lock_wait_timeout = 2");

        await using (var tx = await other.Db.BeginTransactionAsync())
        {
            await other.Db.ExecuteAsync("SELECT alert_id FROM stock_alerts WHERE tenant_id = @T FOR UPDATE", new { s.T }, tx);
            Assert.Equal(new[] { "모자람", "발주 취소" }, (await PendingAsync(s)).Select(r => r.ItemName).Order());

            await ItemAsync(s, "새로 모자람", 5);
            await Assert.ThrowsAnyAsync<System.Data.Common.DbException>(() => Bom(s).GetAlertsAsync(s.T));
        }
        Assert.Equal(new[] { "모자람", "발주 취소", "새로 모자람" }, (await PendingAsync(s)).Select(r => r.ItemName).Order());
    }

    [Fact(DisplayName = "94-13 🔴 새로 모자란 상품을 적다가 한 번 막혀도 곧 풀리면 목록에 나온다(연결 둘)")]
    public async Task InsertBlockedOnce_TriedAgain()
    {
        if (Skip("94-13")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        await using var other = await StockStatusSeed.OpenAsync(fx);
        await ItemAsync(s, "먼저 모자람", 5);
        Assert.Single(await PendingAsync(s));
        await ItemAsync(s, "새로 모자람", 5);
        await s.Db.ExecuteAsync("SET SESSION innodb_lock_wait_timeout = 2");

        await using var tx = await other.Db.BeginTransactionAsync();
        await other.Db.ExecuteAsync("SELECT alert_id FROM stock_alerts WHERE tenant_id = @T FOR UPDATE", new { s.T }, tx);
        var list = Task.Run(() => PendingAsync(s));
        await Task.Delay(3000);   // 첫 번은 2초에 막힌다. 두 번째가 기다리는 사이에 놓는다.
        Assert.False(list.IsCompleted);
        await tx.RollbackAsync();
        Assert.Equal(new[] { "먼저 모자람", "새로 모자람" }, (await list).Select(r => r.ItemName).Order());
    }

    [Fact(DisplayName = "94-11 🔴 두 사람이 함께 열어도 둘 다 다 보이고 한 상품에 한 줄이다")]
    public async Task TwoOpenTogether()
    {
        if (Skip("94-11")) return;
        for (var round = 0; round < 8; round++)
        {
            await using var s = await StockStatusSeed.OpenAsync(fx);
            await using var second = await StockStatusSeed.OpenAsync(fx);
            var a = await s.WarehouseAsync("본사");
            var stale = await ItemAsync(s, "이제 넉넉", 5);
            await PendingAsync(s);
            await InAsync(s, stale, a, 20);
            for (var i = 0; i < 12; i++) await ItemAsync(s, $"상품{i:00}", 5);
            var want = Enumerable.Range(0, 12).Select(i => $"상품{i:00}").ToArray();

            var both = await Task.WhenAll(new[] { s, second }.Select(who => Task.Run(() => Bom(who).GetAlertsAsync(s.T))));
            foreach (var rows in both) Assert.Equal(want, rows.Select(r => r.ItemName).Order());
            Assert.Equal(want.Length, (await Bom(s).GetAlertsAsync(s.T)).Count);
        }
    }

    [Fact(DisplayName = "94-12 🔴 매입확정(재고를 늘린 뒤 알림을 닫음)과 목록 열기가 겹쳐도 매입확정은 밀려나지 않고 목록도 읽힌다")]
    public async Task ConfirmAndListOverlap()
    {
        if (Skip("94-12")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        await using var buyer = await StockStatusSeed.OpenAsync(fx);
        var a = await s.WarehouseAsync("본사");
        var (bought, stale) = (await ItemAsync(s, "사는 중", 5), await ItemAsync(s, "이제 넉넉", 5));
        await PendingAsync(s);
        await InAsync(s, bought, a, 1);
        await InAsync(s, stale, a, 20);
        await s.Db.ExecuteAsync("SET SESSION innodb_lock_wait_timeout = 3");

        // PurchaseService.ConfirmReceiptAsync 와 같은 차례: 재고 줄 → 알림 줄, 한 거래.
        await using var tx = await buyer.Db.BeginTransactionAsync();
        await buyer.Db.ExecuteAsync("UPDATE item_stock SET current_qty = current_qty + 30 WHERE tenant_id = @T AND item_id = @bought", new { s.T, bought }, tx);
        var list = Task.Run(() => Bom(s).GetAlertsAsync(s.T));
        await Task.WhenAny(list, Task.Delay(1500));
        await buyer.Db.ExecuteAsync("UPDATE stock_alerts SET status = 'received', updated_at = NOW(6) WHERE tenant_id = @T AND item_id IN (@bought) AND status IN ('pending', 'ordered')", new { s.T, bought }, tx);
        await tx.CommitAsync();

        Assert.DoesNotContain(await list, r => r.ItemName == "이제 넉넉");
        Assert.Equal(new[] { ("사는 중", "received") }, (await Bom(s).GetAlertsAsync(s.T)).Select(r => (r.ItemName, r.Status)));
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
        Assert.Contains("FailReason = ApiErrorText.ExtractOr(ApiErrorText.AutoOrderUnknownText, body, (int)res.StatusCode)", StockTransferScreenTests.Web("Services", "BomService.cs"));
    }
}
