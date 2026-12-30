using Dapper;
using HitPan.API.Controllers;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261231 — 결재 메시지가 맞는 사람에게 가는지. 대신 올린 휴직과 위임 기간.</summary>
public sealed partial class ApprovalLinkDbTests
{
    [Theory(DisplayName = "결과 메시지 🔴 대신 올린 휴직은 올린 사람이 아니라 그 직원에게 — 결재를 쓰든 안 쓰든 같은 글")]
    [InlineData("off")]
    [InlineData("screen")]
    [InlineData("approval")]
    public async Task ResultMessage_AbsenceFiledForSomeone(string way)
    {
        await using var db = await OpenAsync(nameof(ResultMessage_AbsenceFiledForSomeone));
        if (db is null) return;
        foreach (var approve in new[] { true, false })
        {
            var w = await NewChatWorldAsync(db, way == "off" ? Array.Empty<string>() : new[] { "absence" });
            var id = await InsertDocAsync(db, w, "absence");
            var approvalId = "";
            if (way != "off")
            {
                // 다른 직원이 관리자로서 대신 올린다.
                await ApprovalTriggerHelper.TryCreateApprovalAsync(db, "absence", id, "", "직원 휴직", 0m, w.T, w.Other, "다른직원", default);
                approvalId = await ApprovalIdAsync(db, w, "absence", id);
            }

            if (way == "approval")
                Assert.IsType<OkObjectResult>(await new ApprovalController(Approval(db), Chat(db), NullLogger<ApprovalController>.Instance) { ControllerContext = As(w, w.Owner) }
                    .ProcessOverride(approvalId, new ProcessApprovalRequest { Action = approve ? "approved" : "rejected", Comment = "일정" }, ResultNotifier(db), default));
            else
            {
                var absence = new AbsenceController(new AbsenceService(db)) { ControllerContext = As(w, w.Owner) };
                var result = approve ? await absence.Approve(id, ResultNotifier(db), default)
                    : await absence.Reject(id, new AbsenceController.RejectBody { Reason = "일정" }, ResultNotifier(db), default);
                Assert.True(result is OkResult or OkObjectResult);
            }

            Assert.Equal((w.Owner, $"\"휴직\" 가 {(approve ? "승인" : "반려")}되었습니다.", "", ""), Assert.Single(await MessagesAsync(db, w)));
            Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM chat_messages WHERE tenant_id = @T", new { w.T }));
        }
    }

    [Theory(DisplayName = "결재 요청 메시지 🔴 오늘이 위임 기간일 때만 대신 결재할 사람에게 가고, 아니면 결재자에게 간다")]
    [InlineData(-3, 3, true)]
    [InlineData(0, 0, true)]
    [InlineData(-9, -1, false)]
    [InlineData(1, 9, false)]
    [InlineData(null, null, false)]
    public async Task NextApprover_FollowsDelegatePeriod(int? from, int? to, bool toDeputy)
    {
        await using var db = await OpenAsync(nameof(NextApprover_FollowsDelegatePeriod));
        if (db is null) return;
        var w = await NewChatWorldAsync(db, "quotation");
        await db.ExecuteAsync("""
            UPDATE approval_doc_lines SET delegate_id = @Other, delegate_name = '다른직원',
                   delegate_start = CURDATE() + INTERVAL @from DAY, delegate_end = CURDATE() + INTERVAL @to DAY
             WHERE tenant_id = @T AND seq_no = 1
            """, new { w.T, w.Other, from, to });

        Assert.IsType<CreatedResult>(await new ApprovalController(Approval(db), Chat(db), NullLogger<ApprovalController>.Instance) { ControllerContext = As(w, w.Emp) }
            .CreateApproval(new CreateApprovalRequest { DocType = "quotation", RefId = Guid.NewGuid().ToString(), Title = "시험" }, default));

        var got = await db.QueryAsync<string>("""
            SELECT r.employee_id FROM chat_messages m JOIN chat_room_members r ON r.room_id = m.room_id AND r.employee_id <> m.sender_id
             WHERE m.tenant_id = @T AND m.sender_id = @Emp AND m.ref_type = 'approval'
            """, new { w.T, w.Emp });
        Assert.Equal(toDeputy ? w.Other : w.Boss, Assert.Single(got));
    }
}
