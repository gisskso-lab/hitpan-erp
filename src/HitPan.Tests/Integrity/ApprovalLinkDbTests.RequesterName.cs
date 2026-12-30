using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Services;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결함 23 — 결재의 신청자 칸에 사람 이름이 보이는지.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Fact(DisplayName = "결함 23 경비 신청 · 경비 등록 · 급여명세서의 신청자는 사원 이름으로 적힌다")]
    public async Task RequesterName_IsWritten()
    {
        await using var db = await OpenAsync(nameof(RequesterName_IsWritten));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense", "payslip");

        var hr = await new HrService(db).CreateHrExpenseAsync(new CreateHrExpenseRequest { RequestDate = Day, Category = "식대", Description = "점심", Amount = 9_000m }, w.T, w.Emp);
        var finance = await Finance(db).CreateExpenseAsync(new CreateExpenseRequest { ExpenseDate = Day, Category = "식대", Description = "저녁", Amount = 8_000m, PaymentMethod = "personal" }, w.T, w.Other);
        Assert.Equal("직원", await WrittenNameAsync(db, w, "expense", hr));
        Assert.Equal("다른직원", await WrittenNameAsync(db, w, "expense", finance));

        var slip = await ConfirmedSlipAsync(db, w);
        var actor = await db.ExecuteScalarAsync<string>("SELECT requester_id FROM approval_documents WHERE tenant_id = @T AND ref_id = @R", new { w.T, R = slip });
        Assert.Equal(await db.ExecuteScalarAsync<string>("SELECT emp_name FROM employees WHERE employee_id = @Id", new { Id = actor }), await WrittenNameAsync(db, w, "payslip", slip));
    }

    [Fact(DisplayName = "결함 23 🔴 옛 결재 문서도 다섯 화면에서 사원 이름으로 보이고, 표에 적힌 옛 글은 그대로 둔다. 사원이 없으면 적힌 이름을 보인다")]
    public async Task RequesterName_OldDocuments()
    {
        await using var db = await OpenAsync(nameof(RequesterName_OldDocuments));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var svc = Approval(db);
        var (id, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);

        foreach (var (requester, written, seen) in new[] { (w.Emp, "경비신청자", "직원"), (w.Emp, "", "직원"), (Guid.NewGuid().ToString(), "옛사람", "옛사람") })
        {
            await db.ExecuteAsync("UPDATE approval_documents SET requester_id = @R, requester_name = @N WHERE approval_id = @A", new { R = requester, N = written, A = approvalId });
            Assert.Equal(seen, Assert.Single(await svc.GetPendingAsync(w.T, w.Boss)).RequesterName);
            Assert.Equal(seen, Assert.Single(await svc.GetSentAsync(w.T, requester)).RequesterName);
            Assert.Equal(seen, Assert.Single(await svc.GetDocumentsAsync(w.T, w.Boss, "pending", null)).RequesterName);
            Assert.Equal(seen, (await svc.GetDetailAsync(approvalId, w.T))!.Document.RequesterName);
            Assert.Equal(written, await WrittenNameAsync(db, w, "expense", id));
        }

        await db.ExecuteAsync("UPDATE approval_documents SET requester_id = @R, requester_name = '경비등록자' WHERE approval_id = @A", new { R = w.Emp, A = approvalId });
        await ProcessAsync(db, w, approvalId, w.Boss, "approved");
        Assert.Equal("직원", Assert.Single(await svc.GetCompletedAsync(w.T, w.Boss)).RequesterName);
        Assert.Equal("경비등록자", await WrittenNameAsync(db, w, "expense", id));
    }

    private static Task<string?> WrittenNameAsync(MySqlConnection db, World w, string docType, string refId)
        => db.ExecuteScalarAsync<string?>("SELECT requester_name FROM approval_documents WHERE tenant_id = @T AND doc_type = @D AND ref_id = @R", new { w.T, D = docType, R = refId });
}
