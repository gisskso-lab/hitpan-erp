using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using HitPan.Web.Helpers;
using HitPan.Web.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261231 결함 96 — 인쇄 · 엑셀이 표와 같은가. 머리글의 기간은 표가 읽은 기간이고, 쪽을 나눈 출납장은 모든 줄이 나온다.
/// 화면(razor)은 글자만 본다. 정말 종이에 다 나오는지는 화면을 띄워 봐야 안다.
/// </summary>
public sealed class CashbookPrintGateTests
{
    [Fact(DisplayName = "결함 96 머리글의 기간 — 조회한 기간이고, 못 읽었으면 앞 기간을 적지 않는다")]
    public void Period_IsWhatWasLoaded()
    {
        DateTime? from = new DateTime(2026, 12, 1), to = new DateTime(2026, 12, 31);
        var shown = new ShownPeriod();
        shown.Loaded((from, to));
        from = new DateTime(2020, 1, 1);   // 날짜 칸만 바꾸고 조회하지 않음
        Assert.Equal("2026-12-01 ~ 2026-12-31", $"{shown}");
        shown.Loaded((from, null));
        Assert.Equal("2020-01-01 ~ ", $"{shown}");
        shown.Failed();
        Assert.Equal("조회하지 못함", $"{shown}");
    }

    [Fact(DisplayName = "결함 96 출납장을 못 읽은 것과 0건을 가른다")]
    public async Task Cashbook_FailedIsNotEmpty()
    {
        string? asked = null;
        async Task<int?> CountAsync(HttpStatusCode status, string body, DateTime? from, DateTime? to)
            => (await new FinanceClientService(new HttpClient(new Reply(status, body, u => asked = u)) { BaseAddress = new Uri("http://test/") }).LoadCashbookAsync(from, to))?.Count;
        Assert.Equal(0, await CountAsync(HttpStatusCode.OK, "[]", new DateTime(2026, 12, 1), new DateTime(2026, 12, 31)));
        Assert.Equal("/api/finance/cashbook?from=2026-12-01&to=2026-12-31", asked);
        Assert.Null(await CountAsync(HttpStatusCode.BadGateway, "x", null, null));
        Assert.Equal("/api/finance/cashbook", asked);
    }

    [Fact(DisplayName = "결함 96 인쇄 · 엑셀을 뽑는 화면은 날짜 칸이 아니라 표가 읽은 기간을 머리글에 쓴다(글자)")]
    public void Screens_UseShownPeriod()
    {
        var screens = ExportScreens().Where(s => s.Text.Contains("DateTime? _from")).ToList();
        Assert.True(screens.Count >= 15, $"기간이 있는 화면 {screens.Count}곳");
        var wrong = screens.Where(s => Regex.IsMatch(s.Text, @"\{_from:yyyy-MM-dd\} ~") || !s.Text.Contains("{_shown}")
            || Regex.Matches(s.Text, @"_shown\.Loaded\(asked\);").Count != (s.Text.Contains("_viewType == \"doc\"") ? 2 : 1)
            || !s.Text.Contains("var asked = (_from, _to);")
            || Regex.IsMatch(s.Text, @"catch \(Exception[^}]*_(reportData|data) = new\(\);(?!\s*_shown\.Failed\(\);)")).Select(s => s.Name).ToList();
        Assert.True(wrong.Count == 0, string.Join(" · ", wrong));
    }

    [Fact(DisplayName = "결함 96 쪽을 나눈 표를 인쇄하는 화면 — 출납장 · 상품 · 업체 · 수금 이력은 모든 줄을 인쇄한다(글자)")]
    public void Screens_PagedTables()
    {
        var page = ExportScreens().Single(s => s.Name == "CashbookPage.razor").Text;
        Assert.Contains("GridExport.PrintAllRowsAsync(_table, _items.Count, \"현금출납장\", $\"{_shown} · 총 {_items.Count:N0}건\")", page);
        Assert.Contains("<MudTable @ref=\"_table\" Items=\"_items\"", page);
        Assert.DoesNotContain("Virtualize=", page);

        var items = ExportScreens().Single(s => s.Name == "Items.razor").Text;
        Assert.Contains("GridExport.PrintAllRowsAsync(_table, _items.Count, \"상품 마스터\",", items);
        Assert.Contains("@bind-RowsPerPage=\"_pageSize\"", items);   // 고정값이면 다시 그릴 때 도로 접힌다

        foreach (var (name, table, title) in new[] { ("Partners.razor", "_table", "업체 마스터"), ("CollectionPage.razor", "_historyTable", "수금 이력") })
        {
            var text = ExportScreens().Single(s => s.Name == name).Text;
            Assert.Contains($"GridExport.PrintFetchedRowsAsync({table}, ", text);
            Assert.Contains($"rows => _printRows = rows, \"{title}\"", text);
            Assert.Matches(@"Async\(TableState state, CancellationToken ct\)\s*\{(\s*//[^\n]*)*\s*if \(_printRows is \{ \} held\) return ", text);
        }

        // 쪽을 나누면서 그냥 인쇄하는 화면이 늘면 빨강이다. 수금 화면의 하나는 쪽을 나누지 않은 미수금 표다.
        Assert.Equal(new[] { "CollectionPage.razor" },
            ExportScreens().Where(s => s.Text.Contains("GridExport.PrintAsync") && s.Text.Contains("<MudTablePager")).Select(s => s.Name));
        Assert.DoesNotContain(ExportScreens(), s => s.Text.Contains("Virtualize="));

        var print = File.ReadAllText(Path.Combine(WebRoot(), "Services", "GridExportService.cs")).ReplaceLineEndings("\n");
        Assert.Matches(@"(?s)PrintAllRowsAsync\(MudTableBase table.*table\.SetRowsPerPage\(count\);\s*await Task\.Delay\(1\);.*await PrintAsync\(title, subtitle\);.*finally.*table\.SetRowsPerPage\(rowsPerPage\);\s*table\.NavigateTo\(page\);", print);
        Assert.Matches(@"(?s)PrintFetchedRowsAsync<T>.*if \(!all\.Ok\) \{[^}]*return; \}\s*hold\(all\.Items\);.*await table\.ReloadServerData\(\);.*await PrintAsync\(title, subtitle\(all\.Items\.Count\)\);.*finally\s*\{\s*hold\(null\);\s*await table\.ReloadServerData\(\);", print);
    }

    private static List<(string Name, string Text)> ExportScreens() => Directory
        .EnumerateFiles(Path.Combine(WebRoot(), "Pages"), "*.razor", SearchOption.AllDirectories)
        .Select(f => (Path.GetFileName(f), File.ReadAllText(f).ReplaceLineEndings("\n")))
        .Where(s => s.Item2.Contains("GridExport.Print", StringComparison.Ordinal)).ToList();

    private static string WebRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "src", "HitPan.Web", "Pages"))) return Path.Combine(dir.FullName, "src", "HitPan.Web");
        throw new DirectoryNotFoundException("src/HitPan.Web");
    }

    private sealed class Reply(HttpStatusCode status, string body, Action<string> seen) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            seen(request.RequestUri!.PathAndQuery);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
