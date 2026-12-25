using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dapper;
using HitPan.API.Controllers;
using HitPan.API.Middleware;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Contracts.Legal;
using HitPan.Infrastructure.Security;
using HitPan.Web.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 약관 문의 DB 몫(DF-E-323-⑷ · 첫 바퀴 설계 §4 ⑤). 요청 한 건을 실물 <see cref="TenantMiddleware"/> →
/// <see cref="TermsConsentMiddleware"/> → <see cref="TermsConsentController"/> 에 흘린다.
/// </summary>
/// <remarks>
/// <para>모든 시험이 <b>상태 답(화면 문의 판정)</b>과 <b>서버 차단</b>을 같은 기록으로 함께 잰다. 둘이 갈리면
/// 고객이 약관 화면과 본 화면을 되풀이해 오가거나, 본 화면에서 모든 요청이 막힌다.</para>
/// <para>표는 출하 DDL(<c>installer/hitpan_db_clean.sql</c>)의 <c>user_terms_consent</c> 글을 그대로 격리 DB 에 만든다(#36).
/// 약관 표가 없는 PC 는 그 표의 이름을 바꿔 흉내 낸다. 로그인 확인만 대역이다.</para>
/// <para>개발 PC 의 3306 은 실물이다 — 로컬에서는 돌리지 않는다. CI <c>db-gate</c> 가 문다.</para>
/// </remarks>
public sealed class TermsConsentGateDbTests : IDisposable
{
    private const string Admin = "tenant_admin";
    private const string Staff = "tenant_user";
    private const string OldVersion = "v2.0.0"; // 구독 약관이 바뀌기 전 판(DC-755)
    private const string AgreeHead =
        "{\"agreeService\":true,\"agreePrivacy\":true,\"agreeSubscription\":true,\"agreeDataOwnership\":true,\"agreeMarketing\":false,\"termsVersion\":\"";
    private const string AgreeAll = AgreeHead + RequiredTerms.Version + "\"}";
    private const string AgreeOld = AgreeHead + OldVersion + "\"}"; // 업데이트 전에 열어 둔 화면이 보내는 동의

    private readonly string _dbName = "hitpan_tg_" + Guid.NewGuid().ToString("N")[..8];
    private readonly string _tenant = Guid.NewGuid().ToString();
    private readonly string _user = Guid.NewGuid().ToString();
    private bool _created;

    private sealed record Res(int Status, string Body);

    // ── 판정 셋: 화면 문 · 서버 차단 · 상태 답 ──

    /// <summary>한 사람의 지금 상태. Gate = 화면 문이 받을 판정(서버 답을 화면의 형으로 읽는다) · ServerBlocks = 업무 요청이 약관으로 막히나.</summary>
    private async Task<(TermsGateState Gate, bool ServerBlocks)> LookAsync(MySqlConnection db, string accountType)
    {
        var status = await SendAsync(db, accountType, "GET", "/api/auth/terms/status");
        Assert.Equal(200, status.Status);
        var answer = JsonSerializer.Deserialize<TermsGateAnswer>(status.Body, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        var work = await SendAsync(db, accountType, "GET", "/api/gate-probe");
        var blocked = work.Status == 403 && work.Body.Contains("forbidden_terms_consent", StringComparison.Ordinal);
        Assert.True(blocked || work.Status == 200, $"업무 요청 답이 뜻밖이다 — {work.Status} {work.Body}");
        Assert.Equal(blocked, TermsDeniedSignal.IsDenied(work.Body)); // 화면이 실물 거절 답을 알아본다
        return (TermsGateRule.Decide(answer), blocked);
    }

    [Theory(DisplayName = "G-TD-1 동의 기록별 — 화면 문과 서버 차단이 늘 같은 답")]
    [InlineData("기록 없음", false)]
    [InlineData("현재 판 네 칸", true)]
    [InlineData("옛 판만", false)]
    [InlineData("서비스 빠짐", false)]
    [InlineData("개인정보 빠짐", false)]
    [InlineData("구독 빠짐", false)]
    [InlineData("데이터 빠짐", false)]
    [InlineData("옛 판 뒤 현재 판", true)]
    [InlineData("현재 판 뒤에 일부만 남긴 기록", true)]
    [InlineData("다른 직원의 동의", false)]
    [InlineData("다른 회사의 동의", false)]
    public async Task G_TD_1_기록별(string scene, bool agreed)
    {
        if (!Ready("TermsConsentGate G-TD-1")) return;
        await using var db = await OpenAsync();
        foreach (var accountType in new[] { Admin, Staff })
        {
            await db.ExecuteAsync("DELETE FROM user_terms_consent");
            await SeedAsync(db, scene);

            var (gate, blocks) = await LookAsync(db, accountType);

            Assert.True((gate == TermsGateState.Open) == agreed, $"{accountType} · {scene} → 문 {gate}");
            Assert.True(blocks == !agreed, $"{accountType} · {scene} → 서버 차단 {blocks}");
        }
    }

    [Theory(DisplayName = "G-TD-2 동의하면 저장되고(201) 곧바로 문이 열린다 — 다시 약관 화면으로 안 돌아간다")]
    [InlineData(Admin)]
    [InlineData(Staff)]
    public async Task G_TD_2_동의하면_열림(string accountType)
    {
        if (!Ready("TermsConsentGate G-TD-2")) return;
        await using var db = await OpenAsync();
        Assert.Equal((TermsGateState.Blocked, true), await LookAsync(db, accountType));

        var agree = await SendAsync(db, accountType, "POST", "/api/auth/terms/agree", AgreeAll);

        Assert.True(agree.Status == 201, $"{agree.Status} {agree.Body}");
        Assert.Equal((TermsGateState.Open, false), await LookAsync(db, accountType));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM user_terms_consent WHERE tenant_id=@T AND user_id=@U AND terms_version=@V", new { T = _tenant, U = _user, V = RequiredTerms.Version }));
    }

    [Theory(DisplayName = "G-TD-5 옛 판에만 동의한 사람 — 막히고, 옛 판으로 다시 보낸 동의는 저장되지 않고, 지금 판에 동의하면 열리고 옛 줄이 그대로 남는다")]
    [InlineData(Admin)]
    [InlineData(Staff)]
    public async Task G_TD_5_다시_동의(string accountType)
    {
        if (!Ready("TermsConsentGate G-TD-5")) return;
        await using var db = await OpenAsync();
        await SeedAsync(db, "옛 판만");
        const string all = "SELECT CONCAT_WS('|', consent_id, terms_version, agree_service, agree_privacy, agree_subscription, agree_data_ownership, agreed_at) FROM user_terms_consent ORDER BY agreed_at";
        var before = Assert.Single(await db.QueryAsync<string>(all));
        Assert.Contains(OldVersion, before);
        Assert.Equal((TermsGateState.Blocked, true), await LookAsync(db, accountType));

        var stale = await SendAsync(db, accountType, "POST", "/api/auth/terms/agree", AgreeOld);
        Assert.Equal(400, stale.Status);
        Assert.Equal(TermsConsentController.StaleVersionMessage, TermsGateRule.SaveFailureText(stale.Body, stale.Status));
        Assert.Equal(before, Assert.Single(await db.QueryAsync<string>(all)));

        Assert.Equal(201, (await SendAsync(db, accountType, "POST", "/api/auth/terms/agree", AgreeAll)).Status);
        Assert.Equal((TermsGateState.Open, false), await LookAsync(db, accountType));
        var after = (await db.QueryAsync<string>(all)).ToList();
        Assert.Equal(2, after.Count);
        Assert.Equal(before, after[0]);
    }

    [Theory(DisplayName = "G-TD-6 다시 묻는 까닭 — 본인이 옛 판 필수 네 칸에 동의한 사람에게만 보인다")]
    [InlineData("옛 판만", true)]
    [InlineData("기록 없음", false)]
    [InlineData("현재 판 네 칸", false)]
    [InlineData("옛 판 뒤 현재 판", false)]
    [InlineData("구독 빠짐", false)]
    [InlineData("옛 판 일부만", false)]
    [InlineData("다른 직원의 옛 동의", false)]
    [InlineData("다른 회사의 옛 동의", false)]
    public async Task G_TD_6_까닭을_보일_사람(string scene, bool shown)
    {
        if (!Ready("TermsConsentGate G-TD-6")) return;
        await using var db = await OpenAsync();
        await SeedAsync(db, scene);

        var status = await SendAsync(db, Staff, "GET", "/api/auth/terms/status");

        var answer = JsonSerializer.Deserialize<TermsGateAnswer>(status.Body, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(shown ? TermsGateRule.ReconsentText : null, TermsGateRule.ReconsentReason(answer));
    }

    [Theory(DisplayName = "G-TD-3 약관 표가 없는 PC — 갇히지 않는다 · 저장은 실패로 답한다 · 표가 생기면 약관부터")]
    [InlineData(Admin)]
    [InlineData(Staff)]
    public async Task G_TD_3_표가_없는_PC(string accountType)
    {
        if (!Ready("TermsConsentGate G-TD-3")) return;
        await using var db = await OpenAsync();
        await db.ExecuteAsync("RENAME TABLE user_terms_consent TO user_terms_consent_away");

        // 화면 문도 열리고 서버도 통과시킨다 = 업무를 할 수 있다
        Assert.Equal((TermsGateState.Open, false), await LookAsync(db, accountType));

        var agree = await SendAsync(db, accountType, "POST", "/api/auth/terms/agree", AgreeAll);
        Assert.Equal(500, agree.Status);
        Assert.Equal(TermsConsentController.SaveFailedMessage, TermsGateRule.SaveFailureText(agree.Body, agree.Status));
        Assert.DoesNotContain("user_terms_consent", agree.Body, StringComparison.Ordinal);

        // 저장이 실패한 뒤에도 갇히지 않는다
        Assert.Equal((TermsGateState.Open, false), await LookAsync(db, accountType));

        // 표가 생기면 약관부터 받고, 동의하면 열린다
        await db.ExecuteAsync("RENAME TABLE user_terms_consent_away TO user_terms_consent");
        Assert.Equal((TermsGateState.Blocked, true), await LookAsync(db, accountType));
        Assert.Equal(201, (await SendAsync(db, accountType, "POST", "/api/auth/terms/agree", AgreeAll)).Status);
        Assert.Equal((TermsGateState.Open, false), await LookAsync(db, accountType));
    }

    [Theory(DisplayName = "G-TD-0 DB 에 아예 못 붙어도 갇히지 않는다 — 문도 서버도 열고 · 저장은 실패로 답한다(닿을 수 없는 연결 · DB 불필요)")]
    [InlineData(Admin)]
    [InlineData(Staff)]
    public async Task G_TD_0_DB_에_못_붙음(string accountType)
    {
        await using var db = new MySqlConnection(new MySqlConnectionStringBuilder
        {
            Server = "127.0.0.1", Port = 1, UserID = "gate", ConnectionTimeout = 2, Pooling = false,
        }.ConnectionString);

        Assert.Equal((TermsGateState.Open, false), await LookAsync(db, accountType));
        var agree = await SendAsync(db, accountType, "POST", "/api/auth/terms/agree", AgreeAll);
        Assert.Equal(500, agree.Status);
        Assert.Equal(TermsConsentController.SaveFailedMessage, TermsGateRule.SaveFailureText(agree.Body, agree.Status));
    }

    [Fact(DisplayName = "G-TD-4 표는 있는데 저장만 실패 — 실패로 답하고 문은 닫힌 채 · 다시 누르면 저장된다")]
    public async Task G_TD_4_저장만_실패()
    {
        if (!Ready("TermsConsentGate G-TD-4")) return;
        await using var db = await OpenAsync();
        await db.ExecuteAsync("CREATE TRIGGER tg_gate_block BEFORE INSERT ON user_terms_consent FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'gate'");

        Assert.Equal(500, (await SendAsync(db, Staff, "POST", "/api/auth/terms/agree", AgreeAll)).Status);
        Assert.Equal((TermsGateState.Blocked, true), await LookAsync(db, Staff));

        await db.ExecuteAsync("DROP TRIGGER tg_gate_block");
        Assert.Equal(201, (await SendAsync(db, Staff, "POST", "/api/auth/terms/agree", AgreeAll)).Status);
        Assert.Equal((TermsGateState.Open, false), await LookAsync(db, Staff));
    }

    // ── 준비물 ──

    private async Task SeedAsync(MySqlConnection db, string scene)
    {
        const string now = RequiredTerms.Version, old = OldVersion;
        var t0 = DateTime.UtcNow.AddDays(-10);
        Task Row(string ver, string cols, DateTime at, string? tenant = null, string? user = null) => db.ExecuteAsync(
            @"INSERT INTO user_terms_consent (consent_id, tenant_id, user_id, terms_version,
                 agree_service, agree_privacy, agree_subscription, agree_data_ownership, agreed_at, client_ip)
              VALUES (@Id, @T, @U, @V, @S, @P, @B, @D, @At, '127.0.0.1')",
            new
            {
                Id = Guid.NewGuid().ToString(), T = tenant ?? _tenant, U = user ?? _user, V = ver, At = at,
                S = cols[0] == '1', P = cols[1] == '1', B = cols[2] == '1', D = cols[3] == '1',
            });

        switch (scene)
        {
            case "기록 없음": break;
            case "현재 판 네 칸": await Row(now, "1111", t0); break;
            case "옛 판만": await Row(old, "1111", t0); break;
            case "서비스 빠짐": await Row(now, "0111", t0); break;
            case "개인정보 빠짐": await Row(now, "1011", t0); break;
            case "구독 빠짐": await Row(now, "1101", t0); break;
            case "데이터 빠짐": await Row(now, "1110", t0); break;
            case "옛 판 뒤 현재 판": await Row(old, "1111", t0); await Row(now, "1111", t0.AddDays(1)); break;
            case "현재 판 뒤에 일부만 남긴 기록": await Row(now, "1111", t0); await Row(now, "1000", t0.AddDays(1)); break;
            case "다른 직원의 동의": await Row(now, "1111", t0, user: Guid.NewGuid().ToString()); break;
            case "다른 회사의 동의": await Row(now, "1111", t0, tenant: Guid.NewGuid().ToString()); break;
            case "옛 판 일부만": await Row(old, "1101", t0); break;
            case "다른 직원의 옛 동의": await Row(old, "1111", t0, user: Guid.NewGuid().ToString()); break;
            case "다른 회사의 옛 동의": await Row(old, "1111", t0, tenant: Guid.NewGuid().ToString()); break;
            default: throw new Xunit.Sdk.XunitException($"모르는 장면 — {scene}");
        }
    }

    private async Task<Res> SendAsync(MySqlConnection db, string accountType, string method, string path, string? json = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(new DiagnosticListener("HitPan.Tests.TermsGate"));
        services.AddSingleton<DiagnosticSource>(sp => sp.GetRequiredService<DiagnosticListener>());
        services.AddRouting();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddAuthorization();
        services.AddControllers().AddApplicationPart(typeof(TermsConsentController).Assembly);
        services.AddScoped<CurrentTenant>();
        services.AddSingleton<IDbConnection>(db);
        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.GetDbConnection()).Returns((DbConnection)db);
        services.AddSingleton(uow.Object);
        services.AddScoped<ITermsConsentService, TermsConsentService>();
        await using var sp = services.BuildServiceProvider();

        var app = new ApplicationBuilder(sp);
        app.UseRouting();
        app.Use(async (ctx, next) =>
        {
            ctx.User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("account_type", accountType), new Claim("tenant_id", _tenant), new Claim("user_id", _user),
                new Claim("role", accountType == Admin ? "admin" : "user"),
            ], authenticationType: "GateJwt"));
            await next(ctx);
        });
        app.UseAuthorization();
        app.UseMiddleware<TenantMiddleware>();
        app.UseMiddleware<TermsConsentMiddleware>();
        app.UseEndpoints(e =>
        {
            e.MapControllers();
            e.MapGet("/api/gate-probe", () => "ok"); // 업무 요청 대역 — 약관 차단을 지나온 것만 여기 닿는다
        });
        var pipeline = app.Build();

        await using var scope = sp.CreateAsyncScope();
        var ctx = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        ctx.Request.Method = method;
        ctx.Request.Path = path;
        ctx.Connection.RemoteIpAddress = IPAddress.Loopback;
        if (json is not null)
        {
            var bytes = Encoding.UTF8.GetBytes(json);
            ctx.Request.ContentType = "application/json";
            ctx.Request.ContentLength = bytes.Length;
            ctx.Request.Body = new MemoryStream(bytes);
        }
        var body = new MemoryStream();
        ctx.Response.Body = body;
        await pipeline(ctx);
        return new Res(ctx.Response.StatusCode, Encoding.UTF8.GetString(body.ToArray()));
    }

    private static MySqlConnectionStringBuilder ServerBuilder() => new()
    {
        Server = Environment.GetEnvironmentVariable("HITPAN_DB_HOST") ?? "localhost",
        Port = uint.TryParse(Environment.GetEnvironmentVariable("HITPAN_DB_PORT"), out var p) ? p : 3306,
        UserID = Environment.GetEnvironmentVariable("HITPAN_DB_USER") ?? "root",
        Password = Environment.GetEnvironmentVariable("HITPAN_DB_PASS") ?? "",
        GuidFormat = MySqlGuidFormat.None,
        Pooling = false,
    };

    /// <summary>DB 를 주기로 한 자리(CI db-gate)에서만 돈다. 그 밖에서는 접속을 시도하지도 않는다(이 PC 의 3306 = 실물).</summary>
    private bool Ready(string gate)
    {
        if (!DbGateEnvironment.IsCi) return !DbGateEnvironment.SkipOrFail(gate);

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Join(dir.FullName, "HitPan.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var ddl = File.ReadAllText(Path.Join(dir!.Parent!.FullName, "installer", "hitpan_db_clean.sql"));
        var table = Regex.Match(ddl, @"CREATE TABLE `user_terms_consent` \(.*?\) ENGINE=InnoDB[^;]*;", RegexOptions.Singleline);
        Assert.True(table.Success, "출하 DDL 에서 user_terms_consent 표를 못 찾았다");

        using var admin = new MySqlConnection(ServerBuilder().ConnectionString);
        admin.Open();
        admin.Execute($"CREATE DATABASE `{_dbName}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci");
        _created = true;
        admin.ChangeDatabase(_dbName);
        admin.Execute(table.Value);
        return true;
    }

    private async Task<MySqlConnection> OpenAsync()
    {
        var b = ServerBuilder();
        b.Database = _dbName;
        var db = new MySqlConnection(b.ConnectionString);
        await db.OpenAsync();
        return db;
    }

    public void Dispose()
    {
        if (!_created) return;
        using var admin = new MySqlConnection(ServerBuilder().ConnectionString);
        admin.Open();
        admin.Execute($"DROP DATABASE IF EXISTS `{_dbName}`");
    }
}
