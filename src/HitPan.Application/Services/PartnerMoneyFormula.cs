namespace HitPan.Application.Services;

/// <summary>
/// 20261230 결함 55 — 업체의 받을 돈 · 줄 돈을 셈하는 단 하나의 식. 화면 · 엑셀 · 검사가 모두 여기서 읽는다.
/// </summary>
/// <remarks>
/// <para><c>업체 합 = ⒜ 전표마다 남은 돈 + ⒝ 전표를 안 정한 몫 + ⒞ 이월 남은 돈</c></para>
/// <list type="bullet">
/// <item>⒜ 확정 전표(공급가 + 부가세) − 그 전표의 확정 반품 − 그 전표에 붙은 수금 · 지급. 0보다 큰 것만 목록에 나온다.</item>
/// <item>⒝ 전표를 안 고른 수금 · 지급, 전표에 안 이어진 반품, 다 치른 뒤의 반품. 어느 전표에 붙일지는 사람이 정하므로 나누지 않고 업체 합에서만 뺀다.
///   업체 합에서 ⒜와 ⒞를 뺀 나머지라 따로 식을 두지 않는다.</item>
/// <item>⒞ <see cref="LegacyBalanceMatching"/> 의 남은 돈(0 아래로 내려가도 그대로 셈한다).</item>
/// </list>
/// <para>업체 합은 ⒜ ⒝ ⒞ 를 따로 찾아 더하지 않고 바로 셈한다(20261230 판정 9 고침 1). 줄 돈도 같다.
///   <c>업체 합 = 새 명세서 − 확정 반품 전부 − 이관이 아닌 수금 전부 + 처음 이월잔액</c>
///   이월에 맞춘 수금 · 반품을 이월 쪽에서 빼든 여기서 빼든 합은 같기 때문이다.
///   값이 달라지는 경우는 하나다 — 수금(반품)의 업체와 거기 붙은 이관 명세서의 업체가 다를 때. 회사 합은 같고, 수금에 적힌 업체에서 빠진다(저장값과 같은 쪽).
///   지금은 등록할 때 업체가 다르면 막는다.</para>
/// <para>반품은 「확정인 것」으로만 고른다. 취소의 철자가 표마다 달라 「취소가 아닌 것」으로 고르면 틀린다. 파라미터는 <c>@TenantId</c>.</para>
/// </remarks>
public static class PartnerMoneyFormula
{
    /// <summary><see cref="ReceivableByPartnerSql"/> · <see cref="PayableByPartnerSql"/> 를 업체 하나로 좁힌다(<c>@PartnerId</c>).</summary>
    public const string OnePartner = "= @PartnerId";

    /// <summary>업체 여럿으로 좁힌다(<c>@PartnerIds</c> · Dapper 목록).</summary>
    public const string ManyPartners = "IN @PartnerIds";

    /// <summary>
    /// ⒜ 거래명세서마다 합계 · 반품 · 수금 · 남은 돈(0 이하도 나온다). 끝이 WHERE 조건이라 부르는 쪽이 <c>AND …</c> 를 이어 붙인다.
    /// 이월잔액이 있는 회사의 이관 명세서는 ⒞ 한 줄이 대신하므로 뺀다.
    /// </summary>
    public static readonly string ReceivableDocBaseSql = ReceivableDocBase();

    /// <summary><see cref="ReceivableDocBaseSql"/> 를 만든다. <paramref name="oneDoc"/> 면 전표 하나(<c>@RefId</c>)만 읽는다 — 수금 · 반품을 회사 전체로 묶지 않아 빠르다.</summary>
    public static string ReceivableDocBase(bool oneDoc = false) => $"""
        SELECT
          sd.partner_id          AS PartnerId,
          sd.delivery_id         AS DeliveryId,
          sd.delivery_no         AS DeliveryNo,
          sd.delivery_date       AS DeliveryDate,
          (sd.total_amount + sd.vat_amount) AS TotalWithVat,
          IFNULL(ret.returned, 0) AS Returned,
          IFNULL(c.collected, 0) AS Collected,
          {ReceivableDocOutstanding} AS Outstanding,
          CASE
            WHEN DATEDIFF(CURDATE(), sd.delivery_date) <= 30 THEN '0_30'
            WHEN DATEDIFF(CURDATE(), sd.delivery_date) <= 60 THEN '31_60'
            WHEN DATEDIFF(CURDATE(), sd.delivery_date) <= 90 THEN '61_90'
            ELSE '90_plus'
          END AS AgingBucket
        FROM sales_deliveries sd
        LEFT JOIN (
          SELECT {Key("ref_doc_id", oneDoc)} AS ref_key, SUM(amount) AS collected
          FROM collections
          WHERE is_active = 1 AND ref_doc_type = 'sales_delivery' AND tenant_id = @TenantId{(oneDoc ? " AND ref_doc_id = @RefId" : "")}
          GROUP BY ref_key
        ) c ON c.ref_key = {Key("sd.delivery_id", oneDoc)}
        LEFT JOIN (
          SELECT rt.delivery_id, SUM(rti.supply_amount + rti.vat_amount) AS returned
          FROM sales_returns rt
          LEFT JOIN sales_return_items rti ON rti.return_id = rt.return_id AND rti.tenant_id = rt.tenant_id
          WHERE rt.tenant_id = @TenantId AND rt.is_deleted = 0 AND rt.status = 'confirmed'{(oneDoc ? " AND rt.delivery_id = @RefId" : "")}
          GROUP BY rt.delivery_id
        ) ret ON ret.delivery_id = sd.delivery_id
        WHERE sd.tenant_id = @TenantId{(oneDoc ? " AND sd.delivery_id = @RefId" : "")}
          AND sd.status IN ('confirmed', 'invoiced')
          AND sd.is_deleted = 0
          AND NOT (COALESCE(sd.source_type, '') = 'migration' AND {MdbLegacyPartnerBalance.HasLegacyBalanceSql})
        """;

    /// <summary><see cref="ReceivableDocBaseSql"/> 의 남은 돈 — WHERE 에서도 같은 글자를 쓴다.</summary>
    public const string ReceivableDocOutstanding =
        "((sd.total_amount + sd.vat_amount) - IFNULL(ret.returned, 0) - IFNULL(c.collected, 0))";

    /// <summary>⒜ 매입전표마다. 쓰는 법은 <see cref="ReceivableDocBaseSql"/> 과 같다. 매입 표에는 <c>is_deleted</c> 칸이 없다.</summary>
    public static readonly string PayableDocBaseSql = PayableDocBase();

    /// <summary><see cref="PayableDocBaseSql"/> 를 만든다. 쓰는 법은 <see cref="ReceivableDocBase"/> 와 같다.</summary>
    public static string PayableDocBase(bool oneDoc = false) => $"""
        SELECT
          pr.partner_id          AS PartnerId,
          pr.receipt_id          AS ReceiptId,
          pr.receipt_no          AS ReceiptNo,
          pr.receipt_date        AS ReceiptDate,
          (pr.total_amount + pr.vat_amount) AS TotalWithVat,
          IFNULL(ret.returned, 0) AS Returned,
          IFNULL(pay.paid, 0)    AS Paid,
          {PayableDocOutstanding} AS Outstanding,
          CASE
            WHEN DATEDIFF(CURDATE(), pr.receipt_date) <= 30 THEN '0_30'
            WHEN DATEDIFF(CURDATE(), pr.receipt_date) <= 60 THEN '31_60'
            WHEN DATEDIFF(CURDATE(), pr.receipt_date) <= 90 THEN '61_90'
            ELSE '90_plus'
          END AS AgingBucket
        FROM purchase_receipts pr
        LEFT JOIN (
          SELECT {Key("ref_order_id", oneDoc)} AS ref_key, SUM(amount) AS paid
          FROM payments
          WHERE is_active = 1 AND payment_type = 'purchase' AND tenant_id = @TenantId{(oneDoc ? " AND ref_order_id = @RefId" : "")}
          GROUP BY ref_key
        ) pay ON pay.ref_key = {Key("pr.receipt_id", oneDoc)}
        LEFT JOIN (
          SELECT rt.receipt_id, SUM(rti.supply_amount + rti.vat_amount) AS returned
          FROM purchase_returns rt
          LEFT JOIN purchase_return_items rti ON rti.return_id = rt.return_id AND rti.tenant_id = rt.tenant_id
          WHERE rt.tenant_id = @TenantId AND rt.is_deleted = 0 AND rt.status = 'confirmed'{(oneDoc ? " AND rt.receipt_id = @RefId" : "")}
          GROUP BY rt.receipt_id
        ) ret ON ret.receipt_id = pr.receipt_id
        WHERE pr.tenant_id = @TenantId{(oneDoc ? " AND pr.receipt_id = @RefId" : "")}
          AND pr.status = 'confirmed'
          AND NOT (COALESCE(pr.source_type, '') = 'migration' AND {MdbLegacyPartnerBalance.HasLegacyBalanceSql})
        """;

    /// <summary><see cref="PayableDocBaseSql"/> 의 남은 돈.</summary>
    public const string PayableDocOutstanding =
        "((pr.total_amount + pr.vat_amount) - IFNULL(ret.returned, 0) - IFNULL(pay.paid, 0))";

    /// <summary>
    /// 업체마다 받을 돈. 칸 = <c>partner_id, billed</c>(판매 − 반품), <c>settled</c>(이관이 아닌 수금 전부), <c>legacy</c>(처음 이월잔액), <c>amount</c>(billed − settled + legacy).
    /// 거래가 하나도 없는 업체는 줄이 없다.
    /// </summary>
    /// <param name="partnerFilter">비우면 회사 전체, <see cref="OnePartner"/> 나 <see cref="ManyPartners"/> 면 그 업체만.</param>
    public static string ReceivableByPartnerSql(string partnerFilter = "") => ByPartner(ReceivableLegs(partnerFilter));

    /// <summary>업체마다 줄 돈. 칸과 쓰는 법은 <see cref="ReceivableByPartnerSql"/> 과 같다(<c>billed</c> = 매입 − 반품, <c>settled</c> = 이관이 아닌 지급 전부).</summary>
    public static string PayableByPartnerSql(string partnerFilter = "") => ByPartner(PayableLegs(partnerFilter));

    /// <summary>
    /// 회사의 받을 돈 합(값 하나 · 줄이 없으면 0). 업체마다의 합을 다 더한 값과 같다 — 같은 갈래를 업체로 묶지 않고 더해 빠르다(20261230 판정 9 고침 2).
    /// </summary>
    public static readonly string ReceivableTotalSql = CompanyTotal(ReceivableLegs(""));

    /// <summary>회사의 줄 돈 합. 쓰는 법은 <see cref="ReceivableTotalSql"/> 과 같다.</summary>
    public static readonly string PayableTotalSql = CompanyTotal(PayableLegs(""));

    /// <summary>합의 한 갈래. 어느 표에서 무엇을 고르는지(<paramref name="FromWhere"/>)는 여기 한 번만 적고 업체 합과 회사 합이 같이 쓴다.</summary>
    /// <param name="Column">들어갈 칸(<c>billed</c> · <c>settled</c> · <c>legacy</c>). <c>settled</c> 만 뺀다.</param>
    private readonly record struct Leg(string Column, string Alias, string Sum, string FromWhere);

    private static Leg[] ReceivableLegs(string partnerFilter) =>
    [
        new("billed", "sd_b", "SUM(sd_b.total_amount + sd_b.vat_amount)", $"""
            FROM sales_deliveries sd_b
             WHERE sd_b.tenant_id = @TenantId {Only("sd_b", partnerFilter)}
               AND sd_b.status IN ('confirmed', 'invoiced') AND sd_b.is_deleted = 0
               AND NOT (COALESCE(sd_b.source_type, '') = 'migration' AND {MdbLegacyPartnerBalance.HasLegacyBalanceSql})
            """),
        new("billed", "rt_b", "-SUM(rti_b.supply_amount + rti_b.vat_amount)", $"""
            FROM sales_returns rt_b
              JOIN sales_return_items rti_b ON rti_b.return_id = rt_b.return_id AND rti_b.tenant_id = rt_b.tenant_id
             WHERE rt_b.tenant_id = @TenantId {Only("rt_b", partnerFilter)} AND rt_b.is_deleted = 0 AND rt_b.status = 'confirmed'
            """),
        new("settled", "c_b", "SUM(c_b.amount)", $"""
            FROM collections c_b
             WHERE c_b.tenant_id = @TenantId {Only("c_b", partnerFilter)} AND c_b.is_active = 1
               AND NOT (COALESCE(c_b.source_type, '') = 'migration' AND {MdbLegacyPartnerBalance.HasLegacyBalanceSql})
            """),
        new("legacy", "r_b", "SUM(GREATEST(r_b.balance_amount, 0))", $"""
            FROM partner_legacy_balances r_b
             WHERE r_b.tenant_id = @TenantId {Only("r_b", partnerFilter)}
            """),
    ];

    private static Leg[] PayableLegs(string partnerFilter) =>
    [
        new("billed", "pr_b", "SUM(pr_b.total_amount + pr_b.vat_amount)", $"""
            FROM purchase_receipts pr_b
             WHERE pr_b.tenant_id = @TenantId {Only("pr_b", partnerFilter)}
               AND pr_b.status = 'confirmed'
               AND NOT (COALESCE(pr_b.source_type, '') = 'migration' AND {MdbLegacyPartnerBalance.HasLegacyBalanceSql})
            """),
        new("billed", "rt_b", "-SUM(rti_b.supply_amount + rti_b.vat_amount)", $"""
            FROM purchase_returns rt_b
              JOIN purchase_return_items rti_b ON rti_b.return_id = rt_b.return_id AND rti_b.tenant_id = rt_b.tenant_id
             WHERE rt_b.tenant_id = @TenantId {Only("rt_b", partnerFilter)} AND rt_b.is_deleted = 0 AND rt_b.status = 'confirmed'
            """),
        new("settled", "p_b", "SUM(p_b.amount)", $"""
            FROM payments p_b
             WHERE p_b.tenant_id = @TenantId {Only("p_b", partnerFilter)} AND p_b.is_active = 1
               AND NOT (COALESCE(p_b.source_type, '') = 'migration' AND {MdbLegacyPartnerBalance.HasLegacyBalanceSql})
            """),
        new("legacy", "r_b", "SUM(GREATEST(-r_b.balance_amount, 0))", $"""
            FROM partner_legacy_balances r_b
             WHERE r_b.tenant_id = @TenantId {Only("r_b", partnerFilter)}
            """),
    ];

    private static string ByPartner(Leg[] legs)
    {
        static string Col(Leg leg, string column) => $"{(leg.Column == column ? leg.Sum : "0")} AS {column}";
        var rows = legs.Select(l => $"""
            SELECT {l.Alias}.partner_id, {Col(l, "billed")}, {Col(l, "settled")}, {Col(l, "legacy")}
            {l.FromWhere}
             GROUP BY {l.Alias}.partner_id
            """);
        return $"""
            SELECT b.partner_id, SUM(b.billed) AS billed, SUM(b.settled) AS settled, SUM(b.legacy) AS legacy,
                   SUM(b.billed) - SUM(b.settled) + SUM(b.legacy) AS amount
              FROM (
            {string.Join("\nUNION ALL\n", rows)}
              ) b
             GROUP BY b.partner_id
            """;
    }

    private static string CompanyTotal(Leg[] legs)
        => $"(0 {string.Join("\n", legs.Select(l => $"{(l.Column == "settled" ? "-" : "+")} COALESCE((SELECT {l.Sum} {l.FromWhere}), 0)"))})";

    /// <summary>
    /// 20261230 결함 56 — 저장값(<c>partner_balance</c>)이 전표와 다른 업체 수. 정합성 검사가 쓴다.
    /// </summary>
    /// <remarks>
    /// 저장값은 이관 자료를 안 담으므로 여기서도 뺀다(위 식과 다른 점). 셈은 <c>DB-159_partner_balance_recalc.sql</c> 과 같아야 하고,
    /// 확정 · 취소가 더하고 빼는 값과 같게 반품도 머리의 금액으로 센다.
    /// </remarks>
    public const string StoredBalanceMismatchSql = """
        SELECT COUNT(*) FROM (
          SELECT x.partner_id
            FROM (
              SELECT partner_id, total_sales AS s, total_receipt AS r, total_purchase AS p, total_payment AS y
                FROM partner_balance WHERE tenant_id = @TenantId
              UNION ALL
              SELECT partner_id, -SUM(total_amount + vat_amount), 0, 0, 0
                FROM sales_deliveries
               WHERE tenant_id = @TenantId AND status IN ('confirmed', 'invoiced') AND is_deleted = 0
                 AND COALESCE(source_type, '') <> 'migration'
               GROUP BY partner_id
              UNION ALL
              SELECT partner_id, SUM(total_amount + vat_amount), 0, 0, 0
                FROM sales_returns
               WHERE tenant_id = @TenantId AND status = 'confirmed' AND is_deleted = 0
               GROUP BY partner_id
              UNION ALL
              SELECT partner_id, 0, -SUM(amount), 0, 0
                FROM collections
               WHERE tenant_id = @TenantId AND is_active = 1 AND COALESCE(source_type, '') <> 'migration'
               GROUP BY partner_id
              UNION ALL
              SELECT partner_id, 0, 0, -SUM(total_amount + vat_amount), 0
                FROM purchase_receipts
               WHERE tenant_id = @TenantId AND status = 'confirmed' AND COALESCE(source_type, '') <> 'migration'
               GROUP BY partner_id
              UNION ALL
              SELECT partner_id, 0, 0, SUM(total_amount + vat_amount), 0
                FROM purchase_returns
               WHERE tenant_id = @TenantId AND status = 'confirmed' AND is_deleted = 0
               GROUP BY partner_id
              UNION ALL
              SELECT partner_id, 0, 0, 0, -SUM(amount)
                FROM payments
               WHERE tenant_id = @TenantId AND is_active = 1 AND COALESCE(source_type, '') <> 'migration'
               GROUP BY partner_id
            ) x
           GROUP BY x.partner_id
          HAVING SUM(x.s) <> 0 OR SUM(x.r) <> 0 OR SUM(x.p) <> 0 OR SUM(x.y) <> 0
        ) m
        """;

    /// <summary>
    /// 20261230 결함 55 (판정 9) — 머리 금액이 줄 합과 다른 확정 반품 수. 장부와 저장값은 머리를, 화면은 줄을 읽으므로 둘이 어긋나면 화면만 장부와 달라진다.
    /// </summary>
    public const string ReturnHeadMismatchSql = """
        SELECT (SELECT COUNT(*) FROM (
                  SELECT rt.return_id
                    FROM sales_returns rt
                    LEFT JOIN sales_return_items rti ON rti.return_id = rt.return_id AND rti.tenant_id = rt.tenant_id
                   WHERE rt.tenant_id = @TenantId AND rt.status = 'confirmed' AND rt.is_deleted = 0
                   GROUP BY rt.return_id, rt.total_amount, rt.vat_amount
                  HAVING rt.total_amount + rt.vat_amount <> COALESCE(SUM(rti.supply_amount + rti.vat_amount), 0)) x)
             + (SELECT COUNT(*) FROM (
                  SELECT rt.return_id
                    FROM purchase_returns rt
                    LEFT JOIN purchase_return_items rti ON rti.return_id = rt.return_id AND rti.tenant_id = rt.tenant_id
                   WHERE rt.tenant_id = @TenantId AND rt.status = 'confirmed' AND rt.is_deleted = 0
                   GROUP BY rt.return_id, rt.total_amount, rt.vat_amount
                  HAVING rt.total_amount + rt.vat_amount <> COALESCE(SUM(rti.supply_amount + rti.vat_amount), 0)) x)
        """;

    /// <summary>
    /// 전표 번호를 회사 전체로 묶어 이을 때는 ascii 로 바꾼다(20261230 판정 9 고침 3). 번호는 프로그램이 만드는 GUID 라 뜻이 같고, 한글까지 견주는 셈을 덜어 빠르다.
    /// 전표 하나만 읽을 때는 색인을 쓰도록 그대로 둔다.
    /// </summary>
    private static string Key(string column, bool oneDoc) => oneDoc ? column : $"CONVERT({column} USING ascii)";

    private static string Only(string alias, string partnerFilter)
        => partnerFilter.Length == 0 ? "" : $"AND {alias}.partner_id {partnerFilter}";
}
