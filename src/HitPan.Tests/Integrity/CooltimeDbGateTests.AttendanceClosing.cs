using Dapper;
using HitPan.API.Services.Cooltime;
using HitPan.Application.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>자동 로그아웃이 마감한 달의 근태에 퇴근을 적을 때 — 고친 흔적이 이력에 남는다.</summary>
public sealed partial class CooltimeDbGateTests
{
    [Theory(DisplayName = "자동 퇴근 — 마감한 달의 줄이면 「마감 뒤 고침」 이력 한 줄, 마감 전이면 앞과 같이 이력 0")]
    [InlineData("closed", 1)]
    [InlineData("pending", 0)]
    [InlineData(null, 0)]
    public async Task 자동퇴근은_마감뒤_이력을_남긴다(string? closing, int expected)
    {
        if (!Ready("자동 퇴근 마감")) return;
        await using var db = await OpenAsync();
        var d = await DayDAsync(db);
        var u = await InsertUserAsync(db, _tenantA);
        var emp = await InsertEmployeeAsync(db, _tenantA, u);
        await SettingsAsync(db, _tenantA, true, new TimeSpan(22, 0, 0), new TimeSpan(18, 0, 0));
        var att = await InsertAttendanceAsync(db, _tenantA, emp, d.AddHours(9));
        var sid = await InsertSessionAsync(db, _tenantA, u, "pc", loginUtc: Utc(d.AddHours(8.9)), askedUtc: Utc(d.AddHours(22)));
        if (closing is not null)
            await db.ExecuteAsync("""
                INSERT INTO attendance_closing (closing_id, tenant_id, close_month, status, requested_by, requested_at)
                VALUES (UUID(), @T, @M, @S, @E, NOW(6))
                """, new { T = _tenantA, M = d.ToString("yyyyMM"), S = closing, E = emp });
        try
        {
            var res = await Engine(db, new CountingPusher()).CooltimeLogoutAsync(_tenantA, sid, d.AddHours(22.1), CooltimeEndCause.NoAnswer);
            Assert.Equal(CooltimeAttendanceOutcome.WroteRegularLeave, res.Attendance);
            Assert.Equal(d.AddHours(18), (await AttAsync(db, att)).CheckOut);

            var history = await new HrService(db).GetCheckOutHistoryAsync(_tenantA, att);
            Assert.Equal(expected, history!.Count);
            if (expected == 0) return;
            Assert.Equal("마감 뒤 고침 — 자동 로그아웃으로 적은 퇴근", history[0].Reason);
            Assert.Null(history[0].ChangedByName);   // 사람이 고친 것이 아니다
            var (before, after) = await db.QuerySingleAsync<(string, string)>(
                "SELECT before_value, after_value FROM audit_trail WHERE tenant_id = @T AND entity_id = @Id", new { T = _tenantA, Id = att });
            Assert.Equal("{\"check_out\":null,\"source\":null}", before);
            Assert.Equal($"{{\"check_out\":\"{d:yyyy-MM-dd}T18:00:00\",\"source\":\"cooltime\"}}", after);
        }
        finally
        {
            await db.ExecuteAsync("DELETE FROM attendance_closing WHERE tenant_id = @T", new { T = _tenantA });
        }
    }
}
