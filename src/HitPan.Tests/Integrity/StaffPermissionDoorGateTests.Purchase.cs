using System.Text.RegularExpressions;
using HitPan.Web.Helpers;
using HitPan.Web.Services;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>🔴 20261229 결함 3 — 매입 · 발주 · 매입반품과 매입 쪽 현황의 권한 확인(DB 불필요). 문 전수는 G-1 · G-2 · G-13 이 함께 본다.</summary>
public sealed partial class StaffPermissionDoorGateTests
{
    [Fact(DisplayName = "결함 3 🔴 「매입명세서」 조회만 켠 직원 — 반품현황 전표별 · 업체별은 열리고 저장은 막힘 · 권한 0 직원은 모두 막힘")]
    public async Task 매입_조회만_켠_직원()
    {
        using var host = await StartHostAsync();
        using var client = host.GetTestClient();
        foreach (var url in new[] { "/api/purchase/returns", "/api/reports/returns?view=partner" })
        {
            Assert.Equal(DoorPassedStatus, await CallAsync(client, "GET", url, OnlyPrefix + "PURCHASE:view", "User"));
            Assert.Equal(DoorPassedStatus, await CallAsync(client, "GET", url, "owner", "TenantAdmin"));
            foreach (var role in new[] { "User", "purchase_manager", "TenantAdmin" }) // 역할 이름만으로는 열리지 않는다
                Assert.Equal(403, await CallAsync(client, "GET", url, "none", role));
        }
        Assert.Equal(403, await CallAsync(client, "POST", "/api/purchase/receipts", OnlyPrefix + "PURCHASE:view", "User"));
    }

    /// <summary>손으로 적은 표: 화면 · 누르면 불리는 함수 · 단추를 감싼 조건 · 서버 주소 · 그 문을 여는 칸.</summary>
    [Theory(DisplayName = "결함 3 🔴 매입 화면 단추 — 서버가 받아 주는 사람에게만 그린다(단추를 감싼 조건 · 실제 요청 문 둘 다)")]
    [InlineData("Pages/Purchase/PurchaseOrderPage.razor", "SaveAsync", "_order.CanSave(_isNew)", "POST", "/api/purchase/orders", "PURCHASE_ORDER:create")]
    [InlineData("Pages/Purchase/PurchaseOrderPage.razor", "SaveAsync", "_order.CanSave(_isNew)", "PUT", "/api/purchase/orders/x1", "PURCHASE_ORDER:update")]
    [InlineData("Pages/Purchase/PurchaseOrderPage.razor", "DeleteConfirmAsync", "_order.CanDelete(_isNew)", "DELETE", "/api/purchase/orders/x1", "PURCHASE_ORDER:delete")]
    [InlineData("Pages/Purchase/PurchaseOrderPage.razor", "ConvertToReceiptAsync", "_purchase.Actions.Create", "POST", "/api/purchase/orders/x1/convert-to-receipt", "PURCHASE:create")]
    [InlineData("Pages/Purchase/PurchaseOrderPage.razor", "OpenListAsync", "_order.CanView", "GET", "/api/purchase/orders", "PURCHASE_ORDER:view")]
    [InlineData("Pages/Purchase/PurchaseReceiptPage.razor", "SaveAsync", "_purchase.CanSave(_isNew)", "POST", "/api/purchase/receipts", "PURCHASE:create")]
    [InlineData("Pages/Purchase/PurchaseReceiptPage.razor", "SaveAsync", "_purchase.CanSave(_isNew)", "PUT", "/api/purchase/receipts/x1", "PURCHASE:update")]
    [InlineData("Pages/Purchase/PurchaseReceiptPage.razor", "DeleteConfirmAsync", "_purchase.CanDelete(_isNew)", "DELETE", "/api/purchase/receipts/x1", "PURCHASE:delete")]
    [InlineData("Pages/Purchase/PurchaseReceiptPage.razor", "ConfirmAsync", "_purchase.Actions.Update", "POST", "/api/purchase/receipts/x1/confirm", "PURCHASE:update")]
    [InlineData("Pages/Purchase/PurchaseReceiptPage.razor", "ConvertToReturnAsync", "_purchase.Actions.Create", "POST", "/api/purchase/receipts/x1/convert-to-return", "PURCHASE:create")]
    [InlineData("Pages/Purchase/ReturnPage.razor", "SaveAsync", "CanSaveReturn", "POST", "/api/purchase/returns", "PURCHASE:create")]
    [InlineData("Pages/Purchase/ReturnPage.razor", "SaveAsync", "CanSaveReturn", "PUT", "/api/purchase/returns/x1", "PURCHASE:update")]
    [InlineData("Pages/Purchase/ReturnPage.razor", "DeleteConfirmAsync", "CanDeleteReturn", "DELETE", "/api/purchase/returns/x1", "PURCHASE:delete")]
    [InlineData("Pages/Purchase/ReturnPage.razor", "ConfirmReturnAsync", "CanConfirmReturn", "POST", "/api/purchase/returns/x1/confirm", "PURCHASE:update")]
    [InlineData("Pages/Purchase/ReturnPage.razor", "CancelReturnAsync", "CanCancelReturn", "POST", "/api/purchase/returns/x1/cancel", "PURCHASE:delete")]
    [InlineData("Pages/Purchase/ReturnPage.razor", "LoadFromReceiptAsync", "_purchase.CanView", "GET", "/api/purchase/receipts", "PURCHASE:view")]
    [InlineData("Components/Purchase/PurchaseOrderList.razor", "BulkConvertToReceiptAsync", "_purchase.Actions.Create", "POST", "/api/purchase/orders/x1/convert-to-receipt", "PURCHASE:create")]
    [InlineData("Components/Purchase/PurchaseOrderList.razor", "BulkDeleteAsync", "_order.Actions.Delete", "DELETE", "/api/purchase/orders/x1", "PURCHASE_ORDER:delete")]
    [InlineData("Components/Purchase/PurchaseOrderList.razor", "DeleteOneAsync(context)", "_order.Actions.Delete", "DELETE", "/api/purchase/orders/x1", "PURCHASE_ORDER:delete")]
    [InlineData("Components/Purchase/PurchaseReceiptList.razor", "BulkConfirmAsync", "_purchase.Actions.Update", "POST", "/api/purchase/receipts/x1/confirm", "PURCHASE:update")]
    [InlineData("Components/Purchase/PurchaseReceiptList.razor", "ConfirmOneAsync(context)", "_purchase.Actions.Update", "POST", "/api/purchase/receipts/x1/confirm", "PURCHASE:update")]
    [InlineData("Components/Purchase/PurchaseReceiptList.razor", "BulkConvertToReturnAsync", "_purchase.Actions.Create", "POST", "/api/purchase/receipts/x1/convert-to-return", "PURCHASE:create")]
    [InlineData("Components/Purchase/PurchaseReceiptList.razor", "BulkDeleteAsync", "_purchase.Actions.Delete", "DELETE", "/api/purchase/receipts/x1", "PURCHASE:delete")]
    [InlineData("Components/Purchase/PurchaseReceiptList.razor", "DeleteOneAsync(context)", "_purchase.Actions.Delete", "DELETE", "/api/purchase/receipts/x1", "PURCHASE:delete")]
    [InlineData("Components/Purchase/PurchaseReturnList.razor", "BulkDeleteAsync", "ReturnAccess.Actions.Delete", "DELETE", "/api/purchase/returns/x1", "PURCHASE:delete")]
    [InlineData("Components/Purchase/PurchaseReturnList.razor", "DeleteOneAsync(context)", "ReturnAccess.Actions.Delete", "DELETE", "/api/purchase/returns/x1", "PURCHASE:delete")]
    public async Task 매입_단추와_서버_문이_같다(string file, string click, string condition, string verb, string url, string slot)
    {
        var text = WebText(file.Split('/'));
        var button = text.IndexOf("OnClick=\"" + click + "\"", StringComparison.Ordinal);
        if (button < 0) button = text.IndexOf("OnClick=\"@(() => " + click + ")\"", StringComparison.Ordinal);
        Assert.True(button > 0, $"{file} 에 {click} 단추가 없다.");
        Assert.Contains(EnclosingConditions(text, button), c => c == condition || c.EndsWith("&& " + condition, StringComparison.Ordinal));

        using var host = await StartHostAsync();
        using var client = host.GetTestClient();
        Assert.Equal(DoorPassedStatus, await CallAsync(client, verb, url, "owner", "TenantAdmin"));
        Assert.Equal(DoorPassedStatus, await CallAsync(client, verb, url, OnlyPrefix + slot, "User"));
        Assert.Equal(403, await CallAsync(client, verb, url, "none", "purchase_manager"));
    }

    [Theory(DisplayName = "결함 3 🔴 화면이 읽는 매입 판정 — 대표는 모두 참 · 직원은 켠 칸만 · 못 읽으면 조회는 참(서버가 판정) · 단추는 감춤")]
    [InlineData(true, null, true, true, true, true, true)]
    [InlineData(false, "{\"viewMenus\":[\"PURCHASE\"],\"menuActions\":{}}", true, true, false, false, false)]
    [InlineData(false, "{\"viewMenus\":[],\"menuActions\":{\"PURCHASE\":{\"create\":true}}}", false, true, true, false, false)]
    [InlineData(false, "{\"viewMenus\":[\"PURCHASE\"],\"menuActions\":{\"PURCHASE\":{\"update\":true}}}", true, true, false, true, false)]
    [InlineData(false, "{\"viewMenus\":[\"PURCHASE\"],\"menuActions\":{\"PURCHASE\":{\"delete\":true}}}", true, true, false, false, true)]
    [InlineData(false, "{\"viewMenus\":[\"PURCHASE_ORDER\"],\"menuActions\":{\"PURCHASE_ORDER\":{\"create\":true,\"update\":true,\"delete\":true}}}", false, false, false, false, false)]
    [InlineData(false, "{\"viewMenus\":null,\"menuActions\":null}", true, true, false, false, false)]
    [InlineData(false, null, true, true, false, false, false)]
    public void 매입_화면_판정(bool isOwner, string? json, bool view, bool open, bool saveNew, bool saveOld, bool delete)
    {
        var web = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        var me = json is null ? null : System.Text.Json.JsonSerializer.Deserialize<UsersLevelModel>(json, web);
        var a = MenuAccessModel.Of(me, isOwner, "PURCHASE");
        Assert.Equal((view, open, saveNew, saveOld, delete), (a.CanView, a.CanOpen, a.CanSave(true), a.CanSave(false), a.CanDelete(false)));
        Assert.True(a.CanDelete(true)); // 저장 전 전표는 화면만 비운다
    }

    [Theory(DisplayName = "결함 3 🔴 매입 화면 열 곳 — 조회가 없으면 자료를 부르기 전에 멈추고 안내 한 장을 그린다")]
    [InlineData("Pages/Purchase/PurchaseOrderPage", "!_order.CanOpen", "PURCHASE_ORDER")]
    [InlineData("Pages/Purchase/PurchaseReceiptPage", "!_purchase.CanOpen", "PURCHASE")]
    [InlineData("Pages/Purchase/PurchaseOrderStatusPage", "!_canView", "PURCHASE_ORDER")]
    [InlineData("Pages/Purchase/PurchaseStatusPage", "!_canView", "PURCHASE")]
    [InlineData("Pages/Purchase/PurchaseRankingPage", "!_canView", "PURCHASE")]
    [InlineData("Pages/Purchase/PurchaseStatisticsPage", "!_canView", "PURCHASE")]
    [InlineData("Pages/Purchase/ReturnStatusPage", "!_canView", "PURCHASE")]
    [InlineData("Pages/Mobile/MobilePurchaseOrderPage", "!_canView", "PURCHASE_ORDER")]
    [InlineData("Pages/Mobile/MobilePurchaseReceiptPage", "!_canView", "PURCHASE")]
    [InlineData("Pages/Mobile/MobileReturnPage", "!_canView", "PURCHASE")]
    public void 매입_화면_문(string page, string denied, string menu)
    {
        var razor = WebText((page + ".razor").Split('/'));
        Assert.Matches(@"@if \(" + Regex.Escape(denied) + @"\)\n\{\n(\s*@\*[^\n]*\*@\n)?\s*<HitPan\.Web\.Components\.Common\.NoPermissionView />\n\s*return;\n\}", razor);

        var codePath = Path.Combine(new[] { RepoRoot(), "src", "HitPan.Web" }.Concat((page + ".razor.cs").Split('/')).ToArray());
        var code = File.Exists(codePath) ? File.ReadAllText(codePath).Replace("\r\n", "\n") : razor;
        var init = code[code.IndexOf("protected override async Task OnInitializedAsync()", StringComparison.Ordinal)..];
        init = init[..init.IndexOf("\n    }", StringComparison.Ordinal)];
        var ask = init.IndexOf($"(AuthState, \"{menu}\"", StringComparison.Ordinal);
        var stop = init.IndexOf($"if ({denied}) return;", StringComparison.Ordinal);
        Assert.True(ask > 0 && ask < stop, "권한을 먼저 묻고, 없으면 멈춰야 한다.");
        foreach (var load in new[] { "SearchAsync()", "LoadAsync()", "ItemsApi." })
            Assert.False(init[..stop].Contains(load, StringComparison.Ordinal), $"{load} 를 권한 확인보다 먼저 부른다.");
    }

    [Fact(DisplayName = "결함 3 🔴 반품 화면 — 매입반품 단추는 「매입명세서」 칸, 판매반품 단추는 「거래명세서」 칸(확정 = 수정 · 취소 = 삭제) · 화면은 닫지 않음")]
    public void 반품_화면의_단추_규칙()
    {
        var code = WebText("Pages", "Purchase", "ReturnPage.razor.cs");
        Assert.Contains("private bool CanSaveReturn => ReturnAccess.CanSave(_isNew);", code, StringComparison.Ordinal);
        Assert.Contains("private bool CanDeleteReturn => ReturnAccess.CanDelete(_isNew);", code, StringComparison.Ordinal);
        Assert.Contains("private bool CanConfirmReturn => ReturnAccess.Actions.Update;", code, StringComparison.Ordinal);
        Assert.Contains("private bool CanCancelReturn => ReturnAccess.Actions.Delete;", code, StringComparison.Ordinal);
        Assert.Contains("private MenuAccessModel ReturnAccess => IsSalesReturnLines ? _delivery : _purchase;", code, StringComparison.Ordinal); // 결함 97
        Assert.Contains("private MenuAccessModel ReturnAccess => IsSalesReturn ? _delivery : _purchase;", WebText("Components", "Purchase", "PurchaseReturnList.razor.cs"), StringComparison.Ordinal);

        var razor = WebText("Pages", "Purchase", "ReturnPage.razor");
        Assert.DoesNotContain("NoPermissionView", razor, StringComparison.Ordinal);
        Assert.Matches(@"@if \(!IsSalesReturnLines && !_purchase\.CanView\)\n\s*\{\n[^}]*NoPurchaseViewText", razor);
        Assert.Contains("_denied = loaded.Denied;", WebText("Components", "Purchase", "PurchaseReturnList.razor.cs"), StringComparison.Ordinal);
    }

    [Fact(DisplayName = "결함 3 🔴 권한표 — 서버가 보는 줄은 모두 화면에 보인다(「매입명세서」 · 「발주서」 포함) · 매입 줄 설명")]
    public void 서버가_보는_줄은_모두_보인다()
    {
        var page = WebText("Pages", "Settings", "PermissionPage.razor.cs");
        var start = page.IndexOf("EnforcedMenus = new(", StringComparison.Ordinal);
        var lines = page[start..page.IndexOf("};", start, StringComparison.Ordinal)].Split('\n').Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal));
        var shown = Regex.Matches(string.Join('\n', lines), "\"([A-Z_]+)\"").Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        var served = ApiDoor.ReadAll().SelectMany(d => d.Slots).Select(m => m.Split(':')[0]).Distinct(StringComparer.Ordinal).ToList();
        foreach (var code in new[] { "QUOTATION", "SALES_ORDER", "DELIVERY", "TAX_INVOICE", "STOCK", "PARTNER" }) Assert.Contains(code, served); // 20261230 결함 97
        Assert.Contains("PURCHASE", served);
        Assert.Contains("PURCHASE_ORDER", served);
        Assert.Empty(served.Except(shown, StringComparer.Ordinal));
        Assert.Contains("(\"PURCHASE_ORDER\", \"발주서\")", page, StringComparison.Ordinal);
        Assert.Contains("(\"PURCHASE\", \"매입명세서\")", page, StringComparison.Ordinal);
        Assert.Equal("수정 = 고침 · 확정, 삭제 = 지우기 · 반품 취소", StaffViewRule.MenuRowNote("PURCHASE"));
        Assert.Null(StaffViewRule.MenuRowNote("PURCHASE_ORDER"));
    }
}
