using HitPan.Application.DTOs.Approval;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Web.Models;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결함 26 — 반려한 까닭이 경비를 신청한 사람에게 보이는지.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Theory(DisplayName = "결함 26 🔴 반려 사유가 신청한 사람의 경비 목록에 온다 — 결재관리에서 반려해도, 회계 화면에서 반려해도")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RejectReason_ReachesRequester(bool fromApproval)
    {
        await using var db = await OpenAsync(nameof(RejectReason_ReachesRequester));
        if (db is null) return;
        var w = await NewWorldAsync(db, fromApproval ? new[] { "expense" } : Array.Empty<string>());
        const string why = "영수증이 없습니다. 다시 올려 주세요.";
        string id;
        if (fromApproval)
        {
            (id, var approvalId) = await SubmitExpenseAsync(db, w, 11_000m);
            Assert.Null((await SeenAsync()).RejectReason);
            await ProcessAsync(db, w, approvalId, w.Boss, "rejected", why);
        }
        else
        {
            id = await InsertExpenseRequestAsync(db, w, 11_000m);
            var audit = new Mock<IAuditService>();
            await new FinanceService(db, audit.Object, Mock.Of<INotificationService>()).ApproveExpenseAsync(id, w.T, "rejected", default, w.Owner, "대표", why);
            audit.Verify(a => a.LogAsync("approve", "expense", id, null, It.IsAny<string?>(), why, null, It.IsAny<CancellationToken>()), Times.Once);
        }
        Assert.Equal((id, "rejected", why), ((await SeenAsync()).RequestId, (await SeenAsync()).Status, (await SeenAsync()).RejectReason));

        // 서버 답을 화면 모델로 그대로 옮겨 본다.
        async Task<HrExpenseModel> SeenAsync()
        {
            var web = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
            var row = Assert.Single(await new HrService(db).GetHrExpensesAsync(w.T, w.Emp));
            return System.Text.Json.JsonSerializer.Deserialize<HrExpenseModel>(System.Text.Json.JsonSerializer.Serialize(row, web), web)!;
        }
    }
}
