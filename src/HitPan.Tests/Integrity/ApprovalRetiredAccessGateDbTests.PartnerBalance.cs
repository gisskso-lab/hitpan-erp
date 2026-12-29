using Dapper;
using HitPan.Application.Interfaces;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 G-11 (20261225 DC-753 · DF-E-030-⑵) — 업체 목록 둘과 한 건 조회의 거래처 잔액은 대표와 「수금」 보기 권한자에게만 간다.
/// 줄 수와 다른 칸은 누구에게나 같다. 틀은 G-7 과 같다(진짜 파이프라인 · 실물 권한 서비스와 업체 서비스 · 격리 DB).
/// </summary>
/// <remarks>
/// <b>되돌리면 빨강</b> — 세 조회문 가운데 하나라도 <c>canSeeBalance</c> 확인을 빼면 권한 0 이 · 늘 가리면 대표와 「수금」 보기가 · 문을 닫으면 200 이.
/// </remarks>
public sealed partial class ApprovalRetiredAccessGateDbTests
{
    [Fact(DisplayName = "G-11 🔴 업체 목록 · 쪽 나눔 · 한 건 조회 — 대표 · 「수금」 보기 = 잔액 나옴(0원은 0) · 권한 0 · 「회계」 보기만 · 판정이 던짐 = 잔액 칸 없음 · 모두 200 이고 줄 수가 같다")]
    public async Task G11_Partner_Balance()
    {
        if (!Ready("G-11")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db, _tenantA, pcLimit: 5, mobileLimit: 5);
        var owner = await NewPersonAsync(db, "g11_owner", parent: true, withEmployee: false);
        var none = await NewPersonAsync(db, "g11_none", parent: false, withEmployee: false);
        var collector = await NewPersonAsync(db, "g11_collect", parent: false, withEmployee: false, "COLLECTION");
        var accountant = await NewPersonAsync(db, "g11_account", parent: false, withEmployee: false, "ACCOUNTING");

        // 잔액 = 확정 명세서(1,000,000 · 결함 55 부터 저장값이 아니라 전표에서 읽는다) + 이전 프로그램 이월 미수(234,567) · 둘째 업체는 진짜 0원
        var debtor = Guid.NewGuid().ToString();
        var clean = Guid.NewGuid().ToString();
        await db.ExecuteAsync(@"
            INSERT INTO partners (partner_id, tenant_id, partner_code, partner_name, partner_type, is_active, created_at, updated_at)
            VALUES (@D, @T, 'G11-1', '가잔액업체', 'customer', 1, NOW(6), NOW(6)),
                   (@C, @T, 'G11-2', '나영원업체', 'customer', 1, NOW(6), NOW(6));
            INSERT INTO sales_deliveries (delivery_id, tenant_id, delivery_no, partner_id, delivery_date, source_type, status, total_amount, vat_amount, created_at, updated_at)
            VALUES (UUID(), @T, 'G11-D', @D, '2026-12-05', 'direct', 'confirmed', 910000, 90000, NOW(6), NOW(6));
            INSERT INTO partner_legacy_balances (balance_id, tenant_id, partner_id, base_date, balance_amount, source_type, source_id)
            VALUES (UUID(), @T, @D, '2026-12-01', 234567, 'migration', CONCAT('g11-', @D))",
            new { D = debtor, C = clean, T = _tenantA });

        async Task Check(GatePerson who, bool sees, IPermissionService? permission = null)
        {
            var label = who.Name + (permission is null ? "" : " · 판정이 던짐");
            var list = await GetJsonAsync(db, who, "/api/partners", permission);
            var paged = await GetJsonAsync(db, who, "/api/partners/paged?page=1&pageSize=50", permission);
            Assert.Equal(2, list.GetArrayLength());
            Assert.Equal(2, paged.GetProperty("totalCount").GetInt32());
            Assert.Equal(2, paged.GetProperty("items").GetArrayLength());

            foreach (var (id, want) in new[] { (debtor, 1234567m), (clean, 0m) })
            {
                var rows = new[]
                {
                    ("목록", list.EnumerateArray().Single(x => x.GetProperty("partnerId").GetString() == id)),
                    ("쪽 나눔", paged.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("partnerId").GetString() == id)),
                    ("한 건", await GetJsonAsync(db, who, "/api/partners/" + id, permission)),
                };
                foreach (var (path, row) in rows)
                {
                    var has = row.TryGetProperty("balance", out var balance);
                    Assert.True(has == sees, $"{label} {path} 잔액 칸 기대 {sees} · 실제 {has}");
                    if (sees) Assert.Equal(want, balance.GetDecimal());
                    Assert.False(string.IsNullOrEmpty(row.GetProperty("partnerName").GetString()));   // 업체 고르기에 쓰는 칸은 그대로
                }
            }
        }

        await Check(owner, sees: true);
        await Check(collector, sees: true);
        await Check(none, sees: false);
        await Check(accountant, sees: false);
        await Check(collector, sees: false, BrokenPermission());
    }
}
