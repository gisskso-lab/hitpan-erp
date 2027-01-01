using Dapper;
using HitPan.API.Controllers;
using HitPan.Application.DTOs.Approval;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 결재선 저장이 올리기 · 퇴사 · 다른 저장과 겹칠 때(연결 둘). 끝은 늘 「문서의 단계 수 = 지금 결재선 수」, 「결재선에 퇴사자 0」이다.
/// </summary>
/// <remarks>앞선 쪽을 잠금에 세워 두고, 나중 쪽이 정말 기다리는지(또는 끝났는지) DB 에서 본 뒤에 놓아준다.</remarks>
public sealed partial class ApprovalLinkDbTests
{
    [Fact(DisplayName = "결재선 저장 🔴 올리는 중이면 기다렸다가 「진행 중인 결재가 있다」로 거절하고 결재선은 그대로다")]
    public async Task LineSave_WhileSubmitting_Refused()
    {
        await using var db = await OpenAsync(nameof(LineSave_WhileSubmitting_Refused));
        if (db is null) return;
        await using var second = await OpenAsync(nameof(LineSave_WhileSubmitting_Refused));
        await using var watch = await OpenAsync(nameof(LineSave_WhileSubmitting_Refused));
        await using var gate = await OpenAsync(nameof(LineSave_WhileSubmitting_Refused));
        var w = await NewWorldAsync(db, "expense");
        var (id, send) = await ReadyToSendAsync(db, w, "new");

        // 올리는 쪽이 결재 문서를 적고 업무 문서에서 기다리게 한다.
        await using var hold = await gate!.BeginTransactionAsync();
        await gate.ExecuteAsync("SELECT status FROM hr_expense_requests WHERE request_id = @Id FOR UPDATE", new { Id = id }, hold);
        var sending = Task.Run(send);
        await WaitForLockAsync(watch!, db, sending);
        var save = Task.Run(() => Record.ExceptionAsync(() => SaveLineAsync(second!, w, w.Owner)));
        await WaitForLockAsync(watch!, second!, save);
        await hold.CommitAsync();
        await sending;

        Assert.Contains("진행 중인 결재가 1건", Assert.IsType<InvalidOperationException>(await save).Message);
        Assert.Equal(new[] { (1, w.Boss), (2, w.Owner) }, await ActiveLinesAsync(db, w, "expense"));
        Assert.Equal(("pending", 1, 2), await StepsAsync(db, w, id));
    }

    [Theory(DisplayName = "결재선 저장 🔴 저장이 먼저면 올리기는 기다렸다가 새 단계 수로 올라간다(새로 · 반려 뒤 다시 · [다시 올리기])")]
    [InlineData("new")]
    [InlineData("reopen")]
    [InlineData("resubmit")]
    public async Task LineSave_ThenSubmit_CountsNewLines(string how)
    {
        await using var db = await OpenAsync(nameof(LineSave_ThenSubmit_CountsNewLines));
        if (db is null) return;
        await using var second = await OpenAsync(nameof(LineSave_ThenSubmit_CountsNewLines));
        await using var watch = await OpenAsync(nameof(LineSave_ThenSubmit_CountsNewLines));
        await using var gate = await OpenAsync(nameof(LineSave_ThenSubmit_CountsNewLines));
        var w = await NewWorldAsync(db, "expense");
        var (id, send) = await ReadyToSendAsync(db, w, how);

        // 결재선을 읽을 수는 있고 고칠 수는 없게 해 두면, 저장은 확인을 모두 마치고 결재선을 바꾸는 자리에서 선다.
        await gate!.ExecuteAsync("LOCK TABLES approval_doc_lines READ");
        var save = Task.Run(() => SaveLineAsync(second!, w, w.Owner));
        await WaitForTableAsync(watch!, second!, save);
        var sending = Task.Run(send);
        await WaitForLockAsync(watch!, db, sending);
        await gate!.ExecuteAsync("UNLOCK TABLES");
        await save;
        await sending;

        Assert.Equal(new[] { (1, w.Owner) }, await ActiveLinesAsync(db, w, "expense"));
        Assert.Equal(("pending", 1, 1), await StepsAsync(db, w, id));
    }

    [Fact(DisplayName = "결재선 저장 🔴 새로 넣을 결재자가 퇴사 처리 중이면 기다렸다가 이름을 말하며 거절한다")]
    public async Task LineSave_WhileResigning_Refused()
    {
        await using var db = await OpenAsync(nameof(LineSave_WhileResigning_Refused));
        if (db is null) return;
        await using var second = await OpenAsync(nameof(LineSave_WhileResigning_Refused));
        await using var watch = await OpenAsync(nameof(LineSave_WhileResigning_Refused));
        var w = await NewWorldAsync(db, "expense");
        await GrantApprovalAsync(db, w, w.Other);

        var error = await Record.ExceptionAsync(() => ResignThenSendAsync(db, second!, watch!, w, w.Other, () => SaveLineAsync(db, w, w.Other, w.Owner)));

        Assert.Contains("다른직원", Assert.IsType<InvalidOperationException>(error).Message);
        Assert.Equal(new[] { (1, w.Boss), (2, w.Owner) }, await ActiveLinesAsync(db, w, "expense"));
    }

    [Theory(DisplayName = "결재선 저장 🔴 저장이 먼저면 퇴사가 기다렸다가 새 결재선에서 그 사람을 뺀다(결재자 · 대신 결재할 사람)")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LineSave_ThenResign_RemovesLeaver(bool asDelegate)
    {
        await using var db = await OpenAsync(nameof(LineSave_ThenResign_RemovesLeaver));
        if (db is null) return;
        await using var second = await OpenAsync(nameof(LineSave_ThenResign_RemovesLeaver));
        await using var watch = await OpenAsync(nameof(LineSave_ThenResign_RemovesLeaver));
        await using var gate = await OpenAsync(nameof(LineSave_ThenResign_RemovesLeaver));
        var w = await NewWorldAsync(db);
        await GrantApprovalAsync(db, w, w.Other);

        // 결재선이 아직 없는 자리를 잡아 둔다. 저장은 새 줄을 넣는 자리에서 선다.
        await using var hold = await gate!.BeginTransactionAsync();
        await gate.ExecuteAsync("SELECT line_id FROM approval_doc_lines WHERE tenant_id = @T AND doc_type = 'expense' FOR UPDATE", new { w.T }, hold);
        var request = asDelegate
            ? new SaveApprovalLinesRequest
            {
                DocType = "expense",
                Lines = [new ApprovalLineItem { SeqNo = 1, ApproverId = w.Owner, ApproverName = "대표", DelegateId = w.Other, DelegateName = "다른직원", DelegateStart = Day, DelegateEnd = Day.AddDays(5) }],
            }
            : LinesOf(w.Other, w.Owner);
        var save = Task.Run(() => Approval(db).SaveLinesAsync(request, w.T));
        await WaitForLockAsync(watch!, db, save);
        var resign = Task.Run(() => Employees(second!).ResignAsync(w.T, w.Other, Day, null));
        await WaitForLockAsync(watch!, second!, resign);
        await hold.CommitAsync();
        await save;
        await resign;

        Assert.Equal(new[] { (1, w.Owner) }, await ActiveLinesAsync(db, w, "expense"));
        Assert.Equal(0, await db.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM approval_doc_lines WHERE tenant_id = @T AND is_active = 1 AND (approver_id = @Other OR delegate_id = @Other)", new { w.T, w.Other }));
    }

    [Fact(DisplayName = "결재선 저장 🔴 두 사람이 같은 순간에 저장하면 한 사람 것만 남고, 다른 사람에게는 다시 저장해 달라고 알린다")]
    public async Task LineSave_TwoAtOnce_OneWinsOtherIsTold()
    {
        await using var db = await OpenAsync(nameof(LineSave_TwoAtOnce_OneWinsOtherIsTold));
        if (db is null) return;
        await using var second = await OpenAsync(nameof(LineSave_TwoAtOnce_OneWinsOtherIsTold));
        await using var watch = await OpenAsync(nameof(LineSave_TwoAtOnce_OneWinsOtherIsTold));
        await using var gate = await OpenAsync(nameof(LineSave_TwoAtOnce_OneWinsOtherIsTold));
        var w = await NewWorldAsync(db);
        await GrantApprovalAsync(db, w, w.Boss);

        await using var hold = await gate!.BeginTransactionAsync();
        await gate.ExecuteAsync("SELECT line_id FROM approval_doc_lines WHERE tenant_id = @T AND doc_type = 'expense' FOR UPDATE", new { w.T }, hold);
        var one = Task.Run(() => PressSaveAsync(db, LinesOf(w.Boss, w.Owner)));
        await WaitForLockAsync(watch!, db, one);
        var two = Task.Run(() => PressSaveAsync(second!, LinesOf(w.Owner)));
        await WaitForLockAsync(watch!, second!, two);
        await hold.CommitAsync();
        var (first, late) = (await one, await two);

        var told = Assert.Single(new[] { first, late }.OfType<BadRequestObjectResult>());
        Assert.Contains("다른 사람이 결재선을 바꾸는 중입니다. 잠시 뒤 다시 저장해 주세요.", told.Value!.ToString(), StringComparison.Ordinal);
        Assert.Equal(first is OkObjectResult ? new[] { (1, w.Boss), (2, w.Owner) } : new[] { (1, w.Owner) }, await ActiveLinesAsync(db, w, "expense"));
        // 진 쪽이 다시 저장하면 된다
        Assert.IsType<OkObjectResult>(await PressSaveAsync(db, LinesOf(w.Owner)));
        Assert.Equal(new[] { (1, w.Owner) }, await ActiveLinesAsync(db, w, "expense"));

        Task<IActionResult> PressSaveAsync(MySqlConnection on, SaveApprovalLinesRequest request)
            => new ApprovalController(Approval(on), Chat(on), NullLogger<ApprovalController>.Instance) { ControllerContext = As(w, w.Owner) }.SaveLines(request, default);
    }

    [Fact(DisplayName = "결재 만들기 🔴 결재선을 바꾸는 중이면 기다렸다가 새 단계 수로 만든다. 결재선이 모두 없어졌으면 만들지 않는다")]
    public async Task CreateApproval_CountsAfterInsert()
    {
        await using var db = await OpenAsync(nameof(CreateApproval_CountsAfterInsert));
        if (db is null) return;
        await using var second = await OpenAsync(nameof(CreateApproval_CountsAfterInsert));
        await using var watch = await OpenAsync(nameof(CreateApproval_CountsAfterInsert));
        foreach (var left in new[] { 1, 0 })
        {
            var w = await NewWorldAsync(db, "quotation");
            await using var hold = await second!.BeginTransactionAsync();
            await second.ExecuteAsync("UPDATE approval_doc_lines SET is_active = 0 WHERE tenant_id = @T AND seq_no > @Left", new { w.T, Left = left }, hold);
            var create = Task.Run(() => Approval(db).CreateApprovalAsync(new CreateApprovalRequest { DocType = "quotation", RefId = Guid.NewGuid().ToString(), Title = "견적" }, w.T, w.Emp, "직원"));
            await WaitForLockAsync(watch!, db, create);
            await hold.CommitAsync();
            if (left == 0) Assert.Contains("결재", (await Assert.ThrowsAsync<InvalidOperationException>(() => create)).Message);
            else await create;
            Assert.Equal(left == 0 ? [] : new[] { 1 }, (await db.QueryAsync<int>("SELECT total_lines FROM approval_documents WHERE tenant_id = @T", new { w.T })).ToArray());
        }
    }

    // ── 도우미 ──────────────────────────────────────────────────────

    private static Task SaveLineAsync(MySqlConnection db, World w, params string[] approvers) => Approval(db).SaveLinesAsync(LinesOf(approvers), w.T);

    /// <summary>그 연결이 표 잠금에서 기다리거나 끝날 때까지 본다. 표 잠금은 InnoDB 상태에 안 나와 연결 목록에서 본다.</summary>
    private static async Task WaitForTableAsync(MySqlConnection watch, MySqlConnection waiter, Task running)
    {
        for (var i = 0; i < 100 && !running.IsCompleted; i++)
        {
            if (await watch.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM information_schema.PROCESSLIST WHERE ID = @Id AND STATE LIKE 'Waiting for table%'", new { Id = waiter.ServerThread }) == 1) return;
            await Task.Delay(100);
        }
        Assert.True(running.IsCompleted, "10초 안에 표 잠금에서 기다리지도 끝나지도 않았다");
    }
}
