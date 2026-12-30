using HitPan.Web.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>메일 · 팩스 설정 시험이 끊기거나 거절된 때의 글.</summary>
public sealed partial class ScreenWordsGateTests
{
    [Theory(DisplayName = "메일 · 팩스 설정 시험 🔴 끊기거나 거절돼도 영어가 아니라 한글 글이 나온다")]
    [InlineData(0, "", ApiErrorText.ServerUnreachableText)]
    [InlineData(504, "<html>Gateway</html>", ApiErrorText.ServerUnreachableText)]
    [InlineData(200, "{", ApiErrorText.ServerUnreachableText)]
    [InlineData(403, "", ApiErrorText.ForbiddenText)]
    [InlineData(500, "{\"error\":\"서버 오류가 발생했습니다.\"}", "서버 오류가 발생했습니다.")]
    public async Task 설정_시험(int status, string body, string reason)
    {
        var mail = await new EmailClientService(Http(status, body)).TestSmtpAsync();
        var fax = await new FaxClientService(Http(status, body)).TestConnectionAsync();
        Assert.Equal((false, reason), (mail.Success, mail.Error));
        Assert.Equal((false, reason), (fax.Success, fax.Error));
    }
}
