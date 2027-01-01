using System.Data;
using Dapper;

namespace HitPan.Application.Services;

/// <summary>경비가 적혀 있는 표.</summary>
public enum ExpenseSource
{
    /// <summary>회계 화면에서 적은 경비(<c>expenses</c>).</summary>
    Finance,

    /// <summary>직원이 올린 경비 신청(<c>hr_expense_requests</c>).</summary>
    EmployeeRequest,
}

/// <summary>
/// 승인된 경비 한 건을 회계장부에 적는다(20261229 결함 50). 회계 화면 승인과 결재함 승인이 같은 이 함수를 부른다.
/// </summary>
public static class ExpenseJournalPoster
{
    /// <summary>경비 한 건의 분개를 적는다. 이미 적혔으면 아무 일도 하지 않고 false.</summary>
    /// <remarks>
    /// 승인 상태로 바꾸는 거래 안에서, 상태를 바꾼 <b>뒤에</b> 부른다. 적다가 실패하면 상태까지 되돌아간다.
    /// 직원 신청 표에는 부가세 · 결제수단 칸이 없어, 전액을 비용으로 하고 개인 돈(미지급금)으로 본다.
    /// </remarks>
    /// <exception cref="InvalidOperationException">경비가 없거나, 금액이 0원 이하이거나, 지출한 달이 마감됐거나, 차변과 대변이 다르다.</exception>
    public static async Task<bool> PostExpenseAsync(
        IDbConnection db, IDbTransaction tx, string tenantId, ExpenseSource source, string expenseId,
        string? actorId, CancellationToken ct)
    {
        var already = await db.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM journal_entries WHERE tenant_id = @TenantId AND source_type = 'expense' AND source_id = @Id",
            new { TenantId = tenantId, Id = expenseId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        if (already > 0) return false;

        var sql = source == ExpenseSource.Finance
            ? """
              SELECT expense_date AS ExpenseDate, employee_id AS EmployeeId, category AS Category, description AS Description,
                     amount AS Amount, vat_amount AS VatAmount, payment_method AS PaymentMethod
                FROM expenses
               WHERE tenant_id = @TenantId AND expense_id = @Id AND is_active = 1
              """
            : """
              SELECT request_date AS ExpenseDate, employee_id AS EmployeeId, category AS Category, description AS Description,
                     amount AS Amount, 0.00 AS VatAmount, 'personal' AS PaymentMethod
                FROM hr_expense_requests
               WHERE tenant_id = @TenantId AND request_id = @Id
              """;

        var row = await db.QueryFirstOrDefaultAsync<ExpenseRow>(new CommandDefinition(
            sql, new { TenantId = tenantId, Id = expenseId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false)
            ?? throw new InvalidOperationException("경비를 찾을 수 없습니다.");

        // 승인 거래 안에서 부르므로 여기서 멈추면 승인도 되돌아간다. 이 검사가 생기기 전에 올라온 경비가 여기 걸린다.
        if (InvalidAmountReason(row.Amount, row.VatAmount) is { } reason)
            throw new InvalidOperationException($"{reason} 이 경비는 회계장부에 적을 수 없어 승인되지 않습니다. 반려하고 금액을 바르게 적어 새로 올려 주세요.");

        await AutoJournalHelper.RecordExpenseAsync(
            db, tx, tenantId, expenseId, row.ExpenseDate, row.Amount, row.VatAmount,
            ResolveExpenseAccount(row.Category), row.PaymentMethod,
            string.IsNullOrWhiteSpace(actorId) ? row.EmployeeId : actorId,
            row.Description, ct).ConfigureAwait(false);
        return true;
    }

    /// <summary>경비로 받을 수 없는 금액이면 그 까닭, 괜찮으면 null. 저장과 승인이 같이 쓴다(20261229 결함 50).</summary>
    public static string? InvalidAmountReason(decimal amount, decimal vatAmount)
    {
        // 장부 칸이 소수 둘째 자리까지라 그보다 작은 값은 0원으로 적힌다.
        if (decimal.Round(amount, 2) <= 0m) return "경비 금액은 0원보다 커야 합니다.";
        return vatAmount < 0m ? "부가세는 0원보다 작을 수 없습니다." : null;
    }

    /// <summary>경비 분류(한글) → 계정과목. 모르는 분류는 추측하지 않고 잡비로 보낸다.</summary>
    public static string ResolveExpenseAccount(string? category) => category switch
    {
        "교통비" => AutoJournalHelper.TravelExpense,
        "식대" => AutoJournalHelper.WelfareExpense,
        "소모품비" => AutoJournalHelper.SuppliesExpense,
        "접대비" => AutoJournalHelper.EntertainmentExpense,
        "통신비" => AutoJournalHelper.CommunicationExpense,
        _ => AutoJournalHelper.MiscExpense,
    };

    private sealed class ExpenseRow
    {
        public DateTime ExpenseDate { get; set; }
        public string? EmployeeId { get; set; }
        public string? Category { get; set; }
        public string? Description { get; set; }
        public decimal Amount { get; set; }
        public decimal VatAmount { get; set; }
        public string? PaymentMethod { get; set; }
    }
}
