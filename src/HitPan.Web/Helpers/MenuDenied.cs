namespace HitPan.Web.Helpers;

/// <summary>
/// 20261230 결함 97 — 권한이 없어 막힌 자리에 보일 글. 켜야 할 줄과 칸의 이름을 「권한 설정」 화면 그대로 말한다.
/// 막는 일은 서버가 한다. 서버의 거절 글(<c>PermissionDenied</c>)과 같은 말투다.
/// </summary>
public static class MenuDenied
{
    /// <summary>권한 설정의 줄 이름(<c>PermissionPage.ErpMenus</c> 와 같은 글자 — 시험이 견준다).</summary>
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["QUOTATION"] = "견적서",
        ["SALES_ORDER"] = "수주서",
        ["DELIVERY"] = "거래명세서",
        ["TAX_INVOICE"] = "세금계산서",
        ["PURCHASE_ORDER"] = "발주서",
        ["PURCHASE"] = "매입명세서",
        ["STOCK"] = "재고현황",
        ["ACCOUNTING"] = "회계",
        ["MONTHLY_CLOSING"] = "월마감",
        ["COLLECTION"] = "수금",
        ["PARTNER"] = "업체마스터",
        ["ITEM"] = "상품마스터"
    };

    public static string NameOf(string menuCode) => Names[menuCode];

    /// <summary>「○○를 볼 권한이 없습니다. 대표님께 … 「○○」 조회를 켜 달라고 말씀해 주세요.」</summary>
    public static string View(string menuCode)
    {
        var name = NameOf(menuCode);
        return $"{name}{ObjectMark(name)} 볼 권한이 없습니다. {Ask(name, "조회")}";
    }

    /// <summary>계산서를 발행하는 화면인데 거래명세서를 못 볼 때 — 발행할 명세서를 고를 수 없다.</summary>
    public static string InvoiceSource() =>
        $"발행할 거래명세서를 볼 권한이 없습니다. {Ask("거래명세서", "조회")}";

    /// <summary>발행 화면은 「세금계산서」 조회와 「거래명세서」 조회가 다 있어야 열린다. 빠진 칸을 모두 말하고, 다 있으면 <c>null</c>.</summary>
    public static string? InvoiceIssuePage(bool canViewInvoice, bool canViewDelivery)
    {
        var missing = new List<string>(2);
        if (!canViewInvoice) missing.Add(View("TAX_INVOICE"));
        if (!canViewDelivery) missing.Add(InvoiceSource());
        return missing.Count == 0 ? null : string.Join("\n", missing);
    }

    /// <summary>업체 특별단가 — 전표를 보는 직원이거나 「업체마스터」 수정 · 삭제를 켠 직원이 본다.</summary>
    public static string SpecialPrice() =>
        $"업체 특별단가를 볼 권한이 없습니다. {Ask("업체마스터", "수정(저장)이나 삭제(지우기)")}";

    /// <summary>초안 명세서의 [세금] — 확정할 권한이 없는 직원에게는 「확정하고 이동」을 묻지 않는다.</summary>
    public const string ConfirmFirst =
        "세금계산서는 확정된 거래명세서로 발행합니다. 확정할 수 있는 직원에게 알려 주세요.";

    /// <summary>발주할 품목이 있는데 「발주서」 등록이 없을 때.</summary>
    public const string OrderByOthers = "발주 권한이 있는 직원에게 알려 주세요.";

    private static string Ask(string name, string cell) =>
        $"대표님께 「권한 설정」에서 「{name}」 {cell}{ObjectMark(cell)} 켜 달라고 말씀해 주세요.";

    /// <summary>을 · 를 — 마지막 한글의 받침으로 고른다. 괄호로 끝나면 괄호 안의 마지막 글자를 본다.</summary>
    private static string ObjectMark(string word)
    {
        var last = word.LastOrDefault(c => c is >= '가' and <= '힣');
        return last != default && (last - '가') % 28 != 0 ? "을" : "를";
    }
}
