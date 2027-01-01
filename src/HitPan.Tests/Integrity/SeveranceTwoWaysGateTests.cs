using HitPan.API.Controllers;
using HitPan.Application.DTOs.Payroll;
using HitPan.Application.Interfaces;
using HitPan.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;
using ServerLabels = HitPan.Application.DTOs.Payroll.SeverancePayTypeLabels;
using ScreenLabels = HitPan.Web.Models.SeverancePayTypeLabels;

namespace HitPan.Tests.Integrity;

/// <summary>퇴직금 지급 방식 두 가지 — DB 없이 도는 쪽(이름표 두 벌 · 고를 목록 · 화면 글). 진짜 DB 는 ApprovalLinkDbTests.SeveranceTwoWays.cs</summary>
public sealed class SeveranceTwoWaysGateTests
{
    [Theory(DisplayName = "퇴직금 지급 방식 — 옛 값도 두 이름 가운데 하나로 읽고, 모르는 값은 어느 쪽으로도 보지 않는다")]
    [InlineData("direct", "자사관리", true)]
    [InlineData("irp", "자사관리", true)]
    [InlineData("fund", "운용기관관리", false)]
    [InlineData("db", "운용기관관리", false)]
    [InlineData("dc", "운용기관관리", false)]
    [InlineData("DC", "운용기관관리", false)]
    [InlineData("cash", "cash", null)]
    [InlineData("", "", null)]
    [InlineData(null, "", null)]
    public void 값과_이름(string? code, string name, bool? companyPaid)
    {
        Assert.Equal((name, companyPaid), (ServerLabels.Of(code), ServerLabels.IsCompanyPaid(code)));
        Assert.Equal((name, companyPaid), (ScreenLabels.Of(code), ScreenLabels.IsCompanyPaid(code)));
        // 조회문이 쓰는 목록도 같은 판정이다
        Assert.Equal(companyPaid == false, !string.IsNullOrEmpty(code) && ServerLabels.FundValuesSql.Contains($"'{code}'", StringComparison.OrdinalIgnoreCase));
    }

    [Fact(DisplayName = "퇴직금 지급 방식 — 서버가 주는 고를 목록은 둘뿐")]
    public void 고를_목록()
    {
        var answer = Assert.IsType<OkObjectResult>(NewController().Codes()).Value!;
        var json = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(answer)).RootElement;
        Assert.Equal(new[] { "direct=자사관리", "fund=운용기관관리" },
            json.GetProperty("severancePayTypes").EnumerateArray().Select(x => $"{x.GetProperty("code").GetString()}={x.GetProperty("name").GetString()}"));
    }

    private static PayrollController NewController()
    {
        var ctor = Assert.Single(typeof(PayrollController).GetConstructors());
        return (PayrollController)ctor.Invoke(ctor.GetParameters().Select(p => p.ParameterType == typeof(IPayrollService) ? Mock.Of<IPayrollService>() : null).ToArray());
    }

    [Theory(DisplayName = "퇴직금 지급 방식 — 확정 · 취소를 묻는 글이 방식에 맞다")]
    [InlineData("direct", 1_000_000, "2026-11-10 날짜로 회계장부에 기록됩니다.", "회계장부에 반대 기록이 남습니다.")]
    [InlineData("irp", 1_000_000, "2026-11-10 날짜로 회계장부에 기록됩니다.", "회계장부에 반대 기록이 남습니다.")]
    [InlineData("direct", 0, "0원이라 회계장부에는 적지 않습니다.", "0원이라 회계장부에 적힌 것이 없어 반대 기록도 없습니다.")]
    [InlineData("fund", 1_000_000, "기록만 하고 회계장부에는 적지 않습니다.", "회계장부에 적힌 기록이 있으면 반대 기록이 남습니다.")]
    [InlineData("db", 1_000_000, "기록만 하고 회계장부에는 적지 않습니다.", "회계장부에 적힌 기록이 있으면 반대 기록이 남습니다.")]
    public void 확인창_글(string payType, int amount, string confirm, string cancel)
    {
        var row = new SeverancePaymentModel { EmployeeName = "직원", PayType = payType, SeveranceAmount = amount, NetAmount = amount, PayDate = new(2026, 11, 10) };
        Assert.Contains(confirm, row.ConfirmQuestion);
        Assert.Contains(cancel, row.CancelQuestion);
        Assert.Equal(payType is "direct" or "irp", row.ConfirmQuestion.Contains("날짜로", StringComparison.Ordinal) || amount == 0);
    }

    [Fact(DisplayName = "퇴직금 화면 — 두 방식의 설명을 함께 보이고, 옛 건은 이은 방식이 골라진 채 열린다")]
    public void 화면_이음()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "src", "HitPan.sln"))) root = root.Parent;
        var page = File.ReadAllText(Path.Combine(root!.FullName, "src", "HitPan.Web", "Pages", "Finance", "SeverancePanel.razor"));
        Assert.Contains("PayType = SeverancePayTypeLabels.Normalize(row.PayType) ?? row.PayType", page);
        Assert.Contains("HelperText=\"@(FundPicked ? ", page);
        Assert.Contains("item.PayDate is null && !item.IsFundPaid", page);
        Assert.Contains("item.ConfirmQuestion", page);
        Assert.Contains("item.CancelQuestion", page);
        Assert.DoesNotContain("연금기관이 내는 돈이 아니라", page);
        // 두 방식의 설명은 고르기 전부터 함께 보인다
        Assert.Contains("<div><b>자사관리</b> — 회사 통장에서 나간 돈입니다. 회사가 직원의 IRP 계좌로 보낸 것도", page);
        Assert.Contains("<div><b>운용기관관리</b> — 퇴직연금(DB · DC) 운용기관이 준 돈입니다. 운용기관이 직원의 IRP 계좌로 보낸 것도", page);
    }
}
