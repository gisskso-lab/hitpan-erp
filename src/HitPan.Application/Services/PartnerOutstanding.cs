using System.Data;
using Dapper;

namespace HitPan.Application.Services;

/// <summary>
/// 업체 하나의 받을 돈 · 줄 돈 — 수금 · 지급 화면의 「남은 금액」과 같은 식(DF-E-032-— · 2026-12-27).
/// </summary>
/// <remarks>
/// 전표 몫은 <see cref="CollectionService.ReceivableDocSql"/> · <see cref="CollectionService.PayableDocSql"/>,
/// 이월 몫은 <see cref="LegacyBalanceMatching.ListAsync"/> 를 그대로 쓴다. 식을 베끼지 않는다.
/// <c>partner_balance</c> 의 잔액 칸은 기준이 달라(공급가 · 부가세) 여기서 쓰지 않는다.
/// </remarks>
public static class PartnerOutstanding
{
    /// <summary>받을 돈 · 줄 돈(둘 다 0 이상).</summary>
    public sealed record Amounts(decimal Receivable, decimal Payable);

    /// <summary>호출자의 연결 · 트랜잭션 안에서 읽는다. 트랜잭션이 없으면 <paramref name="tx"/> = null.</summary>
    public static async Task<Amounts> GetAsync(
        IDbConnection db, IDbTransaction? tx, string tenantId, string partnerId, CancellationToken ct = default)
    {
        var args = new { TenantId = tenantId, PartnerId = partnerId };

        const string receivableSql =
            "SELECT COALESCE(SUM(d.Outstanding), 0) FROM (" + CollectionService.ReceivableDocSql + " AND sd.partner_id = @PartnerId) d";
        const string payableSql =
            "SELECT COALESCE(SUM(d.Outstanding), 0) FROM (" + CollectionService.PayableDocSql + " AND pr.partner_id = @PartnerId) d";

        var receivable = await db.ExecuteScalarAsync<decimal>(new CommandDefinition(
            receivableSql, args, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        var payable = await db.ExecuteScalarAsync<decimal>(new CommandDefinition(
            payableSql, args, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

        receivable += await LegacyRemainingAsync(db, tx, tenantId, partnerId, receivable: true, ct).ConfigureAwait(false);
        payable += await LegacyRemainingAsync(db, tx, tenantId, partnerId, receivable: false, ct).ConfigureAwait(false);

        return new Amounts(receivable, payable);
    }

    /// <summary>이월 남은 금액 — 화면처럼 0보다 큰 줄만 센다(<c>CollectionService.GetLegacyOutstandingAsync</c> 와 같은 조건).</summary>
    private static async Task<decimal> LegacyRemainingAsync(
        IDbConnection db, IDbTransaction? tx, string tenantId, string partnerId, bool receivable, CancellationToken ct)
    {
        var rows = await LegacyBalanceMatching.ListAsync(db, tx, tenantId, receivable, ct).ConfigureAwait(false);
        return rows
            .Where(r => r.RemainingAmount > 0m && string.Equals(r.PartnerId, partnerId, StringComparison.OrdinalIgnoreCase))
            .Sum(r => r.RemainingAmount);
    }
}
