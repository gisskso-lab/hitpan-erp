using System.Data;
using System.Globalization;
using Dapper;
using HitPan.Application.DTOs.Approval;

namespace HitPan.Application.Services;

/// <summary>
/// 결재 상세 창에 보일 업무 문서의 내용을 「이름 · 값」 줄로 읽는다(20261229 결함 18). 읽기만 한다.
/// </summary>
/// <remarks>볼 수 있는 사람인지는 부르는 쪽(<c>ApprovalService.GetDetailForViewerAsync</c>)이 먼저 확인한다.</remarks>
internal static class ApprovalContentReader
{
    public static async Task<List<ApprovalContentDto>> ReadAsync(
        IDbConnection db, string tenantId, string docType, string refId, CancellationToken ct)
    {
        CommandDefinition Cmd(string sql) => new(sql, new { T = tenantId, Id = refId }, cancellationToken: ct);
        var lines = new List<ApprovalContentDto>();
        void Add(string name, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value)) lines.Add(new ApprovalContentDto { Name = name, Value = value.Trim() });
        }

        switch (docType)
        {
            case "leave":
                if (await db.QueryFirstOrDefaultAsync<PeriodRow>(Cmd("""
                    SELECT start_date AS StartDate, end_date AS EndDate, leave_days AS Days, reason AS Reason
                      FROM leave_requests WHERE tenant_id = @T AND request_id = @Id
                    """)).ConfigureAwait(false) is { } leave)
                {
                    Add("기간", Period(leave.StartDate, leave.EndDate));
                    Add("일수", $"{leave.Days:0.#}일");
                    Add("사유", leave.Reason);
                }
                break;

            case "absence":
                if (await db.QueryFirstOrDefaultAsync<PeriodRow>(Cmd("""
                    SELECT start_date AS StartDate, end_date AS EndDate, DATEDIFF(end_date, start_date) + 1 AS Days, reason AS Reason
                      FROM employee_leave_of_absence WHERE tenant_id = @T AND absence_id = @Id
                    """)).ConfigureAwait(false) is { } absence)
                {
                    Add("기간", Period(absence.StartDate, absence.EndDate));
                    Add("일수", $"{absence.Days:0.#}일");
                    Add("사유", absence.Reason);
                }
                break;

            case "overtime":
                if (await db.QueryFirstOrDefaultAsync<OvertimeRow>(Cmd("""
                    SELECT work_date AS WorkDate, start_time AS StartTime, end_time AS EndTime, hours AS Hours, reason AS Reason, amount AS Amount
                      FROM overtime WHERE tenant_id = @T AND overtime_id = @Id
                    """)).ConfigureAwait(false) is { } overtime)
                {
                    Add("날짜", Date(overtime.WorkDate));
                    Add("시각", $@"{overtime.StartTime:hh\:mm} ~ {overtime.EndTime:hh\:mm}");
                    Add("시간", $"{overtime.Hours:0.#}시간");
                    if (overtime.Amount > 0m) Add("수당 금액", Won(overtime.Amount));   // 승인하면 이 금액이 회계장부에 적힌다(결함 66)
                    Add("사유", overtime.Reason);
                }
                break;

            // 경비는 적히는 표가 둘이다. 직원 신청을 먼저 본다.
            case "expense":
                if (await db.QueryFirstOrDefaultAsync<ExpenseRow>(Cmd("""
                    SELECT category AS Category, description AS Description, amount AS Amount
                      FROM hr_expense_requests WHERE tenant_id = @T AND request_id = @Id
                    UNION ALL
                    SELECT category, description, amount + vat_amount
                      FROM expenses WHERE tenant_id = @T AND expense_id = @Id AND is_active = 1
                    """)).ConfigureAwait(false) is { } expense)
                {
                    Add("분류", expense.Category);
                    Add("내용", expense.Description);
                    Add("금액", Won(expense.Amount));
                }
                break;

            case "resignation":
                if (await db.QueryFirstOrDefaultAsync<ResignationRow>(Cmd("""
                    SELECT desired_date AS DesiredDate, reason AS Reason, handover_to AS HandoverTo, handover_note AS HandoverNote
                      FROM resignation_letters WHERE tenant_id = @T AND resignation_id = @Id
                    """)).ConfigureAwait(false) is { } resignation)
                {
                    Add("희망 퇴사일", Date(resignation.DesiredDate));
                    Add("사유", resignation.Reason);
                    Add("인수인계 받을 사람", resignation.HandoverTo);
                    Add("인수인계 내용", resignation.HandoverNote);
                }
                break;

            case "payslip":
                if (await db.QueryFirstOrDefaultAsync<PayslipRow>(Cmd("""
                    SELECT pay_year AS PayYear, pay_month AS PayMonth, total_payment AS TotalPayment,
                           total_deduct AS TotalDeduct, net_payment AS NetPayment
                      FROM payroll_slips WHERE tenant_id = @T AND slip_id = @Id
                    """)).ConfigureAwait(false) is { } payslip)
                {
                    Add("급여 월", $"{payslip.PayYear}년 {payslip.PayMonth}월");
                    Add("지급 합계", Won(payslip.TotalPayment));
                    Add("공제 합계", Won(payslip.TotalDeduct));
                    Add("실지급", Won(payslip.NetPayment));
                }
                break;

            case AttendanceClosingService.DocType:
                if (await db.ExecuteScalarAsync<string?>(Cmd(
                        "SELECT close_month FROM attendance_closing WHERE tenant_id = @T AND closing_id = @Id")).ConfigureAwait(false) is { } month)
                {
                    var first = AttendanceClosingService.ParseMonth(month);
                    var (late, absent) = await AttendanceClosingService.CountMarksAsync(db, tenantId, first, ct).ConfigureAwait(false);
                    Add("마감할 달", AttendanceClosingService.MonthLabel(first));
                    Add("지각", $"{late}건");
                    Add("결근", $"{absent}건");
                }
                break;

            default:
                if (docType.StartsWith("report_", StringComparison.Ordinal)
                    && await db.QueryFirstOrDefaultAsync<ReportRow>(Cmd("""
                        SELECT period_start AS PeriodStart, period_end AS PeriodEnd, content AS Content, cause AS Cause, action_plan AS ActionPlan
                          FROM hr_reports WHERE tenant_id = @T AND report_id = @Id
                        """)).ConfigureAwait(false) is { } report)
                {
                    Add("기간", Period(report.PeriodStart, report.PeriodEnd));
                    Add("내용", report.Content);
                    Add("원인", report.Cause);
                    Add("재발방지 대책", report.ActionPlan);
                }
                break;
        }

        return lines;
    }

    private static string Date(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string Period(DateTime from, DateTime to) => from.Date == to.Date ? Date(from) : $"{Date(from)} ~ {Date(to)}";
    private static string Won(decimal amount) => amount.ToString("N0", CultureInfo.InvariantCulture) + "원";

    private sealed class PeriodRow
    {
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public decimal Days { get; set; }
        public string? Reason { get; set; }
    }

    private sealed class OvertimeRow
    {
        public DateTime WorkDate { get; set; }
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
        public decimal Hours { get; set; }
        public decimal Amount { get; set; }
        public string? Reason { get; set; }
    }

    private sealed class ExpenseRow
    {
        public string? Category { get; set; }
        public string? Description { get; set; }
        public decimal Amount { get; set; }
    }

    private sealed class ResignationRow
    {
        public DateTime DesiredDate { get; set; }
        public string? Reason { get; set; }
        public string? HandoverTo { get; set; }
        public string? HandoverNote { get; set; }
    }

    private sealed class PayslipRow
    {
        public int PayYear { get; set; }
        public int PayMonth { get; set; }
        public decimal TotalPayment { get; set; }
        public decimal TotalDeduct { get; set; }
        public decimal NetPayment { get; set; }
    }

    private sealed class ReportRow
    {
        public DateTime PeriodStart { get; set; }
        public DateTime PeriodEnd { get; set; }
        public string? Content { get; set; }
        public string? Cause { get; set; }
        public string? ActionPlan { get; set; }
    }
}
