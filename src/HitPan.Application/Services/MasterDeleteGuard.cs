using System.Data;
using System.Globalization;
using Dapper;

namespace HitPan.Application.Services;

/// <summary>
/// 업체 · 상품을 지우기 전에 남은 것이 있는지 본다(DF-E-032-— · DF-E-042-— · DC-174 K58 · 2026-12-27).
/// </summary>
/// <remarks>
/// 호출자가 그 업체 · 상품 한 줄을 <c>FOR UPDATE</c> 로 잠근 <b>같은 트랜잭션</b>에서 부른다. 읽기만 한다.
/// 남은 것이 있으면 <see cref="InvalidOperationException"/>(고객 문구 · <c>GlobalExceptionMiddleware</c> 가 400 으로 바꾼다).
/// <para>
/// 「진행 중」 상태는 아래 상수 한 곳뿐이다(업체 · 상품이 같이 쓴다). 취소 철자가 표마다 달라(cancelled / canceled)
/// 「아닌 것」이 아니라 「막는 것」을 적는다. <c>purchase_receipts</c> 에는 <c>is_deleted</c> 칸이 없다.
/// </para>
/// </remarks>
public static class MasterDeleteGuard
{
    internal const string QuotationOpen = "('draft','submitted','accepted')";
    internal const string SalesOrderOpen = "('draft','quotation','order','confirmed','partial')";
    internal const string SalesDeliveryOpen = "('draft')";
    internal const string SalesReturnOpen = "('draft')";
    internal const string PurchaseOrderOpen = "('draft','ordered','partial')";
    internal const string PurchaseReceiptOpen = "('draft')";
    internal const string PurchaseReturnOpen = "('draft')";

    /// <summary>종류 → 화면에서 부르는 이름. 안내 글도 이 차례로 적는다.</summary>
    private static readonly (string Kind, string Label)[] Documents =
    {
        ("quotation", "견적서"),
        ("sales_order", "수주서"),
        ("sales_delivery", "거래명세서"),
        ("sales_return", "판매반품"),
        ("purchase_order", "발주서"),
        ("purchase_receipt", "매입명세서"),
        ("purchase_return", "매입반품"),
    };

    /// <summary>20261230 결함 97 — 전표 종류를 볼 수 있는 권한 줄(「조회」). 못 보는 종류는 안내 글에 건수만 적는다.</summary>
    private static readonly IReadOnlyDictionary<string, string> MenuOfKind = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["bom"] = "BOM",
        ["quotation"] = "QUOTATION",
        ["sales_order"] = "SALES_ORDER",
        ["sales_delivery"] = "DELIVERY",
        ["sales_return"] = "DELIVERY",
        ["purchase_order"] = "PURCHASE_ORDER",
        ["purchase_receipt"] = "PURCHASE",
        ["purchase_return"] = "PURCHASE",
    };

    /// <summary>상품 삭제 안내가 이름 · 번호를 적기 전에 물어야 하는 권한 줄.</summary>
    public static IEnumerable<string> ItemNoticeMenus => MenuOfKind.Values.Distinct(StringComparer.Ordinal);

    private const string PartnerDocumentsSql = $"""
        SELECT 'quotation' AS Kind, COUNT(*) AS Cnt, MIN(h.quote_no) AS Sample
          FROM quotations h
         WHERE h.tenant_id = @TenantId AND h.partner_id = @PartnerId AND h.is_deleted = 0 AND h.status IN {QuotationOpen}
        UNION ALL
        SELECT 'sales_order', COUNT(*), MIN(h.order_no)
          FROM sales_orders h
         WHERE h.tenant_id = @TenantId AND h.partner_id = @PartnerId AND h.is_deleted = 0 AND h.status IN {SalesOrderOpen}
        UNION ALL
        SELECT 'sales_delivery', COUNT(*), MIN(h.delivery_no)
          FROM sales_deliveries h
         WHERE h.tenant_id = @TenantId AND h.partner_id = @PartnerId AND h.is_deleted = 0 AND h.status IN {SalesDeliveryOpen}
        UNION ALL
        SELECT 'sales_return', COUNT(*), MIN(h.return_no)
          FROM sales_returns h
         WHERE h.tenant_id = @TenantId AND h.partner_id = @PartnerId AND h.is_deleted = 0 AND h.status IN {SalesReturnOpen}
        UNION ALL
        SELECT 'purchase_order', COUNT(*), MIN(h.po_no)
          FROM purchase_orders h
         WHERE h.tenant_id = @TenantId AND h.partner_id = @PartnerId AND h.is_deleted = 0 AND h.status IN {PurchaseOrderOpen}
        UNION ALL
        SELECT 'purchase_receipt', COUNT(*), MIN(h.receipt_no)
          FROM purchase_receipts h
         WHERE h.tenant_id = @TenantId AND h.partner_id = @PartnerId AND h.status IN {PurchaseReceiptOpen}
        UNION ALL
        SELECT 'purchase_return', COUNT(*), MIN(h.return_no)
          FROM purchase_returns h
         WHERE h.tenant_id = @TenantId AND h.partner_id = @PartnerId AND h.is_deleted = 0 AND h.status IN {PurchaseReturnOpen}
        """;

    /// <summary>재고는 창고마다 본다 — 합계로 보면 +5 와 −5 가 0 이 된다. BOM 은 켜진 것의 완제품이거나 자재.</summary>
    private const string ItemRemainsSql = $"""
        SELECT 'stock' AS Kind, COUNT(*) AS Cnt, COALESCE(SUM(s.current_qty), 0) AS Qty, NULL AS Sample
          FROM item_stock s
         WHERE s.tenant_id = @TenantId AND s.item_id = @ItemId AND s.current_qty <> 0
        UNION ALL
        SELECT 'bom', COUNT(*), 0, MIN(COALESCE(p.item_name, h.bom_name))
          FROM (
                SELECT bh.bom_id FROM bom_headers bh
                 WHERE bh.tenant_id = @TenantId AND bh.product_item_id = @ItemId
                UNION
                SELECT bi.bom_id FROM bom_items bi
                 WHERE bi.tenant_id = @TenantId AND bi.material_item_id = @ItemId
               ) u
          JOIN bom_headers h ON h.bom_id = u.bom_id AND h.tenant_id = @TenantId AND h.is_active = 1
          LEFT JOIN items p ON p.item_id = h.product_item_id AND p.tenant_id = h.tenant_id
        UNION ALL
        SELECT 'quotation', COUNT(DISTINCT h.quote_id), 0, MIN(h.quote_no)
          FROM quotation_items d JOIN quotations h ON h.quote_id = d.quote_id
         WHERE d.item_id = @ItemId AND h.tenant_id = @TenantId AND h.is_deleted = 0 AND h.status IN {QuotationOpen}
        UNION ALL
        SELECT 'sales_order', COUNT(DISTINCT h.order_id), 0, MIN(h.order_no)
          FROM sales_order_items d JOIN sales_orders h ON h.order_id = d.order_id AND h.tenant_id = d.tenant_id
         WHERE d.tenant_id = @TenantId AND d.item_id = @ItemId AND h.is_deleted = 0 AND h.status IN {SalesOrderOpen}
        UNION ALL
        SELECT 'sales_delivery', COUNT(DISTINCT h.delivery_id), 0, MIN(h.delivery_no)
          FROM sales_delivery_items d JOIN sales_deliveries h ON h.delivery_id = d.delivery_id AND h.tenant_id = d.tenant_id
         WHERE d.tenant_id = @TenantId AND d.item_id = @ItemId AND h.is_deleted = 0 AND h.status IN {SalesDeliveryOpen}
        UNION ALL
        SELECT 'sales_return', COUNT(DISTINCT h.return_id), 0, MIN(h.return_no)
          FROM sales_return_items d JOIN sales_returns h ON h.return_id = d.return_id AND h.tenant_id = d.tenant_id
         WHERE d.tenant_id = @TenantId AND d.item_id = @ItemId AND h.is_deleted = 0 AND h.status IN {SalesReturnOpen}
        UNION ALL
        SELECT 'purchase_order', COUNT(DISTINCT h.po_id), 0, MIN(h.po_no)
          FROM purchase_order_items d JOIN purchase_orders h ON h.po_id = d.po_id AND h.tenant_id = d.tenant_id
         WHERE d.tenant_id = @TenantId AND d.item_id = @ItemId AND h.is_deleted = 0 AND h.status IN {PurchaseOrderOpen}
        UNION ALL
        SELECT 'purchase_receipt', COUNT(DISTINCT h.receipt_id), 0, MIN(h.receipt_no)
          FROM purchase_receipt_items d JOIN purchase_receipts h ON h.receipt_id = d.receipt_id AND h.tenant_id = d.tenant_id
         WHERE d.tenant_id = @TenantId AND d.item_id = @ItemId AND h.status IN {PurchaseReceiptOpen}
        UNION ALL
        SELECT 'purchase_return', COUNT(DISTINCT h.return_id), 0, MIN(h.return_no)
          FROM purchase_return_items d JOIN purchase_returns h ON h.return_id = d.return_id AND h.tenant_id = d.tenant_id
         WHERE d.tenant_id = @TenantId AND d.item_id = @ItemId AND h.is_deleted = 0 AND h.status IN {PurchaseReturnOpen}
        """;

    /// <summary>받을 돈 · 줄 돈 · 진행 중인 전표가 남은 업체면 던진다.</summary>
    public static async Task EnsurePartnerDeletableAsync(
        IDbConnection db, IDbTransaction tx, string tenantId, string partnerId, string partnerName, CancellationToken ct = default)
    {
        var money = await PartnerOutstanding.GetAsync(db, tx, tenantId, partnerId, ct).ConfigureAwait(false);
        var found = await ReadAsync(db, tx, PartnerDocumentsSql, new { TenantId = tenantId, PartnerId = partnerId }, ct).ConfigureAwait(false);

        var remains = new List<string>();
        if (money.Receivable > 0m) remains.Add($"받을 돈 {Number(money.Receivable)}원");
        if (money.Payable > 0m) remains.Add($"줄 돈 {Number(money.Payable)}원");
        remains.AddRange(DocumentTexts(found));

        ThrowIfAny(partnerName, remains, "이");
    }

    /// <summary>재고 · BOM · 진행 중인 전표가 남은 상품이면 던진다.</summary>
    /// <param name="viewableMenus">지우는 사람이 볼 수 있는 권한 줄. 없는 줄의 BOM 이름 · 전표 번호는 빼고 건수만 적는다. 막는지는 이 값과 상관없다.</param>
    public static async Task EnsureItemDeletableAsync(
        IDbConnection db, IDbTransaction tx, string tenantId, string itemId, string itemName, IReadOnlySet<string> viewableMenus, CancellationToken ct = default)
    {
        var found = await ReadAsync(db, tx, ItemRemainsSql, new { TenantId = tenantId, ItemId = itemId }, ct).ConfigureAwait(false);

        var remains = new List<string>();
        if (found.TryGetValue("stock", out var stock))
            remains.Add(stock.Cnt == 1 ? $"재고 {Number(stock.Qty)}개" : $"창고 {stock.Cnt}곳의 재고(합계 {Number(stock.Qty)}개)");
        foreach (var (kind, row) in found)
        {
            if (MenuOfKind.TryGetValue(kind, out var menu) && !viewableMenus.Contains(menu)) row.Sample = null;
        }
        if (found.TryGetValue("bom", out var bom)) remains.Add(CountText("BOM", bom));
        remains.AddRange(DocumentTexts(found));

        // 재고 하나뿐이고 「…개」로 끝날 때만 「가」, 나머지는 「건」 · 「)」 앞말에 맞춰 「이」.
        ThrowIfAny(itemName, remains, remains.Count == 1 && stock is not null ? "가" : "이");
    }

    private static async Task<Dictionary<string, Row>> ReadAsync(
        IDbConnection db, IDbTransaction tx, string sql, object args, CancellationToken ct)
        => (await db.QueryAsync<Row>(new CommandDefinition(sql, args, transaction: tx, cancellationToken: ct)).ConfigureAwait(false))
            .Where(r => r.Cnt > 0)
            .ToDictionary(r => r.Kind, StringComparer.Ordinal);

    private static IEnumerable<string> DocumentTexts(IReadOnlyDictionary<string, Row> found)
        => Documents.Where(d => found.ContainsKey(d.Kind)).Select(d => CountText(d.Label, found[d.Kind]));

    private static string CountText(string label, Row row)
        => string.IsNullOrWhiteSpace(row.Sample)
            ? $"{label} {row.Cnt}건"
            : $"{label} {row.Cnt}건({row.Sample}{(row.Cnt > 1 ? " 등" : "")})";

    private static string Number(decimal value) => value.ToString("#,0.##", CultureInfo.InvariantCulture);

    private static void ThrowIfAny(string name, List<string> remains, string particle)
    {
        if (remains.Count == 0) return;
        throw new InvalidOperationException($"'{name}'은(는) 지울 수 없습니다. {string.Join(", ", remains)}{particle} 남아 있습니다.");
    }

    private sealed class Row
    {
        public string Kind { get; set; } = string.Empty;
        public long Cnt { get; set; }
        public decimal Qty { get; set; }
        public string? Sample { get; set; }
    }
}
