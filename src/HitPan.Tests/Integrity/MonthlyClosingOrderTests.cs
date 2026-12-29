using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261229 결함 62 · 63 — 월마감 목록의 금액과 닫는 차례. DB 없이 재는 것.</summary>
public sealed class MonthlyClosingOrderTests
{
    [Fact(DisplayName = "결함 62 목록 금액 — 마감한 달은 저장한 값, 다시 연 달과 안 닫은 달은 지금 값. 월 집계는 한 번만 읽음")]
    public async Task Status_ShowsLiveAmountsUnlessClosed()
    {
        string Ym(int back) => DateTime.Today.AddMonths(-back).ToString("yyyyMM");
        var summaryReads = 0;
        var db = new ScriptedConnection((sql, _) =>
        {
            if (sql.Contains("FROM monthly_closing"))
                return new("YearMonth,Status,PurchaseAmount", new object?[] { Ym(1), "reopened", 100m }, new object?[] { Ym(2), "closed", 200m });
            if (!sql.Contains("FROM monthly_summary")) return null;
            summaryReads++;
            return new("Ym,Sales,Purchase,Receipt,Payment",
                new object?[] { Ym(0), 1m, 2m, 3m, 4m }, new object?[] { Ym(1), 0m, 1_000m, 0m, 0m }, new object?[] { Ym(2), 0m, 9_999m, 0m, 0m });
        });

        var months = await new MonthlyClosingService(db, Mock.Of<IAuditService>()).GetStatusAsync("t");

        Assert.Equal(12, months.Count);
        Assert.Equal((1m, 2m, 3m, 4m, "미마감"), (months[0].SalesAmount, months[0].PurchaseAmount, months[0].ReceiptAmount, months[0].PaymentAmount, months[0].StatusLabel));
        Assert.Equal((1_000m, "재오픈"), (months[1].PurchaseAmount, months[1].StatusLabel));
        Assert.Equal((200m, "마감"), (months[2].PurchaseAmount, months[2].StatusLabel));
        Assert.Equal((0m, "미마감"), (months[3].PurchaseAmount, months[3].StatusLabel));
        Assert.Equal(1, summaryReads);
    }
}

/// <summary>결함 62 · 63 — 출하 DDL 로 만든 격리 DB 에서 진짜 마감 · 재오픈을 부른다.</summary>
[Collection("DeviceAndKeyGate")]
public sealed class MonthlyClosingOrderGateTests : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private readonly LegacyBalanceMatchDbFixture _fx;
    public MonthlyClosingOrderGateTests(LegacyBalanceMatchDbFixture fx) => _fx = fx;

    private readonly string T = Guid.NewGuid().ToString();
    private static readonly string ThisYm = DateTime.Today.ToString("yyyyMM");

    [Fact(DisplayName = "결함 62 닫은 달을 다시 열고 매입 1,000 이 더해지면 목록이 1,000 을 보이고, 다시 닫으면 그 값이 저장됨")]
    public async Task ReopenedMonth_ShowsLiveAmount()
    {
        await using var db = await OpenAsync(nameof(ReopenedMonth_ShowsLiveAmount));
        if (db is null) return;
        var svc = Service(db);
        await svc.CloseAsync(new CloseMonthRequest { YearMonth = ThisYm }, T, "U");
        await svc.ReopenAsync(new ReopenMonthRequest { YearMonth = ThisYm, Reason = "빠진 매입" }, T, "U");
        await using (var tx = await db.BeginTransactionAsync())
        {
            await MonthlySummaryGuard.TryApplyAsync(db, tx, T, DateTime.Today, "purchase_receipt_confirm", "R",
                MonthlySummaryGuard.SummaryField.TotalPurchase, 1_000m);
            await tx.CommitAsync();
        }

        Assert.Equal((1_000m, "reopened"), await FirstAsync(svc));
        await svc.CloseAsync(new CloseMonthRequest { YearMonth = ThisYm }, T, "U");
        Assert.Equal((1_000m, "closed"), await FirstAsync(svc));
    }

    // ── 받침 ──────────────────────────────────────────────────────────────

    private async Task<MySqlConnection?> OpenAsync(string gate)
    {
        if (!_fx.Available) { DbGateEnvironment.SkipOrFail("MonthlyClosingOrderGate " + gate); return null; }
        var db = new MySqlConnection(_fx.DbConnString());
        await db.OpenAsync();
        return db;
    }

    private static MonthlyClosingService Service(MySqlConnection db) => new(db, Mock.Of<IAuditService>());

    private async Task<(decimal, string)> FirstAsync(MonthlyClosingService svc)
    {
        var first = (await svc.GetStatusAsync(T))[0];
        return (first.PurchaseAmount, first.Status);
    }
}
