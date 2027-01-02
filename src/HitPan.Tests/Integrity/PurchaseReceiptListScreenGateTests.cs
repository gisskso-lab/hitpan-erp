using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.HtmlRendering.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 매입명세서 목록 — 빌드된 화면을 실제로 그려, 고른 업체를 서버에 넘기는지와 [선택 일괄 확정]이 먼저 묻는지를 나간 요청으로 본다.
/// 브라우저는 없다: 묻는 창이 어떻게 보이는지는 여기서 못 본다. DB 를 쓰지 않는다.
/// </summary>
public sealed class PurchaseReceiptListScreenGateTests
{
    // 가상사 임시저장 둘 · 나상사 임시저장 하나 · 가상사 확정 하나
    private const string AllRows = """
        [{"receiptId":"r1","receiptNo":"매-1","receiptDate":"2026-11-10","partnerId":"p1","partnerName":"가상사","totalAmount":1100,"status":"draft"},
         {"receiptId":"r2","receiptNo":"매-2","receiptDate":"2026-11-10","partnerId":"p1","partnerName":"가상사","totalAmount":2200,"status":"draft"},
         {"receiptId":"r3","receiptNo":"매-3","receiptDate":"2026-11-10","partnerId":"p2","partnerName":"나상사","totalAmount":1000000,"status":"draft"},
         {"receiptId":"r4","receiptNo":"매-4","receiptDate":"2026-11-10","partnerId":"p1","partnerName":"가상사","totalAmount":70000000,"status":"confirmed"}]
        """;

    [Fact(DisplayName = "매입 목록 화면 🔴 업체를 고르면 그 업체 번호를 서버에 넘기고, 다른 칸을 바꿔도 남으며, 지우면 안 보낸다")]
    public Task Partner_IsSent() => RunAsync(answer: null, async s =>
    {
        Assert.DoesNotContain("partnerId", s.Web.Gets[^1]);

        await s.CallAsync("OnPartnerChangedAsync", s.PartnerOf("p 1&x", "가상사"));
        Assert.Contains("&partnerId=p%201%26x", s.Web.Gets[^1]);
        await s.CallAsync("OnIncludeReturnsChangedAsync", true);
        Assert.Contains("includeReturns=true", s.Web.Gets[^1]);
        Assert.Contains("&partnerId=p%201%26x", s.Web.Gets[^1]);

        await s.CallAsync("OnPartnerChangedAsync", [null]);
        Assert.DoesNotContain("partnerId", s.Web.Gets[^1]);
    });

    [Theory(DisplayName = "매입 목록 화면 🔴 [선택 일괄 확정] — [취소]하거나 창을 닫으면 확정 요청이 0건이고 고른 것이 그대로다")]
    [InlineData(false)]
    [InlineData(null)]
    public Task BulkConfirm_Cancel_SendsNothing(bool? answer) => RunAsync(answer, async s =>
    {
        await s.CallAsync("ToggleAllAsync", true);
        await s.CallAsync("BulkConfirmAsync");
        Assert.Empty(s.Web.Posts);
        Assert.Single(s.Asked);
        Assert.Empty(s.Says);
        Assert.Equal(4, s.SelectedCount);

        await s.CallAsync("BulkConfirmAsync");   // 단추가 잠긴 채 남지 않아 다시 물을 수 있다
        Assert.Equal(2, s.Asked.Count);
        Assert.Empty(s.Web.Posts);
    });

    [Fact(DisplayName = "매입 목록 화면 🔴 [선택 일괄 확정] — 확정될 것만의 건수 · 업체 이름 · 합계와 재고 · 미지급금을 보이고, [확정]하면 그것만 보낸다")]
    public Task BulkConfirm_AsksThenSends() => RunAsync(answer: true, async s =>
    {
        await s.CallAsync("ToggleAllAsync", true);
        await s.CallAsync("BulkConfirmAsync");

        var asked = Assert.Single(s.Asked);
        Assert.Equal("매입 확정", asked.Title);
        Assert.Equal(("확정", "취소"), (asked.Yes, asked.Cancel));
        Assert.Contains("3건", asked.Message);
        Assert.Contains("가상사, 나상사", asked.Message);   // 같은 업체는 한 번만
        Assert.Contains("1,003,300원", asked.Message);      // 이미 확정된 7천만 원은 안 섞인다
        Assert.Contains("재고가 늘고 미지급금이 잡힙니다", asked.Message);
        Assert.Equal(new[] { "r1", "r2", "r3" }.Select(r => $"/api/purchase/receipts/{r}/confirm"), s.Web.Posts);
        Assert.Contains("3건 매입 확정 완료", Assert.Single(s.Says));
    });

    [Fact(DisplayName = "매입 목록 화면 — 확정 전인 것이 없으면 묻지 않고 알리기만 한다")]
    public Task BulkConfirm_NothingToConfirm() => RunAsync(answer: true, async s =>
    {
        s.CheckOnly("r4");
        await s.CallAsync("BulkConfirmAsync");
        Assert.Empty(s.Asked);
        Assert.Empty(s.Web.Posts);
        Assert.Equal("고른 것 가운데 확정 전인 매입이 없습니다.", Assert.Single(s.Says));
    });

    [Fact(DisplayName = "매입 목록 화면 [선택 일괄 확정] — 업체가 많으면 다섯까지 이름을 보이고 나머지는 몇 곳인지 보인다")]
    public Task BulkConfirm_ManyPartners() => RunAsync(answer: false, async s =>
    {
        await s.CallAsync("ToggleAllAsync", true);
        await s.CallAsync("BulkConfirmAsync");
        var message = Assert.Single(s.Asked).Message;
        Assert.Contains("7건", message);
        Assert.Contains("업체1, 업체2, 업체3, 업체4, 업체5 외 2곳.", message);
        Assert.DoesNotContain("업체6", message);
    }, "[" + string.Join(",", Enumerable.Range(1, 7).Select(i => $"{{\"receiptId\":\"r{i}\",\"receiptNo\":\"매-{i}\",\"receiptDate\":\"2026-11-10\",\"partnerId\":\"p{i}\",\"partnerName\":\"업체{i}\",\"totalAmount\":100,\"status\":\"draft\"}}")) + "]");

    // 아르고스 PR 1614 지적: 업체를 잇달아 바꾸면 늦게 온 앞 업체의 답이 목록을 덮고, 기다리는 동안 앞 목록의 체크로 확정할 수 있었다
    private const string OnlyA = """[{"receiptId":"r1","receiptNo":"매-1","receiptDate":"2026-11-10","partnerId":"p1","partnerName":"가상사","totalAmount":1100,"status":"draft"}]""";
    private const string OnlyB = """[{"receiptId":"r3","receiptNo":"매-3","receiptDate":"2026-11-10","partnerId":"p2","partnerName":"나상사","totalAmount":1000000,"status":"draft"}]""";

    [Fact(DisplayName = "매입 목록 화면 🔴 답이 뒤바뀌어 와도 마지막에 고른 업체의 목록과 체크가 남고, 그것만 확정된다")]
    public Task LateAnswer_IsThrownAway() => RunAsync(answer: true, async s =>
    {
        var (a, b) = (s.Web.Hold("p1"), s.Web.Hold("p2"));
        var loadA = s.CallAsync("OnPartnerChangedAsync", s.PartnerOf("p1", "가상사"));
        var loadB = s.CallAsync("OnPartnerChangedAsync", s.PartnerOf("p2", "나상사"));
        b.SetResult(OnlyB);
        await loadB;
        Assert.Equal(["r3"], s.RowIds);
        await s.CallAsync("ToggleAllAsync", true);

        a.SetResult(OnlyA);
        await loadA;
        Assert.Equal(["r3"], s.RowIds);
        Assert.Equal(1, s.SelectedCount);
        await s.CallAsync("BulkConfirmAsync");
        Assert.Contains("나상사", Assert.Single(s.Asked).Message);
        Assert.Equal(["/api/purchase/receipts/r3/confirm"], s.Web.Posts);
    });

    [Fact(DisplayName = "매입 목록 화면 🔴 앞 업체의 답이 먼저 와도 마지막 업체의 답을 기다리는 동안에는 보이지 않는다")]
    public Task EarlierAnswer_IsNotShownWhileWaiting() => RunAsync(answer: true, async s =>
    {
        var (a, b) = (s.Web.Hold("p1"), s.Web.Hold("p2"));
        var loadA = s.CallAsync("OnPartnerChangedAsync", s.PartnerOf("p1", "가상사"));
        var loadB = s.CallAsync("OnPartnerChangedAsync", s.PartnerOf("p2", "나상사"));
        a.SetResult(OnlyA);
        await loadA;
        Assert.Empty(s.RowIds);
        b.SetResult(OnlyB);
        await loadB;
        Assert.Equal(["r3"], s.RowIds);
    });

    [Fact(DisplayName = "매입 목록 화면 🔴 다시 읽는 동안 앞 목록에서 골라 둔 것으로 확정 · 삭제 · 반품 전환이 나가지 않는다")]
    public Task WhileLoading_OldChecksAreGone() => RunAsync(answer: true, async s =>
    {
        await s.CallAsync("ToggleAllAsync", true);
        Assert.Equal(4, s.SelectedCount);
        var b = s.Web.Hold("p2");
        var loadB = s.CallAsync("OnPartnerChangedAsync", s.PartnerOf("p2", "나상사"));

        Assert.Empty(s.RowIds);
        Assert.Equal(0, s.SelectedCount);
        foreach (var button in new[] { "BulkConfirmAsync", "BulkDeleteAsync", "BulkConvertToReturnAsync" }) await s.CallAsync(button);
        Assert.Empty(s.Asked);
        Assert.Empty(s.Web.Posts);

        b.SetResult(OnlyB);
        await loadB;
        Assert.Equal(["r3"], s.RowIds);
    });

    [Theory(DisplayName = "매입 목록 화면 🔴 묻는 사이 목록이 바뀌면 [확정]을 눌러도 보내지 않고 다시 고르라고 알린다")]
    [InlineData("BulkConfirmAsync")]
    [InlineData("BulkDeleteAsync")]
    [InlineData("BulkConvertToReturnAsync")]
    [InlineData("ConfirmOneAsync")]
    [InlineData("DeleteOneAsync")]
    public Task ListChangedWhileAsking_SendsNothing(string button) => RunAsync(answer: true, async s =>
    {
        await s.CallAsync("ToggleAllAsync", true);
        await (button.Contains("One") ? s.CallAsync(button, s.Row("r1")) : s.CallAsync(button));
        Assert.Single(s.Asked);
        Assert.Empty(s.Web.Posts);
        Assert.Contains("목록이 바뀌었습니다", Assert.Single(s.Says));
    }, whileAsking: s => s.CallAsync("OnPartnerChangedAsync", s.PartnerOf("p2", "나상사")));

    private static async Task RunAsync(bool? answer, Func<Screen, Task> look, string rows = AllRows, Func<Screen, Task>? whileAsking = null)
    {
#if DEBUG
        const string config = "Debug";
#else
        const string config = "Release";
#endif
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "src", "HitPan.sln"))) root = root.Parent;
        var dll = Path.Combine(root!.FullName, "src", "HitPan.Web", "bin", config, "net8.0", "HitPan.Web.dll");
        Assert.True(File.Exists(dll), $"화면 빌드 산출물이 없다: {dll}");
        var web = Assembly.LoadFrom(dll);
        var mud = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "MudBlazor")
            ?? Assembly.LoadFrom(Path.Combine(Path.GetDirectoryName(dll)!, "MudBlazor.dll"));

        var server = new Server(rows);
        var (says, asked) = (new List<string>(), new List<Question>());
        Screen? screen = null;
        var services = new ServiceCollection();
        services.AddLogging();
        mud.GetType("MudBlazor.Services.ServiceCollectionExtensions", true)!
            .GetMethod("AddMudServices", [typeof(IServiceCollection)])!.Invoke(null, [services]);
        // 펼침 창의 자리(MainLayout)는 여기 없다 — 없다고 멈추지 않게 한다
        typeof(PurchaseReceiptListScreenGateTests).GetMethod(nameof(NoPopoverCheck), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(mud.GetType("MudBlazor.PopoverOptions", true)!).Invoke(null, [services]);
        services.AddSingleton<NavigationManager, Nav>();
        services.AddSingleton<IJSRuntime, Js>();
        services.AddSingleton<AuthenticationStateProvider, Owner>();
        services.AddScoped(_ => new HttpClient(server, disposeHandler: false) { BaseAddress = new Uri("http://localhost/") });
        services.AddScoped(web.GetType("HitPan.Web.Services.DeliveryService", true)!);
        Stand("MudBlazor.ISnackbar", (_, args) => { if (args?[0] is string text) says.Add(text); return null; }, "Add");
        Stand("MudBlazor.IDialogService", (_, args) =>
        {
            asked.Add(new Question((string?)args![0], (string)args[1]!, (string?)args[2], (string?)args[4]));
            return AnswerAsync();
        }, "ShowMessageBoxAsync");
        var made = new Made();
        services.AddSingleton<IComponentActivator>(made);

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        await using var renderer = new StaticHtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var type = web.GetType("HitPan.Web.Components.Purchase.PurchaseReceiptList", true)!;
            await renderer.BeginRenderingComponent(type, ParameterView.Empty).QuiescenceTask;
            Assert.Single(server.Gets);
            screen = new Screen(made.All.Last(c => c.GetType() == type), web, server, says, asked);
            await look(screen);
        });

        async Task<bool?> AnswerAsync()
        {
            if (whileAsking is not null) await whileAsking(screen!);
            return answer;
        }

        void Stand(string name, Func<MethodInfo, object?[]?, object?> act, string method)
        {
            var type = mud.GetType(name, true)!;
            var stand = DispatchProxy.Create(type, typeof(StandIn));
            ((StandIn)stand).Act = (m, args) => m.Name == method ? act(m, args) : null;
            services.AddSingleton(type, stand);
        }
    }

    private static void NoPopoverCheck<T>(IServiceCollection services) where T : class
        => services.Configure<T>(o => typeof(T).GetProperty("CheckForPopoverProvider")!.SetValue(o, false));

    private sealed record Question(string? Title, string Message, string? Yes, string? Cancel);

    /// <summary>그려진 화면. 단추가 부르는 함수는 이름으로 부른다 — 이름이 바뀌면 조용히 지나가지 않고 빨강이다.</summary>
    private sealed class Screen(object me, Assembly web, Server server, List<string> says, List<Question> asked)
    {
        private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;
        public Server Web => server;
        public List<string> Says => says;
        public List<Question> Asked => asked;
        public int SelectedCount => Rows("_selectedRows").Count;
        public string[] RowIds => [.. Rows("_rows").Cast<object>().Select(IdOf)];
        public object Row(string receiptId) => Rows("_rows").Cast<object>().Single(r => IdOf(r) == receiptId);
        private static string IdOf(object row) => (string)row.GetType().GetProperty("ReceiptId")!.GetValue(row)!;

        public async Task CallAsync(string method, params object?[] args)
        {
            var m = me.GetType().GetMethod(method, Inside);
            Assert.True(m is not null, $"화면에 {method} 가 없다");
            await (Task)m!.Invoke(me, args)!;
        }

        public object PartnerOf(string id, string name)
        {
            var type = web.GetType("HitPan.Web.Models.PartnerSearchResult", true)!;
            var partner = Activator.CreateInstance(type)!;
            type.GetProperty("PartnerId")!.SetValue(partner, id);
            type.GetProperty("PartnerName")!.SetValue(partner, name);
            return partner;
        }

        public void CheckOnly(string receiptId)
        {
            var row = Row(receiptId);
            row.GetType().GetProperty("IsChecked")!.SetValue(row, true);
            Rows("_selectedRows").Add(row);
        }

        private System.Collections.IList Rows(string field) => (System.Collections.IList)me.GetType().GetField(field, Inside)!.GetValue(me)!;
    }

    /// <summary>목록을 주고 나머지는 된다고 답한다. 부른 주소를 차례로 적는다(Posts = 조회가 아닌 요청 모두). Hold 한 업체의 목록은 놓아 줄 때까지 답을 미룬다.</summary>
    private sealed class Server(string rows) : HttpMessageHandler
    {
        public List<string> Gets { get; } = [];
        public List<string> Posts { get; } = [];

        private readonly Dictionary<string, TaskCompletionSource<string>> _held = [];
        public TaskCompletionSource<string> Hold(string partnerId) => _held[partnerId] = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var uri = request.RequestUri!;
            var body = request.Method == HttpMethod.Get ? rows : "{}";
            if (request.Method != HttpMethod.Get) Posts.Add(uri.AbsolutePath);
            else if (uri.AbsolutePath == "/api/purchase/receipts")
            {
                Gets.Add(uri.PathAndQuery);
                var held = _held.FirstOrDefault(h => uri.Query.EndsWith("partnerId=" + h.Key, StringComparison.Ordinal)).Value;
                if (held is not null) body = await held.Task;
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    public class StandIn : DispatchProxy
    {
        public Func<MethodInfo, object?[]?, object?> Act { get; set; } = (_, _) => null;
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
            => Act(targetMethod!, args) ?? (targetMethod!.ReturnType is { IsValueType: true } t && t != typeof(void) ? Activator.CreateInstance(t) : null);
    }

    private sealed class Made : IComponentActivator
    {
        public List<IComponent> All { get; } = [];
        public IComponent CreateInstance(Type componentType)
        {
            var c = (IComponent)Activator.CreateInstance(componentType)!;
            All.Add(c);
            return c;
        }
    }

    private sealed class Js : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => default;
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => default;
    }

    private sealed class Nav : NavigationManager
    {
        public Nav() => Initialize("http://localhost/", "http://localhost/");
        protected override void NavigateToCore(string uri, NavigationOptions options) { }
    }

    private sealed class Owner : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync()
            => Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity([new Claim("account_type", "tenant_admin")], "test"))));
    }
}
