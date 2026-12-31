using System.Data;
using Dapper;

namespace HitPan.Application.Services;

/// <summary>20261231 — 창고 재고 줄을 늘 같은 차례(상품 → 창고)로 잠근다. 판매 확정과 매출취소가 함께 쓴다.</summary>
/// <remarks>
/// 회사 합산 재고로 검사하므로 그 상품의 모든 창고 줄을 잠근다. 한 줄이라도 겹치면 두 사람이 한 줄로 선다.
/// 있는 줄만 하나씩 잠근다. 범위로 잠그면 줄 사이의 빈자리까지 함께 잡혀, 둘이 같은 빈자리에 새 창고 줄을 넣으려다 서로를 기다린다.
/// </remarks>
internal static class StockRowLock
{
    /// <param name="reader">줄 목록을 읽을 연결. 확정은 거래의 「읽은 때」를 앞당기지 않으려고 거래 밖의 연결을 넘긴다.</param>
    /// <param name="readerTx"><paramref name="reader"/> 가 거래 중이면 그 거래.</param>
    /// <param name="conn">잠글 연결.</param>
    /// <param name="tx">잠금을 쥘 거래.</param>
    /// <param name="tenantId">JWT 에서 온 회사 id.</param>
    /// <param name="itemIds">재고가 바뀔 상품(조립 자재 포함).</param>
    /// <param name="ct">취소 토큰.</param>
    public static async Task LockAsync(
        IDbConnection reader, IDbTransaction? readerTx, IDbConnection conn, IDbTransaction tx, string tenantId, IEnumerable<string> itemIds, CancellationToken ct)
    {
        var ids = itemIds.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (ids.Count == 0) return;
        var rows = await reader.QueryAsync<(string ItemId, string WarehouseId)>(new CommandDefinition(
            "SELECT item_id, warehouse_id FROM item_stock WHERE tenant_id = @TenantId AND item_id IN @Ids",
            new { TenantId = tenantId, Ids = ids }, transaction: readerTx, cancellationToken: ct));
        foreach (var (itemId, warehouseId) in rows.OrderBy(x => x.ItemId, StringComparer.Ordinal).ThenBy(x => x.WarehouseId, StringComparer.Ordinal))
        {
            await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
                "SELECT stock_id FROM item_stock WHERE tenant_id = @TenantId AND item_id = @ItemId AND warehouse_id = @WarehouseId FOR UPDATE",
                new { TenantId = tenantId, ItemId = itemId, WarehouseId = warehouseId }, transaction: tx, cancellationToken: ct));
        }
    }
}
