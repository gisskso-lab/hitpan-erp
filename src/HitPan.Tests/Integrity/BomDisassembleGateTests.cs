using Dapper;
using HitPan.Application.Common;
using HitPan.Application.DTOs.Bom;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using MySqlConnector;
using Xunit;
using Xunit.Abstractions;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 <b>BomDisassembleGate</b> — BOM 해체가 끝까지 되는지, 조립 · 해체의 두 장부 날짜가 같은지 (20261227 A-2 묶음 1).
/// </summary>
/// <remarks>
/// <para>잡는 결함: <c>DF-E-051-⑵</c>(해체가 <c>items</c> 에 없는 <c>avg_cost</c> 를 읽어 늘 실패) ·
/// <c>DF-E-050-④</c>(분개 날짜가 UTC 라 한국 오전 0~9시에 전날).</para>
/// <para>임시 표가 아니라 <b>출하 DDL 로 만든 새 DB</b>(<see cref="LegacyBalanceMatchDbFixture"/>)를 쓴다 —
/// 둘째 연결에서도 보이고(시험 6), 분개 줄의 계정 외래키와 차 · 대변 CHECK 가 살아 있다(시험 1 · 5).
/// 사례마다 회사(tenant)와 품목 번호를 새로 만들어 서로 섞이지 않는다.</para>
/// <para>이 파일의 자료는 Loss 0 · 정수 · 같은 단가다. Loss · 소수 수량을 나눠 해체 / 조립 뒤 BOM 고침 / 조립 뒤 단가 바뀜은
/// 재고 = 원장이 그대로 맞아서 여기서는 안 드러난다. 그것은 해체-14 ~ 29(<c>BomDisassembleGateTests.AssembledCost.cs</c>)가 본다(<c>DF-E-051-⑶</c>).</para>
/// <para>20261229 결함 47 — 생산 · 해체의 기대 계정을 재공품에서 제품(15000)으로 바꿨다(DC-727 짝표 #15).
/// 해체 금액은 자재 금액의 합이라 완제품 단가가 0이거나 달라도 같다. 새 시험은 해체-8 ~ 13.</para>
/// </remarks>
[Collection("DeviceAndKeyGate")]
public sealed partial class BomDisassembleGateTests : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private readonly LegacyBalanceMatchDbFixture _fx;
    private readonly ITestOutputHelper _out;

    // 품목 · 창고 · BOM 의 기본키가 회사와 무관한 번호 하나라, 사례(인스턴스)마다 새로 만든다.
    private readonly string T = Guid.NewGuid().ToString();
    private readonly string P = Guid.NewGuid().ToString();   // 완제품 — 매입단가 1,900
    private readonly string X = Guid.NewGuid().ToString();   // 자재 — 200원 · 한 개에 2
    private readonly string Y = Guid.NewGuid().ToString();   // 자재 — 500원 · 한 개에 3
    private readonly string BomId = Guid.NewGuid().ToString();
    private readonly string WhMain = Guid.NewGuid().ToString();
    private readonly string WhA = Guid.NewGuid().ToString(); // X 의 상품 기본 창고
    private const string Uid = "gate-bom-disassemble";
    private const string RawMaterials = "14600";
    private const string WorkInProcess = "16900";
    private const string FinishedGoods = "15000";

    public BomDisassembleGateTests(LegacyBalanceMatchDbFixture fx, ITestOutputHelper output)
    {
        _fx = fx;
        _out = output;
    }

    // ── 받침 ──────────────────────────────────────────────────────────────
    private bool Skip(string name) => !_fx.Available && DbGateEnvironment.SkipOrFail("BomDisassembleGate " + name);

    private async Task<MySqlConnection> OpenAsync()
    {
        var db = new MySqlConnection(_fx.DbConnString());
        await db.OpenAsync();
        return db;
    }

    /// <summary>진짜 서비스를 부른다. 이벤트와 감사 기록은 커밋 뒤의 일이라 대역을 쓴다.</summary>
    private static BomService NewService(MySqlConnection db) =>
        new(db, Mock.Of<IEventPublisher>(), Mock.Of<IAuditService>());

    private BomAssembleDto Qty(decimal qty) => new() { BomId = BomId, ProduceQty = qty, Memo = "gate" };

    private async Task SeedAsync(MySqlConnection db, bool withFinishedGoods = true)
    {
        await SeedAccountAsync(db, RawMaterials, "원재료");
        await SeedAccountAsync(db, WorkInProcess, "재공품");
        if (withFinishedGoods) await SeedAccountAsync(db, FinishedGoods, "제품");

        await db.ExecuteAsync("""
            INSERT INTO warehouses (warehouse_id, tenant_id, wh_code, wh_name, wh_type, is_active, created_at, updated_at) VALUES
              (@M, @T, 'MAIN', '기본창고', 'main', 1, NOW(6), NOW(6)),
              (@A, @T, 'A01', 'A창고', 'normal', 1, NOW(6), NOW(6))
            """, new { M = WhMain, A = WhA, T });

        await db.ExecuteAsync("""
            INSERT INTO items (item_id, tenant_id, item_code, item_name, item_type, unit, purchase_price, is_active,
                               default_warehouse_id, created_at, updated_at) VALUES
              (@P, @T, 'P', '해체시험 완제품', 'product',  'EA', 1900, 1, NULL, NOW(6), NOW(6)),
              (@X, @T, 'X', '해체시험 자재X', 'material', 'EA',  200, 1, @A,   NOW(6), NOW(6)),
              (@Y, @T, 'Y', '해체시험 자재Y', 'material', 'EA',  500, 1, NULL, NOW(6), NOW(6))
            """, new { P, X, Y, T, A = WhA });

        await db.ExecuteAsync("""
            INSERT INTO bom_headers (bom_id, tenant_id, product_item_id, bom_name) VALUES (@B, @T, @P, '해체시험 BOM');
            INSERT INTO bom_items (bom_item_id, bom_id, tenant_id, seq_no, material_item_id, qty) VALUES
              (UUID(), @B, @T, 1, @X, 2), (UUID(), @B, @T, 2, @Y, 3);
            """, new { B = BomId, T, P, X, Y });
    }

    private Task SeedAccountAsync(MySqlConnection db, string code, string name) =>
        db.ExecuteAsync("INSERT INTO accounts (account_code, tenant_id, account_name, account_type) VALUES (@Code, @T, @Name, 'asset')",
            new { Code = code, T, Name = name });

    /// <summary>처음 재고 — 재고 줄과 원장 줄을 같이 넣어야 「재고 = 원장 합」을 처음부터 볼 수 있다.</summary>
    private Task SeedStockAsync(MySqlConnection db, string item, string wh, decimal qty) =>
        db.ExecuteAsync("""
            INSERT INTO item_stock (stock_id, tenant_id, item_id, warehouse_id, current_qty) VALUES (UUID(), @T, @I, @W, @Q);
            INSERT INTO stock_ledger (tenant_id, item_id, warehouse_id, ledger_date, ym, move_type, source_type, source_id, qty_in, qty_out)
            VALUES (@T, @I, @W, '2026-01-01', '2026-01', 'in', 'gate_opening', UUID(), @Q, 0);
            """, new { T, I = item, W = wh, Q = qty });

    private Task<decimal> StockAsync(MySqlConnection db, string item, string wh) =>
        db.ExecuteScalarAsync<decimal>(
            "SELECT COALESCE(SUM(current_qty), 0) FROM item_stock WHERE tenant_id=@T AND item_id=@I AND warehouse_id=@W",
            new { T, I = item, W = wh });

    /// <summary>품목 · 창고마다 「현재고 = 원장 들고 난 합」이 아닌 칸의 수.</summary>
    private Task<int> StockLedgerMismatchAsync(MySqlConnection db) =>
        db.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM (
              SELECT item_id, warehouse_id FROM (
                SELECT item_id, warehouse_id, current_qty AS q FROM item_stock WHERE tenant_id=@T
                UNION ALL
                SELECT item_id, warehouse_id, qty_out - qty_in FROM stock_ledger WHERE tenant_id=@T
              ) u GROUP BY item_id, warehouse_id HAVING SUM(q) <> 0
            ) x
            """, new { T });

    private Task<int> CountAsync(MySqlConnection db, string table, string where) =>
        db.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM {table} WHERE tenant_id=@T AND {where}", new { T });

    private const string DisassembleLog = "reason LIKE 'BOM해체:%'";
    private const string DisassembleSource = "source_type='bom_disassemble'";

    // ── 1 ─────────────────────────────────────────────────────────────────
    [Fact(DisplayName = "해체-1 10개 조립 뒤 2개 해체 — 재고 · 원장 · 기록 · 분개가 모두 맞다")]
    public async Task D1_조립하고_해체()
    {
        if (Skip(nameof(D1_조립하고_해체))) return;
        await using var db = await OpenAsync();
        await SeedAsync(db);
        await SeedStockAsync(db, X, WhA, 100m);
        await SeedStockAsync(db, Y, WhMain, 100m);
        var svc = NewService(db);

        await svc.AssembleAsync(Qty(10m), T, Uid);
        await svc.DisassembleAsync(Qty(2m), T, Uid);

        // 재고
        Assert.Equal(8m, await StockAsync(db, P, WhMain));
        Assert.Equal(84m, await StockAsync(db, X, WhA));      // 100 − 20 + 4
        Assert.Equal(76m, await StockAsync(db, Y, WhMain));   // 100 − 30 + 6
        Assert.Equal(0, await StockLedgerMismatchAsync(db));

        // 원장 — 줄마다 품목 · 창고 · 방향 · 수량 · 금액
        var ledger = (await db.QueryAsync<(string Item, string Wh, string Move, decimal In, decimal Out, decimal Amount)>($"""
            SELECT item_id, warehouse_id, move_type, qty_in, qty_out, supply_amount
              FROM stock_ledger WHERE tenant_id=@T AND {DisassembleSource}
            """, new { T })).ToList();
        Assert.Equal(3, ledger.Count);
        Assert.Contains((P, WhMain, "out", 0m, 2m, 3_800m), ledger);
        Assert.Contains((X, WhA, "in", 4m, 0m, 800m), ledger);
        Assert.Contains((Y, WhMain, "in", 6m, 0m, 3_000m), ledger);

        // 조정 기록 — 줄마다 창고와 앞뒤 수량
        var logs = (await db.QueryAsync<(string Item, string Wh, decimal Before, decimal After, decimal Diff)>($"""
            SELECT item_id, warehouse_id, before_qty, after_qty, adjust_qty
              FROM stock_adjust_logs WHERE tenant_id=@T AND {DisassembleLog}
            """, new { T })).ToList();
        Assert.Equal(3, logs.Count);
        Assert.Contains((P, WhMain, 10m, 8m, -2m), logs);
        Assert.Contains((X, WhA, 80m, 84m, 4m), logs);
        Assert.Contains((Y, WhMain, 70m, 76m, 6m), logs);

        // 분개 — 조립 19,000(제품 차 / 원재료 대) · 해체 3,800(원재료 차 / 제품 대)
        await AssertJournalAsync(db, "bom_production", FinishedGoods, RawMaterials, 19_000m, entries: 1);
        await AssertJournalAsync(db, "bom_disassemble", RawMaterials, FinishedGoods, 3_800m, entries: 1);
    }

    // ── 2 ─────────────────────────────────────────────────────────────────
    [Fact(DisplayName = "해체-2 이어서 한 번 더 해체 — 회차 번호가 겹치면 원장 · 분개의 유일 키에 걸린다")]
    public async Task D2_두_번_해체()
    {
        if (Skip(nameof(D2_두_번_해체))) return;
        await using var db = await OpenAsync();
        await SeedAsync(db);
        await SeedStockAsync(db, X, WhA, 100m);
        await SeedStockAsync(db, Y, WhMain, 100m);
        var svc = NewService(db);

        await svc.AssembleAsync(Qty(10m), T, Uid);
        await svc.DisassembleAsync(Qty(2m), T, Uid);
        await svc.DisassembleAsync(Qty(2m), T, Uid);

        Assert.Equal(6m, await StockAsync(db, P, WhMain));
        Assert.Equal(88m, await StockAsync(db, X, WhA));
        Assert.Equal(82m, await StockAsync(db, Y, WhMain));
        Assert.Equal(0, await StockLedgerMismatchAsync(db));
        Assert.Equal(6, await CountAsync(db, "stock_ledger", DisassembleSource));
        Assert.Equal(6, await CountAsync(db, "stock_adjust_logs", DisassembleLog));
        await AssertJournalAsync(db, "bom_disassemble", RawMaterials, FinishedGoods, 7_600m, entries: 2);
    }

    /// <summary>그 출처의 분개가 <paramref name="entries"/> 건이고, 줄은 차변 · 대변 한 계정씩, 합이 <paramref name="total"/> 인가.</summary>
    private async Task AssertJournalAsync(MySqlConnection db, string source, string debitAcc, string creditAcc, decimal total, int entries)
    {
        Assert.Equal(entries, await CountAsync(db, "journal_entries", $"source_type='{source}'"));
        var lines = (await db.QueryAsync<(string Account, decimal Debit, decimal Credit, int Rows)>("""
            SELECT l.account_code, SUM(l.debit_amount), SUM(l.credit_amount), COUNT(*)
              FROM journal_lines l
              JOIN journal_entries e ON e.entry_id = l.entry_id AND e.tenant_id = l.tenant_id
             WHERE l.tenant_id=@T AND e.source_type=@S
             GROUP BY l.account_code
            """, new { T, S = source })).ToList();
        Assert.Equal(2, lines.Count);
        Assert.Contains((debitAcc, total, 0m, entries), lines);
        Assert.Contains((creditAcc, 0m, total, entries), lines);
    }

    // ── 3 ─────────────────────────────────────────────────────────────────
    [Fact(DisplayName = "해체-3 DB 시간대가 달라도 원장 날짜 = 분개 날짜 = 한국 오늘 (조립 · 해체)")]
    public async Task D3_두_장부의_날짜가_한국_오늘이다()
    {
        if (Skip(nameof(D3_두_장부의_날짜가_한국_오늘이다))) return;
        await using var db = await OpenAsync();
        await SeedAsync(db);
        await SeedStockAsync(db, X, WhA, 100m);
        await SeedStockAsync(db, Y, WhMain, 100m);

        // CURDATE() 가 한국 날짜와 반드시 다르게 — 낮에는 하루 앞(UTC−12), 저녁 8시부터는 하루 뒤(UTC+13)
        await db.ExecuteAsync(BusinessDate.Now.Hour < 20 ? "SET time_zone='-12:00'" : "SET time_zone='+13:00'");
        var today = BusinessDate.Today;
        Assert.NotEqual(today, await db.ExecuteScalarAsync<DateTime>("SELECT CURDATE()"));

        var svc = NewService(db);
        await svc.AssembleAsync(Qty(10m), T, Uid);
        await svc.DisassembleAsync(Qty(2m), T, Uid);

        foreach (var source in new[] { "bom_production", "bom_disassemble" })
        {
            var ledger = (await db.QueryAsync<(DateTime Date, string Ym)>(
                "SELECT ledger_date, ym FROM stock_ledger WHERE tenant_id=@T AND source_type=@S", new { T, S = source })).ToList();
            Assert.Equal(3, ledger.Count);
            Assert.All(ledger, r => Assert.Equal((today, today.ToString("yyyy-MM")), r));

            var entry = await db.QuerySingleAsync<(DateTime Date, string Ym, string No)>(
                "SELECT entry_date, ym, entry_no FROM journal_entries WHERE tenant_id=@T AND source_type=@S", new { T, S = source });
            Assert.Equal((today, today.ToString("yyyy-MM")), (entry.Date, entry.Ym));
            Assert.StartsWith($"JE-{today:yyyyMMdd}-", entry.No);
        }
    }

    // ── 4 ─────────────────────────────────────────────────────────────────
    [Fact(DisplayName = "해체-4 완제품이 창고 둘에 있어도 조정 기록은 뺀 창고 한 줄")]
    public async Task D4_완제품이_창고_둘이면_기록은_한_줄()
    {
        if (Skip(nameof(D4_완제품이_창고_둘이면_기록은_한_줄))) return;
        await using var db = await OpenAsync();
        await SeedAsync(db);
        await SeedStockAsync(db, P, WhMain, 10m);
        await SeedStockAsync(db, P, WhA, 5m);

        await NewService(db).DisassembleAsync(Qty(2m), T, Uid);

        var logs = (await db.QueryAsync<(string Wh, decimal Before, decimal After)>($"""
            SELECT warehouse_id, before_qty, after_qty FROM stock_adjust_logs
             WHERE tenant_id=@T AND item_id=@P AND {DisassembleLog}
            """, new { T, P })).ToList();
        Assert.Equal((WhMain, 10m, 8m), Assert.Single(logs));
        Assert.Equal(8m, await StockAsync(db, P, WhMain));
        Assert.Equal(5m, await StockAsync(db, P, WhA));
        Assert.Equal(0, await StockLedgerMismatchAsync(db));
    }

    // ── 5 ─────────────────────────────────────────────────────────────────
    [Fact(DisplayName = "해체-5 맨 뒤 분개 줄에서 실패하면 재고 · 원장 · 기록 · 분개가 모두 처음 값")]
    public async Task D5_뒤에서_실패하면_모두_되돌아간다()
    {
        if (Skip(nameof(D5_뒤에서_실패하면_모두_되돌아간다))) return;
        await using var db = await OpenAsync();
        // 제품 계정을 안 만든다 → 해체의 마지막 문장(제품 대변)이 계정 외래키(1452)에 걸린다
        await SeedAsync(db, withFinishedGoods: false);
        await SeedStockAsync(db, P, WhMain, 10m);
        await SeedStockAsync(db, X, WhA, 100m);
        await SeedStockAsync(db, Y, WhMain, 100m);
        var svc = NewService(db);
        var before = await SnapshotAsync(db);

        var ex = await Assert.ThrowsAsync<MySqlException>(() => svc.DisassembleAsync(Qty(2m), T, Uid));

        Assert.True(ex.Number == 1452 && ex.Message.Contains("fk_jl_account"),
            $"맨 뒤 분개 줄이 아니라 다른 자리에서 실패했다 — {ex.Number}: {ex.Message}");
        Assert.Equal(before, await SnapshotAsync(db));

        // 짝 — 그 계정만 만들면 같은 요청이 된다(실패한 까닭이 계정 하나뿐이었다)
        await SeedAccountAsync(db, FinishedGoods, "제품");
        await svc.DisassembleAsync(Qty(2m), T, Uid);
        Assert.NotEqual(before, await SnapshotAsync(db));
        Assert.Equal(8m, await StockAsync(db, P, WhMain));
    }

    private Task<string?> SnapshotAsync(MySqlConnection db) => db.ExecuteScalarAsync<string>("""
        SELECT CONCAT_WS('|',
          (SELECT GROUP_CONCAT(CONCAT_WS(':', item_id, warehouse_id, current_qty, avg_cost, last_updated_at) ORDER BY item_id, warehouse_id)
             FROM item_stock WHERE tenant_id=@T),
          (SELECT COUNT(*) FROM stock_ledger WHERE tenant_id=@T),
          (SELECT COUNT(*) FROM stock_adjust_logs WHERE tenant_id=@T),
          (SELECT COUNT(*) FROM journal_entries WHERE tenant_id=@T),
          (SELECT COUNT(*) FROM journal_lines WHERE tenant_id=@T))
        """, new { T });

    // ── 6 ─────────────────────────────────────────────────────────────────
    // 있는 것은 18개(9번 치)인데 2개씩 20번 부른다. 교착 · 잠금 대기 초과로 되돌아간 호출은 짝이 끝난 뒤 혼자 다시 부르므로,
    // 교착이 몇 번 나든 끝은 늘 성공 9 · 재고 부족 11 이다(홀수 번 치라 다섯째 판에서 마지막 2개를 둘이 다툰다).
    //   빨강 — 해체가 되풀이 · 누락되거나, 재고가 음수가 되거나, 재고 · 원장 · 기록 · 분개가 성공 횟수와 다를 때.
    //   거짓 빨강 — 혼자 부른 호출도 다섯 번 거푸 교착이면 빨강이다. 다툴 상대가 없어 정상이면 안 난다.
    //   거짓 초록 — ① 교착이 많아도 초록이다(횟수는 아래 줄로만 남는다 · DF-E-051-⑷)
    //              ② 빼는 문장의 「재고가 남았을 때만」 조건을 지워도 초록일 수 있다. 마지막 2개를 다투다 교착이 나면
    //                 다시 부를 때 앞쪽 재고 확인이 먼저 막기 때문이다. 교착 0 은 해체-28 이 잰다.
    [Fact(DisplayName = "해체-6 두 연결이 같은 완제품을 동시에 해체 — 성공한 횟수만큼만 움직이고 모자라면 거절한다")]
    public async Task D6_동시에_해체해도_성공한_만큼만_움직인다()
    {
        if (Skip(nameof(D6_동시에_해체해도_성공한_만큼만_움직인다))) return;
        const int rounds = 10, canSucceed = 9;
        const decimal opening = 2m * canSucceed;
        await using var c1 = await OpenAsync();
        await using var c2 = await OpenAsync();
        await SeedAsync(c1);
        await SeedStockAsync(c1, X, WhA, 1_000m);
        await SeedStockAsync(c1, Y, WhMain, 1_000m);
        await NewService(c1).AssembleAsync(Qty(opening), T, Uid);

        int firstOk = 0, deadlock = 0, lockWait = 0, firstShortage = 0; // 처음 부른 20번의 결과
        int ok = 0, shortage = 0;                                       // 다시 부른 것까지 끝난 결과
        for (var i = 0; i < rounds; i++)
        {
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var runs = new[] { c1, c2 }.Select(c => Task.Run(async () =>
            {
                await start.Task;
                return await TryDisassembleAsync(c);
            })).ToArray();
            start.SetResult();
            var first = await Task.WhenAll(runs); // 연결은 저마다 하나씩이라 헌법 #16 과 무관

            foreach (var (outcome, c) in first.Zip(new[] { c1, c2 }))
            {
                switch (outcome)
                {
                    case Outcome.Ok: firstOk++; break;
                    case Outcome.Deadlock: deadlock++; break;
                    case Outcome.LockWait: lockWait++; break;
                    default: firstShortage++; break;
                }

                var last = outcome;
                for (var retry = 0; retry < 5 && last is Outcome.Deadlock or Outcome.LockWait; retry++)
                    last = await TryDisassembleAsync(c);
                if (last == Outcome.Ok) ok++;
                else if (last == Outcome.Shortage) shortage++;
                else Assert.Fail($"{i + 1}회째 — 혼자 다섯 번 다시 불러도 {last}");
            }
        }

        var line = $"[해체-6] 두 연결 동시 해체 {rounds * 2}번 — 성공 {firstOk} · 교착 {deadlock} · 잠금 대기 초과 {lockWait} · 재고 부족 {firstShortage}"
                 + $" (되돌아간 것을 다시 부른 뒤 — 성공 {ok} · 재고 부족 {shortage})";
        _out.WriteLine(line);
        Console.Out.WriteLine(line);

        Assert.True(shortage >= 1, line);
        Assert.True((canSucceed, rounds * 2 - canSucceed) == (ok, shortage), line);
        Assert.True(await StockAsync(c1, P, WhMain) >= 0m, line);
        Assert.Equal(opening - 2m * ok, await StockAsync(c1, P, WhMain));
        Assert.Equal(1_000m - 2m * opening + 4m * ok, await StockAsync(c1, X, WhA));
        Assert.Equal(1_000m - 3m * opening + 6m * ok, await StockAsync(c1, Y, WhMain));
        Assert.Equal(0, await StockLedgerMismatchAsync(c1));
        Assert.Equal(3 * ok, await CountAsync(c1, "stock_ledger", DisassembleSource));
        Assert.Equal(3 * ok, await CountAsync(c1, "stock_adjust_logs", DisassembleLog));
        await AssertJournalAsync(c1, "bom_disassemble", RawMaterials, FinishedGoods, 3_800m * ok, entries: ok);
    }

    private enum Outcome { Ok, Deadlock, LockWait, Shortage }

    /// <summary>2개를 해체해 본다. 네 가지 말고 다른 실패는 그대로 던져 시험을 빨갛게 한다.</summary>
    private async Task<Outcome> TryDisassembleAsync(MySqlConnection c)
    {
        try
        {
            await NewService(c).DisassembleAsync(Qty(2m), T, Uid);
            return Outcome.Ok;
        }
        catch (MySqlException ex) when (ex.Number == 1213) { return Outcome.Deadlock; }
        catch (MySqlException ex) when (ex.Number == 1205) { return Outcome.LockWait; }
        catch (InvalidOperationException ex) when (ex.Message.Contains("완제품 재고")) { return Outcome.Shortage; }
    }

    // ── 7 ─────────────────────────────────────────────────────────────────
    // 시험 6 이 운에 맡기는 한 순간을 정해 놓고 만든다 — 해체가 「재고 있음」을 확인한 뒤, 빼기 전에 다른 사람이 마지막 2개를 가져간다.
    //   빨강 — 재고 줄을 잠근 뒤의 셈이 없어지거나 옛 값을 보면 거절하지 못한다.
    //   20261231 — 전에는 빼는 문장의 「재고가 남았을 때만」 조건이 없어지면 −2 가 됐다. 이제 잠근 뒤의 셈이 먼저 막아, 그 조건은 둘째 막이로 남고 이 시험은 재지 않는다.
    //   거짓 초록은 막았다 — 해체가 재고 줄을 기다리는 것을 본 뒤에만 놓아주고, 거래 앞의 확인이 아니라 잠근 뒤의 셈이 거절했는지 글로 가린다.
    //   거짓 빨강 — 30초 안에 해체가 재고 줄까지 못 가면 빨강이다(느린 서버). 그 까닭을 글로 남긴다.
    [Fact(DisplayName = "해체-7 재고를 확인한 뒤 다른 사람이 먼저 빼 가면 거절하고 음수가 되지 않는다")]
    public async Task D7_확인한_뒤_재고가_없어지면_거절한다()
    {
        if (Skip(nameof(D7_확인한_뒤_재고가_없어지면_거절한다))) return;
        await using var other = await OpenAsync();
        await using var c = await OpenAsync();
        await SeedAsync(other);
        await SeedStockAsync(other, P, WhMain, 2m);

        // 다른 사람이 2개를 빼고 아직 확정하지 않았다 → 해체의 앞쪽 확인에는 2개로 보이고, 재고 줄은 잠겨 있다
        await using var tx = await other.BeginTransactionAsync();
        await other.ExecuteAsync("""
            UPDATE item_stock SET current_qty = current_qty - 2 WHERE tenant_id=@T AND item_id=@P AND warehouse_id=@W;
            INSERT INTO stock_ledger (tenant_id, item_id, warehouse_id, ledger_date, ym, move_type, source_type, source_id, qty_in, qty_out)
            VALUES (@T, @P, @W, '2026-01-02', '2026-01', 'out', 'gate_other', UUID(), 0, 2);
            """, new { T, P, W = WhMain }, tx);

        var thread = c.ServerThread;
        var run = Task.Run(() => NewService(c).DisassembleAsync(Qty(2m), T, Uid));
        var waiting = false;
        for (var i = 0; i < 300 && !waiting && !run.IsCompleted; i++)
        {
            await Task.Delay(100);
            waiting = await other.ExecuteScalarAsync<int>("""
                SELECT COUNT(*) FROM information_schema.PROCESSLIST
                 WHERE ID=@Id AND (INFO LIKE '%INSERT INTO stock_adjust_logs%' OR INFO LIKE '%UPDATE item_stock%' OR INFO LIKE '%FROM item_stock%FOR UPDATE%')
                """, new { Id = thread }, tx) == 1;
        }
        await tx.CommitAsync();
        var ex = await Record.ExceptionAsync(() => run);

        Assert.True(waiting, $"해체가 재고 줄을 기다리는 것을 못 봤다 — 재려던 순간이 안 만들어졌다: {ex}");
        Assert.Contains("완제품 재고 부족:", Assert.IsType<InvalidOperationException>(ex).Message); // 앞쪽 확인의 글은 「완제품 재고가 부족합니다」
        Assert.Equal(0m, await StockAsync(other, P, WhMain));
        Assert.Equal(0, await StockLedgerMismatchAsync(other));
        Assert.Equal(0, await CountAsync(other, "stock_ledger", DisassembleSource));
        Assert.Equal(0, await CountAsync(other, "stock_adjust_logs", DisassembleLog));
        Assert.Equal(0, await CountAsync(other, "journal_entries", "source_type='bom_disassemble'"));
    }

    // ── 8 ~ 13 (결함 47) ──────────────────────────────────────────────────
    /// <summary>그 계정에 남은 돈(차변 − 대변).</summary>
    private Task<decimal> AccountAsync(MySqlConnection db, string code) => db.ExecuteScalarAsync<decimal>(
        "SELECT COALESCE(SUM(debit_amount - credit_amount), 0) FROM journal_lines WHERE tenant_id=@T AND account_code=@Code", new { T, Code = code });

    /// <summary>제품 계정이 없던 때의 생산 분개 — 재공품 차 / 원재료 대.</summary>
    private Task SeedOldProductionAsync(MySqlConnection db, decimal amount) => db.ExecuteAsync("""
        INSERT INTO journal_entries (entry_id, tenant_id, entry_no, entry_date, ym, description, source_type, source_id, is_confirmed)
        VALUES (@E, @T, 'JE-OLD', '2026-01-01', '2026-01', @Desc, 'bom_production', UUID(), 1);
        INSERT INTO journal_lines (entry_id, tenant_id, account_code, debit_amount, credit_amount)
        VALUES (@E, @T, '16900', @A, 0), (@E, @T, '14600', 0, @A);
        """, new { E = Guid.NewGuid().ToString(), T, A = amount, Desc = $"BOM생산 원가기표: 해체시험 BOM(BOM:{BomId})" });

    [Theory(DisplayName = "결함 47 해체-8 완제품 단가가 0이어도, 자재 합과 달라도 해체 금액은 자재 금액의 합이다")]
    [InlineData(0)]
    [InlineData(9_999)]
    public async Task Disassemble_AmountIsMaterialCost(int productPrice)
    {
        if (Skip(nameof(Disassemble_AmountIsMaterialCost))) return;
        await using var db = await OpenAsync();
        await SeedAsync(db);
        await SeedStockAsync(db, P, WhMain, 10m);
        await db.ExecuteAsync("UPDATE items SET purchase_price=@Price WHERE item_id=@P", new { Price = productPrice, P });

        await NewService(db).DisassembleAsync(Qty(3m), T, Uid);

        await AssertJournalAsync(db, "bom_disassemble", RawMaterials, FinishedGoods, 5_700m, entries: 1);
    }

    [Fact(DisplayName = "결함 47 해체-9 3개 생산 뒤 3개 해체 — 완제품 단가가 달라도 제품 · 원재료가 처음으로 돌아온다")]
    public async Task ProduceThenDisassemble_ProductIsZero()
    {
        if (Skip(nameof(ProduceThenDisassemble_ProductIsZero))) return;
        await using var db = await OpenAsync();
        await SeedAsync(db);
        await SeedStockAsync(db, X, WhA, 100m);
        await SeedStockAsync(db, Y, WhMain, 100m);
        await db.ExecuteAsync("UPDATE items SET purchase_price=7777 WHERE item_id=@P", new { P });
        var svc = NewService(db);

        await svc.AssembleAsync(Qty(3m), T, Uid);
        Assert.Equal((5_700m, -5_700m), (await AccountAsync(db, FinishedGoods), await AccountAsync(db, RawMaterials)));
        await svc.DisassembleAsync(Qty(3m), T, Uid);

        Assert.Equal((0m, 0m), (await AccountAsync(db, FinishedGoods), await AccountAsync(db, RawMaterials)));
        Assert.Equal(0, await CountAsync(db, "journal_lines", "account_code='16900'"));
    }

    [Fact(DisplayName = "결함 47 해체-10 옛 생산이 재공품에 남긴 돈을 먼저 빼고, 넘는 몫만 제품에서 뺀다")]
    public async Task Disassemble_TakesOldWorkInProcessFirst()
    {
        if (Skip(nameof(Disassemble_TakesOldWorkInProcessFirst))) return;
        await using var db = await OpenAsync();
        await SeedAsync(db);
        await SeedStockAsync(db, P, WhMain, 10m);
        await SeedOldProductionAsync(db, 5_000m);
        var svc = NewService(db);

        await svc.DisassembleAsync(Qty(2m), T, Uid);   // 3,800 — 모두 옛 재공품에서
        Assert.Equal((1_200m, 0m), (await AccountAsync(db, WorkInProcess), await AccountAsync(db, FinishedGoods)));
        await svc.DisassembleAsync(Qty(2m), T, Uid);   // 3,800 — 옛 1,200 + 제품 2,600
        Assert.Equal((0m, -2_600m), (await AccountAsync(db, WorkInProcess), await AccountAsync(db, FinishedGoods)));
        await svc.DisassembleAsync(Qty(2m), T, Uid);   // 3,800 — 모두 제품에서
        Assert.Equal((0m, -6_400m), (await AccountAsync(db, WorkInProcess), await AccountAsync(db, FinishedGoods)));
    }

    [Fact(DisplayName = "결함 47 해체-11 다른 BOM 이 재공품에 남긴 돈은 건드리지 않는다")]
    public async Task Disassemble_LeavesOtherBomWorkInProcess()
    {
        if (Skip(nameof(Disassemble_LeavesOtherBomWorkInProcess))) return;
        await using var db = await OpenAsync();
        await SeedAsync(db);
        await SeedStockAsync(db, P, WhMain, 10m);
        await SeedOldProductionAsync(db, 5_000m);
        await db.ExecuteAsync("UPDATE journal_entries SET description='BOM생산 원가기표: 다른 것(BOM:other)' WHERE tenant_id=@T", new { T });

        await NewService(db).DisassembleAsync(Qty(2m), T, Uid);

        Assert.Equal((5_000m, -3_800m), (await AccountAsync(db, WorkInProcess), await AccountAsync(db, FinishedGoods)));
    }

    [Fact(DisplayName = "결함 47 해체-12 자재로 쓴 상품은 상품매입에서, 다른 BOM 의 완제품은 제품에서 빠지고 해체하면 그대로 돌아온다")]
    public async Task Materials_UseTheirOwnHomeAccount()
    {
        if (Skip(nameof(Materials_UseTheirOwnHomeAccount))) return;
        await using var db = await OpenAsync();
        await SeedAsync(db);
        await SeedAccountAsync(db, "50100", "상품매입");
        await SeedStockAsync(db, X, WhA, 100m);
        await SeedStockAsync(db, Y, WhMain, 100m);
        // X = 그냥 상품 · Y = 상품으로 등록했지만 꺼진 BOM 의 완제품
        await db.ExecuteAsync("""
            UPDATE items SET item_type='product' WHERE item_id IN (@X, @Y);
            INSERT INTO bom_headers (bom_id, tenant_id, product_item_id, bom_name, is_active) VALUES (UUID(), @T, @Y, '꺼진 BOM', 0);
            """, new { X, Y, T });
        var svc = NewService(db);

        await svc.AssembleAsync(Qty(10m), T, Uid);     // X 4,000 · Y 15,000
        Assert.Equal((-4_000m, 4_000m, 0m), (await AccountAsync(db, "50100"), await AccountAsync(db, FinishedGoods), await AccountAsync(db, RawMaterials)));
        await svc.DisassembleAsync(Qty(10m), T, Uid);
        Assert.Equal((0m, 0m), (await AccountAsync(db, "50100"), await AccountAsync(db, FinishedGoods)));
    }

    [Fact(DisplayName = "결함 47 · 51 상품으로 등록한 BOM 완제품 — 매입 · 반품 · 생산 · 해체 · 실사가 모두 제품 계정, 상품매입 0")]
    public async Task HomeAccount_SameInFivePlaces()
    {
        if (Skip(nameof(HomeAccount_SameInFivePlaces))) return;
        await using var db = await OpenAsync();
        await SeedAsync(db);
        await SeedJournalAccountsAsync(db);
        await SeedStockAsync(db, X, WhA, 100m);
        await SeedStockAsync(db, Y, WhMain, 100m);
        var (receipt, back) = (Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
        await db.ExecuteAsync("""
            SET FOREIGN_KEY_CHECKS=0;
            INSERT INTO purchase_receipt_items (receipt_item_id, receipt_id, tenant_id, item_id, qty, unit_price, supply_amount, vat_amount)
            VALUES (UUID(), @R, @T, @P, 10, 1900, 19000, 0);
            INSERT INTO purchase_return_items (return_item_id, return_id, tenant_id, item_id, qty, unit_price, supply_amount, vat_amount)
            VALUES (UUID(), @B, @T, @P, 2, 1900, 3800, 0);
            SET FOREIGN_KEY_CHECKS=1;
            """, new { R = receipt, B = back, T, P });
        await using (var tx = await db.BeginTransactionAsync())
        {
            await AutoJournalHelper.RecordPurchaseConfirmAsync(db, tx, T, receipt, "R", DateTime.Today, "P", 19_000m, 0m, null, default);
            await AutoJournalHelper.RecordPurchaseReturnAsync(db, tx, T, back, "B", DateTime.Today, "P", 3_800m, 0m, null, default);
            await tx.CommitAsync();
        }
        var bom = NewService(db);
        await bom.AssembleAsync(Qty(3m), T, Uid);
        await bom.DisassembleAsync(Qty(1m), T, Uid);
        await CountProductAsync(db, 1m);   // 2개 → 1개

        Assert.Equal(
            new[] { ("bom_disassemble", -1_900m), ("bom_production", 5_700m), ("purchase", 19_000m), ("purchase_return", -3_800m), ("stock_adjustment", -1_900m) },
            await ProductLinesAsync(db));
        Assert.Equal(0, await CountAsync(db, "journal_lines", "account_code='50100'"));
    }

    [Fact(DisplayName = "결함 47 · 51 BOM 을 끈 뒤 실사해도 제품 계정")]
    public async Task HomeAccount_BomTurnedOff_StaysProduct()
    {
        if (Skip(nameof(HomeAccount_BomTurnedOff_StaysProduct))) return;
        await using var db = await OpenAsync();
        await SeedAsync(db);
        await SeedJournalAccountsAsync(db);
        await SeedStockAsync(db, P, WhMain, 5m);
        await db.ExecuteAsync("UPDATE bom_headers SET is_active=0 WHERE tenant_id=@T", new { T });

        await CountProductAsync(db, 4m);

        Assert.Equal(new[] { ("stock_adjustment", -1_900m) }, await ProductLinesAsync(db));
        Assert.Equal(0, await CountAsync(db, "journal_lines", "account_code='50100'"));
    }

    private async Task SeedJournalAccountsAsync(MySqlConnection db)
    {
        foreach (var (code, name) in new[] { ("50100", "상품매입"), ("23200", "외상매입금"), ("95900", "재고자산감모손실") })
            await SeedAccountAsync(db, code, name);
    }

    /// <summary>완제품을 세어 실사로 적는다. 단가는 평균 단가가 0 이라 매입단가 1,900.</summary>
    private Task CountProductAsync(MySqlConnection db, decimal counted) =>
        new StockService(Mock.Of<IUnitOfWork>(), Mock.Of<ICurrentTenant>(), db, Mock.Of<IAuditService>())
            .AdjustStockAsync(T, Uid, new HitPan.Application.DTOs.Stock.StockAdjustRequest { ItemId = P, WarehouseId = WhMain, ActualQty = counted });

    /// <summary>제품 계정에 적힌 줄 — 어느 분개인지와 차변 − 대변.</summary>
    private async Task<(string, decimal)[]> ProductLinesAsync(MySqlConnection db) =>
        (await db.QueryAsync<(string, decimal)>("""
            SELECT e.source_type, l.debit_amount - l.credit_amount
              FROM journal_entries e JOIN journal_lines l ON l.entry_id = e.entry_id
             WHERE e.tenant_id=@T AND l.account_code='15000' ORDER BY e.source_type
            """, new { T })).ToArray();

    [Fact(DisplayName = "결함 47 해체-13 두 연결이 옛 재공품이 남은 BOM 을 동시에 해체 — 재공품을 두 번 빼지 않는다")]
    public async Task Disassemble_Concurrent_TakesOldWorkInProcessOnce()
    {
        if (Skip(nameof(Disassemble_Concurrent_TakesOldWorkInProcessOnce))) return;
        await using var c1 = await OpenAsync();
        await using var c2 = await OpenAsync();
        await SeedAsync(c1);
        await SeedStockAsync(c1, P, WhMain, 4m);
        await SeedOldProductionAsync(c1, 3_800m);

        var first = await Task.WhenAll(new[] { c1, c2 }.Select(c => Task.Run(() => TryDisassembleAsync(c)))); // 연결은 저마다 하나씩
        foreach (var (outcome, c) in first.Zip(new[] { c1, c2 }))
        {
            var last = outcome;
            for (var retry = 0; retry < 5 && last is Outcome.Deadlock or Outcome.LockWait; retry++) last = await TryDisassembleAsync(c);
            Assert.Equal(Outcome.Ok, last);
        }

        Assert.Equal((0m, -3_800m), (await AccountAsync(c1, WorkInProcess), await AccountAsync(c1, FinishedGoods)));
    }
}

/// <summary>
/// 글자만 보는 낮은 등급의 검사 — 분개만 <c>DateTime.UtcNow</c> 로 되돌아가면 위 시험 3 은 <b>한국 오전 0~9시에만</b> 빨강이라 하나 더 둔다.
/// DB 가 없어도 돈다.
/// </summary>
public sealed class BomDisassembleGateSourceTests
{
    [Fact(DisplayName = "해체-글자 조립 · 해체 안에 UTC 날짜 · DB 서버 날짜가 없고 업무 날짜는 한 번만 정한다")]
    public void 조립_해체는_업무_날짜_하나만_쓴다()
    {
        var code = SourceText.StripComments(ReadBomService());
        foreach (var (from, to) in new[]
        {
            ("public async Task AssembleAsync(", "public async Task DisassembleAsync("),
            ("public async Task DisassembleAsync(", "public async Task<List<StockAlertDto>> GetAlertsAsync("),
        })
        {
            var problems = Problems(Between(code, from, to));
            Assert.True(problems.Count == 0, $"{from} — {string.Join(" · ", problems)}");
        }
    }

    [Fact(DisplayName = "해체-글자 짝 옛 글을 넣으면 걸린다")]
    public void 옛_글을_넣으면_걸린다()
    {
        const string good = "var workDate = BusinessDate.Today; f(workDate);";
        Assert.Empty(Problems(good));
        Assert.Single(Problems(good + " g(DateTime.UtcNow);"));
        Assert.Single(Problems(good + " \"VALUES (curdate())\""));
        Assert.Single(Problems(good + " g(BusinessDate.Today);"));
        Assert.Single(Problems("f(workDate);"));
    }

    private static List<string> Problems(string body)
    {
        var found = new List<string>();
        foreach (var banned in new[] { "DateTime.UtcNow", "DateTime.Now", "DateTime.Today", "CURDATE", "CURRENT_DATE" })
            if (body.Contains(banned, StringComparison.OrdinalIgnoreCase)) found.Add($"{banned} 이 있다");
        var days = body.Split("BusinessDate.Today").Length - 1;
        if (days != 1) found.Add($"BusinessDate.Today 가 {days}번이다(한 번이어야 한 값)");
        return found;
    }

    private static string Between(string code, string from, string to)
    {
        var a = code.IndexOf(from, StringComparison.Ordinal);
        var b = a < 0 ? -1 : code.IndexOf(to, a + from.Length, StringComparison.Ordinal);
        Assert.True(a >= 0 && b > a, $"메서드 경계를 못 찾았다: {from} … {to}");
        return code[a..b];
    }

    private static string ReadBomService()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "HitPan.Application"))) dir = dir.Parent;
        Assert.True(dir is not null, "레포 루트를 못 찾았다");
        return File.ReadAllText(Path.Combine(dir!.FullName, "src", "HitPan.Application", "Services", "BomService.cs"));
    }
}
