using System.Collections.Concurrent;

namespace HitPan.Web.Services;

/// <summary>
/// 20261230 결함 97 — 권한 거절(403) 알림을 <b>한 번만</b> 보이기 위한 규칙(순수 C# · 시험이 실제로 부른다).
/// </summary>
/// <remarks>
/// 공통 처리기(<c>HitPanApiAuthHandler</c>)는 모든 403 을 알리고, 화면도 저장 실패 같은 글에 같은 까닭을 싣는다.
/// 그래서 같은 까닭이 두 번 떴다. 화면이 까닭을 담은 글을 띄우면 처리기의 알림을 거두고 화면의 글만 남긴다
/// (<see cref="HitPanSnackbar"/>). 화면이 아무 말도 안 하면 처리기의 알림이 남으므로 까닭이 사라지는 일은 없다.
/// </remarks>
public static class ForbiddenNotice
{
    /// <summary>처리기가 띄운 알림의 열쇠 앞머리. 뒤에 알림 글이 붙는다.</summary>
    public const string KeyPrefix = "hp-forbidden:";

    /// <summary>마지막 답이 거절이었던 조회 주소. 다시 받으면 지운다.</summary>
    private static readonly ConcurrentDictionary<string, byte> DeniedReads = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>조회(GET)의 답을 적어 둔다 — 목록을 빈 것으로 돌려주는 자리에서도 화면이 「0건」과 「볼 권한 없음」을 가른다.</summary>
    public static void Record(HttpMethod method, string path, bool forbidden)
    {
        if (method != HttpMethod.Get) return;
        if (forbidden) DeniedReads[Clean(path)] = 0;
        else DeniedReads.TryRemove(Clean(path), out _);
    }

    /// <summary>이 주소의 마지막 조회가 권한 때문에 거절됐나.</summary>
    public static bool IsDenied(string path) => DeniedReads.ContainsKey(Clean(path));

    private static string Clean(string path)
    {
        var end = path.IndexOf('?');
        return (end < 0 ? path : path[..end]).Trim('/');
    }

    /// <summary>
    /// .NET 이 만드는 403 영어 글을 까닭으로 바꾼다. 화면이 예외 글을 그대로 띄우는 자리에서 영어가 보이지 않게 한다.
    /// </summary>
    public static string Readable(string message, string? lastReason)
    {
        const string english = "Response status code does not indicate success: 403 (Forbidden).";
        return message.Contains(english, StringComparison.Ordinal)
            ? message.Replace(english, lastReason ?? ApiErrorText.ForbiddenText, StringComparison.Ordinal)
            : message;
    }

    /// <summary>화면이 띄우려는 글이 처리기가 이미 띄운 까닭을 담고 있으면 그 까닭들 — 처리기의 알림을 거둘 것.</summary>
    public static List<string> Repeated(string message, IEnumerable<string> shownReasons) =>
        shownReasons.Where(reason => message.Contains(reason, StringComparison.Ordinal)).ToList();
}
