using HitPan.API.Controllers;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>🔴 20261229 DC-773 결함 4 · 6 — 권한 확인(DB 불필요 몫). 실제 조회 결과는 G-18(DB 게이트)이 본다.</summary>
public sealed partial class StaffPermissionDoorGateTests
{
    /// <summary>권한 표식 없이 여는 근태 · 초과근무 · 경비 함수. 여기 있는 것은 아래 시험들이 범위를 하나하나 본다.</summary>
    private static readonly string[] OwnRecordDoors =
    {
        "HrController.CheckIn", "HrController.CheckOut", "HrController.CreateHrExpense", "HrController.CreateOvertime",
        "HrController.GetAttendance", "HrController.GetHrExpenses", "HrController.GetOvertime",
    };

    [Fact(DisplayName = "결함 4 🔴 권한 표식이 없는 근태 함수는 범위를 시험하는 일곱뿐 · 「인사」 권한은 조회만 서버가 본다")]
    public void 근태_표식_없는_함수()
    {
        var all = ApiDoor.ReadAll();
        Assert.Equal(OwnRecordDoors, all.Where(d => d.Key.StartsWith(nameof(HrController) + ".", StringComparison.Ordinal) && !d.Closed)
            .Select(d => d.Key).OrderBy(k => k, StringComparer.Ordinal));
        // 권한표에서 「인사」 줄의 나머지 칸을 안 그리는 근거 — 읽는 함수가 생기면 그 칸도 다시 그려야 한다
        var hr = all.SelectMany(d => d.Marks.Split(' ', ',', '+')).Where(m => m.StartsWith("HR:", StringComparison.Ordinal)).Distinct();
        Assert.Equal(new[] { "HR:view" }, hr);
    }

    [Theory(DisplayName = "결함 4 · 6 🔴 실제 요청 — 권한 확인")]
    [InlineData("GET", "/api/hr/attendance", true, "")]
    [InlineData("POST", "/api/hr/check-in", true, "")]
    [InlineData("POST", "/api/hr/check-out", true, "")]
    [InlineData("GET", "/api/hr/overtime", true, "")]
    [InlineData("POST", "/api/hr/overtime", true, "")]
    [InlineData("GET", "/api/hr/expense-requests", true, "")]
    [InlineData("POST", "/api/hr/expense-requests", true, "")]
    [InlineData("POST", "/api/hr/overtime/x1/approve", false, "")]
    [InlineData("GET", "/api/hr/attendance/x1/history", false, "HR:view")]
    public async Task 근태_문(string verb, string url, bool everyone, string slot)
    {
        using var host = await StartHostAsync();
        using var client = host.GetTestClient();
        Assert.Equal(DoorPassedStatus, await CallAsync(client, verb, url, "owner", "TenantAdmin"));
        foreach (var user in new[] { "none", "some", OnlyPrefix + "HR:view", OnlyPrefix + "HR:create", OnlyPrefix + "HR:update", "full" })
        {
            var open = everyone || (slot.Length > 0 && (user == "full" || user == OnlyPrefix + slot));
            Assert.Equal((user, open ? DoorPassedStatus : 403), (user, await CallAsync(client, verb, url, user, "User")));
        }
    }

    private static HrController Hr(Mock<IHrService> svc, string user, string? employeeId)
    {
        var ctx = ScopeCtx(user, employeeId);
        ctx.HttpContext.Items["EmployeeId"] = employeeId;   // TenantMiddleware 가 로그인 정보에서 옮겨 놓는 자리
        return new HrController(svc.Object, (user == "throw" ? ThrowingPermission() : PermissionTable()).Object, NullLogger<HrController>.Instance)
        {
            ControllerContext = ctx
        };
    }

    [Theory(DisplayName = "결함 4 🔴 권한 확인(목록)")]
    //            사람     내 번호  화면이 보낸 번호 → 넘긴 번호  전부?   나
    [InlineData("owner", null, "e-2", "e-2", true, null)]
    [InlineData("only:HR:view", "e-1", "e-2", "e-2", true, "e-1")]
    [InlineData("only:HR:view", "e-1", null, null, true, "e-1")]
    [InlineData("none", "e-1", "e-2", null, false, "e-1")]
    [InlineData("only:HR:update", "e-1", "e-2", null, false, "e-1")]
    [InlineData("none", "", "e-2", null, false, null)]
    [InlineData("throw", "e-1", "e-2", null, false, "e-1")]
    public async Task 근태_목록_범위(string user, string? claim, string? asked, string? passed, bool seesAll, string? viewer)
    {
        var svc = new Mock<IHrService>(MockBehavior.Strict);
        svc.Setup(s => s.GetAttendanceAsync(Tenant, null, null, passed, seesAll, viewer, It.IsAny<CancellationToken>())).ReturnsAsync(new List<AttendanceDto>());
        svc.Setup(s => s.GetOvertimeAsync(Tenant, null, null, seesAll, viewer, It.IsAny<CancellationToken>())).ReturnsAsync(new List<OvertimeDto>());
        Assert.IsType<OkObjectResult>(await Hr(svc, user, claim).GetAttendance(null, null, asked, default));
        Assert.IsType<OkObjectResult>(await Hr(svc, user, claim).GetOvertime(null, null, default));
        svc.VerifyAll();
    }

    [Fact(DisplayName = "결함 4 🔴 목록 조회문 둘이 넘겨받은 범위를 조건으로 쓴다")]
    public void 근태_목록_조회문()
    {
        var code = File.ReadAllText(Path.Combine(RepoRoot(), "src", "HitPan.Application", "Services", "HrService.cs"));
        Assert.Contains("AND (@SeesAll = 1 OR a.employee_id = @Me)", code, StringComparison.Ordinal);
        Assert.Contains("AND (@SeesAll = 1 OR o.employee_id = @Me)", code, StringComparison.Ordinal);
    }

    [Theory(DisplayName = "결함 4 🔴 권한 확인(출근 · 퇴근 · 초과근무 · 경비) — 로그인 정보의 사원번호로만 · 이어진 사원이 없으면 까닭을 알린다")]
    [InlineData("none", "e-1")]
    [InlineData("full", "e-1")]
    [InlineData("none", "")]
    [InlineData("owner", null)]
    public async Task 자기_것_쓰기(string user, string? me)
    {
        var svc = new Mock<IHrService>(MockBehavior.Strict);
        svc.Setup(s => s.CheckInAsync(Tenant, "e-1", It.IsAny<CheckInOutRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync("a-1");
        svc.Setup(s => s.CheckOutAsync(Tenant, "e-1", It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        svc.Setup(s => s.CreateOvertimeAsync(It.IsAny<CreateOvertimeRequest>(), Tenant, "e-1", It.IsAny<CancellationToken>())).ReturnsAsync("o-1");
        svc.Setup(s => s.CreateHrExpenseAsync(It.IsAny<CreateHrExpenseRequest>(), Tenant, "e-1", It.IsAny<CancellationToken>())).ReturnsAsync("x-1");
        svc.Setup(s => s.CheckHrExpenseApprovalAsync(Tenant, "x-1", It.IsAny<CancellationToken>())).ReturnsAsync((true, (string?)null));
        svc.Setup(s => s.GetHrExpensesAsync(Tenant, "e-1", It.IsAny<CancellationToken>())).ReturnsAsync(new List<HrExpenseRequestDto> { new() });
        var sut = Hr(svc, user, me);
        var answers = new[]
        {
            await sut.CheckIn(new CheckInOutRequest(), default), await sut.CheckOut(default),
            await sut.CreateOvertime(new CreateOvertimeRequest(), default), await sut.CreateHrExpense(new CreateHrExpenseRequest(), default),
        };

        var linked = !string.IsNullOrEmpty(me);
        Assert.Equal(linked ? new[] { 200, 200, 201, 201 } : new[] { 400, 400, 400, 400 }, answers.Select(StatusOf));
        if (!linked) Assert.All(answers, a => Assert.Contains("사원과 계정을 연결", MessageOf(a), StringComparison.Ordinal));
        var expenses = Assert.IsType<OkObjectResult>(await sut.GetHrExpenses(default)).Value;
        Assert.Equal(linked ? 1 : 0, Assert.IsAssignableFrom<System.Collections.ICollection>(expenses).Count);
        if (!linked) svc.VerifyNoOtherCalls();
    }

    private static string MessageOf(IActionResult result)
    {
        var value = Assert.IsAssignableFrom<ObjectResult>(result).Value!;
        return (string)value.GetType().GetProperty("message")!.GetValue(value)!;
    }

    [Fact(DisplayName = "결함 4 🔴 출근 · 퇴근이 안 되면 서버의 까닭이 화면까지 그대로 간다")]
    public async Task 출퇴근_까닭()
    {
        const string twice = "오늘 이미 출근 처리되었습니다.", none = "출근 기록이 없거나 이미 퇴근 처리되었습니다.";
        var svc = new Mock<IHrService>();
        svc.Setup(s => s.CheckInAsync(Tenant, "e-1", It.IsAny<CheckInOutRequest>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException(twice));
        svc.Setup(s => s.CheckOutAsync(Tenant, "e-1", It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException(none));
        var (inAnswer, outAnswer) = (await Hr(svc, "none", "e-1").CheckIn(new CheckInOutRequest(), default), await Hr(svc, "none", "e-1").CheckOut(default));
        Assert.Equal((400, twice), (StatusOf(inAnswer), MessageOf(inAnswer)));
        Assert.Equal((400, none), (StatusOf(outAnswer), MessageOf(outAnswer)));

        using var http = new HttpClient(new CannedAnswer(400, System.Text.Json.JsonSerializer.Serialize(new { message = twice }))) { BaseAddress = new Uri("http://localhost/") };
        var web = new HitPan.Web.Services.HrClientService(http);
        Assert.Equal((false, twice), await web.CheckInWithReasonAsync());
        Assert.Equal((false, twice), await web.CheckOutWithReasonAsync());
        Assert.Equal((false, twice), await web.CreateOvertimeWithReasonAsync(new HitPan.Web.Models.CreateOvertimeModel()));

        var page = WebSource("Pages", "HR", "HrAttendancePage.razor");
        Assert.Contains("HrSvc.CheckInWithReasonAsync()", page, StringComparison.Ordinal);
        Assert.Contains("HrSvc.CheckOutWithReasonAsync()", page, StringComparison.Ordinal);
        Assert.Contains("HrSvc.CreateOvertimeWithReasonAsync(_edit)", WebSource("Pages", "HR", "HrOvertimePage.razor"), StringComparison.Ordinal);
    }

    [Fact(DisplayName = "결함 4 🔴 화면 — 고친 기록은 「인사」 조회가 있을 때만 부르고, 권한표의 「인사」 줄은 조회 칸만 그린다")]
    public void 근태_화면과_권한표()
    {
        var page = WebSource("Pages", "HR", "HrAttendancePage.razor");
        Assert.Contains("CanViewOrUnknown(await new AccountLinkApi(Http, LinkLog).GetMyLevelAsync(), \"HR\") == true", page, StringComparison.Ordinal);
        Assert.Contains("if (_canViewHistory) await LoadHistoryAsync(a);", page, StringComparison.Ordinal);
        Assert.Contains("if (!_canViewHistory || a.CheckOutSource", page, StringComparison.Ordinal);

        Assert.True(HitPan.Web.Helpers.StaffViewRule.ViewOnlyMenu("HR"));
        Assert.All(new[] { "HR_PROXY", "PAYROLL", "APPROVAL", "" }, m => Assert.False(HitPan.Web.Helpers.StaffViewRule.ViewOnlyMenu(m)));
        Assert.Contains("이 칸 없이도", HitPan.Web.Helpers.StaffViewRule.MenuRowNote("HR"), StringComparison.Ordinal);
        foreach (var screen in new[]
                 {
                     WebSource("Pages", "Settings", "PermissionPage.razor"), WebSource("Pages", "Settings", "EmployeePage.razor"),
                     WebSource("Pages", "UserPermissions.razor")
                 })
        {
            var gate = screen.IndexOf("@if (!HitPan.Web.Helpers.StaffViewRule.ViewOnlyMenu(perm.MenuCode))", StringComparison.Ordinal);
            Assert.True(gate > screen.IndexOf("perm.CanView\"", StringComparison.Ordinal));
            Assert.All(new[] { "perm.CanCreate\"", "perm.CanUpdate\"", "perm.CanDelete\"", "perm.CanExport\"" },
                c => Assert.True(screen.IndexOf(c, StringComparison.Ordinal) > gate, c));
        }
    }
}
