using HitPan.Application.DTOs.Approval;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결함 28 — 위임결재자를 비우면 기간도 비는지.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Theory(DisplayName = "결함 28 🔴 위임결재자를 비우고 저장하면 이름과 기간도 비고, 넣고 저장하면 그대로 남는다")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("boss")]
    public async Task Delegate_ClearedWithPeriod(string? kind)
    {
        await using var db = await OpenAsync(nameof(Delegate_ClearedWithPeriod));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        await GrantApprovalAsync(db, w, w.Boss);
        var request = LinesOf(w.Owner);
        var line = request.Lines[0];
        (line.DelegateId, line.DelegateName, line.DelegateStart, line.DelegateEnd) = (kind == "boss" ? w.Boss : kind, "부장", Day, Day.AddDays(3));

        await Approval(db).SaveLinesAsync(request, w.T);
        var saved = Assert.Single(await Approval(db).GetLinesAsync(w.T, "expense"));
        Assert.Equal(kind == "boss" ? (w.Boss, "부장", Day, Day.AddDays(3)) : ((string?)null, (string?)null, (DateTime?)null, (DateTime?)null),
            (saved.DelegateId, saved.DelegateName, saved.DelegateStart, saved.DelegateEnd));
    }
}
