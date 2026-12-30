using HitPan.API.Controllers;
using HitPan.API.Services;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결함 22 — 결재관리에서 처리했을 때 신청자에게 메시지가 언제 가는지. DB 없이 돈다. 업무 화면까지는 ApprovalLinkDbTests.ResultMessage.cs</summary>
public sealed class ApprovalResultMessageTests
{
    [Theory(DisplayName = "결함 22 🔴 결재관리 — 중간 승인은 신청자 메시지 0, 최종 승인과 반려는 1. 직권도 같다")]
    [InlineData("approved", false, 0)]
    [InlineData("approved", true, 1)]
    [InlineData("rejected", false, 1)]
    public async Task OnlyWhenDecided(string action, bool final, int messages)
    {
        foreach (var byOverride in new[] { false, true })
        {
            var (approval, chat, log) = Mocks(action, final);
            var request = new ProcessApprovalRequest { Action = action };
            var sut = Controller(approval, chat);
            var notifier = new ApprovalResultNotifier(approval.Object, chat.Object, log.Object);
            Assert.IsType<OkObjectResult>(byOverride ? await sut.ProcessOverride("A", request, notifier, default) : await sut.Process("A", request, notifier, default));

            var word = action == "approved" ? "승인" : "반려";
            chat.Verify(c => c.SendApprovalMessageAsync("T", "BOSS", "REQ", $"\"경비\" 가 {word}되었습니다.\n클릭하시면 경비 결재와 연결됩니다.",
                "approval_sent", "A", "경비", It.IsAny<CancellationToken>()), Times.Exactly(messages));
            chat.VerifyNoOtherCalls();
        }
    }

    [Fact(DisplayName = "결함 22 🔴 메시지가 실패해도 승인은 그대로이고 경고 기록이 남는다")]
    public async Task SendFails_StillOk()
    {
        var (approval, chat, log) = Mocks("approved", final: true);
        chat.Setup(c => c.SendApprovalMessageAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new TimeoutException("끊김"));
        Assert.IsType<OkObjectResult>(await Controller(approval, chat).Process("A", new ProcessApprovalRequest { Action = "approved" },
            new ApprovalResultNotifier(approval.Object, chat.Object, log.Object), default));
        log.Verify(l => l.Log(LogLevel.Warning, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<TimeoutException>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    [Fact(DisplayName = "결과 메시지 🔴 저장한 뒤 누른 사람의 연결이 끊겨도 메시지는 간다")]
    public async Task RequestCancelledAfterSave_StillSends()
    {
        var (approval, chat, log) = Mocks("approved", final: true);
        using var request = new CancellationTokenSource();
        approval.Setup(a => a.ProcessAsync("A", It.IsAny<ProcessApprovalRequest>(), "T", "BOSS", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback(request.Cancel).ReturnsAsync(new ProcessApprovalResult { IsFinalApproved = true, DocType = "expense", RefId = "R" });
        // 취소된 표를 받으면 실제 DB 처럼 그 자리에서 멈춘다.
        approval.Setup(a => a.GetResultTargetAsync("T", "expense", "R", It.IsAny<CancellationToken>()))
            .Returns((string _, string _, string _, CancellationToken ct) => { ct.ThrowIfCancellationRequested(); return Task.FromResult<ApprovalResultTarget?>(new("A", "REQ", "경비")); });

        await Controller(approval, chat).Process("A", new ProcessApprovalRequest { Action = "approved" },
            new ApprovalResultNotifier(approval.Object, chat.Object, log.Object), request.Token);
        chat.Verify(c => c.SendApprovalMessageAsync("T", "BOSS", "REQ", It.IsAny<string>(), It.IsAny<string>(), "A", "경비",
            It.Is<CancellationToken>(ct => !ct.IsCancellationRequested)), Times.Once);
    }

    [Fact(DisplayName = "결함 22 승인 자체가 안 되면 메시지를 보내지 않는다")]
    public async Task ProcessFails_NoMessage()
    {
        var (approval, chat, log) = Mocks("approved", final: true);
        approval.Setup(a => a.ProcessAsync("A", It.IsAny<ProcessApprovalRequest>(), "T", "BOSS", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("이미 처리된 결재입니다."));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Controller(approval, chat).Process("A", new ProcessApprovalRequest { Action = "approved" },
            new ApprovalResultNotifier(approval.Object, chat.Object, log.Object), default));
        chat.VerifyNoOtherCalls();
    }

    /// <summary>아무것도 안 보내는 알림. 메시지와 상관없는 시험이 쓴다.</summary>
    internal static ApprovalResultNotifier Silent() => new(Mock.Of<IApprovalService>(), Mock.Of<IChatService>(), NullLogger<ApprovalResultNotifier>.Instance);

    private static (Mock<IApprovalService>, Mock<IChatService>, Mock<ILogger<ApprovalResultNotifier>>) Mocks(string action, bool final)
    {
        var approval = new Mock<IApprovalService>();
        approval.Setup(a => a.ProcessAsync("A", It.IsAny<ProcessApprovalRequest>(), "T", "BOSS", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProcessApprovalResult { IsFinalApproved = action == "approved" && final, DocType = "expense", RefId = "R" });
        approval.Setup(a => a.GetResultTargetAsync("T", "expense", "R", It.IsAny<CancellationToken>())).ReturnsAsync(new ApprovalResultTarget("A", "REQ", "경비"));
        return (approval, new Mock<IChatService>(), new Mock<ILogger<ApprovalResultNotifier>>());
    }

    private static ApprovalController Controller(Mock<IApprovalService> approval, Mock<IChatService> chat)
    {
        var http = new DefaultHttpContext();
        (http.Items["TenantId"], http.Items["EmployeeId"], http.Items["UserName"]) = ("T", "BOSS", "부장");
        return new ApprovalController(approval.Object, chat.Object, NullLogger<ApprovalController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = http },
        };
    }
}
