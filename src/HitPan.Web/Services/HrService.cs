using System.Net.Http.Json;
using HitPan.Web.Models;

namespace HitPan.Web.Services;

/// <summary>인사·근태 API 클라이언트</summary>
public sealed class HrClientService(HttpClient http)
{
    // 출퇴근
    public async Task<List<AttendanceModel>> GetAttendanceAsync(DateTime? from = null, DateTime? to = null, CancellationToken ct = default)
    {
        var q = "api/hr/attendance?";
        if (from.HasValue) q += $"from={from:yyyy-MM-dd}&";
        if (to.HasValue) q += $"to={to:yyyy-MM-dd}&";
        // 🔴 봉합 (2026-08-13, 단계7): 종전엔 `catch { return new(); }` 였다.
        //    왜 실패했는지가 통째로 사라져 화면은 "0건" 으로 보이고 원인을 못 찾는다(헌법 #15).
        //    같은 파일 ApproveOvertimeAsync 는 이미 제대로 남기고 있었다 — 기준이 갈려 있었다.
        try { return await http.GetFromJsonAsync<List<AttendanceModel>>(q.TrimEnd('&', '?'), ct) ?? new(); }
        catch (Exception ex) { LogFailure(nameof(GetAttendanceAsync), ex); return new(); }
    }

    public async Task<bool> CheckInAsync(string? memo = null, CancellationToken ct = default)
    {
        try { using var r = await http.PostAsJsonAsync("api/hr/check-in", new { memo }, ct); return r.IsSuccessStatusCode; }
        catch (Exception ex) { LogFailure(nameof(CheckInAsync), ex); return false; }
    }

    public async Task<bool> CheckOutAsync(CancellationToken ct = default)
    {
        try { using var r = await http.PostAsJsonAsync("api/hr/check-out", new { }, ct); return r.IsSuccessStatusCode; }
        catch (Exception ex) { LogFailure(nameof(CheckOutAsync), ex); return false; }
    }

    // ── 20261229 결함 4 — 서버가 준 까닭까지 돌려준다. 위의 참 · 거짓 함수는 그대로 둔다(#1).

    /// <summary>내 출근.</summary>
    public Task<(bool Ok, string Message)> CheckInWithReasonAsync(CancellationToken ct = default)
        => PostOwnAsync("api/hr/check-in", new { }, "출근 처리하지 못했습니다.", ct);

    /// <summary>내 퇴근.</summary>
    public Task<(bool Ok, string Message)> CheckOutWithReasonAsync(CancellationToken ct = default)
        => PostOwnAsync("api/hr/check-out", new { }, "퇴근 처리하지 못했습니다.", ct);

    /// <summary>내 초과근무 신청.</summary>
    public Task<(bool Ok, string Message)> CreateOvertimeWithReasonAsync(CreateOvertimeModel m, CancellationToken ct = default)
        => PostOwnAsync("api/hr/overtime", m, "초과근무를 신청하지 못했습니다.", ct);

    /// <summary>초과근무 승인 · 반려. 마감한 달처럼 안 되는 까닭이 있으면 그대로 돌려준다(20261230 결함 66).</summary>
    public Task<(bool Ok, string Message)> ApproveOvertimeWithReasonAsync(string overtimeId, string action, CancellationToken ct = default)
        => PostOwnAsync($"api/hr/overtime/{overtimeId}/approve", new { action }, "처리하지 못했습니다.", ct);

    private async Task<(bool Ok, string Message)> PostOwnAsync(string url, object body, string failText, CancellationToken ct)
    {
        try
        {
            using var r = await http.PostAsJsonAsync(url, body, ct);
            if (r.IsSuccessStatusCode) return (true, string.Empty);
            return (false, await ReadMessageAsync(r, ct) ?? failText + " 잠시 뒤 다시 해 주세요.");
        }
        catch (Exception ex)
        {
            LogFailure(nameof(PostOwnAsync), ex);
            return (false, "서버에 연결하지 못했습니다.");
        }
    }

    // ── 🔴 대리 근태 (작10 A) ──────────────────────────────────────────────
    //
    // 사장님(2026-08-21): "사원등록만 되있고 계정이 없는 직원은 인사담당자가 수동으로
    //   근퇴처리 할 수 있는 장치를 만들어야 됨" / "남의 근퇴 넣는건 권한설정에 넣자."
    //
    // ⚠️ 위 CheckInAsync 는 bool 만 돌려줘 ★왜 실패했는지가 사라진다★.
    //    대리입력은 실패 사유가 갈린다 — 권한이 없는 것(403)과 이미 출근한 것(400)은
    //    사용자가 해야 할 일이 다르다. 그래서 여기서는 서버 메시지를 살려서 넘긴다.

    /// <summary>20261229 결함 13 — 대신 넣을 직원 명단. 못 받으면 null(「0명」과 다르다).</summary>
    public async Task<List<AttendanceProxyCandidateModel>?> GetProxyCandidatesAsync(CancellationToken ct = default)
    {
        try { return await http.GetFromJsonAsync<List<AttendanceProxyCandidateModel>>("api/hr/attendance/proxy/candidates", ct) ?? new(); }
        catch (Exception ex) { LogFailure(nameof(GetProxyCandidatesAsync), ex); return null; }
    }

    /// <summary>대리 출근. 성공 여부와 함께 <b>서버가 준 사유</b>를 돌려준다.</summary>
    public async Task<(bool Ok, string Message)> CheckInProxyAsync(string employeeId, string? memo, CancellationToken ct = default)
        => await PostProxyAsync("api/hr/attendance/proxy/check-in", new { employeeId, memo }, ct);

    /// <summary>대리 퇴근.</summary>
    public async Task<(bool Ok, string Message)> CheckOutProxyAsync(string employeeId, CancellationToken ct = default)
        => await PostProxyAsync("api/hr/attendance/proxy/check-out", new { employeeId }, ct);

    private async Task<(bool Ok, string Message)> PostProxyAsync(string url, object body, CancellationToken ct)
    {
        try
        {
            using var r = await http.PostAsJsonAsync(url, body, ct);
            if (r.IsSuccessStatusCode) return (true, string.Empty);

            // 🔴 권한 없음을 "실패" 로 뭉개지 않는다 — 관리자가 권한설정에서 켜야 하는 것이라
            //    무엇을 해야 하는지 알려줘야 한다(고객 노출 영역 개발용어 금지).
            if (r.StatusCode == System.Net.HttpStatusCode.Forbidden)
                return (false, "권한이 없습니다. 관리자에게 [근태 대리입력] 권한을 요청해 주세요.");

            var msg = await ReadMessageAsync(r, ct);
            return (false, string.IsNullOrWhiteSpace(msg) ? "처리하지 못했습니다." : msg!);
        }
        catch (Exception ex)
        {
            LogFailure(nameof(PostProxyAsync), ex);
            return (false, "서버에 연결하지 못했습니다.");
        }
    }

    // ── 🆕 20260928작4 쿨타임 §6 · C-5 — 퇴근 고치기 · 고치기 이력 (추가 · #1) ─────────────
    //    주소는 서버 `HrController` 와 글자까지 같아야 한다(대리 근태 게이트와 같은 자리).

    /// <summary>자동 로그아웃으로 적힌 퇴근을 고친다. 서버가 준 사유를 살려서 돌려준다.</summary>
    public async Task<(bool Ok, string Message)> EditCheckOutAsync(string attendanceId, DateTime checkOut, string reason, CancellationToken ct = default)
    {
        try
        {
            using var r = await http.PutAsJsonAsync(
                $"api/hr/attendance/{Uri.EscapeDataString(attendanceId)}/check-out",
                new { checkOut, reason }, ct);
            if (r.IsSuccessStatusCode) return (true, string.Empty);

            if (r.StatusCode == System.Net.HttpStatusCode.Forbidden)
                return (false, "권한이 없습니다. 관리자에게 [근태 대리입력] 권한을 요청해 주세요.");

            var msg = await ReadMessageAsync(r, ct);
            return (false, string.IsNullOrWhiteSpace(msg) ? "고치지 못했습니다." : msg!);
        }
        catch (Exception ex)
        {
            LogFailure(nameof(EditCheckOutAsync), ex);
            return (false, "서버에 연결하지 못했습니다.");
        }
    }

    // ── 20261230 결함 69 — 근태 월마감 ──

    /// <summary>그 달의 마감 상태. 못 받으면 null(「마감 전」과 다르다).</summary>
    public async Task<AttendanceClosingModel?> GetAttendanceClosingAsync(string month, CancellationToken ct = default)
    {
        try { return await http.GetFromJsonAsync<AttendanceClosingModel>($"api/hr/attendance/closing?month={month}", ct); }
        catch (Exception ex) { LogFailure(nameof(GetAttendanceClosingAsync), ex); return null; }
    }

    /// <summary>마감 올리기. 누가 승인하면 마감되는지까지 서버가 준 글을 돌려준다.</summary>
    public Task<(bool Ok, string Message)> SubmitAttendanceClosingAsync(string month, CancellationToken ct = default)
        => PostClosingAsync("api/hr/attendance/closing", new { month }, ct);

    /// <summary>마감 승인 · 반려(대표만).</summary>
    public Task<(bool Ok, string Message)> DecideAttendanceClosingAsync(string month, string action, string? reason, CancellationToken ct = default)
        => PostClosingAsync("api/hr/attendance/closing/decide", new { month, action, reason }, ct);

    private async Task<(bool Ok, string Message)> PostClosingAsync(string url, object body, CancellationToken ct)
    {
        try
        {
            using var r = await http.PostAsJsonAsync(url, body, ct);
            if (r.StatusCode == System.Net.HttpStatusCode.Forbidden)
                return (false, "권한이 없습니다. 관리자에게 [근태 대리입력] 수정 권한을 요청해 주세요.");
            return (r.IsSuccessStatusCode, await ReadMessageAsync(r, ct) ?? (r.IsSuccessStatusCode ? "처리했습니다." : "처리하지 못했습니다. 잠시 뒤 다시 해 주세요."));
        }
        catch (Exception ex)
        {
            LogFailure(nameof(PostClosingAsync), ex);
            return (false, "서버에 연결하지 못했습니다.");
        }
    }

    /// <summary>지각 · 결근 표시를 바꾼다. 됐을 때와 안 됐을 때 모두 서버가 준 글을 돌려준다(20261230 결함 70).</summary>
    public async Task<(bool Ok, string Message)> MarkAttendanceAsync(string employeeId, DateTime workDate, string status, string reason, CancellationToken ct = default)
    {
        try
        {
            using var r = await http.PutAsJsonAsync("api/hr/attendance/mark",
                new { employeeId, workDate = workDate.ToString("yyyy-MM-dd"), status, reason }, ct);
            if (r.StatusCode == System.Net.HttpStatusCode.Forbidden)
                return (false, "권한이 없습니다. 관리자에게 [근태 대리입력] 권한을 요청해 주세요.");
            return (r.IsSuccessStatusCode, await ReadMessageAsync(r, ct) ?? (r.IsSuccessStatusCode ? "표시했습니다." : "표시하지 못했습니다."));
        }
        catch (Exception ex)
        {
            LogFailure(nameof(MarkAttendanceAsync), ex);
            return (false, "서버에 연결하지 못했습니다.");
        }
    }

    /// <summary>퇴근 고치기 이력(최근 것이 앞). 실패하면 빈 목록 — 화면은 「불러오지 못했습니다」 를 따로 띄운다.</summary>
    public async Task<(bool Ok, List<AttendanceEditHistoryModel> Items)> GetCheckOutHistoryAsync(string attendanceId, CancellationToken ct = default)
    {
        try
        {
            var list = await http.GetFromJsonAsync<List<AttendanceEditHistoryModel>>(
                $"api/hr/attendance/{Uri.EscapeDataString(attendanceId)}/history", ct);
            return (true, list ?? new());
        }
        catch (Exception ex)
        {
            LogFailure(nameof(GetCheckOutHistoryAsync), ex);
            return (false, new());
        }
    }


    // 초과근무
    public async Task<List<OvertimeModel>> GetOvertimeAsync(DateTime? from = null, DateTime? to = null, CancellationToken ct = default)
    {
        var q = "api/hr/overtime?";
        if (from.HasValue) q += $"from={from:yyyy-MM-dd}&";
        if (to.HasValue) q += $"to={to:yyyy-MM-dd}&";
        try { return await http.GetFromJsonAsync<List<OvertimeModel>>(q.TrimEnd('&', '?'), ct) ?? new(); }
        catch (Exception ex) { LogFailure(nameof(GetOvertimeAsync), ex); return new(); }
    }

    public async Task<bool> CreateOvertimeAsync(CreateOvertimeModel m, CancellationToken ct = default)
    {
        try { using var r = await http.PostAsJsonAsync("api/hr/overtime", m, ct); return r.IsSuccessStatusCode; }
        catch (Exception ex) { LogFailure(nameof(CreateOvertimeAsync), ex); return false; }
    }

    // 봉합 (2026-06-23, 19차): 초과근무 승인/반려 — action: approved | rejected.
    public async Task<bool> ApproveOvertimeAsync(string overtimeId, string action, CancellationToken ct = default)
    {
        try
        {
            using var r = await http.PostAsJsonAsync($"api/hr/overtime/{overtimeId}/approve", new { action }, ct);
            return r.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[HrService.ApproveOvertimeAsync] {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    // HR 경비
    /// <summary>직원 경비 목록. 못 읽었으면 null — 「신청된 경비가 없습니다」로 보이면 안 된다(20261231).</summary>
    public async Task<List<HrExpenseModel>?> GetHrExpensesAsync(CancellationToken ct = default)
    {
        try { return await http.GetFromJsonAsync<List<HrExpenseModel>>("api/hr/expense-requests", ct) ?? new(); }
        catch (Exception ex) { LogFailure(nameof(GetHrExpensesAsync), ex); return null; }
    }

    /// <summary>
    /// 실패한 이유를 남긴다(헌법 #15 — 빈 catch 금지).
    /// </summary>
    /// <remarks>
    /// 삼킨 예외는 없는 일이 된다. 화면은 "0건" 이나 "실패" 만 보여주고
    /// <b>왜 그런지는 아무 데도 안 남아</b> 나중에 원인을 못 찾는다.
    /// </remarks>
    private static void LogFailure(string where, Exception ex)
        => Console.Error.WriteLine($"[HrService.{where}] {ex.GetType().Name}: {ex.Message}");

    public async Task<bool> CreateHrExpenseAsync(CreateHrExpenseModel m, CancellationToken ct = default)
    {
        var (ok, _) = await CreateHrExpenseDetailedAsync(m, ct).ConfigureAwait(false);
        return ok;
    }

    /// <summary>
    /// 경비 신청. 작(2026-08-13) 단계7 — <b>결재가 실제로 올라갔는지</b>까지 돌려준다.
    /// </summary>
    /// <remarks>
    /// 🔴 단계3 P0-1 교훈: 종전엔 <c>IsSuccessStatusCode</c> 만 보고 "신청 완료" 를 띄웠다.
    /// 결재 설정이 꺼져 있으면 결재가 조용히 안 올라가는데 직원은 올라간 줄 안다 —
    /// 문서는 갇히고 결재함엔 안 뜬다. 그래서 서버가 알려주는 사실을 그대로 받는다.
    ///
    /// ⚠️ 옛 <see cref="CreateHrExpenseAsync"/> 는 <b>지우지 않는다</b>(헌법 #1).
    /// 다른 화면이 부르고 있을 수 있어, 그 자리는 그대로 두고 이쪽을 얹는다.
    /// </remarks>
    public async Task<(bool Ok, CreateHrExpenseResultModel? Result)> CreateHrExpenseDetailedAsync(
        CreateHrExpenseModel m, CancellationToken ct = default)
    {
        try
        {
            using var r = await http.PostAsJsonAsync("api/hr/expense-requests", m, ct)
                .ConfigureAwait(false);

            if (!r.IsSuccessStatusCode)
            {
                // "마감된 기간입니다" 같은 이유가 직원에게 닿아야 다음 행동을 안다.
                var msg = ApiErrorText.ExtractNewMoney(await r.Content.ReadAsStringAsync(ct).ConfigureAwait(false), (int)r.StatusCode);
                return (false, new CreateHrExpenseResultModel { Message = msg });
            }

            var result = await r.Content
                .ReadFromJsonAsync<CreateHrExpenseResultModel>(cancellationToken: ct)
                .ConfigureAwait(false);

            return (true, result);
        }
        catch (Exception ex)
        {
            // 헌법 #15 — 빈 catch 금지. 종전엔 `catch { return false; }` 라 원인이 사라졌다.
            Console.Error.WriteLine($"[HrService] 경비 신청 실패: {ex.GetType().Name}: {ex.Message}");
            // 20261231 — 이미 적혔을 수 있다. 까닭 없이 「신청하지 못했습니다」라고 하면 다시 눌러 두 건이 된다.
            return (false, new CreateHrExpenseResultModel { Message = ApiErrorText.NewSaveUnknownText });
        }
    }

    private async Task<string?> ReadMessageAsync(HttpResponseMessage res, CancellationToken ct)
    {
        try
        {
            var body = await res.Content
                .ReadFromJsonAsync<CreateHrExpenseResultModel>(cancellationToken: ct)
                .ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(body?.Message) ? null : body!.Message;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(
                $"[HrService] 경비 오류 응답 해석 실패({(int)res.StatusCode}): {ex.GetType().Name}");
            return null;
        }
    }
}
