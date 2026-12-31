using System.Text.Json;
using Dapper;
using HitPan.Application.DTOs.Bom;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using MySqlConnector;
using Xunit;
using AutoOrderCandidateModel = HitPan.Web.Models.AutoOrderCandidateModel;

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
        await w.Db.ExecuteAsync("UPDATE items SET safety_stock = 50, auto_order_enabled = 1, auto_order_qty = 60 WHERE item_id = @bought", new { bought });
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

    // ── 20270101 매입 사슬 1 · 2번 — 후보를 화면의 그릇에 한 번 담았다가 돌려보낸다. 화면에 없는 칸은 여기서 사라진다.

    private static List<AutoOrderCandidateDto> ThroughScreen(IEnumerable<AutoOrderCandidateDto> candidates)
    {
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var shown = JsonSerializer.Deserialize<List<AutoOrderCandidateModel>>(JsonSerializer.Serialize(candidates, web), web);
        return JsonSerializer.Deserialize<List<AutoOrderCandidateDto>>(JsonSerializer.Serialize(shown, web), web)!;
    }

    /// <summary>화면의 판정 — 매입까지 다 됐는가(안 됐으면 까닭).</summary>
    private static string NotFinished(IEnumerable<AutoOrderResultDto> results)
        => string.Join(" / ", results.Where(r => !r.Success || r.Reason is not null).Select(r => r.Reason));

    [Theory(DisplayName = "20270101 사슬 1 — 판매로 재고가 모자란 자재를 [매입까지]로 사면 발주 한 장 입고완료 · 매입 한 장 확정 · 원장 한 줄 · 재고와 줄 돈이 산 만큼 늘고 부족 알림이 닫힘")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChainFromSale_ReachesStock(bool fromAlert)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ChainFromSale_ReachesStock));
        if (w is null) return;
        var (item, alert, supplier) = await w.ShortFromAsync("자재상");
        await w.StockAsync(item, w.Main, 10m);
        var (delivery, _) = await w.DeliveryAsync(null, null, item, 7m, w.Main);
        await w.ConfirmDeliveryAsync(delivery);

        if (fromAlert)
        {
            await w.Bom.OrderAlertAsync(alert, w.T, autoReceive: true);
        }
        else
        {
            var results = await w.SalesWithPurchase.CreateAutoOrdersAsync(ThroughScreen(await w.Sales.GetAutoOrderCandidatesAsync(delivery, w.T)), w.T, autoReceive: true);
            Assert.Equal("", NotFinished(results));
        }

        Assert.Equal((1, 1, 11_000m), await w.OrderedAsync(supplier));
        await w.AssertBoughtAsync(supplier, item, 5m);
        Assert.Equal(8m, await w.StockOfAsync(item, w.Main));
        Assert.Equal("received", await AlertStatusAsync(w, w.T, item));
    }

    [Fact(DisplayName = "20270101 사슬 2 — 생산에 모자란 자재를 [매입까지]로 사고 생산하면 자재가 산 만큼 늘었다가 쓴 만큼 줄고 완제품이 늠")]
    public async Task ChainFromBom_ReachesProduct()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ChainFromBom_ReachesProduct));
        if (w is null) return;
        var (item, _, supplier) = await w.ShortFromAsync("자재상");
        await w.StockAsync(item, w.Main, 1m);
        var (bom, product) = await w.RecipeAsync(item);
        var make = new BomAssembleDto { BomId = bom, ProduceQty = 4m };   // 8개가 들고 1개 있으니 7개가 모자란다
        await Rejects(() => w.Bom.AssembleAsync(make, w.T, "u"));

        var results = await w.SalesWithPurchase.CreateAutoOrdersAsync(ThroughScreen(await w.Bom.GetAssembleAutoOrderCandidatesAsync(bom, w.T, 4m)), w.T, autoReceive: true);

        Assert.Equal("", NotFinished(results));
        Assert.Equal((1, 1, 15_400m), await w.OrderedAsync(supplier));
        await w.AssertBoughtAsync(supplier, item, 7m);
        Assert.Equal(8m, await w.StockOfAsync(item, w.Main));
        Assert.StartsWith("자동발주서 — 재고 부족", await w.Db.ExecuteScalarAsync<string>("SELECT memo FROM purchase_orders WHERE tenant_id = @T", new { w.T }));

        await w.Bom.AssembleAsync(make, w.T, "u");
        Assert.Equal(0m, await w.StockOfAsync(item, w.Main));
        Assert.Equal(4m, await w.StockOfAsync(product, w.Main));
    }

    [Theory(DisplayName = "20270101 만들어 채우는 상품(반제품) — 화면이 「자재」라고 적어 보내도, 안 적어 보내도 발주서까지만. 매입 0 · 줄 돈 0")]
    [InlineData("material")]
    [InlineData("")]
    public async Task AutoOrder_MadeItem_OrderOnly(string sentType)
    {
        await using var w = await World.OpenAsync(_fx, nameof(AutoOrder_MadeItem_OrderOnly));
        if (w is null) return;
        var item = await CommonJournalGateTests.InsertItemAsync(w.Db, w.T, "semi_finished");

        var made = Assert.Single(await w.SalesWithPurchase.CreateAutoOrdersAsync(
            new[] { new AutoOrderCandidateDto { ItemId = item, ItemName = "반제품", ItemType = sentType, PartnerId = w.Partner, SuggestedOrderQty = 5m, UnitPrice = 100m } }, w.T, autoReceive: true));

        Assert.Equal((1, 0, 0m), await w.OrderedAsync(w.Partner));
        Assert.True(made.Success);
        Assert.Contains("만들어서 채우는 품목", made.Reason);
    }

    [Fact(DisplayName = "20270101 모자란 자재 둘의 공급처가 다름 — 공급처마다 발주 한 장 · 매입 한 장")]
    public async Task ChainFromBom_TwoSuppliers()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ChainFromBom_TwoSuppliers));
        if (w is null) return;
        var (bolt, _, boltShop) = await w.ShortFromAsync("볼트상");
        var (plate, _, plateShop) = await w.ShortFromAsync("철판상");
        var (bom, _) = await w.RecipeAsync(bolt, plate);

        var results = await w.SalesWithPurchase.CreateAutoOrdersAsync(ThroughScreen(await w.Bom.GetAssembleAutoOrderCandidatesAsync(bom, w.T, 1m)), w.T, autoReceive: true);

        Assert.Equal("", NotFinished(results));
        foreach (var (item, shop) in new[] { (bolt, boltShop), (plate, plateShop) })
        {
            Assert.Equal((1, 1, 11_000m), await w.OrderedAsync(shop));
            await w.AssertBoughtAsync(shop, item, 5m);
        }
    }

    [Fact(DisplayName = "20270101 이미 자동발주한 자재를 다시 자동발주 — 발주서 번호를 대며 그 자재만 빼고, 받은 뒤 다시 모자라면 발주됨")]
    public async Task AutoOrder_SameItemTwice_Refused()
    {
        await using var w = await World.OpenAsync(_fx, nameof(AutoOrder_SameItemTwice_Refused));
        if (w is null) return;
        var (bolt, _, boltShop) = await w.ShortFromAsync("볼트상");
        var (plate, _, plateShop) = await w.ShortFromAsync("철판상");
        var (bom, _) = await w.RecipeAsync(bolt, plate);
        async Task<List<AutoOrderCandidateDto>> ShortAsync(decimal make) => ThroughScreen(await w.Bom.GetAssembleAutoOrderCandidatesAsync(bom, w.T, make));
        var first = Assert.Single(await w.SalesWithPurchase.CreateAutoOrdersAsync((await ShortAsync(1m)).Where(x => x.ItemId == bolt).ToList(), w.T));
        Assert.True(first.Success, first.Reason);

        var again = await w.SalesWithPurchase.CreateAutoOrdersAsync(await ShortAsync(1m), w.T, autoReceive: true);

        Assert.Equal((1, 0, 0m), await w.OrderedAsync(boltShop));
        Assert.Equal((1, 1, 11_000m), await w.OrderedAsync(plateShop));
        var refused = Assert.Single(again, r => !r.Success);
        Assert.Equal($"「시험 품목」은(는) 이미 자동발주한 발주서({first.PoNo})가 있습니다. 물건이 들어오면 발주 목록에서 [매입으로 전환]한 뒤 매입을 확정해 주세요. 더 들어올 것이 없으면 「매입 처리」에서 바로 매입해 주세요.", refused.Reason);
        Assert.Equal((null, bolt), (refused.PoNo, Assert.Single(refused.ItemIds)));
        // 번호 칸이 차면 화면이 「발주서를 만들었습니다」로 읽는다. 화면이 실제로 띄울 글까지 본다.
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var notices = HitPan.Web.Services.AutoOrderPrompt.ResultNotices(
            JsonSerializer.Deserialize<List<HitPan.Web.Models.AutoOrderResultModel>>(JsonSerializer.Serialize(again, web), web)!, autoReceive: true);
        Assert.StartsWith("자동발주+매입확정 1건 완료", Assert.Single(notices, n => n.Ok).Text);
        var warned = Assert.Single(notices, n => !n.Ok).Text;
        Assert.StartsWith("발주하지 못했습니다.", warned);
        Assert.Contains(first.PoNo!, warned);

        var (receipt, _) = await w.Purchase.ConvertOrderToReceiptAsync(first.PoId!, w.T);
        await w.Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());
        var more = await w.SalesWithPurchase.CreateAutoOrdersAsync((await ShortAsync(10m)).Where(x => x.ItemId == bolt).ToList(), w.T);
        Assert.True(Assert.Single(more).Success, more[0].Reason);
        Assert.Equal(2, (await w.OrderedAsync(boltShop)).Orders);
    }

    [Theory(DisplayName = "20270101 자재와 만들어 채우는 상품이 같은 공급처에서 함께 모자람 — [매입까지]면 자재는 매입까지 가고 반제품은 발주서만, [발주서만]이면 발주서 한 장")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChainFromSale_MixedWithMadeItem(bool receive)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ChainFromSale_MixedWithMadeItem));
        if (w is null) return;
        var (item, _, supplier) = await w.ShortFromAsync("자재상");
        var made = await CommonJournalGateTests.InsertItemAsync(w.Db, w.T, "semi_finished");
        await w.Db.ExecuteAsync("UPDATE items SET auto_order_enabled = 1, auto_order_partner_id = @supplier, auto_order_qty = 5, purchase_price = 2000, safety_stock = 5 WHERE item_id = @made", new { supplier, made });
        await w.StockAsync(item, w.Main, 10m);
        await w.StockAsync(made, w.Main, 10m);
        var delivery = await w.LinesAsync(purchase: false, (item, 7m, w.Main), (made, 7m, w.Main));
        await w.ConfirmDeliveryAsync(delivery);

        var results = await w.SalesWithPurchase.CreateAutoOrdersAsync(ThroughScreen(await w.Sales.GetAutoOrderCandidatesAsync(delivery, w.T)), w.T, autoReceive: receive);

        Assert.Equal(receive ? (2, 1, 11_000m) : (1, 0, 0m), await w.OrderedAsync(supplier));
        Assert.Equal((receive ? 8m : 3m, 3m), (await w.StockOfAsync(item, w.Main), await w.StockOfAsync(made, w.Main)));
        Assert.All(results, r => Assert.True(r.Success, r.Reason));
        if (!receive)
        {
            Assert.Equal("", NotFinished(results));
            return;
        }

        await w.AssertBoughtAsync(supplier, item, 5m);
        var ordered = Assert.Single(results, r => r.Reason is not null);
        Assert.Contains("만들어서 채우는 품목", ordered.Reason);
        Assert.Equal(made, Assert.Single(ordered.ItemIds));
    }

    [Fact(DisplayName = "20270101 두 사람이 같은 자재를 동시에 자동발주 — 한 장만 생기고 늦은 쪽은 그 발주서 번호를 봄")]
    public async Task AutoOrder_TwoAtOnce_OnlyOne()
    {
        await using var w = await World.OpenAsync(_fx, nameof(AutoOrder_TwoAtOnce_OnlyOne));
        if (w is null) return;
        var (bolt, alert, boltShop) = await w.ShortFromAsync("볼트상");
        var (bom, _) = await w.RecipeAsync(bolt);
        var wanted = ThroughScreen(await w.Bom.GetAssembleAutoOrderCandidatesAsync(bom, w.T, 1m));
        List<AutoOrderResultDto> one = new(), two = new();

        // 부족 알림 줄을 쥐면 앞사람은 발주서를 적고 커밋하기 직전에 멈춘다.
        var (firstError, secondError) = await w.OverlapAsync(
            ("SELECT alert_id FROM stock_alerts WHERE alert_id = @alert FOR UPDATE", new { alert }),
            await w.WithSalesAsync(async s => one = await s.CreateAutoOrdersAsync(wanted, w.T)),
            await w.WithSalesAsync(async s => two = await s.CreateAutoOrdersAsync(wanted, w.T)));

        Assert.Equal((null, null), (firstError, secondError));
        Assert.Equal(1, (await w.OrderedAsync(boltShop)).Orders);
        var made = Assert.Single(one);
        Assert.True(made.Success, made.Reason);
        Assert.Contains($"이미 자동발주한 발주서({made.PoNo})가 있습니다", Assert.Single(two).Reason);
    }

    // ── 20270101 — 묻는 창을 띄워 둔 사이 앞사람이 이미 채웠다. 뒷사람의 창이 들고 있는 숫자는 옛것이다.

    [Theory(DisplayName = "20270101 두 사람이 같은 판매 후보를 띄워 두고 앞사람이 매입까지 끝냄 — 뒷사람은 [매입까지]도 [발주서만]도 거절되고 발주 · 매입 한 장, 재고와 줄 돈 한 번")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AutoOrder_AlreadyFilled_FromSale(bool receive)
    {
        await using var w = await World.OpenAsync(_fx, nameof(AutoOrder_AlreadyFilled_FromSale));
        if (w is null) return;
        var (item, _, supplier) = await w.ShortFromAsync("자재상");
        await w.StockAsync(item, w.Main, 3m);
        var shown = ThroughScreen(await (await w.CandidatesOfAsync(fromSale: true, item))());
        Assert.Equal("", NotFinished(await w.SalesWithPurchase.CreateAutoOrdersAsync(shown, w.T, autoReceive: true)));

        var late = Assert.Single(await w.SalesWithPurchase.CreateAutoOrdersAsync(shown, w.T, autoReceive: receive));

        Assert.Equal((1, 1, 11_000m), await w.OrderedAsync(supplier));
        await w.AssertBoughtAsync(supplier, item, 5m);
        Assert.Equal(8m, await w.StockOfAsync(item, w.Main));
        Assert.Equal((false, null, "「시험 품목」은(는) 이제 재고가 충분합니다. 지금 8개, 안전재고 5개."), (late.Success, late.PoNo, late.Reason));
    }

    [Theory(DisplayName = "20270101 두 사람이 같은 생산의 후보를 띄워 두고 앞사람이 매입까지 끝냄 — 뒷사람은 거절되고, 글대로 생산을 다시 누르면 됨")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AutoOrder_AlreadyFilled_FromBom(bool receive)
    {
        await using var w = await World.OpenAsync(_fx, nameof(AutoOrder_AlreadyFilled_FromBom));
        if (w is null) return;
        var (item, _, supplier) = await w.ShortFromAsync("자재상");
        await w.StockAsync(item, w.Main, 1m);
        var (bom, product) = await w.RecipeAsync(item);
        var shown = ThroughScreen(await w.Bom.GetAssembleAutoOrderCandidatesAsync(bom, w.T, 4m));
        Assert.Equal("", NotFinished(await w.SalesWithPurchase.CreateAutoOrdersAsync(shown, w.T, autoReceive: true)));

        var late = Assert.Single(await w.SalesWithPurchase.CreateAutoOrdersAsync(shown, w.T, autoReceive: receive));

        Assert.Equal((1, 1, 15_400m), await w.OrderedAsync(supplier));
        Assert.Equal(8m, await w.StockOfAsync(item, w.Main));
        Assert.Equal((false, null, "「시험 품목」은(는) 이제 재고가 충분합니다. 지금 8개, 이번 생산에 쓸 8개. 생산을 다시 눌러 주세요."), (late.Success, late.PoNo, late.Reason));
        await w.Bom.AssembleAsync(new BomAssembleDto { BomId = bom, ProduceQty = 4m }, w.T, "u");
        Assert.Equal((0m, 4m), (await w.StockOfAsync(item, w.Main), await w.StockOfAsync(product, w.Main)));
    }

    [Fact(DisplayName = "20270101 자재 둘 중 하나만 이미 채워짐 — 나머지는 삼. 하나라도 샀으면 「생산을 다시 눌러 주세요」가 없고, 둘 다 채워졌을 때만 있음")]
    public async Task AutoOrder_PartlyFilled_NoProduceAgain()
    {
        await using var w = await World.OpenAsync(_fx, nameof(AutoOrder_PartlyFilled_NoProduceAgain));
        if (w is null) return;
        var (bolt, _, boltShop) = await w.ShortFromAsync("볼트상");
        var (plate, _, plateShop) = await w.ShortFromAsync("철판상");
        var (bom, _) = await w.RecipeAsync(bolt, plate);
        var shown = ThroughScreen(await w.Bom.GetAssembleAutoOrderCandidatesAsync(bom, w.T, 1m));
        Assert.Equal("", NotFinished(await w.SalesWithPurchase.CreateAutoOrdersAsync(shown.Where(x => x.ItemId == bolt).ToList(), w.T, autoReceive: true)));

        const string filled = "「시험 품목」은(는) 이제 재고가 충분합니다. 지금 5개, 이번 생산에 쓸 2개.";
        Assert.Equal(filled, NotFinished(await w.SalesWithPurchase.CreateAutoOrdersAsync(shown, w.T, autoReceive: true)));
        foreach (var shop in new[] { boltShop, plateShop }) Assert.Equal((1, 1, 11_000m), await w.OrderedAsync(shop));

        var all = await w.SalesWithPurchase.CreateAutoOrdersAsync(shown, w.T, autoReceive: true);
        Assert.Equal(2, all.Count);
        Assert.All(all, r => Assert.Equal((false, filled + " 생산을 다시 눌러 주세요."), (r.Success, r.Reason)));
    }

    [Fact(DisplayName = "20270101 앞사람이 채운 뒤 다시 팔려 안전재고 이하 — 뒷사람도 삼")]
    public async Task AutoOrder_ShortAgain_Bought()
    {
        await using var w = await World.OpenAsync(_fx, nameof(AutoOrder_ShortAgain_Bought));
        if (w is null) return;
        var (item, _, supplier) = await w.ShortFromAsync("자재상");
        await w.StockAsync(item, w.Main, 3m);
        var shown = ThroughScreen(await (await w.CandidatesOfAsync(fromSale: true, item))());
        Assert.Equal("", NotFinished(await w.SalesWithPurchase.CreateAutoOrdersAsync(shown, w.T, autoReceive: true)));
        var (sold, _) = await w.DeliveryAsync(null, null, item, 3m, w.Main);
        await w.ConfirmDeliveryAsync(sold);   // 8개에서 3개를 팔아 안전재고와 같은 5개

        Assert.Equal("", NotFinished(await w.SalesWithPurchase.CreateAutoOrdersAsync(shown, w.T, autoReceive: true)));

        Assert.Equal((2, 2, 22_000m), await w.OrderedAsync(supplier));
        Assert.Equal(10m, await w.StockOfAsync(item, w.Main));
    }

    [Fact(DisplayName = "20270101 생산에 20개가 드는데 앞사람이 판매 쪽에서 10개를 삼 — 뒷사람은 모자란 10개만 사고 생산이 됨")]
    public async Task AutoOrder_HalfFilled_BuysRest()
    {
        await using var w = await World.OpenAsync(_fx, nameof(AutoOrder_HalfFilled_BuysRest));
        if (w is null) return;
        var (item, _, supplier) = await w.ShortFromAsync("자재상");
        await w.Db.ExecuteAsync("UPDATE items SET auto_order_qty = 10 WHERE item_id = @item", new { item });
        var (bom, _) = await w.RecipeAsync(item);
        var shown = ThroughScreen(await w.Bom.GetAssembleAutoOrderCandidatesAsync(bom, w.T, 10m));
        Assert.Equal("", NotFinished(await w.SalesWithPurchase.CreateAutoOrdersAsync(
            ThroughScreen(await (await w.CandidatesOfAsync(fromSale: true, item))()), w.T, autoReceive: true)));
        Assert.Equal(10m, await w.StockOfAsync(item, w.Main));

        Assert.Equal("", NotFinished(await w.SalesWithPurchase.CreateAutoOrdersAsync(shown, w.T, autoReceive: true)));

        Assert.Equal((2, 2, 44_000m), await w.OrderedAsync(supplier));
        Assert.Equal(20m, await w.StockOfAsync(item, w.Main));
        await w.Bom.AssembleAsync(new BomAssembleDto { BomId = bom, ProduceQty = 10m }, w.T, "u");
        Assert.Equal(0m, await w.StockOfAsync(item, w.Main));
    }

    [Theory(DisplayName = "20270101 안전재고보다 많지만 이번 생산에는 모자람 — 삼. 후보를 받은 뒤 재고가 줄었으면 줄어든 만큼 더 사서 생산이 됨")]
    [InlineData(0, 10)]
    [InlineData(6, 16)]
    public async Task AutoOrder_AboveSafety_StillShortForBom(int usedMeanwhile, int bought)
    {
        await using var w = await World.OpenAsync(_fx, nameof(AutoOrder_AboveSafety_StillShortForBom));
        if (w is null) return;
        var (item, _, supplier) = await w.ShortFromAsync("자재상");
        await w.StockAsync(item, w.Main, 10m);
        var (bom, _) = await w.RecipeAsync(item);
        var shown = ThroughScreen(await w.Bom.GetAssembleAutoOrderCandidatesAsync(bom, w.T, 10m));
        if (usedMeanwhile > 0) await w.StockAsync(item, w.Main, -usedMeanwhile);

        Assert.Equal("", NotFinished(await w.SalesWithPurchase.CreateAutoOrdersAsync(shown, w.T, autoReceive: true)));

        await w.AssertBoughtAsync(supplier, item, bought);
        Assert.Equal(20m, await w.StockOfAsync(item, w.Main));
        await w.Bom.AssembleAsync(new BomAssembleDto { BomId = bom, ProduceQty = 10m }, w.T, "u");
        Assert.Equal(0m, await w.StockOfAsync(item, w.Main));
    }

    [Theory(DisplayName = "20270101 안전재고를 정하지 않은 상품이 0개 — 판매 자동발주로 삼. 기본 발주수량이 없으면 1개")]
    [InlineData(5, 5)]
    [InlineData(0, 1)]
    public async Task AutoOrder_NoSafety_ZeroStock_Bought(int orderQty, int bought)
    {
        await using var w = await World.OpenAsync(_fx, nameof(AutoOrder_NoSafety_ZeroStock_Bought));
        if (w is null) return;
        var (item, _, supplier) = await w.ShortFromAsync("자재상");
        await w.Db.ExecuteAsync("UPDATE items SET safety_stock = 0, auto_order_qty = @orderQty WHERE item_id = @item", new { item, orderQty });

        Assert.Equal("", NotFinished(await w.SalesWithPurchase.CreateAutoOrdersAsync(
            ThroughScreen(await (await w.CandidatesOfAsync(fromSale: true, item))()), w.T, autoReceive: true)));

        await w.AssertBoughtAsync(supplier, item, bought);
    }

    [Fact(DisplayName = "20270101 뒷사람이 상품 잠금을 기다리는 사이 재고가 참 — 잠금이 풀린 뒤의 재고를 보고 사지 않음")]
    public async Task AutoOrder_FilledWhileWaiting_Refused()
    {
        await using var w = await World.OpenAsync(_fx, nameof(AutoOrder_FilledWhileWaiting_Refused));
        if (w is null) return;
        var (item, _, supplier) = await w.ShortFromAsync("자재상");
        var shown = ThroughScreen(await (await w.CandidatesOfAsync(fromSale: true, item))());
        List<AutoOrderResultDto> late = new();
        var press = await w.WithSalesAsync(async s => late = await s.CreateAutoOrdersAsync(shown, w.T));

        await using (var held = await w.HoldAsync(("SELECT item_id FROM items WHERE item_id = @item FOR UPDATE", new { item })))
        {
            var pressed = Record.ExceptionAsync(press);
            await w.WaitBlockedAsync(1, pressed);
            await w.StockAsync(item, w.Main, 6m);
            await held.CommitAsync();
            Assert.Null(await pressed);
        }

        Assert.Equal((0, 0, 0m), await w.OrderedAsync(supplier));
        Assert.Equal("「시험 품목」은(는) 이제 재고가 충분합니다. 지금 6개, 안전재고 5개.", Assert.Single(late).Reason);
    }

    private sealed partial class World
    {
        public SalesService SalesWithPurchase => new(NewUnitOfWork(), Tenant(), Db, null!, Audit.Object, WithPurchase());

        /// <summary>완제품 하나에 자재마다 2개씩 드는 BOM.</summary>
        public async Task<(string Bom, string Product)> RecipeAsync(params string[] materials)
        {
            var (bom, product) = (Guid.NewGuid().ToString(), await ItemAsync());
            await Db.ExecuteAsync("INSERT INTO bom_headers (bom_id, tenant_id, product_item_id, bom_name) VALUES (@bom, @T, @product, '시험 BOM')", new { bom, T, product });
            foreach (var item in materials)
                await Db.ExecuteAsync("INSERT INTO bom_items (bom_item_id, bom_id, tenant_id, seq_no, material_item_id, qty) VALUES (UUID(), @bom, @T, 1, @item, 2)", new { bom, T, item });
            return (bom, product);
        }

        /// <summary>그 공급처의 발주가 입고완료이고 매입이 확정이며, 그 매입의 원장이 그 상품 한 줄 · 그 수량인지 본다.</summary>
        public async Task AssertBoughtAsync(string supplier, string item, decimal qty)
        {
            Assert.Equal(("received", "confirmed"), await Db.QuerySingleAsync<(string, string)>(
                "SELECT o.status, r.status FROM purchase_orders o JOIN purchase_receipts r ON r.po_id = o.po_id WHERE o.tenant_id = @T AND o.partner_id = @supplier", new { T, supplier }));
            Assert.Equal((1L, qty), await Db.QuerySingleAsync<(long, decimal)>("""
                SELECT COUNT(*), COALESCE(SUM(l.qty_in - l.qty_out), 0) FROM stock_ledger l
                  JOIN purchase_receipts r ON r.receipt_id = l.source_id WHERE l.tenant_id = @T AND r.partner_id = @supplier AND l.item_id = @item
                """, new { T, supplier, item }));
        }
    }
}
