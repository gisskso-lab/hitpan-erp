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
}
