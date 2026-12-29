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

    // ══ 결함 15 — 단추를 그리는 조건과 서버 문이 같은가 ══

    /// <summary>손으로 적은 표: 화면 · 단추를 누르면 불리는 함수 · 그 단추를 감싼 조건 · 서버 주소 · 서버가 여는 사람(대표만 = 빈 글).</summary>
    [Theory(DisplayName = "결함 15 🔴 화면 단추 — 서버가 받아 주는 사람에게만 그린다(단추를 감싼 조건 · 실제 요청 문 둘 다)")]
    [InlineData("HR/HrLeavePage.razor", "ConfirmApprove(context)", "_isOwner", "POST", "/api/leave-requests/x1/approve", "")]
    [InlineData("HR/HrLeavePage.razor", "OpenRejectDialog(context)", "_isOwner", "POST", "/api/leave-requests/x1/reject", "")]
    [InlineData("Settings/EmployeePage.razor", "ApproveLeaveAsync", "_isOwner", "POST", "/api/leave-requests/x1/approve", "")]
    [InlineData("Settings/EmployeePage.razor", "RejectLeaveAsync", "_isOwner", "POST", "/api/leave-requests/x1/reject", "")]
    [InlineData("Finance/MonthlyClosingPage.razor", "OpenCloseDialog(context)", "!_isOwner", "POST", "/api/monthly-closing/close", "")]
    [InlineData("Finance/MonthlyClosingPage.razor", "OpenReopenDialog(context.YearMonth)", "!_isOwner", "POST", "/api/monthly-closing/reopen", "")]
    [InlineData("Finance/ExpensesPage.razor", "SaveAsync", "_actions.Create", "POST", "/api/finance/expenses", "ACCOUNTING:create")]
    [InlineData("Finance/ExpensesPage.razor", "ProcessAsync(context.ExpenseId, \"approved\")", "!_actions.Update", "POST", "/api/finance/expenses/x1/process", "ACCOUNTING:update")]
    [InlineData("Finance/ExpensesPage.razor", "ProcessAsync(context.ExpenseId, \"rejected\")", "!_actions.Update", "POST", "/api/finance/expenses/x1/process", "ACCOUNTING:update")]
    public async Task 단추와_서버_문이_같다(string page, string click, string condition, string verb, string url, string slot)
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot(), "src", "HitPan.Web", "Pages", page));
        var button = text.IndexOf("OnClick=\"" + click + "\"", StringComparison.Ordinal);
        if (button < 0) button = text.IndexOf("OnClick=\"@(() => " + click + ")\"", StringComparison.Ordinal);
        Assert.True(button > 0, $"{page} 에 {click} 단추가 없다.");
        var ifs = System.Text.RegularExpressions.Regex.Matches(text[..button], @"@if \((?<c>[^\r\n]+)\)\r?\n");
        Assert.Contains(condition, ifs[^1].Groups["c"].Value, StringComparison.Ordinal);

        using var host = await StartHostAsync();
        using var client = host.GetTestClient();
        Assert.Equal(DoorPassedStatus, await CallAsync(client, verb, url, "owner", "TenantAdmin"));
        Assert.Equal(403, await CallAsync(client, verb, url, "none", "User"));
        if (slot.Length == 0) Assert.Equal(403, await CallAsync(client, verb, url, "full", "User"));
        else Assert.Equal(DoorPassedStatus, await CallAsync(client, verb, url, OnlyPrefix + slot, "User"));
    }

    [Theory(DisplayName = "결함 15 🔴 월마감 · 재오픈 실패 — 서버가 준 까닭이 그대로 보임 · 본문이 없으면 권한 글 · 끊기면 연결 글")]
    [InlineData(400, "{\"message\":\"12월 전표 2장을 먼저 확정해 주세요.\"}", "12월 전표 2장을 먼저 확정해 주세요.")]
    [InlineData(403, "", HitPan.Web.Services.ApiErrorText.ForbiddenText)]
    [InlineData(0, "", HitPan.Web.Services.ApiErrorText.ServerUnreachableText)]
    public async Task 월마감_실패_까닭(int status, string body, string expected)
    {
        using var http = new HttpClient(new CannedAnswer(status, body)) { BaseAddress = new Uri("http://localhost/") };
        var svc = new HitPan.Web.Services.MonthlyClosingService(http);
        Assert.Equal((false, expected), await svc.CloseAsync("202612"));
        Assert.Equal((false, expected), await svc.ReopenAsync("202612", "까닭"));
    }

    private sealed class CannedAnswer(int status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            status == 0
                ? throw new HttpRequestException("시험 — 끊김")
                : Task.FromResult(new HttpResponseMessage((System.Net.HttpStatusCode)status) { Content = new StringContent(body) });
    }
}
