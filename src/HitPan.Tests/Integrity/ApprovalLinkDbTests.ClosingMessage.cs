using Dapper;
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

    [Theory(DisplayName = "근태 마감 🔴 올리는 순간 대표가 먼저 처리했으면 「결재를 쓰지 않는 회사」가 아니라 지금 상태를 말한다(연결 둘)")]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task Submit_OwnerWasFaster(bool approve, bool afterDocument)
    {
        await using var db = await OpenAsync(nameof(Submit_OwnerWasFaster));
        if (db is null) return;
        await using var second = new MySqlConnector.MySqlConnection(_fx.DbConnString());
        await second.OpenAsync();
        var w = await NewWorldAsync(db, AttendanceClosingService.DocType);
        Task<string> DecideAsync() => Closing(second).DecideAsync(w.T, new DecideAttendanceClosingRequest
        {
            Month = Ym(LastMonth), Action = approve ? "approved" : "rejected", Reason = approve ? null : "5일 기록 확인",
        }, w.Owner, "대표");

        string said;
        if (afterDocument)   // 결재 문서까지 만들어진 뒤, 답하기 전
        {
            var bell = new Mock<INotificationService>();
            bell.Setup(b => b.NotifyEmployeeAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<AppNotification>(), It.IsAny<CancellationToken>())).Returns(DecideAsync);
            said = await new AttendanceClosingService(db, bell.Object).SubmitAsync(w.T, Ym(LastMonth), w.Emp);
        }
        else   // 「올림」은 적었고 결재 문서는 아직인 때 — 결재 설정 표를 잠가 그 사이를 벌린다
        {
            await using var gate = new MySqlConnector.MySqlConnection(_fx.DbConnString());
            await gate.OpenAsync();
            await gate.ExecuteAsync("LOCK TABLES approval_settings WRITE");
            var submit = Task.Run(() => Closing(db).SubmitAsync(w.T, Ym(LastMonth), w.Emp));
            for (var i = 0; i < 100 && await second.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM attendance_closing WHERE tenant_id = @T", new { w.T }) == 0; i++) await Task.Delay(50);
            await DecideAsync();
            await gate.ExecuteAsync("UNLOCK TABLES");
            said = await submit;
        }

        var month = $"{LastMonth.Year}년 {LastMonth.Month}월";
        Assert.Equal(approve ? $"{month} 근태 마감을 올렸고, 이미 승인되어 마감되었습니다."
            : $"{month} 근태 마감을 올렸지만 이미 반려되었습니다. 사유: 5일 기록 확인", said);
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM approval_documents WHERE tenant_id = @T AND status = 'pending'", new { w.T }));
    }
}
