using HitPan.Application.DTOs.Stock;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>결함 90 — 창고분리와 재고현황 창고별의 수량 · 금액이 같은지. 진짜 서비스 둘을 같은 시험 DB 에서 부른다.</summary>
[Collection("DeviceAndKeyGate")]
public sealed class WarehouseSplitSumGateTests(LegacyBalanceMatchDbFixture fx) : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private bool Skip(string name) => !fx.Available && DbGateEnvironment.SkipOrFail("WarehouseSplitSumGate " + name);

    private static Task<List<WarehouseSplitDto>> Split(StockStatusSeed s) =>
        new StockService(null!, null!, s.Db, Mock.Of<IAuditService>()).GetWarehouseSplitAsync(s.T);

    [Fact(DisplayName = "90-1 켜진 창고 둘 + 지운 창고 하나 + 지운 상품 재고 — 두 화면의 합이 같다")]
    public async Task SumsMatch()
    {
        if (Skip("90-1")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var today = StockStatusSeed.Today;
        var a = await s.WarehouseAsync("A창고");
        var b = await s.WarehouseAsync("B창고", "3PL");
        var gone = await s.WarehouseAsync("옛창고", active: false);
        await s.WarehouseAsync("빈옛창고", active: false);
        await s.WarehouseAsync("빈창고");
        var live = await s.ItemAsync("상품", price: 100);
        var stopped = await s.ItemAsync("중지상품", price: 10, active: false);
        var deleted = await s.ItemAsync("지운상품", price: 1, active: false, deleted: true);
        var deletedZero = await s.ItemAsync("지우고없음", price: 1, active: false, deleted: true);
        await s.MoveAsync(live, a, 5, "purchase_receipt", today);
        await s.MoveAsync(live, b, 3, "purchase_receipt", today);
        await s.MoveAsync(live, gone, 4, "purchase_receipt", today);
        await s.MoveAsync(stopped, a, 2, "purchase_receipt", today);
        await s.MoveAsync(deleted, a, 70, "purchase_receipt", today);
        await s.MoveAsync(deletedZero, a, 1, "purchase_receipt", today);
        await s.MoveAsync(deletedZero, a, -1, "sales_delivery", today);

        var split = await Split(s);
        var status = await new StockStatusQuery(s.Db).GetAsync("warehouse", s.T);

        Assert.Equal(84m, split.Sum(r => r.TotalQty));
        Assert.Equal(1290m, split.Sum(r => r.TotalValue));
        Assert.Equal(status.Sum(r => r.NowQty), split.Sum(r => r.TotalQty));
        Assert.Equal(status.Sum(r => r.Amount), split.Sum(r => r.TotalValue));

        var rows = split.ToDictionary(r => r.WhName);
        Assert.Equal(["A창고", "B창고", "빈창고", "옛창고 (삭제된 창고)"], rows.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(3, rows["A창고"].ItemCount);      // 수량이 0 인 상품은 품목 수에 안 들어간다
        Assert.Equal(0, rows["빈창고"].ItemCount);
        Assert.True(rows["옛창고 (삭제된 창고)"].IsDeleted);
        Assert.False(rows["A창고"].IsDeleted);
    }

    [Fact(DisplayName = "90-2 다른 회사 재고는 안 섞인다")]
    public async Task OtherTenant()
    {
        if (Skip("90-2")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        await using var other = await StockStatusSeed.OpenAsync(fx);
        await other.MoveAsync(await other.ItemAsync("남의상품"), await other.WarehouseAsync("남의창고"), 7, "purchase_receipt", StockStatusSeed.Today);
        await s.WarehouseAsync("본사");
        Assert.Equal(0m, Assert.Single(await Split(s)).TotalQty);
    }
}

/// <summary>결함 90 — 위탁창고 수(화면이 셈한다. 화면은 이 시험에서 띄우지 못해 글자로 본다).</summary>
public sealed class WarehouseSplitSumGateSourceTests
{
    [Fact(DisplayName = "90-3 위탁창고 수는 유형 이름을 한 축으로 맞춘 뒤 센다")]
    public void ConsignCount_UsesNormalizedType()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "HitPan.sln"))) dir = dir.Parent;
        var src = File.ReadAllText(Path.Combine(dir!.FullName, "HitPan.Web", "Pages", "Stock", "WarehouseSplitPage.razor"));
        var line = src.Split('\n').Single(l => l.Contains("ConsignCount ="));
        Assert.Contains("NormalizeType(r.WhType) == \"consign\"", line);
        Assert.Contains("!r.IsDeleted", line);
    }
}
