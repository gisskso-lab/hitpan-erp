using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HitPan.Backoffice.API.Controllers;
using HitPan.Backoffice.API.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Primitives;
using Xunit;

namespace HitPan.Tests;

/// <summary>
/// 20261225작6 — 정식 이후로 결재된 대리점 신청 입구를 서버에서 닫음(DC-345).
///
/// <para>바른 값으로 불러도 표 · 계약서 · 메일에 닿지 않고 안내 글만 나오는지를 대역이 부름을 세어 잰다.
/// DB 는 쓰지 않는다: 접속 문자열을 <b>읽는 것 자체</b>를 세므로 0 이면 표에도 닿을 수 없다.
/// 실제 표가 0줄인 것은 MySQL 8 잡의 <c>BackofficeResellerMailTruthGateTests</c> E-1 첫머리가 센다.</para>
/// </summary>
[Collection(HitPan.Tests.Integrity.BoSignupTenantKeyGateCollection.Name)]
public sealed class BackofficeResellerApplyClosedGateTests
    : IClassFixture<BackofficeAnonymousAdminApiGate.Factory>
{
    private const string Notice = "대리점 신청은 정식 출시 뒤에 받습니다";

    private readonly BackofficeAnonymousAdminApiGate.Factory _factory;

    public BackofficeResellerApplyClosedGateTests(BackofficeAnonymousAdminApiGate.Factory factory) =>
        _factory = factory;

    [Fact(DisplayName = "작6-1 바른 값으로 불러도 표 · 계약서 · 메일에 닿지 않고 안내 글만 나온다")]
    public async Task 닫힌_입구는_안내_글만_돌려준다()
    {
        var config = new CountingConfiguration();
        var mail = new CountingSender();
        var pdf = new CountingPdf();
        var controller = new ResellerApplicationController(
            config, mail, pdf, NullLogger<ResellerApplicationController>.Instance);

        var res = Assert.IsType<ObjectResult>(await controller.Submit(ValidRequest(), default));

        Assert.Equal(410, res.StatusCode);
        var body = JsonSerializer.SerializeToElement(res.Value);
        Assert.False(body.GetProperty("success").GetBoolean());
        Assert.Equal(Notice, body.GetProperty("message").GetString());
        Assert.Equal(0, config.Reads);
        Assert.Equal(0, pdf.Calls);
        Assert.Equal(0, mail.Calls);
    }

    [Fact(DisplayName = "작6-2 대조군 — 다시 연 상태에서는 같은 값이 표 접속까지 간다")]
    public async Task 다시_연_상태에서는_접수_코드가_돈다()
    {
        // 이것이 없으면 위 시험의 「부름 0」 이 값이 틀려서 0 인 것과 구분되지 않는다.
        var config = new CountingConfiguration();
        var controller = new ResellerApplicationController(
            config, new CountingSender(), new CountingPdf(),
            NullLogger<ResellerApplicationController>.Instance)
        { IsClosed = false };

        var res = Assert.IsType<ObjectResult>(await controller.Submit(ValidRequest(), default));

        // 접속 문자열이 빈 대역이라 표 앞에서 멈춘다(실제 접속 0).
        Assert.Equal(500, res.StatusCode);
        Assert.True(config.Reads > 0, "접수 코드가 표 접속까지 가지 않았다 — 시험 값이 앞 검사에서 걸렸다.");
    }

    [Fact(DisplayName = "작6-3 실제 요청으로도 410 과 안내 글이 나온다")]
    public async Task 실제_요청도_안내_글을_받는다()
    {
        // 신청 화면이 보내는 길 그대로: 로그인 없이 POST → 답의 message 를 화면이 보여 준다.
        using var http = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var res = await http.PostAsJsonAsync("api/backoffice/reseller-applications", ValidRequest());

        Assert.Equal(HttpStatusCode.Gone, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(body.GetProperty("success").GetBoolean());
        Assert.Equal(Notice, body.GetProperty("message").GetString());
    }

    private static ResellerApplicationController.ApplyRequest ValidRequest() => new()
    {
        CompanyName = "닫힘상사",
        BizNo = "1234567891", // 검산을 지나는 가짜 번호(연속 숫자)
        CeoName = "대표",
        ContactName = "담당",
        Phone = "010-0000-0000",
        Email = "reseller-gate@example.invalid",
        AgreeTerms = true,
        AgreePrivacy = true,
    };

    /// <summary>설정을 읽은 횟수를 세는 대역 — 값은 언제나 비어 있어 어디에도 접속하지 못한다.</summary>
    private sealed class CountingConfiguration : IConfiguration
    {
        private readonly IConfiguration _empty = new ConfigurationBuilder().Build();
        public int Reads { get; private set; }

        public string? this[string key]
        {
            get { Reads++; return null; }
            set => throw new NotSupportedException();
        }

        public IConfigurationSection GetSection(string key) { Reads++; return _empty.GetSection(key); }
        public IEnumerable<IConfigurationSection> GetChildren() { Reads++; return _empty.GetChildren(); }
        public IChangeToken GetReloadToken() => _empty.GetReloadToken();
    }

    private sealed class CountingSender : IEmailSender
    {
        public int Calls { get; private set; }

        public Task<bool> SendAsync(string toEmail, string subject, string htmlBody, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(true);
        }

        public Task<bool> SendWithAttachmentAsync(
            string toEmail, string subject, string htmlBody,
            byte[] attachment, string attachmentFileName, string attachmentMimeType,
            CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(true);
        }
    }

    private sealed class CountingPdf : IContractPdfGenerator
    {
        public int Calls { get; private set; }

        public byte[] CreateResellerContract(ResellerContractInput input)
        {
            Calls++;
            return new byte[] { 1 };
        }
    }
}
