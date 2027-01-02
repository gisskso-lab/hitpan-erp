using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>DC-786 — 앞 전표에서 넘어온 전표는 업체를 못 바꾼다. 앞 전표와 전표가 서로 다른 업체에 적히지 않게 한다. 다른 업체로 내는 길은 복사다.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    private static string Moved(bool purchase, string no) => purchase
        ? $"이 전표는 발주서({no})에서 넘어와 공급처를 바꿀 수 없습니다. 다른 공급처로 받으려면 [복사]한 뒤 공급처를 바꿔 저장해 주세요."
        : $"이 전표는 수주서({no})에서 넘어와 업체를 바꿀 수 없습니다. 다른 업체로 내려면 [복사]한 뒤 업체를 바꿔 저장해 주세요.";

    [Theory(DisplayName = "DC-786 앞 전표 번호를 달고 다른 업체로 새로 저장 — 거절하고 전표 0")]
    [InlineData("명세서")]
    [InlineData("묶음")]
    [InlineData("매입")]
    public async Task Save_LinkedToOther_Refused(string door)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Save_LinkedToOther_Refused));
        if (w is null) return;
        var (purchase, item, b) = (door == "매입", await w.ItemAsync(), await w.NamedPartnerAsync("나업체"));
        var (order, line) = await w.SourceAsync(purchase, item, 10m);
        var before = await w.PapersAsync();

        var error = await Rejects(() => w.SaveForAsync(door, b, order, (item, 5m, line)));

        Assert.Equal(Moved(purchase, (await w.SourceNoAsync(purchase, order))!), error.Message);
        Assert.Equal(before, await w.PapersAsync());
        await w.SaveForAsync(door, w.Partner, order, (item, 5m, line));   // 제 업체면 전과 같다
    }

    [Theory(DisplayName = "DC-786 넘어온 초안의 업체를 바꿔 저장 — 거절하고 전표 · 줄 · 앞 전표 그대로. 수량 · 날짜 · 메모만 고치면 됨")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Resave_LinkedDraft_PartnerLocked(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Resave_LinkedDraft_PartnerLocked));
        if (w is null) return;
        var (item, b) = (await w.ItemAsync(stock: 100m), await w.NamedPartnerAsync("나업체"));
        var (order, line) = await w.SourceAsync(purchase, item, 10m);
        var doc = await w.ConvertAsync(purchase, order);
        var docLine = await w.LineOfAsync(purchase, doc);
        var before = await w.PapersAsync();

        var error = await Rejects(() => w.ResaveForAsync(purchase, doc, b, null, (docLine, item, 4m, w.Main)));

        Assert.Equal(Moved(purchase, (await w.SourceNoAsync(purchase, order))!), error.Message);
        Assert.Equal(before, await w.PapersAsync());

        await w.ResaveForAsync(purchase, doc, w.Partner, "급함", (docLine, item, 4m, w.Main));
        await (await w.ConfirmLaterAsync(purchase, doc))();
        Assert.Equal((4m, "partial"), await w.SourceQtyAsync(purchase, line));
    }

    [Theory(DisplayName = "DC-786 앞 전표와 업체가 다른 채 저장돼 있던 초안 — 확정을 거절하고 장부 그대로. 앞 전표의 업체로 저장하면 풀려 확정됨")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Confirm_OtherPartnerThanSource_Refused(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Confirm_OtherPartnerThanSource_Refused));
        if (w is null) return;
        var (item, b) = (await w.ItemAsync(stock: 100m), await w.NamedPartnerAsync("나업체"));
        var (order, orderLine) = await w.SourceAsync(purchase, item, 10m);
        var (doc, line) = await w.DraftAsync(purchase, item, 5m, order, orderLine);
        await w.SetPartnerAsync(purchase, doc, b);
        var before = await w.FootprintAsync();

        var error = await Record.ExceptionAsync(await w.ConfirmLaterAsync(purchase, doc));

        Assert.Equal(before, await w.FootprintAsync());
        var name = purchase ? "발주서" : "수주서";
        Assert.Equal($"이 전표의 업체가 {name}({await w.SourceNoAsync(purchase, order)})의 업체와 다릅니다. 전표를 다시 열어 저장한 뒤 확정해 주세요. 다른 업체로 내려면 [복사]해 주세요.",
            Assert.IsType<InvalidOperationException>(error).Message);
        Assert.Equal((0m, "pending"), await w.SourceQtyAsync(purchase, orderLine));

        await w.ResaveForAsync(purchase, doc, w.Partner, null, (line, item, 5m, w.Main));
        await (await w.ConfirmLaterAsync(purchase, doc))();
        await w.AssertBooksAsync(purchase, doc, item, qty: 5m, stockBefore: 100m);
    }

    [Fact(DisplayName = "DC-786 견적에서 온 수주 — 다른 업체로 고치면 거절하고 그대로. 업체가 어긋난 옛 수주도 업체를 그대로 두거나 견적의 업체로 되돌리면 저장됨")]
    public async Task UpdateOrder_FromQuote_PartnerLocked()
    {
        await using var w = await World.OpenAsync(_fx, nameof(UpdateOrder_FromQuote_PartnerLocked));
        if (w is null) return;
        var (item, b, c) = (await w.ItemAsync(), await w.NamedPartnerAsync("나업체"), await w.NamedPartnerAsync("다업체"));
        var (order, quoteNo) = await w.QuotedOrderAsync(item, 5m);
        var before = await w.PapersAsync();

        async Task RefusedAsync(string partner)
            => Assert.Equal($"이 수주서는 견적서({quoteNo})에서 넘어와 업체를 바꿀 수 없습니다. 다른 업체에 주려면 견적서를 [복사]한 뒤 업체를 바꿔 저장해 주세요.",
                (await Rejects(() => w.UpdateOrderForAsync(order, partner, item, 7m))).Message);
        await RefusedAsync(b);
        Assert.Equal(before, await w.PapersAsync());
        await w.UpdateOrderForAsync(order, w.Partner, item, 7m);

        await w.Db.ExecuteAsync("UPDATE sales_orders SET partner_id = @b WHERE order_id = @order", new { b, order });
        await RefusedAsync(c);
        await w.UpdateOrderForAsync(order, b, item, 8m);
        await w.UpdateOrderForAsync(order, w.Partner, item, 9m);
        Assert.Equal((w.Partner, 900m), await w.Db.QuerySingleAsync<(string, decimal)>("SELECT partner_id, total_amount FROM sales_orders WHERE order_id = @order", new { order }));
    }

    [Fact(DisplayName = "DC-786 초안 명세서가 붙은 수주 — 업체를 바꾸면 명세서 번호를 대며 거절. 수량만 고치거나 명세서를 지운 뒤에는 됨. 이미 어긋난 것도 수량은 고칠 수 있음")]
    public async Task UpdateOrder_WithDelivery_PartnerLocked()
    {
        await using var w = await World.OpenAsync(_fx, nameof(UpdateOrder_WithDelivery_PartnerLocked));
        if (w is null) return;
        var (item, b) = (await w.ItemAsync(), await w.NamedPartnerAsync("나업체"));
        var (order, line) = await w.DraftOrderAsync(item, 10m);
        var (delivery, _) = await w.DeliveryAsync(order, line, item, 5m, w.Main);
        var no = await w.Db.ExecuteScalarAsync<string>("SELECT delivery_no FROM sales_deliveries WHERE delivery_id = @delivery", new { delivery });
        var before = await w.PapersAsync();

        var error = await Rejects(() => w.UpdateOrderForAsync(order, b, item, 10m));

        Assert.Equal($"거래명세서({no})로 이어진 수주서라 업체를 바꿀 수 없습니다. 다른 업체로 내려면 그 거래명세서를 [복사]해 주세요.", error.Message);
        Assert.Equal(before, await w.PapersAsync());
        await w.UpdateOrderForAsync(order, w.Partner, item, 12m);

        await w.SetPartnerAsync(purchase: false, delivery, b);
        await w.UpdateOrderForAsync(order, w.Partner, item, 13m);   // 이미 어긋나 있어도 업체를 안 바꾸면 막지 않는다
        await w.UpdateOrderForAsync(order, b, item, 13m);           // 명세서와 같은 업체로 맞추는 것도 막지 않는다

        await w.Sales.DeleteDeliveryAsync(delivery, w.T);
        await w.UpdateOrderForAsync(order, w.Partner, item, 14m);
    }

    [Theory(DisplayName = "DC-786 확정된 뒤에 보니 앞 전표와 업체가 다른 전표 — 되돌리는 문(매출취소 · 판매반품 · 매입반품)은 막지 않음")]
    [InlineData("매출취소")]
    [InlineData("판매반품")]
    [InlineData("매입반품")]
    public async Task ConfirmedMismatch_StillReversible(string door)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConfirmedMismatch_StillReversible));
        if (w is null) return;
        var (purchase, item) = (door == "매입반품", await w.ItemAsync(stock: 100m));
        var (order, orderLine) = await w.SourceAsync(purchase, item, 10m);
        var (doc, line) = await w.DraftAsync(purchase, item, 5m, order, orderLine);
        await (await w.ConfirmLaterAsync(purchase, doc))();
        await w.Db.ExecuteAsync($"UPDATE {(purchase ? "purchase_orders SET partner_id = @b WHERE po_id" : "sales_orders SET partner_id = @b WHERE order_id")} = @order", new { b = await w.NamedPartnerAsync("나업체"), order });

        if (door == "매출취소") await w.Sales.CancelConfirmedDeliveryAsync(doc, w.T, "u");
        else if (purchase) await w.Purchase.ConfirmPurchaseReturnAsync((await w.Purchase.ConvertReceiptToReturnAsync(doc, w.T)).ReturnId, w.T, "u");
        else await w.Sales.ConfirmSalesReturnAsync(await w.CreateSalesReturnAsync(doc, (item, line, 5m, false)), w.T, "u");

        Assert.Equal(100m, await w.StockOfAsync(item, w.Main));
        var left = await PartnerOutstanding.GetAsync(w.Db, null, w.T, w.Partner);
        Assert.Equal((0m, 0m), (left.Receivable, left.Payable));
    }

    [Fact(DisplayName = "DC-786 상세 답 — 넘어온 것은 잠그고 앞 전표의 번호 · 업체를 줌. 직접 낸 명세서 · 바로 매입 · 새 수주는 안 잠금")]
    public async Task Detail_TellsPartnerLocked()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Detail_TellsPartnerLocked));
        if (w is null) return;
        var (item, b) = (await w.ItemAsync(), await w.NamedPartnerAsync("나업체"));

        var (quoted, quoteNo) = await w.QuotedOrderAsync(item, 5m);
        var order = (await w.Sales.GetOrderDetailAsync(quoted, w.T))!;
        Assert.Equal((true, quoteNo, w.Partner, "시험 거래처"), (order.PartnerLocked, order.SourceDocNo, order.SourcePartnerId, order.SourcePartnerName));
        var (plain, plainLine) = await w.OrderAsync(item, 5m);
        Assert.False((await w.Sales.GetOrderDetailAsync(plain, w.T))!.PartnerLocked);

        // 업체가 어긋난 초안 — 화면이 앞 전표의 업체로 채울 수 있어야 한다.
        var (linked, _) = await w.DeliveryAsync(plain, plainLine, item, 1m, w.Main);
        await w.SetPartnerAsync(purchase: false, linked, b);
        var delivery = (await w.Sales.GetDeliveryAsync(linked, w.T, canSeeReceivable: false))!;
        Assert.Equal((true, await w.SourceNoAsync(false, plain), w.Partner, "시험 거래처", b), (delivery.PartnerLocked, delivery.SourceDocNo, delivery.SourcePartnerId, delivery.SourcePartnerName, delivery.PartnerId));
        var (own, _, _) = await w.Sales.CreateDeliveryAsync(w.BatchBody(Day, item));
        Assert.False((await w.Sales.GetDeliveryAsync(own, w.T, canSeeReceivable: false))!.PartnerLocked);
        var (bare, _) = await w.DeliveryAsync(null, null, item, 1m, w.Main);
        Assert.Equal((false, null), ((await w.Sales.GetDeliveryAsync(bare, w.T, canSeeReceivable: false))!.PartnerLocked, (await w.Sales.GetDeliveryAsync(bare, w.T, canSeeReceivable: false))!.SourceDocNo));

        var (po, poLine) = await w.PurchaseOrderAsync(item, 5m);
        var (received, _) = await w.ReceiptAsync(item, 1m, w.Main, po, poLine);
        await w.SetPartnerAsync(purchase: true, received, b);
        var receipt = (await w.Purchase.GetReceiptDetailAsync(received, w.T))!;
        Assert.Equal((true, await w.SourceNoAsync(true, po), w.Partner, "시험 거래처", b), (receipt.PartnerLocked, receipt.SourceDocNo, receipt.SourcePartnerId, receipt.SourcePartnerName, receipt.PartnerId));
        Assert.False((await w.Purchase.GetReceiptDetailAsync(await w.BuyAsync(w.Partner, null, (item, 1m)), w.T))!.PartnerLocked);
    }

    private sealed partial class World
    {
        public Task<string?> SourceNoAsync(bool purchase, string order) => Db.ExecuteScalarAsync<string?>(purchase
            ? "SELECT po_no FROM purchase_orders WHERE po_id = @order" : "SELECT order_no FROM sales_orders WHERE order_id = @order", new { order });

        public Task SetPartnerAsync(bool purchase, string doc, string partner) => Db.ExecuteAsync(purchase
            ? "UPDATE purchase_receipts SET partner_id = @partner WHERE receipt_id = @doc" : "UPDATE sales_deliveries SET partner_id = @partner WHERE delivery_id = @doc", new { doc, partner });

        /// <summary>견적에서 넘어온 수주 — 견적 머리만 있으면 된다.</summary>
        public async Task<(string Order, string QuoteNo)> QuotedOrderAsync(string item, decimal qty)
        {
            var ((order, _), quote, no) = (await DraftOrderAsync(item, qty), Guid.NewGuid().ToString(), $"견-{++_no}");
            await Db.ExecuteAsync("""
                INSERT INTO quotations (quote_id, tenant_id, quote_no, partner_id, quote_date, status, created_at, updated_at) VALUES (@quote, @T, @no, @Partner, @Day, 'converted', NOW(6), NOW(6));
                UPDATE sales_orders SET quotation_id = @quote WHERE order_id = @order;
                """, new { quote, T, no, Partner, Day, order });
            return (order, no);
        }

        public Task UpdateOrderForAsync(string order, string partner, string item, decimal qty)
        {
            var body = OrderBody(item, qty);
            body.PartnerId = partner;
            return Sales.UpdateOrderAsync(order, body, T);
        }

        public Task ResaveForAsync(bool purchase, string doc, string partner, string? memo, params (string? LineId, string Item, decimal Qty, string Wh)[] lines)
        {
            if (purchase)
            {
                var receipt = ReceiptBody(lines);
                (receipt.PartnerId, receipt.Memo) = (partner, memo);
                return Purchase.UpdatePurchaseReceiptAsync(doc, receipt, T);
            }
            var delivery = UpdateBody(lines.Select(l => (l.LineId, l.Item, l.Qty, (string?)l.Wh)).ToArray());
            (delivery.PartnerId, delivery.Memo) = (partner, memo);
            return Sales.UpdateDeliveryAsync(doc, delivery, T, "u");
        }

        /// <summary>그 업체로 새 전표를 저장한다. <see cref="SaveLinkedAsync"/> 와 같고 업체만 고른다.</summary>
        public async Task SaveForAsync(string door, string partner, string? order, params (string Item, decimal Qty, string? Link)[] lines)
        {
            if (door == "매입")
            {
                await Purchase.CreateReceiptAsync(new CreateReceiptRequest { PoId = order, PartnerId = partner, ReceiptDate = Day, Items = BuyLines(lines) });
                return;
            }
            var body = new CreateDeliveryRequest
            {
                OrderId = order, PartnerId = partner, DeliveryDate = Day,
                Items = lines.Select(l => new CreateDeliveryItemRequest
                {
                    OrderItemId = l.Link, ItemId = l.Item, WarehouseId = Main, Qty = l.Qty, UnitPrice = 100m, SupplyAmount = l.Qty * 100m, VatAmount = l.Qty * 10m,
                }).ToList(),
            };
            if (door == "명세서") await Sales.CreateDeliveryAsync(body);
            else if ((await Batch.SaveBatchAsync(new() { body })).FirstOrDefault(r => !r.Success) is { } failed) throw new InvalidOperationException(failed.ErrorMessage);
        }

        private List<CreateReceiptItemRequest> BuyLines(IEnumerable<(string Item, decimal Qty, string? Link)> lines) => lines.Select(l => new CreateReceiptItemRequest
        {
            PoItemId = l.Link, ItemId = l.Item, WarehouseId = Main, Qty = l.Qty, UnitPrice = 100m, SupplyAmount = l.Qty * 100m, VatAmount = l.Qty * 10m,
        }).ToList();

        /// <summary>바로 매입 — 발주 번호 없이 새로 저장한다.</summary>
        public Task<string> BuyAsync(string partner, string? memo, params (string Item, decimal Qty)[] lines) => Purchase.CreateReceiptAsync(new CreateReceiptRequest
        {
            PartnerId = partner, ReceiptDate = Day, Memo = memo, Items = BuyLines(lines.Select(l => (l.Item, l.Qty, (string?)null))),
        });
    }
}
