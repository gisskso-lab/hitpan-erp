using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.HtmlRendering.Infrastructure;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 화면 — 빌드된 ERP 화면을 실제로 그리고, 엑셀 · 인쇄 단추가 부르는 함수를 불러 밖으로 나간 것이 있는지 센다.
/// 브라우저는 없다: 단추를 손으로 누르는 것과 종이에 찍힌 모양은 여기서 못 본다.
/// </summary>
public sealed partial class ReadFailedIsNotZeroGateTests
{
#if DEBUG
    private const string BuildConfig = "Debug";
#else
    private const string BuildConfig = "Release";
#endif
    private const string NotEmptyText = "없다는 뜻이 아닙니다", NoRightText = "볼 권한이 없습니다";
    private const string StopFailed = "불러오지 못해 내보내지 않았습니다. [조회]를 다시 눌러 주세요.";
    private const string StopDenied = "볼 권한이 없어 내보내지 않았습니다.";
    private const string SalesEmpty = "조회된 데이터가 없습니다";

    /// <param name="File">Pages 아래 파일</param>
    /// <param name="Type">화면의 형 이름(HitPan.Web.Pages 뒤)</param>
    /// <param name="Url">화면의 숫자가 나오는 주소</param>
    /// <param name="Empty">정말 0건일 때 보이는 글</param>
    /// <param name="Cards">0 대신 「-」가 되어야 하는 큰 숫자의 수</param>
    /// <param name="Excel">엑셀 단추가 있나</param>
    /// <param name="Print">인쇄 단추가 있나</param>
    /// <param name="View">처음과 다른 조회유형으로 바꿔 볼 것</param>
    /// <param name="Zeros">표 밖에서 0을 말하는 글 — 정말 0건일 때만 보인다</param>
    public sealed record Screen(string File, string Type, string Url, string Empty, int Cards = 0, bool Excel = true, bool Print = true, string? View = null, string[]? Zeros = null)
    {
        public override string ToString() => File + (View is null ? "" : $" [{View}]");
    }

    private static readonly Screen[] Screens =
    [
        new("Finance/ProfitPage.razor", "FinanceUi.ProfitPage", "api/finance/profit", "손익 데이터가 없습니다", Cards: 5),
        new("Finance/PurchaseSalesLedgerPage.razor", "FinanceUi.PurchaseSalesLedgerPage", "api/finance/purchase-sales-ledger", "조회된 전표가 없습니다", Cards: 3),
        new("Sales/TaxInvoiceStatsPage.razor", "SalesUi.TaxInvoiceStatsPage", "api/finance/purchase-sales-ledger", "거래처별 세금계산서 합계 TOP 10", Cards: 4, Excel: false, Print: false),

        new("Purchase/PurchaseStatusPage.razor", "PurchaseUi.PurchaseStatusPage", "api/purchase/receipts", "조회된 매입이 없습니다"),
        new("Finance/MonthlyClosingPage.razor", "FinanceUi.MonthlyClosingPage", "api/monthly-closing", "마감일", Excel: false, Print: false),
        new("Finance/VatReportPage.razor", "FinanceUi.VatReportPage", "api/finance/vat", "매출세액 - 매입세액"),

        new("Sales/SalesSummaryPage.razor", "SalesUi.SalesSummaryPage", "api/reports/sales", "조회된 판매 데이터가 없습니다"),
        new("Sales/SalesProfitabilityPage.razor", "SalesUi.SalesProfitabilityPage", "api/reports/sales-profitability", SalesEmpty),
        new("Sales/SalesRankingPage.razor", "SalesUi.SalesRankingPage", "api/reports/sales-ranking", SalesEmpty),
        new("Sales/SalesStatisticsPage.razor", "SalesUi.SalesStatisticsPage", "api/reports/sales-statistics", SalesEmpty),
        new("Sales/SalesStatisticsPage.razor", "SalesUi.SalesStatisticsPage", "api/reports/sales-statistics", SalesEmpty, View: "item-yoy"),
        new("Sales/SalesReturnStatusPage.razor", "SalesUi.SalesReturnStatusPage", "api/reports/sales-returns", "조회된 반품확인서가 없습니다"),
        new("Sales/SalesOrderStatusPage.razor", "SalesUi.SalesOrderStatusPage", "api/reports/sales-orders", "조회된 수주가 없습니다"),
        new("Sales/QuotationStatusPage.razor", "SalesUi.QuotationStatusPage", "api/reports/quotations", "조회된 견적이 없습니다"),

        new("Purchase/PurchaseStatusPage.razor", "PurchaseUi.PurchaseStatusPage", "api/reports/purchases", "조회된 매입이 없습니다", View: "period"),
        new("Purchase/PurchaseRankingPage.razor", "PurchaseUi.PurchaseRankingPage", "api/reports/purchase-ranking", SalesEmpty),
        new("Purchase/PurchaseStatisticsPage.razor", "PurchaseUi.PurchaseStatisticsPage", "api/reports/purchase-statistics", SalesEmpty),
        new("Purchase/PurchaseStatisticsPage.razor", "PurchaseUi.PurchaseStatisticsPage", "api/reports/purchase-statistics", SalesEmpty, View: "item-yoy"),
        new("Purchase/PurchaseOrderStatusPage.razor", "PurchaseUi.PurchaseOrderStatusPage", "api/reports/purchase-orders", "조회된 발주가 없습니다"),

        new("Stock/StockLedgerPage.razor", "StockUi.StockLedgerPage", "api/reports/stock-ledger", "조회된 수불부 데이터가 없습니다", Excel: false),
        new("Stock/StockTransferStatusPage.razor", "StockUi.StockTransferStatusPage", "api/stock/transfer/history", "조회된 이송 이력이 없습니다"),
        new("Stock/WarehouseSplitPage.razor", "StockUi.WarehouseSplitPage", "api/stock/warehouse-split", "등록된 창고가 없습니다", Cards: 4, Excel: false, Print: false),

        new("Partners/PartnerLedgerPage.razor", "Partners.PartnerLedgerPage", "api/reports/stock-ledger", "조회된 원장 데이터가 없습니다", Excel: false),
        new("Items/ItemLedgerPage.razor", "Items.ItemLedgerPage", "api/reports/stock-ledger", "조회된 원장 데이터가 없습니다", Excel: false),

        new("Stock.razor", "StockUi.Stock", "api/reports/stock-status", "조회된 재고가 없습니다", Cards: 3, Excel: false),
        new("Items.razor", "ItemMasterUi.Items", "api/items", "등록된 상품이 없습니다", Zeros: ["총 0 개", "/ 전체 0"]),
    ];

    /// <summary>고치기로 정한 화면. 위 표에서 줄을 빼도 여기서 빨강이 된다. 첫 화면과 업체 화면은 아래 따로 있는 시험이 본다.</summary>
    private static readonly string[] MustCover =
    [
        "Finance/ProfitPage.razor", "Finance/PurchaseSalesLedgerPage.razor", "Sales/TaxInvoiceStatsPage.razor",
        "Purchase/PurchaseStatusPage.razor", "Finance/MonthlyClosingPage.razor", "Finance/VatReportPage.razor",
        "Sales/SalesSummaryPage.razor", "Sales/SalesProfitabilityPage.razor", "Sales/SalesRankingPage.razor", "Sales/SalesStatisticsPage.razor",
        "Sales/SalesReturnStatusPage.razor", "Sales/SalesOrderStatusPage.razor", "Sales/QuotationStatusPage.razor",
        "Purchase/PurchaseRankingPage.razor", "Purchase/PurchaseStatisticsPage.razor", "Purchase/PurchaseOrderStatusPage.razor",
        "Stock/StockLedgerPage.razor", "Stock/StockTransferStatusPage.razor", "Stock/WarehouseSplitPage.razor",
        "Partners/PartnerLedgerPage.razor", "Items/ItemLedgerPage.razor",
        "Stock.razor", "Items.razor",
    ];

    /// <summary>자료를 읽어 숫자를 보이거나 내보내지만 이 표에 없는 화면과 그 까닭.</summary>
    private static readonly Dictionary<string, string> Elsewhere = new()
    {
        ["Finance/CashbookPage.razor"] = "이미 나뉨(CashbookPrintGateTests)",
        ["Finance/CollectionPage.razor"] = "이미 나뉨(수금)",
        ["Finance/PaymentPage.razor"] = "이미 나뉨(지급)",
        ["Purchase/ReturnStatusPage.razor"] = "이미 나뉨(ErpTextBandGateTests)",
        ["Partners.razor"] = "아래 업체 화면 시험",
        ["Dashboard.razor"] = "아래 첫 화면 시험",
        ["Finance/IntegrityCheckPage.razor"] = "자료 점검 화면 — 남은 것으로 적음",
        ["Stock/StockAdjustPage.razor"] = "입력 화면",
        ["Stock/StockTransferPage.razor"] = "입력 화면",
        ["Sales/TaxInvoicePage.razor"] = "전표 한 장",
        ["Sales/SalesReturnPage.razor"] = "전표 한 장",
    };

    [Fact(DisplayName = "못 읽은 것과 0 — 정한 화면이 모두 시험되고, 숫자를 내보내는 새 화면은 표에 넣거나 까닭을 적어야 한다")]
    public void EveryMoneyScreen_IsListed()
    {
        var covered = Screens.Select(s => s.File).ToHashSet(StringComparer.Ordinal);
        Assert.DoesNotContain(MustCover, f => !covered.Contains(f));

        var pages = Path.Combine(RepoRoot(), "src", "HitPan.Web", "Pages");
        var found = Directory.EnumerateFiles(pages, "*.razor", SearchOption.AllDirectories)
            .Select(f => (Name: Path.GetRelativePath(pages, f).Replace('\\', '/'),
                Text: File.ReadAllText(f) + (File.Exists(f + ".cs") ? File.ReadAllText(f + ".cs") : "")))
            .Where(f => !f.Name.StartsWith("Mobile/", StringComparison.Ordinal))   // 휴대폰 화면은 다음 차수
            .Where(f => Regex.IsMatch(f.Text, @"GridExport\.(Export|Print)|InvokeVoidAsync\(""print""|api/reports/|api/stock/|api/finance/"))
            .Select(f => f.Name).ToList();
        Assert.True(found.Count >= MustCover.Length, $"화면을 {found.Count}곳만 찾았다");
        var unknown = found.Where(f => !covered.Contains(f) && !Elsewhere.ContainsKey(f)).ToList();
        Assert.True(unknown.Count == 0, "못 읽은 것과 0을 가르는지 시험이 없는 화면: " + string.Join(" · ", unknown));
        Assert.DoesNotContain(Elsewhere.Keys, f => !File.Exists(Path.Combine(pages, f)));
    }

    public static TheoryData<string> ScreenNames() => new(Screens.Select(s => s.ToString()));

    [Theory(DisplayName = "못 읽은 것과 0 — 화면: 서버 오류 · 끊김이면 큰 숫자는 「-」, 표는 「불러오지 못함」, 엑셀 · 인쇄는 나가지 않는다. 다시 시도하면 돌아온다")]
    [MemberData(nameof(ScreenNames))]
    public async Task Screen_Failed(string name)
    {
        var s = Screens.Single(x => x.ToString() == name);
        foreach (var status in new[] { 500, 0 })
            await RunAsync(s, status, async page =>
            {
                AssertNotShown(s, page.Html());
                Assert.Contains(NotEmptyText, page.Html());
                Assert.DoesNotContain(NoRightText, page.Html());
                await AssertStoppedAsync(s, page, StopFailed);

                // [다시 시도] — 이번에는 받는다
                page.Web.Status = 200;
                await page.RetryAsync();
                AssertRealZero(s, page.Html());
                await AssertPrintsAsync(s, page);
            });
    }

    [Theory(DisplayName = "못 읽은 것과 0 — 화면: 볼 권한이 없으면 그렇게 말하고, 큰 숫자는 「-」, 엑셀 · 인쇄는 나가지 않는다")]
    [MemberData(nameof(ScreenNames))]
    public async Task Screen_Denied(string name)
    {
        var s = Screens.Single(x => x.ToString() == name);
        await RunAsync(s, 403, async page =>
        {
            AssertNotShown(s, page.Html());
            Assert.Contains(NoRightText, page.Html());
            Assert.DoesNotContain(NotEmptyText, page.Html());
            await AssertStoppedAsync(s, page, StopDenied);
        });
    }

    [Theory(DisplayName = "못 읽은 것과 0 — 화면: 정말 0건이면 0과 지금 글 그대로이고 인쇄도 지금대로 된다")]
    [MemberData(nameof(ScreenNames))]
    public async Task Screen_RealZero(string name)
    {
        var s = Screens.Single(x => x.ToString() == name);
        await RunAsync(s, 200, async page =>
        {
            AssertRealZero(s, page.Html());
            await AssertPrintsAsync(s, page);
        });
    }

    [Theory(DisplayName = "못 읽은 것과 0 — 첫 화면의 연체 알림: 못 읽었으면 「확인하지 못함」, 볼 권한이 없으면 감추고, 정말 없으면 지금 글")]
    [InlineData(500)]
    [InlineData(0)]
    [InlineData(403)]
    [InlineData(200)]
    public async Task Dashboard_Aging(int status)
    {
        var dash = new Screen("Dashboard.razor", "Dashboard", "api/partners/aging", "");
        await RunAsync(dash, status, page =>
        {
            const string card = "미수금 알림", none = "30일 경과 거래처를 확인해요", unread = "연체를 불러오지 못했어요", unreadLine = "30일 경과 확인하지 못함", noOverdue = "연체된 미수금이 없습니다";
            var html = page.Html();
            page.Set("_vizMode", "aging");
            var chart = page.Html();
            if (status == 200)
            {
                Assert.Contains(card, html);
                Assert.Contains(none, html);
                Assert.DoesNotContain(unread, html);
                Assert.DoesNotContain(unreadLine, html);
                Assert.Contains(noOverdue, chart);
                Assert.Empty(page.Says);
            }
            else
            {
                Assert.DoesNotContain(none, html);
                Assert.DoesNotContain(noOverdue, chart);
                Assert.Equal(status != 403, html.Contains(card));
                Assert.Equal(status != 403, html.Contains(unread) && html.Contains(unreadLine));
                Assert.Contains(status == 403 ? NoRightText : NotEmptyText, chart);
                Assert.Equal(status != 403, page.Says.Contains("미수금 정보를 불러오지 못했습니다. 잠시 후 다시 시도해 주세요."));
            }
            return Task.CompletedTask;
        });
    }

    [Theory(DisplayName = "못 읽은 것과 0 — 업체 화면의 미수금: 못 읽었으면 「확인 못 함」이고 엑셀 · 인쇄를 멈춘다. 볼 권한이 없으면 「권한 없음」, 정말 없으면 지금처럼 「-」")]
    [InlineData(500, "확인 못 함")]
    [InlineData(0, "확인 못 함")]
    [InlineData(403, "권한 없음")]
    [InlineData(200, "-")]
    public async Task Partners_Unpaid(int status, string cell)
    {
        var partners = new Screen("Partners.razor", "PartnerMasterUi.Partners", "api/partners/aging", "");
        await RunAsync(partners, status, async page =>
        {
            var failed = cell == "확인 못 함";
            Assert.Equal(cell, page.Call("UnpaidText", "p1"));
            Assert.Equal(failed, page.Html().Contains("미수금과 연체를 불러오지 못했습니다"));

            await page.CallAsync("ExportExcelAsync");
            Assert.Equal(failed ? 0 : 1, page.Web.Excels.Count);
            if (!failed) Assert.Equal(status == 403, page.Web.Excels[0].Contains("권한 없음"));
            if (!failed) return;
            await page.CallAsync("PrintAsync");
            Assert.Empty(page.Js.Prints);
            Assert.Equal([StopFailed, StopFailed], page.Says);
            page.Web.Status = 200;
            await page.CallAsync("ReloadAsync");   // [조회]
            Assert.Equal("-", page.Call("UnpaidText", "p1"));
        });
    }

    [Theory(DisplayName = "못 읽은 것과 0 — 재고현황: 조회유형을 바꾼 뒤 늦게 온 앞 답은 성공이든 실패든 지금 화면을 바꾸지 않는다")]
    [InlineData(500, 200)]
    [InlineData(403, 200)]
    [InlineData(200, 500)]
    public async Task Stock_LateAnswer(int late, int now)
    {
        var stock = Screens.Single(s => s.File == "Stock.razor");
        await RunAsync(stock, 200, async page =>
        {
            var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            (page.Web.Status, page.Web.Hold) = (late, hold);
            var slow = (Task)page.Call("SearchAsync")!;
            page.Web.Status = now;
            await page.CallAsync("OnViewTypeChangedAsync", "warehouse");
            var (html, says) = (page.Html(), page.Says.Count);
            hold.SetResult();
            await slow;
            page.Redraw();   // 속으로만 바뀐 것도 다음에 그릴 때 드러난다

            Assert.Equal(says, page.Says.Count);
            Assert.Equal(html.Contains(NotEmptyText), page.Html().Contains(NotEmptyText));
            if (now == 200) AssertRealZero(stock, page.Html());
            else AssertNotShown(stock, page.Html());
        });
    }

    /// <summary>답이 끊기면 「이력을 먼저 보라」고 안내하므로, 펼쳐 둔 이력도 [새로고침]에 지금 것이어야 한다.</summary>
    [Theory(DisplayName = "지급 이력 — 펼친 채 [새로고침]하면 이력도 다시 받는다: 새 지급이 보이고, 못 받으면 옛 줄 대신 「불러오지 못함」. 접어 두었으면 부르지 않는다")]
    [InlineData(200)]
    [InlineData(500)]
    [InlineData(0)]
    public async Task PaymentHistory_Refresh(int status)
    {
        const string history = "api/payments", before = "앞의 지급", after = "방금 한 지급", failed = "불러오지 못했습니다";
        static string Row(string memo) => $$"""{"paymentId":"{{memo}}","partnerName":"가나상사","paymentDate":"2027-01-02T00:00:00","amount":3000,"memo":"{{memo}}"}""";
        await RunAsync(new Screen("Finance/PaymentPage.razor", "FinanceUi.PaymentPage", "api/finance/payables", ""), 200, async page =>
        {
            page.Web.Answers[history] = (200, $"[{Row(before)}]");
            await page.CallAsync("ReloadAsync");   // 접어 둔 채 [새로고침]
            Assert.Equal(0, page.Web.Paths.Count(p => p == history));

            await page.CallAsync("ToggleHistory");
            Assert.Equal(1, page.Web.Paths.Count(p => p == history));
            Assert.Contains(before, page.Html());
            Assert.DoesNotContain(after, page.Html());

            page.Web.Answers[history] = (status, $"[{Row(after)},{Row(before)}]");
            await page.CallAsync("ReloadAsync");   // 펼친 채 [새로고침]

            Assert.Equal(2, page.Web.Paths.Count(p => p == history));
            Assert.Equal(status == 200, page.Html().Contains(after));
            Assert.Equal(status == 200, page.Html().Contains(before));
            Assert.Equal(status != 200, page.Html().Contains(failed));
        });
    }

    // ── 재는 법 ─────────────────────────────────────────────────────

    private static List<string> Cards(string html) => Regex
        .Matches(html, @"<\w+ class=""[^""]*(?:hitpan-kpi-value|mud-typography-h5)\b[^""]*""[^>]*>(.*?)</", RegexOptions.Singleline)
        .Select(m => Regex.Replace(m.Groups[1].Value, "<[^>]*>", "").Trim()).ToList();

    private static void AssertNotShown(Screen s, string html)
    {
        Assert.DoesNotContain(s.Empty, html);
        if (s.Cards > 0) Assert.Equal(Enumerable.Repeat("-", s.Cards), Cards(html));
        Assert.DoesNotContain("합계 0 건", html);   // 매입현황 「전표별」의 바닥 줄
        foreach (var zero in s.Zeros ?? []) Assert.DoesNotContain(zero, html);
        if (s.File == "Items.razor") Assert.Contains("+ 상품 등록", html);   // 목록을 못 읽어도 등록은 할 수 있다
    }

    private static void AssertRealZero(Screen s, string html)
    {
        Assert.Contains(s.Empty, html);
        Assert.DoesNotContain(NotEmptyText, html);
        Assert.DoesNotContain(NoRightText, html);
        foreach (var zero in s.Zeros ?? []) Assert.Contains(zero, html);
        if (s.Cards == 0) return;
        var cards = Cards(html);
        Assert.Equal(s.Cards, cards.Count);
        Assert.All(cards, c => Assert.Matches("^₩?0( 건)?$", c));
    }

    private static async Task AssertStoppedAsync(Screen s, Page page, string why)
    {
        var before = page.Says.Count;
        if (s.Excel) await page.CallAsync("ExportExcelAsync");
        if (s.Print) await page.CallAsync("PrintAsync");
        Assert.Empty(page.Web.Excels);
        Assert.Empty(page.Js.Prints);
        // 부가세 화면은 못 읽으면 단추가 꺼져 있어 말할 것이 없다.
        if (!s.File.EndsWith("VatReportPage.razor", StringComparison.Ordinal))
            Assert.Equal(Enumerable.Repeat(why, (s.Excel ? 1 : 0) + (s.Print ? 1 : 0)), page.Says.Skip(before));
    }

    private static async Task AssertPrintsAsync(Screen s, Page page)
    {
        if (!s.Print) return;
        await page.CallAsync("PrintAsync");
        Assert.Single(page.Js.Prints);
    }

    private static async Task RunAsync(Screen s, int status, Func<Page, Task> look)
    {
        var dll = Path.Combine(RepoRoot(), "src", "HitPan.Web", "bin", BuildConfig, "net8.0", "HitPan.Web.dll");
        Assert.True(File.Exists(dll), $"화면 빌드 산출물이 없다: {dll}");
        var web = Assembly.LoadFrom(dll);
        var type = web.GetType("HitPan.Web.Pages." + s.Type, throwOnError: true)!;
        var mud = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "MudBlazor")
            ?? Assembly.LoadFrom(Path.Combine(Path.GetDirectoryName(dll)!, "MudBlazor.dll"));

        var server = new Web(s.Url, status);
        var js = new Js();
        var says = new List<string>();
        var services = new ServiceCollection();
        services.AddLogging();
        mud.GetType("MudBlazor.Services.ServiceCollectionExtensions", true)!
            .GetMethod("AddMudServices", [typeof(IServiceCollection)])!.Invoke(null, [services]);
        // 펼침 창의 자리(MainLayout)는 여기 없다 — 없다고 멈추지 않게 한다
        typeof(ReadFailedIsNotZeroGateTests).GetMethod(nameof(TurnOff), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(mud.GetType("MudBlazor.PopoverOptions", true)!).Invoke(null, [services, "CheckForPopoverProvider"]);
        services.AddSingleton<NavigationManager, Nav>();
        services.AddSingleton<IJSRuntime>(js);
        services.AddSingleton<AuthenticationStateProvider, Owner>();
        services.AddScoped(_ => new HttpClient(server, disposeHandler: false) { BaseAddress = new Uri("http://localhost/") });
        foreach (var t in web.GetTypes().Where(t => t is { Namespace: "HitPan.Web.Services", IsClass: true, IsAbstract: false, IsPublic: true, IsGenericType: false } && t.Name != "HitPanSnackbar"))
            services.AddScoped(t);
        var snackbar = mud.GetType("MudBlazor.ISnackbar", true)!;
        var said = DispatchProxy.Create(snackbar, typeof(Snack));
        ((Snack)said).Says = says;
        services.AddSingleton(snackbar, said);
        var made = new Made();
        services.AddSingleton<IComponentActivator>(made);

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        await using var renderer = new StaticHtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var root = renderer.BeginRenderingComponent(type, ParameterView.Empty);
            await root.QuiescenceTask;
            var page = new Page(root, made, type, server, js, says);
            if (s.View is not null) await page.CallAsync("OnViewTypeChangedAsync", s.View);
            Assert.True(server.Asked > 0, $"{s}: {s.Url} 을 부르지 않았다");
            await look(page);
        });
    }

    private static void TurnOff<T>(IServiceCollection services, string option) where T : class
        => services.Configure<T>(o => typeof(T).GetProperty(option)!.SetValue(o, false));

    private static string RepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "src", "HitPan.sln")))
                return d.FullName;
        throw new InvalidOperationException("레포 뿌리를 못 찾았다: " + AppContext.BaseDirectory);
    }

    /// <summary>그려진 화면 하나. 단추가 부르는 함수는 이름으로 부른다 — 이름이 바뀌면 조용히 지나가지 않고 빨강이다.</summary>
    private sealed class Page(HtmlRootComponent root, Made made, Type type, Web web, Js js, List<string> says)
    {
        public Web Web => web;
        public Js Js => js;
        public List<string> Says => says;
        private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private object Me => made.All.Last(c => c.GetType() == type);

        public string Html()
        {
            using var writer = new StringWriter();
            root.WriteHtmlTo(writer);
            return WebUtility.HtmlDecode(writer.ToString());
        }

        public object? Call(string method, params object?[] args)
        {
            var m = type.GetMethod(method, Inside);
            Assert.True(m is not null, $"{type.Name} 에 {method} 가 없다");
            return m!.Invoke(Me, args);
        }

        public async Task CallAsync(string method, params object?[] args)
        {
            await (Task)Call(method, args)!;
            Redraw();
        }

        public void Set(string field, object value)
        {
            var f = type.GetField(field, Inside);
            Assert.True(f is not null, $"{type.Name} 에 {field} 가 없다");
            f!.SetValue(Me, value);
            Redraw();
        }

        /// <summary>지금 보이는 [다시 시도]를 누른다.</summary>
        public async Task RetryAsync()
        {
            var failed = made.All.Last(c => c.GetType().Name == "LoadFailedState");
            var retry = (EventCallback)failed.GetType().GetProperty("OnRetry")!.GetValue(failed)!;
            Assert.True(retry.HasDelegate, "[다시 시도]가 아무것도 부르지 않는다");
            await retry.InvokeAsync();
            Redraw();
        }

        public void Redraw() => typeof(ComponentBase).GetMethod("StateHasChanged", Inside)!.Invoke(Me, null);
    }

    /// <summary>한 주소만 정한 답을 주고 나머지는 빈 목록을 준다. 엑셀을 만들어 달라는 부름을 적어 둔다.</summary>
    private sealed class Web(string url, int status) : HttpMessageHandler
    {
        public int Status { get; set; } = status;
        public int Asked { get; private set; }
        public List<string> Excels { get; } = [];
        /// <summary>부른 주소를 차례대로.</summary>
        public List<string> Paths { get; } = [];
        /// <summary>따로 정한 답. 0은 끊김.</summary>
        public Dictionary<string, (int Status, string Body)> Answers { get; } = [];
        /// <summary>다음 한 번의 답을 이것이 풀릴 때까지 붙든다.</summary>
        public TaskCompletionSource? Hold { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath.Trim('/');
            if (path == "api/export/excel")
            {
                // 한글이 \uXXXX 로 오므로 풀어서 적는다
                Excels.Add(Regex.Unescape(await request.Content!.ReadAsStringAsync(ct)));
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1]) };
            }
            Paths.Add(path);
            if (Answers.TryGetValue(path, out var set))
                return set.Status == 0
                    ? throw new HttpRequestException("Failed to fetch")
                    : new HttpResponseMessage((HttpStatusCode)set.Status) { Content = new StringContent(set.Body, Encoding.UTF8, "application/json") };
            if (path == url)
            {
                Asked++;
                var answer = Status;
                if (Hold is { } hold) { Hold = null; await hold.Task; }
                if (answer == 0) throw new HttpRequestException("Failed to fetch");
                if (answer != 200) return new HttpResponseMessage((HttpStatusCode)answer);
            }
            var body = path switch
            {
                "api/finance/vat" or "api/finance/payables" or "api/finance/dashboard" or "api/finance/profit/unposted" => "{}",
                "api/partners/paged" => """{"items":[{"partnerId":"p1","partnerCode":"C1","partnerName":"가나상사","balance":0,"isActive":true}],"totalCount":1,"page":1,"pageSize":500}""",
                _ => "[]"
            };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class Js : IJSRuntime
    {
        public List<string> Prints { get; } = [];
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => InvokeAsync<TValue>(identifier, default, args);
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            if (identifier is "print" or "hitpanPrintGrid" or "eval") Prints.Add(identifier);
            return default;
        }
    }

    /// <summary>알림 창구 — 띄운 글만 적는다.</summary>
    public class Snack : DispatchProxy
    {
        public List<string> Says { get; set; } = [];
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name == "Add" && args?[0] is string text) Says.Add(text);
            return targetMethod?.ReturnType is { IsValueType: true } t && t != typeof(void) ? Activator.CreateInstance(t) : null;
        }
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

    private sealed class Nav : NavigationManager
    {
        public Nav() => Initialize("http://localhost/", "http://localhost/");
        protected override void NavigateToCore(string uri, NavigationOptions options) { }
    }

    /// <summary>대표 — 화면이 미리 막지 않고 서버의 답을 받는다.</summary>
    private sealed class Owner : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync()
            => Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity([new Claim("account_type", "tenant_admin")], "test"))));
    }
}
