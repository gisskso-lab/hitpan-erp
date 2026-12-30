using System.Data;
using System.Data.Common;
using Dapper;
using HitPan.Application.DTOs.Payroll;
using HitPan.Application.Interfaces;
using Microsoft.Extensions.Logging;

namespace HitPan.Application.Services;

/// <summary>
/// 급여·퇴직금 구현. 작(2026-08-13) 그룹웨어 단계8.
/// </summary>
/// <remarks>
/// 🔴 <b>이 클래스는 급여를 계산하지 않는다.</b>
/// 사장님(2026-08-13): <i>"급여는 자동계산하지 말고 수동으로 int값 직접 받아서 입력하는게 가장 깔끔함"</i> /
/// <i>"각 고객사 니즈나 사정도 부합시킬 수 있고."</i>
///
/// 4대보험 요율·간이세액표를 우리가 돌리지 않는 이유:
/// <list type="bullet">
///   <item>국민연금 9%→9.5%(2026-01) · 건강보험 7.09%→7.19%(2026-01) ·
///         간이세액표 개정(2026-02) — <b>매년 바뀐다.</b></item>
///   <item>회사마다 상여 주기·수당 종류·비과세 항목이 전부 다르다.</item>
///   <item>틀리면 <b>직원 돈이 틀린다.</b> 되돌리기 어렵다.</item>
/// </list>
///
/// ⇒ 서버가 하는 계산은 <b>줄의 합계</b>뿐이다. 그것도 화면이 보내온 합계를 안 믿기 위해서다 —
///    줄과 합계가 어긋난 명세가 저장되면 명세서와 회계 숫자가 갈라진다.
///
/// 🔴 <b>보호는 권한 계층이 한다</b>(사장님: <i>"권한 계층분리로 급여를 관리해도 충분히 됨"</i>).
/// 금액은 평문이고 컨트롤러가 <c>menu_code='PAYROLL'</c> 로 막는다.
/// </remarks>
public sealed class PayrollService : IPayrollService
{
    /// <summary>
    /// 급여명세서 결재·PDF 문서타입 (20260826작6).
    /// </summary>
    /// <remarks>
    /// 🔴 <b>리터럴을 여기저기 적지 않는다.</b> <c>PdfRenderService.PayslipDocType</c> 하나를 가리킨다 —
    /// 같은 뜻을 서로 다른 자리에 문자열로 적어두면 한쪽만 고쳐져 조용히 갈린다
    /// (8/25 창고분리가 그 병으로 통째로 죽었다).
    /// </remarks>
    private const string PayslipDocType = PdfRenderService.PayslipDocType;

    /// <summary>
    /// 결재 목록에 보일 짧은 참조번호. <b>길이를 가정하지 않는다.</b>
    /// </summary>
    /// <remarks>
    /// ⚠️ 종전엔 <c>slipId[..8]</c> 이었는데 <b>id 가 8자보다 짧으면 그 자리에서 죽었다</b>
    /// (실측에서 잡았다 — <c>ArgumentOutOfRangeException</c>).
    /// 지금은 GUID 라 8자를 넘지만, <b>남의 id 길이를 가정한 코드는 언젠가 터진다.</b>
    /// 더구나 이 호출은 <c>catch</c> 안에서도 쓰여서, 예외 메시지를 만들다 **또 죽는** 자리였다.
    /// </remarks>
    private static string ShortRef(string id) =>
        string.IsNullOrEmpty(id) ? "-" : (id.Length <= 8 ? id : id[..8]);

    private readonly IDbConnection _db;
    private readonly IAuditService? _audit;
    private readonly ILogger<PayrollService>? _logger;

    public PayrollService(IDbConnection db, IAuditService? audit = null, ILogger<PayrollService>? logger = null)
    {
        _db = db;
        _audit = audit;
        _logger = logger;
    }

    // ───────────────────────────────────────────────────────────────
    // 급여 명세 — 조회
    // ───────────────────────────────────────────────────────────────

    private const string SlipSelectSql =
        """
        SELECT
          s.slip_id       AS SlipId,
          s.employee_id   AS EmployeeId,
          e.emp_name      AS EmployeeName,
          d.dept_name     AS DeptName,
          s.pay_year      AS PayYear,
          s.pay_month     AS PayMonth,
          s.pay_date      AS PayDate,
          s.total_payment AS TotalPayment,
          s.total_deduct  AS TotalDeduct,
          s.net_payment   AS NetPayment,
          s.status        AS Status,
          s.confirmed_by  AS ConfirmedBy,
          s.confirmed_at  AS ConfirmedAt,
          s.absence_id    AS AbsenceId,
          s.memo          AS Memo,
          s.created_at    AS CreatedAt,
          (s.void_key <> '') AS IsVoided
        FROM payroll_slips s
        LEFT JOIN employees e   ON e.employee_id = s.employee_id AND e.tenant_id = s.tenant_id
        LEFT JOIN departments d ON d.dept_id = e.dept_id         AND d.tenant_id = s.tenant_id
        """;

    public async Task<List<PayrollSlipDto>> GetSlipsAsync(string tenantId, int year, int month,
        string? employeeId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        var slips = (await _db.QueryAsync<PayrollSlipDto>(new CommandDefinition(
            SlipSelectSql +
            """

            WHERE s.tenant_id = @TenantId
              AND s.pay_year  = @Year
              AND s.pay_month = @Month
              AND (@EmployeeId IS NULL OR s.employee_id = @EmployeeId)
            ORDER BY e.emp_name, s.created_at DESC
            """,
            new { TenantId = tenantId, Year = year, Month = month, EmployeeId = employeeId },
            cancellationToken: ct)).ConfigureAwait(false)).ToList();

        if (slips.Count == 0) return slips;

        // 항목을 한 번에 가져와 붙인다.
        // ⚠️ 명세마다 따로 물어보면 사원 수만큼 왕복한다(N+1) — 급여일에 전 직원을 연다.
        var ids = slips.Select(s => s.SlipId).ToList();
        var lines = (await _db.QueryAsync<PayrollSlipLineDto>(new CommandDefinition(
            """
            SELECT line_id AS LineId, slip_id AS SlipId, line_type AS LineType,
                   item_name AS ItemName, amount AS Amount,
                   sort_order AS SortOrder, is_taxable AS IsTaxable, memo AS Memo,
                   overtime_id AS OvertimeId
            FROM payroll_slip_lines
            WHERE tenant_id = @TenantId AND slip_id IN @Ids
            ORDER BY line_type, sort_order
            """,
            new { TenantId = tenantId, Ids = ids }, cancellationToken: ct)).ConfigureAwait(false))
            .ToList();

        foreach (var slip in slips)
        {
            slip.Lines = lines.Where(l => l.SlipId == slip.SlipId).ToList();
        }

        await FillPayBlockAsync(tenantId, slips, ct).ConfigureAwait(false);
        return slips;
    }

    /// <summary>확정한 명세마다 결재 때문에 지급할 수 없는지 채운다. 지급이 쓰는 판정과 같다.</summary>
    private async Task FillPayBlockAsync(string tenantId, List<PayrollSlipDto> slips, CancellationToken ct)
    {
        var confirmed = slips.Where(s => s.Status == "confirmed").ToList();
        if (confirmed.Count == 0) return;

        var inUse = await IsApprovalInUseAsync(tenantId, ct).ConfigureAwait(false);
        var docs = (await _db.QueryAsync<(string RefId, string Status, DateTime? DecidedAt)>(new CommandDefinition(
            """
            SELECT ref_id AS RefId, status AS Status, completed_at AS DecidedAt
              FROM approval_documents
             WHERE tenant_id = @TenantId AND doc_type = @DocType AND ref_id IN @Ids
            """,
            new { TenantId = tenantId, DocType = PayslipDocType, Ids = confirmed.Select(s => s.SlipId).ToList() },
            cancellationToken: ct)).ConfigureAwait(false)).ToDictionary(d => d.RefId);

        foreach (var slip in confirmed)
        {
            var found = docs.TryGetValue(slip.SlipId, out var doc);
            slip.PayBlock = PayrollPayBlock.Of(found ? doc.Status : null, inUse, slip.ConfirmedAt, found ? doc.DecidedAt : null);
        }
    }

    /// <summary>급여명세서 결재를 쓰는 회사인가(켰고 결재선도 있다). 거래를 열기 전에 부른다.</summary>
    private async Task<bool> IsApprovalInUseAsync(string tenantId, CancellationToken ct)
        => await ApprovalTriggerHelper.DescribeApprovalBlockerAsync(_db, tenantId, PayslipDocType, ct).ConfigureAwait(false) is null;

    /// <summary>잠그고 읽은 명세 한 건.</summary>
    private sealed class LockedSlip
    {
        public string Status { get; set; } = "";
        public string VoidKey { get; set; } = "";
        public string? EmployeeId { get; set; }
        public DateTime? PayDate { get; set; }
        public DateTime? ConfirmedAt { get; set; }
    }

    /// <summary>
    /// 결재 문서를 먼저, 명세를 다음으로 잠그고 읽는다. 지급 · 취소 · 수정이 모두 이 차례다.
    /// </summary>
    /// <remarks>
    /// 잠그지 않는 읽기를 이 앞에 두지 않는다 — 앞 사람이 끝내기를 기다린 뒤에도 옛 장부를 보게 된다.
    /// </remarks>
    /// <returns>없는 명세면 null.</returns>
    private async Task<LockedSlip?> LockSlipAsync(IDbTransaction tx, string tenantId, string slipId, CancellationToken ct)
    {
        await ApprovalLinkHelper.GetStateAsync(_db, tx, tenantId, PayslipDocType, slipId, ct).ConfigureAwait(false);
        return await _db.QueryFirstOrDefaultAsync<LockedSlip>(new CommandDefinition(
            """
            SELECT status AS Status, void_key AS VoidKey, pay_date AS PayDate, confirmed_at AS ConfirmedAt, employee_id AS EmployeeId
              FROM payroll_slips WHERE tenant_id = @TenantId AND slip_id = @SlipId FOR UPDATE
            """,
            new { TenantId = tenantId, SlipId = slipId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
    }

    /// <summary>잠근 확정 명세를 지급할 수 있는지. 목록이 보여 준 판정과 같은 함수를 지난다.</summary>
    private async Task<string?> PayBlockAsync(
        IDbTransaction tx, string tenantId, string slipId, LockedSlip slip, bool approvalInUse, CancellationToken ct)
    {
        var (status, decidedAt) = await _db.QueryFirstOrDefaultAsync<(string? Status, DateTime? DecidedAt)>(new CommandDefinition(
            """
            SELECT status AS Status, completed_at AS DecidedAt FROM approval_documents
             WHERE tenant_id = @TenantId AND doc_type = @DocType AND ref_id = @SlipId
            """,
            new { TenantId = tenantId, DocType = PayslipDocType, SlipId = slipId },
            transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        return PayrollPayBlock.Of(status, approvalInUse, slip.ConfirmedAt, decidedAt);
    }

    private void Rollback(IDbTransaction tx)
    {
        try { tx.Rollback(); }
        catch (Exception ex) { _logger?.LogWarning(ex, "급여 거래 되돌리기 실패"); }
    }

    public async Task<PayrollSlipDto?> GetSlipAsync(string tenantId, string slipId,
        CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        var slip = await _db.QueryFirstOrDefaultAsync<PayrollSlipDto>(new CommandDefinition(
            SlipSelectSql +
            """

            WHERE s.tenant_id = @TenantId AND s.slip_id = @SlipId
            """,
            new { TenantId = tenantId, SlipId = slipId }, cancellationToken: ct)).ConfigureAwait(false);

        if (slip is null) return null;

        slip.Lines = (await _db.QueryAsync<PayrollSlipLineDto>(new CommandDefinition(
            """
            SELECT line_id AS LineId, slip_id AS SlipId, line_type AS LineType,
                   item_name AS ItemName, amount AS Amount,
                   sort_order AS SortOrder, is_taxable AS IsTaxable, memo AS Memo,
                   overtime_id AS OvertimeId
            FROM payroll_slip_lines
            WHERE tenant_id = @TenantId AND slip_id = @SlipId
            ORDER BY line_type, sort_order
            """,
            new { TenantId = tenantId, SlipId = slipId }, cancellationToken: ct)).ConfigureAwait(false))
            .ToList();

        return slip;
    }

    // ───────────────────────────────────────────────────────────────
    // 참고 자료 — 보여만 준다
    // ───────────────────────────────────────────────────────────────

    /// <summary>
    /// 그 달 급여를 만들 때 참고할 것들. 🔴 <b>자동으로 채우지 않는다.</b>
    /// </summary>
    /// <remarks>
    /// 사장님: <i>"휴직시 급여 : 텍스트 박스로 수동입력 → 그러면 자연스럽게 급여, 회계이슈도 해결될듯"</i>
    ///
    /// 단계6 에서 <b>사람이 정해 둔</b> 휴직 급여를 가져와 보여준다.
    /// 급여 명세에 <b>넣지는 않는다</b> — 넣을지 말지는 담당자가 정한다(반자동 원칙).
    /// </remarks>
    public async Task<List<PayrollContextDto>> GetContextAsync(string tenantId, int year, int month,
        CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        var first = new DateTime(year, month, 1);
        var last = first.AddMonths(1).AddDays(-1);

        var rows = (await _db.QueryAsync<PayrollContextDto>(new CommandDefinition(
            """
            SELECT
              e.employee_id  AS EmployeeId,
              e.emp_name     AS EmployeeName,
              d.dept_name    AS DeptName,
              e.position     AS Position,
              e.work_status  AS WorkStatus,
              a.absence_id   AS AbsenceId,
              a.pay_amount   AS AbsencePayAmount,
              a.reason       AS AbsenceReason,
              a.start_date   AS AbsenceStart,
              a.end_date     AS AbsenceEnd,
              s.slip_id      AS ExistingSlipId,
              s.status       AS ExistingStatus
            FROM employees e
            LEFT JOIN departments d
              ON d.dept_id = e.dept_id AND d.tenant_id = e.tenant_id
            LEFT JOIN employee_leave_of_absence a
              ON  a.employee_id = e.employee_id
              AND a.tenant_id   = e.tenant_id
              AND a.status IN ('approved', 'active', 'returned')
              AND a.start_date <= @Last
              AND COALESCE(a.actual_return_date, a.end_date) >= @First
            LEFT JOIN payroll_slips s
              ON  s.employee_id = e.employee_id
              AND s.tenant_id   = e.tenant_id
              AND s.pay_year    = @Year
              AND s.pay_month   = @Month
              AND s.void_key    = ''   -- 지급했다가 취소한 명세까지 이으면 한 사원이 두 줄로 나온다
            WHERE e.tenant_id = @TenantId
              AND e.is_active = 1
            ORDER BY e.emp_name
            """,
            new { TenantId = tenantId, Year = year, Month = month, First = first, Last = last },
            cancellationToken: ct)).ConfigureAwait(false)).ToList();

        // 20261230 결함 66 — 승인된 초과근무. 보여만 주고, 담당자가 눌러야 명세에 들어간다.
        var overtimes = (await _db.QueryAsync<PayrollOvertimeDto>(new CommandDefinition(
            $"""
            SELECT o.overtime_id AS OvertimeId, o.employee_id AS EmployeeId, o.work_date AS WorkDate,
                   o.hours AS Hours, o.amount AS Amount, u.slip_id AS SlipId
              FROM overtime o
              LEFT JOIN ({LiveOvertimeLinksSql}) u ON u.overtime_id = o.overtime_id
             WHERE {PayableOvertimeSql}
               AND (u.slip_id IS NULL OR (u.pay_year = @Year AND u.pay_month = @Month))
             ORDER BY o.work_date, o.created_at
            """,
            new { TenantId = tenantId, Last = last, Year = year, Month = month },
            cancellationToken: ct)).ConfigureAwait(false)).ToLookup(o => o.EmployeeId);

        foreach (var r in rows)
        {
            r.Overtimes = overtimes[r.EmployeeId].ToList();

            // 🔴 담당자가 그냥 지나치면 안 되는 것들을 글로 말해 준다.
            //    막지는 않는다 — 판단은 사람이 한다.
            if (r.AbsenceId is not null)
            {
                r.Notes.Add(
                    $"이 달에 휴직이 있습니다({r.AbsenceStart:yyyy-MM-dd} ~ {r.AbsenceEnd:yyyy-MM-dd})"
                    + (string.IsNullOrWhiteSpace(r.AbsenceReason) ? "" : $" — {r.AbsenceReason}")
                    + $". 정해 둔 지급액은 {r.AbsencePayAmount:#,0}원입니다.");
            }

            if (r.ExistingSlipId is not null)
            {
                r.Notes.Add($"{year}년 {month}월 명세가 이미 있습니다"
                            + $"({PayrollStatusLabels.Of(r.ExistingStatus)}).");
            }
        }

        return rows;
    }

    // ───────────────────────────────────────────────────────────────
    // 초과근무 → 급여 (20261230 결함 66)
    // ───────────────────────────────────────────────────────────────

    /// <summary>급여에 넣을 수 있는 초과근무(승인 · 금액 있음 · <c>@Last</c> 까지 근무). 제안과 알림이 같은 조건을 쓴다.</summary>
    private const string PayableOvertimeSql =
        "o.tenant_id = @TenantId AND o.status = 'approved' AND o.amount > 0 AND o.work_date <= @Last";

    /// <summary>살아 있는(취소 아닌) 명세가 이미 옮겨 간 초과근무. 명세를 취소하면 여기서 빠져 다시 제안된다.</summary>
    private const string LiveOvertimeLinksSql = """
        SELECT l.overtime_id, p.slip_id, p.pay_year, p.pay_month
          FROM payroll_slip_lines l
          JOIN payroll_slips p ON p.tenant_id = l.tenant_id AND p.slip_id = l.slip_id
         WHERE l.tenant_id = @TenantId AND l.overtime_id IS NOT NULL AND p.status <> 'cancelled'
        """;

    /// <summary>이 명세의 사원에게 그 달 말일까지 안 넣은 승인 초과근무가 있으면 알릴 글, 없으면 null. 막지는 않는다.</summary>
    /// <remarks>금액을 손으로 따로 적으면 비용이 두 번 잡힌다. 그것을 알아챌 자리가 여기뿐이라 확정과 지급에서 모두 알린다.</remarks>
    private async Task<string?> LeftOvertimeNoticeAsync(IDbTransaction tx, string tenantId, string slipId, CancellationToken ct)
    {
        var count = await _db.ExecuteScalarAsync<int>(new CommandDefinition(
            $"""
            SELECT COUNT(*)
              FROM payroll_slips s
              JOIN overtime o ON o.employee_id = s.employee_id
              LEFT JOIN ({LiveOvertimeLinksSql}) u ON u.overtime_id = o.overtime_id
             WHERE s.tenant_id = @TenantId AND s.slip_id = @SlipId
               AND {PayableOvertimeSql.Replace("@Last", "LAST_DAY(CONCAT(s.pay_year, '-', LPAD(s.pay_month, 2, '0'), '-01'))")}
               AND u.slip_id IS NULL
            """,
            new { TenantId = tenantId, SlipId = slipId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        return count == 0 ? null
            : $"넣지 않은 승인 초과근무 {count}건이 있습니다. 급여에 이미 손으로 적었으면 비용이 두 번 잡히니 확인해 주세요.";
    }

    private sealed class LinkedOvertime
    {
        public string OvertimeId { get; set; } = "";
        public string EmployeeId { get; set; } = "";
        public string Status { get; set; } = "";
    }

    /// <summary>요청이 가리킨 초과근무를 잠근다. 저장 거래의 <b>첫 문장</b>으로 부른다.</summary>
    /// <remarks>
    /// 같은 초과근무를 두 명세에 동시에 넣으려는 사람은 여기서 줄을 선다. 뒤 사람은 앞 사람이 끝난 뒤에 처음 읽으므로
    /// 아래 확인에서 앞 사람이 넣은 것을 본다. 초과근무를 잠근 채 급여의 결재 문서를 기다리는 길은 있어도 그 반대는 없어 서로 막지 않는다.
    /// </remarks>
    private async Task<List<LinkedOvertime>> LockOvertimesAsync(
        IDbTransaction tx, string tenantId, IReadOnlyCollection<string> ids, CancellationToken ct)
        => ids.Count == 0 ? new List<LinkedOvertime>() : (await _db.QueryAsync<LinkedOvertime>(new CommandDefinition(
            """
            SELECT overtime_id AS OvertimeId, employee_id AS EmployeeId, status AS Status
              FROM overtime WHERE tenant_id = @TenantId AND overtime_id IN @Ids
             ORDER BY overtime_id FOR UPDATE
            """,
            new { TenantId = tenantId, Ids = ids }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false)).ToList();

    /// <summary>같은 회사 · 같은 사원 · 승인됨 · 다른 살아 있는 명세에 없음. 하나라도 아니면 저장하지 않는다.</summary>
    private async Task EnsureOvertimesUsableAsync(
        IDbTransaction tx, string tenantId, string slipId, string? employeeId,
        IReadOnlyCollection<string> ids, List<LinkedOvertime> locked, CancellationToken ct)
    {
        if (ids.Count == 0) return;

        // 회사가 다르면 잠글 때 이미 안 나왔다. 없는 것과 남의 것의 답은 같다.
        if (locked.Count != ids.Count || locked.Any(o => o.EmployeeId != employeeId))
            throw new InvalidOperationException("이 직원의 초과근무가 아닙니다. 창을 닫고 다시 열어 골라 주세요.");
        if (locked.Any(o => o.Status != "approved"))
            throw new InvalidOperationException("승인되지 않은 초과근무는 급여에 넣을 수 없습니다.");

        var used = await _db.ExecuteScalarAsync<int>(new CommandDefinition(
            $"SELECT COUNT(*) FROM ({LiveOvertimeLinksSql}) u WHERE u.overtime_id IN @Ids AND u.slip_id <> @SlipId",
            new { TenantId = tenantId, Ids = ids, SlipId = slipId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        if (used > 0)
            throw new InvalidOperationException("이미 다른 급여명세서에 넣은 초과근무가 있습니다. 창을 닫고 다시 열어 골라 주세요.");
    }

    // ───────────────────────────────────────────────────────────────
    // 급여 명세 — 저장
    // ───────────────────────────────────────────────────────────────

    public async Task<string> SaveSlipAsync(string tenantId, string actorId,
        SavePayrollSlipRequest request, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(request.EmployeeId))
            throw new InvalidOperationException("급여 대상 사원을 선택하세요.");

        if (request.PayYear < 2000 || request.PayYear > 2100)
            throw new InvalidOperationException("귀속 연도를 확인하세요.");

        if (request.PayMonth is < 1 or > 12)
            throw new InvalidOperationException("귀속 월은 1~12 사이여야 합니다.");

        var empExists = await _db.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM employees WHERE tenant_id=@TenantId AND employee_id=@EmpId",
            new { TenantId = tenantId, EmpId = request.EmployeeId },
            cancellationToken: ct)).ConfigureAwait(false);

        if (empExists == 0)
            throw new InvalidOperationException("급여를 넣을 수 없는 사원입니다.");

        // 🔴 합계는 **서버가 줄을 더해서** 낸다. 화면이 보내온 합계를 믿지 않는다 —
        //    줄과 합계가 어긋난 명세가 저장되면 명세서와 회계 숫자가 갈라진다.
        var lines = request.Lines ?? new List<PayrollSlipLineDto>();

        foreach (var l in lines)
        {
            if (string.IsNullOrWhiteSpace(l.ItemName))
                throw new InvalidOperationException("항목 이름을 넣으세요.");

            if (l.Amount < 0)
                throw new InvalidOperationException($"'{l.ItemName}' 금액은 0보다 작을 수 없습니다.");

            if (!PayrollLineTypeLabels.All.ContainsKey(l.LineType))
                throw new InvalidOperationException($"알 수 없는 항목 구분입니다: {l.LineType}");
        }

        // 20261230 결함 66 — 초과근무에서 옮겨 온 줄. 지급 항목에만, 한 명세에 한 번만 붙는다.
        var linkedLines = lines.Where(l => !string.IsNullOrWhiteSpace(l.OvertimeId)).ToList();
        if (linkedLines.Any(l => l.LineType != PayrollLineTypeLabels.Payment))
            throw new InvalidOperationException("초과근무수당은 지급 항목에만 넣을 수 있습니다.");
        var overtimeIds = linkedLines.Select(l => l.OvertimeId!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (overtimeIds.Count != linkedLines.Count)
            throw new InvalidOperationException("같은 초과근무가 두 번 들어 있습니다. 한 줄을 지워 주세요.");
        var slipEmployeeId = request.EmployeeId;

        var totalPayment = lines.Where(l => l.LineType == PayrollLineTypeLabels.Payment).Sum(l => l.Amount);
        var totalDeduct = lines.Where(l => l.LineType == PayrollLineTypeLabels.Deduct).Sum(l => l.Amount);
        var netPayment = totalPayment - totalDeduct;

        var isNew = string.IsNullOrWhiteSpace(request.SlipId);
        var slipId = isNew ? Guid.NewGuid().ToString() : request.SlipId!;
        var done = isNew ? "create" : "update";

        // 이 달에 걸린 휴직이 있으면 이어 둔다(어느 명세가 휴직분인지 나중에 알아야 한다).
        var absenceId = await _db.QueryFirstOrDefaultAsync<string>(new CommandDefinition(
            """
            SELECT absence_id FROM employee_leave_of_absence
            WHERE tenant_id = @TenantId AND employee_id = @EmpId
              AND status IN ('approved', 'active', 'returned')
              AND start_date <= @Last
              AND COALESCE(actual_return_date, end_date) >= @First
            LIMIT 1
            """,
            new
            {
                TenantId = tenantId,
                EmpId = request.EmployeeId,
                First = new DateTime(request.PayYear, request.PayMonth, 1),
                Last = new DateTime(request.PayYear, request.PayMonth, 1).AddMonths(1).AddDays(-1)
            },
            cancellationToken: ct)).ConfigureAwait(false);

        var approvalInUse = !isNew && await IsApprovalInUseAsync(tenantId, ct).ConfigureAwait(false);

        // 🔴 머리와 줄을 ★같은 트랜잭션★ 으로. 따로 하면 합계는 바뀌었는데 줄은 옛것이 남는다.
        using var tx = _db.BeginTransaction();
        try
        {
            var lockedOvertimes = await LockOvertimesAsync(tx, tenantId, overtimeIds, ct).ConfigureAwait(false);

            if (isNew)
            {
                // 같은 사람의 같은 달 명세는 하나뿐이다. 두 장이면 어느 것이 진짜인지 모른다.
                //
                // 🔴 20260827작5 (사장님 실측 반려) — **취소분은 세지 않는다.**
                //   종전엔 status 를 안 봐서 `cancelled` 명세가 그 달 자리를 계속 차지했다
                //   ⇒ 사장님 증상: *"해당월 급여명세서 올라가서 등록도 안됨"*.
                //   취소한 명세는 **없는 것으로 봐야** 그 달을 다시 만들 수 있다.
                var dup = await _db.ExecuteScalarAsync<int>(new CommandDefinition(
                    """
                    SELECT COUNT(*) FROM payroll_slips
                    WHERE tenant_id = @TenantId AND employee_id = @EmpId
                      AND pay_year = @Year AND pay_month = @Month
                      AND status <> 'cancelled'
                    """,
                    new { TenantId = tenantId, EmpId = request.EmployeeId, Year = request.PayYear, Month = request.PayMonth },
                    transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

                if (dup > 0)
                {
                    throw new InvalidOperationException(
                        $"{request.PayYear}년 {request.PayMonth}월 명세가 이미 있습니다. 그 명세를 고치세요.");
                }

                // ⚠️ 취소분이 그 달에 남아 있으면 UNIQUE 키(uk_payroll_emp_month_live =
                //   tenant+employee+year+month+void_key, **status 를 안 본다**)에 걸려 INSERT 가 죽는다.
                //   20261229 결함 64 — 지급했다가 취소한 명세(void_key 있음)는 되살리지 않는다. 장부에 이미 적힌 번호라
                //   다시 쓰면 두 번째 지급이 회계장부에 안 남는다. 그 달은 새 번호로 만든다.
                //   위 dup 검사를 통과했다는 건 **살아있는 명세는 없다**는 뜻이다.
                //
                //   🔴 그래서 **새로 만들지 않고 취소분을 되살린다**(재사용).
                //     취소 이력을 지우지 않으면서 UNIQUE 키도 안 건드리는 유일한 길이다.
                //     (pay_year 를 음수로 돌리는 우회는 쓰지 않는다 — ChatService·PayslipMail·
                //      PdfRender 가 pay_year 를 그대로 화면·제목에 쓰므로 "-2026년" 이 된다.)
                //   ⚠️ 되살릴 행의 **원래 slip_id 를 그대로 쓴다.** 새로 만든 GUID 를 돌려주면
                //     화면이 없는 명세를 열게 된다(결재·메일 이력도 그 id 로 걸려 있다).
                var cancelledId = await _db.QueryFirstOrDefaultAsync<string>(new CommandDefinition(
                    """
                    SELECT slip_id FROM payroll_slips
                     WHERE tenant_id = @TenantId AND employee_id = @EmpId
                       AND pay_year = @Year AND pay_month = @Month
                       AND status = 'cancelled' AND void_key = ''
                     LIMIT 1
                    """,
                    new { TenantId = tenantId, EmpId = request.EmployeeId, Year = request.PayYear, Month = request.PayMonth },
                    transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

                if (cancelledId is not null)
                {
                    var revived = await _db.ExecuteAsync(new CommandDefinition(
                        """
                        UPDATE payroll_slips
                           SET status        = 'draft',
                               pay_date      = @PayDate,
                               total_payment = @TotalPayment,
                               total_deduct  = @TotalDeduct,
                               net_payment   = @NetPayment,
                               absence_id    = @AbsenceId,
                               memo          = @Memo,
                               confirmed_by  = NULL,
                               confirmed_at  = NULL,
                               updated_at    = NOW(6)
                         WHERE tenant_id = @TenantId AND slip_id = @SlipId
                           AND status = 'cancelled' AND void_key = ''
                        """,
                        new
                        {
                            TenantId = tenantId, SlipId = cancelledId,
                            PayDate = request.PayDate?.Date,
                            TotalPayment = totalPayment, TotalDeduct = totalDeduct, NetPayment = netPayment,
                            AbsenceId = absenceId, Memo = request.Memo
                        },
                        transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

                    if (revived == 0)
                        throw new InvalidOperationException("다른 사람이 먼저 고친 명세입니다. 다시 열어 확인해 주세요.");

                    // 20261229 결함 68 — 여기서 끝내지 않고 아래에서 줄도 새로 적는다. 머리만 고치면 합계와 항목이 어긋난다.
                    slipId = cancelledId;
                    done = "revive";
                    await DeleteLinesAsync(tx, tenantId, slipId, ct).ConfigureAwait(false);
                }
                else
                {
                    await _db.ExecuteAsync(new CommandDefinition(
                        """
                        INSERT INTO payroll_slips
                          (slip_id, tenant_id, employee_id, pay_year, pay_month, pay_date,
                           total_payment, total_deduct, net_payment, status, absence_id, memo, created_by)
                        VALUES
                          (@SlipId, @TenantId, @EmpId, @Year, @Month, @PayDate,
                           @TotalPayment, @TotalDeduct, @NetPayment, 'draft', @AbsenceId, @Memo, @ActorId)
                        """,
                        new
                        {
                            SlipId = slipId, TenantId = tenantId, EmpId = request.EmployeeId,
                            Year = request.PayYear, Month = request.PayMonth, PayDate = request.PayDate?.Date,
                            TotalPayment = totalPayment, TotalDeduct = totalDeduct, NetPayment = netPayment,
                            AbsenceId = absenceId, Memo = request.Memo, ActorId = actorId
                        },
                        transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
                }
            }
            else
            {
                // 확정한 명세는 못 고친다 — 확정한 급여가 뒤에서 바뀌면 명세서가 거짓이 된다.
                var slip = await LockSlipAsync(tx, tenantId, slipId, ct).ConfigureAwait(false)
                    ?? throw new InvalidOperationException("급여 명세를 찾을 수 없습니다.");
                slipEmployeeId = slip.EmployeeId ?? slipEmployeeId;   // 고칠 때는 명세에 적힌 사원이 기준이다(화면이 보낸 값이 아니다)
                var status = slip.Status;

                if (slip.VoidKey.Length > 0)
                    throw new InvalidOperationException(
                        "지급했다가 취소한 급여명세서는 고칠 수 없습니다. [급여 등록]으로 새로 만들어 주세요.");

                // 20261229 결함 17 — 확정했어도 결재가 반려됐거나 안 올라간 명세는 고칠 수 있다. 저장하면 작성중으로 돌아간다.
                if (status == "confirmed"
                    && await PayBlockAsync(tx, tenantId, slipId, slip, approvalInUse, ct).ConfigureAwait(false)
                        is PayrollPayBlock.Rejected or PayrollPayBlock.Missing)
                    status = "draft";

                // 🔴 20260827작5 (사장님 실측 반려) — **취소분은 고칠 수 있다.**
                //   사장님 증상: *"급여명세 올리고 취소시 수정을 못함."*
                //   종전엔 draft 만 허용해 `cancelled` 이 잠겼다. 취소한 명세를 못 고치고
                //   그 달을 새로 만들 수도 없으면(UNIQUE 키) **그 달이 영영 막힌다.**
                //   ⇒ 취소분을 고치면 draft 로 되살아난다(아래 UPDATE 가 status 를 되돌린다).
                //   확정·지급된 명세는 여전히 못 고친다 — 그건 이미 나간 돈이다.
                if (status is not "draft" and not "cancelled")
                    throw new InvalidOperationException(
                        $"이미 {PayrollStatusLabels.Of(status)} 상태라 고칠 수 없습니다.");

                await _db.ExecuteAsync(new CommandDefinition(
                    """
                    UPDATE payroll_slips
                    SET pay_date      = @PayDate,
                        total_payment = @TotalPayment,
                        total_deduct  = @TotalDeduct,
                        net_payment   = @NetPayment,
                        absence_id    = @AbsenceId,
                        memo          = @Memo,
                        -- 🔴 작5 — 취소분을 고치면 draft 로 되살아난다.
                        --   draft 를 고칠 땐 그대로 draft 라 값이 안 바뀐다.
                        status        = 'draft',
                        confirmed_by  = NULL,
                        confirmed_at  = NULL,
                        updated_at    = NOW(6)
                    WHERE tenant_id = @TenantId AND slip_id = @SlipId
                    """,
                    new
                    {
                        SlipId = slipId, TenantId = tenantId, PayDate = request.PayDate?.Date,
                        TotalPayment = totalPayment, TotalDeduct = totalDeduct, NetPayment = netPayment,
                        AbsenceId = absenceId, Memo = request.Memo
                    },
                    transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

                // 줄은 통째로 다시 쓴다. 항목이 늘고 줄고 이름이 바뀌므로 맞춰 지우는 것보다 안전하다.
                await DeleteLinesAsync(tx, tenantId, slipId, ct).ConfigureAwait(false);
            }

            await EnsureOvertimesUsableAsync(tx, tenantId, slipId, slipEmployeeId, overtimeIds, lockedOvertimes, ct).ConfigureAwait(false);

            var order = 0;
            foreach (var l in lines)
            {
                await _db.ExecuteAsync(new CommandDefinition(
                    """
                    INSERT INTO payroll_slip_lines
                      (line_id, tenant_id, slip_id, line_type, item_name, amount,
                       sort_order, is_taxable, memo, overtime_id)
                    VALUES
                      (@LineId, @TenantId, @SlipId, @LineType, @ItemName, @Amount,
                       @SortOrder, @IsTaxable, @Memo, @OvertimeId)
                    """,
                    new
                    {
                        LineId = Guid.NewGuid().ToString(),
                        TenantId = tenantId,
                        SlipId = slipId,
                        LineType = l.LineType,
                        ItemName = l.ItemName,
                        Amount = l.Amount,
                        SortOrder = l.SortOrder > 0 ? l.SortOrder : ++order,
                        IsTaxable = l.IsTaxable ? 1 : 0,
                        Memo = l.Memo,
                        OvertimeId = string.IsNullOrWhiteSpace(l.OvertimeId) ? null : l.OvertimeId
                    },
                    transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
            }

            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }

        if (_audit is not null)
        {
            // 급여는 돈이다. 누가 언제 얼마로 만들었는지 남아야 한다.
            var json = $"{{\"pay\":\"{request.PayYear}-{request.PayMonth:00}\","
                       + $"\"net\":{netPayment}}}";
            await _audit.LogAsync(done, "payroll_slip", slipId,
                afterJson: json, ct: ct).ConfigureAwait(false);
        }

        return slipId;
    }

    /// <summary>항목 줄을 모두 지운다. 급여 줄은 원장이 아니라 다시 적어도 된다.</summary>
    private Task DeleteLinesAsync(IDbTransaction tx, string tenantId, string slipId, CancellationToken ct)
        => _db.ExecuteAsync(new CommandDefinition(
            "DELETE FROM payroll_slip_lines WHERE tenant_id=@TenantId AND slip_id=@SlipId",
            new { TenantId = tenantId, SlipId = slipId },
            transaction: tx, cancellationToken: ct));

    /// <returns>담당자에게 알릴 글(안 넣은 승인 초과근무). 없으면 null.</returns>
    public async Task<string?> ConfirmSlipAsync(string tenantId, string actorId, string slipId,
        CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        string? notice;
        using (var tx = _db.BeginTransaction())
        {
            try
            {
                // 20261229 결함 64 — 작성중인 명세에 남은 결재는 고치기 전 것이다. 먼저 닫아야 아래에서 새로 올라가고,
                //   새 금액이 옛 승인으로 지급되지 않는다.
                await ApprovalLinkHelper.CloseLinkedAsync(_db, tx, tenantId, PayslipDocType, slipId, "cancelled",
                    actorId, null, "다시 확정", includeApproved: true, ct).ConfigureAwait(false);

                var affected = await _db.ExecuteAsync(new CommandDefinition(
                    """
                    UPDATE payroll_slips
                    SET status = 'confirmed', confirmed_by = @ActorId, confirmed_at = NOW(6),
                        updated_at = NOW(6)
                    WHERE tenant_id = @TenantId AND slip_id = @SlipId AND status = 'draft'
                    """,
                    new { TenantId = tenantId, SlipId = slipId, ActorId = actorId },
                    transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

                if (affected == 0)
                    throw new InvalidOperationException("확정할 수 없습니다. 이미 확정됐거나 없는 명세입니다.");

                notice = await LeftOvertimeNoticeAsync(tx, tenantId, slipId, ct).ConfigureAwait(false);
                tx.Commit();
            }
            catch
            {
                Rollback(tx);
                throw;
            }
        }

        if (_audit is not null)
        {
            await _audit.LogAsync("confirm", "payroll_slip", slipId, ct: ct).ConfigureAwait(false);
        }

        // 🔴 20260826작6 — 확정하면 결재를 올린다. 사장님: "급여명세는 대표이사 결재로 넘길거임."
        //
        //   ⚠️ **금액에는 손대지 않는다.** 사장님(2026-08-26): "결재승인은 급여표에 써지는 내용을
        //     건들라는게 아니고, **이미 써진 급여표의 동작만 표시**하면 되는거."
        //     여기서 하는 일은 이미 손으로 넣은 명세를 결재로 **넘기는 것**뿐이다 —
        //     수동입력 원칙(2026-08-21)과 기존 게이트(결재승인은_급여표를_건드리지_않는다)에 어긋나지 않는다.
        //
        //   ⚠️ 결재선이 꺼져 있으면 조용히 통과한다(TryCreateApprovalAsync 안의 IsEnabled 판정).
        //     결재를 안 쓰는 회사도 급여는 확정할 수 있어야 한다(헌법 #20 — 흐름을 끊지 않는다).
        //
        //   ⚠️ 트리거 실패가 확정을 되돌리지 않는다 — 확정은 이미 커밋됐다. 초과근무·경비와 같은 축이다.
        //     다만 **삼키지 않는다**(헌법 #15) — 실패를 남겨야 왜 결재함에 안 뜨는지 알 수 있다.
        try
        {
            var info = await _db.QueryFirstOrDefaultAsync<(string EmpName, int PayYear, int PayMonth, decimal NetPayment, string EmployeeId)>(
                new CommandDefinition(
                    """
                    SELECT COALESCE(e.emp_name, '') AS EmpName,
                           s.pay_year    AS PayYear,
                           s.pay_month   AS PayMonth,
                           s.net_payment AS NetPayment,
                           s.employee_id AS EmployeeId
                    FROM payroll_slips s
                    LEFT JOIN employees e ON e.employee_id = s.employee_id AND e.tenant_id = s.tenant_id
                    WHERE s.tenant_id = @TenantId AND s.slip_id = @SlipId
                    """,
                    new { TenantId = tenantId, SlipId = slipId }, cancellationToken: ct)).ConfigureAwait(false);

            await ApprovalTriggerHelper.TryCreateApprovalAsync(
                _db, docType: PayslipDocType, refId: slipId, refNo: ShortRef(slipId),
                title: $"급여명세서: {info.PayYear}년 {info.PayMonth}월 {info.EmpName}",
                amount: info.NetPayment,
                tenantId: tenantId, requesterId: actorId,
                requesterName: await ApprovalTriggerHelper.RequesterNameAsync(_db, tenantId, actorId, ct).ConfigureAwait(false),
                ct: ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning(
                $"[ApprovalTrigger] 급여명세서 {ShortRef(slipId)} 결재 트리거 실패: {ex}");
        }
        return notice;
    }

    /// <returns>담당자에게 알릴 글(안 넣은 승인 초과근무). 없으면 null.</returns>
    public async Task<string?> MarkPaidAsync(string tenantId, string actorId, string slipId, DateTime payDate,
        CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        if (payDate == default)
            throw new InvalidOperationException("지급일을 넣으세요.");

        var approvalInUse = await IsApprovalInUseAsync(tenantId, ct).ConfigureAwait(false);

        string? notice;
        // 20261229 결함 60 · 64 — 결재 확인 · 월마감 · 상태 · 회계장부를 한 거래로 묶는다.
        //   하나라도 막히면 지급도 되돌아가서 「지급했는데 장부에 없는 급여」가 남지 않는다.
        using (var tx = _db.BeginTransaction())
        {
            try
            {
                var slip = await LockSlipAsync(tx, tenantId, slipId, ct).ConfigureAwait(false);
                if (slip?.Status != "confirmed")
                    throw new InvalidOperationException("지급 처리할 수 없습니다. 확정된 명세만 지급 처리됩니다.");

                if (await PayBlockAsync(tx, tenantId, slipId, slip, approvalInUse, ct).ConfigureAwait(false) is { } block)
                    throw new InvalidOperationException(PayrollPayBlock.Describe(block));

                await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tx, tenantId, payDate, ct).ConfigureAwait(false);

                var affected = await _db.ExecuteAsync(new CommandDefinition(
                    """
                    UPDATE payroll_slips
                    SET status = 'paid', pay_date = @PayDate, updated_at = NOW(6)
                    WHERE tenant_id = @TenantId AND slip_id = @SlipId AND status = 'confirmed'
                    """,
                    new { TenantId = tenantId, SlipId = slipId, PayDate = payDate.Date },
                    transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

                if (affected == 0)
                    throw new InvalidOperationException("지급 처리할 수 없습니다. 확정된 명세만 지급 처리됩니다.");

                // 🔴 20260827작4 (사장님 오더 "모든 돈의 흐름을 회계장부 하나로") — 급여 자동기표.
                //
                //   🔴 **왜 확정(confirmed)이 아니라 지급(paid) 시점인가**
                //     확정은 "명세를 잠갔다"이고, 지급이 "돈이 실제로 나갔다"이다.
                //     회계는 돈이 나간 시점을 잡아야 한다. 확정에서 기표하면, 확정만 하고
                //     지급을 안 한 달에도 현금이 빠져나간 것으로 장부에 남는다.
                //     매입·판매가 「확정」에서 기표하는 것과 시점 이름은 다르지만 축은 같다 —
                //     **거래가 실제로 성립한 순간**에 기표한다.
                //
                //   ⚠️ 사장님 헌법 "급여는 수동입력 원칙" — 금액을 시스템이 계산하지 않는다.
                //     여기서는 **이미 사람이 넣어 확정한 숫자를 그대로 회계로 옮길 뿐**이다.
                await PostPayrollJournalAsync(tx, tenantId, actorId, slipId, payDate, ct).ConfigureAwait(false);
                notice = await LeftOvertimeNoticeAsync(tx, tenantId, slipId, ct).ConfigureAwait(false);
                tx.Commit();
            }
            catch
            {
                Rollback(tx);
                throw;
            }
        }

        if (_audit is not null)
        {
            await _audit.LogAsync("pay", "payroll_slip", slipId,
                afterJson: $"{{\"pay_date\":\"{payDate:yyyy-MM-dd}\"}}", ct: ct).ConfigureAwait(false);
        }
        return notice;
    }

    /// <summary>
    /// 지급 처리된 급여명세 1건을 분개로 옮긴다. 지급과 같은 거래 안에서 부른다.
    /// </summary>
    /// <remarks>
    /// 차변 급여(총지급액) / 대변 예수금(공제액) + 현금·예금(실지급액) — 3줄 분개다.
    /// 총지급액과 실수령액의 차액(원천징수분)은 회사가 대신 보관했다 나라에 내는 돈이라
    /// 부채(예수금)로 잡는다. 자세한 근거는 AutoJournalHelper.RecordPayrollAsync 주석 참조.
    /// 같은 명세가 이미 적혀 있으면 <c>uq_je_source</c> 가 거절하고 지급도 되돌아간다 — 조용히 넘기지 않는다.
    /// </remarks>
    private async Task PostPayrollJournalAsync(IDbTransaction tx, string tenantId, string actorId, string slipId,
        DateTime payDate, CancellationToken ct)
    {
        var row = await _db.QueryFirstOrDefaultAsync<dynamic>(new CommandDefinition(
            """
            SELECT s.total_payment, s.total_deduct, s.pay_year, s.pay_month,
                   COALESCE(e.emp_name, '') AS emp_name
              FROM payroll_slips s
              LEFT JOIN employees e ON e.employee_id = s.employee_id AND e.tenant_id = s.tenant_id
             WHERE s.tenant_id=@TenantId AND s.slip_id=@Id
            """,
            new { TenantId = tenantId, Id = slipId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        if (row is null) throw new InvalidOperationException("급여 명세를 찾을 수 없습니다.");

        // ⚠️ decimal 은 드라이버에 따라 타입이 달리 온다 — Convert 로 전 타입을 받는다
        //   (dynamic 에 직접 캐스팅하면 RuntimeBinderException 으로 500. 8/25 사고 자리).
        var gross = Convert.ToDecimal(row.total_payment);
        var deduct = Convert.ToDecimal(row.total_deduct);
        var empName = row.emp_name as string ?? string.Empty;
        var memo = $"{Convert.ToInt32(row.pay_year)}년 {Convert.ToInt32(row.pay_month)}월 {empName}".Trim();

        // 급여 지급수단은 명세에 없다 — 계좌이체가 통상이므로 보통예금으로 본다.
        //   현금 지급이면 사장님이 수기로 대체분개한다("현금은 수기로").
        // 20261230 결함 66 — 옮겨 넣은 초과근무가 승인될 때 장부에 적어 둔 미지급금. 그만큼은 비용이 이미 잡혔다.
        var accrued = await _db.ExecuteScalarAsync<decimal?>(new CommandDefinition(
            """
            SELECT SUM(j.credit_amount - j.debit_amount)
              FROM payroll_slip_lines l
              JOIN journal_entries e ON e.tenant_id = l.tenant_id AND e.source_type = 'overtime' AND e.source_id = l.overtime_id
              JOIN journal_lines j ON j.tenant_id = e.tenant_id AND j.entry_id = e.entry_id AND j.account_code = @Payable
             WHERE l.tenant_id = @TenantId AND l.slip_id = @Id AND l.overtime_id IS NOT NULL
            """,
            new { TenantId = tenantId, Id = slipId, Payable = AutoJournalHelper.AccountsPayableOther },
            transaction: tx, cancellationToken: ct)).ConfigureAwait(false) ?? 0m;
        if (accrued != 0m)
        {
            await AutoJournalHelper.RecordPayrollWithAccrualAsync(
                _db, tx, tenantId, slipId, payDate.Date, gross, deduct, accrued,
                "bank_transfer", actorId, memo, ct).ConfigureAwait(false);
            return;
        }

        await AutoJournalHelper.RecordPayrollAsync(
            _db, tx, tenantId, slipId, payDate.Date, gross, deduct,
            "bank_transfer", actorId, memo, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// 명세 취소. 지급한 명세면 회계장부에 반대 기록을 더하고, 그 명세는 다시 쓰지 않는다(20261229 결함 64).
    /// </summary>
    /// <returns>담당자에게 알릴 글. 없으면 null.</returns>
    public async Task<string?> CancelSlipAsync(string tenantId, string actorId, string slipId,
        CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        string? notice = null;
        using (var tx = _db.BeginTransaction())
        {
            try
            {
                var slip = await LockSlipAsync(tx, tenantId, slipId, ct).ConfigureAwait(false);
                if (slip?.Status is not ("draft" or "confirmed" or "paid"))
                    throw new InvalidOperationException("취소할 수 없습니다. 이미 취소됐거나 없는 명세입니다.");
                var paid = slip.Status == "paid";

                // 되돌리는 기록은 원래 기록과 같은 날짜로 적는다. 그 달이 마감됐으면 여기서 멈춘다.
                DateTime? postedOn = null;
                if (paid)
                {
                    postedOn = await _db.QueryFirstOrDefaultAsync<DateTime?>(new CommandDefinition(
                        "SELECT entry_date FROM journal_entries WHERE tenant_id = @TenantId AND source_type = 'payroll' AND source_id = @SlipId",
                        new { TenantId = tenantId, SlipId = slipId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false)
                        ?? slip.PayDate;
                    if (postedOn is { } day)
                        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tx, tenantId, day, ct).ConfigureAwait(false);
                }

                await ApprovalLinkHelper.CloseLinkedAsync(_db, tx, tenantId, PayslipDocType, slipId, "cancelled",
                    actorId, null, "급여 취소", includeApproved: true, ct).ConfigureAwait(false);

                var affected = await _db.ExecuteAsync(new CommandDefinition(
                    """
                    UPDATE payroll_slips
                    SET status = 'cancelled', void_key = CASE WHEN @Paid = 1 THEN slip_id ELSE '' END, updated_at = NOW(6)
                    WHERE tenant_id = @TenantId AND slip_id = @SlipId AND status = @Was
                    """,
                    new { TenantId = tenantId, SlipId = slipId, Paid = paid ? 1 : 0, Was = slip.Status },
                    transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

                if (affected == 0)
                    throw new InvalidOperationException("취소할 수 없습니다. 이미 취소됐거나 없는 명세입니다.");

                if (paid)
                {
                    var reversed = await AutoJournalHelper.RecordPayrollCancelAsync(
                        _db, tx, tenantId, slipId, postedOn ?? DateTime.Today, actorId, ct).ConfigureAwait(false);
                    if (reversed == ReverseResult.AlreadyReversed)
                        throw new InvalidOperationException("취소할 수 없습니다. 이미 취소됐거나 없는 명세입니다.");
                    if (reversed == ReverseResult.NoOriginal)
                    {
                        _logger?.LogWarning("급여 지급 취소 — 회계장부에 원래 기록이 없어 반대 기록을 적지 않음 (slip={SlipId})", slipId);
                        notice = "취소했습니다. 회계장부에 기록이 없던 명세라 반대 기록은 남기지 않았습니다.";
                    }
                }

                tx.Commit();
            }
            catch
            {
                Rollback(tx);
                throw;
            }
        }

        if (_audit is not null)
        {
            await _audit.LogAsync("cancel", "payroll_slip", slipId, ct: ct).ConfigureAwait(false);
        }
        return notice;
    }

    // ───────────────────────────────────────────────────────────────
    // 퇴직금
    // ───────────────────────────────────────────────────────────────

    public async Task<List<SeverancePaymentDto>> GetSeveranceListAsync(string tenantId,
        string? employeeId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        var rows = await _db.QueryAsync<SeverancePaymentDto>(new CommandDefinition(
            """
            SELECT
              v.severance_id     AS SeveranceId,
              v.employee_id      AS EmployeeId,
              e.emp_name         AS EmployeeName,
              d.dept_name        AS DeptName,
              v.join_date        AS JoinDate,
              v.resign_date      AS ResignDate,
              v.service_days     AS ServiceDays,
              v.avg_wage         AS AvgWage,
              v.severance_amount AS SeveranceAmount,
              v.tax_amount       AS TaxAmount,
              v.net_amount       AS NetAmount,
              v.pay_type         AS PayType,
              v.pay_date         AS PayDate,
              v.status           AS Status,
              v.calc_basis       AS CalcBasis,
              v.memo             AS Memo,
              v.confirmed_by     AS ConfirmedBy,
              v.confirmed_at     AS ConfirmedAt,
              v.created_at       AS CreatedAt
            FROM severance_payments v
            LEFT JOIN employees e   ON e.employee_id = v.employee_id AND e.tenant_id = v.tenant_id
            LEFT JOIN departments d ON d.dept_id = e.dept_id         AND d.tenant_id = v.tenant_id
            WHERE v.tenant_id = @TenantId
              AND (@EmployeeId IS NULL OR v.employee_id = @EmployeeId)
            ORDER BY v.resign_date DESC
            """,
            new { TenantId = tenantId, EmployeeId = employeeId },
            cancellationToken: ct)).ConfigureAwait(false);

        return rows.ToList();
    }

    /// <summary>
    /// 퇴직금 창의 사원 고르기. <b>퇴사한 사원도 나온다.</b> 날짜와 최근 명세 합계는 참고로 보여만 준다(20261230 결함 65).
    /// </summary>
    public async Task<List<SeveranceEmployeeDto>> GetSeveranceEmployeesAsync(string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        var rows = await _db.QueryAsync<SeveranceEmployeeDto>(new CommandDefinition(
            """
            SELECT
              e.employee_id  AS EmployeeId,
              e.emp_name     AS EmployeeName,
              d.dept_name    AS DeptName,
              e.join_date    AS JoinDate,
              e.resign_date  AS ResignDate,
              e.is_active    AS IsActive,
              r.months       AS RecentMonths,
              r.total        AS RecentPayTotal,
              r.first_month  AS RecentFrom,
              r.last_month   AS RecentTo,
              (SELECT COUNT(*) FROM severance_payments v
                WHERE v.tenant_id = @TenantId AND v.employee_id = e.employee_id AND v.status <> 'cancelled') AS LiveCount
            FROM employees e
            LEFT JOIN departments d ON d.dept_id = e.dept_id AND d.tenant_id = e.tenant_id
            LEFT JOIN (
              SELECT s.employee_id, COUNT(*) AS months, SUM(s.total_payment) AS total,
                     MIN(s.ym) AS first_month, MAX(s.ym) AS last_month
                FROM (SELECT employee_id, total_payment, CONCAT(pay_year, '-', LPAD(pay_month, 2, '0')) AS ym,
                             ROW_NUMBER() OVER (PARTITION BY employee_id ORDER BY pay_year DESC, pay_month DESC) AS nth
                        FROM payroll_slips
                       WHERE tenant_id = @TenantId AND status IN ('confirmed', 'paid')) s
               WHERE s.nth <= 3
               GROUP BY s.employee_id
            ) r ON r.employee_id = e.employee_id
            WHERE e.tenant_id = @TenantId
            ORDER BY e.is_active, e.emp_name
            """,
            new { TenantId = tenantId }, cancellationToken: ct)).ConfigureAwait(false);

        return rows.ToList();
    }

    /// <summary>
    /// 퇴직금 저장. 🔴 <b>금액을 사람이 넣는다.</b> 법정 산식을 우리가 돌리지 않는다.
    /// </summary>
    /// <remarks>
    /// 산식(평균임금 × 30일 × 재직일수/365)이 있지만 평균임금에 상여·연차수당을 어떻게 넣는지가
    /// 회사마다 다르고 <b>다툼이 잦다</b>. 퇴직연금(DB·DC·IRP)이면 산식 자체가 다르다.
    /// 틀리면 <b>법적 분쟁</b>이 된다.
    ///
    /// ⚠️ 법정 퇴직금은 <b>최소</b>다 — 더 줄 순 있어도 덜 주면 위법이다.
    /// 그래서 더더욱 우리가 계산해 넣으면 안 된다.
    /// </remarks>
    public async Task<string> SaveSeveranceAsync(string tenantId, string actorId,
        SaveSeveranceRequest request, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(request.EmployeeId))
            throw new InvalidOperationException("퇴직금 대상 사원을 선택하세요.");

        if (request.JoinDate == default || request.ResignDate == default)
            throw new InvalidOperationException("입사일과 퇴사일을 넣으세요.");

        if (request.ResignDate.Date < request.JoinDate.Date)
            throw new InvalidOperationException("퇴사일이 입사일보다 빠릅니다.");

        foreach (var (name, value) in new[]
                 {
                     ("평균임금", request.AvgWage),
                     ("퇴직금", request.SeveranceAmount),
                     ("공제액", request.TaxAmount),
                 })
        {
            if (value < 0)
                throw new InvalidOperationException($"{name}은 0보다 작을 수 없습니다.");
        }

        if (request.ServiceDays < 0)
            throw new InvalidOperationException("근속일수는 0보다 작을 수 없습니다.");

        if (request.TaxAmount > request.SeveranceAmount)
            throw new InvalidOperationException(SeveranceTaxTooBig);

        // 실지급액만 서버가 뺀다(빼기 하나까지 사람에게 시키면 오타가 난다).
        var net = request.SeveranceAmount - request.TaxAmount;

        // 빈 값은 자사관리로 본다. 모르는 값은 뭉개지 않고 멈춘다 — 장부에 적을지가 갈리는 값이다.
        var payType = string.IsNullOrWhiteSpace(request.PayType) ? SeverancePayTypeLabels.Company
            : SeverancePayTypeLabels.Normalize(request.PayType) ?? throw new InvalidOperationException(SeverancePayTypeUnknown);

        var isNew = string.IsNullOrWhiteSpace(request.SeveranceId);
        var id = isNew ? Guid.NewGuid().ToString() : request.SeveranceId!;

        if (isNew)
        {
            if (await _db.ExecuteScalarAsync<int>(new CommandDefinition(
                    "SELECT COUNT(*) FROM employees WHERE tenant_id = @TenantId AND employee_id = @EmpId",
                    new { TenantId = tenantId, EmpId = request.EmployeeId }, cancellationToken: ct)).ConfigureAwait(false) == 0)
                throw new InvalidOperationException("사원을 찾을 수 없습니다.");

            await _db.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO severance_payments
                  (severance_id, tenant_id, employee_id, join_date, resign_date, service_days,
                   avg_wage, severance_amount, tax_amount, net_amount,
                   pay_type, pay_date, status, calc_basis, memo, created_by)
                VALUES
                  (@Id, @TenantId, @EmpId, @JoinDate, @ResignDate, @ServiceDays,
                   @AvgWage, @Severance, @Tax, @Net,
                   @PayType, @PayDate, 'draft', @CalcBasis, @Memo, @ActorId)
                """,
                new
                {
                    Id = id, TenantId = tenantId, EmpId = request.EmployeeId,
                    JoinDate = request.JoinDate.Date, ResignDate = request.ResignDate.Date,
                    ServiceDays = request.ServiceDays,
                    AvgWage = request.AvgWage, Severance = request.SeveranceAmount,
                    Tax = request.TaxAmount, Net = net,
                    PayType = payType, PayDate = request.PayDate?.Date,
                    CalcBasis = request.CalcBasis, Memo = request.Memo, ActorId = actorId
                },
                cancellationToken: ct)).ConfigureAwait(false);
        }
        else
        {
            var status = await _db.QueryFirstOrDefaultAsync<string>(new CommandDefinition(
                "SELECT status FROM severance_payments WHERE tenant_id=@TenantId AND severance_id=@Id",
                new { TenantId = tenantId, Id = id }, cancellationToken: ct)).ConfigureAwait(false);

            if (status is null)
                throw new InvalidOperationException("퇴직금 건을 찾을 수 없습니다.");

            if (status is not "draft")
                throw new InvalidOperationException(
                    $"이미 {PayrollStatusLabels.Of(status)} 상태라 고칠 수 없습니다.");

            var saved = await _db.ExecuteAsync(new CommandDefinition(
                """
                UPDATE severance_payments
                SET join_date        = @JoinDate,
                    resign_date      = @ResignDate,
                    service_days     = @ServiceDays,
                    avg_wage         = @AvgWage,
                    severance_amount = @Severance,
                    tax_amount       = @Tax,
                    net_amount       = @Net,
                    pay_type         = @PayType,
                    pay_date         = @PayDate,
                    calc_basis       = @CalcBasis,
                    memo             = @Memo,
                    updated_at       = NOW(6)
                WHERE tenant_id = @TenantId AND severance_id = @Id AND status = 'draft'
                """,
                new
                {
                    Id = id, TenantId = tenantId,
                    JoinDate = request.JoinDate.Date, ResignDate = request.ResignDate.Date,
                    ServiceDays = request.ServiceDays,
                    AvgWage = request.AvgWage, Severance = request.SeveranceAmount,
                    Tax = request.TaxAmount, Net = net,
                    PayType = payType, PayDate = request.PayDate?.Date,
                    CalcBasis = request.CalcBasis, Memo = request.Memo
                },
                cancellationToken: ct)).ConfigureAwait(false);

            // 읽고 고치는 사이에 다른 사람이 확정했으면 한 줄도 안 바뀐다(20261230 결함 65).
            if (saved == 0)
                throw new InvalidOperationException("그 사이에 확정되어 고칠 수 없습니다. 목록을 다시 조회해 주세요.");
        }

        if (_audit is not null)
        {
            await _audit.LogAsync(isNew ? "create" : "update", "severance", id,
                afterJson: $"{{\"net\":{net}}}", ct: ct).ConfigureAwait(false);
        }

        return id;
    }

    private const string SeveranceTaxTooBig = "공제액이 퇴직금보다 큽니다. 금액을 확인해 주세요.";
    private const string SeverancePayTypeUnknown = "퇴직금의 지급 방식을 알 수 없습니다. 「자사관리」와 「운용기관관리」 가운데 하나를 골라 저장해 주세요.";
    private const string SeveranceNotDraft = "확정할 수 없습니다. 이미 확정됐거나 없는 건입니다.";
    private const string SeveranceNotConfirmed = "취소할 수 없습니다. 확정한 퇴직금만 취소할 수 있습니다.";

    /// <summary>잠그고 읽은 퇴직금 한 건.</summary>
    private sealed class LockedSeverance
    {
        public string Status { get; set; } = "";
        public string EmployeeId { get; set; } = "";
        public decimal Amount { get; set; }
        public decimal Tax { get; set; }
        public DateTime? PayDate { get; set; }
        public string PayType { get; set; } = "";
    }

    /// <summary>확정 · 취소의 첫 문장. 먼저 온 사람이 끝날 때까지 기다렸다가 끝난 뒤의 상태를 읽는다.</summary>
    private Task<LockedSeverance?> LockSeveranceAsync(IDbTransaction tx, string tenantId, string severanceId, CancellationToken ct)
        => _db.QueryFirstOrDefaultAsync<LockedSeverance>(new CommandDefinition(
            """
            SELECT status AS Status, employee_id AS EmployeeId, severance_amount AS Amount, tax_amount AS Tax, pay_date AS PayDate, pay_type AS PayType
              FROM severance_payments WHERE tenant_id = @TenantId AND severance_id = @Id FOR UPDATE
            """,
            new { TenantId = tenantId, Id = severanceId }, transaction: tx, cancellationToken: ct));

    /// <summary>
    /// 퇴직급여 계정이 비용으로 있는지. 같은 번호를 다른 종류로 쓰는 회사면 적지 않고 까닭을 알린다 —
    /// 비용이 아닌 계정에 적으면 손익이 틀린다.
    /// </summary>
    private async Task EnsureSeveranceAccountAsync(IDbTransaction tx, string tenantId, CancellationToken ct)
    {
        const string code = AutoJournalHelper.SeveranceExpense;
        var (name, type) = await _db.QueryFirstOrDefaultAsync<(string? Name, string? Type)>(new CommandDefinition(
            "SELECT account_name, account_type FROM accounts WHERE tenant_id = @TenantId AND account_code = @Code",
            new { TenantId = tenantId, Code = code }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

        if (type is null)
            throw new InvalidOperationException(
                $"계정과목에 퇴직급여({code})가 없어 확정하지 않았습니다. 계정과목 화면에서 {code} 퇴직급여를 비용으로 등록한 뒤 다시 확정해 주세요.");
        if (!string.Equals(type.Trim(), "expense", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"계정과목 {code}번이 「{name}」이고 비용 계정이 아니라서 확정하지 않았습니다. 퇴직금은 {code}번 비용 계정에 적습니다. 고객지원에 알려 주세요.");
    }

    /// <summary>
    /// 퇴직금 확정. 상태와 회계장부를 한 거래로 묶는다(20261230 결함 65).
    /// 운용기관관리는 회사 돈이 안 나가므로 상태만 바꾼다. 장부에 쓰는 계정 · 지급일 · 마감도 보지 않는다.
    /// </summary>
    public async Task ConfirmSeveranceAsync(string tenantId, string actorId, string severanceId,
        CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        using (var tx = _db.BeginTransaction())
        {
            try
            {
                var row = await LockSeveranceAsync(tx, tenantId, severanceId, ct).ConfigureAwait(false);
                if (row?.Status != "draft")
                    throw new InvalidOperationException(SeveranceNotDraft);
                var companyPaid = SeverancePayTypeLabels.IsCompanyPaid(row.PayType)
                    ?? throw new InvalidOperationException(SeverancePayTypeUnknown);
                if (companyPaid && row.PayDate is null)
                    throw new InvalidOperationException("지급일을 넣은 뒤 확정해 주세요. 그 날짜로 회계장부에 적습니다.");
                if (row.Tax > row.Amount)
                    throw new InvalidOperationException(SeveranceTaxTooBig);

                if (companyPaid)
                {
                    await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tx, tenantId, row.PayDate!.Value, ct).ConfigureAwait(false);
                    if (row.Amount != 0m)
                        await EnsureSeveranceAccountAsync(tx, tenantId, ct).ConfigureAwait(false);
                }

                var affected = await _db.ExecuteAsync(new CommandDefinition(
                    """
                    UPDATE severance_payments
                    SET status = 'confirmed', confirmed_by = @ActorId, confirmed_at = NOW(6),
                        updated_at = NOW(6)
                    WHERE tenant_id = @TenantId AND severance_id = @Id AND status = 'draft'
                    """,
                    new { TenantId = tenantId, Id = severanceId, ActorId = actorId },
                    transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

                if (affected == 0)
                    throw new InvalidOperationException(SeveranceNotDraft);

                if (companyPaid)
                {
                    var name = await _db.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
                        "SELECT emp_name FROM employees WHERE tenant_id = @TenantId AND employee_id = @EmpId",
                        new { TenantId = tenantId, EmpId = row.EmployeeId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
                    await AutoJournalHelper.RecordSeveranceAsync(
                        _db, tx, tenantId, severanceId, row.PayDate!.Value.Date, row.Amount, row.Tax, actorId, name, ct).ConfigureAwait(false);
                }
                tx.Commit();
            }
            catch
            {
                Rollback(tx);
                throw;
            }
        }

        if (_audit is not null)
        {
            await _audit.LogAsync("confirm", "severance", severanceId, ct: ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 확정한 퇴직금의 취소. 회계장부에 반대 기록을 더하고 그 건은 다시 쓰지 않는다. 다시 낼 때는 새로 등록한다(20261230 결함 65).
    /// </summary>
    /// <returns>담당자에게 알릴 글. 없으면 null.</returns>
    public async Task<string?> CancelSeveranceAsync(string tenantId, string actorId, string severanceId,
        CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        string? notice = null;
        using (var tx = _db.BeginTransaction())
        {
            try
            {
                var row = await LockSeveranceAsync(tx, tenantId, severanceId, ct).ConfigureAwait(false);
                if (row?.Status != "confirmed")
                    throw new InvalidOperationException(SeveranceNotConfirmed);

                // 되돌리는 기록은 원래 기록과 같은 날짜로 적는다. 그 달이 마감됐으면 여기서 멈춘다.
                var entryDate = await _db.QueryFirstOrDefaultAsync<DateTime?>(new CommandDefinition(
                    "SELECT entry_date FROM journal_entries WHERE tenant_id = @TenantId AND source_type = 'severance' AND source_id = @Id",
                    new { TenantId = tenantId, Id = severanceId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
                // 장부를 건드리는지는 방식이 아니라 기록이 있는지로 가른다. 운용기관관리인데 옛날에 적힌 것도 되돌려야 한다.
                var recordOnly = entryDate is null && SeverancePayTypeLabels.IsCompanyPaid(row.PayType) == false;
                var postedOn = recordOnly ? null : entryDate ?? row.PayDate;
                if (postedOn is { } day)
                    await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tx, tenantId, day, ct).ConfigureAwait(false);

                var affected = await _db.ExecuteAsync(new CommandDefinition(
                    """
                    UPDATE severance_payments SET status = 'cancelled', updated_at = NOW(6)
                    WHERE tenant_id = @TenantId AND severance_id = @Id AND status = 'confirmed'
                    """,
                    new { TenantId = tenantId, Id = severanceId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
                if (affected == 0)
                    throw new InvalidOperationException(SeveranceNotConfirmed);

                ReverseResult? reversed = recordOnly ? null : await AutoJournalHelper.RecordSeveranceCancelAsync(
                    _db, tx, tenantId, severanceId, postedOn ?? DateTime.Today, actorId, ct).ConfigureAwait(false);
                if (reversed == ReverseResult.AlreadyReversed)
                    throw new InvalidOperationException(SeveranceNotConfirmed);
                if (reversed == ReverseResult.NoOriginal)
                {
                    // 0원이면 적은 적이 없는 것이 맞다. 금액이 있는데 없으면 회계장부로 잇기 전에 확정한 옛 자료다.
                    if (row.Amount != 0m)
                        _logger?.LogWarning("퇴직금 확정 취소 — 회계장부에 원래 기록이 없어 반대 기록을 적지 않음 (severance={SeveranceId})", severanceId);
                    notice = "취소했습니다. 회계장부에 기록이 없던 퇴직금이라 반대 기록은 남기지 않았습니다.";
                }

                tx.Commit();
            }
            catch
            {
                Rollback(tx);
                throw;
            }
        }

        if (_audit is not null)
        {
            await _audit.LogAsync("cancel", "severance", severanceId, ct: ct).ConfigureAwait(false);
        }
        return notice;
    }

    // ───────────────────────────────────────────────────────────────

    private async Task EnsureOpenAsync(CancellationToken ct)
    {
        if (_db.State == ConnectionState.Open) return;
        if (_db is DbConnection dbConnection)
        {
            await dbConnection.OpenAsync(ct).ConfigureAwait(false);
            return;
        }
        _db.Open();
    }
}
