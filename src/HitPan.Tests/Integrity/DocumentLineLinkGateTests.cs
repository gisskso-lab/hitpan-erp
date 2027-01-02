using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HitPan.Application.Services;
using HitPan.Web.Models;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261229 결함 33 · 30 — 전표를 고쳐 저장해도 앞 전표 줄과의 이음 · 줄 번호 · 창고가 지켜지는가. DB 를 쓰지 않는다.
/// </summary>
public sealed class DocumentLineLinkGateTests
{
    private static readonly DocumentLineLink.OldLine[] Old =
    {
        new("L1", "A", "S1"), new("L2", "B", "S2"), new("L3", "C", "S3"), new("L4", "C", "S4"), new("L5", "D", null),
    };

    [Theory(DisplayName = "결함 33 줄 잇기 — 번호가 맞으면 그 줄, 없으면 품목이 하나씩일 때만, 품목이 바뀌면 버림")]
    [InlineData("L1", "A", "L1", "S1")]     // 번호가 온 줄
    [InlineData(null, "A", "L1", "S1")]     // 번호가 빈 줄 · 품목 하나
    [InlineData("", "a", "L1", "S1")]       // 대소문자 차이
    [InlineData("OLD", "A", "L1", "S1")]    // 이미 바뀐 옛 번호 — 빈 것과 같게 본다
    [InlineData("L1", "B", null, null)]     // 품목을 바꾼 줄 — B 는 하나뿐이지만 잇지 않는다
    [InlineData(null, "C", null, null)]     // 옛 전표에 같은 품목이 둘 — 짐작하지 않는다
    [InlineData("L4", "C", "L4", "S4")]     // 둘이어도 번호가 오면 안다
    [InlineData("L5", "D", "L5", null)]     // 앞 전표가 없던 줄
    [InlineData(null, "Z", null, null)]     // 새 품목
    public void Resolve_OneLine(string? lineId, string itemId, string? expectedLine, string? expectedSource)
    {
        var link = Assert.Single(DocumentLineLink.Resolve(Old, new[] { new DocumentLineLink.NewLine(lineId, itemId) }));
        Assert.Equal(expectedLine, link.LineId);
        Assert.Equal(expectedSource, link.SourceLineId);
    }

    [Fact(DisplayName = "결함 33 줄 잇기 — 새 줄에 같은 품목이 둘이면 번호 없는 줄은 안 잇고, 옛 줄 하나를 두 줄이 나눠 갖지 않음")]
    public void Resolve_NeverSharesOldLine()
    {
        var twoBlank = DocumentLineLink.Resolve(Old, new[] { new DocumentLineLink.NewLine(null, "A"), new DocumentLineLink.NewLine(null, "A") });
        Assert.All(twoBlank, x => Assert.Null(x.SourceLineId));

        var sameId = DocumentLineLink.Resolve(Old, new[] { new DocumentLineLink.NewLine("L1", "A"), new DocumentLineLink.NewLine("L1", "A") });
        Assert.Equal(new[] { "S1", null }, sameId.Select(x => x.SourceLineId));
        Assert.Equal(new[] { "L1", null }, sameId.Select(x => x.LineId));
    }

    [Fact(DisplayName = "결함 33 화면 — 연 거래명세서를 고쳐 저장하면 줄 번호와 창고를 되돌려 보냄")]
    public void Screen_SendsLineIdAndWarehouse()
    {
        var line = DeliveryLineModel.FromDetail(
            new DeliveryItemDto { DeliveryItemId = "L1", ItemId = "A", ItemName = "가", Qty = 10m, UnitPrice = 100m, WarehouseId = "W2" }, 1);
        line.Qty = 4m;
        line.ChangeItem("A");   // 같은 품목을 다시 골라도 그대로다

        var sent = line.ToUpdateItem();
        Assert.Equal("L1", sent.DeliveryItemId);
        Assert.Equal("W2", sent.WarehouseId);
        Assert.Equal(4m, sent.Qty);
        Assert.Equal(400m, sent.Amount);
        Assert.Equal("A", sent.ItemId);
    }

    [Fact(DisplayName = "결함 33 화면 — 품목을 바꾼 줄은 줄 번호와 창고를 비움")]
    public void Screen_ChangedItem_DropsLineId()
    {
        var line = DeliveryLineModel.FromDetail(new DeliveryItemDto { DeliveryItemId = "L1", ItemId = "A", Qty = 1m, WarehouseId = "W2" }, 1);
        line.ChangeItem("B");
        var sent = line.ToUpdateItem();
        Assert.Equal("B", sent.ItemId);
        Assert.Null(sent.DeliveryItemId);
        Assert.Null(sent.WarehouseId);

        // 창고를 먼저 정한 새 줄에 품목을 처음 고를 때는 창고를 지우지 않는다.
        var fresh = new DeliveryLineModel { Warehouse = "W3" };
        fresh.ChangeItem("A");
        Assert.Equal("W3", fresh.ToUpdateItem().WarehouseId);
    }

    [Fact(DisplayName = "결함 33 화면 이음 — 거래명세서 화면이 위 함수로 열고 저장하며, 복사본은 줄 번호를 비움")]
    public void Screen_UsesTheMappers()
    {
        var page = SourceText.StripComments(File.ReadAllText(RepoFile("src", "HitPan.Web", "Pages", "Sales", "DeliveryPage.razor")));
        Assert.Contains("DeliveryLineModel.FromDetail(", page);
        Assert.Contains("x.ToUpdateItem()", page);
        var copy = page[page.IndexOf("async Task CopyAsync()", StringComparison.Ordinal)..];
        Assert.Contains("_draft.ResetForCopy();", copy[..copy.IndexOf("private Task AddNew()", StringComparison.Ordinal)]);
        var grid = SourceText.StripComments(File.ReadAllText(RepoFile("src", "HitPan.Web", "Components", "Sales", "DeliveryGrid.razor")));
        Assert.Contains("line.ChangeItem(item.ItemId)", grid);
    }

    private static string RepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "HitPan.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(new[] { dir!.FullName }.Concat(parts).ToArray());
    }

    [Theory(DisplayName = "결함 30 발주 · 매입 화면 — 불러온 전표는 고쳐 저장(PUT), 번호를 지어내지 않고 줄 번호를 되돌려 보냄")]
    [InlineData("PurchaseOrderPage.razor.cs", "api/purchase/orders", "PoItemId")]
    [InlineData("PurchaseReceiptPage.razor.cs", "api/purchase/receipts", "ReceiptItemId")]
    public void PurchasePages_LoadedDocument_IsPut(string file, string url, string lineId)
    {
        var code = SourceText.StripComments(File.ReadAllText(RepoFile("src", "HitPan.Web", "Pages", "Purchase", file)));
        Assert.Matches($@"_?isNew\s*\?\s*await Http\.(PostAsJsonAsync\(""{url}"", request|PostSaveAsync\(""{url}"", request, _draft\.SaveKey)\)\s*:\s*await Http\.PutAsJsonAsync\(\$""{url}/\{{Uri\.EscapeDataString\((_draft\.Id|receiptId)!\)\}}"", request\)", code);
        Assert.DoesNotContain("-API", code);
        Assert.Contains($"DeliveryItemId = it.{lineId}", code);
        Assert.Contains($"{lineId} = x.DeliveryItemId", code);
        Assert.Contains("_draft.ResetForCopy();", code);   // 복사본의 줄 번호는 ResetForCopy 가 비운다(ChainCopy 시험)
    }

    [Fact(DisplayName = "결함 37 매입반품 화면 — 불러온 매입 번호를 보내고, 새 전표 · 복사 · 업체 바꿈이면 비움")]
    public void ReturnPage_SendsSourceReceipt()
    {
        var code = SourceText.StripComments(File.ReadAllText(RepoFile("src", "HitPan.Web", "Pages", "Purchase", "ReturnPage.razor.cs")));
        Assert.Contains("receiptId = _returnType == \"sales_return\" ? null : _sourceReceiptId,", code);
        Assert.Contains("_sourceReceiptId = receiptId;", code);
        Assert.Matches(@"void ClearLoadedReturn\(\)\s*\{[^}]*_sourceReceiptId = null;", code);
        Assert.Matches(@"_draft\.PartnerId, matched\.PartnerId[^;]*\) _sourceReceiptId = null;", code);
        Assert.DoesNotContain("실패: {resp.StatusCode}", code);
    }
}
