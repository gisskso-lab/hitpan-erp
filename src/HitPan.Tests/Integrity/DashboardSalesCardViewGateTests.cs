using System.Text.RegularExpressions;
using HitPan.Web.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261230 결함 76 — 대시보드 매출 카드(반품 뺌)를 누르면 같은 금액이 나오는 조회유형으로 열리는지, 화면이 반품을 뺐는지 말하는지.
/// 금액이 실제로 같은지는 DB 시험 <c>Dashboard_Sales_NetOfReturns</c> 가 본다.
/// </summary>
public class DashboardSalesCardViewGateTests
{
    private static string Page(string rel)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "src", "HitPan.Web"))) dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!, "src", "HitPan.Web", "Pages", rel));
    }

    [Fact(DisplayName = "결함 76 매출 카드 두 곳이 모두 반품을 뺀 조회유형을 주소에 싣는다")]
    public void SalesCards_OpenNetView()
    {
        var links = Regex.Matches(Page("Dashboard.razor"), @"NavigateTo\(\$""/sales/summary\?[^""]*""\)");
        Assert.Equal(2, links.Count);
        Assert.All(links, l => Assert.Contains("&view={HitPan.Web.Services.ReturnNotes.DashboardSalesView}", l.Value));
        Assert.Equal(ReturnNotes.Net, ReturnNotes.ForSales(ReturnNotes.DashboardSalesView));
    }

    [Fact(DisplayName = "결함 76 판매현황이 주소의 조회유형을 첫 조회 앞에서 받는다")]
    public void SummaryPage_ReadsView_BeforeFirstSearch()
    {
        var code = Page("Sales/SalesSummaryPage.razor");
        Assert.Matches(@"SupplyParameterFromQuery\(Name = ""view""\)\] public string\? ViewQuery", code);
        var init = code[code.IndexOf("Task OnInitializedAsync()", StringComparison.Ordinal)..];
        var set = init.IndexOf("_viewType = HitPan.Web.Services.ReturnNotes.SalesView(ViewQuery);", StringComparison.Ordinal);
        Assert.True(set >= 0 && set < init.IndexOf("await SearchAsync();", StringComparison.Ordinal), "첫 조회보다 먼저 받아야 한다");
    }

    [Fact(DisplayName = "결함 76 주소의 조회유형 — 화면 고르개에 있는 값은 그대로, 없거나 모르는 값은 기간별")]
    public void SalesView_KnownOrPeriod()
    {
        var options = Regex.Matches(Page("Sales/SalesSummaryPage.razor"), @"<MudSelectItem Value=""@\(""([^""]+)""\)""").Select(m => m.Groups[1].Value).ToArray();
        Assert.Equal(11, options.Length);
        Assert.All(options, o => Assert.Equal(o, ReturnNotes.SalesView(o)));
        Assert.All(new[] { null, "", "없는유형", "TOTAL" }, o => Assert.Equal("period", ReturnNotes.SalesView(o)));
    }

    [Theory(DisplayName = "결함 76 화면 제목 줄과 엑셀 · 인쇄 부제가 반품을 뺐는지 같은 말로 알린다")]
    [InlineData("Sales/SalesSummaryPage.razor", "ForSales(_viewType)")]
    [InlineData("Sales/SalesRankingPage.razor", "Net")]
    [InlineData("Sales/SalesStatisticsPage.razor", "Net")]
    [InlineData("Sales/SalesProfitabilityPage.razor", "Gross")]
    [InlineData("Purchase/PurchaseStatusPage.razor", "ForPurchase(_viewType)")]
    [InlineData("Purchase/PurchaseRankingPage.razor", "Net")]
    [InlineData("Purchase/PurchaseStatisticsPage.razor", "Net")]
    public void Screens_TellWhetherReturnsAreOut(string page, string note)
    {
        var code = Page(page);
        const string N = "HitPan.Web.Services.ReturnNotes.";
        Assert.Contains($">@{N}{note}</span></MudText>", code);
        Assert.Contains($"{{{N}InSubtitle({N}{note})}}총 ", code);
    }
}
