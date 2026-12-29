using System.Security.Claims;
using HitPan.Application.Interfaces;

namespace HitPan.API.Security;

/// <summary>
/// 20261229 DC-773 — 권한 확인 도우미.
/// </summary>
/// <param name="IsOwner">대표 계정인가.</param>
/// <param name="SeesAll">전부 볼 수 있나(대표 또는 물어본 권한이 켜진 직원).</param>
/// <param name="EmployeeId">본인 사원번호. 연결된 사원이 없으면 <c>null</c>(빈 글자도 <c>null</c> 로 맞춘다).</param>
/// <remarks>
/// 조회문에는 <see cref="SeesAll"/> 과 <see cref="EmployeeId"/> 를 둘 다 넘긴다 — <c>(@SeesAll = 1 OR employee_id = @Me)</c>.
/// 회사 · 사람 번호는 로그인 정보에서만 얻는다(#2).
/// </remarks>
public readonly record struct StaffScope(bool IsOwner, bool SeesAll, string? EmployeeId)
{
    /// <summary>물어본 메뉴의 「조회」로 범위를 정한다. 판정이 실패하면 본인 것만 + 경고 기록(#15).</summary>
    public static async Task<StaffScope> ResolveAsync(
        HttpContext http, IPermissionService permission, string menuCode, ILogger logger, CancellationToken ct)
    {
        var owner = http.User.HasClaim("account_type", "tenant_admin");
        var me = http.User.FindFirstValue("employee_id");
        if (string.IsNullOrWhiteSpace(me)) me = null;
        if (owner) return new StaffScope(true, true, me);

        var tenantId = http.Items["TenantId"]?.ToString();
        var userId = http.Items["UserId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId) || string.IsNullOrEmpty(userId)) return new StaffScope(false, false, me);

        var seesAll = false;
        try
        {
            seesAll = await permission.HasPermissionAsync(userId, tenantId, menuCode, "view", ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "[StaffScope] {Menu} 조회 판정 실패 — 본인 것만 보인다 tenant={TenantId}", menuCode, tenantId);
        }

        return new StaffScope(false, seesAll, me);
    }
}
