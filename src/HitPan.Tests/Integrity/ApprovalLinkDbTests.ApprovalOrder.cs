using Dapper;
using HitPan.Application.DTOs.WorkReport;
using HitPan.Application.Services;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>경비 결재 순서 — 결재가 진행 중인 문서는 결재선 마지막 사람이 결재한 뒤에만 반영된다. 결재가 없는 경비는 앞과 같다.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Theory(DisplayName = "경비 결재 순서 — 결재 중인 경비는 회계 화면에서 직원이 승인 · 반려할 수 없고 아무것도 안 바뀐다")]
    [InlineData(false, "approved")]
    [InlineData(false, "rejected")]
    [InlineData(true, "approved")]
    [InlineData(true, "rejected")]
    public async Task ExpenseInApproval_StaffRefused(bool finance, string action)
    {
        await using var db = await OpenAsync(nameof(ExpenseInApproval_StaffRefused));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var doc = await SubmitExpenseByAsync(db, w, w.Emp, finance);

        // 결재와 상관없는 직원 · 1단계 결재자 · 사원과 이어지지 않은 계정
        foreach (var actor in new[] { w.Other, w.Boss, null })
            await RefusedAsync(actor, history: 0);
        // 1단계가 끝난 뒤에도 마찬가지다
        await ProcessAsync(db, w, doc.ApprovalId, w.Boss, "approved");
        await RefusedAsync(w.Other, history: 1);

        async Task RefusedAsync(string? actor, int history)
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => Finance(db).ApproveExpenseAsync(doc.Id, w.T, action, default, actor, "직원", "까닭"));
            Assert.Equal("결재가 진행 중인 경비입니다. 결재관리에서 결재선대로 처리해 주세요.", ex.Message);
            Assert.Equal("pending", await ExpenseStatusOfAsync(db, w, doc.Id, finance));
            Assert.Equal("pending", await ApprovalStatusAsync(db, doc.ApprovalId));
            Assert.Equal(history, await HistoryCountAsync(db, doc.ApprovalId));
            Assert.Equal(0, await JournalCountAsync(db, w, doc.Id));
        }
    }

    [Theory(DisplayName = "경비 결재 순서 — 결재 중인 경비를 대표가 회계 화면에서 처리하면 결재도 닫힌다")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExpenseInApproval_OwnerHandles(bool finance)
    {
        await using var db = await OpenAsync(nameof(ExpenseInApproval_OwnerHandles));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");

        var yes = await SubmitExpenseByAsync(db, w, w.Emp, finance);
        await Finance(db).ApproveExpenseAsync(yes.Id, w.T, "approved", default, w.Owner, "대표");
        await AssertApprovedAsync(db, w, yes, finance);
        Assert.Equal(1, await HistoryCountAsync(db, yes.ApprovalId));

        var no = await SubmitExpenseByAsync(db, w, w.Emp, finance);
        await Finance(db).ApproveExpenseAsync(no.Id, w.T, "rejected", default, w.Owner, "대표", "영수증 없음");
        Assert.Equal("rejected", await ExpenseStatusOfAsync(db, w, no.Id, finance));
        Assert.Equal("rejected", await ApprovalStatusAsync(db, no.ApprovalId));
        Assert.Equal(0, await JournalCountAsync(db, w, no.Id));
    }

    [Theory(DisplayName = "경비 결재 순서 — 장부에는 결재선 마지막 사람이 결재한 뒤에만 한 묶음. 마지막이 대표가 아니어도(전결) 같다")]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ExpenseLine_LastApproverPosts(bool finance, bool ownerIsLast)
    {
        await using var db = await OpenAsync(nameof(ExpenseLine_LastApproverPosts));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var last = ownerIsLast ? w.Owner : w.Other;
        await db.ExecuteAsync("UPDATE approval_doc_lines SET approver_id = @Last WHERE tenant_id = @T AND seq_no = 2", new { w.T, Last = last });

        var doc = await SubmitExpenseByAsync(db, w, w.Emp, finance);
        await ProcessAsync(db, w, doc.ApprovalId, w.Boss, "approved");
        Assert.Equal("pending", await ExpenseStatusOfAsync(db, w, doc.Id, finance));
        Assert.Equal(0, await JournalCountAsync(db, w, doc.Id));

        await ProcessAsync(db, w, doc.ApprovalId, last, "approved");
        await AssertApprovedAsync(db, w, doc, finance);
    }

    [Theory(DisplayName = "경비 결재 순서 — 결재를 안 쓰는 회사는 「회계」 수정 직원이 바로 승인 · 반려한다(앞과 같음)")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExpenseWithoutApproval_StaffHandles(bool finance)
    {
        await using var db = await OpenAsync(nameof(ExpenseWithoutApproval_StaffHandles));
        if (db is null) return;
        var w = await NewWorldAsync(db);

        var yes = await InsertExpenseByAsync(db, w, w.Emp, finance);
        // 결재를 끈 회사는 결재 올리기를 불러도 결재 문서가 안 생긴다.
        await ApprovalTriggerHelper.TryCreateApprovalAsync(db, "expense", yes, "", "시험", 11_000m, w.T, w.Emp, "직원", default);
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM approval_documents WHERE tenant_id = @T", new { w.T }));
        await Finance(db).ApproveExpenseAsync(yes, w.T, "approved", default, w.Other, "다른직원");
        Assert.Equal("approved", await ExpenseStatusOfAsync(db, w, yes, finance));
        Assert.Equal(1, await JournalCountAsync(db, w, yes));

        var no = await InsertExpenseByAsync(db, w, w.Emp, finance);
        await Finance(db).ApproveExpenseAsync(no, w.T, "rejected", default, w.Other, "다른직원", "잘못 올림");
        Assert.Equal("rejected", await ExpenseStatusOfAsync(db, w, no, finance));
        Assert.Equal(0, await JournalCountAsync(db, w, no));
    }

    [Theory(DisplayName = "경비 결재 순서 — 경비 목록이 결재 중인 줄을 알려 준다")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExpenseList_TellsInApproval(bool finance)
    {
        await using var db = await OpenAsync(nameof(ExpenseList_TellsInApproval));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var plain = await InsertExpenseByAsync(db, w, w.Emp, finance);
        var doc = await SubmitExpenseByAsync(db, w, w.Emp, finance);
        Assert.Equal((false, true), (await InApprovalAsync(plain), await InApprovalAsync(doc.Id)));

        await ProcessAsync(db, w, doc.ApprovalId, w.Boss, "approved");
        Assert.True(await InApprovalAsync(doc.Id));
        await ProcessAsync(db, w, doc.ApprovalId, w.Owner, "approved");
        Assert.False(await InApprovalAsync(doc.Id));

        async Task<bool> InApprovalAsync(string id)
            => (await Finance(db).GetExpensesAsync(w.T, null, null)).Single(e => e.ExpenseId == id).InApproval;
    }

    /// <summary>업무 문서 종류 · 그 상태를 읽는 자리 · 결재를 기다리는 동안의 상태 · 마지막 결재 뒤 상태. 급여는 결재가 급여표를 안 바꾼다.</summary>
    [Theory(DisplayName = "그룹웨어 — 중간 결재로는 업무 문서가 안 바뀌고, 결재선 마지막 결재 뒤에 바뀐다. 마지막이 대표가 아니어도 같다")]
    [InlineData("leave", "leave_requests", "request_id", "pending", "approved")]
    [InlineData("absence", "employee_leave_of_absence", "absence_id", "pending", "approved|active|returned")]   // 휴직 날짜가 됐으면 휴직중 · 복직으로 적는다
    [InlineData("overtime", "overtime", "overtime_id", "pending", "approved")]
    [InlineData("resignation", "resignation_letters", "resignation_id", "pending", "approved")]
    [InlineData("payslip", "payroll_slips", "slip_id", "confirmed", "confirmed")]
    [InlineData("report_daily", "hr_reports", "report_id", "pending", "approved")]
    public async Task EveryDocType_ChangesOnlyAfterLastApprover(string docType, string table, string key, string waiting, string done)
    {
        await using var db = await OpenAsync(nameof(EveryDocType_ChangesOnlyAfterLastApprover));
        if (db is null) return;
        foreach (var ownerIsLast in new[] { true, false })
        {
            var w = await NewWorldAsync(db, docType);
            await GrantPayrollViewAsync(db, w, w.Boss);
            await GrantPayrollViewAsync(db, w, w.Other);
            var last = ownerIsLast ? w.Owner : w.Other;
            await db.ExecuteAsync("UPDATE approval_doc_lines SET approver_id = @Last WHERE tenant_id = @T AND seq_no = 2", new { w.T, Last = last });

            string id, approvalId;
            if (docType == "payslip")
            {
                approvalId = await SubmitPayslipAsync(db, w);
                id = (await db.ExecuteScalarAsync<string>("SELECT ref_id FROM approval_documents WHERE approval_id = @A", new { A = approvalId }))!;
            }
            else if (docType == "resignation") (id, approvalId) = await SubmitResignationAsync(db, w);
            else if (docType == "report_daily")
            {
                id = (await new WorkReportService(db).CreateAsync(w.T, w.Emp, "직원", new SaveWorkReportRequest { Title = "일일", Content = "내용", Submit = true })).ReportId;
                approvalId = await ApprovalIdAsync(db, w, docType, id);
            }
            else
            {
                id = docType switch
                {
                    "leave" => await InsertLeaveAsync(db, w),
                    "absence" => await InsertAbsenceAsync(db, w),
                    _ => await InsertOvertimeAsync(db, w),
                };
                approvalId = await SubmitAsync(db, w, docType, id);
            }

            await ProcessAsync(db, w, approvalId, w.Boss, "approved");
            Assert.Equal(waiting, await StatusAsync());
            Assert.Equal("pending", await ApprovalStatusAsync(db, approvalId));
            Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM journal_entries WHERE tenant_id = @T", new { w.T }));

            await ProcessAsync(db, w, approvalId, last, "approved");
            Assert.Contains(await StatusAsync(), done.Split('|'));
            Assert.Equal("approved", await ApprovalStatusAsync(db, approvalId));

            Task<string?> StatusAsync() => db.ExecuteScalarAsync<string?>($"SELECT status FROM {table} WHERE tenant_id = @T AND {key} = @Id", new { w.T, Id = id });
        }
    }
}
