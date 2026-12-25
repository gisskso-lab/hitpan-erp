using System.Globalization;
using System.Security.Claims;

namespace HitPan.Web.Services;

/// <summary>
/// 하루 브리핑 창의 두 규칙 — 「그날 닫았다」 표시의 이름과 인사말 (DC-753 · DF-E-378-— · ⑵).
/// Blazor 의존이 없는 순수 C# — 시험이 직접 부른다(ErpTextBandGateTests).
/// </summary>
/// <remarks>표시를 쓰는 쪽(DailyBriefingModal)과 읽는 쪽(Dashboard)이 이름을 따로 적으면 닫아도 다시 뜬다. 그래서 여기 한 곳에만 둔다.</remarks>
public static class DailyBriefingRule
{
    /// <summary>
    /// 이 PC 에 남기는 표시의 이름. 날짜와 로그인한 사람으로 가른다 — 여럿이 쓰는 PC 에서 한 사람이 닫아도 다른 사람에게는 뜬다.
    /// </summary>
    public static string DismissedKey(ClaimsPrincipal? user, DateTime day)
        => $"hitpan_briefing_dismissed_{day.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}_{user?.FindFirst("user_id")?.Value}";

    /// <summary>시간대 인사 + 로그인한 사람 이름(대시보드 인사말과 같은 이름). 이름을 모르면 시간대 인사만.</summary>
    /// <param name="timeGreeting">쉼표로 끝나는 시간대 인사. 예: <c>좋은 아침이에요,</c></param>
    public static string Greeting(string timeGreeting, ClaimsPrincipal? user)
    {
        var name = user?.FindFirst("name")?.Value ?? user?.FindFirst(ClaimTypes.Name)?.Value;
        return string.IsNullOrWhiteSpace(name) ? timeGreeting.TrimEnd(',') : $"{timeGreeting} {name}님";
    }
}
