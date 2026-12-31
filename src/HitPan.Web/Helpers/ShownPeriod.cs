namespace HitPan.Web.Helpers;

/// <summary>
/// 지금 화면의 표가 어느 기간의 것인지(20261231). 인쇄와 엑셀의 머리글에 쓴다.
/// 날짜 칸의 값을 바로 쓰면, 날짜만 바꾸고 [조회]하지 않은 채 뽑은 종이에 자료와 다른 기간이 적힌다.
/// </summary>
public sealed class ShownPeriod
{
    private (DateTime? From, DateTime? To)? _period;

    /// <summary>자료를 읽어 표에 넣은 바로 뒤에 부른다. 부른 때의 날짜를 넘긴다(기다리는 사이 날짜 칸이 바뀔 수 있다).</summary>
    public void Loaded((DateTime? From, DateTime? To) asked) => _period = asked;

    /// <summary>못 읽어 표를 비웠다. 앞 기간이 0건이라고 적히지 않게 한다.</summary>
    public void Failed() => _period = null;

    public override string ToString()
        => _period is { } p ? $"{p.From:yyyy-MM-dd} ~ {p.To:yyyy-MM-dd}" : "조회하지 못함";
}
