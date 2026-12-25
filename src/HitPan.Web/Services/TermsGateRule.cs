namespace HitPan.Web.Services;

/// <summary>약관 문의 상태. 확인 중 · 막음(약관 화면으로) · 엶(안쪽 화면을 그림).</summary>
public enum TermsGateState
{
    /// <summary>답을 기다리는 중. 안쪽 화면은 아직 만들지 않는다.</summary>
    Checking,

    /// <summary>동의하지 않음. 안쪽 화면을 만들지 않고 약관 화면으로 보낸다.</summary>
    Blocked,

    /// <summary>동의함, 또는 확인 못 함. 안쪽 화면을 그린다(확인 못 함일 때도 서버 차단은 그대로 돈다).</summary>
    Open,
}

/// <summary><c>GET api/auth/terms/status</c> 의 답에서 약관 문과 약관 화면이 쓰는 칸.</summary>
public sealed class TermsGateAnswer
{
    public bool HasAgreed { get; set; }

    /// <summary>서버가 동의 기록을 읽지 못했다. 이때 <see cref="HasAgreed"/> 는 「미동의」가 아니라 「모름」이다.</summary>
    public bool CheckFailed { get; set; }

    /// <summary>지금 판에는 동의하지 않았지만 옛 판에 동의한 기록이 있다. 약관 화면이 다시 묻는 까닭을 보일 때만 쓴다(문 판정에는 안 쓴다).</summary>
    public bool HasOlderConsent { get; set; }
}

/// <summary>
/// 약관 문 판정 (DF-E-323-⑷ · DC-753 · PL-080). Blazor 의존이 없는 순수 C# — 시험이 직접 부른다(TermsConsentGateTests).
/// </summary>
/// <remarks>
/// 못 읽으면 연다. 서버도 못 읽으면 통과시키므로(TermsConsentMiddleware) 여기서만 막으면
/// 약관 기록을 읽을 수 없는 PC 의 고객이 약관 화면과 본 화면을 되풀이해 오간다.
/// </remarks>
public static class TermsGateRule
{
    /// <summary>기다림 상한. 넘으면 「확인 못 함」으로 보고 연다.</summary>
    public static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(5);

    /// <summary>연결이 끊겨 저장 요청이 서버에 닿지 못했을 때 고객이 읽는 글.</summary>
    public const string SaveNotConnectedText = "연결이 되지 않아 동의를 저장하지 못했습니다. 잠시 후 다시 눌러 주세요.";

    /// <summary>약관 화면이 동의 상태를 읽지 못했을 때 고객이 읽는 글. 이때도 동의는 누를 수 있다.</summary>
    public const string StatusUnknownText = "동의 여부를 확인하지 못했습니다. 이미 동의하셨어도 아래에서 다시 동의하시면 계속할 수 있습니다.";

    /// <summary>약관이 바뀌어 다시 동의를 받을 때 고객이 읽는 까닭 한 줄(DC-755).</summary>
    public const string ReconsentText = "유료 구독·환불 약관이 바뀌어 다시 동의를 받습니다. 베타 기간에는 요금을 청구하지 않습니다.";

    /// <summary>다시 동의받는 까닭을 보일 사람이면 그 글, 아니면 null(처음 동의하는 사람 · 이미 동의함 · 확인 못 함).</summary>
    public static string? ReconsentReason(TermsGateAnswer? answer)
        => answer is { HasAgreed: false, CheckFailed: false, HasOlderConsent: true } ? ReconsentText : null;

    /// <summary>답이 없으면(null) 확인 못 함.</summary>
    public static TermsGateState Decide(TermsGateAnswer? answer)
    {
        if (answer is null || answer.CheckFailed) return TermsGateState.Open;
        return answer.HasAgreed ? TermsGateState.Open : TermsGateState.Blocked;
    }

    /// <summary>
    /// 한 번 묻고 판정한다. 던지거나 <paramref name="limit"/> 안에 답이 없으면 「확인 못 함」.
    /// </summary>
    /// <param name="ask">
    /// 상태를 묻는 호출. 상한을 넘겨도 끊지 않는다. 이 요청이 토큰 재발급을 기다리는 중일 수 있고,
    /// 재발급까지 끊으면 서버는 새 토큰을 냈는데 화면은 못 받아 로그인이 풀린다.
    /// </param>
    /// <param name="onUnknown">확인 못 한 까닭을 남기는 자리(null = 시간 초과).</param>
    public static async Task<TermsGateState> AskAsync(
        Func<Task<TermsGateAnswer?>> ask,
        TimeSpan limit,
        Action<Exception?> onUnknown)
    {
        using var stop = new CancellationTokenSource();
        try
        {
            var asking = ask();
            if (await Task.WhenAny(asking, Task.Delay(limit, stop.Token)) != asking)
            {
                // 늦게 실패해도 관찰되지 않은 예외로 남지 않게 한다. 판정은 이미 「확인 못 함」이다.
                _ = asking.ContinueWith(t => _ = t.Exception, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                onUnknown(null);
                return Decide(null);
            }

            return Decide(await asking);
        }
        catch (Exception ex)
        {
            onUnknown(ex);
            return Decide(null);
        }
        finally
        {
            await stop.CancelAsync(); // 남은 시계만 놓는다(늦는 요청은 끊지 않는다)
        }
    }

    /// <summary>
    /// 동의 저장이 실패했을 때 고객이 읽는 글. 서버가 준 문장만 꺼내고, 웹 문서(중간 연결의 오류 화면)면 연결 글로 바꾼다.
    /// </summary>
    public static string SaveFailureText(string? body, int statusCode)
        => body?.TrimStart().StartsWith('<') == true ? SaveNotConnectedText : ApiErrorText.Extract(body, statusCode);
}

/// <summary>
/// 본 화면이 열린 뒤 서버가 「약관 미동의」로 거절했다는 신호 (DF-E-323-⑷). 요청 쪽(HitPanApiAuthHandler)이 알리고 약관 문이 듣는다.
/// </summary>
/// <remarks>
/// 듣는 쪽은 약관 문뿐이다. 약관 화면과 로그인 화면에는 문이 없어 거기서는 다시 보내지 않는다.
/// 약관 기록을 읽지 못한 서버는 거절하지 않고 통과시키므로 약관 표가 없는 PC 에서는 이 신호가 나지 않는다.
/// </remarks>
public static class TermsDeniedSignal
{
    public static event Action? Denied;

    /// <summary>403 답이 약관 미동의 거절인가(TermsConsentMiddleware 의 <c>error</c> 칸). 권한 없음 403 은 아니다.</summary>
    public static bool IsDenied(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return false;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object
                   && doc.RootElement.TryGetProperty("error", out var error)
                   && error.ValueKind == System.Text.Json.JsonValueKind.String
                   && error.GetString() == "forbidden_terms_consent";
        }
        catch (System.Text.Json.JsonException)
        {
            return false; // JSON 이 아닌 403(중간 연결의 오류 화면 등) — 평소 403 으로 다룬다
        }
    }

    /// <summary>듣는 문이 있으면 알리고 true. 없으면 false — 부르는 쪽이 평소 403 안내를 한다.</summary>
    public static bool Raise()
    {
        var listeners = Denied;
        listeners?.Invoke();
        return listeners is not null;
    }
}
