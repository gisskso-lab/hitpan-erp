using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using HitPan.API.Services;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Application.Services.Ai.Tools;
using HitPan.Web.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using ItemListModel = HitPan.Web.Models.ItemListModel;
using LineModel = HitPan.Web.Models.DeliveryLineModel;
using QuoteLine = HitPan.Web.Models.QuotationLineModel;
using BomService = HitPan.Application.Services.BomService;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261229 결함 49 · 60 — 묶음 등록 · 알림 발주 · 대화로 만든 초안 · 전표 화면이 품목의 세금 구분을 따르는지, DB 없이 돌려 본다.
/// 묶음 등록을 실제 DB 로 보는 것은 <c>SalesPurchaseVoucherGateDbTests.Batch.cs</c>.
/// </summary>
public sealed class LineTaxCallersGateTests
{
    private static readonly DateTime Day = new(2026, 11, 10);

    // ── 묶음 등록 ───────────────────────────────────────────────────

    [Fact(DisplayName = "결함 49 묶음 등록 — 면세 줄의 세금은 0, 과세 줄은 화면 값, 전표 세금은 줄의 합")]
    public async Task Batch_ExemptLine_VatZero()
    {
        var db = BatchDb();
        var results = await Batch(db).SaveBatchAsync(new() { Request(Day, ("exempt", null), ("taxable", null), (null, "면세 이름")) });

        Assert.True(Assert.Single(results).Success, results[0].ErrorMessage);
        Assert.Equal(new object?[] { 0m, 2_000m, 0m }, db.WritesTo("INSERT INTO sales_delivery_items").Select(l => l["VatAmount"]));
        Assert.Equal(new object?[] { "exempt", "taxable", "exempt" }, db.WritesTo("INSERT INTO sales_delivery_items").Select(l => l["ItemId"]));
        var head = Assert.Single(db.WritesTo("INSERT INTO sales_deliveries"));
        Assert.Equal((60_000m, 2_000m), ((decimal)head["TotalAmount"]!, (decimal)head["VatAmount"]!));
    }

    [Fact(DisplayName = "결함 60 묶음 등록 — 마감한 달의 전표가 하나라도 있으면 아무것도 안 적고 모두에게 까닭을 알림")]
    public async Task Batch_ClosedMonth_NothingWritten()
    {
        var db = BatchDb(closed: "202610");
        var results = await Batch(db).SaveBatchAsync(new() { Request(Day, ("taxable", null)), Request(new DateTime(2026, 10, 31), ("taxable", null)) });

        Assert.Equal(2, results.Count);
        Assert.All(results, r => { Assert.False(r.Success); Assert.Contains("마감된 기간", r.ErrorMessage); });
        Assert.Empty(db.Writes);
        Assert.Equal((0, 1), (db.Commits, db.Rollbacks));
    }

    private static DeliveryBatchService Batch(ScriptedConnection db)
    {
        var tenant = new Mock<ICurrentTenant>();
        tenant.SetupGet(x => x.TenantId).Returns("T");
        return new DeliveryBatchService(db, tenant.Object);
    }

    private static ScriptedConnection BatchDb(string? closed = null) => new((sql, args) =>
        sql.Contains("FROM monthly_closing") ? ((string?)args["Ym"] == closed ? ScriptedRows.One("closed") : null)
        : sql.Contains("tax_type") ? new("ItemId,TaxType", new object?[] { "exempt", "exempt" }, new object?[] { "taxable", "taxable" })
        : sql.Contains("item_name = @ItemName") ? ScriptedRows.One("exempt")
        : sql.Contains("FROM warehouses") ? ScriptedRows.One("W")
        : sql.Contains("MAX(") ? ScriptedRows.One(0)
        : sql.Contains("FROM items WHERE") ? new("item_name,is_deleted", (closed is null ? new[] { "쌀", "컵" } : ["컵"]).Select(name => new object?[] { name, false }).ToArray())   // 품목이 우리 회사 것이고 지우지 않은 것인지 보는 물음
        : sql.Contains("FROM partners") ? LivePartner
        : null);

    /// <summary>업체가 우리 회사 것이고 지우지 않은 것인지 보는 물음의 답(20261231).</summary>
    private static ScriptedRows LivePartner => new("partner_name,is_deleted", new object?[] { "시험 업체", false });

    private static CreateDeliveryRequest Request(DateTime date, params (string? Id, string? Name)[] lines) => new()
    {
        PartnerId = "P", DeliveryDate = date,
        Items = lines.Select(l => new CreateDeliveryItemRequest { ItemId = l.Id ?? "", ItemName = l.Name, Qty = 1m, UnitPrice = 20_000m, SupplyAmount = 20_000m, VatAmount = 2_000m }).ToList(),
    };

    // ── 알림 발주 ───────────────────────────────────────────────────

    [Theory(DisplayName = "결함 49 자재부족 알림에서 만든 발주 — 면세 품목이면 줄과 전표 세금이 0")]
    [InlineData("exempt", 0)]
    [InlineData("zero", 0)]
    [InlineData("taxable", 1_000)]
    [InlineData(null, 1_000)]
    public async Task AlertOrder_FollowsItemTax(string? taxType, int expected)
    {
        var db = new ScriptedConnection((sql, _) =>
            sql.Contains("FROM stock_alerts sa") ? new("ItemId,ItemName,ShortageQty,AutoOrderPartnerId,AutoOrderQty,PurchasePrice,Status,ItemType,AutoReceiveOnOrder,TaxType,NowQty,SafetyQty,StillShort",
                new object?[] { "I", "자재", 10m, "P", 10m, 1_000m, "pending", "material", false, taxType, 0m, 10m, true })
            : sql.Contains("FROM partners") ? LivePartner
            : null);
        await new BomService(db, Mock.Of<IEventPublisher>(), Mock.Of<IAuditService>()).OrderAlertAsync("A", "T");
        Assert.Equal((decimal)expected, Assert.Single(db.WritesTo("INSERT INTO purchase_orders"))["Vat"]);
        Assert.Equal((decimal)expected, Assert.Single(db.WritesTo("INSERT INTO purchase_order_items"))["Vat"]);
    }

    // ── 대화로 만든 초안 ────────────────────────────────────────────

    [Fact(DisplayName = "결함 49 대화로 만든 거래명세서 초안 — 승인 카드에 저장된 세금(면세 0)과 합계가 보임")]
    public async Task DraftTool_ShowsSavedTax()
    {
        var sales = new Mock<ISalesService>();
        sales.Setup(s => s.CreateDeliveryAsync(It.IsAny<CreateDeliveryRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync(("D", "명-1", (string?)null));
        sales.Setup(s => s.GetDeliveryAsync("D", "T", It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync(new DeliveryDetailDto
        {
            Items = { new DeliveryItemDto { ItemName = "쌀", Qty = 2m, UnitPrice = 10_000m, Amount = 20_000m, VatAmount = 0m } },
        });
        var input = JsonSerializer.SerializeToElement(new { partnerId = "P", items = new[] { new { itemName = "쌀", qty = 2, unitPrice = 10_000 } } });

        var result = await new CreateDeliveryDraftTool(sales.Object, NullLogger<CreateDeliveryDraftTool>.Instance)
            .ExecuteAsync(input, new() { TenantId = "T", UserId = "U" });
        var summary = result.PendingApproval!.Summary;
        Assert.Contains("(부가세 0원)", summary);
        Assert.Contains("합계(부가세 포함): 20,000원", summary);
    }

    // ── 전표 화면 ───────────────────────────────────────────────────

    private static readonly List<ItemListModel> Items = new()
    {
        new() { ItemId = "E", TaxType = "exempt" }, new() { ItemId = "T", TaxType = "taxable" },
    };

    [Fact(DisplayName = "결함 49 전표 화면의 줄 — 면세 · 영세는 세금 0, 과세와 아직 모르는 줄은 10%, 다른 품목으로 바꾸면 구분도 비움")]
    public void ScreenLine_FollowsTaxType()
    {
        static LineModel Line(string? tax) => new() { ItemId = "E", Quantity = 2m, UnitPrice = 10_000m, TaxType = tax };
        Assert.Equal((0m, 20_000m), (Line("exempt").VatAmount, Line("exempt").Total));
        Assert.Equal(0m, Line("zero").VatAmount);
        Assert.Equal(2_000m, Line("taxable").VatAmount);
        Assert.Equal(2_000m, Line(null).VatAmount);
        Assert.Equal(0m, Line("exempt").CloneForRow().VatAmount);

        var line = Line("exempt");
        line.ChangeItem("E");
        Assert.Equal("exempt", line.TaxType);
        line.ChangeItem("T");
        Assert.Null(line.TaxType);

        var quote = new QuoteLine { Qty = 2m, UnitPrice = 10_000m, TaxType = "exempt" };
        quote.RecalculateAmount();
        Assert.Equal((20_000m, 0m), (quote.Amount, quote.VatAmount));
    }

    [Fact(DisplayName = "결함 49 불러온 전표 — 임시저장은 품목을 따르고, 확정된 옛 전표와 반품은 저장된 세금대로 보임")]
    public void LoadedLine_TaxType()
    {
        Assert.Null(LineTaxType.OfVoucher("draft", 2_000m));
        Assert.Equal("taxable", LineTaxType.OfVoucher("confirmed", 2_000m));
        Assert.Equal("exempt", LineTaxType.OfVoucher("confirmed", 0m));

        // 반품 — 원 거래가 있으면 그때의 세금, 없는 임시저장과 0원 줄은 품목을 따른다.
        Assert.Equal("taxable", LineTaxType.OfReturn("draft", 100m, 10m, hasSource: true));
        Assert.Equal("exempt", LineTaxType.OfReturn("draft", 100m, 0m, hasSource: true));
        Assert.Null(LineTaxType.OfReturn("draft", 0m, 0m, hasSource: true));
        Assert.Equal("exempt", LineTaxType.OfReturn("confirmed", 100m, 0m, hasSource: false));
        var returns = new List<LineModel>
        {
            new() { ItemId = "T", Quantity = 1m, UnitPrice = 0m, TaxType = LineTaxType.OfReturn("draft", 0m, 0m, hasSource: false) },       // 과세 품목을 0원으로 임시저장
            new() { ItemId = "E", Quantity = 1m, UnitPrice = 100m, TaxType = LineTaxType.OfReturn("draft", 100m, 10m, hasSource: false) },  // 면세 품목에 10%가 붙은 옛 임시저장
        };
        LineTaxType.Fill(returns, Items);
        returns[0].UnitPrice = 100m;   // 다시 열어 단가를 넣음
        Assert.Equal(new[] { 10m, 0m }, returns.Select(l => l.VatAmount));

        var lines = new List<LineModel>
        {
            new() { ItemId = "E", Quantity = 1m, UnitPrice = 100m },                                              // 임시저장 → 면세
            new() { ItemId = "E", Quantity = 1m, UnitPrice = 100m, TaxType = LineTaxType.OfSource(100m, 10m) },       // 10%로 판 옛 줄 → 그대로
            new() { ItemId = "T", Quantity = 1m, UnitPrice = 100m },
            new() { ItemId = "없음", Quantity = 1m, UnitPrice = 100m },
            new() { IsPlaceholder = true },
        };
        LineTaxType.Fill(lines, Items);
        Assert.Equal(new[] { 0m, 10m, 10m, 10m, 0m }, lines.Select(l => l.VatAmount));
        LineTaxType.Fill(lines, null);   // 상품 목록을 아직 못 읽었어도 멈추지 않는다

        var quote = new List<QuoteLine> { new() { ItemId = "E", Qty = 1m, UnitPrice = 100m } };
        quote[0].RecalculateAmount();
        LineTaxType.Fill(quote, Items);
        Assert.Equal((100m, 0m), (quote[0].Amount, quote[0].VatAmount));
    }

    [Theory(DisplayName = "결함 49 전표 줄 표 여덟이 품목을 고를 때 세금 구분을 함께 담음")]
    [InlineData("Purchase/PurchaseOrderGrid.razor")]
    [InlineData("Purchase/PurchaseReceiptGrid.razor")]
    [InlineData("Purchase/PurchaseReturnGrid.razor")]
    [InlineData("Sales/DeliveryGrid.razor")]
    [InlineData("Sales/QuotationGrid.razor.cs")]
    [InlineData("Sales/SalesOrderGrid.razor")]
    [InlineData("Sales/SalesReturnGrid.razor")]
    [InlineData("Sales/TransactionGrid.razor")]
    public void Grid_TakesTaxType(string file)
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "src", "HitPan.sln"))) dir = dir.Parent;
        Assert.Contains("line.TaxType = item.TaxType;", System.IO.File.ReadAllText(System.IO.Path.Combine(dir!.FullName, "src", "HitPan.Web", "Components", file)));
    }
}
