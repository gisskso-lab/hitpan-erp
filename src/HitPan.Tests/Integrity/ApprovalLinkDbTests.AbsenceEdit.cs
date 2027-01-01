using System.Security.Claims;
using Dapper;
using HitPan.API.Controllers;
using HitPan.Application.DTOs.Leave;
using HitPan.Application.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>휴직 신청 고치기 검사. 취소 검사는 ApprovalLinkDbTests.ApprovalOrderRest.cs</summary>
public sealed partial class ApprovalLinkDbTests
{
    private const string EditInApproval = "결재가 진행 중인 휴직은 고칠 수 없습니다. 취소한 뒤 다시 올려 주세요.";

    [Fact(DisplayName = "휴직 신청 고치기 — 입구부터: 직원은 본인 것, 관리자는 모두. 막을 때는 줄이 그대로다")]
    public async Task AbsenceEdit_OwnOrAdmin()
    {
        await using var db = await OpenAsync(nameof(AbsenceEdit_OwnOrAdmin));
        if (db is null) return;
        var w = await NewRestWorldAsync(db, "absence");
        var id = await InsertDocAsync(db, w, "absence");

        foreach (var status in new[] { "draft", "pending", "rejected", "approved" })
        {
            await SetAbsenceStatusAsync(db, id, status);
            var before = await AbsenceRowAsync(db, id);
            Assert.IsType<ForbidResult>(await SaveByAsync(w.Boss, "tenant_user", EditOf(id, w.Emp, 1)));
            Assert.IsType<ForbidResult>(await SaveByAsync(w.Boss, "tenant_user", EditOf(id, w.Emp, 1, submit: true)));
            Assert.Equal(before, await AbsenceRowAsync(db, id));
        }
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM approval_documents WHERE tenant_id = @T", new { w.T }));

        await SetAbsenceStatusAsync(db, id, "draft");
        Assert.IsType<OkObjectResult>(await SaveByAsync(w.Emp, "tenant_user", EditOf(id, w.Emp, 2)));
        Assert.Equal(Edited(w.Emp, 2, "draft"), await AbsenceRowAsync(db, id));
        Assert.IsType<OkObjectResult>(await SaveByAsync(w.Other, "tenant_admin", EditOf(id, w.Emp, 3)));
        Assert.Equal(Edited(w.Emp, 3, "draft"), await AbsenceRowAsync(db, id));

        async Task<IActionResult> SaveByAsync(string who, string accountType, SaveAbsenceRequest request)
        {
            var http = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("account_type", accountType), new Claim("employee_id", who) }, "test")),
            };
            http.Items["TenantId"] = w.T;
            return await new AbsenceController(new AbsenceService(db)) { ControllerContext = new ControllerContext { HttpContext = http } }.Save(request, default);
        }
    }

    [Theory(DisplayName = "휴직 신청 고치기 — 결재 중이면 누구도 못 고치고, 취소한 뒤에는 다시 올릴 수 있다")]
    [InlineData("emp", false)]
    [InlineData("admin", true)]
    [InlineData("owner", true)]
    public async Task AbsenceEdit_InApproval(string who, bool isAdmin)
    {
        await using var db = await OpenAsync(nameof(AbsenceEdit_InApproval));
        if (db is null) return;
        var w = await NewRestWorldAsync(db, "absence");
        var actor = who switch { "emp" => w.Emp, "admin" => w.Other, _ => w.Owner };
        var svc = new AbsenceService(db);
        var id = await InsertDocAsync(db, w, "absence");
        var approvalId = await SubmitAsync(db, w, "absence", id);
        var before = await AbsenceRowAsync(db, id);

        await RefusedAsync();
        await ProcessAsync(db, w, approvalId, w.Boss, "approved");   // 1단계가 끝난 뒤에도 마찬가지다
        await RefusedAsync();

        await svc.CancelAsync(w.T, w.Emp, id);
        var again = await svc.SaveAsync(w.T, actor, "올린 사람", EditOf(null, w.Emp, 1, submit: true), default, isAdmin);
        Assert.True(again.ApprovalCreated, again.ApprovalSkipReason);

        async Task RefusedAsync()
        {
            foreach (var submit in new[] { false, true })
            {
                var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.SaveAsync(w.T, actor, "누른 사람", EditOf(id, w.Emp, 1, submit), default, isAdmin));
                Assert.Equal(EditInApproval, ex.Message);
            }
            Assert.Equal(before, await AbsenceRowAsync(db, id));
            Assert.Equal("pending", await ApprovalStatusAsync(db, approvalId));
        }
    }

    [Fact(DisplayName = "휴직 신청 고치기 — 결재가 올라가는 중이면 끝나기를 기다렸다가 본다")]
    public async Task AbsenceEdit_WaitsForSubmit()
    {
        await using var db = await OpenAsync(nameof(AbsenceEdit_WaitsForSubmit));
        if (db is null) return;
        await using var other = (await OpenAsync(nameof(AbsenceEdit_WaitsForSubmit)))!;
        var w = await NewRestWorldAsync(db, "absence");
        var id = await InsertDocAsync(db, w, "absence");
        var before = await AbsenceRowAsync(db, id);

        await using var submitting = await other.BeginTransactionAsync();
        await other.ExecuteAsync("""
            INSERT INTO approval_documents (approval_id, tenant_id, doc_type, ref_id, title, amount, status, current_seq, total_lines, requester_id, requester_name)
            VALUES (UUID(), @T, 'absence', @Id, '시험', 0, 'pending', 1, 2, @E, '직원')
            """, new { w.T, Id = id, E = w.Emp }, submitting);

        var editing = Task.Run(() => Record.ExceptionAsync(() => new AbsenceService(db).SaveAsync(w.T, w.Emp, "직원", EditOf(id, w.Emp, 1))));
        await Task.WhenAny(editing, Task.Delay(700));
        var waited = !editing.IsCompleted;
        await submitting.CommitAsync();

        Assert.Equal(EditInApproval, Assert.IsType<InvalidOperationException>(await editing).Message);
        Assert.True(waited, "결재가 올라가는 중인데 기다리지 않았다.");
        Assert.Equal(before, await AbsenceRowAsync(db, id));
    }

    [Theory(DisplayName = "휴직 신청 고치기 — 결재가 진행 중이 아니면 앞과 같다(결재 문서 없음 · 반려됨 · 반려됐는데 결재만 대기로 남은 옛 자료 · 이미 승인됨)")]
    [InlineData("none", "pending")]
    [InlineData("rejected", "rejected")]
    [InlineData("old", "rejected")]
    [InlineData("approved", "active")]
    public async Task AbsenceEdit_NotInApproval_SameAsBefore(string kind, string status)
    {
        await using var db = await OpenAsync(nameof(AbsenceEdit_NotInApproval_SameAsBefore));
        if (db is null) return;
        var w = kind == "none" ? await NewRestWorldAsync(db) : await NewRestWorldAsync(db, "absence");
        var svc = new AbsenceService(db);
        var id = await InsertDocAsync(db, w, "absence");
        if (kind != "none") await SubmitAsync(db, w, "absence", id);
        if (kind is "rejected" or "approved") await OnScreenAsync(db, w, "absence", id, kind, w.Owner);
        if (kind == "old") await SetAbsenceStatusAsync(db, id, "rejected");

        if (kind == "approved")
        {
            var before = await AbsenceRowAsync(db, id);
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.SaveAsync(w.T, w.Emp, "직원", EditOf(id, w.Emp, 1)));
            Assert.Contains("상태라 고칠 수 없습니다", ex.Message, StringComparison.Ordinal);
            Assert.Equal(before, await AbsenceRowAsync(db, id));
            return;
        }

        await svc.SaveAsync(w.T, w.Emp, "직원", EditOf(id, w.Emp, 1));
        Assert.Equal(Edited(w.Emp, 1, status), await AbsenceRowAsync(db, id));
        await svc.SaveAsync(w.T, w.Other, "관리자", EditOf(id, w.Emp, 2), default, isAdmin: true);
        Assert.Equal(Edited(w.Emp, 2, status), await AbsenceRowAsync(db, id));
        if (kind == "rejected")
            Assert.True((await svc.SaveAsync(w.T, w.Emp, "직원", EditOf(id, w.Emp, 3, submit: true))).ApprovalCreated);
    }

    [Fact(DisplayName = "결재 순서 — 결재 중인 휴직은 결재를 올린 분도 거둘 수 있고, 목록이 올린 분을 알려 준다")]
    public async Task AbsenceCancel_ByRequester()
    {
        await using var db = await OpenAsync(nameof(AbsenceCancel_ByRequester));
        if (db is null) return;
        var w = await NewRestWorldAsync(db, "absence");
        var svc = new AbsenceService(db);

        var id = await SubmittedByAsync(w.Other);
        Assert.Equal(w.Other, Assert.Single(await svc.GetListAsync(w.T, null, null, null, null)).ApprovalRequesterId);
        foreach (var actor in new[] { w.Boss, "unknown", "" }) await RefusedAsync(actor);
        await svc.CancelAsync(w.T, w.Other, id);
        Assert.Equal("cancelled", await ApprovalStatusAsync(db, await ApprovalIdAsync(db, w, "absence", id)));
        Assert.Equal(("cancelled", 0m, "active", 0), await TraceAsync(db, w, "absence", id));
        Assert.Null(Assert.Single(await svc.GetListAsync(w.T, null, null, null, null)).ApprovalRequesterId);

        // 사원과 이어지지 않은 계정끼리는 같은 사람으로 보지 않는다
        id = await SubmittedByAsync("unknown");
        await RefusedAsync("unknown");

        async Task<string> SubmittedByAsync(string actor)
        {
            var absence = await InsertDocAsync(db, w, "absence");
            Assert.True((await svc.SubmitAsync(w.T, actor, "올린 사람", absence)).ApprovalCreated);
            return absence;
        }

        async Task RefusedAsync(string actor)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CancelAsync(w.T, actor, id));
            Assert.Equal(("pending", 0m, "active", 0), await TraceAsync(db, w, "absence", id));
            Assert.Equal("pending", await ApprovalStatusAsync(db, await ApprovalIdAsync(db, w, "absence", id)));
        }
    }

    // ── 도우미 ──────────────────────────────────────────────────────

    private static SaveAbsenceRequest EditOf(string? id, string employeeId, int mark, bool submit = false) => new()
    {
        AbsenceId = id, EmployeeId = employeeId, StartDate = new DateTime(2099, 1, mark), EndDate = new DateTime(2099, 2, mark),
        Reason = $"고침{mark}", PayAmount = mark, PayNote = $"메모{mark}", Submit = submit,
    };

    private static string Edited(string employeeId, int mark, string status)
        => $"{employeeId}|2099-01-0{mark}|2099-02-0{mark}|고침{mark}|{mark}.00|메모{mark}|{status}";

    private static Task SetAbsenceStatusAsync(MySqlConnection db, string id, string status)
        => db.ExecuteAsync("UPDATE employee_leave_of_absence SET status = @S WHERE absence_id = @Id", new { S = status, Id = id });

    /// <summary>고치기가 건드리는 칸 모두와 상태.</summary>
    private static async Task<string> AbsenceRowAsync(MySqlConnection db, string id)
        => (await db.ExecuteScalarAsync<string>(
            "SELECT CONCAT_WS('|', employee_id, start_date, end_date, reason, pay_amount, IFNULL(pay_note, ''), status) FROM employee_leave_of_absence WHERE absence_id = @Id", new { Id = id }))!;
}
