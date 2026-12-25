using System.Data;
using System.Data.Common;
using System.IdentityModel.Tokens.Jwt;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HitPan.API.Controllers;
using HitPan.API.Middleware;
using HitPan.Application.DTOs.Auth;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Contracts.Legal;
using HitPan.Infrastructure.Security;
using HitPan.Web.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 구독·환불 약관이 바뀌어 다시 동의를 받는 일(DC-755) — DB 없이 재는 몫. DB 몫은 <see cref="TermsConsentGateDbTests"/> 의 G-TD-5 · 6.
/// </summary>
/// <remarks>
/// G-TV-3 ~ 5 는 실물 미들웨어 · 컨트롤러 · 서비스를 부르고 동의 표만 대역이다(<see cref="ConsentDb"/>). G-TV-9 도 같다.
/// 대역은 문장이 넘긴 판 번호로만 답하므로 필수 네 칸 조건은 DB 몫에서 잰다. G-TV-1 · 2 · 7 · 8 은 글자 대조다.
/// </remarks>
public sealed class TermsConsentGateVersionTests
{
    private const string Now = "v2.1.0";
    private const string Old = "v2.0.0";
    private const string Tenant = "GATE-TV-TENANT";
    private const string User = "GATE-TV-USER";

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    // ── 약관 글 ──

    private static readonly string[] ErpTerms = ["src", "HitPan.Web", "wwwroot", "legal", "subscription.html"];
    private static readonly string[] LandingTerms = ["src", "HitPan.Landing", "wwwroot", "legal", "subscription.html"];

    [Fact(DisplayName = "G-TV-1 구독 약관은 ERP 와 랜딩이 바이트까지 같다")]
    public void G_TV_1_두_벌이_같다()
        => Assert.Equal(File.ReadAllBytes(Path(ErpTerms)), File.ReadAllBytes(Path(LandingTerms)));

    /// <summary>제1조 ~ 제8조 원문. 약관 글을 일부러 바꿀 때만 판 번호와 함께 고친다(검증 V-3 — 제목만 보면 기간 · 횟수가 바뀌어도 초록이었다).</summary>
    private const string Articles = """
        <h2>1. 구독 상품 및 요금</h2>
        <ol>
            <li>유료 구독 상품은 정식배포 준비중입니다. 상품별 요금과 이용 한도는 정식배포 때 서비스 화면에 안내합니다.</li>
            <li>베타 기간에는 이용 요금을 청구하지 않습니다.</li>
            <li>유료 구독은 회원이 상품, 요금, 이용 한도, 결제 주기를 확인하고 별도로 신청한 때에 시작합니다. 본 약관에 동의한 것만으로 유료로 전환되거나 요금이 청구되지 않습니다.</li>
            <li>제2조부터 제8조까지는 회원이 유료 구독을 신청한 때부터 적용합니다.</li>
        </ol>

        <h2>2. 결제 수단</h2>
        <p>토스페이먼츠를 통한 신용·체크카드 결제 및 정기 자동결제. 결제 정보는 토스페이먼츠에 저장되며, 회사는 마스킹된 4자리·결제 토큰만 보관합니다.</p>

        <h2>3. 청약철회 (7일 환불)</h2>
        <ol>
            <li>회원은 결제일로부터 7일 이내에 사유와 관계없이 청약철회를 요청할 수 있습니다.</li>
            <li>단, 다음의 경우는 청약철회가 제한됩니다.
                <ul>
                    <li>결제 후 회원이 서비스를 1회 이상 본격 사용(거래 데이터 100건 이상 입력)한 경우</li>
                    <li>회원의 귀책사유로 서비스가 손상된 경우</li>
                </ul>
            </li>
            <li>청약철회 시 환불은 5영업일 이내에 결제 수단으로 환급됩니다.</li>
        </ol>

        <h2>4. 일할 환불</h2>
        <p>7일 경과 후 해지 시 다음 결제 주기 시작 전까지의 잔여 일수에 대해 일할 계산하여 환불합니다 (월 요금 × 잔여 일수 ÷ 30).</p>

        <h2>5. 자동 갱신 및 해지</h2>
        <ol>
            <li>구독은 매월 자동 갱신되며, 회원은 다음 결제일 1일 전까지 언제든지 해지할 수 있습니다.</li>
            <li>해지 시점부터 다음 결제는 발생하지 않으며, 현재 구독 기간 종료 시점까지 서비스를 이용할 수 있습니다.</li>
        </ol>

        <h2>6. 결제 실패 처리</h2>
        <p>자동 결제 실패 시 3일 간격으로 최대 3회 재시도하며, 최종 실패 시 서비스가 일시 정지됩니다 (회원 데이터는 30일간 보존).</p>

        <h2>7. 가격 변경</h2>
        <p>회사는 요금을 변경할 수 있으며, 변경 시 시행일 30일 전에 회원에게 이메일 및 서비스 내 공지로 통지합니다. 회원은 변경에 동의하지 않을 경우 구독을 해지할 수 있습니다.</p>

        <h2>8. 세금계산서 발행</h2>
        <p>사업자 회원은 결제 후 익월 10일까지 전자세금계산서를 자동 발행 받습니다.</p>
        """;

    [Fact(DisplayName = "G-TV-2 구독 약관 두 벌 — 금액 · 기기 대수 · 요금표 없음 · 판이 지금 받는 판과 같음 · 부칙이 앞 판을 대신함 · 여덟 조의 제목과 본문이 그대로")]
    public void G_TV_2_약관_글()
    {
        foreach (var file in new[] { ErpTerms, LandingTerms })
        {
            var html = TestSource.Read(file);
            Assert.DoesNotMatch(@"\d\s*원", html);
            Assert.DoesNotMatch(@"기기\s*\d+\s*대", html);
            Assert.DoesNotContain("<table", html, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("정식배포 준비중", html);
            Assert.Contains("베타 기간에는 이용 요금을 청구하지 않습니다.", html);

            Assert.Contains($"<title>유료 구독·환불 약관 {RequiredTerms.Version} — 히트판 ERP</title>", html);
            Assert.Contains($"버전 {RequiredTerms.Version} · 시행일 2026-12-28", html);
            var tail = html[html.IndexOf("부칙:", StringComparison.Ordinal)..];
            Assert.Contains($"2026년 12월 28일부터 시행합니다. ({RequiredTerms.Version})", tail);
            Assert.Contains($"앞 판({Old})을 대신합니다", tail);
            Assert.Single(Regex.Matches(html, Regex.Escape(Old)));

            var body = html[html.IndexOf("<h2>1. ", StringComparison.Ordinal)..html.IndexOf("<p style=", StringComparison.Ordinal)];
            Assert.Equal(Articles.ReplaceLineEndings("\n"), body.ReplaceLineEndings("\n").TrimEnd());
        }
    }

    // ── 다시 동의 ──

    /// <summary>한 사람이 만나는 세 자리 — 업무 요청 · 상태 답(화면이 읽는 형) · 로그인 답.</summary>
    private static async Task<(bool Blocked, TermsGateAnswer Status, bool LoginAsks)> LookAsync(ConsentDb db)
    {
        var passed = false;
        var ctx = Http();
        ctx.Request.Path = "/api/gate-probe";
        ctx.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("user_id", User)], "GateJwt"));
        var body = new MemoryStream();
        ctx.Response.Body = body;
        await new TermsConsentMiddleware(_ => { passed = true; return Task.CompletedTask; }, NullLogger<TermsConsentMiddleware>.Instance)
            .InvokeAsync(ctx, db);
        if (!passed)
        {
            Assert.Equal(403, ctx.Response.StatusCode);
            var answer = Encoding.UTF8.GetString(body.ToArray());
            Assert.True(TermsDeniedSignal.IsDenied(answer), answer);
            Assert.Contains($"\"required_version\":\"{Now}\"", answer);
        }

        var ok = Assert.IsType<OkObjectResult>(await Terms(db).GetStatus(default));
        var status = JsonSerializer.Deserialize<TermsGateAnswer>(JsonSerializer.Serialize(ok.Value, Web), Web)!;
        Assert.False(status.CheckFailed);

        var jwt = new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(claims: [new Claim("user_id", User)]));
        var auth = new Mock<HitPan.Application.Interfaces.IAuthService>();
        auth.Setup(a => a.LoginAsync(It.IsAny<LoginRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LoginResponse { TenantId = Tenant, AccessToken = jwt });
        var login = new AuthController(auth.Object, Mock.Of<IHrService>(), Mock.Of<ITenantDeviceService>(), Service(db),
            Mock.Of<INotificationService>(), NullLogger<AuthController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = Http() },
        };
        var response = Assert.IsType<LoginResponse>(Assert.IsType<OkObjectResult>(
            await login.Login(new LoginRequest { Email = "gate", Password = "gate" }, default)).Value);

        return (!passed, status, response.RequiresTermsConsent);
    }

    [Fact(DisplayName = "G-TV-3 옛 판에만 동의한 사람 — 업무 요청이 막히고 상태는 미동의 · 로그인도 약관을 요구한다")]
    public async Task G_TV_3_옛_판만()
    {
        var (blocked, status, loginAsks) = await LookAsync(new ConsentDb(Old));

        Assert.True(blocked);
        Assert.False(status.HasAgreed);
        Assert.Equal(TermsGateState.Blocked, TermsGateRule.Decide(status));
        Assert.True(loginAsks);
    }

    [Fact(DisplayName = "G-TV-4 지금 판에 동의하면 세 자리가 모두 열리고 옛 줄은 그대로 남는다")]
    public async Task G_TV_4_동의_뒤()
    {
        var db = new ConsentDb(Old);

        Assert.IsType<CreatedResult>(await Terms(db).Agree(Agreed(RequiredTerms.Version), default));

        Assert.Equal([Old, Now], db.Versions);
        var (blocked, status, loginAsks) = await LookAsync(db);
        Assert.False(blocked);
        Assert.True(status.HasAgreed);
        Assert.False(loginAsks);
        Assert.Null(TermsGateRule.ReconsentReason(status)); // 동의한 사람에게는 까닭 글이 없다
    }

    [Theory(DisplayName = "G-TV-5 지금 판이 아닌 동의는 저장하지 않고 새로고침을 알린다 — 화면이 그 글을 그대로 보인다")]
    [InlineData(Old)]
    [InlineData("v1.0.0")]
    [InlineData("V2.1.0")]
    [InlineData("v2.1.0 ")]
    [InlineData("")]
    public async Task G_TV_5_옛_판으로_보낸_동의(string sent)
    {
        var db = new ConsentDb(Old);

        var res = Assert.IsType<BadRequestObjectResult>(await Terms(db).Agree(Agreed(sent), default));

        Assert.Equal([Old], db.Versions);
        Assert.Equal("화면을 새로고침한 뒤 다시 동의해 주세요.",
            TermsGateRule.SaveFailureText(JsonSerializer.Serialize(res.Value, Web), 400));
    }

    [Fact(DisplayName = "G-TV-6 다시 묻는 까닭 — 옛 동의가 있는 사람에게만 · 처음 동의하는 사람 · 확인 못 함 · 답 없음에는 없음")]
    public async Task G_TV_6_까닭_한_줄()
    {
        const string want = "유료 구독·환불 약관이 바뀌어 다시 동의를 받습니다. 베타 기간에는 요금을 청구하지 않습니다.";

        Assert.Equal(want, TermsGateRule.ReconsentReason((await LookAsync(new ConsentDb(Old))).Status));

        var (blocked, first, _) = await LookAsync(new ConsentDb());
        Assert.True(blocked); // 처음인 사람도 막히기는 한다
        Assert.Null(TermsGateRule.ReconsentReason(first));

        Assert.Null(TermsGateRule.ReconsentReason(new TermsGateAnswer { CheckFailed = true, HasOlderConsent = true }));
        Assert.Null(TermsGateRule.ReconsentReason(null));

        var page = Code(TestSource.Read("src", "HitPan.Web", "Pages", "Terms.razor"));
        Assert.Contains("_reconsentReason = TermsGateRule.ReconsentReason(status);", page);
        Assert.Contains("@_reconsentReason</MudAlert>", page);
    }

    // ── 업데이트 끝맺음 (검증 V-1) ──

    /// <summary>실물 회사 확인 → 약관 차단을 이어 지난다. 옛 판에만 동의한 로그인된 사람이다.</summary>
    private static async Task<int?> StopsAtAsync(string path)
    {
        var passed = false;
        var terms = new TermsConsentMiddleware(_ => { passed = true; return Task.CompletedTask; }, NullLogger<TermsConsentMiddleware>.Instance);
        var ctx = new DefaultHttpContext();
        ctx.Request.Path = path;
        ctx.Response.Body = new MemoryStream();
        ctx.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("tenant_id", Tenant), new Claim("user_id", User)], "GateJwt"));
        await new TenantMiddleware(c => terms.InvokeAsync(c, new ConsentDb(Old))).InvokeAsync(ctx, new CurrentTenant());
        return passed ? null : ctx.Response.StatusCode;
    }

    [Fact(DisplayName = "G-TV-9 옛 판에만 동의한 사람도 업데이트 덮개가 새 판을 확인하는 길은 열린다 — 업무 주소는 그대로 403")]
    public async Task G_TV_9_업데이트_끝맺음()
    {
        Assert.Null(await StopsAtAsync("/" + VersionRoute));

        foreach (var path in new[] { "/api/partners", "/api/items", "/api/auth/update-status", "/api/auth/update-consent", "/api/system/local-rollback", "/api/app" })
            Assert.True(await StopsAtAsync(path) == 403, path);
    }

    [Fact(DisplayName = "G-TV-10 새로 연 앞머리에 걸리는 주소는 판 확인 하나뿐이고 판 번호만 답한다")]
    public void G_TV_10_다른_주소는_열리지_않는다()
    {
        var hit = typeof(AppVersionController).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly), (t, m) => (t, m))
            .SelectMany(x => x.m.GetCustomAttributes().OfType<HttpMethodAttribute>(), (x, a) => (x.t, a))
            .SelectMany(x => x.t.GetCustomAttributes<RouteAttribute>().Select(r => r.Template).DefaultIfEmpty(""), (x, root) => (x.t, x.a, root))
            .Select(x => (Verb: x.a.HttpMethods.Single(), Path: Full(x.t, x.root, x.a.Template)))
            .ToList();
        Assert.True(hit.Count > 100, $"주소를 {hit.Count}개밖에 못 셌다 — 세는 법이 틀렸다");
        Assert.Equal([("GET", VersionRoute)], hit.Where(x => x.Path.StartsWith(VersionRoute, StringComparison.OrdinalIgnoreCase)));

        var answer = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(new AppVersionController().Get()).Value, Web);
        Assert.Equal(["version"], answer.EnumerateObject().Select(p => p.Name));

        static string Full(Type t, string root, string? action)
            => (action is not null && (action.StartsWith('/') || action.StartsWith("~/", StringComparison.Ordinal))
                    ? action.TrimStart('~', '/')
                    : $"{root}/{action}".Trim('/'))
                .Replace("[controller]", t.Name.Replace("Controller", ""), StringComparison.OrdinalIgnoreCase);
    }

    private static string VersionRoute => typeof(AppVersionController).GetCustomAttribute<RouteAttribute>()!.Template;

    // ── 판은 한 자리 ──

    [Fact(DisplayName = "G-TV-7 (글자) 판 번호는 RequiredTerms 한 곳에만 있고, 서버 · 화면 · 안내 띠 · 요청 기본값이 모두 그것을 읽는다")]
    public void G_TV_7_판은_한_자리()
    {
        Assert.Equal(Now, RequiredTerms.Version);
        Assert.Equal(Now, new TermsConsentRequest().TermsVersion);

        var root = Path("src");
        var literal = new Regex(@"(?<![\w.])v\d+\.\d+\.\d+");
        var found = new[] { "HitPan.API", "HitPan.Application", "HitPan.Contracts", "HitPan.Web" }
            .SelectMany(p => Directory.EnumerateFiles(System.IO.Path.Join(root, p), "*.*", SearchOption.AllDirectories))
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
            .Where(f => !Regex.IsMatch(f, @"[\\/](bin|obj|artifacts)[\\/]"))
            .Where(f => Regex.IsMatch(File.ReadAllText(f), "약관|[Tt]erms"))
            .Where(f => literal.IsMatch(Code(File.ReadAllText(f))))
            .Select(f => System.IO.Path.GetFileName(f))
            .ToList();
        Assert.Equal(["RequiredTerms.cs"], found);

        foreach (var parts in new[]
                 {
                     new[] { "src", "HitPan.API", "Middleware", "TermsConsentMiddleware.cs" },
                     ["src", "HitPan.API", "Controllers", "TermsConsentController.cs"],
                     ["src", "HitPan.API", "Controllers", "AuthController.cs"],
                     ["src", "HitPan.Web", "Pages", "Terms.razor"],
                     ["src", "HitPan.Web", "Components", "Common", "TermsConsentGate.razor"],
                     ["src", "HitPan.Web", "Components", "Common", "TermsConsentBanner.razor"],
                 })
            Assert.True(Code(TestSource.Read(parts)).Contains("RequiredTerms.Version", StringComparison.Ordinal), string.Join('/', parts));
    }

    [Fact(DisplayName = "G-TV-8 (글자) CI 화면 장치가 보내는 동의도 지금 판이다 — 어긋나면 장치가 저장 거절을 받는다")]
    public void G_TV_8_화면_장치의_판()
    {
        foreach (var file in new[] { "seed-children.js", "k35-ws03-closed.js" })
        {
            var sent = Regex.Matches(TestSource.Read("scripts", "playwright-audit", "ci", file), "termsVersion: '([^']*)'")
                .Select(m => m.Groups[1].Value).ToList();
            Assert.NotEmpty(sent);
            Assert.All(sent, v => Assert.Equal(RequiredTerms.Version, v));
        }
    }

    // ── 준비물 ──

    private static string Path(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(System.IO.Path.Join(dir.FullName, "HitPan.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return System.IO.Path.Join([dir!.Parent!.FullName, .. parts]);
    }

    /// <summary>주석을 뺀 코드(옛 줄을 남긴 ⬛ 주석과 설명 글은 세지 않는다).</summary>
    private static string Code(string raw)
    {
        raw = Regex.Replace(raw, @"@\*.*?\*@", " ", RegexOptions.Singleline);
        return string.Join('\n', raw.Split('\n').Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));
    }

    private static DefaultHttpContext Http()
    {
        var http = new DefaultHttpContext();
        http.Items["TenantId"] = Tenant;
        http.Items["UserId"] = User;
        return http;
    }

    private static TermsConsentRequest Agreed(string version) => new()
    {
        AgreeService = true, AgreePrivacy = true, AgreeSubscription = true, AgreeDataOwnership = true, TermsVersion = version,
    };

    private static TermsConsentService Service(ConsentDb db)
    {
        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.GetDbConnection()).Returns(db);
        return new TermsConsentService(uow.Object, NullLogger<TermsConsentService>.Instance);
    }

    private static TermsConsentController Terms(ConsentDb db) => new(db, Service(db), NullLogger<TermsConsentController>.Instance)
    {
        ControllerContext = new ControllerContext { HttpContext = Http() },
    };

    /// <summary>
    /// 한 사람의 동의 표 대역 — 줄마다 판 번호만 든다. 모르는 문장이 오면 터진다(제품이 문장을 바꾸면 여기도 고친다).
    /// 지우거나 고치는 문장(DELETE · UPDATE)도 모르는 문장이라 터진다.
    /// </summary>
    private sealed class ConsentDb(params string[] versions) : DbConnection
    {
        public List<string> Versions { get; } = [.. versions];

        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override string ConnectionString { get; set; } = "fake";
        public override string Database => "fake";
        public override string DataSource => "fake";
        public override string ServerVersion => "0";
        public override ConnectionState State => ConnectionState.Open;
        public override void ChangeDatabase(string databaseName) { }
        public override void Close() { }
        public override void Open() { }
        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => throw new NotSupportedException();
        protected override DbCommand CreateDbCommand() => new Command(this);

        private sealed class Command(ConsentDb db) : DbCommand
        {
            private readonly MySqlConnector.MySqlCommand _bag = new(); // 매개변수 담는 그릇만 빌린다(연결 · 실행 0)

            [System.Diagnostics.CodeAnalysis.AllowNull]
            public override string CommandText { get; set; } = "";
            public override int CommandTimeout { get; set; }
            public override CommandType CommandType { get; set; } = CommandType.Text;
            public override bool DesignTimeVisible { get; set; }
            public override UpdateRowSource UpdatedRowSource { get; set; }
            protected override DbConnection? DbConnection { get; set; } = db;
            protected override DbParameterCollection DbParameterCollection => _bag.Parameters;
            protected override DbTransaction? DbTransaction { get; set; }
            public override void Cancel() { }
            public override void Prepare() { }
            protected override DbParameter CreateDbParameter() => _bag.CreateParameter();

            private string Sent(string name) => (string)_bag.Parameters[name].Value!;

            private bool Has(string text) => CommandText.Contains(text, StringComparison.Ordinal);

            public override int ExecuteNonQuery()
            {
                if (!CommandText.TrimStart().StartsWith("INSERT INTO user_terms_consent", StringComparison.Ordinal)) throw Unknown();
                db.Versions.Add(Sent("Ver"));
                return 1;
            }

            public override object ExecuteScalar()
            {
                if (!Has("FROM user_terms_consent")) throw Unknown();
                if (Has("terms_version=@Ver")) return (long)db.Versions.Count(v => v == Sent("Ver"));
                if (Has("terms_version <> @Version")) return (long)db.Versions.Count(v => v != Sent("Version"));
                throw Unknown();
            }

            protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
            {
                if (!Has("FROM user_terms_consent") || !Has("terms_version = @Version")) throw Unknown();
                var t = new DataTable();
                t.Columns.Add("TermsVersion", typeof(string));
                t.Columns.Add("AgreedAt", typeof(DateTime));
                foreach (var v in db.Versions.Where(v => v == Sent("Version"))) t.Rows.Add(v, DateTime.UtcNow);
                return t.CreateDataReader();
            }

            private Exception Unknown() => new Xunit.Sdk.XunitException($"동의 표 대역이 모르는 문장이다 — {CommandText}");
        }
    }
}
