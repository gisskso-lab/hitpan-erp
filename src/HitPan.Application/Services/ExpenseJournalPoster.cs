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
    /// <exception cref="InvalidOperationException">경비가 없거나, 지출한 달이 마감됐거나, 차변과 대변이 다르다.</exception>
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

        if (row.Amount + row.VatAmount == 0m) return false;   // 0원 줄은 장부에 적을 수 없다

        await AutoJournalHelper.RecordExpenseAsync(
            db, tx, tenantId, expenseId, row.ExpenseDate, row.Amount, row.VatAmount,
            ResolveExpenseAccount(row.Category), row.PaymentMethod,
            string.IsNullOrWhiteSpace(actorId) ? row.EmployeeId : actorId,
            row.Description, ct).ConfigureAwait(false);
        return true;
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
