using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using HitPan.API.Controllers;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20270101 DF-E-206-⑺ — 거래명세서 상세의 답. 문을 거쳐 받은 본문을 본다.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    private const string DetailCell = "prevReceivable";
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    [Theory(DisplayName = "DF-E-206-⑺ 1 · 2 · 4 · 6")]
    [InlineData("DELIVERY:view", false)]
    [InlineData("DELIVERY:view,COLLECTION:view", true)]
    [InlineData("DELIVERY:view,COLLECTION:create", false)]
    public async Task DeliveryDetail_Answer(string slots, bool has)
    {
        await using var w = await World.OpenAsync(_fx, nameof(DeliveryDetail_Answer));
        if (w is null) return;
        var delivery = await w.SoldTodayAsync();
        using var host = await w.DoorHostAsync();
        await AssertDetailAsync(host, await w.StaffAsync(slots.Split(',')), delivery, has);
    }

    [Fact(DisplayName = "DF-E-206-⑺ 3")]
    public async Task DeliveryDetail_Answer_Owner()
    {
        await using var w = await World.OpenAsync(_fx, nameof(DeliveryDetail_Answer_Owner));
        if (w is null) return;
        var delivery = await w.SoldTodayAsync();
        using var host = await w.DoorHostAsync();
        await AssertDetailAsync(host, w.Owner(), delivery, has: true);
    }

    [Fact(DisplayName = "DF-E-206-⑺ 5")]
    public async Task DeliveryDetail_Answer_CheckFails()
    {
        await using var w = await World.OpenAsync(_fx, nameof(DeliveryDetail_Answer_CheckFails));
        if (w is null) return;
        var delivery = await w.SoldTodayAsync();
        var permission = new Mock<IPermissionService>();
        permission.Setup(p => p.HasPermissionAsync(It.IsAny<string>(), w.T, "DELIVERY", "view", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        permission.Setup(p => p.HasPermissionAsync(It.IsAny<string>(), w.T, "COLLECTION", "view", It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("시험"));
        var log = new Mock<ILogger<SalesController>>();
        using var host = await w.DoorHostAsync(more: s => s.AddScoped(_ => permission.Object).AddSingleton(log.Object));

        await AssertDetailAsync(host, await w.StaffAsync(), delivery, has: false);
        Assert.Single(log.Invocations, i => i.Method.Name == nameof(ILogger.Log) && i.Arguments[0] is LogLevel.Warning);
    }

    [Fact(DisplayName = "DF-E-206-⑺ 7")]
    public async Task DeliveryDetail_Answer_NoDoor()
    {
        await using var w = await World.OpenAsync(_fx, nameof(DeliveryDetail_Answer_NoDoor));
        if (w is null) return;
        var delivery = await w.SoldTodayAsync();
        using var host = await w.DoorHostAsync();
        Assert.Equal(403, (await GetTextAsync(host, await w.StaffAsync("COLLECTION:view"), $"/api/sales/deliveries/{delivery}")).Status);
    }

    private static async Task AssertDetailAsync(IHost host, string staff, string delivery, bool has)
    {
        var (status, text) = await GetTextAsync(host, staff, $"/api/sales/deliveries/{delivery}");
        Assert.Equal(200, status);
        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        Assert.Equal(1, root.GetProperty("items").GetArrayLength());
        Assert.Equal(9_900m, root.GetProperty("todaySales").GetDecimal());
        Assert.Equal(has, root.TryGetProperty(DetailCell, out var cell));

        // 화면 모델로 읽어도 전표가 열린다
        var screen = JsonSerializer.Deserialize<HitPan.Web.Models.DeliveryDetailDto>(text, WebJson)!;
        Assert.Equal((delivery, 1), (screen.DeliveryId, screen.Items.Count));
        if (!has) return;

        using var money = JsonDocument.Parse((await GetTextAsync(host, staff, "/api/finance/receivables")).Text);
        var same = money.RootElement.GetProperty("summary").EnumerateArray().Single().GetProperty("outstanding").GetDecimal();
        Assert.Equal((9_900m, 9_900m), (same, cell.GetDecimal()));
    }

    private static async Task<(int Status, string Text)> GetTextAsync(IHost host, string staff, string url)
    {
        using var client = host.GetTestClient();
        client.DefaultRequestHeaders.Add("X-Staff", staff);
        using var res = await client.GetAsync(url);
        return ((int)res.StatusCode, await res.Content.ReadAsStringAsync());
    }

    private sealed partial class World
    {
        /// <summary>오늘 확정한 9,900원짜리 거래명세서.</summary>
        public async Task<string> SoldTodayAsync()
        {
            var (_, delivery, _) = await SoldAsync(90m);
            await Db.ExecuteAsync("UPDATE sales_deliveries SET delivery_date = CURDATE() WHERE delivery_id = @delivery", new { delivery });
            return delivery;
        }
    }
}
