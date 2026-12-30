using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>근태 월마감 — 올린 사람과 승인하는 사람, 두 길에서 동시에 처리할 때.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Fact(DisplayName = "근태마감 결재관리 — 마지막 결재자라도 자기가 올린 것은 승인하지 못하고 아무것도 안 바뀐다. 반려는 되고 대표는 된다")]
    public async Task AttendanceClosing_CannotApproveOwn_InApproval()
    {
        await using var db = await OpenAsync(nameof(AttendanceClosing_CannotApproveOwn_InApproval));
        if (db is null) return;
        var w = await NewWorldAsync(db, AttendanceClosingService.DocType);
        await db.ExecuteAsync("UPDATE approval_doc_lines SET approver_id = @Last WHERE tenant_id = @T AND seq_no = 2", new { w.T, Last = w.Other });

        var approvalId = await SubmitByAsync(w.Other);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => ProcessAsync(db, w, approvalId, w.Other, "approved"));
        Assert.Equal("본인이 올린 근태 마감은 승인할 수 없습니다. 대표님이나 다른 결재자에게 요청해 주세요.", ex.Message);
        Assert.Equal(("pending", "pending", 1), (await ClosingStatusAsync(), await ApprovalStatusAsync(db, approvalId), await HistoryCountAsync(db, approvalId)));
        await ProcessAsync(db, w, approvalId, w.Other, "rejected", "다시 확인");
        Assert.Equal("rejected", await ClosingStatusAsync());

        // 다른 사람이 올린 것은 앞과 같이 승인한다
        Assert.Equal(approvalId, await SubmitByAsync(w.Boss));
        await ProcessAsync(db, w, approvalId, w.Other, "approved");
        Assert.Equal("closed", await ClosingStatusAsync());

        // 대표는 자기가 올린 것도 된다(직권)
        await db.ExecuteAsync("DELETE FROM attendance_closing WHERE tenant_id = @T; DELETE FROM approval_documents WHERE tenant_id = @T", new { w.T });
        approvalId = await SubmitByAsync(w.Owner);
        await Approval(db).ProcessAsync(approvalId, new ProcessApprovalRequest { Action = "approved", Override = true }, w.T, w.Owner, "대표");
        Assert.Equal("closed", await ClosingStatusAsync());

        async Task<string> SubmitByAsync(string who)
        {
            await Closing(db).SubmitAsync(w.T, Ym(LastMonth), who);
            var id = (await db.ExecuteScalarAsync<string>("SELECT approval_id FROM approval_documents WHERE tenant_id = @T", new { w.T }))!;
            if (who != w.Owner) await ProcessAsync(db, w, id, w.Boss, "approved");
            return id;
        }
        Task<string?> ClosingStatusAsync() => db.ExecuteScalarAsync<string?>("SELECT status FROM attendance_closing WHERE tenant_id = @T", new { w.T });
    }

    [Theory(DisplayName = "근태마감 근태 화면 — 대표가 아닌 사람은 자기가 올린 것을 승인하지 못하고, 대표는 자기가 올린 것도 된다")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AttendanceClosing_CannotApproveOwn_OnScreen(bool usesApproval)
    {
        await using var db = await OpenAsync(nameof(AttendanceClosing_CannotApproveOwn_OnScreen));
        if (db is null) return;
        var w = usesApproval ? await NewWorldAsync(db, AttendanceClosingService.DocType) : await NewWorldAsync(db);
        await Closing(db).SubmitAsync(w.T, Ym(LastMonth), w.Other);
        await Assert.ThrowsAsync<InvalidOperationException>(() => DecideClosingAsync(db, w, "approved", w.Other));
        Assert.Equal("pending", (await Closing(db).GetAsync(w.T, Ym(LastMonth), w.Other)).Status);
        await DecideClosingAsync(db, w, "rejected", w.Owner);

        await Closing(db).SubmitAsync(w.T, Ym(LastMonth), w.Owner);
        await DecideClosingAsync(db, w, "approved", w.Owner);
        Assert.Equal("closed", (await Closing(db).GetAsync(w.T, Ym(LastMonth), w.Other)).Status);

        // 두 길이 함께 쓰는 반영 자리도 스스로 막는다
        await db.ExecuteAsync("UPDATE attendance_closing SET status = 'pending', requested_by = @Who WHERE tenant_id = @T", new { w.T, Who = w.Other });
        var id = (await db.ExecuteScalarAsync<string>("SELECT closing_id FROM attendance_closing WHERE tenant_id = @T", new { w.T }))!;
        await using var tx = await db.BeginTransactionAsync();
        Assert.Contains("본인이 올린", (await Assert.ThrowsAsync<InvalidOperationException>(
            () => AttendanceClosingService.ApplyDecisionAsync(db, tx, w.T, id, "approved", w.Other, null, default))).Message);
        Assert.Equal(1, await AttendanceClosingService.ApplyDecisionAsync(db, tx, w.T, id, "rejected", w.Other, null, default));
    }

    [Theory(DisplayName = "근태마감 — 근태 화면과 결재관리에서 같은 순간에 처리하면 하나만 되고 두 문서의 결과가 같다")]
    [InlineData("approved")]
    [InlineData("rejected")]
    public async Task AttendanceClosing_TwoPathsAtOnce(string onScreen)
    {
        await using var db = await OpenAsync(nameof(AttendanceClosing_TwoPathsAtOnce));
        if (db is null) return;
        await using var other = await OpenAsync(nameof(AttendanceClosing_TwoPathsAtOnce));
        for (var i = 0; i < 5; i++)
        {
            var w = await NewWorldAsync(db, AttendanceClosingService.DocType);
            await Closing(db).SubmitAsync(w.T, Ym(LastMonth), w.Other);
            var approvalId = (await db.ExecuteScalarAsync<string>("SELECT approval_id FROM approval_documents WHERE tenant_id = @T", new { w.T }))!;
            await ProcessAsync(db, w, approvalId, w.Boss, "approved");

            var results = await Task.WhenAll(
                Task.Run(() => Record.ExceptionAsync(() => ProcessAsync(db, w, approvalId, w.Owner, "approved"))),
                Task.Run(() => Record.ExceptionAsync(() => DecideClosingAsync(other!, w, onScreen, w.Owner))));
            Assert.Single(results, r => r is null);
            Assert.IsType<InvalidOperationException>(results.Single(r => r is not null));

            var won = results[0] is null ? "approved" : onScreen;
            Assert.Equal(won, await ApprovalStatusAsync(db, approvalId));
            Assert.Equal(won == "approved" ? "closed" : "rejected", (await Closing(db).GetAsync(w.T, Ym(LastMonth), null)).Status);
            Assert.Equal(2, await HistoryCountAsync(db, approvalId));
        }
    }

    [Theory(DisplayName = "근태마감 — 이미 올린 달을 다시 누르면 대표님이 이 화면에서 처리할 수 있다고 알린다(결재 문서가 못 만들어진 때도 같다)")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AttendanceClosing_AlreadySubmitted_TellsOwnerCanDecide(bool approvalMade)
    {
        await using var db = await OpenAsync(nameof(AttendanceClosing_AlreadySubmitted_TellsOwnerCanDecide));
        if (db is null) return;
        var w = await NewWorldAsync(db, AttendanceClosingService.DocType);
        await Closing(db).SubmitAsync(w.T, Ym(LastMonth), w.Other);
        if (!approvalMade) await db.ExecuteAsync("DELETE FROM approval_documents WHERE tenant_id = @T", new { w.T });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Closing(db).SubmitAsync(w.T, Ym(LastMonth), w.Other));
        Assert.Equal("이미 올린 달입니다. 승인을 기다리고 있습니다. 대표님은 이 화면에서 바로 승인하거나 반려할 수 있습니다.", ex.Message);
        Assert.True((await Closing(db).GetAsync(w.T, Ym(LastMonth), w.Owner)).CanProcess);
        await DecideClosingAsync(db, w, "approved", w.Owner);
        Assert.Equal("closed", (await Closing(db).GetAsync(w.T, Ym(LastMonth), null)).Status);
    }
}
