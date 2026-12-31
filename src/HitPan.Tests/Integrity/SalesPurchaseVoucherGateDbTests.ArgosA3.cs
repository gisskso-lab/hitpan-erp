using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Bom;
using HitPan.Application.DTOs.Item;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20270101 — 외부 검증이 요구한 네 가지: BOM 저장과 조립의 겹침 · 지운 자재의 해체 · 첫 재고 줄의 겹침 · 지운 자재의 자동발주.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Theory(DisplayName = "BOM을 고쳐 저장하다 커밋 앞에서 멈춘 동안 조립 — 자재 수량 · 원장 · 분개가 모두 옛 BOM대로이거나 모두 새 BOM대로")]
    [InlineData("INSERT INTO bom_items")]   // 옛 줄을 지우고 새 줄을 하나만 넣은 때
    [InlineData("UPDATE items")]            // 줄을 다 넣고 원가를 적는 때
    public async Task BomUpdate_WhileAssembling_NotMixed(string stopAt)
    {
        await using var w = await World.OpenAsync(_fx, nameof(BomUpdate_WhileAssembling_NotMixed));
        if (w is null) return;
        // 번호 차례가 「둘 다 · 옛것만 · 새것만」이어야 새 BOM의 첫 줄은 들어가고 둘째 줄에서 멈춘다.
        var ids = new[] { await w.PricedItemAsync(100m), await w.PricedItemAsync(100m), await w.PricedItemAsync(100m) }.Order(StringComparer.Ordinal).ToArray();
        foreach (var id in ids) await w.StockAsync(id, w.Main, 100m);
        var product = await w.ItemAsync();
        var bom = await w.Bom.CreateAsync(World.BomBody(product, (ids[1], 2m), (ids[0], 1m)), w.T);
        await w.RecipeAsync(ids[2]);   // 다른 완제품의 BOM. 이 줄을 쥐면 같은 자재의 새 줄이 기다린다
        (string, object) hold = stopAt == "UPDATE items"
            ? ("SELECT item_id FROM items WHERE item_id = @product FOR UPDATE", new { product })
            : ("SELECT bom_item_id FROM bom_items FORCE INDEX (idx_material) WHERE tenant_id = @T AND material_item_id = @Last FOR UPDATE", new { w.T, Last = ids[2] });

        await w.AssembleWhileSavingAsync(hold, stopAt, bom, World.BomBody(product, (ids[0], 4m), (ids[2], 3m)), produceQty: 3m);

        var books = await w.AssembledBooksAsync(product, ids);
        Assert.Contains(books, new[] { World.AssembledBooks(3m, 3m, 6m, 0m), World.AssembledBooks(3m, 12m, 0m, 9m) });
        Assert.Equal("4|3", string.Join("|", (await w.Bom.GetAsync(bom, w.T))!.Items.Select(i => $"{i.Qty:0}")));
    }

    [Fact(DisplayName = "조립한 뒤 BOM과 자재를 지우고 해체 — 조립 때의 수량과 금액으로 돌아오고, 그 상품이 재고현황 · 창고별 · 실사 품목 칸 · 수불부에 보이며, 실사로 0이 됨")]
    public async Task Disassemble_DeletedMaterial_ShownAndCleared()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Disassemble_DeletedMaterial_ShownAndCleared));
        if (w is null) return;
        var (product, material) = (await w.ItemAsync(), await w.PricedItemAsync(100m));
        await w.StockAsync(material, w.Main, 6m);
        var run = new BomAssembleDto { BomId = await w.Bom.CreateAsync(World.BomBody(product, (material, 2m)), w.T), ProduceQty = 3m };
        await w.Bom.AssembleAsync(run, w.T, "u");
        Assert.Equal((0m, 3m), (await w.StockOfAsync(material, w.Main), await w.StockOfAsync(product, w.Main)));
        await w.Bom.DeleteAsync(run.BomId, w.T);
        await w.Db.ExecuteAsync("UPDATE items SET purchase_price = 999, item_name = '지운 자재' WHERE item_id = @material", new { material });   // 지금 단가로 돌아오면 드러난다
        await w.DeleteItemAsync(material);
        Assert.Equal((0, 0, 0), await w.ShownAsync(material));

        await w.Bom.DisassembleAsync(run, w.T, "u");

        Assert.Equal((6m, 0m), (await w.StockOfAsync(material, w.Main), await w.StockOfAsync(product, w.Main)));
        Assert.Equal((6m, 600m, 6m, 600m), await w.Db.QuerySingleAsync<(decimal, decimal, decimal, decimal)>("""
            SELECT SUM(IF(source_type = 'bom_production', qty_out, 0)), SUM(IF(source_type = 'bom_production', supply_amount, 0)),
                   SUM(IF(source_type = 'bom_disassemble', qty_in, 0)), SUM(IF(source_type = 'bom_disassemble', supply_amount, 0))
              FROM stock_ledger WHERE tenant_id = @T AND item_id = @material
            """, new { w.T, material }));
        Assert.Equal((600m, 600m), await w.Db.QuerySingleAsync<(decimal, decimal)>("""
            SELECT SUM(l.debit_amount), SUM(l.credit_amount) FROM journal_entries e JOIN journal_lines l ON l.entry_id = e.entry_id
             WHERE e.tenant_id = @T AND e.source_type = 'bom_disassemble'
            """, new { w.T }));

        Assert.Equal((1, 1, 1), await w.ShownAsync(material));
        var status = new StockStatusQuery(w.Db);
        Assert.Equal(6m, Assert.Single(await status.GetAsync("current", w.T), r => r.ItemId == material).NowQty);
        Assert.Equal(6m, Assert.Single(await status.GetAsync("warehouse", w.T), r => r.ItemId == material).NowQty);
        Assert.Equal(6m, Assert.Single(await w.CountableDeletedAsync(), i => i.ItemId == material).CurrentStock);
        var book = Assert.Single(await new ReportService(w.Db).GetStockLedgerAsync("item", w.T, null, null, null, default, itemId: material));
        Assert.Equal(("지운 자재", 12m, 6m, 6m), (book.Label, book.QtyIn, book.QtyOut, book.Balance));

        await (await w.CountLaterAsync(material, w.Main, 0m))();
        Assert.Equal(0m, await w.StockOfAsync(material, w.Main));
        Assert.Equal((0, 0, 0), await w.ShownAsync(material));
    }

    [Fact(DisplayName = "재고 줄이 없는 상품의 매입 둘을 동시에 확정 — 둘 다 되면 재고는 두 수량의 합, 한쪽이 교착으로 되돌아가면 그 전표는 초안이고 장부는 된 쪽만")]
    public async Task ConfirmTwoReceipts_FirstStockRow()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConfirmTwoReceipts_FirstStockRow));
        if (w is null) return;
        await w.Purchase.ConfirmReceiptAsync((await w.ReceiptAsync(await w.ItemAsync(), 1m, w.Main)).ReceiptId, new ConfirmReceiptRequest());   // 월 집계 줄을 만들어 둔다
        var (both, one, met) = (0, 0, 0);
        for (var round = 0; round < 10; round++)
        {
            var race = await w.RaceFirstStockRowAsync(bothAtEmptyRow: round % 2 == 0);
            if (race.Met) met++;
            if (await w.AssertRaceAsync(race)) both++;
            else one++;
        }

        Console.WriteLine($"[첫 재고 줄] 둘 다 {both} · 한쪽 교착 {one} · 겹침 {met} / 10");
        Assert.True(met > 0, "두 확정이 한 번도 겹치지 않았습니다.");
    }

    [Fact(DisplayName = "재고 줄이 없는 상품의 매입 둘이 겹쳐 한쪽이 교착으로 되돌아감 — 그 전표는 초안, 재고 · 원장 · 분개는 된 쪽만. 다시 확정하면 합이 됨")]
    public async Task ConfirmTwoReceipts_FirstStockRow_Deadlock()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConfirmTwoReceipts_FirstStockRow_Deadlock));
        if (w is null) return;
        await w.Purchase.ConfirmReceiptAsync((await w.ReceiptAsync(await w.ItemAsync(), 1m, w.Main)).ReceiptId, new ConfirmReceiptRequest());
        await w.ManyLinesAsync();

        var race = await w.RaceFirstStockRowAsync(bothAtEmptyRow: false, deadlock: true);

        Assert.True(race.Met, "두 확정이 겹치지 않았습니다.");
        Assert.False(await w.AssertRaceAsync(race), "교착이 생기지 않아 되돌아간 쪽을 보지 못했습니다.");
        await w.Purchase.ConfirmReceiptAsync(race.First.Error is null ? race.Second.Doc : race.First.Doc, new ConfirmReceiptRequest());
        Assert.Equal(8m, await w.StockOfAsync(race.Item, w.Main));
    }

    [Fact(DisplayName = "지운 자재가 든 BOM의 자동발주를 [매입까지]로 — 발주서는 남아도 재고 · 원장 · 분개 그대로, 줄 돈 0, 확정된 매입 0")]
    public async Task AutoOrder_DeletedMaterial_NothingBought()
    {
        await using var w = await World.OpenAsync(_fx, nameof(AutoOrder_DeletedMaterial_NothingBought));
        if (w is null) return;
        var (item, _, supplier) = await w.ShortFromAsync("자재상");
        await w.StockAsync(item, w.Main, 1m);
        var (bom, _) = await w.RecipeAsync(item);
        await w.DeleteItemAsync(item);
        var before = await w.FootprintAsync();

        var results = await w.SalesWithPurchase.CreateAutoOrdersAsync(ThroughScreen(await w.Bom.GetAssembleAutoOrderCandidatesAsync(bom, w.T, 4m)), w.T, autoReceive: true);

        var ordered = await w.OrderedAsync(supplier);
        Assert.Equal((1, 0, 0m), ordered);   // 매입 초안도 남지 않는다
        Assert.Equal(0, await w.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM purchase_receipts WHERE tenant_id = @T AND status <> 'draft'", new { w.T }));
        Assert.Equal(1m, await w.StockOfAsync(item, w.Main));
        Assert.Equal(before, await w.FootprintAsync());
        var made = Assert.Single(results);
        Assert.False(made.Success);
        Assert.Contains("지운 상품입니다", made.Reason);
    }

    [Fact(DisplayName = "같은 전표 번호로 월 집계에 두 번 더함 — 금액은 한 번만 늘고, 다른 전표는 더해짐")]
    public async Task MonthlySummary_SameDocTwice_AddedOnce()
    {
        await using var w = await World.OpenAsync(_fx, nameof(MonthlySummary_SameDocTwice_AddedOnce));
        if (w is null) return;
        async Task<bool> AddAsync(string doc, decimal amount)
        {
            await using var tx = await w.Db.BeginTransactionAsync();
            var added = await MonthlySummaryGuard.TryApplyAsync(w.Db, tx, w.T, Day, "purchase_receipt_confirmed", doc, MonthlySummaryGuard.SummaryField.TotalPurchase, amount);
            await tx.CommitAsync();
            return added;
        }

        var added = (await AddAsync("전표-1", 1_000m), await AddAsync("전표-1", 1_000m));

        Assert.Equal((0m, 1_000m), await w.MonthTotalsAsync());
        Assert.Equal((true, false), added);
        Assert.True(await AddAsync("전표-2", 500m));
        Assert.Equal((0m, 1_500m), await w.MonthTotalsAsync());
    }

    [Fact(DisplayName = "판매 하나와 매입 하나를 확정 — 월 집계의 판매 · 매입이 그 전표의 공급가 합계와 같음(세금은 안 들어감)")]
    public async Task MonthlySummary_AfterConfirm_EqualsSupply()
    {
        await using var w = await World.OpenAsync(_fx, nameof(MonthlySummary_AfterConfirm_EqualsSupply));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (delivery, _) = await w.DeliveryAsync(null, null, item, 7m, w.Main);
        var (receipt, _) = await w.ReceiptAsync(item, 4m, w.Main);

        await w.ConfirmDeliveryAsync(delivery);
        await w.Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());

        var supply = await w.Db.QuerySingleAsync<(decimal, decimal)>("""
            SELECT (SELECT SUM(supply_amount) FROM sales_delivery_items WHERE delivery_id = @delivery), (SELECT SUM(supply_amount) FROM purchase_receipt_items WHERE receipt_id = @receipt)
            """, new { delivery, receipt });
        Assert.Equal((700m, 400m), supply);
        Assert.Equal(supply, await w.MonthTotalsAsync());
    }

    private sealed record FirstRowRace(string Item, (string Doc, decimal Qty, Exception? Error) First, (string Doc, decimal Qty, Exception? Error) Second, bool Met, decimal OwedBefore);

    private sealed partial class World
    {
        /// <summary>저장을 <paramref name="stopAt"/> 문장에서 멈춰 세우고, 그 사이 조립을 시작해 끝나거나 멈출 때까지 본 뒤 놓는다. 둘 다 되어야 한다.</summary>
        public async Task AssembleWhileSavingAsync((string Sql, object Arg) hold, string stopAt, string bom, CreateBomDto body, decimal produceQty)
        {
            var (saver, maker) = (await OwnBomServiceAsync(), await OwnBomServiceAsync());
            await using var gate = await HoldAsync(hold);
            var save = Record.ExceptionAsync(() => saver.UpdateAsync(bom, body, T));
            await WaitBlockedAsync(1, save);
            Assert.Contains(stopAt, await WaitingSqlAsync());   // 다른 자리에서 섰으면 이 시험이 재려는 겹침이 아니다

            var make = Record.ExceptionAsync(() => maker.AssembleAsync(new BomAssembleDto { BomId = bom, ProduceQty = produceQty }, T, "u"));
            // 조립은 BOM을 읽은 뒤 저장이 끝나기를 기다리거나, 기다리지 않고 끝난다. 어느 쪽이든 저장은 아직 커밋 앞이어야 겹친 것이다.
            if (await BlockedOrDoneAsync(2, make)) Assert.Contains("FROM bom_headers h JOIN items i", await WaitingSqlAsync());
            Assert.False(save.IsCompleted, "저장이 먼저 끝나 조립과 겹치지 않았습니다.");

            await gate.CommitAsync();
            Assert.Null(await save);
            Assert.Null(await make);
        }

        private async Task<BomService> OwnBomServiceAsync() => new(await SideAsync(), Mock.Of<IEventPublisher>(), Mock.Of<IAuditService>());

        /// <summary>자재마다 줄어든 재고 · 나간 원장 · 금액, 완제품의 재고 · 들어온 원장 · 금액, 분개의 차변 · 대변.</summary>
        public async Task<string> AssembledBooksAsync(string product, string[] materials)
        {
            var parts = new List<string>();
            foreach (var item in materials.Append(product))
            {
                var (qty, amount) = await Db.QuerySingleAsync<(decimal, decimal)>("""
                    SELECT COALESCE(SUM(qty_out - qty_in), 0), COALESCE(SUM(supply_amount), 0) FROM stock_ledger
                     WHERE tenant_id = @T AND item_id = @item AND source_type = 'bom_production'
                    """, new { T, item });
                parts.Add($"{(item == product ? 0m : 100m) - await StockOfAsync(item, Main):0.##}:{qty:0.##}:{amount:0.##}");
            }
            var (debit, credit) = await Db.QuerySingleAsync<(decimal, decimal)>("""
                SELECT COALESCE(SUM(l.debit_amount), 0), COALESCE(SUM(l.credit_amount), 0) FROM journal_entries e JOIN journal_lines l ON l.entry_id = e.entry_id
                 WHERE e.tenant_id = @T AND e.source_type = 'bom_production'
                """, new { T });
            return $"{string.Join(" | ", parts)} | {debit:0.##}={credit:0.##}";
        }

        /// <summary>단가 100원인 자재를 그만큼 써서 <paramref name="made"/>개를 만들었을 때의 위 글.</summary>
        public static string AssembledBooks(decimal made, params decimal[] used)
        {
            var total = used.Sum() * 100m;
            return $"{string.Join(" | ", used.Select(u => $"{u:0.##}:{u:0.##}:{u * 100m:0.##}"))} | {-made:0.##}:{-made:0.##}:{total:0.##} | {total:0.##}={total:0.##}";
        }

        /// <summary>시험 달(2026년 11월) 월 집계의 판매 · 매입.</summary>
        public Task<(decimal Sales, decimal Purchase)> MonthTotalsAsync() => Db.QuerySingleAsync<(decimal, decimal)>(
            "SELECT total_sales, total_purchase FROM monthly_summary WHERE tenant_id = @T AND `year_month` = '202611'", new { T });

        /// <summary>실사 화면의 품목 칸에 더해지는 「지웠지만 재고가 남은 상품」.</summary>
        public Task<List<ItemListDto>> CountableDeletedAsync() => new ItemService(Db, Mock.Of<IAuditService>(), Mock.Of<IServiceProvider>()).GetDeletedStockedAsync(T);

        /// <summary>그 상품이 재고현황 · 창고별 · 실사 품목 칸에 몇 줄 보이나.</summary>
        public async Task<(int Current, int Warehouse, int Count)> ShownAsync(string item)
        {
            var status = new StockStatusQuery(Db);
            return ((await status.GetAsync("current", T)).Count(r => r.ItemId == item), (await status.GetAsync("warehouse", T)).Count(r => r.ItemId == item),
                (await CountableDeletedAsync()).Count(i => i.ItemId == item));
        }

        /// <summary>
        /// 새 상품의 매입 3개와 5개를 두 연결로 확정한다. 앞선 쪽은 첫 재고 줄을 넣고 월 집계에서 멈춰 커밋 앞이고, 다른 쪽은 그 재고 줄을 기다린다.
        /// </summary>
        /// <param name="bothAtEmptyRow">둘 다 재고 줄의 빈자리 앞에 세웠다가 함께 놓는다. 어느 쪽이 앞설지는 정하지 않는다.</param>
        /// <param name="deadlock">월 집계를 쥔 연결이 늦은 쪽의 전표를 달라고 해 셋이 서로를 기다리게 한다. 그 연결은 줄을 많이 고쳐 두어 DB가 되돌릴 쪽으로 고르지 않는다.</param>
        public async Task<FirstRowRace> RaceFirstStockRowAsync(bool bothAtEmptyRow, bool deadlock = false)
        {
            var item = await ItemAsync();
            var ((a, _), (b, _)) = (await ReceiptAsync(item, 3m, Main), await ReceiptAsync(item, 5m, Main));
            var owed = await OwedAsync();
            var (confirmA, confirmB) = (await ConfirmLaterAsync(true, a), await ConfirmLaterAsync(true, b));
            await using var month = await HoldAsync(("SELECT summary_id FROM monthly_summary WHERE tenant_id = @T AND `year_month` = '202611' FOR UPDATE", new { T }));
            var side = month.Connection!;
            if (deadlock) await side.ExecuteAsync("UPDATE sales_delivery_items SET qty = qty + 1 WHERE tenant_id = @T", new { T }, month);
            await using var empty = await (await SideAsync()).BeginTransactionAsync();
            if (bothAtEmptyRow)
                await empty.Connection!.ExecuteAsync("SELECT stock_id FROM item_stock FORCE INDEX (uk_tenant_item_wh) WHERE tenant_id = @T AND item_id = @item FOR UPDATE", new { T, item }, empty);

            var one = Record.ExceptionAsync(confirmA);
            await WaitBlockedAsync(1, one);
            var two = Record.ExceptionAsync(confirmB);
            await WaitBlockedAsync(2, two);
            if (bothAtEmptyRow) Assert.Equal(3, (await WaitingSqlAsync())!.Split("INTO item_stock").Length);   // 둘 다 첫 재고 줄 앞에 섰다
            await empty.CommitAsync();

            var met = await StockRowWaitAsync(one, two);
            if (deadlock) await side.ExecuteScalarAsync<string?>("SELECT receipt_id FROM purchase_receipts WHERE receipt_id = @b FOR UPDATE", new { b }, month);
            await month.CommitAsync();
            return new(item, (a, 3m, await one), (b, 5m, await two), met, owed);
        }

        /// <summary>한 확정이 첫 재고 줄에서, 월 집계 앞에 멈춘 다른 확정의 잠금을 기다리는가. 잠금을 쥔 쪽이 누구인지는 엔진의 표에서 읽는다.</summary>
        private async Task<bool> StockRowWaitAsync(Task<Exception?> one, Task<Exception?> two)
        {
            for (var i = 0; i < 100; i++)
            {
                if (await Db.ExecuteScalarAsync<int>("""
                    SELECT COUNT(*) FROM information_schema.INNODB_LOCK_WAITS x
                      JOIN information_schema.INNODB_TRX late ON late.trx_id = x.requesting_trx_id
                      JOIN information_schema.INNODB_TRX early ON early.trx_id = x.blocking_trx_id
                     WHERE late.trx_query LIKE '%INTO item_stock%' AND early.trx_query LIKE '%INTO monthly_summary%'
                    """) > 0) return true;
                // 먼저 끝난 쪽이 교착으로 되돌아갔으면 둘이 만난 것이다.
                if (one.IsCompleted || two.IsCompleted) return IsDeadlock(one.IsCompleted ? await one : await two);
                await Task.Delay(100);
            }
            return false;
        }

        private static bool IsDeadlock(Exception? error) => error?.GetBaseException() is MySqlException { ErrorCode: MySqlErrorCode.LockDeadlock };

        private Task<decimal> OwedAsync() => Db.ExecuteScalarAsync<decimal>("SELECT COALESCE(SUM(total_purchase), 0) FROM partner_balance WHERE tenant_id = @T AND partner_id = @Partner", new { T, Partner });

        /// <summary>된 전표는 원장 한 줄 · 분개 · 재고가 있고, 교착으로 되돌아간 전표는 초안에 장부 0인지 본다. 둘 다 됐으면 true.</summary>
        public async Task<bool> AssertRaceAsync(FirstRowRace race)
        {
            var docs = new[] { race.First, race.Second };
            foreach (var (doc, qty, error) in docs)
            {
                Assert.True(error is null || IsDeadlock(error), $"교착이 아닌 오류: {error}");
                var books = await Db.QuerySingleAsync<(string, long, decimal, decimal, decimal)>("""
                    SELECT r.status,
                           (SELECT COUNT(*) FROM stock_ledger l WHERE l.tenant_id = @T AND l.source_id = @doc),
                           (SELECT COALESCE(SUM(l.qty_in - l.qty_out), 0) FROM stock_ledger l WHERE l.tenant_id = @T AND l.source_id = @doc),
                           (SELECT COALESCE(SUM(j.debit_amount), 0) FROM journal_entries e JOIN journal_lines j ON j.entry_id = e.entry_id WHERE e.tenant_id = @T AND e.source_id = @doc),
                           (SELECT COALESCE(SUM(j.credit_amount), 0) FROM journal_entries e JOIN journal_lines j ON j.entry_id = e.entry_id WHERE e.tenant_id = @T AND e.source_id = @doc)
                      FROM purchase_receipts r WHERE r.receipt_id = @doc
                    """, new { T, doc });
                Assert.Equal(error is null ? ("confirmed", 1L, qty, qty * 110m, qty * 110m) : ("draft", 0L, 0m, 0m, 0m), books);
            }
            var done = docs.Where(d => d.Error is null).Sum(d => d.Qty);
            Assert.True(done > 0m, "둘 다 되돌아갔습니다.");
            Assert.Equal((done, done * 110m), (await StockOfAsync(race.Item, Main), await OwedAsync() - race.OwedBefore));
            return docs.All(d => d.Error is null);
        }
    }
}
