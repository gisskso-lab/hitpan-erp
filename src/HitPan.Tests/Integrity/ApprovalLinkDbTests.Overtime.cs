using Dapper;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.DTOs.Payroll;
using HitPan.Application.Services;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결함 66 — 초과근무 금액이 회계장부와 급여에 이어지는지 출하 DDL 로 만든 격리 DB 에서 잰다.</summary>
public sealed partial class ApprovalLinkDbTests
{
    private const decimal Won3 = 30_000m;

    // ── 승인 → 회계장부 ─────────────────────────────────────────────

    [Theory(DisplayName = "결함 66 초과근무를 승인하면 적은 금액이 근무일로 장부에 한 번(급여 / 미지급금). 두 번 눌러도 한 번")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task 초과근무_승인하면_적은금액_한번(bool screen)
    {
        await using var db = await OpenAsync(nameof(초과근무_승인하면_적은금액_한번));
        if (db is null) return;
        var w = await NewWorldAsync(db, "overtime");
        var id = await NewOvertimeAsync(db, w, Won3);
        await ApproveOvertimeAsync(db, w, id, screen);

        Assert.Equal("approved", await OvertimeStatusAsync(db, id));
        Assert.Equal("approved", await ApprovalStatusAsync(db, await ApprovalIdAsync(db, w, "overtime", id)));
        Assert.Equal((Won3, -Won3), (await BalanceAsync(db, w, "80100"), await BalanceAsync(db, w, "25300")));
        Assert.Equal((Day, id), await db.QuerySingleAsync<(DateTime, string)>(
            "SELECT entry_date, source_id FROM journal_entries WHERE tenant_id = @T AND source_type = 'overtime'", new { w.T }));

        // 다시 누름 — 업무 화면은 이미 처리됨, 결재함은 닫힌 문서라 거절. 장부는 그대로다.
        Assert.False(await new HrService(db).ApproveOvertimeAsync(id, w.T, "approved", default, w.Owner, "대표"));
        await Record.ExceptionAsync(async () => await ProcessAsync(db, w, await ApprovalIdAsync(db, w, "overtime", id), w.Owner, "approved"));
        Assert.Equal(1, await EntriesAsync(db, w, "overtime"));
    }

    [Theory(DisplayName = "결함 66 금액이 0인 초과근무는 마감한 달이어도 승인되고 장부에 안 적힘")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task 금액0은_기록없음_마감한달도_승인됨(bool screen)
    {
        await using var db = await OpenAsync(nameof(금액0은_기록없음_마감한달도_승인됨));
        if (db is null) return;
        var w = await NewWorldAsync(db, "overtime");
        var id = await NewOvertimeAsync(db, w, 0m);
        await CloseNovemberAsync(db, w);
        await ApproveOvertimeAsync(db, w, id, screen);
        Assert.Equal("approved", await OvertimeStatusAsync(db, id));
        Assert.Equal(0, await EntriesAsync(db, w, "overtime"));
        Assert.Empty(await OffersAsync(db, w));
    }

    [Theory(DisplayName = "결함 66 마감한 달 — 금액이 있으면 승인이 막히고 결재 문서도 대기로 남음. 반려는 됨")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task 마감월_초과근무_승인막힘_반려는됨(bool screen)
    {
        await using var db = await OpenAsync(nameof(마감월_초과근무_승인막힘_반려는됨));
        if (db is null) return;
        var w = await NewWorldAsync(db, "overtime");
        var id = await NewOvertimeAsync(db, w, Won3);
        await CloseNovemberAsync(db, w);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => ApproveOvertimeAsync(db, w, id, screen));
        Assert.Contains("마감된 기간입니다", ex.Message);
        var approval = await ApprovalIdAsync(db, w, "overtime", id);
        Assert.Equal(("pending", "pending", 0), (await OvertimeStatusAsync(db, id), await ApprovalStatusAsync(db, approval), await EntriesAsync(db, w, "overtime")));

        if (screen) Assert.True(await new HrService(db).ApproveOvertimeAsync(id, w.T, "rejected", default, w.Owner, "대표"));
        else await ProcessAsync(db, w, approval, w.Owner, "rejected", "까닭");
        Assert.Equal(("rejected", "rejected", 0), (await OvertimeStatusAsync(db, id), await ApprovalStatusAsync(db, approval), await EntriesAsync(db, w, "overtime")));
    }

    [Theory(DisplayName = "결함 66 장부에 못 적으면 승인도 되돌아가 「대기」로 남음")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task 초과근무_장부실패_승인도_되돌아감(bool screen)
    {
        await using var db = await OpenAsync(nameof(초과근무_장부실패_승인도_되돌아감));
        if (db is null) return;
        var w = await NewWorldAsync(db, "overtime");
        var id = await NewOvertimeAsync(db, w, Won3);
        await db.ExecuteAsync("DELETE FROM accounts WHERE tenant_id = @T AND account_code = '25300'", new { w.T });
        await Assert.ThrowsAnyAsync<Exception>(() => ApproveOvertimeAsync(db, w, id, screen));
        Assert.Equal(("pending", "pending", 0), (await OvertimeStatusAsync(db, id),
            await ApprovalStatusAsync(db, await ApprovalIdAsync(db, w, "overtime", id)), await EntriesAsync(db, w, "overtime")));
    }

    [Fact(DisplayName = "결함 66 두 사람이 업무 화면과 결재함에서 동시에 승인해도 장부는 한 번이고 멈추지 않음")]
    public async Task 초과근무_동시승인_장부는_한번()
    {
        await using var db = await OpenAsync(nameof(초과근무_동시승인_장부는_한번));
        if (db is null) return;
        await using var other = (await OpenAsync(nameof(초과근무_동시승인_장부는_한번)))!;
        var w = await NewWorldAsync(db, "overtime");
        for (var round = 1; round <= 5; round++)
        {
            var id = await NewOvertimeAsync(db, w, Won3);
            var approval = await ApprovalIdAsync(db, w, "overtime", id);
            await ProcessAsync(db, w, approval, w.Boss, "approved");
            var results = await Task.WhenAll(
                Task.Run(() => Record.ExceptionAsync(() => new HrService(db).ApproveOvertimeAsync(id, w.T, "approved", default, w.Owner, "대표"))),
                Task.Run(() => Record.ExceptionAsync(() => ProcessAsync(other, w, approval, w.Owner, "approved"))));
            Assert.All(results.Where(r => r is not null), r => Assert.IsType<InvalidOperationException>(r));
            Assert.Equal(("approved", "approved", round),
                (await OvertimeStatusAsync(db, id), await ApprovalStatusAsync(db, approval), await EntriesAsync(db, w, "overtime")));
        }
    }

    [Fact(DisplayName = "결함 66 신청 — 22:00 ~ 02:00 은 4시간, 같은 시각과 음수 금액은 거절. 결재에는 시간이 가고 제목에는 금액이 없으며 상세에 금액이 보임")]
    public async Task 초과근무_신청_시각과_금액()
    {
        await using var db = await OpenAsync(nameof(초과근무_신청_시각과_금액));
        if (db is null) return;
        var w = await NewWorldAsync(db, "overtime");
        var id = await NewOvertimeAsync(db, w, Won3, start: 22, end: 2);
        var row = (await new HrService(db).GetOvertimeAsync(w.T, null, null, true, null)).Single();
        Assert.Equal((id, 4.0m, (decimal?)Won3, "pending"), (row.OvertimeId, row.Hours, row.Amount, row.Status));

        var approval = await ApprovalIdAsync(db, w, "overtime", id);
        var (title, basis) = await db.QuerySingleAsync<(string, decimal)>("SELECT title, amount FROM approval_documents WHERE approval_id = @Id", new { Id = approval });
        Assert.Equal(("초과근무 신청: 2026-11-10 4시간", 4m), (title, basis));
        var detail = (await Approval(db).GetDetailForViewerAsync(approval, w.T, w.Boss))!;
        Assert.Equal("30,000원", detail.Contents.Single(c => c.Name == "수당 금액").Value);
        Assert.Null(await Approval(db).GetDetailForViewerAsync(approval, w.T, w.Other));   // 결재와 상관없는 직원

        await Assert.ThrowsAsync<InvalidOperationException>(() => NewOvertimeAsync(db, w, 0m, start: 18, end: 18));
        await Assert.ThrowsAsync<InvalidOperationException>(() => NewOvertimeAsync(db, w, -1m));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM overtime WHERE tenant_id = @T", new { w.T }));
    }

    // ── 급여 ────────────────────────────────────────────────────────

    [Theory(DisplayName = "결함 66 초과근무 3만을 급여에 넣어 지급 — 비용은 실제 총지급액만큼 한 번, 미지급금은 0, 차변 = 대변. 줄 금액을 올리거나 내려도 같음")]
    [InlineData(3_100_000, 280_000, 30_000)]
    [InlineData(3_100_000, 280_000, 50_000)]
    [InlineData(3_100_000, 280_000, 10_000)]
    [InlineData(3_100_000, 280_000, 0)]
    [InlineData(0, 0, 10_000)]          // 급여 총액이 이미 잡은 수당보다 적음
    [InlineData(0, 0, 0)]
    public async Task 급여에_넣어_지급하면_비용은_한번(int basePay, int deduct, int line)
    {
        await using var db = await OpenAsync(nameof(급여에_넣어_지급하면_비용은_한번));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        var id = await ApprovedOvertimeAsync(db, w, Won3);
        var svc = new PayrollService(db);
        var slip = await svc.SaveSlipAsync(w.T, w.Owner, OvertimeSlip(w, [id], line, basePay, deduct));
        await svc.ConfirmSlipAsync(w.T, w.Owner, slip);
        Assert.Null(await svc.MarkPaidAsync(w.T, w.Owner, slip, Day));

        decimal gross = basePay + line;
        Assert.Equal((gross, 0m, -(decimal)deduct, -(gross - deduct)),
            (await BalanceAsync(db, w, "80100"), await BalanceAsync(db, w, "25300"), await BalanceAsync(db, w, "25400"), await BalanceAsync(db, w, "10300")));
        Assert.Equal((1, 1), (await EntriesAsync(db, w, "overtime"), await EntriesAsync(db, w, "payroll")));
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM (SELECT entry_id FROM journal_lines WHERE tenant_id = @T GROUP BY entry_id HAVING SUM(debit_amount) <> SUM(credit_amount)) x
            """, new { w.T }));
    }

    [Fact(DisplayName = "결함 66 급여에 넣을 수 없는 초과근무 — 다른 사원 · 다른 회사 · 승인 전 · 반려 · 없는 번호 · 공제 줄 · 같은 것 두 번은 거절되고 명세가 안 생김")]
    public async Task 급여에_넣을수없는_초과근무는_거절()
    {
        await using var db = await OpenAsync(nameof(급여에_넣을수없는_초과근무는_거절));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        var stranger = await NewWorldAsync(db);
        var svc = new PayrollService(db);
        var mine = await ApprovedOvertimeAsync(db, w, Won3);
        var rejected = await NewOvertimeAsync(db, w, Won3);
        await new HrService(db).ApproveOvertimeAsync(rejected, w.T, "rejected", default, w.Owner, "대표");
        var bad = new Dictionary<string, string[]>
        {
            ["다른 사원"] = [mine, await ApprovedOvertimeAsync(db, w, Won3, w.Other)],
            ["다른 회사"] = [await ApprovedOvertimeAsync(db, stranger, Won3)],
            ["승인 전"] = [await NewOvertimeAsync(db, w, Won3)],
            ["반려"] = [rejected],
            ["없는 번호"] = [Guid.NewGuid().ToString()],
            ["두 번"] = [mine, mine],
        };
        foreach (var (why, ids) in bad)
            Assert.True(await Record.ExceptionAsync(() => svc.SaveSlipAsync(w.T, w.Owner, OvertimeSlip(w, ids))) is InvalidOperationException, why);
        var deduct = OvertimeSlip(w, [mine]);
        deduct.Lines.Single(l => l.OvertimeId is not null).LineType = "deduct";
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.SaveSlipAsync(w.T, w.Owner, deduct));
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM payroll_slips WHERE tenant_id = @T", new { w.T }));

        // 고칠 때는 명세에 적힌 사원이 기준이다. 화면이 다른 사원 번호를 보내도 그 사원의 초과근무는 안 들어간다.
        var slip = await svc.SaveSlipAsync(w.T, w.Owner, OvertimeSlip(w, [mine]));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.SaveSlipAsync(w.T, w.Owner, OvertimeSlip(w, [bad["다른 사원"][1]], slipId: slip, employee: w.Other)));
        Assert.Equal(mine, (await svc.GetSlipAsync(w.T, slip))!.Lines.Single(l => l.OvertimeId is not null).OvertimeId);
    }

    [Fact(DisplayName = "결함 66 같은 초과근무는 두 명세에 못 넣음 — 차례로도, 두 사람이 동시에 넣어도 하나만")]
    public async Task 같은_초과근무는_두명세에_못넣는다()
    {
        await using var db = await OpenAsync(nameof(같은_초과근무는_두명세에_못넣는다));
        if (db is null) return;
        await using var other = (await OpenAsync(nameof(같은_초과근무는_두명세에_못넣는다)))!;
        var w = await NewWorldAsync(db);
        var id = await ApprovedOvertimeAsync(db, w, Won3);
        var svc = new PayrollService(db);
        var first = await svc.SaveSlipAsync(w.T, w.Owner, OvertimeSlip(w, [id]));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.SaveSlipAsync(w.T, w.Owner, OvertimeSlip(w, [id], month: 12)));
        Assert.Contains("이미 다른 급여명세서", ex.Message);
        Assert.Equal(first, await svc.SaveSlipAsync(w.T, w.Owner, OvertimeSlip(w, [id], 40_000, slipId: first)));   // 제 명세를 고치는 것은 된다

        for (var round = 0; round < 5; round++)
        {
            var x = await NewWorldAsync(db);
            var shared = await ApprovedOvertimeAsync(db, x, Won3);
            var results = await Task.WhenAll(new[] { (Db: db, Month: 11), (Db: other, Month: 12) }.Select(a => Task.Run(() =>
                Record.ExceptionAsync(() => new PayrollService(a.Db).SaveSlipAsync(x.T, x.Owner, OvertimeSlip(x, [shared], month: a.Month))))));
            Assert.IsType<InvalidOperationException>(Assert.Single(results, r => r is not null));
            Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM payroll_slip_lines WHERE tenant_id = @T AND overtime_id = @Id", new { x.T, Id = shared }));
        }
    }

    [Fact(DisplayName = "결함 66 급여를 취소하면 미지급금이 되살아나고 초과근무가 다시 제안됨. 새 명세로 지급하면 다시 0")]
    public async Task 급여취소하면_다시_제안된다()
    {
        await using var db = await OpenAsync(nameof(급여취소하면_다시_제안된다));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        var id = await ApprovedOvertimeAsync(db, w, Won3);
        await ApprovedOvertimeAsync(db, w, Won3, day: new DateTime(2026, 12, 1));   // 다음 달 근무는 이 달에 안 나온다
        var svc = new PayrollService(db);
        var offer = Assert.Single(await OffersAsync(db, w));
        Assert.Equal((id, Day, 3m, Won3, null), (offer.OvertimeId, offer.WorkDate, offer.Hours, offer.Amount, offer.SlipId));

        var slip = await svc.SaveSlipAsync(w.T, w.Owner, OvertimeSlip(w, [id]));
        Assert.Equal(slip, Assert.Single(await OffersAsync(db, w)).SlipId);                       // 이 명세를 고칠 때만 쓴다
        Assert.DoesNotContain(await OffersAsync(db, w, 12), o => o.OvertimeId == id);             // 다른 달에는 안 나온다
        await svc.CancelSlipAsync(w.T, w.Owner, slip);                                            // 지급 전 취소
        Assert.Null(Assert.Single(await OffersAsync(db, w)).SlipId);

        slip = await svc.SaveSlipAsync(w.T, w.Owner, OvertimeSlip(w, [id], 50_000));
        await svc.ConfirmSlipAsync(w.T, w.Owner, slip);
        await svc.MarkPaidAsync(w.T, w.Owner, slip, Day);
        await svc.CancelSlipAsync(w.T, w.Owner, slip);                                            // 지급 뒤 취소
        Assert.Null(Assert.Single(await OffersAsync(db, w)).SlipId);
        Assert.Equal((2 * Won3, -2 * Won3, 0m, 0m), (await BalanceAsync(db, w, "80100"), await BalanceAsync(db, w, "25300"),
            await BalanceAsync(db, w, "25400"), await BalanceAsync(db, w, "10300")));

        var again = await svc.SaveSlipAsync(w.T, w.Owner, OvertimeSlip(w, [id]));
        await svc.ConfirmSlipAsync(w.T, w.Owner, again);
        await svc.MarkPaidAsync(w.T, w.Owner, again, Day);
        Assert.Equal((3_130_000m + Won3, -Won3), (await BalanceAsync(db, w, "80100"), await BalanceAsync(db, w, "25300")));   // 남은 3만은 12월 근무분
    }

    [Fact(DisplayName = "결함 66 안 넣은 승인 초과근무가 있으면 확정과 지급에서 모두 알리고 막지 않음. 금액 0 · 다음 달 · 남의 것은 세지 않음")]
    public async Task 안넣은_초과근무는_확정과_지급에서_알림()
    {
        await using var db = await OpenAsync(nameof(안넣은_초과근무는_확정과_지급에서_알림));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        await ApprovedOvertimeAsync(db, w, 0m);
        await ApprovedOvertimeAsync(db, w, Won3, day: new DateTime(2026, 12, 1));
        await ApprovedOvertimeAsync(db, w, Won3, w.Other);
        var svc = new PayrollService(db);
        var quiet = await svc.SaveSlipAsync(w.T, w.Owner, OvertimeSlip(w, []));
        Assert.Null(await svc.ConfirmSlipAsync(w.T, w.Owner, quiet));

        await ApprovedOvertimeAsync(db, w, Won3, day: new DateTime(2026, 11, 30));
        Assert.Contains("넣지 않은 승인 초과근무 1건이 있습니다", await svc.MarkPaidAsync(w.T, w.Owner, quiet, Day));
        Assert.Equal("paid", (await svc.GetSlipAsync(w.T, quiet))!.Status);

        var loud = await svc.SaveSlipAsync(w.T, w.Owner, OvertimeSlip(w, [], employee: w.Other));
        Assert.Contains("넣지 않은 승인 초과근무 1건이 있습니다", await svc.ConfirmSlipAsync(w.T, w.Owner, loud));
        Assert.Equal("confirmed", (await svc.GetSlipAsync(w.T, loud))!.Status);
    }

    [Fact(DisplayName = "결함 66 장부에 없는 승인 초과근무는 회계장부 화면의 「아직 안 들어온 업무」에 나옴")]
    public async Task 장부에_없는_초과근무는_안내에_나옴()
    {
        await using var db = await OpenAsync(nameof(장부에_없는_초과근무는_안내에_나옴));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        await ApprovedOvertimeAsync(db, w, Won3);
        await ApprovedOvertimeAsync(db, w, 0m);
        Assert.Empty((await Finance(db).GetTrialBalanceAsync(w.T, null, null)).UnpostedSources);
        await db.ExecuteAsync("UPDATE overtime SET amount = 5000 WHERE tenant_id = @T AND amount = 0", new { w.T });
        Assert.Equal(new[] { "초과근무 1건" }, (await Finance(db).GetTrialBalanceAsync(w.T, null, null)).UnpostedSources);
    }

    [Fact(DisplayName = "DB-155 자료가 있는 옛 모양 회사 — 두 번 돌려도 자료가 그대로고 표 모양이 출하 DDL 과 같음")]
    public async Task Migration155_OnOldShapeWithData_Twice()
    {
        await using var db = await OpenAsync(nameof(Migration155_OnOldShapeWithData_Twice));
        if (db is null) return;
        async Task<string[]> Shape() => [(await db.QuerySingleAsync<(string, string)>("SHOW CREATE TABLE overtime")).Item2,
            (await db.QuerySingleAsync<(string, string)>("SHOW CREATE TABLE payroll_slip_lines")).Item2];
        var shipped = await Shape();
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM schema_migrations WHERE migration_id = 'DB-155'"));

        await db.ExecuteAsync("""
            ALTER TABLE overtime DROP COLUMN amount;
            ALTER TABLE payroll_slip_lines DROP INDEX idx_payroll_line_overtime;
            ALTER TABLE payroll_slip_lines DROP COLUMN overtime_id;
            """);
        var w = await NewWorldAsync(db);
        await InsertOvertimeAsync(db, w);
        await db.ExecuteAsync("INSERT INTO payroll_slip_lines (line_id, tenant_id, slip_id, line_type, item_name, amount) VALUES (UUID(), @T, 'S', 'payment', '기본급', 1000)", new { w.T });
        const string snapshot = """
            SELECT CONCAT_WS('|', overtime_id, status, hours, updated_at) FROM overtime
            UNION ALL SELECT CONCAT_WS('|', line_id, item_name, amount, updated_at) FROM payroll_slip_lines ORDER BY 1
            """;
        var before = (await db.QueryAsync<string>(snapshot)).ToList();

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "src", "HitPan.sln"))) dir = dir.Parent;
        var sql = await File.ReadAllTextAsync(Path.Combine(dir.FullName, "src", "HitPan.API", "Migrations", "SQL", "DB-155_overtime_amount.sql"));
        for (var pass = 0; pass < 2; pass++)
        {
            await db.ExecuteAsync(sql);
            Assert.Equal(before, (await db.QueryAsync<string>(snapshot)).ToList());
            Assert.Equal(shipped, await Shape());
        }
        Assert.Equal((0, 0), await db.QuerySingleAsync<(int, int)>(
            "SELECT (SELECT COUNT(*) FROM overtime WHERE amount <> 0), (SELECT COUNT(*) FROM payroll_slip_lines WHERE overtime_id IS NOT NULL)"));
    }

    // ── 도우미 ──────────────────────────────────────────────────────

    /// <summary>신청 화면이 부르는 그 함수로 올린다. 결재를 쓰는 회사면 결재 문서도 생긴다.</summary>
    private static Task<string> NewOvertimeAsync(MySqlConnection db, World w, decimal amount, string? employee = null, DateTime? day = null, int start = 18, int end = 21)
        => new HrService(db).CreateOvertimeAsync(new CreateOvertimeRequest
        {
            WorkDate = day ?? Day, StartTime = TimeSpan.FromHours(start), EndTime = TimeSpan.FromHours(end), Reason = "납기", Amount = amount,
        }, w.T, employee ?? w.Emp);

    private static async Task<string> ApprovedOvertimeAsync(MySqlConnection db, World w, decimal amount, string? employee = null, DateTime? day = null)
    {
        var id = await NewOvertimeAsync(db, w, amount, employee, day);
        Assert.True(await new HrService(db).ApproveOvertimeAsync(id, w.T, "approved", default, w.Owner, "대표"));
        return id;
    }

    /// <summary>업무 화면 또는 결재함(부장 → 대표)에서 끝까지 승인.</summary>
    private static async Task ApproveOvertimeAsync(MySqlConnection db, World w, string id, bool screen)
    {
        if (screen) { Assert.True(await new HrService(db).ApproveOvertimeAsync(id, w.T, "approved", default, w.Owner, "대표")); return; }
        var approval = await ApprovalIdAsync(db, w, "overtime", id);
        await ProcessAsync(db, w, approval, w.Boss, "approved");
        Assert.Equal(0, await EntriesAsync(db, w, "overtime"));   // 중간 단계에서는 안 적는다
        await ProcessAsync(db, w, approval, w.Owner, "approved");
    }

    private static SavePayrollSlipRequest OvertimeSlip(World w, string[] overtimes, decimal line = Won3, decimal basePay = 3_100_000m,
        decimal deduct = 280_000m, string? slipId = null, string? employee = null, int month = 11) => new()
    {
        SlipId = slipId, EmployeeId = employee ?? w.Emp, PayYear = 2026, PayMonth = month,
        Lines =
        [
            new() { LineType = "payment", ItemName = "기본급", Amount = basePay },
            new() { LineType = "deduct", ItemName = "소득세", Amount = deduct },
            .. overtimes.Select(o => new PayrollSlipLineDto { LineType = "payment", ItemName = "초과근무수당(3시간)", Amount = line, OvertimeId = o }),
        ]
    };

    private static async Task<List<PayrollOvertimeDto>> OffersAsync(MySqlConnection db, World w, int month = 11)
        => (await new PayrollService(db).GetContextAsync(w.T, 2026, month)).Single(c => c.EmployeeId == w.Emp).Overtimes;

    private static Task CloseNovemberAsync(MySqlConnection db, World w)
        => db.ExecuteAsync("INSERT INTO monthly_closing (closing_id, tenant_id, `year_month`, status) VALUES (UUID(), @T, '202611', 'closed')", new { w.T });

    private static Task<string?> OvertimeStatusAsync(MySqlConnection db, string id)
        => db.ExecuteScalarAsync<string?>("SELECT status FROM overtime WHERE overtime_id = @Id", new { Id = id });
}
