using System;
using System.Data;
using System.Threading.Tasks;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

// 0원 이하 경비 — 결함 50
public sealed partial class ApprovalLinkOrderTests
{
    [Theory(DisplayName = "결함 50 0원 이하 경비는 저장하지 않음 — 회계 화면 등록과 직원 신청 둘 다, 아무것도 안 적고 까닭을 알림")]
    [InlineData("0", "0", "0원보다 커야")]
    [InlineData("-1000", "0", "0원보다 커야")]
    [InlineData("0.004", "0", "0원보다 커야")]      // 장부 칸에는 0원으로 적힌다
    [InlineData("0", "100", "0원보다 커야")]
    [InlineData("1000", "-100", "부가세는 0원보다")]
    public async Task ExpenseAmount_NotPositive_NotSaved(string amount, string vat, string reason)
    {
        var db = new ScriptDb(_ => null);
        var finance = new FinanceService(db, Mock.Of<IAuditService>(), Mock.Of<INotificationService>());
        var body = new CreateExpenseRequest { ExpenseDate = Day, Category = "식대", Description = "점심", Amount = decimal.Parse(amount), VatAmount = decimal.Parse(vat) };
        Assert.Contains(reason, (await Assert.ThrowsAsync<InvalidOperationException>(() => finance.CreateExpenseAsync(body, "T", "E"))).Message);

        if (vat == "0")
        {
            var hr = new HrService(db);
            var request = new CreateHrExpenseRequest { RequestDate = Day, Category = "식대", Description = "점심", Amount = decimal.Parse(amount) };
            Assert.Contains(reason, (await Assert.ThrowsAsync<InvalidOperationException>(() => hr.CreateHrExpenseAsync(request, "T", "E"))).Message);
        }
        Assert.Empty(db.Writes);
    }

    [Fact(DisplayName = "결함 50 1원 경비는 전처럼 저장됨 — 회계 화면 등록과 직원 신청")]
    public async Task ExpenseAmount_One_Saved()
    {
        var db = new ScriptDb(_ => null);
        await new FinanceService(db, Mock.Of<IAuditService>(), Mock.Of<INotificationService>())
            .CreateExpenseAsync(new CreateExpenseRequest { ExpenseDate = Day, Category = "식대", Description = "점심", Amount = 1m }, "T", "E");
        await new HrService(db).CreateHrExpenseAsync(new CreateHrExpenseRequest { RequestDate = Day, Category = "식대", Description = "점심", Amount = 1m }, "T", "E");
        Assert.Contains(db.Writes, w => w.Sql.Contains("INSERT INTO expenses", StringComparison.Ordinal));
        Assert.Contains(db.Writes, w => w.Sql.Contains("INSERT INTO hr_expense_requests", StringComparison.Ordinal));
    }

    [Theory(DisplayName = "결함 50 이미 올라와 있던 0원 이하 경비 — 승인은 회계 화면 · 결재함 모두 되돌리고 까닭을 알림, 반려는 됨")]
    [InlineData(0, 0)]
    [InlineData(-1_000, 0)]
    [InlineData(-1_000, 2_000)]
    public async Task ExpenseAmount_NotPositive_NotApproved(int amount, int vat)
    {
        Func<string, DataTable?> doc = sql => sql.Contains("AS PaymentMethod", StringComparison.Ordinal)
            ? Row(("ExpenseDate", Day), ("EmployeeId", "E"), ("Category", "식대"), ("Description", "점심"),
                ("Amount", (decimal)amount), ("VatAmount", (decimal)vat), ("PaymentMethod", "personal"))
            : ExpenseDoc(seq: 2)(sql);

        var finance = new ScriptDb(doc);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new FinanceService(finance, Mock.Of<IAuditService>(), Mock.Of<INotificationService>()).ApproveExpenseAsync("R", "T", "approved"));
        Assert.Contains("반려하고 금액을", ex.Message);
        Assert.Equal((0, 1), (finance.Commits, finance.Rollbacks));

        var approval = new ScriptDb(doc);
        Assert.Contains("반려하고 금액을", (await Assert.ThrowsAsync<InvalidOperationException>(() => Approve(approval, "BOSS"))).Message);
        Assert.Equal(0, approval.Commits);
        Assert.DoesNotContain(approval.Writes, w => w.Sql.Contains("journal", StringComparison.Ordinal));

        var rejected = new ScriptDb(doc);
        await new FinanceService(rejected, Mock.Of<IAuditService>(), Mock.Of<INotificationService>()).ApproveExpenseAsync("R", "T", "rejected", reason: "금액이 다릅니다");
        Assert.Equal(1, rejected.Commits);
    }
}
