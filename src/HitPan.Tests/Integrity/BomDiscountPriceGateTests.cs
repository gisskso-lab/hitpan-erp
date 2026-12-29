using Dapper;
using HitPan.Application.DTOs.Partner;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Web.Models;
using HitPan.Web.Services;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// D9 4번 — 판매 화면에서 BOM 완제품의 할인은 원가(표준단가 칸)가 아니라 판매단가에서 뺀다.
/// 출하 DDL 로 만든 격리 DB 에서 단가 안내와 특별단가 목록을 실제로 부른다.
/// </summary>
/// <remarks>기본 숫자: 표준단가(BOM 원가) 7,000 · 판매단가 10,000 · 할인 10%.</remarks>
[Collection("DeviceAndKeyGate")]
public sealed class BomDiscountPriceGateTests : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private readonly LegacyBalanceMatchDbFixture _fx;
    private readonly string T = Guid.NewGuid().ToString();
    public BomDiscountPriceGateTests(LegacyBalanceMatchDbFixture fx) => _fx = fx;

    [Fact(DisplayName = "D9 4번 완제품 할인 — 판매 화면은 업체 · 상품 특별단가 모두 9,000, 표준단가 안내는 그대로")]
    public async Task PriceHint_BomDiscount_Sales()
    {
        await using var db = await OpenAsync(nameof(PriceHint_BomDiscount_Sales));
        if (db is null) return;
        var (partner, item) = await SeedAsync(db);
        await BomAsync(db, T, item);

        var hint = await HintAsync(db, partner, item, isPurchase: false);
        Assert.Equal((9_000m, 9_000m, 7_000m), (hint.PartnerSpecialPrice, hint.ItemSpecialPrice, hint.StdPrice));
    }

    [Fact(DisplayName = "D9 4번 완제품 할인 — 매입 화면은 전처럼 6,300")]
    public async Task PriceHint_BomDiscount_Purchase()
    {
        await using var db = await OpenAsync(nameof(PriceHint_BomDiscount_Purchase));
        if (db is null) return;
        var (partner, item) = await SeedAsync(db);
        await BomAsync(db, T, item);

        var hint = await HintAsync(db, partner, item, isPurchase: true);
        Assert.Equal((6_300m, 6_300m), (hint.PartnerSpecialPrice, hint.ItemSpecialPrice));
    }

    [Fact(DisplayName = "D9 4번 일반 상품의 할인은 전처럼 표준단가에서 — 다른 회사에만 BOM 이 있어도 900")]
    public async Task PriceHint_NormalItem_Unchanged()
    {
        await using var db = await OpenAsync(nameof(PriceHint_NormalItem_Unchanged));
        if (db is null) return;
        var (partner, item) = await SeedAsync(db, std: 1_000m, sale: 1_500m);
        await BomAsync(db, Guid.NewGuid().ToString(), item);

        var hint = await HintAsync(db, partner, item, isPurchase: false);
        Assert.Equal((900m, 900m), (hint.PartnerSpecialPrice, hint.ItemSpecialPrice));
        var row = await RowAsync(db, partner);
        Assert.Equal((1_000m, false), (row.StdPrice, row.IsBomProduct));
        Assert.False(await IsBomInItemListAsync(db, item));
    }

    [Fact(DisplayName = "D9 4번 BOM 을 지운(꺼진) 완제품 — 상품에 원가가 남아 있으므로 여전히 9,000")]
    public async Task PriceHint_DeletedBom_StillSalePrice()
    {
        await using var db = await OpenAsync(nameof(PriceHint_DeletedBom_StillSalePrice));
        if (db is null) return;
        var (partner, item) = await SeedAsync(db);
        await BomAsync(db, T, item, active: false);

        var hint = await HintAsync(db, partner, item, isPurchase: false);
        Assert.Equal((9_000m, 9_000m), (hint.PartnerSpecialPrice, hint.ItemSpecialPrice));
        Assert.Equal(10_000m, (await RowAsync(db, partner)).StdPrice);
    }

    [Fact(DisplayName = "D9 4번 완제품의 판매단가가 0 — 안내 없음, 특별단가 목록은 0. 원가로 내려가지 않음")]
    public async Task PriceHint_BomDiscount_NoSalePrice()
    {
        await using var db = await OpenAsync(nameof(PriceHint_BomDiscount_NoSalePrice));
        if (db is null) return;
        var (partner, item) = await SeedAsync(db, sale: 0m);
        await BomAsync(db, T, item);

        var hint = await HintAsync(db, partner, item, isPurchase: false);
        Assert.Null(hint.PartnerSpecialPrice);
        Assert.Null(hint.ItemSpecialPrice);
        Assert.Equal(0m, (await RowAsync(db, partner)).StdPrice);
    }

    [Fact(DisplayName = "D9 4번 일반 상품의 표준단가가 0 — 목록은 저장해 둔 표준단가 1,000")]
    public async Task SpecialPriceList_NormalItem_FallsBackToSaved()
    {
        await using var db = await OpenAsync(nameof(SpecialPriceList_NormalItem_FallsBackToSaved));
        if (db is null) return;
        var (partner, _) = await SeedAsync(db, std: 0m, sale: 1_500m, savedStd: 1_000m);
        Assert.Equal(1_000m, (await RowAsync(db, partner)).StdPrice);
    }

    [Theory(DisplayName = "D9 4번 특별단가 목록의 표준단가 칸 — 매출처 · 겸용의 완제품 할인은 판매단가(안내와 같은 9,000), 매입처와 정가 줄은 표준단가")]
    [InlineData("customer", "discount", 10_000)]
    [InlineData("both", "discount", 10_000)]
    [InlineData("supplier", "discount", 7_000)]
    [InlineData("both", "fixed", 7_000)]
    public async Task SpecialPriceList_SameAsHint(string partnerType, string priceType, int expected)
    {
        await using var db = await OpenAsync(nameof(SpecialPriceList_SameAsHint));
        if (db is null) return;
        var (partner, item) = await SeedAsync(db, partnerType: partnerType, priceType: priceType);
        await BomAsync(db, T, item);

        var row = await RowAsync(db, partner);
        Assert.Equal(((decimal)expected, true), (row.StdPrice, row.IsBomProduct));
        Assert.True(await IsBomInItemListAsync(db, item));
        if (expected == 10_000)
        {
            Assert.Equal((await HintAsync(db, partner, item, isPurchase: false)).PartnerSpecialPrice, row.StdPrice * (100m - row.DiscountRate!.Value) / 100m);
        }
    }

    private async Task<MySqlConnection?> OpenAsync(string gate)
    {
        if (!_fx.Available) { DbGateEnvironment.SkipOrFail("BomDiscountPriceGate " + gate); return null; }
        var db = new MySqlConnection(_fx.DbConnString());
        await db.OpenAsync();
        return db;
    }

    /// <summary>품목 하나와, 업체 · 상품 특별단가를 한 줄씩(둘 다 10% 할인, 또는 정가 8,000).</summary>
    private async Task<(string Partner, string Item)> SeedAsync(MySqlConnection db, decimal std = 7_000m, decimal sale = 10_000m,
        string partnerType = "both", string priceType = "discount", decimal? savedStd = null)
    {
        var (partner, item) = (Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
        await db.ExecuteAsync("""
            INSERT INTO items (item_id, tenant_id, item_code, item_name, item_type, unit, std_price, sale_price, is_active, created_at, updated_at)
            VALUES (@Item, @T, 'D9-4', '완제품', 'product', 'EA', @Std, @Sale, 1, NOW(6), NOW(6));
            INSERT INTO partners (partner_id, tenant_id, partner_code, partner_name, partner_type, is_active, is_deleted, created_at, updated_at)
            VALUES (@Partner, @T, 'D9-4', '시험거래처', @PartnerType, 1, 0, NOW(6), NOW(6));
            INSERT INTO item_special_prices (price_id, tenant_id, item_id, partner_id, price_type, unit_price, discount_rate, is_active, created_at, updated_at)
            VALUES (UUID(), @T, @Item, @Partner, @PriceType, IF(@PriceType = 'discount', 0, 8000), IF(@PriceType = 'discount', 10, NULL), 1, NOW(6), NOW(6));
            """, new { Item = item, Partner = partner, T, Std = std, Sale = sale, PartnerType = partnerType, PriceType = priceType });
        var fixedPrice = priceType == "fixed";
        await Partners(db).UpsertSpecialPriceAsync(partner, new HitPan.Application.DTOs.Partner.SpecialPriceUpsertDto
        {
            PartnerId = partner, ItemId = item, PriceType = priceType, StdPrice = savedStd ?? std,
            SpecialPrice = fixedPrice ? 8_000m : 0m, DiscountRate = fixedPrice ? null : 10m,
        }, T, "u");
        return (partner, item);
    }

    private static Task BomAsync(MySqlConnection db, string tenant, string item, bool active = true)
        => db.ExecuteAsync("INSERT INTO bom_headers (bom_id, tenant_id, product_item_id, bom_name, is_active) VALUES (UUID(), @T, @I, '시험 BOM', @A)",
            new { T = tenant, I = item, A = active });

    private static PartnerService Partners(MySqlConnection db)
        => new(Mock.Of<ICurrentTenant>(), Mock.Of<IPartnerBalanceRepository>(), db, Mock.Of<IGeocodingService>());

    private async Task<PriceHintDto> HintAsync(MySqlConnection db, string partner, string item, bool isPurchase)
        => (await Partners(db).GetPriceHintAsync(partner, item, T, isPurchase))!;

    private async Task<SpecialPriceItemDto> RowAsync(MySqlConnection db, string partner)
        => Assert.Single(await Partners(db).GetSpecialPricesAsync(partner, T));

    /// <summary>품목 목록과 상세가 완제품 표시를 같게 주는지 보고 그 값을 돌려준다.</summary>
    private async Task<bool> IsBomInItemListAsync(MySqlConnection db, string item)
    {
        var service = new ItemService(db, Mock.Of<IAuditService>(), Mock.Of<IServiceProvider>());
        var list = Assert.Single(await service.GetListAsync(T), x => x.ItemId == item).IsBomProduct;
        Assert.Equal(list, (await service.GetAsync(item, T))!.IsBomProduct);
        return list;
    }
}

/// <summary>D9 4번 — 특별단가 화면의 새 줄과 단가유형을 바꾼 줄이 표준단가 칸에 넣는 값(DB 없이 화면 규칙을 실제로 부른다).</summary>
public sealed class SpecialPriceBaseTests
{
    [Theory(DisplayName = "D9 4번 특별단가 화면의 표준단가 칸 — 완제품 할인은 판매단가(0이면 0), 나머지는 표준단가")]
    [InlineData(true, "discount", "customer", 7_000, 10_000, 10_000)]
    [InlineData(true, "discount", "both", 7_000, 0, 0)]             // 원가로 내려가지 않는다
    [InlineData(true, "discount", "SUPPLIER", 7_000, 10_000, 7_000)]
    [InlineData(true, "fixed", "customer", 7_000, 10_000, 7_000)]
    [InlineData(false, "discount", "customer", 1_000, 1_500, 1_000)]
    [InlineData(false, "fixed", "customer", 0, 1_500, 1_500)]       // 전부터 있던 규칙
    public void Base(bool bom, string priceType, string partnerType, int std, int sale, int expected)
        => Assert.Equal((decimal)expected, SpecialPriceBase.Of(
            new ItemListModel { IsBomProduct = bom, StandardPrice = std, SalePrice = sale }, priceType, partnerType));
}
