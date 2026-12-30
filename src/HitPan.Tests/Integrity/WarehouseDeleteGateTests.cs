using Dapper;
using HitPan.API.Controllers;
using HitPan.Application.DTOs.Stock;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Web.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>결함 91 — 재고가 남은 창고는 못 지우고, 이미 지운 창고의 재고는 이송과 [다시 쓰기]로 꺼낸다. 출하 DDL 로 만든 빈 DB.</summary>
[Collection("DeviceAndKeyGate")]
public sealed class WarehouseDeleteGateTests(LegacyBalanceMatchDbFixture fx) : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private bool Skip(string name) => !fx.Available && DbGateEnvironment.SkipOrFail("WarehouseDeleteGate " + name);

    private static WarehouseController Api(StockStatusSeed s, string? tenant = null)
    {
        var http = new DefaultHttpContext();
        http.Items["TenantId"] = tenant ?? s.T;
        return new WarehouseController(s.Db) { ControllerContext = new ControllerContext { HttpContext = http } };
    }

    private static StockService Stock(StockStatusSeed s) => new(null!, null!, s.Db, Mock.Of<IAuditService>());

    private static Task<bool> ActiveAsync(StockStatusSeed s, string wh) =>
        s.Db.ExecuteScalarAsync<bool>("SELECT is_active FROM warehouses WHERE warehouse_id = @wh", new { wh });

    private static Task<decimal> QtyAsync(StockStatusSeed s, string item, string wh) =>
        s.Db.ExecuteScalarAsync<decimal>("SELECT COALESCE(SUM(current_qty), 0) FROM item_stock WHERE tenant_id = @T AND item_id = @item AND warehouse_id = @wh", new { s.T, item, wh });

    private static async Task<List<WarehouseDto>> ListAsync(StockStatusSeed s, bool stocked = false, bool deleted = false) =>
        Assert.IsAssignableFrom<IEnumerable<WarehouseDto>>(
            Assert.IsType<OkObjectResult>(await Api(s).GetList(default, stocked, deleted)).Value).ToList();

    private static async Task<string> RefusedAsync(StockStatusSeed s, string wh)
    {
        var body = Assert.IsType<ConflictObjectResult>(await Api(s).Delete(wh, default)).Value;
        Assert.True(await ActiveAsync(s, wh), "거절했는데 꺼졌다");
        return ApiErrorText.Extract(System.Text.Json.JsonSerializer.Serialize(body), 409);   // 화면이 보이는 글
    }

    [Fact(DisplayName = "91-1 재고 4개 남은 창고는 1품목 4개라고 말하고 안 지움 · 마이너스도 안 지움 · 섞이면 둘 다 말함")]
    public async Task StockLeft_Refused()
    {
        if (Skip("91-1")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var (plus, minus, mixed) = (await s.WarehouseAsync("둘째"), await s.WarehouseAsync("셋째"), await s.WarehouseAsync("넷째"));
        var (a, b, gone) = (await s.ItemAsync("가"), await s.ItemAsync("나"), await s.ItemAsync("다", active: false, deleted: true));
        await s.MoveAsync(a, plus, 4, "purchase_receipt", StockStatusSeed.Today);
        await s.MoveAsync(a, minus, -1, "sales_delivery", StockStatusSeed.Today);
        // 더하면 0이 되는 두 상품 — 합계로 보면 빈 창고 같다
        await s.MoveAsync(a, mixed, 1, "purchase_receipt", StockStatusSeed.Today);
        await s.MoveAsync(b, mixed, -1.5m, "sales_delivery", StockStatusSeed.Today);
        await s.MoveAsync(gone, mixed, 0.5m, "purchase_receipt", StockStatusSeed.Today);

        Assert.Equal("재고가 1품목 4개 남아 있어 지울 수 없습니다. 재고 이송으로 옮긴 뒤 다시 지워 주세요.", await RefusedAsync(s, plus));
        Assert.StartsWith("수량이 마이너스인 상품이 1품목 있어 지울 수 없습니다.", await RefusedAsync(s, minus));
        var text = await RefusedAsync(s, mixed);
        Assert.Contains("재고가 2품목 1.5개", text);
        Assert.Contains("마이너스인 상품도 1품목", text);
        Assert.Contains("1품목은 삭제된 상품", text);
    }

    [Fact(DisplayName = "91-2 수량이 0인 줄만 있거나 줄이 없는 창고는 지워지고, 남의 회사 창고는 지우기 · 다시 쓰기 모두 404")]
    public async Task EmptyDeletes_OthersNotFound()
    {
        if (Skip("91-2")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var (zero, none, stocked) = (await s.WarehouseAsync("영"), await s.WarehouseAsync("없음"), await s.WarehouseAsync("있음"));
        var item = await s.ItemAsync("가");
        await s.MoveAsync(item, zero, 4, "purchase_receipt", StockStatusSeed.Today);
        await s.MoveAsync(item, zero, -4, "sales_delivery", StockStatusSeed.Today);
        await s.MoveAsync(item, stocked, 4, "purchase_receipt", StockStatusSeed.Today);

        var other = Guid.NewGuid().ToString();
        foreach (var wh in new[] { none, stocked })
        {
            Assert.IsType<NotFoundResult>(await Api(s, other).Delete(wh, default));
            Assert.IsType<NotFoundResult>(await Api(s, other).Restore(wh, default));
            Assert.True(await ActiveAsync(s, wh));
        }

        Assert.IsType<OkResult>(await Api(s).Delete(zero, default));
        Assert.IsType<OkResult>(await Api(s).Delete(none, default));
        Assert.False(await ActiveAsync(s, zero));
        Assert.IsType<NotFoundResult>(await Api(s, other).Restore(zero, default));
        Assert.False(await ActiveAsync(s, zero));
        Assert.IsType<OkResult>(await Api(s).Restore(zero, default));
        Assert.True(await ActiveAsync(s, zero));
    }

    [Fact(DisplayName = "91-3 목록 — 표시를 안 붙이면 쓰는 창고만, 이송은 재고가 남은 지운 창고까지, 창고 관리는 지운 창고 모두")]
    public async Task List_OnlyWhatWasAsked()
    {
        if (Skip("91-3")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var item = await s.ItemAsync("가");
        await s.WarehouseAsync("본사");
        var stuck = await s.WarehouseAsync("묶임", active: false);
        await s.WarehouseAsync("빈것", active: false);
        await s.MoveAsync(item, stuck, 4, "purchase_receipt", StockStatusSeed.Today);

        Assert.Equal(new[] { "본사" }, (await ListAsync(s)).Select(w => w.WhName));
        Assert.Equal(new[] { ("본사", true), ("묶임", false) }, (await ListAsync(s, stocked: true)).Select(w => (w.WhName, w.IsActive)));
        Assert.Equal(new[] { "본사", "묶임", "빈것" }.Order(), (await ListAsync(s, deleted: true)).Select(w => w.WhName).Order());
        Assert.Equal("본사", (await ListAsync(s, deleted: true))[0].WhName);
    }

    [Fact(DisplayName = "91-4 지운 창고의 4개를 본사로 옮기면 원장이 두 줄 늘고 옛 줄은 그대로, 지운 창고는 0 · 본사 +4")]
    public async Task StuckStock_MovesOut()
    {
        if (Skip("91-4")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var item = await s.ItemAsync("가");
        var (head, stuck) = (await s.WarehouseAsync("본사"), await s.WarehouseAsync("묶임", active: false));
        await s.MoveAsync(item, stuck, 4, "purchase_receipt", StockStatusSeed.Today);
        Task<string> OldAsync() => s.Db.QuerySingleAsync<string>("SELECT CONCAT_WS('/', ledger_id, warehouse_id, qty_in, qty_out, memo) FROM stock_ledger WHERE tenant_id = @T AND source_type = 'purchase_receipt'", new { s.T })!;
        var old = await OldAsync();

        await Stock(s).TransferStockAsync(s.T, "u", new StockTransferRequest { ItemId = item, FromWarehouseId = stuck, ToWarehouseId = head, Qty = 4 });

        Assert.Equal((0m, 4m), (await QtyAsync(s, item, stuck), await QtyAsync(s, item, head)));
        Assert.Equal(3, await s.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM stock_ledger WHERE tenant_id = @T", new { s.T }));
        Assert.Equal(old, await OldAsync());
        Assert.Equal(new[] { "본사" }, (await ListAsync(s, stocked: true)).Select(w => w.WhName));   // 다 옮긴 창고는 빠진다
    }

    [Fact(DisplayName = "91-5 지운 창고 · 없는 창고 · 남의 회사 창고로는 못 보내고 한 줄도 안 남김")]
    public async Task ClosedReceiver_Refused()
    {
        if (Skip("91-5")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        await using var x = await StockStatusSeed.OpenAsync(fx);
        var item = await s.ItemAsync("가");
        var head = await s.WarehouseAsync("본사");
        await s.MoveAsync(item, head, 4, "purchase_receipt", StockStatusSeed.Today);
        foreach (var to in new[] { await s.WarehouseAsync("지움", active: false), Guid.NewGuid().ToString(), await x.WarehouseAsync("남의것") })
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Stock(s).TransferStockAsync(s.T, "u",
                new StockTransferRequest { ItemId = item, FromWarehouseId = head, ToWarehouseId = to, Qty = 1 }));
            Assert.StartsWith("받는 창고가 삭제되었거나 없습니다.", ex.Message);
        }
        Assert.Equal(4m, await QtyAsync(s, item, head));
        Assert.Equal(1, await s.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM stock_ledger WHERE tenant_id = @T", new { s.T }));
    }
}

/// <summary>결함 91 — 창고 관리 화면이 서버의 까닭을 보이고 [다시 쓰기]가 있는지(화면은 띄우지 못해 글자로 본다).</summary>
public sealed class WarehouseManageScreenTests
{
    [Fact(DisplayName = "91-6 창고 관리 — 지운 창고까지 읽고 [다시 쓰기]가 있으며, 못 지운 까닭은 서버 글 그대로")]
    public void Screen_ShowsReasonAndRestore()
    {
        var page = StockTransferScreenTests.Web("Pages", "Stock", "WarehouseManagePage.razor");
        Assert.Contains("api/warehouses?includeDeleted=true", page);
        Assert.Contains("/restore\", null)", page);
        Assert.Contains(">다시 쓰기</MudButton>", page);
        Assert.DoesNotContain("삭제에 실패했습니다", page);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(page, @"ApiErrorText\.Extract\(").Count);
    }
}
