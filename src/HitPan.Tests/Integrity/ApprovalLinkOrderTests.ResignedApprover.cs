using HitPan.Web.Models;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결함 24 — 결재자 퇴사 뒤 묻는 글과 결재 설정의 순서 경고(DB 없이 도는 화면 쪽).</summary>
public sealed partial class ApprovalLinkOrderTests
{
    [Fact(DisplayName = "결함 24 퇴사 뒤 묻는 글 — 이제 누가 마지막인지 종류를 묶어 보이고, 결재자가 아니었으면 묻지 않는다")]
    public void ResignQuestion_TellsWhoIsLast()
    {
        Assert.Null(new EmployeeResignPrecheckModel { ApprovalLineCount = 1 }.ApprovalLineQuestion);
        Assert.Null(new EmployeeResignPrecheckModel().RecallNotice);

        var precheck = new EmployeeResignPrecheckModel
        {
            ApprovalLines =
            [
                new() { DocTypeLabel = "경비", FinalApproverName = "김부장" },
                new() { DocTypeLabel = "휴가", FinalApproverName = "김부장" },
                new() { DocTypeLabel = "휴직", FinalApproverName = "이대표", FinalIsOwner = true },
                new() { DocTypeLabel = "초과근무" },
            ],
        };
        Assert.Equal("""
            결재자가 퇴사했습니다. 결재선을 변경하시겠습니까? 유지하시겠습니까?

            · 경비, 휴가 — 이제 마지막 결재자는 김부장입니다. 대표님이 아니므로, 유지하면 이 분의 결재로 끝나고 바로 반영됩니다.
            · 휴직 — 이제 마지막 결재자는 이대표입니다.
            · 초과근무 — 남은 결재자가 없습니다. 결재자를 정해야 새 문서를 결재에 올릴 수 있습니다.
            """.ReplaceLineEndings("\n"), precheck.ApprovalLineQuestion);

        var dialog = ScreenText("Settings", "EmployeeResignDialog.razor");
        Assert.Contains("AskApprovalLineAsync(DialogService, Nav, _precheck)", dialog, StringComparison.Ordinal);
        Assert.Contains("@_precheck.RecallNotice", dialog, StringComparison.Ordinal);
        Assert.Contains("nav.NavigateTo(\"/settings/approval\")", dialog, StringComparison.Ordinal);
        Assert.DoesNotContain("그 결재는 진행되지 않습니다", dialog, StringComparison.Ordinal);
        Assert.Contains("AskApprovalLineAsync(DialogService, Nav, _acceptPrecheck)", ScreenText("HR", "ResignationPanel.razor"), StringComparison.Ordinal);
    }

    [Fact(DisplayName = "결함 24 결재 설정 — 순서가 1번부터 이어지지 않으면 알리고, 저장할 때 다시 매긴다")]
    public void SettingsPage_BrokenOrder()
    {
        var lines = new List<ApprovalLineItemModel> { new() { SeqNo = 2 }, new() { SeqNo = 4 } };
        Assert.True(ApprovalLineItemModel.OrderBroken(lines));
        ApprovalLineItemModel.Renumber(lines);
        Assert.Equal(new[] { 1, 2 }, lines.Select(l => l.SeqNo));
        Assert.False(ApprovalLineItemModel.OrderBroken(lines));
        Assert.False(ApprovalLineItemModel.OrderBroken([]));

        var page = ScreenText("Settings", "ApprovalSettingsPage.razor");
        Assert.Contains("@if (ApprovalLineItemModel.OrderBroken(_lines))", page, StringComparison.Ordinal);
        Assert.Contains("ApprovalLineItemModel.Renumber(_lines);", page, StringComparison.Ordinal);
    }
}
