using System.Text.Json;
using HitPan.Contracts.Idempotency;

namespace HitPan.Web.Services;

/// <summary>
/// 두 번 되면 안 되는 일(BOM 생산 · 해체, 재고 이송 · 실사, 수금 · 지급 등록)을 요청 번호와 함께 보낸다(20270101).
/// 답을 받지 못했으면 그 번호를 들고 있다가, 같은 내용을 다시 누를 때 같은 번호로 보낸다. 그래서 서버가 두 번 하지 않는다.
/// 화면이 떠 있는 동안 같은 것을 써야 하므로 누를 때마다 새로 만들지 않는다.
/// </summary>
public sealed class OneTimePost(HttpClient http, ILogger? logger = null)
{
    private readonly Dictionary<string, string> _unanswered = new(StringComparer.Ordinal);

    /// <summary>이 내용으로 보낸 것 가운데 답을 못 받은 것이 있는가.</summary>
    public bool IsUnanswered(string url, object payload) => _unanswered.ContainsKey(Work(url, payload));

    private static string Work(string url, object payload) => url + "|" + JsonSerializer.Serialize(payload);

    /// <returns>됐으면 (true, null). 앞서 누른 것이 이미 돼 있으면 (true, <see cref="ApiErrorText.AlreadyDoneText"/>). 아니면 (false, 화면에 보일 글).</returns>
    public async Task<(bool Ok, string? Text)> SendAsync(string url, object payload, string unknown, CancellationToken ct = default)
    {
        var work = Work(url, payload);
        if (!_unanswered.TryGetValue(work, out var key)) _unanswered[work] = key = Guid.NewGuid().ToString("N");
        try
        {
            using var res = await http.PostSaveAsync(url, payload, key, ct: ct);
            var status = (int)res.StatusCode;
            if (res.IsSuccessStatusCode)
            {
                _unanswered.Remove(work);
                return (true, res.Headers.Contains(IdempotencyConstants.ReplayedHeaderName) ? ApiErrorText.AlreadyDoneText : null);
            }
            if (status == 409) return (false, unknown);   // 앞서 누른 것을 아직 처리하고 있다
            if (status is 400 or 404 or 422) _unanswered.Remove(work);   // 일을 보고 거절했으면 앞의 것도 안 된 것이다. 401 · 403 · 429는 일을 보기 전에 막은 것이라 모른다
            return (false, ApiErrorText.ExtractOr(unknown, await res.Content.ReadAsStringAsync(ct), status));
        }
        catch (Exception ex)
        {
            if (logger is null) Console.Error.WriteLine($"[OneTimePost] {url} 의 답을 받지 못했습니다: {ex.Message}");
            else logger.LogWarning(ex, "{Url} 의 답을 받지 못했습니다.", url);
            return (false, unknown);
        }
    }
}
