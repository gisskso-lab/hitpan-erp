using System.Net;
using System.Text;
using HitPan.Web.Models;
using HitPan.Web.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결재 이음 나머지(결함 19 · 23 · 26 · 28) — DB 없이 도는 화면 쪽. 진짜 DB 는 ApprovalLinkDbTests 의 같은 결함 파일.</summary>
public sealed partial class ApprovalLinkOrderTests
{
    [Fact(DisplayName = "결함 19 결재선 저장이 안 되면 서버가 준 까닭을 그대로, 끊기면 연결을 확인하라고 알린다")]
    public async Task SaveLines_ReasonReachesScreen()
    {
        const string why = "진행 중인 결재가 1건 있어 결재선을 변경할 수 없습니다. 모든 결재가 완료·반려된 뒤 변경하세요.";
        Assert.Equal(why, await Save(new SaveReply(HttpStatusCode.BadRequest, System.Text.Json.JsonSerializer.Serialize(new { error = why }))));
        Assert.Null(await Save(new SaveReply(HttpStatusCode.OK, "{}")));
        Assert.Equal(ApiErrorText.SaveConnectionText, await Save(new SaveReply(null, "")));

        var page = ScreenText("Settings", "ApprovalSettingsPage.razor");
        Assert.Contains("else Snackbar.Add(error, Severity.Error);", page, StringComparison.Ordinal);
        Assert.DoesNotContain("\"저장 실패\"", page, StringComparison.Ordinal);

        static Task<string?> Save(HttpMessageHandler reply)
            => new ApprovalService(new HttpClient(reply) { BaseAddress = new Uri("http://test/") }, NullLogger<ApprovalService>.Instance)
                .SaveLinesAsync(new SaveApprovalLinesModel { DocType = "expense" });
    }

    private static string ScreenText(params string[] page)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "src", "HitPan.sln"))) root = root.Parent;
        return File.ReadAllText(Path.Combine([root!.FullName, "src", "HitPan.Web", "Pages", .. page]));
    }

    /// <summary>정해 준 답만 하는 서버. 상태가 없으면 연결이 끊긴 것이다.</summary>
    private sealed class SaveReply(HttpStatusCode? status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => status is { } code
                ? Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") })
                : throw new HttpRequestException("끊김");
    }
}
