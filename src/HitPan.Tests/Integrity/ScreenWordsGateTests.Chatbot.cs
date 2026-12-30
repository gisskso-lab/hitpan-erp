using HitPan.Web.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>결함 96 — 챗봇 초안 승인이 안 된 까닭.</summary>
public sealed partial class ScreenWordsGateTests
{
    private static Task<(string? Done, string? Error)> ApproveAsync(int status, string body) =>
        new ChatbotService(Http(status, body), NullLogger<ChatbotService>.Instance).ApproveActionAsync("sales-delivery-draft", "D1");

    [Theory(DisplayName = "챗봇 초안 승인 🔴 안 된 까닭을 그대로 알린다 — 권한 · 서버가 말한 까닭 · 끊겨서 모를 때")]
    [InlineData(403, "{\"message\":\"「거래명세서」를 수정할 권한이 없습니다.\"}", "「거래명세서」를 수정할 권한이 없습니다.")]
    [InlineData(403, "", ApiErrorText.ForbiddenText)]
    [InlineData(400, "{\"error\":\"승인할 초안 정보가 없습니다.\"}", "승인할 초안 정보가 없습니다.")]
    [InlineData(200, "{\"succeeded\":false,\"message\":\"재고가 모자랍니다.\"}", "재고가 모자랍니다.")]
    [InlineData(504, "<html></html>", ApiErrorText.ConfirmUnknownText)]
    [InlineData(0, "", ApiErrorText.ConfirmUnknownText)]
    [InlineData(200, "{", ApiErrorText.ConfirmUnknownText)]
    [InlineData(530, "error code: 530", ApiErrorText.ServerUnreachableText)]
    public async Task 챗봇_승인_까닭(int status, string body, string reason) => Assert.Equal((null, reason), await ApproveAsync(status, body));

    [Fact(DisplayName = "챗봇 초안 승인 — 되면 서버의 글, 화면은 돌려받은 까닭을 띄운다")]
    public async Task 챗봇_승인_화면()
    {
        Assert.Equal(("거래명세서 확정 완료", null), await ApproveAsync(200, "{\"succeeded\":true,\"message\":\"거래명세서 확정 완료\"}"));
        var bar = Web("Layout", "ChatbotBar.razor");
        Assert.DoesNotContain("확정 처리에 실패했어요. 잠시 후", bar, StringComparison.Ordinal);
        Assert.Matches(@"var \(message, error\) = await Chat\.ApproveActionAsync\(", bar);
        Assert.Contains("Snack.Add(error ?? ApiErrorText.ConfirmUnknownText, Severity.Error);", bar, StringComparison.Ordinal);
    }

    [Theory(DisplayName = "챗봇 초안 승인 서버 — 한글 까닭은 그대로, 영어 오류는 화면에 내보내지 않는다")]
    [InlineData("재고가 모자랍니다.", "재고가 모자랍니다.")]
    [InlineData("Duplicate entry 'x' for key 'PRIMARY'", "확정하지 못했습니다. 거래명세서를 열어 확정 전인지 먼저 확인해 주세요.")]
    public void 챗봇_서버_까닭(string thrown, string shown) =>
        Assert.Equal(shown, HitPan.Application.Services.ChatbotService.ApproveFailText(new InvalidOperationException(thrown)));
}
