using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Dapper;
using HitPan.API.Services;
using HitPan.Application.DTOs.Sales;
using Xunit;

namespace HitPan.Tests.Integrity;

// 거래명세서 묶음 등록 — 결함 49 · 60
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Fact(DisplayName = "결함 49 거래명세서 묶음 등록 — 면세 품목이면 화면이 세금을 보내도 줄과 전표 세금이 0")]
    public async Task Batch_ExemptItem_VatZero()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Batch_ExemptItem_VatZero));
        if (w is null) return;
        var (exempt, taxable) = (await w.ItemAsync(taxType: "exempt"), await w.ItemAsync());
        var saved = Assert.Single(await w.Batch.SaveBatchAsync(new() { w.BatchBody(Day, exempt, taxable) }));
        Assert.True(saved.Success, saved.ErrorMessage);
        Assert.Equal((2_000m, 100m), await w.Db.QuerySingleAsync<(decimal, decimal)>("SELECT total_amount, vat_amount FROM sales_deliveries WHERE delivery_id = @Id", new { Id = saved.DeliveryId }));
        Assert.Equal(0m, await w.Db.ExecuteScalarAsync<decimal>("SELECT vat_amount FROM sales_delivery_items WHERE delivery_id = @Id AND item_id = @Item", new { Id = saved.DeliveryId, Item = exempt }));
    }

    [Fact(DisplayName = "결함 60 거래명세서 묶음 등록 — 마감한 달이 섞이면 한 장도 저장하지 않음")]
    public async Task Batch_ClosedMonth_Rejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Batch_ClosedMonth_Rejected));
        if (w is null) return;
        var item = await w.ItemAsync();
        await w.CloseMonthAsync("202611");
        var results = await w.Batch.SaveBatchAsync(new() { w.BatchBody(new DateTime(2026, 12, 3), item), w.BatchBody(Day, item) });
        Assert.All(results, r => { Assert.False(r.Success); Assert.Contains("마감된 기간", r.ErrorMessage); });
        Assert.Equal(0, await w.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sales_deliveries WHERE tenant_id = @T", new { w.T }));
    }

    private sealed partial class World
    {
        public DeliveryBatchService Batch => new(Db, Tenant());

        public CreateDeliveryRequest BatchBody(DateTime date, params string[] items)
        {
            var lines = new List<CreateDeliveryItemRequest>();
            foreach (var item in items)
                lines.Add(new() { ItemId = item, WarehouseId = Main, Qty = 10m, UnitPrice = 100m, SupplyAmount = 1_000m, VatAmount = 100m });
            return new() { PartnerId = Partner, DeliveryDate = date, Items = lines };
        }
    }
}
