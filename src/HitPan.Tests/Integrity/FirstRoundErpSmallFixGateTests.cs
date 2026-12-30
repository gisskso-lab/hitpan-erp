using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using HitPan.Application.DTOs.Sales;
using HitPan.Web.Models;
using HitPan.Web.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;
using UserService = HitPan.Application.Services.UserService;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261225 첫 바퀴 작은 고침(ERP 돈 · 저장) — <c>DF-E-229-⑷</c> · <c>DF-E-003-⑵</c> · <c>DF-E-200-⑵</c>.
/// </summary>
/// <remarks>
/// 화면이 쓰는 서비스를 <b>그대로 불러</b> 가짜 응답으로 잰다(DB 0 · 바깥 통신 0).
/// 화면 배선은 그려 보는 도구가 없어 소스 글자로 본다 — 이름에 「글자」라고 적었다. 그 몫은 재실측이 잰다.
/// </remarks>
public sealed class FirstRoundErpSmallFixGateTests
{
    private const string Forbidden = "이 기능에 접근할 권한이 없습니다. 관리자에게 문의하세요.";
    private const string NotSaved = "저장하지 못했습니다. 인터넷 연결을 확인한 뒤 다시 시도해 주세요.";
    private const string Unknown = "저장되었는지 확인하지 못했습니다. 목록을 먼저 본 뒤 없을 때만 다시 저장해 주세요.";
    private const string Unreachable = "서버에 연결하지 못했습니다. 잠시 뒤 다시 시도해 주세요.";

    // ── 수금 · 지급 조회 (DF-E-229-⑷) ──

    /// <summary>네 조회를 이름으로 부른다. 돌려주는 값 = (받았나, 건수).</summary>
    private static async Task<(bool Ok, int Count)> LoadAsync(string which, CollectionPaymentService svc, CancellationToken ct = default)
    {
        switch (which)
        {
            case "미수금":
                var r = await svc.LoadReceivablesAsync(ct);
                return (r.Ok, r.Data.Summary.Count);
            case "미지급금":
                var p = await svc.LoadPayablesAsync(ct);
                return (p.Ok, p.Data.Summary.Count);
            case "수금 이력":
                var c = await svc.LoadCollectionsPagedAsync(1, 50, ct: ct);
                return (c.Ok, c.Data.Items.Count);
            case "지급 이력":
                var h = await svc.LoadPaymentsAsync(ct: ct);
                return (h.Ok, h.Data.Count);
            default:
                throw new ArgumentOutOfRangeException(nameof(which), which, "모르는 조회");
        }
    }

    public static IEnumerable<object[]> 못받는_꼴() =>
        from which in new[] { "미수금", "미지급금", "수금 이력", "지급 이력" }
        from how in new[] { "403", "500", "끊김", "시간초과", "화면글" }
        select new object[] { which, how };

    [Theory]
    [MemberData(nameof(못받는_꼴))]
    public async Task 수금지급_못받으면_실패로_알리고_기록을_남긴다(string which, string how)
    {
        var log = new ListLogger<CollectionPaymentService>();
        var svc = new CollectionPaymentService(Client(how switch
        {
            "403" => _ => Respond(HttpStatusCode.Forbidden, ""),
            "500" => _ => Respond(HttpStatusCode.InternalServerError, "{\"error\":\"서버 오류가 발생했습니다.\"}"),
            "끊김" => _ => throw new HttpRequestException("TypeError: Failed to fetch"),
            "시간초과" => _ => throw new TaskCanceledException("timeout"),
            // 주소를 못 찾으면 서버가 화면 첫 장(HTML)을 200 으로 준다 — 이것도 0건이 아니다.
            _ => _ => Respond(HttpStatusCode.OK, "<!DOCTYPE html><html></html>", "text/html")
        }), log);

        var (ok, count) = await LoadAsync(which, svc);

        Assert.False(ok, $"{which}: {how} 인데 받았다고 답했다 — 화면이 「없음」으로 그린다.");
        Assert.Equal(0, count);
        Assert.Contains(log.Lines, l => l.Level == LogLevel.Warning);
    }

    [Theory]
    [InlineData("미수금", "{\"summary\":[],\"documents\":[],\"legacyBalances\":[]}")]
    [InlineData("미지급금", "{\"summary\":[],\"documents\":[],\"legacyBalances\":[]}")]
    [InlineData("수금 이력", "{\"page\":1,\"pageSize\":50,\"totalCount\":0,\"totalPages\":0,\"items\":[]}")]
    [InlineData("지급 이력", "[]")]
    public async Task 수금지급_진짜_0건은_성공이다(string which, string body)
    {
        var log = new ListLogger<CollectionPaymentService>();
        var (ok, count) = await LoadAsync(which, new CollectionPaymentService(Client(_ => Respond(HttpStatusCode.OK, body)), log));

        Assert.True(ok, $"{which}: 빈 목록을 실패로 답했다 — 진짜 0건인 회사가 「불러오지 못했습니다」를 본다.");
        Assert.Equal(0, count);
        Assert.Empty(log.Lines);
    }

    [Fact]
    public async Task 수금지급_받은_금액은_그대로_온다()
    {
        const string body = "{\"summary\":[{\"partnerId\":\"P1\",\"partnerName\":\"가나상사\",\"outstanding\":1234567.89}]}";
        var loaded = await new CollectionPaymentService(
            Client(_ => Respond(HttpStatusCode.OK, body)), NullLogger<CollectionPaymentService>.Instance).LoadReceivablesAsync();

        Assert.True(loaded.Ok);
        Assert.Equal(1234567.89m, Assert.Single(loaded.Data.Summary).Outstanding);
    }

    [Fact]
    public async Task 화면이_스스로_그만둔_조회는_장애로_기록하지_않는다()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var log = new ListLogger<CollectionPaymentService>();
        var (ok, _) = await LoadAsync("수금 이력", new CollectionPaymentService(
            Client(_ => throw new TaskCanceledException("cancelled")), log), cts.Token);

        Assert.False(ok);
        Assert.DoesNotContain(log.Lines, l => l.Level >= LogLevel.Warning);
    }

    // ── 수금 · 지급 등록의 응답 끊김 (CTO 조건) ──

    private const string MoneyUnknown = "처리되었는지 확인하지 못했습니다. 이력을 먼저 본 뒤 없을 때만 다시 등록해 주세요.";
    private const string MoneyNotDone = "처리하지 못했습니다. 인터넷 연결을 확인한 뒤 다시 시도해 주세요.";

    private static Task<SaveResultModel> MoneyAsync(string which, HttpClient http)
    {
        var svc = new CollectionPaymentService(http, NullLogger<CollectionPaymentService>.Instance);
        return which switch
        {
            "수금 등록" => svc.CreateCollectionWithMessageAsync(new CreateCollectionModel()),
            "지급 등록" => svc.CreatePaymentWithMessageAsync(new CreatePaymentModel()),
            "수금 삭제" => svc.DeleteCollectionWithMessageAsync("C1"),
            "지급 삭제" => svc.DeletePaymentWithMessageAsync("P1"),
            _ => throw new ArgumentOutOfRangeException(nameof(which), which, "모르는 길")
        };
    }

    [Theory]
    [InlineData("수금 등록", MoneyUnknown)]
    [InlineData("지급 등록", MoneyUnknown)]
    [InlineData("수금 삭제", MoneyNotDone)]
    [InlineData("지급 삭제", MoneyNotDone)]
    public async Task 수금지급_답을_못받으면_등록은_단정하지_않는다(string which, string expected)
    {
        foreach (var answer in new Func<HttpRequestMessage, HttpResponseMessage>[]
                 {
                     _ => throw new HttpRequestException("TypeError: Failed to fetch"),
                     _ => throw new TaskCanceledException("timeout"),
                     _ => Respond((HttpStatusCode)504, "<html></html>", "text/html"),
                     _ => Respond((HttpStatusCode)524, "error code: 524", "text/plain"),
                     _ => Respond((HttpStatusCode)502, "<html>Bad gateway</html>", "text/html"),
                     _ => Respond((HttpStatusCode)520, "error code: 520", "text/plain")
                 })
        {
            var arrived = 0;
            var result = await MoneyAsync(which, Client(r => { arrived++; return answer(r); }));
            Assert.Equal(1, arrived);
            Assert.False(result.Ok);
            Assert.Equal(expected, result.ErrorMessage);
        }

        // 서버가 답한 거절은 종전대로 그 문장이고, 되면 성공이다.
        var refused = await MoneyAsync(which, Client(_ => Respond(HttpStatusCode.BadRequest, "{\"error\":\"마감된 달입니다.\"}")));
        Assert.Equal("마감된 달입니다.", refused.ErrorMessage);
        Assert.True((await MoneyAsync(which, Client(_ => Respond(HttpStatusCode.OK, "{}")))).Ok);
    }

    [Theory]
    [InlineData("수금 등록")]
    [InlineData("지급 등록")]
    [InlineData("수금 삭제")]
    [InlineData("지급 삭제")]
    public async Task 수금지급_서버에_못닿은_답은_종전_글이고_영문_이름표는_안_보인다(string which)
    {
        foreach (var status in new[] { 521, 522, 523, 530 })
            Assert.Equal(MoneyNotDone, (await MoneyAsync(which,
                Client(_ => Respond((HttpStatusCode)status, "error code: " + status, "text/plain")))).ErrorMessage);

        Assert.Equal("약관 동의가 필요합니다. 약관에 동의한 뒤 다시 시도해 주세요.", (await MoneyAsync(which,
            Client(_ => Respond(HttpStatusCode.Forbidden, "{\"error\":\"forbidden_terms_consent\",\"required_version\":\"v1\",\"redirect\":\"/terms\"}")))).ErrorMessage);
        Assert.Equal(Forbidden, (await MoneyAsync(which, Client(_ => Respond(HttpStatusCode.Forbidden, "")))).ErrorMessage);
        Assert.Equal("요청을 처리하지 못했습니다. (400)", (await MoneyAsync(which,
            Client(_ => Respond(HttpStatusCode.BadRequest, "{\"error\":\"some_code\"}")))).ErrorMessage);
    }

    /// <summary>등록이 돌려준 글을 그대로 일괄 알림에 넣어, 됐는지 모르는 상태가 「확인 필요」로 세지나 본다.</summary>
    [Theory]
    [InlineData("수금 등록")]
    [InlineData("지급 등록")]
    public async Task 일괄등록은_서버에_닿았을수있는_상태를_확인필요로_센다(string which)
    {
        var notDone = new List<(string DocNo, string? Error)>();
        foreach (var status in new[] { 502, 504, 520, 524, 521 })
            notDone.Add(("명-" + status, (await MoneyAsync(which,
                Client(_ => Respond((HttpStatusCode)status, "<html></html>", "text/html")))).ErrorMessage));

        Assert.Equal("0건 성공, 1건 실패, 4건 확인 필요. 명-521: " + MoneyNotDone + " 명-502, 명-504, 명-520, 명-524: " + MoneyUnknown,
            CollectionPaymentService.BulkNotice(0, notDone));
    }

    [Fact]
    public void 일괄등록_알림은_모르는_건을_실패로_세지_않고_번호를_모두_적는다()
    {
        Assert.Equal("2건 성공, 1건 실패. 명-1: 마감된 달입니다.",
            CollectionPaymentService.BulkNotice(2, new[] { ("명-1", (string?)"마감된 달입니다.") }));
        Assert.Equal("1건 성공, 1건 실패, 2건 확인 필요. 명-1: 마감된 달입니다. 명-2, 명-3: " + MoneyUnknown,
            CollectionPaymentService.BulkNotice(1, new[] { ("명-1", (string?)"마감된 달입니다."), ("명-2", MoneyUnknown), ("명-3", MoneyUnknown) }));

        // 글자 — 두 화면의 일괄 등록이 이 알림을 쓰나.
        foreach (var file in new[] { "CollectionPage.razor", "PaymentPage.razor" })
            Assert.Contains("CollectionPaymentService.BulkNotice(success, notDone)",
                TestSource.Read("src", "HitPan.Web", "Pages", "Finance", file), StringComparison.Ordinal);
    }

    /// <summary>글자 — 화면이 「받았나」를 보고 그리는가. 동작은 재실측 몫.</summary>
    [Theory]
    [InlineData("CollectionPage.razor", "!_receivablesOk", "미수금 없음", "수금 이력 없음", "LoadReceivablesAsync")]
    [InlineData("PaymentPage.razor", "!_payablesOk", "미지급금 없음", "지급 이력 없음", "LoadPayablesAsync")]
    public void 글자_화면은_못받음을_없음으로_그리지_않는다(string file, string flag, string none, string noHistory, string load)
    {
        var src = TestSource.Read("src", "HitPan.Web", "Pages", "Finance", file).Replace("\r\n", "\n");

        Assert.Matches(FailedThenNone(flag, none), src);
        Assert.Matches(FailedThenNone("_historyFailed", noHistory), src);
        Assert.Equal(2, Regex.Matches(src, "OnAction=\"ReloadAsync\"").Count);
        Assert.Equal(3, Regex.Matches(src, @": ""—""\)""").Count);
        Assert.Contains($"CollSvc.{load}()", src, StringComparison.Ordinal);

        foreach (var method in new[] { "ExportExcelAsync()", "PrintAsync()" })
            Assert.Matches(Regex.Escape($"private async Task {method}") + @"\s*\{\s*if \(BlockExportWhenNotLoaded\(\)\) return;", src);
    }

    private static string FailedThenNone(string flag, string title) =>
        @"@if \(" + Regex.Escape(flag) + @"\)\s*\{\s*<EmptyState[^>]*LoadFailedTitle[^>]*/>\s*\}\s*else\s*\{\s*<EmptyState[^>]*Title=""" + title + "\"";

    // ── 랜덤생성 (DF-E-003-⑵) ──

    [Fact]
    public void 랜덤생성_만번_모두_서버_규칙을_지난다()
    {
        // 규칙을 여기 옮겨 적지 않는다 — 서버가 쓰는 그 함수를 부른다.
        var rule = typeof(UserService).GetMethod("ValidatePassword", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(rule);
        var validate = rule!.CreateDelegate<Action<string>>();
        Assert.Throws<InvalidOperationException>(() => validate("abcdefgh2345"));   // 규칙이 살아 있나

        var rejected = 0;
        for (var i = 0; i < 10_000; i++)
        {
            try { validate(AccountTempPassword.New()); }
            catch (InvalidOperationException) { rejected++; }
        }

        Assert.True(rejected == 0, $"10,000개 가운데 {rejected}개를 서버가 거절한다.");
    }

    [Fact]
    public void 랜덤생성_글자모음과_길이는_그대로이고_자리는_섞인다()
    {
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789!@#$";
        var seen = new HashSet<char>();
        var kindsAt = Enumerable.Range(0, 12).Select(_ => new HashSet<int>()).ToArray();

        for (var i = 0; i < 10_000; i++)
        {
            var pw = AccountTempPassword.New();
            Assert.Equal(12, pw.Length);
            for (var at = 0; at < pw.Length; at++)
            {
                seen.Add(pw[at]);
                kindsAt[at].Add(char.IsUpper(pw[at]) ? 0 : char.IsLower(pw[at]) ? 1 : char.IsDigit(pw[at]) ? 2 : 3);
            }
        }

        Assert.Equal(chars.OrderBy(c => c), seen.OrderBy(c => c));
        Assert.All(kindsAt, k => Assert.Equal(4, k.Count));
    }

    // ── 저장이 막혔을 때 글 (DF-E-200-⑵) ──

    [Fact]
    public void 실패글_본문없는_403은_권한글_나머지는_종전대로()
    {
        Assert.Equal(Forbidden, ApiErrorText.Extract("", 403));
        Assert.Equal(Forbidden, ApiErrorText.Extract(null, 403));
        Assert.Equal(Forbidden, ApiErrorText.Extract("{}", 403));                 // 결함 97 — 본문은 있는데 읽을 까닭이 없음
        Assert.Equal(Forbidden, ApiErrorText.Extract("{\"error\":403}", 403));
        Assert.Equal("인증된 기기가 아닙니다.", ApiErrorText.Extract("{\"error\":\"x\",\"message\":\"인증된 기기가 아닙니다.\"}", 403));
        Assert.Equal("서버 오류 (500)", ApiErrorText.Extract("", 500));
        Assert.Equal("알 수 없는 오류", ApiErrorText.Extract("", null));
    }

    /// <summary>
    /// 서버가 실제로 쓰는 요청 형 · 기본 검사 · 응답 만들기를 그대로 돌려 본문을 얻는다(손으로 지은 본문이 아니다).
    /// </summary>
    private static string ServerValidationBody(object request)
    {
        using var sp = new ServiceCollection().AddLogging().AddControllers().Services.BuildServiceProvider();
        var ctx = new ActionContext(new DefaultHttpContext { RequestServices = sp }, new RouteData(), new ActionDescriptor());
        sp.GetRequiredService<IObjectModelValidator>().Validate(ctx, null, "", request);
        Assert.False(ctx.ModelState.IsValid, "검사에 걸려야 할 요청이 그냥 지나갔다 — 시험이 헛돈다.");

        var result = Assert.IsAssignableFrom<ObjectResult>(
            sp.GetRequiredService<IOptions<ApiBehaviorOptions>>().Value.InvalidModelStateResponseFactory(ctx));
        return JsonSerializer.Serialize(result.Value, result.Value!.GetType(),
            sp.GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions);
    }

    [Fact]
    public void 실패글_서버_기본검사는_어느_칸인지_한글로()
    {
        var line = new CreateSalesOrderItemRequest { ItemId = "I1", OrderedQty = 1 };

        var noPartner = ServerValidationBody(new CreateQuotationRequest { Items = { new QuotationItemDto { ItemId = "I1", Qty = 1 } } });
        Assert.Contains("One or more validation errors occurred.", noPartner, StringComparison.Ordinal);   // 영어 본문이 맞나
        Assert.Equal("거래처 칸을 확인해 주세요.", ApiErrorText.Extract(noPartner, 400));

        Assert.Equal("품목 · 거래처 칸을 확인해 주세요.",
            ApiErrorText.Extract(ServerValidationBody(new CreateSalesOrderRequest()), 400));
        Assert.Equal("2번째 줄 품목 칸을 확인해 주세요. 2번째 줄 수량은 0보다 커야 합니다.",
            ApiErrorText.Extract(ServerValidationBody(new CreateSalesOrderRequest
            {
                PartnerId = "P1",
                Items = { line, new CreateSalesOrderItemRequest() }
            }), 400));
        Assert.Equal("할인금액은 음수일 수 없습니다.",
            ApiErrorText.Extract(ServerValidationBody(new UpdateDeliveryDto { DiscountAmount = -1 }), 400));
    }

    [Theory]
    [InlineData("{\"$.quoteDate\":[\"The JSON value could not be converted to System.DateTime.\"],\"request\":[\"The request field is required.\"]}", "일자 칸을 확인해 주세요.")]
    [InlineData("{\"$.items[0].qty\":[\"The JSON value could not be converted.\"]}", "1번째 줄 수량 칸을 확인해 주세요.")]
    [InlineData("{\"SomethingNew\":[\"The SomethingNew field is required.\"]}", "빠진 칸이 없는지 확인해 주세요.")]
    [InlineData("{}", "빠진 칸이 없는지 확인해 주세요.")]
    [InlineData("{\"A.PartnerId\":[\"x\"],\"Qty\":[\"x\"],\"UnitPrice\":[\"x\"],\"Memo\":[\"x\"]}", "거래처 · 수량 · 단가 칸 등을 확인해 주세요.")]
    public void 실패글_기본검사_본문의_다른_꼴(string errors, string expected) =>
        Assert.Equal(expected, ApiErrorText.Extract(
            "{\"title\":\"One or more validation errors occurred.\",\"status\":400,\"errors\":" + errors + "}", 400));

    [Fact]
    public void 실패글_약관_거절은_한글이고_서버가_적은_문장은_그대로()
    {
        // 서버가 보내는 이름표를 소스에서 확인한다 — 서버가 이름을 바꾸면 여기서 드러난다.
        Assert.Contains("forbidden_terms_consent",
            TestSource.Read("src", "HitPan.API", "Middleware", "TermsConsentMiddleware.cs"), StringComparison.Ordinal);
        Assert.Equal("약관 동의가 필요합니다. 약관에 동의한 뒤 다시 시도해 주세요.",
            ApiErrorText.Extract("{\"error\":\"forbidden_terms_consent\",\"required_version\":\"v1\",\"redirect\":\"/terms\"}", 403));
        Assert.Equal("먼저 온 문장", ApiErrorText.Extract("{\"message\":\"먼저 온 문장\",\"errors\":{\"PartnerId\":[\"x\"]}}", 400));
    }

    // 견적 고침의 끊김은 화면이 받아 알린다 — 아래 글자 시험이 본다.
    [Theory]
    [InlineData("견적 새로", Unknown)]
    [InlineData("수주 새로", Unknown)]
    [InlineData("수주 고침", NotSaved)]
    [InlineData("명세서 새로", Unknown)]
    [InlineData("명세서 고침", NotSaved)]
    public async Task 저장중_끊기면_새로저장은_단정하지_않고_기록을_남긴다(string which, string expected)
    {
        foreach (var broken in new Exception[] { new HttpRequestException("TypeError: Failed to fetch"), new TaskCanceledException("timeout") })
        {
            var log = new ListLogger<DeliveryService>();
            var quoteLog = new ListLogger<QuotationService>();
            var arrived = 0;   // 요청은 서버에 갔고 답만 못 받은 꼴
            var saved = await SaveAsync(which, Client(_ => { arrived++; throw broken; }), log, quoteLog);
            Assert.Equal(1, arrived);
            Assert.False(saved.Ok);
            Assert.Equal(expected, saved.Error);
            Assert.Contains(log.Lines.Concat(quoteLog.Lines), l => l.Level == LogLevel.Warning);
        }
    }

    [Theory]
    [InlineData("견적 새로", 504, Unknown)]
    [InlineData("견적 새로", 524, Unknown)]
    [InlineData("견적 새로", 502, Unknown)]
    [InlineData("견적 새로", 520, Unknown)]
    [InlineData("견적 새로", 521, Unreachable)]
    [InlineData("견적 새로", 530, Unreachable)]
    [InlineData("견적 고침", 502, Unreachable)]
    [InlineData("견적 고침", 504, Unreachable)]
    [InlineData("견적 고침", 524, Unreachable)]
    [InlineData("수주 새로", 504, Unknown)]
    [InlineData("수주 새로", 524, Unknown)]
    [InlineData("수주 새로", 502, Unknown)]
    [InlineData("수주 새로", 520, Unknown)]
    [InlineData("수주 고침", 524, Unreachable)]
    [InlineData("명세서 새로", 504, Unknown)]
    [InlineData("명세서 새로", 524, Unknown)]
    [InlineData("명세서 새로", 502, Unknown)]
    [InlineData("명세서 새로", 520, Unknown)]
    [InlineData("명세서 고침", 520, Unreachable)]
    [InlineData("명세서 고침", 524, Unreachable)]
    public async Task 저장에_중간이_답하면_영문도_화면글도_안_보인다(string which, int status, string expected)
    {
        foreach (var (body, type) in new[]
                 {
                     ("<!DOCTYPE html><html><title>hitpan.kr | " + status + "</title></html>", "text/html"),
                     ("error code: " + status, "text/plain"),
                     ("{\"title\":\"Error " + status + "\",\"detail\":\"The origin web server timed out.\"}", "application/json")
                 })
        {
            var saved = await SaveAsync(which, Client(_ => Respond((HttpStatusCode)status, body, type)));
            Assert.False(saved.Ok);
            Assert.Equal(expected, saved.Error);
        }
    }

    [Theory]
    [InlineData("<!DOCTYPE html><html><body>Bad gateway</body></html>", 502, Unreachable)]
    [InlineData("\n <html><body>잠시 뒤 다시</body></html>", 503, Unreachable)]
    [InlineData("error code: 1033", 530, Unreachable)]
    [InlineData("<html></html>", 400, "요청을 처리하지 못했습니다. (400)")]
    [InlineData("<html></html>", null, "요청을 처리하지 못했습니다.")]
    [InlineData("Bad Request", 400, "요청을 처리하지 못했습니다. (400)")]
    [InlineData("Forbidden", 403, Forbidden)]
    [InlineData("{\"title\":\"Not Found\",\"status\":404}", 404, "요청을 처리하지 못했습니다. (404)")]
    [InlineData("{\"message\":\"some_code\",\"error\":\"품목이 없습니다.\"}", 400, "품목이 없습니다.")]
    [InlineData("점검 중입니다.", 503, "점검 중입니다.")]
    public void 실패글_한글이_없거나_화면글이면_안내로_바꾼다(string body, int? status, string expected) =>
        Assert.Equal(expected, ApiErrorText.Extract(body, status));

    [Fact]
    public void 새로저장_알림은_됐는지_모를때_실패라고_붙이지_않는다()
    {
        Assert.Equal(Unknown, ApiErrorText.NewSaveNotice("견적서 저장 실패", Unknown));
        Assert.Equal("견적서 저장 실패: 거래처 칸을 확인해 주세요.", ApiErrorText.NewSaveNotice("견적서 저장 실패", "거래처 칸을 확인해 주세요."));
        Assert.Equal("견적서 저장 실패: 알 수 없는 오류", ApiErrorText.NewSaveNotice("견적서 저장 실패", null));
    }

    /// <summary>
    /// 저장은 됐는데 다시 읽기만 막힌 갈래. 앞은 동작(저장 성공 뒤 다시 읽기가 정말 예외로 오나),
    /// 뒤는 글자(화면이 저장 끝을 다시 읽기 <b>앞에서</b> 적고 그때의 글을 따로 쓰나)다.
    /// </summary>
    [Fact]
    public async Task 저장은_됐는데_다시읽기만_막히면_저장됐다고_알린다()
    {
        var svc = new QuotationService(Client(r => r.Method == HttpMethod.Post
            ? Respond(HttpStatusCode.OK, "{\"id\":\"Q1\"}")
            : throw new HttpRequestException("TypeError: Failed to fetch")), NullLogger<QuotationService>.Instance);
        var created = await svc.CreateWithMessageAsync(new QuotationDraftModel());
        Assert.True(created.Success);
        Assert.Equal("Q1", created.Id);
        await Assert.ThrowsAsync<HttpRequestException>(() => svc.GetAsync("Q1"));   // 화면의 catch 로 간다

        var quote = SaveMethod("QuotationPage.razor.cs");
        Assert.Matches(@"created\.Error\), Severity\.Error\);\s*return;\s*\}\s*saved = true;[\s\S]*QuotationService\.GetAsync\(created\.Id\)", quote);
        Assert.Matches(@"Snackbar\.Add\(saved\s*\? ""견적서는 저장되었지만 저장한 내용을 다시 불러오지 못했습니다\. 견적서 목록에서 확인해 주세요\.""\s*: _isNew", quote);

        var delivery = SaveMethod("DeliveryPage.razor");
        Assert.Matches(@"result\.Error\), Severity\.Error\);\s*return;\s*\}\s*saved = true;", delivery);
        Assert.Matches(@"updated\.Error[^;]*;\s*return;\s*\}\s*saved = true;", delivery);
        Assert.Matches(@"Snackbar\.Add\(saved\s*\? ""거래명세서는 저장되었지만[^""]*""\s*: _isNew", delivery);
    }

    /// <summary>화면의 저장 함수 글자만 잘라 준다.</summary>
    private static string SaveMethod(string file)
    {
        var src = TestSource.Read("src", "HitPan.Web", "Pages", "Sales", file);
        var start = src.IndexOf("private async Task SaveAsync()", StringComparison.Ordinal);
        Assert.True(start >= 0, "저장 함수를 못 찾았다 — 시험이 헛돈다.");
        return src[start..src.IndexOf("    private ", start + 20, StringComparison.Ordinal)];
    }

    /// <summary>글자 — 세 화면의 저장이 예외 글을 띄우지 않고 기록에 남기는가. 동작은 재실측 몫.</summary>
    [Theory]
    [InlineData("QuotationPage.razor.cs")]
    [InlineData("SalesOrderPage.razor.cs")]
    [InlineData("DeliveryPage.razor")]
    public void 글자_저장_화면은_예외글을_안띄운다(string file)
    {
        var save = SaveMethod(file);
        Assert.Contains("Logger.LogWarning(ex", save, StringComparison.Ordinal);
        Assert.Contains("_isNew ? ApiErrorText.NewSaveUnknownText : ApiErrorText.SaveConnectionText", save, StringComparison.Ordinal);
        Assert.Matches(@"ApiErrorText\.NewSaveNotice\(""[^""]+ 실패"", (created|result)\.Error\)", save);
        Assert.DoesNotContain("ex.Message", save, StringComparison.Ordinal);
    }

    /// <summary>저장 여섯 길을 이름으로 부른다. 돌려주는 값 = (됐나, 화면에 보일 글).</summary>
    private static async Task<(bool Ok, string? Error)> SaveAsync(string which, HttpClient http, ILogger<DeliveryService>? log = null,
        ILogger<QuotationService>? quoteLog = null)
    {
        var quotations = new QuotationService(http, quoteLog ?? NullLogger<QuotationService>.Instance);
        var deliveries = new DeliveryService(http, log ?? NullLogger<DeliveryService>.Instance);
        switch (which)
        {
            case "견적 새로":
                var a = await quotations.CreateWithMessageAsync(new QuotationDraftModel());
                return (a.Success, a.Error);
            case "견적 고침":
                var b = await quotations.UpdateWithMessageAsync("Q1", new QuotationDraftModel());
                return (b.Success, b.Error);
            case "수주 새로":
                var c = await deliveries.CreateOrderAsync(new DeliveryDraftModel());
                return (c.Success, c.Error);
            case "수주 고침":
                var d = await deliveries.UpdateOrderAsync("O1", new DeliveryDraftModel());
                return (d.Success, d.Error);
            case "명세서 새로":
                var e = await deliveries.SaveAsync(new DeliveryDraftModel());
                return (e.Success, e.Error);
            case "명세서 고침":
                var f = await deliveries.UpdateWithMessageAsync("D1", new UpdateDeliveryRequest());
                return (f.Success, f.Error);
            default:
                throw new ArgumentOutOfRangeException(nameof(which), which, "모르는 저장 길");
        }
    }

    [Theory]
    [InlineData("견적 새로")]
    [InlineData("견적 고침")]
    [InlineData("수주 새로")]
    [InlineData("수주 고침")]
    [InlineData("명세서 새로")]
    [InlineData("명세서 고침")]
    public async Task 저장이_막히면_까닭이_한글로_온다(string which)
    {
        var noRight = await SaveAsync(which, Client(_ => Respond(HttpStatusCode.Forbidden, "")));
        Assert.False(noRight.Ok);
        Assert.Equal(Forbidden, noRight.Error);

        // 서버가 까닭을 적어 보내면 그 문장만 — 괄호 · 영문 이름표가 붙은 응답 통째가 아니다.
        var reason = await SaveAsync(which, Client(_ => Respond(HttpStatusCode.BadRequest, "{\"error\":\"주문 수량을 넘었습니다.\"}")));
        Assert.False(reason.Ok);
        Assert.Equal("주문 수량을 넘었습니다.", reason.Error);

        var broken = await SaveAsync(which, Client(_ => Respond(HttpStatusCode.InternalServerError, "")));
        Assert.False(broken.Ok);
        Assert.Equal("서버 오류 (500)", broken.Error);
    }

    [Theory]
    [InlineData("견적 새로")]
    [InlineData("견적 고침")]
    [InlineData("수주 새로")]
    [InlineData("수주 고침")]
    [InlineData("명세서 새로")]
    [InlineData("명세서 고침")]
    public async Task 저장이_되면_종전대로_성공이다(string which)
    {
        var saved = await SaveAsync(which, Client(_ => Respond(HttpStatusCode.OK, "{\"id\":\"X1\",\"documentNumber\":\"번호-001\"}")));
        Assert.True(saved.Ok, $"{which}: 성공 응답을 실패로 읽었다 — {saved.Error}");
        Assert.Null(saved.Error);
    }

    /// <summary>글자 — 두 화면이 까닭을 받아 띄우고, 견적 화면이 예외 글을 띄우지 않는가. 동작은 재실측 몫.</summary>
    [Fact]
    public void 글자_화면은_막힌_까닭을_띄우고_예외글은_안띄운다()
    {
        var quote = TestSource.Read("src", "HitPan.Web", "Pages", "Sales", "QuotationPage.razor.cs");
        var start = quote.IndexOf("private async Task SaveAsync()", StringComparison.Ordinal);
        var end = quote.IndexOf("private async Task CancelAsync()", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "견적 화면의 저장 함수를 못 찾았다 — 시험이 헛돈다.");
        var save = quote[start..end];
        Assert.Contains("\"견적서 저장 실패\", created.Error", save, StringComparison.Ordinal);
        Assert.Contains("{updated.Error", save, StringComparison.Ordinal);
        Assert.Contains("Logger.LogWarning(ex", save, StringComparison.Ordinal);
        Assert.DoesNotContain("ex.Message", save, StringComparison.Ordinal);

        var delivery = TestSource.Read("src", "HitPan.Web", "Pages", "Sales", "DeliveryPage.razor");
        Assert.Contains("await DeliveryService.UpdateWithMessageAsync(_draft.Id, req)", delivery, StringComparison.Ordinal);
        Assert.Contains("거래명세서 저장 실패: {updated.Error", delivery, StringComparison.Ordinal);
    }

    // ── 대역 ──

    private static HttpResponseMessage Respond(HttpStatusCode code, string body, string type = "application/json") =>
        new(code) { Content = new StringContent(body, Encoding.UTF8, type) };

    private static HttpClient Client(Func<HttpRequestMessage, HttpResponseMessage> answer) =>
        new(new FakeHandler(answer)) { BaseAddress = new Uri("http://hitpan.test/") };

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            try { return Task.FromResult(answer(request)); }
            catch (Exception ex) { return Task.FromException<HttpResponseMessage>(ex); }
        }
    }

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Text)> Lines { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add((logLevel, formatter(state, exception)));
    }
}
