using Dapper;
using HitPan.Application.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>권한 확인 — 권한 화면을 열어 둔 사이 그 직원의 계정이 바뀐 때의 저장.</summary>
public sealed partial class EmployeeAccountLinkGateDbTests
{
    [Theory(DisplayName = "G-E31 🔴 권한 화면을 열어 둔 사이 계정이 없어지면 저장하지 않고 알린다 — 계정폐기 · 퇴사 · 없앤 뒤 새 계정을 만든 때")]
    [InlineData("retire")]
    [InlineData("resign")]
    [InlineData("renew")]
    public async Task E31_Stale_Account_Save_Is_Refused(string how)
    {
        if (!Ready("G-E31")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db);
        var users = new UserService(db, new NoOpAudit());
        var emp = await InsertEmployeeAsync(db, "3101", "열어둔직원");
        await CreateForEmployeeAsync(users, _tenantA, emp, "gone3101");
        var key = (await Perms(db).GetAllUsersPermissionsAsync(_tenantA)).Single(p => p.EmpName == "열어둔직원").UserId;
        await SaveMenusAsync(db, key, ViewOf("STOCK"));

        string? renewed = null;
        if (how == "resign") await new EmployeeService(db, new NoOpAudit()).DeleteAsync(_tenantA, emp);
        else await users.RetireAsync(key, _tenantA);
        if (how == "renew") renewed = await CreateForEmployeeAsync(users, _tenantA, emp, "gone3101b");
        var before = await AllPermRowsAsync(db);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => SaveMenusAsync(db, key, ViewOf("ACCOUNTING")));
        Assert.Equal("그 사이 계정이 바뀌었습니다. 화면을 다시 열어 주세요.", ex.Message);
        Assert.Equal(before, await AllPermRowsAsync(db));

        // 화면을 다시 열면 지금 주인에게 저장된다
        if (how == "resign") return;
        var fresh = (await Perms(db).GetAllUsersPermissionsAsync(_tenantA)).Single(p => p.EmpName == "열어둔직원").UserId;
        Assert.Equal(renewed ?? emp, fresh);
        await SaveMenusAsync(db, fresh, ViewOf("ACCOUNTING"));
        Assert.Equal("ACCOUNTING", await ShownAsync(db, emp));
    }

    [Fact(DisplayName = "G-E32 권한 저장 — 사용중지한 계정과 옛 방식으로 지운 계정이 연결에 남은 사원은 지금처럼 저장된다 · 다른 회사의 없어진 계정은 보지 않는다")]
    public async Task E32_Other_Saves_Unchanged()
    {
        if (!Ready("G-E32")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db);
        var paused = await InsertUserAsync(db, "paused3201", "사용중지", active: false);
        await InsertEmployeeAsync(db, "3201", "사용중지", paused);
        var dead = await InsertUserAsync(db, "dead3202", "죽은연결", active: false, deleted: true);
        await InsertEmployeeAsync(db, "3202", "죽은연결", dead);
        foreach (var key in new[] { paused, dead }) await SaveMenusAsync(db, key, ViewOf("STOCK"));

        var gone = await InsertUserAsync(db, "gone3203", "없어짐", active: false, deleted: true);
        await Assert.ThrowsAsync<InvalidOperationException>(() => SaveMenusAsync(db, gone, ViewOf("STOCK")));
        await db.ExecuteAsync("UPDATE users SET tenant_id = 'other-tenant' WHERE user_id = @U", new { U = gone });
        await SaveMenusAsync(db, gone, ViewOf("STOCK"));
        Assert.Equal(3, await CountAsync(db, "user_permissions"));
    }
}
