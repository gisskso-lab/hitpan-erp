using System.Data;
using Dapper;
using HitPan.Contracts;

namespace HitPan.Application.Services;

/// <summary>세금을 바로잡을 전표 한 줄.</summary>
/// <param name="ItemId">품목 번호. 비어 있으면 받은 세금을 그대로 둔다.</param>
/// <param name="Supply">이 줄의 공급가.</param>
/// <param name="Vat">화면이 보낸 세금.</param>
/// <param name="OriginalSupply">반품일 때 원래 판 줄 · 산 줄의 공급가.</param>
/// <param name="OriginalVat">반품일 때 원래 판 줄 · 산 줄의 세금.</param>
public sealed record LineTaxInput(
    string? ItemId, decimal Supply, decimal Vat, decimal? OriginalSupply = null, decimal? OriginalVat = null);

/// <summary>
/// 화면이 보낸 줄 세금을 품목의 세금 구분에 맞게 바로잡는다(20261229 결함 49).
/// </summary>
public static class LineTaxNormalizer
{
    /// <summary>넣은 차례 그대로의 줄 세금을 돌려준다. 줄과 전표 합에 옮겨 적는 것은 부르는 쪽이 한다.</summary>
    /// <remarks>
    /// 차례: ① 원래 줄이 있으면(반품) 그 비율 — 옛 전표가 면세품을 10%로 팔았으면 돌려줄 때도 10%라야 장부가 맞는다
    /// ② 면세 · 영세 품목이면 0 ③ 과세면 받은 값 그대로 ④ 품목 번호가 비었거나 이 회사 품목이 아니면 그대로.
    /// </remarks>
    public static async Task<decimal[]> NormalizeVatAsync(
        IDbConnection db, IDbTransaction? tx, string tenantId, IReadOnlyList<LineTaxInput> lines, CancellationToken ct)
    {
        var ids = lines
            .Where(l => OriginalRatioVat(l) is null && !string.IsNullOrWhiteSpace(l.ItemId))
            .Select(l => l.ItemId!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var taxTypeOf = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (ids.Length > 0)
        {
            var rows = await db.QueryAsync<(string ItemId, string? TaxType)>(new CommandDefinition(
                "SELECT item_id, tax_type FROM items WHERE tenant_id = @TenantId AND item_id IN @Ids",
                new { TenantId = tenantId, Ids = ids }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
            foreach (var row in rows) taxTypeOf[row.ItemId] = row.TaxType;
        }

        return lines.Select(l => VatFor(l, taxTypeOf)).ToArray();
    }

    private static decimal VatFor(LineTaxInput line, IReadOnlyDictionary<string, string?> taxTypeOf)
    {
        if (OriginalRatioVat(line) is { } fromOriginal) return fromOriginal;
        if (string.IsNullOrWhiteSpace(line.ItemId)) return line.Vat;
        return taxTypeOf.TryGetValue(line.ItemId, out var taxType) && !LineTax.IsTaxable(taxType) ? 0m : line.Vat;
    }

    /// <summary>원래 줄의 세금 비율로 셈한 세금. 원래 줄이 없거나 원래 공급가가 0이면 null.</summary>
    private static decimal? OriginalRatioVat(LineTaxInput line)
        => line is { OriginalSupply: { } supply, OriginalVat: { } vat } && supply != 0m
            ? decimal.Round(line.Supply * vat / supply, 2, MidpointRounding.AwayFromZero)
            : null;
}
