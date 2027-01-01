using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261229 내부 검증 권고 — 두 사람의 처리가 실제로 겹칠 때. 연결을 따로 열고, 셋째 연결이 줄 하나를 쥐어 둘을 모두 멈춰 세운 뒤 놓는다.
/// </summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    private const string Taken = "그 사이 다른 사람이 처리한 전표";

    [Theory(DisplayName = "검증 권고 1 고쳐 저장과 확정이 겹침 — 어느 쪽이 먼저든 원장 · 창고 재고 · 분개 · 잔액이 전표 줄 · 머리와 같음")]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task UpdateAndConfirm_Overlap_BooksMatchDocument(bool purchase, bool updateFirst)
    {
        await using var w = await World.OpenAsync(_fx, nameof(UpdateAndConfirm_Overlap_BooksMatchDocument));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (doc, line) = await w.DraftAsync(purchase, item, 10m);
        // DC-786 — 발주서 없는 옛 매입 초안은 고쳐 저장하면서 발주서가 이어져, 겹친 확정이 「그 사이」로 멈춘다(OldDirectDraft_LinkedMeanwhile_Refused 가 잰다). 여기서는 발주서가 이어진 초안으로 잰다.
        if (purchase) await w.Purchase.UpdatePurchaseReceiptAsync(doc, w.ReceiptBody((line, item, 10m, w.Main)), w.T);
        Func<Task> update = purchase
            ? await w.WithPurchaseAsync(p => p.UpdatePurchaseReceiptAsync(doc, w.ReceiptBody((line, item, 7m, w.Main)), w.T))
            : await w.WithSalesAsync(s => s.UpdateDeliveryAsync(doc, w.UpdateBody((line, item, 7m, w.Main)), w.T, "u"));
        var confirm = await w.ConfirmLaterAsync(purchase, doc);

        // 고쳐 저장이 먼저면 줄에서, 확정이 먼저면 창고 재고에서 멈춰 세운다. 둘 다 머리를 이미 쥔 뒤다.
        var hold = updateFirst ? World.HoldLine(purchase, line) : w.HoldStock(item);
        var (first, second) = await w.OverlapAsync(hold, updateFirst ? update : confirm, updateFirst ? confirm : update);

        Assert.Null(first);
        if (updateFirst) Assert.Null(second);
        else Assert.NotNull(second);      // 확정된 전표는 고쳐지지 않는다
        await w.AssertBooksAsync(purchase, doc, item, qty: updateFirst ? 7m : 10m, stockBefore: 100m);
    }

    [Theory(DisplayName = "검증 권고 1 두 사람이 같은 전표를 동시에 확정 — 하나만 되고 나머지는 알아들을 글로 거절, 장부는 한 번만")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConfirmTwice_Overlap_OnlyOne(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConfirmTwice_Overlap_OnlyOne));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (doc, _) = await w.DraftAsync(purchase, item, 10m);

        var (first, second) = await w.OverlapAsync(w.HoldStock(item), await w.ConfirmLaterAsync(purchase, doc), await w.ConfirmLaterAsync(purchase, doc));

        Assert.Null(first);
        Assert.IsType<InvalidOperationException>(second);
        Assert.Contains(Taken, second!.Message);
        await w.AssertBooksAsync(purchase, doc, item, qty: 10m, stockBefore: 100m);
    }

    [Theory(DisplayName = "검증 권고 1 확정하는 사이 지우기 — 확정된 전표는 지워지지 않고 지웠다고 답하지도 않음")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteDuringConfirm_Rejected(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(DeleteDuringConfirm_Rejected));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (doc, _) = await w.DraftAsync(purchase, item, 10m);
        Func<Task> delete = purchase
            ? await w.WithPurchaseAsync(p => p.DeletePurchaseReceiptAsync(doc, w.T))
            : await w.WithSalesAsync(s => s.DeleteDeliveryAsync(doc, w.T));

        var (first, second) = await w.OverlapAsync(w.HoldStock(item), await w.ConfirmLaterAsync(purchase, doc), delete);

        Assert.Null(first);
        Assert.Contains(Taken, second?.Message ?? "(지움)");
        await w.AssertBooksAsync(purchase, doc, item, qty: 10m, stockBefore: 100m);
    }

    [Theory(DisplayName = "검증 권고 2 같은 주문(10)의 전표 둘을 동시에 확정 — 4와 6이면 둘 다 되어 10, 6과 6이면 하나만 되고 진 쪽은 초안 · 원장 0건")]
    [InlineData(true, 4, 10, "closed")]
    [InlineData(false, 4, 10, "closed")]
    [InlineData(true, 6, 6, "partial")]
    [InlineData(false, 6, 6, "partial")]
    public async Task ConfirmTwoOfSameOrder_Overlap(bool purchase, int secondQty, int expected, string lineStatus)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConfirmTwoOfSameOrder_Overlap));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (order, orderLine) = purchase ? await w.PurchaseOrderAsync(item, 10m) : await w.OrderAsync(item, 10m);
        var (six, _) = await w.DraftAsync(purchase, item, 6m, order, orderLine);
        var (other, _) = await w.DraftAsync(purchase, item, secondQty, order, orderLine);

        var (first, second) = await w.OverlapAsync(w.HoldStock(item), await w.ConfirmLaterAsync(purchase, six), await w.ConfirmLaterAsync(purchase, other));

        Assert.Null(first);
        if (expected == 10)
        {
            Assert.Null(second);
        }
        else
        {
            Assert.IsType<InvalidOperationException>(second);
            Assert.Contains("잔량을 초과", second!.Message);
            Assert.Equal("draft", await w.DocStatusAsync(purchase, other));
            Assert.Equal(0, await w.LedgerCountAsync(other));
        }

        Assert.Equal(((decimal)expected, lineStatus), purchase ? await w.PurchaseOrderLineAsync(orderLine) : await w.OrderLineAsync(orderLine));
    }

    [Theory(DisplayName = "검증 권고 2 수주 10에서 4를 낸 뒤 다른 명세서 6의 확정과 앞 명세서 4의 취소가 겹침 — 나간 수량 6 · 일부 출고")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConfirmAndCancelOther_Overlap_DeliveredQtyRight(bool confirmFirst)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConfirmAndCancelOther_Overlap_DeliveredQtyRight));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (order, orderLine) = await w.OrderAsync(item, 10m);
        var (four, _) = await w.DeliveryAsync(order, orderLine, item, 4m, w.Main);
        await w.ConfirmDeliveryAsync(four);
        var (six, _) = await w.DeliveryAsync(order, orderLine, item, 6m, w.Main);
        var confirm = await w.ConfirmLaterAsync(purchase: false, six);
        var cancel = await w.WithSalesAsync(s => s.CancelConfirmedDeliveryAsync(four, w.T, "u"));

        var (first, second) = await w.OverlapAsync(w.HoldStock(item), confirmFirst ? confirm : cancel, confirmFirst ? cancel : confirm);

        Assert.Null(first);
        Assert.Null(second);
        Assert.Equal((6m, "partial"), await w.OrderLineAsync(orderLine));
        Assert.Equal("partial", await w.OrderStatusAsync(order));
        Assert.Equal(94m, await w.StockOfAsync(item, w.Main));
        Assert.Equal(660m, await w.Db.ExecuteScalarAsync<decimal>("SELECT total_sales FROM partner_balance WHERE tenant_id = @T AND partner_id = @Partner", new { w.T, w.Partner }));
    }

    [Fact(DisplayName = "검증 권고 3 같은 매입(10)에 반품 6 둘을 동시에 저장 — 하나만 됨(지킴 시험)")]
    public async Task CreateTwoReturns_Overlap_OnlyOne()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CreateTwoReturns_Overlap_OnlyOne));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var receipt = await w.ConfirmedReceiptAsync(item, 10m, w.Main);
        Task<Func<Task>> Save() => w.WithPurchaseAsync(p => p.CreatePurchaseReturnAsync(w.ReturnBody(receipt, (item, 6m, w.Main)), w.T));

        var (first, second) = await w.OverlapAsync(
            ("SELECT receipt_id FROM purchase_receipts WHERE receipt_id = @Id FOR UPDATE", new { Id = receipt }), await Save(), await Save());

        // 둘 다 매입 줄을 기다리므로 누가 먼저 받는지는 정하지 않는다.
        var lost = Assert.Single(new[] { first, second }, x => x is not null);
        Assert.Contains("남은 반품 가능 수량은 4개", lost!.Message);
        Assert.Equal(1, await w.ReturnCountAsync());
    }

    [Theory(DisplayName = "검증 권고 1 확정이 검사에서 걸리면 전부 되돌아감 — 전표는 초안, 원장 · 재고 · 분개 · 주문 수량 그대로")]
    [InlineData(false, "closed", "마감된 기간")]
    [InlineData(false, "over", "수주 잔량을 초과")]
    [InlineData(false, "stock", "재고가 부족")]
    [InlineData(true, "closed", "마감된 기간")]
    [InlineData(true, "over", "발주 잔량을 초과")]
    public async Task ConfirmRejected_StaysDraft(bool purchase, string why, string message)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConfirmRejected_StaysDraft));
        if (w is null) return;
        var item = await w.ItemAsync(stock: why == "stock" ? 3m : 100m);
        var (order, orderLine) = purchase ? await w.PurchaseOrderAsync(item, 10m) : await w.OrderAsync(item, 10m);
        // 「over」 는 한 전표에 6 + 5 두 줄 — 줄 하나씩 보면 통과하고 합쳐 보면 넘는다.
        var (doc, _) = await w.DraftAsync(purchase, item, why == "over" ? 6m : 10m, order, orderLine);
        if (why == "over") await w.AddLineAsync(purchase, doc, item, 5m, orderLine);
        if (why == "closed") await w.CloseMonthAsync("202611");
        var before = await w.FootprintAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(await w.ConfirmLaterAsync(purchase, doc));

        Assert.Contains(message, ex.Message);
        Assert.Equal(before, await w.FootprintAsync());
        Assert.Equal("draft", await w.DocStatusAsync(purchase, doc));
        Assert.Equal((0m, "pending"), purchase ? await w.PurchaseOrderLineAsync(orderLine) : await w.OrderLineAsync(orderLine));
    }

    [Fact(DisplayName = "검증 권고 1 일괄 확정 — 자재가 모자라 멈춘 명세서의 원장이 다음 명세서 확정에 섞여 저장되지 않음")]
    public async Task RejectedConfirm_LeavesNothingForNext()
    {
        await using var w = await World.OpenAsync(_fx, nameof(RejectedConfirm_LeavesNothingForNext));
        if (w is null) return;
        var set = await CommonJournalGateTests.InsertItemAsync(w.Db, w.T, "assembly");
        await w.StockAsync(set, w.Main, 100m);
        var part = await w.ItemAsync();
        await w.Db.ExecuteAsync("""
            INSERT INTO bom_headers (bom_id, tenant_id, product_item_id, bom_name) VALUES (@B, @T, @Set, '시험 BOM');
            INSERT INTO bom_items (bom_item_id, bom_id, tenant_id, seq_no, material_item_id, qty) VALUES (UUID(), @B, @T, 1, @Part, 1);
            """, new { B = Guid.NewGuid().ToString(), w.T, Set = set, Part = part });
        var plain = await w.ItemAsync(stock: 100m);
        var (bad, _) = await w.DeliveryAsync(null, null, set, 1m, w.Main);
        var (good, _) = await w.DeliveryAsync(null, null, plain, 2m, w.Main);
        var sales = w.Sales;   // 일괄 확정처럼 한 요청의 서비스 하나로 잇달아 부른다.

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => sales.ConfirmDeliveryAsync(bad, new ConfirmDeliveryRequest()));
        Assert.Contains("조립 자재 재고가 부족", ex.Message);
        await sales.ConfirmDeliveryAsync(good, new ConfirmDeliveryRequest());

        Assert.Equal(0, await w.LedgerCountAsync(bad));
        Assert.Equal("draft", await w.DeliveryStatusAsync(bad));
        await w.AssertBooksAsync(purchase: false, good, plain, qty: 2m, stockBefore: 100m);
    }

    [Theory(DisplayName = "20270101 재고 줄이 아직 없던 상품 — 확정이 멈춘 사이 첫 입고 10이 들어오고 다른 확정이 6을 뺌. 음수를 안 쓰는 회사는 늦은 쪽이 멈추고 재고 4, 음수를 쓰는 회사는 둘 다 됨")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConfirmTwo_FirstReceiptBetween(bool allowNegative)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConfirmTwo_FirstReceiptBetween));
        if (w is null) return;
        if (allowNegative) await w.AllowNegativeStockAsync();
        // 재고 줄이 있는 상품의 번호가 앞이어야 한다. 새 줄을 넣는 문장은 바로 뒤 번호의 줄까지 함께 잡아, 뒤면 입고가 거기서 같이 멈춘다.
        var ids = new[] { await w.ItemAsync(), await w.ItemAsync() }.Order(StringComparer.Ordinal).ToArray();
        var (stocked, fresh) = (ids[0], ids[1]);
        await w.StockAsync(stocked, w.Main, 10m);
        var late = await w.LinesAsync(purchase: false, (fresh, 6m, w.Main), (stocked, 1m, w.Main));
        var early = await w.LinesAsync(purchase: false, (fresh, 6m, w.Main));
        await w.ManyLinesAsync();
        var (receipt, _) = await w.ReceiptAsync(fresh, 10m, w.Main);
        var (confirmLate, confirmEarly) = (await w.ConfirmLaterAsync(false, late), await w.ConfirmLaterAsync(false, early));

        // 늦은 쪽은 새 상품의 재고 줄이 0줄인 것을 읽은 뒤 다른 상품의 줄에서 멈춘다.
        await using var stockHold = await w.HoldAsync(w.HoldStock(stocked));
        var one = Record.ExceptionAsync(confirmLate);
        await w.WaitBlockedAsync(1, one);
        await w.Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());
        // 앞선 쪽은 재고를 이미 뺀 뒤 월 집계에서 멈춘다. 아직 커밋 전이다.
        await using var monthHold = await w.HoldAsync(("SELECT summary_id FROM monthly_summary WHERE tenant_id = @T AND `year_month` = '202611' FOR UPDATE", new { w.T }));
        var two = Record.ExceptionAsync(confirmEarly);
        await w.WaitBlockedAsync(2, two);
        Assert.Contains("INTO monthly_summary", await w.WaitingSqlAsync());   // 다른 자리에서 섰으면 이 시험이 재려는 겹침이 아니다

        await stockHold.CommitAsync();
        await w.BlockedOrDoneAsync(2, one);   // 늦은 쪽이 검사를 마칠 때까지(끝나거나 앞선 쪽을 기다림)
        await monthHold.CommitAsync();
        var (lateError, earlyError) = (await one, await two);

        Assert.Null(earlyError);
        Assert.Equal(allowNegative ? -2m : 4m, await w.StockOfAsync(fresh, w.Main));
        Assert.Equal(allowNegative ? 9m : 10m, await w.StockOfAsync(stocked, w.Main));
        if (allowNegative)
        {
            Assert.Null(lateError);
            return;
        }

        Assert.Equal("조금 전에 이 상품의 재고가 바뀌었습니다. 다시 확정해 주세요.", Assert.IsType<InvalidOperationException>(lateError).Message);
        Assert.Equal("draft", await w.DeliveryStatusAsync(late));
        Assert.Equal(0, await w.LedgerCountAsync(late));
        Assert.Contains("재고가 부족합니다", (await Rejects(() => w.ConfirmDeliveryAsync(late))).Message);
    }

    [Theory(DisplayName = "20270101 부족 알림의 [발주]를 누른 순간 다른 사람이 같은 알림을 처리함 — 늦은 쪽은 거절되고 발주서 0장. 앞사람이 되돌리면 늦은 쪽이 발주함")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AlertOrder_TwoAtOnce_OnlyOne(bool otherFinishes)
    {
        await using var w = await World.OpenAsync(_fx, nameof(AlertOrder_TwoAtOnce_OnlyOne));
        if (w is null) return;
        var (item, alert, supplier) = await w.ShortFromAsync("자재상");
        var press = await w.WithBomAsync(b => b.OrderAlertAsync(alert, w.T));

        Exception? late;
        await using (var other = await w.HoldAsync((
            "UPDATE stock_alerts SET status = 'ordered' WHERE alert_id = @alert; SELECT alert_id FROM stock_alerts WHERE alert_id = @alert", new { alert })))
        {
            var pressed = Record.ExceptionAsync(press);
            await w.WaitBlockedAsync(1, pressed);
            if (otherFinishes) await other.CommitAsync(); else await other.RollbackAsync();
            late = await pressed;
        }

        Assert.Equal(otherFinishes ? (0, 0, 0m) : (1, 0, 0m), await w.OrderedAsync(supplier));
        Assert.Equal(otherFinishes ? "그 사이 이미 처리된 알림입니다. 목록을 새로 고친 뒤 확인해 주세요." : null, late?.Message);
        Assert.Equal("ordered", await AlertStatusAsync(w, w.T, item));
    }

    private sealed partial class World
    {
        private readonly List<MySqlConnection> _sides = new();

        /// <summary>쓰던 회사처럼 명세서 줄을 채운다. 줄이 몇 개뿐이면 DB 가 회사 전체의 줄을 훑으며 잠가, 상관없는 명세서끼리도 서로 기다린다.</summary>
        public async Task ManyLinesAsync()
        {
            var (filler, _) = await DeliveryAsync(null, null, await ItemAsync(), 1m, Main);
            await Db.ExecuteAsync("""
                INSERT INTO sales_delivery_items (delivery_item_id, delivery_id, tenant_id, item_id, warehouse_id, qty, unit_price, supply_amount, vat_amount)
                SELECT UUID(), d.delivery_id, d.tenant_id, d.item_id, d.warehouse_id, 1, 100, 100, 10
                  FROM sales_delivery_items d JOIN (SELECT 1 FROM information_schema.COLUMNS LIMIT 500) n WHERE d.delivery_id = @filler;
                ANALYZE TABLE sales_delivery_items;
                """, new { filler });
        }

        /// <summary>지금 잠금 등으로 오래 머무는 문장들.</summary>
        public Task<string?> WaitingSqlAsync() => Db.ExecuteScalarAsync<string?>("""
            SELECT GROUP_CONCAT(INFO SEPARATOR ' // ') FROM information_schema.PROCESSLIST
             WHERE DB = DATABASE() AND ID <> CONNECTION_ID() AND COMMAND <> 'Sleep' AND TIME_MS > 300
            """);

        /// <summary>다른 연결이 그 줄을 쥔다. 돌려준 거래를 끝내면 놓는다.</summary>
        public async Task<MySqlTransaction> HoldAsync((string Sql, object Arg) hold)
        {
            var side = await SideAsync();
            var tx = await side.BeginTransactionAsync();
            Assert.NotNull(await side.ExecuteScalarAsync<string?>(hold.Sql, hold.Arg, tx));
            return tx;
        }

        internal async Task<MySqlConnection> SideAsync()
        {
            var side = new MySqlConnection(_connString);
            await side.OpenAsync();
            _sides.Add(side);
            return side;
        }

        /// <summary>자기 연결을 가진 서비스로 할 일 하나를 준비한다(부르면 시작).</summary>
        public async Task<Func<Task>> WithSalesAsync(Func<SalesService, Task> act)
        {
            var service = new SalesService(NewUnitOfWork(), Tenant(), await SideAsync(), null!, Mock.Of<IAuditService>(), Mock.Of<IServiceProvider>());
            return () => act(service);
        }

        public async Task<Func<Task>> WithBomAsync(Func<BomService, Task> act)
        {
            var service = new BomService(await SideAsync(), Mock.Of<IEventPublisher>(), Mock.Of<IAuditService>());
            return () => act(service);
        }

        public async Task<Func<Task>> WithPurchaseAsync(Func<PurchaseService, Task> act)
        {
            var service = new PurchaseService(NewUnitOfWork(), Tenant(), await SideAsync(), Mock.Of<IAuditService>());
            return () => act(service);
        }

        public Task<Func<Task>> ConfirmLaterAsync(bool purchase, string doc) => purchase
            ? WithPurchaseAsync(p => p.ConfirmReceiptAsync(doc, new ConfirmReceiptRequest()))
            : WithSalesAsync(s => s.ConfirmDeliveryAsync(doc, new ConfirmDeliveryRequest()));

        public (string Sql, object Arg) HoldStock(string item) => (
            "SELECT stock_id FROM item_stock WHERE tenant_id = @T AND item_id = @Item AND warehouse_id = @Main FOR UPDATE", new { T, Item = item, Main });

        public static (string Sql, object Arg) HoldLine(bool purchase, string line) => (purchase
            ? "SELECT receipt_item_id FROM purchase_receipt_items WHERE receipt_item_id = @Line FOR UPDATE"
            : "SELECT delivery_item_id FROM sales_delivery_items WHERE delivery_item_id = @Line FOR UPDATE", new { Line = line });

        /// <summary>
        /// 줄 하나를 쥔 채 첫 일을 시작해 멈춘 것을 보고, 둘째 일을 시작해 멈춘 것을 본 뒤 놓는다. 둘 다 끝난 결과(오류 또는 null)를 돌려준다.
        /// </summary>
        public async Task<(Exception? First, Exception? Second)> OverlapAsync((string Sql, object Arg) hold, Func<Task> first, Func<Task> second)
        {
            var gate = await SideAsync();
            await using var tx = await gate.BeginTransactionAsync();
            Assert.NotNull(await gate.ExecuteScalarAsync<string?>(hold.Sql, hold.Arg, tx));
            var one = Record.ExceptionAsync(first);
            await WaitBlockedAsync(1, one);
            var two = Record.ExceptionAsync(second);
            await WaitBlockedAsync(2, two);
            await tx.CommitAsync();
            return (await one, await two);
        }

        /// <summary>이 DB 에서 0.3초 넘게 같은 문장에 머물고, 엔진이 「잠금 대기」라고 적은 연결이 그만큼 될 때까지 기다린다.</summary>
        public async Task WaitBlockedAsync(int count, Task<Exception?> work)
        {
            if (!await BlockedOrDoneAsync(count, work)) Assert.Fail($"겹치지 않고 먼저 끝났습니다: {(await work)?.ToString() ?? "성공"}");
        }

        /// <summary>위와 같이 기다리되 그 일이 먼저 끝나면 false.</summary>
        public async Task<bool> BlockedOrDoneAsync(int count, Task<Exception?> work)
        {
            for (var i = 0; i < 150; i++)
            {
                if (work.IsCompleted) return false;
                var slow = (await Db.QueryAsync<long>("""
                    SELECT ID FROM information_schema.PROCESSLIST
                     WHERE DB = DATABASE() AND ID <> CONNECTION_ID() AND COMMAND <> 'Sleep' AND TIME_MS > 300
                    """)).ToList();
                if (slow.Count >= count)
                {
                    // 20261231 — 오래 걸리는 것과 기다리는 것은 다르다. 엔진 상태에서 그 연결의 거래가 잠금에 멈췄는지 본다.
                    var status = (await Db.QueryFirstAsync<(string Type, string Name, string Status)>("SHOW ENGINE INNODB STATUS")).Status;
                    var waiting = status.Split("---TRANSACTION ").Skip(1).Where(b => b.Contains("\nLOCK WAIT ", StringComparison.Ordinal)).ToList();
                    if (slow.Count(id => waiting.Any(b => b.Contains($"MariaDB thread id {id},", StringComparison.Ordinal))) >= count) return true;
                }
                await Task.Delay(100);
            }

            Assert.Fail("15초 안에 잠금을 기다리는 상태가 되지 않았습니다.");
            return false;
        }

        public Task<(string DocId, string LineId)> DraftAsync(bool purchase, string item, decimal qty, string? order = null, string? orderLine = null)
            => purchase ? ReceiptAsync(item, qty, Main, order, orderLine) : DeliveryAsync(order, orderLine, item, qty, Main);

        /// <summary>전표에 같은 품목 줄을 하나 더 넣는다(머리 합도 늘린다).</summary>
        public Task AddLineAsync(bool purchase, string doc, string item, decimal qty, string orderLine)
            => Db.ExecuteAsync(purchase
                ? """
                  INSERT INTO purchase_receipt_items (receipt_item_id, receipt_id, tenant_id, po_item_id, item_id, warehouse_id, qty, unit_price, supply_amount, vat_amount)
                  VALUES (UUID(), @Doc, @T, @OrderLine, @Item, @Main, @Qty, 100, @Qty * 100, @Qty * 10);
                  UPDATE purchase_receipts SET total_amount = total_amount + @Qty * 100, vat_amount = vat_amount + @Qty * 10 WHERE receipt_id = @Doc;
                  """
                : """
                  INSERT INTO sales_delivery_items (delivery_item_id, delivery_id, tenant_id, order_item_id, item_id, warehouse_id, qty, unit_price, supply_amount, vat_amount)
                  VALUES (UUID(), @Doc, @T, @OrderLine, @Item, @Main, @Qty, 100, @Qty * 100, @Qty * 10);
                  UPDATE sales_deliveries SET total_amount = total_amount + @Qty * 100, vat_amount = vat_amount + @Qty * 10 WHERE delivery_id = @Doc;
                  """, new { Doc = doc, T, OrderLine = orderLine, Item = item, Main, Qty = qty });

        public Task<string?> DocStatusAsync(bool purchase, string doc) => purchase
            ? Db.ExecuteScalarAsync<string?>("SELECT status FROM purchase_receipts WHERE receipt_id = @Id", new { Id = doc })
            : DeliveryStatusAsync(doc);

        public Task<int> LedgerCountAsync(string doc)
            => Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM stock_ledger WHERE tenant_id = @T AND source_id = @Doc", new { T, Doc = doc });

        public Task<(decimal Received, string Status)> PurchaseOrderLineAsync(string poLine)
            => Db.QuerySingleAsync<(decimal, string)>("SELECT received_qty, item_status FROM purchase_order_items WHERE po_item_id = @Id", new { Id = poLine });

        /// <summary>확정된 전표 한 장의 줄 · 머리와 원장 · 창고 재고 · 분개 · 업체 잔액이 모두 같은 수량(단가 100 · 세금 10)인지 본다.</summary>
        public async Task AssertBooksAsync(bool purchase, string doc, string item, decimal qty, decimal stockBefore)
        {
            Assert.Equal("confirmed", await DocStatusAsync(purchase, doc));
            var (lines, total, vat) = await Db.QuerySingleAsync<(decimal, decimal, decimal)>(purchase
                ? "SELECT (SELECT SUM(qty) FROM purchase_receipt_items WHERE receipt_id = @Id), total_amount, vat_amount FROM purchase_receipts WHERE receipt_id = @Id"
                : "SELECT (SELECT SUM(qty) FROM sales_delivery_items WHERE delivery_id = @Id), total_amount, vat_amount FROM sales_deliveries WHERE delivery_id = @Id", new { Id = doc });
            Assert.Equal((qty, qty * 100m, qty * 10m), (lines, total, vat));

            var sign = purchase ? 1m : -1m;
            Assert.Equal((1L, sign * qty), await Db.QuerySingleAsync<(long, decimal)>(
                "SELECT COUNT(*), COALESCE(SUM(qty_in - qty_out), 0) FROM stock_ledger WHERE tenant_id = @T AND source_id = @Id", new { T, Id = doc }));
            Assert.Equal(stockBefore + sign * qty, await StockOfAsync(item, Main));
            Assert.Equal((qty * 110m, qty * 110m), await Db.QuerySingleAsync<(decimal, decimal)>("""
                SELECT COALESCE(SUM(l.debit_amount), 0), COALESCE(SUM(l.credit_amount), 0)
                  FROM journal_entries e JOIN journal_lines l ON l.entry_id = e.entry_id WHERE e.tenant_id = @T AND e.source_id = @Id
                """, new { T, Id = doc }));
            Assert.Equal(qty * 110m, await Db.ExecuteScalarAsync<decimal>(   // 결함 56 — 저장값은 공급가 + 부가세
                $"SELECT {(purchase ? "total_purchase" : "total_sales")} FROM partner_balance WHERE tenant_id = @T AND partner_id = @Partner", new { T, Partner }));
        }
    }
}
