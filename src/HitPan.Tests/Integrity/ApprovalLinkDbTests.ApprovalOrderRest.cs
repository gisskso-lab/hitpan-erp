using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>연차 · 휴직 · 초과근무의 결재 순서. 경비는 ApprovalLinkDbTests.ApprovalOrder.cs</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Theory(DisplayName = "결재 순서 — 결재 중인 연차 · 휴직 · 초과근무는 업무 화면에서 대표만 처리하고, 막을 때는 아무것도 안 바뀐다")]
    [InlineData("leave", "approved", "휴가 신청")]
    [InlineData("leave", "rejected", "휴가 신청")]
    [InlineData("absence", "approved", "휴직")]
    [InlineData("absence", "rejected", "휴직")]
    [InlineData("overtime", "approved", "초과근무")]
    [InlineData("overtime", "rejected", "초과근무")]
    public async Task RestInApproval_OnlyOwner(string docType, string action, string name)
    {
        await using var db = await OpenAsync(nameof(RestInApproval_OnlyOwner));
        if (db is null) return;
        var w = await NewRestWorldAsync(db, docType);
        var id = await InsertDocAsync(db, w, docType);
        var approvalId = await SubmitAsync(db, w, docType, id);
        var before = await TraceAsync(db, w, docType, id);

        foreach (var actor in new[] { w.Other, w.Boss, "unknown", "" }) await RefusedAsync(actor, history: 0);
        // 1단계가 끝난 뒤에도 마찬가지다
        await ProcessAsync(db, w, approvalId, w.Boss, "approved");
        await RefusedAsync(w.Other, history: 1);

        await OnScreenAsync(db, w, docType, id, action, w.Owner);
        Assert.Equal(action, await ApprovalStatusAsync(db, approvalId));
        Assert.Equal(2, await HistoryCountAsync(db, approvalId));
        await AssertDoneAsync(db, w, docType, id, action);

        async Task RefusedAsync(string actor, int history)
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => OnScreenAsync(db, w, docType, id, action, actor));
            Assert.Equal($"결재가 진행 중인 {name}입니다. 결재관리에서 결재선대로 처리해 주세요.", ex.Message);
            Assert.Equal(before, await TraceAsync(db, w, docType, id));
            Assert.Equal("pending", await ApprovalStatusAsync(db, approvalId));
            Assert.Equal(history, await HistoryCountAsync(db, approvalId));
        }
    }

    [Fact(DisplayName = "결재 순서 — 결재 중인 휴직의 취소도 결재 순서를 따른다. 본인과 대표는 거두고, 막을 때는 아무것도 안 바뀐다")]
    public async Task AbsenceCancel_InApproval()
    {
        await using var db = await OpenAsync(nameof(AbsenceCancel_InApproval));
        if (db is null) return;
        var w = await NewRestWorldAsync(db, "absence");
        var svc = new AbsenceService(db);

        var (id, approvalId) = await SubmittedAsync();
        foreach (var actor in new[] { w.Other, w.Boss, "unknown" }) await RefusedAsync(actor, history: 0);
        await ProcessAsync(db, w, approvalId, w.Boss, "approved");   // 1단계가 끝난 뒤에도 마찬가지다
        await RefusedAsync(w.Other, history: 1);
        await CancelledAsync(w.Emp);

        (id, approvalId) = await SubmittedAsync();
        await CancelledAsync(w.Owner);

        async Task<(string, string)> SubmittedAsync()
        {
            var absence = await InsertDocAsync(db, w, "absence");
            return (absence, await SubmitAsync(db, w, "absence", absence));
        }

        async Task RefusedAsync(string actor, int history)
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CancelAsync(w.T, actor, id));
            Assert.Equal("결재가 진행 중인 휴직입니다. 결재관리에서 결재선대로 처리해 주세요.", ex.Message);
            Assert.Equal(("pending", 0m, "active", 0), await TraceAsync(db, w, "absence", id));
            Assert.Equal("pending", await ApprovalStatusAsync(db, approvalId));
            Assert.Equal(history, await HistoryCountAsync(db, approvalId));
        }

        async Task CancelledAsync(string actor)
        {
            await svc.CancelAsync(w.T, actor, id);
            Assert.Equal(("cancelled", 0m, "active", 0), await TraceAsync(db, w, "absence", id));
            Assert.Equal("cancelled", await ApprovalStatusAsync(db, approvalId));
        }
    }

    [Theory(DisplayName = "결재 순서 — 결재가 진행 중이 아닌 휴직의 취소는 앞과 같다(결재 문서 없음 · 승인됨 · 승인됐는데 결재만 대기로 남은 옛 자료)")]
    [InlineData("none")]
    [InlineData("approved")]
    [InlineData("old")]
    public async Task AbsenceCancel_NotInApproval_SameAsBefore(string kind)
    {
        await using var db = await OpenAsync(nameof(AbsenceCancel_NotInApproval_SameAsBefore));
        if (db is null) return;
        var w = kind == "none" ? await NewRestWorldAsync(db) : await NewRestWorldAsync(db, "absence");
        var id = await InsertDocAsync(db, w, "absence");
        await db.ExecuteAsync("UPDATE employee_leave_of_absence SET start_date = '2099-01-01', end_date = '2099-01-05' WHERE absence_id = @Id", new { Id = id });
        var approvalId = kind == "none" ? null : await SubmitAsync(db, w, "absence", id);
        if (kind == "approved") await OnScreenAsync(db, w, "absence", id, "approved", w.Owner);
        if (kind == "old") await db.ExecuteAsync("UPDATE employee_leave_of_absence SET status = 'approved' WHERE absence_id = @Id", new { Id = id });

        await new AbsenceService(db).CancelAsync(w.T, w.Other, id);
        Assert.Equal(("cancelled", 0m, "active", 0), await TraceAsync(db, w, "absence", id));
        if (approvalId is not null) Assert.Equal("cancelled", await ApprovalStatusAsync(db, approvalId));
    }

    [Theory(DisplayName = "결재 순서 — 결재 문서가 없는 연차 · 휴직 · 초과근무는 앞과 같이 바로 처리한다")]
    [InlineData("leave", "approved")]
    [InlineData("leave", "rejected")]
    [InlineData("absence", "approved")]
    [InlineData("absence", "rejected")]
    [InlineData("overtime", "approved")]
    [InlineData("overtime", "rejected")]
    public async Task RestWithoutApproval_SameAsBefore(string docType, string action)
    {
        await using var db = await OpenAsync(nameof(RestWithoutApproval_SameAsBefore));
        if (db is null) return;
        var w = await NewRestWorldAsync(db);
        var id = await InsertDocAsync(db, w, docType);
        // 결재를 끈 회사는 결재 올리기를 불러도 결재 문서가 안 생긴다.
        await ApprovalTriggerHelper.TryCreateApprovalAsync(db, docType, id, "", "시험", 1m, w.T, w.Emp, "직원", default);
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM approval_documents WHERE tenant_id = @T", new { w.T }));

        await OnScreenAsync(db, w, docType, id, action, w.Other);
        await AssertDoneAsync(db, w, docType, id, action);
    }

    [Theory(DisplayName = "결재 순서 — 목록이 결재 중인 줄과, 보는 사람이 처리할 수 있는지를 알려 준다")]
    [InlineData("leave")]
    [InlineData("absence")]
    [InlineData("overtime")]
    [InlineData("expense")]
    public async Task RestList_TellsWhoCanProcess(string docType)
    {
        await using var db = await OpenAsync(nameof(RestList_TellsWhoCanProcess));
        if (db is null) return;
        var w = await NewRestWorldAsync(db, docType);
        await InsertDocAsync(db, w, docType);   // 결재를 안 올린 줄
        Assert.Equal((false, false), await OnlyRowAsync(w.Other));

        await db.ExecuteAsync($"DELETE FROM {(docType == "expense" ? "hr_expense_requests" : SourceTable(docType).Table)} WHERE tenant_id = @T", new { w.T });
        var approvalId = await SubmitAsync(db, w, docType, await InsertDocAsync(db, w, docType));
        Assert.Equal((true, false), await OnlyRowAsync(w.Other));
        Assert.Equal((true, false), await OnlyRowAsync(null));
        Assert.Equal((true, true), await OnlyRowAsync(w.Owner));

        await ProcessAsync(db, w, approvalId, w.Boss, "approved");
        Assert.Equal((true, false), await OnlyRowAsync(w.Boss));
        await ProcessAsync(db, w, approvalId, w.Owner, "approved");
        Assert.Equal((false, false), await OnlyRowAsync(w.Other));

        async Task<(bool InApproval, bool CanProcess)> OnlyRowAsync(string? viewer)
        {
            IEnumerable<IApprovalRow> rows = docType switch
            {
                "leave" => await LeaveOf(db).GetListAsync(w.T, null, true, viewer),
                "absence" => await new AbsenceService(db).GetListAsync(w.T, null, null, null, null, default, viewer),
                "overtime" => await new HrService(db).GetOvertimeAsync(w.T, null, null, true, viewer),
                _ => await Finance(db).GetExpensesAsync(w.T, null, null, 500, default, viewer),
            };
            var row = Assert.Single(rows);
            return (row.InApproval, row.CanProcess);
        }
    }

    // ── 도우미 ──────────────────────────────────────────────────────

    /// <summary>앞의 회사와 같고 계정 종류까지 적는다.</summary>
    private static async Task<World> NewRestWorldAsync(MySqlConnection db, params string[] docTypes)
    {
        var w = await NewWorldAsync(db, docTypes);
        await db.ExecuteAsync("UPDATE users SET account_type = 'tenant_admin' WHERE tenant_id = @T AND user_id IN @Ids", new { w.T, Ids = new[] { w.Other, w.Owner } });
        return w;
    }

    private static LeaveRequestService LeaveOf(MySqlConnection db) => new(db, Mock.Of<INotificationService>());

    private static async Task<string> InsertDocAsync(MySqlConnection db, World w, string docType)
    {
        if (docType == "leave") return await InsertLeaveAsync(db, w);
        if (docType == "expense") return await InsertExpenseRequestAsync(db, w, 11_000m);
        if (docType == "absence")
        {
            var absence = await InsertAbsenceAsync(db, w);
            // 시작했고 아직 안 끝난 휴직이라야 승인할 때 사원 상태까지 바뀐다.
            await db.ExecuteAsync("UPDATE employee_leave_of_absence SET start_date = CURDATE(), end_date = CURDATE() + INTERVAL 30 DAY WHERE absence_id = @Id", new { Id = absence });
            return absence;
        }
        var id = await InsertOvertimeAsync(db, w);
        await db.ExecuteAsync("UPDATE overtime SET amount = @Won3 WHERE overtime_id = @Id", new { Won3, Id = id });
        return id;
    }

    /// <summary>업무 화면이 부르는 그 함수로 처리한다.</summary>
    private static async Task OnScreenAsync(MySqlConnection db, World w, string docType, string id, string action, string actor)
    {
        var approve = action == "approved";
        switch (docType)
        {
            case "leave":
                var request = new ApproveLeaveRequest { RequestId = id, Approved = approve, RejectReason = approve ? null : "일정" };
                Assert.True(await (approve ? LeaveOf(db).ApproveAsync(w.T, actor, request) : LeaveOf(db).RejectAsync(w.T, actor, request)));
                break;
            case "absence":
                await (approve ? new AbsenceService(db).ApproveAsync(w.T, actor, id) : new AbsenceService(db).RejectAsync(w.T, actor, id, "일정"));
                break;
            default:
                Assert.True(await new HrService(db).ApproveOvertimeAsync(id, w.T, action, default, actor, "누른 사람"));
                break;
        }
    }

    private static (string Table, string Key) SourceTable(string docType) => docType switch
    {
        "leave" => ("leave_requests", "request_id"),
        "absence" => ("employee_leave_of_absence", "absence_id"),
        _ => ("overtime", "overtime_id"),
    };

    /// <summary>원본 상태 · 쓴 연차 · 사원 상태 · 장부 묶음 수.</summary>
    private static async Task<(string Status, decimal Used, string Work, int Journals)> TraceAsync(MySqlConnection db, World w, string docType, string id)
    {
        var (table, key) = SourceTable(docType);
        return ((await db.ExecuteScalarAsync<string>($"SELECT status FROM {table} WHERE {key} = @Id", new { Id = id }))!,
            await LeaveUsedAsync(db, w),
            (await db.ExecuteScalarAsync<string>("SELECT work_status FROM employees WHERE employee_id = @E", new { E = w.Emp }))!,
            await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM journal_entries WHERE tenant_id = @T", new { w.T }));
    }

    private static async Task AssertDoneAsync(MySqlConnection db, World w, string docType, string id, string action)
    {
        var approve = action == "approved";
        Assert.Equal((
            approve && docType == "absence" ? "active" : action,
            approve && docType == "leave" ? 1m : 0m,
            approve && docType == "absence" ? "absence" : "active",
            approve && docType == "overtime" ? 1 : 0), await TraceAsync(db, w, docType, id));
    }
}
