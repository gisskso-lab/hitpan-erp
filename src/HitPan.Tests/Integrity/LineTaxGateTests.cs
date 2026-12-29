using HitPan.Application.Services;
using HitPan.Contracts;
using MySqlConnector;
using Dapper;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>결함 49 — 줄 세금 셈 하나(<see cref="LineTax"/>)와 서버 바로잡기(<see cref="LineTaxNormalizer"/>).</summary>
[Collection("DeviceAndKeyGate")]
public sealed class LineTaxGateTests : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private readonly LegacyBalanceMatchDbFixture _fx;
    public LineTaxGateTests(LegacyBalanceMatchDbFixture fx) => _fx = fx;

    [Theory(DisplayName = "결함 49 면세 · 영세는 세금 0, 과세와 빈 값은 10%")]
    [InlineData("exempt", 0)]
    [InlineData("zero", 0)]
    [InlineData("zero_rate", 0)]
    [InlineData("tax_free", 0)]
    [InlineData(" EXEMPT ", 0)]
    [InlineData("taxable", 2000)]
    [InlineData("", 2000)]
    [InlineData(null, 2000)]
    public void VatOf_ByTaxType(string? taxType, int expected)
    {
        Assert.Equal(expected, LineTax.VatOf(20_000m, taxType));
        Assert.Equal(expected != 0, LineTax.IsTaxable(taxType));
    }

    [Fact(DisplayName = "결함 49 반올림은 소수 둘째 자리 · 5는 올림")]
    public void VatOf_Rounding()
    {
        Assert.Equal(0.01m, LineTax.VatOf(0.05m, "taxable"));
        Assert.Equal(-0.01m, LineTax.VatOf(-0.05m, "taxable"));
        Assert.Equal(123.46m, LineTax.VatOf(1234.55m, "taxable"));
    }

    [Fact(DisplayName = "결함 49 화면이 보낸 세금 바로잡기 — 면세 0 · 과세는 그대로 · 반품은 원래 비율 · 남의 회사 품목은 안 읽음")]
    public async Task NormalizeVat_Rules()
    {
        if (!_fx.Available) { DbGateEnvironment.SkipOrFail(nameof(NormalizeVat_Rules)); return; }
        await using var db = new MySqlConnection(_fx.DbConnString());
        await db.OpenAsync();
        var t = Guid.NewGuid().ToString();
        var other = Guid.NewGuid().ToString();
        var exempt = await CommonJournalGateTests.InsertItemAsync(db, t, "product", "exempt");
        var zero = await CommonJournalGateTests.InsertItemAsync(db, t, "product", "zero_rate");
        var taxable = await CommonJournalGateTests.InsertItemAsync(db, t, "product", "taxable");
        var othersExempt = await CommonJournalGateTests.InsertItemAsync(db, other, "product", "exempt");

        var lines = new[]
        {
            new LineTaxInput(exempt, 20_000m, 2_000m),
            new LineTaxInput(taxable, 30_000m, 2_999m),                       // NormalizeVat_Taxable_KeepsScreenValue
            new LineTaxInput(zero, 10_000m, 1_000m),
            new LineTaxInput(exempt, 10_000m, 0m, 20_000m, 2_000m),           // NormalizeVat_Return_UsesOriginalRatio
            new LineTaxInput(taxable, 10_000m, 1_000m, 20_000m, 0m),          // 옛 줄이 세금 0이었으면 돌려줄 때도 0
            new LineTaxInput(othersExempt, 5_000m, 500m),                     // NormalizeVat_OtherTenantItem_NotRead
            new LineTaxInput(null, 7_000m, 700m),
            new LineTaxInput(exempt, 1_000m, 100m, 0m, 0m),                   // 원래 공급가 0 → 품목의 세금 구분으로
        };

        var vat = await LineTaxNormalizer.NormalizeVatAsync(db, null, t, lines, default);
        Assert.Equal(new[] { 0m, 2_999m, 0m, 1_000m, 0m, 500m, 700m, 0m }, vat);

        await using var tx = await db.BeginTransactionAsync();
        Assert.Equal(vat, await LineTaxNormalizer.NormalizeVatAsync(db, tx, t, lines, default));
        Assert.Empty(await LineTaxNormalizer.NormalizeVatAsync(db, tx, t, Array.Empty<LineTaxInput>(), default));
    }

    [Fact(DisplayName = "결함 49 DB 없이도 — 품목을 안 봐도 되는 줄은 그대로 · 원래 비율")]
    public async Task NormalizeVat_NoItemLookup_NoDb()
    {
        // 품목 조회가 필요 없는 줄만 있으면 DB 를 부르지 않는다(닫힌 연결을 넘겨도 된다).
        await using var closed = new MySqlConnection("Server=127.0.0.1;Port=1;Database=x;User=x");
        var vat = await LineTaxNormalizer.NormalizeVatAsync(closed, null, "t",
            new[] { new LineTaxInput("A", 10_000m, 0m, 20_000m, 2_000m), new LineTaxInput(" ", 7_000m, 700m) }, default);
        Assert.Equal(new[] { 1_000m, 700m }, vat);
    }

    [Theory(DisplayName = "결함 49 전표 셈에 세율을 직접 적은 자리가 없음 — 셈은 LineTax 하나만")]
    [InlineData("HitPan.Application/Services/SalesService.cs")]
    [InlineData("HitPan.Application/Services/PurchaseService.cs")]
    [InlineData("HitPan.Application/Services/BomService.cs")]
    [InlineData("HitPan.Application/Services/PdfRenderService.cs")]
    [InlineData("HitPan.API/Services/DeliveryBatchService.cs")]
    [InlineData("HitPan.Infrastructure/Services/Ai/Tools/CreateDeliveryDraftTool.cs")]
    [InlineData("HitPan.Web/Models/DeliveryModels.cs")]
    [InlineData("HitPan.Web/Models/QuotationModels.cs")]
    public void VoucherServices_HaveNoOwnVatRate(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "HitPan.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var code = File.ReadAllText(Path.Combine(dir!.FullName, "src", file));
        Assert.DoesNotContain("0.1m", code);
        Assert.DoesNotContain("1.1m", code);
    }
}
