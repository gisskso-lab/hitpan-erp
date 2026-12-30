using System.Data;
using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261231 — 결재를 올리는 것과 결재자 퇴사 · 결재 · 임시저장이 겹칠 때(연결 둘). 결재 단계 수가 남은 결재자 수와 맞아야 한다.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Theory(DisplayName = "겹침 🔴 올리기와 결재자 퇴사 — 어느 쪽이 먼저든 남은 결재자까지 가면 끝난다(새로 · 반려 뒤 다시 · [다시 올리기])")]
    [InlineData("new", true)]
    [InlineData("reopen", true)]
    [InlineData("resubmit", true)]
    [InlineData("new", false)]
    [InlineData("reopen", false)]
    [InlineData("resubmit", false)]
    public async Task Submit_OverlapsResign_StepsMatchApprovers(string how, bool resignFirst)
    {
        await using var db = await OpenAsync(nameof(Submit_OverlapsResign_StepsMatchApprovers));
        if (db is null) return;
        await using var second = await OpenAsync(nameof(Submit_OverlapsResign_StepsMatchApprovers));
        await using var watch = await OpenAsync(nameof(Submit_OverlapsResign_StepsMatchApprovers));
        var w = await NewWorldAsync(db, "expense");
        var (id, send) = await ReadyToSendAsync(db, w, how);

        if (resignFirst) await ResignThenSendAsync(db, second!, watch!, w, w.Boss, send);
        else
        {
            // 올리는 쪽이 결재 문서를 잠근 채 업무 문서에서 기다리게 해 두고 퇴사를 부른다.
            await using var gate = await OpenAsync(nameof(Submit_OverlapsResign_StepsMatchApprovers));
            await using var hold = await gate!.BeginTransactionAsync();
            await gate.ExecuteAsync("SELECT status FROM hr_expense_requests WHERE request_id = @Id FOR UPDATE", new { Id = id }, hold);
            var sending = Task.Run(send);
            await WaitForLockAsync(watch!, db, sending);
            var resign = Task.Run(() => Employees(second!).ResignAsync(w.T, w.Boss, Day, null));
            await WaitForLockAsync(watch!, second!, resign);
            await hold.CommitAsync();
            await sending;
            await resign;
            if (how != "resubmit") Assert.Equal("cancelled", (await StepsAsync(db, w, id)).Status);   // 먼저 올라간 문서는 회수된다
        }

        Assert.Equal(new[] { (1, w.Owner) }, await ActiveLinesAsync(db, w, "expense"));
        var approvalId = await ApprovalIdAsync(db, w, "expense", id);
        if ((await StepsAsync(db, w, id)).Status == "cancelled") await Approval(db).ResubmitAsync(approvalId, w.T, w.Emp);
        Assert.Equal(("pending", 1, 1), await StepsAsync(db, w, id));
        await ProcessAsync(db, w, approvalId, w.Owner, "approved");
        Assert.Equal(("approved", "approved"), (await ApprovalStatusAsync(db, approvalId), await ExpenseStatusAsync(db, w, id)));
    }

    [Theory(DisplayName = "겹침 🔴 하나뿐인 결재자가 퇴사하는 사이에 올리면 아무도 못 여는 결재를 만들지 않는다")]
    [InlineData("new")]
    [InlineData("reopen")]
    [InlineData("resubmit")]
    public async Task Submit_OnlyApproverResigning_NoOrphan(string how)
    {
        await using var db = await OpenAsync(nameof(Submit_OnlyApproverResigning_NoOrphan));
        if (db is null) return;
        await using var second = await OpenAsync(nameof(Submit_OnlyApproverResigning_NoOrphan));
        await using var watch = await OpenAsync(nameof(Submit_OnlyApproverResigning_NoOrphan));
        var w = await NewWorldAsync(db, "expense");
        await db.ExecuteAsync("DELETE FROM approval_doc_lines WHERE tenant_id = @T AND seq_no = 2", new { w.T });
        var (id, send) = await ReadyToSendAsync(db, w, how);
        var before = how == "new" ? null : (await StepsAsync(db, w, id)).Status;

        var error = await Record.ExceptionAsync(() => ResignThenSendAsync(db, second!, watch!, w, w.Boss, send));
        if (how == "resubmit") Assert.Contains("결재선이 없어", Assert.IsType<InvalidOperationException>(error).Message);
        else Assert.Null(error);
        Assert.Empty(await ActiveLinesAsync(db, w, "expense"));
        Assert.Equal(before, how == "new" ? await db.ExecuteScalarAsync<string?>("SELECT status FROM approval_documents WHERE tenant_id = @T", new { w.T }) : (await StepsAsync(db, w, id)).Status);
        Assert.Equal("pending", await ExpenseStatusAsync(db, w, id));
    }

    [Theory(DisplayName = "겹침 — 마지막 결재와 다른 결재자의 퇴사, 먼저 저장한 쪽이 이기고 업무 문서도 그쪽과 같다")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FinalApproval_OverlapsResign(bool resignFirst)
    {
        await using var db = await OpenAsync(nameof(FinalApproval_OverlapsResign));
        if (db is null) return;
        await using var second = await OpenAsync(nameof(FinalApproval_OverlapsResign));
        await using var watch = await OpenAsync(nameof(FinalApproval_OverlapsResign));
        var w = await NewWorldAsync(db, "expense");
        var (id, approvalId) = await SubmitExpenseAsync(db, w, 1_000m);
        await ProcessAsync(db, w, approvalId, w.Boss, "approved");
        Task Approve() => ProcessAsync(db, w, approvalId, w.Owner, "approved");

        if (resignFirst)
        {
            var error = await Record.ExceptionAsync(() => ResignThenSendAsync(db, second!, watch!, w, w.Boss, Approve));
            Assert.Contains("이미 처리된 결재", Assert.IsType<InvalidOperationException>(error).Message);
            Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM approval_history WHERE approval_id = @A", new { A = approvalId }));
        }
        else
        {
            await using var gate = await OpenAsync(nameof(FinalApproval_OverlapsResign));
            await using var hold = await gate!.BeginTransactionAsync();
            await gate.ExecuteAsync("SELECT status FROM hr_expense_requests WHERE request_id = @Id FOR UPDATE", new { Id = id }, hold);
            var approving = Task.Run(Approve);
            await WaitForLockAsync(watch!, db, approving);
            var resign = Task.Run(() => Employees(second!).ResignAsync(w.T, w.Boss, Day, null));
            await WaitForLockAsync(watch!, second!, resign);
            await hold.CommitAsync();
            await approving;
            await resign;
        }
        Assert.Equal(resignFirst ? ("cancelled", "pending", 0) : ("approved", "approved", 1),
            (await ApprovalStatusAsync(db, approvalId), await ExpenseStatusAsync(db, w, id), await JournalCountAsync(db, w, id)));
        Assert.Equal(new[] { (1, w.Owner) }, await ActiveLinesAsync(db, w, "expense"));
    }

    [Theory(DisplayName = "겹침 🔴 결재 설정 저장과 올리기 — 저장이 먼저면 새 결재선으로 세고, 올리기가 먼저여도 서로 막지 않는다")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Submit_OverlapsSaveLines(bool saveFirst)
    {
        await using var db = await OpenAsync(nameof(Submit_OverlapsSaveLines));
        if (db is null) return;
        await using var second = await OpenAsync(nameof(Submit_OverlapsSaveLines));
        await using var watch = await OpenAsync(nameof(Submit_OverlapsSaveLines));
        var w = await NewWorldAsync(db, "expense");
        var (id, send) = await ReadyToSendAsync(db, w, "new");

        await using var gate = await OpenAsync(nameof(Submit_OverlapsSaveLines));
        await using var hold = await gate!.BeginTransactionAsync();
        if (saveFirst)
        {
            // SaveLinesAsync 가 하는 차례 그대로 — 앞 줄을 끄고 새 줄을 넣고 저장한다.
            await gate.ExecuteAsync("UPDATE approval_doc_lines SET is_active = 0 WHERE tenant_id = @T AND doc_type = 'expense'", new { w.T }, hold);
            await gate.ExecuteAsync("INSERT INTO approval_doc_lines (line_id, tenant_id, doc_type, seq_no, approver_id, approver_name) VALUES (UUID(), @T, 'expense', 1, @Owner, '대표')", new { w.T, w.Owner }, hold);
            var sending = Task.Run(send);
            await WaitForLockAsync(watch!, db, sending);
            await hold.CommitAsync();
            await sending;
            Assert.Equal(("pending", 1, 1), await StepsAsync(db, w, id));
            return;
        }

        await gate.ExecuteAsync("SELECT status FROM hr_expense_requests WHERE request_id = @Id FOR UPDATE", new { Id = id }, hold);
        var first = Task.Run(send);
        await WaitForLockAsync(watch!, db, first);
        var save = Task.Run(() => Record.ExceptionAsync(() => Approval(second!).SaveLinesAsync(new SaveApprovalLinesRequest
        {
            DocType = "expense",
            Lines = [new ApprovalLineItem { SeqNo = 1, ApproverId = w.Boss, ApproverName = "부장" }, new ApprovalLineItem { SeqNo = 2, ApproverId = w.Owner, ApproverName = "대표" }],
        }, w.T)));
        await WaitForLockAsync(watch!, second!, save);
        await hold.CommitAsync();
        await first;
        Assert.True(await save is null or InvalidOperationException);   // 서로 기다리다 멈추지 않는다
        Assert.Equal(("pending", 1, 2), await StepsAsync(db, w, id));
    }

    [Theory(DisplayName = "두 창 🔴 보고서 「올리기」와 「임시저장」이 겹쳐도 결재와 보고서의 상태가 갈리지 않는다")]
    [InlineData("between")]
    [InlineData("saveFirst")]
    [InlineData("submitFirst")]
    public async Task Report_SubmitOverlapsDraftSave(string order)
    {
        await using var db = await OpenAsync(nameof(Report_SubmitOverlapsDraftSave));
        if (db is null) return;
        await using var second = await OpenAsync(nameof(Report_SubmitOverlapsDraftSave));
        await using var watch = await OpenAsync(nameof(Report_SubmitOverlapsDraftSave));
        await using var gate = await OpenAsync(nameof(Report_SubmitOverlapsDraftSave));
        var w = await NewWorldAsync(db, "report_daily");
        var id = (await Reports(db).CreateAsync(w.T, w.Emp, "직원", Daily("앞 글", submit: false))).ReportId;
        Task<HitPan.Application.DTOs.WorkReport.SubmitWorkReportResult> SaveDraftAsync() => Reports(second!).UpdateAsync(w.T, id, w.Emp, Daily("고친 글", submit: false));
        Task CreateApproval() => ApprovalTriggerHelper.TryCreateApprovalAsync(db, "report_daily", id, "", "시험", 0m, w.T, w.Emp, "직원", default);
        Task MarkPending() => db.ExecuteAsync("UPDATE hr_reports SET status = 'pending', submitted_at = NOW(6) WHERE report_id = @Id", new { Id = id });

        await using var hold = await gate!.BeginTransactionAsync();
        if (order == "submitFirst")
        {
            // 올리는 쪽이 결재 문서를 적고 결재선에서 기다리는 사이에 임시저장이 온다. 임시저장이 보고서부터 잠그면 서로 막힌다.
            await gate.ExecuteAsync("SELECT line_id FROM approval_doc_lines WHERE tenant_id = @T FOR UPDATE", new { w.T }, hold);
            var submit = Task.Run(() => Reports(db).SubmitAsync(w.T, id, w.Emp, "직원"));
            await WaitForLockAsync(watch!, db, submit);
            var save = Task.Run(SaveDraftAsync);
            await WaitForLockAsync(watch!, second!, save);
            await hold.CommitAsync();
            Assert.Equal((true, false), ((await submit).ApprovalCreated, (await save).Saved));
            Assert.Equal(("pending", 1), (await ReportStatusAsync(), await ApprovalCountAsync(db, w)));
            return;
        }

        await MarkPending();   // 올리기가 「결재중」까지 적었고 결재 문서는 아직이다
        if (order == "between")
        {
            Assert.True((await SaveDraftAsync()).Saved);
            await CreateApproval();
        }
        else
        {
            await gate.ExecuteAsync("SELECT status FROM hr_reports WHERE report_id = @Id FOR UPDATE", new { Id = id }, hold);
            var save = Task.Run(SaveDraftAsync);
            await WaitForLockAsync(watch!, second!, save);
            var create = Task.Run(CreateApproval);
            await WaitForLockAsync(watch!, db, create);
            await hold.CommitAsync();
            Assert.True((await save).Saved);
            await create;
        }
        Assert.Equal(("draft", 0), (await ReportStatusAsync(), await ApprovalCountAsync(db, w)));

        Task<string?> ReportStatusAsync() => db.ExecuteScalarAsync<string?>("SELECT status FROM hr_reports WHERE report_id = @Id", new { Id = id });
    }

    /// <summary>올릴 준비가 된 경비와, 그것을 올리는 일. 새로 · 반려된 뒤 업무 화면에서 다시 · 회수된 뒤 결재관리에서 다시.</summary>
    private static async Task<(string Id, Func<Task> Send)> ReadyToSendAsync(MySqlConnection db, World w, string how)
    {
        var id = await InsertExpenseRequestAsync(db, w, 1_000m);
        if (how != "new")
        {
            await SubmitAsync(db, w, "expense", id, 1_000m);
            await db.ExecuteAsync("UPDATE approval_documents SET status = @S WHERE tenant_id = @T", new { S = how == "reopen" ? "rejected" : "cancelled", w.T });
        }
        if (how != "resubmit") return (id, () => ApprovalTriggerHelper.TryCreateApprovalAsync(db, "expense", id, "", "시험", 1_000m, w.T, w.Emp, "직원", default));
        var approvalId = await ApprovalIdAsync(db, w, "expense", id);
        return (id, () => Approval(db).ResubmitAsync(approvalId, w.T, w.Emp));
    }

    /// <summary>퇴사가 결재선까지 고치고 저장하기 바로 전에 <paramref name="other"/>를 부른다. 그쪽이 잠금에서 기다리면 퇴사를 저장한다.</summary>
    private static async Task ResignThenSendAsync(MySqlConnection db, MySqlConnection second, MySqlConnection watch, World w, string who, Func<Task> other)
    {
        var running = Task.CompletedTask;
        var audit = new Mock<IAuditService>();
        audit.Setup(a => a.LogAsync("resign", It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<IDbTransaction?>(), It.IsAny<CancellationToken>()))
            .Returns(async () => { running = Task.Run(other); await WaitForLockAsync(watch, db, running); });
        await new EmployeeService(second, audit.Object).ResignAsync(w.T, who, Day, null);
        await running;
    }

    private static Task<(string Status, int Seq, int Total)> StepsAsync(MySqlConnection db, World w, string refId)
        => db.QuerySingleAsync<(string, int, int)>("SELECT status, current_seq, total_lines FROM approval_documents WHERE tenant_id = @T AND ref_id = @R", new { w.T, R = refId });
}
