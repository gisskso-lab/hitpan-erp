using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Services;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

// 직원 경비 갚기(7단계 6번 · CTO 판정 13). 실제 DB. 끝은 늘 「비용 = 실제로 쓴 돈 · 미지급금 0 · 현금 = 나간 돈」이다.
public sealed partial class CommonJournalGateTests
{
    private const string DoubleCostCheck = "비용으로 두 번 적힌 듯한 직원 경비";
    private const string OldUnpaidCheck = "60일 넘게 안 갚은 직원 경비";
    private static readonly DateTime Spent = new(2026, 11, 5);
    private static readonly DateTime Payday = new(2026, 11, 25);

    /// <summary>직원이 제 돈으로 쓴 교통비. 회계 화면의 개인카드이거나 직원이 올린 신청이다.</summary>
    private static async Task<string> SpendAsync(MySqlConnection db, string t, decimal amount, DateTime? day = null, bool approve = true,
        ExpenseSource source = ExpenseSource.EmployeeRequest, string method = "personal")
    {
        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync(source == ExpenseSource.Finance
            ? "INSERT INTO expenses (expense_id, tenant_id, expense_date, employee_id, category, description, amount, payment_method) VALUES (@id, @t, @day, 'E1', '교통비', '택시', @amount, @method)"
            : "INSERT INTO hr_expense_requests (request_id, tenant_id, employee_id, request_date, category, description, amount) VALUES (@id, @t, 'E1', @day, '교통비', '택시', @amount)",
            new { id, t, day = day ?? Spent, amount, method });
        if (approve) await ApproveSpentAsync(db, t, id, source);
        return id;
    }

    private static Task ApproveSpentAsync(MySqlConnection db, string t, string id, ExpenseSource source = ExpenseSource.EmployeeRequest) => InTxAsync(db, async tx =>
    {
        await db.ExecuteAsync(source == ExpenseSource.Finance
            ? "UPDATE expenses SET approval_status='approved' WHERE expense_id=@id" : "UPDATE hr_expense_requests SET status='approved' WHERE request_id=@id", new { id }, tx);
        await ExpenseJournalPoster.PostExpenseAsync(db, tx, t, source, id, "u", default);
    });

    private static readonly string Travel = ExpenseJournalPoster.ResolveExpenseAccount("교통비");

    /// <summary>비용 · 미지급금 · 보통예금 · 현금의 분개 합.</summary>
    private static async Task<(decimal Cost, decimal Owed, decimal Bank, decimal Cash)> BooksAsync(MySqlConnection db, string t)
        => (await NetAsync(db, t, Travel), await NetAsync(db, t, "25300"), await NetAsync(db, t, "10300"), await NetAsync(db, t, "10100"));

    private static CreateCashbookRequest Repay(decimal amount, string account, DateTime? day = null, string method = "bank_transfer", params string[] picked)
    {
        var req = Money("expense", amount, method, account, day ?? Payday);
        if (picked.Length > 0) req.RepaidExpenseIds = picked.ToList();
        return req;
    }

    [Theory(DisplayName = "직원 경비 1 — 승인된 경비를 갚으며 비용을 고르면 먼저 묻고, 갚은 돈이면 비용은 한 번 · 미지급금 0")]
    [InlineData(ExpenseSource.EmployeeRequest)]
    [InlineData(ExpenseSource.Finance)]
    public async Task Repaid_1_AsksThenClears(ExpenseSource source)
    {
        await using var db = await OpenAsync(nameof(Repaid_1_AsksThenClears));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        var expense = await SpendAsync(db, t, 50_000m, source: source);

        var asked = await svc.CreateCashbookAsync(Repay(50_000m, Travel), t, "u");
        Assert.True(asked.Id is null, $"묻지 않고 적음 {await BooksAsync(db, t)}");
        var one = Assert.Single(asked.UnpaidExpenses);
        Assert.Equal((expense, 50_000m, Spent, "택시", false), (one.ExpenseId, one.Amount, one.ExpenseDate, one.Description, one.Pending));
        Assert.Equal("0줄 · 1분개", await CountsAsync(db, t));

        var id = (await svc.CreateCashbookAsync(Repay(50_000m, Travel, picked: expense), t, "u")).Id!;
        Assert.Equal("10300:0.00:50000.00|25300:50000.00:0.00", await CashbookEntryAsync(db, t, "cashbook", id));
        Assert.Equal((50_000m, 0m, -50_000m, 0m), await BooksAsync(db, t));
        var row = Assert.Single(await svc.GetCashbookAsync(t, null, null));
        Assert.Equal((false, "직원에게 갚은 경비"), (row.Linked, row.MoneyName));
        Assert.Equal("OK", await CheckAsync(svc, t, LinkedCheck));
        Assert.Equal("OK", await CheckAsync(svc, t, DoubleCostCheck));
    }

    [Fact(DisplayName = "직원 경비 2 — 모아서 갚으면 경비마다 한 줄 · 분개 하나 · 미지급금 0, 합이 다르면 거절하고 아무것도 안 남는다")]
    public async Task Repaid_2_Together()
    {
        await using var db = await OpenAsync(nameof(Repaid_2_Together));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        var a = await SpendAsync(db, t, 50_000m);
        var b = await SpendAsync(db, t, 70_000m, Spent.AddDays(1), source: ExpenseSource.Finance);

        var asked = await svc.CreateCashbookAsync(Repay(120_000m, Travel), t, "u");
        Assert.True(asked.UnpaidExpenses.Count == 2, $"묻지 않고 적음 {await BooksAsync(db, t)}");

        foreach (var wrong in new[] { Repay(120_000m, Travel, picked: a), Repay(100_000m, Travel, picked: new[] { a, a }), Repay(120_000m, Travel, picked: new[] { a, b, "없는 경비" }) })
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreateCashbookAsync(wrong, t, "u"));
        Assert.Equal("0줄 · 2분개", await CountsAsync(db, t));

        await svc.CreateCashbookAsync(Repay(120_000m, Travel, picked: new[] { a, b }), t, "u");
        Assert.Equal("2줄 · 4분개", await CountsAsync(db, t));
        Assert.Equal((120_000m, 0m, -120_000m, 0m), await BooksAsync(db, t));
        Assert.Equal(-120_000m, (await svc.GetCashbookAsync(t, null, null)).First().Balance);
    }

    [Fact(DisplayName = "직원 경비 3 — 일부만 갚아도 묻고, [고르지 않고 적기]면 남은 미지급금만 남는다")]
    public async Task Repaid_3_Partly()
    {
        await using var db = await OpenAsync(nameof(Repaid_3_Partly));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        await SpendAsync(db, t, 50_000m);

        var asked = await svc.CreateCashbookAsync(Repay(30_000m, Travel), t, "u");
        Assert.True(asked.UnpaidExpenses.Count == 1, $"묻지 않고 적음 {await BooksAsync(db, t)}");

        var req = Repay(30_000m, "25300");
        req.MoneyKind = CashbookMoneyKind.ExpenseRepaid;
        Assert.Single((await svc.CreateCashbookAsync(req, t, "u")).UnpaidExpenses);
        req.WithoutPicking = true;
        Assert.NotNull((await svc.CreateCashbookAsync(req, t, "u")).Id);
        Assert.Equal((50_000m, -20_000m, -30_000m, 0m), await BooksAsync(db, t));
    }

    [Theory(DisplayName = "직원 경비 4 — 승인 전에 갚아도 승인한 뒤 비용 한 번 · 미지급금 0 · 나간 현금이 장부에 있다")]
    [InlineData("cash", "81200", 0)]
    [InlineData("cash", "", 0)]
    [InlineData("bank_transfer", "13400", 20)]
    public async Task Repaid_4_BeforeApproval(string method, string account, int daysLater)
    {
        await using var db = await OpenAsync(nameof(Repaid_4_BeforeApproval));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        var expense = await SpendAsync(db, t, 55_000m, approve: false);
        var day = Spent.AddDays(daysLater);

        var asked = await svc.CreateCashbookAsync(Repay(55_000m, account, day, method), t, "u");
        // 앞에는 [같은 돈]으로 이어져 나간 현금이 장부에 안 적혔다
        if (asked.Candidates.Count > 0)
        {
            var old = Repay(55_000m, account, day, method);
            (old.SameDocType, old.SameDocId) = ("expense", expense);
            await svc.CreateCashbookAsync(old, t, "u");
        }
        else
        {
            Assert.True(asked.UnpaidExpenses.Count == 1 && asked.UnpaidExpenses[0].Pending, "묻지 않음");
            await svc.CreateCashbookAsync(Repay(55_000m, account, day, method, expense), t, "u");
        }
        Assert.Equal("WARN", await CheckAsync(svc, t, LinkedCheck));   // 승인 전이라 경비는 아직 장부에 없다
        await ApproveSpentAsync(db, t, expense);
        Assert.Equal((55_000m, 0m, method == "cash" ? 0m : -55_000m, method == "cash" ? -55_000m : 0m), await BooksAsync(db, t));
        Assert.Equal("OK", await CheckAsync(svc, t, LinkedCheck));
    }

    [Theory(DisplayName = "직원 경비 4 — 승인하면 미지급금으로 적힐 경비는 출납장 줄도 카드일 때만 [같은 돈]으로 잇는다")]
    [InlineData("card", "card", true)]
    [InlineData("personal", "card", true)]
    [InlineData("card", "bank_transfer", false)]
    [InlineData("card", "cash", false)]
    public async Task Repaid_4_SameMoneyOnlyForCard(string expenseMethod, string method, bool same)
    {
        await using var db = await OpenAsync(nameof(Repaid_4_SameMoneyOnlyForCard));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        await SpendAsync(db, t, 9_000m, approve: false, source: ExpenseSource.Finance, method: expenseMethod);
        var result = await Finance(db).CreateCashbookAsync(Repay(9_000m, "19900", Spent, method), t, "u");
        Assert.Equal((same ? 1 : 0, 0, !same), (result.Candidates.Count, result.UnpaidExpenses.Count, result.Id is not null));
    }

    [Fact(DisplayName = "직원 경비 5 — 갚은 뒤 반려하면 알리고, 갚은 줄을 지우면 모두 되돌아가고 다시 묻는다")]
    public async Task Repaid_5_RejectAndDelete()
    {
        await using var db = await OpenAsync(nameof(Repaid_5_RejectAndDelete));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        var expense = await SpendAsync(db, t, 40_000m);
        var id = (await svc.CreateCashbookAsync(Repay(40_000m, Travel, picked: expense), t, "u")).Id!;
        Assert.Equal((40_000m, 0m, -40_000m, 0m), await BooksAsync(db, t));
        await svc.DeleteCashbookAsync(id, t);
        Assert.Equal((40_000m, -40_000m, 0m, 0m), await BooksAsync(db, t));
        Assert.Single((await svc.CreateCashbookAsync(Repay(40_000m, Travel), t, "u")).UnpaidExpenses);

        var pending = await SpendAsync(db, t, 7_000m, approve: false);
        await svc.CreateCashbookAsync(Repay(7_000m, Travel, picked: pending), t, "u");
        await db.ExecuteAsync("UPDATE hr_expense_requests SET status='rejected' WHERE request_id=@pending", new { pending });
        Assert.Equal("WARN", await CheckAsync(svc, t, LinkedCheck));
    }

    [Fact(DisplayName = "직원 경비 6 — 안 묻는 것: 합보다 1원 큰 돈 · 법인카드 경비 · 다른 회사 · 입금 · 카드 출금 · 이미 갚은 경비 · 넉 달 앞 경비 · 반려한 경비")]
    public async Task Repaid_6_NotAsked()
    {
        await using var db = await OpenAsync(nameof(Repaid_6_NotAsked));
        if (db is null) return;
        var svc = Finance(db);
        async Task QuietAsync(string t, CreateCashbookRequest req) => Assert.NotNull((await svc.CreateCashbookAsync(req, t, "u")).Id);

        var t = await MoneyTenantAsync(db);
        var expense = await SpendAsync(db, t, 50_000m);
        await QuietAsync(t, Repay(50_001m, Travel));
        await QuietAsync(t, Repay(49_999m, "13400"));            // 「먼저 내준 돈」은 금액이 똑같을 때만 묻는다
        await QuietAsync(t, Repay(50_000m, "19900"));            // 보증금은 비용이 아니다
        await QuietAsync(t, Repay(50_000m, Travel, method: "card"));
        await QuietAsync(t, Money("income", 50_000m, "bank_transfer", "", Payday));
        await QuietAsync(t, Repay(50_000m, Travel, picked: expense));
        await QuietAsync(t, Repay(50_000m, Travel));

        var other = await MoneyTenantAsync(db);
        await SpendAsync(db, other, 50_000m, source: ExpenseSource.Finance, method: "card");
        await SpendAsync(db, other, 50_000m, Payday.AddMonths(-3).AddDays(-1));
        await db.ExecuteAsync("UPDATE hr_expense_requests SET status='rejected' WHERE request_id=@id", new { id = await SpendAsync(db, other, 50_000m, approve: false) });
        await QuietAsync(other, Repay(50_000m, Travel));
        await SpendAsync(db, other, 50_000m, Payday.AddDays(10));   // 신청이 늦어 날짜가 뒤인 것은 묻는다
        Assert.Single((await svc.CreateCashbookAsync(Repay(50_000m, Travel), other, "u")).UnpaidExpenses);
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreateCashbookAsync(Repay(50_000m, Travel, picked: expense), other, "u"));
    }

    [Fact(DisplayName = "직원 경비 7 — 두 사람이 같은 경비를 동시에 갚아도 하나만 된다")]
    public async Task Repaid_7_Together()
    {
        await using var db = await OpenAsync(nameof(Repaid_7_Together));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        await using var other = new MySqlConnection(_fx.DbConnString());
        await other.OpenAsync();
        for (var i = 1; i <= 8; i++)
        {
            var expense = await SpendAsync(db, t, 1_000m * i);
            var errors = await Task.WhenAll(new[] { db, other }.Select(c => Task.Run(() => Record.ExceptionAsync(
                () => Finance(c).CreateCashbookAsync(Repay(1_000m * i, Travel, picked: expense), t, "u")))));
            Assert.Single(errors, e => e is not null);
        }
        Assert.Equal((36_000m, 0m, -36_000m, 0m), await BooksAsync(db, t));
    }

    [Fact(DisplayName = "직원 경비 8 — 비용을 먼저 적고 나중에 승인하면 정합성 검사가 알리고, 지우고 다시 적으면 괜찮다. [새로 쓴 돈]은 안 알린다")]
    public async Task Repaid_8_CostFirst()
    {
        await using var db = await OpenAsync(nameof(Repaid_8_CostFirst));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        var id = (await svc.CreateCashbookAsync(Repay(50_000m, Travel), t, "u")).Id!;
        var expense = await SpendAsync(db, t, 50_000m);
        Assert.Equal("WARN", await CheckAsync(svc, t, DoubleCostCheck));

        await svc.DeleteCashbookAsync(id, t);
        Assert.Equal("OK", await CheckAsync(svc, t, DoubleCostCheck));
        await svc.CreateCashbookAsync(Repay(50_000m, Travel, picked: expense), t, "u");
        Assert.Equal((50_000m, 0m, -50_000m, 0m), await BooksAsync(db, t));
        Assert.Equal("OK", await CheckAsync(svc, t, DoubleCostCheck));

        await SpendAsync(db, t, 30_000m);
        var fresh = Repay(30_000m, Travel);
        fresh.NewMoney = true;
        Assert.NotNull((await svc.CreateCashbookAsync(fresh, t, "u")).Id);
        Assert.Equal("OK", await CheckAsync(svc, t, DoubleCostCheck));
    }

    [Fact(DisplayName = "직원 경비 8 — [새로 쓴 돈]이라고 답한 줄도 나중에 넣은 지급과 겹치면 전처럼 알린다")]
    public async Task Repaid_8_NewMoneyStillCompared()
    {
        await using var db = await OpenAsync(nameof(Repaid_8_NewMoneyStillCompared));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        await SpendAsync(db, t, 30_000m);
        var fresh = Repay(30_000m, Travel, Day);
        fresh.NewMoney = true;
        await svc.CreateCashbookAsync(fresh, t, "u");
        await PayAsync(db, t, await SeedPartnerAsync(db, t, 0m), 30_000m, "bank_transfer");
        Assert.Equal("WARN", await TwiceAsync(svc, t));
    }

    [Fact(DisplayName = "직원 경비 8 — 60일 넘게 안 갚은 경비를 건수와 합계로 알리고, 갚으면 없어진다")]
    public async Task Repaid_8_OldUnpaid()
    {
        await using var db = await OpenAsync(nameof(Repaid_8_OldUnpaid));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        var old = DateTime.Today.AddDays(-61);
        // 이 판을 쓰기 시작한 날(출납장 분개가 처음 만들어진 날)보다 뒤의 경비만 센다
        await svc.CreateCashbookAsync(Cash("income", 1m, day: DateTime.Today), t, "u");
        await StartedAsync(db, t, 90);
        await SpendAsync(db, t, 1_000m, DateTime.Today.AddDays(-60));
        Assert.Equal("OK", await CheckAsync(svc, t, OldUnpaidCheck));
        var a = await SpendAsync(db, t, 50_000m, old);
        var b = await SpendAsync(db, t, 70_000m, old);
        var item = (await svc.CheckIntegrityAsync(t)).Items.Single(i => i.CheckName == OldUnpaidCheck);
        Assert.Equal("WARN", item.Status);
        Assert.Contains("2건 · 120,000원", item.Detail);
        await svc.CreateCashbookAsync(Repay(120_000m, Travel, DateTime.Today, picked: new[] { a, b }), t, "u");
        Assert.Equal("OK", await CheckAsync(svc, t, OldUnpaidCheck));
    }

    [Fact(DisplayName = "직원 경비 9 — 적요에 「카드」를 쓰고 비용을 고르면 카드 대금인지 묻고, 카드 대금이면 미지급금이 준다")]
    public async Task Repaid_9_CardBill()
    {
        await using var db = await OpenAsync(nameof(Repaid_9_CardBill));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        await SpendAsync(db, t, 80_000m, source: ExpenseSource.Finance, method: "card");
        CreateCashbookRequest Bill(decimal amount, string account)
        {
            var req = Repay(amount, account);
            req.Description = "국민카드 대금";
            return req;
        }

        var asked = await svc.CreateCashbookAsync(Bill(80_000m, "82500"), t, "u");
        Assert.True(asked.AskCardBill && asked.Id is null, "묻지 않고 적음");
        Assert.Equal("0줄 · 1분개", await CountsAsync(db, t));

        var no = Bill(1_000m, "82500");
        no.NotCardBill = true;
        Assert.NotNull((await svc.CreateCashbookAsync(no, t, "u")).Id);
        Assert.NotNull((await svc.CreateCashbookAsync(Bill(80_001m, "82500"), t, "u")).Id);   // 갚을 돈보다 크면 안 묻는다
        Assert.NotNull((await svc.CreateCashbookAsync(Repay(80_000m, "82500"), t, "u")).Id);     // 적요에 「카드」가 없다

        var yes = Bill(80_000m, "25300");
        yes.MoneyKind = CashbookMoneyKind.CardBill;
        Assert.NotNull((await svc.CreateCashbookAsync(yes, t, "u")).Id);
        Assert.Equal(0m, await NetAsync(db, t, "25300"));
    }
}
