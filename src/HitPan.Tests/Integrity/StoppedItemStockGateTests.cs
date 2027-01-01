using HitPan.Application.DTOs.Item;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>결함 92 — 중지한 상품. 진짜 <see cref="ItemService"/> 로 중지하고 재고현황 · 창고분리를 다시 읽는다.</summary>
[Collection("DeviceAndKeyGate")]
public sealed class StoppedItemStockGateTests(LegacyBalanceMatchDbFixture fx) : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private bool Skip(string name) => !fx.Available && DbGateEnvironment.SkipOrFail("StoppedItemStockGate " + name);

    [Fact(DisplayName = "92-1 재고 5개 상품을 중지해도 재고현황에 5개와 (중지)로 나오고 총합은 그대로")]
    public async Task StoppedItem_StaysInStockStatus()
    {
        if (Skip("92-1")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var w = await s.WarehouseAsync("본사");
        var item = await s.ItemAsync("상품", price: 100);
        await s.MoveAsync(item, w, 5, "purchase_receipt", StockStatusSeed.Today);
        var status = new StockStatusQuery(s.Db);
        Assert.Equal("상품", Assert.Single(await status.GetAsync("current", s.T)).DisplayName);

        var items = new ItemService(s.Db, Mock.Of<IAuditService>(), Mock.Of<IServiceProvider>());
        var before = (await items.GetAsync(item, s.T))!;
        await items.UpdateAsync(item, new UpdateItemDto
        {
            ItemCode = before.ItemCode, ItemName = before.ItemName, ItemType = before.ItemType, Unit = before.Unit,
            SalePrice = before.SalePrice, PurchasePrice = before.PurchasePrice, StandardPrice = before.StandardPrice,
            TaxType = before.TaxType, SafetyStock = before.SafetyStock, RowVersion = before.RowVersion, IsActive = false
        }, s.T);
        Assert.False((await items.GetAsync(item, s.T))!.IsActive);   // 다시 열면 중지

        foreach (var view in new[] { "current", "warehouse", "optimal" })
        {
            var row = Assert.Single(await status.GetAsync(view, s.T));
            Assert.Equal(("상품 (중지)", 5m), (row.DisplayName, row.NowQty));
        }
        Assert.Equal(500m, (await status.GetAsync("current", s.T)).Sum(r => r.Amount));
        var split = await new StockService(null!, null!, s.Db, Mock.Of<IAuditService>()).GetWarehouseSplitAsync(s.T);
        Assert.Equal(5m, split.Sum(r => r.TotalQty));
    }

    [Fact(DisplayName = "92-2 지운 상품은 재고가 남았을 때만 (삭제된 상품)으로 나온다")]
    public async Task DeletedItem_OnlyWhenStockRemains()
    {
        if (Skip("92-2")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var w = await s.WarehouseAsync("본사");
        await s.MoveAsync(await s.ItemAsync("남은것", active: false, deleted: true), w, 70, "purchase_receipt", StockStatusSeed.Today);
        await s.ItemAsync("없는것", active: false, deleted: true);

        var row = Assert.Single(await new StockStatusQuery(s.Db).GetAsync("current", s.T));
        Assert.Equal(("남은것 (삭제된 상품)", 70m), (row.DisplayName, row.NowQty));
    }
}

/// <summary>결함 92 — 상품 상세에 「사용 / 중지」 칸이 있는지(화면은 이 시험에서 띄우지 못해 글자로 본다).</summary>
public sealed class StoppedItemStockGateSourceTests
{
    [Fact(DisplayName = "92-3 상품 상세에서 사용 / 중지를 고를 수 있다")]
    public void ItemDetail_HasSwitch()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "HitPan.sln"))) dir = dir.Parent;
        var src = File.ReadAllText(Path.Combine(dir!.FullName, "HitPan.Web", "Pages", "ItemDetail.razor"));
        Assert.Contains("@bind-Value=\"_model.IsActive\"", src);
        Assert.Contains("중지해도 남은 재고는 재고현황에 나옵니다.", src);
    }
}
