using System;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using Xunit;

namespace HitPan.Tests.Integrity;

// 판매 전표 뒤처리 — 결함 40(지운 수주) · 42(창고 모자람 알림)
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Fact(DisplayName = "결함 40 지운 수주는 수주 목록에 안 나오고, 안 지운 수주는 그대로 나옴")]
    public async Task GetOrders_ExcludesDeleted()
    {
        await using var w = await World.OpenAsync(_fx, nameof(GetOrders_ExcludesDeleted));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (kept, _) = await w.DraftOrderAsync(item, 1m);
        var (gone, _) = await w.DraftOrderAsync(item, 2m);
        await w.Sales.DeleteSalesOrderAsync(gone, w.T);

        Assert.Equal(new[] { kept }, (await w.Sales.GetOrdersAsync(w.T)).Select(x => x.OrderId));
    }
}
