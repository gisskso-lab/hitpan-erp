using Dapper;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 G-17 · G-18 (20261229 DC-773 · 결함 9 · 4 · 6) — 권한 확인. 틀은 G-7 과 같다(진짜 파이프라인 · 실물 서비스 · 격리 DB).
/// </summary>
public sealed partial class ApprovalRetiredAccessGateDbTests
{
    [Fact(DisplayName = "G-17 🔴 권한 확인 — 결함 9(세부는 비공개)")]
    public async Task G17_Own_Payslip()
    {
        if (!Ready("G-17")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db, _tenantA, pcLimit: 5, mobileLimit: 5);
        var owner = await NewPersonAsync(db, "g17_owner", parent: true, withEmployee: false);
        var mine = await NewPersonAsync(db, "g17_mine", parent: false, withEmployee: true);
        var other = await NewPersonAsync(db, "g17_other", parent: false, withEmployee: true);
        var payroll = await NewPersonAsync(db, "g17_pay", parent: false, withEmployee: true, "PAYROLL");

        var slips = new Dictionary<string, (int Month, string Id)>();
        foreach (var (month, status) in new[] { (12, "draft"), (11, "confirmed"), (10, "paid"), (9, "cancelled") })
        {
            foreach (var who in new[] { mine, other })
            {
                var id = Guid.NewGuid().ToString();
                await db.ExecuteAsync(@"
                    INSERT INTO payroll_slips (slip_id, tenant_id, employee_id, pay_year, pay_month, pay_date, total_payment, total_deduct, net_payment, status)
                    VALUES (@Id, @T, @E, 2026, @M, '2026-12-25', 1000, 100, 900, @S)",
                    new { Id = id, T = _tenantA, E = who.EmployeeId, M = month, S = status });
                await db.ExecuteAsync(@"
                    INSERT INTO severance_payments (severance_id, tenant_id, employee_id, join_date, resign_date, status)
                    VALUES (UUID(), @T, @E, '2020-01-01', '2026-12-31', @S)", new { T = _tenantA, E = who.EmployeeId, S = status });
                if (who == mine) slips[status] = (month, id);
            }
        }

        async Task<int> CountAsync(GatePerson who, string path) => (await GetJsonAsync(db, who, path)).GetArrayLength();
        async Task<int> StatusAsync(GatePerson who, string path) =>
            (await PipeAsync(db, path, who.UserId, who.AccountType, who.Sid, null, oldDeviceJudge: false, who.EmployeeId)).Status;

        foreach (var (status, (month, id)) in slips)
        {
            var seen = status is "confirmed" or "paid";
            var list = $"/api/payroll/slips?year=2026&month={month}";
            Assert.Equal((status, seen ? 1 : 0), (status, await CountAsync(mine, list)));
            Assert.Equal((status, seen ? 1 : 0), (status, await CountAsync(mine, list + "&employeeId=" + other.EmployeeId)));
            Assert.Equal((status, seen ? 1 : 0), (status, await CountAsync(mine, list + "&mine=true")));
            Assert.Equal((status, seen ? 200 : 404), (status, await StatusAsync(mine, "/api/payroll/slips/" + id)));
            if (!seen) Assert.Equal((status, 404), (status, await StatusAsync(mine, $"/api/payroll/slips/{id}/pdf")));
            Assert.Equal((status, 403), (status, await StatusAsync(other, "/api/payroll/slips/" + id)));
            foreach (var manager in new[] { owner, payroll })
            {
                Assert.Equal((status, 2), (status, await CountAsync(manager, list)));
                Assert.Equal((status, 200), (status, await StatusAsync(manager, "/api/payroll/slips/" + id)));
            }
        }

        Assert.Equal(2, await CountAsync(mine, "/api/payroll/severance"));
        Assert.Equal(8, await CountAsync(payroll, "/api/payroll/severance"));
        // 결함 65 — 권한 확인
        Assert.Equal((403, 403, 200), (await StatusAsync(mine, "/api/payroll/severance/employees"),
            await StatusAsync(mine, "/api/payroll/context?year=2026&month=12"), await StatusAsync(payroll, "/api/payroll/severance/employees")));

        var attachable = (await GetJsonAsync(db, mine, "/api/chat/documents?refType=payroll")).EnumerateArray()
            .Select(x => x.GetProperty("refId").GetString()!).OrderBy(x => x, StringComparer.Ordinal);
        Assert.Equal(new[] { slips["confirmed"].Id, slips["paid"].Id }.OrderBy(x => x, StringComparer.Ordinal), attachable);
    }

    [Fact(DisplayName = "G-18 🔴 권한 확인 — 결함 4 · 6(세부는 비공개)")]
    public async Task G18_Own_Attendance()
    {
        if (!Ready("G-18")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db, _tenantA, pcLimit: 5, mobileLimit: 5);
        var owner = await NewPersonAsync(db, "g18_owner", parent: true, withEmployee: false);
        var mine = await NewPersonAsync(db, "g18_mine", parent: false, withEmployee: true);
        var other = await NewPersonAsync(db, "g18_other", parent: false, withEmployee: true);
        var hr = await NewPersonAsync(db, "g18_hr", parent: false, withEmployee: false, "HR");
        var noEmployee = await NewPersonAsync(db, "g18_noemp", parent: false, withEmployee: false);

        async Task<(int Status, string Body)> PostAsync(GatePerson who, string path, string body = "{}")
        {
            var r = await PipeAsync(db, path, who.UserId, who.AccountType, who.Sid, null, oldDeviceJudge: false, who.EmployeeId, method: "POST", jsonBody: body);
            return (r.Status, r.Body);
        }

        // ── 자기 것은 권한 없이 된다. 요청에 남의 번호를 넣어도 내 이름으로 남는다.
        foreach (var who in new[] { mine, other })
        {
            var extra = $"\"employeeId\":\"{(who == mine ? other : mine).EmployeeId}\"";
            foreach (var (path, body, want) in new[]
                     {
                         ("/api/hr/check-in", "{" + extra + "}", 200),
                         ("/api/hr/check-in", "{}", 400),
                         ("/api/hr/check-out", "{}", 200),
                         ("/api/hr/check-out", "{}", 400),
                         ("/api/hr/overtime", "{" + extra + ",\"workDate\":\"2026-12-29\",\"startTime\":\"18:00:00\",\"endTime\":\"20:00:00\",\"overtimeType\":\"weekday\"}", 201),
                         ("/api/hr/expense-requests", "{" + extra + ",\"requestDate\":\"2026-12-29\",\"category\":\"교통비\",\"description\":\"시험\",\"amount\":1000}", 201),
                     })
            {
                var r = await PostAsync(who, path, body);
                Assert.True(r.Status == want, $"{who.Name} {path} → {r.Status} (기대 {want}) · 본문={r.Body}");
            }
        }

        Assert.Equal(400, (await PostAsync(noEmployee, "/api/hr/check-in")).Status);

        // ── 목록
        foreach (var path in new[] { "/api/hr/attendance", "/api/hr/overtime" })
        {
            async Task<string[]> Names(GatePerson who, string query = "", HitPan.Application.Interfaces.IPermissionService? permission = null) =>
                (await GetJsonAsync(db, who, path + query, permission)).EnumerateArray()
                .Select(x => x.GetProperty("employeeName").GetString()!).OrderBy(x => x, StringComparer.Ordinal).ToArray();

            var askOther = "?employeeId=" + other.EmployeeId;
            Assert.Equal(new[] { mine.Name, other.Name }, await Names(owner));
            Assert.Equal(new[] { mine.Name, other.Name }, await Names(hr));
            Assert.Equal(new[] { mine.Name }, await Names(mine));
            Assert.Equal(new[] { mine.Name }, await Names(mine, askOther));
            Assert.Equal(new[] { mine.Name }, await Names(mine, permission: BrokenPermission()));
            Assert.Empty(await Names(noEmployee));
            Assert.Empty(await Names(noEmployee, askOther));
        }

        Assert.Equal(1, (await GetJsonAsync(db, mine, "/api/hr/expense-requests")).GetArrayLength());
        Assert.Equal(0, (await GetJsonAsync(db, noEmployee, "/api/hr/expense-requests")).GetArrayLength());

        // ── 초과근무 승인
        var id = await db.ExecuteScalarAsync<string>("SELECT overtime_id FROM overtime WHERE tenant_id = @T AND employee_id = @E", new { T = _tenantA, E = mine.EmployeeId });
        await db.ExecuteAsync("UPDATE user_permissions SET can_create = 1, can_update = 1 WHERE tenant_id = @T AND user_id = @U", new { T = _tenantA, U = hr.UserId });
        const string approve = "{\"action\":\"approved\"}";
        foreach (var who in new[] { mine, hr }) Assert.Equal(403, (await PostAsync(who, $"/api/hr/overtime/{id}/approve", approve)).Status);
        Assert.Equal("pending", await db.ExecuteScalarAsync<string>("SELECT status FROM overtime WHERE overtime_id = @Id", new { Id = id }));
        Assert.Equal(200, (await PostAsync(owner, $"/api/hr/overtime/{id}/approve", approve)).Status);
        Assert.Equal("approved", await db.ExecuteScalarAsync<string>("SELECT status FROM overtime WHERE overtime_id = @Id", new { Id = id }));
    }
}
