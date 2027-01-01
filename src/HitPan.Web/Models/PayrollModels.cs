namespace HitPan.Web.Models;

/// <summary>
/// 급여 명세 화면 모델. 작(2026-08-13) 그룹웨어 단계8.
/// </summary>
/// <remarks>
/// 🔴 사장님(2026-08-13): <i>"급여는 자동계산하지 말고 수동으로 int값 직접 받아서 입력하는게 가장 깔끔함"</i>
///
/// ⚠️ Web 은 Application 을 참조하지 않으므로 이름표가 <b>양쪽에 있다</b>.
/// 코드값을 바꾸면 두 곳을 같이 고쳐야 한다(게이트: PayrollGuardTests 가 어긋남을 잡는다).
/// </remarks>
public sealed class PayrollSlipModel
{
    public string SlipId { get; set; } = "";
    public string EmployeeId { get; set; } = "";
    public string EmployeeName { get; set; } = "";
    public string? DeptName { get; set; }

    public int PayYear { get; set; }
    public int PayMonth { get; set; }
    public DateTime? PayDate { get; set; }

    public decimal TotalPayment { get; set; }
    public decimal TotalDeduct { get; set; }
    public decimal NetPayment { get; set; }

    public string Status { get; set; } = "draft";
    public string StatusDisplay => PayrollStatusLabels.Of(Status);

    public string? ConfirmedBy { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public string? AbsenceId { get; set; }
    public string? Memo { get; set; }
    public DateTime CreatedAt { get; set; }

    public List<PayrollSlipLineModel> Lines { get; set; } = new();

    public string PeriodDisplay => $"{PayYear}년 {PayMonth}월분";

    public string StatusColor => Status switch
    {
        "confirmed" => "Info",
        "paid" => "Success",
        "cancelled" => "Default",
        _ => "Warning",
    };

    /// <summary>지급했다가 취소한 명세. 보기만 한다.</summary>
    public bool IsVoided { get; set; }

    /// <summary>확정했는데 아직 지급할 수 없는 까닭. null = 지급할 수 있다. 판정은 서버가 한다.</summary>
    public string? PayBlock { get; set; }

    /// <summary>지급이 막힌 까닭과 다음에 할 일(서버가 준 글).</summary>
    public string? PayBlockText { get; set; }

    public string PayBlockDisplay => PayBlock switch
    {
        null => "",
        "pending" => "결재 대기",
        "rejected" => "결재 반려",
        _ => "결재 안 올라감",
    };

    public bool CanEdit => Status is "draft" || (Status is "confirmed" && PayBlock is not (null or "pending"));
    public bool CanConfirm => Status is "draft";
    public bool CanPay => Status is "confirmed" && PayBlock is null;
    public bool CanCancel => Status is "draft" or "confirmed" or "paid";

    /// <summary>[명세서 받기]를 그리나. 받을 수 있는지(본인 · 급여 담당 · 결재)는 서버가 다시 본다(결함 67).</summary>
    public bool CanDownload => Status is "confirmed" or "paid";

    /// <summary>휴직이 걸린 달인가. 화면이 표시해 담당자가 지나치지 않게 한다.</summary>
    public bool HasAbsence => !string.IsNullOrWhiteSpace(AbsenceId);
}

/// <summary>급여 항목 한 줄. 🔴 이름도 사람이 적는다.</summary>
public sealed class PayrollSlipLineModel
{
    public string LineId { get; set; } = "";
    public string SlipId { get; set; } = "";
    public string LineType { get; set; } = "payment";
    public string ItemName { get; set; } = "";
    public decimal Amount { get; set; }
    public int SortOrder { get; set; }
    public bool IsTaxable { get; set; } = true;
    public string? Memo { get; set; }

    /// <summary>이 항목이 옮겨 온 초과근무(20261230 결함 66). 손으로 적은 항목이면 null.</summary>
    public string? OvertimeId { get; set; }
}

/// <summary>급여에 넣자고 보여 주는 승인 초과근무 한 건. 서버 <c>PayrollOvertimeDto</c> 와 짝(#12).</summary>
public sealed class PayrollOvertimeModel
{
    public string OvertimeId { get; set; } = "";
    public DateTime WorkDate { get; set; }
    public decimal Hours { get; set; }
    public decimal Amount { get; set; }

    /// <summary>이미 넣어 둔 이 달 명세. 아직 안 넣었으면 null.</summary>
    public string? SlipId { get; set; }

    /// <summary>[지급 항목으로 추가]를 눌렀을 때 들어가는 줄. 금액은 담당자가 고칠 수 있다.</summary>
    public PayrollSlipLineModel ToLine() => new()
    {
        LineType = "payment", ItemName = $"초과근무수당({Hours:0.#}시간)", Amount = Amount, IsTaxable = true, OvertimeId = OvertimeId,
    };
}

/// <summary>급여 명세 저장 요청.</summary>
public sealed class SavePayrollSlipModel
{
    public string? SlipId { get; set; }
    public string EmployeeId { get; set; } = "";
    public int PayYear { get; set; } = DateTime.Today.Year;
    public int PayMonth { get; set; } = DateTime.Today.Month;
    public DateTime? PayDate { get; set; }
    public string? Memo { get; set; }
    public List<PayrollSlipLineModel> Lines { get; set; } = new();
}

/// <summary>
/// 그 달 급여를 만들 때 참고할 것들. 🔴 자동으로 채우지 않는다.
/// </summary>
public sealed class PayrollContextModel
{
    public string EmployeeId { get; set; } = "";
    public string EmployeeName { get; set; } = "";
    public string? DeptName { get; set; }
    public string? Position { get; set; }
    public string WorkStatus { get; set; } = "active";

    public string? AbsenceId { get; set; }
    public decimal? AbsencePayAmount { get; set; }
    public string? AbsenceReason { get; set; }
    public DateTime? AbsenceStart { get; set; }
    public DateTime? AbsenceEnd { get; set; }

    public string? ExistingSlipId { get; set; }
    public string? ExistingStatus { get; set; }

    public List<string> Notes { get; set; } = new();

    /// <summary>그 달 말일까지 근무한 승인 초과근무(금액 있는 것).</summary>
    public List<PayrollOvertimeModel> Overtimes { get; set; } = new();

    /// <summary>지금 고치는 명세에 아직 없는 초과근무. 넣었다가 지운 줄은 다시 나온다(20261230 결함 66).</summary>
    public List<PayrollOvertimeModel> OvertimesToAdd(SavePayrollSlipModel edit) =>
        Overtimes.Where(o => (o.SlipId is null || o.SlipId == edit.SlipId) && edit.Lines.All(l => l.OvertimeId != o.OvertimeId)).ToList();

    public string WorkStatusDisplay => WorkStatusLabels.Of(WorkStatus);
    public bool HasSlip => !string.IsNullOrWhiteSpace(ExistingSlipId);
    public bool IsOnAbsence => !string.IsNullOrWhiteSpace(AbsenceId);
}

/// <summary>퇴직금. 🔴 금액을 사람이 넣는다.</summary>
public sealed class SeverancePaymentModel
{
    public string SeveranceId { get; set; } = "";
    public string EmployeeId { get; set; } = "";
    public string EmployeeName { get; set; } = "";
    public string? DeptName { get; set; }

    public DateTime JoinDate { get; set; }
    public DateTime ResignDate { get; set; }
    public int ServiceDays { get; set; }

    public decimal AvgWage { get; set; }
    public decimal SeveranceAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal NetAmount { get; set; }

    public string PayType { get; set; } = "direct";
    public string PayTypeDisplay => SeverancePayTypeLabels.Of(PayType);
    public DateTime? PayDate { get; set; }

    public string Status { get; set; } = "draft";
    public string StatusDisplay => PayrollStatusLabels.Of(Status);

    public string? CalcBasis { get; set; }
    public string? Memo { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public DateTime CreatedAt { get; set; }

    public decimal ServiceYears => ServiceDays > 0 ? Math.Round(ServiceDays / 365.25m, 2) : 0m;
    public bool CanEdit => Status is "draft";
    public bool CanConfirm => Status is "draft";

    /// <summary>확정한 것만 취소한다. 취소한 건은 보기만 한다(20261230 결함 65).</summary>
    public bool CanCancel => Status is "confirmed";

    /// <summary>운용기관이 준 돈인가. 확정해도 회계장부에 적지 않는다.</summary>
    public bool IsFundPaid => SeverancePayTypeLabels.IsCompanyPaid(PayType) == false;

    /// <summary>확정하기 전에 묻는 글. 지급일이 있어야 확정하는 것은 회사가 낸 돈뿐이다.</summary>
    public string ConfirmQuestion
        => $"{EmployeeName} 님의 퇴직금 {SeveranceAmount:#,0}원(실지급 {NetAmount:#,0}원)을 확정합니까? "
           + (IsFundPaid ? "운용기관관리라서 기록만 하고 회계장부에는 적지 않습니다. "
               : SeveranceAmount == 0m ? "0원이라 회계장부에는 적지 않습니다. "
               : $"{PayDate:yyyy-MM-dd} 날짜로 회계장부에 기록됩니다. ")
           + "확정하면 고칠 수 없습니다.";

    /// <summary>확정을 취소하기 전에 묻는 글. 앞서 장부에 적힌 운용기관관리 건도 있어 반대 기록을 함께 알린다.</summary>
    public string CancelQuestion
        => (IsFundPaid ? $"{EmployeeName} 님의 퇴직금 확정을 취소합니다. 회계장부에 적힌 기록이 있으면 반대 기록이 남습니다. "
               : SeveranceAmount == 0m ? $"{EmployeeName} 님의 퇴직금 확정을 취소합니다. 0원이라 회계장부에 적힌 것이 없어 반대 기록도 없습니다. "
               : $"{EmployeeName} 님의 퇴직금 확정을 취소하면 회계장부에 반대 기록이 남습니다. ")
           + "다시 낼 때는 [퇴직금 등록] 으로 새로 만듭니다. 취소합니까?";
}

/// <summary>퇴직금 창에서 고르는 사원(퇴사자 포함). 서버 <c>SeveranceEmployeeDto</c> 와 짝(#12).</summary>
public sealed class SeveranceEmployeeModel
{
    public string EmployeeId { get; set; } = "";
    public string EmployeeName { get; set; } = "";
    public string? DeptName { get; set; }
    public DateTime JoinDate { get; set; }
    public DateTime? ResignDate { get; set; }
    public bool IsActive { get; set; }
    public int RecentMonths { get; set; }
    public decimal RecentPayTotal { get; set; }
    public string? RecentFrom { get; set; }
    public string? RecentTo { get; set; }
    public int LiveCount { get; set; }

    /// <summary>근속일수의 제안값(첫날과 끝날을 다 센다). 고칠 수 있다. 날짜가 비었거나 거꾸로면 0.</summary>
    public static int SuggestServiceDays(DateTime? join, DateTime? resign)
        => join is { } from && resign is { } to && to.Date >= from.Date ? (to.Date - from.Date).Days + 1 : 0;
}

/// <summary>퇴직금 저장 요청.</summary>
public sealed class SaveSeveranceModel
{
    public string? SeveranceId { get; set; }
    public string EmployeeId { get; set; } = "";
    public DateTime JoinDate { get; set; } = DateTime.Today;
    public DateTime ResignDate { get; set; } = DateTime.Today;
    public int ServiceDays { get; set; }
    public decimal AvgWage { get; set; }
    public decimal SeveranceAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public string PayType { get; set; } = "direct";
    public DateTime? PayDate { get; set; }
    public string? CalcBasis { get; set; }
    public string? Memo { get; set; }
}

/// <summary>진행 단계 이름표. ⚠️ Application 쪽과 같아야 한다.</summary>
public static class PayrollStatusLabels
{
    private static readonly Dictionary<string, string> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        ["draft"] = "작성중",
        ["confirmed"] = "확정",
        ["paid"] = "지급완료",
        ["cancelled"] = "취소",
    };

    public static IReadOnlyDictionary<string, string> All => Map;

    /// <summary>모르는 값은 그대로 돌려준다 — 뭉개면 잘못된 값이 정상으로 보인다.</summary>
    public static string Of(string? code)
        => string.IsNullOrWhiteSpace(code) ? "" : (Map.TryGetValue(code, out var v) ? v : code);
}

/// <summary>급여 항목 구분 이름표. ⚠️ Application 쪽과 같아야 한다.</summary>
public static class PayrollLineTypeLabels
{
    private static readonly Dictionary<string, string> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        ["payment"] = "지급",
        ["deduct"] = "공제",
    };

    public static IReadOnlyDictionary<string, string> All => Map;

    public static string Of(string? code)
        => string.IsNullOrWhiteSpace(code) ? "" : (Map.TryGetValue(code, out var v) ? v : code);
}

/// <summary>퇴직금 지급 방식 두 가지. ⚠️ Application 쪽과 같아야 한다.</summary>
public static class SeverancePayTypeLabels
{
    /// <summary>자사관리 — 회사 통장에서 나간 돈(IRP 계좌로 보낸 것 포함). 확정하면 회계장부에 적는다.</summary>
    public const string Company = "direct";

    /// <summary>운용기관관리 — 퇴직연금 운용기관이 준 돈. 기록만 하고 회계장부에 적지 않는다.</summary>
    public const string Fund = "fund";

    /// <summary>고를 수 있는 둘.</summary>
    private static readonly Dictionary<string, string> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        ["direct"] = "자사관리",
        ["fund"] = "운용기관관리",
    };

    /// <summary>옛 값이 지금의 어느 방식인가. 저장된 옛 값은 고치지 않고 읽을 때만 잇는다.</summary>
    private static readonly Dictionary<string, string> Old = new(StringComparer.OrdinalIgnoreCase)
    {
        ["irp"] = Company,
        ["db"] = Fund,
        ["dc"] = Fund,
    };

    public static IReadOnlyDictionary<string, string> All => Map;

    /// <summary>지금의 두 값 가운데 하나로 바꾼다. 모르는 값 · 빈 값이면 null.</summary>
    public static string? Normalize(string? code)
        => string.IsNullOrWhiteSpace(code) ? null
            : Old.TryGetValue(code, out var now) ? now
            : string.Equals(code, Fund, StringComparison.OrdinalIgnoreCase) ? Fund
            : string.Equals(code, Company, StringComparison.OrdinalIgnoreCase) ? Company : null;

    /// <summary>회사가 낸 돈인가(= 회계장부에 적는가). 모르는 값 · 빈 값이면 null 이고, 어느 쪽으로도 보지 않는다.</summary>
    public static bool? IsCompanyPaid(string? code) => Normalize(code) switch { Company => true, Fund => false, _ => null };

    /// <summary>모르는 값은 그대로 돌려준다 — 뭉개면 잘못된 값이 정상으로 보인다.</summary>
    public static string Of(string? code)
        => string.IsNullOrWhiteSpace(code) ? "" : (Map.TryGetValue(Normalize(code) ?? code, out var v) ? v : code);
}

// ══════════════════════════════════════════════════════════════════════
//  급여명세서 일괄 메일발송 — 20260826작6 W6
// ══════════════════════════════════════════════════════════════════════

/// <summary>발송 대상 한 사람 — <b>보낼 수 있는지</b>와 <b>못 보내면 왜인지</b>.</summary>
/// <remarks>
/// 🔴 <c>RecipientEmail</c> 을 <b>그대로 보여준다</b> — 경리가 눈으로 오입력을 잡는다.
/// 오입력이면 <b>남의 메일함에 그 직원 연봉</b>이 간다.
/// </remarks>
public class PayslipSendTargetModel
{
    public string SlipId { get; set; } = string.Empty;
    public string EmployeeId { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public string? DeptName { get; set; }
    public string? RecipientEmail { get; set; }
    public bool CanSend { get; set; }
    public string? BlockReason { get; set; }
    public string BlockReasonLabel { get; set; } = string.Empty;
}

/// <summary>발송 전 확인 화면이 받는 것.</summary>
public class PayslipSendPreviewModel
{
    public int Year { get; set; }
    public int Month { get; set; }
    public bool ApprovalRequired { get; set; }
    public List<PayslipSendTargetModel> Targets { get; set; } = new();

    public int SendableCount => Targets.Count(t => t.CanSend);
    public int BlockedCount => Targets.Count(t => !t.CanSend);
}

/// <summary>발송 결과 한 건.</summary>
public class PayslipSendResultItemModel
{
    public string SlipId { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public string? RecipientEmail { get; set; }
    public bool Success { get; set; }
    public string? Error { get; set; }
}

/// <summary>일괄 발송 결과. 🔴 <b>뭉뚱그린 "발송 완료" 가 아니다</b>.</summary>
public class SendPayslipMailResultModel
{
    public List<PayslipSendResultItemModel> Items { get; set; } = new();

    public int SuccessCount => Items.Count(i => i.Success);
    public int FailedCount => Items.Count(i => !i.Success);

    /// <summary>실패한 명세서 id — <b>실패분만 재발송</b>할 때 그대로 다시 넘긴다.</summary>
    public List<string> FailedSlipIds => Items.Where(i => !i.Success).Select(i => i.SlipId).ToList();
}
