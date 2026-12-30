using System.Net.Http.Json;
using HitPan.Web.Models;

namespace HitPan.Web.Services;

/// <summary>팩스 API 클라이언트 (20260821작1 W3). EmailClientService 와 동일 골격.</summary>
public sealed class FaxClientService(HttpClient http)
{
    public async Task<FaxSettingsModel> GetSettingsAsync(CancellationToken ct = default)
    {
        try { return await http.GetFromJsonAsync<FaxSettingsModel>("api/fax/settings", ct).ConfigureAwait(false) ?? new(); }
        catch (Exception ex) { Console.Error.WriteLine($"[Fax.GetSettings] {ex.Message}"); return new(); }
    }

    public async Task<bool> UpdateSettingsAsync(UpdateFaxSettingsModel req, CancellationToken ct = default)
    {
        try { using var res = await http.PutAsJsonAsync("api/fax/settings", req, ct).ConfigureAwait(false); return res.IsSuccessStatusCode; }
        catch (Exception ex) { Console.Error.WriteLine($"[Fax.UpdateSettings] {ex.Message}"); return false; }
    }

    public async Task<TestFaxResultModel> TestConnectionAsync(CancellationToken ct = default)
    {
        try
        {
            using var res = await http.PostAsync("api/fax/settings/test", null, ct).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode)
                return new TestFaxResultModel { Success = false, Error = ApiErrorText.Extract(await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false), (int)res.StatusCode) };
            return await res.Content.ReadFromJsonAsync<TestFaxResultModel>(cancellationToken: ct).ConfigureAwait(false) ?? new();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[Fax.TestConnection] {ex.Message}");
            return new TestFaxResultModel { Success = false, Error = ApiErrorText.ServerUnreachableText }; // 내려받기와 같은 글
        }
    }

    public async Task<SendFaxResultModel> SendDocumentAsync(SendFaxModel req, CancellationToken ct = default)
    {
        try
        {
            using var res = await http.PostAsJsonAsync("api/fax/send", req, ct).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode) // 결함 98 — 서버가 준 까닭을 그대로
                return new SendFaxResultModel { Success = false, Error = ApiErrorText.ExtractOr(ApiErrorText.SendUnknownText, await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false), (int)res.StatusCode) };
            return await res.Content.ReadFromJsonAsync<SendFaxResultModel>(cancellationToken: ct).ConfigureAwait(false) ?? new();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[Fax.SendDocument] {ex.Message}");
            return new SendFaxResultModel { Success = false, Error = ApiErrorText.SendUnknownText }; // 이미 갔을 수 있어 「다시 시도」라고 하지 않는다
        }
    }

    public async Task<List<FaxHistoryModel>> GetHistoryAsync(string? documentType = null, int limit = 100, CancellationToken ct = default)
    {
        try
        {
            var url = $"api/fax/history?limit={limit}";
            if (!string.IsNullOrWhiteSpace(documentType)) url += $"&documentType={Uri.EscapeDataString(documentType)}";
            return await http.GetFromJsonAsync<List<FaxHistoryModel>>(url, ct).ConfigureAwait(false) ?? new();
        }
        catch (Exception ex) { Console.Error.WriteLine($"[Fax.GetHistory] {ex.Message}"); return new(); }
    }
}
