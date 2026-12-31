using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261229 결함 61 — 수금 · 지급이 월 집계에 더해지고 빠지는지, 쌓인 달을 DB-158 이 채우는지. 출하 DDL 로 만든 격리 DB 에서 잰다.
/// </summary>
[Collection("DeviceAndKeyGate")]
public sealed class MonthlyReceiptPaymentGateTests : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private readonly LegacyBalanceMatchDbFixture _fx;
    public MonthlyReceiptPaymentGateTests(LegacyBalanceMatchDbFixture fx) => _fx = fx;

    private readonly string T = Guid.NewGuid().ToString();
    private readonly string P = Guid.NewGuid().ToString();
    private static readonly DateTime Day = new(2026, 11, 10);

    [Fact(DisplayName = "결함 61 수금 50,000 · 지급 30,000 → 그 달 집계에 더해지고, 지우면 0, 두 번 지워도 0")]
    public async Task CreateAndDelete_MovesSummary()
    {
        await using var db = await OpenAsync(nameof(CreateAndDelete_MovesSummary));
        if (db is null) return;
        await SeedAsync(db);
        var svc = new CollectionService(db, Mock.Of<IAuditService>());

        var collection = await svc.CreateCollectionAsync(Receipt(50_000m), T, "U");
        Assert.Equal((50_000m, 0m), await SummaryAsync(db));
        var payment = await svc.CreatePaymentAsync(Payment(30_000m), T, "U");
        Assert.Equal((50_000m, 30_000m), await SummaryAsync(db));

        for (var pass = 0; pass < 2; pass++)
        {
            await svc.DeleteCollectionAsync(collection, T);
            await svc.DeletePaymentAsync(payment, T);
            Assert.Equal((0m, 0m), await SummaryAsync(db));
        }
    }

    [Fact(DisplayName = "결함 61 분개가 실패하면(계정 없음) 월 집계도 그대로")]
    public async Task JournalFails_SummaryUnchanged()
    {
        await using var db = await OpenAsync(nameof(JournalFails_SummaryUnchanged));
        if (db is null) return;
        await SeedAsync(db);
        await db.ExecuteAsync("DELETE FROM accounts WHERE tenant_id=@T AND account_code='10800'", new { T });

        await Assert.ThrowsAsync<MySqlException>(() =>
            new CollectionService(db, Mock.Of<IAuditService>()).CreateCollectionAsync(Receipt(50_000m), T, "U"));

        Assert.Equal((0m, 0m), await SummaryAsync(db));
    }

    [Fact(DisplayName = "결함 61 DB-158 — 살아 있는 수금 · 지급만 채우고(이관 · 지운 것 뺌), 매출 · 매입은 그대로, 두 번 돌려도 값 · 기록 줄 수가 같음")]
    public async Task Migration158_FillsOnce()
    {
        await using var db = await OpenAsync(nameof(Migration158_FillsOnce));
        if (db is null) return;
        await SeedAsync(db);
        await InsertReceiptAsync(db, 40_000m, Day);
        await InsertReceiptAsync(db, 10_000m, Day.AddDays(5));
        await InsertReceiptAsync(db, 7_000m, Day, active: false);
        await InsertReceiptAsync(db, 9_000m, Day, source: "migration");
        await InsertPaymentAsync(db, 20_000m, Day, "purchase");
        await InsertPaymentAsync(db, 1_000m, Day, "legacy_balance");   // 이월 지급 — 등록할 때도 더한다
        await InsertPaymentAsync(db, 3_000m, Day, "purchase", source: "migration");
        await InsertReceiptAsync(db, 5_000m, new DateTime(2026, 9, 1));   // 달 줄이 없는 달
        await InsertSummaryAsync(db, "202611", 111m, 222m);
        await InsertSummaryAsync(db, "202610", 333m, 444m);               // 수금 · 지급이 없는 달 — 기록도 안 남는다

        for (var pass = 0; pass < 2; pass++)
        {
            await RunMigrationAsync(db);
            Assert.Equal(new[] { "202609:0:0:5000:0", "202610:333:444:0:0", "202611:111:222:50000:21000" }, (await db.QueryAsync<string>("""
                SELECT CONCAT_WS(':', `year_month`, ROUND(total_sales), ROUND(total_purchase), ROUND(total_receipt), ROUND(total_payment))
                  FROM monthly_summary WHERE tenant_id=@T ORDER BY `year_month`
                """, new { T })).ToArray());
            Assert.Equal(new[] { "monthly_summary:202609:0:5000", "monthly_summary:202611:0:50000" }, await TrailAsync(db, "total_receipt"));
        }

        // 채운 뒤에 지우면 0 까지 맞게 빠진다
        var svc = new CollectionService(db, Mock.Of<IAuditService>());
        foreach (var id in await db.QueryAsync<string>("SELECT payment_id FROM payments WHERE tenant_id=@T AND source_type IS NULL", new { T }))
            await svc.DeletePaymentAsync(id, T);
        Assert.Equal((50_000m, 0m), await SummaryAsync(db));
    }

    [Theory(DisplayName = "결함 61 DB-158 — 마감한 달은 수금 · 지급이 둘 다 0일 때만 채우고, 이미 있으면 그대로 둔다. 매출 · 매입 저장값은 안 바뀐다")]
    [InlineData("closed", 0, "11:22:50000:20000", 1)]
    [InlineData("closed", 100, "11:22:100:0", 0)]
    [InlineData("reopened", 0, "11:22:0:0", 0)]
    public async Task Migration158_ClosedMonth(string status, int savedReceipt, string expected, int trail)
    {
        await using var db = await OpenAsync(nameof(Migration158_ClosedMonth));
        if (db is null) return;
        await SeedAsync(db);
        await InsertReceiptAsync(db, 50_000m, Day);
        await InsertPaymentAsync(db, 20_000m, Day, "purchase");
        await db.ExecuteAsync("""
            INSERT INTO monthly_closing (closing_id, tenant_id, `year_month`, status, sales_amount, purchase_amount, receipt_amount, payment_amount)
            VALUES (UUID(), @T, '202611', @S, 11, 22, @R, 0)
            """, new { T, S = status, R = savedReceipt });

        for (var pass = 0; pass < 2; pass++)
        {
            await RunMigrationAsync(db);
            Assert.Equal(expected, await db.ExecuteScalarAsync<string>("""
                SELECT CONCAT_WS(':', ROUND(sales_amount), ROUND(purchase_amount), ROUND(receipt_amount), ROUND(payment_amount))
                  FROM monthly_closing WHERE tenant_id=@T
                """, new { T }));
            Assert.Equal(trail == 0 ? Array.Empty<string>() : new[] { "monthly_closing:202611:0:50000" }, await TrailAsync(db, "receipt_amount"));
        }
    }

    // ── 받침 ──────────────────────────────────────────────────────────────

    private async Task<MySqlConnection?> OpenAsync(string gate)
    {
        if (!_fx.Available) { DbGateEnvironment.SkipOrFail("MonthlyReceiptPaymentGate " + gate); return null; }
        var db = new MySqlConnection(_fx.DbConnString());
        await db.OpenAsync();
        return db;
    }

    private async Task SeedAsync(MySqlConnection db)
    {
        foreach (var code in AutoJournalHelper.AutoPostedAccountCodes)
            await db.ExecuteAsync("INSERT INTO accounts (account_code, tenant_id, account_name, account_type) VALUES (@C, @T, @C, 'asset')", new { C = code, T });
        await db.ExecuteAsync("""
            INSERT INTO partners (partner_id, tenant_id, partner_code, partner_name, partner_type, is_active, is_deleted, created_at, updated_at)
            VALUES (@P, @T, 'A', '시험 거래처', 'both', 1, 0, NOW(6), NOW(6))
            """, new { P, T });
    }

    private CreateCollectionRequest Receipt(decimal amount) =>
        new() { PartnerId = P, CollectionDate = Day, Amount = amount, CollectionMethod = "cash" };

    private CreatePaymentRequest Payment(decimal amount) =>
        new() { PartnerId = P, PaymentDate = Day, Amount = amount, PaymentMethod = "cash", PaymentType = "payment" };

    private Task InsertReceiptAsync(MySqlConnection db, decimal amount, DateTime day, bool active = true, string? source = null) => db.ExecuteAsync("""
        INSERT INTO collections (collection_id, tenant_id, partner_id, collection_date, amount, is_active, source_type, source_id)
        VALUES (@Id, @T, @P, @Day, @Amount, @Active, @Source, @Id)
        """, new { Id = Guid.NewGuid().ToString(), T, P, Day = day, Amount = amount, Active = active, Source = source });

    private Task InsertPaymentAsync(MySqlConnection db, decimal amount, DateTime day, string type, string? source = null) => db.ExecuteAsync("""
        INSERT INTO payments (payment_id, tenant_id, partner_id, payment_type, amount, payment_date, source_type, source_id)
        VALUES (@Id, @T, @P, @Type, @Amount, @Day, @Source, @Id)
        """, new { Id = Guid.NewGuid().ToString(), T, P, Type = type, Amount = amount, Day = day, Source = source });

    private Task InsertSummaryAsync(MySqlConnection db, string ym, decimal sales, decimal purchase) => db.ExecuteAsync(
        "INSERT INTO monthly_summary (summary_id, tenant_id, `year_month`, total_sales, total_purchase) VALUES (UUID(), @T, @Ym, @S, @B)",
        new { T, Ym = ym, S = sales, B = purchase });

    private async Task<(decimal, decimal)> SummaryAsync(MySqlConnection db) => await db.QueryFirstOrDefaultAsync<(decimal, decimal)>(
        "SELECT total_receipt, total_payment FROM monthly_summary WHERE tenant_id=@T AND `year_month`='202611'", new { T });

    /// <summary>DB-158 이 남긴 활동 기록 — 「표:달:앞 수금:뒤 수금」.</summary>
    private async Task<string[]> TrailAsync(MySqlConnection db, string key) => (await db.QueryAsync<string>($"""
        SELECT CONCAT_WS(':', entity_type, entity_id, ROUND(JSON_VALUE(before_value, '$.{key}')), ROUND(JSON_VALUE(after_value, '$.{key}')))
          FROM audit_trail
         WHERE tenant_id=@T AND action_type='db158_receipt_backfill' AND JSON_EXISTS(before_value, '$.{key}')
         ORDER BY entity_id
        """, new { T })).ToArray();

    private static async Task RunMigrationAsync(MySqlConnection db)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "src", "HitPan.sln"))) dir = dir.Parent;
        await db.ExecuteAsync(await File.ReadAllTextAsync(
            Path.Combine(dir.FullName, "src", "HitPan.API", "Migrations", "SQL", "DB-158_monthly_receipt_payment_backfill.sql")));
    }
}

/// <summary>결함 61 — DB 없이 재는 것: 네 자리가 같은 거래 안에서 알맞은 칸 · 달 · 부호로 부르는지.</summary>
public sealed class MonthlyReceiptPaymentTests
{
    private static readonly DateTime Day = new(2026, 11, 10);

    [Theory(DisplayName = "결함 61 수금 · 지급의 등록은 더하고 삭제는 뺀다")]
    [InlineData("collection", false, 500)]
    [InlineData("collection", true, -500)]
    [InlineData("payment", false, 500)]
    [InlineData("payment", true, -500)]
    public async Task EachPlace_AppliesOnce(string kind, bool delete, int expected)
    {
        var db = Money();
        var id = await RunAsync(db, kind, delete);

        var source = Assert.Single(db.WritesTo("INTO monthly_summary_sources"));
        Assert.Equal(("t", "202611", kind, delete ? "M:cancel" : id, kind == "collection" ? "total_receipt" : "total_payment", (decimal)expected),
            ((string)source["TenantId"]!, (string)source["Ym"]!, (string)source["SourceType"]!, (string)source["SourceId"]!, (string)source["FieldName"]!, (decimal)source["Amount"]!));
        Assert.Equal((decimal)expected, Assert.Single(db.WritesTo("INSERT INTO monthly_summary "))["Amount"]);
        Assert.Equal((1, 0), (db.Commits, db.Rollbacks));
    }

    [Theory(DisplayName = "결함 63 수금 · 지급 등록은 월 집계를 더한 뒤에 거래 안의 마감 검사를 한다")]
    [InlineData("collection")]
    [InlineData("payment")]
    public async Task Create_AddsSummaryBeforeClosedCheck(string kind)
    {
        // 마감은 이 집계 줄이 풀리기를 기다려 금액을 읽는다. 검사가 앞이면 검사를 지난 돈이 마감 금액에서 빠질 수 있다.
        ScriptedConnection? db = null;
        var addedWhenChecked = new List<int>();
        db = new ScriptedConnection((sql, _) =>
        {
            if (sql.Contains("FROM monthly_closing") && sql.Contains("LOCK IN SHARE MODE"))
                addedWhenChecked.Add(db!.WritesTo("INSERT INTO monthly_summary ").Count);
            return Partner(sql);
        });

        await RunAsync(db, kind, delete: false);

        Assert.Equal(1, Assert.Single(addedWhenChecked));
    }

    [Theory(DisplayName = "결함 61 이미 지운 수금 · 지급을 또 지우면 집계를 건드리지 않는다")]
    [InlineData("collection")]
    [InlineData("payment")]
    public async Task DeletedByOther_NoApply(string kind)
    {
        var db = Money(sql => sql.Contains("SET is_active = 0") ? 0 : 1);
        await RunAsync(db, kind, delete: true);

        Assert.Empty(db.WritesTo("monthly_summary"));
        Assert.Equal(0, db.Commits);
    }

    private static ScriptedConnection Money(Func<string, int>? rowsOf = null) => new((sql, _) =>
        sql.Contains("FROM collections") || sql.Contains("FROM payments")
            ? new("PartnerId,Amount,Method,Date,SourceType", new object?[] { "P", 500m, "cash", Day, null })
            : Partner(sql), rowsOf);

    /// <summary>등록할 때 보는 업체 확인에 「우리 회사 업체」로 답한다.</summary>
    private static ScriptedRows? Partner(string sql) => sql.Contains("FROM partners") ? new("Count", new object?[] { 1 }) : null;

    private static async Task<string> RunAsync(ScriptedConnection db, string kind, bool delete)
    {
        var svc = new CollectionService(db, Mock.Of<IAuditService>());
        if (kind == "collection")
        {
            if (!delete) return await svc.CreateCollectionAsync(new CreateCollectionRequest { PartnerId = "P", CollectionDate = Day, Amount = 500m, CollectionMethod = "cash" }, "t", "u");
            await svc.DeleteCollectionAsync("M", "t");
            return "M";
        }
        if (!delete) return await svc.CreatePaymentAsync(new CreatePaymentRequest { PartnerId = "P", PaymentDate = Day, Amount = 500m, PaymentMethod = "cash", PaymentType = "payment" }, "t", "u");
        await svc.DeletePaymentAsync("M", "t");
        return "M";
    }
}
