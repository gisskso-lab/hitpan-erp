using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Web.Models;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

// 연차 · 휴직 · 초과근무의 결재 순서 — DB 없이 도는 쪽. 진짜 DB 는 ApprovalLinkDbTests.ApprovalOrderRest.cs
public sealed partial class ApprovalLinkOrderTests
{
    [Theory(DisplayName = "결재 순서 — 결재 중이면 업무 화면이 아무 표에도 손대지 않고 멈추고, 대표가 누르면 결재 문서부터 닫는다")]
    [InlineData("leave", "UPDATE leave_requests")]
    [InlineData("absence", "UPDATE employee_leave_of_absence")]
    [InlineData("overtime", "UPDATE overtime")]
    public async Task RestInApproval_LocksThenLooks(string docType, string source)
    {
        foreach (var approve in new[] { true, false })
        {
            var refused = Db();
            Assert.EndsWith("결재관리에서 결재선대로 처리해 주세요.",
                (await Assert.ThrowsAsync<InvalidOperationException>(() => PressAsync(refused, "OTHER"))).Message);
            Assert.Equal((0, 1), (refused.Commits, refused.Rollbacks));
            Assert.Empty(refused.Writes);

            var ok = Db();
            await PressAsync(ok, "OWNER");
            ok.AssertOrder("UPDATE approval_documents", source);
            Assert.Equal((1, 0), (ok.Commits, ok.Rollbacks));

            Task PressAsync(ScriptDb db, string who)
            {
                var leave = new LeaveRequestService(db, Mock.Of<INotificationService>());
                var request = new ApproveLeaveRequest { RequestId = "R", RejectReason = "까닭" };
                return (docType, approve) switch
                {
                    ("leave", true) => leave.ApproveAsync("T", who, request),
                    ("leave", false) => leave.RejectAsync("T", who, request),
                    ("absence", true) => new AbsenceService(db).ApproveAsync("T", who, "R"),
                    ("absence", false) => new AbsenceService(db).RejectAsync("T", who, "R", "까닭"),
                    _ => new HrService(db).ApproveOvertimeAsync("R", "T", approve ? "approved" : "rejected", default, who, "누른 사람"),
                };
            }
        }

        static ScriptDb Db() => new(sql =>
            sql.Contains("SELECT status FROM approval_documents", StringComparison.Ordinal)
                ? sql.Contains("FOR UPDATE", StringComparison.Ordinal) ? Row(("status", "pending")) : throw new InvalidOperationException("잠그지 않고 읽음")
            : sql.Contains("SELECT u.is_parent", StringComparison.Ordinal) ? Row(("p", ScriptDb.Who == "OWNER" ? 1 : 0))
            : sql.Contains("SELECT absence_id AS AbsenceId", StringComparison.Ordinal)
                ? Row(("AbsenceId", "R"), ("Status", "pending"), ("EmployeeId", "E"), ("StartDate", new DateTime(2099, 1, 1)), ("EndDate", new DateTime(2099, 1, 5)))
            : OvertimeRow(sql));
    }

    [Theory(DisplayName = "결재 순서 — 결재 중이고 처리할 수 없는 줄만 단추 대신 「결재 중」")]
    [InlineData("pending", true, false, true)]
    [InlineData("pending", true, true, false)]
    [InlineData("pending", false, false, false)]
    [InlineData("approved", true, false, false)]
    public void Rest_ShowsInApproval(string status, bool inApproval, bool canProcess, bool expected)
    {
        Assert.Equal(expected, new LeaveRequestModel { Status = status, InApproval = inApproval, CanProcess = canProcess }.ShowInApproval);
        Assert.Equal(expected, new AbsenceModel { Status = status, InApproval = inApproval, CanProcess = canProcess }.ShowInApproval);
        Assert.Equal(expected, new OvertimeModel { Status = status, InApproval = inApproval, CanProcess = canProcess }.ShowInApproval);
    }

    [Theory(DisplayName = "결재 순서 — 결재 중인 휴직의 [취소]는 본인 줄이거나 처리할 수 있을 때만 보인다. 그 밖의 줄은 앞과 같다")]
    [InlineData("pending", true, false, "OTHER", false)]
    [InlineData("pending", true, false, null, false)]
    [InlineData("pending", true, false, "emp", true)]
    [InlineData("pending", true, true, "OTHER", true)]
    [InlineData("pending", false, false, "OTHER", true)]
    [InlineData("approved", false, false, "OTHER", true)]
    [InlineData("active", false, false, "EMP", false)]
    public void Absence_ShowsCancel(string status, bool inApproval, bool canProcess, string? me, bool expected)
    {
        Assert.Equal(expected, new AbsenceModel { EmployeeId = "EMP", Status = status, InApproval = inApproval, CanProcess = canProcess }.ShowCancel(me));
        // 결재를 올린 분도 본인과 같다
        Assert.Equal(expected, new AbsenceModel { EmployeeId = "SOMEONE", ApprovalRequesterId = "EMP", Status = status, InApproval = inApproval, CanProcess = canProcess }.ShowCancel(me));
        Assert.Contains("@if (context.ShowCancel(_myEmployeeId))", TestSource.Read("src", "HitPan.Web", "Pages", "HR", "AbsencePage.razor"), StringComparison.Ordinal);
    }

    [Theory(DisplayName = "휴직 신청 고치기 — 결재 중인 줄에는 [수정]이 없다. 그 밖의 줄은 앞과 같다")]
    [InlineData("pending", true, false)]
    [InlineData("pending", false, true)]
    [InlineData("draft", false, true)]
    [InlineData("rejected", false, true)]
    [InlineData("approved", false, false)]
    [InlineData("cancelled", false, false)]
    public void Absence_ShowsEdit(string status, bool inApproval, bool expected)
    {
        Assert.Equal(expected, new AbsenceModel { Status = status, InApproval = inApproval }.CanEdit);
        Assert.Equal(expected, new AbsenceModel { Status = status, InApproval = inApproval, CanProcess = true }.CanEdit);   // 대표도 같다
        Assert.Contains("@if (context.CanEdit)", TestSource.Read("src", "HitPan.Web", "Pages", "HR", "AbsencePage.razor"), StringComparison.Ordinal);
    }

    [Fact(DisplayName = "결재 순서 — 서버가 준 「결재 중」 · 「처리할 수 있음」이 화면까지 온다")]
    public void Rest_ReadsFromServer()
    {
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        T Read<T>(object dto) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(dto, web), web)!;

        var leave = Read<LeaveRequestModel>(new LeaveRequestListDto { InApproval = true, CanProcess = true });
        var absence = Read<AbsenceModel>(new HitPan.Application.DTOs.Leave.AbsenceDto { InApproval = true, CanProcess = true, ApprovalRequesterId = "R" });
        var overtime = Read<OvertimeModel>(new OvertimeDto { InApproval = true, CanProcess = true });
        var expense = Read<ExpenseModel>(new HitPan.Application.DTOs.Approval.ExpenseDto { InApproval = true, CanProcess = true });
        Assert.Equal((true, true), (leave.InApproval, leave.CanProcess));
        Assert.Equal((true, true, "R"), (absence.InApproval, absence.CanProcess, absence.ApprovalRequesterId));
        Assert.Equal((true, true), (overtime.InApproval, overtime.CanProcess));
        Assert.Equal((true, true), (expense.InApproval, expense.CanProcess));
    }

    [Fact(DisplayName = "결재 순서 — 화면 다섯 곳이 서버가 준 값으로 「결재 중」을 그린다")]
    public void Rest_PagesUseServerValue()
    {
        static string Page(params string[] parts) => TestSource.Read(["src", "HitPan.Web", "Pages", .. parts]);
        foreach (var page in new[] { "HrLeavePage.razor", "AbsencePage.razor", "HrOvertimePage.razor" })
            Assert.Contains("if (context.ShowInApproval)", Page("HR", page), StringComparison.Ordinal);
        Assert.Contains("if (SelectedPendingLeave?.ShowInApproval == true)", Page("Settings", "EmployeePage.razor"), StringComparison.Ordinal);
        Assert.Contains("context.ShowInApproval(context.CanProcess)", Page("Finance", "ExpensesPage.razor"), StringComparison.Ordinal);
    }

    [Theory(DisplayName = "결재 순서 — 연차 승인 · 반려가 막힌 까닭이 화면에 그대로 나온다")]
    [InlineData("{\"message\":\"까닭\"}", "까닭")]
    [InlineData("{\"error\":\"이미 처리됨\"}", "이미 처리됨")]
    public async Task Leave_ReasonReachesScreen(string body, string expected)
    {
        var svc = new HitPan.Web.Services.LeaveRequestService(new HttpClient(new ActorReply(body)) { BaseAddress = new Uri("http://test/") });
        Assert.Equal((false, (string?)expected), await svc.ApproveAsync("R"));
        Assert.Equal((false, (string?)expected), await svc.RejectAsync("R", "까닭"));
    }
}
