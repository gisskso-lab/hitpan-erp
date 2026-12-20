using Dapper;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 2026-12-16 PL-206 DF-E-382(작5 §5 V1 · V2 · V8) — 「로그인은 기기 줄 상태를 바꾸지 않는다」 ·
/// 「새 지문 줄은 조용히 적힌다(자료관리PC 등록이 기댐)」를 실물 DB 로 잰다.
/// </summary>
/// <remarks>
/// 이름 계열 = <c>ApprovalRetiredAccessGate</c> — CI DB 게이트 잡 필터(<c>build-and-test.yml</c> :672)에 걸리게 같은 partial 에 둔다.
/// 스키마 = 출하 DDL <c>installer/hitpan_db_clean.sql</c> <c>tenant_devices</c> 판독(#13 · last_seen_at · revoked_at · revoked_reason · is_main_pc).
/// </remarks>
public sealed partial class ApprovalRetiredAccessGateDbTests
{
    /// <summary>감사 기록을 세는 가짜 — 「재신청」 감사(device_reapply*)가 0 인지 본다.</summary>
    private sealed class CountingAudit : IAuditService
    {
        public List<string> Actions { get; } = new();

        public Task LogAsync(string actionType, string entityType, string? entityId = null,
            string? beforeJson = null, string? afterJson = null, string? reason = null,
            System.Data.IDbTransaction? tx = null, CancellationToken ct = default)
        {
            Actions.Add(actionType);
            return Task.CompletedTask;
        }
    }

    private static TenantDeviceService NewCountingService(MySqlConnection db, CountingAudit audit)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["DeviceApproval:Enabled"] = "true" })
            .Build();
        return new TenantDeviceService(db, audit, config, NullLogger<TenantDeviceService>.Instance);
    }

    private static async Task<(string status, DateTime? lastSeen, DateTime? revokedAt, string? revokedReason)> StateAsync(
        MySqlConnection db, string deviceId) =>
        await db.QuerySingleAsync<(string, DateTime?, DateTime?, string?)>(
            "SELECT status, last_seen_at, revoked_at, revoked_reason FROM tenant_devices WHERE device_id = @Id",
            new { Id = deviceId });

    // ══ G-AR12 — V8 · W7 · W8: revoked · rejected 일반 기기 줄은 로그인으로 상태가 바뀌지 않는다 ══

    [Fact(DisplayName = "G-AR12 🔴 DF-E-382 W7·W8 — revoked·rejected 일반 기기 같은 지문 로그인 → 허용 · 사유 비움 · 장비넘버 · 줄 상태 그대로 · 폐기 기록 그대로 · last_seen 갱신 · 감사 device_reapply* 0 · 대조군(메인PC rejected 는 approved 로 회복 · S9)")]
    public async Task AR12_Login_Does_Not_Change_Device_Row_Status()
    {
        if (!Ready("G-AR12")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db, _tenantA, pcLimit: 5, mobileLimit: 5);
        var s1 = await InsertUserAsync(db, _tenantA, "staff_rev12", "폐기직원");
        var s2 = await InsertUserAsync(db, _tenantA, "staff_rej12", "거부직원");
        var owner = await InsertUserAsync(db, _tenantA, "owner12", "대표", parent: true);
        var (revId, revFp) = await InsertDeviceAsync(db, _tenantA, s1, "pc", "revoked");
        var (rejId, rejFp) = await InsertDeviceAsync(db, _tenantA, s2, "pc", "rejected");
        var (mainId, mainFp) = await InsertDeviceAsync(db, _tenantA, owner, "pc", "rejected");
        await db.ExecuteAsync(
            "UPDATE tenant_devices SET revoked_at = NOW(6) - INTERVAL 1 DAY, revoked_reason = '시험 폐기', last_seen_at = NOW(6) - INTERVAL 1 DAY WHERE device_id IN (@A, @B)",
            new { A = revId, B = rejId });
        await db.ExecuteAsync("UPDATE tenant_devices SET is_main_pc = 1 WHERE device_id = @Id", new { Id = mainId });
        var before = await StateAsync(db, revId);
        var audit = new CountingAudit();
        var svc = NewCountingService(db, audit);

        var rv = await svc.RegisterOrRefreshAsync(_tenantA, s1, Pc(revFp), "127.0.0.1");
        var rj = await svc.RegisterOrRefreshAsync(_tenantA, s2, Pc(rejFp), "127.0.0.1");
        var mp = await svc.RegisterOrRefreshAsync(_tenantA, owner, Pc(mainFp), "127.0.0.1");

        Assert.True(rv.allowed, $"폐기 줄 직원이 막혔다 — 사유: {rv.reason}");
        Assert.True(rj.allowed, $"거부 줄 직원이 막혔다 — 사유: {rj.reason}");
        Assert.Equal("", rv.reason);
        Assert.Equal("", rj.reason);
        Assert.Equal(revId, rv.deviceId);
        Assert.Equal(rejId, rj.deviceId);

        var rev = await StateAsync(db, revId);
        var rej = await StateAsync(db, rejId);
        // 🔴 W7 · W8 을 되돌리면 둘 다 pending 이 되어 빨강.
        Assert.True(rev.status == "revoked", $"G-AR12 로그인이 폐기 줄 상태를 {rev.status} 로 바꿨다 — W7(PL-206 DF-E-382)이 되돌려졌는지 본다.");
        Assert.True(rej.status == "rejected", $"G-AR12 로그인이 거부 줄 상태를 {rej.status} 로 바꿨다 — W8(PL-206 DF-E-382)이 되돌려졌는지 본다.");
        Assert.NotNull(rev.revokedAt);
        Assert.Equal("시험 폐기", rev.revokedReason);
        Assert.Equal("시험 폐기", rej.revokedReason);
        Assert.True(rev.lastSeen > before.lastSeen, "G-AR12 폐기 줄 last_seen_at 이 갱신되지 않았다 — 접속 기록이 빠졌다(W7).");
        Assert.True(rej.lastSeen > before.lastSeen, "G-AR12 거부 줄 last_seen_at 이 갱신되지 않았다 — 접속 기록이 빠졌다(W8).");
        Assert.DoesNotContain(audit.Actions, a => a.StartsWith("device_reapply", StringComparison.Ordinal));

        // 대조군(S9) — 메인PC rejected 줄은 그대로 approved 로 회복한다. 이 갈래를 걷으면 빨강.
        Assert.True(mp.allowed, $"메인PC 가 막혔다 — 사유: {mp.reason}");
        Assert.Equal(mainId, mp.deviceId);
        Assert.Equal("approved", (await StateAsync(db, mainId)).status);
        Assert.Contains("device_mainpc_selfrescue", audit.Actions);
        // 줄이 늘지 않았다(새 기기로 잡지 않았다)
        Assert.Equal(3, await db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM tenant_devices WHERE tenant_id = @T", new { T = _tenantA }));
    }

    // ══ G-AR13 — V1(서비스 단) · V2: 새 지문 로그인 → 조용한 줄 1 · 장비넘버 돌려줌 · 그 줄을 메인PC 등록 UPDATE 가 찾음 ══

    [Fact(DisplayName = "G-AR13 🔴 DF-E-382 S1 — 새 지문 첫 로그인 → 허용 · 장비넘버 돌려줌 · 그 장비넘버 줄 1(approved) · 메인PC 등록과 같은 조건(tenant_id ∧ device_id) UPDATE 1행 · 자료관리PC 기댐 지킴")]
    public async Task AR13_New_Fingerprint_Row_Is_Written_Silently_For_MainPc_Register()
    {
        if (!Ready("G-AR13")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db, _tenantA, pcLimit: 5, mobileLimit: 5);
        var owner = await InsertUserAsync(db, _tenantA, "owner13", "대표", parent: true);
        var svc = NewCountingService(db, new CountingAudit());
        var fp = NewFp();

        var r = await svc.RegisterOrRefreshAsync(_tenantA, owner, Pc(fp), "127.0.0.1");

        Assert.True(r.allowed, $"새 지문 대표가 막혔다 — 사유: {r.reason}");
        Assert.False(string.IsNullOrWhiteSpace(r.deviceId), "G-AR13 장비넘버를 돌려주지 않았다 — 화면 setDeviceId · 헤더 X-HitPan-Device-Id 가 비어 메인PC 등록이 깨진다(S1 · S2).");
        Assert.Equal(1, await db.ExecuteScalarAsync<long>(
            "SELECT COUNT(*) FROM tenant_devices WHERE tenant_id = @T AND device_id = @Id AND fingerprint = @Fp",
            new { T = _tenantA, Id = r.deviceId, Fp = fp }));
        // MainPcProofService :444 ~ :450 과 같은 조건 — 상태를 읽지 않고 tenant_id ∧ device_id 로 찾는다. 0행이면 등록 실패.
        var hit = await db.ExecuteAsync(
            "UPDATE tenant_devices SET last_seen_at = NOW(6) WHERE tenant_id = @T AND device_id = @Id",
            new { T = _tenantA, Id = r.deviceId });
        Assert.True(hit == 1, $"G-AR13 메인PC 등록 조건 UPDATE 가 {hit} 행 — 로그인 때 줄 쓰기(S1)가 걷혔는지 본다.");
    }
}
