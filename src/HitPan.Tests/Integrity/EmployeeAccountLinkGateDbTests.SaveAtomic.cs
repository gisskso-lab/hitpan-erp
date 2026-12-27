using Dapper;
using HitPan.Application.DTOs.Permission;
using HitPan.Application.Services;
using HitPan.Infrastructure.Security;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 G-E23 (20261227 DF-E-009-②) — 권한 저장은 한 거래다: 모든 줄이 저장되거나 하나도 바뀌지 않는다.
/// </summary>
/// <remarks>
/// <para>격리 DB 에 방아쇠를 걸어 저장이 도중에 실패하게 만든다. 같은 저장을 메모리 표에서 보는 것이 G-4 ⓕ 다.</para>
/// <para><b>되돌리면 빨강</b> — 세부는 비공개.</para>
/// <para>⚠️ 개발 PC 는 SKIP — CI <c>db-gate</c> 가 유일한 계측 경로.</para>
/// </remarks>
public sealed partial class EmployeeAccountLinkGateDbTests
{
    [Fact(DisplayName = "G-E23 🔴 권한 저장이 도중에 실패하면 모든 줄이 저장 전 그대로 · 단계 그대로 — 다시 저장하면 모두 바뀜")]
    public async Task E23_Permission_Save_Is_One_Transaction()
    {
        if (!Ready("G-E23")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db);
        var staff = await InsertUserAsync(db, "stf2301", "직원");
        var perms = new PermissionService(db, new CurrentTenant());

        static MenuPermissionDto On(string code) => new()
        {
            MenuCode = code, CanView = true, CanCreate = true, CanUpdate = true, CanDelete = true, CanExport = true
        };
        SavePermissionsDto Dto() => new()
        {
            UserId = staff,
            Permissions = { On("COLLECTION"), On("USERS"), On("USERS_ACCOUNT"), On("USERS_SEAT") }
        };
        async Task<string> RowsAsync() => string.Join(" / ", await db.QueryAsync<string>(@"
            SELECT CONCAT(menu_code, ':', can_view + 0, can_create + 0, can_update + 0, can_delete + 0, can_export + 0)
            FROM user_permissions WHERE tenant_id = @T AND user_id = @U ORDER BY menu_code", new { T = _tenantA, U = staff }));

        await db.ExecuteAsync(@"
            INSERT INTO user_permissions (perm_id, tenant_id, user_id, menu_code, can_view, can_create, can_update, can_delete, can_export)
            VALUES (UUID(), @T, @U, 'COLLECTION', 1, 0, 0, 0, 0),
                   (UUID(), @T, @U, 'USERS', 1, 1, 1, 1, 1),
                   (UUID(), @T, @U, 'USERS_ACCOUNT', 1, 1, 1, 1, 1),
                   (UUID(), @T, @U, 'USERS_SEAT', 1, 1, 1, 1, 1)", new { T = _tenantA, U = staff });
        const string before = "COLLECTION:10000 / USERS:11111 / USERS_ACCOUNT:11111 / USERS_SEAT:11111";
        Assert.Equal(before, await RowsAsync());
        Assert.Equal(0, await perms.GetUsersLevelAsync(staff, _tenantA));

        await db.ExecuteAsync(@"
            CREATE TRIGGER trg_ge23_stop BEFORE INSERT ON user_permissions FOR EACH ROW
            BEGIN
              IF NEW.menu_code = 'USERS_ACCOUNT' THEN
                SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'G-E23 stop';
              END IF;
            END");
        try
        {
            var ex = await Assert.ThrowsAsync<MySqlException>(() => perms.SaveAsync(Dto(), _tenantA));
            Assert.Contains("G-E23 stop", ex.Message, StringComparison.Ordinal);
            Assert.Equal(before, await RowsAsync());
            Assert.Equal(0, await perms.GetUsersLevelAsync(staff, _tenantA));
        }
        finally
        {
            await db.ExecuteAsync("DROP TRIGGER IF EXISTS trg_ge23_stop");
        }

        // 대조군 — 끝까지 간 저장은 남는다. 확정됐는지는 다른 연결로 본다.
        await perms.SaveAsync(Dto(), _tenantA);
        await using var other = await OpenAsync();
        var saved = (await other.QueryAsync<string>(@"
            SELECT CONCAT(menu_code, ':', can_view + 0, can_create + 0, can_update + 0, can_delete + 0, can_export + 0)
            FROM user_permissions WHERE tenant_id = @T AND user_id = @U ORDER BY menu_code", new { T = _tenantA, U = staff })).ToList();
        Assert.Equal(["COLLECTION:11111", "USERS:00000", "USERS_ACCOUNT:00000", "USERS_SEAT:00000"], saved);
    }
}
