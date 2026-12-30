using System.Net.Http.Json;

namespace HitPan.Web.Services;

/// <summary>재고 이송 한 건을 보내고, 안 됐으면 화면에 보일 글을 돌려준다(20261231 결함 89).</summary>
public sealed class StockTransferApi(HttpClient http, ILogger logger)
{
    /// <returns>됐으면 null, 아니면 화면에 보일 글.</returns>
    public async Task<string?> SendAsync(object payload, CancellationToken ct = default)
    {
        try
        {
            using var resp = await http.PostAsJsonAsync("api/stock/transfer", payload, ct);
            if (resp.IsSuccessStatusCode) return null;
            return ApiErrorText.ExtractOr(ApiErrorText.TransferUnknownText, await resp.Content.ReadAsStringAsync(ct), (int)resp.StatusCode);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "재고 이송의 답을 받지 못했습니다.");
            return ApiErrorText.TransferUnknownText; // 이미 옮겨졌을 수 있다. 「다시 시도」라고 하면 두 번 옮긴다
        }
    }
}
