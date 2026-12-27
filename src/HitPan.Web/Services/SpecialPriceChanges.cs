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
}
