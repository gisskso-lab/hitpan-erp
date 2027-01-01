using System;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Services;
using Moq;
using MySqlConnector;
using Xunit;
using HitPan.Application.Interfaces;

namespace HitPan.Tests.Integrity;

// 나눠 갚은 직원 경비 · 카드 줄에 이은 경비 · 옛 카드 지급에 이은 줄 · 판을 올리기 전 경비(DC-781). 실제 DB.
public sealed partial class CommonJournalGateTests
{
    /// <summary>직원 경비와 같은 날 같은 금액의 신용카드 출금을 적고 [같은 돈]으로 잇는다.</summary>
    private static async Task LinkCardAsync(FinanceService svc, string t, string expense, decimal amount)
    {
        var card = Repay(amount, "", Spent, "card");
        Assert.Equal(expense, Assert.Single((await svc.CreateCashbookAsync(card, t, "u")).Candidates).DocId);
        (card.SameDocType, card.SameDocId) = ("expense", expense);
        Assert.NotNull((await svc.CreateCashbookAsync(card, t, "u")).Id);
    }

    [Theory(DisplayName = "직원 경비 10 — 신용카드 줄에 이은 직원 경비는 아직 안 갚은 것이라, 갚을 때 묻고 비용과 화면 잔액이 한 번이다")]
    [InlineData(ExpenseSource.EmployeeRequest, false)]
    [InlineData(ExpenseSource.EmployeeRequest, true)]
    [InlineData(ExpenseSource.Finance, false)]
    [InlineData(ExpenseSource.Finance, true)]
    public async Task Repaid_10_LinkedToCardIsNotRepaid(ExpenseSource source, bool linkFirst)
    {
        await using var db = await OpenAsync(nameof(Repaid_10_LinkedToCardIsNotRepaid));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        var expense = await SpendAsync(db, t, 50_000m, approve: !linkFirst, source: source);
        await LinkCardAsync(svc, t, expense, 50_000m);
        if (linkFirst) await ApproveSpentAsync(db, t, expense, source);

        var asked = await svc.CreateCashbookAsync(Repay(50_000m, Travel), t, "u");
        Assert.True(asked.Id is null, $"묻지 않고 적음 {await BooksAsync(db, t)}");
        Assert.Equal(expense, Assert.Single(asked.UnpaidExpenses).ExpenseId);
        await svc.CreateCashbookAsync(Repay(50_000m, Travel, picked: expense), t, "u");
        Assert.Equal((50_000m, 0m, -50_000m, 0m), await BooksAsync(db, t));
        Assert.Equal(new[] { -50_000m, 0m }, (await svc.GetCashbookAsync(t, null, null)).Select(r => r.Balance));
        Assert.Equal("OK", await CheckAsync(svc, t, LinkedCheck));
        Assert.Equal("OK", await CheckAsync(svc, t, DoubleCostCheck));
        Assert.NotNull((await svc.CreateCashbookAsync(Repay(50_000m, Travel), t, "u")).Id);   // 갚은 뒤에는 안 묻는다
    }

    [Fact(DisplayName = "직원 경비 10 — 비용을 먼저 적은 뒤 경비를 신용카드 줄에 이어도 두 번 적힌 듯하다고 알린다")]
    public async Task Repaid_10_LinkedToCardIsStillChecked()
    {
        await using var db = await OpenAsync(nameof(Repaid_10_LinkedToCardIsStillChecked));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        await svc.CreateCashbookAsync(Repay(50_000m, Travel), t, "u");
        await LinkCardAsync(svc, t, await SpendAsync(db, t, 50_000m), 50_000m);
        Assert.Equal("WARN", await CheckAsync(svc, t, DoubleCostCheck));
    }

    /// <summary>이 판을 쓰기 시작한 날을 앞으로 당긴다. 출납장 분개가 처음 만들어진 날이다(시험 DB 준비).</summary>
    private static Task StartedAsync(MySqlConnection db, string t, int daysAgo)
        => db.ExecuteAsync("UPDATE journal_entries SET created_at = @at WHERE tenant_id = @t AND source_type = 'cashbook'", new { t, at = DateTime.Today.AddDays(-daysAgo).AddHours(9) });

    private static async Task<IntegrityItem> OldUnpaidAsync(FinanceService svc, string t)
        => (await svc.CheckIntegrityAsync(t)).Items.Single(i => i.CheckName == OldUnpaidCheck);

    [Theory(DisplayName = "직원 경비 11 — 나눠 갚으면 남은 금액으로 다시 묻고, 다 갚으면 비용 한 번 · 미지급금 0 · 더 묻지 않는다. 첫 줄을 지우면 그만큼 다시 남는다")]
    [InlineData(ExpenseSource.EmployeeRequest)]
    [InlineData(ExpenseSource.Finance)]
    public async Task Repaid_11_InParts(ExpenseSource source)
    {
        await using var db = await OpenAsync(nameof(Repaid_11_InParts));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        var expense = await SpendAsync(db, t, 50_000m, source: source);

        var first = (await svc.CreateCashbookAsync(Repay(30_000m, Travel, picked: expense), t, "u")).Id!;
        Assert.Equal("10300:0.00:30000.00|25300:30000.00:0.00", await CashbookEntryAsync(db, t, "cashbook", first));
        Assert.Equal((50_000m, -20_000m, -30_000m, 0m), await BooksAsync(db, t));
        Assert.Equal(20_000m, Assert.Single((await svc.CreateCashbookAsync(Repay(20_000m, Travel), t, "u")).UnpaidExpenses).Amount);

        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreateCashbookAsync(Repay(20_001m, Travel, picked: expense), t, "u"));
        Assert.Equal("1줄 · 2분개", await CountsAsync(db, t));

        await svc.CreateCashbookAsync(Repay(20_000m, Travel, picked: expense), t, "u");
        Assert.Equal((50_000m, 0m, -50_000m, 0m), await BooksAsync(db, t));
        Assert.Equal("OK", await CheckAsync(svc, t, LinkedCheck));
        Assert.Equal("OK", await CheckAsync(svc, t, DoubleCostCheck));
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreateCashbookAsync(Repay(1m, Travel, picked: expense), t, "u"));

        await svc.DeleteCashbookAsync(first, t);
        Assert.Equal((50_000m, -30_000m, -20_000m, 0m), await BooksAsync(db, t));
        Assert.Equal(30_000m, Assert.Single((await svc.CreateCashbookAsync(Repay(30_000m, Travel), t, "u")).UnpaidExpenses).Amount);
        await svc.CreateCashbookAsync(Repay(30_000m, Travel, picked: expense), t, "u");
        Assert.NotNull((await svc.CreateCashbookAsync(Repay(1_000m, Travel), t, "u")).Id);
    }

    [Fact(DisplayName = "직원 경비 11 — 여러 건은 남은 금액의 합과 같을 때만 된다. 여러 건의 일부는 거절하고 아무것도 안 남는다")]
    public async Task Repaid_11_SeveralMustMatch()
    {
        await using var db = await OpenAsync(nameof(Repaid_11_SeveralMustMatch));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        var a = await SpendAsync(db, t, 50_000m);
        var b = await SpendAsync(db, t, 70_000m, source: ExpenseSource.Finance);
        await svc.CreateCashbookAsync(Repay(30_000m, Travel, picked: a), t, "u");
        foreach (var wrong in new[] { 80_000m, 120_000m })
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreateCashbookAsync(Repay(wrong, Travel, picked: new[] { a, b }), t, "u"));
        Assert.Equal("1줄 · 3분개", await CountsAsync(db, t));
        await svc.CreateCashbookAsync(Repay(90_000m, Travel, picked: new[] { a, b }), t, "u");
        Assert.Equal((120_000m, 0m, -120_000m, 0m), await BooksAsync(db, t));
    }

    [Fact(DisplayName = "직원 경비 11 — 두 사람이 같은 경비의 일부를 동시에 갚아도 남은 금액을 넘지 않는다")]
    public async Task Repaid_11_PartsTogether()
    {
        await using var db = await OpenAsync(nameof(Repaid_11_PartsTogether));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        await using var other = new MySqlConnection(_fx.DbConnString());
        await other.OpenAsync();
        for (var i = 1; i <= 8; i++)
        {
            var expense = await SpendAsync(db, t, 5_000m * i);
            var errors = await Task.WhenAll(new[] { db, other }.Select(c => Task.Run(() => Record.ExceptionAsync(
                () => Finance(c).CreateCashbookAsync(Repay(3_000m * i, Travel, picked: expense), t, "u")))));
            Assert.Single(errors, e => e is not null);
        }
        Assert.Equal((180_000m, -72_000m, -108_000m, 0m), await BooksAsync(db, t));
    }

    [Fact(DisplayName = "직원 경비 11 — 오래된 경비를 나눠 갚으면 60일 검사는 남은 금액만 알리고, 다 갚으면 정상이다")]
    public async Task Repaid_11_OldUnpaidCountsRest()
    {
        await using var db = await OpenAsync(nameof(Repaid_11_OldUnpaidCountsRest));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        var expense = await SpendAsync(db, t, 50_000m, DateTime.Today.AddDays(-61));
        await svc.CreateCashbookAsync(Repay(30_000m, Travel, DateTime.Today, picked: expense), t, "u");
        await StartedAsync(db, t, 90);
        Assert.StartsWith("1건 · 20,000원", (await OldUnpaidAsync(svc, t)).Detail);
        await svc.CreateCashbookAsync(Repay(20_000m, Travel, DateTime.Today, picked: expense), t, "u");
        Assert.Equal("OK", (await OldUnpaidAsync(svc, t)).Status);
    }

    [Fact(DisplayName = "직원 경비 11 — 「직원에게 갚은 경비」를 고르면 1년 앞 경비까지 고를 수 있고, 비용을 골랐을 때는 석 달만 묻는다")]
    public async Task Repaid_11_OneYearWhenChosen()
    {
        await using var db = await OpenAsync(nameof(Repaid_11_OneYearWhenChosen));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        var fourMonths = await SpendAsync(db, t, 50_000m, Payday.AddMonths(-4));
        var year = await SpendAsync(db, t, 7_000m, Payday.AddYears(-1));
        var older = await SpendAsync(db, t, 9_000m, Payday.AddYears(-1).AddDays(-1));

        var chosen = Repay(50_000m, "25300");
        chosen.MoneyKind = CashbookMoneyKind.ExpenseRepaid;
        var asked = await svc.CreateCashbookAsync(chosen, t, "u");
        Assert.True(asked.Id is null, $"묻지 않고 적음 {await BooksAsync(db, t)}");
        Assert.Equal(new[] { year, fourMonths }, asked.UnpaidExpenses.Select(u => u.ExpenseId));
        chosen.RepaidExpenseIds = new() { fourMonths };
        Assert.NotNull((await svc.CreateCashbookAsync(chosen, t, "u")).Id);
        Assert.Equal((66_000m, -16_000m, -50_000m, 0m), await BooksAsync(db, t));

        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreateCashbookAsync(Repay(9_000m, "25300", picked: older), t, "u"));
        Assert.NotNull((await svc.CreateCashbookAsync(Repay(7_000m, Travel), t, "u")).Id);
    }

    /// <summary>같은 날 같은 금액의 것에 [같은 돈]으로 이은 새 신용카드 줄.</summary>
    private static async Task NewCardLinkedAsync(FinanceService svc, string t, string docType, string docId)
    {
        var same = Cash("expense", 30_000m, "card");
        (same.SameDocType, same.SameDocId) = (docType, docId);
        Assert.NotNull((await svc.CreateCashbookAsync(same, t, "u")).Id);
    }

    private static async Task<(decimal Balance, bool CardLater)> OnlyRowAsync(FinanceService svc, string t)
    {
        var row = Assert.Single(await svc.GetCashbookAsync(t, null, null));
        return (row.Balance, row.CardLater);
    }

    [Fact(DisplayName = "카드 지급 7 — 앞서 통장에서 빠진 것으로 적힌 카드 지급에 이은 줄은 적은 날 화면 잔액이 한 번 준다. 그 지급을 지우면 장부처럼 되돌아온다")]
    public async Task CardPayment_LinkedToOld()
    {
        await using var db = await OpenAsync(nameof(CardPayment_LinkedToOld));
        if (db is null) return;
        var svc = Finance(db);
        var t = await NewTenantAsync(db);
        var pay = await OldCardPaymentAsync(db, t, await SeedPartnerAsync(db, t, 0m), 30_000m);
        await NewCardLinkedAsync(svc, t, "payment", pay);
        Assert.Equal((-30_000m, false), await OnlyRowAsync(svc, t));
        Assert.Equal(-30_000m, await NetAsync(db, t, "10300"));

        await new CollectionService(db, Mock.Of<IAuditService>()).DeletePaymentAsync(pay, t);
        Assert.Equal((0m, true), await OnlyRowAsync(svc, t));
        Assert.Equal(0m, await NetAsync(db, t, "10300"));
    }

    [Theory(DisplayName = "카드 지급 7 — 카드 줄에 이은 승인 대기 경비가 현금 · 통장에서 바로 빠진 것으로 적히면 화면 잔액도 한 번 준다. 카드 경비면 결제일에 준다")]
    [InlineData("bank_transfer", -30_000, false)]
    [InlineData("cash", -30_000, false)]
    [InlineData("card", 0, true)]
    public async Task CardPayment_LinkedToExpense(string method, int balance, bool later)
    {
        await using var db = await OpenAsync(nameof(CardPayment_LinkedToExpense));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        var expense = await SpendAsync(db, t, 30_000m, Day, approve: false, source: ExpenseSource.Finance, method: method);
        await NewCardLinkedAsync(svc, t, "expense", expense);
        await ApproveSpentAsync(db, t, expense, ExpenseSource.Finance);
        Assert.Equal((balance, later), await OnlyRowAsync(svc, t));
    }

    [Fact(DisplayName = "직원 경비 12 — 이 판을 쓰기 전의 경비는 경고로 세지 않고 다시 적지 말라고 알린다. 그 뒤의 것만 경고다")]
    public async Task Repaid_12_BeforeThisVersion()
    {
        await using var db = await OpenAsync(nameof(Repaid_12_BeforeThisVersion));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        Assert.Null((await OldUnpaidAsync(svc, t)).Detail);
        await SpendAsync(db, t, 50_000m, DateTime.Today.AddDays(-120));
        await SpendAsync(db, t, 70_000m, DateTime.Today.AddDays(-100), source: ExpenseSource.Finance);
        const string Before = "이 판을 쓰기 전의 경비 2건은 갚은 표시가 없어 확인할 수 없습니다. 이미 갚았으면 다시 적지 마세요.";

        // 출납장 분개가 하나도 없으면 모두 앞의 것이다
        var none = await OldUnpaidAsync(svc, t);
        Assert.Equal(("OK", Before), (none.Status, none.Detail));

        var first = (await svc.CreateCashbookAsync(Cash("income", 1_000m, day: DateTime.Today), t, "u")).Id!;
        await StartedAsync(db, t, 100);
        Assert.Equal(("OK", Before), ((await OldUnpaidAsync(svc, t)).Status, (await OldUnpaidAsync(svc, t)).Detail));
        await SpendAsync(db, t, 90_000m, DateTime.Today.AddDays(-99));
        await svc.DeleteCashbookAsync(first, t);   // 첫 줄을 지워도 쓰기 시작한 날은 그대로다
        var item = await OldUnpaidAsync(svc, t);
        Assert.Equal("WARN", item.Status);
        Assert.StartsWith("1건 · 90,000원", item.Detail);
        Assert.EndsWith(Before, item.Detail);

        // 물음은 줄이지 않는다
        Assert.Equal(2, (await svc.CreateCashbookAsync(Repay(70_000m, Travel, DateTime.Today.AddDays(-10)), t, "u")).UnpaidExpenses.Count);
    }

    /// <summary>직원 경비와 같은 날 · 같은 금액으로 비용을 골라 적는 신용카드 출금.</summary>
    private static CreateCashbookRequest CardCost(decimal amount) => Repay(amount, Travel, Spent, "card");

    [Theory(DisplayName = "직원 경비 13 — 먼저 갚은 경비와 같은 날 같은 금액의 신용카드 줄은 묻고, [같은 돈]이면 비용 한 번 · 갚은 만큼만 통장에서 준다")]
    [InlineData(ExpenseSource.EmployeeRequest, 50_000)]
    [InlineData(ExpenseSource.EmployeeRequest, 30_000)]
    [InlineData(ExpenseSource.Finance, 50_000)]
    [InlineData(ExpenseSource.Finance, 30_000)]
    public async Task Repaid_13_CardAfterRepaid(ExpenseSource source, int paid)
    {
        await using var db = await OpenAsync(nameof(Repaid_13_CardAfterRepaid));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        var expense = await SpendAsync(db, t, 50_000m, source: source);
        await svc.CreateCashbookAsync(Repay(paid, Travel, picked: expense), t, "u");

        var card = CardCost(50_000m);
        var asked = await svc.CreateCashbookAsync(card, t, "u");
        Assert.True(asked.Id is null, $"묻지 않고 적음 {await BooksAsync(db, t)}");
        Assert.Equal(expense, Assert.Single(asked.Candidates).DocId);
        (card.SameDocType, card.SameDocId) = ("expense", expense);
        Assert.NotNull((await svc.CreateCashbookAsync(card, t, "u")).Id);
        Assert.Equal((50_000m, paid - 50_000m, -paid, 0m), await BooksAsync(db, t));
        Assert.Equal(new[] { -(decimal)paid, 0m }, (await svc.GetCashbookAsync(t, null, null)).Select(r => r.Balance));
        Assert.Equal(("OK", "OK"), (await CheckAsync(svc, t, LinkedCheck), await TwiceAsync(svc, t)));
        Assert.NotNull((await svc.CreateCashbookAsync(CardCost(50_000m), t, "u")).Id);   // 카드 줄에 이은 뒤에는 안 묻는다
    }

    [Theory(DisplayName = "직원 경비 13 — 승인 전에 먼저 갚은 경비도 같은 날 신용카드 줄에서 묻고, 승인한 뒤 비용 한 번 · 미지급금 0")]
    [InlineData(ExpenseSource.EmployeeRequest)]
    [InlineData(ExpenseSource.Finance)]
    public async Task Repaid_13_CardAfterRepaidBeforeApproval(ExpenseSource source)
    {
        await using var db = await OpenAsync(nameof(Repaid_13_CardAfterRepaidBeforeApproval));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        var expense = await SpendAsync(db, t, 50_000m, approve: false, source: source);
        await svc.CreateCashbookAsync(Repay(50_000m, Travel, picked: expense), t, "u");

        var card = CardCost(50_000m);
        var asked = await svc.CreateCashbookAsync(card, t, "u");
        Assert.True(asked.Id is null, $"묻지 않고 적음 {await BooksAsync(db, t)}");
        var one = Assert.Single(asked.Candidates);
        Assert.Equal((expense, true), (one.DocId, one.Pending));
        (card.SameDocType, card.SameDocId) = ("expense", expense);
        Assert.NotNull((await svc.CreateCashbookAsync(card, t, "u")).Id);
        await ApproveSpentAsync(db, t, expense, source);
        Assert.Equal((50_000m, 0m, -50_000m, 0m), await BooksAsync(db, t));
        Assert.Equal(new[] { -50_000m, 0m }, (await svc.GetCashbookAsync(t, null, null)).Select(r => r.Balance));
        Assert.Equal(("OK", "OK"), (await CheckAsync(svc, t, LinkedCheck), await TwiceAsync(svc, t)));
    }

    [Theory(DisplayName = "직원 경비 13 — 신용카드 줄을 먼저 적은 뒤 경비를 승인하고 갚아도 두 번 적힌 돈 경고가 남고, 카드 줄을 지우면 정상이다. [다른 돈]은 안 알린다")]
    [InlineData(ExpenseSource.EmployeeRequest)]
    [InlineData(ExpenseSource.Finance)]
    public async Task Repaid_13_CardFirstStillWarned(ExpenseSource source)
    {
        await using var db = await OpenAsync(nameof(Repaid_13_CardFirstStillWarned));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        var card = (await svc.CreateCashbookAsync(CardCost(50_000m), t, "u")).Id!;
        var expense = await SpendAsync(db, t, 50_000m, source: source);
        Assert.Equal("WARN", await TwiceAsync(svc, t));
        await svc.CreateCashbookAsync(Repay(50_000m, Travel, picked: expense), t, "u");
        Assert.True(await TwiceAsync(svc, t) == "WARN", $"갚은 뒤 경고가 사라짐 {await BooksAsync(db, t)}");

        await svc.DeleteCashbookAsync(card, t);
        Assert.Equal("OK", await TwiceAsync(svc, t));
        Assert.Equal((50_000m, 0m, -50_000m, 0m), await BooksAsync(db, t));
        var different = CardCost(50_000m);
        different.DifferentMoney = true;
        Assert.NotNull((await svc.CreateCashbookAsync(different, t, "u")).Id);
        Assert.Equal("OK", await TwiceAsync(svc, t));
    }
}
