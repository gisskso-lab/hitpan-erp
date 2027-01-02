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

    // 20270101 DF-E-228-⑷ — 따로 보내던 것을 아래 글 돌려주는 등록으로 돌렸다. 저장 번호를 안 보내면 서버가 받지 않는다.
    public async Task<bool> CreateCollectionAsync(CreateCollectionModel model, CancellationToken ct = default)
        => (await CreateCollectionWithMessageAsync(model, ct)).Ok;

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
        => (await CreatePaymentWithMessageAsync(model, ct)).Ok;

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

    /// <summary>
    /// 20261225 (DF-E-200-⑵ · CTO 조건) — <b>등록</b>의 답을 못 받았을 때 쓰는 글. 서버는 등록을 끝냈을 수 있어
    /// 안 됐다고 단정하지 않는다. 단정하면 다시 눌러 같은 돈이 두 번 들어간다. 삭제는 다시 해도 같아서 종전 글을 쓴다.
    /// </summary>
    public const string CreateUnknownError = "처리되었는지 확인하지 못했습니다. 이력을 먼저 본 뒤 없을 때만 다시 등록해 주세요.";

    /// <summary>
    /// 일괄 등록에서 일부가 안 됐을 때 알림 한 줄. 됐는지 모르는 건은 「실패」로 세지 않고 전표 번호를 모두 적는다
    /// — 앞의 다른 까닭에 가려지면 그 건을 확인 없이 다시 등록하게 된다. 앞서 누른 것이 이미 반영돼 있던 건(20270101)도 따로 세고 번호를 적는다.
    /// </summary>
    public static string BulkNotice(int success, IReadOnlyList<(string DocNo, string? Error)> notDone)
    {
        var unknown = notDone.Where(x => x.Error == CreateUnknownError).Select(x => x.DocNo).ToList();
        var already = notDone.Where(x => x.Error == ApiErrorText.AlreadyDoneText).Select(x => x.DocNo).ToList();
        var failed = notDone.Where(x => x.Error is not (CreateUnknownError or ApiErrorText.AlreadyDoneText)).ToList();
        var text = $"{success}건 성공";
        if (failed.Count > 0) text += $", {failed.Count}건 실패";
        if (already.Count > 0) text += $", {already.Count}건 이미 반영";
        if (unknown.Count > 0) text += $", {unknown.Count}건 확인 필요";
        text += ".";
        if (failed.Count > 0) text += $" {failed[0].DocNo}: {failed[0].Error}";
        if (already.Count > 0) text += $" {string.Join(", ", already)}: {ApiErrorText.AlreadyDoneText}";
        if (unknown.Count > 0) text += $" {string.Join(", ", unknown)}: {CreateUnknownError}";
        return text;
    }

    public Task<SaveResultModel> CreateCollectionWithMessageAsync(CreateCollectionModel model, CancellationToken ct = default)
        => CreateOnceAsync("api/collections", model, ct);

    public Task<SaveResultModel> DeleteCollectionWithMessageAsync(string id, CancellationToken ct = default)
        => SendWithMessageAsync(() => http.DeleteAsync($"api/collections/{Uri.EscapeDataString(id)}", ct), nameof(DeleteCollectionWithMessageAsync), FallbackSaveError, ct);

    public Task<SaveResultModel> CreatePaymentWithMessageAsync(CreatePaymentModel model, CancellationToken ct = default)
        => CreateOnceAsync("api/payments", model, ct);

    public Task<SaveResultModel> DeletePaymentWithMessageAsync(string id, CancellationToken ct = default)
        => SendWithMessageAsync(() => http.DeleteAsync($"api/payments/{Uri.EscapeDataString(id)}", ct), nameof(DeletePaymentWithMessageAsync), FallbackSaveError, ct);

    // 이 서비스는 화면을 옮겨도 남으므로 답을 못 받은 등록의 번호도 남는다.
    private readonly OneTimePost _once = new(http, logger);

    /// <summary>20270101 DF-E-228-⑷ — 등록은 저장 번호와 함께 보낸다. 답이 끊긴 뒤 같은 내용을 다시 눌러도 돈이 두 번 적히지 않는다.</summary>
    /// <returns>앞서 누른 것이 이미 돼 있으면 Ok 이고 글은 <see cref="ApiErrorText.AlreadyDoneText"/>. 화면은 그 글을 보인다.</returns>
    private async Task<SaveResultModel> CreateOnceAsync(string url, object model, CancellationToken ct)
    {
        var (ok, text) = await _once.SendAsync(url, model, CreateUnknownError, ct);
        return new SaveResultModel(ok, text == ApiErrorText.ServerUnreachableText ? FallbackSaveError : text);   // 서버에 못 닿은 답은 이 화면이 쓰던 글 그대로
    }

    /// <param name="noAnswerText">답을 못 받았을 때(끊김 · 시간초과 · 중간이 대신 답한 502 · 504 · 520 · 524) 쓰는 글.</param>
    private static async Task<SaveResultModel> SendWithMessageAsync(Func<Task<HttpResponseMessage>> send, string caller, string noAnswerText, CancellationToken ct)
    {
        try
        {
            using var r = await send();
            if (r.IsSuccessStatusCode) return new SaveResultModel(true, null);
            var body = await r.Content.ReadAsStringAsync(ct);
            Console.WriteLine($"[CollectionPaymentService.{caller}] {(int)r.StatusCode}: {body}");
            var status = (int)r.StatusCode;
            if (ApiErrorText.MayHaveReachedServer(status)) return new SaveResultModel(false, noAnswerText);
            // 서버에 못 닿은 답은 종전 글 그대로. 나머지는 견적 · 수주와 같은 읽기를 쓴다 — 영문 이름표가 화면에 안 뜬다.
            return new SaveResultModel(false, status is 521 or 522 or 523 or 530
                ? FallbackSaveError
                : ApiErrorText.Extract(body, status));
        }
        catch (HttpRequestException ex)
        {
            Console.WriteLine($"[CollectionPaymentService.{caller}] 연결 오류: {ex.Message}");
            return new SaveResultModel(false, noAnswerText);
        }
        catch (TaskCanceledException ex)
        {
            Console.WriteLine($"[CollectionPaymentService.{caller}] 취소·시간 초과: {ex.Message}");
            return new SaveResultModel(false, noAnswerText);
        }
    }

    // ⬛ [지운 함수 · 20261225] ExtractServerError — 영문 이름표를 그대로 돌려줬다. ApiErrorText.Extract 로 바꿨다.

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
