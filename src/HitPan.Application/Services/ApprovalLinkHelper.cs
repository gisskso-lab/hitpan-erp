using System.Data;
using Dapper;
using HitPan.Application.DTOs.Approval;

namespace HitPan.Application.Services;

/// <summary>업무 문서 하나에 걸린 결재의 상태.</summary>
public enum ApprovalLinkState
{
    /// <summary>결재 문서가 없다(결재를 안 쓰는 회사이거나 아직 안 올렸다).</summary>
    None,
    Pending,
    Approved,
    Rejected,
    Cancelled,
}

/// <summary>반려 · 취소된 결재를 다시 열 때 새로 적는 값.</summary>
public sealed record ApprovalReopenValues(
    string TenantId, string DocType, string RefId, string? RefNo, string Title, decimal Amount,
    string RequesterId, string RequesterName);

/// <summary>
/// 결재 문서와 업무 문서를 잇는 한 자리(20261229 결함 17 · 18 · 21).
/// </summary>
/// <remarks>
/// 부르는 쪽의 연결 · 거래를 받아 쓴다. 서비스끼리 서로 부르지 않는다.
/// <b>잠그는 차례는 언제나 「결재 문서 → 업무 문서 → 장부」다.</b> 업무 화면에서 처리할 때도 결재 문서를 먼저 닫는다.
/// 차례가 갈리면 두 사람이 동시에 누를 때 서로 기다리다 멈춘다.
/// </remarks>
public static class ApprovalLinkHelper
{
    private const string FromScreen = "업무 화면에서 처리";

    /// <summary>
    /// 업무 화면이 처리한 결과로 결재 문서를 닫는다. 대기인 것만 닫고, <paramref name="includeApproved"/> 면 승인된 것도 닫는다.
    /// </summary>
    /// <param name="toStatus"><c>approved</c> · <c>rejected</c> · <c>cancelled</c></param>
    /// <returns>닫았으면 true. 결재 문서가 없거나 이미 닫혀 있으면 false(문제가 아니다).</returns>
    /// <remarks>
    /// 승인 · 반려는 결재 이력에 한 줄을 남긴다. 취소는 결재 행위가 아니라서 이력 대신 문서 메모에 덧붙인다.
    /// 사원과 이어지지 않은 계정이 누르면 사원 칸은 비우고 이력에는 계정 이름을 적는다. 누른 계정은 감사 기록에 남긴다. 결재 문서가 없어도 남긴다(20261231).
    /// </remarks>
    /// <param name="actorUserId">누른 계정 번호. 사원 번호가 비었을 때만 쓴다.</param>
    public static async Task<bool> CloseLinkedAsync(
        IDbConnection db, IDbTransaction tx, string tenantId, string docType, string refId, string toStatus,
        string? actorEmployeeId, string? actorName, string? comment, bool includeApproved, CancellationToken ct, string? actorUserId = null)
    {
        if (toStatus is not ("approved" or "rejected" or "cancelled"))
            throw new ArgumentOutOfRangeException(nameof(toStatus), toStatus, "결재를 닫을 수 없는 상태입니다.");

        var accountOnly = string.IsNullOrWhiteSpace(actorEmployeeId) && !string.IsNullOrWhiteSpace(actorUserId);
        if (accountOnly)
        {
            actorEmployeeId = null;
            await AccountTrail.WriteAsync(db, tx, tenantId, actorUserId, toStatus, docType, refId, "사원과 이어지지 않은 계정이 업무 화면에서 처리", ct).ConfigureAwait(false);
        }

        var note = string.IsNullOrWhiteSpace(comment) ? FromScreen : $"{FromScreen} — {comment.Trim()}";
        if (note.Length > 500) note = note[..500];
        var cancelled = toStatus == "cancelled";

        var closed = await db.ExecuteAsync(new CommandDefinition(
            """
            UPDATE approval_documents
               SET status = @ToStatus, completed_at = NOW(6), updated_at = NOW(6), updated_by = @Actor,
                   memo = CASE WHEN @Cancelled = 1
                               THEN LEFT(CONCAT(COALESCE(CONCAT(memo, ' / '), ''), @Note), 500)
                               ELSE memo END
             WHERE tenant_id = @TenantId AND doc_type = @DocType AND ref_id = @RefId
               AND (status = 'pending' OR (@IncludeApproved = 1 AND status = 'approved'))
            """,
            new
            {
                ToStatus = toStatus, Actor = actorEmployeeId, Cancelled = cancelled ? 1 : 0, Note = note,
                TenantId = tenantId, DocType = docType, RefId = refId, IncludeApproved = includeApproved ? 1 : 0
            }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

        if (closed == 0) return false;
        if (cancelled) return true;

        if (string.IsNullOrWhiteSpace(actorName) && !string.IsNullOrWhiteSpace(actorEmployeeId))
        {
            actorName = await db.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
                "SELECT emp_name FROM employees WHERE tenant_id = @TenantId AND employee_id = @Actor",
                new { TenantId = tenantId, Actor = actorEmployeeId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        }
        if (string.IsNullOrWhiteSpace(actorName) && accountOnly)
        {
            actorName = await db.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
                "SELECT user_name FROM users WHERE tenant_id = @TenantId AND user_id = @UserId",
                new { TenantId = tenantId, UserId = actorUserId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        }
        if (string.IsNullOrWhiteSpace(actorName)) actorName = "업무 화면";
        if (actorName.Length > 50) actorName = actorName[..50];

        await db.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO approval_history
              (history_id, tenant_id, approval_id, seq_no, approver_id, approver_name, is_delegated, original_approver_id, action, comment)
            SELECT UUID(), d.tenant_id, d.approval_id, d.current_seq, @Actor, @ActorName, 0, NULL, @Action, @Note
              FROM approval_documents d
             WHERE d.tenant_id = @TenantId AND d.doc_type = @DocType AND d.ref_id = @RefId
            """,
            new
            {
                Actor = actorEmployeeId ?? string.Empty, ActorName = actorName, Action = toStatus, Note = note,
                TenantId = tenantId, DocType = docType, RefId = refId
            }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// 반려 · 취소된 결재를 <b>같은 문서로</b> 처음 결재자부터 다시 연다. 대기 · 승인이면 아무 일도 안 한다.
    /// </summary>
    /// <remarks>
    /// 새 행을 만들지 않는 까닭: 결재 문서는 업무 문서 하나에 하나뿐이다(<c>uq_tenant_ref</c>).
    /// 지난 이력은 그대로 두고, 다시 올린 때(<c>requested_at</c>)보다 앞선 이력을 「지난 결재」로 나눠 보인다.
    /// </remarks>
    public static async Task<bool> ReopenAsync(
        IDbConnection db, IDbTransaction? tx, ApprovalReopenValues doc, CancellationToken ct)
        => await db.ExecuteAsync(new CommandDefinition(
            """
            UPDATE approval_documents
               SET status = 'pending', current_seq = 1,
                   ref_no = @RefNo, title = @Title, amount = @Amount,
                   requester_id = @RequesterId, requester_name = @RequesterName,
                   requested_at = NOW(6), completed_at = NULL, updated_at = NOW(6), updated_by = @RequesterId
             WHERE tenant_id = @TenantId AND doc_type = @DocType AND ref_id = @RefId
               AND status IN ('rejected', 'cancelled')
            """,
            new
            {
                doc.TenantId, doc.DocType, doc.RefId, doc.RefNo, doc.Title, doc.Amount,
                doc.RequesterId, doc.RequesterName
            }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false) > 0;

    /// <summary>지금 결재선을 세어 결재 단계 수로 적는다. 결재 문서를 만들거나 다시 연 <b>바로 그 거래에서, 그 뒤에</b> 부른다(20261231).</summary>
    /// <remarks>
    /// 먼저 세면 그 사이 결재자가 퇴사했을 때 단계 수가 남은 결재자보다 많아져, 마지막 차례에 결재할 사람이 없다.
    /// 결재 문서를 「대기」로 적는 순간 퇴사 처리와 차례가 정해진다. 퇴사가 먼저면 여기서 줄어든 수를 읽고, 여기가 먼저면 퇴사가 이 문서를 회수한다.
    /// 결재선은 나눠 잠금으로 읽는다. 결재 설정을 저장하는 중이면 끝날 때까지 기다린다. 잠그는 차례는 퇴사와 같은 「결재 문서 → 결재선」이다.
    /// </remarks>
    /// <returns>결재 단계 수. 0이면 결재할 사람이 없다. 부르는 쪽이 거래를 되돌린다.</returns>
    internal static async Task<int> CountStepsAsync(
        IDbConnection db, IDbTransaction tx, string tenantId, string docType, string refId, CancellationToken ct)
    {
        var steps = await db.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM approval_doc_lines WHERE tenant_id = @TenantId AND doc_type = @DocType AND is_active = 1 LOCK IN SHARE MODE",
            new { TenantId = tenantId, DocType = docType }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        await db.ExecuteAsync(new CommandDefinition(
            "UPDATE approval_documents SET total_lines = @Steps WHERE tenant_id = @TenantId AND doc_type = @DocType AND ref_id = @RefId",
            new { Steps = steps, TenantId = tenantId, DocType = docType, RefId = refId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        return steps;
    }

    /// <summary>
    /// 업무 문서에 걸린 결재의 상태. 급여 지급 · 사직서 수리 · 수정 가능 판정이 모두 이것을 쓴다.
    /// </summary>
    /// <remarks>
    /// 거래 안에서 부르면 그 줄을 잠그고 읽는다(<c>FOR UPDATE</c>). 본 뒤에 결재가 바뀌면 안 되기 때문이다.
    /// </remarks>
    public static async Task<ApprovalLinkState> GetStateAsync(
        IDbConnection db, IDbTransaction? tx, string tenantId, string docType, string refId, CancellationToken ct)
    {
        var status = await db.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
            "SELECT status FROM approval_documents WHERE tenant_id = @TenantId AND doc_type = @DocType AND ref_id = @RefId"
            + (tx is null ? string.Empty : " FOR UPDATE"),
            new { TenantId = tenantId, DocType = docType, RefId = refId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        return status switch
        {
            null => ApprovalLinkState.None,
            "pending" => ApprovalLinkState.Pending,
            "approved" => ApprovalLinkState.Approved,
            "rejected" => ApprovalLinkState.Rejected,
            "cancelled" => ApprovalLinkState.Cancelled,
            _ => throw new InvalidOperationException($"알 수 없는 결재 상태입니다: {status}"),
        };
    }

    /// <summary>
    /// 결재 순서 — 결재가 진행 중인 문서면 대표만 업무 화면에서 처리한다. 다른 분은 결재관리에서 결재선대로 한다.
    /// </summary>
    /// <remarks>
    /// 결재 문서를 잠그고 본다. 결재 문서와 업무 문서를 바꾸는 바로 그 거래 안에서, 맨 먼저 부른다. 승인 · 반려 모두 같다.
    /// 결재 문서가 없거나 이미 닫혔으면 지나간다.
    /// </remarks>
    /// <param name="actorUserId">누른 계정 번호. 사원과 이어지지 않은 대표를 알아보는 데 쓴다.</param>
    public static async Task EnsureLineOrderAsync(
        IDbConnection db, IDbTransaction tx, string tenantId, string docType, string refId, string? actorEmployeeId, CancellationToken ct,
        string? actorUserId = null)
    {
        if (await GetStateAsync(db, tx, tenantId, docType, refId, ct).ConfigureAwait(false) != ApprovalLinkState.Pending) return;
        if (await ExpenseApproverGuard.IsOwnerAsync(db, tx, tenantId, actorEmployeeId, actorUserId, ct).ConfigureAwait(false)) return;
        throw new InvalidOperationException(InApprovalMessage(docType));
    }

    /// <summary>결재를 올린 사람인가. 결재 문서를 잠그고 본다. 사원과 이어지지 않은 계정은 누구와도 같다고 보지 않는다.</summary>
    internal static async Task<bool> IsRequesterAsync(
        IDbConnection db, IDbTransaction tx, string tenantId, string docType, string refId, string? actorEmployeeId, CancellationToken ct)
    {
        var requester = await db.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
            "SELECT requester_id FROM approval_documents WHERE tenant_id = @TenantId AND doc_type = @DocType AND ref_id = @RefId FOR UPDATE",
            new { TenantId = tenantId, DocType = docType, RefId = refId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        return !string.IsNullOrWhiteSpace(actorEmployeeId) && actorEmployeeId != "unknown"
            && string.Equals(requester, actorEmployeeId, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>결재가 진행 중인 문서를 업무 화면에서 처리하려 할 때 보이는 글.</summary>
    internal static string InApprovalMessage(string docType) => docType switch
    {
        "expense" => ExpenseApproverGuard.InApprovalMessage,
        "leave" => "결재가 진행 중인 휴가 신청입니다. 결재관리에서 결재선대로 처리해 주세요.",
        "absence" => "결재가 진행 중인 휴직입니다. 결재관리에서 결재선대로 처리해 주세요.",
        "overtime" => "결재가 진행 중인 초과근무입니다. 결재관리에서 결재선대로 처리해 주세요.",
        "attendance_closing" => "결재가 진행 중인 근태 마감입니다. 결재관리에서 결재선대로 처리해 주세요.",
        _ => "결재가 진행 중인 문서입니다. 결재관리에서 결재선대로 처리해 주세요.",
    };

    /// <summary>목록의 결재 중인 줄에, 보는 사람이 그 화면에서 처리할 수 있는지를 적는다. 막는 판정과 같은 함수를 쓴다.</summary>
    internal static async Task MarkCanProcessAsync(
        IDbConnection db, string tenantId, string? viewerEmployeeId, IEnumerable<IApprovalRow> rows, CancellationToken ct, string? viewerUserId = null)
    {
        var waiting = rows.Where(r => r.InApproval).ToList();
        if (waiting.Count == 0) return;
        var can = await ExpenseApproverGuard.IsOwnerAsync(db, null, tenantId, viewerEmployeeId, viewerUserId, ct).ConfigureAwait(false);
        foreach (var row in waiting) row.CanProcess = can;
    }

    /// <summary>
    /// 결재관리에서 처리했는데 업무 문서가 이미 처리돼 있을 때 부른다. 결과가 같으면 통과하고, 다르면 예외로 전체를 되돌린다.
    /// </summary>
    /// <param name="toStatus">이번 결재의 결과. <c>approved</c> · <c>rejected</c></param>
    /// <remarks>
    /// 거뒀거나 사라진 업무 문서는 반려로 정리할 수 있게 둔다. 둘 다 막으면 결재가 영영 대기로 남는다.
    /// </remarks>
    public static async Task EnsureSameOutcomeAsync(
        IDbConnection db, IDbTransaction tx, string tenantId, string docType, string refId, string toStatus, CancellationToken ct)
    {
        var now = await GetSourceStateAsync(db, tx, tenantId, docType, refId, ct).ConfigureAwait(false);
        if (toStatus == "approved" && now == ApprovalLinkState.Approved) return;
        if (toStatus == "rejected" && now is ApprovalLinkState.Rejected or ApprovalLinkState.Cancelled or ApprovalLinkState.None) return;

        throw new InvalidOperationException(DescribeSource(now) + (toStatus == "approved" ? " 승인할 수 없습니다." : " 반려할 수 없습니다."));
    }

    /// <summary>업무 문서가 이미 어떻게 됐는지 사용자 말로.</summary>
    internal static string DescribeSource(ApprovalLinkState state) => state switch
    {
        ApprovalLinkState.Approved => "업무 화면에서 이미 승인된 문서입니다.",
        ApprovalLinkState.Rejected => "업무 화면에서 이미 반려된 문서입니다.",
        ApprovalLinkState.Cancelled => "신청을 거둔 문서입니다.",
        ApprovalLinkState.None => "원래 문서를 찾을 수 없습니다.",
        _ => "아직 처리되지 않은 문서입니다.",
    };

    /// <summary>
    /// 업무 문서 자신의 상태를 결재와 같은 말로 읽는다. 거래 안이면 잠그고 읽는다.
    /// </summary>
    /// <returns><see cref="ApprovalLinkState.None"/> = 업무 문서가 없거나, 업무 문서와 이어지지 않는 종류다.</returns>
    internal static async Task<ApprovalLinkState> GetSourceStateAsync(
        IDbConnection db, IDbTransaction? tx, string tenantId, string docType, string refId, CancellationToken ct)
    {
        foreach (var sql in SourceStatusSql(docType))
        {
            var status = await db.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
                sql + (tx is null ? string.Empty : " FOR UPDATE"),
                new { TenantId = tenantId, RefId = refId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
            if (status is not null) return ToState(docType, status);
        }
        return ApprovalLinkState.None;
    }

    /// <summary>업무 화면에서 바로 승인 · 반려하는 문서의 신청자(20261230 결함 22). 그런 종류가 아니거나 문서가 없으면 null.</summary>
    internal static async Task<string?> FindSourceEmployeeAsync(
        IDbConnection db, string tenantId, string docType, string refId, CancellationToken ct)
    {
        string[] sources = docType switch
        {
            "leave" => ["SELECT employee_id FROM leave_requests WHERE tenant_id = @TenantId AND request_id = @RefId"],
            "absence" => ["SELECT employee_id FROM employee_leave_of_absence WHERE tenant_id = @TenantId AND absence_id = @RefId"],
            "overtime" => ["SELECT employee_id FROM overtime WHERE tenant_id = @TenantId AND overtime_id = @RefId"],
            "expense" =>
            [
                "SELECT employee_id FROM hr_expense_requests WHERE tenant_id = @TenantId AND request_id = @RefId",
                "SELECT employee_id FROM expenses WHERE tenant_id = @TenantId AND expense_id = @RefId",
            ],
            AttendanceClosingService.DocType => ["SELECT requested_by FROM attendance_closing WHERE tenant_id = @TenantId AND closing_id = @RefId"],
            _ => [],
        };
        foreach (var sql in sources)
        {
            var found = await db.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
                sql, new { TenantId = tenantId, RefId = refId }, cancellationToken: ct)).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(found)) return found;
        }
        return null;
    }

    /// <summary>업무 문서와 이어지는 종류인가. 옛 ERP 전표 결재는 이어지지 않는다.</summary>
    internal static bool HasSource(string docType) => SourceStatusSql(docType).Length > 0;

    /// <summary>업무 문서를 「대기」로 적은 뒤에 결재를 올리고, 그 사이 업무 화면이 처리할 수 있는 종류인가. 사직서는 결재를 먼저 올린다.</summary>
    internal static bool WritesPendingFirst(string docType)
        => docType is "leave" or "absence" or "overtime" or "expense" or AttendanceClosingService.DocType
           || docType.StartsWith("report_", StringComparison.Ordinal);

    private static string[] SourceStatusSql(string docType) => docType switch
    {
        "leave" => ["SELECT status FROM leave_requests WHERE tenant_id = @TenantId AND request_id = @RefId"],
        "absence" => ["SELECT status FROM employee_leave_of_absence WHERE tenant_id = @TenantId AND absence_id = @RefId"],
        "overtime" => ["SELECT status FROM overtime WHERE tenant_id = @TenantId AND overtime_id = @RefId"],
        "resignation" => ["SELECT status FROM resignation_letters WHERE tenant_id = @TenantId AND resignation_id = @RefId"],
        "payslip" => ["SELECT status FROM payroll_slips WHERE tenant_id = @TenantId AND slip_id = @RefId"],
        AttendanceClosingService.DocType => ["SELECT status FROM attendance_closing WHERE tenant_id = @TenantId AND closing_id = @RefId"],
        // 경비는 적히는 표가 둘이다. 직원 신청을 먼저 본다.
        "expense" =>
        [
            "SELECT status FROM hr_expense_requests WHERE tenant_id = @TenantId AND request_id = @RefId",
            "SELECT approval_status FROM expenses WHERE tenant_id = @TenantId AND expense_id = @RefId AND is_active = 1",
        ],
        _ when docType.StartsWith("report_", StringComparison.Ordinal) =>
            ["SELECT status FROM hr_reports WHERE tenant_id = @TenantId AND report_id = @RefId"],
        _ => [],
    };

    private static ApprovalLinkState ToState(string docType, string status) => status switch
    {
        // 급여는 「확정」이 결재를 기다리는 상태다. 결재는 급여표를 안 바꾼다.
        "confirmed" when docType == "payslip" => ApprovalLinkState.Pending,
        "paid" => ApprovalLinkState.Approved,
        "pending" => ApprovalLinkState.Pending,
        // 휴직중 · 복직 · 퇴사완료 · 근태 마감은 승인된 뒤의 상태다.
        "approved" or "active" or "returned" or "completed" or "closed" => ApprovalLinkState.Approved,
        "rejected" => ApprovalLinkState.Rejected,
        _ => ApprovalLinkState.Cancelled,   // 작성중 · 취소 · 철회 — 결재를 기다리지 않는다
    };
}
