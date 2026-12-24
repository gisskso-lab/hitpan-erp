using System.Collections.Concurrent;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using HitPan.Landing.Components.Pages.Landing;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 가입 화면이 고객을 어느 주소에 남기는가 (DF-L-004-⑸ · 작업리뷰서 V-1 · V-2).
///
/// <para>글자가 아니라 동작: 랜딩의 실물 <see cref="SignupPage"/> 를 그리고 양식의 제출 신호를 보낸 뒤 주소를 본다.
/// 운영과 같은 꼴이다 — 랜딩은 화면마다 따로 살아 있고 안쪽 라우터가 없어서, 주소가 바뀌어도 새 화면이 올 때까지
/// 가입 화면이 살아서 바뀐 주소를 받는다. 대역은 본사 응답 · 주소 이동 · 브라우저 호출 셋뿐이다.</para>
///
/// <para>DB 가 필요 없다. 양식 칸은 시험이 직접 채운다(칸마다의 확인 단추는 이 시험의 대상이 아니다).</para>
/// </summary>
public sealed class SignupPlanRedirectGateTests
{
    private const string Verify = "signup/verify";
    private const string Pricing = "pricing";

    [Theory(DisplayName = "G-SPR-1 가입이 접수된 고객은 인증 안내에 남는다 — 기본 요금제를 팔지 않는 판 포함")]
    [InlineData("/signup?plan=PRO", "PRO", "PRO")]                       // 운영 꼴: 기본 요금제(basic) 없음
    [InlineData("/landing/signup?plan=PRO", "PRO", "PRO")]               // 가입 화면의 다른 주소
    [InlineData("/signup?plan=pro", "basic,pro", "pro")]                 // 대조군: 기본 요금제를 파는 판
    [InlineData("/signup", "basic,pro", "basic")]                        // 대조군: 고르지 않고 들어온 고객
    public async Task 접수된_고객은_인증_안내에_남는다(string entry, string sold, string sentPlan)
    {
        await using var page = await SignupHost.OpenAsync(entry, sold);
        Assert.Empty(page.Moves);                       // 들어올 때는 돌려보내지 않았다

        await page.SubmitAsync();

        Assert.Equal(new[] { sentPlan }, page.SentPlans);   // 접수까지 실제로 갔다
        Assert.Equal(new[] { Verify }, page.Moves);         // 그 뒤 인증 안내로 한 번만 옮겼다
        Assert.Equal(1, page.PriceReads);                   // 옮겨 간 뒤 요금제를 다시 판정하지 않았다
    }

    [Theory(DisplayName = "G-SPR-2 고를 수 없는 요금제로 들어오면 요금제 화면으로 보낸다")]
    [InlineData("/signup?plan=zzz", "PRO")]                              // 요금표에 없음
    [InlineData("/signup", "PRO")]                                       // 고르지 않음 + 기본 요금제를 팔지 않음
    [InlineData("/landing/signup?plan=zzz", "PRO")]
    [InlineData("/signup?plan=enterprise", "PRO,enterprise")]            // 서비스 준비중
    [InlineData("/signup?plan=ENTERPRICE", "PRO,ENTERPRICE")]            // 서비스 준비중 — 운영 요금표의 철자
    public async Task 고를_수_없으면_요금제_화면으로_보낸다(string entry, string sold)
    {
        await using var page = await SignupHost.OpenAsync(entry, sold);
        Assert.Equal(new[] { Pricing }, page.Moves);
    }

    [Fact(DisplayName = "G-SPR-3 요금표를 기다리는 사이 다른 화면으로 나간 고객은 끌어오지 않는다 (대조군 = 남아 있으면 보낸다)")]
    public async Task 기다리는_사이_나간_고객은_끌어오지_않는다()
    {
        await using (var left = await SignupHost.OpenAsync("/signup?plan=zzz", "PRO", holdPrices: true))
        {
            await left.LeaveAsync("/");
            await left.ReleasePricesAsync();
            Assert.Equal(new[] { "" }, left.Moves);
        }

        await using var stayed = await SignupHost.OpenAsync("/signup?plan=zzz", "PRO", holdPrices: true);
        await stayed.ReleasePricesAsync();
        Assert.Equal(new[] { Pricing }, stayed.Moves);
    }

    [Fact(DisplayName = "G-SPR-4 요금제 화면 — 준비중 카드는 안 눌리는 「서비스 준비중」 단추이고 가입 링크가 없다 (대조군 = 파는 카드는 링크)")]
    public async Task 준비중_카드에는_가입_링크가_없다()
    {
        await using var page = await SignupHost.OpenAsync<PricingPage>("/pricing", "PRO,ENTERPRICE");
        Assert.Equal(new[] { "/signup?plan=PRO" }, page.AttributeValues("href"));
        Assert.Contains(" disabled", Assert.Single(page.Markups(), m => m.Contains("서비스 준비중", StringComparison.Ordinal)));
    }

    // ══════════════════════════════════════════════════════════════
    // 도구
    // ══════════════════════════════════════════════════════════════

    // BL0006 = 「그리기 안쪽 형은 판이 오르면 바뀔 수 있다」는 알림. 화면을 시험에서 그리려면 이 형을 써야 해서
    //   아래 두 클래스에서만 끈다. 제품 코드에는 쓰지 않는다.
#pragma warning disable BL0006
    private sealed class SignupHost : IAsyncDisposable
    {
        private readonly ServiceProvider _services;
        private readonly PageRenderer _renderer;
        private readonly FakeNavigation _nav;
        private readonly HeadOfficeStub _office;

        private SignupHost(ServiceProvider services, PageRenderer renderer, FakeNavigation nav, HeadOfficeStub office)
        {
            _services = services;
            _renderer = renderer;
            _nav = nav;
            _office = office;
        }

        /// <summary>옮겨 간 주소들(물음표 뒤는 뺀다).</summary>
        public string[] Moves => _nav.Moves.ToArray();
        public string[] SentPlans => _office.SentPlans.ToArray();
        public int PriceReads => _office.PriceReads;

        public static Task<SignupHost> OpenAsync(string entry, string sold, bool holdPrices = false) =>
            OpenAsync<SignupPage>(entry, sold, holdPrices);

        public string[] AttributeValues(string name) => _renderer.AttributeValues(name);
        public string[] Markups() => _renderer.Markups();

        public static async Task<SignupHost> OpenAsync<TPage>(string entry, string sold, bool holdPrices = false)
            where TPage : IComponent
        {
            var nav = new FakeNavigation(entry);
            var office = new HeadOfficeStub(sold.Split(','), holdPrices);
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSupplyValueFromQueryProvider();
            services.AddSingleton<NavigationManager>(nav);
            services.AddSingleton<IJSRuntime, NoBrowser>();
            services.AddSingleton(new HttpClient(office) { BaseAddress = new Uri("http://office.invalid/") });
            var provider = services.BuildServiceProvider();

            var host = new SignupHost(provider, new PageRenderer(provider), nav, office);
            await host._renderer.ShowAsync<TPage>();
            await host.SettleAsync();
            return host;
        }

        public async Task SubmitAsync()
        {
            await _renderer.Dispatcher.InvokeAsync(() => FillForm(_renderer.Page));
            await _renderer.RaiseAsync("onsubmit");
            await SettleAsync();
        }

        public async Task LeaveAsync(string url)
        {
            await _renderer.Dispatcher.InvokeAsync(() => _nav.NavigateTo(url));
            await SettleAsync();
        }

        public async Task ReleasePricesAsync()
        {
            _office.ReleasePrices();
            await SettleAsync();
        }

        // 화면이 뒤이어 하는 일(요금표를 다시 읽고 옮김)까지 끝나게 둔다 — 「끌려가지 않았다」를 재려면 기다려 봐야 한다.
        private async Task SettleAsync()
        {
            await Task.Delay(300);
            _renderer.ThrowIfFailed();
        }

        private static void FillForm(IComponent page)
        {
            var form = Get(page, "_form");
            foreach (var (name, value) in new (string, object)[]
            {
                ("Email", "gate@gate.invalid"), ("CompanyName", "gate"), ("RepresentativeName", "gate"),
                ("Phone", "0"), ("BizNo", "0"), ("DesiredDomain", "gate"), ("ReferralChannel", "hq_sales"),
                ("AgreeService", true), ("AgreePrivacy", true), ("AgreeOutsourcing", true)
            })
                SetProperty(form, name, value);

            var opened = Get(page, "_opened");
            foreach (var name in new[] { "Service", "Privacy", "Outsourcing" })
                SetProperty(opened, name, true);

            foreach (var name in new[] { "_bizUploaded", "_bizVerified", "_domainOk" })
                Field(page, name).SetValue(page, true);
        }

        private static FieldInfo Field(object target, string name) =>
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new Xunit.Sdk.XunitException($"가입 화면에 {name} 이 없다 — 화면이 바뀌었으면 이 시험도 고친다.");

        private static object Get(object target, string name) => Field(target, name).GetValue(target)!;

        private static void SetProperty(object target, string name, object value) =>
            (target.GetType().GetProperty(name)
             ?? throw new Xunit.Sdk.XunitException($"가입 양식에 {name} 칸이 없다 — 화면이 바뀌었으면 이 시험도 고친다."))
            .SetValue(target, value);

        public async ValueTask DisposeAsync()
        {
            _office.ReleasePrices();
            await _renderer.DisposeAsync();
            await _services.DisposeAsync();
        }
    }

    private sealed class PageRenderer : Renderer
    {
        private readonly ConcurrentQueue<Exception> _errors = new();
        private int _pageId;

        public PageRenderer(IServiceProvider services) : base(services, NullLoggerFactory.Instance) { }

        public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();
        public IComponent Page { get; private set; } = null!;

        // 요금표를 붙잡아 둔 판에서는 첫 그리기가 끝나지 않으므로 기다리지 않고 시작만 시킨다.
        public Task ShowAsync<T>() where T : IComponent => Dispatcher.InvokeAsync(() =>
        {
            Page = InstantiateComponent(typeof(T));
            _pageId = AssignRootComponentId(Page);
            _ = RenderRootComponentAsync(_pageId).ContinueWith(
                t => _errors.Enqueue(t.Exception!), TaskContinuationOptions.OnlyOnFaulted);
        });

        public Task RaiseAsync(string eventName) => Dispatcher.InvokeAsync(() =>
        {
            var handler = FindHandler(_pageId, eventName);
            Assert.True(handler != 0, $"화면에서 {eventName} 자리를 못 찾았다.");
            return DispatchEventAsync(handler, null, EventArgs.Empty);
        });

        private ulong FindHandler(int componentId, string eventName)
        {
            var frames = GetCurrentRenderTreeFrames(componentId);
            for (var i = 0; i < frames.Count; i++)
            {
                var frame = frames.Array[i];
                if (frame.FrameType == RenderTreeFrameType.Attribute && frame.AttributeName == eventName
                    && frame.AttributeEventHandlerId != 0)
                    return frame.AttributeEventHandlerId;
                if (frame.FrameType == RenderTreeFrameType.Component
                    && FindHandler(frame.ComponentId, eventName) is var inner and not 0)
                    return inner;
            }
            return 0;
        }

        public string[] AttributeValues(string name)
        {
            var frames = GetCurrentRenderTreeFrames(_pageId);
            return frames.Array.Take(frames.Count)
                .Where(f => f.FrameType == RenderTreeFrameType.Attribute && f.AttributeName == name)
                .Select(f => f.AttributeValue?.ToString() ?? "").ToArray();
        }

        // 바뀌는 값이 없는 조각은 통째 글로 그려진다 — 준비중 단추가 그렇다.
        public string[] Markups()
        {
            var frames = GetCurrentRenderTreeFrames(_pageId);
            return frames.Array.Take(frames.Count)
                .Where(f => f.FrameType == RenderTreeFrameType.Markup).Select(f => f.MarkupContent).ToArray();
        }

        public void ThrowIfFailed()
        {
            if (_errors.TryPeek(out var ex)) throw new Xunit.Sdk.XunitException($"화면이 오류로 멈췄다: {ex}");
        }

        protected override void HandleException(Exception exception) => _errors.Enqueue(exception);
        protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;

        protected override IComponent ResolveComponentForRenderMode(
            Type componentType, int? parentComponentId, IComponentActivator componentActivator, IComponentRenderMode renderMode) =>
            componentActivator.CreateInstance(componentType);
    }
#pragma warning restore BL0006

    private sealed class FakeNavigation : NavigationManager
    {
        private readonly ConcurrentQueue<string> _moves = new();
        public IEnumerable<string> Moves => _moves;

        public FakeNavigation(string entry) => Initialize("http://landing.invalid/", "http://landing.invalid" + entry);

        protected override void NavigateToCore(string uri, NavigationOptions options)
        {
            Uri = ToAbsoluteUri(uri).ToString();
            _moves.Enqueue(ToBaseRelativePath(Uri).Split('?', '#')[0]);
            // 고침이 빠지면 화면이 같은 이동을 끝없이 되풀이한다(실제로는 새 화면이 와야 멈춘다) — 시험이 멈추게 다섯 번까지만 알린다.
            if (_moves.Count < 5) NotifyLocationChanged(isInterceptedLink: false);
        }
    }

    private sealed class NoBrowser : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => default;
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => default;
    }

    /// <summary>본사 대역 — 공개 요금표와 가입 접수 둘만 답한다. 받은 요금제 코드를 적어 둔다.</summary>
    private sealed class HeadOfficeStub : HttpMessageHandler
    {
        private readonly string _prices;
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _priceReads;
        public ConcurrentQueue<string> SentPlans { get; } = new();
        public int PriceReads => Volatile.Read(ref _priceReads);

        public HeadOfficeStub(string[] sold, bool holdPrices)
        {
            _prices = JsonSerializer.Serialize(new
            {
                success = true,
                data = sold.Select((id, i) => new { planId = id, planName = "이름-" + id, monthlyPrice = 1, displayOrder = i })
            });
            if (!holdPrices) _gate.SetResult();
        }

        public void ReleasePrices() => _gate.TrySetResult();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            switch (request.RequestUri!.AbsolutePath)
            {
                case "/api/landing/pricing/public":
                    Interlocked.Increment(ref _priceReads);
                    await _gate.Task.WaitAsync(ct);
                    return Json(_prices);
                case "/api/landing/signup":
                    using (var doc = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct)))
                        SentPlans.Enqueue(doc.RootElement.GetProperty("planType").GetString()!);
                    return Json("{\"success\":true}");
                default:
                    return new HttpResponseMessage(HttpStatusCode.NotFound);
            }
        }

        private static HttpResponseMessage Json(string body) =>
            new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
