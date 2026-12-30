using System.Data;
using System.Text.Json;
using Dapper;
using HitPan.API.Services;
using HitPan.Application.DTOs.Leave;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Web.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261231 — 저장한 뒤의 알림 · 기록과, 결재에 올라가지 않은 휴직의 안내.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Fact(DisplayName = "회수 알림 🔴 퇴사를 저장한 뒤 누른 사람의 연결이 끊겨도 올린 사람에게 간다")]
    public async Task RecallNotice_SurvivesCancelledRequest()
    {
        await using var db = await OpenAsync(nameof(RecallNotice_SurvivesCancelledRequest));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        await SubmitExpenseAsync(db, w, 1_000m);
        await SubmitExpenseAsync(db, w, 2_000m);

        using var request = new CancellationTokenSource();
        var audit = new Mock<IAuditService>();
        audit.Setup(a => a.LogAsync("resign", It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<IDbTransaction?>(), It.IsAny<CancellationToken>()))
            .Callback(request.Cancel).Returns(Task.CompletedTask);
        var sent = 0;
        var bell = new Mock<INotificationService>();
        bell.Setup(b => b.NotifyEmployeeAsync(w.T, w.Emp, It.IsAny<AppNotification>(), It.IsAny<CancellationToken>()))
            .Returns((string _, string _, AppNotification _, CancellationToken ct) => { ct.ThrowIfCancellationRequested(); sent++; return Task.CompletedTask; });

        await new EmployeeService(db, audit.Object, bell.Object).ResignAsync(w.T, w.Boss, Day, null, request.Token);
        Assert.Equal((true, 2), (request.IsCancellationRequested, sent));
    }

    [Fact(DisplayName = "결과 메시지 🔴 계정이 없어 안 보냈으면 기록 한 줄 — 이름 · 내용은 없음, 보냈거나 본인 것이면 기록 0")]
    public async Task ResultMessage_NoAccount_LeavesOneLine()
    {
        await using var db = await OpenAsync(nameof(ResultMessage_NoAccount_LeavesOneLine));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");   // 직원은 계정이 없다
        var (id, _) = await SubmitExpenseAsync(db, w, 1_000m);
        var log = new LineLogger<ChatService>();
        var notifier = new ApprovalResultNotifier(Approval(db), new ChatService(db, Mock.Of<IChatFileStore>(), null, log), NullLogger<ApprovalResultNotifier>.Instance);

        await notifier.NotifyAsync(w.T, "expense", id, w.Owner, approved: true);
        var line = Assert.Single(log.Lines);
        Assert.Contains("계정이 없", line, StringComparison.Ordinal);
        foreach (var hidden in new[] { "직원", "대표", "경비", "승인되었습니다", "시험 문서" }) Assert.DoesNotContain(hidden, line, StringComparison.Ordinal);
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM chat_messages WHERE tenant_id = @T", new { w.T }));

        log.Lines.Clear();
        await notifier.NotifyAsync(w.T, "expense", id, w.Emp, approved: true);   // 본인이 처리한 것
        await db.ExecuteAsync("UPDATE employees SET user_id = @U WHERE employee_id = @E", new { U = Guid.NewGuid().ToString(), E = w.Emp });
        await notifier.NotifyAsync(w.T, "expense", id, w.Owner, approved: true);
        Assert.Empty(log.Lines);
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM chat_messages WHERE tenant_id = @T", new { w.T }));
    }

    [Theory(DisplayName = "막힌 휴직 🔴 결재를 쓰는 회사에서 「대기」인데 살아 있는 결재가 없을 때만 안내한다")]
    [InlineData("on", "none", "pending", true)]
    [InlineData("on", "cancelled", "pending", true)]
    [InlineData("on", "pending", "pending", false)]
    [InlineData("on", "none", "draft", false)]
    [InlineData("on", "none", "approved", false)]
    [InlineData("off", "none", "pending", false)]
    [InlineData("unused", "none", "pending", false)]
    public async Task StuckAbsence_IsTold(string company, string approval, string status, bool told)
    {
        await using var db = await OpenAsync(nameof(StuckAbsence_IsTold));
        if (db is null) return;
        var w = company == "unused" ? await NewRestWorldAsync(db, "expense") : await NewRestWorldAsync(db, "absence");
        var id = await InsertDocAsync(db, w, "absence");
        if (approval != "none") await SubmitAsync(db, w, "absence", id);
        if (approval == "cancelled") await db.ExecuteAsync("UPDATE approval_documents SET status = 'cancelled' WHERE tenant_id = @T", new { w.T });
        await db.ExecuteAsync("UPDATE employee_leave_of_absence SET status = @S WHERE absence_id = @Id", new { S = status, Id = id });
        if (company == "off") await db.ExecuteAsync("UPDATE approval_settings SET is_enabled = 0 WHERE tenant_id = @T", new { w.T });

        var row = await SeenAsync();
        Assert.Equal(told, row.ApprovalMissing);
        Assert.Equal(told, (await new AbsenceService(db).GetAsync(w.T, id))!.ApprovalMissing);
        if (!told) return;

        // 안내한 두 길이 모두 끝난다. [수정]에서 다시 올리면 안내가 사라지고, 대표는 그 화면에서 승인한다.
        Assert.True(row.CanEdit && row.CanApprove && !row.ShowInApproval);
        var again = await new AbsenceService(db).SaveAsync(w.T, w.Emp, "직원", new SaveAbsenceRequest
        {
            AbsenceId = id, EmployeeId = w.Emp, StartDate = DateTime.Today, EndDate = DateTime.Today.AddDays(9), Submit = true,
        });
        Assert.True(again.ApprovalCreated, again.ApprovalSkipReason);
        Assert.False((await SeenAsync()).ApprovalMissing);
        await db.ExecuteAsync("UPDATE approval_documents SET status = 'cancelled' WHERE tenant_id = @T", new { w.T });
        Assert.True((await SeenAsync()).ApprovalMissing);
        await new AbsenceService(db).ApproveAsync(w.T, w.Owner, id);
        Assert.Equal(("active", false), ((await SeenAsync()).Status, (await SeenAsync()).ApprovalMissing));

        async Task<AbsenceModel> SeenAsync()
        {
            var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            var dto = Assert.Single(await new AbsenceService(db).GetListAsync(w.T, null, null, null, null, default, w.Owner));
            return JsonSerializer.Deserialize<AbsenceModel>(JsonSerializer.Serialize(dto, web), web)!;
        }
    }

    private sealed class LineLogger<T> : ILogger<T>
    {
        public List<string> Lines { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Lines.Add(formatter(state, exception));
    }
}
