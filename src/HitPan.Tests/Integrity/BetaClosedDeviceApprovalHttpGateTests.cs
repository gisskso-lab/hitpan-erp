using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using HitPan.API.Controllers;
using HitPan.API.Middleware;
using HitPan.Application.Interfaces;
using HitPan.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 2026-12-16 PL-206 DF-E-382 W9 · 작5 §5 V10 · CTO K12 — ERP 안 승인제 기기 라우트 여섯
/// (<c>gate-status</c> · <c>approve</c> · <c>reject</c> · <c>verify-key</c> · <c>reissue-key</c> · <c>revoke</c>)이
/// <b>HTTP 로 처리기에 닿지 않는다</b>를 잰다. 꼴 = <see cref="BetaClosedDeviceHttpGateTests"/>(11-28 W-S-03 mobile-*) 그대로.
/// </summary>
/// <remarks>
/// 대표 계정(tenant_admin)으로 부른다 — 승인제 라우트는 대표 전용이 많아 직원 계정이면 닫힘을 빼도 403 으로 나가 변이가 빨강이 되지 않는다.
/// 기기 서비스 = Strict 가짜(설정 0) — 처리기에 닿으면 서비스 호출이 기록된다. 대조군 = 자료관리PC 길(<c>is-main-pc</c> ·
/// <c>mainpc-challenge</c> · <c>mainpc-register</c>)은 같은 컨트롤러 · 같은 미들웨어로 처리기에 닿는다(S10 · 자료관리PC 등록 남김).
/// 한계: 실제 설치본(Program.cs fallback) 숫자 · 본문은 [4] 화면 실측 몫 — 여기 단언 = 「404 · 처리기 도달 0」.
/// </remarks>
public sealed class BetaClosedDeviceApprovalHttpGateTests
{
    private const string Tenant = "t-gate382";
    private const string GateUser = "u-gate382";
    private const string AccountHeader = "X-Gate-Account";
    private const string GateScheme = "gate";

    private sealed class GateAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
    {
        public GateAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
            : base(options, logger, encoder)
        {
        }

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue(AccountHeader, out var account) || string.IsNullOrWhiteSpace(account))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var claims = new List<Claim>
            {
                new("account_type", account.ToString()),
                new("tenant_id", Tenant),
                new("user_id", GateUser),
                new(ClaimTypes.NameIdentifier, GateUser),
            };
            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, GateScheme));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, GateScheme)));
        }
    }

    private static async Task<IHost> StartHostAsync(Mock<ITenantDeviceService> device, Mock<IMainPcProofService> proof)
    {
        return await new HostBuilder()
            .ConfigureWebHost(web =>
            {
                web.UseTestServer();
                web.ConfigureServices(services =>
                {
                    services.AddLogging();
                    services.AddRouting();
                    services.AddAuthentication(GateScheme).AddScheme<AuthenticationSchemeOptions, GateAuthHandler>(GateScheme, _ => { });
                    services.AddAuthorization(options =>
                    {
                        // Program.cs TenantOnly 와 같은 판정(BetaClosedDeviceHttpGateTests 와 같음).
                        options.AddPolicy("TenantOnly", policy =>
                            policy.RequireAssertion(ctx =>
                                ctx.User.HasClaim("account_type", "tenant_admin") ||
                                ctx.User.HasClaim("account_type", "tenant_user")));
                    });
                    services.AddControllers().AddApplicationPart(typeof(DeviceController).Assembly);
                    services.AddScoped<CurrentTenant>();
                    services.AddSingleton(device.Object);
                    services.AddSingleton(proof.Object);
                });
                web.Configure(app =>
                {
                    app.UseRouting();
                    app.UseAuthentication();
                    app.UseAuthorization();
                    app.UseMiddleware<TenantMiddleware>();
                    app.UseEndpoints(e => e.MapControllers());
                });
            })
            .StartAsync();
    }

    private static async Task<(HttpStatusCode Code, string Body)> SendAsync(
        IHost host, HttpMethod method, string path, string account, string? json, string? deviceHeader = null)
    {
        using var client = host.GetTestClient();
        using var req = new HttpRequestMessage(method, path);
        req.Headers.Add(AccountHeader, account);
        if (deviceHeader is not null)
        {
            req.Headers.Add("X-HitPan-Device-Id", deviceHeader);
        }

        if (json is not null)
        {
            req.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        using var res = await client.SendAsync(req);
        return (res.StatusCode, await res.Content.ReadAsStringAsync());
    }

    [Theory(DisplayName = "G-382-1 HTTP 대표 계정 승인제 라우트 여섯 → 404 · 기기 서비스 · 메인PC 서비스 도달 0(DF-E-382 W9 · K12)")]
    [InlineData("GET", "/api/devices/gate-status", null)]
    [InlineData("GET", "/api/devices/gate-status?deviceId=d-gate382", null)]
    [InlineData("POST", "/api/devices/approve/d-gate382", "{}")]
    [InlineData("POST", "/api/devices/reject/d-gate382", "{\"reason\":\"gate\"}")]
    [InlineData("POST", "/api/devices/verify-key", "{\"authKey\":\"gate\"}")]
    [InlineData("POST", "/api/devices/reissue-key/d-gate382", null)]
    [InlineData("POST", "/api/devices/revoke/d-gate382", "{\"reason\":\"gate\"}")]
    public async Task G_382_1_승인제_라우트_닫힘(string method, string path, string? json)
    {
        var device = new Mock<ITenantDeviceService>(MockBehavior.Strict);
        var proof = new Mock<IMainPcProofService>(MockBehavior.Strict);
        using var host = await StartHostAsync(device, proof);

        var (code, body) = await SendAsync(host, new HttpMethod(method), path, "tenant_admin", json, deviceHeader: "d-gate382");

        // 🔴 되돌림 대조 — 그 액션의 [NonAction] 한 줄을 빼면 처리기에 닿아 서비스 호출이 기록되고(Strict 라 던짐) 404 가 아니게 된다.
        Assert.True(device.Invocations.Count == 0,
            $"G-382-1 {method} {path} 가 기기 서비스를 {device.Invocations.Count} 번 불렀다 — [NonAction] 한 줄이 빠졌는지 본다(DF-E-382 W9).");
        Assert.Empty(proof.Invocations);
        Assert.True(code == HttpStatusCode.NotFound,
            $"G-382-1 {method} {path} 가 {(int)code} 로 나갔다 — 승인제 라우트가 아직 살아 있다(DF-E-382 W9 · CTO K12). 본문: {body}");
    }

    [Fact(DisplayName = "G-382-2 HTTP 대조군 GET is-main-pc → 처리기 도달(200 · isMainPc 칸)")]
    public async Task G_382_2_대조군_is_main_pc()
    {
        var device = new Mock<ITenantDeviceService>(MockBehavior.Strict);
        var proof = new Mock<IMainPcProofService>(MockBehavior.Strict);
        using var host = await StartHostAsync(device, proof);

        var (code, body) = await SendAsync(host, HttpMethod.Get, "/api/devices/is-main-pc", "tenant_admin", json: null);

        Assert.True(code == HttpStatusCode.OK,
            $"G-382-2 대조군 is-main-pc 가 {(int)code} 로 나갔다 — 시험 길이 막혔거나 자료관리PC 길이 닫혔다. 본문: {body}");
        Assert.Contains("isMainPc", body);
    }

    [Theory(DisplayName = "G-382-3 HTTP 대조군 자료관리PC 길 mainpc-challenge · mainpc-register → 404 아님 · 메인PC 서비스 도달(S10 · 자료관리PC 등록 남김)")]
    [InlineData("/api/devices/mainpc-challenge")]
    [InlineData("/api/devices/mainpc-register")]
    public async Task G_382_3_대조군_자료관리PC_길(string path)
    {
        var device = new Mock<ITenantDeviceService>(MockBehavior.Strict);
        // Loose — 처리기가 부르는 메인PC 서비스는 기본값을 돌려준다(도달 여부만 센다).
        var proof = new Mock<IMainPcProofService>(MockBehavior.Loose);
        using var host = await StartHostAsync(device, proof);

        var (code, body) = await SendAsync(host, HttpMethod.Post, path, "tenant_admin", "{\"challenge\":\"gate\"}", deviceHeader: "d-gate382");

        Assert.True(code != HttpStatusCode.NotFound,
            $"G-382-3 대조군 {path} 가 404 — 자료관리PC 길이 닫혔다(DF-E-382 는 자료관리PC 등록을 남긴다 · S10). 본문: {body}");
        Assert.True(proof.Invocations.Count >= 1,
            $"G-382-3 대조군 {path} 가 메인PC 서비스에 닿지 않았다({(int)code}) — 시험 길이 막혔는지 본다. 본문: {body}");
    }
}
