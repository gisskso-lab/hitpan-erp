using HitPan.API.Controllers;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261231 — 근태 화면에서 근태 마감을 처리해도 올린 사람에게 결과가 한 번 가는지.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Fact(DisplayName = "근태 마감 🔴 근태 화면에서 승인 · 반려하면 올린 사람에게 메시지 한 번 — 결재를 쓰든 안 쓰든, 두 번 눌러도 하나, 본인 것은 0")]
    public async Task ResultMessage_FromClosingScreen()
    {
        await using var db = await OpenAsync(nameof(ResultMessage_FromClosingScreen));
        if (db is null) return;
        foreach (var useApproval in new[] { true, false })
        foreach (var approve in new[] { true, false })
        {
            var w = await NewChatWorldAsync(db, useApproval ? new[] { AttendanceClosingService.DocType } : Array.Empty<string>());
            await Closing(db).SubmitAsync(w.T, Ym(LastMonth), w.Emp);
            Assert.IsType<OkObjectResult>(await PressAsync(w, approve));
            Assert.IsType<BadRequestObjectResult>(await PressAsync(w, approve));

            var only = Assert.Single(await MessagesAsync(db, w));
            Assert.Equal((w.Owner, useApproval ? "approval_sent" : ""), (only.Sender, only.RefType));
            Assert.StartsWith($"\"근태 마감\" 가 {(approve ? "승인" : "반려")}되었습니다.", only.Body, StringComparison.Ordinal);
        }

        var self = await NewChatWorldAsync(db);
        await Closing(db).SubmitAsync(self.T, Ym(LastMonth), self.Owner);
        Assert.IsType<OkObjectResult>(await PressAsync(self, true));
        Assert.Equal(0, await Dapper.SqlMapper.ExecuteScalarAsync<int>(db, "SELECT COUNT(*) FROM chat_messages WHERE tenant_id = @T", new { self.T }));

        Task<IActionResult> PressAsync(World w, bool approve)
            => new HrController(new HrService(db), Mock.Of<IPermissionService>(), NullLogger<HrController>.Instance) { ControllerContext = As(w, w.Owner) }
                .DecideAttendanceClosing(new DecideAttendanceClosingRequest { Month = Ym(LastMonth), Action = approve ? "approved" : "rejected", Reason = "지각을 다시 봐 주세요" },
                    Closing(db), ResultNotifier(db), default);
    }
}
