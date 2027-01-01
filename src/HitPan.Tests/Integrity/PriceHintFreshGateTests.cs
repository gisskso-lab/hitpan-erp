using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HitPan.Web.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>전표에 저절로 들어가는 단가는 늘 지금 값이다. 지우거나 고친 특별단가, 앞 상품의 단가가 들어가면 안 된다(재실측 칸 A3-123).</summary>
public sealed class PriceHintFreshGateTests
{
    [Fact(DisplayName = "단가 안내 — 특별단가를 지우거나 고친 뒤 다시 읽으면 지금 값. 한 번 읽은 옛 단가를 쓰지 않는다")]
    public async Task GetAsync_AfterChange_ReadsNow()
    {
        var service = new PriceHintService(new HttpClient(new Server("9500", "null", "9700")) { BaseAddress = new Uri("http://x/") });

        Assert.Equal(9500m, (await service.GetAsync("p1", "i1", isPurchase: false))!.PartnerSpecialPrice);
        Assert.Null((await service.GetAsync("p1", "i1", isPurchase: false))!.PartnerSpecialPrice);
        Assert.Equal(9700m, (await service.GetAsync("p1", "i1", isPurchase: false))!.PartnerSpecialPrice);
    }

    /// <summary>시험 프로젝트는 화면 부품을 부르지 못해 소스의 글자만 본다. 동작은 재실측에서 본다.</summary>
    [Fact(DisplayName = "단가 말풍선 — 줄의 상품이나 업체가 바뀌면 앞 단가를 지우고, 커서가 올 때마다 다시 읽는다(글자)")]
    public void Cell_RowChanged_DropsOldHint()
    {
        var code = Code("Common/PriceHintCell.razor");

        Assert.DoesNotContain("if (_hint is not null) return;", code);
        Assert.Contains("if (_hintFor != (PartnerId, ItemId)) _hint = null;", code);
        Assert.Contains("if (asked != (PartnerId, ItemId)) return;", code);
    }

    [Theory(DisplayName = "특별단가의 답이 늦게 와도 그 사이 바꾼 품목 · 업체 · 직접 친 단가를 덮지 않는다(글자)")]
    [InlineData("Sales/QuotationGrid.razor.cs")]
    [InlineData("Sales/SalesOrderGrid.razor")]
    [InlineData("Sales/DeliveryGrid.razor")]
    [InlineData("Sales/SalesReturnGrid.razor")]
    [InlineData("Purchase/PurchaseOrderGrid.razor")]
    [InlineData("Purchase/PurchaseReceiptGrid.razor")]
    [InlineData("Purchase/PurchaseReturnGrid.razor")]
    public void Grid_LateAnswer_DoesNotOverwrite(string grid)
    {
        var code = Code(grid);
        var asked = code.IndexOf("var (asked, filled) = (PartnerId, line.UnitPrice);", StringComparison.Ordinal);
        Assert.InRange(asked, 0, code.IndexOf("await HintService.GetAsync(", StringComparison.Ordinal));
        Assert.Contains("(line.ItemId, line.UnitPrice, PartnerId) == (item.ItemId, filled, asked)", code);
    }

    private static string Code(string file)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "src", "HitPan.sln"))) root = root.Parent;
        return File.ReadAllText(Path.Combine(root!.FullName, "src/HitPan.Web/Components", file));
    }

    /// <summary>물을 때마다 다음 특별단가를 답한다.</summary>
    private sealed class Server(params string[] prices) : HttpMessageHandler
    {
        private readonly Queue<string> _left = new(prices);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($"{{\"itemId\":\"i1\",\"partnerSpecialPrice\":{_left.Dequeue()}}}", Encoding.UTF8, "application/json")
            });
    }
}
