using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261229 결함 46 — 매입 · 매입반품 분개가 품목의 집 계정으로 나뉘는지, DB 없이 제품 함수를 돌려 본다.
/// 실제 DB 로 보는 것은 <c>SalesPurchaseVoucherGateDbTests.StockAccount.cs</c>.
/// </summary>
public sealed class PurchaseStockAccountGateTests
{
    private static readonly DateTime Day = new(2026, 11, 10);

    [Fact(DisplayName = "결함 46 매입 확정 — 상품 104,000은 상품매입, 자재 10,000은 원재료, 완제품 5,000은 제품에 적음")]
    public async Task Confirm_SplitsByItem()
    {
        var db = Book(("상품", "product", 80_000m), ("면세상품", "product", 20_000m), ("상품", "product", 4_000m), ("자재", "material", 10_000m), ("완제품", "finished", 5_000m));
        await ConfirmAsync(db, 119_000m, 11_000m);
        Assert.Equal("14600:10000:0|15000:5000:0|50100:104000:0|17600:11000:0|23200:0:130000", Lines(db));
    }

    [Theory(DisplayName = "결함 46 매입 확정 — 줄 합과 전표 합이 다르면 그 차이는 상품매입, 품목 번호가 없는 줄도 상품매입")]
    [InlineData(10_000, "14600:10000:0|23200:0:10000")]                  // 같음
    [InlineData(10_001, "14600:10000:0|50100:1:0|23200:0:10001")]        // 전표가 1원 큼
    [InlineData(9_999, "14600:10000:0|50100:0:1|23200:0:9999")]          // 전표가 1원 작음 — 반대쪽에 양수로
    public async Task Confirm_RestGoesToPurchaseCost(int supply, string expected)
    {
        var db = Book(("자재", "material", 10_000m));
        await ConfirmAsync(db, supply, 0m);
        Assert.Equal(expected, Lines(db));
    }

    [Fact(DisplayName = "결함 46 매입 확정 — 줄이 없거나 품목 번호가 비었으면 전처럼 상품매입 한 줄")]
    public async Task Confirm_NoLines_OrNoItem()
    {
        var none = Book();
        await ConfirmAsync(none, 700m, 70m);
        Assert.Equal("50100:700:0|17600:70:0|23200:0:770", Lines(none));

        var blank = Book((null, null, 700m));
        await ConfirmAsync(blank, 700m, 70m);
        Assert.Equal("50100:700:0|17600:70:0|23200:0:770", Lines(blank));
    }

    [Theory(DisplayName = "결함 46 매입반품 확정 — 새 매입과 매입 없는 반품은 원재료에서, 옛 매입(상품매입에만 적힌 것)과 분개 없는 매입은 상품매입에서 뺌")]
    [InlineData("R", "14600,50100,17600", "23200:4400:0|14600:0:3000|50100:0:1000|17600:0:400")]
    [InlineData(null, "", "23200:4400:0|14600:0:3000|50100:0:1000|17600:0:400")]
    [InlineData("R", "50100,17600", "23200:4400:0|50100:0:4000|17600:0:400")]
    [InlineData("R", "", "23200:4400:0|50100:0:4000|17600:0:400")]
    public async Task Return_TakesFromWhereItWasPosted(string? receipt, string posted, string expected)
    {
        var db = Book(receipt, posted.Split(',', StringSplitOptions.RemoveEmptyEntries), ("자재", "material", 3_000m), ("상품", "product", 1_000m));
        await using var tx = await db.BeginTransactionAsync();
        await AutoJournalHelper.RecordPurchaseReturnAsync(db, tx, "t", "B", "매반-1", Day, "P", 4_000m, 400m, null, default);
        Assert.Equal(expected, Lines(db));
        Assert.All(db.WritesTo("INSERT INTO journal_lines"), l => Assert.Equal("P", l["PartnerId"]));   // 업체별 장부에서 보여야 한다
    }

    [Theory(DisplayName = "결함 46 수금 · 지급 삭제 — 되돌릴 분개가 없으면 지우되 활동 기록에 남기고, 이미 되돌렸으면 통째로 멈춤")]
    [InlineData("collection", false)]
    [InlineData("collection", true)]
    [InlineData("payment", false)]
    [InlineData("payment", true)]
    public async Task DeleteMoney_LeavesTrace(string kind, bool alreadyReversed)
    {
        var db = new ScriptedConnection((sql, args) =>
            sql.Contains("FROM journal_entries") && (string?)args["SourceType"] == $"{kind}_cancel" && alreadyReversed ? ScriptedRows.One("앞의 취소")
            : sql.Contains("FROM collections") ? new("PartnerId,Amount,Method,Date,SourceType", new object?[] { "P", 500m, "cash", Day, null })
            : sql.Contains("FROM payments") ? new("PartnerId,Amount,Method,Date,SourceType", new object?[] { "P", 500m, "cash", Day, null })
            : null);
        var audit = new Mock<IAuditService>();
        var service = new CollectionService(db, audit.Object);
        Task Delete() => kind == "collection" ? service.DeleteCollectionAsync("C", "t") : service.DeletePaymentAsync("C", "t");

        if (alreadyReversed)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(Delete);
            Assert.Equal((0, 1), (db.Commits, db.Rollbacks));
            Assert.Empty(audit.Invocations);
            return;
        }
        await Delete();
        Assert.Equal(1, db.Commits);
        Assert.Empty(db.WritesTo("INSERT INTO journal_"));
        Assert.Contains(audit.Invocations, i => i.Arguments.OfType<string>().Any(a => a.Contains("\"journal\":\"no_original\"")));
    }

    // ── 받침대 ──────────────────────────────────────────────────────

    private static async Task ConfirmAsync(ScriptedConnection db, decimal supply, decimal vat)
    {
        await using var tx = await db.BeginTransactionAsync();
        await AutoJournalHelper.RecordPurchaseConfirmAsync(db, tx, "t", "R", "매-1", Day, "P", supply, vat, null, default);
    }

    private static ScriptedConnection Book(params (string? Item, string? Type, decimal Supply)[] lines) => Book(null, Array.Empty<string>(), lines);

    /// <summary>전표 줄 · 품목 종류 · 원 매입이 적은 계정을 정해 두고, 차 · 대 합은 실제로 적힌 줄에서 센다.</summary>
    private static ScriptedConnection Book(string? receipt, string[] posted, params (string? Item, string? Type, decimal Supply)[] lines)
    {
        ScriptedConnection? db = null;
        db = new ScriptedConnection((sql, _) =>
            sql.Contains("FROM purchase_receipt_items") || sql.Contains("FROM purchase_return_items")
                ? new("ItemId,Supply", lines.Select(l => new object?[] { l.Item, l.Supply }).ToArray())
            : sql.Contains("FROM items") ? new("ItemId,ItemType", lines.Where(l => l.Item is not null).Select(l => (l.Item, l.Type)).Distinct().Select(l => new object?[] { l.Item, l.Type }).ToArray())
            : sql.Contains("SELECT receipt_id FROM purchase_returns") ? ScriptedRows.One(receipt)
            : sql.Contains("SELECT DISTINCT l.account_code") ? new("account_code", posted.Select(a => new object?[] { a }).ToArray())
            : sql.Contains("SUM(debit_amount)") ? new("d,c", new object?[] { Sum(db!, "Debit"), Sum(db!, "Credit") })
            : null);
        return db;
    }

    private static decimal Sum(ScriptedConnection db, string side) => db.WritesTo("INSERT INTO journal_lines").Sum(l => (decimal)l[side]!);

    private static string Lines(ScriptedConnection db)
        => string.Join('|', db.WritesTo("INSERT INTO journal_lines").Select(l => $"{l["AccountCode"]}:{l["Debit"]:0}:{l["Credit"]:0}"));
}
