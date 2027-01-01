using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>경비 영수증 — 결재가 시작된 뒤의 잠금과, 영수증을 보고 바꾸는 사람.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Theory(DisplayName = "영수증 — 한 단계라도 승인되면 올리기 · 바꾸기 · 지우기를 막고, 결재를 다시 올리면 다시 열린다")]
    [InlineData("hr")]
    [InlineData("acc")]
    public async Task Receipt_LockedAfterFirstApproval(string source)
    {
        await using var db = await OpenAsync(nameof(Receipt_LockedAfterFirstApproval));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var (id, who, grant) = source == "hr"
            ? (await InsertExpenseRequestAsync(db, w, 1_000m), w.Emp, (string?)null)
            : (await InsertAccountingExpenseAsync(db, w), w.Other, "update");
        var approvalId = await SubmitAsync(db, w, "expense", id, 1_000m);
        Assert.Equal(200, await UploadAsync(db, w, who, source, id, "a.jpg", Jpg, grant));
        Assert.Equal(200, await UploadAsync(db, w, who, source, id, "b.png", Png, grant));   // 아직 아무도 승인하지 않았다

        await ProcessAsync(db, w, approvalId, w.Boss, "approved");
        await LockedAsync();

        await db.ExecuteAsync("UPDATE approval_documents SET status = 'cancelled' WHERE approval_id = @Id", new { Id = approvalId });
        await Approval(db).ResubmitAsync(approvalId, w.T, w.Emp);
        Assert.Equal(200, await UploadAsync(db, w, who, source, id, "c.jpg", Jpg, grant));
        Assert.Equal(200, await DeleteReceiptAsync(db, w, who, source, id, grant));
        Assert.Equal(200, await UploadAsync(db, w, who, source, id, "b.png", Png, grant));

        await ProcessAsync(db, w, approvalId, w.Boss, "approved");
        await LockedAsync();
        await db.ExecuteAsync("DELETE FROM expense_receipts WHERE expense_id = @Id", new { Id = id });
        Assert.Equal(400, await UploadAsync(db, w, who, source, id, "late.jpg", Jpg, grant));   // 없던 것을 뒤늦게 붙이지도 못한다
        Assert.Equal(0, await ReceiptCountAsync(db, w));

        async Task LockedAsync()
        {
            Assert.Equal(400, await UploadAsync(db, w, who, source, id, "x.jpg", Jpg, grant));
            Assert.Equal(400, await DeleteReceiptAsync(db, w, who, source, id, grant));
            Assert.Equal(200, await ViewAsync(db, w, who, source, id, grant));
            Assert.Equal("b.png", await db.ExecuteScalarAsync<string>("SELECT original_name FROM expense_receipts WHERE expense_id = @Id", new { Id = id }));
        }
    }

    [Fact(DisplayName = "영수증 — 첫 결재자가 승인하는 사이에 바꾸려 하면 승인이 끝나기를 기다렸다가 막힌다")]
    public async Task Receipt_ChangeWhileApproving()
    {
        await using var db = await OpenAsync(nameof(Receipt_ChangeWhileApproving));
        if (db is null) return;
        await using var other = await OpenAsync(nameof(Receipt_ChangeWhileApproving));
        await using var watch = await OpenAsync(nameof(Receipt_ChangeWhileApproving));
        var w = await NewWorldAsync(db, "expense");
        var (id, approvalId) = await SubmitExpenseAsync(db, w, 1_000m);
        await UploadAsync(db, w, w.Emp, "hr", id, "a.jpg", Jpg);

        await using var tx = await other!.BeginTransactionAsync();
        await other.ExecuteAsync("UPDATE approval_documents SET current_seq = current_seq + 1 WHERE approval_id = @Id", new { Id = approvalId }, tx);
        var upload = Task.Run(() => UploadAsync(db, w, w.Emp, "hr", id, "b.png", Png));
        await WaitForLockAsync(watch!, db, upload);
        await tx.CommitAsync();
        Assert.Equal(400, await upload);
        Assert.Equal("a.jpg", await db.ExecuteScalarAsync<string>("SELECT original_name FROM expense_receipts WHERE expense_id = @Id", new { Id = id }));
    }

    [Fact(DisplayName = "영수증 — 대신 결재할 수 있는 직원은 대신 결재할 수 있는 경비의 것만 보고, 바꾸지는 못한다")]
    public async Task Receipt_OverrideApprover_ViewsOnly()
    {
        await using var db = await OpenAsync(nameof(Receipt_OverrideApprover_ViewsOnly));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var (id, approvalId) = await SubmitExpenseAsync(db, w, 1_000m);
        var alone = await InsertExpenseRequestAsync(db, w, 2_000m);   // 결재에 안 올라간 경비
        foreach (var e in new[] { id, alone }) await UploadAsync(db, w, w.Emp, "hr", e, "a.jpg", Jpg);
        Assert.Equal(403, await ViewAsync(db, w, w.Other, "hr", id));

        await db.ExecuteAsync("""
            INSERT INTO user_permissions (perm_id, tenant_id, user_id, menu_code, can_view, can_create, can_update, can_delete, can_export)
            VALUES (UUID(), @T, @U, 'APPROVAL_OVERRIDE', 0, 0, 1, 0, 0)
            """, new { w.T, U = w.Other });
        Assert.Equal(200, await ViewAsync(db, w, w.Other, "hr", id));
        Assert.Equal("hr", (await Approval(db).GetDetailForViewerAsync(approvalId, w.T, w.Other))!.ReceiptSource);
        Assert.Equal(403, await ViewAsync(db, w, w.Other, "hr", alone));
        Assert.Equal(403, await UploadAsync(db, w, w.Other, "hr", id, "b.png", Png));
        Assert.Equal(403, await DeleteReceiptAsync(db, w, w.Other, "hr", id));

        // 마지막 자리는 대표만 처리하므로 결재 상세와 같이 열리지 않는다
        await ProcessAsync(db, w, approvalId, w.Boss, "approved");
        Assert.Equal(403, await ViewAsync(db, w, w.Other, "hr", id));
        Assert.Null(await Approval(db).GetDetailForViewerAsync(approvalId, w.T, w.Other));
    }

    [Fact(DisplayName = "영수증 — 회계 경비를 등록한 본인은 대기일 때 올리고 보고 바꾸고, 남의 것과 처리된 것은 못 바꾼다")]
    public async Task Receipt_AccountingRegistrant()
    {
        await using var db = await OpenAsync(nameof(Receipt_AccountingRegistrant));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        var mine = await NewAsync(w.Other);
        var others = await NewAsync(w.Boss);

        Assert.Equal(200, await UploadAsync(db, w, w.Other, "acc", mine, "a.jpg", Jpg, "create"));
        Assert.Equal(200, await UploadAsync(db, w, w.Other, "acc", mine, "b.png", Png, "create"));
        Assert.Equal(200, await ViewAsync(db, w, w.Other, "acc", mine, "create"));
        Assert.Equal(403, await UploadAsync(db, w, w.Other, "acc", others, "a.jpg", Jpg, "create"));
        Assert.Equal(403, await ViewAsync(db, w, w.Other, "acc", others, "create"));
        foreach (var who in new[] { "unknown", "" }) Assert.Equal(403, await UploadAsync(db, w, who, "acc", mine, "a.jpg", Jpg));

        await db.ExecuteAsync("UPDATE expenses SET approval_status = 'approved' WHERE expense_id = @Id", new { Id = mine });
        Assert.Equal(400, await UploadAsync(db, w, w.Other, "acc", mine, "c.jpg", Jpg, "create"));
        Assert.Equal(400, await DeleteReceiptAsync(db, w, w.Other, "acc", mine, "create"));
        Assert.Equal("b.png", await db.ExecuteScalarAsync<string>("SELECT original_name FROM expense_receipts WHERE tenant_id = @T", new { w.T }));

        Task<string> NewAsync(string who) => Finance(db).CreateExpenseAsync(
            new CreateExpenseRequest { ExpenseDate = Day, Category = "식대", Description = "점심", Amount = 1_000m }, w.T, who);
    }
}
