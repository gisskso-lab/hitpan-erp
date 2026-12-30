using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Services;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결함 83 · 84 · 85 — 손익의 경비 · 급여가 회계장부와 같은지, 경비 부가세, 장부에 없는 것의 건수.</summary>
public sealed partial class ApprovalLinkDbTests
{
    // ── 결함 83 ─────────────────────────────────────────────────────

    [Fact(DisplayName = "결함 83 손익경비_장부경비_같음 158,000 — 대기 · 반려는 빠지고, 감모손실은 안 더하고, 부가세포함 설정이면 경비 부가세 9,000도 더함")]
    public async Task 손익경비_장부경비_같음()
    {
        await using var db = await OpenAsync(nameof(손익경비_장부경비_같음));
        if (db is null) return;
        var w = await BookWorldAsync(db);
        var fin = Finance(db);
        await FiveExpensesAsync(db, w);
        await db.ExecuteAsync("""
            INSERT INTO accounts (account_code, tenant_id, account_name, account_type) VALUES ('50100', @T, '상품매입', 'expense') ON DUPLICATE KEY UPDATE account_type = 'expense';
            INSERT INTO journal_entries (entry_id, tenant_id, entry_no, entry_date, ym, description, source_type, source_id, is_confirmed) VALUES (@E, @T, 'JE-LOSS', @Day, '2026-11', '실사', 'stock_adjust', 'x1', 1);
            INSERT INTO journal_lines (entry_id, tenant_id, account_code, debit_amount, credit_amount) VALUES (@E, @T, '95900', 7000, 0), (@E, @T, '50100', 0, 7000);
            """, new { w.T, E = Guid.NewGuid().ToString(), Day });

        var nov = await MonthAsync(fin, w, 11);
        var book = (await fin.GetTrialBalanceAsync(w.T, new(2026, 11, 1), new(2026, 11, 30))).Rows
            .Where(r => r.AccountCode.StartsWith('8') && r.AccountType == "expense").Sum(r => r.Balance);
        Assert.Equal((158_000m, 158_000m, 0m, -158_000m), (nov.ExpenseAmount, book, nov.PayrollAmount, nov.NetProfit));
        Assert.Equal(158_000m, (await fin.GetProfitAsync(w.T, 2026)).Sum(m => m.ExpenseAmount));
        Assert.Equal(0m, (await fin.GetProfitAsync(w.T, 2025)).Sum(m => m.ExpenseAmount));

        await VatIncludedAsync(db, w);
        Assert.Equal(167_000m, (await MonthAsync(fin, w, 11)).ExpenseAmount);
    }

    [Fact(DisplayName = "결함 83 손익_급여뺌 3,200,000 · 손익_급여취소하면_돌아옴 · 퇴직금은 급여 칸에")]
    public async Task 손익_급여뺌_취소하면_돌아옴()
    {
        await using var db = await OpenAsync(nameof(손익_급여뺌_취소하면_돌아옴));
        if (db is null) return;
        var w = await BookWorldAsync(db);
        var fin = Finance(db);
        var svc = new PayrollService(db);
        var slip = await PaidSlipAsync(db, w, 3_200_000m);
        var nov = await MonthAsync(fin, w, 11);
        Assert.Equal((3_200_000m, 0m, -3_200_000m), (nov.PayrollAmount, nov.ExpenseAmount, nov.NetProfit));

        await svc.CancelSlipAsync(w.T, w.Owner, slip);
        Assert.Equal((0m, 0m), ((await MonthAsync(fin, w, 11)).PayrollAmount, (await MonthAsync(fin, w, 11)).NetProfit));

        var severance = await NewSeveranceAsync(db, w);
        await svc.ConfirmSeveranceAsync(w.T, w.Owner, severance);
        nov = await MonthAsync(fin, w, 11);
        Assert.Equal((1_000_000m, 0m, -1_000_000m), (nov.PayrollAmount, nov.ExpenseAmount, nov.NetProfit));
        await svc.CancelSeveranceAsync(w.T, w.Owner, severance);
        Assert.Equal(0m, (await MonthAsync(fin, w, 11)).PayrollAmount);
    }

    [Theory(DisplayName = "결함 83 초과근무 승인(11월)과 급여 지급(12월)이 다른 달 — 각각 그 달에 나오고 두 달의 합이 실제 총지급액")]
    [InlineData(30_000)]
    [InlineData(20_000)]
    [InlineData(45_000)]
    public async Task 초과근무와_급여가_다른_달(int line)
    {
        await using var db = await OpenAsync(nameof(초과근무와_급여가_다른_달));
        if (db is null) return;
        var w = await BookWorldAsync(db);
        var svc = new PayrollService(db);
        var overtime = await ApprovedOvertimeAsync(db, w, Won3);
        var slip = await svc.SaveSlipAsync(w.T, w.Owner, OvertimeSlip(w, [overtime], line));
        await svc.ConfirmSlipAsync(w.T, w.Owner, slip);
        await svc.MarkPaidAsync(w.T, w.Owner, slip, new DateTime(2026, 12, 5));

        var fin = Finance(db);
        var (nov, dec) = ((await MonthAsync(fin, w, 11)).PayrollAmount, (await MonthAsync(fin, w, 12)).PayrollAmount);
        Assert.Equal(Won3, nov);
        Assert.Equal(3_100_000m + line, nov + dec);
        Assert.Equal(await db.ExecuteScalarAsync<decimal>("SELECT total_payment FROM payroll_slips WHERE slip_id = @slip", new { slip }), nov + dec);
    }

    // ── 결함 84 경비 부가세 ─────────────────────────────────────────

    [Fact(DisplayName = "결함 84 경비부가세_접대비뺌 5,000 + 4,000 = 9,000 · 반려경비_안셈 · 지운 것과 상반기도 안 셈 · 장부의 부가세대급금과 같음")]
    public async Task 경비부가세_접대비뺌_반려안셈()
    {
        await using var db = await OpenAsync(nameof(경비부가세_접대비뺌_반려안셈));
        if (db is null) return;
        var w = await BookWorldAsync(db);
        var fin = Finance(db);
        await FiveExpensesAsync(db, w);
        await RawExpenseAsync(db, w, "approved", vat: 700m, active: false);

        var vat = await fin.GetVatSummaryAsync(w.T, 2026, 2);
        Assert.Equal((9_000m, 2, 9_000m, 0m, -9_000m), (vat.ExpenseVat, vat.ExpenseVatCount, vat.PurchaseVat, vat.PurchaseSlipVat, vat.NetVat));
        var book = (await fin.GetTrialBalanceAsync(w.T, new(2026, 7, 1), new(2026, 12, 31))).Rows.Single(r => r.AccountCode == AutoJournalHelper.VatReceivable);
        Assert.Equal(book.DebitTotal - book.CreditTotal, vat.ExpenseVat);
        Assert.Equal(0m, (await fin.GetVatSummaryAsync(w.T, 2026, 1)).PurchaseVat);
    }

    // ── 결함 85 · 83 조건 ② ─────────────────────────────────────────

    [Fact(DisplayName = "결함 85 장부안내_대기반려_안셈 · 지운수금_안셈 · 작성 · 확정 급여 안 셈 · 이관 안 셈 — 손익 화면도 같은 건수(수금 · 지급만 뺌)")]
    public async Task 장부안내_적었어야_할_것만_셈()
    {
        await using var db = await OpenAsync(nameof(장부안내_적었어야_할_것만_셈));
        if (db is null) return;
        var w = await BookWorldAsync(db);
        var fin = Finance(db);

        // 세지 않는 것
        await RawExpenseAsync(db, w, "pending");
        await RawExpenseAsync(db, w, "rejected");
        await RawExpenseAsync(db, w, "approved", active: false);
        await RawExpenseAsync(db, w, "approved", source: "migration");
        await InsertExpenseRequestAsync(db, w, 1_000m, "pending");
        await RawMoneyAsync(db, w, active: false, source: null);
        await RawMoneyAsync(db, w, active: true, source: "migration");
        await InsertLiveSlipAsync(db, w, "draft");
        await InsertLiveSlipAsync(db, w, "confirmed", w.Boss);
        Assert.Empty((await fin.GetTrialBalanceAsync(w.T, null, null)).UnpostedSources);
        Assert.Equal(0, (await fin.GetProfitUnpostedAsync(w.T, 2026)).Count);

        // 세는 것 — 장부에 없는 승인 경비 둘(회계 · 직원 신청) · 수금 · 지급 · 지급한 급여
        await RawExpenseAsync(db, w, "approved");
        await InsertExpenseRequestAsync(db, w, 2_000m, "approved");
        await RawMoneyAsync(db, w, active: true, source: null);
        await InsertLiveSlipAsync(db, w, "paid", w.Owner);

        foreach (var (from, to) in new (DateTime?, DateTime?)[] { (null, null), (Day, Day), (new(2026, 1, 1), new(2026, 12, 31)) })
        {
            var book = await fin.GetTrialBalanceAsync(w.T, from, to);
            Assert.Equal(new[] { "수금 1건", "지급 1건", "경비 2건", "급여 1건" }, book.UnpostedSources);
            Assert.Equal(5, book.UnpostedCount);
        }
        Assert.Empty((await fin.GetTrialBalanceAsync(w.T, Day.AddDays(1), null)).UnpostedSources);

        var profit = await fin.GetProfitUnpostedAsync(w.T, 2026);
        Assert.Equal(new[] { "경비 2건", "급여 1건" }, profit.Sources);
        Assert.Equal(3, profit.Count);
        Assert.Equal(0, (await fin.GetProfitUnpostedAsync(w.T, 2025)).Count);
        Assert.Equal(2, (await fin.GetApprovalGapsAsync(w.T)).Expenses.Count);   // 정합성 검사가 세는 경비와 같다
    }

    [Fact(DisplayName = "결함 85 모두반영이면_글없음 — 승인 경비 · 지급 급여 · 초과근무 · 퇴직금이 다 장부에 있고 0원 급여는 세지 않음. 다른 회사 것도 안 셈")]
    public async Task 모두반영이면_글없음()
    {
        await using var db = await OpenAsync(nameof(모두반영이면_글없음));
        if (db is null) return;
        var w = await BookWorldAsync(db);
        var other = await BookWorldAsync(db);
        var fin = Finance(db);
        var svc = new PayrollService(db);
        await FiveExpensesAsync(db, w);
        await PaidSlipAsync(db, w);
        await ApprovedOvertimeAsync(db, w, Won3);
        await svc.ConfirmSeveranceAsync(w.T, w.Owner, await NewSeveranceAsync(db, w));
        var zero = await InsertLiveSlipAsync(db, w, "paid", w.Boss);
        await db.ExecuteAsync("UPDATE payroll_slips SET total_payment = 0, total_deduct = 0, net_payment = 0 WHERE slip_id = @zero", new { zero });
        await RawExpenseAsync(db, other, "approved");

        var book = await fin.GetTrialBalanceAsync(w.T, null, null);
        Assert.Equal((0, 0, true), (book.UnpostedCount, book.UnpostedSources.Count, book.IsBalanced));
        Assert.Equal(0, (await fin.GetProfitUnpostedAsync(w.T, 2026)).Count);
        Assert.Equal(1, (await fin.GetProfitUnpostedAsync(other.T, 2026)).Count);
    }

    // ── 결함 83 옮겨 온 경비 ─────────────────────────────────────────

    [Fact(DisplayName = "결함 83 옮겨 온 경비만 있는 해 — 옛 네 자리 계정이라 손익 경비 0 · 건수 0 · 알림 참. 앞뒤 해와 다른 회사는 거짓")]
    public async Task 옮겨온경비_그해에만_알림()
    {
        await using var db = await OpenAsync(nameof(옮겨온경비_그해에만_알림));
        if (db is null) return;
        var w = await BookWorldAsync(db);
        var other = await BookWorldAsync(db);
        var fin = Finance(db);
        await RawExpenseAsync(db, w, "approved", source: "migration");
        await db.ExecuteAsync("""
            INSERT INTO accounts (account_code, tenant_id, account_name, account_type) VALUES ('1101', @T, '식대', 'expense'), ('2101', @T, '가불금', 'liability');
            INSERT INTO journal_entries (entry_id, tenant_id, entry_no, entry_date, ym, description, source_type, source_id, is_confirmed) VALUES (@E, @T, 'JE-MIG', @Day, '2026-11', '옮겨 옴', 'migration', 'm1', 1);
            INSERT INTO journal_lines (entry_id, tenant_id, account_code, debit_amount, credit_amount) VALUES (@E, @T, '1101', 1000, 0), (@E, @T, '2101', 0, 1000);
            """, new { w.T, E = Guid.NewGuid().ToString(), Day });

        async Task<(int, int, bool)> At(World x, int year)
        {
            var u = await fin.GetProfitUnpostedAsync(x.T, year);
            return (u.Count, u.Sources.Count, u.HasMigratedExpense);
        }
        Assert.Equal(0m, (await fin.GetProfitAsync(w.T, 2026)).Sum(m => m.ExpenseAmount));
        Assert.Equal((0, 0, true), await At(w, 2026));
        Assert.Equal((0, 0, false), await At(w, 2027));
        Assert.Equal((0, 0, false), await At(w, 2025));
        Assert.Equal((0, 0, false), await At(other, 2026));

        foreach (var (date, year) in new[] { (new DateTime(2026, 12, 31), 2026), (new DateTime(2027, 1, 1), 2027) })
        {
            await db.ExecuteAsync("UPDATE expenses SET expense_date = @date WHERE tenant_id = @T", new { w.T, date });
            Assert.Equal((true, false), ((await At(w, year)).Item3, (await At(w, 2026 + 2027 - year)).Item3));
        }
        // 회계장부 안내의 셈은 그대로다.
        var book = await fin.GetTrialBalanceAsync(w.T, null, null);
        Assert.Equal((0, 0), (book.UnpostedCount, book.UnpostedSources.Count));
    }

    [Fact(DisplayName = "결함 83 옮겨 온 경비 알림 거짓 — 옮겨 온 것이 없는 회사(직접 넣은 경비는 건수로만) · 지운 것 · 대기 · 반려")]
    public async Task 옮겨온경비_없으면_알림없음()
    {
        await using var db = await OpenAsync(nameof(옮겨온경비_없으면_알림없음));
        if (db is null) return;
        var w = await BookWorldAsync(db);
        var fin = Finance(db);
        await RawExpenseAsync(db, w, "approved");
        async Task<(int, bool)> Now() { var u = await fin.GetProfitUnpostedAsync(w.T, 2026); return (u.Count, u.HasMigratedExpense); }
        Assert.Equal((1, false), await Now());
        await RawExpenseAsync(db, w, "approved", active: false, source: "migration");
        Assert.Equal((1, false), await Now());
        await RawExpenseAsync(db, w, "pending", source: "migration");
        await RawExpenseAsync(db, w, "rejected", source: "migration");
        Assert.Equal((1, false), await Now());
        await RawExpenseAsync(db, w, "approved", source: "migration");
        Assert.Equal((1, true), await Now());
    }

    [Fact(DisplayName = "결함 85 장부 안내를 못 읽으면 0건이 아니라 「못 읽음」 — 장부 표는 그대로 나온다")]
    public async Task 장부안내_못읽으면_못읽음()
    {
        await using var db = await OpenAsync(nameof(장부안내_못읽으면_못읽음));
        if (db is null) return;
        var w = await BookWorldAsync(db);
        var fin = Finance(db);
        await FiveExpensesAsync(db, w);
        var good = await fin.GetTrialBalanceAsync(w.T, null, null);
        Assert.False(good.UnpostedCheckFailed);

        await db.ExecuteAsync("CREATE TEMPORARY TABLE overtime (x int) ENGINE=InnoDB");   // 이 연결에서만 셈이 실패한다
        try
        {
            var bad = await fin.GetTrialBalanceAsync(w.T, null, null);
            Assert.Equal((true, 0, good.TotalDebit), (bad.UnpostedCheckFailed, bad.UnpostedCount, bad.TotalDebit));
        }
        finally { await db.ExecuteAsync("DROP TEMPORARY TABLE overtime"); }
    }

    // ── 도우미 ──────────────────────────────────────────────────────

    /// <summary>80000번대와 재고감모손실이 비용으로 있는 회사.</summary>
    private static async Task<World> BookWorldAsync(MySqlConnection db)
    {
        var w = await NewWorldAsync(db);
        await db.ExecuteAsync("UPDATE accounts SET account_type = 'expense' WHERE tenant_id = @T AND (account_code LIKE '8____' OR account_code = '95900')", new { w.T });
        return w;
    }

    private static async Task<ProfitSummaryDto> MonthAsync(FinanceService fin, World w, int month)
        => (await fin.GetProfitAsync(w.T, 2026)).Single(m => m.YearMonth == $"{2026 * 100 + month}");

    private static Task VatIncludedAsync(MySqlConnection db, World w) => db.ExecuteAsync(
        "INSERT INTO workflow_settings (setting_id, tenant_id, setting_key, setting_value, value_type, is_active) VALUES (UUID(), @T, 'finance.profit_basis', 'vat_included', 'string', 1)", new { w.T });

    /// <summary>실측 계획표의 경비 다섯(모두 승인, 장부 비용 158,000 · 부가세 9,000 · 접대비 부가세 3,000)과 대기 · 반려 한 건씩.</summary>
    private static async Task FiveExpensesAsync(MySqlConnection db, World w)
    {
        await ExpenseAsync(db, w, "식대", 50_000m, 5_000m, "approved");
        await ExpenseAsync(db, w, "접대비", 30_000m, 3_000m, "approved");
        await ExpenseAsync(db, w, "교통비", 20_000m, 0m, "approved");
        await ExpenseAsync(db, w, "소모품비", 40_000m, 4_000m, "approved");
        await Finance(db).ApproveExpenseAsync(await InsertExpenseRequestAsync(db, w, 15_000m), w.T, "approved", default, w.Owner, "대표");
        await ExpenseAsync(db, w, "식대", 10_000m, 1_000m, "rejected");
        await ExpenseAsync(db, w, "식대", 60_000m, 6_000m, null);
    }

    private static async Task ExpenseAsync(MySqlConnection db, World w, string category, decimal amount, decimal vat, string? action)
    {
        var id = await Finance(db).CreateExpenseAsync(new CreateExpenseRequest
        {
            ExpenseDate = Day, Category = category, Description = category, Amount = amount, VatAmount = vat, PaymentMethod = "card",
        }, w.T, w.Emp);
        if (action is not null) await Finance(db).ApproveExpenseAsync(id, w.T, action, default, w.Owner, "대표", "까닭");
    }

    /// <summary>장부에 안 적힌 옛 경비 한 줄.</summary>
    private static Task RawExpenseAsync(MySqlConnection db, World w, string status, decimal vat = 0m, bool active = true, string? source = null)
        => db.ExecuteAsync("""
            INSERT INTO expenses (expense_id, tenant_id, expense_date, employee_id, category, description, amount, vat_amount, payment_method, approval_status, is_active, source_type, source_id)
            VALUES (UUID(), @T, @Day, @Emp, '식대', '옛 경비', 1000, @vat, 'card', @status, @active, @source, UUID())
            """, new { w.T, w.Emp, Day, vat, status, active, source });

    /// <summary>장부에 안 적힌 수금 한 줄과 지급 한 줄.</summary>
    private static Task RawMoneyAsync(MySqlConnection db, World w, bool active, string? source)
        => db.ExecuteAsync("""
            INSERT INTO collections (collection_id, tenant_id, partner_id, collection_date, amount, collection_method, is_active, source_type, source_id)
            VALUES (UUID(), @T, 'p', @Day, 1000, 'cash', @active, @source, UUID());
            INSERT INTO payments (payment_id, tenant_id, partner_id, payment_date, amount, payment_method, payment_type, is_active, source_type, source_id)
            VALUES (UUID(), @T, 'p', @Day, 1000, 'cash', 'payment', @active, @source, UUID());
            """, new { w.T, Day, active, source });
}
