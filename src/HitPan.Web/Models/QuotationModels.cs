namespace HitPan.Web.Models;

/// <summary>20261225 (DF-E-200-⑵) — 견적서 저장 결과. 실패면 <paramref name="Error"/> 에 화면에 보일 글이 있다.</summary>
public sealed record QuotationSaveResult(bool Success, string? Id, string? Error);

/// <summary>
/// 견적서 라인 그리드 밀도 옵션이다.
/// </summary>
public enum QuotationGridDensity
{
    /// <summary>조밀</summary>
    Compact,
    /// <summary>기본</summary>
    Normal,
    /// <summary>넉넉</summary>
    Comfortable
}

/// <summary>
/// 견적서 라인 모델이다.
/// </summary>
public sealed class QuotationLineModel
{
    /// <summary>행 번호다.</summary>
    public int No { get; set; }

    /// <summary>플레이스홀더 여부다.</summary>
    public bool IsPlaceholder { get; set; }

    /// <summary>선택 여부다.</summary>
    public bool IsSelected { get; set; }

    /// <summary>품목 식별자다.</summary>
    public string ItemId { get; set; } = string.Empty;

    /// <summary>품목명이다.</summary>
    public string ItemName { get; set; } = string.Empty;

    /// <summary>규격이다.</summary>
    public string Spec { get; set; } = string.Empty;

    /// <summary>단위다.</summary>
    public string Unit { get; set; } = "EA";

    /// <summary>수량 원본 필드다.</summary>
    public decimal Quantity { get; set; }

    /// <summary>수량 별칭이다.</summary>
    public decimal Qty
    {
        get => Quantity;
        set => Quantity = value;
    }

    /// <summary>단가다.</summary>
    public decimal UnitPrice { get; set; }

    /// <summary>할인율(%)이다.</summary>
    public decimal DiscountRate { get; set; }

    /// <summary>품목의 세금 구분이다. 비어 있으면 과세로 셈한다(20261229 결함 49).</summary>
    public string? TaxType { get; set; }

    /// <summary>공급가액이다.</summary>
    public decimal Amount { get; set; }

    /// <summary>부가세액이다.</summary>
    public decimal VatAmount { get; set; }

    /// <summary>비고다.</summary>
    public string Note { get; set; } = string.Empty;

    /// <summary>정렬 순서다.</summary>
    public int SortOrder { get; set; }

    private SavedLineAmount? _saved;

    /// <summary>서버에 저장된 공급가와 세금을 담는다. 품목 · 수량 · 단가 · 할인율을 고치면 다시 셈한다.</summary>
    public QuotationLineModel WithSaved(decimal supply, decimal vat)
    {
        _saved = new SavedLineAmount(ItemId, Quantity, UnitPrice, DiscountRate, supply, vat);
        return this;
    }

    /// <summary>
    /// 수량/단가/할인율 기반 금액을 재계산한다.
    /// </summary>
    public void RecalculateAmount()
    {
        if (_saved is { } saved && saved.Fits(ItemId, Quantity, UnitPrice, DiscountRate))
        {
            Amount = saved.Supply;
            VatAmount = saved.VatFor(TaxType, HitPan.Web.Services.VatRounding.Current);
            return;
        }

        _saved = null;   // 한 번 고친 줄은 되돌려도 다시 셈한다 — 앞 판이 옛 품목의 금액으로 저장한 줄을 고칠 수 있게

        var discountRatio = 1m - (DiscountRate / 100m);
        if (discountRatio < 0m)
        {
            discountRatio = 0m;
        }

        Amount = HitPan.Contracts.LineTax.WonSupply(Qty * UnitPrice * discountRatio);
        VatAmount = HitPan.Contracts.LineTax.VatOf(Amount, TaxType, HitPan.Web.Services.VatRounding.Current);
    }
}

/// <summary>
/// 견적서 작성 초안 모델이다.
/// </summary>
public sealed class QuotationDraftModel
{
    /// <summary>새 견적의 저장 번호(20270101). 답이 끊긴 뒤 다시 눌러도 두 장이 되지 않게 같은 번호를 보낸다. 복사하면 새로 짓는다.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string SaveKey { get; set; } = Guid.NewGuid().ToString();

    /// <summary>문서 식별자다.</summary>
    public string? Id { get; set; }

    /// <summary>문서번호(견적번호)다.</summary>
    public string? DocumentNumber { get; set; }

    /// <summary>견적일자다.</summary>
    public DateTime QuoteDate { get; set; }

    /// <summary>유효기한이다.</summary>
    public DateTime? ValidUntil { get; set; }

    /// <summary>거래처 식별자다.</summary>
    public string? PartnerId { get; set; }

    /// <summary>거래처명이다.</summary>
    public string SalesCompany { get; set; } = string.Empty;

    /// <summary>담당자 식별자다.</summary>
    public string? EmployeeId { get; set; }

    /// <summary>메모다.</summary>
    public string? Memo { get; set; }

    /// <summary>상태다.</summary>
    public string Status { get; set; } = "draft";

    /// <summary>문서 타입명이다.</summary>
    public string DocumentType { get; set; } = "견적서";

    /// <summary>라인 목록이다.</summary>
    public List<QuotationLineModel> Lines { get; set; } = new();

    /// <summary>그리드 밀도다.</summary>
    public QuotationGridDensity Density { get; set; } = QuotationGridDensity.Normal;
}

/// <summary>
/// 견적서 요약 모델이다.
/// </summary>
public sealed class QuotationSummaryModel
{
    /// <summary>공급가액 합계다.</summary>
    public decimal SupplyAmount { get; set; }

    /// <summary>부가세 합계다.</summary>
    public decimal VatAmount { get; set; }

    /// <summary>총합계다.</summary>
    public decimal TotalAmount { get; set; }
}

/// <summary>
/// 견적서 목록 행 모델이다.
/// </summary>
public sealed class QuotationListItem
{
    /// <summary>전표를 작성한 사원 이름이다 (20260825작5).</summary>
    public string? CreatedByName { get; set; }

    /// <summary>견적서 식별자다.</summary>
    public string QuoteId { get; set; } = string.Empty;

    /// <summary>견적서 번호다.</summary>
    public string QuoteNo { get; set; } = string.Empty;

    /// <summary>거래처명이다.</summary>
    public string PartnerName { get; set; } = string.Empty;

    /// <summary>견적일자다.</summary>
    public DateTime QuoteDate { get; set; }

    /// <summary>유효기한이다.</summary>
    public DateTime? ValidUntil { get; set; }

    /// <summary>상태다.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>공급가액이다.</summary>
    public decimal TotalAmount { get; set; }

    /// <summary>부가세다.</summary>
    public decimal VatAmount { get; set; }

    /// <summary>UI 전용 체크 상태다.</summary>
    public bool IsChecked { get; set; }
}
