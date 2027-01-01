using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HitPan.Web.Models;
using HitPan.Web.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 — 판매 · 반품에서 답이 끊기면 영어 글 대신 「됐는지 확인하지 못했습니다」 한글이 보이는지. DB 를 쓰지 않는다.</summary>
public sealed class BrokenAnswerTextGateTests
{
    public static TheoryData<string, string> Calls => new()
    {
        { "판매전환", ApiErrorText.ConvertDeliveryUnknownText },
        { "반품전환", ApiErrorText.ConvertReturnUnknownText },
        { "판매확정", ApiErrorText.ConfirmUnknownText },
        { "판매 일괄 확정", ApiErrorText.ConfirmUnknownText },
        { "매입반품 확정", ApiErrorText.ConfirmUnknownText },
        { "판매반품 확정", ApiErrorText.ConfirmUnknownText },
        { "매출취소", ApiErrorText.CancelUnknownText },
        { "매입반품 취소", ApiErrorText.CancelUnknownText },
        { "판매반품 취소", ApiErrorText.CancelUnknownText },
        { "수주 삭제", ApiErrorText.DeleteUnknownText },
        { "거래명세서 삭제", ApiErrorText.DeleteUnknownText },
        { "매입 삭제", ApiErrorText.DeleteUnknownText },
        { "매입반품 삭제", ApiErrorText.DeleteUnknownText },
        { "판매반품 삭제", ApiErrorText.DeleteUnknownText },
        { "자동발주", ApiErrorText.AutoOrderUnknownText },
        { "알림 발주", ApiErrorText.AutoOrderUnknownText },
        { "재고 이송", ApiErrorText.TransferUnknownText },
        { "메일 보내기", ApiErrorText.SendUnknownText },
        { "팩스 보내기", ApiErrorText.SendUnknownText },
    };

    private static async Task<string?> AskAsync(string what, HttpMessageHandler answer)
    {
        using var http = new HttpClient(answer) { BaseAddress = new Uri("http://t/") };
        var s = new DeliveryService(http, NullLogger<DeliveryService>.Instance);
        switch (what)
        {
            case "판매전환": return (await s.ConvertOrderToDeliveryWithErrorAsync("x")).Error;
            case "반품전환": return (await s.ConvertReceiptToReturnAsync("x")).ErrorMessage;
            case "판매확정": return (await Assert.ThrowsAsync<InvalidOperationException>(() => s.ConfirmAsync(new DeliveryDraftModel { Id = "x" }))).Message;
            case "판매 일괄 확정": return Assert.Single((await s.BulkConfirmAsync(new[] { "x" })).Failed).Reason;
            case "매입반품 확정": return (await s.ConfirmPurchaseReturnAsync("x")).ErrorMessage;
            case "판매반품 확정": return (await s.ConfirmSalesReturnAsync("x")).ErrorMessage;
            case "매출취소": return (await s.CancelConfirmedAsync("x")).ErrorMessage;
            case "매입반품 취소": return (await s.CancelPurchaseReturnAsync("x")).ErrorMessage;
            case "판매반품 취소": return (await s.CancelSalesReturnAsync("x")).ErrorMessage;
            case "수주 삭제": return (await s.DeleteSalesOrderAsync("x")).Error;
            case "거래명세서 삭제": return (await s.DeleteWithMessageAsync("x")).Error;
            case "매입 삭제": return (await s.DeletePurchaseReceiptAsync("x")).Error;
            case "매입반품 삭제": return (await s.DeletePurchaseReturnAsync("x")).Error;
            case "판매반품 삭제": return (await s.DeleteSalesReturnAsync("x")).Error;
            case "자동발주": return Assert.Single(await s.CreateAutoOrdersAsync(new List<AutoOrderCandidateModel>())).Reason;
            case "알림 발주": return (await new BomService(http).OrderAlertAsync("x"))?.FailReason;
            case "재고 이송": return await new StockTransferApi(http, NullLogger.Instance).SendAsync(new { ItemId = "x" });
            case "메일 보내기": return (await new EmailClientService(http).SendDocumentAsync(new())).Error;
            case "팩스 보내기": return (await new FaxClientService(http).SendDocumentAsync(new())).Error;
            default: throw new ArgumentOutOfRangeException(nameof(what), what, null);
        }
    }

    [Theory(DisplayName = "끊기거나(예외 · 시간 넘김) 중간에서 답이 끊기면(504) — 됐는지 모른다는 한글. 서버가 거절하면 그 까닭만")]
    [MemberData(nameof(Calls))]
    public async Task Broken_SaysUnknown(string what, string unknown)
    {
        Assert.Equal(unknown, await AskAsync(what, new Answer(broken: new HttpRequestException("No such host is known"))));
        Assert.Equal(unknown, await AskAsync(what, new Answer(broken: new TaskCanceledException("The request was canceled"))));
        Assert.Equal(unknown, await AskAsync(what, new Answer(HttpStatusCode.GatewayTimeout, "<html>timeout</html>")));

        const string reason = "마감된 달(2026-11)의 전표입니다.";
        var said = await AskAsync(what, new Answer(HttpStatusCode.BadRequest, System.Text.Json.JsonSerializer.Serialize(new { message = reason })));
        Assert.Equal(what == "판매확정" ? $"거래명세서를 확정하지 못했습니다. {reason}" : reason, said);
    }

    [Fact(DisplayName = "자동발주의 답이 끊기면 알림이 「발주하지 못했습니다」라고 하지 않는다. 거절이면 앞과 같이 말한다")]
    public void AutoOrderNotice_UnknownIsNotFailed()
    {
        static string One(string reason, int count = 1) => Assert.Single(AutoOrderPrompt.ResultNotices(
            Enumerable.Repeat(new AutoOrderResultModel { Reason = reason }, count).ToList(), autoReceive: true)).Text;
        Assert.Equal(ApiErrorText.AutoOrderUnknownText, One(ApiErrorText.AutoOrderUnknownText));
        Assert.Equal("발주하지 못했습니다. 까닭", One("까닭"));
        Assert.Equal("발주하지 못했습니다(2건). 까닭", One("까닭", 2));
    }

    [Fact(DisplayName = "옮겼는지 · 보냈는지 모르는 글 앞에 「못 했습니다」를 붙이지 않는다 — 메일 · 팩스 창도 같은 자리를 쓴다")]
    public void SendNotice_UnknownIsNotFailed()
    {
        foreach (var text in new[] { ApiErrorText.TransferUnknownText, ApiErrorText.AutoOrderUnknownText, ApiErrorText.SendUnknownText })
            Assert.Equal(text, ApiErrorText.Notice("발송 실패:", text));
        Assert.Contains("ApiErrorText.Notice(\"발송 실패:\", result.Error)", Web("Components/Common/EmailSendDialog.razor"));
        Assert.Contains("ApiErrorText.Notice(\"팩스 발송 실패:\", result.Error)", Web("Components/Common/FaxSendDialog.razor"));
    }

    [Fact(DisplayName = "이송 화면 — 끊긴 뒤 이력을 다시 읽고, 이력을 못 읽으면 「없습니다」가 아니라 못 읽었다고 한다")]
    public void TransferScreen_HistoryNotReadIsNotEmpty()
    {
        var page = Web("Pages/Stock/StockTransferPage.razor");
        var send = page[page.IndexOf("private async Task TransferAsync()", StringComparison.Ordinal)..page.IndexOf("private async Task LoadRecentTransfersAsync()", StringComparison.Ordinal)];
        Assert.Contains("(_transferApi ??= new StockTransferApi(Http, LinkLog)).SendAsync(", send);
        Assert.Matches(@"if \(error == ApiErrorText\.TransferUnknownText\)\s*\{\s*await LoadRecentTransfersAsync\(\);", send);
        Assert.Contains("_historyFailed = true;", page);
        Assert.Contains("_historyFailed ? \"이송 이력을 불러오지 못했습니다.", page);
    }

    [Fact(DisplayName = "알림 띠 — 못 읽으면 0건으로 두지 않고 못 읽었다고 하며 [다시 읽기]를 둔다(상품마스터 · BOM)")]
    public void AlertScreens_NotReadIsNotZero()
    {
        foreach (var file in new[] { "Pages/Items.razor", "Pages/Bom.razor" })
        {
            var page = Web(file);
            Assert.DoesNotContain("GetAlertsAsync() ??", page);
            Assert.Contains("_alertsFailed = alerts is null;", page);
            Assert.Matches(@"@if \(_alertsFailed\)[\s\S]{0,600}재고 부족 알림을 불러오지 못했습니다\.[\s\S]{0,300}다시 읽기", page);
        }
    }

    [Fact(DisplayName = "알림 한 줄 — 됐는지 모르는 글 앞에는 「못 했습니다」를 붙이지 않고, 여러 건은 앞의 셋과 「외 N건」")]
    public void NoticeAndFew()
    {
        Assert.Equal(ApiErrorText.CancelUnknownText, ApiErrorText.Notice("취소하지 못했습니다.", ApiErrorText.CancelUnknownText));
        Assert.Equal("취소하지 못했습니다. 까닭", ApiErrorText.Notice("취소하지 못했습니다.", "까닭"));
        Assert.Equal("취소하지 못했습니다. 알 수 없는 오류", ApiErrorText.Notice("취소하지 못했습니다.", null));
        Assert.Equal("가 / 나 / 다", ApiErrorText.Few(new[] { "가", "나", "다" }));
        Assert.Equal("가 / 나 / 다 외 2건", ApiErrorText.Few(new[] { "가", "나", "다", "라", "마" }));
    }

    [Theory(DisplayName = "판매 · 반품 화면은 예외의 글이나 상태 숫자를 보이지 않는다")]
    [InlineData("Components/Sales/SalesOrderList.razor.cs")]
    [InlineData("Components/Sales/SalesListDialog.razor")]
    [InlineData("Pages/Sales/SalesOrderPage.razor.cs")]
    [InlineData("Pages/Sales/SalesReturnPage.razor.cs")]
    [InlineData("Pages/Purchase/ReturnPage.razor.cs")]
    [InlineData("Pages/Sales/DeliveryPage.razor")]
    [InlineData("Pages/Stock/StockTransferPage.razor")]
    public void Screens_NoRawText(string file)
    {
        var code = Web(file);
        // 거래명세서 화면의 하나는 DeliveryService.ConfirmAsync 가 이미 한글로 바꿔 던진 글이다.
        var shown = code.Split('\n').Where(l => l.Contains("ex.Message") && l.Contains("Snackbar")).ToList();
        if (file.EndsWith("DeliveryPage.razor")) Assert.Equal("Snackbar.Add(ex.Message, Severity.Error);", Assert.Single(shown).Trim());
        else Assert.Empty(shown);
        Assert.DoesNotContain("{resp.StatusCode}", code);
        Assert.DoesNotContain("HTTP {", code);
    }

    [Fact(DisplayName = "수주 목록의 일괄 전환이 안 되면 안쪽 번호표가 아니라 수주 번호로 알린다")]
    public void OrderList_ShowsOrderNumber()
    {
        var list = Web("Components/Sales/SalesOrderList.razor.cs");
        Assert.Contains("failures.Add($\"수주 {order.OrderNo}: ", list);
        Assert.Contains("ApiErrorText.Few(failures)", list);
        Assert.DoesNotContain("{orderId}:", list);
    }

    private static string Web(string file) => SourceText.StripComments(TestSource.Read(new[] { "src", "HitPan.Web" }.Concat(file.Split('/')).ToArray()));

    private sealed class Answer(HttpStatusCode status = HttpStatusCode.OK, string body = "", Exception? broken = null) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => broken is null
            ? Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") })
            : Task.FromException<HttpResponseMessage>(broken);
    }
}
