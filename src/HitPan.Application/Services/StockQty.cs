namespace HitPan.Application.Services;

/// <summary>
/// 「지금 몇 개」를 묻는 자리가 함께 쓰는 SQL 조각이다(결함 88 · 90).
/// </summary>
/// <remarks>
/// 같은 숫자를 화면마다 다른 식으로 세면 합이 어긋난다. 한 곳에서만 정한다.
/// <list type="bullet">
/// <item>별칭은 정해져 있다 — <c>i</c> = items · <c>q</c> = <see cref="NowByItem"/> · <c>w</c> = warehouses</item>
/// <item>items 와 이을 때는 늘 <c>tenant_id</c> 를 함께 건다</item>
/// <item>「그 기간에 몇 개」는 여기가 아니라 수불 원장(stock_ledger)에서 센다</item>
/// </list>
/// </remarks>
public static class StockQty
{
    /// <summary>상품별 지금 수량(모든 창고 합).</summary>
    public const string NowByItem =
        "SELECT tenant_id, item_id, SUM(current_qty) AS qty FROM item_stock WHERE tenant_id = @TenantId GROUP BY tenant_id, item_id";

    /// <summary>상품 · 창고별 지금 수량.</summary>
    public const string NowByItemWarehouse =
        "SELECT tenant_id, item_id, warehouse_id, SUM(current_qty) AS qty FROM item_stock WHERE tenant_id = @TenantId GROUP BY tenant_id, item_id, warehouse_id";

    /// <summary>상품의 안전재고 값.</summary>
    public const string SafetyValue = "COALESCE(i.safety_stock, i.safe_stock, 0)";

    /// <summary>안전재고가 모자란가 — 같아도 모자란 것으로 본다.</summary>
    public const string IsShort = $"({SafetyValue} > 0 AND COALESCE(q.qty, 0) <= {SafetyValue})";

    /// <summary>보이는 상품 — 지우지 않은 상품(중지 포함) 또는 지웠지만 어느 창고에든 재고가 남은 상품(창고마다 +3 · -3이면 합은 0이어도 남은 것이다).</summary>
    public const string Visible =
        "(COALESCE(i.is_deleted, 0) = 0 OR EXISTS (SELECT 1 FROM item_stock s WHERE s.tenant_id = i.tenant_id AND s.item_id = i.item_id AND s.current_qty <> 0))";

    /// <summary>창고 이름 — 지운 창고는 뒤에 표시를 붙인다.</summary>
    public const string WarehouseLabel =
        "CASE WHEN w.warehouse_id IS NULL THEN '기본창고' WHEN w.is_active = 0 THEN CONCAT(w.wh_name, ' (삭제된 창고)') ELSE w.wh_name END";
}
