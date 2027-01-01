namespace HitPan.Web.Models;

// ── 현금출납장 ──
public class CashbookModel
{
    public string CashbookId { get; set; } = string.Empty;
    public DateTime TxDate { get; set; }
    public string TxType { get; set; } = string.Empty;
    public string? Category { get; set; }
    public string? PartnerName { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal IncomeAmount { get; set; }
    public decimal ExpenseAmount { get; set; }
    public decimal Balance { get; set; }
    public string PaymentMethod { get; set; } = string.Empty;
    public string? Memo { get; set; }
    public string? MoneyName { get; set; }
    public bool Linked { get; set; }

    /// <summary>「무슨 돈」 칸(20261231 결함 48-나). 이은 줄은 다른 곳에 적힌 돈이고, 장부에 없는 옛 줄은 비운다.</summary>
    public string MoneyText => (Linked ? "이미 적힌 돈" : MoneyName ?? "") + (CardLater ? " (카드 · 결제일에 빠짐)" : "");

    /// <summary>신용카드로 나간 줄이라 잔액은 카드 대금이 빠지는 날 준다(20261231).</summary>
    public bool CardLater { get; set; }
}

/// <summary>현금출납장 「무슨 돈」의 고를 것 하나(20261231 결함 48-나).</summary>
public class CashbookAccountModel
{
    public string AccountCode { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string? Guide { get; set; }

    /// <summary>계정이 같은 두 줄(카드 대금 · 직원에게 갚은 경비)을 가르는 표시(20261231).</summary>
    public string? Kind { get; set; }

    /// <summary>고르는 칸의 값. 계정만으로는 두 줄이 갈리지 않는다.</summary>
    public string Key => Kind is null ? AccountCode : $"{AccountCode}:{Kind}";
}

/// <summary>미지급금으로 나가는 돈 둘의 표시. 서버와 같은 글자다.</summary>
public static class CashbookMoneyKinds
{
    public const string CardBill = "card_bill";
    public const string ExpenseRepaid = "expense_repaid";
}

public class CreateCashbookModel
{
    public DateTime TxDate { get; set; } = DateTime.Today;
    public string TxType { get; set; } = "income";
    public string? Category { get; set; }
    public string? PartnerId { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string PaymentMethod { get; set; } = "cash";
    public string? Memo { get; set; }

    /// <summary>「무슨 돈」에서 고른 계정. 비우면 「나중에 정함」(20261231 결함 48-나).</summary>
    public string AccountCode { get; set; } = "";

    // 20261229 결함 48 — 「이미 적힌 돈입니까」 물음의 답
    public bool DifferentMoney { get; set; }
    public string? SameDocType { get; set; }
    public string? SameDocId { get; set; }

    // 20261231 — 「갚은 직원 경비입니까」 · 「카드 대금입니까」 물음의 답
    public string? MoneyKind { get; set; }
    public List<string>? RepaidExpenseIds { get; set; }
    public bool NewMoney { get; set; }
    public bool WithoutPicking { get; set; }
    public bool NotCardBill { get; set; }

    /// <summary>앞서 답한 것을 모두 지운다. 새로 [등록]을 누를 때마다 처음부터 묻는다.</summary>
    public void ClearAnswers()
    {
        DifferentMoney = NewMoney = WithoutPicking = NotCardBill = false;
        SameDocType = SameDocId = null;
        RepaidExpenseIds = null;
    }
}

/// <summary>아직 안 갚은 직원 경비 하나(20261231).</summary>
public class CashbookUnpaidExpenseModel
{
    public string ExpenseId { get; set; } = string.Empty;
    public DateTime ExpenseDate { get; set; }
    public string? EmployeeName { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public bool Pending { get; set; }

    /// <summary>화면에 보일 한 줄. 예: 11/5 홍길동 · 택시 50,000원</summary>
    public string Label => $"{ExpenseDate.Month}/{ExpenseDate.Day} {(string.IsNullOrEmpty(EmployeeName) ? "" : EmployeeName + " · ")}{Description} {Amount:N0}원{(Pending ? " (승인 대기)" : "")}";
}

/// <summary>등록하기 전에 서버가 묻는 것(20261231). 둘 다 비어 있으면 묻는 것이 없다.</summary>
public class CashbookQuestionModel
{
    public List<CashbookUnpaidExpenseModel> UnpaidExpenses { get; set; } = new();
    public bool AskCardBill { get; set; }
    public bool Any => AskCardBill || UnpaidExpenses.Count > 0;

    /// <summary>
    /// 고른 경비와 적은 금액을 견줘 단추를 누를 수 있는지, 단추에 적을 글, 아래에 보일 안내를 정한다. 서버도 같은 규칙으로 다시 본다.
    /// 하나만 골랐으면 일부만 갚아도 된다. 여러 건은 합이 같아야 한다.
    /// </summary>
    public (bool CanSave, string Button, string? Note) RepaidChoice(IReadOnlyCollection<string> picked, decimal amount)
    {
        const string whole = "고른 경비를 갚은 돈";
        var sum = UnpaidExpenses.Where(u => picked.Contains(u.ExpenseId)).Sum(u => u.Amount);
        if (picked.Count == 0) return (false, whole, null);
        if (sum == amount) return (true, whole, null);
        if (sum < amount) return (false, whole, "고른 경비의 합이 적은 금액보다 작습니다. 갚은 경비를 모두 골랐는지, 금액이 맞는지 확인해 주세요.");
        return picked.Count == 1
            ? (true, "이 경비의 일부를 갚은 돈", $"갚은 뒤 이 경비에 남는 금액 {sum - amount:N0}원")
            : (false, whole, "여러 경비의 일부만 갚았으면 경비마다 나눠 적어 주세요.");
    }
}

/// <summary>같은 날 같은 금액으로 이미 회계장부에 적힌 돈(20261229 결함 48).</summary>
public class CashbookSameMoneyModel
{
    public string DocType { get; set; } = string.Empty;
    public string DocId { get; set; } = string.Empty;
    public DateTime TxDate { get; set; }
    public string? PartnerName { get; set; }
    public string? Description { get; set; }
    public decimal Amount { get; set; }

    /// <summary>아직 승인하지 않은 경비(20261231 결함 48-나)</summary>
    public bool Pending { get; set; }

    /// <summary>화면에 보일 한 줄. 예: 9/3 가나상사 수금 100,000</summary>
    public string Label
    {
        get
        {
            var kind = DocType switch { "collection" => "수금", "payment" => "지급", "expense" => "경비", "payroll" => "급여", "severance" => "퇴직금", "cashbook" => "현금 · 통장 옮긴 돈", _ => "거래" };
            var who = PartnerName ?? "";
            if (DocType == "cashbook" || (who.Length == 0 && DocType == "expense"))
            {
                // 거래처가 없는 경비는 장부에 적힌 내용(「경비 자동기표: 내용」)으로 가린다
                var text = Description ?? "";
                var at = text.IndexOf(": ", StringComparison.Ordinal);
                if (at >= 0) who = text[(at + 2)..];
            }
            return $"{TxDate.Month}/{TxDate.Day} {(who.Length == 0 ? "" : who + " ")}{kind} {Amount:N0}{(Pending ? " (승인 대기)" : "")}";
        }
    }
}

// ── 매입매출장 ──
public class PurchaseSalesLedgerModel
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

// ── 부가세 ──
public class VatSummaryModel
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
public class ExpenseModel
{
    public string ExpenseId { get; set; } = string.Empty;
    public DateTime ExpenseDate { get; set; }
    public string EmployeeName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public decimal VatAmount { get; set; }
    public string PaymentMethod { get; set; } = string.Empty;
    /// <summary>결제수단 글. 등록 칸에서 고르는 글과 같다.</summary>
    public string PaymentMethodText => PaymentMethod switch
    {
        "card" => "법인 신용카드",
        "bank_transfer" => "계좌이체 · 체크카드",
        "cash" => "현금",
        "personal" => "개인카드",
        _ => PaymentMethod
    };
    /// <summary>옛 「영수증 있음」 표시.</summary>
    public bool ReceiptYn { get; set; }
    /// <summary>영수증 파일이 실제로 있는가.</summary>
    public bool HasReceipt { get; set; }
    /// <summary>한 단계라도 승인돼 영수증을 못 바꾸는가(서버가 내려준다).</summary>
    public bool ReceiptLocked { get; set; }
    /// <summary>acc = 회계 경비, hr = 직원 경비 신청.</summary>
    public string Source { get; set; } = string.Empty;
    /// <summary>이 회계 경비를 등록한 본인인가(서버가 내려준다).</summary>
    public bool IsRegistrant { get; set; }
    public string ApprovalStatus { get; set; } = string.Empty;
    public string? Memo { get; set; }
    /// <summary>대기 중인 결재 문서가 걸려 있는가(서버가 내려준다).</summary>
    public bool InApproval { get; set; }
    /// <summary>결재 중이어도 이 화면에서 처리할 수 있는가(서버가 내려준다).</summary>
    public bool CanProcess { get; set; }

    /// <summary>승인 · 반려 단추 대신 「결재 중」으로 보일 줄인가. 대표에게는 단추를 그대로 보인다. 막는 것은 서버다.</summary>
    /// <param name="isOwner">서버가 내려준 <see cref="CanProcess"/>.</param>
    public bool ShowInApproval(bool isOwner) => ApprovalStatus == "pending" && InApproval && !isOwner;
}

public class CreateExpenseModel
{
    public DateTime ExpenseDate { get; set; } = DateTime.Today;
    public string Category { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public decimal VatAmount { get; set; }
    public string PaymentMethod { get; set; } = "card";
    public bool ReceiptYn { get; set; }
    public string? Memo { get; set; }
}

// ── 손익 ──
public class ProfitSummaryModel
{
    public string YearMonth { get; set; } = string.Empty;
    public string YearMonthLabel { get; set; } = string.Empty;
    public decimal SalesAmount { get; set; }
    public decimal PurchaseAmount { get; set; }
    public decimal ExpenseAmount { get; set; }
    /// <summary>급여 + 퇴직급여(20261230 결함 83).</summary>
    public decimal PayrollAmount { get; set; }
    public decimal GrossProfit { get; set; }
    public decimal NetProfit { get; set; }
    public decimal ProfitRate { get; set; }
}

/// <summary>장부에 없어 손익에서 빠진 것의 건수와 이름(20261230 결함 83).</summary>
public class UnpostedSummaryModel
{
    public int Count { get; set; }
    public List<string> Sources { get; set; } = new();
    /// <summary>그해에 이전 프로그램에서 옮겨 온 경비가 있음(손익에 안 들어간다).</summary>
    public bool HasMigratedExpense { get; set; }
}

// ── 계정과목 ──
/// <summary>
/// 🔴 20260827작4 — <b>합계잔액시산표</b> 한 줄. 서버 <c>TrialBalanceRowDto</c> 와 짝.
/// </summary>
public class TrialBalanceRowModel
{
    public string AccountCode { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
    public string AccountType { get; set; } = string.Empty;
    public decimal DebitTotal { get; set; }
    public decimal CreditTotal { get; set; }
    public decimal Balance { get; set; }

    /// <summary>화면 표기용 한글 이름. <see cref="AccountModel.AccountTypeLabel"/> 와 같은 규칙.</summary>
    public string AccountTypeLabel => AccountType switch
    {
        "asset" => "자산",
        "liability" => "부채",
        "equity" => "자본",
        "revenue" => "수익",
        "expense" => "비용",
        _ => "미분류"
    };
}

/// <summary>
/// 🔴 20260827작4 — 시산표 전체. 사장님 <i>"전체 돈 숫자가 모이는 곳"</i>.
/// </summary>
public class TrialBalanceModel
{
    public List<TrialBalanceRowModel> Rows { get; set; } = new();
    public decimal TotalDebit { get; set; }
    public decimal TotalCredit { get; set; }

    /// <summary>차변합 == 대변합. <b>서버가 판정한 값</b>을 그대로 쓴다(화면이 다시 빼지 않는다).</summary>
    public bool IsBalanced { get; set; }

    /// <summary>승인하거나 지급했는데 장부에 없는 업무 건수.</summary>
    public int UnpostedCount { get; set; }

    /// <summary>안내문에 쓸 이름들 (예: "수금 12건").</summary>
    public List<string> UnpostedSources { get; set; } = new();

    /// <summary>위 건수를 못 읽었음. 0건과 가른다.</summary>
    public bool UnpostedCheckFailed { get; set; }
}

public class AccountModel
{
    public string AccountCode { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
    public string AccountType { get; set; } = string.Empty;
    public string? ParentCode { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    public string AccountTypeLabel => AccountType switch
    {
        "asset" => "자산",
        "liability" => "부채",
        "equity" => "자본",
        "revenue" => "수익",
        "expense" => "비용",
        _ => AccountType
    };
}

public class CreateAccountModel
{
    public string AccountCode { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
    public string AccountType { get; set; } = "asset";
    public string? ParentCode { get; set; }
    public int SortOrder { get; set; }
}

public class UpdateAccountModel
{
    public string AccountName { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
}

/// <summary>결재는 끝났는데 업무에 안 이어진 옛 자료(20261229 결함 17).</summary>
public class ApprovalGapReportModel
{
    public List<ApprovalGapExpenseModel> Expenses { get; set; } = new();
    public List<ApprovalGapPayslipModel> Payslips { get; set; } = new();
}

public class ApprovalGapExpenseModel
{
    public string ExpenseId { get; set; } = string.Empty;
    public DateTime ExpenseDate { get; set; }
    public string EmployeeName { get; set; } = string.Empty;
    public string? Category { get; set; }
    public string? Description { get; set; }
    public decimal Amount { get; set; }
}

public class ApprovalGapPayslipModel
{
    public int PayYear { get; set; }
    public int PayMonth { get; set; }
    public string EmployeeName { get; set; } = string.Empty;
}

// ── 정합성 검사 (20260827작8 W4) ──
// 🔴 서버 DataIntegrityReport 수신용. Score 는 의도적으로 담지 않는다 —
//    화면에 점수를 띄우면 "92점" 이 "8건 틀림" 을 가린다(헌법 #32).
public class IntegrityReportModel
{
    public DateTime CheckedAt { get; set; }
    public List<IntegrityItemModel> Items { get; set; } = new();
    public int TotalChecks { get; set; }
    public int PassCount { get; set; }
    public int FailCount { get; set; }
}

public class IntegrityItemModel
{
    /// <summary>재고 · 매입 · 매출 · 마스터 · BOM · 결재 · 회계</summary>
    public string Category { get; set; } = string.Empty;
    public string CheckName { get; set; } = string.Empty;
    /// <summary>OK · WARN · FAIL — 화면에는 한글로 바꿔 표시한다.</summary>
    public string Status { get; set; } = "OK";
    /// <summary>이상일 때 "3건 음수" 처럼 무엇이 몇 건인지.</summary>
    public string? Detail { get; set; }
}
