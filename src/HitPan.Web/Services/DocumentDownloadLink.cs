using System.Net.Http.Json;

namespace HitPan.Web.Services;

/// <summary>
/// 20261230 결함 98 — 엑셀 · PDF 내려받기 주소를 받는 한 곳(순수 C# · 시험이 실제로 부른다).
/// 주소를 못 받으면 까닭을 돌려준다. 부르는 쪽은 까닭이 있으면 새 창을 열지 않는다.
/// </summary>
public static class DocumentDownloadLink
{
    /// <returns>성공 = 주소(까닭은 null) · 실패 = 사람이 읽을 까닭(주소는 null).</returns>
    public static async Task<(string? Url, string? Error)> GetAsync(HttpClient http, string docType, string docId, string format)
    {
        try
        {
            using var res = await http.PostAsync($"api/documents/{docType}/{docId}/download-token", null).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode)
                return (null, ApiErrorText.Extract(await res.Content.ReadAsStringAsync().ConfigureAwait(false), (int)res.StatusCode));

            var token = (await res.Content.ReadFromJsonAsync<Issued>().ConfigureAwait(false))?.Token;
            return string.IsNullOrEmpty(token)
                ? (null, ApiErrorText.ServerUnreachableText)
                : (new Uri(http.BaseAddress!, $"api/documents/{docType}/{docId}/{format}?token={Uri.EscapeDataString(token)}").AbsoluteUri, null);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[DocLink] 내려받기 주소를 받지 못했습니다 — type={docType}: {ex.Message}");
            return (null, ApiErrorText.ServerUnreachableText);
        }
    }

    private sealed class Issued
    {
        public string? Token { get; set; }
    }
}
