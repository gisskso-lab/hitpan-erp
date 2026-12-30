using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Options;
using MudBlazor;

namespace HitPan.Web.Services;

/// <summary>
/// 20261230 결함 97 — 알림 창구. 권한 거절의 까닭이 공통 처리기와 화면에서 두 번 뜨지 않게 한다.
/// 규칙은 <see cref="ForbiddenNotice"/> 에 있고, 여기서는 띄우고 거두기만 한다. 그 밖의 알림은 그대로다.
/// </summary>
public sealed class HitPanSnackbar(NavigationManager navigation, TimeProvider clock, IOptions<SnackbarConfiguration> configuration)
    : SnackbarService(navigation, clock, configuration), ISnackbar
{
    private readonly HashSet<string> _reasons = new(StringComparer.Ordinal);
    private string? _lastReason;

    Snackbar? ISnackbar.Add(string message, Severity severity, Action<SnackbarOptions>? configure, string? key)
    {
        if (key is not null && key.StartsWith(ForbiddenNotice.KeyPrefix, StringComparison.Ordinal))
        {
            _reasons.Add(message);
            _lastReason = message;
        }
        else if (!string.IsNullOrEmpty(message))
        {
            message = ForbiddenNotice.Readable(message, _lastReason);
            foreach (var reason in ForbiddenNotice.Repeated(message, _reasons)) Withdraw(reason);
        }

        return Add(message, severity, configure, key);
    }

    /// <summary>화면이 안내 한 장으로 까닭을 보일 때 — 처리기의 알림을 거둔다.</summary>
    public void WithdrawForbidden()
    {
        foreach (var reason in _reasons.ToList()) Withdraw(reason);
    }

    private void Withdraw(string reason)
    {
        RemoveByKey(ForbiddenNotice.KeyPrefix + reason);
        _reasons.Remove(reason);
    }
}
