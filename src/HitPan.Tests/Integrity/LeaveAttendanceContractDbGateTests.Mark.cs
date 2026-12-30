using Dapper;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Services;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결함 70 지각 · 결근 표시와 결함 72 의 알림 — 새로 만든 함수.</summary>
public sealed partial class LeaveAttendanceContractDbGateTests
{
    private static MarkAttendanceRequest Mark(Company c, string status, DateTime? day = null, string? reason = "연락 없음") =>
        new() { EmployeeId = c.Emp, WorkDate = day ?? DateTime.Today, Status = status, Reason = reason };

    [Fact(DisplayName = "결함 70 지각으로 표시하면 상태만 바뀌고(출근 시각 그대로) 누가 · 무엇을 · 왜가 이력에 남는다. 퇴근 고치기 이력과 섞여도 갈라 읽힌다")]
    public async Task 지각으로_표시하면_이력()
    {
        await using var db = await OpenAsync(nameof(지각으로_표시하면_이력));
        if (db is null) return;
        var a = await NewCompanyAsync(db, "가나상사");
        var id = await Hr(db).CheckInAsync(a.T, a.Emp, new CheckInOutRequest());
        var before = (await Hr(db).GetAttendanceAsync(a.T, null, null, null, true, null)).Single();

        Assert.Equal(EditCheckOutOutcome.Saved, (await Hr(db).MarkAttendanceAsync(a.T, a.User, Mark(a, "late", reason: " 버스 고장 "))).Outcome);
        var after = (await Hr(db).GetAttendanceAsync(a.T, null, null, null, true, null)).Single();
        Assert.Equal((id, "late", before.CheckIn), (after.AttendanceId, after.Status, after.CheckIn));

        // 같은 표시를 또 하면 이력이 안 는다. 되돌리는 것도 한 줄로 남는다.
        Assert.Equal(EditCheckOutOutcome.Invalid, (await Hr(db).MarkAttendanceAsync(a.T, a.User, Mark(a, "late"))).Outcome);
        Assert.Equal(EditCheckOutOutcome.Saved, (await Hr(db).MarkAttendanceAsync(a.T, a.User, Mark(a, "normal", reason: "확인함"))).Outcome);
        await db.ExecuteAsync("""
            INSERT INTO audit_trail (log_id, tenant_id, user_id, action_type, entity_type, entity_id, before_value, after_value, reason, created_at)
            VALUES (UUID(), @T, @User, 'update', 'attendance', @Id, '{"check_out":null,"source":"cooltime"}', '{"check_out":"2026-12-30T18:40:00","source":"edited"}', '퇴근', NOW(6) + INTERVAL 1 SECOND)
            """, new { a.T, a.User, Id = id });

        var history = (await Hr(db).GetCheckOutHistoryAsync(a.T, id))!;
        Assert.Equal(new[] { ((string?)null, (string?)null, "퇴근"), ("late", "normal", "확인함"), ("normal", "late", "버스 고장") },
            history.Select(h => (h.BeforeStatus, h.AfterStatus, h.Reason!)));
        Assert.All(history, h => Assert.Equal("대표", h.ChangedByName));
        Assert.NotNull(history[0].AfterCheckOut);
    }

    [Fact(DisplayName = "결함 70 출퇴근 기록이 없는 날을 결근으로 표시하면 출근 시각이 빈 줄 하나가 생기고, 그날 출근하면 그 줄이 채워진다")]
    public async Task 출근없는날_결근표시()
    {
        await using var db = await OpenAsync(nameof(출근없는날_결근표시));
        if (db is null) return;
        var a = await NewCompanyAsync(db, "가나상사");
        var yesterday = DateTime.Today.AddDays(-1);
        Assert.Equal(EditCheckOutOutcome.Saved, (await Hr(db).MarkAttendanceAsync(a.T, a.User, Mark(a, "absent", yesterday))).Outcome);
        Assert.Equal(EditCheckOutOutcome.Saved, (await Hr(db).MarkAttendanceAsync(a.T, a.User, Mark(a, "absent"))).Outcome);

        var rows = await Hr(db).GetAttendanceAsync(a.T, null, null, null, true, null);
        Assert.Equal(new[] { DateTime.Today, yesterday }, rows.Select(r => r.WorkDate));
        Assert.All(rows, r => Assert.Equal(("absent", (DateTime?)null, (DateTime?)null, (decimal?)null), (r.Status, r.CheckIn, r.CheckOut, r.WorkHours)));
        var first = Assert.Single((await Hr(db).GetCheckOutHistoryAsync(a.T, rows[1].AttendanceId))!);
        Assert.Equal((null, "absent"), (first.BeforeStatus, first.AfterStatus));

        Assert.Equal(rows[0].AttendanceId, await Hr(db).CheckInAsync(a.T, a.Emp, new CheckInOutRequest()));
        await Hr(db).CheckOutAsync(a.T, a.Emp);
        Assert.Equal(2, (await Hr(db).GetAttendanceAsync(a.T, null, null, null, true, null)).Count);
    }

    [Fact(DisplayName = "결함 70 표시가 먼저 들어가고 출근이 뒤따르는 겹침 — 줄 하나에 표시와 출근 시각이 다 남는다")]
    public async Task 표시가_먼저인_겹침()
    {
        await using var db = await OpenAsync(nameof(표시가_먼저인_겹침));
        if (db is null) return;
        await using var marking = (await OpenAsync(nameof(표시가_먼저인_겹침)))!;
        await using var arriving = (await OpenAsync(nameof(표시가_먼저인_겹침)))!;
        var a = await NewCompanyAsync(db, "가나상사");
        // 표시는 줄을 만든 뒤 그 달의 마감 줄을 본다. 마감 줄을 붙들어 두면 표시 거래가 줄을 만든 채 멈춘다.
        await db.ExecuteAsync("""
            INSERT INTO attendance_closing (closing_id, tenant_id, close_month, status, requested_by, requested_at)
            VALUES (UUID(), @T, @Month, 'pending', @Emp, NOW(6))
            """, new { a.T, a.Emp, Month = DateTime.Today.ToString("yyyyMM") });
        await using var hold = await db.BeginTransactionAsync();
        await db.ExecuteAsync("SELECT status FROM attendance_closing WHERE tenant_id = @T FOR UPDATE", new { a.T }, hold);

        var mark = Task.Run(() => Hr(marking).MarkAttendanceAsync(a.T, a.User, Mark(a, "absent")));
        await WaitForWaitersAsync(1);
        var arrive = Task.Run(() => Hr(arriving).CheckInAsync(a.T, a.Emp, new CheckInOutRequest()));
        await WaitForWaitersAsync(2);
        Assert.False(mark.IsCompleted || arrive.IsCompleted);
        await hold.CommitAsync();

        Assert.Equal(EditCheckOutOutcome.Saved, (await mark).Outcome);
        var id = await arrive;
        var row = Assert.Single(await Hr(db).GetAttendanceAsync(a.T, null, null, null, true, null));
        Assert.Equal((id, "absent"), (row.AttendanceId, row.Status));
        Assert.NotNull(row.CheckIn);
        Assert.Single((await Hr(db).GetCheckOutHistoryAsync(a.T, id))!);

        async Task WaitForWaitersAsync(int want)
        {
            for (var i = 0; i < 100; i++)
            {
                if (await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM information_schema.INNODB_TRX WHERE trx_state = 'LOCK WAIT'", transaction: hold) >= want) return;
                await Task.Delay(100);
            }
            Assert.Fail($"기다리는 거래가 {want}개가 되지 않았습니다.");
        }
    }

    [Fact(DisplayName = "결함 70 앞날 · 사유 없음 · 모르는 표시 · 다른 회사 직원은 거절하고 줄도 이력도 0")]
    public async Task 잘못된_표시는_거절()
    {
        await using var db = await OpenAsync(nameof(잘못된_표시는_거절));
        if (db is null) return;
        var a = await NewCompanyAsync(db, "가나상사");
        var b = await NewCompanyAsync(db, "다라상사");
        foreach (var (req, want) in new[]
                 {
                     (Mark(a, "late", DateTime.Today.AddDays(1)), EditCheckOutOutcome.Invalid),
                     (Mark(a, "late", reason: "  "), EditCheckOutOutcome.Invalid),
                     (Mark(a, "leave"), EditCheckOutOutcome.Invalid),
                     (new MarkAttendanceRequest { EmployeeId = a.Emp, Status = "late", Reason = "날짜 없음" }, EditCheckOutOutcome.Invalid),
                     (Mark(b, "absent"), EditCheckOutOutcome.NotFound),
                 })
            Assert.Equal(want, (await Hr(db).MarkAttendanceAsync(a.T, a.User, req)).Outcome);
        Assert.Equal((0, 0), await db.QuerySingleAsync<(int, int)>("""
            SELECT (SELECT COUNT(*) FROM attendance WHERE tenant_id IN (@A, @B)), (SELECT COUNT(*) FROM audit_trail WHERE tenant_id IN (@A, @B))
            """, new { A = a.T, B = b.T }));
    }

    [Fact(DisplayName = "결함 70 출퇴근을 안 찍은 날은 목록을 읽어도 결근 줄이 안 생긴다. 다른 직원은 표시된 줄만 있다")]
    public async Task 안찍은날은_결근이_안생긴다()
    {
        await using var db = await OpenAsync(nameof(안찍은날은_결근이_안생긴다));
        if (db is null) return;
        var a = await NewCompanyAsync(db, "가나상사");
        Assert.Empty(await Hr(db).GetAttendanceAsync(a.T, DateTime.Today.AddDays(-30), DateTime.Today, null, true, null));
        await Hr(db).CheckInAsync(a.T, a.Emp, new CheckInOutRequest());
        Assert.Equal("normal", Assert.Single(await Hr(db).GetAttendanceAsync(a.T, DateTime.Today.AddDays(-30), DateTime.Today, null, true, null)).Status);
    }

    [Fact(DisplayName = "결함 70 표시와 본인 출근이 같은 순간에 일어나도 하루에 줄은 하나, 둘 다 남는다")]
    public async Task 표시와_출근이_겹쳐도_한줄()
    {
        await using var db = await OpenAsync(nameof(표시와_출근이_겹쳐도_한줄));
        if (db is null) return;
        await using var other = await OpenAsync(nameof(표시와_출근이_겹쳐도_한줄));
        for (var i = 0; i < 8; i++)
        {
            var a = await NewCompanyAsync(db, "가나상사");
            var mark = Task.Run(() => Hr(db).MarkAttendanceAsync(a.T, a.User, Mark(a, "absent")));
            var checkIn = Task.Run(() => Hr(other!).CheckInAsync(a.T, a.Emp, new CheckInOutRequest()));
            await Task.WhenAll(mark, checkIn);
            Assert.Equal(EditCheckOutOutcome.Saved, (await mark).Outcome);
            var row = Assert.Single(await Hr(db).GetAttendanceAsync(a.T, null, null, null, true, null));
            Assert.Equal(("absent", true), (row.Status, row.CheckIn is not null));
        }
    }

    [Fact(DisplayName = "결함 72 남은 일수를 넘어도 신청되고 얼마나 넘었는지 알린다. 병가와 남은 일수 안쪽은 알리지 않는다")]
    public async Task 남은일수_넘어도_신청되고_알린다()
    {
        await using var db = await OpenAsync(nameof(남은일수_넘어도_신청되고_알린다));
        if (db is null) return;
        var a = await NewCompanyAsync(db, "가나상사");   // 총 12일 · 사용 0일
        Assert.NotEmpty(await Leave(db).CreateAsync(a.T, Request(a, 14m)));
        Assert.Equal("pending", (await Leave(db).GetListAsync(a.T, null, true, null)).Single().Status);

        Task<string?> Notice(string type, decimal days) => Leave(db).GetOverRemainingNoticeAsync(a.T, a.Emp, type, days);
        Assert.Equal("남은 12일보다 2일 많습니다. 신청은 됩니다.", await Notice("annual", 14m));
        Assert.Null(await Notice("annual", 12m));
        Assert.Null(await Notice("sick", 14m));
        await db.ExecuteAsync("UPDATE employees SET annual_leave_used = 12 WHERE employee_id = @Emp", new { a.Emp });
        Assert.Equal("남은 연차가 없습니다. 신청은 됩니다.", await Notice("annual", 1m));

        // 화면이 미리 보이는 글과 같다
        Assert.Equal(await Notice("annual", 1m), HitPan.Web.Helpers.LeaveRule.OverText("annual", 1m, 0m));
        Assert.Equal("남은 12일보다 2일 많습니다. 신청은 됩니다.", HitPan.Web.Helpers.LeaveRule.OverText("annual", 14m, 12m));
    }
}
