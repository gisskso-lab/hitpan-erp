namespace HitPan.Web.Models;

public class SpecialPriceItem
{
    private decimal _vsRatio;

    public string Id { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string PartnerId { get; set; } = string.Empty;
    public string PartnerName { get; set; } = string.Empty;
    public string ItemId { get; set; } = string.Empty;
    public string ItemName { get; set; } = string.Empty;
    public string? Spec { get; set; }
    public string? Unit { get; set; }
    public decimal SpecialPrice { get; set; }
    public decimal StdPrice { get; set; }
    /// <summary>완제품(BOM 이 있는 품목)인가. 할인 줄의 표준단가 칸에 판매단가를 보일지 가른다(D9 4번).</summary>
    public bool IsBomProduct { get; set; }
    // 봉합 (2026-06-23, 19차 업체특별단가 할인율): 상품 특별단가와 대칭. 백엔드 PartnerSpecialPriceDto 와
    //   필드명(PriceType·DiscountRate) 일치 — 종전엔 이 둘이 없어 할인율 모드가 화면에서 통째 유실됐다.
    public string PriceType { get; set; } = "fixed";
    public decimal? DiscountRate { get; set; }
    public decimal VsRatio
    {
        get => StdPrice > 0 ? Math.Round(SpecialPrice / StdPrice * 100, 1) : _vsRatio;
        set => _vsRatio = value;
    }
    public DateTime? LastSupplyDate { get; set; }
    public bool IsActive { get; set; } = true;

    // UI only
    public bool IsEditing { get; set; }
    public string VsRatioClass =>
        VsRatio < 100 ? "ratio-down" :
        VsRatio > 100 ? "ratio-up" :
        "ratio-same";

    public string VsRatioLabel =>
        VsRatio == 0 ? "-" : $"{VsRatio:N1}%";
}

public class SpecialPriceUpsertDto
{
    public string PartnerId { get; set; } = string.Empty;
    public string ItemId { get; set; } = string.Empty;
    public string? Spec { get; set; }
    public string? Unit { get; set; }
    public decimal SpecialPrice { get; set; }
    public decimal StdPrice { get; set; }
    // 봉합 (2026-06-23, 19차 업체특별단가 할인율): 고정/할인 모드 + 할인율(%). 백엔드 UpsertPartnerSpecialPriceAsync 가 소비.
    public string PriceType { get; set; } = "fixed";
    public decimal? DiscountRate { get; set; }
    public DateTime? LastSupplyDate { get; set; }
    public bool IsActive { get; set; } = true;
}

public class PartnerListRow
{
    public string PartnerId { get; set; } = "";

    public string PartnerCode { get; set; } = "";

    public string PartnerName { get; set; } = "";

    public string PartnerType { get; set; } = "";

    public string? BizNo { get; set; }

    public string? Tel { get; set; }

    public string PriceGrade { get; set; } = "A";

    public decimal CreditLimit { get; set; }

    // ⬛ [낡은 줄 · 20261225 DF-E-030-⑵] public decimal Balance { get; set; }
    /// <summary>거래처 잔액. <c>null</c> = 서버가 칸을 안 보냄 = 볼 권한이 없음(0원과 다르다).</summary>
    public decimal? Balance { get; set; }

    /// <summary>잔액을 못 볼 때 화면 · 엑셀 · 모바일이 함께 쓰는 글자(달력과 같은 말).</summary>
    public const string BalanceHiddenText = "권한 없음";

    public bool IsActive { get; set; }

    public DateTime CreatedAt { get; set; }
}

public sealed class PartnerDetailModel : PartnerListRow
{
    public string? CeoName { get; set; }
    public string? BizType { get; set; }
    public string? BizItem { get; set; }
    public string? Fax { get; set; }
    public string? ZipCode { get; set; }
    public string? Address { get; set; }
    public string? AddressDetail { get; set; }
    // 20260821작1 W1: 카카오맵·내비 좌표 (서버가 주소로 채운다)
    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }
    public string? Email { get; set; }
    public string? Homepage { get; set; }
    public string? ManagerName { get; set; }
    public string? ManagerTel { get; set; }
    public string TaxType { get; set; } = "taxable";
    public int PaymentTerms { get; set; } = 30;
    public string? Memo { get; set; }
    public int RowVersion { get; set; }
}
