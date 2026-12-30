using System.Net;
using HitPan.Web.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261231 — 휴직 화면의 반려 사유(DB 없이 도는 쪽).</summary>
public sealed partial class ApprovalLinkOrderTests
{
    [Fact(DisplayName = "휴직 반려 사유 — 휴직 화면은 사유를 적어야 반려하고, 고정 글이 아니라 적은 글을 보낸다")]
    public async Task AbsencePage_AsksRejectReason()
    {
        var page = ScreenText("HR", "AbsencePage.razor");
        Assert.DoesNotContain("관리자 반려", page, StringComparison.Ordinal);
        Assert.Contains("if (string.IsNullOrWhiteSpace(_rejectReason))", page, StringComparison.Ordinal);
        Assert.Contains("AbsenceSvc.RejectAsync(_rejectTarget.AbsenceId, _rejectReason.Trim())", page, StringComparison.Ordinal);
        Assert.Contains("MaxLength=\"200\"", page, StringComparison.Ordinal);
        Assert.Contains("반려: @context.RejectReason", page, StringComparison.Ordinal);

        var sent = new SaveReply(HttpStatusCode.OK, "{}");
        await new AbsenceService(new HttpClient(sent) { BaseAddress = new Uri("http://test/") }, Microsoft.Extensions.Logging.Abstractions.NullLogger<AbsenceService>.Instance).RejectAsync("A", "기간을 다시");
        Assert.Contains("기간을 다시", System.Text.RegularExpressions.Regex.Unescape(sent.Sent!), StringComparison.Ordinal);
    }
}
