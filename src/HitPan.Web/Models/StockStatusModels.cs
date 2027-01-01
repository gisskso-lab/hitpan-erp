namespace HitPan.Web.Models;

/// <summary>재고현황 한 줄이다. 서버 <c>StockStatusRow</c> 와 이름을 맞춘다(결함 88).</summary>
public class StockStatusRow
{
    public string ItemId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string WarehouseName { get; set; } = "";
    public bool IsShort { get; set; }
    public decimal NowQty { get; set; }
    public decimal SafetyQty { get; set; }
    public decimal GapQty { get; set; }
    public decimal ShortQty { get; set; }
    public decimal Amount { get; set; }
    public decimal OpenQty { get; set; }
    public decimal InQty { get; set; }
    public decimal OutQty { get; set; }
    public decimal CloseQty { get; set; }
    public DateTime? LastOutDate { get; set; }
    public int? IdleDays { get; set; }
    public decimal BookQty { get; set; }
    public decimal LossQty { get; set; }
    public decimal LossRate { get; set; }
    public decimal[] MonthIn { get; set; } = [];
    public decimal[] MonthOut { get; set; } = [];
}

/// <summary>재고현황 표의 칸 하나.</summary>
public sealed record StockStatusColumn(string Title, Func<StockStatusRow, string> Text, bool Right = true);

/// <summary>재고현황 유형마다 어떤 칸을 보이고 무엇을 물어보는지 정한다(결함 88).</summary>
public static class StockStatusView
{
    private static string Q(decimal v) => v.ToString("#,##0.##");
    private static string Money(decimal v) => v.ToString("N0");

    private static readonly StockStatusColumn Item = new("품목", r => r.DisplayName, Right: false);
    private static readonly StockStatusColumn Now = new("현재고", r => Q(r.NowQty));
    private static readonly StockStatusColumn Amount = new("재고금액", r => Money(r.Amount));

    /// <summary>그 유형의 칸.</summary>
    public static IReadOnlyList<StockStatusColumn> Columns(string view) => view switch
    {
        "warehouse" => [new("창고", r => r.WarehouseName, Right: false), Item, new("수량", r => Q(r.NowQty)), Amount],
        "optimal" => [Item, new("적정재고", r => Q(r.SafetyQty)), Now, new("차이", r => Q(r.GapQty))],
        "safety" => [Item, Now, new("안전재고", r => Q(r.SafetyQty)), new("모자란 수량", r => Q(r.ShortQty))],
        "dead-stock" => [Item, Now, new("마지막 나간 날", LastOut), Amount],
        "loss-rate" =>
        [
            Item, new("장부 수량", r => Q(r.BookQty)), new("모자란 수량", r => Q(r.LossQty)),
            new("로스율(%)", r => r.LossRate.ToString("N1"))
        ],
        "monthly-io" =>
        [
            Item,
            .. Enumerable.Range(0, 12).Select(m => new StockStatusColumn($"{m + 1}월", r => $"{Q(At(r.MonthIn, m))} / {Q(At(r.MonthOut, m))}")),
            new("합계", r => $"{Q(r.InQty)} / {Q(r.OutQty)}")
        ],
        _ =>
        [
            Item, new("기초", r => Q(r.OpenQty)), new("들어옴", r => Q(r.InQty)), new("나감", r => Q(r.OutQty)),
            new("기말", r => Q(r.CloseQty)), Amount
        ]
    };

    /// <summary>금액 칸이 있는 유형인가 — 위 칸 「재고금액 합계」는 이때만 보인다.</summary>
    public static bool HasAmount(string view) => Columns(view).Contains(Amount);

    public static bool HasPeriod(string view) => view == "current";

    public static bool HasYear(string view) => view == "monthly-io";

    /// <summary>표 위에 붙이는 설명. 없으면 빈 글자.</summary>
    public static string Note(string view) => view switch
    {
        "dead-stock" => "6개월 전부터 있었고 그 뒤로 판매나 조립에 쓰이지 않은 상품입니다.",
        "loss-rate" => "재고 실사에서 모자랐던 수량 ÷ 실사할 때 장부에 있던 수량입니다. 장부 수량이 함께 적힌 실사만 셉니다.",
        "monthly-io" => "달마다 「들어옴 / 나감」 수량입니다. 창고끼리 옮긴 것은 뺐습니다.",
        _ => ""
    };

    /// <summary>서버에 물어볼 주소.</summary>
    public static string Path(string view, DateTime? from, DateTime? to, int year)
    {
        var path = $"api/reports/stock-status?view={Uri.EscapeDataString(view)}";
        if (HasPeriod(view) && from.HasValue) path += $"&from={from:yyyy-MM-dd}";
        if (HasPeriod(view) && to.HasValue) path += $"&to={to:yyyy-MM-dd}";
        if (HasYear(view)) path += $"&year={year}";
        return path;
    }

    private static string LastOut(StockStatusRow r) =>
        r.LastOutDate is { } d ? $"{d:yyyy-MM-dd} ({r.IdleDays}일 전)" : "나간 적 없음";

    private static decimal At(decimal[] values, int index) => index < values.Length ? values[index] : 0m;
}
