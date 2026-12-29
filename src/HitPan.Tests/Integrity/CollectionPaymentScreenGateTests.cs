using System;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261230 결함 57 · 58 · 59 — 수금 · 지급 화면과 대시보드. <b>글자로만 본다</b>: 시험 프로젝트는 화면(HitPan.Web)을 참조하지 않아
/// 단추를 눌러 볼 수 없다. 화면을 띄워 보는 것은 실측 몫이다. 서버 거절 글이 그대로 오는지는 <c>FirstRoundErpSmallFixGateTests</c>,
/// 실제 DB 로 보는 것은 <c>SalesPurchaseVoucherGateDbTests.MoneyScreens.cs</c>.
/// </summary>
public sealed class CollectionPaymentScreenGateTests
{
    // ── 57 ──────────────────────────────────────────────────────────

    [Theory(DisplayName = "결함 57 남은 돈보다 크면 알리고 나감 — 저장 호출보다 앞이고, 친 숫자를 바꾸는 줄이 없음(글자)")]
    [InlineData("CollectionPage.razor", "ProcessCollectAsync", "_collectAmount", "CreateCollectionWithMessageAsync")]
    [InlineData("PaymentPage.razor", "ProcessPayAsync", "_payAmount", "CreatePaymentWithMessageAsync")]
    public void TooMuch_IsStopped(string file, string method, string amount, string save)
    {
        var body = Body(file, method);
        var stop = Regex.Match(body, $@"if \({amount} > _targetDoc\.Outstanding\) \{{ Snackbar\.Add\(""[^""]*잔액보다 큰 금액은 처리할 수 없습니다\."", Severity\.Warning\); return; \}}");
        Assert.True(stop.Success);
        Assert.True(body.IndexOf(save, StringComparison.Ordinal) > stop.Index);
        Assert.DoesNotMatch($@"{amount}\s*=[^=]", body);
    }

    [Theory(DisplayName = "결함 57 금액 칸에 최댓값 설정이 없음(글자) — 있으면 칸을 벗어날 때 친 숫자가 몰래 바뀐다")]
    [InlineData("CollectionPage.razor")]
    [InlineData("PaymentPage.razor")]
    public void AmountField_HasNoMax(string file)
    {
        var fields = Regex.Matches(Page(file), "<MudNumericField[^>]*>").Select(m => m.Value).ToList();
        Assert.Equal(2, fields.Count);   // 전표 · 이월
        Assert.DoesNotContain(fields, f => f.Contains("Max=", StringComparison.Ordinal));
    }

    // ── 58 ──────────────────────────────────────────────────────────

    [Theory(DisplayName = "결함 58 이력 삭제 — 업체 · 날짜 · 금액을 보이고 묻고, 취소면 나가고, 거절이면 서버 글을 보이고 나가고, 됐을 때만 다시 읽음(글자)")]
    [InlineData("CollectionPage.razor", "CollectionDate", "받을 돈", "DeleteCollectionWithMessageAsync(item.CollectionId)")]
    [InlineData("PaymentPage.razor", "PaymentDate", "줄 돈", "DeletePaymentWithMessageAsync(item.PaymentId)")]
    public void Delete_AsksThenReloads(string file, string date, string money, string call)
    {
        var body = Body(file, "DeleteHistoryAsync");
        var at = 0;
        foreach (var step in new[]
                 {
                     $"{{item.PartnerName}} · {{item.{date}:yyyy-MM-dd}} · {{item.Amount:N0}}원 — 지우면 {money}이 다시 늘고 반대 전표가 적힙니다. 지울까요?",
                     "if (go != true || _processing) return;",
                     call,
                     "if (!result.Ok)",
                     "Snackbar.Add(result.ErrorMessage ??",
                     "return;",
                     "Severity.Success",
                     "await RefreshAfterDeleteAsync();"
                 })
        {
            var found = body.IndexOf(step, at, StringComparison.Ordinal);
            Assert.True(found >= 0, $"{file}: 순서대로 있어야 할 줄이 없다 — {step}");
            at = found + step.Length;
        }
        Assert.Matches(@"finally\s*\{\s*_processing = false;", body);
    }

    [Theory(DisplayName = "결함 58 이력 표에 삭제 단추가 있고, 서버의 삭제 권한과 같은 칸으로 숨김(글자) · 인쇄에는 안 나옴")]
    [InlineData("CollectionPage.razor", "COLLECTION", "DeleteCollection")]
    [InlineData("PaymentPage.razor", "PAYMENT", "DeletePayment")]
    public void DeleteButton_FollowsServerPermission(string file, string menu, string action)
    {
        var page = Page(file);
        Assert.Matches(@"@if \(_actions\.Delete\)\s*\{\s*<MudTd Class=""no-print""[^>]*>\s*<MudButton[^>]*\s+OnClick=""@\(\(\) => DeleteHistoryAsync\(context\)\)"">삭제</MudButton>", page);
        Assert.Matches(@"@if \(_actions\.Delete\)\s*\{\s*<MudTh Class=""no-print""[^>]*>삭제</MudTh>", page);
        Assert.Contains($"GetMenuActionsAsync(AuthState, \"{menu}\")", page, StringComparison.Ordinal);
        Assert.Matches($@"\[RequirePermission\(""{menu}"", ""delete""\)\]\s*public async Task<IActionResult> {action}\(",
            TestSource.Read("src", "HitPan.API", "Controllers", "CollectionController.cs"));
    }

    // ── 55 보완 ─────────────────────────────────────────────────────

    [Theory(DisplayName = "결함 55 보완 전표 목록에 금액 다음 「반품」 칸이 있음(글자) — 금액 − 반품 − 기수금 = 잔액으로 읽힘")]
    [InlineData("CollectionPage.razor", "기수금", "Collected")]
    [InlineData("PaymentPage.razor", "기지급", "Paid")]
    public void DocList_ShowsReturned(string file, string next, string value)
    {
        var page = Page(file);
        Assert.Matches($@">금액\(부가세포함\)</MudTh>\s*<MudTh[^>]*>반품</MudTh>\s*<MudTh[^>]*>{next}</MudTh>", page);
        Assert.Matches($@"@context\.TotalWithVat\.ToString\(""N0""\)</MudTd>\s*<MudTd[^>]*>@context\.Returned\.ToString\(""N0""\)</MudTd>\s*<MudTd[^>]*>@context\.{value}\.", page);
    }

    // ── 59 ──────────────────────────────────────────────────────────

    [Fact(DisplayName = "결함 59 대시보드 — 30일 경과 알림 둘과 연체 순위가 31일 이상 남은 업체만 씀(글자). 없으면 경고 줄이 안 뜸")]
    public void Dashboard_CountsOverdueOnly()
    {
        var page = TestSource.Read("src", "HitPan.Web", "Pages", "Dashboard.razor").Replace("\r\n", "\n");
        Assert.Contains("_overdue = _aging.Where(x => x.IsOver30Days).ToList();", page);
        Assert.Contains("_overdue.Count > 0 ? $\"{_overdue.Count}곳이 30일 경과했어요\"", page);
        Assert.Matches(@"@if \(_canSeeAging == true && _overdue\.Count > 0\)\s*\{\s*<span[^>]*>▲ @\(_overdue\.Count\)곳 30일 경과</span>", page);
        Assert.Contains("Items=\"_overdue\"", page);
        Assert.DoesNotContain("건이 30일", page);
        Assert.DoesNotContain("건 30일", page);
    }

    // ── 받침대 ──────────────────────────────────────────────────────

    private static string Page(string file) => TestSource.Read("src", "HitPan.Web", "Pages", "Finance", file).Replace("\r\n", "\n");

    /// <summary>화면 코드에서 함수 하나의 몸통.</summary>
    private static string Body(string file, string method)
    {
        var m = Regex.Match(Page(file), $@"private async Task {method}\([^)]*\)\n    \{{\n(.*?)\n    \}}\n", RegexOptions.Singleline);
        Assert.True(m.Success, $"{file} 에 {method} 가 없다.");
        return m.Groups[1].Value;
    }
}
