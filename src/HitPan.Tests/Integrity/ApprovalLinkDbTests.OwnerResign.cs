using Dapper;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>대표 계정과 이어진 사원은 퇴사 처리하지 않는다. 퇴사하면 결재관리에 못 들어가고 되돌릴 길이 없다.</summary>
public sealed partial class ApprovalLinkDbTests
{
    private const string OwnerResignMessage = "대표 계정과 이어진 사원은 퇴사 처리할 수 없습니다. 대표가 바뀌었으면 사원 정보의 이름을 고쳐 주세요.";

    [Fact(DisplayName = "대표 퇴사 🔴 대표의 사원은 퇴사 처리가 거절되고 사원 · 계정 · 결재선 · 올라간 결재가 그대로다")]
    public async Task OwnerResign_Refused_NothingChanges()
    {
        await using var db = await OpenAsync(nameof(OwnerResign_Refused_NothingChanges));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var (_, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Employees(db).ResignAsync(w.T, w.Owner, Day, "그만둠"));

        Assert.Equal(OwnerResignMessage, ex.Message);
        await AssertOwnerStaysAsync(db, w);
        Assert.Equal(new[] { (1, w.Boss), (2, w.Owner) }, await ActiveLinesAsync(db, w, "expense"));
        Assert.Equal("pending", await ApprovalStatusAsync(db, approvalId));
    }

    [Fact(DisplayName = "대표 퇴사 🔴 대표의 사직서를 수리해도 같은 까닭으로 거절되고 사직서도 그대로다")]
    public async Task OwnerResignation_Accept_Refused()
    {
        await using var db = await OpenAsync(nameof(OwnerResignation_Accept_Refused));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO resignation_letters (resignation_id, tenant_id, employee_id, employee_name, desired_date, reason, handover_note, status)
            VALUES (@Id, @T, @E, '대표', '2026-12-31', '개인 사정', '없음', 'approved')
            """, new { Id = id, w.T, E = w.Owner });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Resignation(db).AcceptAsync(id, Leaving, w.T, w.Boss));

        Assert.Equal(OwnerResignMessage, ex.Message);
        await AssertOwnerStaysAsync(db, w);
        Assert.Equal("approved", await ResignationStatusAsync(db, id));
    }

    [Theory(DisplayName = "대표 퇴사 — 꺼졌거나 지운 대표 계정과 이어진 사원은 전처럼 퇴사 처리된다")]
    [InlineData("is_active = 0")]
    [InlineData("is_deleted = 1")]
    public async Task DeadOwnerAccount_ResignsAsBefore(string dead)
    {
        await using var db = await OpenAsync(nameof(DeadOwnerAccount_ResignsAsBefore));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        await db.ExecuteAsync($"UPDATE users SET {dead} WHERE user_id = @U", new { U = w.Owner });

        await Employees(db).ResignAsync(w.T, w.Owner, Day, null);

        Assert.True(await db.ExecuteScalarAsync<bool>("SELECT is_resigned FROM employees WHERE employee_id = @E", new { E = w.Owner }));
    }

    private static async Task AssertOwnerStaysAsync(MySqlConnection db, World w)
        => Assert.Equal((1, 0, w.Owner, 1, 0), await db.QuerySingleAsync<(int, int, string, int, int)>("""
            SELECT e.is_active, e.is_resigned, e.user_id, u.is_active, u.is_deleted
              FROM employees e JOIN users u ON u.user_id = e.user_id WHERE e.tenant_id = @T AND e.employee_id = @E
            """, new { w.T, E = w.Owner }));
}
