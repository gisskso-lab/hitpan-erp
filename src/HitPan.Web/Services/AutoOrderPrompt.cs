using System.Text;
using HitPan.Web.Models;

namespace HitPan.Web.Services;

/// <summary>
/// 판매를 확정한 뒤 「발주할까요」를 한 번에 묻는 규칙(20261229 결함 41). 묻기만 한다 — 발주는 사람이 눌러야 만들어진다.
/// </summary>
public static class AutoOrderPrompt
{
    /// <summary>
    /// 일괄 확정 뒤 후보를 물어볼 거래명세서 — 확정된 건 모두와, 재고가 모자라 확정하지 못한 건.
    /// </summary>
    public static List<string> TargetIds(BulkConfirmApiResponse response)
        => response.Success.Concat(StockShortageIds(response))
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>재고가 모자라 확정하지 못한 거래명세서.</summary>
    public static List<string> StockShortageIds(BulkConfirmApiResponse response)
        => response.Failed
            .Where(f => (f.Reason ?? string.Empty).Contains("재고") && (f.Reason ?? string.Empty).Contains("부족"))
            .Select(f => f.Id ?? string.Empty)
            .Where(id => id.Length > 0)
            .ToList();

    /// <summary>여러 거래명세서의 후보를 합친다. 같은 품목은 한 줄만 남긴다.</summary>
    public static List<AutoOrderCandidateModel> Merge(IEnumerable<IEnumerable<AutoOrderCandidateModel>> lists)
        => lists.SelectMany(x => x).DistinctBy(x => x.ItemId).ToList();

    /// <summary>창에 띄울 글.</summary>
    public static string BuildText(IReadOnlyList<AutoOrderCandidateModel> candidates, int shortageFailedCount = 0)
    {
        var outOfStock = candidates.Count(c => c.Reason == "out_of_stock");
        var belowSafety = candidates.Count - outOfStock;

        var msg = new StringBuilder();
        if (shortageFailedCount > 0)
        {
            msg.AppendLine($"재고 부족으로 확정 실패한 거래명세서 {shortageFailedCount}건이 있습니다.");
            msg.AppendLine();
        }
        if (outOfStock > 0) msg.AppendLine($"재고가 없는 품목: {outOfStock}건");
        if (belowSafety > 0) msg.AppendLine($"안전재고 이하 품목: {belowSafety}건");
        msg.AppendLine();
        foreach (var c in candidates.Take(5))
        {
            msg.AppendLine($"• {c.ItemName}: 현재고 {c.CurrentQty:N0} / 안전재고 {c.SafetyQty:N0}"
                + (string.IsNullOrWhiteSpace(c.PartnerName) ? " (공급처 미설정)" : $" → {c.PartnerName}"));
        }
        if (candidates.Count > 5) msg.AppendLine($"... 외 {candidates.Count - 5}건");
        msg.AppendLine();
        msg.AppendLine("[자동발주+매입처리] 발주서 생성 후 매입확정까지 진행 (재고 즉시 +반영)");
        msg.AppendLine("[발주서만] 발주서만 생성, 매입은 수동");
        return msg.ToString();
    }
}
