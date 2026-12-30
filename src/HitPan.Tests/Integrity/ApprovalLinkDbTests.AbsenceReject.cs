using HitPan.Application.Services;
using HitPan.Web.Models;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261231 — 휴직 화면에서 적은 반려 사유가 신청한 사람의 목록에 오는지.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Fact(DisplayName = "휴직 반려 사유 — 휴직 화면에서 적은 200자가 신청한 사람의 목록에 그대로 온다")]
    public async Task AbsenceReject_ReasonReachesRequester()
    {
        await using var db = await OpenAsync(nameof(AbsenceReject_ReasonReachesRequester));
        if (db is null) return;
        var w = await NewRestWorldAsync(db);
        var id = await InsertDocAsync(db, w, "absence");
        var why = string.Concat(Enumerable.Repeat("기간을 다시 정해 주세요", 20))[..200];
        await new AbsenceService(db).RejectAsync(w.T, w.Owner, id, why);

        var web = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        var row = Assert.Single(await new AbsenceService(db).GetListAsync(w.T, w.Emp, null, null, null, default, w.Emp));
        var seen = System.Text.Json.JsonSerializer.Deserialize<AbsenceModel>(System.Text.Json.JsonSerializer.Serialize(row, web), web)!;
        Assert.Equal(("rejected", why), (seen.Status, seen.RejectReason));
    }
}
