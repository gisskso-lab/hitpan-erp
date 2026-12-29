using Dapper;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 G-16 (20261229 · 결함 13) — 근태 대리입력에서 고를 직원 명단. 틀은 G-7 과 같다(진짜 파이프라인 · 실물 서비스 · 격리 DB).
/// </summary>
public sealed partial class ApprovalRetiredAccessGateDbTests
{
    private const string ProxyCandidatesPath = "/api/hr/attendance/proxy/candidates";

    [Fact(DisplayName = "G-16 🔴 결함 13 — 대리입력 「등록」 직원과 대표만 명단을 받음 · 재직자만 · 다섯 칸만(연락처 · 급여 없음)")]
    public async Task G16_Proxy_Candidates()
    {
        if (!Ready("G-16")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db, _tenantA, pcLimit: 5, mobileLimit: 5);
        var owner = await NewPersonAsync(db, "g16_owner", parent: true, withEmployee: false);
        var proxy = await NewPersonAsync(db, "g16_proxy", parent: false, withEmployee: true);
        var hr = await NewPersonAsync(db, "g16_hr", parent: false, withEmployee: false, "HR");
        await db.ExecuteAsync(
            "INSERT INTO user_permissions (perm_id, tenant_id, user_id, menu_code, can_view, can_create) VALUES (UUID(), @T, @U, 'HR_PROXY', 0, 1)",
            new { T = _tenantA, U = proxy.UserId });
        foreach (var (no, resigned, resignDate) in new[]
                 {
                     ("g16_noaccount", 0, (DateTime?)null), ("g16_left", 1, (DateTime?)null), ("g16_leftdate", 0, new DateTime(2020, 1, 1))
                 })
        {
            await db.ExecuteAsync(@"
                INSERT INTO employees (employee_id, tenant_id, emp_no, emp_name, emp_type, join_date, is_active, is_resigned, resign_date, role, created_at, updated_at)
                VALUES (UUID(), @T, @No, @No, 'regular', NOW(6), 1, @R, @D, 'User', NOW(6), NOW(6))",
                new { T = _tenantA, No = no, R = resigned, D = resignDate });
        }

        foreach (var who in new[] { owner, proxy })
        {
            var list = (await GetJsonAsync(db, who, ProxyCandidatesPath)).EnumerateArray().ToList();
            Assert.Equal(new[] { ("g16_noaccount", false), ("g16_proxy", true) },
                list.Select(x => (x.GetProperty("empNo").GetString()!, x.GetProperty("hasUserAccount").GetBoolean())));
            Assert.All(list, x => Assert.Equal(
                new[] { "deptName", "empName", "empNo", "employeeId", "hasUserAccount" },
                x.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal)));
        }

        var refused = await PipeAsync(db, ProxyCandidatesPath, hr.UserId, hr.AccountType, hr.Sid, null, oldDeviceJudge: false, hr.EmployeeId);
        Assert.Equal(403, refused.Status);
    }
}
