using System.Data;
using System.Reflection;
using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261229 D4 공통 — 되돌림(결함 46) · 집 계정(결함 47) · 경비 분개(결함 50) · 마감 뿌리 검사(결함 60)를 출하 DDL 로 만든 격리 DB 에서 잰다.
/// </summary>
[Collection("DeviceAndKeyGate")]
public sealed partial class CommonJournalGateTests : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private readonly LegacyBalanceMatchDbFixture _fx;
    private static readonly DateTime Day = new(2026, 11, 10);
    public CommonJournalGateTests(LegacyBalanceMatchDbFixture fx) => _fx = fx;

    public sealed record Line(string AccountCode, decimal Debit, decimal Credit, string? PartnerId, string? Memo);

    // ── 결함 46 되돌림 ──────────────────────────────────────────────

    [Theory(DisplayName = "결함 46 · 64 · 65 취소 함수 일곱 — 원래 줄의 계정 · 금액 · 거래처 · 적요를 그대로 뒤집고, 원래 줄은 안 바뀌고, 두 번째는 안 적음")]
    [InlineData("sales", "sales_delivery_cancel")]
    [InlineData("sales_return", "sales_return_cancel")]
    [InlineData("purchase_return", "purchase_return_cancel")]
    [InlineData("collection", "collection_cancel")]
    [InlineData("payment", "payment_cancel")]
    [InlineData("payroll", "payroll_cancel")]
    [InlineData("severance", "severance_cancel")]
    public async Task Cancel_MirrorsOriginalLines(string originalType, string cancelType)
    {
        await using var db = await OpenAsync(nameof(Cancel_MirrorsOriginalLines));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        var id = Guid.NewGuid().ToString();
        // 지금 코드가 고르지 않는 계정(14600 · 15000)과 줄마다 다른 거래처로 심는다 — 상수로 새로 적으면 여기서 어긋난다.
        await SeedEntryAsync(db, t, originalType, id,
            new Line("23200", 11_000m, 0m, "P-1", "첫 줄"), new Line("14600", 0m, 7_000m, "P-2", "둘째 줄"),
            new Line("15000", 0m, 3_000m, null, null), new Line("17600", 0m, 1_000m, "P-1", "넷째 줄"));

        Assert.Equal(ReverseResult.Written, await CancelAsync(db, t, cancelType, id));
        Assert.Equal(new[]
        {
            new Line("23200", 0m, 11_000m, "P-1", "첫 줄"), new Line("14600", 7_000m, 0m, "P-2", "둘째 줄"),
            new Line("15000", 3_000m, 0m, null, null), new Line("17600", 1_000m, 0m, "P-1", "넷째 줄"),
        }, await LinesAsync(db, t, cancelType, id));
        Assert.Equal(new[] { 11_000m, 0m, 0m, 0m }, (await LinesAsync(db, t, originalType, id)).Select(l => l.Debit));

        Assert.Equal(ReverseResult.AlreadyReversed, await CancelAsync(db, t, cancelType, id));
        Assert.Equal(1, await EntryCountAsync(db, t, cancelType));
    }

    [Fact(DisplayName = "결함 46 원래 분개가 없는 전표의 취소 — 없던 것을 되돌리지 않고 「원래 분개 없음」, 남의 회사 분개도 안 봄")]
    public async Task Cancel_WithoutOriginal_WritesNothing()
    {
        await using var db = await OpenAsync(nameof(Cancel_WithoutOriginal_WritesNothing));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        var other = await NewTenantAsync(db);
        var id = Guid.NewGuid().ToString();
        foreach (var type in new[] { "sales", "sales_return", "purchase_return", "collection", "payment", "payroll", "severance" })
            await SeedEntryAsync(db, other, type, id, new Line("10100", 100m, 0m, null, "x"), new Line("10800", 0m, 100m, null, "x"));

        foreach (var cancelType in CancelTypes)
        {
            Assert.Equal(ReverseResult.NoOriginal, await CancelAsync(db, t, cancelType, id));
            Assert.Equal(0, await EntryCountAsync(db, t, cancelType));
        }
    }

    [Fact(DisplayName = "결함 46 옛 이름표(sales_delivery_cancel)로 적힌 판매반품의 취소 — 그 줄의 반대")]
    public async Task SalesReturnCancel_FindsOldLabel_AndPrefersNewLabel()
    {
        await using var db = await OpenAsync(nameof(SalesReturnCancel_FindsOldLabel_AndPrefersNewLabel));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        var old = Guid.NewGuid().ToString();
        await SeedEntryAsync(db, t, "sales_delivery_cancel", old,
            new Line("40100", 500m, 0m, "P", "a"), new Line("10800", 0m, 500m, "P", "b"));
        Assert.Equal(ReverseResult.Written, await CancelAsync(db, t, "sales_return_cancel", old));
        Assert.Equal(new[] { new Line("40100", 0m, 500m, "P", "a"), new Line("10800", 500m, 0m, "P", "b") },
            await LinesAsync(db, t, "sales_return_cancel", old));

        // 둘 다 있으면 앞에 적은 이름표 하나만 뒤집는다.
        var both = Guid.NewGuid().ToString();
        await SeedEntryAsync(db, t, "sales_delivery_cancel", both, new Line("40100", 1m, 0m, null, "x"), new Line("10800", 0m, 1m, null, "x"));
        await SeedEntryAsync(db, t, "sales_return", both, new Line("40100", 700m, 0m, null, "x"), new Line("10800", 0m, 700m, null, "x"));
        Assert.Equal(ReverseResult.Written, await CancelAsync(db, t, "sales_return_cancel", both));
        Assert.Equal(new[] { 700m, 0m }, (await LinesAsync(db, t, "sales_return_cancel", both)).Select(l => l.Credit));
    }

    [Fact(DisplayName = "결함 46 지금 적는 분개와 그 취소를 합치면 계정마다 · 거래처마다 0 — 판매 · 판매반품 · 매입반품 · 수금 · 지급")]
    public async Task RecordThenCancel_NetsToZero()
    {
        await using var db = await OpenAsync(nameof(RecordThenCancel_NetsToZero));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        string New() => Guid.NewGuid().ToString();
        var (sale, saleReturn, purchaseReturn, collection, payment) = (New(), New(), New(), New(), New());
        await InTxAsync(db, async tx =>
        {
            await AutoJournalHelper.RecordSalesConfirmAsync(db, tx, t, sale, "D", Day, "P", 1_000m, 100m, null, default);
            await AutoJournalHelper.RecordSalesReturnAsync(db, tx, t, saleReturn, "R", Day, "P", 200m, 20m, null, default);
            await AutoJournalHelper.RecordPurchaseReturnAsync(db, tx, t, purchaseReturn, "B", Day, "P", 300m, 0m, null, default);
            await AutoJournalHelper.RecordCollectionAsync(db, tx, t, collection, Day, "P", 400m, "cash", null, default);
            await AutoJournalHelper.RecordPaymentAsync(db, tx, t, payment, Day, "P", 500m, "bank_transfer", null, default);
        });
        foreach (var (type, id) in new[]
                 {
                     ("sales_delivery_cancel", sale), ("sales_return_cancel", saleReturn), ("purchase_return_cancel", purchaseReturn),
                     ("collection_cancel", collection), ("payment_cancel", payment),
                 })
        {
            Assert.Equal(ReverseResult.Written, await CancelAsync(db, t, type, id));
        }

        Assert.Equal(0, await db.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM (
              SELECT 1 FROM journal_lines WHERE tenant_id = @T
               GROUP BY account_code, COALESCE(partner_id, '') HAVING SUM(debit_amount) <> SUM(credit_amount)) x
            """, new { T = t }));
        Assert.Equal(10, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM journal_entries WHERE tenant_id = @T", new { T = t }));
    }

    // ── 결함 47 집 계정 ─────────────────────────────────────────────

    [Fact(DisplayName = "결함 47 집 계정 — BOM 이 있는 상품은 제품, BOM 을 꺼도 제품, 남의 회사 BOM · 품목은 안 봄")]
    public async Task HomeAccounts_FromDb()
    {
        await using var db = await OpenAsync(nameof(HomeAccounts_FromDb));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        var other = await NewTenantAsync(db);
        var material = await InsertItemAsync(db, t, "material");
        var product = await InsertItemAsync(db, t, "product");
        var bomProduct = await InsertItemAsync(db, t, "product");
        var bomOff = await InsertItemAsync(db, t, "product");
        var finished = await InsertItemAsync(db, t, "finished");
        var others = await InsertItemAsync(db, other, "material");
        await InsertBomAsync(db, t, bomProduct, active: true);
        await InsertBomAsync(db, t, bomOff, active: false);
        await InsertBomAsync(db, other, product, active: true);

        await InTxAsync(db, async tx =>
        {
            var map = await AutoJournalHelper.ResolveStockAccountsAsync(db, tx, t,
                new[] { material, product, bomProduct, bomOff, finished, others, "no-such", "", material }, default);
            Assert.Equal(7, map.Count);
            Assert.Equal("14600", map[material]);
            Assert.Equal("50100", map[product]);
            Assert.Equal("15000", map[bomProduct]);
            Assert.Equal("15000", map[bomOff]);
            Assert.Equal("15000", map[finished]);
            Assert.Equal("50100", map[others]);
            Assert.Equal("50100", map["no-such"]);
            Assert.Empty(await AutoJournalHelper.ResolveStockAccountsAsync(db, tx, t, Array.Empty<string>(), default));
        });
    }

    // ── 결함 50 경비 ────────────────────────────────────────────────

    [Theory(DisplayName = "결함 50 회계 경비 분개 — 부가세는 대급금, 접대비는 합쳐서, 법인카드 · 개인카드는 미지급금")]
    [InlineData("식대", 50_000, 5_000, "card", "81100:50000:0|17600:5000:0|25300:0:55000")]
    [InlineData("접대비", 30_000, 3_000, "card", "81300:33000:0|25300:0:33000")]
    [InlineData("식대", 20_000, 2_000, "bank_transfer", "81100:20000:0|17600:2000:0|10300:0:22000")]   // 체크카드로 쓴 경비(20261231)
    [InlineData("통신비", 40_000, 4_000, "personal", "81400:40000:0|17600:4000:0|25300:0:44000")]
    [InlineData("교통비", 11_000, 0, "cash", "81200:11000:0|10100:0:11000")]
    [InlineData("소모품비", 10_000, 1_000, "bank_transfer", "82500:10000:0|17600:1000:0|10300:0:11000")]
    public async Task PostExpense_Finance(string category, int amount, int vat, string method, string expected)
    {
        await using var db = await OpenAsync(nameof(PostExpense_Finance));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        var id = await InsertExpenseAsync(db, t, category, amount, vat, method);

        await InTxAsync(db, async tx => Assert.True(
            await ExpenseJournalPoster.PostExpenseAsync(db, tx, t, ExpenseSource.Finance, id, "ACTOR", default)));
        Assert.Equal(expected, Show(await LinesAsync(db, t, "expense", id)));
        Assert.Equal("ACTOR", await db.ExecuteScalarAsync<string>(
            "SELECT confirmed_by FROM journal_entries WHERE tenant_id = @T AND source_id = @Id", new { T = t, Id = id }));

        // Post_Twice_OneEntry
        await InTxAsync(db, async tx => Assert.False(
            await ExpenseJournalPoster.PostExpenseAsync(db, tx, t, ExpenseSource.Finance, id, "ACTOR", default)));
        Assert.Equal(1, await EntryCountAsync(db, t, "expense"));
    }

    [Fact(DisplayName = "결함 50 직원 신청 경비 — 전액 비용 · 미지급금, 부가세 줄 없음, 신청일로 적음")]
    public async Task EmployeeRequest_PostsPayable_NoVat()
    {
        await using var db = await OpenAsync(nameof(EmployeeRequest_PostsPayable_NoVat));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO hr_expense_requests (request_id, tenant_id, employee_id, request_date, category, description, amount, status)
            VALUES (@Id, @T, 'E1', @Day, '식대', '점심', 30000, 'approved')
            """, new { Id = id, T = t, Day });

        await InTxAsync(db, async tx =>
        {
            Assert.True(await ExpenseJournalPoster.PostExpenseAsync(db, tx, t, ExpenseSource.EmployeeRequest, id, null, default));
            Assert.False(await ExpenseJournalPoster.PostExpenseAsync(db, tx, t, ExpenseSource.EmployeeRequest, id, null, default));
        });
        Assert.Equal("81100:30000:0|25300:0:30000", Show(await LinesAsync(db, t, "expense", id)));
        Assert.Equal(Day, await db.ExecuteScalarAsync<DateTime>(
            "SELECT entry_date FROM journal_entries WHERE tenant_id = @T AND source_id = @Id", new { T = t, Id = id }));

        // 없는 번호 · 다른 회사 번호는 말없이 지나가지 않는다.
        var other = await NewTenantAsync(db);
        await InTxAsync(db, async tx => await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ExpenseJournalPoster.PostExpenseAsync(db, tx, other, ExpenseSource.EmployeeRequest, id, null, default)));
    }

    [Fact(DisplayName = "결함 50 차변과 대변이 다른 분개는 멈춤")]
    public async Task EntryBalance_ThrowsWhenDifferent()
    {
        await using var db = await OpenAsync(nameof(EntryBalance_ThrowsWhenDifferent));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        var good = await SeedEntryAsync(db, t, "manual", "g", new Line("10100", 10m, 0m, null, ""), new Line("10800", 0m, 10m, null, ""));
        var bad = await SeedEntryAsync(db, t, "manual", "b", new Line("10100", 10m, 0m, null, ""), new Line("10800", 0m, 9m, null, ""));
        await InTxAsync(db, async tx =>
        {
            await AutoJournalHelper.EnsureEntryBalanceAsync(db, tx, t, good, default);
            await Assert.ThrowsAsync<InvalidOperationException>(() => AutoJournalHelper.EnsureEntryBalanceAsync(db, tx, t, bad, default));
        });
    }

    // ── 결함 60 마감 뿌리 검사 ──────────────────────────────────────

    /// <summary>분개 도구의 Record* 전부를 이름으로 찾아 부른다 — 새 분개 함수가 뿌리를 안 거치면 저절로 빨강이 된다.</summary>
    [Fact(DisplayName = "결함 60 마감한 달에는 분개 도구의 어느 함수도 못 적고, 다시 열면 모두 적힘")]
    public async Task ClosedMonth_NoRecordFunctionWrites()
    {
        await using var db = await OpenAsync(nameof(ClosedMonth_NoRecordFunctionWrites));
        if (db is null) return;
        var methods = typeof(AutoJournalHelper).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(m => m.Name.StartsWith("Record", StringComparison.Ordinal)).ToArray();
        Assert.True(methods.Length >= 17, $"분개 함수를 {methods.Length}개만 찾았다");

        foreach (var method in methods)
        {
            var t = await NewTenantAsync(db);
            var id = Guid.NewGuid().ToString();
            if (method.Name.EndsWith("CancelAsync", StringComparison.Ordinal))
                foreach (var type in new[] { "sales", "sales_return", "purchase_return", "collection", "payment", "payroll", "severance" })
                    await SeedEntryAsync(db, t, type, id, new Line("10100", 100m, 0m, null, "x"), new Line("10800", 0m, 100m, null, "x"));
            var before = await EntryCountAsync(db, t);

            await SetClosingAsync(db, t, "closed");
            await using (var tx = await db.BeginTransactionAsync())
            {
                var ex = await Record.ExceptionAsync(() => Invoke(method, db, tx, t, id));
                Assert.True(ex is InvalidOperationException && ex.Message.StartsWith("2026년 11월은 마감된 기간입니다", StringComparison.Ordinal),
                    $"{method.Name} 이 마감한 달을 안 막았다: {ex?.Message ?? "그대로 적힘"}");
                Assert.Equal(before, await EntryCountAsync(db, t, tx: tx));
                await tx.RollbackAsync();
            }

            await SetClosingAsync(db, t, "open");
            await InTxAsync(db, tx => Invoke(method, db, tx, t, id));
            Assert.True(await EntryCountAsync(db, t) == before + 1, $"{method.Name} 이 다시 연 달에 안 적었다");
        }
    }

    [Fact(DisplayName = "결함 60 마감한 달의 경비 승인 · 급여 지급 — 거절되고 상태도 그대로, 반려는 됨")]
    public async Task ClosedMonth_StatusStaysWhenJournalIsRefused()
    {
        await using var db = await OpenAsync(nameof(ClosedMonth_StatusStaysWhenJournalIsRefused));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        var expense = await InsertExpenseAsync(db, t, "식대", 10_000, 0, "cash");
        var rejected = await InsertExpenseAsync(db, t, "식대", 10_000, 0, "cash");
        var slip = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO payroll_slips (slip_id, tenant_id, employee_id, pay_year, pay_month, total_payment, total_deduct, net_payment, status)
            VALUES (@Id, @T, 'E1', 2026, 10, 1000, 100, 900, 'confirmed')
            """, new { Id = slip, T = t });
        var finance = new FinanceService(db, Mock.Of<IAuditService>(), null!);
        var payroll = new PayrollService(db, null);
        Task<string?> ExpenseStatus(string id) => db.ExecuteScalarAsync<string?>(
            "SELECT approval_status FROM expenses WHERE expense_id = @Id", new { Id = id });
        Task<string?> SlipStatus() => db.ExecuteScalarAsync<string?>(
            "SELECT status FROM payroll_slips WHERE slip_id = @Id", new { Id = slip });

        await SetClosingAsync(db, t, "closed");
        await Assert.ThrowsAsync<InvalidOperationException>(() => finance.ApproveExpenseAsync(expense, t, "approved"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => payroll.MarkPaidAsync(t, "U1", slip, Day));
        Assert.Equal("pending", await ExpenseStatus(expense));
        Assert.Equal("confirmed", await SlipStatus());
        Assert.Equal(0, await EntryCountAsync(db, t));
        await finance.ApproveExpenseAsync(rejected, t, "rejected", reason: "잘못 올림");
        Assert.Equal("rejected", await ExpenseStatus(rejected));

        await SetClosingAsync(db, t, "open");
        await finance.ApproveExpenseAsync(expense, t, "approved");
        await payroll.MarkPaidAsync(t, "U1", slip, Day);
        Assert.Equal("approved", await ExpenseStatus(expense));
        Assert.Equal("paid", await SlipStatus());
        Assert.Equal(2, await EntryCountAsync(db, t));
    }

    [Fact(DisplayName = "결함 60 마감 처리가 끝나기 전이면 분개가 기다렸다가 거절됨")]
    public async Task ClosingInFlight_JournalWaitsThenRefused()
    {
        await using var db = await OpenAsync(nameof(ClosingInFlight_JournalWaitsThenRefused));
        if (db is null) return;
        var t = await NewTenantAsync(db);
        await using var closer = new MySqlConnection(_fx.DbConnString());
        await closer.OpenAsync();
        await using var closing = await closer.BeginTransactionAsync();
        await SetClosingAsync(closer, t, "closed", closing);

        await using var tx = await db.BeginTransactionAsync();
        var record = AutoJournalHelper.RecordCollectionAsync(db, tx, t, "C1", Day, "P", 100m, "cash", null, default);
        var early = await Task.WhenAny(record, Task.Delay(1500)) == record;
        await closing.CommitAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => record);
        await tx.RollbackAsync();
        Assert.False(early, "분개가 마감이 끝나기를 기다리지 않았다");
        Assert.Equal(0, await EntryCountAsync(db, t));
    }

    // ── 받침대 ──────────────────────────────────────────────────────

    private static readonly string[] CancelTypes =
        { "sales_delivery_cancel", "sales_return_cancel", "purchase_return_cancel", "collection_cancel", "payment_cancel", "payroll_cancel", "severance_cancel" };

    private async Task<MySqlConnection?> OpenAsync(string gate)
    {
        if (!_fx.Available) { DbGateEnvironment.SkipOrFail(gate); return null; }
        var db = new MySqlConnection(_fx.DbConnString());
        await db.OpenAsync();
        return db;
    }

    private static async Task<string> NewTenantAsync(MySqlConnection db)
    {
        var t = Guid.NewGuid().ToString();
        foreach (var code in AutoJournalHelper.AutoPostedAccountCodes)
            await db.ExecuteAsync(
                "INSERT INTO accounts (account_code, tenant_id, account_name, account_type) VALUES (@C, @T, @C, 'asset')", new { C = code, T = t });
        return t;
    }

    internal static async Task<string> InsertItemAsync(MySqlConnection db, string t, string itemType, string taxType = "taxable")
    {
        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO items (item_id, tenant_id, item_code, item_name, item_type, unit, tax_type, is_active, created_at, updated_at)
            VALUES (@Id, @T, @Code, '시험 품목', @Type, 'EA', @Tax, 1, NOW(6), NOW(6))
            """, new { Id = id, T = t, Code = id[..8], Type = itemType, Tax = taxType });
        return id;
    }

    private static Task InsertBomAsync(MySqlConnection db, string t, string productId, bool active)
        => db.ExecuteAsync("INSERT INTO bom_headers (bom_id, tenant_id, product_item_id, bom_name, is_active) VALUES (UUID(), @T, @P, 'B', @A)",
            new { T = t, P = productId, A = active });

    private static async Task<string> InsertExpenseAsync(MySqlConnection db, string t, string category, int amount, int vat, string method)
    {
        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO expenses (expense_id, tenant_id, expense_date, employee_id, category, description, amount, vat_amount, payment_method)
            VALUES (@Id, @T, @Day, 'E1', @Category, '시험', @Amount, @Vat, @Method)
            """, new { Id = id, T = t, Day, Category = category, Amount = amount, Vat = vat, Method = method });
        return id;
    }

    private static Task SetClosingAsync(MySqlConnection db, string t, string status, MySqlTransaction? tx = null)
        => db.ExecuteAsync("""
            INSERT INTO monthly_closing (closing_id, tenant_id, `year_month`, status) VALUES (UUID(), @T, '202611', @S)
            ON DUPLICATE KEY UPDATE status = @S
            """, new { T = t, S = status }, tx);

    private static async Task<string> SeedEntryAsync(MySqlConnection db, string t, string type, string sourceId, params Line[] lines)
    {
        var entryId = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO journal_entries (entry_id, tenant_id, entry_no, entry_date, ym, description, source_type, source_id, is_confirmed)
            VALUES (@E, @T, @No, '2026-10-05', '2026-10', '심은 분개', @Type, @Id, 1)
            """, new { E = entryId, T = t, No = "T-" + entryId[..20], Type = type, Id = sourceId });
        foreach (var l in lines)
            await db.ExecuteAsync("""
                INSERT INTO journal_lines (entry_id, tenant_id, account_code, debit_amount, credit_amount, partner_id, memo)
                VALUES (@E, @T, @AccountCode, @Debit, @Credit, @PartnerId, @Memo)
                """, new { E = entryId, T = t, l.AccountCode, l.Debit, l.Credit, l.PartnerId, l.Memo });
        return entryId;
    }

    private static async Task<Line[]> LinesAsync(MySqlConnection db, string t, string type, string sourceId)
        => (await db.QueryAsync<Line>("""
            SELECT l.account_code AS AccountCode, l.debit_amount AS Debit, l.credit_amount AS Credit, l.partner_id AS PartnerId, l.memo AS Memo
              FROM journal_lines l JOIN journal_entries e ON e.entry_id = l.entry_id AND e.tenant_id = l.tenant_id
             WHERE e.tenant_id = @T AND e.source_type = @Type AND e.source_id = @Id
             ORDER BY l.line_id
            """, new { T = t, Type = type, Id = sourceId })).ToArray();

    private static string Show(IEnumerable<Line> lines)
        => string.Join('|', lines.Select(l => $"{l.AccountCode}:{l.Debit:0}:{l.Credit:0}"));

    private static Task<int> EntryCountAsync(MySqlConnection db, string t, string? type = null, MySqlTransaction? tx = null)
        => db.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM journal_entries WHERE tenant_id = @T AND (@Type IS NULL OR source_type = @Type)", new { T = t, Type = type }, tx);

    private static async Task InTxAsync(MySqlConnection db, Func<MySqlTransaction, Task> act)
    {
        await using var tx = await db.BeginTransactionAsync();
        await act(tx);
        await tx.CommitAsync();
    }

    private static async Task<ReverseResult> CancelAsync(MySqlConnection db, string t, string cancelType, string id)
    {
        await using var tx = await db.BeginTransactionAsync();
        // 부르는 쪽이 넘기는 거래처 · 금액은 원래 분개와 일부러 다르게 준다 — 적히는 값은 원래 줄이라야 한다.
        var result = await (cancelType switch
        {
            "sales_delivery_cancel" => AutoJournalHelper.RecordSalesDeliveryCancelAsync(db, tx, t, id, "N", Day, "ZZ", 1m, 2m, null, default),
            "sales_return_cancel" => AutoJournalHelper.RecordSalesReturnCancelAsync(db, tx, t, id, "N", Day, "ZZ", 1m, 2m, null, default),
            "purchase_return_cancel" => AutoJournalHelper.RecordPurchaseReturnCancelAsync(db, tx, t, id, "N", Day, "ZZ", 1m, 2m, null, default),
            "collection_cancel" => AutoJournalHelper.RecordCollectionCancelAsync(db, tx, t, id, Day, "ZZ", 1m, "cash", null, default),
            "payment_cancel" => AutoJournalHelper.RecordPaymentCancelAsync(db, tx, t, id, Day, "ZZ", 1m, "cash", null, default),
            "payroll_cancel" => AutoJournalHelper.RecordPayrollCancelAsync(db, tx, t, id, Day, null, default),
            "severance_cancel" => AutoJournalHelper.RecordSeveranceCancelAsync(db, tx, t, id, Day, null, default),
            _ => throw new ArgumentOutOfRangeException(nameof(cancelType)),
        });
        await tx.CommitAsync();
        return result;
    }

    private static Task Invoke(MethodInfo method, IDbConnection db, IDbTransaction tx, string t, string sourceId)
    {
        var args = method.GetParameters().Select(p => p.Name switch
        {
            "conn" => (object?)db,
            "tx" => tx,
            "tenantId" => t,
            "sourceId" => sourceId,
            "entryDate" => Day,
            "ct" => CancellationToken.None,
            "accountCode" => "84100",
            "moneyAccount" => "84100",   // 결함 48-나 — 현금출납장의 「무슨 돈」
            "method" => "cash",
            "grossPay" => 1_000m,
            "isIncome" => true,
            "isIncrease" => true,   // 결함 51 — 실사로 늘어난 재고
            "materials" => new[] { ("자재", 100m) },   // 결함 47 — 생산 · 해체가 받는 자재별 금액
            _ when p.ParameterType == typeof(decimal) => 100m,
            _ when p.ParameterType == typeof(string) => "시험",
            _ => throw new InvalidOperationException($"{method.Name} 의 {p.Name} 에 무엇을 넣을지 시험이 모른다 — 여기에 더해 주세요."),
        }).ToArray();
        return (Task)method.Invoke(null, args)!;
    }
}
