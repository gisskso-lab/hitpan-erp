using Dapper;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 G-15 (20261229 DC-773 · 결함 2 · 5) — 권한 확인. 틀은 G-7 과 같다(진짜 파이프라인 · 실물 서비스 · 격리 DB).
/// </summary>
public sealed partial class ApprovalRetiredAccessGateDbTests
{
    [Fact(DisplayName = "G-15 🔴 권한 확인 — 결함 2 · 5(세부는 비공개)")]
    public async Task G15_Leave_Scope()
    {
        if (!Ready("G-15")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db, _tenantA, pcLimit: 5, mobileLimit: 5);
        var owner = await NewPersonAsync(db, "g15_owner", parent: true, withEmployee: false);
        var mine = await NewPersonAsync(db, "g15_mine", parent: false, withEmployee: true);
        var other = await NewPersonAsync(db, "g15_other", parent: false, withEmployee: true);
        var hr = await NewPersonAsync(db, "g15_hr", parent: false, withEmployee: false, "HR");
        var noEmployee = await NewPersonAsync(db, "g15_noemp", parent: false, withEmployee: false);
        foreach (var who in new[] { mine, other })
        {
            await db.ExecuteAsync(@"
                INSERT INTO leave_requests (request_id, tenant_id, employee_id, start_date, end_date, status)
                VALUES (UUID(), @T, @E, '2026-12-29', '2026-12-29', 'approved')",
                new { T = _tenantA, E = who.EmployeeId });
        }

        async Task Check(GatePerson who, string[] names, string[] namesAskingOther, HitPan.Application.Interfaces.IPermissionService? permission = null)
        {
            var list = await GetJsonAsync(db, who, LeaveListPath, permission);
            Assert.Equal(names, list.EnumerateArray().Select(x => x.GetProperty("employeeName").GetString()!).OrderBy(x => x, StringComparer.Ordinal));
            var asked = await GetJsonAsync(db, who, LeaveListPath + "?employeeId=" + other.EmployeeId, permission);
            Assert.Equal(namesAskingOther, asked.EnumerateArray().Select(x => x.GetProperty("employeeName").GetString()!));

            var month = await GetJsonAsync(db, who, BusinessPath + "?year=2026&month=12", permission);
            Assert.Equal(names.Length, month.GetProperty("totals").GetProperty("leave").GetInt32());
            var day = AllText(await GetJsonAsync(db, who, "/api/dashboard/day-detail?date=2026-12-29", permission));
            foreach (var p in new[] { mine, other })
                Assert.True(day.Contains(p.Name) == names.Contains(p.Name), $"{who.Name} 하루 보기 {p.Name} 기대 {names.Contains(p.Name)}");
        }

        var both = new[] { mine.Name, other.Name };
        await Check(owner, both, new[] { other.Name });
        await Check(hr, both, new[] { other.Name });
        await Check(mine, new[] { mine.Name }, new[] { mine.Name });
        await Check(noEmployee, Array.Empty<string>(), Array.Empty<string>());
        await Check(mine, new[] { mine.Name }, new[] { mine.Name }, BrokenPermission());

        // ── 결함 5(결함 2와 한 자리)
        await db.ExecuteAsync("UPDATE employees SET annual_leave_total = 15, annual_leave_used = 0 WHERE employee_id = @E", new { E = mine.EmployeeId });
        await db.ExecuteAsync("UPDATE employees SET annual_leave_total = 20, annual_leave_used = 3 WHERE employee_id = @E", new { E = other.EmployeeId });
        foreach (var (who, total, used, remain) in new[] { (mine, 15m, 0m, 15m), (other, 20m, 3m, 17m) })
        {
            var me = await GetJsonAsync(db, who, "/api/employees/me");
            Assert.Equal(who.Name, me.GetProperty("empName").GetString());
            Assert.Equal((total, used, remain), (me.GetProperty("annualLeaveTotal").GetDecimal(),
                me.GetProperty("annualLeaveUsed").GetDecimal(), me.GetProperty("annualLeaveRemaining").GetDecimal()));
            Assert.Equal(6, me.EnumerateObject().Count());
        }

        foreach (var (who, path, want) in new[]
                 {
                     (noEmployee, "/api/employees/me", 404), (owner, "/api/employees/me", 404),
                     (mine, "/api/employees", 403), (mine, "/api/employees/" + mine.EmployeeId, 403),
                 })
        {
            var r = await PipeAsync(db, path, who.UserId, who.AccountType, who.Sid, null, oldDeviceJudge: false, who.EmployeeId);
            Assert.True(r.Status == want, $"{who.Name} {path} → {r.Status} (기대 {want})");
        }
    }
}
