using System;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.DTOs.Sales;
using Xunit;

namespace HitPan.Tests.Integrity;

// 결함 49 — 저장 · 전환 · 자동발주 · 확정이 모두 품목의 세금 구분을 따른다. 단가 100 · 수량 10(공급가 1,000) · 화면이 보내는 세금은 늘 100.
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    private static readonly (decimal, decimal) NoTax = (0m, 0m);
    private static readonly (decimal, decimal) Taxed = (100m, 100m);

    [Theory(DisplayName = "결함 49 새로 저장(수주 · 거래명세서 · 발주 · 매입)과 수주 고쳐 저장 — 면세면 줄 · 머리 세금 0, 과세면 화면 값 그대로")]
    [InlineData("exempt")]
    [InlineData("taxable")]
    public async Task Save_FollowsItemTax(string taxType)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Save_FollowsItemTax));
        if (w is null) return;
        var item = await w.ItemAsync(taxType: taxType);
        var expected = taxType == "exempt" ? NoTax : Taxed;

        var order = await w.Sales.CreateOrderAsync(new CreateSalesOrderRequest
        {
            PartnerId = w.Partner, OrderDate = Day,
            Items = { new CreateSalesOrderItemRequest { ItemId = item, OrderedQty = 10m, UnitPrice = 100m, SupplyAmount = 1000m, VatAmount = 100m } },
        });
        Assert.Equal(expected, await w.TaxAsync("sales_orders", "sales_order_items", "order_id", order));

        var (draft, _) = await w.DraftOrderAsync(item, 3m);
        await w.Sales.UpdateOrderAsync(draft, w.OrderBody(item, 10m), w.T);
        Assert.Equal(expected, await w.TaxAsync("sales_orders", "sales_order_items", "order_id", draft));

        var delivery = await w.CreateDirectDeliveryAsync(item);
        Assert.Equal(expected, await w.TaxAsync("sales_deliveries", "sales_delivery_items", "delivery_id", delivery));
        var auto = await w.Db.ExecuteScalarAsync<string>("SELECT order_id FROM sales_deliveries WHERE delivery_id = @D", new { D = delivery });
        Assert.Equal(expected, await w.TaxAsync("sales_orders", "sales_order_items", "order_id", auto!));   // 따라 생긴 수주도 같은 값

        var po = await w.Purchase.CreateOrderAsync(new CreatePurchaseOrderRequest
        {
            PartnerId = w.Partner, PoDate = Day,
            Items = { new CreatePurchaseOrderItemRequest { ItemId = item, OrderedQty = 10m, UnitPrice = 100m, SupplyAmount = 1000m, VatAmount = 100m } },
        });
        Assert.Equal(expected, await w.TaxAsync("purchase_orders", "purchase_order_items", "po_id", po));

        var receipt = await w.CreateReceiptAsync(item);
        Assert.Equal(expected, await w.TaxAsync("purchase_receipts", "purchase_receipt_items", "receipt_id", receipt));
    }

    [Fact(DisplayName = "결함 49 품명만 보낸 거래명세서 줄도 면세 품목을 찾아 세금 0")]
    public async Task CreateDelivery_ByName_FollowsItemTax()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CreateDelivery_ByName_FollowsItemTax));
        if (w is null) return;
        var item = await w.ItemAsync(taxType: "exempt");
        var delivery = await w.CreateDirectDeliveryAsync(itemId: "", itemName: "시험 품목");
        Assert.Equal(NoTax, await w.TaxAsync("sales_deliveries", "sales_delivery_items", "delivery_id", delivery));
        Assert.Equal(item, await w.Db.ExecuteScalarAsync<string>("SELECT item_id FROM sales_delivery_items WHERE delivery_id = @D", new { D = delivery }));
    }

    [Theory(DisplayName = "결함 49 수주 → 거래명세서, 발주 → 매입 전환 — 면세 줄 0 · 과세 줄 10%")]
    [InlineData("exempt")]
    [InlineData("taxable")]
    public async Task Convert_FollowsItemTax(string taxType)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Convert_FollowsItemTax));
        if (w is null) return;
        var item = await w.ItemAsync(taxType: taxType);
        var expected = taxType == "exempt" ? NoTax : Taxed;

        var (order, _) = await w.OrderAsync(item, 10m);
        var (delivery, _) = await w.Sales.ConvertOrderToDeliveryAsync(order, w.T);
        Assert.Equal(expected, await w.TaxAsync("sales_deliveries", "sales_delivery_items", "delivery_id", delivery));

        var (po, _) = await w.PurchaseOrderAsync(item, 10m);
        var (receipt, _) = await w.Purchase.ConvertOrderToReceiptAsync(po, w.T);
        Assert.Equal(expected, await w.TaxAsync("purchase_receipts", "purchase_receipt_items", "receipt_id", receipt));
    }

    [Fact(DisplayName = "결함 49 자동발주 — 면세 줄 0 · 과세 줄 10%, 머리는 줄의 합(추천 수량이 비어도)")]
    public async Task AutoOrder_FollowsItemTax_HeadIsLineSum()
    {
        await using var w = await World.OpenAsync(_fx, nameof(AutoOrder_FollowsItemTax_HeadIsLineSum));
        if (w is null) return;
        var (free, taxed) = (await w.ItemAsync(taxType: "exempt"), await w.ItemAsync(stock: 2m));
        // 20270101 — 살 수량은 화면이 보낸 값이 아니라 상품의 기본 발주수량과 지금 재고로 정한다.
        await w.Db.ExecuteAsync("UPDATE items SET auto_order_qty = 10 WHERE item_id = @free; UPDATE items SET safety_stock = 7 WHERE item_id = @taxed", new { free, taxed });

        var made = Assert.Single(await w.Sales.CreateAutoOrdersAsync(new[]
        {
            new AutoOrderCandidateDto { ItemId = free, PartnerId = w.Partner, SuggestedOrderQty = 10m, UnitPrice = 100m },
            new AutoOrderCandidateDto { ItemId = taxed, PartnerId = w.Partner, SuggestedOrderQty = 0m, SafetyQty = 7m, CurrentQty = 2m, UnitPrice = 100m },
        }, w.T));

        Assert.True(made.Success, made.Reason);
        Assert.Equal((1500m, 50m), await w.Db.QuerySingleAsync<(decimal, decimal)>("SELECT total_amount, vat_amount FROM purchase_orders WHERE po_id = @Id", new { Id = made.PoId }));
        Assert.Equal(0m, await w.Db.ExecuteScalarAsync<decimal>("SELECT vat_amount FROM purchase_order_items WHERE po_id = @Id AND item_id = @Item", new { Id = made.PoId, Item = free }));
        Assert.Equal((500m, 50m), await w.Db.QuerySingleAsync<(decimal, decimal)>("SELECT supply_amount, vat_amount FROM purchase_order_items WHERE po_id = @Id AND item_id = @Item", new { Id = made.PoId, Item = taxed }));
    }

    [Theory(DisplayName = "결함 49 세금이 잘못 적힌 옛 초안을 확정 — 면세 줄 · 머리 · 분개의 세금이 0, 과세 줄은 그대로")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConfirmOldDraft_FixesTax(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConfirmOldDraft_FixesTax));
        if (w is null) return;
        var (free, taxed) = (await w.ItemAsync(stock: 100m, taxType: "exempt"), await w.ItemAsync(stock: 100m));
        var (doc, _) = await w.DraftAsync(purchase, free, 20m);
        await w.AddLineAsync(purchase, doc, taxed, 10m, null!);

        await (await w.ConfirmLaterAsync(purchase, doc))();

        var expected = (100m, 100m);   // 면세 2,000 → 0, 과세 1,000 → 100
        Assert.Equal(expected, purchase
            ? await w.TaxAsync("purchase_receipts", "purchase_receipt_items", "receipt_id", doc)
            : await w.TaxAsync("sales_deliveries", "sales_delivery_items", "delivery_id", doc));
        Assert.Equal((100m, 3100m), await w.JournalAsync(doc, purchase ? "17600" : "25500"));
    }

    [Theory(DisplayName = "결함 49 옛 초안 반품을 확정 — 원 거래가 있으면 그때 비율(10%), 없으면 면세 0")]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task ConfirmOldReturnDraft_FixesTax(bool purchase, bool linked)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConfirmOldReturnDraft_FixesTax));
        if (w is null) return;
        var (item, delivery, line) = await w.SoldAsync(10m);   // 과세로 팔고 산 뒤 면세로 바꾼다
        var receipt = await w.ConfirmedReceiptAsync(item, 10m, w.Main);
        var ret = purchase
            ? await w.CreateReturnAsync(linked ? receipt : null, (item, 5m, w.Main))
            : await w.CreateSalesReturnAsync(linked ? delivery : null, (item, linked ? line : null, 5m, false));
        var (head, lines) = purchase ? ("purchase_returns", "purchase_return_items") : ("sales_returns", "sales_return_items");
        await w.Db.ExecuteAsync($"""
            UPDATE items SET tax_type = 'exempt' WHERE item_id = @Item;
            UPDATE {head} SET vat_amount = 77 WHERE return_id = @Ret;
            UPDATE {lines} SET vat_amount = 77 WHERE return_id = @Ret;
            """, new { Item = item, Ret = ret });

        if (purchase) await w.Purchase.ConfirmPurchaseReturnAsync(ret, w.T, "u");
        else await w.Sales.ConfirmSalesReturnAsync(ret, w.T, "u");

        var vat = linked ? 50m : 0m;
        Assert.Equal((vat, vat), await w.TaxAsync(head, lines, "return_id", ret));
        Assert.Equal((vat, 500m + vat), await w.JournalAsync(ret, purchase ? "17600" : "25500"));
    }

    private sealed partial class World
    {
        public Task<(decimal Head, decimal Lines)> TaxAsync(string head, string lines, string idColumn, string id)
            => Db.QuerySingleAsync<(decimal, decimal)>(
                $"SELECT h.vat_amount, (SELECT SUM(vat_amount) FROM {lines} WHERE {idColumn} = @Id) FROM {head} h WHERE h.{idColumn} = @Id AND h.tenant_id = @T", new { Id = id, T });

        /// <summary>그 전표의 분개에서 세금 계정에 적힌 금액과 차변 합.</summary>
        public Task<(decimal Tax, decimal Total)> JournalAsync(string doc, string taxAccount)
            => Db.QuerySingleAsync<(decimal, decimal)>("""
                SELECT COALESCE(SUM(IF(l.account_code = @Tax, l.debit_amount + l.credit_amount, 0)), 0), COALESCE(SUM(l.debit_amount), 0)
                  FROM journal_entries e JOIN journal_lines l ON l.entry_id = e.entry_id WHERE e.tenant_id = @T AND e.source_id = @Doc
                """, new { T, Doc = doc, Tax = taxAccount });

        public async Task<string> CreateDirectDeliveryAsync(string itemId, string? itemName = null)
            => (await Sales.CreateDeliveryAsync(new CreateDeliveryRequest
            {
                PartnerId = Partner, DeliveryDate = Day,
                Items = new() { new CreateDeliveryItemRequest { ItemId = itemId, ItemName = itemName, Qty = 10m, UnitPrice = 100m, SupplyAmount = 1000m, VatAmount = 100m } },
            })).Id;

        public Task<string> CreateReceiptAsync(string item) => Purchase.CreateReceiptAsync(new CreateReceiptRequest
        {
            PartnerId = Partner, ReceiptDate = Day,
            Items = { new CreateReceiptItemRequest { ItemId = item, Qty = 10m, UnitPrice = 100m, SupplyAmount = 1000m, VatAmount = 100m } },
        });
    }
}
