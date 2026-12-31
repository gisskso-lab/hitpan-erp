using System.Net;
using System.Text.RegularExpressions;
using HitPan.Web.Helpers;
using HitPan.Web.Models;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>결함 96 — 화면에 남은 영어와 사실과 다른 글. 부를 수 있는 것은 부르고, 화면 파일은 글이 걸린 자리만 본다. DB 없이 돈다.</summary>
public sealed partial class ScreenWordsGateTests
{
    // ── 상태 · 결제수단 ──

    [Theory(DisplayName = "결함 96 견적 상태 — 서버의 여섯 상태가 모두 한글이고, 견적서 목록의 고르는 칸도 같은 글을 쓴다")]
    [InlineData("draft", "임시저장")]
    [InlineData("submitted", "제출")]
    [InlineData("accepted", "수락")]
    [InlineData("rejected", "거절")]
    [InlineData("expired", "기한만료")]
    [InlineData("converted", "수주전환")]
    public void 견적_상태(string status, string text)
    {
        Assert.Equal(text, StatusLabel.Quotation(status));
        Assert.Equal(text, StatusLabel.Quotation(status.ToUpperInvariant()));

        var select = Regex.Match(Web("Components", "Sales", "QuotationList.razor"), @"Label=""상태"".*?</MudSelect>", RegexOptions.Singleline).Value;
        Assert.Contains($"\"{status}\"", select, StringComparison.Ordinal);
        Assert.Contains("@StatusLabel.Quotation(", select, StringComparison.Ordinal);
        Assert.DoesNotMatch(@">\s*[A-Z][a-z]+\s*</MudSelectItem>", select);
    }

    [Theory(DisplayName = "결함 96 경비 결제수단 — 목록의 글이 등록 칸에서 고르는 글과 같다")]
    [InlineData("card", "법인 신용카드")]
    [InlineData("bank_transfer", "계좌이체 · 체크카드")]   // 20261231 대표 결재 — 체크카드는 바로 빠진다
    [InlineData("cash", "현금")]
    [InlineData("personal", "개인카드")]
    public void 경비_결제수단(string method, string text)
    {
        Assert.Equal(text, new ExpenseModel { PaymentMethod = method }.PaymentMethodText);
        var page = Web("Pages", "Finance", "ExpensesPage.razor");
        Assert.Contains($"<MudSelectItem Value=\"@(\"{method}\")\">{text}</MudSelectItem>", page, StringComparison.Ordinal);
        Assert.Contains("<MudTd>@context.PaymentMethodText</MudTd>", page, StringComparison.Ordinal);
    }

    // ── 표 아래 쪽 넘김 · 인쇄 · 도움말 ──

    [Fact(DisplayName = "결함 96 쪽 넘김 — 모든 화면의 쪽 넘김이 한글 글을 쓴다(새 화면이 빠뜨려도 빨강)")]
    public void 쪽_넘김()
    {
        var pagers = Directory.EnumerateFiles(WebRoot(), "*.razor", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"<MudTablePager\b[^>]*/>", RegexOptions.Singleline).Select(m => (File: Path.GetFileName(f), Tag: m.Value))).ToList();
        Assert.True(pagers.Count >= 5);
        Assert.All(pagers, p =>
        {
            Assert.Contains("RowsPerPageString=\"@HitPan.Web.Helpers.PagerText.RowsPerPage\"", p.Tag, StringComparison.Ordinal);
            Assert.Contains("InfoFormat=\"@HitPan.Web.Helpers.PagerText.Info\"", p.Tag, StringComparison.Ordinal);
        });
        var words = Web("Helpers", "PagerText.cs");
        Assert.Contains("\"한 쪽에 보일 줄 수\"", words, StringComparison.Ordinal);
        Assert.Contains("\"{first_item}-{last_item} / 전체 {all_items}\"", words, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "결함 96 현금출납장 인쇄 — 단추 · 입력 칸 · 기간 칸 · 관리 칸은 종이에 안 나오고, 기간은 머리글 한 줄로 나온다")]
    public void 현금출납장_인쇄()
    {
        var page = Web("Pages", "Finance", "CashbookPage.razor");
        Assert.Matches(@"<div class=""no-print""[^>]*>\s*<MudText Typo=""Typo\.h6"">현금출납장", page);
        Assert.Matches(@"<MudPaper Elevation=""0"" Class=""pa-4 mb-3 no-print hitpan-card"">\s*<MudGrid[^>]*>\s*<MudItem[^>]*>\s*<MudDatePicker Label=""일자""", page);
        Assert.Matches(@"<MudGrid Spacing=""2"" Class=""pa-2 mb-2 no-print"">\s*<MudItem[^>]*><MudDatePicker Label=""시작일""", page);
        Assert.Matches(@"<MudTh Class=""no-print""[^>]*>관리</MudTh>", page);
        Assert.Matches(@"<MudTd Class=""no-print""[^>]*>\s*@if \(_actions\.Delete\)", page);
        Assert.Matches(@"PrintAllRowsAsync\(_table, _items\.Count, ""현금출납장"",\s*\$""\{_shown\}", page);
    }

    [Fact(DisplayName = "결함 96 도움말 — 상위 부서에 못 고르는 부서의 까닭 · 초과근무 수당 금액이 장부에 적힌다는 것")]
    public void 도움말()
    {
        Assert.Matches(@"Label=""상위 부서 \(선택\)""[^>]*HelperText=""자기 부서와 그 아래 부서는 상위 부서로 고를 수 없습니다\.""", Web("Pages", "HR", "HrDepartmentsPage.razor"));
        Assert.Matches(@"Label=""수당 금액\(원\)""[^>]*HelperText=""적으면 승인될 때 회계장부에 적힙니다\. 비워 두어도 됩니다\.""", Web("Pages", "HR", "HrOvertimePage.razor"));
    }

    // ── 도우미 ──

    private static string WebRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "src", "HitPan.Web", "Pages"))) return Path.Combine(dir.FullName, "src", "HitPan.Web");
        throw new DirectoryNotFoundException("src/HitPan.Web");
    }

    private static string Web(params string[] parts) =>
        File.ReadAllText(Path.Combine([WebRoot(), .. parts])).Replace("\r\n", "\n");

    private static HttpClient Http(int status, string body) => new(new Canned(status, body)) { BaseAddress = new Uri("http://localhost/") };

    private sealed class Canned(int status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => status == 0
            ? throw new HttpRequestException("The connection was closed")
            : Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") });
    }
}
