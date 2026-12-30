using HitPan.Web.Models;

namespace HitPan.Web.Helpers;

/// <summary>근태 표시(정상 · 지각 · 결근)의 이름과 고친 기록 한 줄. 20261230 결함 70.</summary>
public static class AttendanceStatusText
{
    /// <summary>사람이 고를 수 있는 표시.</summary>
    public static readonly (string Code, string Label)[] Choices = [("late", "지각"), ("absent", "결근"), ("normal", "정상")];

    public static string Label(string? status) => status switch
    {
        null or "" => "기록 없음",
        "normal" => "정상",
        "late" => "지각",
        "early_leave" => "조퇴",
        "absent" => "결근",
        "leave" => "휴가",
        _ => status
    };

    /// <summary>표시를 바꾼 기록이면 「정상 → 지각」, 퇴근을 고친 기록이면 「18:00 → 18:40」.</summary>
    public static string Change(AttendanceEditHistoryModel h) => h.AfterStatus is null
        ? $"{h.BeforeCheckOut?.ToString("HH:mm") ?? "빈칸"} → {h.AfterCheckOut?.ToString("HH:mm") ?? "-"}"
        : $"{Label(h.BeforeStatus)} → {Label(h.AfterStatus)}";
}
