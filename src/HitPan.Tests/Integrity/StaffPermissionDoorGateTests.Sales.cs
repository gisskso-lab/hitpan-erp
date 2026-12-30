using System.Reflection;
using System.Text.Json;
using HitPan.API.Authorization;
using HitPan.API.Controllers;
using HitPan.Application.DTOs.Bom;
using HitPan.Application.DTOs.Chatbot;
using HitPan.Application.DTOs.Partner;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Application.Services.Ai;
using HitPan.Application.Services.Ai.Tools;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>🔴 20261230 결함 97 — 판매 · 계산서 · 재고 · 업체 특별단가의 권한 확인(DB 불필요). 문 전수는 G-1 · G-2 · G-13 이 함께 본다.</summary>
public sealed partial class StaffPermissionDoorGateTests
{
    private const string Confirm = "POST /api/sales/deliveries/x1/confirm";
    private const string CancelSale = "POST /api/sales/deliveries/x1/cancel";
    private const string CancelReturn = "POST /api/sales/returns/x1/cancel";
    private const string Issue = "POST /api/sales/tax-invoices";
    private const string CreditNote = "POST /api/sales/tax-invoices/credit-notes";
    private const string CancelInvoice = "POST /api/sales/tax-invoices/x1/cancel";
    private const string SaveSale = "POST /api/sales/deliveries";
    private const string Prices = "/api/partners/x1/special-prices";

    [Theory(DisplayName = "97-2 · 97-3 · 97-4 · 97-11 🔴 실제 요청 — 켠 칸의 일만 되고 옆 일은 403(역할 이름은 상관없음)")]
    [InlineData("DELIVERY:view", "GET /api/sales/deliveries", SaveSale)]
    [InlineData("DELIVERY:create", SaveSale, Confirm, Issue, CreditNote)]
    [InlineData("DELIVERY:update", Confirm, Issue, CreditNote, CancelSale, CancelReturn, CancelInvoice)]
    [InlineData("DELIVERY:delete", CancelSale + "|" + CancelReturn, CancelInvoice, Confirm, Issue)]
    [InlineData("TAX_INVOICE:create", Issue + "|" + CreditNote, Confirm, CancelInvoice, "GET /api/sales/deliveries")]
    [InlineData("TAX_INVOICE:delete", CancelInvoice, Issue, CancelSale)]
    [InlineData("TAX_INVOICE:view", "GET /api/sales/tax-invoices", "GET /api/sales/deliveries", Issue)]
    [InlineData("STOCK:view", "GET /api/stock/balance|GET /api/reports/stock-status", "POST /api/stock/adjust", "POST /api/stock/transfer")]
    [InlineData("PURCHASE:update", "POST /api/purchase/returns/x1/confirm", "POST /api/purchase/returns/x1/cancel")]
    [InlineData("PURCHASE:delete", "POST /api/purchase/returns/x1/cancel", "POST /api/purchase/returns/x1/confirm")]
    [InlineData("PARTNER:update", "POST " + Prices + "|GET " + Prices + "|GET /api/partners/x1/master-special-prices",
        "DELETE " + Prices + "/i1", "POST /api/partners", "PUT /api/partners/x1", "DELETE /api/partners/x1", "POST /api/partners/x1/master-special-prices", "DELETE /api/partners/master-special-prices/p1", "GET /api/partners/x1/price-hint/i1")]
    [InlineData("PARTNER:delete", "DELETE " + Prices + "/i1|GET " + Prices + "|GET /api/partners/x1/master-special-prices",
        "POST " + Prices, "POST /api/partners", "PUT /api/partners/x1", "DELETE /api/partners/x1", "POST /api/partners/x1/master-special-prices", "DELETE /api/partners/master-special-prices/p1")]
    public async Task 한_칸으로_되는_일과_안_되는_일(string slot, string open, params string[] closed)
    {
        using var host = await StartHostAsync();
        using var client = host.GetTestClient();
        foreach (var (door, want) in open.Split('|').Select(d => (d, DoorPassedStatus)).Concat(closed.Select(d => (d, 403))))
        {
            var (verb, url) = (door.Split(' ')[0], door.Split(' ')[1]);
            Assert.Equal((door, DoorPassedStatus), (door, await CallAsync(client, verb, url, "owner", "TenantAdmin")));
            foreach (var role in new[] { "User", "sales_user", "TenantAdmin" })
            {
                Assert.Equal((door, role, want), (door, role, await CallAsync(client, verb, url, OnlyPrefix + slot, role)));
                Assert.Equal((door, role, 403), (door, role, await CallAsync(client, verb, url, "none", role)));
            }
        }
    }

    [Fact(DisplayName = "97-6 앞단 🔴 BOM 화면의 발주 — 「BOM」 등록만으로는 403, 「발주서」 등록까지 있어야 지난다 · 생산과 해체는 「BOM」 등록만으로 그대로")]
    public async Task BOM_화면의_발주_문()
    {
        using var host = await StartHostAsync();
        using var client = host.GetTestClient();
        Assert.Equal(403, await CallAsync(client, "POST", "/api/bom/alerts/x1/order", OnlyPrefix + "BOM:create", "sales_user"));
        Assert.Equal(403, await CallAsync(client, "POST", "/api/bom/alerts/x1/order", OnlyPrefix + "PURCHASE_ORDER:create", "sales_user"));
        Assert.Equal(DoorPassedStatus, await CallAsync(client, "POST", "/api/bom/alerts/x1/order", OnlyPrefix + "BOM:create+PURCHASE_ORDER:create", "User"));
        foreach (var url in new[] { "/api/bom/assemble", "/api/bom/disassemble" })
            Assert.Equal(DoorPassedStatus, await CallAsync(client, "POST", url, OnlyPrefix + "BOM:create", "User"));
    }

    [Fact(DisplayName = "97-1 🔴 판매손익 — 닫힌 채이고, 다시 열면 「거래명세서」와 「매입명세서」 조회가 둘 다 있어야 한다")]
    public async Task 판매손익은_닫힌_채_두_칸()
    {
        var method = typeof(ReportController).GetMethod(nameof(ReportController.GetSalesProfitability))!;
        Assert.NotNull(method.GetCustomAttribute<NonActionAttribute>());
        Assert.Equal(new[] { "DELIVERY:view", "PURCHASE:view" }, method.GetCustomAttributes<RequirePermissionAttribute>()
            .Select(a => string.Join(":", a.Arguments!)).OrderBy(x => x, StringComparer.Ordinal));

        using var host = await StartHostAsync();
        using var client = host.GetTestClient();
        Assert.Equal(404, await CallAsync(client, "GET", "/api/reports/sales-profitability", "owner", "TenantAdmin"));
    }

    [Theory(DisplayName = "97 조건 4 🔴 거절 글 — 403 과 함께 켜야 할 줄 · 칸의 이름을 우리말로 준다(코드 이름 · 영어 0)")]
    [InlineData("GET", "/api/sales/tax-invoices", "볼 권한이 없습니다. 대표님께 「권한 설정」에서 「세금계산서」 조회를 켜 달라고 말씀해 주세요.")]
    [InlineData("POST", "/api/sales/tax-invoices", "이 일을 할 권한이 없습니다. 대표님께 「권한 설정」에서 「세금계산서」 등록을 켜 달라고 말씀해 주세요.")]
    [InlineData("POST", "/api/sales/deliveries/x1/confirm", "이 일을 할 권한이 없습니다. 대표님께 「권한 설정」에서 「거래명세서」 수정을 켜 달라고 말씀해 주세요.")]
    [InlineData("DELETE", "/api/partners/x1/special-prices/i1", "이 일을 할 권한이 없습니다. 대표님께 「권한 설정」에서 「업체마스터」 삭제를 켜 달라고 말씀해 주세요.")]
    [InlineData("GET", "/api/partners/x1/price-hint/i1", "볼 권한이 없습니다. 대표님께 「권한 설정」에서 「견적서」 조회, 「수주서」 조회, 「거래명세서」 조회, 「발주서」 조회, 「매입명세서」 조회 가운데 하나를 켜 달라고 말씀해 주세요.")]
    public async Task 거절_글(string verb, string url, string expected)
    {
        using var host = await StartHostAsync();
        using var client = host.GetTestClient();
        using var req = new HttpRequestMessage(new HttpMethod(verb), url);
        req.Headers.Add(UserHeader, "none");
        req.Headers.Add(RoleHeader, "sales_user");
        using var res = await client.SendAsync(req);
        Assert.Equal(403, (int)res.StatusCode);
        var body = await res.Content.ReadAsStringAsync();
        Assert.Equal(expected, JsonDocument.Parse(body).RootElement.GetProperty("message").GetString());
        Assert.Equal(expected, HitPan.Web.Services.ApiErrorText.Extract(body, 403)); // 화면이 읽는 길로도 그대로다
    }

    [Fact(DisplayName = "97 조건 4 🔴 거절 글 — 서버가 보는 모든 줄과 칸에 우리말 이름이 있다")]
    public void 모든_칸에_이름이_있다()
    {
        foreach (var slot in ApiDoor.ReadAll().SelectMany(d => d.Slots).Distinct(StringComparer.Ordinal))
        {
            var text = PermissionDenied.Text((slot.Split(':')[0], slot.Split(':')[1]));
            Assert.Contains("「권한 설정」에서 「", text, StringComparison.Ordinal);
            Assert.DoesNotMatch("[A-Za-z_]{4,}", text);
        }
    }

    [Theory(DisplayName = "97 하나라도 표식 — 모르는 줄 · 모르는 동작 · 빈 목록은 만들 때 바로 터진다")]
    [InlineData("QUOTATION:veiw")]
    [InlineData("QUOTE:view")]
    [InlineData("QUOTATION")]
    [InlineData(null)]
    public void 하나라도_표식_검사(string? slot) =>
        Assert.Throws<ArgumentException>(() => new RequireAnyPermissionAttribute(slot is null ? Array.Empty<string>() : new[] { slot }));

    [Theory(DisplayName = "97 🔴 단가 참고값 — 판 값은 견적 · 수주 · 명세서, 산 값은 발주 · 매입 가운데 하나의 조회")]
    [InlineData("QUOTATION", true, false)]
    [InlineData("SALES_ORDER", true, false)]
    [InlineData("DELIVERY", true, false)]
    [InlineData("PURCHASE_ORDER", false, true)]
    [InlineData("PURCHASE", false, true)]
    [InlineData("STOCK", false, false)]
    public async Task 단가_참고값(string menu, bool sales, bool purchase)
    {
        foreach (var (user, isPurchase, open) in new[] { (OnlyPrefix + menu + ":view", false, sales), (OnlyPrefix + menu + ":view", true, purchase), ("owner", false, true), ("owner", true, true) })
        {
            var svc = new Mock<IPartnerService>();
            svc.Setup(s => s.GetPriceHintAsync("p1", "i1", Tenant, isPurchase, It.IsAny<CancellationToken>())).ReturnsAsync(new PriceHintDto());
            var sut = new PartnerController(svc.Object, PermissionTable().Object, NullLogger<PartnerController>.Instance) { ControllerContext = Ctx(user) };
            var result = await sut.GetPriceHint("p1", "i1", isPurchase, CancellationToken.None);
            Assert.Equal((user, isPurchase, open ? 200 : 403), (user, isPurchase, Assert.IsAssignableFrom<ObjectResult>(result).StatusCode ?? 200));
            svc.Verify(s => s.GetPriceHintAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), open ? Times.Once() : Times.Never());
        }
    }

    [Theory(DisplayName = "97-6 🔴 자동 발주 둘 — 매입 등록 · 수정이 다 있어야 매입까지, 아니면 발주서까지만 하고 까닭을 적는다(지금 까닭이 있으면 그대로)")]
    [InlineData("PURCHASE_ORDER:create", true, false)]
    [InlineData("PURCHASE_ORDER:create+PURCHASE:create", true, false)]
    [InlineData("PURCHASE_ORDER:create+PURCHASE:update", true, false)]
    [InlineData("PURCHASE_ORDER:create+PURCHASE:create+PURCHASE:update", true, true)]
    [InlineData("PURCHASE_ORDER:create", false, false)]
    [InlineData("owner", true, true)]
    public async Task 자동_발주는_권한만큼만(string slots, bool asked, bool receives)
    {
        var user = slots == "owner" ? slots : OnlyPrefix + slots;
        var sales = new Mock<ISalesService>(MockBehavior.Strict);
        sales.Setup(s => s.CreateAutoOrdersAsync(It.IsAny<IReadOnlyList<AutoOrderCandidateDto>>(), Tenant, receives, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<AutoOrderResultDto> { new() { Success = true }, new() { Success = false, Reason = "공급처 없음" } });
        var salesApi = new SalesController(sales.Object) { ControllerContext = Ctx(user) };
        var rows = Assert.IsType<List<AutoOrderResultDto>>(Assert.IsType<OkObjectResult>(
            await salesApi.CreateAutoOrders(new(), asked, PermissionTable().Object, CancellationToken.None)).Value);

        var bom = new Mock<IBomService>(MockBehavior.Strict);
        bom.Setup(s => s.OrderAlertAsync("a1", Tenant, receives, It.IsAny<CancellationToken>())).ReturnsAsync(new OrderAlertResultDto { OrderCreated = true });
        var bomApi = new BomController(bom.Object) { ControllerContext = Ctx(user) };
        var alert = Assert.IsType<OrderAlertResultDto>(Assert.IsType<OkObjectResult>(
            await bomApi.Order("a1", asked, PermissionTable().Object, CancellationToken.None)).Value);

        var skipped = asked && !receives;
        Assert.Equal(skipped ? PermissionDenied.AutoReceiveSkipped : null, rows[0].Reason);
        Assert.Equal("공급처 없음", rows[1].Reason);
        Assert.Equal(skipped ? PermissionDenied.AutoReceiveSkipped : null, alert.ChainSkippedReason);
    }

    [Theory(DisplayName = "97-5 🔴 챗봇의 명세서 초안 — 「거래명세서」 등록을 켠 사람만 만들고, 없으면 도구가 권한이 없다고 답한다(역할 이름은 상관없음)")]
    [InlineData("none", false)]
    [InlineData("only:DELIVERY:view", false)]
    [InlineData("only:DELIVERY:update", false)]
    [InlineData("only:DELIVERY:create", true)]
    [InlineData("owner", true)]
    public async Task 챗봇_초안(string user, bool allowed)
    {
        // ① 컨트롤러가 넘기는 권한 집합
        IReadOnlySet<string>? policies = null;
        var chat = new Mock<IChatbotService>();
        chat.Setup(c => c.AskAsync(It.IsAny<ChatAskRequest>(), Tenant, user, It.IsAny<IReadOnlySet<string>>(), It.IsAny<CancellationToken>()))
            .Callback((ChatAskRequest _, string _, string _, IReadOnlySet<string> p, CancellationToken _) => policies = p)
            .ReturnsAsync(new ChatAnswerDto());
        var ctx = Ctx(user);
        ctx.HttpContext.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
            new[] { new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, "sales_user") }, GateScheme));
        await new ChatbotController(chat.Object, PermissionTable().Object) { ControllerContext = ctx }
            .Ask(new ChatAskRequest { Message = "거래명세서 써줘" }, CancellationToken.None);
        Assert.NotNull(policies);

        // ② 그 집합으로 진짜 엔진과 진짜 초안 도구를 돌린다(바깥 AI 만 대역)
        var sales = new Mock<ISalesService>();
        sales.Setup(s => s.CreateDeliveryAsync(It.IsAny<CreateDeliveryRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync(("d1", "명-1", (string?)null));
        var answers = new List<string>();
        var provider = new Mock<IChatCompletionProvider>();
        provider.Setup(p => p.CompleteWithToolsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<ToolUseMessage>>(), It.IsAny<JsonElement>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string _, IReadOnlyList<ToolUseMessage> m, JsonElement _, CancellationToken _) =>
            {
                if (m.Count > 1) { answers.Add(m[^1].Content.ToString()); return new ToolUseResponse { Succeeded = true, Text = "끝" }; }
                return new ToolUseResponse
                {
                    Succeeded = true, RawAssistantContent = JsonSerializer.SerializeToElement(Array.Empty<object>()),
                    ToolCalls = new[] { new ToolUseCall { Id = "c1", Name = "create_delivery_draft", Input = JsonSerializer.SerializeToElement(new
                        { partnerId = "p1", items = new[] { new { itemName = "가", qty = 1, unitPrice = 100 } } }) } }
                };
            });
        var gate = Mock.Of<IExternalAiGate>(g => g.IsOpenAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()) == Task.FromResult(true));
        var agent = new AiAgentService(provider.Object, new HitpanToolRegistry(new IHitpanTool[] { new CreateDeliveryDraftTool(sales.Object, NullLogger<CreateDeliveryDraftTool>.Instance) }),
            Mock.Of<IAiAgentSystemPrompt>(p => p.Value == "시험"), gate, NullLogger<AiAgentService>.Instance);
        await agent.RunAsync("k", "거래명세서 써줘", Array.Empty<ChatHistoryTurn>(), new ToolContext { TenantId = Tenant, UserId = user, Policies = policies! });

        sales.Verify(s => s.CreateDeliveryAsync(It.IsAny<CreateDeliveryRequest>(), It.IsAny<CancellationToken>()), allowed ? Times.Once() : Times.Never());
        if (!allowed) Assert.Contains("권한이 없습니다", System.Text.RegularExpressions.Regex.Unescape(Assert.Single(answers)), StringComparison.Ordinal);
    }
}
