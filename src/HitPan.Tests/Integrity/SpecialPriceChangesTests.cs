using System.Text.RegularExpressions;
using HitPan.Web.Models;
using HitPan.Web.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 업체 특별단가 [저장]은 <b>새 줄과 값이 바뀐 줄만</b> 보낸다 (DF-E-035-⑵).
/// </summary>
/// <remarks>
/// 서버는 받은 줄을 켠다. 모든 줄을 보내면, 화면을 열어 둔 사이 다른 사람이 지운 단가가 되살아난다.
/// 앞 시험들은 제품이 쓰는 고르는 함수를 <b>실제로 불러</b> 잰다. 맨 끝 하나만 화면 글자를 읽어
/// 화면이 그 함수를 거치는지 본다. 브라우저로 눌러 본 것은 아니다.
/// </remarks>
public sealed class SpecialPriceChangesTests
{
    private static SpecialPriceItem Row(string id) => new()
    {
        Id = id,
        ItemId = "item-" + id,
        ItemName = "품목 " + id,
        Spec = "10mm",
        Unit = "EA",
        SpecialPrice = 900m,
        StdPrice = 1000m,
        PriceType = "fixed",
        DiscountRate = null,
        LastSupplyDate = new DateTime(2026, 12, 1)
    };

    [Fact]
    public void Y만_바꾸면_X는_안_보낸다()
    {
        var rows = new List<SpecialPriceItem> { Row("X"), Row("Y") };
        var originals = SpecialPriceChanges.Remember(rows);

        rows[1].SpecialPrice = 850m;

        var picked = SpecialPriceChanges.PickToSave(rows, originals);
        Assert.Equal(new[] { "Y" }, picked.Select(r => r.Id));
    }

    [Fact]
    public void 새_줄은_보낸다()
    {
        var rows = new List<SpecialPriceItem> { Row("X") };
        var originals = SpecialPriceChanges.Remember(rows);

        var added = Row(string.Empty);
        rows.Add(added);

        Assert.Same(added, Assert.Single(SpecialPriceChanges.PickToSave(rows, originals)));
    }

    [Fact]
    public void 안_바꾸면_0줄이다()
    {
        var rows = new List<SpecialPriceItem> { Row("X"), Row("Y") };
        var originals = SpecialPriceChanges.Remember(rows);

        Assert.Empty(SpecialPriceChanges.PickToSave(rows, originals));
    }

    [Theory]
    [InlineData("규격")]
    [InlineData("단위")]
    [InlineData("특별단가")]
    [InlineData("표준단가")]
    [InlineData("단가유형")]
    [InlineData("할인율")]
    [InlineData("최종납품")]
    public void 일곱_칸은_하나만_바꿔도_보낸다(string column)
    {
        var rows = new List<SpecialPriceItem> { Row("X"), Row("Y") };
        var originals = SpecialPriceChanges.Remember(rows);

        var y = rows[1];
        switch (column)
        {
            case "규격": y.Spec = "12mm"; break;
            case "단위": y.Unit = "BOX"; break;
            case "특별단가": y.SpecialPrice = 900.01m; break;
            case "표준단가": y.StdPrice = 1100m; break;
            case "단가유형": y.PriceType = "discount"; break;
            case "할인율": y.DiscountRate = 0m; break;
            case "최종납품": y.LastSupplyDate = null; break;
            default: Assert.Fail($"모르는 칸: {column}"); break;
        }

        Assert.Same(y, Assert.Single(SpecialPriceChanges.PickToSave(rows, originals)));
    }

    /// <summary>칸을 눌렀다 나오면 「없음」이 빈 글자로 바뀔 수 있다. 사람이 바꾼 값이 아니므로 보내지 않는다.</summary>
    [Fact]
    public void 없음과_빈_글자_그리고_소수_자릿수만_다른_금액은_바뀐_것이_아니다()
    {
        var row = Row("X");
        row.Spec = null;
        row.Unit = null;
        row.SpecialPrice = 900.0000m;
        var rows = new List<SpecialPriceItem> { row };
        var originals = SpecialPriceChanges.Remember(rows);

        row.Spec = string.Empty;
        row.Unit = string.Empty;
        row.SpecialPrice = 900m;

        Assert.Empty(SpecialPriceChanges.PickToSave(rows, originals));
    }

    [Fact]
    public void 고쳤다가_되돌린_줄은_안_보낸다()
    {
        var rows = new List<SpecialPriceItem> { Row("X") };
        var originals = SpecialPriceChanges.Remember(rows);

        rows[0].SpecialPrice = 1m;
        rows[0].SpecialPrice = 900m;

        Assert.Empty(SpecialPriceChanges.PickToSave(rows, originals));
    }

    /// <summary>저장 뒤 다시 불러온 목록으로 원래 값을 새로 적으면, 된 줄은 0줄이고 안 된 줄은 다시 고치면 나간다.</summary>
    [Fact]
    public void 일부만_저장된_뒤_다시_불러와도_원래_값이_서버_값과_같다()
    {
        // 서버: X 는 850 으로 저장됨, Y 는 실패해 900 그대로.
        var savedX = Row("X");
        savedX.SpecialPrice = 850m;
        var reloaded = new List<SpecialPriceItem> { savedX, Row("Y") };
        var originals = SpecialPriceChanges.Remember(reloaded);

        Assert.Empty(SpecialPriceChanges.PickToSave(reloaded, originals));

        reloaded[1].SpecialPrice = 850m;
        Assert.Equal("Y", Assert.Single(SpecialPriceChanges.PickToSave(reloaded, originals)).Id);
    }

    /// <summary>화면 이음(글자) — 보내는 고리가 고른 줄을 돌고, 목록을 받는 길마다 원래 값을 새로 적는다.</summary>
    [Fact]
    public void 화면은_고른_줄만_보내고_목록을_받을_때마다_원래_값을_적는다()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "src")))
        {
            dir = Directory.GetParent(dir)?.FullName;
        }

        Assert.NotNull(dir);
        var page = File.ReadAllText(Path.Combine(
            dir!, "src", "HitPan.Web", "Pages", "Partners", "SpecialPricePage.razor"));
        var code = string.Join('\n', page.Split('\n')
            .Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));

        Assert.Matches(@"var changed = SpecialPriceChanges\.PickToSave\(ready, _originals\);", code);
        Assert.Matches(@"foreach \(var item in changed\)\s*\{\s*var reason = await SpService\.SaveWithMessageAsync\(", code);
        Assert.Single(Regex.Matches(code, @"SpService\.Save\w*Async\("));

        // 20261230 결함 97 — 목록을 받는 곳은 둘이다(통째로 받기 · 못 저장한 줄의 적은 값을 남기고 받기). 둘 다 그 자리에서 원래 값을 적는다.
        Assert.DoesNotContain("SpService.GetAsync(", code, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Matches(code, @"var rows = await SpService\.TryGetAsync\(SelectedPartnerId\);").Count);
        Assert.Matches(@"Items = rows;\s*_originals = SpecialPriceChanges\.Remember\(rows\);", code);
        Assert.Matches(@"if \(rows is null\) return;\s*_originals = SpecialPriceChanges\.Remember\(rows\);\s*Items = SpecialPriceChanges\.KeepTyped\(rows, notSaved\);", code);
    }
}
