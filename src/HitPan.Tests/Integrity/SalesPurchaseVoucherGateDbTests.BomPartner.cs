using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.DTOs.Bom;
using HitPan.Application.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20270101 — BOM 저장의 완제품 · 자재 확인과 현금출납장의 업체 확인. 등록되지 않은 것은 거절하고, 지운 것은 계속 된다.
/// 이미 저장돼 있던 잘못된 줄은 목록에 남되 이름과 단가가 나오지 않는다.
/// </summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Theory(DisplayName = "BOM 저장의 상품 확인 — 새로 · 고쳐 저장: 완제품이나 자재가 등록되지 않은 상품이면 거절하고 BOM · 새 상품 · 원가 그대로")]
    [InlineData(false, "material", OtherWh)]
    [InlineData(false, "material", MissingWh)]
    [InlineData(false, "product", OtherWh)]
    [InlineData(false, "product", MissingWh)]
    [InlineData(false, "new product", OtherWh)]
    [InlineData(false, "new product", MissingWh)]
    [InlineData(true, "material", OtherWh)]
    [InlineData(true, "material", MissingWh)]
    [InlineData(true, "product", OtherWh)]
    [InlineData(true, "product", MissingWh)]
    public async Task BomSave_UnlistedItem_Refused(bool update, string where, string kind)
    {
        await using var w = await World.OpenAsync(_fx, nameof(BomSave_UnlistedItem_Refused));
        if (w is null) return;
        var (product, mine) = (await w.ItemAsync(), await w.PricedItemAsync(100m));
        var bad = kind == OtherWh ? await w.UnlistedItemAsync(9_000m) : Guid.NewGuid().ToString();
        var id = update ? await w.Bom.CreateAsync(World.BomBody(product, (mine, 2m)), w.T) : null;
        var body = where == "material"
            ? World.BomBody(product, (mine, 1m), (bad, 1m))
            : World.BomBody(where == "product" ? bad : "", (mine, 1m), (where == "product" ? mine : bad, 3m));
        var before = await w.BomBooksAsync();

        var error = await Rejects(() => id is null ? w.Bom.CreateAsync(body, w.T) : w.Bom.UpdateAsync(id, body, w.T));

        Assert.Equal(ItemTenantGuard.NotThisTenantItemMessage, error.Message);
        Assert.Equal(before, await w.BomBooksAsync());
    }

    [Fact(DisplayName = "우리 상품과 지운 자재 · 지운 완제품의 BOM — 새로 · 고쳐 저장이 되고 원가도 그대로 셈함")]
    public async Task BomSave_DeletedItem_Saved()
    {
        await using var w = await World.OpenAsync(_fx, nameof(BomSave_DeletedItem_Saved));
        if (w is null) return;
        var (product, mine, gone) = (await w.ItemAsync(), await w.PricedItemAsync(100m), await w.PricedItemAsync(50m));
        await w.DeleteItemAsync(gone);
        await w.DeleteItemAsync(product);

        var id = await w.Bom.CreateAsync(World.BomBody(product, (mine, 1m), (gone, 1m)), w.T);
        await w.Bom.UpdateAsync(id, World.BomBody(product, (mine, 2m), (gone, 3m)), w.T);

        Assert.Equal(350m, (await w.Bom.GetAsync(id, w.T))!.TotalCost);
        Assert.Equal(350m, await w.CostAsync(product));
    }

    [Fact(DisplayName = "완제품 이름만 적은 새 BOM — 새 상품이 하나 생기고 저장됨")]
    public async Task BomSave_NewProductName_Saved()
    {
        await using var w = await World.OpenAsync(_fx, nameof(BomSave_NewProductName_Saved));
        if (w is null) return;
        var mine = await w.PricedItemAsync(100m);

        var id = await w.Bom.CreateAsync(World.BomBody("", (mine, 2m)), w.T);

        var saved = (await w.Bom.GetAsync(id, w.T))!;
        Assert.Equal(("새 완제품", 200m), (saved.ProductItemName, saved.TotalCost));
        Assert.Equal(200m, await w.CostAsync(saved.ProductItemId));
    }

    [Fact(DisplayName = "이미 저장돼 있던 잘못된 BOM 줄 — 목록 · 상세의 줄 수는 그대로, 이름과 단가는 안 나오고 원가에도 안 들어감")]
    public async Task Bom_UnlistedLine_NoNameNoPrice()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Bom_UnlistedLine_NoNameNoPrice));
        if (w is null) return;
        var (product, mine, bad) = (await w.ItemAsync(), await w.PricedItemAsync(100m), await w.UnlistedItemAsync(9_000m));
        var id = await w.Bom.CreateAsync(World.BomBody(product, (mine, 2m), (mine, 1m)), w.T);
        await w.Db.ExecuteAsync("UPDATE bom_items SET material_item_id = @bad WHERE bom_id = @id AND seq_no = 2", new { bad, id });
        var badProduct = Guid.NewGuid().ToString();
        await w.Db.ExecuteAsync("INSERT INTO bom_headers (bom_id, tenant_id, product_item_id, bom_name) VALUES (@badProduct, @T, @bad, '잘못된 완제품 BOM')", new { badProduct, w.T, bad });

        var list = await w.Bom.GetListAsync(w.T);
        Assert.Equal(2, list.Count);
        Assert.Equal((2, 200m), (list.Single(b => b.BomId == id).MaterialCount, list.Single(b => b.BomId == id).TotalCost));
        Assert.True(string.IsNullOrEmpty(list.Single(b => b.BomId == badProduct).ProductItemName));

        var detail = (await w.Bom.GetAsync(id, w.T))!;
        Assert.Equal((2, 200m), (detail.Items.Count, detail.TotalCost));
        var line = detail.Items.Single(i => i.MaterialItemId == bad);
        Assert.True(string.IsNullOrEmpty(line.MaterialItemName));
        Assert.Equal(0m, line.UnitCost);
        Assert.True(string.IsNullOrEmpty((await w.Bom.GetAsync(badProduct, w.T))!.ProductItemName));

        await w.Bom.RecalculateBomsUsingMaterialAsync(mine, w.T);
        Assert.Equal(200m, await w.CostAsync(product));
    }

    [Fact(DisplayName = "이미 저장돼 있던 잘못된 BOM 줄 — 조립해도 그 단가가 생산 원가에 안 들어감")]
    public async Task BomAssemble_UnlistedLine_NoPrice()
    {
        await using var w = await World.OpenAsync(_fx, nameof(BomAssemble_UnlistedLine_NoPrice));
        if (w is null) return;
        var (product, mine, bad) = (await w.ItemAsync(), await w.PricedItemAsync(100m), await w.UnlistedItemAsync(9_000m));
        var id = await w.Bom.CreateAsync(World.BomBody(product, (mine, 2m), (mine, 1m)), w.T);
        await w.Db.ExecuteAsync("UPDATE bom_items SET material_item_id = @bad WHERE bom_id = @id AND seq_no = 2", new { bad, id });
        await w.StockAsync(mine, w.Main, 10m);
        await w.StockAsync(bad, w.Main, 10m);

        await w.Bom.AssembleAsync(new BomAssembleDto { BomId = id, ProduceQty = 1m }, w.T, "u");

        Assert.Equal(200m, await w.Db.ExecuteScalarAsync<decimal>(
            "SELECT supply_amount FROM stock_ledger WHERE tenant_id = @T AND item_id = @product AND source_type = 'bom_production' AND move_type = 'in'", new { w.T, product }));
    }

    [Theory(DisplayName = "현금출납장의 업체 확인 — 등록되지 않은 업체면 거절하고 출납 줄 · 분개 그대로")]
    [InlineData(OtherWh, "income")]
    [InlineData(OtherWh, "expense")]
    [InlineData(MissingWh, "income")]
    [InlineData(MissingWh, "expense")]
    public async Task Cashbook_UnlistedPartner_Refused(string kind, string type)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Cashbook_UnlistedPartner_Refused));
        if (w is null) return;
        await w.CashAsync(type, w.Partner, 500m);
        var bad = await w.UnlistedPartnerAsync(kind);
        var before = await w.CashBooksAsync();

        var error = await Rejects(() => w.CashAsync(type, bad, 300m));

        Assert.Equal(PartnerTenantGuard.NotThisTenantPartnerMessage, error.Message);
        Assert.Equal(before, await w.CashBooksAsync());
    }

    [Theory(DisplayName = "현금출납장 — 업체를 비우거나 지운 업체를 골라도 적히고 목록에 나옴")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("deleted")]
    public async Task Cashbook_EmptyOrDeletedPartner_Saved(string? partner)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Cashbook_EmptyOrDeletedPartner_Saved));
        if (w is null) return;
        await w.DeletePartnerAsync(w.Partner);

        await w.CashAsync("income", partner == "deleted" ? w.Partner : partner, 300m);

        var row = Assert.Single(await w.Finance.GetCashbookAsync(w.T, null, null));
        Assert.Equal((300m, partner == "deleted" ? "시험 거래처" : null), (row.IncomeAmount, row.PartnerName));
    }

    [Fact(DisplayName = "이미 저장돼 있던 잘못된 업체의 줄 — 현금출납장 · 수금 · 지급 목록의 줄 수와 금액은 그대로, 이름은 안 나옴")]
    public async Task MoneyLists_UnlistedPartner_NoName()
    {
        await using var w = await World.OpenAsync(_fx, nameof(MoneyLists_UnlistedPartner_NoName));
        if (w is null) return;
        var bad = await w.UnlistedPartnerAsync(OtherWh);
        foreach (var amount in new[] { 500m, 300m })
        {
            await w.CashAsync("income", w.Partner, amount);
            await w.MoneyForAsync(collect: true, w.Partner, amount);
            await w.MoneyForAsync(collect: false, w.Partner, amount);
        }
        await w.Db.ExecuteAsync("""
            UPDATE cashbook SET partner_id = @bad WHERE tenant_id = @T AND income_amount = 300;
            UPDATE collections SET partner_id = @bad WHERE tenant_id = @T AND amount = 300;
            UPDATE payments SET partner_id = @bad WHERE tenant_id = @T AND amount = 300;
            """, new { bad, w.T });

        var lists = new Dictionary<string, List<(decimal Amount, string? Name)>>
        {
            ["현금출납장"] = (await w.Finance.GetCashbookAsync(w.T, null, null)).Select(r => (r.IncomeAmount, r.PartnerName)).ToList(),
            ["수금"] = (await w.Money.GetCollectionsAsync(w.T)).Select(r => (r.Amount, (string?)r.PartnerName)).ToList(),
            ["수금(쪽)"] = (await w.Money.GetCollectionsPagedAsync(w.T, new() { Page = 1, PageSize = 20 })).Items.Select(r => (r.Amount, (string?)r.PartnerName)).ToList(),
            ["지급"] = (await w.Money.GetPaymentsAsync(w.T)).Select(r => (r.Amount, (string?)r.PartnerName)).ToList(),
        };

        var wrong = lists.Where(l => l.Value.Count != 2
            || l.Value.Single(r => r.Amount == 500m).Name != "시험 거래처"
            || !string.IsNullOrEmpty(l.Value.Single(r => r.Amount == 300m).Name)).Select(l => l.Key).ToList();
        Assert.True(wrong.Count == 0, "이름이나 줄 수가 틀린 목록 — " + string.Join(" · ", wrong));
    }

    private sealed partial class World
    {
        /// <summary>완제품 번호를 비우면 이름으로 새 상품을 만드는 BOM 이다.</summary>
        public static CreateBomDto BomBody(string product, params (string Item, decimal Qty)[] materials) => new()
        {
            ProductItemId = product, ProductItemName = product.Length == 0 ? "새 완제품" : null, BomName = "시험 BOM",
            Items = materials.Select((m, i) => new CreateBomItemDto { SeqNo = i + 1, MaterialItemId = m.Item, Qty = m.Qty }).ToList(),
        };

        public async Task<string> PricedItemAsync(decimal price)
        {
            var id = await ItemAsync();
            await Db.ExecuteAsync("UPDATE items SET purchase_price = @price WHERE item_id = @id", new { price, id });
            return id;
        }

        public async Task<string> UnlistedItemAsync(decimal price)
        {
            var id = await CommonJournalGateTests.InsertItemAsync(Db, Guid.NewGuid().ToString(), "product");
            await Db.ExecuteAsync("UPDATE items SET purchase_price = @price, item_name = '등록되지 않은 상품' WHERE item_id = @id", new { price, id });
            return id;
        }

        /// <summary>BOM 이 상품에 적어 둔 원가. 원가 셈 표와 같은지도 본다.</summary>
        public async Task<decimal> CostAsync(string product)
        {
            var (item, cache) = await Db.QuerySingleAsync<(decimal, decimal)>("""
                SELECT i.purchase_price, c.calculated_cost FROM items i JOIN bom_cost_cache c ON c.tenant_id = i.tenant_id AND c.product_item_id = i.item_id WHERE i.item_id = @product
                """, new { product });
            Assert.Equal(cache, item);
            return item;
        }

        /// <summary>BOM 머리 · 줄 · 상품 · 원가를 한 줄로 — 거절된 저장이 아무것도 남기지 않았는지 본다.</summary>
        public Task<string?> BomBooksAsync() => Db.ExecuteScalarAsync<string?>("""
            SELECT CONCAT_WS('|',
                (SELECT COALESCE(GROUP_CONCAT(bom_id, product_item_id, bom_name, is_default, is_active, updated_at ORDER BY bom_id), '-') FROM bom_headers WHERE tenant_id = @T),
                (SELECT COALESCE(GROUP_CONCAT(bom_item_id, material_item_id, qty ORDER BY bom_item_id), '-') FROM bom_items WHERE tenant_id = @T),
                (SELECT COALESCE(GROUP_CONCAT(item_id, COALESCE(purchase_price, '-'), COALESCE(cost_price, '-') ORDER BY item_id), '-') FROM items WHERE tenant_id = @T),
                (SELECT COALESCE(GROUP_CONCAT(product_item_id, calculated_cost ORDER BY product_item_id), '-') FROM bom_cost_cache WHERE tenant_id = @T))
            """, new { T });

        public async Task CashAsync(string type, string? partner, decimal amount)
        {
            var saved = await Finance.CreateCashbookAsync(new CreateCashbookRequest
            {
                TxDate = Day, TxType = type, PartnerId = partner, Description = "시험 줄", Amount = amount, PaymentMethod = "cash", DifferentMoney = true,
            }, T, "u");
            Assert.NotNull(saved.Id);
        }

        public async Task<string> CashBooksAsync() => $"{await FootprintAsync()}|" + await Db.ExecuteScalarAsync<string?>(
            "SELECT GROUP_CONCAT(cashbook_id, COALESCE(partner_id, '-'), income_amount, expense_amount, is_active ORDER BY cashbook_id) FROM cashbook WHERE tenant_id = @T", new { T });
    }
}
