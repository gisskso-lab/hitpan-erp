using System.Data;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using HitPan.API.Authorization;
using HitPan.API.Controllers;
using HitPan.API.Middleware;
using HitPan.Application.Interfaces;
using HitPan.Infrastructure.Security;
using HitPan.Web.Helpers;
using HitPan.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>🔴 20261230 결함 98 — 문서 내보내기 권한 정리(DB 불필요 · 실제 요청).</summary>
/// <remarks>
/// 이 표식은 함수가 <b>실제로 받은 값</b>을 보므로 값이 채워진 뒤에 돈다. 앞 시험의 <see cref="DoorPassed"/>(값이 채워지기 전에 끝냄)로는
/// 잴 수 없어, 모든 표식이 돈 뒤 · 본문 바로 앞에서 끝내는 <see cref="BodyReached"/> 를 쓴다. 지남 = 299.
/// </remarks>
public sealed partial class StaffPermissionDoorGateTests
{
    /// <summary>🔴 손으로 적은 표 — 문서 종류 → 권한 줄(CTO 판정 11 · 설계 98 §3). 코드에서 뽑지 않는다.</summary>
    private static readonly (string Type, string Menu)[] DocumentLines =
    {
        ("quotation", "QUOTATION"),
        ("sales-order", "SALES_ORDER"), ("sales_order", "SALES_ORDER"),
        ("delivery", "DELIVERY"), ("sales-return", "DELIVERY"), ("sales_return", "DELIVERY"),
        ("tax-invoice", "TAX_INVOICE"), ("tax_invoice", "TAX_INVOICE"), ("invoice-exempt", "TAX_INVOICE"), ("invoice_exempt", "TAX_INVOICE"),
        ("purchase-order", "PURCHASE_ORDER"), ("purchase_order", "PURCHASE_ORDER"),
        ("purchase-receipt", "PURCHASE"), ("purchase_receipt", "PURCHASE"),
        ("purchase-return", "PURCHASE"), ("purchase_return", "PURCHASE"), ("return", "PURCHASE"),
        ("payment-receipt", "COLLECTION"), ("payment_receipt", "COLLECTION"),
    };

    private static readonly string[] SendDoors = { "download-token", "preview-pdf", "email-send", "email-preview", "fax-send" };

    public static IEnumerable<object[]> DocumentLineRows() => DocumentLines.Select(l => new object[] { l.Type, l.Menu });

    /// <summary>모든 표식이 돈 뒤 본문 앞에서 끝낸다.</summary>
    private sealed class BodyReached : IAsyncActionFilter, IOrderedFilter
    {
        public int Order => int.MaxValue;

        public Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            context.Result = new StatusCodeResult(DoorPassedStatus);
            return Task.CompletedTask;
        }
    }

    /// <summary>본문은 돌지 않으므로 컨트롤러를 재료 없이 만든다.</summary>
    private sealed class EmptyControllers : IControllerActivator
    {
        public object Create(ControllerContext context) =>
            RuntimeHelpers.GetUninitializedObject(context.ActionDescriptor.ControllerTypeInfo.AsType());

        public void Release(ControllerContext context, object controller) { }
    }

    private static async Task<IHost> StartDocumentHostAsync(IPermissionService? permission = null, IDbConnection? db = null) => await new HostBuilder()
        .ConfigureWebHost(web =>
        {
            web.UseTestServer();
            web.ConfigureServices(services =>
            {
                services.AddLogging();
                services.AddRouting();
                services.AddAuthentication(GateScheme).AddScheme<AuthenticationSchemeOptions, GateAuthHandler>(GateScheme, _ => { });
                services.AddAuthorization(o =>
                {
                    o.AddPolicy("TenantOnly", p => p.RequireAssertion(ctx =>
                        ctx.User.HasClaim("account_type", "tenant_admin") || ctx.User.HasClaim("account_type", "tenant_user")));
                    o.AddPolicy("TenantAdminOnly", p => p.RequireAssertion(ctx => ctx.User.HasClaim("account_type", "tenant_admin")));
                    foreach (var (name, roles) in RolePolicies) o.AddPolicy(name, p => p.RequireRole(roles));
                });
                services.AddControllers(o => o.Filters.Add(new BodyReached())).AddApplicationPart(typeof(CollectionController).Assembly);
                services.Replace(ServiceDescriptor.Singleton<IControllerActivator, EmptyControllers>());
                services.AddScoped<CurrentTenant>();
                services.AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<CurrentTenant>());
                services.AddSingleton(permission ?? PermissionTable().Object);
                services.AddSingleton(db ?? InvoiceDb(issued: true)); // 따로 적지 않으면 발행한 계산서가 있는 문서로 본다
            });
            web.Configure(app =>
            {
                app.UseRouting();
                app.UseAuthentication();
                app.UseAuthorization();
                app.UseMiddleware<TenantMiddleware>();
                app.UseEndpoints(e => e.MapControllers());
            });
        })
        .StartAsync();

    /// <summary>문서 하나를 한 문으로 내보낸다. <paramref name="query"/> 는 문이 읽지 않아야 할 덧글.</summary>
    private static async Task<(int Status, string Body)> ExportAsync(HttpClient client, string door, string type, string user, string id = "x1", string query = "")
    {
        var t = Uri.EscapeDataString(type);
        var (verb, url, body) = door switch
        {
            "download-token" => ("POST", $"/api/documents/{t}/{id}/download-token?{query}", null),
            "preview-pdf" => ("POST", $"/api/documents/{t}/{id}/preview-pdf?{query}", (object?)new { }),
            "email-send" => ("POST", $"/api/email/send?{query}", new { documentType = type, documentId = id, recipientEmail = "a@b.c", subject = "s", body = "b" }),
            "email-preview" => ("GET", $"/api/email/preview-pdf?documentType={t}&documentId={id}&{query}", null),
            "fax-send" => ("POST", $"/api/fax/send?{query}", new { documentType = type, documentId = id, recipientFaxNo = "02-000-0000" }),
            _ => throw new ArgumentOutOfRangeException(nameof(door), door, "모르는 문")
        };
        using var req = new HttpRequestMessage(new HttpMethod(verb), url);
        if (body is not null) req.Content = JsonContent.Create(body);
        req.Headers.Add(UserHeader, user);
        req.Headers.Add(RoleHeader, "User");
        using var res = await client.SendAsync(req);
        return ((int)res.StatusCode, await res.Content.ReadAsStringAsync());
    }

    private static string Only(params string[] slots) => OnlyPrefix + string.Join("+", slots);

    private static string MessageOf(string body) => System.Text.Json.JsonDocument.Parse(body).RootElement.GetProperty("message").GetString() ?? "";

    [Theory(DisplayName = "98-1 · 98-2 🔴 문서 내보내기 — 그 문서의 줄에서 「조회」와 「출력」이 둘 다 켜진 직원과 대표만 지난다(다섯 문)")]
    [MemberData(nameof(DocumentLineRows))]
    public async Task 문서_내보내기(string type, string menu)
    {
        var others = DocumentLines.Select(l => l.Menu).Append("PAYROLL").Distinct(StringComparer.Ordinal).Where(m => m != menu)
            .SelectMany(m => new[] { m + ":view", m + ":export" }).ToArray();
        var people = new[]
        {
            ("owner", DoorPassedStatus), ("full", DoorPassedStatus), (Only(menu + ":view", menu + ":export"), DoorPassedStatus),
            ("none", 403), (Only(menu + ":view"), 403), (Only(menu + ":export"), 403), (Only(menu + ":create", menu + ":update", menu + ":delete"), 403),
            (Only(others), 403)
        };
        using var host = await StartDocumentHostAsync();
        using var client = host.GetTestClient();
        var wrong = new List<string>();
        foreach (var door in SendDoors)
            foreach (var (user, want) in people)
            {
                var (got, _) = await ExportAsync(client, door, type, user);
                if (got != want) wrong.Add($"{door} · {user} → {got} (기대 {want})");
            }

        Assert.True(wrong.Count == 0, $"{type} 틀린 문 {wrong.Count}:\n" + string.Join("\n", wrong));
    }

    [Theory(DisplayName = "98-3 🔴 문서 내보내기 — 표에 없는 종류는 400")]
    [InlineData("payslip")]
    [InlineData("PAYSLIP")]
    [InlineData(" Payslip ")]
    [InlineData("DELIVERY")]
    [InlineData("delivery ")]
    [InlineData("abc")]
    public async Task 모르는_종류(string type)
    {
        using var host = await StartDocumentHostAsync();
        using var client = host.GetTestClient();
        var wrong = new List<string>();
        foreach (var door in SendDoors)
            foreach (var user in new[] { "owner", "full", "none" })
            {
                var (got, body) = await ExportAsync(client, door, type, user);
                if (got != 400) wrong.Add($"{door} · {user} → {got}");
                else Assert.DoesNotMatch("[A-Za-z]{3,}", MessageOf(body));
            }

        Assert.True(wrong.Count == 0, "틀린 문:\n" + string.Join("\n", wrong));
    }

    [Theory(DisplayName = "98-3 🔴 보내기 — 종류가 비었으면 거절")]
    [InlineData("email-send")]
    [InlineData("fax-send")]
    public async Task 종류가_빈_보내기(string door)
    {
        using var host = await StartDocumentHostAsync();
        using var client = host.GetTestClient();
        Assert.Equal(400, (await ExportAsync(client, door, "", "owner")).Status);
    }

    [Fact(DisplayName = "98-5 🔴 업체 안내 — 붙는 문서가 없을 때만(빈칸도 빈 것) 메일 · 팩스 보내기에서 직원 누구나 · 번호가 있거나 다른 문이면 400")]
    public async Task 업체_안내()
    {
        using var host = await StartDocumentHostAsync();
        using var client = host.GetTestClient();
        foreach (var door in new[] { "email-send", "fax-send" })
        {
            Assert.Equal(DoorPassedStatus, (await ExportAsync(client, door, "partner_notice", "none", id: "")).Status);
            Assert.Equal(DoorPassedStatus, (await ExportAsync(client, door, "partner_notice", "none", id: "  ")).Status);
        }

        foreach (var door in SendDoors)
            foreach (var user in new[] { "none", "owner" })
                Assert.Equal(400, (await ExportAsync(client, door, "partner_notice", user)).Status);
    }

    [Fact(DisplayName = "98-11 🔴 종류는 함수가 실제로 받은 값에서만 읽는다")]
    public async Task 종류는_받은_값에서만()
    {
        using var host = await StartDocumentHostAsync();
        using var client = host.GetTestClient();
        var quote = Only("QUOTATION:view", "QUOTATION:export");
        const string noise = "documentType=quotation&type=quotation&req.documentType=quotation";
        foreach (var door in SendDoors.Where(d => d != "email-preview"))
        {
            Assert.Equal(403, (await ExportAsync(client, door, "delivery", quote, query: noise)).Status);
            Assert.Equal(DoorPassedStatus, (await ExportAsync(client, door, "quotation", quote, query: "documentType=delivery&type=delivery")).Status);
        }
    }

    [Fact(DisplayName = "98 🔴 거절 글 — 켜야 할 줄 이름과 두 칸을 우리말로 말하고 화면이 그대로 읽는다")]
    public async Task 내보내기_거절_글()
    {
        using var host = await StartDocumentHostAsync();
        using var client = host.GetTestClient();
        foreach (var (type, name) in new[] { ("delivery", "거래명세서"), ("tax-invoice", "세금계산서"), ("return", "매입명세서"), ("purchase_order", "발주서") })
        {
            var expected = $"이 문서를 내보낼 권한이 없습니다. 대표님께 「권한 설정」에서 「{name}」의 조회와 출력을 켜 달라고 말씀해 주세요.";
            foreach (var door in SendDoors)
            {
                var (status, body) = await ExportAsync(client, door, type, "none");
                Assert.Equal(403, status);
                Assert.Equal(expected, MessageOf(body));
                Assert.Equal(expected, HitPan.Web.Services.ApiErrorText.Extract(body, 403));
            }
        }
    }

    [Fact(DisplayName = "98 🔴 권한을 확인하지 못하면 열지 않는다")]
    public async Task 판정이_던지면_닫힘()
    {
        var broken = new Mock<IPermissionService>();
        broken.Setup(s => s.HasPermissionAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("시험"));
        using var host = await StartDocumentHostAsync(broken.Object);
        using var client = host.GetTestClient();
        foreach (var door in SendDoors)
        {
            var (status, body) = await ExportAsync(client, door, "delivery", "full");
            Assert.Equal(403, status);
            Assert.Contains("확인하지 못했습니다", MessageOf(body), StringComparison.Ordinal);
        }
    }

    [Theory(DisplayName = "98-6 🔴 보낸 기록의 문 — 그 줄의 「조회」를 본다")]
    [InlineData("delivery", "none", 403)]
    [InlineData("delivery", "only:DELIVERY:export", 403)]
    [InlineData("delivery", "only:DELIVERY:view", 299)]
    [InlineData("tax_invoice", "only:DELIVERY:view", 403)]
    [InlineData("tax_invoice", "only:TAX_INVOICE:view", 299)]
    [InlineData("payslip", "none", 403)]
    [InlineData("payslip", "only:DELIVERY:view", 403)]
    [InlineData("payslip", "only:PAYROLL:view", 299)]
    [InlineData("PAYSLIP", "none", 403)]
    [InlineData("PAYSLIP", "only:PAYROLL:view", 403)]
    [InlineData("old_kind", "full", 403)]
    [InlineData("old_kind", "owner", 299)]
    [InlineData("payslip", "owner", 299)]
    [InlineData("partner_notice", "none", 299)]
    [InlineData("", "none", 299)]
    public async Task 보낸_기록의_문(string type, string user, int want)
    {
        using var host = await StartDocumentHostAsync();
        using var client = host.GetTestClient();
        foreach (var where in new[] { "email", "fax" })
            Assert.Equal(want, await CallAsync(client, "GET", $"/api/{where}/history?documentType={type}", user, "User"));
    }

    // ── 표 · 화면 ────────────────────────────────────────────────────

    [Fact(DisplayName = "98-9 🔴 코드의 종류 표가 손으로 적은 표와 같고, 가리키는 줄은 모두 권한 화면에 「조회」와 「출력」으로 보인다")]
    public void 종류_표와_권한_화면()
    {
        Assert.Equal(DocumentLines.OrderBy(l => l.Type, StringComparer.Ordinal).Select(l => l.Type + "=" + l.Menu),
            DocumentPermission.Lines.OrderBy(l => l.Key, StringComparer.Ordinal).Select(l => l.Key + "=" + l.Value));

        // 입금표는 만드는 함수도 부르는 화면도 없어 「출력」 칸을 그리지 않는다(CTO 조건 1 · 판정 11). 생기면 여기서 다시 정한다.
        var menus = DocumentLines.Select(l => l.Menu).Where(m => m != "COLLECTION").Distinct(StringComparer.Ordinal).ToList();
        Assert.Equal(6, menus.Count);
        Assert.All(menus, m => Assert.True(StaffViewRule.ShowCell(m, "view") && StaffViewRule.ShowCell(m, "export"), m));
        // 거꾸로 — 「출력」을 그리는 줄은 문서 줄뿐이다(USERS 는 「전체허용」 자국 때문에 둔다)
        var page = WebText("Pages", "Settings", "PermissionPage.razor.cs");
        var drawn = System.Text.RegularExpressions.Regex.Matches(page, "\\(\"([A-Z_]+)\", \"").Select(m => m.Groups[1].Value).Distinct(StringComparer.Ordinal)
            .Where(m => StaffViewRule.ShowCell(m, "export")).Except(new[] { "USERS" }, StringComparer.Ordinal);
        Assert.Equal(menus.OrderBy(m => m, StringComparer.Ordinal), drawn.OrderBy(m => m, StringComparer.Ordinal));
    }

    [Fact(DisplayName = "98 🔴 옛 권한 화면의 「전체허용」 — 「직원 계정 관리」 줄의 네 칸 자국이 그대로 남아 단계가 오르지 않는다")]
    public void 전체허용_자국은_그대로()
    {
        var row = MenuRow("USERS");
        StaffViewRule.SetAllMenus(new[] { row }, true);
        Assert.All(Bits(row), Assert.True);
    }

    [Theory(DisplayName = "98-10 🔴 [인쇄] · [엑셀] · [PDF] · [이메일] — 보낼 문서의 줄에서 「조회」와 「출력」이 둘 다 있을 때만 그린다")]
    [InlineData("Pages/Sales/QuotationPage.razor", "_quote.CanSendOut", "GetMenuAccessAsync(AuthStateProvider, \"QUOTATION\"")]
    [InlineData("Pages/Sales/SalesOrderPage.razor", "_order.CanSendOut", "GetMenuAccessAsync(AuthState, \"SALES_ORDER\"")]
    [InlineData("Pages/Sales/DeliveryPage.razor", "_delivery.CanSendOut", "GetMenuAccessAsync(AuthStateProvider, \"DELIVERY\"")]
    [InlineData("Pages/Sales/TaxInvoicePage.razor", "_canSendOut", "_canSendOut = access[0].CanSendOut;")]
    [InlineData("Pages/Purchase/PurchaseOrderPage.razor", "_order.CanSendOut", "GetMenuAccessAsync(AuthState, \"PURCHASE_ORDER\"")]
    [InlineData("Pages/Purchase/PurchaseReceiptPage.razor", "_purchase.CanSendOut", "GetMenuAccessAsync(AuthState, \"PURCHASE\"")]
    [InlineData("Pages/Purchase/ReturnPage.razor", "CanSendOutReturn", "CanSendOutReturn => (IsLoadedSalesReturnForPrint ? _delivery : _purchase).CanSendOut;")]
    public void 내보내기_단추(string file, string condition, string source)
    {
        var parts = file.Split('/');
        var razor = WebText(parts);
        var block = System.Text.RegularExpressions.Regex.Match(razor,
            @"@if \(" + System.Text.RegularExpressions.Regex.Escape(condition) + @"\)[^\n]*\n\s*\{\n((?:\s*<MudButton [^\n]*</MudButton>\n){4})\s*\}").Groups[1].Value;
        foreach (var name in new[] { "인쇄", "엑셀", "PDF", "이메일" })
        {
            Assert.Contains(">" + name + "</MudButton>", block, StringComparison.Ordinal);
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(razor, ">" + name + "</MudButton>"));
        }

        var code = File.Exists(Path.Combine(RepoRoot(), "src", "HitPan.Web", Path.Combine(parts)) + ".cs")
            ? WebText(parts[..^1].Append(parts[^1] + ".cs").ToArray()) : razor;
        Assert.Contains(source, code, StringComparison.Ordinal);
    }

    [Theory(DisplayName = "98-10 🔴 단추 판정 — 대표 · 둘 다 = 보임 / 조회만 · 출력만 · 못 읽음 = 안 보임")]
    [InlineData(true, "{}", true)]
    [InlineData(false, "{\"viewMenus\":[\"DELIVERY\"],\"menuActions\":{\"DELIVERY\":{\"export\":true}}}", true)]
    [InlineData(false, "{\"viewMenus\":[\"DELIVERY\"],\"menuActions\":{\"DELIVERY\":{\"create\":true,\"update\":true,\"delete\":true}}}", false)]
    [InlineData(false, "{\"viewMenus\":[],\"menuActions\":{\"DELIVERY\":{\"export\":true}}}", false)]
    [InlineData(false, "{\"viewMenus\":null,\"menuActions\":null}", false)]
    public void 내보내기_단추_판정(bool owner, string json, bool shown)
    {
        var me = System.Text.Json.JsonSerializer.Deserialize<UsersLevelModel>(json, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        Assert.Equal(shown, MenuAccessModel.Of(me, owner, "DELIVERY").CanSendOut);
    }

    [Fact(DisplayName = "98-10 🔴 통합 반품의 엑셀 — 불러온 판매반품은 판매반품 종으로 보낸다([인쇄] · [PDF] 와 같은 줄)")]
    public void 통합_반품_엑셀_종류()
    {
        var code = WebText("Pages", "Purchase", "ReturnPage.razor.cs");
        Assert.Contains("DocService.DownloadExcelAsync(IsLoadedSalesReturnForPrint ? SalesReturnPrintType : \"return\", _draft.Id);", code, StringComparison.Ordinal);
        Assert.Contains("SalesReturnPrintType = \"sales-return\"", code, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "98-10 🔴 내려받기 — 거절되면 주소가 없고(새 창 0) 서버의 까닭이 그대로 나온다 · 되면 앞과 같은 주소")]
    public async Task 내려받기_주소()
    {
        var denied = DocumentPermission.DeniedText("DELIVERY");
        var no = await DocumentDownloadLink.GetAsync(Answer(HttpStatusCode.Forbidden, System.Text.Json.JsonSerializer.Serialize(new { message = denied })), "delivery", "d1", "excel");
        Assert.Equal((null, denied), no);

        var yes = await DocumentDownloadLink.GetAsync(Answer(HttpStatusCode.OK, "{\"token\":\"a+b\",\"expires_in\":7200}"), "delivery", "d1", "excel");
        Assert.Equal(("http://gate.local/api/documents/delivery/d1/excel?token=a%2Bb", null), yes);

        var empty = await DocumentDownloadLink.GetAsync(Answer(HttpStatusCode.OK, "{}"), "delivery", "d1", "pdf");
        Assert.Equal((null, HitPan.Web.Services.ApiErrorText.ServerUnreachableText), empty);

        // 화면 서비스는 주소가 없으면 창을 열지 않는다
        var service = WebText("Services", "DocumentService.cs");
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(service, @"if \(url is null\) return false;\n\s*await _js\.InvokeVoidAsync\(""hitpan\.openFile"", url\);").Count);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(service, "hitpan.openFile").Count);
        Assert.Contains("if (error is not null) _snackbar.Add(error, Severity.Error);", service, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "98-10 🔴 메일 · 팩스 보내기 — 거절되면 상태 번호가 아니라 서버의 까닭을 보인다")]
    public async Task 보내기_거절_글을_보인다()
    {
        var denied = DocumentPermission.DeniedText("PURCHASE");
        var body = System.Text.Json.JsonSerializer.Serialize(new { message = denied });
        Assert.Equal(denied, (await new EmailClientService(Answer(HttpStatusCode.Forbidden, body)).SendDocumentAsync(new())).Error);
        Assert.Equal(denied, (await new FaxClientService(Answer(HttpStatusCode.Forbidden, body)).SendDocumentAsync(new())).Error);
    }

    [Theory(DisplayName = "문서 내보내기 권한 정리 — 메일 · 팩스 보내기가 끊기면 보냈는지 모른다는 우리말, 내려받기는 앞과 같은 우리말")]
    [InlineData(0)]
    [InlineData(1)]
    public async Task 보내기가_끊기면_우리말(int kind)
    {
        HttpClient Cut() => new(new CutLine(kind)) { BaseAddress = new Uri("http://gate.local/") };
        var expected = HitPan.Web.Services.ApiErrorText.ServerUnreachableText;
        var mail = await new EmailClientService(Cut()).SendDocumentAsync(new());
        var fax = await new FaxClientService(Cut()).SendDocumentAsync(new());
        // 12-31 — 보내기는 이미 갔을 수 있어 「다시 시도」라고 하지 않는다.
        Assert.Equal((false, HitPan.Web.Services.ApiErrorText.SendUnknownText), (mail.Success, mail.Error));
        Assert.Equal((false, HitPan.Web.Services.ApiErrorText.SendUnknownText), (fax.Success, fax.Error));
        Assert.Equal((null, expected), await DocumentDownloadLink.GetAsync(Cut(), "delivery", "d1", "pdf"));
    }

    private sealed class CutLine(int kind) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw (kind == 0 ? new HttpRequestException("TypeError: Failed to fetch") : new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout"));
    }

    // ── 문서 내보내기 권한 정리 — 발행한 계산서가 없는 거래명세서 ──

    /// <summary>「이 거래명세서로 발행한 계산서가 있나」에만 답하는 가짜 연결.</summary>
    private static ApprovalLinkOrderTests.ScriptDb InvoiceDb(bool issued) => new(sql =>
    {
        if (!sql.Contains("FROM tax_invoices", StringComparison.Ordinal)) throw new InvalidOperationException("시험 — 뜻밖의 읽기");
        var t = new DataTable { Columns = { { "n", typeof(int) } } };
        if (issued) t.Rows.Add(1);
        return t;
    });

    [Theory(DisplayName = "문서 내보내기 권한 정리 🔴 발행한 계산서가 없으면 「거래명세서」 조회도 함께 보고, 있으면 「세금계산서」만 본다(다섯 문이 같다)")]
    [InlineData("tax-invoice")]
    [InlineData("tax_invoice")]
    [InlineData("invoice-exempt")]
    [InlineData("invoice_exempt")]
    public async Task 발행_전_계산서(string type)
    {
        var tax = Only("TAX_INVOICE:view", "TAX_INVOICE:export");
        var both = Only("TAX_INVOICE:view", "TAX_INVOICE:export", "DELIVERY:view");
        var wrong = new List<string>();
        foreach (var issued in new[] { true, false })
        {
            var db = InvoiceDb(issued);
            using var host = await StartDocumentHostAsync(db: db);
            using var client = host.GetTestClient();
            foreach (var door in SendDoors)
                foreach (var (user, want) in new[]
                {
                    ("owner", DoorPassedStatus), ("full", DoorPassedStatus), (both, DoorPassedStatus), (tax, issued ? DoorPassedStatus : 403),
                    (Only("TAX_INVOICE:view", "TAX_INVOICE:export", "DELIVERY:export"), issued ? DoorPassedStatus : 403),
                    (Only("DELIVERY:view", "DELIVERY:export"), 403), (Only("TAX_INVOICE:view", "DELIVERY:view", "DELIVERY:export"), 403)
                })
                {
                    db.AskedDeliveries.Clear();
                    var (got, body) = await ExportAsync(client, door, type, user, id: "no-7", query: "id=other&documentId=other&deliveryId=other");
                    if (got != want) wrong.Add($"발행 {issued} · {door} · {user} → {got} (기대 {want})");
                    if (user == tax && !db.AskedDeliveries.SequenceEqual(new[] { "no-7" })) wrong.Add($"발행 {issued} · {door} — 받은 번호로 보지 않았다: {string.Join(',', db.AskedDeliveries)}");
                    if (user == tax && want == 403 && got == 403)
                        Assert.Equal("발행한 계산서가 없는 문서입니다. 대표님께 「권한 설정」에서 「거래명세서」의 조회도 켜 달라고 말씀해 주세요.", MessageOf(body));
                }
        }

        Assert.True(wrong.Count == 0, $"{type} 틀린 칸 {wrong.Count}:\n" + string.Join("\n", wrong));
    }

    [Fact(DisplayName = "문서 내보내기 권한 정리 🔴 발행했는지 확인하지 못하면 열지 않는다 · 다른 문서는 발행 여부를 묻지 않는다")]
    public async Task 발행_여부를_못_읽으면_닫힘()
    {
        var broken = new ApprovalLinkOrderTests.ScriptDb(_ => throw new InvalidOperationException("시험"));
        using var host = await StartDocumentHostAsync(db: broken);
        using var client = host.GetTestClient();
        foreach (var door in SendDoors)
        {
            var (status, body) = await ExportAsync(client, door, "tax_invoice", Only("TAX_INVOICE:view", "TAX_INVOICE:export"));
            Assert.Equal(403, status);
            Assert.Contains("확인하지 못했습니다", MessageOf(body), StringComparison.Ordinal);
            Assert.Equal(DoorPassedStatus, (await ExportAsync(client, door, "quotation", Only("QUOTATION:view", "QUOTATION:export"))).Status);
        }
    }

    private static HttpClient Answer(HttpStatusCode status, string body) => new(new FixedAnswer(status, body)) { BaseAddress = new Uri("http://gate.local/") };

    private sealed class FixedAnswer(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") });
    }
}
