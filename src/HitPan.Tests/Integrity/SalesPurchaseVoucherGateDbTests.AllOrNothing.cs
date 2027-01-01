using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20270101 — 늘 맞아야 하는 것. 장부를 바꾸는 일이 도중에 끊기면 아무것도 안 남고, 같은 일을 둘이 겹쳐 하면 한 번만 남는다.
/// 한 줄이라도 남는지 보려고 재고 · 분개 · 잔액 · 전표 · 수금 지급 표의 모든 칸을 견준다.
/// </summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Theory(DisplayName = "끊김 — 앞의 것을 적은 뒤 마지막 쪽 쓰기가 실패하면 아무것도 안 남고, 다시 누르면 됨")]
    [InlineData("판매 확정")]
    [InlineData("매출취소")]
    [InlineData("판매반품 확정")]
    [InlineData("판매반품 취소")]
    [InlineData("매입반품 확정")]
    [InlineData("매입반품 취소")]
    [InlineData("수금 등록")]
    [InlineData("수금 삭제")]
    [InlineData("지급 등록")]
    [InlineData("지급 삭제")]
    [InlineData("재고 이송")]
    [InlineData("조립")]
    public async Task Act_FailsMidway_LeavesNothing(string what)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Act_FailsMidway_LeavesNothing));
        if (w is null) return;
        var act = await w.BookActAsync(what);
        var before = await w.BooksAsync();

        // 분개의 대변 줄은 재고 · 잔액 뒤에 적힌다. 이송은 분개가 없어 받는 창고의 원장 줄이 마지막이다.
        var stop = what == "재고 이송" ? "stock_ledger FOR EACH ROW IF NEW.move_type = 'in' AND " : "journal_lines FOR EACH ROW IF NEW.credit_amount > 0 AND ";
        Exception? error = null;
        await w.WithTriggerAsync($"BEFORE INSERT ON {stop}NEW.tenant_id = '{w.T}' THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'gate stop'; END IF",
            async () => error = await Record.ExceptionAsync(act));

        Assert.Contains("gate stop", error?.ToString() ?? "(멈추지 않고 끝남)");
        Assert.Equal(before, await w.BooksAsync());

        await act();
        Assert.NotEqual(before, await w.BooksAsync());
        Assert.Equal("OK", (await w.StockCheckAsync()).Status);
    }

    [Theory(DisplayName = "겹침 — 같은 반품을 두 사람이 동시에 확정하면 하나만 되고 재고는 한 번만 움직임")]
    [InlineData(true, 90)]
    [InlineData(false, 100)]
    public async Task ConfirmReturnTwice_Overlap_OnlyOne(bool purchase, int stock)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConfirmReturnTwice_Overlap_OnlyOne));
        if (w is null) return;
        var (item, id) = await w.ReturnDraftAsync(purchase);
        Task<Func<Task>> Confirm() => purchase
            ? w.WithPurchaseAsync(p => p.ConfirmPurchaseReturnAsync(id, w.T, "u"))
            : w.WithSalesAsync(s => s.ConfirmSalesReturnAsync(id, w.T, "u"));

        var (first, second) = await w.OverlapAsync(w.HoldStock(item), await Confirm(), await Confirm());

        Assert.Null(first);
        Assert.IsType<InvalidOperationException>(second);
        await w.AssertStockAsync(item, main: stock, second: 0m);
        Assert.Equal(1, await w.LedgerCountAsync(id));
        Assert.Equal(1L, await w.Db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM journal_entries WHERE tenant_id = @T AND source_id = @id", new { w.T, id }));
    }

    [Theory(DisplayName = "겹침 — 반품취소 10과 그 상품 95개 판매가 동시에 오면 먼저 온 것만 되고 재고가 0 아래로 안 감")]
    [InlineData(true, 90)]
    [InlineData(false, 5)]
    public async Task CancelReturnAndSell_Overlap_OnlyOne(bool cancelFirst, int stock)
    {
        await using var w = await World.OpenAsync(_fx, nameof(CancelReturnAndSell_Overlap_OnlyOne));
        if (w is null) return;
        var (item, id) = await w.ReturnDraftAsync(purchase: false);
        await w.Sales.ConfirmSalesReturnAsync(id, w.T, "u");   // 100
        var cancel = await w.WithSalesAsync(s => s.CancelSalesReturnAsync(id, w.T, "u"));
        var sell = await w.ConfirmLaterAsync(purchase: false, await w.LinesAsync(purchase: false, (item, 95m, w.Main)));

        var (first, second) = await w.OverlapAsync(w.HoldStock(item), cancelFirst ? cancel : sell, cancelFirst ? sell : cancel);

        Assert.Null(first);
        Assert.StartsWith("재고가 부족", Assert.IsType<InvalidOperationException>(second).Message);
        await w.AssertStockAsync(item, main: stock, second: 0m);
    }

    [Theory(DisplayName = "겹침 — 같은 전표의 돈을 두 사람이 동시에 다 받거나 다 주면 하나만 되고 남은 돈 0")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SettleSameDocTwice_Overlap_OnlyOne(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(SettleSameDocTwice_Overlap_OnlyOne));
        if (w is null) return;
        var doc = purchase ? (await w.ReceiptAsync(await w.ItemAsync(), 10m, w.Main)).ReceiptId : (await w.SoldAsync(10m)).Delivery;
        if (purchase) await w.Purchase.ConfirmReceiptAsync(doc, new ConfirmReceiptRequest());   // 미지급이 장부에도 적히게 제품으로 확정한다
        async Task<Func<Task>> Settle()
        {
            var money = new CollectionService(await w.SideAsync(), Mock.Of<IAuditService>());
            return purchase ? () => money.CreatePaymentAsync(w.Pay(1_100m, doc), w.T, "u") : () => money.CreateCollectionAsync(w.Collect(1_100m, doc), w.T, "u");
        }

        var (first, second) = await w.OverlapAsync(World.HoldDoc(purchase, doc), await Settle(), await Settle());

        Assert.Null(first);
        Assert.IsType<InvalidOperationException>(second);
        Assert.Equal((1L, 1_100m), await w.Db.QuerySingleAsync<(long, decimal)>(
            $"SELECT COUNT(*), SUM(amount) FROM {(purchase ? "payments" : "collections")} WHERE tenant_id = @T AND is_active = 1", new { w.T }));
        if (purchase) await w.AssertPayableAsync(0m, 0m, "지급 하나만");
        else await w.AssertReceivableAsync(0m, 0m, "수금 하나만");
    }

    private sealed partial class World
    {
        private static readonly string[] BookTables =
        [
            "stock_ledger", "item_stock", "journal_entries", "journal_lines", "partner_balance", "monthly_summary", "collections", "payments",
            "sales_orders", "sales_order_items", "sales_deliveries", "sales_delivery_items", "sales_returns", "sales_return_items",
            "purchase_orders", "purchase_order_items", "purchase_receipts", "purchase_receipt_items", "purchase_returns", "purchase_return_items",
        ];

        private static (string Sql, object Arg) HoldDocSql(string table, string key, string doc) => ($"SELECT {key} FROM {table} WHERE {key} = @Doc FOR UPDATE", new { Doc = doc });

        public static (string Sql, object Arg) HoldDoc(bool purchase, string doc)
            => purchase ? HoldDocSql("purchase_receipts", "receipt_id", doc) : HoldDocSql("sales_deliveries", "delivery_id", doc);

        /// <summary>장부와 전표 표마다 줄 수와 모든 칸의 지문.</summary>
        public async Task<string> BooksAsync()
        {
            var columns = (await Db.QueryAsync<(string Table, string Column)>(
                "SELECT TABLE_NAME, COLUMN_NAME FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME IN @BookTables ORDER BY TABLE_NAME, ORDINAL_POSITION",
                new { BookTables })).ToLookup(x => x.Table, x => x.Column, StringComparer.OrdinalIgnoreCase);
            var marks = new List<string>();
            foreach (var table in BookTables)
            {
                Assert.NotEmpty(columns[table]);   // 표 이름이 틀리면 안 재고 지나가지 않게
                var cells = string.Join(", ", columns[table].Select(c => $"COALESCE(CAST(t.`{c}` AS CHAR), '~')"));
                var where = columns[table].Contains("tenant_id", StringComparer.OrdinalIgnoreCase) ? " WHERE t.tenant_id = @T" : "";
                marks.Add($"{table} " + await Db.ExecuteScalarAsync<string>($"SELECT CONCAT(COUNT(*), ':', COALESCE(SUM(CRC32(CONCAT_WS('|', {cells}))), 0)) FROM `{table}` t{where}", new { T }));
            }
            return string.Join("\n", marks);
        }

        /// <summary>재고 100에서 시작해 10개를 돌려주거나 돌려받기 바로 앞의 반품 초안.</summary>
        public async Task<(string Item, string Return)> ReturnDraftAsync(bool purchase)
        {
            if (!purchase)
            {
                var (sold, delivery, line) = await SoldAsync(10m);
                return (sold, await CreateSalesReturnAsync(delivery, (sold, line, 10m, false)));
            }
            var item = await ItemAsync(stock: 100m);   // 매입 확정은 상태만 바꾸는 도우미라 재고는 여기서 넣는다
            return (item, await CreateReturnAsync(await ConfirmedReceiptAsync(item, 10m, Main), (item, 10m, Main)));
        }

        public async Task<Func<Task>> BookActAsync(string what)
        {
            switch (what)
            {
                case "판매 확정":
                    var (draft, _) = await DraftAsync(purchase: false, await ItemAsync(stock: 100m), 10m);
                    return () => ConfirmDeliveryAsync(draft);
                case "매출취소":
                    var sold = (await SoldAsync(10m)).Delivery;
                    return () => Sales.CancelConfirmedDeliveryAsync(sold, T, "u");
                case "판매반품 확정" or "판매반품 취소":
                    var back = (await ReturnDraftAsync(purchase: false)).Return;
                    if (what == "판매반품 확정") return () => Sales.ConfirmSalesReturnAsync(back, T, "u");
                    await Sales.ConfirmSalesReturnAsync(back, T, "u");
                    return () => Sales.CancelSalesReturnAsync(back, T, "u");
                case "매입반품 확정" or "매입반품 취소":
                    var sent = (await ReturnDraftAsync(purchase: true)).Return;
                    if (what == "매입반품 확정") return () => Purchase.ConfirmPurchaseReturnAsync(sent, T, "u");
                    await Purchase.ConfirmPurchaseReturnAsync(sent, T, "u");
                    return () => Purchase.CancelPurchaseReturnAsync(sent, T, "u");
                case "수금 등록" or "수금 삭제":
                    var collect = Collect(1_100m, (await SoldAsync(10m)).Delivery);
                    if (what == "수금 등록") return () => Money.CreateCollectionAsync(collect, T, "u");
                    var collected = await Money.CreateCollectionAsync(collect, T, "u");
                    return () => Money.DeleteCollectionAsync(collected, T);
                case "지급 등록" or "지급 삭제":
                    var pay = Pay(1_100m, await ConfirmedReceiptAsync(await ItemAsync(), 10m, Main));
                    if (what == "지급 등록") return () => Money.CreatePaymentAsync(pay, T, "u");
                    var paid = await Money.CreatePaymentAsync(pay, T, "u");
                    return () => Money.DeletePaymentAsync(paid, T);
                case "재고 이송":
                    return await TransferLaterAsync(await ItemAsync(stock: 10m), Main, Second, 6m);
                case "조립":
                    var material = await ItemAsync(stock: 10m);
                    await Db.ExecuteAsync("UPDATE items SET purchase_price = 100 WHERE item_id = @material", new { material });
                    return await ProduceLaterAsync(material, 6m);
                default: throw new ArgumentOutOfRangeException(nameof(what), what, null);
            }
        }
    }
}
