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
using HitPan.Contracts;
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

    [Theory(DisplayName = "복사 — 다섯 화면의 전표 날짜가 오늘이 됨. 매입은 화면에 보이고 저장되는 입고일이 바뀜")]
    [InlineData("Sales/QuotationPage.razor.cs", "_draft.QuoteDate", null)]
    [InlineData("Sales/SalesOrderPage.razor.cs", "_draft.SalesDate", null)]
    [InlineData("Sales/DeliveryPage.razor", "_draft.SalesDate", null)]
    [InlineData("Purchase/PurchaseOrderPage.razor.cs", "_draft.SalesDate", "PoDate = _draft.SalesDate")]
    [InlineData("Purchase/PurchaseReceiptPage.razor.cs", "_receiptDate", "ReceiptDate = _receiptDate")]
    public void CopyAsync_DateIsToday(string page, string date, string? sent)
    {
        var text = PageText(page);
        Assert.Contains($"{date} = DateTime.Today;", Regex.Match(text, @"private async Task CopyAsync\(\)[\s\S]*?\n    \}").Value);
        if (sent is not null) Assert.Contains(sent, text);   // 위에서 바꾼 그 값이 저장에 실린다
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

        var order = Cross<HitPan.Web.Models.SalesOrderDetailModel>(new SalesOrderDetailDto { PartnerLocked = true, SourceDocNo = "견-1", SourcePartnerId = "A", SourcePartnerName = "가" });
        var delivery = Cross<HitPan.Web.Models.DeliveryDetailDto>(new DeliveryDetailDto { PartnerLocked = true, SourceDocNo = "수-1", SourcePartnerId = "A", SourcePartnerName = "가" });
        var receipt = Cross<HitPan.Web.Models.PurchaseReceiptDetailModel>(new PurchaseReceiptDetailDto { PartnerLocked = true, SourceDocNo = "발-1", SourcePartnerId = "A", SourcePartnerName = "가" });
        Assert.Equal((true, "견-1", "A", "가"), (order.PartnerLocked, order.SourceDocNo, order.SourcePartnerId, order.SourcePartnerName));
        Assert.Equal((true, "수-1", "A", "가"), (delivery.PartnerLocked, delivery.SourceDocNo, delivery.SourcePartnerId, delivery.SourcePartnerName));
        Assert.Equal((true, "발-1", "A", "가"), (receipt.PartnerLocked, receipt.SourceDocNo, receipt.SourcePartnerId, receipt.SourcePartnerName));
    }

    // ── 견적 할인 ──────────────────────────────────────────────────

    [Fact(DisplayName = "견적 할인 — 10개 × 1,000원 할인 10%가 수주 · 명세서 · 받을 돈까지 감")]
    public async Task QuoteDiscount_ReachesDelivery()
    {
        await using var w = await World.OpenAsync(_fx, nameof(QuoteDiscount_ReachesDelivery));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var order = await w.OrderFromQuoteAsync(await w.DiscountQuoteAsync(w.Partner, item, 10m, 1_000m, 10m));
        var delivery = await w.DeliverAsync(order);

        Assert.Equal((10m, 900m, 9_000m, 900m), await w.OrderMoneyAsync(order));
        Assert.Equal((10m, 900m, 9_000m, 900m), await w.DeliveryMoneyAsync(delivery));
        Assert.Equal(9_900m, (await PartnerOutstanding.GetAsync(w.Db, null, w.T, w.Partner)).Receivable);
    }

    [Fact(DisplayName = "견적 할인 — 명세서를 4개로 고쳐 확정하고 나머지를 다시 넘기면 3,600 + 5,400")]
    public async Task QuoteDiscount_SplitDelivery()
    {
        await using var w = await World.OpenAsync(_fx, nameof(QuoteDiscount_SplitDelivery));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var order = await w.OrderFromQuoteAsync(await w.DiscountQuoteAsync(w.Partner, item, 10m, 1_000m, 10m));
        var (first, _) = await w.Sales.ConvertOrderToDeliveryAsync(order, w.T);
        var line = Assert.Single(await w.DeliveryScreenAsync(first));
        line.Qty = 4m;
        await w.Sales.UpdateDeliveryAsync(first, new UpdateDeliveryDto { OrderDate = Day, PartnerId = w.Partner, Items = { Cross<DeliveryItemDto>(line.ToUpdateItem()) } }, w.T, "u");
        await w.ConfirmDeliveryAsync(first);
        var second = await w.DeliverAsync(order);

        Assert.Equal((4m, 900m, 3_600m, 360m), await w.DeliveryMoneyAsync(first));
        Assert.Equal((6m, 900m, 5_400m, 540m), await w.DeliveryMoneyAsync(second));
    }

    [Theory(DisplayName = "견적 할인 — 한 번에 넘기면 1원도 안 어긋남. 할인 단가가 나눠떨어지지 않아도 같음")]
    [InlineData(1_234, 1_000, 12.3, 1_082_218, 877)]
    [InlineData(1_234, 999, 7.77, 1_136_980, 921.38)]
    public async Task QuoteDiscount_SameSupplyAlongTheChain(decimal qty, decimal price, decimal rate, decimal supply, decimal unit)
    {
        await using var w = await World.OpenAsync(_fx, nameof(QuoteDiscount_SameSupplyAlongTheChain));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 2_000m);
        var quote = await w.DiscountQuoteAsync(w.Partner, item, qty, price, rate);
        var order = await w.OrderFromQuoteAsync(quote);
        var delivery = await w.DeliverAsync(order);

        Assert.Equal(supply, await w.Db.ExecuteScalarAsync<decimal>("SELECT total_amount FROM quotations WHERE quote_id = @quote", new { quote }));
        var vat = LineTax.VatOf(supply, null, LineTax.Round);
        Assert.Equal((qty, unit, supply, vat), await w.OrderMoneyAsync(order));
        Assert.Equal((qty, unit, supply, vat), await w.DeliveryMoneyAsync(delivery));
    }

    [Theory(DisplayName = "견적 할인 — 할인 앞 단가가 적힌 옛 수주를 넘기면 바로잡힘. 4개가 이미 나갔으면 나머지 몫만")]
    [InlineData(0, 10, 9_000)]
    [InlineData(4, 6, 5_400)]
    public async Task OldDiscountedOrder_Converted(decimal delivered, decimal qty, decimal supply)
    {
        await using var w = await World.OpenAsync(_fx, nameof(OldDiscountedOrder_Converted));
        if (w is null) return;
        var (order, line) = await w.OrderAsync(await w.ItemAsync(stock: 100m), 10m);
        await w.Db.ExecuteAsync("UPDATE sales_order_items SET unit_price = 1000, supply_amount = 9000, vat_amount = 900, delivered_qty = @delivered WHERE order_item_id = @line", new { delivered, line });

        Assert.Equal((qty, 900m, supply, supply / 10m), await w.DeliveryMoneyAsync(await w.DeliverAsync(order)));
    }

    [Theory(DisplayName = "공급가가 빈 옛 수주 — 넘기면 수량 × 단가. 화면에 보이던 금액과 같고, 4개가 이미 나갔으면 나머지 6개만. 소수 단가도 전과 같은 원 단위")]
    [InlineData(1_000, 0, null, 10, 10_000, 1_000)]
    [InlineData(1_000, 4, "", 6, 6_000, 600)]
    [InlineData(33.35, 3, null, 7, 233, 23)]
    public async Task BlankSupplyOrder_Converted(decimal unit, decimal delivered, string? quotation, decimal qty, decimal supply, decimal vat)
    {
        await using var w = await World.OpenAsync(_fx, nameof(BlankSupplyOrder_Converted));
        if (w is null) return;
        var (order, line) = await w.OrderAsync(await w.ItemAsync(stock: 100m), 10m);
        await w.PriceAsync(line, unit, delivered);
        await w.Db.ExecuteAsync("UPDATE sales_orders SET quotation_id = @quotation WHERE order_id = @order", new { quotation, order });

        Assert.Equal((qty, unit, supply, vat), await w.DeliveryMoneyAsync(await w.DeliverAsync(order)));
    }

    [Fact(DisplayName = "공급가가 빈 옛 수주 — 수주 화면에 보이는 금액이 명세서의 공급가와 같음")]
    public async Task BlankSupplyOrder_SameAsScreen()
    {
        await using var w = await World.OpenAsync(_fx, nameof(BlankSupplyOrder_SameAsScreen));
        if (w is null) return;
        var (order, line) = await w.OrderAsync(await w.ItemAsync(), 10m);
        await w.PriceAsync(line, 1_000m);
        var shown = Assert.Single((await w.OrderScreenAsync(order)).Lines).Amount;
        var (delivery, _) = await w.Sales.ConvertOrderToDeliveryAsync(order, w.T);

        Assert.Equal(10_000m, shown);
        Assert.Equal(shown, (await w.DeliveryMoneyAsync(delivery)).Supply);
    }

    [Theory(DisplayName = "0원 줄과 정상 줄이 섞인 수주 — 공급가가 빈 줄만 수량 × 단가. 옛 100% 할인 견적의 줄과 무상 줄은 0원 그대로")]
    [InlineData(1_000, false, 10_000, 16_500)]
    [InlineData(1_000, true, 0, 5_500)]
    [InlineData(0, false, 0, 5_500)]
    public async Task ZeroSupplyLine_WithNormalLine(decimal unit, bool fromQuote, decimal supply, decimal receivable)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ZeroSupplyLine_WithNormalLine));
        if (w is null) return;
        var (item, normal) = (await w.ItemAsync(stock: 100m), await w.ItemAsync(stock: 100m));
        var (order, line) = await w.OrderAsync(item, 10m);
        await w.PriceAsync(line, unit);
        await w.Db.ExecuteAsync("""
            INSERT INTO sales_order_items (order_item_id, order_id, tenant_id, item_id, ordered_qty, delivered_qty, unit_price, supply_amount, vat_amount, item_status)
            VALUES (UUID(), @order, @T, @normal, 5, 0, 1000, 5000, 500, 'pending');
            UPDATE sales_orders SET quotation_id = IF(@fromQuote, UUID(), NULL) WHERE order_id = @order;
            """, new { order, w.T, normal, fromQuote });
        var delivery = await w.DeliverAsync(order);

        Assert.Equal((supply / 10m, supply), await w.Db.QuerySingleAsync<(decimal, decimal)>(
            "SELECT unit_price, supply_amount FROM sales_delivery_items WHERE delivery_id = @delivery AND item_id = @item", new { delivery, item }));
        Assert.Equal(receivable, (await PartnerOutstanding.GetAsync(w.Db, null, w.T, w.Partner)).Receivable);
    }

    [Fact(DisplayName = "견적 할인 — 넘긴 수주를 화면에 담아 수량을 20으로 고치면 18,000")]
    public async Task QuoteDiscount_OrderScreenQtyChange()
    {
        await using var w = await World.OpenAsync(_fx, nameof(QuoteDiscount_OrderScreenQtyChange));
        if (w is null) return;
        var order = await w.OrderFromQuoteAsync(await w.DiscountQuoteAsync(w.Partner, await w.ItemAsync(), 10m, 1_000m, 10m));
        var line = Assert.Single((await w.OrderScreenAsync(order)).Lines);
        Assert.Equal(9_000m, line.Amount);
        line.Qty = 20m;
        Assert.Equal(18_000m, line.Amount);
    }

    [Fact(DisplayName = "견적 할인 — 그 명세서에서 4개를 반품하면 3,600이고 받을 돈이 그만큼 줄어듦")]
    public async Task QuoteDiscount_PartialReturn()
    {
        await using var w = await World.OpenAsync(_fx, nameof(QuoteDiscount_PartialReturn));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var delivery = await w.DeliverAsync(await w.OrderFromQuoteAsync(await w.DiscountQuoteAsync(w.Partner, item, 10m, 1_000m, 10m)));
        var line = Assert.Single(await w.DeliveryScreenAsync(delivery));
        line.Qty = 4m;
        var body = w.SalesReturnBody(delivery, (item, line.DeliveryItemId, 4m, false));
        (body.Items[0].UnitPrice, body.Items[0].SupplyAmount, body.Items[0].VatAmount) = (line.UnitPrice, line.Amount, line.VatAmount);
        var ret = (await w.Sales.CreateSalesReturnAsync(body, w.T)).ReturnId;
        await w.Sales.ConfirmSalesReturnAsync(ret, w.T, "u");

        Assert.Equal(3_600m, await w.Db.ExecuteScalarAsync<decimal>("SELECT SUM(supply_amount) FROM sales_return_items WHERE return_id = @ret", new { ret }));
        Assert.Equal(9_900m - 3_960m, (await PartnerOutstanding.GetAsync(w.Db, null, w.T, w.Partner)).Receivable);
    }

    [Theory(DisplayName = "견적 할인 — 견적을 복사해도 수주를 복사해도 다른 업체의 명세서까지 할인이 삶")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QuoteDiscount_SurvivesCopy(bool copyOrder)
    {
        await using var w = await World.OpenAsync(_fx, nameof(QuoteDiscount_SurvivesCopy));
        if (w is null) return;
        var (item, b) = (await w.ItemAsync(stock: 100m), await w.NamedPartnerAsync("나업체"));
        var quote = await w.DiscountQuoteAsync(w.Partner, item, 10m, 1_000m, 10m);
        string order;
        if (copyOrder)
        {
            var draft = await w.OrderScreenAsync(await w.OrderFromQuoteAsync(quote));
            draft.ResetForCopy();
            order = await w.Sales.CreateOrderAsync(new CreateSalesOrderRequest
            {
                PartnerId = b, OrderDate = Day, Memo = draft.Memo,
                Items = draft.Lines.Select(x => new CreateSalesOrderItemRequest { ItemId = x.ItemId, OrderedQty = x.Qty, UnitPrice = x.UnitPrice, SupplyAmount = x.Amount, VatAmount = x.VatAmount }).ToList(),
            });
            Assert.Equal((b, null, null), await w.Db.QuerySingleAsync<(string, string?, string?)>("SELECT partner_id, quotation_id, NULLIF(memo, '') FROM sales_orders WHERE order_id = @order", new { order }));
        }
        else
        {
            var copied = (await w.Quotes.GetAsync(w.T, quote))!;
            order = await w.OrderFromQuoteAsync(await w.Quotes.CreateAsync(w.T, new CreateQuotationRequest { PartnerId = b, QuoteDate = Day, Items = copied.Items }));
        }

        Assert.Equal((10m, 900m, 9_000m, 900m), await w.DeliveryMoneyAsync(await w.DeliverAsync(order)));
        Assert.Equal(9_900m, (await PartnerOutstanding.GetAsync(w.Db, null, w.T, b)).Receivable);
    }

    [Fact(DisplayName = "할인 없는 견적과 소수 단가 수주 — 넘겨도 1원도 안 바뀜")]
    public async Task NoDiscount_ConversionUnchanged()
    {
        await using var w = await World.OpenAsync(_fx, nameof(NoDiscount_ConversionUnchanged));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var plain = await w.OrderFromQuoteAsync(await w.DiscountQuoteAsync(w.Partner, item, 7m, 33.33m, 0m));
        Assert.Equal((7m, 33.33m, 233m, 23m), await w.OrderMoneyAsync(plain));
        Assert.Equal((7m, 33.33m, 233m, 23m), await w.DeliveryMoneyAsync(await w.DeliverAsync(plain)));

        var (order, line) = await w.OrderAsync(item, 7m);
        await w.Db.ExecuteAsync("UPDATE sales_order_items SET unit_price = 33.33, supply_amount = 233.31, vat_amount = 23.33, delivered_qty = 3 WHERE order_item_id = @line", new { line });
        Assert.Equal((4m, 33.33m, 133m, 13m), await w.DeliveryMoneyAsync(await w.DeliverAsync(order)));
    }

    [Theory(DisplayName = "할인 단가 — 수량 × 단가가 공급가와 같으면 그대로, 다르면 공급가 ÷ 수량")]
    [InlineData(9_000, 10, 1_000, 900)]
    [InlineData(10_000, 10, 1_000, 1_000)]
    [InlineData(233, 7, 33.33, 33.33)]
    [InlineData(1_000, 3, 500, 333.33)]
    [InlineData(5, 8, 1, 0.63)]
    [InlineData(9_000, 0, 1_000, 1_000)]
    public void UnitOf_DiscountedUnit(decimal supply, decimal qty, decimal unitPrice, decimal expected)
        => Assert.Equal(expected, LineTax.UnitOf(supply, qty, unitPrice));

    private static T Cross<T>(object answer)
    {
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        return JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(answer, web), web)!;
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

        /// <summary>할인한 견적 한 줄. 금액은 견적 화면이 셈한 것을 보낸다.</summary>
        public Task<string> DiscountQuoteAsync(string partner, string item, decimal qty, decimal price, decimal rate)
        {
            var line = new HitPan.Web.Models.QuotationLineModel { ItemId = item, Quantity = qty, UnitPrice = price, DiscountRate = rate };
            line.RecalculateAmount();
            return Quotes.CreateAsync(T, new CreateQuotationRequest
            {
                PartnerId = partner, QuoteDate = Day,
                Items = { new() { ItemId = item, Qty = qty, UnitPrice = price, DiscountRate = rate, Amount = line.Amount, VatAmount = line.VatAmount } },
            });
        }

        /// <summary>수주 줄에 단가만 있고 공급가와 세금이 0인 자료로 바꾼다.</summary>
        public Task PriceAsync(string line, decimal unit, decimal delivered = 0m) => Db.ExecuteAsync(
            "UPDATE sales_order_items SET unit_price = @unit, supply_amount = 0, vat_amount = 0, delivered_qty = @delivered WHERE order_item_id = @line", new { unit, delivered, line });

        /// <summary>수주를 명세서로 넘겨 확정한다.</summary>
        public async Task<string> DeliverAsync(string order)
        {
            var (delivery, _) = await Sales.ConvertOrderToDeliveryAsync(order, T);
            await ConfirmDeliveryAsync(delivery);
            return delivery;
        }

        public Task<(decimal Qty, decimal Unit, decimal Supply, decimal Vat)> OrderMoneyAsync(string order) => Db.QuerySingleAsync<(decimal, decimal, decimal, decimal)>(
            "SELECT ordered_qty, unit_price, supply_amount, vat_amount FROM sales_order_items WHERE order_id = @order", new { order });

        public Task<(decimal Qty, decimal Unit, decimal Supply, decimal Vat)> DeliveryMoneyAsync(string delivery) => Db.QuerySingleAsync<(decimal, decimal, decimal, decimal)>(
            "SELECT qty, unit_price, supply_amount, vat_amount FROM sales_delivery_items WHERE delivery_id = @delivery", new { delivery });

        /// <summary>명세서를 화면이 여는 그릇에 담은 줄.</summary>
        public async Task<List<Line>> DeliveryScreenAsync(string delivery)
        {
            var detail = Cross<HitPan.Web.Models.DeliveryDetailDto>((await Sales.GetDeliveryAsync(delivery, T, canSeeReceivable: false))!);
            return detail.Items.Select((x, i) => Line.FromDetail(x, i + 1, detail.Status)).ToList();
        }

        /// <summary>수주를 수주 화면이 여는 것과 같은 꼴로 담는다.</summary>
        public async Task<Draft> OrderScreenAsync(string order)
        {
            var detail = Cross<HitPan.Web.Models.SalesOrderDetailModel>((await Sales.GetOrderDetailAsync(order, T))!);
            return new Draft
            {
                Id = detail.OrderId, DocumentNumber = detail.OrderNo, PartnerId = detail.PartnerId, Memo = detail.Memo,
                Lines = detail.Items.Select(x => new Line { ItemId = x.ItemId, Quantity = x.Qty, UnitPrice = x.UnitPrice }.WithSaved(x.SupplyAmount, x.VatAmount)).ToList(),
            };
        }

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
