using HitPan.Contracts;

namespace HitPan.Application.Services;

/// <summary>반품 줄이 원래 줄에서 가져갈 몫을 정한다(20261230 D9 2번). 판매반품 · 매입반품의 저장과 확정이 같이 쓴다.</summary>
/// <remarks>
/// 줄마다 원 단위로 하면 세 번에 나눠 돌려준 세금이 33 · 33 · 33 이 되어 원래의 100 과 1원이 어긋난다.
/// 그래서 남은 수량을 다 돌려주는 줄은 남은 금액을 가져간다(34). 그 앞의 줄도 남은 금액을 넘지 않는다. 부르는 쪽이 원 전표를 잠근 뒤에 부른다.
/// </remarks>
internal static class ReturnShare
{
    /// <summary>원래 줄 · 다른 반품 줄 · 이번 반품 줄을 같은 꼴로 담는다.</summary>
    internal sealed class Line
    {
        /// <summary>원래 줄은 제 번호, 반품 줄은 가리키는 원래 줄 번호(없을 수 있다).</summary>
        public string? LineId { get; init; }
        public string? ItemId { get; init; }
        public decimal Qty { get; init; }
        /// <summary>이번 반품 줄은 저장할 때만 채운다. 비어 있으면(확정) 공급가를 고치지 않는다.</summary>
        public decimal? UnitPrice { get; init; }
        public decimal Supply { get; init; }
        public decimal Vat { get; init; }
    }

    /// <summary>이번 반품 줄마다 세금 셈에 넘길 값을 차례대로 만든다. 공급가는 <see cref="LineTaxInput.Supply"/> 에 담겨 나온다.</summary>
    /// <param name="sold">원 전표의 줄.</param>
    /// <param name="others">같은 원 전표를 돌려준 다른 반품의 줄. 취소 · 삭제한 반품과 이번 반품은 뺀 것이다.</param>
    /// <param name="lines">이번 반품의 줄.</param>
    internal static List<LineTaxInput> Build(IReadOnlyList<Line> sold, IReadOnlyList<Line> others, IReadOnlyList<Line> lines)
    {
        var supplies = lines.Select(x => x.Supply).ToArray();
        var inputs = new List<LineTaxInput>(lines.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var sameItem = sold.Where(r => Same(r.ItemId, line.ItemId)).ToList();
            if (sameItem.Count == 0)
            {
                inputs.Add(new LineTaxInput(line.ItemId, line.Supply, line.Vat));
                continue;
            }

            // 원래 줄 번호가 없거나 맞지 않으면 같은 품목을 한 덩어리로 본다. 그 품목이 한 줄뿐이면 그 줄이다.
            string? SourceOf(Line x) => sameItem.Count == 1 ? sameItem[0].LineId : sameItem.FirstOrDefault(r => Same(r.LineId, x.LineId))?.LineId;
            var source = SourceOf(line);
            var origin = source is null ? sameItem : sameItem.Where(r => Same(r.LineId, source)).ToList();
            var supply = origin.Sum(r => r.Supply);
            var vat = origin.Sum(r => r.Vat);

            var done = others.Where(x => Same(x.ItemId, line.ItemId)).ToList();
            var mine = Enumerable.Range(0, lines.Count).Where(n => Same(lines[n].ItemId, line.ItemId)).ToList();
            // 줄 번호가 있는 반품과 없는 반품이 섞이면 어느 줄이 얼마나 남았는지 알 수 없다 → 비율로만 셈한다.
            var mixed = done.Concat(mine.Select(n => lines[n])).Any(x => (SourceOf(x) is null) != (source is null));
            if (!mixed)
            {
                done = done.Where(x => Same(SourceOf(x), source)).ToList();
                mine = mine.Where(n => Same(SourceOf(lines[n]), source)).ToList();
            }

            var count = done.Count + mine.Count;
            // 이 줄로 원래 줄을 다 돌려주는가. 한 전표에 같은 줄이 여럿이면 마지막 줄이 나머지를 가져간다.
            var takesRest = !mixed && mine[^1] == i && origin.Sum(r => r.Qty) == done.Sum(x => x.Qty) + mine.Sum(n => lines[n].Qty);
            // 공급가는 저장할 때만, 단가가 원래와 같을 때만 맞춘다. 값을 달리한 반품은 적은 대로 둔다.
            if (!mixed && line.UnitPrice is { } price && origin.All(r => r.UnitPrice == price))
                supplies[i] = Take(line.Supply, supply - done.Sum(x => x.Supply) - mine.Where(n => n < i).Sum(n => supplies[n]), count, takesRest);

            inputs.Add(new LineTaxInput(line.ItemId, supplies[i], line.Vat, supply, vat, mixed ? null : new ReturnRemainder(
                $"{line.ItemId}|{source}".ToUpperInvariant(), vat - done.Sum(x => x.Vat),
                done.Sum(x => x.Supply) + mine.Where(n => n <= i).Sum(n => supplies[n]), count, takesRest)));
        }
        return inputs;
    }

    /// <summary>반품 한 줄이 가져갈 몫. 비율로 셈한 몫이 남은 몫을 넘으면 남은 몫까지만, 마지막 줄은 남은 몫을 가져간다(20261230 판정 10).</summary>
    /// <remarks>
    /// 매번 0.5원을 1원으로 올리면 마지막에 남은 몫이 0원 밑으로 내려가 분개가 거절된다. 그래서 0원 밑으로는 안 내려간다.
    /// 차이가 반품 줄 수(원)보다 크면 끝전이 아니라 값을 달리한 반품이거나 옛 자료다. 그때는 비율로 셈한 몫 그대로다.
    /// </remarks>
    internal static decimal Take(decimal share, decimal left, int returnLines, bool takesRest)
    {
        if (!takesRest && share <= Math.Max(left, 0m)) return share;
        if (Math.Abs(left - share) > returnLines) return share;
        return share >= 0m && left < 0m ? 0m : left;
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
