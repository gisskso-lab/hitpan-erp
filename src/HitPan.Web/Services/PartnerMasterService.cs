using System.Net.Http.Json;
using System.Text.Json;
using HitPan.Web.Models;
using Microsoft.Extensions.Logging;

namespace HitPan.Web.Services;

public sealed class PartnerMasterService(HttpClient http, ILogger<PartnerMasterService>? logger = null)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<List<PartnerListRow>> GetListAsync(
        string? search = null,
        string? type = null,
        CancellationToken ct = default)
    {
        try
        {
            var qs = new List<string>();
            if (!string.IsNullOrWhiteSpace(search))
            {
                qs.Add("search=" + Uri.EscapeDataString(search.Trim()));
            }

            if (!string.IsNullOrWhiteSpace(type))
            {
                qs.Add("type=" + Uri.EscapeDataString(type.Trim()));
            }

            var path = "api/partners" + (qs.Count > 0 ? "?" + string.Join("&", qs) : "");
            var list = await http.GetFromJsonAsync<List<PartnerListRow>>(path, JsonOptions, ct);
            return list ?? new List<PartnerListRow>();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[PartnerMasterService.GetListAsync] Error: {ex.Message}");
            return new List<PartnerListRow>();
        }
    }

    /// <summary>
    /// 서버 페이지네이션 버전 (2026-05-13 야간 신규).
    /// 기존 GetListAsync 유지 — ServerData 전환 시 이 메서드 사용.
    /// </summary>
    public async Task<PagedResponse<PartnerListRow>> GetListPagedAsync(
        int page, int pageSize,
        string? search = null,
        string? type = null,
        CancellationToken ct = default)
        => (await LoadListPagedAsync(page, pageSize, search, type, ct)).Data;

    /// <summary>업체 목록 한 쪽 + 받았는지(20261227 · DF-E-243-⑵ · 세부는 비공개). 못 받으면 Ok 가 거짓이고 자료는 비어 있다.</summary>
    public async Task<LoadResultModel<PagedResponse<PartnerListRow>>> LoadListPagedAsync(
        int page, int pageSize,
        string? search = null,
        string? type = null,
        CancellationToken ct = default)
    {
        try
        {
            var qs = new List<string>
            {
                "page=" + page,
                "pageSize=" + pageSize
            };
            if (!string.IsNullOrWhiteSpace(search))
                qs.Add("search=" + Uri.EscapeDataString(search.Trim()));
            if (!string.IsNullOrWhiteSpace(type))
                qs.Add("type=" + Uri.EscapeDataString(type.Trim()));

            var path = "api/partners/paged?" + string.Join("&", qs);
            var res = await http.GetFromJsonAsync<PagedResponse<PartnerListRow>>(path, JsonOptions, ct);
            // ⬛ [낡은 줄 · 20261227] return res ?? new PagedResponse<PartnerListRow>();
            return new(res is not null, res ?? new PagedResponse<PartnerListRow>());
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[PartnerMasterService.LoadListPagedAsync] Error: {ex.Message}");
            // ⬛ [낡은 줄 · 20261227] return new PagedResponse<PartnerListRow>();
            return new(false, new PagedResponse<PartnerListRow>());
        }
    }

    public async Task<PartnerDetailModel?> GetAsync(string id, CancellationToken ct = default)
    {
        try
        {
            return await http.GetFromJsonAsync<PartnerDetailModel>($"api/partners/{Uri.EscapeDataString(id)}", JsonOptions, ct);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[PartnerMasterService.GetAsync] Error: {ex.Message}");
            return null;
        }
    }

    public async Task<(bool ok, string? errorMessage)> CreateAsync(PartnerDetailModel model, CancellationToken ct = default)
    {
        try
        {
            using var res = await http.PostAsJsonAsync("api/partners", model, ct);
            if (!res.IsSuccessStatusCode)
            {
                var body = await res.Content.ReadAsStringAsync(ct);
                Console.WriteLine($"[PartnerMasterService.CreateAsync] {(int)res.StatusCode}: {body}");
                var msg = ExtractErrorMessage(body);
                return (false, msg);
            }
            return (true, null);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[PartnerMasterService.CreateAsync] Error: {ex.Message}");
            return (false, null);
        }
    }

    public async Task<(bool ok, string? errorMessage)> UpdateAsync(string id, PartnerDetailModel model, CancellationToken ct = default)
    {
        try
        {
            using var res = await http.PutAsJsonAsync($"api/partners/{Uri.EscapeDataString(id)}", model, ct);
            if (!res.IsSuccessStatusCode)
            {
                var body = await res.Content.ReadAsStringAsync(ct);
                Console.WriteLine($"[PartnerMasterService.UpdateAsync] {(int)res.StatusCode}: {body}");
                var msg = ExtractErrorMessage(body);
                return (false, msg);
            }
            return (true, null);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[PartnerMasterService.UpdateAsync] Error: {ex.Message}");
            return (false, null);
        }
    }

    private static string? ExtractErrorMessage(string body)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("message", out var msgEl))
                return msgEl.GetString();
        }
        catch { /* JSON이 아닌 응답 — 의도된 무시, 호출자가 기본 메시지 사용 */ }
        return null;
    }

    // ⬛ [낡은 줄 · 20261227] public async Task<bool> DeleteAsync(string id, CancellationToken ct = default) — 서버가 준 까닭을 버렸다.
    /// <summary>지운다. 막히면 서버가 준 까닭(무엇이 남았는지)을 함께 돌려준다(DF-E-032-—).</summary>
    public async Task<(bool ok, string? errorMessage)> DeleteAsync(string id, CancellationToken ct = default)
    {
        try
        {
            using var res = await http.DeleteAsync($"api/partners/{Uri.EscapeDataString(id)}", ct);
            if (!res.IsSuccessStatusCode)
            {
                var body = await res.Content.ReadAsStringAsync(ct);
                Console.WriteLine($"[PartnerMasterService.DeleteAsync] {(int)res.StatusCode}: {body}");
                return (false, ApiErrorText.Extract(body, (int)res.StatusCode));
            }
            return (true, null);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[PartnerMasterService.DeleteAsync] Error: {ex.Message}");
            return (false, null);
        }
    }

    public async Task<List<PartnerListRow>> SearchAsync(string query, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return new List<PartnerListRow>();
        }

        return await GetListAsync(query, null, ct);
    }

    /// <summary>
    /// AR Aging 연체 버킷 — 전 매출처 연체 현황 (`v_partner_aging_buckets` 뷰).
    /// 매출처 리스트 페이지 연체 컬럼·배지 표시용.
    /// </summary>
    /// <remarks>못 읽은 것 · 볼 권한 없음 · 연체 0건을 가른다(20261231).</remarks>
    public Task<(List<PartnerAgingRow> Items, bool Denied, bool Failed)> GetAgingAsync(CancellationToken ct = default)
        => DeniedAwareList.GetAsync<PartnerAgingRow>(http, "api/partners/aging", "PartnerMasterService.GetAgingAsync", ct, logger);
}

public sealed class PartnerAgingRow
{
    public string PartnerId { get; set; } = "";
    public string PartnerName { get; set; } = "";
    public int OpenInvoices { get; set; }
    public decimal Bucket0_30 { get; set; }
    public decimal Bucket31_60 { get; set; }
    public decimal Bucket61_90 { get; set; }
    public decimal Bucket90Plus { get; set; }
    public decimal TotalUnpaid { get; set; }

    /// <summary>20261230 결함 59 — 31일 이상 지난 명세서(또는 이월)에 받을 돈이 남아 있나. 대시보드의 「30일 경과」는 이것만 센다.</summary>
    public bool IsOver30Days => Bucket31_60 + Bucket61_90 + Bucket90Plus > 0m;
}
