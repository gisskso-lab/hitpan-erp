using HitPan.Application.DTOs.Approval;

namespace HitPan.Application.DTOs.Employee;

/// <summary>20261230 결함 69 — 한 달의 근태 마감 상태. 줄이 없는 달은 <c>open</c>(마감 전)이다.</summary>
public class AttendanceClosingDto : IApprovalRow
{
    /// <summary>yyyyMM</summary>
    public string Month { get; set; } = string.Empty;
    /// <summary><c>open</c> · <c>pending</c> · <c>closed</c> · <c>rejected</c></summary>
    public string Status { get; set; } = "open";
    public int LateCount { get; set; }
    public int AbsentCount { get; set; }
    public string? RequestedByName { get; set; }
    public DateTime? RequestedAt { get; set; }
    public string? DecidedByName { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? RejectReason { get; set; }
    public bool InApproval { get; set; }
    /// <summary>보는 사람이 이 화면에서 승인 · 반려할 수 있는가. 막는 것은 서버다.</summary>
    public bool CanProcess { get; set; }
}

/// <summary>마감 올리기. 회사와 올린 사람은 로그인 정보로만 정한다(#2).</summary>
public class SubmitAttendanceClosingRequest
{
    public string Month { get; set; } = string.Empty;
}

/// <summary>근태 화면에서 마감 승인 · 반려.</summary>
public class DecideAttendanceClosingRequest
{
    public string Month { get; set; } = string.Empty;
    /// <summary><c>approved</c> · <c>rejected</c></summary>
    public string Action { get; set; } = string.Empty;
    public string? Reason { get; set; }
}
