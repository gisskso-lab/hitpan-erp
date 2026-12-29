using System.Text.Json;
using Dapper;
using HitPan.Application.Interfaces;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 G-7 (20261225 DC-753 · DF-E-241-⑶) — 첫 화면 달력의 수금 · 입금 값은 권한 있는 사람에게만 간다.
/// 진짜 파이프라인(<see cref="AR13_Real_Pipeline"/> 의 틀) · 실물 권한 서비스 · 격리 DB.
/// </summary>
/// <remarks>
/// <b>되돌리면 빨강</b> — 조회문의 축 조건(<c>@CanCollection</c> · <c>@CanPayment</c>)을 빼면 권한 0 이 ·
/// 늘 0 으로 두면 대표와 권한 있는 직원이 · 연차 사유 칸을 되살리면 네 사람 모두.
/// DB 게이트 잡의 필터 <c>ApprovalRetiredAccessGate</c> 가 이 갈래를 그대로 집는다.
/// </remarks>
public sealed partial class ApprovalRetiredAccessGateDbTests
{
    private const string LeaveListPath = "/api/leave-requests";

    /// <summary>로그인 · 약관까지 마친 사람 하나. <c>EmployeeId</c> 가 있으면 토큰에 싣는다.</summary>
    private sealed record GatePerson(string Name, string UserId, string AccountType, string Sid, string? EmployeeId);

    private async Task<GatePerson> NewPersonAsync(MySqlConnection db, string login, bool parent, bool withEmployee, params string[] viewMenus)
    {
        var userId = await InsertUserAsync(db, _tenantA, login, login, parent);
        var sid = await PipeLoginAsync(db, userId);
        await AgreeTermsAsync(db, userId);
        string? employeeId = null;
        if (withEmployee)
        {
            employeeId = Guid.NewGuid().ToString();
            await db.ExecuteAsync(@"
                INSERT INTO employees (employee_id, tenant_id, user_id, emp_no, emp_name, emp_type, join_date, is_active, role, created_at, updated_at)
                VALUES (@E, @T, @U, @No, @N, 'regular', NOW(6), 1, 'User', NOW(6), NOW(6))",
                new { E = employeeId, T = _tenantA, U = userId, No = login, N = login });
        }

        foreach (var menu in viewMenus)
        {
            await db.ExecuteAsync(
                "INSERT INTO user_permissions (perm_id, tenant_id, user_id, menu_code, can_view) VALUES (UUID(), @T, @U, @M, 1)",
                new { T = _tenantA, U = userId, M = menu });
        }

        return new GatePerson(login, userId, parent ? "tenant_admin" : "tenant_user", sid, employeeId);
    }

    private async Task<JsonElement> GetJsonAsync(MySqlConnection db, GatePerson who, string path, IPermissionService? permission = null)
    {
        var r = await PipeAsync(db, path, who.UserId, who.AccountType, who.Sid, null, oldDeviceJudge: false, who.EmployeeId, permission);
        Assert.True(r.Status == 200, $"{who.Name} {path} → {r.Status} (기대 200) · 본문={r.Body}");
        return JsonDocument.Parse(r.Body).RootElement.Clone();
    }

    private static IPermissionService BrokenPermission()
    {
        var p = new Mock<IPermissionService>();
        p.Setup(s => s.HasPermissionAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("권한 표를 못 읽음(시험)"));
        return p.Object;
    }

    [Fact(DisplayName = "G-7 🔴 달력 두 주소 — 대표 · 권한 0 · 「수금」 보기만 · 「회계」 보기만 · 모두 200 · 못 보는 축은 값과 글자가 없음 · 일정은 모두 보임 · 연차 사유는 누구에게도 없음")]
    public async Task G7_Calendar_Money_Axes()
    {
        if (!Ready("G-7")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db, _tenantA, pcLimit: 5, mobileLimit: 5);
        var owner = await NewPersonAsync(db, "g7_owner", parent: true, withEmployee: false);
        var none = await NewPersonAsync(db, "g7_none", parent: false, withEmployee: true);
        var collector = await NewPersonAsync(db, "g7_collect", parent: false, withEmployee: false, "COLLECTION");
        var accountant = await NewPersonAsync(db, "g7_account", parent: false, withEmployee: false, "ACCOUNTING");

        var partner = Guid.NewGuid().ToString();
        await db.ExecuteAsync(@"
            INSERT INTO partners (partner_id, tenant_id, partner_code, partner_name, partner_type, is_active, created_at, updated_at)
            VALUES (@P, @T, 'G7', '달력수금거래처', 'customer', 1, NOW(6), NOW(6));
            INSERT INTO collections (collection_id, tenant_id, partner_id, collection_date, amount, memo)
            VALUES (UUID(), @T, @P, '2026-12-25', 7654321, '수금적요글자');
            INSERT INTO bank_transactions (bank_tx_id, tenant_id, account_no, bank_name, tx_date, tx_type, amount, partner_name_legacy, description)
            VALUES (UUID(), @T, '555-1234-9876', '시험은행', '2026-12-25', '2', 8765432, '달력출금거래처', '출금적요글자');
            INSERT INTO leave_requests (request_id, tenant_id, employee_id, start_date, end_date, reason, status)
            VALUES (UUID(), @T, @E, '2026-12-25', '2026-12-25', '연차사유글자', 'approved');
            INSERT INTO schedules (schedule_id, tenant_id, title, start_at)
            VALUES (UUID(), @T, '일정제목글자', '2026-12-25 10:00:00')",
            new { P = partner, T = _tenantA, E = none.EmployeeId });

        const string month = BusinessPath + "?year=2026&month=12";
        const string day = "/api/dashboard/day-detail?date=2026-12-25";
        string[] collectionWords = { "달력수금거래처", "7654321", "수금적요글자" };
        string[] paymentWords = { "달력출금거래처", "8765432", "555-1234-9876", "시험은행", "출금적요글자" };

        async Task Check(GatePerson who, bool collection, bool payment, int leave, IPermissionService? permission = null)
        {
            var label = who.Name + (permission is null ? "" : " · 판정이 던짐");
            var m = await GetJsonAsync(db, who, month, permission);
            var d25 = m.GetProperty("days").EnumerateArray().Single(x => x.GetProperty("day").GetInt32() == 25);
            Assert.Equal(collection, m.GetProperty("collectionVisible").GetBoolean());
            Assert.Equal(payment, m.GetProperty("paymentVisible").GetBoolean());
            Assert.Equal(collection ? 1 : 0, d25.GetProperty("collection").GetInt32());
            Assert.Equal(collection ? 7654321m : 0m, d25.GetProperty("collectionAmount").GetDecimal());
            Assert.Equal(payment ? 1 : 0, d25.GetProperty("payment").GetInt32());
            Assert.Equal(payment ? 8765432m : 0m, d25.GetProperty("paymentAmount").GetDecimal());
            Assert.Equal(leave, d25.GetProperty("leave").GetInt32());   // 20261229 결함 2 — 권한 확인
            Assert.Equal(1, d25.GetProperty("issue").GetInt32());
            Assert.Equal(collection ? 1 : 0, m.GetProperty("totals").GetProperty("collection").GetInt32());
            Assert.Equal(payment ? 1 : 0, m.GetProperty("totals").GetProperty("payment").GetInt32());

            var d = await GetJsonAsync(db, who, day, permission);
            Assert.Equal(collection, d.GetProperty("collectionVisible").GetBoolean());
            Assert.Equal(payment, d.GetProperty("paymentVisible").GetBoolean());
            Assert.Equal(collection ? 1 : 0, d.GetProperty("collections").GetArrayLength());
            Assert.Equal(payment ? 1 : 0, d.GetProperty("payments").GetArrayLength());
            Assert.Equal(leave, d.GetProperty("leaves").GetArrayLength());
            Assert.Equal(1, d.GetProperty("issues").GetArrayLength());

            // 글자 견줌은 JSON 이스케이프(\uXXXX)를 푼 값으로 한다 — 원문 본문에서 한글을 찾으면 늘 「없음」이라 거짓 초록이 된다
            var text = AllText(d);
            foreach (var w in collectionWords) Assert.True(text.Contains(w) == collection, $"{label} 날짜 상세 수금 글자 「{w}」 기대 {collection}");
            foreach (var w in paymentWords) Assert.True(text.Contains(w) == payment, $"{label} 날짜 상세 입금 글자 「{w}」 기대 {payment}");
            Assert.Contains("일정제목글자", text);
            Assert.DoesNotContain("연차사유글자", text);
        }

        await Check(owner, collection: true, payment: true, leave: 1);
        await Check(none, collection: false, payment: false, leave: 1);
        await Check(collector, collection: true, payment: false, leave: 0);
        await Check(accountant, collection: false, payment: true, leave: 0);
        await Check(collector, collection: false, payment: false, leave: 0, BrokenPermission());   // 판정이 던지면 닫고 200
    }

    /// <summary>응답의 모든 값을 이스케이프를 푼 글로 잇는다.</summary>
    private static string AllText(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object => string.Join("|", e.EnumerateObject().Select(p => AllText(p.Value))),
        JsonValueKind.Array => string.Join("|", e.EnumerateArray().Select(AllText)),
        _ => e.ToString()
    };
}
