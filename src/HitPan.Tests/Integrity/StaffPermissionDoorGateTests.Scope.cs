using System.Security.Claims;
using HitPan.API.Controllers;
using HitPan.API.Security;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.DTOs.ESign;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 20261229 DC-773 — 권한 확인(결함 1 · 2 · 5 · 7 · 8 · DB 불필요 몫). 실제 조회 결과는 G-14 · G-15(DB 게이트)가 본다.
/// </summary>
public sealed partial class StaffPermissionDoorGateTests
{
    private static ControllerContext ScopeCtx(string user, string? employeeId)
    {
        var claims = new List<Claim> { new("account_type", user == "owner" ? "tenant_admin" : "tenant_user") };
        if (employeeId is not null) claims.Add(new Claim("employee_id", employeeId));
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, GateScheme)) };
        http.Items["TenantId"] = Tenant;
        http.Items["UserId"] = user;
        return new ControllerContext { HttpContext = http };
    }

    private static int StatusOf(IActionResult result) =>
        Assert.IsAssignableFrom<Microsoft.AspNetCore.Mvc.Infrastructure.IStatusCodeActionResult>(result).StatusCode ?? 200;

    [Theory(DisplayName = "권한 확인 도우미 🔴 범위 판정")]
    [InlineData("owner", null, true, null)]
    [InlineData("full", "e-1", true, "e-1")]
    [InlineData("none", "e-1", false, "e-1")]
    [InlineData("none", "", false, null)]
    [InlineData("none", null, false, null)]
    [InlineData("throw", "e-1", false, "e-1")]
    public async Task 범위_판정(string user, string? claim, bool seesAll, string? me)
    {
        var log = new Mock<ILogger>();
        var permission = user == "throw" ? ThrowingPermission() : PermissionTable();
        var scope = await StaffScope.ResolveAsync(ScopeCtx(user, claim).HttpContext, permission.Object, "HR", log.Object, default);

        Assert.Equal(new StaffScope(user == "owner", seesAll, me), scope);
        Assert.Equal(user == "throw" ? 1 : 0, log.Invocations.Count(i =>
            i.Method.Name == nameof(ILogger.Log) && i.Arguments[0] is LogLevel.Warning));
    }

    [Theory(DisplayName = "결함 1 🔴 권한 확인(목록)")]
    [InlineData("owner", null, "e-2", "e-2", true, null)]
    [InlineData("full", "e-1", "e-2", "e-2", true, "e-1")]
    [InlineData("none", "e-1", "e-2", null, false, "e-1")]
    [InlineData("none", null, null, null, false, null)]
    [InlineData("throw", "e-1", null, null, false, "e-1")]
    public async Task 계약서_목록_범위(string user, string? claim, string? asked, string? passed, bool seesAll, string? viewer)
    {
        var permission = (user == "throw" ? ThrowingPermission() : PermissionTable()).Object;
        var labor = new Mock<ILaborContractService>(MockBehavior.Strict);
        labor.Setup(s => s.GetListAsync(Tenant, passed, null, seesAll, viewer, It.IsAny<CancellationToken>())).ReturnsAsync(new List<LaborContractDto>());
        var esign = new Mock<IESignatureService>(MockBehavior.Strict);
        esign.Setup(s => s.GetListAsync(Tenant, null, null, seesAll, user, viewer, It.IsAny<CancellationToken>())).ReturnsAsync(new List<ESignRecordDto>());

        Assert.IsType<OkObjectResult>(await Labor(labor, permission, user, claim).GetList(asked, null, default));
        Assert.IsType<OkObjectResult>(await ESign(esign, labor, permission, user, claim).GetList(null, null, default));
        labor.VerifyAll();
        esign.VerifyAll();
    }

    [Theory(DisplayName = "결함 1 🔴 권한 확인(한 건)")]
    //            사람    번호   계약서 주인 · 상태    방식            보기 서명 붙이기
    [InlineData("none", "e-1", "e-1", "sent", "handwritten", 200, 200, 200)]
    [InlineData("none", "e-1", "e-1", "signed", "handwritten", 200, 400, 200)]
    [InlineData("none", "e-1", "e-1", "draft", "handwritten", 403, 400, 200)]
    [InlineData("none", "e-1", "e-1", "sent", "admin_verified", 200, 403, 200)]
    [InlineData("none", "e-1", "e-2", "sent", "handwritten", 403, 403, 403)]
    [InlineData("none", "", "", "sent", "handwritten", 403, 403, 403)]
    [InlineData("full", "e-1", "e-2", "sent", "handwritten", 200, 403, 403)]
    [InlineData("owner", null, "e-2", "draft", "admin_verified", 200, 200, 200)]
    public async Task 계약서_한_건과_서명(string user, string? claim, string contractOwner, string status, string provider, int view, int sign, int attach)
    {
        var permission = PermissionTable().Object;
        var labor = new Mock<ILaborContractService>();
        labor.Setup(s => s.GetAsync("c-1", Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LaborContractDto { ContractId = "c-1", EmployeeId = contractOwner, Status = status });
        var esign = new Mock<IESignatureService>();
        esign.Setup(s => s.SignAsync(It.IsAny<ESignRequestDto>(), Tenant, user, It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ESignResultDto { Success = true });
        var request = new ESignRequestDto { DocumentType = "labor_contract", DocumentId = "c-1", Provider = provider };

        Assert.Equal(view, StatusOf(await Labor(labor, permission, user, claim).Get("c-1", default)));
        Assert.Equal(sign, StatusOf(await ESign(esign, labor, permission, user, claim).Sign(request, default)));
        Assert.Equal(attach, StatusOf(await Labor(labor, permission, user, claim).AttachSignature("c-1", new AttachSignatureRequest { EsignId = "s-1" }, default)));

        esign.Verify(s => s.SignAsync(It.IsAny<ESignRequestDto>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            sign == 200 ? Times.Once() : Times.Never());
        labor.Verify(s => s.AttachSignatureAsync("c-1", "s-1", Tenant, user == "owner", string.IsNullOrEmpty(claim) ? null : claim, It.IsAny<CancellationToken>()),
            attach == 200 ? Times.Once() : Times.Never());
    }

    [Fact(DisplayName = "결함 1 🔴 서명 단추 — 서버가 받아 주는 사람과 때에만 보인다")]
    public async Task 서명_단추와_서버_판정()
    {
        var permission = PermissionTable().Object;
        var shown = 0;
        foreach (var user in new[] { "owner", "full", "none" })
        foreach (var claim in new[] { null, "", "e-1", "E-1" })
        foreach (var contractOwner in new[] { "", "e-1", "e-2" })
        foreach (var status in new[] { "draft", "sent", "signed", "voided" })
        {
            var labor = new Mock<ILaborContractService>();
            labor.Setup(s => s.GetAsync("c-1", Tenant, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new LaborContractDto { ContractId = "c-1", EmployeeId = contractOwner, Status = status });
            var request = new ESignRequestDto { DocumentType = "labor_contract", DocumentId = "c-1", Provider = "handwritten" };
            var server = StatusOf(await ESign(new Mock<IESignatureService>(), labor, permission, user, claim).Sign(request, default)) == 200;

            var screen = HitPan.Web.Helpers.StaffViewRule.CanSignLaborContract(user == "owner", claim, contractOwner, status);
            Assert.True(screen == server, $"{user} · 나={claim ?? "없음"} · 계약서={contractOwner}/{status} → 화면 {screen} · 서버 {server}");
            if (screen) shown++;
        }
        Assert.Equal(48 + 4, shown);   // 대표 48(4 × 3 × 4) · 본인의 발송된 계약서 4(두 직원 × 번호 표기 둘)

        // 화면이 그 판정을 쓰는가 — 단추 묶음은 「서명 못 함」 갈래 뒤에만 있다
        var page = WebSource("Pages", "HR", "LaborContractSignPage.razor");
        var blocked = page.IndexOf("else if (!_canSign)", StringComparison.Ordinal);
        Assert.True(blocked > 0 && blocked < page.IndexOf("StartEasyAuth(\"", StringComparison.Ordinal));
        Assert.Matches(@"_canSign = HitPan\.Web\.Helpers\.StaffViewRule\.CanSignLaborContract\(_isTenantAdmin,\s*state\.User\.FindFirst\(""employee_id""\)\?\.Value, _contract\?\.EmployeeId, _contract\?\.Status\);", page);
    }

    [Fact(DisplayName = "결함 2 🔴 하루 보기 연차 칸 — 대표가 아니면 무엇까지 보이는지 알린다")]
    public void 하루_보기_연차_글()
    {
        Assert.Null(HitPan.Web.Helpers.StaffViewRule.LeaveNote(isOwner: true));
        Assert.Equal("연차 없음", HitPan.Web.Helpers.StaffViewRule.LeaveEmptyText(isOwner: true));
        Assert.Contains("내 연차만 보입니다", HitPan.Web.Helpers.StaffViewRule.LeaveNote(isOwner: false));
        Assert.NotEqual("연차 없음", HitPan.Web.Helpers.StaffViewRule.LeaveEmptyText(isOwner: false));

        var modal = WebSource("Components", "Common", "UnifiedDayDetailModal.razor");
        Assert.Contains("StaffViewRule.LeaveEmptyText(_isOwner)", modal);
        Assert.Contains("StaffViewRule.LeaveNote(_isOwner) is { } leaveNote", modal);
        Assert.Contains("@leaveNote</div>", modal);
        Assert.Contains("_isOwner = HitPan.Web.Helpers.AccountTypeHelper.IsTenantAdmin(auth.User);", modal);
        Assert.DoesNotContain(">연차 없음<", modal);
    }

    private static string WebSource(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { RepoRoot(), "src", "HitPan.Web" }.Concat(parts).ToArray()));

    [Theory(DisplayName = "결함 1 🔴 권한 확인(이력)")]
    [InlineData("owner", false, 200)]
    [InlineData("full", false, 200)]
    [InlineData("none", true, 200)]
    [InlineData("none", false, 403)]
    public async Task 서명_이력_한_건(string user, bool own, int want)
    {
        var esign = new Mock<IESignatureService>();
        esign.Setup(s => s.GetAsync("s-1", Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(new ESignRecordDto());
        esign.Setup(s => s.IsOwnRecordAsync("s-1", Tenant, user, "e-1", It.IsAny<CancellationToken>())).ReturnsAsync(own);
        Assert.Equal(want, StatusOf(await ESign(esign, new Mock<ILaborContractService>(), PermissionTable().Object, user, "e-1").Get("s-1", default)));
    }

    [Theory(DisplayName = "결함 2 🔴 권한 확인(목록)")]
    [InlineData("owner", null, "e-2", true, null)]
    [InlineData("full", "e-1", "e-2", true, "e-1")]
    [InlineData("none", "e-1", null, false, "e-1")]
    [InlineData("none", "", null, false, null)]
    [InlineData("throw", "e-1", null, false, "e-1")]
    public async Task 연차_목록_범위(string user, string? claim, string? passed, bool seesAll, string? viewer)
    {
        var leave = new Mock<ILeaveRequestService>(MockBehavior.Strict);
        leave.Setup(s => s.GetListAsync(Tenant, passed, seesAll, viewer, It.IsAny<CancellationToken>(), It.IsAny<string?>())).ReturnsAsync(new List<LeaveRequestListDto>());
        var sut = new LeaveRequestController(leave.Object, (user == "throw" ? ThrowingPermission() : PermissionTable()).Object,
            NullLogger<LeaveRequestController>.Instance) { ControllerContext = ScopeCtx(user, claim) };

        Assert.IsType<OkObjectResult>(await sut.GetList("e-2", default));
        leave.VerifyAll();
    }

    [Theory(DisplayName = "결함 5 🔴 내 연차 한 줄 — 로그인 정보의 사원번호로만 찾는다 · 연결된 사원이 없으면 404")]
    [InlineData("none", "e-1", 200)]
    [InlineData("none", "e-9", 404)]
    [InlineData("none", "", 404)]
    [InlineData("owner", null, 404)]
    public async Task 내_연차_한_줄(string user, string? claim, int want)
    {
        var svc = new Mock<IEmployeeService>(MockBehavior.Strict);
        svc.Setup(s => s.GetMyLeaveSummaryAsync(Tenant, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string id, CancellationToken _) => id == "e-1" ? new MyLeaveSummaryDto { AnnualLeaveTotal = 15m } : null);
        var sut = new EmployeeController(svc.Object) { ControllerContext = ScopeCtx(user, claim) };

        Assert.Equal(want, StatusOf(await sut.GetMe(default)));
        svc.Verify(s => s.GetMyLeaveSummaryAsync(Tenant, claim!, It.IsAny<CancellationToken>()), string.IsNullOrEmpty(claim) ? Times.Never() : Times.Once());
    }

    [Fact(DisplayName = "결함 5 🔴 내 연차 응답의 칸은 여섯뿐이고 화면 모델이 그대로 읽는다")]
    public void 내_연차_응답_칸()
    {
        var web = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        var json = System.Text.Json.JsonSerializer.Serialize(new MyLeaveSummaryDto { EmpNo = "1", EmpName = "갑", AnnualLeaveTotal = 15m, AnnualLeaveUsed = 2.5m }, web);
        Assert.Equal(new[] { "annualLeaveRemaining", "annualLeaveTotal", "annualLeaveUsed", "deptName", "empName", "empNo" },
            System.Text.Json.JsonDocument.Parse(json).RootElement.EnumerateObject().Select(p => p.Name).OrderBy(x => x, StringComparer.Ordinal));
        var model = System.Text.Json.JsonSerializer.Deserialize<HitPan.Web.Models.MyLeaveSummaryModel>(json, web)!;
        Assert.Equal((15m, 2.5m, 12.5m), (model.AnnualLeaveTotal, model.AnnualLeaveUsed, model.AnnualLeaveRemaining));
    }

    /// <summary>직원 하나가 문 하나를 부른 답. 299 = 문을 다 지남.</summary>
    private static async Task AssertOneAsync(string url, params (string User, int Want)[] rows)
    {
        using var host = await StartHostAsync();
        using var client = Microsoft.AspNetCore.TestHost.HostBuilderTestServerExtensions.GetTestClient(host);
        foreach (var (user, want) in rows)
        {
            foreach (var role in user == "owner" ? new[] { "TenantAdmin" } : new[] { "User", "sales_user" })
            {
                var got = await CallAsync(client, "GET", url, user, role);
                Assert.True(got == want, $"{url} · {user}/{role} → {got} (기대 {want})");
            }
        }
    }

    [Fact(DisplayName = "결함 7 🔴 실제 요청 — 권한 확인")]
    public Task 회사_정보_문() => AssertOneAsync("/api/company",
        ("owner", DoorPassedStatus), ("full", 403), ("some", 403), ("none", 403));

    [Fact(DisplayName = "결함 8 🔴 실제 요청 — 권한 확인")]
    public Task 거래처_잔액_문() => AssertOneAsync("/api/partners/p1/balance",
        ("owner", DoorPassedStatus), ("full", DoorPassedStatus), ("none", 403),
        (OnlyPrefix + "COLLECTION:view", 403), (OnlyPrefix + "PAYMENT:view", 403),
        (OnlyPrefix + "COLLECTION:view+PAYMENT:view", DoorPassedStatus));

    private static LaborContractController Labor(Mock<ILaborContractService> labor, IPermissionService permission, string user, string? employeeId) =>
        new(labor.Object, permission, NullLogger<LaborContractController>.Instance) { ControllerContext = ScopeCtx(user, employeeId) };

    private static ESignController ESign(Mock<IESignatureService> esign, Mock<ILaborContractService> labor, IPermissionService permission, string user, string? employeeId) =>
        new(esign.Object, labor.Object, permission, NullLogger<ESignController>.Instance) { ControllerContext = ScopeCtx(user, employeeId) };
}
