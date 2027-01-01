using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Dapper;
using HitPan.Application.Interfaces;
using MySqlConnector;
using Xunit;
using Xunit.Abstractions;

namespace HitPan.Tests.Integrity;

/// <summary>
/// DB-158(월 집계 · 마감의 수금 · 지급) · DB-159(업체 잔액)를 <b>앞 판 구조에 옛 자료가 든 DB</b> 위에서 실물 적용기로 돌린 증거.
/// 앞 판 = 커밋 89692a6e 의 출하 DDL. 회사 둘 · 자료는 모두 가상이고, 기대값은 손으로 셈해 숫자로 적었다(SQL 의 식을 쓰지 않는다).
/// <para>앞 판 DDL 은 <c>Fixtures</c> 에 그대로 넣어 두었다. CI 는 얕은 복제라 그 커밋을 못 읽는다.
/// 넣어 둔 파일이 그 커밋의 것과 같은지는 깃이 매기는 파일 번호(blob)로 잰다. 다르면 실패하고, 건너뛰지 않는다.</para>
/// </summary>
[Collection(MigrationRunnerSqlDirCollection.Name)]
public sealed class MigrationUpgradeProofGateTests : IDisposable
{
    /// <summary><c>git rev-parse 89692a6e:installer/hitpan_db_clean.sql</c></summary>
    private const string OldDdlBlob = "281dc9ed3cc7511fffffceb57beb7a2169dce0c2";

    private const string A = "w13m-a", B = "w13m-b";
    private const string SeedTime = "2026-12-01 09:00:00";

    private readonly MigrationGateDb _old = new("HITPAN_W13M_OLD_DB", "w13mold");
    private readonly MigrationGateDb _new = new("HITPAN_W13M_NEW_DB", "w13mnew");
    private readonly ITestOutputHelper _out;

    public MigrationUpgradeProofGateTests(ITestOutputHelper output) => _out = output;

    // ── 손으로 셈한 값 ────────────────────────────────────────────
    // 월 집계: 매출 / 매입 / 수금 / 지급. null = 줄이 없음.
    private static readonly Row[] Months =
    [
        // 달 줄이 없는 달. 수금 400,000 + 20,000 + 9,000 + 1,000 = 430,000 · 지급 100,000
        new($"{A}|202512", null, "0/0/430000/100000"),
        // 달 줄이 없는 달. 수금 300,000 + 200,000(31일) = 500,000 · 지급 150,000
        new($"{A}|202601", null, "0/0/500000/150000"),
        new($"{A}|202602", "1000000/400000/0/0", "1000000/400000/0/0"),             // 수금도 지급도 없는 달
        new($"{A}|202603", "700000/300000/0/0", "700000/300000/0/70000"),           // 수금 없이 지급만(1일)
        new($"{A}|202604", "800000/350000/120000/80000", "800000/350000/120000/80000"), // 이미 맞는 달
        // 이관 9,000,000 · 지운 것 40,000 은 뺀다. 지급은 이관 7,000,000 · 지운 것 30,000 을 뺀다
        new($"{A}|202605", "900000/450000/0/0", "900000/450000/250000/60000"),
        new($"{A}|202606", "2000000/900000/0/0", "2000000/900000/330000/110000"),
        new($"{A}|202607", "1100000/500000/0/0", "1100000/500000/510000/90000"),
        new($"{A}|202608", "1200000/550000/0/0", "1200000/550000/45000/0"),
        new($"{A}|202609", "1300000/600000/0/0", "1300000/600000/0/0"),
        new($"{A}|202610", "0/0/77000/0", "0/0/0/0"),                               // 수금을 지웠는데 남은 값
        new($"{A}|202611", "100000/0/0/0", "100000/0/0/0"),                         // 이관 수금 5,000,000 만 있는 달
        new($"{B}|202601", "5000000/0/200000/0", "5000000/0/200000/0"),             // 다른 회사 · 이미 맞음
        new($"{B}|202606", "44000/0/0/0", "44000/0/1000/2000"),                     // 다른 회사 · 제 값만
        new($"{B}|202607", "10000/0/0/0", "10000/0/0/0"),                           // 다른 회사 · 돈이 없음
    ];

    // 마감: 상태 / 매출 / 매입 / 수금 / 지급
    private static readonly Row[] Closings =
    [
        new($"{A}|202603", "closed/700000/300000/0/65000", "closed/700000/300000/0/65000"),             // 지급만 있는 마감
        new($"{A}|202604", "closed/800000/350000/120000/80000", "closed/800000/350000/120000/80000"),
        new($"{A}|202606", "closed/2000000/900000/0/0", "closed/2000000/900000/330000/110000"),         // 0/0 인 마감
        new($"{A}|202607", "closed/1100000/500000/500000/0", "closed/1100000/500000/500000/0"),         // 수금만 있는 마감
        new($"{A}|202608", "reopened/1200000/550000/0/0", "reopened/1200000/550000/0/0"),               // 다시 연 달
        new($"{A}|202609", "closed/1300000/600000/0/0", "closed/1300000/600000/0/0"),                   // 돈이 없던 마감
        new($"{A}|202611", "closed/100000/0/0/0", "closed/100000/0/0/0"),                               // 이관만 있는 마감
        new($"{B}|202606", "closed/44000/0/0/0", "closed/44000/0/1000/2000"),
        new($"{B}|202607", "closed/10000/0/0/0", "closed/10000/0/0/0"),
    ];

    // 업체 잔액: 판매 / 수금 / 매입 / 지급 / 받을 돈 / 줄 돈
    private static readonly Row[] Balances =
    [
        // 두 번 더해진 업체. 앞 = (1,000,000 + 1,100,000) + (500,000 + 550,000) · 매입 300,000 + 330,000
        new($"{A}|a1", "3150000/400000/630000/100000/2750000/530000", "1650000/400000/330000/100000/1250000/230000"),
        new($"{A}|a2", "220000/20000/55000/0/200000/55000", "220000/20000/55000/0/200000/55000"),       // 맞는 업체
        // 반품. 앞 = 800,000 + 880,000 - 100,000 · 600,000 + 660,000 - 200,000 / 뒤 = 880,000 - 110,000 · 660,000 - 220,000
        new($"{A}|a3", "1580000/0/1060000/0/1580000/1060000", "770000/0/440000/0/770000/440000"),
        new($"{A}|a4", "2100000/500000/640000/0/1600000/640000", "0/0/0/0/0/0"),                        // 전표가 다 없어진 업체
        new($"{A}|a5", null, "99000/9000/0/0/90000/0"),                                                 // 잔액 줄이 없는 업체
        new($"{A}|a6", "0/0/0/0/0/0", "0/0/0/0/0/0"),                                                   // 이관만 · 줄 있음
        new($"{A}|a7", null, null),                                                                     // 이관만 · 줄 없음
        // 돈만 오간 업체(맞음). 수금 300+200+120+250+330+510+45 = 1,755천 · 지급 150+70+80+60+110+90 = 560천
        new($"{A}|a8", "0/1755000/0/560000/-1755000/-560000", "0/1755000/0/560000/-1755000/-560000"),
        new($"{A}|a9", "21000/1000/0/0/20000/0", "11000/1000/0/0/10000/0"),                             // 이관 + 새 전표 10,000 + 1,000
        new($"{B}|b1", "1100000/201000/0/2000/899000/-2000", "1100000/201000/0/2000/899000/-2000"),     // 다른 회사 · 맞음
        new($"{B}|b2", "84000/0/0/0/84000/0", "44000/0/0/0/44000/0"),                                   // 다른 회사 · 두 번 더해짐
    ];

    // 활동 기록: 표|회사|달 또는 업체|앞|뒤. 158 은 수금/지급, 159 는 판매/수금/매입/지급
    private static readonly string[] Trail158 =
    [
        $"monthly_summary|{A}|202512|0/0|430000/100000", $"monthly_summary|{A}|202601|0/0|500000/150000",
        $"monthly_summary|{A}|202603|0/0|0/70000", $"monthly_summary|{A}|202605|0/0|250000/60000",
        $"monthly_summary|{A}|202606|0/0|330000/110000", $"monthly_summary|{A}|202607|0/0|510000/90000",
        $"monthly_summary|{A}|202608|0/0|45000/0", $"monthly_summary|{A}|202610|77000/0|0/0",
        $"monthly_summary|{B}|202606|0/0|1000/2000",
        $"monthly_closing|{A}|202606|0/0|330000/110000", $"monthly_closing|{B}|202606|0/0|1000/2000",
    ];

    private static readonly string[] Trail159 =
    [
        $"partner_balance|{A}|a1|3150000/400000/630000/100000|1650000/400000/330000/100000",
        $"partner_balance|{A}|a3|1580000/0/1060000/0|770000/0/440000/0",
        $"partner_balance|{A}|a4|2100000/500000/640000/0|0/0/0/0",
        $"partner_balance|{A}|a5|0/0/0/0|99000/9000/0/0",
        $"partner_balance|{A}|a9|21000/1000/0/0|11000/1000/0/0",
        $"partner_balance|{B}|b2|84000/0/0/0|44000/0/0/0",
    ];

    // 원장: 줄 수 / 합. 재고 들 10 + 5 = 15 · 날 3 · 분개 차변 1,100,000 + 44,000 = 대변
    private const string LedgerExpected = "재고 3줄 15/3 · 전표 2건 · 분개 6줄 1144000/1144000";

    // ── 시험 ─────────────────────────────────────────────────────

    [Fact(DisplayName = "이관 증거 ① 앞 판 DB 를 실물 적용기로 올린다 — 158 · 159 의 앞값 · 뒤값이 손 셈과 같고, 맞던 줄 · 다른 회사 · 원장은 그대로, 두 번째는 0건")]
    public async Task OldDatabase_UpgradesToHandCountedValues()
    {
        const string gate = "이관 증거 ①";
        if (!await _old.ReadyAsync(gate, OldDdlPath())) return;
        await using var db = await _old.OpenAsync();
        await SeedAsync(db);
        await AssertValuesAsync(db, after158: false, after159: false);
        Assert.Equal(LedgerExpected, await LedgerAsync(db));
        var vouchers = await VoucherChecksumAsync(db);

        MigrationGateDb.MaterializeRepoSql();
        try
        {
            var pending = await PendingAsync(db);
            Assert.Equal(new[] { "DB-151", "DB-152", "DB-153", "DB-154", "DB-155", "DB-156", "DB-157", "DB-158", "DB-159" }, pending.Take(9));

            var first = await _old.RunRealRunnerAsync();
            Assert.True(first.Success, $"[{gate}] {first.FailedMigrationId}: {first.FailureMessage}");
            Assert.Equal(pending, first.AppliedMigrationIds);

            await PrintAsync(db);
            await AssertValuesAsync(db, after158: true, after159: true);
            await AssertUntouchedRowsAsync(db);
            Assert.Equal(LedgerExpected, await LedgerAsync(db));
            Assert.Equal(vouchers, await VoucherChecksumAsync(db));
            // 처음부터 있던 1줄 + 158 이 11줄 + 159 가 6줄. 다른 마이그가 남긴 줄도 없다.
            Assert.Equal(1 + 11 + 6, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM audit_trail"));

            var stamps = await StampsAsync(db);
            var second = await _old.RunRealRunnerAsync();
            Assert.True(second.Success, $"[{gate}] 2회차: {second.FailureMessage}");
            Assert.Empty(second.AppliedMigrationIds);

            // 적용 기록이 막아 준 것만이 아니라, 기록이 없어 다시 돌아도 같은지 본다.
            await db.ExecuteAsync("DELETE FROM schema_migrations WHERE migration_id IN ('DB-158', 'DB-159')");
            var again = await _old.RunRealRunnerAsync();
            Assert.True(again.Success, $"[{gate}] 다시 적용: {again.FailureMessage}");
            Assert.Equal(new[] { "DB-158", "DB-159" }, again.AppliedMigrationIds);

            await AssertValuesAsync(db, after158: true, after159: true);
            Assert.Equal(stamps, await StampsAsync(db));
            Assert.Equal(18, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM audit_trail"));
            Assert.Equal(LedgerExpected, await LedgerAsync(db));
            Assert.Equal(vouchers, await VoucherChecksumAsync(db));
        }
        finally
        {
            MigrationGateDb.CleanRunnerSqlDir();
        }
    }

    [Theory(DisplayName = "이관 증거 ② 도중에 실패하면 바로 되돌아가(열린 거래 0 · 다른 사람의 등록이 됨) 값 · 활동 기록이 하나도 안 바뀌고 적용 기록에 실패로 남으며, 까닭을 없애고 다시 돌리면 끝까지 간다")]
    [InlineData("DB-158", "monthly_closing", "`year_month`", "202606", 1)]   // 회사 A 의 마감을 고친 뒤 회사 B 에서
    [InlineData("DB-159", "partner_balance", "partner_id", "b2", 4)]         // 회사 A 의 업체 넷을 고친 뒤 회사 B 에서
    public async Task FailsHalfway_NothingChanges_ThenRecovers(string id, string table, string keyColumn, string failKey, int rowsBefore)
    {
        var gate = $"이관 증거 ② {id}";
        var is159 = id == "DB-159";
        if (!await _old.ReadyAsync(gate, OldDdlPath())) return;
        await using var db = await _old.OpenAsync();
        await SeedAsync(db);
        var vouchers = await VoucherChecksumAsync(db);

        // 어느 줄까지 고치다 멈췄는지는 되돌아가지 않는 표(MyISAM)에 남긴다.
        await db.ExecuteAsync("CREATE TABLE w13m_seen (k VARCHAR(80)) ENGINE=MyISAM DEFAULT CHARSET=utf8mb4");
        await db.ExecuteAsync($@"
            CREATE TRIGGER w13m_fail BEFORE UPDATE ON {table} FOR EACH ROW
            BEGIN
                INSERT INTO w13m_seen VALUES (CONCAT(NEW.tenant_id, '|', NEW.{keyColumn}));
                IF NEW.tenant_id = '{B}' AND NEW.{keyColumn} = '{failKey}' THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'w13m planned failure';
                END IF;
            END");

        MigrationGateDb.MaterializeRepoSql();
        try
        {
            var pending = await PendingAsync(db);
            var at = pending.IndexOf(id);

            var failed = await _old.RunRealRunnerAsync();
            Assert.False(failed.Success, $"[{gate}] 도중에 실패했는데 적용기가 성공이라 했다.");
            Assert.Equal(id, failed.FailedMigrationId);
            Assert.Contains("w13m planned failure", failed.FailureMessage);
            Assert.Equal(pending.Take(at), failed.AppliedMigrationIds);

            // 적용기의 연결을 끊지 않고 실패한 바로 그때를 잰다. 프로그램은 실패해도 켜진 채라 남은 거래가 업무를 막는다.
            var open = await OpenTransactionsAsync(db);
            var failedRows = await RecordRowsAsync(db, id, success: 0);
            var blocked = await TryRegisterAsync(db, delivery: is159);
            _out.WriteLine($"[{gate}] 실패 직후 열린 거래 {open} · 적용 기록의 실패 줄 {failedRows} · 다른 연결의 {(is159 ? "명세서" : "수금")} 등록 {blocked ?? "들어감"}");
            Assert.True(open == 0 && failedRows == 1 && blocked is null,
                $"[{gate}] 실패 직후 열린 거래 {open}(0이어야 함) · 실패 줄 {failedRows}(1이어야 함) · 다른 연결의 등록 {blocked ?? "들어감"}(들어가야 함)");

            var seen = (await db.QueryAsync<string>("SELECT k FROM w13m_seen")).ToList();
            Assert.Equal($"{B}|{failKey}", seen[^1]);
            Assert.Equal(rowsBefore, seen.Count(k => k.StartsWith(A + "|", StringComparison.Ordinal)));

            await AssertValuesAsync(db, after158: is159, after159: false);
            Assert.Equal(1 + (is159 ? 11 : 0), await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM audit_trail"));
            Assert.Equal(LedgerExpected, await LedgerAsync(db));
            Assert.Equal(vouchers, await VoucherChecksumAsync(db));
            Assert.Equal(0, await db.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM schema_migrations WHERE migration_id IN @Ids AND success = 1", new { Ids = pending.Skip(at) }));
            _out.WriteLine($"[{gate}] 멈춘 자리 = {seen[^1]} · 앞서 고친 줄 {seen.Count - 1}");

            await db.ExecuteAsync("SET SESSION lock_wait_timeout = 20; DROP TRIGGER w13m_fail; DROP TABLE w13m_seen;");
            var retry = await _old.RunRealRunnerAsync();
            Assert.True(retry.Success, $"[{gate}] 다시 돌렸는데 실패: {retry.FailedMigrationId}: {retry.FailureMessage}");
            Assert.Equal(pending.Skip(at), retry.AppliedMigrationIds);
            Assert.Equal((0, 1), (await RecordRowsAsync(db, id, success: 0), await RecordRowsAsync(db, id, success: 1)));   // 실패 줄이 성공으로 바뀐다

            await AssertFinishedAsync(db, vouchers);
        }
        finally
        {
            MigrationGateDb.CleanRunnerSqlDir();
            await MySqlConnection.ClearPoolAsync(db);   // 다 잰 뒤다. 빨강일 때 남은 거래가 시험 DB 지우기를 막지 않게 한다.
        }
    }

    [Fact(DisplayName = "이관 증거 ②-2 158 도중에 연결이 끊겨도 적용기는 오류를 밖으로 던지지 않고 DB-158 실패로 알리며, 값은 그대로 · 열린 거래 0 · 다시 돌리면 끝까지 간다")]
    public async Task ConnectionKilledHalfway_ReportsFailure_ThenRecovers()
    {
        const string gate = "이관 증거 ②-2";
        if (!await _old.ReadyAsync(gate, OldDdlPath())) return;
        await using var db = await _old.OpenAsync();
        await SeedAsync(db);
        var vouchers = await VoucherChecksumAsync(db);

        MigrationGateDb.MaterializeRepoSql();
        try
        {
            var pending = await PendingAsync(db);
            var at = pending.IndexOf("DB-158");
            MigrationRunResult? failed = null;
            Exception? thrown;
            await using (var holder = await _old.OpenAsync())
            {
                // 회사 B 의 마감 줄을 잡아 158 을 마감 단계에서 기다리게 한다. 집계는 이미 고친 뒤다.
                await using var hold = await holder.BeginTransactionAsync();
                Assert.Equal(1, await holder.ExecuteAsync(
                    "UPDATE monthly_closing SET sales_amount = sales_amount + 1 WHERE tenant_id = @B AND `year_month` = '202606'", new { B }, hold));

                var running = Task.Run(() => _old.RunRealRunnerAsync());
                var waiting = await WaitingConnectionAsync(db, running);
                await db.ExecuteAsync("SET SESSION TRANSACTION ISOLATION LEVEL READ UNCOMMITTED");
                var half = await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM audit_trail");
                await db.ExecuteAsync("SET SESSION TRANSACTION ISOLATION LEVEL REPEATABLE READ");
                Assert.True(half >= 1 + 9, $"[{gate}] 158 이 집계를 고치기 전에 멈춰 있다(활동 기록 {half}줄) — 도중에 끊은 것이 아니다.");

                await db.ExecuteAsync($"KILL CONNECTION {waiting}");
                thrown = await Record.ExceptionAsync(async () => failed = await running.WaitAsync(TimeSpan.FromSeconds(60)));
                await hold.RollbackAsync();
            }

            Assert.True(thrown is null, $"[{gate}] 적용기가 오류를 밖으로 던졌다 — 몇 번이 실패했는지 알 수 없다: {thrown?.GetType().Name}: {thrown?.Message}");
            Assert.False(failed!.Success, $"[{gate}] 연결이 끊겼는데 적용기가 성공이라 했다.");
            Assert.Equal("DB-158", failed.FailedMigrationId);
            Assert.Equal(pending.Take(at), failed.AppliedMigrationIds);
            _out.WriteLine($"[{gate}] 적용기가 알린 까닭 = {failed.FailureMessage} · 적용 기록의 실패 줄 {await RecordRowsAsync(db, "DB-158", success: 0)}");

            Assert.Equal(0, await OpenTransactionsAsync(db));
            await AssertValuesAsync(db, after158: false, after159: false);
            Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM audit_trail"));
            Assert.Equal(LedgerExpected, await LedgerAsync(db));
            Assert.Equal(vouchers, await VoucherChecksumAsync(db));
            Assert.Equal(0, await RecordRowsAsync(db, "DB-158", success: 1));

            var retry = await _old.RunRealRunnerAsync();
            Assert.True(retry.Success, $"[{gate}] 다시 돌렸는데 실패: {retry.FailedMigrationId}: {retry.FailureMessage}");
            Assert.Equal(pending.Skip(at), retry.AppliedMigrationIds);
            await AssertFinishedAsync(db, vouchers);
        }
        finally
        {
            MigrationGateDb.CleanRunnerSqlDir();
            await MySqlConnection.ClearPoolAsync(db);
        }
    }

    [Fact(DisplayName = "이관 증거 ③ 앞 판에서 올린 구조 = 새 설치본 구조(칸 · 기본값 · 색인 · 제약 · 뷰 · 트리거 · 적용 기록), 새 설치본은 활동 기록 0줄")]
    public async Task UpgradedStructure_EqualsFreshInstall()
    {
        const string gate = "이관 증거 ③";
        if (!await _old.ReadyAsync(gate, OldDdlPath()) || !await _new.ReadyAsync(gate)) return;
        await using var old = await _old.OpenAsync();
        await using var fresh = await _new.OpenAsync();
        await SeedAsync(old);

        var freshShape = await StructureAsync(fresh);
        Assert.True(freshShape.Count >= 2000, $"[{gate}] 구조를 {freshShape.Count}줄밖에 못 읽었다 — 비교가 뜻이 없다.");
        Assert.NotEmpty((await StructureAsync(old)).Except(freshShape));   // 앞 판은 정말 다른 구조다

        MigrationGateDb.MaterializeRepoSql();
        try
        {
            var up = await _old.RunRealRunnerAsync();
            Assert.True(up.Success, $"[{gate}] {up.FailedMigrationId}: {up.FailureMessage}");
            var upgraded = await StructureAsync(old);

            var onlyUpgraded = upgraded.Except(freshShape).Order(StringComparer.Ordinal).ToList();
            var onlyFresh = freshShape.Except(upgraded).Order(StringComparer.Ordinal).ToList();
            _out.WriteLine($"[{gate}] 올린 DB {upgraded.Count}줄 · 새 설치본 {freshShape.Count}줄 · 다른 줄 {onlyUpgraded.Count + onlyFresh.Count}");
            Assert.True(onlyUpgraded.Count + onlyFresh.Count == 0,
                $"[{gate}] 두 구조가 다르다.\n올린 DB 에만:\n  {string.Join("\n  ", onlyUpgraded)}\n새 설치본에만:\n  {string.Join("\n  ", onlyFresh)}");

            const string keyColumns = @"
                SELECT CONCAT(MAX(NON_UNIQUE), ':', GROUP_CONCAT(COLUMN_NAME ORDER BY SEQ_IN_INDEX))
                  FROM information_schema.STATISTICS
                 WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'stock_ledger' AND INDEX_NAME = 'uq_stock_ledger_source'";
            const string six = "0:tenant_id,source_type,source_id,item_id,move_type,warehouse_id";
            Assert.Equal(six, await old.ExecuteScalarAsync<string>(keyColumns));
            Assert.Equal(six, await fresh.ExecuteScalarAsync<string>(keyColumns));

            // 새 설치본: 밀린 것이 없고, 적용 기록 없이 158 · 159 가 돌아도 아무것도 안 생긴다.
            var none = await _new.RunRealRunnerAsync();
            Assert.True(none.Success, $"[{gate}] 새 설치본: {none.FailureMessage}");
            Assert.Empty(none.AppliedMigrationIds);
            Assert.Equal(0, await EmptyRowsAsync(fresh));
            await fresh.ExecuteAsync("DELETE FROM schema_migrations WHERE migration_id IN ('DB-158', 'DB-159')");
            var both = await _new.RunRealRunnerAsync();
            Assert.True(both.Success, $"[{gate}] 새 설치본 158 · 159: {both.FailureMessage}");
            Assert.Equal(new[] { "DB-158", "DB-159" }, both.AppliedMigrationIds);
            Assert.Equal(0, await EmptyRowsAsync(fresh));
        }
        finally
        {
            MigrationGateDb.CleanRunnerSqlDir();
        }
    }

    [Fact(DisplayName = "이관 증거 ④ 넣어 둔 앞 판 DDL 이 커밋 89692a6e 의 파일과 글자 하나까지 같다(깃 blob 번호)")]
    public void OldDdlFixture_IsTheCommittedFile() => Assert.Equal(OldDdlBlob, GitBlobId(OldDdlPath(verify: false)));

    // ── 자료 ─────────────────────────────────────────────────────

    private static async Task SeedAsync(MySqlConnection db)
    {
        foreach (var (t, code) in new[] { (A, "W13MA"), (B, "W13MB") })
        {
            await db.ExecuteAsync(@"
                INSERT INTO tenants (tenant_id, tenant_code, company_name, biz_no, ceo_name, status, db_host, db_name, license_key_hash, reseller_tier, created_at, updated_at)
                VALUES (@t, @code, CONCAT('가상회사 ', @code), '000-00-00000', '가상', 'active', 'x', 'x', 'x', 0, NOW(6), NOW(6));
                INSERT INTO accounts (account_code, tenant_id, account_name, account_type)
                VALUES ('10800', @t, '외상매출금', 'asset'), ('40100', @t, '상품매출', 'revenue'), ('25500', @t, '부가세예수금', 'liability');",
                new { t, code });
        }
        foreach (var b in Balances)
        {
            var (t, p) = Split(b.Key);
            await db.ExecuteAsync(@"
                INSERT INTO partners (partner_id, tenant_id, partner_code, partner_name, partner_type, is_active, created_at, updated_at)
                VALUES (@p, @t, @p, CONCAT('가상업체 ', @p), 'both', 1, NOW(6), NOW(6))", new { t, p });
        }

        // 저장돼 있던 값(앞값)
        foreach (var m in Months.Where(m => m.Before is not null))
        {
            var (t, ym) = Split(m.Key);
            var v = m.Before!.Split('/');
            await db.ExecuteAsync(@"
                INSERT INTO monthly_summary (summary_id, tenant_id, `year_month`, total_sales, total_purchase, total_receipt, total_payment, last_updated_at)
                VALUES (UUID(), @t, @ym, @s, @p, @r, @y, @at)", new { t, ym, s = v[0], p = v[1], r = v[2], y = v[3], at = SeedTime });
        }
        foreach (var c in Closings)
        {
            var (t, ym) = Split(c.Key);
            var v = c.Before!.Split('/');
            await db.ExecuteAsync(@"
                INSERT INTO monthly_closing (closing_id, tenant_id, `year_month`, status, closed_at, reopened_at, sales_amount, purchase_amount, receipt_amount, payment_amount, updated_at)
                VALUES (UUID(), @t, @ym, @st, @at, IF(@st = 'reopened', @at, NULL), @s, @p, @r, @y, @at)",
                new { t, ym, st = v[0], s = v[1], p = v[2], r = v[3], y = v[4], at = SeedTime });
        }
        foreach (var b in Balances.Where(b => b.Before is not null))
        {
            var (t, p) = Split(b.Key);
            var v = b.Before!.Split('/');
            await db.ExecuteAsync(@"
                INSERT INTO partner_balance (balance_id, tenant_id, partner_id, total_sales, total_receipt, total_purchase, total_payment, last_updated_at)
                VALUES (UUID(), @t, @p, @s, @r, @u, @y, @at)", new { t, p, s = v[0], r = v[1], u = v[2], y = v[3], at = SeedTime });
        }

        // 수금 · 지급. 끝 칸: live = 살아 있음 · manual = 살아 있음(손 등록 표시) · dead = 지움 · mig = 이관
        await MoneyAsync(db, "collections", "collection_id", "collection_date",
        [
            (A, "a1", "2025-12-03", 400_000m, "live"), (A, "a2", "2025-12-04", 20_000m, "live"), (A, "a5", "2025-12-05", 9_000m, "live"),
            (A, "a9", "2025-12-31", 1_000m, "live"), (A, "a4", "2025-12-06", 500_000m, "dead"),
            (A, "a6", "2025-12-07", 1_000_000m, "mig"), (A, "a7", "2025-12-08", 2_000_000m, "mig"),
            (A, "a8", "2026-01-05", 300_000m, "live"), (A, "a8", "2026-01-31", 200_000m, "manual"),
            (A, "a8", "2026-04-10", 120_000m, "live"),
            (A, "a8", "2026-05-03", 250_000m, "live"), (A, "a8", "2026-05-04", 9_000_000m, "mig"), (A, "a8", "2026-05-05", 40_000m, "dead"),
            (A, "a8", "2026-06-15", 330_000m, "live"), (A, "a8", "2026-07-01", 510_000m, "live"), (A, "a8", "2026-08-20", 45_000m, "live"),
            (A, "a8", "2026-10-02", 77_000m, "dead"), (A, "a8", "2026-11-11", 5_000_000m, "mig"),
            (B, "b1", "2026-01-10", 200_000m, "live"), (B, "b1", "2026-06-01", 1_000m, "live"),
        ]);
        await MoneyAsync(db, "payments", "payment_id", "payment_date",
        [
            (A, "a1", "2025-12-10", 100_000m, "live"), (A, "a6", "2025-12-11", 300_000m, "mig"),
            (A, "a8", "2026-01-20", 150_000m, "live"), (A, "a8", "2026-03-01", 70_000m, "live"), (A, "a8", "2026-04-30", 80_000m, "manual"),
            (A, "a8", "2026-05-06", 60_000m, "live"), (A, "a8", "2026-05-07", 7_000_000m, "mig"), (A, "a8", "2026-05-08", 30_000m, "dead"),
            (A, "a8", "2026-06-30", 110_000m, "live"), (A, "a8", "2026-07-31", 90_000m, "live"),
            (B, "b1", "2026-06-02", 2_000m, "live"),
        ]);

        // 전표: 회사 · 업체 · 공급가 · 부가세 · 상태 · 지움 · 이관
        await VoucherAsync(db, "sales_deliveries", "delivery_id", "delivery_no", "delivery_date",
        [
            (A, "a1", 1_000_000m, 100_000m, "confirmed", 0, 0), (A, "a1", 500_000m, 50_000m, "invoiced", 0, 0),
            (A, "a1", 7_000_000m, 700_000m, "draft", 0, 0), (A, "a1", 8_000_000m, 800_000m, "canceled", 0, 0),
            (A, "a2", 200_000m, 20_000m, "confirmed", 0, 0), (A, "a3", 800_000m, 80_000m, "confirmed", 0, 0),
            (A, "a4", 1_000_000m, 100_000m, "canceled", 0, 0), (A, "a4", 600_000m, 60_000m, "confirmed", 1, 0),
            (A, "a5", 90_000m, 9_000m, "confirmed", 0, 0),
            (A, "a6", 3_000_000m, 300_000m, "confirmed", 0, 1), (A, "a7", 4_000_000m, 400_000m, "invoiced", 0, 1),
            (A, "a9", 5_000_000m, 500_000m, "confirmed", 0, 1), (A, "a9", 10_000m, 1_000m, "confirmed", 0, 0),
            (B, "b1", 1_000_000m, 100_000m, "confirmed", 0, 0), (B, "b2", 40_000m, 4_000m, "confirmed", 0, 0),
        ]);
        await VoucherAsync(db, "purchase_receipts", "receipt_id", "receipt_no", "receipt_date",
        [
            (A, "a1", 300_000m, 30_000m, "confirmed", 0, 0), (A, "a1", 900_000m, 90_000m, "draft", 0, 0),
            (A, "a2", 50_000m, 5_000m, "confirmed", 0, 0), (A, "a3", 600_000m, 60_000m, "confirmed", 0, 0),
            (A, "a4", 320_000m, 32_000m, "canceled", 0, 0), (A, "a6", 2_000_000m, 200_000m, "confirmed", 0, 1),
        ]);
        await VoucherAsync(db, "sales_returns", "return_id", "return_no", "return_date",
        [
            (A, "a3", 100_000m, 10_000m, "confirmed", 0, 0), (A, "a3", 13_000m, 1_300m, "draft", 0, 0), (A, "a3", 14_000m, 1_400m, "confirmed", 1, 0),
        ]);
        await VoucherAsync(db, "purchase_returns", "return_id", "return_no", "return_date",
        [
            (A, "a3", 200_000m, 20_000m, "confirmed", 0, 0), (A, "a3", 11_000m, 1_100m, "draft", 0, 0), (A, "a3", 12_000m, 1_200m, "confirmed", 1, 0),
        ]);

        // 원장과 옛 활동 기록
        await db.ExecuteAsync(@"
            INSERT INTO stock_ledger (tenant_id, item_id, warehouse_id, ledger_date, ym, move_type, source_type, source_id, qty_in, qty_out, created_at)
            VALUES (@A, 'i1', 'w1', '2026-06-01', '202606', 'in',  'purchase_receipt', 's1', 10, 0, NOW(6)),
                   (@A, 'i1', 'w1', '2026-06-02', '202606', 'out', 'sales_delivery',   's2', 0, 3, NOW(6)),
                   (@B, 'i2', 'w2', '2026-06-01', '202606', 'in',  'purchase_receipt', 's3', 5, 0, NOW(6));
            INSERT INTO journal_entries (entry_id, tenant_id, entry_no, entry_date, ym, description, source_type, source_id, is_confirmed)
            VALUES ('je-a', @A, 'JE-1', '2026-06-01', '202606', '가상 판매', 'sales', 'je-a', 1),
                   ('je-b', @B, 'JE-1', '2026-06-01', '202606', '가상 판매', 'sales', 'je-b', 1);
            INSERT INTO journal_lines (entry_id, tenant_id, account_code, debit_amount, credit_amount)
            VALUES ('je-a', @A, '10800', 1100000, 0), ('je-a', @A, '40100', 0, 1000000), ('je-a', @A, '25500', 0, 100000),
                   ('je-b', @B, '10800', 44000, 0),   ('je-b', @B, '40100', 0, 40000),   ('je-b', @B, '25500', 0, 4000);
            INSERT INTO audit_trail (log_id, tenant_id, action_type, entity_type, entity_id, reason, created_at)
            VALUES (UUID(), @A, 'state_change', 'monthly_closing', '202606', '옛 기록', @at);", new { A, B, at = SeedTime });
    }

    private static async Task MoneyAsync(MySqlConnection db, string table, string id, string date,
        (string T, string P, string Day, decimal Amount, string Kind)[] rows)
    {
        var n = 0;
        foreach (var r in rows)
        {
            n++;
            await db.ExecuteAsync(
                $"INSERT INTO {table} ({id}, tenant_id, partner_id, {date}, amount, is_active, source_type, source_id{(table == "payments" ? ", payment_type" : "")}) "
              + $"VALUES (@id, @T, @P, @Day, @Amount, @live, @src, @sid{(table == "payments" ? ", 'payment'" : "")})",
                new
                {
                    id = $"{table[..3]}-{n}", r.T, r.P, r.Day, r.Amount, live = r.Kind == "dead" ? 0 : 1,
                    src = r.Kind switch { "mig" => "migration", "manual" => "manual", _ => null }, sid = r.Kind == "mig" ? $"mig-{n}" : null,
                });
        }
    }

    private static async Task VoucherAsync(MySqlConnection db, string table, string id, string no, string date,
        (string T, string P, decimal Supply, decimal Vat, string Status, int Deleted, int Migrated)[] rows)
    {
        var hasSource = table is "sales_deliveries" or "purchase_receipts";
        var hasDeleted = table != "purchase_receipts";
        var n = 0;
        foreach (var r in rows)
        {
            n++;
            Assert.True(hasSource || r.Migrated == 0);
            Assert.True(hasDeleted || r.Deleted == 0);
            await db.ExecuteAsync(
                $"INSERT INTO {table} ({id}, tenant_id, {no}, partner_id, {date}, status, total_amount, vat_amount, created_at"
              + $"{(hasSource ? ", source_type" : "")}{(hasDeleted ? ", updated_at, is_deleted" : "")}) "
              + $"VALUES (@id, @T, @no, @P, '2026-06-01', @Status, @Supply, @Vat, NOW(6){(hasSource ? ", @src" : "")}{(hasDeleted ? ", NOW(6), @Deleted" : "")})",
                new { id = $"{table}-{n}", no = $"W13-{n}", r.T, r.P, r.Status, r.Supply, r.Vat, r.Deleted, src = r.Migrated == 1 ? "migration" : "direct" });
        }
    }

    // ── 재기 ─────────────────────────────────────────────────────

    private static Task<Dictionary<string, string>> MonthsAsync(MySqlConnection db) => MapAsync(db, @"
        SELECT CONCAT(tenant_id, '|', `year_month`),
               CONCAT_WS('/', ROUND(total_sales, 2), ROUND(total_purchase, 2), ROUND(total_receipt, 2), ROUND(total_payment, 2)) FROM monthly_summary");

    private static Task<Dictionary<string, string>> ClosingsAsync(MySqlConnection db) => MapAsync(db, @"
        SELECT CONCAT(tenant_id, '|', `year_month`),
               CONCAT_WS('/', status, sales_amount, purchase_amount, receipt_amount, payment_amount) FROM monthly_closing");

    private static Task<Dictionary<string, string>> BalancesAsync(MySqlConnection db) => MapAsync(db, @"
        SELECT CONCAT(tenant_id, '|', partner_id),
               CONCAT_WS('/', total_sales, total_receipt, total_purchase, total_payment, balance, payable) FROM partner_balance");

    private static async Task<Dictionary<string, string>> MapAsync(MySqlConnection db, string sql) =>
        (await db.QueryAsync<(string K, string V)>(sql)).ToDictionary(x => x.K, x => x.V.Replace(".00", ""));

    /// <summary>이 시험 DB 에 열려 있는 거래 수. 거래 목록은 서버 전체의 것이라 DB 이름과 잇고, 0.1초쯤 늦으므로 0이 될 때까지 몇 번 다시 읽는다.</summary>
    private static async Task<int> OpenTransactionsAsync(MySqlConnection db)
    {
        var open = 0;
        for (var i = 0; i < 15; i++)
        {
            await Task.Delay(200);
            open = await db.ExecuteScalarAsync<int>(@"
                SELECT COUNT(*) FROM information_schema.INNODB_TRX t
                  JOIN information_schema.PROCESSLIST p ON p.ID = t.trx_mysql_thread_id WHERE p.DB = DATABASE()");
            if (open == 0) break;
        }
        return open;
    }

    /// <summary>줄 잠금을 기다리고 있는 적용기의 연결 번호.</summary>
    private static async Task<long> WaitingConnectionAsync(MySqlConnection db, Task running)
    {
        for (var i = 0; i < 200 && !running.IsCompleted; i++)
        {
            await Task.Delay(200);
            var id = await db.ExecuteScalarAsync<long?>(@"
                SELECT p.ID FROM information_schema.INNODB_TRX t
                  JOIN information_schema.PROCESSLIST p ON p.ID = t.trx_mysql_thread_id WHERE p.DB = DATABASE() AND t.trx_state = 'LOCK WAIT'");
            if (id is not null) return id.Value;
        }
        throw new InvalidOperationException("적용기가 잡아 둔 마감 줄에서 기다리지 않았다 — 끊을 자리를 못 만들었다.");
    }

    /// <summary>
    /// 다른 사람이 그때 수금(또는 명세서)을 등록해 본다. 2초 안에 들어가면 null, 막히면 그 말. 넣은 것은 되돌린다.
    /// 연결 모음을 쓰지 않는다. 모음에서 꺼내면 적용기가 두고 간 연결이 초기화돼 남은 거래가 가려진다.
    /// </summary>
    private static async Task<string?> TryRegisterAsync(MySqlConnection db, bool delivery)
    {
        await using var other = db.CloneWith(new MySqlConnectionStringBuilder(db.ConnectionString) { Pooling = false }.ConnectionString);
        await other.OpenAsync();
        await other.ExecuteAsync("SET SESSION innodb_lock_wait_timeout = 2, lock_wait_timeout = 2");
        await using var tx = await other.BeginTransactionAsync();
        try
        {
            Assert.Equal(1, await other.ExecuteAsync(delivery
                ? @"INSERT INTO sales_deliveries (delivery_id, tenant_id, delivery_no, partner_id, delivery_date, status, total_amount, vat_amount, source_type, created_at, updated_at)
                    VALUES ('w13m-try', @A, 'W13-TRY', 'a2', '2026-06-01', 'confirmed', 1000, 100, 'direct', NOW(6), NOW(6))"
                : "INSERT INTO collections (collection_id, tenant_id, partner_id, collection_date, amount, is_active) VALUES ('w13m-try', @A, 'a2', '2026-06-01', 1000, 1)",
                new { A }, tx));
            return null;
        }
        catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.LockWaitTimeout)
        {
            return $"막힘({ex.Message})";
        }
        finally
        {
            await tx.RollbackAsync();
        }
    }

    private static Task<int> RecordRowsAsync(MySqlConnection db, string id, int success) =>
        db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM schema_migrations WHERE migration_id = @id AND success = @success", new { id, success });

    /// <summary>끝까지 간 뒤의 모습 — 158 · 159 의 뒤값 · 안 건드린 줄 · 활동 기록 · 원장.</summary>
    private static async Task AssertFinishedAsync(MySqlConnection db, string vouchers)
    {
        await AssertValuesAsync(db, after158: true, after159: true);
        await AssertUntouchedRowsAsync(db);
        Assert.Equal(18, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM audit_trail"));
        Assert.Equal(LedgerExpected, await LedgerAsync(db));
        Assert.Equal(vouchers, await VoucherChecksumAsync(db));
    }

    private static async Task AssertValuesAsync(MySqlConnection db, bool after158, bool after159)
    {
        AssertRows("월 집계", Months, after158, await MonthsAsync(db));
        AssertRows("마감", Closings, after158, await ClosingsAsync(db));
        AssertRows("업체 잔액", Balances, after159, await BalancesAsync(db));

        var trail = await db.QueryAsync<string>(@"
            SELECT REPLACE(CONCAT_WS('|', entity_type, tenant_id, entity_id,
                   IF(entity_type = 'partner_balance',
                      CONCAT_WS('/', JSON_VALUE(before_value, '$.total_sales'), JSON_VALUE(before_value, '$.total_receipt'), JSON_VALUE(before_value, '$.total_purchase'), JSON_VALUE(before_value, '$.total_payment')),
                      CONCAT_WS('/', COALESCE(JSON_VALUE(before_value, '$.total_receipt'), JSON_VALUE(before_value, '$.receipt_amount')), COALESCE(JSON_VALUE(before_value, '$.total_payment'), JSON_VALUE(before_value, '$.payment_amount')))),
                   IF(entity_type = 'partner_balance',
                      CONCAT_WS('/', JSON_VALUE(after_value, '$.total_sales'), JSON_VALUE(after_value, '$.total_receipt'), JSON_VALUE(after_value, '$.total_purchase'), JSON_VALUE(after_value, '$.total_payment')),
                      CONCAT_WS('/', COALESCE(JSON_VALUE(after_value, '$.total_receipt'), JSON_VALUE(after_value, '$.receipt_amount')), COALESCE(JSON_VALUE(after_value, '$.total_payment'), JSON_VALUE(after_value, '$.payment_amount'))))), '.00', '')
              FROM audit_trail WHERE action_type IN ('db158_receipt_backfill', 'db159_balance_recalc')");
        var expected = (after158 ? Trail158 : []).Concat(after159 ? Trail159 : []);
        Assert.Equal(expected.Order(StringComparer.Ordinal), trail.Order(StringComparer.Ordinal));
    }

    private static void AssertRows(string what, Row[] rows, bool after, Dictionary<string, string> actual)
    {
        var expected = rows.Select(r => (r.Key, Value: after ? r.After : r.Before)).Where(r => r.Value is not null).ToDictionary(r => r.Key, r => r.Value!);
        var wrong = expected.Keys.Union(actual.Keys).Order(StringComparer.Ordinal)
            .Where(k => expected.GetValueOrDefault(k) != actual.GetValueOrDefault(k))
            .Select(k => $"{k}: 기대 {expected.GetValueOrDefault(k) ?? "줄 없음"} · 실제 {actual.GetValueOrDefault(k) ?? "줄 없음"}").ToList();
        Assert.True(wrong.Count == 0, $"[{what} · {(after ? "뒤값" : "앞값")}] 손 셈과 다른 줄 {wrong.Count}:\n  {string.Join("\n  ", wrong)}");
    }

    /// <summary>맞던 줄은 값만이 아니라 고친 때도 그대로여야 한다. 바뀐 줄은 고친 때가 새로 적힌다.</summary>
    private static async Task AssertUntouchedRowsAsync(MySqlConnection db)
    {
        var touched = (await StampsAsync(db)).Where(s => !s.EndsWith(SeedTime, StringComparison.Ordinal)).Select(s => s[..s.LastIndexOf('=')]);
        var expected = Changed("집계", Months).Concat(Changed("마감", Closings)).Concat(Changed("잔액", Balances));
        Assert.Equal(expected.Order(StringComparer.Ordinal), touched.Order(StringComparer.Ordinal));

        static IEnumerable<string> Changed(string name, Row[] rows) => rows.Where(r => r.Before != r.After).Select(r => $"{name} {r.Key}");
    }

    private static async Task<List<string>> StampsAsync(MySqlConnection db) => (await db.QueryAsync<string>(@"
        SELECT CONCAT('집계 ', tenant_id, '|', `year_month`, '=', DATE_FORMAT(last_updated_at, '%Y-%m-%d %H:%i:%s')) COLLATE utf8mb4_unicode_ci AS s FROM monthly_summary
        UNION ALL SELECT CONCAT('마감 ', tenant_id, '|', `year_month`, '=', DATE_FORMAT(updated_at, '%Y-%m-%d %H:%i:%s')) COLLATE utf8mb4_unicode_ci FROM monthly_closing
        UNION ALL SELECT CONCAT('잔액 ', tenant_id, '|', partner_id, '=', DATE_FORMAT(last_updated_at, '%Y-%m-%d %H:%i:%s')) COLLATE utf8mb4_unicode_ci FROM partner_balance
        ORDER BY s")).ToList();

    private static async Task<string> LedgerAsync(MySqlConnection db) => (await db.ExecuteScalarAsync<string>(@"
        SELECT CONCAT('재고 ', (SELECT CONCAT(COUNT(*), '줄 ', ROUND(SUM(qty_in)), '/', ROUND(SUM(qty_out))) FROM stock_ledger),
                      ' · 전표 ', (SELECT COUNT(*) FROM journal_entries),
                      '건 · 분개 ', (SELECT CONCAT(COUNT(*), '줄 ', ROUND(SUM(debit_amount)), '/', ROUND(SUM(credit_amount))) FROM journal_lines))"))!;

    /// <summary>원장 셋 · 수금 · 지급 · 전표 넷의 내용 전체(표마다 검사 합).</summary>
    private static async Task<string> VoucherChecksumAsync(MySqlConnection db)
    {
        var sums = (await db.QueryAsync<(string Table, long? Sum)>(
            "CHECKSUM TABLE stock_ledger, journal_entries, journal_lines, collections, payments, sales_deliveries, sales_returns, purchase_receipts, purchase_returns EXTENDED")).ToList();
        Assert.Equal(9, sums.Count);
        Assert.All(sums, s => Assert.True(s.Sum is > 0, $"{s.Table} 검사 합을 못 읽었다"));
        return string.Join(" ", sums.Select(s => $"{s.Table.Split('.')[^1]}={s.Sum}"));
    }

    private static Task<int> EmptyRowsAsync(MySqlConnection db) => db.ExecuteScalarAsync<int>(@"
        SELECT (SELECT COUNT(*) FROM audit_trail) + (SELECT COUNT(*) FROM monthly_summary) + (SELECT COUNT(*) FROM monthly_closing) + (SELECT COUNT(*) FROM partner_balance)");

    private static async Task<List<string>> PendingAsync(MySqlConnection db)
    {
        var done = (await db.QueryAsync<string>("SELECT migration_id FROM schema_migrations WHERE success = 1")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return MigrationGateDb.AllMigrationIdsOnDisk().Where(id => !done.Contains(id)).ToList();
    }

    /// <summary>모든 표 · 뷰 · 트리거의 만드는 글을 줄 단위로, 칸 차례와 적용 기록 목록까지. 자동 번호의 다음 값만 뺀다.</summary>
    private static async Task<HashSet<string>> StructureAsync(MySqlConnection db)
    {
        var lines = new HashSet<string>(StringComparer.Ordinal);
        var schema = (await db.ExecuteScalarAsync<string>("SELECT DATABASE()"))!;
        foreach (var (name, type) in await db.QueryAsync<(string, string)>("SELECT TABLE_NAME, TABLE_TYPE FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE()"))
        {
            var view = type == "VIEW";
            var row = (IDictionary<string, object>)await db.QuerySingleAsync($"SHOW CREATE {(view ? "VIEW" : "TABLE")} `{name}`");
            var text = ((string)row[view ? "Create View" : "Create Table"]).Replace($"`{schema}`.", "", StringComparison.Ordinal);
            foreach (var line in text.Split('\n'))
                lines.Add($"{name} | {Regex.Replace(line, @" AUTO_INCREMENT=\d+", "").Trim().TrimEnd(',')}");
        }
        lines.UnionWith(await db.QueryAsync<string>("SELECT CONCAT('차례 ', TABLE_NAME, '.', COLUMN_NAME, ' = ', ORDINAL_POSITION) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE()"));
        lines.UnionWith(await db.QueryAsync<string>("SELECT CONCAT('트리거 ', TRIGGER_NAME, ' ', ACTION_TIMING, ' ', EVENT_MANIPULATION, ' ', EVENT_OBJECT_TABLE, ' ', ACTION_STATEMENT) FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA = DATABASE()"));
        lines.UnionWith(await db.QueryAsync<string>("SELECT CONCAT('적용 ', migration_id, ' ', success) FROM schema_migrations"));
        return lines;
    }

    /// <summary>앞값 | 뒤값 | 손 셈 표를 시험 출력에 남긴다.</summary>
    private async Task PrintAsync(MySqlConnection db)
    {
        foreach (var (what, rows, actual) in new[]
        {
            ("월 집계 (매출/매입/수금/지급)", Months, await MonthsAsync(db)),
            ("마감 (상태/매출/매입/수금/지급)", Closings, await ClosingsAsync(db)),
            ("업체 잔액 (판매/수금/매입/지급/받을 돈/줄 돈)", Balances, await BalancesAsync(db)),
        })
        {
            _out.WriteLine($"[이관 증거] {what} — 앞값 | 뒤값 | 손 셈");
            foreach (var r in rows)
                _out.WriteLine($"  {r.Key} | {r.Before ?? "줄 없음"} | {actual.GetValueOrDefault(r.Key) ?? "줄 없음"} | {r.After ?? "줄 없음"}");
        }
        _out.WriteLine($"[이관 증거] {await LedgerAsync(db)}");
    }

    private static (string Tenant, string Id) Split(string key) => (key[..key.IndexOf('|')], key[(key.IndexOf('|') + 1)..]);

    private static string OldDdlPath(bool verify = true)
    {
        var path = Path.Combine(ErpCsGateDb.RepoRoot(), "src", "HitPan.Tests", "Integrity", "Fixtures", "hitpan_db_clean_89692a6e.sql");
        Assert.True(File.Exists(path), $"앞 판 DDL 이 없다: {path}");
        if (verify) Assert.Equal(OldDdlBlob, GitBlobId(path));
        return path;
    }

    /// <summary>깃이 파일에 매기는 번호. 이 PC 는 받을 때 줄끝이 바뀌므로 CR 을 빼고 셈한다(커밋된 글에는 CR 이 없다).</summary>
    private static string GitBlobId(string path)
    {
        var body = File.ReadAllBytes(path).Where(b => b != (byte)'\r').ToArray();
        var head = System.Text.Encoding.ASCII.GetBytes($"blob {body.Length}\0");
        return Convert.ToHexString(SHA1.HashData([.. head, .. body])).ToLowerInvariant();
    }

    public void Dispose()
    {
        _old.Dispose();
        _new.Dispose();
    }

    private sealed record Row(string Key, string? Before, string? After);
}
