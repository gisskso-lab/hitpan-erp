using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Sales;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261231 — 한 전표에 같은 상품이 여러 줄이거나 창고가 여럿일 때. 재고 검사는 전표 안을 모두 더해 한 번 보고, 원장은 창고마다 적힌다.
/// 모든 시험이 창고마다 「원장 합 = 창고 재고」를 함께 본다.
/// </summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    // ── 1 · 2. 같은 상품 여러 줄의 재고 검사 ─────────────────────────

    [Theory(DisplayName = "같은 상품 두 줄 — 재고 10에서 6 + 6은 거절(초안 그대로), 6 + 4는 됨, 음수를 허용하는 회사는 12도 됨")]
    [InlineData(6, false, false)]
    [InlineData(4, false, true)]
    [InlineData(6, true, true)]
    public async Task ConfirmDelivery_SameItemLines_SumChecked(int secondQty, bool allowNegative, bool ok)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConfirmDelivery_SameItemLines_SumChecked));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 10m);
        if (allowNegative) await w.AllowNegativeStockAsync();
        var doc = await w.LinesAsync(purchase: false, (item, 6m, w.Main), (item, secondQty, w.Main));
        var before = await w.FootprintAsync();

        var error = await Record.ExceptionAsync(() => w.ConfirmDeliveryAsync(doc));

        if (ok)
        {
            Assert.Null(error);
            await w.AssertStockAsync(item, main: 4m - secondQty, second: 0m);
            return;
        }

        Assert.StartsWith("재고가 부족합니다.", Assert.IsType<InvalidOperationException>(error).Message);
        Assert.Contains("「시험 품목」", error!.Message);
        Assert.Contains("있는 수량 10", error.Message);
        Assert.Contains("필요한 수량 12", error.Message);
        Assert.Equal("draft", await w.DeliveryStatusAsync(doc));
        Assert.Equal(before, await w.FootprintAsync());
    }

    [Theory(DisplayName = "볼트 10개 — 낱개 6 + 볼트 6개가 드는 조립품 1은 거절, 낱개 4면 됨. 조립품만 모자라면 「조립 자재」 글")]
    [InlineData(6, 1, "재고가 부족합니다.")]
    [InlineData(4, 1, null)]
    [InlineData(0, 2, "조립 자재 재고가 부족합니다.")]
    public async Task ConfirmDelivery_LooseAndAssembly_SumChecked(int loose, int sets, string? refused)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConfirmDelivery_LooseAndAssembly_SumChecked));
        if (w is null) return;
        var (set, bolt) = await w.AssemblyAsync(boltsPerSet: 6m);
        await w.StockAsync(bolt, w.Main, 10m);
        var lines = new List<(string, decimal, string)> { (set, sets, w.Main) };
        if (loose > 0) lines.Insert(0, (bolt, loose, w.Main));
        var doc = await w.LinesAsync(purchase: false, lines.ToArray());
        var before = await w.FootprintAsync();

        var error = await Record.ExceptionAsync(() => w.ConfirmDeliveryAsync(doc));

        if (refused is null)
        {
            Assert.Null(error);
            await w.AssertStockAsync(bolt, main: 0m, second: 0m);
            return;
        }

        Assert.StartsWith(refused, Assert.IsType<InvalidOperationException>(error).Message);
        Assert.Contains("필요한 수량 12", error!.Message);
        Assert.Equal("draft", await w.DeliveryStatusAsync(doc));
        Assert.Equal(before, await w.FootprintAsync());
    }

    // ── 3 · 4. 판매 확정과 취소 ───────────────────────────────────────

    [Fact(DisplayName = "판매 가 3 + 나 2 — 원장이 창고마다 한 줄(3 · 2), 재고 7/8. 취소하면 10/10, 정합성 검사 정상")]
    public async Task Delivery_TwoWarehouses_LedgerPerWarehouse()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Delivery_TwoWarehouses_LedgerPerWarehouse));
        if (w is null) return;
        var item = await w.TwoWarehouseItemAsync(10m, 10m);
        var doc = await w.LinesAsync(purchase: false, (item, 3m, w.Main), (item, 1m, w.Second), (item, 1m, w.Second));

        await w.ConfirmDeliveryAsync(doc);
        Assert.Equal((2, 3m, 2m), await w.LedgerOfAsync(doc, "sales_delivery", item));
        await w.AssertStockAsync(item, main: 7m, second: 8m);
        Assert.Equal("OK", (await w.StockCheckAsync()).Status);

        await w.Sales.CancelConfirmedDeliveryAsync(doc, w.T, "u");
        Assert.Equal((2, 3m, 2m), await w.LedgerOfAsync(doc, "sales_cancel", item));
        await w.AssertStockAsync(item, main: 10m, second: 10m);
        Assert.Equal("OK", (await w.StockCheckAsync()).Status);
    }

    [Theory(DisplayName = "옛 판매(원장은 가 창고로 5를 몰아 적음, 재고는 7/8) 취소 — 원장도 재고도 10/10. 원장 줄이 아예 없는 옛 판매도 취소됨")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancelOldDelivery_ReversesWrittenLedger(bool hasLedger)
    {
        await using var w = await World.OpenAsync(_fx, nameof(CancelOldDelivery_ReversesWrittenLedger));
        if (w is null) return;
        var item = await w.TwoWarehouseItemAsync(10m, 10m);
        var doc = await w.LinesAsync(purchase: false, (item, 3m, w.Main), (item, 2m, w.Second));
        await w.OldStockAsync("sales_deliveries", "delivery_id", doc, item, hasLedger ? "sales_delivery" : null, ledger: -5m, main: -3m, second: -2m);

        await w.Sales.CancelConfirmedDeliveryAsync(doc, w.T, "u");

        if (hasLedger)
        {
            await w.AssertStockAsync(item, main: 10m, second: 10m);
            return;
        }

        // 적힌 원장이 없으면 전표 줄대로 창고마다 되돌린다.
        Assert.Equal((2, 3m, 2m), await w.LedgerOfAsync(doc, "sales_cancel", item));
        Assert.Equal((10m, 10m), (await w.StockOfAsync(item, w.Main), await w.StockOfAsync(item, w.Second)));
    }

    // ── 5. 판매반품 ───────────────────────────────────────────────────

    [Fact(DisplayName = "판매반품 가 3 + 나 2 + 파손 1 — 원장과 재고가 창고마다 3 · 2만큼 늘고, 취소하면 그대로 돌아감")]
    public async Task SalesReturn_TwoWarehouses_LedgerPerWarehouse()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesReturn_TwoWarehouses_LedgerPerWarehouse));
        if (w is null) return;
        var (item, id) = await w.TwoWarehouseReturnAsync(loss: 1m);

        await w.Sales.ConfirmSalesReturnAsync(id, w.T, "u");
        Assert.Equal((2, 3m, 2m), await w.LedgerOfAsync(id, "sales_return", item));
        await w.AssertStockAsync(item, main: 9m, second: 10m);

        await w.Sales.CancelSalesReturnAsync(id, w.T, "u");
        Assert.Equal((2, 3m, 2m), await w.LedgerOfAsync(id, "sales_return_cancel", item));
        await w.AssertStockAsync(item, main: 6m, second: 8m);
    }

    [Theory(DisplayName = "옛 판매반품(원장 · 재고 모두 가 창고로 5) 취소 — 둘 다 가 창고에서 5를 뺌. 원장이 없는 옛 반품은 전표 줄대로(파손 빼고)")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancelOldSalesReturn_ReversesWrittenLedger(bool hasLedger)
    {
        await using var w = await World.OpenAsync(_fx, nameof(CancelOldSalesReturn_ReversesWrittenLedger));
        if (w is null) return;
        var (item, id) = await w.TwoWarehouseReturnAsync(loss: 1m);
        await w.OldStockAsync("sales_returns", "return_id", id, item, hasLedger ? "sales_return" : null,
            ledger: 5m, main: hasLedger ? 5m : 3m, second: hasLedger ? 0m : 2m);

        await w.Sales.CancelSalesReturnAsync(id, w.T, "u");

        Assert.Equal((6m, 8m), (await w.StockOfAsync(item, w.Main), await w.StockOfAsync(item, w.Second)));
        if (hasLedger) await w.AssertStockAsync(item, main: 6m, second: 8m);
        else Assert.Equal((2, 3m, 2m), await w.LedgerOfAsync(id, "sales_return_cancel", item));
    }

    [Fact(DisplayName = "모두 파손인 판매반품 — 원장 0줄로 확정되고 취소도 됨, 재고 그대로")]
    public async Task SalesReturn_AllLoss_CancelWorks()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesReturn_AllLoss_CancelWorks));
        if (w is null) return;
        var (item, delivery, line) = await w.SoldAsync(10m);
        var id = await w.CreateSalesReturnAsync(delivery, (item, line, 2m, true));
        await w.Sales.ConfirmSalesReturnAsync(id, w.T, "u");
        await w.Sales.CancelSalesReturnAsync(id, w.T, "u");
        Assert.Equal(0, await w.LedgerCountAsync(id));
        await w.AssertStockAsync(item, main: 90m, second: 0m);
    }

    [Theory(DisplayName = "판매반품 취소 — 돌려받은 물건을 다시 팔아 모자라면 거절하고 아무것도 안 바뀜. 다른 창고에 있거나 음수를 허용하는 회사면 됨")]
    [InlineData(0, false, false)]
    [InlineData(5, false, true)]
    [InlineData(0, true, true)]
    public async Task CancelSalesReturn_AlreadyResold_Refused(int elsewhere, bool allowNegative, bool ok)
    {
        await using var w = await World.OpenAsync(_fx, nameof(CancelSalesReturn_AlreadyResold_Refused));
        if (w is null) return;
        var (item, delivery, line) = await w.SoldAsync(10m);
        var id = await w.CreateSalesReturnAsync(delivery, (item, line, 10m, false));
        await w.Sales.ConfirmSalesReturnAsync(id, w.T, "u");
        await w.ConfirmDeliveryAsync(await w.LinesAsync(purchase: false, (item, 95m, w.Main)));   // 100 → 5
        if (elsewhere > 0) await w.StockAsync(item, w.Second, elsewhere);
        if (allowNegative) await w.AllowNegativeStockAsync();
        var before = await w.FootprintAsync();

        var error = await Record.ExceptionAsync(() => w.Sales.CancelSalesReturnAsync(id, w.T, "u"));

        if (ok)
        {
            Assert.Null(error);
            await w.AssertStockAsync(item, main: -5m, second: elsewhere);
            return;
        }

        Assert.Equal("재고가 부족해 반품을 취소할 수 없습니다. 「시험 품목」 있는 수량 5, 필요한 수량 10",
            Assert.IsType<InvalidOperationException>(error).Message);
        Assert.Equal(before, await w.FootprintAsync());
        Assert.Equal("confirmed", await w.Db.ExecuteScalarAsync<string>("SELECT status FROM sales_returns WHERE return_id = @id", new { id }));
        await w.AssertStockAsync(item, main: 5m, second: 0m);
    }

    // ── 6. 매입 ───────────────────────────────────────────────────────

    [Fact(DisplayName = "매입 가 6 + 나 4 — 원장이 창고마다 한 줄. 모두 반품으로 바꿔 확정하면 창고마다 원장 · 재고가 0")]
    public async Task Receipt_TwoWarehouses_LedgerPerWarehouse()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Receipt_TwoWarehouses_LedgerPerWarehouse));
        if (w is null) return;
        var item = await w.ItemAsync();
        var doc = await w.LinesAsync(purchase: true, (item, 6m, w.Main), (item, 1m, w.Second), (item, 3m, w.Second));

        await (await w.ConfirmLaterAsync(purchase: true, doc))();
        Assert.Equal((2, 6m, 4m), await w.LedgerOfAsync(doc, "direct_purchase", item));
        await w.AssertStockAsync(item, main: 6m, second: 4m);

        var (ret, _) = await w.Purchase.ConvertReceiptToReturnAsync(doc, w.T);
        await w.Purchase.ConfirmPurchaseReturnAsync(ret, w.T, "u");
        await w.AssertStockAsync(item, main: 0m, second: 0m);
        Assert.Equal("OK", (await w.StockCheckAsync()).Status);
    }

    // ── 7. 조립품 ─────────────────────────────────────────────────────

    [Fact(DisplayName = "조립품 가 1 · 나 2(볼트 4개씩) — 볼트가 조립품을 낸 창고에서 4 · 8 나가고, 취소하면 원래대로")]
    public async Task Assembly_TwoWarehouses_MaterialPerWarehouse()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Assembly_TwoWarehouses_MaterialPerWarehouse));
        if (w is null) return;
        var (set, bolt) = await w.AssemblyAsync(boltsPerSet: 4m);
        await w.StockAsync(bolt, w.Main, 20m);
        await w.StockAsync(bolt, w.Second, 20m);
        var doc = await w.LinesAsync(purchase: false, (set, 1m, w.Main), (set, 2m, w.Second));

        await w.ConfirmDeliveryAsync(doc);
        Assert.Equal((2, 4m, 8m), await w.LedgerOfAsync(doc, "bom_explosion", bolt));
        await w.AssertStockAsync(bolt, main: 16m, second: 12m);
        await w.AssertStockAsync(set, main: 99m, second: 98m);

        await w.Sales.CancelConfirmedDeliveryAsync(doc, w.T, "u");
        await w.AssertStockAsync(bolt, main: 20m, second: 20m);
        await w.AssertStockAsync(set, main: 100m, second: 100m);
    }

    // ── 8. 겹침 ───────────────────────────────────────────────────────

    [Theory(DisplayName = "두 창고 전표를 두 사람이 동시에 확정 — 하나만 되고 원장은 창고마다 한 줄 한 벌")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConfirmTwice_TwoWarehouses_OnlyOne(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConfirmTwice_TwoWarehouses_OnlyOne));
        if (w is null) return;
        var item = await w.TwoWarehouseItemAsync(10m, 10m);
        var doc = await w.LinesAsync(purchase, (item, 3m, w.Main), (item, 2m, w.Second));

        var (first, second) = await w.OverlapAsync(w.HoldStock(item), await w.ConfirmLaterAsync(purchase, doc), await w.ConfirmLaterAsync(purchase, doc));

        Assert.Null(first);
        Assert.Contains(Taken, Assert.IsType<InvalidOperationException>(second).Message);
        Assert.Equal((2, 3m, 2m), await w.LedgerOfAsync(doc, purchase ? "direct_purchase" : "sales_delivery", item));
        await w.AssertStockAsync(item, purchase ? 13m : 7m, purchase ? 12m : 8m);
    }

    [Theory(DisplayName = "재고 10을 두 사람이 6씩 동시에 확정(음수를 허용하지 않는 회사) — 하나만 되고 진 쪽은 초안. 조립 자재로 나가는 것도 같음")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConfirmTwoDeliveries_SameItem_Overlap_OnlyOne(bool byAssembly)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConfirmTwoDeliveries_SameItem_Overlap_OnlyOne));
        if (w is null) return;
        var (set, bolt) = await w.AssemblyAsync(boltsPerSet: 6m);
        await w.StockAsync(bolt, w.Main, 10m);
        var line = byAssembly ? (set, 1m, w.Main) : (bolt, 6m, w.Main);
        var a = await w.LinesAsync(purchase: false, line);
        var b = await w.LinesAsync(purchase: false, line);

        var (first, second) = await w.OverlapAsync(w.HoldStock(bolt), await w.ConfirmLaterAsync(false, a), await w.ConfirmLaterAsync(false, b));

        Assert.Null(first);
        Assert.Contains("재고가 부족합니다.", Assert.IsType<InvalidOperationException>(second).Message);
        Assert.Contains("있는 수량 4", second!.Message);
        Assert.Equal("draft", await w.DeliveryStatusAsync(b));
        Assert.Equal(0, await w.LedgerCountAsync(b));
        await w.AssertStockAsync(bolt, main: 4m, second: 0m);
    }

    [Fact(DisplayName = "조립품 명세서의 확정과 다른 조립품 명세서의 매출취소가 겹침 — 서로 물리지 않고 둘 다 됨")]
    public async Task ConfirmAndCancel_SameAssembly_Overlap_BothDone()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConfirmAndCancel_SameAssembly_Overlap_BothDone));
        if (w is null) return;
        var (set, bolt) = await w.AssemblyAsync(boltsPerSet: 6m);   // 볼트가 조립품보다 앞 차례다
        await w.StockAsync(bolt, w.Main, 100m);
        var sold = await w.LinesAsync(purchase: false, (set, 1m, w.Main));
        await w.ConfirmDeliveryAsync(sold);
        var next = await w.LinesAsync(purchase: false, (set, 2m, w.Main));

        var (first, second) = await w.OverlapAsync(w.HoldStock(bolt), await w.ConfirmLaterAsync(false, next),
            await w.WithSalesAsync(s => s.CancelConfirmedDeliveryAsync(sold, w.T, "u")));

        Assert.Null(first);
        Assert.Null(second);
        await w.AssertStockAsync(bolt, main: 88m, second: 0m);
        await w.AssertStockAsync(set, main: 98m, second: 100m);
    }

    private sealed partial class World
    {
        /// <summary>줄이 여러 개인 초안 한 장. 단가 100 · 세금 10. 첫 줄의 번호는 돌려주지 않는다.</summary>
        public async Task<string> LinesAsync(bool purchase, params (string Item, decimal Qty, string Wh)[] lines)
        {
            var (first, rest) = (lines[0], lines[1..]);
            var (doc, _) = purchase
                ? await ReceiptAsync(first.Item, first.Qty, first.Wh)
                : await DeliveryAsync(null, null, first.Item, first.Qty, first.Wh);
            foreach (var l in rest) await AddLineToAsync(purchase, doc, l.Item, l.Qty, l.Wh);
            return doc;
        }

        public Task AddLineToAsync(bool purchase, string doc, string item, decimal qty, string wh)
            => Db.ExecuteAsync(purchase
                ? """
                  INSERT INTO purchase_receipt_items (receipt_item_id, receipt_id, tenant_id, item_id, warehouse_id, qty, unit_price, supply_amount, vat_amount)
                  VALUES (UUID(), @Doc, @T, @Item, @Wh, @Qty, 100, @Qty * 100, @Qty * 10);
                  UPDATE purchase_receipts SET total_amount = total_amount + @Qty * 100, vat_amount = vat_amount + @Qty * 10 WHERE receipt_id = @Doc;
                  """
                : """
                  INSERT INTO sales_delivery_items (delivery_item_id, delivery_id, tenant_id, item_id, warehouse_id, qty, unit_price, supply_amount, vat_amount)
                  VALUES (UUID(), @Doc, @T, @Item, @Wh, @Qty, 100, @Qty * 100, @Qty * 10);
                  UPDATE sales_deliveries SET total_amount = total_amount + @Qty * 100, vat_amount = vat_amount + @Qty * 10 WHERE delivery_id = @Doc;
                  """, new { Doc = doc, T, Item = item, Wh = wh, Qty = qty });

        public async Task<string> TwoWarehouseItemAsync(decimal main, decimal second)
        {
            var item = await ItemAsync(stock: main);
            await StockAsync(item, Second, second);
            return item;
        }

        /// <summary>조립품(창고마다 100개)과 그 볼트(재고 없음). 볼트 번호가 늘 조립품 번호보다 앞이다.</summary>
        public async Task<(string Set, string Bolt)> AssemblyAsync(decimal boltsPerSet)
        {
            var ids = new[] { await ItemAsync(), await ItemAsync() }.OrderBy(x => x, StringComparer.Ordinal).ToArray();
            var (bolt, set) = (ids[0], ids[1]);
            await Db.ExecuteAsync("""
                UPDATE items SET item_type = 'assembly', item_name = '시험 조립품' WHERE item_id = @Set;
                INSERT INTO bom_headers (bom_id, tenant_id, product_item_id, bom_name) VALUES (@B, @T, @Set, '시험 BOM');
                INSERT INTO bom_items (bom_item_id, bom_id, tenant_id, seq_no, material_item_id, qty) VALUES (UUID(), @B, @T, 1, @Bolt, @Per);
                """, new { B = Guid.NewGuid().ToString(), T, Set = set, Bolt = bolt, Per = boltsPerSet });
            await StockAsync(set, Main, 100m);
            await StockAsync(set, Second, 100m);
            return (set, bolt);
        }

        public Task AllowNegativeStockAsync() => Db.ExecuteAsync(
            "INSERT INTO workflow_settings (setting_id, tenant_id, setting_key, setting_value, value_type, is_active) VALUES (UUID(), @T, 'stock.negative_stock_allow', 'true', 'bool', 1)", new { T });

        /// <summary>가 10 · 나 10에서 가 4 · 나 2를 팔고(6/8), 가 3 · 나 2와 가 창고 줄의 파손을 돌려받는 반품 초안.</summary>
        public async Task<(string Item, string ReturnId)> TwoWarehouseReturnAsync(decimal loss)
        {
            var item = await TwoWarehouseItemAsync(10m, 10m);
            var sold = await LinesAsync(purchase: false, (item, 4m, Main), (item, 2m, Second));
            await ConfirmDeliveryAsync(sold);
            var lines = (await Db.QueryAsync<(string Wh, string Line)>(
                "SELECT warehouse_id, delivery_item_id FROM sales_delivery_items WHERE delivery_id = @Id", new { Id = sold })).ToDictionary(x => x.Wh, x => x.Line);
            CreateSalesReturnItemRequest Line(string wh, decimal qty, bool isLoss) => new()
            {
                ItemId = item, DeliveryItemId = lines[wh], WarehouseId = wh, Qty = qty, UnitPrice = 100m,
                SupplyAmount = qty * 100m, VatAmount = qty * 10m, IsLoss = isLoss,
            };
            var (id, _) = await Sales.CreateSalesReturnAsync(new CreateSalesReturnRequest
            {
                DeliveryId = sold, PartnerId = Partner, ReturnDate = Day,
                Items = { Line(Main, 3m, false), Line(Second, 2m, false), Line(Main, loss, true) },
            }, T);
            return (item, id);
        }

        /// <summary>고치기 전 판에서 확정된 전표를 흉내 낸다. 원장은 기본 창고 한 줄(없을 수도 있다), 창고 재고는 받은 대로 바뀐다.</summary>
        public Task OldStockAsync(string table, string key, string doc, string item, string? sourceType, decimal ledger, decimal main, decimal second)
            => Db.ExecuteAsync($"UPDATE {table} SET status = 'confirmed' WHERE {key} = @Doc;"
                + (sourceType is null ? "" : """
                    INSERT INTO stock_ledger (tenant_id, item_id, warehouse_id, ledger_date, ym, move_type, source_type, source_id, qty_in, qty_out, unit_cost, supply_amount)
                    VALUES (@T, @Item, @Main, @Day, '2026-11', IF(@Ledger > 0, 'in', 'out'), @Source, @Doc, GREATEST(@Ledger, 0), GREATEST(-@Ledger, 0), 100, ABS(@Ledger) * 100);
                    """)
                + """
                UPDATE item_stock SET current_qty = current_qty + IF(warehouse_id = @Main, @InMain, @InSecond) WHERE tenant_id = @T AND item_id = @Item;
                """, new { Doc = doc, T, Item = item, Main, Day, Source = sourceType, Ledger = ledger, InMain = main, InSecond = second });

        /// <summary>그 전표가 적은 원장 — 줄 수, 기본 창고 수량, 둘째 창고 수량.</summary>
        public async Task<(int Rows, decimal Main, decimal Second)> LedgerOfAsync(string doc, string sourceType, string item)
        {
            var rows = (await Db.QueryAsync<(string Wh, decimal Qty)>(
                "SELECT warehouse_id, qty_in + qty_out FROM stock_ledger WHERE tenant_id = @T AND source_id = @Doc AND source_type = @Source AND item_id = @Item",
                new { T, Doc = doc, Source = sourceType, Item = item })).ToList();
            return (rows.Count, rows.Where(r => r.Wh == Main).Sum(r => r.Qty), rows.Where(r => r.Wh == Second).Sum(r => r.Qty));
        }

        /// <summary>창고마다 원장 합과 창고 재고가 모두 그 수량인지 본다.</summary>
        public async Task AssertStockAsync(string item, decimal main, decimal second)
        {
            var ledger = (await Db.QueryAsync<(string Wh, decimal Qty)>(
                "SELECT warehouse_id, SUM(qty_in - qty_out) FROM stock_ledger WHERE tenant_id = @T AND item_id = @Item GROUP BY warehouse_id",
                new { T, Item = item })).ToDictionary(x => x.Wh, x => x.Qty);
            Assert.Equal(
                (main, second, main, second),
                (ledger.GetValueOrDefault(Main), ledger.GetValueOrDefault(Second), await StockOfAsync(item, Main), await StockOfAsync(item, Second)));
        }

        public Task<(string Status, string? Detail)> StockCheckAsync() => CheckAsync("재고와 수불 기록 비교");
    }
}
