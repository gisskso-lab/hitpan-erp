using System.Net.Http.Json;
using HitPan.Web.Models;
using Microsoft.Extensions.Logging;

namespace HitPan.Web.Services;

/// <summary>수금·지급 API 클라이언트 서비스</summary>
public sealed class CollectionPaymentService(HttpClient http, ILogger<CollectionPaymentService> logger)
{
    // ── 20261225 (DF-E-229-⑷) — 「못 받음」과 「0건」을 가르는 조회 ──
    //   🔴 종전엔 어떤 실패든 빈 자료로 돌려줘 화면이 「미수금 없음」으로 그렸다. 못 받았으면 못 받았다고 알린다.

    /// <summary>자료를 못 받았을 때 화면에 보이는 글.</summary>
    public const string LoadFailedTitle = "자료를 불러오지 못했습니다";

    /// <summary>자료를 못 받았을 때 그 아래 안내.</summary>
    public const string LoadFailedHint = "잠시 후 다시 시도해 주세요. 계속되면 관리자에게 문의하세요.";

    /// <summary>못 받은 상태에서 엑셀 · 인쇄를 눌렀을 때 알림.</summary>
    public const string LoadFailedExport = "자료를 불러오지 못해 엑셀 · 인쇄를 할 수 없습니다. 다시 불러온 뒤 눌러 주세요.";

    private async Task<LoadResultModel<T>> LoadAsync<T>(string url, string caller, CancellationToken ct) where T : class, new()
    {
        try
        {
            var data = await http.GetFromJsonAsync<T>(url, ct);
            if (data is not null) return new LoadResultModel<T>(true, data);
            logger.LogWarning("수금 · 지급 자료 응답이 비어 있다: {Caller}", caller);
        }
        catch (OperationCanceledException ex) when (ct.IsCancellationRequested)
        {
            // 화면이 스스로 그만둔 요청이다(쪽 넘김 등) — 장애가 아니다.
            logger.LogDebug(ex, "수금 · 지급 자료 조회를 그만둠: {Caller}", caller);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "수금 · 지급 자료를 받지 못함: {Caller}", caller);
        }
        return new LoadResultModel<T>(false, new T());
    }

    // ── 수금 ──

    public async Task<List<CollectionModel>> GetCollectionsAsync(DateTime? from = null, DateTime? to = null, string? partnerId = null, CancellationToken ct = default)
    {
        var q = "api/collections?";
        if (from.HasValue) q += $"from={from:yyyy-MM-dd}&";
        if (to.HasValue) q += $"to={to:yyyy-MM-dd}&";
        if (!string.IsNullOrEmpty(partnerId)) q += $"partnerId={Uri.EscapeDataString(partnerId)}&";
        // ⬛ [낡은 줄 · 20261225] catch { return new(); } — 까닭을 남기지 않았다(헌법 #15).
        return (await LoadAsync<List<CollectionModel>>(q.TrimEnd('&', '?'), nameof(GetCollectionsAsync), ct)).Data;
    }

    /// <summary>
    /// 서버 페이지네이션 버전 (2026-05-13 야간 신규).
    /// 기존 GetCollectionsAsync 유지 — ServerData 전환 시 이 메서드 사용.
    /// </summary>
    public async Task<PagedResponse<CollectionModel>> GetCollectionsPagedAsync(
        int page, int pageSize,
        DateTime? from = null, DateTime? to = null, string? partnerId = null,
        CancellationToken ct = default)
        => (await LoadCollectionsPagedAsync(page, pageSize, from, to, partnerId, ct)).Data;

    /// <summary>수금 이력 한 쪽 + 받았는지(DF-E-229-⑷). 화면은 이것을 부른다.</summary>
    public Task<LoadResultModel<PagedResponse<CollectionModel>>> LoadCollectionsPagedAsync(
        int page, int pageSize,
        DateTime? from = null, DateTime? to = null, string? partnerId = null,
        CancellationToken ct = default)
    {
        var q = $"api/collections/paged?page={page}&pageSize={pageSize}";
        if (from.HasValue) q += $"&from={from:yyyy-MM-dd}";
        if (to.HasValue) q += $"&to={to:yyyy-MM-dd}";
        if (!string.IsNullOrEmpty(partnerId)) q += $"&partnerId={Uri.EscapeDataString(partnerId)}";
        return LoadAsync<PagedResponse<CollectionModel>>(q, nameof(LoadCollectionsPagedAsync), ct);
    }

    public async Task<bool> CreateCollectionAsync(CreateCollectionModel model, CancellationToken ct = default)
    {
        try { using var r = await http.PostAsJsonAsync("api/collections", model, ct); return r.IsSuccessStatusCode; }
        catch { return false; }
    }

    public async Task<bool> DeleteCollectionAsync(string id, CancellationToken ct = default)
    {
        try { using var r = await http.DeleteAsync($"api/collections/{Uri.EscapeDataString(id)}", ct); return r.IsSuccessStatusCode; }
        catch { return false; }
    }

    // ── 지급 ──

    public async Task<List<PaymentModel>> GetPaymentsAsync(DateTime? from = null, DateTime? to = null, string? partnerId = null, CancellationToken ct = default)
        => (await LoadPaymentsAsync(from, to, partnerId, ct)).Data;

    /// <summary>지급 이력 + 받았는지(DF-E-229-⑷). 화면은 이것을 부른다.</summary>
    public Task<LoadResultModel<List<PaymentModel>>> LoadPaymentsAsync(DateTime? from = null, DateTime? to = null, string? partnerId = null, CancellationToken ct = default)
    {
        var q = "api/payments?";
        if (from.HasValue) q += $"from={from:yyyy-MM-dd}&";
        if (to.HasValue) q += $"to={to:yyyy-MM-dd}&";
        if (!string.IsNullOrEmpty(partnerId)) q += $"partnerId={Uri.EscapeDataString(partnerId)}&";
        return LoadAsync<List<PaymentModel>>(q.TrimEnd('&', '?'), nameof(LoadPaymentsAsync), ct);
    }

    public async Task<bool> CreatePaymentAsync(CreatePaymentModel model, CancellationToken ct = default)
    {
        try { using var r = await http.PostAsJsonAsync("api/payments", model, ct); return r.IsSuccessStatusCode; }
        catch { return false; }
    }

    public async Task<bool> DeletePaymentAsync(string id, CancellationToken ct = default)
    {
        try { using var r = await http.DeleteAsync($"api/payments/{Uri.EscapeDataString(id)}", ct); return r.IsSuccessStatusCode; }
        catch { return false; }
    }

    // ── 20260915작1 3판 R4 — 서버 안내 문구를 돌려주는 등록·삭제 (기존 bool 메서드는 그대로 둔다 · #1) ──
    //   🔴 막는 것 ≠ 알려주는 것: 서버는 이월잔액 초과·기준일까지·방향·이관 줄 삭제를 400 {error} 로 거절한다.
    //      bool 만 돌리면 그 문구가 화면에 닿지 않는다 → 문구를 그대로 담아 돌려준다.

    /// <summary>서버가 문구를 못 보냈을 때(연결 끊김 등) 쓰는 기본 안내.</summary>
    public const string FallbackSaveError = "처리하지 못했습니다. 인터넷 연결을 확인한 뒤 다시 시도해 주세요.";

    public Task<SaveResultModel> CreateCollectionWithMessageAsync(CreateCollectionModel model, CancellationToken ct = default)
        => SendWithMessageAsync(() => http.PostAsJsonAsync("api/collections", model, ct), nameof(CreateCollectionWithMessageAsync), ct);

    public Task<SaveResultModel> DeleteCollectionWithMessageAsync(string id, CancellationToken ct = default)
        => SendWithMessageAsync(() => http.DeleteAsync($"api/collections/{Uri.EscapeDataString(id)}", ct), nameof(DeleteCollectionWithMessageAsync), ct);

    public Task<SaveResultModel> CreatePaymentWithMessageAsync(CreatePaymentModel model, CancellationToken ct = default)
        => SendWithMessageAsync(() => http.PostAsJsonAsync("api/payments", model, ct), nameof(CreatePaymentWithMessageAsync), ct);

    public Task<SaveResultModel> DeletePaymentWithMessageAsync(string id, CancellationToken ct = default)
        => SendWithMessageAsync(() => http.DeleteAsync($"api/payments/{Uri.EscapeDataString(id)}", ct), nameof(DeletePaymentWithMessageAsync), ct);

    private static async Task<SaveResultModel> SendWithMessageAsync(Func<Task<HttpResponseMessage>> send, string caller, CancellationToken ct)
    {
        try
        {
            using var r = await send();
            if (r.IsSuccessStatusCode) return new SaveResultModel(true, null);
            var body = await r.Content.ReadAsStringAsync(ct);
            Console.WriteLine($"[CollectionPaymentService.{caller}] {(int)r.StatusCode}: {body}");
            return new SaveResultModel(false, ExtractServerError(body) ?? FallbackSaveError);
        }
        catch (HttpRequestException ex)
        {
            Console.WriteLine($"[CollectionPaymentService.{caller}] 연결 오류: {ex.Message}");
            return new SaveResultModel(false, FallbackSaveError);
        }
        catch (TaskCanceledException ex)
        {
            Console.WriteLine($"[CollectionPaymentService.{caller}] 취소·시간 초과: {ex.Message}");
            return new SaveResultModel(false, FallbackSaveError);
        }
    }

    /// <summary>서버 응답 <c>{"error":"…"}</c>(GlobalExceptionMiddleware) 또는 <c>{"message":"…"}</c> 에서 문구를 꺼낸다.</summary>
    private static string? ExtractServerError(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return null;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object) return null;
            foreach (var name in new[] { "error", "message" })
            {
                if (doc.RootElement.TryGetProperty(name, out var el)
                    && el.ValueKind == System.Text.Json.JsonValueKind.String
                    && !string.IsNullOrWhiteSpace(el.GetString()))
                    return el.GetString();
            }
        }
        catch (System.Text.Json.JsonException ex)
        {
            Console.WriteLine($"[CollectionPaymentService.ExtractServerError] JSON 아닌 응답: {ex.Message}");
        }
        return null;
    }

    // ── 미수/미지급 정공법 (WS-20260427-04, 사장님 헌법 §20) ──

    public async Task<ReceivablesResponseModel> GetReceivablesAsync(CancellationToken ct = default)
        => (await LoadReceivablesAsync(ct)).Data;

    /// <summary>미수금 목록 + 받았는지(DF-E-229-⑷). 화면은 이것을 부른다.</summary>
    public Task<LoadResultModel<ReceivablesResponseModel>> LoadReceivablesAsync(CancellationToken ct = default)
        => LoadAsync<ReceivablesResponseModel>("api/finance/receivables", nameof(LoadReceivablesAsync), ct);

    public async Task<PayablesResponseModel> GetPayablesAsync(CancellationToken ct = default)
        => (await LoadPayablesAsync(ct)).Data;

    /// <summary>미지급금 목록 + 받았는지(DF-E-229-⑷). 화면은 이것을 부른다.</summary>
    public Task<LoadResultModel<PayablesResponseModel>> LoadPayablesAsync(CancellationToken ct = default)
        => LoadAsync<PayablesResponseModel>("api/finance/payables", nameof(LoadPayablesAsync), ct);
}
