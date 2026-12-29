namespace HitPan.Web.Models;

/// <summary>
/// 재고 실사 이력 한 줄 — 서버가 주는 이름 그대로 읽는다(20261229 결함 51).
/// 화면이 다른 이름(BookQty · Diff · AdjustDate)으로 읽어 날짜와 수량이 비어 있었다.
/// </summary>
public class StockAdjustRow
{
    public string ItemName { get; set; } = "";
    public string WarehouseName { get; set; } = "";
    public decimal? BeforeQty { get; set; }
    public decimal? ActualQty { get; set; }
    public decimal DiffQty { get; set; }
    public string AdjustType { get; set; } = "";
    public DateTime AdjustedAt { get; set; }
    public string Reason { get; set; } = "";

    /// <summary>화면에 보이는 조정 종류.</summary>
    public string AdjustTypeText => AdjustType switch
    {
        "increase" => "늘어남",
        "decrease" => "줄어듦",
        "match" => "같음",
        _ => AdjustType,
    };

    /// <summary>수량 글. 옛 실사는 그때 수량이 남아 있지 않아 「—」로 보인다.</summary>
    public static string QtyText(decimal? qty) => qty is { } q ? q.ToString("N1") : "—";
}
