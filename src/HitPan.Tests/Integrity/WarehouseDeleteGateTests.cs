using Dapper;
using HitPan.API.Controllers;
using HitPan.Application.DTOs.Stock;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Web.Models;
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
        // 남의 회사 창고 — 쓰는 것 하나, 지웠지만 재고가 남은 것 하나. 세 부르기 어디에도 안 나온다.
        await using var x = await StockStatusSeed.OpenAsync(fx);
        await x.WarehouseAsync("남의 창고");
        await x.MoveAsync(await x.ItemAsync("남의 상품"), await x.WarehouseAsync("남의 지운 창고", active: false), 4, "purchase_receipt", StockStatusSeed.Today);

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

    // ── 12-31 — 저장만 한 전표가 있는 창고 ──

    private static readonly Dictionary<string, (string Head, string Line, string Name)> Vouchers = new()
    {
        ["매입명세서"] = ("INSERT INTO purchase_receipts (receipt_id, tenant_id, receipt_no, partner_id, receipt_date, source_type, status, total_amount, vat_amount, created_at) VALUES (@id, @T, @no, @T, CURDATE(), 'direct', 'draft', 0, 0, NOW(6))",
            "INSERT INTO purchase_receipt_items (receipt_item_id, receipt_id, tenant_id, item_id, warehouse_id, qty, unit_price, supply_amount, vat_amount) VALUES (UUID(), @id, @T, @item, @wh, 1, 0, 0, 0)", "purchase_receipts.receipt_id"),
        ["거래명세서"] = ("INSERT INTO sales_deliveries (delivery_id, tenant_id, delivery_no, partner_id, delivery_date, source_type, status, total_amount, vat_amount, created_at, updated_at) VALUES (@id, @T, @no, @T, CURDATE(), 'direct', 'draft', 0, 0, NOW(6), NOW(6))",
            "INSERT INTO sales_delivery_items (delivery_item_id, delivery_id, tenant_id, item_id, warehouse_id, qty, unit_price, supply_amount, vat_amount) VALUES (UUID(), @id, @T, @item, @wh, 1, 0, 0, 0)", "sales_deliveries.delivery_id"),
        ["매입반품"] = ("INSERT INTO purchase_returns (return_id, tenant_id, return_no, partner_id, return_date, status) VALUES (@id, @T, @no, @T, CURDATE(), 'draft')",
            "INSERT INTO purchase_return_items (return_item_id, return_id, tenant_id, item_id, warehouse_id, qty, unit_price, supply_amount, vat_amount) VALUES (UUID(), @id, @T, @item, @wh, 1, 0, 0, 0)", "purchase_returns.return_id"),
        ["판매반품"] = ("INSERT INTO sales_returns (return_id, tenant_id, return_no, partner_id, return_date, status) VALUES (@id, @T, @no, @T, CURDATE(), 'draft')",
            "INSERT INTO sales_return_items (return_item_id, return_id, tenant_id, item_id, warehouse_id, qty, unit_price, supply_amount, vat_amount) VALUES (UUID(), @id, @T, @item, @wh, 1, 0, 0, 0)", "sales_returns.return_id"),
    };

    private static Task PartnerAsync(StockStatusSeed s) => s.Db.ExecuteAsync("""
        INSERT IGNORE INTO partners (partner_id, tenant_id, partner_code, partner_name, partner_type, is_active, created_at, updated_at)
        VALUES (@T, @T, 'P', '거래처', 'both', 1, NOW(6), NOW(6))
        """, new { s.T });

    private static async Task<string> DraftAsync(StockStatusSeed s, string kind, string no, string item, string wh)
    {
        var id = Guid.NewGuid().ToString();
        await s.Db.ExecuteAsync(Vouchers[kind].Head, new { id, s.T, no });
        await s.Db.ExecuteAsync(Vouchers[kind].Line, new { id, s.T, item, wh });
        return id;
    }

    [Theory(DisplayName = "91-7 🔴 저장만 한 전표가 쓰는 창고는 전표 번호를 말하고 안 지움 · 확정 · 취소 · 삭제한 전표와 다른 창고의 전표는 안 막음")]
    [InlineData("매입명세서")]
    [InlineData("거래명세서")]
    [InlineData("매입반품")]
    [InlineData("판매반품")]
    public async Task DraftVoucher_Refused(string kind)
    {
        if (Skip("91-7")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        await PartnerAsync(s);
        var (used, other) = (await s.WarehouseAsync("쓰는 곳"), await s.WarehouseAsync("다른 곳"));
        var item = await s.ItemAsync("가");
        var id = await DraftAsync(s, kind, "전-0001", item, used);

        Assert.Equal($"저장만 한 전표가 이 창고를 쓰고 있어 지울 수 없습니다. {kind} 전-0001. 먼저 확정하거나 지운 뒤 다시 지워 주세요.", await RefusedAsync(s, used));
        await s.MoveAsync(item, used, 4, "purchase_receipt", StockStatusSeed.Today);
        var text = await RefusedAsync(s, used);
        Assert.Contains("재고가 1품목 4개 남아 있어", text);
        Assert.Contains("전-0001", text);
        await s.MoveAsync(item, used, -4, "sales_delivery", StockStatusSeed.Today);
        Assert.IsType<OkResult>(await Api(s).Delete(other, default));

        var key = Vouchers[kind].Name.Split('.');
        var done = new List<string> { "status = 'confirmed'", "status = 'cancelled'" };
        if (kind != "매입명세서") done.Add("status = 'draft', is_deleted = 1");   // 매입명세서는 지우면 줄이 없어진다
        foreach (var set in done)
        {
            await s.Db.ExecuteAsync($"UPDATE {key[0]} SET {set} WHERE {key[1]} = @id", new { id });
            Assert.IsType<OkResult>(await Api(s).Delete(used, default));
            await s.Db.ExecuteAsync("UPDATE warehouses SET is_active = 1 WHERE warehouse_id = @used", new { used });
        }
    }

    [Fact(DisplayName = "91-8 저장만 한 전표가 많으면 앞의 다섯과 「외 n건」 · 한 전표에 줄이 여럿이어도 한 번 · 남의 회사 전표는 안 막음")]
    public async Task ManyDrafts_Few()
    {
        if (Skip("91-8")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        await using var x = await StockStatusSeed.OpenAsync(fx);
        await PartnerAsync(s); await PartnerAsync(x);
        var (used, free) = (await s.WarehouseAsync("쓰는 곳"), await s.WarehouseAsync("남이 적은 곳"));
        var item = await s.ItemAsync("가");
        for (var i = 1; i <= 7; i++)
        {
            var id = await DraftAsync(s, "거래명세서", $"거-{i:0000}", item, used);
            if (i == 1) await s.Db.ExecuteAsync(Vouchers["거래명세서"].Line, new { id, s.T, item, wh = used });
        }
        await DraftAsync(x, "거래명세서", "남-0001", await x.ItemAsync("남"), free);

        Assert.Contains("거래명세서 거-0001 / 거래명세서 거-0002 / 거래명세서 거-0003 / 거래명세서 거-0004 / 거래명세서 거-0005 외 2건.", await RefusedAsync(s, used));
        Assert.IsType<OkResult>(await Api(s).Delete(free, default));
    }

    [Theory(DisplayName = "91-9 🔴 전표를 저장하는 중에 창고를 지우면 저장이 끝난 뒤를 보고 거절한다 — 지운 창고를 쓰는 전표가 안 생긴다(연결 둘)")]
    [InlineData("매입명세서")]
    [InlineData("거래명세서")]
    [InlineData("매입반품")]
    [InlineData("판매반품")]
    public async Task DraftBeingSaved_Refused(string kind)
    {
        if (Skip("91-9")) return;
        foreach (var lineFirst in new[] { true, false })
        {
            await using var s = await StockStatusSeed.OpenAsync(fx);
            await using var saver = await StockStatusSeed.OpenAsync(fx);
            await PartnerAsync(s);
            var (wh, item) = (await s.WarehouseAsync("쓰는 곳"), await s.ItemAsync("가"));
            var id = Guid.NewGuid().ToString();

            await using var tx = await saver.Db.BeginTransactionAsync();
            await saver.Db.ExecuteAsync(Vouchers[kind].Head, new { id, s.T, no = "전-0001" }, tx);
            if (lineFirst) await saver.Db.ExecuteAsync(Vouchers[kind].Line, new { id, s.T, item, wh }, tx);
            var delete = Task.Run(() => Api(s).Delete(wh, default));
            await Task.WhenAny(delete, Task.Delay(1500));
            if (!lineFirst) await saver.Db.ExecuteAsync(Vouchers[kind].Line, new { id, s.T, item, wh }, tx);   // 머리와 줄 사이에 끼어든 때
            await tx.CommitAsync();

            Assert.IsType<ConflictObjectResult>(await delete);
            Assert.True(await ActiveAsync(s, wh), $"{kind} · 줄 먼저 {lineFirst}: 저장된 전표가 지운 창고를 쓴다");
        }
    }

    [Fact(DisplayName = "91-10 🔴 삭제된 상품의 재고가 남은 창고 — 실사의 품목 칸에만 그 상품이 나오고, 0으로 맞추면 창고가 지워진다")]
    public async Task DeletedItemStock_CanBeCleared()
    {
        if (Skip("91-10")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        await using var x = await StockStatusSeed.OpenAsync(fx);
        var wh = await s.WarehouseAsync("둘째");
        var (live, plus, minus) = (await s.ItemAsync("쓰는 것"), await s.ItemAsync("삭제 · 남음", deleted: true, active: false), await s.ItemAsync("삭제 · 마이너스", deleted: true, active: false));
        await s.ItemAsync("삭제 · 재고 없음", deleted: true, active: false);
        await s.MoveAsync(plus, wh, 4, "purchase_receipt", StockStatusSeed.Today);
        await s.MoveAsync(minus, wh, -2, "sales_delivery", StockStatusSeed.Today);
        await s.MoveAsync(live, await s.WarehouseAsync("첫째"), 7, "purchase_receipt", StockStatusSeed.Today);   // 쓰는 상품은 재고가 있어도 두 번 나오지 않는다
        await x.MoveAsync(await x.ItemAsync("남의 삭제", deleted: true), await x.WarehouseAsync("남"), 4, "purchase_receipt", StockStatusSeed.Today);

        async Task<List<(string, bool, decimal)>> PickAsync(bool withDeleted)
        {
            var http = new DefaultHttpContext();
            http.Items["TenantId"] = s.T;
            var api = new ItemController(new ItemService(s.Db, Mock.Of<IAuditService>(), Mock.Of<IServiceProvider>())) { ControllerContext = new ControllerContext { HttpContext = http } };
            var rows = (List<HitPan.Application.DTOs.Item.ItemListDto>)Assert.IsType<OkObjectResult>(await api.GetList(null, null, null, false, default, withDeleted)).Value!;
            return rows.Select(r => (r.ItemName, r.IsDeleted, r.CurrentStock)).Order().ToList();
        }
        Assert.Equal(new[] { ("쓰는 것", false, 7m) }, await PickAsync(false));   // 매입 · 판매의 품목 칸
        Assert.Equal(new[] { ("삭제 · 남음", true, 4m), ("삭제 · 마이너스", true, -2m), ("쓰는 것", false, 7m) }.Order(), await PickAsync(true));

        var text = await RefusedAsync(s, wh);
        Assert.Contains("2품목은 삭제된 상품입니다. 삭제된 상품은 재고 실사에서 실사수량을 0으로 맞춰 주세요.", text);
        foreach (var item in new[] { plus, minus })
            await Stock(s).AdjustStockAsync(s.T, "u", new StockAdjustRequest { ItemId = item, WarehouseId = wh, ActualQty = 0, Reason = "정리" });
        Assert.Single(await PickAsync(true));
        Assert.IsType<OkResult>(await Api(s).Delete(wh, default));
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

    [Fact(DisplayName = "91-11 재고 실사의 품목 칸 — 삭제된 상품은 표시가 붙고 이름이 같아도 갈린다. 다른 화면은 삭제된 상품을 부르지 않는다")]
    public void AdjustScreen_PicksDeletedItem()
    {
        ItemListModel[] items = [new() { ItemId = "1", ItemName = "볼트", ItemCode = "B-1" }, new() { ItemId = "2", ItemName = "볼트", ItemCode = "B-2", IsDeleted = true }, new() { ItemId = "3", ItemName = "너트", IsDeleted = true }];
        Assert.Equal(new[] { "볼트 [B-1]", "볼트 [B-2] (삭제된 상품)", "너트 (삭제된 상품)" }, items.Select(i => StockTransferPick.ItemLabel(i, StockTransferPick.SameNames(items))));

        var page = StockTransferScreenTests.Web("Pages", "Stock", "StockAdjustPage.razor");
        Assert.Contains("ItemsApi.GetListAsync(includeDeletedStocked: true)", page);
        Assert.Contains("ItemId = _selectedItem.ItemId,", page);   // 이름이 아니라 고른 상품의 번호
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(dir!.FullName, "src", "HitPan.Web"))) dir = dir.Parent;
        var web = Path.Combine(dir.FullName, "src", "HitPan.Web");
        var users = new[] { "Pages", "Components" }.SelectMany(d => Directory.EnumerateFiles(Path.Combine(web, d), "*.razor*", SearchOption.AllDirectories))
            .Where(f => File.ReadAllText(f).Contains("includeDeletedStocked", StringComparison.Ordinal)).Select(Path.GetFileName);
        Assert.Equal(new[] { "StockAdjustPage.razor" }, users);
    }

    [Fact(DisplayName = "91-12 재고 실사의 창고 칸 — 지웠지만 재고가 남은 창고도 「(삭제된 창고)」를 붙여 나온다")]
    public void AdjustScreen_PicksDeletedWarehouse()
    {
        var page = StockTransferScreenTests.Web("Pages", "Stock", "StockAdjustPage.razor");
        Assert.Contains("GetFromJsonAsync<List<TransferWarehouse>>(\"api/warehouses?includeStocked=true\")", page);
        Assert.Contains("<MudSelectItem @key=\"wh.Code\" Value=\"@wh.Code\">@wh.FromLabel</MudSelectItem>", page);
        Assert.DoesNotContain("WarehouseOption", page);
        Assert.Equal("묶임 (삭제된 창고)", new TransferWarehouse { Name = "묶임", IsActive = false }.FromLabel);
    }
}
