using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261231 — 결재 결과 메시지의 단추가 여는 곳(DB 없이 도는 쪽).</summary>
public sealed partial class ApprovalLinkOrderTests
{
    [Theory(DisplayName = "결과 메시지 🔴 단추는 신청자의 「내가 보낸 결재」를 열고, 결재 요청 메시지의 단추는 그대로 「결재 대기」를 연다")]
    [InlineData("HR", "ChatPage.razor")]
    [InlineData("../Layout", "ChatPopup.razor")]
    public void ResultButton_OpensSentBox(string folder, string file)
    {
        var page = ScreenText(folder, file);
        Assert.Contains("\"approval_sent\" => \"/approval/sent\"", page, StringComparison.Ordinal);
        Assert.Contains("\"approval\" => \"/approval/pending\"", page, StringComparison.Ordinal);
    }
}
