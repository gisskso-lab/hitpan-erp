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
    [InlineData("Finance/CashbookPage.razor", "DeleteAsync(context)", "_actions.Delete", "DELETE", "/api/finance/cashbook/x1", "ACCOUNTING:delete")]   // 결함 48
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

    /// <summary>20261229 권한 확인 — 연차 부여 화면의 쓰기 단추 둘. 대표 · 수정 있는 직원에게만 그리고, 서버 입구도 같은 칸을 본다.</summary>
    [Theory(DisplayName = "권한 확인 🔴 연차 부여 — 확정 · 기준값 고치기는 「연차 부여」 수정이 있는 직원과 대표에게만")]
    [InlineData("ConfirmAsync(context)", "_actions.Update", "/api/annual-leave/confirm")]
    [InlineData("OpenPolicyEditor(context)", "_actions.Update", "/api/annual-leave/policies")]
    public async Task 연차부여_쓰기_단추(string click, string condition, string url)
    {
        await 단추와_서버_문이_같다("HR/AnnualLeaveGrantPage.razor", click, condition, "POST", url, "ANNUAL_LEAVE_GRANT:view+ANNUAL_LEAVE_GRANT:update");
        using var host = await StartHostAsync();
        using var client = host.GetTestClient();
        Assert.Equal(403, await CallAsync(client, "POST", url, OnlyPrefix + "ANNUAL_LEAVE_GRANT:view", "User"));
    }

    // ══ 결함 10 — 화면 문 ══

    private static string WebText(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { RepoRoot(), "src", "HitPan.Web" }.Concat(parts).ToArray())).Replace("\r\n", "\n");

    [Fact(DisplayName = "결함 10 🔴 권한 없는 화면 — 로그인한 분은 안내 한 장(왼쪽 메뉴 그대로) · 로그인 안 한 분만 로그인 화면으로")]
    public void 권한없는_화면은_안내()
    {
        var app = WebText("App.razor");
        var ask = app.IndexOf("authState.User.Identity?.IsAuthenticated == true", StringComparison.Ordinal);
        var view = app.IndexOf("<HitPan.Web.Components.Common.NoPermissionView />", StringComparison.Ordinal);
        var redirect = app.IndexOf("<RedirectToLogin />", StringComparison.Ordinal);
        Assert.True(ask > 0 && ask < view && view < redirect, "로그인 여부를 먼저 묻고, 로그인한 분에게는 안내를 그려야 한다.");
        Assert.Contains("else", app[view..redirect], StringComparison.Ordinal);

        var text = WebText("Components", "Common", "NoPermissionView.razor");
        Assert.Contains("이 화면을 볼 권한이 없습니다.", text, StringComparison.Ordinal);
        Assert.Contains("필요하면 대표님께 권한을 요청하세요.", text, StringComparison.Ordinal);
    }

    /// <param name="staff">「사원 목록」 탭을 그리나.</param>
    /// <param name="leave">「연차 부여」 탭을 그리나.</param>
    [Theory(DisplayName = "결함 10 🔴 사원관리를 여는 사람과 그리는 탭 — 대표는 둘 다 · 「인사」 조회는 사원 목록 · 「연차 부여」 조회는 그 탭만 · 둘 다 없으면 막힘 · 못 읽으면 다시 시도")]
    [InlineData(true, null, true, true, true)]
    [InlineData(false, "{\"viewMenus\":[\"HR\"]}", true, true, false)]
    [InlineData(false, "{\"viewMenus\":[]}", false, false, false)]
    // ⬛ [낡은 기대값 · 검증 지적] ANNUAL_LEAVE_GRANT 만 → false
    [InlineData(false, "{\"viewMenus\":[\"ANNUAL_LEAVE_GRANT\"]}", true, false, true)]
    [InlineData(false, "{\"viewMenus\":[\"HR\",\"ANNUAL_LEAVE_GRANT\"]}", true, true, true)]
    [InlineData(false, "{\"viewMenus\":[\"HR_PROXY\",\"RESIGNATION\"]}", false, false, false)]
    [InlineData(false, "{\"viewMenus\":null}", null, false, false)]
    [InlineData(false, null, null, false, false)]
    public void 사원관리를_여는_사람(bool isOwner, string? json, bool? expected, bool staff, bool leave)
    {
        var web = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        var me = json is null ? null : System.Text.Json.JsonSerializer.Deserialize<HitPan.Web.Services.UsersLevelModel>(json, web);
        Assert.Equal(expected, HitPan.Web.Helpers.StaffViewRule.CanOpenEmployeePage(isOwner, me));
        Assert.Equal(staff, HitPan.Web.Helpers.StaffViewRule.ShowStaffList(isOwner, me));
        Assert.Equal(leave, HitPan.Web.Helpers.StaffViewRule.ShowLeaveGrant(isOwner, me));
    }

    [Fact(DisplayName = "결함 10 🔴 「연차 부여」만 켠 직원 — 사원 목록 탭과 사원 자료 읽기는 「인사」 조건 안 · 연차 부여 탭은 그 밖")]
    public void 사원관리_연차부여만_켠_직원()
    {
        var page = WebText("Pages", "Settings", "EmployeePage.razor");
        var staffTab = page.IndexOf("<MudTabPanel Text=\"사원 목록\"", StringComparison.Ordinal);
        var leaveTab = page.IndexOf("<MudTabPanel Text=\"연차 부여\"", StringComparison.Ordinal);
        Assert.True(staffTab > 0 && leaveTab > staffTab);
        Assert.Contains("_canSeeStaff", EnclosingConditions(page, staffTab));
        var leaveIfs = EnclosingConditions(page, leaveTab);
        Assert.Contains("_canGrantLeave", leaveIfs);
        Assert.DoesNotContain("_canSeeStaff", leaveIfs);

        var link = WebText("Pages", "Settings", "EmployeePage.AccountLink.cs");
        Assert.Contains("_canSeeStaff = HitPan.Web.Helpers.StaffViewRule.ShowStaffList(_isOwner, me);", link, StringComparison.Ordinal);
        Assert.Contains("_canGrantLeave = HitPan.Web.Helpers.StaffViewRule.ShowLeaveGrant(_isOwner, me);", link, StringComparison.Ordinal);

        var code = WebText("Pages", "Settings", "EmployeePage.razor.cs");
        var init = code[code.IndexOf("protected override async Task OnInitializedAsync()", StringComparison.Ordinal)..];
        var stop = init.IndexOf("if (!_canSeeStaff) return;", StringComparison.Ordinal);
        Assert.True(stop > 0 && stop < init.IndexOf("ReloadAllAsync()", StringComparison.Ordinal), "사원 자료는 「인사」 조회가 있을 때만 읽는다.");
    }

    [Fact(DisplayName = "결함 10 (지킴) 「연차 부여」만 켠 직원 — 그 탭이 부르는 서버 입구만 열리고 사원 목록 · 사원 상세는 막힌 그대로")]
    public async Task 연차부여_탭의_서버_입구()
    {
        using var host = await StartHostAsync();
        using var client = host.GetTestClient();
        const string view = OnlyPrefix + "ANNUAL_LEAVE_GRANT:view";
        const string both = view + "+ANNUAL_LEAVE_GRANT:update";
        foreach (var role in new[] { "TenantAdmin", "hr_manager", "User" })
        {
            foreach (var url in new[] { "/api/annual-leave/suggest?year=2026", "/api/annual-leave/grants", "/api/annual-leave/policies" })
                Assert.Equal(DoorPassedStatus, await CallAsync(client, "GET", url, view, role));
            Assert.Equal(403, await CallAsync(client, "POST", "/api/annual-leave/confirm", view, role));
            Assert.Equal(DoorPassedStatus, await CallAsync(client, "POST", "/api/annual-leave/confirm", both, role));
            // 20261229 권한 확인 — 기준값 저장도 확정과 같은 칸
            Assert.Equal(403, await CallAsync(client, "POST", "/api/annual-leave/policies", view, role));
            Assert.Equal(DoorPassedStatus, await CallAsync(client, "POST", "/api/annual-leave/policies", both, role));
            foreach (var url in new[] { "/api/employees", "/api/employees/x1", "/api/permissions" })
                Assert.Equal(403, await CallAsync(client, "GET", url, both, role));
        }
    }

    [Fact(DisplayName = "결함 10 🔴 사원관리 — 역할로 막지 않음 · 대표 전용 읽기는 대표일 때만 · 대표 전용 단추는 모두 대표 조건 안")]
    public void 사원관리_대표전용_자리()
    {
        var page = WebText("Pages", "Settings", "EmployeePage.razor");
        Assert.Contains("\n@attribute [Authorize]\n", page, StringComparison.Ordinal);
        Assert.DoesNotContain("\n@attribute [Authorize(Roles", page, StringComparison.Ordinal);
        Assert.Contains("else if (_canOpen == false)\n{\n    <NoPermissionView />", page, StringComparison.Ordinal);

        // 대표 전용 단추 — 그 단추를 감싼 블록 가운데 「대표」 조건이 있어야 한다(블록 = 여는 줄의 중괄호 짝).
        foreach (var click in new[]
                 {
                     "StartCreateMode", "SaveAsync", "CancelEdit", "ResignAsync", "SavePermissionsAsync", "ToggleLeaveForm", "CreateLeaveAsync",
                     "ApproveLeaveAsync", "RejectLeaveAsync", "@(() => SaveAnnualLeaveAsync(context))", "@(() => SelectEmployeeAsync(context.EmployeeId))"
                 })
        {
            var at = page.IndexOf("OnClick=\"" + click + "\"", StringComparison.Ordinal);
            Assert.True(at > 0, $"{click} 단추를 찾지 못했다.");
            Assert.True(EnclosingConditions(page, at).Contains("_isOwner"), $"{click} 단추가 대표 조건 밖에 있다.");
        }

        // 계정 만들기 — 대표가 아닌 분의 갈래가 먼저 갈려 나간다.
        var notOwner = page.IndexOf("else if (!_isOwner)", StringComparison.Ordinal);
        var create = page.IndexOf("OpenCreateAccountAsync(context)", StringComparison.Ordinal);
        Assert.True(notOwner > 0 && notOwner < create, "계정 만들기 앞에서 대표가 아닌 분을 갈라야 한다.");

        var code = WebText("Pages", "Settings", "EmployeePage.razor.cs");
        var reload = code[code.IndexOf("private async Task ReloadAllAsync()", StringComparison.Ordinal)..];
        var stop = reload.IndexOf("if (!_isOwner) return;", StringComparison.Ordinal);
        Assert.True(stop > 0 && stop > reload.IndexOf("EmployeeSvc.GetListAsync", StringComparison.Ordinal));
        Assert.True(stop < reload.IndexOf("PermSvc.GetAllAsync", StringComparison.Ordinal), "권한 목록은 대표일 때만 읽는다.");
        Assert.True(stop < reload.IndexOf("SelectEmployeeAsync(target)", StringComparison.Ordinal), "한 사람 상세는 대표일 때만 읽는다.");
    }

    /// <summary>글자 자리를 감싼 <c>@if</c> · <c>else if</c> 조건들(중괄호 짝을 세어 안쪽부터).</summary>
    private static HashSet<string> EnclosingConditions(string razor, int at)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        var depth = 0;
        for (var i = at; i >= 0; i--)
        {
            if (razor[i] == '}') depth++;
            else if (razor[i] == '{' && depth > 0) depth--;
            else if (razor[i] == '{')
            {
                var head = System.Text.RegularExpressions.Regex.Match(razor[..i], @"if \((?<c>[^\n]+)\)\s*$");
                if (head.Success) found.Add(head.Groups["c"].Value);
            }
        }
        return found;
    }

    [Theory(DisplayName = "결함 10 🔴 권한 확인 — 양식 템플릿 쓰기 여덟 곳은 대표 계정만")]
    [InlineData("POST", "/api/settings/form-templates")]
    [InlineData("PUT", "/api/settings/form-templates/x1")]
    [InlineData("POST", "/api/settings/form-templates/x1/y-template")]
    [InlineData("DELETE", "/api/settings/form-templates/x1")]
    [InlineData("POST", "/api/settings/form-templates/seed-defaults")]
    [InlineData("POST", "/api/settings/form-templates/preview-pdf")]
    [InlineData("POST", "/api/settings/form-templates/background")]
    [InlineData("DELETE", "/api/settings/form-templates/background")]
    public async Task 양식_템플릿_쓰기_문(string verb, string url)
    {
        using var host = await StartHostAsync();
        using var client = host.GetTestClient();
        foreach (var role in new[] { "TenantAdmin", "tenant_admin", "system_admin" })
        {
            Assert.Equal(DoorPassedStatus, await CallAsync(client, verb, url, "owner", role));
            Assert.Equal(403, await CallAsync(client, verb, url, "full", role));
        }
        Assert.Equal(403, await CallAsync(client, verb, url, "full", "User"));
    }

    [Fact(DisplayName = "결함 10 🔴 양식 템플릿 — 쓰기 함수는 정확히 여덟이고 모두 대표 계정 정책(새 쓰기 함수도 빨강) · 읽기 둘은 로그인만")]
    public void 양식_템플릿_문_전수()
    {
        var doors = ApiDoor.ReadAll().Where(d => d.Key.StartsWith("FormTemplateController.", StringComparison.Ordinal)).ToList();
        var writes = doors.Where(d => d.Verb != "GET").ToList();
        Assert.Equal(8, writes.Count);
        Assert.All(writes, d => Assert.Equal("TenantAdminOnly", d.MethodDoor));
        Assert.Equal(new[] { "FormTemplateController.GetDefault", "FormTemplateController.List" },
            doors.Where(d => d.Verb == "GET").Select(d => d.Key));
    }

    [Fact(DisplayName = "결함 10 🔴 대표만 보는 화면 열하나 — 대표의 역할 이름 셋을 모두 받음(대표에게 「권한 없음」이 뜨지 않게)")]
    public void 대표_화면은_대표를_받는다()
    {
        var pages = Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src", "HitPan.Web", "Pages"), "*.razor", SearchOption.AllDirectories)
            .Select(f => (Name: Path.GetFileName(f), Roles: System.Text.RegularExpressions.Regex.Match(File.ReadAllText(f),
                @"(?m)^@attribute \[Authorize\(Roles = ""(?<r>[^""]+)""").Groups["r"].Value))
            .Where(p => p.Roles.Length > 0).ToList();
        Assert.Equal(11, pages.Count);
        Assert.All(pages, p => Assert.Equal(new[] { "TenantAdmin", "system_admin", "tenant_admin" },
            p.Roles.Split(',').OrderBy(x => x, StringComparer.Ordinal)));
    }
}
