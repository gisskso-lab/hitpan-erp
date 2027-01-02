using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>화면에 보이는 것과 실제로 처리되는 것이 달라지는 자리(20270102). 실제 화면을 띄운 확인은 개발 PC에서 따로 했다.</summary>
public sealed class LateAnswerScreenGateTests
{
    [Fact(DisplayName = "대신 출근 — 목록이 바뀌어도 고른 직원의 이름이 보이고(@key), 목록에서 빠지면 고른 것을 비운다")]
    public void ProxyEmployee_NameAndChoiceStayTogether()
    {
        var page = Screen("HR", "HrAttendancePage.razor");
        Assert.Equal(2, Regex.Matches(page, @"<MudSelectItem @key=""e\.EmployeeId"" Value=""@e\.EmployeeId"">").Count);
        Assert.DoesNotContain("<MudSelectItem Value=\"@e.EmployeeId\"", page, StringComparison.Ordinal);
        Assert.Contains("Value=\"_onlyNoAccount\" ValueChanged=\"OnOnlyNoAccountChanged\"", page, StringComparison.Ordinal);
        Assert.Matches(@"_onlyNoAccount = on;\s*if \(ProxyCandidates\.All\(e => e\.EmployeeId != _proxyEmployeeId\)\) _proxyEmployeeId = string\.Empty;", page);
    }

    [Fact(DisplayName = "상품 특별단가 — 고를 때 앞 줄을 치우고, 늦게 온 앞 상품의 답은 버리고, 누른 때의 상품에만 적는다")]
    public void ItemSpecialPrice_LateAnswerDropped()
    {
        var page = Screen("Items", "ItemSpecialPricePage.razor");
        Assert.Matches(@"_selectedItem = item;[^}]*?_prices = new\(\);\s*_turn\+\+;", page);
        Assert.Single(Regex.Matches(page, @"ItemsApi\.GetSpecialPricesAsync\("));
        Assert.Matches(@"var turn = \+\+_turn;\s*var prices = await ItemsApi\.GetSpecialPricesAsync\(item\.ItemId\);\s*if \(turn != _turn\) return;\s*_prices = prices;", page);
        Assert.DoesNotMatch(@"await ItemsApi\.\w+Async\(_selectedItem", Regex.Replace(page, @"(?m)^\s*//.*$", ""));
        Assert.Equal(2, Regex.Matches(page, @"Disabled=""@\(_selectedItem is null \|\| _loading \|\| _saving \|\| !_canView\)""").Count);
        Assert.Equal(2, Regex.Matches(page, @"if \(ReferenceEquals\(shown, _prices\)\) await LoadPricesAsync\(target\);").Count);
        Assert.Contains("if (!ReferenceEquals(shown, _prices))", page, StringComparison.Ordinal);
        Assert.Contains("else if (_loading || _saving)", page, StringComparison.Ordinal);
        Assert.Contains("Disabled=\"_saving\"", page, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "업체 특별단가 — 고를 때 앞 줄을 치우고, 늦게 온 앞 업체의 답은 버리고, 누른 때의 업체에만 적는다")]
    public void PartnerSpecialPrice_LateAnswerDropped()
    {
        var page = Screen("Partners", "SpecialPricePage.razor");
        Assert.Matches(@"Items = new\(\);\s*_originals = new\(\);\s*_turn\+\+;\s*_loading = !string\.IsNullOrEmpty\(SelectedPartnerId\);\s*if \(_loading\) await LoadAsync\(\);", page);
        Assert.Equal(2, Regex.Matches(page, @"var turn = \+\+_turn;\s*var rows = await SpService\.TryGetAsync\(SelectedPartnerId\);\s*if \(turn != _turn\) return;").Count);
        Assert.Contains("SpService.SaveWithMessageAsync(partnerId,", page, StringComparison.Ordinal);
        Assert.Contains("SpService.DeleteWithMessageAsync(partnerId,", page, StringComparison.Ordinal);
        // 확인 창보다 먼저 업체와 목록을 적어 두고, 창이 닫힌 뒤 목록이 바뀌었으면 그만둔다. 받거나 저장하는 동안에는 적지 못한다.
        Assert.Equal(2, Regex.Matches(page, @"var partnerId = SelectedPartnerId;\s*var shown = Items;\s*var result = await DialogService\.").Count);
        Assert.Equal(2, Regex.Matches(page, @"if \(ScreenChanged\(shown\)\) return;").Count);
        Assert.DoesNotContain("partnerId == SelectedPartnerId", page, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Matches(page, @"Disabled=""@\(_loading \|\| _saving\)""").Count);
        Assert.Contains("@if (_loading || _saving)", page, StringComparison.Ordinal);
        Assert.Contains("Disabled=\"_saving\"", page, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "지급 관리 — 늦게 온 앞 조회의 답은 버리고, 「받는 중」은 마지막 조회만 끈다(미지급금 · 지급 이력)")]
    public void Payment_LateAnswerDropped()
    {
        var page = Screen("Finance", "PaymentPage.razor");
        Assert.Matches(@"var turn = \+\+_summaryTurn;\s*var loaded = await CollSvc\.LoadPayablesAsync\(\);\s*if \(turn != _summaryTurn\) return;", page);
        Assert.Matches(@"var turn = \+\+_historyTurn;\s*var loaded = await CollSvc\.LoadPaymentsAsync\(\);\s*if \(turn != _historyTurn\) return;", page);
        Assert.Equal(2, Regex.Matches(page, @"await LoadSummaryAsync\(\);\s*(//[^\n]*\s*)*if \(wait != _waitTurn\) return;").Count);
        Assert.Equal(2, Regex.Matches(page, @"_loading = false;").Count);
        Assert.Equal(2, Regex.Matches(page, @"if \(wait == _waitTurn\) _loading = false;").Count);
    }

    [Fact(DisplayName = "결재라인 — [설정]을 누르면 앞 문서의 줄을 치우고, 마지막에 누른 것의 답만 받고, 받는 중이거나 못 읽었으면 저장하지 않는다")]
    public void ApprovalLines_LateAnswerDropped()
    {
        var page = Screen("Settings", "ApprovalSettingsPage.razor");
        Assert.Matches(@"var turn = \+\+_turn;\s*_lines = new\(\);", page);
        Assert.Matches(@"if \(turn != _turn\) return;\s*_linesFailed = existing is null;", page);
        Assert.Contains("if (_editingDocType is null || LinesClosed) return;", page, StringComparison.Ordinal);
        Assert.Matches(@"private void AddLine\(\)\s*\{\s*if \(LinesClosed\) return;", page);
        Assert.Contains("private bool LinesClosed => _linesLoading || _linesFailed;", page, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Matches(page, "Disabled=\"LinesClosed\"").Count);
    }

    [Fact(DisplayName = "사원관리 — 마지막에 고른 사원의 상세와 휴가를 모두 받은 뒤 바꾸고, 여는 동안에는 쓰는 일을 받지 않는다")]
    public void Employee_LateAnswerDropped()
    {
        var code = Screen("Settings", "EmployeePage.razor.cs");
        Assert.Matches(@"GetListAsync\(employeeId\)\.ConfigureAwait\(false\);\s*if \(turn != _turn\) return;\s*ShowEmployee\(employeeId, detail, leaves\);", code);
        Assert.Contains("if (turn == _turn) ShowLeaves(leaves);", code, StringComparison.Ordinal);
        Assert.Matches(@"private void StartCreateMode\(\)\s*\{\s*_turn\+\+;", code);
        foreach (var write in new[] { "SaveAsync", "DeleteAsync", "ResignAsync", "SavePermissionsAsync", "CreateLeaveAsync", "ApproveLeaveAsync", "RejectLeaveAsync" })
            Assert.Matches($@"private async Task {write}\(\)\s*\{{\s*if \(_opening\) return;", code);
        var page = Screen("Settings", "EmployeePage.razor");
        Assert.Equal(7, Regex.Matches(page, @"Disabled=""(_opening""|@\(_opening \|\|)").Count);
        Assert.Equal(2, Regex.Matches(page, @"@\(CardName\)").Count);
    }

    [Theory(DisplayName = "전표 화면 — 마지막에 고른 전표만 열고, 여는 동안과 쓰는 동안에는 쓰는 일을 받지 않는다")]
    [InlineData("Purchase/PurchaseReceiptPage", 1, "SaveAsync CopyAsync DeleteConfirmAsync ConvertToReturnAsync ConfirmAsync", "OpenListAsync CancelAsync")]
    [InlineData("Purchase/PurchaseOrderPage", 1, "SaveAsync CopyAsync DeleteConfirmAsync ConvertToReceiptAsync", "OpenListAsync CancelAsync")]
    [InlineData("Purchase/ReturnPage", 1, "SaveAsync CopyAsync DeleteConfirmAsync ConfirmReturnAsync CancelReturnAsync", "OpenListAsync CancelAsync")]
    [InlineData("Sales/QuotationPage", 1, "SaveAsync CopyAsync DeleteConfirmAsync ConvertToSalesOrderAsync", "OpenListPopupAsync CancelAsync")]
    [InlineData("Sales/SalesOrderPage", 1, "SaveAsync CopyAsync DeleteConfirmAsync ConvertToDeliveryAsync", "OpenListAsync CancelAsync")]
    [InlineData("Sales/DeliveryPage", 2, "Save CopyAsync DeleteConfirm CancelConfirmedAsync ConfirmReturnAsync CancelReturnAsync IssueCreditNoteAsync IssueTaxInvoiceForCurrentAsync OpenTaxInvoice OpenReturn", "OpenListPopup Cancel")]
    public void Voucher_LateAnswerDropped(string screen, int loads, string writes, string moves)
    {
        var at = screen.Split('/');
        var page = Screen(at[0], at[1] + ".razor");
        var behind = Path.Combine(Root(), "src", "HitPan.Web", "Pages", at[0], at[1] + ".razor.cs");
        var code = page + (File.Exists(behind) ? Screen(at[0], at[1] + ".razor.cs") : "");
        foreach (var write in writes.Split(' '))
            Assert.Matches($@"private async Task {write}\(\)\s*\{{\s*using var write = _door\.Write\(\);\s*if \(write is null\) return;", code);
        foreach (var move in moves.Split(' '))
            Assert.Matches($@"private async Task {move}\(\)\s*\{{\s*if \(_door\.Writing\) return;", code);
        // 여는 함수마다 문을 열고, 답이 온 뒤 차례가 지났으면 화면에 넣지 않는다.
        Assert.Equal(loads, Regex.Matches(code, @"using var open = _door\.Open\(").Count);
        Assert.True(Regex.Matches(code, @"if \(open\.Late\) return false;").Count >= loads);
    }

    [Fact(DisplayName = "재고 이송 — 가용수량의 답이 오기 전에 품목이나 창고를 다시 고르면 앞 답을 버린다")]
    public void StockTransfer_LateAnswerDropped()
    {
        var page = Screen("Stock", "StockTransferPage.razor");
        Assert.Contains("var turn = ++_turn;", page, StringComparison.Ordinal);
        Assert.Contains("if (turn != _turn || !ReferenceEquals(item, _selectedItem)) return;", page, StringComparison.Ordinal);
        Assert.Contains("if (turn != _turn) return;", page, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "퇴사 처리 — 서버가 거절한 까닭이 화면까지 온다")]
    public async Task Resign_ServerReasonReachesScreen()
    {
        const string why = "대표 계정과 이어진 사원은 퇴사 처리할 수 없습니다.";
        // 화면 쪽 서비스는 서버 쪽과 이름이 같아, 빌드된 화면 묶음에서 꺼내 부른다.
        var bin = new DirectoryInfo(AppContext.BaseDirectory);
        var type = Assembly.LoadFrom(Path.Combine(Root(), "src", "HitPan.Web", "bin", bin.Parent!.Name, "net8.0", "HitPan.Web.dll"))
            .GetType("HitPan.Web.Services.EmployeeService", true)!;
        var svc = Activator.CreateInstance(type,
            new HttpClient(new Answer(HttpStatusCode.BadRequest, $$"""{"error":"{{why}}"}""")) { BaseAddress = new Uri("http://t/") },
            Activator.CreateInstance(typeof(NullLogger<>).MakeGenericType(type)));
        var call = (Task)type.GetMethod("ResignAsync")!.Invoke(svc, ["e1", null, null, CancellationToken.None])!;
        await call;
        var answer = (ITuple)call.GetType().GetProperty("Result")!.GetValue(call)!;
        Assert.Null(answer[0]);
        Assert.Equal(why, answer[1]);
        Assert.Contains("Snackbar.Add(error ?? ", Screen("Settings", "EmployeeResignDialog.razor"), StringComparison.Ordinal);
    }

    private sealed class Answer(HttpStatusCode code, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "application/json"), RequestMessage = request });
    }

    private static string Screen(params string[] path)
        => File.ReadAllText(Path.Combine([Root(), "src", "HitPan.Web", "Pages", .. path])).Replace("\r\n", "\n");

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "src", "HitPan.sln"))) dir = dir.Parent;
        return dir.FullName;
    }
}
