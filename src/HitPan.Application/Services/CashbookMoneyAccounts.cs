using System.Data;
using Dapper;
using HitPan.Application.DTOs.Approval;

namespace HitPan.Application.Services;

/// <summary>
/// 현금출납장 「무슨 돈」에서 고를 수 있는 계정(20261231 결함 48-나).
/// 화면에 보일 목록과 저장할 때의 검사가 모두 <see cref="ReadAsync"/> 로 읽고 <see cref="WhyNot"/> 으로 정한다. 규칙을 두 곳에 적지 않는다.
/// </summary>
internal static class CashbookMoneyAccounts
{
    /// <summary>계정 하나. <see cref="CountsAsExpense"/> 는 손익의 「경비」가 세는 계정인지다.</summary>
    internal sealed class Account
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public bool CountsAsExpense { get; set; }
    }

    /// <summary>자주 쓰는 것을 위에 둔다. 나머지는 계정과목 화면의 차례다.</summary>
    private static readonly string[] Front =
    {
        AutoJournalHelper.AccountsPayableOther, AutoJournalHelper.Cash, AutoJournalHelper.BankDeposit, AutoJournalHelper.WithholdingPayable,
        AutoJournalHelper.VatPayable, AutoJournalHelper.TemporaryPaymentAsset, AutoJournalHelper.TemporaryReceiptLiability, Rent,
    };

    private const string Rent = "83100";           // 지급임차료
    private const string Depreciation = "81900";   // 감가상각비

    /// <summary>회사의 계정을 읽는다. <paramref name="code"/> 를 주면 그것 하나만.</summary>
    internal static async Task<List<Account>> ReadAsync(
        IDbConnection db, IDbTransaction? tx, string tenantId, string? code, CancellationToken ct)
    {
        var rows = (await db.QueryAsync<Account>(new CommandDefinition(
            $"""
            SELECT a.account_code AS Code, a.account_name AS Name, a.account_type AS Type, a.is_active AS IsActive,
                   {FinanceService.ProfitExpenseSql("a.account_code", "a.account_type")} AS CountsAsExpense
              FROM accounts a
             WHERE a.tenant_id = @TenantId AND (@Code IS NULL OR a.account_code = @Code)
             ORDER BY a.sort_order, a.account_code
            """,
            new { TenantId = tenantId, Code = code }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false)).ToList();
        return rows.OrderBy(a => Array.IndexOf(Front, a.Code) is var at && at >= 0 ? at : Front.Length).ToList();
    }

    /// <summary>고를 수 없으면 그 까닭, 고를 수 있으면 null.</summary>
    internal static string? WhyNot(Account? account, bool isIncome, string? method)
    {
        if (account is null) return "계정과목에 없는 항목입니다. 「무슨 돈」을 다시 골라 주세요.";
        if (!account.IsActive) return "꺼 둔 계정과목은 고를 수 없습니다. 「무슨 돈」을 다시 골라 주세요.";
        // 네 자리 계정은 옛 프로그램에서 옮겨 온 것이라 종류가 추정한 값이다.
        if (account.Code.Length != 5 || !account.Code.All(char.IsAsciiDigit))
            return "옛 프로그램에서 옮겨 온 계정과목은 고를 수 없습니다. 「무슨 돈」을 다시 골라 주세요.";

        // 양쪽이 같은 계정이면 장부에서 아무것도 움직이지 않는다.
        if (account.Code == AutoJournalHelper.ResolveCashbookAccount(isIncome, method))
            return account.Code == AutoJournalHelper.AccountsPayableOther
                ? "신용카드로 낸 돈은 이미 미지급금으로 적힙니다. 결제수단이나 「무슨 돈」을 다시 골라 주세요."
                : "결제수단과 「무슨 돈」이 같습니다. 둘 중 하나를 바꿔 주세요.";

        switch (account.Code)
        {
            case AutoJournalHelper.Cash or AutoJournalHelper.BankDeposit:
                return Same(method, "cash") || Same(method, "bank_transfer")
                    ? null
                    : "현금과 통장 사이에 옮긴 돈은 결제수단을 현금이나 계좌이체로 골라 주세요.";
            case AutoJournalHelper.AccountsReceivable or AutoJournalHelper.AccountsPayable:
                return "업체에서 받은 돈은 수금, 업체에 준 돈은 지급 화면에 적어 주세요.";
            case AutoJournalHelper.VatReceivable:
                return "부가세를 돌려받을 지출은 경비 화면에 적어 주세요.";
            case AutoJournalHelper.PurchaseCost or AutoJournalHelper.RawMaterials or AutoJournalHelper.FinishedGoods
                or AutoJournalHelper.WorkInProcess or AutoJournalHelper.InventoryShortageLoss:
                return "물건을 산 돈은 매입과 지급 화면에 적어 주세요. 재고에 쓰는 계정은 여기서 고를 수 없습니다.";
            case AutoJournalHelper.SalaryExpense or AutoJournalHelper.SeveranceExpense:
                return "급여와 퇴직금은 급여 화면에 적어 주세요.";
            case Depreciation:
                return "감가상각비는 돈이 나가는 것이 아니라서 여기서 고를 수 없습니다.";
        }

        if (account.CountsAsExpense) return null;
        // 80000번대는 비용 자리다. 종류가 비용이 아니면 손익에 안 잡혀 장부와 갈린다.
        if (account.Code[0] != '8' && (Same(account.Type, "asset") || Same(account.Type, "liability") || Same(account.Type, "equity")))
            return null;
        return Same(account.Type, "revenue")
            ? "판매한 돈은 거래명세서와 수금 화면에 적어 주세요. 그 밖에 들어온 돈은 「나중에 정함」으로 적어 주세요."
            : "손익의 경비에 들어가지 않는 계정이라 고를 수 없습니다. 「무슨 돈」을 다시 골라 주세요.";
    }

    /// <summary>계정 하나가 화면에서 몇 줄인가. 미지급금으로 나가는 돈은 카드 대금과 직원 경비 둘로 보인다(20261231). 적히는 계정은 같다.</summary>
    internal static string?[] KindsOf(string code, bool isIncome) => code == AutoJournalHelper.AccountsPayableOther && !isIncome
        ? new[] { CashbookMoneyKind.ExpenseRepaid, CashbookMoneyKind.CardBill }
        : new string?[] { null };

    /// <summary>화면에 보일 이름. 괄호 안은 고객이 쓰는 계정 이름 그대로다.</summary>
    internal static string LabelOf(Account account, bool isIncome, string? kind = null) => account.Code switch
    {
        AutoJournalHelper.AccountsPayableOther when kind == CashbookMoneyKind.CardBill => $"카드 대금({account.Name})",
        AutoJournalHelper.AccountsPayableOther when kind == CashbookMoneyKind.ExpenseRepaid => $"직원에게 갚은 경비({account.Name})",
        AutoJournalHelper.Cash => isIncome ? $"통장에 넣은 현금({account.Name})" : $"통장에서 찾은 현금({account.Name})",
        AutoJournalHelper.BankDeposit => isIncome ? $"통장에서 찾은 돈({account.Name})" : $"통장에 넣은 돈({account.Name})",
        AutoJournalHelper.AccountsPayableOther => $"카드 대금 · 직원에게 갚은 경비({account.Name})",
        AutoJournalHelper.WithholdingPayable => $"급여에서 뗀 세금 · 보험료({account.Name})",
        AutoJournalHelper.VatPayable => "부가세 내거나 돌려받은 돈",
        AutoJournalHelper.TemporaryPaymentAsset => $"먼저 내준 돈({account.Name})",
        AutoJournalHelper.TemporaryReceiptLiability => $"먼저 받은 돈({account.Name})",
        Rent => $"월세({account.Name})",
        _ => account.Name,
    };

    /// <summary>골랐을 때 아래에 보일 안내. 없으면 null.</summary>
    /// <param name="oldCardPaid">앞서 카드로 낸 지급이 최근 석 달 안에 있다. 그 돈은 이미 통장에서 빠진 것으로 적혀 있다.</param>
    internal static string? GuideOf(string code, string? kind = null, bool oldCardPaid = false) => code == AutoJournalHelper.VatPayable
        ? "부가세 신고로 내거나 돌려받은 금액을 적어 주세요. 가산세는 줄을 나눠 「세금과공과」로 적어 주세요."
        : kind == CashbookMoneyKind.CardBill && oldCardPaid
            ? "이 판을 설치하기 전에 카드로 낸 지급은 이미 통장에서 빠진 것으로 적혀 있습니다. 그 금액은 빼고 적어 주세요."
            : null;

    private static bool Same(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
