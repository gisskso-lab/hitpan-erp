using System.Data;
using Dapper;
using HitPan.API.Security;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;

namespace HitPan.API.Controllers;

/// <summary>
/// 통합 캘린더 API — 4축(수금/입금/연차/이슈) 통합 조회 컨트롤러.
/// 사장님 결재 2026-05-26 (통합 캘린더 + 카드 모달 가도).
/// §#2 tenant_id JWT 클레임 전용 / §#4 decimal / §#15 빈 catch 금지 / §#16 QueryMultipleAsync.
/// 5/26 봉합: GetConnectionString → IDbConnection DI 주입 (히트판 정합 패턴).
/// </summary>
[ApiController]
[Route("api/dashboard")]
[Authorize]
public sealed class UnifiedCalendarController : ControllerBase
{
    private readonly IDbConnection _db;
    private readonly ILogger<UnifiedCalendarController> _logger;
    private readonly IPermissionService _permission;

    // ⬛ 이전 생성자: public UnifiedCalendarController(IDbConnection db, ILogger<UnifiedCalendarController> logger)
    public UnifiedCalendarController(IDbConnection db, ILogger<UnifiedCalendarController> logger, IPermissionService permission)
    {
        _db = db;
        _logger = logger;
        _permission = permission;
    }

    /// <summary>
    /// 20261225 DC-753 · DF-E-241-⑶ — 돈이 보이는 두 축을 누가 보나. 수금 = 「수금」 보기 · 입금(은행 출금) = 「회계」 보기.
    /// 403 으로 막지 않는다(연차 · 일정까지 사라진다). 대표는 <see cref="IPermissionService.HasPermissionAsync"/> 가 늘 참을 준다.
    /// 판정이 던지면 두 축을 닫고 기록만 남긴다(#15) — 응답은 200.
    /// </summary>
    private async Task<(bool Collection, bool Payment)> GetVisibleMoneyAxesAsync(string tenantId, CancellationToken ct)
    {
        var userId = HttpContext.Items["UserId"]?.ToString();
        if (string.IsNullOrEmpty(userId)) return (false, false);
        try
        {
            var collection = await _permission.HasPermissionAsync(userId, tenantId, "COLLECTION", "view", ct).ConfigureAwait(false);
            var payment = await _permission.HasPermissionAsync(userId, tenantId, "ACCOUNTING", "view", ct).ConfigureAwait(false);
            return (collection, payment);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "[UnifiedCalendar] 수금 · 입금 축 권한 판정 실패 — 두 축을 닫는다 tenant={TenantId}", tenantId);
            return (false, false);
        }
    }

    /// <summary>월간 4축 통합 데이터(셀별 카운트).</summary>
    [HttpGet("unified-calendar")]
    public async Task<IActionResult> GetMonthly([FromQuery] int year, [FromQuery] int month, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }
        if (month < 1 || month > 12) return BadRequest(new { message = "month must be 1~12" });

        var monthStart = new DateTime(year, month, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);

        // 20261225 DC-753 · DF-E-241-⑶ — 못 보는 축은 읽지 않는다(WHERE 조건). 조회문 순서 · 개수는 그대로.
        var (canCollection, canPayment) = await GetVisibleMoneyAxesAsync(tenantId, ct).ConfigureAwait(false);
        // 20261229 DC-773 결함 2 — 권한 확인
        var leaveScope = await StaffScope.ResolveAsync(HttpContext, _permission, "HR", _logger, ct).ConfigureAwait(false);

        // §#16: MySqlConnection + Task.WhenAll 금지 → QueryMultipleAsync 단일 커넥션 직렬 실행.
        const string sql = @"
            -- 1) 수금 (collections) — §#13 DESCRIBE 정합: is_active 컬럼 없음 (5/26 봉합)
            SELECT collection_date AS Day, COUNT(*) AS Cnt, SUM(amount) AS Amt
            FROM collections
            WHERE tenant_id=@TenantId
              AND @CanCollection = 1
              AND collection_date BETWEEN @MonthStart AND @MonthEnd
            GROUP BY collection_date;

            -- 2) 입금/지급 (bank_transactions tx_type='2' 출금 = 거래처 입금)
            SELECT tx_date AS Day, COUNT(*) AS Cnt, SUM(amount) AS Amt
            FROM bank_transactions
            WHERE tenant_id=@TenantId AND tx_type='2'
              AND @CanPayment = 1
              AND tx_date BETWEEN @MonthStart AND @MonthEnd
            GROUP BY tx_date;

            -- 3) 연차 (leave_requests, approved/pending) — 시작일 기준 집계
            SELECT start_date AS Day, COUNT(*) AS Cnt, 0 AS Amt
            FROM leave_requests
            WHERE tenant_id=@TenantId
              AND status IN ('approved','pending')
              AND (@AllLeave = 1 OR employee_id = @Me)
              AND start_date <= @MonthEnd AND end_date >= @MonthStart
            GROUP BY start_date;
        ";

        var dayMap = new Dictionary<int, DayBuckets>();
        for (int d = 1; d <= DateTime.DaysInMonth(year, month); d++)
            dayMap[d] = new DayBuckets();

        try
        {
            // §5/26 봉합: IDbConnection DI 주입 사용
            if (_db.State != ConnectionState.Open) ((System.Data.Common.DbConnection)_db).Open();

            using var multi = await _db.QueryMultipleAsync(new CommandDefinition(
                sql,
                new
                {
                    TenantId = tenantId,
                    MonthStart = monthStart.Date,
                    MonthEnd = monthEnd.Date,
                    CanCollection = canCollection ? 1 : 0,
                    CanPayment = canPayment ? 1 : 0,
                    AllLeave = leaveScope.SeesAll ? 1 : 0,
                    Me = leaveScope.EmployeeId
                },
                cancellationToken: ct)).ConfigureAwait(false);

            foreach (var row in await multi.ReadAsync<DayAgg>().ConfigureAwait(false))
            {
                if (dayMap.TryGetValue(row.Day.Day, out var b)) { b.Collection = row.Cnt; b.CollectionAmount = row.Amt; }
            }
            foreach (var row in await multi.ReadAsync<DayAgg>().ConfigureAwait(false))
            {
                if (dayMap.TryGetValue(row.Day.Day, out var b)) { b.Payment = row.Cnt; b.PaymentAmount = row.Amt; }
            }
            foreach (var row in await multi.ReadAsync<DayAgg>().ConfigureAwait(false))
            {
                if (dayMap.TryGetValue(row.Day.Day, out var b)) { b.Leave = row.Cnt; }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[UnifiedCalendar.GetMonthly] 통합 캘린더 조회 실패 tenant={TenantId} {Y}-{M}", tenantId, year, month);
            // 일부 테이블 부재 시(예: schedules ALTER 전) 빈 결과로 graceful degrade.
        }

        // 4) 이슈(schedules) — 별도 try (테이블 미존재 가능)
        try
        {
            // §5/26 봉합: IDbConnection DI 주입 사용
            if (_db.State != ConnectionState.Open) ((System.Data.Common.DbConnection)_db).Open();
            const string issueSql = @"
                SELECT DATE(start_at) AS Day, COUNT(*) AS Cnt, 0 AS Amt
                FROM schedules
                WHERE tenant_id=@TenantId
                  AND start_at >= @MonthStart AND start_at < @MonthEndExclusive
                GROUP BY DATE(start_at)";
            var rows = await _db.QueryAsync<DayAgg>(new CommandDefinition(
                issueSql,
                new { TenantId = tenantId, MonthStart = monthStart, MonthEndExclusive = monthStart.AddMonths(1) },
                cancellationToken: ct)).ConfigureAwait(false);
            foreach (var row in rows)
            {
                if (dayMap.TryGetValue(row.Day.Day, out var b)) { b.Issue = row.Cnt; }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[UnifiedCalendar.GetMonthly] schedules 테이블 조회 실패(미생성 가능) tenant={TenantId}", tenantId);
        }

        var days = dayMap
            .OrderBy(kv => kv.Key)
            .Select(kv => new
            {
                day = kv.Key,
                collection = kv.Value.Collection,
                payment = kv.Value.Payment,
                leave = kv.Value.Leave,
                issue = kv.Value.Issue,
                collectionAmount = kv.Value.CollectionAmount,
                paymentAmount = kv.Value.PaymentAmount
            })
            .ToList();

        return Ok(new
        {
            year,
            month,
            dayCount = DateTime.DaysInMonth(year, month),
            // 20261225 DC-753 — 화면이 「0건」과 「권한 없음」을 가르는 칸. 있던 칸은 그대로(값만 0).
            collectionVisible = canCollection,
            paymentVisible = canPayment,
            days,
            totals = new
            {
                collection = days.Sum(x => x.collection),
                payment = days.Sum(x => x.payment),
                leave = days.Sum(x => x.leave),
                issue = days.Sum(x => x.issue)
            }
        });
    }

    /// <summary>특정 날짜 4축 상세 — 카드 모달용.</summary>
    [HttpGet("day-detail")]
    public async Task<IActionResult> GetDayDetail([FromQuery] DateTime date, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var dayStart = date.Date;
        var dayEnd = dayStart.AddDays(1);

        var collections = new List<object>();
        var payments = new List<object>();
        var leaves = new List<object>();
        var issues = new List<object>();

        // 20261225 DC-753 · DF-E-241-⑶ — 못 보는 축은 읽지 않는다. 연차 사유(lr.reason AS Reason)는 그리는 화면이 없어
        //   누구에게도 보내지 않는다(DC-174 「인사 조회 = 본인 + 권한 받은 사람」).
        // ⬛ 이전 연차 조회 끝 칸: lr.start_date AS StartDate, lr.end_date AS EndDate, lr.status AS Status, lr.reason AS Reason
        var (canCollection, canPayment) = await GetVisibleMoneyAxesAsync(tenantId, ct).ConfigureAwait(false);
        // 20261229 DC-773 결함 2 — 권한 확인
        var leaveScope = await StaffScope.ResolveAsync(HttpContext, _permission, "HR", _logger, ct).ConfigureAwait(false);

        const string sql = @"
            SELECT c.collection_id AS Id, c.partner_id AS PartnerId, p.partner_name AS PartnerName,
                   c.amount AS Amount, c.collection_method AS Method, c.memo AS Memo,
                   c.ref_doc_type AS RefDocType, c.ref_doc_id AS RefDocId
            FROM collections c
            LEFT JOIN partners p ON p.partner_id = c.partner_id AND p.tenant_id = c.tenant_id
            WHERE c.tenant_id=@TenantId AND @CanCollection = 1 AND c.collection_date=@Day;

            SELECT bt.bank_tx_id AS Id, bt.partner_id AS PartnerId,
                   COALESCE(p.partner_name, bt.partner_name_legacy) AS PartnerName,
                   bt.amount AS Amount, bt.account_no AS AccountNo, bt.bank_name AS BankName,
                   bt.description AS Description
            FROM bank_transactions bt
            LEFT JOIN partners p ON p.partner_id = bt.partner_id AND p.tenant_id = bt.tenant_id
            WHERE bt.tenant_id=@TenantId AND @CanPayment = 1 AND bt.tx_type='2' AND bt.tx_date=@Day;

            SELECT lr.request_id AS Id, lr.employee_id AS EmployeeId, e.emp_name AS EmpName,
                   lr.leave_type AS LeaveType, lr.leave_days AS LeaveDays,
                   lr.start_date AS StartDate, lr.end_date AS EndDate, lr.status AS Status
            FROM leave_requests lr
            LEFT JOIN employees e ON e.employee_id = lr.employee_id AND e.tenant_id = lr.tenant_id
            WHERE lr.tenant_id=@TenantId
              AND lr.status IN ('approved','pending')
              AND (@AllLeave = 1 OR lr.employee_id = @Me)
              AND lr.start_date <= @Day AND lr.end_date >= @Day;
        ";

        try
        {
            // §5/26 봉합: IDbConnection DI 주입 사용
            if (_db.State != ConnectionState.Open) ((System.Data.Common.DbConnection)_db).Open();
            using var multi = await _db.QueryMultipleAsync(new CommandDefinition(
                sql,
                new
                {
                    TenantId = tenantId,
                    Day = dayStart,
                    CanCollection = canCollection ? 1 : 0,
                    CanPayment = canPayment ? 1 : 0,
                    AllLeave = leaveScope.SeesAll ? 1 : 0,
                    Me = leaveScope.EmployeeId
                },
                cancellationToken: ct)).ConfigureAwait(false);

            collections.AddRange((await multi.ReadAsync().ConfigureAwait(false)).Cast<object>());
            payments.AddRange((await multi.ReadAsync().ConfigureAwait(false)).Cast<object>());
            leaves.AddRange((await multi.ReadAsync().ConfigureAwait(false)).Cast<object>());
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[UnifiedCalendar.GetDayDetail] 4축 조회 실패 tenant={TenantId} date={Date}", tenantId, date);
        }

        // schedules는 미생성 가능 → 별도 try
        try
        {
            // §5/26 봉합: IDbConnection DI 주입 사용
            if (_db.State != ConnectionState.Open) ((System.Data.Common.DbConnection)_db).Open();
            const string issueSql = @"
                SELECT schedule_id AS Id, title AS Title, schedule_type AS Type,
                       start_at AS StartAt, end_at AS EndAt,
                       partner_id AS PartnerId, partner_name AS PartnerName,
                       participant_id AS ParticipantId, participant_name AS ParticipantName,
                       memo AS Memo, is_completed AS IsCompleted
                FROM schedules
                WHERE tenant_id=@TenantId
                  AND start_at >= @DayStart AND start_at < @DayEnd";
            var rows = await _db.QueryAsync(new CommandDefinition(
                issueSql,
                new { TenantId = tenantId, DayStart = dayStart, DayEnd = dayEnd },
                cancellationToken: ct)).ConfigureAwait(false);
            issues.AddRange(rows.Cast<object>());
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[UnifiedCalendar.GetDayDetail] schedules 조회 실패(미생성 가능) tenant={TenantId}", tenantId);
        }

        return Ok(new
        {
            date = dayStart,
            collectionVisible = canCollection,
            paymentVisible = canPayment,
            collections,
            payments,
            leaves,
            issues
        });
    }

    // ====================================================================
    // schedules CRUD (사장님 결재 2026-05-26 가도 — 통합 캘린더 보강)
    // §#2 tenant_id JWT 클레임 전용 / §#13 DESCRIBE 정합 / §#15 빈 catch 금지 / §#22 본사 0
    // ====================================================================

    /// <summary>일정 생성.</summary>
    [HttpPost("schedules")]
    public async Task<IActionResult> CreateSchedule([FromBody] ScheduleUpsertDto dto, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        if (dto is null || string.IsNullOrWhiteSpace(dto.Title)) return BadRequest(new { message = "title is required" });
        if (dto.StartAt == default) return BadRequest(new { message = "startAt is required" });

        var userId = HttpContext.Items["UserId"]?.ToString();
        var id = Guid.NewGuid().ToString();

        const string sql = @"
            INSERT INTO schedules
              (schedule_id, tenant_id, title, schedule_type, start_at, end_at,
               partner_id, partner_name, participant_id, participant_name,
               memo, is_completed, created_at, created_by, updated_at, updated_by)
            VALUES
              (@Id, @TenantId, @Title, @Type, @StartAt, @EndAt,
               @PartnerId, @PartnerName, @ParticipantId, @ParticipantName,
               @Memo, 0, NOW(6), @UserId, NOW(6), @UserId);";

        try
        {
            // §5/26 봉합: IDbConnection DI 주입 사용
            if (_db.State != ConnectionState.Open) ((System.Data.Common.DbConnection)_db).Open();
            await _db.ExecuteAsync(new CommandDefinition(sql, new
            {
                Id = id,
                TenantId = tenantId,
                Title = dto.Title!.Trim(),
                Type = string.IsNullOrWhiteSpace(dto.ScheduleType) ? "issue" : dto.ScheduleType,
                StartAt = dto.StartAt,
                EndAt = dto.EndAt,
                PartnerId = string.IsNullOrWhiteSpace(dto.PartnerId) ? null : dto.PartnerId,
                PartnerName = string.IsNullOrWhiteSpace(dto.PartnerName) ? null : dto.PartnerName,
                ParticipantId = string.IsNullOrWhiteSpace(dto.ParticipantId) ? null : dto.ParticipantId,
                ParticipantName = string.IsNullOrWhiteSpace(dto.ParticipantName) ? null : dto.ParticipantName,
                Memo = string.IsNullOrWhiteSpace(dto.Memo) ? null : dto.Memo,
                UserId = userId
            }, cancellationToken: ct)).ConfigureAwait(false);

            return Ok(new { scheduleId = id });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[UnifiedCalendar.CreateSchedule] 생성 실패 tenant={TenantId}", tenantId);
            return StatusCode(500, new { message = "일정 생성에 실패했습니다." });
        }
    }

    /// <summary>일정 수정.</summary>
    [HttpPut("schedules/{id}")]
    public async Task<IActionResult> UpdateSchedule(string id, [FromBody] ScheduleUpsertDto dto, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        if (string.IsNullOrWhiteSpace(id)) return BadRequest(new { message = "id is required" });
        if (dto is null || string.IsNullOrWhiteSpace(dto.Title)) return BadRequest(new { message = "title is required" });

        var userId = HttpContext.Items["UserId"]?.ToString();

        const string sql = @"
            UPDATE schedules
            SET title=@Title, schedule_type=@Type, start_at=@StartAt, end_at=@EndAt,
                partner_id=@PartnerId, partner_name=@PartnerName,
                participant_id=@ParticipantId, participant_name=@ParticipantName,
                memo=@Memo, updated_at=NOW(6), updated_by=@UserId
            WHERE schedule_id=@Id AND tenant_id=@TenantId;";

        try
        {
            // §5/26 봉합: IDbConnection DI 주입 사용
            if (_db.State != ConnectionState.Open) ((System.Data.Common.DbConnection)_db).Open();
            var affected = await _db.ExecuteAsync(new CommandDefinition(sql, new
            {
                Id = id,
                TenantId = tenantId,
                Title = dto.Title!.Trim(),
                Type = string.IsNullOrWhiteSpace(dto.ScheduleType) ? "issue" : dto.ScheduleType,
                StartAt = dto.StartAt,
                EndAt = dto.EndAt,
                PartnerId = string.IsNullOrWhiteSpace(dto.PartnerId) ? null : dto.PartnerId,
                PartnerName = string.IsNullOrWhiteSpace(dto.PartnerName) ? null : dto.PartnerName,
                ParticipantId = string.IsNullOrWhiteSpace(dto.ParticipantId) ? null : dto.ParticipantId,
                ParticipantName = string.IsNullOrWhiteSpace(dto.ParticipantName) ? null : dto.ParticipantName,
                Memo = string.IsNullOrWhiteSpace(dto.Memo) ? null : dto.Memo,
                UserId = userId
            }, cancellationToken: ct)).ConfigureAwait(false);

            if (affected == 0) return NotFound(new { message = "일정을 찾을 수 없습니다." });
            return Ok(new { scheduleId = id });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[UnifiedCalendar.UpdateSchedule] 수정 실패 tenant={TenantId} id={Id}", tenantId, id);
            return StatusCode(500, new { message = "일정 수정에 실패했습니다." });
        }
    }

    /// <summary>일정 삭제.</summary>
    [HttpDelete("schedules/{id}")]
    public async Task<IActionResult> DeleteSchedule(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        if (string.IsNullOrWhiteSpace(id)) return BadRequest(new { message = "id is required" });

        const string sql = @"DELETE FROM schedules WHERE schedule_id=@Id AND tenant_id=@TenantId;";

        try
        {
            // §5/26 봉합: IDbConnection DI 주입 사용
            if (_db.State != ConnectionState.Open) ((System.Data.Common.DbConnection)_db).Open();
            var affected = await _db.ExecuteAsync(new CommandDefinition(sql,
                new { Id = id, TenantId = tenantId }, cancellationToken: ct)).ConfigureAwait(false);

            if (affected == 0) return NotFound(new { message = "일정을 찾을 수 없습니다." });
            return Ok(new { scheduleId = id });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[UnifiedCalendar.DeleteSchedule] 삭제 실패 tenant={TenantId} id={Id}", tenantId, id);
            return StatusCode(500, new { message = "일정 삭제에 실패했습니다." });
        }
    }

    /// <summary>완료 토글.</summary>
    [HttpPatch("schedules/{id}/complete")]
    public async Task<IActionResult> ToggleComplete(string id, [FromBody] ToggleCompleteDto? body, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        if (string.IsNullOrWhiteSpace(id)) return BadRequest(new { message = "id is required" });

        var userId = HttpContext.Items["UserId"]?.ToString();

        // body 미지정 시 토글, 지정 시 강제 설정.
        string sql = body is null
            ? @"UPDATE schedules SET is_completed = 1 - is_completed, updated_at=NOW(6), updated_by=@UserId
                WHERE schedule_id=@Id AND tenant_id=@TenantId;"
            : @"UPDATE schedules SET is_completed=@Value, updated_at=NOW(6), updated_by=@UserId
                WHERE schedule_id=@Id AND tenant_id=@TenantId;";

        try
        {
            // §5/26 봉합: IDbConnection DI 주입 사용
            if (_db.State != ConnectionState.Open) ((System.Data.Common.DbConnection)_db).Open();
            var affected = await _db.ExecuteAsync(new CommandDefinition(sql,
                new { Id = id, TenantId = tenantId, UserId = userId, Value = (body?.IsCompleted ?? false) ? 1 : 0 },
                cancellationToken: ct)).ConfigureAwait(false);

            if (affected == 0) return NotFound(new { message = "일정을 찾을 수 없습니다." });
            return Ok(new { scheduleId = id });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[UnifiedCalendar.ToggleComplete] 토글 실패 tenant={TenantId} id={Id}", tenantId, id);
            return StatusCode(500, new { message = "완료 토글에 실패했습니다." });
        }
    }

    public sealed class ScheduleUpsertDto
    {
        public string? Title { get; set; }
        public string? ScheduleType { get; set; }
        public DateTime StartAt { get; set; }
        public DateTime? EndAt { get; set; }
        public string? PartnerId { get; set; }
        public string? PartnerName { get; set; }
        public string? ParticipantId { get; set; }
        public string? ParticipantName { get; set; }
        public string? Memo { get; set; }
    }

    public sealed class ToggleCompleteDto
    {
        public bool IsCompleted { get; set; }
    }

    private sealed class DayBuckets
    {
        public int Collection { get; set; }
        public int Payment { get; set; }
        public int Leave { get; set; }
        public int Issue { get; set; }
        public decimal CollectionAmount { get; set; }
        public decimal PaymentAmount { get; set; }
    }

    private sealed class DayAgg
    {
        public DateTime Day { get; set; }
        public int Cnt { get; set; }
        public decimal Amt { get; set; }
    }
}
