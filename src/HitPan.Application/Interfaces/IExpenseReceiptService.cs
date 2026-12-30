using HitPan.Application.DTOs.Employee;

namespace HitPan.Application.Interfaces;

/// <summary>20261230 결함 71 — 경비 영수증. 파일은 이 회사의 DB 에만 둔다.</summary>
/// <remarks>경비나 영수증이 없으면 <see cref="KeyNotFoundException"/>, 볼 수 없는 사람이면 <see cref="UnauthorizedAccessException"/>.</remarks>
public interface IExpenseReceiptService
{
    /// <summary>올린다. 이미 있으면 바꾼다. 「대기」인 경비만 된다.</summary>
    Task SaveAsync(string tenantId, string source, string expenseId, ExpenseReceiptActor actor, string fileName, byte[] content, CancellationToken ct = default);

    Task<ExpenseReceiptFile> GetAsync(string tenantId, string source, string expenseId, ExpenseReceiptActor viewer, CancellationToken ct = default);

    Task DeleteAsync(string tenantId, string source, string expenseId, ExpenseReceiptActor actor, CancellationToken ct = default);
}
