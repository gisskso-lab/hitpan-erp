using Dapper;
using HitPan.Application.DTOs.WorkReport;
using HitPan.Application.Services;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>결함 18 — 반려 · 취소된 결재를 다시 올리기, 상세 창의 내용과 권한 확인.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Fact(DisplayName = "결함 18 반려된 보고서를 고쳐 다시 올리면 — 같은 결재 문서가 첫 결재자부터 다시 대기, 지난 이력은 남음")]
    public async Task RejectedReport_Resubmitted_ReopensSameApproval()
    {
        await using var db = await OpenAsync(nameof(RejectedReport_Resubmitted_ReopensSameApproval));
        if (db is null) return;
        var w = await NewWorldAsync(db, "report_daily");
        var reports = new WorkReportService(db);
        var made = await reports.CreateAsync(w.T, w.Emp, "직원", new SaveWorkReportRequest { Title = "일일", Content = "첫 내용", Submit = true });
        var approvalId = await ApprovalIdAsync(db, w, "report_daily", made.ReportId);
        await ProcessAsync(db, w, approvalId, w.Boss, "approved");
        await ProcessAsync(db, w, approvalId, w.Owner, "rejected", "다시 쓰세요");

        var again = await reports.UpdateAsync(w.T, made.ReportId, w.Emp, new SaveWorkReportRequest { Title = "일일", Content = "고친 내용", Submit = true });
        Assert.True(again.ApprovalCreated);
        Assert.Equal(approvalId, await ApprovalIdAsync(db, w, "report_daily", made.ReportId));   // 새 문서가 아니다
        var (status, seq, total, completed) = await db.QueryFirstAsync<(string, int, int, DateTime?)>(
            "SELECT status, current_seq, total_lines, completed_at FROM approval_documents WHERE approval_id = @Id", new { Id = approvalId });
        Assert.Equal(("pending", 1, 2, (DateTime?)null), (status, seq, total, completed));
        Assert.Equal(2, await HistoryCountAsync(db, approvalId));

        // 상세 창은 지난 이력을 「다시 올린 때」보다 앞선 것으로 가른다.
        var detail = await Approval(db).GetDetailForViewerAsync(approvalId, w.T, w.Boss);
        Assert.All(detail!.History, h => Assert.True(h.ActedAt < detail.Document.RequestedAt));
        Assert.Contains(detail.Contents, c => c.Name == "내용" && c.Value == "고친 내용");

        await ProcessAsync(db, w, approvalId, w.Boss, "approved");
        await ProcessAsync(db, w, approvalId, w.Owner, "approved");
        Assert.Equal("approved", await db.ExecuteScalarAsync<string>("SELECT status FROM hr_reports WHERE report_id = @Id", new { Id = made.ReportId }));
    }

    [Fact(DisplayName = "결함 18 승인된 문서와 대기 중인 문서는 다시 올려도 안 바뀐다")]
    public async Task ApprovedOrPending_NotReopened()
    {
        await using var db = await OpenAsync(nameof(ApprovedOrPending_NotReopened));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var (id, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);
        await ProcessAsync(db, w, approvalId, w.Boss, "approved");
        await SubmitAsync(db, w, "expense", id, 99m);
        Assert.Equal(2, await db.ExecuteScalarAsync<int>("SELECT current_seq FROM approval_documents WHERE approval_id = @Id", new { Id = approvalId }));

        await ProcessAsync(db, w, approvalId, w.Owner, "approved");
        await SubmitAsync(db, w, "expense", id, 99m);
        Assert.Equal("approved", await ApprovalStatusAsync(db, approvalId));
        Assert.Equal(11_000m, await db.ExecuteScalarAsync<decimal>("SELECT amount FROM approval_documents WHERE approval_id = @Id", new { Id = approvalId }));
    }

    [Fact(DisplayName = "결함 18 취소된 결재 다시 올리기 — 신청자와 대표만, 업무 문서가 대기일 때만")]
    public async Task Resubmit_OnlyCancelled_ByRequesterOrOwner()
    {
        await using var db = await OpenAsync(nameof(Resubmit_OnlyCancelled_ByRequesterOrOwner));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var (id, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Approval(db).ResubmitAsync(approvalId, w.T, w.Emp));   // 아직 대기

        Task CancelAsync() => db.ExecuteAsync("UPDATE approval_documents SET status = 'cancelled' WHERE approval_id = @Id", new { Id = approvalId });
        await CancelAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Approval(db).ResubmitAsync(approvalId, w.T, w.Boss));
        Assert.False((await Approval(db).GetDetailForViewerAsync(approvalId, w.T, w.Boss))!.CanResubmit);
        Assert.True((await Approval(db).GetDetailForViewerAsync(approvalId, w.T, w.Emp))!.CanResubmit);
        await Approval(db).ResubmitAsync(approvalId, w.T, w.Emp);
        Assert.Equal("pending", await ApprovalStatusAsync(db, approvalId));

        await CancelAsync();
        await Approval(db).ResubmitAsync(approvalId, w.T, w.Owner);
        Assert.Equal("pending", await ApprovalStatusAsync(db, approvalId));

        await CancelAsync();
        await db.ExecuteAsync("UPDATE hr_expense_requests SET status = 'approved' WHERE request_id = @Id", new { Id = id });
        await Assert.ThrowsAsync<InvalidOperationException>(() => Approval(db).ResubmitAsync(approvalId, w.T, w.Emp));
        Assert.Equal("cancelled", await ApprovalStatusAsync(db, approvalId));
    }

    [Fact(DisplayName = "결함 18 상세 창 권한 확인")]
    public async Task Detail_ViewerCheck()
    {
        await using var db = await OpenAsync(nameof(Detail_ViewerCheck));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var (_, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);
        var svc = Approval(db);

        foreach (var who in new[] { w.Emp, w.Boss, w.Owner })
            Assert.NotNull(await svc.GetDetailForViewerAsync(approvalId, w.T, who));
        Assert.Null(await svc.GetDetailForViewerAsync(approvalId, w.T, w.Other));
        Assert.Null(await svc.GetDetailForViewerAsync(approvalId, Guid.NewGuid().ToString(), w.Emp));

        Task DelegateAsync(int from, int to) => db.ExecuteAsync("""
            UPDATE approval_doc_lines SET delegate_id = @D, delegate_name = '다른직원',
                   delegate_start = CURDATE() + INTERVAL @From DAY, delegate_end = CURDATE() + INTERVAL @To DAY
             WHERE tenant_id = @T AND seq_no = 1
            """, new { D = w.Other, w.T, From = from, To = to });
        await DelegateAsync(-1, 1);
        Assert.NotNull(await svc.GetDetailForViewerAsync(approvalId, w.T, w.Other));
        await DelegateAsync(-9, -5);
        Assert.Null(await svc.GetDetailForViewerAsync(approvalId, w.T, w.Other));
    }

    [Fact(DisplayName = "결함 18 상세 창 내용 — 종류마다 결재자가 읽을 내용이 실리고, 업무 화면에서 이미 처리된 문서면 알린다")]
    public async Task Detail_ContentsByDocType()
    {
        await using var db = await OpenAsync(nameof(Detail_ContentsByDocType));
        if (db is null) return;
        var w = await NewWorldAsync(db, "leave", "absence", "overtime", "expense", "resignation", "payslip");

        async Task<string> ShowAsync(string approvalId)
            => string.Join('|', (await Approval(db).GetDetailForViewerAsync(approvalId, w.T, w.Boss))!.Contents.Select(c => $"{c.Name}={c.Value}"));

        var leave = await InsertLeaveAsync(db, w);
        Assert.Equal("기간=2026-11-10|일수=1일|사유=병원", await ShowAsync(await SubmitAsync(db, w, "leave", leave)));

        var absence = await InsertAbsenceAsync(db, w);
        Assert.Equal("기간=2026-11-10 ~ 2026-11-19|일수=10일|사유=간병", await ShowAsync(await SubmitAsync(db, w, "absence", absence)));

        var overtime = await InsertOvertimeAsync(db, w);
        Assert.Equal("날짜=2026-11-10|시각=18:00 ~ 20:30|시간=2.5시간|사유=납기", await ShowAsync(await SubmitAsync(db, w, "overtime", overtime)));

        var (_, expense) = await SubmitExpenseAsync(db, w, 11_000m);
        Assert.Equal("분류=식대|내용=점심|금액=11,000원", await ShowAsync(expense));

        var (_, resignation) = await SubmitResignationAsync(db, w);
        Assert.Equal("희망 퇴사일=2026-12-31|사유=개인 사정|인수인계 내용=거래처 목록 전달", await ShowAsync(resignation));

        var slip = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO payroll_slips (slip_id, tenant_id, employee_id, pay_year, pay_month, total_payment, total_deduct, net_payment, status)
            VALUES (@Id, @T, @E, 2026, 11, 3000000, 300000, 2700000, 'confirmed')
            """, new { Id = slip, w.T, E = w.Emp });
        var payslip = await SubmitAsync(db, w, "payslip", slip);
        Assert.Equal("급여 월=2026년 11월|지급 합계=3,000,000원|공제 합계=300,000원|실지급=2,700,000원", await ShowAsync(payslip));
        Assert.Null((await Approval(db).GetDetailForViewerAsync(payslip, w.T, w.Boss))!.Notice);

        await db.ExecuteAsync("UPDATE hr_expense_requests SET status = 'approved' WHERE tenant_id = @T", new { w.T });
        Assert.Equal("업무 화면에서 이미 승인된 문서입니다.", (await Approval(db).GetDetailForViewerAsync(expense, w.T, w.Boss))!.Notice);
    }

    private static async Task<string> InsertLeaveAsync(MySqlConnection db, World w)
    {
        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO leave_requests (request_id, tenant_id, employee_id, leave_type, leave_days, start_date, end_date, reason)
            VALUES (@Id, @T, @E, 'annual', 1, @Day, @Day, '병원')
            """, new { Id = id, w.T, E = w.Emp, Day });
        return id;
    }

    private static async Task<string> InsertAbsenceAsync(MySqlConnection db, World w)
    {
        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO employee_leave_of_absence (absence_id, tenant_id, employee_id, start_date, end_date, reason, status)
            VALUES (@Id, @T, @E, @Day, '2026-11-19', '간병', 'pending')
            """, new { Id = id, w.T, E = w.Emp, Day });
        return id;
    }

    private static async Task<string> InsertOvertimeAsync(MySqlConnection db, World w)
    {
        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO overtime (overtime_id, tenant_id, employee_id, work_date, start_time, end_time, hours, reason)
            VALUES (@Id, @T, @E, @Day, '18:00', '20:30', 2.5, '납기')
            """, new { Id = id, w.T, E = w.Emp, Day });
        return id;
    }
}
