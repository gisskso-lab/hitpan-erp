using System;
using System.Linq;
using System.Threading.Tasks;
using HitPan.Application.DTOs.Bom;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261229 결함 47 — 생산 · 해체 분개의 계정과 금액을, DB 없이 진짜 <see cref="BomService"/> 를 돌려 본다.
/// 실제 DB 로 보는 것은 <see cref="BomDisassembleGateTests"/> 의 해체-1 ~ 13.
/// </summary>
/// <remarks>BOM 한 개 = 자재 A 2개(1,000원) + 상품 B 1개(300원). 완제품의 매입단가는 시험마다 정한다.</remarks>
public sealed class BomStockAccountGateTests
{
    [Theory(DisplayName = "결함 47 생산 — 제품 차 / 자재별 집 계정 대, 재공품은 안 쓴다")]
    [InlineData("material", "product", "15000:6900:0|14600:0:6000|50100:0:900")]
    [InlineData("material", "material", "15000:6900:0|14600:0:6900")]
    [InlineData("semi_finished", "product", "15000:6900:0|15000:0:6000|50100:0:900")]
    public async Task Assemble_PostsToProduct(string typeA, string typeB, string expected)
    {
        var db = Book(typeA, typeB, productPrice: 9_999m);
        await Service(db).AssembleAsync(new BomAssembleDto { BomId = "B", ProduceQty = 3m }, "t", "u");
        Assert.Equal(expected, Lines(db));
        Assert.Equal(1, db.Commits);
    }

    [Theory(DisplayName = "결함 47 해체 — 금액은 자재 금액의 합(완제품 단가 0 · 다른 단가 모두 같음)")]
    [InlineData(0)]
    [InlineData(9_999)]
    [InlineData(2_300)]
    public async Task Disassemble_AmountIsMaterialCost(int productPrice)
    {
        var db = Book("material", "product", productPrice);
        await Service(db).DisassembleAsync(new BomAssembleDto { BomId = "B", ProduceQty = 3m }, "t", "u");
        Assert.Equal("14600:6000:0|50100:900:0|15000:0:6900", Lines(db));
    }

    [Theory(DisplayName = "결함 47 해체 — 그 BOM 이 옛 재공품에 남긴 돈을 먼저 빼고 넘는 몫만 제품에서")]
    [InlineData(19_000, "16900:0:6900")]
    [InlineData(6_900, "16900:0:6900")]
    [InlineData(1_000, "15000:0:5900|16900:0:1000")]
    [InlineData(-500, "15000:0:6900")]   // 옛 해체가 더 많이 뺀 BOM
    public async Task Disassemble_OldWorkInProcessFirst(int old, string credit)
    {
        var db = Book("material", "product", 2_300m, old);
        await Service(db).DisassembleAsync(new BomAssembleDto { BomId = "B", ProduceQty = 3m }, "t", "u");
        Assert.Equal("14600:6000:0|50100:900:0|" + credit, Lines(db));
    }

    [Fact(DisplayName = "결함 47 생산 · 해체 — 자재 단가가 모두 0이면 분개를 만들지 않고 재고만 움직인다")]
    public async Task ZeroMaterialCost_NoEntry()
    {
        var db = Book("material", "product", 9_999m, priceA: 0m, priceB: 0m);
        await Service(db).DisassembleAsync(new BomAssembleDto { BomId = "B", ProduceQty = 3m }, "t", "u");
        await Service(db).AssembleAsync(new BomAssembleDto { BomId = "B", ProduceQty = 3m }, "t", "u");
        Assert.Empty(db.WritesTo("INSERT INTO journal_"));
        Assert.Equal(2, db.Commits);
    }

    // ── 받침대 ──────────────────────────────────────────────────────

    private static BomService Service(ScriptedConnection db) => new(db, Mock.Of<IEventPublisher>(), Mock.Of<IAuditService>());

    private static ScriptedConnection Book(string typeA, string typeB, decimal productPrice, decimal oldWorkInProcess = 0m, decimal priceA = 1_000m, decimal priceB = 300m)
    {
        ScriptedConnection? db = null;
        db = new ScriptedConnection((sql, args) =>
            sql.Contains("bh.bom_id AS BomId") ? new("BomId,ProductItemId,BomName", new object?[] { "B", "P", "시험 BOM" })
            : sql.Contains("bi.bom_item_id AS BomItemId") ? new("MaterialItemId,MaterialItemName,Unit,Qty,LossRate,CurrentStock",
                new object?[] { "A", "자재", "EA", 2m, 0m, 1_000m }, new object?[] { "S", "상품", "EA", 1m, 0m, 1_000m })
            : sql.Contains("SELECT warehouse_id FROM warehouses") ? ScriptedRows.One("W")
            : sql.Contains("FROM bom_headers h JOIN items i") ? new("Bom,Active,Product,Deleted", new object?[] { "시험 BOM", true, "제품", false })   // 지우지 않은 BOM · 완제품
            : sql.Contains("SELECT item_id, warehouse_id FROM item_stock") ? new("ItemId,WarehouseId", new object?[] { "P", "W" }, new object?[] { "A", "W" }, new object?[] { "S", "W" })   // 잠글 재고 줄
            : sql.Contains("SELECT warehouse_id, current_qty FROM item_stock") ? new("WarehouseId,Qty", new object?[] { "W", 1_000m })   // 완제품이 창고마다 몇 개
            : sql.Contains("FROM item_stock") ? ScriptedRows.One(1_000m)
            : sql.Contains("COALESCE(purchase_price") ? ScriptedRows.One((string?)(args.GetValueOrDefault("ItemId") ?? args.GetValueOrDefault("Pid")) switch { "A" => priceA, "S" => priceB, _ => productPrice })
            : sql.Contains("SELECT item_id, item_type FROM items") ? new("ItemId,ItemType", new object?[] { "A", typeA }, new object?[] { "S", typeB }, new object?[] { "P", "product" })
            : sql.Contains("SELECT DISTINCT product_item_id") ? ScriptedRows.One("P")
            : sql.Contains("LOCATE(@Mark") ? ScriptedRows.One((string?)args["Mark"] == "(BOM:B)" ? oldWorkInProcess : 0m)
            : sql.Contains("SUM(debit_amount)") ? new("d,c", new object?[] { Sum(db!, "Debit"), Sum(db!, "Credit") })
            : null);
        return db;
    }

    private static decimal Sum(ScriptedConnection db, string side) => db.WritesTo("INSERT INTO journal_lines").Sum(l => (decimal)l[side]!);

    private static string Lines(ScriptedConnection db)
        => string.Join('|', db.WritesTo("INSERT INTO journal_lines").Select(l => $"{l["AccountCode"]}:{l["Debit"]:0}:{l["Credit"]:0}"));
}
