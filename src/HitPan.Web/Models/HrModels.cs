namespace HitPan.Web.Models;

/// <summary>20261229 결함 13 — 근태 대리입력에서 고를 직원. 서버 AttendanceProxyCandidateDto 와 짝(#12).</summary>
public sealed class AttendanceProxyCandidateModel
{
    public string EmployeeId { get; set; } = string.Empty;
    public string EmpNo { get; set; } = string.Empty;
    public string EmpName { get; set; } = string.Empty;
    public string? DeptName { get; set; }
    public bool HasUserAccount { get; set; }
}

public class AttendanceModel
{
    public string AttendanceId { get; set; } = string.Empty;
    public string EmployeeId { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public DateTime WorkDate { get; set; }
    public DateTime? CheckIn { get; set; }
    public DateTime? CheckOut { get; set; }
    public decimal? WorkHours { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? Memo { get; set; }

    /// <summary>
    /// 🆕 20260928작4 쿨타임 §6 — 퇴근 기록 출처(추가 · #1). <c>null</c> = 사람 · <c>cooltime</c> = 「자동」 ·
    /// <c>cooltime_blank</c> = 「자동 로그아웃 · 퇴근 빈칸」 · <c>edited</c> = 「고침」.
    /// </summary>
    public string? CheckOutSource { get; set; }
}

/// <summary>🆕 20260928작4 쿨타임 §6 — 퇴근 고치기 이력 한 줄(서버 <c>AttendanceEditHistoryDto</c> 짝).</summary>
public class AttendanceEditHistoryModel
{
    public DateTime ChangedAt { get; set; }
    public string? ChangedByName { get; set; }
    public DateTime? BeforeCheckOut { get; set; }
    public DateTime? AfterCheckOut { get; set; }
    public string? BeforeSource { get; set; }
    /// <summary>지각 · 결근 표시를 바꾼 줄이면 바꾸기 전과 뒤의 표시(20261230 결함 70).</summary>
    public string? BeforeStatus { get; set; }
    public string? AfterStatus { get; set; }
    public string? Reason { get; set; }
}

public class OvertimeModel
{
    public string OvertimeId { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public DateTime WorkDate { get; set; }
    public TimeSpan StartTime { get; set; }
    public TimeSpan EndTime { get; set; }
    public decimal Hours { get; set; }
    public string OvertimeType { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public string Status { get; set; } = string.Empty;

    /// <summary>수당 금액. 0 = 적지 않음. null = 급여를 볼 수 있는 사람이 아니라 서버가 비운 것(20261230 결함 66).</summary>
    public decimal? Amount { get; set; }
    public string AmountDisplay => Amount switch { null => "볼 수 없음", 0m => "-", { } won => won.ToString("#,0") };

    /// <summary>대기 중인 결재 문서가 걸려 있는가(서버가 내려준다).</summary>
    public bool InApproval { get; set; }
    /// <summary>결재 중이어도 이 화면에서 처리할 수 있는가(서버가 내려준다).</summary>
    public bool CanProcess { get; set; }
    /// <summary>승인 · 반려 단추 대신 「결재 중」으로 보일 줄인가. 막는 것은 서버다.</summary>
    public bool ShowInApproval => Status == "pending" && InApproval && !CanProcess;
}

/// <summary>초과근무 신청 창이 미리 보여 주는 시간(20261230 결함 66). 셈은 서버 <c>OvertimeJournalHelper.Hours</c> 와 같다.</summary>
public static class OvertimeTimeText
{
    /// <summary>「다음 날 02:00까지 · 4시간」. 시작과 끝이 같으면 다시 고르라고 알린다.</summary>
    public static string Of(TimeSpan? start, TimeSpan? end)
    {
        if (start is not { } from || end is not { } to) return "";
        if (from == to) return "시작과 종료가 같습니다. 다시 골라 주세요.";
        var nextDay = to < from;
        var hours = Math.Round(((nextDay ? to + TimeSpan.FromDays(1) : to) - from).TotalHours, 1);
        return $"{(nextDay ? "다음 날 " : "")}{to:hh\\:mm}까지 · {hours:0.#}시간";
    }
}

public class CreateOvertimeModel
{
    public DateTime WorkDate { get; set; } = DateTime.Today;
    public TimeSpan StartTime { get; set; } = new(18, 0, 0);
    public TimeSpan EndTime { get; set; } = new(21, 0, 0);
    public string OvertimeType { get; set; } = "weekday";
    public string? Reason { get; set; }
    public decimal Amount { get; set; }
}

public class HrExpenseModel
{
    public string RequestId { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public DateTime RequestDate { get; set; }
    public string Category { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Status { get; set; } = string.Empty;
    /// <summary>반려 사유. 신청한 사람이 왜 반려됐는지 안다(20261230 결함 26).</summary>
    public string? RejectReason { get; set; }
    /// <summary>영수증 파일이 실제로 있는가.</summary>
    public bool HasReceipt { get; set; }
    /// <summary>한 단계라도 승인돼 영수증을 못 바꾸는가(서버가 내려준다).</summary>
    public bool ReceiptLocked { get; set; }
}

public class CreateHrExpenseModel
{
    public DateTime RequestDate { get; set; } = DateTime.Today;
    public string Category { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
}

/// <summary>
/// 경비 신청 결과. 작(2026-08-13) 단계7.
/// </summary>
/// <remarks>
/// 🔴 <b>결재가 실제로 올라갔는지를 사실대로 담는다</b>(단계3 P0-1 교훈).
/// 종전엔 성공 여부만 봐서 "신청 완료" 를 무조건 띄웠고, 결재 설정이 꺼져 있으면
/// 직원은 올라간 줄 아는데 결재함엔 안 떴다.
/// </remarks>
public class CreateHrExpenseResultModel
{
    public string? Id { get; set; }

    /// <summary>결재 문서가 실제로 만들어졌나.</summary>
    public bool ApprovalCreated { get; set; }

    /// <summary>안 올라갔으면 그 이유(사용자 말로). 올라갔으면 null.</summary>
    public string? ApprovalSkipReason { get; set; }

    /// <summary>실패했을 때 서버가 보낸 이유. 예: "마감된 기간입니다".</summary>
    public string? Message { get; set; }
}
