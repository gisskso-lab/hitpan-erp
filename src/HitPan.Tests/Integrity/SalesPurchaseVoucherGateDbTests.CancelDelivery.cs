using System;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Services;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

// 매출취소 — 결함 32(거절과 계산서) · 31(수주 나간 수량)
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    /// <summary>재고 100인 품목을 수주 없이 10개 확정한 명세서.</summary>
    private static async Task<(string Item, string Delivery)> ConfirmedAsync(World w)
    {
        var item = await w.ItemAsync(stock: 100m);
        var (delivery, _) = await w.DeliveryAsync(null, null, item, 10m, w.Main);
        await w.ConfirmDeliveryAsync(delivery);
        return (item, delivery);
    }

    private static async Task<string> RejectedAsync(World w, string delivery)
    {
        var before = await w.FootprintAsync();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => w.Sales.CancelConfirmedDeliveryAsync(delivery, w.T, "u"));
        Assert.Equal(before, await w.FootprintAsync());   // 원장 · 분개 · 창고 재고 · 계산서 · 명세서 상태가 앞뒤 같다
        return ex.Message;
    }

    // ── 결함 32 ─────────────────────────────────────────────────────

    [Fact(DisplayName = "결함 32 살아 있는 수금이 있으면 매출취소 거절(날짜 · 금액) — 수금을 지운 뒤에는 됨")]
    public async Task Cancel_WithLiveCollection_IsRejected_ThenSucceeds()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Cancel_WithLiveCollection_IsRejected_ThenSucceeds));
        if (w is null) return;
        var (item, delivery) = await ConfirmedAsync(w);
        await w.Db.ExecuteAsync("INSERT INTO collections (collection_id, tenant_id, partner_id, collection_date, amount, ref_doc_type, ref_doc_id) VALUES (UUID(), @T, @Partner, '2026-12-28', 1000, 'sales_delivery', @D)", new { w.T, w.Partner, D = delivery });

        var message = await RejectedAsync(w, delivery);
        Assert.Contains("수금 1건(2026-12-28 · 1,000원)", message);
        Assert.Equal(1, await w.Db.ExecuteScalarAsync<int>("SELECT is_active FROM collections WHERE tenant_id = @T", new { w.T }));

        await w.Db.ExecuteAsync("UPDATE collections SET is_active = 0 WHERE tenant_id = @T", new { w.T });
        await w.Sales.CancelConfirmedDeliveryAsync(delivery, w.T, "u");
        Assert.Equal(100m, await w.StockOfAsync(item, w.Main));
        Assert.Equal("cancelled", await w.DeliveryStatusAsync(delivery));
    }

    [Fact(DisplayName = "결함 32 살아 있는 판매반품이 있으면 매출취소 거절 — 반품 번호를 알려 줌")]
    public async Task Cancel_WithLiveReturn_IsRejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Cancel_WithLiveReturn_IsRejected));
        if (w is null) return;
        var (_, delivery) = await ConfirmedAsync(w);
        await w.Db.ExecuteAsync("INSERT INTO sales_returns (return_id, tenant_id, return_no, delivery_id, partner_id, return_date, status) VALUES (UUID(), @T, '판반-9', @D, @Partner, @Day, 'draft')", new { w.T, w.Partner, D = delivery, Day });
        Assert.Contains("판반-9", await RejectedAsync(w, delivery));
    }

    [Fact(DisplayName = "결함 32 · 34 살아 있는 마이너스 계산서가 있으면 매출취소 거절 — 계산서 번호를 알려 줌")]
    public async Task CancelDelivery_WithLiveCreditNote_IsRejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CancelDelivery_WithLiveCreditNote_IsRejected));
        if (w is null) return;
        var (_, delivery) = await ConfirmedAsync(w);
        await w.InvoiceAsync(delivery, no: "세-마-1", sourceType: "sales_return");
        Assert.Contains("세-마-1", await RejectedAsync(w, delivery));
    }

    [Theory(DisplayName = "결함 32 국세청에 보낸 계산서가 있으면 매출취소 거절 — 보낸 흔적 네 가지 가운데 하나라도")]
    [InlineData("etax_status = 'issued'")]
    [InlineData("etax_issued_at = NOW(6)")]
    [InlineData("etax_confirmed_at = NOW(6)")]
    [InlineData("hometax_approval_no = 'A1'")]
    public async Task Cancel_WithSentInvoice_IsRejected(string sent)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Cancel_WithSentInvoice_IsRejected));
        if (w is null) return;
        var (_, delivery) = await ConfirmedAsync(w);
        var invoice = await w.InvoiceAsync(delivery);
        await w.Db.ExecuteAsync($"UPDATE tax_invoices SET {sent} WHERE invoice_id = @Id", new { Id = invoice });
        Assert.Contains("국세청에 보낸 계산서", await RejectedAsync(w, delivery));
    }

    [Theory(DisplayName = "결함 32 · 60 명세서 달이나 함께 끌 계산서 달이 마감됐으면 매출취소 거절")]
    [InlineData("202611")]
    [InlineData("202612")]
    public async Task Cancel_ClosedMonth_IsRejected(string closed)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Cancel_ClosedMonth_IsRejected));
        if (w is null) return;
        var (_, delivery) = await ConfirmedAsync(w);
        await w.InvoiceAsync(delivery);   // 작성일 2026-12-02
        await w.CloseMonthAsync(closed);
        Assert.Contains("마감된 기간", await RejectedAsync(w, delivery));
    }

    [Theory(DisplayName = "결함 32 국세청에 보내기 전 계산서는 매출취소가 함께 끔 — 자기 분개가 있을 때만 그 분개를 되돌림")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cancel_WithUnsentInvoice_CancelsInvoice(bool ownEntry)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Cancel_WithUnsentInvoice_CancelsInvoice));
        if (w is null) return;
        var (_, delivery) = await ConfirmedAsync(w);
        var invoice = await w.InvoiceAsync(delivery);
        if (ownEntry)
        {
            await w.Db.ExecuteAsync("""
                INSERT INTO journal_entries (entry_id, tenant_id, entry_no, entry_date, ym, description, source_type, source_id, is_confirmed)
                VALUES (@Id, @T, LEFT(@Id, 8), '2026-12-02', '2026-12', '계산서 분개', 'tax_invoice', @Id, 1);
                INSERT INTO journal_lines (entry_id, tenant_id, account_code, debit_amount, credit_amount, partner_id)
                VALUES (@Id, @T, '10800', 1100, 0, @Partner), (@Id, @T, '40100', 0, 1000, @Partner), (@Id, @T, '25500', 0, 100, @Partner);
                """, new { Id = invoice, w.T, w.Partner });
        }

        await w.Sales.CancelConfirmedDeliveryAsync(delivery, w.T, "u");

        Assert.Equal("canceled", await w.Db.ExecuteScalarAsync<string>("SELECT status FROM tax_invoices WHERE invoice_id = @Id", new { Id = invoice }));
        Assert.Null(await w.Db.ExecuteScalarAsync<string?>("SELECT tax_invoice_id FROM sales_deliveries WHERE delivery_id = @D", new { D = delivery }));
        Assert.Equal(ownEntry ? 1 : 0, await w.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM journal_entries WHERE tenant_id = @T AND source_type = 'sales_cancel'", new { w.T }));
        // 확정 · 계산서 · 두 취소를 모두 더하면 어느 계정도 남지 않는다.
        Assert.Equal(0, await w.Db.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM (SELECT account_code FROM journal_lines WHERE tenant_id = @T GROUP BY account_code HAVING SUM(debit_amount) <> SUM(credit_amount)) x
            """, new { w.T }));
    }

    [Fact(DisplayName = "결함 32 매출취소를 두 번 — 두 번째는 거절, 반대 원장과 분개는 한 벌")]
    public async Task Cancel_Twice_WritesOnce()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Cancel_Twice_WritesOnce));
        if (w is null) return;
        var (item, delivery) = await ConfirmedAsync(w);
        await w.Sales.CancelConfirmedDeliveryAsync(delivery, w.T, "u");
        await RejectedAsync(w, delivery);
        Assert.Equal((1L, 10m), await w.Db.QuerySingleAsync<(long, decimal)>("SELECT COUNT(*), SUM(qty_in) FROM stock_ledger WHERE source_id = @D AND source_type = 'sales_cancel'", new { D = delivery }));
        Assert.Equal(100m, await w.StockOfAsync(item, w.Main));
    }

    [Fact(DisplayName = "결함 46 되돌릴 매출 분개가 없는 명세서도 취소되고, 활동 기록에 그 사실이 남음")]
    public async Task Cancel_NoOriginalJournal_IsAudited()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Cancel_NoOriginalJournal_IsAudited));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (delivery, _) = await w.DeliveryAsync(null, null, item, 10m, w.Main);
        await w.Db.ExecuteAsync("UPDATE sales_deliveries SET status = 'confirmed' WHERE delivery_id = @D", new { D = delivery });
        await w.Sales.CancelConfirmedDeliveryAsync(delivery, w.T, "u");
        Assert.Equal(0, await w.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM journal_entries WHERE tenant_id = @T", new { w.T }));
        Assert.Contains(w.Audit.Invocations, i => i.Arguments.OfType<string>().Any(a => a.Contains("\"journal\":\"no_original\"")));
    }

    [Fact(DisplayName = "결함 32 삭제 — 확정분은 같은 거절을 받고, 취소한 계산서만 남은 초안은 지워지며, 마감한 달의 초안은 거절")]
    public async Task Delete_FollowsSameRules()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Delete_FollowsSameRules));
        if (w is null) return;
        var (item, delivery) = await ConfirmedAsync(w);
        var invoice = await w.InvoiceAsync(delivery);
        await w.Db.ExecuteAsync("UPDATE tax_invoices SET etax_status = 'issued' WHERE invoice_id = @Id", new { Id = invoice });
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => w.Sales.DeleteDeliveryAsync(delivery, w.T));
        Assert.Contains("국세청에 보낸 계산서", ex.Message);

        var (draft, _) = await w.DeliveryAsync(null, null, item, 1m, w.Main);
        var old = await w.InvoiceAsync(draft, no: "세-9");
        await w.Db.ExecuteAsync("UPDATE tax_invoices SET status = 'canceled' WHERE invoice_id = @Id", new { Id = old });
        await w.Sales.DeleteDeliveryAsync(draft, w.T);
        Assert.Equal("cancelled", await w.DeliveryStatusAsync(draft));

        var (late, _) = await w.DeliveryAsync(null, null, item, 1m, w.Main);
        await w.CloseMonthAsync("202611");
        await Assert.ThrowsAsync<InvalidOperationException>(() => w.Sales.DeleteDeliveryAsync(late, w.T));
        Assert.Equal("draft", await w.DeliveryStatusAsync(late));
    }

    // ── 결함 31 ─────────────────────────────────────────────────────

    [Fact(DisplayName = "결함 31 매출취소 — 수주의 나간 수량이 0으로, 줄은 대기 · 수주는 확정으로 돌아오고 반대 원장이 +10")]
    public async Task CancelDelivery_RevertsOrderDeliveredQty()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CancelDelivery_RevertsOrderDeliveredQty));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (order, orderLine) = await w.OrderAsync(item, 10m);
        var (delivery, _) = await w.DeliveryAsync(order, orderLine, item, 10m, w.Main);
        await w.ConfirmDeliveryAsync(delivery);
        Assert.Equal("closed", await w.OrderStatusAsync(order));

        await w.Sales.CancelConfirmedDeliveryAsync(delivery, w.T, "u");
        Assert.Equal((0m, "pending"), await w.OrderLineAsync(orderLine));
        Assert.Equal("confirmed", await w.OrderStatusAsync(order));
        Assert.Equal(10m, await w.Db.ExecuteScalarAsync<decimal>("SELECT SUM(qty_in) FROM stock_ledger WHERE source_id = @D AND source_type = 'sales_cancel'", new { D = delivery }));
    }

    [Fact(DisplayName = "결함 31 나눠 낸 명세서 하나만 취소 — 다른 명세서가 낸 수량은 남고 줄 · 수주는 일부 출고")]
    public async Task CancelPartial_KeepsOther()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CancelPartial_KeepsOther));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (order, orderLine) = await w.OrderAsync(item, 10m);
        var (four, _) = await w.DeliveryAsync(order, orderLine, item, 4m, w.Main);
        await w.ConfirmDeliveryAsync(four);
        var (six, _) = await w.DeliveryAsync(order, orderLine, item, 6m, w.Main);
        await w.ConfirmDeliveryAsync(six);

        await w.Sales.CancelConfirmedDeliveryAsync(six, w.T, "u");
        Assert.Equal((4m, "partial"), await w.OrderLineAsync(orderLine));
        Assert.Equal("partial", await w.OrderStatusAsync(order));
    }

    [Fact(DisplayName = "결함 31 수주 없이 바로 낸 명세서를 취소 — 자동으로 만든 수주도 취소(미납품에 안 뜸)")]
    public async Task CancelDirectSale_CancelsAutoOrder()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CancelDirectSale_CancelsAutoOrder));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (order, orderLine) = await w.OrderAsync(item, 10m, auto: true);
        var (delivery, _) = await w.DeliveryAsync(order, null, item, 10m, w.Main);
        await w.ConfirmDeliveryAsync(delivery);
        await w.Sales.CancelConfirmedDeliveryAsync(delivery, w.T, "u");
        Assert.Equal((0m, "pending"), await w.OrderLineAsync(orderLine));
        Assert.Equal("cancelled", await w.OrderStatusAsync(order));
    }

    private sealed partial class World
    {
        public Task<string?> OrderStatusAsync(string order)
            => Db.ExecuteScalarAsync<string?>("SELECT status FROM sales_orders WHERE order_id = @Id", new { Id = order });

        /// <summary>계산서 한 장(공급가 1,000 · 세금 100 · 작성일 2026-12-02 · 국세청 전송 전)을 붙인다.</summary>
        public async Task<string> InvoiceAsync(string delivery, string no = "세-1", string? sourceType = null)
        {
            var id = Guid.NewGuid().ToString();
            await Db.ExecuteAsync("""
                INSERT INTO tax_invoices (invoice_id, tenant_id, delivery_id, invoice_no, issued_at, issued_by, amount_total, vat_total, status, source_type, source_id)
                VALUES (@Id, @T, @D, @No, '2026-12-02', 'u', 1000, 100, 'issued', @Source, @Id);
                UPDATE sales_deliveries SET tax_invoice_id = @Id WHERE delivery_id = @D AND @Source IS NULL;
                """, new { Id = id, T, D = delivery, No = no, Source = sourceType });
            return id;
        }

        public Task<decimal> StockOfAsync(string item, string warehouse)
            => Db.ExecuteScalarAsync<decimal>("SELECT COALESCE(SUM(current_qty), 0) FROM item_stock WHERE tenant_id = @T AND item_id = @Item AND warehouse_id = @Wh", new { T, Item = item, Wh = warehouse });

        public Task<string?> DeliveryStatusAsync(string delivery)
            => Db.ExecuteScalarAsync<string?>("SELECT status FROM sales_deliveries WHERE delivery_id = @D", new { D = delivery });

        /// <summary>장부 전체의 지금 모습 한 줄 — 거절 앞뒤를 견준다.</summary>
        public Task<string?> FootprintAsync()
            => Db.ExecuteScalarAsync<string?>("""
                SELECT CONCAT_WS('|',
                    (SELECT CONCAT(COUNT(*), ':', COALESCE(SUM(qty_in - qty_out), 0)) FROM stock_ledger WHERE tenant_id = @T),
                    (SELECT COUNT(*) FROM journal_entries WHERE tenant_id = @T),
                    (SELECT CONCAT(COUNT(*), ':', COALESCE(SUM(debit_amount), 0), ':', COALESCE(SUM(credit_amount), 0)) FROM journal_lines WHERE tenant_id = @T),
                    (SELECT COALESCE(GROUP_CONCAT(warehouse_id, item_id, current_qty ORDER BY warehouse_id, item_id), '-') FROM item_stock WHERE tenant_id = @T),
                    (SELECT COALESCE(GROUP_CONCAT(invoice_no, status ORDER BY invoice_no), '-') FROM tax_invoices WHERE tenant_id = @T),
                    (SELECT COALESCE(GROUP_CONCAT(delivery_no, status, COALESCE(tax_invoice_id, '') ORDER BY delivery_no), '-') FROM sales_deliveries WHERE tenant_id = @T),
                    (SELECT COALESCE(GROUP_CONCAT(return_no, status ORDER BY return_no), '-') FROM purchase_returns WHERE tenant_id = @T),
                    (SELECT COALESCE(SUM(delivered_qty), 0) FROM sales_order_items WHERE tenant_id = @T),
                    (SELECT COALESCE(GROUP_CONCAT(total_sales, ':', total_purchase, ':', total_receipt), '-') FROM partner_balance WHERE tenant_id = @T),
                    (SELECT COALESCE(GROUP_CONCAT(total_sales, ':', total_purchase ORDER BY `year_month`), '-') FROM monthly_summary WHERE tenant_id = @T))
                """, new { T });
    }
}
