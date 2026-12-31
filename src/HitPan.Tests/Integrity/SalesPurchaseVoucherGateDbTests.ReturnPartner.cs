using System;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20270101 — 반품 · 수금 · 지급의 업체 확인. 등록되지 않은 업체는 거절하고, 매입반품은 원 매입명세서와 업체가 같아야 한다. 지운 업체는 계속 된다.
/// </summary>
/// <remarks>단가 100 · 세금 10이라 수량 1 = 110원이다. 판매반품과 원 거래명세서의 대조는 SalesReturn 쪽 시험이 본다.</remarks>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    private const string OtherPartnerOfReceipt = "원 매입명세서의 거래처와 다릅니다. 거래처를 확인하세요.";

    [Fact(DisplayName = "매입에서 전환한 반품의 업체를 바꿔 저장 — 거절하고 머리 · 줄 그대로. 같은 업체로 고치면 됨")]
    public async Task ConvertedReturn_OtherPartner_UpdateRefused()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConvertedReturn_OtherPartner_UpdateRefused));
        if (w is null) return;
        var (item, receipt) = await w.BoughtAsync(10m);
        var (id, _) = await w.Purchase.ConvertReceiptToReturnAsync(receipt, w.T);
        var other = await w.OtherPartnerAsync();
        var before = await w.PartnerBooksAsync();

        var error = await Rejects(() => w.SaveReturnForAsync(purchase: true, id, null, other, item, 3m));

        Assert.Equal(OtherPartnerOfReceipt, error.Message);
        Assert.Equal(before, await w.PartnerBooksAsync());
        await w.SaveReturnForAsync(purchase: true, id, null, w.Partner, item, 3m);
        Assert.Equal(3m, await w.ReturnQtyAsync(id));
    }

    [Fact(DisplayName = "원 매입명세서를 골라 직접 쓴 반품의 업체가 다름 — 거절하고 아무것도 남지 않음")]
    public async Task PurchaseReturn_OtherPartner_CreateRefused()
    {
        await using var w = await World.OpenAsync(_fx, nameof(PurchaseReturn_OtherPartner_CreateRefused));
        if (w is null) return;
        var (item, receipt) = await w.BoughtAsync(10m);
        var other = await w.OtherPartnerAsync();
        var before = await w.PartnerBooksAsync();

        var error = await Rejects(() => w.SaveReturnForAsync(purchase: true, null, receipt, other, item, 3m));

        Assert.Equal(OtherPartnerOfReceipt, error.Message);
        Assert.Equal(before, await w.PartnerBooksAsync());
    }

    [Fact(DisplayName = "업체가 다른 채 이미 저장된 매입반품 — 확정을 거절하고 그대로 둠. 업체를 바로잡으면 확정되고 원래 업체의 줄 돈만 줄어듦")]
    public async Task PurchaseReturn_OtherPartnerDraft_ConfirmRefusedThenFixed()
    {
        await using var w = await World.OpenAsync(_fx, nameof(PurchaseReturn_OtherPartnerDraft_ConfirmRefusedThenFixed));
        if (w is null) return;
        var (item, receipt) = await w.BoughtAsync(10m);
        var other = await w.OtherPartnerAsync();
        var id = await w.SaveReturnForAsync(purchase: true, null, receipt, w.Partner, item, 3m);
        await w.SetReturnPartnerAsync(purchase: true, id, other);
        var before = await w.PartnerBooksAsync();

        var error = await Rejects(() => w.ConfirmReturnAsync(purchase: true, id));

        Assert.Equal(OtherPartnerOfReceipt, error.Message);
        Assert.Equal(before, await w.PartnerBooksAsync());

        await w.SaveReturnForAsync(purchase: true, id, null, w.Partner, item, 3m);
        await w.ConfirmReturnAsync(purchase: true, id);
        Assert.Equal("confirmed", await w.ReturnStatusAsync(id));
        Assert.Equal(770m, await w.PartnerTotalAsync(w.Partner, "total_purchase"));
        Assert.Null(await w.PartnerTotalAsync(other, "total_purchase"));
    }

    [Fact(DisplayName = "매입반품을 확정하는 사이 업체가 바뀜 — 차지한 뒤 다시 읽은 업체로 견주어 거절하고 재고 · 장부 그대로")]
    public async Task PurchaseReturn_PartnerChangedDuringConfirm_Refused()
    {
        await using var w = await World.OpenAsync(_fx, nameof(PurchaseReturn_PartnerChangedDuringConfirm_Refused));
        if (w is null) return;
        var (item, receipt) = await w.BoughtAsync(10m);
        var other = await w.OtherPartnerAsync();
        var id = await w.SaveReturnForAsync(purchase: true, null, receipt, w.Partner, item, 3m);
        var before = await w.FootprintAsync();

        var error = await w.ConfirmWhilePartnerChangesAsync(id, other);

        Assert.Equal(OtherPartnerOfReceipt, Assert.IsType<InvalidOperationException>(error).Message);
        Assert.Equal(before, await w.FootprintAsync());
        Assert.Null(await w.PartnerTotalAsync(other, "total_purchase"));
    }

    [Theory(DisplayName = "원 전표 없는 반품의 업체 확인 — 저장 · 고쳐 저장: 등록되지 않은 업체면 거절하고 아무것도 바뀌지 않음")]
    [InlineData(true, false, OtherWh)]
    [InlineData(true, true, OtherWh)]
    [InlineData(true, false, MissingWh)]
    [InlineData(true, true, MissingWh)]
    [InlineData(false, false, OtherWh)]
    [InlineData(false, true, OtherWh)]
    [InlineData(false, false, MissingWh)]
    [InlineData(false, true, MissingWh)]
    public async Task ReturnSave_UnlistedPartner_Refused(bool purchase, bool update, string kind)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ReturnSave_UnlistedPartner_Refused));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var bad = await w.UnlistedPartnerAsync(kind);
        var id = update ? await w.SaveReturnForAsync(purchase, null, null, w.Partner, item, 2m) : null;
        var before = await w.PartnerBooksAsync();

        var error = await Rejects(() => w.SaveReturnForAsync(purchase, id, null, bad, item, 1m));

        Assert.Equal(PartnerTenantGuard.NotThisTenantPartnerMessage, error.Message);
        Assert.Equal(before, await w.PartnerBooksAsync());
    }

    // 판매반품 머리는 표의 외래키 때문에 없는 업체 번호로는 저장될 수 없어, 그 초안의 확정은 매입반품만 본다.
    [Theory(DisplayName = "원 전표 없는 반품의 업체 확인 — 확정: 이미 저장된 초안도 거절하고 그대로 둠. 업체를 바로잡으면 확정됨")]
    [InlineData(true, OtherWh)]
    [InlineData(true, MissingWh)]
    [InlineData(false, OtherWh)]
    public async Task ReturnConfirm_UnlistedPartner_RefusedThenFixed(bool purchase, string kind)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ReturnConfirm_UnlistedPartner_RefusedThenFixed));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var id = await w.SaveReturnForAsync(purchase, null, null, w.Partner, item, 3m);
        await w.SetReturnPartnerAsync(purchase, id, await w.UnlistedPartnerAsync(kind));
        var before = await w.PartnerBooksAsync();

        var error = await Rejects(() => w.ConfirmReturnAsync(purchase, id));

        Assert.Equal(PartnerTenantGuard.NotThisTenantPartnerMessage, error.Message);
        Assert.Equal(before, await w.PartnerBooksAsync());

        await w.SaveReturnForAsync(purchase, id, null, w.Partner, item, 3m);
        await w.ConfirmReturnAsync(purchase, id);
        Assert.Equal(purchase ? 97m : 103m, await w.StockOfAsync(item, w.Main));
        Assert.Equal(-330m, await w.PartnerTotalAsync(w.Partner, purchase ? "total_purchase" : "total_sales"));
    }

    [Theory(DisplayName = "지운 업체의 반품 — 원 전표가 있든 없든 저장 · 고쳐 저장 · 확정이 모두 되고 그 업체의 돈이 줄어듦")]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Return_DeletedPartner_AllDoorsWork(bool purchase, bool linked)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Return_DeletedPartner_AllDoorsWork));
        if (w is null) return;
        string item;
        string? source = null, line = null;
        if (!linked) item = await w.ItemAsync(stock: 100m);
        else if (purchase) (item, source) = await w.BoughtAsync(10m);
        else (item, source, line) = await w.SoldAsync(10m);
        await w.DeletePartnerAsync(w.Partner);

        var id = await w.SaveReturnForAsync(purchase, null, source, w.Partner, item, 1m, line);
        await w.SaveReturnForAsync(purchase, id, source, w.Partner, item, 3m, line);
        await w.ConfirmReturnAsync(purchase, id);

        Assert.Equal("confirmed", purchase ? await w.ReturnStatusAsync(id) : await w.SalesReturnStatusAsync(id));
        Assert.Equal((linked ? 1_100m : 0m) - 330m, await w.PartnerTotalAsync(w.Partner, purchase ? "total_purchase" : "total_sales"));
    }

    [Theory(DisplayName = "수금 · 지급의 업체 확인 — 등록되지 않은 업체 · 빈 업체면 거절하고 이력 · 잔액 · 월 집계 · 분개 그대로")]
    [InlineData(true, OtherWh)]
    [InlineData(true, MissingWh)]
    [InlineData(true, "")]
    [InlineData(false, OtherWh)]
    [InlineData(false, MissingWh)]
    [InlineData(false, "")]
    public async Task Money_UnlistedPartner_Refused(bool collect, string kind)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Money_UnlistedPartner_Refused));
        if (w is null) return;
        await w.MoneyForAsync(collect, w.Partner, 500m);
        var bad = kind.Length == 0 ? kind : await w.UnlistedPartnerAsync(kind);
        var before = await w.PartnerBooksAsync();

        var error = await Rejects(() => w.MoneyForAsync(collect, bad, 300m));

        Assert.Equal(PartnerTenantGuard.NotThisTenantPartnerMessage, error.Message);
        Assert.Equal(before, await w.PartnerBooksAsync());
    }

    [Theory(DisplayName = "지운 업체의 수금 · 지급 — 계속 되고 그 업체의 잔액에 더해짐")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Money_DeletedPartner_Works(bool collect)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Money_DeletedPartner_Works));
        if (w is null) return;
        await w.DeletePartnerAsync(w.Partner);

        await w.MoneyForAsync(collect, w.Partner, 300m);

        Assert.Equal(300m, await w.PartnerTotalAsync(w.Partner, collect ? "total_receipt" : "total_payment"));
    }

    private sealed partial class World
    {
        /// <summary>그만큼 사서 제품 함수로 확정한 매입명세서.</summary>
        public async Task<(string Item, string Receipt)> BoughtAsync(decimal qty)
        {
            var item = await ItemAsync();
            var (receipt, _) = await ReceiptAsync(item, qty, Main);
            await Purchase.ConfirmReceiptAsync(receipt, new ConfirmReceiptRequest());
            return (item, receipt);
        }

        public async Task<string> UnlistedPartnerAsync(string kind)
            => kind == OtherWh ? await NamedPartnerAsync("등록되지 않은 업체", Guid.NewGuid().ToString()) : Guid.NewGuid().ToString();

        /// <summary>업체를 골라 반품 초안을 저장한다. 번호를 주면 그 초안을 고쳐 저장한다.</summary>
        public async Task<string> SaveReturnForAsync(bool purchase, string? id, string? source, string partner, string item, decimal qty, string? sourceLine = null)
        {
            if (purchase)
            {
                var body = ReturnBody(source, (item, qty, Main));
                body.PartnerId = partner;
                if (id is null) return (await Purchase.CreatePurchaseReturnAsync(body, T)).ReturnId;
                await Purchase.UpdatePurchaseReturnAsync(id, new UpdatePurchaseReturnRequest { PartnerId = partner, ReturnDate = Day, Items = body.Items }, T);
                return id;
            }

            var sale = SalesReturnBody(source, (item, sourceLine, qty, false));
            sale.PartnerId = partner;
            if (id is null) return (await Sales.CreateSalesReturnAsync(sale, T)).ReturnId;
            await Sales.UpdateSalesReturnAsync(id, new UpdateSalesReturnRequest { DeliveryId = source, PartnerId = partner, ReturnDate = Day, Items = sale.Items }, T);
            return id;
        }

        /// <summary>확인이 없던 때 저장된 초안을 흉내 낸다.</summary>
        public async Task SetReturnPartnerAsync(bool purchase, string id, string partner)
            => Assert.Equal(1, await Db.ExecuteAsync(
                $"UPDATE {(purchase ? "purchase_returns" : "sales_returns")} SET partner_id = @P WHERE return_id = @Id", new { P = partner, Id = id }));

        /// <summary>업체를 바꾸는 중인 반품을 확정한다. 확정이 기다리는 것을 본 뒤 바꾼 업체를 남긴다.</summary>
        public async Task<Exception?> ConfirmWhilePartnerChangesAsync(string id, string partner)
        {
            var confirm = await ConfirmReturnLaterAsync(purchase: true, id);
            var gate = await SideAsync();
            await using var tx = await gate.BeginTransactionAsync();
            Assert.Equal(1, await gate.ExecuteAsync("UPDATE purchase_returns SET partner_id = @P WHERE return_id = @Id", new { P = partner, Id = id }, tx));
            var work = Record.ExceptionAsync(confirm);
            await WaitBlockedAsync(1, work);
            await tx.CommitAsync();
            return await work;
        }

        public Task<string> MoneyForAsync(bool collect, string partner, decimal amount)
        {
            if (collect)
            {
                var body = Collect(amount, null);
                body.PartnerId = partner;
                return Money.CreateCollectionAsync(body, T, "u");
            }

            var pay = Pay(amount, null);
            pay.PartnerId = partner;
            return Money.CreatePaymentAsync(pay, T, "u");
        }

        /// <summary>저장된 업체 잔액의 한 칸. 줄이 없으면 null.</summary>
        public Task<decimal?> PartnerTotalAsync(string partner, string column) => Db.ExecuteScalarAsync<decimal?>(
            $"SELECT {column} FROM partner_balance WHERE tenant_id = @T AND partner_id = @P", new { T, P = partner });

        /// <summary>장부 발자국에 반품 머리의 업체 · 줄 · 수금 · 지급 · 업체별 잔액 · 월 집계를 더한 것. 거절 앞뒤를 견준다.</summary>
        public async Task<string> PartnerBooksAsync() => $"{await FootprintAsync()}|{await ReturnLinesAsync()}|" + await Db.ExecuteScalarAsync<string?>("""
            SELECT CONCAT_WS('|',
                (SELECT GROUP_CONCAT(return_id, partner_id, vat_amount ORDER BY return_id) FROM purchase_returns WHERE tenant_id = @T),
                (SELECT GROUP_CONCAT(return_id, partner_id, vat_amount ORDER BY return_id) FROM sales_returns WHERE tenant_id = @T),
                (SELECT CONCAT(COUNT(*), ':', COALESCE(SUM(amount), 0)) FROM collections WHERE tenant_id = @T),
                (SELECT CONCAT(COUNT(*), ':', COALESCE(SUM(amount), 0)) FROM payments WHERE tenant_id = @T),
                (SELECT GROUP_CONCAT(partner_id, ':', total_sales, ':', total_receipt, ':', total_purchase, ':', total_payment ORDER BY partner_id) FROM partner_balance WHERE tenant_id = @T),
                (SELECT GROUP_CONCAT(`year_month`, ':', total_receipt, ':', total_payment ORDER BY `year_month`) FROM monthly_summary WHERE tenant_id = @T))
            """, new { T });
    }
}
