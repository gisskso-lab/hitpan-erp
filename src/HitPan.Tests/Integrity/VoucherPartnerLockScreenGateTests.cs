using System;
using HitPan.Web.Models;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>DC-786 — 앞 전표에서 넘어온 전표는 화면의 업체 칸도 잠기고, 바로 매입은 저장 앞에 발주서가 생긴다고 알린다.</summary>
public sealed class VoucherPartnerLockScreenGateTests
{
    [Theory(DisplayName = "DC-786 네 화면 — 넘어온 전표면 업체 칸을 잠그고 칸 아래에 까닭과 [복사]를 보인다. 잠글지는 서버가 준 값으로 정한다")]
    [InlineData("Sales/QuotationPage.razor", "이미 수주로 넘긴 견적서라 업체를 바꿀 수 없습니다.")]
    [InlineData("Sales/SalesOrderPage.razor", "견적서에서 넘어온 수주서라 업체를 바꿀 수 없습니다.")]
    [InlineData("Sales/DeliveryPage.razor", "수주서에서 넘어온 전표라 업체를 바꿀 수 없습니다. 다른 업체로 내려면 [복사]하세요. 수주서는 새로 만들어집니다.")]
    [InlineData("Purchase/PurchaseReceiptPage.razor", "발주서에서 넘어온 전표라 공급처를 바꿀 수 없습니다. 다른 공급처로 받으려면 [복사]하세요. 발주서는 새로 만들어집니다.")]
    public void Partner_ReadOnlyWithReason(string page, string reason)
    {
        var razor = Page(page);
        var field = razor[razor.IndexOf("<MudAutocomplete T=\"string\" Label=\"", StringComparison.Ordinal)..];
        field = field[..field.IndexOf("/>", StringComparison.Ordinal)];
        Assert.Matches("ReadOnly=\"@?\\(?_(draft\\.PartnerLocked|isConverted)", field);
        Assert.Contains(reason, field);
        Assert.Contains("[복사]", field);
        if (page.StartsWith("Sales/Quotation", StringComparison.Ordinal)) return;
        Assert.Contains("PartnerLocked = detail.PartnerLocked", razor + (page.EndsWith("DeliveryPage.razor", StringComparison.Ordinal) ? "" : Page(page + ".cs")));
    }

    [Fact(DisplayName = "DC-786 매입 화면 — 새 저장 앞에 발주서가 생긴다고 묻고, 저장 번호를 함께 보내고, 생긴 발주번호를 보인다")]
    public void Receipt_AsksAndShowsOrder()
    {
        var code = Page("Purchase/PurchaseReceiptPage.razor.cs");
        var at = 0;
        foreach (var part in new[] { "private async Task SaveAsync()", "발주서가 없는 거래입니다. 발주서를 자동 생성합니다.", "SaveKey = _draft.SaveKey", "PostAsJsonAsync(\"api/purchase/receipts\"", "발주서 {_draft.SourceDocNo} 가 자동 생성되었습니다." })
        {
            var next = code.IndexOf(part, at, StringComparison.Ordinal);
            Assert.True(next >= 0, $"차례에 없음: {part}");
            at = next;
        }
        Assert.Contains("LinkedPurchaseOrderDocumentNo = detail.SourceDocNo", code);
    }

    [Theory(DisplayName = "20270101 명세서 · 매입 화면 — 저장이 끝나기 전에는 [저장]도 [확정]도 다시 받지 않고, 저장이 안 되고 끝나도 풀린다(글자만 봄)")]
    [InlineData("Sales/DeliveryPage.razor", "private async Task Save()", "await SaveAsync();")]
    [InlineData("Purchase/PurchaseReceiptPage.razor.cs", "private async Task SaveAsync()", "await SaveReceiptAsync();")]
    public void Save_OnePressAtATime(string file, string head, string work)
    {
        var code = Page(file).Replace("\r\n", "\n");
        string Body(string method) => code[code.IndexOf(method, StringComparison.Ordinal)..][..code[code.IndexOf(method, StringComparison.Ordinal)..].IndexOf("\n    }", StringComparison.Ordinal)];
        Assert.Matches(@"if \(_isSaving\) return;\s+_isSaving = true;\s+try \{ " + System.Text.RegularExpressions.Regex.Escape(work) + @" \}\s+finally \{ _isSaving = false; \}", Body(head));
        Assert.Contains("if (_isConfirming || _isSaving) return;", Body("private async Task ConfirmAsync()"));
        Assert.DoesNotContain("SaveAsync()", Body("private async Task ConfirmAsync()"));
    }

    [Theory(DisplayName = "DC-786 매입 저장 실패 글 — 이미 저장된 것이면 그 글만, 다른 까닭이면 전과 같이 「저장되지 않았습니다」까지")]
    [InlineData("이미 저장한 전표입니다. 목록에서 확인해 주세요.", "이미 저장한 전표입니다. 목록에서 확인해 주세요.")]
    [InlineData("마감된 기간입니다.", "매입명세서 저장 실패 — 마감된 기간입니다. 저장되지 않았습니다.")]
    public void NotSaved_AlreadySavedSaysOnlyThat(string reason, string shown)
    {
        var read = HitPan.Web.Services.ApiErrorText.Extract(System.Text.Json.JsonSerializer.Serialize(new { message = reason }), 400);
        Assert.Equal(shown, HitPan.Web.Services.ApiErrorText.NotSavedNotice("매입명세서 저장 실패", read));
        Assert.Contains("ApiErrorText.NotSavedNotice(\"매입명세서 저장 실패\", reason)", Page("Purchase/PurchaseReceiptPage.razor.cs"));
    }

    [Theory(DisplayName = "DC-786 잠근 초안의 업체가 앞 전표와 다르면 앞 전표의 업체로 맞춘다. 같거나 안 잠겼거나 확정한 전표는 그대로")]
    [InlineData(true, "draft", "B", true)]
    [InlineData(true, "draft", "A", false)]
    [InlineData(false, "draft", "B", false)]
    [InlineData(true, "confirmed", "B", false)]
    public void Mismatch_AlignsToSource(bool locked, string status, string partner, bool aligned)
    {
        var draft = new DeliveryDraftModel { PartnerLocked = locked, Status = status, PartnerId = partner, SalesCompany = partner, SourcePartnerId = "A" };
        Assert.Equal(aligned, draft.AlignPartnerToSource("A"));
        Assert.Equal(aligned ? "A" : partner, draft.PartnerId);
        Assert.Equal(aligned ? "A" : partner, draft.SalesCompany);
    }

    private static string Page(string file) => SourceText.StripComments(TestSource.Read("src", "HitPan.Web", "Pages", file.Split('/')[0], file.Split('/')[1]));
}
