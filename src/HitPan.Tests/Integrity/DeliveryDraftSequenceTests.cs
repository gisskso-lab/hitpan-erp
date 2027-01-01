using HitPan.Web.Models;
using HitPan.Web.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>새 거래명세서의 그날 번호 — 하나씩 오르고, 여러 곳에서 함께 불러도 겹치지 않는지.</summary>
public sealed class DeliveryDraftSequenceTests
{
    [Fact(DisplayName = "거래명세서 그날 번호 — 차례로 부르면 1씩 오르고, 함께 불러도 겹치거나 빠지는 번호가 없다")]
    public async Task DailySequence_IncreasesByOne()
    {
        using var http = new HttpClient();
        var svc = new DeliveryService(http, NullLogger<DeliveryService>.Instance);
        var first = (await svc.CreateDraftAsync("담당")).DailySequence;
        Assert.Equal(first + 1, (await svc.CreateDraftAsync("담당")).DailySequence);

        const int count = 20_000;
        var drafts = new Task<DeliveryDraftModel>[count];
        Parallel.For(0, count, i => drafts[i] = svc.CreateDraftAsync("담당"));

        Assert.Equal(Enumerable.Range(first + 2, count), (await Task.WhenAll(drafts)).Select(d => d.DailySequence).Order());
    }
}
