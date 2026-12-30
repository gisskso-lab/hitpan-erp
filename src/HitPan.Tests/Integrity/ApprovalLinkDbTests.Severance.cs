using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.DTOs.Payroll;
using HitPan.Application.Services;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결함 65 — 퇴직금 확정 · 확정 취소와 회계장부를 출하 DDL 로 만든 격리 DB 에서 잰다.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Theory(DisplayName = "결함 65 퇴직금을 확정하면 지급일로 장부에 한 번 — 차변 퇴직급여, 대변 예수금 · 보통예금. 다시 누르면 거절. 0원은 안 적음")]
    [InlineData(1_000_000, 50_000, 1, 3)]
    [InlineData(1_000_000, 0, 1, 2)]
    [InlineData(50_000, 50_000, 1, 2)]
    [InlineData(0, 0, 0, 0)]
    public async Task 퇴직금_확정하면_기록_한번(int amount, int tax, int entries, int lines)
    {
        await using var db = await OpenAsync(nameof(퇴직금_확정하면_기록_한번));
        if (db is null) return;
        var w = await SeveranceWorldAsync(db);
        var svc = new PayrollService(db);
        var id = await NewSeveranceAsync(db, w, amount, tax);
        Assert.Equal(0, await EntriesAsync(db, w, "severance"));   // 작성만으로는 장부가 안 움직인다

        await svc.ConfirmSeveranceAsync(w.T, w.Owner, id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ConfirmSeveranceAsync(w.T, w.Owner, id));

        Assert.Equal(("confirmed", entries), (await SeveranceStatusAsync(db, w, id), await EntriesAsync(db, w, "severance")));
        Assert.Equal((amount, -tax, tax - amount), await SeveranceBooksAsync(db, w));
        Assert.Equal(lines, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM journal_lines WHERE tenant_id = @T", new { w.T }));
        if (entries == 1)
            Assert.Equal((Day, "2026-11", id, w.Owner), await db.QuerySingleAsync<(DateTime, string, string, string)>(
                "SELECT entry_date, ym, source_id, created_by FROM journal_entries WHERE tenant_id = @T", new { w.T }));
    }

    [Fact(DisplayName = "결함 65 확정한 퇴직금 · 취소한 퇴직금은 저장이 막히고 금액이 그대로")]
    public async Task 확정한_퇴직금은_저장이_막힌다()
    {
        await using var db = await OpenAsync(nameof(확정한_퇴직금은_저장이_막힌다));
        if (db is null) return;
        var w = await SeveranceWorldAsync(db);
        var svc = new PayrollService(db);
        var id = await NewSeveranceAsync(db, w);
        Assert.Equal(id, await svc.SaveSeveranceAsync(w.T, w.Owner, SeveranceRequest(w, 900_000m, 0m, id)));   // 작성 상태는 고칠 수 있다
        await svc.ConfirmSeveranceAsync(w.T, w.Owner, id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.SaveSeveranceAsync(w.T, w.Owner, SeveranceRequest(w, 1m, 0m, id)));
        await svc.CancelSeveranceAsync(w.T, w.Owner, id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.SaveSeveranceAsync(w.T, w.Owner, SeveranceRequest(w, 1m, 0m, id)));
        Assert.Equal((900_000m, 900_000m), await SeveranceAmountsAsync(db, id));
    }

    [Fact(DisplayName = "결함 65 고치는 사이에 다른 사람이 확정하면 — 저장이 거절되고 확정한 금액이 그대로")]
    public async Task 확정과_저장이_겹치면_저장이_거절된다()
    {
        await using var db = await OpenAsync(nameof(확정과_저장이_겹치면_저장이_거절된다));
        if (db is null) return;
        await using var other = (await OpenAsync(nameof(확정과_저장이_겹치면_저장이_거절된다)))!;
        var w = await SeveranceWorldAsync(db);
        var id = await NewSeveranceAsync(db, w);

        await using var tx = await other.BeginTransactionAsync();
        await other.ExecuteAsync("UPDATE severance_payments SET status = 'confirmed' WHERE severance_id = @Id", new { Id = id }, tx);
        var saving = Task.Run(() => Record.ExceptionAsync(() => new PayrollService(db).SaveSeveranceAsync(w.T, w.Owner, SeveranceRequest(w, 1m, 0m, id))));
        await Task.Delay(700);
        Assert.False(saving.IsCompleted);   // 「작성」을 읽고 나서 줄이 풀리기를 기다린다
        await tx.CommitAsync();

        Assert.IsType<InvalidOperationException>(await saving);
        Assert.Equal((1_000_000m, 950_000m), await SeveranceAmountsAsync(db, id));
    }

    [Fact(DisplayName = "결함 65 마감한 달은 확정도 확정 취소도 막히고 상태 · 장부가 그대로")]
    public async Task 마감월_퇴직금_확정과_취소가_막힌다()
    {
        await using var db = await OpenAsync(nameof(마감월_퇴직금_확정과_취소가_막힌다));
        if (db is null) return;
        var w = await SeveranceWorldAsync(db);
        var svc = new PayrollService(db);
        var done = await NewSeveranceAsync(db, w);
        await svc.ConfirmSeveranceAsync(w.T, w.Owner, done);
        var zero = await NewSeveranceAsync(db, w, 0m, 0m, w.Other);
        await svc.ConfirmSeveranceAsync(w.T, w.Owner, zero);
        var draft = await NewSeveranceAsync(db, w, employee: w.Boss);
        var zeroDraft = await NewSeveranceAsync(db, w, 0m, 0m, w.Boss);
        await CloseNovemberAsync(db, w);

        foreach (var act in new Func<Task>[] { () => svc.ConfirmSeveranceAsync(w.T, w.Owner, draft), () => svc.ConfirmSeveranceAsync(w.T, w.Owner, zeroDraft),
                     () => svc.CancelSeveranceAsync(w.T, w.Owner, done), () => svc.CancelSeveranceAsync(w.T, w.Owner, zero) })
            Assert.Contains("마감된 기간", (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message);

        Assert.Equal(("draft", "confirmed", "confirmed"),
            (await SeveranceStatusAsync(db, w, draft), await SeveranceStatusAsync(db, w, done), await SeveranceStatusAsync(db, w, zero)));
        Assert.Equal((1, 0), (await EntriesAsync(db, w, "severance"), await EntriesAsync(db, w, "severance_cancel")));
    }

    [Fact(DisplayName = "결함 65 확정을 취소하면 반대 기록이 한 번이고 장부 합이 0. 그 건은 닫히고, 새로 등록해 확정하면 다시 적힘")]
    public async Task 확정을_취소하고_다시_낸다()
    {
        await using var db = await OpenAsync(nameof(확정을_취소하고_다시_낸다));
        if (db is null) return;
        var w = await SeveranceWorldAsync(db);
        var svc = new PayrollService(db);
        var old = await NewSeveranceAsync(db, w);
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CancelSeveranceAsync(w.T, w.Owner, old));   // 확정 전에는 취소할 것이 없다
        await svc.ConfirmSeveranceAsync(w.T, w.Owner, old);

        Assert.Null(await svc.CancelSeveranceAsync(w.T, w.Owner, old));
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CancelSeveranceAsync(w.T, w.Owner, old));
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ConfirmSeveranceAsync(w.T, w.Owner, old));
        Assert.Equal("cancelled", await SeveranceStatusAsync(db, w, old));
        Assert.Equal((1, 1), (await EntriesAsync(db, w, "severance"), await EntriesAsync(db, w, "severance_cancel")));
        Assert.Equal((0m, 0m, 0m), await SeveranceBooksAsync(db, w));
        Assert.Equal(new[] { Day }, await db.QueryAsync<DateTime>("SELECT DISTINCT entry_date FROM journal_entries WHERE tenant_id = @T", new { w.T }));

        var again = await NewSeveranceAsync(db, w, 1_200_000m, 0m);
        await svc.ConfirmSeveranceAsync(w.T, w.Owner, again);
        Assert.Equal(2, await EntriesAsync(db, w, "severance"));
        Assert.Equal((1_200_000m, 0m, -1_200_000m), await SeveranceBooksAsync(db, w));
        Assert.Equal((1_000_000m, 950_000m), await SeveranceAmountsAsync(db, old));   // 취소한 건의 금액은 남는다
    }

    [Fact(DisplayName = "결함 65 장부로 잇기 전에 확정한 옛 퇴직금 · 0원 퇴직금 — 취소하면 상태만 바뀌고 알려 줌")]
    public async Task 장부에_없던_퇴직금의_취소()
    {
        await using var db = await OpenAsync(nameof(장부에_없던_퇴직금의_취소));
        if (db is null) return;
        var w = await SeveranceWorldAsync(db);
        var svc = new PayrollService(db);
        foreach (var amount in new[] { 1_000_000m, 0m })
        {
            var id = await NewSeveranceAsync(db, w, amount, 0m);
            await db.ExecuteAsync("UPDATE severance_payments SET status = 'confirmed', pay_date = NULL WHERE severance_id = @Id", new { Id = id });
            Assert.Contains("회계장부에 기록이 없던", await svc.CancelSeveranceAsync(w.T, w.Owner, id));
            Assert.Equal("cancelled", await SeveranceStatusAsync(db, w, id));
        }
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM journal_entries WHERE tenant_id = @T", new { w.T }));
    }

    [Fact(DisplayName = "결함 65 두 사람이 같이 확정하고 취소함 — 분개는 한 벌씩이고 멈추지 않음")]
    public async Task 퇴직금_두_사람이_같이()
    {
        await using var db = await OpenAsync(nameof(퇴직금_두_사람이_같이));
        if (db is null) return;
        await using var other = (await OpenAsync(nameof(퇴직금_두_사람이_같이)))!;
        var w = await SeveranceWorldAsync(db);

        async Task<int> Both(Func<PayrollService, Task> act)
        {
            var results = await Task.WhenAll(new[] { db, other }.Select(c => Task.Run(() => Record.ExceptionAsync(() => act(new PayrollService(c))))));
            Assert.All(results.Where(r => r is not null), r => Assert.IsType<InvalidOperationException>(r));
            return results.Count(r => r is null);
        }

        for (var i = 1; i <= 5; i++)
        {
            var id = await NewSeveranceAsync(db, w);
            Assert.Equal(1, await Both(s => s.ConfirmSeveranceAsync(w.T, w.Owner, id)));
            Assert.Equal((i, i - 1), (await EntriesAsync(db, w, "severance"), await EntriesAsync(db, w, "severance_cancel")));
            Assert.Equal(1, await Both(s => s.CancelSeveranceAsync(w.T, w.Owner, id)));
            Assert.Equal((i, i), (await EntriesAsync(db, w, "severance"), await EntriesAsync(db, w, "severance_cancel")));
        }
        Assert.Equal((0m, 0m, 0m), await SeveranceBooksAsync(db, w));
    }

    [Fact(DisplayName = "결함 65 공제액이 퇴직금보다 크거나 음수면 저장이 거절되고, 그런 옛 자료와 지급일이 빈 것은 확정이 거절됨")]
    public async Task 틀린_금액과_빈_지급일은_거절()
    {
        await using var db = await OpenAsync(nameof(틀린_금액과_빈_지급일은_거절));
        if (db is null) return;
        var w = await SeveranceWorldAsync(db);
        var svc = new PayrollService(db);
        foreach (var (amount, tax) in new[] { (50_000m, 50_001m), (-1m, 0m), (1m, -1m) })
            await Assert.ThrowsAsync<InvalidOperationException>(() => NewSeveranceAsync(db, w, amount, tax));
        var backwards = SeveranceRequest(w);
        backwards.ServiceDays = -1;
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.SaveSeveranceAsync(w.T, w.Owner, backwards));
        Assert.Empty(await svc.GetSeveranceListAsync(w.T, null));

        var bad = await NewSeveranceAsync(db, w);
        await db.ExecuteAsync("UPDATE severance_payments SET tax_amount = 1000001 WHERE severance_id = @Id", new { Id = bad });
        var noDay = await NewSeveranceAsync(db, w, day: null);
        Assert.Contains("공제액", (await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ConfirmSeveranceAsync(w.T, w.Owner, bad))).Message);
        Assert.Contains("지급일", (await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ConfirmSeveranceAsync(w.T, w.Owner, noDay))).Message);
        Assert.Equal(("draft", "draft", 0), (await SeveranceStatusAsync(db, w, bad), await SeveranceStatusAsync(db, w, noDay), await EntriesAsync(db, w, "severance")));
    }

    [Fact(DisplayName = "결함 65 80600 이 비용이 아니거나 없는 회사 — 확정이 까닭을 보이고 멈춤. 이름만 다른 비용 계정이면 그 계정에 적힘")]
    public async Task 퇴직급여_계정이_비용이_아니면_확정이_막힌다()
    {
        await using var db = await OpenAsync(nameof(퇴직급여_계정이_비용이_아니면_확정이_막힌다));
        if (db is null) return;
        var w = await SeveranceWorldAsync(db);
        var svc = new PayrollService(db);
        var id = await NewSeveranceAsync(db, w);
        Task<InvalidOperationException> Refused() => Assert.ThrowsAsync<InvalidOperationException>(() => svc.ConfirmSeveranceAsync(w.T, w.Owner, id));

        await db.ExecuteAsync("UPDATE accounts SET account_name = '보증금', account_type = 'asset' WHERE tenant_id = @T AND account_code = '80600'", new { w.T });
        var kind = (await Refused()).Message;
        Assert.Contains("보증금", kind);
        Assert.Contains("비용 계정이 아니라서", kind);
        await db.ExecuteAsync("DELETE FROM accounts WHERE tenant_id = @T AND account_code = '80600'", new { w.T });
        Assert.Contains("퇴직급여(80600)가 없어", (await Refused()).Message);
        Assert.Equal(("draft", 0), (await SeveranceStatusAsync(db, w, id), await EntriesAsync(db, w, "severance")));

        await db.ExecuteAsync("INSERT INTO accounts (account_code, tenant_id, account_name, account_type) VALUES ('80600', @T, '퇴직금', 'expense')", new { w.T });
        await svc.ConfirmSeveranceAsync(w.T, w.Owner, id);
        Assert.Equal(1_000_000m, await BalanceAsync(db, w, "80600"));
    }

    [Fact(DisplayName = "결함 65 회계장부에 못 적으면 확정도 되돌아가 「작성중」으로 남음")]
    public async Task 퇴직금_기록실패면_확정도_되돌아간다()
    {
        await using var db = await OpenAsync(nameof(퇴직금_기록실패면_확정도_되돌아간다));
        if (db is null) return;
        var w = await SeveranceWorldAsync(db);
        var id = await NewSeveranceAsync(db, w);
        await db.ExecuteAsync("DELETE FROM accounts WHERE tenant_id = @T AND account_code = '25400'", new { w.T });
        await Assert.ThrowsAnyAsync<Exception>(() => new PayrollService(db).ConfirmSeveranceAsync(w.T, w.Owner, id));
        Assert.Equal(("draft", 0), (await SeveranceStatusAsync(db, w, id), await EntriesAsync(db, w, "severance")));
    }

    [Fact(DisplayName = "결함 65 퇴사자도 고를 수 있고, 최근 명세 셋의 합과 이미 있는 퇴직금 수가 참고로 나오며, 금액은 서버가 만들지 않음")]
    public async Task 퇴사자도_고를수_있다()
    {
        await using var db = await OpenAsync(nameof(퇴사자도_고를수_있다));
        if (db is null) return;
        var w = await SeveranceWorldAsync(db);
        var svc = new PayrollService(db);
        await db.ExecuteAsync("UPDATE employees SET is_active = 0, resign_date = '2026-10-31' WHERE employee_id = @E", new { E = w.Emp });
        // 최근 셋만: 10 · 9 · 7월. 작성중(11월) · 취소(8월)는 안 센다.
        foreach (var (month, status, pay) in new[] { (11, "draft", 9), (10, "paid", 300), (9, "confirmed", 200), (8, "cancelled", 9), (7, "paid", 100), (6, "paid", 9) })
            await db.ExecuteAsync("""
                INSERT INTO payroll_slips (slip_id, tenant_id, employee_id, pay_year, pay_month, total_payment, status)
                VALUES (UUID(), @T, @E, 2026, @M, @Pay, @S)
                """, new { w.T, E = w.Emp, M = month, Pay = pay, S = status });
        Assert.DoesNotContain(await svc.GetContextAsync(w.T, 2026, 11), c => c.EmployeeId == w.Emp);   // 급여의 사원 목록은 그대로 재직자만

        var list = await svc.GetSeveranceEmployeesAsync(w.T);
        Assert.Equal(new[] { w.Emp, w.Boss, w.Owner, w.Other }.Order(), list.Select(e => e.EmployeeId).Order());
        var gone = list.Single(e => e.EmployeeId == w.Emp);
        Assert.Equal((false, new DateTime(2024, 1, 1), (DateTime?)new DateTime(2026, 10, 31)), (gone.IsActive, gone.JoinDate, gone.ResignDate));
        Assert.Equal((3, 600m, "2026-07", "2026-10", 0), (gone.RecentMonths, gone.RecentPayTotal, gone.RecentFrom, gone.RecentTo, gone.LiveCount));
        Assert.Equal((0, 0m, (string?)null), list.Where(e => e.EmployeeId == w.Boss).Select(e => (e.RecentMonths, e.RecentPayTotal, e.RecentFrom)).Single());

        var id = await NewSeveranceAsync(db, w, 0m, 0m);
        var saved = Assert.Single(await svc.GetSeveranceListAsync(w.T, null));
        Assert.Equal((0m, 0m, 0m, 0m), (saved.AvgWage, saved.SeveranceAmount, saved.TaxAmount, saved.NetAmount));
        async Task<int> LiveAsync() => (await svc.GetSeveranceEmployeesAsync(w.T)).Single(e => e.EmployeeId == w.Emp).LiveCount;
        Assert.Equal(1, await LiveAsync());
        await svc.ConfirmSeveranceAsync(w.T, w.Owner, id);
        Assert.Equal(1, await LiveAsync());
        await svc.CancelSeveranceAsync(w.T, w.Owner, id);
        Assert.Equal(0, await LiveAsync());
    }

    [Fact(DisplayName = "결함 65 권한 확인(회사가 다른 퇴직금)")]
    public async Task 퇴직금_회사_확인()
    {
        await using var db = await OpenAsync(nameof(퇴직금_회사_확인));
        if (db is null) return;
        var w = await SeveranceWorldAsync(db);
        var x = await SeveranceWorldAsync(db);
        var svc = new PayrollService(db);
        var draft = await NewSeveranceAsync(db, w);
        var done = await NewSeveranceAsync(db, w, employee: w.Boss);
        await svc.ConfirmSeveranceAsync(w.T, w.Owner, done);

        Assert.Empty(await svc.GetSeveranceListAsync(x.T, null));
        Assert.Empty(await svc.GetSeveranceListAsync(x.T, w.Emp));
        Assert.DoesNotContain(await svc.GetSeveranceEmployeesAsync(x.T), e => e.EmployeeId == w.Emp);
        foreach (var act in new Func<Task>[]
                 {
                     () => svc.SaveSeveranceAsync(x.T, x.Owner, SeveranceRequest(w, 1m, 0m, draft)), () => svc.SaveSeveranceAsync(x.T, x.Owner, SeveranceRequest(w, 1m, 0m)),
                     () => svc.ConfirmSeveranceAsync(x.T, x.Owner, draft), () => svc.CancelSeveranceAsync(x.T, x.Owner, done),
                 })
            await Assert.ThrowsAsync<InvalidOperationException>(act);

        Assert.Equal(("draft", "confirmed"), (await SeveranceStatusAsync(db, w, draft), await SeveranceStatusAsync(db, w, done)));
        Assert.Equal((1_000_000m, 950_000m), await SeveranceAmountsAsync(db, draft));
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM severance_payments WHERE tenant_id = @T", new { x.T }));
        Assert.Equal((1, 0, 0), (await EntriesAsync(db, w, "severance"), await EntriesAsync(db, w, "severance_cancel"), await EntriesAsync(db, x, "severance")));
    }

    [Fact(DisplayName = "결함 65 다른 자동 분개와 같은 대접 — 출납장이 같은 돈인지 묻고, 정합성 검사가 두 번 적힌 돈을 알리고, 장부에 없는 확정분은 안내에 나옴")]
    public async Task 퇴직금도_장부_화면들이_센다()
    {
        await using var db = await OpenAsync(nameof(퇴직금도_장부_화면들이_센다));
        if (db is null) return;
        var w = await SeveranceWorldAsync(db);
        var svc = new PayrollService(db);
        var fin = Finance(db);
        CreateCashbookRequest Out() => new() { TxDate = Day, TxType = "expense", Description = "퇴직금 보냄", Amount = 950_000m, PaymentMethod = "bank_transfer" };
        async Task<string> TwiceAsync() => (await fin.CheckIntegrityAsync(w.T)).Items.Single(i => i.CheckName == "현금출납장에 두 번 적힌 돈").Status;

        // 출납장에 먼저 적고 퇴직금을 나중에 확정한 것
        var early = (await fin.CreateCashbookAsync(Out(), w.T, "u")).Id!;
        var id = await NewSeveranceAsync(db, w);
        await svc.ConfirmSeveranceAsync(w.T, w.Owner, id);
        Assert.Equal("WARN", await TwiceAsync());
        await fin.DeleteCashbookAsync(early, w.T);
        Assert.Equal("OK", await TwiceAsync());

        var asked = await fin.CreateCashbookAsync(Out(), w.T, "u");
        Assert.Null(asked.Id);
        var candidate = Assert.Single(asked.Candidates);
        Assert.Equal(("severance", id, 950_000m), (candidate.DocType, candidate.DocId, candidate.Amount));
        var same = Out();
        (same.SameDocType, same.SameDocId) = ("severance", id);
        var linked = (await fin.CreateCashbookAsync(same, w.T, "u")).Id!;
        Assert.Equal("OK", await TwiceAsync());
        await fin.DeleteCashbookAsync(linked, w.T);
        await svc.CancelSeveranceAsync(w.T, w.Owner, id);
        Assert.NotNull((await fin.CreateCashbookAsync(Out(), w.T, "u")).Id);   // 취소한 퇴직금은 후보가 아니다

        async Task<List<string>> UnpostedAsync() => (await fin.GetTrialBalanceAsync(w.T, null, null)).UnpostedSources;
        await NewSeveranceAsync(db, w);   // 작성중은 아직 적을 것이 아니다
        await svc.ConfirmSeveranceAsync(w.T, w.Owner, await NewSeveranceAsync(db, w, 0m, 0m));
        await svc.ConfirmSeveranceAsync(w.T, w.Owner, await NewSeveranceAsync(db, w));
        Assert.Empty(await UnpostedAsync());
        await db.ExecuteAsync("UPDATE severance_payments SET status = 'confirmed' WHERE tenant_id = @T AND status = 'draft'", new { w.T });
        Assert.Equal(new[] { "퇴직금 1건" }, await UnpostedAsync());
        Assert.True((await fin.GetTrialBalanceAsync(w.T, null, null)).IsBalanced);
    }

    // ── 도우미 ──────────────────────────────────────────────────────

    /// <summary>80600 이 비용으로 있는 회사(<see cref="NewWorldAsync"/> 는 계정을 모두 자산으로 심는다).</summary>
    private static async Task<World> SeveranceWorldAsync(MySqlConnection db)
    {
        var w = await NewWorldAsync(db);
        await db.ExecuteAsync("UPDATE accounts SET account_name = '퇴직급여', account_type = 'expense' WHERE tenant_id = @T AND account_code = '80600'", new { w.T });
        return w;
    }

    private static SaveSeveranceRequest SeveranceRequest(World w, decimal amount = 1_000_000m, decimal tax = 50_000m, string? id = null) => new()
    {
        SeveranceId = id, EmployeeId = w.Emp, JoinDate = new(2024, 1, 1), ResignDate = new(2026, 10, 31), ServiceDays = 1_035,
        SeveranceAmount = amount, TaxAmount = tax, PayDate = Day,
    };

    private static Task<string> NewSeveranceAsync(MySqlConnection db, World w, decimal amount = 1_000_000m, decimal tax = 50_000m, string? employee = null)
        => NewSeveranceAsync(db, w, Day, amount, tax, employee);

    private static Task<string> NewSeveranceAsync(MySqlConnection db, World w, DateTime? day, decimal amount = 1_000_000m, decimal tax = 50_000m, string? employee = null)
    {
        var request = SeveranceRequest(w, amount, tax);
        (request.PayDate, request.EmployeeId) = (day, employee ?? w.Emp);
        return new PayrollService(db).SaveSeveranceAsync(w.T, w.Owner, request);
    }

    private static Task<string?> SeveranceStatusAsync(MySqlConnection db, World w, string id)
        => db.ExecuteScalarAsync<string?>("SELECT status FROM severance_payments WHERE tenant_id = @T AND severance_id = @Id", new { w.T, Id = id });

    private static Task<(decimal, decimal)> SeveranceAmountsAsync(MySqlConnection db, string id)
        => db.QuerySingleAsync<(decimal, decimal)>("SELECT severance_amount, net_amount FROM severance_payments WHERE severance_id = @Id", new { Id = id });

    /// <summary>퇴직급여 · 예수금 · 보통예금의 차변 − 대변.</summary>
    private static async Task<(decimal, decimal, decimal)> SeveranceBooksAsync(MySqlConnection db, World w)
        => (await BalanceAsync(db, w, "80600"), await BalanceAsync(db, w, "25400"), await BalanceAsync(db, w, "10300"));
}
