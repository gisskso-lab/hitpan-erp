using HitPan.API.Controllers;
using HitPan.Application.DTOs.Payroll;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>🔴 20261229 결함 11 — 급여 줄을 켠 직원이 보는 범위(DB 불필요). 틀은 결함 1 과 같다.</summary>
public sealed partial class StaffPermissionDoorGateTests
{
    /// <param name="passed">서비스에 넘어가는 사원 번호. <c>*</c> = 전 직원(null) · <c>-</c> = 부르지 않음.</param>
    [Theory(DisplayName = "결함 11 🔴 급여 목록 범위 — 급여관리는 대표 · 급여 담당이 전 직원 · mine=true 는 누구든 본인만(남의 번호를 넣어도 덮음)")]
    [InlineData("owner", "e-1", null, false, "*", 200)]
    [InlineData("only:PAYROLL:view", "e-1", null, false, "*", 200)]
    [InlineData("only:PAYROLL:view", "e-1", "e-2", false, "e-2", 200)]
    [InlineData("none", "e-1", "e-2", false, "e-1", 200)]
    [InlineData("owner", "e-1", "e-2", true, "e-1", 200)]
    [InlineData("only:PAYROLL:view", "e-1", "e-2", true, "e-1", 200)]
    [InlineData("none", "e-1", "e-2", true, "e-1", 200)]
    [InlineData("owner", null, null, true, "-", 200)]
    [InlineData("none", null, "e-2", true, "-", 200)]
    public async Task 급여_목록_범위(string user, string? employeeId, string? asked, bool mine, string passed, int want)
    {
        var svc = new Mock<IPayrollService>(MockBehavior.Strict);
        svc.Setup(s => s.GetSlipsAsync(Tenant, 2026, 12, It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(new List<PayrollSlipDto>());
        var who = new Mock<ICurrentTenant>();
        who.Setup(t => t.TenantId).Returns(Tenant);
        who.Setup(t => t.UserId).Returns(user);
        who.Setup(t => t.AccountType).Returns(user == "owner" ? "tenant_admin" : "tenant_user");
        var sut = new PayrollController(svc.Object, PermissionTable().Object, who.Object, Mock.Of<IPayslipMailService>())
        {
            ControllerContext = ScopeCtx(user, employeeId)
        };

        Assert.Equal(want, StatusOf(await sut.GetSlips(2026, 12, asked, default, mine)));
        var expected = passed == "*" ? null : passed;
        svc.Verify(s => s.GetSlipsAsync(Tenant, 2026, 12, expected, It.IsAny<CancellationToken>()), passed == "-" ? Times.Never() : Times.Once());
        svc.VerifyNoOtherCalls();
    }

    // ══ 결함 9 — 본인에게는 확정한 명세만(길마다 같은 판정) ══

    /// <param name="self">본인으로 보는 답에 들어가는가. 담당자 · 대표로 보는 답에는 늘 들어간다.</param>
    [Theory(DisplayName = "결함 9 🔴 권한 확인 — 목록 · 내 명세 · 한 건 · 받기 · 퇴직금이 같은 때에 보인다")]
    [InlineData("draft", false)]
    [InlineData("cancelled", false)]
    [InlineData("", false)]
    [InlineData("confirmed", true)]
    [InlineData("paid", true)]
    public async Task 본인에게_보이는_때(string status, bool self)
    {
        foreach (var (user, seesOthers) in new[] { ("none", false), ("full", true), ("only:PAYROLL:view", true), ("owner", true) })
        {
            var slip = new PayrollSlipDto { SlipId = "s-1", EmployeeId = "e-1", Status = status };
            var svc = new Mock<IPayrollService>();
            svc.Setup(s => s.GetSlipsAsync(Tenant, 2026, 12, It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => new List<PayrollSlipDto> { slip });
            svc.Setup(s => s.GetSlipAsync(Tenant, "s-1", It.IsAny<CancellationToken>())).ReturnsAsync(slip);
            svc.Setup(s => s.GetSeveranceListAsync(Tenant, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new List<SeverancePaymentDto> { new() { EmployeeId = "e-1", Status = status } });
            var mail = new Mock<IPayslipMailService>();
            mail.Setup(m => m.CanDeliverAsync(Tenant, "s-1", It.IsAny<CancellationToken>())).ReturnsAsync((true, (string?)null));
            var pdf = new Mock<IPdfRenderService>();
            pdf.Setup(p => p.RenderDocumentAsync(Tenant, It.IsAny<string>(), "s-1", It.IsAny<CancellationToken>())).ReturnsAsync((new byte[] { 1 }, "a.pdf"));
            var who = new Mock<ICurrentTenant>();
            who.Setup(t => t.TenantId).Returns(Tenant);
            who.Setup(t => t.UserId).Returns(user);
            who.Setup(t => t.AccountType).Returns(user == "owner" ? "tenant_admin" : "tenant_user");
            var sut = new PayrollController(svc.Object, PermissionTable().Object, who.Object, mail.Object) { ControllerContext = ScopeCtx(user, "e-1") };
            var (all, mine) = (seesOthers || self, self);

            int Rows(IActionResult r) => Assert.IsAssignableFrom<System.Collections.ICollection>(Assert.IsType<OkObjectResult>(r).Value).Count;
            Assert.Equal((user, all ? 1 : 0), (user, Rows(await sut.GetSlips(2026, 12, null, default))));
            Assert.Equal((user, mine ? 1 : 0), (user, Rows(await sut.GetSlips(2026, 12, null, default, mine: true))));
            Assert.Equal((user, all ? 1 : 0), (user, Rows(await sut.GetSeverance(null, default))));
            Assert.Equal((user, all ? 200 : 404), (user, StatusOf(await sut.GetSlip("s-1", default))));
            var file = await sut.GetSlipPdf("s-1", pdf.Object, default);
            Assert.Equal((user, all), (user, file is FileContentResult));
            if (!all) Assert.Equal(404, StatusOf(file));

            // 없는 명세와 글까지 같은 답
            if (!all)
                Assert.Equal(System.Text.Json.JsonSerializer.Serialize(Assert.IsType<NotFoundObjectResult>(await sut.GetSlip("s-0", default)).Value),
                    System.Text.Json.JsonSerializer.Serialize(Assert.IsType<NotFoundObjectResult>(file).Value));
        }
    }

    [Fact(DisplayName = "결함 11 🔴 그룹웨어 「급여조회」는 내 명세만 부르고 회계 「급여관리」는 전 직원 목록을 부른다")]
    public void 급여_화면_두_길()
    {
        var mine = WebText("Pages", "HR", "PayrollPage.razor");
        Assert.Contains("PayrollSvc.GetMySlipsAsync(", mine, StringComparison.Ordinal);
        Assert.DoesNotContain("PayrollSvc.GetSlipsAsync(", mine, StringComparison.Ordinal);
        Assert.Contains("PayrollSvc.GetSlipsAsync(", WebText("Pages", "Finance", "PayrollManagePage.razor"), StringComparison.Ordinal);
        Assert.Contains("&mine=true", WebText("Services", "PayrollService.cs"), StringComparison.Ordinal);
    }

    // ══ 결함 11 · 20 — 전체허용 · 전체해제(CTO 판정 5 「가」) ══

    private static HitPan.Web.Models.MenuPermissionModel MenuRow(string code, bool on = false) =>
        new() { MenuCode = code, CanView = on, CanCreate = on, CanUpdate = on, CanDelete = on, CanExport = on };

    private static bool[] Bits(HitPan.Web.Models.MenuPermissionModel p) => new[] { p.CanView, p.CanCreate, p.CanUpdate, p.CanDelete, p.CanExport };

    [Theory(DisplayName = "결함 11 · 20 🔴 전체허용 — 「급여」 · 「직권 결재」는 꺼진 것도 켠 것도 그대로 · 「수금」은 켜짐 / 전체해제 — 셋 다 꺼짐")]
    [InlineData("PAYROLL", false)]
    [InlineData("PAYROLL", true)]
    [InlineData("APPROVAL_OVERRIDE", false)]
    [InlineData("APPROVAL_OVERRIDE", true)]
    public void 전체허용은_따로_켜는_줄을_두고_간다(string code, bool before)
    {
        var rows = new[] { MenuRow("COLLECTION"), MenuRow(code, before), MenuRow("APPROVAL") };
        HitPan.Web.Helpers.StaffViewRule.SetAllMenus(rows, true);
        Assert.All(new[] { rows[0], rows[2] }, r => Assert.Equal(new[] { true, true, true, true, false }, Bits(r))); // 결함 98 — 「출력」은 문서 줄에만 그린다
        Assert.All(Bits(rows[1]), b => Assert.Equal(before, b));

        HitPan.Web.Helpers.StaffViewRule.SetAllMenus(rows, false);
        Assert.All(rows.SelectMany(Bits), Assert.False);
    }

    [Fact(DisplayName = "결함 11 · 20 🔴 전체허용 — 조회만 켜 둔 「급여」도 칸마다 그대로")]
    public void 전체허용은_일부만_켠_줄도_그대로()
    {
        var row = MenuRow("PAYROLL");
        row.CanView = true;
        HitPan.Web.Helpers.StaffViewRule.SetAllMenus(new[] { row }, true);
        Assert.Equal(new[] { true, false, false, false, false }, Bits(row));
    }

    [Fact(DisplayName = "결함 11 · 20 🔴 두 권한 화면이 같은 전체허용 함수와 같은 안내 글을 씀 · 「직권 결재」 줄 글은 권한 설정과 사원관리에")]
    public void 두_권한_화면이_같은_함수를_부른다()
    {
        const string call = "StaffViewRule.SetAllMenus(";
        const string note = "@HitPan.Web.Helpers.StaffViewRule.SelectAllNote";
        const string rowNote = "StaffViewRule.MenuRowNote(perm.MenuCode) is { } rowNote";
        var code = WebText("Pages", "Settings", "PermissionPage.razor.cs");
        var page = WebText("Pages", "Settings", "PermissionPage.razor");
        var old = WebText("Pages", "UserPermissions.razor");
        Assert.Contains(call, code, StringComparison.Ordinal);
        Assert.Contains(call, old, StringComparison.Ordinal);
        Assert.DoesNotContain("p.CanView = value;", code + old, StringComparison.Ordinal);   // 자기 손으로 켜는 고리가 남지 않음
        Assert.Contains(note, page, StringComparison.Ordinal);
        Assert.Contains(note, old, StringComparison.Ordinal);
        Assert.Contains(rowNote, page, StringComparison.Ordinal);
        Assert.Contains(rowNote, WebText("Pages", "Settings", "EmployeePage.razor"), StringComparison.Ordinal);

        Assert.Equal("「급여」 · 「직권 결재」 · 「직원 계정 관리」는 전체허용으로 켜지지 않습니다. 맡길 직원에게만 그 줄에서 따로 켜 주세요.",
            HitPan.Web.Helpers.StaffViewRule.SelectAllNote);
        Assert.Equal("「수정」을 켜야 대신 결재할 수 있습니다(「결재」 조회도 함께). 급여명세서는 「급여」 조회까지 켜야 합니다.",
            HitPan.Web.Helpers.StaffViewRule.MenuRowNote("APPROVAL_OVERRIDE"));
        Assert.Null(HitPan.Web.Helpers.StaffViewRule.MenuRowNote("PAYROLL"));
    }
}
