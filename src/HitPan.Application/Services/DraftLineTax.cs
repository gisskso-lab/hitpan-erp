using System.Data;
using Dapper;

namespace HitPan.Application.Services;

/// <summary>
/// 확정하려는 전표의 줄 세금을 바로잡아 줄과 머리에 옮겨 적는다(20261229 결함 49). 판매 · 매입 · 두 반품의 확정이 같이 부른다.
/// </summary>
/// <remarks>
/// 고치기 전에 저장해 둔 전표가 면세 품목에 세금을 단 채 확정되지 않게 한다. 부르는 쪽이 전표 머리를 「확정」으로 바꿔 차지한 뒤,
/// 0원 검사와 분개 앞에서 부른다. 이미 확정된 전표에는 부르지 않는다.
/// </remarks>
internal static class DraftLineTax
{
    /// <summary>전표 종류마다 다른 표와 칸 이름. 코드에 적힌 값만 쓴다.</summary>
    internal sealed record Voucher(string HeadTable, string LineTable, string IdColumn, string LineIdColumn, string SourceLineColumn);

    internal static readonly Voucher Delivery = new("sales_deliveries", "sales_delivery_items", "delivery_id", "delivery_item_id", "NULL");
    internal static readonly Voucher Receipt = new("purchase_receipts", "purchase_receipt_items", "receipt_id", "receipt_item_id", "NULL");
    internal static readonly Voucher SalesReturn = new("sales_returns", "sales_return_items", "return_id", "return_item_id", "delivery_item_id");
    internal static readonly Voucher PurchaseReturn = new("purchase_returns", "purchase_return_items", "return_id", "return_item_id", "NULL");

    internal sealed class Line
    {
        public string LineId { get; init; } = string.Empty;
        public string? ItemId { get; init; }
        /// <summary>반품 줄이 가리키는 원 판매 줄. 다른 전표는 늘 비어 있다.</summary>
        public string? SourceLineId { get; init; }
        public decimal Qty { get; init; }
        public decimal Supply { get; init; }
        public decimal Vat { get; init; }
    }

    /// <summary>바뀐 줄이 있으면 고치고 새 전표 세금 합을, 없으면 null 을 돌려준다.</summary>
    /// <param name="toInputs">반품이 원래 거래의 비율과 남은 세금을 함께 넘길 때 쓴다. 공급가는 이미 저장된 대로 두고 세금만 고친다. 없으면 품목의 세금 구분만 본다.</param>
    internal static async Task<decimal?> FixAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, Voucher voucher, string documentId, CancellationToken ct,
        Func<IReadOnlyList<Line>, Task<List<LineTaxInput>>>? toInputs = null)
    {
        var lines = (await conn.QueryAsync<Line>(new CommandDefinition(
            $"""
            SELECT {voucher.LineIdColumn} AS LineId, item_id AS ItemId, {voucher.SourceLineColumn} AS SourceLineId,
                   qty AS Qty, supply_amount AS Supply, vat_amount AS Vat
              FROM {voucher.LineTable}
             WHERE {voucher.IdColumn} = @Id AND tenant_id = @Tid
            """,
            new { Id = documentId, Tid = tenantId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false)).ToList();
        if (lines.Count == 0) return null;

        var inputs = toInputs is null
            ? lines.Select(x => new LineTaxInput(x.ItemId, x.Supply, x.Vat)).ToList()
            : await toInputs(lines).ConfigureAwait(false);
        var vats = await LineTaxNormalizer.NormalizeVatAsync(conn, tx, tenantId, inputs, ct).ConfigureAwait(false);

        var changed = lines.Select((x, i) => new { x.LineId, Old = x.Vat, Vat = vats[i], Tid = tenantId }).Where(x => x.Old != x.Vat).ToList();
        if (changed.Count == 0) return null;

        foreach (var line in changed)
        {
            await conn.ExecuteAsync(new CommandDefinition(
                $"UPDATE {voucher.LineTable} SET vat_amount = @Vat WHERE {voucher.LineIdColumn} = @LineId AND tenant_id = @Tid",
                line, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        }

        var total = vats.Sum();
        await conn.ExecuteAsync(new CommandDefinition(
            $"UPDATE {voucher.HeadTable} SET vat_amount = @Total WHERE {voucher.IdColumn} = @Id AND tenant_id = @Tid",
            new { Total = total, Id = documentId, Tid = tenantId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        return total;
    }
}
