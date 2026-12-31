using System;
using System.Linq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>판정 21 — 답이 오기 전에 단추를 다시 눌러도 한 번만 보낸다. 시험 묶음이 화면을 담지 않아 글자로만 본다. 동작은 실측 몫이다.</summary>
public sealed class DoublePressGateTests
{
    [Theory(DisplayName = "두 번 누름 — 보내기 전에 잠그고, 어떻게 끝나든 푼다(글자)")]
    [InlineData("Sales/QuotationPage.razor.cs", "ConvertToSalesOrderAsync", "_isConverting")]
    [InlineData("Sales/QuotationPage.razor.cs", "SaveAsync", "_isSaving")]
    [InlineData("Sales/SalesOrderPage.razor.cs", "SaveAsync", "_isSaving")]
    [InlineData("Purchase/PurchaseOrderPage.razor.cs", "SaveAsync", "_isSaving")]
    public void Press_LocksBeforeSend_UnlocksAlways(string page, string method, string flag)
    {
        var text = SourceText.StripComments(TestSource.Read(new[] { "src", "HitPan.Web", "Pages" }.Concat(page.Split('/')).ToArray()));
        var start = text.IndexOf($"private async Task {method}()", StringComparison.Ordinal);
        Assert.True(start >= 0, "함수를 못 찾았다 — 시험이 헛돈다.");
        var body = text[start..text.IndexOf("    private ", start + 20, StringComparison.Ordinal)];

        // 물러나기 → 잠그기 → try → 첫 보내기. 잠근 뒤 try 앞에는 아무것도 없어야 푸는 자리를 건너뛰지 않는다.
        Assert.Matches(@"^[^{]*\{(?:(?!await).)*\bif \((?:_draft is null \|\| )?" + flag + @"\)\s*\{?\s*return;(?:(?!await).)*\b" + flag + @" = true;\s*try\s*\{(?s:.*)\bawait\b",
            body.Replace("\r", "").Replace("\n", " "));
        Assert.Matches(@"finally\s*\{\s*" + flag + @" = false;\s*\}", body);
    }

    [Theory(DisplayName = "저장 안 한 채 전환 — 묻거나 보내기 전에 멈춘다. 옛 수량 · 금액으로 넘어가지 않는다(글자)")]
    [InlineData("Sales/QuotationPage.razor.cs", "ConvertToSalesOrderAsync")]
    [InlineData("Sales/SalesOrderPage.razor.cs", "ConvertToDeliveryAsync")]
    [InlineData("Purchase/PurchaseOrderPage.razor.cs", "ConvertToReceiptAsync")]
    public void Convert_StopsWhenUnsaved(string page, string method)
    {
        var text = SourceText.StripComments(TestSource.Read(new[] { "src", "HitPan.Web", "Pages" }.Concat(page.Split('/')).ToArray()));
        var start = text.IndexOf($"private async Task {method}()", StringComparison.Ordinal);
        Assert.True(start >= 0, "함수를 못 찾았다 — 시험이 헛돈다.");

        Assert.Matches(@"^(?:(?!\bawait\b).)*\bif \(_hasUnsavedChanges(?: && !_isConverted)?\)\s*\{\s*Snackbar\.Add\(ApiErrorText\.UnsavedBeforeConvertText, Severity\.Warning\);\s*return;\s*\}(?s:.*)\bawait\b",
            text[start..].Replace("\r", "").Replace("\n", " "));
    }

    [Theory(DisplayName = "전표를 열기만 했는데 「고침」으로 보지 않는다 — 날짜가 그대로면 바로 돌아간다(글자)")]
    [InlineData("Sales/QuotationPage.razor.cs", "OnQuoteDateChangedAsync", @"_draft is null \|\| value == _draft\.QuoteDate")]
    [InlineData("Sales/QuotationPage.razor.cs", "OnValidUntilChangedAsync", @"_draft is null \|\| value == _draft\.ValidUntil")]
    [InlineData("Sales/SalesOrderPage.razor.cs", "OnOrderDateChangedAsync", @"_draft is null \|\| value == _draft\.SalesDate")]
    [InlineData("Purchase/PurchaseOrderPage.razor.cs", "OnOrderDateChangedAsync", @"_draft is null \|\| value == _draft\.SalesDate")]
    [InlineData("Purchase/PurchaseOrderPage.razor.cs", "OnDeliveryDueDateChangedAsync", @"value == _deliveryDueDate")]
    public void DateChanged_SameValue_IsNotAnEdit(string page, string method, string condition)
    {
        var text = SourceText.StripComments(TestSource.Read(new[] { "src", "HitPan.Web", "Pages" }.Concat(page.Split('/')).ToArray()));
        Assert.Matches(@"Task " + method + @"\(DateTime\? value\)\s*\{\s*if \(" + condition + @"\)\s*\{\s*return;\s*\}", text);
    }
}
