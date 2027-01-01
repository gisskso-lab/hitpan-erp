using System;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261231 — 반품 줄과 거래명세서 묶음 등록의 창고 확인. 반품은 우리 회사 창고인지만 본다(지운 창고도 된다).</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    private const string OtherWh = "other", MissingWh = "missing", PaddedWh = "padded";

    [Theory(DisplayName = "반품 줄의 창고 확인 — 저장 · 고쳐 저장: 등록되지 않은 창고면 거절하고 아무것도 바뀌지 않음")]
    [InlineData(true, false, OtherWh)]
    [InlineData(true, true, OtherWh)]
    [InlineData(false, false, OtherWh)]
    [InlineData(false, true, OtherWh)]
    [InlineData(true, false, MissingWh)]
    [InlineData(true, true, MissingWh)]
    [InlineData(false, false, MissingWh)]
    [InlineData(false, true, MissingWh)]
    [InlineData(true, false, PaddedWh)]
    [InlineData(false, false, PaddedWh)]
    public async Task ReturnSave_WarehouseCheck_Refused(bool purchase, bool update, string kind)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ReturnSave_WarehouseCheck_Refused));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var bad = await w.UnlistedWarehouseAsync(kind);
        var id = update ? await w.SaveReturnAsync(purchase, null, (item, 2m, w.Main, false)) : null;
        var before = await w.ReturnLinesAsync();

        var error = await Rejects(() => w.SaveReturnAsync(purchase, id, (item, 1m, w.Main, false), (item, 3m, bad, false)));

        Assert.Equal(WarehouseTenantGuard.NotThisTenantMessage, error.Message);
        Assert.Equal(before, await w.ReturnLinesAsync());
    }

    // 판매반품 줄은 표의 외래키 때문에 없는 창고 번호로는 저장될 수 없어, 그 초안의 확정은 매입반품만 본다.
    [Theory(DisplayName = "반품 줄의 창고 확인 — 확정: 이미 저장된 초안도 거절하고 초안 · 재고 · 원장 · 분개 · 잔액 그대로. 음수 재고를 허용한 회사도 같음")]
    [InlineData(true, OtherWh, false)]
    [InlineData(true, OtherWh, true)]
    [InlineData(true, MissingWh, true)]
    [InlineData(true, PaddedWh, true)]
    [InlineData(false, OtherWh, false)]
    public async Task ReturnConfirm_WarehouseCheck_Refused(bool purchase, string kind, bool allowNegative)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ReturnConfirm_WarehouseCheck_Refused));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        if (allowNegative) await w.AllowNegativeStockAsync();
        var bad = await w.UnlistedWarehouseAsync(kind);
        var id = await w.SaveReturnAsync(purchase, null, (item, 1m, w.Main, false), (item, 3m, w.Second, false));
        await w.MoveReturnLinesAsync(purchase, id, w.Second, bad);
        var before = await w.FootprintAsync();

        var error = await Rejects(() => w.ConfirmReturnAsync(purchase, id));

        Assert.Equal(WarehouseTenantGuard.NotThisTenantMessage, error.Message);
        await w.AssertReturnUntouchedAsync(purchase, id, before, bad);
    }

    [Theory(DisplayName = "반품 줄의 창고 확인 — 재고에 안 적히는 파손 줄도 저장 · 고쳐 저장 · 확정에서 같이 봄")]
    [InlineData("save")]
    [InlineData("update")]
    [InlineData("confirm")]
    public async Task SalesReturnLoss_WarehouseCheck_Refused(string door)
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesReturnLoss_WarehouseCheck_Refused));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var bad = await w.OtherCompanyWarehouseAsync();
        var id = door == "save" ? null : await w.SaveReturnAsync(purchase: false, null, (item, 3m, w.Second, true));
        if (door == "confirm") await w.MoveReturnLinesAsync(purchase: false, id!, w.Second, bad);
        var (lines, before) = (await w.ReturnLinesAsync(), await w.FootprintAsync());

        var error = await Rejects(() => door == "confirm"
            ? w.ConfirmReturnAsync(purchase: false, id!)
            : w.SaveReturnAsync(purchase: false, id, (item, 3m, bad, true)));

        Assert.Equal(WarehouseTenantGuard.NotThisTenantMessage, error.Message);
        Assert.Equal(lines, await w.ReturnLinesAsync());
        if (id is null) Assert.Equal(before, await w.FootprintAsync());
        else await w.AssertReturnUntouchedAsync(purchase: false, id, before, bad);
    }

    [Theory(DisplayName = "지운 창고의 반품 — 저장 · 고쳐 저장 · 확정 모두 되고 그 창고 재고가 바뀜")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Return_DeletedWarehouse_AllDoorsWork(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Return_DeletedWarehouse_AllDoorsWork));
        if (w is null) return;
        var item = await w.TwoWarehouseItemAsync(10m, 10m);
        await w.CloseWarehouseAsync(w.Second);

        var id = await w.SaveReturnAsync(purchase, null, (item, 1m, w.Second, false));
        await w.SaveReturnAsync(purchase, id, (item, 3m, w.Second, false));
        await w.ConfirmReturnAsync(purchase, id);

        await w.AssertStockAsync(item, main: 10m, second: purchase ? 7m : 13m);
    }

    [Theory(DisplayName = "창고가 빈 반품 — 저장 · 고쳐 저장 · 확정 모두 되고 기본 창고 재고가 바뀜(빈칸만 온 것도 빈 것으로 봄)")]
    [InlineData(true, null)]
    [InlineData(true, "")]
    [InlineData(true, "  ")]
    [InlineData(false, null)]
    [InlineData(false, "")]
    [InlineData(false, "  ")]
    public async Task Return_EmptyWarehouse_GoesToDefault(bool purchase, string? empty)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Return_EmptyWarehouse_GoesToDefault));
        if (w is null) return;
        var item = await w.TwoWarehouseItemAsync(10m, 10m);

        var id = await w.SaveReturnAsync(purchase, null, (item, 1m, empty, false));
        await w.SaveReturnAsync(purchase, id, (item, 3m, empty, false));
        await w.ConfirmReturnAsync(purchase, id);

        await w.AssertStockAsync(item, main: purchase ? 7m : 13m, second: 10m);
        Assert.Equal(w.Main, await w.Db.ExecuteScalarAsync<string>("SELECT GROUP_CONCAT(warehouse_id) FROM stock_ledger WHERE source_id = @Id", new { Id = id }));
    }

    [Fact(DisplayName = "창고 칸에 빈칸만 적힌 매입반품 초안의 확정 — 기본 창고 재고가 바뀜")]
    public async Task ReturnConfirm_BlankWarehouseDraft_GoesToDefault()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ReturnConfirm_BlankWarehouseDraft_GoesToDefault));
        if (w is null) return;
        var item = await w.TwoWarehouseItemAsync(10m, 10m);
        await w.AllowNegativeStockAsync();
        var id = await w.SaveReturnAsync(purchase: true, null, (item, 3m, w.Second, false));
        await w.MoveReturnLinesAsync(purchase: true, id, w.Second, "  ");

        await w.ConfirmReturnAsync(purchase: true, id);

        await w.AssertStockAsync(item, main: 7m, second: 10m);
    }

    [Theory(DisplayName = "매입에서 전환한 반품 — 창고가 지워졌어도 고쳐 저장 · 확정이 됨")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConvertedReturn_DeletedWarehouse_Works(bool edit)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertedReturn_DeletedWarehouse_Works));
        if (w is null) return;
        var item = await w.TwoWarehouseItemAsync(10m, 10m);
        var receipt = await w.ConfirmedReceiptAsync(item, 4m, w.Second);
        await w.CloseWarehouseAsync(w.Second);

        var (id, _) = await w.Purchase.ConvertReceiptToReturnAsync(receipt, w.T);
        if (edit) await w.SaveReturnAsync(purchase: true, id, (item, 3m, w.Second, false));
        await w.ConfirmReturnAsync(purchase: true, id);

        await w.AssertStockAsync(item, main: 10m, second: edit ? 7m : 6m);
    }

    [Theory(DisplayName = "거래명세서 묶음 등록의 창고 확인 — 한 장이라도 지운 창고 · 등록되지 않은 창고면 한 장도 저장하지 않음")]
    [InlineData("deleted", true)]
    [InlineData("deleted", false)]
    [InlineData(OtherWh, true)]
    [InlineData(OtherWh, false)]
    [InlineData(MissingWh, false)]
    [InlineData(PaddedWh, false)]
    public async Task Batch_WarehouseCheck_AllRolledBack(string kind, bool badFirst)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Batch_WarehouseCheck_AllRolledBack));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var deleted = kind == "deleted";
        var bad = w.BatchBody(Day, item, item);
        bad.Items[1].WarehouseId = deleted ? w.Second : await w.UnlistedWarehouseAsync(kind);
        if (deleted) await w.CloseWarehouseAsync(w.Second);
        var good = w.BatchBody(Day, item);
        var (lines, before) = (await w.VoucherLinesAsync(), await w.FootprintAsync());

        var results = await w.Batch.SaveBatchAsync(badFirst ? new() { bad, good } : new() { good, bad });

        var expected = deleted
            ? "「둘째 창고」은(는) 지워진 창고입니다. 그 줄의 창고를 다시 고른 뒤 저장해 주세요."
            : WarehouseTenantGuard.NotThisTenantMessage;
        Assert.Equal(2, results.Count);
        Assert.All(results, r => Assert.Equal((false, expected), (r.Success, r.ErrorMessage)));
        Assert.Equal(lines, await w.VoucherLinesAsync());
        Assert.Equal(before, await w.FootprintAsync());
    }

    [Fact(DisplayName = "거래명세서 묶음 등록 — 쓰는 창고는 그대로, 빈 창고는 쓰는 창고로 채워 저장됨")]
    public async Task Batch_OpenAndEmptyWarehouse_Saved()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Batch_OpenAndEmptyWarehouse_Saved));
        if (w is null) return;
        var item = await w.ItemAsync();
        await w.CloseWarehouseAsync(w.Second);
        var body = w.BatchBody(Day, item, item);
        body.Items[1].WarehouseId = "";

        var saved = Assert.Single(await w.Batch.SaveBatchAsync(new() { body }));

        Assert.True(saved.Success, saved.ErrorMessage);
        Assert.Equal(new[] { w.Main, w.Main }, (await w.Db.QueryAsync<string>(
            "SELECT warehouse_id FROM sales_delivery_items WHERE delivery_id = @Id", new { Id = saved.DeliveryId })).ToArray());
    }

    private sealed partial class World
    {
        public async Task<string> UnlistedWarehouseAsync(string kind) => kind switch
        {
            OtherWh => await OtherCompanyWarehouseAsync(),
            PaddedWh => await PaddedWarehouseAsync(),
            _ => Guid.NewGuid().ToString(),
        };

        /// <summary>우리 회사 창고 번호 앞에 빈칸이 붙은 것. 화면이 만드는 번호는 32자라 칸(36자)에 들어간다.</summary>
        private async Task<string> PaddedWarehouseAsync()
        {
            var id = Guid.NewGuid().ToString("N");
            await Db.ExecuteAsync("""
                INSERT INTO warehouses (warehouse_id, tenant_id, wh_code, wh_name, wh_type, is_active, created_at, updated_at)
                VALUES (@Id, @T, 'W3', '셋째 창고', 'main', 1, NOW(6), NOW(6))
                """, new { Id = id, T });
            return " " + id;
        }

        /// <summary>반품 초안을 저장한다. 번호를 주면 그 초안을 고쳐 저장한다. 원 전표는 없다.</summary>
        public async Task<string> SaveReturnAsync(bool purchase, string? id, params (string Item, decimal Qty, string? Wh, bool Loss)[] lines)
        {
            if (purchase)
            {
                var items = lines.Select(l => (l.Item, l.Qty, l.Wh!)).ToArray();
                if (id is null) return await CreateReturnAsync(null, items);
                await Purchase.UpdatePurchaseReturnAsync(id, ReturnUpdateBody(items), T);
                return id;
            }

            var body = SalesReturnBody(null, lines.Select(l => (l.Item, (string?)null, l.Qty, l.Loss)).ToArray());
            for (var i = 0; i < lines.Length; i++) body.Items[i].WarehouseId = lines[i].Wh;
            if (id is null) return (await Sales.CreateSalesReturnAsync(body, T)).ReturnId;
            await Sales.UpdateSalesReturnAsync(id, new UpdateSalesReturnRequest { PartnerId = Partner, ReturnDate = Day, Items = body.Items }, T);
            return id;
        }

        /// <summary>확인이 없던 때 저장된 초안을 흉내 낸다.</summary>
        public async Task MoveReturnLinesAsync(bool purchase, string id, string from, string to)
            => Assert.Equal(1, await Db.ExecuteAsync(
                $"UPDATE {(purchase ? "purchase_return_items" : "sales_return_items")} SET warehouse_id = @To WHERE return_id = @Id AND warehouse_id = @From",
                new { Id = id, From = from, To = to }));

        public async Task AssertReturnUntouchedAsync(bool purchase, string id, string? before, string warehouse)
        {
            Assert.Equal("draft", purchase ? await ReturnStatusAsync(id) : await SalesReturnStatusAsync(id));
            Assert.Equal(before, await FootprintAsync());
            Assert.Equal(0, await LedgerCountAsync(id));
            Assert.Equal(0, await Db.ExecuteScalarAsync<int>("""
                SELECT (SELECT COUNT(*) FROM stock_ledger WHERE warehouse_id = @Wh) + (SELECT COUNT(*) FROM item_stock WHERE warehouse_id = @Wh)
                """, new { Wh = warehouse }));
        }

        /// <summary>반품 머리와 줄을 한 줄로 — 거절된 저장이 아무것도 남기지 않았는지 본다.</summary>
        public Task<string?> ReturnLinesAsync() => Db.ExecuteScalarAsync<string?>("""
            SELECT CONCAT_WS('|',
                (SELECT GROUP_CONCAT(return_id, status, total_amount ORDER BY return_id) FROM purchase_returns WHERE tenant_id = @T),
                (SELECT GROUP_CONCAT(return_id, status, total_amount ORDER BY return_id) FROM sales_returns WHERE tenant_id = @T),
                (SELECT GROUP_CONCAT(return_item_id, warehouse_id, qty ORDER BY return_item_id) FROM purchase_return_items WHERE tenant_id = @T),
                (SELECT GROUP_CONCAT(return_item_id, warehouse_id, qty ORDER BY return_item_id) FROM sales_return_items WHERE tenant_id = @T))
            """, new { T });
    }
}
