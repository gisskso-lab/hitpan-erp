using Dapper;
using HitPan.Application.Services;
using HitPan.Web.Models;
using Xunit;
using StockStatusRow = HitPan.Application.DTOs.Report.StockStatusRow;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 결함 88 — 재고현황 7종. 출하 DDL 로 만든 시험 DB 에서 진짜 <see cref="StockStatusQuery"/> 를 부른다.
/// </summary>
[Collection("DeviceAndKeyGate")]
public sealed class StockStatusGateTests(LegacyBalanceMatchDbFixture fx) : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private bool Skip(string name) => !fx.Available && DbGateEnvironment.SkipOrFail("StockStatusGate " + name);

    private static DateTime Today => StockStatusSeed.Today;

    private static Task<List<StockStatusRow>> Get(StockStatusSeed s, string view, DateTime? from = null, DateTime? to = null) =>
        new StockStatusQuery(s.Db).GetAsync(view, s.T, from: from, to: to);

    [Fact(DisplayName = "88-1 기간별 — 기초 · 들어옴 · 나감 · 기말, 저장한 기간 밖은 기초로")]
    public async Task Period()
    {
        if (Skip("88-1")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var w = await s.WarehouseAsync("본사");
        var ra = await s.ItemAsync("상품라", safety: 5, price: 1000);
        await s.MoveAsync(ra, w, 6, "purchase_receipt", Today.AddDays(-40));
        await s.MoveAsync(ra, w, 10, "purchase_receipt", Today.AddDays(-3));
        await s.MoveAsync(ra, w, -2, "sales_delivery", Today.AddDays(-1));

        var all = Assert.Single(await Get(s, "current", Today.AddDays(-60), Today));
        Assert.Equal((0m, 16m, 2m, 14m, 14000m), (all.OpenQty, all.InQty, all.OutQty, all.CloseQty, all.Amount));

        var recent = Assert.Single(await Get(s, "current", Today.AddDays(-5), Today));
        Assert.Equal((6m, 10m, 2m, 14m), (recent.OpenQty, recent.InQty, recent.OutQty, recent.CloseQty));

        var past = Assert.Single(await Get(s, "current", Today.AddDays(-60), Today.AddDays(-2)));
        Assert.Equal((0m, 16m, 0m, 16m), (past.OpenQty, past.InQty, past.OutQty, past.CloseQty));
    }

    [Fact(DisplayName = "88-2 적정 · 안전재고 — 차이 9, 넉넉하면 안전재고 현황에 없고 재고 줄이 없으면 나온다")]
    public async Task SafetyAndOptimal()
    {
        if (Skip("88-2")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var w = await s.WarehouseAsync("본사");
        await s.MoveAsync(await s.ItemAsync("상품라", safety: 5), w, 14, "purchase_receipt", Today);
        await s.ItemAsync("상품다");                                                       // 안전재고 0 · 재고 줄 없음
        await s.MoveAsync(await s.ItemAsync("딱맞음", safety: 4), w, 4, "purchase_receipt", Today);
        await s.MoveAsync(await s.ItemAsync("모자람", safety: 10), w, 3, "purchase_receipt", Today);

        var optimal = (await Get(s, "optimal")).ToDictionary(r => r.ItemName);
        Assert.Equal(9m, optimal["상품라"].GapQty);
        Assert.Equal(-7m, optimal["모자람"].GapQty);

        var safety = (await Get(s, "safety")).ToDictionary(r => r.ItemName);
        Assert.Equal(["딱맞음", "모자람", "상품다"], safety.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(7m, safety["모자람"].ShortQty);
        Assert.True(safety["딱맞음"].IsShort);          // 같아도 부족
        Assert.False(safety["상품다"].IsShort);         // 안전재고를 안 정했으면 부족은 아니다

        // 위 칸 「안전재고 부족」의 바탕 — 다른 유형에서도 같은 수가 채워진다.
        Assert.Equal(2, (await Get(s, "current")).Count(r => r.IsShort));
        Assert.Equal(2, optimal.Values.Count(r => r.IsShort));
    }

    [Fact(DisplayName = "88-3 창고별 — 품목 × 창고, 부족 여부는 상품 전체로 본다")]
    public async Task ByWarehouse()
    {
        if (Skip("88-3")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var a = await s.WarehouseAsync("A창고");
        var b = await s.WarehouseAsync("B창고");
        var item = await s.ItemAsync("상품", safety: 5, price: 100);
        await s.MoveAsync(item, a, 4, "purchase_receipt", Today);
        await s.MoveAsync(item, b, 9, "purchase_receipt", Today);

        var rows = await Get(s, "warehouse");
        Assert.Equal([("A창고", 4m, 400m), ("B창고", 9m, 900m)], rows.Select(r => (r.WarehouseName, r.NowQty, r.Amount)));
        Assert.All(rows, r => Assert.False(r.IsShort));
    }

    [Fact(DisplayName = "88-4 창고끼리 옮긴 것은 들어옴 · 나감 · 달별에 안 들어간다")]
    public async Task Transfer()
    {
        if (Skip("88-4")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var a = await s.WarehouseAsync("A창고");
        var b = await s.WarehouseAsync("B창고");
        var item = await s.ItemAsync("상품");
        await s.MoveAsync(item, a, 10, "purchase_receipt", Today);
        var id = Guid.NewGuid().ToString();
        await s.MoveAsync(item, a, -3, "transfer", Today, id);
        await s.MoveAsync(item, b, 3, "transfer", Today, id);

        var row = Assert.Single(await Get(s, "current"));
        Assert.Equal((10m, 0m, 10m), (row.InQty, row.OutQty, row.CloseQty));
        var year = Assert.Single(await Get(s, "monthly-io"));
        Assert.Equal((10m, 0m), (year.InQty, year.OutQty));
    }

    [Fact(DisplayName = "88-5 사장재고 — 6개월 전부터 있고 그 뒤 판매 · 조립에 안 쓰인 것만")]
    public async Task DeadStock()
    {
        if (Skip("88-5")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var w = await s.WarehouseAsync("본사");
        var w2 = await s.WarehouseAsync("창고2");
        var old = Today.AddMonths(-8);

        await s.MoveAsync(await s.ItemAsync("어제산것"), w, 5, "purchase_receipt", Today.AddDays(-1));
        await s.MoveAsync(await s.ItemAsync("그대로"), w, 5, "purchase_receipt", old);

        var sold = await s.ItemAsync("팔린것");
        await s.MoveAsync(sold, w, 5, "purchase_receipt", old);
        await s.MoveAsync(sold, w, -1, "sales_delivery", Today.AddMonths(-1));

        var used = await s.ItemAsync("조립에쓴것");
        await s.MoveAsync(used, w, 5, "purchase_receipt", old);
        await s.MoveAsync(used, w, -1, "bom_production", Today.AddMonths(-1));

        var cancelled = await s.ItemAsync("팔았다취소");
        await s.MoveAsync(cancelled, w, 5, "purchase_receipt", old);
        await s.MoveAsync(cancelled, w, -2, "sales_delivery", old.AddDays(5));
        var d = Guid.NewGuid().ToString();
        await s.MoveAsync(cancelled, w, -1, "sales_delivery", Today.AddMonths(-1), d);
        await s.MoveAsync(cancelled, w, 1, "sales_cancel", Today.AddMonths(-1), d);

        var moved = await s.ItemAsync("옮기기만");
        await s.MoveAsync(moved, w, 5, "purchase_receipt", old);
        var t = Guid.NewGuid().ToString();
        await s.MoveAsync(moved, w, -2, "transfer", Today.AddDays(-2), t);
        await s.MoveAsync(moved, w2, 2, "transfer", Today.AddDays(-2), t);

        var rows = (await Get(s, "dead-stock")).ToDictionary(r => r.ItemName);
        Assert.Equal(["그대로", "옮기기만", "팔았다취소"], rows.Keys.Order(StringComparer.Ordinal));
        Assert.Null(rows["그대로"].LastOutDate);
        Assert.Equal(old.AddDays(5), rows["팔았다취소"].LastOutDate);   // 취소한 판매는 나간 날이 아니다
        Assert.Equal((Today - old.AddDays(5)).Days, rows["팔았다취소"].IdleDays);
        Assert.Equal(5m, rows["옮기기만"].NowQty);
    }

    [Fact(DisplayName = "88-6 로스율 — 14개가 13개면 7.1, 늘어난 실사는 없고 그 뒤 팔려도 안 바뀐다")]
    public async Task LossRate()
    {
        if (Skip("88-6")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var w = await s.WarehouseAsync("본사");
        var w2 = await s.WarehouseAsync("창고2");
        var item = await s.ItemAsync("상품라");
        await s.MoveAsync(item, w, 14, "purchase_receipt", Today);
        await s.MoveAsync(item, w2, 100, "purchase_receipt", Today);    // 다른 창고 수량이 섞이면 값이 달라진다
        await s.AdjustAsync(item, w, 14, 13);
        var up = await s.ItemAsync("늘어난것");
        await s.MoveAsync(up, w, 5, "purchase_receipt", Today);
        await s.AdjustAsync(up, w, 5, 8);

        var row = Assert.Single(await Get(s, "loss-rate"));
        Assert.Equal(("상품라", 14m, 1m, 7.1m), (row.ItemName, row.BookQty, row.LossQty, row.LossRate));

        await s.MoveAsync(item, w, -5, "sales_delivery", Today);
        Assert.Equal(7.1m, Assert.Single(await Get(s, "loss-rate")).LossRate);
    }

    [Fact(DisplayName = "88-7 로스율 — 초기화한 뒤 남은 옛 실사 기록이 안 섞인다")]
    public async Task LossRate_AfterReset()
    {
        if (Skip("88-7")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var w = await s.WarehouseAsync("본사");
        var item = await s.ItemAsync("상품");
        await s.MoveAsync(item, w, 10, "purchase_receipt", Today);
        await s.AdjustAsync(item, w, 10, 5);

        // 초기화는 원장 · 재고를 비우고 실사 기록 표는 남긴다(DataResetService 의 남기는 표 목록).
        await s.Db.ExecuteAsync("DELETE FROM stock_ledger WHERE tenant_id=@T; DELETE FROM item_stock WHERE tenant_id=@T;", new { s.T });
        Assert.Equal(1, await s.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM stock_adjust_logs WHERE tenant_id=@T", new { s.T }));
        Assert.Empty(await Get(s, "loss-rate"));

        await s.MoveAsync(item, w, 20, "purchase_receipt", Today);
        await s.AdjustAsync(item, w, 20, 19);
        var row = Assert.Single(await Get(s, "loss-rate"));
        Assert.Equal((20m, 1m, 5.0m), (row.BookQty, row.LossQty, row.LossRate));
    }

    [Fact(DisplayName = "88-8 년간월별 — 조립이 나오고, 저장만 한 매입은 없고, 고른 해만")]
    public async Task Monthly()
    {
        if (Skip("88-8")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var w = await s.WarehouseAsync("본사");
        var made = await s.ItemAsync("완제품");
        var mat = await s.ItemAsync("자재");
        var draft = await s.ItemAsync("저장만한것");
        await s.MoveAsync(mat, w, 50, "purchase_receipt", new DateTime(2025, 12, 31));
        await s.MoveAsync(mat, w, -10, "bom_production", new DateTime(2026, 3, 5));
        await s.MoveAsync(made, w, 5, "bom_production", new DateTime(2026, 3, 5));
        await s.Db.ExecuteAsync("""
            INSERT INTO partners (partner_id, tenant_id, partner_code, partner_name, partner_type, is_active, created_at, updated_at)
            VALUES (@R, @T, 'D7', '업체', 'both', 1, NOW(6), NOW(6));
            INSERT INTO purchase_receipts (receipt_id, tenant_id, receipt_no, partner_id, receipt_date, source_type, status, total_amount, vat_amount, created_at)
            VALUES (@R, @T, 'PR-D7', @R, '2026-03-05', 'direct', 'draft', 0, 0, NOW(6));
            INSERT INTO purchase_receipt_items (receipt_item_id, receipt_id, tenant_id, item_id, qty, unit_price, supply_amount, vat_amount)
            VALUES (@R, @R, @T, @I, 3, 0, 0, 0);
            """, new { R = Guid.NewGuid().ToString(), s.T, I = draft });

        var rows = (await new StockStatusQuery(s.Db).GetAsync("monthly-io", s.T, year: 2026)).ToDictionary(r => r.ItemName);
        Assert.Equal(2, rows.Count);
        Assert.DoesNotContain("저장만한것", rows.Keys);
        Assert.Equal((5m, 0m), (rows["완제품"].MonthIn[2], rows["완제품"].MonthOut[2]));
        Assert.Equal((0m, 10m, 10m), (rows["자재"].MonthIn[2], rows["자재"].MonthOut[2], rows["자재"].OutQty));
        Assert.Equal(0m, rows["자재"].InQty);           // 2025년 것은 안 들어온다
    }

    [Fact(DisplayName = "88-9 다른 회사 재고는 안 보이고, 이름으로 거르면 그것만")]
    public async Task TenantAndKeyword()
    {
        if (Skip("88-9")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        await using var other = await StockStatusSeed.OpenAsync(fx);
        await other.MoveAsync(await other.ItemAsync("남의상품"), await other.WarehouseAsync("남의창고"), 7, "purchase_receipt", Today);
        var w = await s.WarehouseAsync("본사");
        await s.MoveAsync(await s.ItemAsync("볼트"), w, 1, "purchase_receipt", Today);
        await s.MoveAsync(await s.ItemAsync("너트"), w, 1, "purchase_receipt", Today);

        foreach (var view in new[] { "current", "warehouse", "optimal", "safety", "dead-stock", "loss-rate", "monthly-io" })
            Assert.DoesNotContain(await Get(s, view), r => r.ItemName == "남의상품");
        Assert.Equal("볼트", Assert.Single(await new StockStatusQuery(s.Db).GetAsync("current", s.T, "볼")).ItemName);
    }

    [Fact(DisplayName = "88-14 지운 상품이 창고마다 +3 · -3이면 합이 0이어도 창고별 재고현황과 창고 분리에 보이고, 모두 0이면 안 보인다")]
    public async Task DeletedItem_OffsettingWarehouses()
    {
        if (Skip("88-14")) return;
        await using var s = await StockStatusSeed.OpenAsync(fx);
        var (a, b) = (await s.WarehouseAsync("A창고"), await s.WarehouseAsync("B창고"));
        var item = await s.ItemAsync("지운것", price: 100, active: false, deleted: true);
        await s.MoveAsync(item, a, 3, "purchase_receipt", Today);
        await s.MoveAsync(item, b, -3, "sales_delivery", Today);
        var empty = await s.ItemAsync("다비운것", active: false, deleted: true);
        await s.MoveAsync(empty, a, 2, "purchase_receipt", Today);
        await s.MoveAsync(empty, a, -2, "sales_delivery", Today);

        Assert.Equal([("A창고", "지운것", 3m), ("B창고", "지운것", -3m)], (await Get(s, "warehouse")).Select(r => (r.WarehouseName, r.ItemName, r.NowQty)));
        Assert.Equal(("지운것", 0m), Assert.Single(await Get(s, "current"), r => r.IsDeleted) is var row ? (row.ItemName, row.NowQty) : default);
        var split = await new StockService(null!, null!, s.Db, Moq.Mock.Of<HitPan.Application.Interfaces.IAuditService>()).GetWarehouseSplitAsync(s.T);
        Assert.Equal([("A창고", 1, 3m), ("B창고", 1, -3m)], split.OrderBy(r => r.WhName).Select(r => (r.WhName, (int)r.ItemCount, r.TotalQty)));
        Assert.Equal(0m, split.Sum(r => r.TotalQty));
    }
}

/// <summary>결함 88 — 화면이 유형마다 제 칸을 보이는지. 화면이 쓰는 그 규칙을 불러서 본다(DB 없음).</summary>
public sealed class StockStatusGateViewTests
{
    private static readonly System.Text.Json.JsonSerializerOptions WebJson = new(System.Text.Json.JsonSerializerDefaults.Web);

    [Theory(DisplayName = "88-10 유형마다 제 칸")]
    [InlineData("current", "품목|기초|들어옴|나감|기말|재고금액", true)]
    [InlineData("warehouse", "창고|품목|수량|재고금액", true)]
    [InlineData("optimal", "품목|적정재고|현재고|차이", false)]
    [InlineData("safety", "품목|현재고|안전재고|모자란 수량", false)]
    [InlineData("dead-stock", "품목|현재고|마지막 나간 날|재고금액", true)]
    [InlineData("loss-rate", "품목|장부 수량|모자란 수량|로스율(%)", false)]
    [InlineData("monthly-io", "품목|1월|2월|3월|4월|5월|6월|7월|8월|9월|10월|11월|12월|합계", false)]
    public void Columns(string view, string titles, bool hasAmount)
    {
        var got = StockStatusView.Columns(view).Select(c => c.Title).ToList();
        Assert.Equal(titles.Split('|'), got);
        Assert.Equal(got.Count, got.Distinct().Count());
        Assert.Equal(hasAmount, StockStatusView.HasAmount(view));
    }

    [Fact(DisplayName = "88-11 서버가 준 줄을 화면이 읽는 형으로 받아도 값이 안 빠진다")]
    public void ServerRow_ReadsIntoScreenModel()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(new StockStatusRow
        {
            ItemName = "상품", IsStopped = true, IsShort = true, OpenQty = 1, InQty = 2, OutQty = 3, CloseQty = 4,
            NowQty = 5, SafetyQty = 6, GapQty = 7, ShortQty = 8, Amount = 9, BookQty = 14, LossQty = 1, LossRate = 7.1m,
            LastOutDate = new DateTime(2026, 5, 1), IdleDays = 10, WarehouseName = "본사",
            MonthIn = new decimal[12], MonthOut = [1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]
        }, WebJson);
        var row = System.Text.Json.JsonSerializer.Deserialize<HitPan.Web.Models.StockStatusRow>(
            json, WebJson)!;

        string Line(string view) => string.Join("|", StockStatusView.Columns(view).Select(c => c.Text(row)));
        Assert.True(row.IsShort);
        Assert.Equal("상품 (중지)|1|2|3|4|9", Line("current"));
        Assert.Equal("본사|상품 (중지)|5|9", Line("warehouse"));
        Assert.Equal("상품 (중지)|6|5|7", Line("optimal"));
        Assert.Equal("상품 (중지)|5|6|8", Line("safety"));
        Assert.Equal("상품 (중지)|5|2026-05-01 (10일 전)|9", Line("dead-stock"));
        Assert.Equal("상품 (중지)|14|1|7.1", Line("loss-rate"));
        Assert.StartsWith("상품 (중지)|0 / 1|0 / 0|", Line("monthly-io"));
    }

    [Fact(DisplayName = "88-12 기간은 기간별에서만, 해는 년간월별에서만 보낸다")]
    public void Path()
    {
        var from = new DateTime(2026, 12, 1);
        var to = new DateTime(2026, 12, 29);
        Assert.Equal("api/reports/stock-status?view=current&from=2026-12-01&to=2026-12-29", StockStatusView.Path("current", from, to, 2026));
        Assert.Equal("api/reports/stock-status?view=monthly-io&year=2025", StockStatusView.Path("monthly-io", from, to, 2025));
        Assert.Equal("api/reports/stock-status?view=safety", StockStatusView.Path("safety", from, to, 2026));
    }
}
