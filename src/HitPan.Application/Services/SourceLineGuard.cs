using System.Data;
using Dapper;

namespace HitPan.Application.Services;

/// <summary>
/// 20270101 — 명세서 · 매입 줄에 적힌 수주 · 발주 줄 번호(이음)가 그 전표의 수주 · 발주 것이고 상품이 같은지 본다.
/// DC-786 — 넘어온 전표의 업체가 수주 · 발주의 업체와 같은지도 본다. 다르면 앞 전표와 받을 돈 · 줄 돈이 서로 다른 업체에 적힌다.
/// </summary>
/// <remarks>
/// 어긋나면 확정이 엉뚱한 수주의 나간 수량(발주의 받은 수량)을 올려 다음 출고 · 입고가 틀린다.
/// 이음이 빈 줄은 보지 않는다. 직접 낸 전표, 고치며 더한 줄, 대체 품목이다. 다만 새로 저장할 때 수주 · 발주에 있는 상품이면 <see cref="LinksForSaveAsync"/> 가 이어 준다. 수주 · 발주가 붙은 전표든 없는 전표든 같은 규칙이다.
/// 견주기는 SQL 이 한다. 대소문자와 끝 빈칸을 저장된 값과 같은 셈으로 보게 하려는 것이다. 표와 칸 이름은 아래 둘뿐이고 요청 값은 섞이지 않는다.
/// </remarks>
public sealed class SourceLineGuard
{
    public static readonly SourceLineGuard Sales = new(
        "수주서", "sales_orders", "order_id", "order_no", "sales_order_items", "order_item_id", "sales_deliveries", "delivery_id", "sales_delivery_items",
        locked: "s.is_auto = 0", autoMade: "s.is_auto = 1",
        autoRefused: "바로 판매할 때 저절로 생긴 수주서에는 거래명세서를 더 붙일 수 없습니다. 새 거래명세서로 저장해 주세요.",
        mismatched: "품목 줄이 수주서와 맞지 않아 저장할 수 없습니다. 수주서를 열어 [판매전환]을 다시 눌러 주세요.",
        moved: no => $"이 전표는 수주서({no})에서 넘어와 업체를 바꿀 수 없습니다. 다른 업체로 내려면 [복사]한 뒤 업체를 바꿔 저장해 주세요.");
    public static readonly SourceLineGuard Purchase = new(
        "발주서", "purchase_orders", "po_id", "po_no", "purchase_order_items", "po_item_id", "purchase_receipts", "receipt_id", "purchase_receipt_items",
        locked: "h.source_type <> 'direct'",
        // 발주의 is_auto 로 가르지 않는다. 그것은 부족분 자동발주라 매입전환이 막힌다.
        autoMade: "EXISTS (SELECT 1 FROM purchase_receipts r WHERE r.po_id = s.po_id AND r.tenant_id = s.tenant_id AND r.source_type = 'direct')",
        autoRefused: "바로 매입할 때 저절로 생긴 발주서에는 매입을 더 붙일 수 없습니다. 새 매입으로 저장해 주세요.",
        mismatched: "품목 줄이 발주서와 맞지 않아 저장할 수 없습니다. 발주서를 열어 [매입전환]을 다시 눌러 주세요.",
        moved: no => $"이 전표는 발주서({no})에서 넘어와 공급처를 바꿀 수 없습니다. 다른 공급처로 받으려면 [복사]한 뒤 공급처를 바꿔 저장해 주세요.");

    private readonly string _name, _source, _sourceKey, _sourceNo, _sourceLines, _link, _doc, _docKey, _docLines, _locked, _autoMade, _autoRefused, _mismatched;
    private readonly Func<string, string> _moved;

    /// <summary>전표 줄(별칭 d)의 이음을 읽는 식. 안 맞는 이음은 NULL 로 읽는다. 고쳐 저장이 옛 줄을 읽을 때 쓰면 틀린 이음이 버려진다.</summary>
    public string KeptLink { get; }

    /// <param name="locked">전표(h)와 수주 · 발주(s)를 이어 읽을 때, 저절로 생긴 것이 아니라 거기서 넘어온 전표인지 가르는 조건.</param>
    /// <param name="autoMade">수주 · 발주(s)가 앞 전표 없이 낸 전표에 저절로 생긴 것인지 가르는 조건. 처음부터 한 전표의 것이라 전표를 더 붙이지 못한다.</param>
    private SourceLineGuard(string name, string source, string sourceKey, string sourceNo, string sourceLines, string link, string doc, string docKey, string docLines,
        string locked, string autoMade, string autoRefused, string mismatched, Func<string, string> moved)
    {
        (_name, _source, _sourceKey, _sourceNo, _sourceLines, _link, _doc, _docKey, _docLines) = (name, source, sourceKey, sourceNo, sourceLines, link, doc, docKey, docLines);
        (_locked, _autoMade, _autoRefused, _mismatched, _moved) = (locked, autoMade, autoRefused, mismatched, moved);
        KeptLink = $"""
            CASE WHEN EXISTS (SELECT 1 FROM {sourceLines} s JOIN {doc} h ON h.{sourceKey} = s.{sourceKey} AND h.tenant_id = s.tenant_id
                               WHERE h.{docKey} = d.{docKey} AND s.{link} = d.{link} AND s.tenant_id = d.tenant_id AND s.item_id = d.item_id)
                 THEN d.{link} END
            """;
    }

    /// <summary>새 전표를 저장하기 앞에서 부른다. 수주 · 발주 번호가 있으면 우리 회사의 지우지 않은 것이고 저절로 생긴 것이 아니며 업체가 같아야 하고, 이음이 있는 줄은 그 수주 · 발주의 같은 상품 줄이어야 한다.</summary>
    /// <param name="tenantId">로그인 정보에서 온 회사 번호.</param>
    /// <param name="partnerId">전표의 업체.</param>
    /// <param name="sourceId">전표의 수주 · 발주 번호. 직접 낸 전표면 비어 있다.</param>
    public async Task EnsureForSaveAsync(
        IDbConnection db, IDbTransaction? tx, string? tenantId, string? partnerId, string? sourceId, IEnumerable<(string? Link, string? ItemId)> lines, CancellationToken ct)
    {
        var hasSource = !string.IsNullOrWhiteSpace(sourceId);
        if (hasSource)
        {
            var source = await db.QueryFirstOrDefaultAsync<Head>(new CommandDefinition(
                $"SELECT s.{_sourceNo} AS No, s.partner_id AS PartnerId, {_autoMade} AS AutoMade FROM {_source} s WHERE s.{_sourceKey} = @SourceId AND s.tenant_id = @TenantId AND s.is_deleted = 0",
                new { SourceId = sourceId, TenantId = tenantId }, transaction: tx, cancellationToken: ct))
                ?? throw new InvalidOperationException($"이어진 {_name}를 찾을 수 없어 저장할 수 없습니다. {_name}를 확인해 주세요.");
            if (source.AutoMade) throw new InvalidOperationException(_autoRefused);
            EnsurePartnerKept(source, partnerId);
        }

        foreach (var (link, itemId) in lines.Where(x => !string.IsNullOrWhiteSpace(x.Link)).Distinct())
        {
            if (hasSource && await CountAsync(db, tx,
                    $"SELECT COUNT(*) FROM {_sourceLines} WHERE {_link} = @Link AND tenant_id = @TenantId AND {_sourceKey} = @SourceId AND item_id = @ItemId",
                    new { Link = link, TenantId = tenantId, SourceId = sourceId, ItemId = itemId }, ct) == 1)
                continue;
            throw new InvalidOperationException(_mismatched);
        }
    }

    /// <summary>
    /// 새로 저장할 줄마다 적을 이음(20270101). 수주 · 발주 번호가 있는데 줄 번호가 비면 같은 상품의 줄에 잇는다.
    /// 비운 채 두면 확정이 넘침을 못 보아, 같은 수주로 낸 초안 둘을 모두 확정해 수주보다 더 나간다. 같은 상품 줄이 여럿이면 어느 줄인지 모르므로 거절한다.
    /// </summary>
    public async Task<List<string?>> LinksForSaveAsync(
        IDbConnection db, IDbTransaction? tx, string? tenantId, string? sourceId, IReadOnlyCollection<(string? Link, string? ItemId)> lines, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(sourceId) || lines.All(x => !string.IsNullOrWhiteSpace(x.Link))) return lines.Select(x => x.Link).ToList();

        var source = (await db.QueryAsync<(string Link, string ItemId)>(new CommandDefinition(
            $"SELECT {_link}, item_id FROM {_sourceLines} WHERE {_sourceKey} = @SourceId AND tenant_id = @TenantId",
            new { SourceId = sourceId, TenantId = tenantId }, transaction: tx, cancellationToken: ct))).ToList();
        return lines.Select(line =>
        {
            if (!string.IsNullOrWhiteSpace(line.Link)) return line.Link;
            var same = source.Where(s => SameId(s.ItemId, line.ItemId)).ToList();
            return same.Count switch { 0 => null, 1 => same[0].Link, _ => throw new InvalidOperationException(_mismatched) };
        }).ToList();
    }

    /// <summary>수주 · 발주 머리를 잠그고 읽는다. 전표를 고치는 거래의 첫 문장이어야 한다 — 확정이 「수주 · 발주 → 전표」 차례로 잠그므로 같은 차례를 지킨다. 번호가 비었거나 없는 것이면 null.</summary>
    internal async Task<Head?> LockHeadAsync(IDbConnection db, IDbTransaction tx, string tenantId, string? sourceId, CancellationToken ct)
        => string.IsNullOrWhiteSpace(sourceId) ? null : await db.QueryFirstOrDefaultAsync<Head>(new CommandDefinition(
            $"SELECT {_sourceNo} AS No, partner_id AS PartnerId, is_auto AS IsAuto, is_deleted AS IsDeleted FROM {_source} WHERE {_sourceKey} = @SourceId AND tenant_id = @TenantId FOR UPDATE",
            new { SourceId = sourceId, TenantId = tenantId }, transaction: tx, cancellationToken: ct));

    /// <summary>넘어온 전표의 업체가 수주 · 발주의 업체와 다르면 거절한다.</summary>
    internal void EnsurePartnerKept(Head source, string? partnerId)
    {
        if (!SameId(source.PartnerId, partnerId)) throw new InvalidOperationException(_moved(source.No));
    }

    /// <summary>번호 견주기 — DB 와 같이 대소문자와 끝 빈칸을 가리지 않는다.</summary>
    internal static bool SameId(string? a, string? b) => string.Equals((a ?? "").TrimEnd(), (b ?? "").TrimEnd(), StringComparison.OrdinalIgnoreCase);

    /// <summary>확정하는 거래 안에서, 전표 머리를 다시 읽은 뒤 수량을 올리기 앞에서 부른다. 이어진 줄이 아예 없어진 때는 여기서 보지 않는다(수량을 올리는 쪽이 본다).</summary>
    public async Task EnsureForConfirmAsync(IDbConnection db, IDbTransaction tx, string tenantId, string docId, CancellationToken ct)
    {
        var otherPartner = await db.QueryFirstOrDefaultAsync<string?>(new CommandDefinition($"""
            SELECT s.{_sourceNo} FROM {_doc} h JOIN {_source} s ON s.{_sourceKey} = h.{_sourceKey} AND s.tenant_id = h.tenant_id
             WHERE h.{_docKey} = @DocId AND h.tenant_id = @TenantId AND {_locked} AND s.partner_id <> h.partner_id
            """, new { DocId = docId, TenantId = tenantId }, transaction: tx, cancellationToken: ct));
        if (otherPartner is not null)
            throw new InvalidOperationException($"이 전표의 업체가 {_name}({otherPartner})의 업체와 다릅니다. 전표를 다시 열어 저장한 뒤 확정해 주세요. 다른 업체로 내려면 [복사]해 주세요.");

        if (await CountAsync(db, tx, $"""
                SELECT COUNT(*) FROM {_docLines} d JOIN {_sourceLines} x ON x.{_link} = d.{_link} AND x.tenant_id = d.tenant_id
                 WHERE d.{_docKey} = @DocId AND d.tenant_id = @TenantId AND ({KeptLink}) IS NULL
                """, new { DocId = docId, TenantId = tenantId }, ct) > 0)
            throw new InvalidOperationException($"이 전표의 품목 줄이 {_name}와 맞지 않습니다. 전표를 열어 [저장]한 뒤 다시 확정해 주세요.");
    }

    /// <summary>수주 · 발주 머리에서 업체를 견주는 데 쓰는 칸.</summary>
    internal sealed class Head
    {
        public string No { get; set; } = string.Empty;
        public string PartnerId { get; set; } = string.Empty;
        public bool IsAuto { get; set; }
        public bool AutoMade { get; set; }
        public bool IsDeleted { get; set; }
    }

    private static Task<int> CountAsync(IDbConnection db, IDbTransaction? tx, string sql, object arg, CancellationToken ct)
        => db.ExecuteScalarAsync<int>(new CommandDefinition(sql, arg, transaction: tx, cancellationToken: ct));
}
