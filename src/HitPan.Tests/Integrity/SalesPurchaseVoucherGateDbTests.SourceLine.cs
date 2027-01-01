using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.DTOs.Sales;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20270101 — 명세서 · 매입 줄에 적힌 수주 · 발주 줄 번호는 그 전표의 수주 · 발주 것이고 상품이 같아야 한다.
/// 어긋나면 엉뚱한 수주의 나간 수량(발주의 받은 수량)이 바뀌어 다음 출고 · 입고가 틀린다. 화면은 이 번호를 보내지 않는다.
/// </summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    private static readonly string[] BadLinks = { "다른 주문의 줄", "같은 주문의 다른 상품 줄", "주문 번호 없이 줄만" };

    public static IEnumerable<object[]> BadLinkSaves() => new[] { "명세서", "묶음", "매입" }
        .SelectMany(d => BadLinks.Concat(new[] { "없는 줄", "지운 주문", "다른 회사 주문", "없는 주문" }).Select(b => new object[] { d, b }));

    public static IEnumerable<object[]> BadLinkDrafts() => new[] { true, false }.SelectMany(p => BadLinks.Select(b => new object[] { p, b }));

    [Theory(DisplayName = "20270101 줄 이음이 안 맞는 새 전표 — 저장을 거절하고 전표 · 자동 수주 0")]
    [MemberData(nameof(BadLinkSaves))]
    public async Task Save_BadSourceLine_Refused(string door, string bad)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Save_BadSourceLine_Refused));
        if (w is null) return;
        var purchase = door == "매입";
        var (order, link, item, _) = await w.BadLinkAsync(purchase, bad);
        var (head, key) = purchase ? ("purchase_orders", "po_id") : ("sales_orders", "order_id");
        if (bad == "지운 주문") await w.Db.ExecuteAsync($"UPDATE {head} SET is_deleted = 1 WHERE {key} = @order", new { order });
        if (bad == "다른 회사 주문")
            await w.Db.ExecuteAsync($"UPDATE {head} SET tenant_id = @other WHERE {key} = @order; UPDATE {(purchase ? "purchase_order_items" : "sales_order_items")} SET tenant_id = @other WHERE {key} = @order", new { order, other = Guid.NewGuid().ToString() });
        var before = await w.PapersAsync();

        var error = await Rejects(() => w.SaveLinkedAsync(door, order, (item, 5m, link)));

        var name = purchase ? "발주서" : "수주서";
        Assert.Equal(bad is "지운 주문" or "다른 회사 주문" or "없는 주문"
            ? $"이어진 {name}를 찾을 수 없어 저장할 수 없습니다. {name}를 확인해 주세요."
            : $"품목 줄이 {name}와 맞지 않아 저장할 수 없습니다. {name}를 열어 [{(purchase ? "매입전환" : "판매전환")}]을 다시 눌러 주세요.", error.Message);
        Assert.Equal(before, await w.PapersAsync());
    }

    [Theory(DisplayName = "20270101 줄 이음이 안 맞는 채 저장돼 있던 초안 — 확정을 거절하고 장부와 두 주문의 수량 그대로. 열어서 저장하면 풀려 확정됨")]
    [MemberData(nameof(BadLinkDrafts))]
    public async Task Confirm_BadSourceLine_RefusedThenResaved(bool purchase, string bad)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Confirm_BadSourceLine_RefusedThenResaved));
        if (w is null) return;
        var (order, link, item, lines) = await w.BadLinkAsync(purchase, bad);
        await w.StockAsync(item, w.Main, 100m);
        var (doc, line) = await w.DraftAsync(purchase, item, 5m, order, link);
        var before = await w.FootprintAsync();

        // 거절되지 않으면 무엇이 바뀌었는지 먼저 보이게 셈부터 견준다.
        var error = await Record.ExceptionAsync(await w.ConfirmLaterAsync(purchase, doc));

        foreach (var x in lines) Assert.Equal((0m, "pending"), await w.SourceQtyAsync(purchase, x));
        Assert.Equal(before, await w.FootprintAsync());
        Assert.Equal($"이 전표의 품목 줄이 {(purchase ? "발주서" : "수주서")}와 맞지 않습니다. 전표를 열어 [저장]한 뒤 다시 확정해 주세요.",
            Assert.IsType<InvalidOperationException>(error).Message);
        Assert.Equal("draft", await w.DocStatusAsync(purchase, doc));

        await w.ResaveAsync(purchase, doc, (line, item, 5m, w.Main));
        Assert.Null(await w.LinkOfAsync(purchase, doc, item));
        await (await w.ConfirmLaterAsync(purchase, doc))();

        foreach (var x in lines) Assert.Equal((0m, "pending"), await w.SourceQtyAsync(purchase, x));
        await w.AssertBooksAsync(purchase, doc, item, qty: 5m, stockBefore: 100m);
    }

    [Theory(DisplayName = "20270101 바른 이음은 막지 않음 — 일부만 넘기기 · 같은 품목 줄 더하기 · 창고 바꾸기 · 대체 품목 · 대소문자와 끝 빈칸이 다른 번호 · 직접 낸 전표 · 매출취소")]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task GoodSourceLine_Works(bool purchase, bool allowOver)
    {
        await using var w = await World.OpenAsync(_fx, nameof(GoodSourceLine_Works));
        if (w is null) return;
        if (allowOver) await (purchase ? w.AllowOverReceiptAsync() : w.AllowOverDeliveryAsync());
        var (item, swapped, other) = (await w.ItemAsync(stock: 100m), await w.ItemAsync(stock: 100m), await w.ItemAsync(stock: 100m));
        var (order, orderLine) = await w.SourceAsync(purchase, item, 10m);

        // 넘긴 뒤 4개로 줄이며 창고를 바꾸고, 같은 품목 줄과 다른 품목 줄을 더한다. 이음은 처음 줄에만 남는다.
        var first = await w.ConvertAsync(purchase, order);
        await w.ResaveAsync(purchase, first, (await w.LineOfAsync(purchase, first), item, 4m, w.Second), (null, item, 1m, w.Main), (null, other, 1m, w.Main));
        await (await w.ConfirmLaterAsync(purchase, first))();
        Assert.Equal((4m, "partial"), await w.SourceQtyAsync(purchase, orderLine));

        // 남은 5개를 대체 품목으로 — 이음이 떨어지고 주문 줄은 그대로다.
        var second = await w.ConvertAsync(purchase, order);
        await w.ResaveAsync(purchase, second, (await w.LineOfAsync(purchase, second), swapped, 5m, w.Main));
        Assert.Null(await w.LinkOfAsync(purchase, second, swapped));
        await (await w.ConfirmLaterAsync(purchase, second))();
        Assert.Equal((4m, "partial"), await w.SourceQtyAsync(purchase, orderLine));

        // DB 는 대소문자와 끝 빈칸을 같게 본다 — 그렇게 적힌 옛 초안도 바른 이음이다.
        var (cased, _) = await w.DraftAsync(purchase, item, 1m, order.ToUpperInvariant(), orderLine.ToUpperInvariant());
        await (await w.ConfirmLaterAsync(purchase, cased))();
        Assert.Equal((5m, "partial"), await w.SourceQtyAsync(purchase, orderLine));

        // 새로 저장 — 바른 줄 번호로, 그리고 주문 없이 직접.
        foreach (var door in purchase ? new[] { "매입" } : new[] { "명세서", "묶음" })
        {
            await w.SaveLinkedAsync(door, order, (item, 1m, orderLine + " "), (other, 1m, null));
            await w.SaveLinkedAsync(door, null, (item, 1m, null));
        }

        if (purchase) return;
        await w.Sales.CancelConfirmedDeliveryAsync(first, w.T, "u");
        Assert.Equal((1m, "partial"), await w.OrderLineAsync(orderLine));
    }

    [Theory(DisplayName = "20270101 이어진 줄이 아예 없는 초안 — 전과 같음: 넘게 처리를 켰으면 확정되고 껐으면 전과 같은 글로 멈춤")]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Confirm_SourceLineGone_AsBefore(bool purchase, bool allowOver)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Confirm_SourceLineGone_AsBefore));
        if (w is null) return;
        if (allowOver) await (purchase ? w.AllowOverReceiptAsync() : w.AllowOverDeliveryAsync());
        var item = await w.ItemAsync(stock: 100m);
        var (order, _) = await w.SourceAsync(purchase, item, 10m);
        var (doc, _) = await w.DraftAsync(purchase, item, 5m, order, Guid.NewGuid().ToString());
        var error = await Record.ExceptionAsync(await w.ConfirmLaterAsync(purchase, doc));
        if (allowOver) Assert.Null(error);
        else Assert.Equal(purchase ? "매칭된 발주 라인을 찾을 수 없습니다." : "매칭된 수주 라인을 찾을 수 없습니다.", error?.Message);
    }

    private sealed partial class World
    {
        public Task<(string Id, string LineId)> SourceAsync(bool purchase, string item, decimal qty)
            => purchase ? PurchaseOrderAsync(item, qty) : OrderAsync(item, qty);

        public Task<(decimal Done, string Status)> SourceQtyAsync(bool purchase, string line)
            => purchase ? PurchaseOrderLineAsync(line) : OrderLineAsync(line);

        /// <summary>안 맞는 이음 하나 — 전표에 적을 주문 번호와 줄 번호 · 상품, 그리고 수량이 그대로여야 할 주문 줄들.</summary>
        public async Task<(string? Order, string Link, string Item, string[] Lines)> BadLinkAsync(bool purchase, string bad)
        {
            var (item, other) = (await ItemAsync(), await ItemAsync());
            var (order, line) = await SourceAsync(purchase, item, 10m);
            var (_, strange) = await SourceAsync(purchase, item, 10m);
            var lines = new[] { line, strange };
            return bad switch
            {
                "다른 주문의 줄" => (order, strange, item, lines),
                "같은 주문의 다른 상품 줄" => (order, line, other, lines),
                "주문 번호 없이 줄만" => (null, line, item, lines),
                "없는 줄" => (order, Guid.NewGuid().ToString(), item, lines),
                "없는 주문" => (Guid.NewGuid().ToString(), line, item, lines),
                _ => (order, line, item, lines),
            };
        }

        /// <summary>그 문으로 새 전표를 저장한다. 묶음은 거절을 던지지 않으므로 여기서 던진다.</summary>
        public async Task SaveLinkedAsync(string door, string? order, params (string Item, decimal Qty, string? Link)[] lines)
        {
            if (door == "매입")
            {
                await Purchase.CreateReceiptAsync(new CreateReceiptRequest
                {
                    PoId = order, PartnerId = Partner, ReceiptDate = Day,
                    Items = lines.Select(l => new CreateReceiptItemRequest
                    {
                        PoItemId = l.Link, ItemId = l.Item, WarehouseId = Main, Qty = l.Qty, UnitPrice = 100m, SupplyAmount = l.Qty * 100m, VatAmount = l.Qty * 10m,
                    }).ToList(),
                });
                return;
            }

            var body = new CreateDeliveryRequest
            {
                OrderId = order, PartnerId = Partner, DeliveryDate = Day,
                Items = lines.Select(l => new CreateDeliveryItemRequest
                {
                    OrderItemId = l.Link, ItemId = l.Item, WarehouseId = Main, Qty = l.Qty, UnitPrice = 100m, SupplyAmount = l.Qty * 100m, VatAmount = l.Qty * 10m,
                }).ToList(),
            };
            if (door == "명세서") await Sales.CreateDeliveryAsync(body);
            else if ((await Batch.SaveBatchAsync(new() { body })).FirstOrDefault(r => !r.Success) is { } failed) throw new InvalidOperationException(failed.ErrorMessage);
        }

        public Task ResaveAsync(bool purchase, string doc, params (string? LineId, string Item, decimal Qty, string Wh)[] lines) => purchase
            ? Purchase.UpdatePurchaseReceiptAsync(doc, ReceiptBody(lines), T)
            : Sales.UpdateDeliveryAsync(doc, UpdateBody(lines.Select(l => (l.LineId, l.Item, l.Qty, (string?)l.Wh)).ToArray()), T, "u");

        public async Task<string> ConvertAsync(bool purchase, string order) => purchase
            ? (await Purchase.ConvertOrderToReceiptAsync(order, T)).ReceiptId
            : (await Sales.ConvertOrderToDeliveryAsync(order, T)).DeliveryId;

        public Task<string?> LineOfAsync(bool purchase, string doc) => Db.QuerySingleAsync<string?>(purchase
            ? "SELECT receipt_item_id FROM purchase_receipt_items WHERE receipt_id = @doc"
            : "SELECT delivery_item_id FROM sales_delivery_items WHERE delivery_id = @doc", new { doc });

        public Task<string?> LinkOfAsync(bool purchase, string doc, string item) => Db.QuerySingleAsync<string?>(purchase
            ? "SELECT po_item_id FROM purchase_receipt_items WHERE receipt_id = @doc AND item_id = @item"
            : "SELECT order_item_id FROM sales_delivery_items WHERE delivery_id = @doc AND item_id = @item", new { doc, item });
    }
}
