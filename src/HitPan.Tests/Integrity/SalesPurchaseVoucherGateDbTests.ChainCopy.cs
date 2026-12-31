using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Services;
using Xunit;
using Draft = HitPan.Web.Models.DeliveryDraftModel;
using Line = HitPan.Web.Models.DeliveryLineModel;

namespace HitPan.Tests.Integrity;

/// <summary>DC-786 — 넘긴 견적은 업체와 상태를 못 바꾼다. 다른 업체에 주는 길은 복사이고, 복사본은 옛 번호 · 이음 · 잠금을 갖지 않는다.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    private const string QuoteLocked = "이미 수주로 넘긴 견적서라 업체를 바꿀 수 없습니다. 다른 업체에 주려면 [복사]하세요.";

    [Fact(DisplayName = "견적 사슬 — A 견적을 복사해 B로 저장하고 수주 · 명세서 · 확정까지 가면 셋 다 B이고 번호가 새것. A 견적 · 수주는 그대로")]
    public async Task CopiedQuote_ChainGoesToNewPartner()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CopiedQuote_ChainGoesToNewPartner));
        if (w is null) return;
        var (item, b) = (await w.ItemAsync(stock: 100m), await w.NamedPartnerAsync("나업체"));
        var quoteA = await w.QuoteAsync(w.Partner, item, 5m, "급함");
        var orderA = await w.OrderFromQuoteAsync(quoteA);
        var before = (await w.QuoteRowAsync(quoteA), await w.OrderRowAsync(orderA));

        var copied = (await w.Quotes.GetAsync(w.T, quoteA))!;
        var quoteB = await w.Quotes.CreateAsync(w.T, new CreateQuotationRequest { PartnerId = b, QuoteDate = Day, Memo = copied.Memo, Items = copied.Items });
        var orderB = await w.OrderFromQuoteAsync(quoteB);
        var (deliveryB, _) = await w.Sales.ConvertOrderToDeliveryAsync(orderB, w.T);
        await w.ConfirmDeliveryAsync(deliveryB);

        Assert.Equal((b, b, b), await w.Db.QuerySingleAsync<(string, string, string)>("""
            SELECT q.partner_id, o.partner_id, d.partner_id FROM sales_deliveries d
              JOIN sales_orders o ON o.order_id = d.order_id JOIN quotations q ON q.quote_id = o.quotation_id
             WHERE d.delivery_id = @deliveryB AND o.order_id = @orderB AND q.quote_id = @quoteB AND d.status = 'confirmed'
            """, new { deliveryB, orderB, quoteB }));
        Assert.Equal((2L, 2L), await w.Db.QuerySingleAsync<(long, long)>(
            "SELECT (SELECT COUNT(DISTINCT quote_no) FROM quotations WHERE tenant_id = @T), (SELECT COUNT(DISTINCT order_no) FROM sales_orders WHERE tenant_id = @T)", new { w.T }));
        Assert.Equal(550m, (await PartnerOutstanding.GetAsync(w.Db, null, w.T, b)).Receivable);
        Assert.Equal(0m, (await PartnerOutstanding.GetAsync(w.Db, null, w.T, w.Partner)).Receivable);
        Assert.Equal(before, (await w.QuoteRowAsync(quoteA), await w.OrderRowAsync(orderA)));
    }

    [Fact(DisplayName = "넘긴 견적 — 업체를 바꾸면 거절하고 그대로 둠")]
    public async Task ConvertedQuote_PartnerChange_Rejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertedQuote_PartnerChange_Rejected));
        if (w is null) return;
        var (item, b) = (await w.ItemAsync(), await w.NamedPartnerAsync("나업체"));
        var quote = await w.QuoteAsync(w.Partner, item, 5m, null);
        await w.OrderFromQuoteAsync(quote);
        var before = await w.PapersAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => w.Quotes.UpdateAsync(w.T, quote, World.QuoteBody(b, item, 7m, "converted")));

        Assert.Equal(QuoteLocked, ex.Message);
        Assert.Equal(before, await w.PapersAsync());
    }

    [Fact(DisplayName = "넘긴 견적 — 「초안」으로 고쳐 저장해도 넘긴 상태가 남아 두 번 못 넘김. 수주는 한 장")]
    public async Task ConvertedQuote_SavedAsDraft_StaysConverted()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertedQuote_SavedAsDraft_StaysConverted));
        if (w is null) return;
        var item = await w.ItemAsync();
        var quote = await w.QuoteAsync(w.Partner, item, 5m, null);
        await w.OrderFromQuoteAsync(quote);

        await w.Quotes.UpdateAsync(w.T, quote, World.QuoteBody(w.Partner, item, 5m, "draft"));   // 업체가 그대로면 고칠 수 있다

        Assert.Equal("converted", await w.Db.ExecuteScalarAsync<string>("SELECT status FROM quotations WHERE quote_id = @quote", new { quote }));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => w.Quotes.ConvertToSalesOrderAsync(w.T, quote));
        Assert.Contains("이미 수주로 전환된 견적서입니다", ex.Message);
        Assert.Equal(1L, await w.Db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM sales_orders WHERE tenant_id = @T", new { w.T }));
    }

    [Fact(DisplayName = "견적을 넘기는 사이에 업체를 바꿔 저장 — 넘기기가 끝난 것을 보고 거절. 줄도 그대로")]
    public async Task Quote_ConvertedMeanwhile_PartnerChangeRejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Quote_ConvertedMeanwhile_PartnerChangeRejected));
        if (w is null) return;
        var (item, b) = (await w.ItemAsync(), await w.NamedPartnerAsync("나업체"));
        var quote = await w.QuoteAsync(w.Partner, item, 5m, null);

        var error = await w.WhileUncommittedAsync("UPDATE quotations SET status = 'converted' WHERE quote_id = @quote", new { quote },
            await w.WithQuotesAsync(q => q.UpdateAsync(w.T, quote, World.QuoteBody(b, item, 7m, "draft"))));

        Assert.Equal(QuoteLocked, Assert.IsType<InvalidOperationException>(error).Message);
        Assert.Equal((w.Partner, "converted", 5m), await w.Db.QuerySingleAsync<(string, string, decimal)>(
            "SELECT q.partner_id, q.status, i.qty FROM quotations q JOIN quotation_items i ON i.quote_id = q.quote_id WHERE q.quote_id = @quote", new { quote }));
    }

    [Fact(DisplayName = "안 넘긴 견적 — 업체와 상태를 전처럼 고침")]
    public async Task OpenQuote_PartnerAndStatus_StillEditable()
    {
        await using var w = await World.OpenAsync(_fx, nameof(OpenQuote_PartnerAndStatus_StillEditable));
        if (w is null) return;
        var (item, b) = (await w.ItemAsync(), await w.NamedPartnerAsync("나업체"));
        var quote = await w.QuoteAsync(w.Partner, item, 5m, null);
        await w.Quotes.UpdateAsync(w.T, quote, World.QuoteBody(b, item, 7m, "submitted"));
        Assert.Equal((b, "submitted", 700m), await w.Db.QuerySingleAsync<(string, string, decimal)>(
            "SELECT partner_id, status, total_amount FROM quotations WHERE quote_id = @quote", new { quote }));
    }

    [Fact(DisplayName = "복사 — 전환이 실제로 만든 메모 셋에서 옛 번호 글만 사라지고 사람이 쓴 글은 남음")]
    public async Task ResetForCopy_RealConversionMemos()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ResetForCopy_RealConversionMemos));
        if (w is null) return;
        var item = await w.ItemAsync();
        var order = await w.OrderFromQuoteAsync(await w.QuoteAsync(w.Partner, item, 5m, null));
        var (delivery, _) = await w.Sales.ConvertOrderToDeliveryAsync(order, w.T);
        var (po, _) = await w.PurchaseOrderAsync(item, 10m);
        await w.Db.ExecuteAsync("UPDATE purchase_orders SET po_no = '발-20261110-001' WHERE po_id = @po; UPDATE purchase_order_items SET warehouse_id = @Second WHERE po_id = @po", new { po, w.Second });
        await w.CloseWarehouseAsync(w.Second);
        var (receipt, _) = await w.Purchase.ConvertOrderToReceiptAsync(po, w.T);

        var memos = new[]
        {
            await w.Db.ExecuteScalarAsync<string>("SELECT memo FROM sales_orders WHERE order_id = @order", new { order }),
            await w.Db.ExecuteScalarAsync<string>("SELECT memo FROM sales_deliveries WHERE delivery_id = @delivery", new { delivery }),
            await w.Db.ExecuteScalarAsync<string>("SELECT memo FROM purchase_receipts WHERE receipt_id = @receipt", new { receipt }),
        };
        Assert.All(memos, m => Assert.Matches(@"[견수발]-\d{8}-\d+", m!));
        Assert.Contains("지워진 창고", memos[2]);
        foreach (var memo in memos)
        {
            Assert.Null(CopiedMemo(memo));
            Assert.Equal("화요일 오전에 급함", CopiedMemo(memo + " 화요일 오전에 급함"));
            Assert.Equal("둘째 줄\n셋째 줄", CopiedMemo(memo + "\n둘째 줄\n셋째 줄"));
        }
    }

    [Theory(DisplayName = "복사 — 메모 맨 앞의 자동 글만 뺌. 꼴이 다르면 손대지 않음")]
    [InlineData("자동발주서 — BOM 자재부족", null)]
    [InlineData("자동발주서 — 안전재고 미달(판매확정)", null)]
    [InlineData("자동발주서 — 안전재고 미달(판매확정) 빨리", "빨리")]
    [InlineData("자동발주서 — 재고 부족", null)]
    [InlineData("자동발주서 — 바로 매입", null)]
    [InlineData("자동발주서 — 바로 매입 · 급함", "급함")]
    [InlineData("자동발주서 — 급함", "자동발주서 — 급함")]
    [InlineData("자동발주서를 다시 보냄", "자동발주서를 다시 보냄")]
    [InlineData("견적서 전환: 견-20261110-001급함", "급함")]
    [InlineData("견적서 전환: Q2024-17, 급함", ", 급함")]
    [InlineData("수주 A 17 에서 전환", "수주 A 17 에서 전환")]
    [InlineData("고객 요청. 수주 수-20261110-001 에서 전환", "고객 요청. 수주 수-20261110-001 에서 전환")]
    [InlineData("견적서 전환: 검토 필요", "견적서 전환: 검토 필요")]
    [InlineData("발주 발-20261110-001 에서 전환 · 지워진 창고 「가」 대신 「나」로 넣음 · 지워진 창고 「다」 대신 「나」로 넣음 · 급함", "급함")]
    [InlineData("  평범한 메모  ", "  평범한 메모  ")]
    [InlineData(null, null)]
    public void ResetForCopy_Memo(string? memo, string? left) => Assert.Equal(left, CopiedMemo(memo));

    [Fact(DisplayName = "복사 — 번호 셋과 줄 번호가 비고 잠금이 풀림. 업체 · 품목 · 수량 · 단가 · 창고는 남음")]
    public void ResetForCopy_ClearsNumbersKeepsContent()
    {
        var draft = new Draft
        {
            Id = "OLD", DocumentNumber = "명-20261110-001", LinkedQuoteDocumentNo = "견-1", LinkedSalesOrderDocumentNo = "수-1", LinkedPurchaseOrderDocumentNo = "발-1",
            PartnerLocked = true, SourceDocNo = "수-1", SourcePartnerId = "A", PartnerId = "A", SalesCompany = "가업체", Status = "confirmed",
            Lines = { new Line { DeliveryItemId = "L1", ItemId = "I", ItemName = "상품", Quantity = 3m, UnitPrice = 100m, Warehouse = "W", Note = "줄 메모" }, new Line { DeliveryItemId = "L2", IsPlaceholder = true } },
        };

        draft.ResetForCopy();

        Assert.NotEqual("OLD", draft.Id);
        Assert.True(Guid.TryParse(draft.Id, out _));
        Assert.All(new[] { draft.DocumentNumber, draft.LinkedQuoteDocumentNo, draft.LinkedSalesOrderDocumentNo, draft.LinkedPurchaseOrderDocumentNo, draft.SourceDocNo, draft.SourcePartnerId }, Assert.Null);
        Assert.All(draft.Lines, x => Assert.Null(x.DeliveryItemId));
        Assert.False(draft.PartnerLocked);
        Assert.Equal("draft", draft.Status);
        Assert.Equal(("A", "가업체"), (draft.PartnerId, draft.SalesCompany));
        Assert.Equal(("I", "상품", 3m, 100m, "W", "줄 메모"), (draft.Lines[0].ItemId, draft.Lines[0].ItemName, draft.Lines[0].Quantity, draft.Lines[0].UnitPrice, draft.Lines[0].Warehouse, draft.Lines[0].Note));
    }

    [Theory(DisplayName = "복사 — 네 화면의 [복사]가 같은 비우기 하나를 부르고 따로 비우지 않음")]
    [InlineData("Sales/SalesOrderPage.razor.cs")]
    [InlineData("Sales/DeliveryPage.razor")]
    [InlineData("Purchase/PurchaseOrderPage.razor.cs")]
    [InlineData("Purchase/PurchaseReceiptPage.razor.cs")]
    public void CopyAsync_UsesResetForCopy(string page)
    {
        var copy = Regex.Match(PageText(page), @"private async Task CopyAsync\(\)[\s\S]*?\n    \}").Value;
        Assert.Contains("_draft.ResetForCopy();", copy);
        foreach (var scattered in new[] { "_draft.Id =", "_draft.DocumentNumber =", "DeliveryItemId =" }) Assert.DoesNotContain(scattered, copy);
    }

    [Theory(DisplayName = "업체 칸 — 넘긴 견적과 견적에서 온 수주는 잠기고 [복사]하라고 안내함")]
    [InlineData("Sales/QuotationPage.razor", "_isConverted", QuoteLocked)]
    [InlineData("Sales/SalesOrderPage.razor", "_draft.PartnerLocked", "견적서에서 넘어온 수주서라 업체를 바꿀 수 없습니다. 다른 업체에 주려면 견적서를 [복사]하세요.")]
    public void PartnerField_LockedWithNotice(string page, string locked, string notice)
    {
        var field = Regex.Match(PageText(page), @"<MudAutocomplete T=""string"" Label=""거래처""[\s\S]*?/>").Value;
        Assert.Contains($"ReadOnly=\"@{locked}\"", field);
        Assert.Contains($"HelperText=\"@({locked} ? \"{notice}\" : null)\"", field);
    }

    [Fact(DisplayName = "잠금 칸 — 수주 화면이 서버의 답을 그대로 담고, 상세 답 셋이 서버와 화면 사이를 같은 이름으로 오감")]
    public void LockFields_ReachTheScreen()
    {
        var load = PageText("Sales/SalesOrderPage.razor.cs");
        foreach (var kept in new[] { "PartnerLocked = detail.PartnerLocked,", "SourceDocNo = detail.SourceDocNo,", "SourcePartnerId = detail.SourcePartnerId," }) Assert.Contains(kept, load);

        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        T Cross<T>(object answer) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(answer, web), web)!;
        var order = Cross<HitPan.Web.Models.SalesOrderDetailModel>(new SalesOrderDetailDto { PartnerLocked = true, SourceDocNo = "견-1", SourcePartnerId = "A", SourcePartnerName = "가" });
        var delivery = Cross<HitPan.Web.Models.DeliveryDetailDto>(new DeliveryDetailDto { PartnerLocked = true, SourceDocNo = "수-1", SourcePartnerId = "A", SourcePartnerName = "가" });
        var receipt = Cross<HitPan.Web.Models.PurchaseReceiptDetailModel>(new PurchaseReceiptDetailDto { PartnerLocked = true, SourceDocNo = "발-1", SourcePartnerId = "A", SourcePartnerName = "가" });
        Assert.Equal((true, "견-1", "A", "가"), (order.PartnerLocked, order.SourceDocNo, order.SourcePartnerId, order.SourcePartnerName));
        Assert.Equal((true, "수-1", "A", "가"), (delivery.PartnerLocked, delivery.SourceDocNo, delivery.SourcePartnerId, delivery.SourcePartnerName));
        Assert.Equal((true, "발-1", "A", "가"), (receipt.PartnerLocked, receipt.SourceDocNo, receipt.SourcePartnerId, receipt.SourcePartnerName));
    }

    private static string? CopiedMemo(string? memo)
    {
        var draft = new Draft { Memo = memo };
        draft.ResetForCopy();
        return draft.Memo;
    }

    private static string PageText(string page)
        => SourceText.StripComments(TestSource.Read(new[] { "src", "HitPan.Web", "Pages" }.Concat(page.Split('/')).ToArray())).Replace("\r\n", "\n");

    private sealed partial class World
    {
        public QuotationService Quotes => new(Db, Tenant());

        public async Task<Func<Task>> WithQuotesAsync(Func<QuotationService, Task> act)
        {
            var service = new QuotationService(await SideAsync(), Tenant());
            return () => act(service);
        }

        private static List<QuotationItemDto> QuoteLine(string item, decimal qty) => new()
        {
            new() { ItemId = item, Qty = qty, UnitPrice = 100m, Amount = qty * 100m, VatAmount = qty * 10m },
        };

        public Task<string> QuoteAsync(string partner, string item, decimal qty, string? memo)
            => Quotes.CreateAsync(T, new CreateQuotationRequest { PartnerId = partner, QuoteDate = Day, Memo = memo, Items = QuoteLine(item, qty) });

        public static UpdateQuotationRequest QuoteBody(string partner, string item, decimal qty, string status)
            => new() { PartnerId = partner, QuoteDate = Day, Status = status, Items = QuoteLine(item, qty) };

        /// <summary>견적을 수주로 넘기고 그 수주의 식별자를 준다(넘기기는 번호를 돌려준다).</summary>
        public async Task<string> OrderFromQuoteAsync(string quote)
        {
            var no = await Quotes.ConvertToSalesOrderAsync(T, quote);
            return (await Db.ExecuteScalarAsync<string>("SELECT order_id FROM sales_orders WHERE tenant_id = @T AND order_no = @no AND quotation_id = @quote", new { T, no, quote }))!;
        }

        public Task<string?> QuoteRowAsync(string quote) => Db.ExecuteScalarAsync<string?>(
            "SELECT CONCAT_WS('|', quote_no, partner_id, status, total_amount, vat_amount, memo, converted_order_id, updated_at) FROM quotations WHERE quote_id = @quote", new { quote });

        public Task<string?> OrderRowAsync(string order) => Db.ExecuteScalarAsync<string?>(
            "SELECT CONCAT_WS('|', order_no, partner_id, status, total_amount, vat_amount, memo, quotation_id, updated_at) FROM sales_orders WHERE order_id = @order", new { order });
    }
}
