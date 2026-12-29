using System.Net.Http.Json;
using HitPan.Web.Models;

namespace HitPan.Web.Services;

public sealed class BillsCardsBankService(HttpClient http)
{
    /// <summary>20261230 결함 60 — 안 되면 서버가 알려 준 까닭(마감된 기간 등)을 함께 돌려준다.</summary>
    private static async Task<(bool Ok, string? Message)> SendAsync(string what, Func<Task<HttpResponseMessage>> send, CancellationToken ct)
    {
        try
        {
            using var res = await send().ConfigureAwait(false);
            return res.IsSuccessStatusCode
                ? (true, null)
                : (false, ApiErrorText.Extract(await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false), (int)res.StatusCode));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[{what}] {ex.Message}");
            return (false, ApiErrorText.ServerUnreachableText);
        }
    }

    // ─── Bills ───────────────────────────────────────────
    public async Task<List<BillModel>> ListBillsAsync(string? type, string? status, DateTime? from, DateTime? to, CancellationToken ct = default)
    {
        try
        {
            var qs = new List<string>();
            if (!string.IsNullOrEmpty(type)) qs.Add($"type={Uri.EscapeDataString(type)}");
            if (!string.IsNullOrEmpty(status)) qs.Add($"status={Uri.EscapeDataString(status)}");
            if (from.HasValue) qs.Add($"from={from:yyyy-MM-dd}");
            if (to.HasValue) qs.Add($"to={to:yyyy-MM-dd}");
            var url = "api/finance/bills" + (qs.Count > 0 ? "?" + string.Join("&", qs) : "");
            return await http.GetFromJsonAsync<List<BillModel>>(url, ct).ConfigureAwait(false) ?? new();
        }
        catch (Exception ex) { Console.Error.WriteLine($"[Bills.List] {ex.Message}"); return new(); }
    }

    public Task<(bool Ok, string? Message)> CreateBillAsync(CreateBillModel req, CancellationToken ct = default)
        => SendAsync("Bills.Create", () => http.PostAsJsonAsync("api/finance/bills", req, ct), ct);

    public Task<(bool Ok, string? Message)> UpdateBillStatusAsync(string billId, UpdateBillStatusModel req, CancellationToken ct = default)
        => SendAsync("Bills.UpdateStatus", () => http.PutAsJsonAsync($"api/finance/bills/{billId}/status", req, ct), ct);

    // ─── Card Payments ──────────────────────────────────
    public async Task<List<CardPaymentModel>> ListCardPaymentsAsync(DateTime? from, DateTime? to, CancellationToken ct = default)
    {
        try
        {
            var qs = new List<string>();
            if (from.HasValue) qs.Add($"from={from:yyyy-MM-dd}");
            if (to.HasValue) qs.Add($"to={to:yyyy-MM-dd}");
            var url = "api/finance/card-payments" + (qs.Count > 0 ? "?" + string.Join("&", qs) : "");
            return await http.GetFromJsonAsync<List<CardPaymentModel>>(url, ct).ConfigureAwait(false) ?? new();
        }
        catch (Exception ex) { Console.Error.WriteLine($"[Cards.List] {ex.Message}"); return new(); }
    }

    public async Task<CardPaymentModel?> GetCardPaymentAsync(string id, CancellationToken ct = default)
    {
        try
        {
            return await http.GetFromJsonAsync<CardPaymentModel>($"api/finance/card-payments/{id}", ct).ConfigureAwait(false);
        }
        catch (Exception ex) { Console.Error.WriteLine($"[Cards.Get] {ex.Message}"); return null; }
    }

    public Task<(bool Ok, string? Message)> CreateCardPaymentAsync(CreateCardPaymentModel req, CancellationToken ct = default)
        => SendAsync("Cards.Create", () => http.PostAsJsonAsync("api/finance/card-payments", req, ct), ct);

    // ─── Bank Tx ────────────────────────────────────────
    // 헌법 #19·#25 정합 — default from=Today-30, to=Today, limit=500 (5/27 P1-4 봉합)
    public async Task<List<BankTxModel>> ListBankTxAsync(string? accountNo, DateTime? from, DateTime? to, int limit = 500, CancellationToken ct = default)
    {
        try
        {
            var effFrom = from ?? DateTime.Today.AddDays(-30);
            var effTo = to ?? DateTime.Today;
            var qs = new List<string>
            {
                $"from={effFrom:yyyy-MM-dd}",
                $"to={effTo:yyyy-MM-dd}",
                $"limit={limit}"
            };
            if (!string.IsNullOrEmpty(accountNo)) qs.Add($"accountNo={Uri.EscapeDataString(accountNo)}");
            var url = "api/finance/bank-transactions?" + string.Join("&", qs);
            return await http.GetFromJsonAsync<List<BankTxModel>>(url, ct).ConfigureAwait(false) ?? new();
        }
        catch (Exception ex) { Console.Error.WriteLine($"[Bank.List] {ex.Message}"); return new(); }
    }

    public Task<(bool Ok, string? Message)> CreateBankTxAsync(CreateBankTxModel req, CancellationToken ct = default)
        => SendAsync("Bank.Create", () => http.PostAsJsonAsync("api/finance/bank-transactions", req, ct), ct);
}
