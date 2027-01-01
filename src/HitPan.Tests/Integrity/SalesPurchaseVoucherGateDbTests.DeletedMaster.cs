using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261231 — 지운 업체 · 지운 상품으로는 견적 · 수주 · 명세서 · 발주 · 매입을 새로 만들거나 고치지 못한다. 되돌리는 길(반품 · 취소 · 수금 · 지급)과 「중지」는 막지 않는다.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    private const string Ghost = "가공급", GhostItem = "가상품", Stranger = "남의 업체";

    /// <summary>전표를 새로 만들거나 고치는 문 열둘.</summary>
    private static readonly string[] Doors =
    {
        "견적 저장", "견적 고침", "견적에서 수주로", "수주 저장", "수주 고침", "명세서 저장", "명세서 고침", "명세서 묶음 저장",
        "발주 저장", "발주 고침", "매입 저장", "매입 고침",
    };

    public static IEnumerable<object[]> DoorsByBad() => Doors.SelectMany(d => new[] { "지운 업체", "지운 상품", "다른 회사 업체" }.Select(b => new object[] { d, b }));

    [Theory(DisplayName = "지운 업체 · 지운 상품으로 저장 · 고침 — 이름을 대며 거절하고 아무것도 바뀌지 않음. 다른 회사 업체면 이름 없이 거절")]
    [MemberData(nameof(DoorsByBad))]
    public async Task Save_DeletedMaster_Refused(string door, string bad)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Save_DeletedMaster_Refused));
        if (w is null) return;
        var (partner, item) = (w.Partner, await w.ItemAsync(stock: 100m));
        var ghostItem = await w.GhostItemAsync();
        if (bad == "지운 상품") item = ghostItem;
        else partner = await w.NamedPartnerAsync(bad == "지운 업체" ? Ghost : Stranger, bad == "지운 업체" ? null : Guid.NewGuid().ToString());
        var act = await w.DoorAsync(door, partner, item);
        if (bad == "지운 업체") await w.DeletePartnerAsync(partner);
        if (bad == "지운 상품") await w.DeleteItemAsync(item);
        var before = await w.PapersAsync();

        var error = await Rejects(act);

        Assert.Equal(bad switch
        {
            "지운 업체" => $"「{Ghost}」은(는) 지운 업체입니다. 업체를 다시 고른 뒤 저장해 주세요.",
            "지운 상품" => $"「{GhostItem}」은(는) 지운 상품입니다. 그 줄의 상품을 다시 고른 뒤 저장해 주세요.",
            _ => PartnerTenantGuard.NotThisTenantPartnerMessage,
        }, error.Message);
        Assert.Equal(before, await w.PapersAsync());
    }

    [Theory(DisplayName = "지운 업체가 자동발주 공급처 — 매입까지 자동을 골라도 멈추고 발주서 0 · 줄 돈 0 · 알림은 「부족」 그대로")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AutoOrder_DeletedSupplier_Stops(bool fromSale)
    {
        await using var w = await World.OpenAsync(_fx, nameof(AutoOrder_DeletedSupplier_Stops));
        if (w is null) return;
        var (item, alert, supplier) = await w.ShortFromAsync(Ghost);
        await w.DeletePartnerAsync(supplier);

        // 거절되지 않으면 무엇이 생겼는지 먼저 보이게 셈부터 견준다.
        var error = await Record.ExceptionAsync(w.AutoOrder(fromSale, item, alert, supplier));

        Assert.Equal((0, 0, 0m), await w.OrderedAsync(supplier));
        Assert.Equal("자동발주 공급처가 지운 업체입니다. 상품에서 다시 골라 주세요.", Assert.IsType<InvalidOperationException>(error).Message);
        Assert.Equal("pending", await AlertStatusAsync(w, w.T, item));
    }

    [Theory(DisplayName = "자동발주 후보 — 지운 업체는 「공급처 없음」으로 보임. 중지한 업체는 그대로 보임")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AutoOrderCandidates_DeletedSupplier_ShownAsNone(bool fromSale)
    {
        await using var w = await World.OpenAsync(_fx, nameof(AutoOrderCandidates_DeletedSupplier_ShownAsNone));
        if (w is null) return;
        var (item, _, supplier) = await w.ShortFromAsync(Ghost);
        var ask = await w.CandidatesOfAsync(fromSale, item);
        await w.PauseAsync("partners", "partner_id", supplier);
        var paused = Assert.Single(await ask());
        Assert.Equal((supplier, Ghost), (paused.PartnerId, paused.PartnerName));

        await w.DeletePartnerAsync(supplier);

        var gone = Assert.Single(await ask());
        Assert.Equal((item, null, null), (gone.ItemId, gone.PartnerId, gone.PartnerName));
    }

    [Fact(DisplayName = "업체 · 상품을 지운 뒤에도 그 확정 전표는 되돌릴 수 있음 — 매출취소 · 판매반품 · 매입반품 · 수금 · 지급")]
    public async Task DeletedMaster_UndoStillWorks()
    {
        await using var w = await World.OpenAsync(_fx, nameof(DeletedMaster_UndoStillWorks));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (receipt, whole) = ((await w.ReceiptAsync(item, 10m, w.Main)).ReceiptId, (await w.ReceiptAsync(item, 2m, w.Main)).ReceiptId);
        foreach (var id in new[] { receipt, whole }) await w.Purchase.ConfirmReceiptAsync(id, new ConfirmReceiptRequest());
        var (cancelled, _) = await w.DeliveryAsync(null, null, item, 5m, w.Main);
        var (returned, line) = await w.DeliveryAsync(null, null, item, 4m, w.Main);
        await w.ConfirmDeliveryAsync(cancelled);
        await w.ConfirmDeliveryAsync(returned);
        Assert.Equal(103m, await w.StockOfAsync(item, w.Main));
        await w.DeletePartnerAsync(w.Partner);
        await w.DeleteItemAsync(item);

        await w.Sales.CancelConfirmedDeliveryAsync(cancelled, w.T, "u");
        Assert.Equal(108m, await w.StockOfAsync(item, w.Main));

        var back = await w.CreateSalesReturnAsync(returned, (item, line, 2m, false));
        await w.UpdateSalesReturnAsync(back, returned, (item, line, 1m, false));
        await w.Sales.ConfirmSalesReturnAsync(back, w.T, "u");
        Assert.Equal(109m, await w.StockOfAsync(item, w.Main));

        var made = await w.CreateReturnAsync(receipt, (item, 3m, w.Main));
        await w.Purchase.UpdatePurchaseReturnAsync(made, w.ReturnUpdateBody((item, 2m, w.Main)), w.T);
        await w.Purchase.ConfirmPurchaseReturnAsync(made, w.T, "u");
        var (all, _) = await w.Purchase.ConvertReceiptToReturnAsync(whole, w.T);
        await w.Purchase.ConfirmPurchaseReturnAsync(all, w.T, "u");
        Assert.Equal(105m, await w.StockOfAsync(item, w.Main));

        var money = new CollectionService(w.Db, Mock.Of<IAuditService>());
        await money.CreateCollectionAsync(new CreateCollectionRequest { PartnerId = w.Partner, CollectionDate = Day, Amount = 100m, CollectionMethod = "cash" }, w.T, "u");
        await money.CreatePaymentAsync(new CreatePaymentRequest { PartnerId = w.Partner, PaymentDate = Day, Amount = 100m, PaymentMethod = "cash", PaymentType = "purchase" }, w.T, "u");
        Assert.Equal((1, 1), await w.Db.QuerySingleAsync<(int, int)>(
            "SELECT (SELECT COUNT(*) FROM collections WHERE tenant_id = @T), (SELECT COUNT(*) FROM payments WHERE tenant_id = @T)", new { w.T }));
    }

    [Fact(DisplayName = "중지한 업체 · 중지한 상품은 막지 않음 — 문 열둘과 자동발주 둘이 모두 됨")]
    public async Task PausedMaster_StillSaves()
    {
        await using var w = await World.OpenAsync(_fx, nameof(PausedMaster_StillSaves));
        if (w is null) return;
        var (partner, item) = (await w.NamedPartnerAsync(Ghost), await w.ItemAsync(stock: 100m));
        await w.PauseAsync("partners", "partner_id", partner);
        await w.PauseAsync("items", "item_id", item);
        foreach (var door in Doors)
        {
            var error = await Record.ExceptionAsync(await w.DoorAsync(door, partner, item));
            Assert.True(error is null, $"{door}: {error?.Message}");
        }

        foreach (var fromSale in new[] { true, false })
        {
            var (needed, alert, supplier) = await w.ShortFromAsync("쉬는 공급처");
            await w.PauseAsync("partners", "partner_id", supplier);
            await w.AutoOrder(fromSale, needed, alert, supplier)();
            Assert.Equal((1, 1, 11_000m), await w.OrderedAsync(supplier));
        }
    }

    [Theory(DisplayName = "20270101 저장한 뒤 업체 · 상품이 지워진 초안을 확정 — 이름을 대며 거절하고 장부 · 초안 그대로")]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Confirm_DeletedMaster_Refused(bool purchase, bool partnerGone)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Confirm_DeletedMaster_Refused));
        if (w is null) return;
        var item = await w.GhostItemAsync();
        var (doc, _) = await w.DraftAsync(purchase, item, 10m);
        await (partnerGone ? w.DeletePartnerAsync(w.Partner) : w.DeleteItemAsync(item));
        var before = await w.FootprintAsync();

        var error = await Rejects(await w.ConfirmLaterAsync(purchase, doc));

        Assert.Equal(partnerGone ? "「시험 거래처」은(는) 지운 업체입니다. 업체를 다시 고른 뒤 저장해 주세요."
            : $"「{GhostItem}」은(는) 지운 상품입니다. 그 줄의 상품을 다시 고른 뒤 저장해 주세요.", error.Message);
        Assert.Equal(before, await w.FootprintAsync());
        Assert.Equal("draft", await w.DocStatusAsync(purchase, doc));
    }

    [Theory(DisplayName = "20270101 상품 번호가 빈 줄이 든 초안을 확정 — 거절하고 원장 0 · 초안 그대로")]
    [InlineData(true, "")]
    [InlineData(true, " ")]
    [InlineData(true, null)]
    [InlineData(false, "")]
    [InlineData(false, " ")]
    [InlineData(false, null)]
    public async Task Confirm_BlankItem_Refused(bool purchase, string? blank)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Confirm_BlankItem_Refused));
        if (w is null) return;
        await w.AllowNegativeStockAsync();   // 재고 검사가 먼저 막아 주지 않는 회사
        var item = await w.ItemAsync(stock: 100m);
        var doc = await w.LinesAsync(purchase, (item, 10m, w.Main), ("(빈 자리)", 1m, w.Main));
        await w.Db.ExecuteAsync($"UPDATE {(purchase ? "purchase_receipt_items" : "sales_delivery_items")} SET item_id = @blank WHERE tenant_id = @T AND item_id = '(빈 자리)'", new { blank, w.T });
        var before = await w.FootprintAsync();

        var error = await Record.ExceptionAsync(await w.ConfirmLaterAsync(purchase, doc));

        Assert.Equal(before, await w.FootprintAsync());
        Assert.Equal("상품을 고르지 않은 줄이 있습니다. 상품을 골라 저장한 뒤 확정해 주세요.", Assert.IsType<InvalidOperationException>(error).Message);
        Assert.Equal("draft", await w.DocStatusAsync(purchase, doc));
    }

    [Theory(DisplayName = "20270101 저장한 뒤 업체 · 상품을 중지한 초안 — 확정됨")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Confirm_PausedMaster_Works(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Confirm_PausedMaster_Works));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (doc, _) = await w.DraftAsync(purchase, item, 10m);
        await w.PauseAsync("partners", "partner_id", w.Partner);
        await w.PauseAsync("items", "item_id", item);
        await (await w.ConfirmLaterAsync(purchase, doc))();
        await w.AssertBooksAsync(purchase, doc, item, qty: 10m, stockBefore: 100m);
    }

    private sealed partial class World
    {
        /// <summary>업체를 지운 상태로 만든다. 저장만 한 전표가 쓰면 화면의 지우기는 막히므로 지우기가 적는 값만 바로 적는다.</summary>
        public Task DeletePartnerAsync(string id) => Db.ExecuteAsync("UPDATE partners SET is_deleted = 1, is_active = 0, deleted_at = NOW(6) WHERE partner_id = @Id", new { Id = id });

        public Task DeleteItemAsync(string id) => Db.ExecuteAsync("UPDATE items SET is_deleted = 1, is_active = 0, deleted_at = NOW(6) WHERE item_id = @Id", new { Id = id });

        public Task PauseAsync(string table, string key, string id) => Db.ExecuteAsync($"UPDATE {table} SET is_active = 0 WHERE {key} = @Id", new { Id = id });

        public async Task<string> NamedPartnerAsync(string name, string? tenant = null)
        {
            var id = Guid.NewGuid().ToString();
            await Db.ExecuteAsync("""
                INSERT INTO partners (partner_id, tenant_id, partner_code, partner_name, partner_type, is_active, created_at, updated_at)
                VALUES (@Id, @Tenant, @Code, @Name, 'both', 1, NOW(6), NOW(6))
                """, new { Id = id, Tenant = tenant ?? T, Code = id[..8], Name = name });
            return id;
        }

        public async Task<string> GhostItemAsync()
        {
            var id = await ItemAsync(stock: 100m);
            await Db.ExecuteAsync("UPDATE items SET item_name = @GhostItem WHERE item_id = @Id", new { GhostItem, Id = id });
            return id;
        }

        /// <summary>그 문으로 그 업체 · 상품 한 줄을 넣는 일. 고치는 문은 성한 초안을 먼저 만들어 둔다.</summary>
        public async Task<Func<Task>> DoorAsync(string door, string partner, string item)
        {
            var good = await ItemAsync(stock: 100m);
            var quotes = new QuotationService(Db, Tenant());
            List<QuotationItemDto> QuoteLines(string id) => new() { new() { ItemId = id, Qty = 1m, UnitPrice = 100m, Amount = 100m, VatAmount = 10m } };
            Task<string> QuoteAsync(string who, string what) => quotes.CreateAsync(T, new CreateQuotationRequest { PartnerId = who, QuoteDate = Day, Items = QuoteLines(what) });
            CreateDeliveryRequest Delivery()
            {
                var body = BatchBody(Day, item);
                body.PartnerId = partner;
                return body;
            }
            switch (door)
            {
                case "견적 저장": return () => QuoteAsync(partner, item);
                case "견적 고침":
                {
                    var quote = await QuoteAsync(Partner, good);
                    return () => quotes.UpdateAsync(T, quote, new UpdateQuotationRequest { PartnerId = partner, QuoteDate = Day, Status = "draft", Items = QuoteLines(item) });
                }
                case "견적에서 수주로":
                {
                    // 업체가 거절한 견적은 지우기를 막지 않는다. 그래서 그 뒤 업체 · 상품을 지울 수 있다.
                    var quote = await QuoteAsync(Partner, good);
                    await Db.ExecuteAsync("UPDATE quotations SET partner_id = @partner, status = 'rejected' WHERE quote_id = @quote; UPDATE quotation_items SET item_id = @item WHERE quote_id = @quote", new { partner, item, quote });
                    return () => quotes.ConvertToSalesOrderAsync(T, quote);
                }
                case "수주 저장":
                    return () => Sales.CreateOrderAsync(new CreateSalesOrderRequest
                    {
                        PartnerId = partner, OrderDate = Day, Items = { new() { ItemId = item, OrderedQty = 1m, UnitPrice = 100m, SupplyAmount = 100m, VatAmount = 10m } },
                    });
                case "수주 고침":
                {
                    var (order, _) = await DraftOrderAsync(good, 5m);
                    var body = OrderBody(item, 1m);
                    body.PartnerId = partner;
                    return () => Sales.UpdateOrderAsync(order, body, T);
                }
                case "명세서 저장": return () => Sales.CreateDeliveryAsync(Delivery());
                case "명세서 고침":
                {
                    var (delivery, line) = await DeliveryAsync(null, null, good, 5m, Main);
                    var body = UpdateBody((line, item, 1m, Main));
                    body.PartnerId = partner;
                    return () => Sales.UpdateDeliveryAsync(delivery, body, T, "u");
                }
                case "명세서 묶음 저장":
                    return async () =>
                    {
                        // 묶음은 거절을 던지지 않고 건마다 돌려준다. 성한 한 장이 앞에 있어도 함께 저장되지 않아야 한다.
                        var results = await Batch.SaveBatchAsync(new() { BatchBody(Day, good), Delivery() });
                        if (results.FirstOrDefault(r => !r.Success) is { } failed) throw new InvalidOperationException(failed.ErrorMessage);
                    };
                case "발주 저장":
                    return () => Purchase.CreateOrderAsync(new CreatePurchaseOrderRequest
                    {
                        PartnerId = partner, PoDate = Day, Items = { new() { ItemId = item, OrderedQty = 1m, UnitPrice = 100m, SupplyAmount = 100m, VatAmount = 10m } },
                    });
                case "발주 고침":
                {
                    var (po, line) = await PurchaseOrderAsync(good, 5m);
                    var body = OrderBody((line, item, 1m));
                    body.PartnerId = partner;
                    return () => Purchase.UpdatePurchaseOrderAsync(po, body, T);
                }
                case "매입 저장":
                    return () => Purchase.CreateReceiptAsync(new CreateReceiptRequest
                    {
                        PartnerId = partner, ReceiptDate = Day, Items = { new() { ItemId = item, WarehouseId = Main, Qty = 1m, UnitPrice = 100m, SupplyAmount = 100m, VatAmount = 10m } },
                    });
                case "매입 고침":
                {
                    var (receipt, line) = await ReceiptAsync(good, 5m, Main);
                    var body = ReceiptBody((line, item, 1m, Main));
                    body.PartnerId = partner;
                    return () => Purchase.UpdatePurchaseReceiptAsync(receipt, body, T);
                }
                default: throw new ArgumentOutOfRangeException(nameof(door), door, null);
            }
        }

        /// <summary>다섯 전표의 머리와 줄을 한 줄로 — 거절된 저장이 아무것도 남기지 않았는지 본다.</summary>
        public Task<string?> PapersAsync() => Db.ExecuteScalarAsync<string?>("""
            SELECT CONCAT_WS('|',
                (SELECT COALESCE(GROUP_CONCAT(quote_id, partner_id, status, total_amount ORDER BY quote_id), '-') FROM quotations WHERE tenant_id = @T),
                (SELECT COALESCE(GROUP_CONCAT(d.quote_id, d.item_id, d.qty ORDER BY d.quote_id, d.item_id), '-') FROM quotation_items d JOIN quotations h ON h.quote_id = d.quote_id WHERE h.tenant_id = @T),
                (SELECT COALESCE(GROUP_CONCAT(order_id, partner_id, status, total_amount ORDER BY order_id), '-') FROM sales_orders WHERE tenant_id = @T),
                (SELECT COALESCE(GROUP_CONCAT(order_item_id, item_id, ordered_qty ORDER BY order_item_id), '-') FROM sales_order_items WHERE tenant_id = @T),
                (SELECT COALESCE(GROUP_CONCAT(delivery_id, partner_id, status, total_amount ORDER BY delivery_id), '-') FROM sales_deliveries WHERE tenant_id = @T),
                (SELECT COALESCE(GROUP_CONCAT(delivery_item_id, item_id, qty ORDER BY delivery_item_id), '-') FROM sales_delivery_items WHERE tenant_id = @T),
                (SELECT COALESCE(GROUP_CONCAT(po_id, partner_id, status, total_amount ORDER BY po_id), '-') FROM purchase_orders WHERE tenant_id = @T),
                (SELECT COALESCE(GROUP_CONCAT(po_item_id, item_id, ordered_qty ORDER BY po_item_id), '-') FROM purchase_order_items WHERE tenant_id = @T),
                (SELECT COALESCE(GROUP_CONCAT(receipt_id, partner_id, status, total_amount ORDER BY receipt_id), '-') FROM purchase_receipts WHERE tenant_id = @T),
                (SELECT COALESCE(GROUP_CONCAT(receipt_item_id, item_id, qty ORDER BY receipt_item_id), '-') FROM purchase_receipt_items WHERE tenant_id = @T))
            """, new { T });

        /// <summary>「자동 매입확정」을 켠 자재가 5개 모자람. 단가 2,000원이라 사면 세금까지 11,000원이다.</summary>
        public async Task<(string Item, string Alert, string Supplier)> ShortFromAsync(string supplierName)
        {
            var (supplier, item, alert) = (await NamedPartnerAsync(supplierName), await CommonJournalGateTests.InsertItemAsync(Db, T, "material"), Guid.NewGuid().ToString());
            await Db.ExecuteAsync("""
                UPDATE items SET auto_order_enabled = 1, auto_order_partner_id = @Supplier, auto_order_qty = 5, auto_receive_on_order = 1, purchase_price = 2000, safety_stock = 5 WHERE item_id = @Item;
                INSERT INTO stock_alerts (alert_id, tenant_id, item_id, alert_type, shortage_qty, status) VALUES (@Alert, @T, @Item, 'safety_stock', 5, 'pending');
                """, new { Supplier = supplier, Item = item, Alert = alert, T });
            return (item, alert, supplier);
        }

        private IServiceProvider WithPurchase()
        {
            var services = new Mock<IServiceProvider>();
            services.Setup(x => x.GetService(typeof(IPurchaseService))).Returns(() => Purchase);
            return services.Object;
        }

        public BomService Bom => new(Db, Mock.Of<IEventPublisher>(), Mock.Of<IAuditService>(), WithPurchase());

        /// <summary>매입까지 자동으로 — 판매 확정 뒤 묻는 창과 부족 알림의 단추. 판매 쪽은 공급처를 지우기 전에 받아 둔 후보를 보낸다.</summary>
        public Func<Task> AutoOrder(bool fromSale, string item, string alert, string supplier) => fromSale
            ? () => new SalesService(NewUnitOfWork(), Tenant(), Db, null!, Audit.Object, WithPurchase()).CreateAutoOrdersAsync(
                new[] { new AutoOrderCandidateDto { ItemId = item, PartnerId = supplier, SuggestedOrderQty = 5m, UnitPrice = 2_000m, ItemType = "material" } }, T, autoReceive: true)
            : () => Bom.OrderAlertAsync(alert, T, autoReceive: true);

        /// <summary>그 상품이 후보로 뜨는 자리 — 거래명세서의 줄 또는 BOM 의 자재.</summary>
        public async Task<Func<Task<List<AutoOrderCandidateDto>>>> CandidatesOfAsync(bool fromSale, string item)
        {
            if (fromSale)
            {
                var (delivery, _) = await DeliveryAsync(null, null, item, 1m, Main);
                return () => Sales.GetAutoOrderCandidatesAsync(delivery, T);
            }
            var bom = Guid.NewGuid().ToString();
            await Db.ExecuteAsync("""
                INSERT INTO bom_headers (bom_id, tenant_id, product_item_id, bom_name) VALUES (@bom, @T, @product, '시험 BOM');
                INSERT INTO bom_items (bom_item_id, bom_id, tenant_id, seq_no, material_item_id, qty) VALUES (UUID(), @bom, @T, 1, @item, 1);
                """, new { bom, T, product = await ItemAsync(), item });
            return () => Bom.GetAssembleAutoOrderCandidatesAsync(bom, T);
        }

        /// <summary>그 업체로 난 발주서 수 · 매입 수 · 줄 돈.</summary>
        public async Task<(int Orders, int Receipts, decimal Payable)> OrderedAsync(string supplier)
        {
            var (orders, receipts) = await Db.QuerySingleAsync<(int, int)>("""
                SELECT (SELECT COUNT(*) FROM purchase_orders WHERE tenant_id = @T AND partner_id = @supplier),
                       (SELECT COUNT(*) FROM purchase_receipts WHERE tenant_id = @T AND partner_id = @supplier)
                """, new { T, supplier });
            return (orders, receipts, (await PartnerOutstanding.GetAsync(Db, null, T, supplier)).Payable);
        }
    }
}
