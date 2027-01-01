using System.Data;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Dapper;
using HitPan.API.Authorization;
using HitPan.API.Controllers;
using HitPan.API.Middleware;
using HitPan.Application.Common;
using HitPan.Application.DTOs.Bom;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Contracts.Sales;
using HitPan.Infrastructure.Persistence;
using HitPan.Infrastructure.Events;
using HitPan.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

// 20261230 결함 97 — 권한 확인. 진짜 문 · 진짜 권한 표 · 진짜 서비스로 업무 흐름이 끊기지 않는지, 켠 만큼만 되는지 본다.
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Fact(DisplayName = "97-8 🔴 견적 → 수주 전환 → 명세서 → 확정은 영업, 발행은 경리 — 각자 자기 칸만 켜도 끝까지 이어진다")]
    public async Task StaffDoor_FullSalesFlow()
    {
        await using var w = await World.OpenAsync(_fx, nameof(StaffDoor_FullSalesFlow));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 10m);
        var sales = await w.StaffAsync("QUOTATION:view+create", "SALES_ORDER:view+create", "DELIVERY:view+create+update");
        var books = await w.StaffAsync("TAX_INVOICE:view+create");
        using var host = await w.DoorHostAsync();

        await Ok(host, sales, "/api/quotations", new CreateQuotationRequest
        {
            PartnerId = w.Partner, QuoteDate = Day, Items = { new QuotationItemDto { ItemId = item, Qty = 3m, UnitPrice = 100m, Amount = 300m, VatAmount = 30m } },
        });
        await Ok(host, sales, $"/api/quotations/{await w.OneAsync("SELECT quote_id FROM quotations WHERE tenant_id = @T")}/convert");
        var order = await w.OneAsync("SELECT order_id FROM sales_orders WHERE tenant_id = @T");
        var line = await w.OneAsync("SELECT order_item_id FROM sales_order_items WHERE tenant_id = @T");
        await Ok(host, sales, "/api/sales/deliveries", w.DoorDelivery(item, order, line));
        var delivery = await w.OneAsync("SELECT delivery_id FROM sales_deliveries WHERE tenant_id = @T");
        Assert.Equal(403, (await PostAsync(host, books, $"/api/sales/deliveries/{delivery}/confirm", new ConfirmDeliveryRequest())).Status);
        await Ok(host, sales, $"/api/sales/deliveries/{delivery}/confirm", new ConfirmDeliveryRequest());
        Assert.Equal(7m, await w.Db.ExecuteScalarAsync<decimal>("SELECT current_qty FROM item_stock WHERE tenant_id = @T", new { w.T }));

        Assert.Equal(403, (await PostAsync(host, sales, "/api/sales/tax-invoices", new IssueTaxInvoiceRequest(delivery, null))).Status);
        Assert.Equal(0L, await w.LiveInvoicesAsync());
        await Ok(host, books, "/api/sales/tax-invoices", new IssueTaxInvoiceRequest(delivery, null));
        Assert.Equal(1L, await w.LiveInvoicesAsync());
    }

    [Fact(DisplayName = "97-8 🔴 「거래명세서」만 켠 직원의 바로 저장 — 수주가 자동으로 따라 생긴다(권한으로 끊기지 않음). 수주를 직접 만들지는 못한다")]
    public async Task StaffDoor_DirectSaleMakesOrder()
    {
        await using var w = await World.OpenAsync(_fx, nameof(StaffDoor_DirectSaleMakesOrder));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 10m);
        var staff = await w.StaffAsync("DELIVERY:create");
        using var host = await w.DoorHostAsync();
        await Ok(host, staff, "/api/sales/deliveries", w.DoorDelivery(item));
        Assert.Equal("1", await w.OneAsync("SELECT COUNT(*) FROM sales_orders o JOIN sales_deliveries d ON d.order_id = o.order_id WHERE o.tenant_id = @T AND o.is_auto = 1"));
        Assert.Equal(403, (await PostAsync(host, staff, "/api/sales/orders", new CreateSalesOrderRequest())).Status);
    }

    [Fact(DisplayName = "97-8 · 97-11 🔴 「거래명세서」 삭제만 켠 직원의 매출취소 — 보내기 전 계산서도 함께 취소된다. 계산서만 따로 취소하지는 못한다")]
    public async Task StaffDoor_CancelSaleTakesInvoice()
    {
        await using var w = await World.OpenAsync(_fx, nameof(StaffDoor_CancelSaleTakesInvoice));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 10m);
        var (delivery, _) = await w.DeliveryAsync(null, null, item, 3m, w.Main);
        await w.ConfirmDeliveryAsync(delivery);
        var invoice = (await w.IssueInvoiceAsync(delivery)).InvoiceId;
        var staff = await w.StaffAsync("DELIVERY:delete");
        using var host = await w.DoorHostAsync();

        Assert.Equal(403, (await PostAsync(host, staff, $"/api/sales/tax-invoices/{invoice}/cancel", new CancelTaxInvoiceRequest("시험"))).Status);
        Assert.Equal(1L, await w.LiveInvoicesAsync());
        await Ok(host, staff, $"/api/sales/deliveries/{delivery}/cancel");
        Assert.Equal(0L, await w.LiveInvoicesAsync());
        Assert.Equal(10m, await w.Db.ExecuteScalarAsync<decimal>("SELECT current_qty FROM item_stock WHERE tenant_id = @T", new { w.T }));
    }

    [Theory(DisplayName = "97-6 🔴 자동 발주 — 「매입명세서」 등록 · 수정이 없으면 발주서까지만(매입 0 · 원장 0 · 까닭), 있으면 매입까지")]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task StaffDoor_AutoOrderStopsAtPermission(bool bom, bool mayReceive)
    {
        await using var w = await World.OpenAsync(_fx, nameof(StaffDoor_AutoOrderStopsAtPermission));
        if (w is null) return;
        var (item, alert) = await w.ShortItemAsync();
        var slots = new List<string> { "BOM:create", "PURCHASE_ORDER:create" };
        if (mayReceive) slots.Add("PURCHASE:create+update");
        var staff = await w.StaffAsync(slots.ToArray());
        using var host = await w.DoorHostAsync();

        var body = bom
            ? await Ok(host, staff, $"/api/bom/alerts/{alert}/order?autoReceive=true")
            : await Ok(host, staff, "/api/sales/auto-orders?autoReceive=true", new List<AutoOrderCandidateDto>
                { new() { ItemId = item, ItemName = "시험 품목", ItemType = "material", PartnerId = w.Partner, PartnerName = "시험 거래처", SuggestedOrderQty = 5m, UnitPrice = 100m } });

        Assert.Equal("1", await w.OneAsync("SELECT COUNT(*) FROM purchase_orders WHERE tenant_id = @T"));
        Assert.Equal(mayReceive ? "1" : "0", await w.OneAsync("SELECT COUNT(*) FROM purchase_receipts WHERE tenant_id = @T AND status = 'confirmed'"));
        Assert.Equal(mayReceive ? "1" : "0", await w.OneAsync("SELECT COUNT(*) FROM purchase_receipts WHERE tenant_id = @T"));
        Assert.Equal(mayReceive ? "1" : "0", await w.OneAsync("SELECT COUNT(*) FROM stock_ledger WHERE tenant_id = @T"));
        Assert.Equal(!mayReceive, System.Text.RegularExpressions.Regex.Unescape(body).Contains(PermissionDenied.AutoReceiveSkipped, StringComparison.Ordinal));
        if (bom) return;

        // 서버의 실제 답을 화면의 판정에 그대로 넣는다 — 매입까지 됐으면 완료 알림 하나 · 「발주서까지만」 0(생산이 이어진다).
        var shown = System.Text.Json.JsonSerializer.Deserialize<List<HitPan.Web.Models.AutoOrderResultModel>>(
            body, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        Assert.Equal(mayReceive, Assert.Single(HitPan.Web.Services.AutoOrderPrompt.ResultNotices(shown, autoReceive: true)).Ok);
        Assert.Equal(mayReceive ? 0 : 1, HitPan.Web.Services.AutoOrderPrompt.OnlyOrdered(shown).Count);
    }

    [Fact(DisplayName = "97-6 🔴 매입할 달이 마감돼 매입에서 막힌 자동 발주 — 발주서는 남고, 화면은 「발주하지 못했습니다」가 아니라 발주서 번호와 까닭을 보인다")]
    public async Task StaffDoor_AutoOrderReceiptBlocked()
    {
        await using var w = await World.OpenAsync(_fx, nameof(StaffDoor_AutoOrderReceiptBlocked));
        if (w is null) return;
        var (item, _) = await w.ShortItemAsync();
        await w.CloseMonthAsync($"{BusinessDate.Today:yyyyMM}");
        var staff = await w.StaffAsync("PURCHASE_ORDER:create", "PURCHASE:create+update");
        using var host = await w.DoorHostAsync();

        var body = await Ok(host, staff, "/api/sales/auto-orders?autoReceive=true", new List<AutoOrderCandidateDto>
            { new() { ItemId = item, ItemName = "시험 품목", ItemType = "material", PartnerId = w.Partner, PartnerName = "시험 거래처", SuggestedOrderQty = 5m, UnitPrice = 100m } });

        Assert.Equal("1", await w.OneAsync("SELECT COUNT(*) FROM purchase_orders WHERE tenant_id = @T"));
        Assert.Equal("0", await w.OneAsync("SELECT COUNT(*) FROM stock_ledger WHERE tenant_id = @T"));
        var shown = System.Text.Json.JsonSerializer.Deserialize<List<HitPan.Web.Models.AutoOrderResultModel>>(
            body, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        var (text, ok) = Assert.Single(HitPan.Web.Services.AutoOrderPrompt.ResultNotices(shown, autoReceive: true));
        Assert.False(ok);
        Assert.StartsWith("발주서 1건을 만들었습니다: " + shown[0].PoNo, text, StringComparison.Ordinal);
        Assert.Contains("매입까지 하지 못했습니다.", text, StringComparison.Ordinal);
        Assert.Single(HitPan.Web.Services.AutoOrderPrompt.OnlyOrdered(shown));
    }

    [Fact(DisplayName = "97-6 🔴 「BOM」 등록만 켠 직원 — 발주는 403 이고 발주서 0, 생산은 그대로 된다")]
    public async Task StaffDoor_BomOnly()
    {
        await using var w = await World.OpenAsync(_fx, nameof(StaffDoor_BomOnly));
        if (w is null) return;
        var (material, alert) = await w.ShortItemAsync();
        await w.StockAsync(material, w.Main, 10m);
        var product = await w.ItemAsync();
        var recipe = Guid.NewGuid().ToString();
        await w.Db.ExecuteAsync("""
            INSERT INTO bom_headers (bom_id, tenant_id, product_item_id, bom_name, is_active) VALUES (@B, @T, @P, '시험 BOM', 1);
            INSERT INTO bom_items (bom_item_id, bom_id, tenant_id, material_item_id, qty) VALUES (UUID(), @B, @T, @M, 2);
            """, new { B = recipe, w.T, P = product, M = material });
        var staff = await w.StaffAsync("BOM:create");
        using var host = await w.DoorHostAsync();

        Assert.Equal(403, (await PostAsync(host, staff, $"/api/bom/alerts/{alert}/order?autoReceive=true")).Status);
        Assert.Equal("0", await w.OneAsync("SELECT COUNT(*) FROM purchase_orders WHERE tenant_id = @T"));
        await Ok(host, staff, "/api/bom/assemble", new BomAssembleDto { BomId = recipe, ProduceQty = 3m });
        Assert.Equal(3m, await w.Db.ExecuteScalarAsync<decimal>("SELECT SUM(current_qty) FROM item_stock WHERE tenant_id = @T AND item_id = @P", new { w.T, P = product }));
    }

    // ── 받침 ────────────────────────────────────────────────────────

    private static async Task<(int Status, string Body)> PostAsync(IHost host, string staff, string url, object? body = null)
    {
        using var client = host.GetTestClient();
        client.DefaultRequestHeaders.Add("X-Staff", staff);
        using var res = await client.PostAsync(url, body is null ? null : JsonContent.Create(body, body.GetType()));
        return ((int)res.StatusCode, await res.Content.ReadAsStringAsync());
    }

    private static async Task<string> Ok(IHost host, string staff, string url, object? body = null)
    {
        var (status, text) = await PostAsync(host, staff, url, body);
        Assert.True(status is >= 200 and < 300, $"{url} → {status} {System.Text.RegularExpressions.Regex.Unescape(text)}");
        return text;
    }

    /// <summary>직원 한 사람. 역할 이름은 늘 같고(User), 켠 칸은 user_permissions 가 말한다.</summary>
    private sealed class StaffAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
    {
        public StaffAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder) : base(options, logger, encoder) { }

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var who = Request.Headers["X-Staff"].ToString().Split('|');
            var (tenant, user) = (who[0], who[1]);
            var id = new ClaimsIdentity(new[]
            {
                new Claim("account_type", who.Length > 2 ? "tenant_admin" : "tenant_user"), new Claim("tenant_id", tenant), new Claim("user_id", user),
                new Claim(ClaimTypes.NameIdentifier, user), new Claim(ClaimTypes.Role, "User"),
            }, Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(id), Scheme.Name)));
        }
    }

    private sealed partial class World
    {
        public async Task<string> OneAsync(string sql) => (await Db.ExecuteScalarAsync<string>(sql, new { T }))!;

        /// <summary>대표 계정.</summary>
        public string Owner() => $"{T}|{Guid.NewGuid()}|owner";

        /// <summary>칸 글 = "DELIVERY:view+create". 돌려주는 값을 그대로 요청에 싣는다.</summary>
        public async Task<string> StaffAsync(params string[] slots)
        {
            var user = Guid.NewGuid().ToString();
            foreach (var slot in slots)
            {
                var on = slot.Split(':')[1].Split('+');
                await Db.ExecuteAsync("INSERT INTO user_permissions (perm_id, tenant_id, user_id, menu_code, can_view, can_create, can_update, can_delete) VALUES (UUID(), @T, @U, @M, @V, @C, @E, @D)",
                    new { T, U = user, M = slot.Split(':')[0], V = on.Contains("view"), C = on.Contains("create"), E = on.Contains("update"), D = on.Contains("delete") });
            }
            return $"{T}|{user}";
        }

        public CreateDeliveryRequest DoorDelivery(string item, string? order = null, string? line = null) => new()
        {
            OrderId = order, PartnerId = Partner, DeliveryDate = Day,
            Items = { new CreateDeliveryItemRequest { OrderItemId = line, ItemId = item, WarehouseId = Main, Qty = 3m, UnitPrice = 100m, SupplyAmount = 300m, VatAmount = 30m } },
        };

        /// <summary>자동 매입까지 켜 둔 사 오는 자재와 그 부족 알림.</summary>
        public async Task<(string Item, string Alert)> ShortItemAsync()
        {
            var (item, alert) = (await CommonJournalGateTests.InsertItemAsync(Db, T, "material"), Guid.NewGuid().ToString());
            await Db.ExecuteAsync("""
                UPDATE items SET auto_order_partner_id = @Partner, auto_receive_on_order = 1, purchase_price = 100, safety_stock = 5 WHERE item_id = @Item;
                INSERT INTO stock_alerts (alert_id, tenant_id, item_id, alert_type, shortage_qty, status) VALUES (@Alert, @T, @Item, 'shortage', 5, 'pending');
                """, new { Partner, Item = item, Alert = alert, T });
            return (item, alert);
        }

        /// <summary>Program.cs 와 같은 모양 — 요청 하나에 연결 하나 · 작업 단위 하나.</summary>
        public Task<IHost> DoorHostAsync(bool sameKey = false, IAuditService? audit = null, Action<IServiceCollection>? more = null) => new HostBuilder().ConfigureWebHost(web =>
        {
            web.UseTestServer();
            web.ConfigureServices(s =>
            {
                s.AddLogging();
                s.AddRouting();
                s.AddAuthentication("staff").AddScheme<AuthenticationSchemeOptions, StaffAuthHandler>("staff", _ => { });
                s.AddAuthorization(o =>
                {
                    o.AddPolicy("TenantOnly", p => p.RequireClaim("account_type", "tenant_admin", "tenant_user"));
                    o.AddPolicy("TenantAdminOnly", p => p.RequireClaim("account_type", "tenant_admin"));
                });
                s.AddControllers().AddApplicationPart(typeof(SalesController).Assembly);
                s.AddScoped<CurrentTenant>();
                s.AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<CurrentTenant>());
                s.AddScoped<IDbConnection>(_ => { var c = new MySqlConnection(_connString); c.Open(); return c; });
                s.AddScoped(sp => new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                        .UseMySql(_connString, new MariaDbServerVersion(new Version(11, 4, 0))).Options,
                    sp.GetRequiredService<ICurrentTenant>(), Mock.Of<IEncryptionService>()));
                s.AddScoped<IUnitOfWork, UnitOfWork>();
                s.AddScoped<IEventPublisher, SyncEventPublisher>();
                s.AddSingleton(audit ?? Mock.Of<IAuditService>());
                s.AddSingleton(Mock.Of<IPartnerService>());
                s.AddScoped<IPermissionService, PermissionService>();
                s.AddScoped<ISalesService, SalesService>();
                s.AddScoped<IPurchaseService, PurchaseService>();
                s.AddScoped<IQuotationService, QuotationService>();
                s.AddScoped<ITaxInvoiceService, TaxInvoiceService>();
                s.AddScoped<IBomService, BomService>();
                s.AddScoped<IStockService, StockService>();
                s.AddScoped<ICollectionService, CollectionService>();
                s.AddScoped<HitPan.API.Services.IDeliveryBatchService, HitPan.API.Services.DeliveryBatchService>();
                more?.Invoke(s);
            });
            web.Configure(app =>
            {
                app.UseRouting();
                app.UseAuthentication();
                app.UseAuthorization();
                app.UseMiddleware<TenantMiddleware>();
                if (sameKey) app.UseMiddleware<IdempotencyMiddleware>();   // 키를 안 보내는 다른 시험은 끈 채로 둔다
                app.UseEndpoints(e => e.MapControllers());
            });
        }).StartAsync();
    }
}
