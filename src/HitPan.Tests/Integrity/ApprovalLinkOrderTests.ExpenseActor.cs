using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HitPan.API.Middleware;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

// D9 3번 — 경비 승인 권한 확인. DB 없이 도는 쪽. 진짜 DB 는 ApprovalLinkDbTests.ExpenseActor.cs
public sealed partial class ApprovalLinkOrderTests
{
    /// <summary>경비를 올린 사원이 <paramref name="by"/> 인 두 단계 결재 문서.</summary>
    private static Func<string, DataTable?> ExpenseBy(string by, int seq = 2) => sql =>
        sql.Contains("SELECT employee_id FROM hr_expense_requests", StringComparison.Ordinal) ? Row(("e", by)) : ExpenseDoc(seq)(sql);

    private static FinanceService FinanceOn(ScriptDb db) => new(db, Mock.Of<IAuditService>(), Mock.Of<INotificationService>());

    [Theory(DisplayName = "경비 승인 권한 확인 — 회계 화면")]
    [InlineData("E", "E", false)]
    [InlineData("E", "e", false)]        // 사원 번호는 대소문자를 가리지 않는다
    [InlineData("E", "OTHER", true)]
    [InlineData("OWNER", "OWNER", true)]
    [InlineData("E", null, true)]        // 사원과 이어지지 않은 계정
    public async Task ExpenseActor_Finance(string by, string? actor, bool ok)
    {
        var db = new ScriptDb(ExpenseBy(by));
        var ex = await Record.ExceptionAsync(() => FinanceOn(db).ApproveExpenseAsync("R", "T", "approved", default, actor, "누른 사람"));
        AssertActorResult(db, ex, ok);
    }

    [Theory(DisplayName = "경비 승인 권한 확인 — 결재관리")]
    [InlineData("BOSS", 2, "approved", false)]
    [InlineData("boss", 2, "approved", false)]
    [InlineData("BOSS", 1, "approved", true)]    // 중간 단계는 경비를 승인하지 않는다
    [InlineData("BOSS", 2, "rejected", true)]
    [InlineData("E", 2, "approved", true)]
    public async Task ExpenseActor_Approval(string by, int seq, string action, bool ok)
    {
        var db = new ScriptDb(ExpenseBy(by, seq));
        var ex = await Record.ExceptionAsync(() => new ApprovalService(db, Mock.Of<IAuditService>())
            .ProcessAsync("A", new ProcessApprovalRequest { Action = action, Comment = "까닭" }, "T", "BOSS", "부장"));
        AssertActorResult(db, ex, ok);
    }

    [Fact(DisplayName = "경비 승인 권한 확인 — 회계 화면 반려")]
    public async Task ExpenseActor_Finance_Reject()
    {
        var db = new ScriptDb(ExpenseBy("E"));
        await FinanceOn(db).ApproveExpenseAsync("R", "T", "rejected", default, "E", "직원", "잘못 올림");
        Assert.Equal((1, 0), (db.Commits, db.Rollbacks));
    }

    private static void AssertActorResult(ScriptDb db, Exception? ex, bool ok)
    {
        if (ok)
        {
            Assert.Null(ex);
            Assert.Equal((1, 0), (db.Commits, db.Rollbacks));
            return;
        }
        Assert.Equal(ExpenseApproverGuard.RefusedMessage, Assert.IsType<InvalidOperationException>(ex).Message);
        Assert.Equal((0, 1), (db.Commits, db.Rollbacks));
        // 경비 표를 건드리기 전에 멈춘다.
        Assert.DoesNotContain(db.Writes, w => w.Sql.Contains("UPDATE hr_expense_requests", StringComparison.Ordinal)
            || w.Sql.Contains("UPDATE expenses", StringComparison.Ordinal) || w.Sql.Contains("journal", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "경비 승인 권한 확인 — 까닭이 회계 화면과 결재관리 화면에 그대로 나옴")]
    public async Task ExpenseActor_ReasonReachesScreens()
    {
        // 서버가 실제로 내보내는 응답을 만들어 화면 쪽 서비스에 준다.
        var http = new DefaultHttpContext();
        http.Response.Body = new MemoryStream();
        await new GlobalExceptionMiddleware(_ => FinanceOn(new ScriptDb(ExpenseBy("E"))).ApproveExpenseAsync("R", "T", "approved", default, "E", "직원"),
            NullLogger<GlobalExceptionMiddleware>.Instance).InvokeAsync(http);
        Assert.Equal(400, http.Response.StatusCode);
        var body = Encoding.UTF8.GetString(((MemoryStream)http.Response.Body).ToArray());
        HttpClient Client() => new(new ActorReply(body)) { BaseAddress = new Uri("http://test/") };

        Assert.Equal((false, (string?)ExpenseApproverGuard.RefusedMessage),
            await new HitPan.Web.Services.FinanceClientService(Client()).ProcessExpenseDetailedAsync("R", "approved"));
        var approval = await new HitPan.Web.Services.ApprovalService(Client(), NullLogger<HitPan.Web.Services.ApprovalService>.Instance)
            .ProcessDetailedAsync("A", "approved");
        Assert.False(approval.Ok);
        Assert.Equal(ExpenseApproverGuard.RefusedMessage, approval.Error);
    }

    private sealed class ActorReply(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }
}
