using System.Text.RegularExpressions;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>영수증 — 못 바꾸는 때의 단추와 까닭.</summary>
public sealed partial class ScreenWordsGateTests
{
    [Fact(DisplayName = "영수증 — 승인한 결재자가 있으면 바꾸는 단추 대신 까닭을 보인다. 두 화면이 서버가 준 값을 넘긴다")]
    public void 영수증_단추()
    {
        var cell = Web("Components", "Common", "ReceiptCell.razor");
        Assert.Matches(@"@if \(CanChange && Locked\)\s*\{\s*<MudText [^>]*>승인한 결재자가 있어 영수증을 바꿀 수 없습니다</MudText>\s*\}\s*else if \(CanChange\)\s*\{\s*<MudFileUpload", cell);
        Assert.Single(Regex.Matches(cell, "<MudFileUpload "));
        foreach (var page in new[] { Web("Pages", "Finance", "ExpensesPage.razor"), Web("Pages", "HR", "HrExpenseRequestPage.razor") })
            Assert.Contains(" Locked=\"@context.ReceiptLocked\"", Regex.Match(page, @"<HitPan\.Web\.Components\.Common\.ReceiptCell .*?/>", RegexOptions.Singleline).Value, StringComparison.Ordinal);
    }
}
