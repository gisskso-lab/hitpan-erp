using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using HitPan.Web.Services;
using Microsoft.Extensions.Logging;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 약관 화면 글(DF-E-323-⑶) · 하루 브리핑 창(DF-E-378-— · ⑵) · 화면 아래 오류 띠(DF-E-381 · 실측에서 뜬 자리만) — DC-753.
/// </summary>
/// <remarks>
/// G-TB-2 · 3 · 5 는 제품 함수를 실제로 부른다. 나머지는 글자 대조다(「(글자)」) — 화면에 뜨는지는 재실측이 본다.
/// </remarks>
public sealed class ErpTextBandGateTests
{
    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Join(dir.FullName, "HitPan.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    /// <summary>주석(razor · 줄 주석 · css)을 뺀 화면 소스.</summary>
    private static string WebSource(params string[] parts)
    {
        var raw = File.ReadAllText(Path.Join([Root(), "HitPan.Web", .. parts]));
        raw = Regex.Replace(raw, @"@\*.*?\*@|/\*.*?\*/", " ", RegexOptions.Singleline);
        return string.Join('\n', raw.Split('\n').Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));
    }

    private static ClaimsPrincipal User(string id, string? name)
    {
        var claims = new List<Claim> { new("user_id", id) };
        if (name is not null) claims.Add(new Claim("name", name));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "gate"));
    }

    // ── 약관 화면 글 ──

    [Fact(DisplayName = "G-TB-1 (글자) 약관 화면에 내부 조항 글자가 없고, 필수 네 항목 · 버전은 그대로이며, 화면 시험 장치가 같은 항목 이름을 쓴다")]
    public void G_TB_1_약관_화면_글()
    {
        var page = WebSource("Pages", "Terms.razor");
        Assert.DoesNotContain("헌법", page);
        Assert.Contains("TermsVersion = \"v2.0.0\"", page);

        var required = Regex.Matches(page, "Label=\"(\\(필수\\)[^\"]*)\"").Select(m => m.Groups[1].Value).ToArray();
        Assert.Equal(
        [
            "(필수) 서비스 이용 약관에 동의합니다.",
            "(필수) 개인정보 처리 방침에 동의합니다.",
            "(필수) 유료 구독·환불 약관에 동의합니다.",
            "(필수) 데이터 주권·책임 분산에 동의합니다.",
        ], required);

        // 장치는 글자 전체가 같아야 누른다. 한쪽만 바꾸면 CI 화면 시험이 약관에서 멈춘다.
        var device = File.ReadAllText(Path.Join(Root(), "..", "scripts", "playwright-audit", "ci", "device-check.js"));
        var list = Regex.Match(device, @"const TERMS_REQUIRED_LABELS = \[(.*?)\];", RegexOptions.Singleline).Groups[1].Value;
        var used = list.Split('\n').Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal))
            .SelectMany(l => Regex.Matches(l, "'([^']*)'").Select(m => m.Groups[1].Value)).ToArray();
        Assert.Equal(required, used);
    }

    // ── 하루 브리핑 창 ──

    [Fact(DisplayName = "G-TB-2 닫은 표시는 사람과 날짜로 갈린다 — 같은 사람 · 같은 날만 같은 표시")]
    public void G_TB_2_닫은_표시()
    {
        var day = new DateTime(2026, 12, 25, 9, 0, 0);
        var mine = DailyBriefingRule.DismissedKey(User("u1", "김직원"), day);

        Assert.Equal(mine, DailyBriefingRule.DismissedKey(User("u1", "이름 바뀜"), day.AddHours(10)));
        Assert.NotEqual(mine, DailyBriefingRule.DismissedKey(User("u2", "김직원"), day));
        Assert.NotEqual(mine, DailyBriefingRule.DismissedKey(User("u1", "김직원"), day.AddDays(1)));
    }

    [Theory(DisplayName = "G-TB-3 인사는 로그인한 사람 이름 — 이름을 모르면 시간대 인사만")]
    [InlineData("김직원", "좋은 아침이에요, 김직원님")]
    [InlineData(null, "좋은 아침이에요")]
    [InlineData(" ", "좋은 아침이에요")]
    public void G_TB_3_인사(string? name, string want)
    {
        Assert.Equal(want, DailyBriefingRule.Greeting("좋은 아침이에요,", User("u1", name)));
        Assert.Equal("좋은 아침이에요", DailyBriefingRule.Greeting("좋은 아침이에요,", null));
    }

    [Fact(DisplayName = "G-TB-4 (글자) 창을 닫는 길이 모두 표시를 남기는 Close 를 지나고, 홈이 같은 규칙으로 읽는다 · 「사장님」 고정 인사와 없는 설정 안내가 없다")]
    public void G_TB_4_브리핑_이음새()
    {
        var modal = WebSource("Components", "Common", "DailyBriefingModal.razor");
        Assert.DoesNotContain("사장님", modal);
        Assert.DoesNotContain("설정에서 끌 수", modal);
        Assert.Contains("DailyBriefingRule.Greeting(", modal);

        // 표시는 닫음(OnClosed)보다 먼저 남긴다. 표시를 남기다 실패해도 창은 닫힌다.
        var close = Regex.Match(modal, @"private async Task Close\(\)\s*\{(.*?)\n    \}", RegexOptions.Singleline).Groups[1].Value;
        var write = close.IndexOf("DailyBriefingRule.DismissedKey(", StringComparison.Ordinal);
        var closed = close.IndexOf("OnClosed.InvokeAsync()", StringComparison.Ordinal);
        Assert.True(write >= 0 && write < closed, "닫을 때 표시를 남기지 않는다");
        Assert.Single(Regex.Matches(modal, @"OnClosed\.InvokeAsync\(\)"));
        Assert.Single(Regex.Matches(modal, "hitpanStorage_set"));

        Assert.Contains("DailyBriefingRule.DismissedKey(", WebSource("Pages", "Dashboard.razor"));
    }

    // ── 화면 아래 오류 띠 ──

    private sealed class Deny : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("{}") });
    }

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, Exception? Ex)> Lines { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Lines.Add((logLevel, exception));
    }

    [Fact(DisplayName = "G-TB-5 반품 목록을 권한 없이 부르면 빈 목록 · 경고 기록 1줄(띠를 켜는 길은 G-TB-6 이 본다)")]
    public async Task G_TB_5_반품_목록_권한_없음()
    {
        var log = new ListLogger<DeliveryService>();
        using var http = new HttpClient(new Deny()) { BaseAddress = new Uri("http://gate.invalid/") };

        Assert.Empty(await new DeliveryService(http, log).GetPurchaseReturnListAsync());

        var line = Assert.Single(log.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.IsType<HttpRequestException>(line.Ex);
    }

    [Fact(DisplayName = "G-TB-6 (글자) 실측에서 띠를 켠 자리에 Console.Error 가 없다")]
    public void G_TB_6_띠를_켜던_줄()
    {
        foreach (var file in new[]
                 {
                     WebSource("Pages", "Purchase", "ReturnStatusPage.razor"),
                     WebSource("Pages", "Purchase", "PurchaseStatusPage.razor"),
                     WebSource("Components", "Common", "CsReplyBadge.razor"),
                     WebSource("Components", "Common", "DailyBriefingModal.razor"),
                     WebSource("Services", "DeliveryService.cs"),
                 })
            Assert.DoesNotContain("Console.Error", file);

        // 사이드바는 고른 두 자리만 본다(나머지는 이번 범위 밖 · PL-057).
        var sidebar = WebSource("Layout", "Sidebar.razor");
        foreach (var name in new[] { "LoadCsUnreadAsync", "LoadAppVersionAsync" })
        {
            var body = Regex.Match(sidebar, $@"private async Task {name}\(\)\s*\{{(.*?)\n    \}}", RegexOptions.Singleline).Groups[1].Value;
            Assert.Contains("Logger.LogWarning(", body);
            Assert.DoesNotContain("Console.Error", body);
        }
    }

    [Fact(DisplayName = "G-TB-7 (글자) 오류 띠에 글자색이 있다 — 없으면 테마의 흰 글자가 연노랑 바탕에 얹힌다")]
    public void G_TB_7_띠_글자색()
    {
        var band = Regex.Match(WebSource("wwwroot", "css", "app.css"), @"#blazor-error-ui \{(.*?)\}", RegexOptions.Singleline).Groups[1].Value;
        Assert.Matches(@"(?m)^\s*color:\s*#1f2937;", band);
    }
}
