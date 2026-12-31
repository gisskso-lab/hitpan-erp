using System;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Stock;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261231 — 지운 상품 · 지운 창고의 재고를 늘리는 실사는 거절한다. 남은 재고를 줄이거나 0으로 맞추는 실사와 「중지」한 상품은 막지 않는다.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    private const string Bolt = "볼트", GoneItem = "지운 상품", GoneWarehouse = "지운 창고", OtherItem = "다른 회사 상품", OtherWarehouse = "다른 회사 창고";

    [Theory(DisplayName = "재고를 늘리는 실사 — 지운 상품 · 지운 창고는 이름을 대며, 다른 회사 것은 이름 없이 거절. 기록 · 원장 · 재고 · 분개 그대로")]
    [InlineData(GoneItem, 0, 13, "「볼트」은(는) 지운 상품이라 재고를 늘릴 수 없습니다. 상품을 다시 골라 주세요.")]
    [InlineData(GoneItem, 4, 6, "「볼트」은(는) 지운 상품이라 재고를 늘릴 수 없습니다. 지금 장부 수량은 4개입니다. 남은 재고를 정리하려면 실사수량을 0으로 적어 주세요.")]
    [InlineData(GoneItem, -2, 3, "「볼트」은(는) 지운 상품이라 재고를 늘릴 수 없습니다. 지금 장부 수량은 -2개입니다. 남은 재고를 정리하려면 실사수량을 0으로 적어 주세요.")]
    [InlineData(GoneWarehouse, 0, 13, "「둘째 창고」은(는) 지워진 창고라 재고를 늘릴 수 없습니다. 창고를 다시 골라 주세요.")]
    [InlineData(OtherItem, 0, 13, ItemTenantGuard.NotThisTenantItemMessage)]
    [InlineData(OtherItem, 0, 0, ItemTenantGuard.NotThisTenantItemMessage)]
    [InlineData(OtherWarehouse, 0, 13, WarehouseTenantGuard.NotThisTenantMessage)]
    [InlineData(OtherWarehouse, 0, 0, WarehouseTenantGuard.NotThisTenantMessage)]
    public async Task StockCount_Increase_Refused(string bad, int book, int counted, string message)
    {
        await using var w = await World.OpenAsync(_fx, nameof(StockCount_Increase_Refused));
        if (w is null) return;
        var item = await w.BoltAsync(book, bad == OtherItem ? Guid.NewGuid().ToString() : null);
        var warehouse = bad switch { GoneWarehouse => w.Second, OtherWarehouse => await w.OtherCompanyWarehouseAsync(), _ => w.Main };
        if (bad == GoneItem) await w.DeleteItemAsync(item);
        if (bad == GoneWarehouse) await w.CloseWarehouseAsync(warehouse);
        var before = await w.CountFootprintAsync();

        // 거절되지 않으면 무엇이 생겼는지 먼저 보이게 장부부터 견준다.
        var error = await Record.ExceptionAsync(await w.CountLaterAsync(item, warehouse, counted));

        Assert.Equal(before, await w.CountFootprintAsync());
        Assert.Equal(message, Assert.IsType<InvalidOperationException>(error).Message);
    }

    [Theory(DisplayName = "상품(창고)을 지우는 중에 재고를 늘리는 실사 — 기다렸다가 거절, 장부 그대로")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StockCount_WhileDeleting_Refused(bool deletingItem)
    {
        await using var w = await World.OpenAsync(_fx, nameof(StockCount_WhileDeleting_Refused));
        if (w is null) return;
        var item = await w.BoltAsync(0m);
        var before = await w.CountFootprintAsync();

        var error = await w.WhileUncommittedAsync(
            deletingItem ? "UPDATE items SET is_deleted = 1, is_active = 0 WHERE item_id = @Id" : World.CloseWarehouseSql,
            new { Id = deletingItem ? item : w.Main }, await w.CountLaterAsync(item, w.Main, 13m));

        Assert.Equal(deletingItem
            ? "「볼트」은(는) 지운 상품이라 재고를 늘릴 수 없습니다. 상품을 다시 골라 주세요."
            : "「본사 창고」은(는) 지워진 창고라 재고를 늘릴 수 없습니다. 창고를 다시 골라 주세요.", Assert.IsType<InvalidOperationException>(error).Message);
        Assert.Equal(before, await w.CountFootprintAsync());
    }

    [Fact(DisplayName = "실사가 먼저 들어가고 상품 지우기가 뒤따름 — 실사는 되고, 지우기는 기다렸다가 재고가 남았다며 거절")]
    public async Task StockCount_ThenDeleteItem_DeleteRefused()
    {
        await using var w = await World.OpenAsync(_fx, nameof(StockCount_ThenDeleteItem_DeleteRefused));
        if (w is null) return;
        var item = await w.BoltAsync(0m);

        var (count, delete) = await w.OverlapAsync(w.HoldStock(item), await w.CountLaterAsync(item, w.Main, 13m), await w.DeleteItemLaterAsync(item));

        Assert.Null(count);
        Assert.Contains("재고 13개가 남아 있습니다", Assert.IsType<InvalidOperationException>(delete).Message);
        Assert.False(await w.Db.ExecuteScalarAsync<bool>("SELECT is_deleted FROM items WHERE item_id = @Id", new { Id = item }));
        Assert.Equal(13m, await w.StockOfAsync(item, w.Main));
    }

    [Theory(DisplayName = "지운 상품 · 지운 창고도 줄이거나 0으로 맞추는 실사는 됨. 중지한 상품은 늘리는 실사도 됨")]
    [InlineData(GoneItem, 4, 0)]
    [InlineData(GoneItem, 4, 2)]
    [InlineData(GoneItem, 4, 4)]
    [InlineData(GoneItem, -2, 0)]
    [InlineData(GoneWarehouse, 4, 2)]
    [InlineData(GoneWarehouse, -2, 0)]
    [InlineData("중지한 상품", 10, 13)]
    public async Task StockCount_StillWorks(string what, int book, int counted)
    {
        await using var w = await World.OpenAsync(_fx, nameof(StockCount_StillWorks));
        if (w is null) return;
        var item = await w.BoltAsync(book);
        await (what switch
        {
            GoneItem => w.DeleteItemAsync(item),
            GoneWarehouse => w.CloseWarehouseAsync(w.Main),
            _ => w.PauseAsync("items", "item_id", item),
        });

        await (await w.CountLaterAsync(item, w.Main, counted))();

        Assert.Equal((decimal)counted, await w.StockOfAsync(item, w.Main));
        Assert.Equal(((decimal)book, (decimal)counted), await w.Db.QuerySingleAsync<(decimal, decimal)>(
            "SELECT before_qty, after_qty FROM stock_adjust_logs WHERE tenant_id = @T AND item_id = @Item", new { w.T, Item = item }));
    }

    [Fact(DisplayName = "상품을 지운 뒤 판매반품으로 들어온 재고 — 실사로 0을 만들 수 있음")]
    public async Task StockCount_ReturnedAfterDelete_ToZero()
    {
        await using var w = await World.OpenAsync(_fx, nameof(StockCount_ReturnedAfterDelete_ToZero));
        if (w is null) return;
        var item = await w.BoltAsync(4m);
        var (delivery, line) = await w.DeliveryAsync(null, null, item, 4m, w.Main);
        await w.ConfirmDeliveryAsync(delivery);
        await w.DeleteItemAsync(item);
        await w.Sales.ConfirmSalesReturnAsync(await w.CreateSalesReturnAsync(delivery, (item, line, 3m, false)), w.T, "u");
        Assert.Equal(3m, await w.StockOfAsync(item, w.Main));

        await (await w.CountLaterAsync(item, w.Main, 0m))();

        Assert.Equal(0m, await w.StockOfAsync(item, w.Main));
    }

    private sealed partial class World
    {
        /// <summary>매입단가 1,000원인 「볼트」. 본사 창고에 재고 줄을 만든다(0개여도).</summary>
        public async Task<string> BoltAsync(decimal book, string? tenant = null)
        {
            var id = await CommonJournalGateTests.InsertItemAsync(Db, tenant ?? T, "product");
            await Db.ExecuteAsync("UPDATE items SET item_name = @Bolt, purchase_price = 1000 WHERE item_id = @Id", new { Bolt, Id = id });
            if (tenant is null) await StockAsync(id, Main, book);
            return id;
        }

        /// <summary>자기 연결로 하는 실사 한 번(부르면 시작).</summary>
        public async Task<Func<Task>> CountLaterAsync(string item, string warehouse, decimal counted)
        {
            var service = new StockService(null!, null!, await SideAsync(), Mock.Of<IAuditService>());
            return () => service.AdjustStockAsync(T, "u", new StockAdjustRequest { ItemId = item, WarehouseId = warehouse, ActualQty = counted });
        }

        public async Task<Func<Task>> DeleteItemLaterAsync(string item)
        {
            var service = new ItemService(await SideAsync(), Mock.Of<IAuditService>(), Mock.Of<IServiceProvider>());
            return () => service.DeleteAsync(item, T);
        }

        /// <summary>실사 기록 수와 원장 · 재고 · 분개를 한 줄로.</summary>
        public async Task<string> CountFootprintAsync()
            => $"실사 기록 {await Db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM stock_adjust_logs WHERE tenant_id = @T", new { T })} | {await FootprintAsync()}";
    }
}
