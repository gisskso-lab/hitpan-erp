using System;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Purchase;
using Xunit;

namespace HitPan.Tests.Integrity;

// 매입 쪽 — 결함 30(발주 · 매입 고쳐 저장)
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    // ── 결함 30 고쳐 저장하면 그 전표가 바뀜 ─────────────────────────

    [Fact(DisplayName = "결함 30 발주서를 고쳐 저장 — 전표 수 · 번호 · 만든 사람 · 줄 번호는 그대로, 수량과 합은 새 값")]
    public async Task UpdateOrder_ChangesSameDocument()
    {
        await using var w = await World.OpenAsync(_fx, nameof(UpdateOrder_ChangesSameDocument));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (po, line) = await w.PurchaseOrderAsync(item, 10m);

        await w.Purchase.UpdatePurchaseOrderAsync(po, w.OrderBody((line, item, 7m)), w.T);

        Assert.Equal((1L, "발-1", "maker", 700m, 70m), await w.Db.QuerySingleAsync<(long, string, string, decimal, decimal)>(
            "SELECT COUNT(*), MIN(po_no), MIN(created_by), MIN(total_amount), MIN(vat_amount) FROM purchase_orders WHERE tenant_id = @T", new { w.T }));
        Assert.Equal((line, 7m), await w.Db.QuerySingleAsync<(string, decimal)>("SELECT po_item_id, ordered_qty FROM purchase_order_items WHERE po_id = @Po", new { Po = po }));
    }

    [Fact(DisplayName = "결함 30 매입명세서를 고쳐 저장 — 전표 수 · 번호 · 발주 줄과의 이음은 그대로, 수량과 창고는 새 값")]
    public async Task UpdateReceipt_ChangesSameDocument_KeepsOrderLink()
    {
        await using var w = await World.OpenAsync(_fx, nameof(UpdateReceipt_ChangesSameDocument_KeepsOrderLink));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (po, poLine) = await w.PurchaseOrderAsync(item, 10m);
        var (receipt, line) = await w.ReceiptAsync(item, 10m, w.Main, po, poLine);

        await w.Purchase.UpdatePurchaseReceiptAsync(receipt, w.ReceiptBody((line, item, 4m, w.Second)), w.T);

        Assert.Equal((1L, "매-2", po, 400m), await w.Db.QuerySingleAsync<(long, string, string, decimal)>(
            "SELECT COUNT(*), MIN(receipt_no), MIN(po_id), MIN(total_amount) FROM purchase_receipts WHERE tenant_id = @T", new { w.T }));
        Assert.Equal((line, poLine, 4m, w.Second), await w.ReceiptLineAsync(receipt));
    }

    [Fact(DisplayName = "결함 30 매입명세서를 고쳐 저장 — 창고를 비워 보내면 회사 기본창고")]
    public async Task UpdateReceipt_BlankWarehouse_UsesDefault()
    {
        await using var w = await World.OpenAsync(_fx, nameof(UpdateReceipt_BlankWarehouse_UsesDefault));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (receipt, line) = await w.ReceiptAsync(item, 10m, w.Second);
        await w.Purchase.UpdatePurchaseReceiptAsync(receipt, w.ReceiptBody((line, item, 4m, "")), w.T);
        Assert.Equal(w.Main, (await w.ReceiptLineAsync(receipt)).Warehouse);
    }

    [Fact(DisplayName = "결함 30 발주에 남은 수량보다 많게 고치면 거절하고 그대로 둠 — 「넘게 받기」를 켰으면 됨")]
    public async Task UpdateReceipt_OverRemaining_Rejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(UpdateReceipt_OverRemaining_Rejected));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (po, poLine) = await w.PurchaseOrderAsync(item, 10m);
        var (receipt, line) = await w.ReceiptAsync(item, 10m, w.Main, po, poLine);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => w.Purchase.UpdatePurchaseReceiptAsync(receipt, w.ReceiptBody((line, item, 11m, w.Main)), w.T));
        Assert.Contains("남은 수량이 10개", ex.Message);
        Assert.Equal(10m, (await w.ReceiptLineAsync(receipt)).Qty);

        await w.Db.ExecuteAsync("INSERT INTO workflow_settings (setting_id, tenant_id, setting_key, setting_value, value_type, is_active) VALUES (UUID(), @T, 'purchase.over_receipt_allow', 'true', 'bool', 1)", new { w.T });
        await w.Purchase.UpdatePurchaseReceiptAsync(receipt, w.ReceiptBody((line, item, 11m, w.Main)), w.T);
        Assert.Equal(11m, (await w.ReceiptLineAsync(receipt)).Qty);
    }

    [Fact(DisplayName = "결함 30 매입이 붙은 발주서 — 매입 번호를 알려 주며 거절, 그 매입을 취소하면 됨")]
    public async Task UpdateOrder_WithReceipt_RejectedWithNumber()
    {
        await using var w = await World.OpenAsync(_fx, nameof(UpdateOrder_WithReceipt_RejectedWithNumber));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (po, poLine) = await w.PurchaseOrderAsync(item, 10m);
        await w.ReceiptAsync(item, 10m, w.Main, po, poLine);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => w.Purchase.UpdatePurchaseOrderAsync(po, w.OrderBody((poLine, item, 7m)), w.T));
        Assert.Contains("매-2", ex.Message);

        await w.Db.ExecuteAsync("UPDATE purchase_receipts SET status = 'cancelled' WHERE po_id = @Po", new { Po = po });
        await w.Purchase.UpdatePurchaseOrderAsync(po, w.OrderBody((poLine, item, 7m)), w.T);
    }

    [Fact(DisplayName = "결함 30 확정된 전표와 남의 회사 번호는 거절")]
    public async Task Update_NotDraftOrOtherTenant_Rejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Update_NotDraftOrOtherTenant_Rejected));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (po, poLine) = await w.PurchaseOrderAsync(item, 10m);
        var (receipt, line) = await w.ReceiptAsync(item, 10m, w.Main);
        var other = Guid.NewGuid().ToString();
        await Assert.ThrowsAsync<InvalidOperationException>(() => w.Purchase.UpdatePurchaseOrderAsync(po, w.OrderBody((poLine, item, 7m)), other));
        await Assert.ThrowsAsync<InvalidOperationException>(() => w.Purchase.UpdatePurchaseReceiptAsync(receipt, w.ReceiptBody((line, item, 7m, w.Main)), other));

        await w.Db.ExecuteAsync("UPDATE purchase_orders SET status = 'ordered' WHERE po_id = @Po; UPDATE purchase_receipts SET status = 'confirmed' WHERE receipt_id = @Receipt;", new { Po = po, Receipt = receipt });
        await Assert.ThrowsAsync<InvalidOperationException>(() => w.Purchase.UpdatePurchaseOrderAsync(po, w.OrderBody((poLine, item, 7m)), w.T));
        await Assert.ThrowsAsync<InvalidOperationException>(() => w.Purchase.UpdatePurchaseReceiptAsync(receipt, w.ReceiptBody((line, item, 7m, w.Main)), w.T));
        Assert.Equal(10m, (await w.ReceiptLineAsync(receipt)).Qty);
        Assert.Equal(10m, await w.Db.ExecuteScalarAsync<decimal>("SELECT ordered_qty FROM purchase_order_items WHERE po_id = @Po", new { Po = po }));
    }

    [Fact(DisplayName = "결함 49 매입명세서를 고쳐 저장 — 면세 품목이면 화면이 세금을 보내도 0")]
    public async Task UpdateReceipt_ExemptItem_VatZero()
    {
        await using var w = await World.OpenAsync(_fx, nameof(UpdateReceipt_ExemptItem_VatZero));
        if (w is null) return;
        var item = await w.ItemAsync(taxType: "exempt");
        var (receipt, line) = await w.ReceiptAsync(item, 10m, w.Main);
        await w.Purchase.UpdatePurchaseReceiptAsync(receipt, w.ReceiptBody((line, item, 200m, w.Main)), w.T);   // 화면이 보내는 세금 2,000
        Assert.Equal((20000m, 0m, 0m), await w.Db.QuerySingleAsync<(decimal, decimal, decimal)>("""
            SELECT r.total_amount, r.vat_amount, i.vat_amount
              FROM purchase_receipts r JOIN purchase_receipt_items i ON i.receipt_id = r.receipt_id WHERE r.receipt_id = @Id
            """, new { Id = receipt }));
    }

    [Theory(DisplayName = "결함 60 매입명세서를 고쳐 저장 — 옛 날짜나 새 날짜의 달이 마감됐으면 거절하고 그대로 둠")]
    [InlineData("202611")]
    [InlineData("202612")]
    public async Task UpdateReceipt_ClosedMonth_Rejected(string closed)
    {
        await using var w = await World.OpenAsync(_fx, nameof(UpdateReceipt_ClosedMonth_Rejected));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (receipt, line) = await w.ReceiptAsync(item, 10m, w.Main);
        await w.CloseMonthAsync(closed);
        var body = w.ReceiptBody((line, item, 4m, w.Main));
        body.ReceiptDate = new DateTime(2026, 12, 3);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => w.Purchase.UpdatePurchaseReceiptAsync(receipt, body, w.T));
        Assert.Contains("마감된 기간", ex.Message);
        Assert.Equal(10m, (await w.ReceiptLineAsync(receipt)).Qty);
    }

    private sealed partial class World
    {
        public async Task<(string PoId, string LineId)> PurchaseOrderAsync(string item, decimal qty)
        {
            var (po, line) = (Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
            await Db.ExecuteAsync("""
                INSERT INTO purchase_orders (po_id, tenant_id, po_no, partner_id, po_date, status, total_amount, vat_amount, created_at, created_by, updated_at)
                VALUES (@Po, @T, @No, @Partner, @Day, 'draft', @Qty * 100, @Qty * 10, NOW(6), 'maker', NOW(6));
                INSERT INTO purchase_order_items (po_item_id, po_id, tenant_id, item_id, ordered_qty, received_qty, unit_price, supply_amount, vat_amount, item_status)
                VALUES (@Line, @Po, @T, @Item, @Qty, 0, 100, @Qty * 100, @Qty * 10, 'pending');
                """, new { Po = po, Line = line, T, No = $"발-{++_no}", Partner, Day, Qty = qty, Item = item });
            return (po, line);
        }

        public async Task<(string ReceiptId, string LineId)> ReceiptAsync(string item, decimal qty, string warehouse, string? po = null, string? poLine = null)
        {
            var (receipt, line) = (Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
            await Db.ExecuteAsync("""
                INSERT INTO purchase_receipts (receipt_id, tenant_id, receipt_no, po_id, partner_id, receipt_date, source_type, status, total_amount, vat_amount, created_at)
                VALUES (@Receipt, @T, @No, @Po, @Partner, @Day, @Source, 'draft', @Qty * 100, @Qty * 10, NOW(6));
                INSERT INTO purchase_receipt_items (receipt_item_id, receipt_id, tenant_id, po_item_id, item_id, warehouse_id, qty, unit_price, supply_amount, vat_amount)
                VALUES (@Line, @Receipt, @T, @PoLine, @Item, @Wh, @Qty, 100, @Qty * 100, @Qty * 10);
                """, new { Receipt = receipt, Line = line, T, No = $"매-{++_no}", Po = po, PoLine = poLine, Source = po is null ? "direct" : "from_po", Partner, Day, Qty = qty, Item = item, Wh = warehouse });
            return (receipt, line);
        }

        public Task<(string LineId, string? PoItemId, decimal Qty, string Warehouse)> ReceiptLineAsync(string receipt)
            => Db.QuerySingleAsync<(string, string?, decimal, string)>("SELECT receipt_item_id, po_item_id, qty, warehouse_id FROM purchase_receipt_items WHERE receipt_id = @Id", new { Id = receipt });

        public UpdatePurchaseOrderRequest OrderBody(params (string? LineId, string Item, decimal Qty)[] lines) => new()
        {
            PartnerId = Partner, PoDate = Day,
            Items = lines.Select(l => new UpdatePurchaseOrderItemRequest
            {
                PoItemId = l.LineId, ItemId = l.Item, OrderedQty = l.Qty, UnitPrice = 100m, SupplyAmount = l.Qty * 100m, VatAmount = l.Qty * 10m,
            }).ToList(),
        };

        public UpdateReceiptRequest ReceiptBody(params (string? LineId, string Item, decimal Qty, string Wh)[] lines) => new()
        {
            PartnerId = Partner, ReceiptDate = Day,
            Items = lines.Select(l => new UpdateReceiptItemRequest
            {
                ReceiptItemId = l.LineId, ItemId = l.Item, WarehouseId = l.Wh, Qty = l.Qty, UnitPrice = 100m, SupplyAmount = l.Qty * 100m, VatAmount = l.Qty * 10m,
            }).ToList(),
        };
    }
}
