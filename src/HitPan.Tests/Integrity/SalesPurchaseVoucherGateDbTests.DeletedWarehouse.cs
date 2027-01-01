using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.DTOs.Sales;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261231 — 지운 창고로는 매입 · 판매를 저장하거나 확정하지 못한다. 되돌리는 길(취소 · 반품 · 이송으로 꺼내기)은 막지 않는다.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Theory(DisplayName = "지운 창고로 저장 · 고쳐 저장 — 창고 이름을 대며 거절하고 아무것도 바뀌지 않음. 우리 회사 창고가 아니면 이름 없이 거절")]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, true)]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    public async Task Save_DeletedWarehouse_Refused(bool purchase, bool update, bool otherCompany)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Save_DeletedWarehouse_Refused));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (doc, line) = await w.DraftAsync(purchase, item, 10m);
        var bad = otherCompany ? await w.OtherCompanyWarehouseAsync() : w.Second;
        await w.CloseWarehouseAsync(w.Second);
        var before = await w.VoucherLinesAsync();

        var error = await Rejects(() => (purchase, update) switch
        {
            (true, false) => w.Purchase.CreateReceiptAsync(new CreateReceiptRequest
            {
                PartnerId = w.Partner, ReceiptDate = Day,
                Items = { new() { ItemId = item, WarehouseId = w.Main, Qty = 1m, UnitPrice = 100m, SupplyAmount = 100m, VatAmount = 10m },
                          new() { ItemId = item, WarehouseId = bad, Qty = 1m, UnitPrice = 100m, SupplyAmount = 100m, VatAmount = 10m } },
            }),
            (true, true) => w.Purchase.UpdatePurchaseReceiptAsync(doc, w.ReceiptBody((line, item, 4m, bad)), w.T),
            (false, false) => w.Sales.CreateDeliveryAsync(new CreateDeliveryRequest
            {
                PartnerId = w.Partner, DeliveryDate = Day,
                Items = { new() { ItemId = item, WarehouseId = bad, Qty = 1m, UnitPrice = 100m, SupplyAmount = 100m, VatAmount = 10m } },
            }),
            _ => w.Sales.UpdateDeliveryAsync(doc, w.UpdateBody((line, item, 4m, bad)), w.T, "u"),
        });

        if (otherCompany)
        {
            Assert.Contains("이 회사에 등록되지 않은 창고", error.Message);
            Assert.DoesNotContain("남의 창고", error.Message);
        }
        else Assert.Equal("「둘째 창고」은(는) 지워진 창고입니다. 그 줄의 창고를 다시 고른 뒤 저장해 주세요.", error.Message);
        Assert.Equal(before, await w.VoucherLinesAsync());
    }

    [Theory(DisplayName = "지운 창고가 든 옛 초안의 확정 — 다시 고르라며 거절하고 초안 · 재고 · 원장 그대로")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Confirm_DeletedWarehouse_Refused(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Confirm_DeletedWarehouse_Refused));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var doc = await w.LinesAsync(purchase, (item, 1m, w.Main), (item, 2m, w.Second));
        await w.CloseWarehouseAsync(w.Second);
        var before = await w.FootprintAsync();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(await w.ConfirmLaterAsync(purchase, doc));

        Assert.Equal("「둘째 창고」은(는) 지워진 창고라 확정하지 못했습니다. 전표를 열어 창고를 다시 고르고 저장한 뒤 확정해 주세요.", error.Message);
        Assert.Equal("draft", await w.DocStatusAsync(purchase, doc));
        Assert.Equal(before, await w.FootprintAsync());
        Assert.Equal(0, await w.LedgerCountAsync(doc));
    }

    [Theory(DisplayName = "창고를 지우는 중에 확정 — 기다렸다가 거절, 지운 창고에 새 재고 0")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Confirm_WhileWarehouseDeleted_Refused(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Confirm_WhileWarehouseDeleted_Refused));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var doc = await w.LinesAsync(purchase, (item, 2m, w.Second));

        var error = await w.WhileUncommittedAsync(World.CloseWarehouseSql, new { Id = w.Second }, await w.ConfirmLaterAsync(purchase, doc));

        Assert.Contains("지워진 창고라 확정하지 못했습니다", Assert.IsType<InvalidOperationException>(error).Message);
        Assert.Equal("draft", await w.DocStatusAsync(purchase, doc));
        await w.AssertStockAsync(item, main: 100m, second: 0m);
    }

    [Fact(DisplayName = "창고를 지운 뒤에도 그 창고의 확정 전표는 되돌릴 수 있음 — 매출취소 · 판매반품 · 매입반품 · 이송으로 꺼내기")]
    public async Task DeletedWarehouse_UndoStillWorks()
    {
        await using var w = await World.OpenAsync(_fx, nameof(DeletedWarehouse_UndoStillWorks));
        if (w is null) return;
        var item = await w.TwoWarehouseItemAsync(0m, 100m);
        var receipt = await w.ConfirmedReceiptAsync(item, 10m, w.Second);   // 확정된 매입 전표만 만든다(재고는 위 100에 든 것으로 본다)
        var (cancelled, returned) = (await w.LinesAsync(purchase: false, (item, 5m, w.Second)), await w.LinesAsync(purchase: false, (item, 4m, w.Second)));
        await w.ConfirmDeliveryAsync(cancelled);
        await w.ConfirmDeliveryAsync(returned);
        await w.CloseWarehouseAsync(w.Second);

        await w.Sales.CancelConfirmedDeliveryAsync(cancelled, w.T, "u");
        await w.AssertStockAsync(item, main: 0m, second: 96m);

        var line = (await w.DeliveryLineAsync(returned)).LineId;
        var body = w.SalesReturnBody(returned, (item, line, 4m, false));
        body.Items[0].WarehouseId = w.Second;
        var back = (await w.Sales.CreateSalesReturnAsync(body, w.T)).ReturnId;
        await w.Sales.ConfirmSalesReturnAsync(back, w.T, "u");
        await w.AssertStockAsync(item, main: 0m, second: 100m);

        var (ret, _) = await w.Purchase.ConvertReceiptToReturnAsync(receipt, w.T);
        await w.Purchase.ConfirmPurchaseReturnAsync(ret, w.T, "u");
        await w.AssertStockAsync(item, main: 0m, second: 90m);

        await (await w.TransferLaterAsync(item, w.Second, w.Main, 90m))();
        await w.AssertStockAsync(item, main: 90m, second: 0m);
    }

    [Fact(DisplayName = "발주 때 고른 창고를 지운 뒤 매입으로 전환 — 막지 않고 기본 창고로 넣으며 전표 메모에 적음. 쓰는 창고 줄은 그대로")]
    public async Task ConvertOrder_DeletedWarehouse_FallsBackWithMemo()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertOrder_DeletedWarehouse_FallsBackWithMemo));
        if (w is null) return;
        var third = await w.WarehouseAsync("W3", "셋째 창고");
        var item = await w.ItemAsync();
        var (po, first) = await w.PurchaseOrderAsync(item, 10m);
        await w.AddOrderLineAsync(po, item, 3m);
        await w.Db.ExecuteAsync("UPDATE purchase_order_items SET warehouse_id = IF(po_item_id = @First, @Second, @Third) WHERE po_id = @Po",
            new { First = first, w.Second, Third = third, Po = po });
        await w.CloseWarehouseAsync(w.Second);

        var (receipt, _) = await w.Purchase.ConvertOrderToReceiptAsync(po, w.T);

        var lines = (await w.Db.QueryAsync<(string Wh, decimal Qty)>(
            "SELECT warehouse_id, qty FROM purchase_receipt_items WHERE receipt_id = @Id ORDER BY qty", new { Id = receipt })).ToList();
        Assert.Equal(new List<(string, decimal)> { (third, 3m), (w.Main, 10m) }, lines);
        var memo = await w.Db.ExecuteScalarAsync<string?>("SELECT memo FROM purchase_receipts WHERE receipt_id = @Id", new { Id = receipt });
        Assert.EndsWith("지워진 창고 「둘째 창고」 대신 「본사 창고」로 넣음", memo);
        await w.Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());
        Assert.Equal((10m, 0m, 3m), (await w.StockOfAsync(item, w.Main), await w.StockOfAsync(item, w.Second), await w.StockOfAsync(item, third)));
    }

    private sealed partial class World
    {
        /// <summary>창고를 지운 상태로 만든다. 저장만 한 전표가 쓰면 화면의 지우기는 막히므로, 그 막이가 없던 옛 판처럼 바로 적는다.</summary>
        public Task CloseWarehouseAsync(string id) => Db.ExecuteAsync(CloseWarehouseSql, new { Id = id });

        public async Task<string> WarehouseAsync(string code, string name, string? tenant = null)
        {
            var id = Guid.NewGuid().ToString();
            await Db.ExecuteAsync("""
                INSERT INTO warehouses (warehouse_id, tenant_id, wh_code, wh_name, wh_type, is_active, created_at, updated_at)
                VALUES (@Id, @Tenant, @Code, @Name, 'main', 1, NOW(6), NOW(6))
                """, new { Id = id, Tenant = tenant ?? T, Code = code, Name = name });
            return id;
        }

        public Task<string> OtherCompanyWarehouseAsync() => WarehouseAsync("MAIN", "남의 창고", Guid.NewGuid().ToString());

        /// <summary>매입 · 판매 전표의 줄과 수주를 한 줄로 — 거절된 저장이 아무것도 남기지 않았는지 본다.</summary>
        public Task<string?> VoucherLinesAsync() => Db.ExecuteScalarAsync<string?>("""
            SELECT CONCAT_WS('|',
                (SELECT GROUP_CONCAT(receipt_id, warehouse_id, qty ORDER BY receipt_item_id) FROM purchase_receipt_items WHERE tenant_id = @T),
                (SELECT GROUP_CONCAT(delivery_id, warehouse_id, qty ORDER BY delivery_item_id) FROM sales_delivery_items WHERE tenant_id = @T),
                (SELECT COUNT(*) FROM purchase_receipts WHERE tenant_id = @T), (SELECT COUNT(*) FROM sales_deliveries WHERE tenant_id = @T),
                (SELECT COUNT(*) FROM sales_orders WHERE tenant_id = @T))
            """, new { T });
    }
}
