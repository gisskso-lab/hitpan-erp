using System.Text.RegularExpressions;
using HitPan.Web.Helpers;
using HitPan.Web.Services;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>결함 16 — 어음 · 카드 · 은행 · 경비 화면: 권한 거절은 오류 띠를 켜지 않고 「볼 권한이 없습니다」로, 다른 고장은 오류로 남긴다.</summary>
public sealed partial class StaffPermissionDoorGateTests
{
    /// <summary>화면이 부르는 목록 읽기 하나 → (줄 수, 거절인가, 오류 기록). 오류 기록이 화면 아래 노란 띠를 켠다.</summary>
    private static async Task<(int Rows, bool Denied, string Error)> ReadListAsync(string screen, int status, string body)
    {
        using var http = new HttpClient(new CannedAnswer(status, body)) { BaseAddress = new Uri("http://localhost/") };
        var fin = new BillsCardsBankService(http);
        var before = Console.Error;
        using var captured = new StringWriter();
        Console.SetError(TextWriter.Synchronized(captured));
        try
        {
            var (rows, denied) = screen switch
            {
                "bills" => Count(await fin.ListBillsAsync("R", null, DateTime.Today, null)),
                "card-payments" => Count(await fin.ListCardPaymentsAsync(null, DateTime.Today)),
                "bank-transactions" => Count(await fin.ListBankTxAsync(null, null, null)),
                "expenses" => Count(await new FinanceClientService(http).GetExpensesAsync()),
                _ => throw new ArgumentOutOfRangeException(nameof(screen))
            };
            return (rows, denied, captured.ToString());
        }
        finally
        {
            Console.SetError(before);
        }

        static (int, bool) Count<T>((List<T> Items, bool Denied, bool Failed) r) => (r.Items.Count, r.Denied);
    }

    [Theory(DisplayName = "결함 16 🔴 목록 읽기 — 거절(403)은 오류 기록 없이 「못 봄」 · 서버 고장과 끊김은 지금처럼 오류 기록 · 진짜 0건은 「못 봄」이 아님")]
    [InlineData("bills", "[Bills.List]", "{\"billId\":\"b1\"}")]
    [InlineData("card-payments", "[Cards.List]", "{\"cardPaymentId\":\"c1\"}")]
    [InlineData("bank-transactions", "[Bank.List]", "{\"txType\":\"1\"}")]
    [InlineData("expenses", "[FinanceService.GetExpensesAsync]", "{\"expenseId\":\"e1\"}")]
    public async Task 결함16_거절과_고장(string screen, string mark, string row)
    {
        foreach (var body in new[] { "", "{\"message\":\"회계를 볼 권한이 없습니다.\"}" })
        {
            var denied = await ReadListAsync(screen, 403, body);
            Assert.Equal((0, true), (denied.Rows, denied.Denied));
            Assert.DoesNotContain(mark, denied.Error, StringComparison.Ordinal);
        }

        foreach (var (status, body) in new[] { (500, ""), (502, "<html></html>"), (401, ""), (0, ""), (200, "{") })
        {
            var broken = await ReadListAsync(screen, status, body);
            Assert.Equal((0, false), (broken.Rows, broken.Denied));
            Assert.Contains(mark, broken.Error, StringComparison.Ordinal);
        }

        var empty = await ReadListAsync(screen, 200, "[]");
        Assert.Equal((0, false), (empty.Rows, empty.Denied));
        Assert.DoesNotContain(mark, empty.Error, StringComparison.Ordinal);
        Assert.Equal(1, (await ReadListAsync(screen, 200, "[" + row + "]")).Rows);
    }

    [Theory(DisplayName = "결함 16 🔴 네 화면 — 서버가 거절하는 사람에게 「볼 권한이 없습니다」가 보이고, 숫자 칸을 0으로 보이지 않는다")]
    [InlineData("BillsPage.razor", "/api/finance/bills", 4, "어음이 없습니다")]
    [InlineData("CardPaymentsPage.razor", "/api/finance/card-payments", 3, "카드 결제 내역이 없습니다")]
    [InlineData("BankTransactionsPage.razor", "/api/finance/bank-transactions", 4, "거래 내역이 없습니다")]
    [InlineData("ExpensesPage.razor", "/api/finance/expenses", 0, "등록된 경비가 없습니다")]
    public async Task 결함16_네_화면(string file, string url, int cards, string emptyText)
    {
        // 서버 문 — 「회계」 조회. 화면이 켜 달라고 말하는 칸과 같다.
        using var host = await StartHostAsync();
        using var client = host.GetTestClient();
        Assert.Equal(403, await CallAsync(client, "GET", url, "none", "User"));
        Assert.Equal(DoorPassedStatus, await CallAsync(client, "GET", url, OnlyPrefix + "ACCOUNTING:view", "User"));
        Assert.Contains("볼 권한이 없습니다", MenuDenied.View("ACCOUNTING"), StringComparison.Ordinal);
        Assert.Contains("「회계」 조회", MenuDenied.View("ACCOUNTING"), StringComparison.Ordinal);

        var page = WebText("Pages", "Finance", file);
        // 읽을 때마다 거절인지도 함께 받는다
        var reads = Regex.Matches(page, @"\(?_items\b[^=;\n]*= await FinSvc\.").Select(m => m.Value).ToList();
        Assert.NotEmpty(reads);
        Assert.All(reads, r => Assert.Equal("(_items, _denied, _failed) = await FinSvc.", r));
        // 빈 표 자리 — 거절이면 안내, 아니면 원래 글
        var empty = Regex.Match(page, @"<NoRecordsContent>(.*?)</NoRecordsContent>", RegexOptions.Singleline).Groups[1].Value;
        Assert.Matches(new Regex(@"@if \(_denied\)\s*\{\s*<NoPermissionView Text=""@\(HitPan\.Web\.Helpers\.MenuDenied\.View\(""ACCOUNTING""\)\)"" InDialog=""true"" />\s*\}\s*else if \(_failed\)\s*\{\s*<LoadFailedState [^>]*/>\s*\}\s*else\s*\{[^}]*"
            + Regex.Escape(emptyText)), empty);
        // 숫자 칸 — 거절이면 「-」
        var values = Regex.Matches(page, @"Label=""[^""]*"" Value=""@(.*)"" />").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(cards, values.Count);
        Assert.All(values, v => Assert.StartsWith("(_denied || _failed ? \"-\" : ", v, StringComparison.Ordinal));
        if (cards == 0) Assert.Contains("표시: @(_denied || _failed ? \"-\" : ", page, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "결함 16 🔴 회계장부 — 거절은 오류 기록 없이 「못 봄」이고 까닭을 보인다 · 다른 고장은 지금처럼 오류 기록 · 진짜 0건은 「못 봄」이 아님")]
    public async Task 결함16_회계장부()
    {
        const string mark = "[AccountService.GetTrialBalanceAsync]";
        static async Task<(int? Rows, bool Denied, string Error)> ReadAsync(int status, string body)
        {
            using var http = new HttpClient(new CannedAnswer(status, body)) { BaseAddress = new Uri("http://localhost/") };
            var before = Console.Error;
            using var captured = new StringWriter();
            Console.SetError(TextWriter.Synchronized(captured));
            try
            {
                var (data, denied) = await new AccountService(http).GetTrialBalanceAsync(DateTime.Today, DateTime.Today);
                return (data?.Rows.Count, denied, captured.ToString());
            }
            finally
            {
                Console.SetError(before);
            }
        }

        foreach (var body in new[] { "", "{\"message\":\"회계를 볼 권한이 없습니다.\"}" })
        {
            var denied = await ReadAsync(403, body);
            Assert.Equal((null, true), (denied.Rows, denied.Denied));
            Assert.DoesNotContain(mark, denied.Error, StringComparison.Ordinal);
            Assert.DoesNotContain("시산표", denied.Error, StringComparison.Ordinal);
        }
        foreach (var (status, body) in new[] { (500, ""), (502, "<html></html>"), (401, ""), (0, ""), (200, "{") })
        {
            var broken = await ReadAsync(status, body);
            Assert.Equal((null, false), (broken.Rows, broken.Denied));
            Assert.Contains(mark, broken.Error, StringComparison.Ordinal);
        }
        Assert.Equal((0, false, ""), await ReadAsync(200, "{\"rows\":[]}"));

        using var host = await StartHostAsync();
        using var client = host.GetTestClient();
        Assert.Equal(403, await CallAsync(client, "GET", "/api/finance/trial-balance", "none", "User"));
        Assert.Equal(DoorPassedStatus, await CallAsync(client, "GET", "/api/finance/trial-balance", OnlyPrefix + "ACCOUNTING:view", "User"));

        // 화면 — 거절이면 표도 숫자도 없이 안내만. 고장 글에는 권한 이야기를 섞지 않는다
        var page = WebText("Pages", "Finance", "TrialBalancePage.razor");
        Assert.Contains("(_data, _denied) = await AccSvc.GetTrialBalanceAsync(_from, _to);", page, StringComparison.Ordinal);
        Assert.Matches(@"else if \(_denied\)\s*\{\s*<HitPan\.Web\.Components\.Common\.NoPermissionView Text=""@\(HitPan\.Web\.Helpers\.MenuDenied\.View\(""ACCOUNTING""\)\)"" InDialog=""true"" />\s*\}\s*else if \(_data is null\)", page);
        Assert.DoesNotContain("권한이 없거나", page, StringComparison.Ordinal);
    }
}
