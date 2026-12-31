using Dapper;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>대리 출근 · 퇴근을 누른 계정이 남는지, 사원과 이어지지 않은 대표도 되는지(20261231). 로그인부터 끝까지 지난다.</summary>
public sealed partial class ApprovalRetiredAccessGateDbTests
{
    [Fact(DisplayName = "대리 출퇴근 🔴 사원과 안 이어진 대표도 넣을 수 있고, 누가 넣었는지 출근 · 퇴근마다 한 줄 남는다. 대표가 아닌 안 이어진 계정은 앞과 같이 안 된다")]
    public async Task ProxyAttendance_OwnerAccount()
    {
        if (!Ready("ProxyOwner")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db, _tenantA, pcLimit: 5, mobileLimit: 5);
        var owner = await NewPersonAsync(db, "po_owner", parent: true, withEmployee: false);
        var linked = await NewPersonAsync(db, "po_linked", parent: false, withEmployee: true);
        var admin = await NewPersonAsync(db, "po_admin", parent: false, withEmployee: false) with { AccountType = "tenant_admin" };
        var staff = await NewPersonAsync(db, "po_staff", parent: false, withEmployee: false);
        foreach (var who in new[] { linked, staff })
            await db.ExecuteAsync("INSERT INTO user_permissions (perm_id, tenant_id, user_id, menu_code, can_view, can_create, can_update) VALUES (UUID(), @T, @U, 'HR_PROXY', 1, 1, 1)",
                new { T = _tenantA, U = who.UserId });

        foreach (var (who, note) in new[] { (owner, "대리입력(po_owner)"), (linked, $"대리입력({linked.EmployeeId})") })
        {
            var target = (await NewPersonAsync(db, who.Name + "_target", parent: false, withEmployee: true)).EmployeeId!;
            foreach (var (step, done) in new[] { ("check-in", 1), ("check-out", 2) })
            {
                var r = await PressAsync(who, step, target);
                Assert.True(r.Status == 200, $"{who.Name} {step} → {r.Status} {r.Body}");
                Assert.Equal(Enumerable.Repeat(who.UserId, done), await PressedByAsync(target));
            }
            Assert.Equal((note, true), await db.QuerySingleAsync<(string, bool)>("SELECT memo, check_out IS NOT NULL FROM attendance WHERE employee_id = @E", new { E = target }));
        }

        // 안 이어진 비대표 — 앞과 같이 안 된다. 출근도 퇴근도 아무것도 안 바뀐다.
        var kept = (await NewPersonAsync(db, "po_kept", parent: false, withEmployee: true)).EmployeeId!;
        foreach (var who in new[] { admin, staff }) Assert.Equal(403, (await PressAsync(who, "check-in", kept)).Status);
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM attendance WHERE employee_id = @E", new { E = kept }));
        Assert.Equal(200, (await PressAsync(owner, "check-in", kept)).Status);
        foreach (var who in new[] { admin, staff }) Assert.Equal(403, (await PressAsync(who, "check-out", kept)).Status);
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM attendance WHERE employee_id = @E AND check_out IS NULL", new { E = kept }));
        Assert.Equal(new[] { owner.UserId }, await PressedByAsync(kept));

        // 이미 출근한 사람을 또 누르면 출근도 기록도 늘지 않는다.
        Assert.NotEqual(200, await StatusOrErrorAsync(owner, "check-in", kept));
        Assert.Equal(new[] { owner.UserId }, await PressedByAsync(kept));

        // 퇴근을 「고친 기록」 목록에는 안 섞인다.
        var attendanceId = await db.ExecuteScalarAsync<string>("SELECT attendance_id FROM attendance WHERE employee_id = @E", new { E = kept });
        Assert.Equal(0, (await GetJsonAsync(db, owner, $"/api/hr/attendance/{attendanceId}/history")).GetArrayLength());

        async Task<(int Status, string Body)> PressAsync(GatePerson who, string step, string target)
        {
            var r = await PipeAsync(db, "/api/hr/attendance/proxy/" + step, who.UserId, who.AccountType, who.Sid, null, oldDeviceJudge: false, who.EmployeeId,
                method: "POST", jsonBody: $"{{\"employeeId\":\"{target}\"}}");
            return (r.Status, r.Body);
        }

        async Task<int> StatusOrErrorAsync(GatePerson who, string step, string target)
        {
            try { return (await PressAsync(who, step, target)).Status; }
            catch (InvalidOperationException) { return 400; }   // 제품에서는 바깥 처리기가 글을 담아 돌려준다. 이 시험 틀에는 그것이 없다.
        }

        async Task<string?[]> PressedByAsync(string target) => (await db.QueryAsync<string?>("""
            SELECT a.user_id FROM audit_trail a JOIN attendance t ON t.attendance_id = a.entity_id AND t.tenant_id = a.tenant_id
             WHERE a.tenant_id = @T AND a.entity_type = 'attendance' AND t.employee_id = @E
            """, new { T = _tenantA, E = target })).ToArray();
    }
}
