using System.Collections.Concurrent;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HitPan.Landing.Components.Pages.Landing;
using HitPan.Landing.Components.Pages.Landing.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 가입 화면이 고객을 어느 주소에 남기는가 (DF-L-004-⑸ · 작업리뷰서 V-1 · V-2).
///
/// <para>글자가 아니라 동작: 랜딩의 실물 <see cref="SignupPage"/> 를 그리고 양식의 제출 신호를 보낸 뒤 주소를 본다.
/// 운영과 같은 꼴이다 — 랜딩은 화면마다 따로 살아 있고 안쪽 라우터가 없어서, 주소가 바뀌어도 새 화면이 올 때까지
/// 가입 화면이 살아서 바뀐 주소를 받는다. 대역은 본사 응답 · 주소 이동 · 브라우저 호출 셋뿐이다.</para>
///
/// <para>DB 가 필요 없다. 양식 칸은 시험이 직접 채운다(칸마다의 확인 단추는 이 시험의 대상이 아니다).</para>
/// </summary>
public sealed class SignupPlanRedirectGateTests
{
    private const string Verify = "signup/verify";
    private const string Pricing = "pricing";

    [Theory(DisplayName = "G-SPR-1 가입이 접수된 고객은 인증 안내에 남는다 — 기본 요금제를 팔지 않는 판 포함")]
    [InlineData("/signup?plan=PRO", "PRO", "PRO")]                       // 운영 꼴: 기본 요금제(basic) 없음
    [InlineData("/landing/signup?plan=PRO", "PRO", "PRO")]               // 가입 화면의 다른 주소
    [InlineData("/signup?plan=pro", "basic,pro", "pro")]                 // 대조군: 기본 요금제를 파는 판
    [InlineData("/signup", "basic,pro", "basic")]                        // 대조군: 고르지 않고 들어온 고객
    public async Task 접수된_고객은_인증_안내에_남는다(string entry, string sold, string sentPlan)
    {
        await using var page = await SignupHost.OpenAsync(entry, sold);
        Assert.Empty(page.Moves);                       // 들어올 때는 돌려보내지 않았다

        await page.SubmitAsync();

        Assert.Equal(new[] { sentPlan }, page.SentPlans);   // 접수까지 실제로 갔다
        Assert.Equal(new[] { Verify }, page.Moves);         // 그 뒤 인증 안내로 한 번만 옮겼다
        Assert.Equal(1, page.PriceReads);                   // 옮겨 간 뒤 요금제를 다시 판정하지 않았다
    }

    [Theory(DisplayName = "G-SPR-2 고를 수 없는 요금제로 들어오면 요금제 화면으로 보낸다")]
    [InlineData("/signup?plan=zzz", "PRO")]                              // 요금표에 없음
    [InlineData("/signup", "PRO")]                                       // 고르지 않음 + 기본 요금제를 팔지 않음
    [InlineData("/landing/signup?plan=zzz", "PRO")]
    [InlineData("/signup?plan=enterprise", "PRO,enterprise")]            // 서비스 준비중
    [InlineData("/signup?plan=ENTERPRICE", "PRO,ENTERPRICE")]            // 서비스 준비중 — 운영 요금표의 철자
    public async Task 고를_수_없으면_요금제_화면으로_보낸다(string entry, string sold)
    {
        await using var page = await SignupHost.OpenAsync(entry, sold);
        Assert.Equal(new[] { Pricing }, page.Moves);
        Assert.Empty(page.Alerts);                          // 아직 채운 것이 없는 고객에게는 창을 띄우지 않는다
    }

    [Fact(DisplayName = "G-SPR-3 요금표를 기다리는 사이 다른 화면으로 나간 고객은 끌어오지 않는다 (대조군 = 남아 있으면 보낸다)")]
    public async Task 기다리는_사이_나간_고객은_끌어오지_않는다()
    {
        await using (var left = await SignupHost.OpenAsync("/signup?plan=zzz", "PRO", holdPrices: true))
        {
            await left.LeaveAsync("/");
            await left.ReleasePricesAsync();
            Assert.Equal(new[] { "" }, left.Moves);
        }

        await using var stayed = await SignupHost.OpenAsync("/signup?plan=zzz", "PRO", holdPrices: true);
        await stayed.ReleasePricesAsync();
        Assert.Equal(new[] { Pricing }, stayed.Moves);
    }

    [Fact(DisplayName = "G-SPR-4 요금제 화면 — 준비중 카드는 안 눌리는 「서비스 준비중」 단추이고 가입 링크가 없다 (대조군 = 파는 카드는 링크)")]
    public async Task 준비중_카드에는_가입_링크가_없다()
    {
        await using var page = await SignupHost.OpenAsync<PricingPage>("/pricing", "PRO,ENTERPRICE");
        Assert.Equal(new[] { "/signup?plan=PRO" }, page.AttributeValues("href"));
        Assert.Contains(" disabled", Assert.Single(page.Markups(), m => m.Contains("서비스 준비중", StringComparison.Ordinal)));
    }

    [Theory(DisplayName = "G-SPR-5 요금표를 못 읽으면 고객을 돌려보내지 않고 고른 요금제로 다시 확인한다 — 확인 전에는 가입을 보내지 않는다")]
    [InlineData("오류", true)]
    [InlineData("깨진 글", true)]
    [InlineData("실패 답", true)]
    [InlineData("오류", false)]          // 「다시 확인」을 누르지 않고 제출만 다시 누르는 고객
    public async Task 못_읽으면_돌려보내지_않는다(string failure, bool pressesRetry)
    {
        await using var page = await SignupHost.OpenAsync("/signup?plan=PRO", "PRO", priceFailure: failure);
        Assert.Empty(page.Moves);
        Assert.Equal(new[] { "다시 확인" }, page.RetryButtons());

        await page.SubmitAsync();
        Assert.Empty(page.SentPlans);                       // 확인 안 된 요금제는 보내지 않는다
        Assert.Empty(page.Moves);

        page.RestorePrices();
        if (pressesRetry) await page.ClickAsync("다시 확인");
        else await page.SubmitAsync();
        Assert.Empty(page.RetryButtons());
        Assert.Contains("이름-PRO · 베타1 기간 무료", page.AttributeValues("value"));
        Assert.Empty(page.SentPlans);                       // 고객이 이름을 본 뒤 다시 눌러야 간다

        await page.SubmitAsync();
        Assert.Equal(new[] { "PRO" }, page.SentPlans);      // 처음 고른 그 요금제
        Assert.Equal(new[] { Verify }, page.Moves);
    }

    [Theory(DisplayName = "G-SPR-6 요금제가 모두 중지되면 양식을 채우기 전에 요금제 화면으로 보낸다 — 못 읽은 것과 다르다")]
    [InlineData("/signup?plan=basic")]                       // 코드 속 옛 대체값에 있던 코드
    [InlineData("/signup")]
    public async Task 모두_중지면_들어올_때_보낸다(string entry)
    {
        await using var page = await SignupHost.OpenAsync(entry, "");
        Assert.Equal(new[] { Pricing }, page.Moves);
    }

    [Fact(DisplayName = "G-SPR-7 요금제 화면 · 홈 — 못 읽거나 파는 요금제가 없으면 카드를 그리지 않는다 (대조군 = 다시 읽히면 그린다)")]
    public async Task 못_읽으면_카드를_그리지_않는다()
    {
        await NoCardsAsync<PricingPage>("/pricing", "href");
        await NoCardsAsync<PricingSection>("/", "Href");
    }

    private static async Task NoCardsAsync<TPage>(string entry, string linkAttribute) where TPage : IComponent
    {
        await using (var none = await SignupHost.OpenAsync<TPage>(entry, ""))
        {
            Assert.Empty(none.AttributeValues(linkAttribute));
            Assert.Empty(none.RetryButtons());               // 다시 눌러도 없는 것은 없다
            Assert.Contains("지금은 가입할 수 있는 요금제가 없습니다.", none.Texts());
        }

        await using var unread = await SignupHost.OpenAsync<TPage>(entry, "PRO", priceFailure: "오류");
        Assert.Empty(unread.AttributeValues(linkAttribute));
        Assert.Contains("요금제를 불러오지 못했습니다. 잠시 뒤 다시 눌러 주세요.", unread.Texts());

        unread.RestorePrices();
        await unread.ClickAsync("다시 불러오기");
        Assert.Equal(new[] { "/signup?plan=PRO" }, unread.AttributeValues(linkAttribute));
        Assert.Empty(unread.RetryButtons());
    }

    [Fact(DisplayName = "G-SPR-8 본사가 답 없이 매달리면 정한 시간 뒤 「못 읽음」으로 열리고, 다시 읽히면 가입된다")]
    public async Task 매달리면_정한_시간_뒤_못_읽음이다()
    {
        await using var page = await SignupHost.OpenAsync("/signup?plan=PRO", "PRO", holdPrices: true, readLimit: TimeSpan.FromMilliseconds(50));
        await page.WaitForAsync(() => page.RetryButtons().Length > 0);
        Assert.Equal(new[] { "다시 확인" }, page.RetryButtons());
        Assert.Equal(1, page.PriceReadsStopped);            // 매달린 요청을 남겨 두지 않고 끊었다
        Assert.Empty(page.Moves);

        await page.SubmitAsync();
        await page.WaitForAsync(() => page.PriceReadsStopped == 2);
        Assert.Empty(page.SentPlans);
        Assert.Empty(page.Moves);

        page.SetReadLimit(page.ShippedReadLimit);
        await page.ReleasePricesAsync();
        await page.ClickAsync("다시 확인");
        await page.SubmitAsync();
        Assert.Equal(new[] { "PRO" }, page.SentPlans);
        Assert.Equal(new[] { Verify }, page.Moves);
    }

    [Fact(DisplayName = "G-SPR-9 실제로 쓰는 제한은 몇 초다 — 그 안에 온 답은 받는다")]
    public async Task 제한은_몇_초다()
    {
        await using var page = await SignupHost.OpenAsync("/signup?plan=PRO", "PRO", holdPrices: true);
        Assert.InRange(page.ShippedReadLimit, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(10));
        Assert.Empty(page.RetryButtons());                  // 아직 기다리는 중
        await page.ReleasePricesAsync();
        Assert.Contains("이름-PRO · 베타1 기간 무료", page.AttributeValues("value"));
        Assert.Equal(0, page.PriceReadsStopped);
    }

    [Theory(DisplayName = "G-SPR-10 다시 확인이 되면 「확인하지 못했습니다」 글만 거두고 다른 오류 글은 둔다")]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public async Task 확인되면_앞의_실패_글만_거둔다(bool filled, int errorsLeft)
    {
        await using var page = await SignupHost.OpenAsync("/signup?plan=PRO", "PRO", priceFailure: "오류");
        await page.SubmitAsync(filled);
        Assert.Contains(filled ? Unread : "필수 약관 3건의 전문(全文)을 모두 열어보신 후 동의해주세요.", page.Errors());

        page.RestorePrices();
        await page.ClickAsync("다시 확인");
        Assert.Contains("이름-PRO · 베타1 기간 무료", page.AttributeValues("value"));
        Assert.Equal(errorsLeft, page.Errors().Length);
        Assert.DoesNotContain(Unread, page.Texts());
    }

    [Theory(DisplayName = "G-SPR-11 보내거나 「다시 확인」을 눌렀는데 고를 수 없는 요금제면 까닭을 먼저 보이고 요금제 화면으로 보낸다")]
    [InlineData("/signup", false)]                           // 큰 단추 — 기본 요금제를 팔지 않는 판
    [InlineData("/signup?plan=zzz", false)]
    [InlineData("/signup?plan=zzz", true)]                   // 제출하지 않고 「다시 확인」 단추만 누른 고객
    public async Task 누른_뒤_없는_요금제면_까닭을_보인다(string entry, bool pressesRetry)
    {
        await using var page = await SignupHost.OpenAsync(entry, "PRO", priceFailure: "오류");
        Assert.Empty(page.Alerts);
        page.RestorePrices();

        if (pressesRetry) await page.ClickAsync("다시 확인");
        else await page.SubmitAsync();

        Assert.Equal(new[] { ("지금은 가입할 수 없는 요금제입니다. 요금제 화면에서 다시 골라 주세요.", 0) }, page.Alerts); // 0 = 옮기기 전
        Assert.Equal(new[] { Pricing }, page.Moves);
        Assert.Empty(page.SentPlans);
    }

    // ── 가격 숨김(DC-754) ─────────────────────────────────────────
    // 본사 대역의 값(987654) · 결제 화면 코드 속 옛 값 · 가격에 붙는 글. 「월 50건」(특징)은 걸리지 않는다.
    private static readonly string[] PriceMarks =
    {
        "987654", "987,654", "29,000", "49,000", "100,000", "29000", "49000", "100000",
        "₩", "원/월", "/월", "10,000", "기기 추가", "서버 구축비용"
    };
    private const string PriceSoon = "정식배포 준비중입니다";

    [Theory(DisplayName = "G-SPR-12 요금제 화면 · 홈 — 카드마다 가격 자리에 준비중 안내만 있고 가격 · 기기 글이 없다 (대조군 = 특징 · 가입 링크는 그대로)")]
    [InlineData("요금제 화면")]
    [InlineData("홈")]
    public Task 카드에_가격이_없다(string screen) => screen == "홈"
        ? NoPriceCardsAsync<PricingSection>("/")
        : NoPriceCardsAsync<PricingPage>("/pricing");

    private static async Task NoPriceCardsAsync<TPage>(string entry) where TPage : IComponent
    {
        await using (var page = await SignupHost.OpenAsync<TPage>(entry, "basic,pro,enterprise"))
        {
            Assert.Empty(Found(page, PriceMarks.Append("기기")));
            Assert.Equal(3, page.Texts().Count(t => t.Trim() == PriceSoon));
            Assert.Equal(3, page.Texts().Count(t => t.Contains("전자세금계산서 발행 월 50건", StringComparison.Ordinal)));
            Assert.Equal(new[] { "/signup?plan=basic", "/signup?plan=pro" }, page.AttributeValues("href"));
        }

        await using var unread = await SignupHost.OpenAsync<TPage>(entry, "PRO", priceFailure: "오류");
        Assert.Empty(Found(unread, PriceMarks.Append("기기")));
    }

    [Theory(DisplayName = "G-SPR-13 결제 화면 — 금액 두 자리에 준비중 안내만 있고 코드 속 옛 금액도 없다 · 단추는 「결제하기」")]
    [InlineData("basic", null, false)]
    [InlineData("pro", null, false)]
    [InlineData("enterprise", null, false)]
    [InlineData("basic", "오류", false)]
    [InlineData("enterprise", "오류", false)]
    [InlineData("pro", null, true)]                          // 본사의 답을 기다리는 동안
    public async Task 결제_화면에_가격이_없다(string plan, string? failure, bool waiting)
    {
        await using var page = await SignupHost.OpenAsync<PaymentPage>($"/payment?plan={plan}", "basic,pro,enterprise", waiting, failure);
        Assert.Equal(1, page.PriceReads);                    // 요금표를 읽는 데까지 실제로 갔다
        Assert.Empty(Found(page, PriceMarks));
        Assert.Equal(2, page.Texts().Count(t => t.Trim() == PriceSoon));
        Assert.Contains("결제하기", page.ButtonTexts());
    }

    /// <summary>화면 글에서 찾은 가격 표시와 그 글(앞 40자).</summary>
    private static string[] Found(SignupHost page, IEnumerable<string> marks) => marks
        .SelectMany(mark => page.Written().Where(t => t.Contains(mark, StringComparison.Ordinal))
            .Select(t => t.Trim()).Select(t => $"{mark} ← {t[..Math.Min(40, t.Length)]}"))
        .Distinct().ToArray();

    // ── 가격 숨김 — 화면 전체(CTO C-4) ───────────────
    // 정해 둔 금액이 아니라 꼴로 찾는다. 띄어쓰기는 한 덩어리 글 안에서만 건너뛴다(줄바꿈 = 다른 덩어리) —
    //   가입 화면의 연락처 보기 「010-0000-0000」 바로 다음 칸 이름이 「원하시는 ERP 주소」라, 덩어리를 이으면 「0원」으로 잘못 걸린다.
    private static readonly Regex PriceShape = new(
        @"[0-9][0-9,.]* *[십백천만억]* *원|[₩￦]|/ *월|기기 *추가|기기 *[0-9]+ *대|기기 *무제한", RegexOptions.CultureInvariant);

    private static string[] PriceShapes(string screen) => screen.Split('\n')
        .Where(line => PriceShape.IsMatch(line)).Select(line => $"{PriceShape.Match(line).Value} ← {line}").ToArray();

    [Theory(DisplayName = "G-SPR-23 첫 화면 · 가입 화면 — 머리부터 큰 제목 · 바닥 띠까지 통째로 가격 · 기기 글이 없다 (대조군 = 있어야 할 글)")]
    [InlineData("/", "basic,pro,enterprise", 3, "처음 쓰는 사람도 3분 안에", "왜 히트판인가요?", "오늘 시작하세요", "사업자등록번호: ")]
    [InlineData("/landing", "basic,pro,enterprise", 3, "처음 쓰는 사람도 3분 안에", "왜 히트판인가요?", "오늘 시작하세요", "사업자등록번호: ")]
    [InlineData("/signup", "basic,PRO", 0, "회원가입", "원하시는 ERP 주소", "가입 신청하기", "© 2026 히트판 ERP")]
    [InlineData("/signup?plan=PRO", "basic,PRO", 0, "회원가입", "원하시는 ERP 주소", "가입 신청하기", "© 2026 히트판 ERP")]
    public async Task 화면_전체에_가격이_없다(string entry, string sold, int soonCards, params string[] mustShow)
    {
        await using var page = await SignupHost.OpenAsync<HitPan.Landing.Components.Routes>(entry, sold);
        var screen = page.ScreenText();
        Assert.Empty(page.Moves);                            // 다른 화면으로 옮겨 가지 않았다
        Assert.All(mustShow.Append("무료 체험"), text => Assert.Contains(text, screen, StringComparison.Ordinal)); // 「무료 체험」 = 머리 띠
        Assert.Equal(soonCards, screen.Split(PriceSoon).Length - 1);

        Assert.Empty(PriceShapes(screen));
        Assert.Empty(Found(page, PriceMarks));
    }

    [Theory(DisplayName = "G-SPR-24 가격 꼴 찾기 — 처음 보는 금액도 걸리고, 가격이 아닌 글은 안 걸린다")]
    [InlineData("<h1>월 <b>31,900</b>원부터</h1>", true)]
    [InlineData("<p>2만 9천 원</p>", true)]
    [InlineData("<span>&#8361;</span>", true)]
    [InlineData("<span>31900</span> / 월", true)]
    [InlineData("<a title=\"기기 추가\">안내</a>", true)]
    [InlineData("<li>기기 <b>5</b>대 (모바일 포함)</li>", true)]
    [InlineData("<li>기기 무제한</li>", true)]
    [InlineData("<li>전자세금계산서 발행 월 50건</li><li>전화 CS·원격지원</li>", false)]
    [InlineData("<input placeholder=\"010-0000-0000\" /><label>원하시는 ERP 주소 *</label>", false)]
    [InlineData("<style>.a { width: 5원; }</style><p>사용자 5명</p>", false)]
    public void 가격_꼴을_가려낸다(string html, bool caught)
    {
        Assert.NotEqual("", ScreenWords.Plain(html).Trim());
        Assert.Equal(caught, PriceShapes(ScreenWords.Plain(html)).Length > 0);
    }

    /// <summary>고객 눈에 보이는 글만 — 태그 · 모양 글을 뗀다. 글 안에 끼는 태그는 붙이고 나머지 태그 자리는 줄바꿈으로 가른다.</summary>
    private static class ScreenWords
    {
        public static readonly string[] Inline = { "span", "b", "strong", "em", "i", "small", "a", "u", "sub", "sup", "mark" };
        public static readonly string[] SeenAttributes = { "placeholder", "title", "alt", "aria-label", "value" };

        public static string Plain(string html)
        {
            html = Regex.Replace(html, @"<!--.*?-->|<(style|script)\b.*?</\1>", "\n", RegexOptions.Singleline);
            var seen = Regex.Matches(html, $@"\s(?:{string.Join('|', SeenAttributes)})=""([^""]*)""").Select(m => m.Groups[1].Value);
            var text = OneLine(html);
            text = Regex.Replace(text, $@"</?(?:{string.Join('|', Inline)})(?=[\s/>])[^>]*>", "");
            text = Regex.Replace(text, "<[^>]+>", "\n");
            return WebUtility.HtmlDecode(string.Join('\n', seen.Select(OneLine).Prepend(text)));
        }

        public static string OneLine(string text) => Regex.Replace(text, @"\s+", " ");
    }

    // ── 가입 화면을 사실대로(DC-753 · DF-L-014 · 015 · 017 · 011 · 026) ───────────────
    // 하지 않은 일을 한 것처럼 말하는 글과, 고객에게 보일 글이 아닌 것.
    private static readonly string[] NotTrue =
    {
        "이메일 인증", "인증 메일", "인증이 완료", "결제가 완료", "결제", "가입 완료!", "모든 준비가 완료", "발송했습니다",
        "평균 2분", "백그라운드", "데모", "시뮬레이션", "{고객사ID}"
    };
    private const string Received = "가입 신청이 접수되었습니다";

    [Fact(DisplayName = "G-SPR-14 접수 화면 — 탭 이름 · 큰 글이 「접수되었습니다」이고 하지 않은 인증 · 데모 단추가 없다. 다음 주소에 요금제를 지어 붙이지 않는다")]
    public async Task 접수_화면은_사실만_말한다()
    {
        await using var page = await SignupHost.OpenAsync<VerifyPage>("/signup/verify?email=gate%40gate.invalid", "PRO");
        Assert.Empty(Found(page, NotTrue));
        Assert.Contains(Received, page.Heading());
        Assert.StartsWith(Received, page.TabTitle());
        Assert.Contains("gate@gate.invalid", page.Texts());
        Assert.Equal(new[] { "완료 →" }, page.ButtonTexts());

        await page.ClickAsync("완료 →");
        Assert.Equal(new[] { "signup/welcome" }, page.Moves);
        Assert.DoesNotContain("plan=", page.Address);
        Assert.Contains("email=gate%40gate.invalid", page.Address);
    }

    [Fact(DisplayName = "G-SPR-15 가입 뒤 화면 — 「신청 접수」만 ✓ 이고 두어도 늘지 않는다. 나머지는 본사 승인 뒤라고 말한다")]
    public async Task 가입_뒤_화면은_두어도_완료가_늘지_않는다()
    {
        await using var page = await SignupHost.OpenAsync<WelcomePage>("/signup/welcome?beta=phase1", "PRO");
        await AssertOnlyReceivedAsync();
        await Task.Delay(TimeSpan.FromSeconds(4));           // 옛 화면은 1초 뒤부터 1.5초마다 ✓ 를 하나씩 켰다
        await AssertOnlyReceivedAsync();

        await page.ClickAsync("다운로드 안내");               // 대조군: 다음으로 가는 길은 그대로
        Assert.Equal(new[] { "download" }, page.Moves);

        Task AssertOnlyReceivedAsync()
        {
            Assert.Empty(Found(page, NotTrue));
            Assert.Contains(Received, page.Heading());
            Assert.StartsWith(Received, page.TabTitle());
            Assert.Equal(1, Marks(page, "✓"));
            Assert.Equal(4, Marks(page, "본사 승인 뒤 진행"));
            Assert.Equal(1, Marks(page, "본사 승인 뒤 시리얼 키와 설치 안내를 이메일로 보내 드립니다"));
            return Task.CompletedTask;
        }
    }

    [Fact(DisplayName = "G-SPR-16 가입 뒤 화면 — 시리얼을 넘겨받았을 때만 시리얼 상자가 나온다")]
    public async Task 시리얼을_넘겨받았을_때만_상자가_나온다()
    {
        await using (var none = await SignupHost.OpenAsync<WelcomePage>("/signup/welcome", "PRO"))
            Assert.DoesNotContain("복사", none.ButtonTexts());

        await using var page = await SignupHost.OpenAsync<WelcomePage>("/signup/welcome?key=GATE-KEY", "PRO");
        Assert.Contains("GATE-KEY", page.Texts());
        Assert.Contains("복사", page.ButtonTexts());
        Assert.Empty(Found(page, NotTrue));
    }

    // 낱말로 찾으면 말만 바꾼 거짓 글이 지나간다(검증 V-1) — 두 화면은 보이는 글 전체를 원문과 견준다.
    //   화면 글을 고치면 여기도 같이 고친다. 그때 「지금 정말 일어난 일인가」를 다시 본다.
    private static string VerifyWords(string email) => $"""
        ✅
        가입 신청이 접수되었습니다
        {email}
        가입 신청이 접수되었습니다.
        본사에서 사업자등록증과 입력 정보를 검토한 뒤, 입력하신 이메일 주소로 시리얼 키를 즉시 발송해 드립니다. 보통 영업시간 내 1시간 이내 처리됩니다.
        완료 →
        안내
        본사 검토 후 입력하신 이메일 주소로 시리얼 키가 자동 발송됩니다.
        스팸함도 확인해 주세요. 1시간 이내 도착하지 않으면 고객센터로 문의 바랍니다.
        시리얼 키는 안전한 곳에 보관해 주세요. 재확인이 어렵습니다.
        """;

    private static string WelcomeWords(string serialBox) => $"""
        🎉
        가입 신청이 접수되었습니다
        본사 승인 뒤 시리얼 키와 설치 안내를 이메일로 보내 드립니다.
        ✓ 신청 접수
        2 ERP 주소 발급 본사 승인 뒤 진행
        3 통신연결 준비 본사 승인 뒤 진행
        4 시리얼 키 생성 본사 승인 뒤 진행
        5 안내 메일 발송 (시리얼 키 + 다운로드 안내) 본사 승인 뒤 진행
        {serialBox}
        다운로드 안내
        승인되면 이메일로 안내드립니다. 이 화면을 떠나셔도 됩니다.
        """;

    [Theory(DisplayName = "G-SPR-25 접수 · 가입 뒤 화면 — 보이는 글 전체와 탭 이름이 원문과 똑같다")]
    [InlineData("/signup/verify?email=gate%40gate.invalid", "gate@gate.invalid")]
    [InlineData("/signup/verify", "")]
    [InlineData("/signup/welcome?beta=phase1", "")]
    [InlineData("/signup/welcome?key=GATE-KEY", "📋 시리얼 키 (이 화면을 떠나면 다시 볼 수 없습니다)\nGATE-KEY\n복사")]
    public async Task 화면_글_전체가_원문과_같다(string entry, string given)
    {
        var verify = entry.StartsWith("/signup/verify", StringComparison.Ordinal);
        await using var page = verify
            ? await SignupHost.OpenAsync<VerifyPage>(entry, "PRO")
            : await SignupHost.OpenAsync<WelcomePage>(entry, "PRO");
        var expected = Lines(verify ? VerifyWords(given) : WelcomeWords(given));

        Assert.Equal(expected, Lines(page.ScreenText()));
        await Task.Delay(TimeSpan.FromSeconds(4));           // 두어도 글이 바뀌지 않는다
        Assert.Equal(expected, Lines(page.ScreenText()));
        Assert.Equal("가입 신청이 접수되었습니다 — 히트판 ERP", page.TabTitle());

        static string[] Lines(string text) => text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    }

    [Theory(DisplayName = "G-SPR-26 접수 화면 — 이메일 없이 열어도 「완료 →」가 멈추지 않고 다음 화면으로 간다. 빈 이메일은 주소에 붙이지 않는다")]
    [InlineData("/signup/verify")]
    [InlineData("/signup/verify?email=")]
    public async Task 이메일_없이도_다음으로_간다(string entry)
    {
        await using var page = await SignupHost.OpenAsync<VerifyPage>(entry, "PRO");
        await page.ClickAsync("완료 →");
        Assert.Equal(new[] { "signup/welcome" }, page.Moves);
        Assert.EndsWith("/signup/welcome?beta=phase1", page.Address);
    }

    [Fact(DisplayName = "G-SPR-17 가입 화면 — 없는 이메일 인증을 말하지 않고 단추는 「가입 신청하기」")]
    public async Task 가입_화면은_없는_인증을_말하지_않는다()
    {
        await using var page = await SignupHost.OpenAsync("/signup?plan=PRO", "PRO");
        Assert.Empty(Found(page, new[] { "이메일 인증", "인증 메일" }));
        Assert.Contains("가입 신청하기", page.Texts().Select(t => t.Trim()));
        Assert.Equal(1, Marks(page, "3분이면 신청 완료. 본사 검토를 거쳐 시리얼 키가 발급됩니다.")); // 3분에 끝나는 것은 가입이 아니라 신청이다(DF-L-017-⑺)
    }

    [Theory(DisplayName = "G-SPR-18 필수 세 칸을 모두 켜면 약관 경고가 없어진다 — 두 칸만 켜면 남는다")]
    [InlineData(false, false, "outsourcing")]                // 전문을 안 열고 제출 → 칸을 하나씩 켬
    [InlineData(false, true, "outsourcing")]                 // 전문을 안 열고 제출 → 약관 창에서 동의
    [InlineData(true, false, "service")]                     // 전문은 열고 동의 없이 제출. 어느 칸을 마지막에 켜도 같다
    [InlineData(true, false, "privacy")]
    [InlineData(true, false, "outsourcing")]
    [InlineData(true, true, "service")]
    public async Task 세_칸을_모두_켜면_약관_경고가_없어진다(bool opened, bool fromTermsWindow, string last)
    {
        await using var page = await SignupHost.OpenAsync("/signup?plan=PRO", "PRO");
        if (opened) foreach (var term in Terms) await page.OpenTermAsync(term);
        await page.SubmitAsync(filled: false);
        var warning = opened ? "필수 약관 3건에 모두 동의해주세요." : "필수 약관 3건의 전문(全文)을 모두 열어보신 후 동의해주세요.";
        Assert.Equal(new[] { warning }, page.Errors());

        foreach (var term in Terms.Where(t => t != last).Append(last))
        {
            Assert.Equal(new[] { warning }, page.Errors());  // 아직 다 켜지 않았다
            if (fromTermsWindow) await page.AgreeInTermsWindowAsync(term);
            else
            {
                if (!opened) await page.OpenTermAsync(term);
                await page.CheckTermAsync(term, true);
            }
        }
        Assert.Empty(page.Errors());
    }

    [Theory(DisplayName = "G-SPR-19 약관 칸을 만져도 다른 칸의 경고는 남는다")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task 다른_칸의_경고는_남는다(bool fromTermsWindow)
    {
        await using var page = await SignupHost.OpenAsync("/signup?plan=PRO", "PRO");
        await page.SubmitAsync(missing: "_bizUploaded");
        var other = page.Errors();
        Assert.Contains("사업자등록증", Assert.Single(other));

        if (fromTermsWindow) await page.AgreeInTermsWindowAsync("service");
        else
        {
            await page.CheckTermAsync("service", false);
            await page.CheckTermAsync("service", true);
        }
        Assert.Equal(other, page.Errors());
    }

    private static readonly string[] Terms = { "service", "privacy", "outsourcing" };

    [Theory(DisplayName = "G-SPR-20 맨 아래 띠는 어느 화면이든 하나다 — 첫 화면은 내용이 많은 쪽")]
    [InlineData("/", "lv2-footer")]
    [InlineData("/landing", "lv2-footer")]
    [InlineData("/?utm=gate#top", "lv2-footer")]
    [InlineData("/pricing", "landing-footer")]
    [InlineData("/signup?plan=PRO", "landing-footer")]
    [InlineData("/signup/verify", "landing-footer")]
    [InlineData("/landing/signup?plan=PRO", "landing-footer")] // 첫 화면 주소로 시작하지만 첫 화면이 아니다
    public async Task 맨_아래_띠는_하나다(string entry, string kept)
    {
        await using var page = await SignupHost.OpenAsync<HitPan.Landing.Components.Routes>(entry, "PRO");
        Assert.Empty(page.Moves);                            // 다른 화면으로 옮겨 갔으면 이 주소의 띠를 잰 것이 아니다
        Assert.Equal(1, Marks(page, "class=\"landing-header\"") + page.AttributeValues("class").Count(c => c == "landing-header")); // 틀까지 그려졌다
        Assert.Equal(new[] { kept }, page.Footers());
    }

    // ── 약관 칸 이름 = 열리는 글(DF-L-011-⑶ · DC-707) ───────────────
    [Fact(DisplayName = "G-SPR-21 가입 화면의 약관 칸 이름은 그 칸의 「전문 열기」가 여는 글의 제목과 같다")]
    public async Task 약관_칸_이름은_열리는_글의_제목이다()
    {
        await using var page = await SignupHost.OpenAsync("/signup?plan=PRO", "PRO");
        var rows = page.TermLinks();
        Assert.Equal(4, rows.Length);
        Assert.All(rows, r => Assert.Equal(TermName(TitleOf(r.Href)), TermName(r.Label)));
    }

    // ── 「전문 열기」로 연 창의 「동의」가 가입 화면에 닿는다(DF-L-011-⑷) ───────────────
    //   연결 속성이 noopener 여도, 아예 없어도 브라우저가 새 창의 연결을 끊는다. 글자만 보는 시험이라 브라우저로도 따로 잰다.
    [Fact(DisplayName = "G-SPR-27 「전문 열기」 네 줄은 가입 화면과 이어진 새 창으로 우리 약관 글만 연다")]
    public async Task 전문_열기는_가입_화면과_이어진_창을_연다()
    {
        await using var page = await SignupHost.OpenAsync("/signup?plan=PRO", "PRO");
        Assert.Equal(new[]
        {
            ("/legal/service.html?return=signup&next=privacy", "_blank", "opener"),
            ("/legal/privacy.html?return=signup&next=outsourcing", "_blank", "opener"),
            ("/legal/data-ownership.html?return=signup&next=marketing", "_blank", "opener"),
            ("/legal/marketing.html?return=signup", "_blank", "opener")
        }, page.TermWindows());
        Assert.Equal(4, page.AttributeValues("rel").Count(rel => rel.Split(' ').Contains("opener"))); // 약관 네 줄 밖에는 쓰지 않는다
    }

    [Theory(DisplayName = "G-SPR-28 이어진 창으로 여는 약관 글에는 다른 사이트로 나가는 길이 없다")]
    [InlineData("service.html")]
    [InlineData("privacy.html")]
    [InlineData("data-ownership.html")]
    [InlineData("marketing.html")]
    public void 약관_글에서_다른_사이트로_나가지_않는다(string file)
    {
        var html = LegalText(file);
        Assert.Contains("window.opener", html);              // 가입 화면에 알리는 글이 맞다
        Assert.DoesNotMatch(new Regex(@"<(a|form|iframe|script|link|meta)\b[^>]*\b(href|action|src|content)\s*=\s*[""'][^""']*//", RegexOptions.IgnoreCase), html);
        Assert.All(Pairs(html, "nextMap").Values, next => Assert.StartsWith("/legal/", next));
    }

    // ── 대리점 코드 경유 가입은 정식 이후(DF-L-009-⑷ · DC-345 · PL-009) ───────────────
    [Fact(DisplayName = "G-SPR-29 가입 경로는 본사 쪽 둘뿐이고 화면 어디에도 「대리점」이 없다")]
    public async Task 가입_화면에_대리점_길이_없다()
    {
        await using (var whole = await SignupHost.OpenAsync<HitPan.Landing.Components.Routes>("/signup?plan=PRO", "PRO"))
        {
            Assert.Empty(whole.Moves);
            Assert.Contains("가입 경로 *", whole.ScreenText());  // 대조군: 칸 자체는 그대로
            Assert.DoesNotContain("대리점", whole.ScreenText());
        }

        await using var page = await SignupHost.OpenAsync("/signup?plan=PRO", "PRO");
        Assert.Equal(new[]
        {
            ("", "선택해주세요"), ("hq_sales", "본사 직원 (영업)"), ("hq_marketing", "본사 마케팅 (검색·광고)")
        }, page.ChannelChoices());

        await page.ChooseChannelAsync("reseller");             // 고르기에 없는 값이 억지로 들어와도 코드 칸은 안 열린다
        Assert.DoesNotContain("대리점", page.ScreenText());
    }

    [Theory(DisplayName = "G-SPR-30 본사 쪽 가입 경로를 고르면 신청이 전과 같이 된다")]
    [InlineData("hq_sales", "HQ_SALES")]
    [InlineData("hq_marketing", "HQ_MKTG")]
    public async Task 본사_쪽_경로는_그대로_신청된다(string channel, string sent)
    {
        await using var page = await SignupHost.OpenAsync("/signup?plan=PRO", "PRO");
        await page.FillAsync();
        await page.ChooseChannelAsync(channel);
        await page.SubmitAsync(filled: false);
        Assert.Empty(page.Errors());
        Assert.Equal(new[] { sent }, page.SentChannels);
        Assert.Equal(new[] { Verify }, page.Moves);
    }

    [Theory(DisplayName = "G-SPR-22 약관 글 아래쪽 — 다음 약관 이름은 그 글의 제목이고, 방금 읽은 글을 다른 이름으로 부르지 않는다")]
    [InlineData("service.html", 3)]
    [InlineData("privacy.html", 3)]
    [InlineData("data-ownership.html", 3)]
    [InlineData("marketing.html", 0)]                        // 마지막 약관 — 다음이 없다
    public void 다음_약관_이름은_그_글의_제목이다(string file, int nexts)
    {
        var html = LegalText(file);
        var links = Pairs(html, "nextMap");
        Assert.Equal(nexts, links.Count);
        if (nexts > 0)
        {
            var names = Pairs(html, "nextLabel");
            Assert.All(links, l => Assert.Equal(TermName(TitleOf(l.Value)), TermName(names[l.Key])));
        }

        var read = Regex.Match(html, "위 ([^<]+?) 전문을 확인하셨습니다").Groups[1].Value;
        Assert.NotEqual("", read);
        var title = TermName(TitleOf(file));
        Assert.All(read.Split(' ').Except(new[] { "약관", "동의", "안내" }), word => Assert.Contains(word, title));
    }

    private static string TitleOf(string href) =>
        Regex.Match(LegalText(Path.GetFileName(href.Split('?')[0])), "<h1[^>]*>(.*?)</h1>", RegexOptions.Singleline).Groups[1].Value;

    /// <summary>약관 이름만 남긴다 — 띄어쓰기와 「[필수]」 · 「동의」 · 제품 이름은 견주지 않는다.</summary>
    private static string TermName(string text)
    {
        var name = Regex.Replace(text, @"\[필수\]|\[선택\]|\(선택\)|히트판 ERP|동의|\s", "");
        Assert.NotEqual("", name);
        return name;
    }

    private static Dictionary<string, string> Pairs(string html, string name) =>
        Regex.Matches(Regex.Match(html, $@"var {name} = \{{(.*?)\}}").Groups[1].Value, "([a-z]+):'([^']*)'")
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);

    private static string LegalText(string file)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "src", "HitPan.Landing", "wwwroot", "legal", file);
            if (File.Exists(path)) return File.ReadAllText(path);
        }
        throw new Xunit.Sdk.XunitException($"약관 글 {file} 을 못 찾았다 — 가입 화면의 링크가 없는 글을 가리킨다.");
    }

    private static int Marks(SignupHost page, string mark) =>
        page.Texts().Sum(t => t.Split(mark).Length - 1);

    private const string Unread = "요금제를 확인하지 못했습니다. 잠시 뒤 다시 눌러 주세요.";

    // ══════════════════════════════════════════════════════════════
    // 도구
    // ══════════════════════════════════════════════════════════════

    // BL0006 = 「그리기 안쪽 형은 판이 오르면 바뀔 수 있다」는 알림. 화면을 시험에서 그리려면 이 형을 써야 해서
    //   아래 두 클래스에서만 끈다. 제품 코드에는 쓰지 않는다.
#pragma warning disable BL0006
    private sealed class SignupHost : IAsyncDisposable
    {
        private readonly ServiceProvider _services;
        private readonly PageRenderer _renderer;
        private readonly FakeNavigation _nav;
        private readonly HeadOfficeStub _office;
        private readonly NoBrowser _browser;

        private SignupHost(ServiceProvider services, PageRenderer renderer, FakeNavigation nav, HeadOfficeStub office, NoBrowser browser)
        {
            _services = services;
            _renderer = renderer;
            _nav = nav;
            _office = office;
            _browser = browser;
        }

        /// <summary>옮겨 간 주소들(물음표 뒤는 뺀다).</summary>
        public string[] Moves => _nav.Moves.ToArray();
        /// <summary>지금 주소(물음표 뒤까지).</summary>
        public string Address => _nav.Uri;
        public string[] SentPlans => _office.SentPlans.ToArray();
        /// <summary>본사로 간 가입 경로 값.</summary>
        public string?[] SentChannels => _office.SentChannels.ToArray();
        public int PriceReads => _office.PriceReads;
        public int PriceReadsStopped => _office.PriceReadsStopped;
        /// <summary>고객에게 띄운 창의 글과, 그때까지 옮겨 간 횟수.</summary>
        public (string Text, int MovesBefore)[] Alerts => _browser.Alerts.ToArray();
        public string[] Errors() => _renderer.TextsInside("error");
        public TimeSpan ShippedReadLimit => (TimeSpan)typeof(SignupPage)
            .GetField("PlanReadLimit", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        public void SetReadLimit(TimeSpan limit) => Field(_renderer.Page, "_planReadLimit").SetValue(_renderer.Page, limit);

        /// <summary>느린 판에서도 흔들리지 않게 그 일이 보일 때까지 기다린다(길어야 10초). 안 보이면 뒤의 단언이 빨강을 낸다.</summary>
        public async Task WaitForAsync(Func<bool> seen)
        {
            for (var i = 0; i < 100 && !await _renderer.Dispatcher.InvokeAsync(seen); i++) await Task.Delay(100);
            await SettleAsync();
        }

        public static Task<SignupHost> OpenAsync(string entry, string sold, bool holdPrices = false, string? priceFailure = null, TimeSpan? readLimit = null) =>
            OpenAsync<SignupPage>(entry, sold, holdPrices, priceFailure, readLimit);

        public string[] AttributeValues(string name) => _renderer.AttributeValues(name);
        public (string Href, string Target, string Rel)[] TermWindows() => _renderer.TermWindows();
        public string[] Markups() => _renderer.Markups();
        public string[] Texts() => _renderer.Texts();
        public string[] Written() => _renderer.Written();
        public string[] ButtonTexts() => _renderer.ButtonHandlers().Keys.ToArray();
        public string[] RetryButtons() => _renderer.ButtonHandlers().Keys.Where(t => t.StartsWith("다시 ", StringComparison.Ordinal)).ToArray();
        public string Heading() => _renderer.Heading();
        public string TabTitle() => _renderer.TabTitle();
        public string[] Footers() => _renderer.Footers();
        /// <summary>고객 눈에 보이는 글 전체 — 태그를 떼고 화면 차례대로.</summary>
        public string ScreenText() => _renderer.ScreenText();

        /// <summary>「가입 경로」에서 고를 수 있는 것.</summary>
        public (string Value, string Label)[] ChannelChoices() => _renderer.Choices();

        public async Task ChooseChannelAsync(string value)
        {
            await _renderer.ChooseAsync(value);
            await SettleAsync();
        }

        /// <summary>신청에 필요한 칸을 채우기만 한다.</summary>
        public Task FillAsync() => _renderer.Dispatcher.InvokeAsync(() => FillForm(_renderer.Page));

        /// <summary>약관 줄마다의 칸 이름과 「전문 열기」 주소.</summary>
        public (string Label, string Href)[] TermLinks() => _renderer.TermLinks();

        /// <summary>그 약관 줄의 「전문 열기」를 누른다.</summary>
        public async Task OpenTermAsync(string term)
        {
            await _renderer.RaiseOnTermAsync(term, "a", "onclick", new Microsoft.AspNetCore.Components.Web.MouseEventArgs());
            await SettleAsync();
        }

        /// <summary>그 약관 줄의 동의 칸을 켜거나 끈다.</summary>
        public async Task CheckTermAsync(string term, bool on)
        {
            await _renderer.RaiseOnTermAsync(term, "input", "onchange", new ChangeEventArgs { Value = on });
            await SettleAsync();
        }

        /// <summary>새로 열린 약관 창에서 동의를 눌렀을 때 오는 신호.</summary>
        public async Task AgreeInTermsWindowAsync(string term)
        {
            await _renderer.Dispatcher.InvokeAsync(() => ((SignupPage)_renderer.Page).OnLegalAgree(term));
            await SettleAsync();
        }

        public void RestorePrices() => _office.PriceFailure = null;

        public async Task ClickAsync(string buttonText)
        {
            await _renderer.ClickAsync(buttonText);
            await SettleAsync();
        }

        public static async Task<SignupHost> OpenAsync<TPage>(string entry, string sold, bool holdPrices = false, string? priceFailure = null, TimeSpan? readLimit = null)
            where TPage : IComponent
        {
            var nav = new FakeNavigation(entry);
            var office = new HeadOfficeStub(sold.Split(',', StringSplitOptions.RemoveEmptyEntries), holdPrices) { PriceFailure = priceFailure };
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSupplyValueFromQueryProvider();
            services.AddSingleton<NavigationManager>(nav);
            var browser = new NoBrowser(nav);
            services.AddSingleton<IJSRuntime>(browser);
            services.AddSingleton<INavigationInterception>(browser);   // 주소 → 화면 연결(Routes)을 그릴 때만 쓰인다
            services.AddSingleton<IScrollToLocationHash>(browser);
            // 랜딩 Program.cs 와 같은 꼴 — 이름 붙인 연결 하나를 화면마다 새로 받아 쓴다.
            services.AddSingleton<IHttpClientFactory>(new OfficeClients(office));
            services.AddSingleton(sp => sp.GetRequiredService<IHttpClientFactory>().CreateClient("backoffice"));
            var provider = services.BuildServiceProvider();

            var host = new SignupHost(provider, new PageRenderer(provider), nav, office, browser);
            await host._renderer.ShowAsync<TPage>(() => { if (readLimit is { } limit) host.SetReadLimit(limit); });
            await host.SettleAsync();
            return host;
        }

        public async Task SubmitAsync(bool filled = true, string? missing = null)
        {
            if (filled) await _renderer.Dispatcher.InvokeAsync(() => FillForm(_renderer.Page));
            if (missing is not null) Field(_renderer.Page, missing).SetValue(_renderer.Page, false);
            await _renderer.RaiseAsync("onsubmit");
            await SettleAsync();
        }

        public async Task LeaveAsync(string url)
        {
            await _renderer.Dispatcher.InvokeAsync(() => _nav.NavigateTo(url));
            await SettleAsync();
        }

        public async Task ReleasePricesAsync()
        {
            _office.ReleasePrices();
            await SettleAsync();
        }

        // 화면이 뒤이어 하는 일(요금표를 다시 읽고 옮김)까지 끝나게 둔다 — 「끌려가지 않았다」를 재려면 기다려 봐야 한다.
        private async Task SettleAsync()
        {
            await Task.Delay(300);
            _renderer.ThrowIfFailed();
        }

        private static void FillForm(IComponent page)
        {
            var form = Get(page, "_form");
            foreach (var (name, value) in new (string, object)[]
            {
                ("Email", "gate@gate.invalid"), ("CompanyName", "gate"), ("RepresentativeName", "gate"),
                ("Phone", "0"), ("BizNo", "0"), ("DesiredDomain", "gate"), ("ReferralChannel", "hq_sales"),
                ("AgreeService", true), ("AgreePrivacy", true), ("AgreeOutsourcing", true)
            })
                SetProperty(form, name, value);

            var opened = Get(page, "_opened");
            foreach (var name in new[] { "Service", "Privacy", "Outsourcing" })
                SetProperty(opened, name, true);

            foreach (var name in new[] { "_bizUploaded", "_bizVerified", "_domainOk" })
                Field(page, name).SetValue(page, true);
        }

        private static FieldInfo Field(object target, string name) =>
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new Xunit.Sdk.XunitException($"가입 화면에 {name} 이 없다 — 화면이 바뀌었으면 이 시험도 고친다.");

        private static object Get(object target, string name) => Field(target, name).GetValue(target)!;

        private static void SetProperty(object target, string name, object value) =>
            (target.GetType().GetProperty(name)
             ?? throw new Xunit.Sdk.XunitException($"가입 양식에 {name} 칸이 없다 — 화면이 바뀌었으면 이 시험도 고친다."))
            .SetValue(target, value);

        public async ValueTask DisposeAsync()
        {
            _office.ReleasePrices();
            await _renderer.DisposeAsync();
            await _services.DisposeAsync();
        }
    }

    private sealed class PageRenderer : Renderer
    {
        private readonly ConcurrentQueue<Exception> _errors = new();
        private int _pageId;

        public PageRenderer(IServiceProvider services) : base(services, NullLoggerFactory.Instance) { }

        public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();
        public IComponent Page { get; private set; } = null!;

        // 요금표를 붙잡아 둔 판에서는 첫 그리기가 끝나지 않으므로 기다리지 않고 시작만 시킨다.
        public Task ShowAsync<T>(Action beforeFirstRender) where T : IComponent => Dispatcher.InvokeAsync(() =>
        {
            Page = InstantiateComponent(typeof(T));
            beforeFirstRender();
            _pageId = AssignRootComponentId(Page);
            _ = RenderRootComponentAsync(_pageId).ContinueWith(
                t => _errors.Enqueue(t.Exception!), TaskContinuationOptions.OnlyOnFaulted);
        });

        public Task RaiseAsync(string eventName) => Dispatcher.InvokeAsync(() =>
        {
            var handler = FindHandler(_pageId, eventName);
            Assert.True(handler != 0, $"화면에서 {eventName} 자리를 못 찾았다.");
            return DispatchEventAsync(handler, null, EventArgs.Empty);
        });

        private ulong FindHandler(int componentId, string eventName)
        {
            var frames = GetCurrentRenderTreeFrames(componentId);
            for (var i = 0; i < frames.Count; i++)
            {
                var frame = frames.Array[i];
                if (frame.FrameType == RenderTreeFrameType.Attribute && frame.AttributeName == eventName
                    && frame.AttributeEventHandlerId != 0)
                    return frame.AttributeEventHandlerId;
                if (frame.FrameType == RenderTreeFrameType.Component
                    && FindHandler(frame.ComponentId, eventName) is var inner and not 0)
                    return inner;
            }
            return 0;
        }

        // 화면 조각을 안쪽 것까지 이어 붙인다 — 가입 화면의 칸은 양식(EditForm) 안에 그려진다.
        private RenderTreeFrame[] AllFrames(int componentId)
        {
            var frames = GetCurrentRenderTreeFrames(componentId);
            var own = frames.Array.Take(frames.Count).ToArray();
            return own.Concat(own.Where(f => f.FrameType == RenderTreeFrameType.Component)
                .SelectMany(f => AllFrames(f.ComponentId))).ToArray();
        }

        /// <summary>눌리는 단추의 글 → 누르기 자리.</summary>
        public Dictionary<string, ulong> ButtonHandlers()
        {
            var frames = AllFrames(_pageId);
            var found = new Dictionary<string, ulong>(StringComparer.Ordinal);
            for (var i = 0; i < frames.Length; i++)
            {
                if (frames[i] is not { FrameType: RenderTreeFrameType.Element, ElementName: "button" } button) continue;
                var inside = frames.Skip(i).Take(button.ElementSubtreeLength).ToArray();
                var text = string.Concat(inside.Select(TextOf)).Trim();
                var click = inside.FirstOrDefault(f => f.FrameType == RenderTreeFrameType.Attribute && f.AttributeName == "onclick");
                if (click.AttributeEventHandlerId != 0) found[text] = click.AttributeEventHandlerId;
            }
            return found;
        }

        /// <summary>약관 한 줄(동의 칸 · 이름 · 「전문 열기」)의 자리에 신호를 보낸다.</summary>
        public Task RaiseOnTermAsync(string term, string element, string eventName, EventArgs args) => Dispatcher.InvokeAsync(() =>
        {
            var row = TermRows().Single(r => r.Id.Equals("agree" + term, StringComparison.OrdinalIgnoreCase)).Frames;
            var at = Array.FindIndex(row, f => f.FrameType == RenderTreeFrameType.Element && f.ElementName == element);
            var handler = row.Skip(at).Take(row[at].ElementSubtreeLength)
                .Single(f => f.FrameType == RenderTreeFrameType.Attribute && f.AttributeName == eventName).AttributeEventHandlerId;
            return DispatchEventAsync(handler, null, args);
        });

        public (string Label, string Href)[] TermLinks() => TermRows().Select(row =>
        {
            var at = Array.FindIndex(row.Frames, f => f.FrameType == RenderTreeFrameType.Element && f.ElementName == "label");
            var label = string.Concat(row.Frames.Skip(at).Take(row.Frames[at].ElementSubtreeLength).Select(TextOf));
            return (label, (string)row.Frames.Single(f => f.FrameType == RenderTreeFrameType.Attribute && f.AttributeName == "href").AttributeValue!);
        }).ToArray();

        // 가입 화면의 고르는 칸은 「가입 경로」 하나다. 둘이 되면 여기서 멈춘다.
        private RenderTreeFrame[] SelectFrames()
        {
            var frames = AllFrames(_pageId);
            var at = Assert.Single(Enumerable.Range(0, frames.Length),
                i => frames[i].FrameType == RenderTreeFrameType.Element && frames[i].ElementName == "select");
            return frames.Skip(at).Take(frames[at].ElementSubtreeLength).ToArray();
        }

        /// <summary>고르는 칸의 값과 글. 바뀌는 값이 없는 줄은 통째 글로 그려져 두 꼴을 다 본다.</summary>
        public (string Value, string Label)[] Choices()
        {
            var frames = SelectFrames();
            return frames.Select((f, i) => (f, i)).SelectMany(x => x.f switch
            {
                { FrameType: RenderTreeFrameType.Element, ElementName: "option" } => new[]
                {
                    (frames.Skip(x.i).Take(x.f.ElementSubtreeLength)
                        .FirstOrDefault(a => a.FrameType == RenderTreeFrameType.Attribute && a.AttributeName == "value").AttributeValue as string ?? "",
                     string.Concat(frames.Skip(x.i).Take(x.f.ElementSubtreeLength).Select(TextOf)).Trim())
                },
                { FrameType: RenderTreeFrameType.Markup } => Regex
                    .Matches(x.f.MarkupContent, "<option(?: value=\"([^\"]*)\")?[^>]*>(.*?)</option>", RegexOptions.Singleline)
                    .Select(m => (m.Groups[1].Value, WebUtility.HtmlDecode(m.Groups[2].Value).Trim())).ToArray(),
                _ => Array.Empty<(string, string)>()
            }).ToArray();
        }

        public Task ChooseAsync(string value) => Dispatcher.InvokeAsync(() => DispatchEventAsync(
            SelectFrames().Single(f => f.FrameType == RenderTreeFrameType.Attribute && f.AttributeName == "onchange").AttributeEventHandlerId,
            null, new ChangeEventArgs { Value = value }));

        /// <summary>「전문 열기」 네 줄의 주소 · 여는 자리 · 가입 화면과의 연결 속성.</summary>
        public (string Href, string Target, string Rel)[] TermWindows() => TermRows().Select(row =>
        {
            var at = Array.FindIndex(row.Frames, f => f.FrameType == RenderTreeFrameType.Element && f.ElementName == "a");
            var link = row.Frames.Skip(at).Take(row.Frames[at].ElementSubtreeLength).ToArray();
            return (Of("href"), Of("target"), Of("rel"));
            string Of(string name) => link.SingleOrDefault(f => f.FrameType == RenderTreeFrameType.Attribute && f.AttributeName == name).AttributeValue?.ToString() ?? "";
        }).ToArray();

        private IEnumerable<(string Id, RenderTreeFrame[] Frames)> TermRows()
        {
            var frames = AllFrames(_pageId);
            for (var i = 0; i + 1 < frames.Length; i++)
            {
                if (frames[i].FrameType != RenderTreeFrameType.Element || frames[i + 1].FrameType != RenderTreeFrameType.Attribute
                    || frames[i + 1].AttributeName != "class" || (frames[i + 1].AttributeValue as string) != "terms-row") continue;
                var row = frames.Skip(i).Take(frames[i].ElementSubtreeLength).ToArray();
                yield return ((string)row.First(f => f.FrameType == RenderTreeFrameType.Attribute && f.AttributeName == "id").AttributeValue!, row);
            }
        }

        /// <summary>화면의 큰 글(h1). 바뀌는 값이 없는 조각은 통째 글로 그려져 두 꼴을 다 본다.</summary>
        public string Heading()
        {
            var frames = AllFrames(_pageId);
            for (var i = 0; i < frames.Length; i++)
            {
                if (frames[i].FrameType == RenderTreeFrameType.Element && frames[i].ElementName == "h1")
                    return string.Concat(frames.Skip(i).Take(frames[i].ElementSubtreeLength).Select(TextOf));
                if (frames[i].FrameType == RenderTreeFrameType.Markup
                    && Regex.Match(frames[i].MarkupContent, "<h1[^>]*>(.*?)</h1>",
                        RegexOptions.Singleline) is { Success: true } hit)
                    return hit.Groups[1].Value;
            }
            return "";
        }

        /// <summary>브라우저 탭에 보이는 이름 — 화면 본문이 아니라 따로 넘겨지는 조각이라 직접 펼쳐 읽는다.</summary>
        public string TabTitle()
        {
            var frames = AllFrames(_pageId);
            var at = Array.FindIndex(frames, f => f.FrameType == RenderTreeFrameType.Component
                && f.ComponentType == typeof(Microsoft.AspNetCore.Components.Web.PageTitle));
            var title = (RenderFragment)frames.Skip(at).First(f => f.FrameType == RenderTreeFrameType.Attribute
                && f.AttributeName == "ChildContent").AttributeValue!;
            using var builder = new RenderTreeBuilder();
            title(builder);
            var inside = builder.GetFrames();
            return string.Concat(inside.Array.Take(inside.Count).Select(TextOf));
        }

        /// <summary>그려진 맨 아래 띠들의 이름(class).</summary>
        public string[] Footers()
        {
            var frames = AllFrames(_pageId);
            return frames.Select((f, i) => (f, i)).SelectMany(x => x.f switch
            {
                { FrameType: RenderTreeFrameType.Element, ElementName: "footer" } => new[] { frames[x.i + 1].AttributeValue?.ToString() ?? "" },
                { FrameType: RenderTreeFrameType.Markup } => Regex
                    .Matches(x.f.MarkupContent, "<footer class=\"([^\"]*)\"").Select(m => m.Groups[1].Value).ToArray(),
                _ => Array.Empty<string>()
            }).ToArray();
        }

        public string ScreenText()
        {
            var text = new StringBuilder();
            ReadScreen(_pageId, text);
            return Regex.Replace(text.ToString(), " *\n[ \n]*", "\n");
        }

        // 안쪽 조각은 제자리에서 이어 읽는다 — 뒤로 몰면 금액과 「원」이 떨어져 못 찾는다.
        private void ReadScreen(int componentId, StringBuilder text)
        {
            var frames = GetCurrentRenderTreeFrames(componentId);
            for (var i = 0; i < frames.Count; i++)
            {
                var frame = frames.Array[i];
                switch (frame.FrameType)
                {
                    case RenderTreeFrameType.Component:
                        ReadScreen(frame.ComponentId, text);
                        i += frame.ComponentSubtreeLength - 1;   // 넘긴 값은 그려진 글이 아니다
                        break;
                    case RenderTreeFrameType.Element when frame.ElementName is "style" or "script":
                        i += frame.ElementSubtreeLength - 1;
                        break;
                    case RenderTreeFrameType.Element when !ScreenWords.Inline.Contains(frame.ElementName):
                        text.Append('\n');
                        break;
                    case RenderTreeFrameType.Attribute when ScreenWords.SeenAttributes.Contains(frame.AttributeName):
                        text.Append('\n').Append(ScreenWords.OneLine(frame.AttributeValue?.ToString() ?? "")).Append('\n');
                        break;
                    case RenderTreeFrameType.Text:
                        text.Append(ScreenWords.OneLine(frame.TextContent));
                        break;
                    case RenderTreeFrameType.Markup:
                        text.Append(ScreenWords.Plain(frame.MarkupContent));
                        break;
                }
            }
        }

        public Task ClickAsync(string buttonText) => Dispatcher.InvokeAsync(() =>
            DispatchEventAsync(ButtonHandlers()[buttonText], null, new Microsoft.AspNetCore.Components.Web.MouseEventArgs()));

        public string[] Texts() => AllFrames(_pageId).Select(TextOf).Where(t => t.Length > 0).ToArray();

        /// <summary>그려진 글과, 안쪽 조각에 넘긴 글(글 목록 포함)까지 모두.</summary>
        public string[] Written() => Texts().Concat(AllFrames(_pageId)
            .Where(f => f.FrameType == RenderTreeFrameType.Attribute)
            .SelectMany(f => f.AttributeValue switch
            {
                string text => new[] { text },
                IEnumerable<string> list => list.ToArray(),
                _ => Array.Empty<string>()
            })).ToArray();

        /// <summary>그 이름(class)을 단 칸마다 안에 적힌 글.</summary>
        public string[] TextsInside(string cssClass)
        {
            var frames = AllFrames(_pageId);
            return frames.Select((f, i) => (f, i))
                .Where(x => x.f.FrameType == RenderTreeFrameType.Element)
                .Select(x => frames.Skip(x.i).Take(x.f.ElementSubtreeLength).ToArray())
                .Where(inside => inside.Length > 1 && inside[1].FrameType == RenderTreeFrameType.Attribute
                    && inside[1].AttributeName == "class" && (inside[1].AttributeValue as string) == cssClass)
                .Select(inside => string.Concat(inside.Select(TextOf)).Trim()).ToArray();
        }

        private static string TextOf(RenderTreeFrame frame) => frame.FrameType switch
        {
            RenderTreeFrameType.Text => frame.TextContent,
            RenderTreeFrameType.Markup => frame.MarkupContent,
            _ => ""
        };

        public string[] AttributeValues(string name)
        {
            return AllFrames(_pageId)
                .Where(f => f.FrameType == RenderTreeFrameType.Attribute && f.AttributeName == name)
                .Select(f => f.AttributeValue?.ToString() ?? "").ToArray();
        }

        // 바뀌는 값이 없는 조각은 통째 글로 그려진다 — 준비중 단추가 그렇다.
        public string[] Markups()
        {
            var frames = GetCurrentRenderTreeFrames(_pageId);
            return frames.Array.Take(frames.Count)
                .Where(f => f.FrameType == RenderTreeFrameType.Markup).Select(f => f.MarkupContent).ToArray();
        }

        public void ThrowIfFailed()
        {
            if (_errors.TryPeek(out var ex)) throw new Xunit.Sdk.XunitException($"화면이 오류로 멈췄다: {ex}");
        }

        protected override void HandleException(Exception exception) => _errors.Enqueue(exception);
        protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;

        protected override IComponent ResolveComponentForRenderMode(
            Type componentType, int? parentComponentId, IComponentActivator componentActivator, IComponentRenderMode renderMode) =>
            componentActivator.CreateInstance(componentType);
    }
#pragma warning restore BL0006

    private sealed class FakeNavigation : NavigationManager
    {
        private readonly ConcurrentQueue<string> _moves = new();
        public IEnumerable<string> Moves => _moves;

        public FakeNavigation(string entry) => Initialize("http://landing.invalid/", "http://landing.invalid" + entry);

        protected override void NavigateToCore(string uri, NavigationOptions options)
        {
            Uri = ToAbsoluteUri(uri).ToString();
            _moves.Enqueue(ToBaseRelativePath(Uri).Split('?', '#')[0]);
            // 고침이 빠지면 화면이 같은 이동을 끝없이 되풀이한다(실제로는 새 화면이 와야 멈춘다) — 시험이 멈추게 다섯 번까지만 알린다.
            if (_moves.Count < 5) NotifyLocationChanged(isInterceptedLink: false);
        }
    }

    private sealed class NoBrowser(FakeNavigation nav) : IJSRuntime, INavigationInterception, IScrollToLocationHash
    {
        public Task EnableNavigationInterceptionAsync() => Task.CompletedTask;
        public Task RefreshScrollPositionForHash(string locationAbsolute) => Task.CompletedTask;

        public ConcurrentQueue<(string, int)> Alerts { get; } = new();

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            if (identifier == "alert") Alerts.Enqueue(((string)args![0]!, nav.Moves.Count()));
            return default;
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => default;
    }

    private sealed class OfficeClients(HeadOfficeStub office) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            Assert.Equal("backoffice", name);
            return new HttpClient(office, disposeHandler: false) { BaseAddress = new Uri("http://office.invalid/") };
        }
    }

    /// <summary>본사 대역 — 공개 요금표와 가입 접수 둘만 답한다. 받은 요금제 코드를 적어 둔다.</summary>
    private sealed class HeadOfficeStub : HttpMessageHandler
    {
        private readonly string _prices;
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _priceReads;
        private int _priceReadsStopped;
        public ConcurrentQueue<string> SentPlans { get; } = new();
        public ConcurrentQueue<string?> SentChannels { get; } = new();
        public int PriceReads => Volatile.Read(ref _priceReads);
        /// <summary>답을 못 받고 부른 쪽이 끊은 요금표 요청.</summary>
        public int PriceReadsStopped => Volatile.Read(ref _priceReadsStopped);
        /// <summary>요금표를 못 읽는 판(null = 정상).</summary>
        public string? PriceFailure { get; set; }

        public HeadOfficeStub(string[] sold, bool holdPrices)
        {
            _prices = JsonSerializer.Serialize(new
            {
                success = true,
                data = sold.Select((id, i) => new { planId = id, planName = "이름-" + id, monthlyPrice = 987654, displayOrder = i })
            });
            if (!holdPrices) _gate.SetResult();
        }

        public void ReleasePrices() => _gate.TrySetResult();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            switch (request.RequestUri!.AbsolutePath)
            {
                case "/api/landing/pricing/public":
                    Interlocked.Increment(ref _priceReads);
                    try
                    {
                        await _gate.Task.WaitAsync(ct);
                    }
                    catch (OperationCanceledException)
                    {
                        Interlocked.Increment(ref _priceReadsStopped);
                        throw;
                    }
                    return PriceFailure switch
                    {
                        null => Json(_prices),
                        "오류" => new HttpResponseMessage(HttpStatusCode.InternalServerError),
                        "깨진 글" => Json("<html>"),
                        "실패 답" => Json("{\"success\":false}"),
                        _ => throw new ArgumentOutOfRangeException(nameof(request), PriceFailure, null)
                    };
                case "/api/landing/signup":
                    using (var doc = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct)))
                    {
                        SentPlans.Enqueue(doc.RootElement.GetProperty("planType").GetString()!);
                        SentChannels.Enqueue(doc.RootElement.GetProperty("resellerCode").GetString());
                    }
                    return Json("{\"success\":true}");
                default:
                    return new HttpResponseMessage(HttpStatusCode.NotFound);
            }
        }

        private static HttpResponseMessage Json(string body) =>
            new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
