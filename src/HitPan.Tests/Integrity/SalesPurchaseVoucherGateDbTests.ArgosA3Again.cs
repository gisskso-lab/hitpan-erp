using System;
using System.Data;
using System.Linq;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Interfaces;
using HitPan.Contracts.Idempotency;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20270101 — 외부 검증 2차: 한 자동발주에 같은 상품이 두 줄 · 첫 저장이 끝나기 전에 온 같은 저장.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Theory(DisplayName = "자동발주 한 요청에 같은 상품이 두 줄 — 한 번만 사고 발주 · 매입 · 재고 · 줄 돈이 모두 한 번 몫")]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task AutoOrder_SameItemTwoLines_BoughtOnce(bool fromSale, bool receive)
    {
        await using var w = await World.OpenAsync(_fx, nameof(AutoOrder_SameItemTwoLines_BoughtOnce));
        if (w is null) return;
        var (item, _, supplier) = await w.ShortFromAsync("자재상");
        var shown = ThroughScreen(fromSale
            ? await (await w.CandidatesOfAsync(fromSale: true, item))()
            : await w.Bom.GetAssembleAutoOrderCandidatesAsync((await w.RecipeAsync(item)).Bom, w.T, 2m));
        var again = ThroughScreen(shown);
        again[0].ItemId = again[0].ItemId.ToUpperInvariant() + " ";   // 꼴만 다른 같은 상품

        var results = await w.SalesWithPurchase.CreateAutoOrdersAsync(shown.Concat(again).ToList(), w.T, autoReceive: receive);

        var made = Assert.Single(results);
        Assert.True(made.Success, made.Reason);
        Assert.Equal((1L, 5m, 10_000m, 1_000m), await w.Db.QuerySingleAsync<(long, decimal, decimal, decimal)>("""
            SELECT COUNT(*), SUM(i.ordered_qty), MAX(o.total_amount), MAX(o.vat_amount) FROM purchase_orders o
              JOIN purchase_order_items i ON i.po_id = o.po_id WHERE o.tenant_id = @T
            """, new { w.T }));
        Assert.Equal(receive ? (1, 1, 11_000m) : (1, 0, 0m), await w.OrderedAsync(supplier));
        Assert.Equal(receive ? 5m : 0m, await w.StockOfAsync(item, w.Main));
        if (receive) await w.AssertBoughtAsync(supplier, item, 5m);
    }

    [Theory(DisplayName = "자동발주 한 요청의 같은 상품 두 줄이 공급처 · 단가 · 쓸 수량이 서로 다름 — 하나를 고르지 않고 거절, 발주 0장. 함께 온 다른 상품도 사지 않음")]
    [InlineData("공급처")]
    [InlineData("단가")]
    [InlineData("쓸 수량")]
    public async Task AutoOrder_SameItemDifferentLines_Refused(string differs)
    {
        await using var w = await World.OpenAsync(_fx, nameof(AutoOrder_SameItemDifferentLines_Refused));
        if (w is null) return;
        var (item, _, supplier) = await w.ShortFromAsync("자재상");
        var (plate, _, otherShop) = await w.ShortFromAsync("철판상");
        var (bom, _) = await w.RecipeAsync(item, plate);
        var shown = ThroughScreen(await w.Bom.GetAssembleAutoOrderCandidatesAsync(bom, w.T, 2m));
        var odd = ThroughScreen(shown.Where(x => x.ItemId == item))[0];
        if (differs == "공급처") odd.PartnerId = otherShop;
        else if (differs == "단가") odd.UnitPrice += 1m;
        else odd.NeedQty += 1m;

        var refused = await Rejects(() => w.SalesWithPurchase.CreateAutoOrdersAsync(shown.Append(odd).ToList(), w.T, autoReceive: true));

        Assert.Equal("「시험 품목」이(가) 서로 다른 내용으로 두 번 들어 있어 발주하지 않았습니다. 화면을 새로 고친 뒤 다시 발주해 주세요.", refused.Message);
        Assert.Equal((0, 0, 0m), await w.OrderedAsync(supplier));
        Assert.Equal((0, 0, 0m), await w.OrderedAsync(otherShop));
    }

    [Fact(DisplayName = "첫 저장이 명세서를 적고 답하기 전에 같은 저장이 또 옴 — 명세서 1장 · 자동 수주 1장, 둘째도 첫 답. 모두 확정해도 재고 · 원장 · 분개 · 외상이 한 번 몫. 키가 다른 저장은 기다리지 않고 새 전표")]
    public async Task SaleSave_SameKeyAtOnce_OneDelivery()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SaleSave_SameKeyAtOnce_OneDelivery));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 10m);
        var (body, staff, key) = (w.DoorDelivery(item), await w.StaffAsync("DELIVERY:create"), Guid.NewGuid().ToString());
        var pause = new PauseAfterSave();
        using var host = await w.DoorHostAsync(sameKey: true, audit: pause);

        var first = SaveAsync(host, staff, key, body);
        await pause.Saved.Task.WaitAsync(TimeSpan.FromSeconds(60));
        var second = SaveAsync(host, staff, key, body);
        await Task.WhenAny(second, Task.Delay(2000));
        var (early, papers) = (second.IsCompleted, await w.SalePapersAsync());
        var other = await SaveAsync(host, staff, Guid.NewGuid().ToString(), w.DoorDelivery(await w.ItemAsync(stock: 10m))).WaitAsync(TimeSpan.FromSeconds(20));
        pause.Go.SetResult();

        var (firstAnswer, secondAnswer) = (await first, await second);

        Assert.Equal((false, (1L, 1L)), (early, papers));
        Assert.Equal((201, 201), (firstAnswer.Status, other.Status));
        Assert.Equal(firstAnswer, secondAnswer);
        Assert.Equal((2L, 2L), await w.SalePapersAsync());   // 같은 키 한 장 + 다른 키 한 장

        var mine = (await w.Db.QueryAsync<string>("SELECT DISTINCT delivery_id FROM sales_delivery_items WHERE tenant_id = @T AND item_id = @item", new { w.T, item })).ToList();
        foreach (var delivery in mine) await w.ConfirmDeliveryAsync(delivery);
        await w.AssertBooksAsync(purchase: false, Assert.Single(mine), item, 3m, 10m);
    }

    [Fact(DisplayName = "저장은 됐는데 키 기록이 사라진 뒤 같은 저장이 또 옴 — 「이미 저장한 전표」로 거절하고 명세서 1장 · 자동 수주 1장. 저장한 명세서의 확정은 막히지 않음")]
    public async Task SaleSave_KeyRecordLost_StillOne()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SaleSave_KeyRecordLost_StillOne));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 10m);
        var (body, staff, key) = (w.DoorDelivery(item), await w.StaffAsync("DELIVERY:create+update"), Guid.NewGuid().ToString());
        using var host = await w.DoorHostAsync(sameKey: true);
        Assert.Equal(201, (await SaveAsync(host, staff, key, body)).Status);
        await w.Db.ExecuteAsync("DELETE FROM idempotency_keys WHERE tenant_id = @T", new { w.T });

        Assert.Equal(AlreadySaved, (await Rejects(() => SaveAsync(host, staff, key.ToUpperInvariant(), body))).Message);
        Assert.Equal((1L, 1L), await w.SalePapersAsync());

        // 화면은 확정할 때 명세서 번호를 키로 보낸다.
        var delivery = await w.OneAsync("SELECT delivery_id FROM sales_deliveries WHERE tenant_id = @T");
        using var client = host.GetTestClient();
        client.DefaultRequestHeaders.Add("X-Staff", staff);
        client.DefaultRequestHeaders.Add(IdempotencyConstants.HeaderName, delivery);
        using var confirmed = await client.PostAsync($"/api/sales/deliveries/{delivery}/confirm", JsonContent.Create(new ConfirmDeliveryRequest()));
        Assert.Equal(200, (int)confirmed.StatusCode);
        await w.AssertBooksAsync(purchase: false, delivery, item, 3m, 10m);
    }

    [Fact(DisplayName = "저장을 누른 사람의 연결이 도중에 끊김 — 저장은 끝까지 가고, 같은 키로 다시 누르면 첫 답. 명세서 1장 · 자동 수주 1장")]
    public async Task SaleSave_ClientGone_ThenAgain()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SaleSave_ClientGone_ThenAgain));
        if (w is null) return;
        var (body, staff, key) = (w.DoorDelivery(await w.ItemAsync(stock: 10m)), await w.StaffAsync("DELIVERY:create"), Guid.NewGuid().ToString());
        var pause = new PauseAfterSave(stopWhenGone: true);
        using var host = await w.DoorHostAsync(sameKey: true, audit: pause);
        using var gone = new CancellationTokenSource();

        var first = Record.ExceptionAsync(() => SaveAsync(host, staff, key, body, gone.Token));
        await pause.Saved.Task.WaitAsync(TimeSpan.FromSeconds(60));
        gone.Cancel();
        pause.Go.SetResult();
        Assert.NotNull(await first);   // 누른 사람은 답을 못 받았다

        Assert.Equal(201, (await SaveAsync(host, staff, key, body)).Status);
        Assert.Equal((1L, 1L), await w.SalePapersAsync());
    }

    [Fact(DisplayName = "저장이 거절된 뒤 까닭을 풀고 같은 키로 다시 누름 — 저장됨. 거절된 저장이 키를 붙들지 않음")]
    public async Task SaleSave_RefusedThenSameKey_Saved()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SaleSave_RefusedThenSameKey_Saved));
        if (w is null) return;
        var (body, staff, key) = (w.DoorDelivery(await w.ItemAsync(stock: 10m)), await w.StaffAsync("DELIVERY:create"), Guid.NewGuid().ToString());
        using var host = await w.DoorHostAsync(sameKey: true);
        await w.Db.ExecuteAsync("UPDATE partners SET is_deleted = 1 WHERE partner_id = @Partner", new { w.Partner });
        await Rejects(() => SaveAsync(host, staff, key, body));
        Assert.Equal((0L, 0L), await w.SalePapersAsync());

        await w.Db.ExecuteAsync("UPDATE partners SET is_deleted = 0 WHERE partner_id = @Partner", new { w.Partner });
        Assert.Equal(201, (await SaveAsync(host, staff, key, body)).Status);
        Assert.Equal((1L, 1L), await w.SalePapersAsync());
    }

    [Theory(DisplayName = "견적 · 수주 · 발주 · 묶음 저장을 같은 키로 두 번 — 한 장이고 둘째도 첫 답. 내용이 바뀌면 409, 키가 다르면 새 전표, 키가 없으면 거절")]
    [InlineData("/api/quotations", "quotations")]
    [InlineData("/api/sales/orders", "sales_orders")]
    [InlineData("/api/purchase/orders", "purchase_orders")]
    [InlineData("/api/delivery/batch", "sales_deliveries")]
    public async Task OtherSaves_SameKeyTwice_OnePaper(string url, string table)
    {
        await using var w = await World.OpenAsync(_fx, nameof(OtherSaves_SameKeyTwice_OnePaper));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 10m);
        object Body(decimal qty) => url switch
        {
            "/api/quotations" => new CreateQuotationRequest { PartnerId = w.Partner, QuoteDate = Day, Items = { new QuotationItemDto { ItemId = item, Qty = qty, UnitPrice = 100m, Amount = qty * 100m, VatAmount = qty * 10m } } },
            "/api/sales/orders" => new CreateSalesOrderRequest { PartnerId = w.Partner, OrderDate = Day, Items = { new CreateSalesOrderItemRequest { ItemId = item, OrderedQty = qty, UnitPrice = 100m, SupplyAmount = qty * 100m, VatAmount = qty * 10m } } },
            "/api/purchase/orders" => new CreatePurchaseOrderRequest { PartnerId = w.Partner, PoDate = Day, Items = { new CreatePurchaseOrderItemRequest { ItemId = item, OrderedQty = qty, UnitPrice = 100m, SupplyAmount = qty * 100m, VatAmount = qty * 10m } } },
            _ => new[] { new CreateDeliveryRequest { PartnerId = w.Partner, DeliveryDate = Day, Items = { new CreateDeliveryItemRequest { ItemId = item, WarehouseId = w.Main, Qty = qty, UnitPrice = 100m, SupplyAmount = qty * 100m, VatAmount = qty * 10m } } } },
        };
        Task<long> Papers() => w.Db.ExecuteScalarAsync<long>($"SELECT COUNT(*) FROM {table} WHERE tenant_id = @T", new { w.T });
        var staff = await w.StaffAsync("QUOTATION:create", "SALES_ORDER:create", "PURCHASE_ORDER:create", "DELIVERY:create");
        using var host = await w.DoorHostAsync(sameKey: true);
        async Task<(int Status, string Body)> Send(string? key, decimal qty)
        {
            using var client = host.GetTestClient();
            client.DefaultRequestHeaders.Add("X-Staff", staff);
            if (key is not null) client.DefaultRequestHeaders.Add(IdempotencyConstants.HeaderName, key);
            using var res = await client.PostAsync(url, JsonContent.Create(Body(qty)));
            return ((int)res.StatusCode, await res.Content.ReadAsStringAsync());
        }

        var key = Guid.NewGuid().ToString();
        var first = await Send(key, 3m);
        Assert.InRange(first.Status, 200, 201);
        Assert.Equal(first, await Send(key, 3m));
        Assert.Equal(409, (await Send(key, 4m)).Status);
        Assert.Equal(400, (await Send(null, 3m)).Status);
        Assert.Equal(1L, await Papers());
        await Send(Guid.NewGuid().ToString(), 3m);
        Assert.Equal(2L, await Papers());
    }

    [Theory(DisplayName = "수주 · 발주 번호만 적고 줄 번호를 비운 10개짜리 초안 둘을 모두 확정 — 첫째만 되고 둘째는 거절. 재고는 10개만 움직이고 주문의 나간(받은) 수량도 10")]
    [InlineData("명세서")]
    [InlineData("묶음")]
    [InlineData("매입")]
    public async Task BlankLink_TwoDrafts_NotOverOrder(string door)
    {
        await using var w = await World.OpenAsync(_fx, nameof(BlankLink_TwoDrafts_NotOverOrder));
        if (w is null) return;
        var purchase = door == "매입";
        var item = await w.ItemAsync(stock: 100m);
        var (order, line) = await w.SourceAsync(purchase, item, 10m);
        await w.SaveLinkedAsync(door, order, (item, 10m, null));
        await w.SaveLinkedAsync(door, order, (item, 10m, null));
        var docs = (await w.Db.QueryAsync<string>(purchase
            ? "SELECT receipt_id FROM purchase_receipts WHERE tenant_id = @T ORDER BY receipt_no"
            : "SELECT delivery_id FROM sales_deliveries WHERE tenant_id = @T ORDER BY delivery_no", new { w.T })).ToList();
        Assert.Equal(2, docs.Count);
        Task Confirm(string doc) => purchase ? w.Purchase.ConfirmReceiptAsync(doc, new ConfirmReceiptRequest()) : w.ConfirmDeliveryAsync(doc);

        await Confirm(docs[0]);
        await Rejects(() => Confirm(docs[1]));

        Assert.Equal(purchase ? 110m : 90m, await w.StockOfAsync(item, w.Main));
        Assert.Equal(10m, (await w.SourceQtyAsync(purchase, line)).Done);
        Assert.Equal((1, 0), (await w.LedgerCountAsync(docs[0]), await w.LedgerCountAsync(docs[1])));
    }

    [Theory(DisplayName = "같은 상품이 두 줄인 수주에 줄 번호를 비우고 저장 — 어느 줄인지 몰라 거절하고 0장. 수주에 없는 상품을 더한 줄은 그대로 저장됨")]
    [InlineData("명세서")]
    [InlineData("묶음")]
    public async Task BlankLink_TwoSameLines_Refused(string door)
    {
        await using var w = await World.OpenAsync(_fx, nameof(BlankLink_TwoSameLines_Refused));
        if (w is null) return;
        var (item, extra) = (await w.ItemAsync(stock: 100m), await w.ItemAsync(stock: 100m));
        var (order, line) = await w.OrderAsync(item, 10m);
        await w.SaveLinkedAsync(door, order, (item, 1m, line), (extra, 1m, null));
        Assert.Equal(1, await w.DeliveryCountAsync(order));
        await w.Db.ExecuteAsync("""
            INSERT INTO sales_order_items (order_item_id, order_id, tenant_id, item_id, ordered_qty, delivered_qty, unit_price, supply_amount, vat_amount, item_status)
            VALUES (UUID(), @order, @T, @item, 5, 0, 100, 500, 50, 'pending')
            """, new { order, w.T, item });

        await Rejects(() => w.SaveLinkedAsync(door, order, (item, 1m, null)));
        Assert.Equal(1, await w.DeliveryCountAsync(order));
    }

    [Fact(DisplayName = "지운 BOM의 자재 단가가 바뀜 — 완제품 원가는 지금 BOM의 값 그대로, 그 완제품을 쓰는 지운 상위 BOM도 셈하지 않음. 지금 BOM의 자재가 바뀌면 따라 바뀜")]
    public async Task DeletedBom_DoesNotPriceProduct()
    {
        await using var w = await World.OpenAsync(_fx, nameof(DeletedBom_DoesNotPriceProduct));
        if (w is null) return;
        var (half, top, old, now) = (await w.ItemAsync(), await w.ItemAsync(), await w.PricedItemAsync(100m), await w.PricedItemAsync(200m));
        await w.Bom.DeleteAsync(await w.Bom.CreateAsync(World.BomBody(half, (old, 1m)), w.T), w.T);
        await w.Bom.CreateAsync(World.BomBody(half, (now, 1m)), w.T);
        await w.Bom.DeleteAsync(await w.Bom.CreateAsync(World.BomBody(top, (half, 1m)), w.T), w.T);
        await w.Bom.CreateAsync(World.BomBody(top, (now, 3m)), w.T);
        Assert.Equal((200m, 600m), (await w.CostAsync(half), await w.CostAsync(top)));

        await PriceAsync(old, 900m);
        Assert.Equal((200m, 600m), (await w.CostAsync(half), await w.CostAsync(top)));

        await PriceAsync(now, 300m);
        Assert.Equal((300m, 900m), (await w.CostAsync(half), await w.CostAsync(top)));

        async Task PriceAsync(string item, decimal price)
        {
            await w.Db.ExecuteAsync("UPDATE items SET purchase_price = @price, cost_price = @price WHERE item_id = @item", new { item, price });
            await w.Bom.RecalculateBomsUsingMaterialAsync(item, w.T);
        }
    }

    /// <summary>명세서를 적은 뒤, 답을 돌려주기 전의 첫 저장을 멈춰 세운다. 감사 기록이 그 자리에서 불린다.</summary>
    private sealed class PauseAfterSave(bool stopWhenGone = false) : IAuditService
    {
        private int _seen;
        public TaskCompletionSource Saved { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Go { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task LogAsync(string actionType, string entityType, string? entityId = null, string? beforeJson = null,
            string? afterJson = null, string? reason = null, IDbTransaction? tx = null, CancellationToken ct = default)
        {
            if (entityType != "sales_delivery" || Interlocked.Increment(ref _seen) != 1) return;
            Saved.SetResult();
            await Go.Task;
            if (stopWhenGone) ct.ThrowIfCancellationRequested();
        }
    }
}
