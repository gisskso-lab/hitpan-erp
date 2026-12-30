namespace HitPan.Web.Models;

/// <summary>20261230 결함 69 — 근태 마감 상태. 서버 <c>AttendanceClosingDto</c> 와 같은 이름을 쓴다.</summary>
public class AttendanceClosingModel
{
    public string Month { get; set; } = string.Empty;
    public string Status { get; set; } = "open";
    public int LateCount { get; set; }
    public int AbsentCount { get; set; }
    public string? RequestedByName { get; set; }
    public DateTime? RequestedAt { get; set; }
    public string? DecidedByName { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? RejectReason { get; set; }
    public bool InApproval { get; set; }
    public bool CanProcess { get; set; }

    public bool CanSubmit => Status is "open" or "rejected";

    public string StatusLabel => Status switch
    {
        "open" => "마감 전",
        "pending" => InApproval ? "결재 중" : "대표님 승인 대기",
        "closed" => "마감",
        "rejected" => "반려",
        _ => "-",
    };

    /// <summary>누가 언제 올렸고 처리했는지 한 줄. 없으면 빈 글.</summary>
    public string Detail => Status switch
    {
        "pending" => $"{RequestedByName ?? "-"} 님이 {RequestedAt:yyyy-MM-dd} 에 올림",
        "closed" => $"{DecidedByName ?? "-"} 님이 {DecidedAt:yyyy-MM-dd} 에 승인. 고치면 「마감 뒤 고침」으로 이력에 남습니다.",
        "rejected" => string.IsNullOrWhiteSpace(RejectReason) ? "반려됐습니다. 고친 뒤 다시 올려 주세요." : $"반려 사유: {RejectReason}",
        _ => string.Empty,
    };

    /// <summary>고를 수 있는 달. 지난달부터 열두 달(값 yyyyMM · 보이는 글).</summary>
    public static IReadOnlyList<(string Month, string Label)> Months(DateTime today)
        => Enumerable.Range(1, 12).Select(back => new DateTime(today.Year, today.Month, 1).AddMonths(-back))
            .Select(d => (d.ToString("yyyyMM"), $"{d.Year}년 {d.Month}월")).ToList();
}
