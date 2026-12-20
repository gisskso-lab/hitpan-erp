using System.IdentityModel.Tokens.Jwt;
using System.Reflection;
using System.Security.Claims;
using System.Text.RegularExpressions;
using HitPan.API.Controllers;
using HitPan.Application.DTOs.Auth;
using HitPan.Application.DTOs.Device;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 DF-E-382 게이트 — ERP 로그인 · 기기 등록 슬롯 잔재 걷기 (PL-206 · PL-247 L1 · 설계 §6 ⓐ ⓓ ⓔ · DB 몫 ⓐ ⓑ ⓒ 는
/// <c>ApprovalRetiredAccessGateDbTests.Df382.cs</c>).
/// </summary>
/// <remarks>
/// <para>사장님 오더(PL-206): *「새 기기로 등록되었습니다」혹은 기기등록때문에 접속이 막히는 경우를 장애로 보고 수정해야지* ·
/// *자료관리PC등록만 있어야지.*</para>
/// <para>이 파일은 DB 없이 돈다(Build 잡 = 필수검사). <b>되돌리면 빨강</b>:
/// ⓐ-1 <c>AuthController</c> 의 <c>DeviceNewlyRegistered = newlyRegistered</c> 를 살리면 빨강 ·
/// ⓐ-2 401 갈래를 살리면 빨강 · ⓐ-3 승인 알림 블록을 살리면 빨강 ·
/// ⓓ <c>[NonAction]</c> 하나를 빼거나 자료관리PC 길에 붙이면 빨강 · ⓔ 안내 창 · 관문 등록 줄을 살리면 빨강(글자 · 보조).</para>
/// <para>남는 길(DC-216) — 응답 <c>DeviceId</c> 는 그대로 나가야 한다(ⓐ-1 이 함께 본다).</para>
/// </remarks>
public class DeviceRegRemnantGateTests
{
    private const string TenantId = "t-df382";
    private const string UserId = "u-df382";

    // ══ ⓐ — 로그인 응답 (AuthController 실물 · 가짜는 서비스 경계뿐) ══

    [Fact(DisplayName = "DF382-a1 🔴 처음 보는 지문 로그인(서비스가 newlyRegistered=true) → 응답 DeviceNewlyRegistered=false · DeviceNotice 빈 값 · DeviceId 그대로")]
    public async Task A1_새기기_표시_0_DeviceId_남음()
    {
        var device = new Mock<ITenantDeviceService>();
        device.Setup(d => d.RegisterOrRefreshAsync(TenantId, UserId, It.IsAny<RegisterDeviceRequest>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
              .ReturnsAsync((true, "", (string?)"dev-new", true));

        var (result, _) = await LoginAsync(device);

        var ok = Assert.IsType<OkObjectResult>(result);
        var body = Assert.IsType<LoginResponse>(ok.Value);
        Assert.False(body.DeviceNewlyRegistered, "새 기기 표시가 다시 나간다 — 화면이 「기기 등록 안내」 창을 띄운다(PL-206).");
        Assert.True(string.IsNullOrEmpty(body.DeviceNotice), $"새 기기 문구가 다시 나간다: {body.DeviceNotice}");
        Assert.Equal("dev-new", body.DeviceId);   // 자료관리PC 등록 길(DC-216) — id 는 그대로 나간다
        Assert.False(body.DeviceAwaitingApproval);
        device.Verify(d => d.RegisterOrRefreshAsync(TenantId, UserId, It.IsAny<RegisterDeviceRequest>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact(DisplayName = "DF382-a2 🔴 서비스가 allowed=false · id 없음을 줘도 로그인 401 0(기기 때문에 접속이 막히지 않는다)")]
    public async Task A2_기기_401_길_0()
    {
        var device = new Mock<ITenantDeviceService>();
        device.Setup(d => d.RegisterOrRefreshAsync(TenantId, UserId, It.IsAny<RegisterDeviceRequest>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
              .ReturnsAsync((false, "등록된 기기가 아닙니다.", (string?)null, false));

        var (result, _) = await LoginAsync(device);

        Assert.IsNotType<UnauthorizedObjectResult>(result);
        var ok = Assert.IsType<OkObjectResult>(result);
        var body = Assert.IsType<LoginResponse>(ok.Value);
        Assert.False(body.DeviceNewlyRegistered);
        Assert.Null(body.DeviceId);
    }

    [Fact(DisplayName = "DF382-a3 🔴 승인 대기 꼴 응답이 와도 대표 알림(device_pending) 0 · 대표 사원 찾기 0")]
    public async Task A3_승인_알림_0()
    {
        var device = new Mock<ITenantDeviceService>();
        device.Setup(d => d.RegisterOrRefreshAsync(TenantId, UserId, It.IsAny<RegisterDeviceRequest>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
              .ReturnsAsync((false, "기기 승인 대기 중입니다.", (string?)"dev-wait", true));
        device.Setup(d => d.GetAdminEmployeeIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
              .ReturnsAsync("emp-owner");

        var (result, notifications) = await LoginAsync(device);

        Assert.IsType<OkObjectResult>(result);
        notifications.Verify(n => n.NotifyEmployeeAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<AppNotification>(), It.IsAny<CancellationToken>()),
            Times.Never, "승인 요청 알림이 다시 나간다 — 기기 승인은 걷었다(PL-206).");
        device.Verify(d => d.GetAdminEmployeeIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ══ ⓓ — 승인 라우트 6 은 서버 액션이 아니다 · 자료관리PC 길은 액션이다 ══

    private static readonly string[] RetiredActions =
    {
        nameof(DeviceController.GateStatus), nameof(DeviceController.Revoke), nameof(DeviceController.Approve),
        nameof(DeviceController.Reject), nameof(DeviceController.VerifyKey), nameof(DeviceController.ReissueKey),
    };

    private static readonly string[] KeptActions =
    {
        nameof(DeviceController.GetAll), nameof(DeviceController.GetAdminContact), nameof(DeviceController.IsMainPc),
        nameof(DeviceController.IssueMainPcChallenge), nameof(DeviceController.ConfirmMainPcLocal),
        nameof(DeviceController.VerifyMainPc), nameof(DeviceController.RegisterMainPc),
    };

    [Fact(DisplayName = "DF382-d 🔴 승인 라우트 6(gate-status · revoke · approve · reject · verify-key · reissue-key) = [NonAction] · 자료관리PC 넷 · is-main-pc · 목록 · admin-contact = 액션")]
    public void D_승인라우트_NonAction_자료관리PC_액션()
    {
        foreach (var name in RetiredActions)
        {
            var m = typeof(DeviceController).GetMethod(name, BindingFlags.Public | BindingFlags.Instance);
            Assert.True(m is not null, $"DeviceController.{name} 이 없다 — 보존(#1)해야 한다");
            Assert.True(m!.IsDefined(typeof(NonActionAttribute), false),
                $"DeviceController.{name} 에 [NonAction] 이 빠졌다 — 기기 승인 라우트가 다시 열린다(PL-206).");
        }

        foreach (var name in KeptActions)
        {
            var m = typeof(DeviceController).GetMethod(name, BindingFlags.Public | BindingFlags.Instance);
            Assert.True(m is not null, $"DeviceController.{name} 이 없다");
            Assert.False(m!.IsDefined(typeof(NonActionAttribute), false),
                $"DeviceController.{name} 에 [NonAction] 이 붙었다 — 자료관리PC 등록 · 접속기기 확인 길이 끊긴다(DC-216).");
        }
    }

    // ══ ⓔ — 글자 보조 (등급 = 글자 · 보조로만) ══

    [Fact(DisplayName = "DF382-e (보조·글자) Login.razor 주석 아닌 줄에 「기기 등록 안내」 · DeviceNewlyRegistered 분기 0 · Program.cs 주석 아닌 DeviceAuthMiddleware 등록 0")]
    public void E_안내창_관문등록_글자_0()
    {
        var login = CodeOnly(ReadSource("src", "HitPan.Web", "Pages", "Login.razor"));
        Assert.DoesNotContain("기기 등록 안내", login, StringComparison.Ordinal);
        Assert.False(Regex.IsMatch(login, @"DeviceNewlyRegistered\s*==\s*true"),
            "Login.razor 가 새 기기 표시로 창을 띄우는 분기를 다시 가진다(PL-206).");

        var program = CodeOnly(ReadSource("src", "HitPan.API", "Program.cs"));
        Assert.False(Regex.IsMatch(program, @"UseMiddleware\s*<\s*DeviceAuthMiddleware\s*>"),
            "Program.cs 가 기기 인증 관문을 다시 등록한다 — 승인값 하나로 로그인 뒤 업무가 막힐 수 있다(R-7).");
    }

    // ══ 도구 — 판정하지 않는다 ══

    private static async Task<(IActionResult Result, Mock<INotificationService> Notifications)> LoginAsync(Mock<ITenantDeviceService> device)
    {
        var token = new JwtSecurityTokenHandler().WriteToken(
            new JwtSecurityToken(claims: new[] { new Claim("user_id", UserId), new Claim("tenant_id", TenantId) }));

        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.LoginAsync(It.IsAny<LoginRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new LoginResponse { AccessToken = token, TenantId = TenantId, UserName = "시험직원" });

        var notifications = new Mock<INotificationService>();

        var ctx = new DefaultHttpContext { RequestServices = new ServiceCollection().BuildServiceProvider() };
        ctx.Request.Headers["User-Agent"] = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/120.0";
        ctx.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("10.0.0.7");

        var controller = new AuthController(
            auth.Object,
            Mock.Of<IHrService>(),
            device.Object,
            Mock.Of<ITermsConsentService>(),
            notifications.Object,
            NullLogger<AuthController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = ctx }
        };

        var request = new LoginRequest
        {
            DeviceFingerprint = "HFPv2-df382-new",
            DeviceType = "pc",
        };

        var result = await controller.Login(request, CancellationToken.None);
        return (result, notifications);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "HitPan.sln"))) return dir.Parent!.FullName;
            dir = dir.Parent;
        }
        throw new Xunit.Sdk.XunitException("HitPan.sln 을 못 찾았다 — 시험이 소스를 읽을 수 없다.");
    }

    private static string ReadSource(params string[] parts)
        => File.ReadAllText(Path.Combine(new[] { FindRepoRoot() }.Concat(parts).ToArray()));

    /// <summary>주석 줄(<c>//</c>)과 블록 주석을 걷어낸 실제 코드만 남긴다.</summary>
    private static string CodeOnly(string source)
    {
        var noBlock = Regex.Replace(source, @"/\*.*?\*/", "", RegexOptions.Singleline);
        noBlock = Regex.Replace(noBlock, @"@\*.*?\*@", "", RegexOptions.Singleline);
        return string.Join('\n', noBlock
            .Split('\n')
            .Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));
    }
}
