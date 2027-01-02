using System.Text.Json.Serialization;

namespace HitPan.Application.DTOs.Approval;

/// <summary>수금 목록 DTO</summary>
public class CollectionListDto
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
    /// <summary>20260915작1 3판 R1 — 이관 줄이면 "migration"(화면 칩 「이전 프로그램」). 목록에서 빼지 않는다.</summary>
    public string? SourceType { get; set; }
}

/// <summary>수금 등록 요청</summary>
public class CreateCollectionRequest
{
    /// <summary>적을 수금 줄의 번호(20270101 DF-E-228-⑷). 본문으로는 받지 않고 문이 채운다. 비면 새로 짓는다.</summary>
    [JsonIgnore]
    public string? WorkId { get; set; }

    public string PartnerId { get; set; } = string.Empty;
    public DateTime CollectionDate { get; set; }
    public decimal Amount { get; set; }
    public string CollectionMethod { get; set; } = "cash";
    public string? RefDocType { get; set; }
    public string? RefDocId { get; set; }
    public string? Memo { get; set; }
}

/// <summary>지급 목록 DTO (기존 payments 테이블 기반)</summary>
public class PaymentListDto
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
    /// <summary>20260915작1 3판 R1 — 이관 줄이면 "migration"(화면 칩 「이전 프로그램」). 목록에서 빼지 않는다.</summary>
    public string? SourceType { get; set; }
}

/// <summary>지급 등록 요청</summary>
public class CreatePaymentRequest
{
    /// <summary>적을 지급 줄의 번호(20270101 DF-E-228-⑷). 본문으로는 받지 않고 문이 채운다. 비면 새로 짓는다.</summary>
    [JsonIgnore]
    public string? WorkId { get; set; }

    public string PartnerId { get; set; } = string.Empty;
    public DateTime PaymentDate { get; set; }
    public decimal Amount { get; set; }
    public string PaymentMethod { get; set; } = "cash";
    public string PaymentType { get; set; } = "purchase";
    public string? RefOrderId { get; set; }
    public string? Memo { get; set; }
}

// ═══════════════════════════════════════════
// 미수/미지급 정공법 (WS-20260427-04, 사장님 헌법 §20)
// ═══════════════════════════════════════════

/// <summary>거래처별 미수금 요약 (수금 메뉴 상단 표)</summary>
public class ReceivableSummaryDto
{
    public string PartnerId { get; set; } = string.Empty;
    public string PartnerName { get; set; } = string.Empty;
    public decimal Outstanding { get; set; }
    /// <summary>20261230 결함 55 — 전표를 안 정한 몫(0이거나 음수). <see cref="Outstanding"/> 에 이미 들어 있고 기간별 칸에는 없다.</summary>
    public decimal Unassigned { get; set; }
    public decimal Aging0_30 { get; set; }
    public decimal Aging31_60 { get; set; }
    public decimal Aging61_90 { get; set; }
    public decimal Aging90Plus { get; set; }
    public bool IsOverdue { get; set; }
    public int DocumentCount { get; set; }
}

/// <summary>거래처별 미수금 전표 한 건 (펼침 시 노출)</summary>
public class ReceivableDocumentDto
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

/// <summary>미수금 응답 (요약 + 전표 한 묶음)</summary>
public class ReceivablesResponseDto
{
    public List<ReceivableSummaryDto> Summary { get; set; } = new();
    public List<ReceivableDocumentDto> Documents { get; set; } = new();
    /// <summary>20260915작1 3판 R1 — 「이전 프로그램 이월잔액」 거래처별 한 줄(남은 금액 &gt; 0 만).</summary>
    public List<LegacyBalanceRowDto> LegacyBalances { get; set; } = new();
}

/// <summary>20260915작1 3판 R1 — 거래처별 「이전 프로그램 이월잔액」 한 줄(기준일 · 이관 이월 · 그 뒤 수금·지급 · 남은 금액).</summary>
public class LegacyBalanceRowDto
{
    public string PartnerId { get; set; } = string.Empty;
    public string PartnerName { get; set; } = string.Empty;
    public DateTime BaseDate { get; set; }
    public decimal LegacyAmount { get; set; }
    public decimal MatchedAmount { get; set; }
    public decimal RemainingAmount { get; set; }
}

/// <summary>거래처별 미지급금 요약 (지급 메뉴 상단 표)</summary>
public class PayableSummaryDto
{
    public string PartnerId { get; set; } = string.Empty;
    public string PartnerName { get; set; } = string.Empty;
    public decimal Outstanding { get; set; }
    /// <summary>20261230 결함 55 — 전표를 안 정한 몫(0이거나 음수). <see cref="Outstanding"/> 에 이미 들어 있고 기간별 칸에는 없다.</summary>
    public decimal Unassigned { get; set; }
    public decimal Aging0_30 { get; set; }
    public decimal Aging31_60 { get; set; }
    public decimal Aging61_90 { get; set; }
    public decimal Aging90Plus { get; set; }
    public bool IsOverdue { get; set; }
    public int DocumentCount { get; set; }
}

/// <summary>거래처별 미지급금 전표 한 건 (펼침 시 노출)</summary>
public class PayableDocumentDto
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

/// <summary>미지급금 응답</summary>
public class PayablesResponseDto
{
    public List<PayableSummaryDto> Summary { get; set; } = new();
    public List<PayableDocumentDto> Documents { get; set; } = new();
    /// <summary>20260915작1 3판 R1 — 「이전 프로그램 이월잔액」 거래처별 한 줄(남은 금액 &gt; 0 만).</summary>
    public List<LegacyBalanceRowDto> LegacyBalances { get; set; } = new();
}
