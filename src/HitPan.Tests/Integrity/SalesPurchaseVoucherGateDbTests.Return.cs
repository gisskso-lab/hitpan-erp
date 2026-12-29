using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Purchase;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261229 결함 37 — 매입반품: 산 수량 안에서만 · 나가는 창고 재고로 막고 · 창고마다 나가고 창고마다 돌아온다.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Fact(DisplayName = "결함 37 매입 10에 반품 11 저장 거절 · 한 장에 6 + 5 두 줄도 거절 · 글에 산 수량과 남은 수량")]
    public async Task CreateReturn_OverReceipt_Rejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CreateReturn_OverReceipt_Rejected));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var receipt = await w.ConfirmedReceiptAsync(item, 10m, w.Main);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => w.CreateReturnAsync(receipt, (item, 11m, w.Main)));
        Assert.Contains("10개를 샀고 남은 반품 가능 수량은 10개", ex.Message);
        await Assert.ThrowsAsync<InvalidOperationException>(() => w.CreateReturnAsync(receipt, (item, 6m, w.Main), (item, 5m, w.Second)));
        Assert.Equal(0, await w.ReturnCountAsync());
    }

    [Fact(DisplayName = "결함 37 매입 10에서 5를 반품 확정한 뒤 6은 거절 · 나머지 5는 됨")]
    public async Task SecondReturn_OnlyRemaining()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SecondReturn_OnlyRemaining));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var receipt = await w.ConfirmedReceiptAsync(item, 10m, w.Main);
        var first = await w.CreateReturnAsync(receipt, (item, 5m, w.Main));
        await w.Purchase.ConfirmPurchaseReturnAsync(first, w.T, "u");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => w.CreateReturnAsync(receipt, (item, 6m, w.Main)));
        Assert.Contains("남은 반품 가능 수량은 5개", ex.Message);
        await w.CreateReturnAsync(receipt, (item, 5m, w.Main));
        Assert.Equal(2, await w.ReturnCountAsync());
    }

    [Fact(DisplayName = "결함 37 저장한 반품 5를 11로 고치면 거절되고 그대로 · 10으로는 됨(자기 것을 두 번 세지 않음)")]
    public async Task UpdateReturn_CountsSelfOnce()
    {
        await using var w = await World.OpenAsync(_fx, nameof(UpdateReturn_CountsSelfOnce));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var receipt = await w.ConfirmedReceiptAsync(item, 10m, w.Main);
        var id = await w.CreateReturnAsync(receipt, (item, 5m, w.Main));

        await Assert.ThrowsAsync<InvalidOperationException>(() => w.Purchase.UpdatePurchaseReturnAsync(id, w.ReturnUpdateBody((item, 11m, w.Main)), w.T));
        Assert.Equal(5m, await w.ReturnQtyAsync(id));
        await w.Purchase.UpdatePurchaseReturnAsync(id, w.ReturnUpdateBody((item, 10m, w.Main)), w.T);
        Assert.Equal(10m, await w.ReturnQtyAsync(id));
        await w.Purchase.ConfirmPurchaseReturnAsync(id, w.T, "u");
        Assert.Equal(90m, await w.StockOfAsync(item, w.Main));
    }

    [Fact(DisplayName = "결함 37 나가는 창고에 재고가 모자라면 다른 창고에 있어도 거절 · 재고 · 원장 · 분개 · 잔액 그대로")]
    public async Task Confirm_OtherWarehouseShort_Rejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Confirm_OtherWarehouseShort_Rejected));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        await w.StockAsync(item, w.Second, 3m);
        var id = await w.CreateReturnAsync(null, (item, 5m, w.Second));
        var before = await w.FootprintAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => w.Purchase.ConfirmPurchaseReturnAsync(id, w.T, "u"));
        Assert.Contains("3개뿐이라 5개를 반품할 수 없습니다", ex.Message);
        Assert.Equal(before, await w.FootprintAsync());
        Assert.Equal("draft", await w.ReturnStatusAsync(id));
    }

    [Fact(DisplayName = "결함 37 같은 품목을 두 창고에서 반품 — 원장 두 줄 · 창고마다 빠지고, 취소하면 창고마다 돌아옴")]
    public async Task Confirm_TwoWarehouses_ThenCancel_RestoresEach()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Confirm_TwoWarehouses_ThenCancel_RestoresEach));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        await w.StockAsync(item, w.Second, 50m);
        var id = await w.CreateReturnAsync(null, (item, 3m, w.Main), (item, 4m, w.Second));
        await w.Purchase.ConfirmPurchaseReturnAsync(id, w.T, "u");
        Assert.Equal((97m, 46m), (await w.StockOfAsync(item, w.Main), await w.StockOfAsync(item, w.Second)));
        Assert.Equal(new[] { 3m, 4m }, (await w.Db.QueryAsync<decimal>(
            "SELECT qty_out FROM stock_ledger WHERE source_id = @Id AND source_type = 'purchase_return' ORDER BY qty_out", new { Id = id })).ToArray());

        await w.Purchase.CancelPurchaseReturnAsync(id, w.T, "u");
        Assert.Equal((100m, 50m), (await w.StockOfAsync(item, w.Main), await w.StockOfAsync(item, w.Second)));
    }

    [Fact(DisplayName = "결함 37 옛 방식으로 첫 창고에 몰아 적힌 반품을 취소 — 전표 줄이 아니라 원장에 적힌 창고로 돌아옴")]
    public async Task Cancel_OldFirstWarehouseReturn_UsesLedger()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Cancel_OldFirstWarehouseReturn_UsesLedger));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        await w.StockAsync(item, w.Second, 50m);
        // 한 창고(주 창고)에서 7 이 나간 원장을 만든 뒤, 전표 줄만 두 창고 3 + 4 로 바꿔 옛 모양을 흉내 낸다.
        var id = await w.CreateReturnAsync(null, (item, 7m, w.Main));
        await w.Purchase.ConfirmPurchaseReturnAsync(id, w.T, "u");
        await w.Db.ExecuteAsync("""
            UPDATE purchase_return_items SET qty = 3 WHERE return_id = @Id;
            INSERT INTO purchase_return_items (return_item_id, return_id, tenant_id, item_id, qty, unit_price, supply_amount, vat_amount, warehouse_id)
            VALUES (UUID(), @Id, @T, @Item, 4, 100, 400, 40, @Wh);
            """, new { Id = id, w.T, Item = item, Wh = w.Second });

        await w.Purchase.CancelPurchaseReturnAsync(id, w.T, "u");
        Assert.Equal((100m, 50m), (await w.StockOfAsync(item, w.Main), await w.StockOfAsync(item, w.Second)));
    }

    [Fact(DisplayName = "결함 46 되돌릴 분개가 없는 매입반품도 취소되고, 활동 기록에 그 사실이 남음")]
    public async Task CancelReturn_NoOriginalJournal_IsAudited()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CancelReturn_NoOriginalJournal_IsAudited));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var id = await w.CreateReturnAsync(null, (item, 2m, w.Main));
        // 분개 없이 확정된 옛 반품 흉내 — 재고 원장만 있고 분개는 없다.
        await w.Db.ExecuteAsync("""
            UPDATE purchase_returns SET status = 'confirmed' WHERE return_id = @Id;
            INSERT INTO stock_ledger (tenant_id, item_id, warehouse_id, ledger_date, ym, move_type, source_type, source_id, doc_no, qty_in, qty_out, unit_cost, supply_amount)
            VALUES (@T, @Item, @Wh, @Day, '2026-11', 'out', 'purchase_return', @Id, '반-옛', 0, 2, 100, 200);
            """, new { w.T, Id = id, Item = item, Wh = w.Main, Day });

        await w.Purchase.CancelPurchaseReturnAsync(id, w.T, "u");
        Assert.Equal("canceled", await w.ReturnStatusAsync(id));
        Assert.Contains(w.Audit.Invocations, i => i.Arguments.OfType<string>().Any(a => a.Contains("no_original", StringComparison.Ordinal)));
    }

    [Fact(DisplayName = "결함 60 마감된 달의 매입반품은 저장 · 고치기 · 지우기 모두 거절")]
    public async Task Return_ClosedMonth_Rejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Return_ClosedMonth_Rejected));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var id = await w.CreateReturnAsync(null, (item, 2m, w.Main));
        await w.CloseMonthAsync("202611");

        await Assert.ThrowsAsync<InvalidOperationException>(() => w.CreateReturnAsync(null, (item, 1m, w.Main)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => w.Purchase.UpdatePurchaseReturnAsync(id, w.ReturnUpdateBody((item, 1m, w.Main)), w.T));
        await Assert.ThrowsAsync<InvalidOperationException>(() => w.Purchase.DeletePurchaseReturnAsync(id, w.T));
        Assert.Equal(1, await w.ReturnCountAsync());
        Assert.Equal(2m, await w.ReturnQtyAsync(id));
    }

    [Fact(DisplayName = "결함 49 과세로 산 뒤 면세로 바꾼 품목의 반품 — 원 매입의 세금 비율을 따름")]
    public async Task Return_FollowsReceiptVat()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Return_FollowsReceiptVat));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var receipt = await w.ConfirmedReceiptAsync(item, 10m, w.Main);
        await w.Db.ExecuteAsync("UPDATE items SET tax_type = 'exempt' WHERE item_id = @Item", new { Item = item });

        var linked = await w.CreateReturnAsync(receipt, (item, 5m, w.Main));
        var free = await w.CreateReturnAsync(null, (item, 5m, w.Main));
        Assert.Equal(50m, await w.ReturnVatAsync(linked));
        Assert.Equal(0m, await w.ReturnVatAsync(free));
    }

    [Fact(DisplayName = "결함 29 저장한 매입반품을 다시 열면 적어 둔 사유가 함께 온다 — 고쳐 저장할 때 지워지지 않게")]
    public async Task ReturnDetail_CarriesReason()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ReturnDetail_CarriesReason));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var body = w.ReturnBody(null, (item, 2m, w.Main));
        body.ReturnReason = "색상 다름";
        body.ReturnReasonMemo = "두 개 모두";
        var id = (await w.Purchase.CreatePurchaseReturnAsync(body, w.T)).ReturnId;

        var detail = await w.Purchase.GetReturnDetailAsync(id, w.T);
        Assert.Equal(("색상 다름", "두 개 모두"), (detail!.ReturnReason, detail.ReturnReasonMemo));
    }

    private sealed partial class World
    {
        public async Task<string> ConfirmedReceiptAsync(string item, decimal qty, string warehouse)
        {
            var (receipt, _) = await ReceiptAsync(item, qty, warehouse);
            await Db.ExecuteAsync("UPDATE purchase_receipts SET status = 'confirmed' WHERE receipt_id = @Id", new { Id = receipt });
            return receipt;
        }

        public CreatePurchaseReturnRequest ReturnBody(string? receipt, params (string Item, decimal Qty, string Wh)[] lines) => new()
        {
            ReceiptId = receipt, PartnerId = Partner, ReturnDate = Day,
            Items = lines.Select(l => new CreatePurchaseReturnItemRequest
            {
                ItemId = l.Item, WarehouseId = l.Wh, Qty = l.Qty, UnitPrice = 100m, SupplyAmount = l.Qty * 100m, VatAmount = l.Qty * 10m,
            }).ToList(),
        };

        public UpdatePurchaseReturnRequest ReturnUpdateBody(params (string Item, decimal Qty, string Wh)[] lines) => new()
        {
            PartnerId = Partner, ReturnDate = Day, Items = ReturnBody(null, lines).Items,
        };

        public async Task<string> CreateReturnAsync(string? receipt, params (string Item, decimal Qty, string Wh)[] lines)
            => (await Purchase.CreatePurchaseReturnAsync(ReturnBody(receipt, lines), T)).ReturnId;

        public Task<int> ReturnCountAsync()
            => Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM purchase_returns WHERE tenant_id = @T AND is_deleted = 0", new { T });

        public Task<decimal> ReturnQtyAsync(string id)
            => Db.ExecuteScalarAsync<decimal>("SELECT COALESCE(SUM(qty), 0) FROM purchase_return_items WHERE return_id = @Id", new { Id = id });

        public Task<decimal> ReturnVatAsync(string id)
            => Db.ExecuteScalarAsync<decimal>("SELECT vat_amount FROM purchase_returns WHERE return_id = @Id", new { Id = id });

        public Task<string?> ReturnStatusAsync(string id)
            => Db.ExecuteScalarAsync<string?>("SELECT status FROM purchase_returns WHERE return_id = @Id", new { Id = id });
    }
}
