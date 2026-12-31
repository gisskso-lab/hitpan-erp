using System.Security.Claims;
using System.Text.Json;
using Dapper;
using HitPan.API.Controllers;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.DTOs.Leave;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 사원과 이어지지 않은 대표 계정이 업무 화면에서 처리한다(20261231). 대표인지는 계정으로 보고, 사원 칸에는 계정 번호를 섞지 않는다.
/// 대표가 아닌 계정 · 꺼진 계정 · 다른 회사 계정은 앞과 똑같이 멈춘다.
/// </summary>
public sealed partial class ApprovalLinkDbTests
{
    [Theory(DisplayName = "대표 계정 🔴 사원과 안 이어져 있어도 업무 화면에서 승인 · 반려한다 — 결재를 쓰든 안 쓰든, 이력에는 계정 이름, 감사 기록에는 계정 번호")]
    [InlineData("leave")]
    [InlineData("absence")]
    [InlineData("overtime")]
    [InlineData("expense")]
    [InlineData("attendance_closing")]
    public async Task OwnerAccount_DecidesOnScreen(string docType)
    {
        await using var db = await OpenAsync(nameof(OwnerAccount_DecidesOnScreen));
        if (db is null) return;
        foreach (var useApproval in new[] { true, false })
        foreach (var approve in new[] { true, false })
        {
            var w = await NewRestWorldAsync(db, useApproval ? new[] { docType } : Array.Empty<string>());
            var account = await NewAccountAsync(db, w.T, "대표계정", owner: true);
            var id = await SendAsync(db, w, docType);

            var (done, said) = await PressOnScreenAsync(db, AsAccount(w.T, account, "대표계정"), docType, id, approve);
            Assert.True(done, $"{docType} 결재={useApproval} 승인={approve} → {said}");

            var want = !approve ? "rejected" : docType switch { "absence" => "active", "attendance_closing" => "closed", _ => "approved" };
            Assert.Equal((want, null), await DeciderAsync(db, docType, id));
            Assert.Equal(new[] { account }, await AuditUsersAsync(db, w.T, docType, id));
            if (!useApproval) continue;
            Assert.Equal((approve ? "approved" : "rejected", null, "", "대표계정"), await db.QuerySingleAsync<(string, string?, string, string)>("""
                SELECT d.status, d.updated_by, h.approver_id, h.approver_name FROM approval_documents d
                  JOIN approval_history h ON h.approval_id = d.approval_id WHERE d.tenant_id = @T AND d.ref_id = @Id
                """, new { w.T, Id = id }));
        }
    }

    [Theory(DisplayName = "대표 계정 🔴 대표가 아닌 관리자 · 꺼진 대표 · 지운 대표 · 다른 회사 대표 · 번호 없는 계정은 앞과 같이 멈추고 아무것도 안 남는다")]
    [InlineData("leave")]
    [InlineData("absence")]
    [InlineData("overtime")]
    [InlineData("expense")]
    [InlineData("attendance_closing")]
    public async Task OwnerAccount_OthersStillStop(string docType)
    {
        await using var db = await OpenAsync(nameof(OwnerAccount_OthersStillStop));
        if (db is null) return;
        // 근태 마감은 결재를 안 쓰는 회사에서도 대표만 처리한다.
        foreach (var useApproval in docType == "attendance_closing" ? new[] { true, false } : [true])
        {
            var w = await NewRestWorldAsync(db, useApproval ? new[] { docType } : Array.Empty<string>());
            var id = await SendAsync(db, w, docType);
            foreach (var (label, account) in await OutsidersAsync(db, w))
            foreach (var approve in new[] { true, false })
            {
                var (done, said) = await PressOnScreenAsync(db, AsAccount(w.T, account, label), docType, id, approve);
                Assert.False(done, $"{docType} 결재={useApproval} {label} 승인={approve} 이 됐다");
                Assert.Contains(useApproval ? ApprovalLinkHelper.InApprovalMessage(docType) : "대표님만", said, StringComparison.Ordinal);
                Assert.Equal(("pending", null), await DeciderAsync(db, docType, id));
                Assert.Empty(await AuditUsersAsync(db, w.T, docType, id));
            }
            if (useApproval)
                Assert.Equal(("pending", 0), await db.QuerySingleAsync<(string, int)>(
                    "SELECT status, (SELECT COUNT(*) FROM approval_history WHERE tenant_id = @T) FROM approval_documents WHERE tenant_id = @T", new { w.T }));
        }
    }

    [Theory(DisplayName = "대표 계정 — 목록의 처리 단추도 같은 판정이다. 대표 계정에만 보이고 다른 계정에는 안 보인다")]
    [InlineData("leave")]
    [InlineData("absence")]
    [InlineData("overtime")]
    [InlineData("expense")]
    [InlineData("attendance_closing")]
    public async Task OwnerAccount_ListButtons(string docType)
    {
        await using var db = await OpenAsync(nameof(OwnerAccount_ListButtons));
        if (db is null) return;
        var w = await NewRestWorldAsync(db, docType);
        await SendAsync(db, w, docType);
        var people = await OutsidersAsync(db, w);
        people.Add(("대표계정", await NewAccountAsync(db, w.T, "대표계정", owner: true)));
        foreach (var (label, account) in people)
            Assert.Equal((label, label == "대표계정"), (label, await CanProcessAsync(db, AsAccount(w.T, account, label), docType)));
    }

    // ── 도우미 ──────────────────────────────────────────────────────

    /// <summary>사원과 이어지지 않은 계정 하나. 모두 관리자로 로그인한다.</summary>
    private static async Task<string> NewAccountAsync(MySqlConnection db, string tenantId, string name, bool owner, bool active = true, bool deleted = false)
    {
        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO users (user_id, tenant_id, email, password_hash, user_name, role, account_type, is_parent, is_active, is_deleted, created_at, updated_at)
            VALUES (@Id, @T, @Id, 'x', @Name, 'TenantAdmin', 'tenant_admin', @Owner, @Active, @Deleted, NOW(6), NOW(6))
            """, new { Id = id, T = tenantId, Name = name, Owner = owner, Active = active, Deleted = deleted });
        return id;
    }

    private static async Task<List<(string Label, string Account)>> OutsidersAsync(MySqlConnection db, World w) =>
    [
        ("관리자", await NewAccountAsync(db, w.T, "관리자", owner: false)),
        ("꺼진 대표", await NewAccountAsync(db, w.T, "꺼진 대표", owner: true, active: false)),
        ("지운 대표", await NewAccountAsync(db, w.T, "지운 대표", owner: true, deleted: true)),
        ("다른 회사 대표", await NewAccountAsync(db, Guid.NewGuid().ToString(), "다른 회사 대표", owner: true)),
        ("번호 없는 계정", ""),
    ];

    private static ControllerContext AsAccount(string tenantId, string userId, string name)
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("account_type", "tenant_admin"), new Claim("user_id", userId), new Claim("name", name)], "test")) };
        (http.Items["TenantId"], http.Items["UserId"], http.Items["UserName"], http.Items["EmployeeId"]) = (tenantId, userId, name, null);
        return new ControllerContext { HttpContext = http };
    }

    /// <summary>직원이 올린다. 결재를 쓰는 회사면 결재 문서도 함께 생긴다.</summary>
    private static async Task<string> SendAsync(MySqlConnection db, World w, string docType)
    {
        if (docType == "attendance_closing")
        {
            await Closing(db).SubmitAsync(w.T, Ym(LastMonth), w.Emp);
            return (await Closing(db).FindIdAsync(w.T, Ym(LastMonth)))!;
        }
        var id = await InsertDocAsync(db, w, docType);
        await ApprovalTriggerHelper.TryCreateApprovalAsync(db, docType, id, "", "시험", 11_000m, w.T, w.Emp, "직원", default);
        return id;
    }

    private static HrController HrScreen(MySqlConnection db, ControllerContext ctx)
        => new(new HrService(db), Mock.Of<IPermissionService>(), NullLogger<HrController>.Instance) { ControllerContext = ctx };
    private static LeaveRequestController LeaveScreen(MySqlConnection db, ControllerContext ctx)
        => new(LeaveOf(db), Mock.Of<IPermissionService>(), NullLogger<LeaveRequestController>.Instance) { ControllerContext = ctx };
    private static AbsenceController AbsenceScreen(MySqlConnection db, ControllerContext ctx) => new(new AbsenceService(db)) { ControllerContext = ctx };

    private static async Task<(bool Done, string Said)> PressOnScreenAsync(MySqlConnection db, ControllerContext ctx, string docType, string id, bool approve)
    {
        var (notifier, action) = (ResultNotifier(db), approve ? "approved" : "rejected");
        try
        {
            var result = docType switch
            {
                "leave" => approve ? await LeaveScreen(db, ctx).Approve(id, new ApproveLeaveRequest(), notifier, default)
                    : await LeaveScreen(db, ctx).Reject(id, new ApproveLeaveRequest { RejectReason = "일정" }, notifier, default),
                "absence" => approve ? await AbsenceScreen(db, ctx).Approve(id, notifier, default)
                    : await AbsenceScreen(db, ctx).Reject(id, new AbsenceController.RejectBody { Reason = "일정" }, notifier, default),
                "overtime" => await HrScreen(db, ctx).ApproveOvertime(id, new HrController.OvertimeApproveRequest { Action = action }, notifier, default),
                "expense" => await new FinanceController(Finance(db)) { ControllerContext = ctx }
                    .ProcessExpense(id, new ProcessExpenseRequest { Action = action, Reason = approve ? null : "영수증 없음" }, notifier, default),
                _ => await HrScreen(db, ctx).DecideAttendanceClosing(
                    new DecideAttendanceClosingRequest { Month = Ym(LastMonth), Action = action, Reason = "다시" }, Closing(db), notifier, default),
            };
            return (result is OkResult or OkObjectResult, (result as ObjectResult)?.Value?.ToString() ?? "");
        }
        catch (InvalidOperationException ex) { return (false, ex.Message); }
    }

    private static async Task<bool> CanProcessAsync(MySqlConnection db, ControllerContext ctx, string docType)
    {
        var result = docType switch
        {
            "leave" => await LeaveScreen(db, ctx).GetList(null, default),
            "absence" => await AbsenceScreen(db, ctx).List(null, null, null, null, default),
            "overtime" => await HrScreen(db, ctx).GetOvertime(null, null, default),
            "expense" => await new FinanceController(Finance(db)) { ControllerContext = ctx }.GetExpenses(null, null, null, default),
            _ => await HrScreen(db, ctx).GetAttendanceClosing(Ym(LastMonth), Closing(db), default),
        };
        var json = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(result).Value);
        var row = json.ValueKind == JsonValueKind.Array ? Assert.Single(json.EnumerateArray().ToArray()) : json;
        Assert.True(row.GetProperty("InApproval").GetBoolean());
        return row.GetProperty("CanProcess").GetBoolean();
    }

    /// <summary>업무 문서의 상태와 처리한 사원.</summary>
    private static Task<(string Status, string? By)> DeciderAsync(MySqlConnection db, string docType, string id)
    {
        var (table, key, by) = docType switch
        {
            "expense" => ("hr_expense_requests", "request_id", "approved_by"),
            "attendance_closing" => ("attendance_closing", "closing_id", "decided_by"),
            _ => (SourceTable(docType).Table, SourceTable(docType).Key, "approved_by"),
        };
        return db.QuerySingleAsync<(string, string?)>($"SELECT status, {by} FROM {table} WHERE {key} = @Id", new { Id = id });
    }

    private static async Task<string?[]> AuditUsersAsync(MySqlConnection db, string tenantId, string docType, string id)
        => (await db.QueryAsync<string?>("SELECT user_id FROM audit_trail WHERE tenant_id = @T AND entity_type = @D AND entity_id = @Id", new { T = tenantId, D = docType, Id = id })).ToArray();
}
