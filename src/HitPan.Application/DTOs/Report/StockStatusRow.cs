namespace HitPan.Application.DTOs.Report;

/// <summary>
/// 재고현황 한 줄이다(결함 88). 칸마다 제 이름이 있다 — 유형에 따라 뜻이 바뀌는 칸을 두지 않는다.
/// 그 유형에서 쓰지 않는 칸은 0 또는 빈 값이다.
/// </summary>
public class StockStatusRow
{
    public string ItemId { get; set; } = "";
    public string ItemName { get; set; } = "";
    /// <summary>사용을 멈춘 상품</summary>
    public bool IsStopped { get; set; }
    /// <summary>지웠지만 재고가 남은 상품</summary>
    public bool IsDeleted { get; set; }
    /// <summary>화면에 보일 상품 이름</summary>
    public string DisplayName => IsDeleted ? $"{ItemName} (삭제된 상품)" : IsStopped ? $"{ItemName} (중지)" : ItemName;

    public string WarehouseName { get; set; } = "";

    /// <summary>안전재고가 모자란가(상품 전체 수량 기준)</summary>
    public bool IsShort { get; set; }
    /// <summary>지금 수량 — 창고별에서는 그 창고의 수량</summary>
    public decimal NowQty { get; set; }
    public decimal SafetyQty { get; set; }
    /// <summary>지금 수량 − 안전재고</summary>
    public decimal GapQty { get; set; }
    /// <summary>안전재고까지 모자란 수량</summary>
    public decimal ShortQty { get; set; }
    /// <summary>수량 × 판매단가</summary>
    public decimal Amount { get; set; }

    // ── 기간별 ──
    public decimal OpenQty { get; set; }
    /// <summary>들어온 수량(창고 사이 이송은 뺌) — 년간월별에서는 한 해 합계</summary>
    public decimal InQty { get; set; }
    /// <summary>나간 수량(창고 사이 이송은 뺌) — 년간월별에서는 한 해 합계</summary>
    public decimal OutQty { get; set; }
    public decimal CloseQty { get; set; }

    // ── 사장재고 ──
    public DateTime? LastOutDate { get; set; }
    /// <summary>마지막으로 나간 뒤 지난 날수. 나간 적이 없으면 비어 있다.</summary>
    public int? IdleDays { get; set; }

    // ── 로스율 ──
    /// <summary>실사할 때 적힌 앞 수량의 합</summary>
    public decimal BookQty { get; set; }
    /// <summary>실사에서 모자란 수량의 합</summary>
    public decimal LossQty { get; set; }
    public decimal LossRate { get; set; }

    // ── 년간월별 — 1월이 [0] ──
    public decimal[] MonthIn { get; set; } = [];
    public decimal[] MonthOut { get; set; } = [];
}
