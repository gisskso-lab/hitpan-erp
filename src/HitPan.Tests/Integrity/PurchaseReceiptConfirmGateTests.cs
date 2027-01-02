using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HitPan.Web.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>결함 36 — 매입 화면과 목록의 [확정]이 되는지, 안 될 때 까닭이 보이는지, 확정 뒤 화면이 전표를 다시 읽는지. DB 를 쓰지 않는다.</summary>
public sealed class PurchaseReceiptConfirmGateTests
{
    private static async Task<(bool Success, string? Error, List<HttpRequestMessage> Seen)> ConfirmAsync(HttpStatusCode status, string body, Exception? broken = null)
    {
        var seen = new List<HttpRequestMessage>();
        using var http = new HttpClient(new Reply(status, body, broken, seen)) { BaseAddress = new Uri("http://t/") };
        var (ok, error) = await new DeliveryService(http, NullLogger<DeliveryService>.Instance).ConfirmPurchaseReceiptAsync("11111111-2222-3333-4444-555555555555");
        return (ok, error, seen);
    }

    [Fact(DisplayName = "결함 36 확정 요청의 열쇠는 한 번만 붙고 서버가 받는 길이(64자) 안이다")]
    public async Task Key_Once()
    {
        var (ok, _, seen) = await ConfirmAsync(HttpStatusCode.OK, "");
        Assert.True(ok);
        var sent = Assert.Single(seen);
        Assert.Equal("http://t/api/purchase/receipts/11111111-2222-3333-4444-555555555555/confirm", sent.RequestUri!.ToString());
        // 서버는 요청 머리와 본문 머리의 같은 이름을 이어 붙여 읽는다.
        var keys = sent.Headers.Concat(sent.Content!.Headers).Where(h => h.Key == "Idempotency-Key").SelectMany(h => h.Value).ToList();
        Assert.True(Assert.Single(keys).Length is >= 8 and <= 64);
    }

    [Fact(DisplayName = "결함 36 거절되면 서버의 까닭만, 끊기면 상태부터 보라는 한글 — 영어 글이 안 보임")]
    public async Task Reason_IsReadable()
    {
        const string reason = "마감된 달(2026-11)의 전표입니다.";
        Assert.Equal(reason, (await ConfirmAsync(HttpStatusCode.BadRequest, System.Text.Json.JsonSerializer.Serialize(new { message = reason }))).Error);
        Assert.Equal(ApiErrorText.ConfirmUnknownText, (await ConfirmAsync(HttpStatusCode.OK, "", new HttpRequestException("No such host is known"))).Error);
        Assert.Equal(ApiErrorText.ConfirmUnknownText, (await ConfirmAsync(HttpStatusCode.GatewayTimeout, "<html>timeout</html>")).Error);
    }

    [Fact(DisplayName = "결함 36 매입 화면 — 고친 것이 남아 있으면 멈추고, 확인 창 뒤에 잠가 [취소]한 뒤 다시 눌리며, 끝나면 다시 읽음")]
    public void Page_Order()
    {
        var body = Method("Pages/Purchase/PurchaseReceiptPage.razor.cs", "private async Task ConfirmAsync()");
        InOrder(body, "ReturnConfirmGuard.UnsavedText", "var id = _draft.Id;", "ShowMessageBoxAsync(", "if (confirm != true", "_isConfirming = true;",
            "DeliveryService.ConfirmPurchaseReceiptAsync(id)", "LoadReceiptAsync(id, announce: false)", "finally", "_isConfirming = false;");
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(body, "_isConfirming = true;"));
    }

    [Fact(DisplayName = "매입 일괄 확정 — 도는 동안 단추 둘(일괄 · 하나씩)을 잠그고, 못 한 까닭은 앞의 몇 건과 「외 N건」")]
    public void Bulk_LocksAndShortens()
    {
        var body = Method("Components/Purchase/PurchaseReceiptList.razor.cs", "private async Task BulkConfirmAsync()");
        InOrder(body, "if (_isBulkConfirming || _confirmingId is not null) return;", "_isBulkConfirming = true;", "StateHasChanged", "try", "ConfirmPurchaseReceiptAsync(", "finally", "_isBulkConfirming = false;");
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(body, @"ApiErrorText\.Few\(failed\)").Count);
        Assert.DoesNotContain("string.Join", body);
        InOrder(Method("Components/Purchase/PurchaseReceiptList.razor.cs", "private async Task ConfirmOneAsync("), "_isBulkConfirming) return;", "ConfirmPurchaseReceiptAsync(");

        var razor = TestSource.Read("src", "HitPan.Web", "Components", "Purchase", "PurchaseReceiptList.razor");
        Assert.Matches(@"OnClick=""BulkConfirmAsync"" Disabled=""@\([^""]*_isBulkConfirming\)""", razor);
        Assert.Contains("|| _isBulkConfirming || _confirmingId == context.ReceiptId)", razor);
    }

    [Fact(DisplayName = "고객에게 가는 거절 글에 영어 상태 이름(draft · confirmed)이 없다 — 판매 · 매입 서비스와 두 목록")]
    public void Rejections_NoEnglishStatus()
    {
        foreach (var path in new[]
        {
            new[] { "src", "HitPan.Application", "Services", "SalesService.cs" },
            new[] { "src", "HitPan.Application", "Services", "PurchaseService.cs" },
            new[] { "src", "HitPan.Web", "Components", "Sales", "SalesOrderList.razor.cs" },
            new[] { "src", "HitPan.Web", "Components", "Purchase", "PurchaseReceiptList.razor.cs" },
        })
        {
            var bad = System.Text.RegularExpressions.Regex.Matches(SourceText.StripComments(TestSource.Read(path)), @"""[^""\r\n]*(draft|confirmed)[^""\r\n]*""")
                .Select(m => System.Text.RegularExpressions.Regex.Replace(m.Value, @"\{[^}}]*\}", "")).Where(s => s.Contains("draft") || s.Contains("confirmed")).Where(s => s.Any(c => c is >= '가' and <= '힣')).ToList();
            Assert.True(bad.Count == 0, $"{path[^1]}: {string.Join(" | ", bad)}");
        }
    }

    [Theory(DisplayName = "결함 36 매입 화면 둘은 확정 요청을 직접 만들지 않고, 예외의 영어 글을 보이지 않는다")]
    [InlineData("Pages/Purchase/PurchaseReceiptPage.razor.cs")]
    [InlineData("Components/Purchase/PurchaseReceiptList.razor.cs")]
    public void Screens_UseOneFunction(string file)
    {
        var code = Web(file);
        Assert.DoesNotContain("Idempotency-Key", code);
        Assert.DoesNotContain("/confirm\"", code);
        Assert.DoesNotContain("ex.Message", code);
    }

    [Theory(DisplayName = "결함 36 확정한 뒤 거래명세서 · 매입 · 반품 화면이 전표를 다시 읽는다 — 목록에서 확정하고 닫아도")]
    [InlineData("Pages/Sales/DeliveryPage.razor", "private async Task ConfirmAsync()", "DeliveryService.ConfirmAsync(_draft)", "LoadOrderToGrid(_draft.Id)")]
    [InlineData("Pages/Purchase/ReturnPage.razor.cs", "private async Task ConfirmReturnAsync()", "DeliveryService.ConfirmPurchaseReturnAsync(", "LoadReturnAsync(id, isSalesReturn, announce: false)")]
    [InlineData("Pages/Sales/DeliveryPage.razor", "private async Task OpenListPopup()", "!_hasUnsavedChanges", "LoadOrderToGrid(openedId)")]
    [InlineData("Pages/Purchase/PurchaseReceiptPage.razor.cs", "private async Task OpenListAsync()", "!_hasUnsavedChanges", "LoadReceiptAsync(_draft.Id, announce: false)")]
    [InlineData("Pages/Purchase/ReturnPage.razor.cs", "private async Task OpenListAsync()", "!_hasUnsavedChanges", "LoadReturnAsync(_draft.Id, ")]
    public void Screens_ReloadAfterConfirm(string file, string method, string first, string then) => InOrder(Method(file, method), first, then);

    [Theory(DisplayName = "결함 36 거래명세서도 고친 것이 남아 있으면 확정 앞에서 멈춘다")]
    [InlineData("private async Task ConfirmAsync()")]
    [InlineData("private async Task OpenTaxInvoice()")]
    public void Delivery_UnsavedStops(string method)
        => InOrder(Method("Pages/Sales/DeliveryPage.razor", method), "if (_hasUnsavedChanges)", "ReturnConfirmGuard.UnsavedText", "return;", "DeliveryService.ConfirmAsync(_draft)");

    private static string Web(string file) => SourceText.StripComments(TestSource.Read(new[] { "src", "HitPan.Web" }.Concat(file.Split('/')).ToArray()));

    /// <summary>그 함수의 글 — 네 칸 들여쓴 닫는 괄호까지.</summary>
    private static string Method(string file, string head)
    {
        var code = Web(file).Replace("\r\n", "\n");
        var at = code.IndexOf(head, StringComparison.Ordinal);
        Assert.True(at >= 0, $"{file} 에 {head} 가 없다.");
        return code[at..code.IndexOf("\n    }", at, StringComparison.Ordinal)];
    }

    private static void InOrder(string body, params string[] parts)
    {
        var at = 0;
        foreach (var part in parts)
        {
            var next = body.IndexOf(part, at, StringComparison.Ordinal);
            Assert.True(next >= 0, $"「{part}」 가 차례에 없다.");
            at = next + part.Length;
        }
    }

    private sealed class Reply(HttpStatusCode status, string body, Exception? broken, List<HttpRequestMessage> seen) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            // 보낸 요청은 부르는 쪽이 곧 버리므로 머리만 옮겨 담는다.
            var copy = new HttpRequestMessage(request.Method, request.RequestUri) { Content = new StringContent("") };
            foreach (var h in request.Headers) copy.Headers.TryAddWithoutValidation(h.Key, h.Value);
            foreach (var h in request.Content!.Headers) copy.Content.Headers.TryAddWithoutValidation(h.Key, h.Value);
            seen.Add(copy);
            return broken is null
                ? Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") })
                : Task.FromException<HttpResponseMessage>(broken);
        }
    }
}
