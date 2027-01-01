using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using HitPan.Web.Models;
using HitPan.Web.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261231 — 돈 기록(경비 · 어음 · 카드 · 은행)을 새로 등록하다 답이 끊기면 「다시 시도」가 아니라 목록부터 보게 하는지. DB 를 쓰지 않는다.</summary>
public sealed class NewMoneySaveUnknownGateTests
{
    private const string Reason = "2026년 9월은 마감된 기간입니다.";

    private static async Task<(bool Ok, string? Message)> AskAsync(string what, HttpMessageHandler answer)
    {
        using var http = new HttpClient(answer) { BaseAddress = new Uri("http://t/") };
        var bank = new BillsCardsBankService(http);
        switch (what)
        {
            case "출납장": var c = await new FinanceClientService(http).CreateCashbookDetailedAsync(new()); return (c.Ok, c.Message);
            case "경비": return await new FinanceClientService(http).CreateExpenseDetailedAsync(new());
            case "경비(영수증)": var e = await new FinanceClientService(http).CreateExpenseReturningIdAsync(new()); return (e.Id is not null, e.Message);
            case "직원 경비": var h = await new HrClientService(http).CreateHrExpenseDetailedAsync(new()); return (h.Ok, h.Result?.Message);
            case "어음": return await bank.CreateBillAsync(new());
            case "카드": return await bank.CreateCardPaymentAsync(new());
            case "은행": return await bank.CreateBankTxAsync(new());
            case "어음 상태": return await bank.UpdateBillStatusAsync("B", new());
            default: throw new ArgumentOutOfRangeException(nameof(what), what, null);
        }
    }

    [Theory(DisplayName = "새로 등록 — 끊김 · 시간 넘김 · 까닭 없는 502/503/504 는 「확인하지 못했습니다」, 서버의 거절은 그 까닭, 못 닿은 것은 앞과 같다")]
    [InlineData("출납장")]
    [InlineData("경비")]
    [InlineData("경비(영수증)")]
    [InlineData("직원 경비")]
    [InlineData("어음")]
    [InlineData("카드")]
    [InlineData("은행")]
    public async Task NewSave_BrokenIsUnknown(string what)
    {
        var unknown = (false, (string?)ApiErrorText.NewSaveUnknownText);
        Assert.Equal(unknown, await AskAsync(what, new Answer(broken: new HttpRequestException("connection reset"))));
        Assert.Equal(unknown, await AskAsync(what, new Answer(broken: new TaskCanceledException("timeout"))));
        foreach (var status in new[] { 502, 503, 504, 520, 524 })
        {
            Assert.Equal(unknown, await AskAsync(what, new Answer((HttpStatusCode)status)));
            Assert.Equal(unknown, await AskAsync(what, new Answer((HttpStatusCode)status, "<html>bad gateway</html>")));
        }

        var said = JsonSerializer.Serialize(new { message = Reason });
        Assert.Equal((false, Reason), await AskAsync(what, new Answer(HttpStatusCode.BadRequest, said)));
        Assert.Equal((false, Reason), await AskAsync(what, new Answer(HttpStatusCode.ServiceUnavailable, said)));
        Assert.Equal((false, ApiErrorText.ForbiddenText), await AskAsync(what, new Answer(HttpStatusCode.Forbidden)));
        Assert.Equal((false, ApiErrorText.ServerUnreachableText), await AskAsync(what, new Answer((HttpStatusCode)530, "<html>tunnel</html>")));
        Assert.True((await AskAsync(what, new Answer(HttpStatusCode.OK, "{\"id\":\"x-1\"}"))).Ok);
    }

    [Theory(DisplayName = "등록은 됐는데 답의 글이 잘려 오면 「등록하지 못했습니다」가 아니라 「확인하지 못했습니다」")]
    [InlineData("경비(영수증)")]
    [InlineData("직원 경비")]
    public async Task NewSave_CutAnswerIsUnknown(string what) =>
        Assert.Equal((false, ApiErrorText.NewSaveUnknownText), await AskAsync(what, new Answer(HttpStatusCode.OK, "{\"id\":\"x-")));

    [Fact(DisplayName = "고치기(어음 상태)는 새 등록의 글을 쓰지 않는다")]
    public async Task Update_IsNotNewSave()
    {
        Assert.Equal((false, ApiErrorText.ServerUnreachableText), await AskAsync("어음 상태", new Answer(broken: new HttpRequestException("reset"))));
        Assert.Equal((false, ApiErrorText.ServerUnreachableText), await AskAsync("어음 상태", new Answer(HttpStatusCode.GatewayTimeout, "<html>x</html>")));
    }

    [Theory(DisplayName = "화면 — 모를 때는 앞에 「못 했습니다」를 붙이지 않고, 목록을 다시 읽고, 적던 것을 남긴 채 이어지는 일(영수증 · 창 닫기)을 하지 않는다")]
    [InlineData("Finance/BillsPage.razor", "message", "LoadAsync")]
    [InlineData("Finance/CardPaymentsPage.razor", "message", "LoadAsync")]
    [InlineData("Finance/BankTransactionsPage.razor", "message", "LoadAsync")]
    [InlineData("Finance/ExpensesPage.razor", "message", "ReloadAsync")]
    [InlineData("HR/HrExpenseRequestPage.razor", "result?.Message", "LoadAsync")]
    public void Screens_UnknownStopsThere(string page, string text, string reload)
    {
        var save = Save(page);
        var notice = save.IndexOf($"못했습니다.\", {text})", StringComparison.Ordinal);
        Assert.True(notice > 0 && save[..notice].EndsWith(page.StartsWith("HR", StringComparison.Ordinal) ? "ApiErrorText.Notice(\"신청하지 " : "ApiErrorText.Notice(\"등록하지 ", StringComparison.Ordinal), page + " 알림이 공통 자리를 쓰지 않는다.");
        Assert.Matches(System.Text.RegularExpressions.Regex.Escape(text) + @" == ApiErrorText\.NewSaveUnknownText\) await " + reload + @"\(\);", save);

        var receipt = save.IndexOf("Receipts.UploadAsync(", StringComparison.Ordinal);
        if (receipt > 0) Assert.Matches(@"\breturn;", save[notice..receipt]);
        else Assert.Contains("if (ok) _dlg = false;", save);
    }

    [Fact(DisplayName = "출납장 화면 — 등록됐는지 모르면 목록을 다시 읽고, 적던 것은 지우지 않는다")]
    public void Cashbook_UnknownReloadsAndKeeps()
    {
        var code = Page("Finance/CashbookPage.razor");
        var from = code.IndexOf("private async Task SendAsync()", StringComparison.Ordinal);
        var send = code[from..code.IndexOf("    private ", from + 20, StringComparison.Ordinal)];
        Assert.Contains("ApiErrorText.Notice(\"등록하지 못했습니다.\", message)", send);
        var unknown = System.Text.RegularExpressions.Regex.Match(send, @"if \(message == ApiErrorText\.NewSaveUnknownText\) await LoadAsync\(\);");
        Assert.True(unknown.Success, "등록됐는지 모를 때 목록을 다시 읽지 않는다.");
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(send, @"_edit = new\(\)"));   // 비우는 것은 등록됐을 때 한 번뿐
        Assert.True(send.IndexOf("_edit = new()", StringComparison.Ordinal) < unknown.Index);
    }

    [Theory(DisplayName = "목록을 못 읽은 것과 없는 것을 가른다 — 고장 · 끊김은 못 읽음, 0건은 없음")]
    [InlineData("직원 경비")]
    [InlineData("경비")]
    [InlineData("어음")]
    [InlineData("카드")]
    [InlineData("은행")]
    public async Task List_FailedIsNotEmpty(string what)
    {
        async Task<bool> FailedAsync(HttpMessageHandler answer)
        {
            using var http = new HttpClient(answer) { BaseAddress = new Uri("http://t/") };
            var bank = new BillsCardsBankService(http);
            return what switch
            {
                "직원 경비" => await new HrClientService(http).GetHrExpensesAsync() is null,
                "경비" => (await new FinanceClientService(http).GetExpensesAsync()).Failed,
                "어음" => (await bank.ListBillsAsync(null, null, null, null)).Failed,
                "카드" => (await bank.ListCardPaymentsAsync(null, null)).Failed,
                _ => (await bank.ListBankTxAsync(null, null, null)).Failed,
            };
        }

        Assert.False(await FailedAsync(new Answer(HttpStatusCode.OK, "[]")));
        Assert.True(await FailedAsync(new Answer(broken: new HttpRequestException("reset"))));
        Assert.True(await FailedAsync(new Answer(HttpStatusCode.BadGateway, "<html></html>")));
        if (what != "직원 경비") Assert.False(await FailedAsync(new Answer(HttpStatusCode.Forbidden)));   // 권한 거절은 따로 알린다
    }

    [Theory(DisplayName = "화면 — 목록을 못 읽으면 「없습니다」 대신 불러오지 못했다고 하고, 답을 기다리는 동안 [등록] · [신청]을 다시 눌러도 한 번만 간다")]
    [InlineData("Finance/BillsPage.razor", "LoadAsync")]
    [InlineData("Finance/CardPaymentsPage.razor", "LoadAsync")]
    [InlineData("Finance/BankTransactionsPage.razor", "LoadAsync")]
    [InlineData("Finance/ExpensesPage.razor", "ReloadAsync")]
    [InlineData("HR/HrExpenseRequestPage.razor", "LoadAsync")]
    public void Screens_FailedListAndOneAtATime(string file, string reload)
    {
        var page = Page(file);
        Assert.Matches(@"(?s)<NoRecordsContent>.*@?if \(_failed\)\s*\{\s*<LoadFailedState Title=""목록을 불러오지 못했습니다""[^>]*OnRetry=""" + reload + @""" />\s*\}\s*else\s*\{.*없습니다.*</NoRecordsContent>", page);
        Assert.Matches(@"<MudButton[^>]*OnClick=""SaveAsync"" Disabled=""@_saving""", page);
        Assert.Matches(@"private async Task SaveAsync\(\)\s*\{\s*if \(_saving\) return;\s*_saving = true;\s*try \{ await SaveOnceAsync\(\); \}\s*finally \{ _saving = false; \}", page);
    }

    private static string Save(string page)
    {
        var code = Page(page);
        var from = code.IndexOf("Task SaveOnceAsync()", StringComparison.Ordinal);
        if (from < 0) from = code.IndexOf("private async Task SaveAsync()", StringComparison.Ordinal);
        var next = code.IndexOf("    private ", from + 20, StringComparison.Ordinal);
        return next < 0 ? code[from..] : code[from..next];
    }

    private static string Page(string page) => SourceText.StripComments(TestSource.Read(new[] { "src", "HitPan.Web", "Pages" }.Concat(page.Split('/')).ToArray()));

    private sealed class Answer(HttpStatusCode status = HttpStatusCode.OK, string body = "", Exception? broken = null) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => broken is null
            ? Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") })
            : Task.FromException<HttpResponseMessage>(broken);
    }
}
