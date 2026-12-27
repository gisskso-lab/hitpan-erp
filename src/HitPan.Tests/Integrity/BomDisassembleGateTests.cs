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
/// <para>🔴 <b>못 보는 것</b> — 「원래대로」 안 되는 세 경우(Loss · 소수 수량을 나눠 해체 / 조립 뒤 BOM 고침 / 조립 뒤 단가 바뀜)는
/// 재고 = 원장이 그대로 맞아서 이 시험이 모두 초록이어도 안 드러난다(<c>DF-E-051-⑶</c>). 여기 자료는 Loss 0 · 정수 · 같은 단가다.</para>
/// </remarks>
[Collection("DeviceAndKeyGate")]
public sealed class BomDisassembleGateTests : IClassFixture<LegacyBalanceMatchDbFixture>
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

    private async Task SeedAsync(MySqlConnection db, bool withWorkInProcess = true)
    {
        await SeedAccountAsync(db, RawMaterials, "원재료");
        if (withWorkInProcess) await SeedAccountAsync(db, WorkInProcess, "재공품");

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

        // 분개 — 조립 19,000(재공품 차 / 원재료 대) · 해체 3,800(원재료 차 / 재공품 대)
        await AssertJournalAsync(db, "bom_production", WorkInProcess, RawMaterials, 19_000m, entries: 1);
        await AssertJournalAsync(db, "bom_disassemble", RawMaterials, WorkInProcess, 3_800m, entries: 1);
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
        await AssertJournalAsync(db, "bom_disassemble", RawMaterials, WorkInProcess, 7_600m, entries: 2);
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
        // 재공품 계정을 안 만든다 → 해체의 마지막 문장(재공품 대변)이 계정 외래키(1452)에 걸린다
        await SeedAsync(db, withWorkInProcess: false);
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
        await SeedAccountAsync(db, WorkInProcess, "재공품");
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
    [Fact(DisplayName = "해체-6 두 연결이 같은 완제품을 동시에 해체 — 성공한 횟수만큼만 움직인다")]
    public async Task D6_동시에_해체해도_성공한_만큼만_움직인다()
    {
        if (Skip(nameof(D6_동시에_해체해도_성공한_만큼만_움직인다))) return;
        const int rounds = 10;
        await using var c1 = await OpenAsync();
        await using var c2 = await OpenAsync();
        await SeedAsync(c1);
        await SeedStockAsync(c1, X, WhA, 1_000m);
        await SeedStockAsync(c1, Y, WhMain, 1_000m);
        await NewService(c1).AssembleAsync(Qty(30m), T, Uid);

        // 2개씩 20번 = 40개를 부른다. 있는 것은 30개라 뒤쪽에서는 재고 부족도 섞인다(음수가 되면 여기서 드러난다).
        int ok = 0, deadlock = 0, lockWait = 0, shortage = 0;
        for (var i = 0; i < rounds; i++)
        {
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var runs = new[] { c1, c2 }.Select(c => Task.Run(async () =>
            {
                await start.Task;
                await NewService(c).DisassembleAsync(Qty(2m), T, Uid);
            })).ToArray();
            start.SetResult();

            foreach (var run in runs)
            {
                var ex = await Record.ExceptionAsync(() => run);
                switch (ex)
                {
                    case null: ok++; break;
                    case MySqlException { Number: 1213 }: deadlock++; break;
                    case MySqlException { Number: 1205 }: lockWait++; break;
                    case InvalidOperationException when ex.Message.Contains("완제품 재고"): shortage++; break;
                    default: Assert.Fail($"{i + 1}회째 예상 밖 실패: {ex}"); break;
                }
            }
        }

        var line = $"[해체-6] 두 연결 동시 해체 {rounds * 2}번 — 성공 {ok} · 교착 {deadlock} · 잠금 대기 초과 {lockWait} · 재고 부족 {shortage}";
        _out.WriteLine(line);
        Console.Out.WriteLine(line);

        Assert.True(ok > 0, line);
        Assert.Equal(30m - 2m * ok, await StockAsync(c1, P, WhMain));
        Assert.True(await StockAsync(c1, P, WhMain) >= 0m, line);
        Assert.Equal(1_000m - 60m + 4m * ok, await StockAsync(c1, X, WhA));
        Assert.Equal(1_000m - 90m + 6m * ok, await StockAsync(c1, Y, WhMain));
        Assert.Equal(0, await StockLedgerMismatchAsync(c1));
        Assert.Equal(3 * ok, await CountAsync(c1, "stock_ledger", DisassembleSource));
        Assert.Equal(3 * ok, await CountAsync(c1, "stock_adjust_logs", DisassembleLog));
        await AssertJournalAsync(c1, "bom_disassemble", RawMaterials, WorkInProcess, 3_800m * ok, entries: ok);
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
