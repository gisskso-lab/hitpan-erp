using System.Data;
using Dapper;

namespace HitPan.Application.Services;

/// <summary>
/// 경비 승인 권한 확인(D9 3번). 회계 화면과 결재관리가 승인 직전에 같은 거래 안에서 부른다.
/// </summary>
/// <remarks>승인에만 부른다. 반려는 부르지 않는다.</remarks>
public static class ExpenseApproverGuard
{
    /// <summary>화면에 그대로 보이는 글.</summary>
    public const string RefusedMessage = "본인이 올린 경비는 승인할 수 없습니다. 대표님이나 다른 결재자에게 요청해 주세요.";

    /// <summary>결재가 진행 중인 경비를 회계 화면에서 처리하려 할 때 보이는 글.</summary>
    public const string InApprovalMessage = "결재가 진행 중인 경비입니다. 결재관리에서 결재선대로 처리해 주세요.";

    /// <summary>누른 사람이 이 경비를 승인할 수 없으면 멈춘다. 대표는 지나간다.</summary>
    /// <param name="actorEmployeeId">누른 사람의 사원 번호. 경비를 올리려면 사원 번호가 있어야 하므로, 없으면 볼 것이 없다.</param>
    public static async Task EnsureAsync(
        IDbConnection db, IDbTransaction tx, string tenantId, string expenseId, string? actorEmployeeId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(actorEmployeeId)) return;

        // 경비가 든 표는 둘이다(직원 신청 · 경리 등록). 어느 쪽인지 모르므로 둘 다 본다.
        var owners = await db.QueryAsync<string?>(new CommandDefinition(
            """
            SELECT employee_id FROM hr_expense_requests WHERE tenant_id = @TenantId AND request_id = @Id
            UNION ALL
            SELECT employee_id FROM expenses WHERE tenant_id = @TenantId AND expense_id = @Id
            """,
            new { TenantId = tenantId, Id = expenseId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

        if (!owners.Any(o => string.Equals(o?.Trim(), actorEmployeeId.Trim(), StringComparison.OrdinalIgnoreCase))) return;
        if (await IsOwnerEmployeeAsync(db, tx, tenantId, actorEmployeeId, ct).ConfigureAwait(false)) return;
        throw new InvalidOperationException(RefusedMessage);
    }

    /// <summary>이 사원이 대표(부모계정, <c>users.is_parent = 1</c>)인가. 죽은 계정은 대표가 아니다. 결재관리도 이 함수로 본다.</summary>
    public static async Task<bool> IsOwnerEmployeeAsync(
        IDbConnection db, IDbTransaction? tx, string tenantId, string employeeId, CancellationToken ct)
    {
        var isParent = await db.QueryFirstOrDefaultAsync<int?>(new CommandDefinition(
            """
            SELECT u.is_parent
            FROM employees e
            INNER JOIN users u
              ON u.user_id = e.user_id
             AND u.tenant_id = e.tenant_id
             AND u.is_deleted = 0
             AND u.is_active = 1
            WHERE e.tenant_id = @TenantId AND e.employee_id = @EmployeeId
            """,
            new { TenantId = tenantId, EmployeeId = employeeId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

        return isParent == 1;
    }
}
