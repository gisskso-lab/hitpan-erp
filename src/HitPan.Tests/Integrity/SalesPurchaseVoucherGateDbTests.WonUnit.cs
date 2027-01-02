using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Services;
using HitPan.Contracts;
using Xunit;

namespace HitPan.Tests.Integrity;

// 20261230 D9 2번 — 공급가 · 세금은 줄마다 원 단위, 나눠 돌려준 반품은 합이 원 거래와 같음, 회사가 고른 끝전 설정이 저장과 확정에 쓰임.
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Theory(DisplayName = "D9 2번 전표의 세금은 줄 세금의 합 — 공급가 15 · 25 · 35 → 2 + 3 + 4 = 9, 분개 차변 = 대변 = 84")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VoucherVat_IsSumOfLines(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(VoucherVat_IsSumOfLines));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var doc = await w.SaveAsync(purchase, item, (1m, 15m, 15m, 1.5m), (1m, 25m, 25m, 2.5m), (1m, 35m, 35m, 3.5m));
        Assert.Equal((75m, 9m, 75m, 9m), await w.MoneyAsync(purchase, false, doc));

        await (await w.ConfirmLaterAsync(purchase, doc))();
        Assert.Equal((75m, 9m, 75m, 9m), await w.MoneyAsync(purchase, false, doc));
        Assert.Equal((84m, 84m), await w.BookedAsync(doc));
    }

    [Theory(DisplayName = "D9 2번 소수 수량 1.5 × 333 = 499.5 — 공급가 500 · 세금 50 으로 저장되고 분개 550 = 550")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FractionSupply_IsRoundedToWon(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(FractionSupply_IsRoundedToWon));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var doc = await w.SaveAsync(purchase, item, (1.5m, 333m, 499.5m, 49.95m));
        Assert.Equal((500m, 50m, 500m, 50m), await w.MoneyAsync(purchase, false, doc));

        await (await w.ConfirmLaterAsync(purchase, doc))();
        Assert.Equal((550m, 550m), await w.BookedAsync(doc));
    }

    [Theory(DisplayName = "D9 2번 999 · 100 을 하나씩 세 번 돌려줌 — 33 · 33 · 34, 확정 차례를 뒤집어도 · 하나를 취소하고 다시 돌려줘도 합 100")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SplitReturn_LastTakesRemainder(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(SplitReturn_LastTakesRemainder));
        if (w is null) return;
        var (item, doc, line) = await w.TradedAsync(purchase, 3m, 333m, 999m, 100m);
        var made = new List<string>();
        for (var i = 0; i < 3; i++) made.Add(await w.ReturnOneAsync(purchase, doc, item, line, 333m));
        Assert.Equal(new[] { 33m, 33m, 34m }, await w.ReturnVatsAsync(purchase, made));

        // 매입은 확정 안 한 반품이 하나만 있을 수 있어 이미 하나씩 확정했다. 판매는 저장한 차례를 뒤집어 확정한다.
        if (!purchase) foreach (var id in Enumerable.Reverse(made)) await w.ConfirmReturnAsync(purchase, id);
        Assert.Equal(100m, (await w.ReturnVatsAsync(purchase, made)).Sum());
        foreach (var id in made)
        {
            var (supply, vat, _, _) = await w.MoneyAsync(purchase, true, id);
            Assert.Equal((supply + vat, supply + vat), await w.BookedAsync(id));   // 저장 · 확정 · 분개가 한 금액
        }

        if (purchase) await w.Purchase.CancelPurchaseReturnAsync(made[1], w.T, null);
        else await w.Sales.CancelSalesReturnAsync(made[1], w.T, null);
        made[1] = await w.ReturnOneAsync(purchase, doc, item, line, 333m);
        if (!purchase) await w.ConfirmReturnAsync(purchase, made[1]);
        Assert.Equal(100m, (await w.ReturnVatsAsync(purchase, made)).Sum());
    }

    [Theory(DisplayName = "D9 2번 단가 333.33 × 3 = 1,000 을 하나씩 돌려줌 — 공급가 333 · 333 · 334, 세금 33 · 33 · 34")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SplitReturn_SupplyAlsoAddsUp(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(SplitReturn_SupplyAlsoAddsUp));
        if (w is null) return;
        var (item, doc, line) = await w.TradedAsync(purchase, 3m, 333.33m, 1000m, 100m);
        var made = new List<string>();
        for (var i = 0; i < 3; i++) made.Add(await w.ReturnOneAsync(purchase, doc, item, line, 333.33m));

        Assert.Equal(new[] { 333m, 333m, 334m }, await w.ReturnSuppliesAsync(purchase, made));
        Assert.Equal(new[] { 33m, 33m, 34m }, await w.ReturnVatsAsync(purchase, made));
    }

    [Theory(DisplayName = "D9 2번 마지막 하나를 반값에 돌려줌 — 남은 금액을 몰아주지 않고 원래 비율로 셈함(공급가 167 · 세금 17)")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DiscountedLastReturn_UsesRatio(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(DiscountedLastReturn_UsesRatio));
        if (w is null) return;
        var (item, doc, line) = await w.TradedAsync(purchase, 3m, 333m, 999m, 100m);
        await w.ReturnOneAsync(purchase, doc, item, line, 333m);
        await w.ReturnOneAsync(purchase, doc, item, line, 333m);
        var last = await w.ReturnOneAsync(purchase, doc, item, line, 166.5m);
        Assert.Equal((167m, 17m, 167m, 17m), await w.MoneyAsync(purchase, true, last));
    }

    [Theory(DisplayName = "D9 2번 앞의 반품을 반값에 돌려줬으면 제값인 마지막 반품에 깎아 준 만큼을 몰아주지 않음 — 공급가 333 · 세금 33")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DiscountedFirstReturn_DoesNotPileOnLast(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(DiscountedFirstReturn_DoesNotPileOnLast));
        if (w is null) return;
        var (item, doc, line) = await w.TradedAsync(purchase, 3m, 333m, 999m, 100m);
        await w.ReturnOneAsync(purchase, doc, item, line, 166.5m);
        await w.ReturnOneAsync(purchase, doc, item, line, 333m);
        var last = await w.ReturnOneAsync(purchase, doc, item, line, 333m);   // 남은 것은 499 · 50
        Assert.Equal((333m, 33m, 333m, 33m), await w.MoneyAsync(purchase, true, last));
    }

    [Theory(DisplayName = "D9 2번 앞의 옛 반품 둘에 세금이 0으로 적혔으면 마지막 반품에 300을 몰아주지 않음 — 제 몫 100")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OldZeroVatReturns_DoNotPileOnLast(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(OldZeroVatReturns_DoNotPileOnLast));
        if (w is null) return;
        var (item, doc, line) = await w.TradedAsync(purchase, 3m, 1000m, 3000m, 300m);
        foreach (var _ in new[] { 1, 2 }) await w.SetReturnVatAsync(purchase, await w.ReturnOneAsync(purchase, doc, item, line, 1000m), 0m);
        var last = await w.ReturnOneAsync(purchase, doc, item, line, 1000m);
        Assert.Equal((1000m, 100m, 1000m, 100m), await w.MoneyAsync(purchase, true, last));
    }

    [Theory(DisplayName = "D9 2번 세금이 33 · 33 으로 적힌 반품 둘을 동시에 확정 — 앞의 33 과 더해 100(둘 다 34 를 가져가지 않음), 서로 물려 멈추지 않음")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TwoReturnConfirms_Overlap_VatAddsUp(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(TwoReturnConfirms_Overlap_VatAddsUp));
        if (w is null) return;
        var (item, doc, line) = await w.TradedAsync(purchase, 3m, 333m, 999m, 100m);
        var made = new List<string> { await w.ReturnOneAsync(purchase, doc, item, line, 333m) };
        if (!purchase) await w.ConfirmReturnAsync(purchase, made[0]);
        // 이 고침 전에 저장된 초안 둘의 꼴 — 둘 다 세금 33.
        made.Add(await w.ReturnOneAsync(purchase, doc, item, line, 333m, confirm: false));
        made.Add(await w.CopyReturnAsync(purchase, made[1]));

        // 창고 재고 줄을 쥐면 먼저 온 확정은 셈을 마치고 거기서 멈춘다. 뒤의 확정은 원 전표를 기다린다.
        var (first, second) = await w.OverlapAsync(w.HoldStock(item), await w.ConfirmReturnLaterAsync(purchase, made[1]), await w.ConfirmReturnLaterAsync(purchase, made[2]));

        Assert.Null(first);
        Assert.Null(second);
        Assert.Equal(100m, (await w.ReturnVatsAsync(purchase, made)).Sum());
    }

    [Theory(DisplayName = "D9 2번 남은 두 개를 하나씩 동시에 저장 — 세금 합 100, 번호도 서로 다름")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TwoReturnSaves_Overlap_VatAddsUp(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(TwoReturnSaves_Overlap_VatAddsUp));
        if (w is null) return;
        var (item, doc, line) = await w.TradedAsync(purchase, 3m, 333m, 999m, 100m);
        await w.ReturnOneAsync(purchase, doc, item, line, 333m);
        Task<Func<Task>> Save() => purchase
            ? w.WithPurchaseAsync(p => p.CreatePurchaseReturnAsync(w.PurchaseReturnOf(doc, item, 1m, 333m), w.T))
            : w.WithSalesAsync(s => s.CreateSalesReturnAsync(w.SalesReturnOf(doc, item, line, 1m, 333m), w.T));

        var (first, second) = await w.OverlapAsync(w.HoldDocument(purchase, doc), await Save(), await Save());

        Assert.Null(first);
        Assert.Null(second);
        var rows = (await w.Db.QueryAsync<(string No, decimal Vat)>(purchase
            ? "SELECT return_no, vat_amount FROM purchase_returns WHERE receipt_id = @Doc"
            : "SELECT return_no, vat_amount FROM sales_returns WHERE delivery_id = @Doc", new { Doc = doc })).ToList();
        Assert.Equal((3, 100m), (rows.Select(r => r.No).Distinct().Count(), rows.Sum(r => r.Vat)));
    }

    // ── 20261230 판정 10 — 적은 금액을 나눠 돌려줄 때의 끝전 ──────────────

    /// <summary>원 거래(단가 · 공급가 · 세금)와 하나씩 돌려주는 단가들, 그때마다 나와야 하는 공급가와 세금.</summary>
    public static IEnumerable<object[]> TinyReturns()
    {
        (string Price, string Supply, string Vat, string Returned, string Supplies, string Vats)[] cases =
        {
            ("5", "20", "2", "5 5 5 5", "5 5 5 5", "1 1 0 0"),
            ("4", "16", "2", "4 4 4 4", "4 4 4 4", "1 1 0 0"),
            ("0.5", "2", "0", "0.5 0.5 0.5 0.5", "1 1 0 0", "0 0 0 0"),
            ("15", "90", "9", "15 15 15 15 15 15", "15 15 15 15 15 15", "2 2 2 2 1 0"),
            ("15", "60", "6", "15 15 15 15", "15 15 15 15", "2 2 2 0"),
            ("5", "20", "2", "20 20 20 20", "20 20 20 20", "2 2 2 2"),        // 단가를 올려 돌려줌
            ("5", "20", "2", "6 6 6 6", "6 6 6 6", "1 1 0 0"),
            ("0.5", "2", "0", "1 1 1 0.5", "1 1 1 0", "0 0 0 0"),
            ("333", "999", "99.9", "333 333 333", "333 333 333", "33 33 33.9"),   // 세금이 소수인 옛 거래
        };
        foreach (var c in cases)
            foreach (var purchase in new[] { false, true })
                yield return new object[] { purchase, c.Price, c.Supply, c.Vat, c.Returned, c.Supplies, c.Vats };
    }

    [Theory(DisplayName = "판정 10 하나씩 나눠 돌려줌 — 남은 몫을 넘지 않고 0원 밑으로 안 내려가 모두 확정됨, 분개 차변 = 대변 = 그 반품의 공급가 + 세금")]
    [MemberData(nameof(TinyReturns))]
    public async Task TinySplitReturn(bool purchase, string price, string supply, string vat, string returned, string supplies, string vats)
    {
        await using var w = await World.OpenAsync(_fx, nameof(TinySplitReturn));
        if (w is null) return;
        var trade = await w.TradedAsync(purchase, Won(returned).Length, Won(price)[0], Won(supply)[0], Won(vat)[0]);
        var made = await w.ReturnEachAsync(purchase, trade, Won(returned));

        Assert.Equal(Won(supplies), await w.ReturnSuppliesAsync(purchase, made));
        Assert.Equal(Won(vats), await w.ReturnVatsAsync(purchase, made));
        foreach (var id in made)
        {
            var (s, v, lineSupply, lineVat) = await w.MoneyAsync(purchase, true, id);
            Assert.Equal((s, v), (lineSupply, lineVat));
            Assert.Equal((s + v, s + v), await w.BookedAsync(id));
            Assert.Equal(s + v == 0m ? 0L : 1L, await w.EntriesOfAsync(id));   // 0원 반품은 분개를 안 적는다
        }
    }

    private static decimal[] Won(string list)
        => list.Split(' ').Select(x => decimal.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();

    [Theory(DisplayName = "판정 10 앞의 옛 반품 셋이 세금을 이미 넘겨 적었으면(1 · 1 · 1, 원래 2) 마지막은 0 — 0원 밑으로 안 내려가 확정됨")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TinyReturn_AfterOldOvershoot_IsZero(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(TinyReturn_AfterOldOvershoot_IsZero));
        if (w is null) return;
        var trade = await w.TradedAsync(purchase, 4m, 5m, 20m, 2m);
        var made = await w.ReturnEachAsync(purchase, trade, 5m, 5m, 5m);
        foreach (var id in made) await w.SetReturnVatAsync(purchase, id, 1m);

        made.AddRange(await w.ReturnEachAsync(purchase, trade, 5m));
        Assert.Equal(new[] { 1m, 1m, 1m, 0m }, await w.ReturnVatsAsync(purchase, made));
        Assert.Equal((5m, 5m), await w.BookedAsync(made[3]));
    }

    [Fact(DisplayName = "판정 10 세금이 모두 1로 적힌 판매반품 초안 넷을 거꾸로 확정 — 뒤의 둘이 0이 되어 합 2")]
    public async Task TinyReturnDrafts_ConfirmedBackwards()
    {
        await using var w = await World.OpenAsync(_fx, nameof(TinyReturnDrafts_ConfirmedBackwards));
        if (w is null) return;
        var (item, doc, line) = await w.TradedAsync(false, 4m, 5m, 20m, 2m);
        var made = new List<string>();
        for (var i = 0; i < 4; i++) made.Add(await w.ReturnOneAsync(false, doc, item, line, 5m));
        foreach (var id in made) await w.SetReturnVatAsync(false, id, 1m);

        foreach (var id in Enumerable.Reverse(made)) await w.ConfirmReturnAsync(false, id);
        Assert.Equal(new[] { 1m, 1m, 0m, 0m }, await w.ReturnVatsAsync(false, made));
    }

    [Theory(DisplayName = "판정 10 세금 1이 남았는데 반품 둘을 동시에 확정(넷째는 안 돌려줌) — 하나만 1을 가져가 셋의 합 2")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TinyReturnConfirms_Overlap(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(TinyReturnConfirms_Overlap));
        if (w is null) return;
        var trade = await w.TradedAsync(purchase, 4m, 5m, 20m, 2m);
        var made = await w.ReturnEachAsync(purchase, trade, 5m);
        Assert.Equal(new[] { 1m }, await w.ReturnVatsAsync(purchase, made));
        made.Add(await w.ReturnOneAsync(purchase, trade.Doc, trade.Item, trade.Line, 5m, confirm: false));
        made.Add(purchase ? await w.CopyReturnAsync(purchase, made[1]) : await w.ReturnOneAsync(purchase, trade.Doc, trade.Item, trade.Line, 5m));
        foreach (var id in made.Skip(1)) await w.SetReturnVatAsync(purchase, id, 0m);

        var (first, second) = await w.OverlapAsync(w.HoldStock(trade.Item), await w.ConfirmReturnLaterAsync(purchase, made[1]), await w.ConfirmReturnLaterAsync(purchase, made[2]));

        Assert.Null(first);
        Assert.Null(second);
        Assert.Equal(2m, (await w.ReturnVatsAsync(purchase, made)).Sum());
    }

    [Theory(DisplayName = "판정 10 한 전표에 같은 것을 네 줄로 나눠 돌려줌 — 줄 세금 1 · 1 · 0 · 0, 머리 세금 2, 확정됨")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TinyReturn_FourLinesInOneVoucher(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(TinyReturn_FourLinesInOneVoucher));
        if (w is null) return;
        var (item, doc, line) = await w.TradedAsync(purchase, 4m, 5m, 20m, 2m);
        string id;
        if (purchase)
        {
            var body = w.PurchaseReturnOf(doc, item, 1m, 5m);
            for (var i = 0; i < 3; i++) body.Items.AddRange(w.PurchaseReturnOf(doc, item, 1m, 5m).Items);
            id = (await w.Purchase.CreatePurchaseReturnAsync(body, w.T)).ReturnId;
        }
        else
        {
            var body = w.SalesReturnOf(doc, item, line, 1m, 5m);
            for (var i = 0; i < 3; i++) body.Items.AddRange(w.SalesReturnOf(doc, item, line, 1m, 5m).Items);
            id = (await w.Sales.CreateSalesReturnAsync(body, w.T)).ReturnId;
        }

        Assert.Equal((20m, 2m, 20m, 2m), await w.MoneyAsync(purchase, true, id));
        await w.ConfirmReturnAsync(purchase, id);
        Assert.Equal((20m, 2m, 20m, 2m), await w.MoneyAsync(purchase, true, id));
        Assert.Equal(new[] { 0m, 0m, 1m, 1m }, await w.ReturnLineVatsAsync(purchase, id));
        Assert.Equal((22m, 22m), await w.BookedAsync(id));
    }

    [Theory(DisplayName = "판정 10 다 돌려준 뒤 첫째를 취소하고 다시 돌려줌 — 취소한 1을 다시 가져가 합 2, 0원 반품도 취소됨")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TinyReturn_CancelThenAgain(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(TinyReturn_CancelThenAgain));
        if (w is null) return;
        var trade = await w.TradedAsync(purchase, 4m, 5m, 20m, 2m);
        var made = await w.ReturnEachAsync(purchase, trade, 5m, 5m, 5m, 5m);
        await w.CancelReturnAsync(purchase, made[0]);
        made[0] = (await w.ReturnEachAsync(purchase, trade, 5m))[0];
        Assert.Equal(new[] { 1m, 1m, 0m, 0m }, await w.ReturnVatsAsync(purchase, made));

        var free = await w.ReturnEachAsync(purchase, await w.TradedAsync(purchase, 4m, 0.5m, 2m, 0m), 0.5m, 0.5m, 0.5m, 0.5m);
        Assert.Equal((0m, 0m, 0m, 0m), await w.MoneyAsync(purchase, true, free[3]));
        await w.CancelReturnAsync(purchase, free[3]);
        Assert.Equal("canceled", purchase ? await w.ReturnStatusAsync(free[3]) : await w.SalesReturnStatusAsync(free[3]));
        Assert.Equal(0L, await w.EntriesOfAsync(free[3]));
    }

    [Fact(DisplayName = "판정 10 같은 품목 두 줄을 판 거래 — 줄 번호가 있는 반품과 없는 반품이 섞이면 비율로만 셈해 세금 1 · 1 · 1 · 1, 모두 확정됨")]
    public async Task TinySalesReturn_LineIdsMixed()
    {
        await using var w = await World.OpenAsync(_fx, nameof(TinySalesReturn_LineIdsMixed));
        if (w is null) return;
        var (item, doc, lines) = await w.TwoLineTradeAsync(false);
        var made = new List<string>();
        foreach (var line in new[] { lines[0], null, lines[1], null })
        {
            made.Add((await w.Sales.CreateSalesReturnAsync(w.SalesReturnOf(doc, item, line!, 1m, 5m), w.T)).ReturnId);
            await w.ConfirmReturnAsync(false, made[^1]);
        }
        Assert.Equal(new[] { 1m, 1m, 1m, 1m }, await w.ReturnVatsAsync(false, made));   // 합이 원래(2)를 넘는 것은 받아들인 값
    }

    [Fact(DisplayName = "판정 10 같은 품목 두 줄을 산 거래 — 한 덩어리로 보아 세금 1 · 1 · 0 · 0")]
    public async Task TinyPurchaseReturn_TwoSourceLines()
    {
        await using var w = await World.OpenAsync(_fx, nameof(TinyPurchaseReturn_TwoSourceLines));
        if (w is null) return;
        var (item, doc, lines) = await w.TwoLineTradeAsync(true);
        var made = await w.ReturnEachAsync(true, (item, doc, lines[0]), 5m, 5m, 5m, 5m);
        Assert.Equal(new[] { 1m, 1m, 0m, 0m }, await w.ReturnVatsAsync(true, made));
    }

    [Theory(DisplayName = "판정 10 세금이 0인 반품 · 모두 0인 반품에도 마이너스 계산서가 나감 — −5 · 0 / 0 · 0")]
    [InlineData("5", 20, 2, -5)]
    [InlineData("0.5", 2, 0, 0)]
    public async Task TinyReturn_CreditNote(string price, int supply, int vat, int amount)
    {
        await using var w = await World.OpenAsync(_fx, nameof(TinyReturn_CreditNote));
        if (w is null) return;
        var p = Won(price)[0];
        var made = await w.ReturnEachAsync(false, await w.TradedAsync(false, 4m, p, supply, vat), p, p, p, p);
        var note = await w.IssueCreditNoteAsync(made[2]);
        Assert.Equal((amount, 0m), (note.AmountTotal, note.VatTotal));
        Assert.Equal(1L, await w.LiveCreditNotesAsync());
    }

    [Theory(DisplayName = "D9 2번 버림을 고른 회사 — 공급가 12,345 의 세금을 화면이 1,235 로 보내도 1,234 로 저장 · 확정 · 분개, 고르지 않은 회사는 1,235")]
    [InlineData(false, "truncate", 1234)]
    [InlineData(true, "truncate", 1234)]
    [InlineData(false, null, 1235)]
    [InlineData(true, null, 1235)]
    public async Task TenantRounding_IsUsed(bool purchase, string? mode, int vat)
    {
        await using var w = await World.OpenAsync(_fx, nameof(TenantRounding_IsUsed));
        if (w is null) return;
        if (mode is not null) await w.Settings.SaveVatRoundingAsync(w.T, mode);
        var item = await w.ItemAsync(stock: 100m);
        var doc = await w.SaveAsync(purchase, item, (1m, 12_345m, 12_345m, 1_235m));
        Assert.Equal((12_345m, vat, 12_345m, vat), await w.MoneyAsync(purchase, false, doc));

        await (await w.ConfirmLaterAsync(purchase, doc))();
        Assert.Equal((12_345m + vat, 12_345m + vat), await w.BookedAsync(doc));
    }

    [Fact(DisplayName = "D9 2번 이미 확정한 전표의 세금 123.45 — 설정을 바꿔도 저장된 값과 화면에 보이는 값이 그대로")]
    public async Task ConfirmedVoucher_KeepsOldVat()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConfirmedVoucher_KeepsOldVat));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (doc, _) = await w.DeliveryAsync(null, null, item, 1m, w.Main);
        await w.Db.ExecuteAsync("""
            UPDATE sales_deliveries SET total_amount = 1234.50, vat_amount = 123.45, status = 'confirmed' WHERE delivery_id = @D;
            UPDATE sales_delivery_items SET unit_price = 1234.5, supply_amount = 1234.50, vat_amount = 123.45 WHERE delivery_id = @D;
            """, new { D = doc });
        await w.Settings.SaveVatRoundingAsync(w.T, LineTax.Truncate);

        var detail = await w.Sales.GetDeliveryAsync(doc, w.T, canSeeReceivable: false);
        Assert.Equal((1234.5m, 123.45m, 1234.5m, 123.45m), await w.MoneyAsync(false, false, doc));
        var row = Assert.Single(detail!.Items);
        var shown = HitPan.Web.Models.DeliveryLineModel.FromDetail(new HitPan.Web.Models.DeliveryItemDto
        {
            ItemId = row.ItemId, Qty = row.Qty, UnitPrice = row.UnitPrice, Amount = row.Amount, VatAmount = row.VatAmount,
        }, 1, detail.Status);
        Assert.Equal((1234.5m, 123.45m), (shown.Amount, shown.VatAmount));
    }

    [Fact(DisplayName = "D9 2번 견적도 저장할 때 원 단위로 바로잡고(1,234.5 → 1,235), 수주로 바꿔도 같은 값")]
    public async Task Quotation_SaveNormalizesVat()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Quotation_SaveNormalizesVat));
        if (w is null) return;
        var item = await w.ItemAsync();
        var quote = await w.Quotations.CreateAsync(w.T, new CreateQuotationRequest
        {
            PartnerId = w.Partner, QuoteDate = Day,
            Items = { new QuotationItemDto { ItemId = item, Qty = 1m, UnitPrice = 12_345m, Amount = 12_345m, VatAmount = 1_234.5m } },
        });
        Assert.Equal((1_235m, 1_235m), await w.TaxAsync("quotations", "quotation_items", "quote_id", quote));

        await w.Db.ExecuteAsync("UPDATE quotations SET status = 'accepted' WHERE quote_id = @Id", new { Id = quote });
        await w.Quotations.ConvertToSalesOrderAsync(w.T, quote);
        var order = (await w.Db.ExecuteScalarAsync<string>("SELECT order_id FROM sales_orders WHERE quotation_id = @Id", new { Id = quote }))!;
        Assert.Equal((1_235m, 1_235m), await w.TaxAsync("sales_orders", "sales_order_items", "order_id", order));
    }

    [Fact(DisplayName = "D9 2번 끝전 설정 저장은 그 칸 하나만 바꿈 — 다른 설정 칸 · 다른 회사는 그대로, 줄이 없던 회사도 저장됨")]
    public async Task VatRounding_SaveTouchesOneColumn()
    {
        await using var w = await World.OpenAsync(_fx, nameof(VatRounding_SaveTouchesOneColumn));
        if (w is null) return;
        await using var other = (await World.OpenAsync(_fx, nameof(VatRounding_SaveTouchesOneColumn)))!;
        Assert.Equal(LineTax.Round, (await w.Settings.GetVatRoundingAsync(w.T)).VatRoundType);   // 저장된 적 없음

        await w.Db.ExecuteAsync("INSERT INTO tenant_settings (tenant_id, cooltime_enabled, cooltime_at, vat_round_type) VALUES (@T, 1, '18:30', 'floor')", new { w.T });
        await w.Db.ExecuteAsync("INSERT INTO tenant_settings (tenant_id) VALUES (@T)", new { other.T });
        Assert.Equal("floor", (await w.Settings.GetVatRoundingAsync(w.T)).VatRoundType);         // 옛 값은 그대로 읽힌다
        var (before, others) = (await w.SettingsRowAsync(), await other.SettingsRowAsync());

        await w.Settings.SaveVatRoundingAsync(w.T, LineTax.Truncate);

        var after = await w.SettingsRowAsync();
        Assert.Equal(new[] { "vat_round_type" }, before.Keys.Where(k => !Equals(before[k], after[k]) && k != "updated_at"));
        Assert.Equal(LineTax.Truncate, after["vat_round_type"]);
        Assert.Equal(others, await other.SettingsRowAsync());

        await using var fresh = (await World.OpenAsync(_fx, nameof(VatRounding_SaveTouchesOneColumn)))!;
        await fresh.Settings.SaveVatRoundingAsync(fresh.T, LineTax.Truncate);
        Assert.Equal(LineTax.Truncate, (await fresh.Settings.GetVatRoundingAsync(fresh.T)).VatRoundType);
    }

    private sealed partial class World
    {
        public SettingsService Settings => new(Db);
        public QuotationService Quotations => new(Db, Tenant());

        /// <summary>거래명세서나 매입을 제품 함수로 새로 저장한다.</summary>
        public async Task<string> SaveAsync(bool purchase, string item, params (decimal Qty, decimal Price, decimal Supply, decimal Vat)[] lines) => purchase
            ? await Purchase.CreateReceiptAsync(new CreateReceiptRequest
            {
                PartnerId = Partner, ReceiptDate = Day,
                Items = lines.Select(l => new CreateReceiptItemRequest { ItemId = item, Qty = l.Qty, UnitPrice = l.Price, SupplyAmount = l.Supply, VatAmount = l.Vat }).ToList(),
            })
            : (await Sales.CreateDeliveryAsync(new CreateDeliveryRequest
            {
                PartnerId = Partner, DeliveryDate = Day,
                Items = lines.Select(l => new CreateDeliveryItemRequest { ItemId = item, Qty = l.Qty, UnitPrice = l.Price, SupplyAmount = l.Supply, VatAmount = l.Vat }).ToList(),
            })).Id;

        /// <summary>한 줄짜리 확정된 거래. 창고에 100개를 둔다.</summary>
        public async Task<(string Item, string Doc, string Line)> TradedAsync(bool purchase, decimal qty, decimal price, decimal supply, decimal vat)
        {
            var item = await ItemAsync(stock: 100m);
            var (doc, line) = await DraftAsync(purchase, item, qty);
            await Db.ExecuteAsync(purchase
                ? """
                  UPDATE purchase_receipts SET total_amount = @Supply, vat_amount = @Vat, status = 'confirmed' WHERE receipt_id = @Doc;
                  UPDATE purchase_receipt_items SET unit_price = @Price, supply_amount = @Supply, vat_amount = @Vat WHERE receipt_id = @Doc;
                  """
                : """
                  UPDATE sales_deliveries SET total_amount = @Supply, vat_amount = @Vat, status = 'confirmed' WHERE delivery_id = @Doc;
                  UPDATE sales_delivery_items SET unit_price = @Price, supply_amount = @Supply, vat_amount = @Vat WHERE delivery_id = @Doc;
                  """, new { Doc = doc, Price = price, Supply = supply, Vat = vat });
            return (item, doc, line);
        }

        // 화면처럼 수량 × 단가와 그 10% 를 보낸다.
        public CreatePurchaseReturnRequest PurchaseReturnOf(string receipt, string item, decimal qty, decimal price)
        {
            var body = ReturnBody(receipt, (item, qty, Main));
            (body.Items[0].UnitPrice, body.Items[0].SupplyAmount, body.Items[0].VatAmount) = (price, qty * price, LineTax.VatOf(LineTax.SupplyOf(qty, price), null, null));
            return body;
        }

        public CreateSalesReturnRequest SalesReturnOf(string delivery, string item, string line, decimal qty, decimal price)
        {
            var body = SalesReturnBody(delivery, (item, line, qty, false));
            (body.Items[0].UnitPrice, body.Items[0].SupplyAmount, body.Items[0].VatAmount) = (price, qty * price, LineTax.VatOf(LineTax.SupplyOf(qty, price), null, null));
            return body;
        }

        /// <summary>하나를 돌려주는 반품을 저장한다. 매입은 확정 안 한 반품이 있으면 다음 반품을 못 만들므로 바로 확정한다.</summary>
        public async Task<string> ReturnOneAsync(bool purchase, string doc, string item, string line, decimal price, bool confirm = true)
        {
            if (!purchase) return (await Sales.CreateSalesReturnAsync(SalesReturnOf(doc, item, line, 1m, price), T)).ReturnId;
            var id = (await Purchase.CreatePurchaseReturnAsync(PurchaseReturnOf(doc, item, 1m, price), T)).ReturnId;
            if (confirm) await ConfirmReturnAsync(purchase, id);
            return id;
        }

        /// <summary>하나씩 저장하고 바로 확정하기를 단가마다 되풀이한다.</summary>
        public async Task<List<string>> ReturnEachAsync(bool purchase, (string Item, string Doc, string Line) trade, params decimal[] prices)
        {
            var made = new List<string>();
            foreach (var price in prices)
            {
                made.Add(await ReturnOneAsync(purchase, trade.Doc, trade.Item, trade.Line, price, confirm: false));
                await ConfirmReturnAsync(purchase, made[^1]);
            }
            return made;
        }

        /// <summary>같은 품목이 두 줄(각 5원 × 2, 공급가 10 · 세금 1)인 확정된 거래.</summary>
        public async Task<(string Item, string Doc, string[] Lines)> TwoLineTradeAsync(bool purchase)
        {
            var (item, doc, _) = await TradedAsync(purchase, 2m, 5m, 10m, 1m);
            await AddLineAsync(purchase, doc, item, 2m, null!);
            var (head, lines, key, lineKey) = purchase
                ? ("purchase_receipts", "purchase_receipt_items", "receipt_id", "receipt_item_id")
                : ("sales_deliveries", "sales_delivery_items", "delivery_id", "delivery_item_id");
            await Db.ExecuteAsync($"""
                UPDATE {lines} SET unit_price = 5, supply_amount = 10, vat_amount = 1 WHERE {key} = @Doc;
                UPDATE {head} SET total_amount = 20, vat_amount = 2 WHERE {key} = @Doc;
                """, new { Doc = doc });
            var ids = (await Db.QueryAsync<string>($"SELECT {lineKey} FROM {lines} WHERE {key} = @Doc", new { Doc = doc })).ToArray();
            Assert.Equal(2, ids.Length);
            return (item, doc, ids);
        }

        public Task CancelReturnAsync(bool purchase, string id)
            => purchase ? Purchase.CancelPurchaseReturnAsync(id, T, null) : Sales.CancelSalesReturnAsync(id, T, null);

        public Task<long> EntriesOfAsync(string doc)
            => Db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM journal_entries WHERE tenant_id = @T AND source_id = @Id", new { T, Id = doc });

        /// <summary>반품 한 장의 줄 세금(작은 것부터).</summary>
        public async Task<decimal[]> ReturnLineVatsAsync(bool purchase, string id) => (await Db.QueryAsync<decimal>(
            $"SELECT vat_amount FROM {(purchase ? "purchase_return_items" : "sales_return_items")} WHERE return_id = @Id ORDER BY vat_amount", new { Id = id })).ToArray();

        /// <summary>임시저장한 반품을 번호만 바꿔 하나 더 만든다. 제품 함수로 저장하면 남은 세금으로 바로잡히므로 옛 자료를 흉내 낼 때 쓴다.</summary>
        public async Task<string> CopyReturnAsync(bool purchase, string from)
        {
            var id = Guid.NewGuid().ToString();
            var (head, lines, lineId) = purchase ? ("purchase_returns", "purchase_return_items", "return_item_id") : ("sales_returns", "sales_return_items", "return_item_id");
            async Task CopyAsync(string table, string swap)
            {
                var names = (await Db.QueryAsync<string>("SELECT column_name FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = @T AND extra NOT LIKE '%GENERATED%'", new { T = table })).ToList();
                var values = names.Select(n => n == "return_id" ? "@Id" : n == swap ? "LEFT(UUID(), 18)" : $"`{n}`");
                await Db.ExecuteAsync($"INSERT INTO {table} ({string.Join(", ", names.Select(n => $"`{n}`"))}) SELECT {string.Join(", ", values)} FROM {table} WHERE return_id = @From", new { Id = id, From = from });
            }
            await CopyAsync(head, "return_no");
            await CopyAsync(lines, lineId);
            return id;
        }

        public Task ConfirmReturnAsync(bool purchase, string id)
            => purchase ? Purchase.ConfirmPurchaseReturnAsync(id, T, "u") : Sales.ConfirmSalesReturnAsync(id, T, "u");

        public Task<Func<Task>> ConfirmReturnLaterAsync(bool purchase, string id)
            => purchase ? WithPurchaseAsync(p => p.ConfirmPurchaseReturnAsync(id, T, "u")) : WithSalesAsync(s => s.ConfirmSalesReturnAsync(id, T, "u"));

        public (string Sql, object Arg) HoldDocument(bool purchase, string doc) => (purchase
            ? "SELECT receipt_id FROM purchase_receipts WHERE receipt_id = @Doc FOR UPDATE"
            : "SELECT delivery_id FROM sales_deliveries WHERE delivery_id = @Doc FOR UPDATE", new { Doc = doc });

        public Task SetReturnVatAsync(bool purchase, string id, decimal vat) => Db.ExecuteAsync(purchase
            ? "UPDATE purchase_returns SET vat_amount = @Vat WHERE return_id = @Id; UPDATE purchase_return_items SET vat_amount = @Vat WHERE return_id = @Id;"
            : "UPDATE sales_returns SET vat_amount = @Vat WHERE return_id = @Id; UPDATE sales_return_items SET vat_amount = @Vat WHERE return_id = @Id;", new { Id = id, Vat = vat });

        /// <summary>전표 머리의 공급가 · 세금과 줄의 합.</summary>
        public Task<(decimal Supply, decimal Vat, decimal LineSupply, decimal LineVat)> MoneyAsync(bool purchase, bool isReturn, string id)
        {
            var (head, lines, key) = (purchase, isReturn) switch
            {
                (true, true) => ("purchase_returns", "purchase_return_items", "return_id"),
                (false, true) => ("sales_returns", "sales_return_items", "return_id"),
                (true, false) => ("purchase_receipts", "purchase_receipt_items", "receipt_id"),
                _ => ("sales_deliveries", "sales_delivery_items", "delivery_id"),
            };
            return Db.QuerySingleAsync<(decimal, decimal, decimal, decimal)>($"""
                SELECT h.total_amount, h.vat_amount, (SELECT SUM(supply_amount) FROM {lines} WHERE {key} = @Id), (SELECT SUM(vat_amount) FROM {lines} WHERE {key} = @Id)
                  FROM {head} h WHERE h.{key} = @Id
                """, new { Id = id });
        }

        public async Task<decimal[]> ReturnVatsAsync(bool purchase, IEnumerable<string> ids)
        {
            var got = new List<decimal>();
            foreach (var id in ids) got.Add((await MoneyAsync(purchase, true, id)).LineVat);
            return got.ToArray();
        }

        public async Task<decimal[]> ReturnSuppliesAsync(bool purchase, IEnumerable<string> ids)
        {
            var got = new List<decimal>();
            foreach (var id in ids) got.Add((await MoneyAsync(purchase, true, id)).LineSupply);
            return got.ToArray();
        }

        /// <summary>그 전표로 생긴 분개의 차변 합과 대변 합.</summary>
        public Task<(decimal Debit, decimal Credit)> BookedAsync(string doc) => Db.QuerySingleAsync<(decimal, decimal)>("""
            SELECT COALESCE(SUM(l.debit_amount), 0), COALESCE(SUM(l.credit_amount), 0)
              FROM journal_entries e JOIN journal_lines l ON l.entry_id = e.entry_id WHERE e.tenant_id = @T AND e.source_id = @Id
            """, new { T, Id = doc });

        public async Task<IDictionary<string, object?>> SettingsRowAsync()
            => (IDictionary<string, object?>)(object)await Db.QuerySingleAsync("SELECT * FROM tenant_settings WHERE tenant_id = @T", new { T });
    }
}
