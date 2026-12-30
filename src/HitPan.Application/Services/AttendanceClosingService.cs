using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Dapper;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Interfaces;

namespace HitPan.Application.Services;

/// <summary>20261230 결함 69 — 근태 월마감. 담당자가 올리고, 결재선의 마지막 결재에서 「마감」이 된다(DC-204).</summary>
/// <remarks>
/// 결재관리에서 끝나는 길은 <c>ApprovalService.ProcessAsync</c> 의 근태 마감 갈래다. 여기는 올리기 · 보기와 대표의 화면 처리만 한다.
/// 잠그는 차례는 다른 문서와 같이 「결재 문서 → 근태 마감」이다.
/// </remarks>
public sealed class AttendanceClosingService : IAttendanceClosingService
{
    public const string DocType = "attendance_closing";
    private const string AfterClosingMark = "마감 뒤 고침 — ";
    internal const string OwnRequestMessage = "본인이 올린 근태 마감은 승인할 수 없습니다. 대표님이나 다른 결재자에게 요청해 주세요.";

    private readonly IDbConnection _db;
    private readonly INotificationService? _notifier;

    public AttendanceClosingService(IDbConnection db, INotificationService? notifier = null)
    {
        _db = db;
        _notifier = notifier;
    }

    public async Task<AttendanceClosingDto> GetAsync(string tenantId, string month, string? viewerEmployeeId, CancellationToken ct = default)
    {
        var first = ParseMonth(month);
        await EnsureOpenAsync(ct);
        var dto = await _db.QueryFirstOrDefaultAsync<AttendanceClosingDto>(new CommandDefinition(
            """
            SELECT c.status AS Status, r.emp_name AS RequestedByName, c.requested_at AS RequestedAt,
                   d.emp_name AS DecidedByName, c.decided_at AS DecidedAt, c.reject_reason AS RejectReason,
                   EXISTS (SELECT 1 FROM approval_documents ad
                            WHERE ad.tenant_id = c.tenant_id AND ad.doc_type = @DocType AND ad.ref_id = c.closing_id
                              AND ad.status = 'pending') AS InApproval
              FROM attendance_closing c
              LEFT JOIN employees r ON r.tenant_id = c.tenant_id AND r.employee_id = c.requested_by
              LEFT JOIN employees d ON d.tenant_id = c.tenant_id AND d.employee_id = c.decided_by
             WHERE c.tenant_id = @TenantId AND c.close_month = @Month
            """,
            new { TenantId = tenantId, Month = month, DocType }, cancellationToken: ct)) ?? new AttendanceClosingDto();
        dto.Month = month;
        (dto.LateCount, dto.AbsentCount) = await CountMarksAsync(_db, tenantId, first, ct);

        if (dto.Status == "pending")
        {
            if (dto.InApproval) await ApprovalLinkHelper.MarkCanProcessAsync(_db, tenantId, viewerEmployeeId, [dto], ct);
            else dto.CanProcess = await IsOwnerAsync(null, tenantId, viewerEmployeeId, ct);
        }
        return dto;
    }

    public async Task<string> SubmitAsync(string tenantId, string month, string requesterEmployeeId, CancellationToken ct = default)
    {
        var first = ParseMonth(month);
        if (first >= new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1))
            throw new InvalidOperationException("지난달까지만 마감할 수 있습니다. 이번 달은 다음 달에 올려 주세요.");

        await EnsureOpenAsync(ct);
        var requesterName = await _db.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT emp_name FROM employees WHERE tenant_id = @TenantId AND employee_id = @Id",
            new { TenantId = tenantId, Id = requesterEmployeeId }, cancellationToken: ct))
            ?? throw new InvalidOperationException("사원 정보를 찾을 수 없어 올리지 못했습니다.");

        var id = await SavePendingAsync(tenantId, month, requesterEmployeeId, ct);

        var (late, absent) = await CountMarksAsync(_db, tenantId, first, ct);
        await ApprovalTriggerHelper.TryCreateApprovalAsync(_db, DocType, id, month,
            $"{MonthLabel(first)} 근태 마감 (지각 {late}건 · 결근 {absent}건)", 0m, tenantId, requesterEmployeeId, requesterName, ct, _notifier);

        // 20261231 — 올리는 사이 대표님이 먼저 처리했을 수 있다. 결재 문서가 없다고 「결재를 쓰지 않는 회사」라고 하지 않고 지금 상태를 말한다.
        var now = await _db.QueryFirstOrDefaultAsync<(string? Status, string? Reason)>(new CommandDefinition(
            "SELECT status AS Status, reject_reason AS Reason FROM attendance_closing WHERE tenant_id = @TenantId AND closing_id = @Id",
            new { TenantId = tenantId, Id = id }, cancellationToken: ct));
        if (now.Status == "closed") return $"{MonthLabel(first)} 근태 마감을 올렸고, 이미 승인되어 마감되었습니다.";
        if (now.Status == "rejected")
            return $"{MonthLabel(first)} 근태 마감을 올렸지만 이미 반려되었습니다." + (string.IsNullOrWhiteSpace(now.Reason) ? "" : $" 사유: {now.Reason}");

        // 「올렸다」만 말하면 결재를 안 쓰는 회사에서는 누가 마감하는지 모른다. 실제로 결재 문서가 생겼는지 보고 말한다.
        return await ApprovalLinkHelper.GetStateAsync(_db, null, tenantId, DocType, id, ct) == ApprovalLinkState.Pending
            ? $"{MonthLabel(first)} 근태 마감을 결재에 올렸습니다. 결재가 끝나면 마감됩니다."
            : $"{MonthLabel(first)} 근태 마감을 올렸습니다. 근태 마감 결재를 쓰지 않는 회사라 대표님이 이 화면에서 승인하면 마감됩니다.";
    }

    private async Task<string> SavePendingAsync(string tenantId, string month, string requesterEmployeeId, CancellationToken ct)
    {
        using var tx = _db is DbConnection dbc ? await dbc.BeginTransactionAsync(ct) : _db.BeginTransaction();

        // 둘이 같은 순간에 올려도 한 달에 한 줄뿐이다(uq_att_closing_month).
        var newId = Guid.NewGuid().ToString();
        await _db.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO attendance_closing (closing_id, tenant_id, close_month, status, requested_by, requested_at)
            VALUES (@Id, @TenantId, @Month, 'pending', @Who, NOW(6))
            ON DUPLICATE KEY UPDATE closing_id = closing_id
            """,
            new { Id = newId, TenantId = tenantId, Month = month, Who = requesterEmployeeId }, tx, cancellationToken: ct));
        var row = await _db.QuerySingleAsync<(string Id, string Status)>(new CommandDefinition(
            "SELECT closing_id AS Id, status AS Status FROM attendance_closing WHERE tenant_id = @TenantId AND close_month = @Month FOR UPDATE",
            new { TenantId = tenantId, Month = month }, tx, cancellationToken: ct));

        if (row.Id != newId)
        {
            if (row.Status == "closed") throw new InvalidOperationException("이미 마감한 달입니다.");
            if (row.Status != "rejected") throw new InvalidOperationException("이미 올린 달입니다. 승인을 기다리고 있습니다. 대표님은 이 화면에서 바로 승인하거나 반려할 수 있습니다.");
            await _db.ExecuteAsync(new CommandDefinition(
                """
                UPDATE attendance_closing
                   SET status = 'pending', requested_by = @Who, requested_at = NOW(6), decided_by = NULL, decided_at = NULL, reject_reason = NULL
                 WHERE tenant_id = @TenantId AND closing_id = @Id
                """,
                new { TenantId = tenantId, row.Id, Who = requesterEmployeeId }, tx, cancellationToken: ct));
        }
        tx.Commit();
        return row.Id;
    }

    public async Task<string?> FindIdAsync(string tenantId, string month, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        return await _db.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT closing_id FROM attendance_closing WHERE tenant_id = @TenantId AND close_month = @Month",
            new { TenantId = tenantId, Month = month }, cancellationToken: ct));
    }

    public async Task<string> DecideAsync(
        string tenantId, DecideAttendanceClosingRequest req, string actorEmployeeId, string? actorName, CancellationToken ct = default)
    {
        var first = ParseMonth(req.Month);
        if (req.Action is not ("approved" or "rejected")) throw new InvalidOperationException("승인 · 반려 가운데 하나를 골라 주세요.");

        var id = await FindIdAsync(tenantId, req.Month, ct)
            ?? throw new InvalidOperationException("아직 올리지 않은 달입니다.");

        using var tx = _db is DbConnection dbc ? await dbc.BeginTransactionAsync(ct) : _db.BeginTransaction();
        await ApprovalLinkHelper.EnsureLineOrderAsync(_db, tx, tenantId, DocType, id, actorEmployeeId, ct);
        if (!await IsOwnerAsync(tx, tenantId, actorEmployeeId, ct))
            throw new InvalidOperationException("근태 마감은 대표님만 이 화면에서 승인 · 반려할 수 있습니다.");
        await ApprovalLinkHelper.CloseLinkedAsync(_db, tx, tenantId, DocType, id, req.Action,
            actorEmployeeId, actorName, req.Reason, includeApproved: false, ct);
        if (await ApplyDecisionAsync(_db, tx, tenantId, id, req.Action, actorEmployeeId, req.Reason, ct) == 0)
            throw new InvalidOperationException("이미 처리된 근태 마감입니다.");
        tx.Commit();
        return req.Action == "approved" ? $"{MonthLabel(first)} 근태를 마감했습니다." : $"{MonthLabel(first)} 근태 마감을 반려했습니다.";
    }

    /// <summary>대기 중인 마감을 「마감」 또는 「반려」로 바꾼다. 결재관리와 근태 화면이 같이 쓴다. 바꾼 줄 수를 돌려준다.</summary>
    /// <remarks>올린 사람은 자기 것을 승인하지 못한다. 대표는 되고, 반려는 누구나 된다(경비와 같은 규칙).</remarks>
    internal static async Task<int> ApplyDecisionAsync(
        IDbConnection db, IDbTransaction tx, string tenantId, string closingId, string action, string? actorEmployeeId, string? reason, CancellationToken ct)
    {
        var rejected = action == "rejected";
        var note = rejected && !string.IsNullOrWhiteSpace(reason) ? reason.Trim() : null;
        if (!rejected && !string.IsNullOrWhiteSpace(actorEmployeeId))
        {
            var requester = await db.ExecuteScalarAsync<string?>(new CommandDefinition(
                "SELECT requested_by FROM attendance_closing WHERE tenant_id = @TenantId AND closing_id = @Id FOR UPDATE",
                new { TenantId = tenantId, Id = closingId }, tx, cancellationToken: ct));
            if (string.Equals(requester, actorEmployeeId, StringComparison.OrdinalIgnoreCase)
                && !await ExpenseApproverGuard.IsOwnerEmployeeAsync(db, tx, tenantId, actorEmployeeId, ct))
                throw new InvalidOperationException(OwnRequestMessage);
        }
        return await db.ExecuteAsync(new CommandDefinition(
            """
            UPDATE attendance_closing
               SET status = @Status, decided_by = @Who, decided_at = NOW(6), reject_reason = LEFT(@Reason, 500)
             WHERE tenant_id = @TenantId AND closing_id = @Id AND status = 'pending'
            """,
            new { Status = rejected ? "rejected" : "closed", Who = actorEmployeeId, Reason = note, TenantId = tenantId, Id = closingId },
            tx, cancellationToken: ct));
    }

    /// <summary>
    /// 마감한 달의 근태를 고치는 것이면 사유 앞에 「마감 뒤 고침」을 붙인다. 마감 뒤에도 고칠 수 있지만 이력에 드러나야 한다(DC-204).
    /// </summary>
    /// <remarks>근태를 고치는 바로 그 거래에서 부른다. 마감 줄을 나눠 잠가, 보는 사이에 마감되는 틈을 막는다.</remarks>
    internal static async Task<string> NoteAfterClosingAsync(
        IDbConnection db, IDbTransaction tx, string tenantId, DateTime workDate, string reason, CancellationToken ct)
    {
        var status = await db.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT status FROM attendance_closing WHERE tenant_id = @TenantId AND close_month = @Month LOCK IN SHARE MODE",
            new { TenantId = tenantId, Month = workDate.ToString("yyyyMM", CultureInfo.InvariantCulture) }, tx, cancellationToken: ct));
        if (status != "closed") return reason;
        var noted = AfterClosingMark + reason;
        return noted.Length > HrService.EditCheckOutReasonMax ? noted[..HrService.EditCheckOutReasonMax] : noted;
    }

    /// <summary>자동 로그아웃이 마감한 달의 줄에 퇴근을 적었으면 「마감 뒤 고침」 이력을 한 줄 남긴다. 마감 전이면 아무것도 안 한다.</summary>
    /// <remarks>퇴근을 적는 바로 그 거래에서 부른다. 사람이 고친 것이 아니므로 고친 사람은 비운다.</remarks>
    public static async Task RecordAutoCheckOutAsync(
        IDbConnection db, IDbTransaction tx, string tenantId, string attendanceId, DateTime workDate, string? beforeSource, DateTime checkOut, CancellationToken ct)
    {
        const string reason = "자동 로그아웃으로 적은 퇴근";
        var noted = await NoteAfterClosingAsync(db, tx, tenantId, workDate, reason, ct).ConfigureAwait(false);
        if (noted == reason) return;

        // 근태 이력(HrService.GetCheckOutHistoryAsync)이 읽는 키와 같다.
        static string Json(DateTime? at, string? source) => JsonSerializer.Serialize(new Dictionary<string, string?>
        {
            ["check_out"] = at?.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
            ["source"] = source,
        });
        await db.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO audit_trail
                (log_id, tenant_id, user_id, action_type, entity_type, entity_id, before_value, after_value, reason)
            VALUES (UUID(), @TenantId, NULL, 'update', 'attendance', @Id, @Before, @After, @Reason)
            """,
            new { TenantId = tenantId, Id = attendanceId, Before = Json(null, beforeSource), After = Json(checkOut, "cooltime"), Reason = noted },
            tx, cancellationToken: ct)).ConfigureAwait(false);
    }

    /// <summary>그 달의 지각 · 결근 건수. 결재 상세도 이것을 쓴다.</summary>
    internal static async Task<(int Late, int Absent)> CountMarksAsync(IDbConnection db, string tenantId, DateTime first, CancellationToken ct)
        => await db.QuerySingleAsync<(int, int)>(new CommandDefinition(
            """
            SELECT CAST(COALESCE(SUM(status = 'late'), 0) AS SIGNED), CAST(COALESCE(SUM(status = 'absent'), 0) AS SIGNED)
              FROM attendance WHERE tenant_id = @TenantId AND work_date >= @From AND work_date < @To
            """,
            new { TenantId = tenantId, From = first, To = first.AddMonths(1) }, cancellationToken: ct));

    internal static DateTime ParseMonth(string? month)
        => DateTime.TryParseExact(month, "yyyyMM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var first)
            ? first : throw new InvalidOperationException("마감할 달을 골라 주세요.");

    internal static string MonthLabel(DateTime first) => $"{first.Year}년 {first.Month}월";

    private async Task<bool> IsOwnerAsync(IDbTransaction? tx, string tenantId, string? employeeId, CancellationToken ct)
        => !string.IsNullOrWhiteSpace(employeeId) && await ExpenseApproverGuard.IsOwnerEmployeeAsync(_db, tx, tenantId, employeeId, ct);

    private async Task EnsureOpenAsync(CancellationToken ct)
    {
        if (_db.State == ConnectionState.Open) return;
        if (_db is DbConnection c) { await c.OpenAsync(ct); return; }
        _db.Open();
    }
}
