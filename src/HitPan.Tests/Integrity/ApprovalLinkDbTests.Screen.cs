using Dapper;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>결함 21 — 업무 화면에서 처리하면 결재 문서도 같은 거래로 닫힌다.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Theory(DisplayName = "결함 21 초근 화면에서 승인 · 반려하면 결재 문서도 같은 결과, 이력 한 줄, 처리한 사람이 적힘")]
    [InlineData("approved")]
    [InlineData("rejected")]
    public async Task OvertimeScreen_ClosesApproval(string action)
    {
        await using var db = await OpenAsync(nameof(OvertimeScreen_ClosesApproval));
        if (db is null) return;
        var w = await NewWorldAsync(db, "overtime");
        var id = await InsertOvertimeAsync(db, w);
        var approvalId = await SubmitAsync(db, w, "overtime", id);

        Assert.True(await new HrService(db).ApproveOvertimeAsync(id, w.T, action, default, w.Owner, "대표"));
        Assert.Equal((action, w.Owner), await db.QueryFirstAsync<(string, string)>(
            "SELECT status, approved_by FROM overtime WHERE overtime_id = @Id", new { Id = id }));
        Assert.Equal(action, await ApprovalStatusAsync(db, approvalId));
        var (by, name, done, note) = await db.QueryFirstAsync<(string, string, string, string)>(
            "SELECT approver_id, approver_name, action, comment FROM approval_history WHERE approval_id = @Id", new { Id = approvalId });
        Assert.Equal((w.Owner, "대표", action, "업무 화면에서 처리"), (by, name, done, note));

        // 두 번째는 못 바꾼다.
        Assert.False(await new HrService(db).ApproveOvertimeAsync(id, w.T, action == "approved" ? "rejected" : "approved", default, w.Owner, "대표"));
        Assert.Equal(action, await ApprovalStatusAsync(db, approvalId));
        Assert.Equal(1, await HistoryCountAsync(db, approvalId));
    }

    [Fact(DisplayName = "결함 21 휴직 화면에서 승인 · 반려 · 취소하면 결재 문서도 승인 · 반려 · 취소")]
    public async Task AbsenceScreen_ClosesApproval()
    {
        await using var db = await OpenAsync(nameof(AbsenceScreen_ClosesApproval));
        if (db is null) return;
        var w = await NewWorldAsync(db, "absence");
        var svc = new AbsenceService(db);

        var approved = await InsertAbsenceAsync(db, w);
        await db.ExecuteAsync("UPDATE employee_leave_of_absence SET start_date = '2099-01-01', end_date = '2099-01-05' WHERE absence_id = @Id",
            new { Id = approved });   // 아직 시작 전인 휴직만 거둘 수 있다
        var approval1 = await SubmitAsync(db, w, "absence", approved);
        await svc.ApproveAsync(w.T, w.Owner, approved);
        Assert.Equal("approved", await ApprovalStatusAsync(db, approval1));

        // 승인된 휴직을 거두면 승인된 결재도 취소된다.
        await svc.CancelAsync(w.T, w.Boss, approved);
        Assert.Equal("cancelled", await ApprovalStatusAsync(db, approval1));

        var rejected = await InsertAbsenceAsync(db, w);
        var approval2 = await SubmitAsync(db, w, "absence", rejected);
        await svc.RejectAsync(w.T, w.Owner, rejected, "일정 조정");
        Assert.Equal("rejected", await ApprovalStatusAsync(db, approval2));
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ApproveAsync(w.T, w.Boss, rejected));
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.RejectAsync(w.T, w.Boss, rejected, "또"));
        Assert.Equal(1, await HistoryCountAsync(db, approval2));
    }

    [Fact(DisplayName = "결함 21 연차 화면에서 승인하면 결재 문서도 승인되고 이력이 남으며, 잔여는 한 번만 준다")]
    public async Task LeaveScreen_ClosesApproval()
    {
        await using var db = await OpenAsync(nameof(LeaveScreen_ClosesApproval));
        if (db is null) return;
        var w = await NewWorldAsync(db, "leave");
        var id = await InsertLeaveAsync(db, w);
        var approvalId = await SubmitAsync(db, w, "leave", id);

        var svc = new LeaveRequestService(db, Mock.Of<INotificationService>());
        Assert.True(await svc.ApproveAsync(w.T, w.Owner, new ApproveLeaveRequest { RequestId = id, Approved = true }));
        Assert.Equal("approved", await ApprovalStatusAsync(db, approvalId));
        Assert.Equal(1, await HistoryCountAsync(db, approvalId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ProcessAsync(db, w, approvalId, w.Boss, "approved"));
        Assert.Equal(1m, await LeaveUsedAsync(db, w));
    }

    [Fact(DisplayName = "결함 21 사직서를 철회하면 결재도 취소")]
    public async Task ResignationWithdraw_CancelsApproval()
    {
        await using var db = await OpenAsync(nameof(ResignationWithdraw_CancelsApproval));
        if (db is null) return;
        var w = await NewWorldAsync(db, "resignation");
        var (id, approvalId) = await SubmitResignationAsync(db, w);
        await Resignation(db).WithdrawAsync(id, w.T, w.Emp);
        Assert.Equal("withdrawn", await ResignationStatusAsync(db, id));
        Assert.Equal("cancelled", await ApprovalStatusAsync(db, approvalId));
    }

    [Fact(DisplayName = "결함 21 업무 화면에서 이미 승인된 초근의 옛 대기 문서 — 반려는 막히고, 승인하면 맞춰 닫힌다")]
    public async Task AlreadyApprovedOvertime_OldPendingApproval()
    {
        await using var db = await OpenAsync(nameof(AlreadyApprovedOvertime_OldPendingApproval));
        if (db is null) return;
        var w = await NewWorldAsync(db, "overtime");
        var id = await InsertOvertimeAsync(db, w);
        var approvalId = await SubmitAsync(db, w, "overtime", id);
        await db.ExecuteAsync("UPDATE overtime SET status = 'approved' WHERE overtime_id = @Id", new { Id = id });   // 예전 화면이 하던 일

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => ProcessAsync(db, w, approvalId, w.Boss, "rejected", "안 됨"));
        Assert.StartsWith("업무 화면에서 이미 승인된 문서입니다.", ex.Message);
        Assert.Equal("pending", await ApprovalStatusAsync(db, approvalId));
        Assert.Equal(0, await HistoryCountAsync(db, approvalId));

        await ProcessAsync(db, w, approvalId, w.Boss, "approved");
        await ProcessAsync(db, w, approvalId, w.Owner, "approved");
        Assert.Equal("approved", await ApprovalStatusAsync(db, approvalId));
        Assert.Equal("approved", await db.ExecuteScalarAsync<string>("SELECT status FROM overtime WHERE overtime_id = @Id", new { Id = id }));
    }

    private static Task<decimal> LeaveUsedAsync(MySqlConnector.MySqlConnection db, World w)
        => db.ExecuteScalarAsync<decimal>("SELECT annual_leave_used FROM employees WHERE employee_id = @E", new { E = w.Emp });
}
