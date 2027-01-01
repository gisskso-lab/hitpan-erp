using System.Data;
using Dapper;

namespace HitPan.Application.Services;

/// <summary>누른 계정을 감사 기록에 한 줄 남긴다(20261231). 사원 번호 칸에는 사원 번호만 적으므로, 계정은 여기에 남긴다.</summary>
/// <remarks>업무를 바꾸는 바로 그 거래에서 부른다. 업무가 되돌아가면 이 줄도 함께 사라진다.</remarks>
internal static class AccountTrail
{
    public static Task WriteAsync(
        IDbConnection db, IDbTransaction tx, string tenantId, string? userId, string action, string entityType, string entityId, string reason, CancellationToken ct)
        => db.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO audit_trail (log_id, tenant_id, user_id, action_type, entity_type, entity_id, reason)
            VALUES (UUID(), @TenantId, @UserId, @Action, @EntityType, @EntityId, @Reason)
            """,
            new { TenantId = tenantId, UserId = string.IsNullOrWhiteSpace(userId) ? null : userId, Action = action, EntityType = entityType, EntityId = entityId, Reason = reason },
            transaction: tx, cancellationToken: ct));
}
