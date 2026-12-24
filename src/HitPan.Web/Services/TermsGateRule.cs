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

/// <summary><c>GET api/auth/terms/status</c> 의 답에서 문이 쓰는 두 칸.</summary>
public sealed class TermsGateAnswer
{
    public bool HasAgreed { get; set; }

    /// <summary>서버가 동의 기록을 읽지 못했다. 이때 <see cref="HasAgreed"/> 는 「미동의」가 아니라 「모름」이다.</summary>
    public bool CheckFailed { get; set; }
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

    /// <summary>답이 없으면(null) 확인 못 함.</summary>
    public static TermsGateState Decide(TermsGateAnswer? answer)
    {
        if (answer is null || answer.CheckFailed) return TermsGateState.Open;
        return answer.HasAgreed ? TermsGateState.Open : TermsGateState.Blocked;
    }

    /// <summary>
    /// 한 번 묻고 판정한다. 던지거나 <paramref name="limit"/> 안에 답이 없으면 「확인 못 함」.
    /// </summary>
    /// <param name="ask">상태를 묻는 호출. 취소를 안 들어도 상한은 지켜진다.</param>
    /// <param name="onUnknown">확인 못 한 까닭을 남기는 자리(null = 시간 초과).</param>
    public static async Task<TermsGateState> AskAsync(
        Func<CancellationToken, Task<TermsGateAnswer?>> ask,
        TimeSpan limit,
        Action<Exception?> onUnknown)
    {
        using var stop = new CancellationTokenSource();
        try
        {
            var asking = ask(stop.Token);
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
            await stop.CancelAsync(); // 남은 기다림(시계 또는 늦는 요청)을 놓는다
        }
    }

    /// <summary>
    /// 동의 저장이 실패했을 때 고객이 읽는 글. 서버가 준 문장만 꺼내고, 웹 문서(중간 연결의 오류 화면)면 연결 글로 바꾼다.
    /// </summary>
    public static string SaveFailureText(string? body, int statusCode)
        => body?.TrimStart().StartsWith('<') == true ? SaveNotConnectedText : ApiErrorText.Extract(body, statusCode);
}
