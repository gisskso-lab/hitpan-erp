using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Bom;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20270101 — BOM 저장은 모두 되거나 하나도 안 된다. 저장하는 도중에 읽어도 반쪽이 안 보이고, 한 완제품의 기본 BOM은 하나다.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Theory(DisplayName = "BOM 새 저장이 둘째 줄에서 실패 — 새 상품 · 머리 · 줄이 남지 않고 다른 BOM의 기본 표시 그대로, 이어서 바르게 저장하면 됨")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BomCreate_FailsMidway_LeavesNothing(bool newProduct)
    {
        await using var w = await World.OpenAsync(_fx, nameof(BomCreate_FailsMidway_LeavesNothing));
        if (w is null) return;
        var (product, mine) = (await w.ItemAsync(), await w.PricedItemAsync(100m));
        await w.Bom.CreateAsync(World.BomBody(product, (mine, 2m)), w.T);
        var body = World.BomBody(newProduct ? "" : product, (mine, 1m), (mine, 3m));
        body.Items[1].Unit = World.TooLongUnit;
        var before = await w.BomBooksAsync();
        var bom = w.Bom;

        await Assert.ThrowsAsync<MySqlException>(() => bom.CreateAsync(body, w.T));
        Assert.Equal(before, await w.BomBooksAsync());

        body.Items[1].Unit = "EA";
        Assert.Equal(400m, (await bom.GetAsync(await bom.CreateAsync(body, w.T), w.T))!.TotalCost);
    }

    [Fact(DisplayName = "BOM 고쳐 저장이 둘째 줄에서 실패 — 이름 · 줄 · 원가 그대로, 이어서 바르게 저장하면 됨")]
    public async Task BomUpdate_FailsMidway_KeepsOld()
    {
        await using var w = await World.OpenAsync(_fx, nameof(BomUpdate_FailsMidway_KeepsOld));
        if (w is null) return;
        var (product, mine) = (await w.ItemAsync(), await w.PricedItemAsync(100m));
        var bom = w.Bom;
        var id = await bom.CreateAsync(World.BomBody(product, (mine, 2m), (mine, 1m)), w.T);
        var body = World.BomBody(product, (mine, 4m), (mine, 5m));
        (body.BomName, body.Items[1].Unit) = ("고친 이름", World.TooLongUnit);
        var before = await w.BomBooksAsync();

        await Assert.ThrowsAsync<MySqlException>(() => bom.UpdateAsync(id, body, w.T));
        Assert.Equal(before, await w.BomBooksAsync());

        body.Items[1].Unit = "EA";
        await bom.UpdateAsync(id, body, w.T);
        Assert.Equal(("고친 이름", 900m), ((await bom.GetAsync(id, w.T))!.BomName, await w.CostAsync(product)));
    }

    [Fact(DisplayName = "BOM을 고쳐 저장하는 도중에 읽음 — 옛 줄과 옛 이름이 보이고, 끝난 뒤에는 새 것이 보임")]
    public async Task BomUpdate_WhileReading_ShowsOld()
    {
        await using var w = await World.OpenAsync(_fx, nameof(BomUpdate_WhileReading_ShowsOld));
        if (w is null) return;
        var (product, mine) = (await w.ItemAsync(), await w.PricedItemAsync(100m));
        var id = await w.Bom.CreateAsync(World.BomBody(product, (mine, 2m), (mine, 1m)), w.T);
        var body = World.BomBody(product, (mine, 7m));
        body.BomName = "고친 이름";

        var during = await w.ReadBomWhileSavingAsync(id, product, body);

        Assert.Equal(("시험 BOM", "2|1"), (during.BomName, string.Join("|", during.Items.Select(i => $"{i.Qty:0}"))));
        var after = (await w.Bom.GetAsync(id, w.T))!;
        Assert.Equal(("고친 이름", 7m), (after.BomName, Assert.Single(after.Items).Qty));
    }

    [Theory(DisplayName = "BOM을 기본으로 고쳐 저장 — 그 완제품의 기본은 하나, 다른 완제품의 기본은 그대로(요청에 다른 완제품을 적어도)")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BomUpdate_SetDefault_OnlyOne(bool otherProductInBody)
    {
        await using var w = await World.OpenAsync(_fx, nameof(BomUpdate_SetDefault_OnlyOne));
        if (w is null) return;
        var (product, other, mine) = (await w.ItemAsync(), await w.ItemAsync(), await w.PricedItemAsync(100m));
        var first = await w.Bom.CreateAsync(World.BomBody(product, (mine, 1m)), w.T);
        var elsewhere = await w.Bom.CreateAsync(World.BomBody(other, (mine, 1m)), w.T);
        var body = World.BomBody(product, (mine, 2m));
        body.IsDefault = false;
        var second = await w.Bom.CreateAsync(body, w.T);
        Assert.Equal(new[] { first }, await w.DefaultBomsAsync(product));

        await w.Bom.UpdateAsync(second, body, w.T);   // 기본이 아닌 채로 고치면 남의 표시를 안 건드린다
        Assert.Equal(new[] { first }, await w.DefaultBomsAsync(product));

        body.IsDefault = true;
        if (otherProductInBody) body.ProductItemId = other;
        await w.Bom.UpdateAsync(second, body, w.T);

        Assert.Equal(new[] { second }, await w.DefaultBomsAsync(product));
        Assert.Equal(new[] { elsewhere }, await w.DefaultBomsAsync(other));
    }

    [Theory(DisplayName = "지운 BOM을 열어 둔 창에서 고쳐 저장 — 거절하고, 살아 있는 BOM의 기본 표시 · 지운 BOM의 이름과 줄 · 원가 그대로")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BomUpdate_Deleted_Refused(bool asDefault)
    {
        await using var w = await World.OpenAsync(_fx, nameof(BomUpdate_Deleted_Refused));
        if (w is null) return;
        var (product, mine) = (await w.ItemAsync(), await w.PricedItemAsync(100m));
        var alive = await w.Bom.CreateAsync(World.BomBody(product, (mine, 1m)), w.T);
        var body = World.BomBody(product, (mine, 2m));
        body.IsDefault = false;
        var gone = await w.Bom.CreateAsync(body, w.T);
        await w.Bom.DeleteAsync(gone, w.T);
        var before = await w.BomBooksAsync();

        (body.IsDefault, body.Items[0].Qty) = (asDefault, 9m);
        var error = await Record.ExceptionAsync(() => w.Bom.UpdateAsync(gone, body, w.T));

        Assert.Equal(new[] { alive }, await w.DefaultBomsAsync(product));
        Assert.Equal(before, await w.BomBooksAsync());
        Assert.Equal("BOM을 찾을 수 없습니다.", Assert.IsType<InvalidOperationException>(error).Message);
    }

    [Theory(DisplayName = "우리 회사에 없는 BOM을 고쳐 저장 — 「BOM을 찾을 수 없습니다.」 하고 줄이 안 생김")]
    [InlineData(OtherWh)]
    [InlineData(MissingWh)]
    public async Task BomUpdate_NotOurs_Refused(string kind)
    {
        await using var w = await World.OpenAsync(_fx, nameof(BomUpdate_NotOurs_Refused));
        if (w is null) return;
        var (product, mine, id) = (await w.ItemAsync(), await w.PricedItemAsync(100m), Guid.NewGuid().ToString());
        if (kind == OtherWh)
            await w.Db.ExecuteAsync("INSERT INTO bom_headers (bom_id, tenant_id, product_item_id, bom_name) VALUES (@id, UUID(), @product, '남의 BOM')", new { id, product });

        var error = await Record.ExceptionAsync(() => w.Bom.UpdateAsync(id, World.BomBody(product, (mine, 1m)), w.T));

        Assert.Equal(0, await w.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM bom_items WHERE bom_id = @id", new { id }));
        Assert.Equal("BOM을 찾을 수 없습니다.", Assert.IsType<InvalidOperationException>(error).Message);
    }

    [Fact(DisplayName = "자재가 없는 BOM 조립 — 거절하고 완제품 · 원장 · 분개 그대로")]
    public async Task BomAssemble_NoMaterial_Refused()
    {
        await using var w = await World.OpenAsync(_fx, nameof(BomAssemble_NoMaterial_Refused));
        if (w is null) return;
        var (product, mine) = (await w.ItemAsync(), await w.PricedItemAsync(100m));
        var id = await w.Bom.CreateAsync(World.BomBody(product, (mine, 2m)), w.T);
        await w.Db.ExecuteAsync("DELETE FROM bom_items WHERE bom_id = @id", new { id });
        var before = await w.FootprintAsync();

        var error = await Record.ExceptionAsync(() => w.Bom.AssembleAsync(new BomAssembleDto { BomId = id, ProduceQty = 3m }, w.T, "u"));

        Assert.Equal((0m, 0), (await w.StockOfAsync(product, w.Main), await w.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM stock_ledger WHERE tenant_id = @T", new { w.T })));
        Assert.Equal("자재가 없는 BOM은 생산할 수 없습니다. BOM에 자재를 넣어 주세요.", Assert.IsType<InvalidOperationException>(error).Message);
        Assert.Equal(before, await w.FootprintAsync());
    }

    [Theory(DisplayName = "생산할 때의 자동발주 후보 — 생산 창이 모자란다고 보여 준 자재와 같다. 넉넉하면 안전재고 이하여도, 자동 매입확정을 꺼 두었어도 안 들어간다")]
    [InlineData(1, 1)]
    [InlineData(10, 1)]   // 넉넉한 둘은 딱 맞는다
    [InlineData(11, 3)]   // 셋 다 모자란다
    public async Task ProduceCandidates_OnlyShortMaterials(int produceQty, int expected)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ProduceCandidates_OnlyShortMaterials));
        if (w is null) return;
        var names = new Dictionary<string, string>
        {
            [await w.AutoOrderItemAsync("material", stock: 2m, safety: 0m, autoReceive: true)] = "모자란 자재",
            [await w.AutoOrderItemAsync("semi_finished", stock: 10m, safety: 20m, autoReceive: true)] = "넉넉한 반제품",
            [await w.AutoOrderItemAsync("material", stock: 10m, safety: 20m, autoReceive: false)] = "넉넉하고 스위치를 끈 자재",
        };
        var id = await w.Bom.CreateAsync(World.BomBody(await w.ItemAsync(), names.Select(n => (n.Key, n.Value == "모자란 자재" ? 5m : 1m)).ToArray()), w.T);

        var got = await w.Bom.GetAssembleAutoOrderCandidatesAsync(id, w.T, produceQty);

        var shown = (await w.Bom.CheckAssembleAsync(id, produceQty, w.T)).Materials.Where(m => !m.IsEnough).ToDictionary(m => names[m.ItemId], m => m.ShortageQty);
        Assert.Equal(expected, shown.Count);
        Assert.Equal(shown.OrderBy(x => x.Key), got.ToDictionary(c => names[c.ItemId], c => c.SuggestedOrderQty).OrderBy(x => x.Key));
    }

    private sealed partial class World
    {
        /// <summary>단위 칸(20자)을 넘는 값 — 그 줄의 저장이 DB 에서 실패한다.</summary>
        public static readonly string TooLongUnit = new('가', 21);

        /// <summary>완제품 줄을 쥐어 저장을 원가 적는 자리에서 멈추고, 그때 BOM 을 읽은 뒤 놓아 저장을 끝낸다.</summary>
        public async Task<BomDetailDto> ReadBomWhileSavingAsync(string id, string product, CreateBomDto body)
        {
            var service = new BomService(await SideAsync(), Mock.Of<IEventPublisher>(), Mock.Of<IAuditService>());
            var gate = await SideAsync();
            await using var tx = await gate.BeginTransactionAsync();
            Assert.NotNull(await gate.ExecuteScalarAsync<string?>("SELECT item_id FROM items WHERE item_id = @product FOR UPDATE", new { product }, tx));
            var save = Record.ExceptionAsync(() => service.UpdateAsync(id, body, T));
            await WaitBlockedAsync(1, save);
            var during = (await Bom.GetAsync(id, T))!;
            await tx.CommitAsync();
            Assert.Null(await save);
            return during;
        }

        public async Task<string> AutoOrderItemAsync(string type, decimal stock, decimal safety, bool autoReceive)
        {
            var id = await CommonJournalGateTests.InsertItemAsync(Db, T, type);
            await StockAsync(id, Main, stock);
            await Db.ExecuteAsync("""
                UPDATE items SET auto_order_enabled = 1, auto_order_partner_id = @Partner, auto_order_qty = 1, auto_receive_on_order = @autoReceive, safety_stock = @safety WHERE item_id = @id
                """, new { Partner, autoReceive, safety, id });
            return id;
        }

        public async Task<string[]> DefaultBomsAsync(string product) => (await Db.QueryAsync<string>(
            "SELECT bom_id FROM bom_headers WHERE tenant_id = @T AND product_item_id = @product AND is_default = 1", new { T, product })).ToArray();
    }
}
