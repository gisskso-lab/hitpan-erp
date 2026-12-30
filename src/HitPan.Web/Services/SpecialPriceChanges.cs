using HitPan.Web.Models;

namespace HitPan.Web.Services;

/// <summary>업체 특별단가 한 줄의 「불러온 때 값」 — [저장]이 서버로 보내는 일곱 칸.</summary>
/// <remarks>빈 글자와 없음(<c>null</c>)은 화면에서 같게 보이므로 같은 값으로 본다.</remarks>
public sealed record SpecialPriceOriginal(
    string Spec,
    string Unit,
    decimal SpecialPrice,
    decimal StdPrice,
    string PriceType,
    decimal? DiscountRate,
    DateTime? LastSupplyDate)
{
    public static SpecialPriceOriginal From(SpecialPriceItem row) => new(
        row.Spec ?? string.Empty,
        row.Unit ?? string.Empty,
        row.SpecialPrice,
        row.StdPrice,
        row.PriceType ?? string.Empty,
        row.DiscountRate,
        row.LastSupplyDate);
}

/// <summary>
/// 업체 특별단가 화면의 [저장]이 <b>보낼 줄</b>을 고른다 (DF-E-035-⑵).
/// </summary>
/// <remarks>
/// 서버는 받은 줄을 켠다(<c>is_active = 1</c>). 모든 줄을 보내면, 화면을 열어 둔 사이 다른 사람이 지운 단가가
/// 말없이 되살아나 전표 단가에 들어간다. 그래서 새 줄과 값이 바뀐 줄만 보낸다.
/// </remarks>
public static class SpecialPriceChanges
{
    /// <summary>불러온 줄의 값을 줄 번호(<c>Id</c>)로 적어 둔다.</summary>
    public static Dictionary<string, SpecialPriceOriginal> Remember(IEnumerable<SpecialPriceItem> rows)
    {
        var originals = new Dictionary<string, SpecialPriceOriginal>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (!string.IsNullOrEmpty(row.Id))
            {
                originals[row.Id] = SpecialPriceOriginal.From(row);
            }
        }

        return originals;
    }

    /// <summary>새 줄(<c>Id</c> 가 빔)과 값이 바뀐 줄만 고른다. 차례는 그대로 둔다.</summary>
    public static List<SpecialPriceItem> PickToSave(
        IEnumerable<SpecialPriceItem> rows,
        IReadOnlyDictionary<string, SpecialPriceOriginal> originals)
        => rows
            .Where(row => string.IsNullOrEmpty(row.Id)
                       || !originals.TryGetValue(row.Id, out var original)
                       || original != SpecialPriceOriginal.From(row))
            .ToList();

    /// <summary>
    /// 일부만 저장됐을 때 화면에 남길 줄 — 서버에서 다시 받은 목록에, 저장하지 못한 줄은 <b>적은 값 그대로</b> 얹는다
    /// (20261230 결함 97). 서버 목록에 없는 줄(새 줄)은 뒤에 붙인다.
    /// </summary>
    public static List<SpecialPriceItem> KeepTyped(
        IEnumerable<SpecialPriceItem> fromServer,
        IEnumerable<SpecialPriceItem> notSaved)
    {
        var rows = fromServer.ToList();
        foreach (var typed in notSaved)
        {
            var at = string.IsNullOrEmpty(typed.Id) ? -1 : rows.FindIndex(r => r.Id == typed.Id);
            if (at >= 0) rows[at] = typed;
            else rows.Add(typed);
        }

        return rows;
    }

    /// <summary>[저장] 뒤에 보일 글. 하나라도 못 했으면 까닭을 싣고, 하나도 못 했으면 「저장했습니다」를 말하지 않는다.</summary>
    public static (string Text, bool Ok) SaveNotice(int saved, int skipped, IReadOnlyCollection<string> reasons)
    {
        var noItem = skipped > 0 ? $" 품목을 안 고른 {skipped}건은 저장하지 않았습니다." : string.Empty;
        if (reasons.Count == 0) return ($"{saved}건 저장했습니다.{noItem}", skipped == 0);

        var why = string.Join(" ", reasons.Distinct(StringComparer.Ordinal));
        var head = saved == 0
            ? "특별단가를 저장하지 못했습니다."
            : $"{saved}건만 저장되고 {reasons.Count}건은 저장하지 못했습니다.";
        return ($"{head} {why}{noItem} 적은 값은 화면에 남아 있습니다.", false);
    }
}
