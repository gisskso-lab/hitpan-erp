using System.Text.Json;
using Dapper;
using HitPan.Application.Common;
using HitPan.Application.DTOs.Stock;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Web.Models;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261229 결함 51 — 재고 실사: 기록 한 줄 · 원장 · 재고 · 분개가 한 거래로 적히고, 이력이 그 기록을 읽는지.
/// 출하 DDL 로 만든 격리 DB 에서 진짜 <see cref="StockService"/> 를 부른다.
/// </summary>
[Collection("DeviceAndKeyGate")]
public sealed class StockAdjustJournalGateTests : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private readonly LegacyBalanceMatchDbFixture _fx;
    public StockAdjustJournalGateTests(LegacyBalanceMatchDbFixture fx) => _fx = fx;

    private readonly string T = Guid.NewGuid().ToString();
    private readonly string Wh = Guid.NewGuid().ToString();
    private const string Uid = "gate-stock-adjust";

    [Theory(DisplayName = "결함 51 장부 14 → 실사 13 · 단가 1,000 — 기록 14 · 13 · −1, 감모손실 1,000 / 그 품목의 집 계정 1,000")]
    [InlineData("product", "50100")]
    [InlineData("material", "14600")]
    [InlineData("finished", "15000")]
    public async Task Decrease_PostsShortageLoss(string itemType, string home)
    {
        await using var db = await OpenAsync(nameof(Decrease_PostsShortageLoss));
        if (db is null) return;
        var item = await SeedAsync(db, itemType, qty: 14m, avgCost: 1_000m);

        var result = await Service(db).AdjustStockAsync(T, Uid, Req(item, 13m, "파손"));

        Assert.Equal((14m, 13m, -1m, "decrease", "파손"), (result.BeforeQty, result.ActualQty, result.DiffQty, result.AdjustType, result.Reason));
        var log = await db.QuerySingleAsync<(string Id, decimal B, decimal A, decimal D, decimal Cost, string Reason, string Source)>(
            "SELECT adjust_id, before_qty, after_qty, adjust_qty, before_cost, reason, source_type FROM stock_adjust_logs WHERE tenant_id=@T", new { T });
        Assert.Equal((14m, 13m, -1m, 1_000m, "파손", "stock_adjustment"), (log.B, log.A, log.D, log.Cost, log.Reason, log.Source));

        // 원장 이름은 전부터 쓰던 adjustment 그대로 · 번호는 기록 · 원장 · 분개가 하나
        var ledger = await db.QuerySingleAsync<(string Source, string Id, decimal In, decimal Out, decimal Cost, decimal Amount, string Day)>(
            "SELECT source_type, source_id, qty_in, qty_out, unit_cost, supply_amount, CONCAT(ledger_date, ' ', ym) FROM stock_ledger WHERE tenant_id=@T", new { T });
        Assert.Equal(("adjustment", log.Id, 0m, 1m, 1_000m, 1_000m), (ledger.Source, ledger.Id, ledger.In, ledger.Out, ledger.Cost, ledger.Amount));
        Assert.Equal(BusinessDate.Now.ToString("yyyy-MM-dd yyyy-MM"), ledger.Day);
        Assert.Equal(13m, await db.ExecuteScalarAsync<decimal>("SELECT current_qty FROM item_stock WHERE tenant_id=@T AND item_id=@I", new { T, I = item }));

        Assert.Equal(new[] { ("95900", 1_000m, 0m), (home, 0m, 1_000m) }, await LinesAsync(db, log.Id));
    }

    [Fact(DisplayName = "결함 51 늘어난 재고는 반대로 — 집 계정 / 감모손실. 평균 단가가 0 이면 매입단가로 셈")]
    public async Task Increase_PostsOpposite_UsingPurchasePrice()
    {
        await using var db = await OpenAsync(nameof(Increase_PostsOpposite_UsingPurchasePrice));
        if (db is null) return;
        var item = await SeedAsync(db, "product", qty: 10m, avgCost: 0m, purchasePrice: 700m);

        await Service(db).AdjustStockAsync(T, Uid, Req(item, 12.5m, " "));

        var (id, reason) = await db.QuerySingleAsync<(string, string)>("SELECT adjust_id, reason FROM stock_adjust_logs WHERE tenant_id=@T", new { T });
        Assert.Equal("재고 실사 조정", reason);
        Assert.Equal(new[] { ("50100", 1_750m, 0m), ("95900", 0m, 1_750m) }, await LinesAsync(db, id));
    }

    [Fact(DisplayName = "결함 51 사유 200자는 그대로 저장되고(분개 글은 앞말을 붙여 200자까지), 201자는 쉬운 글로 거절하고 아무것도 안 남긴다")]
    public async Task Reason_UpTo200()
    {
        await using var db = await OpenAsync(nameof(Reason_UpTo200));
        if (db is null) return;
        var item = await SeedAsync(db, "product", qty: 14m, avgCost: 1_000m);
        var text = new string('가', 200);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Service(db).AdjustStockAsync(T, Uid, Req(item, 13m, text + "나")));
        Assert.Equal(StockAdjustTests.ReasonTooLong, ex.Message);
        Assert.Equal((0, 0, 0), await CountsAsync(db));

        await Service(db).AdjustStockAsync(T, Uid, Req(item, 13m, text));

        Assert.Equal((text, text, ("재고 실사: " + text)[..200]), await db.QuerySingleAsync<(string, string, string)>("""
            SELECT (SELECT reason FROM stock_adjust_logs WHERE tenant_id=@T), (SELECT memo FROM stock_ledger WHERE tenant_id=@T),
                   (SELECT description FROM journal_entries WHERE tenant_id=@T)
            """, new { T }));
    }

    [Fact(DisplayName = "결함 51 센 수량이 장부와 같으면 기록 한 줄만 — 원장 · 분개 0")]
    public async Task Match_LeavesOneLogOnly()
    {
        await using var db = await OpenAsync(nameof(Match_LeavesOneLogOnly));
        if (db is null) return;
        var item = await SeedAsync(db, "product", qty: 13m, avgCost: 1_000m);

        var result = await Service(db).AdjustStockAsync(T, Uid, Req(item, 13m, "월말 실사"));

        Assert.Equal("match", result.AdjustType);
        Assert.Equal((1, 0, 0), await CountsAsync(db));
        var row = Assert.Single(await Service(db).GetAdjustHistoryAsync(T, null, null));
        Assert.Equal((13m, 13m, 0m, "match", "월말 실사"), (row.BeforeQty, row.ActualQty, row.DiffQty, row.AdjustType, row.Reason));
    }

    [Fact(DisplayName = "결함 51 단가를 모르는 품목 — 재고와 원장은 바뀌고 0원 분개는 안 적음")]
    public async Task ZeroCost_NoJournal()
    {
        await using var db = await OpenAsync(nameof(ZeroCost_NoJournal));
        if (db is null) return;
        var item = await SeedAsync(db, "product", qty: 5m, avgCost: 0m);

        await Service(db).AdjustStockAsync(T, Uid, Req(item, 3m));

        Assert.Equal((1, 1, 0), await CountsAsync(db));
    }

    [Fact(DisplayName = "결함 51 분개가 실패하면(계정 없음) 기록 · 원장 · 재고가 모두 그대로")]
    public async Task JournalFails_NothingChanges()
    {
        await using var db = await OpenAsync(nameof(JournalFails_NothingChanges));
        if (db is null) return;
        var item = await SeedAsync(db, "product", qty: 14m, avgCost: 1_000m);
        await db.ExecuteAsync("DELETE FROM accounts WHERE tenant_id=@T AND account_code='95900'", new { T });

        await Assert.ThrowsAsync<MySqlException>(() => Service(db).AdjustStockAsync(T, Uid, Req(item, 13m)));

        Assert.Equal((0, 0, 0), await CountsAsync(db));
        Assert.Equal(14m, await db.ExecuteScalarAsync<decimal>("SELECT current_qty FROM item_stock WHERE tenant_id=@T AND item_id=@I", new { T, I = item }));
    }

    [Fact(DisplayName = "결함 51 · 60 이번 달을 마감했으면 차이가 없는 실사도 거절하고 아무것도 안 남긴다")]
    public async Task ClosedMonth_Refused()
    {
        await using var db = await OpenAsync(nameof(ClosedMonth_Refused));
        if (db is null) return;
        var item = await SeedAsync(db, "product", qty: 14m, avgCost: 1_000m);
        await db.ExecuteAsync("INSERT INTO monthly_closing (closing_id, tenant_id, `year_month`, status) VALUES (UUID(), @T, @Ym, 'closed')",
            new { T, Ym = BusinessDate.Now.ToString("yyyyMM") });

        foreach (var qty in new[] { 13m, 14m })
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Service(db).AdjustStockAsync(T, Uid, Req(item, qty)));
            Assert.Contains("마감된 기간", ex.Message);
        }
        Assert.Equal((0, 0, 0), await CountsAsync(db));
    }

    [Fact(DisplayName = "결함 51 이력 — 새 실사는 한 줄, 옛 실사(원장에만 있음)는 장부 · 실사 수량 없이 이어 보이고, 조립 줄 · 지운 상품은 안 보임")]
    public async Task History_NewOnce_OldWithoutQty()
    {
        await using var db = await OpenAsync(nameof(History_NewOnce_OldWithoutQty));
        if (db is null) return;
        var item = await SeedAsync(db, "product", qty: 14m, avgCost: 1_000m);
        await Service(db).AdjustStockAsync(T, Uid, Req(item, 13m, "새 실사"));
        await db.ExecuteAsync("""
            INSERT INTO stock_ledger (tenant_id, item_id, warehouse_id, ledger_date, ym, move_type, source_type, source_id, qty_in, qty_out, memo) VALUES
              (@T, @I, @Wh, '2026-10-05', '2026-10', 'out', 'adjustment', UUID(), 0, 3, '옛 실사'),
              (@T, UUID(), @Wh, '2026-10-05', '2026-10', 'out', 'adjustment', UUID(), 0, 9, '지운 상품의 옛 실사');
            INSERT INTO stock_adjust_logs (adjust_id, tenant_id, item_id, warehouse_id, before_qty, after_qty, adjust_qty, before_cost, after_cost, reason, user_id, source_type, created_at) VALUES
              (UUID(), @T, @I, @Wh, 5, 4, -1, 0, 0, 'BOM생산: 조립', 'U', NULL, NOW(6)),
              (UUID(), @T, UUID(), @Wh, 5, 4, -1, 0, 0, '지운 상품의 새 실사', 'U', 'stock_adjustment', NOW(6));
            """, new { T, I = item, Wh });

        var rows = await Service(db).GetAdjustHistoryAsync(T, null, null);

        Assert.Equal(new[] { "새 실사", "옛 실사" }, rows.Select(r => r.Reason));
        Assert.Equal((14m, 13m, -1m), (rows[0].BeforeQty, rows[0].ActualQty, rows[0].DiffQty));
        Assert.Equal(((decimal?)null, (decimal?)null, -3m, "decrease"), (rows[1].BeforeQty, rows[1].ActualQty, rows[1].DiffQty, rows[1].AdjustType));

        // 끝 날짜의 실사도 나온다(적은 시각이 그날 자정 뒤라도)
        Assert.Equal("새 실사", Assert.Single(await Service(db).GetAdjustHistoryAsync(T, BusinessDate.Today, BusinessDate.Today)).Reason);
        Assert.Equal("옛 실사", Assert.Single(await Service(db).GetAdjustHistoryAsync(T, new DateTime(2026, 10, 1), new DateTime(2026, 10, 5))).Reason);
    }

    // ── 받침 ──────────────────────────────────────────────────────────────

    private async Task<MySqlConnection?> OpenAsync(string gate)
    {
        if (!_fx.Available) { DbGateEnvironment.SkipOrFail("StockAdjustJournalGate " + gate); return null; }
        var db = new MySqlConnection(_fx.DbConnString());
        await db.OpenAsync();
        return db;
    }

    private static StockService Service(MySqlConnection db) =>
        new(Mock.Of<IUnitOfWork>(), Mock.Of<ICurrentTenant>(), db, Mock.Of<IAuditService>());

    private StockAdjustRequest Req(string item, decimal qty, string? reason = null) =>
        new() { ItemId = item, WarehouseId = Wh, ActualQty = qty, Reason = reason };

    private async Task<string> SeedAsync(MySqlConnection db, string itemType, decimal qty, decimal avgCost, decimal purchasePrice = 0m)
    {
        foreach (var code in AutoJournalHelper.AutoPostedAccountCodes)
            await db.ExecuteAsync("INSERT INTO accounts (account_code, tenant_id, account_name, account_type) VALUES (@C, @T, @C, 'asset')", new { C = code, T });
        await db.ExecuteAsync("""
            INSERT INTO warehouses (warehouse_id, tenant_id, wh_code, wh_name, wh_type, is_active, created_at, updated_at)
            VALUES (@Wh, @T, 'MAIN', '기본창고', 'main', 1, NOW(6), NOW(6))
            """, new { Wh, T });
        var item = await CommonJournalGateTests.InsertItemAsync(db, T, itemType);
        await db.ExecuteAsync("""
            UPDATE items SET purchase_price = @Price WHERE item_id = @I;
            INSERT INTO item_stock (stock_id, tenant_id, item_id, warehouse_id, current_qty, avg_cost) VALUES (UUID(), @T, @I, @Wh, @Qty, @Cost);
            """, new { Price = purchasePrice, I = item, T, Wh, Qty = qty, Cost = avgCost });
        return item;
    }

    private async Task<(string, decimal, decimal)[]> LinesAsync(MySqlConnection db, string adjustId) =>
        (await db.QueryAsync<(string, decimal, decimal)>("""
            SELECT l.account_code, l.debit_amount, l.credit_amount
              FROM journal_entries e JOIN journal_lines l ON l.entry_id = e.entry_id
             WHERE e.tenant_id = @T AND e.source_type = 'stock_adjustment' AND e.source_id = @Id ORDER BY l.line_id
            """, new { T, Id = adjustId })).ToArray();

    /// <summary>기록 표 · 원장 · 분개의 줄 수.</summary>
    private Task<(int, int, int)> CountsAsync(MySqlConnection db) => db.QuerySingleAsync<(int, int, int)>("""
        SELECT CAST((SELECT COUNT(*) FROM stock_adjust_logs WHERE tenant_id=@T) AS SIGNED),
               CAST((SELECT COUNT(*) FROM stock_ledger WHERE tenant_id=@T) AS SIGNED),
               CAST((SELECT COUNT(*) FROM journal_entries WHERE tenant_id=@T) AS SIGNED)
        """, new { T });
}

/// <summary>결함 51 — DB 없이 재는 것: 서비스가 적는 값과 차례, 화면 모델이 서버 답을 읽는지.</summary>
public sealed class StockAdjustTests
{
    internal const string ReasonTooLong = "조정 사유는 200자까지 적을 수 있습니다. 줄여서 다시 시도해 주세요.";

    /// <summary>실사가 먼저 잠그고 읽는 창고 · 상품 줄 — 둘 다 쓰는 것으로 답한다.</summary>
    private static ScriptedRows? OpenMasters(string sql)
        => sql.Contains("FROM warehouses WHERE") ? new ScriptedRows("wh_name,is_active", new object?[] { "기본창고", true })
            : sql.Contains("is_deleted FROM items") ? new ScriptedRows("item_name,is_deleted", new object?[] { "나사", false })
            : null;

    [Theory(DisplayName = "결함 51 조정 사유 — 앞뒤 빈칸을 뺀 200자까지 받고, 넘으면 거래를 열기 전에 거절한다. 활동 기록에도 같은 글이 간다")]
    [InlineData(200, true)]
    [InlineData(201, false)]
    public async Task Reason_Limit(int length, bool saved)
    {
        var db = new ScriptedConnection((sql, _) => sql.Contains("FROM item_stock") ? new ScriptedRows("Qty,Cost", new object?[] { 13m, 1_000m }) : OpenMasters(sql));
        var audit = new Mock<IAuditService>();
        var text = new string('가', length);
        var adjust = () => new StockService(Mock.Of<IUnitOfWork>(), Mock.Of<ICurrentTenant>(), db, audit.Object)
            .AdjustStockAsync("T", "U", new StockAdjustRequest { ItemId = "I", WarehouseId = "W", ActualQty = 13m, Reason = new string(' ', 400) + text + " " });

        if (!saved)
        {
            Assert.Equal(ReasonTooLong, (await Assert.ThrowsAsync<InvalidOperationException>(adjust)).Message);
            Assert.Empty(db.Writes);
            Assert.Equal((0, 0), (db.Commits, db.Rollbacks));
            return;
        }
        await adjust();
        Assert.Equal(text, Assert.Single(db.WritesTo("INSERT INTO stock_adjust_logs"))["Reason"]);
        audit.Verify(a => a.LogAsync("adjust", "stock", "I", null, It.IsAny<string>(), text, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory(DisplayName = "결함 51 실사 한 번이 적는 것 — 14→13 은 기록 · 원장 · 재고 · 분개, 13→13 은 기록만")]
    [InlineData(14, 13)]
    [InlineData(13, 13)]
    public async Task Adjust_WritesUnderOneNumber(int book, int counted)
    {
        var db = new ScriptedConnection((sql, _) =>
            sql.Contains("FROM item_stock") ? new ScriptedRows("Qty,Cost", new object?[] { (decimal)book, 1_000m })
            : sql.Contains("item_type FROM items") ? new ScriptedRows("item_id,item_type", new object?[] { "I", "material" })
            : sql.Contains("SUM(debit_amount)") ? new ScriptedRows("Debit,Credit", new object?[] { 1_000m, 1_000m })
            : OpenMasters(sql));

        await new StockService(Mock.Of<IUnitOfWork>(), Mock.Of<ICurrentTenant>(), db, Mock.Of<IAuditService>())
            .AdjustStockAsync("T", "U", new StockAdjustRequest { ItemId = "I", WarehouseId = "W", ActualQty = counted });

        var log = Assert.Single(db.WritesTo("INSERT INTO stock_adjust_logs"));
        Assert.Equal(((decimal)book, (decimal)counted, "stock_adjustment"), ((decimal)log["BeforeQty"]!, (decimal)log["AfterQty"]!, (string)log["SourceType"]!));
        Assert.Equal((1, 0), (db.Commits, db.Rollbacks));
        if (book == counted) { Assert.Single(db.Writes); return; }

        Assert.Equal(log["AdjustId"], Assert.Single(db.WritesTo("INSERT INTO stock_ledger"))["SourceId"]);
        Assert.Equal(log["AdjustId"], Assert.Single(db.WritesTo("INSERT INTO journal_entries"))["SourceId"]);
        Assert.Equal(new[] { ("95900", 1_000m, 0m), ("14600", 0m, 1_000m) },
            db.WritesTo("INSERT INTO journal_lines").Select(l => ((string)l["AccountCode"]!, (decimal)l["Debit"]!, (decimal)l["Credit"]!)));
    }

    [Fact(DisplayName = "결함 51 서버가 준 이력을 화면이 읽는다 — 날짜 · 장부 · 실사 · 차이 · 종류 · 사유")]
    public void ServerHistory_ReadByScreenModel()
    {
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var rows = JsonSerializer.Deserialize<List<StockAdjustRow>>(JsonSerializer.Serialize(new List<StockAdjustResultDto>
        {
            new() { ItemName = "나사", WarehouseName = "기본창고", BeforeQty = 14m, ActualQty = 13m, DiffQty = -1m, AdjustType = "decrease", AdjustedAt = new DateTime(2026, 12, 29, 1, 0, 0), Reason = "파손" },
            new() { ItemName = "옛것", DiffQty = 3m, AdjustType = "increase" },
            new() { AdjustType = "match" },
        }, web), web)!;

        Assert.Equal(("나사", "기본창고", "14.0", "13.0", "-1.0", "줄어듦", "2026-12-29", "파손"),
            (rows[0].ItemName, rows[0].WarehouseName, StockAdjustRow.QtyText(rows[0].BeforeQty), StockAdjustRow.QtyText(rows[0].ActualQty),
             StockAdjustRow.QtyText(rows[0].DiffQty), rows[0].AdjustTypeText, rows[0].AdjustedAt.ToString("yyyy-MM-dd"), rows[0].Reason));
        Assert.Equal(("—", "—", "늘어남"), (StockAdjustRow.QtyText(rows[1].BeforeQty), StockAdjustRow.QtyText(rows[1].ActualQty), rows[1].AdjustTypeText));
        Assert.Equal("같음", rows[2].AdjustTypeText);
    }
}
