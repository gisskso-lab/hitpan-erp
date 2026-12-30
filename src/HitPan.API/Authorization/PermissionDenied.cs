using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Authorization;

/// <summary>
/// 20261230 결함 97 — 권한이 없을 때 화면에 보일 글. 켜야 할 줄과 칸의 이름을 「권한 설정」 화면에 보이는 그대로 말한다.
/// 답의 꼴은 <c>403 {"message": "…"}</c> — 화면의 <c>ApiErrorText.Extract</c> 가 읽는 칸이다.
/// </summary>
public static class PermissionDenied
{
    /// <summary>줄 이름을 모를 때의 글(<see cref="UsersLevelFilter"/> 와 같은 글).</summary>
    private const string Plain = "이 기능을 쓸 권한이 없습니다. 대표님께 권한을 요청하세요.";

    /// <summary>자동 발주에서 매입까지 하지 않은 까닭 — 고객에게 그대로 보인다.</summary>
    public const string AutoReceiveSkipped =
        "발주서만 만들었습니다 — 「매입명세서」 등록과 수정 권한이 없어 매입확정까지 하지 않았습니다. 매입을 맡은 직원에게 알려 주세요.";

    /// <summary>자동 발주가 매입 전표를 만들고 확정까지 해도 되는 직원인가 — 「매입명세서」 등록과 수정 둘 다.</summary>
    public static async Task<bool> CanAutoReceiveAsync(IPermissionService permission, string? userId, string tenantId, CancellationToken ct) =>
        !string.IsNullOrEmpty(userId)
        && await permission.HasPermissionAsync(userId, tenantId, "PURCHASE", "create", ct).ConfigureAwait(false)
        && await permission.HasPermissionAsync(userId, tenantId, "PURCHASE", "update", ct).ConfigureAwait(false);

    /// <summary>권한 설정 화면의 칸 이름. 모르는 동작이면 <c>null</c>.</summary>
    internal static string? ActionName(string action) => action switch
    {
        "view" => "조회",
        "create" => "등록",
        "update" => "수정",
        "delete" => "삭제",
        "export" => "출력",
        _ => null
    };

    public static string Text(params (string Menu, string Action)[] slots)
    {
        var names = new List<string>();
        foreach (var (menu, action) in slots)
        {
            if (PermissionService.MenuNameOf(menu) is not { } menuName || ActionName(action) is not { } actionName) return Plain;
            names.Add($"「{menuName}」 {actionName}");
        }

        if (names.Count == 0) return Plain;
        var what = slots.Any(s => s.Action == "view") ? "볼 권한이 없습니다." : "이 일을 할 권한이 없습니다.";
        var which = names.Count > 1 ? string.Join(", ", names) + " 가운데 하나를" : names[0] + (slots[0].Action == "view" || slots[0].Action == "delete" ? "를" : "을");
        return $"{what} 대표님께 「권한 설정」에서 {which} 켜 달라고 말씀해 주세요.";
    }

    public static ObjectResult Result(params (string Menu, string Action)[] slots) =>
        new(new { message = Text(slots) }) { StatusCode = StatusCodes.Status403Forbidden };
}
