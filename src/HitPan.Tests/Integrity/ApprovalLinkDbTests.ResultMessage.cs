using System.Security.Claims;
using Dapper;
using HitPan.API.Controllers;
using HitPan.API.Services;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결함 22 — 승인 · 반려 결과가 신청자의 대화방에 한 번만 남는지. 입구(컨트롤러)부터 부른다.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Theory(DisplayName = "결함 22 🔴 결재관리 — 1단계 승인은 신청자 메시지 0, 최종 승인 · 반려 · 전결 · 대표 직권은 1")]
    [InlineData("line")]
    [InlineData("reject1")]
    [InlineData("delegated")]
    [InlineData("override")]
    public async Task ResultMessage_FromApproval(string kind)
    {
        await using var db = await OpenAsync(nameof(ResultMessage_FromApproval));
        if (db is null) return;
        var w = await NewChatWorldAsync(db, "expense");
        // 전결 — 대표가 결재선의 마지막을 부장으로 정해 둔 회사
        if (kind == "delegated") await db.ExecuteAsync("DELETE FROM approval_doc_lines WHERE tenant_id = @T AND seq_no = 2", new { w.T });
        var (_, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);

        if (kind == "line")
        {
            await PressAsync(w.Boss, "approved");
            Assert.Empty(await MessagesAsync(db, w));
            await PressAsync(w.Owner, "approved");
            Assert.Equal((w.Owner, "\"경비\" 가 승인되었습니다.\n클릭하시면 경비 결재와 연결됩니다.", "approval_sent", approvalId), Assert.Single(await MessagesAsync(db, w)));
            return;
        }
        var (who, action, word) = kind switch { "reject1" => (w.Boss, "rejected", "반려"), "delegated" => (w.Boss, "approved", "승인"), _ => (w.Owner, "approved", "승인") };
        await PressAsync(who, action);
        Assert.Equal(action, await ApprovalStatusAsync(db, approvalId));
        var only = Assert.Single(await MessagesAsync(db, w));
        Assert.Equal((who, true), (only.Sender, only.Body.StartsWith($"\"경비\" 가 {word}되었습니다.", StringComparison.Ordinal)));

        async Task PressAsync(string actor, string act)
        {
            var sut = new ApprovalController(Approval(db), Chat(db), NullLogger<ApprovalController>.Instance) { ControllerContext = As(w, actor) };
            var request = new ProcessApprovalRequest { Action = act, Comment = "까닭" };
            Assert.IsType<OkObjectResult>(kind == "override" ? await sut.ProcessOverride(approvalId, request, ResultNotifier(db), default)
                : await sut.Process(approvalId, request, ResultNotifier(db), default));
        }
    }

    [Theory(DisplayName = "결함 22 🔴 업무 화면에서 바로 처리해도 신청자에게 한 번 — 결재를 쓰든 안 쓰든, 두 번 눌러도 하나")]
    [InlineData("leave", "휴가")]
    [InlineData("absence", "휴직")]
    [InlineData("overtime", "초과근무")]
    [InlineData("expense", "경비")]
    public async Task ResultMessage_FromScreens(string docType, string name)
    {
        await using var db = await OpenAsync(nameof(ResultMessage_FromScreens));
        if (db is null) return;
        foreach (var useApproval in new[] { true, false })
        foreach (var approve in new[] { true, false })
        {
            var w = await NewChatWorldAsync(db, useApproval ? new[] { docType } : Array.Empty<string>());
            var id = await InsertDocAsync(db, w, docType);
            var approvalId = useApproval ? await SubmitAsync(db, w, docType, id) : "";

            Assert.True(await PressAsync(w, id, approve), $"{docType} 처리가 안 됐다.");
            Assert.False(await PressAsync(w, id, approve), "이미 처리한 것을 또 처리했다.");

            var body = $"\"{name}\" 가 {(approve ? "승인" : "반려")}되었습니다.";
            Assert.Equal(useApproval ? (w.Owner, $"{body}\n클릭하시면 {name} 결재와 연결됩니다.", "approval_sent", approvalId) : (w.Owner, body, "", ""),
                Assert.Single(await MessagesAsync(db, w)));
        }

        async Task<bool> PressAsync(World w, string id, bool approve)
        {
            var (ctx, notifier, action) = (As(w, w.Owner), ResultNotifier(db), approve ? "approved" : "rejected");
            try
            {
                IActionResult result;
                if (docType == "leave")
                {
                    var leave = new LeaveRequestController(LeaveOf(db), Mock.Of<IPermissionService>(), NullLogger<LeaveRequestController>.Instance) { ControllerContext = ctx };
                    result = approve ? await leave.Approve(id, new ApproveLeaveRequest(), notifier, default)
                        : await leave.Reject(id, new ApproveLeaveRequest { RejectReason = "일정" }, notifier, default);
                }
                else if (docType == "absence")
                {
                    var absence = new AbsenceController(new AbsenceService(db)) { ControllerContext = ctx };
                    result = approve ? await absence.Approve(id, notifier, default)
                        : await absence.Reject(id, new AbsenceController.RejectBody { Reason = "일정" }, notifier, default);
                }
                else if (docType == "overtime")
                    result = await new HrController(new HrService(db), Mock.Of<IPermissionService>(), NullLogger<HrController>.Instance) { ControllerContext = ctx }
                        .ApproveOvertime(id, new HrController.OvertimeApproveRequest { Action = action }, notifier, default);
                else
                    result = await new FinanceController(Finance(db)) { ControllerContext = ctx }
                        .ProcessExpense(id, new ProcessExpenseRequest { Action = action, Reason = approve ? null : "영수증 없음" }, notifier, default);
                return result is OkResult or OkObjectResult;
            }
            catch (InvalidOperationException) { return false; }
        }
    }

    [Fact(DisplayName = "결함 22 본인이 올린 것을 본인이 처리하면 메시지가 없고, 경리가 등록한 경비는 등록한 사람에게 간다")]
    public async Task ResultMessage_SelfAndFinanceExpense()
    {
        await using var db = await OpenAsync(nameof(ResultMessage_SelfAndFinanceExpense));
        if (db is null) return;
        var w = await NewChatWorldAsync(db);
        foreach (var (writer, messages) in new[] { (w.Owner, 0), (w.Emp, 1) })
        {
            var id = await Finance(db).CreateExpenseAsync(new CreateExpenseRequest { ExpenseDate = Day, Category = "식대", Description = "점심", Amount = 5_000m, PaymentMethod = "personal" }, w.T, writer);
            Assert.IsType<OkObjectResult>(await new FinanceController(Finance(db)) { ControllerContext = As(w, w.Owner) }
                .ProcessExpense(id, new ProcessExpenseRequest { Action = "approved" }, ResultNotifier(db), default));
            Assert.Equal(messages, (await MessagesAsync(db, w)).Count);
        }
    }

    // ── 도우미 ──────────────────────────────────────────────────────

    /// <summary>앞의 회사와 같고 신청자(직원)도 메신저를 쓸 수 있게 계정이 있다.</summary>
    private static async Task<World> NewChatWorldAsync(MySqlConnection db, params string[] docTypes)
    {
        var w = await NewRestWorldAsync(db, docTypes);
        await db.ExecuteAsync("UPDATE employees SET user_id = @U WHERE employee_id = @E", new { U = Guid.NewGuid().ToString(), E = w.Emp });
        return w;
    }

    private static ChatService Chat(MySqlConnection db) => new(db, Mock.Of<IChatFileStore>());
    private static ApprovalResultNotifier ResultNotifier(MySqlConnection db) => new(Approval(db), Chat(db), NullLogger<ApprovalResultNotifier>.Instance);

    private static ControllerContext As(World w, string employeeId)
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("account_type", "tenant_admin"), new Claim("employee_id", employeeId)], "test")) };
        (http.Items["TenantId"], http.Items["EmployeeId"], http.Items["UserName"]) = (w.T, employeeId, "누른 사람");
        return new ControllerContext { HttpContext = http };
    }

    /// <summary>신청자가 든 방에, 신청자가 아닌 사람이 남긴 메시지.</summary>
    private static async Task<List<(string Sender, string Body, string RefType, string RefId)>> MessagesAsync(MySqlConnection db, World w)
        => (await db.QueryAsync<(string, string, string, string)>("""
            SELECT m.sender_id, m.body, m.ref_type, m.ref_id FROM chat_messages m
              JOIN chat_room_members r ON r.room_id = m.room_id AND r.employee_id = @Emp
             WHERE m.tenant_id = @T AND m.sender_id <> @Emp
            """, new { w.T, w.Emp })).ToList();
}
