using System.Text.Json;
using Dapper;
using HitPan.Application.DTOs.Stock;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Web.Models;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>결함 89 — 이송 이력의 옮긴 사람과 모자랄 때의 글. 출하 DDL 로 만든 빈 DB.</summary>
[Collection("DeviceAndKeyGate")]
public sealed class StockTransferScreenGateTests(LegacyBalanceMatchDbFixture fx) : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private bool Skip(string name) => !fx.Available && DbGateEnvironment.SkipOrFail("StockTransferScreenGate " + name);
    private static StockService Stock(StockStatusSeed s) => new(null!, null!, s.Db, Mock.Of<IAuditService>());

    private static Task EmployeeAsync(StockStatusSeed s, string tenant, string user, string name) => s.Db.ExecuteAsync("""
        INSERT INTO employees (employee_id, tenant_id, user_id, emp_no, emp_name, emp_type, join_date, is_active, created_at, updated_at)
        VALUES (UUID(), @tenant, @user, LEFT(UUID(), 8), @name, 'regular', NOW(6), 1, NOW(6), NOW(6))
        """, new { tenant, user, name });

    [Fact(DisplayName = "89-1 옮긴 사람 = 우리 회사 사원 이름 · 사원이 없으면 사용자 이름 · 안 적힌 옛 줄은 빈칸 · 줄은 늘지 않음")]
    public async Task History_ShowsWho()
    {
        if (Skip("89-1")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var (item, a, b) = (await s.ItemAsync("가"), await s.WarehouseAsync("본사"), await s.WarehouseAsync("둘째"));
        await s.MoveAsync(item, a, 10, "purchase_receipt", StockStatusSeed.Today);
        var (staff, owner) = (Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
        await EmployeeAsync(s, s.T, staff, "김사원");
        await EmployeeAsync(s, Guid.NewGuid().ToString(), staff, "남의회사");   // 회사 조건이 빠지면 줄이 늘거나 이름이 바뀐다
        await s.Db.ExecuteAsync("""
            INSERT INTO users (user_id, tenant_id, user_name, email, password_hash, account_type, role, is_active, created_at, updated_at)
            VALUES (@owner, @T, '박대표', @owner, 'x', 'tenant_admin', 'tenant_admin', 1, NOW(6), NOW(6))
            """, new { owner, s.T });
        foreach (var (who, qty) in new[] { (staff, 1m), (owner, 2m), ("없는계정", 3m) })
            await Stock(s).TransferStockAsync(s.T, who, new StockTransferRequest { ItemId = item, FromWarehouseId = a, ToWarehouseId = b, Qty = qty });

        // 화면이 받는 그대로 — 서버 글을 화면 모델로 읽는다
        var json = JsonSerializer.Serialize(await Stock(s).GetTransferHistoryAsync(s.T, null, null), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var rows = JsonSerializer.Deserialize<List<StockTransferRow>>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal(new[] { (1m, "김사원"), (2m, "박대표"), (3m, "") }, rows.OrderBy(r => r.Qty).Select(r => (r.Qty, r.CreatedBy!)));
        Assert.All(rows, r => Assert.Equal(StockStatusSeed.Today.ToString("yyyy-MM-dd"), r.DateText));
    }

    [Fact(DisplayName = "89-2 9개 있는데 99개를 옮기면 두 수가 모두 든 쉬운 글로 거절")]
    public async Task Short_SaysBothNumbers()
    {
        if (Skip("89-2")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var (item, a, b) = (await s.ItemAsync("가"), await s.WarehouseAsync("본사"), await s.WarehouseAsync("둘째"));
        await s.MoveAsync(item, a, 9, "purchase_receipt", StockStatusSeed.Today);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Stock(s).TransferStockAsync(s.T, "u",
            new StockTransferRequest { ItemId = item, FromWarehouseId = a, ToWarehouseId = b, Qty = 99 }));
        Assert.Equal("보내는 창고에 재고가 모자랍니다. 지금 9개, 옮기려는 수량 99개.", ex.Message);
    }
}

/// <summary>결함 89 — DB 없이 재는 이송 화면의 고르기 규칙.</summary>
public sealed class StockTransferScreenTests
{
    internal static string Web(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "HitPan.Web"))) dir = dir.Parent;
        return File.ReadAllText(Path.Combine(new[] { dir!.FullName, "src", "HitPan.Web" }.Concat(parts).ToArray())).Replace("\r\n", "\n");
    }

    [Fact(DisplayName = "89-3 서버가 준 목록에서 그 상품 · 그 창고의 줄을 고르고, 줄이 없으면 0")]
    public void Available_PicksRightRow()
    {
        var server = new[]
        {
            new StockBalanceDto { ItemId = "A", ItemName = "볼트", WarehouseId = "W1", CurrentQty = 9m },
            new StockBalanceDto { ItemId = "A", ItemName = "볼트", WarehouseId = "W2", CurrentQty = 4m },
            new StockBalanceDto { ItemId = "B", ItemName = "볼트", WarehouseId = "W1", CurrentQty = 70m },   // 이름이 같은 다른 상품
        };
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var rows = JsonSerializer.Deserialize<List<StockBalanceRow>>(JsonSerializer.Serialize(server, web), web)!;
        Assert.Equal((9m, 4m, 70m, 0m), (StockTransferPick.AvailableQty(rows, "A", "W1"), StockTransferPick.AvailableQty(rows, "A", "W2"),
            StockTransferPick.AvailableQty(rows, "B", "W1"), StockTransferPick.AvailableQty(rows, "B", "W2")));

        TransferWarehouse[] all = [new() { Code = "W1", Name = "본사" }, new() { Code = "W2", Name = "둘째", IsActive = false }];
        Assert.Equal("W1", StockTransferPick.BestFrom(rows, "A", all));
        Assert.Equal("W2", StockTransferPick.BestFrom(rows, "A", all[1..]));   // 고를 수 있는 창고 안에서만
        Assert.Null(StockTransferPick.BestFrom(rows, "없음", all));
        Assert.Equal(new[] { "본사", "둘째 (삭제된 창고)" }, all.Select(w => w.FromLabel));
    }

    [Fact(DisplayName = "89-4 품목 칸 — 이름이 같은 상품이 둘이면 코드로 가르고, 하나뿐이면 이름만")]
    public void ItemLabel_SplitsSameName()
    {
        ItemListModel[] items = [new() { ItemName = "볼트", ItemCode = "B-1" }, new() { ItemName = "볼트", ItemCode = "B-2" }, new() { ItemName = "너트", ItemCode = "N-1" }];
        Assert.Equal(new[] { "볼트 [B-1]", "볼트 [B-2]", "너트" }, items.Select(i => StockTransferPick.ItemLabel(i, StockTransferPick.SameNames(items))));
    }

    [Fact(DisplayName = "89-5 이송 화면 — 서버가 안 받는 주소를 부르지 않고, 못 읽으면 못 읽었다고 하며, 지운 창고는 보내는 칸에만")]
    public void Screen_Wiring()
    {
        var page = Web("Pages", "Stock", "StockTransferPage.razor");
        Assert.DoesNotContain("api/stock/balance?", page);
        Assert.Contains("가용수량을 불러오지 못했습니다", page);
        var read = page[page.IndexOf("private async Task LoadAvailableQtyAsync", StringComparison.Ordinal)..page.IndexOf("private async Task TransferAsync", StringComparison.Ordinal)];
        Assert.DoesNotContain("Console.Error", read);                 // 노란 띠를 켜지 않는다
        Assert.Contains("_availableFailed = true;", read);
        Assert.Contains("api/warehouses?includeStocked=true", page);
        Assert.Contains("_warehouses.Where(w => w.IsActive && w.Code != _fromWarehouse)", page);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(page, @"@wh\.FromLabel"));

        foreach (var screen in new[] { page, Web("Pages", "Stock", "StockTransferStatusPage.razor") })
        {
            Assert.Contains("@context.CreatedBy", screen);
            Assert.Contains("@context.DateText", screen);
            Assert.DoesNotContain("Handler", screen);
        }
        Assert.Contains("r.DateText, r.ItemName", Web("Pages", "Stock", "StockTransferStatusPage.razor"));   // 엑셀
    }

    [Fact(DisplayName = "89-6 창고 칸 — 목록이 바뀌어도 고른 창고의 이름이 보이고(@key), 출고창고와 같아지면 입고창고를 비움")]
    public void WarehouseSelect_KeepsLabel()
    {
        var page = Web("Pages", "Stock", "StockTransferPage.razor");
        foreach (var screen in new[] { page, Web("Pages", "Stock", "StockAdjustPage.razor") })
        {
            var all = System.Text.RegularExpressions.Regex.Matches(screen, @"<MudSelectItem[^>]*@wh\.Code").Count;
            Assert.True(all > 0);
            Assert.Equal(all, System.Text.RegularExpressions.Regex.Matches(screen, @"<MudSelectItem @key=""wh\.Code"" Value=""@wh\.Code"">").Count);
        }
        Assert.Contains("if (_toWarehouse == _fromWarehouse) _toWarehouse = \"\";", page);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(page, @"ClearSameToWarehouse\(\);").Count);   // 손으로 바꿀 때 · 상품이 저절로 고를 때
    }
}
