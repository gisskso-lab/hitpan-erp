using System.Net;
using System.Net.Http.Json;

namespace HitPan.Web.Services;

/// <summary>
/// 결함 16 — 어음 · 카드 · 은행 · 경비 목록과 회계장부 읽기. 권한 거절(403)은 고장이 아니라 답이다:
/// 화면 아래 「오류가 발생했습니다」 띠를 켜는 오류 기록(<c>Console.Error</c>)을 남기지 않고 <c>Denied</c> 로 알려,
/// 화면이 「0건」이 아니라 「볼 권한이 없습니다」를 보이게 한다. 다른 실패는 오류로 남긴다.
/// </summary>
public static class DeniedAwareList
{
    /// <summary>목록 읽기. 못 읽었으면(<c>Failed</c>) 빈 목록이어도 「없다」는 뜻이 아니다(20261231).</summary>
    public static async Task<(List<T> Items, bool Denied, bool Failed)> GetAsync<T>(HttpClient http, string url, string what, CancellationToken ct)
    {
        var (items, denied) = await GetOneAsync<List<T>>(http, url, what, ct).ConfigureAwait(false);
        return (items ?? new(), denied, items is null && !denied);
    }

    /// <summary>한 덩어리 읽기. 못 읽으면 <c>Data</c> 가 null 이다 — 빈 것과 다르다.</summary>
    public static async Task<(T? Data, bool Denied)> GetOneAsync<T>(HttpClient http, string url, string what, CancellationToken ct) where T : class
    {
        try
        {
            using var res = await http.GetAsync(url, ct).ConfigureAwait(false);
            // 거절의 경고 기록과 까닭은 공통 처리기(HitPanApiAuthHandler)가 이미 남겼다.
            if (res.StatusCode == HttpStatusCode.Forbidden) return (null, true);
            res.EnsureSuccessStatusCode();
            return (await res.Content.ReadFromJsonAsync<T>(ct).ConfigureAwait(false), false);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[{what}] {ex.Message}");
            return (null, false);
        }
    }
}
