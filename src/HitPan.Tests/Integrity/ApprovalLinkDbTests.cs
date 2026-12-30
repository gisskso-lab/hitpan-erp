using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261229 D2 — 결재 문서와 업무 문서가 함께 바뀌는지(결함 17 · 18 · 20 · 21 · 25)를 출하 DDL 로 만든 격리 DB 에서 잰다.
/// </summary>
/// <remarks>결재선은 언제나 둘이다. 1단계 = 부장, 2단계(마지막) = 대표.</remarks>
[Collection("DeviceAndKeyGate")]
public sealed partial class ApprovalLinkDbTests : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private readonly LegacyBalanceMatchDbFixture _fx;
    private static readonly DateTime Day = new(2026, 11, 10);
    public ApprovalLinkDbTests(LegacyBalanceMatchDbFixture fx) => _fx = fx;

    // ── 결함 17 결재 → 업무 문서 · 장부 ─────────────────────────────

    [Fact(DisplayName = "결함 17 직원 경비 — 결재관리에서 끝까지 승인하면 회계장부에 한 묶음, 중간 단계에서는 0")]
    public async Task EmployeeExpense_FinalApproval_PostsOnce()
    {
        await using var db = await OpenAsync(nameof(EmployeeExpense_FinalApproval_PostsOnce));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var (id, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);

        await ProcessAsync(db, w, approvalId, w.Boss, "approved");
        Assert.Equal("pending", await ExpenseStatusAsync(db, w, id));
        Assert.Equal(0, await JournalCountAsync(db, w, id));

        await ProcessAsync(db, w, approvalId, w.Owner, "approved");
        Assert.Equal("approved", await ExpenseStatusAsync(db, w, id));
        Assert.Equal(1, await JournalCountAsync(db, w, id));
        var (debit, credit) = await db.QueryFirstAsync<(decimal, decimal)>("""
            SELECT SUM(l.debit_amount), SUM(l.credit_amount) FROM journal_lines l
              JOIN journal_entries e ON e.entry_id = l.entry_id WHERE e.tenant_id = @T AND e.source_id = @Id
            """, new { w.T, Id = id });
        Assert.Equal(11_000m, debit);
        Assert.Equal(11_000m, credit);
    }

    [Fact(DisplayName = "결함 17 회계 화면 승인 — 결재 문서도 함께 승인되고 장부에 한 묶음, 다시 누르면 이미 처리됐다고 알린다")]
    public async Task FinanceScreenApproval_ClosesApproval()
    {
        await using var db = await OpenAsync(nameof(FinanceScreenApproval_ClosesApproval));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var (id, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);

        await Finance(db).ApproveExpenseAsync(id, w.T, "approved", default, w.Owner, "대표");
        Assert.Equal("approved", await ApprovalStatusAsync(db, approvalId));
        Assert.Equal(1, await JournalCountAsync(db, w, id));
        Assert.Equal(w.Owner, await db.ExecuteScalarAsync<string>(
            "SELECT approved_by FROM hr_expense_requests WHERE request_id = @Id", new { Id = id }));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Finance(db).ApproveExpenseAsync(id, w.T, "approved"));
        Assert.Equal(1, await JournalCountAsync(db, w, id));
    }

    [Fact(DisplayName = "결함 17 두 길에서 동시에 승인 — 하나만 되고 장부에 한 묶음")]
    public async Task EmployeeExpense_TwoPathsAtOnce_PostsOnce()
    {
        await using var db = await OpenAsync(nameof(EmployeeExpense_TwoPathsAtOnce_PostsOnce));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        await using var other = await OpenAsync(nameof(EmployeeExpense_TwoPathsAtOnce_PostsOnce));
        for (var i = 0; i < 5; i++)
        {
            var (id, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);
            await ProcessAsync(db, w, approvalId, w.Boss, "approved");

            var results = await Task.WhenAll(
                Task.Run(() => Record.ExceptionAsync(() => ProcessAsync(db, w, approvalId, w.Owner, "approved"))),
                Task.Run(() => Record.ExceptionAsync(() => Finance(other!).ApproveExpenseAsync(id, w.T, "approved", default, w.Owner, "대표"))));

            Assert.Single(results, r => r is null);
            Assert.IsType<InvalidOperationException>(results.Single(r => r is not null));
            Assert.Equal("approved", await ApprovalStatusAsync(db, approvalId));
            Assert.Equal(1, await JournalCountAsync(db, w, id));
        }
    }

    [Fact(DisplayName = "결함 17 마감한 달의 경비 — 승인은 막히고 아무것도 안 바뀌며, 반려는 된다")]
    public async Task ClosedMonthExpense_ApproveBlocked_RejectAllowed()
    {
        await using var db = await OpenAsync(nameof(ClosedMonthExpense_ApproveBlocked_RejectAllowed));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var (id, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);
        await ProcessAsync(db, w, approvalId, w.Boss, "approved");
        await db.ExecuteAsync(
            "INSERT INTO monthly_closing (closing_id, tenant_id, `year_month`, status) VALUES (UUID(), @T, '202611', 'closed')", new { w.T });

        await Assert.ThrowsAsync<InvalidOperationException>(() => ProcessAsync(db, w, approvalId, w.Owner, "approved"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Finance(db).ApproveExpenseAsync(id, w.T, "approved", default, w.Owner, "대표"));
        Assert.Equal("pending", await ApprovalStatusAsync(db, approvalId));
        Assert.Equal("pending", await ExpenseStatusAsync(db, w, id));
        Assert.Equal(1, await HistoryCountAsync(db, approvalId));   // 부장 승인 한 줄뿐
        Assert.Equal(0, await JournalCountAsync(db, w, id));

        await ProcessAsync(db, w, approvalId, w.Owner, "rejected", "영수증 없음");
        Assert.Equal("rejected", await ExpenseStatusAsync(db, w, id));
        Assert.Equal(0, await JournalCountAsync(db, w, id));
    }

    [Fact(DisplayName = "결함 17 사직서 — 결재가 끝나면 승인 · 반려로 바뀌고, 승인만으로 퇴사하지는 않는다")]
    public async Task Resignation_FollowsApproval()
    {
        await using var db = await OpenAsync(nameof(Resignation_FollowsApproval));
        if (db is null) return;
        var w = await NewWorldAsync(db, "resignation");

        var (approved, approval1) = await SubmitResignationAsync(db, w);
        await ProcessAsync(db, w, approval1, w.Boss, "approved");
        Assert.Equal("pending", await ResignationStatusAsync(db, approved));
        await ProcessAsync(db, w, approval1, w.Owner, "approved");
        Assert.Equal("approved", await ResignationStatusAsync(db, approved));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT is_active FROM employees WHERE employee_id = @E", new { E = w.Emp }));

        var (rejected, approval2) = await SubmitResignationAsync(db, w);
        await ProcessAsync(db, w, approval2, w.Boss, "rejected", "면담 뒤 다시");
        Assert.Equal("rejected", await ResignationStatusAsync(db, rejected));
        Assert.Equal("면담 뒤 다시", await db.ExecuteScalarAsync<string>(
            "SELECT reject_reason FROM resignation_letters WHERE resignation_id = @Id", new { Id = rejected }));
    }

    [Fact(DisplayName = "결함 17 옛 사직서 — 결재는 끝났는데 「결재중」인 자료는 읽을 때 결재 결과로 보이고, 표는 안 바뀐다")]
    public async Task OldResignation_ShowsApprovalResult()
    {
        await using var db = await OpenAsync(nameof(OldResignation_ShowsApprovalResult));
        if (db is null) return;
        var w = await NewWorldAsync(db, "resignation");
        var (id, approvalId) = await SubmitResignationAsync(db, w);
        await db.ExecuteAsync("UPDATE approval_documents SET status = 'approved' WHERE approval_id = @Id", new { Id = approvalId });

        var doc = await Resignation(db).GetAsync(id, w.T);
        Assert.Equal("approved", doc!.Status);
        Assert.Equal("승인", doc.StatusLabel);
        Assert.Equal("pending", await ResignationStatusAsync(db, id));
    }

    [Fact(DisplayName = "결함 17 승인됐는데 장부에 없는 옛 경비 — 정합성 화면에 보이고, 누르면 한 번만 적힌다")]
    public async Task UnpostedExpense_ShownAndPostedOnce()
    {
        await using var db = await OpenAsync(nameof(UnpostedExpense_ShownAndPostedOnce));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var id = await InsertExpenseRequestAsync(db, w, 11_000m, "approved");
        var waiting = await InsertExpenseRequestAsync(db, w, 5_000m, "pending");
        var migrated = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO expenses (expense_id, tenant_id, expense_date, employee_id, category, description, amount, approval_status, source_type, source_id)
            VALUES (@Id, @T, @Day, @E, '식대', '이관', 7000, 'approved', 'migration', @Id)
            """, new { Id = migrated, w.T, Day, E = w.Emp });

        var gap = Assert.Single((await Finance(db).GetApprovalGapsAsync(w.T)).Expenses);
        Assert.Equal(id, gap.ExpenseId);
        Assert.Equal(11_000m, gap.Amount);
        Assert.Equal("직원", gap.EmployeeName);
        Assert.Equal("WARN", (await Finance(db).CheckIntegrityAsync(w.T)).Items.Single(i => i.CheckName == "승인된 경비의 회계장부 기록").Status);

        await Finance(db).PostApprovedExpenseAsync(id, w.T, w.Owner);
        Assert.Equal(1, await JournalCountAsync(db, w, id));
        Assert.Empty((await Finance(db).GetApprovalGapsAsync(w.T)).Expenses);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Finance(db).PostApprovedExpenseAsync(id, w.T, w.Owner));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Finance(db).PostApprovedExpenseAsync(waiting, w.T, w.Owner));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Finance(db).PostApprovedExpenseAsync(migrated, w.T, w.Owner));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM journal_entries WHERE tenant_id = @T", new { w.T }));

        // 결함 50 — 이미 승인된 음수 경비는 반려할 수 없으므로 「반려하고 …」가 아닌 글이 나온다.
        var minus = await InsertExpenseRequestAsync(db, w, -5_000m, "approved");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Finance(db).PostApprovedExpenseAsync(minus, w.T, w.Owner));
        Assert.Contains("장부에 반영할 수 없습니다", ex.Message);
        Assert.DoesNotContain("반려하고", ex.Message);
        Assert.Equal(0, await JournalCountAsync(db, w, minus));
    }

    // ── 도우미 ──────────────────────────────────────────────────────

    /// <summary>회사 하나와 사람 넷. <c>Boss</c> = 1단계 결재자, <c>Owner</c> = 대표(마지막 결재자), <c>Other</c> = 결재와 상관없는 직원.</summary>
    private sealed record World(string T, string Emp, string Boss, string Owner, string Other);

    private async Task<MySqlConnection?> OpenAsync(string gate)
    {
        if (!_fx.Available) { DbGateEnvironment.SkipOrFail(gate); return null; }
        var db = new MySqlConnection(_fx.DbConnString());
        await db.OpenAsync();
        return db;
    }

    private static async Task<World> NewWorldAsync(MySqlConnection db, params string[] docTypes)
    {
        var t = Guid.NewGuid().ToString();
        foreach (var code in AutoJournalHelper.AutoPostedAccountCodes)
            await db.ExecuteAsync(
                "INSERT INTO accounts (account_code, tenant_id, account_name, account_type) VALUES (@C, @T, @C, 'asset')", new { C = code, T = t });

        var w = new World(t,
            await InsertEmployeeAsync(db, t, "직원", account: false),
            await InsertEmployeeAsync(db, t, "부장", account: true),
            await InsertEmployeeAsync(db, t, "대표", account: true, owner: true),
            await InsertEmployeeAsync(db, t, "다른직원", account: true));

        foreach (var docType in docTypes)
        {
            await db.ExecuteAsync(
                "INSERT INTO approval_settings (setting_id, tenant_id, doc_type, is_enabled) VALUES (UUID(), @T, @D, 1)", new { T = t, D = docType });
            await db.ExecuteAsync("""
                INSERT INTO approval_doc_lines (line_id, tenant_id, doc_type, seq_no, approver_id, approver_name, role_label)
                VALUES (UUID(), @T, @D, 1, @Boss, '부장', '부장'), (UUID(), @T, @D, 2, @Owner, '대표', '대표이사')
                """, new { T = t, D = docType, w.Boss, w.Owner });
        }
        return w;
    }

    private static async Task<string> InsertEmployeeAsync(MySqlConnection db, string t, string name, bool account, bool owner = false)
    {
        var id = Guid.NewGuid().ToString();
        if (account)
            await db.ExecuteAsync("""
                INSERT INTO users (user_id, tenant_id, email, password_hash, user_name, role, is_parent, is_active, created_at, updated_at)
                VALUES (@Id, @T, @Id, 'x', @Name, 'tenant_user', @Owner, 1, NOW(6), NOW(6))
                """, new { Id = id, T = t, Name = name, Owner = owner });
        await db.ExecuteAsync("""
            INSERT INTO employees (employee_id, tenant_id, user_id, emp_no, emp_name, emp_type, join_date, is_active, created_at, updated_at, annual_leave_total)
            VALUES (@Id, @T, @User, @No, @Name, 'regular', '2024-01-01', 1, NOW(6), NOW(6), 15)
            """, new { Id = id, T = t, User = account ? id : null, No = id[..12], Name = name });
        return id;
    }

    private static async Task<string> InsertExpenseRequestAsync(MySqlConnection db, World w, decimal amount, string status = "pending")
    {
        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO hr_expense_requests (request_id, tenant_id, employee_id, request_date, category, description, amount, status)
            VALUES (@Id, @T, @E, @Day, '식대', '점심', @Amount, @Status)
            """, new { Id = id, w.T, E = w.Emp, Day, Amount = amount, Status = status });
        return id;
    }

    private static async Task<(string Id, string ApprovalId)> SubmitExpenseAsync(MySqlConnection db, World w, decimal amount)
    {
        var id = await InsertExpenseRequestAsync(db, w, amount);
        return (id, await SubmitAsync(db, w, "expense", id, amount));
    }

    private static async Task<(string Id, string ApprovalId)> SubmitResignationAsync(MySqlConnection db, World w)
    {
        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO resignation_letters (resignation_id, tenant_id, employee_id, employee_name, desired_date, reason, handover_note, status)
            VALUES (@Id, @T, @E, '직원', '2026-12-31', '개인 사정', '거래처 목록 전달', 'draft')
            """, new { Id = id, w.T, E = w.Emp });
        Assert.Null(await Resignation(db).SubmitAsync(id, w.T, w.Emp));
        return (id, await ApprovalIdAsync(db, w, "resignation", id));
    }

    /// <summary>신청자(직원)가 결재를 올린다. 업무 화면들이 부르는 그 함수를 부른다.</summary>
    private static async Task<string> SubmitAsync(MySqlConnection db, World w, string docType, string refId, decimal amount = 0m, string title = "시험 문서")
    {
        await ApprovalTriggerHelper.TryCreateApprovalAsync(db, docType, refId, "", title, amount, w.T, w.Emp, "직원", default);
        return await ApprovalIdAsync(db, w, docType, refId);
    }

    private static async Task<string> ApprovalIdAsync(MySqlConnection db, World w, string docType, string refId)
        => (await db.QueryAsync<string>("SELECT approval_id FROM approval_documents WHERE tenant_id = @T AND doc_type = @D AND ref_id = @R",
            new { w.T, D = docType, R = refId })).Single();

    private static ApprovalService Approval(MySqlConnection db) => new(db, Mock.Of<IAuditService>());
    private static FinanceService Finance(MySqlConnection db) => new(db, Mock.Of<IAuditService>(), Mock.Of<INotificationService>());
    private static ResignationService Resignation(MySqlConnection db) => new(db, new EmployeeService(db, Mock.Of<IAuditService>()));

    private static Task<ProcessApprovalResult> ProcessAsync(MySqlConnection db, World w, string approvalId, string who, string action, string? comment = null)
        => Approval(db).ProcessAsync(approvalId, new ProcessApprovalRequest { Action = action, Comment = comment }, w.T, who,
            who == w.Owner ? "대표" : "부장");

    private static Task<string?> ApprovalStatusAsync(MySqlConnection db, string approvalId)
        => db.ExecuteScalarAsync<string?>("SELECT status FROM approval_documents WHERE approval_id = @Id", new { Id = approvalId });

    private static Task<int> HistoryCountAsync(MySqlConnection db, string approvalId)
        => db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM approval_history WHERE approval_id = @Id", new { Id = approvalId });

    private static Task<string?> ExpenseStatusAsync(MySqlConnection db, World w, string id)
        => db.ExecuteScalarAsync<string?>("SELECT status FROM hr_expense_requests WHERE tenant_id = @T AND request_id = @Id", new { w.T, Id = id });

    private static Task<string?> ResignationStatusAsync(MySqlConnection db, string id)
        => db.ExecuteScalarAsync<string?>("SELECT status FROM resignation_letters WHERE resignation_id = @Id", new { Id = id });

    private static Task<int> JournalCountAsync(MySqlConnection db, World w, string sourceId)
        => db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM journal_entries WHERE tenant_id = @T AND source_type = 'expense' AND source_id = @Id",
            new { w.T, Id = sourceId });
}
