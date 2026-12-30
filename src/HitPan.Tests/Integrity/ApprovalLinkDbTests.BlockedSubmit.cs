using Dapper;
using HitPan.Application.DTOs.Leave;
using HitPan.Application.DTOs.WorkReport;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결함 27 — 결재를 걸 수 없을 때 올린 보고서가 「결재중」에 갇히지 않는지.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Theory(DisplayName = "결함 27 🔴 결재를 걸 수 없으면 보고서는 임시저장으로 남고 까닭을 돌려준다 — 새로 · 고쳐서 · 목록에서 올리기")]
    [InlineData("off", "결재 설정이 꺼져 있어")]
    [InlineData("unused", "결재 설정이 꺼져 있어")]
    [InlineData("noline", "결재선이 없어")]
    public async Task BlockedReport_StaysDraft(string company, string why)
    {
        await using var db = await OpenAsync(nameof(BlockedReport_StaysDraft));
        if (db is null) return;
        var w = company == "unused" ? await NewWorldAsync(db) : await NewWorldAsync(db, "report_daily");
        if (company == "off") await db.ExecuteAsync("UPDATE approval_settings SET is_enabled = 0 WHERE tenant_id = @T", new { w.T });
        if (company == "noline") await db.ExecuteAsync("UPDATE approval_doc_lines SET is_active = 0 WHERE tenant_id = @T", new { w.T });

        var created = await Reports(db).CreateAsync(w.T, w.Emp, "직원", Daily("새 글", submit: true));
        await StaysAsync(created);

        await StaysAsync(await Reports(db).UpdateAsync(w.T, created.ReportId, w.Emp, Daily("고친 글", submit: true)));
        Assert.Equal("고친 글", (await Reports(db).GetAsync(w.T, created.ReportId))!.Content);

        await StaysAsync(await Reports(db).SubmitAsync(w.T, created.ReportId, w.Emp, "직원"));
        Assert.True(await Reports(db).DeleteAsync(w.T, created.ReportId, w.Emp));   // 막다른 길이 아니다

        async Task StaysAsync(SubmitWorkReportResult result)
        {
            Assert.Equal((true, false), (result.Saved, result.ApprovalCreated));
            Assert.Contains(why, result.ApprovalSkipReason);
            var seen = Assert.Single(await Reports(db).GetListAsync(w.T, w.Emp, "daily", null, null));
            Assert.Equal(("draft", null, false), (seen.Status, seen.SubmittedAt, seen.ApprovalMissing));
            Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM approval_documents WHERE tenant_id = @T", new { w.T }));
        }
    }

    [Fact(DisplayName = "결함 27 반려된 보고서를 결재가 꺼진 때 다시 올리면 반려와 사유가 그대로 남고, 켠 뒤에는 올라간다")]
    public async Task RejectedReport_KeepsReasonWhileBlocked()
    {
        await using var db = await OpenAsync(nameof(RejectedReport_KeepsReasonWhileBlocked));
        if (db is null) return;
        var w = await NewWorldAsync(db, "report_daily");
        var created = await Reports(db).CreateAsync(w.T, w.Emp, "직원", Daily("글", submit: true));
        Assert.Equal((true, "pending"), (created.ApprovalCreated, (await Reports(db).GetAsync(w.T, created.ReportId))!.Status));
        var approvalId = await ApprovalIdAsync(db, w, "report_daily", created.ReportId);
        Assert.False((await Reports(db).UpdateAsync(w.T, created.ReportId, w.Emp, Daily("결재 중에 고침", submit: false))).Saved);
        Assert.False((await Reports(db).SubmitAsync(w.T, created.ReportId, w.Emp, "직원")).Saved);
        await ProcessAsync(db, w, approvalId, w.Boss, "rejected", "다시 써 주세요");

        await db.ExecuteAsync("UPDATE approval_settings SET is_enabled = 0 WHERE tenant_id = @T", new { w.T });
        var blocked = await Reports(db).SubmitAsync(w.T, created.ReportId, w.Emp, "직원");
        Assert.Equal((true, false), (blocked.Saved, blocked.ApprovalCreated));
        var seen = (await Reports(db).GetAsync(w.T, created.ReportId))!;
        Assert.Equal(("rejected", "다시 써 주세요"), (seen.Status, seen.RejectReason));

        await db.ExecuteAsync("UPDATE approval_settings SET is_enabled = 1 WHERE tenant_id = @T", new { w.T });
        Assert.True((await Reports(db).SubmitAsync(w.T, created.ReportId, w.Emp, "직원")).ApprovalCreated);
        seen = (await Reports(db).GetAsync(w.T, created.ReportId))!;
        Assert.Equal(("pending", null, "pending"), (seen.Status, seen.RejectReason, await ApprovalStatusAsync(db, approvalId)));
    }

    [Fact(DisplayName = "결함 27 🔴 예전에 「결재중」에 갇힌 보고서와 결재자 퇴사로 회수된 보고서는 다시 올릴 수 있다")]
    public async Task StuckReport_CanBeSubmittedAgain()
    {
        await using var db = await OpenAsync(nameof(StuckReport_CanBeSubmittedAgain));
        if (db is null) return;
        var w = await NewWorldAsync(db, "report_daily");
        var stuck = (await Reports(db).CreateAsync(w.T, w.Emp, "직원", Daily("갇힌 글", submit: false))).ReportId;
        await db.ExecuteAsync("UPDATE hr_reports SET status = 'pending', submitted_at = NOW(6) WHERE report_id = @Id", new { Id = stuck });
        var recalled = (await Reports(db).CreateAsync(w.T, w.Emp, "직원", Daily("회수된 글", submit: true))).ReportId;
        await db.ExecuteAsync("UPDATE approval_documents SET status = 'cancelled' WHERE ref_id = @Id", new { Id = recalled });

        Assert.All(await Reports(db).GetListAsync(w.T, w.Emp, null, null, null), r => Assert.Equal(("pending", true), (r.Status, r.ApprovalMissing)));
        Assert.False((await Reports(db).SubmitAsync(w.T, stuck, w.Other, "다른직원")).Saved);   // 본인 것만
        // 아직 결재를 못 쓰면 「결재중」에서 풀려 작성중이 된다.
        await db.ExecuteAsync("UPDATE approval_settings SET is_enabled = 0 WHERE tenant_id = @T", new { w.T });
        Assert.False((await Reports(db).SubmitAsync(w.T, stuck, w.Emp, "직원")).ApprovalCreated);
        Assert.Equal("draft", (await Reports(db).GetAsync(w.T, stuck))!.Status);
        await db.ExecuteAsync("UPDATE approval_settings SET is_enabled = 1 WHERE tenant_id = @T", new { w.T });
        Assert.True((await Reports(db).SubmitAsync(w.T, stuck, w.Emp, "직원")).ApprovalCreated);
        Assert.True((await Reports(db).UpdateAsync(w.T, recalled, w.Emp, Daily("고쳐 올린 글", submit: true))).ApprovalCreated);
        Assert.Equal(2, (await Approval(db).GetPendingAsync(w.T, w.Boss)).Count);
        Assert.All(await Reports(db).GetListAsync(w.T, w.Emp, null, null, null), r => Assert.Equal(("pending", false), (r.Status, r.ApprovalMissing)));
    }

    [Fact(DisplayName = "결함 27 🔴 결재 문서를 만들다 실패하면 임시저장으로 되돌리고, 알림만 실패했으면 결재에 올라간 것이다")]
    public async Task ReportApproval_FailsHalfway()
    {
        await using var db = await OpenAsync(nameof(ReportApproval_FailsHalfway));
        if (db is null) return;
        var w = await NewWorldAsync(db, "report_daily");
        var failed = await Reports(db).CreateAsync(w.T, w.Emp, new string('가', 60), Daily("이름이 너무 긴 사람", submit: true));   // 결재 문서의 이름 칸은 50자
        Assert.Equal((true, false), (failed.Saved, failed.ApprovalCreated));
        Assert.Equal("draft", (await Reports(db).GetAsync(w.T, failed.ReportId))!.Status);

        var bell = new Mock<INotificationService>();
        bell.Setup(b => b.NotifyEmployeeAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<AppNotification>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("알림 실패"));
        var sent = await new WorkReportService(db, bell.Object).CreateAsync(w.T, w.Emp, "직원", Daily("알림만 실패", submit: true));
        Assert.True(sent.ApprovalCreated);
        Assert.Equal("pending", (await Reports(db).GetAsync(w.T, sent.ReportId))!.Status);
    }

    [Fact(DisplayName = "결함 27 결재를 안 쓰는 회사의 휴직은 「대기」로 남아야 대표가 휴직 화면에서 끝낼 수 있다(지금 동작을 지킨다)")]
    public async Task AbsenceWithoutApproval_OwnerFinishesOnScreen()
    {
        await using var db = await OpenAsync(nameof(AbsenceWithoutApproval_OwnerFinishesOnScreen));
        if (db is null) return;
        var w = await NewRestWorldAsync(db);
        var saved = await new AbsenceService(db).SaveAsync(w.T, w.Emp, "직원", new SaveAbsenceRequest
        {
            EmployeeId = w.Emp, StartDate = DateTime.Today, EndDate = DateTime.Today.AddDays(30), Reason = "육아", Submit = true,
        });
        Assert.False(saved.ApprovalCreated);
        Assert.Contains("결재 설정이 꺼져 있어", saved.ApprovalSkipReason);
        Assert.Equal("pending", await StatusAsync());

        await new AbsenceService(db).ApproveAsync(w.T, w.Owner, saved.AbsenceId);
        Assert.Equal("active", await StatusAsync());

        Task<string?> StatusAsync() => db.ExecuteScalarAsync<string?>("SELECT status FROM employee_leave_of_absence WHERE absence_id = @Id", new { Id = saved.AbsenceId });
    }

    private static WorkReportService Reports(MySqlConnection db) => new(db);

    private static SaveWorkReportRequest Daily(string content, bool submit) => new() { ReportType = "daily", PeriodStart = Day, PeriodEnd = Day, Content = content, Submit = submit };
}
