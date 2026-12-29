using System.Data;
using HitPan.Application.DTOs.Payroll;
using HitPan.Application.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261229 결함 64 — 급여 지급 · 취소가 결재 · 월마감 · 회계장부와 한 거래로 묶이는지(DB 없이).</summary>
public sealed partial class ApprovalLinkOrderTests
{
    private static readonly DateTime Confirmed = new(2026, 11, 5, 9, 0, 0);
    private static readonly DateTime Decided = new(2026, 11, 6, 9, 0, 0);

    [Theory(DisplayName = "결함 64 지급 — 결재를 안 쓰거나 결재선이 없는 회사는 안 막히고, 쓰는 회사는 지금 명세가 승인됐을 때만")]
    [InlineData(false, 0, null, false, true)]
    [InlineData(true, 0, null, false, true)]          // 켰지만 결재선이 없는 회사
    [InlineData(false, 2, null, false, true)]         // 결재선은 있지만 꺼 둔 회사
    [InlineData(false, 0, "cancelled", true, true)]
    [InlineData(false, 0, "rejected", true, true)]    // 반려 뒤 결재를 끄고 고쳐서 다시 확정
    [InlineData(true, 2, "approved", false, true)]
    [InlineData(true, 2, null, false, false)]
    [InlineData(true, 2, "pending", false, false)]
    [InlineData(true, 2, "rejected", false, false)]
    [InlineData(true, 2, "cancelled", false, false)]
    [InlineData(true, 2, "approved", true, false)]    // 고치기 전 명세의 승인
    [InlineData(false, 0, "pending", false, false)]
    [InlineData(false, 0, "rejected", false, false)]
    public async Task PayrollPay_ByApproval(bool enabled, int lines, string? doc, bool confirmedAgain, bool paid)
    {
        var db = new ScriptDb(Payroll("confirmed", doc: doc, enabled: enabled, lines: lines,
            decided: confirmedAgain ? Confirmed.AddHours(-1) : Decided));
        var ex = await Record.ExceptionAsync(() => new PayrollService(db).MarkPaidAsync("T", "E", "S", Day));
        Assert.True(paid ? ex is null : ex is InvalidOperationException, ex?.ToString());
        Assert.Equal(paid ? (1, 0) : (0, 1), (db.Commits, db.Rollbacks));
        if (!paid) { Assert.Empty(db.Writes); return; }
        db.AssertOrder("UPDATE payroll_slips", "INSERT INTO journal_entries", "INSERT INTO journal_lines");
        Assert.All(db.Writes, w => Assert.True(w.InTx));
        Assert.Equal(3, db.Writes.Count(w => w.Sql.Contains("INSERT INTO journal_lines", StringComparison.Ordinal)));
    }

    [Fact(DisplayName = "결함 64 마감한 달 — 지급도 취소도 막히고 아무것도 안 적힘")]
    public async Task PayrollClosedMonth_NothingWritten()
    {
        var pay = new ScriptDb(Payroll("confirmed", closed: true));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new PayrollService(pay).MarkPaidAsync("T", "E", "S", Day));
        var cancel = new ScriptDb(Payroll("paid", closed: true));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new PayrollService(cancel).CancelSlipAsync("T", "E", "S"));
        foreach (var db in new[] { pay, cancel })
        {
            Assert.Empty(db.Writes);
            Assert.Equal((0, 1), (db.Commits, db.Rollbacks));
        }
    }

    [Fact(DisplayName = "결함 64 회계장부에 못 적으면 지급도 되돌아감")]
    public async Task PayrollPay_JournalFails_RollsBack()
    {
        var db = new ScriptDb(Payroll("confirmed"), sql => sql.Contains("INSERT INTO journal_lines", StringComparison.Ordinal)
            ? throw new InvalidOperationException("장부 실패") : 1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new PayrollService(db).MarkPaidAsync("T", "E", "S", Day));
        db.AssertOrder("UPDATE payroll_slips", "INSERT INTO journal_lines");
        Assert.Equal((0, 1), (db.Commits, db.Rollbacks));
    }

    [Theory(DisplayName = "결함 64 취소 — 결재 → 명세 → 장부 차례. 지급한 것만 반대 기록과 자기 번호를 남기고, 이미 취소한 것 · 이미 되돌린 것은 거절")]
    [InlineData("draft", true, false, true, 0)]
    [InlineData("confirmed", true, false, true, 0)]
    [InlineData("paid", true, false, true, 3)]
    [InlineData("paid", false, false, true, 0)]       // 회계 기록이 없던 옛 지급분
    [InlineData("paid", true, true, false, 0)]
    [InlineData("cancelled", true, false, false, 0)]
    [InlineData("", true, false, false, 0)]           // 없는 명세
    public async Task PayrollCancel_ByStatus(string status, bool hasEntry, bool alreadyReversed, bool saved, int reversedLines)
    {
        var db = new ScriptDb(Payroll(status, doc: "approved", hasEntry: hasEntry, reversed: alreadyReversed));
        string? notice = null;
        var ex = await Record.ExceptionAsync(async () => notice = await new PayrollService(db).CancelSlipAsync("T", "E", "S"));
        Assert.True(saved ? ex is null : ex is InvalidOperationException, ex?.ToString());
        Assert.Equal(saved ? (1, 0) : (0, 1), (db.Commits, db.Rollbacks));
        if (!saved) return;

        db.AssertOrder("UPDATE approval_documents", "UPDATE payroll_slips");
        Assert.Equal(status == "paid" ? 1 : 0, Assert.Single(db.Writes, w => w.Sql.Contains("void_key", StringComparison.Ordinal)).Ps["Paid"]);
        Assert.Equal(status == "paid" && !hasEntry, notice is not null);

        var lines = db.Writes.Where(w => w.Sql.Contains("INSERT INTO journal_lines", StringComparison.Ordinal)).ToList();
        Assert.Equal(reversedLines, lines.Count);
        if (reversedLines == 0) return;
        db.AssertOrder("UPDATE approval_documents", "UPDATE payroll_slips", "INSERT INTO journal_entries");
        Assert.Equal(new[] { "80100:0:3100000", "25400:280000:0", "10300:2820000:0" },
            lines.Select(l => $"{l.Ps["AccountCode"]}:{l.Ps["Debit"]:0}:{l.Ps["Credit"]:0}"));
        var entry = db.Writes.Single(w => w.Sql.Contains("INSERT INTO journal_entries", StringComparison.Ordinal)).Ps;
        Assert.Equal(("payroll_cancel", "S", Day), (entry["SourceType"], entry["SourceId"], entry["EntryDate"]));
    }

    [Theory(DisplayName = "결함 64 저장 — 지급했다가 취소한 명세와 결재가 살아 있는 확정 명세는 못 고치고, 반려됐거나 결재가 안 올라간 확정 명세는 고칠 수 있음")]
    [InlineData("draft", "", null, true, true)]
    [InlineData("cancelled", "", null, true, true)]
    [InlineData("cancelled", "S", null, true, false)]
    [InlineData("confirmed", "", "pending", true, false)]
    [InlineData("confirmed", "", "approved", true, false)]
    [InlineData("confirmed", "", "rejected", true, true)]
    [InlineData("confirmed", "", null, true, true)]
    [InlineData("confirmed", "", null, false, false)] // 결재를 안 쓰는 회사의 확정은 전처럼 못 고친다
    [InlineData("paid", "", "approved", true, false)]
    public async Task PayrollSave_ByState(string status, string voidKey, string? doc, bool inUse, bool saved)
    {
        var db = new ScriptDb(Payroll(status, doc: doc, enabled: inUse, lines: inUse ? 2 : 0, voidKey: voidKey));
        var ex = await Record.ExceptionAsync(() => new PayrollService(db).SaveSlipAsync("T", "E", PayrollRequest("S")));
        Assert.True(saved ? ex is null : ex is InvalidOperationException, ex?.ToString());
        Assert.Equal(saved ? (1, 0) : (0, 1), (db.Commits, db.Rollbacks));
        if (!saved) Assert.Empty(db.Writes);
    }

    [Fact(DisplayName = "결함 64 다시 확정 — 남아 있던 옛 결재를 먼저 닫음")]
    public async Task PayrollConfirm_ClosesOldApprovalFirst()
    {
        var db = new ScriptDb(Payroll("draft", doc: "approved"));
        await new PayrollService(db).ConfirmSlipAsync("T", "E", "S");
        db.AssertOrder("UPDATE approval_documents", "UPDATE payroll_slips");
        Assert.All(db.Writes.Take(2), w => Assert.True(w.InTx));
    }

    [Fact(DisplayName = "결함 68 취소한 명세를 되살려 저장 — 머리 · 옛 줄 지우기 · 새 줄이 한 거래, 합계 = 줄, 활동 기록은 「되살림」")]
    public async Task PayrollRevive_RewritesLines()
    {
        var audit = new Moq.Mock<HitPan.Application.Interfaces.IAuditService>();
        var db = new ScriptDb(sql => sql.Contains("SELECT slip_id FROM payroll_slips", StringComparison.Ordinal)
            ? Row(("id", "OLD")) : Payroll("cancelled")(sql));
        Assert.Equal("OLD", await new PayrollService(db, audit.Object).SaveSlipAsync("T", "E", PayrollRequest(null)));

        db.AssertOrder("UPDATE payroll_slips", "DELETE FROM payroll_slip_lines", "INSERT INTO payroll_slip_lines");
        Assert.All(db.Writes, w => Assert.True(w.InTx && (string?)w.Ps["SlipId"] == "OLD"));
        Assert.DoesNotContain(db.Writes, w => w.Sql.Contains("INSERT INTO payroll_slips", StringComparison.Ordinal));
        decimal Sum(string type) => db.Writes.Where(w => w.Ps.TryGetValue("LineType", out var t) && (string?)t == type).Sum(w => (decimal)w.Ps["Amount"]!);
        var head = db.Writes[0].Ps;
        Assert.Equal((3_100_000m, 280_000m, 2_820_000m), ((decimal)head["TotalPayment"]!, (decimal)head["TotalDeduct"]!, (decimal)head["NetPayment"]!));
        Assert.Equal((3_100_000m, 280_000m), (Sum("payment"), Sum("deduct")));
        Assert.Equal((1, 0), (db.Commits, db.Rollbacks));
        Assert.Equal("revive", Assert.Single(audit.Invocations).Arguments[0]);
    }

    // ── 도우미 ──────────────────────────────────────────────────────

    private static SavePayrollSlipRequest PayrollRequest(string? slipId) => new()
    {
        SlipId = slipId, EmployeeId = "E", PayYear = 2026, PayMonth = 11,
        Lines =
        [
            new() { LineType = "payment", ItemName = "기본급", Amount = 3_100_000m },
            new() { LineType = "deduct", ItemName = "소득세", Amount = 280_000m },
        ]
    };

    /// <summary>급여 명세 하나(310만 / 공제 28만)가 있는 회사. <paramref name="status"/> 가 비면 명세가 없다.</summary>
    private static Func<string, DataTable?> Payroll(string status, string? doc = null, bool enabled = false, int lines = 0,
        DateTime? decided = null, bool closed = false, bool hasEntry = true, bool reversed = false, string voidKey = "") => sql =>
    {
        bool Has(string s) => sql.Contains(s, StringComparison.Ordinal);
        if (Has("SELECT is_enabled FROM approval_settings")) return Row(("e", enabled));
        if (Has("COUNT(*) FROM approval_doc_lines")) return Row(("n", lines));
        if (Has("completed_at AS DecidedAt")) return doc is null ? null : Row(("Status", doc), ("DecidedAt", decided ?? Decided));
        if (Has("SELECT status FROM approval_documents")) return doc is null ? null : Row(("status", doc));
        if (Has("void_key AS VoidKey"))
            return status.Length == 0 ? null : Row(("Status", status), ("VoidKey", voidKey), ("PayDate", Day), ("ConfirmedAt", Confirmed));
        if (Has("FROM monthly_closing")) return closed ? Row(("status", "closed")) : null;
        if (Has("s.total_payment, s.total_deduct"))
            return Row(("total_payment", 3_100_000m), ("total_deduct", 280_000m), ("pay_year", 2026), ("pay_month", 11), ("emp_name", "직원"));
        if (Has("SELECT entry_date FROM journal_entries")) return hasEntry ? Row(("d", Day)) : null;
        if (Has("SELECT entry_id FROM journal_entries"))
            return (ScriptDb.Source == "payroll_cancel" ? reversed : hasEntry) ? Row(("id", "JE")) : null;
        if (Has("account_code AS AccountCode"))
        {
            var t = Row(("AccountCode", "80100"), ("Debit", 3_100_000m), ("Credit", 0m), ("PartnerId", ""), ("Memo", "급여"));
            t.Rows.Add("25400", 0m, 280_000m, "", "원천징수 예수금");
            t.Rows.Add("10300", 0m, 2_820_000m, "", "급여 지급");
            return t;
        }
        if (Has("COUNT(*) FROM employees")) return Row(("n", 1));
        if (Has("COUNT(*) FROM payroll_slips")) return Row(("n", 0));
        return null;
    };
}
