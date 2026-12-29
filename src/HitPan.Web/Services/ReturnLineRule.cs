using HitPan.Web.Models;

namespace HitPan.Web.Services;

/// <summary>
/// 반품 화면이 함께 쓰는 줄 규칙(20261229 결함 38 · 39). 화면 의존이 없어 시험이 직접 부른다.
/// </summary>
public static class ReturnLineRule
{
    /// <summary>불량 · 파손 사유. 이 사유면 재고에 넣지 않는다.</summary>
    public const string DefectReason = "defect";

    /// <summary>
    /// 저장할 줄의 파손 표시. 사유를 안 바꿨으면 불러온 줄의 값을 그대로 두고, 사유를 바꿨을 때만 새 사유를 따른다.
    /// </summary>
    /// <param name="wasLoaded">저장된 전표에서 불러온 줄인가</param>
    /// <param name="lineIsLoss">줄이 지금 갖고 있는 값</param>
    /// <param name="loadedReason">불러올 때의 사유</param>
    /// <param name="reason">지금 고른 사유</param>
    public static bool IsLoss(bool wasLoaded, bool lineIsLoss, string? loadedReason, string? reason)
    {
        var defect = IsDefect(reason);
        if (!wasLoaded) return lineIsLoss || defect;
        if (string.Equals(loadedReason, reason, StringComparison.Ordinal)) return lineIsLoss;
        if (defect) return true;
        return !IsDefect(loadedReason) && lineIsLoss;
    }

    /// <summary>품목을 골랐을 때 채울 단가. 판매반품은 판매단가, 매입반품은 매입단가다(결함 38).</summary>
    public static decimal UnitPrice(bool isSalesReturn, ItemListModel item) =>
        isSalesReturn ? item.SalePrice : item.PurchasePrice;

    /// <summary>체크한 줄을 지우고 번호를 다시 매긴다. 남은 줄이 없으면 빈 줄 하나를 둔다. 지운 줄 수를 돌려준다.</summary>
    public static int RemoveChecked(List<DeliveryLineModel> lines)
    {
        var removed = lines.RemoveAll(l => l.IsSelected && !l.IsPlaceholder);
        if (removed == 0) return 0;
        if (lines.Count == 0) lines.Add(new DeliveryLineModel { IsPlaceholder = true });
        for (var i = 0; i < lines.Count; i++) lines[i].No = i + 1;
        return removed;
    }

    /// <summary>반품유형을 바꾸면 채워 둔 단가를 비운다 — 매입단가가 판매반품에 남지 않게. 비운 줄 수를 돌려준다.</summary>
    public static int ClearPrices(IEnumerable<DeliveryLineModel> lines)
    {
        var priced = lines.Where(l => !l.IsPlaceholder && l.UnitPrice != 0m).ToList();
        foreach (var l in priced) l.UnitPrice = 0m;
        return priced.Count;
    }

    /// <summary>줄을 안 고르고 [줄 지우기]를 눌렀을 때의 안내.</summary>
    public const string PickLineText = "지울 줄을 왼쪽 칸에서 먼저 체크해 주세요.";

    /// <summary>판매반품을 확정하면 재고가 어떻게 되는지 — 확정 앞뒤 안내에 같이 쓴다.</summary>
    public static string SalesStockText(IEnumerable<DeliveryLineModel> lines)
    {
        var real = lines.Where(l => !l.IsPlaceholder).ToList();
        var loss = real.Count(l => l.IsLoss);
        if (loss == 0) return "반품한 수량이 재고에 들어갑니다.";
        return loss == real.Count
            ? "파손은 팔 수 있는 재고에 안 들어갑니다."
            : "파손은 팔 수 있는 재고에 안 들어갑니다. 나머지는 재고에 들어갑니다.";
    }

    // 사유를 저장하는 코드와 화면에 보일 말. 거래명세서 화면의 고르기 칸과 같은 셋이다.
    private static readonly (string Code, string Label)[] Reasons =
    {
        ("customer_return", "고객 단순 반품"), (DefectReason, "불량 · 파손 (재고에 넣지 않음)"), ("exchange", "교환"),
    };

    /// <summary>저장된 판매반품 사유를 화면에 보일 말로 바꾼다. 직접 적은 말은 그대로 둔다.</summary>
    public static string? ReasonLabel(string? reason) =>
        Reasons.Where(x => x.Code == reason).Select(x => x.Label).FirstOrDefault() ?? reason;

    /// <summary>화면의 말을 저장할 사유로 되돌린다. 직접 적은 말은 그대로 둔다.</summary>
    public static string? ReasonCode(string? text) =>
        Reasons.Where(x => x.Label == text).Select(x => x.Code).FirstOrDefault() ?? text;

    private static bool IsDefect(string? reason) => string.Equals(reason, DefectReason, StringComparison.Ordinal);
}
