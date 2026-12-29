using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using HitPan.Application.Common;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 결함 43 — 전표 · 재고 이송 · 서명 화면의 날짜는 한국 날짜여야 한다(DB 없이 보는 몫).
/// </summary>
/// <remarks>
/// 세계시 날짜는 한국 0 ~ 9시에만 하루 어긋난다. 시계를 못 바꾸므로 셈은 <see cref="BusinessDate.ToKorea"/> 로,
/// 그 셈을 실제로 쓰는지는 글자로 본다. 이송 한 건의 원장 날짜는 <c>StockTransferBusinessDateGateDbTests</c> 가 본다.
/// </remarks>
public sealed class VoucherBusinessDateGateTests
{
    [Theory(DisplayName = "43 한국 날짜 셈 — 날 · 달 · 해가 넘어가는 자리")]
    [InlineData("2026-12-31T14:59:59", "2026-12-31")]
    [InlineData("2026-12-31T15:00:00", "2027-01-01")]
    [InlineData("2026-12-31T15:30:00", "2027-01-01")]
    [InlineData("2026-11-30T23:59:59", "2026-12-01")]
    [InlineData("2026-12-29T00:00:00", "2026-12-29")]
    public void 세계시를_한국_날짜로_바꾼다(string utc, string expected)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        Assert.Equal(expected, BusinessDate.ToKorea(DateTime.Parse(utc, inv)).ToString("yyyy-MM-dd", inv));
    }

    [Fact(DisplayName = "43 오늘 · 지금이 같은 셈을 쓴다")]
    public void 오늘과_지금은_같은_셈이다()
    {
        var before = BusinessDate.ToKorea(DateTime.UtcNow);
        var now = BusinessDate.Now;
        var today = BusinessDate.Today;
        var after = BusinessDate.ToKorea(DateTime.UtcNow);

        Assert.InRange(now, before, after);
        Assert.InRange(today, before.Date, after.Date);
    }

    [Theory(DisplayName = "43 전표 서비스는 세계시를 쓰지 않는다")]
    [InlineData("SalesService.cs")]
    [InlineData("PurchaseService.cs")]
    [InlineData("QuotationService.cs")]
    public void 전표_서비스에_세계시가_없다(string file)
    {
        var code = StripComments(Read("HitPan.Application", "Services", file));

        Assert.DoesNotContain("UtcNow", code);
        Assert.Contains("BusinessDate.", code);
    }

    /// <summary>실사(AdjustStockAsync)는 결함 51 쪽 묶음이 고치므로 그 함수만 뺀다. 그 묶음이 들어오면 빼는 것도 없앤다.</summary>
    [Fact(DisplayName = "43 재고 서비스는 실사 밖에서 세계시를 쓰지 않는다")]
    public void 재고_서비스는_실사_밖에_세계시가_없다()
    {
        var code = StripComments(Read("HitPan.Application", "Services", "StockService.cs"));
        const string head = "    public async Task";
        var parts = code.Split(head);
        Assert.Single(parts, p => p.Contains(" AdjustStockAsync("));   // 뺄 함수를 못 찾으면 이 시험이 뜻을 잃는다
        var rest = string.Concat(parts.Where(p => !p.Contains(" AdjustStockAsync(")));

        Assert.Contains("TransferStockAsync(", rest);
        Assert.DoesNotContain("UtcNow", rest);
    }

    [Fact(DisplayName = "43 서명 완료 화면은 서명 시각을 이 PC 시각으로 바꿔 보인다")]
    public void 서명_완료_화면은_시각을_바꾼다()
    {
        var code = StripComments(Read("HitPan.Web", "Pages", "HR", "LaborContractSignPage.razor"));

        Assert.Contains("_signedAt = esign.SignedAt.ToLocalTime();", code);
    }

    [Fact(DisplayName = "43 서명 이력의 기간 거르기는 보이는 날짜와 같은 날짜로 견준다")]
    public void 서명_이력_거르기는_시각을_바꾼다()
    {
        var code = StripComments(Read("HitPan.Web", "Pages", "HR", "ESignHistoryPage.razor"));

        Assert.DoesNotContain("SignedAt.Date", code);
        Assert.Equal(2, Regex.Matches(code, @"SignedAt\.ToLocalTime\(\)\.Date").Count);
    }

    private static string StripComments(string s) =>
        Regex.Replace(Regex.Replace(s, @"/\*.*?\*/|@\*.*?\*@", "", RegexOptions.Singleline), @"(?m)//.*$", "");

    private static string Read(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "HitPan.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(new[] { dir!.FullName, "src" }.Concat(parts).ToArray()));
    }
}
