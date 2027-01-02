using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using HitPan.Web.Models;
using HitPan.Web.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261229 결함 29 · 38 · 39 — 반품 화면의 확정 앞 검사, 단가 고르기, 줄 지우기, 파손 표시. DB 를 쓰지 않는다.</summary>
public sealed class ReturnScreenRuleTests
{
    // ── 결함 29 ────────────────────────────────────────────

    [Theory(DisplayName = "결함 29 고친 내용이 저장되지 않았으면 확정을 막고, 저장된 확정 전 반품만 지나간다")]
    [InlineData("draft", false, true)]
    [InlineData("Draft", false, true)]
    [InlineData("draft", true, false)]
    [InlineData("Draft", true, false)]
    [InlineData("confirmed", false, false)]
    [InlineData("Canceled", false, false)]
    [InlineData(null, false, false)]
    public void ConfirmGuard(string? status, bool unsaved, bool expected)
    {
        Assert.Equal(expected, ReturnConfirmGuard.CanConfirm(status, unsaved));
        if (unsaved) Assert.Contains("저장한 뒤 확정하세요", ReturnConfirmGuard.BlockText(status, unsaved));
    }

    [Theory(DisplayName = "결함 29 반품을 확정하는 세 화면이 모두 서버를 부르기 전에 같은 검사를 한다")]
    [InlineData("Purchase/ReturnPage.razor.cs", "_status")]
    [InlineData("Sales/SalesReturnPage.razor.cs", "_status")]
    [InlineData("Sales/DeliveryPage.razor", "_draft.Status")]
    public void ConfirmScreens_CallGuardFirst(string page, string status)
    {
        var body = Method(Page(page), "private async Task ConfirmReturnAsync()");
        var guard = body.IndexOf($"ReturnConfirmGuard.BlockText({status}, _hasUnsavedChanges)", StringComparison.Ordinal);
        Assert.True(guard >= 0, $"{page} 에 확정 앞 검사가 없습니다.");
        Assert.True(guard < body.IndexOf("ConfirmSalesReturnAsync(", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "결함 34 반품을 확정하면 옛 내용을 비우고 서버에서 다시 읽는다 — 원 계산서가 있는데 없다고 묻지 않는다")]
    public void DeliveryPage_ReloadsReturnAfterConfirm()
        => Assert.Matches(
            @"var id = _draft\.Id;[\s\S]*_draft\.Status = ""confirmed"";[\s\S]*_openedReturn = null;[\s\S]*await LoadReturnToGrid\(id\);\s*$",
            Method(Page("Sales/DeliveryPage.razor"), "private async Task ConfirmReturnAsync()"));

    [Theory(DisplayName = "결함 29 저장된 반품에서 [취소]를 누르면 서버에서 다시 읽는다 — 화면 수량을 그대로 둔 채 고친 표시만 끄지 않는다")]
    [InlineData("Purchase/ReturnPage.razor.cs", "private async Task CancelAsync()", @"else\s*\{\s*await LoadReturnAsync\(_draft\.Id[^;]*;\s*return;")]
    [InlineData("Sales/SalesReturnPage.razor.cs", "private async Task CancelAsync()", @"else\s*\{\s*await LoadReturnAsync\(_draft\.Id\);\s*return;")]
    [InlineData("Sales/DeliveryPage.razor", "private async Task Cancel()", @"if \(_isOpenedReturn[^\n]*\)\s*\{\s*await LoadReturnToGrid\(_draft\.Id\);\s*return;")]
    public void CancelButton_ReloadsSavedReturn(string page, string method, string pattern)
        => Assert.Matches(pattern, Method(Page(page), method));

    [Fact(DisplayName = "결함 29 반품처리 저장은 전표가 가진 거래처 번호를 먼저 쓰고, 없는 이름으로 바꾸면 옛 번호를 비운다")]
    public void ReturnPage_UsesPartnerIdFirst()
    {
        var code = Page("Purchase/ReturnPage.razor.cs");
        var save = Method(code, "private async Task SaveAsync()");
        Assert.Matches(@"var partnerId = _draft\.PartnerId;\s*if \(string\.IsNullOrWhiteSpace\(partnerId\)", save);
        Assert.Matches(@"else\s*\{\s*_draft\.PartnerId = null;", Method(code, "private async Task OnPartnerChangedAsync(string value)"));
    }

    [Theory(DisplayName = "결함 29 반품 사유나 사유 상세만 바꿔도 고친 전표로 친다")]
    [InlineData("Purchase/ReturnPage.razor.cs", "Purchase/ReturnPage.razor", "ReturnReasonChanged=\"OnReturnReasonChanged\"", "ReturnReasonMemoChanged=\"OnReturnReasonMemoChanged\"")]
    [InlineData("Sales/DeliveryPage.razor", "Sales/DeliveryPage.razor", "ValueChanged=\"OnReturnReasonChanged\"", "ValueChanged=\"OnReturnReasonMemoChanged\"")]
    public void ReasonChange_MarksDirty(string code, string markup, string reason, string memo)
    {
        Assert.Contains(reason, Page(markup));
        Assert.Contains(memo, Page(markup));
        Assert.Contains("MarkDirty();", Method(Page(code), "private void OnReturnReasonChanged(string? value)"));
        Assert.Contains("MarkDirty();", Method(Page(code), "private void OnReturnReasonMemoChanged(string? value)"));
        Assert.Contains("ReturnReasonMemoChanged.InvokeAsync(v)", TestSource.Read("src", "HitPan.Web", "Components", "Purchase", "PurchaseReturnGrid.razor"));
    }

    // ── 결함 38 ────────────────────────────────────────────

    [Fact(DisplayName = "결함 38 판매반품은 판매단가, 매입반품은 매입단가를 채운다")]
    public void UnitPrice_FollowsReturnKind()
    {
        var item = new ItemListModel { SalePrice = 10_000m, PurchasePrice = 5_000m };
        Assert.Equal(10_000m, ReturnLineRule.UnitPrice(isSalesReturn: true, item));
        Assert.Equal(5_000m, ReturnLineRule.UnitPrice(isSalesReturn: false, item));
    }

    [Fact(DisplayName = "결함 38 두 줄 가운데 체크한 한 줄만 지워지고 번호를 다시 매긴다. 다 지우면 빈 줄 하나, 체크가 없으면 그대로")]
    public void RemoveChecked()
    {
        var lines = new List<DeliveryLineModel>
        {
            new() { No = 1, ItemId = "A", IsSelected = true }, new() { No = 2, ItemId = "B" }, new() { No = 3, IsPlaceholder = true, IsSelected = true },
        };
        Assert.Equal(1, ReturnLineRule.RemoveChecked(lines));
        Assert.Equal(new[] { ("B", 1, false), ("", 2, true) }, lines.Select(l => (l.ItemId, l.No, l.IsPlaceholder)));
        Assert.Equal(0, ReturnLineRule.RemoveChecked(lines));

        var one = new List<DeliveryLineModel> { new() { No = 1, ItemId = "A", IsSelected = true } };
        Assert.Equal(1, ReturnLineRule.RemoveChecked(one));
        var blank = Assert.Single(one);
        Assert.True(blank.IsPlaceholder);
    }

    [Fact(DisplayName = "결함 38 반품유형을 바꾸면 채워 둔 단가를 비운다")]
    public void ClearPrices()
    {
        var lines = new List<DeliveryLineModel> { new() { UnitPrice = 5_000m }, new() { UnitPrice = 0m }, new() { IsPlaceholder = true } };
        Assert.Equal(1, ReturnLineRule.ClearPrices(lines));
        Assert.All(lines, l => Assert.Equal(0m, l.UnitPrice));
        Assert.Equal(0, ReturnLineRule.ClearPrices(lines));
    }

    [Fact(DisplayName = "결함 38 반품 줄 표가 유형을 받아 단가 · 업체 단가 · 사유 목록을 가르고, 두 화면에 [줄 지우기]가 있다")]
    public void Grids_AreWired()
    {
        var grid = TestSource.Read("src", "HitPan.Web", "Components", "Purchase", "PurchaseReturnGrid.razor");
        Assert.Contains("ReturnLineRule.UnitPrice(IsSalesReturn, item)", grid);
        Assert.Contains("isPurchase: !IsSalesReturn", grid);
        Assert.Contains("api/sales/returns/reasons", grid);
        Assert.Contains("line.ChangeItem(item.ItemId)", grid);
        var sales = TestSource.Read("src", "HitPan.Web", "Components", "Sales", "SalesReturnGrid.razor");
        Assert.Contains("ReturnLineRule.UnitPrice(isSalesReturn: true, item)", sales);
        Assert.Contains("isPurchase: false", sales);

        var page = Page("Purchase/ReturnPage.razor");
        Assert.Contains("IsSalesReturn=\"IsSalesReturnLines\"", page);
        Assert.Contains("ValueChanged=\"OnReturnTypeChangedAsync\"", page);
        Assert.Contains("OnClick=\"RemoveCheckedLinesAsync\"", page);
        Assert.Contains("OnClick=\"RemoveCheckedLines\"", Page("Sales/DeliveryPage.razor"));
        Assert.Contains("ReturnLineRule.ClearPrices(_draft.Lines)", Method(Page("Purchase/ReturnPage.razor.cs"), "private async Task OnReturnTypeChangedAsync(string value)"));
    }

    // ── 결함 39 ────────────────────────────────────────────

    [Theory(DisplayName = "결함 39 고쳐 저장할 때 파손 표시 — 사유를 안 바꿨으면 줄의 값 그대로, 바꿨으면 새 사유를 따른다")]
    [InlineData(true, true, "직접 적은 사유", "직접 적은 사유", true)]
    [InlineData(true, false, "defect", "defect", false)]
    [InlineData(true, true, "defect", "customer_return", false)]
    [InlineData(true, false, "customer_return", "defect", true)]
    [InlineData(true, true, "직접 적은 사유", "customer_return", true)]
    [InlineData(false, false, null, "defect", true)]
    [InlineData(false, false, "defect", "defect", true)]
    [InlineData(false, false, null, "customer_return", false)]
    public void IsLoss(bool wasLoaded, bool lineIsLoss, string? before, string? now, bool expected)
        => Assert.Equal(expected, ReturnLineRule.IsLoss(wasLoaded, lineIsLoss, before, now));

    [Fact(DisplayName = "결함 39 파손만 반품하면 「재고에 들어갑니다」라고 알리지 않는다")]
    public void SalesStockText()
    {
        static DeliveryLineModel Line(bool loss) => new() { IsLoss = loss };
        Assert.Equal("반품한 수량이 재고에 들어갑니다.", ReturnLineRule.SalesStockText(new[] { Line(false), new() { IsPlaceholder = true } }));
        Assert.Equal("파손은 팔 수 있는 재고에 안 들어갑니다.", ReturnLineRule.SalesStockText(new[] { Line(true) }));
        Assert.Contains("나머지는 재고에 들어갑니다", ReturnLineRule.SalesStockText(new[] { Line(true), Line(false) }));
    }

    [Fact(DisplayName = "결함 39 저장 코드로 적힌 사유는 한글로 보이고 저장할 때 같은 코드로 돌아간다. 직접 적은 말은 그대로")]
    public void ReasonText_RoundTrips()
    {
        foreach (var code in new[] { "customer_return", "defect", "exchange" })
        {
            var label = ReturnLineRule.ReasonLabel(code)!;
            Assert.DoesNotMatch("[a-z]", label);
            Assert.Contains($"\">{label}<", Page("Sales/DeliveryPage.razor"));
            Assert.Equal(code, ReturnLineRule.ReasonCode(label));
        }

        Assert.Equal("색상 다름", ReturnLineRule.ReasonLabel("색상 다름"));
        Assert.Equal("색상 다름", ReturnLineRule.ReasonCode("색상 다름"));
        Assert.Null(ReturnLineRule.ReasonLabel(null));
    }

    [Fact(DisplayName = "결함 39 연 반품을 고쳐 저장하면 그 전표로 PUT 이 가고 줄 이음 · 파손이 실린다. 거절되면 서버의 한글 까닭만 보인다")]
    public async Task UpdateSalesReturn_SendsPut()
    {
        var web = new Web();
        var api = new DeliveryService(new HttpClient(web) { BaseAddress = new Uri("http://t/") }, NullLogger<DeliveryService>.Instance);
        var payload = new CreateSalesReturnPayload
        {
            PartnerId = "P", DeliveryId = "D1", Items = { new() { ItemId = "I", DeliveryItemId = "L1", Qty = 2m, IsLoss = true } },
        };

        Assert.Equal((true, null), await api.UpdateSalesReturnAsync("R 1", payload));
        Assert.Equal("PUT /api/sales/returns/R%201", web.Sent);
        using var doc = JsonDocument.Parse(web.Body);
        Assert.Equal("D1", doc.RootElement.GetProperty("deliveryId").GetString());
        var line = Assert.Single(doc.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("L1", line.GetProperty("deliveryItemId").GetString());
        Assert.True(line.GetProperty("isLoss").GetBoolean());

        web.Reply = (HttpStatusCode.BadRequest, "{\"message\":\"반품 가능 수량을 넘었습니다.\"}");
        Assert.Equal((false, "반품 가능 수량을 넘었습니다."), await api.UpdateSalesReturnAsync("R1", payload));
        Assert.Equal((false, "반품 가능 수량을 넘었습니다."), await api.ConfirmSalesReturnAsync("R1"));
        Assert.Equal((false, "반품 가능 수량을 넘었습니다."), await api.ConfirmPurchaseReturnAsync("R1"));
        Assert.Equal("반품 가능 수량을 넘었습니다.", (await api.CreateSalesReturnAsync(payload)).Error);
    }

    [Fact(DisplayName = "결함 39 거래명세서 화면 — 연 반품은 고쳐 저장하고, 사유 · 이음을 담아 열고, 매출취소 · 반품하기를 감추고, 다른 전표로 넘어가면 반품 상태를 끈다")]
    public void DeliveryPage_IsWired()
    {
        var page = Page("Sales/DeliveryPage.razor");
        Assert.DoesNotContain("수정은 아직 지원하지 않습니다", page);
        Assert.Contains("DeliveryService.UpdateSalesReturnAsync(returnId, payload)", Method(page, "private async Task SaveReturnAsync("));
        Assert.Matches(@"_draft\?\.Status == ""confirmed"" && !_isReturnMode && _delivery\.Actions\.Delete\)[\s\S]{0,500}CancelConfirmedAsync", page);
        Assert.Matches(@"@if \(!_isReturnMode && _delivery\.Actions\.Create\)\s*\{\s*<MudButton[^>]*\s*OnClick=""OpenReturn""", page);
        Assert.Matches(@"_isOpenedReturn && _draft\?\.Status == ""confirmed"" && _delivery\.Actions\.Delete\)[\s\S]{0,500}OnClick=""CancelReturnAsync""", page);

        var open = Method(page, "private async Task<bool> LoadReturnToGrid(string returnId)");
        foreach (var kept in new[] { "DeliveryItemId = it.DeliveryItemId", "IsLoss = it.IsLoss", "_returnReason = detail.ReturnReason", "_returnSourceId = detail.DeliveryId", "_hasUnsavedChanges = false" })
            Assert.Contains(kept, open);
        foreach (var leave in new[] { "private async Task<bool> LoadOrderToGrid(string orderId)", "private async Task ResetToNewDeliveryAsync()", "private async Task CopyAsync()" })
            Assert.Contains("ClearReturnState();", Method(page, leave));
        Assert.Contains("DeleteReturnAsync()", Method(page, "private async Task DeleteConfirm()"));
    }

    [Fact(DisplayName = "결함 39 반품처리 화면 — 판매반품을 고쳐 저장할 때 원 거래명세서 · 줄 이음 · 파손 · 사유를 되돌려 보낸다")]
    public void ReturnPage_KeepsSalesReturnFields()
    {
        var code = Page("Purchase/ReturnPage.razor.cs");
        var save = Method(code, "private async Task SaveAsync()");
        Assert.Contains("deliveryId = _returnType == \"sales_return\" ? _sourceDeliveryId : null", save);
        Assert.Contains("deliveryItemId = l.DeliveryItemId", save);
        Assert.Contains("returnReason = ReasonToSave", save);
        var load = Method(code, "private async Task<bool> LoadReturnAsync(string returnId, bool isSalesReturn = false, bool announce = true)");
        Assert.Contains("GetSalesReturnDetailForSalesAsync(returnId)", load);
        Assert.Contains("_returnReasonMemo = detail.ReturnReasonMemo", load);
        Assert.Contains("_sourceDeliveryId = null", Method(code, "private void ClearLoadedReturn()"));
    }

    private static string Page(string path) => SourceText.StripComments(TestSource.Read(new[] { "src", "HitPan.Web", "Pages" }.Concat(path.Split('/')).ToArray()));

    private static string Method(string code, string signature)
    {
        code = code.Replace("\r\n", "\n");
        var at = code.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(at >= 0, $"{signature} 를 찾지 못했습니다.");
        return code[at..code.IndexOf("\n    }", at, StringComparison.Ordinal)];
    }

    private sealed class Web : HttpMessageHandler
    {
        public string Sent = "";
        public string Body = "";
        public (HttpStatusCode Code, string Text) Reply = (HttpStatusCode.OK, "{}");

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Sent = $"{request.Method} {request.RequestUri!.AbsolutePath}";
            Body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(Reply.Code) { Content = new StringContent(Reply.Text, Encoding.UTF8, "application/json") };
        }
    }
}
