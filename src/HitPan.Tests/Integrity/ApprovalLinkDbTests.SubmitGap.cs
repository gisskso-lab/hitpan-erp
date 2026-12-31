using Dapper;
using HitPan.Application.Services;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>결재 순서 — 결재를 올리는 순간과 업무 화면의 처리가 겹칠 때.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Theory(DisplayName = "결재 순서 — 휴직을 올리는 사이에 승인되면 「대기」로 되돌리지 않고 멈춘다(결재를 쓰는 회사 · 안 쓰는 회사)")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AbsenceSubmit_WhileApproved_Stops(bool usesApproval)
    {
        await using var db = await OpenAsync(nameof(AbsenceSubmit_WhileApproved_Stops));
        if (db is null) return;
        await using var other = await OpenAsync(nameof(AbsenceSubmit_WhileApproved_Stops));
        await using var watch = await OpenAsync(nameof(AbsenceSubmit_WhileApproved_Stops));
        foreach (var done in new[] { "approved", "active", "returned" })
        {
            var w = usesApproval ? await NewRestWorldAsync(db, "absence") : await NewRestWorldAsync(db);
            var id = await InsertDocAsync(db, w, "absence");

            // 승인이 아직 저장되기 전이라, 올리는 쪽은 「대기」를 읽고 지나간 뒤 줄에서 기다린다.
            await using var tx = await other!.BeginTransactionAsync();
            await other.ExecuteAsync("UPDATE employee_leave_of_absence SET status = @S WHERE absence_id = @Id", new { S = done, Id = id }, tx);
            var submit = Task.Run(() => Record.ExceptionAsync(() => new AbsenceService(db).SubmitAsync(w.T, w.Emp, "직원", id)));
            await WaitForLockAsync(watch!, db, submit);
            await tx.CommitAsync();

            Assert.Contains("이미 처리", Assert.IsType<InvalidOperationException>(await submit).Message);
            Assert.Equal(done, await db.ExecuteScalarAsync<string>("SELECT status FROM employee_leave_of_absence WHERE absence_id = @Id", new { Id = id }));
            Assert.Equal(0, await ApprovalCountAsync(db, w));
        }
    }

    [Theory(DisplayName = "결재 순서 — 작성중 · 대기 · 반려 · 취소인 휴직은 앞과 같이 올라간다")]
    [InlineData("draft")]
    [InlineData("pending")]
    [InlineData("rejected")]
    [InlineData("cancelled")]
    public async Task AbsenceSubmit_FromOpenStates_SameAsBefore(string from)
    {
        await using var db = await OpenAsync(nameof(AbsenceSubmit_FromOpenStates_SameAsBefore));
        if (db is null) return;
        var w = await NewRestWorldAsync(db, "absence");
        var id = await InsertDocAsync(db, w, "absence");
        await db.ExecuteAsync("UPDATE employee_leave_of_absence SET status = @S WHERE absence_id = @Id", new { S = from, Id = id });
        var result = await new AbsenceService(db).SubmitAsync(w.T, w.Emp, "직원", id);
        Assert.True(result.ApprovalCreated, result.ApprovalSkipReason);
        Assert.Equal("pending", (await TraceAsync(db, w, "absence", id)).Status);
        Assert.Equal("pending", await ApprovalStatusAsync(db, await ApprovalIdAsync(db, w, "absence", id)));
    }

    [Theory(DisplayName = "결재 순서 — 연결을 열어 두지 않고 불러도 앞과 같이 결재가 오른다(실제 서버는 닫힌 연결을 준다)")]
    [InlineData("leave")]
    [InlineData("absence")]
    [InlineData("overtime")]
    [InlineData("expense")]
    public async Task ApprovalCreated_FromClosedConnection(string docType)
    {
        await using var db = await OpenAsync(nameof(ApprovalCreated_FromClosedConnection));
        if (db is null) return;
        var w = await NewRestWorldAsync(db, docType);
        var id = await InsertDocAsync(db, w, docType);
        await db.CloseAsync();
        await ApprovalTriggerHelper.TryCreateApprovalAsync(db, docType, id, "", "시험", 1m, w.T, w.Emp, "직원", default);
        Assert.Equal(1, await ApprovalCountAsync(db, w));
    }

    [Theory(DisplayName = "결재 순서 — 신청을 적은 뒤 결재가 오르기 전에 업무 화면이 처리하면 결재 문서를 만들지 않는다")]
    [InlineData("leave", false)]
    [InlineData("leave", true)]
    [InlineData("absence", false)]
    [InlineData("absence", true)]
    [InlineData("overtime", false)]
    [InlineData("overtime", true)]
    [InlineData("expense", false)]
    [InlineData("expense", true)]
    public async Task ApprovalNotCreated_ForProcessedSource(string docType, bool atOnce)
    {
        await using var db = await OpenAsync(nameof(ApprovalNotCreated_ForProcessedSource));
        if (db is null) return;
        await using var other = await OpenAsync(nameof(ApprovalNotCreated_ForProcessedSource));
        await using var watch = await OpenAsync(nameof(ApprovalNotCreated_ForProcessedSource));
        var (table, key) = docType == "expense" ? ("hr_expense_requests", "request_id") : SourceTable(docType);
        foreach (var done in new[] { "approved", "rejected", "cancelled" })
        {
            var w = await NewRestWorldAsync(db, docType);
            var id = await InsertDocAsync(db, w, docType);
            Task Create() => ApprovalTriggerHelper.TryCreateApprovalAsync(db, docType, id, "", "시험", 1m, w.T, w.Emp, "직원", default);
            var write = $"UPDATE {table} SET status = @S WHERE {key} = @Id";
            if (atOnce)
            {
                // 업무 화면이 하는 차례 그대로 — 결재 문서를 보고(아직 없음), 원본을 바꾸고, 저장한다.
                await using var tx = await other!.BeginTransactionAsync();
                await ApprovalLinkHelper.EnsureLineOrderAsync(other, tx, w.T, docType, id, w.Other, default);
                await other.ExecuteAsync(write, new { S = done, Id = id }, tx);
                var create = Task.Run(Create);
                await WaitForLockAsync(watch!, db, create);
                await tx.CommitAsync();
                await create;
            }
            else
            {
                await db.ExecuteAsync(write, new { S = done, Id = id });
                await Create();
            }
            Assert.Equal(0, await ApprovalCountAsync(db, w));
            Assert.Equal(done, await db.ExecuteScalarAsync<string>($"SELECT status FROM {table} WHERE {key} = @Id", new { Id = id }));
        }
    }

    [Fact(DisplayName = "결재 순서 — 반려된 휴직을 다시 올리는 사이에 승인되면 결재를 다시 열지 않고 까닭을 알린다")]
    public async Task AbsenceResubmit_WhileApproved_KeepsApprovalClosed()
    {
        await using var db = await OpenAsync(nameof(AbsenceResubmit_WhileApproved_KeepsApprovalClosed));
        if (db is null) return;
        await using var other = await OpenAsync(nameof(AbsenceResubmit_WhileApproved_KeepsApprovalClosed));
        await using var watch = await OpenAsync(nameof(AbsenceResubmit_WhileApproved_KeepsApprovalClosed));
        var w = await NewRestWorldAsync(db, "absence");
        var id = await InsertDocAsync(db, w, "absence");
        var approvalId = await SubmitAsync(db, w, "absence", id);
        await OnScreenAsync(db, w, "absence", id, "rejected", w.Owner);

        await using var tx = await other!.BeginTransactionAsync();
        await other.ExecuteAsync("SELECT status FROM approval_documents WHERE approval_id = @Id FOR UPDATE", new { Id = approvalId }, tx);
        var submit = Task.Run(() => new AbsenceService(db).SubmitAsync(w.T, w.Emp, "직원", id));
        await WaitForLockAsync(watch!, db, submit);
        await other.ExecuteAsync("UPDATE employee_leave_of_absence SET status = 'approved' WHERE absence_id = @Id AND status = 'pending'", new { Id = id }, tx);
        await tx.CommitAsync();

        var result = await submit;
        Assert.Equal((false, "업무 화면에서 이미 승인된 문서입니다."), (result.ApprovalCreated, result.ApprovalSkipReason));
        Assert.Equal("rejected", await ApprovalStatusAsync(db, approvalId));
        Assert.Equal("approved", (await TraceAsync(db, w, "absence", id)).Status);
    }

    private static Task<int> ApprovalCountAsync(MySqlConnection db, World w)
        => db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM approval_documents WHERE tenant_id = @T", new { w.T });

    /// <summary>그 연결(<paramref name="waiter"/>)이 잠금에서 기다릴 때까지 본다. 기다리지 않고 끝나 버려도 돌아온다(그때는 뒤의 확인이 잡는다).</summary>
    /// <remarks>
    /// <c>information_schema.innodb_trx</c>는 서버가 잠깐 담아 둔 값이라 앞 바퀴의 기다림이 보일 수 있고, 함께 도는 다른 시험의 기다림도 보인다.
    /// 그래서 담아 두지 않는 엔진 상태에서 그 연결의 거래만 본다.
    /// </remarks>
    internal static async Task WaitForLockAsync(MySqlConnection watch, MySqlConnection waiter, Task running)
    {
        var mark = $"MariaDB thread id {waiter.ServerThread},";
        for (var i = 0; i < 100 && !running.IsCompleted; i++)
        {
            var status = (await watch.QueryFirstAsync<(string Type, string Name, string Status)>("SHOW ENGINE INNODB STATUS")).Status;
            if (status.Split("---TRANSACTION ").Skip(1).Any(b => b.Contains(mark, StringComparison.Ordinal) && b.Contains("\nLOCK WAIT ", StringComparison.Ordinal))) return;
            await Task.Delay(100);
        }
        Assert.True(running.IsCompleted, "10초 안에 잠금에서 기다리지도 끝나지도 않았다");
    }
}

/// <summary>DB 없이 보는 것.</summary>
public sealed class AbsenceScreenReloadGateTests
{
    [Fact(DisplayName = "휴직 화면 — 올리기 · 승인 · 반려 · 취소 · 복직이 실패해도 목록을 다시 읽는다(낡은 단추가 안 남게)")]
    public void ReloadsAfterFailure()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "src", "HitPan.sln"))) dir = dir.Parent;
        var page = File.ReadAllText(Path.Combine(dir.FullName, "src", "HitPan.Web", "Pages", "HR", "AbsencePage.razor")).Replace("\r\n", "\n");
        foreach (var name in new[] { "SubmitAsync(AbsenceModel item)", "ApproveAsync(AbsenceModel item)", "ConfirmRejectAsync()", "CancelAsync(AbsenceModel item)", "ReturnAsync(AbsenceModel item)" })
        {
            var body = page[page.IndexOf("private async Task " + name, StringComparison.Ordinal)..];
            body = body[..body.IndexOf("\n    }\n", StringComparison.Ordinal)];
            var called = body.IndexOf("await AbsenceSvc.", StringComparison.Ordinal);
            Assert.True(called > 0, name);
            Assert.DoesNotContain("return;", body[called..], StringComparison.Ordinal);
            Assert.DoesNotContain("if (ok) await LoadAsync", body, StringComparison.Ordinal);
            Assert.EndsWith("\n        await LoadAsync();", body, StringComparison.Ordinal);
        }
    }
}
