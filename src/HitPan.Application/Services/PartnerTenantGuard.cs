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

    /// <summary>자동발주는 업체를 상품에서 고르므로 고칠 자리를 상품으로 알린다.</summary>
    public const string DeletedAutoOrderSupplierMessage = "자동발주 공급처가 지운 업체입니다. 상품에서 다시 골라 주세요.";

    /// <summary>
    /// 20261231 — 전표를 새로 만들거나 고칠 때 부른다. 우리 회사 업체이고 지우지 않은 것인지 한 번에 본다. 지운 것이면 이름을 대고 다시 고르게 한다.
    /// </summary>
    /// <remarks>
    /// 「중지」는 막지 않는다. 반품 · 취소 · 수금 · 지급에서는 부르지 않는다. 막으면 지운 업체의 전표를 되돌리거나 남은 돈을 정리할 방법이 없다.
    /// 빈 번호는 건너뛴다. 업체를 고르라는 안내는 문마다 따로 한다. 첫 쓰기 앞에서 부른다.
    /// </remarks>
    /// <param name="deletedMessage">지운 업체일 때 보일 글. 비우면 이름을 대는 글을 쓴다.</param>
    public static async Task EnsurePartnersNotDeletedAsync(
        IDbConnection db, string? tenantId, IEnumerable<string?> partnerIds, IDbTransaction? tx, CancellationToken ct, string? deletedMessage = null)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(partnerIds);
        var ids = partnerIds.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (ids.Count == 0) return;
        if (string.IsNullOrWhiteSpace(tenantId)) throw new InvalidOperationException(NotThisTenantPartnerMessage);

        var rows = (await db.QueryAsync<(string Name, bool Deleted)>(new CommandDefinition(
            "SELECT partner_name, is_deleted FROM partners WHERE tenant_id = @TenantId AND partner_id IN @Ids ORDER BY partner_id",
            new { TenantId = tenantId, Ids = ids }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false)).ToList();
        if (rows.Count != ids.Count) throw new InvalidOperationException(NotThisTenantPartnerMessage);
        var deleted = rows.Where(x => x.Deleted).Select(x => x.Name).FirstOrDefault();
        if (deleted is not null) throw new InvalidOperationException(deletedMessage ?? $"「{deleted}」은(는) 지운 업체입니다. 업체를 다시 고른 뒤 저장해 주세요.");
    }
}
