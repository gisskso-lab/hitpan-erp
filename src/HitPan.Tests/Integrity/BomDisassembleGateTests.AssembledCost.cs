using Dapper;
using HitPan.Application.DTOs.Bom;
using HitPan.Application.DTOs.Stock;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261231 — 해체는 「조립할 때 실제로 쓴 자재와 그때 금액」으로 되돌린다(<c>DF-E-051-⑶ · ⑷</c> · <c>DF-E-050-⑥</c>).
/// </summary>
/// <remarks>따로 안 적으면 자재 X 1개 · 1,000원 · Loss 5% 인 BOM 이다. 10개를 조립하면 X 11개를 쓴다.</remarks>
public sealed partial class BomDisassembleGateTests
{
    // ── 받침 ──────────────────────────────────────────────────────────────
    private const string Shortage = "완제품 재고";

    private async Task SeedOneMaterialAsync(MySqlConnection db, decimal loss = 5m, decimal qty = 1m, decimal price = 1_000m, decimal stock = 1_000m)
    {
        await SeedAsync(db);
        await db.ExecuteAsync("""
            DELETE FROM bom_items WHERE bom_id=@B AND material_item_id=@Y;
            UPDATE bom_items SET qty=@Qty, loss_rate=@Loss WHERE bom_id=@B;
            """, new { B = BomId, Y, Qty = qty, Loss = loss });
        await SetPriceAsync(db, X, price);
        if (stock > 0m) await SeedStockAsync(db, X, WhA, stock);
    }

    private Task SetPriceAsync(MySqlConnection db, string item, decimal price) =>
        db.ExecuteAsync("UPDATE items SET purchase_price=@Price WHERE item_id=@I", new { Price = price, I = item });

    private Task SetDefaultWarehouseAsync(MySqlConnection db, string item, string? wh) =>
        db.ExecuteAsync("UPDATE items SET default_warehouse_id=@W WHERE item_id=@I", new { W = wh, I = item });

    /// <summary>조립 · 해체가 아닌 들고 남(판매 · 구매). 재고와 원장을 같이 적는다.</summary>
    private Task MoveAsync(MySqlConnection db, string item, string wh, decimal diff) => db.ExecuteAsync("""
        INSERT INTO item_stock (stock_id, tenant_id, item_id, warehouse_id, current_qty) VALUES (UUID(), @T, @I, @W, @Q)
        ON DUPLICATE KEY UPDATE current_qty = current_qty + @Q;
        INSERT INTO stock_ledger (tenant_id, item_id, warehouse_id, ledger_date, ym, move_type, source_type, source_id, qty_in, qty_out)
        VALUES (@T, @I, @W, '2026-01-02', '2026-01', IF(@Q > 0, 'in', 'out'), 'gate_move', UUID(), GREATEST(@Q, 0), GREATEST(-@Q, 0));
        """, new { T, I = item, W = wh, Q = diff });

    /// <summary>해체로 돌아온 그 자재의 수량과 금액.</summary>
    private Task<(decimal Qty, decimal Amount)> ReturnedAsync(MySqlConnection db, string item) => db.QuerySingleAsync<(decimal, decimal)>($"""
        SELECT COALESCE(SUM(qty_in), 0), COALESCE(SUM(supply_amount), 0)
          FROM stock_ledger WHERE tenant_id=@T AND item_id=@I AND move_type='in' AND {DisassembleSource}
        """, new { T, I = item });

    private async Task<(decimal Raw, decimal Product)> BooksAsync(MySqlConnection db) =>
        (await AccountAsync(db, RawMaterials), await AccountAsync(db, FinishedGoods));

    /// <summary>같은 완제품의 다른 BOM. 자재는 같은 X 1개.</summary>
    private async Task<string> SeedOtherBomAsync(MySqlConnection db, string name)
    {
        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO bom_headers (bom_id, tenant_id, product_item_id, bom_name) VALUES (@B, @T, @P, @Name);
            INSERT INTO bom_items (bom_item_id, bom_id, tenant_id, seq_no, material_item_id, qty) VALUES (UUID(), @B, @T, 1, @X, 1);
            """, new { B = id, T, P, X, Name = name });
        return id;
    }

    private StockService Stock(MySqlConnection db) => new(Mock.Of<IUnitOfWork>(), Mock.Of<ICurrentTenant>(), db, Mock.Of<IAuditService>());

    private Task TransferProductAsync(MySqlConnection db, string from, string to, decimal qty) =>
        Stock(db).TransferStockAsync(T, Uid, new StockTransferRequest { ItemId = P, FromWarehouseId = from, ToWarehouseId = to, Qty = qty, Memo = "옮김" });

    /// <summary>거절되고 재고 · 원장 · 기록 · 분개가 그대로인지 본 뒤 까닭을 돌려준다.</summary>
    private async Task<string> RefusedAsync(MySqlConnection db, Func<Task> act)
    {
        var before = await SnapshotAsync(db);
        var ex = await Record.ExceptionAsync(act);
        Assert.True(ex is InvalidOperationException, $"거절되지 않았다: {ex?.ToString() ?? "그대로 적힘"}");
        Assert.Equal(before, await SnapshotAsync(db));
        return ex!.Message;
    }

    // ── 14 ────────────────────────────────────────────────────────────────
    [Fact(DisplayName = "해체-14 조립 입고 줄에 BOM 번호가 남고, 실사 이력 · 이송 이력에는 안 나온다")]
    public async Task Marker_StaysHidden()
    {
        if (Skip(nameof(Marker_StaysHidden))) return;
        await using var db = await OpenAsync();
        await SeedOneMaterialAsync(db);
        await SeedJournalAccountsAsync(db);
        var svc = NewService(db);

        await svc.AssembleAsync(Qty(10m), T, Uid);
        await svc.DisassembleAsync(Qty(2m), T, Uid);
        await CountProductAsync(db, 7m);                    // 실사 한 줄
        await TransferProductAsync(db, WhMain, WhA, 1m);    // 이송 한 줄

        var (run, memo) = await db.QuerySingleAsync<(string, string?)>(
            "SELECT source_id, memo FROM stock_ledger WHERE tenant_id=@T AND item_id=@P AND source_type='bom_production'", new { T, P });
        Assert.Equal($"BOM:{BomId}", memo);
        Assert.Equal($"조립:{run}", await db.ExecuteScalarAsync<string?>(
            $"SELECT memo FROM stock_ledger WHERE tenant_id=@T AND item_id=@P AND {DisassembleSource}", new { T, P }));

        Assert.DoesNotContain("BOM", Assert.Single(await Stock(db).GetAdjustHistoryAsync(T, null, null)).Reason);
        Assert.Equal("옮김", Assert.Single(await Stock(db).GetTransferHistoryAsync(T, null, null)).Memo);
    }

    // ── 15 ────────────────────────────────────────────────────────────────
    [Fact(DisplayName = "해체-15 Loss 5% 로 10개 조립(11개 씀) 뒤 1개씩 열 번 해체 — 11개만 돌아오고 원재료 · 제품이 0")]
    public async Task SplitWithLoss_ReturnsExactlyUsed()
    {
        if (Skip(nameof(SplitWithLoss_ReturnsExactlyUsed))) return;
        await using var db = await OpenAsync();
        await SeedOneMaterialAsync(db);
        var svc = NewService(db);

        await svc.AssembleAsync(Qty(10m), T, Uid);
        for (var i = 0; i < 9; i++) await svc.DisassembleAsync(Qty(1m), T, Uid);
        var nine = await ReturnedAsync(db, X);
        await svc.DisassembleAsync(Qty(1m), T, Uid);

        Assert.Equal(((11m, 11_000m), (0m, 0m)), (await ReturnedAsync(db, X), await BooksAsync(db)));
        Assert.Equal((9m, 9_000m), nine);
        Assert.Equal(1_000m, await StockAsync(db, X, WhA));
        Assert.Equal(0, await StockLedgerMismatchAsync(db));
    }

    // ── 16 ────────────────────────────────────────────────────────────────
    [Fact(DisplayName = "해체-16 조립 뒤 BOM 을 다른 자재로 고쳐도 조립 때 쓴 자재가 돌아온다")]
    public async Task BomEditedAfterAssemble()
    {
        if (Skip(nameof(BomEditedAfterAssemble))) return;
        await using var db = await OpenAsync();
        await SeedOneMaterialAsync(db, loss: 0m);
        var svc = NewService(db);

        await svc.AssembleAsync(Qty(5m), T, Uid);
        await svc.UpdateAsync(BomId, new CreateBomDto { ProductItemId = P, BomName = "고친 BOM", Items = { new CreateBomItemDto { SeqNo = 1, MaterialItemId = Y, Qty = 2m } } }, T);
        await svc.DisassembleAsync(Qty(5m), T, Uid);

        Assert.Equal((5m, 0m), ((await ReturnedAsync(db, X)).Qty, (await ReturnedAsync(db, Y)).Qty));
        Assert.Equal((0m, 0m), await BooksAsync(db));
    }

    // ── 17 ────────────────────────────────────────────────────────────────
    [Fact(DisplayName = "해체-17 조립 뒤 자재 단가가 바뀌어도 조립 때 금액으로 돌아온다")]
    public async Task PriceChangedAfterAssemble()
    {
        if (Skip(nameof(PriceChangedAfterAssemble))) return;
        await using var db = await OpenAsync();
        await SeedOneMaterialAsync(db);
        var svc = NewService(db);

        await svc.AssembleAsync(Qty(10m), T, Uid);
        await SetPriceAsync(db, X, 1_200m);
        await svc.DisassembleAsync(Qty(10m), T, Uid);

        Assert.Equal(((11m, 11_000m), (0m, 0m)), (await ReturnedAsync(db, X), await BooksAsync(db)));
    }

    // ── 반제품을 거치는 두 단계 ───────────────────────────────────────────
    // 자재 X → 반제품 20개(X 21개 · 21,000원) → 완제품 10개(반제품 11개 · 11,550원). 그 뒤 반제품의 BOM 과 단가를 바꾸고 거꾸로 푼다.
    [Fact(DisplayName = "해체-17 반제품을 거친 완제품 — 완제품을 풀면 반제품만, 반제품을 풀면 원자재가 조립 때 수량 · 금액으로 돌아와 모두 처음 값")]
    public async Task SemiFinished_TwoSteps_BackToStart()
    {
        if (Skip(nameof(SemiFinished_TwoSteps_BackToStart))) return;
        await using var db = await OpenAsync();
        await SeedOneMaterialAsync(db);
        var (semi, semiBom) = (Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
        await db.ExecuteAsync("""
            INSERT INTO items (item_id, tenant_id, item_code, item_name, item_type, unit, purchase_price, is_active, created_at, updated_at)
            VALUES (@S, @T, 'S', '해체시험 반제품', 'semi_finished', 'EA', 1050, 1, NOW(6), NOW(6));
            INSERT INTO bom_headers (bom_id, tenant_id, product_item_id, bom_name) VALUES (@B, @T, @S, '반제품 BOM');
            INSERT INTO bom_items (bom_item_id, bom_id, tenant_id, seq_no, material_item_id, qty, loss_rate) VALUES (UUID(), @B, @T, 1, @X, 1, 5);
            UPDATE items SET item_type='finished' WHERE item_id=@P;
            UPDATE bom_items SET material_item_id=@S WHERE bom_id=@Top;
            """, new { S = semi, B = semiBom, T, X, P, Top = BomId });
        var svc = NewService(db);
        BomAssembleDto Semi(decimal qty) => new() { BomId = semiBom, ProduceQty = qty };

        await svc.AssembleAsync(Semi(20m), T, Uid);
        await svc.AssembleAsync(Qty(10m), T, Uid);
        Assert.Equal((979m, 9m, 10m), (await StockAsync(db, X, WhA), await StockAsync(db, semi, WhMain), await StockAsync(db, P, WhMain)));
        Assert.Equal((-21_000m, 21_000m), await BooksAsync(db));   // 반제품도 완제품도 제품 계정이라 둘째 조립은 그 안에서 옮겨질 뿐이다

        await svc.UpdateAsync(semiBom, new CreateBomDto { ProductItemId = semi, BomName = "고친 반제품 BOM", Items = { new CreateBomItemDto { SeqNo = 1, MaterialItemId = Y, Qty = 2m } } }, T);
        await SetPriceAsync(db, semi, 2_000m);
        await SetPriceAsync(db, X, 1_200m);

        // ① 완제품을 풀면 반제품만 돌아온다
        await svc.DisassembleAsync(Qty(10m), T, Uid);
        Assert.Equal((11m, 11_550m), await ReturnedAsync(db, semi));
        Assert.Equal((0m, 0m), ((await ReturnedAsync(db, X)).Qty, (await ReturnedAsync(db, Y)).Qty));
        Assert.Equal((979m, 20m, 0m), (await StockAsync(db, X, WhA), await StockAsync(db, semi, WhMain), await StockAsync(db, P, WhMain)));
        Assert.Equal((-21_000m, 21_000m), await BooksAsync(db));

        // ② 이어 반제품을 풀면 원자재가 조립 때 그대로 돌아온다
        await svc.DisassembleAsync(Semi(20m), T, Uid);
        Assert.Equal((21m, 21_000m), await ReturnedAsync(db, X));
        Assert.Equal(0m, (await ReturnedAsync(db, Y)).Qty);

        // ③ 재고와 두 계정이 모두 처음 값
        Assert.Equal((1_000m, 0m, 0m), (await StockAsync(db, X, WhA), await StockAsync(db, semi, WhMain), await StockAsync(db, P, WhMain)));
        Assert.Equal((0m, 0m), await BooksAsync(db));
        Assert.Equal(0, await StockLedgerMismatchAsync(db));
    }

    // ── 18 ────────────────────────────────────────────────────────────────
    [Theory(DisplayName = "해체-18 수불부에서 완제품이 들어온 금액 = 나간 금액 (완제품 단가 1,050 · 0)")]
    [InlineData(1_050)]
    [InlineData(0)]
    public async Task LedgerAmount_InEqualsOut(int productPrice)
    {
        if (Skip(nameof(LedgerAmount_InEqualsOut))) return;
        await using var db = await OpenAsync();
        await SeedOneMaterialAsync(db);
        await SetPriceAsync(db, P, productPrice);
        var svc = NewService(db);

        await svc.AssembleAsync(Qty(10m), T, Uid);
        await svc.DisassembleAsync(Qty(10m), T, Uid);

        Assert.Equal((11_000m, 11_000m), await db.QuerySingleAsync<(decimal, decimal)>("""
            SELECT SUM(IF(move_type='in', supply_amount, 0)), SUM(IF(move_type='out', supply_amount, 0))
              FROM stock_ledger WHERE tenant_id=@T AND item_id=@P
            """, new { T, P }));
    }

    // ── 19 ────────────────────────────────────────────────────────────────
    [Fact(DisplayName = "해체-19 단가가 다른 조립 둘 — 최근 것부터 풀고, 걸치면 조립마다 한 벌씩 적는다")]
    public async Task NewestFirst_AcrossTwoRuns()
    {
        if (Skip(nameof(NewestFirst_AcrossTwoRuns))) return;
        await using var db = await OpenAsync();
        await SeedOneMaterialAsync(db, loss: 0m);
        var svc = NewService(db);

        await svc.AssembleAsync(Qty(10m), T, Uid);
        await SetPriceAsync(db, X, 1_200m);
        await svc.AssembleAsync(Qty(10m), T, Uid);
        await MoveAsync(db, P, WhMain, -8m);
        await svc.DisassembleAsync(Qty(12m), T, Uid);

        Assert.Equal((12m, 14_000m), await ReturnedAsync(db, X));
        Assert.Equal((-8_000m, 8_000m), await BooksAsync(db));
        var sets = (await db.QueryAsync<(decimal, decimal)>(
            $"SELECT qty_out, supply_amount FROM stock_ledger WHERE tenant_id=@T AND item_id=@P AND {DisassembleSource} ORDER BY ledger_id", new { T, P })).ToArray();
        Assert.Equal(new[] { (10m, 12_000m), (2m, 2_000m) }, sets);
        await AssertJournalAsync(db, "bom_disassemble", RawMaterials, FinishedGoods, 14_000m, entries: 2);
        // 조정 기록의 글에는 요청한 12개가 아니라 그 벌의 수량이 적힌다
        var logs = (await db.QueryAsync<(decimal, string)>(
            $"SELECT adjust_qty, reason FROM stock_adjust_logs WHERE tenant_id=@T AND item_id=@P AND {DisassembleLog} ORDER BY adjust_qty", new { T, P })).ToArray();
        Assert.Equal(new[] { (-10m, "BOM해체:해체시험 BOM 10개"), (-2m, "BOM해체:해체시험 BOM 2개") }, logs);
        Assert.Equal(0m, await StockAsync(db, P, WhMain));
        Assert.Equal(0, await StockLedgerMismatchAsync(db));
    }

    [Fact(DisplayName = "해체-19 Loss 5% 조립 둘을 7 · 7 · 6개로 나눠 풀면 쓴 22개 · 24,200원이 돌아온다")]
    public async Task TwoRuns_SplitThreeTimes_ReturnsExactlyUsed()
    {
        if (Skip(nameof(TwoRuns_SplitThreeTimes_ReturnsExactlyUsed))) return;
        await using var db = await OpenAsync();
        await SeedOneMaterialAsync(db);
        var svc = NewService(db);

        await svc.AssembleAsync(Qty(10m), T, Uid);
        await SetPriceAsync(db, X, 1_200m);
        await svc.AssembleAsync(Qty(10m), T, Uid);
        var steps = new List<(decimal, decimal)>();
        foreach (var qty in new[] { 7m, 7m, 6m })
        {
            await svc.DisassembleAsync(Qty(qty), T, Uid);
            steps.Add(await ReturnedAsync(db, X));
        }

        Assert.Equal(new[] { (7m, 8_400m), (15m, 17_200m), (22m, 24_200m) }, steps);
        Assert.Equal((0m, 0m), await BooksAsync(db));
    }

    // ── 20 ────────────────────────────────────────────────────────────────
    [Theory(DisplayName = "해체-20 10개 조립 · 3개 판매 뒤 남은 7개를 풀면 7개 · 7,000원")]
    [InlineData(5)]
    [InlineData(0)]
    public async Task AfterSale_ReturnsOnlyShare(int loss)
    {
        if (Skip(nameof(AfterSale_ReturnsOnlyShare))) return;
        await using var db = await OpenAsync();
        await SeedOneMaterialAsync(db, loss: loss);
        var svc = NewService(db);

        await svc.AssembleAsync(Qty(10m), T, Uid);
        await MoveAsync(db, P, WhMain, -3m);
        await svc.DisassembleAsync(Qty(7m), T, Uid);

        Assert.Equal((7m, 7_000m), await ReturnedAsync(db, X));
    }

    // ── 21 ────────────────────────────────────────────────────────────────
    [Theory(DisplayName = "해체-21 사 온 10개를 1개씩 풀면 BOM 에 적힌 수량만 돌아온다(버리는 몫 없음 · 올림 없음)")]
    [InlineData("1", "10")]
    [InlineData("0.25", "2.5")]
    public async Task Unrecorded_PureBomQty(string bomQty, string expected)
    {
        if (Skip(nameof(Unrecorded_PureBomQty))) return;
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        await using var db = await OpenAsync();
        await SeedOneMaterialAsync(db, qty: decimal.Parse(bomQty, culture));
        await MoveAsync(db, P, WhMain, 10m);
        var svc = NewService(db);

        for (var i = 0; i < 10; i++) await svc.DisassembleAsync(Qty(1m), T, Uid);

        Assert.Equal(decimal.Parse(expected, culture), (await ReturnedAsync(db, X)).Qty);
        Assert.Equal(0, await StockLedgerMismatchAsync(db));
    }

    // ── 22 ────────────────────────────────────────────────────────────────
    [Fact(DisplayName = "해체-22 조립 10개 · 사 온 5개에서 12개 — 조립한 것은 그때 금액, 나머지 2개는 지금 단가")]
    public async Task RecordedThenUnrecorded()
    {
        if (Skip(nameof(RecordedThenUnrecorded))) return;
        await using var db = await OpenAsync();
        await SeedOneMaterialAsync(db);
        var svc = NewService(db);

        await svc.AssembleAsync(Qty(10m), T, Uid);
        await MoveAsync(db, P, WhMain, 5m);
        await SetPriceAsync(db, X, 1_200m);
        await svc.DisassembleAsync(Qty(12m), T, Uid);

        Assert.Equal((13m, 13_400m), await ReturnedAsync(db, X));
        Assert.Equal((2_400m, -2_400m), await BooksAsync(db));
        Assert.Equal(3m, await StockAsync(db, P, WhMain));
    }

    // ── 23 ────────────────────────────────────────────────────────────────
    [Theory(DisplayName = "해체-23 다른 BOM 으로 조립한 몫까지 풀려 하면 막고 어느 BOM 인지 알려 준다(지운 BOM 이면 실사 안내)")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OtherBom_Refused(bool deleted)
    {
        if (Skip(nameof(OtherBom_Refused))) return;
        await using var db = await OpenAsync();
        await SeedOneMaterialAsync(db);
        var other = await SeedOtherBomAsync(db, "나 BOM");
        var svc = NewService(db);
        await svc.AssembleAsync(Qty(10m), T, Uid);
        await svc.AssembleAsync(new BomAssembleDto { BomId = other, ProduceQty = 10m }, T, Uid);
        if (deleted) await svc.DeleteAsync(other, T);

        var message = await RefusedAsync(db, () => svc.DisassembleAsync(Qty(15m), T, Uid));

        Assert.StartsWith("이 BOM으로는 지금 10개까지 풀 수 있습니다.", message);
        Assert.Contains("「나 BOM」", message);
        Assert.Equal(deleted, message.Contains("지운 BOM"));
        Assert.Equal(deleted, message.Contains("재고 실사로 고쳐 주세요"));

        // 짝 — 사 온 5개가 더 있으면 같은 15개가 풀린다
        await MoveAsync(db, P, WhMain, 5m);
        await svc.DisassembleAsync(Qty(15m), T, Uid);
        Assert.Equal((16m, 16_000m), await ReturnedAsync(db, X));
    }

    // ── 24 ────────────────────────────────────────────────────────────────
    [Theory(DisplayName = "해체-24 BOM 이 하나뿐이면 「다른 BOM」 까닭으로 막히지 않는다(다 팔고 사 온 것 · 다른 창고 마이너스)")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SingleBom_NeverRefusedByOtherBomRule(bool soldAndBought)
    {
        if (Skip(nameof(SingleBom_NeverRefusedByOtherBomRule))) return;
        await using var db = await OpenAsync();
        await SeedOneMaterialAsync(db);
        var svc = NewService(db);
        if (soldAndBought)
        {
            await svc.AssembleAsync(Qty(10m), T, Uid);
            await MoveAsync(db, P, WhMain, -10m);
            await MoveAsync(db, P, WhMain, 10m);
        }
        else
        {
            await MoveAsync(db, P, WhMain, 15m);   // 20270101 — 회사 합산 10. 합산이 모자란 것은 아래 해체-30 이 본다
            await MoveAsync(db, P, WhA, -5m);
        }

        await svc.DisassembleAsync(Qty(10m), T, Uid);

        Assert.Equal(soldAndBought ? 0m : 5m, await StockAsync(db, P, WhMain));
    }

    [Theory(DisplayName = "해체-30 본사 10 · 다른 창고 −6이면 회사 합산 4. 10개 해체는 거절하고 아무것도 안 바뀌며, 4개는 된다")]
    [InlineData(10, false)]
    [InlineData(4, true)]
    public async Task CompanyTotalShort_Refused(int qty, bool ok)
    {
        if (Skip(nameof(CompanyTotalShort_Refused))) return;
        await using var db = await OpenAsync();
        await SeedOneMaterialAsync(db);
        var svc = NewService(db);
        await svc.AssembleAsync(Qty(10m), T, Uid);
        await MoveAsync(db, P, WhA, -6m);
        var material = await db.ExecuteScalarAsync<decimal>("SELECT SUM(current_qty) FROM item_stock WHERE item_id=@X", new { X });

        var error = await Record.ExceptionAsync(() => svc.DisassembleAsync(Qty(qty), T, Uid));

        if (ok) Assert.Null(error);
        else Assert.Contains("모든 창고를 더하면 4개라 10개를 풀 수 없습니다", Assert.IsType<InvalidOperationException>(error).Message);
        Assert.Equal(ok ? 10m - qty : 10m, await StockAsync(db, P, WhMain));
        var now = await db.ExecuteScalarAsync<decimal>("SELECT SUM(current_qty) FROM item_stock WHERE item_id=@X", new { X });
        Assert.Equal(ok, now > material);
        Assert.Equal(0, await StockLedgerMismatchAsync(db));
    }

    // ── 25 ────────────────────────────────────────────────────────────────
    [Theory(DisplayName = "해체-25 자재는 조립 때 뺀 창고로 돌아간다. 그 창고를 지웠으면 지금 기본 창고로")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Warehouse_BackToWhereTaken(bool deleted)
    {
        if (Skip(nameof(Warehouse_BackToWhereTaken))) return;
        await using var db = await OpenAsync();
        await SeedOneMaterialAsync(db, stock: 11m);
        var svc = NewService(db);

        await svc.AssembleAsync(Qty(10m), T, Uid);
        await SetDefaultWarehouseAsync(db, X, WhMain);
        if (deleted) await db.ExecuteAsync("UPDATE warehouses SET is_active=0 WHERE warehouse_id=@W", new { W = WhA });
        await svc.DisassembleAsync(Qty(10m), T, Uid);

        Assert.Equal(deleted ? (0m, 11m) : (11m, 0m), (await StockAsync(db, X, WhA), await StockAsync(db, X, WhMain)));
        Assert.Equal(0, await StockLedgerMismatchAsync(db));
    }

    // ── 26 ────────────────────────────────────────────────────────────────
    [Fact(DisplayName = "해체-26 완제품을 모두 옮겼으면 지금 기본 창고에서 빼고, 두 창고에 갈렸으면 거절하고 옮기라고 알려 준다")]
    public async Task Transferred_ProductTakenOrRefused()
    {
        if (Skip(nameof(Transferred_ProductTakenOrRefused))) return;
        await using var db = await OpenAsync();
        await SeedOneMaterialAsync(db);
        await SetDefaultWarehouseAsync(db, P, WhA);
        var svc = NewService(db);
        await svc.AssembleAsync(Qty(10m), T, Uid);           // 완제품은 A창고로
        await SetDefaultWarehouseAsync(db, P, WhMain);

        await TransferProductAsync(db, WhA, WhMain, 5m);     // 5 · 5
        Assert.Contains(Shortage, await RefusedAsync(db, () => svc.DisassembleAsync(Qty(10m), T, Uid)));

        await TransferProductAsync(db, WhA, WhMain, 5m);     // 0 · 10
        await svc.DisassembleAsync(Qty(10m), T, Uid);
        Assert.Equal((0m, 0m, 11m), (await StockAsync(db, P, WhA), await StockAsync(db, P, WhMain), (await ReturnedAsync(db, X)).Qty));
        Assert.Equal(0, await StockLedgerMismatchAsync(db));
    }

    // ── 27 ────────────────────────────────────────────────────────────────
    [Fact(DisplayName = "해체-27 표시가 있는 조립을 풀 때는 옛 재공품을 건드리지 않는다")]
    public async Task OldWorkInProcess_NotTouchedByRecorded()
    {
        if (Skip(nameof(OldWorkInProcess_NotTouchedByRecorded))) return;
        await using var db = await OpenAsync();
        await SeedOneMaterialAsync(db);
        await SeedOldProductionAsync(db, 5_000m);
        var svc = NewService(db);

        await svc.AssembleAsync(Qty(10m), T, Uid);
        await svc.DisassembleAsync(Qty(10m), T, Uid);

        Assert.Equal((5_000m, 0m), (await AccountAsync(db, WorkInProcess), await AccountAsync(db, FinishedGoods)));
    }

    // ── 28 ────────────────────────────────────────────────────────────────
    // 되돌아간 것을 다시 부르지 않는다. 교착이 한 번이라도 나면 빨강이다.
    [Fact(DisplayName = "해체-28 두 연결이 1개씩 모두 20번 동시에 해체 — 교착 0 · 모두 성공 · 자재 21개")]
    public async Task Concurrent20_NoDeadlock()
    {
        if (Skip(nameof(Concurrent20_NoDeadlock))) return;
        await using var c1 = await OpenAsync();
        await using var c2 = await OpenAsync();
        await SeedOneMaterialAsync(c1);
        await NewService(c1).AssembleAsync(Qty(40m), T, Uid);   // X 42개를 쓴다

        var failed = new List<string>();
        for (var i = 0; i < 10; i++)
        {
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var runs = new[] { c1, c2 }.Select(c => Task.Run(async () =>
            {
                await start.Task;
                return await Record.ExceptionAsync(() => NewService(c).DisassembleAsync(Qty(1m), T, Uid));
            })).ToArray();
            start.SetResult();
            failed.AddRange((await Task.WhenAll(runs)).Where(e => e is not null)   // 연결은 저마다 하나씩이라 헌법 #16 과 무관
                .Select(e => $"{i + 1}판 {(e as MySqlException)?.Number}: {e!.Message}"));
        }

        Assert.True(failed.Count == 0, $"20번 가운데 {failed.Count}번 실패 — {string.Join(" / ", failed)}");
        Assert.Equal(20m, await StockAsync(c1, P, WhMain));
        Assert.Equal((21m, 21_000m), await ReturnedAsync(c1, X));
        Assert.Equal(0, await StockLedgerMismatchAsync(c1));
    }

    // 위 시험은 운이 좋으면 옛 값을 써도 21개가 맞는다. 여기서는 때를 정해 놓고 만든다 — 다른 사람이 9개를 풀고 아직 확정하지 않은 사이에 1개를 푼다.
    //   맞는 값 — 앞사람의 9개를 본 셈이라 마지막 1개에 남은 2개가 돌아온다. 잠그기 전의 셈을 쓰면 1개다.
    [Fact(DisplayName = "해체-28 다른 사람의 9개 해체가 끝나기를 기다린 뒤 1개를 풀면 남은 2개가 돌아온다(합 11)")]
    public async Task WaitsThenCountsAgain()
    {
        if (Skip(nameof(WaitsThenCountsAgain))) return;
        await using var other = await OpenAsync();
        await using var c = await OpenAsync();
        await SeedOneMaterialAsync(other);
        await NewService(other).AssembleAsync(Qty(10m), T, Uid);
        var run = await other.ExecuteScalarAsync<string>(
            "SELECT source_id FROM stock_ledger WHERE tenant_id=@T AND item_id=@P AND source_type='bom_production'", new { T, P });

        await using var tx = await other.BeginTransactionAsync();
        await other.ExecuteAsync("""
            UPDATE item_stock SET current_qty = current_qty - 9 WHERE tenant_id=@T AND item_id=@P AND warehouse_id=@Main;
            UPDATE item_stock SET current_qty = current_qty + 9 WHERE tenant_id=@T AND item_id=@X AND warehouse_id=@A;
            INSERT INTO stock_ledger (tenant_id, item_id, warehouse_id, ledger_date, ym, move_type, source_type, source_id, qty_in, qty_out, unit_cost, supply_amount, memo)
            VALUES (@T, @P, @Main, '2026-01-02', '2026-01', 'out', 'bom_disassemble', @D, 0, 9, 1000, 9000, @Memo),
                   (@T, @X, @A,    '2026-01-02', '2026-01', 'in',  'bom_disassemble', @D, 9, 0, 1000, 9000, 'BOM 해체 자재복귀 (Reverse OUT)');
            """, new { T, P, X, Main = WhMain, A = WhA, D = Guid.NewGuid().ToString(), Memo = $"조립:{run}" }, tx);

        var work = Task.Run(() => NewService(c).DisassembleAsync(Qty(1m), T, Uid));
        var waiting = false;
        for (var i = 0; i < 300 && !waiting && !work.IsCompleted; i++)
        {
            await Task.Delay(100);
            waiting = await other.ExecuteScalarAsync<int>("""
                SELECT COUNT(*) FROM information_schema.PROCESSLIST
                 WHERE ID=@Id AND (INFO LIKE '%INSERT INTO stock_adjust_logs%' OR INFO LIKE '%UPDATE item_stock%' OR INFO LIKE '%FROM item_stock%FOR UPDATE%')
                """, new { Id = c.ServerThread }, tx) == 1;
        }
        await tx.CommitAsync();
        var ex = await Record.ExceptionAsync(() => work);

        Assert.True(waiting, $"해체가 재고 줄을 기다리는 것을 못 봤다 — 재려던 순간이 안 만들어졌다: {ex}");
        Assert.Null(ex);
        Assert.Equal((11m, 11_000m), await ReturnedAsync(other, X));
        Assert.Equal(1_000m, await StockAsync(other, X, WhA));
        Assert.Equal(0m, await StockAsync(other, P, WhMain));
        Assert.Equal(0, await StockLedgerMismatchAsync(other));
    }

    // ── 29 ────────────────────────────────────────────────────────────────
    [Fact(DisplayName = "해체-29 0.5개 조립 — 수불부에 완제품이 들어온 금액 = 자재가 나간 금액")]
    public async Task SmallAssemble_AmountsEqual()
    {
        if (Skip(nameof(SmallAssemble_AmountsEqual))) return;
        await using var db = await OpenAsync();
        await SeedOneMaterialAsync(db);

        await NewService(db).AssembleAsync(Qty(0.5m), T, Uid);

        Assert.Equal((1_000m, 1_000m), await db.QuerySingleAsync<(decimal, decimal)>("""
            SELECT SUM(IF(move_type='in', supply_amount, 0)), SUM(IF(move_type='out', supply_amount, 0))
              FROM stock_ledger WHERE tenant_id=@T AND source_type='bom_production'
            """, new { T }));
    }

    [Theory(DisplayName = "해체-29 소수 셋째 자리 수량은 조립 · 해체 모두 거절하고 아무것도 안 적는다")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ThirdDecimal_Refused(bool assemble)
    {
        if (Skip(nameof(ThirdDecimal_Refused))) return;
        await using var db = await OpenAsync();
        await SeedOneMaterialAsync(db);
        await MoveAsync(db, P, WhMain, 10m);
        var svc = NewService(db);

        var message = await RefusedAsync(db, () => assemble ? svc.AssembleAsync(Qty(0.125m), T, Uid) : svc.DisassembleAsync(Qty(0.125m), T, Uid));

        Assert.Equal("수량은 소수 둘째 자리까지 적어 주세요.", message);
    }

    // ── 32 · 33 — 지운 BOM · 지운 완제품으로는 조립하지 않는다(DF-E-050-⑦) ──────
    [Theory(DisplayName = "조립-32 지운 BOM · 지운 완제품이면 거절하고 재고 · 원장 · 분개에 아무것도 안 적는다")]
    [InlineData(true, false, "「BOM해체 시험」은(는) 지운 BOM이라 생산할 수 없습니다.")]
    [InlineData(true, true, "「BOM해체 시험」은(는) 지운 BOM이라 생산할 수 없습니다.")]
    [InlineData(false, true, "「지운 완제품」은(는) 지운 상품이라 생산할 수 없습니다.")]
    public async Task Assemble_DeletedBomOrProduct_Refused(bool bomDeleted, bool productDeleted, string expected)
    {
        if (Skip(nameof(Assemble_DeletedBomOrProduct_Refused))) return;
        await using var db = await OpenAsync();
        await SeedOneMaterialAsync(db);
        var svc = NewService(db);
        await db.ExecuteAsync("UPDATE bom_headers SET bom_name='BOM해체 시험' WHERE bom_id=@B", new { B = BomId });
        if (bomDeleted) await svc.DeleteAsync(BomId, T);
        if (productDeleted) await db.ExecuteAsync("UPDATE items SET item_name='지운 완제품', is_deleted=1, is_active=0, deleted_at=NOW(6) WHERE item_id=@P", new { P });

        Assert.StartsWith(expected, await RefusedAsync(db, () => svc.AssembleAsync(Qty(10m), T, Uid)));
    }

    [Fact(DisplayName = "조립-33 완제품이 「중지」여도 조립되고, 조립한 뒤 BOM 을 지워도 그 BOM 으로 해체된다")]
    public async Task StoppedProduct_Assembles_DeletedBom_Disassembles()
    {
        if (Skip(nameof(StoppedProduct_Assembles_DeletedBom_Disassembles))) return;
        await using var db = await OpenAsync();
        await SeedOneMaterialAsync(db);
        var svc = NewService(db);
        await db.ExecuteAsync("UPDATE items SET is_active=0 WHERE item_id=@P", new { P });

        await svc.AssembleAsync(Qty(10m), T, Uid);
        Assert.Equal(10m, await StockAsync(db, P, WhMain));
        await svc.DeleteAsync(BomId, T);
        await svc.DisassembleAsync(Qty(10m), T, Uid);

        Assert.Equal((0m, 1_000m), (await StockAsync(db, P, WhMain), await StockAsync(db, X, WhA)));
        Assert.Equal((11m, 11_000m), await ReturnedAsync(db, X));
    }
}
