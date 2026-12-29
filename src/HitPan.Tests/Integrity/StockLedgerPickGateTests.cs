using Dapper;
using HitPan.Application.Services;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 결함 93 — 수불부가 고른 상품 · 업체를 이름이 아니라 번호로 찾는다.
/// 출하 DDL 로 만든 시험 DB 에서 진짜 <see cref="ReportService"/> 를 부른다.
/// </summary>
[Collection("DeviceAndKeyGate")]
public sealed class StockLedgerPickGateTests : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private readonly LegacyBalanceMatchDbFixture _fx;
    private readonly string T = Guid.NewGuid().ToString();
    private readonly string Bolt = Guid.NewGuid().ToString();
    private readonly string BoltNut = Guid.NewGuid().ToString();
    private readonly string BoltTwin = Guid.NewGuid().ToString();   // 이름이 똑같은 다른 상품
    private readonly string PartnerA = Guid.NewGuid().ToString();
    private readonly string PartnerAB = Guid.NewGuid().ToString();
    private readonly string W1 = Guid.NewGuid().ToString();
    private readonly string W2 = Guid.NewGuid().ToString();

    public StockLedgerPickGateTests(LegacyBalanceMatchDbFixture fx) => _fx = fx;

    private bool Skip(string name) => !_fx.Available && DbGateEnvironment.SkipOrFail("StockLedgerPickGate " + name);

    private async Task<MySqlConnection> SeedAsync()
    {
        var db = new MySqlConnection(_fx.DbConnString());
        await db.OpenAsync();
        await db.ExecuteAsync("""
            INSERT INTO items (item_id, tenant_id, item_code, item_name, item_type, unit, is_active, created_at, updated_at) VALUES
              (@Bolt,     @T, 'B1', '볼트',     'product', 'EA', 1, NOW(6), NOW(6)),
              (@BoltNut,  @T, 'B2', '볼트너트', 'product', 'EA', 1, NOW(6), NOW(6)),
              (@BoltTwin, @T, 'B3', '볼트',     'product', 'EA', 1, NOW(6), NOW(6));
            INSERT INTO partners (partner_id, tenant_id, partner_code, partner_name, partner_type, is_active, created_at, updated_at) VALUES
              (@PartnerA,  @T, 'P1', '한빛',     'both', 1, NOW(6), NOW(6)),
              (@PartnerAB, @T, 'P2', '한빛상사', 'both', 1, NOW(6), NOW(6));
            """, new { T, Bolt, BoltNut, BoltTwin, PartnerA, PartnerAB });
        await LedgerAsync(db, Bolt, W1, PartnerA, "in", "purchase_receipt", 10, 0);
        await LedgerAsync(db, BoltNut, W1, PartnerAB, "in", "purchase_receipt", 20, 0);
        await LedgerAsync(db, BoltTwin, W1, PartnerAB, "in", "purchase_receipt", 30, 0);
        return db;
    }

    private Task LedgerAsync(MySqlConnection db, string item, string wh, string? partner, string move, string source,
        decimal qtyIn, decimal qtyOut, string? sourceId = null) =>
        db.ExecuteAsync("""
            INSERT INTO stock_ledger (tenant_id, item_id, warehouse_id, partner_id, ledger_date, ym, move_type, source_type, source_id, qty_in, qty_out)
            VALUES (@T, @I, @W, @P, '2026-12-10', '2026-12', @M, @S, @Sid, @In, @Out)
            """, new { T, I = item, W = wh, P = partner, M = move, S = source, Sid = sourceId ?? Guid.NewGuid().ToString(), In = qtyIn, Out = qtyOut });

    [Fact(DisplayName = "93-1 상품을 고르면 그 상품 한 줄만 — 이름이 겹치거나 똑같은 상품은 안 섞인다")]
    public async Task PickedItem_OnlyThatItem()
    {
        if (Skip("93-1")) return;
        await using var db = await SeedAsync();
        var svc = new ReportService(db);

        var picked = Assert.Single(await svc.GetStockLedgerAsync("item", T, null, null, null, default, itemId: Bolt));
        Assert.Equal(10m, picked.QtyIn);
        var twin = Assert.Single(await svc.GetStockLedgerAsync("item", T, null, null, null, default, itemId: BoltTwin));
        Assert.Equal(30m, twin.QtyIn);

        // 짝: 이름으로 찾는 길은 그대로 남아 있고, 그 길은 셋 다 나온다.
        Assert.Equal(3, (await svc.GetStockLedgerAsync("item", T, null, null, null, default, item: "볼트")).Count);
    }

    [Fact(DisplayName = "93-2 업체를 고르면 그 업체 한 줄만")]
    public async Task PickedPartner_OnlyThatPartner()
    {
        if (Skip("93-2")) return;
        await using var db = await SeedAsync();
        var svc = new ReportService(db);

        var picked = Assert.Single(await svc.GetStockLedgerAsync("partner", T, null, null, null, default, partnerId: PartnerA));
        Assert.Equal("한빛", picked.Label);
        Assert.Equal(10m, picked.QtyIn);
        Assert.Equal(2, (await svc.GetStockLedgerAsync("partner", T, null, null, "한빛", default)).Count);
    }

    [Fact(DisplayName = "93-3 상품별은 창고 사이 이송을 들어옴 · 나감으로 안 치고 잔량은 그대로다")]
    public async Task Transfer_NotCountedAsInOut()
    {
        if (Skip("93-3")) return;
        await using var db = await SeedAsync();
        var move = Guid.NewGuid().ToString();
        await LedgerAsync(db, Bolt, W1, null, "out", "transfer", 0, 3, move);
        await LedgerAsync(db, Bolt, W2, null, "in", "transfer", 3, 0, move);

        var row = Assert.Single(await new ReportService(db).GetStockLedgerAsync("item", T, null, null, null, default, itemId: Bolt));
        Assert.Equal(10m, row.QtyIn);
        Assert.Equal(0m, row.QtyOut);
        Assert.Equal(10m, row.Balance);
    }

    [Fact(DisplayName = "93-4 다른 회사의 번호를 넣어도 줄이 없다")]
    public async Task OtherTenantId_NoRows()
    {
        if (Skip("93-4")) return;
        await using var db = await SeedAsync();
        Assert.Empty(await new ReportService(db).GetStockLedgerAsync(
            "item", Guid.NewGuid().ToString(), null, null, null, default, itemId: Bolt));
    }
}

/// <summary>결함 93 — 세 화면이 고른 것의 번호를 보내는지(화면은 이 시험에서 띄우지 못해 글자로 본다).</summary>
public sealed class StockLedgerPickGateSourceTests
{
    [Theory(DisplayName = "93-5 화면이 고른 것의 번호를 보낸다")]
    [InlineData("Stock/StockLedgerPage.razor", "itemId={Uri.EscapeDataString(_selectedItem.ItemId)}")]
    [InlineData("Stock/StockLedgerPage.razor", "partnerId={Uri.EscapeDataString(_selectedPartner.PartnerId)}")]
    [InlineData("Items/ItemLedgerPage.razor", "itemId={Uri.EscapeDataString(_selectedItem.ItemId)}")]
    [InlineData("Partners/PartnerLedgerPage.razor", "partnerId={Uri.EscapeDataString(_selectedPartner.PartnerId)}")]
    public void Screens_SendIds(string page, string expected)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "HitPan.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var path = Path.Combine([dir!.FullName, "HitPan.Web", "Pages", .. page.Split('/')]);
        Assert.Contains(expected, File.ReadAllText(path));
    }
}
