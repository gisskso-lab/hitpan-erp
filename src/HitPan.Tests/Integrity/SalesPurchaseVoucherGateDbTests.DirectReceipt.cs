using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Bom;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>DC-786 — 발주 없이 저장한 매입에는 발주서가, 수주 없이 저장한 명세서에는 수주서가 저절로 한 장 생기고, 초안을 고치면 따라간다. 사슬마다 발주 한 장 · 매입 한 장 · 재고 한 번이다.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    private const string AutoBuy = "자동발주서 — 바로 매입";

    // ── 매입 사슬 3 · 4 ─────────────────────────────────────────────

    [Fact(DisplayName = "DC-786 사슬 3 — 발주를 직접 쓰고 매입전환해 확정: 발주 한 장 입고완료 · 매입 한 장 · 원장 한 줄")]
    public async Task ChainFromOrder_ReachesStock()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ChainFromOrder_ReachesStock));
        if (w is null) return;
        var item = await w.ItemAsync();
        var po = await w.OrderFromAsync(w.Partner, "직접 씀", item, 5m);

        var (receipt, _) = await w.Purchase.ConvertOrderToReceiptAsync(po, w.T);
        await w.Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());

        Assert.Equal((1, 1, 550m), await w.OrderedAsync(w.Partner));
        await w.AssertBoughtAsync(w.Partner, item, 5m);
        Assert.Equal("직접 씀", await w.Db.ExecuteScalarAsync<string>("SELECT memo FROM purchase_orders WHERE po_id = @po", new { po }));   // 사람이 쓴 발주는 매입을 따라가지 않는다
        await w.AssertBooksAsync(purchase: true, receipt, item, qty: 5m, stockBefore: 0m);
    }

    [Theory(DisplayName = "DC-786 바로 매입 — 저장하면 발주서가 한 장만 「발주완료」로 생기고 업체 · 날짜 · 줄 · 합계가 매입과 같음. 확정하면 「입고완료」, 재고와 줄 돈은 한 번만")]
    [InlineData(null)]
    [InlineData("급함")]
    public async Task DirectReceipt_MakesOrder(string? memo)
    {
        await using var w = await World.OpenAsync(_fx, nameof(DirectReceipt_MakesOrder));
        if (w is null) return;
        var item = await w.ItemAsync();

        var receipt = await w.BuyAsync(w.Partner, memo, (item, 5m));

        Assert.Equal((1, 1, 0m), await w.OrderedAsync(w.Partner));
        var po = await w.AssertOrderFollowsAsync(receipt, confirmed: false);
        Assert.Equal(memo is null ? AutoBuy : $"{AutoBuy} · {memo}", await w.Db.ExecuteScalarAsync<string>("SELECT memo FROM purchase_orders WHERE po_id = @po", new { po }));
        Assert.Equal(5m, (await w.Report.GetPurchaseOrderReportAsync("backorder", w.T, Nov1, Nov30)).Sum(r => r.Qty));
        Assert.Contains("저장만 한 매입", (await Rejects(() => w.Purchase.ConvertOrderToReceiptAsync(po, w.T))).Message);
        var detail = (await w.Purchase.GetReceiptDetailAsync(receipt, w.T))!;
        Assert.Equal((false, await w.SourceNoAsync(true, po)), (detail.PartnerLocked, detail.SourceDocNo));

        await w.Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());

        Assert.Equal((1, 1, 550m), await w.OrderedAsync(w.Partner));
        await w.AssertOrderFollowsAsync(receipt, confirmed: true);
        await w.AssertBoughtAsync(w.Partner, item, 5m);
        await w.AssertBooksAsync(purchase: true, receipt, item, qty: 5m, stockBefore: 0m);
        Assert.Equal("direct_purchase", await w.Db.ExecuteScalarAsync<string>("SELECT source_type FROM stock_ledger WHERE source_id = @receipt", new { receipt }));
        Assert.Empty(await w.Report.GetPurchaseOrderReportAsync("backorder", w.T, Nov1, Nov30));
        await w.ReceiveRestAsync(po, 0m);
        Assert.Equal("OK", Assert.Single((await new FinanceService(w.Db, Mock.Of<IAuditService>(), Mock.Of<INotificationService>()).CheckIntegrityAsync(w.T)).Items, x => x.CheckName == "매입↔발주 사슬").Status);
    }

    [Fact(DisplayName = "DC-786 사슬 4 — A의 자동발주서를 복사해 B로 저장 → 매입전환 → 확정: B에 한 장씩, 메모에 A의 표식 없음. A의 것은 그대로")]
    public async Task ChainFromCopiedOrder_GoesToNewPartner()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ChainFromCopiedOrder_GoesToNewPartner));
        if (w is null) return;
        var (item, b) = (await w.ItemAsync(), await w.NamedPartnerAsync("나업체"));
        var mine = Assert.Single(await w.Sales.CreateAutoOrdersAsync(new[] { Want(item, w.Partner) }, w.T));
        var (first, _) = await w.Purchase.ConvertOrderToReceiptAsync(mine.PoId!, w.T);
        await w.Purchase.ConfirmReceiptAsync(first, new ConfirmReceiptRequest());
        var before = (await w.OrderedAsync(w.Partner), await w.PurchasePapersOfAsync(w.Partner));

        var source = (await w.Purchase.GetOrderDetailAsync(mine.PoId!, w.T))!;
        var copy = await w.OrderFromAsync(b, World.CopiedMemoOf(source.Memo), item, 5m);
        var (receipt, _) = await w.Purchase.ConvertOrderToReceiptAsync(copy, w.T);
        await w.Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());

        Assert.Equal((1, 1, 550m), await w.OrderedAsync(b));
        await w.AssertBoughtAsync(b, item, 5m);
        Assert.Null(await w.Db.ExecuteScalarAsync<string?>("SELECT memo FROM purchase_orders WHERE po_id = @copy", new { copy }));
        Assert.NotEqual(mine.PoNo, await w.SourceNoAsync(true, copy));
        Assert.Equal(before, (await w.OrderedAsync(w.Partner), await w.PurchasePapersOfAsync(w.Partner)));
    }

    [Fact(DisplayName = "DC-786 사슬 4, 발주 생략 — 발주에서 온 매입을 복사해 B로 저장 · 확정: B의 새 발주서 한 장이 매입을 따라감. 원래 발주 · 매입 · 줄 돈 그대로")]
    public async Task CopiedReceipt_MakesOrderForNewPartner()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CopiedReceipt_MakesOrderForNewPartner));
        if (w is null) return;
        var (item, b) = (await w.ItemAsync(), await w.NamedPartnerAsync("나업체"));
        var po = await w.OrderFromAsync(w.Partner, null, item, 5m);
        var (first, _) = await w.Purchase.ConvertOrderToReceiptAsync(po, w.T);
        await w.Purchase.ConfirmReceiptAsync(first, new ConfirmReceiptRequest());
        var before = (await w.OrderedAsync(w.Partner), await w.PurchasePapersOfAsync(w.Partner));

        var copied = (await w.Purchase.GetReceiptDetailAsync(first, w.T))!;
        var receipt = await w.BuyAsync(b, World.CopiedMemoOf(copied.Memo), (item, copied.Items[0].Qty));
        var made = await w.AssertOrderFollowsAsync(receipt, confirmed: false);
        Assert.Equal(AutoBuy, await w.Db.ExecuteScalarAsync<string>("SELECT memo FROM purchase_orders WHERE po_id = @made", new { made }));
        await w.Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());

        Assert.Equal((1, 1, 550m), await w.OrderedAsync(b));
        await w.AssertOrderFollowsAsync(receipt, confirmed: true);
        await w.AssertBoughtAsync(b, item, 5m);
        Assert.Equal(before, (await w.OrderedAsync(w.Partner), await w.PurchasePapersOfAsync(w.Partner)));
    }

    // ── 바로 매입의 발주서가 따라감 ─────────────────────────────────

    [Fact(DisplayName = "DC-786 바로 매입 초안의 업체 · 날짜 · 수량 · 줄 · 메모를 두 번 고쳐 저장 — 발주서가 따라가고 한 장 그대로. 메모의 표식은 하나. 지우면 발주서도 지운 표시")]
    public async Task DirectReceipt_ResavedAndDeleted_OrderFollows()
    {
        await using var w = await World.OpenAsync(_fx, nameof(DirectReceipt_ResavedAndDeleted_OrderFollows));
        if (w is null) return;
        var (item, other, b) = (await w.ItemAsync(), await w.ItemAsync(), await w.NamedPartnerAsync("나업체"));
        var receipt = await w.BuyAsync(w.Partner, "처음", (item, 5m));
        var po = await w.AssertOrderFollowsAsync(receipt, confirmed: false);

        foreach (var (partner, memo, qty) in new[] { (b, (string?)"둘째", 3m), (b, "셋째", 4m), (w.Partner, null, 6m) })
        {
            await w.ResaveForAsync(true, receipt, partner, memo, (await w.Db.QueryFirstAsync<string>("SELECT receipt_item_id FROM purchase_receipt_items WHERE receipt_id = @receipt AND item_id = @item", new { receipt, item }), item, qty, w.Second), (null, other, 1m, w.Main));
            Assert.Equal(po, await w.AssertOrderFollowsAsync(receipt, confirmed: false));
            Assert.Equal(memo is null ? AutoBuy : $"{AutoBuy} · {memo}", await w.Db.ExecuteScalarAsync<string>("SELECT memo FROM purchase_orders WHERE po_id = @po", new { po }));
        }

        await w.Purchase.DeletePurchaseReceiptAsync(receipt, w.T);
        Assert.Equal((1, 1), await w.Db.QuerySingleAsync<(int, int)>("SELECT COUNT(*), SUM(is_deleted) FROM purchase_orders WHERE tenant_id = @T", new { w.T }));
        Assert.Equal(0, await w.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM purchase_receipts WHERE tenant_id = @T", new { w.T }));
    }

    [Fact(DisplayName = "DC-786 바로 매입 여덟 건을 같은 때에 저장 — 데이터베이스의 교착 글이 그대로 나가지 않고, 저장된 매입마다 발주서가 한 장씩. 못 한 것은 하나도 안 남음")]
    public async Task DirectReceipts_AtOnce_NoDeadlock()
    {
        await using var w = await World.OpenAsync(_fx, nameof(DirectReceipts_AtOnce_NoDeadlock));
        if (w is null) return;
        var item = await w.ItemAsync();

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => Record.ExceptionAsync(() => w.BuyApartAsync(null, item)))));   // 연결은 저마다 하나씩이라 헌법 #16 과 무관

        Assert.DoesNotContain(results, e => e is not (null or InvalidOperationException) && e.ToString().Contains("Deadlock", StringComparison.OrdinalIgnoreCase));
        var saved = results.Count(e => e is null);
        Assert.True(saved > 0);
        Assert.Equal((saved, saved, 0m), await w.OrderedAsync(w.Partner));
        Assert.Equal(saved, await w.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM purchase_order_items WHERE tenant_id = @T", new { w.T }));
    }

    [Fact(DisplayName = "DC-786 발주에서 온 매입 초안을 지움 — 사람이 쓴 발주서는 그대로 남음")]
    public async Task LinkedReceipt_Deleted_OrderStays()
    {
        await using var w = await World.OpenAsync(_fx, nameof(LinkedReceipt_Deleted_OrderStays));
        if (w is null) return;
        var item = await w.ItemAsync();
        var po = await w.OrderFromAsync(w.Partner, null, item, 5m);
        await w.Purchase.DeletePurchaseReceiptAsync((await w.Purchase.ConvertOrderToReceiptAsync(po, w.T)).ReceiptId, w.T);
        Assert.Equal(0, await w.Db.ExecuteScalarAsync<int>("SELECT is_deleted FROM purchase_orders WHERE po_id = @po", new { po }));
        await w.Purchase.ConvertOrderToReceiptAsync(po, w.T);
    }

    [Theory(DisplayName = "DC-786 자동 발주서의 줄을 적다 실패 — 매입도 발주서도 0장(고쳐 저장이면 둘 다 그대로)")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DirectReceipt_OrderFails_NothingLeft(bool update)
    {
        await using var w = await World.OpenAsync(_fx, nameof(DirectReceipt_OrderFails_NothingLeft));
        if (w is null) return;
        var item = await w.ItemAsync();
        var receipt = update ? await w.BuyAsync(w.Partner, null, (item, 5m)) : null;
        var before = await w.PapersAsync();
        await w.Db.ExecuteAsync($"""
            CREATE TRIGGER gate_po_line_fail BEFORE INSERT ON purchase_order_items FOR EACH ROW
            BEGIN IF NEW.tenant_id = '{w.T}' THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'gate'; END IF; END
            """);
        try
        {
            var error = await Record.ExceptionAsync(() => update ? w.ResaveForAsync(true, receipt!, w.Partner, null, (null, item, 7m, w.Main)) : w.BuyAsync(w.Partner, null, (item, 5m)));
            Assert.Equal(before, await w.PapersAsync());
            Assert.NotNull(error);
        }
        finally { await w.Db.ExecuteAsync("DROP TRIGGER gate_po_line_fail"); }
    }

    [Fact(DisplayName = "DC-786 바로 매입의 확정이 재고를 적다 실패 — 발주서는 「발주완료」, 매입은 초안 그대로이고 재고 · 원장 · 분개 0. 막힌 것이 풀리면 확정됨")]
    public async Task DirectReceipt_ConfirmFailsAtStock_OrderNotReceived()
    {
        await using var w = await World.OpenAsync(_fx, nameof(DirectReceipt_ConfirmFailsAtStock_OrderNotReceived));
        if (w is null) return;
        var item = await w.ItemAsync();
        var receipt = await w.BuyAsync(w.Partner, null, (item, 5m));
        await w.Db.ExecuteAsync($"""
            CREATE TRIGGER gate_stock_fail BEFORE INSERT ON item_stock FOR EACH ROW
            BEGIN IF NEW.tenant_id = '{w.T}' THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'gate'; END IF; END
            """);
        try
        {
            Assert.Contains("gate", (await Record.ExceptionAsync(() => w.Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest())))?.ToString() ?? "(확정됨)");
        }
        finally { await w.Db.ExecuteAsync("DROP TRIGGER gate_stock_fail"); }

        await w.AssertOrderFollowsAsync(receipt, confirmed: false);
        Assert.Equal((1, 1, 0m), await w.OrderedAsync(w.Partner));
        Assert.Equal("draft", await w.Db.ExecuteScalarAsync<string>("SELECT status FROM purchase_receipts WHERE receipt_id = @receipt", new { receipt }));
        Assert.Equal(0, await w.Db.ExecuteScalarAsync<int>("""
            SELECT (SELECT COUNT(*) FROM stock_ledger WHERE tenant_id = @T) + (SELECT COUNT(*) FROM item_stock WHERE tenant_id = @T) + (SELECT COUNT(*) FROM journal_entries WHERE tenant_id = @T)
            """, new { w.T }));

        await w.Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());
        await w.AssertOrderFollowsAsync(receipt, confirmed: true);
    }

    [Fact(DisplayName = "DC-786 발주 없는 옛 초안 — 고쳐 저장하면 발주서가 한 장 생기고, 저장 없이 확정하면 전과 같이 발주서 없이 확정됨")]
    public async Task OldDirectDraft_ResaveMakesOrder_ConfirmDoesNot()
    {
        await using var w = await World.OpenAsync(_fx, nameof(OldDirectDraft_ResaveMakesOrder_ConfirmDoesNot));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (asIs, _) = await w.ReceiptAsync(item, 5m, w.Main);
        await w.Purchase.ConfirmReceiptAsync(asIs, new ConfirmReceiptRequest());
        Assert.Equal(0, (await w.OrderedAsync(w.Partner)).Orders);
        await w.AssertBooksAsync(purchase: true, asIs, item, qty: 5m, stockBefore: 0m);

        var (old, line) = await w.ReceiptAsync(item, 5m, w.Main);
        await w.ResaveForAsync(true, old, w.Partner, null, (line, item, 4m, w.Main));
        await w.ResaveForAsync(true, old, w.Partner, null, (line, item, 3m, w.Main));
        Assert.Equal(1, (await w.OrderedAsync(w.Partner)).Orders);
        await w.AssertOrderFollowsAsync(old, confirmed: false);
        await w.Purchase.ConfirmReceiptAsync(old, new ConfirmReceiptRequest());
        await w.AssertOrderFollowsAsync(old, confirmed: true);
        Assert.Equal(8m, await w.StockOfAsync(item, w.Main));
    }

    [Theory(DisplayName = "DC-786 옛 초안에 다른 사람이 발주서를 잇는 동안 확정 · 고쳐 저장 · 지우기 — 기다렸다가 「그 사이」로 멈추고 장부 0. 다시 열어 확정하면 됨")]
    [InlineData("확정")]
    [InlineData("고쳐 저장")]
    [InlineData("지우기")]
    public async Task OldDirectDraft_LinkedMeanwhile_Refused(string door)
    {
        await using var w = await World.OpenAsync(_fx, nameof(OldDirectDraft_LinkedMeanwhile_Refused));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (receipt, line) = await w.ReceiptAsync(item, 5m, w.Main);
        var before = await w.FootprintAsync();
        var hold = await w.HoldAsync(("SELECT receipt_id FROM purchase_receipts WHERE receipt_id = @receipt FOR UPDATE", new { receipt }));
        var work = Record.ExceptionAsync(await w.WithPurchaseAsync(p => door switch
        {
            "확정" => p.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest()),
            "고쳐 저장" => p.UpdatePurchaseReceiptAsync(receipt, w.ReceiptBody((line, item, 7m, w.Main)), w.T),
            _ => p.DeletePurchaseReceiptAsync(receipt, w.T),
        }));
        await w.WaitBlockedAsync(1, work);
        var po = Guid.NewGuid().ToString();
        await hold.Connection!.ExecuteAsync("""
            INSERT INTO purchase_orders (po_id, tenant_id, po_no, partner_id, po_date, status, total_amount, vat_amount, created_at, updated_at)
            VALUES (@po, @T, '발-X', @Partner, @Day, 'ordered', 500, 50, NOW(6), NOW(6));
            UPDATE purchase_receipts SET po_id = @po WHERE receipt_id = @receipt;
            """, new { po, w.T, w.Partner, Day, receipt }, hold);
        await hold.CommitAsync();

        Assert.Equal(PurchaseService.DraftTakenMessage, Assert.IsType<InvalidOperationException>(await work).Message);
        Assert.Equal(before, await w.FootprintAsync());
        Assert.Equal((1, 1, 0m), await w.OrderedAsync(w.Partner));

        await w.Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());
        Assert.Equal(po, await w.AssertOrderFollowsAsync(receipt, confirmed: true));
    }

    [Fact(DisplayName = "DC-786 안전재고에 못 미친 상품을 바로 매입으로 저장만 함 — 부족 알림이 그대로 보이고 자동발주 후보에도 남음")]
    public async Task DirectReceipt_DoesNotHideShortage()
    {
        await using var w = await World.OpenAsync(_fx, nameof(DirectReceipt_DoesNotHideShortage));
        if (w is null) return;
        var (item, _, supplier) = await w.ShortFromAsync("자재상");
        await w.BuyAsync(supplier, null, (item, 1m));
        Assert.Equal("pending", Assert.Single(await w.Bom.GetAlertsAsync(w.T), a => a.ItemId == item).Status);
        var (delivery, _) = await w.DeliveryAsync(null, null, item, 1m, w.Main);
        Assert.Single(await w.Sales.GetAutoOrderCandidatesAsync(delivery, w.T));
    }

    [Fact(DisplayName = "DC-786 바로 매입에 공급처가 비어 있음 — 거절하고 0장")]
    public async Task DirectReceipt_NoPartner_Refused()
    {
        await using var w = await World.OpenAsync(_fx, nameof(DirectReceipt_NoPartner_Refused));
        if (w is null) return;
        var item = await w.ItemAsync();
        var before = await w.PapersAsync();
        Assert.Equal("공급처는 필수입니다.", (await Rejects(() => w.BuyAsync(" ", null, (item, 1m)))).Message);
        Assert.Equal(before, await w.PapersAsync());
    }

    [Fact(DisplayName = "DC-786 메모가 있는 바로 매입의 발주서를 복사 — 표식만 사라지고 사람이 쓴 글이 남음")]
    public async Task DirectReceipt_OrderMemo_CopiesClean()
    {
        await using var w = await World.OpenAsync(_fx, nameof(DirectReceipt_OrderMemo_CopiesClean));
        if (w is null) return;
        var receipt = await w.BuyAsync(w.Partner, "화요일 오전에 급함", (await w.ItemAsync(), 1m));
        Assert.Equal("화요일 오전에 급함", World.CopiedMemoOf(await w.Db.ExecuteScalarAsync<string?>(
            "SELECT o.memo FROM purchase_orders o JOIN purchase_receipts r ON r.po_id = o.po_id WHERE r.receipt_id = @receipt", new { receipt })));
        var longest = new string('가', 500);
        await w.BuyAsync(w.Partner, longest, (await w.ItemAsync(), 1m));   // 칸(500자)을 넘지 않게 자른다
    }

    // ── 저절로 생긴 수주 · 발주 ─────────────────────────────────────

    [Theory(DisplayName = "DC-786 저절로 생긴 수주 · 발주의 번호를 달아 전표를 하나 더 저장 — 거절하고 전표 0")]
    [InlineData("명세서")]
    [InlineData("묶음")]
    [InlineData("매입")]
    public async Task Save_OnAutoSource_Refused(string door)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Save_OnAutoSource_Refused));
        if (w is null) return;
        var (purchase, item) = (door == "매입", await w.ItemAsync());
        if (purchase) await w.BuyAsync(w.Partner, null, (item, 5m));
        else await w.SaveForAsync("명세서", w.Partner, null, (item, 5m, null));
        var source = await w.Db.ExecuteScalarAsync<string?>(purchase ? "SELECT MAX(po_id) FROM purchase_orders WHERE tenant_id = @T" : "SELECT MAX(order_id) FROM sales_orders WHERE tenant_id = @T", new { w.T });
        // 자동 수주의 남은 수량은 0이라 수량 검사가 먼저 막는 일이 많다. 그 수주에 없는 품목을 보내 이 확인만 본다.
        var other = await w.ItemAsync();
        var before = await w.PapersAsync();

        var error = await Rejects(() => w.SaveForAsync(door, w.Partner, source ?? "", (other, 1m, null)));

        Assert.Equal(purchase
            ? "바로 매입할 때 저절로 생긴 발주서에는 매입을 더 붙일 수 없습니다. 새 매입으로 저장해 주세요."
            : "바로 판매할 때 저절로 생긴 수주서에는 거래명세서를 더 붙일 수 없습니다. 새 거래명세서로 저장해 주세요.", error.Message);
        Assert.Equal(before, await w.PapersAsync());
    }

    [Fact(DisplayName = "DC-786 복사 길(판매) — 수주에서 온 명세서와 같은 줄을 번호 없이 B로 새로 저장 · 확정: B의 자동 수주 한 장이 전표와 같음. 원래 수주 · 전표 · A의 받을 돈 그대로")]
    public async Task CopiedDelivery_MakesOrderForNewPartner()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CopiedDelivery_MakesOrderForNewPartner));
        if (w is null) return;
        var (item, b) = (await w.ItemAsync(stock: 100m), await w.NamedPartnerAsync("나업체"));
        var (order, _) = await w.OrderAsync(item, 5m);
        var (first, _) = await w.Sales.ConvertOrderToDeliveryAsync(order, w.T);
        await w.ConfirmDeliveryAsync(first);
        Task<(string, string, decimal, decimal)> MineAsync() => w.Db.QuerySingleAsync<(string, string, decimal, decimal)>("""
            SELECT o.status, d.status, d.total_amount, (SELECT SUM(delivered_qty) FROM sales_order_items WHERE order_id = @order)
              FROM sales_orders o JOIN sales_deliveries d ON d.order_id = o.order_id WHERE o.order_id = @order
            """, new { order });
        var before = (await MineAsync(), (await PartnerOutstanding.GetAsync(w.Db, null, w.T, w.Partner)).Receivable);

        await w.SaveForAsync("명세서", b, null, (item, 5m, null));
        var made = await w.Db.ExecuteScalarAsync<string>("SELECT delivery_id FROM sales_deliveries WHERE tenant_id = @T AND partner_id = @b", new { w.T, b });
        await w.AssertAutoOrderFollowsAsync(made!);
        await w.ConfirmDeliveryAsync(made!);

        Assert.Equal(1, await w.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sales_orders WHERE tenant_id = @T AND partner_id = @b", new { w.T, b }));
        Assert.Equal(550m, (await PartnerOutstanding.GetAsync(w.Db, null, w.T, b)).Receivable);
        Assert.Equal(before, (await MineAsync(), (await PartnerOutstanding.GetAsync(w.Db, null, w.T, w.Partner)).Receivable));
    }

    [Fact(DisplayName = "DC-786 직접 낸 명세서 초안의 업체 · 날짜 · 수량 · 줄 · 메모를 고쳐 저장 — 자동 수주가 따라가고 한 장 그대로. 확정하면 바꾼 업체에 받을 돈")]
    public async Task DirectDelivery_Resaved_AutoOrderFollows()
    {
        await using var w = await World.OpenAsync(_fx, nameof(DirectDelivery_Resaved_AutoOrderFollows));
        if (w is null) return;
        var (item, other, b) = (await w.ItemAsync(stock: 100m), await w.ItemAsync(stock: 100m), await w.NamedPartnerAsync("나업체"));
        var (delivery, _, _) = await w.Sales.CreateDeliveryAsync(w.BatchBody(Day, item));
        var order = await w.AssertAutoOrderFollowsAsync(delivery);

        await w.ResaveForAsync(false, delivery, b, "바꿈", (await w.LineOfAsync(false, delivery), item, 4m, w.Main), (null, other, 1m, w.Main));

        Assert.Equal(order, await w.AssertAutoOrderFollowsAsync(delivery));
        Assert.Equal(1, await w.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sales_orders WHERE tenant_id = @T", new { w.T }));
        await w.ConfirmDeliveryAsync(delivery);
        await w.AssertAutoOrderFollowsAsync(delivery);
        Assert.Equal((0m, 550m), ((await PartnerOutstanding.GetAsync(w.Db, null, w.T, w.Partner)).Receivable, (await PartnerOutstanding.GetAsync(w.Db, null, w.T, b)).Receivable));
    }

    [Fact(DisplayName = "DC-786 내용이 다른 빈 자동 수주가 남아 있을 때 같은 업체 · 날짜로 바로 판매 — 그 수주를 다시 쓰고 줄 · 합계 · 메모를 명세서에 맞춤")]
    public async Task EmptyAutoOrder_Reused_Follows()
    {
        await using var w = await World.OpenAsync(_fx, nameof(EmptyAutoOrder_Reused_Follows));
        if (w is null) return;
        var (old, item) = (await w.ItemAsync(), await w.ItemAsync());
        var (order, _) = await w.OrderAsync(old, 3m, auto: true);
        var body = w.BatchBody(Day, item);
        body.Memo = "새 메모";
        var (delivery, _, _) = await w.Sales.CreateDeliveryAsync(body);
        Assert.Equal(order, await w.AssertAutoOrderFollowsAsync(delivery));
        Assert.Equal(1, await w.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sales_orders WHERE tenant_id = @T", new { w.T }));
    }

    [Fact(DisplayName = "DC-786 빈 자동 수주를 다시 쓰려는 사이에 다른 명세서가 붙음 — 그 수주를 건드리지 않고 새 자동 수주를 만듦")]
    public async Task EmptyAutoOrder_TakenMeanwhile_MakesNew()
    {
        await using var w = await World.OpenAsync(_fx, nameof(EmptyAutoOrder_TakenMeanwhile_MakesNew));
        if (w is null) return;
        var (old, item) = (await w.ItemAsync(), await w.ItemAsync());
        var (order, _) = await w.OrderAsync(old, 3m, auto: true);
        var made = "";
        var hold = await w.HoldAsync(("SELECT order_id FROM sales_orders WHERE order_id = @order FOR UPDATE", new { order }));
        var work = Record.ExceptionAsync(await w.WithSalesAsync(async s => made = (await s.CreateDeliveryAsync(w.BatchBody(Day, item))).Id));
        await w.WaitBlockedAsync(1, work);
        await hold.Connection!.ExecuteAsync("""
            INSERT INTO sales_deliveries (delivery_id, tenant_id, delivery_no, order_id, partner_id, delivery_date, source_type, status, total_amount, vat_amount, created_at, updated_at)
            VALUES (UUID(), @T, '명-X', @order, @Partner, @Day, 'direct', 'draft', 300, 30, NOW(6), NOW(6))
            """, new { w.T, order, w.Partner, Day }, hold);
        await hold.CommitAsync();

        Assert.Null(await work);
        Assert.NotEqual(order, await w.AssertAutoOrderFollowsAsync(made));
        Assert.Equal((old, 3m), await w.Db.QuerySingleAsync<(string, decimal)>("SELECT item_id, ordered_qty FROM sales_order_items WHERE order_id = @order", new { order }));
    }

    [Fact(DisplayName = "DC-786 묶음 저장한 초안(수주 없음)의 수량과 업체를 고쳐 저장 → 확정 — 둘 다 되고 수주 0장, 받을 돈은 바꾼 업체에")]
    public async Task BatchDraft_Resaved_NoOrder()
    {
        await using var w = await World.OpenAsync(_fx, nameof(BatchDraft_Resaved_NoOrder));
        if (w is null) return;
        var (item, b) = (await w.ItemAsync(stock: 100m), await w.NamedPartnerAsync("나업체"));
        var delivery = Assert.Single(await w.Batch.SaveBatchAsync(new() { w.BatchBody(Day, item) })).DeliveryId!;
        await w.ResaveForAsync(false, delivery, b, null, (await w.LineOfAsync(false, delivery), item, 4m, w.Main));
        await w.ConfirmDeliveryAsync(delivery);
        Assert.Equal(0, await w.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sales_orders WHERE tenant_id = @T", new { w.T }));
        Assert.Equal(440m, (await PartnerOutstanding.GetAsync(w.Db, null, w.T, b)).Receivable);
    }

    [Fact(DisplayName = "DC-786 자동 수주 하나에 명세서가 둘인 옛 자료 — 수량을 고치면 저장되고 수주와 다른 명세서는 그대로, 업체를 바꾸면 거절. 한쪽을 취소하면 업체를 바꿀 수 있고 수주가 따라감")]
    public async Task TwoDeliveriesOnAutoOrder_Resave()
    {
        await using var w = await World.OpenAsync(_fx, nameof(TwoDeliveriesOnAutoOrder_Resave));
        if (w is null) return;
        var (item, b, c) = (await w.ItemAsync(stock: 100m), await w.NamedPartnerAsync("나업체"), await w.NamedPartnerAsync("다업체"));
        var (order, orderLine) = await w.OrderAsync(item, 10m, auto: true);
        var (edited, line) = await w.DeliveryAsync(order, null, item, 6m, w.Main);
        var (other, _) = await w.DeliveryAsync(order, orderLine, item, 4m, w.Main);
        Task<string?> OrderPaperAsync() => w.Db.ExecuteScalarAsync<string?>("""
            SELECT CONCAT_WS('|', o.partner_id, o.total_amount, i.order_item_id, i.ordered_qty) FROM sales_orders o JOIN sales_order_items i ON i.order_id = o.order_id WHERE o.order_id = @order
            """, new { order });
        var orderBefore = await OrderPaperAsync();

        await w.ResaveForAsync(false, edited, w.Partner, null, (line, item, 5m, w.Main));

        Assert.Equal(5m, (await w.DeliveryLineAsync(edited)).Qty);
        Assert.Equal(orderBefore, await OrderPaperAsync());
        Assert.Equal(orderLine, (await w.DeliveryLineAsync(other)).OrderItemId);

        var before = await w.PapersAsync();
        var error = await Rejects(() => w.ResaveForAsync(false, edited, b, null, (line, item, 5m, w.Main)));
        Assert.Equal($"업체를 바꾸면 이 전표의 수주서({await w.SourceNoAsync(false, order)})와 달라지므로 바꿀 수 없습니다. 다른 업체로 내려면 [복사]한 뒤 업체를 바꿔 저장해 주세요.", error.Message);
        Assert.Equal(before, await w.PapersAsync());

        // 이미 어긋난 옛 초안 — 업체를 그대로 두면 저장되고, 수주의 업체로 되돌릴 수도 있다.
        await w.SetPartnerAsync(purchase: false, edited, b);
        await w.ResaveForAsync(false, edited, b, null, (line, item, 5m, w.Main));
        await Rejects(() => w.ResaveForAsync(false, edited, c, null, (line, item, 5m, w.Main)));
        await w.ResaveForAsync(false, edited, w.Partner, null, (line, item, 5m, w.Main));

        await w.SaveForAsync("명세서", b, null, (item, 5m, null));   // [복사]한 내용으로 새로 저장
        Assert.Equal(2, await w.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sales_orders WHERE tenant_id = @T AND is_auto = 1", new { w.T }));

        await w.Sales.DeleteDeliveryAsync(edited, w.T);
        await w.ResaveForAsync(false, other, c, null, ((await w.DeliveryLineAsync(other)).LineId, item, 4m, w.Main));   // 수주 줄에 이어져 있던 쪽
        Assert.Equal(order, await w.AssertAutoOrderFollowsAsync(other));
        await w.ConfirmDeliveryAsync(other);
        Assert.Equal(440m, (await PartnerOutstanding.GetAsync(w.Db, null, w.T, c)).Receivable);
    }

    // ── 매입 사슬 2 끝까지 ──────────────────────────────────────────

    [Fact(DisplayName = "사슬 2 — 자재 하나만 모자란 BOM(넉넉하지만 안전재고 이하인 반제품 · 스위치를 끈 자재가 함께 듦)에서 [매입까지] → 생산: 생산되고 넉넉한 둘의 발주 · 매입 · 줄 돈은 0")]
    public async Task ChainFromBom_OnlyShortBought_ThenProduced()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ChainFromBom_OnlyShortBought_ThenProduced));
        if (w is null) return;
        var (bolt, _, supplier) = await w.ShortFromAsync("자재상");
        var semi = await w.AutoOrderItemAsync("semi_finished", stock: 10m, safety: 20m, autoReceive: true);
        var plate = await w.AutoOrderItemAsync("material", stock: 10m, safety: 20m, autoReceive: false);
        var (bom, product) = await w.RecipeAsync(bolt, semi, plate);   // 하나 만드는 데 둘씩

        var results = await w.SalesWithPurchase.CreateAutoOrdersAsync(ThroughScreen(await w.Bom.GetAssembleAutoOrderCandidatesAsync(bom, w.T, 3m)), w.T, autoReceive: true);
        Assert.Equal("", NotFinished(results));
        await w.Bom.AssembleAsync(new BomAssembleDto { BomId = bom, ProduceQty = 3m }, w.T, "u");

        Assert.Equal((1, 1, 13_200m), await w.OrderedAsync(supplier));
        await w.AssertBoughtAsync(supplier, bolt, 6m);
        Assert.Equal((0, 0, 0m), await w.OrderedAsync(w.Partner));
        Assert.Equal((3m, 0m, 4m, 4m), (await w.StockOfAsync(product, w.Main), await w.StockOfAsync(bolt, w.Main), await w.StockOfAsync(semi, w.Main), await w.StockOfAsync(plate, w.Main)));
    }

    private sealed partial class World
    {
        /// <summary>다른 요청처럼 제 연결로 바로 매입을 저장한다.</summary>
        public async Task BuyApartAsync(Action<CreateReceiptRequest>? with, string item)
        {
            await using var db = new MySqlConnector.MySqlConnection(_connString);
            await db.OpenAsync();
            var body = new CreateReceiptRequest { PartnerId = Partner, ReceiptDate = Day, Items = BuyLines([(item, 1m, null)]) };
            with?.Invoke(body);
            await new PurchaseService(NewUnitOfWork(), Tenant(), db, Audit.Object).CreateReceiptAsync(body);
        }

        /// <summary>화면의 [복사]가 메모에서 남기는 것.</summary>
        public static string? CopiedMemoOf(string? memo)
        {
            var draft = new HitPan.Web.Models.DeliveryDraftModel { Memo = memo };
            draft.ResetForCopy();
            return draft.Memo;
        }

        public Task<string> OrderFromAsync(string partner, string? memo, string item, decimal qty) => Purchase.CreateOrderAsync(new CreatePurchaseOrderRequest
        {
            PartnerId = partner, PoDate = Day, Memo = memo, Items = { new() { ItemId = item, OrderedQty = qty, UnitPrice = 100m, SupplyAmount = qty * 100m, VatAmount = qty * 10m } },
        });

        public Task<string?> PurchasePapersOfAsync(string partner) => Db.ExecuteScalarAsync<string?>("""
            SELECT CONCAT_WS('|',
                (SELECT GROUP_CONCAT(h.po_no, h.status, h.total_amount, COALESCE(h.memo, ''), d.ordered_qty, d.received_qty ORDER BY h.po_no) FROM purchase_orders h JOIN purchase_order_items d ON d.po_id = h.po_id WHERE h.tenant_id = @T AND h.partner_id = @partner),
                (SELECT GROUP_CONCAT(h.receipt_no, h.status, h.total_amount, COALESCE(h.memo, ''), d.qty ORDER BY h.receipt_no) FROM purchase_receipts h JOIN purchase_receipt_items d ON d.receipt_id = h.receipt_id WHERE h.tenant_id = @T AND h.partner_id = @partner))
            """, new { T, partner });

        /// <summary>매입에 이어진 발주서의 머리와 줄이 매입과 같은지 보고 발주 번호를 돌려준다.</summary>
        public async Task<string> AssertOrderFollowsAsync(string receipt, bool confirmed)
        {
            var (po, sourceType) = await Db.QuerySingleAsync<(string?, string)>("SELECT po_id, source_type FROM purchase_receipts WHERE receipt_id = @receipt", new { receipt });
            Assert.False(string.IsNullOrEmpty(po), "매입에 발주서가 이어지지 않았습니다.");
            Assert.Equal("direct", sourceType);
            var paper = await Db.QuerySingleAsync<(string No, string Partner, DateTime Date, DateTime Expected, decimal Total, decimal Vat)>(
                "SELECT po_no, partner_id, po_date, expected_date, total_amount, vat_amount FROM purchase_orders WHERE po_id = @po AND tenant_id = @T AND is_deleted = 0 AND is_auto = 0", new { po, T });
            var own = await Db.QuerySingleAsync<(string Partner, DateTime Date, decimal Total, decimal Vat)>("SELECT partner_id, receipt_date, total_amount, vat_amount FROM purchase_receipts WHERE receipt_id = @receipt", new { receipt });
            Assert.Matches(@"^발-\d{8}-\d{3}$|^발-X$", paper.No);
            Assert.Equal((own.Partner, own.Date, own.Date, own.Total, own.Vat), (paper.Partner, paper.Date, paper.Expected, paper.Total, paper.Vat));
            Assert.Equal(confirmed ? "received" : "ordered", await PurchaseOrderStatusAsync(po!));
            Assert.Equal(
                await Db.ExecuteScalarAsync<string?>("""
                    SELECT GROUP_CONCAT(CONCAT_WS(':', item_id, warehouse_id, qty, IF(@confirmed, qty, 0.000), unit_price, supply_amount, vat_amount, IF(@confirmed, 'closed', 'pending')) ORDER BY item_id, qty) FROM purchase_receipt_items WHERE receipt_id = @receipt
                    """, new { receipt, confirmed }),
                await Db.ExecuteScalarAsync<string?>("""
                    SELECT GROUP_CONCAT(CONCAT_WS(':', item_id, warehouse_id, ordered_qty, received_qty, unit_price, supply_amount, vat_amount, item_status) ORDER BY item_id, ordered_qty) FROM purchase_order_items WHERE po_id = @po
                    """, new { po }));
            Assert.Equal(0, await Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM purchase_receipt_items WHERE receipt_id = @receipt AND po_item_id IS NOT NULL", new { receipt }));
            return po!;
        }

        /// <summary>명세서에 이어진 자동 수주의 머리와 줄이 명세서와 같은지 보고 수주 번호를 돌려준다.</summary>
        public async Task<string> AssertAutoOrderFollowsAsync(string delivery)
        {
            var order = await Db.ExecuteScalarAsync<string?>("SELECT order_id FROM sales_deliveries WHERE delivery_id = @delivery", new { delivery });
            Assert.Equal(
                await Db.QuerySingleAsync<(string, DateTime, decimal, decimal, string?)>("SELECT partner_id, delivery_date, total_amount, vat_amount, memo FROM sales_deliveries WHERE delivery_id = @delivery", new { delivery }),
                await Db.QuerySingleAsync<(string, DateTime, decimal, decimal, string?)>("SELECT partner_id, order_date, total_amount, vat_amount, memo FROM sales_orders WHERE order_id = @order AND is_auto = 1 AND is_deleted = 0 AND status = 'closed' AND delivery_date = order_date", new { order }));
            Assert.Equal(
                await Db.ExecuteScalarAsync<string?>("SELECT GROUP_CONCAT(CONCAT_WS(':', item_id, qty, qty, unit_price, supply_amount, vat_amount, 'closed') ORDER BY item_id, qty) FROM sales_delivery_items WHERE delivery_id = @delivery", new { delivery }),
                await Db.ExecuteScalarAsync<string?>("SELECT GROUP_CONCAT(CONCAT_WS(':', item_id, ordered_qty, delivered_qty, unit_price, supply_amount, vat_amount, item_status) ORDER BY item_id, ordered_qty) FROM sales_order_items WHERE order_id = @order", new { order }));
            return order!;
        }
    }
}
