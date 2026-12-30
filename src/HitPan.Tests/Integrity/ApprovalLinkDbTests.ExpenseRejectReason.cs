using HitPan.API.Controllers;
using HitPan.Application.DTOs.Approval;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261231 — 화면을 거치지 않고 불러도 까닭 없는 경비 반려는 안 된다.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Theory(DisplayName = "경비 반려 🔴 사유가 비면 서버가 거절하고 경비도 결재도 그대로 — 직원 신청도, 경리 등록도")]
    [InlineData(null, false)]
    [InlineData("  ", false)]
    [InlineData("", true)]
    public async Task ExpenseReject_NeedsReason(string? reason, bool finance)
    {
        await using var db = await OpenAsync(nameof(ExpenseReject_NeedsReason));
        if (db is null) return;
        var w = await NewChatWorldAsync(db, "expense");
        var doc = await SubmitExpenseByAsync(db, w, w.Emp, finance);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new FinanceController(Finance(db)) { ControllerContext = As(w, w.Owner) }
            .ProcessExpense(doc.Id, new ProcessExpenseRequest { Action = "rejected", Reason = reason }, ResultNotifier(db), default));
        Assert.Equal("반려 사유를 입력해 주세요.", ex.Message);
        Assert.Equal(("pending", "pending"), (await ExpenseStatusOfAsync(db, w, doc.Id, finance), await ApprovalStatusAsync(db, doc.ApprovalId)));
        Assert.Empty(await MessagesAsync(db, w));

        await new FinanceController(Finance(db)) { ControllerContext = As(w, w.Owner) }
            .ProcessExpense(doc.Id, new ProcessExpenseRequest { Action = "rejected", Reason = "영수증 없음" }, ResultNotifier(db), default);
        Assert.Equal("rejected", await ExpenseStatusOfAsync(db, w, doc.Id, finance));
    }

    [Theory(DisplayName = "결재관리 반려 🔴 사유가 비면 서버가 거절하고 문서 · 이력 · 경비가 그대로 — 자기 차례도, 직권도. 사유를 적으면 된다")]
    [InlineData(null, false)]
    [InlineData("  ", false)]
    [InlineData("", true)]
    public async Task ApprovalReject_NeedsReason(string? reason, bool byOverride)
    {
        await using var db = await OpenAsync(nameof(ApprovalReject_NeedsReason));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var (id, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);
        Task RejectAsync(string? why) => byOverride ? OverrideAsync(db, w, approvalId, w.Owner, "rejected", why) : ProcessAsync(db, w, approvalId, w.Boss, "rejected", why);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RejectAsync(reason));
        Assert.Equal("반려 사유를 입력해 주세요.", ex.Message);
        Assert.Equal(("pending", "pending", 0), (await ApprovalStatusAsync(db, approvalId), await ExpenseStatusAsync(db, w, id), await HistoryCountAsync(db, approvalId)));

        await RejectAsync("영수증 없음");
        Assert.Equal(("rejected", "rejected"), (await ApprovalStatusAsync(db, approvalId), await ExpenseStatusAsync(db, w, id)));
    }
}
