using HitPan.Application.DTOs.Permission;

namespace HitPan.Application.Interfaces;

public interface IPermissionService
{
    Task<List<UserPermissionDto>> GetAllUsersPermissionsAsync(string tenantId, CancellationToken ct = default);
    Task<UserPermissionDto?> GetAsync(string userId, string tenantId, CancellationToken ct = default);
    Task SaveAsync(SavePermissionsDto dto, string tenantId, CancellationToken ct = default);
    Task<bool> HasPermissionAsync(string userId, string tenantId, string menuCode, string action, CancellationToken ct = default);

    // 20261005작5 §5-1 — 「직원 계정 관리」 단계(0~3). 구현체 전수 grep(#12): PermissionService 하나 · 시험 가짜 0(Moq 만).
    Task<int> GetUsersLevelAsync(string userId, string tenantId, CancellationToken ct = default);

    // 20261225 직원 권한 갈래 B §3-2 — 내가 볼 수 있는 메뉴 코드(대표 = 전부 · 직원 = 「조회」 가 켜진 것).
    //   구현체 전수 grep(#12): PermissionService 하나 · 시험 가짜 = DispatchProxy 3곳(DataResetParentOnlyGateTests 2 · MyLevelApprovalViewGateTests 1 · 모르는 함수는 던짐) · Moq 0.
    Task<List<string>> GetViewableMenusAsync(string userId, string tenantId, CancellationToken ct = default);

    // 20261229 결함 13 · 15 — 메뉴 코드 → 내가 할 수 있는 동작(대표 = 전부 · 직원 = 켜진 칸). 구현체 = PermissionService 하나(#12).
    Task<Dictionary<string, MenuActionsDto>> GetMenuActionsAsync(string userId, string tenantId, CancellationToken ct = default);
}
