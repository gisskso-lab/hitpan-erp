using Dapper;
using HitPan.Application.DTOs.Payroll;
using HitPan.Application.Services;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261229 결함 64 — 급여 지급 · 취소를 출하 DDL 로 만든 격리 DB 에서 잰다.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Fact(DisplayName = "결함 64 지급한 급여를 취소하면 반대 기록이 한 번만 적히고 장부 합이 지급 전으로 돌아감. 두 번째 취소는 거절")]
    public async Task PaidPayroll_Cancel_ReversesOnce()
    {
        await using var db = await OpenAsync(nameof(PaidPayroll_Cancel_ReversesOnce));
        if (db is null) return;
        var w = await NewWorldAsync(db);   // 결재를 안 쓰는 회사
        var svc = new PayrollService(db);
        var id = await PaidSlipAsync(db, w);
        Assert.Equal(3_100_000m, await BalanceAsync(db, w, "80100"));

        Assert.Null(await svc.CancelSlipAsync(w.T, w.Owner, id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CancelSlipAsync(w.T, w.Owner, id));

        Assert.Equal((1, 1), (await EntriesAsync(db, w, "payroll"), await EntriesAsync(db, w, "payroll_cancel")));
        foreach (var account in new[] { "80100", "25400", "10300" })
            Assert.Equal(0m, await BalanceAsync(db, w, account));
        var slip = (await svc.GetSlipAsync(w.T, id))!;
        Assert.Equal(("cancelled", true), (slip.Status, slip.IsVoided));
        Assert.Equal(2, slip.Lines.Count);
    }

    [Fact(DisplayName = "결함 64 지급을 취소한 달을 새로 등록해 지급하면 장부에 남고, 옛 명세는 그대로, 사원은 한 줄, 살아 있는 명세는 한 달에 하나")]
    public async Task PaidPayroll_Cancel_ThenNewSlip_IsPosted()
    {
        await using var db = await OpenAsync(nameof(PaidPayroll_Cancel_ThenNewSlip_IsPosted));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        var svc = new PayrollService(db);
        var old = await PaidSlipAsync(db, w);
        await svc.CancelSlipAsync(w.T, w.Owner, old);

        var id = await PaidSlipAsync(db, w, 3_000_000m);
        Assert.NotEqual(old, id);
        Assert.Equal(2, await EntriesAsync(db, w, "payroll"));
        Assert.Equal(3_000_000m, await BalanceAsync(db, w, "80100"));
        Assert.Equal(3_100_000m, (await svc.GetSlipAsync(w.T, old))!.TotalPayment);
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.SaveSlipAsync(w.T, w.Owner, SlipRequest(w, 1m, old)));

        var context = Assert.Single(await svc.GetContextAsync(w.T, 2026, 11), c => c.EmployeeId == w.Emp);
        Assert.Equal(id, context.ExistingSlipId);
        Assert.Equal(new[] { id, old }, (await svc.GetSlipsAsync(w.T, 2026, 11, w.Emp)).Select(s => s.SlipId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.SaveSlipAsync(w.T, w.Owner, SlipRequest(w)));

        // 두 번째 명세도 지급까지 갔다가 취소할 수 있다(취소한 명세가 여럿이어도 유일 조건에 안 걸린다).
        await svc.CancelSlipAsync(w.T, w.Owner, id);
        Assert.Equal(0m, await BalanceAsync(db, w, "80100"));
        // 살아 있는 명세 둘은 DB 도 거절한다.
        await InsertLiveSlipAsync(db, w);
        await Assert.ThrowsAsync<MySqlException>(() => InsertLiveSlipAsync(db, w));
    }

    [Fact(DisplayName = "결함 64 마감한 달은 지급도 취소도 막히고 상태 · 장부가 그대로")]
    public async Task ClosedMonth_PayrollPayAndCancel_Refused()
    {
        await using var db = await OpenAsync(nameof(ClosedMonth_PayrollPayAndCancel_Refused));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        var svc = new PayrollService(db);
        var paid = await PaidSlipAsync(db, w);
        var waiting = await ConfirmedSlipAsync(db, w, employee: w.Other);
        await db.ExecuteAsync("INSERT INTO monthly_closing (closing_id, tenant_id, `year_month`, status) VALUES (UUID(), @T, '202611', 'closed')", new { w.T });

        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CancelSlipAsync(w.T, w.Owner, paid));
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.MarkPaidAsync(w.T, w.Owner, waiting, Day));
        Assert.Equal(("paid", "confirmed"), ((await svc.GetSlipAsync(w.T, paid))!.Status, (await svc.GetSlipAsync(w.T, waiting))!.Status));
        Assert.Equal((1, 0), (await EntriesAsync(db, w, "payroll"), await EntriesAsync(db, w, "payroll_cancel")));
    }

    [Fact(DisplayName = "결함 64 회계장부에 못 적으면 지급도 되돌아가 「확정」으로 남음")]
    public async Task Payroll_JournalFails_StaysConfirmed()
    {
        await using var db = await OpenAsync(nameof(Payroll_JournalFails_StaysConfirmed));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        var id = await ConfirmedSlipAsync(db, w);
        await db.ExecuteAsync("DELETE FROM accounts WHERE tenant_id = @T AND account_code = '25400'", new { w.T });

        await Assert.ThrowsAnyAsync<Exception>(() => new PayrollService(db).MarkPaidAsync(w.T, w.Owner, id, Day));
        Assert.Equal("confirmed", (await new PayrollService(db).GetSlipAsync(w.T, id))!.Status);
        Assert.Equal(0, await EntriesAsync(db, w, "payroll"));
    }

    [Fact(DisplayName = "결함 64 회계 기록이 없던 옛 지급분 — 상태만 취소하고 알려 줌")]
    public async Task OldPaidPayroll_WithoutEntry_CancelsWithNotice()
    {
        await using var db = await OpenAsync(nameof(OldPaidPayroll_WithoutEntry_CancelsWithNotice));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        var id = await InsertLiveSlipAsync(db, w, "paid");
        Assert.Contains("회계장부에 기록이 없던", await new PayrollService(db).CancelSlipAsync(w.T, w.Owner, id));
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM journal_entries WHERE tenant_id = @T", new { w.T }));
    }

    [Fact(DisplayName = "결함 17 · 64 결재를 쓰는 회사 — 대기 · 반려면 지급이 막히고, 고쳐서 다시 확정하면 결재가 다시 열리고, 승인되면 지급됨. 지급을 취소하면 결재도 취소")]
    public async Task Payroll_PayFollowsApproval()
    {
        await using var db = await OpenAsync(nameof(Payroll_PayFollowsApproval));
        if (db is null) return;
        var w = await NewWorldAsync(db, "payslip");
        var svc = new PayrollService(db);
        async Task<string?> Block() => (await svc.GetSlipsAsync(w.T, 2026, 11, w.Emp)).Single().PayBlock;
        Task Pay(string slip) => svc.MarkPaidAsync(w.T, w.Owner, slip, Day);

        var id = await ConfirmedSlipAsync(db, w);
        var approval = await ApprovalIdAsync(db, w, "payslip", id);
        Assert.Equal(PayrollPayBlock.Pending, await Block());
        await Assert.ThrowsAsync<InvalidOperationException>(() => Pay(id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.SaveSlipAsync(w.T, w.Owner, SlipRequest(w, 1m, id)));

        await ProcessAsync(db, w, approval, w.Boss, "rejected", "금액 확인");
        Assert.Equal(PayrollPayBlock.Rejected, await Block());
        await Assert.ThrowsAsync<InvalidOperationException>(() => Pay(id));
        Assert.Equal(0, await EntriesAsync(db, w, "payroll"));

        await svc.SaveSlipAsync(w.T, w.Owner, SlipRequest(w, 3_000_000m, id));
        await svc.ConfirmSlipAsync(w.T, w.Owner, id);
        Assert.Equal("pending", await ApprovalStatusAsync(db, approval));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Pay(id));

        await ProcessAsync(db, w, approval, w.Boss, "approved");
        await ProcessAsync(db, w, approval, w.Owner, "approved");
        Assert.Null(await Block());
        await Pay(id);
        Assert.Equal(1, await EntriesAsync(db, w, "payroll"));

        await svc.CancelSlipAsync(w.T, w.Owner, id);
        Assert.Equal("cancelled", await ApprovalStatusAsync(db, approval));
    }

    [Fact(DisplayName = "결함 64 지급 전에 취소한 급여를 되살려 다시 확정하면 옛 승인으로 지급되지 않음(업데이트 전에 승인이 남은 자료 포함)")]
    public async Task Payroll_OldApproval_DoesNotPayNewAmount()
    {
        await using var db = await OpenAsync(nameof(Payroll_OldApproval_DoesNotPayNewAmount));
        if (db is null) return;
        var w = await NewWorldAsync(db, "payslip");
        var svc = new PayrollService(db);
        var id = await ConfirmedSlipAsync(db, w);
        var approval = await ApprovalIdAsync(db, w, "payslip", id);
        await ProcessAsync(db, w, approval, w.Boss, "approved");
        await ProcessAsync(db, w, approval, w.Owner, "approved");
        // 옛 판의 취소: 명세만 취소되고 결재는 「승인」으로 남아 있다.
        await db.ExecuteAsync("UPDATE payroll_slips SET status = 'cancelled' WHERE slip_id = @Id", new { Id = id });

        Assert.Equal(id, await svc.SaveSlipAsync(w.T, w.Owner, SlipRequest(w, 5_000_000m)));
        await svc.ConfirmSlipAsync(w.T, w.Owner, id);
        Assert.Equal("pending", await ApprovalStatusAsync(db, approval));
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.MarkPaidAsync(w.T, w.Owner, id, Day));

        // 옛 판에서 이미 다시 확정까지 해 둔 자료: 승인이 확정보다 먼저다.
        await db.ExecuteAsync("UPDATE approval_documents SET status = 'approved', completed_at = '2000-01-01' WHERE approval_id = @Id", new { Id = approval });
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.MarkPaidAsync(w.T, w.Owner, id, Day));
        Assert.Equal(PayrollPayBlock.Missing, (await svc.GetSlipsAsync(w.T, 2026, 11, w.Emp)).Single().PayBlock);
    }

    [Fact(DisplayName = "결함 64 결재를 켰지만 결재선이 없는 회사 — 지급이 안 막힘")]
    public async Task Payroll_ApprovalOnWithoutLines_Pays()
    {
        await using var db = await OpenAsync(nameof(Payroll_ApprovalOnWithoutLines_Pays));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        await db.ExecuteAsync("INSERT INTO approval_settings (setting_id, tenant_id, doc_type, is_enabled) VALUES (UUID(), @T, 'payslip', 1)", new { w.T });
        var id = await PaidSlipAsync(db, w);
        Assert.Equal("paid", (await new PayrollService(db).GetSlipAsync(w.T, id))!.Status);
    }

    [Fact(DisplayName = "결함 64 두 사람이 같이 지급하고 취소함 — 분개는 한 벌씩이고 멈추지 않음")]
    public async Task Payroll_TwoAtOnce()
    {
        await using var db = await OpenAsync(nameof(Payroll_TwoAtOnce));
        if (db is null) return;
        await using var other = (await OpenAsync(nameof(Payroll_TwoAtOnce)))!;
        var w = await NewWorldAsync(db);
        var id = await ConfirmedSlipAsync(db, w);

        async Task<int> Both(Func<PayrollService, Task> act)
        {
            var tasks = new[] { db, other }.Select(c => Task.Run(() => Record.ExceptionAsync(() => act(new PayrollService(c))))).ToArray();
            var results = await Task.WhenAll(tasks);
            Assert.All(results.Where(r => r is not null), r => Assert.IsType<InvalidOperationException>(r));
            return results.Count(r => r is null);
        }

        Assert.Equal(1, await Both(s => s.MarkPaidAsync(w.T, w.Owner, id, Day)));
        Assert.Equal(1, await EntriesAsync(db, w, "payroll"));
        Assert.Equal(1, await Both(s => s.CancelSlipAsync(w.T, w.Owner, id)));
        Assert.Equal(1, await EntriesAsync(db, w, "payroll_cancel"));
    }

    [Fact(DisplayName = "결함 68 300만으로 취소한 명세를 310만으로 되살리면 줄 · 머리가 같고, 결재 없이 다시 지급해도 그 금액이 장부에 적힘")]
    public async Task RevivedSlip_LinesMatchHead()
    {
        await using var db = await OpenAsync(nameof(RevivedSlip_LinesMatchHead));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        var svc = new PayrollService(db);
        var id = await ConfirmedSlipAsync(db, w, 3_000_000m);
        await svc.CancelSlipAsync(w.T, w.Owner, id);

        Assert.Equal(id, await PaidSlipAsync(db, w));
        var slip = (await svc.GetSlipAsync(w.T, id))!;
        Assert.Equal((3_100_000m, 280_000m, 2_820_000m), (slip.TotalPayment, slip.TotalDeduct, slip.NetPayment));
        Assert.Equal(new[] { 280_000m, 3_100_000m }, slip.Lines.Select(l => l.Amount).Order());
        Assert.Equal(3_100_000m, await BalanceAsync(db, w, "80100"));
    }

    [Fact(DisplayName = "DB-154 자료가 있는 옛 모양 회사 — 두 번 돌려도 자료가 그대로고 새 유일 조건만 남음")]
    public async Task Migration154_OnOldShapeWithData_Twice()
    {
        await using var db = await OpenAsync(nameof(Migration154_OnOldShapeWithData_Twice));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        // 앞 시험이 남긴 자료는 옛 유일 조건에 걸리므로 비우고 옛 모양으로 돌린다. 끝나면 출하 모양과 같다.
        await db.ExecuteAsync("""
            DELETE FROM payroll_slip_lines;
            DELETE FROM payroll_slips;
            ALTER TABLE payroll_slips DROP INDEX uk_payroll_emp_month_live;
            ALTER TABLE payroll_slips DROP COLUMN void_key;
            ALTER TABLE payroll_slips ADD UNIQUE KEY uk_payroll_emp_month (tenant_id, employee_id, pay_year, pay_month);
            """);
        foreach (var (employee, status) in new[] { (w.Emp, "paid"), (w.Boss, "cancelled"), (w.Owner, "draft") })
            await InsertLiveSlipAsync(db, w, status, employee);
        const string snapshot = "SELECT CONCAT_WS('|', slip_id, employee_id, status, total_payment, updated_at) FROM payroll_slips ORDER BY slip_id";
        var before = (await db.QueryAsync<string>(snapshot)).ToList();

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "src", "HitPan.sln"))) dir = dir.Parent;
        var sql = await File.ReadAllTextAsync(Path.Combine(dir.FullName, "src", "HitPan.API", "Migrations", "SQL", "DB-154_payroll_void_key.sql"));
        for (var pass = 0; pass < 2; pass++)
        {
            await db.ExecuteAsync(sql);
            Assert.Equal(before, (await db.QueryAsync<string>(snapshot)).ToList());
            Assert.Equal(3, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM payroll_slips WHERE void_key = ''"));
            Assert.Equal(new[] { "PRIMARY", "uk_payroll_emp_month_live" }, (await db.QueryAsync<string>("""
                SELECT DISTINCT index_name FROM information_schema.statistics
                 WHERE table_schema = DATABASE() AND table_name = 'payroll_slips' AND non_unique = 0 ORDER BY index_name
                """)).ToArray());
        }
        await Assert.ThrowsAsync<MySqlException>(() => InsertLiveSlipAsync(db, w));
    }

    // ── 도우미 ──────────────────────────────────────────────────────

    private static SavePayrollSlipRequest SlipRequest(World w, decimal pay = 3_100_000m, string? slipId = null, string? employee = null) => new()
    {
        SlipId = slipId, EmployeeId = employee ?? w.Emp, PayYear = 2026, PayMonth = 11,
        Lines =
        [
            new() { LineType = "payment", ItemName = "기본급", Amount = pay },
            new() { LineType = "deduct", ItemName = "소득세", Amount = pay >= 280_000m ? 280_000m : 0m },
        ]
    };

    private static async Task<string> ConfirmedSlipAsync(MySqlConnection db, World w, decimal pay = 3_100_000m, string? employee = null)
    {
        var svc = new PayrollService(db);
        var id = await svc.SaveSlipAsync(w.T, w.Owner, SlipRequest(w, pay, employee: employee));
        await svc.ConfirmSlipAsync(w.T, w.Owner, id);
        return id;
    }

    private static async Task<string> PaidSlipAsync(MySqlConnection db, World w, decimal pay = 3_100_000m)
    {
        var id = await ConfirmedSlipAsync(db, w, pay);
        await new PayrollService(db).MarkPaidAsync(w.T, w.Owner, id, Day);
        return id;
    }

    private static async Task<string> InsertLiveSlipAsync(MySqlConnection db, World w, string status = "draft", string? employee = null)
    {
        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO payroll_slips (slip_id, tenant_id, employee_id, pay_year, pay_month, pay_date, total_payment, total_deduct, net_payment, status)
            VALUES (@Id, @T, @E, 2026, 11, @Day, 1000, 100, 900, @Status)
            """, new { Id = id, w.T, E = employee ?? w.Emp, Day, Status = status });
        return id;
    }

    private static Task<int> EntriesAsync(MySqlConnection db, World w, string type)
        => db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM journal_entries WHERE tenant_id = @T AND source_type = @Type", new { w.T, Type = type });

    private static Task<decimal> BalanceAsync(MySqlConnection db, World w, string account)
        => db.ExecuteScalarAsync<decimal>(
            "SELECT COALESCE(SUM(debit_amount - credit_amount), 0) FROM journal_lines WHERE tenant_id = @T AND account_code = @A", new { w.T, A = account });
}
