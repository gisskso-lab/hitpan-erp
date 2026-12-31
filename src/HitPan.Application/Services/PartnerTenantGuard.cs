using System.Data;
using Dapper;

namespace HitPan.Application.Services;

/// <summary>저장할 업체가 그 회사의 업체인지 본다(20261231). 상품을 보는 <see cref="ItemTenantGuard"/> 와 같은 꼴이다.</summary>
/// <remarks>
/// 첫 쓰기 전에 부른다. 다른 회사 업체인지 없는 업체인지 가르지 않고 같은 글로 알린다.
/// 거래를 멈춘 업체는 거르지 않는다. 옛 자료를 고치는 일이 갑자기 막히면 안 된다.
/// </remarks>
public static class PartnerTenantGuard
{
    /// <summary>화면에 그대로 보이는 글.</summary>
    public const string NotThisTenantPartnerMessage =
        "이 회사에 등록되지 않은 업체라 저장할 수 없습니다. 업체를 다시 골라 주세요.";

    /// <param name="tenantId">로그인 정보에서 온 회사 번호. 비면 거절한다.</param>
    /// <param name="partnerId">저장할 업체 번호. 비면 거절한다.</param>
    /// <param name="tx">부르는 쪽 거래가 열려 있으면 넘긴다.</param>
    public static async Task EnsurePartnerBelongsToTenantAsync(
        IDbConnection db, string tenantId, string? partnerId, IDbTransaction? tx, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        if (!string.IsNullOrWhiteSpace(tenantId) && !string.IsNullOrWhiteSpace(partnerId)
            && await db.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM partners WHERE tenant_id = @TenantId AND partner_id = @PartnerId",
                new { TenantId = tenantId, PartnerId = partnerId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false) == 1)
            return;
        throw new InvalidOperationException(NotThisTenantPartnerMessage);
    }
}
