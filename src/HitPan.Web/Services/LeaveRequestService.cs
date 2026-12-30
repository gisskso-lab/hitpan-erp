using System.Net.Http.Json;
using HitPan.Web.Models;

namespace HitPan.Web.Services;

/// <summary>
/// 연차 신청/승인/반려 API 클라이언트 서비스이다.
/// </summary>
public sealed class LeaveRequestService(HttpClient http)
{
    public async Task<List<LeaveRequestModel>> GetListAsync(string? employeeId = null, CancellationToken ct = default)
    {
        try
        {
            var path = string.IsNullOrWhiteSpace(employeeId)
                ? "api/leave-requests"
                : $"api/leave-requests?employeeId={Uri.EscapeDataString(employeeId)}";
            return await http.GetFromJsonAsync<List<LeaveRequestModel>>(path, ct).ConfigureAwait(false)
                   ?? new List<LeaveRequestModel>();
        }
        catch (Exception)
        {
            return new List<LeaveRequestModel>();
        }
    }

    /// <summary>
    /// 작20260429 (사장님 결재): 대시보드 월간 연차 캘린더.
    /// </summary>
    public async Task<LeaveCalendarModel?> GetCalendarAsync(int year, int month, CancellationToken ct = default)
    {
        try
        {
            return await http.GetFromJsonAsync<LeaveCalendarModel>(
                $"api/leave-requests/calendar?year={year}&month={month}", ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LeaveRequestService.GetCalendarAsync] {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    public async Task<bool> CreateAsync(CreateLeaveRequestModel request, CancellationToken ct = default)
    {
        try
        {
            using var res = await http.PostAsJsonAsync("api/leave-requests", request, ct).ConfigureAwait(false);
            return res.IsSuccessStatusCode;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// 휴가를 신청하고 서버가 준 글까지 돌려준다. 됐으면 남은 일수를 넘었다는 알림(없으면 null), 안 됐으면 까닭. 20261230 결함 72.
    /// </summary>
    public async Task<(bool Ok, string? Message)> CreateWithMessageAsync(CreateLeaveRequestModel request, CancellationToken ct = default)
    {
        try
        {
            using var res = await http.PostAsJsonAsync("api/leave-requests", request, ct).ConfigureAwait(false);
            var body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return (res.IsSuccessStatusCode, ReadText(body, res.IsSuccessStatusCode ? "notice" : "message")
                                             ?? (res.IsSuccessStatusCode ? null : "신청하지 못했습니다. 잠시 뒤 다시 해 주세요."));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LeaveRequestService.CreateWithMessageAsync] {ex.GetType().Name}: {ex.Message}");
            return (false, "서버에 연결하지 못했습니다.");
        }
    }

    private static string? ReadText(string body, string name)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object
                   && doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String
                ? v.GetString() : null;
        }
        catch (System.Text.Json.JsonException ex)
        {
            Console.Error.WriteLine($"[LeaveRequestService] 응답을 읽지 못함: {ex.Message}");
            return null;
        }
    }

    /// <summary>승인. 안 됐으면 서버가 준 까닭을 함께 돌려준다.</summary>
    public Task<(bool Ok, string? Message)> ApproveAsync(string id, CancellationToken ct = default)
        => ProcessAsync(id, "approve", new { requestId = id, approved = true, rejectReason = (string?)null }, "승인하지 못했습니다.", ct);

    /// <summary>반려. 안 됐으면 서버가 준 까닭을 함께 돌려준다.</summary>
    public Task<(bool Ok, string? Message)> RejectAsync(string id, string reason, CancellationToken ct = default)
        => ProcessAsync(id, "reject", new { requestId = id, approved = false, rejectReason = reason }, "반려하지 못했습니다.", ct);

    private async Task<(bool Ok, string? Message)> ProcessAsync(string id, string action, object body, string failText, CancellationToken ct)
    {
        try
        {
            using var res = await http.PostAsJsonAsync(
                $"api/leave-requests/{Uri.EscapeDataString(id)}/{action}", body, ct).ConfigureAwait(false);
            if (res.IsSuccessStatusCode) return (true, null);
            var text = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return (false, ReadText(text, "message") ?? ReadText(text, "error") ?? failText + " 잠시 뒤 다시 해 주세요.");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LeaveRequestService.ProcessAsync] {ex.GetType().Name}: {ex.Message}");
            return (false, "서버에 연결하지 못했습니다.");
        }
    }
}
