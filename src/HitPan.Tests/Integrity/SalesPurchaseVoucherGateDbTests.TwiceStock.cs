using System;
using System.Linq;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Bom;
using HitPan.Application.DTOs.Stock;
using HitPan.Application.Events;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Contracts.Idempotency;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20270101 — 이송 · 실사 · BOM 생산 · 해체가 같은 키로 두 번 오면 재고는 한 번만 움직인다. 확정 중인 매입반품은 지워지지 않는다.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Fact(DisplayName = "재고 이송을 같은 키로 두 번 — 한 번만 옮기고 둘째 답에는 이미 한 일이라는 표시. 키가 다르면 또 옮기고, 키가 없으면 거절")]
    public async Task Transfer_SameKeyTwice_MovedOnce()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Transfer_SameKeyTwice_MovedOnce));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 10m);
        var body = new StockTransferRequest { ItemId = item, FromWarehouseId = w.Main, ToWarehouseId = w.Second, Qty = 3m };
        var staff = await w.StaffAsync("STOCK:create");
        using var host = await w.DoorHostAsync(sameKey: true);
        var key = Guid.NewGuid().ToString();

        Assert.Equal((200, false), await SendKeyAsync(host, staff, "/api/stock/transfer", key, body));
        Assert.Equal((200, true), await SendKeyAsync(host, staff, "/api/stock/transfer", key, body));
        Assert.Equal((7m, 3m), (await w.StockOfAsync(item, w.Main), await w.StockOfAsync(item, w.Second)));
        Assert.Equal(400, (await SendKeyAsync(host, staff, "/api/stock/transfer", null, body)).Status);
        Assert.Equal((200, false), await SendKeyAsync(host, staff, "/api/stock/transfer", Guid.NewGuid().ToString(), body));
        Assert.Equal((4m, 6m), (await w.StockOfAsync(item, w.Main), await w.StockOfAsync(item, w.Second)));
    }

    [Fact(DisplayName = "재고 실사(100으로 맞춤)의 답이 끊기고 그 사이 97이 됨 — 같은 키로 다시 보내도 97 그대로, 늘어난 원장 0. 새로 누르면 100으로 맞음")]
    public async Task Adjust_SameKeyAfterSale_NotRestored()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Adjust_SameKeyAfterSale_NotRestored));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 90m);
        var staff = await w.StaffAsync("STOCK:create");
        using var host = await w.DoorHostAsync(sameKey: true);
        Task<(int, bool)> Count(string key, decimal qty) => SendKeyAsync(host, staff, "/api/stock/adjust", key,
            new StockAdjustRequest { ItemId = item, WarehouseId = w.Main, ActualQty = qty, Reason = "실사" });
        Task<long> Rows() => w.Db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM stock_ledger WHERE tenant_id = @T AND item_id = @item", new { w.T, item });
        var key = Guid.NewGuid().ToString();

        Assert.Equal((200, false), await Count(key, 100m));
        Assert.Equal((200, false), await Count(Guid.NewGuid().ToString(), 97m));
        var rows = await Rows();
        Assert.Equal((200, true), await Count(key, 100m));
        Assert.Equal(97m, await w.StockOfAsync(item, w.Main));
        Assert.Equal(rows, await Rows());
        Assert.Equal((200, false), await Count(Guid.NewGuid().ToString(), 100m));
        Assert.Equal(100m, await w.StockOfAsync(item, w.Main));
    }

    [Fact(DisplayName = "BOM 생산 · 해체를 같은 키로 동시에 둘, 끝난 뒤 또 하나 — 한 번만 만들고 한 번만 푼다")]
    public async Task Bom_SameKey_MadeOnce()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Bom_SameKey_MadeOnce));
        if (w is null) return;
        var (material, product, bom) = (await w.ItemAsync(stock: 100m), await w.ItemAsync(), Guid.NewGuid().ToString());
        await w.Db.ExecuteAsync("""
            INSERT INTO bom_headers (bom_id, tenant_id, product_item_id, bom_name, is_active) VALUES (@bom, @T, @product, '시험 BOM', 1);
            INSERT INTO bom_items (bom_item_id, bom_id, tenant_id, material_item_id, qty) VALUES (UUID(), @bom, @T, @material, 2);
            """, new { bom, w.T, product, material });
        var staff = await w.StaffAsync("BOM:create");
        using var host = await w.DoorHostAsync(sameKey: true);

        async Task Three(string url, decimal qty)
        {
            var key = Guid.NewGuid().ToString("N");
            var body = new BomAssembleDto { BomId = bom, ProduceQty = qty };
            var both = await Task.WhenAll(SendKeyAsync(host, staff, url, key, body), SendKeyAsync(host, staff, url, key, body));
            Assert.Equal(new[] { (200, false), (200, true) }, both.OrderBy(x => x.Again));
            Assert.Equal((200, true), await SendKeyAsync(host, staff, url, key, body));
        }

        await Three("/api/bom/assemble", 10m);
        Assert.Equal((80m, 10m), (await w.StockOfAsync(material, w.Main), await w.StockOfAsync(product, w.Main)));
        await Three("/api/bom/disassemble", 4m);
        Assert.Equal((88m, 6m), (await w.StockOfAsync(material, w.Main), await w.StockOfAsync(product, w.Main)));
    }

    [Fact(DisplayName = "생산이 끝난 뒤 부족 알림에서 오류가 남 — 생산은 된 것으로 답한다. 실패라고 하면 다시 눌러 두 번 생산된다")]
    public async Task Bom_AlertFailsAfterCommit_StillDone()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Bom_AlertFailsAfterCommit_StillDone));
        if (w is null) return;
        var (material, product, bom) = (await w.ItemAsync(stock: 100m), await w.ItemAsync(), Guid.NewGuid().ToString());
        await w.Db.ExecuteAsync("""
            INSERT INTO bom_headers (bom_id, tenant_id, product_item_id, bom_name, is_active) VALUES (@bom, @T, @product, '시험 BOM', 1);
            INSERT INTO bom_items (bom_item_id, bom_id, tenant_id, material_item_id, qty) VALUES (UUID(), @bom, @T, @material, 2);
            """, new { bom, w.T, product, material });
        var events = new Mock<IEventPublisher>();
        events.Setup(e => e.PublishAsync(It.IsAny<string>(), It.IsAny<BomAssembledEvent>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("알림 오류"));
        var audit = new Mock<IAuditService>();

        await new BomService(w.Db, events.Object, audit.Object).AssembleAsync(new BomAssembleDto { BomId = bom, ProduceQty = 10m }, w.T, "u");

        events.Verify(e => e.PublishAsync("bom.assembled", It.IsAny<BomAssembledEvent>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Contains(audit.Invocations, i => i.Arguments.Contains("event_failed"));
        Assert.Equal((80m, 10m), (await w.StockOfAsync(material, w.Main), await w.StockOfAsync(product, w.Main)));
    }

    [Theory(DisplayName = "확정이 진행 중인 매입반품을 고치거나 지우면 거절 — 반품 전표와 확정한 수량이 그대로 남음")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PurchaseReturn_ChangeDuringConfirm_Rejected(bool update)
    {
        await using var w = await World.OpenAsync(_fx, nameof(PurchaseReturn_ChangeDuringConfirm_Rejected));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var id = await w.CreateReturnAsync(null, (item, 2m, w.Main));
        var confirm = await w.WithPurchaseAsync(p => p.ConfirmPurchaseReturnAsync(id, w.T, "u"));
        var change = await w.WithPurchaseAsync(p => update
            ? p.UpdatePurchaseReturnAsync(id, w.ReturnUpdateBody((item, 5m, w.Main)), w.T)
            : p.DeletePurchaseReturnAsync(id, w.T));

        var (first, second) = await w.OverlapAsync(w.HoldStock(item), confirm, change);
        Assert.Null(first);
        Assert.NotNull(second);
        Assert.Equal(1, await w.ReturnCountAsync());
        Assert.Equal("confirmed", await w.ReturnStatusAsync(id));
        Assert.Equal(2m, await w.ReturnQtyAsync(id));
        Assert.Equal(98m, await w.StockOfAsync(item, w.Main));
    }

    private static async Task<(int Status, bool Again)> SendKeyAsync(IHost host, string staff, string url, string? key, object body)
    {
        using var client = host.GetTestClient();
        client.DefaultRequestHeaders.Add("X-Staff", staff);
        if (key is not null) client.DefaultRequestHeaders.Add(IdempotencyConstants.HeaderName, key);
        using var res = await client.PostAsync(url, JsonContent.Create(body, body.GetType())).WaitAsync(TimeSpan.FromSeconds(60));
        return ((int)res.StatusCode, res.Headers.Contains("Idempotency-Replayed"));
    }
}
