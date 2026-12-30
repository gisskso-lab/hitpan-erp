using HitPan.Application.Services;
using HitPan.Web.Models;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결함 66 — DB 없이 도는 것: 잠그는 차례, 시간 셈, 급여 창의 제안.</summary>
public sealed partial class ApprovalLinkOrderTests
{
    [Fact(DisplayName = "결함 66 업무 화면 승인 — 결재 문서 → 초과근무 → 장부 차례로 한 거래. 반려는 장부를 안 건드림")]
    public async Task OvertimeScreen_ApprovalThenOvertimeThenJournal()
    {
        var db = new ScriptDb(OvertimeRow);
        Assert.True(await new HrService(db).ApproveOvertimeAsync("R", "T", "approved", default, "BOSS", "부장"));
        db.AssertOrder("UPDATE approval_documents", "UPDATE overtime", "INSERT INTO journal_entries", "INSERT INTO journal_lines");
        Assert.All(db.Writes, w => Assert.True(w.InTx));
        Assert.Equal((1, 0), (db.Commits, db.Rollbacks));

        var no = new ScriptDb(OvertimeRow);
        Assert.True(await new HrService(no).ApproveOvertimeAsync("R", "T", "rejected", default, "BOSS", "부장"));
        Assert.DoesNotContain(no.Writes, w => w.Sql.Contains("journal", StringComparison.Ordinal));
    }

    [Theory(DisplayName = "결함 66 결재함 승인 — 마지막 단계에서만, 상태가 이번에 바뀐 때만 장부에 적음")]
    [InlineData(2, 1, 1)]
    [InlineData(1, 1, 0)]   // 중간 단계
    [InlineData(2, 0, 0)]   // 업무 화면이 먼저 승인함
    public async Task OvertimeApprovalBox_PostsOnlyWhenChanged(int seq, int changed, int entries)
    {
        var doc = Doc("overtime", seq);
        var db = new ScriptDb(
            sql => OvertimeRow(sql) ?? (sql.Contains("SELECT status FROM overtime", StringComparison.Ordinal) ? Row(("status", "approved")) : doc(sql)),
            sql => sql.Contains("UPDATE overtime", StringComparison.Ordinal) ? changed : 1);
        await Approve(db, "BOSS");
        Assert.Equal(entries, db.Writes.Count(w => w.Sql.Contains("INSERT INTO journal_entries", StringComparison.Ordinal)));
        if (entries > 0) db.AssertOrder("UPDATE approval_documents", "UPDATE overtime", "INSERT INTO journal_entries");
        Assert.Equal((1, 0), (db.Commits, db.Rollbacks));
    }

    [Theory(DisplayName = "결함 66 시간 셈 — 끝이 시작보다 빠르면 다음 날. 신청 창이 보여 주는 시간과 서버가 저장하는 시간이 같음")]
    [InlineData("22:00", "02:00", 4.0, "다음 날 02:00까지 · 4시간")]
    [InlineData("18:00", "21:00", 3.0, "21:00까지 · 3시간")]
    [InlineData("18:00", "20:30", 2.5, "20:30까지 · 2.5시간")]
    [InlineData("18:00", "00:00", 6.0, "다음 날 00:00까지 · 6시간")]
    [InlineData("21:00", "18:00", 21.0, "다음 날 18:00까지 · 21시간")]
    [InlineData("18:00", "18:00", null, "시작과 종료가 같습니다. 다시 골라 주세요.")]
    [InlineData("1.00:00", "02:00", null, null)]
    public void OvertimeHours(string start, string end, double? hours, string? text)
    {
        var (from, to) = (TimeSpan.Parse(start), TimeSpan.Parse(end));
        if (hours is null) Assert.Throws<InvalidOperationException>(() => OvertimeJournalHelper.Hours(from, to));
        else Assert.Equal(hours.Value, OvertimeJournalHelper.Hours(from, to));
        if (text is not null) Assert.Equal(text, OvertimeTimeText.Of(from, to));
    }

    [Fact(DisplayName = "결함 66 급여 창 — 넣은 초과근무는 제안에서 빠지고 줄을 지우면 다시 나옴. 다른 명세에 넣은 것은 안 나옴")]
    public void PayrollEditor_Offers()
    {
        var context = new PayrollContextModel
        {
            Overtimes = [new() { OvertimeId = "A", Hours = 3m, Amount = 30_000m }, new() { OvertimeId = "B", SlipId = "MINE" }, new() { OvertimeId = "C", SlipId = "OTHER" }]
        };
        var edit = new SavePayrollSlipModel { SlipId = "MINE" };
        Assert.Equal(new[] { "A", "B" }, context.OvertimesToAdd(edit).Select(o => o.OvertimeId));
        var line = context.Overtimes[0].ToLine();
        Assert.Equal(("payment", "초과근무수당(3시간)", 30_000m, "A"), (line.LineType, line.ItemName, line.Amount, line.OvertimeId));
        edit.Lines.Add(line);
        Assert.Equal(new[] { "B" }, context.OvertimesToAdd(edit).Select(o => o.OvertimeId));
        edit.Lines.Clear();
        Assert.Equal(new[] { "A" }, context.OvertimesToAdd(new SavePayrollSlipModel()).Select(o => o.OvertimeId));
        Assert.Equal(new[] { "볼 수 없음", "-", "30,000" }, new decimal?[] { null, 0m, 30_000m }.Select(a => new OvertimeModel { Amount = a }.AmountDisplay));
    }

    private static System.Data.DataTable? OvertimeRow(string sql)
        => sql.Contains("o.work_date AS WorkDate", StringComparison.Ordinal) ? Row(("WorkDate", Day), ("Amount", 30_000m), ("EmpName", "직원")) : null;
}
