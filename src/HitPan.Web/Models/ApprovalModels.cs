namespace HitPan.Web.Models;

// ── 결재 설정 ──

public class ApprovalSettingModel
{
    public string SettingId { get; set; } = string.Empty;
    public string DocType { get; set; } = string.Empty;
    public string DocTypeLabel { get; set; } = string.Empty;
    public bool IsEnabled { get; set; }
    public decimal ThresholdAmount { get; set; }
    public bool AutoApproveBelow { get; set; }
    public int MaxLines { get; set; } = 3;
}

public class SaveApprovalSettingModel
{
    public string DocType { get; set; } = string.Empty;
    public bool IsEnabled { get; set; }
    public decimal ThresholdAmount { get; set; }
    public bool AutoApproveBelow { get; set; }
    public int MaxLines { get; set; } = 3;
}

// ── 결재 라인 ──

public class ApprovalLineModel
{
    public string LineId { get; set; } = string.Empty;
    public string DocType { get; set; } = string.Empty;
    public int SeqNo { get; set; }
    public string ApproverId { get; set; } = string.Empty;
    public string ApproverName { get; set; } = string.Empty;
    public string? RoleLabel { get; set; }
    public string? DelegateId { get; set; }
    public string? DelegateName { get; set; }
    public DateTime? DelegateStart { get; set; }
    public DateTime? DelegateEnd { get; set; }
}

public class SaveApprovalLinesModel
{
    public string DocType { get; set; } = string.Empty;
    public List<ApprovalLineItemModel> Lines { get; set; } = new();
}

public class ApprovalLineItemModel
{
    public int SeqNo { get; set; }
    public string ApproverId { get; set; } = string.Empty;
    public string ApproverName { get; set; } = string.Empty;
    public string? RoleLabel { get; set; }
    public string? DelegateId { get; set; }
    public string? DelegateName { get; set; }
    public DateTime? DelegateStart { get; set; }
    public DateTime? DelegateEnd { get; set; }

    /// <summary>위임결재자를 비운다. 기간도 함께 비워야 다음 위임에 옛 날짜가 따라가지 않는다(20261230 결함 28).</summary>
    public void ClearDelegate() => (DelegateId, DelegateName, DelegateStart, DelegateEnd) = (null, null, null, null);

    /// <summary>결재 순서가 1번부터 이어지지 않는가(결함 24). 예전에 결재자가 퇴사한 회사에 남아 있을 수 있다.</summary>
    public static bool OrderBroken(IReadOnlyList<ApprovalLineItemModel> lines) => lines.Where((line, i) => line.SeqNo != i + 1).Any();

    public static void Renumber(IReadOnlyList<ApprovalLineItemModel> lines)
    {
        for (var i = 0; i < lines.Count; i++) lines[i].SeqNo = i + 1;
    }
}

// ── 결재 문서 ──

public class ApprovalDocumentModel
{
    public string ApprovalId { get; set; } = string.Empty;
    public string DocType { get; set; } = string.Empty;
    public string DocTypeLabel { get; set; } = string.Empty;
    public string RefId { get; set; } = string.Empty;
    public string? RefNo { get; set; }
    public string Title { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Status { get; set; } = string.Empty;
    public string StatusLabel { get; set; } = string.Empty;
    public int CurrentSeq { get; set; }
    public int TotalLines { get; set; }
    public string RequesterId { get; set; } = string.Empty;
    public string RequesterName { get; set; } = string.Empty;
    public DateTime RequestedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? Memo { get; set; }
    public string? CurrentApproverName { get; set; }

    // 20261230 결함 23 — 이 칸의 수는 문서마다 뜻이 다르다. 연차는 날수, 초과근무는 시간, 경비와 급여는 돈이다.
    /// <summary>상세 창에서 그 수를 부르는 이름.</summary>
    public string AmountName => DocType switch { "leave" => "일수", "overtime" => "시간", _ => "금액" };
    /// <summary>단위를 붙인 글. 수를 쓰지 않는 문서는 「-」.</summary>
    public string AmountText => DocType switch
    {
        "leave" => $"{Amount:0.##}일",
        "overtime" => $"{Amount:0.##}시간",
        "expense" or "payslip" => $"{Amount:N0}원",
        _ => "-",
    };

    // 20261229 결함 20 — 「대기」 목록에서만 온다.
    public bool IsMyTurn { get; set; }
    public bool CanOverride { get; set; }
    public bool OverrideFinishes { get; set; }
}

public class ApprovalHistoryModel
{
    public string HistoryId { get; set; } = string.Empty;
    public int SeqNo { get; set; }
    public string ApproverId { get; set; } = string.Empty;
    public string ApproverName { get; set; } = string.Empty;
    public bool IsDelegated { get; set; }
    public string? OriginalApproverId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string ActionLabel { get; set; } = string.Empty;
    public string? Comment { get; set; }
    public DateTime ActedAt { get; set; }
}

public class ApprovalDetailModel
{
    public ApprovalDocumentModel Document { get; set; } = new();
    public List<ApprovalHistoryModel> History { get; set; } = new();
    public List<ApprovalLineModel> Lines { get; set; } = new();

    /// <summary>업무 문서의 내용(20261229 결함 18).</summary>
    public List<ApprovalContentModel> Contents { get; set; } = new();
    /// <summary>업무 문서가 이미 처리됐을 때의 안내.</summary>
    public string? Notice { get; set; }
    public bool CanResubmit { get; set; }
    /// <summary>볼 수 있는 영수증이 있으면 어느 경비 표의 것인지. 없으면 null.</summary>
    public string? ReceiptSource { get; set; }
}

public class ApprovalContentModel
{
    public string Name { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}

// ── 월마감 ──

public class MonthlyClosingModel
{
    public string ClosingId { get; set; } = string.Empty;
    public string YearMonth { get; set; } = string.Empty;
    public string YearMonthLabel { get; set; } = string.Empty;
    public string Status { get; set; } = "open";
    public string StatusLabel { get; set; } = string.Empty;
    public DateTime? ClosedAt { get; set; }
    public DateTime? ReopenedAt { get; set; }
    public string? ReopenReason { get; set; }
    public decimal SalesAmount { get; set; }
    public decimal PurchaseAmount { get; set; }
    public decimal ReceiptAmount { get; set; }
    public decimal PaymentAmount { get; set; }
    public string? Memo { get; set; }
}

// ── 수금·지급 ──

public class CollectionModel
{
    public string CollectionId { get; set; } = string.Empty;
    public string PartnerId { get; set; } = string.Empty;
    public string PartnerName { get; set; } = string.Empty;
    public DateTime CollectionDate { get; set; }
    public decimal Amount { get; set; }
    public string CollectionMethod { get; set; } = string.Empty;
    public string CollectionMethodLabel { get; set; } = string.Empty;
    public string? RefDocType { get; set; }
    public string? RefDocId { get; set; }
    public string? Memo { get; set; }
    /// <summary>20260915작1 3판 R4 — 이관 줄이면 "migration"(칩 「이전 프로그램」). 목록에서 빼지 않는다.</summary>
    public string? SourceType { get; set; }
}

public class CreateCollectionModel
{
    public string PartnerId { get; set; } = string.Empty;
    public DateTime CollectionDate { get; set; } = DateTime.Today;
    public decimal Amount { get; set; }
    public string CollectionMethod { get; set; } = "cash";
    public string? RefDocType { get; set; }
    public string? RefDocId { get; set; }
    public string? Memo { get; set; }
}

public class PaymentModel
{
    public string PaymentId { get; set; } = string.Empty;
    public string PartnerId { get; set; } = string.Empty;
    public string PartnerName { get; set; } = string.Empty;
    public DateTime PaymentDate { get; set; }
    public decimal Amount { get; set; }
    public string PaymentMethod { get; set; } = string.Empty;
    public string PaymentMethodLabel { get; set; } = string.Empty;
    public string PaymentType { get; set; } = string.Empty;
    public string? RefOrderId { get; set; }
    public string? Memo { get; set; }
    /// <summary>20260915작1 3판 R4 — 이관 줄이면 "migration"(칩 「이전 프로그램」). 목록에서 빼지 않는다.</summary>
    public string? SourceType { get; set; }
}

public class CreatePaymentModel
{
    public string PartnerId { get; set; } = string.Empty;
    public DateTime PaymentDate { get; set; } = DateTime.Today;
    public decimal Amount { get; set; }
    public string PaymentMethod { get; set; } = "cash";
    public string PaymentType { get; set; } = "purchase";
    public string? RefOrderId { get; set; }
    public string? Memo { get; set; }
}

// ── 미수/미지급 정공법 (WS-20260427-04, 사장님 헌법 §20) ──

public class ReceivableSummaryModel
{
    public string PartnerId { get; set; } = string.Empty;
    public string PartnerName { get; set; } = string.Empty;
    public decimal Outstanding { get; set; }
    /// <summary>전표를 안 정한 몫(0이거나 음수) — <see cref="Outstanding"/> 에 이미 들어 있다.</summary>
    public decimal Unassigned { get; set; }
    public decimal Aging0_30 { get; set; }
    public decimal Aging31_60 { get; set; }
    public decimal Aging61_90 { get; set; }
    public decimal Aging90Plus { get; set; }
    public bool IsOverdue { get; set; }
    public int DocumentCount { get; set; }
}

public class ReceivableDocumentModel
{
    public string PartnerId { get; set; } = string.Empty;
    public string DeliveryId { get; set; } = string.Empty;
    public string DeliveryNo { get; set; } = string.Empty;
    public DateTime DeliveryDate { get; set; }
    public decimal TotalWithVat { get; set; }
    /// <summary>20261230 결함 55 — 확정한 반품. 금액 − 반품 − 기수금 = 잔액.</summary>
    public decimal Returned { get; set; }
    public decimal Collected { get; set; }
    public decimal Outstanding { get; set; }
    public string AgingBucket { get; set; } = string.Empty;
}

public class ReceivablesResponseModel
{
    public List<ReceivableSummaryModel> Summary { get; set; } = new();
    public List<ReceivableDocumentModel> Documents { get; set; } = new();
    /// <summary>20260915작1 3판 R4 — 거래처별 「이전 프로그램 이월잔액」 한 줄(서버 R1 · 남은 금액 &gt; 0 만).</summary>
    public List<LegacyBalanceRowModel> LegacyBalances { get; set; } = new();
}

/// <summary>20260915작1 3판 R4 — 서버 <c>LegacyBalanceRowDto</c> 대응(기준일 · 이관 이월 · 그 뒤 수금·지급 · 남은 금액).</summary>
public class LegacyBalanceRowModel
{
    public string PartnerId { get; set; } = string.Empty;
    public string PartnerName { get; set; } = string.Empty;
    public DateTime BaseDate { get; set; }
    public decimal LegacyAmount { get; set; }
    public decimal MatchedAmount { get; set; }
    public decimal RemainingAmount { get; set; }
}

/// <summary>20260915작1 3판 R4 — 등록·삭제 결과. 실패하면 서버가 보낸 안내 문구를 그대로 담는다(막는 것 ≠ 알려주는 것).</summary>
public sealed record SaveResultModel(bool Ok, string? ErrorMessage);

/// <summary>
/// 20261225 (DF-E-229-⑷) — 자료 조회 결과. <paramref name="Ok"/> 가 거짓이면 <b>못 받은 것</b>이고
/// <paramref name="Data"/> 는 빈 자료다. 「0건」은 <paramref name="Ok"/> 가 참일 때만 0건이다.
/// </summary>
public sealed record LoadResultModel<T>(bool Ok, T Data)
{
    /// <summary>권한 없음(403)으로 못 받았다. 공통 처리기가 이미 알렸으므로 화면은 다시 알리지 않는다.</summary>
    public bool Denied { get; init; }

    /// <summary>화면이 「불러오지 못했습니다」를 보여야 하는가.</summary>
    public bool ShowFailure => !Ok && !Denied;
}

/// <summary>
/// 20260915작1 3판 R4 — 수금·지급 화면 이름표 <b>한 곳</b>.
/// 🔴 Web 은 Application 을 참조하지 않는다(HitPan.Web.csproj = Contracts 만) → 서버 <c>LegacyBalanceMatching.RefType/Label</c> 과 같은 값을 여기 둔다.
/// 영문 코드·원문이 화면·엑셀에 나가면 안 된다(R-A6) — 모르는 값은 「기타」.
/// </summary>
public static class CollectionPaymentLabels
{
    /// <summary>서버 <c>LegacyBalanceMatching.RefType</c> 와 같은 값.</summary>
    public const string LegacyBalanceRefType = "legacy_balance";
    /// <summary>서버 <c>LegacyBalanceMatching.Label</c> 과 같은 값.</summary>
    public const string LegacyBalanceLabel = "이전 프로그램 이월잔액";
    public const string MigratedSourceType = "migration";
    public const string MigratedChip = "이전 프로그램";
    public const string SalesDeliveryRefType = "sales_delivery";
    public const string PurchaseType = "purchase";
    public const string OtherLabel = "기타";

    public static bool IsMigrated(string? sourceType)
        => string.Equals(sourceType, MigratedSourceType, StringComparison.Ordinal);

    /// <summary>수금 참조 유형 이름 — 거래명세서 / 이전 프로그램 이월잔액 / 기타.</summary>
    public static string CollectionRefLabel(string? refDocType) => refDocType switch
    {
        SalesDeliveryRefType => "거래명세서",
        LegacyBalanceRefType => LegacyBalanceLabel,
        _ => OtherLabel
    };

    /// <summary>지급 유형 이름 — 매입전표 / 이전 프로그램 이월잔액 / 기타.</summary>
    public static string PaymentRefLabel(string? paymentType) => paymentType switch
    {
        PurchaseType => "매입전표",
        LegacyBalanceRefType => LegacyBalanceLabel,
        _ => OtherLabel
    };

    /// <summary>엑셀 「참조 전표」 칸 — 화면 칩과 같은 말(내부 번호·영문 0).</summary>
    public static string ExportText(bool migrated, bool hasRef, string refLabel)
    {
        var parts = new List<string>(2);
        if (migrated) parts.Add(MigratedChip);
        if (hasRef) parts.Add(refLabel);
        return string.Join(" · ", parts);
    }
}

public class PayableSummaryModel
{
    public string PartnerId { get; set; } = string.Empty;
    public string PartnerName { get; set; } = string.Empty;
    public decimal Outstanding { get; set; }
    /// <summary>전표를 안 정한 몫(0이거나 음수) — <see cref="Outstanding"/> 에 이미 들어 있다.</summary>
    public decimal Unassigned { get; set; }
    public decimal Aging0_30 { get; set; }
    public decimal Aging31_60 { get; set; }
    public decimal Aging61_90 { get; set; }
    public decimal Aging90Plus { get; set; }
    public bool IsOverdue { get; set; }
    public int DocumentCount { get; set; }
}

public class PayableDocumentModel
{
    public string PartnerId { get; set; } = string.Empty;
    public string ReceiptId { get; set; } = string.Empty;
    public string ReceiptNo { get; set; } = string.Empty;
    public DateTime ReceiptDate { get; set; }
    public decimal TotalWithVat { get; set; }
    /// <summary>20261230 결함 55 — 확정한 반품. 금액 − 반품 − 기지급 = 잔액.</summary>
    public decimal Returned { get; set; }
    public decimal Paid { get; set; }
    public decimal Outstanding { get; set; }
    public string AgingBucket { get; set; } = string.Empty;
}

public class PayablesResponseModel
{
    public List<PayableSummaryModel> Summary { get; set; } = new();
    public List<PayableDocumentModel> Documents { get; set; } = new();
    /// <summary>20260915작1 3판 R4 — 거래처별 「이전 프로그램 이월잔액」 한 줄(서버 R1 · 남은 금액 &gt; 0 만).</summary>
    public List<LegacyBalanceRowModel> LegacyBalances { get; set; } = new();
}

/// <summary>결재관리 <b>필터2</b> 콤보 항목 — 문서종류 하나. 작20260824작1 ②</summary>
public class ApprovalDocTypeModel
{
    public string DocType { get; set; } = string.Empty;

    /// <summary>화면에 보이는 한글 이름. 🔴 고객 노출 — 영문 코드가 뜨면 안 된다.</summary>
    public string DocTypeName { get; set; } = string.Empty;
}

/// <summary>
/// 결재 처리 결과 — <b>이 건으로 최종 승인까지 갔는지</b>. 20260826작6 W3.
/// </summary>
/// <remarks>
/// 🔴 결재선이 2단이면 <b>1단 승인은 아직 승인이 아니다</b>. 이 값 없이 발송 팝업을 붙이면
/// 부장이 승인한 순간에도 팝업이 떠서, <b>대표이사 결재 전에 급여명세서가 나간다</b>.
/// </remarks>
public class ProcessApprovalResultModel
{
    public bool Ok { get; set; }
    /// <summary>실패했을 때 서버가 알려 준 까닭(20261229 결함 18).</summary>
    public string? Error { get; set; }
    public bool IsFinalApproved { get; set; }
    public string DocType { get; set; } = string.Empty;
    public string RefId { get; set; } = string.Empty;
}
