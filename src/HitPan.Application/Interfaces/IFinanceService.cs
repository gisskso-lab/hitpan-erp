using HitPan.Application.DTOs.Approval;

namespace HitPan.Application.Interfaces;

/// <summary>경리·세무 통합 서비스</summary>
public interface IFinanceService
{
    // 현금출납장
    Task<List<CashbookDto>> GetCashbookAsync(string tenantId, DateTime? from, DateTime? to, CancellationToken ct = default);
    Task<List<CashbookAccountDto>> GetCashbookAccountsAsync(string tenantId, string txType, string? method, CancellationToken ct = default);
    Task<CashbookCreateResult> CreateCashbookAsync(CreateCashbookRequest req, string tenantId, string userId, CancellationToken ct = default);
    Task DeleteCashbookAsync(string id, string tenantId, CancellationToken ct = default);

    // 매입매출장
    Task<List<PurchaseSalesLedgerDto>> GetPurchaseSalesLedgerAsync(string tenantId, DateTime? from, DateTime? to, CancellationToken ct = default);

    // 부가세 신고자료
    Task<VatSummaryDto> GetVatSummaryAsync(string tenantId, int year, int half, CancellationToken ct = default);

    // 경비
    Task<List<ExpenseDto>> GetExpensesAsync(string tenantId, DateTime? from, DateTime? to, CancellationToken ct = default);
    // 헌법 #19 정합 — limit 추가 시그니처 (5/26 진범 #4·#7 봉합)
    Task<List<ExpenseDto>> GetExpensesAsync(string tenantId, DateTime? from, DateTime? to, int limit, CancellationToken ct = default,
        string? viewerEmployeeId = null, string? viewerUserId = null);
    Task<string> CreateExpenseAsync(CreateExpenseRequest req, string tenantId, string userId, CancellationToken ct = default);
    Task ApproveExpenseAsync(string expenseId, string tenantId, string action, CancellationToken ct = default,
        string? actorEmployeeId = null, string? actorName = null, string? reason = null, string? actorUserId = null);

    /// <summary>결재는 끝났는데 업무에 안 이어진 옛 자료 목록.</summary>
    Task<ApprovalGapReport> GetApprovalGapsAsync(string tenantId, CancellationToken ct = default);

    /// <summary>승인됐는데 장부에 없는 경비 한 건을 회계장부에 적는다.</summary>
    Task PostApprovedExpenseAsync(string expenseId, string tenantId, string? actorEmployeeId, CancellationToken ct = default);

    // 손익현황
    Task<List<ProfitSummaryDto>> GetProfitAsync(string tenantId, int year, CancellationToken ct = default);

    /// <summary>그해에 승인하거나 지급했는데 장부에 없어 손익에서 빠진 것의 건수.</summary>
    Task<UnpostedSummaryDto> GetProfitUnpostedAsync(string tenantId, int year, CancellationToken ct = default);

    // 정합성 검증
    Task<DataIntegrityReport> CheckIntegrityAsync(string tenantId, CancellationToken ct = default);

    // 대시보드
    Task<DashboardSummaryDto> GetDashboardAsync(string tenantId, CancellationToken ct = default);

    // 🔴 회계장부 — 합계잔액시산표 (20260827작4)
    //   사장님: "전체 돈 숫자가 모이는 곳". 읽기 전용(헌법 #3 — 원장은 INSERT ONLY).
    Task<TrialBalanceDto> GetTrialBalanceAsync(
        string tenantId, DateTime? from = null, DateTime? to = null, CancellationToken ct = default);

    // 계정과목
    Task<List<AccountDto>> GetAccountsAsync(string tenantId, CancellationToken ct = default);
    Task<string> CreateAccountAsync(string tenantId, CreateAccountRequest req, CancellationToken ct = default);
    Task UpdateAccountAsync(string tenantId, string accountCode, UpdateAccountRequest req, CancellationToken ct = default);
    Task DeleteAccountAsync(string tenantId, string accountCode, CancellationToken ct = default);
}
