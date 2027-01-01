using System.Threading.Tasks;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using System.Net.Http.Json;
using Dapper;
using HitPan.Application.DTOs.Sales;
using HitPan.Contracts.Idempotency;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>판정 21 ㉯ — 거래명세서 새 저장은 화면이 보낸 키를 알아본다. 진짜 문과 진짜 키 표로 잰다.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Fact(DisplayName = "거래명세서 새 저장을 같은 키 · 같은 내용으로 두 번 — 명세서 1장 · 자동 수주 1장, 둘째도 첫 답. 내용이 바뀌면 409, 키가 다르면 새 전표")]
    public async Task SaleSave_SameKeyTwice_OneDelivery()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SaleSave_SameKeyTwice_OneDelivery));
        if (w is null) return;
        var body = w.DoorDelivery(await w.ItemAsync(stock: 10m));
        var staff = await w.StaffAsync("DELIVERY:create");
        using var host = await w.DoorHostAsync(sameKey: true);
        var key = System.Guid.NewGuid().ToString();

        var first = await SaveAsync(host, staff, key, body);
        var second = await SaveAsync(host, staff, key, body);

        Assert.Equal((1L, 1L), await w.SalePapersAsync());
        Assert.Equal(201, first.Status);
        Assert.Equal(first, second);

        // 키가 같아도 내용이 바뀌었으면 거절한다.
        body.Items[0].Qty = 2m;
        Assert.Equal(409, (await SaveAsync(host, staff, key, body)).Status);
        Assert.Equal((1L, 1L), await w.SalePapersAsync());

        await SaveAsync(host, staff, System.Guid.NewGuid().ToString(), body);
        Assert.Equal((2L, 2L), await w.SalePapersAsync());
    }

    private static async Task<(int Status, string Body)> SaveAsync(IHost host, string staff, string key, CreateDeliveryRequest body, System.Threading.CancellationToken ct = default)
    {
        using var client = host.GetTestClient();
        client.DefaultRequestHeaders.Add("X-Staff", staff);
        client.DefaultRequestHeaders.Add(IdempotencyConstants.HeaderName, key);
        using var res = await client.PostAsync("/api/sales/deliveries", JsonContent.Create(body), ct).WaitAsync(System.TimeSpan.FromSeconds(60));   // 멈추면 어느 시험인지 보이게 끝낸다
        return ((int)res.StatusCode, await res.Content.ReadAsStringAsync());
    }

    private sealed partial class World
    {
        public Task<(long Deliveries, long AutoOrders)> SalePapersAsync() => Db.QuerySingleAsync<(long, long)>(
            "SELECT (SELECT COUNT(*) FROM sales_deliveries WHERE tenant_id = @T), (SELECT COUNT(*) FROM sales_orders WHERE tenant_id = @T AND is_auto = 1)", new { T });
    }
}
