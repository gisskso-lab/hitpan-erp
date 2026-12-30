using HitPan.Application.DTOs.Approval;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261231 — 덜 채운 결재선은 저장하지 않고 몇 번째 줄인지 알린다.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Theory(DisplayName = "결재 설정 🔴 결재자를 안 고른 줄 · 기간 없는 위임은 저장되지 않고 몇 번째 줄인지 알리며, 앞의 결재선이 그대로다")]
    [InlineData("", "", 0, "2번째 줄의 결재자를 고르지 않았습니다.")]
    [InlineData(" ", "", 0, "2번째 줄의 결재자를 고르지 않았습니다.")]
    [InlineData("owner", "boss", 0, "2번째 줄에 대신 결재할 사람은 있는데 기간이 없습니다.")]
    [InlineData("owner", "boss", 1, "2번째 줄에 대신 결재할 사람은 있는데 기간이 없습니다.")]
    [InlineData("owner", "boss", 2, "2번째 줄에 대신 결재할 사람은 있는데 기간이 없습니다.")]
    [InlineData("owner", "boss", 3, null)]
    [InlineData("owner", "", 0, null)]
    public async Task SaveLines_IncompleteLineIsRefused(string approver, string deputy, int dates, string? refusal)
    {
        await using var db = await OpenAsync(nameof(SaveLines_IncompleteLineIsRefused));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        await GrantApprovalAsync(db, w, w.Boss);
        await GrantApprovalAsync(db, w, w.Other);
        var request = LinesOf(w.Other, approver == "owner" ? w.Owner : approver);
        var line = request.Lines[1];
        (line.DelegateId, line.DelegateStart, line.DelegateEnd) = (deputy == "boss" ? w.Boss : deputy, (dates & 1) == 0 ? null : Day, (dates & 2) == 0 ? null : Day);

        var ex = await Record.ExceptionAsync(() => Approval(db).SaveLinesAsync(request, w.T));
        if (refusal is null) Assert.Null(ex);
        else Assert.StartsWith(refusal, Assert.IsType<InvalidOperationException>(ex).Message, StringComparison.Ordinal);
        Assert.Equal(new[] { (1, refusal is null ? w.Other : w.Boss), (2, w.Owner) }, await ActiveLinesAsync(db, w, "expense"));
    }
}
