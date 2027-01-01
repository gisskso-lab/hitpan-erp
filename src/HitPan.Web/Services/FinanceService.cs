using System.Net.Http.Json;
using HitPan.Web.Models;

namespace HitPan.Web.Services;

/// <summary>경리·세무 API 클라이언트</summary>
public sealed class FinanceClientService(HttpClient http)
{
    // 현금출납장
    /// <summary>현금출납장을 읽는다. 못 읽으면 null — 0건과 가른다(20261231 결함 96).</summary>
    public async Task<List<CashbookModel>?> LoadCashbookAsync(DateTime? from, DateTime? to, CancellationToken ct = default)
    {
        var q = new List<string>();
        if (from.HasValue) q.Add($"from={from:yyyy-MM-dd}");
        if (to.HasValue) q.Add($"to={to:yyyy-MM-dd}");
        try { return await http.GetFromJsonAsync<List<CashbookModel>>("api/finance/cashbook" + (q.Count == 0 ? "" : "?" + string.Join('&', q)), ct) ?? new(); }
        catch (Exception ex)
        {
            Console.WriteLine($"[FinanceService.LoadCashbookAsync] {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    public async Task<List<CashbookModel>> GetCashbookAsync(DateTime? from = null, DateTime? to = null, CancellationToken ct = default)
    {
        var q = "api/finance/cashbook?";
        if (from.HasValue) q += $"from={from:yyyy-MM-dd}&";
        if (to.HasValue) q += $"to={to:yyyy-MM-dd}&";
        try { return await http.GetFromJsonAsync<List<CashbookModel>>(q.TrimEnd('&', '?'), ct) ?? new(); }
        catch { return new(); }
    }

    /// <summary>「무슨 돈」에서 고를 수 있는 것(20261231 결함 48-나). 못 읽으면 null — 빈 목록과 가른다.</summary>
    public async Task<List<CashbookAccountModel>?> GetCashbookAccountsAsync(string txType, string method, CancellationToken ct = default)
    {
        try
        {
            return await http.GetFromJsonAsync<List<CashbookAccountModel>>(
                $"api/finance/cashbook/accounts?txType={Uri.EscapeDataString(txType)}&method={Uri.EscapeDataString(method)}", ct);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[FinanceService.GetCashbookAccountsAsync] {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    public async Task<bool> CreateCashbookAsync(CreateCashbookModel m, CancellationToken ct = default)
    {
        try { using var r = await http.PostAsJsonAsync("api/finance/cashbook", m, ct); return r.IsSuccessStatusCode; }
        catch { return false; }
    }

    /// <summary>
    /// 현금출납장 등록(20261229 결함 48). 이미 장부에 적힌 돈일 수 있으면 <c>Same</c> 에 후보가 오고 저장은 안 된 것이다.
    /// 갚은 직원 경비나 카드 대금인지 물어야 하면 <c>Ask</c> 에 온다(20261231).
    /// </summary>
    public async Task<(bool Ok, string? Message, List<CashbookSameMoneyModel> Same, CashbookQuestionModel Ask)> CreateCashbookDetailedAsync(CreateCashbookModel m, CancellationToken ct = default)
    {
        try
        {
            using var r = await http.PostAsJsonAsync("api/finance/cashbook", m, ct);
            if (r.IsSuccessStatusCode) return (true, null, new(), new());
            var body = await r.Content.ReadAsStringAsync(ct);
            return (false, ApiErrorText.ExtractNewMoney(body, (int)r.StatusCode), CashbookSameMoney.Read(body), CashbookSameMoney.ReadQuestion(body));   // 이미 적혔을 수 있으면 목록부터 보게 한다
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[FinanceService.CreateCashbookDetailedAsync] {ex.GetType().Name}: {ex.Message}");
            return (false, ApiErrorText.NewSaveUnknownText, new(), new());
        }
    }

    /// <summary>현금출납장 줄 지우기. 안 되면 서버가 알려 준 까닭을 함께 돌려준다(20261229 결함 48).</summary>
    public async Task<(bool Ok, string? Message)> DeleteCashbookDetailedAsync(string id, CancellationToken ct = default)
    {
        try
        {
            using var r = await http.DeleteAsync($"api/finance/cashbook/{Uri.EscapeDataString(id)}", ct);
            return r.IsSuccessStatusCode
                ? (true, null)
                : (false, ApiErrorText.Extract(await r.Content.ReadAsStringAsync(ct), (int)r.StatusCode));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[FinanceService.DeleteCashbookDetailedAsync] {ex.GetType().Name}: {ex.Message}");
            return (false, ApiErrorText.ServerUnreachableText);
        }
    }

    public async Task<bool> DeleteCashbookAsync(string id, CancellationToken ct = default)
    {
        try { using var r = await http.DeleteAsync($"api/finance/cashbook/{id}", ct); return r.IsSuccessStatusCode; }
        catch { return false; }
    }

    // 매입매출장
    public async Task<(List<PurchaseSalesLedgerModel> Items, bool Denied, bool Failed)> GetPurchaseSalesLedgerAsync(DateTime? from = null, DateTime? to = null, CancellationToken ct = default)
    {
        var q = "api/finance/purchase-sales-ledger?";
        if (from.HasValue) q += $"from={from:yyyy-MM-dd}&";
        if (to.HasValue) q += $"to={to:yyyy-MM-dd}&";
        return await DeniedAwareList.GetAsync<PurchaseSalesLedgerModel>(http, q.TrimEnd('&', '?'), "FinanceService.GetPurchaseSalesLedgerAsync", ct).ConfigureAwait(false);
    }

    // 부가세
    public async Task<(VatSummaryModel? Data, bool Denied)> GetVatAsync(int? year = null, int? half = null, CancellationToken ct = default)
    {
        var q = $"api/finance/vat?year={year ?? DateTime.Today.Year}&half={half ?? (DateTime.Today.Month <= 6 ? 1 : 2)}";
        return await DeniedAwareList.GetOneAsync<VatSummaryModel>(http, q, "FinanceService.GetVatAsync", ct).ConfigureAwait(false);
    }

    // 경비 — 헌법 #19·#25 정합 (5/26 진범 #4·#7 봉합)
    // default: 최근 30일 + limit 500. 호출자가 명시적으로 from/to 지정 시 그대로 전달.
    public async Task<(List<ExpenseModel> Items, bool Denied, bool Failed)> GetExpensesAsync(DateTime? from = null, DateTime? to = null, int limit = 500, CancellationToken ct = default)
    {
        var effFrom = from ?? DateTime.Today.AddDays(-30);
        var effTo = to ?? DateTime.Today;
        var q = $"api/finance/expenses?from={effFrom:yyyy-MM-dd}&to={effTo:yyyy-MM-dd}&limit={limit}";
        return await DeniedAwareList.GetAsync<ExpenseModel>(http, q, "FinanceService.GetExpensesAsync", ct).ConfigureAwait(false);
    }

    public async Task<bool> CreateExpenseAsync(CreateExpenseModel m, CancellationToken ct = default)
    {
        try { using var r = await http.PostAsJsonAsync("api/finance/expenses", m, ct); return r.IsSuccessStatusCode; }
        catch { return false; }
    }

    /// <summary>경비 등록. 안 되면 서버가 알려 준 까닭을 함께 돌려준다(20261229 결함 50).</summary>
    public async Task<(bool Ok, string? Message)> CreateExpenseDetailedAsync(CreateExpenseModel m, CancellationToken ct = default)
    {
        try
        {
            using var r = await http.PostAsJsonAsync("api/finance/expenses", m, ct);
            return r.IsSuccessStatusCode
                ? (true, null)
                : (false, ApiErrorText.ExtractNewMoney(await r.Content.ReadAsStringAsync(ct), (int)r.StatusCode));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[FinanceService.CreateExpenseDetailedAsync] {ex.GetType().Name}: {ex.Message}");
            return (false, ApiErrorText.NewSaveUnknownText);   // 이미 적혔을 수 있다
        }
    }

    /// <summary>경비 등록. 영수증을 이어서 올릴 수 있게 새 번호까지 돌려준다(20261230 결함 71).</summary>
    public async Task<(string? Id, string? Message)> CreateExpenseReturningIdAsync(CreateExpenseModel m, CancellationToken ct = default)
    {
        try
        {
            using var r = await http.PostAsJsonAsync("api/finance/expenses", m, ct);
            if (!r.IsSuccessStatusCode) return (null, ApiErrorText.ExtractNewMoney(await r.Content.ReadAsStringAsync(ct), (int)r.StatusCode));
            return ((await r.Content.ReadFromJsonAsync<CreatedExpense>(cancellationToken: ct))?.Id ?? string.Empty, null);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[FinanceService.CreateExpenseReturningIdAsync] {ex.GetType().Name}: {ex.Message}");
            return (null, ApiErrorText.NewSaveUnknownText);   // 이미 적혔을 수 있다
        }
    }

    private sealed record CreatedExpense(string? Id);

    // 경비 승인/반려
    public async Task<bool> ProcessExpenseAsync(string id, string action, CancellationToken ct = default)
    {
        try { using var r = await http.PostAsJsonAsync($"api/finance/expenses/{Uri.EscapeDataString(id)}/process", new { action }, ct); return r.IsSuccessStatusCode; }
        catch { return false; }
    }

    /// <summary>경비 승인 · 반려. 안 되면 서버가 알려 준 까닭을 함께 돌려준다(20261229 결함 17).</summary>
    public async Task<(bool Ok, string? Message)> ProcessExpenseDetailedAsync(string id, string action, string? reason = null, CancellationToken ct = default)
    {
        try
        {
            using var r = await http.PostAsJsonAsync($"api/finance/expenses/{Uri.EscapeDataString(id)}/process", new { action, reason }, ct);
            return r.IsSuccessStatusCode
                ? (true, null)
                : (false, ApiErrorText.Extract(await r.Content.ReadAsStringAsync(ct), (int)r.StatusCode));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[FinanceService.ProcessExpenseDetailedAsync] {ex.GetType().Name}: {ex.Message}");
            return (false, ApiErrorText.ServerUnreachableText);
        }
    }

    // 손익현황
    public Task<(List<ProfitSummaryModel> Items, bool Denied, bool Failed)> GetProfitAsync(int? year = null, CancellationToken ct = default)
        => DeniedAwareList.GetAsync<ProfitSummaryModel>(http, $"api/finance/profit?year={year ?? DateTime.Today.Year}", "FinanceService.GetProfitAsync", ct);

    /// <summary>장부에 없어 손익에서 빠진 것의 건수(20261230 결함 83). 못 읽었으면 null — 「없음」으로 보이면 안 된다.</summary>
    public async Task<UnpostedSummaryModel?> GetProfitUnpostedAsync(int year, CancellationToken ct = default)
    {
        try { return await http.GetFromJsonAsync<UnpostedSummaryModel>($"api/finance/profit/unposted?year={year}", ct); }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[FinanceService.GetProfitUnpostedAsync] {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }
}
