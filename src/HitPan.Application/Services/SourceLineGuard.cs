using System.Data;
using Dapper;

namespace HitPan.Application.Services;

/// <summary>
/// 20270101 — 명세서 · 매입 줄에 적힌 수주 · 발주 줄 번호(이음)가 그 전표의 수주 · 발주 것이고 상품이 같은지 본다.
/// </summary>
/// <remarks>
/// 어긋나면 확정이 엉뚱한 수주의 나간 수량(발주의 받은 수량)을 올려 다음 출고 · 입고가 틀린다.
/// 이음이 빈 줄은 보지 않는다. 직접 낸 전표, 고치며 더한 줄, 대체 품목이다. 수주 · 발주가 붙은 전표든 없는 전표든 같은 규칙이다.
/// 견주기는 SQL 이 한다. 대소문자와 끝 빈칸을 저장된 값과 같은 셈으로 보게 하려는 것이다. 표와 칸 이름은 아래 둘뿐이고 요청 값은 섞이지 않는다.
/// </remarks>
public sealed class SourceLineGuard
{
    public static readonly SourceLineGuard Sales = new(
        "수주서", "sales_orders", "order_id", "sales_order_items", "order_item_id", "sales_deliveries", "delivery_id", "sales_delivery_items");
    public static readonly SourceLineGuard Purchase = new(
        "발주서", "purchase_orders", "po_id", "purchase_order_items", "po_item_id", "purchase_receipts", "receipt_id", "purchase_receipt_items");

    private readonly string _name, _source, _sourceKey, _sourceLines, _link, _docKey, _docLines;

    /// <summary>전표 줄(별칭 d)의 이음을 읽는 식. 안 맞는 이음은 NULL 로 읽는다. 고쳐 저장이 옛 줄을 읽을 때 쓰면 틀린 이음이 버려진다.</summary>
    public string KeptLink { get; }

    private SourceLineGuard(string name, string source, string sourceKey, string sourceLines, string link, string doc, string docKey, string docLines)
    {
        (_name, _source, _sourceKey, _sourceLines, _link, _docKey, _docLines) = (name, source, sourceKey, sourceLines, link, docKey, docLines);
        KeptLink = $"""
            CASE WHEN EXISTS (SELECT 1 FROM {sourceLines} s JOIN {doc} h ON h.{sourceKey} = s.{sourceKey} AND h.tenant_id = s.tenant_id
                               WHERE h.{docKey} = d.{docKey} AND s.{link} = d.{link} AND s.tenant_id = d.tenant_id AND s.item_id = d.item_id)
                 THEN d.{link} END
            """;
    }

    /// <summary>새 전표를 저장하기 앞에서 부른다. 수주 · 발주 번호가 있으면 우리 회사의 지우지 않은 것이어야 하고, 이음이 있는 줄은 그 수주 · 발주의 같은 상품 줄이어야 한다.</summary>
    /// <param name="tenantId">로그인 정보에서 온 회사 번호.</param>
    /// <param name="sourceId">전표의 수주 · 발주 번호. 직접 낸 전표면 비어 있다.</param>
    public async Task EnsureForSaveAsync(
        IDbConnection db, IDbTransaction? tx, string? tenantId, string? sourceId, IEnumerable<(string? Link, string? ItemId)> lines, CancellationToken ct)
    {
        var hasSource = !string.IsNullOrWhiteSpace(sourceId);
        if (hasSource && await CountAsync(db, tx,
                $"SELECT COUNT(*) FROM {_source} WHERE {_sourceKey} = @SourceId AND tenant_id = @TenantId AND is_deleted = 0", new { SourceId = sourceId, TenantId = tenantId }, ct) == 0)
            throw new InvalidOperationException($"이어진 {_name}를 찾을 수 없어 저장할 수 없습니다. {_name}를 확인해 주세요.");

        foreach (var (link, itemId) in lines.Where(x => !string.IsNullOrWhiteSpace(x.Link)).Distinct())
        {
            if (hasSource && await CountAsync(db, tx,
                    $"SELECT COUNT(*) FROM {_sourceLines} WHERE {_link} = @Link AND tenant_id = @TenantId AND {_sourceKey} = @SourceId AND item_id = @ItemId",
                    new { Link = link, TenantId = tenantId, SourceId = sourceId, ItemId = itemId }, ct) == 1)
                continue;
            throw new InvalidOperationException($"품목 줄이 {_name}와 맞지 않아 저장할 수 없습니다. {_name}에서 다시 넘겨 주세요.");
        }
    }

    /// <summary>확정하는 거래 안에서, 전표 머리를 다시 읽은 뒤 수량을 올리기 앞에서 부른다. 이어진 줄이 아예 없어진 때는 여기서 보지 않는다(수량을 올리는 쪽이 본다).</summary>
    public async Task EnsureForConfirmAsync(IDbConnection db, IDbTransaction tx, string tenantId, string docId, CancellationToken ct)
    {
        if (await CountAsync(db, tx, $"""
                SELECT COUNT(*) FROM {_docLines} d JOIN {_sourceLines} x ON x.{_link} = d.{_link} AND x.tenant_id = d.tenant_id
                 WHERE d.{_docKey} = @DocId AND d.tenant_id = @TenantId AND ({KeptLink}) IS NULL
                """, new { DocId = docId, TenantId = tenantId }, ct) > 0)
            throw new InvalidOperationException($"이 전표의 품목 줄이 {_name}와 맞지 않습니다. 전표를 열어 [저장]한 뒤 다시 확정해 주세요.");
    }

    private static Task<int> CountAsync(IDbConnection db, IDbTransaction? tx, string sql, object arg, CancellationToken ct)
        => db.ExecuteScalarAsync<int>(new CommandDefinition(sql, arg, transaction: tx, cancellationToken: ct));
}
