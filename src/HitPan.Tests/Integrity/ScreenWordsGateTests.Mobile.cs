using System.Text.RegularExpressions;
using HitPan.Web.Helpers;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>휴대폰 문서 목록의 상태 글 — 따로 적은 표 없이 PC 화면이 쓰는 이름을 그대로 쓴다.</summary>
public sealed partial class ScreenWordsGateTests
{
    private static string MobileStatus(string kind, string status) => kind switch
    {
        "Quotation" => StatusLabel.Quotation(status),
        "PurchaseOrder" => StatusLabel.PurchaseOrder(status),
        "PurchaseReceipt" => StatusLabel.PurchaseReceipt(status),
        "Document" => StatusLabel.Document(status),
        "SalesOrder" => StatusLabel.SalesOrder(status),
        "Delivery" => StatusLabel.Delivery(status),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    [Theory(DisplayName = "휴대폰 목록 상태 🔴 여섯 화면 모두 PC 와 같은 이름을 부르고, 서버가 주는 상태가 영어로 남지 않는다")]
    [InlineData("MobileQuotationPage.razor", "Quotation", "r.Status", "draft,submitted,accepted,rejected,expired,converted")]
    [InlineData("MobilePurchaseOrderPage.razor", "PurchaseOrder", "r.Status", "draft,ordered,partial,received,cancelled")]
    [InlineData("MobilePurchaseReceiptPage.razor", "PurchaseReceipt", "r.Status", "draft,confirmed,cancelled")]
    [InlineData("MobileReturnPage.razor", "Document", "r.Status", "draft,confirmed,canceled")]
    [InlineData("MobileSalesOrderPage.razor", "SalesOrder", "r.Status, r.IsAuto", "draft,confirmed,partial,delivered,closed,cancelled")]
    [InlineData("MobileTaxInvoicePage.razor", "Delivery", "r.Status", "confirmed,invoiced,e-issued")]
    public void 휴대폰_상태(string page, string kind, string args, string statuses)
    {
        foreach (var status in statuses.Split(','))
            Assert.DoesNotMatch("[A-Za-z]", MobileStatus(kind, status));
        Assert.Contains($"StatusText=\"@(r => HitPan.Web.Helpers.StatusLabel.{kind}({args}))\"", Web("Pages", "Mobile", page), StringComparison.Ordinal);
    }

    [Theory(DisplayName = "휴대폰 판매 목록 · 상세 🔴 PC 와 같은 상태 이름을 부르고 따로 적은 표가 없다")]
    [InlineData("MobileSalesPage.razor", "row.Status")]
    [InlineData("MobileSalesDetailPage.razor", "_doc.Status")]
    public void 휴대폰_판매(string page, string arg)
    {
        foreach (var status in new[] { "draft", "confirmed", "invoiced", "e-issued", "cancelled" })
            Assert.DoesNotMatch("[A-Za-z]", StatusLabel.Delivery(status));
        var text = Web("Pages", "Mobile", page);
        Assert.Contains($">@HitPan.Web.Helpers.StatusLabel.Delivery({arg})</span>", text, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"""(확정|초안)""", text);
    }

    [Fact(DisplayName = "휴대폰 목록 상태 🔴 목록은 받은 이름을 그대로 보이고 따로 적은 표가 없다 · 고르는 칸도 같은 말 · 목록을 쓰는 화면이 늘어도 이름을 빠뜨리지 않는다")]
    public void 휴대폰_목록()
    {
        var list = Web("Components", "Mobile", "MobileDocList.razor");
        Assert.Contains(">@StatusText(row)</span>", list, StringComparison.Ordinal);
        Assert.Contains("[Parameter, EditorRequired] public Func<TItem, string>   StatusText", list, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"=>\s*""(확정|초안|취소|발주|발행)""", list);
        foreach (var status in new[] { "draft", "confirmed" })
            Assert.Matches($@"\(""{status}"",\s*HitPan\.Web\.Helpers\.StatusLabel\.Document\(""{status}""\)\)", list);

        var users = Directory.EnumerateFiles(WebRoot(), "*.razor", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"<MobileDocList\b.*?/>", RegexOptions.Singleline).Select(m => m.Value)).ToList();
        Assert.Equal(6, users.Count);
        Assert.All(users, u => Assert.Contains("StatusText=\"@(r => HitPan.Web.Helpers.StatusLabel.", u, StringComparison.Ordinal));
    }
}
