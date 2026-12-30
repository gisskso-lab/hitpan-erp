using HitPan.API.Authorization;
using HitPan.API.Controllers;
using HitPan.Web.Models;
using Xunit;

namespace HitPan.Tests.Integrity;

public sealed partial class StaffPermissionDoorGateTests
{
    [Theory(DisplayName = "결함 65 권한 확인(퇴직금)")]
    [InlineData(nameof(PayrollController.GetSeveranceEmployees), nameof(PayrollController.GetContext))]
    [InlineData(nameof(PayrollController.SaveSeverance), nameof(PayrollController.SaveSlip))]
    [InlineData(nameof(PayrollController.ConfirmSeverance), nameof(PayrollController.ConfirmSlip))]
    [InlineData(nameof(PayrollController.CancelSeverance), nameof(PayrollController.CancelSlip))]
    public void 퇴직금은_급여와_같은_확인(string severance, string payroll)
    {
        static object[] Door(string name) => Assert.Single(
            typeof(PayrollController).GetMethod(name)!.GetCustomAttributes(true).OfType<RequirePermissionAttribute>()).Arguments!;
        Assert.Equal(Door(payroll), Door(severance));
    }

    [Theory(DisplayName = "결함 65 근속일수 제안 — 첫날과 끝날을 다 셈. 날짜가 비었거나 거꾸로면 0")]
    [InlineData("2024-01-01", "2026-11-10", 1045)]
    [InlineData("2026-11-10", "2026-11-10", 1)]
    [InlineData("2026-11-11", "2026-11-10", 0)]
    [InlineData("2024-01-01", null, 0)]
    [InlineData(null, "2026-11-10", 0)]
    public void 근속일수_제안(string? join, string? resign, int days)
    {
        static DateTime? D(string? s) => s is null ? null : DateTime.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(days, SeveranceEmployeeModel.SuggestServiceDays(D(join), D(resign)));
    }

    [Fact(DisplayName = "결함 65 단추는 상태를 따르고, 출납장의 「같은 돈」 창은 퇴직금이라고 부름")]
    public void 퇴직금_화면_모델()
    {
        Assert.Equal(new[] { (true, true, false), (false, false, true), (false, false, false) },
            new[] { "draft", "confirmed", "cancelled" }.Select(s => new SeverancePaymentModel { Status = s }).Select(m => (m.CanEdit, m.CanConfirm, m.CanCancel)));
        Assert.Equal("11/10 퇴직금 950,000", new CashbookSameMoneyModel { DocType = "severance", TxDate = new(2026, 11, 10), Amount = 950_000m }.Label);
    }
}
