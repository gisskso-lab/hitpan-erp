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
/// G-TB-2 · 3 · 5 · 8 · 9 는 제품 함수를 실제로 부른다. 나머지는 글자 대조다(「(글자)」) — 화면에 뜨는지는 재실측이 본다.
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

    [Fact(DisplayName = "G-TB-1 (글자) 약관 화면에 내부 조항 글자가 없고, 필수 네 항목은 그대로이며, 화면 시험 장치가 같은 항목 이름을 쓴다")]
    public void G_TB_1_약관_화면_글()
    {
        var page = WebSource("Pages", "Terms.razor");
        Assert.DoesNotContain("헌법", page);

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

        // 남기는 쪽과 읽는 쪽이 같은 사람 · 같은 날짜 기준을 넘겨야 한다. 한쪽만 어긋나면 닫아도 다시 뜬다.
        Assert.Contains("private DateTime _shownDay = DateTime.Today;", modal);
        Assert.Matches(@"_shownDay = DateTime\.Today;\s*\n", Regex.Replace(modal, @"private DateTime _shownDay[^\n]*\n", " "));
        Assert.Contains("\"hitpanStorage_set\", DailyBriefingRule.DismissedKey(auth.User, _shownDay), \"1\")", close);
        Assert.Matches(@"var auth = await AuthProvider\.GetAuthenticationStateAsync\(\);", close);
        Assert.Matches(
            @"var key = DailyBriefingRule\.DismissedKey\(\(await AuthState\.GetAuthenticationStateAsync\(\)\)\.User, DateTime\.Today\);\s*var dismissed = await JS\.InvokeAsync<string\?>\(""hitpanStorage_get"", key\);",
            WebSource("Pages", "Dashboard.razor"));
    }

    // ── 화면 아래 오류 띠 ──

    /// <summary>정한 답 하나만 돌려주는 가짜 서버. 상태가 없으면 연결 끊김이다.</summary>
    private sealed class Reply(HttpStatusCode? status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => status is { } code
                ? Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") })
                : throw new HttpRequestException("Failed to fetch");
    }

    /// <summary>반품 자료를 받는 두 길을 제품 함수로 부른다. 돌려주는 값 = (받았나, 화면이 알려야 하나, 건수, 기록).</summary>
    private static async Task<(bool Ok, bool ShowFailure, int Count, List<(LogLevel Level, Exception? Ex)> Lines)> LoadReturns(
        string which, HttpStatusCode? status, string body)
    {
        var log = new ListLogger<DeliveryService>();
        using var http = new HttpClient(new Reply(status, body)) { BaseAddress = new Uri("http://gate.invalid/") };
        var svc = new DeliveryService(http, log);
        if (which == "목록")
        {
            var list = await svc.GetPurchaseReturnListAsync();
            return (list.Ok, list.ShowFailure, list.Data.Count, log.Lines);
        }
        var report = await svc.GetReturnReportAsync("api/reports/returns?view=period");
        return (report.Ok, report.ShowFailure, report.Data.Count, log.Lines);
    }

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, Exception? Ex)> Lines { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Lines.Add((logLevel, exception));
    }

    [Theory(DisplayName = "G-TB-5 반품 자료를 권한 없이 부르면 빈 자료 · 경고 기록 1줄 · 화면은 다시 알리지 않는다(공통 안내가 이미 뜬다)")]
    [InlineData("목록")]
    [InlineData("집계")]
    public async Task G_TB_5_반품_권한_없음(string which)
    {
        var got = await LoadReturns(which, HttpStatusCode.Forbidden, "{}");

        Assert.False(got.Ok);
        Assert.False(got.ShowFailure);
        Assert.Equal(0, got.Count);
        var line = Assert.Single(got.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.IsType<HttpRequestException>(line.Ex);
    }

    [Theory(DisplayName = "G-TB-8 반품 자료를 못 받으면 화면이 알릴 실패로 답하고 경고 기록 1줄 — 0건으로 답하지 않는다")]
    [InlineData("목록", 500, "{}")]
    [InlineData("목록", 502, "")]
    [InlineData("목록", 0, "")] // 연결 끊김
    [InlineData("목록", 200, "<!DOCTYPE html>")] // 주소를 못 찾으면 화면 첫 장이 200 으로 온다
    [InlineData("집계", 500, "{}")]
    [InlineData("집계", 502, "")]
    [InlineData("집계", 0, "")]
    [InlineData("집계", 200, "<!DOCTYPE html>")]
    public async Task G_TB_8_반품_못_받음(string which, int status, string body)
    {
        var got = await LoadReturns(which, status == 0 ? null : (HttpStatusCode)status, body);

        Assert.False(got.Ok);
        Assert.True(got.ShowFailure, $"{which} {status}: 실패를 알리지 않는다 — 화면이 「조회된 반품이 없습니다」로 그린다");
        Assert.Equal(0, got.Count);
        Assert.Equal(LogLevel.Warning, Assert.Single(got.Lines).Level);
    }

    [Theory(DisplayName = "G-TB-9 진짜 0건과 받은 자료는 실패가 아니다")]
    [InlineData("목록", "[]", 0)]
    [InlineData("집계", "[]", 0)]
    [InlineData("목록", "[{\"returnNo\":\"매반-1\"}]", 1)]
    [InlineData("집계", "[{\"label\":\"2026-12-25\",\"count\":1}]", 1)]
    public async Task G_TB_9_반품_받음(string which, string body, int count)
    {
        var got = await LoadReturns(which, HttpStatusCode.OK, body);

        Assert.True(got.Ok);
        Assert.False(got.ShowFailure);
        Assert.Equal(count, got.Count);
        Assert.Empty(got.Lines);
    }

    [Fact(DisplayName = "G-TB-10 (글자) 반품 세 화면이 실패 표시를 받아 「불러오지 못했습니다」와 [다시 시도]를 그린다")]
    public void G_TB_10_반품_화면_배선()
    {
        var status = WebSource("Pages", "Purchase", "ReturnStatusPage.razor");
        var list = WebSource("Components", "Purchase", "PurchaseReturnList.razor");
        var mobile = WebSource("Pages", "Mobile", "MobileReturnPage.razor");
        foreach (var (page, retry) in new[] { (status, "SearchAsync"), (list, "LoadAsync"), (mobile, "LoadAsync") })
            Assert.Matches(
                $@"@if \(_loadFailed\)\s*\{{\s*<(HitPan\.Web\.Components\.Common\.)?LoadFailedState Title=""@DeliveryService\.ReturnLoadFailedTitle""\s+Subtitle=""@DeliveryService\.ReturnLoadFailedHint""\s+Retrying=""@_loading""\s+OnRetry=""{retry}"" />\s*\}}\s*else",
                page);

        Assert.Contains("_loadFailed = docs.ShowFailure;", status);
        Assert.Contains("_loadFailed = report.ShowFailure;", status);
        Assert.Equal(2, Regex.Count(status, @"if \(BlockExportWhenNotLoaded\(\)\) return;")); // 엑셀 · 인쇄
        Assert.Contains("_loadFailed = loaded.ShowFailure;", WebSource("Components", "Purchase", "PurchaseReturnList.razor.cs"));
        Assert.Contains("_loadFailed = loaded.ShowFailure;", mobile);
    }

    [Fact(DisplayName = "G-TB-6 (글자) 실측에서 띠를 켠 자리에 Console.Error 가 없고, 잡은 오류는 모두 경고로 남긴다")]
    public void G_TB_6_띠를_켜던_줄()
    {
        Assert.DoesNotContain("Console.Error", WebSource("Services", "DeliveryService.cs"));
        Assert.DoesNotContain("Console.Error", WebSource("Pages", "Purchase", "ReturnStatusPage.razor")); // 기록은 서비스가 남긴다(G-TB-5 · 8)
        foreach (var (name, catches) in new[]
                 {
                     ("Pages/Purchase/PurchaseStatusPage.razor", 1),
                     ("Components/Common/CsReplyBadge.razor", 1),
                     ("Components/Common/DailyBriefingModal.razor", 2),
                 })
        {
            var file = WebSource(name.Split('/'));
            Assert.DoesNotContain("Console.Error", file);
            // 띠를 끄려고 기록까지 지우면 까닭을 알 길이 없다(#15).
            Assert.Equal(catches, Regex.Count(file, @"\bcatch\b"));
            Assert.Equal(catches, Regex.Count(file, @"catch \(Exception (\w+)\)\s*\{\s*Logger\.LogWarning\(\1, "));
        }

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
