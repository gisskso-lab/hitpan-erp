using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Services;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>내부 검증 지적과 CTO 판정 반영분(결함 17 · 18 · 20 · 21 · 25). 이름에 「지킴」이 있는 것은 고치기 전에도 되던 일을 지킨다.</summary>
public sealed partial class ApprovalLinkDbTests
{
    // ── 결함 17 이미 승인된 옛 경비 ─────────────────────────────────

    [Theory(DisplayName = "결함 17 회계 화면에서 이미 승인된 옛 경비 — 그 달이 마감이어도 결재가 닫히고 새 분개는 0")]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task AlreadyApprovedExpense_ClosedMonth_ApprovalCloses(bool financeTable, bool byOverride)
    {
        await using var db = await OpenAsync(nameof(AlreadyApprovedExpense_ClosedMonth_ApprovalCloses));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        string id, approvalId;
        if (financeTable)
        {
            id = Guid.NewGuid().ToString();
            await db.ExecuteAsync("""
                INSERT INTO expenses (expense_id, tenant_id, expense_date, employee_id, category, description, amount, approval_status)
                VALUES (@Id, @T, @Day, @E, '식대', '점심', 11000, 'pending')
                """, new { Id = id, w.T, Day, E = w.Emp });
            approvalId = await SubmitAsync(db, w, "expense", id, 11_000m);
        }
        else (id, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);

        // 예전 회계 화면이 하던 일: 경비만 승인으로 바꾸고 결재 문서는 대기로 남긴다.
        await db.ExecuteAsync(financeTable
            ? "UPDATE expenses SET approval_status = 'approved' WHERE expense_id = @Id"
            : "UPDATE hr_expense_requests SET status = 'approved' WHERE request_id = @Id", new { Id = id });
        await CloseMonthAsync(db, w);

        if (byOverride)
            await OverrideAsync(db, w, approvalId, w.Owner, "approved");
        else
        {
            await ProcessAsync(db, w, approvalId, w.Boss, "approved");
            await ProcessAsync(db, w, approvalId, w.Owner, "approved");
        }
        Assert.Equal("approved", await ApprovalStatusAsync(db, approvalId));
        Assert.Equal(2, await HistoryCountAsync(db, approvalId));
        Assert.Equal(0, await JournalCountAsync(db, w, id));
    }

    // ── 결함 20 권한 확인 ───────────────────────────────────────────

    [Fact(DisplayName = "결함 20 권한 확인 — 한 줄 결재선의 급여명세서와 사직서")]
    public async Task OneLine_ViewerCheck()
    {
        await using var db = await OpenAsync(nameof(OneLine_ViewerCheck));
        if (db is null) return;
        var w = await NewWorldAsync(db, "payslip", "resignation");
        await OwnerOnlyLineAsync(db, w);
        await GrantOverrideAsync(db, w, w.Other);
        var payslip = await SubmitPayslipAsync(db, w);
        var (_, letter) = await SubmitResignationAsync(db, w);

        Assert.Null(await Approval(db).GetDetailForViewerAsync(payslip, w.T, w.Other));
        Assert.Null(await Approval(db).GetDetailForViewerAsync(letter, w.T, w.Other));
        Assert.Equal(letter, Assert.Single(await Approval(db).GetDocumentsAsync(w.T, w.Other, "pending", null)).ApprovalId);
        Assert.Empty(await Approval(db).GetDocumentsAsync(w.T, w.Other, "pending", "payslip"));

        Assert.NotNull(await Approval(db).GetDetailForViewerAsync(payslip, w.T, w.Owner));
        Assert.Equal(2, (await Approval(db).GetDocumentsAsync(w.T, w.Owner, "pending", null)).Count);
    }

    [Fact(DisplayName = "결함 20 권한 확인 — 두 줄 결재선의 급여명세서. 「급여」 조회가 없으면 목록 · 상세 · 처리가 닫히고, 주면 열린다")]
    public async Task TwoLinePayslip_NeedsPayrollView()
    {
        await using var db = await OpenAsync(nameof(TwoLinePayslip_NeedsPayrollView));
        if (db is null) return;
        var w = await NewWorldAsync(db, "payslip", "expense");
        await GrantOverrideAsync(db, w, w.Other);
        var payslip = await SubmitPayslipAsync(db, w);
        var (_, expense) = await SubmitExpenseAsync(db, w, 11_000m);

        Assert.Equal(expense, Assert.Single(await Approval(db).GetDocumentsAsync(w.T, w.Other, "pending", null)).ApprovalId);
        Assert.Null(await Approval(db).GetDetailForViewerAsync(payslip, w.T, w.Other));
        foreach (var action in new[] { "approved", "rejected" })
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => OverrideAsync(db, w, payslip, w.Other, action, "x"));
            Assert.Equal("급여명세서는 「급여」 조회 권한이 있어야 대신 결재할 수 있습니다. 대표님께 요청해 주세요.", ex.Message);
        }
        Assert.Equal(0, await HistoryCountAsync(db, payslip));
        Assert.NotNull(await Approval(db).GetDetailForViewerAsync(expense, w.T, w.Other));   // 다른 종류는 그대로 본다

        await GrantPayrollViewAsync(db, w, w.Other);
        Assert.True((await Approval(db).GetDocumentsAsync(w.T, w.Other, "pending", "payslip")).Single().CanOverride);
        Assert.NotNull(await Approval(db).GetDetailForViewerAsync(payslip, w.T, w.Other));
        Assert.False((await OverrideAsync(db, w, payslip, w.Other, "approved")).IsFinalApproved);
        Assert.Equal(("pending", 2), await db.QueryFirstAsync<(string, int)>(
            "SELECT status, current_seq FROM approval_documents WHERE approval_id = @Id", new { Id = payslip }));
    }

    [Fact(DisplayName = "결함 20 지킴 — 급여 결재선에 앉은 결재자는 「급여」 권한이 없어도 목록 · 상세 · 승인이 되고, 대표는 끝까지 된다")]
    public async Task Payslip_ApproverAndOwner_Unchanged()
    {
        await using var db = await OpenAsync(nameof(Payslip_ApproverAndOwner_Unchanged));
        if (db is null) return;
        var w = await NewWorldAsync(db, "payslip");
        await GrantOverrideAsync(db, w, w.Boss);   // 직권 권한이 있어도 자기 차례인 급여는 빠지지 않는다
        var payslip = await SubmitPayslipAsync(db, w);

        Assert.True(Assert.Single(await Approval(db).GetDocumentsAsync(w.T, w.Boss, "pending", null)).IsMyTurn);
        Assert.NotNull(await Approval(db).GetDetailForViewerAsync(payslip, w.T, w.Boss));
        Assert.True(Assert.Single(await Approval(db).GetDocumentsAsync(w.T, w.Owner, "pending", null)).CanOverride);
        await ProcessAsync(db, w, payslip, w.Boss, "approved");
        Assert.True((await ProcessAsync(db, w, payslip, w.Owner, "approved")).IsFinalApproved);
    }

    // ── 결함 18 손으로 만드는 결재 ──────────────────────────────────

    [Fact(DisplayName = "결함 18 손으로 만드는 결재 — 업무 문서와 이어지는 종류는 거절되고 아무것도 안 남으며, 업무 화면이 올리는 길과 이어지지 않는 종류는 됨")]
    public async Task CreateByHand_LinkedTypes_LeaveNothing()
    {
        await using var db = await OpenAsync(nameof(CreateByHand_LinkedTypes_LeaveNothing));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense", "payslip", "labor_contract");
        var id = await InsertExpenseRequestAsync(db, w, 11_000m);
        Task<string> ByHandAsync(string docType, string refId) => Approval(db).CreateApprovalAsync(
            new CreateApprovalRequest { DocType = docType, RefId = refId, Title = "손으로" }, w.T, w.Other, "다른직원");

        foreach (var docType in new[] { "expense", "payslip", "PAYSLIP" })
            await Assert.ThrowsAsync<InvalidOperationException>(() => ByHandAsync(docType, id));
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM approval_documents WHERE tenant_id = @T", new { w.T }));

        Assert.Equal("pending", await ApprovalStatusAsync(db, await SubmitAsync(db, w, "expense", id, 11_000m)));
        Assert.Equal("pending", await ApprovalStatusAsync(db, await ByHandAsync("labor_contract", Guid.NewGuid().ToString())));
    }

    // ── 결함 18 낡은 화면 ───────────────────────────────────────────

    [Fact(DisplayName = "결함 18 열어 둔 화면으로 승인 — 그 사이 반려되고 고쳐 다시 올라왔으면 거절, 새 목록으로는 됨")]
    public async Task StaleScreen_AfterResubmit_Refused()
    {
        await using var db = await OpenAsync(nameof(StaleScreen_AfterResubmit_Refused));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var (id, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);
        await db.ExecuteAsync("UPDATE approval_documents SET requested_at = requested_at - INTERVAL 5 MINUTE WHERE approval_id = @Id", new { Id = approvalId });
        async Task<ProcessApprovalRequest> ScreenAsync()
        {
            // 목록이 화면까지 갔다가 돌아오는 길을 그대로 지난다.
            var shown = System.Text.Json.JsonSerializer.Deserialize<ApprovalDocumentDto>(System.Text.Json.JsonSerializer.Serialize(
                (await Approval(db).GetDocumentsAsync(w.T, w.Boss, "pending", null)).Single(d => d.ApprovalId == approvalId)))!;
            return new() { Action = "approved", ExpectedSeq = shown.CurrentSeq, ExpectedRequestedAt = shown.RequestedAt };
        }
        var stale = await ScreenAsync();

        await ProcessAsync(db, w, approvalId, w.Boss, "rejected", "금액 다시");
        await db.ExecuteAsync("UPDATE hr_expense_requests SET status = 'pending', amount = 99000 WHERE request_id = @Id", new { Id = id });
        await SubmitAsync(db, w, "expense", id, 99_000m);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Approval(db).ProcessAsync(approvalId, stale, w.T, w.Boss, "부장"));
        Assert.StartsWith("그 사이 다시 올라온 문서입니다.", ex.Message);
        Assert.Equal(1, await HistoryCountAsync(db, approvalId));

        await Approval(db).ProcessAsync(approvalId, await ScreenAsync(), w.T, w.Boss, "부장");
        Assert.Equal(2, await HistoryCountAsync(db, approvalId));
        await ProcessAsync(db, w, approvalId, w.Owner, "approved");   // 값을 안 보내는 옛 화면은 지금처럼 처리된다
        Assert.Equal("approved", await ApprovalStatusAsync(db, approvalId));
    }

    // ── 결함 25 긴 사직 사유 ────────────────────────────────────────

    [Theory(DisplayName = "결함 25 사유가 80자를 넘는 사직서도 수리가 끝나고, 사원 표에는 80자까지, 사직서에는 전문이 남는다")]
    [InlineData(81, "")]
    [InlineData(79, "\U0001F600 뒤에 더 있는 글")]
    [InlineData(78, "\U0001F468\u200D\U0001F469\u200D\U0001F467 뒤에 더 있는 글")]
    [InlineData(500, "")]
    public async Task Accept_LongReason_Completes(int hangul, string tail)
    {
        await using var db = await OpenAsync(nameof(Accept_LongReason_Completes));
        if (db is null) return;
        var w = await NewWorldAsync(db, "resignation");
        var (id, approvalId) = await SubmitResignationAsync(db, w);
        var reason = new string('가', hangul) + tail;
        await db.ExecuteAsync("UPDATE resignation_letters SET reason = @Reason WHERE resignation_id = @Id", new { Reason = reason, Id = id });
        await OverrideAsync(db, w, approvalId, w.Owner, "approved");

        await Resignation(db).AcceptAsync(id, Leaving, w.T, w.Boss);
        Assert.Equal("completed", await ResignationStatusAsync(db, id));
        var (kept, length, full) = await db.QueryFirstAsync<(string, int, string)>("""
            SELECT e.resign_reason, CHAR_LENGTH(e.resign_reason), r.reason FROM resignation_letters r
              JOIN employees e ON e.employee_id = r.employee_id WHERE r.resignation_id = @Id
            """, new { Id = id });
        Assert.InRange(length, 78, 80);
        Assert.StartsWith(kept, full, StringComparison.Ordinal);
        Assert.Equal(reason, full);
    }

    [Fact(DisplayName = "결함 20 자기가 올린 문서는 직권으로 승인도 반려도 못 하고 단추도 없음. 남의 문서와 대표의 처리는 그대로")]
    public async Task Holder_OwnDocument_Refused()
    {
        await using var db = await OpenAsync(nameof(Holder_OwnDocument_Refused));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        await GrantOverrideAsync(db, w, w.Other);
        var (id, mine) = await SubmitExpenseAsync(db, w with { Emp = w.Other }, 11_000m);
        var (_, others) = await SubmitExpenseAsync(db, w, 5_000m);

        foreach (var action in new[] { "approved", "rejected" })
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => OverrideAsync(db, w, mine, w.Other, action, "x"));
            Assert.Equal("본인이 올린 문서는 직권으로 처리할 수 없습니다. 결재 차례를 기다리거나 대표님께 요청해 주세요.", ex.Message);
        }
        Assert.Equal(0, await HistoryCountAsync(db, mine));
        Assert.Equal("pending", await ApprovalStatusAsync(db, mine));
        var list = await Approval(db).GetDocumentsAsync(w.T, w.Other, "pending", null);
        Assert.False(list.Single(d => d.ApprovalId == mine).CanOverride);
        Assert.True(list.Single(d => d.ApprovalId == others).CanOverride);

        await OverrideAsync(db, w, others, w.Other, "approved");
        Assert.Equal(1, await HistoryCountAsync(db, others));
        Assert.True((await OverrideAsync(db, w, mine, w.Owner, "approved")).IsFinalApproved);   // 막힌 문서는 대표가 끝낸다
        Assert.Equal("approved", await ExpenseStatusAsync(db, w, id));
    }

    [Fact(DisplayName = "결함 20 지킴 — 자기 차례면 자기가 올린 문서도 보통 승인이 되고, 대표는 본인 문서를 직권으로 끝낸다")]
    public async Task OwnTurn_And_OwnerOwnDocument_Pass()
    {
        await using var db = await OpenAsync(nameof(OwnTurn_And_OwnerOwnDocument_Pass));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        await GrantOverrideAsync(db, w, w.Boss);
        var (_, bossDoc) = await SubmitExpenseAsync(db, w with { Emp = w.Boss }, 11_000m);
        await ProcessAsync(db, w, bossDoc, w.Boss, "approved");
        Assert.Equal(1, await HistoryCountAsync(db, bossDoc));

        var (_, ownerDoc) = await SubmitExpenseAsync(db, w with { Emp = w.Owner }, 5_000m);
        Assert.True((await OverrideAsync(db, w, ownerDoc, w.Owner, "approved")).IsFinalApproved);
        Assert.Equal("approved", await ApprovalStatusAsync(db, ownerDoc));
    }

    // ── 지킴: 두 길에서 동시에 · 차례로 ─────────────────────────────

    [Fact(DisplayName = "결함 21 지킴 — 사직서 철회와 마지막 승인이 동시에. 하나만 되고 사직서와 결재의 결과가 같다")]
    public async Task ResignationWithdraw_And_FinalApproval_AtOnce()
    {
        await using var db = await OpenAsync(nameof(ResignationWithdraw_And_FinalApproval_AtOnce));
        if (db is null) return;
        await using var other = await OpenAsync(nameof(ResignationWithdraw_And_FinalApproval_AtOnce));
        var w = await NewWorldAsync(db, "resignation");
        for (var i = 0; i < 5; i++)
        {
            var (id, approvalId) = await SubmitResignationAsync(db, w);
            await ProcessAsync(db, w, approvalId, w.Boss, "approved");
            var results = await Task.WhenAll(
                Task.Run(() => Record.ExceptionAsync(() => Resignation(db).WithdrawAsync(id, w.T, w.Emp))),
                Task.Run(() => Record.ExceptionAsync(() => ProcessAsync(other!, w, approvalId, w.Owner, "approved"))));

            Assert.IsType<InvalidOperationException>(Assert.Single(results, r => r is not null));
            var withdrawn = results[0] is null;
            Assert.Equal(withdrawn ? "withdrawn" : "approved", await ResignationStatusAsync(db, id));
            Assert.Equal(withdrawn ? "cancelled" : "approved", await ApprovalStatusAsync(db, approvalId));
            Assert.Equal(withdrawn ? 1 : 2, await HistoryCountAsync(db, approvalId));
        }
    }

    [Fact(DisplayName = "결함 21 지킴 — 휴직을 휴직 화면과 결재관리에서 동시에 승인. 하나만 되고 이력도 한 줄만 는다")]
    public async Task Absence_TwoPathsAtOnce()
    {
        await using var db = await OpenAsync(nameof(Absence_TwoPathsAtOnce));
        if (db is null) return;
        await using var other = await OpenAsync(nameof(Absence_TwoPathsAtOnce));
        var w = await NewWorldAsync(db, "absence");
        for (var i = 0; i < 5; i++)
        {
            var id = await InsertAbsenceAsync(db, w);
            var approvalId = await SubmitAsync(db, w, "absence", id);
            await ProcessAsync(db, w, approvalId, w.Boss, "approved");
            var results = await Task.WhenAll(
                Task.Run(() => Record.ExceptionAsync(() => new AbsenceService(db).ApproveAsync(w.T, w.Owner, id))),
                Task.Run(() => Record.ExceptionAsync(() => ProcessAsync(other!, w, approvalId, w.Owner, "approved"))));

            Assert.IsType<InvalidOperationException>(Assert.Single(results, r => r is not null));
            Assert.Contains(await db.ExecuteScalarAsync<string>("SELECT status FROM employee_leave_of_absence WHERE absence_id = @Id", new { Id = id }),
                new[] { "approved", "active" });
            Assert.Equal("approved", await ApprovalStatusAsync(db, approvalId));
            Assert.Equal(2, await HistoryCountAsync(db, approvalId));
        }
    }

    [Fact(DisplayName = "결함 21 지킴 — 회계 화면에서 승인한 뒤 결재관리에서 반려하면 막히고, 경비 · 결재 · 장부가 그대로")]
    public async Task FinanceApproved_ThenRejectInApproval_Refused()
    {
        await using var db = await OpenAsync(nameof(FinanceApproved_ThenRejectInApproval_Refused));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var (id, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);
        await Finance(db).ApproveExpenseAsync(id, w.T, "approved", default, w.Owner, "대표");

        await Assert.ThrowsAsync<InvalidOperationException>(() => ProcessAsync(db, w, approvalId, w.Boss, "rejected", "늦음"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => OverrideAsync(db, w, approvalId, w.Owner, "rejected", "늦음"));
        Assert.Equal("approved", await ApprovalStatusAsync(db, approvalId));
        Assert.Equal("approved", await ExpenseStatusAsync(db, w, id));
        Assert.Equal(1, await JournalCountAsync(db, w, id));
        Assert.Equal(1, await HistoryCountAsync(db, approvalId));
    }

    // ── 도우미 ──────────────────────────────────────────────────────

    /// <summary>결재선을 대표 한 줄로 바꾼다.</summary>
    private static async Task OwnerOnlyLineAsync(MySqlConnection db, World w)
    {
        await db.ExecuteAsync("DELETE FROM approval_doc_lines WHERE tenant_id = @T AND seq_no = 1", new { w.T });
        await db.ExecuteAsync("UPDATE approval_doc_lines SET seq_no = 1 WHERE tenant_id = @T", new { w.T });
    }

    private static async Task<string> SubmitPayslipAsync(MySqlConnection db, World w)
    {
        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO payroll_slips (slip_id, tenant_id, employee_id, pay_year, pay_month, total_payment, total_deduct, net_payment, status)
            VALUES (@Id, @T, @E, 2026, 11, 3000000, 300000, 2700000, 'confirmed')
            """, new { Id = id, w.T, E = w.Emp });
        return await SubmitAsync(db, w, "payslip", id, 2_700_000m);
    }

    private static Task GrantPayrollViewAsync(MySqlConnection db, World w, string employeeId)
        => db.ExecuteAsync("""
            INSERT INTO user_permissions (perm_id, tenant_id, user_id, menu_code, can_view)
            SELECT UUID(), tenant_id, user_id, 'PAYROLL', 1 FROM employees WHERE tenant_id = @T AND employee_id = @E
            """, new { w.T, E = employeeId });

    private static Task CloseMonthAsync(MySqlConnection db, World w)
        => db.ExecuteAsync("INSERT INTO monthly_closing (closing_id, tenant_id, `year_month`, status) VALUES (UUID(), @T, '202611', 'closed')", new { w.T });
}
