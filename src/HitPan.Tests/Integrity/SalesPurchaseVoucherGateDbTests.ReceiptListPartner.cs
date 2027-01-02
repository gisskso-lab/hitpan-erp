using System.Net.Http.Json;
using Dapper;
using HitPan.Application.DTOs.Purchase;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace HitPan.Tests.Integrity;

// 20270101 — 매입명세서 목록의 업체 거르기. 진짜 문(주소) · 진짜 서비스 · 진짜 표로, 화면이 보내는 주소 그대로 불러 나온 전표를 본다.
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    private const string Window = "from=2026-11-01&to=2026-11-30";

    [Theory(DisplayName = "매입 목록 🔴 업체를 주면 그 업체의 전표만 — 기간 · 상태와 함께 줘도")]
    [InlineData("", "가-초안, 가-확정, 가-지난달")]
    [InlineData(Window, "가-초안, 가-확정")]
    [InlineData(Window + "&status=draft", "가-초안")]
    public async Task ReceiptList_OnlyThatPartner(string query, string want)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ReceiptList_OnlyThatPartner));
        if (w is null) return;
        var (a, _) = await w.TwoPartnerReceiptsAsync();
        Assert.Equal(want, await w.ReceiptListAsync($"{query}&partnerId={a}"));
    }

    [Theory(DisplayName = "매입 목록 업체를 안 주거나 빈 값이면 전과 같이 모든 업체")]
    [InlineData(Window, "가-초안, 가-확정, 나-초안, 나-확정")]
    [InlineData(Window + "&partnerId=", "가-초안, 가-확정, 나-초안, 나-확정")]
    [InlineData(Window + "&partnerId=%20", "가-초안, 가-확정, 나-초안, 나-확정")]
    [InlineData(Window + "&status=draft", "가-초안, 나-초안")]
    [InlineData(Window + "&includeReturns=true", "가-초안, 가-확정, 나-초안, 나-확정, 가-지난달, 나-지난달")]
    public async Task ReceiptList_NoPartner_Same(string query, string want)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ReceiptList_NoPartner_Same));
        if (w is null) return;
        await w.TwoPartnerReceiptsAsync();
        Assert.Equal(want, await w.ReceiptListAsync(query));
    }

    [Fact(DisplayName = "매입 목록 🔴 「반품포함」을 켜도 다른 업체는 0 — 이 기간에 반품한 지난달 매입도 그 업체 것만")]
    public async Task ReceiptList_IncludeReturns_StillThatPartner()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ReceiptList_IncludeReturns_StillThatPartner));
        if (w is null) return;
        var (a, b) = await w.TwoPartnerReceiptsAsync();
        Assert.Equal("가-초안, 가-확정, 가-지난달", await w.ReceiptListAsync($"{Window}&includeReturns=true&partnerId={a}"));
        Assert.Equal("나-초안, 나-확정, 나-지난달", await w.ReceiptListAsync($"{Window}&includeReturns=true&partnerId={b}"));
    }

    [Fact(DisplayName = "매입 목록 🔴 다른 업체의 새 전표가 200장 넘게 앞에 있어도 고른 업체의 전표가 나온다")]
    public async Task ReceiptList_FiltersBeforeLimit()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ReceiptList_FiltersBeforeLimit));
        if (w is null) return;
        var (a, b) = await w.TwoPartnerReceiptsAsync();
        for (var i = 0; i < 201; i++) await w.NumberedReceiptAsync($"나-{i:000}", b, new DateTime(2026, 11, 25), "draft");
        Assert.DoesNotContain("가-", await w.ReceiptListAsync(Window));   // 업체를 안 주면 200장에서 잘린다(전과 같음)
        Assert.Equal("가-초안, 가-확정", await w.ReceiptListAsync($"{Window}&partnerId={a}"));
    }

    [Fact(DisplayName = "매입 목록 🔴 다른 회사의 업체 번호 · 회사 번호를 주소에 넣어도 남의 전표는 0")]
    public async Task ReceiptList_OtherTenant_Zero()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ReceiptList_OtherTenant_Zero));
        if (w is null) return;
        await using var other = await World.OpenAsync(_fx, nameof(ReceiptList_OtherTenant_Zero));
        await w.TwoPartnerReceiptsAsync();
        var (theirs, _) = await other!.TwoPartnerReceiptsAsync();
        Assert.Equal("", await w.ReceiptListAsync($"partnerId={theirs}"));
        Assert.Equal("", await w.ReceiptListAsync($"{Window}&includeReturns=true&partnerId={theirs}&tenantId={other.T}"));
        Assert.Equal("가-초안, 가-확정, 가-지난달", await other.ReceiptListAsync($"partnerId={theirs}"));
    }

    private sealed partial class World
    {
        /// <summary>업체 둘이 똑같이 — 이 달 임시저장 · 이 달 확정 · 지난달 확정(이 달에 반품함).</summary>
        public async Task<(string A, string B)> TwoPartnerReceiptsAsync()
        {
            var (a, b) = (await NamedPartnerAsync("가업체"), await NamedPartnerAsync("나업체"));
            foreach (var (name, partner) in new[] { ("가", a), ("나", b) })
            {
                await NumberedReceiptAsync($"{name}-초안", partner, Day, "draft");
                await NumberedReceiptAsync($"{name}-확정", partner, Day, "confirmed");
                var old = await NumberedReceiptAsync($"{name}-지난달", partner, Day.AddMonths(-1), "confirmed");
                await Db.ExecuteAsync("""
                    INSERT INTO purchase_returns (return_id, tenant_id, return_no, receipt_id, partner_id, return_date, status, total_amount, vat_amount)
                    VALUES (UUID(), @T, @No, @Old, @Partner, @Day, 'confirmed', 100, 10)
                    """, new { T, No = $"반-{name}", Old = old, Partner = partner, Day });
            }
            return (a, b);
        }

        public async Task<string> NumberedReceiptAsync(string no, string partner, DateTime date, string status)
        {
            var id = Guid.NewGuid().ToString();
            await Db.ExecuteAsync("""
                INSERT INTO purchase_receipts (receipt_id, tenant_id, receipt_no, partner_id, receipt_date, source_type, status, total_amount, vat_amount, created_at)
                VALUES (@Id, @T, @No, @Partner, @Date, 'direct', @Status, 1000, 100, NOW(6))
                """, new { Id = id, T, No = no, Partner = partner, Date = date, Status = status });
            return id;
        }

        /// <summary>매입 보기만 켠 직원이 부른 목록의 전표번호 — 새 날짜부터, 같은 날은 번호 차례로.</summary>
        public async Task<string> ReceiptListAsync(string query)
        {
            using var host = await DoorHostAsync();
            using var client = host.GetTestClient();
            client.DefaultRequestHeaders.Add("X-Staff", await StaffAsync("PURCHASE:view"));
            var rows = await client.GetFromJsonAsync<List<PurchaseReceiptListDto>>("/api/purchase/receipts?" + query.TrimStart('&'));
            return string.Join(", ", rows!.OrderByDescending(r => r.ReceiptDate).ThenBy(r => r.ReceiptNo, StringComparer.Ordinal).Select(r => r.ReceiptNo));
        }
    }
}
