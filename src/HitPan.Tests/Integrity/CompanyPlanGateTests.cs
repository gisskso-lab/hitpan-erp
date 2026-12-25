using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using HitPan.Web.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// DF-E-001-⑥ · ③ (2026-12-25 · 첫 바퀴 설계 §5 · §6) — 회사 정보의 요금제 · 인원과 옛 기기 등록 글. DB 불필요.
/// </summary>
/// <remarks>
/// G-CP-1 · 2 는 화면이 부르는 함수를 대역 응답으로 실제로 부른다. G-CP-3 · 4 는 소스 글자 대조다 —
/// 화면에 실제로 그려지는지는 CI 화면 장면 K35-S3-11(company-plan · company-plan-503)이 맡는다.
/// </remarks>
public sealed class CompanyPlanGateTests
{
    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add($"{request.Method} {request.RequestUri!.AbsolutePath}");
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static AccountSeatApi Api(StubHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("http://gate.local/") }, NullLogger.Instance);

    [Fact(DisplayName = "G-CP-1 요금제 · 인원은 계정 화면과 같은 응답에서 온다(대문자 · 추가 계정 포함 한도 · 만료일 없음)")]
    public async Task G_CP_1_계정_화면과_같은_값()
    {
        const string body = "{\"active\":4,\"baseLimit\":10,\"extra\":2,\"limit\":12,\"tier\":\"pro\"}";
        var handler = new StubHandler(HttpStatusCode.OK, body);

        var plan = await Api(handler).GetCompanyPlanAsync();
        var seats = await Api(new StubHandler(HttpStatusCode.OK, body)).GetSeatsAsync();

        Assert.Equal(new[] { "GET /api/users/seats" }, handler.Asked);
        Assert.NotNull(plan);
        Assert.NotNull(seats);
        Assert.Equal("PRO", plan!.PlanName);
        Assert.Equal(12, plan.LicenseCount);
        Assert.Equal(seats!.Limit, plan.LicenseCount);
        Assert.Null(plan.ExpiresAt); // 화면은 「-」
    }

    [Theory(DisplayName = "G-CP-2 못 읽으면 값을 지어내지 않는다(null → 화면이 「확인할 수 없습니다」)")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "{}")]
    [InlineData(HttpStatusCode.Forbidden, "{}")]
    [InlineData(HttpStatusCode.OK, "<html></html>")]
    public async Task G_CP_2_못_읽으면_null(HttpStatusCode status, string body)
        => Assert.Null(await Api(new StubHandler(status, body)).GetCompanyPlanAsync());

    private static string UserInfo(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Join(dir.FullName, "HitPan.sln")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var raw = File.ReadAllText(Path.Join(dir!.FullName, "HitPan.Web", "Pages", "Settings", file));
        raw = Regex.Replace(raw, @"@\*.*?\*@", " ", RegexOptions.Singleline);
        return string.Join('\n', raw.Split('\n').Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));
    }

    [Fact(DisplayName = "G-CP-3 (글자) 회사 정보는 늘 비어 있는 옛 구독 주소를 부르지 않고 계정 한도 응답을 쓴다")]
    public void G_CP_3_회사정보가_읽는_곳()
    {
        var code = UserInfo("UserInfoPage.razor.cs");
        Assert.DoesNotContain("BillingSvc.GetSubscriptionAsync(", code);
        Assert.Contains("_subscription = await new AccountSeatApi(Http, SeatLog).GetCompanyPlanAsync()", code);

        var page = UserInfo("UserInfoPage.razor");
        Assert.Contains("구독정보를 확인할 수 없습니다", page); // 못 읽었을 때 글은 그대로
    }

    [Fact(DisplayName = "G-CP-4 (글자) 회사 정보에 기기 등록 안내가 없다 · [접속기기 확인] 길은 남는다")]
    public void G_CP_4_기기등록_안내_0()
    {
        var page = UserInfo("UserInfoPage.razor");
        foreach (var old in new[] { "자동으로 등록됩니다", "요금제에 포함된 기기 수", "<span>이 컴퓨터 등록</span>", "나중에" })
        {
            Assert.DoesNotContain(old, page);
        }

        Assert.Contains("<span>접속기기 확인</span>", page);
        Assert.Contains("Navigation.NavigateTo(\"/settings/devices\")", page);
    }

    [Fact(DisplayName = "G-CP-5 (글자) 화면이 안 부르는 옛 기기 등록 본체를 다시 잇지 않는다")]
    public void G_CP_5_옛_등록_본체는_안_이어짐()
    {
        Assert.DoesNotContain("RegisterDeviceAsync", UserInfo("UserInfoPage.razor"));
        Assert.Single(Regex.Matches(UserInfo("UserInfoPage.razor.cs"), @"RegisterDeviceAsync\("));
    }
}
