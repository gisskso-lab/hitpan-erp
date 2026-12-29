namespace HitPan.Web.Services;

/// <summary>
/// 확정은 됐지만 창고에서 모자라게 된 품목을 알리는 글(20261229 결함 42). 확정을 막지 않는다.
/// </summary>
public static class WarehouseShortageText
{
    private const int MaxLines = 5;

    public static string Build(IReadOnlyList<string> warnings)
        => "확정했습니다. " + string.Join(" / ", warnings.Take(MaxLines))
           + (warnings.Count > MaxLines ? $" / 외 {warnings.Count - MaxLines}건" : string.Empty);
}
