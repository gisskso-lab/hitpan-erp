using Dapper;
using HitPan.Backoffice.API.Controllers;
using HitPan.Backoffice.API.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 20261223작4 §3 갈래 ㉡ L4 — 고객사 삭제 입구 상태 가드(DF-B-029-⑸ · T-22 예-4).
///
/// <para><b>글자가 아니라 동작을 잰다.</b> 실물 <see cref="TenantsAdminController"/> 의 <c>Delete</c> 를 부르고
/// 격리 시험 DB 에 행이 남았는지 · 지워졌는지를 센다.</para>
///
/// <para>약속(Q-2 확정 ㉮ 허용 목록 · CTO 가름 · DC-723 본4):
/// ① 사용 중(<c>active</c>) · 체험(<c>trial</c>) · 모르는 값 고객은 <b>아무것도 지우지 않고</b> 409 · success=false
/// ② 정지(<c>suspended</c>) · 대기(<c>pending</c>) 고객만 지워진다
/// ③ 거절 가지는 DNS 치우기를 <b>0 회</b> 부르고, 허용 가지는 1 회 부른다.</para>
///
/// <para>🔴 #29 — DNS 서비스는 <b>가짜로 주입</b>한다(부른 수만 센다). 실 Cloudflare 를 구조로 막는다 —
/// 환경 설정에 기대지 않는다(작업지시서 C-2 ①).</para>
///
/// <para>DB 자리: 기존 백오피스 게이트(<c>BackofficeCsOutboundGateTests</c>)의 격리 DB 방식 그대로 —
/// CI <c>db-gate</c> 잡(root)은 격리 DB 를 만들었다 지운다 · <c>HITPAN_BO_GATE_DB</c> 지정 시 이름에
/// test/gate 가 없으면 시험이 스스로 멈춘다(C-9) · DB 가 없으면 <see cref="DbGateEnvironment.SkipOrFailStrict"/>.</para>
/// </summary>
public sealed class BackofficeTenantDeleteGuardGateTests
{
    [Fact(DisplayName = "G-L4-1 사용 중 · 체험 · 모르는 상태는 지우지 않고 409 · 정지 · 대기만 지워진다 · DNS 는 허용 가지에서만")]
    public async Task G_L4_1_삭제는_정지_대기만()
    {
        const string gate = "G-L4-1 고객사 삭제 상태 가드";
        await using var env = await GuardGateDb.TryCreateAsync(gate, "hitpan_bo_l4_delete_gate");
        if (env is null) return;

        // ── ㉡-2 #13 — 시험 DB 스키마 확인(값 0 · 칸 이름 · 꼴 · 개수만) ──
        await using (var db = await env.OpenAsync())
        {
            var cols = (await db.QueryAsync<DescribeRow>("DESCRIBE tenants")).ToList();
            var status = cols.SingleOrDefault(c => c.Field == "status");
            Assert.True(status is not null, $"{gate} tenants.status 칸이 없다 — 가드가 읽을 칸이 사라졌다.");
            Console.Out.WriteLine($"[{gate}] DESCRIBE tenants · 칸 {cols.Count}개 · status = {status!.Type} · Null={status.Null} · Default={status.Default}");
            var trialCount = await db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM tenants WHERE status = 'trial'");
            Console.Out.WriteLine($"[{gate}] 시험 DB trial 행 개수(심기 전) = {trialCount}");
        }

        var ids = new List<string>();
        try
        {
            var active = await env.SeedTenantAsync("L4GACT", "active"); ids.Add(active);
            var trial = await env.SeedTenantAsync("L4GTRL", "trial"); ids.Add(trial);
            var unknown = await env.SeedTenantAsync("L4GUNK", "l4_unknown"); ids.Add(unknown);
            var suspended = await env.SeedTenantAsync("L4GSUS", "suspended"); ids.Add(suspended);
            var pending = await env.SeedTenantAsync("L4GPND", "pending"); ids.Add(pending);

            // ② 고칠 것(검증팀 [4]) — 설계 §7 L4-1 「자식 행 · 신청서 · 결제까지 그대로」를 재려면 자식 행을 심어야 한다.
            //   표 목록 = TenantsAdminController.Delete 가 지우는 표 그대로(tenant_devices · tenant_etax_settings ·
            //   tenant_rewards · serial_verify_attempts · tenant_payments · landing_signups). 칸 = 출하 DDL(#13).
            foreach (var (id, code) in new[] { (active, "L4GACT"), (trial, "L4GTRL"), (unknown, "L4GUNK"), (suspended, "L4GSUS"), (pending, "L4GPND") })
                await env.SeedChildrenAsync(id, code);

            var dns = new CountingDns();
            var ctl = new TenantsAdminController(
                env.Config(), NullLogger<TenantsAdminController>.Instance, new NoopWebhook(), dns);

            // ① 거절 가지 — 409 · success=false · 행 남음 · DNS 0 회
            foreach (var (id, label) in new[] { (active, "사용 중(active)"), (trial, "체험(trial)"), (unknown, "모르는 값") })
            {
                var before = dns.RevokeCalls;
                var childBefore = await env.CountChildrenAsync(id);
                foreach (var (table, n) in childBefore)
                    Assert.True(n > 0, $"{gate} {label} 자식 표 {table} 에 심은 행이 없다 — 시험이 비어 거짓 초록이 된다.");
                var res = await ctl.Delete(id, default);
                Assert.True(StatusOf(res) == 409, $"{gate} {label} 고객 삭제가 409 가 아니다. {Describe(res)}");
                Assert.False(Field<bool>(ValueOf(res), "success"), $"{gate} {label} 거절인데 success=true.");
                Assert.True(await env.TenantExistsAsync(id), $"{gate} {label} 고객 행이 지워졌다 — 거절 가지에서 DELETE 가 돌았다.");
                Assert.True(dns.RevokeCalls == before, $"{gate} {label} 거절 가지에서 DNS 치우기를 불렀다({dns.RevokeCalls - before}회).");
                var childAfter = await env.CountChildrenAsync(id);
                foreach (var (table, n) in childBefore)
                    Assert.True(childAfter[table] == n,
                        $"{gate} {label} 거절 가지에서 자식 표 {table} 행이 줄었다({n} → {childAfter[table]}) — 가드보다 DELETE 가 먼저 돌았다.");
            }

            // ② 허용 가지 — 200 · 행 지워짐 · DNS 가짜 1 회
            foreach (var (id, label) in new[] { (suspended, "정지(suspended)"), (pending, "대기(pending)") })
            {
                var before = dns.RevokeCalls;
                var res = await ctl.Delete(id, default);
                Assert.True(StatusOf(res) == 200, $"{gate} {label} 고객 삭제가 200 이 아니다. {Describe(res)}");
                Assert.False(await env.TenantExistsAsync(id), $"{gate} {label} 고객 행이 남았다.");
                Assert.True(dns.RevokeCalls == before + 1, $"{gate} {label} 허용 가지 DNS 치우기 부른 수가 1 이 아니다({dns.RevokeCalls - before}회).");
            }

            // ③ 없는 고객 — 지금 404 그대로
            var missing = await ctl.Delete(Guid.NewGuid().ToString(), default);
            Assert.True(StatusOf(missing) == 404, $"{gate} 없는 고객이 404 가 아니다. {Describe(missing)}");
        }
        finally
        {
            await env.DeleteChildrenAsync(ids);  // ② 자식 행 먼저 정리(표 목록 = Delete 가 지우는 표)
            await env.DeleteTenantsAsync(ids);   // 끝에 시험 행 정리(격리 DB 는 DisposeAsync 가 통째로 지운다)
        }
    }

    // ══════════════════════════════════════════════════════════════
    // 시험 장치
    // ══════════════════════════════════════════════════════════════

    private sealed class DescribeRow
    {
        public string Field { get; set; } = "";
        public string Type { get; set; } = "";
        public string Null { get; set; } = "";
        public string? Key { get; set; }
        public string? Default { get; set; }
        public string? Extra { get; set; }
    }

    /// <summary>가짜 DNS — 실 Cloudflare 호출 0(#29) · 치우기 부른 수만 센다.</summary>
    private sealed class CountingDns : ICloudflareDomainService
    {
        public int RevokeCalls { get; private set; }
        public bool IsConfigured => true;

        public Task<bool> RevokeByDomainAsync(string subdomain, CancellationToken ct)
        {
            RevokeCalls++;
            return Task.FromResult(true);
        }

        public Task<DomainIssueResult> IssueAsync(string tenantId, string tenantCode, CancellationToken ct) =>
            throw new Xunit.Sdk.XunitException("삭제 입구가 DNS 발급을 불렀다.");
        public Task<DomainIssueResult> IssueAsync(string tenantId, string tenantCode, string? domainAlias, CancellationToken ct) =>
            throw new Xunit.Sdk.XunitException("삭제 입구가 DNS 발급을 불렀다.");
        public Task<TunnelIssueResult> IssueTunnelAsync(string tenantId, string tenantCode, CancellationToken ct) =>
            throw new Xunit.Sdk.XunitException("삭제 입구가 터널 발급을 불렀다.");
        public Task UpdateDnsTunnelTargetAsync(string recordId, string domain, string tunnelId, CancellationToken ct) =>
            throw new Xunit.Sdk.XunitException("삭제 입구가 DNS 갱신을 불렀다.");
        public Task UpdateTunnelIngressAsync(string tunnelId, string hostname, string originUrl, CancellationToken ct) =>
            throw new Xunit.Sdk.XunitException("삭제 입구가 터널 라우팅을 불렀다.");
        public Task<bool> RevokeAsync(string cfZoneId, string cfRecordId, string? cfTunnelId, CancellationToken ct) =>
            throw new Xunit.Sdk.XunitException("삭제 입구가 레코드 직접 삭제를 불렀다.");
    }

    private sealed class NoopWebhook : IWebhookOutboundService
    {
        public Task EmitSubscriptionChangedAsync(string tenantId, CancellationToken ct = default) => Task.CompletedTask;
        public Task EmitDeviceSlotChangedAsync(string tenantId, CancellationToken ct = default) => Task.CompletedTask;
        public Task EmitAccountChangedAsync(string tenantId, CancellationToken ct = default) => Task.CompletedTask;
    }

    private static int StatusOf(IActionResult res) => res switch
    {
        ObjectResult o => o.StatusCode ?? 200,
        StatusCodeResult s => s.StatusCode,
        _ => 200,
    };

    private static object? ValueOf(IActionResult res) => (res as ObjectResult)?.Value;

    private static T Field<T>(object? value, string name)
    {
        Assert.NotNull(value);
        var prop = value!.GetType().GetProperty(name);
        Assert.NotNull(prop);
        return (T)prop!.GetValue(value)!;
    }

    private static string Describe(IActionResult res) =>
        $"status={StatusOf(res)} value={System.Text.Json.JsonSerializer.Serialize(ValueOf(res))}";

    /// <summary>격리 DB 한 벌 — <c>BackofficeCsOutboundGateTests.CsGateDb</c> 와 같은 방식(새 연결 문자열 0).</summary>
    private sealed class GuardGateDb : IAsyncDisposable
    {
        private readonly string _name;
        private readonly bool _created;

        private GuardGateDb(string name, bool created) { _name = name; _created = created; }

        private static string RepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "HitPan.sln"))) return dir.Parent!.FullName;
                dir = dir.Parent;
            }
            throw new Xunit.Sdk.XunitException("HitPan.sln 을 못 찾았다 — installer/backoffice 를 읽을 수 없다.");
        }

        private static string BoSqlDir() => Path.Combine(RepoRoot(), "installer", "backoffice");

        private static string ServerConnString()
        {
            var host = Environment.GetEnvironmentVariable("HITPAN_DB_HOST") ?? "localhost";
            var port = Environment.GetEnvironmentVariable("HITPAN_DB_PORT") ?? "3306";
            var user = Environment.GetEnvironmentVariable("HITPAN_DB_USER") ?? "root";
            var pass = Environment.GetEnvironmentVariable("HITPAN_DB_PASS") ?? "";
            return $"Server={host};Port={port};User={user};Password={pass};"
                 + "DefaultCommandTimeout=90;GuidFormat=None;AllowUserVariables=true;";
        }

        private string ConnString => ServerConnString().Replace("User=", $"Database={_name};User=");

        public IConfiguration Config() => new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:BackofficeDb"] = ConnString })
            .Build();

        public static async Task<GuardGateDb?> TryCreateAsync(string gateName, string defaultName)
        {
            var overrideName = Environment.GetEnvironmentVariable("HITPAN_BO_GATE_DB");
            var useOverride = !string.IsNullOrWhiteSpace(overrideName);
            var name = useOverride ? overrideName!.Trim() : defaultName;

            // C-9 — 시험 DB 가 아니면 시험이 스스로 멈춘다(운영 · 실데이터 축 오폭 차단 · #39).
            var lower = name.ToLowerInvariant();
            if (lower is "hitpan_erp" or "hitpan_erp_t004" or "hitpan_backoffice" or "hitpan_e2e"
                || (!lower.Contains("test") && !lower.Contains("gate")))
            {
                throw new Xunit.Sdk.XunitException(
                    $"{gateName} DB={name} — 시험 DB 가 아니다(이름에 test/gate 필요 · 운영 축 금지).");
            }

            var created = false;
            try
            {
                await using var admin = new MySqlConnection(ServerConnString());
                await admin.OpenAsync();
                if (useOverride)
                {
                    var tables = (await admin.QueryAsync<string>(
                        "SELECT table_name FROM information_schema.tables WHERE table_schema = @Db AND table_type = 'BASE TABLE'",
                        new { Db = name })).ToList();
                    if (tables.Count > 0)
                    {
                        await admin.ExecuteAsync($"USE `{name}`; SET FOREIGN_KEY_CHECKS = 0; "
                            + string.Join(" ", tables.Select(t => $"DROP TABLE IF EXISTS `{t}`;"))
                            + " SET FOREIGN_KEY_CHECKS = 1;");
                    }
                }
                else
                {
                    await admin.ExecuteAsync($"DROP DATABASE IF EXISTS `{name}`; "
                        + $"CREATE DATABASE `{name}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;");
                    created = true;
                }
            }
            catch (MySqlException ex)
            {
                Console.Error.WriteLine($"[{gateName}] DB 준비 실패({ex.Number}): {ex.Message}");
                DbGateEnvironment.SkipOrFailStrict(gateName);
                return null;
            }

            var env = new GuardGateDb(name, created);
            await new SchemaMigrator(env.ConnString, BoSqlDir(), NullLogger<SchemaMigrator>.Instance).ApplyAsync();
            return env;
        }

        /// <summary>고객사 1곳(상태 지정 · 별칭 있음 — 별칭이 비면 지금 404 가지로 빠진다). 반환 = tenant_id.</summary>
        public async Task<string> SeedTenantAsync(string code, string status)
        {
            var tenantId = Guid.NewGuid().ToString();
            await using var db = await OpenAsync();
            await db.ExecuteAsync(@"
                INSERT INTO tenants (tenant_id, tenant_code, company_name, domain_alias, status)
                VALUES (@Tid, @Code, @Name, @Alias, @Status)",
                new { Tid = tenantId, Code = code, Name = "L4 게이트 " + code, Alias = code.ToLowerInvariant() + "-gate", Status = status });
            return tenantId;
        }

        /// <summary>시험용 자식 행 키(결제 · 신청서 연결) — 고객마다 다르게 · varchar(64) 안.</summary>
        private static string ChildToken(string tenantId) => "l4gate-" + tenantId;

        /// <summary>
        /// ② 고객 1곳의 자식 행을 표마다 1 행씩 심는다 — 표 = <c>TenantsAdminController.Delete</c> 가 지우는 표 그대로.
        /// 칸 = 출하 DDL(installer/backoffice 00_core · 10_payment · 31_z2)의 NOT NULL · 기본값 없는 칸만 채운다(#13).
        /// </summary>
        public async Task SeedChildrenAsync(string tenantId, string code)
        {
            var name = "L4 게이트 " + code;   // SeedTenantAsync 의 company_name 과 같다(신청서 · 결제는 회사명으로 이어진다)
            var token = ChildToken(tenantId);
            await using var db = await OpenAsync();
            await db.ExecuteAsync(@"
                INSERT INTO tenant_devices (device_id, tenant_id, device_type, fingerprint)
                VALUES (@DevId, @Tid, 'pc', @Fp)",
                new { DevId = Guid.NewGuid().ToString(), Tid = tenantId, Fp = token });
            await db.ExecuteAsync("INSERT INTO tenant_etax_settings (tenant_id) VALUES (@Tid)", new { Tid = tenantId });
            await db.ExecuteAsync(@"
                INSERT INTO tenant_rewards (tenant_id, reward_type, reward_value, granted_by)
                VALUES (@Tid, 'l4gate', @Val, 'l4gate')",
                new { Tid = tenantId, Val = 1.00m });
            await db.ExecuteAsync(@"
                INSERT INTO serial_verify_attempts (tenant_id, submitted_hash, result)
                VALUES (@Tid, 'l4gate', 'l4gate')",
                new { Tid = tenantId });
            await db.ExecuteAsync(@"
                INSERT INTO landing_signups (signup_token, biz_no_hash, company_name, email, phone, tenant_id)
                VALUES (@Tok, 'l4gate', @Name, 'l4gate@example.invalid', '000', @Tid)",
                new { Tok = token, Name = name, Tid = tenantId });
            await db.ExecuteAsync(@"
                INSERT INTO tenant_payments (payment_id, order_id, signup_token, payment_key, amount)
                VALUES (@Pid, @Tok, @Tok, 'l4gate', 1)",
                new { Pid = Guid.NewGuid().ToString(), Tok = token });
        }

        /// <summary>② 고객 1곳의 자식 행 개수 — 표마다(신청서 · 결제는 심을 때 쓴 키로 센다 · 회사명 조인에 기대지 않는다).</summary>
        public async Task<Dictionary<string, long>> CountChildrenAsync(string tenantId)
        {
            var p = new { Tid = tenantId, Tok = ChildToken(tenantId) };
            await using var db = await OpenAsync();
            return new Dictionary<string, long>
            {
                ["tenant_devices"] = await db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM tenant_devices WHERE tenant_id = @Tid", p),
                ["tenant_etax_settings"] = await db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM tenant_etax_settings WHERE tenant_id = @Tid", p),
                ["tenant_rewards"] = await db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM tenant_rewards WHERE tenant_id = @Tid", p),
                ["serial_verify_attempts"] = await db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM serial_verify_attempts WHERE tenant_id = @Tid", p),
                ["tenant_payments"] = await db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM tenant_payments WHERE signup_token = @Tok", p),
                ["landing_signups"] = await db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM landing_signups WHERE signup_token = @Tok", p),
            };
        }

        /// <summary>② 시험 자식 행 정리 — 심은 키로만 지운다(남의 행 0).</summary>
        public async Task DeleteChildrenAsync(IReadOnlyCollection<string> tenantIds)
        {
            if (tenantIds.Count == 0) return;
            var p = new { Ids = tenantIds, Toks = tenantIds.Select(ChildToken).ToList() };
            try
            {
                await using var db = await OpenAsync();
                await db.ExecuteAsync("DELETE FROM tenant_payments WHERE signup_token IN @Toks", p);
                await db.ExecuteAsync("DELETE FROM landing_signups WHERE signup_token IN @Toks", p);
                await db.ExecuteAsync("DELETE FROM serial_verify_attempts WHERE tenant_id IN @Ids", p);
                await db.ExecuteAsync("DELETE FROM tenant_rewards WHERE tenant_id IN @Ids", p);
                await db.ExecuteAsync("DELETE FROM tenant_etax_settings WHERE tenant_id IN @Ids", p);
                await db.ExecuteAsync("DELETE FROM tenant_devices WHERE tenant_id IN @Ids", p);
            }
            catch (MySqlException ex)
            {
                // #15 — 뒷정리 실패를 삼키지 않는다(격리 DB 는 DisposeAsync 가 통째로 지운다).
                Console.Error.WriteLine($"[L4게이트] 시험 자식 행 정리 실패: {ex.Message}");
            }
        }

        public async Task<bool> TenantExistsAsync(string tenantId)
        {
            await using var db = await OpenAsync();
            return await db.ExecuteScalarAsync<long>(
                "SELECT COUNT(*) FROM tenants WHERE tenant_id = @Tid", new { Tid = tenantId }) > 0;
        }

        public async Task DeleteTenantsAsync(IReadOnlyCollection<string> tenantIds)
        {
            if (tenantIds.Count == 0) return;
            try
            {
                await using var db = await OpenAsync();
                await db.ExecuteAsync("DELETE FROM tenants WHERE tenant_id IN @Ids", new { Ids = tenantIds });
            }
            catch (MySqlException ex)
            {
                // #15 — 뒷정리 실패를 삼키지 않는다(격리 DB 는 DisposeAsync 가 통째로 지운다).
                Console.Error.WriteLine($"[L4게이트] 시험 행 정리 실패: {ex.Message}");
            }
        }

        public async Task<MySqlConnection> OpenAsync()
        {
            var c = new MySqlConnection(ConnString);
            await c.OpenAsync();
            return c;
        }

        public async ValueTask DisposeAsync()
        {
            if (!_created) return;
            try
            {
                await using var admin = new MySqlConnection(ServerConnString());
                await admin.OpenAsync();
                await admin.ExecuteAsync($"DROP DATABASE IF EXISTS `{_name}`;");
            }
            catch (MySqlException ex)
            {
                // #15 — 뒷정리 실패를 삼키지 않는다(다음 실행의 DROP IF EXISTS 가 지운다).
                Console.Error.WriteLine($"[L4게이트] 격리 DB 뒷정리 실패: {ex.Message}");
            }
        }
    }
}
