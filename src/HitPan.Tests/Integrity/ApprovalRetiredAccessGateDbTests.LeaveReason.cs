using Dapper;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 G-9 (20261225 DC-753 · DF-E-291-⑵) — 연차 목록에서 남의 반려 사유는 대표와 「인사」 보기 권한자만 본다.
/// 20261229 결함 2 — 권한 확인. 틀은 G-7 과 같다(진짜 파이프라인 · 실물 권한 서비스와 연차 서비스 · 격리 DB).
/// </summary>
/// <remarks>
/// <b>되돌리면 빨강</b> — 조회문의 <c>CASE</c> 를 빼면 권한 0 이 · 늘 가리면 본인 · 대표 · 인사 보기가 · 줄 수가 기대와 다르면 빨강.
/// 나중에 신청 사유를 이 응답에 실어도 남의 것이 보이면 빨강.
/// </remarks>
public sealed partial class ApprovalRetiredAccessGateDbTests
{
    [Fact(DisplayName = "G-9 🔴 연차 목록 — 대표 · 권한 0 본인 · 「인사」 보기 · 사원 번호 없는 계정 · 모두 200 · 반려 사유는 대표와 인사 보기만 · 판정이 던지면 본인 것만 · 연차 달력은 인사 보기만")]
    public async Task G9_Leave_Reject_Reason()
    {
        if (!Ready("G-9")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db, _tenantA, pcLimit: 5, mobileLimit: 5);
        var owner = await NewPersonAsync(db, "g9_owner", parent: true, withEmployee: false);
        var mine = await NewPersonAsync(db, "g9_mine", parent: false, withEmployee: true);
        var other = await NewPersonAsync(db, "g9_other", parent: false, withEmployee: true);
        var hr = await NewPersonAsync(db, "g9_hr", parent: false, withEmployee: false, "HR");
        var noEmployee = await NewPersonAsync(db, "g9_noemp", parent: false, withEmployee: false);

        foreach (var (who, word) in new[] { (mine, "본인"), (other, "동료") })
        {
            await db.ExecuteAsync(@"
                INSERT INTO leave_requests (request_id, tenant_id, employee_id, start_date, end_date, reason, status, reject_reason)
                VALUES (UUID(), @T, @E, '2026-12-28', '2026-12-28', @R, 'rejected', @J)",
                new { T = _tenantA, E = who.EmployeeId, R = word + "신청사유", J = word + "반려사유" });
        }

        async Task Check(GatePerson who, int rows, bool seesMine, bool seesOther, HitPan.Application.Interfaces.IPermissionService? permission = null)
        {
            var list = await GetJsonAsync(db, who, LeaveListPath, permission);
            Assert.Equal(rows, list.GetArrayLength());   // 20261229 결함 2 — 권한 확인
            var text = AllText(list);
            Assert.True(text.Contains("본인반려사유") == seesMine, $"{who.Name} 본인 반려 사유 기대 {seesMine}");
            Assert.True(text.Contains("동료반려사유") == seesOther, $"{who.Name} 동료 반려 사유 기대 {seesOther}");
            if (!seesOther) Assert.DoesNotContain("동료신청사유", text);
        }

        await Check(owner, 2, seesMine: true, seesOther: true);
        await Check(mine, 1, seesMine: true, seesOther: false);
        await Check(hr, 2, seesMine: true, seesOther: true);
        await Check(noEmployee, 0, seesMine: false, seesOther: false);
        await Check(mine, 1, seesMine: true, seesOther: false, BrokenPermission());

        // 연차 달력(전 직원의 부여 · 사용 연차) — 「인사」 보기만
        foreach (var (who, want) in new[] { (owner, 200), (hr, 200), (mine, 403) })
        {
            var r = await PipeAsync(db, LeaveListPath + "/calendar?year=2026&month=12", who.UserId, who.AccountType, who.Sid, null,
                oldDeviceJudge: false, who.EmployeeId);
            Assert.True(r.Status == want, $"{who.Name} 연차 달력 → {r.Status} (기대 {want})");
        }
    }
}
