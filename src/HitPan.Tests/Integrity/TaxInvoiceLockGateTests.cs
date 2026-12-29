using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Domain.Common;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261229 계산서 보완 · 결함 49 확정 · 결함 60 — DB 없이 제품 함수를 돌려 「무엇을 어떤 차례로 묻고, 무엇을 거절하나」를 본다.
/// 실제 잠금과 겹침은 <see cref="SalesPurchaseVoucherGateDbTests"/>(CI)가 잰다.
/// </summary>
public class TaxInvoiceLockGateTests
{
    private const string Lock = "SELECT delivery_id FROM sales_deliveries";

    [Theory(DisplayName = "계산서 발행 — 거래의 첫 문장이 거래명세서 잠그기이고, 상태와 겹침은 그 뒤 같은 거래에서 봄. 걸리면 아무것도 안 적음")]
    [InlineData("cancelled", null, "open", "delivery_not_confirmed")]
    [InlineData("confirmed", "세-1", "open", "already_issued")]
    [InlineData("confirmed", null, "closed", "month_closed")]
    [InlineData("confirmed", null, "open", null)]
    public async Task Issue_LocksDeliveryFirst(string status, string? existing, string month, string? refused)
    {
        using var db = new ScriptedDb(sql =>
            sql.Contains(Lock) ? "D"
            : sql.Contains("delivery_no    AS DeliveryNo") ? new { DeliveryId = "D", TenantId = "T", DeliveryNo = "명-1", PartnerId = "P", DeliveryDate = DateTime.Today, Status = status, TotalAmount = 1000m, VatAmount = 100m, SourceType = "direct", LegacyTaxNo = (int?)null }
            : sql.Contains("SELECT invoice_no FROM tax_invoices") ? existing
            : sql.Contains("monthly_closing") ? month
            : sql.Contains("MAX(") ? 1L : null);
        var service = new TaxInvoiceService(db, new OneConnection(db));

        var ex = await Record.ExceptionAsync(() => service.IssueAsync(new("D", null), "T", "u", null));

        Assert.Equal(refused, (ex as TaxInvoiceException)?.ErrorCode);
        Assert.StartsWith(Lock, db.Statements[0].Sql);
        Assert.EndsWith("FOR UPDATE", db.Statements[0].Sql);
        Assert.All(db.Statements, x => Assert.True(x.InTx, $"거래 밖에서 돈 문장: {x.Sql}"));
        Assert.Equal(refused is null ? 2 : 0, db.Statements.Count(x => x.IsWrite));
        Assert.Equal(refused is null ? 1 : 0, db.Commits);
    }

    [Theory(DisplayName = "계산서 취소 — 국세청에 보냈으면 거절(일반과 마이너스의 글이 다름), 작성일의 달이 마감됐으면 거절, 아니면 됨")]
    [InlineData(null, true, "open", "already_sent")]
    [InlineData("sales_return", true, "open", "already_sent")]
    [InlineData(null, false, "closed", "month_closed")]
    [InlineData("sales_return", false, "closed", "month_closed")]
    [InlineData(null, false, "open", null)]
    [InlineData("sales_return", false, "open", null)]
    public async Task Cancel_RefusesSentAndClosed(string? sourceType, bool sent, string month, string? refused)
    {
        using var db = new ScriptedDb(sql =>
            sql.Contains(Lock) ? "D"
            : sql.Contains("AS Sent") ? new { Status = "issued", IssuedAt = new DateTime(2026, 12, 2), Sent = sent ? 1 : 0 }
            : sql.Contains("source_type AS SourceType") ? new { Status = "issued", SourceType = sourceType ?? "", DeliveryId = "D" }
            : sql.Contains("monthly_closing") ? month
            : sql.Contains("ti.invoice_no AS InvoiceNo") ? new { InvoiceNo = "세-1", PartnerId = "P", IssuedAt = new DateTime(2026, 12, 2), AmountTotal = 1000m, VatTotal = 100m }
            : sql.Contains("COUNT(*) FROM journal_entries") ? 0 : null);
        var service = new TaxInvoiceService(db, new OneConnection(db));

        var ex = await Record.ExceptionAsync(() => service.CancelAsync("I", new("시험"), "T", "u"));

        Assert.Equal(refused, (ex as TaxInvoiceException)?.ErrorCode);
        if (refused == "already_sent") Assert.Equal(sourceType is null, ex!.Message.Contains("마이너스 계산서를 내세요"));
        if (refused == "month_closed") Assert.Contains("2026년 12월은 마감된 기간", ex!.Message);
        Assert.Equal(refused is null ? 2 : 0, db.Statements.Count(x => x.IsWrite));
        var order = db.Statements.Where(x => x.InTx).Select(x => x.Sql).ToList();
        Assert.StartsWith(Lock, order[0]);
        Assert.Contains("FROM tax_invoices", order[1]);
        Assert.EndsWith("FOR UPDATE", order[1]);
    }

    [Theory(DisplayName = "결함 49 확정 — 면세 줄에 적힌 세금은 0으로 고치고 머리는 줄 합, 고칠 것이 없으면 아무것도 안 적음")]
    [InlineData("exempt", 0, 2)]
    [InlineData("taxable", null, 0)]
    public async Task ConfirmFix_WritesOnlyWhenChanged(string taxType, int? newVat, int writes)
    {
        using var db = new ScriptedDb(sql =>
            sql.Contains("tax_type") ? new { ItemId = "A", TaxType = taxType }
            : sql.Contains("sales_delivery_items") ? new { LineId = "L", ItemId = "A", SourceLineId = "", Supply = 20_000m, Vat = 2_000m } : null);
        using var tx = db.BeginTransaction();

        var vat = await DraftLineTax.FixAsync(db, tx, "T", DraftLineTax.Delivery, "D", default);

        Assert.Equal((decimal?)newVat, vat);
        Assert.Equal(writes, db.Statements.Count(x => x.IsWrite));
        Assert.All(db.Statements, x => Assert.True(x.InTx));
    }

    [Theory(DisplayName = "결함 60 마감된 달 — 매입명세서 지우기와 매입 → 반품 전환은 거절되고 아무것도 안 적음")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Purchase_ClosedMonth_Rejected(bool delete)
    {
        using var db = new ScriptedDb(sql =>
            sql.Contains("monthly_closing") ? "closed"
            : sql.Contains("receipt_date AS ReceiptDate") ? new { Status = "draft", ReceiptDate = new DateTime(2026, 11, 10) } : null);
        var service = new PurchaseService(new OneConnection(db), Mock.Of<ICurrentTenant>(), db, Mock.Of<IAuditService>());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => delete ? service.DeletePurchaseReceiptAsync("R", "T") : service.ConvertReceiptToReturnAsync("R", "T"));

        Assert.Contains("마감된 기간", ex.Message);
        Assert.DoesNotContain(db.Statements, x => x.IsWrite);
    }

    private sealed class OneConnection(DbConnection conn) : IUnitOfWork
    {
        public DbConnection GetDbConnection() => conn;
        public Task<int> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(0);
        public IRepository<T> Repository<T>() where T : BaseEntity => throw new NotSupportedException();
        public Task<ISharedTransaction> BeginTransactionAsync(CancellationToken ct = default) => Task.FromResult<ISharedTransaction>(new Shared(conn.BeginTransaction()));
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

    /// <summary>받은 문장마다 정해 둔 답(값 하나 · 한 줄 · null = 0행)을 주고, 돈 차례를 적어 두는 가짜 연결.</summary>
    private sealed class ScriptedDb(Func<string, object?> answer) : DbConnection
    {
        public int Commits { get; private set; }
        public List<(string Sql, bool InTx, bool IsWrite)> Statements { get; } = new();

        private DataTable Answer(string sql)
        {
            var t = new DataTable();
            var value = answer(sql);
            if (value is null) { t.Columns.Add("none"); return t; }
            var cells = value is string || value.GetType().IsPrimitive
                ? new[] { ("v", value.GetType(), value) }
                : value.GetType().GetProperties().Select(p => (p.Name, p.PropertyType, p.GetValue(value) ?? DBNull.Value)).ToArray();
            foreach (var (name, type, _) in cells) t.Columns.Add(name, Nullable.GetUnderlyingType(type) ?? type);
            t.Rows.Add(cells.Select(c => c.Item3).ToArray());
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

        private sealed class Tx(ScriptedDb db) : DbTransaction
        {
            public override IsolationLevel IsolationLevel => IsolationLevel.RepeatableRead;
            protected override DbConnection DbConnection => db;
            public override void Commit() => db.Commits++;
            public override void Rollback() { }
        }

        private sealed class Cmd(ScriptedDb db) : DbCommand
        {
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
            private void Note(bool write) => db.Statements.Add((CommandText.Trim(), DbTransaction is not null, write));
            public override int ExecuteNonQuery() { Note(true); return 1; }
            public override object? ExecuteScalar()
            {
                Note(false);
                var t = db.Answer(CommandText);
                return t.Rows.Count == 0 ? null : t.Rows[0][0];
            }
            protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
            {
                Note(false);
                return db.Answer(CommandText).CreateDataReader();
            }
        }
    }
}
