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

    [Fact(DisplayName = "결함 11 🔴 그룹웨어 「급여조회」는 내 명세만 부르고 회계 「급여관리」는 전 직원 목록을 부른다")]
    public void 급여_화면_두_길()
    {
        var mine = WebText("Pages", "HR", "PayrollPage.razor");
        Assert.Contains("PayrollSvc.GetMySlipsAsync(", mine, StringComparison.Ordinal);
        Assert.DoesNotContain("PayrollSvc.GetSlipsAsync(", mine, StringComparison.Ordinal);
        Assert.Contains("PayrollSvc.GetSlipsAsync(", WebText("Pages", "Finance", "PayrollManagePage.razor"), StringComparison.Ordinal);
        Assert.Contains("&mine=true", WebText("Services", "PayrollService.cs"), StringComparison.Ordinal);
    }
}
