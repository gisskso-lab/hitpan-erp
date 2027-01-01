using Dapper;
using HitPan.Application.DTOs.Employee;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>결함 25 — 결재가 끝난 사직서만 수리한다.</summary>
public sealed partial class ApprovalLinkDbTests
{
    private static readonly AcceptResignationRequest Leaving = new() { ActualDate = new DateTime(2026, 12, 31) };

    [Fact(DisplayName = "결함 25 결재중 · 반려된 사직서는 수리가 막히고 사원은 재직 그대로")]
    public async Task Accept_BeforeApproval_Blocked()
    {
        await using var db = await OpenAsync(nameof(Accept_BeforeApproval_Blocked));
        if (db is null) return;
        var w = await NewWorldAsync(db, "resignation");
        var (id, approvalId) = await SubmitResignationAsync(db, w);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Resignation(db).AcceptAsync(id, Leaving, w.T, w.Boss));
        Assert.Equal("결재가 끝난 뒤에 수리할 수 있습니다. 지금은 결재중입니다.", ex.Message);
        Assert.Equal("pending", await ResignationStatusAsync(db, id));

        await ProcessAsync(db, w, approvalId, w.Boss, "rejected", "면담");
        await Assert.ThrowsAsync<InvalidOperationException>(() => Resignation(db).AcceptAsync(id, Leaving, w.T, w.Boss));
        Assert.Equal((true, false), await EmployeeStateAsync(db, w.Emp));
    }

    [Fact(DisplayName = "결함 25 계정 없는 사원도 수리되면 퇴사 · 사직서 완료, 두 번째 수리는 막힘")]
    public async Task Accept_EmployeeWithoutAccount_Completes()
    {
        await using var db = await OpenAsync(nameof(Accept_EmployeeWithoutAccount_Completes));
        if (db is null) return;
        var w = await NewWorldAsync(db, "resignation");
        var (id, approvalId) = await SubmitResignationAsync(db, w);
        await ProcessAsync(db, w, approvalId, w.Boss, "approved");
        await ProcessAsync(db, w, approvalId, w.Owner, "approved");

        Assert.False(await Resignation(db).AcceptAsync(id, Leaving, w.T, w.Boss));   // 닫을 로그인 계정이 없었다
        Assert.Equal("completed", await ResignationStatusAsync(db, id));
        Assert.Equal((false, true), await EmployeeStateAsync(db, w.Emp));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Resignation(db).AcceptAsync(id, Leaving, w.T, w.Boss));
    }

    [Fact(DisplayName = "결함 25 옛 사직서 — 결재만 끝난 것도 수리되고, 이미 퇴사한 사원이면 퇴사일을 덮지 않고 사직서만 완료")]
    public async Task Accept_OldApprovedLetter_AndAlreadyResigned()
    {
        await using var db = await OpenAsync(nameof(Accept_OldApprovedLetter_AndAlreadyResigned));
        if (db is null) return;
        var w = await NewWorldAsync(db, "resignation");
        var (id, approvalId) = await SubmitResignationAsync(db, w);
        await db.ExecuteAsync("UPDATE approval_documents SET status = 'approved' WHERE approval_id = @Id", new { Id = approvalId });
        await db.ExecuteAsync("UPDATE employees SET is_active = 0, is_resigned = 1, resign_date = '2026-11-30' WHERE employee_id = @E", new { E = w.Emp });

        await Resignation(db).AcceptAsync(id, Leaving, w.T, w.Boss);
        var (status, actual, resigned) = await db.QueryFirstAsync<(string, DateTime, DateTime)>("""
            SELECT r.status, r.actual_date, e.resign_date FROM resignation_letters r
              JOIN employees e ON e.employee_id = r.employee_id WHERE r.resignation_id = @Id
            """, new { Id = id });
        Assert.Equal(("completed", new DateTime(2026, 11, 30), new DateTime(2026, 11, 30)), (status, actual, resigned));
    }

    private static Task<(bool Active, bool Resigned)> EmployeeStateAsync(MySqlConnection db, string employeeId)
        => db.QueryFirstAsync<(bool, bool)>("SELECT is_active, is_resigned FROM employees WHERE employee_id = @E", new { E = employeeId });
}
