using System.Net.Http.Json;
using HitPan.Web.Models;
using Microsoft.Extensions.Logging;

namespace HitPan.Web.Services;

public class SpecialPriceService
{
    private readonly HttpClient _http;
    private readonly ILogger<SpecialPriceService> _logger;

    public SpecialPriceService(HttpClient http, ILogger<SpecialPriceService> logger)
    {
        _http = http;
        _logger = logger;
    }

    public async Task<List<SpecialPriceItem>> GetAsync(string partnerId)
        => await TryGetAsync(partnerId) ?? new List<SpecialPriceItem>();

    /// <summary>목록을 받는다. 못 받았으면 <c>null</c> — 화면이 「0건」과 가르고 적은 값을 지우지 않는다(20261230 결함 97).</summary>
    public async Task<List<SpecialPriceItem>?> TryGetAsync(string partnerId)
    {
        try
        {
            return await _http.GetFromJsonAsync<List<SpecialPriceItem>>(
                       "api/partners/" + partnerId + "/special-prices")
                   ?? new List<SpecialPriceItem>();
        }
        catch (Exception ex)
        {
            // 봉합 (2026-06-23, 17차 #15): silent swallow 금지 — 통신 실패 추적용 로그.
            _logger.LogWarning(ex, "특별단가 조회 실패 (partnerId={PartnerId})", partnerId);
            return null;
        }
    }

    public async Task<bool> SaveAsync(string partnerId, SpecialPriceUpsertDto dto)
        => await SaveWithMessageAsync(partnerId, dto) is null;

    /// <summary>한 줄을 저장한다. 됐으면 <c>null</c>, 막혔거나 끊겼으면 화면에 보일 까닭(20261230 결함 97).</summary>
    public async Task<string?> SaveWithMessageAsync(string partnerId, SpecialPriceUpsertDto dto)
    {
        try
        {
            using var res = await _http.PostAsJsonAsync(
                "api/partners/" + partnerId + "/special-prices", dto);
            return await ReasonAsync(res);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "특별단가 저장 실패 (partnerId={PartnerId})", partnerId);
            return ApiErrorText.ServerUnreachableText;
        }
    }

    public async Task<bool> DeleteAsync(string partnerId, string itemId)
        => await DeleteWithMessageAsync(partnerId, itemId) is null;

    private static async Task<string?> ReasonAsync(HttpResponseMessage res) =>
        res.IsSuccessStatusCode
            ? null
            : ApiErrorText.Extract(await res.Content.ReadAsStringAsync(), (int)res.StatusCode);

    /// <summary>한 줄을 지운다. 됐으면 <c>null</c>, 막혔거나 끊겼으면 화면에 보일 까닭(20261230 결함 97).</summary>
    public async Task<string?> DeleteWithMessageAsync(string partnerId, string itemId)
    {
        try
        {
            using var res = await _http.DeleteAsync(
                "api/partners/" + partnerId + "/special-prices/" + itemId);
            return await ReasonAsync(res);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "특별단가 삭제 실패 (partnerId={PartnerId}, itemId={ItemId})", partnerId, itemId);
            return ApiErrorText.ServerUnreachableText;
        }
    }
}
