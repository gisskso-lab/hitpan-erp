using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using HitPan.Web.Models;
using HitPan.Web.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20270101 — 견적 · 수주의 새 저장은 답이 끊긴 뒤 다시 눌러도 같은 저장 번호를 보낸다. 발주 화면의 글자는 DocumentLineLinkGateTests 가 본다.</summary>
public sealed class SaveKeyPostGateTests
{
    [Fact(DisplayName = "견적 · 수주 새 저장 — 답이 끊긴 뒤 다시 누르면 같은 저장 번호, 새 전표는 다른 번호")]
    public async Task Resend_SameKey_NewDraft_NewKey()
    {
        var sent = new Broken();
        var http = new HttpClient(sent) { BaseAddress = new Uri("http://localhost/") };
        var quotations = new QuotationService(http, NullLogger<QuotationService>.Instance);
        var deliveries = new DeliveryService(http, NullLogger<DeliveryService>.Instance);

        foreach (var save in new Func<Task>[] { SaveQuote(), SaveOrder() })
        {
            sent.Keys.Clear();
            await save();
            await save();
            Assert.Equal(2, sent.Keys.Count);
            Assert.Single(sent.Keys.Distinct());
            Assert.True(Guid.TryParse(sent.Keys[0], out _));
        }
        sent.Keys.Clear();
        await SaveQuote()();
        await SaveQuote()();
        await SaveOrder()();
        await SaveOrder()();
        Assert.Equal(4, sent.Keys.Distinct().Count());

        Func<Task> SaveQuote() { var draft = new QuotationDraftModel(); return () => quotations.CreateWithMessageAsync(draft); }
        Func<Task> SaveOrder() { var draft = new DeliveryDraftModel(); return () => deliveries.CreateOrderAsync(draft); }
    }

    [Theory(DisplayName = "BOM 생산 · 해체 · 재고 이송 — 답이 끊긴 뒤 같은 내용을 다시 누르면 같은 번호. 내용을 바꾸거나 한 번 끝난 뒤에는 새 번호")]
    [InlineData("생산")]
    [InlineData("해체")]
    [InlineData("이송")]
    public async Task ResendSameWork_SameKey(string what)
    {
        var sent = new Broken();
        var http = new HttpClient(sent) { BaseAddress = new Uri("http://localhost/") };
        var bom = new BomService(http);
        var stock = new StockTransferApi(http, NullLogger.Instance);
        async Task<string?> Press(decimal qty) => what switch
        {
            "생산" => (await bom.AssembleWithErrorAsync("B", qty)).Error,
            "해체" => (await bom.DisassembleWithErrorAsync("B", qty)).Error,
            _ => await stock.SendAsync(new { ItemId = "I", Qty = qty }),
        };

        var unknown = await Press(3m);
        Assert.Contains("확인하지 못했습니다", unknown);
        Assert.Equal(unknown, ApiErrorText.Notice("못 했습니다.", unknown));
        sent.Answer = HttpStatusCode.GatewayTimeout;
        Assert.Equal(unknown, await Press(3m));
        await Press(4m);
        sent.Answer = HttpStatusCode.OK;
        sent.Replayed = true;
        Assert.Contains("이미 반영", await Press(3m));
        sent.Replayed = false;
        Assert.Null(await Press(3m));
        Assert.Null(await Press(3m));

        var keys = sent.Keys;
        Assert.Equal(6, keys.Count);
        Assert.Equal(keys[0], keys[1]);
        Assert.Equal(keys[0], keys[3]);
        Assert.Equal(4, keys.Distinct().Count());
    }

    [Fact(DisplayName = "답이 끊긴 뒤 다시 보낸 것을 서버가 거절함 — 앞의 것이 안 된 것이므로 번호를 버리고, 다음 누름은 새 번호")]
    public async Task RefusedAfterBroken_NewKey()
    {
        var sent = new Broken();
        var bom = new BomService(new HttpClient(sent) { BaseAddress = new Uri("http://localhost/") });
        await bom.AssembleWithErrorAsync("B", 3m);
        sent.Answer = HttpStatusCode.Conflict;   // 앞의 것을 아직 처리 중 — 번호를 들고 있는다
        await bom.AssembleWithErrorAsync("B", 3m);
        sent.Answer = HttpStatusCode.BadRequest;
        await bom.AssembleWithErrorAsync("B", 3m);
        await bom.AssembleWithErrorAsync("B", 3m);
        Assert.Single(sent.Keys.Take(3).Distinct());
        Assert.NotEqual(sent.Keys[0], sent.Keys[3]);
    }

    [Fact(DisplayName = "답을 못 받은 생산을 먼저 다시 보냄 — 없으면 안 보냄, 이미 됐으면 그렇게 알림, 거절이면 처음처럼 이어 감, 또 끊기면 모름")]
    public async Task ResendAssemble_OnlyWhenUnanswered()
    {
        var sent = new Broken();
        var bom = new BomService(new HttpClient(sent) { BaseAddress = new Uri("http://localhost/") });
        Assert.Null(await bom.ResendAssembleAsync("B", 3m));
        Assert.Empty(sent.Keys);

        await bom.AssembleWithErrorAsync("B", 3m);
        Assert.Null(await bom.ResendAssembleAsync("B", 4m));
        Assert.Equal((false, ApiErrorText.ProduceUnknownText), await bom.ResendAssembleAsync("B", 3m));
        (sent.Answer, sent.Replayed) = (HttpStatusCode.OK, true);
        Assert.Equal((true, ApiErrorText.AlreadyDoneText), await bom.ResendAssembleAsync("B", 3m));
        Assert.Single(sent.Keys.Distinct());
        Assert.Null(await bom.ResendAssembleAsync("B", 3m));

        (sent.Answer, sent.Replayed) = (null, false);
        await bom.AssembleWithErrorAsync("B", 3m);
        sent.Answer = HttpStatusCode.BadRequest;
        Assert.Null(await bom.ResendAssembleAsync("B", 3m));
        Assert.Equal(5, sent.Keys.Count);
    }

    [Theory(DisplayName = "답이 끊긴 뒤 로그인 만료 · 권한 · 요청 많음으로 막힘 — 앞의 것이 됐는지 모르므로 번호를 들고 있는다. 버리면 다시 로그인해 누를 때 두 번 생산된다")]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task BlockedBeforeWork_SameKey(HttpStatusCode blocked)
    {
        var sent = new Broken();
        var bom = new BomService(new HttpClient(sent) { BaseAddress = new Uri("http://localhost/") });
        await bom.AssembleWithErrorAsync("B", 3m);
        sent.Answer = blocked;
        await bom.AssembleWithErrorAsync("B", 3m);
        await bom.AssembleWithErrorAsync("B", 3m);
        Assert.Equal(3, sent.Keys.Count);
        Assert.Single(sent.Keys.Distinct());
    }

    [Theory(DisplayName = "생산 화면 — 답을 못 받은 생산이 있으면 자재 재고를 보기 전에 그것부터 다시 보낸다. 먼저 보면 쓴 자재가 모자라 보여 또 산다(글자)")]
    [InlineData("Bom.razor")]
    [InlineData("BomDetail.razor")]
    public void ProduceScreen_ResendsBeforeStockCheck(string page)
    {
        var code = SourceText.StripComments(TestSource.Read("src", "HitPan.Web", "Pages", page));
        var resend = code.IndexOf("BomApi.ResendAssembleAsync(", StringComparison.Ordinal);
        Assert.InRange(resend, 0, code.IndexOf("BomApi.CheckAssembleAsync(", StringComparison.Ordinal));
    }

    // ── DF-E-228-⑷ 수금 · 지급 등록 ──

    private static Func<decimal, Task<SaveResultModel>> MoneyPress(string what, Broken sent)
    {
        var svc = new CollectionPaymentService(new HttpClient(sent) { BaseAddress = new Uri("http://localhost/") }, NullLogger<CollectionPaymentService>.Instance);
        return won => what == "수금"
            ? svc.CreateCollectionWithMessageAsync(new CreateCollectionModel { PartnerId = "P", CollectionDate = new DateTime(2026, 11, 10), Amount = won })
            : svc.CreatePaymentWithMessageAsync(new CreatePaymentModel { PartnerId = "P", PaymentDate = new DateTime(2026, 11, 10), Amount = won });
    }

    [Theory(DisplayName = "DF-E-228-⑷ 수금 · 지급 — 답이 끊긴 뒤 같은 내용이면 같은 번호, 금액이 다르면 다른 번호. 이미 돼 있으면 그렇게 알리고 그 뒤에는 새 번호")]
    [InlineData("수금")]
    [InlineData("지급")]
    public async Task Money_ResendSame_SameKey(string what)
    {
        var sent = new Broken();
        var press = MoneyPress(what, sent);
        Assert.Equal(new SaveResultModel(false, CollectionPaymentService.CreateUnknownError), await press(300m));
        await press(400m);
        (sent.Answer, sent.Replayed) = (HttpStatusCode.OK, true);
        Assert.Equal(new SaveResultModel(true, ApiErrorText.AlreadyDoneText), await press(300m));
        sent.Replayed = false;
        Assert.Equal(new SaveResultModel(true, null), await press(300m));

        Assert.All(sent.Keys, k => Assert.DoesNotContain("없음", k));
        Assert.Equal(sent.Keys[0], sent.Keys[2]);
        Assert.Equal(3, sent.Keys.Distinct().Count());
    }

    [Theory(DisplayName = "DF-E-228-⑷ 수금 · 지급 — 거절(400)이면 번호를 버리고, 됐는지 모르는 답이면 들고 있음")]
    [InlineData("수금", HttpStatusCode.BadRequest, false)]
    [InlineData("지급", HttpStatusCode.BadRequest, false)]
    [InlineData("수금", HttpStatusCode.InternalServerError, true)]
    [InlineData("지급", HttpStatusCode.InternalServerError, true)]
    [InlineData("수금", HttpStatusCode.ServiceUnavailable, true)]
    [InlineData("지급", HttpStatusCode.ServiceUnavailable, true)]
    [InlineData("수금", HttpStatusCode.Conflict, true)]
    [InlineData("지급", HttpStatusCode.Conflict, true)]
    public async Task Money_KeyKeptUntilAnswered(string what, HttpStatusCode answer, bool kept)
    {
        var sent = new Broken { Answer = answer };
        var press = MoneyPress(what, sent);
        Assert.False((await press(300m)).Ok);
        Assert.False((await press(300m)).Ok);
        Assert.Equal(kept ? 1 : 2, sent.Keys.Distinct().Count());
        Assert.All(sent.Keys, k => Assert.DoesNotContain("없음", k));
    }

    [Fact(DisplayName = "DF-E-228-⑷ 일괄 등록 알림 — 이미 반영돼 있던 것은 성공 · 실패와 따로 세고 전표 번호를 모두 적음")]
    public void Money_BulkNotice_AlreadyDone()
    {
        Assert.Equal("1건 성공, 2건 이미 반영. 명-2, 명-3: " + ApiErrorText.AlreadyDoneText,
            CollectionPaymentService.BulkNotice(1, new[] { ("명-2", (string?)ApiErrorText.AlreadyDoneText), ("명-3", ApiErrorText.AlreadyDoneText) }));
        Assert.Equal($"0건 성공, 1건 실패, 1건 이미 반영, 1건 확인 필요. 명-1: 마감된 달입니다. 명-2: {ApiErrorText.AlreadyDoneText} 명-3: {CollectionPaymentService.CreateUnknownError}",
            CollectionPaymentService.BulkNotice(0, new[] { ("명-1", (string?)"마감된 달입니다."), ("명-2", ApiErrorText.AlreadyDoneText), ("명-3", CollectionPaymentService.CreateUnknownError) }));
    }

    [Theory(DisplayName = "DF-E-228-⑷ 수금 · 지급 화면 — 이미 반영돼 있었으면 「처리되었습니다」 대신 그 글을 보임(글자)")]
    [InlineData("CollectionPage.razor")]
    [InlineData("PaymentPage.razor")]
    public void MoneyScreen_ShowsAlreadyDone(string page)
    {
        var code = SourceText.StripComments(TestSource.Read("src", "HitPan.Web", "Pages", "Finance", page));
        Assert.Equal(2, code.Split("Snackbar.Add(result.ErrorMessage ?? $\"").Length - 1);
        Assert.Contains("if (result is { Ok: true, ErrorMessage: null }) success++;", code, StringComparison.Ordinal);
    }

    /// <summary>보낸 번호를 적고 답을 끊는다. 답을 정해 두면 그 답을 준다.</summary>
    private sealed class Broken : HttpMessageHandler
    {
        public List<string> Keys { get; } = new();
        public HttpStatusCode? Answer { get; set; }
        public bool Replayed { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Keys.Add(request.Headers.TryGetValues("Idempotency-Key", out var sent) ? Assert.Single(sent) : $"없음{Keys.Count}");
            if (Answer is not { } status) throw new HttpRequestException("끊김");
            var answer = new HttpResponseMessage(status) { Content = new StringContent("{}") };
            if (Replayed) answer.Headers.Add("Idempotency-Replayed", "true");
            return Task.FromResult(answer);
        }
    }
}
