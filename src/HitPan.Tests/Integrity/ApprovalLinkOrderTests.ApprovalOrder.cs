using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using HitPan.API.Middleware;
using HitPan.Application.Services;
using HitPan.Web.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HitPan.Tests.Integrity;

// 경비 결재 순서 — DB 없이 도는 쪽. 진짜 DB 는 ApprovalLinkDbTests.ApprovalOrder.cs
public sealed partial class ApprovalLinkOrderTests
{
    private static ScriptDb InApprovalDb() => new(sql =>
        sql.Contains("SELECT status FROM approval_documents", StringComparison.Ordinal) ? Row(("status", "pending")) : ExpenseDoc(1)(sql));

    [Theory(DisplayName = "경비 결재 순서 — 결재 중이면 대표만 회계 화면에서 처리하고, 막을 때는 어느 표에도 손대지 않는다")]
    [InlineData("OTHER", "approved", false)]
    [InlineData("OTHER", "rejected", false)]
    [InlineData(null, "approved", false)]
    [InlineData("OWNER", "approved", true)]
    [InlineData("OWNER", "rejected", true)]
    public async Task InApproval_OnlyOwner(string? actor, string action, bool ok)
    {
        var db = InApprovalDb();
        var ex = await Record.ExceptionAsync(() => FinanceOn(db).ApproveExpenseAsync("R", "T", action, default, actor, "누른 사람", "까닭"));
        if (ok)
        {
            Assert.Null(ex);
            Assert.Equal((1, 0), (db.Commits, db.Rollbacks));
            return;
        }
        Assert.Equal(ExpenseApproverGuard.InApprovalMessage, Assert.IsType<InvalidOperationException>(ex).Message);
        Assert.Equal((0, 1), (db.Commits, db.Rollbacks));
        Assert.Empty(db.Writes);
    }

    [Fact(DisplayName = "경비 결재 순서 — 막은 까닭이 경비 화면에 그대로 나온다")]
    public async Task InApproval_ReasonReachesScreen()
    {
        var http = new DefaultHttpContext();
        http.Response.Body = new MemoryStream();
        await new GlobalExceptionMiddleware(_ => FinanceOn(InApprovalDb()).ApproveExpenseAsync("R", "T", "approved", default, "OTHER", "직원"),
            NullLogger<GlobalExceptionMiddleware>.Instance).InvokeAsync(http);
        Assert.Equal(400, http.Response.StatusCode);
        var body = Encoding.UTF8.GetString(((MemoryStream)http.Response.Body).ToArray());
        Assert.Equal((false, (string?)"결재가 진행 중인 경비입니다. 결재관리에서 결재선대로 처리해 주세요."),
            await new HitPan.Web.Services.FinanceClientService(new HttpClient(new ActorReply(body)) { BaseAddress = new Uri("http://test/") })
                .ProcessExpenseDetailedAsync("R", "approved"));
    }

    [Theory(DisplayName = "경비 결재 순서 — 결재 중인 줄은 직원에게 단추 대신 「결재 중」, 대표에게는 단추")]
    [InlineData("pending", true, false, true)]
    [InlineData("pending", true, true, false)]
    [InlineData("pending", false, false, false)]
    [InlineData("approved", true, false, false)]
    public void Screen_ShowsInApproval(string status, bool inApproval, bool isOwner, bool expected)
        => Assert.Equal(expected, new ExpenseModel { ApprovalStatus = status, InApproval = inApproval }.ShowInApproval(isOwner));

    [Fact(DisplayName = "경비 결재 순서 — 서버가 준 「결재 중」 값이 화면까지 온다")]
    public void Screen_ReadsInApproval()
    {
        var web = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        var json = System.Text.Json.JsonSerializer.Serialize(new HitPan.Application.DTOs.Approval.ExpenseDto { InApproval = true }, web);
        Assert.True(System.Text.Json.JsonSerializer.Deserialize<ExpenseModel>(json, web)!.InApproval);
    }

    [Fact(DisplayName = "결재선 마지막이 대표가 아니면 전결로 본다고 알리고, 대표면 아무 글도 없다")]
    public void FinalApprover_Notice()
    {
        Assert.Equal("마지막 결재자가 대표님이 아닙니다(현재: 김부장). 이대로 저장하면 전결로 보아 이 분의 결재로 끝나고 바로 반영됩니다.",
            new EmployeeListItemModel { EmpName = "김부장" }.FinalApproverNotice);
        Assert.Null(new EmployeeListItemModel { EmpName = "대표", IsParentAccount = true }.FinalApproverNotice);
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "src", "HitPan.sln"))) root = root.Parent;
        var page = File.ReadAllText(Path.Combine(root!.FullName, "src", "HitPan.Web", "Pages", "Settings", "ApprovalSettingsPage.razor"));
        Assert.Contains("return emp.FinalApproverNotice;", page, StringComparison.Ordinal);
        Assert.DoesNotContain("대표이사여야 합니다", page, StringComparison.Ordinal);
    }
}
