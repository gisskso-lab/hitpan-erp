using System.Net;
using System.Text;
using HitPan.API.Controllers;
using HitPan.Application.DTOs.Settings;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Contracts;
using HitPan.Web.Models;
using HitPan.Web.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>화면의 끝전 설정은 한 자리(<see cref="VatRounding.Current"/>)에 담긴다. 바꾸는 시험이 다른 시험의 셈에 섞이지 않게 혼자 돌린다.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class VatRoundingScreenCollection
{
    public const string Name = "VatRoundingScreen";
}

/// <summary>20261230 D9 2번 — 화면의 공급가 · 세금 셈이 서버와 같고, 저장된 금액은 고치기 전까지 그대로 보인다. DB 없이 돈다.</summary>
[Collection(VatRoundingScreenCollection.Name)]
public sealed class VatRoundingScreenGateTests : IDisposable
{
    public void Dispose() => VatRounding.Set(null);

    [Theory(DisplayName = "D9 2번 화면과 서버의 세금이 같음 — 공급가 30가지 × 반올림 · 버림, 수량이 음수인 반품 줄도")]
    [InlineData("round")]
    [InlineData("truncate")]
    public async Task WebAndServer_SameVat(string mode)
    {
        VatRounding.Set(mode);
        var db = new ScriptedConnection((sql, _) =>
            sql.Contains("vat_round_type") ? ScriptedRows.One(mode)
            : sql.Contains("tax_type") ? new("ItemId,TaxType", new object?[] { "I", "taxable" })
            : null);
        for (var i = 1; i <= 30; i++)
        {
            foreach (var sign in new[] { 1m, -1m })
            {
                var line = new DeliveryLineModel { ItemId = "I", Quantity = sign * i, UnitPrice = 11m * i + 4m, TaxType = "taxable" };
                var quote = new QuotationLineModel { ItemId = "I", Quantity = sign * i, UnitPrice = 11m * i + 4m, TaxType = "taxable" };
                quote.RecalculateAmount();
                var server = Assert.Single(await LineTaxNormalizer.NormalizeVatAsync(db, null, "T", new[] { new LineTaxInput("I", line.Amount, line.VatAmount) }, default));

                Assert.Equal(LineTax.VatOf(line.Amount, "taxable", mode), line.VatAmount);
                Assert.Equal((line.Amount, line.VatAmount, line.VatAmount), (quote.Amount, server, quote.VatAmount));
                Assert.Equal(decimal.Truncate(line.VatAmount), line.VatAmount);
            }
        }
    }

    [Fact(DisplayName = "D9 2번 저장된 금액(마지막 반품 333 · 34)은 그대로 보이고, 수량을 고치면 다시 셈하고, 되돌리면 다시 저장된 값")]
    public void SavedAmount_ShownUntilEdited()
    {
        var line = new DeliveryLineModel { ItemId = "I", Quantity = 1m, UnitPrice = 333m, TaxType = "taxable" }.WithSaved(333m, 34m);
        Assert.Equal((333m, 34m, 367m), (line.Amount, line.VatAmount, line.Total));
        line.Quantity = 2m;
        Assert.Equal((666m, 67m), (line.Amount, line.VatAmount));
        line.Quantity = 1m;
        Assert.Equal(34m, line.VatAmount);
        Assert.Equal(33m, line.CloneForRow().VatAmount);   // 복사한 줄은 새 줄이다
        line.ItemId = "J";
        Assert.Equal(33m, line.VatAmount);

        var back = new DeliveryLineModel { ItemId = "I", Quantity = -1m, UnitPrice = 333.33m, TaxType = "taxable" }.WithSaved(-334m, -34m);
        Assert.Equal((-334m, -34m), (back.Amount, back.VatAmount));
    }

    [Fact(DisplayName = "D9 2번 저장된 옛 세금 123.45 는 설정을 바꿔도 그대로 · 저장 뒤 면세로 바뀐 품목은 0 · 0으로 저장된 과세 품목은 다시 셈함 · 견적은 할인율도 봄")]
    public void SavedVat_FollowsTaxType()
    {
        VatRounding.Set(LineTax.Truncate);
        DeliveryLineModel Line(string? type, decimal vat) => new DeliveryLineModel { ItemId = "I", Quantity = 1m, UnitPrice = 1_234.5m, TaxType = type }.WithSaved(1_234.5m, vat);
        Assert.Equal((123.45m, 123.45m, 0m, 123m), (Line("taxable", 123.45m).VatAmount, Line(null, 123.45m).VatAmount, Line("exempt", 123.45m).VatAmount, Line("taxable", 0m).VatAmount));

        var quote = new QuotationLineModel { ItemId = "I", Quantity = 1m, UnitPrice = 1_000m, DiscountRate = 10m }.WithSaved(900m, 91m);
        quote.RecalculateAmount();
        Assert.Equal((900m, 91m), (quote.Amount, quote.VatAmount));
        quote.DiscountRate = 0m;
        quote.RecalculateAmount();
        Assert.Equal((1_000m, 100m), (quote.Amount, quote.VatAmount));
    }

    [Fact(DisplayName = "견적: 틀린 금액으로 저장된 줄은 그대로 보이고, 수량을 고쳤다가 되돌리면 단가 × 수량으로 다시 셈")]
    public void WrongSavedQuotationAmount_FixedByEditingBack()
    {
        var quote = new QuotationLineModel { ItemId = "I", Quantity = 5m, UnitPrice = 2_000m, TaxType = "taxable" }.WithSaved(50_000m, 5_000m);
        quote.RecalculateAmount();
        Assert.Equal((50_000m, 5_000m), (quote.Amount, quote.VatAmount));
        quote.Quantity = 6m;
        quote.RecalculateAmount();
        quote.Quantity = 5m;
        quote.RecalculateAmount();
        Assert.Equal((10_000m, 1_000m), (quote.Amount, quote.VatAmount));
    }

    [Fact(DisplayName = "D9 2번 화면이 회사 설정을 읽어 셈에 씀 — 못 읽으면 앞 회사 값이 남지 않고 「반올림」")]
    public async Task Screen_LoadsMode()
    {
        Assert.Equal(LineTax.Truncate, await VatRounding.LoadAsync(Api(_ => Reply(200, "{\"vatRoundType\":\"truncate\"}")), NullLogger.Instance));
        Assert.Equal(LineTax.Truncate, VatRounding.Current);
        Assert.Null(await VatRounding.LoadAsync(Api(_ => Reply(500, "")), NullLogger.Instance));
        Assert.Equal(LineTax.Round, VatRounding.Current);

        Assert.True(await VatRounding.SaveAsync(Api(r => Reply(r.RequestUri!.AbsolutePath == "/api/settings/vat-rounding" && r.Method == HttpMethod.Put ? 200 : 404, "")), NullLogger.Instance, LineTax.Truncate));
        Assert.Equal(LineTax.Truncate, VatRounding.Current);
        Assert.False(await VatRounding.SaveAsync(Api(_ => Reply(403, "")), NullLogger.Instance, LineTax.Round));
        Assert.Equal(LineTax.Truncate, VatRounding.Current);   // 저장 못 했으면 그대로
    }

    [Theory(DisplayName = "D9 2번 회사 정보에 켜 둘 단추 — 저장된 옛 값도 실제 셈과 같은 쪽, 둘로 나타낼 수 없는 「올림」만 비움")]
    [InlineData("round", "round")]
    [InlineData("truncate", "truncate")]
    [InlineData("floor", "truncate")]
    [InlineData(" FLOOR ", "truncate")]
    [InlineData("ceil", null)]
    [InlineData("모르는 값", "round")]
    [InlineData("", "round")]
    public void ChoiceOf_MatchesCalculation(string saved, string? shown)
    {
        Assert.Equal(shown, VatRounding.ChoiceOf(saved));
        var amounts = Enumerable.Range(-30, 61).Select(n => n / 10m).ToList();
        foreach (var choice in new[] { LineTax.Round, LineTax.Truncate })
            Assert.Equal(choice == shown, amounts.All(a => LineTax.ToWon(a, saved) == LineTax.ToWon(a, choice)));
    }

    [Fact(DisplayName = "D9 2번 회사 정보 화면 — 실제 셈과 같은 단추를 켜고, 「올림」이면 지금 셈을 글로 알림(글자)")]
    public void CompanyInfo_ShowsRealMode()
    {
        var page = Web("Pages/Settings/UserInfoPage.razor");
        Assert.Contains("Value=\"VatRoundChoice\" ValueChanged=\"OnVatRoundChangedAsync\"", page);
        Assert.Contains("@if (_vatRound is not null && VatRoundChoice is null)", page);
        Assert.Contains("지금은 1원 미만을 올려서 셈합니다.", page);
        Assert.Contains("VatRoundChoice => _vatRound is null ? null : VatRounding.ChoiceOf(_vatRound);", Web("Pages/Settings/UserInfoPage.razor.cs"));
    }

    [Theory(DisplayName = "D9 2번 바꾸는 주소는 「반올림 · 버림」만 받음 — 다른 값은 알아들을 글로 거절하고 저장하지 않음")]
    [InlineData("round", true)]
    [InlineData("truncate", true)]
    [InlineData("floor", false)]
    [InlineData("ROUND", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public async Task SaveAddress_TakesTwoValues(string? mode, bool ok)
    {
        var service = new Mock<ISettingsService>();
        var api = new SettingsController(service.Object, NullLogger<SettingsController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { Items = { ["TenantId"] = "T" } } },
        };

        var result = await api.SaveVatRounding(new VatRoundingDto { VatRoundType = mode }, default);

        if (ok) Assert.IsType<OkResult>(result);
        else Assert.Contains("「반올림」과 「버림」 중 하나를 골라 주세요.", Assert.IsType<BadRequestObjectResult>(result).Value!.ToString());
        service.Verify(s => s.SaveVatRoundingAsync("T", mode!, It.IsAny<CancellationToken>()), Times.Exactly(ok ? 1 : 0));
        service.Verify(s => s.SaveAsync(It.IsAny<UpdateTenantSettingsDto>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ── 화면 파일(그려 볼 수 없어 글로 본다) ───────────────────────

    [Theory(DisplayName = "D9 2번 전표 화면 일곱은 열 때마다 회사 설정을 먼저 읽음")]
    [InlineData("Purchase/PurchaseOrderPage.razor.cs")]
    [InlineData("Purchase/PurchaseReceiptPage.razor.cs")]
    [InlineData("Purchase/ReturnPage.razor.cs")]
    [InlineData("Sales/DeliveryPage.razor")]
    [InlineData("Sales/QuotationPage.razor.cs")]
    [InlineData("Sales/SalesOrderPage.razor.cs")]
    [InlineData("Sales/SalesReturnPage.razor.cs")]
    public void VoucherScreens_LoadModeFirst(string page)
    {
        var code = Web("Pages/" + page);
        var start = code.IndexOf("Task OnInitializedAsync()", StringComparison.Ordinal);
        Assert.True(start > 0);
        Assert.StartsWith("await SettingsSvc.LoadVatRoundingAsync();", code[(code.IndexOf('{', start) + 1)..].TrimStart());
    }

    [Theory(DisplayName = "D9 2번 반품 화면 둘은 저장한 뒤 저장된 값을 다시 읽음 — 마지막 반품의 34 가 바로 보임")]
    [InlineData("Purchase/ReturnPage.razor.cs")]
    [InlineData("Sales/SalesReturnPage.razor.cs")]
    public void ReturnScreens_ReloadAfterSave(string page)
    {
        var code = Web("Pages/" + page);
        var start = code.IndexOf("private async Task SaveAsync()", StringComparison.Ordinal);
        var save = code[start..code.IndexOf("_isSaving = false;", start, StringComparison.Ordinal)];
        var reload = save.IndexOf("await LoadReturnAsync(_draft.Id, isSalesReturn, announce: false);", StringComparison.Ordinal);
        Assert.True(reload > save.IndexOf("PutAsJsonAsync", StringComparison.Ordinal), "저장한 뒤에 다시 읽어야 한다");
    }

    [Fact(DisplayName = "D9 2번 로그아웃하면 끝전 설정을 비움 · 현금과 카드로 반씩 나누면 원 단위이고 합이 총액")]
    public void Logout_Clears_And_CashCard_AddsUp()
    {
        Assert.Contains("VatRounding.Set(null);", Web("Services/AuthService.cs"));
        var page = Web("Pages/Sales/DeliveryPage.razor");
        Assert.Contains("_summary.CashAmount = HitPan.Contracts.LineTax.WonSupply(_summary.TotalAmount * 0.5m);", page);
        Assert.Contains("_summary.CardAmount = _summary.TotalAmount - _summary.CashAmount;", page);
    }

    private static string Web(string file) =>
        File.ReadAllText(Path.Combine(StaffPermissionDoorGateTests.RepoRoot(), "src", "HitPan.Web", file)).Replace("\r\n", "\n");

    private static HttpResponseMessage Reply(int status, string body) =>
        new((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static HttpClient Api(Func<HttpRequestMessage, HttpResponseMessage> answer) =>
        new(new Answering(answer)) { BaseAddress = new Uri("http://localhost") };

    private sealed class Answering(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(answer(request));
    }
}
