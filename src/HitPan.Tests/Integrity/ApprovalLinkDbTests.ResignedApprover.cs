using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Web.Models;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결함 24 — 결재자가 퇴사한 뒤에도 결재가 이어지는지.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Fact(DisplayName = "결함 24 🔴 퇴사 사전 확인 — 결재해야 할 문서 수와, 빠진 뒤의 마지막 결재자를 알린다")]
    public async Task ResignPrecheck_CountsDocsAndTellsFinalApprover()
    {
        await using var db = await OpenAsync(nameof(ResignPrecheck_CountsDocsAndTellsFinalApprover));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense", "leave");
        await SubmitExpenseAsync(db, w, 1_000m);
        await SubmitExpenseAsync(db, w, 2_000m);
        var (_, done) = await SubmitExpenseAsync(db, w, 3_000m);
        await ProcessAsync(db, w, done, w.Boss, "rejected", "중복");
        await FormerApproverAsync(db, w, w.Other, "expense");
        await db.ExecuteAsync("DELETE FROM approval_doc_lines WHERE tenant_id = @T AND doc_type = 'leave' AND approver_id = @Owner", new { w.T, w.Owner });

        var boss = await PrecheckAsync(w.Boss);
        Assert.Equal((2, 2), (boss.PendingToApproveCount, boss.ApprovalLineCount));
        Assert.Equal("이 사람이 결재할 문서 2건은 회수됩니다. 신청자가 다시 올려야 합니다.", boss.RecallNotice);
        Assert.Contains("경비 — 이제 마지막 결재자는 대표입니다.", boss.ApprovalLineQuestion);
        Assert.DoesNotContain("대표님이 아니므로", boss.ApprovalLineQuestion);
        Assert.Contains("휴가 — 남은 결재자가 없습니다.", boss.ApprovalLineQuestion);

        var owner = await PrecheckAsync(w.Owner);
        Assert.Contains("경비 — 이제 마지막 결재자는 부장입니다. 대표님이 아니므로, 유지하면 이 분의 결재로 끝나고 바로 반영됩니다.", owner.ApprovalLineQuestion);

        // 예전에 결재자였을 뿐인 사람은 알릴 것이 없다.
        var other = await PrecheckAsync(w.Other);
        Assert.Equal((0, null, null), (other.PendingToApproveCount, other.RecallNotice, other.ApprovalLineQuestion));

        async Task<EmployeeResignPrecheckModel> PrecheckAsync(string who)
        {
            var web = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
            var dto = await Employees(db).GetResignPrecheckAsync(w.T, who);
            return System.Text.Json.JsonSerializer.Deserialize<EmployeeResignPrecheckModel>(System.Text.Json.JsonSerializer.Serialize(dto, web), web)!;
        }
    }

    [Fact(DisplayName = "결함 24 🔴 1번 결재자가 퇴사하면 남은 순서가 1번부터 — 회수된 문서와 새 문서가 남은 결재자에게 뜨고 끝까지 간다")]
    public async Task ResignedFirstApprover_NextDocsReachTheRest()
    {
        await using var db = await OpenAsync(nameof(ResignedFirstApprover_NextDocsReachTheRest));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        await db.ExecuteAsync("UPDATE approval_doc_lines SET seq_no = 3 WHERE tenant_id = @T AND seq_no = 2", new { w.T });
        await db.ExecuteAsync("""
            INSERT INTO approval_doc_lines (line_id, tenant_id, doc_type, seq_no, approver_id, approver_name) VALUES (UUID(), @T, 'expense', 2, @Other, '다른직원')
            """, new { w.T, w.Other });
        var (oldId, oldApproval) = await SubmitExpenseAsync(db, w, 1_000m);
        await ProcessAsync(db, w, oldApproval, w.Boss, "approved");
        await SubmitExpenseByAsync(db, w, w.Boss, finance: false);   // 퇴사하는 사람이 올린 것도 회수되지만 그 사람에게는 알리지 않는다

        var bell = new Mock<INotificationService>();
        await new EmployeeService(db, Mock.Of<IAuditService>(), bell.Object).ResignAsync(w.T, w.Boss, Day, "개인 사정");

        Assert.Equal(new[] { (1, w.Other), (2, w.Owner) }, await ActiveLinesAsync(db, w, "expense"));
        Assert.Equal("cancelled", await ApprovalStatusAsync(db, oldApproval));
        bell.Verify(b => b.NotifyEmployeeAsync(w.T, w.Emp, It.Is<AppNotification>(n => n.Title.Contains("회수") && n.Body!.Contains("다시 올리기")), It.IsAny<CancellationToken>()), Times.Once);
        bell.VerifyNoOtherCalls();

        await Approval(db).ResubmitAsync(oldApproval, w.T, w.Emp);
        var (newId, newApproval) = await SubmitExpenseAsync(db, w, 2_000m);
        Assert.Equal(new[] { oldApproval, newApproval }.Order(), (await Approval(db).GetPendingAsync(w.T, w.Other)).Select(d => d.ApprovalId).Order());
        foreach (var (id, approval) in new[] { (oldId, oldApproval), (newId, newApproval) })
        {
            await ProcessAsync(db, w, approval, w.Other, "approved");
            Assert.Equal("pending", await ExpenseStatusAsync(db, w, id));
            await ProcessAsync(db, w, approval, w.Owner, "approved");
            Assert.Equal("approved", await ExpenseStatusAsync(db, w, id));
        }
    }

    [Fact(DisplayName = "결함 24 🔴 예전에 결재자였던 사람이 퇴사하면 남의 문서를 회수하지 않고 결재선도 그대로다")]
    public async Task ResignedFormerApprover_LeavesOthersAlone()
    {
        await using var db = await OpenAsync(nameof(ResignedFormerApprover_LeavesOthersAlone));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        await FormerApproverAsync(db, w, w.Other, "expense");
        var (_, approvalId) = await SubmitExpenseAsync(db, w, 1_000m);

        await Employees(db).ResignAsync(w.T, w.Other, Day, null);
        Assert.Equal("pending", await ApprovalStatusAsync(db, approvalId));
        Assert.Equal(new[] { (1, w.Boss), (2, w.Owner) }, await ActiveLinesAsync(db, w, "expense"));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT is_resigned FROM employees WHERE employee_id = @E", new { E = w.Other }));
    }

    [Fact(DisplayName = "결함 24 🔴 대신 결재할 사람이 퇴사하면 그 자리와 기간만 비고, 결재선과 올라간 문서는 그대로다")]
    public async Task ResignedDelegate_IsCleared()
    {
        await using var db = await OpenAsync(nameof(ResignedDelegate_IsCleared));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        await db.ExecuteAsync("""
            UPDATE approval_doc_lines SET delegate_id = @Other, delegate_name = '다른직원', delegate_start = CURDATE(), delegate_end = CURDATE() + INTERVAL 5 DAY
             WHERE tenant_id = @T AND seq_no = 1
            """, new { w.T, w.Other });
        var (_, approvalId) = await SubmitExpenseAsync(db, w, 1_000m);

        await Employees(db).ResignAsync(w.T, w.Other, Day, null);
        var line = (await Approval(db).GetLinesAsync(w.T, "expense"))[0];
        Assert.Equal((w.Boss, null, null, null, null), (line.ApproverId, line.DelegateId, line.DelegateName, line.DelegateStart, line.DelegateEnd));
        Assert.Equal("pending", await ApprovalStatusAsync(db, approvalId));
    }

    [Fact(DisplayName = "결함 24 🔴 순서가 2번뿐인 옛 결재선도 다시 저장하면 1번부터 매겨져 새 문서가 뜬다")]
    public async Task OldBrokenOrder_FixedBySaving()
    {
        await using var db = await OpenAsync(nameof(OldBrokenOrder_FixedBySaving));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        await db.ExecuteAsync("DELETE FROM approval_doc_lines WHERE tenant_id = @T AND seq_no = 1", new { w.T });

        await Approval(db).SaveLinesAsync(new SaveApprovalLinesRequest
        {
            DocType = "expense",
            Lines = (await Approval(db).GetLinesAsync(w.T, "expense")).Select(l => new ApprovalLineItem { SeqNo = l.SeqNo, ApproverId = l.ApproverId, ApproverName = l.ApproverName }).ToList(),
        }, w.T);
        Assert.Equal(new[] { (1, w.Owner) }, await ActiveLinesAsync(db, w, "expense"));
        await SubmitExpenseAsync(db, w, 1_000m);
        Assert.Single(await Approval(db).GetPendingAsync(w.T, w.Owner));
    }

    private static EmployeeService Employees(MySqlConnection db) => new(db, Mock.Of<IAuditService>());

    /// <summary>예전에 결재자였다가 결재선에서 빠진 사람.</summary>
    private static Task FormerApproverAsync(MySqlConnection db, World w, string who, string docType) => db.ExecuteAsync("""
        INSERT INTO approval_doc_lines (line_id, tenant_id, doc_type, seq_no, approver_id, approver_name, is_active) VALUES (UUID(), @T, @D, 1, @Who, '예전 결재자', 0)
        """, new { w.T, D = docType, Who = who });

    private static async Task<(int, string)[]> ActiveLinesAsync(MySqlConnection db, World w, string docType)
        => (await db.QueryAsync<(int, string)>("SELECT seq_no, approver_id FROM approval_doc_lines WHERE tenant_id = @T AND doc_type = @D AND is_active = 1 ORDER BY seq_no",
            new { w.T, D = docType })).ToArray();
}
