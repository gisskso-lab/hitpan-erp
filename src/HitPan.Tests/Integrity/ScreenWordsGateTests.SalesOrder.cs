using System.Text.RegularExpressions;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>결함 96 — 수주서 [취소].</summary>
public sealed partial class ScreenWordsGateTests
{
    [Fact(DisplayName = "수주서 취소 🔴 저장된 수주서는 수주서 입구로 다시 읽고, 못 읽으면 「취소했습니다」라고 하지 않고 고치던 내용을 둔다")]
    public void 수주서_취소()
    {
        var code = Web("Pages", "Sales", "SalesOrderPage.razor.cs");
        var cancel = Regex.Match(code, @"private async Task CancelAsync\(\)(.*?)\n    \}", RegexOptions.Singleline).Groups[1].Value;
        Assert.DoesNotContain("DeliveryService.", cancel, StringComparison.Ordinal);
        // 읽기에 실패하면 그 자리에서 끝난다 — 아래의 「변경 없음」 표시와 완료 글로 내려가지 않는다
        Assert.Matches(@"_draft\.Id\)\)\s*\{[^{}]*await LoadOrderAsync\(_draft\.Id, ""변경사항을 취소했습니다\.""\);\s*return;\s*\}", cancel);

        var load = Regex.Match(code, @"private async Task<bool> LoadOrderAsync\(string orderId, string\? done = null\)(.*?)\n    \}", RegexOptions.Singleline).Groups[1].Value;
        Assert.Matches(@"GetSalesOrderDetailAsync\(orderId\);\s*if \(open\.Late\) return false;\s*if \(detail is null\)\s*\{\s*Snackbar\.Add\(""수주서를 불러오지 못했습니다\."", Severity\.Error\);\s*return false;", load);
        Assert.Contains("Snackbar.Add(done ?? $\"[{detail.OrderNo}] 불러왔습니다.\", Severity.Info);", load, StringComparison.Ordinal);
    }
}
