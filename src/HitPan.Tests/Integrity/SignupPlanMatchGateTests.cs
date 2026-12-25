using System.Text.RegularExpressions;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 랜딩과 본사가 「가입 가능 요금제」를 같은 뜻으로 읽는가 (DF-L-004-⑸ · 설계 20261223 §3-3 · 작업지시서 20261223작2 §3 줄 5).
///
/// <para>랜딩과 본사 API 는 서로 프로젝트 참조가 없어 같은 값을 두 자리에 적는다. 원본 파일을 읽어 셋을 맞댄다:
/// ① 서비스 준비중 id 목록과 그 비교 방식 ② plan 이 없을 때의 기본 id ③ 「사용 중 + 보이기」 조건.
/// ②가 어긋나면 큰 단추 가입이 서버에서 다른 요금제로 적히거나 전부 거절된다.</para>
///
/// <para>DB 가 없어도 돈다. 실제 거절(400 · 쓰기 0)은 <see cref="BackofficeAnonymousEntrySealGateTests"/> 가,
/// 랜딩의 돌려보냄은 <see cref="SignupPlanRedirectGateTests"/> 가 잰다.</para>
/// </summary>
public sealed class SignupPlanMatchGateTests
{
    private const string LandingPlansPath = "src/HitPan.Landing/Components/Pages/Landing/PricingPage.razor.cs";
    private const string SignupPagePath = "src/HitPan.Landing/Components/Pages/Landing/SignupPage.razor";
    private const string SignupApiPath = "src/HitPan.Backoffice.API/Controllers/LandingSignupController.cs";
    private const string PublicApiPath = "src/HitPan.Backoffice.API/Controllers/LandingPublicController.cs";

    private const string AdminPricingPath = "src/HitPan.Backoffice/Components/Pages/Platform/AdminPricing.razor";

    private const string ComingSoon = "준비중 목록";
    private const string Comparison = "준비중 비교 방식";
    private const string DefaultId = "기본 id";
    private const string Condition = "사용 중 + 보이기 조건";

    private sealed record Sources(string LandingPlans, string SignupPage, string SignupApi, string PublicApi);

    [Fact(DisplayName = "G-SPM-1 준비중 목록 · 기본 id · 「사용 중 + 보이기」 조건이 랜딩과 본사에서 같다")]
    public void 랜딩과_본사가_같다()
    {
        Assert.Empty(Mismatches(Load()));
    }

    // 음성 대조군 — 한쪽만 바꾼 사본에서 바로 그 항목이 잡혀야 위 초록이 뜻을 갖는다.
    [Theory(DisplayName = "G-SPM-1n 음성 대조군 — 한쪽만 바꾼 사본은 바로 그 항목이 잡힌다")]
    [InlineData("랜딩 목록 비움", ComingSoon)]
    [InlineData("본사 목록 비움", ComingSoon)]
    [InlineData("랜딩 비교 방식 바꿈", Comparison)]
    [InlineData("본사 비교 방식 바꿈", Comparison)]
    [InlineData("랜딩 기본 id 바꿈", DefaultId)]
    [InlineData("본사 기본 id 바꿈", DefaultId)]
    [InlineData("가입 확인에서 보이기 조건 뺌", Condition)]
    [InlineData("공개 목록에서 보이기 조건 뺌", Condition)]
    public void 한쪽만_바꾸면_잡힌다(string mutation, string expected)
    {
        var s = Load();
        var mutated = mutation switch
        {
            "랜딩 목록 비움" => s with { LandingPlans = Change(s.LandingPlans, @"(ComingSoonPlanIds = \{)[^}]*(\})", "$1 $2") },
            "본사 목록 비움" => s with { SignupApi = Change(s.SignupApi, @"(ComingSoonPlanIds = \{)[^}]*(\})", "$1 $2") },
            "랜딩 비교 방식 바꿈" => s with { LandingPlans = Change(s.LandingPlans, ComparerPattern, "${1}Ordinal)") },
            "본사 비교 방식 바꿈" => s with { SignupApi = Change(s.SignupApi, ComparerPattern, "${1}Ordinal)") },
            "랜딩 기본 id 바꿈" => s with { SignupPage = Change(s.SignupPage, @"Plan \?\? ""[^""]*""", @"Plan ?? ""gate-other""") },
            "본사 기본 id 바꿈" => s with { SignupApi = Change(s.SignupApi, @"(string PlanType \{ get; set; \} = )""[^""]*""", @"$1""gate-other""") },
            "가입 확인에서 보이기 조건 뺌" => s with { SignupApi = Change(s.SignupApi, @" AND is_visible = 1", "") },
            "공개 목록에서 보이기 조건 뺌" => s with { PublicApi = Change(s.PublicApi, @" AND is_visible = 1", "") },
            _ => throw new ArgumentOutOfRangeException(nameof(mutation), mutation, null)
        };

        Assert.Equal(new[] { expected }, Mismatches(mutated));
    }

    // 본사 요금제 화면의 계정 수 칸 이름 — ERP 는 대표를 포함해 센다(DC-055). 「자식계정 수」로 적으면 본사가 넣은 수보다
    //   자식 한 명이 덜 만들어진다. 등록 · 수정 두 칸 모두 본다.
    [Fact(DisplayName = "G-SPM-2 본사 요금제 화면의 계정 수 칸은 「기본 계정 수(대표 포함)」이다 (등록 · 수정 두 칸)")]
    public void 본사_계정_수_칸_이름은_대표를_포함한다()
    {
        var labels = Captures(Read(AdminPricingPath), @"@bind-Value=""(?:_new|plan)\.MaxUsers""[^>]*? Label=""([^""]*)""");
        Assert.Equal(new[] { "기본 계정 수(대표 포함)", "기본 계정 수(대표 포함)" }, labels);
    }

    private static List<string> Mismatches(Sources s)
    {
        var found = new List<string>();

        if (!ComingSoonIds(s.LandingPlans).SetEquals(ComingSoonIds(s.SignupApi)))
            found.Add(ComingSoon);

        // 대소문자만 다른 코드도 막아야 한다(운영 코드는 대문자다) — 두 쪽 모두 가리지 않는 비교여야 한다.
        if (Comparer(s.LandingPlans) != "OrdinalIgnoreCase" || Comparer(s.SignupApi) != "OrdinalIgnoreCase")
            found.Add(Comparison);

        // 가입 화면은 판정 때와 제출 때 두 번 기본 id 를 채운다 — 그 둘과 본사 기본값이 모두 하나여야 한다.
        var defaults = Captures(s.SignupPage, @"Plan \?\? ""([^""]*)""")
            .Concat(Captures(s.SignupApi, @"string PlanType \{ get; set; \} = ""([^""]*)"""));
        if (defaults.Distinct(StringComparer.Ordinal).Count() != 1)
            found.Add(DefaultId);

        var signupCondition = Single(s.SignupApi, @"FROM pricing_plans\s+WHERE plan_id = @PlanId AND ([^""]+?)\s*""");
        var publicCondition = Single(s.PublicApi, @"FROM pricing_plans\s+WHERE ([^""]+?)\s+ORDER BY");
        if (!string.Equals(signupCondition, publicCondition, StringComparison.Ordinal))
            found.Add(Condition);

        return found;
    }

    private const string ComparerPattern = @"(ComingSoonPlanIds\.Contains\([^)]*StringComparer\.)(\w+)\)";

    private static string Comparer(string source)
    {
        var m = Assert.Single(Regex.Matches(source, ComparerPattern));
        return m.Groups[2].Value;
    }

    private static HashSet<string> ComingSoonIds(string source) =>
        Regex.Matches(Single(source, @"ComingSoonPlanIds = \{([^}]*)\}"), @"""([^""]*)""")
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);

    private static List<string> Captures(string source, string pattern)
    {
        var values = Regex.Matches(source, pattern).Select(m => m.Groups[1].Value).ToList();
        Assert.True(values.Count > 0, $"맞댈 자리를 원본에서 못 찾았다 — 꼴이 바뀌었으면 이 시험도 고친다: {pattern}");
        return values;
    }

    private static string Single(string source, string pattern) => Assert.Single(Captures(source, pattern));

    private static string Change(string source, string pattern, string replacement)
    {
        var changed = Regex.Replace(source, pattern, replacement);
        Assert.NotEqual(source, changed);
        return changed;
    }

    private static Sources Load() => new(
        Read(LandingPlansPath), Read(SignupPagePath), Read(SignupApiPath), Read(PublicApiPath));

    // 주석 줄은 뺀다 — 주석 속 옛 글자가 맞대기를 속이지 않게.
    private static string Read(string relativePath) =>
        string.Join('\n', File.ReadAllLines(Path.Combine(RepoRoot(), relativePath))
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "HitPan.sln"))) return dir.Parent!.FullName;
            dir = dir.Parent;
        }
        throw new Xunit.Sdk.XunitException("HitPan.sln 을 못 찾았다 — 원본 파일을 읽을 수 없다.");
    }
}
