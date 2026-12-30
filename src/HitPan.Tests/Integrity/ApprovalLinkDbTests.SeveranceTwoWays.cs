using Dapper;
using HitPan.Application.Services;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>퇴직금 지급 방식 두 가지 — 자사관리만 회계장부에 적히고, 운용기관관리는 기록만 남는지 출하 DDL 로 만든 격리 DB 에서 잰다.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Theory(DisplayName = "퇴직금 지급 방식 — 자사관리(옛 IRP 포함)는 확정하면 장부에 한 묶음, 취소하면 반대 기록")]
    [InlineData("direct")]
    [InlineData("irp")]
    public async Task 자사관리는_장부에_적힌다(string payType)
    {
        await using var db = await OpenAsync(nameof(자사관리는_장부에_적힌다));
        if (db is null) return;
        var w = await SeveranceWorldAsync(db);
        var svc = new PayrollService(db);
        var id = await NewSeveranceOfAsync(db, w, payType);

        await svc.ConfirmSeveranceAsync(w.T, w.Owner, id);
        Assert.Equal(("confirmed", 1), (await SeveranceStatusAsync(db, w, id), await EntriesAsync(db, w, "severance")));
        Assert.Equal((1_000_000m, -50_000m, -950_000m), await SeveranceBooksAsync(db, w));
        var (debit, credit) = await db.QuerySingleAsync<(decimal, decimal)>("SELECT SUM(debit_amount), SUM(credit_amount) FROM journal_lines WHERE tenant_id = @T", new { w.T });
        Assert.Equal(debit, credit);

        Assert.Null(await svc.CancelSeveranceAsync(w.T, w.Owner, id));
        Assert.Equal(("cancelled", 1), (await SeveranceStatusAsync(db, w, id), await EntriesAsync(db, w, "severance_cancel")));
        Assert.Equal((0m, 0m, 0m), await SeveranceBooksAsync(db, w));
    }

    [Theory(DisplayName = "퇴직금 지급 방식 — 운용기관관리(옛 DB · DC 포함)는 확정해도 취소해도 장부가 안 움직인다. 마감한 달 · 지급일 없음 · 퇴직급여 계정 없음도 상관없다")]
    [InlineData("fund")]
    [InlineData("db")]
    [InlineData("dc")]
    public async Task 운용기관관리는_기록만(string payType)
    {
        await using var db = await OpenAsync(nameof(운용기관관리는_기록만));
        if (db is null) return;
        var w = await SeveranceWorldAsync(db);
        var log = new Moq.Mock<Microsoft.Extensions.Logging.ILogger<PayrollService>>();
        var svc = new PayrollService(db, null, log.Object);
        var plain = await NewSeveranceOfAsync(db, w, payType);
        var noDay = await NewSeveranceOfAsync(db, w, payType, day: null);
        await CloseNovemberAsync(db, w);
        await db.ExecuteAsync("DELETE FROM accounts WHERE tenant_id = @T AND account_code = '80600'", new { w.T });

        foreach (var id in new[] { plain, noDay })
        {
            await svc.ConfirmSeveranceAsync(w.T, w.Owner, id);
            Assert.Equal("confirmed", await SeveranceStatusAsync(db, w, id));
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ConfirmSeveranceAsync(w.T, w.Owner, id));

            Assert.Null(await svc.CancelSeveranceAsync(w.T, w.Owner, id));   // 글이 없으면 화면은 「취소했습니다.」만 보인다
            Assert.Equal("cancelled", await SeveranceStatusAsync(db, w, id));
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CancelSeveranceAsync(w.T, w.Owner, id));
        }
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM journal_entries WHERE tenant_id = @T", new { w.T }));
        Assert.DoesNotContain(log.Invocations, i => i.Method.Name == "Log" && (Microsoft.Extensions.Logging.LogLevel)i.Arguments[0] >= Microsoft.Extensions.Logging.LogLevel.Warning);
        Assert.Equal(payType, await db.ExecuteScalarAsync<string>("SELECT pay_type FROM severance_payments WHERE severance_id = @Id", new { Id = plain }));   // 옛 값은 고치지 않는다
    }

    [Fact(DisplayName = "퇴직금 지급 방식 — 옛 DB형으로 확정돼 장부에 이미 적힌 건을 취소하면 반대 기록이 남고, 그 달이 마감이면 막힌다")]
    public async Task 옛_DB형의_장부기록은_되돌린다()
    {
        await using var db = await OpenAsync(nameof(옛_DB형의_장부기록은_되돌린다));
        if (db is null) return;
        var w = await SeveranceWorldAsync(db);
        var svc = new PayrollService(db);
        var id = await NewSeveranceOfAsync(db, w, "direct");
        await svc.ConfirmSeveranceAsync(w.T, w.Owner, id);
        await SetPayTypeAsync(db, id, "db");   // 앞 판이 DB형도 장부에 적던 때의 모양

        await CloseNovemberAsync(db, w);
        Assert.Contains("마감된 기간", (await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CancelSeveranceAsync(w.T, w.Owner, id))).Message);
        Assert.Equal("confirmed", await SeveranceStatusAsync(db, w, id));
        await db.ExecuteAsync("UPDATE monthly_closing SET status = 'open' WHERE tenant_id = @T", new { w.T });

        Assert.Null(await svc.CancelSeveranceAsync(w.T, w.Owner, id));
        Assert.Equal(("cancelled", 1), (await SeveranceStatusAsync(db, w, id), await EntriesAsync(db, w, "severance_cancel")));
        Assert.Equal((0m, 0m, 0m), await SeveranceBooksAsync(db, w));
    }

    [Fact(DisplayName = "퇴직금 지급 방식 — 모르는 값은 저장도 확정도 막는다. 빈 값은 저장할 때 자사관리, 옛 값으로 저장하면 이은 새 값")]
    public async Task 모르는_지급방식은_막는다()
    {
        await using var db = await OpenAsync(nameof(모르는_지급방식은_막는다));
        if (db is null) return;
        var w = await SeveranceWorldAsync(db);
        var svc = new PayrollService(db);
        async Task<string> SaveAsync(string payType)
        {
            var request = SeveranceRequest(w);
            request.PayType = payType;
            return await db.ExecuteScalarAsync<string>("SELECT pay_type FROM severance_payments WHERE severance_id = @Id",
                new { Id = await svc.SaveSeveranceAsync(w.T, w.Owner, request) }) ?? "";
        }

        Assert.Contains("지급 방식", (await Assert.ThrowsAsync<InvalidOperationException>(() => SaveAsync("cash"))).Message);
        Assert.Empty(await svc.GetSeveranceListAsync(w.T, null));
        Assert.Equal(new[] { "direct", "direct", "fund", "direct", "fund", "fund" },
            new[] { await SaveAsync(""), await SaveAsync("direct"), await SaveAsync("fund"), await SaveAsync("irp"), await SaveAsync("db"), await SaveAsync("dc") });

        foreach (var broken in new[] { "cash", "" })
        {
            var id = await NewSeveranceOfAsync(db, w, broken);
            Assert.Contains("지급 방식", (await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ConfirmSeveranceAsync(w.T, w.Owner, id))).Message);
            Assert.Equal("draft", await SeveranceStatusAsync(db, w, id));
        }
        Assert.Equal(0, await EntriesAsync(db, w, "severance"));
    }

    [Fact(DisplayName = "퇴직금 지급 방식 — 장부에 없는 확정분 안내는 자사관리만 센다. 모르는 값도 센다")]
    public async Task 장부에_없는_확정분은_자사관리만()
    {
        await using var db = await OpenAsync(nameof(장부에_없는_확정분은_자사관리만));
        if (db is null) return;
        var w = await SeveranceWorldAsync(db);
        async Task<List<string>> UnpostedAsync()
        {
            var book = (await Finance(db).GetTrialBalanceAsync(w.T, null, null)).UnpostedSources;
            Assert.Equal(book, (await Finance(db).GetProfitUnpostedAsync(w.T, 2026)).Sources);   // 손익 안내도 같은 답
            return book;
        }
        async Task OldConfirmedAsync(string payType)
            => await db.ExecuteAsync("UPDATE severance_payments SET status = 'confirmed' WHERE severance_id = @Id", new { Id = await NewSeveranceOfAsync(db, w, payType) });

        await new PayrollService(db).ConfirmSeveranceAsync(w.T, w.Owner, await NewSeveranceOfAsync(db, w, "fund"));
        foreach (var fund in new[] { "fund", "db", "dc" }) await OldConfirmedAsync(fund);
        Assert.Empty(await UnpostedAsync());

        await OldConfirmedAsync("direct");
        Assert.Equal(new[] { "퇴직금 1건" }, await UnpostedAsync());
        foreach (var counted in new[] { "irp", "cash" }) await OldConfirmedAsync(counted);
        Assert.Equal(new[] { "퇴직금 3건" }, await UnpostedAsync());
    }

    [Fact(DisplayName = "퇴직금 지급 방식 — 한 사람에게 운용기관관리와 자사관리를 한 건씩 적으면 자사관리 금액만 장부에 있다")]
    public async Task 한_사람에게_두_건()
    {
        await using var db = await OpenAsync(nameof(한_사람에게_두_건));
        if (db is null) return;
        var w = await SeveranceWorldAsync(db);
        var svc = new PayrollService(db);
        foreach (var (payType, amount) in new[] { ("fund", 9_000_000m), ("direct", 700_000m) })
        {
            var request = SeveranceRequest(w, amount, 0m);
            request.PayType = payType;
            await svc.ConfirmSeveranceAsync(w.T, w.Owner, await svc.SaveSeveranceAsync(w.T, w.Owner, request));
        }
        Assert.Equal(1, await EntriesAsync(db, w, "severance"));
        Assert.Equal((700_000m, 0m, -700_000m), await SeveranceBooksAsync(db, w));
        var nov = await MonthAsync(Finance(db), w, 11);   // 손익의 급여 칸에도 회사가 낸 것만
        Assert.Equal((700_000m, 0m, -700_000m), (nov.PayrollAmount, nov.ExpenseAmount, nov.NetProfit));
        Assert.Equal(2, (await svc.GetSeveranceEmployeesAsync(w.T)).Single(e => e.EmployeeId == w.Emp).LiveCount);
        Assert.Equal(new[] { "운용기관관리", "자사관리" }, (await svc.GetSeveranceListAsync(w.T, null)).Select(s => s.PayTypeDisplay).Order());
    }

    // ── 도우미 ──────────────────────────────────────────────────────

    /// <summary>표에 이 지급 방식 값으로 있는 「작성중」 퇴직금 한 건. 옛 값 · 틀린 값도 그대로 넣는다.</summary>
    private static async Task<string> NewSeveranceOfAsync(MySqlConnection db, World w, string payType)
        => await SetPayTypeAsync(db, await NewSeveranceAsync(db, w), payType);

    private static async Task<string> NewSeveranceOfAsync(MySqlConnection db, World w, string payType, DateTime? day)
        => await SetPayTypeAsync(db, await NewSeveranceAsync(db, w, day), payType);

    private static async Task<string> SetPayTypeAsync(MySqlConnection db, string id, string payType)
    {
        await db.ExecuteAsync("UPDATE severance_payments SET pay_type = @P WHERE severance_id = @Id", new { Id = id, P = payType });
        return id;
    }
}
