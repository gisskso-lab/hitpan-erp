using System.Data;
using Dapper;

namespace HitPan.Application.Services;

/// <summary>
/// 초과근무의 시간 셈과 회계장부 기록(20261230 결함 66). 초과근무 화면 승인과 결재관리 승인이 같은 함수를 부른다.
/// </summary>
public static class OvertimeJournalHelper
{
    /// <summary>
    /// 방금 승인된 초과근무 한 건을 회계장부에 적는다. 금액을 안 적은(0원) 초과근무는 아무것도 적지 않고 마감도 보지 않는다.
    /// </summary>
    /// <remarks>
    /// 승인 거래 안에서, 상태가 <b>이번에</b> 「승인」으로 바뀐 때만 부른다. 잠그는 차례는 결재 문서 → 초과근무 → 장부다.
    /// 근무일의 달이 마감됐거나 장부에 못 적으면 예외가 나고 승인도 되돌아간다. 같은 건을 두 번 적는 것은 <c>uq_je_source</c> 가 막는다.
    /// </remarks>
    public static async Task PostApprovedAsync(
        IDbConnection db, IDbTransaction tx, string tenantId, string overtimeId, string? actorEmployeeId, CancellationToken ct)
    {
        var row = await db.QueryFirstOrDefaultAsync<OvertimeRow>(new CommandDefinition(
            """
            SELECT o.work_date AS WorkDate, o.amount AS Amount, e.emp_name AS EmpName
              FROM overtime o
              LEFT JOIN employees e ON e.employee_id = o.employee_id AND e.tenant_id = o.tenant_id
             WHERE o.tenant_id = @TenantId AND o.overtime_id = @Id AND o.status = 'approved' AND o.amount > 0
            """,
            new { TenantId = tenantId, Id = overtimeId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        if (row is null) return;

        await AutoJournalHelper.RecordOvertimeAsync(
            db, tx, tenantId, overtimeId, row.WorkDate.Date, row.Amount, actorEmployeeId,
            $"{row.WorkDate:yyyy-MM-dd} {row.EmpName}".Trim(), ct).ConfigureAwait(false);
    }

    /// <summary>초과근무 시간. 끝이 시작보다 빠르면 다음 날 끝난 것으로 본다(22:00 ~ 02:00 = 4시간).</summary>
    /// <remarks>신청 창이 미리 보여 주는 시간(<c>OvertimeTimeText</c>)과 같은 셈이다. 바꾸면 둘을 같이 고친다.</remarks>
    /// <exception cref="InvalidOperationException">시작과 끝이 같거나 하루를 벗어난 시각이다.</exception>
    public static double Hours(TimeSpan start, TimeSpan end)
    {
        var day = TimeSpan.FromDays(1);
        if (start < TimeSpan.Zero || start >= day || end < TimeSpan.Zero || end >= day)
            throw new InvalidOperationException("시작 시각과 종료 시각을 다시 골라 주세요.");
        if (start == end)
            throw new InvalidOperationException("시작 시각과 종료 시각이 같습니다. 다시 골라 주세요.");
        return Math.Round((end > start ? end - start : end + day - start).TotalHours, 1);
    }

    private sealed class OvertimeRow
    {
        public DateTime WorkDate { get; set; }
        public decimal Amount { get; set; }
        public string? EmpName { get; set; }
    }
}
