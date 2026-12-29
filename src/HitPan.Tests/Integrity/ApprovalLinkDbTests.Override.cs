using Dapper;
using HitPan.Application.DTOs.Approval;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>결함 20 — 대표 직권 결재와 권한 확인.</summary>
public sealed partial class ApprovalLinkDbTests
{
    private sealed record Seat(int SeqNo, string ApproverId, bool IsDelegated, string? OriginalApproverId, string? Comment);

    [Fact(DisplayName = "결함 20 대표가 1단계 차례에서 직권 승인 — 결재가 끝나고, 연차 잔여가 줄고, 이력 두 줄에 원래 결재자가 남음")]
    public async Task Owner_Override_FinishesAtOnce()
    {
        await using var db = await OpenAsync(nameof(Owner_Override_FinishesAtOnce));
        if (db is null) return;
        var w = await NewWorldAsync(db, "leave");
        var id = await InsertLeaveAsync(db, w);
        var approvalId = await SubmitAsync(db, w, "leave", id);

        var result = await OverrideAsync(db, w, approvalId, w.Owner, "approved");
        Assert.True(result.IsFinalApproved);
        Assert.Equal(("approved", 2), await db.QueryFirstAsync<(string, int)>(
            "SELECT status, current_seq FROM approval_documents WHERE approval_id = @Id", new { Id = approvalId }));
        Assert.Equal("approved", await db.ExecuteScalarAsync<string>("SELECT status FROM leave_requests WHERE request_id = @Id", new { Id = id }));
        Assert.Equal(1m, await LeaveUsedAsync(db, w));
        Assert.Equal(new[] { new Seat(1, w.Owner, true, w.Boss, "직권결재"), new Seat(2, w.Owner, false, null, null) },
            await SeatsAsync(db, approvalId));
    }

    [Theory(DisplayName = "결함 20 결재자가 자리에 없으면 이력에 까닭이 남음 — 퇴사 · 휴직 · 휴가")]
    [InlineData("UPDATE employees SET is_active = 0, is_resigned = 1 WHERE employee_id = @Boss", "퇴사")]
    [InlineData("UPDATE employees SET work_status = 'absence' WHERE employee_id = @Boss", "휴직")]
    [InlineData("""
        INSERT INTO leave_requests (request_id, tenant_id, employee_id, leave_days, start_date, end_date, status)
        VALUES (UUID(), @T, @Boss, 1, CURDATE(), CURDATE(), 'approved')
        """, "휴가")]
    public async Task Owner_Override_NotesWhyAway(string sql, string why)
    {
        await using var db = await OpenAsync(nameof(Owner_Override_NotesWhyAway));
        if (db is null) return;
        var w = await NewWorldAsync(db, "leave");
        var approvalId = await SubmitAsync(db, w, "leave", await InsertLeaveAsync(db, w));
        await db.ExecuteAsync(sql, new { w.T, w.Boss });

        await OverrideAsync(db, w, approvalId, w.Owner, "approved");
        Assert.Equal($"부장공석 — 직권결재({why})", (await SeatsAsync(db, approvalId))[0].Comment);
    }

    [Fact(DisplayName = "결함 20 대표 직권 반려 — 지금 차례 한 줄만 남고 반려, 사유는 업무 문서에 그대로")]
    public async Task Owner_Override_Reject()
    {
        await using var db = await OpenAsync(nameof(Owner_Override_Reject));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var (id, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);
        await OverrideAsync(db, w, approvalId, w.Owner, "rejected", "영수증 없음");
        Assert.Equal(new[] { new Seat(1, w.Owner, true, w.Boss, "직권결재 — 영수증 없음") }, await SeatsAsync(db, approvalId));
        Assert.Equal(("rejected", "영수증 없음"), await db.QueryFirstAsync<(string, string)>(
            "SELECT status, reject_reason FROM hr_expense_requests WHERE request_id = @Id", new { Id = id }));
    }

    [Fact(DisplayName = "결함 20 직권 결재 권한자 — 지금 자리만 넘기고, 마지막 대표 결재는 못 함")]
    public async Task PermissionHolder_OnlyCurrentSeat()
    {
        await using var db = await OpenAsync(nameof(PermissionHolder_OnlyCurrentSeat));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        await GrantOverrideAsync(db, w, w.Other);
        var (id, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);

        Assert.NotNull(await Approval(db).GetDetailForViewerAsync(approvalId, w.T, w.Other));
        var waiting = Assert.Single(await Approval(db).GetDocumentsAsync(w.T, w.Other, "pending", null));
        Assert.Equal((false, true, false, "부장"), (waiting.IsMyTurn, waiting.CanOverride, waiting.OverrideFinishes, waiting.CurrentApproverName));

        Assert.False((await OverrideAsync(db, w, approvalId, w.Other, "approved")).IsFinalApproved);
        Assert.Equal("pending", await ApprovalStatusAsync(db, approvalId));
        Assert.Equal("pending", await ExpenseStatusAsync(db, w, id));
        Assert.Equal(new[] { new Seat(1, w.Other, true, w.Boss, "직권결재") }, await SeatsAsync(db, approvalId));

        await Assert.ThrowsAsync<InvalidOperationException>(() => OverrideAsync(db, w, approvalId, w.Other, "approved"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => OverrideAsync(db, w, approvalId, w.Other, "rejected", "x"));
        Assert.False(Assert.Single(await Approval(db).GetDocumentsAsync(w.T, w.Other, "pending", null)).CanOverride);
        Assert.Equal(1, await HistoryCountAsync(db, approvalId));
    }

    [Fact(DisplayName = "결함 20 권한 확인 — 권한 없는 사람은 거절, 직권 표시 없는 보통 승인으로는 대표도 남의 차례를 못 넘김, 차례가 바뀌었으면 처리 안 함")]
    public async Task Override_Denied()
    {
        await using var db = await OpenAsync(nameof(Override_Denied));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var (_, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);
        await db.ExecuteAsync("UPDATE users SET account_type = 'tenant_admin' WHERE user_id = @Id", new { Id = w.Other });

        await Assert.ThrowsAsync<InvalidOperationException>(() => OverrideAsync(db, w, approvalId, w.Other, "approved"));
        await GrantOverrideAsync(db, w, w.Other, canUpdate: false);
        await Assert.ThrowsAsync<InvalidOperationException>(() => OverrideAsync(db, w, approvalId, w.Other, "approved"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ProcessAsync(db, w, approvalId, w.Owner, "approved"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Approval(db).ProcessAsync(approvalId,
            new ProcessApprovalRequest { Action = "approved", Override = true, ExpectedSeq = 2 }, w.T, w.Owner, "대표"));
        Assert.Empty(await Approval(db).GetDocumentsAsync(w.T, w.Other, "pending", null));
        Assert.Equal("pending", await ApprovalStatusAsync(db, approvalId));
        Assert.Equal(0, await HistoryCountAsync(db, approvalId));
    }

    [Fact(DisplayName = "결함 20 목록 — 대표의 「대기」에는 남의 차례도 보이고, 옆 메뉴 숫자는 내 차례만")]
    public async Task Owner_PendingList_ShowsAll_BadgeCountsMine()
    {
        await using var db = await OpenAsync(nameof(Owner_PendingList_ShowsAll_BadgeCountsMine));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var (_, first) = await SubmitExpenseAsync(db, w, 1_000m);
        var (_, second) = await SubmitExpenseAsync(db, w, 2_000m);
        await ProcessAsync(db, w, second, w.Boss, "approved");

        var list = await Approval(db).GetDocumentsAsync(w.T, w.Owner, "pending", null);
        Assert.Equal((false, true, true), list.Where(d => d.ApprovalId == first).Select(d => (d.IsMyTurn, d.CanOverride, d.OverrideFinishes)).Single());
        Assert.Equal((true, false, false), list.Where(d => d.ApprovalId == second).Select(d => (d.IsMyTurn, d.CanOverride, d.OverrideFinishes)).Single());
        Assert.Equal(second, Assert.Single(await Approval(db).GetPendingAsync(w.T, w.Owner)).ApprovalId);
        Assert.Equal(first, Assert.Single(await Approval(db).GetDocumentsAsync(w.T, w.Boss, "pending", null)).ApprovalId);
    }

    [Fact(DisplayName = "결함 20 대표 직권과 결재자 승인이 동시에 — 자리마다 이력 한 줄뿐이고, 경비는 장부에 한 묶음 이하")]
    public async Task Owner_And_Approver_AtOnce()
    {
        await using var db = await OpenAsync(nameof(Owner_And_Approver_AtOnce));
        if (db is null) return;
        await using var other = await OpenAsync(nameof(Owner_And_Approver_AtOnce));
        var w = await NewWorldAsync(db, "expense");
        for (var i = 0; i < 5; i++)
        {
            var (id, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);
            var results = await Task.WhenAll(
                Task.Run(() => Record.ExceptionAsync(() => Approval(db).ProcessAsync(approvalId,
                    new ProcessApprovalRequest { Action = "approved", Override = true, ExpectedSeq = 1 }, w.T, w.Owner, "대표"))),
                Task.Run(() => Record.ExceptionAsync(() => Approval(other!).ProcessAsync(approvalId,
                    new ProcessApprovalRequest { Action = "approved", ExpectedSeq = 1 }, w.T, w.Boss, "부장"))));

            Assert.IsType<InvalidOperationException>(Assert.Single(results, r => r is not null));
            var ownerWon = results[0] is null;
            Assert.Equal(ownerWon ? "approved" : "pending", await ApprovalStatusAsync(db, approvalId));
            Assert.Equal(ownerWon ? 2 : 1, await HistoryCountAsync(db, approvalId));
            Assert.Equal(ownerWon ? 1 : 0, await JournalCountAsync(db, w, id));
        }
    }

    [Fact(DisplayName = "결함 20 직권으로 끝낸 경비도 회계장부에 한 묶음, 마감한 달이면 막힘")]
    public async Task Owner_Override_Expense_PostsOnce()
    {
        await using var db = await OpenAsync(nameof(Owner_Override_Expense_PostsOnce));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var (id, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);
        await OverrideAsync(db, w, approvalId, w.Owner, "approved");
        Assert.Equal(1, await JournalCountAsync(db, w, id));

        await db.ExecuteAsync(
            "INSERT INTO monthly_closing (closing_id, tenant_id, `year_month`, status) VALUES (UUID(), @T, '202611', 'closed')", new { w.T });
        var (blocked, blockedApproval) = await SubmitExpenseAsync(db, w, 5_000m);
        await Assert.ThrowsAsync<InvalidOperationException>(() => OverrideAsync(db, w, blockedApproval, w.Owner, "approved"));
        Assert.Equal("pending", await ApprovalStatusAsync(db, blockedApproval));
        Assert.Equal(0, await HistoryCountAsync(db, blockedApproval));
        Assert.Equal(0, await JournalCountAsync(db, w, blocked));
    }

    private static Task<ProcessApprovalResult> OverrideAsync(MySqlConnection db, World w, string approvalId, string who, string action, string? comment = null)
        => Approval(db).ProcessAsync(approvalId, new ProcessApprovalRequest { Action = action, Comment = comment, Override = true }, w.T, who, "누른 사람");

    private static Task GrantOverrideAsync(MySqlConnection db, World w, string employeeId, bool canUpdate = true)
        => db.ExecuteAsync("""
            INSERT INTO user_permissions (perm_id, tenant_id, user_id, menu_code, can_view, can_update)
            SELECT UUID(), tenant_id, user_id, 'APPROVAL_OVERRIDE', 1, @Can FROM employees WHERE tenant_id = @T AND employee_id = @E
            """, new { w.T, E = employeeId, Can = canUpdate });

    private static async Task<Seat[]> SeatsAsync(MySqlConnection db, string approvalId)
        => (await db.QueryAsync<(int, string, bool, string?, string?)>("""
            SELECT seq_no, approver_id, is_delegated, original_approver_id, comment FROM approval_history
             WHERE approval_id = @Id ORDER BY seq_no
            """, new { Id = approvalId })).Select(r => new Seat(r.Item1, r.Item2, r.Item3, r.Item4, r.Item5)).ToArray();
}
