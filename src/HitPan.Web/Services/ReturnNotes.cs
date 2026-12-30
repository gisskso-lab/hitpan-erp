namespace HitPan.Web.Services;

/// <summary>
/// 현황 · 순위 · 통계 화면이 반품을 뺀 금액인지 알리는 말과, 판매현황이 주소로 받는 조회유형(20261230 결함 76).
/// </summary>
/// <remarks>
/// 대시보드 매출 카드는 반품을 뺀 금액이다. 카드를 누르면 같은 금액이 나오는 「판매종합현황(반품포함)」으로 열려야 한다.
/// 화면 제목 줄과 엑셀 · 인쇄 부제가 같은 말을 쓰도록 여기 한 곳에 둔다.
/// </remarks>
public static class ReturnNotes
{
    public const string Net = "반품 뺌";
    public const string Gross = "반품 안 뺌";

    /// <summary>대시보드 매출 카드가 여는 조회유형 — 카드와 같이 반품을 뺀다.</summary>
    public const string DashboardSalesView = "total";

    private static readonly string[] SalesViews =
    {
        "monthly", "period", "item", "partner", "partner-yearly", "employee",
        "quote-vs-sales", "price-change", "return", "total", "new-partner",
    };

    /// <summary>주소로 받은 조회유형. 없거나 모르는 값이면 「기간별」.</summary>
    public static string SalesView(string? view) => view is not null && SalesViews.Contains(view) ? view : "period";

    /// <summary>판매현황 조회유형별 말. 단가변동은 더한 금액이 아니고 매출반품현황은 반품만 보므로 말이 없다.</summary>
    public static string ForSales(string view) => view switch
    {
        "total" => Net,
        "return" or "price-change" => "",
        _ => Gross,
    };

    /// <summary>매입현황 조회유형별 말. 전표별은 전표 그대로, 단가변동은 더한 금액이 아니어서 말이 없다.</summary>
    public static string ForPurchase(string view) => view is "doc" or "price" ? "" : Net;

    /// <summary>부제에 끼울 말 — 있을 때만 뒤에 가운뎃점을 붙인다.</summary>
    public static string InSubtitle(string note) => note.Length == 0 ? "" : note + " · ";
}
