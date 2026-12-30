using Dapper;
using HitPan.Application.DTOs.Permission;
using HitPan.Application.DTOs.User;
using HitPan.Application.Services;
using HitPan.Contracts.Legal;
using HitPan.Infrastructure.Security;
using MySqlConnector;
using Xunit;
using UsersLevelModel = HitPan.Web.Services.UsersLevelModel;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 결함 12 · 14 — 계정이 없을 때 켜 둔 권한이 계정을 만든 뒤에도 이어지는가(권한 확인).
/// </summary>
/// <remarks>실물 서비스 · 출하 DDL 위 임시 DB. 개발 PC 는 SKIP, CI <c>db-gate</c> 가 잰다.</remarks>
public sealed partial class EmployeeAccountLinkGateDbTests
{
    private static PermissionService Perms(MySqlConnection db) => new(db, new CurrentTenant());

    private Task SaveMenusAsync(MySqlConnection db, string key, params MenuPermissionDto[] rows) =>
        Perms(db).SaveAsync(new SavePermissionsDto { UserId = key, Permissions = rows.ToList() }, _tenantA);

    private static MenuPermissionDto ViewOf(string code) => new() { MenuCode = code, CanView = true };

    /// <summary>표의 권한 줄 전부 — 「주인 메뉴:다섯 칸」. 회사를 가르지 않는다.</summary>
    private static async Task<List<string>> AllPermRowsAsync(MySqlConnection db) => (await db.QueryAsync<string>(@"
        SELECT CONCAT(tenant_id, ' ', user_id, ' ', menu_code, ':', can_view + 0, can_create + 0, can_update + 0, can_delete + 0, can_export + 0)
        FROM user_permissions ORDER BY 1")).ToList();

    private string PermRow(string owner, string cells, string? tenant = null) => $"{tenant ?? _tenantA} {owner} {cells}";

    private static List<string> Sorted(params string[] rows) => rows.Order(StringComparer.Ordinal).ToList();

    private async Task<bool> CanViewAsync(MySqlConnection db, string userId, string menu) =>
        await Perms(db).HasPermissionAsync(userId, _tenantA, menu, "view");

    /// <summary>권한 화면이 그 사원에게 보여 주는 「조회」가 켜진 메뉴.</summary>
    private async Task<string> ShownAsync(MySqlConnection db, string employeeId) => string.Join(",",
        (await Perms(db).GetAsync(employeeId, _tenantA))!.Permissions.Where(p => p.CanView).Select(p => p.MenuCode));

    [Fact(DisplayName = "G-E24 🔴 결함 12 — 계정이 없을 때 켠 권한이 새 계정으로 옮겨 감(다섯 칸 그대로 · 남는 줄 0) · 다른 사원과 다른 회사의 줄은 그대로")]
    public async Task E24_Permission_Follows_New_Account()
    {
        if (!Ready("G-E24")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db);
        var emp = await InsertEmployeeAsync(db, "2401", "무계정");
        var neighbor = await InsertEmployeeAsync(db, "2402", "이웃무계정");
        var otherTenant = Guid.NewGuid().ToString();

        await SaveMenusAsync(db, emp, ViewOf("ACCOUNTING"), new MenuPermissionDto { MenuCode = "PARTNER", CanUpdate = true, CanExport = true });
        await SaveMenusAsync(db, neighbor, ViewOf("STOCK"));
        // 사원번호가 같은 다른 회사 줄 — 회사 조건이 빠지면 함께 옮겨진다
        await db.ExecuteAsync(@"INSERT INTO user_permissions (perm_id, tenant_id, user_id, menu_code, can_view)
                                VALUES (UUID(), @O, @E, 'PAYROLL', 1)", new { O = otherTenant, E = emp });
        Assert.Equal("ACCOUNTING", await ShownAsync(db, emp));

        var uid = await CreateForEmployeeAsync(new UserService(db, new NoOpAudit()), _tenantA, emp, "carry2401");

        Assert.Equal(Sorted(
            PermRow(uid, "ACCOUNTING:10000"), PermRow(uid, "PARTNER:00101"),
            PermRow(neighbor, "STOCK:10000"), PermRow(emp, "PAYROLL:10000", otherTenant)), Sorted((await AllPermRowsAsync(db)).ToArray()));
        Assert.True(await CanViewAsync(db, uid, "ACCOUNTING"), "🔴 계정이 없을 때 켠 권한이 계정을 만든 뒤 사라졌다");
        Assert.True(await Perms(db).HasPermissionAsync(uid, _tenantA, "PARTNER", "update"));
        Assert.False(await CanViewAsync(db, uid, "PARTNER"));
        Assert.Equal("ACCOUNTING", await ShownAsync(db, emp));
    }

    [Fact(DisplayName = "G-E25 🔴 결함 12 — 권한을 옮기다 실패하면 계정도 연결도 권한 줄도 만들기 전 그대로(한 거래) · 다시 만들면 됨")]
    public async Task E25_Permission_Carry_Is_One_Transaction()
    {
        if (!Ready("G-E25")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db);
        var emp = await InsertEmployeeAsync(db, "2501", "무계정");
        await SaveMenusAsync(db, emp, ViewOf("ACCOUNTING"));
        var svc = new UserService(db, new NoOpAudit());
        var users0 = await CountAsync(db, "users");

        await db.ExecuteAsync(@"CREATE TRIGGER trg_ge25_stop BEFORE UPDATE ON user_permissions FOR EACH ROW
                                SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'G-E25 stop'");
        try
        {
            var ex = await Assert.ThrowsAsync<MySqlException>(() => CreateForEmployeeAsync(svc, _tenantA, emp, "carry2501"));
            Assert.Contains("G-E25 stop", ex.Message, StringComparison.Ordinal);
        }
        finally
        {
            await db.ExecuteAsync("DROP TRIGGER IF EXISTS trg_ge25_stop");
        }
        await using (var other = await OpenAsync())
        {
            Assert.Equal(users0, await CountAsync(other, "users"));
            Assert.Equal((null, null), await EmpLinkAsync(other, emp));
            Assert.Equal([PermRow(emp, "ACCOUNTING:10000")], await AllPermRowsAsync(other));
        }

        var uid = await CreateForEmployeeAsync(svc, _tenantA, emp, "carry2501");
        Assert.True(await CanViewAsync(db, uid, "ACCOUNTING"));
    }

    [Fact(DisplayName = "G-E26 🔴 결함 12 — 계정을 없앴다 다시 만들면 옛 권한이 되살아나지 않음 · 퇴사한 사원 자리에 새로 넣은 사원에게 앞사람 권한 0")]
    public async Task E26_Old_Permission_Does_Not_Come_Back()
    {
        if (!Ready("G-E26")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db);
        var svc = new UserService(db, new NoOpAudit());
        var emp = await InsertEmployeeAsync(db, "2601", "무계정");
        await SaveMenusAsync(db, emp, ViewOf("ACCOUNTING"));

        var first = await CreateForEmployeeAsync(svc, _tenantA, emp, "carry2601");
        await svc.RetireAsync(first, _tenantA);
        Assert.Equal("", await ShownAsync(db, emp));   // 복사였다면 사원번호 줄이 남아 켜진 채로 보인다
        var second = await CreateForEmployeeAsync(svc, _tenantA, emp, "carry2601b");
        Assert.NotEqual(first, second);
        Assert.False(await CanViewAsync(db, second, "ACCOUNTING"), "🔴 없앤 계정의 권한이 새 계정에서 되살아났다");

        // 사원을 지웠다(퇴사) 같은 이름으로 다시 만든 때 — 계정이 없던 앞사람의 줄이 새 사원에게 가지 않는다
        var gone = await InsertEmployeeAsync(db, "2602", "같은이름");
        await SaveMenusAsync(db, gone, ViewOf("PAYROLL"));
        await new EmployeeService(db, new NoOpAudit()).DeleteAsync(_tenantA, gone);
        var again = await InsertEmployeeAsync(db, "2603", "같은이름");
        var third = await CreateForEmployeeAsync(svc, _tenantA, again, "carry2603");
        Assert.False(await CanViewAsync(db, third, "PAYROLL"));
        Assert.Equal("", await ShownAsync(db, again));
    }

    [Fact(DisplayName = "G-E27 🔴 결함 12 — 권한 화면을 열어 둔 사이 계정이 생기면, 옛 사원번호로 보낸 저장도 새 계정에 먹음 · 사원번호로 남는 줄 0")]
    public async Task E27_Stale_Screen_Save_Reaches_Account()
    {
        if (!Ready("G-E27")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db);
        var emp = await InsertEmployeeAsync(db, "2701", "무계정");
        await SaveMenusAsync(db, emp, ViewOf("STOCK"), ViewOf("LEDGER"));
        var staleKey = (await Perms(db).GetAllUsersPermissionsAsync(_tenantA)).Single(p => p.EmpName == "무계정").UserId;
        Assert.Equal(emp, staleKey);

        var uid = await CreateForEmployeeAsync(new UserService(db, new NoOpAudit()), _tenantA, emp, "carry2701");
        await SaveMenusAsync(db, staleKey, ViewOf("ACCOUNTING"), new MenuPermissionDto { MenuCode = "STOCK" });   // 회계 켬 · 재고 끔

        Assert.Equal(Sorted(PermRow(uid, "ACCOUNTING:10000"), PermRow(uid, "LEDGER:10000"), PermRow(uid, "STOCK:00000")),
            Sorted((await AllPermRowsAsync(db)).ToArray()));
        Assert.True(await CanViewAsync(db, uid, "ACCOUNTING"), "🔴 저장했다고 하는데 권한이 안 먹는다");
        Assert.False(await CanViewAsync(db, uid, "STOCK"));

        // 다른 회사의 사원번호로는 풀지 않는다 — 회사 조건
        await Perms(db).SaveAsync(new SavePermissionsDto { UserId = emp, Permissions = { ViewOf("PAYROLL") } }, "other-tenant");
        Assert.False(await CanViewAsync(db, uid, "PAYROLL"));
        Assert.Contains(PermRow(emp, "PAYROLL:10000", "other-tenant"), await AllPermRowsAsync(db));
    }

    [Fact(DisplayName = "G-E28 🔴 결함 12 — 계정 만들기와 권한 저장이 겹치면 저장이 기다렸다가 새 계정에 적음")]
    public async Task E28_Save_Waits_For_Account_Creation()
    {
        if (!Ready("G-E28")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db);
        var emp = await InsertEmployeeAsync(db, "2801", "무계정");
        var uid = await InsertUserAsync(db, "carry2801", "무계정");

        await using var maker = await OpenAsync();
        await using var saver = await OpenAsync();
        var tx = await maker.BeginTransactionAsync();
        // 계정 만들기의 연결 단계까지 간 순간 — 사원 줄을 쥔 채 아직 확정 전
        await maker.ExecuteAsync("UPDATE employees SET user_id = @U WHERE employee_id = @E", new { U = uid, E = emp }, tx);
        var save = Task.Run(() => SaveMenusAsync(saver, emp, ViewOf("ACCOUNTING")));
        try
        {
            await WaitForLockWaitAsync(saver, save, "권한 저장");
        }
        catch (Exception first)
        {
            throw await DrainOnFailureAsync(first, save, tx, "권한 저장");
        }
        await tx.CommitAsync();
        await save.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal([PermRow(uid, "ACCOUNTING:10000")], await AllPermRowsAsync(db));
        Assert.True(await CanViewAsync(db, uid, "ACCOUNTING"));
    }

    [Fact(DisplayName = "G-E29 결함 12 — 이미 계정이 있는 사원의 남은 줄은 저절로 켜지 않음(살아 있는 계정 · 옛 방식으로 지운 계정) · 연결 칸이 빈 글자인 사원은 계정 없음과 같음")]
    public async Task E29_Leftover_Rows_Are_Not_Turned_On()
    {
        if (!Ready("G-E29")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db);
        var svc = new UserService(db, new NoOpAudit());
        async Task LeftoverAsync(string emp) => await db.ExecuteAsync(@"
            INSERT INTO user_permissions (perm_id, tenant_id, user_id, menu_code, can_view) VALUES (UUID(), @T, @E, 'PAYROLL', 1)",
            new { T = _tenantA, E = emp });

        // ① 살아 있는 계정 — 다시 저장해도 남은 줄이 섞이지 않는다
        var liveUser = await InsertUserAsync(db, "live2901", "계정있음");
        var live = await InsertEmployeeAsync(db, "2901", "계정있음", liveUser);
        await LeftoverAsync(live);
        await SaveMenusAsync(db, liveUser, ViewOf("STOCK"));
        Assert.False(await CanViewAsync(db, liveUser, "PAYROLL"));
        Assert.Equal("STOCK", await ShownAsync(db, live));

        // ② 옛 방식으로 지운 계정이 연결에 남은 사원 — 권한 화면에는 안 보이던 줄이 새 계정에서 켜지지 않는다
        var dead = await InsertEmployeeAsync(db, "2902", "죽은연결", await InsertUserAsync(db, "dead2902", "죽은연결", active: false, deleted: true));
        await LeftoverAsync(dead);
        Assert.Equal("", await ShownAsync(db, dead));
        var renewed = await CreateForEmployeeAsync(svc, _tenantA, dead, "new2902");
        Assert.False(await CanViewAsync(db, renewed, "PAYROLL"), "🔴 대표가 화면에서 보지 못한 권한이 켜졌다");

        // ③ 연결 칸이 빈 글자 — 화면이 주는 열쇠가 사원번호이고, 계정을 만들면 이어진다
        var blank = await InsertEmployeeAsync(db, "2903", "빈연결", "");
        var key = (await Perms(db).GetAllUsersPermissionsAsync(_tenantA)).Single(p => p.EmpName == "빈연결").UserId;
        Assert.Equal(blank, key);
        await SaveMenusAsync(db, key, ViewOf("ACCOUNTING"));
        var uid = await CreateForEmployeeAsync(svc, _tenantA, blank, "new2903");
        Assert.True(await CanViewAsync(db, uid, "ACCOUNTING"));
    }

    [Fact(DisplayName = "G-E31 🔴 결함 12 — 계정이 있을 때 사원번호로 남아 있던 줄은 계정을 폐기하고 다시 만들어도 켜지지 않음 · 폐기한 뒤 새로 켠 권한은 이어짐 · 다른 사원과 다른 회사의 줄은 그대로")]
    public async Task E31_Leftover_Rows_Stay_Off_After_Retire()
    {
        if (!Ready("G-E31")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db);
        var svc = new UserService(db, new NoOpAudit());
        var otherTenant = Guid.NewGuid().ToString();
        var oldUser = await InsertUserAsync(db, "old3101", "옛줄");
        var emp = await InsertEmployeeAsync(db, "3101", "옛줄", oldUser);
        var neighbor = await InsertEmployeeAsync(db, "3102", "이웃무계정");
        await SaveMenusAsync(db, neighbor, ViewOf("STOCK"));
        foreach (var tenant in new[] { _tenantA, otherTenant })
            await db.ExecuteAsync(@"INSERT INTO user_permissions (perm_id, tenant_id, user_id, menu_code, can_view)
                                    VALUES (UUID(), @T, @E, 'PAYROLL', 1)", new { T = tenant, E = emp });
        Assert.Equal("", await ShownAsync(db, emp));   // 계정이 있는 동안 권한 화면에는 안 보인다

        await svc.RetireAsync(oldUser, _tenantA);
        Assert.Equal("", await ShownAsync(db, emp));
        await SaveMenusAsync(db, emp, ViewOf("ACCOUNTING"));   // 폐기한 뒤 화면에서 새로 켠 것
        var renewed = await CreateForEmployeeAsync(svc, _tenantA, emp, "new3101");

        Assert.False(await CanViewAsync(db, renewed, "PAYROLL"), "🔴 대표가 화면에서 켠 적 없는 옛 권한이 새 계정에서 켜졌다");
        Assert.Equal(Sorted(PermRow(renewed, "ACCOUNTING:10000"), PermRow(neighbor, "STOCK:10000"), PermRow(emp, "PAYROLL:10000", otherTenant)),
            Sorted((await AllPermRowsAsync(db)).ToArray()));
    }

    [Fact(DisplayName = "G-E30 🔴 결함 12 · 14 — 실제 요청으로: 켠 권한이 없는 새 직원의 첫 화면은 안내 한 장 · 계정 전에 회계 조회를 켠 직원은 안내 없이 회계가 열림")]
    public async Task E30_First_Screen_After_Account()
    {
        if (!Ready("G-E30")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db);
        var owner = await StaffAsync(db, "owner01", 0, parent: true);
        var web = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);

        async Task<(UsersLevelModel Me, string Role)> FirstLoginAsync(string empNo, string login, string? menu)
        {
            var emp = await InsertEmployeeAsync(db, empNo, login);
            if (menu is not null)
            {
                var saved = await PipeAsync(db, "POST", "/api/permissions", owner,
                    $"{{\"userId\":\"{emp}\",\"permissions\":[{{\"menuCode\":\"{menu}\",\"canView\":true}}]}}");
                Assert.True(Ok2xx(saved), $"권한 저장 → {saved.Status} · {saved.Body}");
            }
            var made = await PipeAsync(db, "POST", "/api/users/for-employee", owner, ForEmployeeJson(emp, login));
            Assert.True(Ok2xx(made), $"계정 만들기 → {made.Status} · {made.Body}");
            var uid = await db.QuerySingleAsync<string>("SELECT user_id FROM employees WHERE employee_id = @E", new { E = emp });
            var sid = Guid.NewGuid().ToString();
            await db.ExecuteAsync(@"INSERT INTO user_sessions (session_id, user_id, tenant_id, expires_at, device_kind)
                                    VALUES (@S, @U, @T, UTC_TIMESTAMP(6) + INTERVAL 8 HOUR, 'pc')", new { S = sid, U = uid, T = _tenantA });
            await db.ExecuteAsync(@"INSERT INTO user_terms_consent (consent_id, tenant_id, user_id, terms_version,
                    agree_service, agree_privacy, agree_subscription, agree_data_ownership, agreed_at, client_ip)
                    VALUES (UUID(), @T, @U, @V, 1, 1, 1, 1, NOW(3), '127.0.0.1')", new { T = _tenantA, U = uid, V = RequiredTerms.Version });
            var my = await PipeAsync(db, "GET", "/api/users/my-level", new Who(uid, "tenant_user", sid, null));
            Assert.True(my.Status == 200, $"my-level → {my.Status} · {my.Body}");
            return (System.Text.Json.JsonSerializer.Deserialize<UsersLevelModel>(my.Body, web)!,
                    await db.QuerySingleAsync<string>("SELECT role FROM employees WHERE employee_id = @E", new { E = emp }));
        }

        // 권한 0 — 사원의 기본 역할(출하 DDL)은 sales_user 다. 그래도 안내가 나와야 한다.
        var (none, role) = await FirstLoginAsync("3001", "first3001", null);
        Assert.Equal("sales_user", role);
        Assert.True(UsersLevelModel.NoViewableWork(none));
        Assert.False(UsersLevelModel.ShowTaxInvoiceCard(none));

        var (accounting, _) = await FirstLoginAsync("3002", "first3002", "ACCOUNTING");
        Assert.Equal(["ACCOUNTING"], accounting.ViewMenus);
        Assert.False(UsersLevelModel.NoViewableWork(accounting));
        Assert.True(UsersLevelModel.CanView(accounting, "ACCOUNTING"));
    }
}
