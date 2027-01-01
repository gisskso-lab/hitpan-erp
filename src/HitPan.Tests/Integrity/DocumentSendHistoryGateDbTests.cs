using System.Data;
using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Dapper;
using HitPan.API.Controllers;
using HitPan.API.Middleware;
using HitPan.Application.DTOs.Settings;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261230 결함 98 — 문서 내보내기 권한 정리. 출하 DDL 로 만든 격리 DB 와 진짜 권한 표 · 메일 · 팩스 · 문서 그리기 서비스에 실제 요청을 보낸다.
/// </summary>
/// <remarks>메일 · 팩스를 실제로 내보내지는 않는다(기록 읽기와 문서 그리기만). 한 연결을 차례로 쓴다(#16).</remarks>
[Collection("DeviceAndKeyGate")]
public sealed class DocumentSendHistoryGateDbTests : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private const string UserHeader = "X-Gate-User";
    private const string TenantHeader = "X-Gate-Tenant";
    private readonly LegacyBalanceMatchDbFixture _fx;
    private readonly string T = Guid.NewGuid().ToString();

    public DocumentSendHistoryGateDbTests(LegacyBalanceMatchDbFixture fx) => _fx = fx;

    [Theory(DisplayName = "98-6 🔴 보낸 기록 — 볼 수 있는 종류만 빠짐없이 나온다")]
    [InlineData("email")]
    [InlineData("fax")]
    public async Task History_OnlyViewableKinds(string where)
    {
        await using var db = await OpenAsync(nameof(History_OnlyViewableKinds));
        if (db is null) return;
        await SeedAsync(db, where, T, "quotation", 2, minutesAgo: 1000);
        await SeedAsync(db, where, T, "partner_notice", 1, minutesAgo: 900);
        await SeedAsync(db, where, T, "old_kind", 1, minutesAgo: 890);
        await SeedAsync(db, where, T, "sales_return", 1, minutesAgo: 880);
        await SeedAsync(db, where, T, "delivery", 150, minutesAgo: 10);
        await SeedAsync(db, where, T, "payslip", 3, minutesAgo: 5);
        await SeedAsync(db, where, Guid.NewGuid().ToString(), "quotation", 4, minutesAgo: 1);
        await GrantAsync(db, "u-quote", "QUOTATION", view: true);
        await GrantAsync(db, "u-export", "QUOTATION", view: false, export: true);
        await GrantAsync(db, "u-pay", "PAYROLL", view: true);
        await GrantAsync(db, "u-sale", "DELIVERY", view: true);

        using var host = await StartAsync(db);
        using var client = host.GetTestClient();
        Assert.Equal(new[] { "partner_notice", "quotation", "quotation" }, await KindsAsync(client, where, "u-quote"));
        Assert.Equal(new[] { "quotation", "quotation" }, await KindsAsync(client, where, "u-quote", "quotation"));
        Assert.Equal(new[] { "partner_notice" }, await KindsAsync(client, where, "u-none"));
        Assert.Equal(new[] { "partner_notice" }, await KindsAsync(client, where, "u-export"));
        Assert.Equal(new[] { "partner_notice", "payslip", "payslip", "payslip" }, await KindsAsync(client, where, "u-pay"));

        var sale = await KindsAsync(client, where, "u-sale", limit: 500);
        Assert.Equal((150, 1, 1, 152), (sale.Count(k => k == "delivery"), sale.Count(k => k == "sales_return"), sale.Count(k => k == "partner_notice"), sale.Count));

        // 대표는 앞과 똑같다 — 목록에 없는 옛 종류까지 모두, 새것부터
        var owner = await KindsAsync(client, where, "owner", limit: 500);
        Assert.Equal(158, owner.Count);
        Assert.Contains("old_kind", owner);
        Assert.Equal(100, (await KindsAsync(client, where, "owner")).Count);
        Assert.Equal(new[] { "old_kind" }, await KindsAsync(client, where, "owner", "old_kind"));
    }

    [Theory(DisplayName = "98-6 🔴 보낸 기록 — 종류를 적어 물을 때의 확인")]
    [InlineData("payslip")]
    [InlineData("PAYSLIP")]
    [InlineData("Delivery")]
    [InlineData("old_kind")]
    public async Task History_AskByKind(string kind)
    {
        await using var db = await OpenAsync(nameof(History_AskByKind));
        if (db is null) return;
        await GrantAsync(db, "u-quote", "QUOTATION", view: true);
        using var host = await StartAsync(db);
        using var client = host.GetTestClient();
        foreach (var where in new[] { "email", "fax" })
        {
            await SeedAsync(db, where, T, kind.ToLowerInvariant(), 2, minutesAgo: 5);
            Assert.Equal(403, (await GetAsync(client, $"/api/{where}/history?documentType={kind}", "u-quote")).Status);
        }
    }

    [Fact(DisplayName = "98-7 문서 그리기 — 두 칸이 켜진 직원은 앞과 똑같이 받는다")]
    public async Task Preview_SamePaper()
    {
        await using var db = await OpenAsync(nameof(Preview_SamePaper));
        if (db is null) return;
        var partner = Guid.NewGuid().ToString();
        var receipt = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO partners (partner_id, tenant_id, partner_code, partner_name, partner_type, is_active, created_at, updated_at)
            VALUES (@P, @T, 'G98P', 'GATEPARTNER98', 'supplier', 1, NOW(6), NOW(6));
            INSERT INTO purchase_receipts (receipt_id, tenant_id, receipt_no, partner_id, receipt_date, source_type, status, total_amount, vat_amount, created_at)
            VALUES (@R, @T, 'GATE98RCV', @P, '2026-12-30', 'direct', 'confirmed', 1000, 100, NOW(6));
            """, new { P = partner, T, R = receipt });
        await GrantAsync(db, "u-buy", "PURCHASE", view: true, export: true);
        await GrantAsync(db, "u-view", "PURCHASE", view: true);
        await GrantAsync(db, "u-quote", "QUOTATION", view: true, export: true);

        using var host = await StartAsync(db);
        using var client = host.GetTestClient();
        string Url(string kind) => $"/api/email/preview-pdf?documentType={kind}&documentId={receipt}";

        foreach (var user in new[] { "owner", "u-buy" })
        {
            var ok = await GetAsync(client, Url("purchase_receipt"), user);
            Assert.Equal(200, ok.Status);
            Assert.Contains("GATE98RCV", TextOf(ok.Bytes), StringComparison.Ordinal);
            Assert.Contains("GATEPARTNER98", TextOf(ok.Bytes), StringComparison.Ordinal);
        }

        Assert.Equal(403, (await GetAsync(client, Url("purchase_receipt"), "u-view")).Status);
        Assert.Equal(403, (await GetAsync(client, Url("purchase_receipt"), "u-quote")).Status);
        var cross = await GetAsync(client, Url("quotation"), "u-quote");
        Assert.Equal(200, cross.Status);
        Assert.DoesNotContain("GATE98RCV", TextOf(cross.Bytes), StringComparison.Ordinal);
        Assert.DoesNotContain("GATEPARTNER98", TextOf(cross.Bytes), StringComparison.Ordinal);
    }

    [Theory(DisplayName = "문서 내보내기 권한 정리 — 발행한 계산서가 있는지를 진짜 표로 본다(없음 · 취소됨 · 반품의 마이너스 · 다른 회사 것은 발행한 것이 아니다)")]
    [InlineData("none", 403)]
    [InlineData("canceled", 403)]
    [InlineData("sales_return", 403)]
    [InlineData("other_company", 403)]
    [InlineData("issued", 200)]
    public async Task Preview_InvoiceNeedsDeliveryViewUntilIssued(string kind, int want)
    {
        await using var db = await OpenAsync(nameof(Preview_InvoiceNeedsDeliveryViewUntilIssued));
        if (db is null) return;
        var (partner, delivery) = (Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
        await db.ExecuteAsync("""
            INSERT INTO partners (partner_id, tenant_id, partner_code, partner_name, partner_type, is_active, created_at, updated_at)
            VALUES (@P, @T, 'GDOCP', 'GATEBUYER', 'customer', 1, NOW(6), NOW(6));
            INSERT INTO sales_deliveries (delivery_id, tenant_id, delivery_no, partner_id, delivery_date, source_type, status, total_amount, vat_amount, created_at, updated_at)
            VALUES (@D, @T, 'GATEDLV1', @P, '2026-12-30', 'direct', 'confirmed', 1000, 100, NOW(6), NOW(6));
            """, new { P = partner, T, D = delivery });
        if (kind != "none")
            await db.ExecuteAsync("""
                INSERT INTO tax_invoices (invoice_id, tenant_id, delivery_id, invoice_no, issued_at, issued_by, amount_total, vat_total, status, source_type, source_id)
                VALUES (UUID(), @Owner, @D, 'GATEINV1', '2026-12-30', 'u', 1000, 100, @Status, @Source, NULL)
                """, new { Owner = kind == "other_company" ? Guid.NewGuid().ToString() : T, D = delivery, Status = kind == "canceled" ? "canceled" : "issued", Source = kind == "sales_return" ? "sales_return" : null });
        await GrantAsync(db, "u-tax", "TAX_INVOICE", view: true, export: true);
        await GrantAsync(db, "u-both", "TAX_INVOICE", view: true, export: true);
        await GrantAsync(db, "u-both", "DELIVERY", view: true);

        using var host = await StartAsync(db);
        using var client = host.GetTestClient();
        var url = $"/api/email/preview-pdf?documentType=tax_invoice&documentId={delivery}";
        Assert.Equal(want, (await GetAsync(client, url, "u-tax")).Status);
        foreach (var user in new[] { "u-both", "owner" }) Assert.Equal(200, (await GetAsync(client, url, user)).Status);
    }

    // ── 도우미 ──────────────────────────────────────────────────────

    private async Task<MySqlConnection?> OpenAsync(string gate)
    {
        if (!_fx.Available) { DbGateEnvironment.SkipOrFail("DocumentSendHistoryGate " + gate); return null; }
        var db = new MySqlConnection(_fx.DbConnString());
        await db.OpenAsync();
        return db;
    }

    private static string TextOf(byte[] pdf)
    {
        using var read = UglyToad.PdfPig.PdfDocument.Open(pdf);
        return string.Join("\n", read.GetPages().Select(p => p.Text));
    }

    private Task GrantAsync(MySqlConnection db, string user, string menu, bool view, bool export = false) =>
        db.ExecuteAsync("""
            INSERT INTO user_permissions (perm_id, tenant_id, user_id, menu_code, can_view, can_create, can_update, can_delete, can_export)
            VALUES (UUID(), @T, @User, @Menu, @View, 0, 0, 0, @Export)
            """, new { T, User = user, Menu = menu, View = view, Export = export });

    private static async Task SeedAsync(MySqlConnection db, string where, string tenant, string kind, int count, int minutesAgo)
    {
        var rows = Enumerable.Range(0, count).Select(i => new
        {
            Id = Guid.NewGuid().ToString(), T = tenant, Kind = kind, No = kind + i.ToString(CultureInfo.InvariantCulture),
            At = new DateTime(2026, 12, 30, 12, 0, 0).AddMinutes(-minutesAgo).AddSeconds(-i)
        });
        await db.ExecuteAsync(where == "email"
            ? """
              INSERT INTO email_send_history (email_id, tenant_id, sent_at, document_type, document_no, recipient_email, subject, status)
              VALUES (@Id, @T, @At, @Kind, @No, 'a@b.c', 's', 'sent')
              """
            : """
              INSERT INTO fax_send_history (fax_id, tenant_id, sent_at, document_type, document_no, recipient_fax_no, status)
              VALUES (@Id, @T, @At, @Kind, @No, '02-000-0000', 'sent')
              """, rows);
    }

    private async Task<(int Status, byte[] Bytes)> GetAsync(HttpClient client, string url, string user)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Add(UserHeader, user);
        req.Headers.Add(TenantHeader, T);
        using var res = await client.SendAsync(req);
        return ((int)res.StatusCode, await res.Content.ReadAsByteArrayAsync());
    }

    private async Task<List<string>> KindsAsync(HttpClient client, string where, string user, string? kind = null, int? limit = null)
    {
        var (status, bytes) = await GetAsync(client, $"/api/{where}/history?documentType={kind}" + (limit is null ? "" : $"&limit={limit}"), user);
        Assert.Equal(200, status);
        return JsonDocument.Parse(bytes).RootElement.EnumerateArray()
            .Select(r => r.GetProperty("documentType").GetString()!).OrderBy(k => k, StringComparer.Ordinal).ToList();
    }

    private static async Task<IHost> StartAsync(MySqlConnection db)
    {
        var forms = new Mock<IFormTemplateService>();
        forms.Setup(f => f.GetDefaultAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((FormTemplateDto?)null);
        return await new HostBuilder().ConfigureWebHost(web =>
        {
            web.UseTestServer();
            web.ConfigureServices(services =>
            {
                services.AddLogging();
                services.AddRouting();
                services.AddAuthentication("gate").AddScheme<AuthenticationSchemeOptions, AuthHandler>("gate", _ => { });
                services.AddAuthorization(o =>
                {
                    foreach (var name in new[] { "SalesOnly", "SalesManager", "PurchaseOnly", "TenantOnly" }) o.AddPolicy(name, p => p.RequireAuthenticatedUser());
                    o.AddPolicy("TenantAdminOnly", p => p.RequireClaim("account_type", "tenant_admin"));
                });
                services.AddControllers().AddApplicationPart(typeof(EmailController).Assembly);
                services.AddScoped<CurrentTenant>();
                services.AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<CurrentTenant>());
                services.AddSingleton<IDbConnection>(_ => db);
                services.AddScoped<IPermissionService, PermissionService>();
                services.AddSingleton(Mock.Of<IPasswordEncryptor>());
                services.AddSingleton(forms.Object);
                services.AddScoped<IPdfRenderService, PdfRenderService>();
                services.AddScoped<IEmailService, EmailService>();
                services.AddScoped<IFaxService, FaxService>();
            });
            web.Configure(app =>
            {
                app.UseRouting();
                app.UseAuthentication();
                app.UseAuthorization();
                app.UseMiddleware<TenantMiddleware>();
                app.UseEndpoints(e => e.MapControllers());
            });
        }).StartAsync();
    }

    private sealed class AuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
    {
        public AuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder) : base(options, logger, encoder) { }

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var user = Request.Headers[UserHeader].ToString();
            var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim("account_type", user == "owner" ? "tenant_admin" : "tenant_user"),
                new Claim("tenant_id", Request.Headers[TenantHeader].ToString()),
                new Claim("user_id", user),
                new Claim(ClaimTypes.NameIdentifier, user),
            }, "gate"));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, "gate")));
        }
    }
}
