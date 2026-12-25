using System.Reflection;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.HtmlRendering.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace HitPan.Tests.Integrity;

/// <summary>
/// DF-B-003-⑺ (20261225작5) — 백오피스 첫 로그인이 「보안 세션이 만료되었습니다」로 튕기지 않게,
/// 로그인으로 가는 고리가 <b>문서를 새로 받는</b> 모양인지 잰다.
///
/// <para>증상: 첫 화면 <c>/</c> 에서 화면만 바꿔 로그인으로 가면 폼에 위조 방지 칸이 그려지지 않는다(첫 제출 도달 0/5).
/// Blazor 는 <c>target</c> 이 비었거나 <c>_self</c> 인 고리만 가로채고, <c>_top</c> 이면 브라우저가 문서를 새로 받는다.</para>
///
/// <para>재는 방법: 빌드된 백오피스 화면(HitPan.Backoffice.dll)을 <b>실제로 그려</b> 나온 HTML 을 본다.
/// 소스 글자를 읽지 않으므로 단추 부품(MudButton)이 값을 버리면 그것도 빨강이다.</para>
///
/// <para>대리점 신청 화면의 두 고리는 고치기 전에도 증상이 없었다(그 화면 폼이 칸을 이미 가져온다).
/// 길을 한 모양으로 맞춘 예방 고침이라, 그 두 칸은 <b>증상 재현이 아니라 모양 확인</b>이다.</para>
///
/// <para>한계: 여기에는 브라우저가 없다. 「누르면 정말 문서를 새로 받고 첫 제출이 판정에 닿는다」는
/// 화면 재기(개발명세서 §4)가 본 것이고, 이 시험은 그 동작을 정하는 고리 모양까지만 본다.</para>
/// </summary>
public sealed class BackofficeFirstLoginLinkGateTests
{
#if DEBUG
    private const string BuildConfig = "Debug";
#else
    private const string BuildConfig = "Release";
#endif
    private const string LoginPath = "/backoffice/login";
    private const string ApplyPage = "HitPan.Backoffice.Components.Pages.Auth.ResellerApplyPage";

    [Theory(DisplayName = "DF-B-003-⑺ 로그인으로 가는 고리는 문서를 새로 받는다")]
    [InlineData("HitPan.Backoffice.Components.Pages.Index", false)]   // 첫 화면 [로그인] — 증상이 난 길
    [InlineData(ApplyPage, false)]                                     // 신청 「취소하고 로그인 화면으로」 — 모양 확인
    [InlineData(ApplyPage, true)]                                      // 신청 끝 「로그인 화면으로 돌아가기」 — 모양 확인
    public async Task 로그인으로_가는_고리는_문서를_새로_받는다(string page, bool submitted)
    {
        var html = await RenderAsync(page, submitted);

        var links = Regex.Matches(html, "<a\\b[^>]*>")
            .Select(m => m.Value)
            .Where(a => Attr(a, "href") == LoginPath)
            .ToList();

        var link = Assert.Single(links); // 고리를 못 찾으면 통과가 아니라 빨강
        Assert.True(Attr(link, "target") == "_top",
            $"화면만 바꿔 로그인으로 가는 고리다(문서를 새로 받지 않는다): {link}");
    }

    /// <summary>
    /// DF-B-133-⑷ (20261225 CTO 판정 PR #1464 §4) — 로그인한 채 <c>/</c> 를 열면 화면이 뜬 뒤에 한 번만 옮겨 간다.
    /// ⓐ 서버가 먼저 그린 뒤에는 이동 부름 0 ⓑ 화면이 뜬 뒤 아는 계정 종류만 제 주소로 한 번
    /// ⓒ 문서를 새로 받고 뒤로 가기에 남기지 않는다. 브라우저는 없다 — 실제 뒤로 가기는 화면 재기가 본다.
    /// </summary>
    [Theory(DisplayName = "DF-B-133-⑷ 첫 화면은 화면이 뜬 뒤에만 계정에 맞는 곳으로 옮긴다")]
    [InlineData(true, "platform_admin", "/admin/tenants")]
    [InlineData(true, "platform_owner", "/admin/tenants")]
    [InlineData(true, "reseller_admin", "/reseller/customers")]
    [InlineData(true, "reseller", "/reseller/customers")]
    [InlineData(true, "mystery", null)]   // 모르는 값 — 아무 데로도 안 보냄
    [InlineData(true, null, null)]        // 계정 종류 값 없음
    [InlineData(false, null, null)]       // 로그인 안 함
    public async Task 첫_화면은_화면이_뜬_뒤에만_옮긴다(bool signedIn, string? accountType, string? to)
    {
        var nav = new RecordingNavigation();
        AuthenticationStateProvider auth = signedIn ? new SignedIn(accountType) : new SignedOut();
        var shown = false;

        await RenderAsync("HitPan.Backoffice.Components.Pages.Index", false, nav, auth, async page =>
        {
            Assert.Empty(nav.Calls); // ⓐ 서버가 먼저 그리는 단계

            var handler = Assert.IsAssignableFrom<IHandleAfterRender>(page);
            await handler.OnAfterRenderAsync(); // 화면이 뜬 뒤
            await handler.OnAfterRenderAsync(); // 다시 그려져도 또 옮기지 않는다
            shown = true;
        });

        Assert.True(shown); // 뜬 뒤 단계를 안 거치고 초록이 되지 않게
        if (to is null)
        {
            Assert.Empty(nav.Calls);
            return;
        }

        var (uri, options) = Assert.Single(nav.Calls); // ⓑ
        Assert.Equal(to, uri);
        Assert.True(options.ForceLoad, "도착 화면의 문서를 새로 받지 않는다"); // ⓒ
        Assert.True(options.ReplaceHistoryEntry, "뒤로 가기에 첫 화면이 남는다");
    }

    [Fact(DisplayName = "DF-B-122-⑷ 본사 메뉴는 여섯 줄이고 순서까지 같다")]
    public async Task 본사_메뉴는_여섯_줄이다()
    {
        var html = await RenderAsync("HitPan.Backoffice.Components.Layout.BackofficeSidebar", false,
            auth: new SignedIn("platform_admin"));

        var hrefs = Regex.Matches(html, "<a\\b[^>]*>").Select(m => Attr(m.Value, "href")).ToArray();

        Assert.Equal(new[]
        {
            "/admin/tenants",   // 고객 목록
            "/admin/signups",   // 고객 신청
            "/admin/cs",        // 고객A/S창구
            "/admin/cs/notice", // 히트판공지 전송
            "/admin/kb",        // 고객지원처리조회
            "/admin/pricing",   // 요금제
        }, hrefs);
    }

    private static string? Attr(string tag, string name)
    {
        var m = Regex.Match(tag, $"\\s{name}=\"([^\"]*)\"");
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <param name="typeName">그릴 화면</param>
    /// <param name="submitted">신청 끝 상태로 세울지</param>
    /// <param name="nav">비우면 이동을 받지 않는 고정 주소</param>
    /// <param name="auth">비우면 로그인 안 한 상태</param>
    /// <param name="afterStaticRender">서버가 먼저 그린 뒤 그 화면을 받아 이어서 잴 것</param>
    private static async Task<string> RenderAsync(string typeName, bool submitted,
        NavigationManager? nav = null, AuthenticationStateProvider? auth = null, Func<IComponent, Task>? afterStaticRender = null)
    {
        var dll = Path.Combine(RepoRoot(), "src", "HitPan.Backoffice", "bin", BuildConfig, "net8.0", "HitPan.Backoffice.dll");
        Assert.True(File.Exists(dll), $"백오피스 빌드 산출물이 없다: {dll}");
        var type = Assembly.LoadFrom(dll).GetType(typeName, throwOnError: true)!;

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpClient();
        services.AddSingleton<NavigationManager, FixedNavigation>();
        services.AddSingleton<IJSRuntime, NoJs>();
        // 첫 화면은 로그인 상태를 읽어 로그인한 계정을 옮긴다(DF-B-133-⑷). 여기서 재는 것은 로그인 안 한 사람이 보는 고리다.
        services.AddSingleton<AuthenticationStateProvider, SignedOut>();
        if (nav is not null) services.AddSingleton(nav);   // 뒤에 등록한 것이 이긴다
        if (auth is not null) services.AddSingleton(auth);
        // 메뉴가 쓰는 안 읽은 CS 숫자 서비스 — 여기서는 주소가 없어 바깥을 부르지 못하고 숫자 없이 그려진다.
        services.AddScoped(type.Assembly.GetType("HitPan.Backoffice.Services.CsCountsService", throwOnError: true)!);
        var activator = new Activator(type, submitted);
        services.AddSingleton<IComponentActivator>(activator);
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new ScreenRenderer(provider);

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var root = renderer.BeginRenderingComponent(type, ParameterView.Empty);
            await root.QuiescenceTask;
            using var writer = new StringWriter();
            root.WriteHtmlTo(writer);
            if (afterStaticRender is not null)
            {
                Assert.NotNull(activator.Page);
                await afterStaticRender(activator.Page);
            }
            return writer.ToString();
        });
    }

    private static string RepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "src", "HitPan.sln")))
                return d.FullName;
        throw new InvalidOperationException("레포 뿌리를 못 찾았다: " + AppContext.BaseDirectory);
    }

    /// <summary>@rendermode 가 붙은 화면도 그 자리에서 그린다(기본 렌더러는 거절한다).</summary>
    private sealed class ScreenRenderer(IServiceProvider services)
        : StaticHtmlRenderer(services, services.GetRequiredService<ILoggerFactory>())
    {
        protected override IComponent ResolveComponentForRenderMode(
            Type componentType, int? parentComponentId, IComponentActivator componentActivator, IComponentRenderMode renderMode)
            => componentActivator.CreateInstance(componentType);
    }

    /// <summary>신청 끝 화면은 서버 접수 뒤에만 나온다 — 그 상태로 세워 그린다.</summary>
    private sealed class Activator(Type page, bool submitted) : IComponentActivator
    {
        /// <summary>그려진 그 화면 — 뜬 뒤 단계를 이어서 부를 때 쓴다.</summary>
        public IComponent? Page { get; private set; }

        public IComponent CreateInstance(Type componentType)
        {
            var c = (IComponent)System.Activator.CreateInstance(componentType)!;
            if (componentType == page) Page = c;
            if (submitted && componentType == page)
            {
                var field = page.GetField("_submitted", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.NotNull(field); // 이름이 바뀌면 조용히 다른 화면을 재지 않고 빨강
                field.SetValue(c, true);
            }
            return c;
        }
    }

    private sealed class FixedNavigation : NavigationManager
    {
        public FixedNavigation() => Initialize("http://localhost/", "http://localhost/");
    }

    /// <summary>로그인 안 한 상태 — 인증 방식이 없는 신원이라 IsAuthenticated 가 false 다.</summary>
    private sealed class SignedOut : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync()
            => Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())));
    }

    /// <summary>로그인한 상태 — 계정 종류 값만 바꿔 가며 세운다(null 이면 그 값이 아예 없음).</summary>
    private sealed class SignedIn(string? accountType) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync()
            => Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(
                accountType is null ? [] : [new Claim("account_type", accountType)], "test"))));
    }

    /// <summary>이동을 부른 횟수 · 주소 · 방식을 적어 둔다.</summary>
    private sealed class RecordingNavigation : NavigationManager
    {
        public List<(string Uri, NavigationOptions Options)> Calls { get; } = [];
        public RecordingNavigation() => Initialize("http://localhost/", "http://localhost/");
        protected override void NavigateToCore(string uri, NavigationOptions options) => Calls.Add((uri, options));
    }

    private sealed class NoJs : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => default;
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => default;
    }
}
