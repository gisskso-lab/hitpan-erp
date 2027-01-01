using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace HitPan.Application.DTOs.Sales;

/// <summary>
/// 견적서 목록 조회 DTO다.
/// </summary>
public class QuotationListDto
{
    /// <summary>전표를 작성한 사원 이름이다 (created_by = user_id 조인, 20260825작5).</summary>
    public string? CreatedByName { get; set; }

    /// <summary>
    /// 견적서 식별자다.
    /// </summary>
    public string QuoteId { get; set; } = string.Empty;

    /// <summary>
    /// 견적서 번호다.
    /// </summary>
    public string QuoteNo { get; set; } = string.Empty;

    /// <summary>
    /// 거래처 식별자다.
    /// </summary>
    public string PartnerId { get; set; } = string.Empty;

    /// <summary>
    /// 거래처명이다.
    /// </summary>
    public string PartnerName { get; set; } = string.Empty;

    /// <summary>
    /// 견적일자다.
    /// </summary>
    public DateTime QuoteDate { get; set; }

    /// <summary>
    /// 유효기한이다.
    /// </summary>
    public DateTime? ValidUntil { get; set; }

    /// <summary>
    /// 상태 문자열이다.
    /// </summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>
    /// 공급가액이다.
    /// </summary>
    public decimal TotalAmount { get; set; }

    /// <summary>
    /// 부가세다.
    /// </summary>
    public decimal VatAmount { get; set; }
}

/// <summary>
/// 견적서 상세 조회 DTO다.
/// </summary>
public class QuotationDetailDto : QuotationListDto
{
    /// <summary>
    /// 테넌트 식별자다.
    /// </summary>
    public string TenantId { get; set; } = string.Empty;

    /// <summary>
    /// 담당자 식별자다.
    /// </summary>
    public string? EmployeeId { get; set; }

    /// <summary>
    /// 메모다.
    /// </summary>
    public string? Memo { get; set; }

    /// <summary>
    /// 전환 수주서 식별자다.
    /// </summary>
    public string? ConvertedOrderId { get; set; }

    /// <summary>
    /// 생성 일시다.
    /// </summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// 생성자다.
    /// </summary>
    public string? CreatedBy { get; set; }

    /// <summary>
    /// 수정 일시다.
    /// </summary>
    public DateTime UpdatedAt { get; set; }

    /// <summary>
    /// 수정자다.
    /// </summary>
    public string? UpdatedBy { get; set; }

    /// <summary>
    /// 품목 목록이다.
    /// </summary>
    public List<QuotationItemDto> Items { get; set; } = new();
}

/// <summary>
/// 견적서 품목 DTO다.
/// </summary>
public class QuotationItemDto
{
    /// <summary>
    /// 품목 식별자다.
    /// </summary>
    [Required]
    public string ItemId { get; set; } = string.Empty;

    /// <summary>
    /// 품목명이다.
    /// </summary>
    public string ItemName { get; set; } = string.Empty;

    /// <summary>
    /// 규격이다.
    /// </summary>
    public string? Spec { get; set; }

    /// <summary>
    /// 단위다.
    /// </summary>
    public string? Unit { get; set; }

    /// <summary>
    /// 수량이다.
    /// </summary>
    [Range(0.0001, double.MaxValue, ErrorMessage = "수량은 0보다 커야 합니다.")]
    public decimal Qty { get; set; }

    /// <summary>
    /// 단가다.
    /// </summary>
    [Range(0, double.MaxValue, ErrorMessage = "단가는 음수일 수 없습니다.")]
    public decimal UnitPrice { get; set; }

    /// <summary>
    /// 할인율이다.
    /// </summary>
    [Range(0, 100, ErrorMessage = "할인율은 0~100 사이여야 합니다.")]
    public decimal DiscountRate { get; set; }

    /// <summary>
    /// 공급가액이다.
    /// </summary>
    [Range(0, double.MaxValue, ErrorMessage = "공급가액은 음수일 수 없습니다.")]
    public decimal Amount { get; set; }

    /// <summary>
    /// 부가세다.
    /// </summary>
    [Range(0, double.MaxValue, ErrorMessage = "부가세는 음수일 수 없습니다.")]
    public decimal VatAmount { get; set; }

    /// <summary>
    /// 메모다.
    /// </summary>
    public string? Memo { get; set; }

    /// <summary>
    /// 정렬 순서다.
    /// </summary>
    public int SortOrder { get; set; }
}

/// <summary>
/// 견적서 생성 요청 DTO다.
/// </summary>
public class CreateQuotationRequest
{
    /// <summary>화면이 헤더로 보낸 저장 키(20270101). 본문으로는 받지 않고 문이 채운다. 비면 번호를 새로 짓는다.</summary>
    [JsonIgnore]
    public string? SaveKey { get; set; }

    /// <summary>
    /// 거래처 식별자다.
    /// </summary>
    [Required]
    public string PartnerId { get; set; } = string.Empty;

    /// <summary>
    /// 담당자 식별자다.
    /// </summary>
    public string? EmployeeId { get; set; }

    /// <summary>
    /// 견적일자다.
    /// </summary>
    public DateTime QuoteDate { get; set; }

    /// <summary>
    /// 유효기한이다.
    /// </summary>
    public DateTime? ValidUntil { get; set; }

    /// <summary>
    /// 메모다.
    /// </summary>
    public string? Memo { get; set; }

    /// <summary>
    /// 품목 목록이다.
    /// </summary>
    [Required]
    [MinLength(1)]
    public List<QuotationItemDto> Items { get; set; } = new();
}

/// <summary>
/// 견적서 수정 요청 DTO다.
/// </summary>
public class UpdateQuotationRequest
{
    /// <summary>
    /// 거래처 식별자다.
    /// </summary>
    [Required]
    public string PartnerId { get; set; } = string.Empty;

    /// <summary>
    /// 담당자 식별자다.
    /// </summary>
    public string? EmployeeId { get; set; }

    /// <summary>
    /// 견적일자다.
    /// </summary>
    public DateTime QuoteDate { get; set; }

    /// <summary>
    /// 유효기한이다.
    /// </summary>
    public DateTime? ValidUntil { get; set; }

    /// <summary>
    /// 상태다.
    /// </summary>
    public string? Status { get; set; }

    /// <summary>
    /// 메모다.
    /// </summary>
    public string? Memo { get; set; }

    /// <summary>
    /// 품목 목록이다.
    /// </summary>
    [Required]
    [MinLength(1)]
    public List<QuotationItemDto> Items { get; set; } = new();
}
