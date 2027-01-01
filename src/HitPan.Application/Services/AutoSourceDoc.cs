using System.Data;
using System.Security.Cryptography;
using System.Text;
using Dapper;
using MySqlConnector;

namespace HitPan.Application.Services;

/// <summary>
/// 20270101 DC-786 — 앞 전표 없이 저장한 명세서 · 매입에 저절로 붙는 수주서 · 발주서. 만드는 것과 전표에 맞추는 것이 여기 있다.
/// </summary>
/// <remarks>
/// 바로 매입의 발주서는 <c>is_auto</c> 를 켜지 않는다. 켜면 「부족분 자동발주」로 읽혀 그 상품의 부족 알림과 자동발주 물음이 숨는다. 표식은 메모와 매입의 <c>source_type</c> 이다.
/// 전표 줄에는 수주 · 발주 줄 번호를 잇지 않는다. 맞출 때마다 줄을 지우고 다시 넣기 때문이다.
/// </remarks>
internal static class AutoSourceDoc
{
    /// <summary>앞 전표 없이 낸 명세서 · 매입의 <c>source_type</c>.</summary>
    internal const string Direct = "direct";

    /// <summary>발주서 메모의 표식. 꼴을 바꾸면 화면의 복사(DeliveryDraftModel.ResetForCopy)도 바꾼다.</summary>
    private const string OrderMemo = "자동발주서 — 바로 매입";

    /// <summary>화면이 보낸 저장 번호를 발주서의 기본 키 꼴로 바꾼다. 비면 새로 짓는다. 같은 번호는 어떤 꼴로 와도 한 가지가 된다.</summary>
    internal static string KeyOf(string? saveKey)
        => string.IsNullOrWhiteSpace(saveKey) ? Guid.NewGuid().ToString()
         : Guid.TryParse(saveKey, out var key) ? key.ToString("D")
         : throw new InvalidOperationException("저장 번호가 올바르지 않습니다. 화면을 새로 고친 뒤 다시 저장해 주세요.");

    /// <summary>같은 저장이 이미 끝나 있을 때의 글. 화면의 ApiErrorText.AlreadySavedText 와 같아야 한다.</summary>
    internal const string AlreadySavedText = "이미 저장한 전표입니다. 목록에서 확인해 주세요.";

    /// <summary>화면이 보낸 저장 키로 명세서의 기본 키를 짓는다(20270101). 키가 없으면 새로 짓는다. 같은 저장이 또 오면 기본 키가 겹쳐 한 장만 남는다.</summary>
    /// <remarks>키를 그대로 쓰지 않는다. 화면은 확정할 때 명세서 번호를 키로 보내는데, 저장의 키와 같으면 키 표가 「내용이 다른 같은 키」로 보고 확정을 거절한다.</remarks>
    internal static string DeliveryIdOf(string tenantId, string? saveKey)
        => string.IsNullOrWhiteSpace(saveKey) ? Guid.NewGuid().ToString()
         : new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"sales_delivery|{tenantId}|{saveKey.Trim().ToLowerInvariant()}")).AsSpan(0, 16)).ToString();

    /// <summary>기본 키가 겹친 오류인가. EF 가 여러 겹 싸므로 안쪽까지 본다.</summary>
    internal static bool IsSameId(Exception ex)
        => ex.GetBaseException() is MySqlException { Number: 1062 } dup && dup.Message.Contains("'PRIMARY'");

    /// <summary>바로 매입의 발주서 머리를 넣는다. 업체 · 합계 · 메모 · 줄은 매입을 적은 뒤 <see cref="SyncAsync"/> 가 채운다.</summary>
    /// <remarks>EF 에는 <c>ordered</c> 값이 없어 바로 넣는다. 매입 머리보다 먼저 넣어야 겹친 저장이 여기서 막혀 매입까지 함께 되돌아간다.</remarks>
    /// <param name="poId"><see cref="KeyOf"/> 가 준 번호. 이미 쓴 번호면 같은 저장이 두 번 온 것이라 거절한다.</param>
    internal static async Task CreateOrderAsync(
        IDbConnection conn, IDbTransaction tx, string poId, string tenantId, string partnerId, DateTime date, string? userId, CancellationToken ct)
    {
        var poNo = await DocumentNumberHelper.NextNumberAsync(conn, tenantId, "purchase_orders", "po_no", $"발-{date:yyyyMMdd}-", ct, tx);
        try
        {
            await conn.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO purchase_orders (po_id, tenant_id, po_no, partner_id, po_date, status, total_amount, vat_amount, is_auto, created_at, created_by, updated_at)
                VALUES (@PoId, @TenantId, @PoNo, @PartnerId, @Date, 'ordered', 0, 0, 0, NOW(6), @UserId, NOW(6))
                """,
                new { PoId = poId, TenantId = tenantId, PoNo = poNo, PartnerId = partnerId, Date = date, UserId = userId }, transaction: tx, cancellationToken: ct));
        }
        catch (MySqlException ex) when (ex.Number is 1062 or 1213)
        {
            // 1062 = 번호가 겹침. 1213 = 같은 번호로 앞서 저장하던 사람이 되돌아가면서 기다리던 쪽이 교착으로 끝남. 둘 다 아무것도 안 남았다.
            throw new InvalidOperationException(ex.Message.Contains("'PRIMARY'") ? AlreadySavedText : "같은 순간에 다른 전표가 저장됐습니다. 다시 저장해 주세요.", ex);
        }
    }

    /// <summary>수주 · 발주를 전표에 맞춘다. 업체 · 날짜 · 합계 · 메모를 옮기고 줄을 다시 넣는다. 전표의 머리와 줄을 다 적은 뒤, 수주 · 발주 머리를 잠근 거래에서 부른다.</summary>
    /// <param name="confirmed">매입을 확정하는 중이면 참. 발주를 다 받은 것으로 적는다. 수주는 늘 다 나간 것으로 적는다.</param>
    internal static async Task SyncAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, bool purchase, string docId, string sourceId, bool confirmed, CancellationToken ct)
    {
        var arg = new { DocId = docId, SourceId = sourceId, TenantId = tenantId, Mark = OrderMemo, Done = confirmed };
        await conn.ExecuteAsync(new CommandDefinition(purchase
            ? """
              UPDATE purchase_orders o JOIN purchase_receipts d ON d.receipt_id = @DocId AND d.tenant_id = o.tenant_id
                 SET o.partner_id = d.partner_id, o.po_date = d.receipt_date, o.expected_date = d.receipt_date,
                     o.total_amount = d.total_amount, o.vat_amount = d.vat_amount,
                     o.memo = LEFT(CONCAT_WS(' · ', @Mark, NULLIF(TRIM(d.memo), '')), 500),
                     o.status = IF(@Done, 'received', 'ordered'), o.updated_at = NOW(6)
               WHERE o.po_id = @SourceId AND o.tenant_id = @TenantId
              """
            : """
              UPDATE sales_orders o JOIN sales_deliveries d ON d.delivery_id = @DocId AND d.tenant_id = o.tenant_id
                 SET o.partner_id = d.partner_id, o.order_date = d.delivery_date, o.delivery_date = d.delivery_date,
                     o.total_amount = d.total_amount, o.vat_amount = d.vat_amount, o.memo = d.memo,
                     o.status = 'closed', o.updated_at = NOW(6)
               WHERE o.order_id = @SourceId AND o.tenant_id = @TenantId
              """, arg, transaction: tx, cancellationToken: ct));

        // 옛 줄은 읽어서 있는 것만 기본 키로 지운다. 번호로 한꺼번에 지우면 줄이 없는 새 발주에서 빈 틈이 잠겨, 같은 때에 저장한 두 사람이 서로 기다리다 한쪽이 실패한다(교착).
        var old = (await conn.QueryAsync<string>(new CommandDefinition(purchase
            ? "SELECT po_item_id FROM purchase_order_items WHERE po_id = @SourceId AND tenant_id = @TenantId"
            : "SELECT order_item_id FROM sales_order_items WHERE order_id = @SourceId AND tenant_id = @TenantId", arg, transaction: tx, cancellationToken: ct))).ToList();
        if (old.Count > 0)
            await conn.ExecuteAsync(new CommandDefinition(purchase
                ? "DELETE FROM purchase_order_items WHERE po_item_id IN @Old AND tenant_id = @TenantId"
                : "DELETE FROM sales_order_items WHERE order_item_id IN @Old AND tenant_id = @TenantId", new { Old = old, TenantId = tenantId }, transaction: tx, cancellationToken: ct));

        // 줄은 읽어서 넣는다. INSERT … SELECT 는 읽는 줄까지 잠가 상관없는 전표끼리 서로 기다리게 한다.
        var lines = (await conn.QueryAsync<Line>(new CommandDefinition(purchase
            ? """
              SELECT COALESCE(item_id, '') AS ItemId, warehouse_id AS WarehouseId, qty AS Qty, unit_price AS UnitPrice, supply_amount AS SupplyAmount, vat_amount AS VatAmount
                FROM purchase_receipt_items WHERE receipt_id = @DocId AND tenant_id = @TenantId
              """
            : """
              SELECT COALESCE(item_id, '') AS ItemId, warehouse_id AS WarehouseId, qty AS Qty, unit_price AS UnitPrice, supply_amount AS SupplyAmount, vat_amount AS VatAmount
                FROM sales_delivery_items WHERE delivery_id = @DocId AND tenant_id = @TenantId
              """, arg, transaction: tx, cancellationToken: ct))).ToList();
        foreach (var x in lines)
        {
            await conn.ExecuteAsync(new CommandDefinition(purchase
                ? """
                  INSERT INTO purchase_order_items (po_item_id, po_id, tenant_id, item_id, ordered_qty, received_qty, unit_price, supply_amount, vat_amount, warehouse_id, item_status)
                  VALUES (@Id, @SourceId, @TenantId, @ItemId, @Qty, IF(@Done, @Qty, 0), @UnitPrice, @SupplyAmount, @VatAmount, @WarehouseId, IF(@Done, 'closed', 'pending'))
                  """
                : """
                  INSERT INTO sales_order_items (order_item_id, order_id, tenant_id, item_id, ordered_qty, delivered_qty, unit_price, supply_amount, vat_amount, item_status)
                  VALUES (@Id, @SourceId, @TenantId, @ItemId, @Qty, @Qty, @UnitPrice, @SupplyAmount, @VatAmount, 'closed')
                  """,
                new { Id = Guid.NewGuid().ToString(), SourceId = sourceId, TenantId = tenantId, x.ItemId, x.WarehouseId, x.Qty, x.UnitPrice, x.SupplyAmount, x.VatAmount, Done = confirmed },
                transaction: tx, cancellationToken: ct));
        }
    }

    private sealed class Line
    {
        public string ItemId { get; set; } = string.Empty;
        public string? WarehouseId { get; set; }
        public decimal Qty { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal SupplyAmount { get; set; }
        public decimal VatAmount { get; set; }
    }
}
