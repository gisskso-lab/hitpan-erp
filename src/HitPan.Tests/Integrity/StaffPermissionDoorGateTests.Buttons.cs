using HitPan.Application.DTOs.Employee;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>🔴 20261229 결함 13 · 15 — 화면 단추와 서버 문이 같은 권한을 본다(DB 불필요). 틀은 G-2 와 같다.</summary>
public sealed partial class StaffPermissionDoorGateTests
{
    [Fact(DisplayName = "결함 13 🔴 대신 넣을 직원 명단 — 대표와 「대리입력」 등록 직원만 열림")]
    public async Task 대리입력_명단_문()
    {
        using var host = await StartHostAsync();
        using var client = host.GetTestClient();
        const string url = "/api/hr/attendance/proxy/candidates";
        Assert.Equal(DoorPassedStatus, await CallAsync(client, "GET", url, "owner", "TenantAdmin"));
        Assert.Equal(DoorPassedStatus, await CallAsync(client, "GET", url, OnlyPrefix + "HR_PROXY:create", "User"));
        Assert.Equal(403, await CallAsync(client, "GET", url, OnlyPrefix + "HR_PROXY:update", "User"));
        Assert.Equal(403, await CallAsync(client, "GET", url, OnlyPrefix + "HR:view", "User"));
        Assert.Equal(403, await CallAsync(client, "GET", url, "none", "User"));
    }

    [Fact(DisplayName = "결함 13 🔴 대신 넣을 직원 명단의 칸 — 사번 · 이름 · 부서 · 계정 유무뿐")]
    public void 대리입력_명단_칸() =>
        Assert.Equal(new[] { "DeptName", "EmpName", "EmpNo", "EmployeeId", "HasUserAccount" },
            typeof(AttendanceProxyCandidateDto).GetProperties().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal));

    [Fact(DisplayName = "결함 13 🔴 근태 화면 — 대표 전용 한 사람 권한 읽기를 부르지 않고 동작 표로 대리입력 칸을 정함")]
    public void 대리입력_칸은_동작표로()
    {
        var page = File.ReadAllText(Path.Combine(RepoRoot(), "src", "HitPan.Web", "Pages", "HR", "HrAttendancePage.razor"));
        Assert.Contains("GetMenuActionsAsync(AuthStateProvider, \"HR_PROXY\")", page, StringComparison.Ordinal);
        Assert.Contains("HrSvc.GetProxyCandidatesAsync()", page, StringComparison.Ordinal);
        Assert.DoesNotContain("PermSvc.", page, StringComparison.Ordinal);
        Assert.DoesNotContain("EmpSvc.", page, StringComparison.Ordinal);
        Assert.Contains("목록까지 보려면 인사 조회도 필요합니다", page, StringComparison.Ordinal);
    }
}
