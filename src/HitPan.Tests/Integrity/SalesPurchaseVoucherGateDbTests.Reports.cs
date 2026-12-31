using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Report;
using HitPan.Application.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261230 결함 76 · 79 · 80 · 81 · 82 — 현황 · 순위 · 통계 · 대시보드가 확정한 전표만 세고, 순위와 통계는 반품을 빼는지.
/// 단가 100 · 세금 10. 기본 자료는 확정 100,000 + 저장만 2,000 + 확정 반품 10,000(그 밖에 저장만 한 반품 · 취소한 반품)이다.
/// </summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    private static readonly DateTime Nov1 = new(2026, 11, 1);
    private static readonly DateTime Nov30 = new(2026, 11, 30);

    // ── 결함 76 판매 ────────────────────────────────────────────────

    [Fact(DisplayName = "결함 76 판매현황_전유형_저장만한것_안셈 · 일반유형은_반품안뺌 — 100,000, 「반품포함」만 90,000")]
    public async Task SalesStatus_ConfirmedOnly()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesStatus_ConfirmedOnly));
        if (w is null) return;
        await w.SalesReportDataAsync();

        var bad = new List<string>();
        foreach (var view in new[] { "period", "partner", "item", "monthly", "partner-yearly", "employee", "new-partner", "total" })
        {
            var rows = await w.Report.GetSalesReportAsync(view, w.T, Nov1, Nov30);
            var (supply, vat) = view == "total" ? (90_000m, 9_000m) : (100_000m, 10_000m);
            Check(bad, view, rows, supply, vat, supply + vat);
            if (view != "total" && rows.Sum(r => r.Count) != 1) bad.Add($"{view} 건수 {rows.Sum(r => r.Count)}");
        }

        Check(bad, "return", await w.Report.GetSalesReportAsync("return", w.T, Nov1, Nov30), 10_000m, 1_000m, 11_000m);
        var quote = Assert.Single(await w.Report.GetSalesReportAsync("quote-vs-sales", w.T, Nov1, Nov30));
        if (quote.VatAmount != 100_000m) bad.Add($"quote-vs-sales 판매금액 {quote.VatAmount}");
        var price = Assert.Single(await w.Report.GetSalesReportAsync("price-change", w.T, Nov1, Nov30));
        if (price.VatAmount != 100m) bad.Add($"price-change 최고단가 {price.VatAmount}");
        Assert.True(bad.Count == 0, string.Join(" / ", bad));
    }

    [Fact(DisplayName = "결함 76 새 업체 — 저장만 한 옛 전표는 「앞에 거래가 있었다」로 안 본다")]
    public async Task NewPartner_IgnoresDraftBefore()
    {
        await using var w = await World.OpenAsync(_fx, nameof(NewPartner_IgnoresDraftBefore));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        await w.SaleAtAsync(item, 10m, Day, confirm: true);
        await w.SaleAtAsync(item, 5m, new DateTime(2026, 9, 1), confirm: false);
        Assert.Equal(1_000m, Assert.Single(await w.Report.GetSalesReportAsync("new-partner", w.T, Nov1, Nov30)).SupplyAmount);
    }

    [Fact(DisplayName = "결함 76 판매순위_통계_반품뺌 — 다섯 순위 · 네 통계 모두 90,000 / 9,000 / 99,000, 한 사람은 한 줄")]
    public async Task SalesRanking_Statistics_NetOfReturns()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesRanking_Statistics_NetOfReturns));
        if (w is null) return;
        await w.SalesReportDataAsync();

        var bad = new List<string>();
        foreach (var view in new[] { "partner", "item", "period", "region", "employee" })
        {
            var rows = await w.Report.GetSalesRankingAsync(view, w.T, Nov1, Nov30);
            Check(bad, "순위 " + view, rows, 90_000m, 9_000m, 99_000m);
            if (rows.Count != 1) bad.Add($"순위 {view} {rows.Count}줄");
            if (rows.Sum(r => r.Count) != 0) bad.Add($"순위 {view} 건수 {rows.Sum(r => r.Count)}");   // 판매 1 − 반품 1
            if (view == "item" && rows.Sum(r => r.Qty) != 900m) bad.Add($"순위 item 수량 {rows.Sum(r => r.Qty)}");
        }

        foreach (var view in new[] { "item-monthly", "partner-monthly", "employee-monthly", "region-monthly" })
        {
            var rows = await w.Report.GetSalesStatisticsAsync(view, w.T, Nov1, Nov30);
            Check(bad, "통계 " + view, rows, 90_000m, 9_000m, 99_000m);
            if (rows.Count != 1) bad.Add($"통계 {view} {rows.Count}줄");
            if (rows.Sum(r => r.Qty) != 900m) bad.Add($"통계 {view} 수량 {rows.Sum(r => r.Qty)}");
        }

        Assert.True(bad.Count == 0, string.Join(" / ", bad));
    }

    [Fact(DisplayName = "결함 76 판매통계 전년 견줌 — 두 해 각각 반품을 뺀다(90,000 · 45,000 · 증감 45,000)")]
    public async Task SalesYearOnYear_BothSidesNet()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesYearOnYear_BothSidesNet));
        if (w is null) return;
        var item = await w.SalesReportDataAsync();
        var last = Day.AddYears(-1);
        var (old, line) = await w.SaleAtAsync(item, 500m, last, confirm: true);
        await w.SaleAtAsync(item, 7m, last, confirm: false);
        await w.SalesReturnAtAsync(old, item, line, 50m, last);

        var bad = new List<string>();
        foreach (var view in new[] { "item-yoy", "partner-yoy", "employee-yoy", "region-yoy" })
            Check(bad, view, await w.Report.GetSalesStatisticsAsync(view, w.T, Nov1, Nov30), 90_000m, 45_000m, 45_000m);
        Assert.True(bad.Count == 0, string.Join(" / ", bad));
    }

    [Fact(DisplayName = "결함 76 순위 — 이름이 같은 두 업체는 두 줄 그대로, 다 돌려받은 업체는 0원으로 보인다")]
    public async Task SalesRanking_SameName_And_FullyReturned()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesRanking_SameName_And_FullyReturned));
        if (w is null) return;
        var item = await w.SalesReportDataAsync();
        var other = await w.OtherPartnerAsync();
        await w.Db.ExecuteAsync("UPDATE partners SET partner_name = '시험 거래처' WHERE partner_id = @other", new { other });
        var (d, line) = await w.SaleAtAsync(item, 10m, Day, confirm: true);
        await w.SalesReturnAtAsync(d, item, line, 10m, Day);
        await w.Db.ExecuteAsync("UPDATE sales_deliveries SET partner_id = @other WHERE delivery_id = @d; UPDATE sales_returns SET partner_id = @other WHERE delivery_id = @d", new { other, d });

        Assert.Equal(new[] { 90_000m, 0m }, (await w.Report.GetSalesRankingAsync("partner", w.T, Nov1, Nov30)).Select(r => r.SupplyAmount));
        Assert.Equal(new[] { 90_000m, 0m }, (await w.Report.GetSalesStatisticsAsync("partner-yoy", w.T, Nov1, Nov30)).Select(r => r.SupplyAmount));
    }

    [Fact(DisplayName = "결함 76 판매수익성(닫힌 기능) — 다섯 유형 모두 확정만 100,000")]
    public async Task SalesProfitability_ConfirmedOnly()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesProfitability_ConfirmedOnly));
        if (w is null) return;
        await w.SalesReportDataAsync();
        foreach (var view in new[] { "partner", "item", "period", "region", "employee" })
            Assert.Equal((view, 100_000m), (view, (await w.Report.GetSalesProfitabilityAsync(view, w.T, Nov1, Nov30)).Sum(r => r.Revenue)));
    }

    // ── 결함 76 매입 ────────────────────────────────────────────────

    [Fact(DisplayName = "결함 76 매입현황_순위_통계_저장만한것_안셈 · 매입사원별_반품뺌 — 모두 90,000 / 9,000 / 99,000")]
    public async Task PurchaseReports_ConfirmedOnly_NetOfReturns()
    {
        await using var w = await World.OpenAsync(_fx, nameof(PurchaseReports_ConfirmedOnly_NetOfReturns));
        if (w is null) return;
        await w.PurchaseReportDataAsync(Day, 1_000m, 100m);
        await w.PurchaseReportDataAsync(Day.AddYears(-1), 500m, 50m);

        var bad = new List<string>();
        foreach (var view in new[] { "period", "partner", "item", "monthly", "partner-yearly", "employee" })
            Check(bad, "현황 " + view, await w.Report.GetPurchaseReportAsync(view, w.T, Nov1, Nov30), 90_000m, 9_000m, 99_000m);
        foreach (var view in new[] { "partner", "item", "period", "region", "employee" })
            Check(bad, "순위 " + view, await w.Report.GetPurchaseRankingAsync(view, w.T, Nov1, Nov30), 90_000m, 9_000m, 99_000m);
        foreach (var view in new[] { "item-monthly", "partner-monthly", "employee-monthly", "region-monthly" })
            Check(bad, "통계 " + view, await w.Report.GetPurchaseStatisticsAsync(view, w.T, Nov1, Nov30), 90_000m, 9_000m, 99_000m);
        foreach (var view in new[] { "item-yoy", "partner-yoy", "employee-yoy", "region-yoy" })
            Check(bad, "통계 " + view, await w.Report.GetPurchaseStatisticsAsync(view, w.T, Nov1, Nov30), 90_000m, 45_000m, 45_000m);

        var price = Assert.Single(await w.Report.GetPurchaseReportAsync("price", w.T, Nov1, Nov30));
        if (price.VatAmount != 100m || price.Count != 1) bad.Add($"단가변동 최고 {price.VatAmount} 건수 {price.Count}");
        var person = await w.Report.GetPurchaseReportAsync("employee", w.T, Nov1, Nov30);
        if (person.Count != 1 || person[0].Label != "김사원" || person[0].Qty != 900m) bad.Add("사원별 " + string.Join(",", person.Select(p => $"{p.Label} {p.Qty}")));
        Assert.True(bad.Count == 0, string.Join(" / ", bad));
    }

    // ── 결함 76 대시보드 ────────────────────────────────────────────

    [Fact(DisplayName = "결함 76 대시보드 판매 — 오늘 · 이번 달 · 추이 · 상위 업체가 저장만 한 것을 안 세고 반품을 뺀다(9,900)")]
    public async Task Dashboard_Sales_NetOfReturns()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Dashboard_Sales_NetOfReturns));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (d, line) = await w.SaleAtAsync(item, 100m, DateTime.Today, confirm: true);
        await w.SaleAtAsync(item, 20m, DateTime.Today, confirm: false);
        await w.SalesReturnAtAsync(d, item, line, 10m, DateTime.Today);
        await w.SalesReturnAtAsync(d, item, line, 3m, DateTime.Today, confirm: false);

        var board = await w.DashboardAsync();
        Assert.Equal((9_900m, 9_900m), (board.TodaySales, board.MonthSales));
        Assert.Equal(9_900m, board.MonthlyTrend[^1].SalesAmount);
        Assert.Equal(0m, board.MonthlyTrend[^2].SalesAmount);
        var top = Assert.Single(board.TopPartners);
        Assert.Equal((9_900m, "시험 거래처"), (top.TotalAmount, top.PartnerName));
        var today = await w.Report.GetSalesReportAsync(HitPan.Web.Services.ReturnNotes.DashboardSalesView, w.T, DateTime.Today, DateTime.Today);
        Assert.Equal(board.TodaySales, today.Sum(r => r.TotalAmount));   // 카드를 누르면 가는 화면과 같은 값

        // 화면이 말하는 「반품 뺌 / 안 뺌」이 서버 금액과 맞는지
        foreach (var view in new[] { "period", "monthly", "item", "partner", "employee", "total" })
        {
            var sum = (await w.Report.GetSalesReportAsync(view, w.T, DateTime.Today, DateTime.Today)).Sum(r => r.TotalAmount);
            Assert.Equal((view, HitPan.Web.Services.ReturnNotes.ForSales(view) == HitPan.Web.Services.ReturnNotes.Net ? 9_900m : 11_000m), (view, sum));
        }
    }

    // ── 결함 79 매입매출장 줄 순서 ──────────────────────────────────

    [Fact(DisplayName = "결함 79 같은날_줄순서_고정 — 구분 · 전표번호 차례, 열 번 읽어 같음")]
    public async Task Ledger_SameDay_StableOrder()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Ledger_SameDay_StableOrder));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        foreach (var no in new[] { "명-9", "명-1", "명-5" })
        {
            var (d, line) = await w.SaleAtAsync(item, 5m, Day, confirm: true);
            await w.Db.ExecuteAsync("UPDATE sales_deliveries SET delivery_no = @no WHERE delivery_id = @d", new { no, d });
            if (no == "명-9") await w.SalesReturnAtAsync(d, item, line, 1m, Day);
        }
        foreach (var no in new[] { "매-8", "매-2" })
        {
            var (r, _) = await w.ReceiptAsync(item, 5m, w.Main);
            await w.Db.ExecuteAsync("UPDATE purchase_receipts SET receipt_no = @no, status = 'confirmed' WHERE receipt_id = @r", new { no, r });
        }

        async Task<string[]> ReadAsync() => (await w.Finance.GetPurchaseSalesLedgerAsync(w.T, Nov1, Nov30)).Select(x => $"{x.DocType} {x.DocNo}").ToArray();
        var first = await ReadAsync();
        Assert.Equal(new[] { "매입 매-2", "매입 매-8", "매출 명-1", "매출 명-5", "매출 명-9" }, first.Take(5));
        Assert.StartsWith("매출반품", first[5]);
        for (var i = 0; i < 9; i++) Assert.Equal(first, await ReadAsync());
    }

    // ── 업체 이름은 우리 회사 업체에서만 ────────────────────────────

    [Fact(DisplayName = "이미 저장돼 있던 잘못된 업체의 전표 — 매입매출장 · 대시보드 · 조립 자재의 공급처에 이름이 안 나오고 줄 수와 금액은 그대로")]
    public async Task Books_UnlistedPartner_NoName()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Books_UnlistedPartner_NoName));
        if (w is null) return;
        var bad = await w.UnlistedPartnerAsync(OtherWh);
        var item = await w.ItemAsync(stock: 100m);
        foreach (var (partner, qty) in new[] { (w.Partner, 5m), (bad, 3m) })
        {
            var (d, _) = await w.SaleAtAsync(item, qty, DateTime.Today, confirm: true);
            var (r, _) = await w.ReceiptAsync(item, qty, w.Main);
            await w.Db.ExecuteAsync("""
                UPDATE sales_deliveries SET partner_id = @partner WHERE delivery_id = @d;
                UPDATE purchase_receipts SET partner_id = @partner, status = 'confirmed', receipt_date = @Today WHERE receipt_id = @r;
                """, new { partner, d, r, DateTime.Today });
        }
        var bom = await w.Bom.CreateAsync(World.BomBody(await w.ItemAsync(), (item, 1m)), w.T);
        await w.Db.ExecuteAsync("UPDATE items SET auto_order_partner_id = @bad WHERE item_id = @item", new { bad, item });

        (string, decimal, string?)[] Expected(string sale, string buy) =>
            [(sale, 330m, null), (sale, 550m, "시험 거래처"), (buy, 330m, null), (buy, 550m, "시험 거래처")];
        static string? Name(string? name) => string.IsNullOrEmpty(name) ? null : name;
        var wrong = new List<string>();
        void Same<TValue>(string what, IEnumerable<TValue> want, IEnumerable<TValue> got)
        {
            var (a, b) = (string.Join(", ", want.OrderBy(x => $"{x}")), string.Join(", ", got.OrderBy(x => $"{x}")));
            if (a != b) wrong.Add($"{what}: {b}");
        }

        Same("매입매출장", Expected("매출", "매입"), (await w.Finance.GetPurchaseSalesLedgerAsync(w.T, null, null)).Select(r => (r.DocType, decimal.Round(r.TotalAmount), Name(r.PartnerName))));
        var board = await w.DashboardAsync();
        Same("최근 거래", Expected("판매", "매입"), board.RecentTransactions.Select(r => (r.DocType, decimal.Round(r.Amount), Name(r.PartnerName))));
        Same("상위 업체", new[] { (550m, "시험 거래처") }, board.TopPartners.Select(r => (decimal.Round(r.TotalAmount), r.PartnerName)));
        Same("공급처", new[] { "없음" }, (await w.Bom.CheckAssembleAsync(bom, 1m, w.T)).Materials.Select(m => Name(m.AutoOrderPartnerName) ?? "없음"));
        Assert.True(wrong.Count == 0, string.Join(" / ", wrong));
    }

    [Fact(DisplayName = "계산서 발행이력 — 업체 이름과 거래명세서를 같은 회사에서만 읽음. 보통 계산서와 마이너스 계산서는 그대로")]
    public async Task InvoiceList_OwnCompanyOnly()
    {
        await using var w = await World.OpenAsync(_fx, nameof(InvoiceList_OwnCompanyOnly));
        if (w is null) return;
        var (delivery, ret) = await w.ReturnedAsync(10m, 2m);
        await w.IssueInvoiceAsync(delivery);
        await w.IssueCreditNoteAsync(ret);
        var (_, noName, _) = await w.SoldAsync(3m);
        var (_, notOurs, _) = await w.SoldAsync(4m);
        var (first, second) = ((await w.IssueInvoiceAsync(noName)).InvoiceId, (await w.IssueInvoiceAsync(notOurs)).InvoiceId);
        async Task<List<(string Id, decimal Amount, decimal Vat, string Name)>> ReadAsync() => (await w.Tax.ListAsync(w.T, null, null, null))
            .Select(r => (r.InvoiceId, r.AmountTotal, r.VatTotal, r.PartnerName)).OrderBy(r => r.InvoiceId, StringComparer.Ordinal).ToList();
        var before = await ReadAsync();
        Assert.Equal((4, 1, "시험 거래처"), (before.Count, before.Count(r => r.Amount < 0m), Assert.Single(before.Select(r => r.Name).Distinct())));

        await w.Db.ExecuteAsync("""
            UPDATE sales_deliveries SET partner_id = @bad WHERE delivery_id = @noName;
            UPDATE sales_deliveries SET tenant_id = UUID() WHERE delivery_id = @notOurs;
            """, new { bad = await w.UnlistedPartnerAsync(OtherWh), noName, notOurs });

        Assert.Equal(before.Where(r => r.Id != second).Select(r => r.Id == first ? r with { Name = "" } : r), await ReadAsync());
    }

    // ── 결함 80 발주 ────────────────────────────────────────────────

    [Fact(DisplayName = "결함 80 발주예상량_저장한발주_뺌 — 모자란 7에서 저장한 발주 5를 빼 2, 다 시킨 상품은 안 나옴, 더 받은 발주는 0으로")]
    public async Task Forecast_CountsDraftOrders()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Forecast_CountsDraftOrders));
        if (w is null) return;
        var ma = await w.SafeItemAsync("상품마", 10m, 3m);
        await w.PoAsync(ma, 5m, "draft", Day, null);
        var ra = await w.SafeItemAsync("상품라", 10m, 0m);
        await w.PoAsync(ra, 10m, "draft", Day, null);
        var ba = await w.SafeItemAsync("상품바", 10m, 8m);
        await w.PoAsync(ba, 5m, "partial", Day, null, received: 8m);
        var sa = await w.SafeItemAsync("상품사", 10m, 0m);
        await w.PoAsync(sa, 10m, "cancelled", Day, null);

        var rows = await w.Report.GetPurchaseOrderReportAsync("forecast", w.T, Nov1, Nov30);
        Assert.Equal("상품마 2 5 | 상품바 2 0 | 상품사 10 0",
            string.Join(" | ", rows.OrderBy(r => r.Label).Select(r => $"{r.Label} {r.Qty:0} {r.TotalAmount:0}")));
    }

    [Fact(DisplayName = "결함 80 납기별합_기간별합_같음 — 기간은 발주일로 거르고 묶기만 납기일로")]
    public async Task PoByDelivery_SamePeriodTotal()
    {
        await using var w = await World.OpenAsync(_fx, nameof(PoByDelivery_SamePeriodTotal));
        if (w is null) return;
        var item = await w.ItemAsync();
        await w.PoAsync(item, 1_000m, "draft", Day, new DateTime(2026, 12, 20));                      // 납기는 기간 밖
        await w.PoAsync(item, 420m, "ordered", Day, null);                                            // 납기 없음
        await w.PoAsync(item, 77m, "ordered", new DateTime(2026, 9, 1), Day);                         // 발주일이 기간 밖
        await w.PoAsync(item, 55m, "ordered", new DateTime(2026, 9, 1), null);

        var byDay = await w.Report.GetPurchaseOrderReportAsync("period", w.T, Nov1, Nov30);
        var byDue = await w.Report.GetPurchaseOrderReportAsync("delivery", w.T, Nov1, Nov30);
        Assert.Equal((142_000m, 142_000m), (byDay.Sum(r => r.SupplyAmount), byDue.Sum(r => r.SupplyAmount)));
        Assert.Equal(new[] { "2026-12-20", "미지정" }, byDue.Select(r => r.Label).OrderBy(x => x, StringComparer.Ordinal));
    }

    [Fact(DisplayName = "결함 80 수주납기별합_기간별합_같음")]
    public async Task SoByDelivery_SamePeriodTotal()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SoByDelivery_SamePeriodTotal));
        if (w is null) return;
        var item = await w.ItemAsync();
        await w.OrderAtAsync(item, 30m, Day, new DateTime(2026, 12, 20));
        await w.OrderAtAsync(item, 12m, Day, null);
        await w.OrderAtAsync(item, 7m, new DateTime(2026, 9, 1), Day);

        var byDay = await w.Report.GetSalesOrderReportAsync("period", w.T, Nov1, Nov30);
        var byDue = await w.Report.GetSalesOrderReportAsync("delivery", w.T, Nov1, Nov30);
        Assert.Equal((4_200m, 4_200m), (byDay.Sum(r => r.SupplyAmount), byDue.Sum(r => r.SupplyAmount)));
    }

    // ── 결함 81 수주 ────────────────────────────────────────────────

    [Fact(DisplayName = "결함 81 수주현황_자동수주_안셈 · 수주현황합_수주목록합_같음 — 여섯 유형 모두 손으로 넣은 1건만")]
    public async Task SalesOrderStatus_SkipsAutoOrders()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesOrderStatus_SkipsAutoOrders));
        if (w is null) return;
        var item = await w.ItemAsync();
        await w.OrderAsync(item, 10m);
        var (auto, line) = await w.OrderAsync(item, 40m, auto: true);
        await w.Db.ExecuteAsync("UPDATE sales_order_items SET delivered_qty = 0, unit_price = 900 WHERE order_item_id = @line", new { line });

        foreach (var view in new[] { "period", "partner", "item", "delivery", "backorder" })
        {
            var rows = await w.Report.GetSalesOrderReportAsync(view, w.T, Nov1, Nov30);
            Assert.Equal((view, 1, 1_000m), (view, rows.Sum(r => r.Count), rows.Sum(r => r.SupplyAmount)));
        }
        var price = Assert.Single(await w.Report.GetSalesOrderReportAsync("price", w.T, Nov1, Nov30));
        Assert.Equal((1, 100m), (price.Count, price.VatAmount));

        var list = await w.Db.ExecuteScalarAsync<decimal>("SELECT SUM(total_amount) FROM sales_orders WHERE tenant_id = @T AND is_deleted = 0 AND is_auto = 0", new { w.T });
        Assert.Equal(list, (await w.Report.GetSalesOrderReportAsync("period", w.T, Nov1, Nov30)).Sum(r => r.SupplyAmount));
        Assert.NotNull(auto);
    }

    // ── 결함 82 전환률 ──────────────────────────────────────────────

    [Fact(DisplayName = "결함 82 전환률_100 · 견적0이면_0 · 저장만한판매_안셈 · 소수 첫째 자리(33.3)")]
    public async Task QuoteConversionRate()
    {
        await using var w = await World.OpenAsync(_fx, nameof(QuoteConversionRate));
        if (w is null) return;
        async Task<ReportRow> RowAsync() => Assert.Single(await w.Report.GetSalesReportAsync("quote-vs-sales", w.T, Nov1, Nov30));
        var item = await w.ItemAsync(stock: 5_000m);
        await w.SaleAtAsync(item, 1_000m, Day, confirm: true);
        await w.SaleAtAsync(item, 500m, Day, confirm: false);
        Assert.Equal(0m, (await RowAsync()).TotalAmount);                 // 견적이 없음
        await w.QuoteAsync(100_000m);
        Assert.Equal(100m, (await RowAsync()).TotalAmount);
        await w.QuoteAsync(200_000m);
        Assert.Equal(33.3m, (await RowAsync()).TotalAmount);
    }

    private static void Check(List<string> bad, string what, IEnumerable<ReportRow> rows, decimal supply, decimal vat, decimal total)
    {
        var got = (rows.Sum(r => r.SupplyAmount), rows.Sum(r => r.VatAmount), rows.Sum(r => r.TotalAmount));
        if (got != (supply, vat, total)) bad.Add($"{what} {got.Item1:0}/{got.Item2:0}/{got.Item3:0}");
    }

    private sealed partial class World
    {
        public ReportService Report => new(Db);

        /// <summary>확정 1,000개 + 저장만 20개(단가 999) + 확정 반품 100개 + 저장만 한 반품 30개 + 취소한 반품 40개. 전표는 모두 「김사원」이 썼다.</summary>
        public async Task<string> SalesReportDataAsync()
        {
            await EmployeeAsync();
            var item = await ItemAsync(stock: 5_000m);
            var (d, line) = await SaleAtAsync(item, 1_000m, Day, confirm: true);
            // 담당 사원으로 잇는 판매와 쓴 사람으로 잇는 반품이 한 사람으로 모이는지 본다
            await Db.ExecuteAsync("UPDATE sales_deliveries SET employee_id = (SELECT employee_id FROM employees WHERE tenant_id = @T) WHERE delivery_id = @d", new { T, d });
            var (_, draftLine) = await SaleAtAsync(item, 20m, Day, confirm: false);
            await Db.ExecuteAsync("UPDATE sales_delivery_items SET unit_price = 999 WHERE delivery_item_id = @draftLine", new { draftLine });
            await SalesReturnAtAsync(d, item, line, 100m, Day);
            await SalesReturnAtAsync(d, item, line, 30m, Day, confirm: false);
            await Sales.CancelSalesReturnAsync(await SalesReturnAtAsync(d, item, line, 40m, Day), T, "u");
            // 계산서까지 발행한 거래명세서도 확정이다 — 현황에서 빠지면 안 된다
            await Db.ExecuteAsync("UPDATE sales_deliveries SET status = 'invoiced' WHERE delivery_id = @d", new { d });
            return item;
        }

        public async Task PurchaseReportDataAsync(DateTime day, decimal qty, decimal returned)
        {
            await EmployeeAsync();
            var item = await ItemAsync();
            var (ok, _) = await ReceiptAsync(item, qty, Main);
            await Purchase.ConfirmReceiptAsync(ok, new HitPan.Application.DTOs.Purchase.ConfirmReceiptRequest());
            var (draft, draftLine) = await ReceiptAsync(item, 20m, Main);
            await Db.ExecuteAsync("UPDATE purchase_receipt_items SET unit_price = 999 WHERE receipt_item_id = @draftLine", new { draftLine });
            var back = await CreateReturnAsync(ok, (item, returned, Main));
            await Purchase.ConfirmPurchaseReturnAsync(back, T, "u");
            var draftBack = await CreateReturnAsync(ok, (item, 3m, Main));
            await Db.ExecuteAsync("""
                UPDATE purchase_receipts SET receipt_date = @day, created_by = 'gate-user' WHERE receipt_id IN (@ok, @draft);
                UPDATE purchase_returns SET return_date = @day, created_by = 'gate-user' WHERE return_id IN (@back, @draftBack);
                """, new { day, ok, draft, back, draftBack });
        }

        public Task EmployeeAsync() => Db.ExecuteAsync("""
            INSERT INTO employees (employee_id, tenant_id, emp_no, emp_name, emp_type, join_date, is_active, user_id, created_at, updated_at)
            SELECT UUID(), @T, 'E1', '김사원', 'regular', '2020-01-01', 1, 'gate-user', NOW(6), NOW(6) FROM DUAL
             WHERE NOT EXISTS (SELECT 1 FROM employees WHERE tenant_id = @T)
            """, new { T });

        public async Task<(string DeliveryId, string LineId)> SaleAtAsync(string item, decimal qty, DateTime day, bool confirm)
        {
            var (d, line) = await DeliveryAsync(null, null, item, qty, Main);
            if (confirm) await ConfirmDeliveryAsync(d);
            await Db.ExecuteAsync("UPDATE sales_deliveries SET delivery_date = @day, created_by = 'gate-user' WHERE delivery_id = @d", new { day, d });
            return (d, line);
        }

        public async Task<string> SalesReturnAtAsync(string delivery, string item, string line, decimal qty, DateTime day, bool confirm = true)
        {
            var id = await CreateSalesReturnAsync(delivery, (item, line, qty, false));
            if (confirm) await Sales.ConfirmSalesReturnAsync(id, T, "u");
            await Db.ExecuteAsync("UPDATE sales_returns SET return_date = @day, created_by = 'gate-user' WHERE return_id = @id", new { day, id });
            return id;
        }

        public async Task<string> SafeItemAsync(string name, decimal safe, decimal stock)
        {
            var id = await ItemAsync(stock);
            await Db.ExecuteAsync("UPDATE items SET item_name = @name, safe_stock = @safe, is_active = 1 WHERE item_id = @id", new { name, safe, id });
            return id;
        }

        public Task PoAsync(string item, decimal qty, string status, DateTime day, DateTime? due, decimal received = 0m)
        {
            var po = Guid.NewGuid().ToString();
            return Db.ExecuteAsync("""
                INSERT INTO purchase_orders (po_id, tenant_id, po_no, partner_id, po_date, expected_date, status, total_amount, vat_amount, created_at, updated_at)
                VALUES (@po, @T, @no, @Partner, @day, @due, @status, @qty * 100, @qty * 10, NOW(6), NOW(6));
                INSERT INTO purchase_order_items (po_item_id, po_id, tenant_id, item_id, ordered_qty, received_qty, unit_price, supply_amount, vat_amount, item_status)
                VALUES (UUID(), @po, @T, @item, @qty, @received, 100, @qty * 100, @qty * 10, 'pending');
                """, new { po, T, no = $"발-{++_no}", Partner, day, due, status, qty, item, received });
        }

        public async Task OrderAtAsync(string item, decimal qty, DateTime day, DateTime? due)
        {
            var (order, _) = await OrderAsync(item, qty);
            await Db.ExecuteAsync("UPDATE sales_orders SET order_date = @day, delivery_date = @due WHERE order_id = @order", new { day, due, order });
        }

        public Task QuoteAsync(decimal amount) => Db.ExecuteAsync("""
            INSERT INTO quotations (quote_id, tenant_id, quote_no, partner_id, quote_date, total_amount, vat_amount, created_at, updated_at)
            VALUES (UUID(), @T, @no, @Partner, @Day, @amount, 0, NOW(6), NOW(6))
            """, new { T, no = $"견-{++_no}", Partner, Day, amount });
    }
}
