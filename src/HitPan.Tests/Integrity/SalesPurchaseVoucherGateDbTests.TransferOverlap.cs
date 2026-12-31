using System;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Bom;
using HitPan.Application.DTOs.Stock;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261231 — 재고 이송이 다른 이송 · 판매 · 생산 · 창고 지우기와 겹칠 때. 창고마다 「원장 합 = 창고 재고」를 함께 본다.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Theory(DisplayName = "이송 겹침 — 10개에서 6개씩 두 번이 동시에 오면 하나만 되고 재고 4 · 원장 한 쌍, 진 쪽은 지금 수량을 알려 줌(받는 창고에 재고 줄이 있든 없든)")]
    [InlineData(0)]
    [InlineData(1)]
    public async Task TwoTransfers_Overlap_OnlyOne(int already)
    {
        await using var w = await World.OpenAsync(_fx, nameof(TwoTransfers_Overlap_OnlyOne));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 10m);
        if (already > 0) await w.StockAsync(item, w.Second, already);

        var (a, b) = await w.OverlapAsync(w.HoldStock(item), await w.TransferLaterAsync(item, w.Main, w.Second, 6m), await w.TransferLaterAsync(item, w.Main, w.Second, 6m));

        // 받는 창고에 줄이 없으면 둘이 같은 빈자리를 기다리다 함께 풀려, 어느 쪽이 먼저일지는 정해지지 않는다. 하나만 되는지를 본다.
        Assert.Single(new[] { a, b }, e => e is null);
        Assert.Contains("보내는 창고에 재고가 모자랍니다. 지금 4개", Assert.IsType<InvalidOperationException>(a ?? b).Message);
        await w.AssertStockAsync(item, main: 4m, second: already + 6m);
        Assert.Equal(2L, await w.TransferRowsAsync(item));
    }

    [Fact(DisplayName = "이송 겹침 — 가→나 6과 나→가 3이 동시에 와도 서로 물리지 않고 둘 다 됨, 합 그대로")]
    public async Task OppositeTransfers_Overlap_BothDone()
    {
        await using var w = await World.OpenAsync(_fx, nameof(OppositeTransfers_Overlap_BothDone));
        if (w is null) return;
        var item = await w.TwoWarehouseItemAsync(10m, 10m);

        var (a, b) = await w.OverlapAsync(w.HoldStock(item), await w.TransferLaterAsync(item, w.Main, w.Second, 6m), await w.TransferLaterAsync(item, w.Second, w.Main, 3m));

        Assert.Null(a);
        Assert.Null(b);
        await w.AssertStockAsync(item, main: 7m, second: 13m);
    }

    [Fact(DisplayName = "이송 겹침 — 받는 창고를 지우는 중이면 기다렸다가 거절, 지운 창고에 재고 0")]
    public async Task Transfer_WhileDestinationDeleted_Refused()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Transfer_WhileDestinationDeleted_Refused));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 10m);

        var error = await w.WhileUncommittedAsync(World.CloseWarehouseSql, new { Id = w.Second }, await w.TransferLaterAsync(item, w.Main, w.Second, 6m));

        Assert.Contains("받는 창고가 삭제되었거나 없습니다", Assert.IsType<InvalidOperationException>(error).Message);
        await w.AssertStockAsync(item, main: 10m, second: 0m);
        Assert.Equal(0L, await w.TransferRowsAsync(item));
    }

    [Theory(DisplayName = "이송 겹침 — 판매 6 · 생산 6이 먼저 나가는 중이면 그 뒤 수량(4)을 보고 거절, 이송 때문에 마이너스가 되지 않음")]
    [InlineData("sale")]
    [InlineData("production")]
    public async Task Transfer_AfterOtherOut_Overlap_Refused(string other)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Transfer_AfterOtherOut_Overlap_Refused));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 10m);
        var first = other == "sale"
            ? await w.ConfirmLaterAsync(purchase: false, await w.LinesAsync(purchase: false, (item, 6m, w.Main)))
            : await w.ProduceLaterAsync(item, 6m);

        var (a, b) = await w.OverlapAsync(w.HoldStock(item), first, await w.TransferLaterAsync(item, w.Main, w.Second, 6m));

        Assert.Null(a);
        Assert.Contains("지금 4개", Assert.IsType<InvalidOperationException>(b).Message);
        await w.AssertStockAsync(item, main: 4m, second: 0m);
    }

    [Theory(DisplayName = "해체-31 해체 겹침 — 그 완제품 · 그 자재를 파는 확정과 동시에 와도 서로 물리지 않고 둘 다 됨")]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task Disassemble_WithSaleConfirm_Overlap(bool sellMaterial, bool saleFirst)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Disassemble_WithSaleConfirm_Overlap));
        if (w is null) return;
        var (product, material, disassemble) = await w.AssembledAsync(made: 10m, takeApart: 5m);
        var sold = sellMaterial ? material : product;
        var sale = await w.ConfirmLaterAsync(purchase: false, await w.LinesAsync(purchase: false, (sold, 3m, w.Main)));

        var (first, second) = await w.OverlapAsync(w.HoldStock(sold), saleFirst ? sale : disassemble, saleFirst ? disassemble : sale);

        Assert.Null(first);
        Assert.Null(second);
        await w.AssertStockAsync(product, main: sellMaterial ? 5m : 2m, second: 0m);
        await w.AssertStockAsync(material, main: sellMaterial ? 92m : 95m, second: 0m);   // 100 − 10 + 5
    }

    [Fact(DisplayName = "조립 겹침 — 쓸 창고를 지우는 중이면 기다렸다가 거절, 지운 창고에 완제품 0")]
    public async Task Produce_WhileWarehouseDeleted_Refused()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Produce_WhileWarehouseDeleted_Refused));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 10m);

        var error = await w.WhileUncommittedAsync(World.CloseWarehouseSql, new { Id = w.Main }, await w.ProduceLaterAsync(item, 6m));

        Assert.Equal("조금 전에 지운 창고가 있습니다. 다시 해 주세요.", Assert.IsType<InvalidOperationException>(error).Message);
        await w.AssertStockAsync(item, main: 10m, second: 0m);
    }

    [Theory(DisplayName = "조립 겹침 — BOM · 완제품을 지우는 중이면 기다렸다가 거절, 자재도 완제품도 그대로")]
    [InlineData("UPDATE bom_headers SET is_active = 0 WHERE bom_id = @Bom", "지운 BOM이라 생산할 수 없습니다")]
    [InlineData("UPDATE items SET is_deleted = 1, is_active = 0 WHERE item_id = @Product", "지운 상품이라 생산할 수 없습니다")]
    public async Task Produce_WhileBomOrProductDeleted_Refused(string deleteSql, string expected)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Produce_WhileBomOrProductDeleted_Refused));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 10m);
        var produce = await w.ProduceLaterAsync(item, 6m);
        var (bom, product) = await w.Db.QuerySingleAsync<(string, string)>(
            "SELECT h.bom_id, h.product_item_id FROM bom_headers h JOIN bom_items i ON i.bom_id = h.bom_id WHERE i.material_item_id = @item", new { item });

        var error = await w.WhileUncommittedAsync(deleteSql, new { Bom = bom, Product = product }, produce);

        Assert.Contains(expected, Assert.IsType<InvalidOperationException>(error).Message);
        await w.AssertStockAsync(item, main: 10m, second: 0m);
        await w.AssertStockAsync(product, main: 1m, second: 0m);
    }

    private sealed partial class World
    {
        public const string CloseWarehouseSql = "UPDATE warehouses SET is_active = 0 WHERE warehouse_id = @Id";

        public async Task<Func<Task>> TransferLaterAsync(string item, string from, string to, decimal qty)
        {
            var service = new StockService(null!, null!, await SideAsync(), Mock.Of<IAuditService>());
            return () => service.TransferStockAsync(T, "u", new StockTransferRequest { ItemId = item, FromWarehouseId = from, ToWarehouseId = to, Qty = qty });
        }

        /// <summary>자재 하나로 만드는 제품 1개 생산. 자재가 <paramref name="qty"/>개 든다.</summary>
        public async Task<Func<Task>> ProduceLaterAsync(string material, decimal qty)
        {
            // 제품의 재고 줄을 먼저 둔다. 첫 생산이면 새 줄을 넣는 자리가 자재 줄 바로 앞일 때가 있어(번호가 무작위), 이송과 서로를 기다려 결과가 그때그때 달라진다.
            var (product, bom) = (await ItemAsync(stock: 1m), Guid.NewGuid().ToString());
            await Db.ExecuteAsync("""
                INSERT INTO bom_headers (bom_id, tenant_id, product_item_id, bom_name) VALUES (@B, @T, @P, '시험 BOM');
                INSERT INTO bom_items (bom_item_id, bom_id, tenant_id, seq_no, material_item_id, qty) VALUES (UUID(), @B, @T, 1, @M, @Qty);
                """, new { B = bom, T, P = product, M = material, Qty = qty });
            var service = new BomService(await SideAsync(), Mock.Of<IEventPublisher>(), Mock.Of<IAuditService>());
            return () => service.AssembleAsync(new BomAssembleDto { BomId = bom, ProduceQty = 1m }, T, "u");
        }

        /// <summary>자재 100개에서 제품을 <paramref name="made"/>개 조립해 두고, <paramref name="takeApart"/>개를 푸는 일을 준비한다.</summary>
        public async Task<(string Product, string Material, Func<Task> Disassemble)> AssembledAsync(decimal made, decimal takeApart)
        {
            var (product, material, bom) = (await ItemAsync(), await ItemAsync(stock: 100m), Guid.NewGuid().ToString());
            await Db.ExecuteAsync("""
                UPDATE items SET purchase_price = 100 WHERE item_id = @M;
                INSERT INTO bom_headers (bom_id, tenant_id, product_item_id, bom_name) VALUES (@B, @T, @P, '시험 BOM');
                INSERT INTO bom_items (bom_item_id, bom_id, tenant_id, seq_no, material_item_id, qty) VALUES (UUID(), @B, @T, 1, @M, 1);
                """, new { B = bom, T, P = product, M = material });
            var service = new BomService(await SideAsync(), Mock.Of<IEventPublisher>(), Mock.Of<IAuditService>());
            await service.AssembleAsync(new BomAssembleDto { BomId = bom, ProduceQty = made }, T, "u");
            return (product, material, () => service.DisassembleAsync(new BomAssembleDto { BomId = bom, ProduceQty = takeApart }, T, "u"));
        }

        public Task<long> TransferRowsAsync(string item) => Db.ExecuteScalarAsync<long>(
            "SELECT COUNT(*) FROM stock_ledger WHERE tenant_id = @T AND item_id = @Item AND source_type = 'transfer'", new { T, Item = item });
    }
}
