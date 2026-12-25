using Dapper;
using HitPan.Application.DTOs.Permission;
using HitPan.Application.Services;
using HitPan.Infrastructure.Security;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 G-E22 (20261225 DC-753) — 2단계 직원의 [사용 안 함] · [다시 사용] 울타리가 「직원 계정 관리」 단계 판정과 같은 답을 내나.
/// </summary>
/// <remarks>
/// <para>판정은 C#(<see cref="PermissionService.UsersLevelFromRows"/>)과 SQL(<see cref="PermissionService.HasUsersLevelSql"/>) 두 벌이다
/// — UPDATE 조건 안에서 판정해야 하는 자리가 있어서다. 두 벌이 갈라지면 화면은 「없음」인데 서버는 「권한자」라고 거절한다.</para>
/// <para><b>되돌리면 빨강</b> — 울타리를 「보기 칸만 보는」 옛 조건으로 되돌리면 ② 가, SQL 에서 2단계 예외를 빼면 ① 과 ③ 이.</para>
/// <para>⚠️ 개발 PC 는 SKIP — CI <c>db-gate</c> 가 유일한 계측 경로.</para>
/// </remarks>
public sealed partial class EmployeeAccountLinkGateDbTests
{
    [Fact(DisplayName = "G-E22 🔴 단계 판정 두 벌 일치 — 세 줄의 모든 꼴에서 SQL = C# · 옛 전체허용(0단계) 직원의 계정은 2단계 직원이 끄고 켤 수 있다 · 전체허용 뒤 따로 고른 2단계와 단계를 가진 직원은 403 target_has_users_level · 대조군(보기 칸만 보는 옛 판정은 0단계도 권한자로 본다)")]
    public async Task E22_Staff_Fence_Matches_Users_Level()
    {
        if (!Ready("G-E22")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db);
        var actor = await InsertUserAsync(db, "act2201", "2단계직원");
        var target = await InsertUserAsync(db, "tgt2202", "대상");
        var perms = new PermissionService(db, new CurrentTenant());

        async Task PutAsync(string user, params MenuPermissionDto[] rows)
        {
            await db.ExecuteAsync("DELETE FROM user_permissions WHERE tenant_id = @T AND user_id = @U", new { T = _tenantA, U = user });
            foreach (var r in rows)
                await db.ExecuteAsync(@"
                    INSERT INTO user_permissions (perm_id, tenant_id, user_id, menu_code, can_view, can_create, can_update, can_delete, can_export)
                    VALUES (UUID(), @T, @U, @M, @V, @C, @Up, @D, @E)",
                    new { T = _tenantA, U = user, M = r.MenuCode, V = r.CanView, C = r.CanCreate, Up = r.CanUpdate, D = r.CanDelete, E = r.CanExport });
        }

        static MenuPermissionDto P(string code, bool view, int fourBits = 0) => new()
        {
            MenuCode = code, CanView = view,
            CanCreate = (fourBits & 1) != 0, CanUpdate = (fourBits & 2) != 0, CanDelete = (fourBits & 4) != 0, CanExport = (fourBits & 8) != 0
        };

        // ① 세 줄의 모든 꼴 — USERS 32꼴 + 줄 없음 × 뒤 두 줄 각각(줄 없음 · 꺼짐 · 켜짐)
        var users = Enumerable.Range(0, 32).Select(b => (MenuPermissionDto?)P("USERS", (b & 16) != 0, b & 15)).Append(null).ToList();
        foreach (var u in users)
        foreach (var account in new bool?[] { null, false, true })
        foreach (var seat in new bool?[] { null, false, true })
        {
            var rows = new List<MenuPermissionDto>();
            if (u is not null) rows.Add(u);
            if (account is { } a) rows.Add(P("USERS_ACCOUNT", a));
            if (seat is { } s) rows.Add(P("USERS_SEAT", s));
            await PutAsync(target, rows.ToArray());

            var level = PermissionService.UsersLevelFromRows(rows);
            Assert.Equal(level, await perms.GetUsersLevelAsync(target, _tenantA));
            var sql = await db.ExecuteScalarAsync<long>(
                "SELECT COUNT(*) FROM users u WHERE u.user_id = @U AND u.tenant_id = @T AND " + PermissionService.HasUsersLevelSql,
                new { U = target, T = _tenantA });
            Assert.True(sql == (level > 0 ? 1 : 0),
                "🔴 단계 판정이 갈라졌다 — C# " + level + "단계 · SQL " + sql + " · 켜진 칸 "
                + string.Join(" / ", rows.Select(r => $"{r.MenuCode}:{r.CanView},{r.CanCreate},{r.CanUpdate},{r.CanDelete},{r.CanExport}")));
        }

        // ② 옛 전체허용 — 화면에 「없음」(0단계)인 직원 ⇒ 2단계 직원이 끄고 다시 켤 수 있다
        var svc = new UserService(db, new NoOpAudit());
        await PutAsync(target, P("USERS", true, 15), P("USERS_ACCOUNT", true), P("USERS_SEAT", true));
        Assert.Equal(0, await perms.GetUsersLevelAsync(target, _tenantA));
        Assert.False(await OldStaffJudgeAsync(db, target), "대조군 무효 — 보기 칸만 보는 옛 판정은 이 직원을 권한자로 봐야 한다");
        await svc.SuspendAsStaffAsync(target, actor, _tenantA);
        Assert.False(await IsActiveAsync(db, target), "0단계 직원의 계정을 2단계 직원이 못 껐다");
        await svc.ResumeAsStaffAsync(target, actor, _tenantA);
        Assert.True(await IsActiveAsync(db, target), "0단계 직원의 계정을 2단계 직원이 못 켰다");

        // ③ 단계를 가진 직원 — 전체허용 뒤 따로 고른 2단계 · 단계만 고른 1 · 2 · 3 ⇒ 403 · 상태 그대로
        MenuPermissionDto[][] holders =
        [
            [P("USERS", true, 15), P("USERS_ACCOUNT", true), P("USERS_SEAT", false)],
            [P("USERS", true), P("USERS_ACCOUNT", false), P("USERS_SEAT", false)],
            [P("USERS", true), P("USERS_ACCOUNT", true), P("USERS_SEAT", false)],
            [P("USERS", true), P("USERS_ACCOUNT", true), P("USERS_SEAT", true)],
        ];
        foreach (var rows in holders)
        {
            await PutAsync(target, rows);
            var ex = await Assert.ThrowsAsync<AccountActionForbiddenException>(() => svc.SuspendAsStaffAsync(target, actor, _tenantA));
            Assert.Equal("target_has_users_level", ex.Code);
            Assert.True(await IsActiveAsync(db, target), "단계를 가진 직원의 계정이 2단계 직원 손에 꺼졌다");
        }
    }
}
