using System.Net.Http.Json;

namespace HitPan.Landing.Components.Pages.Landing;

// 「가입 가능 요금제」 판정 한 곳 (DF-L-004-⑸ F2 · DC-742 · DC-745 · 작업지시서 20261223작2 §3 줄 2).
//   가입 가능 = 요금제 화면이 그리는 목록 − 서비스 준비중. 가입 화면(SignupPage)이 이 판정을 부른다.
//   읽기 · 대체값은 PricingPage.razor 의 것을 그 자리에 둔 채 부른다(06-11 결재 파일 — 옮기지 않는다).
//   🔴 여기는 고객을 미리 돌려보내는 자리다. 마지막 관문은 본사 LandingSignupController 다.
public partial class PricingPage
{
    // 서비스 준비중 요금제 id (DC-745) — 본사 LandingSignupController 의 같은 이름 목록과 늘 같아야 한다.
    //   둘이 어긋나면 SignupPlanMatchGateTests 가 빨강이 된다. 서비스를 시작하면 두 곳에서 함께 뺀다.
    //   운영 요금표의 코드는 철자가 다른 ENTERPRICE 다(12-24 공개 요금제 화면으로 확인). 본사가 나중에 철자나 대소문자를
    //   바로잡아도 계속 막히게 두 철자를 다 두고 대소문자를 가리지 않는다. 비교 방식도 두 쪽이 같아야 한다.
    // ⬛ internal static readonly string[] ComingSoonPlanIds = { "enterprise" };
    internal static readonly string[] ComingSoonPlanIds = { "enterprise", "enterprice" };

    internal static bool IsComingSoon(string planId) =>
        // ⬛ ComingSoonPlanIds.Contains(planId, StringComparer.Ordinal);
        ComingSoonPlanIds.Contains(planId, StringComparer.OrdinalIgnoreCase);

    /// <summary>가입할 수 있는 요금제면 그 이름, 아니면 null. id 는 글자 그대로 맞댄다.</summary>
    internal static async Task<string?> FindSignupPlanNameAsync(HttpClient http, ILogger logger, string planId)
    {
        var plans = GetFallback();
        try
        {
            var resp = await http.GetFromJsonAsync<PublicPricingResponse>("api/landing/pricing/public");
            if (resp?.Success == true && resp.Data is { Count: > 0 } rows)
                plans = rows.Select(MapRow).ToList();
        }
        catch (Exception ex)
        {
            // 요금제 화면과 같은 대체값으로 판정한다 — 이때 못 거른 것은 본사가 거절한다.
            logger.LogWarning(ex, "[Signup] 요금표 조회 실패 — 대체값으로 가입 가능 여부를 판정한다");
        }

        return plans.FirstOrDefault(p =>
            string.Equals(p.PlanId, planId, StringComparison.Ordinal) && !IsComingSoon(p.PlanId))?.PlanName;
    }
}
