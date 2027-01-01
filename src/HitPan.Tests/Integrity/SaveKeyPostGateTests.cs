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
