using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace HitPan.API.Authorization;

/// <summary>
/// 20261230 결함 97 — 권한 확인. 적은 칸 가운데 <b>하나라도</b> 켜져 있으면 지난다.
/// 예: [RequireAnyPermission("QUOTATION:view", "PARTNER:update")]
/// </summary>
/// <remarks><see cref="RequirePermissionAttribute"/> 는 겹쳐 붙이면 <b>모두</b> 있어야 한다. 칸은 「메뉴:동작」으로 적는다(동작 = view · create · update · delete · export).</remarks>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true)]
public sealed class RequireAnyPermissionAttribute : TypeFilterAttribute
{
    public RequireAnyPermissionAttribute(params string[] slots)
        : base(typeof(AnyPermissionFilter))
    {
        // 잘못 적은 칸은 조용히 「조회」로 읽히지 않고 바로 드러나야 한다.
        _ = AnyPermissionFilter.Parse(slots);
        Slots = slots;
        Arguments = new object[] { slots };
    }

    /// <summary>「메뉴:동작」 목록.</summary>
    public IReadOnlyList<string> Slots { get; }
}

/// <summary><see cref="RequireAnyPermissionAttribute"/> 가 주입하는 필터. 대표 계정은 권한 서비스가 늘 참으로 답한다.</summary>
public sealed class AnyPermissionFilter : IAsyncAuthorizationFilter
{
    private readonly IPermissionService _permission;
    private readonly ICurrentTenant _currentTenant;
    private readonly (string Menu, string Action)[] _slots;

    public AnyPermissionFilter(IPermissionService permission, ICurrentTenant currentTenant, string[] slots)
    {
        _permission = permission;
        _currentTenant = currentTenant;
        _slots = Parse(slots);
    }

    internal static (string Menu, string Action)[] Parse(string[] slots)
    {
        if (slots.Length == 0) throw new ArgumentException("칸을 하나 이상 적어야 한다.", nameof(slots));
        return slots.Select(s =>
        {
            var parts = s.Split(':');
            if (parts.Length != 2 || PermissionService.MenuNameOf(parts[0]) is null || PermissionDenied.ActionName(parts[1]) is null)
                throw new ArgumentException($"모르는 칸이다: {s}", nameof(slots));
            return (parts[0], parts[1]);
        }).ToArray();
    }

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        if (string.IsNullOrEmpty(_currentTenant.UserId) || string.IsNullOrEmpty(_currentTenant.TenantId))
        {
            context.Result = new ForbidResult();
            return;
        }

        // 연결 하나를 나눠 쓰므로 차례로 읽는다(#16).
        foreach (var (menu, action) in _slots)
        {
            if (await _permission.HasPermissionAsync(
                    _currentTenant.UserId, _currentTenant.TenantId, menu, action, context.HttpContext.RequestAborted).ConfigureAwait(false))
                return;
        }

        context.Result = PermissionDenied.Result(_slots);
    }
}
