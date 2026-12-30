using System.Net.Http;
using Microsoft.JSInterop;
using MudBlazor;

namespace HitPan.Web.Services;

public class DocumentService
{
    private readonly HttpClient _http;
    private readonly IJSRuntime _js;
    private readonly HitPanProtectedLocalStorage _storage;
    private readonly ISnackbar _snackbar;

    public DocumentService(HttpClient http, IJSRuntime js, HitPanProtectedLocalStorage storage, ISnackbar snackbar)
    {
        _http = http;
        _js = js;
        _storage = storage;
        _snackbar = snackbar;
    }

    /// <summary>엑셀을 내려받는다. 못 받으면 까닭을 알리고 거짓(여러 장을 도는 화면은 거기서 멈춘다).</summary>
    public async Task<bool> DownloadExcelAsync(string docType, string docId)
    {
        var url = await BuildDocumentUrlAsync(docType, docId, "excel");
        if (url is null) return false;
        await _js.InvokeVoidAsync("hitpan.openFile", url);
        return true;
    }

    /// <summary>PDF 를 내려받는다. 못 받으면 까닭을 알리고 거짓.</summary>
    public async Task<bool> DownloadPdfAsync(string docType, string docId)
    {
        var url = await BuildDocumentUrlAsync(docType, docId, "pdf");
        if (url is null) return false;
        await _js.InvokeVoidAsync("hitpan.openFile", url);
        return true;
    }

    /// <summary>
    /// 같은 PDF 를 인쇄창까지 보낸다 (20261021작 절 C-3).
    /// </summary>
    /// <remarks>
    /// 🔴 화면을 찍지 않는다 — 「인쇄」·「PDF」·「이메일」이 <b>같은 PDF</b> 를 쓴다.
    /// 서버는 <c>?disposition=inline</c> 일 때만 바로 열리게 돌려준다(기본은 내려받기).
    /// 돌려주는 값은 <b>어느 길로 갔나</b> 다 — <c>window</c>(새 창) · <c>download</c>(내려받기) ·
    /// <c>failed</c>. 화면은 이 값으로 고객에게 다음 할 일을 알려 준다.
    /// </remarks>
    public async Task<string> PrintPdfAsync(string docType, string docId)
    {
        var url = await BuildDocumentUrlAsync(docType, docId, "pdf");
        if (url is null) return "failed";
        var inlineUrl = url.Contains('?') ? $"{url}&disposition=inline" : $"{url}?disposition=inline";
        return await _js.InvokeAsync<string>("hitpan.printPdf", inlineUrl);
    }

    /// <summary>
    /// 다운로드 URL 생성 — 보안 정책:
    /// 1) 서버에 POST /documents/{type}/{id}/download-token 요청
    /// 2) 서버가 2시간 유효 + doc_id 바인딩된 전용 토큰 발급
    /// 3) 그 토큰으로 GET 다운로드 URL 구성
    /// → 로그인 access 토큰은 URL에 노출되지 않음.
    /// 결함 98 — 못 받으면 까닭을 알리고 null. 토큰 없는 주소를 새 창으로 열지 않는다(빈 오류 창만 보였다).
    /// </summary>
    private async Task<string?> BuildDocumentUrlAsync(string docType, string docId, string format)
    {
        var (url, error) = await DocumentDownloadLink.GetAsync(_http, docType, docId, format);
        if (error is not null) _snackbar.Add(error, Severity.Error);
        return url;
    }
}
