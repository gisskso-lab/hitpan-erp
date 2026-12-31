using HitPan.Web.Models;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261231 — 보고서 창을 연 채 탭을 바꿔도 창을 열 때의 종류로 저장되는지(DB 없이 도는 쪽).</summary>
public sealed partial class ApprovalLinkOrderTests
{
    [Theory(DisplayName = "보고서 종류 🔴 저장 · 올리기에 창을 열 때의 종류와 적은 글이 그대로 실린다")]
    [InlineData(null, false)]
    [InlineData(null, true)]
    [InlineData("R", false)]
    [InlineData("R", true)]
    public void WorkReportEdit_KeepsOpenedType(string? reportId, bool submit)
    {
        var (from, to) = (new DateTime(2026, 12, 1), new DateTime(2026, 12, 5));
        foreach (var type in new[] { WorkReportTypes.Daily, WorkReportTypes.Weekly, WorkReportTypes.Monthly, WorkReportTypes.Incident, WorkReportTypes.Business })
        {
            var edit = reportId is null
                ? WorkReportEditModel.New(type)
                : WorkReportEditModel.From(new WorkReportDetailModel { ReportId = reportId, ReportType = type, Status = WorkReportStatuses.Rejected, RejectReason = "다시" });
            Assert.Equal((reportId, type, reportId is null ? null : "다시"), (edit.ReportId, edit.ReportType, edit.RejectReasonView));
            (edit.PeriodStart, edit.PeriodEnd, edit.Title, edit.Content, edit.Cause, edit.ActionPlan) = (from, to, "제목", "경위", "까닭", "다음에는");

            var sent = edit.ToSave(submit);
            var single = type is WorkReportTypes.Daily or WorkReportTypes.Incident;   // 하루짜리
            Assert.Equal((type, from, single ? from : to, "제목", "경위", "까닭", "다음에는", submit),
                (sent.ReportType, sent.PeriodStart, sent.PeriodEnd, sent.Title, sent.Content, sent.Cause, sent.ActionPlan, sent.Submit));
        }
    }

    [Fact(DisplayName = "보고서 종류 🔴 보고서 화면은 저장할 것을 창에서 만들고, 창의 칸도 창의 종류를 따른다")]
    public void WorkReportPage_UsesOpenedType()
    {
        var page = ScreenText("HR", "WorkReportPage.razor");
        Assert.Contains("ReportSvc.SaveAsync(_edit.ReportId, _edit.ToSave(submit))", page, StringComparison.Ordinal);
        Assert.Contains("WorkReportEditModel.New(CurrentType)", page, StringComparison.Ordinal);
        Assert.Contains("WorkReportEditModel.From(detail)", page, StringComparison.Ordinal);

        // 창(작성 · 수정)을 그리는 곳에서 지금 탭의 종류는 「다른 탭을 보고 있다」는 안내에만 쓴다.
        var form = page[page.IndexOf("else if (_editing)", StringComparison.Ordinal)..page.IndexOf("else if (_list.Count == 0)", StringComparison.Ordinal)];
        Assert.Equal(2, form.Split("CurrentType").Length);
        Assert.Contains("@if (_edit.ReportType != CurrentType)", form, StringComparison.Ordinal);
        Assert.Contains("@if (_edit.ReportType == WorkReportTypes.Incident)", form, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "막힌 휴직 — 휴직 목록에 안내 글이 있고, 조건은 서버가 내려준 값이다")]
    public void AbsencePage_TellsStuck()
    {
        var page = ScreenText("HR", "AbsencePage.razor");
        var at = page.IndexOf("@if (context.ApprovalMissing)", StringComparison.Ordinal);
        Assert.True(at > 0);
        Assert.Contains("결재에 올라가지 않은 휴직입니다. 대표님이 이 화면에서 승인하거나, [수정]에서 다시 올려 주세요.", page[at..(at + 500)], StringComparison.Ordinal);
    }
}
