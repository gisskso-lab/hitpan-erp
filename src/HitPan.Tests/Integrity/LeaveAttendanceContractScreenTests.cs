using System.Net;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Interfaces;
using HitPan.Web.Helpers;
using HitPan.Web.Models;
using HitPan.Web.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결함 70 · 72 · 73 · 74 · 75 — 화면의 셈 · 글 · 신청 창과 서버 답. DB 를 안 쓴다.</summary>
public sealed class LeaveAttendanceContractScreenTests
{
    private static string Page(params string[] parts) => TestSource.Read(new[] { "src", "HitPan.Web" }.Concat(parts).ToArray());

    // ── 결함 72 일수 ──

    [Theory(DisplayName = "결함 72 일수 제안 — 월 ~ 금만 센다")]
    [InlineData("2026-12-01", "2026-12-18", 14)]
    [InlineData("2026-12-04", "2026-12-07", 2)]
    [InlineData("2026-12-05", "2026-12-06", 0)]
    [InlineData("2026-12-07", "2026-12-07", 1)]
    [InlineData("2026-12-18", "2026-12-01", 0)]
    [InlineData("2026-12-28", "2027-01-04", 6)]
    public void 일수_제안(string start, string end, int want) =>
        Assert.Equal(want, LeaveRule.SuggestDays(DateTime.Parse(start), DateTime.Parse(end)));

    [Theory(DisplayName = "결함 72 · 74 신청 전에 막는 것 — 날짜 없음 · 거꾸로 · 0일 · 소수. 고친 값은 그대로 된다")]
    [InlineData("2026-12-01", "2026-12-18", 13.0, null)]
    [InlineData("2026-12-01", "2026-12-18", 0.5, "1일 단위")]
    [InlineData("2026-12-01", "2026-12-18", 1.5, "1일 단위")]
    [InlineData("2026-12-05", "2026-12-06", 0.0, "주말만")]
    [InlineData("2026-12-18", "2026-12-01", 1.0, "종료일이 시작일보다")]
    [InlineData(null, "2026-12-01", 1.0, "시작일과 종료일")]
    public void 신청전_확인(string? start, string? end, double days, string? want)
    {
        var text = LeaveRule.Problem(start is null ? null : DateTime.Parse(start), end is null ? null : DateTime.Parse(end), (decimal)days);
        if (want is null) Assert.Null(text);
        else Assert.Contains(want, text);
    }

    [Theory(DisplayName = "연차 신청 — 한 번에 99일까지. 화면과 서버의 한도와 글이 같다")]
    [InlineData(99.0, true)]
    [InlineData(100.0, false)]
    public void 신청전_99일(double days, bool ok)
    {
        Assert.Equal(HitPan.Application.Services.LeaveRequestService.MaxDays, LeaveRule.MaxDays);
        Assert.Equal(ok ? null : "한 번에 99일까지 신청할 수 있습니다.",
            LeaveRule.Problem(new DateTime(2026, 12, 1), new DateTime(2027, 6, 1), (decimal)days));
    }

    [Fact(DisplayName = "결함 72 · 74 신청 창 셋 — 날짜를 바꿀 때 제안하고, 신청할 때 다시 세지 않으며, 반차와 0.5일이 없다")]
    public void 신청창_셋()
    {
        var dialog = Page("Pages", "HR", "HrLeaveCreateDialog.razor");
        var leave = Page("Pages", "HR", "HrLeavePage.razor");
        var employee = Page("Pages", "Settings", "EmployeePage.razor");
        var employeeCode = Page("Pages", "Settings", "EmployeePage.razor.cs");

        foreach (var (name, text) in new[] { ("신청 창", dialog), ("휴가·연차 관리", leave), ("사원관리", employee) })
        {
            Assert.False(text.Contains("Value=\"@(\"half\")\"", StringComparison.Ordinal), $"{name}에 반차 선택지가 있다");
            Assert.Contains("LeaveRule.DaysHelp", text);
            Assert.Contains("LeaveRule.OverText(", text);
        }
        Assert.DoesNotContain("0.5m", dialog);
        Assert.DoesNotContain("0.5m", leave);
        Assert.DoesNotContain("반차", Page("Components", "Common", "LeaveCalendar.razor").Split("@* 범례 *@")[1].Split("@code")[0]);

        Assert.Equal(2, dialog.Split(":after=\"RecalculateDays\"").Length - 1);
        Assert.Equal(2, leave.Split(":after=\"SuggestMyDays\"").Length - 1);
        Assert.Equal(3, employeeCode.Split("SuggestLeaveDays()").Length - 1);   // 시작일 · 종료일 · 함수
        Assert.DoesNotContain("Recalculate", dialog[dialog.IndexOf("private async Task Submit()", StringComparison.Ordinal)..]);
        Assert.DoesNotContain("OnParametersSet", dialog);   // 화면이 다시 그려질 때마다 고친 값을 덮던 자리
        foreach (var submit in new[] { dialog, leave, employeeCode }) Assert.Contains("CreateWithMessageAsync(", submit);
    }

    [Theory(DisplayName = "결함 72 신청 답 — 됐으면 알림, 안 됐으면 서버의 까닭이 화면까지 그대로 간다")]
    [InlineData(200, "{\"requestId\":\"1\",\"notice\":\"남은 12일보다 2일 많습니다. 신청은 됩니다.\"}", true, "남은 12일보다 2일 많습니다. 신청은 됩니다.")]
    [InlineData(200, "{\"requestId\":\"1\",\"notice\":null}", true, null)]
    [InlineData(400, "{\"message\":\"휴가는 1일 단위로 신청합니다. 일수를 고쳐 주세요.\"}", false, "휴가는 1일 단위로 신청합니다. 일수를 고쳐 주세요.")]
    [InlineData(500, "<html>", false, "신청하지 못했습니다. 잠시 뒤 다시 해 주세요.")]
    public async Task 신청_답(int status, string body, bool ok, string? message)
    {
        using var http = new HttpClient(new Reply((HttpStatusCode)status, body)) { BaseAddress = new Uri("http://localhost/") };
        Assert.Equal((ok, message), await new HitPan.Web.Services.LeaveRequestService(http).CreateWithMessageAsync(new CreateLeaveRequestModel()));
    }

    [Theory(DisplayName = "결함 72 서버 신청 답 — 넘은 알림을 함께 싣고, 거절은 400 과 까닭")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task 서버_신청_답(bool reject)
    {
        var svc = new Mock<ILeaveRequestService>();
        svc.Setup(s => s.GetOverRemainingNoticeAsync("t", "e-1", "annual", 14m, It.IsAny<CancellationToken>())).ReturnsAsync("넘음");
        var create = svc.Setup(s => s.CreateAsync("t", It.Is<CreateLeaveRequest>(r => r.EmployeeId == "e-1"), It.IsAny<CancellationToken>()));
        if (reject) create.ThrowsAsync(new InvalidOperationException("까닭")); else create.ReturnsAsync("r-1");
        var sut = new HitPan.API.Controllers.LeaveRequestController(svc.Object, Mock.Of<IPermissionService>(),
            NullLogger<HitPan.API.Controllers.LeaveRequestController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext
            {
                User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                    new[] { new System.Security.Claims.Claim("employee_id", "e-1"), new System.Security.Claims.Claim("account_type", "tenant_user") }))
            } }
        };
        sut.HttpContext.Items["TenantId"] = "t";
        var answer = Assert.IsAssignableFrom<ObjectResult>(await sut.Create(new CreateLeaveRequest { EmployeeId = "남", LeaveDays = 14m }, default));
        object? Field(string n) => answer.Value!.GetType().GetProperty(n)!.GetValue(answer.Value);
        if (reject) Assert.Equal((400, "까닭"), (answer.StatusCode, (string?)Field("message")));
        else Assert.Equal((200, "r-1", "넘음"), (answer.StatusCode, (string?)Field("requestId"), (string?)Field("notice")));
    }

    // ── 결함 73 카드 ──

    [Fact(DisplayName = "결함 73 연차 카드 — 내 값(12 · 3 이면 12 / 3 / 9), 값이 없으면 「-」, 화면 코드에 고정 15 가 없다")]
    public void 카드는_내_총연차()
    {
        var me = new MyLeaveSummaryModel { AnnualLeaveTotal = 12m, AnnualLeaveUsed = 3m };
        Assert.Equal(("12", "3", "9"), (LeaveRule.Days(me.AnnualLeaveTotal), LeaveRule.Days(me.AnnualLeaveUsed), LeaveRule.Days(me.AnnualLeaveRemaining)));
        Assert.Equal("-", LeaveRule.Days(((MyLeaveSummaryModel?)null)?.AnnualLeaveTotal));

        var leave = Page("Pages", "HR", "HrLeavePage.razor");
        var employee = Page("Pages", "Settings", "EmployeePage.razor");
        foreach (var text in new[] { leave, employee, Page("Pages", "Settings", "EmployeePage.razor.cs") })
            Assert.DoesNotMatch(@"=\s*15m?;", text);
        foreach (var field in new[] { "AnnualLeaveTotal", "AnnualLeaveUsed", "AnnualLeaveRemaining" })
        {
            Assert.Contains($"@LeaveNumber(_myEmployee?.{field})", leave);
            Assert.Contains($"LeaveRule.Days(SelectedLeaveRow?.{field})", employee);
        }
        Assert.Contains("_employees.FirstOrDefault(e => e.EmployeeId == _selectedEmployeeId)", Page("Pages", "Settings", "EmployeePage.razor.cs"));
    }

    // ── 결함 74 옛 기록 ──

    [Fact(DisplayName = "결함 74 옛 반차 기록은 「반차」로 보인다(휴가·연차 관리 · 사원관리)")]
    public void 옛_반차기록은_반차로_보인다()
    {
        Assert.Equal(new[] { "연차", "반차", "병가", "특별휴가" }, new[] { "annual", "half", "sick", "special" }.Select(LeaveRule.TypeLabel));
        Assert.Contains("GetLeaveTypeLabel(string type) => LeaveRule.TypeLabel(type)", Page("Pages", "HR", "HrLeavePage.razor"));
        Assert.Contains("LeaveRule.TypeLabel(context.LeaveType)", Page("Pages", "Settings", "EmployeePage.razor"));
    }

    // ── 결함 70 표시 ──

    [Fact(DisplayName = "결함 70 표시 이름과 고친 기록 한 줄 — 표시를 바꾼 줄과 퇴근을 고친 줄이 갈린다")]
    public void 근태_이름표()
    {
        Assert.Equal(new[] { "정상", "지각", "조퇴", "결근", "휴가" },
            new[] { "normal", "late", "early_leave", "absent", "leave" }.Select(AttendanceStatusText.Label));
        Assert.Equal("정상 → 지각", AttendanceStatusText.Change(new AttendanceEditHistoryModel { BeforeStatus = "normal", AfterStatus = "late" }));
        Assert.Equal("기록 없음 → 결근", AttendanceStatusText.Change(new AttendanceEditHistoryModel { AfterStatus = "absent" }));
        Assert.Equal("빈칸 → 18:40", AttendanceStatusText.Change(new AttendanceEditHistoryModel { AfterCheckOut = new DateTime(2026, 12, 30, 18, 40, 0) }));
        Assert.Equal(new[] { "absent", "late", "normal" }, AttendanceStatusText.Choices.Select(c => c.Code).OrderBy(c => c, StringComparer.Ordinal));

        // 표시를 여는 단추 둘 — 표의 이름표는 「수정」, 직원을 고르는 단추는 명단을 받는 「등록」까지 있을 때만
        var page = Page("Pages", "HR", "HrAttendancePage.razor");
        string Before(string mark) => page[..page.IndexOf(mark, StringComparison.Ordinal)];
        Assert.EndsWith("@if (_canEditCheckOut)", Before("OpenMarkDialogAsync(marked)")[..(Before("OpenMarkDialogAsync(marked)").LastIndexOf("@if (", StringComparison.Ordinal) + "@if (_canEditCheckOut)".Length)]);
        Assert.Contains("@if (_proxyActions.Create && _proxyActions.Update)", Before("OpenMarkDialogAsync(null)"));
        Assert.DoesNotContain(": context.Status)", page);   // 코드 글자를 그대로 보이던 자리
    }

    [Theory(DisplayName = "결함 70 표시 답 — 서버의 글이 화면까지 간다")]
    [InlineData(200, true, "「지각」으로 표시했습니다.")]
    [InlineData(400, false, "사유를 적어 주세요.")]
    public async Task 표시_답(int status, bool ok, string message)
    {
        using var http = new HttpClient(new Reply((HttpStatusCode)status, System.Text.Json.JsonSerializer.Serialize(new { message }))) { BaseAddress = new Uri("http://localhost/") };
        Assert.Equal((ok, message), await new HrClientService(http).MarkAttendanceAsync("e-1", new DateTime(2026, 12, 30), "late", "사유"));
    }

    // ── 결함 75 계약서 ──

    [Fact(DisplayName = "결함 75 문서 지문 — 회사 이름이 실려도 옛 서명과 같은 값이고, 계약 내용이 바뀌면 다르다")]
    public void 문서지문은_회사명에_안흔들린다()
    {
        LaborContractDetailModel Contract(string? company, decimal salary = 3_000_000m) => new()
        {
            ContractId = "c-1", EmployeeId = "e-1", StartDate = new DateTime(2026, 12, 1), EndDate = new DateTime(2027, 11, 30),
            SalaryAmount = salary, SalaryType = "monthly", CompanyName = company
        };
        // 고치기 전 화면이 만들던 글자를 따로 적어 셈했다: 번호|사원|시작|끝|급여|종류
        var old = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            "c-1|e-1|2026-12-01|2027-11-30|3000000|monthly"u8)).ToLowerInvariant();
        Assert.Equal(old, LaborContractHash.Of(Contract(null)));
        Assert.Equal(old, LaborContractHash.Of(Contract("가나상사")));
        Assert.NotEqual(old, LaborContractHash.Of(Contract("가나상사", 3_100_000m)));
        Assert.Equal(2, Page("Pages", "HR", "LaborContractSignPage.razor").Split("DocumentHash = HitPan.Web.Helpers.LaborContractHash.Of(").Length - 1);
    }

    [Fact(DisplayName = "결함 75 서버의 회사 이름이 서명 화면의 칸으로 읽힌다")]
    public void 회사명_이음()
    {
        var web = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        var json = System.Text.Json.JsonSerializer.Serialize(new HitPan.Application.DTOs.ESign.LaborContractDto { CompanyName = "가나상사" }, web);
        Assert.Equal("가나상사", System.Text.Json.JsonSerializer.Deserialize<LaborContractDetailModel>(json, web)!.CompanyName);
    }

    [Fact(DisplayName = "결함 75 목록의 [무효화]는 까닭을 받아 서버를 부르고, 무효 계약서의 서명 화면은 서명 단추 대신 안내를 보인다")]
    public void 무효화_화면()
    {
        var list = Page("Pages", "HR", "LaborContractListPage.razor");
        Assert.Contains("ESignSvc.VoidAsync(esignId, _voidReason.Trim())", list);
        Assert.Contains("string.IsNullOrWhiteSpace(_voidReason))\"", list);
        Assert.DoesNotContain("페이지에서 처리해주세요", list);
        Assert.Contains("OnVoided=\"LoadAsync\"", list);
        Assert.Contains("await OnVoided.InvokeAsync();", Page("Pages", "HR", "ESignHistoryPage.razor"));

        var sign = Page("Pages", "HR", "LaborContractSignPage.razor");
        var voided = sign.IndexOf("else if (_contract.Status == \"voided\")", StringComparison.Ordinal);
        Assert.True(voided > 0 && voided < sign.IndexOf("StartEasyAuth(\"", StringComparison.Ordinal));
    }

    private sealed class Reply(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") });
    }
}
