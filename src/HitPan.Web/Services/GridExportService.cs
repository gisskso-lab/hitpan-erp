using System.Net.Http.Json;
using Microsoft.JSInterop;
using MudBlazor;

namespace HitPan.Web.Services;

/// <summary>
/// 자료 화면(원장·현황·통계·재고·미수 등)의 표를 엑셀로 내보내고 인쇄한다.
/// </summary>
/// <remarks>
/// <para>
/// 사장님 지시 2026-08-12: <i>"히트판에서 뽑을 수 있는 모든 자료들은 엑셀변환, 혹은 PDF, 인쇄로"</i>
/// </para>
/// <para>
/// 🔴 <b>왜 공용으로 두나</b> — 2026-08-12 조사에서 자료 화면 34개 중 실제로 되는 것이
/// <b>1개</b>뿐이었고 <b>14개</b>는 <c>"엑셀 내보내기는 준비중입니다"</c> 만 띄우는
/// 가짜 버튼이었다. 화면마다 붙이면 34가지 방식이 생기고 몇 개는 또 가짜로 남는다.
/// 화면은 <b>표만 넘기고</b> 나머지는 여기서 한다.
/// </para>
/// <para>
/// PDF 는 별도 엔진을 넣지 않고 <b>인쇄 → "PDF로 저장"</b> 으로 간다.
/// 부가세 신고자료 화면이 이미 그 방식이고 실제로 잘 된다. 엔진을 새로 넣으면
/// 화면 모양과 PDF 모양이 갈리고, 그 차이를 계속 맞춰야 한다.
/// </para>
/// </remarks>
public sealed class GridExportService
{
    private readonly HttpClient _http;
    private readonly IJSRuntime _js;
    private readonly ISnackbar _snackbar;

    public GridExportService(HttpClient http, IJSRuntime js, ISnackbar snackbar)
    {
        _http = http;
        _js = js;
        _snackbar = snackbar;
    }

    /// <summary>
    /// 표를 엑셀 파일로 내려받는다.
    /// </summary>
    /// <param name="title">문서 제목 (예: "업체별 원장"). 파일명·시트명이 된다.</param>
    /// <param name="headers">열 제목.</param>
    /// <param name="rows">행 데이터. 금액은 <c>decimal</c>, 날짜는 <c>DateTime</c> 로 넘기면
    /// 엑셀에서 숫자·날짜로 들어가 바로 합계·정렬이 된다(문자열로 넘기면 안 된다).</param>
    /// <param name="subtitle">기간·조건 (예: "2026-01-01 ~ 2026-08-12 · 거래처: 전체").</param>
    public async Task ExportExcelAsync(
        string title,
        IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyList<object?>> rows,
        string? subtitle = null)
    {
        // 자료가 없는데 파일을 만들면 빈 표를 받고 "고장났나" 싶어진다. 먼저 알린다.
        if (rows.Count == 0)
        {
            _snackbar.Add("내보낼 자료가 없습니다. 조회 조건을 확인해 주세요.", Severity.Info);
            return;
        }

        try
        {
            using var res = await _http.PostAsJsonAsync("api/export/excel", new
            {
                Title = title,
                Subtitle = subtitle,
                Headers = headers,
                Rows = rows
            });

            if (!res.IsSuccessStatusCode)
            {
                // 서버가 이유를 담아 보냈으면 그대로 보여준다(예: 자료가 너무 많습니다).
                var msg = await TryReadMessageAsync(res);
                _snackbar.Add(msg ?? "엑셀 파일을 만들지 못했습니다. 잠시 후 다시 시도해 주세요.", Severity.Warning);
                return;
            }

            var bytes = await res.Content.ReadAsByteArrayAsync();
            var fileName = $"{title}_{DateTime.Now:yyyyMMdd}.xlsx";

            await _js.InvokeVoidAsync("downloadFileFromBytes",
                fileName,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                Convert.ToBase64String(bytes));

            _snackbar.Add($"엑셀 파일을 내려받았습니다. ({rows.Count:N0}건)", Severity.Success);
        }
        catch (Exception ex)
        {
            // 헌법 #15 — 침묵하지 않는다. 화면에는 개발용어를 보이지 않는다.
            Console.Error.WriteLine("[GridExport] 엑셀 내보내기 실패: " + ex.Message);
            _snackbar.Add("엑셀 파일을 만들지 못했습니다. 잠시 후 다시 시도해 주세요.", Severity.Warning);
        }
    }

    /// <summary>
    /// 화면을 인쇄한다. 브라우저 인쇄창에서 "PDF로 저장" 을 고르면 PDF 가 된다.
    /// </summary>
    /// <param name="title">종이 맨 위에 찍을 제목 (예: "매입매출장").</param>
    /// <param name="subtitle">기간·조건 (예: "2026-01-01 ~ 2026-08-12 · 총 320건").</param>
    /// <remarks>
    /// 🔴 <b>제목을 넘겨야 한다.</b> 안 넘기면 종이에 표만 나온다 —
    /// 거래처·세무사는 우리 화면을 모르므로 <b>무슨 자료인지 알 수가 없다.</b>
    /// </remarks>
    public async Task PrintAsync(string? title = null, string? subtitle = null)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                // 제목 없이 부르던 옛 방식 — 머리말 없이 그냥 인쇄한다(동작은 유지).
                await _js.InvokeVoidAsync("print");
                return;
            }

            await _js.InvokeVoidAsync("hitpanPrintGrid", title, subtitle);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[GridExport] 인쇄 실패: " + ex.Message);
            _snackbar.Add("인쇄 창을 열지 못했습니다.", Severity.Warning);
        }
    }

    /// <summary>
    /// 쪽을 나눈 표의 줄을 모두 펼쳐 인쇄하고, 끝나면 보던 쪽으로 돌린다(20261231 결함 96).
    /// 그냥 인쇄하면 지금 쪽만 찍히는데 머리글은 「총 n건」이라고 한다.
    /// </summary>
    /// <remarks>
    /// 줄을 모두 화면이 이미 갖고 있는 표에만 쓴다. 쪽마다 서버에서 받아 오는 표는 <see cref="PrintFetchedRowsAsync"/>.
    /// 화면에 보이는 줄만 그리는 표(Virtualize)는 안 된다.
    /// </remarks>
    /// <param name="count">표의 전체 줄 수.</param>
    public async Task PrintAllRowsAsync(MudTableBase table, int count, string title, string? subtitle)
    {
        if (count > PrintMaxRows) { await PrintAsync(title, PageOnly(subtitle)); return; }

        var (rowsPerPage, page) = (table.RowsPerPage, table.CurrentPage);
        var expand = count > rowsPerPage;
        if (expand)
        {
            table.SetRowsPerPage(count);
            await Task.Delay(1);   // 펼친 줄이 화면에 그려진 뒤에 인쇄한다
        }
        try
        {
            await PrintAsync(title, subtitle);
        }
        finally
        {
            if (expand)
            {
                table.SetRowsPerPage(rowsPerPage);
                table.NavigateTo(page);
            }
        }
    }

    /// <summary>한 번에 종이로 뽑는 줄 수. 이보다 많으면 화면이 멈출 수 있어 지금 쪽만 인쇄하고 그렇다고 적는다.</summary>
    public const int PrintMaxRows = 5_000;

    private static string PageOnly(string? subtitle)
        => (string.IsNullOrWhiteSpace(subtitle) ? "" : subtitle + " · ") + "줄이 많아 지금 쪽만 인쇄 — 전부는 엑셀로 내보내 주세요";

    /// <summary>쪽마다 서버에서 받아 오는 표를 모두 받아 인쇄하고, 끝나면 보던 쪽을 다시 읽는다(20261231 결함 96).</summary>
    /// <param name="total">화면이 아는 전체 줄 수.</param>
    /// <param name="loadAll">지금 조건의 줄을 모두 받는다(엑셀과 같은 조회).</param>
    /// <param name="hold">줄을 넘기면 표의 읽기가 서버에 묻지 않고 그 줄을 준다. null 이면 전처럼 서버에 묻는다.</param>
    public async Task PrintFetchedRowsAsync<T>(MudTable<T> table, int total, Func<Task<PagedFetchAll.Result<T>>> loadAll,
        Action<List<T>?> hold, string title, Func<int, string?> subtitle)
    {
        if (total > PrintMaxRows) { await PrintAsync(title, PageOnly(subtitle(total))); return; }

        var all = await loadAll();
        if (!all.Ok) { _snackbar.Add("전체 자료를 다 받지 못해 인쇄하지 않았습니다. 다시 시도해 주세요.", Severity.Warning); return; }
        hold(all.Items);
        try
        {
            await table.ReloadServerData();
            await Task.Delay(1);   // 받은 줄이 화면에 그려진 뒤에 인쇄한다
            await PrintAsync(title, subtitle(all.Items.Count));
        }
        finally
        {
            hold(null);
            await table.ReloadServerData();
        }
    }

    private static async Task<string?> TryReadMessageAsync(HttpResponseMessage res)
    {
        try
        {
            var body = await res.Content.ReadFromJsonAsync<ErrorBody>();
            return string.IsNullOrWhiteSpace(body?.Message) ? null : body!.Message;
        }
        catch
        {
            // 본문이 JSON 이 아닐 수 있다 — 그때는 기본 문구를 쓴다(실패로 보지 않는다).
            return null;
        }
    }

    private sealed class ErrorBody
    {
        public string? Message { get; set; }
    }
}
