using System.ComponentModel.DataAnnotations;

namespace HitPan.Application.DTOs.Approval;

// ── 현금출납장 ──

public class CashbookDto
{
    public string CashbookId { get; set; } = string.Empty;
    public DateTime TxDate { get; set; }
    public string TxType { get; set; } = string.Empty;
    public string? Category { get; set; }
    public string? PartnerId { get; set; }
    public string? PartnerName { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal IncomeAmount { get; set; }
    public decimal ExpenseAmount { get; set; }
    public decimal Balance { get; set; }
    public string PaymentMethod { get; set; } = string.Empty;
    public string? Memo { get; set; }

    /// <summary>무슨 돈인지(20261231 결함 48-나). 회계장부에 적힌 계정 이름이다. 장부에 없는 줄은 비어 있다.</summary>
    public string? MoneyName { get; set; }

    /// <summary>다른 곳에 이미 적힌 돈에 이은 줄이다. 제 분개가 없다.</summary>
    public bool Linked { get; set; }

    /// <summary>신용카드로 나간 줄이라 잔액은 카드 대금이 빠지는 날 준다(20261231). 앞서 적은 카드 줄은 아니다.</summary>
    public bool CardLater { get; set; }
}

/// <summary>현금출납장 「무슨 돈」의 고를 것 하나(20261231 결함 48-나).</summary>
public class CashbookAccountDto
{
    public string AccountCode { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string? Guide { get; set; }

    /// <summary>계정이 같은 두 줄을 가르는 표시(<see cref="CashbookMoneyKind"/>). 장부에는 적지 않는다.</summary>
    public string? Kind { get; set; }
}

/// <summary>미지급금으로 나가는 돈 둘. 장부의 계정은 같고 묻는 것만 다르다(20261231).</summary>
public static class CashbookMoneyKind
{
    public const string CardBill = "card_bill";
    public const string ExpenseRepaid = "expense_repaid";
}

public class CreateCashbookRequest
{
    public DateTime TxDate { get; set; }
    public string TxType { get; set; } = "income";
    public string? Category { get; set; }
    public string? PartnerId { get; set; }
    public string Description { get; set; } = string.Empty;

    [Range(0.01, double.MaxValue, ErrorMessage = "금액은 0보다 커야 합니다.")]
    public decimal Amount { get; set; }

    public string PaymentMethod { get; set; } = "cash";
    public string? Memo { get; set; }

    /// <summary>「무슨 돈」에서 고른 계정(20261231 결함 48-나). 비우면 「나중에 정함」 — 가수금 · 가지급금으로 적는다.</summary>
    public string? AccountCode { get; set; }

    // 20261229 결함 48 — 「이미 적힌 돈입니까」 물음의 답. 처음 등록할 때는 셋 다 비어 있다.
    /// <summary>[다른 돈] — 같은 날 같은 금액이 장부에 있어도 따로 적는다.</summary>
    public bool DifferentMoney { get; set; }

    /// <summary>[같은 돈] — 장부에 이미 적힌 것의 종류. 이 줄은 분개를 만들지 않고 거기에 잇는다.</summary>
    public string? SameDocType { get; set; }

    /// <summary>[같은 돈] — 장부에 이미 적힌 것의 번호.</summary>
    public string? SameDocId { get; set; }

    // 20261231 — 「갚은 직원 경비입니까」 · 「카드 대금입니까」 물음의 답
    /// <summary>「무슨 돈」에서 고른 줄의 표시(<see cref="CashbookMoneyKind"/>).</summary>
    public string? MoneyKind { get; set; }

    /// <summary>[고른 경비를 갚은 돈] — 갚은 경비의 번호. 남은 금액의 합이 금액과 같아야 하고, 경비마다 한 줄씩 미지급금으로 적는다. 하나만 고르면 일부만 갚아도 된다.</summary>
    public List<string>? RepaidExpenseIds { get; set; }

    /// <summary>[새로 쓴 돈] — 안 갚은 직원 경비가 있어도 고른 대로 적는다.</summary>
    public bool NewMoney { get; set; }

    /// <summary>[고르지 않고 적기] — 「직원에게 갚은 경비」를 골랐는데 목록에 없는 경비다.</summary>
    public bool WithoutPicking { get; set; }

    /// <summary>[카드 대금 아님] — 적요에 「카드」가 있어도 고른 비용으로 적는다.</summary>
    public bool NotCardBill { get; set; }
}

/// <summary>현금출납장 등록의 결과(20261229 결함 48). 저장했으면 번호가, 먼저 물어야 하면 후보가 들어 있다.</summary>
public class CashbookCreateResult
{
    public string? Id { get; set; }

    /// <summary>같은 날 · 같은 방향 · 같은 금액으로 이미 장부에 적힌 돈. 하나라도 있으면 저장하지 않은 것이다.</summary>
    public List<CashbookSameMoneyDto> Candidates { get; set; } = new();

    /// <summary>아직 안 갚은 직원 경비(20261231). 하나라도 있으면 저장하지 않은 것이다. 화면이 갚은 돈인지 묻는다.</summary>
    public List<CashbookUnpaidExpenseDto> UnpaidExpenses { get; set; } = new();

    /// <summary>카드 대금인지 먼저 물어야 해서 저장하지 않았다(20261231).</summary>
    public bool AskCardBill { get; set; }
}

/// <summary>직원이 제 돈으로 쓰고 아직 돌려받지 못한 경비 하나.</summary>
public class CashbookUnpaidExpenseDto
{
    public string ExpenseId { get; set; } = string.Empty;
    public DateTime ExpenseDate { get; set; }

    /// <summary>직원 이름. 「회계」 조회 권한이 없으면 비운다(권한 확인).</summary>
    public string? EmployeeName { get; set; }
    public string Description { get; set; } = string.Empty;

    /// <summary>아직 안 갚은 금액. 나눠 갚았으면 남은 금액이다.</summary>
    public decimal Amount { get; set; }

    /// <summary>아직 승인하지 않은 경비다.</summary>
    public bool Pending { get; set; }
}

/// <summary>이미 장부에 적힌 돈 하나.</summary>
public class CashbookSameMoneyDto
{
    /// <summary>collection · payment · expense · payroll · severance · cashbook(현금 ↔ 통장으로 옮긴 돈의 첫 줄)</summary>
    public string DocType { get; set; } = string.Empty;
    public string DocId { get; set; } = string.Empty;
    public DateTime TxDate { get; set; }
    public string? PartnerName { get; set; }
    /// <summary>경비와 옮긴 돈만 채운다. 급여 설명에는 직원 이름이 들어 있어 내주지 않는다(권한 확인).</summary>
    public string? Description { get; set; }
    public decimal Amount { get; set; }

    /// <summary>아직 승인하지 않은 경비다. 장부에는 승인할 때 적힌다(20261231 결함 48-나).</summary>
    public bool Pending { get; set; }
}

// ── 매입매출장 ──

public class PurchaseSalesLedgerDto
{
    public DateTime TxDate { get; set; }
    public string DocType { get; set; } = string.Empty;
    public string DocNo { get; set; } = string.Empty;
    public string PartnerName { get; set; } = string.Empty;
    public decimal SupplyAmount { get; set; }
    public decimal VatAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public string? Memo { get; set; }
}

// ── 부가세 신고자료 ──

public class VatSummaryDto
{
    public string Period { get; set; } = string.Empty;
    public decimal SalesSupply { get; set; }
    public decimal SalesVat { get; set; }
    public decimal PurchaseSupply { get; set; }
    public decimal PurchaseVat { get; set; }
    public decimal NetVat { get; set; }
    public int SalesCount { get; set; }
    public int PurchaseCount { get; set; }

    // 20261230 결함 84 — 공급가액 합계 = 과세 + 면세(영세는 과세 쪽에 세액 0). 매입세액 = 매입 전표의 세액 + 경비 부가세(접대비 뺌).
    public decimal SalesTaxableSupply { get; set; }
    public decimal SalesExemptSupply { get; set; }
    public decimal PurchaseTaxableSupply { get; set; }
    public decimal PurchaseExemptSupply { get; set; }
    public decimal PurchaseSlipVat { get; set; }
    public decimal ExpenseVat { get; set; }
    public int ExpenseVatCount { get; set; }
}

// ── 경비 ──

public class ExpenseDto : IApprovalRow
{
    public string ExpenseId { get; set; } = string.Empty;
    public DateTime ExpenseDate { get; set; }
    public string EmployeeId { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public decimal VatAmount { get; set; }
    public string PaymentMethod { get; set; } = string.Empty;
    /// <summary>옛 「영수증 있음」 표시. 파일이 있는지는 <see cref="HasReceipt"/> 가 말한다.</summary>
    public bool ReceiptYn { get; set; }
    /// <summary>영수증 파일이 실제로 있는가(20261230 결함 71).</summary>
    public bool HasReceipt { get; set; }
    /// <summary>한 단계라도 승인돼 영수증을 못 바꾸는가. 화면이 단추를 숨기는 데 쓰고, 막는 것은 <c>ExpenseReceiptService</c> 다.</summary>
    public bool ReceiptLocked { get; set; }
    /// <summary>어느 경비 표의 줄인가. <c>acc</c> = 회계 경비, <c>hr</c> = 직원 경비 신청.</summary>
    public string Source { get; set; } = string.Empty;
    /// <summary>보는 사람이 이 회계 경비를 등록한 본인인가. 본인은 대기일 때 영수증을 올리고 바꾼다.</summary>
    public bool IsRegistrant { get; set; }
    public string ApprovalStatus { get; set; } = string.Empty;
    public string? Memo { get; set; }
    /// <summary>대기 중인 결재 문서가 걸려 있는가. 참이면 대표가 아닌 사람은 결재관리에서 처리한다.</summary>
    public bool InApproval { get; set; }
    /// <inheritdoc/>
    public bool CanProcess { get; set; }
}

public class CreateExpenseRequest
{
    public DateTime ExpenseDate { get; set; }
    public string Category { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    [Range(0.01, double.MaxValue, ErrorMessage = "경비금액은 0보다 커야 합니다.")]
    public decimal Amount { get; set; }

    [Range(0, double.MaxValue, ErrorMessage = "부가세는 음수일 수 없습니다.")]
    public decimal VatAmount { get; set; }

    public string PaymentMethod { get; set; } = "card";
    public bool ReceiptYn { get; set; }   // 20261230 결함 71 — 파일이 없는데 「있음」으로 적던 기본값을 없앴다
    public string? Memo { get; set; }
}

// ── 정합성 검증 ──

public class DataIntegrityReport
{
    public DateTime CheckedAt { get; set; }
    public List<IntegrityItem> Items { get; set; } = new();
    public int TotalChecks { get; set; }
    public int PassCount { get; set; }
    public int FailCount { get; set; }
    public decimal Score { get; set; }
}

public class IntegrityItem
{
    public string Category { get; set; } = string.Empty;
    public string CheckName { get; set; } = string.Empty;
    public string Status { get; set; } = "OK";
    public string? Detail { get; set; }
}

/// <summary>결재는 끝났는데 업무에 안 이어진 옛 자료(20261229 결함 17).</summary>
public class ApprovalGapReport
{
    /// <summary>승인됐는데 회계장부에 없는 경비.</summary>
    public List<ApprovalGapExpense> Expenses { get; set; } = new();

    /// <summary>결재가 반려됐는데 이미 지급한 급여. 보이기만 한다.</summary>
    public List<ApprovalGapPayslip> Payslips { get; set; } = new();
}

public class ApprovalGapExpense
{
    public string ExpenseId { get; set; } = string.Empty;
    public DateTime ExpenseDate { get; set; }
    public string EmployeeName { get; set; } = string.Empty;
    public string? Category { get; set; }
    public string? Description { get; set; }
    public decimal Amount { get; set; }
}

public class ApprovalGapPayslip
{
    public int PayYear { get; set; }
    public int PayMonth { get; set; }
    public string EmployeeName { get; set; } = string.Empty;
}

/// <summary>경비 승인/반려 요청</summary>
public class ProcessExpenseRequest
{
    public string Action { get; set; } = "approved"; // approved, rejected

    /// <summary>반려 사유. 직원이 올린 경비면 신청자에게 보인다.</summary>
    public string? Reason { get; set; }
}

// ── 손익현황 ──

public class ProfitSummaryDto
{
    public string YearMonth { get; set; } = string.Empty;
    public string YearMonthLabel { get; set; } = string.Empty;
    public decimal SalesAmount { get; set; }
    public decimal PurchaseAmount { get; set; }
    public decimal ExpenseAmount { get; set; }
    /// <summary>급여 + 퇴직급여(20261230 결함 83). 회계장부에서 읽는다.</summary>
    public decimal PayrollAmount { get; set; }
    public decimal GrossProfit { get; set; }
    public decimal NetProfit { get; set; }
    public decimal ProfitRate { get; set; }
}

/// <summary>승인하거나 지급했는데 장부에 없어 손익에서 빠진 것(20261230 결함 83).</summary>
public class UnpostedSummaryDto
{
    public int Count { get; set; }
    /// <summary>「경비 2건」 같은 이름과 건수.</summary>
    public List<string> Sources { get; set; } = new();
    /// <summary>그해에 이전 프로그램에서 옮겨 온 경비가 있음. 장부에 옛 계정으로 적혀 손익에 안 들어간다. Count에는 안 센다.</summary>
    public bool HasMigratedExpense { get; set; }
}

// ── 대시보드 ──

/// <summary>대시보드 요약 데이터</summary>
public class DashboardSummaryDto
{
    // KPI 카드
    public decimal TodaySales { get; set; }
    public decimal MonthSales { get; set; }
    public decimal MonthPurchase { get; set; }
    public decimal UnpaidReceivable { get; set; }  // 미수금
    public decimal UnpaidPayable { get; set; }      // 미지급
    public int LowStockCount { get; set; }          // 안전재고 미달 품목 수
    public int PendingApprovalCount { get; set; }   // 결재 대기 건수

    // 월별 매출·매입 추이 (최근 6개월)
    public List<MonthlyTrendItem> MonthlyTrend { get; set; } = new();

    // 거래처 매출 TOP 5
    public List<PartnerRankItem> TopPartners { get; set; } = new();

    // 최근 거래 5건
    public List<RecentTransactionItem> RecentTransactions { get; set; } = new();

    // 안전재고 미달 품목 목록 (최대 10건)
    public List<LowStockItem> LowStockItems { get; set; } = new();
}

public class MonthlyTrendItem
{
    public string YearMonth { get; set; } = string.Empty;  // "2026-04"
    public string Label { get; set; } = string.Empty;       // "4월"
    public decimal SalesAmount { get; set; }
    public decimal PurchaseAmount { get; set; }
}

public class PartnerRankItem
{
    public string PartnerName { get; set; } = string.Empty;
    public decimal TotalAmount { get; set; }
    public int OrderCount { get; set; }
}

public class RecentTransactionItem
{
    public DateTime TxDate { get; set; }
    public string DocType { get; set; } = string.Empty;  // "판매", "매입", "수금"
    public string DocNo { get; set; } = string.Empty;
    public string PartnerName { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Status { get; set; } = string.Empty;
}

public class LowStockItem
{
    public string ItemName { get; set; } = string.Empty;
    public string Spec { get; set; } = string.Empty;
    public decimal CurrentQty { get; set; }
    public decimal SafetyStock { get; set; }
}

// ── 계정과목 ──

public class AccountDto
{
    public string AccountCode { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
    public string AccountType { get; set; } = string.Empty;
    public string? ParentCode { get; set; }
    public bool IsActive { get; set; }
    public int SortOrder { get; set; }
}

public class CreateAccountRequest
{
    public string AccountCode { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
    public string AccountType { get; set; } = "asset";
    public string? ParentCode { get; set; }
    public int SortOrder { get; set; }
}

public class UpdateAccountRequest
{
    public string AccountName { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
}

/// <summary>
/// 🔴 20260827작4 — <b>합계잔액시산표</b> 한 줄(계정 하나).
/// </summary>
/// <remarks>
/// <para>
/// <b>시산표(試算表)</b> = 모든 계정의 차변·대변을 모아 <b>좌우 합계가 맞는지 검산</b>하는 표.
/// 복식부기는 차변합 = 대변합 이 항상 성립해야 하고, 안 맞으면 장부가 틀렸다는 뜻이다.
/// 경리가 <b>월마감 직전에 반드시 보는 화면</b>이다.
/// </para>
/// <para>
/// 사장님 오더: <i>"매입매출, 그밖에 모든 돈의 흐름을 한번에, 전체 돈 숫자가 모이는 곳"</i>
/// ⇒ 그게 바로 이 시산표다.
/// </para>
/// </remarks>
public class TrialBalanceRowDto
{
    public string AccountCode { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;

    /// <summary>asset(자산)·liability(부채)·equity(자본)·revenue(수익)·expense(비용).</summary>
    public string AccountType { get; set; } = string.Empty;

    /// <summary>기간 내 차변 합계.</summary>
    public decimal DebitTotal { get; set; }

    /// <summary>기간 내 대변 합계.</summary>
    public decimal CreditTotal { get; set; }

    /// <summary>
    /// 잔액. <b>계정 성격에 따라 방향이 다르다</b> —
    /// 자산·비용은 차변이 늘면 +, 부채·자본·수익은 대변이 늘면 +.
    /// 서버가 계산해서 내려보낸다(화면이 회계 규칙을 다시 알 필요 없게).
    /// </summary>
    public decimal Balance { get; set; }
}

/// <summary>
/// 🔴 20260827작4 — 시산표 전체(줄 + 검산 결과).
/// </summary>
public class TrialBalanceDto
{
    public List<TrialBalanceRowDto> Rows { get; set; } = new();

    /// <summary>전체 차변 합계.</summary>
    public decimal TotalDebit { get; set; }

    /// <summary>전체 대변 합계.</summary>
    public decimal TotalCredit { get; set; }

    /// <summary>
    /// 🔴 <b>검산 통과 여부.</b> 차변합 == 대변합 이면 true.
    /// 화면이 직접 빼서 비교하지 않는다 — 서버가 판정한 값을 그대로 쓴다.
    /// </summary>
    public bool IsBalanced { get; set; }

    /// <summary>
    /// 승인하거나 지급했는데 장부에 없는 업무의 건수(20261230 결함 85). 0이면 화면이 안내를 안 보인다.
    /// </summary>
    public int UnpostedCount { get; set; }

    /// <summary>그 업무의 이름과 건수(화면 안내문용).</summary>
    public List<string> UnpostedSources { get; set; } = new();

    /// <summary>위 건수를 못 읽었음. 0건과 가른다.</summary>
    public bool UnpostedCheckFailed { get; set; }
}
