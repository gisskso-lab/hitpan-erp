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
        Assert.Equal(expected, LineTax.VatOf(20_000m, taxType, null));
        Assert.Equal(expected != 0, LineTax.IsTaxable(taxType));
    }

    [Theory(DisplayName = "D9 2번 세금은 원 단위 — 회사가 고른 끝전대로, 판매와 반품은 크기가 같음")]
    [InlineData("round", 1_235)]
    [InlineData("truncate", 1_234)]
    [InlineData("floor", 1_234)]
    [InlineData("ceil", 1_235)]
    [InlineData(null, 1_235)]
    [InlineData("모르는 값", 1_235)]
    public void VatOf_WonUnit_ByMode(string? mode, int expected)
    {
        Assert.Equal(expected, LineTax.VatOf(12_345m, "taxable", mode));      // 10% = 1,234.5
        Assert.Equal(-expected, LineTax.VatOf(-12_345m, "taxable", mode));    // 더하면 0원으로 지워진다
        Assert.Equal(0m, LineTax.VatOf(12_345m, "exempt", mode));
        Assert.Equal(1_000m, LineTax.VatOf(10_000m, "taxable", mode));        // 딱 떨어지면 설정과 상관없다
    }

    [Fact(DisplayName = "결함 49 화면이 보낸 세금 바로잡기 — 면세 0 · 과세는 1원 넘게 다르면 받은 값 · 반품은 원래 비율 · 남의 회사 품목은 안 읽음")]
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
            new LineTaxInput(taxable, 30_000m, 2_990.4m),                     // 서버 셈(3,000)과 1원 넘게 다르면 받은 값을 원 단위로
            new LineTaxInput(taxable, 30_000m, 2_999m),                       // 1원 차이는 다른 끝전으로 셈한 것 → 서버 셈
            new LineTaxInput(zero, 10_000m, 1_000m),
            new LineTaxInput(exempt, 10_000m, 0m, 20_000m, 2_000m),           // NormalizeVat_Return_UsesOriginalRatio
            new LineTaxInput(taxable, 10_000m, 1_000m, 20_000m, 0m),          // 옛 줄이 세금 0이었으면 돌려줄 때도 0
            new LineTaxInput(othersExempt, 5_000m, 500m),                     // NormalizeVat_OtherTenantItem_NotRead
            new LineTaxInput(null, 7_000m, 700m),
            new LineTaxInput(null, 12_345m, 1_234m),                          // 품목을 모르는 줄도 1원 차이는 서버 셈
            new LineTaxInput(null, 5m, 0m),                                   // 품목을 모르고 세금이 0이면 0
            new LineTaxInput(exempt, 1_000m, 100m, 0m, 0m),                   // 원래 공급가 0 → 품목의 세금 구분으로
        };

        var vat = await LineTaxNormalizer.NormalizeVatAsync(db, null, t, lines, default);
        Assert.Equal(new[] { 0m, 2_990m, 3_000m, 0m, 1_000m, 0m, 500m, 700m, 1_235m, 0m, 0m }, vat);

        await using var tx = await db.BeginTransactionAsync();
        Assert.Equal(vat, await LineTaxNormalizer.NormalizeVatAsync(db, tx, t, lines, default));
        Assert.Empty(await LineTaxNormalizer.NormalizeVatAsync(db, tx, t, Array.Empty<LineTaxInput>(), default));
    }

    [Fact(DisplayName = "D9 2번 회사마다 고른 끝전으로 셈함 — 다른 끝전으로 셈한 화면이 보내도 바로잡고, 남의 회사 설정은 안 읽음")]
    public async Task NormalizeVat_UsesTenantSetting()
    {
        if (!_fx.Available) { DbGateEnvironment.SkipOrFail(nameof(NormalizeVat_UsesTenantSetting)); return; }
        await using var db = new MySqlConnection(_fx.DbConnString());
        await db.OpenAsync();
        async Task<decimal> VatFor(string? mode, decimal sent)
        {
            var t = Guid.NewGuid().ToString();
            if (mode is not null) await db.ExecuteAsync("INSERT INTO tenant_settings (tenant_id, vat_round_type) VALUES (@t, @mode)", new { t, mode });
            var item = await CommonJournalGateTests.InsertItemAsync(db, t, "product", "taxable");
            return Assert.Single(await LineTaxNormalizer.NormalizeVatAsync(db, null, t, new[] { new LineTaxInput(item, 12_345m, sent) }, default));
        }

        foreach (var sent in new[] { 1_234m, 1_234.5m, 1_235m })
        {
            Assert.Equal(1_234m, await VatFor("truncate", sent));
            Assert.Equal(1_235m, await VatFor("round", sent));
            Assert.Equal(1_235m, await VatFor(null, sent));   // 설정 줄이 없는 회사
        }
    }

    [Fact(DisplayName = "결함 49 품목을 안 봐도 되는 줄만 있으면 품목을 찾지 않음 · 원래 비율")]
    public async Task NormalizeVat_NoItemLookup()
    {
        // 20261230 D9 2번 — 끝전 설정은 늘 한 번 읽는다. 그래서 「DB 를 안 부른다」가 아니라 「품목 조회를 안 한다」를 본다.
        var asked = new List<string>();
        var db = new ScriptedConnection((sql, _) => { asked.Add(sql); return null; });
        var vat = await LineTaxNormalizer.NormalizeVatAsync(db, null, "t",
            new[] { new LineTaxInput("A", 10_000m, 0m, 20_000m, 2_000m), new LineTaxInput(" ", 7_000m, 700m) }, default);
        Assert.Equal(new[] { 1_000m, 700m }, vat);
        Assert.Contains("vat_round_type", Assert.Single(asked));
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
    [InlineData("HitPan.Web/Components/Purchase/PurchaseOrderList.razor.cs")]
    [InlineData("HitPan.Web/Components/Purchase/PurchaseReceiptList.razor.cs")]
    [InlineData("HitPan.Web/Components/Sales/SalesOrderList.razor.cs")]
    public void VoucherServices_HaveNoOwnVatRate(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "HitPan.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var code = File.ReadAllText(Path.Combine(dir!.FullName, "src", file));
        Assert.DoesNotContain("0.1m", code);
        Assert.DoesNotContain("1.1m", code);
        Assert.DoesNotContain("/ 11", code);   // 합계를 11 로 나눠 짐작하면 면세만 고른 합계에도 부가세가 보인다
    }
}
