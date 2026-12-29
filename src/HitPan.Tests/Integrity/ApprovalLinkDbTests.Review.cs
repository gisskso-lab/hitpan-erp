using Dapper;
using HitPan.Application.DTOs.Approval;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>내부 검증 지적과 CTO 판정 반영분(결함 17 · 18 · 20 · 21 · 25). 이름에 「지킴」이 있는 것은 고치기 전에도 되던 일을 지킨다.</summary>
public sealed partial class ApprovalLinkDbTests
{
    // ── 결함 17 이미 승인된 옛 경비 ─────────────────────────────────

    [Theory(DisplayName = "결함 17 회계 화면에서 이미 승인된 옛 경비 — 그 달이 마감이어도 결재가 닫히고 새 분개는 0")]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task AlreadyApprovedExpense_ClosedMonth_ApprovalCloses(bool financeTable, bool byOverride)
    {
        await using var db = await OpenAsync(nameof(AlreadyApprovedExpense_ClosedMonth_ApprovalCloses));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        string id, approvalId;
        if (financeTable)
        {
            id = Guid.NewGuid().ToString();
            await db.ExecuteAsync("""
                INSERT INTO expenses (expense_id, tenant_id, expense_date, employee_id, category, description, amount, approval_status)
                VALUES (@Id, @T, @Day, @E, '식대', '점심', 11000, 'pending')
                """, new { Id = id, w.T, Day, E = w.Emp });
            approvalId = await SubmitAsync(db, w, "expense", id, 11_000m);
        }
        else (id, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);

        // 예전 회계 화면이 하던 일: 경비만 승인으로 바꾸고 결재 문서는 대기로 남긴다.
        await db.ExecuteAsync(financeTable
            ? "UPDATE expenses SET approval_status = 'approved' WHERE expense_id = @Id"
            : "UPDATE hr_expense_requests SET status = 'approved' WHERE request_id = @Id", new { Id = id });
        await CloseMonthAsync(db, w);

        if (byOverride)
            await OverrideAsync(db, w, approvalId, w.Owner, "approved");
        else
        {
            await ProcessAsync(db, w, approvalId, w.Boss, "approved");
            await ProcessAsync(db, w, approvalId, w.Owner, "approved");
        }
        Assert.Equal("approved", await ApprovalStatusAsync(db, approvalId));
        Assert.Equal(2, await HistoryCountAsync(db, approvalId));
        Assert.Equal(0, await JournalCountAsync(db, w, id));
    }

    // ── 도우미 ──────────────────────────────────────────────────────

    private static Task CloseMonthAsync(MySqlConnection db, World w)
        => db.ExecuteAsync("INSERT INTO monthly_closing (closing_id, tenant_id, `year_month`, status) VALUES (UUID(), @T, '202611', 'closed')", new { w.T });
}
