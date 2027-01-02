using System.ComponentModel.DataAnnotations;

namespace HitPan.Application.DTOs.Sales;

public class DeliveryListDto
{
    /// <summary>전표를 작성한 사원 이름이다 (created_by = user_id 조인, 20260825작5).</summary>
    public string? CreatedByName { get; set; }

    public string DeliveryId { get; set; } = string.Empty;
    public string DeliveryNo { get; set; } = string.Empty;
    public DateTime OrderDate { get; set; }
    public string PartnerId { get; set; } = string.Empty;
    public string PartnerName { get; set; } = string.Empty;
    public decimal TotalAmount { get; set; }
    public decimal VatAmount { get; set; }
    public decimal SupplyAmount { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? Memo { get; set; }

    /// <summary>
    /// 이전 프로그램에서 가져온 명세서인가 (source_type='migration', 20260915작1 갈래 G).
    /// 계산서 발행 대상 목록에서 뺄 때 쓴다. ⚠️ 서버 발행 경로도 따로 막는다 — 화면만 숨기는 것은 차단이 아니다.
    /// </summary>
    public bool IsMigrated { get; set; }

    /// <summary>레거시에서 계산서를 이미 끊은 이관 명세서 — 계산서 발행 대상에서 뺀다 (사장님 결재 R-B3).</summary>
    public bool IsIssueLocked { get; set; }
}

public class DeliveryDetailDto : DeliveryListDto
{
    public decimal CashAmount { get; set; }
    public decimal CardAmount { get; set; }
    public decimal DiscountAmount { get; set; }
    public string? EmployeeId { get; set; }
    public string? EmployeeName { get; set; }

    /// <summary>
    /// 연결된 수주서 번호다 (20260825작5).
    /// 종전에는 화면이 "수-yyyyMMdd-001" 을 지어내 항상 -001 로 보였다.
    /// </summary>
    public string? LinkedOrderNo { get; set; }

    /// <summary>앞 전표에서 넘어온 전표라 업체를 못 바꾼다(DC-786). 서버가 정하고 화면은 그대로 쓴다.</summary>
    public bool PartnerLocked { get; set; }

    /// <summary>앞 전표의 번호 · 업체.</summary>
    public string? SourceDocNo { get; set; }
    public string? SourcePartnerId { get; set; }
    public string? SourcePartnerName { get; set; }

    public List<DeliveryItemDto> Items { get; set; } = new();
    /// <summary>전미수금. <c>null</c> = 읽지 않음(0원과 다르다). 그때는 답에서 칸을 뺀다 — null 로 보내면 업데이트 전에 열어 둔 화면이 전표를 못 연다.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? PrevReceivable { get; set; }
    public decimal TodaySales { get; set; }
    public decimal TodayReceipt { get; set; }
}

public class DeliveryItemDto
{
    /// <summary>
    /// 이 판매 줄의 식별자다 (20260825작7). 반품확인서가 <b>어느 판매 줄에서 왔는지</b> 적을 때 쓴다.
    /// </summary>
    /// <remarks>
    /// <c>sales_return_items.delivery_item_id</c> 는 컬럼·FK·DTO 가 전부 있었는데
    /// <b>화면에 값이 안 와서</b> 채울 수가 없었다. 여기가 끊긴 자리였다.
    /// </remarks>
    public string? DeliveryItemId { get; set; }

    public string ItemId { get; set; } = string.Empty;
    public string ItemName { get; set; } = string.Empty;
    public string? Spec { get; set; }
    public string? Unit { get; set; }
    public decimal Qty { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Amount { get; set; }
    public decimal VatAmount { get; set; }

    /// <summary>출고 창고 (20260825작7). 반품은 <b>나간 창고로 되돌아온다</b>.</summary>
    public string? WarehouseId { get; set; }

    public string? Memo { get; set; }
    public int RowNo { get; set; }
}

public class UpdateDeliveryDto
{
    public DateTime OrderDate { get; set; }
    public string PartnerId { get; set; } = string.Empty;

    [Range(0, double.MaxValue, ErrorMessage = "현금수령액은 음수일 수 없습니다.")]
    public decimal CashAmount { get; set; }

    [Range(0, double.MaxValue, ErrorMessage = "카드수령액은 음수일 수 없습니다.")]
    public decimal CardAmount { get; set; }

    [Range(0, double.MaxValue, ErrorMessage = "할인금액은 음수일 수 없습니다.")]
    public decimal DiscountAmount { get; set; }

    public string? Memo { get; set; }
    public List<DeliveryItemDto> Items { get; set; } = new();
}

/// <summary>수주 목록 DTO</summary>
public class SalesOrderListDto
{
    /// <summary>전표를 작성한 사원 이름이다 (created_by = user_id 조인, 20260825작5).</summary>
    public string? CreatedByName { get; set; }

    public string OrderId { get; set; } = string.Empty;
    public string OrderNo { get; set; } = string.Empty;
    public DateTime OrderDate { get; set; }
    public string PartnerId { get; set; } = string.Empty;
    public string PartnerName { get; set; } = string.Empty;
    public decimal TotalAmount { get; set; }
    public decimal VatAmount { get; set; }
    public decimal SupplyAmount { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? Memo { get; set; }
    public bool IsAuto { get; set; }
}

/// <summary>수주서 단건 상세(헤더+라인) — 목록 → 편집 로드용.</summary>
public class SalesOrderDetailDto
{
    public string OrderId { get; set; } = string.Empty;
    public string OrderNo { get; set; } = string.Empty;
    public DateTime OrderDate { get; set; }
    public DateTime? DeliveryDate { get; set; }
    public string PartnerId { get; set; } = string.Empty;
    public string PartnerName { get; set; } = string.Empty;
    public decimal TotalAmount { get; set; }
    public decimal VatAmount { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? Memo { get; set; }

    /// <summary>앞 전표에서 넘어온 전표라 업체를 못 바꾼다(DC-786). 서버가 정하고 화면은 그대로 쓴다.</summary>
    public bool PartnerLocked { get; set; }

    /// <summary>앞 전표의 번호 · 업체.</summary>
    public string? SourceDocNo { get; set; }
    public string? SourcePartnerId { get; set; }
    public string? SourcePartnerName { get; set; }

    public List<SalesOrderDetailItemDto> Items { get; set; } = new();
}

public class SalesOrderDetailItemDto
{
    public string OrderItemId { get; set; } = string.Empty;
    public string ItemId { get; set; } = string.Empty;
    public string ItemName { get; set; } = string.Empty;
    public string? Spec { get; set; }
    public string? Unit { get; set; }
    public decimal Qty { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal SupplyAmount { get; set; }
    public decimal VatAmount { get; set; }
}

/// <summary>
/// 거래명세서 확정 직후 안전재고 위반 후보 (사장님 지시 2026-04-26).
/// 프론트에서 "자동발주 하시겠습니까?" 다이얼로그를 띄울 때 사용.
/// </summary>
public class WarehouseShortageDto
{
    public string ItemName { get; set; } = string.Empty;
    public string WarehouseName { get; set; } = string.Empty;
    /// <summary>확정하면 그 창고에서 모자라게 되는 수량.</summary>
    public decimal ShortQty { get; set; }
    /// <summary>다른 창고들에 있는 수량.</summary>
    public decimal OtherQty { get; set; }

    /// <summary>화면에 그대로 보이는 글.</summary>
    public string Message => $"{WarehouseName}에 {ItemName} {ShortQty:#,0.###}개가 모자랍니다."
        + (OtherQty > 0m ? " 다른 창고에서 옮기세요." : string.Empty);
}

public class AutoOrderCandidateDto
{
    public string ItemId { get; set; } = string.Empty;
    public string ItemCode { get; set; } = string.Empty;
    public string ItemName { get; set; } = string.Empty;
    public decimal CurrentQty { get; set; }
    public decimal SafetyQty { get; set; }
    public decimal SuggestedOrderQty { get; set; }
    public string? PartnerId { get; set; }
    public string? PartnerName { get; set; }
    public decimal UnitPrice { get; set; }
    /// <summary>"out_of_stock" | "below_safety"</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>
    /// 품목 유형 (20260825작1 W2). <b>사슬을 태워도 되는지</b> 판정에 쓴다 —
    /// 반제품·완제품은 만들어 채우는 것이라 매입확정을 자동으로 태우면
    /// 사지 않은 물건에 매입 분개와 외상매입금이 잡힌다.
    /// </summary>
    public string ItemType { get; set; } = string.Empty;

    /// <summary>이번 생산에 쓸 수량(20270101 · 같은 자재 두 줄이면 합친 값). 판매에서 온 후보는 비어 있다 — 그때는 안전재고와 견준다.</summary>
    public decimal? NeedQty { get; set; }
}

/// <summary>자동발주 생성 결과 — 공급처별 발주서 1건 또는 실패 사유.</summary>
public class AutoOrderResultDto
{
    public string? PoId { get; set; }
    public string? PoNo { get; set; }
    public string? PartnerId { get; set; }
    public string? PartnerName { get; set; }
    public List<string> ItemIds { get; set; } = new();
    public bool Success { get; set; }
    public string? Reason { get; set; }
}

public class PartnerSearchDto
{
    public string PartnerId { get; set; } = string.Empty;
    public string PartnerName { get; set; } = string.Empty;
    public string? BizNo { get; set; }
    public string? Tel { get; set; }
    public string? Address { get; set; }
}
