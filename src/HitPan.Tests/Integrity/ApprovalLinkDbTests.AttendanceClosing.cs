using System.Reflection;
using Dapper;
using HitPan.API.Authorization;
using HitPan.API.Controllers;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Services;
using HitPan.Web.Models;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결함 69 — 근태 월마감. 담당자가 올리고 결재선의 마지막 결재에서 마감된다.</summary>
public sealed partial class ApprovalLinkDbTests
{
    private static readonly DateTime LastMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-1);
    private static string Ym(DateTime d) => d.ToString("yyyyMM");
    private static AttendanceClosingService Closing(MySqlConnection db) => new(db);

    [Fact(DisplayName = "근태마감_올리면_결재에_뜬다 — 이름 「근태 마감」, 내용에 달 · 지각 · 결근. 마지막 결재 전에는 대기, 뒤에는 마감")]
    public async Task AttendanceClosing_Submit_Then_LastApproverCloses()
    {
        await using var db = await OpenAsync(nameof(AttendanceClosing_Submit_Then_LastApproverCloses));
        if (db is null) return;
        foreach (var ownerIsLast in new[] { true, false })
        {
            var w = await NewWorldAsync(db, AttendanceClosingService.DocType);
            var last = ownerIsLast ? w.Owner : w.Other;
            var sender = ownerIsLast ? w.Other : w.Emp;   // 올린 사람은 자기 것을 승인하지 못한다
            await db.ExecuteAsync("UPDATE approval_doc_lines SET approver_id = @Last WHERE tenant_id = @T AND seq_no = 2", new { w.T, Last = last });
            await AttendanceRowAsync(db, w, LastMonth, "late");
            await AttendanceRowAsync(db, w, LastMonth.AddDays(1), "absent");
            await AttendanceRowAsync(db, w, LastMonth.AddMonths(1), "absent");   // 다른 달은 안 센다
            await AttendanceRowAsync(db, w, LastMonth.AddDays(-1), "late");
            Assert.Equal(("open", 1, 1), await SeenAsync(w.Other));

            Assert.Contains("결재에 올렸습니다", await Closing(db).SubmitAsync(w.T, Ym(LastMonth), sender));
            var closingId = (await db.ExecuteScalarAsync<string>("SELECT closing_id FROM attendance_closing WHERE tenant_id = @T", new { w.T }))!;
            var approvalId = await ApprovalIdAsync(db, w, AttendanceClosingService.DocType, closingId);
            var doc = (await Approval(db).GetPendingAsync(w.T, w.Boss)).Single();
            Assert.Equal("근태 마감", doc.DocTypeLabel);
            Assert.Equal($"{LastMonth.Year}년 {LastMonth.Month}월 근태 마감 (지각 1건 · 결근 1건)", doc.Title);
            Assert.Equal(new[] { $"마감할 달={LastMonth.Year}년 {LastMonth.Month}월", "지각=1건", "결근=1건" },
                (await ApprovalContentReader.ReadAsync(db, w.T, doc.DocType, closingId, default)).Select(c => $"{c.Name}={c.Value}"));
            Assert.Contains("이미 올린", (await Assert.ThrowsAsync<InvalidOperationException>(() => Closing(db).SubmitAsync(w.T, Ym(LastMonth), sender))).Message);

            await ProcessAsync(db, w, approvalId, w.Boss, "approved");
            Assert.Equal("pending", (await SeenAsync(w.Other)).Status);

            await ProcessAsync(db, w, approvalId, last, "approved");
            var seen = await Closing(db).GetAsync(w.T, Ym(LastMonth), w.Other);
            Assert.Equal(("closed", ownerIsLast ? "대표" : "다른직원", false, false), (seen.Status, seen.DecidedByName, seen.InApproval, seen.CanProcess));
            Assert.Contains("이미 마감", (await Assert.ThrowsAsync<InvalidOperationException>(() => Closing(db).SubmitAsync(w.T, Ym(LastMonth), sender))).Message);

            async Task<(string Status, int, int)> SeenAsync(string who)
            {
                var d = await Closing(db).GetAsync(w.T, Ym(LastMonth), who);
                return (d.Status, d.LateCount, d.AbsentCount);
            }
        }
    }

    [Fact(DisplayName = "반려하면_다시_올릴수_있다 — 1단계 반려도 바로 반려되고 사유가 보이며, 같은 달 한 줄 · 같은 결재 문서로 다시 열린다")]
    public async Task AttendanceClosing_Rejected_CanBeSubmittedAgain()
    {
        await using var db = await OpenAsync(nameof(AttendanceClosing_Rejected_CanBeSubmittedAgain));
        if (db is null) return;
        var w = await NewWorldAsync(db, AttendanceClosingService.DocType);
        await Closing(db).SubmitAsync(w.T, Ym(LastMonth), w.Other);
        var approvalId = await db.ExecuteScalarAsync<string>("SELECT approval_id FROM approval_documents WHERE tenant_id = @T", new { w.T });

        await ProcessAsync(db, w, approvalId!, w.Boss, "rejected", "5일 기록 확인");
        var seen = await Closing(db).GetAsync(w.T, Ym(LastMonth), w.Other);
        Assert.Equal(("rejected", "5일 기록 확인"), (seen.Status, seen.RejectReason));

        await Closing(db).SubmitAsync(w.T, Ym(LastMonth), w.Boss);
        seen = await Closing(db).GetAsync(w.T, Ym(LastMonth), w.Other);
        Assert.Equal(("pending", "부장", null, null, true), (seen.Status, seen.RequestedByName, seen.DecidedAt, seen.RejectReason, seen.InApproval));
        Assert.Equal("pending", await ApprovalStatusAsync(db, approvalId!));
        Assert.Equal((1, 1), await db.QuerySingleAsync<(int, int)>(
            "SELECT (SELECT COUNT(*) FROM attendance_closing WHERE tenant_id = @T), (SELECT COUNT(*) FROM approval_documents WHERE tenant_id = @T)", new { w.T }));

        await ProcessAsync(db, w, approvalId!, w.Boss, "approved");
        await ProcessAsync(db, w, approvalId!, w.Owner, "approved");
        Assert.Equal("closed", (await Closing(db).GetAsync(w.T, Ym(LastMonth), w.Other)).Status);
    }

    [Theory(DisplayName = "결재 순서 — 결재 중인 근태 마감은 근태 화면에서 대표만 처리하고, 결재 문서도 같이 닫힌다")]
    [InlineData("approved", "closed")]
    [InlineData("rejected", "rejected")]
    public async Task AttendanceClosing_InApproval_OnlyOwnerOnScreen(string action, string done)
    {
        await using var db = await OpenAsync(nameof(AttendanceClosing_InApproval_OnlyOwnerOnScreen));
        if (db is null) return;
        var w = await NewWorldAsync(db, AttendanceClosingService.DocType);
        await Closing(db).SubmitAsync(w.T, Ym(LastMonth), w.Other);
        var approvalId = (await db.ExecuteScalarAsync<string>("SELECT approval_id FROM approval_documents WHERE tenant_id = @T", new { w.T }))!;

        for (var step = 0; step < 2; step++)
        {
            foreach (var actor in new[] { w.Other, w.Boss, "unknown", "" })
            {
                Assert.Equal("결재가 진행 중인 근태 마감입니다. 결재관리에서 결재선대로 처리해 주세요.",
                    (await Assert.ThrowsAsync<InvalidOperationException>(() => DecideClosingAsync(db, w, action, actor))).Message);
                var row = await Closing(db).GetAsync(w.T, Ym(LastMonth), actor);
                Assert.Equal(("pending", true, false), (row.Status, row.InApproval, row.CanProcess));
            }
            Assert.Equal("pending", await ApprovalStatusAsync(db, approvalId));
            Assert.Equal(step, await HistoryCountAsync(db, approvalId));
            if (step == 0) await ProcessAsync(db, w, approvalId, w.Boss, "approved");
        }

        Assert.True((await Closing(db).GetAsync(w.T, Ym(LastMonth), w.Owner)).CanProcess);
        await DecideClosingAsync(db, w, action, w.Owner);
        Assert.Equal(done, (await Closing(db).GetAsync(w.T, Ym(LastMonth), w.Owner)).Status);
        Assert.Equal(action, await ApprovalStatusAsync(db, approvalId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => DecideClosingAsync(db, w, action, w.Owner));
    }

    [Theory(DisplayName = "결재를 안 쓰거나 결재선이 없는 회사 — 올리면 대표가 이 화면에서 승인하라고 알리고, 대표만 승인 · 반려한다")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AttendanceClosing_WithoutApprovalLine(bool settingOnButNoLine)
    {
        await using var db = await OpenAsync(nameof(AttendanceClosing_WithoutApprovalLine));
        if (db is null) return;
        var w = settingOnButNoLine ? await NewWorldAsync(db, AttendanceClosingService.DocType) : await NewWorldAsync(db);
        await db.ExecuteAsync("DELETE FROM approval_doc_lines WHERE tenant_id = @T", new { w.T });

        var said = await Closing(db).SubmitAsync(w.T, Ym(LastMonth), w.Other);
        Assert.Contains("대표님이 이 화면에서 승인하면 마감됩니다", said);
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM approval_documents WHERE tenant_id = @T", new { w.T }));
        Assert.Equal((false, false), await RowAsync(w.Other));
        Assert.Equal((false, true), await RowAsync(w.Owner));
        Assert.Equal((false, false), await RowAsync(null));

        foreach (var actor in new[] { w.Other, w.Boss, "unknown", "" })
            Assert.Contains("대표님만", (await Assert.ThrowsAsync<InvalidOperationException>(() => DecideClosingAsync(db, w, "approved", actor))).Message);
        await DecideClosingAsync(db, w, "rejected", w.Owner, "다시 확인");
        Assert.Equal("다시 확인", (await Closing(db).GetAsync(w.T, Ym(LastMonth), null)).RejectReason);
        await Closing(db).SubmitAsync(w.T, Ym(LastMonth), w.Other);
        await DecideClosingAsync(db, w, "approved", w.Owner);
        Assert.Equal("closed", (await Closing(db).GetAsync(w.T, Ym(LastMonth), null)).Status);

        async Task<(bool, bool)> RowAsync(string? who)
        {
            var d = await Closing(db).GetAsync(w.T, Ym(LastMonth), who);
            Assert.Equal("pending", d.Status);
            return (d.InApproval, d.CanProcess);
        }
    }

    [Fact(DisplayName = "이번달은_못올린다 — 앞날 · 틀린 달 글자도 같고, 다른 회사의 마감은 안 보이며 처리되지 않는다")]
    public async Task AttendanceClosing_OnlyPastMonths_OwnCompany()
    {
        await using var db = await OpenAsync(nameof(AttendanceClosing_OnlyPastMonths_OwnCompany));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        foreach (var month in new[] { Ym(DateTime.Today), Ym(DateTime.Today.AddMonths(2)), "2026-1", "202613", "" })
            await Assert.ThrowsAsync<InvalidOperationException>(() => Closing(db).SubmitAsync(w.T, month, w.Other));
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM attendance_closing WHERE tenant_id = @T", new { w.T }));

        await Closing(db).SubmitAsync(w.T, Ym(LastMonth), w.Other);
        var x = await NewWorldAsync(db);
        Assert.Equal("open", (await Closing(db).GetAsync(x.T, Ym(LastMonth), x.Owner)).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => DecideClosingAsync(db, x, "approved", x.Owner));
        Assert.Equal("pending", (await Closing(db).GetAsync(w.T, Ym(LastMonth), null)).Status);
    }

    [Fact(DisplayName = "마감뒤_고침은_사유와_이력 — 지각 · 결근 표시와 퇴근 고치기 모두 「마감 뒤 고침」이 남고, 마감 전 · 대기 중에는 안 붙는다")]
    public async Task AttendanceClosing_EditAfterClosing_LeavesTrace()
    {
        await using var db = await OpenAsync(nameof(AttendanceClosing_EditAfterClosing_LeavesTrace));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        var hr = new HrService(db);
        var id = await AttendanceRowAsync(db, w, LastMonth, "normal", LastMonth.AddHours(9), "cooltime");

        await MarkAsync("late", "버스");
        await Closing(db).SubmitAsync(w.T, Ym(LastMonth), w.Other);
        await MarkAsync("normal", "대기 중");
        await DecideClosingAsync(db, w, "approved", w.Owner);
        await MarkAsync("late", "다시 봄");
        Assert.Equal(EditCheckOutOutcome.Invalid, (await hr.MarkAttendanceAsync(w.T, w.Owner,
            new MarkAttendanceRequest { EmployeeId = w.Emp, WorkDate = LastMonth, Status = "normal", Reason = " " })).Outcome);
        Assert.Equal(EditCheckOutOutcome.Saved, (await hr.EditCheckOutAsync(w.T, id, w.Owner,
            new EditCheckOutRequest { CheckOut = LastMonth.AddHours(18), Reason = new string('가', 500) })).Outcome);

        var reasons = (await db.QueryAsync<string>(
            "SELECT reason FROM audit_trail WHERE tenant_id = @T AND entity_id = @Id ORDER BY created_at", new { w.T, Id = id })).ToList();
        Assert.Equal(new[] { "버스", "대기 중", "마감 뒤 고침 — 다시 봄" }, reasons.Take(3));
        Assert.StartsWith("마감 뒤 고침 — 가", reasons[3]);
        Assert.Equal(500, reasons[3].Length);
        Assert.Equal("closed", (await Closing(db).GetAsync(w.T, Ym(LastMonth), null)).Status);   // 다시 마감할 필요 없음

        async Task MarkAsync(string status, string reason) => Assert.Equal(EditCheckOutOutcome.Saved, (await hr.MarkAttendanceAsync(w.T, w.Owner,
            new MarkAttendanceRequest { EmployeeId = w.Emp, WorkDate = LastMonth, Status = status, Reason = reason })).Outcome);
    }

    [Fact(DisplayName = "근태마감이_급여표를_안건드린다 — 급여 · 장부 · 회계 월마감 · 근태 줄이 그대로")]
    public async Task AttendanceClosing_DoesNotTouchPayroll()
    {
        await using var db = await OpenAsync(nameof(AttendanceClosing_DoesNotTouchPayroll));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        await AttendanceRowAsync(db, w, LastMonth, "absent");
        await db.ExecuteAsync("""
            INSERT INTO payroll_slips (slip_id, tenant_id, employee_id, pay_year, pay_month, total_payment, net_payment, status)
            VALUES (UUID(), @T, @Emp, @Y, @M, 1000000, 1000000, 'draft')
            """, new { w.T, w.Emp, Y = LastMonth.Year, M = LastMonth.Month });
        const string checks = "CHECKSUM TABLE payroll_slips, payroll_slip_lines, journal_entries, journal_lines, monthly_closing, attendance";
        var before = (await db.QueryAsync<(string, long)>(checks)).ToList();
        await Closing(db).SubmitAsync(w.T, Ym(LastMonth), w.Other);
        await DecideClosingAsync(db, w, "approved", w.Owner);
        Assert.Equal(before, (await db.QueryAsync<(string, long)>(checks)).ToList());
    }

    [Fact(DisplayName = "근태마감 둘이 같은 순간에 올려도 한 줄이고 하나만 됐다고 한다")]
    public async Task AttendanceClosing_SubmitTwiceAtOnce()
    {
        await using var db = await OpenAsync(nameof(AttendanceClosing_SubmitTwiceAtOnce));
        if (db is null) return;
        await using var other = await OpenAsync(nameof(AttendanceClosing_SubmitTwiceAtOnce));
        for (var i = 0; i < 5; i++)
        {
            var w = await NewWorldAsync(db, AttendanceClosingService.DocType);
            var results = await Task.WhenAll(
                Task.Run(() => Record.ExceptionAsync(() => Closing(db).SubmitAsync(w.T, Ym(LastMonth), w.Other))),
                Task.Run(() => Record.ExceptionAsync(() => Closing(other!).SubmitAsync(w.T, Ym(LastMonth), w.Boss))));
            Assert.Single(results, r => r is null);
            Assert.IsType<InvalidOperationException>(results.Single(r => r is not null));
            Assert.Equal((1, 1), await db.QuerySingleAsync<(int, int)>(
                "SELECT (SELECT COUNT(*) FROM attendance_closing WHERE tenant_id = @T), (SELECT COUNT(*) FROM approval_documents WHERE tenant_id = @T)", new { w.T }));
        }
    }

    [Fact(DisplayName = "DB-156 새 설치에 이미 적혀 있고, 표가 없던 회사에서 두 번 돌려도 출하 DDL 과 같은 모양 · 있던 근태는 그대로")]
    public async Task Migration156_SameShape_Twice()
    {
        await using var db = await OpenAsync(nameof(Migration156_SameShape_Twice));
        if (db is null) return;
        await AssertNewTableMigrationAsync(db, "attendance_closing", "DB-156", "DB-156_attendance_closing.sql", "attendance");
    }

    /// <summary>새 표 하나를 더하는 마이그레이션 — 출하 DDL 과 같은 모양, 두 번 돌려도 같음, 곁의 표는 그대로.</summary>
    private static async Task AssertNewTableMigrationAsync(MySqlConnection db, string table, string migrationId, string file, string neighbour)
    {
        async Task<string> Shape() => (await db.QuerySingleAsync<(string, string)>($"SHOW CREATE TABLE {table}")).Item2;
        async Task<long> Neighbour() => (await db.QuerySingleAsync<(string, long)>($"CHECKSUM TABLE {neighbour}")).Item2;
        var shipped = await Shape();
        Assert.Contains("ENGINE=InnoDB", shipped);
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM schema_migrations WHERE migration_id = @Id", new { Id = migrationId }));

        var before = await Neighbour();
        await db.ExecuteAsync($"DROP TABLE {table}");
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "src", "HitPan.sln"))) dir = dir.Parent;
        var sql = await File.ReadAllTextAsync(Path.Combine(dir.FullName, "src", "HitPan.API", "Migrations", "SQL", file));
        for (var pass = 0; pass < 2; pass++)
        {
            await db.ExecuteAsync(sql);
            Assert.Equal(shipped, await Shape());
        }
        Assert.Equal(before, await Neighbour());
    }

    private static Task<string> DecideClosingAsync(MySqlConnection db, World w, string action, string actor, string? reason = null)
        => Closing(db).DecideAsync(w.T, new DecideAttendanceClosingRequest { Month = Ym(LastMonth), Action = action, Reason = reason }, actor, null);

    private static async Task<string> AttendanceRowAsync(MySqlConnection db, World w, DateTime day, string status, DateTime? checkIn = null, string? source = null)
    {
        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO attendance (attendance_id, tenant_id, employee_id, work_date, check_in, status, check_out_source)
            VALUES (@Id, @T, @Emp, @Day, @In, @Status, @Source)
            """, new { Id = id, w.T, w.Emp, Day = day, In = checkIn, Status = status, Source = source });
        return id;
    }
}

/// <summary>20261230 결함 69 — DB 없이 보는 것: 문지기와 화면 글.</summary>
public sealed class AttendanceClosingGateTests
{
    [Theory(DisplayName = "권한없는_사람은_못올린다 — 근태 마감 입구 셋은 모두 근태 대리의 「수정」 권한을 본다")]
    [InlineData(nameof(HrController.GetAttendanceClosing))]
    [InlineData(nameof(HrController.SubmitAttendanceClosing))]
    [InlineData(nameof(HrController.DecideAttendanceClosing))]
    public void Doors_NeedProxyUpdate(string action)
    {
        var data = typeof(HrController).GetMethod(action)!.GetCustomAttributesData().Single(a => a.AttributeType == typeof(RequirePermissionAttribute));
        Assert.Equal(new[] { "HR_PROXY", "update" }, data.ConstructorArguments.Take(2).Select(a => (string)a.Value!));
    }

    [Fact(DisplayName = "화면 글 — 결재를 쓰는 회사는 「결재 중」, 안 쓰는 회사는 「대표님 승인 대기」. 고를 수 있는 달은 지난달부터 열두 달")]
    public void ScreenText()
    {
        Assert.Equal("결재 중", new AttendanceClosingModel { Status = "pending", InApproval = true }.StatusLabel);
        Assert.Equal("대표님 승인 대기", new AttendanceClosingModel { Status = "pending" }.StatusLabel);
        Assert.Equal(new[] { true, false, false, true },
            new[] { "open", "pending", "closed", "rejected" }.Select(s => new AttendanceClosingModel { Status = s }.CanSubmit));
        var months = AttendanceClosingModel.Months(new DateTime(2027, 1, 31));
        Assert.Equal(("202612", "2026년 12월"), months[0]);
        Assert.Equal((12, "202601"), (months.Count, months[^1].Month));
    }
}
