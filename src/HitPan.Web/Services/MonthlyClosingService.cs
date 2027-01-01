using System.Net.Http.Json;
using HitPan.Web.Models;
using Microsoft.Extensions.Logging;

namespace HitPan.Web.Services;

/// <summary>월마감 API 클라이언트</summary>
public sealed class MonthlyClosingService(HttpClient http, ILogger<MonthlyClosingService>? logger = null)
{
    public Task<(List<MonthlyClosingModel> Items, bool Denied, bool Failed)> GetStatusAsync(CancellationToken ct = default)
        => DeniedAwareList.GetAsync<MonthlyClosingModel>(http, "api/monthly-closing", "MonthlyClosingService.GetStatusAsync", ct, logger);

    // 결함 15 — 종전엔 되고 안 되고만 돌려줘 화면이 까닭을 짐작해 적었다. 이제 서버가 준 까닭을 함께 돌려준다.
    public Task<(bool Ok, string? Error)> CloseAsync(string yearMonth, string? memo = null, CancellationToken ct = default) =>
        PostAsync("api/monthly-closing/close", new { yearMonth, memo }, ct);

    public Task<(bool Ok, string? Error)> ReopenAsync(string yearMonth, string reason, CancellationToken ct = default) =>
        PostAsync("api/monthly-closing/reopen", new { yearMonth, reason }, ct);

    private async Task<(bool Ok, string? Error)> PostAsync(string url, object body, CancellationToken ct)
    {
        try
        {
            using var r = await http.PostAsJsonAsync(url, body, ct);
            return r.IsSuccessStatusCode
                ? (true, null)
                : (false, ApiErrorText.Extract(await r.Content.ReadAsStringAsync(ct), (int)r.StatusCode));
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "월마감 요청 실패({Url})", url);
            return (false, ApiErrorText.ServerUnreachableText);
        }
    }
}
