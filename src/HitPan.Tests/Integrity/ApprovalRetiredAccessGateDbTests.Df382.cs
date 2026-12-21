using System.Reflection;
using Dapper;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Microsoft.Extensions.Logging.Abstractions;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 DF-E-382 DB 게이트 (설계 §6 ⓐ ⓑ ⓒ · PL-206 · PL-247 L1) — 같은 임시 DB 틀(<see cref="ApprovalRetiredAccessGateDbTests"/>)을 쓴다.
/// DB 게이트 잡의 필터 <c>ApprovalRetiredAccessGate</c> 가 이 갈래를 그대로 집는다.
/// </summary>
/// <remarks>
/// <para><b>되돌리면 빨강</b>: ⓐ <c>TenantDeviceService</c> 새 줄 상태 식(옛 <c>(_approvalEnabled &amp;&amp; !IsLocalConsole) ? "pending"</c>)을 살리면 빨강 ·
/// ⓑ 폐기 갈래의 옛 <c>SET status = 'pending'</c> UPDATE 를 살리면 빨강 · ⓒ 거절 갈래의 옛 UPDATE 를 살리면 빨강.</para>
/// <para>ⓐ 는 승인 스위치를 <b>이 시험의 서비스 실물 안에서만</b> 켠다(R-7 — 코드 값 <c>DeviceApprovalRetirement.ApprovalEnabled</c> 손 0).</para>
/// </remarks>
public sealed partial class ApprovalRetiredAccessGateDbTests
{
    [Fact(DisplayName = "DF382-a-DB 🔴 처음 보는 지문 로그인(승인 스위치를 시험 안에서 켬) → 줄 1 · status=approved · 승인자=본인 · DeviceId 있음 · 로그인 허용")]
    public async Task DF382_A_새기기_줄은_늘_approved()
    {
        if (!Ready("DF382-a-DB")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db, _tenantA, pcLimit: 5, mobileLimit: 5);
        var staff = await InsertUserAsync(db, _tenantA, "staff_df382a", "새기기직원");
        var audit = new CountingAudit();
        var svc = NewServiceWithAudit(db, audit);
        ForceApprovalSwitchOn(svc);

        var r = await svc.RegisterOrRefreshAsync(_tenantA, staff, Pc(NewFp()), "127.0.0.1");

        Assert.True(r.allowed, $"새 기기 직원이 막혔다 — 사유: {r.reason}");
        Assert.False(string.IsNullOrEmpty(r.deviceId), "응답 DeviceId 가 비었다 — 자료관리PC 등록 길(DC-216)이 끊긴다.");
        var row = await RowAsync(db, r.deviceId!);
        Assert.Equal("approved", row.status);   // 옛 식이면 스위치 true · 터널 접속 ⇒ pending ⇒ 빨강
        Assert.Equal(staff, row.approvedBy);
        Assert.Equal(0, await db.ExecuteScalarAsync<long>(
            "SELECT COUNT(*) FROM tenant_devices WHERE tenant_id = @T AND status = 'pending'", new { T = _tenantA }));
        Assert.Equal(1, await db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM tenant_devices WHERE tenant_id = @T", new { T = _tenantA }));
    }

    [Fact(DisplayName = "DF382-b 🔴 revoked 직원 줄 로그인 → 상태 revoked 그대로 · 로그인 허용 · 감사 device_reapply_after_revoke 1 · 줄 늘지 않음")]
    public async Task DF382_B_폐기줄_상태그대로()
    {
        if (!Ready("DF382-b")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db, _tenantA, pcLimit: 5, mobileLimit: 5);
        var staff = await InsertUserAsync(db, _tenantA, "staff_df382b", "폐기직원");
        var (id, fp) = await InsertDeviceAsync(db, _tenantA, staff, "pc", "revoked");
        var audit = new CountingAudit();
        var svc = NewServiceWithAudit(db, audit);

        var r = await svc.RegisterOrRefreshAsync(_tenantA, staff, Pc(fp), "10.0.0.9");

        Assert.True(r.allowed, $"폐기 줄 직원이 막혔다 — 사유: {r.reason}");
        Assert.Equal(id, r.deviceId);
        Assert.Equal("revoked", (await RowAsync(db, id)).status);   // 옛 UPDATE 면 pending ⇒ 빨강
        Assert.Equal("10.0.0.9", await db.ExecuteScalarAsync<string>(
            "SELECT ip_address FROM tenant_devices WHERE device_id = @Id", new { Id = id }));
        Assert.Equal(1, audit.Count("device_reapply_after_revoke"));
        Assert.Equal(1, await db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM tenant_devices WHERE tenant_id = @T", new { T = _tenantA }));
    }

    [Fact(DisplayName = "DF382-c 🔴 rejected 직원 줄 로그인 → 상태 rejected 그대로 · 로그인 허용 · 감사 device_reapply 1 · 줄 늘지 않음")]
    public async Task DF382_C_거절줄_상태그대로()
    {
        if (!Ready("DF382-c")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db, _tenantA, pcLimit: 5, mobileLimit: 5);
        var staff = await InsertUserAsync(db, _tenantA, "staff_df382c", "거절직원");
        var (id, fp) = await InsertDeviceAsync(db, _tenantA, staff, "pc", "rejected");
        var audit = new CountingAudit();
        var svc = NewServiceWithAudit(db, audit);

        var r = await svc.RegisterOrRefreshAsync(_tenantA, staff, Pc(fp), "10.0.0.8");

        Assert.True(r.allowed, $"거절 줄 직원이 막혔다 — 사유: {r.reason}");
        Assert.Equal(id, r.deviceId);
        Assert.Equal("rejected", (await RowAsync(db, id)).status);   // 옛 UPDATE 면 pending ⇒ 빨강
        Assert.Equal("10.0.0.8", await db.ExecuteScalarAsync<string>(
            "SELECT ip_address FROM tenant_devices WHERE device_id = @Id", new { Id = id }));
        Assert.Equal(1, audit.Count("device_reapply"));
        Assert.Equal(1, await db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM tenant_devices WHERE tenant_id = @T", new { T = _tenantA }));
    }

    // ══ 도구 — 판정하지 않는다 ══

    private static TenantDeviceService NewServiceWithAudit(MySqlConnection db, IAuditService audit)
        => new(db, audit, null, NullLogger<TenantDeviceService>.Instance);

    /// <summary>R-7 꼴 — 승인 스위치를 이 서비스 실물 안에서만 켠다(코드 값 손 0). 필드가 없어지면 시험이 알린다.</summary>
    private static void ForceApprovalSwitchOn(TenantDeviceService svc)
    {
        var f = typeof(TenantDeviceService).GetField("_approvalEnabled", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new Xunit.Sdk.XunitException("TenantDeviceService._approvalEnabled 가 없다 — DF382-a 대조 꼴을 다시 세워라.");
        f.SetValue(svc, true);
    }

    /// <summary>감사 기록을 행동 이름별로 센다(기록 자체는 하지 않는다).</summary>
    private sealed class CountingAudit : IAuditService
    {
        private readonly List<string> _actions = new();

        public int Count(string actionType) => _actions.Count(a => a == actionType);

        public Task LogAsync(string actionType, string entityType, string? entityId = null,
            string? beforeJson = null, string? afterJson = null, string? reason = null,
            System.Data.IDbTransaction? tx = null, CancellationToken ct = default)
        {
            _actions.Add(actionType);
            return Task.CompletedTask;
        }
    }
}
