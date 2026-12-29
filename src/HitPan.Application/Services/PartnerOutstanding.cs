using System.Data;
using Dapper;

namespace HitPan.Application.Services;

/// <summary>
/// 업체 하나의 받을 돈 · 줄 돈 — 수금 · 지급 화면의 「남은 금액」과 같은 식(DF-E-032-— · 2026-12-27).
/// </summary>
/// <remarks>
/// 식은 <see cref="PartnerMoneyFormula"/> 한 곳이다(20261230 결함 55). 전표를 안 정한 몫과 이월도 들어 있어 화면의 업체 합과 같다.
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

        var receivable = await db.ExecuteScalarAsync<decimal>(new CommandDefinition(
            $"SELECT t.amount FROM ({PartnerMoneyFormula.ReceivableByPartnerSql(PartnerMoneyFormula.OnePartner)}) t",
            args, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        var payable = await db.ExecuteScalarAsync<decimal>(new CommandDefinition(
            $"SELECT t.amount FROM ({PartnerMoneyFormula.PayableByPartnerSql(PartnerMoneyFormula.OnePartner)}) t",
            args, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

        return new Amounts(Math.Max(receivable, 0m), Math.Max(payable, 0m));
    }
}
