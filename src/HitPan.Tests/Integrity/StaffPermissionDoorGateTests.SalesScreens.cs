using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using HitPan.Web.Helpers;
using HitPan.Web.Models;
using HitPan.Web.Services;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>🔴 20261230 결함 97 — 판매 · 계산서 · 재고 · 업체 특별단가 <b>화면</b>의 권한 확인(DB 불필요).</summary>
/// <remarks>화면은 그려 보지 못하므로 소스 글자로 보고, 화면이 부르는 판정 · 글 · 서비스는 실제로 부른다. 눌러 보는 일은 재실측 몫이다.</remarks>
public sealed partial class StaffPermissionDoorGateTests
{
    private static readonly string[] Cells = { "view", "create", "update", "delete", "export" };
    private static readonly string[] Lines97 = { "QUOTATION", "SALES_ORDER", "DELIVERY", "TAX_INVOICE", "PURCHASE_ORDER", "PURCHASE", "STOCK", "PARTNER" };

    // ── 권한표 ──────────────────────────────────────────────────────

    [Fact(DisplayName = "97 🔴 권한표 — 서버가 보는 칸만 그린다(세금계산서 · 재고현황 · 업체마스터 · 그 밖의 판매 · 매입 줄)")]
    public void 결함97_서버가_보는_칸만_그린다()
    {
        foreach (var menu in Lines97)
            foreach (var cell in new[] { "view", "create", "update", "delete" })
            {
                var works = OneSlot.TryGetValue(menu + ":" + cell, out var keys) && keys.Length > 0;
                Assert.True(StaffViewRule.ShowCell(menu, cell) == works, $"{menu}:{cell} — 서버 {works} · 화면 {!works}");
            }

        Assert.Equal(new[] { "view", "create", "delete", "export" }, Cells.Where(c => StaffViewRule.ShowCell("TAX_INVOICE", c)));
        Assert.Equal(new[] { "view", "create" }, Cells.Where(c => StaffViewRule.ShowCell("STOCK", c)));
        Assert.Equal(new[] { "update", "delete" }, Cells.Where(c => StaffViewRule.ShowCell("partner", c)));
        foreach (var menu in Lines97.Except(new[] { "TAX_INVOICE", "STOCK", "PARTNER" }))
            Assert.All(Cells, c => Assert.True(StaffViewRule.ShowCell(menu, c), menu + ":" + c));
        foreach (var menu in new[] { "ITEM", "BOM", "COLLECTION", "ACCOUNTING", "DASHBOARD" }) // 결함 98 — 서버가 「출력」을 보지 않는 줄
            Assert.Equal(new[] { "view", "create", "update", "delete" }, Cells.Where(c => StaffViewRule.ShowCell(menu, c)));
    }

    [Fact(DisplayName = "97 🔴 전체허용 — 안 그린 칸은 꺼진 채 · 저장돼 있던 옛 값은 그대로 · 전체해제는 안 그린 칸까지 모두 끔")]
    public void 결함97_전체허용과_전체해제()
    {
        static bool[] Of(MenuPermissionModel p) => new[] { p.CanView, p.CanCreate, p.CanUpdate, p.CanDelete, p.CanExport };
        var fresh = Lines97.Append("HR").Select(m => new MenuPermissionModel { MenuCode = m }).ToList();
        StaffViewRule.SetAllMenus(fresh, true);
        foreach (var p in fresh) Assert.Equal(Cells.Select(c => StaffViewRule.ShowCell(p.MenuCode, c)), Of(p));

        var old = new MenuPermissionModel { MenuCode = "PARTNER", CanView = true, CanCreate = true };
        StaffViewRule.SetAllMenus(new[] { old }, true);
        Assert.Equal(new[] { true, true, true, true, false }, Of(old));

        foreach (var p in fresh) p.CanView = p.CanCreate = p.CanUpdate = p.CanDelete = p.CanExport = true;
        StaffViewRule.SetAllMenus(fresh, false);
        Assert.All(fresh, p => Assert.All(Of(p), Assert.False));
    }

    [Theory(DisplayName = "97 🔴 권한 화면 셋 — 다섯 칸을 저마다 ShowCell 로만 가르고, 전체허용 · 줄 설명도 같은 규칙을 쓴다")]
    [InlineData("Pages/Settings/PermissionPage.razor")]
    [InlineData("Pages/Settings/EmployeePage.razor")]
    [InlineData("Pages/UserPermissions.razor")]
    public void 결함97_권한_화면_셋(string file)
    {
        var razor = WebText(file.Split('/'));
        var order = new[] { ("view", "CanView"), ("create", "CanCreate"), ("update", "CanUpdate"), ("delete", "CanDelete"), ("export", "CanExport") };
        foreach (var (cell, field) in order)
            Assert.Matches(@"@if \(HitPan\.Web\.Helpers\.StaffViewRule\.ShowCell\(perm\.MenuCode, """ + cell + @"""\)\)\s*\{\s*<MudCheckBox [^>]*perm\." + field + @"\b", razor);
        Assert.Equal(5, Regex.Matches(razor, @"StaffViewRule\.ShowCell\(").Count);
        Assert.Equal(5, Regex.Matches(razor, @"<MudCheckBox [^>]*perm\.Can(View|Create|Update|Delete|Export)\b").Count);
        Assert.DoesNotContain("ViewOnlyMenu", razor, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "97 🔴 줄 설명 넷과 업데이트 안내 — 정한 글자 그대로이고 화면에 걸려 있다(안내 글이 빠지면 빨강)")]
    public void 결함97_줄_설명과_안내()
    {
        Assert.Equal("업체 특별단가를 맡길 때 켭니다. 수정 = 저장, 삭제 = 지우기. 업체 등록 · 고침 · 삭제는 대표 계정만 합니다.", StaffViewRule.MenuRowNote("PARTNER"));
        Assert.Equal("등록 = 발행 · 마이너스 계산서, 삭제 = 발행 취소. 발행하려면 「거래명세서」 조회도 함께 켜 주세요.", StaffViewRule.MenuRowNote("TAX_INVOICE"));
        Assert.Equal("판매반품 포함. 수정 = 고침 · 확정, 삭제 = 지우기 · 취소. 취소하면 국세청에 보내기 전인 계산서도 함께 취소됩니다.", StaffViewRule.MenuRowNote("DELIVERY"));
        Assert.Equal("등록 = 실사 조정 · 이송", StaffViewRule.MenuRowNote("STOCK"));
        Assert.Equal(
            "판매 · 매입 · 재고 권한을 이제 「권한 설정」에서 사람마다 정합니다. 업데이트한 뒤 맡은 직원에게 「견적서 · 수주서 · 거래명세서(판매반품 포함) · 세금계산서 · 발주서 · 매입명세서 · 재고현황」 칸을 켜 주세요. 켜기 전에는 그 화면을 쓸 수 없습니다. 「등록」을 켤 때는 같은 줄의 「조회」도 함께 켜 주세요. 「세금계산서」는 새로 생긴 칸이라 전에 「전체허용」한 직원도 꺼져 있습니다. 계산서를 발행할 직원은 「세금계산서」의 조회 · 등록과 「거래명세서」의 조회를 함께 켜 주세요. 업체 특별단가는 「업체마스터」의 수정(저장) · 삭제(지우기)를 켠 직원도 할 수 있습니다. 예전에 켜 둔 칸은 그대로 적용되니 함께 확인해 주세요. 문서를 인쇄하거나 엑셀 · PDF로 받거나 메일 · 팩스로 보낼 직원은 그 문서의 「조회」와 「출력」을 함께 켜 주세요.",
            StaffViewRule.UpdateGuide);

        var page = WebText("Pages", "Settings", "PermissionPage.razor");
        Assert.Contains("@HitPan.Web.Helpers.StaffViewRule.UpdateGuide", page, StringComparison.Ordinal);
        Assert.Contains("StaffViewRule.MenuRowNote(perm.MenuCode)", page, StringComparison.Ordinal);
    }

    // ── 막힌 까닭 ───────────────────────────────────────────────────

    [Fact(DisplayName = "97 🔴 막힌 화면의 글 — 권한 설정에 보이는 줄 이름과 켤 칸을 말한다 · 발행 화면은 빠진 칸을 모두 말한다")]
    public void 결함97_막힌_까닭()
    {
        var page = WebText("Pages", "Settings", "PermissionPage.razor.cs");
        foreach (var menu in Lines97)
            Assert.Contains($"(\"{menu}\", \"{MenuDenied.NameOf(menu)}\")", page, StringComparison.Ordinal);

        Assert.Equal("거래명세서를 볼 권한이 없습니다. 대표님께 「권한 설정」에서 「거래명세서」 조회를 켜 달라고 말씀해 주세요.", MenuDenied.View("DELIVERY"));
        Assert.StartsWith("재고현황을 볼 권한이 없습니다.", MenuDenied.View("STOCK"), StringComparison.Ordinal);
        Assert.Contains("「업체마스터」 수정(저장)이나 삭제(지우기)를 켜 달라고", MenuDenied.SpecialPrice(), StringComparison.Ordinal);

        Assert.Null(MenuDenied.InvoiceIssuePage(true, true));
        Assert.Equal(MenuDenied.InvoiceSource(), MenuDenied.InvoiceIssuePage(true, false)); // 세금계산서만 켠 직원
        Assert.Contains("「거래명세서」 조회를 켜 달라고", MenuDenied.InvoiceSource(), StringComparison.Ordinal);
        Assert.Equal(MenuDenied.View("TAX_INVOICE"), MenuDenied.InvoiceIssuePage(false, true));
        Assert.Equal(MenuDenied.View("TAX_INVOICE") + "\n" + MenuDenied.InvoiceSource(), MenuDenied.InvoiceIssuePage(false, false));
    }

    [Theory(DisplayName = "97 🔴 판매 · 계산서 · 재고 · 현황 · 원장 · 휴대폰 화면 — 조회가 없으면 자료를 부르기 전에 멈추고 켤 칸을 알린다")]
    [InlineData("Pages/Sales/QuotationPage", "!_quote.CanOpen", "QUOTATION")]
    [InlineData("Pages/Sales/SalesOrderPage", "!_order.CanOpen", "SALES_ORDER")]
    [InlineData("Pages/Sales/DeliveryPage", "!_delivery.CanOpen", "DELIVERY")]
    [InlineData("Pages/Sales/TaxInvoiceHistoryPage", "!_invoice.CanView", "TAX_INVOICE")]
    [InlineData("Pages/Sales/TaxInvoicePage", "_denied is not null", null)]
    [InlineData("Pages/Sales/QuotationStatusPage", "!_canView", "QUOTATION")]
    [InlineData("Pages/Sales/SalesOrderStatusPage", "!_canView", "SALES_ORDER")]
    [InlineData("Pages/Sales/SalesSummaryPage", "!_canView", "DELIVERY")]
    [InlineData("Pages/Sales/SalesRankingPage", "!_canView", "DELIVERY")]
    [InlineData("Pages/Sales/SalesStatisticsPage", "!_canView", "DELIVERY")]
    [InlineData("Pages/Sales/SalesReturnStatusPage", "!_canView", "DELIVERY")]
    [InlineData("Pages/Items/ItemLedgerPage", "!_canView", "STOCK")]
    [InlineData("Pages/Partners/PartnerLedgerPage", "!_canView", "STOCK")]
    [InlineData("Pages/Stock", "!_canView", "STOCK")]
    [InlineData("Pages/Stock/StockLedgerPage", "!_canView", "STOCK")]
    [InlineData("Pages/Stock/StockTransferStatusPage", "!_canView", "STOCK")]
    [InlineData("Pages/Stock/WarehouseSplitPage", "!_canView", "STOCK")]
    [InlineData("Pages/Stock/StockAdjustPage", "!_stock.CanOpen", "STOCK")]
    [InlineData("Pages/Stock/StockTransferPage", "!_stock.CanOpen", "STOCK")]
    [InlineData("Pages/Mobile/MobileQuotationPage", "!_canView", "QUOTATION")]
    [InlineData("Pages/Mobile/MobileSalesOrderPage", "!_canView", "SALES_ORDER")]
    [InlineData("Pages/Mobile/MobileSalesPage", "!_canView", "DELIVERY")]
    [InlineData("Pages/Mobile/MobileSalesDetailPage", "!_delivery.CanView", "DELIVERY")]
    [InlineData("Pages/Mobile/MobileTaxInvoicePage", "_denied is not null", null)]
    public void 결함97_화면_문(string page, string denied, string? menu)
    {
        var razor = WebText((page + ".razor").Split('/'));
        var text = menu is null ? "@(_denied)" : $"@(HitPan.Web.Helpers.MenuDenied.View(\"{menu}\"))";
        Assert.Matches(@"@if \(" + Regex.Escape(denied) + @"\)\n\{\n(\s*@\*[^\n]*\*@\n)?\s*<HitPan\.Web\.Components\.Common\.NoPermissionView Text=""" + Regex.Escape(text) + @""" />\n\s*return;\n\}", razor);

        var codePath = Path.Combine(new[] { RepoRoot(), "src", "HitPan.Web" }.Concat((page + ".razor.cs").Split('/')).ToArray());
        var code = File.Exists(codePath) ? File.ReadAllText(codePath).Replace("\r\n", "\n") : razor;
        var open = code.IndexOf("protected override async Task OnInitializedAsync()", StringComparison.Ordinal);
        if (open < 0) open = code.IndexOf("protected override async Task OnParametersSetAsync()", StringComparison.Ordinal);
        var init = code[open..];
        init = init[..init.IndexOf("\n    }", StringComparison.Ordinal)];
        var ask = Regex.Match(init, @"\(Auth(State|StateProvider), """ + (menu ?? @"TAX_INVOICE"", ""DELIVERY") + @"""");
        var stop = init.IndexOf($"if ({denied}) return;", StringComparison.Ordinal);
        Assert.True(ask.Success && ask.Index < stop, "권한을 먼저 묻고, 없으면 멈춰야 한다.");
        foreach (var load in new[] { "SearchAsync()", "LoadAsync(", "ItemsApi.", "DeliveryService.", "DeliverySvc.", "Http.Get", "PartnersApi." })
            Assert.False(init[..stop].Contains(load, StringComparison.Ordinal), $"{load} 를 권한 확인보다 먼저 부른다.");
        if (menu is null) Assert.Contains("_denied = HitPan.Web.Helpers.MenuDenied.InvoiceIssuePage(access[0].CanView, access[1].CanView);", init, StringComparison.Ordinal);
    }

    // ── 단추 ────────────────────────────────────────────────────────

    /// <summary>손으로 적은 표: 화면 · 누르면 불리는 함수 · 단추를 감싼 조건 · 서버 주소 · 그 문을 여는 칸.</summary>
    [Theory(DisplayName = "97 🔴 판매 · 계산서 · 재고 · 특별단가 화면 단추 — 서버가 받아 주는 사람에게만 그린다(단추를 감싼 조건 · 실제 요청 문 둘 다)")]
    [InlineData("Pages/Sales/QuotationPage.razor", "SaveAsync", "_quote.CanSave(_isNew)", "POST", "/api/quotations", "QUOTATION:create")]
    [InlineData("Pages/Sales/QuotationPage.razor", "SaveAsync", "_quote.CanSave(_isNew)", "PUT", "/api/quotations/x1", "QUOTATION:update")]
    [InlineData("Pages/Sales/QuotationPage.razor", "DeleteConfirmAsync", "_quote.CanDelete(_isNew)", "DELETE", "/api/quotations/x1", "QUOTATION:delete")]
    [InlineData("Pages/Sales/QuotationPage.razor", "ConvertToSalesOrderAsync", "_canConvertToOrder", "POST", "/api/quotations/x1/convert", "SALES_ORDER:create")]
    [InlineData("Pages/Sales/QuotationPage.razor", "OpenListPopupAsync", "_quote.CanView", "GET", "/api/quotations", "QUOTATION:view")]
    [InlineData("Components/Sales/QuotationList.razor", "BulkConvertToOrderAsync", "_canConvertToOrder", "POST", "/api/quotations/x1/convert", "SALES_ORDER:create")]
    [InlineData("Pages/Sales/SalesOrderPage.razor", "SaveAsync", "_order.CanSave(_isNew)", "POST", "/api/sales/orders", "SALES_ORDER:create")]
    [InlineData("Pages/Sales/SalesOrderPage.razor", "SaveAsync", "_order.CanSave(_isNew)", "PUT", "/api/sales/orders/x1", "SALES_ORDER:update")]
    [InlineData("Pages/Sales/SalesOrderPage.razor", "DeleteConfirmAsync", "_order.CanDelete(_isNew)", "DELETE", "/api/sales/orders/x1", "SALES_ORDER:delete")]
    [InlineData("Pages/Sales/SalesOrderPage.razor", "ConvertToDeliveryAsync", "_canConvertToDelivery", "POST", "/api/sales/orders/x1/convert-to-delivery", "DELIVERY:create")]
    [InlineData("Pages/Sales/SalesOrderPage.razor", "OpenListAsync", "_order.CanView", "GET", "/api/sales/orders", "SALES_ORDER:view")]
    [InlineData("Components/Sales/SalesOrderList.razor", "BulkConfirmAsync", "_delivery.Actions.Update", "POST", "/api/sales/deliveries/bulk-confirm", "DELIVERY:update")]
    [InlineData("Components/Sales/SalesOrderList.razor", "BulkConvertToDeliveryAsync", "_delivery.Actions.Create", "POST", "/api/sales/orders/x1/convert-to-delivery", "DELIVERY:create")]
    [InlineData("Components/Sales/SalesOrderList.razor", "BulkDeleteAsync", "_order.Actions.Delete", "DELETE", "/api/sales/orders/x1", "SALES_ORDER:delete")]
    [InlineData("Components/Sales/SalesOrderList.razor", "DeleteOneAsync(context)", "_order.Actions.Delete", "DELETE", "/api/sales/orders/x1", "SALES_ORDER:delete")]
    [InlineData("Pages/Sales/DeliveryPage.razor", "Save", "_delivery.CanSave(_isNew)", "POST", "/api/sales/deliveries", "DELIVERY:create")]
    [InlineData("Pages/Sales/DeliveryPage.razor", "Save", "_delivery.CanSave(_isNew)", "PUT", "/api/sales/deliveries/x1", "DELIVERY:update")]
    [InlineData("Pages/Sales/DeliveryPage.razor", "DeleteConfirm", "_delivery.CanDelete(_isNew)", "DELETE", "/api/sales/deliveries/x1", "DELIVERY:delete")]
    [InlineData("Pages/Sales/DeliveryPage.razor", "CancelConfirmedAsync", "_delivery.Actions.Delete", "POST", "/api/sales/deliveries/x1/cancel", "DELIVERY:delete")]
    [InlineData("Pages/Sales/DeliveryPage.razor", "CancelReturnAsync", "_delivery.Actions.Delete", "POST", "/api/sales/returns/x1/cancel", "DELIVERY:delete")]
    [InlineData("Pages/Sales/DeliveryPage.razor", "ConfirmReturnAsync", "_delivery.Actions.Update", "POST", "/api/sales/returns/x1/confirm", "DELIVERY:update")]
    [InlineData("Pages/Sales/DeliveryPage.razor", "OpenReturn", "_delivery.Actions.Create", "POST", "/api/sales/returns", "DELIVERY:create")]
    [InlineData("Pages/Sales/DeliveryPage.razor", "OpenTaxInvoice", "_invoice.CanView", "GET", "/api/sales/tax-invoices", "TAX_INVOICE:view")]
    [InlineData("Pages/Sales/DeliveryPage.razor", "OpenListPopup", "_delivery.CanView", "GET", "/api/sales/deliveries", "DELIVERY:view")]
    [InlineData("Components/Sales/SalesListDialog.razor", "IssueInvoiceAsync", "_delivery.Actions.Update", "POST", "/api/sales/deliveries/bulk-confirm", "DELIVERY:update")]
    [InlineData("Components/Sales/SalesListDialog.razor", "IssueElectronic", "_invoice.Actions.Create", "POST", "/api/sales/tax-invoices", "TAX_INVOICE:create")]
    [InlineData("Components/Sales/SalesListDialog.razor", "BulkDeleteAsync", "_delivery.Actions.Delete", "DELETE", "/api/sales/deliveries/x1", "DELIVERY:delete")]
    [InlineData("Pages/Sales/TaxInvoicePage.razor", "BulkEIssueAsync", "_canIssue", "POST", "/api/sales/tax-invoices", "TAX_INVOICE:create")]
    [InlineData("Pages/Purchase/ReturnPage.razor", "ConfirmReturnAsync", "CanConfirmReturn", "POST", "/api/sales/returns/x1/confirm", "DELIVERY:update")]
    [InlineData("Pages/Purchase/ReturnPage.razor", "CancelReturnAsync", "CanCancelReturn", "POST", "/api/sales/returns/x1/cancel", "DELIVERY:delete")]
    [InlineData("Pages/Purchase/ReturnPage.razor", "SaveAsync", "CanSaveReturn", "POST", "/api/sales/returns", "DELIVERY:create")]
    [InlineData("Pages/Purchase/ReturnPage.razor", "DeleteConfirmAsync", "CanDeleteReturn", "DELETE", "/api/sales/returns/x1", "DELIVERY:delete")]
    [InlineData("Components/Purchase/PurchaseReturnList.razor", "DeleteOneAsync(context)", "ReturnAccess.Actions.Delete", "DELETE", "/api/sales/returns/x1", "DELIVERY:delete")]
    [InlineData("Pages/Stock/StockAdjustPage.razor", "AdjustAsync", "_stock.Actions.Create", "POST", "/api/stock/adjust", "STOCK:create")]
    [InlineData("Pages/Stock/StockTransferPage.razor", "TransferAsync", "_stock.Actions.Create", "POST", "/api/stock/transfer", "STOCK:create")]
    [InlineData("Pages/Partners/SpecialPricePage.razor", "SaveConfirm", "_partner.Actions.Update", "POST", "/api/partners/x1/special-prices", "PARTNER:update")]
    [InlineData("Pages/Partners/SpecialPricePage.razor", "DeleteConfirm(context.Item)", "CanRemove(context.Item)", "DELETE", "/api/partners/x1/special-prices/i1", "PARTNER:delete")]
    public Task 결함97_단추와_서버_문이_같다(string file, string click, string condition, string verb, string url, string slot)
        => 매입_단추와_서버_문이_같다(file, click, condition, verb, url, slot);

    [Fact(DisplayName = "97 🔴 단추의 재료 — 전환 = 받는 문서의 등록 · 마이너스 계산서 = 세금계산서 등록(낸 번호는 그대로) · 발행 취소 = 삭제 · 초안의 [세금] · 특별단가 줄 지우기")]
    public void 결함97_단추의_재료()
    {
        var order = WebText("Pages", "Sales", "QuotationPage.razor.cs");
        Assert.Contains("GetMenuAccessAsync(AuthStateProvider, \"QUOTATION\", \"SALES_ORDER\")", order, StringComparison.Ordinal);
        Assert.Contains("(_quote, _canConvertToOrder) = (access[0], access[1].Actions.Create);", order, StringComparison.Ordinal);
        var delivery = WebText("Pages", "Sales", "SalesOrderPage.razor.cs");
        Assert.Contains("GetMenuAccessAsync(AuthState, \"SALES_ORDER\", \"DELIVERY\")", delivery, StringComparison.Ordinal);
        Assert.Contains("(_order, _canConvertToDelivery) = (access[0], access[1].Actions.Create);", delivery, StringComparison.Ordinal);

        var page = WebText("Pages", "Sales", "DeliveryPage.razor");
        Assert.Contains("&& (_invoice.Actions.Create || !string.IsNullOrEmpty(_openedReturn.CreditNoteNo)))", page, StringComparison.Ordinal);
        var tax = page[page.IndexOf("private async Task OpenTaxInvoice()", StringComparison.Ordinal)..];
        var tell = tax.IndexOf("Snackbar.Add(HitPan.Web.Helpers.MenuDenied.ConfirmFirst", StringComparison.Ordinal);
        Assert.Contains("if (_draft.Status != \"confirmed\" && !_delivery.Actions.Update)", tax[..tell], StringComparison.Ordinal);
        Assert.True(tell < tax.IndexOf("확정하고 이동\",", StringComparison.Ordinal), "확정할 수 없는 직원에게 「확정하고 이동」을 묻는다.");

        Assert.Matches(@"@if \(_invoice\.Actions\.Delete\s+&& \(string\.Equals\(context\.Status, ""issued""", WebText("Pages", "Sales", "TaxInvoiceHistoryPage.razor"));
        Assert.Contains("string.IsNullOrEmpty(row.Id) ? _partner.Actions.Update : _partner.Actions.Delete;", WebText("Pages", "Partners", "SpecialPricePage.razor"), StringComparison.Ordinal);
    }

    [Fact(DisplayName = "97 🔴 업무 화면은 역할 이름으로 가르지 않는다(휴대폰 포함) — 계정 · 설정 화면의 대표 전용만 남는다")]
    public void 결함97_역할_이름_0()
    {
        var web = Path.Combine(RepoRoot(), "src", "HitPan.Web");
        var bad = new List<string>();
        foreach (var file in Directory.EnumerateFiles(web, "*.*", SearchOption.AllDirectories)
                     .Where(f => f.EndsWith(".razor", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal))
                     .Where(f => !f.Contains("\\obj\\", StringComparison.Ordinal) && !f.Contains("/obj/", StringComparison.Ordinal)
                              && !f.Contains("\\bin\\", StringComparison.Ordinal) && !f.Contains("/bin/", StringComparison.Ordinal)))
        {
            var rel = Path.GetRelativePath(web, file).Replace('\\', '/');
            if (rel is "Services/HitPanRoleHelper.cs") continue; // 역할 이름 옮기는 곳
            foreach (var line in File.ReadAllText(file).Split('\n').Where(l => !l.Contains('⬛')))
            {
                var ownerOnly = line.Contains("@attribute [Authorize(Roles = \"system_admin,tenant_admin,TenantAdmin\")]", StringComparison.Ordinal);
                if (!ownerOnly && Regex.IsMatch(line, @"IsInRole\(|\bRoles\s*=\s*""|sales_manager|warehouse_user"))
                    bad.Add(rel + " · " + line.Trim());
            }
        }

        // 계정 역할을 고르거나 이름으로 바꿔 보이는 자리는 일을 가르지 않는다.
        Assert.Equal(Array.Empty<string>(), bad.Where(b => !b.StartsWith("Pages/Settings/EmployeePage", StringComparison.Ordinal)
            && !b.StartsWith("Pages/Users.razor", StringComparison.Ordinal) && !b.StartsWith("Pages/Settings/PermissionPage", StringComparison.Ordinal)
            && !b.StartsWith("Services/AccountLinkApi.cs", StringComparison.Ordinal)).ToArray());
        Assert.Contains("\"/m/sales\",    null, null)", WebText("Layout", "MobileBottomNav.razor"), StringComparison.Ordinal);
    }

    // ── 첫 화면 ─────────────────────────────────────────────────────

    [Theory(DisplayName = "97 🔴 첫 화면 — 세금계산서 카드는 두 조회가 다 있어야 · 「볼 수 있는 업무가 없습니다」는 켜진 칸이 하나도 없을 때만")]
    [InlineData("{\"viewMenus\":[\"TAX_INVOICE\",\"DELIVERY\"],\"menuActions\":{}}", true, false)]
    [InlineData("{\"viewMenus\":[\"TAX_INVOICE\"],\"menuActions\":{}}", false, false)]
    [InlineData("{\"viewMenus\":[\"DELIVERY\"],\"menuActions\":{}}", false, false)]
    [InlineData("{\"viewMenus\":[],\"menuActions\":{\"PARTNER\":{\"update\":true}}}", false, false)]
    [InlineData("{\"viewMenus\":[],\"menuActions\":{\"PARTNER\":{\"delete\":true}}}", false, false)]
    [InlineData("{\"viewMenus\":[],\"menuActions\":{\"PARTNER\":{}}}", false, true)]
    [InlineData("{\"viewMenus\":[],\"menuActions\":{}}", false, true)]
    [InlineData("{\"viewMenus\":null,\"menuActions\":null}", false, false)]
    // 결함 14 — 한쪽 판정만 못 받은 때도 「없습니다」라고 하지 않는다
    [InlineData("{\"viewMenus\":[],\"menuActions\":null}", false, false)]
    [InlineData("{\"viewMenus\":null,\"menuActions\":{}}", false, false)]
    [InlineData(null, false, false)]
    public void 결함97_첫_화면(string? json, bool card, bool nothing)
    {
        var web = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        var me = json is null ? null : System.Text.Json.JsonSerializer.Deserialize<UsersLevelModel>(json, web);
        Assert.Equal((card, nothing), (UsersLevelModel.ShowTaxInvoiceCard(me), UsersLevelModel.NoViewableWork(me)));

        var page = WebText("Pages", "Dashboard.razor");
        Assert.Contains("_canSeeTaxInvoice = UsersLevelModel.ShowTaxInvoiceCard(me);", page, StringComparison.Ordinal);
        Assert.Contains("_noViewableWork = UsersLevelModel.NoViewableWork(me);", page, StringComparison.Ordinal);
    }

    // ── 거절 알림은 한 번 ──────────────────────────────────────────

    [Fact(DisplayName = "97 🔴 거절 알림 한 번 — 화면이 같은 까닭을 말하면 공통 알림을 거두고, 말이 없으면 남긴다 · 영어 403 글은 까닭으로 바꾼다 · 0건과 거절을 가른다")]
    public void 결함97_거절_알림_한_번()
    {
        var reason = MenuDenied.View("DELIVERY");
        var shown = new[] { reason, ApiErrorText.ForbiddenText };
        Assert.Equal(new[] { reason }, ForbiddenNotice.Repeated("거래명세서를 저장하지 못했습니다. " + reason, shown));
        Assert.Empty(ForbiddenNotice.Repeated("저장했습니다.", shown));

        const string english = "Response status code does not indicate success: 403 (Forbidden).";
        Assert.Equal("조회 실패: " + reason, ForbiddenNotice.Readable("조회 실패: " + english, reason));
        Assert.Equal(ApiErrorText.ForbiddenText, ForbiddenNotice.Readable(english, null));
        Assert.Equal("그대로", ForbiddenNotice.Readable("그대로", reason));

        ForbiddenNotice.Record(HttpMethod.Get, "/api/t97/list?page=1", forbidden: true);
        Assert.True(ForbiddenNotice.IsDenied("api/t97/list"));
        ForbiddenNotice.Record(HttpMethod.Post, "/api/t97/list", forbidden: false); // 저장의 답은 조회 판정을 안 바꾼다
        Assert.True(ForbiddenNotice.IsDenied("api/t97/list"));
        ForbiddenNotice.Record(HttpMethod.Get, "/api/t97/list", forbidden: false);
        Assert.False(ForbiddenNotice.IsDenied("api/t97/list"));

        // 이어 붙인 자리(글자) — 처리기는 열쇠를 달아 띄우고, 알림 창구와 안내 한 장이 그 열쇠로 거둔다.
        var handler = WebText("Services", "HitPanApiAuthHandler.cs");
        Assert.Contains("snackbar.Add(reason, Severity.Warning, key: ForbiddenNotice.KeyPrefix + reason);", handler, StringComparison.Ordinal);
        Assert.Contains("ApiErrorText.Extract(", handler, StringComparison.Ordinal);
        var desk = WebText("Services", "HitPanSnackbar.cs");
        Assert.Contains("ForbiddenNotice.Repeated(message, _reasons)", desk, StringComparison.Ordinal);
        Assert.Contains("RemoveByKey(ForbiddenNotice.KeyPrefix + reason);", desk, StringComparison.Ordinal);
        Assert.Contains("AddScoped<MudBlazor.ISnackbar, HitPanSnackbar>()", WebText("Program.cs"), StringComparison.Ordinal);
        Assert.Contains("WithdrawForbidden()", WebText("Components", "Common", "NoPermissionView.razor"), StringComparison.Ordinal);
    }

    // ── 서비스(실제로 부름) ────────────────────────────────────────

    /// <summary>정한 답만 돌려주는 가짜 서버. 상태가 없으면 연결 끊김.</summary>
    private sealed class Fixed97(HttpStatusCode? status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            status is { } code
                ? Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") })
                : throw new HttpRequestException("Failed to fetch");
    }

    private static HttpClient Web97(HttpStatusCode? status, string body) =>
        new(new Fixed97(status, body)) { BaseAddress = new Uri("http://localhost/") };

    [Theory(DisplayName = "97 🔴 거절(본문 있음 · 없음)과 끊김 — 발행 · 자동 발주 · 특별단가 · 삭제 · 전환이 예외나 빈 결과로 끝나지 않고 까닭을 돌려준다")]
    [InlineData(403, "{\"message\":\"까닭97\"}", "까닭97")]
    [InlineData(403, "", ApiErrorText.ForbiddenText)]
    public async Task 결함97_거절의_까닭(int status, string body, string want)
    {
        using var http = Web97((HttpStatusCode)status, body);
        var issued = await new TaxInvoiceApiService(http).IssueAsync("d1", null);
        Assert.Equal((false, want), (issued.Success, issued.ErrorMessage));

        var delivery = new DeliveryService(http, NullLogger<DeliveryService>.Instance);
        var ordered = Assert.Single(await delivery.CreateAutoOrdersAsync(new List<AutoOrderCandidateModel>()));
        Assert.Equal((false, want), (ordered.Success, ordered.Reason));
        Assert.Equal(($"발주하지 못했습니다. {want}", false), Assert.Single(AutoOrderPrompt.ResultNotices(new[] { ordered }, autoReceive: false)));

        var prices = new SpecialPriceService(http, NullLogger<SpecialPriceService>.Instance);
        Assert.Equal(want, await prices.SaveWithMessageAsync("p1", new SpecialPriceUpsertDto()));
        Assert.Equal(want, await prices.DeleteWithMessageAsync("p1", "i1"));
        Assert.Null(await prices.TryGetAsync("p1")); // 「0건」이 아니다

        var quotes = new QuotationService(http, NullLogger<QuotationService>.Instance);
        Assert.Equal((false, want), Pair(await quotes.DeleteWithMessageAsync("q1")));
        Assert.Equal((false, want), Pair(await quotes.ConvertToSalesOrderWithMessageAsync("q1")));
        static (bool, string?) Pair(QuotationSaveResult r) => (r.Success, r.Error);
    }

    [Fact(DisplayName = "97 🔴 끊긴 자동 발주 · 특별단가 — 말없이 끝나지 않는다")]
    public async Task 결함97_끊김()
    {
        using var http = Web97(null, "");
        var one = Assert.Single(await new DeliveryService(http, NullLogger<DeliveryService>.Instance).CreateAutoOrdersAsync(new List<AutoOrderCandidateModel>()));
        Assert.Contains("발주서 목록을 먼저 확인해 주세요", one.Reason, StringComparison.Ordinal);
        var prices = new SpecialPriceService(http, NullLogger<SpecialPriceService>.Instance);
        Assert.Equal(ApiErrorText.ServerUnreachableText, await prices.SaveWithMessageAsync("p1", new SpecialPriceUpsertDto()));
    }

    [Fact(DisplayName = "97 🔴 자동 발주 — 발주서까지만 된 까닭을 다 됐다는 글과 따로 보인다 · 네 화면이 같은 글을 쓴다 · 발주 권한이 없으면 묻지 않고 알린다")]
    public void 결함97_일부만_된_자동_발주()
    {
        var done = new AutoOrderResultModel { Success = true, PoNo = "P1" };
        var half = new AutoOrderResultModel { Success = true, PoNo = "P2", Reason = "매입 권한이 없어 발주서까지만 만들었습니다." };
        var notices = AutoOrderPrompt.ResultNotices(new[] { done, half }, autoReceive: true);
        Assert.Contains(notices, n => !n.Ok && n.Text.Contains(half.Reason, StringComparison.Ordinal));
        Assert.Contains(notices, n => n.Ok && !n.Text.Contains(half.Reason, StringComparison.Ordinal));
        Assert.Same(half, Assert.Single(AutoOrderPrompt.OnlyOrdered(new[] { done, half })));

        var text = AutoOrderPrompt.BuildNoticeText(new List<AutoOrderCandidateModel> { new() { ItemName = "가", CurrentQty = 1, SafetyQty = 5 } });
        Assert.Contains(MenuDenied.OrderByOthers, text, StringComparison.Ordinal);
        Assert.DoesNotContain("[자동발주+매입처리]", text, StringComparison.Ordinal);

        foreach (var file in new[] { "Pages/Sales/DeliveryPage.razor", "Components/Sales/SalesListDialog.razor", "Pages/Bom.razor", "Pages/BomDetail.razor" })
        {
            var razor = WebText(file.Split('/'));
            Assert.Contains("AutoOrderPrompt.ResultNotices(", razor, StringComparison.Ordinal);
            Assert.Contains("if (!_canOrder)", razor, StringComparison.Ordinal);
        }
    }

    // ── 특별단가 저장 ───────────────────────────────────────────────

    [Fact(DisplayName = "97 🔴 특별단가 — 막히면 「저장했습니다」를 말하지 않고 까닭을 싣는다 · 일부만 되면 안 된 줄의 적은 값이 남고 다시 [저장] 대상이다")]
    public void 결함97_특별단가_저장()
    {
        var (text, ok) = SpecialPriceChanges.SaveNotice(0, 0, new[] { "까닭97", "까닭97" });
        Assert.False(ok);
        Assert.DoesNotContain("저장했습니다", text, StringComparison.Ordinal);
        Assert.Equal("특별단가를 저장하지 못했습니다. 까닭97 적은 값은 화면에 남아 있습니다.", text);
        Assert.Equal("1건만 저장되고 2건은 저장하지 못했습니다. 까닭97 품목을 안 고른 1건은 저장하지 않았습니다. 적은 값은 화면에 남아 있습니다.",
            SpecialPriceChanges.SaveNotice(1, 1, new[] { "까닭97", "까닭97" }).Text);
        Assert.Equal(("2건 저장했습니다.", true), SpecialPriceChanges.SaveNotice(2, 0, Array.Empty<string>()));
        Assert.Equal(("2건 저장했습니다. 품목을 안 고른 1건은 저장하지 않았습니다.", false), SpecialPriceChanges.SaveNotice(2, 1, Array.Empty<string>()));

        var server = new List<SpecialPriceItem> { new() { Id = "1", ItemId = "a", SpecialPrice = 100m }, new() { Id = "2", ItemId = "b", SpecialPrice = 200m } };
        var typed = new SpecialPriceItem { Id = "2", ItemId = "b", SpecialPrice = 250m };
        var fresh = new SpecialPriceItem { ItemId = "c", SpecialPrice = 300m };
        var original = SpecialPriceChanges.Remember(server);
        var kept = SpecialPriceChanges.KeepTyped(server, new[] { typed, fresh });
        Assert.Equal(new[] { 100m, 250m, 300m }, kept.Select(r => r.SpecialPrice));
        Assert.Equal(new[] { typed, fresh }, SpecialPriceChanges.PickToSave(kept, original));

        var page = WebText("Pages", "Partners", "SpecialPricePage.razor");
        var save = page[page.IndexOf("private async Task SaveConfirm()", StringComparison.Ordinal)..page.IndexOf("private async Task DeleteConfirm(", StringComparison.Ordinal)];
        Assert.Contains("if (failed.Count == 0) await LoadAsync();", save, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(save, @"LoadAsync\(\)")); // 못 한 줄이 있으면 화면을 통째로 다시 받지 않는다
        Assert.DoesNotContain("저장했습니다.\"", save, StringComparison.Ordinal); // 글은 SaveNotice 한 곳에서
        var delete = page[page.IndexOf("private async Task DeleteConfirm(", StringComparison.Ordinal)..page.IndexOf("private void AddRow()", StringComparison.Ordinal)];
        Assert.Matches(@"if \(reason is not null\)\s*\{[^}]*지우지 못했습니다\. \{reason\}[^}]*\}?[^}]*return;", delete);
        Assert.Contains("NoPermissionView Text=\"@HitPan.Web.Helpers.MenuDenied.SpecialPrice()\"", page, StringComparison.Ordinal);
    }
}
