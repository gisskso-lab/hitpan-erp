using System.Data;
using System.Data.Common;
using Dapper;
using HitPan.Application.DTOs.WorkReport;
using HitPan.Application.Interfaces;

namespace HitPan.Application.Services;

/// <summary>
/// <c>hr_reports</c> 기반 업무보고서 서비스. 작(2026-08-13) 그룹웨어 단계3.
/// </summary>
/// <remarks>
/// <para>
/// 사장님 지시(2026-08-12): <i>"일일보고서, 주간보고서, 월간보고서, 경위서 메뉴 추가"</i>
/// </para>
/// <para>
/// 🔴 <b>설계 정정</b> — 흐름설계서에 <i>"보고서는 DDL 변경 0"</i> 이라고 썼으나 <b>틀렸다</b>.
/// <c>approval_documents</c> 는 결재 흐름만 담고 본문은 <c>ref_id</c> 로 원본을 가리킨다.
/// 즉 보고서 본문이 들어갈 자리가 없었다(<c>memo</c> 는 500자라 월간보고서·경위서를 못 담는다).
/// ⇒ <c>hr_reports</c> 를 신설했다(DB-92 + 출하 DDL 동시 반영, 헌법 #36).
/// </para>
/// <para>
/// 🔴 <b>사원 기준</b>이다(설계서 §3-5 축 확정). 계정이 없어도 보고서를 쓸 수 있어야 한다 —
/// 실측상 사원 12명 중 계정 보유는 1명뿐이라, 계정 기준으로 잡으면 11명이 사라진다.
/// </para>
/// </remarks>
public sealed class WorkReportService : IWorkReportService
{
    private readonly IDbConnection _db;
    private readonly INotificationService? _notifier;

    // 20261230 결함 27 — 「결재중」인데 살아 있는 결재가 없는 보고서. 예전에 결재가 꺼진 채 올렸거나, 결재자가 퇴사해 회수된 것이다.
    private const string ApprovalMissing = """
        (r.status = 'pending' AND NOT EXISTS (
            SELECT 1 FROM approval_documents ad
             WHERE ad.tenant_id = r.tenant_id AND ad.doc_type = CONCAT('report_', r.report_type)
               AND ad.ref_id = r.report_id AND ad.status IN ('pending', 'approved')))
        """;

    public WorkReportService(IDbConnection db, INotificationService? notifier = null)
    {
        _db = db;
        _notifier = notifier;
    }

    public async Task<List<WorkReportListDto>> GetListAsync(string tenantId, string? employeeId,
        string? reportType, DateTime? from, DateTime? to, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        // reject_reason 을 함께 내려준다 — 없으면 반려된 사람이 이유를 모른다
        // (같은 병이 연차에 있었고 6/20 에 봉합됐다. 되풀이하지 않는다).
        const string sql = $"""
            SELECT
              r.report_id     AS ReportId,
              r.employee_id   AS EmployeeId,
              e.emp_name      AS EmployeeName,
              r.report_type   AS ReportType,
              r.period_start  AS PeriodStart,
              r.period_end    AS PeriodEnd,
              r.title         AS Title,
              r.status        AS Status,
              r.submitted_at  AS SubmittedAt,
              r.created_at    AS CreatedAt,
              r.reject_reason AS RejectReason,
              {ApprovalMissing} AS ApprovalMissing
            FROM hr_reports r
            LEFT JOIN employees e
              ON e.employee_id = r.employee_id
             AND e.tenant_id = r.tenant_id
            WHERE r.tenant_id = @TenantId
              AND (@EmployeeId IS NULL OR r.employee_id = @EmployeeId)
              AND (@ReportType IS NULL OR r.report_type = @ReportType)
              AND (@From IS NULL OR r.period_end >= @From)
              AND (@To IS NULL OR r.period_start <= @To)
            ORDER BY r.period_start DESC, r.created_at DESC
            """;

        var rows = await _db.QueryAsync<WorkReportListDto>(new CommandDefinition(
            sql,
            new
            {
                TenantId = tenantId,
                EmployeeId = employeeId,
                ReportType = reportType,
                From = from?.Date,
                To = to?.Date
            },
            cancellationToken: ct)).ConfigureAwait(false);

        return rows.ToList();
    }

    public async Task<WorkReportDetailDto?> GetAsync(string tenantId, string reportId,
        CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        const string sql = $"""
            SELECT
              {ApprovalMissing} AS ApprovalMissing,
              r.report_id     AS ReportId,
              r.employee_id   AS EmployeeId,
              e.emp_name      AS EmployeeName,
              r.report_type   AS ReportType,
              r.period_start  AS PeriodStart,
              r.period_end    AS PeriodEnd,
              r.title         AS Title,
              r.content       AS Content,
              r.cause         AS Cause,
              r.action_plan   AS ActionPlan,
              r.status        AS Status,
              r.submitted_at  AS SubmittedAt,
              r.approved_by   AS ApprovedBy,
              r.approved_at   AS ApprovedAt,
              r.reject_reason AS RejectReason,
              r.created_at    AS CreatedAt,
              r.updated_at    AS UpdatedAt
            FROM hr_reports r
            LEFT JOIN employees e
              ON e.employee_id = r.employee_id
             AND e.tenant_id = r.tenant_id
            WHERE r.tenant_id = @TenantId
              AND r.report_id = @ReportId
            """;

        return await _db.QueryFirstOrDefaultAsync<WorkReportDetailDto>(new CommandDefinition(
            sql,
            new { TenantId = tenantId, ReportId = reportId },
            cancellationToken: ct)).ConfigureAwait(false);
    }

    /// <summary>
    /// 이 사람이 이 보고서의 <b>결재자</b>인가(위임 포함).
    /// </summary>
    /// <remarks>
    /// 🔴 봉합 (2026-08-13, 검증 P1-4): 종전엔 본인·관리자만 상세를 볼 수 있어
    /// <b>결재자가 제목만 보고 승인</b>해야 했다. 근태·인사가 걸린 문서를 안 읽고 도장 찍는 구조라
    /// 결재 설정을 켠 고객사에서 바로 막힌다(헌법 #20 워크플로우 끊김).
    ///
    /// ⚠️ 판정 조건은 <c>ApprovalService.ProcessAsync</c> 의 결재 권한 판정과 <b>같아야 한다</b> —
    /// 위임 유효기간을 <c>CURDATE() BETWEEN</c> 으로 보는 것까지 같다. 시간원이 갈리면
    /// "볼 수는 있는데 승인은 안 되는"(또는 그 반대) 자리가 생긴다(19차 P2 와 같은 병).
    ///
    /// 🔴 <b>결재선에 있으면 단계와 무관하게 볼 수 있다.</b> 2단계 결재자도 자기 차례가 오기 전에
    /// 내용을 봐야 판단을 준비한다. 반대로 결재선 밖 사람은 여전히 못 본다.
    /// </remarks>
    public async Task<bool> IsApproverAsync(string tenantId, string reportId, string employeeId,
        CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        const string sql = """
            SELECT COUNT(*)
            FROM hr_reports r
            JOIN approval_documents ad
              ON ad.tenant_id = r.tenant_id
             AND ad.ref_id    = r.report_id
            JOIN approval_doc_lines dl
              ON dl.tenant_id = ad.tenant_id
             AND dl.doc_type  = ad.doc_type
             AND dl.is_active = 1
            WHERE r.tenant_id  = @TenantId
              AND r.report_id  = @ReportId
              AND (
                    dl.approver_id = @EmployeeId
                 OR (dl.delegate_id = @EmployeeId
                     AND dl.delegate_start IS NOT NULL AND dl.delegate_end IS NOT NULL
                     AND CURDATE() BETWEEN dl.delegate_start AND dl.delegate_end)
              )
            """;

        var hit = await _db.ExecuteScalarAsync<int>(new CommandDefinition(
            sql,
            new { TenantId = tenantId, ReportId = reportId, EmployeeId = employeeId },
            cancellationToken: ct)).ConfigureAwait(false);

        return hit > 0;
    }

    public async Task<CreateWorkReportResult> CreateAsync(string tenantId, string employeeId, string employeeName,
        SaveWorkReportRequest request, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        // 연차 신청과 같은 가드 — 없는 사원·퇴사자 이름으로 고아 행이 생기지 않게 한다.
        var empExists = await _db.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM employees WHERE tenant_id=@TenantId AND employee_id=@EmpId AND is_active=1",
            new { TenantId = tenantId, EmpId = employeeId },
            cancellationToken: ct)).ConfigureAwait(false);
        if (empExists == 0)
        {
            throw new InvalidOperationException("보고서를 작성할 수 없는 사원입니다(미존재 또는 퇴직).");
        }

        var reportId = Guid.NewGuid().ToString();
        var reportType = WorkReportTypes.Normalize(request.ReportType);
        var (start, end) = NormalizePeriod(reportType, request.PeriodStart, request.PeriodEnd);
        var title = BuildTitle(request.Title, reportType, start, end, employeeName);
        var (submit, blocker) = await CanSubmitAsync(tenantId, reportType, request.Submit, ct).ConfigureAwait(false);

        const string sql = """
            INSERT INTO hr_reports
              (report_id, tenant_id, employee_id, report_type,
               period_start, period_end, title, content, cause, action_plan,
               status, submitted_at, created_at, updated_at)
            VALUES
              (@ReportId, @TenantId, @EmployeeId, @ReportType,
               @PeriodStart, @PeriodEnd, @Title, @Content, @Cause, @ActionPlan,
               @Status, @SubmittedAt, NOW(6), NOW(6))
            """;

        await _db.ExecuteAsync(new CommandDefinition(
            sql,
            new
            {
                ReportId = reportId,
                TenantId = tenantId,
                EmployeeId = employeeId,
                ReportType = reportType,
                PeriodStart = start,
                PeriodEnd = end,
                Title = title,
                Content = request.Content ?? string.Empty,
                // 경위서가 아니면 비운다 — 다른 종류에 남아 있으면 화면이 헷갈린다.
                Cause = reportType == WorkReportTypes.Incident ? request.Cause : null,
                ActionPlan = reportType == WorkReportTypes.Incident ? request.ActionPlan : null,
                Status = submit ? WorkReportStatuses.Pending : WorkReportStatuses.Draft,
                SubmittedAt = submit ? DateTime.Now : (DateTime?)null
            },
            cancellationToken: ct)).ConfigureAwait(false);

        if (!submit)
        {
            return new CreateWorkReportResult { ReportId = reportId, Saved = true, ApprovalSkipReason = blocker };
        }

        // 🔴 새로 쓰면서 바로 결재에 올리는 경로도 같은 판정을 받는다.
        //    세 경로(신규·수정·상신) 중 하나라도 빠지면 그 자리에서 되는 척이 남는다
        //    — 단계2 알림 배선에서 3경로 중 1개만 걸어 검증에 잡혔던 그것과 같은 병이다.
        var (created, skipReason) = await TriggerApprovalAsync(
            tenantId, reportId, reportType, employeeId, employeeName, title, ct).ConfigureAwait(false);

        return new CreateWorkReportResult
        {
            ReportId = reportId,
            Saved = true,
            ApprovalCreated = created,
            ApprovalSkipReason = skipReason
        };
    }

    public async Task<SubmitWorkReportResult> UpdateAsync(string tenantId, string reportId, string employeeId,
        SaveWorkReportRequest request, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        var reportType = WorkReportTypes.Normalize(request.ReportType);
        var (start, end) = NormalizePeriod(reportType, request.PeriodStart, request.PeriodEnd);
        var title = BuildTitle(request.Title, reportType, start, end, null);
        var (submit, blocker) = await CanSubmitAsync(tenantId, reportType, request.Submit, ct).ConfigureAwait(false);

        // 🔴 작성중·반려 상태에서만 고칠 수 있다.
        //    결재중인 보고서를 고치면 결재자가 본 것과 다른 내용이 승인된다.
        //    승인 완료분은 기록이므로 손대지 않는다.
        // 🔴 본인 것만 — 남의 보고서를 고칠 수 없다(WHERE 에 employee_id).
        const string sql = $"""
            UPDATE hr_reports r
            SET report_type   = @ReportType,
                period_start  = @PeriodStart,
                period_end    = @PeriodEnd,
                title         = @Title,
                content       = @Content,
                cause         = @Cause,
                action_plan   = @ActionPlan,
                status        = @Status,
                submitted_at  = CASE WHEN @Submit THEN NOW(6) ELSE submitted_at END,
                reject_reason = CASE WHEN @Submit THEN NULL ELSE reject_reason END,
                updated_at    = NOW(6)
            WHERE tenant_id = @TenantId
              AND report_id = @ReportId
              AND employee_id = @EmployeeId
              AND (status IN ('draft', 'rejected') OR {ApprovalMissing})
            """;

        var affected = await WriteAfterApprovalLockAsync(tenantId, reportId,
            sql,
            new
            {
                TenantId = tenantId,
                ReportId = reportId,
                EmployeeId = employeeId,
                ReportType = reportType,
                PeriodStart = start,
                PeriodEnd = end,
                Title = title,
                Content = request.Content ?? string.Empty,
                Cause = reportType == WorkReportTypes.Incident ? request.Cause : null,
                ActionPlan = reportType == WorkReportTypes.Incident ? request.ActionPlan : null,
                Status = submit ? WorkReportStatuses.Pending : WorkReportStatuses.Draft,
                Submit = submit
            }, ct).ConfigureAwait(false);

        if (affected == 0)
        {
            return new SubmitWorkReportResult { Saved = false };
        }

        if (!submit)
        {
            // 임시저장이거나, 결재를 걸 수 없어 임시저장으로 남긴 것이다(결함 27). 뒤의 것은 까닭을 함께 돌려준다.
            return new SubmitWorkReportResult { Saved = true, ApprovalCreated = false, ApprovalSkipReason = blocker };
        }

        var empName = await GetEmployeeNameAsync(tenantId, employeeId, ct).ConfigureAwait(false);
        var (created, skipReason) = await TriggerApprovalAsync(
            tenantId, reportId, reportType, employeeId, empName, title, ct).ConfigureAwait(false);

        return new SubmitWorkReportResult
        {
            Saved = true,
            ApprovalCreated = created,
            ApprovalSkipReason = skipReason
        };
    }

    public async Task<SubmitWorkReportResult> SubmitAsync(string tenantId, string reportId, string employeeId,
        string employeeName, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        var detail = await GetAsync(tenantId, reportId, ct).ConfigureAwait(false);
        if (detail is null) return new SubmitWorkReportResult { Saved = false };
        var (submit, blocker) = await CanSubmitAsync(tenantId, detail.ReportType, true, ct).ConfigureAwait(false);

        // 결함 27 — 결재를 걸 수 없으면 「결재중」으로 바꾸지 않는다. 작성중 · 반려는 그대로 두고, 예전에 갇힌 「결재중」은 작성중으로 풀어 준다.
        const string sql = $"""
            UPDATE hr_reports r
            SET reject_reason = CASE WHEN @Submit THEN NULL ELSE reject_reason END,
                submitted_at = CASE WHEN @Submit THEN NOW(6) ELSE submitted_at END,
                status = CASE WHEN @Submit THEN 'pending' WHEN status = 'pending' THEN 'draft' ELSE status END,
                updated_at = NOW(6)
            WHERE tenant_id = @TenantId
              AND report_id = @ReportId
              AND employee_id = @EmployeeId
              AND (status IN ('draft', 'rejected') OR {ApprovalMissing})
            """;

        var affected = await WriteAfterApprovalLockAsync(tenantId, reportId, sql,
            new { TenantId = tenantId, ReportId = reportId, EmployeeId = employeeId, Submit = submit }, ct).ConfigureAwait(false);

        if (affected == 0)
        {
            return new SubmitWorkReportResult { Saved = false };
        }

        if (!submit) return new SubmitWorkReportResult { Saved = true, ApprovalSkipReason = blocker };

        var (created, skipReason) = await TriggerApprovalAsync(tenantId, reportId, detail.ReportType,
            employeeId, employeeName, detail.Title, ct).ConfigureAwait(false);

        return new SubmitWorkReportResult
        {
            Saved = true,
            ApprovalCreated = created,
            ApprovalSkipReason = skipReason
        };
    }

    public async Task<bool> DeleteAsync(string tenantId, string reportId, string employeeId,
        CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        // 🔴 작성중일 때만 지운다. 결재에 올라간 보고서는 기록이라 지우면 안 된다.
        const string sql = """
            DELETE FROM hr_reports
            WHERE tenant_id = @TenantId
              AND report_id = @ReportId
              AND employee_id = @EmployeeId
              AND status = 'draft'
            """;

        var affected = await _db.ExecuteAsync(new CommandDefinition(
            sql,
            new { TenantId = tenantId, ReportId = reportId, EmployeeId = employeeId },
            cancellationToken: ct)).ConfigureAwait(false);

        return affected > 0;
    }

    // ───────────────────────────────────────────────────────────────
    // 헬퍼
    // ───────────────────────────────────────────────────────────────

    /// <summary>지금 올릴 수 있는지 저장하기 전에 묻는다(결함 27). 못 올리면 까닭을 함께 돌려주고, 부르는 쪽은 임시저장으로 남긴다.</summary>
    private async Task<(bool Submit, string? Blocker)> CanSubmitAsync(string tenantId, string reportType, bool wanted, CancellationToken ct)
    {
        if (!wanted) return (false, null);
        var blocker = await ApprovalTriggerHelper
            .DescribeApprovalBlockerAsync(_db, tenantId, WorkReportTypes.ToDocType(reportType), ct).ConfigureAwait(false);
        return (blocker is null, blocker);
    }

    /// <summary>
    /// 결재를 만든다. <b>만들어졌는지, 못 만들었으면 왜인지</b> 돌려준다.
    /// </summary>
    /// <remarks>
    /// 🔴 결재 트리거 실패가 <b>이미 저장된 보고서를 되돌리면 안 된다.</b>
    /// 판매·매입·연차가 쓰는 원칙과 같다 — 본문은 이미 커밋, 결재는 부가.
    /// 다만 삼키지 않고 로그로 남긴다(헌법 #15).
    ///
    /// 🔴 봉합 (2026-08-13, 검증 P0-1): 종전엔 <c>Task</c> 라 <b>결과를 아무도 몰랐다</b>.
    /// 설정이 꺼져 있으면 조용히 지나가는데 화면은 "결재에 올렸습니다" 를 띄웠다 — 되는 척.
    /// 이제 판정을 <b>먼저</b> 물어보고(<see cref="ApprovalTriggerHelper.DescribeApprovalBlockerAsync"/>),
    /// 그 사실을 화면까지 올려보낸다.
    /// </remarks>
    private async Task<(bool Created, string? SkipReason)> TriggerApprovalAsync(
        string tenantId, string reportId, string reportType,
        string employeeId, string employeeName, string title, CancellationToken ct)
    {
        var docType = WorkReportTypes.ToDocType(reportType);

        // 먼저 물어본다 — 못 거는 상태면 이유를 그대로 돌려준다(조용한 실패 제거).
        var blocker = await ApprovalTriggerHelper
            .DescribeApprovalBlockerAsync(_db, tenantId, docType, ct).ConfigureAwait(false);
        if (blocker is not null)
        {
            await BackToDraftAsync(tenantId, reportId, employeeId, ct).ConfigureAwait(false);
            return (false, blocker);
        }

        var failed = "결재 문서가 만들어지지 않았습니다. 결재설정·결재선을 확인해주세요.";
        try
        {
            await ApprovalTriggerHelper.TryCreateApprovalAsync(
                _db,
                docType: docType,
                refId: reportId,
                refNo: reportId[..8],
                title: title,
                // 보고서에는 금액이 없다. 기준금액 자동승인에 걸리지 않도록 0 을 넣는다.
                amount: 0m,
                tenantId: tenantId,
                requesterId: employeeId,
                requesterName: employeeName,
                ct: ct,
                notifier: _notifier).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning(
                $"[ApprovalTrigger] 보고서 {reportId[..8]} 결재 트리거 실패: {ex}");
            // 여기서 끝내지 않는다. 결재 문서는 만들어졌는데 알림만 실패했을 수 있어 아래에서 있는지 본다(결함 27).
            failed = "결재 문서를 만들지 못했습니다. 잠시 후 다시 올려주세요.";
        }

        // 🔴 만들었다고 믿지 않고 "있는지" 본다. 위 판정을 통과해도 중복 방지(exists>0)나
        //    설정 변경이 겹치면 안 만들어질 수 있다 — "만들었을 것" 과 "있다" 는 다르다.
        var created = await _db.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM approval_documents WHERE tenant_id=@TenantId AND doc_type=@DocType AND ref_id=@RefId AND status='pending'",
            new { TenantId = tenantId, DocType = docType, RefId = reportId },
            cancellationToken: ct)).ConfigureAwait(false);

        if (created > 0) return (true, null);
        await BackToDraftAsync(tenantId, reportId, employeeId, ct).ConfigureAwait(false);
        return (false, failed);
    }

    /// <summary>결재가 안 만들어졌으면 작성중으로 되돌린다(결함 27). 「결재중」에 갇히면 고치지도 다시 올리지도 못한다.</summary>
    private Task<int> BackToDraftAsync(string tenantId, string reportId, string employeeId, CancellationToken ct)
        => WriteAfterApprovalLockAsync(tenantId, reportId,
            $"""
            UPDATE hr_reports r SET status = 'draft', submitted_at = NULL, updated_at = NOW(6)
             WHERE tenant_id = @TenantId AND report_id = @ReportId AND employee_id = @EmployeeId AND {ApprovalMissing}
            """,
            new { TenantId = tenantId, ReportId = reportId, EmployeeId = employeeId }, ct);

    /// <summary>보고서를 바꾸기 전에 그 보고서의 결재 문서부터 잠근다. 결재를 올리는 쪽 · 결재하는 쪽과 같은 차례(결재 문서 → 보고서)다(20261231).</summary>
    /// <remarks>보고서부터 잠그면 두 창에서 「올리기」와 「임시저장」을 함께 눌렀을 때 서로 기다리다 한쪽이 밀려난다. 결재 문서가 아직 없어도 그 자리가 잠긴다.</remarks>
    private async Task<int> WriteAfterApprovalLockAsync(string tenantId, string reportId, string sql, object values, CancellationToken ct)
    {
        var type = await _db.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
            "SELECT report_type FROM hr_reports WHERE tenant_id = @TenantId AND report_id = @ReportId",
            new { TenantId = tenantId, ReportId = reportId }, cancellationToken: ct)).ConfigureAwait(false);
        if (type is null) return 0;

        using var tx = _db.BeginTransaction();
        await ApprovalLinkHelper.GetStateAsync(_db, tx, tenantId, WorkReportTypes.ToDocType(type), reportId, ct).ConfigureAwait(false);
        var affected = await _db.ExecuteAsync(new CommandDefinition(sql, values, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        tx.Commit();
        return affected;
    }

    private async Task<string> GetEmployeeNameAsync(string tenantId, string employeeId,
        CancellationToken ct)
        => await _db.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
               "SELECT emp_name FROM employees WHERE tenant_id=@TenantId AND employee_id=@EmpId",
               new { TenantId = tenantId, EmpId = employeeId },
               cancellationToken: ct)).ConfigureAwait(false) ?? "직원";

    /// <summary>
    /// 기간을 종류에 맞게 다듬는다.
    /// </summary>
    /// <remarks>
    /// 일일보고서·경위서는 하루짜리다 — 시작일로 맞춘다.
    /// 뒤집혀 들어오면(종료 &lt; 시작) 바로잡는다. 날짜를 거꾸로 고르는 일은 흔하다.
    /// </remarks>
    private static (DateTime Start, DateTime End) NormalizePeriod(
        string reportType, DateTime start, DateTime end)
    {
        var s = start.Date;
        var e = end.Date;

        if (reportType is WorkReportTypes.Daily or WorkReportTypes.Incident)
        {
            return (s, s);
        }

        return e < s ? (s, s) : (s, e);
    }

    /// <summary>
    /// 제목이 비면 만들어 준다. 목록에서 제목 없는 줄이 보이면 무엇인지 알 수 없다.
    /// </summary>
    private static string BuildTitle(string? title, string reportType,
        DateTime start, DateTime end, string? employeeName)
    {
        if (!string.IsNullOrWhiteSpace(title))
        {
            return title.Length > 200 ? title[..200] : title;
        }

        var label = WorkReportTypes.DisplayName(reportType);
        var period = start == end
            ? $"{start:yyyy-MM-dd}"
            : $"{start:yyyy-MM-dd}~{end:yyyy-MM-dd}";

        return string.IsNullOrWhiteSpace(employeeName)
            ? $"{label} {period}"
            : $"{label} {period} {employeeName}";
    }

    private async Task EnsureOpenAsync(CancellationToken ct)
    {
        if (_db.State != ConnectionState.Open && _db is DbConnection dbc)
        {
            await dbc.OpenAsync(ct).ConfigureAwait(false);
        }
    }
}
