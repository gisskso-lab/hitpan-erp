using System.Data;
using System.Text.Json;
using System.Text.RegularExpressions;
using HitPan.API.Controllers;
using HitPan.Application.DTOs.Auth;
using HitPan.Application.Interfaces;
using HitPan.Contracts.Legal;
using HitPan.Web.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 약관 문(DF-E-323-⑷ · DC-753)과 동의 저장 — DB 없이 재는 몫. DB 몫은 <see cref="TermsConsentGateDbTests"/>.
/// </summary>
/// <remarks>
/// G-TG-1 ~ 6 · 8 은 제품 함수를 실제로 부른다. G-TG-7 · 9 는 글자 대조다 — 본 화면이 정말 한 번도 안 그려지는지는
/// CI 화면 장면 K35-S3-12(terms-gate · terms-gate-open · terms-logout · terms-save-fail)가 맡는다.
/// </remarks>
public sealed class TermsConsentGateTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Text, Exception? Ex)> Lines { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Lines.Add((logLevel, formatter(state, exception), exception));
    }

    private static TermsConsentController Controller(IDbConnection db, ITermsConsentService terms, ILogger<TermsConsentController> log)
    {
        var http = new DefaultHttpContext();
        http.Items["TenantId"] = "GATE-TG-TENANT";
        http.Items["UserId"] = "GATE-TG-USER";
        return new TermsConsentController(db, terms, log) { ControllerContext = new ControllerContext { HttpContext = http } };
    }

    private static TermsConsentRequest AllAgreed() => new()
    {
        AgreeService = true, AgreePrivacy = true, AgreeSubscription = true, AgreeDataOwnership = true,
    };

    // ── 문 판정 ──

    [Theory(DisplayName = "G-TG-1 미동의일 때만 막고, 동의함 · 확인 못 함은 연다")]
    [InlineData(true, false, TermsGateState.Open)]
    [InlineData(false, false, TermsGateState.Blocked)]
    [InlineData(false, true, TermsGateState.Open)]
    public void G_TG_1_세_갈래(bool agreed, bool failed, TermsGateState want)
    {
        Assert.Equal(want, TermsGateRule.Decide(new TermsGateAnswer { HasAgreed = agreed, CheckFailed = failed }));
        Assert.Equal(TermsGateState.Open, TermsGateRule.Decide(null));
    }

    [Fact(DisplayName = "G-TG-2 답이 상한을 넘기면 확인 못 함으로 연다(취소를 안 듣는 호출이어도) · 상한 5초")]
    public async Task G_TG_2_기다림_상한()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), TermsGateRule.WaitLimit);

        var never = new TaskCompletionSource<TermsGateAnswer?>();
        var unknown = new List<Exception?>();
        var asked = TermsGateRule.AskAsync(() => never.Task, TimeSpan.FromMilliseconds(50), unknown.Add);

        Assert.Same(asked, await Task.WhenAny(asked, Task.Delay(TimeSpan.FromSeconds(20))));
        Assert.Equal(TermsGateState.Open, await asked);
        Assert.Null(Assert.Single(unknown));
    }

    [Fact(DisplayName = "G-TG-3 묻는 호출이 던지면 까닭을 남기고 연다 · 제때 온 답은 그대로 판정")]
    public async Task G_TG_3_던짐과_제때_온_답()
    {
        var unknown = new List<Exception?>();
        var boom = new HttpRequestException("gate");
        Assert.Equal(TermsGateState.Open, await TermsGateRule.AskAsync(() => throw boom, TermsGateRule.WaitLimit, unknown.Add));
        Assert.Equal(TermsGateState.Open,
            await TermsGateRule.AskAsync(() => Task.FromException<TermsGateAnswer?>(boom), TermsGateRule.WaitLimit, unknown.Add));
        Assert.Equal(new Exception?[] { boom, boom }, unknown);

        Assert.Equal(TermsGateState.Blocked,
            await TermsGateRule.AskAsync(() => Task.FromResult<TermsGateAnswer?>(new TermsGateAnswer()), TermsGateRule.WaitLimit, unknown.Add));
        Assert.Equal(2, unknown.Count);
    }

    // ── 상태 조회 ──

    [Fact(DisplayName = "G-TG-4 동의 기록을 못 읽으면 「확인 못 함」으로 답하고 경고를 남긴다 → 화면 형으로 읽으면 문이 열린다")]
    public async Task G_TG_4_상태_조회_실패()
    {
        var terms = new Mock<ITermsConsentService>();
        terms.Setup(t => t.GetStatusAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("gate"));
        var log = new ListLogger<TermsConsentController>();

        var ok = Assert.IsType<OkObjectResult>(await Controller(Mock.Of<IDbConnection>(), terms.Object, log).GetStatus(default));

        var seen = JsonSerializer.Deserialize<TermsGateAnswer>(JsonSerializer.Serialize(ok.Value, Web), Web)!;
        Assert.True(seen.CheckFailed);
        Assert.False(seen.HasAgreed); // 업데이트 전에 열어 둔 옛 화면이 읽는 칸 — 못 읽은 것을 「동의함」으로 바꾸지 않는다
        Assert.Equal(TermsGateState.Open, TermsGateRule.Decide(seen));
        var line = Assert.Single(log.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.NotNull(line.Ex);
    }

    // ── 동의 저장 ──

    [Theory(DisplayName = "G-TG-5 저장이 안 되면 500 · 고객이 읽는 문장 · 경고 1줄 (연결이 안 열림 / 넣기 실패)")]
    [InlineData(ConnectionState.Closed)]
    [InlineData(ConnectionState.Open)]
    public async Task G_TG_5_저장_실패는_실패로(ConnectionState state)
    {
        var db = new Mock<IDbConnection>();
        db.SetupGet(d => d.State).Returns(state);
        db.Setup(d => d.Open()).Throws(new InvalidOperationException("gate-open"));
        db.Setup(d => d.CreateCommand()).Throws(new InvalidOperationException("gate-insert"));
        var log = new ListLogger<TermsConsentController>();

        var res = Assert.IsAssignableFrom<ObjectResult>(
            await Controller(db.Object, Mock.Of<ITermsConsentService>(), log).Agree(AllAgreed(), default));

        Assert.Equal(StatusCodes.Status500InternalServerError, res.StatusCode);
        // 화면이 보이는 글 = 서버가 준 문장 그대로
        var shown = TermsGateRule.SaveFailureText(JsonSerializer.Serialize(res.Value, Web), 500);
        Assert.Equal(TermsConsentController.SaveFailedMessage, shown);
        Assert.DoesNotContain("gate-", JsonSerializer.Serialize(res.Value, Web)); // 안쪽 오류 글이 고객에게 안 나간다
        var line = Assert.Single(log.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.NotNull(line.Ex);
        Assert.Contains("GATE-TG-USER", line.Text);
    }

    [Theory(DisplayName = "G-TG-6 저장 실패 글에 개발 흔적이 없다(서버 문장 · 빈 답 · 중간 연결의 웹 문서 · 모르는 꼴)")]
    [InlineData("{\"message\":\"잠시 후 다시 눌러 주세요.\"}", 500, "잠시 후 다시 눌러 주세요.")]
    [InlineData("", 502, "서버 오류 (502)")]
    [InlineData("\n<!DOCTYPE html><html><title>502 Bad Gateway</title></html>", 502, TermsGateRule.SaveNotConnectedText)]
    [InlineData("{\"code\":1}", 500, "요청을 처리하지 못했습니다. (500)")]
    public void G_TG_6_실패_글(string body, int status, string want)
        => Assert.Equal(want, TermsGateRule.SaveFailureText(body, status));

    // ── 본 화면이 열린 뒤의 서버 거절 ──

    [Theory(DisplayName = "G-TG-8 약관 미동의 403 만 약관 거절로 본다 — 권한 없음 · 기기 · 회사 서버 · 빈 답 · JSON 아닌 답은 전과 같다")]
    [InlineData("{\"error\":\"forbidden_terms_consent\",\"required_version\":\"" + RequiredTerms.Version + "\",\"redirect\":\"/terms\"}", true)]
    [InlineData("{\"error\":\"forbidden\",\"message\":\"이 기능에 접근할 권한이 없습니다.\"}", false)]
    [InlineData("{\"error\":\"forbidden_device_auth\"}", false)]
    [InlineData("{\"error\":\"main_pc_only\"}", false)]
    [InlineData("{\"message\":\"forbidden_terms_consent\"}", false)]
    [InlineData("{\"error\":403}", false)]
    [InlineData("[\"forbidden_terms_consent\"]", false)]
    [InlineData("<html>403 Forbidden</html>", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void G_TG_8_약관_거절만_가른다(string? body, bool want)
        => Assert.Equal(want, TermsDeniedSignal.IsDenied(body));

    [Fact(DisplayName = "G-TG-8b 듣는 문이 있을 때만 알림을 가져간다 — 없으면(약관 · 로그인 화면) 평소 403 안내로 남는다")]
    public void G_TG_8b_문이_없으면_보내지_않는다()
    {
        var heard = 0;
        void Listen() => heard++;

        Assert.False(TermsDeniedSignal.Raise());
        TermsDeniedSignal.Denied += Listen;
        try
        {
            Assert.True(TermsDeniedSignal.Raise());
        }
        finally
        {
            TermsDeniedSignal.Denied -= Listen;
        }

        Assert.False(TermsDeniedSignal.Raise());
        Assert.Equal(1, heard);
    }

    // ── 이음새(글자) ──

    private static string WebSource(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Join(dir.FullName, "HitPan.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var raw = File.ReadAllText(Path.Join([dir!.FullName, "HitPan.Web", .. parts]));
        raw = Regex.Replace(raw, @"@\*.*?\*@", " ", RegexOptions.Singleline);
        return string.Join('\n', raw.Split('\n').Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));
    }

    [Fact(DisplayName = "G-TG-7 (글자) 본 화면 틀과 메신저 창이 약관 문 안에 있고, 문과 약관 화면이 같은 주소를 읽는다")]
    public void G_TG_7_문이_감싸는_자리()
    {
        foreach (var (file, inner) in new[]
                 {
                     (WebSource("Layout", "MainLayout.razor"), "<div class=\"hitpan-shell\">"),
                     (WebSource("Pages", "HR", "ChatWindowPage.razor"), "<ChatPage "),
                 })
        {
            var open = file.IndexOf("<TermsConsentGate>", StringComparison.Ordinal);
            var close = file.IndexOf("</TermsConsentGate>", StringComparison.Ordinal);
            var at = file.IndexOf(inner, StringComparison.Ordinal);
            Assert.True(open >= 0 && open < at && at < close, $"{inner} 가 약관 문 밖에 있다");
            Assert.DoesNotContain("<TermsConsentBanner", file); // 같은 것을 두 번 묻지 않는다
        }

        const string address = "\"api/auth/terms/status\"";
        Assert.Contains(address, WebSource("Components", "Common", "TermsConsentGate.razor"));
        Assert.Contains(address, WebSource("Pages", "Terms.razor"));
    }

    [Fact(DisplayName = "G-TG-9 (글자) 서버의 약관 거절은 공통 응답 처리 한 곳에서 알리고 약관 문만 듣는다 · 약관 화면에 로그아웃이 있고 안쪽 오류 글이 없다")]
    public void G_TG_9_거절과_로그아웃_이음새()
    {
        var handler = WebSource("Services", "HitPanApiAuthHandler.cs");
        var terms = handler.IndexOf("IsTermsDeniedAsync(response).ConfigureAwait(false) && TermsDeniedSignal.Raise()", StringComparison.Ordinal);
        var plain = handler.IndexOf("await ForbiddenReasonAsync(response)", StringComparison.Ordinal);
        Assert.True(terms >= 0 && terms < plain, "약관 거절을 평소 403 안내보다 먼저 가르지 않는다");

        var gate = WebSource("Components", "Common", "TermsConsentGate.razor");
        Assert.Contains("TermsDeniedSignal.Denied += OnDenied", gate);
        Assert.Contains("TermsDeniedSignal.Denied -= OnDenied", gate);

        var page = WebSource("Pages", "Terms.razor");
        Assert.DoesNotContain("TermsDeniedSignal", page); // 약관 화면에서는 다시 보내지 않는다
        Assert.Contains("OnClick=\"LogoutAsync\"", page);
        Assert.Contains("await AuthService.LogoutAsync()", page);
        Assert.Contains("NavigateTo(\"/login\", forceLoad: true)", page);
        Assert.Contains("if (status?.HasAgreed == true && !_busy)", page); // 늦게 온 상태 답이 로그아웃을 되돌리지 않는다
        Assert.DoesNotContain("ex.Message", page);
    }
}
