using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Services;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

// D9 3번 — 경비 승인 권한 확인. 경비 표 둘(직원 신청 · 경리 등록)을 모두 잰다.
public sealed partial class ApprovalLinkDbTests
{
    [Fact(DisplayName = "경비 승인 권한 확인 — 회계 화면 · 진짜 DB")]
    public async Task ExpenseApproval_PermissionCheck_Finance()
    {
        await using var db = await OpenAsync(nameof(ExpenseApproval_PermissionCheck_Finance));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        foreach (var finance in new[] { false, true })
        {
            // 결재 문서가 없는 경비(결재를 안 쓰는 회사). 결재 중인 경비는 ApprovalLinkDbTests.ApprovalOrder.cs 가 잰다.
            var own = await InsertExpenseByAsync(db, w, w.Boss, finance);
            foreach (var actor in new[] { w.Boss, w.Boss.ToUpperInvariant() })
            {
                Assert.Equal(ExpenseApproverGuard.RefusedMessage, (await Assert.ThrowsAsync<InvalidOperationException>(
                    () => Finance(db).ApproveExpenseAsync(own, w.T, "approved", default, actor, "부장"))).Message);
                Assert.Equal("pending", await ExpenseStatusOfAsync(db, w, own, finance));
                Assert.Equal(0, await JournalCountAsync(db, w, own));
            }
            await Finance(db).ApproveExpenseAsync(own, w.T, "approved", default, w.Other, "다른직원");
            Assert.Equal("approved", await ExpenseStatusOfAsync(db, w, own, finance));
            Assert.Equal(1, await JournalCountAsync(db, w, own));

            var ownersOwn = await SubmitExpenseByAsync(db, w, w.Owner, finance);
            await Finance(db).ApproveExpenseAsync(ownersOwn.Id, w.T, "approved", default, w.Owner, "대표");
            await AssertApprovedAsync(db, w, ownersOwn, finance);
        }
    }

    [Fact(DisplayName = "경비 승인 권한 확인 — 결재관리 · 진짜 DB")]
    public async Task ExpenseApproval_PermissionCheck_Approval()
    {
        await using var db = await OpenAsync(nameof(ExpenseApproval_PermissionCheck_Approval));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        // 결재자는 부장 한 사람, 위임받은 사람은 다른직원.
        await db.ExecuteAsync("""
            DELETE FROM approval_doc_lines WHERE tenant_id = @T AND seq_no = 2;
            UPDATE approval_doc_lines SET delegate_id = @Other, delegate_start = CURDATE(), delegate_end = CURDATE() WHERE tenant_id = @T;
            """, new { w.T, w.Other });
        foreach (var finance in new[] { false, true })
        {
            foreach (var (own, someoneElse) in new[] { (w.Boss, w.Other), (w.Other, w.Boss) })
            {
                var doc = await SubmitExpenseByAsync(db, w, own, finance);
                await AssertRefusedAsync(db, w, doc, finance, history: 0, () => ProcessAsync(db, w, doc.ApprovalId, own, "approved"));
                await ProcessAsync(db, w, doc.ApprovalId, someoneElse, "approved");
                await AssertApprovedAsync(db, w, doc, finance);
            }

            var ownersOwn = await SubmitExpenseByAsync(db, w, w.Owner, finance);
            await OverrideAsync(db, w, ownersOwn.ApprovalId, w.Owner, "approved");
            await AssertApprovedAsync(db, w, ownersOwn, finance);
        }
    }

    [Fact(DisplayName = "경비 승인 권한 확인 — 반려")]
    public async Task ExpenseApproval_PermissionCheck_Reject()
    {
        await using var db = await OpenAsync(nameof(ExpenseApproval_PermissionCheck_Reject));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        foreach (var finance in new[] { false, true })
        {
            var one = await InsertExpenseByAsync(db, w, w.Boss, finance);
            await Finance(db).ApproveExpenseAsync(one, w.T, "rejected", default, w.Boss, "부장", "잘못 올림");
            Assert.Equal("rejected", await ExpenseStatusOfAsync(db, w, one, finance));

            var two = await SubmitExpenseByAsync(db, w, w.Boss, finance);
            await ProcessAsync(db, w, two.ApprovalId, w.Boss, "rejected", "잘못 올림");
            Assert.Equal("rejected", await ExpenseStatusOfAsync(db, w, two.Id, finance));
        }
    }

    [Fact(DisplayName = "경비 승인 권한 확인 — 두 단계")]
    public async Task ExpenseApproval_PermissionCheck_Steps()
    {
        await using var db = await OpenAsync(nameof(ExpenseApproval_PermissionCheck_Steps));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        await db.ExecuteAsync("UPDATE approval_doc_lines SET approver_id = @Boss WHERE tenant_id = @T AND seq_no = 2", new { w.T, w.Boss });

        var doc = await SubmitExpenseByAsync(db, w, w.Boss, finance: false);
        await ProcessAsync(db, w, doc.ApprovalId, w.Boss, "approved");
        Assert.Equal(1, await HistoryCountAsync(db, doc.ApprovalId));
        await AssertRefusedAsync(db, w, doc, finance: false, history: 1, () => ProcessAsync(db, w, doc.ApprovalId, w.Boss, "approved"));

        await OverrideAsync(db, w, doc.ApprovalId, w.Owner, "approved");
        await AssertApprovedAsync(db, w, doc, finance: false);
    }

    /// <summary>이 사원이 경비를 올리고 결재까지 올린다. <paramref name="finance"/> 면 경리 등록 표.</summary>
    private static async Task<(string Id, string ApprovalId)> SubmitExpenseByAsync(MySqlConnection db, World w, string employeeId, bool finance)
    {
        var id = await InsertExpenseByAsync(db, w, employeeId, finance);
        return (id, await SubmitAsync(db, w with { Emp = employeeId }, "expense", id, 11_000m));
    }

    /// <summary>이 사원이 경비를 올린다. 결재는 안 올린다.</summary>
    private static async Task<string> InsertExpenseByAsync(MySqlConnection db, World w, string employeeId, bool finance)
    {
        if (!finance) return await InsertExpenseRequestAsync(db, w with { Emp = employeeId }, 11_000m);

        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO expenses (expense_id, tenant_id, expense_date, employee_id, category, description, amount, vat_amount, payment_method, approval_status, created_by)
            VALUES (@Id, @T, @Day, @E, '식대', '점심', 11000, 0, 'cash', 'pending', @E)
            """, new { Id = id, w.T, Day, E = employeeId });
        return id;
    }

    private static Task<string?> ExpenseStatusOfAsync(MySqlConnection db, World w, string id, bool finance)
        => finance
            ? db.ExecuteScalarAsync<string?>("SELECT approval_status FROM expenses WHERE tenant_id = @T AND expense_id = @Id", new { w.T, Id = id })
            : ExpenseStatusAsync(db, w, id);

    private static async Task AssertRefusedAsync(MySqlConnection db, World w, (string Id, string ApprovalId) doc, bool finance, int history, Func<Task> act)
    {
        Assert.Equal(ExpenseApproverGuard.RefusedMessage, (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message);
        Assert.Equal("pending", await ExpenseStatusOfAsync(db, w, doc.Id, finance));
        Assert.Equal("pending", await ApprovalStatusAsync(db, doc.ApprovalId));
        Assert.Equal(history, await HistoryCountAsync(db, doc.ApprovalId));
        Assert.Equal(0, await JournalCountAsync(db, w, doc.Id));
    }

    private static async Task AssertApprovedAsync(MySqlConnection db, World w, (string Id, string ApprovalId) doc, bool finance)
    {
        Assert.Equal("approved", await ExpenseStatusOfAsync(db, w, doc.Id, finance));
        Assert.Equal("approved", await ApprovalStatusAsync(db, doc.ApprovalId));
        Assert.Equal(1, await JournalCountAsync(db, w, doc.Id));
    }
}
