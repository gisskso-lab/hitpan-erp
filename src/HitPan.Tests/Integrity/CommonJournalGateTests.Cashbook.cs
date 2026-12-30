using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

// 현금출납장 — 등록 · 삭제 분개, 같은 돈 두 번 적기 막기(결함 48), 앞 돈까지 셈한 잔액(결함 54). 실제 DB.
public sealed partial class CommonJournalGateTests
{
    private static FinanceService Finance(MySqlConnection db) => new(db, Mock.Of<IAuditService>(), Mock.Of<INotificationService>());

    private static CreateCashbookRequest Cash(string type, decimal amount, string method = "cash", DateTime? day = null)
        => new() { TxDate = day ?? Day, TxType = type, Amount = amount, PaymentMethod = method, Description = "시험 줄" };

    private static Task<decimal> NetAsync(MySqlConnection db, string t, string account) => db.ExecuteScalarAsync<decimal>(
        "SELECT COALESCE(SUM(debit_amount - credit_amount), 0) FROM journal_lines WHERE tenant_id=@t AND account_code=@account", new { t, account });

    private static Task<string?> CashbookEntryAsync(MySqlConnection db, string t, string type, string id) => db.ExecuteScalarAsync<string?>("""
        SELECT GROUP_CONCAT(CONCAT(l.account_code, ':', l.debit_amount, ':', l.credit_amount) ORDER BY l.account_code SEPARATOR '|')
          FROM journal_lines l JOIN journal_entries e ON e.entry_id = l.entry_id
         WHERE e.tenant_id=@t AND e.source_type=@type AND e.source_id=@id
        """, new { t, type, id });

    private static async Task<string> SeedCollectionAsync(MySqlConnection db, string t, decimal amount)
    {
        var id = Guid.NewGuid().ToString();
        await InTxAsync(db, tx => AutoJournalHelper.RecordCollectionAsync(db, tx, t, id, Day, null, amount, "cash", null, default));
        return id;
    }

    [Theory(DisplayName = "결함 48 출납장 등록 → 삭제 — 분개가 서고, 지우면 뒤집은 분개가 늘고 원래 줄은 그대로")]
    [InlineData("income", "cash", "10100:100000.00:0.00|25700:0.00:100000.00", "10100:0.00:100000.00|25700:100000.00:0.00")]
    [InlineData("income", "card", "10300:100000.00:0.00|25700:0.00:100000.00", "10300:0.00:100000.00|25700:100000.00:0.00")]
    [InlineData("expense", "cash", "10100:0.00:100000.00|13400:100000.00:0.00", "10100:100000.00:0.00|13400:0.00:100000.00")]
    [InlineData("expense", "bank_transfer", "10300:0.00:100000.00|13400:100000.00:0.00", "10300:100000.00:0.00|13400:0.00:100000.00")]
    [InlineData("expense", "card", "13400:100000.00:0.00|25300:0.00:100000.00", "13400:0.00:100000.00|25300:100000.00:0.00")]
    public async Task Cashbook_CreateThenDelete(string type, string method, string posted, string reversed)
    {
        await using var db = await OpenAsync(nameof(Cashbook_CreateThenDelete));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        var svc = Finance(db);

        var id = (await svc.CreateCashbookAsync(Cash(type, 100_000m, method), t, "u")).Id!;
        Assert.Equal(posted, await CashbookEntryAsync(db, t, "cashbook", id));

        await svc.DeleteCashbookAsync(id, t);
        await svc.DeleteCashbookAsync(id, t);   // 두 번 눌러도 되돌림은 하나
        Assert.Equal(posted, await CashbookEntryAsync(db, t, "cashbook", id));
        Assert.Equal(reversed, await CashbookEntryAsync(db, t, "cashbook_cancel", id));
        Assert.Equal(2, await EntryCountAsync(db, t));
        Assert.Empty(await svc.GetCashbookAsync(t, null, null));
    }

    [Fact(DisplayName = "결함 48 옛 출납장 줄(분개 없음)을 지우면 줄만 빠지고 분개는 늘지 않는다")]
    public async Task Cashbook_OldRow_DeleteWritesNoEntry()
    {
        await using var db = await OpenAsync(nameof(Cashbook_OldRow_DeleteWritesNoEntry));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        await db.ExecuteAsync("INSERT INTO cashbook (cashbook_id, tenant_id, tx_date, description, income_amount) VALUES (@id, @t, @Day, '옛 줄', 500)", new { id = "old-" + t[..8], t, Day });
        await Finance(db).DeleteCashbookAsync("old-" + t[..8], t);
        Assert.Empty(await Finance(db).GetCashbookAsync(t, null, null));
        Assert.Equal(0, await EntryCountAsync(db, t));
    }

    [Fact(DisplayName = "결함 48 같은 날 같은 금액의 수금이 있으면 먼저 묻는다 — [같은 돈]은 분개 +0, [다른 돈]은 +1")]
    public async Task Cashbook_SameMoney_AsksFirst()
    {
        await using var db = await OpenAsync(nameof(Cashbook_SameMoney_AsksFirst));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        var svc = Finance(db);
        var collection = await SeedCollectionAsync(db, t, 50_000m);

        // 방향 · 금액 · 현금 계정 · 날짜가 다르면 안 묻는다
        foreach (var other in new[] { Cash("expense", 50_000m), Cash("income", 50_001m), Cash("income", 50_000m, "bank_transfer"), Cash("income", 50_000m, day: Day.AddDays(1)) })
            Assert.NotNull((await svc.CreateCashbookAsync(other, t, "u")).Id);
        var before = await EntryCountAsync(db, t);

        var asked = await svc.CreateCashbookAsync(Cash("income", 50_000m), t, "u");
        Assert.Null(asked.Id);
        var candidate = Assert.Single(asked.Candidates);
        Assert.Equal(("collection", collection, 50_000m), (candidate.DocType, candidate.DocId, candidate.Amount));
        Assert.Equal(4, (await svc.GetCashbookAsync(t, null, null)).Count);

        var same = Cash("income", 50_000m);
        (same.SameDocType, same.SameDocId) = ("collection", collection);
        var id = (await svc.CreateCashbookAsync(same, t, "u")).Id!;
        Assert.Equal(before, await EntryCountAsync(db, t));
        Assert.Equal(("collection", collection), await db.QuerySingleAsync<(string, string)>(
            "SELECT ref_doc_type, ref_doc_id FROM cashbook WHERE cashbook_id=@id", new { id }));

        // 이미 이은 수금은 다시 후보가 되지 않고, 다시 이으려 해도 거절된다
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreateCashbookAsync(same, t, "u"));
        Assert.NotNull((await svc.CreateCashbookAsync(Cash("income", 50_000m), t, "u")).Id);
        Assert.Equal(before + 1, await EntryCountAsync(db, t));

        await svc.DeleteCashbookAsync(id, t);   // 이은 줄은 제 분개가 없어 되돌릴 것도 없다
        Assert.Equal(before + 1, await EntryCountAsync(db, t));
    }

    [Fact(DisplayName = "결함 48 취소한 수금은 후보가 아니다 · [다른 돈]은 분개를 적고 정합성 검사에 다시 안 걸린다")]
    public async Task Cashbook_DifferentMoney_And_Integrity()
    {
        await using var db = await OpenAsync(nameof(Cashbook_DifferentMoney_And_Integrity));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        var svc = Finance(db);

        var gone = await SeedCollectionAsync(db, t, 70_000m);
        await SeedEntryAsync(db, t, "collection_cancel", gone, new Line("10800", 70_000m, 0m, null, "x"), new Line("10100", 0m, 70_000m, null, "x"));
        Assert.NotNull((await svc.CreateCashbookAsync(Cash("income", 70_000m), t, "u")).Id);

        await SeedCollectionAsync(db, t, 50_000m);
        var different = Cash("income", 50_000m);
        different.DifferentMoney = true;
        Assert.NotNull((await svc.CreateCashbookAsync(different, t, "u")).Id);
        Assert.Equal(-120_000m, await NetAsync(db, t, "25700"));
        Assert.Equal("OK", await TwiceAsync(svc, t));

        // 출납장에 먼저 적고 수금을 나중에 넣은 것 — 등록할 때 못 잡고 여기서 보인다
        var first = (await svc.CreateCashbookAsync(Cash("income", 30_000m), t, "u")).Id!;
        await SeedCollectionAsync(db, t, 30_000m);
        Assert.Equal("WARN", await TwiceAsync(svc, t));
        await svc.DeleteCashbookAsync(first, t);
        Assert.Equal("OK", await TwiceAsync(svc, t));
    }

    // ── 카드로 낸 지급 ↔ 출납장 카드 출금 (CTO 판정 6) ─────────────────────

    private static Task<string> PayAsync(MySqlConnection db, string t, string partner, decimal amount, string method = "card")
        => new CollectionService(db, Mock.Of<IAuditService>()).CreatePaymentAsync(
            new CreatePaymentRequest { PartnerId = partner, PaymentDate = Day, Amount = amount, PaymentMethod = method, PaymentType = "purchase" }, t, "u");

    [Fact(DisplayName = "결함 48 카드로 낸 지급이 있으면 출납장 카드 출금을 묻는다 — [같은 돈]은 분개 +0, [다른 돈]은 +1, 지운 지급은 안 묻는다")]
    public async Task Cashbook_CardPayment_AsksFirst()
    {
        await using var db = await OpenAsync(nameof(Cashbook_CardPayment_AsksFirst));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        var partner = await SeedPartnerAsync(db, t, 0m);
        var svc = Finance(db);
        var payment = await PayAsync(db, t, partner, 50_000m);
        var before = await EntryCountAsync(db, t);

        var asked = await svc.CreateCashbookAsync(Cash("expense", 50_000m, "card"), t, "u");
        Assert.Null(asked.Id);
        var candidate = Assert.Single(asked.Candidates);
        Assert.Equal(("payment", payment, 50_000m, "시험 거래처"), (candidate.DocType, candidate.DocId, candidate.Amount, candidate.PartnerName));

        var same = Cash("expense", 50_000m, "card");
        (same.SameDocType, same.SameDocId) = ("payment", payment);
        var id = (await svc.CreateCashbookAsync(same, t, "u")).Id!;
        Assert.Equal(before, await EntryCountAsync(db, t));
        Assert.Equal(("payment", payment), await db.QuerySingleAsync<(string, string)>(
            "SELECT ref_doc_type, ref_doc_id FROM cashbook WHERE cashbook_id=@id", new { id }));

        await PayAsync(db, t, partner, 60_000m);
        before = await EntryCountAsync(db, t);
        var different = Cash("expense", 60_000m, "card");
        different.DifferentMoney = true;
        Assert.NotNull((await svc.CreateCashbookAsync(different, t, "u")).Id);
        Assert.Equal(before + 1, await EntryCountAsync(db, t));
        Assert.Equal("OK", await TwiceAsync(svc, t));   // 이은 줄도 [다른 돈]도 다시 묻지 않는다

        var gone = await PayAsync(db, t, partner, 70_000m);
        await new CollectionService(db, Mock.Of<IAuditService>()).DeletePaymentAsync(gone, t);
        Assert.NotNull((await svc.CreateCashbookAsync(Cash("expense", 70_000m, "card"), t, "u")).Id);
    }

    [Fact(DisplayName = "결함 48 카드 출금은 계좌이체 지급 · 급여를 묻지 않고, 카드 지급은 다른 수단 · 방향 · 금액 · 날짜를 묻지 않는다 — 카드 경비는 지금처럼 묻는다")]
    public async Task Cashbook_CardPayment_AsksNothingElse()
    {
        await using var db = await OpenAsync(nameof(Cashbook_CardPayment_AsksNothingElse));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        var partner = await SeedPartnerAsync(db, t, 0m);
        var svc = Finance(db);

        // 같은 날 같은 금액이 보통예금에서 나갔어도 카드로 낸 지급이 아니면 안 묻는다
        await PayAsync(db, t, partner, 40_000m, "bank_transfer");
        await InTxAsync(db, tx => AutoJournalHelper.RecordPayrollAsync(db, tx, t, Guid.NewGuid().ToString(), Day, 40_000m, 0m, "bank_transfer", null, null, default));
        Assert.Equal(2, await db.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM journal_lines WHERE tenant_id=@t AND account_code='10300' AND credit_amount=40000", new { t }));
        Assert.NotNull((await svc.CreateCashbookAsync(Cash("expense", 40_000m, "card"), t, "u")).Id);

        await PayAsync(db, t, partner, 50_000m);
        foreach (var other in new[] { Cash("expense", 50_000m), Cash("income", 50_000m, "card"), Cash("expense", 50_001m, "card"), Cash("expense", 50_000m, "card", Day.AddDays(1)) })
            Assert.NotNull((await svc.CreateCashbookAsync(other, t, "u")).Id);

        var expense = await InsertExpenseAsync(db, t, "식대", 30_000, 0, "card");
        // 승인과 분개는 한 거래라 「대기 중인데 분개가 있는 경비」는 생기지 않는다. 승인된 것으로 두어야 한 번만 묻는다(결함 48-나).
        await db.ExecuteAsync("UPDATE expenses SET approval_status = 'approved' WHERE expense_id = @expense", new { expense });
        await InTxAsync(db, tx => ExpenseJournalPoster.PostExpenseAsync(db, tx, t, ExpenseSource.Finance, expense, "u", default));
        var candidate = Assert.Single((await svc.CreateCashbookAsync(Cash("expense", 30_000m, "card"), t, "u")).Candidates);
        Assert.Equal(("expense", expense), (candidate.DocType, candidate.DocId));
    }

    [Fact(DisplayName = "결함 48 출납장 카드 출금을 먼저 적고 카드 지급을 나중에 넣으면 정합성 검사가 알리고, 나중 것이 계좌이체면 안 알린다")]
    public async Task Cashbook_CardPayment_Integrity()
    {
        await using var db = await OpenAsync(nameof(Cashbook_CardPayment_Integrity));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        var partner = await SeedPartnerAsync(db, t, 0m);
        var svc = Finance(db);

        await svc.CreateCashbookAsync(Cash("expense", 40_000m, "card"), t, "u");
        await PayAsync(db, t, partner, 40_000m, "bank_transfer");
        Assert.Equal("OK", await TwiceAsync(svc, t));

        var first = (await svc.CreateCashbookAsync(Cash("expense", 50_000m, "card"), t, "u")).Id!;
        await PayAsync(db, t, partner, 50_000m);
        Assert.Equal("WARN", await TwiceAsync(svc, t));
        await svc.DeleteCashbookAsync(first, t);
        Assert.Equal("OK", await TwiceAsync(svc, t));
    }

    private static async Task<string> TwiceAsync(FinanceService svc, string t)
        => (await svc.CheckIntegrityAsync(t)).Items.Single(i => i.CheckName == "현금출납장에 두 번 적힌 돈").Status;

    [Fact(DisplayName = "결함 48 마감한 달에는 출납장을 등록도 삭제도 못 하고, 줄과 분개가 그대로다")]
    public async Task Cashbook_ClosedMonth_Refused()
    {
        await using var db = await OpenAsync(nameof(Cashbook_ClosedMonth_Refused));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        var svc = Finance(db);
        var id = (await svc.CreateCashbookAsync(Cash("income", 1_000m), t, "u")).Id!;

        await SetClosingAsync(db, t, "closed");
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreateCashbookAsync(Cash("income", 2_000m), t, "u"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.DeleteCashbookAsync(id, t));
        Assert.Single(await svc.GetCashbookAsync(t, null, null));
        Assert.Equal(1, await EntryCountAsync(db, t));
    }

    [Fact(DisplayName = "결함 52 같은 계정코드를 다시 · 동시에 등록하면 하나만 들어가고 나머지는 「이미 있는 계정코드」 — 다른 회사는 됨")]
    public async Task Account_Duplicate_Refused()
    {
        await using var db = await OpenAsync(nameof(Account_Duplicate_Refused));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        static CreateAccountRequest Req(string code) => new() { AccountCode = code, AccountName = "시험 계정", AccountType = "expense" };

        await Finance(db).CreateAccountAsync(t, Req("99901"));
        Assert.Equal("이미 있는 계정코드입니다.", (await Assert.ThrowsAsync<InvalidOperationException>(() => Finance(db).CreateAccountAsync(t, Req("99901")))).Message);
        await Finance(db).CreateAccountAsync(await NewTenantAsync(db), Req("99901"));

        await using var other = new MySqlConnection(_fx.DbConnString());
        await other.OpenAsync();
        var errors = await Task.WhenAll(new[] { db, other }.Select(c => Record.ExceptionAsync(() => Finance(c).CreateAccountAsync(t, Req("99902")))));
        Assert.Equal("이미 있는 계정코드입니다.", Assert.Single(errors, e => e is not null)!.Message);
        Assert.Equal(2, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM accounts WHERE tenant_id=@t AND account_code LIKE '999%'", new { t }));
    }

    [Fact(DisplayName = "결함 54 기간을 좁혀도 잔액은 앞 돈까지 셈한 값이다")]
    public async Task Cashbook_Balance_IncludesEarlierMoney()
    {
        await using var db = await OpenAsync(nameof(Cashbook_Balance_IncludesEarlierMoney));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        var svc = Finance(db);
        await svc.CreateCashbookAsync(Cash("income", 100_000m, day: Day.AddDays(-40)), t, "u");
        await svc.CreateCashbookAsync(Cash("expense", 25_000m), t, "u");
        await svc.CreateCashbookAsync(Cash("income", 7m, day: Day.AddDays(1)), t, "u");

        Assert.Equal(75_000m, Assert.Single(await svc.GetCashbookAsync(t, Day, Day)).Balance);
        Assert.Equal(new[] { 75_007m, 75_000m, 100_000m }, (await svc.GetCashbookAsync(t, null, null)).Select(r => r.Balance));
    }
}
