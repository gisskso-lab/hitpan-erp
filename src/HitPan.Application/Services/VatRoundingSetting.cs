using System.Data;
using Dapper;
using HitPan.Contracts;

namespace HitPan.Application.Services;

/// <summary>회사가 고른 부가세 끝전 설정을 읽는다(20261230 D9 2번).</summary>
/// <remarks>전에는 저장만 되고 셈에서 읽는 곳이 없었다. 화면에서 고를 수 있는 값은 「반올림」과 「버림」 둘이다.</remarks>
public static class VatRoundingSetting
{
    /// <summary>저장된 값 그대로. 설정 줄이 없거나 비었으면 <see cref="LineTax.Round"/>.</summary>
    /// <param name="tenantId">로그인 정보에서 온 회사 번호.</param>
    public static async Task<string> ReadAsync(IDbConnection db, IDbTransaction? tx, string tenantId, CancellationToken ct)
    {
        var saved = await db.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
            "SELECT vat_round_type FROM tenant_settings WHERE tenant_id = @TenantId",
            new { TenantId = tenantId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(saved) ? LineTax.Round : saved.Trim();
    }
}
