using System.Net.Http.Json;
using System.Text.Json;
using HitPan.Contracts.Idempotency;

namespace HitPan.Web.Services;

/// <summary>새 전표의 저장을 그 전표의 저장 번호와 함께 보낸다(20270101). 답이 끊긴 뒤 다시 눌러도 같은 번호가 가서 서버가 첫 답을 돌려준다.</summary>
public static class SaveKeyPost
{
    public static async Task<HttpResponseMessage> PostSaveAsync<T>(
        this HttpClient http, string url, T body, string saveKey, JsonSerializerOptions? options = null, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body, options: options) };
        request.Headers.Add(IdempotencyConstants.HeaderName, saveKey);
        return await http.SendAsync(request, ct);
    }
}
