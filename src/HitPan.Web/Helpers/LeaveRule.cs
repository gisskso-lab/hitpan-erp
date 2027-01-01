namespace HitPan.Web.Helpers;

/// <summary>
/// 휴가 신청 창 셋(「휴가·연차 관리」의 신청 창 둘 · 사원관리)이 함께 쓰는 셈과 글. 20261230 결함 72 · 73 · 74.
/// </summary>
/// <remarks>
/// 일수는 날짜를 바꿨을 때만 다시 제안한다. 그 뒤 사람이 고친 값은 신청할 때도 그대로 보낸다.
/// 거절과 알림의 기준은 서버(<c>LeaveRequestService</c>)와 같다 — 시험이 둘을 나란히 본다.
/// </remarks>
public static class LeaveRule
{
    /// <summary>일수 칸 아래에 늘 보이는 안내.</summary>
    public const string DaysHelp = "월요일부터 금요일까지만 셉니다. 공휴일이 있으면 고쳐 주세요.";

    /// <summary>한 번에 신청할 수 있는 일수. 서버(<c>LeaveRequestService.MaxDays</c>)와 같다.</summary>
    public const int MaxDays = 99;

    /// <summary>시작일과 종료일 사이의 월 ~ 금 날수. 날짜가 비었거나 거꾸로면 0.</summary>
    public static decimal SuggestDays(DateTime? start, DateTime? end)
    {
        if (start is not { } from || end is not { } to) return 0m;
        var days = 0m;
        for (var day = from.Date; day <= to.Date; day = day.AddDays(1))
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) days++;
        return days;
    }

    /// <summary>신청하기 전에 고쳐야 할 것. 없으면 null.</summary>
    public static string? Problem(DateTime? start, DateTime? end, decimal days)
    {
        if (start is null || end is null) return "시작일과 종료일을 선택하세요.";
        if (end.Value.Date < start.Value.Date) return "종료일이 시작일보다 앞입니다. 날짜를 다시 골라 주세요.";
        if (days != decimal.Truncate(days)) return "휴가는 1일 단위로 신청합니다. 일수를 고쳐 주세요.";
        if (days > MaxDays) return $"한 번에 {MaxDays}일까지 신청할 수 있습니다.";
        return days < 1m ? "주말만 골랐거나 일수가 비었습니다. 쉬는 일수를 적어 주세요." : null;
    }

    /// <summary>연차가 남은 일수를 넘으면 알리는 글. 막지 않는다. 연차가 아니거나 남은 일수를 모르면 null.</summary>
    public static string? OverText(string? leaveType, decimal days, decimal? remaining)
    {
        if (leaveType != "annual" || remaining is not { } left || days <= left) return null;
        return left > 0m
            ? $"남은 {left:0.#}일보다 {days - left:0.#}일 많습니다. 신청은 됩니다."
            : "남은 연차가 없습니다. 신청은 됩니다.";
    }

    /// <summary>카드의 일수. 값이 없으면 「-」.</summary>
    public static string Days(decimal? days) => days?.ToString("0.#") ?? "-";

    /// <summary>휴가 종류의 이름. 반차는 더 신청할 수 없지만 옛 기록은 「반차」로 보인다.</summary>
    public static string TypeLabel(string type) => type switch
    {
        "annual" => "연차",
        "half" => "반차",
        "sick" => "병가",
        "personal" => "개인사유",
        "bereavement" => "경조사",
        "special" => "특별휴가",
        "official" => "공가",
        _ => type
    };
}
