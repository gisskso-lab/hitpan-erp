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
        var msg = Shortages(candidates, shortageFailedCount);
        msg.AppendLine("[자동발주+매입처리] 발주서 생성 후 매입확정까지 진행 (재고 즉시 +반영)");
        msg.AppendLine("[발주서만] 발주서만 생성, 매입은 수동");
        return msg.ToString();
    }

    /// <summary>「발주서」 등록이 없는 직원에게 띄울 글(20261230 결함 97) — 모자란 품목은 그대로 알리고, 발주 단추 대신 누구에게 알릴지 말한다.</summary>
    public static string BuildNoticeText(IReadOnlyList<AutoOrderCandidateModel> candidates, int shortageFailedCount = 0)
        => Shortages(candidates, shortageFailedCount).AppendLine(HitPan.Web.Helpers.MenuDenied.OrderByOthers).ToString();

    /// <summary>
    /// 자동 발주의 결과를 알리는 글(20261230 결함 97 · 네 화면이 함께 쓴다). 만들어진 것 · 발주서까지만 된 것과 그 까닭 · 안 된 것과 그 까닭을 가른다.
    /// <c>Ok</c> 가 거짓이면 주의로 띄운다.
    /// </summary>
    public static List<(string Text, bool Ok)> ResultNotices(IReadOnlyList<AutoOrderResultModel> results, bool autoReceive)
    {
        var notices = new List<(string, bool)>();
        var done = results.Where(r => r.Success && string.IsNullOrWhiteSpace(r.Reason)).ToList();
        if (done.Count > 0)
            notices.Add(($"{(autoReceive ? "자동발주+매입확정" : "자동발주서")} {done.Count}건 완료: {string.Join(", ", done.Select(r => r.PoNo))}", true));

        foreach (var part in OnlyOrdered(results).GroupBy(r => r.Reason!.Trim()))
            notices.Add(($"발주서 {part.Count()}건을 만들었습니다: {string.Join(", ", part.Select(r => r.PoNo))}\n{part.Key}", false));

        foreach (var fail in results.Where(r => !r.Success && string.IsNullOrWhiteSpace(r.PoNo)).GroupBy(r => string.IsNullOrWhiteSpace(r.Reason) ? "까닭을 받지 못했습니다." : r.Reason.Trim()))
            notices.Add((ApiErrorText.Notice($"발주하지 못했습니다{(fail.Count() > 1 ? $"({fail.Count()}건)" : "")}.", fail.Key), false));
        return notices;
    }

    /// <summary>
    /// 발주서는 만들어졌지만 부탁한 일(매입까지)이 다 되지는 않은 줄 — 까닭이 함께 온다.
    /// 매입에서 막힌 줄(실패인데 발주 번호가 있음)도 여기다. 「발주하지 못했습니다」라고 하면 발주서를 또 만든다.
    /// </summary>
    public static List<AutoOrderResultModel> OnlyOrdered(IEnumerable<AutoOrderResultModel> results)
        => results.Where(r => (r.Success || !string.IsNullOrWhiteSpace(r.PoNo)) && !string.IsNullOrWhiteSpace(r.Reason)).ToList();

    private static StringBuilder Shortages(IReadOnlyList<AutoOrderCandidateModel> candidates, int shortageFailedCount)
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
        return msg;
    }
}
