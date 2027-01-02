using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HitPan.Web.Helpers;
using HitPan.Web.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>결함 35 — 발주서 화면의 [매입전환]이 서버가 준 까닭을 보이고, 다 받은 발주에서만 막히는지.</summary>
public sealed class PurchaseConvertScreenGateTests
{
    [Fact(DisplayName = "결함 35 전환이 거절되면 서버의 까닭만 온다 — 괄호나 영어 이름표가 섞이지 않음")]
    public async Task Rejected_ReasonIsReadable()
    {
        const string reason = "저장만 한 매입(매-20261228-001)이 있습니다. 먼저 확정하거나 지우세요.";
        using var http = new HttpClient(new Reply(System.Text.Json.JsonSerializer.Serialize(new { message = reason }))) { BaseAddress = new Uri("http://t/") };
        var (result, error) = await new DeliveryService(http, NullLogger<DeliveryService>.Instance).ConvertOrderToReceiptWithErrorAsync("p1");
        Assert.Null(result);
        Assert.Equal(reason, error);
    }

    [Fact(DisplayName = "결함 35 발주서 화면은 까닭을 버리지 않는 함수를 부르고 그 까닭을 알림에 넣는다")]
    public void Page_ShowsReason()
    {
        var page = TestSource.Read("src", "HitPan.Web", "Pages", "Purchase", "PurchaseOrderPage.razor.cs");
        Assert.Matches(@"var id = _draft\.Id;[\s\S]*ConvertOrderToReceiptWithErrorAsync\(id\)", page);   // 창 앞에서 적어 둔 번호를 보낸다
        Assert.Contains("매입명세서로 전환하지 못했습니다. {error}", page);
        Assert.DoesNotContain("ConvertOrderToReceiptAsync(", page);
        Assert.Contains("StatusLabel.PurchaseOrderPageStatus(detail.Status)", page);
    }

    [Theory(DisplayName = "끊기거나 중간에서 답이 끊기면 — 영어 글 대신 매입 목록부터 보라는 한글(D3g 검증 권고 3)")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Broken_AsksToCheckList(bool throws)
    {
        using var http = new HttpClient(new Broken(throws)) { BaseAddress = new Uri("http://t/") };
        var service = new DeliveryService(http, NullLogger<DeliveryService>.Instance);
        Assert.Equal((null, ApiErrorText.ConvertUnknownText), await service.ConvertOrderToReceiptWithErrorAsync("p1"));
        Assert.Equal((false, ApiErrorText.DeleteUnknownText), await service.DeletePurchaseOrderAsync("p1"));
    }

    [Fact(DisplayName = "발주 목록의 일괄 전환이 안 되면 안쪽 번호표가 아니라 발주 번호로 모두 알리고, 발주 화면은 예외 글을 보이지 않음(D3g 검증 권고 3)")]
    public void List_ShowsOrderNumber()
    {
        var list = TestSource.Read("src", "HitPan.Web", "Components", "Purchase", "PurchaseOrderList.razor.cs");
        Assert.Contains("failures.Add($\"발주 {order.PoNo}: ", list);
        Assert.Contains("ApiErrorText.Few(failures)", list);
        Assert.DoesNotContain("{poId}:", list);
        Assert.DoesNotContain("ex.Message", TestSource.Read("src", "HitPan.Web", "Pages", "Purchase", "PurchaseOrderPage.razor.cs"));
    }

    [Theory(DisplayName = "결함 35 다 받은 발주(received)만 전환 단추가 막히고, 일부만 받은 발주는 눌린다")]
    [InlineData("received", "Closed")]
    [InlineData("partial", "Partial")]
    [InlineData("draft", "Draft")]
    [InlineData("cancelled", "Cancelled")]
    [InlineData(null, "Draft")]
    public void PageStatus_FollowsServerWords(string? server, string page)
        => Assert.Equal(page, StatusLabel.PurchaseOrderPageStatus(server));

    [Theory(DisplayName = "결함 45 지우기를 거절하는 글이 [ ]로 가리키는 단추가 그 화면에 정말 있다")]
    [InlineData("ReceiptBookedMessage", "PurchaseReceiptPage.razor")]
    [InlineData("ReturnBookedHint", "ReturnPage.razor")]
    public void GuidedButton_ExistsOnScreen(string message, string page)
    {
        var service = TestSource.Read("src", "HitPan.Application", "Services", "PurchaseService.cs");
        var button = System.Text.RegularExpressions.Regex.Match(service, $@"const string {message} = ""[^""]*\[([^\]]+)\]");
        Assert.True(button.Success, $"{message} 에 [단추] 안내가 없다.");
        Assert.Contains($">{button.Groups[1].Value}</MudButton>", TestSource.Read("src", "HitPan.Web", "Pages", "Purchase", page));
    }

    private sealed class Broken(bool throws) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => throws
            ? Task.FromException<HttpResponseMessage>(new HttpRequestException("No such host is known"))
            : Task.FromResult(new HttpResponseMessage(HttpStatusCode.GatewayTimeout) { Content = new StringContent("<html>timeout</html>") });
    }

    private sealed class Reply(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }
}
