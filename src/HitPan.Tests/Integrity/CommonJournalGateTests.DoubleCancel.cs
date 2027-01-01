using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using Dapper;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Domain.Common;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261229 결함 46 — 같은 전표의 취소가 거의 동시에 두 번 올 때, 뒤의 것이 업체 잔액을 또 바꾸지 않고 통째로 되돌아가는가.
/// 분개 도구가 아니라 서비스의 취소 함수를 부른다.
/// </summary>
public sealed partial class CommonJournalGateTests
{
    // ── DB 있음: 진짜 차례 ──────────────────────────────────────────

    [Theory(DisplayName = "결함 46 반품 취소가 두 번 겹침 — 뒤의 것이 「확정」으로 읽은 뒤 앞의 것이 끝나면, 뒤의 것은 거절되고 잔액 · 월 집계는 한 번만 움직임")]
    [InlineData("sales_return", true)]
    [InlineData("purchase_return", true)]
    [InlineData("sales_return", false)]
    [InlineData("purchase_return", false)]
    public async Task ReturnCancel_SecondAfterStaleRead_MovesBalanceOnce(string kind, bool hasOriginal)
    {
        await using var db = await OpenAsync(nameof(ReturnCancel_SecondAfterStaleRead_MovesBalanceOnce));
        if (db is null) return;
        await using var firstDb = new MySqlConnection(_fx.DbConnString());
        await firstDb.OpenAsync();
        var t = await NewTenantAsync(db);
        var partner = await SeedPartnerAsync(db, t, balance: 9_000m);
        var id = Guid.NewGuid().ToString();
        // 원래 분개가 없으면 취소 분개도 안 적혀, 분개의 유일 조건도 막아 주지 못한다.
        if (hasOriginal)
            await SeedEntryAsync(db, t, kind, id, new Line("40100", 1_100m, 0m, partner, "x"), new Line("10800", 0m, 1_100m, partner, "x"));
        await db.ExecuteAsync($"""
            INSERT INTO {kind}s (return_id, tenant_id, return_no, partner_id, return_date, status, total_amount, vat_amount)
            VALUES (@Id, @T, 'R-1', @P, @Day, 'confirmed', 1000, 100)
            """, new { Id = id, T = t, P = partner, Day });
        // 판매반품은 줄이 모두 로스, 매입반품은 줄 없음 — 재고 원장의 유일 조건이 대신 막아 주지 못하는 꼴이다.
        if (kind == "sales_return")
            await db.ExecuteAsync("""
                INSERT INTO sales_return_items (return_item_id, return_id, tenant_id, item_id, qty, unit_price, supply_amount, vat_amount, is_loss)
                VALUES (UUID(), @Id, @T, @Item, 1, 1000, 1000, 100, 1)
                """, new { Id = id, T = t, Item = await InsertItemAsync(db, t, "product") });

        // 뒤 요청이 상태를 읽고 거래를 열기 바로 앞에서 앞 요청을 끝까지 돌린다.
        var firstDone = false;
        var second = CancelOf(kind, db, async () =>
        {
            await CancelOf(kind, firstDb)(id, t);
            firstDone = true;
        });
        await Assert.ThrowsAsync<InvalidOperationException>(() => second(id, t));

        Assert.True(firstDone, "앞의 취소가 끝나지 않았다");
        var column = kind == "sales_return" ? "total_sales" : "total_purchase";
        Assert.Equal(10_100m, await db.ExecuteScalarAsync<decimal>(   // 9,000 + 반품 1,000 + 부가세 100 (결함 56)
            $"SELECT {column} FROM partner_balance WHERE tenant_id = @T AND partner_id = @P", new { T = t, P = partner }));
        Assert.Equal(1_000m, await db.ExecuteScalarAsync<decimal>(
            $"SELECT {column} FROM monthly_summary WHERE tenant_id = @T AND `year_month` = '202611'", new { T = t }));
        Assert.Equal(hasOriginal ? 1 : 0, await EntryCountAsync(db, t, kind + "_cancel"));
        Assert.Equal("canceled", await db.ExecuteScalarAsync<string>($"SELECT status FROM {kind}s WHERE return_id = @Id", new { Id = id }));
    }

    [Fact(DisplayName = "결함 46 매출취소 분개가 이미 있는 명세서의 취소 — 거절되고 업체 잔액을 안 건드림")]
    public async Task DeliveryCancel_AlreadyReversed_RollsBack()
    {
        await using var db = await OpenAsync(nameof(DeliveryCancel_AlreadyReversed_RollsBack));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        var partner = await SeedPartnerAsync(db, t, balance: 1_000m);
        var id = Guid.NewGuid().ToString();
        await SeedEntryAsync(db, t, "sales", id, new Line("10800", 1_100m, 0m, partner, "x"), new Line("40100", 0m, 1_100m, partner, "x"));
        await db.ExecuteAsync("""
            INSERT INTO sales_deliveries (delivery_id, tenant_id, delivery_no, partner_id, delivery_date, source_type, status, total_amount, vat_amount, created_at, updated_at)
            VALUES (@Id, @T, 'D-1', @P, @Day, 'direct', 'confirmed', 1000, 100, NOW(6), NOW(6))
            """, new { Id = id, T = t, P = partner, Day });
        var cancel = CancelOf("sales_delivery", db);
        await cancel(id, t);
        Assert.Equal(1, await EntryCountAsync(db, t, "sales_delivery_cancel"));

        // 상태가 「확정」인데 취소 분개는 이미 있는 꼴이라 첫 문장의 상태 검사를 지나, 둘째 막음인 분개 검사까지 간다.
        // 잔액은 다시 셈하는 식이라, 되돌아갔는지 보이게 다른 값을 넣어 둔다.
        await db.ExecuteAsync("""
            UPDATE sales_deliveries SET status = 'confirmed' WHERE delivery_id = @Id;
            UPDATE partner_balance SET total_sales = 777 WHERE tenant_id = @T;
            """, new { Id = id, T = t });
        await Assert.ThrowsAsync<InvalidOperationException>(() => cancel(id, t));
        Assert.Equal(777m, await db.ExecuteScalarAsync<decimal>("SELECT total_sales FROM partner_balance WHERE tenant_id = @T", new { T = t }));
        Assert.Equal(1, await EntryCountAsync(db, t, "sales_delivery_cancel"));
    }

    [Fact(DisplayName = "결함 46 매출취소가 두 번 겹침 — 앞의 것이 상태를 바꾸고 아직 저장 전이면 뒤의 것은 기다렸다가 거절되고, 업체 잔액을 안 건드림")]
    public async Task DeliveryCancel_WhileFirstInFlight_WaitsThenRefused()
    {
        await using var db = await OpenAsync(nameof(DeliveryCancel_WhileFirstInFlight_WaitsThenRefused));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        var partner = await SeedPartnerAsync(db, t, balance: 777m);
        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO sales_deliveries (delivery_id, tenant_id, delivery_no, partner_id, delivery_date, source_type, status, total_amount, vat_amount, created_at, updated_at)
            VALUES (@Id, @T, 'D-1', @P, @Day, 'direct', 'confirmed', 1000, 100, NOW(6), NOW(6))
            """, new { Id = id, T = t, P = partner, Day });
        await using var firstDb = new MySqlConnection(_fx.DbConnString());
        await firstDb.OpenAsync();
        await using var first = await firstDb.BeginTransactionAsync();
        await firstDb.ExecuteAsync("UPDATE sales_deliveries SET status = 'cancelled' WHERE delivery_id = @Id", new { Id = id }, first);

        // 뒤 요청은 거래 밖에서 아직 「확정」을 읽는다.
        var second = CancelOf("sales_delivery", db)(id, t);
        var early = await Task.WhenAny(second, Task.Delay(1500)) == second;
        await first.CommitAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => second);

        Assert.False(early, "뒤의 취소가 앞의 것이 끝나기를 기다리지 않았다");
        Assert.Equal(777m, await db.ExecuteScalarAsync<decimal>("SELECT total_sales FROM partner_balance WHERE tenant_id = @T", new { T = t }));
        Assert.Equal(0, await EntryCountAsync(db, t, "sales_delivery_cancel"));
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM monthly_summary WHERE tenant_id = @T", new { T = t }));
    }

    // ── DB 없음: 가짜 연결 ──────────────────────────────────────────

    [Theory(DisplayName = "결함 46 취소 함수 셋(DB 없음) — 취소 분개가 이미 있으면 저장하지 않고 되돌리며, 이미 취소된 전표와 같은 글을 냄")]
    [InlineData("sales_delivery")]
    [InlineData("sales_return")]
    [InlineData("purchase_return")]
    public async Task ServiceCancel_AlreadyReversed_DoesNotCommit(string kind)
    {
        var db = new CancelDb(status: "confirmed", alreadyReversed: true);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CancelOf(kind, db)("DOC", "T"));

        Assert.Equal(0, db.Commits);
        Assert.Equal(1, db.Rollbacks);
        Assert.Contains(db.Writes, w => w.Sql.Contains("partner_balance", StringComparison.Ordinal));
        Assert.All(db.Writes, w => Assert.True(w.InTx, $"거래 밖에서 썼다: {w.Sql}"));

        var canceled = new CancelDb(status: "canceled", alreadyReversed: true);
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => CancelOf(kind, canceled)("DOC", "T"));
        Assert.Empty(canceled.Writes);
        Assert.Equal(refused.Message, ex.Message);
    }

    [Theory(DisplayName = "결함 46 취소 함수 셋(DB 없음) — 「확정」으로 읽은 뒤 다른 취소가 먼저 상태를 바꿨으면, 거래의 첫 문장에서 멈추고 아무것도 안 바꿈")]
    [InlineData("sales_delivery")]
    [InlineData("sales_return")]
    [InlineData("purchase_return")]
    public async Task ServiceCancel_StatusTakenByOther_StopsAtFirstStatement(string kind)
    {
        // 원래 분개도 없는 꼴 — 분개 쪽 막음은 하나도 걸리지 않는다.
        var db = new CancelDb(status: "confirmed", alreadyReversed: false, hasOriginal: false, takenByOther: true);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CancelOf(kind, db)("DOC", "T"));

        Assert.Equal(0, db.Commits);
        Assert.Equal(1, db.Rollbacks);
        Assert.DoesNotContain(db.Writes, w => w.Sql.Contains("partner_balance", StringComparison.Ordinal));
        // 거래 안에서는 상태 문장 하나만 돌았다(그 앞에 읽기가 있어도 안 된다).
        Assert.StartsWith($"UPDATE {HeaderTable(kind)} SET status=", Assert.Single(db.TxStatements), StringComparison.Ordinal);
        Assert.Single(db.Writes);

        var canceled = new CancelDb(status: "canceled", alreadyReversed: false);
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => CancelOf(kind, canceled)("DOC", "T"));
        Assert.Equal(refused.Message, ex.Message);
    }

    [Theory(DisplayName = "결함 46 취소 함수 셋(DB 없음) — 처음 취소는 그대로 저장됨")]
    [InlineData("sales_delivery")]
    [InlineData("sales_return")]
    [InlineData("purchase_return")]
    public async Task ServiceCancel_First_Commits(string kind)
    {
        var db = new CancelDb(status: "confirmed", alreadyReversed: false);
        await CancelOf(kind, db)("DOC", "T");
        Assert.Equal(1, db.Commits);
        Assert.Equal(0, db.Rollbacks);
        Assert.Equal(1, db.Writes.Count(w => w.Sql.Contains("INSERT INTO journal_entries", StringComparison.Ordinal)));
        Assert.Equal(1, db.Writes.Count(w => w.Sql.Contains($"UPDATE {HeaderTable(kind)} SET status=", StringComparison.Ordinal)));
    }

    // ── 받침대 ──────────────────────────────────────────────────────

    private static string HeaderTable(string kind) => kind == "sales_delivery" ? "sales_deliveries" : kind + "s";

    private static Func<string, string, Task> CancelOf(string kind, DbConnection db, Func<Task>? beforeBegin = null)
    {
        var uow = new OneConnectionUnitOfWork(db, beforeBegin);
        var sales = new SalesService(uow, Mock.Of<ICurrentTenant>(), db, null!, Mock.Of<IAuditService>(), null!);
        var purchase = new PurchaseService(uow, Mock.Of<ICurrentTenant>(), db, Mock.Of<IAuditService>());
        return kind switch
        {
            "sales_delivery" => (id, t) => sales.CancelConfirmedDeliveryAsync(id, t, null),
            "sales_return" => (id, t) => sales.CancelSalesReturnAsync(id, t, null),
            "purchase_return" => (id, t) => purchase.CancelPurchaseReturnAsync(id, t, null),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    private static async Task<string> SeedPartnerAsync(MySqlConnection db, string t, decimal balance)
    {
        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO partners (partner_id, tenant_id, partner_code, partner_name, partner_type, is_active, created_at, updated_at)
            VALUES (@P, @T, 'C46', '시험 거래처', 'both', 1, NOW(6), NOW(6));
            INSERT INTO warehouses (warehouse_id, tenant_id, wh_code, wh_name, wh_type, is_active, created_at, updated_at)
            VALUES (UUID(), @T, 'MAIN', '기본창고', 'main', 1, NOW(6), NOW(6));
            INSERT INTO partner_balance (balance_id, tenant_id, partner_id, total_sales, total_purchase)
            VALUES (UUID(), @T, @P, @B, @B);
            """, new { P = id, T = t, B = balance });
        return id;
    }

    private sealed class OneConnectionUnitOfWork(DbConnection conn, Func<Task>? beforeBegin) : IUnitOfWork
    {
        public DbConnection GetDbConnection() => conn;
        public Task<int> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(0);
        public IRepository<T> Repository<T>() where T : BaseEntity => throw new NotSupportedException();
        public async Task<ISharedTransaction> BeginTransactionAsync(CancellationToken ct = default)
        {
            if (beforeBegin is not null) await beforeBegin();
            return new Shared(await conn.BeginTransactionAsync(ct));
        }
        public void Dispose() { }

        private sealed class Shared(DbTransaction tx) : ISharedTransaction
        {
            public DbTransaction DbTransaction => tx;
            public Task CommitAsync(CancellationToken ct = default) => tx.CommitAsync(ct);
            public Task RollbackAsync(CancellationToken ct = default) => tx.RollbackAsync(ct);
            public ValueTask DisposeAsync() => tx.DisposeAsync();
            public void Dispose() => tx.Dispose();
        }
    }

    /// <summary>취소 함수 셋이 읽는 것만 답하고, 쓰기 · 저장 · 되돌림을 적어 두는 가짜 연결. 모르는 읽기는 0행.</summary>
    /// <remarks><c>takenByOther</c> = 다른 취소가 상태를 먼저 바꿔, 「확정」을 조건으로 건 상태 UPDATE 가 0줄이 되는 꼴.</remarks>
    private sealed class CancelDb(string status, bool alreadyReversed, bool hasOriginal = true, bool takenByOther = false) : DbConnection
    {
        public int Commits { get; private set; }
        public int Rollbacks { get; private set; }
        public List<(string Sql, bool InTx)> Writes { get; } = new();
        /// <summary>거래 안에서 돈 문장 전부(읽기 포함), 온 차례대로.</summary>
        public List<string> TxStatements { get; } = new();

        private int RowsOf(string sql)
            => takenByOther && sql.StartsWith("UPDATE ", StringComparison.Ordinal) && sql.Contains(" SET status=", StringComparison.Ordinal)
               && sql.EndsWith("AND status='confirmed'", StringComparison.Ordinal) ? 0 : 1;

        private DataTable Answer(string sql, DbParameterCollection ps)
        {
            bool Has(string s) => sql.Contains(s, StringComparison.Ordinal);
            // 20261229 결함 32 — 매출취소가 이 명세서에 붙은 반품이 있는지 먼저 본다. 여기서는 없는 것으로 답한다.
            if (Has("SELECT return_no FROM sales_returns") && Has("AND delivery_id=@Did AND is_deleted=0"))
                return new DataTable { Columns = { "none" } };
            if (Has("SELECT return_no") || Has("SELECT delivery_id, delivery_no"))
                return Table(("return_no", "R-1"), ("delivery_no", "D-1"), ("partner_id", "P"), ("return_date", Day), ("delivery_date", Day),
                    ("status", status), ("total_amount", 1_000m), ("vat_amount", 100m));
            if (Has("FROM sales_return_items"))
                return Table(("item_id", "I"), ("qty", 1m), ("unit_price", 1_000m), ("supply_amount", 1_000m), ("warehouse_id", "W"), ("is_loss", 1));
            if (Has("information_schema.COLUMNS")) return Table(("n", 1));
            if (Has("FROM warehouses")) return Table(("warehouse_id", "W"));
            if (Has("SELECT entry_id FROM journal_entries"))
            {
                var isCancel = ((string)ps["SourceType"].Value!).EndsWith("_cancel", StringComparison.Ordinal);
                return (isCancel ? !alreadyReversed : !hasOriginal) ? new DataTable { Columns = { "entry_id" } } : Table(("entry_id", isCancel ? "E-C" : "E-O"));
            }
            if (Has("FROM journal_lines"))
                return Table(("AccountCode", "10800"), ("Debit", 1_100m), ("Credit", 0m), ("PartnerId", "P"), ("Memo", "x"));
            if (Has("FROM collections"))
            {
                var none = Table(("CollectionId", ""), ("PartnerId", ""), ("Amount", 0m), ("Method", ""), ("Date", Day));
                none.Clear();
                return none;
            }
            return new DataTable { Columns = { "none" } };
        }

        private static DataTable Table(params (string Name, object Value)[] row)
        {
            var t = new DataTable();
            foreach (var (name, value) in row) t.Columns.Add(name, value.GetType());
            t.Rows.Add(row.Select(c => c.Value).ToArray());
            return t;
        }

        [AllowNull] public override string ConnectionString { get; set; } = "fake";
        public override string Database => "fake";
        public override string DataSource => "fake";
        public override string ServerVersion => "0";
        public override ConnectionState State => ConnectionState.Open;
        public override void ChangeDatabase(string databaseName) { }
        public override void Close() { }
        public override void Open() { }
        protected override DbTransaction BeginDbTransaction(IsolationLevel il) => new Tx(this);
        protected override DbCommand CreateDbCommand() => new Cmd(this);

        private sealed class Tx(CancelDb db) : DbTransaction
        {
            public override IsolationLevel IsolationLevel => IsolationLevel.RepeatableRead;
            protected override DbConnection DbConnection => db;
            public override void Commit() => db.Commits++;
            public override void Rollback() => db.Rollbacks++;
        }

        private sealed class Cmd(CancelDb db) : DbCommand
        {
            // 매개변수 모음은 연결 없이 만들 수 있는 진짜 것을 빌려 쓴다.
            private readonly MySqlCommand _parameters = new();
            [AllowNull] public override string CommandText { get; set; } = string.Empty;
            public override int CommandTimeout { get; set; }
            public override CommandType CommandType { get; set; } = CommandType.Text;
            public override bool DesignTimeVisible { get; set; }
            public override UpdateRowSource UpdatedRowSource { get; set; }
            protected override DbConnection? DbConnection { get; set; } = db;
            protected override DbParameterCollection DbParameterCollection => _parameters.Parameters;
            protected override DbTransaction? DbTransaction { get; set; }
            public override void Cancel() { }
            public override void Prepare() { }
            protected override DbParameter CreateDbParameter() => new MySqlParameter();
            public override int ExecuteNonQuery()
            {
                Note();
                db.Writes.Add((CommandText, DbTransaction is not null));
                return db.RowsOf(CommandText);
            }
            public override object? ExecuteScalar()
            {
                Note();
                var t = db.Answer(CommandText, DbParameterCollection);
                return t.Rows.Count == 0 ? null : t.Rows[0][0];
            }
            protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
            {
                Note();
                return db.Answer(CommandText, DbParameterCollection).CreateDataReader();
            }
            private void Note()
            {
                if (DbTransaction is not null) db.TxStatements.Add(CommandText);
            }
        }
    }
}
