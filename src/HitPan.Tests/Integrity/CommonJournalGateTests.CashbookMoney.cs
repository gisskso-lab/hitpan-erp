using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

// 현금출납장 「무슨 돈」(결함 48-나). 실제 DB. ① ~ ⑦ 은 CTO 판정 2의 시험 번호다.
public sealed partial class CommonJournalGateTests
{
    private const string Nothing = "0줄 · 0분개";

    /// <summary>계정의 종류가 진짜와 같고, 고객이 만든 계정과 못 고르는 계정이 섞인 회사.</summary>
    private static async Task<string> MoneyTenantAsync(MySqlConnection db)
    {
        var t = await NewTenantAsync(db);
        await db.ExecuteAsync("""
            UPDATE accounts SET account_type = CASE
                WHEN account_code LIKE '8____' OR account_code IN ('50100', '95900') THEN 'expense'
                WHEN account_code = '40100' THEN 'revenue'
                WHEN account_code LIKE '2____' THEN 'liability' ELSE 'asset' END WHERE tenant_id = @t
            """, new { t });
        await db.ExecuteAsync("""
            INSERT INTO accounts (account_code, tenant_id, account_name, account_type, is_active) VALUES
              ('83100', @t, '지급임차료', 'expense', 1), ('81700', @t, '세금과공과', 'expense', 1), ('81900', @t, '감가상각비', 'expense', 1),
              ('82900', @t, '꺼 둔 비용', 'expense', 0), ('8310', @t, '옛 임차료', 'expense', 1), ('84990', @t, '종류가 자산인 8만번대', 'asset', 1),
              ('93100', @t, '이자비용', 'expense', 1), ('90100', @t, '이자수익', 'revenue', 1),
              ('19900', @t, '보증금', 'asset', 1), ('29300', @t, '차입금', 'liability', 1), ('33100', @t, '자본금', 'equity', 1)
            """, new { t });
        return t;
    }

    private static CreateCashbookRequest Money(string type, decimal amount, string method, string account, DateTime? day = null)
    {
        var req = Cash(type, amount, method, day);
        req.AccountCode = account;
        return req;
    }

    private static async Task<string> CountsAsync(MySqlConnection db, string t)
        => $"{await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM cashbook WHERE tenant_id=@t", new { t })}줄 · {await EntryCountAsync(db, t)}분개";

    private static async Task<decimal> NovExpenseAsync(FinanceService svc, string t)
        => (await svc.GetProfitAsync(t, 2026)).Single(m => m.YearMonth == "202611").ExpenseAmount;

    [Fact(DisplayName = "결함 48-나 ① 승인한 카드 경비를 통장에서 갚고 「미지급금」을 고르면 미지급금이 0이 된다")]
    public async Task Money_1_PayableCleared()
    {
        await using var db = await OpenAsync(nameof(Money_1_PayableCleared));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var expense = await InsertExpenseAsync(db, t, "식대", 50_000, 5_000, "card");
        await InTxAsync(db, async tx =>
        {
            await db.ExecuteAsync("UPDATE expenses SET approval_status='approved' WHERE expense_id=@expense", new { expense }, tx);
            await ExpenseJournalPoster.PostExpenseAsync(db, tx, t, ExpenseSource.Finance, expense, "u", default);
        });
        Assert.Equal(-55_000m, await NetAsync(db, t, "25300"));

        var id = (await Finance(db).CreateCashbookAsync(Money("expense", 55_000m, "bank_transfer", "25300"), t, "u")).Id!;
        Assert.Equal("10300:0.00:55000.00|25300:55000.00:0.00", await CashbookEntryAsync(db, t, "cashbook", id));
        Assert.Equal(0m, await NetAsync(db, t, "25300"));
        Assert.Equal(0m, await NetAsync(db, t, "13400"));
    }

    [Fact(DisplayName = "결함 48-나 ② 월세를 통장에서 내면 지급임차료로 적히고 손익 경비가 그만큼 는다 — 고른 이름은 목록에 보이고 활동 기록에 남는다")]
    public async Task Money_2_RentIsExpense()
    {
        await using var db = await OpenAsync(nameof(Money_2_RentIsExpense));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var audit = new Mock<IAuditService>();
        var svc = new FinanceService(db, audit.Object, Mock.Of<INotificationService>());
        var before = await NovExpenseAsync(svc, t);

        var id = (await svc.CreateCashbookAsync(Money("expense", 500_000m, "bank_transfer", "83100"), t, "u")).Id!;
        Assert.Equal("10300:0.00:500000.00|83100:500000.00:0.00", await CashbookEntryAsync(db, t, "cashbook", id));
        Assert.Equal(before + 500_000m, await NovExpenseAsync(svc, t));
        Assert.Equal("지급임차료", Assert.Single(await svc.GetCashbookAsync(t, null, null)).MoneyName);
        Assert.Contains("\"account_code\":\"83100\"", (string)audit.Invocations.Single().Arguments[4]);

        // 비워 둔 줄은 전처럼 가지급금 · 가수금이고 손익은 그대로다
        await svc.CreateCashbookAsync(Money("expense", 7_000m, "cash", ""), t, "u");
        await svc.CreateCashbookAsync(Cash("income", 3_000m), t, "u");
        Assert.Equal((7_000m, -3_000m), (await NetAsync(db, t, "13400"), await NetAsync(db, t, "25700")));
        Assert.Equal(before + 500_000m, await NovExpenseAsync(svc, t));
    }

    [Theory(DisplayName = "결함 48-나 ③ 못 고르는 계정은 까닭을 말하며 거절하고, 목록에도 없고, 줄도 분개도 안 남는다")]
    [InlineData("expense", "bank_transfer", "10800", "수금, 업체에 준 돈은 지급 화면")]
    [InlineData("expense", "bank_transfer", "23200", "수금, 업체에 준 돈은 지급 화면")]
    [InlineData("income", "cash", "40100", "판매한 돈은")]
    [InlineData("income", "cash", "90100", "판매한 돈은")]
    [InlineData("expense", "cash", "50100", "물건을 산 돈은")]
    [InlineData("expense", "cash", "14600", "물건을 산 돈은")]
    [InlineData("expense", "cash", "15000", "물건을 산 돈은")]
    [InlineData("expense", "cash", "16900", "물건을 산 돈은")]
    [InlineData("expense", "cash", "95900", "물건을 산 돈은")]
    [InlineData("expense", "cash", "17600", "경비 화면에")]
    [InlineData("expense", "cash", "80100", "급여 화면에")]
    [InlineData("expense", "cash", "80600", "급여 화면에")]
    [InlineData("expense", "cash", "81900", "감가상각비는")]
    [InlineData("expense", "cash", "82900", "꺼 둔 계정과목")]
    [InlineData("expense", "cash", "8310", "옛 프로그램에서")]
    [InlineData("expense", "cash", "84990", "손익의 경비에 들어가지")]
    [InlineData("expense", "cash", "93100", "손익의 경비에 들어가지")]
    [InlineData("expense", "cash", "77777", "계정과목에 없는")]
    [InlineData("expense", "card", "25300", "이미 미지급금으로")]
    [InlineData("expense", "cash", "10100", "「무슨 돈」이 같습니다")]
    [InlineData("income", "bank_transfer", "10300", "「무슨 돈」이 같습니다")]
    [InlineData("expense", "card", "10300", "현금이나 계좌이체로")]
    [InlineData("income", "card", "10100", "현금이나 계좌이체로")]
    public async Task Money_3_Refused(string type, string method, string account, string why)
    {
        await using var db = await OpenAsync(nameof(Money_3_Refused));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreateCashbookAsync(Money(type, 1_000m, method, account), t, "u"));
        Assert.Contains(why, ex.Message);
        Assert.Equal(Nothing, await CountsAsync(db, t));
        Assert.DoesNotContain(await svc.GetCashbookAccountsAsync(t, type, method), a => a.AccountCode == account);
    }

    [Theory(DisplayName = "결함 48-나 ③ 목록에 보인 것은 모두 저장되고, 목록은 정한 것과 같다 — 다른 회사의 계정은 안 보이고 못 고른다")]
    [InlineData("expense", "cash", "10300")]
    [InlineData("income", "cash", "10300")]
    [InlineData("expense", "bank_transfer", "10100")]
    [InlineData("income", "bank_transfer", "10100")]
    [InlineData("expense", "card", null)]
    [InlineData("income", "card", null)]
    public async Task Money_3_ListEqualsSave(string type, string method, string? opposite)
    {
        await using var db = await OpenAsync(nameof(Money_3_ListEqualsSave));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var other = await MoneyTenantAsync(db);
        await db.ExecuteAsync("INSERT INTO accounts (account_code, tenant_id, account_name, account_type) VALUES ('86600', @other, '남의 비용', 'expense')", new { other });
        var svc = Finance(db);

        var expected = new List<string> { "13400", "19900", "25300", "25400", "25500", "25700", "29300", "33100", "81100", "81200", "81300", "81400", "81700", "82500", "83100", "84100" };
        if (opposite is not null) expected.Add(opposite);
        if (type == "expense" && method == "card") expected.Remove("25300");
        else if (type == "expense") expected.Add("25300");   // 카드 대금 · 직원에게 갚은 경비 두 줄로 보인다(20261231)
        var list = await svc.GetCashbookAccountsAsync(t, type, method);
        Assert.Equal(expected.Order(StringComparer.Ordinal), list.Select(a => a.AccountCode).Order(StringComparer.Ordinal));

        var amount = 1_000m;
        foreach (var a in list)
        {
            var id = (await svc.CreateCashbookAsync(Money(type, ++amount, method, a.AccountCode), t, "u")).Id!;
            var lines = await LinesAsync(db, t, "cashbook", id);
            Assert.Equal((amount, amount, 2), (lines.Sum(l => l.Debit), lines.Sum(l => l.Credit), lines.Length));
            Assert.Equal(a.AccountCode, lines.Single(l => (type == "income" ? l.Credit : l.Debit) > 0).AccountCode);
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreateCashbookAsync(Money(type, 5m, method, "86600"), t, "u"));
        Assert.Equal(list.Count, await EntryCountAsync(db, t));
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.GetCashbookAccountsAsync(t, "both", method));
    }

    [Theory(DisplayName = "결함 48-나 ④ 현금과 통장 사이에 옮긴 돈 — 두 줄을 적어도 분개는 하나, 화면 잔액 변화 0, 이어진 줄이 있으면 첫 줄을 못 지운다")]
    [InlineData("expense", "bank_transfer", "10100", "income", "cash", "10100:300000.00:0.00|10300:0.00:300000.00")]    // 통장에서 찾음 → 현금 들어옴
    [InlineData("income", "cash", "10300", "expense", "bank_transfer", "10100:300000.00:0.00|10300:0.00:300000.00")]    // 들어온 줄을 먼저 적음
    [InlineData("expense", "cash", "10300", "income", "bank_transfer", "10100:0.00:300000.00|10300:300000.00:0.00")]    // 현금을 통장에 넣음
    public async Task Money_4_Transfer(string type, string method, string account, string type2, string method2, string posted)
    {
        await using var db = await OpenAsync(nameof(Money_4_Transfer));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        await svc.CreateCashbookAsync(Cash("income", 900_000m, day: Day.AddDays(-1)), t, "u");

        var first = (await svc.CreateCashbookAsync(Money(type, 300_000m, method, account), t, "u")).Id!;
        Assert.Equal(posted, await CashbookEntryAsync(db, t, "cashbook", first));
        // 같은 방향으로 한 번 더 옮긴 돈 · 다른 날 · 다른 금액은 묻지 않는다
        var again = (await svc.CreateCashbookAsync(Money(type, 300_000m, method, account), t, "u")).Id!;
        Assert.NotNull(again);
        await svc.DeleteCashbookAsync(again, t);
        Assert.NotNull((await svc.CreateCashbookAsync(Cash(type2, 300_001m, method2), t, "u")).Id);
        var before = await EntryCountAsync(db, t);

        // 반대쪽 줄은 「무슨 돈」을 비워도, 골라도 묻는다
        var opposite = AutoJournalHelper.ResolveCashbookAccount(type == "income", method);
        Assert.Single((await svc.CreateCashbookAsync(Money(type2, 300_000m, method2, opposite), t, "u")).Candidates);
        var asked = Assert.Single((await svc.CreateCashbookAsync(Cash(type2, 300_000m, method2), t, "u")).Candidates);
        Assert.Equal(("cashbook", first, "현금출납장: 시험 줄"), (asked.DocType, asked.DocId, asked.Description));

        var same = Money(type2, 300_000m, method2, opposite);
        (same.SameDocType, same.SameDocId) = ("cashbook", first);
        var second = (await svc.CreateCashbookAsync(same, t, "u")).Id!;
        Assert.Equal(before, await EntryCountAsync(db, t));
        var rows = (await svc.GetCashbookAsync(t, null, null)).Where(r => r.CashbookId == first || r.CashbookId == second).ToList();
        Assert.Equal(0m, rows.Sum(r => r.IncomeAmount - r.ExpenseAmount));
        Assert.True(rows.Single(r => r.CashbookId == second).Linked);
        Assert.Equal("OK", await CheckAsync(svc, t, LinkedCheck));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.DeleteCashbookAsync(first, t));
        Assert.Contains("이어진 줄", refused.Message);
        Assert.Equal(before, await EntryCountAsync(db, t));
        Assert.Contains(await svc.GetCashbookAsync(t, null, null), r => r.CashbookId == first);

        await svc.DeleteCashbookAsync(second, t);
        await svc.DeleteCashbookAsync(first, t);
        Assert.Equal(before + 1, await EntryCountAsync(db, t));   // 첫 줄의 되돌림 하나
    }

    [Fact(DisplayName = "결함 48-나 ④ 첫 줄을 지우는 것과 잇는 것이 겹쳐도 하나만 된다 — 장부에 없는 이은 줄이 남지 않는다")]
    public async Task Money_4_DeleteAndLinkTogether()
    {
        await using var db = await OpenAsync(nameof(Money_4_DeleteAndLinkTogether));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        await using var other = new MySqlConnection(_fx.DbConnString());
        await other.OpenAsync();
        for (var i = 0; i < 8; i++)
        {
            var day = Day.AddDays(i);
            var first = (await Finance(db).CreateCashbookAsync(Money("expense", 1_000m, "bank_transfer", "10100", day), t, "u")).Id!;
            var same = Cash("income", 1_000m, day: day);
            (same.SameDocType, same.SameDocId) = ("cashbook", first);
            var link = Task.Run(() => Record.ExceptionAsync(() => Finance(db).CreateCashbookAsync(same, t, "u")));
            var delete = Task.Run(() => Record.ExceptionAsync(() => Finance(other).DeleteCashbookAsync(first, t)));
            var errors = new[] { await link, await delete };
            Assert.Single(errors, e => e is not null);
        }
        Assert.Equal("OK", await CheckAsync(Finance(db), t, LinkedCheck));
    }

    /// <summary>
    /// 두 연결의 차례를 붙들고 본다(7단계 11번 · CTO 판정 12). 첫 줄 뒤에 다른 날 줄이 있어 첫 줄은 마지막 줄이 아니다.
    /// 앞선 쪽은 잠근 채 멈추고, 뒤의 쪽이 정말 기다리는지 DB 에서 본 다음에 앞선 쪽을 끝낸다.
    /// </summary>
    [Theory(DisplayName = "출납장 겹침 — 첫 줄 지우기와 두 번째 줄 잇기는 어느 쪽이 먼저여도 뒤의 것이 기다렸다가 거절되고, 지운 줄에 이어진 살아 있는 줄은 0이다")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Money_4_DeleteAndLink_SecondWaits(bool deleteFirst)
    {
        await using var db = await OpenAsync(nameof(Money_4_DeleteAndLink_SecondWaits));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        await using var ahead = new MySqlConnection(_fx.DbConnString());
        await using var watch = new MySqlConnection(_fx.DbConnString());
        await ahead.OpenAsync();
        await watch.OpenAsync();
        var first = (await Finance(db).CreateCashbookAsync(Money("expense", 1_000m, "bank_transfer", "10100"), t, "u")).Id!;
        await Finance(db).CreateCashbookAsync(Cash("income", 7m, day: Day.AddDays(3)), t, "u");

        var tx = await ahead.BeginTransactionAsync();
        await ahead.ExecuteAsync(deleteFirst
            ? "UPDATE cashbook SET is_active = 0 WHERE cashbook_id = @first"
            : """
              SELECT 1 FROM cashbook WHERE cashbook_id = @first FOR UPDATE;
              INSERT INTO cashbook (cashbook_id, tenant_id, tx_date, tx_type, description, income_amount, ref_doc_type, ref_doc_id)
              VALUES (UUID(), @t, @Day, 'income', '두 번째 줄', 1000, 'cashbook', @first)
              """, new { t, first, Day }, tx);

        var link = Cash("income", 1_000m);
        (link.SameDocType, link.SameDocId) = ("cashbook", first);
        var behind = Task.Run(() => Record.ExceptionAsync(() => deleteFirst
            ? Finance(db).CreateCashbookAsync(link, t, "u") : Finance(db).DeleteCashbookAsync(first, t)));
        await ApprovalLinkDbTests.WaitForLockAsync(watch, db, behind);
        var waited = !behind.IsCompleted;
        await tx.CommitAsync();

        var refused = await behind;
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM cashbook k JOIN cashbook c ON c.tenant_id = k.tenant_id AND c.cashbook_id = k.ref_doc_id
             WHERE k.tenant_id = @t AND k.is_active = 1 AND k.ref_doc_type = 'cashbook' AND c.is_active = 0
            """, new { t }));
        Assert.Contains(deleteFirst ? "그 사이 지워졌거나" : "이어진 줄", Assert.IsType<InvalidOperationException>(refused).Message);
        Assert.True(waited, "기다리지 않고 끝났다");
    }

    // 직원이 올린 신청은 여기서 뺐다(20261231). [같은 돈]으로 이으면 나간 현금이 장부에 안 적히는데, 앞의 시험이 비용만 견줘 못 봤다.
    // 이제 갚은 경비로 적고 Repaid_4_BeforeApproval 이 비용 · 미지급금 · 현금을 모두 본다.
    [Fact(DisplayName = "결함 48-나 ⑤ 승인 대기인 현금 경비와 같은 돈이면 먼저 묻고, [같은 돈]이면 승인한 뒤에도 비용은 한 번이다")]
    public async Task Money_5_PendingExpense()
    {
        await using var db = await OpenAsync(nameof(Money_5_PendingExpense));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        var expense = await InsertExpenseAsync(db, t, "식대", 50_000, 5_000, "cash");

        // 입금 · 다른 날 · 1원 차이 · 다른 회사는 안 묻는다
        foreach (var no in new[] { Cash("income", 55_000m), Cash("expense", 55_001m), Cash("expense", 55_000m, day: Day.AddDays(1)) })
            Assert.NotNull((await svc.CreateCashbookAsync(no, t, "u")).Id);
        Assert.NotNull((await svc.CreateCashbookAsync(Cash("expense", 55_000m), await MoneyTenantAsync(db), "u")).Id);
        var before = await EntryCountAsync(db, t);

        var candidate = Assert.Single((await svc.CreateCashbookAsync(Money("expense", 55_000m, "cash", "81100"), t, "u")).Candidates);
        Assert.Equal(("expense", expense, 55_000m, true), (candidate.DocType, candidate.DocId, candidate.Amount, candidate.Pending));
        Assert.Equal(before, await EntryCountAsync(db, t));

        var same = Money("expense", 55_000m, "cash", "81100");
        (same.SameDocType, same.SameDocId) = ("expense", expense);
        Assert.NotNull((await svc.CreateCashbookAsync(same, t, "u")).Id);
        Assert.Equal(before, await EntryCountAsync(db, t));
        Assert.Equal("WARN", await CheckAsync(svc, t, LinkedCheck));   // 승인 전이라 아직 장부에 없다
        Assert.NotNull((await svc.CreateCashbookAsync(Money("expense", 55_000m, "cash", "13400"), t, "u")).Id);   // 이은 경비는 다시 안 묻는다

        await InTxAsync(db, async tx =>
        {
            await db.ExecuteAsync("UPDATE expenses SET approval_status='approved' WHERE expense_id=@expense", new { expense }, tx);
            await ExpenseJournalPoster.PostExpenseAsync(db, tx, t, ExpenseSource.Finance, expense, "u", default);
        });
        Assert.Equal(50_000m, await NetAsync(db, t, "81100"));
        Assert.Equal("OK", await CheckAsync(svc, t, LinkedCheck));
    }

    [Fact(DisplayName = "결함 48-나 ⑤ 지웠거나 반려한 경비는 안 묻고, 이은 경비를 반려하면 정합성 검사가 알린다")]
    public async Task Money_5_RejectedExpense()
    {
        await using var db = await OpenAsync(nameof(Money_5_RejectedExpense));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        var expense = await InsertExpenseAsync(db, t, "식대", 9_000, 0, "cash");
        var same = Cash("expense", 9_000m);
        (same.SameDocType, same.SameDocId) = ("expense", expense);
        await svc.CreateCashbookAsync(same, t, "u");
        await db.ExecuteAsync("UPDATE expenses SET approval_status='rejected' WHERE expense_id=@expense", new { expense });
        Assert.Equal("WARN", await CheckAsync(svc, t, LinkedCheck));

        var gone = await InsertExpenseAsync(db, t, "식대", 8_000, 0, "cash");
        await db.ExecuteAsync("UPDATE expenses SET is_active=0 WHERE expense_id=@gone", new { gone });
        var no = await InsertExpenseAsync(db, t, "식대", 8_000, 0, "cash");
        await db.ExecuteAsync("UPDATE expenses SET approval_status='rejected' WHERE expense_id=@no", new { no });
        Assert.NotNull((await svc.CreateCashbookAsync(Cash("expense", 8_000m), t, "u")).Id);
    }

    [Fact(DisplayName = "결함 48-나 ⑥ 지우면 고른 계정으로 되돌리고 손익도 돌아온다 — 마감한 달은 등록도 삭제도 거절한다")]
    public async Task Money_6_DeleteAndClosed()
    {
        await using var db = await OpenAsync(nameof(Money_6_DeleteAndClosed));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        var id = (await svc.CreateCashbookAsync(Money("expense", 500_000m, "bank_transfer", "83100"), t, "u")).Id!;
        var posted = await CashbookEntryAsync(db, t, "cashbook", id);

        await SetClosingAsync(db, t, "closed");
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreateCashbookAsync(Money("expense", 1m, "cash", "83100"), t, "u"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.DeleteCashbookAsync(id, t));
        Assert.Equal("1줄 · 1분개", await CountsAsync(db, t));

        await SetClosingAsync(db, t, "open");
        await svc.DeleteCashbookAsync(id, t);
        Assert.Equal("10300:500000.00:0.00|83100:0.00:500000.00", await CashbookEntryAsync(db, t, "cashbook_cancel", id));
        Assert.Equal(posted, await CashbookEntryAsync(db, t, "cashbook", id));
        Assert.Equal(0m, await NovExpenseAsync(svc, t));
    }

    [Fact(DisplayName = "결함 48-나 ⑦ 고를 수 있는 비용은 모두 손익의 경비에 잡힌다")]
    public async Task Money_7_ListedExpensesAreInProfit()
    {
        await using var db = await OpenAsync(nameof(Money_7_ListedExpensesAreInProfit));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        var types = (await svc.GetAccountsAsync(t)).ToDictionary(a => a.AccountCode, a => a.AccountType);
        var costs = (await svc.GetCashbookAccountsAsync(t, "expense", "cash")).Where(a => types[a.AccountCode] == "expense").ToList();
        Assert.Contains(costs, a => a.AccountCode == "81700");   // 부가세 안내가 가산세를 세금과공과로 적으라고 한다
        Assert.NotEmpty(costs);

        var (amount, total) = (10_000m, 0m);
        foreach (var a in costs)
        {
            await svc.CreateCashbookAsync(Money("expense", ++amount, "cash", a.AccountCode), t, "u");
            total += amount;
            Assert.True(await NovExpenseAsync(svc, t) == total, a.AccountCode);
        }
    }

    [Fact(DisplayName = "결함 48-나 정합성 — 「무슨 돈」 쪽 계정은 같은 돈으로 세지 않는다")]
    public async Task Money_IntegrityLooksAtCashSideOnly()
    {
        await using var db = await OpenAsync(nameof(Money_IntegrityLooksAtCashSideOnly));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        // 통장에서 찾은 돈과 같은 날 같은 금액의 현금 수금은 다른 돈이다
        await svc.CreateCashbookAsync(Money("expense", 50_000m, "bank_transfer", "10100"), t, "u");
        await SeedCollectionAsync(db, t, 50_000m);
        Assert.Equal("OK", await TwiceAsync(svc, t));
        await svc.CreateCashbookAsync(Cash("income", 60_000m), t, "u");
        await SeedCollectionAsync(db, t, 60_000m);
        Assert.Equal("WARN", await TwiceAsync(svc, t));
    }

    [Fact(DisplayName = "결함 48-나 정합성 — 이어 둔 수금을 나중에 취소하면 장부에 없는 돈이라고 알린다")]
    public async Task Money_IntegrityLinkedThenCancelled()
    {
        await using var db = await OpenAsync(nameof(Money_IntegrityLinkedThenCancelled));
        if (db is null) return;
        var t = await MoneyTenantAsync(db);
        var svc = Finance(db);
        var id = await SeedCollectionAsync(db, t, 7_000m);
        var same = Cash("income", 7_000m);
        (same.SameDocType, same.SameDocId) = ("collection", id);
        Assert.NotNull((await svc.CreateCashbookAsync(same, t, "u")).Id);
        Assert.Equal("OK", await CheckAsync(svc, t, LinkedCheck));
        await SeedEntryAsync(db, t, "collection_cancel", id, new Line("10800", 7_000m, 0m, null, "x"), new Line("10100", 0m, 7_000m, null, "x"));
        Assert.Equal("WARN", await CheckAsync(svc, t, LinkedCheck));
    }

    private const string LinkedCheck = "현금출납장에 이어 둔 돈의 회계장부 기록";

    private static async Task<string> CheckAsync(FinanceService svc, string t, string name)
        => (await svc.CheckIntegrityAsync(t)).Items.Single(i => i.CheckName == name).Status;
}
