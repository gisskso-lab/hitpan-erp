using System.Text.Json.Serialization;

namespace HitPan.Web.Models;

/// <summary>
/// 재고 이송 이력 한 줄 — 서버가 주는 이름 그대로 읽는다(20261230 결함 89).
/// 이송 화면과 이송 현황이 함께 쓴다. 화면이 다른 이름(Handler)으로 읽어 옮긴 사람이 비어 있었다.
/// </summary>
public class StockTransferRow
{
    public DateTime TransferDate { get; set; }
    public string ItemName { get; set; } = "";
    public string? Spec { get; set; }
    public string FromWarehouse { get; set; } = "";
    public string ToWarehouse { get; set; } = "";
    public decimal Qty { get; set; }
    public string? Memo { get; set; }
    public string? CreatedBy { get; set; }

    public string DateText => TransferDate.ToString("yyyy-MM-dd");
}

/// <summary>창고별 지금 수량 한 줄(<c>api/stock/balance</c>).</summary>
public class StockBalanceRow
{
    public string ItemId { get; set; } = "";
    public string WarehouseId { get; set; } = "";
    public decimal CurrentQty { get; set; }
}

/// <summary>이송 화면의 창고 한 칸.</summary>
public class TransferWarehouse
{
    [JsonPropertyName("warehouseId")]
    public string Code { get; set; } = "";

    [JsonPropertyName("whName")]
    public string Name { get; set; } = "";

    public bool IsActive { get; set; } = true;

    /// <summary>보내는 창고 칸에 보이는 이름 — 지웠지만 재고가 남은 창고는 표시를 붙인다(결함 91).</summary>
    public string FromLabel => IsActive ? Name : $"{Name} (삭제된 창고)";
}

/// <summary>이송 화면의 고르기 규칙(결함 89). 상품은 이름이 아니라 번호로 맞춘다 — 이름이 같은 상품이 둘일 수 있다.</summary>
public static class StockTransferPick
{
    /// <summary>그 상품이 그 창고에 지금 몇 개 있나. 줄이 없으면 0이다.</summary>
    public static decimal AvailableQty(IEnumerable<StockBalanceRow> rows, string itemId, string warehouseId)
        => rows.Where(r => Same(r.ItemId, itemId) && Same(r.WarehouseId, warehouseId)).Sum(r => r.CurrentQty);

    /// <summary>그 상품이 가장 많이 있는 창고(양수 먼저). 고를 수 있는 창고 가운데 없으면 null.</summary>
    public static string? BestFrom(IEnumerable<StockBalanceRow> rows, string itemId, IReadOnlyCollection<TransferWarehouse> warehouses)
        => rows.Where(r => Same(r.ItemId, itemId))
            .OrderByDescending(r => r.CurrentQty > 0)
            .ThenByDescending(r => r.CurrentQty)
            .Select(r => warehouses.FirstOrDefault(w => Same(w.Code, r.WarehouseId))?.Code)
            .FirstOrDefault(code => code is not null);

    /// <summary>품목 칸의 글 — 같은 이름이 또 있을 때만 코드를 붙여 가른다.</summary>
    public static string ItemLabel(ItemListModel item, IReadOnlySet<string> sameNames)
        => (sameNames.Contains(item.ItemName) ? $"{item.ItemName} [{item.ItemCode}]" : item.ItemName)
            + (item.IsDeleted ? " (삭제된 상품)" : "");   // 실사에만 온다(결함 91)

    /// <summary>둘 이상이 함께 쓰는 이름들. 상품이 많아도 한 번만 센다.</summary>
    public static HashSet<string> SameNames(IEnumerable<ItemListModel> items)
        => items.GroupBy(i => i.ItemName, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)
            .Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
