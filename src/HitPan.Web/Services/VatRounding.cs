using System.Net.Http.Json;
using HitPan.Contracts;
using Microsoft.Extensions.Logging;

namespace HitPan.Web.Services;

/// <summary>이 브라우저에 로그인한 회사의 부가세 끝전 설정(20261230 D9 2번).</summary>
/// <remarks>
/// 브라우저 하나에는 한 회사만 로그인하므로 한 자리에 담아도 섞이지 않는다. 서버와 함께 쓰는 <c>HitPan.Contracts</c> 에는 두지 않는다.
/// 못 읽었으면 「반올림」으로 보이고, 저장할 때 서버가 회사 설정대로 바로잡는다.
/// </remarks>
public static class VatRounding
{
    private const string Address = "api/settings/vat-rounding";

    /// <summary>전표 화면의 세금 셈이 쓰는 값.</summary>
    public static string Current { get; private set; } = LineTax.Round;

    /// <summary>서버에서 읽은 값을 담는다. 빈 값은 「반올림」이다. 로그아웃할 때도 빈 값으로 부른다.</summary>
    public static void Set(string? mode) => Current = string.IsNullOrWhiteSpace(mode) ? LineTax.Round : mode.Trim();

    /// <summary>「반올림 / 버림」 가운데 실제 셈과 같은 쪽. 둘로 나타낼 수 없는 옛 값(올림)이면 <c>null</c>. 저장된 값은 바꾸지 않는다.</summary>
    /// <param name="mode">저장된 값. <see cref="LineTax.ToWon"/> 이 읽는 대로 가른다.</param>
    public static string? ChoiceOf(string? mode) => (mode ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        LineTax.Truncate or "floor" => LineTax.Truncate,
        "ceil" => null,
        _ => LineTax.Round
    };

    /// <summary>회사 설정을 읽어 담는다. 못 읽으면 <c>null</c> 을 돌려주고 「반올림」으로 셈한다.</summary>
    public static async Task<string?> LoadAsync(HttpClient http, ILogger logger, CancellationToken ct = default)
    {
        string? mode = null;
        try
        {
            mode = (await http.GetFromJsonAsync<Body>(Address, ct).ConfigureAwait(false))?.VatRoundType;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "부가세 끝전 설정 조회 실패");
        }
        Set(mode);
        return mode;
    }

    /// <summary>회사 설정 한 칸만 저장한다. 저장되면 이 화면의 셈에도 바로 쓴다.</summary>
    public static async Task<bool> SaveAsync(HttpClient http, ILogger logger, string mode, CancellationToken ct = default)
    {
        try
        {
            using var res = await http.PutAsJsonAsync(Address, new Body(mode), ct).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode) return false;
            Set(mode);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "부가세 끝전 설정 저장 실패");
            return false;
        }
    }

    private sealed record Body(string? VatRoundType);
}
