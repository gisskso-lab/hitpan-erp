using HitPan.Application.DTOs.Employee;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

public sealed partial class StaffPermissionDoorGateTests
{
    [Theory(DisplayName = "결함 66 🔴 권한 확인(초과근무 목록의 수당 금액)")]
    [InlineData("owner", "e-1", 30_000, 50_000)]
    [InlineData("full", "e-1", 30_000, 50_000)]
    [InlineData("only:HR:view", "e-1", 30_000, null)]
    [InlineData("throw", "e-1", 30_000, null)]
    public async Task 초과근무_목록_금액(string user, string? claim, int mine, int? others)
    {
        var svc = new Mock<IHrService>();
        svc.Setup(s => s.GetOvertimeAsync(Tenant, null, null, It.IsAny<bool>(), It.IsAny<string?>(), It.IsAny<CancellationToken>(), It.IsAny<string?>()))
            .ReturnsAsync(new List<OvertimeDto> { new() { EmployeeId = "e-1", Amount = 30_000m }, new() { EmployeeId = "e-2", Amount = 50_000m } });
        var list = Assert.IsType<List<OvertimeDto>>(Assert.IsType<OkObjectResult>(await Hr(svc, user, claim).GetOvertime(null, null, default)).Value);
        Assert.Equal(new decimal?[] { mine, others }, list.Select(o => o.Amount));
    }

    [Fact(DisplayName = "결함 66 초과근무 신청 · 승인이 안 되면 서버의 까닭이 그대로 간다")]
    public async Task 초과근무_까닭()
    {
        const string same = "시작 시각과 종료 시각이 같습니다. 다시 골라 주세요.", closed = "2026년 11월은 마감된 기간입니다.";
        var svc = new Mock<IHrService>();
        svc.Setup(s => s.CreateOvertimeAsync(It.IsAny<CreateOvertimeRequest>(), Tenant, "e-1", It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException(same));
        svc.Setup(s => s.ApproveOvertimeAsync("o-1", Tenant, "approved", It.IsAny<CancellationToken>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>())).ThrowsAsync(new InvalidOperationException(closed));
        var create = await Hr(svc, "none", "e-1").CreateOvertime(new CreateOvertimeRequest(), default);
        var approve = await Hr(svc, "owner", "e-1").ApproveOvertime("o-1", new(), ApprovalResultMessageTests.Silent(), default);
        Assert.Equal((400, same, 400, closed), (StatusOf(create), MessageOf(create), StatusOf(approve), MessageOf(approve)));

        using var http = new HttpClient(new CannedAnswer(400, System.Text.Json.JsonSerializer.Serialize(new { message = closed }))) { BaseAddress = new Uri("http://localhost/") };
        Assert.Equal((false, closed), await new HitPan.Web.Services.HrClientService(http).ApproveOvertimeWithReasonAsync("o-1", "approved"));
    }
}
