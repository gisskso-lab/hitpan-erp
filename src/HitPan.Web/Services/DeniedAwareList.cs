using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;

namespace HitPan.Web.Services;

/// <summary>
/// 결함 16 — 어음 · 카드 · 은행 · 경비 목록과 회계장부 읽기. 권한 거절(403)은 고장이 아니라 답이다:
/// 화면 아래 「오류가 발생했습니다」 띠를 켜는 오류 기록(<c>Console.Error</c>)을 남기지 않고 <c>Denied</c> 로 알려,
/// 화면이 「0건」이 아니라 「볼 권한이 없습니다」를 보이게 한다. 다른 실패는 오류로 남긴다.
/// </summary>
/// <remarks>
/// 다른 실패는 <c>Console.Error</c> 로 남아 화면 아래 오류 띠를 켠다. 띠를 켜지 않기로 한 자리(첫 화면 · 매입현황)는
/// <c>log</c> 를 넘겨 경고로만 남긴다.
/// </remarks>
public static class DeniedAwareList
{
    /// <summary>못 읽은 채 누른 엑셀 · 인쇄를 멈출 때의 글(20261231).</summary>
    public const string ExportFailedText = "불러오지 못해 내보내지 않았습니다. [조회]를 다시 눌러 주세요.";
    public const string ExportDeniedText = "볼 권한이 없어 내보내지 않았습니다.";

    /// <summary>엑셀 · 인쇄를 멈출 까닭. 제대로 읽었으면(0건 포함) null.</summary>
    public static string? ExportStop(bool denied, bool failed) => denied ? ExportDeniedText : failed ? ExportFailedText : null;

    /// <summary>목록 읽기. 못 읽었으면(<c>Failed</c>) 빈 목록이어도 「없다」는 뜻이 아니다(20261231).</summary>
    public static async Task<(List<T> Items, bool Denied, bool Failed)> GetAsync<T>(HttpClient http, string url, string what, CancellationToken ct, ILogger? log = null)
    {
        var (items, denied) = await GetOneAsync<List<T>>(http, url, what, ct, log).ConfigureAwait(false);
        return (items ?? new(), denied, items is null && !denied);
    }

    /// <summary>한 덩어리 읽기. 못 읽으면 <c>Data</c> 가 null 이다 — 빈 것과 다르다.</summary>
    public static async Task<(T? Data, bool Denied)> GetOneAsync<T>(HttpClient http, string url, string what, CancellationToken ct, ILogger? log = null) where T : class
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
            if (log is null) Console.Error.WriteLine($"[{what}] {ex.Message}");
            else log.LogWarning(ex, "[{What}] 읽지 못했습니다.", what);
            return (null, false);
        }
    }
}
