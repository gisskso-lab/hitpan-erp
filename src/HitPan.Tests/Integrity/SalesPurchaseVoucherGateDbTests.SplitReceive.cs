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

    private sealed partial class World
    {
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
