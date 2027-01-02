using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using HitPan.API.Controllers;
using HitPan.Application.Common;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Contracts;
using HitPan.Infrastructure.Events;
using HitPan.Infrastructure.Persistence;
using HitPan.Infrastructure.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261230 결함 55 · 56 — 받을 돈 · 줄 돈이 어느 자리에서나 같은지, 저장된 업체 잔액이 한 번만 바뀌는지. 단가 100 · 세금 10이라 수량 1 = 110원이다.
/// </summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    // ── 결함 55 모든 자리가 같은 값 ─────────────────────────────────

    [Theory(DisplayName = "결함 55 받을돈_모든자리_같은값 — 판매 · 반품 · 반품 취소 · 매출취소 · 수금 · 수금 삭제 · 전표 안 고른 수금을 거칠 때마다 화면 · 대시보드 · 목록 · 조회 · 명세서 · 장부가 같음(이월 없는 회사 · 있는 회사)")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Receivable_SameEverywhere(bool legacy)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Receivable_SameEverywhere));
        if (w is null) return;
        var opening = 0m;
        if (legacy)
        {
            opening = 10_000m;
            await w.LegacyAsync(w.Partner, opening);
            await w.MigratedDeliveryAsync(await w.ItemAsync(), 50m);   // 이월 한 줄이 대신하는 옛 명세서 — 어디에도 안 나온다
        }

        var (item, first, line) = await w.SoldAsync(90m);
        await w.AssertReceivableAsync(opening, 9_900m, "판매 90");
        var ret = await w.CreateSalesReturnAsync(first, (item, line, 18m, false));
        await w.AssertReceivableAsync(opening, 9_900m, "반품 저장만");
        await w.Sales.ConfirmSalesReturnAsync(ret, w.T, "u");
        await w.AssertReceivableAsync(opening, 7_920m, "반품 18 확정");
        await w.Db.ExecuteAsync("UPDATE sales_deliveries SET status = 'invoiced' WHERE delivery_id = @first", new { first });
        await w.AssertReceivableAsync(opening, 7_920m, "계산서까지 발행한 명세서");
        await w.Db.ExecuteAsync("UPDATE sales_deliveries SET status = 'confirmed' WHERE delivery_id = @first", new { first });
        await w.Sales.CancelSalesReturnAsync(ret, w.T, "u");
        await w.AssertReceivableAsync(opening, 9_900m, "반품 취소");
        ret = await w.CreateSalesReturnAsync(first, (item, line, 18m, false));
        await w.Sales.ConfirmSalesReturnAsync(ret, w.T, "u");

        var (_, second, _) = await w.SoldAsync(10m);
        await w.AssertReceivableAsync(opening, 9_020m, "판매 10 더");
        await w.Sales.CancelConfirmedDeliveryAsync(second, w.T, "u");
        await w.AssertReceivableAsync(opening, 7_920m, "매출취소");

        var money = await w.Money.CreateCollectionAsync(w.Collect(2_000m, first), w.T, "u");
        await w.AssertReceivableAsync(opening, 5_920m, "수금 2,000");
        await w.Money.DeleteCollectionAsync(money, w.T);
        await w.AssertReceivableAsync(opening, 7_920m, "수금 삭제");
        await w.Money.CreateCollectionAsync(w.Collect(3_000m, null), w.T, "u");
        await w.AssertReceivableAsync(opening, 4_920m, "전표 안 고른 수금 3,000", unassigned: -3_000m);
        if (!legacy) return;

        await w.Money.CreateCollectionAsync(new CreateCollectionRequest
        {
            PartnerId = w.Partner, CollectionDate = Day, Amount = 4_000m, CollectionMethod = "cash", RefDocType = LegacyBalanceMatching.RefType, RefDocId = w.Partner,
        }, w.T, "u");
        await w.AssertReceivableAsync(opening, 920m, "이월에 맞춘 수금 4,000", unassigned: -3_000m);
    }

    [Theory(DisplayName = "결함 55 줄돈_모든자리_같은값 — 매입 · 반품(전표에 이어진 것 · 안 이어진 것) · 반품 취소 · 지급 · 지급 삭제 · 전표 안 고른 지급")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Payable_SameEverywhere(bool legacy)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Payable_SameEverywhere));
        if (w is null) return;
        var opening = 0m;
        if (legacy)
        {
            opening = 8_000m;
            await w.LegacyAsync(w.Partner, -opening);
        }

        var item = await w.ItemAsync(stock: 100m);
        var (receipt, _) = await w.ReceiptAsync(item, 90m, w.Main);
        await w.Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());
        await w.AssertPayableAsync(opening, 9_900m, "매입 90");
        var linked = await w.CreateReturnAsync(receipt, (item, 18m, w.Main));
        await w.Purchase.ConfirmPurchaseReturnAsync(linked, w.T, "u");
        await w.AssertPayableAsync(opening, 7_920m, "이어진 반품 18");
        var loose = await w.CreateReturnAsync(null, (item, 10m, w.Main));
        await w.Purchase.ConfirmPurchaseReturnAsync(loose, w.T, "u");
        await w.AssertPayableAsync(opening, 6_820m, "안 이어진 반품 10", unassigned: -1_100m);
        await w.Purchase.CancelPurchaseReturnAsync(loose, w.T, "u");
        await w.AssertPayableAsync(opening, 7_920m, "그 반품 취소");

        var paid = await w.Money.CreatePaymentAsync(w.Pay(2_000m, receipt), w.T, "u");
        await w.AssertPayableAsync(opening, 5_920m, "지급 2,000");
        await w.Money.DeletePaymentAsync(paid, w.T);
        await w.AssertPayableAsync(opening, 7_920m, "지급 삭제");
        await w.Money.CreatePaymentAsync(w.Pay(3_000m, null), w.T, "u");
        await w.AssertPayableAsync(opening, 4_920m, "전표 안 고른 지급 3,000", unassigned: -3_000m);
        var other = w.Pay(500m, null);
        other.PaymentType = "payment";
        await w.Money.CreatePaymentAsync(other, w.T, "u");
        await w.AssertPayableAsync(opening, 4_420m, "종류가 다른 지급 500", unassigned: -3_500m);
    }

    [Fact(DisplayName = "결함 55 Receivable_다받은뒤_반품 — 목록 0줄, 업체 합 −2,200")]
    public async Task Receivable_ReturnAfterFullPayment()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Receivable_ReturnAfterFullPayment));
        if (w is null) return;
        var (item, delivery, line) = await w.SoldAsync(100m);
        await w.Money.CreateCollectionAsync(w.Collect(11_000m, delivery), w.T, "u");
        await w.Sales.ConfirmSalesReturnAsync(await w.CreateSalesReturnAsync(delivery, (item, line, 20m, false)), w.T, "u");

        Assert.Empty((await w.Money.GetReceivablesAsync(w.T)).Documents);
        await w.AssertReceivableAsync(0m, -2_200m, "다 받은 뒤 반품", unassigned: -2_200m);
    }

    [Fact(DisplayName = "결함 55 초과수금_반품뺀_잔액까지만 · 초과지급도 — 남은 돈 7,920에 7,921은 거절, 7,920은 됨")]
    public async Task OverCollect_StopsAtNet()
    {
        await using var w = await World.OpenAsync(_fx, nameof(OverCollect_StopsAtNet));
        if (w is null) return;
        var (item, delivery, line) = await w.SoldAsync(90m);
        await w.Sales.ConfirmSalesReturnAsync(await w.CreateSalesReturnAsync(delivery, (item, line, 18m, false)), w.T, "u");
        Assert.Contains("7,920", (await Assert.ThrowsAsync<InvalidOperationException>(() => w.Money.CreateCollectionAsync(w.Collect(7_921m, delivery), w.T, "u"))).Message);
        await w.Money.CreateCollectionAsync(w.Collect(7_920m, delivery), w.T, "u");
        await w.AssertReceivableAsync(0m, 0m, "남은 만큼 수금");

        var (receipt, _) = await w.ReceiptAsync(item, 90m, w.Main);
        await w.Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());
        await w.Purchase.ConfirmPurchaseReturnAsync(await w.CreateReturnAsync(receipt, (item, 18m, w.Main)), w.T, "u");
        Assert.Contains("7,920", (await Assert.ThrowsAsync<InvalidOperationException>(() => w.Money.CreatePaymentAsync(w.Pay(7_921m, receipt), w.T, "u"))).Message);
        await w.Money.CreatePaymentAsync(w.Pay(7_920m, receipt), w.T, "u");
        await w.AssertPayableAsync(0m, 0m, "남은 만큼 지급");
    }

    [Fact(DisplayName = "결함 55 이월회사_두번빼지않음 — 이관 명세서의 새 반품 1,100은 이월 쪽에서 한 번만 빠짐")]
    public async Task Legacy_ReturnOfMigrated_Once()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Legacy_ReturnOfMigrated_Once));
        if (w is null) return;
        await w.LegacyAsync(w.Partner, 10_000m);
        var item = await w.ItemAsync(stock: 100m);
        var (old, line) = await w.MigratedDeliveryAsync(item, 50m);
        await w.SoldAsync(10m);
        await w.AssertReceivableAsync(10_000m, 1_100m, "반품 앞");

        await w.Sales.ConfirmSalesReturnAsync(await w.CreateSalesReturnAsync(old, (item, line, 10m, false)), w.T, "u");
        await w.AssertReceivableAsync(10_000m, 0m, "이관 명세서 반품 10");
        Assert.Equal(8_900m, Assert.Single((await w.Money.GetReceivablesAsync(w.T)).LegacyBalances).RemainingAmount);
    }

    [Fact(DisplayName = "결함 55 연체 자료 — 일부 수금한 명세서는 남은 만큼, 반품으로 0이 된 명세서는 빠짐")]
    public async Task Aging_UsesDocOutstanding()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Aging_UsesDocOutstanding));
        if (w is null) return;
        var (_, partly, _) = await w.SoldAsync(100m);
        await w.Money.CreateCollectionAsync(w.Collect(5_000m, partly), w.T, "u");
        var (item, back, line) = await w.SoldAsync(20m);
        await w.Sales.ConfirmSalesReturnAsync(await w.CreateSalesReturnAsync(back, (item, line, 20m, false)), w.T, "u");
        await w.Db.ExecuteAsync("UPDATE sales_deliveries SET delivery_date = CURDATE() - INTERVAL 40 DAY WHERE tenant_id = @T", new { w.T });

        var controller = new PartnerController(null!, null!, null!) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        controller.HttpContext.Items["TenantId"] = w.T;
        var ok = Assert.IsType<OkObjectResult>(await controller.GetAging(w.Db, CancellationToken.None));
        var row = Assert.Single(((IEnumerable<object>)ok.Value!).Cast<IDictionary<string, object>>());
        Assert.Equal((1m, 6_000m, 6_000m), (Convert.ToDecimal(row["OpenInvoices"]), Convert.ToDecimal(row["Bucket31_60"]), Convert.ToDecimal(row["TotalUnpaid"])));
    }

    [Theory(DisplayName = "결함 55 이월회사_업체셋 — 이월이 받을 돈 · 반대 부호 · 없음인 업체마다의 합이 모든 자리에서 같음(받을 돈 · 줄 돈)")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Legacy_ThreePartners(bool receivable)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Legacy_ThreePartners));
        if (w is null) return;
        foreach (var (name, partner, want) in await w.SeedLegacyThreeAsync(receivable))
        {
            var got = await w.PartnerPlacesAsync(receivable, partner);
            Assert.True(got.All(x => x.Value == want), $"{name}: {want:N0} 이어야 하는데 — {string.Join(" / ", got.Select(x => $"{x.Key} {x.Value:N0}"))}");
        }
        Assert.Equal(13_180m, await w.CompanyTotalAsync(receivable));
    }

    [Theory(DisplayName = "결함 55 회사합_업체합의합 — 대시보드 값이 업체마다의 합을 다 더한 값과 같고, 전표가 없는 회사는 0")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CompanyTotal_EqualsPartnerSum(bool receivable)
    {
        await using var w = await World.OpenAsync(_fx, nameof(CompanyTotal_EqualsPartnerSum));
        if (w is null) return;
        Assert.Equal((0m, 0m), (await w.CompanyTotalAsync(receivable), await w.PartnerSumAsync(receivable)));
        await w.SeedLegacyThreeAsync(receivable);
        Assert.Equal(await w.PartnerSumAsync(receivable), await w.CompanyTotalAsync(receivable));
    }

    [Fact(DisplayName = "결함 55 반품_머리와줄합_다르면_주의 — 확정한 판매 · 매입 반품의 머리 금액이 1원 틀리면 정합성 검사에 뜨고, 저장만 한 반품은 안 셈")]
    public async Task ReturnHead_DiffersFromLines()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ReturnHead_DiffersFromLines));
        if (w is null) return;
        var (item, delivery, line) = await w.SoldAsync(90m);
        var sold = await w.CreateSalesReturnAsync(delivery, (item, line, 18m, false));
        await w.Db.ExecuteAsync("UPDATE sales_returns SET vat_amount = vat_amount + 1 WHERE return_id = @sold", new { sold });
        Assert.Equal(("OK", null), await w.ReturnHeadCheckAsync());
        await w.Db.ExecuteAsync("UPDATE sales_returns SET vat_amount = vat_amount - 1 WHERE return_id = @sold", new { sold });
        await w.Sales.ConfirmSalesReturnAsync(sold, w.T, "u");
        var bought = await w.CreateReturnAsync(null, (item, 5m, w.Main));
        await w.Purchase.ConfirmPurchaseReturnAsync(bought, w.T, "u");
        Assert.Equal(("OK", null), await w.ReturnHeadCheckAsync());

        await w.Db.ExecuteAsync("UPDATE sales_returns SET vat_amount = vat_amount + 1 WHERE return_id = @sold", new { sold });
        Assert.Equal(("WARN", "반품 1건"), await w.ReturnHeadCheckAsync());
        await w.Db.ExecuteAsync("UPDATE purchase_returns SET total_amount = total_amount - 1 WHERE return_id = @bought", new { bought });
        Assert.Equal(("WARN", "반품 2건"), await w.ReturnHeadCheckAsync());
        await w.Db.ExecuteAsync("UPDATE sales_returns SET is_deleted = 1 WHERE return_id = @sold", new { sold });
        Assert.Equal(("WARN", "반품 1건"), await w.ReturnHeadCheckAsync());
    }

    // ── 결함 56 저장된 업체 잔액 ────────────────────────────────────

    [Fact(DisplayName = "결함 56 판매확정_잔액_한번만_부가세포함 · 전액수금뒤_0 · 반품확정_취소_제자리 — 커밋 뒤 알림까지 진짜로 돌린다")]
    public async Task Stored_SalesOnce()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Stored_SalesOnce));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 2_000m);
        var (delivery, line) = await w.DeliveryAsync(null, null, item, 1_000m, w.Main);
        await w.SalesWithEvents.ConfirmDeliveryAsync(delivery, new ConfirmDeliveryRequest());
        Assert.Equal((110_000m, 0m, 0m, 0m), await w.StoredAsync());

        var ret = await w.CreateSalesReturnAsync(delivery, (item, line, 20m, false));
        await w.SalesWithEvents.ConfirmSalesReturnAsync(ret, w.T, "u");
        Assert.Equal((107_800m, 0m, 0m, 0m), await w.StoredAsync());
        await w.SalesWithEvents.CancelSalesReturnAsync(ret, w.T, "u");
        Assert.Equal((110_000m, 0m, 0m, 0m), await w.StoredAsync());

        await w.Money.CreateCollectionAsync(w.Collect(110_000m, delivery), w.T, "u");
        Assert.Equal((110_000m, 110_000m, 0m, 0m), await w.StoredAsync());
        await w.AssertReceivableAsync(0m, 0m, "전액 수금");
    }

    [Fact(DisplayName = "결함 56 매입확정_줄돈_한번만 — 매입 110,000 → 반품 2,200 확정 · 취소 뒤 제자리")]
    public async Task Stored_PurchaseOnce()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Stored_PurchaseOnce));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (receipt, _) = await w.ReceiptAsync(item, 1_000m, w.Main);
        await w.PurchaseWithEvents.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());
        Assert.Equal((0m, 0m, 110_000m, 0m), await w.StoredAsync());
        var ret = await w.CreateReturnAsync(receipt, (item, 20m, w.Main));
        await w.PurchaseWithEvents.ConfirmPurchaseReturnAsync(ret, w.T, "u");
        Assert.Equal((0m, 0m, 107_800m, 0m), await w.StoredAsync());
        await w.PurchaseWithEvents.CancelPurchaseReturnAsync(ret, w.T, "u");
        Assert.Equal((0m, 0m, 110_000m, 0m), await w.StoredAsync());
    }

    [Fact(DisplayName = "결함 56 매출취소 재집계 — 남은 명세서와 반품을 부가세까지 셈하고, 지운 반품은 안 뺌")]
    public async Task Stored_CancelRecounts()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Stored_CancelRecounts));
        if (w is null) return;
        var (item, kept, line) = await w.SoldAsync(50m);
        await w.Sales.ConfirmSalesReturnAsync(await w.CreateSalesReturnAsync(kept, (item, line, 10m, false)), w.T, "u");
        await w.Db.ExecuteAsync("""
            INSERT INTO sales_returns (return_id, tenant_id, return_no, partner_id, return_date, status, total_amount, vat_amount, is_deleted)
            VALUES (UUID(), @T, 'R-지움', @Partner, @Day, 'confirmed', 700, 70, 1)
            """, new { w.T, w.Partner, Day });
        var (_, gone, _) = await w.SoldAsync(30m);
        await w.Sales.CancelConfirmedDeliveryAsync(gone, w.T, "u");
        Assert.Equal((4_400m, 0m, 0m, 0m), await w.StoredAsync());
    }

    [Theory(DisplayName = "결함 56 안전재고알림_그대로 — 판매 · 매입 확정 뒤 안전재고 아래면 알림이 나감")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SafetyStockAlert_StillFires(bool purchase)
    {
        await using var w = await World.OpenAsync(_fx, nameof(SafetyStockAlert_StillFires));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 10m);
        await w.Db.ExecuteAsync("UPDATE items SET safety_stock = 50 WHERE item_id = @Item", new { Item = item });
        if (purchase)
            await w.PurchaseWithEvents.ConfirmReceiptAsync((await w.ReceiptAsync(item, 5m, w.Main)).ReceiptId, new ConfirmReceiptRequest());
        else
            await w.SalesWithEvents.ConfirmDeliveryAsync((await w.DeliveryAsync(null, null, item, 5m, w.Main)).DeliveryId, new ConfirmDeliveryRequest());
        Assert.Equal(1L, await w.Db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM stock_alerts WHERE tenant_id = @T AND item_id = @Item AND status = 'pending'", new { w.T, Item = item }));
        w.Audit.Verify(a => a.LogAsync("event_failed", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<System.Data.IDbTransaction?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact(DisplayName = "결함 56 DB159_두번돌려도_같다 · DB159_맞는줄은_안건드림 — 틀어진 업체만 고치고 앞뒤 값을 한 줄 남김")]
    public async Task Migration159_FixesOnce()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Migration159_FixesOnce));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 5_000m);
        var (sold, line) = await w.DeliveryAsync(null, null, item, 1_000m, w.Main);
        await w.ConfirmDeliveryAsync(sold);
        await w.Sales.ConfirmSalesReturnAsync(await w.CreateSalesReturnAsync(sold, (item, line, 10m, false)), w.T, "u");
        await w.Money.CreateCollectionAsync(w.Collect(10_000m, null), w.T, "u");
        var (bought, _) = await w.ReceiptAsync(item, 100m, w.Main);
        await w.Purchase.ConfirmReceiptAsync(bought, new ConfirmReceiptRequest());
        await w.Purchase.ConfirmPurchaseReturnAsync(await w.CreateReturnAsync(bought, (item, 10m, w.Main)), w.T, "u");
        await w.Money.CreatePaymentAsync(w.Pay(900m, bought), w.T, "u");
        await w.MigratedDeliveryAsync(item, 40m);   // 저장값은 이관분을 안 담는다
        await w.CreateSalesReturnAsync(sold, (item, line, 5m, false));   // 확정 안 한 반품은 안 센다
        await w.CreateReturnAsync(bought, (item, 5m, w.Main));
        var right = (108_900m, 10_000m, 9_900m, 900m);
        Assert.Equal(right, await w.StoredAsync());

        // 맞는 값이면 아무것도 안 바뀐다
        await w.Db.ExecuteAsync("UPDATE partner_balance SET last_updated_at = '2026-01-02 03:04:05' WHERE tenant_id = @T", new { w.T });
        await w.RunMigration159Async();
        Assert.Equal((right, new DateTime(2026, 1, 2, 3, 4, 5), 0L), (await w.StoredAsync(), await w.StoredAtAsync(), await w.TrailCountAsync()));

        // 두 배로 틀어진 업체 · 전표가 없는데 값이 남은 업체 · 전표는 있는데 줄이 없는 업체
        var (stale, missing) = (await w.OtherPartnerAsync(), Guid.NewGuid().ToString());
        await w.Db.ExecuteAsync("""
            UPDATE partner_balance SET total_sales = 210000, total_receipt = 0 WHERE tenant_id = @T AND partner_id = @Partner;
            INSERT INTO partner_balance (balance_id, tenant_id, partner_id, total_sales, total_purchase) VALUES (UUID(), @T, @Stale, 500, 600);
            INSERT INTO partners (partner_id, tenant_id, partner_code, partner_name, partner_type, is_active, created_at, updated_at)
            VALUES (@Missing, @T, 'D3-3', '줄 없는 거래처', 'both', 1, NOW(6), NOW(6));
            INSERT INTO collections (collection_id, tenant_id, partner_id, collection_date, amount) VALUES (UUID(), @T, @Missing, @Day, 777);
            """, new { w.T, w.Partner, Stale = stale, Missing = missing, Day });
        Assert.Equal(("WARN", "업체 3곳"), await w.BalanceCheckAsync());
        var before = await w.FootprintAsync(withBalance: false);

        for (var pass = 0; pass < 2; pass++)
        {
            await w.RunMigration159Async();
            Assert.Equal(right, await w.StoredAsync());
            Assert.Equal((0m, 0m, 0m, 0m), await w.StoredAsync(stale));
            Assert.Equal((0m, 777m, 0m, 0m), await w.StoredAsync(missing));
            Assert.Equal(98_900m, await w.Db.ExecuteScalarAsync<decimal>("SELECT balance FROM partner_balance WHERE tenant_id = @T AND partner_id = @Partner", new { w.T, w.Partner }));
            Assert.Equal(3L, await w.TrailCountAsync());
            Assert.Equal("210000:108900:0:10000:9900:9900", await w.Db.ExecuteScalarAsync<string>("""
                SELECT CONCAT_WS(':', ROUND(JSON_VALUE(before_value, '$.total_sales')), ROUND(JSON_VALUE(after_value, '$.total_sales')),
                                      ROUND(JSON_VALUE(before_value, '$.total_receipt')), ROUND(JSON_VALUE(after_value, '$.total_receipt')),
                                      ROUND(JSON_VALUE(before_value, '$.total_purchase')), ROUND(JSON_VALUE(after_value, '$.total_purchase')))
                  FROM audit_trail WHERE tenant_id = @T AND action_type = 'db159_balance_recalc' AND entity_type = 'partner_balance' AND entity_id = @Partner
                """, new { w.T, w.Partner }));
        }
        Assert.Equal(before, await w.FootprintAsync(withBalance: false));   // 전표 · 원장은 그대로
        Assert.Equal(("OK", null), await w.BalanceCheckAsync());
    }

    [Theory(DisplayName = "결함 56 이관분 반품 — 화면 = 이월 + 저장값. 이월 10,000인 업체의 이관 전표를 1,100 반품하면 화면 8,900 · 저장값 −1,100, DB-159 를 돌려도 그대로, 취소하면 10,000 · 0(판매 · 매입)")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MigratedReturn_ScreenIsOpeningPlusStored(bool sales)
    {
        await using var w = await World.OpenAsync(_fx, nameof(MigratedReturn_ScreenIsOpeningPlusStored));
        if (w is null) return;
        await w.LegacyAsync(w.Partner, sales ? 10_000m : -10_000m);
        var item = await w.ItemAsync(stock: 100m);
        string ret;
        if (sales)
        {
            var (old, line) = await w.MigratedDeliveryAsync(item, 50m);
            ret = await w.CreateSalesReturnAsync(old, (item, line, 10m, false));
            await w.Sales.ConfirmSalesReturnAsync(ret, w.T, "u");
        }
        else
        {
            ret = await w.CreateReturnAsync(await w.MigratedReceiptAsync(item, 50m), (item, 10m, w.Main));
            await w.Purchase.ConfirmPurchaseReturnAsync(ret, w.T, "u");
        }
        var stored = sales ? (-1_100m, 0m, 0m, 0m) : (0m, 0m, -1_100m, 0m);
        await AssertScreenAsync(-1_100m, "이관 전표 반품");   // 화면 8,900 · 정합성 검사의 틀린 업체 0
        Assert.Equal(stored, await w.StoredAsync());

        await w.Db.ExecuteAsync("UPDATE partner_balance SET last_updated_at = '2026-01-02 03:04:05' WHERE tenant_id = @T", new { w.T });
        await w.RunMigration159Async();
        Assert.Equal((stored, new DateTime(2026, 1, 2, 3, 4, 5), 0L), (await w.StoredAsync(), await w.StoredAtAsync(), await w.TrailCountAsync()));

        if (sales) await w.Sales.CancelSalesReturnAsync(ret, w.T, "u");
        else await w.Purchase.CancelPurchaseReturnAsync(ret, w.T, "u");
        await AssertScreenAsync(0m, "그 반품 취소");
        Assert.Equal((0m, 0m, 0m, 0m), await w.StoredAsync());

        Task AssertScreenAsync(decimal moved, string step) => sales ? w.AssertReceivableAsync(10_000m, moved, step) : w.AssertPayableAsync(10_000m, moved, step);
    }

    // ── 받침 ────────────────────────────────────────────────────────

    private sealed partial class World
    {
        public CollectionService Money => new(Db, Audit.Object);
        public PurchaseService PurchaseWithEvents => new(NewUnitOfWork(), Tenant(), Db, Audit.Object, events: new SyncEventPublisher(Db));
        public SalesService SalesWithEvents
        {
            get
            {
                var services = new Mock<IServiceProvider>();
                services.Setup(s => s.GetService(typeof(IEventPublisher))).Returns(new SyncEventPublisher(Db));
                return new(NewUnitOfWork(), Tenant(), Db, null!, Audit.Object, services.Object);
            }
        }

        public CreateCollectionRequest Collect(decimal amount, string? delivery) => new()
        {
            PartnerId = Partner, CollectionDate = Day, Amount = amount, CollectionMethod = "cash",
            RefDocType = delivery is null ? null : "sales_delivery", RefDocId = delivery,
        };

        public CreatePaymentRequest Pay(decimal amount, string? receipt) => new()
        {
            PartnerId = Partner, PaymentDate = Day, Amount = amount, PaymentMethod = "cash", PaymentType = "purchase", RefOrderId = receipt,
        };

        public Task LegacyAsync(string partner, decimal amount) => Db.ExecuteAsync("""
            INSERT INTO partner_legacy_balances (balance_id, tenant_id, partner_id, base_date, balance_amount, source_type, source_id)
            VALUES (UUID(), @T, @P, '2026-10-31', @A, 'migration', CONCAT('mig-legacybal-', @P))
            """, new { T, P = partner, A = amount });

        /// <summary>이전 프로그램에서 옮겨 온 확정 명세서 — 분개도 저장된 잔액도 없다.</summary>
        public async Task<(string DeliveryId, string LineId)> MigratedDeliveryAsync(string item, decimal qty)
        {
            var doc = await DeliveryAsync(null, null, item, qty, Main);
            await Db.ExecuteAsync("UPDATE sales_deliveries SET source_type = 'migration', status = 'confirmed', source_id = delivery_id WHERE delivery_id = @D", new { D = doc.DeliveryId });
            return doc;
        }

        /// <summary>이전 프로그램에서 옮겨 온 확정 매입 — <see cref="MigratedDeliveryAsync"/> 와 같다.</summary>
        public async Task<string> MigratedReceiptAsync(string item, decimal qty)
        {
            var (receipt, _) = await ReceiptAsync(item, qty, Main);
            await Db.ExecuteAsync("UPDATE purchase_receipts SET source_type = 'migration', status = 'confirmed', source_id = receipt_id WHERE receipt_id = @R", new { R = receipt });
            return receipt;
        }

        /// <summary>
        /// 이월 있는 회사의 업체 셋(판정 9 시험 1). 이관 명세서에 붙인 수금은 등록 화면이 막으므로 표에 바로 넣는다.
        /// 줄 돈은 같은 금액을 매입 · 지급 · 매입반품으로, 이월은 부호만 뒤집어 넣어 기대값이 같다.
        /// </summary>
        public async Task<(string Name, string Partner, decimal Want)[]> SeedLegacyThreeAsync(bool receivable)
        {
            var (a, b, c) = (await NewPartnerAsync("가"), await NewPartnerAsync("나"), await NewPartnerAsync("다"));
            var sign = receivable ? 1m : -1m;
            await LegacyAsync(a, sign * 10_000m);
            await LegacyAsync(b, sign * -8_000m);
            var byDoc = receivable ? "sales_delivery" : "purchase";

            await RawDocAsync(receivable, a, 11_000m, migrated: false);
            var oldA = await RawDocAsync(receivable, a, 5_500m, migrated: true);
            await RawMoneyAsync(receivable, a, 3_000m, byDoc, oldA, migrated: true);
            await RawMoneyAsync(receivable, a, 4_000m, LegacyBalanceMatching.RefType, a);
            await RawMoneyAsync(receivable, a, 1_000m, byDoc, oldA);
            await RawReturnAsync(receivable, a, oldA, 1_100m);
            await RawMoneyAsync(receivable, a, 500m, receivable ? null : byDoc, null);

            await RawMoneyAsync(receivable, b, 700m, byDoc, await RawDocAsync(receivable, b, 3_300m, migrated: true));

            var oldC = await RawDocAsync(receivable, c, 2_200m, migrated: true);
            await RawMoneyAsync(receivable, c, 300m, byDoc, oldC);
            await RawReturnAsync(receivable, c, oldC, 220m);
            return [("가(이월 있음)", a, 14_400m), ("나(이월 반대 부호)", b, -700m), ("다(이월 줄 없음)", c, -520m)];
        }

        /// <summary>업체 하나의 합을 읽는 자리들. 업체 삭제 검사는 0 아래를 0으로 보이므로 0보다 클 때만 넣는다.</summary>
        public async Task<Dictionary<string, decimal>> PartnerPlacesAsync(bool receivable, string partner)
        {
            var got = new Dictionary<string, decimal>
            {
                ["수금 · 지급 관리"] = receivable
                    ? (await Money.GetReceivablesAsync(T)).Summary.Single(s => s.PartnerId == partner).Outstanding
                    : (await Money.GetPayablesAsync(T)).Summary.Single(s => s.PartnerId == partner).Outstanding,
            };
            var (partners, scope) = Partners();
            await using (scope)
            {
                var balance = (await partners.GetBalanceAsync(partner))!;
                got["잔액 조회"] = receivable ? balance.ReceivableBalance : balance.PayableBalance;
                if (receivable) got["업체 목록"] = (await partners.GetPartnerListAsync(T, canSeeBalance: true)).Single(p => p.PartnerId == partner).Balance!.Value;
            }
            var check = await PartnerOutstanding.GetAsync(Db, null, T, partner);
            if (got["잔액 조회"] > 0m) got["업체 삭제 검사"] = receivable ? check.Receivable : check.Payable;
            return got;
        }

        public async Task<decimal> CompanyTotalAsync(bool receivable)
        {
            var dash = await DashboardAsync();
            return receivable ? dash.UnpaidReceivable : dash.UnpaidPayable;
        }

        public async Task<decimal> PartnerSumAsync(bool receivable) => receivable
            ? (await Money.GetReceivablesAsync(T)).Summary.Sum(s => s.Outstanding)
            : (await Money.GetPayablesAsync(T)).Summary.Sum(s => s.Outstanding);

        private async Task<string> NewPartnerAsync(string name)
        {
            var id = Guid.NewGuid().ToString();
            await Db.ExecuteAsync("""
                INSERT INTO partners (partner_id, tenant_id, partner_code, partner_name, partner_type, is_active, created_at, updated_at)
                VALUES (@Id, @T, @Name, @Name, 'both', 1, NOW(6), NOW(6))
                """, new { Id = id, T, Name = name });
            return id;
        }

        private async Task<string> RawDocAsync(bool receivable, string partner, decimal gross, bool migrated)
        {
            var id = Guid.NewGuid().ToString();
            var (table, prefix, extraCol, extraVal) = receivable ? ("sales_deliveries", "delivery", ", updated_at", ", NOW(6)") : ("purchase_receipts", "receipt", "", "");
            await Db.ExecuteAsync($"""
                INSERT INTO {table} ({prefix}_id, tenant_id, {prefix}_no, partner_id, {prefix}_date, source_type, source_id, status, total_amount, vat_amount, created_at{extraCol})
                VALUES (@Id, @T, @No, @P, @Day, @Src, @SrcId, 'confirmed', @G / 1.1, @G / 11, NOW(6){extraVal})
                """, new { Id = id, T, No = $"원-{++_no}", P = partner, Day, Src = migrated ? "migration" : "direct", SrcId = migrated ? id : null, G = gross });
            return id;
        }

        private Task RawMoneyAsync(bool receivable, string partner, decimal amount, string? type, string? refId, bool migrated = false) => Db.ExecuteAsync(receivable
            ? "INSERT INTO collections (collection_id, tenant_id, partner_id, collection_date, amount, ref_doc_type, ref_doc_id, source_type) VALUES (UUID(), @T, @P, @Day, @A, @Type, @Ref, @Src)"
            : "INSERT INTO payments (payment_id, tenant_id, partner_id, payment_date, amount, payment_type, ref_order_id, source_type) VALUES (UUID(), @T, @P, @Day, @A, @Type, @Ref, @Src)",
            new { T, P = partner, Day, A = amount, Type = type, Ref = refId, Src = migrated ? "migration" : null });

        private async Task RawReturnAsync(bool receivable, string partner, string doc, decimal gross)
        {
            var (table, col) = receivable ? ("sales_return", "delivery_id") : ("purchase_return", "receipt_id");
            await Db.ExecuteAsync($"""
                INSERT INTO {table}s (return_id, tenant_id, return_no, {col}, partner_id, return_date, status, total_amount, vat_amount)
                VALUES (@Id, @T, @No, @Doc, @P, @Day, 'confirmed', @G / 1.1, @G / 11);
                INSERT INTO {table}_items (return_item_id, return_id, tenant_id, item_id, qty, unit_price, supply_amount, vat_amount)
                VALUES (UUID(), @Id, @T, @Item, 1, @G / 1.1, @G / 1.1, @G / 11);
                """, new { Id = Guid.NewGuid().ToString(), T, No = $"반-{++_no}", Doc = doc, P = partner, Day, G = gross, Item = await ItemAsync() });
        }

        public Task<(decimal, decimal, decimal, decimal)> StoredAsync(string? partner = null) => Db.QuerySingleAsync<(decimal, decimal, decimal, decimal)>(
            "SELECT total_sales, total_receipt, total_purchase, total_payment FROM partner_balance WHERE tenant_id = @T AND partner_id = @P", new { T, P = partner ?? Partner });

        public Task<DateTime> StoredAtAsync() => Db.ExecuteScalarAsync<DateTime>("SELECT last_updated_at FROM partner_balance WHERE tenant_id = @T AND partner_id = @Partner", new { T, Partner });

        public Task<long> TrailCountAsync() => Db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM audit_trail WHERE tenant_id = @T AND action_type = 'db159_balance_recalc'", new { T });

        public Task<(string Status, string? Detail)> BalanceCheckAsync() => CheckAsync("업체 잔액이 전표와 다름");

        public Task<(string Status, string? Detail)> ReturnHeadCheckAsync() => CheckAsync("반품 금액이 줄 합과 다름");

        private async Task<(string Status, string? Detail)> CheckAsync(string name)
        {
            var row = (await Finance.CheckIntegrityAsync(T)).Items.Single(i => i.CheckName == name);
            return (row.Status, row.Detail);
        }

        public async Task<string?> FootprintAsync(bool withBalance)
        {
            var all = (await FootprintAsync())!.Split('|');
            return withBalance ? string.Join('|', all) : string.Join('|', all.Where((_, i) => i != 8));   // 아홉째 칸이 업체 잔액
        }

        public async Task RunMigration159Async()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(dir!.FullName, "src", "HitPan.sln"))) dir = dir.Parent;
            await Db.ExecuteAsync(await File.ReadAllTextAsync(
                Path.Combine(dir.FullName, "src", "HitPan.API", "Migrations", "SQL", "DB-159_partner_balance_recalc.sql")));
        }

        public FinanceService Finance => new(Db, Audit.Object, Mock.Of<INotificationService>());

        private Task<decimal> LedgerAsync(string account, bool debitSide) => Db.ExecuteScalarAsync<decimal>(
            $"SELECT COALESCE(SUM({(debitSide ? "debit_amount - credit_amount" : "credit_amount - debit_amount")}), 0) FROM journal_lines WHERE tenant_id = @T AND account_code = @A",
            new { T, A = account });

        /// <summary>받을 돈을 읽는 모든 자리와 장부(10800)가 <c>이월 + moved</c> 로 같은지 본다. 업체가 하나인 회사라 업체 합 = 회사 합이다.</summary>
        public async Task AssertReceivableAsync(decimal opening, decimal moved, string step, decimal unassigned = 0m)
        {
            var want = opening + moved;
            var got = new Dictionary<string, decimal> { ["장부 10800"] = opening + await LedgerAsync("10800", true) };

            var screen = await Money.GetReceivablesAsync(T);
            Assert.All(screen.Documents, d => Assert.Equal(d.Outstanding, d.TotalWithVat - d.Returned - d.Collected));   // 화면의 칸끼리 셈이 맞는다
            var row = screen.Summary.SingleOrDefault();
            Assert.True((row?.Unassigned ?? 0m) <= 0m, $"{step} 뒤 전표에 안 붙은 몫이 {row?.Unassigned:N0} — 0보다 크면 업체 합이 덜 빠진 것이다");
            got["수금 관리"] = row?.Outstanding ?? 0m;
            got["수금 관리 목록 + 안 정한 몫 + 이월"] = screen.Documents.Sum(d => d.Outstanding) + (row?.Unassigned ?? 0m) + screen.LegacyBalances.Sum(l => l.RemainingAmount);
            got["안 정한 몫(견줄 값에 맞춤)"] = want - unassigned + (row?.Unassigned ?? 0m);
            got["대시보드"] = (await DashboardAsync()).UnpaidReceivable;

            var (partners, scope) = Partners();
            await using (scope)
            {
                got["업체 목록"] = (await partners.GetPartnerListAsync(T, canSeeBalance: true)).Single().Balance!.Value;
                got["업체 목록(쪽)"] = (await partners.GetPartnerListPagedAsync(T, canSeeBalance: true, new PagedRequest { Page = 1, PageSize = 20 })).Items.Single().Balance!.Value;
                got["업체 상세"] = (await partners.GetPartnerDetailAsync(Partner, T, canSeeBalance: true))!.Balance!.Value;
                got["잔액 조회"] = (await partners.GetBalanceAsync(Partner))!.ReceivableBalance;
            }
            var any = await Db.ExecuteScalarAsync<string?>("SELECT delivery_id FROM sales_deliveries WHERE tenant_id = @T LIMIT 1", new { T });
            got["명세서 전미수금"] = (await Sales.GetDeliveryAsync(any!, T, canSeeReceivable: true))!.PrevReceivable!.Value;
            got["업체 삭제 검사(0 아래는 0)"] = want < 0m ? want : (await PartnerOutstanding.GetAsync(Db, null, T, Partner)).Receivable;

            AssertAllSame(got, want, step);
            Assert.Equal(("OK", null), await BalanceCheckAsync());
        }

        /// <summary>줄 돈 — <see cref="AssertReceivableAsync"/> 와 같다. 장부는 23200.</summary>
        public async Task AssertPayableAsync(decimal opening, decimal moved, string step, decimal unassigned = 0m)
        {
            var want = opening + moved;
            var got = new Dictionary<string, decimal> { ["장부 23200"] = opening + await LedgerAsync("23200", false) };
            var screen = await Money.GetPayablesAsync(T);
            Assert.All(screen.Documents, d => Assert.Equal(d.Outstanding, d.TotalWithVat - d.Returned - d.Paid));
            var row = screen.Summary.SingleOrDefault();
            Assert.True((row?.Unassigned ?? 0m) <= 0m, $"{step} 뒤 전표에 안 붙은 몫이 {row?.Unassigned:N0} — 0보다 크면 업체 합이 덜 빠진 것이다");
            got["지급 관리"] = row?.Outstanding ?? 0m;
            got["지급 관리 목록 + 안 정한 몫 + 이월"] = screen.Documents.Sum(d => d.Outstanding) + (row?.Unassigned ?? 0m) + screen.LegacyBalances.Sum(l => l.RemainingAmount);
            got["안 정한 몫(견줄 값에 맞춤)"] = want - unassigned + (row?.Unassigned ?? 0m);
            got["대시보드"] = (await DashboardAsync()).UnpaidPayable;
            var (partners, scope) = Partners();
            await using (scope) got["잔액 조회"] = (await partners.GetBalanceAsync(Partner))!.PayableBalance;
            got["업체 삭제 검사(0 아래는 0)"] = want < 0m ? want : (await PartnerOutstanding.GetAsync(Db, null, T, Partner)).Payable;
            AssertAllSame(got, want, step);
            Assert.Equal(("OK", null), await BalanceCheckAsync());
        }

        private static void AssertAllSame(Dictionary<string, decimal> got, decimal want, string step)
        {
            var wrong = got.Where(x => x.Value != want).Select(x => $"{x.Key} {x.Value:N0}").ToList();
            Assert.True(wrong.Count == 0, $"{step} 뒤 {want:N0} 이어야 하는데 — {string.Join(" / ", wrong)}");
        }

        public Task<DashboardSummaryDto> DashboardAsync()
        {
            ((IDictionary)typeof(FinanceService).GetField("_dashCache", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!).Clear();
            return Finance.GetDashboardAsync(T);
        }

        private (PartnerService Service, AppDbContext Scope) Partners()
        {
            var context = new AppDbContext(
                new DbContextOptionsBuilder<AppDbContext>().UseMySql(_connString, new MariaDbServerVersion(new Version(11, 4, 0))).Options,
                Tenant(), Mock.Of<IEncryptionService>());
            return (new PartnerService(Tenant(), new PartnerBalanceRepository(context), Db, Mock.Of<IGeocodingService>()), context);
        }
    }
}
