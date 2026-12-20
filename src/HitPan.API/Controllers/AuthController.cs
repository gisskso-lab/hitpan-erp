using HitPan.Application.DTOs.Auth;
using HitPan.Application.DTOs.Device;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private const string CurrentTermsVersion = "v2.0.0";

    private readonly IAuthService _authService;
    private readonly IHrService _hrService;
    private readonly ITenantDeviceService _deviceService;
    private readonly ITermsConsentService _termsConsentService;

    /// <summary>
    /// 승인 요청을 대표에게 알린다 (20260818작3 — 사장님 실측 *"승인 메시지 안 떴어"*).
    /// 🔴 결재 알림과 <b>같은 배관</b>이다. 새로 만들지 않는다.
    /// </summary>
    private readonly INotificationService _notifications;

    private readonly ILogger<AuthController> _logger;

    public AuthController(
        IAuthService authService,
        IHrService hrService,
        ITenantDeviceService deviceService,
        ITermsConsentService termsConsentService,
        INotificationService notifications,
        ILogger<AuthController> logger)
    {
        _authService = authService;
        _hrService = hrService;
        _deviceService = deviceService;
        _termsConsentService = termsConsentService;
        _notifications = notifications;
        _logger = logger;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        try
        {
            // 🔴 서버가 읽은 User-Agent 로 **무조건 덮어쓴다** (20260927작2 절F① · 설계 §2-3②)
            //
            //   `LoginRequest` 는 `[FromBody]` 다 ⇒ 클라이언트가 `userAgent` 를 본문에 실을 수 있다.
            //   덮어쓰지 않으면 **자진신고 칸이 하나(`deviceType`)에서 둘로 늘어난다.**
            //   ⬛ [낡은 줄 · 20260927작2 3차 정정] *"8/18 V-05 가 세운 수준은 「헤더까지 함께 위조해야
            //     값을 고른다」 다"* — 사유: [3-V] V-B1 실측이 반증했다. 위조는 필요 조건이 아니다.
            //   🔴 정확히는: **이 줄이 지키는 것은 「신고 칸을 둘로 늘리지 않는다」 하나**다.
            //     본문값이 이기면 헤더를 건드리지 않고도 칸을 고를 수 있으니 판정이 아예 무의미해진다.
            //     그렇다고 헤더로 덮어쓰면 뚫리지 않는 것도 아니다 — **UA 를 생략·공백으로 보내거나
            //     Mac 을 사칭하면 판정이 성립하지 않고 신고값이 이긴다**
            //     (`DeviceTypeResolver.ResolveDeviceType` · `JudgeTypeFromUserAgent`).
            //     막는 것은 다음 차수의 장비넘버(`hardware_id`) 몫이다.
            //
            //   ⚠️ 이 줄을 지우면 게이트 G-B3 가 FAIL 한다(음성 대조군이 정확히 이 줄이다).
            //   ⚠️ Web 클라이언트(`Web/Models/AuthModels.cs` `LoginRequestDto`)에는 이 칸을 넣지 않는다.
            //     클라이언트가 채우는 값이 아니다 — 서버가 헤더에서 읽는다(작지 금지 #9).
            request.UserAgent = Request.Headers["User-Agent"].ToString();

            var response = await _authService.LoginAsync(request, ct);

            // 🔴 2026-08-10 [3-V] — 접속 경로로 메인PC 를 판별하려는 시도를 전부 걷어냈다.
            //   여기 있던 loopback 판정(isMainPcLoopback)은 **고객사에서 항상 참**이었다.
            //   터널이 고객 PC 안에서 localhost 를 다시 부르고, 히트판은 127.0.0.1 에만 귀를 열며,
            //   사내 PC 경로는 Host 를 버리고 X-Forwarded-For 를 안 붙인다.
            //   ⇒ 그 위에 세운 것(한도 면제·폐기 부활·이름 표식)이 전부 전 기기에 적용돼
            //     요금정책과 접근 차단이 함께 무너질 뻔했다.
            //   근거: docs/검증/병렬이슈/20260810_병렬이슈_09_작2봉합_독립반증.md
            //
            //   ⭐ 메인PC 구분은 tenant_devices.is_main_pc(DB-86)에서 하고,
            //     MainPcRegistrationService 가 서버 기동 시점에 표시한다(20260810작3).
            //     "요청이 어디서 왔나" 가 아니라 "내가 어디서 도나" 를 보므로 흔들리지 않는다.
            //
            //   ⚠️ 이 자리에 접속 경로 판정을 **다시 넣지 말 것.** 두 번 무너진 자리다.
            //
            // ── 기기 기반 라이선싱: 로그인 성공 후 기기 등록/갱신 ──
            // - fingerprint 없으면 스킵 (기존 클라이언트 호환)
            // - 한도 초과면 로그인 거부 (Unauthorized)
            if (!string.IsNullOrEmpty(response.TenantId) && !string.IsNullOrEmpty(request.DeviceFingerprint))
            {
                try
                {
                    var handler = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
                    var jwt = handler.ReadJwtToken(response.AccessToken);
                    var userId = jwt.Claims.FirstOrDefault(c => c.Type == "user_id")?.Value;

                    if (!string.IsNullOrEmpty(userId))
                    {
                        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "";

                        // 🔴 2026-08-10 [3-V] 철회 — loopback 으로 메인PC 를 판정하지 않는다.
                        //
                        //   종전 코드는 isMainPcLoopback 이면 이름에 "(자료 보관 컴퓨터)" 를 붙였다.
                        //   그런데 그 판정은 고객사에서 **항상 참**이다:
                        //     · 터널(cloudflared)은 고객 PC 안에서 돌며 자기 PC 의 localhost 를 다시 부른다
                        //       (HitPan-Universal.iss:1134 — ingress origin = http://localhost:5257)
                        //     · 히트판은 --urls http://127.0.0.1 로 loopback 에만 귀를 연다(:2359)
                        //       ⇒ 도달한 요청은 100% loopback
                        //     · 사내 다른 PC 경로(web-server.ps1:98)는 Host 를 버리고 X-Forwarded-For 를
                        //       붙이지 않는다 ⇒ 프록시 헤더로도 못 거른다
                        //   ⇒ **전 기기에 표식이 붙어** 구분하려고 만든 표식이 구분을 없앤다.
                        //   근거: docs/검증/병렬이슈/20260810_병렬이슈_09_작2봉합_독립반증.md (V9-3)
                        //
                        //   ⭐ 메인PC 구분은 이제 별도 축에서 한다 — tenant_devices.is_main_pc 컬럼(DB-86)에
                        //     MainPcRegistrationService 가 서버 기동 시점에 표시한다(20260810작3).
                        //     접속 경로를 보지 않고 "내가 어디서 도나" 를 보므로 흔들리지 않는다.
                        var deviceName = request.DeviceName;

                        // 🔴 2026-08-15 20260815작3 P1 (I-6) — `?? "pc"` 폴백을 없앴다.
                        //
                        //   [무엇이 문제였나] 종류를 안 보내는 클라이언트가 오면 여기서 **미리 `pc` 로 채워**
                        //     넘겼다. 그래서 TenantDeviceService 의 *"모르는 값은 휴대기기로 본다"* 는
                        //     원칙(NormalizeDeviceType)이 **이 경로에서는 도달조차 하지 못했다.**
                        //     컴퓨터 칸이 더 비싸므로 **고객이 쓰지도 않은 자리에 돈을 냈다.**
                        //
                        //   [고침] 값을 채우지 않고 **그대로 넘긴다.** 판정은 서비스 한 곳에서만 한다.
                        //     null 이면 서비스가 휴대기기로 본다(고객에게 유리한 쪽).
                        //
                        //   ⚠️ 폴백이 **두 곳**이었다 — 여기와 TenantDeviceService 신규 등록 경로.
                        //     한 곳만 고치면 아무것도 안 바뀐다(P0 실측 D-9). 두 곳을 같이 고쳤다.
                        var deviceReq = new RegisterDeviceRequest
                        {
                            Fingerprint = request.DeviceFingerprint!,
                            DeviceType = request.DeviceType,
                            DeviceName = deviceName,
                            UserAgent = Request.Headers["User-Agent"].ToString(),

                            // 🔴 20260816작2 — 기기가 보관해 둔 장비넘버를 그대로 넘긴다 (명세서 §4-4).
                            //   이 한 줄이 빠지면 서비스가 지문으로만 찾게 되어
                            //   **브라우저를 바꿀 때마다 새 슬롯**을 먹는다(사장님 실측 증상).
                            //   ⚠️ 칸만 만들고 넘기지 않으면 아무것도 안 바뀐다 —
                            //     `hardware_id` 가 1차에서 딱 그렇게 됐다(컬럼만 있고 배선 0곳).
                            DeviceId = request.DeviceId,

                            // 🔴 20260818작4 — **이 접속이 서버가 도는 그 컴퓨터에서 왔는가.**
                            //   (사장님 실측: *"모바일·외부는 봉합됐다. 하지만 메인pc도 막힘"*)
                            //
                            //   [왜 여기서 정하나] 클라이언트에게 물으면 **아무나 참이라 답한다.**
                            //     소켓 주소와 터널 헤더는 **서버만** 볼 수 있다.
                            //   ⚠️ `request` 에서 읽지 마라 — 읽는 순간 메인PC 를 자칭할 수 있게 된다.
                            //
                            //   [왜 이 판정이 안전한가] 터널 헤더가 **하나라도 있으면 거짓**이다.
                            //     2026-08-10 에 걷어낸 판정은 이 배제절이 없어
                            //     *"고객사에서는 항상 참"* 이 됐다(터널이 안에서 localhost 를 다시 부른다).
                            //     ⇒ 같은 모양을 GetUpdateStatusLocal(:491)·DeviceController.IsMainPc 가 이미 쓴다.
                            IsLocalConsole =
                                !Request.Headers.ContainsKey("CF-Connecting-IP")
                                && !Request.Headers.ContainsKey("X-Forwarded-For")
                                && HttpContext.Connection.RemoteIpAddress is not null
                                && System.Net.IPAddress.IsLoopback(HttpContext.Connection.RemoteIpAddress)
                        };

                        var (allowed, reason, deviceId, newlyRegistered) = await _deviceService.RegisterOrRefreshAsync(
                            response.TenantId, userId, deviceReq, ipAddress, ct);

                        // 🔴 2026-08-16 20260816작2 P0 봉합 — **승인 대기는 로그인 거부가 아니다.**
                        //
                        //   [무엇이 났나] TenantDeviceService 는 승인제가 켜지면 allowed=false 를 주면서
                        //     주석에 *"이것은 로그인 거부가 아니다"* 라고 적어 뒀다. 그런데 여기서는
                        //     allowed=false 를 **전부 401 로** 바꿨다. ⇒ 승인제를 켜는 순간
                        //     **새 기기가 로그인조차 못 한다.**
                        //
                        //   [왜 결함인가] 사장님 결재(20260815 §3)와 정면으로 어긋난다 —
                        //     *"한도 초과. **401 을 내지 않는다.** 로그인은 통과, 중간 화면에서 제어"*
                        //     로그인이 막히면 사장님이 설계하신 [디바이스 인증 화면] 에 **도달조차 못 한다.**
                        //     화면을 만들어도 아무도 그 화면을 볼 수 없다.
                        //
                        //   [고침] 승인 대기(deviceId 가 나온 경우)는 **통과시키고 상태만 실어 보낸다.**
                        //     화면이 그 상태를 보고 관문을 띄운다.
                        //     ⚠️ deviceId 가 null 이면 등록 자체가 안 된 것(폐기된 기기 등) → 종전대로 401.
                        //       이 갈래를 없애면 **폐기한 기기가 다시 들어온다.**
                        var deviceAwaitingApproval = !allowed && !string.IsNullOrEmpty(deviceId);

                        // ⬛ [낡은 줄 · 2026-12-16 PL-206 DF-E-382] 사유: 기기 상태로 로그인을 거부하는 갈래 —
                        //   대표 PL-206 「기기등록 때문에 접속이 막히는 경우를 장애로 보고 수정」 · DC-055(승인제 · 슬롯 폐기).
                        //   10/5 뒤 서비스 바깥이 늘 허용이라 닿지 않던 줄이지만 **기기 상태로 401 을 내는 글자 자체를 걷는다.**
                        // if (!allowed && !deviceAwaitingApproval)
                        // {
                        //     // 폐기된 기기 등 → 로그인 거부 (작1 F3: "등록된 기기가 아닙니다" 명확한 사유)
                        //     return Unauthorized(new { message = reason });
                        // }
                        // 🔴 2026-12-16 PL-206 DF-E-382 W3 — 남는 것은 운영 추적 한 줄뿐 · 로그인은 그대로 간다.
                        if (!allowed && !deviceAwaitingApproval)
                        {
                            _logger.LogWarning(
                                "기기 등록 갱신이 허용 아님을 냈으나 로그인은 막지 않는다(PL-206). TenantId: {TenantId}",
                                response.TenantId);
                        }

                        response.DeviceId = deviceId;
                        // ⬛ [낡은 줄 · 2026-12-16 PL-206 DF-E-382] 사유: 「새 기기로 등록되었습니다」 안내를 화면에 싣던 값 —
                        //   대표 PL-206 「기기등록을 왜해?? 자료관리PC등록만 하고 안하기로 했잖아」. 칸은 옛 판 화면 호환으로 남고 값만 늘 거짓.
                        // // 작1 F3 — 처음 등록된 신규 기기면 클라이언트가 안내 노출(첫 접속 인지)
                        // response.DeviceNewlyRegistered = newlyRegistered;
                        // 🔴 2026-12-16 PL-206 DF-E-382 W1 — 서비스 튜플 값은 받되 응답에 싣지 않는다(서버 새 · 화면 옛 판 섞임에서도 창 0).
                        response.DeviceNewlyRegistered = false;

                        // 🔴 관문이 읽는 값 — 이 기기가 아직 승인 대기인가.
                        //   true 면 화면이 [디바이스 인증] 관문을 띄우고 ERP 진입을 막는다.
                        response.DeviceAwaitingApproval = deviceAwaitingApproval;

                        if (deviceAwaitingApproval)
                        {
                            response.DeviceNotice = string.IsNullOrWhiteSpace(reason)
                                ? "기기 승인 대기 중입니다."
                                : reason;

                            // ══════════════════════════════════════════════════════════════
                            // 🔴 20260818작3 — **대표에게 알린다.** (사장님 실측: *"승인 메시지 안 떴어"*)
                            //
                            //   [무엇이 문제였나] 승인 화면은 있었으나 **알림이 0곳**이었다.
                            //     대표가 [설정 → 등록 기기 관리] 에 **직접 들어가야만** 요청을 봤다.
                            //     ⇒ 직원은 기다리고 대표는 모른다. **아무도 틀리지 않았는데 일이 안 된다.**
                            //
                            //   [왜 새 배관을 안 만드나] 종(🔔) 알림이 이미 있다(결재용).
                            //     새로 만들면 대표가 볼 곳이 둘이 되고, 둘 중 하나는 반드시 잊힌다.
                            //
                            //   ⚠️ 알림이 실패해도 **로그인은 그대로 간다** — 부수 기능이 본 기능을 죽이지 않는다.
                            //     확인번호는 알림에 싣지 않는다(사장님 8/16 오더 — 옆에서 보면 샌다).
                            // ══════════════════════════════════════════════════════════════
                            // 🔴 20260913작2 §9-5 (병렬이슈34 ②) — **옛 서버줄로 들어온 합류 화면은 대표에게 알리지 않는다.**
                            //   그 화면은 승인 대상이 아니다(승인 API 가 거부) — 알리면 로그인할 때마다 대표가
                            //   승인할 수 없는 요청을 받는다. 그 화면은 관문에서 [회사서버] 버튼으로 스스로 잇는다.
                            // ⬛ [낡은 줄 · 2026-12-16 PL-206 DF-E-382] 사유: 대표에게 「기기 등록 요청이 왔습니다」 알림 —
                            //   승인제(DC-055 · 10/5 작4)가 걷혀 기기 승인 요청 자체가 없다 · 조건이 늘 거짓이라 닿지 않던 줄(동작 변화 0).
                            // if (reason != DeviceMessages.StaleServerRow)
                            // {
                            // try
                            // {
                            //     var adminEmpId = await _deviceService
                            //         .GetAdminEmployeeIdAsync(response.TenantId!, ct);
                            //
                            //     if (!string.IsNullOrWhiteSpace(adminEmpId))
                            //     {
                            //         await _notifications.NotifyEmployeeAsync(
                            //             response.TenantId!,
                            //             adminEmpId,
                            //             new AppNotification
                            //             {
                            //                 Type = "device_pending",
                            //                 Title = "기기 등록 요청이 왔습니다",
                            //                 Body = $"{response.UserName} 님이 새 기기에서 접속했습니다. 확인 후 승인해 주세요.",
                            //                 Link = "/settings/devices"
                            //             },
                            //             ct);
                            //     }
                            // }
                            // catch (Exception nex)
                            // {
                            //     // 🔴 헌법 #15 — 빈 catch 금지. 알림 실패가 로그인을 막지 않는다.
                            //     _logger.LogWarning(nex,
                            //         "기기 승인 요청 알림 실패 — 로그인은 그대로 진행한다. TenantId: {TenantId}",
                            //         response.TenantId);
                            // }
                            // }
                        }
                        // ⬛ [낡은 줄 · 2026-12-16 PL-206 DF-E-382] 사유: 「새 기기로 등록되었습니다」 안내 글 —
                        //   대표 PL-206 「「새 기기로 등록되었습니다」 혹은 기기등록 때문에 접속이 막히는 경우를 장애로 보고 수정」.
                        // else if (newlyRegistered)
                        //     response.DeviceNotice = "이 기기가 새 기기로 등록되었습니다.";
                        // 🔴 2026-12-16 PL-206 DF-E-382 W2 — 새 지문 줄은 서버 안쪽에서 조용히 적힌다(자료관리PC 등록이 기댐 · S1).
                        //   화면 안내 0 · 운영 추적 한 줄(장비넘버 · 테넌트만).
                        else if (newlyRegistered)
                        {
                            _logger.LogInformation(
                                "새 지문 기기 줄을 조용히 적었다(안내 0 · PL-206). TenantId: {TenantId} DeviceId: {DeviceId}",
                                response.TenantId, deviceId);
                        }
                    }
                }
                catch (Exception ex)
                {
                    // 기기 등록 로직 자체가 실패해도 로그인 흐름은 막지 않음(운영 추적만)
                    _logger.LogWarning(ex, "기기 등록/갱신 실패 — TenantId: {TenantId}", response.TenantId);
                }
            }

            // 로그인 성공 시 자동 출근 기록 (중복 출근은 서비스에서 무시)
            if (!string.IsNullOrEmpty(response.TenantId))
            {
                try
                {
                    // 봉합 (2026-06-22, 13차 2단 교차검증 — HR employee_id 부분봉합 회귀): HrController 4곳을
                    //   employee_id 로 바꿨으나 같은 HrService 를 호출하는 자동출/퇴근(AuthController)을 누락하면
                    //   자동출근은 user_id 키, 수동출근은 employee_id 키로 attendance 이중행·CheckOut 미스가 난다
                    //   (헌법 #12 구현체 전수 누락, 11차 반품사유와 동형). JWT employee_id 클레임으로 통일.
                    var handler = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
                    var jwt = handler.ReadJwtToken(response.AccessToken);
                    var employeeId = jwt.Claims.FirstOrDefault(c => c.Type == "employee_id")?.Value;
                    if (!string.IsNullOrEmpty(employeeId))
                    {
                        await _hrService.CheckInAsync(response.TenantId, employeeId,
                            new HitPan.Application.DTOs.Employee.CheckInOutRequest { Memo = "자동출근" }, ct);
                    }
                }
                catch (Exception ex)
                {
                    // 출근 기록 실패는 로그인 자체를 막지 않지만 운영 추적을 위해 로그 남김
                    _logger.LogWarning(ex, "자동 출근 기록 실패 — TenantId: {TenantId}", response.TenantId);
                }
            }

            // 헌법 #24: 약관 v2.0.0 동의 여부 저장 (미동의 시 /terms 강제 이동)
            if (!string.IsNullOrEmpty(response.TenantId))
            {
                try
                {
                    var handler = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
                    var jwt = handler.ReadJwtToken(response.AccessToken);
                    var userId = jwt.Claims.FirstOrDefault(c => c.Type == "user_id")?.Value;
                    if (!string.IsNullOrEmpty(userId))
                    {
                        var hasAgreed = await _termsConsentService.HasAgreedAsync(
                            response.TenantId, userId, CurrentTermsVersion, ct);
                        response.RequiresTermsConsent = !hasAgreed;
                    }
                }
                catch (Exception ex)
                {
                    // 테이블 부재 등 인프라 사고 = 동의 강제 보류 (베타 1주차 정합, 헌법 #15 silent swallow 금지)
                    _logger.LogWarning(ex, "약관 동의 상태 조회 실패 — TenantId: {TenantId}", response.TenantId);
                    response.RequiresTermsConsent = false;
                }
            }

            // ── 고리2(A안): 업데이트 동의 Y/N 팝업 정보 (헌법 #30 로컬 자가완결, 본사 의존 0) ──
            //   CurrentVersion 은 ERP 어셈블리 버전으로 항상 채운다. 새 버전 존재 여부(UpdateAvailable)는
            //   로컬에서 워치독이 평가한 결과를 읽어 채운다 — 정보가 아직 없으면 false 안전 폴백.
            //   ⚠️ 로그인 흐름은 절대 막지 않는다(어떤 예외도 로그만, false 폴백). 로그인 깨짐 = P0.
            await EnrichUpdateConsentInfoAsync(response, ct);

            return Ok(response);
        }
        // 🔴 20260927작1 절D — 같은 계정이 다른 PC 에서 쓰이고 있어 거절한 경우.
        //
        //   [왜 따로 받나] **원인이 다른 거절은 응답도 달라야 한다.**
        //     같은 401 에 같은 모양으로 답하면 화면이 *"비밀번호가 틀렸나"* 와 구분하지 못해
        //     사용자가 멀쩡한 비밀번호를 몇 번씩 다시 친다.
        //
        //   [왜 409 인가] 자격 증명은 옳다. 틀린 것은 **지금 상태**다.
        //     401 로 답하면 화면의 자동 재발급 장치가 깨어나 엉뚱한 재시도를 한다.
        //
        //   ⬛ [아래 `canForce` 서술은 1.3.46 까지 — 20260928작2 K-4 다] 화면은 이제 이 값을 읽지 않는다(버튼 제거 ·
        //     `Login.razor`). 서버도 `ForceSignOutOtherPc` 를 읽지 않으므로 `true` 가 가도 앞 PC 를 끊을 길이 없다.
        //     값 자체는 작지 범위 밖이라 그대로 두었다(⚠️ 개발명세서 미결 — 정리는 별건).
        //   ⚠️ `canForce` 는 화면이 [그 PC 접속을 끊고 여기서 사용하기] 버튼을 띄우는 열쇠다.
        //     이 값이 안 가면 사용자는 **영영 못 들어간다** — PC 가 꺼져 로그아웃이 안 돈 경우
        //     남은 세션이 본인 계정을 스스로 잠그기 때문이다.
        catch (HitPan.Application.Common.ConcurrentPcLoginException ex)
        {
            _logger.LogInformation(
                "다른 PC 사용 중이라 로그인 거절 — 마지막 사용 {LastActive:u}", ex.OtherPcLastActiveAtUtc);

            // ⬛ [낡은 칸 · 1.3.46 까지] `canForce = true` — 20260928작2 절G 에서 **뺐다**(잔재 정리).
            //   화면에 버튼이 없고(`Login.razor` 절G) 서버도 force 를 읽지 않는다 ⇒ 「끊을 수 있다」는 거짓 신호였다.
            //   Web 모델의 `CanForce` 칸은 무접촉(작지 절G) — 값이 안 오면 `false` 로 읽힌다.
            return Conflict(new
            {
                message = ex.Message,
                code = "other_pc_in_use",
                otherPcLastActiveAt = ex.OtherPcLastActiveAtUtc
            });
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { message = ex.Message });
        }
    }

    /// <summary>로그아웃 + 자동 퇴근 + 세션 정리</summary>
    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        var userId = HttpContext.Items["UserId"]?.ToString();
        // 봉합 (2026-06-22, 13차 2단 교차검증): 자동퇴근도 employee_id 로 통일(자동출근·HrController 정합).
        var employeeId = HttpContext.Items["EmployeeId"]?.ToString();

        if (!string.IsNullOrEmpty(tenantId) && !string.IsNullOrEmpty(userId))
        {
            // 자동 퇴근 기록 — employee_id 키로 자동출근행과 매칭(없으면 무시, 로그인/로그아웃 자체는 불방해)
            if (!string.IsNullOrEmpty(employeeId))
            {
                try { await _hrService.CheckOutAsync(tenantId, employeeId, ct); }
                catch (Exception ex) { _logger.LogWarning(ex, "자동 퇴근 기록 실패 — EmployeeId: {EmployeeId}", employeeId); }
            }

            // 세션 + refresh_token 정리
            string? logoutSid = null;   // 20260928작2 절E — 접속기록이 같은 `sid` 를 쓴다(JWT 에서만)
            try
            {
                var db = HttpContext.RequestServices.GetRequiredService<System.Data.IDbConnection>();
                if (db.State != System.Data.ConnectionState.Open)
                {
                    if (db is System.Data.Common.DbConnection c) await c.OpenAsync(ct);
                    else db.Open();
                }
                // ⬛ [낡은 줄 · 1.3.46 까지 — 20260928작2 절C 에서 아래 `sid` 갈래 안으로 좁혔다]
                //   `UPDATE refresh_tokens SET is_revoked = 1 WHERE user_id = @UserId`
                //   [무엇이 틀렸나] 계정의 refresh 를 **전부** 폐기했다 ⇒ 휴대폰에서 로그아웃하면
                //   일하던 PC 가 갱신 때(8h 뒤) 「로그아웃된 토큰」으로 튕겼다(선행검증 §1 · L).
                //   사장님 원문 *"휴대폰에서 로그아웃을 하던, pc에서 로그아웃을 하던 끊기면 안되지."*
                //   ⇒ 이 로그인의 refresh 만 폐기한다 — 기준은 JWT `sid` = `refresh_tokens.session_id`(DB-130).

                // 🔴 로그아웃은 **지금 이 기기의 세션 한 줄만** 지운다 (20260927작2 절F② · 설계 §8 F-5)
                //
                //   종전: `DELETE FROM user_sessions WHERE user_id = @UserId` — 그 계정의 **모든** 행.
                //   ⇒ 모바일에서 로그아웃 한 번에 **PC 세션까지 사라지고**, PC 는 10초 뒤
                //     `SessionValidityMiddleware` 에서 401 이 됐다.
                //     9/25 결재 *"모바일 FREE · PC 와 동시 사용 가능"* 을 코드가 정면으로 어기던 자리다.
                //
                //   ⚠️ 기준은 JWT `sid` 클레임 **하나뿐**이다 — 요청 본문·쿼리로 받지 않는다(#2 계통).
                //   🔴 `sid` 가 없으면(배포 전에 발급된 옛 토큰) **종전 그대로 전삭**한다.
                //     지울 기준이 없는데 아무것도 안 지우면 로그아웃이 조용히 실패한다.
                //     옛 토큰은 갈리면 저절로 새 경로로 들어온다(작지 금지 #1b 와 같은 방향).
                //   ⚠️ 이 줄을 `WHERE user_id` 로 되돌리면 게이트 G-B7 가 FAIL 한다.
                //   ⬛ [낡은 줄 · 바로 위 두 줄 — 20260928작2 절C 에서 뒤집었다]
                //     *"`sid` 가 없으면 종전 그대로 전삭한다 … 아무것도 안 지우면 로그아웃이 조용히 실패한다."*
                //   🔴 [지금] `sid` 가 없는 로그인은 **세션 행이 원래 없다**(`sid` 미탑재 = 기록 실패 또는 옛 토큰).
                //     그래서 종전 `DELETE ... WHERE user_id` 는 **남의 행만** 지웠다 ⇒ **아무것도 지우지 않는다.**
                //     refresh 도 가를 수 없으니 건드리지 않는다(화면이 자기 저장소를 비운다).
                //     ⚠️ 잔여: 그 refresh 행이 7일 동안 DB 에 남는다(도난 시에만 의미 · 설계 §2).
                //     ⚠️ 무삭제를 전삭으로 되돌리면 G-B19 가 FAIL 한다.
                logoutSid = User.FindFirst("sid")?.Value;
                var sid = logoutSid;
                if (!string.IsNullOrWhiteSpace(sid))
                {
                    // 🔴 20260928작2 절C — 이 로그인의 refresh 만 폐기(`user_id` 동반 · `session_id` 일치).
                    //   `user_id` 를 같이 거는 이유: 남의 `session_id` 를 폐기할 길을 조건으로 닫는다([3-V] ②).
                    //   ⚠️ `WHERE user_id` 로 되돌리면 G-B18 ⓐ, 이 문장을 빼면 G-B18 ⓑ 가 FAIL 한다.
                    await Dapper.SqlMapper.ExecuteAsync(db,
                        "UPDATE refresh_tokens SET is_revoked = 1 WHERE user_id = @UserId AND session_id = @Sid",
                        new { UserId = userId, Sid = sid });

                    // ⬛ [낡은 문장 · 20260928작2 절C] `DELETE FROM user_sessions WHERE session_id = @Sid`
                    // 🔴 20260928작2 절K (방어) — 세션 행 삭제에도 `user_id` 를 건다. refresh 폐기와 **같은 모양**:
                    //   `sid` 는 JWT 에서만 오지만, 조건으로도 남의 행을 지울 길을 닫는다([3-V] ②).
                    //   순서 = ① refresh 폐기(위) ② 세션 행 삭제(여기) — ① 만 되고 ② 가 터져도 절L 술어가
                    //   그 행을 「살아 있는 PC」로 세지 않는다(쓸 수 있는 refresh 가 없다 · G-B30 ⓑ).
                    await Dapper.SqlMapper.ExecuteAsync(db,
                        "DELETE FROM user_sessions WHERE user_id = @UserId AND session_id = @Sid",
                        new { UserId = userId, Sid = sid });
                }
                else
                {
                    // ⬛ [낡은 문장] `DELETE FROM user_sessions WHERE user_id = @UserId` — 위 설명대로 **지웠다.**
                    _logger.LogInformation(
                        "로그아웃 — 토큰에 세션 번호가 없어 지울 행이 없다(옛 토큰·세션 기록 실패). UserId: {UserId}", userId);
                }
            }
            // ⬛ [낡은 갈래 · 20260928작2 절K 이전] `catch (Exception ex) { _logger.LogWarning(…); }` 뒤 **200 「로그아웃 완료」**.
            //   [무엇이 틀렸나] 폐기가 실패해도 200 이라 화면은 조용히 로그아웃했고, 남은 접속 때문에
            //   다른 PC 가 최대 8h 409 로 막혔다(PI-4). 사용자는 왜인지 알 길이 없었다.
            // 🔴 [지금] 실패는 **500** 으로 알린다(200 금지 · 설계 §13-4). 화면이 「로그아웃이 완료되지 않았습니다…」를 보여 준다.
            //   접속기록(`logout`)은 남기지 않는다 — 끝나지 않은 로그아웃을 끝났다고 적지 않는다.
            //   ⚠️ 이 갈래를 `Ok` 로 되돌리면 G-B30 ⓐ 가 FAIL 한다.
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "로그아웃 세션/토큰 정리 실패 — UserId: {UserId}", userId);
                return StatusCode(500,
                    new { message = "로그아웃이 완료되지 않았습니다" });
            }

            // 🔴 20260928작2 절E — 접속기록 1행(`audit_trail` · `user_session` · `logout`). 폐기 **뒤**에 남긴다.
            //   테넌트·사용자는 JWT(`Items`)에서만(#2). 기기 종류는 로그인과 **같은 판정**(서버가 읽은 UA)이다 — 표시용.
            //   실패는 함수 안에서 경고 로그만 — 로그아웃을 막지 않는다(#15 · #20).
            try
            {
                var auditDb = HttpContext.RequestServices.GetRequiredService<System.Data.IDbConnection>();
                if (auditDb.State != System.Data.ConnectionState.Open)
                {
                    if (auditDb is System.Data.Common.DbConnection ac) await ac.OpenAsync(ct);
                    else auditDb.Open();
                }
                var ua = Request.Headers["User-Agent"].ToString();
                var logoutDeviceKind = HitPan.Application.Common.DeviceTypeResolver.ToSessionDeviceKind(
                    HitPan.Application.Common.DeviceTypeResolver.ResolveDeviceType(null, ua));
                await HitPan.Application.Common.SessionAccessTrail.WriteAsync(
                    auditDb, tenantId, userId, HitPan.Application.Common.SessionAccessTrail.ActionLogout,
                    logoutSid, logoutDeviceKind, ua);
            }
            catch (Exception ex) { _logger.LogWarning(ex, "로그아웃 접속기록 실패 — UserId: {UserId}", userId); }
        }

        return Ok(new { message = "로그아웃 완료" });
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokenRequest request, CancellationToken ct)
    {
        try
        {
            // 🔴 갱신 경로도 서버가 읽은 User-Agent 로 **무조건 덮어쓴다**
            //   (20260927작2 §7 조건 C-5 · PM 결재 2026-09-27)
            //
            //   갱신 요청에는 신고값이 없다 ⇒ 판정은 **UA 단독**이다.
            //   종전에는 갱신이 만드는 새 세션의 기기 종류를 항상 `'mobile'` 로 적었다
            //   ⇒ 옛 토큰으로 갱신 한 번 = 축 B 영구 회피(그 행은 `device_kind='pc'` 조회에 안 잡힌다).
            //
            //   🚫 여기에 신고값 칸을 새로 만들지 않는다 — 자진신고 입구를 하나 더 파는 일이다.
            //   ⚠️ 채우는 쪽만 이 파일이다. **읽어서 판정하는 쪽은 갈래 A**(`AuthService` 갱신 경로).
            request.UserAgent = Request.Headers["User-Agent"].ToString();

            var response = await _authService.RefreshAsync(request, ct);
            return Ok(response);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { message = ex.Message });
        }
        catch (HitPan.Application.Common.ConcurrentPcLoginException ex)
        {
            // 🔴 20260928작2 개정3 절Q ②(설계 §14-2 · X-1 = (가) 401 · PM 결재 9/28) — **방어로만 남긴다.**
            //   ⬛ [낡은 서술 · 틀린 전제] 「이 예외는 여기서 안 잡혀 500 으로 갔다」 — CI run 36392248553 G-B36 이 뒤집었다.
            //   [사실] **현재 도달 경로 없음**: 갱신 경로는 서비스가 이미 401 로 바꾼다 —
            //     `HitPan.Application/Services/AuthService.cs:989-997` `catch (ConcurrentPcLoginException)` →
            //     `throw new UnauthorizedAccessException("다른 컴퓨터에서 사용 중이어서 접속이 만료되었습니다. …")` ⇒ 위 ① 401.
            //   이 갈래는 서비스의 그 변환이 빠지는 날 500(→ 화면 「유지」 영원히 재시도)으로 새지 않게 막는 2차 방어다.
            _logger.LogWarning(ex, "토큰 갱신 거절 — 다른 PC 가 사용 중입니다.");
            return Unauthorized(new { message = ex.Message, code = "other_pc_in_use" });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 🔴 20260928작2 개정3 절Q ③(설계 §14-2 · R-1 서버) — 설정 누락·DB 예외는 「이 refresh 는 무효」가 아니라
            //   「서버가 판정을 못 했다」다. ⬛ 종전엔 전역 미들웨어가 400(InvalidOperationException)·409(MySql 1451/1452)로
            //   바꿔 화면이 「판정」으로 읽었다. 이 주소만 500 으로 정직하게 낸다(🚫 GlobalExceptionMiddleware 무접촉).
            _logger.LogError(ex, "토큰 갱신 중 서버 오류");
            return StatusCode(StatusCodes.Status500InternalServerError,
                new { message = "잠시 후 다시 시도해 주세요." });
        }
    }

    /// <summary>
    /// Step-up 인증: 현재 로그인한 어드민 본인 비밀번호 재검증.
    /// WO-20260430-9 (사장님 검증 발견 — 사용자 정보 수정 등 민감 작업 보호용).
    /// 통과 시 200, 실패 시 401. 5분 캐싱은 후속 작업.
    /// </summary>
    [HttpPost("verify-password")]
    [Authorize]
    public async Task<IActionResult> VerifyPassword([FromBody] VerifyPasswordRequest request, CancellationToken ct)
    {
        var userId = HttpContext.Items["UserId"]?.ToString();
        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(request?.Password))
        {
            return Unauthorized(new { message = "인증 정보가 부족합니다." });
        }

        var ok = await _authService.VerifyOwnPasswordAsync(userId, request.Password, ct);
        return ok ? Ok(new { verified = true })
                  : Unauthorized(new { message = "비밀번호가 일치하지 않습니다." });
    }

    /// <summary>
    /// 고리2(A안) — 업데이트 동의(Y/N)를 고객 PC 로컬 ERP DB(local_update_consents)에 기록한다.
    ///   · 본사를 거치지 않는다(헌법 #30 본사 의존 0). 워치독이 로컬에서 본 테이블을 SELECT 해 적용 가부 판단.
    ///   · tenant_id·user_id 는 JWT 클레임에서만 받는다(헌법 #2). 파라미터로 받지 않는다.
    ///   · INSERT ONLY — 동의 이력은 갱신/삭제하지 않는다(매 동의/거부를 한 행으로 남긴다).
    /// </summary>
    /// <remarks>
    /// 🔴 20260929작3 절A3 — <b>[예]/[나중에]는 메인PC 에서만</b>(사장님 9/29 ③ 「= 메인PC에서만」).
    /// 메인PC 가 아니면 <c>MainPcOnly</c> 필터가 403 <c>main_pc_only</c> 로 돌려보내고 <b>행 0</b> —
    /// approve·reject 둘 다다. 종전엔 직원 PC 의 [나중에]가 사장님의 [예]를 뒤집을 수 있었다(1차 선행검증 ⑤).
    /// 판정은 단일출처 <c>MainPcOnlyAttribute.IsMainPc</c> — 도메인으로 연 메인PC 는 출입증으로 통과한다.
    /// 응답 문구는 무변경. <c>update-consent-local</c> 은 무접촉(설계 §8).
    /// </remarks>
    [HttpPost("update-consent")]
    [Authorize(Policy = "TenantOnly")]
    [HitPan.API.Security.MainPcOnly]
    public async Task<IActionResult> UpdateConsent([FromBody] UpdateConsentRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        var userId = HttpContext.Items["UserId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId) || string.IsNullOrEmpty(userId))
            return Forbid();

        if (request is null
            || string.IsNullOrWhiteSpace(request.UpdateVersion)
            || string.IsNullOrWhiteSpace(request.Action))
        {
            return BadRequest(new { message = "동의 버전과 동작(approve/reject)이 필요합니다." });
        }

        var action = request.Action.Trim().ToLowerInvariant();
        if (action != "approve" && action != "reject")
            return BadRequest(new { message = "동작은 approve 또는 reject 여야 합니다." });

        // 🔴 20260930작3 갈래 Z — [4] 2차 F-4 봉합(PM 결재 · 수용 아님). 지금 준비된 **그 버전**에만 답을 받는다.
        //   ■ 무엇이 열려 있었나: 이 엔드포인트는 요청 버전을 대조하지 않고 INSERT 했다. 이미 떠 있던 탭에서
        //     1.3.50 [예]가 들어오면, 그 사이 Emergency/Normal 로 1.3.51 이 깔린 뒤라도 워치독이 그 [예]로
        //     1.3.50 을 1.3.51 위에 적용할 수 있었다(역행). 워치독 쪽 둘째 겹은 Worker.DropPendingIfNotNewer.
        //   ■ 대조 기준 = ComputeUpdateStatusAsync(로그인·update-status·update-consent-local 과 같은 함수 · 복붙 아님).
        //     UpdateAvailable=true 이고 LatestVersion 이 요청 버전과 같을 때만 기록한다. approve·reject 둘 다.
        //   ■ 조회 실패는 그 함수가 UpdateAvailable=false 로 폴백하므로 여기서는 400(기록 0)으로 닫힌다 —
        //     모르면 받지 않는다. 화면을 새로 고치면 그때의 상태로 다시 묻는다.
        //   ■ update-consent-local 은 무접촉(자기 ③ 대조를 이미 가진다).
        var staged = await ComputeUpdateStatusAsync(ct);
        if (!IsAnswerForStagedUpdate(staged, request.UpdateVersion))
        {
            _logger.LogInformation(
                "업데이트 동의 거절(버전 불일치) — 요청 {Requested} · 준비된 {Latest} · 새 버전 있음 {Available} · 동작 {Action}",
                request.UpdateVersion, staged.LatestVersion ?? "없음", staged.UpdateAvailable, action);
            return BadRequest(new { message = StaleConsentMessage });
        }

        try
        {
            var db = HttpContext.RequestServices.GetRequiredService<System.Data.IDbConnection>();
            if (db.State != System.Data.ConnectionState.Open)
            {
                if (db is System.Data.Common.DbConnection c) await c.OpenAsync(ct);
                else db.Open();
            }

            await Dapper.SqlMapper.ExecuteAsync(db, new Dapper.CommandDefinition(
                """
                INSERT INTO local_update_consents
                    (tenant_id, user_id, update_version, action, consented_at)
                VALUES
                    (@TenantId, @UserId, @UpdateVersion, @Action, @ConsentedAt)
                """,
                new
                {
                    TenantId = tenantId,
                    UserId = userId,
                    UpdateVersion = request.UpdateVersion.Trim(),
                    Action = action,
                    ConsentedAt = DateTime.Now
                },
                cancellationToken: ct));

            return Ok(new
            {
                // ★ 20260806작1 P0-2 ([3-V] 병렬검증 적발): 종전 "다음 재시작 때 적용됩니다"는
                //   즉시 적용 봉합(Worker.cs Approve 분기) 이후 **거짓**이 된다.
                //   문구와 동작이 어긋나면 고객은 언제 무슨 일이 일어나는지 알 수 없다(헌법 #24).
                message = action == "approve"
                    ? "업데이트를 시작합니다. 잠시 후 히트판이 꺼졌다가 다시 켜집니다."
                    : "나중에 안내해 드리겠습니다."
            });
        }
        catch (Exception ex)
        {
            // 헌법 #15: 동의 기록 실패는 침묵하지 않는다. 단, 사용자에겐 명확한 한국어 메시지로 반환.
            _logger.LogWarning(ex, "업데이트 동의 기록 실패 — TenantId: {TenantId}", tenantId);
            return StatusCode(500, new { message = "동의 기록에 실패했습니다. 잠시 후 다시 시도해주세요." });
        }
    }

    /// <summary>20260930작3 갈래 Z (F-4) — 옛 버전·끝난 업데이트에 대한 답을 돌려보낼 때의 고객 문구(개발용어 0).</summary>
    private const string StaleConsentMessage = "이미 더 새 버전이 있거나 업데이트가 끝났습니다. 화면을 새로 고쳐 주세요.";

    /// <summary>
    /// 20260930작3 갈래 Z (F-4) — 이 답이 <b>지금 준비된 그 업데이트</b>에 대한 것인가.
    /// 새 버전이 있고(<c>UpdateAvailable</c>) 요청 버전이 <c>LatestVersion</c> 과 같을 때만 참.
    /// </summary>
    private static bool IsAnswerForStagedUpdate(UpdateStatusDto status, string requestedVersion) =>
        status.UpdateAvailable
        && !string.IsNullOrWhiteSpace(status.LatestVersion)
        && string.Equals(status.LatestVersion, requestedVersion.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 고리2(A안) — 로그인 응답에 업데이트 동의 팝업 정보를 채운다.
    ///   CurrentVersion 은 ERP 어셈블리 버전으로 항상 채운다.
    ///   UpdateAvailable 은 로컬에 워치독이 적재한 "새 버전" 정보가 있고 그게 설치버전보다 높을 때만 true.
    ///   경로(2026-06-29 봉합, 고리2 마지막 빈 칸): 워치독이 Major 새버전 발견 시 local_update_status(DB-83)에
    ///     적재 → 여기서 그 행(최신 1건)을 읽어 SemVer 비교 후 채운다. 본사를 거치지 않는다(A안, 헌법 #30).
    ///   ⚠️ 로그인은 절대 안 깨진다: 테이블 부재·조회 실패·버전 파싱 실패 등 어떤 예외도 로그만 남기고
    ///      UpdateAvailable=false 안전 폴백한다(헌법 #15 침묵 금지 + 로그인 깨짐 = P0).
    ///   tenant_id 는 JWT 클레임 영역에서만 다룬다(헌법 #2). 로컬 단일 테넌트 DB라 본 조회는 tenant 필터 불요.
    /// </summary>
    private async Task EnrichUpdateConsentInfoAsync(LoginResponse response, CancellationToken ct)
    {
        // 조회 로직은 ComputeUpdateStatusAsync 로 추출해 로그인·GET(update-status) 두 경로가 공용한다
        //   (2026-07-22 작1 W-1, CTO A-2: 추출 후 로그인 동작 1비트도 안 변해야 함 — 동일 로직·동일 폴백).
        var status = await ComputeUpdateStatusAsync(ct);
        response.CurrentVersion = status.CurrentVersion;
        response.UpdateAvailable = status.UpdateAvailable;
        response.LatestVersion = status.LatestVersion;
        response.UpdateChannel = status.UpdateChannel;
        response.ConsentMessage = status.ConsentMessage;
    }

    /// <summary>
    /// 고리2(A안) — 업데이트 상태 조회 GET. 팝업을 로그인 페이지가 아닌 ERP 메인(MainLayout)에서
    ///   띄우기 위해(2026-07-22 작1: 로그인 성공 시 /login 폐기로 팝업이 0.5초 만에 사라지던 진범 봉합)
    ///   상태를 독립적으로 조회하는 전용 엔드포인트다. UpdateConsentGate 컴포넌트가 이걸 호출한다.
    ///   · 조회 로직은 로그인과 완전히 동일(ComputeUpdateStatusAsync 공용) — 두 경로가 절대 갈라지지 않게.
    ///   · [Authorize] 필수(CTO B-2). 미인증 401 시 게이트는 조용히 스킵한다.
    ///   · 어떤 예외도 로그인처럼 안전 폴백(UpdateAvailable=false) — ERP 사용을 막지 않는다(헌법 #15·#20).
    /// </summary>
    [HttpGet("update-status")]
    [Authorize(Policy = "TenantOnly")]
    public async Task<IActionResult> GetUpdateStatus(CancellationToken ct)
    {
        var status = await ComputeUpdateStatusAsync(ct);
        return Ok(status);
    }

    /// <summary>
    /// 로그인 전(=미인증) 업데이트 상태 조회 — 로그인 화면의 업데이트 안내용.
    ///
    /// 🔴 왜 필요한가 (사장님 지시 2026-08-11)
    ///   *"히트판 업데이트 팝업도 혹시 이런 문제가 생길지 모르니, 로그인 창에 띄워."*
    ///
    ///   그날 실제로 그 일이 났다. 기기 판정이 로그인을 막자 **업데이트로 고칠 수도 없었다** —
    ///   봉합은 새 버전 안에 있는데, 그것을 받으려면 로그인해서 팝업을 눌러야 하고,
    ///   그 로그인이 막혀 있었다. **고치는 수단 자체가 잠긴 것**이다.
    ///   ⇒ 업데이트는 **로그인이 망가져도 닿을 수 있는 자리**에 있어야 한다. 마지막 탈출구다.
    ///
    /// 🔴 왜 로컬에서만 여는가
    ///   인증을 걸지 않으므로, 터널 밖에서 아무나 버전을 묻거나 업데이트를 밀어넣으면 안 된다.
    ///   그래서 **그 컴퓨터 앞에 앉은 사람**(loopback)만 쓸 수 있게 막는다.
    ///   메인PC 판정과 같은 방식이다 — 브라우저에게 묻지 않고 **서버가 들어온 자리를 직접 본다.**
    ///
    /// ⚠️ 2026-07-22 작1 과 혼동 금지
    ///   그때 걷어낸 것은 **로그인 "성공 후"** 팝업이다. 인증 상태가 방송되면서 /login 이 폐기돼
    ///   팝업이 0.5초 만에 사라졌다. 이것은 **로그인 "전"** 이라 화면이 넘어가지 않는다. 다른 자리다.
    ///
    /// 어떤 예외도 UpdateAvailable=false 로 폴백한다 — 이 조회가 실패해도 로그인 화면은 떠야 한다.
    /// </summary>
    [HttpGet("update-status-local")]
    [AllowAnonymous]
    public async Task<IActionResult> GetUpdateStatusLocal(CancellationToken ct)
    {
        // 🔴 20260825작12 — 사장님 결재 B안: **터널에서도 조회를 허용한다.**
        //   종전엔 터널이면 404 였다. 그래서 사장님(=터널 접속)께는 로그인 화면에
        //   업데이트 안내가 **영영 안 떴다.** "로그인 전에 업데이트를 받게 한다"는
        //   설계 의도가 정작 실사용 경로에서만 작동하지 않았다.
        //
        //   ⚠️ 다만 **밖에서 온 요청에는 필드를 좁힌다.**
        //     버전 정보는 구버전 표적화 단서가 될 수 있으므로, 미인증 원격에는
        //     화면이 실제로 쓰는 3개(CurrentVersion·UpdateAvailable·LatestVersion)만 준다.
        //     UpdateChannel·ConsentMessage 는 loopback 에서만.
        var remote = HttpContext.Connection.RemoteIpAddress;
        var viaTunnel = Request.Headers.ContainsKey("CF-Connecting-IP")
                     || Request.Headers.ContainsKey("X-Forwarded-For");
        var isLocal = !viaTunnel && remote is not null && System.Net.IPAddress.IsLoopback(remote);

        try
        {
            var status = await ComputeUpdateStatusAsync(ct);
            if (isLocal) return Ok(status);

            return Ok(new UpdateStatusDto
            {
                CurrentVersion = status.CurrentVersion,
                UpdateAvailable = status.UpdateAvailable,
                LatestVersion = status.LatestVersion,
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "로그인 전 업데이트 상태 조회 실패 — 안내를 건너뛴다");
            return Ok(new UpdateStatusDto { UpdateAvailable = false });
        }
    }

    /// <summary>
    /// 로그인 전(=미인증) 업데이트 동의 — 로그인 화면의 [지금 업데이트] 버튼용.
    ///
    /// 🔴 왜 필요한가 (사장님 지시 2026-08-11)
    ///   상태만 보여주고 누를 수 없으면 **갇힌 상태가 안 풀린다.** 그날 실제로 그랬다 —
    ///   로그인이 막혔는데 그것을 고칠 업데이트도 로그인해야만 눌 수 있었다.
    ///   ⇒ 보는 것과 누르는 것이 **같은 자리에** 있어야 탈출구가 된다.
    ///
    /// 🔴 안전장치 — 인증이 없는 대신 세 겹으로 좁힌다
    ///   ① loopback 에서만 받는다 — 그 컴퓨터 앞에 앉은 사람만. 터널 밖에서는 404
    ///   ② approve 만 받는다 — 거절은 로그인해서 하면 된다. 여기서 할 일은 탈출뿐이다
    ///   ③ 워치독이 이미 적재한 버전과 **일치할 때만** 받는다 — 아무 값이나 넣지 못한다
    ///
    ///   ⇒ 이 셋이면 "그 PC 앞의 사람이, 이미 준비된 업데이트를, 승인만" 할 수 있다.
    ///     남이 원격으로 임의 버전을 밀어넣는 길은 없다.
    ///
    /// user_id 는 JWT 가 없으므로 'local-console' 로 남긴다 — 누가 눌렀는지 구분되어야 하기 때문이다.
    /// tenant_id 는 로컬 단일 테넌트 DB 라 tenants 에서 읽는다(헌법 #2 는 클레임 위조 방지가 목적이고,
    /// 여기서는 애초에 파라미터로 받지 않는다).
    /// </summary>
    [HttpPost("update-consent-local")]
    [AllowAnonymous]
    public async Task<IActionResult> UpdateConsentLocal([FromBody] UpdateConsentRequest request, CancellationToken ct)
    {
        // 🔴 20260825작12 — 사장님 결재 B안: 표시·실행 **모두 터널 허용**.
        //   사장님 근거: *"로그인 전에 강제 업데이트 창구를 만드는 이유는 **로그인에서 갇히는 경우를
        //   실제 경험**했음. **테스트 계정이라 망정이지 고객사였으면 대형사고**"*
        //   ⇒ 갇힌 사람은 **터널로 들어온다.** loopback 제한은 정작 그 사람을 막고 있었다.
        //     탈출구를 그려놓고 그 앞을 막아둔 꼴이라, 제한을 푸는 것이 원 설계 의도에 맞다.
        //
        //   ⚠️ loopback 을 뺀 자리를 **멱등(idempotent)** 으로 메운다 — 아래 ④.
        //     남은 위험은 "가짜 버전 설치" 가 아니라(③ 대조·서명검증이 막는다)
        //     "원할 때 반복 재시작시키기"(DoS) 뿐이고, 그건 같은 버전 재승인을
        //     새 INSERT 없이 돌려보내면 사라진다.
        // 관측용 — 어디서 눌렀는지 로그에 남긴다(작12). 판정에는 쓰지 않는다.
        var viaTunnel = Request.Headers.ContainsKey("CF-Connecting-IP")
                     || Request.Headers.ContainsKey("X-Forwarded-For");

        if (request is null || string.IsNullOrWhiteSpace(request.UpdateVersion))
            return BadRequest(new { message = "업데이트 버전이 필요합니다." });

        // ② 승인만 받는다
        var action = (request.Action ?? "approve").Trim().ToLowerInvariant();
        if (action != "approve")
            return BadRequest(new { message = "로그인 전에는 승인만 할 수 있습니다." });

        try
        {
            // ③ 워치독이 적재한 그 버전인지 대조
            var status = await ComputeUpdateStatusAsync(ct);
            if (!status.UpdateAvailable
                || !string.Equals(status.LatestVersion, request.UpdateVersion.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new { message = "준비된 업데이트가 없습니다." });
            }

            var db = HttpContext.RequestServices.GetRequiredService<System.Data.IDbConnection>();
            if (db.State != System.Data.ConnectionState.Open)
            {
                if (db is System.Data.Common.DbConnection c) await c.OpenAsync(ct);
                else db.Open();
            }

            var tenantId = await Dapper.SqlMapper.QueryFirstOrDefaultAsync<string>(db,
                new Dapper.CommandDefinition("SELECT tenant_id FROM tenants LIMIT 1", cancellationToken: ct));

            if (string.IsNullOrEmpty(tenantId))
                return BadRequest(new { message = "준비된 업데이트가 없습니다." });

            // ④ 🔴 멱등 — 같은 버전에 승인이 **이미 있으면 새로 넣지 않는다** (20260825작12, B안 결재).
            //   loopback 을 푼 자리를 메우는 핵심 방어다.
            //   이게 없으면 미인증 원격자가 이 주소를 반복 호출해 워치독이 매번 교체·재기동을 돌리고,
            //   업무 중 ERP 가 계속 꺼진다(DoS). 승인은 **버전당 한 번**이면 충분하다.
            //   ⚠️ 200 을 돌려준다 — 사용자에겐 이미 예약된 것이고, 실패가 아니다.
            var already = await Dapper.SqlMapper.ExecuteScalarAsync<int>(db,
                new Dapper.CommandDefinition(
                    """
                    SELECT COUNT(*) FROM local_update_consents
                     WHERE tenant_id = @TenantId
                       AND update_version = @UpdateVersion
                       AND action = 'approve'
                    """,
                    new { TenantId = tenantId, UpdateVersion = request.UpdateVersion.Trim() },
                    cancellationToken: ct));

            if (already > 0)
            {
                _logger.LogInformation(
                    "로그인 전 업데이트 승인 — 이미 예약됨(멱등), 중복 INSERT 안 함. {Version} · 경로={Path}",
                    request.UpdateVersion, viaTunnel ? "터널" : "로컬");
                return Ok(new { message = "이미 업데이트가 예약되어 있습니다. 곧 시작됩니다." });
            }

            await Dapper.SqlMapper.ExecuteAsync(db, new Dapper.CommandDefinition(
                """
                INSERT INTO local_update_consents
                    (tenant_id, user_id, update_version, action, consented_at)
                VALUES
                    (@TenantId, @UserId, @UpdateVersion, @Action, @ConsentedAt)
                """,
                new
                {
                    TenantId = tenantId,
                    UserId = "local-console",
                    UpdateVersion = request.UpdateVersion.Trim(),
                    Action = action,
                    ConsentedAt = DateTime.Now
                },
                cancellationToken: ct));

            // 작12: 경로(터널/로컬)를 함께 남긴다 — loopback 제한을 푼 뒤라 누가 어디서 눌렀는지가 중요하다.
            _logger.LogInformation("로그인 전 업데이트 승인 — {Version} · 경로={Path}",
                request.UpdateVersion, viaTunnel ? "터널" : "로컬");
            return Ok(new { message = "업데이트를 예약했습니다. 1분 이내에 시작됩니다." });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "로그인 전 업데이트 승인 실패");
            return StatusCode(500, new { message = "업데이트 시작에 실패했습니다. 잠시 후 다시 시도해주세요." });
        }
    }

    /// <summary>
    /// 워치독이 local_update_status(DB-83)에 적재한 최신 새버전을 읽어 설치버전과 SemVer 비교한다.
    ///   로그인 응답 보강(EnrichUpdateConsentInfoAsync)과 GET(update-status)의 단일 진실원.
    ///   테이블 부재·조회 실패·파싱 실패 등 어떤 예외도 UpdateAvailable=false 안전 폴백(헌법 #15 침묵 금지).
    ///   tenant_id 는 JWT 클레임에서만 다룬다(헌법 #2). 로컬 단일 테넌트 DB라 tenant 필터 불요.
    /// </summary>
    private async Task<UpdateStatusDto> ComputeUpdateStatusAsync(CancellationToken ct)
    {
        // 안전 기본값 — 어떤 분기에서도 호출자(로그인·게이트)를 막지 않는다.
        var status = new UpdateStatusDto
        {
            CurrentVersion = GetCurrentErpVersion(),
            UpdateAvailable = false,
            LatestVersion = null,
            UpdateChannel = null,
            ConsentMessage = null,
            // 🔴 20260929작3 절A2 — 응답 4필드(추가만 · 설계 §4). 새 버전이 없으면 none.
            IssueKind = HitPan.API.Services.UpdateIssueJudge.KindNone,
            IssueText = null,
            NeedsPrompt = false,
            CanRespond = ComputeCanRespond()
        };

        try
        {
            var db = HttpContext.RequestServices.GetRequiredService<System.Data.IDbConnection>();
            if (db.State != System.Data.ConnectionState.Open)
            {
                if (db is System.Data.Common.DbConnection c) await c.OpenAsync(ct);
                else db.Open();
            }

            // 워치독이 적재한 최신 새버전 1건. 테이블이 없거나 비어 있으면 null → 안전 폴백.
            var row = await Dapper.SqlMapper.QueryFirstOrDefaultAsync<LocalUpdateStatusRow>(db,
                new Dapper.CommandDefinition(
                    """
                    SELECT latest_version AS LatestVersion,
                           update_channel AS UpdateChannel,
                           consent_message AS ConsentMessage
                    FROM local_update_status
                    ORDER BY discovered_at DESC, id DESC
                    LIMIT 1
                    """,
                    cancellationToken: ct));

            if (row is null || string.IsNullOrWhiteSpace(row.LatestVersion))
                return status; // 적재된 새버전 없음 → 폴백 유지

            // 설치버전보다 높은 새버전일 때만 팝업 노출(SemVer Major.Minor.Build 비교).
            if (IsNewerVersion(status.CurrentVersion, row.LatestVersion))
            {
                status.UpdateAvailable = true;
                status.LatestVersion = row.LatestVersion;
                status.UpdateChannel = row.UpdateChannel;
                status.ConsentMessage = row.ConsentMessage;

                // 🔴 20260929작3 절A2 — 「미완료」 판정(설계 §4). 새 버전이 있을 때만 C·A 를 읽는다.
                await ApplyUpdateIssueAsync(db, status, ct);
            }
        }
        catch (Exception ex)
        {
            // 헌법 #15: 침묵 금지 + 호출자는 절대 안 깨지게(false 폴백).
            _logger.LogWarning(ex, "업데이트 상태 조회 실패 — UpdateAvailable false 폴백");
            status.UpdateAvailable = false;
            // 20260929작3 절A2 — 폴백과 짝을 맞춘다(새 버전 없음 = none · 팝업 없음).
            status.IssueKind = HitPan.API.Services.UpdateIssueJudge.KindNone;
            status.IssueText = null;
            status.NeedsPrompt = false;
        }

        return status;
    }

    /// <summary>
    /// 🔴 20260929작3 절A2 — L 의 최신 동의 C · 결과행 A 를 <b>한 번의 쿼리</b>로 읽어 판정을 채운다(설계 §4).
    /// </summary>
    /// <remarks>
    /// <para>
    /// 쿼리는 <see cref="HitPan.API.Services.UpdateIssueJudge.IssueQuerySql"/> <b>한 개</b>(#16 — WhenAll 금지).
    /// 종전 L 조회는 <b>무변경</b>(#1)이고, 같은 연결로 그 뒤에 한 번 더 묻는다 — L 을 알아야 C·A 를 찾는다.
    /// </para>
    /// <para>
    /// 🔴 <b>실패 = 종전 폴백</b>(#15·#20): 표·칸(<c>consent_id</c> · DB-135) 부재 등 어떤 예외도
    /// LogWarning 한 줄 후 <c>first</c>(= 종전처럼 새 버전이 있으면 팝업)로 간다. ERP 사용·로그인을 막지 않는다.
    /// </para>
    /// </remarks>
    private async Task ApplyUpdateIssueAsync(System.Data.IDbConnection db, UpdateStatusDto status, CancellationToken ct)
    {
        HitPan.API.Services.UpdateIssueJudge.Verdict verdict;
        try
        {
            var row = await Dapper.SqlMapper.QueryFirstOrDefaultAsync<HitPan.API.Services.UpdateIssueJudge.IssueRow>(db,
                new Dapper.CommandDefinition(
                    HitPan.API.Services.UpdateIssueJudge.IssueQuerySql,
                    new { Version = status.LatestVersion },
                    cancellationToken: ct));

            // 경과(C): consented_at 은 update-consent 가 API 시계(DateTime.Now)로 적는다 — 같은 시계로 잰다(설계 §4).
            verdict = HitPan.API.Services.UpdateIssueJudge.Judge(
                HitPan.API.Services.UpdateIssueJudge.FromRow(status.UpdateAvailable, status.LatestVersion, row, DateTime.Now));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "업데이트 미완료 판정 조회 실패 — 종전 팝업 동작으로 폴백 (Version: {Version})", status.LatestVersion);
            verdict = HitPan.API.Services.UpdateIssueJudge.Fallback(status.UpdateAvailable, status.LatestVersion);
        }

        status.IssueKind = verdict.Kind;
        status.IssueText = verdict.IssueText;
        status.NeedsPrompt = verdict.NeedsPrompt;
    }

    /// <summary>
    /// 🔴 20260929작3 절A2 — [예]/[나중에]를 이 화면에서 누를 수 있나 = <b>메인PC 인가</b>.
    /// </summary>
    /// <remarks>
    /// 판정 단일출처 <c>MainPcOnlyAttribute.IsMainPc</c> 를 <b>호출</b>만 한다(복붙 금지 — 한쪽만 고쳐지면
    /// 화면은 [예]를 보여 주는데 서버는 403 이 된다). <c>update-consent</c> 의 필터와 같은 함수다(절A3).
    /// 판정 중 예외는 <b>누를 수 없음</b>(false)으로 닫는다 — 열어 두는 쪽으로 실패하지 않는다.
    /// </remarks>
    private bool ComputeCanRespond()
    {
        try
        {
            return HitPan.API.Security.MainPcOnlyAttribute.IsMainPc(HttpContext);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "메인PC 판정 실패 — 업데이트 응답 불가(false)로 닫는다");
            return false;
        }
    }

    /// <summary>local_update_status 1행 매핑(고리2 새버전 상태).</summary>
    private sealed class LocalUpdateStatusRow
    {
        public string? LatestVersion { get; set; }
        public string? UpdateChannel { get; set; }
        public string? ConsentMessage { get; set; }
    }

    /// <summary>
    /// SemVer(Major.Minor.Build) 비교 — latest 가 current 보다 높으면 true. 파싱 실패 시 false(안전 폴백).
    /// "2.0.0" > "1.0.0", "1.2.0" > "1.1.9" 식. 누락 자리는 0 으로 본다("2.0" → 2.0.0).
    /// </summary>
    private static bool IsNewerVersion(string? current, string? latest)
    {
        var c = ParseSemVer(current);
        var l = ParseSemVer(latest);
        if (c is null || l is null) return false; // 파싱 실패 = 팝업 안 띄움(보수적)

        for (var i = 0; i < 3; i++)
        {
            if (l[i] > c[i]) return true;
            if (l[i] < c[i]) return false;
        }
        return false; // 동일 버전
    }

    /// <summary>"Major.Minor.Build" → int[3]. 형식 위반·음수·비숫자면 null.</summary>
    private static int[]? ParseSemVer(string? v)
    {
        if (string.IsNullOrWhiteSpace(v)) return null;
        var parts = v.Trim().Split('.');
        if (parts.Length == 0 || parts.Length > 3) return null;

        var result = new int[3];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], out var n) || n < 0) return null;
            result[i] = n;
        }
        return result;
    }

    /// <summary>
    /// 현재 ERP 어셈블리 버전 "Major.Minor.Build"(예: "1.2.34"). 워치독 VersionInfo.Current 와 동일 형식.
    ///
    /// 정리 (2026-07-16, 작1 W4-0): 동일 로직이 VersionInfo 로 승격됐다(HealthController 도 같은 출처를 보게 하려고).
    ///   사본을 남기면 언젠가 두 값이 갈라져 "로그인 응답 버전 ≠ /health 버전"이 된다 — 위임한다.
    /// </summary>
    private static string GetCurrentErpVersion() => VersionInfo.Current;

    // 🔴 BuildMainPcName 제거 (2026-08-10 [3-V]).
    //   메인PC 이름에 표식을 붙이던 함수다. 함수 자체는 정확했으나(100자 계산·중복 부착 방지),
    //   그것을 부르는 판정(loopback)이 고객사에서 항상 참이라 **전 기기에 표식이 붙었다.**
    //   구분하려고 만든 표식이 구분을 없앴다.
    //   ⇒ 메인PC 이름은 이제 MainPcRegistrationService 가 등록 시점에 직접 정한다(20260810작3).
    //     이름을 만드는 자리를 두 곳에 두지 않는다 — 갈라지면 어느 쪽이 진짜인지 알 수 없게 된다.
}

public sealed record VerifyPasswordRequest(string Password);

/// <summary>
/// 고리2(A안) 업데이트 상태 응답 — GET api/auth/update-status 및 로그인 응답 보강의 공용 형태.
///   UpdateConsentGate 컴포넌트가 이 형태로 받아 팝업 노출을 판단한다(2026-07-22 작1).
/// </summary>
public sealed class UpdateStatusDto
{
    /// <summary>현재 설치된 ERP 버전(예: "1.2.34").</summary>
    public string? CurrentVersion { get; set; }

    /// <summary>설치버전보다 높은 새버전이 로컬에 적재돼 있으면 true.</summary>
    public bool UpdateAvailable { get; set; }

    /// <summary>적재된 새버전(예: "1.2.36"). UpdateAvailable=false 면 null.</summary>
    public string? LatestVersion { get; set; }

    /// <summary>업데이트 채널(Major/Normal/Emergency).</summary>
    public string? UpdateChannel { get; set; }

    /// <summary>팝업에 보여줄 안내 문구(manifest 발행값).</summary>
    public string? ConsentMessage { get; set; }

    // ── 20260929작3 절A2 — 응답 4필드 추가(기존 5필드 불변 · 설계 §4 · 갈래 F 와의 계약) ──

    /// <summary>
    /// 미완료 종류: none · first · later · requested · not_started · in_progress · interrupted · failed
    /// (<c>UpdateIssueJudge.Kind*</c>).
    /// </summary>
    public string? IssueKind { get; set; }

    /// <summary>고객 문구(설계 §7 매핑 결과만 · 워치독 detail 원문 비노출). none 이면 null.</summary>
    public string? IssueText { get; set; }

    /// <summary>[예]/[나중에]를 누를 수 있는 자리인가 = <c>MainPcOnlyAttribute.IsMainPc</c>.</summary>
    public bool CanRespond { get; set; }

    /// <summary>팝업이 필요한가 = kind ∈ first·later·not_started·interrupted·failed.</summary>
    public bool NeedsPrompt { get; set; }
}

/// <summary>고리2 업데이트 동의 요청 — tenant_id·user_id 는 JWT 클레임에서만(헌법 #2), 바디에 두지 않는다.</summary>
public sealed class UpdateConsentRequest
{
    /// <summary>동의 대상 새 버전(예: "2.0.0").</summary>
    public string UpdateVersion { get; set; } = string.Empty;

    /// <summary>"approve"(예) 또는 "reject"(나중에).</summary>
    public string Action { get; set; } = string.Empty;
}
