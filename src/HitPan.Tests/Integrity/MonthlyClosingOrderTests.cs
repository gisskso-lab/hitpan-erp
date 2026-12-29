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
            if (sql.Contains("EXTRACT(YEAR_MONTH")) return null;   // 결함 63 — 더 앞에 닫을 달 없음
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

    [Fact(DisplayName = "결함 63 앞에 안 닫은 달이 있으면 가장 이른 달 이름으로 거절하고 아무것도 안 적는다")]
    public async Task Close_NamesEarliestOpenMonth()
    {
        var db = new ScriptedConnection((sql, _) => sql.Contains("EXTRACT(YEAR_MONTH") ? ScriptedRows.One(202609) : null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new MonthlyClosingService(db, Mock.Of<IAuditService>()).CloseAsync(new CloseMonthRequest { YearMonth = "202611" }, "t", "u"));

        Assert.Equal("2026년 9월을 먼저 마감해 주세요.", ex.Message);
        Assert.Empty(db.Writes);
    }

    [Theory(DisplayName = "결함 63 달이 아닌 값은 쉬운 글로 거절한다")]
    [InlineData("")]
    [InlineData("2026-11")]
    [InlineData("202613")]
    [InlineData("202600")]
    [InlineData("000011")]
    public async Task Close_RejectsBadMonth(string ym)
    {
        var db = new ScriptedConnection((_, _) => null);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new MonthlyClosingService(db, Mock.Of<IAuditService>()).CloseAsync(new CloseMonthRequest { YearMonth = ym }, "t", "u"));
        Assert.Equal("마감할 달을 다시 골라 주세요.", ex.Message);
        Assert.Empty(db.Writes);
    }

    [Fact(DisplayName = "결함 60 마감 거래의 첫 문장은 「마감」 쓰기이고, 금액은 그 뒤에 읽어 따로 적는다")]
    public async Task Close_FirstStatementIsClosedWrite()
    {
        ScriptedConnection? db = null;
        var writesWhenRead = -1;
        db = new ScriptedConnection((sql, _) =>
        {
            if (!sql.Contains("FROM monthly_summary")) return null;
            Assert.DoesNotContain("LOCK IN SHARE MODE", sql);
            writesWhenRead = db!.Writes.Count;
            return new("Sales,Purchase,Receipt,Payment", new object?[] { 1m, 2m, 3m, 4m });
        });

        await new MonthlyClosingService(db, Mock.Of<IAuditService>()).CloseAsync(new CloseMonthRequest { YearMonth = "202611", Memo = "m" }, "t", "u");

        Assert.Equal(1, writesWhenRead);   // 「마감」을 쓴 뒤에 읽었다
        Assert.Equal(2, db.Writes.Count);
        Assert.Contains("INSERT INTO monthly_closing", db.Writes[0].Sql);
        Assert.Contains("'closed'", db.Writes[0].Sql);
        Assert.DoesNotContain("SELECT", db.Writes[0].Sql);
        Assert.DoesNotContain("_amount", db.Writes[0].Sql);
        Assert.Contains("UPDATE monthly_closing", db.Writes[1].Sql);
        Assert.Equal(new object?[] { 1m, 2m, 3m, 4m }, new[] { "Sales", "Purchase", "Receipt", "Payment" }.Select(k => db.Writes[1].Args[k]));
        Assert.Equal((1, 0), (db.Commits, db.Rollbacks));
    }

    [Fact(DisplayName = "결함 63 목록 열두 달보다 앞에 먼저 닫을 달이 있으면 맨 아래에 그 달을 더 보인다")]
    public async Task Status_AddsOlderMonthToCloseFirst()
    {
        var db = new ScriptedConnection((sql, _) => sql.Contains("EXTRACT(YEAR_MONTH") ? ScriptedRows.One(202303)
            : sql.Contains("FROM monthly_summary") ? new("Ym,Sales,Purchase,Receipt,Payment", new object?[] { "202303", 5m, 0m, 0m, 0m }) : null);

        var months = await new MonthlyClosingService(db, Mock.Of<IAuditService>()).GetStatusAsync("t");

        Assert.Equal(13, months.Count);
        Assert.Equal(("202303", "2023년 03월", "미마감", 5m), (months[12].YearMonth, months[12].YearMonthLabel, months[12].StatusLabel, months[12].SalesAmount));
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

    [Theory(DisplayName = "결함 63 9월에 저장만 한 것 · 돈만 오간 것이 있고 10월은 비었을 때 11월을 닫으면 9월 이름으로 거절")]
    [InlineData("purchase")]
    [InlineData("sales")]
    [InlineData("purchase_return")]
    [InlineData("sales_return")]
    [InlineData("collection")]
    [InlineData("payment")]
    [InlineData("cashbook")]
    [InlineData("expense")]
    [InlineData("journal")]
    [InlineData("reopened")]
    public async Task Close_RefusedByEarlierData(string kind)
    {
        await using var db = await OpenAsync(nameof(Close_RefusedByEarlierData));
        if (db is null) return;
        await InsertAsync(db, kind, new DateTime(2026, 9, 15), source: "manual");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Service(db).CloseAsync(new CloseMonthRequest { YearMonth = "202611" }, T, "U"));

        Assert.Equal("2026년 9월을 먼저 마감해 주세요.", ex.Message);
        Assert.Equal(0, await ClosedCountAsync(db));

        // 이른 달부터 닫으면 끝까지 닫힌다(빈 10월은 안 닫아도 된다)
        foreach (var ym in new[] { "202609", "202611" }) await Service(db).CloseAsync(new CloseMonthRequest { YearMonth = ym }, T, "U");
        Assert.Equal(2, await ClosedCountAsync(db));
    }

    [Theory(DisplayName = "결함 63 옮겨 온 자료만 있는 9월 · 취소한 전표만 있는 9월은 11월 마감을 막지 않는다")]
    [InlineData("purchase", "migration", "confirmed")]
    [InlineData("sales", "migration", "confirmed")]
    [InlineData("collection", "migration", "")]
    [InlineData("payment", "migration", "")]
    [InlineData("cashbook", "migration", "")]
    [InlineData("expense", "migration", "approved")]
    [InlineData("journal", "migration", "")]
    [InlineData("purchase", "manual", "canceled")]
    [InlineData("sales", "manual", "cancelled")]
    [InlineData("purchase_return", "manual", "canceled")]
    [InlineData("sales_return", "manual", "canceled")]
    [InlineData("expense", "manual", "rejected")]
    public async Task Close_IgnoresMigratedAndCanceled(string kind, string source, string status)
    {
        await using var db = await OpenAsync(nameof(Close_IgnoresMigratedAndCanceled));
        if (db is null) return;
        await InsertAsync(db, kind, new DateTime(2026, 9, 15), source, status);

        await Service(db).CloseAsync(new CloseMonthRequest { YearMonth = "202611" }, T, "U");

        Assert.Equal(1, await ClosedCountAsync(db));
    }

    [Fact(DisplayName = "결함 60 확정이 끝나기 전에 마감하면 마감이 기다렸다가 그 금액까지 저장한다")]
    public async Task Close_WhileConfirmInFlight_AmountIncludesIt()
    {
        await using var confirming = await OpenAsync(nameof(Close_WhileConfirmInFlight_AmountIncludesIt));
        if (confirming is null) return;
        await using var closing = (await OpenAsync(nameof(Close_WhileConfirmInFlight_AmountIncludesIt)))!;
        await confirming.ExecuteAsync("INSERT INTO monthly_closing (closing_id, tenant_id, `year_month`, status) VALUES (UUID(), @T, @Ym, 'open')", new { T, Ym = ThisYm });

        await using var tx = await confirming.BeginTransactionAsync();
        await ApprovalTriggerHelper.EnsureNotClosedAsync(confirming, tx, T, DateTime.Today, default);
        await MonthlySummaryGuard.TryApplyAsync(confirming, tx, T, DateTime.Today, "purchase_receipt_confirm", "R",
            MonthlySummaryGuard.SummaryField.TotalPurchase, 7_000m);
        var close = Task.Run(() => Service(closing).CloseAsync(new CloseMonthRequest { YearMonth = ThisYm }, T, "U"));
        Assert.NotSame(close, await Task.WhenAny(close, Task.Delay(1_000)));   // 확정이 끝나기를 기다린다
        await tx.CommitAsync();
        await close;

        Assert.Equal(7_000m, await closing.ExecuteScalarAsync<decimal>("SELECT purchase_amount FROM monthly_closing WHERE tenant_id=@T", new { T }));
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

    private Task<int> ClosedCountAsync(MySqlConnection db) =>
        db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM monthly_closing WHERE tenant_id=@T AND status='closed'", new { T });

    /// <summary>그날의 자료 한 줄. 거래처 · 품목은 이 시험이 안 보므로 바깥 표와의 이음 검사만 잠깐 끈다.</summary>
    private Task InsertAsync(MySqlConnection db, string kind, DateTime day, string source, string status = "")
    {
        var insert = kind switch
        {
            "purchase" => "INSERT INTO purchase_receipts (receipt_id, tenant_id, receipt_no, partner_id, receipt_date, source_type, status, total_amount, vat_amount, created_at) VALUES (@Id, @T, @No, 'P', @Day, @Source, @Status, 1, 0, NOW(6))",
            "sales" => "INSERT INTO sales_deliveries (delivery_id, tenant_id, delivery_no, partner_id, delivery_date, source_type, status, total_amount, vat_amount, created_at, updated_at) VALUES (@Id, @T, @No, 'P', @Day, @Source, @Status, 1, 0, NOW(6), NOW(6))",
            "purchase_return" => "INSERT INTO purchase_returns (return_id, tenant_id, return_no, partner_id, return_date, status) VALUES (@Id, @T, @No, 'P', @Day, @Status)",
            "sales_return" => "INSERT INTO sales_returns (return_id, tenant_id, return_no, partner_id, return_date, status) VALUES (@Id, @T, @No, 'P', @Day, @Status)",
            "collection" => "INSERT INTO collections (collection_id, tenant_id, partner_id, collection_date, amount, source_type, source_id) VALUES (@Id, @T, 'P', @Day, 1, @Source, @Id)",
            "payment" => "INSERT INTO payments (payment_id, tenant_id, partner_id, payment_type, payment_date, amount, source_type, source_id) VALUES (@Id, @T, 'P', 'purchase', @Day, 1, @Source, @Id)",
            "cashbook" => "INSERT INTO cashbook (cashbook_id, tenant_id, tx_date, tx_type, description, income_amount, source_type, source_id) VALUES (@Id, @T, @Day, 'income', '시험', 1, @Source, @Id)",
            "expense" => "INSERT INTO expenses (expense_id, tenant_id, expense_date, employee_id, category, description, amount, payment_method, approval_status, source_type, source_id) VALUES (@Id, @T, @Day, 'E', '식대', '시험', 1, 'cash', IF(@Status = 'draft', 'pending', @Status), @Source, @Id)",
            "journal" => "INSERT INTO journal_entries (entry_id, tenant_id, entry_no, entry_date, ym, description, source_type, source_id, is_confirmed) VALUES (@Id, @T, @No, @Day, '2026-09', '시험', @Source, @Id, 1)",
            "reopened" => "INSERT INTO monthly_closing (closing_id, tenant_id, `year_month`, status) VALUES (@Id, @T, '202609', 'reopened')",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        var id = Guid.NewGuid().ToString();
        return db.ExecuteAsync($"SET FOREIGN_KEY_CHECKS=0; {insert}; SET FOREIGN_KEY_CHECKS=1;",
            new { Id = id, T, No = id[..18], Day = day, Source = source, Status = status.Length == 0 ? "draft" : status });
    }

    private async Task<(decimal, string)> FirstAsync(MonthlyClosingService svc)
    {
        var first = (await svc.GetStatusAsync(T))[0];
        return (first.PurchaseAmount, first.Status);
    }
}
