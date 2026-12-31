using System.Collections;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using HitPan.Web.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261231 — 돈 화면이 「못 읽음」 · 「볼 권한 없음」 · 「정말 0건」을 가른다. 앞에는 서비스가 셋을 모두 빈 값으로 돌려줘
/// 화면에 0이 보이고 그대로 인쇄됐다. 여기서는 서비스를, <c>Screens</c> 에서는 화면을 실제로 그려 본다.
/// </summary>
public sealed partial class ReadFailedIsNotZeroGateTests
{
    private const string Unread = "못 읽음", Denied = "볼 권한 없음";

    /// <summary>정한 답 하나만 주는 서버. 0 이면 연결 끊김이다.</summary>
    private sealed class OneAnswer(int status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => status == 0
                ? throw new HttpRequestException("Failed to fetch")
                : Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }

    /// <summary>서비스의 답 → 화면이 가를 수 있는 셋 가운데 하나.</summary>
    private static string Told(object? answer) => answer switch
    {
        null => Unread,
        ITuple { Length: 3 } t => (bool)t[1]! ? Denied : (bool)t[2]! ? Unread : Told(t[0]),
        ITuple { Length: 2 } t => (bool)t[1]! ? Denied : Told(t[0]),
        ICollection rows => $"{rows.Count}건",
        _ => "0건"   // 한 덩어리(부가세)를 받음
    };

    [Theory(DisplayName = "못 읽은 것과 0 — 서비스가 서버 오류 · 끊김 · 볼 권한 없음 · 정말 0건을 가른다")]
    [InlineData("손익", "[]")]
    [InlineData("매입매출장", "[]")]
    [InlineData("부가세", "{}")]
    [InlineData("매입 전표 목록", "[]")]
    [InlineData("미수 연체", "[]")]
    [InlineData("월마감 상태", "[]")]
    [InlineData("상품 목록", "[]")]
    public async Task Service_TellsThreeApart(string which, string empty)
    {
        async Task<string> AskAsync(int status, string body)
        {
            using var http = new HttpClient(new OneAnswer(status, body)) { BaseAddress = new Uri("http://localhost/") };
            return Told(which switch
            {
                "손익" => (object?)await new FinanceClientService(http).GetProfitAsync(2026),
                "매입매출장" => await new FinanceClientService(http).GetPurchaseSalesLedgerAsync(),
                "부가세" => await new FinanceClientService(http).GetVatAsync(2026, 1),
                "매입 전표 목록" => await new DeliveryService(http, NullLogger<DeliveryService>.Instance).GetPurchaseReceiptListAsync(),
                "미수 연체" => await new PartnerMasterService(http).GetAgingAsync(),
                "월마감 상태" => await new MonthlyClosingService(http).GetStatusAsync(),
                "상품 목록" => await new ItemMasterService(http).GetListWithReasonAsync(null, null),
                _ => throw new ArgumentOutOfRangeException(nameof(which))
            });
        }

        Assert.Equal(
            "403 볼 권한 없음 | 500 못 읽음 | 끊김 못 읽음 | 깨진 답 못 읽음 | 정상 0건",
            $"403 {await AskAsync(403, "")} | 500 {await AskAsync(500, "")} | 끊김 {await AskAsync(0, "")} | 깨진 답 {await AskAsync(200, "<html>")} | 정상 {await AskAsync(200, empty)}");
    }
}
