using System.Net.Http.Headers;
using HitPan.Web.Helpers;
using Microsoft.AspNetCore.Components.Forms;

namespace HitPan.Web.Services;

/// <summary>올릴 준비가 된 영수증(사진은 줄인 뒤).</summary>
public sealed record PreparedReceipt(string Name, byte[] Content);

/// <summary>20261230 결함 71 — 경비 영수증 올리기 · 보기 · 지우기. 막는 것은 서버다.</summary>
public sealed class ExpenseReceiptClient(HttpClient http, ILogger<ExpenseReceiptClient> logger)
{
    public const int MaxBytes = 3 * 1024 * 1024;
    private const int PhotoLongSide = 1600;

    /// <summary>파일을 읽는다. 사진은 브라우저가 긴 쪽 1600픽셀로 줄인다(작은 사진은 키우지 않는다).</summary>
    public async Task<(PreparedReceipt? File, string? Error)> PrepareAsync(IBrowserFile file, CancellationToken ct = default)
    {
        try
        {
            var type = Path.GetExtension(file.Name).ToLowerInvariant() switch
            {
                ".jpg" or ".jpeg" => "image/jpeg",
                ".png" => "image/png",
                ".pdf" => null,
                _ => string.Empty,
            };
            if (type == string.Empty) return (null, "영수증은 jpg · png · pdf 파일만 올릴 수 있습니다.");
            var source = type is null ? file : await file.RequestImageFileAsync(type, PhotoLongSide, PhotoLongSide);
            if (source.Size > MaxBytes) return (null, "영수증은 한 장에 3MB까지 올릴 수 있습니다.");
            await using var stream = source.OpenReadStream(MaxBytes, ct);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, ct);
            return buffer.Length == 0 ? (null, "사진을 읽지 못했습니다. 다른 파일을 골라 주세요.") : (new PreparedReceipt(file.Name, buffer.ToArray()), null);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "영수증 파일을 읽지 못했습니다");
            return (null, "파일을 읽지 못했습니다. 다시 골라 주세요.");
        }
    }

    public async Task<(bool Ok, string Message)> UploadAsync(string source, string expenseId, PreparedReceipt file, CancellationToken ct = default)
    {
        using var form = new MultipartFormDataContent();
        var part = new ByteArrayContent(file.Content);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(part, "file", file.Name);
        return await SendAsync(HttpMethod.Post, source, expenseId, form, "영수증을 올렸습니다.", ct);
    }

    public Task<(bool Ok, string Message)> DeleteAsync(string source, string expenseId, CancellationToken ct = default)
        => SendAsync(HttpMethod.Delete, source, expenseId, null, "영수증을 지웠습니다.", ct);

    /// <summary>파일을 받는다. 못 받으면 까닭.</summary>
    public async Task<(byte[]? Content, string ContentType, string Name, string? Error)> DownloadAsync(string source, string expenseId, CancellationToken ct = default)
    {
        try
        {
            using var r = await http.GetAsync(Url(source, expenseId), ct);
            if (!r.IsSuccessStatusCode)
                return (null, "", "", ApiErrorText.Extract(await r.Content.ReadAsStringAsync(ct), (int)r.StatusCode));
            var type = r.Content.Headers.ContentType?.MediaType ?? "";
            var name = r.Content.Headers.ContentDisposition?.FileNameStar ?? r.Content.Headers.ContentDisposition?.FileName?.Trim('"') ?? "영수증";
            return (await r.Content.ReadAsByteArrayAsync(ct), type, name, null);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "영수증을 받지 못했습니다");
            return (null, "", "", ApiErrorText.ServerUnreachableText);
        }
    }

    private async Task<(bool Ok, string Message)> SendAsync(
        HttpMethod method, string source, string expenseId, HttpContent? body, string done, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(method, Url(source, expenseId)) { Content = body };
            using var r = await http.SendAsync(req, ct);
            return r.IsSuccessStatusCode
                ? (true, done)
                : (false, ApiErrorText.Extract(await r.Content.ReadAsStringAsync(ct), (int)r.StatusCode));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "영수증 요청 실패");
            return (false, ApiErrorText.ServerUnreachableText);
        }
    }

    private static string Url(string source, string expenseId) => $"api/expense-receipts/{source}/{Uri.EscapeDataString(expenseId)}";
}
