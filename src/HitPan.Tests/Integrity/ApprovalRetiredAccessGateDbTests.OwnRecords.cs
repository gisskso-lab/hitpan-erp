using Dapper;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 G-17 (20261229 DC-773 · 결함 9) — 권한 확인. 틀은 G-7 과 같다(진짜 파이프라인 · 실물 서비스 · 격리 DB).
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

        var attachable = (await GetJsonAsync(db, mine, "/api/chat/documents?refType=payroll")).EnumerateArray()
            .Select(x => x.GetProperty("refId").GetString()!).OrderBy(x => x, StringComparer.Ordinal);
        Assert.Equal(new[] { slips["confirmed"].Id, slips["paid"].Id }.OrderBy(x => x, StringComparer.Ordinal), attachable);
    }
}
