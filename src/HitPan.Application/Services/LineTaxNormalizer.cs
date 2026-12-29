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
    /// ② 면세 · 영세 품목이면 0 ③ 과세면 회사의 끝전 설정으로 셈한 값과 견준다. 받은 값과 1원 이하로 다르면 서버 셈,
    /// 더 다르면 받은 값을 원 단위로 — 다른 끝전으로 셈한 화면이 보내도 바로잡힌다
    /// ④ 품목 번호가 비었거나 이 회사 품목이 아니면 ③과 같되, 받은 세금이 0이면 0(과세인지 모른다).
    /// 20261230 D9 2번 — 결과는 모두 원 단위다.
    /// </remarks>
    public static async Task<decimal[]> NormalizeVatAsync(
        IDbConnection db, IDbTransaction? tx, string tenantId, IReadOnlyList<LineTaxInput> lines, CancellationToken ct)
    {
        if (lines.Count == 0) return Array.Empty<decimal>();

        var mode = await VatRoundingSetting.ReadAsync(db, tx, tenantId, ct).ConfigureAwait(false);
        var ids = lines
            .Where(l => OriginalRatioVat(l, mode) is null && !string.IsNullOrWhiteSpace(l.ItemId))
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

        return lines.Select(l => VatFor(l, taxTypeOf, mode)).ToArray();
    }

    private static decimal VatFor(LineTaxInput line, IReadOnlyDictionary<string, string?> taxTypeOf, string mode)
    {
        if (OriginalRatioVat(line, mode) is { } fromOriginal) return fromOriginal;

        string? taxType = null;
        var known = !string.IsNullOrWhiteSpace(line.ItemId) && taxTypeOf.TryGetValue(line.ItemId, out taxType);
        if (known && !LineTax.IsTaxable(taxType)) return 0m;
        if (!known && line.Vat == 0m) return 0m;

        var ours = LineTax.VatOf(line.Supply, taxType, mode);
        return Math.Abs(line.Vat - ours) <= 1m ? ours : LineTax.ToWon(line.Vat, mode);
    }

    /// <summary>원래 줄의 세금 비율로 셈한 세금. 원래 줄이 없거나 원래 공급가가 0이면 null.</summary>
    private static decimal? OriginalRatioVat(LineTaxInput line, string mode)
        => line is { OriginalSupply: { } supply, OriginalVat: { } vat } && supply != 0m
            ? LineTax.ToWon(line.Supply * vat / supply, mode)
            : null;
}
