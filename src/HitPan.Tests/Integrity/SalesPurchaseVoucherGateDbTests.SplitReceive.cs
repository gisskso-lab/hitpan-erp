using System;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Purchase;
using Xunit;

namespace HitPan.Tests.Integrity;

// 결함 35(발주 한 장을 나눠 받기) · 45(확정한 매입을 지울 때의 안내).
// 35의 셋은 옛 글자 시험 GPG6(PurchaseChainGuardGateTests)을 갈음한다 — 재고가 두 번 들어가지 않는지를 진짜 재고로 잰다.
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Theory(DisplayName = "결함 35 발주 10을 6 · 4로 나눠 받음 — 두 번째 전환은 남은 4, 재고는 꼭 10, 다 받은 뒤에는 거절(「넘게 받기」를 켜도 같음)")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConvertOrder_InTwoParts_StockOnce(bool overAllow)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertOrder_InTwoParts_StockOnce));
        if (w is null) return;
        if (overAllow) await w.AllowOverReceiptAsync();
        var item = await w.ItemAsync();
        var (po, poLine) = await w.PurchaseOrderAsync(item, 10m);

        await w.ConvertAndConfirmAsync(po, item, 6m);
        Assert.Equal((6m, "partial"), await w.PurchaseOrderLineAsync(poLine));
        Assert.Equal(6m, await w.StockOfAsync(item, w.Main));

        var (second, _) = await w.Purchase.ConvertOrderToReceiptAsync(po, w.T);
        var made = await w.ReceiptLineAsync(second);
        Assert.Equal((poLine, 4m), (made.PoItemId, made.Qty));
        await w.Purchase.ConfirmReceiptAsync(second, new ConfirmReceiptRequest());
        Assert.Equal((10m, "closed"), await w.PurchaseOrderLineAsync(poLine));
        Assert.Equal("received", await w.PurchaseOrderStatusAsync(po));

        var ex = await Rejects(() => w.Purchase.ConvertOrderToReceiptAsync(po, w.T));
        Assert.Contains("다 받은 발주입니다", ex.Message);
        Assert.Equal(2, await w.ReceiptCountAsync(po));
        Assert.Equal(10m, await w.StockOfAsync(item, w.Main));
        Assert.Equal(10m, await w.LedgerQtyAsync(item));
    }

    [Fact(DisplayName = "결함 35 저장만 한 매입이 있으면 그 번호를 알려 주며 거절하고 전표를 더 만들지 않음 — 지우면 다시 됨")]
    public async Task ConvertOrder_WithDraft_RejectedWithNumber()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertOrder_WithDraft_RejectedWithNumber));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (po, _) = await w.PurchaseOrderAsync(item, 10m);
        await w.ConvertAndConfirmAsync(po, item, 3m);
        var (draft, draftNo) = await w.Purchase.ConvertOrderToReceiptAsync(po, w.T);

        var ex = await Rejects(() => w.Purchase.ConvertOrderToReceiptAsync(po, w.T));
        Assert.Equal($"저장만 한 매입({draftNo})이 있습니다. 먼저 확정하거나 지우세요.", ex.Message);
        Assert.Equal(2, await w.ReceiptCountAsync(po));

        await w.Purchase.DeletePurchaseReceiptAsync(draft, w.T);
        var (again, _) = await w.Purchase.ConvertOrderToReceiptAsync(po, w.T);
        Assert.Equal(7m, (await w.ReceiptLineAsync(again)).Qty);
        Assert.Equal(3m, await w.StockOfAsync(item, w.Main));
    }

    [Fact(DisplayName = "결함 35 6을 받아 2를 반품한 발주 10 — 남은 수량은 그대로 4, 재고는 6 − 2 + 4 = 8")]
    public async Task ConvertOrder_AfterReturn_RemainingUnchanged()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertOrder_AfterReturn_RemainingUnchanged));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (po, poLine) = await w.PurchaseOrderAsync(item, 10m);
        var first = await w.ConvertAndConfirmAsync(po, item, 6m);
        var back = await w.CreateReturnAsync(first, (item, 2m, w.Main));
        await w.Purchase.ConfirmPurchaseReturnAsync(back, w.T, null);
        Assert.Equal(4m, await w.StockOfAsync(item, w.Main));

        Assert.Equal(4m, (await w.ReceiptLineAsync(await w.ConvertAndConfirmAsync(po, item, 4m))).Qty);
        Assert.Equal((10m, "closed"), await w.PurchaseOrderLineAsync(poLine));
        Assert.Equal(8m, await w.StockOfAsync(item, w.Main));
    }

    [Fact(DisplayName = "결함 35 두 사람이 같은 발주를 동시에 전환 — 매입은 한 장, 늦은 쪽은 알아들을 글로 거절")]
    public async Task ConvertOrder_Twice_Overlap_OnlyOne()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertOrder_Twice_Overlap_OnlyOne));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (po, _) = await w.PurchaseOrderAsync(item, 10m);
        Task<Func<Task>> Convert() => w.WithPurchaseAsync(p => p.ConvertOrderToReceiptAsync(po, w.T));

        // 거래처 줄을 쥐면 먼저 온 전환이 매입 머리를 넣다가 멈춘다. 검사는 이미 지난 뒤다.
        var (first, second) = await w.OverlapAsync(
            ("SELECT partner_id FROM partners WHERE partner_id = @Partner FOR UPDATE", new { w.Partner }), await Convert(), await Convert());

        Assert.Null(first);
        Assert.IsType<InvalidOperationException>(second);
        Assert.Contains("저장만 한 매입(", second!.Message);
        Assert.Equal(1, await w.ReceiptCountAsync(po));
    }

    [Fact(DisplayName = "결함 35 앞 매입 6을 확정하는 사이에 전환 — 확정을 기다렸다가 남은 4로 만듦")]
    public async Task ConvertOrder_DuringConfirm_UsesNewRemaining()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertOrder_DuringConfirm_UsesNewRemaining));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (po, poLine) = await w.PurchaseOrderAsync(item, 10m);
        var (six, _) = await w.ReceiptAsync(item, 6m, w.Main, po, poLine);

        var made = "";
        var (first, second) = await w.OverlapAsync(w.HoldStock(item), await w.ConfirmLaterAsync(purchase: true, six),
            await w.WithPurchaseAsync(async p => made = (await p.ConvertOrderToReceiptAsync(po, w.T)).ReceiptId));

        Assert.Null(first);
        Assert.Null(second);
        Assert.Equal(4m, (await w.ReceiptLineAsync(made)).Qty);
    }

    [Theory(DisplayName = "결함 45 확정했거나 장부에 적힌 매입을 지우면 — 없는 「확정취소」가 아니라 화면의 [반품전환]을 안내하고 그대로 둠")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeleteConfirmedReceipt_PointsToReturn(bool draftWithLedger)
    {
        await using var w = await World.OpenAsync(_fx, nameof(DeleteConfirmedReceipt_PointsToReturn));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (receipt, _) = await w.ReceiptAsync(item, 10m, w.Main);
        await w.Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());
        // 원장은 있는데 상태만 초안인 이상한 전표 — 두 번째 검사까지 가게 한다.
        if (draftWithLedger) await w.Db.ExecuteAsync("UPDATE purchase_receipts SET status = 'draft' WHERE receipt_id = @Id", new { Id = receipt });

        var ex = await Rejects(() => w.Purchase.DeletePurchaseReceiptAsync(receipt, w.T));
        Assert.Contains("[반품전환]", ex.Message);
        Assert.DoesNotContain("확정취소", ex.Message);
        Assert.Equal(10m, (await w.ReceiptLineAsync(receipt)).Qty);
    }

    [Theory(DisplayName = "결함 45 확정했거나 장부에 적힌 매입반품을 지우면 — 화면의 [반품취소]를 안내하고 그대로 둠")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeleteConfirmedReturn_PointsToCancel(bool draftWithLedger)
    {
        await using var w = await World.OpenAsync(_fx, nameof(DeleteConfirmedReturn_PointsToCancel));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var back = await w.CreateReturnAsync(null, (item, 2m, w.Main));
        await w.Purchase.ConfirmPurchaseReturnAsync(back, w.T, null);
        if (draftWithLedger) await w.Db.ExecuteAsync("UPDATE purchase_returns SET status = 'draft' WHERE return_id = @Id", new { Id = back });

        var ex = await Rejects(() => w.Purchase.DeletePurchaseReturnAsync(back, w.T));
        Assert.Contains("[반품취소]", ex.Message);
        Assert.DoesNotContain("확정취소", ex.Message);
        Assert.Equal(2m, await w.ReturnQtyAsync(back));
    }

    // ── 발주와 안 이어진 같은 품목 줄(D3g 검증 권고 1) ─────────────────

    [Theory(DisplayName = "발주 10을 전환해 줄 하나를 고치고 같은 품목 줄을 새로 더해 확정 — 더한 줄도 받은 것으로 셈해 남은 만큼만 다시 전환")]
    [InlineData(6, 4, 0)]
    [InlineData(5, 2, 3)]
    [InlineData(10, 3, 0)]
    public async Task ConvertOrder_AddedSameItemLine_CountsAsReceived(int kept, int added, int left)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertOrder_AddedSameItemLine_CountsAsReceived));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (po, _) = await w.PurchaseOrderAsync(item, 10m);
        await w.ConvertAddLineConfirmAsync(po, (item, kept), (item, added));
        Assert.Equal(kept + added, await w.StockOfAsync(item, w.Main));

        await w.ReceiveRestAsync(po, left);
        Assert.Equal(Math.Max(10m, kept + added), await w.StockOfAsync(item, w.Main));
        Assert.Equal(Math.Max(10m, kept + added), await w.LedgerQtyAsync(item));
    }

    [Theory(DisplayName = "같은 품목이 두 줄인 발주(6 · 4)도 같음 — 안 이어진 줄은 덜 받은 발주 줄부터 채움")]
    [InlineData(4, 0)]
    [InlineData(3, 1)]
    public async Task ConvertOrder_AddedLine_TwoOrderLinesOfSameItem(int added, int left)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertOrder_AddedLine_TwoOrderLinesOfSameItem));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (po, _) = await w.PurchaseOrderAsync(item, 6m);
        await w.AddOrderLineAsync(po, item, 4m);

        var (receipt, _) = await w.Purchase.ConvertOrderToReceiptAsync(po, w.T);
        var six = await w.Db.ExecuteScalarAsync<string>("SELECT receipt_item_id FROM purchase_receipt_items WHERE receipt_id = @Id AND qty = 6", new { Id = receipt });
        await w.Purchase.UpdatePurchaseReceiptAsync(receipt, w.ReceiptBody((six, item, 6m, w.Main), (null, item, added, w.Main)), w.T);
        await w.Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());

        await w.ReceiveRestAsync(po, left);
        Assert.Equal(10m, await w.StockOfAsync(item, w.Main));
    }

    [Fact(DisplayName = "더한 줄이 발주에 없는 다른 품목이면 — 발주의 남은 수량은 그대로")]
    public async Task ConvertOrder_AddedOtherItem_NoEffect()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertOrder_AddedOtherItem_NoEffect));
        if (w is null) return;
        var (item, other) = (await w.ItemAsync(), await w.ItemAsync());
        var (po, _) = await w.PurchaseOrderAsync(item, 10m);
        await w.ConvertAddLineConfirmAsync(po, (item, 6m), (other, 4m));
        await w.ReceiveRestAsync(po, 4m);
        Assert.Equal(10m, await w.StockOfAsync(item, w.Main));
    }

    [Fact(DisplayName = "다시 전환한 매입을 고칠 때도 같은 남은 수량으로 막음")]
    public async Task UpdateReceipt_AfterAddedLine_SameRemaining()
    {
        await using var w = await World.OpenAsync(_fx, nameof(UpdateReceipt_AfterAddedLine_SameRemaining));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (po, _) = await w.PurchaseOrderAsync(item, 10m);
        await w.ConvertAddLineConfirmAsync(po, (item, 5m), (item, 2m));

        var (second, _) = await w.Purchase.ConvertOrderToReceiptAsync(po, w.T);
        var line = await w.ReceiptLineAsync(second);
        var ex = await Rejects(() => w.Purchase.UpdatePurchaseReceiptAsync(second, w.ReceiptBody((line.LineId, item, 4m, w.Main)), w.T));
        Assert.Contains("남은 수량이 3개", ex.Message);
    }

    [Theory(DisplayName = "전환하는 사이에 그 발주를 고치거나 지움 — 전환을 기다렸다가 매입 번호를 대며 거절(D3g 검증 권고 4)")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChangeOrder_DuringConvert_Rejected(bool delete)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ChangeOrder_DuringConvert_Rejected));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (po, poLine) = await w.PurchaseOrderAsync(item, 10m);

        var (first, second) = await w.OverlapAsync(
            ("SELECT partner_id FROM partners WHERE partner_id = @Partner FOR UPDATE", new { w.Partner }),
            await w.WithPurchaseAsync(p => p.ConvertOrderToReceiptAsync(po, w.T)),
            await w.WithPurchaseAsync(p => delete ? p.DeletePurchaseOrderAsync(po, w.T) : p.UpdatePurchaseOrderAsync(po, w.OrderBody((poLine, item, 3m)), w.T)));

        Assert.Null(first);
        Assert.IsType<InvalidOperationException>(second);
        var receiptNo = await w.Db.ExecuteScalarAsync<string>("SELECT receipt_no FROM purchase_receipts WHERE po_id = @Id", new { Id = po });
        Assert.Contains($"매입명세서({receiptNo})", second!.Message);
        Assert.Equal((10m, false), await w.Db.QuerySingleAsync<(decimal, bool)>(
            "SELECT i.ordered_qty, po.is_deleted FROM purchase_orders po JOIN purchase_order_items i ON i.po_id = po.po_id WHERE po.po_id = @Id", new { Id = po }));
    }

    [Fact(DisplayName = "지운 발주는 전환되지 않음")]
    public async Task ConvertOrder_Deleted_Rejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertOrder_Deleted_Rejected));
        if (w is null) return;
        var (po, _) = await w.PurchaseOrderAsync(await w.ItemAsync(), 10m);
        await w.Purchase.DeletePurchaseOrderAsync(po, w.T);
        Assert.Contains("찾을 수 없습니다", (await Rejects(() => w.Purchase.ConvertOrderToReceiptAsync(po, w.T))).Message);
        Assert.Equal(0, await w.ReceiptCountAsync(po));
    }

    [Fact(DisplayName = "이미 취소한 매입반품을 지우면 — 그 화면에 없는 [반품취소]를 안내하지 않음(D3g 검증 권고 2)")]
    public async Task DeleteCanceledReturn_NoCancelHint()
    {
        await using var w = await World.OpenAsync(_fx, nameof(DeleteCanceledReturn_NoCancelHint));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var back = await w.CreateReturnAsync(null, (item, 2m, w.Main));
        await w.Purchase.ConfirmPurchaseReturnAsync(back, w.T, null);
        await w.Purchase.CancelPurchaseReturnAsync(back, w.T, null);

        var ex = await Rejects(() => w.Purchase.DeletePurchaseReturnAsync(back, w.T));
        Assert.Contains("삭제할 수 없습니다", ex.Message);
        Assert.DoesNotContain("[", ex.Message);
        Assert.Equal(2m, await w.ReturnQtyAsync(back));
    }

    [Theory(DisplayName = "발주 줄과 이은 줄을 지우고 새 줄로 바꾼 매입이 있으면 — 발주를 못 지우고 그 번호를 알림. 매입을 지우면 지워짐")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeleteOrder_UnlinkedReceipt_Rejected(bool confirmed)
    {
        await using var w = await World.OpenAsync(_fx, nameof(DeleteOrder_UnlinkedReceipt_Rejected));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (po, _) = await w.PurchaseOrderAsync(item, 10m);
        var (receipt, no) = await w.Purchase.ConvertOrderToReceiptAsync(po, w.T);
        await w.Purchase.UpdatePurchaseReceiptAsync(receipt, w.ReceiptBody((null, item, 5m, w.Main), (null, item, 5m, w.Main)), w.T);
        Assert.Equal(2, await w.Db.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM purchase_receipt_items WHERE receipt_id = @Id AND COALESCE(po_item_id, '') = ''", new { Id = receipt })); // 한 줄로 바꾸면 발주 줄과 다시 이어진다
        if (confirmed) await w.Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());

        var ex = await Rejects(() => w.Purchase.DeletePurchaseOrderAsync(po, w.T));
        Assert.StartsWith($"매입명세서({no})", ex.Message);
        if (confirmed) return;
        await w.Purchase.DeletePurchaseReceiptAsync(receipt, w.T);
        await w.Purchase.DeletePurchaseOrderAsync(po, w.T);
    }

    private sealed partial class World
    {
        /// <summary>전환한 매입의 줄을 고치고, 줄 번호 없는 새 줄을 하나 더해 확정한다.</summary>
        public async Task ConvertAddLineConfirmAsync(string po, (string Item, decimal Qty) kept, (string Item, decimal Qty) added)
        {
            var (receipt, _) = await Purchase.ConvertOrderToReceiptAsync(po, T);
            var line = await ReceiptLineAsync(receipt);
            await Purchase.UpdatePurchaseReceiptAsync(receipt, ReceiptBody((line.LineId, kept.Item, kept.Qty, Main), (null, added.Item, added.Qty, Main)), T);
            await Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());
        }

        /// <summary>다시 전환해 확정한다. 남은 수량이 0이면 거절되는지, 아니면 꼭 그만큼인지 본다.</summary>
        public async Task ReceiveRestAsync(string po, decimal left)
        {
            if (left == 0m)
            {
                var ex = await Rejects(() => Purchase.ConvertOrderToReceiptAsync(po, T));
                Assert.Contains("다 받은 발주입니다", ex.Message);
                return;
            }

            var (rest, _) = await Purchase.ConvertOrderToReceiptAsync(po, T);
            Assert.Equal(left, (await ReceiptLineAsync(rest)).Qty);
            await Purchase.ConfirmReceiptAsync(rest, new ConfirmReceiptRequest());
        }

        public Task AddOrderLineAsync(string po, string item, decimal qty) => Db.ExecuteAsync("""
            INSERT INTO purchase_order_items (po_item_id, po_id, tenant_id, item_id, ordered_qty, received_qty, unit_price, supply_amount, vat_amount, item_status)
            VALUES (UUID(), @Po, @T, @Item, @Qty, 0, 100, @Qty * 100, @Qty * 10, 'pending')
            """, new { Po = po, T, Item = item, Qty = qty });

        /// <summary>발주를 매입으로 전환해 수량을 고쳐 저장하고 확정한다(화면에서 하는 차례 그대로).</summary>
        public async Task<string> ConvertAndConfirmAsync(string po, string item, decimal qty)
        {
            var (receipt, _) = await Purchase.ConvertOrderToReceiptAsync(po, T);
            var line = await ReceiptLineAsync(receipt);
            if (line.Qty != qty) await Purchase.UpdatePurchaseReceiptAsync(receipt, ReceiptBody((line.LineId, item, qty, Main)), T);
            await Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());
            return receipt;
        }

        public Task AllowOverReceiptAsync() => Db.ExecuteAsync(
            "INSERT INTO workflow_settings (setting_id, tenant_id, setting_key, setting_value, value_type, is_active) VALUES (UUID(), @T, 'purchase.over_receipt_allow', 'true', 'bool', 1)", new { T });

        public Task<string?> PurchaseOrderStatusAsync(string po)
            => Db.ExecuteScalarAsync<string?>("SELECT status FROM purchase_orders WHERE po_id = @Id", new { Id = po });

        public Task<int> ReceiptCountAsync(string po)
            => Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM purchase_receipts WHERE tenant_id = @T AND po_id = @Id", new { T, Id = po });

        public Task<decimal> LedgerQtyAsync(string item)
            => Db.ExecuteScalarAsync<decimal>("SELECT COALESCE(SUM(qty_in - qty_out), 0) FROM stock_ledger WHERE tenant_id = @T AND item_id = @Item", new { T, Item = item });
    }
}
