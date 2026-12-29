namespace HitPan.Application.Services;

/// <summary>
/// 전표를 「고쳐 저장」할 때 줄을 지우고 다시 넣어도 앞 전표(수주 줄 · 발주 줄)와의 이음을 지키는 셈(20261229 결함 33 · 30).
/// </summary>
/// <remarks>
/// 차례: ① 줄 번호가 옛 줄에 있고 품목이 같으면 그 줄이다. 품목이 다르면 이음을 버린다
/// ② 줄 번호가 비었거나 옛 줄에 없으면, 그 품목이 옛 줄과 새 줄에 딱 하나씩일 때만 같은 줄로 본다
/// ③ 둘 이상이면 어느 줄인지 알 수 없으므로 잇지 않는다.
/// </remarks>
public static class DocumentLineLink
{
    /// <summary>지우기 전에 읽은 옛 줄. <paramref name="SourceLineId"/> = 앞 전표의 줄 번호(없으면 null).</summary>
    public sealed record OldLine(string LineId, string ItemId, string? SourceLineId);

    /// <summary>화면이 보낸 줄.</summary>
    public sealed record NewLine(string? LineId, string? ItemId);

    /// <summary>새 줄 하나가 이어받을 것. 둘 다 null 이면 새로 더한 줄이다.</summary>
    public readonly record struct Link(string? LineId, string? SourceLineId);

    /// <summary>새 줄과 같은 차례로 돌려준다. 옛 줄 하나는 새 줄 하나에만 쓴다.</summary>
    public static Link[] Resolve(IReadOnlyList<OldLine> oldLines, IReadOnlyList<NewLine> newLines)
    {
        var byId = oldLines.ToDictionary(x => x.LineId, StringComparer.OrdinalIgnoreCase);
        var oldByItem = oldLines.ToLookup(x => Key(x.ItemId), StringComparer.OrdinalIgnoreCase);
        var newCount = newLines.GroupBy(x => Key(x.ItemId), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new Link[newLines.Count];
        for (var i = 0; i < newLines.Count; i++)
        {
            var line = newLines[i];
            var item = Key(line.ItemId);
            OldLine? match = null;
            if (!string.IsNullOrWhiteSpace(line.LineId) && byId.TryGetValue(line.LineId, out var sent))
            {
                if (string.Equals(Key(sent.ItemId), item, StringComparison.OrdinalIgnoreCase)) match = sent;
            }
            else if (item.Length > 0 && newCount[item] == 1 && oldByItem[item].Take(2).Count() == 1)
            {
                match = oldByItem[item].First();
            }

            if (match is not null && used.Add(match.LineId)) result[i] = new Link(match.LineId, match.SourceLineId);
        }

        return result;
    }

    private static string Key(string? itemId) => itemId?.Trim() ?? string.Empty;
}
