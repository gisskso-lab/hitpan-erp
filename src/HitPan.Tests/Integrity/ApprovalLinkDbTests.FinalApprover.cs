using HitPan.Application.DTOs.Approval;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Web.Models;
using Dapper;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결함 19 — 사원 목록의 대표 표시와 결재선 저장이 안 된 까닭.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Fact(DisplayName = "결함 19 사원 목록에 대표 표시가 실려, 마지막이 대표면 경고가 없고 대표가 아니면 전결이라고 알린다")]
    public async Task EmployeeList_TellsOwner()
    {
        await using var db = await OpenAsync(nameof(EmployeeList_TellsOwner));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        var asleep = await InsertEmployeeAsync(db, w.T, "옛대표", account: true, owner: true);
        await db.ExecuteAsync("UPDATE users SET is_active = 0 WHERE user_id = @Id", new { Id = asleep });

        // 화면은 이 목록에서 사람을 찾아 경고를 정한다. 서버 답을 화면 모델로 그대로 옮겨 본다.
        var web = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        var list = await new EmployeeService(db, Mock.Of<IAuditService>()).GetListAsync(w.T);
        var seen = System.Text.Json.JsonSerializer.Deserialize<List<EmployeeListItemModel>>(System.Text.Json.JsonSerializer.Serialize(list, web), web)!
            .ToDictionary(e => e.EmployeeId);

        Assert.Null(seen[w.Owner].FinalApproverNotice);
        foreach (var id in new[] { w.Emp, w.Boss, w.Other, asleep })   // 사용이 멈춘 계정은 대표로 보지 않는다
            Assert.Contains("전결로 보아", seen[id].FinalApproverNotice);
    }

    [Fact(DisplayName = "결함 19 마지막이 대표가 아닌 결재선도 전결로 저장되고, 저장이 안 되면 사원 번호가 아니라 이름으로 까닭을 알린다")]
    public async Task SaveLines_NotOwnerIsSaved_RefusalNamesPeople()
    {
        await using var db = await OpenAsync(nameof(SaveLines_NotOwnerIsSaved_RefusalNamesPeople));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        await GrantApprovalAsync(db, w, w.Boss);

        await Approval(db).SaveLinesAsync(LinesOf(w.Boss), w.T);
        Assert.Equal(w.Boss, Assert.Single(await Approval(db).GetLinesAsync(w.T, "expense")).ApproverId);

        await db.ExecuteAsync("UPDATE employees SET is_active = 0 WHERE employee_id = @Id", new { Id = w.Boss });
        var nobody = Guid.NewGuid().ToString();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Approval(db).SaveLinesAsync(LinesOf(w.Boss, nobody, w.Owner), w.T));
        Assert.Equal("퇴사했거나 사원 목록에 없는 사람은 결재자·위임자로 지정할 수 없습니다: 부장, 사원 목록에 없는 사람 1명. 다른 분으로 바꾼 뒤 저장해 주세요.", ex.Message);
        Assert.Single(await Approval(db).GetLinesAsync(w.T, "expense"));   // 앞의 결재선이 그대로다
    }

    private static SaveApprovalLinesRequest LinesOf(params string[] approvers) => new()
    {
        DocType = "expense",
        Lines = approvers.Select((id, i) => new ApprovalLineItem { SeqNo = i + 1, ApproverId = id, ApproverName = "결재자" }).ToList(),
    };

    private static Task GrantApprovalAsync(MySqlConnection db, World w, string userId) => db.ExecuteAsync("""
        INSERT INTO user_permissions (perm_id, tenant_id, user_id, menu_code, can_view, can_create, can_update, can_delete, can_export, created_at, updated_at)
        VALUES (UUID(), @T, @U, 'APPROVAL', 1, 0, 1, 0, 0, NOW(6), NOW(6))
        """, new { w.T, U = userId });
}
