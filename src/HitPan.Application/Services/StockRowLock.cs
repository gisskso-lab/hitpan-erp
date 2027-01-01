using System.Data;
using Dapper;

namespace HitPan.Application.Services;

/// <summary>20261231 — 창고 재고 줄을 늘 같은 차례(상품 → 창고)로 잠근다. 판매 확정 · 매출취소 · 조립 · 해체가 함께 쓴다.</summary>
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
    /// <returns>잠근 줄. 줄이 없던 상품은 잠글 것이 없어 두 사람이 서지 않으므로, 부르는 쪽이 이 목록으로 그런 상품을 가려낸다.</returns>
    public static async Task<IReadOnlyList<(string ItemId, string WarehouseId)>> LockAsync(
        IDbConnection reader, IDbTransaction? readerTx, IDbConnection conn, IDbTransaction tx, string tenantId, IEnumerable<string> itemIds, CancellationToken ct)
    {
        var rows = await ReadRowsAsync(reader, readerTx, tenantId, itemIds, ct);
        await LockRowsAsync(conn, tx, tenantId, rows, ct);
        return rows;
    }

    /// <summary>잠글 재고 줄의 목록만 읽는다. 보통 읽기라, 연결이 하나뿐인 곳(조립 · 해체)은 거래를 열기 전에 부른다.</summary>
    public static async Task<IReadOnlyList<(string ItemId, string WarehouseId)>> ReadRowsAsync(
        IDbConnection reader, IDbTransaction? readerTx, string tenantId, IEnumerable<string> itemIds, CancellationToken ct)
    {
        var ids = itemIds.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (ids.Count == 0) return [];
        return (await reader.QueryAsync<(string ItemId, string WarehouseId)>(new CommandDefinition(
            "SELECT item_id, warehouse_id FROM item_stock WHERE tenant_id = @TenantId AND item_id IN @Ids",
            new { TenantId = tenantId, Ids = ids }, transaction: readerTx, cancellationToken: ct))).ToList();
    }

    /// <summary>20270101 — 그 상품의 모든 창고 줄을 잠그고 회사 합산 수량을 돌려준다(상품마다 하나, 줄이 없으면 안 들어 있다).</summary>
    /// <remarks>기다리는 사이 다른 창고에 줄이 새로 생겼을 수 있어, 잠근 뒤 목록을 한 번 더 읽는다. 그래서 <paramref name="reader"/> 는 거래 밖의 연결이다.</remarks>
    public static async Task<Dictionary<string, decimal>> LockAndSumAsync(
        IDbConnection reader, IDbConnection conn, IDbTransaction tx, string tenantId, IReadOnlyCollection<string> itemIds, CancellationToken ct)
    {
        var rows = await ReadRowsAsync(reader, null, tenantId, itemIds, ct);
        return await LockAndSumAsync(rows, reader, null, conn, tx, tenantId, itemIds, ct);
    }

    /// <summary>위와 같되 첫 목록은 부르는 쪽이 거래 앞에서 읽어 넘긴다. 연결이 하나뿐인 곳(조립)이 쓴다.</summary>
    /// <remarks>이때는 잠그기 전에 그 거래로 보통 읽기를 하지 않아야 한다. 하면 「읽은 때」가 굳어 둘째 목록도 옛것이다.</remarks>
    public static async Task<Dictionary<string, decimal>> LockAndSumAsync(
        IReadOnlyList<(string ItemId, string WarehouseId)> rows, IDbConnection reader, IDbTransaction? readerTx,
        IDbConnection conn, IDbTransaction tx, string tenantId, IReadOnlyCollection<string> itemIds, CancellationToken ct)
    {
        var locked = (await LockRowsAsync(conn, tx, tenantId, rows, ct)).ToList();
        var late = (await ReadRowsAsync(reader, readerTx, tenantId, itemIds, ct)).Except(rows).ToList();
        locked.AddRange(await LockRowsAsync(conn, tx, tenantId, late, ct));
        return locked.GroupBy(x => x.ItemId, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Sum(x => x.Qty), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>읽어 둔 줄을 상품 → 창고 차례로 하나씩 잠그고, 잠근 때의 수량을 돌려준다.</summary>
    public static async Task<IReadOnlyList<(string ItemId, string WarehouseId, decimal Qty)>> LockRowsAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, IReadOnlyList<(string ItemId, string WarehouseId)> rows, CancellationToken ct)
    {
        var locked = new List<(string ItemId, string WarehouseId, decimal Qty)>();
        foreach (var (itemId, warehouseId) in rows.OrderBy(x => x.ItemId, StringComparer.Ordinal).ThenBy(x => x.WarehouseId, StringComparer.Ordinal))
        {
            var qty = await conn.ExecuteScalarAsync<decimal?>(new CommandDefinition(
                "SELECT current_qty FROM item_stock WHERE tenant_id = @TenantId AND item_id = @ItemId AND warehouse_id = @WarehouseId FOR UPDATE",
                new { TenantId = tenantId, ItemId = itemId, WarehouseId = warehouseId }, transaction: tx, cancellationToken: ct));
            if (qty is not null) locked.Add((itemId, warehouseId, qty.Value));
        }
        return locked;
    }
}
