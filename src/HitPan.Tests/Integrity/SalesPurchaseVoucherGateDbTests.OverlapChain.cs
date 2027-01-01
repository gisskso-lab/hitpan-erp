using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Bom;
using HitPan.Application.DTOs.Purchase;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

// [기대값의 근거] 지금 코드의 동작이 아니라 아래 글에서 가져왔다.
//   공통      창고마다 재고 = 원장 합            DC-252 · DC-015 · 통합시험_ERP T-07 예-3
//   조립 둘   자재가 모자라면 완제품이 안 는다    DC-254 · FN-E-050 예외
//             둘 다 넉넉하면 둘 다 된다           FN-E-050 예외 「두 사람 동시 → 한 줄로 서서 둘 다 됨」
//   반품·판매 회사 합산이 모자란 판매는 거절      DC-251 · FN-E-207 예외(겹쳐도 음수가 되지 않는다)
//             재고보다 많은 매입반품은 거절        FN-E-084 예외
//             둘 다 넉넉할 때 둘 다 된다          근거 없음(겹침을 적은 글이 없다. 차례로 하면 둘 다 되는 수량이라는 셈)
//   실사      차이 = 센 수량 − 장부 수량, 차이만큼 원장 한 줄   REQ-E-054 · FN-E-054 처리
//             모자라면 이송은 거절, 음수 안 됨    FN-E-055 예외 · T-07 예-4
//             실사와 겹칠 때 누가 먼저여야 하는지 근거 없음(두 차례를 다 재고, 차례로 했을 때의 셈과 견준다)
//   긴 사슬   걸음마다의 수량 = 손으로 셈한 값     DC-016 · DC-252
//   거절하는 글의 문구 = 근거 없음. 다른 까닭의 거절과 가르려고 지금 글의 한 토막만 본다. 문구를 바꾸면 여기도 바꾼다.

/// <summary>20270101 — 조립 · 매입반품 · 실사가 같은 상품의 다른 일과 겹칠 때, 그리고 발주부터 취소까지 이어 한 뒤 재고와 원장이 같은지.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    // ── 겹침 1. 조립 둘이 같은 자재를 ─────────────────────────────────

    [Theory(DisplayName = "조립 겹침 — 자재 10개를 6개씩 쓰는 조립 둘이면 하나만 되고 자재 4 · 완제품은 한 번만 늚. 4개씩이면 둘 다 되고 자재 2(같은 BOM이든 다른 BOM이든)")]
    [InlineData(true, 6, 1)]
    [InlineData(false, 6, 1)]
    [InlineData(true, 4, 2)]
    [InlineData(false, 4, 2)]
    public async Task TwoAssemblies_SameMaterial_Overlap(bool sameBom, int each, int done)
    {
        await using var w = await World.OpenAsync(_fx, nameof(TwoAssemblies_SameMaterial_Overlap));
        if (w is null) return;
        var material = await w.ItemAsync(stock: 10m);
        await w.BuyPriceAsync(material, 100m);
        // 제품에 재고 줄을 1개씩 먼저 둔다(ProduceLaterAsync 와 같은 까닭 — 첫 줄을 넣는 자리의 빈틈 잠금을 이 시험에서 뺀다).
        var one = await w.ItemAsync(stock: 1m);
        var oneBom = await w.BomOfAsync(one, material, each);
        var two = sameBom ? one : await w.ItemAsync(stock: 1m);
        var twoBom = sameBom ? oneBom : await w.BomOfAsync(two, material, each);

        var (a, b) = await w.OverlapAsync(w.HoldStock(material), await w.AssembleLaterAsync(oneBom, 1m), await w.AssembleLaterAsync(twoBom, 1m));

        var errors = new[] { a, b }.Where(e => e is not null).ToList();
        Assert.Equal(2 - done, errors.Count);
        if (errors.Count > 0) Assert.Contains("자재 재고 부족", Assert.IsType<InvalidOperationException>(errors[0]).Message);

        var used = (decimal)each * done;
        await w.AssertStockAsync(material, main: 10m - used, second: 0m);
        var products = sameBom ? new[] { one } : new[] { one, two };
        var made = 0m;
        foreach (var product in products)
        {
            var now = await w.StockOfAsync(product, w.Main);
            await w.AssertStockAsync(product, main: now, second: 0m);   // 원장 합 = 재고
            made += now - 1m;
        }
        Assert.Equal((decimal)done, made);
        // 진 쪽은 원장도 분개도 남기지 않는다. 자재 단가 100원 × 쓴 수량.
        Assert.Equal(((long)done, used * 100m, used * 100m), await w.JournalOfAsync("bom_production"));
    }

    // ── 겹침 2. 매입반품 확정과 판매 확정이 같은 상품을 ─────────────────

    [Theory(DisplayName = "매입반품 · 판매 겹침 — 재고 10에서 6과 6이면 먼저 온 하나만 되고 재고 4, 진 쪽은 초안 그대로. 4와 3이면 둘 다 되고 재고 3")]
    [InlineData(true, 6, 6)]
    [InlineData(false, 6, 6)]
    [InlineData(true, 4, 3)]
    [InlineData(false, 4, 3)]
    public async Task PurchaseReturnAndSale_SameItem_Overlap(bool returnFirst, int returnQty, int saleQty)
    {
        await using var w = await World.OpenAsync(_fx, nameof(PurchaseReturnAndSale_SameItem_Overlap));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 10m);
        var receipt = await w.ConfirmedReceiptAsync(item, 10m, w.Main);   // 원장은 안 적는다. 10개는 위의 시작 재고다
        var ret = await w.CreateReturnAsync(receipt, (item, returnQty, w.Main));
        var sale = await w.LinesAsync(purchase: false, (item, saleQty, w.Main));
        var confirmReturn = await w.WithPurchaseAsync(p => p.ConfirmPurchaseReturnAsync(ret, w.T, "u"));
        var confirmSale = await w.ConfirmLaterAsync(purchase: false, sale);

        var (first, second) = await w.OverlapAsync(w.HoldStock(item), returnFirst ? confirmReturn : confirmSale, returnFirst ? confirmSale : confirmReturn);

        var both = returnQty + saleQty <= 10;
        Assert.Null(first);
        if (both) Assert.Null(second);
        else Assert.Contains(returnFirst ? "재고가 부족합니다" : "개를 반품할 수 없습니다", Assert.IsType<InvalidOperationException>(second).Message);

        var (returned, sold) = (both || returnFirst, both || !returnFirst);
        await w.AssertStockAsync(item, main: 10m - (returned ? returnQty : 0) - (sold ? saleQty : 0), second: 0m);
        Assert.Equal((returned ? "confirmed" : "draft", sold ? "confirmed" : "draft"), (await w.ReturnStatusAsync(ret), await w.DeliveryStatusAsync(sale)));
        Assert.Equal((returned ? 1 : 0, sold ? 1 : 0), (await w.LedgerCountAsync(ret), await w.LedgerCountAsync(sale)));
        // 업체 잔액도 된 쪽만 움직인다(공급가 100 + 부가세 10).
        Assert.Equal((sold ? saleQty * 110m : 0m, returned ? returnQty * -110m : 0m), await w.Db.QuerySingleAsync<(decimal, decimal)>(
            "SELECT COALESCE(SUM(total_sales), 0), COALESCE(SUM(total_purchase), 0) FROM partner_balance WHERE tenant_id = @T AND partner_id = @Partner", new { w.T, w.Partner }));
    }

    [Theory(DisplayName = "매입반품 — 본사 10 · 둘째 창고 −6이면 회사 합산 4. 본사에서 10개 반품은 거절, 4개는 됨, 음수를 허용한 회사는 10개도 됨")]
    [InlineData(10, false, false)]
    [InlineData(4, false, true)]
    [InlineData(10, true, true)]
    public async Task PurchaseReturn_CompanyTotalShort_Refused(int qty, bool allowNegative, bool ok)
    {
        await using var w = await World.OpenAsync(_fx, nameof(PurchaseReturn_CompanyTotalShort_Refused));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 10m);
        var ret = await w.CreateReturnAsync(await w.ConfirmedReceiptAsync(item, 10m, w.Main), (item, qty, w.Main));
        await w.ConfirmDeliveryAsync(await w.LinesAsync(purchase: false, (item, 6m, w.Second)));   // 회사 합산이 넉넉해 둘째 창고가 −6이 된다(DC-711)
        await w.AssertStockAsync(item, main: 10m, second: -6m);
        if (allowNegative) await w.AllowNegativeStockAsync();

        var error = await Record.ExceptionAsync(() => w.Purchase.ConfirmPurchaseReturnAsync(ret, w.T, "u"));

        if (ok) Assert.Null(error);
        else Assert.Equal("모든 창고를 더한 재고가 부족해 반품할 수 없습니다. 「시험 품목」 있는 수량 4, 필요한 수량 10", Assert.IsType<InvalidOperationException>(error).Message);
        await w.AssertStockAsync(item, main: ok ? 10m - qty : 10m, second: -6m);
        Assert.Equal((ok ? "confirmed" : "draft", ok ? 1 : 0), (await w.ReturnStatusAsync(ret), await w.LedgerCountAsync(ret)));
    }

    [Theory(DisplayName = "다른 창고 겹침 — 본사 10에서 본사 10개(매입반품 · 조립)와 둘째 창고 6개 판매가 겹치면 먼저 온 것만 되고 회사 합산이 0 아래로 안 감")]
    [InlineData("return", true, true)]
    [InlineData("return", false, true)]
    [InlineData("assemble", true, true)]
    [InlineData("assemble", false, true)]
    [InlineData("return", true, false)]     // 둘째 창고의 재고 줄을 겹친 판매가 처음 만든다
    [InlineData("assemble", true, false)]
    public async Task OutFromOtherWarehouse_Overlap_CompanyTotalStays(string other, bool saleFirst, bool secondHasRow)
    {
        await using var w = await World.OpenAsync(_fx, nameof(OutFromOtherWarehouse_Overlap_CompanyTotalStays));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 10m);
        if (secondHasRow) await w.StockAsync(item, w.Second, 0m);
        var ret = other == "return" ? await w.CreateReturnAsync(await w.ConfirmedReceiptAsync(item, 10m, w.Main), (item, 10m, w.Main)) : "";
        var take = other == "return" ? await w.WithPurchaseAsync(p => p.ConfirmPurchaseReturnAsync(ret, w.T, "u")) : await w.ProduceLaterAsync(item, 10m);
        var sell = await w.ConfirmLaterAsync(purchase: false, await w.LinesAsync(purchase: false, (item, 6m, w.Second)));

        var (first, second) = await w.OverlapAsync(w.HoldStock(item), saleFirst ? sell : take, saleFirst ? take : sell);

        if (!secondHasRow)
        {
            // 새 재고 줄을 넣는 자리의 빈틈 때문에 때로는 DB가 한쪽을 되돌린다(DF-E-051-⑼). 화면은 「다시 눌러 주세요」라고 한다. 다시 누르면 아래와 같아야 한다.
            static bool Undone(Exception? e) => e is MySqlException { Number: 1213 };
            Assert.False(Undone(first) && Undone(second));
            if (Undone(first)) first = await Record.ExceptionAsync(sell);
            if (Undone(second)) second = await Record.ExceptionAsync(take);
            Assert.Single(new[] { first, second }, e => e is null);
            saleFirst = first is null;
            (first, second) = (null, first ?? second);
        }

        Assert.Null(first);
        Assert.Contains("재고", Assert.IsType<InvalidOperationException>(second).Message);
        await w.AssertStockAsync(item, main: saleFirst ? 10m : 0m, second: saleFirst ? -6m : 0m);
    }

    [Theory(DisplayName = "명세서 수량 — 고쳐 저장에서 0 이하 수량은 거절. 이미 그렇게 저장된 초안은 확정에서 거절하고 재고는 그대로")]
    [InlineData(-5)]
    [InlineData(0)]
    public async Task DeliveryQty_ZeroOrLess_Refused(int qty)
    {
        await using var w = await World.OpenAsync(_fx, nameof(DeliveryQty_ZeroOrLess_Refused));
        if (w is null) return;
        var (sold, odd) = (await w.ItemAsync(stock: 10m), await w.ItemAsync(stock: 10m));
        var doc = await w.LinesAsync(purchase: false, (sold, 10m, w.Main), (odd, 1m, w.Main));
        var line = await w.Db.ExecuteScalarAsync<string>("SELECT delivery_item_id FROM sales_delivery_items WHERE delivery_id = @doc AND item_id = @odd", new { doc, odd });

        var save = await Record.ExceptionAsync(() => w.Sales.UpdateDeliveryAsync(doc, w.UpdateBody((line!, odd, qty, w.Main)), w.T, "u"));
        Assert.Equal("수량은 0보다 커야 합니다.", Assert.IsType<InvalidOperationException>(save).Message);

        await w.Db.ExecuteAsync("UPDATE sales_delivery_items SET qty = @qty WHERE delivery_item_id = @line", new { qty, line });
        var confirm = await Record.ExceptionAsync(() => w.ConfirmDeliveryAsync(doc));
        Assert.StartsWith("수량이 0 이하인 줄이 있어", Assert.IsType<InvalidOperationException>(confirm).Message);
        Assert.Equal(("draft", 0), (await w.DeliveryStatusAsync(doc), await w.LedgerCountAsync(doc)));
        await w.AssertStockAsync(sold, main: 10m, second: 0m);
        await w.AssertStockAsync(odd, main: 10m, second: 0m);
    }

    // ── 겹침 3. 실사 반영이 판매 · 이송과 ───────────────────────────────

    [Theory(DisplayName = "실사 겹침 — 장부 10에서 3개가 나가는 일(판매 · 이송)과 「8개」 실사. 실사가 먼저면 5, 나중이면 8. 실사 기록의 장부 수량도 그때의 수량")]
    [InlineData("sale", true)]
    [InlineData("sale", false)]
    [InlineData("transfer", true)]
    [InlineData("transfer", false)]
    public async Task StockCountAndOut_Overlap(string other, bool countFirst)
    {
        await using var w = await World.OpenAsync(_fx, nameof(StockCountAndOut_Overlap));
        if (w is null) return;
        var item = await w.BoltAsync(10m);
        await w.StockAsync(item, w.Second, 10m);   // 받는 창고에 줄을 미리 둔다. 빈자리를 서로 기다리는 것은 이 시험이 재려는 겹침이 아니다
        var (count, go) = (await w.CountLaterAsync(item, w.Main, 8m), await w.OutLaterAsync(other, item, 3m));

        var (first, second) = await w.OverlapAsync(w.HoldStock(item), countFirst ? count : go, countFirst ? go : count);

        Assert.Null(first);
        Assert.Null(second);
        await w.AssertStockAsync(item, main: countFirst ? 5m : 8m, second: other == "transfer" ? 13m : 10m);
        var book = countFirst ? 10m : 7m;
        Assert.Equal((book, 8m, 8m - book), await w.Db.QuerySingleAsync<(decimal, decimal, decimal)>(
            "SELECT before_qty, after_qty, adjust_qty FROM stock_adjust_logs WHERE tenant_id = @T AND item_id = @item", new { w.T, item }));
        Assert.Equal(8m - book, await w.Db.ExecuteScalarAsync<decimal>(
            "SELECT SUM(qty_in - qty_out) FROM stock_ledger WHERE tenant_id = @T AND item_id = @item AND source_type = 'adjustment'", new { w.T, item }));
        // 볼트의 매입단가 1,000원 × 차이. 분개는 차변 = 대변.
        var money = Math.Abs(8m - book) * 1000m;
        Assert.Equal((1L, money, money), await w.JournalOfAsync("stock_adjustment"));
    }

    [Theory(DisplayName = "실사 겹침 — 실사가 먼저 3개로 줄이면 뒤따른 6개 판매 · 이송은 거절, 재고 3 · 음수 없음")]
    [InlineData("sale", "재고가 부족합니다")]
    [InlineData("transfer", "재고가 모자랍니다")]
    public async Task StockCountLowers_ThenOut_Refused(string other, string message)
    {
        await using var w = await World.OpenAsync(_fx, nameof(StockCountLowers_ThenOut_Refused));
        if (w is null) return;
        var item = await w.BoltAsync(10m);
        // 판매는 회사 합산으로 보므로 둘째 창고는 0개로 둔다.
        await w.StockAsync(item, w.Second, 0m);

        var (count, late) = await w.OverlapAsync(w.HoldStock(item), await w.CountLaterAsync(item, w.Main, 3m), await w.OutLaterAsync(other, item, 6m));

        Assert.Null(count);
        Assert.Contains(message, Assert.IsType<InvalidOperationException>(late).Message);
        await w.AssertStockAsync(item, main: 3m, second: 0m);
    }

    // ── 긴 사슬 ────────────────────────────────────────────────────────

    [Fact(DisplayName = "긴 사슬 — 발주 · 매입 · 조립 · 이송 · 판매 · 판매반품 · 반품취소 · 매출취소를 이어 해도 걸음마다 회사 전체의 상품 · 창고 재고 = 원장 합 = 손으로 셈한 수량")]
    public async Task LongChain_StockEqualsLedger_EveryStep()
    {
        await using var w = await World.OpenAsync(_fx, nameof(LongChain_StockEqualsLedger_EveryStep));
        if (w is null) return;
        var (material, product) = (await w.ItemAsync(), await w.ItemAsync());
        await w.BuyPriceAsync(material, 100m);
        var bom = await w.BomOfAsync(product, material, 2m);
        await w.AssertCompanyStockAsync("처음");

        // 1 발주 100 → 2 매입 전환은 재고를 안 움직이고, 확정이 100을 넣는다.
        var (po, _) = await w.PurchaseOrderAsync(material, 100m);
        var (receipt, _) = await w.Purchase.ConvertOrderToReceiptAsync(po, w.T);
        await w.AssertCompanyStockAsync("발주 · 매입 저장");
        await w.Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());
        await w.AssertCompanyStockAsync("매입 확정", (material, w.Main, 100m));

        // 3 조립 10 — 자재 2개씩 20이 빠지고 제품 10이 생긴다.
        await (await w.AssembleLaterAsync(bom, 10m))();
        await w.AssertCompanyStockAsync("조립", (material, w.Main, 80m), (product, w.Main, 10m));

        // 4 이송 — 제품 6을 둘째 창고로.
        await (await w.TransferLaterAsync(product, w.Main, w.Second, 6m))();
        await w.AssertCompanyStockAsync("이송", (material, w.Main, 80m), (product, w.Main, 4m), (product, w.Second, 6m));

        // 5 수주 5 → 둘째 창고에서 판매 5. 완제품은 생산 때 자재를 썼으므로 판매에서 자재가 또 빠지지 않는다(DF-E-208-⑵의 CTO 답).
        var (order, orderLine) = await w.OrderAsync(product, 5m);
        var (sale, saleLine) = await w.DeliveryAsync(order, orderLine, product, 5m, w.Second);
        await w.ConfirmDeliveryAsync(sale);
        await w.AssertCompanyStockAsync("판매", (material, w.Main, 80m), (product, w.Main, 4m), (product, w.Second, 1m));

        // 6 판매반품 2 — 둘째 창고로 돌아온다.
        var body = w.SalesReturnBody(sale, (product, saleLine, 2m, false));
        foreach (var line in body.Items) line.WarehouseId = w.Second;
        var (ret, _) = await w.Sales.CreateSalesReturnAsync(body, w.T);
        await w.Sales.ConfirmSalesReturnAsync(ret, w.T, "u");
        await w.AssertCompanyStockAsync("판매반품", (material, w.Main, 80m), (product, w.Main, 4m), (product, w.Second, 3m));

        // 7 반품취소 → 8 매출취소. 판매 앞의 수량으로 돌아온다.
        await w.Sales.CancelSalesReturnAsync(ret, w.T, "u");
        await w.AssertCompanyStockAsync("반품취소", (material, w.Main, 80m), (product, w.Main, 4m), (product, w.Second, 1m));
        await w.Sales.CancelConfirmedDeliveryAsync(sale, w.T, "u");
        await w.AssertCompanyStockAsync("매출취소", (material, w.Main, 80m), (product, w.Main, 4m), (product, w.Second, 6m));

        Assert.Equal("OK", (await w.StockCheckAsync()).Status);   // 제품이 스스로 보는 정합성 검사도 같은 답이어야 한다
    }

    private sealed partial class World
    {
        public Task BuyPriceAsync(string item, decimal price)
            => Db.ExecuteAsync("UPDATE items SET purchase_price = @price WHERE item_id = @item", new { item, price });

        /// <summary>자재 하나짜리 BOM. 제품 1개에 자재 <paramref name="qty"/>개.</summary>
        public async Task<string> BomOfAsync(string product, string material, decimal qty)
        {
            var bom = Guid.NewGuid().ToString();
            await Db.ExecuteAsync("""
                INSERT INTO bom_headers (bom_id, tenant_id, product_item_id, bom_name) VALUES (@bom, @T, @product, '시험 BOM');
                INSERT INTO bom_items (bom_item_id, bom_id, tenant_id, seq_no, material_item_id, qty) VALUES (UUID(), @bom, @T, 1, @material, @qty);
                """, new { bom, T, product, material, qty });
            return bom;
        }

        public Task<Func<Task>> AssembleLaterAsync(string bom, decimal qty)
            => WithBomAsync(b => b.AssembleAsync(new BomAssembleDto { BomId = bom, ProduceQty = qty }, T, "u"));

        /// <summary>본사 창고에서 나가는 일 하나 — 판매 확정이거나 둘째 창고로 이송.</summary>
        public async Task<Func<Task>> OutLaterAsync(string kind, string item, decimal qty) => kind == "sale"
            ? await ConfirmLaterAsync(purchase: false, await LinesAsync(purchase: false, (item, qty, Main)))
            : await TransferLaterAsync(item, Main, Second, qty);

        /// <summary>그 종류의 분개가 몇 장이고 차변 · 대변 합이 얼마인지.</summary>
        public Task<(long Count, decimal Debit, decimal Credit)> JournalOfAsync(string sourceType)
            => Db.QuerySingleAsync<(long, decimal, decimal)>("""
                SELECT COUNT(DISTINCT e.entry_id), COALESCE(SUM(l.debit_amount), 0), COALESCE(SUM(l.credit_amount), 0)
                  FROM journal_entries e JOIN journal_lines l ON l.entry_id = e.entry_id
                 WHERE e.tenant_id = @T AND e.source_type = @sourceType
                """, new { T, sourceType });

        /// <summary>회사의 모든 상품 · 창고에서 재고와 원장 합이 둘 다 기대한 수량인지 본다. 0이 아닌 줄은 빠짐없이 적어야 한다.</summary>
        public async Task AssertCompanyStockAsync(string step, params (string Item, string Wh, decimal Qty)[] expected)
        {
            static string Show(string title, IEnumerable<(string Item, string Wh, decimal Qty)> rows) => title + Environment.NewLine + string.Join(Environment.NewLine,
                rows.Select(r => $"{r.Item} / {r.Wh} / {r.Qty:0.###}").Order(StringComparer.Ordinal));

            var stock = await Db.QueryAsync<(string, string, decimal)>(
                "SELECT item_id, warehouse_id, current_qty FROM item_stock WHERE tenant_id = @T AND current_qty <> 0", new { T });
            var ledger = await Db.QueryAsync<(string, string, decimal)>("""
                SELECT item_id, warehouse_id, SUM(qty_in - qty_out) FROM stock_ledger
                 WHERE tenant_id = @T GROUP BY item_id, warehouse_id HAVING SUM(qty_in - qty_out) <> 0
                """, new { T });
            Assert.Equal(Show($"{step} 재고", expected), Show($"{step} 재고", stock));
            Assert.Equal(Show($"{step} 원장", expected), Show($"{step} 원장", ledger));
        }
    }
}
