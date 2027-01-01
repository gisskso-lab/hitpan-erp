using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using HitPan.Web.Models;
using Microsoft.Extensions.Logging;
// 🔴 20260924작1 절C — 왕복 ②가 JS(hitpanMainPc.probe)를 부른다. 확장 메서드가 여기 산다.
using Microsoft.JSInterop;
using MudBlazor;

namespace HitPan.Web.Services;

public sealed class HitPanApiAuthHandler(
    HitPanProtectedLocalStorage storage,
    ISnackbar snackbar,
    Microsoft.JSInterop.IJSRuntime js,
    ILogger<HitPanApiAuthHandler> logger) : DelegatingHandler
{
    /// 기기 인증 번호를 실어 보내는 헤더 이름 (20260811작3 (A)).
    private const string DeviceKeyHeader = "X-HitPan-Device-Key";

    // 🔴 장비넘버 헤더 (20260816작2) — 인증번호가 없는 기기(메인PC)도 통과할 길.
    //   ⚠️ 서버 DeviceAuthMiddleware.DeviceIdHeader 와 **글자가 같아야** 한다.
    private const string DeviceIdHeader = "X-HitPan-Device-Id";

    /// <summary>
    /// 🔵 메인PC 「왕복 증명」 출입증 (20260922작2 절D).
    /// <para>⚠️ 서버 <c>MainPcOnlyAttribute.PassHeader</c> 와 <b>글자가 같아야 한다.</b>
    /// 한쪽만 바꾸면 자료관리가 조용히 안 열린다.</para>
    /// </summary>
    private const string MainPcPassHeader = "X-MainPc-Pass";
    // ⬛ [낡은 줄 · 20260928작2 절I 이전] `private static readonly SemaphoreSlim RefreshLock = new(1, 1);`
    //   이 핸들러 **혼자** 쓰던 잠금이었다 — `AuthTokenRefresher` 는 잠금 없이 같은 refresh 를 썼다.
    // 🔴 [지금] 두 갱신 자리가 `RefreshGate.Lock` **하나**를 나눠 쓴다(탭 안) + `RefreshTabLock`(탭 사이).

    /// <summary>
    /// 🔴 20260924작1 절C — 403 <c>main_pc_only</c> 1회 자동 재왕복.
    /// </summary>
    /// <remarks>
    /// <b>static</b> 이다 — 핸들러는 요청마다 새로 만들어질 수 있는데, 쿨다운은
    /// <b>브라우저 전체</b>에 하나여야 의미가 있다(안 그러면 매 요청이 자기만의 쿨다운을 갖는다).
    /// </remarks>
    private static readonly MainPcRetryCoordinator MainPcRetry = new(() => DateTimeOffset.UtcNow);

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var path = request.RequestUri?.AbsolutePath ?? string.Empty;
        var skipBearer = path.Contains("/api/auth/login", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/api/auth/refresh", StringComparison.OrdinalIgnoreCase);

        if (!skipBearer)
        {
            await AttachTokenAsync(request).ConfigureAwait(false);
            await AttachDeviceKeyAsync(request).ConfigureAwait(false);
        }

        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);

        // ── 진범 #22 전역 봉합 (2026-06-19) ──
        // AccessToken 15분 만료 → 모든 API 호출이 401. 기존엔 마이그 status 폴링만 수동 처리해
        // 미리보기·시작·챗봇 등은 401로 그대로 죽었다(사장님 "사장이 일일이 확인해야 에러 안 뜬다").
        // 핸들러 레벨에서 401 1회 자동 refresh + 원요청 재시도 → 모든 화면 토큰 만료 영구 봉합.
        // refresh/login 경로는 skipBearer 로 제외되어 무한루프 없음.
        if (response.StatusCode == HttpStatusCode.Unauthorized && !skipBearer)
        {
            logger.LogWarning("401 Unauthorized on {Method} {Path} — 토큰 자동 재발급을 시도합니다.",
                request.Method, path);

            // 진범 봉합 (2026-06-20, 2차 전수조사 AUTH-02): 이 요청이 들고 있던 AccessToken 을 기억해
            //   TryRefreshAsync 에 넘긴다. 락 진입 직후 토큰이 그새 바뀌어 있으면(=동시 401 중 다른 요청이
            //   이미 회전 완료) refresh 를 건너뛰고 즉시 재시도 → 불필요한 이중 회전·토큰 churn 방지.
            var tokenAt401 = await storage.GetAsync<string>(AuthStorageKeys.AccessToken).ConfigureAwait(false);
            // 🔴 20260928작2 절I — 답이 셋이다: 성공(저장·남이 돌림) · 지움 · **유지**(서버에 못 닿음).
            var decision = await TryRefreshAsync(tokenAt401.Success ? tokenAt401.Value : null, cancellationToken)
                .ConfigureAwait(false);
            var refreshed = decision is RefreshDecision.Saved or RefreshDecision.OtherTabRotated;
            if (refreshed)
            {
                // HttpRequestMessage 는 1회용 — 동일 요청을 복제해 새 토큰으로 재시도.
                var retry = await CloneRequestAsync(request).ConfigureAwait(false);
                await AttachTokenAsync(retry).ConfigureAwait(false);

                response.Dispose();
                response = await base.SendAsync(retry, cancellationToken).ConfigureAwait(false);
            }
            else if (decision == RefreshDecision.Keep)
            {
                // 🔴 20260928작2 절I — 서버에 닿지 못했다(5xx·502·연결 실패·시간 초과). **토큰을 지우지 않는다.**
                //   ⬛ 종전엔 이 경우도 아래 갈래로 떨어져 토큰을 지우고 「로그인이 만료되었습니다」를 띄웠다 ⇒
                //     회선이 잠깐 끊겨도 로그인이 사라지고, 다시 들어오려 하면 자기 접속에 막혔다(409).
                logger.LogWarning("토큰 재발급이 서버에 닿지 못했습니다 — 저장된 로그인은 그대로 둡니다.");
                // 🔴 20260928작2 절W — 돌려주는 원래 401 에 「갱신 못 닿음」 표식만 단다(상태·본문 그대로).
                //   로그아웃 판정(LogoutGate)이 이 401 을 「서버가 거절함 = 완료」로 잘못 읽지 않게 한다.
                LogoutGate.MarkIfRefreshUnreached(response, decision);
                // ⬛ [낡은 안내 · 개정3 절R] TryClaimOfflineNotice 30초 창만 — 끝없이 되풀이됐다.
                // 🔴 개정3 절R — 연속 「유지」 상한(3회 AND 60초)이면 상한 안내 한 번(닫을 때까지) · 그 뒤 30초 안내 멈춤.
                ShowKeepNotice(snackbar);
            }
            else if (tokenAt401.Success && !string.IsNullOrEmpty(tokenAt401.Value))
            {
                // 봉합 (2026-06-20, AUTH-03): 토큰을 들고 있었는데 자동 재발급이 최종 실패(RefreshToken
                //   만료/무효) → 세션이 끝난 것. 종전엔 원래 401 을 조용히 돌려줘 화면이 '이유 없이' 죽었다.
                //   403 처리와 대칭으로, 저장 토큰을 정리하고 사용자에게 재로그인을 정직하게 안내한다.
                //   (AuthStateProvider 가 다음 네비게이션에서 Anonymous→/login 으로 보낸다.)
                // ⬛ [낡은 지움 · 개정3 절S] 여기서 DeleteAsync 세 칸(비교 없이). 🔴 지금은 `TryRefreshAsync` 의 Clear 갈래가
                //   잠금 안에서 **보낸 refresh 와 같을 때만** 지우고 온다(달랐으면 OtherTabRotated 로 와서 이 갈래에 안 온다).
                snackbar.Add("로그인이 만료되었습니다. 다시 로그인해주세요.", Severity.Warning);
            }
        }

        // §절대원칙 #19 — 403은 "서버 오류"가 아닌 "권한 없음"으로 사용자에게 정직하게 알린다.
        if (response.StatusCode == HttpStatusCode.Forbidden)
        {
            // 기기 인증이 안 된 경우인지 먼저 가른다 (20260811작3 (A)).
            //   권한 부족과 기기 미인증은 **다른 일**이다. 같은 문구로 뭉뚱그리면
            //   직원이 "권한을 달라" 고 엉뚱한 요청을 한다.
            if (await IsDeviceAuthDeniedAsync(response).ConfigureAwait(false))
            {
                logger.LogWarning("기기 미인증으로 차단됨: {Method} {Path}", request.Method, path);
                DeviceAuthState.MarkBlocked();
            }
            // DF-E-323-⑷ — 약관 상태를 확인하지 못해 본 화면이 열렸는데 서버는 미동의로 거절했다. 「권한 없음」이 아니라 약관 화면으로 보낸다.
            //   보내는 일은 약관 문이 한다. 문이 없는 화면(약관 · 로그인)이면 아래 평소 403 안내로 내려간다.
            else if (await IsTermsDeniedAsync(response).ConfigureAwait(false) && TermsDeniedSignal.Raise())
            {
                logger.LogWarning("약관 미동의로 차단됨 — 약관 화면으로 보냅니다: {Method} {Path}", request.Method, path);
            }
            // 🔴 20260924작1 절C — 401 재시도 **옆자리**. 출입증이 없거나 만료된 것뿐이면
            //   왕복을 한 바퀴 돌아 받아 오고 원요청을 한 번 더 보낸다.
            //   ⚠️ 여기서 잡히지 않으면 아래 평소 403 안내로 그대로 내려간다(#20 — 흐름을 끊지 않는다).
            else if (await MainPcRetryCoordinator
                         .IsMainPcDeniedAsync(response, LogMainPcRetry).ConfigureAwait(false))
            {
                var recovered = await MainPcRetry.TryRecoverAsync(
                    request,
                    (req, token) => base.SendAsync(req, token),
                    CloneRequestAsync,
                    async req =>
                    {
                        await AttachTokenAsync(req).ConfigureAwait(false);
                        await AttachDeviceKeyAsync(req).ConfigureAwait(false);
                    },
                    challenge => js.InvokeAsync<bool>("hitpanMainPc.probe", challenge).AsTask(),
                    pass => js.InvokeVoidAsync("hitpanMainPc.setPass", pass).AsTask(),
                    IsOwnerAsync,
                    LogMainPcRetry,
                    cancellationToken).ConfigureAwait(false);

                if (recovered is not null)
                {
                    response.Dispose();
                    response = recovered;
                }
                else
                {
                    // 🔴 스낵바를 띄우지 않는다 — **클라이언트 PC 에서는 이것이 정상**이다.
                    //   화면(MainPcOnly)이 이미 "자료보관 컴퓨터에서만" 이라고 말한다.
                    logger.LogWarning("자료보관 컴퓨터가 아니어서 막힘: {Method} {Path}", request.Method, path);
                }
            }
            else
            {
                logger.LogWarning("403 Forbidden on {Method} {Path}", request.Method, path);
                // 20261230 결함 97 — 서버가 준 까닭(어느 줄의 어느 칸)을 그대로 보인다. 까닭이 없으면 늘 쓰던 글(ApiErrorText.ForbiddenText).
                //   열쇠를 달아 두어, 화면이 같은 까닭을 보이면 이 알림은 거둔다(HitPanSnackbar) — 두 번 뜨지 않는다.
                var reason = await ForbiddenReasonAsync(response).ConfigureAwait(false);
                snackbar.Add(reason, Severity.Warning, key: ForbiddenNotice.KeyPrefix + reason);
            }
        }

        // 20261230 결함 97 — 목록을 빈 것으로 돌려주는 자리에서도 화면이 「0건」과 「볼 권한 없음」을 가를 수 있게 적어 둔다.
        ForbiddenNotice.Record(request.Method, path, response.StatusCode == HttpStatusCode.Forbidden);

        return response;
    }

    /// <summary>20261230 결함 97 — 거절 응답에서 사람이 읽을 까닭. 본문이 없거나 못 읽으면 늘 쓰던 글.</summary>
    private async Task<string> ForbiddenReasonAsync(HttpResponseMessage response)
    {
        try
        {
            return ApiErrorText.Extract(await response.Content.ReadAsStringAsync().ConfigureAwait(false), 403);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "거절 까닭 읽기 실패 — 늘 쓰던 글로 알립니다.");
            return ApiErrorText.ForbiddenText;
        }
    }

    /// <summary>
    /// 🔴 절C C-① — <b>대표(부모계정)인가.</b> 20260924작1 §9-5.
    /// </summary>
    /// <remarks>
    /// <para>
    /// 오늘 출입증을 받는 사람은 대표뿐이다(<c>MainPcGate.razor:126</c>). 그 표면을 그대로 유지한다 —
    /// 직원 화면에서 헛왕복을 돌면 <b>소음이자 표면 확대</b>다.
    /// </para>
    /// <para>
    /// ⚠️ <b>이것은 차단이 아니다.</b> 진짜 차단은 서버가 한다(Q-1 · <c>DeviceController</c> 의
    /// <c>mainpc-challenge</c>·<c>mainpc-verify</c>). 화면 판정은 <b>믿는 근거가 아니라 절약</b>이다.
    /// </para>
    /// <para>⚠️ 값은 <b>토큰 안</b>에서만 읽는다 — 어디서 받아 적지 않는다(#2 정신).</para>
    /// </remarks>
    private async Task<bool> IsOwnerAsync()
    {
        try
        {
            var token = await storage.GetAsync<string>(AuthStorageKeys.AccessToken).ConfigureAwait(false);
            if (!token.Success || string.IsNullOrWhiteSpace(token.Value)) return false;

            return ReadAccountType(token.Value!) == "tenant_admin";
        }
        catch (Exception ex)
        {
            // #15 — 못 읽었으면 **안 돈다.** 확인이 안 된 상태에서 왕복을 도는 쪽으로 실패하지 않는다.
            logger.LogDebug(ex, "대표 계정 여부를 확인하지 못했습니다 — 자료보관 컴퓨터 재확인을 건너뜁니다.");
            return false;
        }
    }

    /// <summary>JWT 본문에서 <c>account_type</c> 한 칸만 꺼낸다(서명은 서버가 본다).</summary>
    private static string? ReadAccountType(string jwt)
    {
        var parts = jwt.Split('.');
        if (parts.Length < 2) return null;

        var payload = parts[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + ((4 - (payload.Length % 4)) % 4), '=');

        using var doc = System.Text.Json.JsonDocument.Parse(Convert.FromBase64String(payload));
        return doc.RootElement.TryGetProperty("account_type", out var v) ? v.GetString() : null;
    }

    /// <summary>
    /// 절C 의 말할 자리 — <b>조용히 삼키지 않는다</b>(#15). 고객 화면에는 안 띄운다(정상 경로다).
    /// </summary>
    private void LogMainPcRetry(string message, Exception? ex)
    {
        if (ex is null) logger.LogDebug("{Message}", message);
        else logger.LogDebug(ex, "{Message}", message);
    }

    /// <summary>저장된 AccessToken 을 Authorization 헤더에 붙인다(없으면 그대로 통과).</summary>
    /// 이 403 이 "기기 인증이 안 됐다" 는 뜻인지 가른다 (20260811작3 (A)).
    ///
    ///   ⚠️ 응답 본문을 읽어도 원래 흐름이 깨지지 않게 한다 — 여기서 읽어버리면
    ///     화면 쪽에서 같은 본문을 다시 못 읽는다. 그래서 문자열로 받아 확인만 한다.
    private static async Task<bool> IsDeviceAuthDeniedAsync(HttpResponseMessage response)
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (string.IsNullOrEmpty(body)) return false;

            var isDeviceDenied = body.Contains("forbidden_device_auth", StringComparison.Ordinal);

            // 읽어버린 본문을 되돌려 놓는다 — 화면이 다시 읽을 수 있어야 한다.
            response.Content = new StringContent(body, Encoding.UTF8, "application/json");

            return isDeviceDenied;
        }
        catch
        {
            // 본문을 못 읽으면 기기 문제라고 단정하지 않는다 — 평소 403 으로 다룬다.
            return false;
        }
    }

    /// <summary>이 403 이 약관 미동의 거절인가. 본문은 읽어도 응답 안에 남아 화면이 다시 읽을 수 있다.</summary>
    private async Task<bool> IsTermsDeniedAsync(HttpResponseMessage response)
    {
        try
        {
            return TermsDeniedSignal.IsDenied(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "403 답을 읽지 못해 평소 권한 안내로 다룹니다.");
            return false;
        }
    }

    /// 이 기기가 받은 인증 번호를 요청에 실어 보낸다 (20260811작3 (A)).
    ///
    ///   대표가 승인하며 알려준 번호를 직원이 자기 화면에 넣어두면 여기서 매번 함께 간다.
    ///   서버는 그 번호를 저장된 것과 대조만 한다 — 추측하지 않는다.
    ///
    ///   ⚠️ 번호가 없어도 요청은 그대로 보낸다. 막을지 말지는 **서버가 정한다.**
    ///     여기서 미리 막으면 번호를 받으러 가는 길까지 함께 막힌다.
    private async Task AttachDeviceKeyAsync(HttpRequestMessage request)
    {
        try
        {
            var key = await js.InvokeAsync<string?>("hitpanDevice.getAuthKey", Array.Empty<object?>())
                .ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(key))
                request.Headers.TryAddWithoutValidation(DeviceKeyHeader, key);

            // 🔴 2026-08-16 20260816작2 봉합 — **장비넘버도 함께 보낸다.**
            //
            //   [무엇이 났나] 종전에는 인증번호만 보냈다. 그런데 **메인PC 는 인증번호를 받은 적이 없다** —
            //     그 번호는 대표가 *다른* 기기를 승인할 때 만들어지는 값이고,
            //     메인PC 는 서버가 스스로 등록하기 때문이다(MainPcRegistrationService).
            //     ⇒ 승인제를 켜자 **메인PC 가 자기 화면에서 막혔다.** 그 화면에서 풀어줄 사람은
            //       자기 자신이라 **스스로 못 빠져나온다**(사장님 실측 2026-08-16).
            //
            //   ⇒ 승인된 기기는 장비넘버만으로도 통과할 수 있어야 한다. 판정은 서버가 한다.
            var deviceId = await js.InvokeAsync<string?>("hitpanDevice.getDeviceId", Array.Empty<object?>())
                .ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(deviceId))
                request.Headers.TryAddWithoutValidation(DeviceIdHeader, deviceId);

            // 🔴 20260922작2 절D — 메인PC 출입증도 함께 보낸다.
            //
            //   [무엇을 푸나] 고객은 **도메인으로 접속한다.** 터널을 지나오면 서버가 보는 주소는
            //     외부 접속이든 메인PC 든 항상 127.0.0.1 이라 **IP 로는 메인PC 를 가릴 수 없다.**
            //     ⇒ 종전에는 도메인으로 여는 한 자료관리(백업·초기화·자료이관)가 **영영 안 열렸다.**
            //
            //   [무엇을 보내나] 브라우저가 **자기 PC 안의 히트판을 실제로 두드려** 받아 온 값이다.
            //     클라이언트 PC 에는 두드릴 히트판이 없어 애초에 받을 수 없다.
            //   ⚠️ 없으면 그냥 안 보낸다. 막을지 말지는 **서버가 정한다**(위 인증 번호와 같은 원칙).
            var mainPcPass = await js.InvokeAsync<string?>("hitpanMainPc.getPass", Array.Empty<object?>())
                .ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(mainPcPass))
                request.Headers.TryAddWithoutValidation(MainPcPassHeader, mainPcPass);
        }
        catch (Exception ex)
        {
            // 화면이 아직 안 떴을 때(사전 렌더링) 등 — 번호를 못 읽어도 요청은 진행한다.
            logger.LogDebug(ex, "기기 인증 번호를 읽지 못했습니다 — 번호 없이 진행합니다.");
        }
    }

    private async Task AttachTokenAsync(HttpRequestMessage request)
    {
        var token = await storage.GetAsync<string>(AuthStorageKeys.AccessToken);
        if (token.Success && !string.IsNullOrEmpty(token.Value))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);
        }
    }

    /// <summary>
    /// RefreshToken 으로 새 AccessToken/RefreshToken 을 발급받아 저장한다.
    /// 동시 401 이 몰려도 <c>RefreshGate.Lock</c>(탭 안)·<c>RefreshTabLock</c>(탭 사이)으로 1회만 회전.
    /// </summary>
    /// <remarks>
    /// ⬛ [낡은 계약 · 20260928작2 절I 이전] <c>bool</c> — 비 2xx·예외 전부 <c>false</c> ⇒ 호출부가 토큰을 지웠다.
    /// 🔴 [지금] <see cref="RefreshDecision"/> — 판정은 <c>RefreshGate.Decide</c> 한 곳(설계 §13-2 ③).
    /// 401 은 <b>보낸 refresh 가 아직 저장소에 있을 때만</b> 지움 · 5xx·연결 실패·시간 초과·예외는 <b>유지</b>.
    /// </remarks>
    /// <summary>
    /// 🔴 20260928작2 개정3 절R — 「유지」 안내 한 곳. 상한 안내는 닫을 때까지 남긴다.
    /// </summary>
    internal static void ShowKeepNotice(ISnackbar bar)
    {
        switch (RefreshGate.ClaimKeepNotice(DateTimeOffset.UtcNow))
        {
            case KeepNotice.Degraded:
                bar.Add(RefreshGate.DegradedNotice, Severity.Warning, o =>
                {
                    o.RequireInteraction = true;
                    o.ShowCloseIcon = true;
                });
                break;
            case KeepNotice.Offline:
                bar.Add(RefreshGate.OfflineNotice, Severity.Warning);
                break;
        }
    }

    private async Task<RefreshDecision> TryRefreshAsync(string? tokenAt401, CancellationToken ct)
    {
        await RefreshGate.Lock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await using var tabLock = await RefreshTabLock.AcquireAsync(js, logger).ConfigureAwait(false);

            // 더블체크(double-checked): 락 대기 중 다른 401 요청(또는 다른 탭)이 이미 토큰을 회전했으면
            //   저장된 AccessToken 이 401 시점과 달라진다 → 재발급 생략하고 새 토큰으로 즉시 재시도.
            if (!string.IsNullOrEmpty(tokenAt401))
            {
                var current = await storage.GetAsync<string>(AuthStorageKeys.AccessToken);
                if (current.Success && !string.IsNullOrEmpty(current.Value)
                    && !string.Equals(current.Value, tokenAt401, StringComparison.Ordinal))
                {
                    logger.LogInformation("토큰이 이미 다른 요청에 의해 갱신됨 — 재발급 생략하고 재시도.");
                    return RefreshDecision.OtherTabRotated;
                }
            }

            var refreshToken = await storage.GetAsync<string>(AuthStorageKeys.RefreshToken);
            if (!refreshToken.Success || string.IsNullOrEmpty(refreshToken.Value))
            {
                logger.LogWarning("RefreshToken 이 없어 자동 재발급 불가 — 재로그인 필요.");
                // 🔴 개정3 절S — 남은 칸 정리도 비교 함수로(보낸 것 없음 = 저장소가 비었을 때만 치운다).
                if (await storage.DeleteAuthIfRefreshIsAsync(null) == AuthRemoveResult.Rotated)
                {
                    return RefreshDecision.OtherTabRotated;
                }
                return RefreshDecision.Clear;
            }

            // refresh 호출은 skipBearer 경로 — base.SendAsync 로 직접 보낸다(Bearer 헤더 없이).
            int? status = null;
            LoginApiResponse? data = null;
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, "api/auth/refresh")
                {
                    Content = JsonContent.Create(new RefreshTokenRequestDto { RefreshToken = refreshToken.Value! })
                };

                using var resp = await base.SendAsync(req, ct).ConfigureAwait(false);
                status = (int)resp.StatusCode;
                if (resp.IsSuccessStatusCode)
                {
                    data = await resp.Content.ReadFromJsonAsync<LoginApiResponse>(cancellationToken: ct)
                        .ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or TimeoutException)
            {
                // 연결 실패·시간 초과 — 응답을 못 받았다(status = null ⇒ 유지).
                logger.LogWarning(ex, "토큰 재발급 요청이 서버에 닿지 못했습니다.");
            }

            var after = await storage.GetAsync<string>(AuthStorageKeys.RefreshToken);
            var decision = RefreshGate.Decide(status, refreshToken.Value, after.Success ? after.Value : null);

            switch (decision)
            {
                case RefreshDecision.Saved:
                    if (data is null || string.IsNullOrEmpty(data.AccessToken))
                    {
                        logger.LogWarning("토큰 재발급 응답이 비어있습니다 — 저장된 로그인은 그대로 둡니다.");
                        return RefreshDecision.Keep;
                    }

                    // ⬛ [낡은 순서 · 개정3 절S] access → refresh
                    // 🔴 개정3 절S — **refresh 먼저** → access(남의 탭 비교 틈을 줄인다).
                    if (!string.IsNullOrEmpty(data.RefreshToken))
                    {
                        await storage.SetAsync(AuthStorageKeys.RefreshToken, data.RefreshToken);
                    }
                    await storage.SetAsync(AuthStorageKeys.AccessToken, data.AccessToken);

                    logger.LogInformation("토큰 자동 재발급 성공 — 원요청을 재시도합니다.");
                    RefreshGate.RecordRefreshOutcome(RefreshDecision.Saved, DateTimeOffset.UtcNow);
                    return RefreshDecision.Saved;

                case RefreshDecision.OtherTabRotated:
                    logger.LogInformation("다른 탭이 먼저 토큰을 갱신했습니다 — 그 토큰으로 재시도합니다.");
                    RefreshGate.RecordRefreshOutcome(decision, DateTimeOffset.UtcNow);
                    return decision;

                case RefreshDecision.Clear:
                    logger.LogWarning("토큰 재발급 거절(status={Status}) — RefreshToken 만료/무효. 재로그인 필요.", status);
                    // 🔴 개정3 절S — 지움을 잠금 **안에서**, 보낸 값과 같을 때만(⬛ 종전: 잠금 밖 호출자가 비교 없이 지웠다).
                    if (await storage.DeleteAuthIfRefreshIsAsync(refreshToken.Value) == AuthRemoveResult.Rotated)
                    {
                        logger.LogInformation("지우기 직전에 다른 탭이 새 토큰을 썼습니다 — 그 토큰으로 재시도합니다.");
                        RefreshGate.RecordRefreshOutcome(RefreshDecision.OtherTabRotated, DateTimeOffset.UtcNow);
                        return RefreshDecision.OtherTabRotated;
                    }
                    RefreshGate.RecordRefreshOutcome(decision, DateTimeOffset.UtcNow);
                    return decision;

                default:
                    logger.LogWarning("토큰 재발급 실패(status={Status}) — 서버 문제로 보고 로그인은 그대로 둡니다.", status);
                    RefreshGate.RecordRefreshOutcome(RefreshDecision.Keep, DateTimeOffset.UtcNow);
                    return RefreshDecision.Keep;
            }
        }
        catch (Exception ex)
        {
            // 헌법 #15: 빈 catch 금지. ⬛ 종전엔 여기서 false(= 지움)였다 — 예외는 로그인이 끝났다는 증거가 아니다.
            logger.LogWarning(ex, "토큰 자동 재발급 중 예외 — 저장된 로그인은 그대로 둡니다.");
            return RefreshDecision.Keep;
        }
        finally
        {
            RefreshGate.Lock.Release();
        }
    }

    /// <summary>HttpRequestMessage 는 1회용이라 재시도 전 동일 내용으로 복제한다(헤더·본문 포함).</summary>
    private static async Task<HttpRequestMessage> CloneRequestAsync(HttpRequestMessage req)
    {
        var clone = new HttpRequestMessage(req.Method, req.RequestUri)
        {
            Version = req.Version
        };

        // 본문 복제(POST/PUT 마이그 요청 등) — 스트림은 이미 소비됐을 수 있어 바이트로 떠서 재구성.
        if (req.Content is not null)
        {
            var bytes = await req.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            var newContent = new ByteArrayContent(bytes);
            foreach (var h in req.Content.Headers)
            {
                newContent.Headers.TryAddWithoutValidation(h.Key, h.Value);
            }
            clone.Content = newContent;
        }

        // Authorization 외 헤더 복제(Authorization 은 AttachTokenAsync 가 새로 붙임).
        foreach (var h in req.Headers)
        {
            if (string.Equals(h.Key, "Authorization", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            clone.Headers.TryAddWithoutValidation(h.Key, h.Value);
        }

        foreach (var prop in req.Options)
        {
            clone.Options.Set(new HttpRequestOptionsKey<object?>(prop.Key), prop.Value);
        }

        return clone;
    }
}
