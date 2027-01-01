using Dapper;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>경비 목록이 「영수증을 더 못 바꾼다」를 알려 주는가. 서버가 막는 때와 같아야 한다.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Theory(DisplayName = "영수증 🔴 목록의 잠김 표시가 서버가 막는 때와 같다 — 승인 전 · 첫 승인 뒤 · 다시 올린 뒤 · 끝난 뒤, 옆 경비는 안 잠김")]
    [InlineData("hr")]
    [InlineData("acc")]
    public async Task ReceiptLocked_MatchesServer(string source)
    {
        await using var db = await OpenAsync(nameof(ReceiptLocked_MatchesServer));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        async Task<string> NewAsync() => source == "hr" ? await InsertExpenseRequestAsync(db, w, 1_000m) : await InsertAccountingExpenseAsync(db, w);
        var (who, grant) = source == "hr" ? (w.Emp, (string?)null) : (w.Other, "update");
        var (id, neighbor) = (await NewAsync(), await NewAsync());

        await SameAsync(false);
        var approvalId = await SubmitAsync(db, w, "expense", id, 1_000m);
        await SameAsync(false);
        await ProcessAsync(db, w, approvalId, w.Boss, "approved");
        await SameAsync(true);

        // 다른 회사의 결재 문서가 같은 번호를 가리켜도 섞이지 않는다
        await db.ExecuteAsync("UPDATE approval_documents SET tenant_id = 'other' WHERE approval_id = @Id", new { Id = approvalId });
        Assert.False(await LockedAsync(id));
        await db.ExecuteAsync("UPDATE approval_documents SET tenant_id = @T WHERE approval_id = @Id", new { w.T, Id = approvalId });

        await db.ExecuteAsync("UPDATE approval_documents SET status = 'cancelled' WHERE approval_id = @Id", new { Id = approvalId });
        await Approval(db).ResubmitAsync(approvalId, w.T, w.Emp);
        await SameAsync(false);

        await ProcessAsync(db, w, approvalId, w.Boss, "approved");
        await ProcessAsync(db, w, approvalId, w.Owner, "approved");
        Assert.True(await LockedAsync(id));

        async Task<bool> LockedAsync(string expense)
        {
            var inBook = (await Finance(db).GetExpensesAsync(w.T, null, null)).Single(e => e.ExpenseId == expense).ReceiptLocked;
            if (source == "hr") Assert.Equal(inBook, (await new HrService(db).GetHrExpensesAsync(w.T, w.Emp)).Single(e => e.RequestId == expense).ReceiptLocked);
            return inBook;
        }

        async Task SameAsync(bool locked)
        {
            Assert.Equal(locked, await LockedAsync(id));
            Assert.Equal(locked ? 400 : 200, await UploadAsync(db, w, who, source, id, "a.jpg", Jpg, grant));
            Assert.False(await LockedAsync(neighbor));
        }
    }

    [Fact(DisplayName = "영수증 — 막는 글이 「새로 등록」을 말한다(반려된 경비를 다시 올리는 단추가 없다)")]
    public async Task ReceiptLocked_Message()
    {
        await using var db = await OpenAsync(nameof(ReceiptLocked_Message));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var (id, approvalId) = await SubmitExpenseAsync(db, w, 1_000m);
        await ProcessAsync(db, w, approvalId, w.Boss, "approved");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new ExpenseReceiptService(db).DeleteAsync(w.T, "hr", id, new ExpenseReceiptActor(w.Emp, false, false)));
        Assert.Equal("이미 승인한 결재자가 있어 영수증을 바꿀 수 없습니다. 바꾸려면 반려를 받은 뒤 새로 등록해 주세요.", ex.Message);
    }
}
