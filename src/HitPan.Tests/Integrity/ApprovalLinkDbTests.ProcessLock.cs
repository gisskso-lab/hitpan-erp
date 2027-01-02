using Dapper;
using HitPan.Application.Services;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 결재 처리가 확인을 마친 뒤, 쓰기 앞에 다른 사람이 문서를 바꾸는 경우(연결 여럿). 확인과 쓰기가 한 잠금 안이어야 한다.
/// </summary>
/// <remarks>결재 이력 표를 통째로 잠가, 처리하는 쪽을 「확인은 끝났고 아직 아무것도 안 쓴」 자리에 세워 둔다.</remarks>
public sealed partial class ApprovalLinkDbTests
{
    [Fact(DisplayName = "결재 처리 🔴 확인한 뒤 거두고 금액을 바꿔 다시 올려도, 새로 올린 문서가 옛 확인으로 승인되지 않는다")]
    public async Task Process_ResubmittedAfterCheck_NewRoundStaysFirst()
    {
        await using var db = await OpenAsync(nameof(Process_ResubmittedAfterCheck_NewRoundStaysFirst));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var (id, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);

        await ProcessWhileAsync(db, w, approvalId, w.Boss, async other =>
        {
            Assert.Equal(1, await CancelDocAsync(other, approvalId));
            await SubmitAsync(other, w, "expense", id, 99_000m);
        });

        Assert.Equal(("pending", 1, 2), await StepsAsync(db, w, id));
        Assert.Equal(99_000m, await db.ExecuteScalarAsync<decimal>("SELECT amount FROM approval_documents WHERE approval_id = @Id", new { Id = approvalId }));
        Assert.Equal("pending", await ExpenseStatusAsync(db, w, id));
    }

    [Fact(DisplayName = "결재 처리 🔴 확인한 뒤 결재선이 한 단계에서 두 단계로 늘어 다시 올라오면, 옛 단계 수로 마지막 승인이 되지 않는다")]
    public async Task Process_LineGrewAfterCheck_NotClosedByOldTotal()
    {
        await using var db = await OpenAsync(nameof(Process_LineGrewAfterCheck_NotClosedByOldTotal));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        await GrantApprovalAsync(db, w, w.Boss);   // 결재선에 넣으려면 「결재」 조회가 있어야 한다
        await SaveLineAsync(db, w, w.Owner);
        var (id, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);

        await ProcessWhileAsync(db, w, approvalId, w.Owner, async other =>
        {
            if (await CancelDocAsync(other, approvalId) == 0) return;   // 먼저 승인됐으면 거둘 것이 없다
            await SaveLineAsync(other, w, w.Boss, w.Owner);
            await SubmitAsync(other, w, "expense", id, 99_000m);
        });

        Assert.Equal(("approved", 1, 1), await StepsAsync(db, w, id));
        Assert.Equal(1, await JournalCountAsync(db, w, id));
    }

    [Fact(DisplayName = "휴직 승인 🔴 기다리는 사이 시작일이 뒤로 바뀌면 「휴직중」이 아니라 「승인」이고 사원은 재직 그대로다")]
    public async Task AbsenceApprove_StartMovedWhileWaiting_NotStarted()
    {
        await using var db = await OpenAsync(nameof(AbsenceApprove_StartMovedWhileWaiting_NotStarted));
        if (db is null) return;
        await using var watch = await OpenAsync(nameof(AbsenceApprove_StartMovedWhileWaiting_NotStarted));
        await using var other = await OpenAsync(nameof(AbsenceApprove_StartMovedWhileWaiting_NotStarted));
        var w = await NewRestWorldAsync(db, "absence");
        var id = await InsertDocAsync(db, w, "absence");
        var approvalId = await SubmitAsync(db, w, "absence", id);

        await using var hold = await other!.BeginTransactionAsync();
        await other.ExecuteAsync("SELECT status FROM approval_documents WHERE approval_id = @Id FOR UPDATE", new { Id = approvalId }, hold);
        var approve = Task.Run(() => new AbsenceService(db).ApproveAsync(w.T, w.Owner, id));
        await WaitForLockAsync(watch!, db, approve);
        await other.ExecuteAsync(
            "UPDATE employee_leave_of_absence SET start_date = '2099-01-01', end_date = '2099-01-05' WHERE absence_id = @Id", new { Id = id }, hold);
        await hold.CommitAsync();
        await approve;

        Assert.Equal("approved", await db.ExecuteScalarAsync<string>("SELECT status FROM employee_leave_of_absence WHERE absence_id = @Id", new { Id = id }));
        Assert.Equal("active", await db.ExecuteScalarAsync<string>("SELECT work_status FROM employees WHERE employee_id = @E", new { E = w.Emp }));
    }

    /// <summary>결재 처리를 이력 쓰기 앞에 세워 둔 채 <paramref name="meanwhile"/> 을 돌린다. 끼어든 쪽은 끝나거나, 문서 잠금에서 기다린다.</summary>
    private async Task ProcessWhileAsync(MySqlConnection db, World w, string approvalId, string who, Func<MySqlConnection, Task> meanwhile)
    {
        await using var gate = await OpenAsync(nameof(ProcessWhileAsync));
        await using var watch = await OpenAsync(nameof(ProcessWhileAsync));
        await using var other = await OpenAsync(nameof(ProcessWhileAsync));
        Task process, change;
        await gate!.ExecuteAsync("LOCK TABLES approval_history WRITE");
        try
        {
            process = Task.Run(() => ProcessAsync(db, w, approvalId, who, "approved"));
            await WaitForTableAsync(watch!, db, process);
            Assert.False(process.IsCompleted, "처리가 이력 쓰기에서 기다리지 않아 끼어들 틈을 만들지 못했다");
            change = Task.Run(() => meanwhile(other!));
            await WaitForLockAsync(watch!, other!, change);
        }
        finally
        {
            await gate!.ExecuteAsync("UNLOCK TABLES");
        }
        // 끼어든 쪽이 제 일을 못 했으면 그것부터 알린다. 처리 쪽 오류에 가려지면 엉뚱한 까닭으로 빨강이 된다.
        var processed = await Record.ExceptionAsync(() => process.WaitAsync(TimeSpan.FromSeconds(30)));
        await change.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Null(processed);
    }

    private static Task<int> CancelDocAsync(MySqlConnection db, string approvalId)
        => db.ExecuteAsync("UPDATE approval_documents SET status = 'cancelled' WHERE approval_id = @Id AND status = 'pending'", new { Id = approvalId });
}
