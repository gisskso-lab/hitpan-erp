using Dapper;
using HitPan.Application.DTOs.Item;
using HitPan.Application.DTOs.Partner;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>특별단가의 회사 소속 확인 — 출하 DDL 로 만든 격리 DB 에서 실제 서비스를 부른다.</summary>
/// <remarks>특별단가 두 표에 쓰는 길은 셋이다(업체 화면 · 업체 마스터 · 상품 화면). 셋을 같이 잰다.</remarks>
[Collection("DeviceAndKeyGate")]
public sealed class SpecialPriceTenantGateTests : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private const string PartnerText = "이 회사에 등록되지 않은 업체라 저장할 수 없습니다. 업체를 다시 골라 주세요.";
    private readonly LegacyBalanceMatchDbFixture _fx;

    public SpecialPriceTenantGateTests(LegacyBalanceMatchDbFixture fx) => _fx = fx;

    private sealed record Company(string T, string Item, string Partner);

    [Theory(DisplayName = "특별단가 — 우리 회사 업체와 상품으로만 저장된다. 아니면 까닭을 알리고 한 줄도 안 남는다")]
    [InlineData("partner")]
    [InlineData("master")]
    [InlineData("item")]
    public async Task Save_OnlyOwnPartnerAndItem(string way)
    {
        await using var db = await OpenAsync(nameof(Save_OnlyOwnPartnerAndItem));
        if (db is null) return;
        var (a, b) = (await CompanyAsync(db), await CompanyAsync(db));

        foreach (var partner in new[] { b.Partner, Guid.NewGuid().ToString(), "" })
            Assert.Equal(PartnerText, await RefusedAsync(() => SaveAsync(db, way, a.T, partner, a.Item)));
        foreach (var item in new[] { b.Item, Guid.NewGuid().ToString(), "" })
            Assert.Equal(ItemTenantGuard.NotThisTenantItemMessage, await RefusedAsync(() => SaveAsync(db, way, a.T, a.Partner, item)));
        Assert.Equal(0, await RowsAsync(db, a) + await RowsAsync(db, b));

        await SaveAsync(db, way, a.T, a.Partner, a.Item);
        await SaveAsync(db, way, a.T, a.Partner, a.Item);   // 고쳐 저장해도 한 줄이다
        Assert.Equal(1, await RowsAsync(db, a));
        Assert.Equal(1, await ListedAsync(db, way, a));
    }

    [Theory(DisplayName = "특별단가 — 회사 번호가 어긋난 옛 줄이 있어도 우리 회사가 저장하면 우리 목록에 보인다")]
    [InlineData("partner")]
    [InlineData("master")]
    public async Task Save_OverMixedRow_IsListed(string way)
    {
        await using var db = await OpenAsync(nameof(Save_OverMixedRow_IsListed));
        if (db is null) return;
        var (a, b) = (await CompanyAsync(db), await CompanyAsync(db));
        await InsertPartnerPriceAsync(db, b.T, a.Partner, a.Item);

        await SaveAsync(db, way, a.T, a.Partner, a.Item);

        Assert.Equal(1, await ListedAsync(db, way, a));
        Assert.Equal((1, 0), (await RowsAsync(db, a), await RowsAsync(db, b)));
        Assert.Equal(700m, await db.ExecuteScalarAsync<decimal>("SELECT special_price FROM partner_special_prices WHERE tenant_id = @T", new { a.T }));
    }

    [Fact(DisplayName = "특별단가 목록 — 어긋난 옛 줄은 업체와 상품의 이름이 비어 보인다")]
    public async Task List_MixedRow_HasNoName()
    {
        await using var db = await OpenAsync(nameof(List_MixedRow_HasNoName));
        if (db is null) return;
        var (a, b) = (await CompanyAsync(db), await CompanyAsync(db));
        await InsertPartnerPriceAsync(db, a.T, a.Partner, b.Item);
        await InsertPartnerPriceAsync(db, a.T, b.Partner, a.Item);

        var ours = Assert.Single(await Partners(db).GetSpecialPricesAsync(a.Partner, a.T));
        Assert.Equal(("우리업체", null), (ours.PartnerName, NullIfEmpty(ours.ItemName)));
        var other = Assert.Single(await Partners(db).GetSpecialPricesAsync(b.Partner, a.T));
        Assert.Equal((null, "우리상품"), (NullIfEmpty(other.PartnerName), other.ItemName));
    }

    [Fact(DisplayName = "상품 특별단가 — 우리 회사 줄이 아닌 번호로 고치면 저장하지 않는다")]
    public async Task ItemPrice_RowNumber_MustBeOurs()
    {
        await using var db = await OpenAsync(nameof(ItemPrice_RowNumber_MustBeOurs));
        if (db is null) return;
        var (a, b) = (await CompanyAsync(db), await CompanyAsync(db));
        await SaveAsync(db, "item", b.T, b.Partner, b.Item);
        var row = Assert.Single(await Items(db).GetSpecialPricesAsync(b.Item, b.T));

        Assert.Contains("찾을 수 없습니다", await RefusedAsync(() => Items(db).UpsertSpecialPriceAsync(a.Item,
            new ItemSpecialPriceDto { PriceId = row.PriceId, PartnerId = a.Partner, PriceType = "fixed", UnitPrice = 1m, IsActive = true }, a.T)));
        Assert.Equal(700m, Assert.Single(await Items(db).GetSpecialPricesAsync(b.Item, b.T)).UnitPrice);

        // 우리 줄은 그 번호로 고쳐진다
        await Items(db).UpsertSpecialPriceAsync(b.Item, new ItemSpecialPriceDto { PriceId = row.PriceId, PartnerId = b.Partner, PriceType = "fixed", UnitPrice = 650m, IsActive = true }, b.T);
        Assert.Equal(650m, Assert.Single(await Items(db).GetSpecialPricesAsync(b.Item, b.T)).UnitPrice);
    }

    // ── 도우미 ──────────────────────────────────────────────────────

    private static string? NullIfEmpty(string? s) => string.IsNullOrEmpty(s) ? null : s;

    private async Task<MySqlConnection?> OpenAsync(string gate)
    {
        if (!_fx.Available) { DbGateEnvironment.SkipOrFail("SpecialPriceTenantGate " + gate); return null; }
        var db = new MySqlConnection(_fx.DbConnString());
        await db.OpenAsync();
        return db;
    }

    private static async Task<Company> CompanyAsync(MySqlConnection db)
    {
        var c = new Company(Guid.NewGuid().ToString(), Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
        await db.ExecuteAsync("""
            INSERT INTO items (item_id, tenant_id, item_code, item_name, item_type, unit, std_price, is_active, created_at, updated_at)
            VALUES (@Item, @T, 'W13-2', '우리상품', 'product', 'EA', 1000, 1, NOW(6), NOW(6));
            INSERT INTO partners (partner_id, tenant_id, partner_code, partner_name, partner_type, is_active, is_deleted, created_at, updated_at)
            VALUES (@Partner, @T, 'W13-2', '우리업체', 'both', 1, 0, NOW(6), NOW(6));
            """, c);
        return c;
    }

    private static Task InsertPartnerPriceAsync(MySqlConnection db, string tenant, string partner, string item)
        => db.ExecuteAsync("""
            INSERT INTO partner_special_prices (id, tenant_id, partner_id, item_id, special_price, unit_price, price_type, is_active, created_at, updated_at)
            VALUES (UUID(), @T, @P, @I, 100, 100, 'fixed', 1, NOW(6), NOW(6))
            """, new { T = tenant, P = partner, I = item });

    private static PartnerService Partners(MySqlConnection db)
        => new(Mock.Of<ICurrentTenant>(), Mock.Of<IPartnerBalanceRepository>(), db, Mock.Of<IGeocodingService>());

    private static ItemService Items(MySqlConnection db) => new(db, Mock.Of<IAuditService>(), Mock.Of<IServiceProvider>());

    private static Task SaveAsync(MySqlConnection db, string way, string tenant, string partner, string item) => way switch
    {
        "partner" => Partners(db).UpsertSpecialPriceAsync(partner, new SpecialPriceUpsertDto { PartnerId = partner, ItemId = item, SpecialPrice = 700m, StdPrice = 1000m }, tenant, "gate"),
        "master" => Partners(db).UpsertPartnerSpecialPriceAsync(partner, new PartnerSpecialPriceDto { ItemId = item, PriceType = "fixed", UnitPrice = 700m, IsActive = true }, tenant),
        _ => Items(db).UpsertSpecialPriceAsync(item, new ItemSpecialPriceDto { PartnerId = partner, PriceType = "fixed", UnitPrice = 700m, IsActive = true }, tenant),
    };

    private static async Task<int> ListedAsync(MySqlConnection db, string way, Company c) => way switch
    {
        "partner" => (await Partners(db).GetSpecialPricesAsync(c.Partner, c.T)).Count,
        "master" => (await Partners(db).GetPartnerSpecialPricesAsync(c.Partner, c.T)).Count,
        _ => (await Items(db).GetSpecialPricesAsync(c.Item, c.T)).Count,
    };

    private static Task<int> RowsAsync(MySqlConnection db, Company c)
        => db.ExecuteScalarAsync<int>("SELECT (SELECT COUNT(*) FROM partner_special_prices WHERE tenant_id = @T) + (SELECT COUNT(*) FROM item_special_prices WHERE tenant_id = @T)", new { c.T });

    private static async Task<string> RefusedAsync(Func<Task> act) => (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message;
}
