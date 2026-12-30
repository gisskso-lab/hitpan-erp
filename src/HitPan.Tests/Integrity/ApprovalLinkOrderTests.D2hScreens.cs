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

    [Theory(DisplayName = "결함 23 결재관리의 수 칸 — 연차는 일, 초과근무는 시간, 경비와 급여는 원, 나머지는 「-」")]
    [InlineData("leave", "1", "일수", "1일")]
    [InlineData("leave", "0.5", "일수", "0.5일")]
    [InlineData("overtime", "3", "시간", "3시간")]
    [InlineData("overtime", "2.5", "시간", "2.5시간")]
    [InlineData("expense", "11000", "금액", "11,000원")]
    [InlineData("payslip", "3100000", "금액", "3,100,000원")]
    [InlineData("absence", "0", "금액", "-")]
    [InlineData("report_daily", "0", "금액", "-")]
    [InlineData("attendance_closing", "0", "금액", "-")]
    public void ApprovalAmount_HasUnit(string docType, string amount, string name, string text)
    {
        var doc = new ApprovalDocumentModel { DocType = docType, Amount = decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture) };
        Assert.Equal((name, text), (doc.AmountName, doc.AmountText));

        var page = ScreenText("Approval", "ApprovalManagePage.razor");
        Assert.Contains("@context.AmountText</MudTd>", page, StringComparison.Ordinal);
        Assert.Contains("@_detail.Document.AmountText</MudText>", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Amount.ToString(", page, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "결함 26 경비 화면은 반려 사유를 보이고, 회계 화면은 사유를 적어야 반려한다")]
    public async Task RejectReason_OnScreens()
    {
        Assert.Contains("반려: @context.RejectReason", ScreenText("HR", "HrExpenseRequestPage.razor"), StringComparison.Ordinal);
        var page = ScreenText("Finance", "ExpensesPage.razor");
        Assert.Contains("if (action == \"rejected\" && string.IsNullOrWhiteSpace(reason))", page, StringComparison.Ordinal);
        Assert.Contains("ProcessExpenseDetailedAsync(id, action, reason)", page, StringComparison.Ordinal);

        var sent = new SaveReply(HttpStatusCode.OK, "{}");
        await new FinanceClientService(new HttpClient(sent) { BaseAddress = new Uri("http://test/") }).ProcessExpenseDetailedAsync("R", "rejected", "영수증 없음");
        Assert.Equal("영수증 없음", System.Text.Json.JsonDocument.Parse(sent.Sent!).RootElement.GetProperty("reason").GetString());
    }

    [Fact(DisplayName = "결함 28 결재 설정에서 위임결재자를 지울 수 있고, 지우면 기간도 비워진다")]
    public void Delegate_CanBeCleared()
    {
        var line = new ApprovalLineItemModel { ApproverId = "A", ApproverName = "대표", DelegateId = "D", DelegateName = "부장", DelegateStart = Day, DelegateEnd = Day };
        line.ClearDelegate();
        Assert.Equal((null, null, null, null, "A"), (line.DelegateId, line.DelegateName, line.DelegateStart, line.DelegateEnd, line.ApproverId));

        var page = ScreenText("Settings", "ApprovalSettingsPage.razor");
        Assert.Contains("OnDelegateChanged(context, e))\" Clearable=\"true\"", page, StringComparison.Ordinal);
        Assert.Contains("line.ClearDelegate();\r\n            RecomputePermissionLost();".Replace("\r\n", page.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n"), page, StringComparison.Ordinal);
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
        /// <summary>화면이 보낸 글.</summary>
        public string? Sent { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Sent = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return status is { } code
                ? new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") }
                : throw new HttpRequestException("끊김");
        }
    }
}
