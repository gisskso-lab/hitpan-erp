using HitPan.Web.Models;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결함 27 — 보고서 화면(DB 없이 도는 쪽). 탭을 눌러 목록이 바뀌는 모습은 실측에서 본다.</summary>
public sealed partial class ApprovalLinkOrderTests
{
    [Fact(DisplayName = "결함 27 보고서 탭을 누르면 다시 읽고, 늦게 온 답은 버리고, 못 올린 보고서는 임시 저장이라고 알린다")]
    public void WorkReportPage_ReloadsOnTab()
    {
        Assert.True(new WorkReportListModel { Status = "pending", ApprovalMissing = true }.CanEdit);
        Assert.False(new WorkReportListModel { Status = "pending" }.CanEdit);
        Assert.True(new WorkReportDetailModel { Status = "pending", ApprovalMissing = true }.CanEdit);

        var page = ScreenText("HR", "WorkReportPage.razor");
        Assert.Contains("ActivePanelIndexChanged=\"OnTabChangedAsync\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain("@bind-ActivePanelIndex", page, StringComparison.Ordinal);
        var handler = page[page.IndexOf("Task OnTabChangedAsync(int index)", StringComparison.Ordinal)..page.IndexOf("private async Task LoadAsync()", StringComparison.Ordinal)];
        Assert.Contains("await LoadAsync()", handler, StringComparison.Ordinal);
        Assert.Contains("if (_edit.Written == _openedText) _editing = false;", handler, StringComparison.Ordinal);   // 적던 글은 지우지 않는다
        Assert.Contains("if (type != CurrentType) return;", page, StringComparison.Ordinal);
        Assert.Contains("keptAsDraft ? \"임시 저장했습니다. \"", page, StringComparison.Ordinal);
        Assert.Contains("@if (context.ApprovalMissing)", page, StringComparison.Ordinal);
    }
}
