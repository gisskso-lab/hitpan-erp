using System.Net.Http.Json;
using System.Text.Json;
using HitPan.Web.Models;

namespace HitPan.Web.Services;

/// <summary>
/// 단가 참고값 4종을 읽어 온다 — 명세서 화면 말풍선용 (20260820작4 · 설계2 C안).
/// </summary>
/// <remarks>
/// <para>
/// 🔴 <b>사장님 설계 (2026-08-20)</b>: <i>"단가는 모든 워크플로우 명세서 작성시
/// (발주,판매,반품,견적,수주,판매) <b>직접 작성이 가능하되</b>, 마우스 커서 갖다대면,
/// 업체특별단가·최종단가·표준단가·혹은 상품특별단가를 고객이 볼 수 있도록"</i>
/// </para>
///
/// <para>
/// 🔴 <b>읽은 값을 담아 두지 않는다(20270101).</b> 전표에서 상품을 고르면 이 값이 단가 칸에 저절로 들어간다.
/// 담아 두던 때는 특별단가를 지우거나 고친 뒤에도, 다른 사람이 바꾼 뒤에도 옛 단가가 들어갔다.
/// 이 서비스는 브라우저 탭이 살아 있는 동안 하나라서, 담아 둔 값도 새로 고칠 때까지 남는다.
/// </para>
///
/// <para>
/// ⚠️ <b>업체가 안 정해졌으면 부르지 않는다.</b> 명세서는 업체를 고르기 전에도 줄을 만들 수 있고,
/// 그때 부르면 서버가 <c>null</c> 을 주거나 헛일이 된다.
/// </para>
/// </remarks>
public sealed class PriceHintService(HttpClient http)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// 참고값을 읽는다. 업체나 상품이 비어 있으면 <c>null</c>.
    /// </summary>
    /// <param name="isPurchase">
    /// 🔴 발주·매입·반품이면 <c>true</c>(산 값), 견적·수주·판매면 <c>false</c>(판 값).
    /// <b>최종단가의 출처가 갈린다.</b>
    /// </param>
    public async Task<PriceHint?> GetAsync(
        string? partnerId, string? itemId, bool isPurchase, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(partnerId) || string.IsNullOrWhiteSpace(itemId))
        {
            return null;
        }

        try
        {
            var path = $"api/partners/{Uri.EscapeDataString(partnerId)}"
                + $"/price-hint/{Uri.EscapeDataString(itemId)}?purchase={(isPurchase ? "true" : "false")}";
            return await http.GetFromJsonAsync<PriceHint>(path, JsonOptions, ct);
        }
        catch (Exception ex)
        {
            // 헌법 #15 — 빈 catch 금지. 참고값을 못 읽었다고 명세서 작성이 막히면 안 된다.
            //   말풍선이 안 뜰 뿐이고, 사람은 여전히 단가를 직접 칠 수 있다.
            Console.WriteLine($"[PriceHintService.GetAsync] Error: {ex.Message}");
            return null;
        }
    }
}
