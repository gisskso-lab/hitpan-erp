using System.Net.Http.Json;

namespace HitPan.Landing.Components.Pages.Landing;

// 「가입 가능 요금제」 판정 한 곳 (DF-L-004-⑸ F2 · DC-742 · DC-745 · 작업지시서 20261223작2 §3 줄 2).
//   가입 가능 = 요금제 화면이 그리는 목록 − 서비스 준비중. 가입 화면(SignupPage)이 이 판정을 부른다.
//   요금표는 요금제 화면과 가입 화면이 아래 ReadPlansAsync 하나로 읽는다(같은 응답을 다르게 읽지 않게).
//   🔴 여기는 고객을 미리 돌려보내는 자리다. 마지막 관문은 본사 LandingSignupController 다.
public partial class PricingPage
{
    // 랜딩 가격을 보일지 정하는 한 곳 (DC-754). 첫 화면 · 요금제 화면 · 결제 화면이 모두 이 값만 본다.
    //   정식 배포 때 true 로 바꾸면 가격 자리가 다시 보인다. const 로 두면 닿지 않는 코드 경고가 난다.
    //   🔴 켜기 전에 결제 화면부터 고친다 — 그 화면은 본사 값을 읽고도 끝에 코드 속 옛 금액으로 되돌아간다(PaymentPage.OnParametersSet).
    internal static readonly bool ShowPrices = false;

    /// <summary>가격을 보이지 않는 동안 가격 자리에 적는 글.</summary>
    internal const string PriceHiddenText = "정식배포 준비중입니다";

    // 서비스 준비중 요금제 id (DC-745) — 본사 LandingSignupController 의 같은 이름 목록과 늘 같아야 한다.
    //   둘이 어긋나면 SignupPlanMatchGateTests 가 빨강이 된다. 서비스를 시작하면 두 곳에서 함께 뺀다.
    //   운영 요금표의 코드는 철자가 다른 ENTERPRICE 다(12-24 공개 요금제 화면으로 확인). 본사가 나중에 철자나 대소문자를
    //   바로잡아도 계속 막히게 두 철자를 다 두고 대소문자를 가리지 않는다. 비교 방식도 두 쪽이 같아야 한다.
    // ⬛ internal static readonly string[] ComingSoonPlanIds = { "enterprise" };
    internal static readonly string[] ComingSoonPlanIds = { "enterprise", "enterprice" };

    internal static bool IsComingSoon(string planId) =>
        // ⬛ ComingSoonPlanIds.Contains(planId, StringComparer.Ordinal);
        ComingSoonPlanIds.Contains(planId, StringComparer.OrdinalIgnoreCase);

    // 요금표 읽기 한 곳. null = 못 읽음 · 빈 목록 = 읽었는데 파는 요금제가 없음 — 고객에게 할 말이 다르므로 섞지 않는다.
    // ⬛ 앞 글: 못 읽거나 0행이면 코드 속 대체값(GetFallback)으로 판정했다. 운영 요금표의 코드와 글자가 달라
    //   맞게 고른 고객까지 돌려보냈고, 팔지 않는 요금제가 파는 것처럼 보였다.
    private static async Task<List<PlanView>?> ReadPlansAsync(HttpClient http, ILogger logger)
    {
        try
        {
            var resp = await http.GetFromJsonAsync<PublicPricingResponse>("api/landing/pricing/public");
            if (resp is { Success: true, Data: { } rows })
                return rows.Select(MapRow).OrderBy(p => p.DisplayOrder).ToList();
            logger.LogWarning("[Pricing] 요금표 응답이 성공이 아니다 — 못 읽은 것으로 본다");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "[Pricing] 요금표 조회 실패");
        }
        return null;
    }

    /// <summary>카드 대신 보일 한 줄. 카드를 그릴 수 있으면 null. count = 읽은 요금제 수(null = 못 읽음).</summary>
    internal static string? PlanNotice(bool loading, int? count) => loading
        ? "요금제를 불러오는 중입니다."
        : count switch
        {
            null => "요금제를 불러오지 못했습니다. 잠시 뒤 다시 눌러 주세요.",
            0 => "지금은 가입할 수 있는 요금제가 없습니다.",
            _ => null
        };

    /// <summary>
    /// 요금표를 읽었는지와, 가입할 수 있는 요금제면 그 이름(아니면 null). id 는 글자 그대로 맞댄다.
    /// Read 가 false 면 「없다」가 아니라 「모른다」다 — 돌려보내지도, 가입을 보내지도 않는다.
    /// </summary>
    internal static async Task<(bool Read, string? PlanName)> FindSignupPlanNameAsync(HttpClient http, ILogger logger, string planId)
    {
        var plans = await ReadPlansAsync(http, logger);
        return (plans is not null, plans?.FirstOrDefault(p =>
            string.Equals(p.PlanId, planId, StringComparison.Ordinal) && !IsComingSoon(p.PlanId))?.PlanName);
    }
}
