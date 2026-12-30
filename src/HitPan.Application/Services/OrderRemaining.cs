using System.Data;
using Dapper;

namespace HitPan.Application.Services;

/// <summary>
/// 발주 · 수주 줄마다 아직 안 받은(안 나간) 수량을 세는 한 곳(20261230). 전환 · 고쳐 저장 · 전표 상태 · 현황이 모두 이것을 쓴다.
/// </summary>
/// <remarks>
/// 그 발주(수주)의 확정한 매입명세서(거래명세서)에 든 같은 품목은, 고칠 때 새로 더해 줄끼리 안 이어졌어도 받은(나간) 것으로 센다.
/// 어느 줄의 것인지는 전표에 적지 않는다(<see cref="DocumentLineLink"/> ③ — 모르면 잇지 않는다). 셀 때만 줄 번호 차례로 남은 줄부터 채운다.
/// 남은 줄만 나온다 — 결과에 없는 줄은 남은 수량이 0이다. 안 이어진 줄이 없으면 「시킨 수량 − 받은 수량」 그대로다.
/// 쓸 때 @TenantId 와 @OrderId(한 장만 셀 때의 번호 · 모두 세려면 null)를 넘긴다.
/// </remarks>
internal static class OrderRemaining
{
    /// <summary>발주 줄(<c>po_item_id</c>)의 남은 수량(<c>left_qty</c>).</summary>
    internal const string Purchase = """
        SELECT o.po_item_id, o.left_before - GREATEST(0, COALESCE(u.qty, 0) - o.ahead) AS left_qty
          FROM (SELECT oi.po_item_id, oi.po_id, oi.item_id, oi.ordered_qty - oi.received_qty AS left_before,
                       SUM(oi.ordered_qty - oi.received_qty) OVER (PARTITION BY oi.po_id, oi.item_id ORDER BY oi.po_item_id)
                         - (oi.ordered_qty - oi.received_qty) AS ahead
                  FROM purchase_order_items oi
                 WHERE oi.tenant_id = @TenantId AND (@OrderId IS NULL OR oi.po_id = @OrderId)
                   AND oi.ordered_qty > oi.received_qty) o
          LEFT JOIN (SELECT pr.po_id, pri.item_id, SUM(pri.qty) AS qty
                       FROM purchase_receipts pr
                       JOIN purchase_receipt_items pri ON pri.receipt_id = pr.receipt_id AND pri.tenant_id = pr.tenant_id
                      WHERE pr.tenant_id = @TenantId AND pr.po_id IS NOT NULL AND (@OrderId IS NULL OR pr.po_id = @OrderId)
                        AND pr.status = 'confirmed' AND COALESCE(pri.po_item_id, '') = '' AND pri.item_id IS NOT NULL
                      GROUP BY pr.po_id, pri.item_id) u ON u.po_id = o.po_id AND u.item_id = o.item_id
         WHERE o.left_before > GREATEST(0, COALESCE(u.qty, 0) - o.ahead)
        """;

    /// <summary>수주 줄(<c>order_item_id</c>)의 남은 수량(<c>left_qty</c>). 짜임은 <see cref="Purchase"/> 와 같다.</summary>
    internal const string Sales = """
        SELECT o.order_item_id, o.left_before - GREATEST(0, COALESCE(u.qty, 0) - o.ahead) AS left_qty
          FROM (SELECT oi.order_item_id, oi.order_id, oi.item_id, oi.ordered_qty - oi.delivered_qty AS left_before,
                       SUM(oi.ordered_qty - oi.delivered_qty) OVER (PARTITION BY oi.order_id, oi.item_id ORDER BY oi.order_item_id)
                         - (oi.ordered_qty - oi.delivered_qty) AS ahead
                  FROM sales_order_items oi
                 WHERE oi.tenant_id = @TenantId AND (@OrderId IS NULL OR oi.order_id = @OrderId)
                   AND oi.ordered_qty > oi.delivered_qty) o
          LEFT JOIN (SELECT sd.order_id, sdi.item_id, SUM(sdi.qty) AS qty
                       FROM sales_deliveries sd
                       JOIN sales_delivery_items sdi ON sdi.delivery_id = sd.delivery_id AND sdi.tenant_id = sd.tenant_id
                      WHERE sd.tenant_id = @TenantId AND sd.order_id IS NOT NULL AND (@OrderId IS NULL OR sd.order_id = @OrderId)
                        AND sd.status IN ('confirmed', 'invoiced') AND sd.is_deleted = 0
                        AND COALESCE(sdi.order_item_id, '') = '' AND sdi.item_id IS NOT NULL
                      GROUP BY sd.order_id, sdi.item_id) u ON u.order_id = o.order_id AND u.item_id = o.item_id
         WHERE o.left_before > GREATEST(0, COALESCE(u.qty, 0) - o.ahead)
        """;

    /// <summary>한 장의 줄마다 남은 수량. <paramref name="sql"/> 은 <see cref="Purchase"/> 또는 <see cref="Sales"/>. 없는 줄은 0이다.</summary>
    internal static async Task<Dictionary<string, decimal>> OfAsync(
        string sql, IDbConnection conn, IDbTransaction? tx, string tenantId, string orderId, CancellationToken ct)
        => (await conn.QueryAsync<(string LineId, decimal Left)>(new CommandDefinition(
                sql, new { TenantId = tenantId, OrderId = orderId }, transaction: tx, cancellationToken: ct)))
            .ToDictionary(x => x.LineId, x => x.Left, StringComparer.OrdinalIgnoreCase);
}
