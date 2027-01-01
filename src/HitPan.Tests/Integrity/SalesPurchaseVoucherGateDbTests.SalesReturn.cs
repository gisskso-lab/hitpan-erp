using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Sales;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261229 결함 39 — 판매반품의 저장 · 고쳐 저장 · 확정이 원 거래명세서의 상태와 남은 수량을 넘지 않는가.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    private const string NotConfirmedSource = "원 거래명세서가 확정 상태가 아니어서";

    [Fact(DisplayName = "결함 39 판매 10 · 반품 7 저장 — 다른 반품 4 는 거절, 저장한 반품을 1 로 고치기는 됨, 11 로 고치기는 거절(자기 수량은 한 번만 셈)")]
    public async Task SalesReturn_Update_CountsSelfOnce()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesReturn_Update_CountsSelfOnce));
        if (w is null) return;
        var (item, delivery, line) = await w.SoldAsync(10m);
        var id = await w.CreateSalesReturnAsync(delivery, (item, line, 7m, false));

        Assert.Contains("잔량 3", (await Rejects(() => w.CreateSalesReturnAsync(delivery, (item, line, 4m, false)))).Message);
        await w.UpdateSalesReturnAsync(id, delivery, (item, line, 10m, false));
        await w.UpdateSalesReturnAsync(id, delivery, (item, line, 1m, false));
        Assert.Contains("잔량 10", (await Rejects(() => w.UpdateSalesReturnAsync(id, delivery, (item, line, 11m, false)))).Message);
        Assert.Equal((1L, 1m), await w.SalesReturnLinesAsync(id));
        Assert.Equal(1L, await w.SalesReturnCountAsync());
    }

    [Theory(DisplayName = "결함 39 판매 10 — 한 장에 6 + 5 를 두 줄로 나눠도 거절(저장 · 고쳐 저장)")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SalesReturn_TwoLines_SumOver_Rejected(bool update)
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesReturn_TwoLines_SumOver_Rejected));
        if (w is null) return;
        var (item, delivery, line) = await w.SoldAsync(10m);
        var id = update ? await w.CreateSalesReturnAsync(delivery, (item, line, 1m, false)) : null;
        var lines = new[] { (item, (string?)line, 6m, false), (item, (string?)null, 5m, false) };

        await Rejects(() => update ? w.UpdateSalesReturnAsync(id!, delivery, lines) : w.CreateSalesReturnAsync(delivery, lines));
        Assert.Equal(update ? 1L : 0L, await w.SalesReturnCountAsync());
        if (update) Assert.Equal((1L, 1m), await w.SalesReturnLinesAsync(id!));
    }

    [Fact(DisplayName = "결함 39 검사 없이 저장돼 있던 넘친 반품은 확정에서 거절 — 전표는 초안, 장부 그대로")]
    public async Task SalesReturn_Confirm_OverQty_Rejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesReturn_Confirm_OverQty_Rejected));
        if (w is null) return;
        var (item, delivery, line) = await w.SoldAsync(10m);
        var id = await w.CreateSalesReturnAsync(delivery, (item, line, 7m, false));
        await w.Db.ExecuteAsync("UPDATE sales_return_items SET qty = 11 WHERE return_id = @Id", new { Id = id });
        var before = await w.FootprintAsync();

        await Rejects(() => w.Sales.ConfirmSalesReturnAsync(id, w.T, "u"));
        Assert.Equal(before, await w.FootprintAsync());
        Assert.Equal("draft", await w.SalesReturnStatusAsync(id));
    }

    [Fact(DisplayName = "결함 39 고쳐 저장해도 원 판매 줄 이음과 파손 표시가 남고, 파손은 확정해도 재고에 안 들어감")]
    public async Task SalesReturn_Update_KeepsLinkAndLoss()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesReturn_Update_KeepsLinkAndLoss));
        if (w is null) return;
        var (item, delivery, line) = await w.SoldAsync(10m);
        var id = await w.CreateSalesReturnAsync(delivery, (item, line, 3m, true));
        await w.UpdateSalesReturnAsync(id, null, (item, line, 2m, true), (item, line, 1m, false));

        Assert.Equal(delivery, await w.Db.ExecuteScalarAsync<string?>("SELECT delivery_id FROM sales_returns WHERE return_id = @Id", new { Id = id }));
        var rows = (await w.Db.QueryAsync<(string? Line, decimal Qty, int Loss)>(
            "SELECT delivery_item_id, qty, CAST(is_loss AS SIGNED) FROM sales_return_items WHERE return_id = @Id ORDER BY qty DESC", new { Id = id })).ToList();
        Assert.Equal(new[] { ((string?)line, 2m, 1), (line, 1m, 0) }, rows);

        await w.Sales.ConfirmSalesReturnAsync(id, w.T, "u");
        Assert.Equal(91m, await w.StockOfAsync(item, w.Main));
        await Rejects(() => w.UpdateSalesReturnAsync(id, null, (item, line, 1m, false)));
        await Rejects(() => w.Sales.DeleteSalesReturnAsync(id, w.T));
    }

    [Theory(DisplayName = "결함 39 원 거래명세서가 취소됐거나 확정 전이면 판매반품 저장 · 고쳐 저장 · 확정 모두 거절 — 장부 · 상태 그대로")]
    [InlineData("cancelled")]
    [InlineData("draft")]
    public async Task SalesReturn_SourceNotConfirmed_Rejected(string status)
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesReturn_SourceNotConfirmed_Rejected));
        if (w is null) return;
        var (item, delivery, line) = await w.SoldAsync(10m);
        var id = await w.CreateSalesReturnAsync(delivery, (item, line, 2m, false));
        await w.Db.ExecuteAsync("UPDATE sales_deliveries SET status = @Status WHERE delivery_id = @D", new { Status = status, D = delivery });
        var before = await w.FootprintAsync();

        Assert.Contains(NotConfirmedSource, (await Rejects(() => w.CreateSalesReturnAsync(delivery, (item, line, 1m, false)))).Message);
        // 화면이 원 전표를 빼고 보내도 전표에 적힌 것으로 본다.
        Assert.Contains(NotConfirmedSource, (await Rejects(() => w.UpdateSalesReturnAsync(id, null, (item, line, 1m, false)))).Message);
        Assert.Contains(NotConfirmedSource, (await Rejects(() => w.Sales.ConfirmSalesReturnAsync(id, w.T, "u"))).Message);
        Assert.Equal(before, await w.FootprintAsync());
        Assert.Equal("draft", await w.SalesReturnStatusAsync(id));
        Assert.Equal((1L, 2m), await w.SalesReturnLinesAsync(id));
        Assert.Equal(1L, await w.SalesReturnCountAsync());
    }

    [Fact(DisplayName = "결함 39 매출취소가 먼저 진행 중이면 겹친 반품 저장은 거절")]
    public async Task CancelDelivery_ThenCreateReturn_Overlap_ReturnRejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CancelDelivery_ThenCreateReturn_Overlap_ReturnRejected));
        if (w is null) return;
        var (item, delivery, line) = await w.SoldAsync(10m);
        var cancel = await w.WithSalesAsync(s => s.CancelConfirmedDeliveryAsync(delivery, w.T, "u"));
        var create = await w.WithSalesAsync(s => s.CreateSalesReturnAsync(w.SalesReturnBody(delivery, (item, line, 2m, false)), w.T));

        var (first, second) = await w.OverlapAsync(w.HoldStock(item), cancel, create);
        Assert.Null(first);
        Assert.Contains(NotConfirmedSource, second?.Message ?? "(저장됨)");
        Assert.Equal(0L, await w.SalesReturnCountAsync());
        Assert.Equal(100m, await w.StockOfAsync(item, w.Main));
    }

    [Fact(DisplayName = "결함 39 반품 확정이 먼저 진행 중이면 겹친 매출취소는 거절 — 확정은 그대로 끝나고 재고는 한 번만 돌아옴")]
    public async Task ConfirmReturn_ThenCancelDelivery_Overlap_CancelRejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConfirmReturn_ThenCancelDelivery_Overlap_CancelRejected));
        if (w is null) return;
        var (item, delivery, line) = await w.SoldAsync(10m);
        var id = await w.CreateSalesReturnAsync(delivery, (item, line, 2m, false));
        var confirm = await w.WithSalesAsync(s => s.ConfirmSalesReturnAsync(id, w.T, "u"));
        var cancel = await w.WithSalesAsync(s => s.CancelConfirmedDeliveryAsync(delivery, w.T, "u"));

        var (first, second) = await w.OverlapAsync(w.HoldStock(item), confirm, cancel);
        Assert.Null(first);
        Assert.Contains("반-", second?.Message ?? "(취소됨)");
        Assert.Equal("confirmed", await w.SalesReturnStatusAsync(id));
        Assert.Equal("confirmed", await w.DeliveryStatusAsync(delivery));
        Assert.Equal(92m, await w.StockOfAsync(item, w.Main));
    }

    [Fact(DisplayName = "결함 39 같은 명세서(10)에 반품 6 둘을 동시에 저장 — 하나만 됨")]
    public async Task CreateTwoSalesReturns_Overlap_OnlyOne()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CreateTwoSalesReturns_Overlap_OnlyOne));
        if (w is null) return;
        var (item, delivery, line) = await w.SoldAsync(10m);
        Task<Func<Task>> Save() => w.WithSalesAsync(s => s.CreateSalesReturnAsync(w.SalesReturnBody(delivery, (item, line, 6m, false)), w.T));

        var (first, second) = await w.OverlapAsync(
            ("SELECT delivery_id FROM sales_deliveries WHERE delivery_id = @D FOR UPDATE", new { D = delivery }), await Save(), await Save());
        var lost = Assert.Single(new[] { first, second }, x => x is not null);
        Assert.Contains("잔량 4", lost!.Message);
        Assert.Equal(1L, await w.SalesReturnCountAsync());
    }

    [Theory(DisplayName = "결함 39 확정이 진행 중인 반품을 고치거나 지우면 거절 — 확정한 수량 그대로")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SalesReturn_ChangeDuringConfirm_Rejected(bool update)
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesReturn_ChangeDuringConfirm_Rejected));
        if (w is null) return;
        var (item, delivery, line) = await w.SoldAsync(10m);
        var id = await w.CreateSalesReturnAsync(delivery, (item, line, 2m, false));
        var confirm = await w.WithSalesAsync(s => s.ConfirmSalesReturnAsync(id, w.T, "u"));
        var change = await w.WithSalesAsync(s => update
            ? s.UpdateSalesReturnAsync(id, w.SalesReturnUpdateBody(delivery, (item, line, 5m, false)), w.T)
            : s.DeleteSalesReturnAsync(id, w.T));

        var (first, second) = await w.OverlapAsync(w.HoldStock(item), confirm, change);
        Assert.Null(first);
        Assert.NotNull(second);
        Assert.Equal("confirmed", await w.SalesReturnStatusAsync(id));
        Assert.Equal((1L, 2m), await w.SalesReturnLinesAsync(id));
        Assert.Equal(1L, await w.SalesReturnCountAsync());
        Assert.Equal(92m, await w.StockOfAsync(item, w.Main));
    }

    [Fact(DisplayName = "결함 60 마감된 달의 판매반품은 저장 · 고치기 · 지우기 · 확정 모두 거절")]
    public async Task SalesReturn_ClosedMonth_Rejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesReturn_ClosedMonth_Rejected));
        if (w is null) return;
        var (item, delivery, line) = await w.SoldAsync(10m);
        var id = await w.CreateSalesReturnAsync(delivery, (item, line, 2m, false));
        await w.CloseMonthAsync("202611");
        var before = await w.FootprintAsync();

        await Rejects(() => w.CreateSalesReturnAsync(delivery, (item, line, 1m, false)));
        await Rejects(() => w.UpdateSalesReturnAsync(id, delivery, (item, line, 1m, false)));
        await Rejects(() => w.Sales.DeleteSalesReturnAsync(id, w.T));
        await Rejects(() => w.Sales.ConfirmSalesReturnAsync(id, w.T, "u"));
        Assert.Equal(before, await w.FootprintAsync());
        Assert.Equal((1L, 2m), await w.SalesReturnLinesAsync(id));
        Assert.Equal(1L, await w.SalesReturnCountAsync());
    }

    [Fact(DisplayName = "결함 49 과세로 판 뒤 면세로 바꾼 품목의 판매반품 — 원 판매의 세금 비율을 따르고, 원 판매가 없으면 품목을 따름(저장 · 고쳐 저장)")]
    public async Task SalesReturn_FollowsDeliveryVat()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesReturn_FollowsDeliveryVat));
        if (w is null) return;
        var (item, delivery, line) = await w.SoldAsync(10m);
        await w.Db.ExecuteAsync("UPDATE items SET tax_type = 'exempt' WHERE item_id = @Item", new { Item = item });

        var linked = await w.CreateSalesReturnAsync(delivery, (item, line, 5m, false));
        var free = await w.CreateSalesReturnAsync(null, (item, null, 5m, false));
        Assert.Equal(50m, await w.SalesReturnVatAsync(linked));
        Assert.Equal(0m, await w.SalesReturnVatAsync(free));
        await w.UpdateSalesReturnAsync(linked, delivery, (item, line, 3m, false));
        await w.UpdateSalesReturnAsync(free, null, (item, null, 3m, false));
        Assert.Equal(30m, await w.SalesReturnVatAsync(linked));
        Assert.Equal(0m, await w.SalesReturnVatAsync(free));
    }

    private static Task<InvalidOperationException> Rejects(Func<Task> act) => Assert.ThrowsAsync<InvalidOperationException>(act);

    [Fact(DisplayName = "판매반품의 거래처가 원 거래명세서와 다르면 저장 · 고쳐 저장 · 확정 모두 거절(전표 · 장부 그대로) — 같은 거래처면 세 가지 모두 됨")]
    public async Task SalesReturn_OtherPartner_Rejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesReturn_OtherPartner_Rejected));
        if (w is null) return;
        const string text = "원 거래명세서의 거래처와 다릅니다";
        var other = await w.OtherPartnerAsync();
        var (item, delivery, line) = await w.SoldAsync(10m);

        var create = w.SalesReturnBody(delivery, (item, line, 2m, false));
        create.PartnerId = other;
        Assert.Contains(text, (await Rejects(() => w.Sales.CreateSalesReturnAsync(create, w.T))).Message);
        Assert.Equal(0L, await w.SalesReturnCountAsync());

        // 화면이 원 거래명세서를 안 보내도 전표에 적힌 것과 견준다.
        var id = await w.CreateSalesReturnAsync(delivery, (item, line, 2m, false));
        foreach (var sent in new[] { delivery, null })
        {
            var update = w.SalesReturnUpdateBody(sent, (item, line, 1m, false));
            update.PartnerId = other;
            Assert.Contains(text, (await Rejects(() => w.Sales.UpdateSalesReturnAsync(id, update, w.T))).Message);
        }
        Assert.Equal((1L, 2m), await w.SalesReturnLinesAsync(id));

        // 검사가 없던 때 저장된 반품
        await w.Db.ExecuteAsync("UPDATE sales_returns SET partner_id = @P WHERE return_id = @Id", new { P = other, Id = id });
        var before = await w.FootprintAsync();
        Assert.Contains(text, (await Rejects(() => w.Sales.ConfirmSalesReturnAsync(id, w.T, "u"))).Message);
        Assert.Equal(before, await w.FootprintAsync());
        Assert.Equal("draft", await w.SalesReturnStatusAsync(id));

        await w.UpdateSalesReturnAsync(id, delivery, (item, line, 1m, false));   // 거래처를 바로잡으면
        await w.Sales.ConfirmSalesReturnAsync(id, w.T, "u");
        Assert.Equal("confirmed", await w.SalesReturnStatusAsync(id));
    }

    [Fact(DisplayName = "원 거래명세서 없는 판매반품은 어느 거래처든 저장 · 고쳐 저장 · 확정이 됨")]
    public async Task SalesReturn_NoSource_AnyPartner()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SalesReturn_NoSource_AnyPartner));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 10m);
        var id = await w.CreateSalesReturnAsync(null, (item, null, 2m, false));
        var update = w.SalesReturnUpdateBody(null, (item, null, 1m, false));
        update.PartnerId = await w.OtherPartnerAsync();
        await w.Sales.UpdateSalesReturnAsync(id, update, w.T);
        await w.Sales.ConfirmSalesReturnAsync(id, w.T, "u");
        Assert.Equal(11m, await w.StockOfAsync(item, w.Main));
    }

    private sealed partial class World
    {
        /// <summary>창고 100 개에서 그만큼 팔아 확정한 거래명세서.</summary>
        public async Task<(string Item, string Delivery, string Line)> SoldAsync(decimal qty)
        {
            var item = await ItemAsync(stock: 100m);
            var (delivery, line) = await DeliveryAsync(null, null, item, qty, Main);
            await ConfirmDeliveryAsync(delivery);
            return (item, delivery, line);
        }

        public async Task<string> OtherPartnerAsync()
        {
            var id = Guid.NewGuid().ToString();
            await Db.ExecuteAsync("""
                INSERT INTO partners (partner_id, tenant_id, partner_code, partner_name, partner_type, is_active, created_at, updated_at)
                VALUES (@Id, @T, 'D3-2', '다른 거래처', 'both', 1, NOW(6), NOW(6))
                """, new { Id = id, T });
            return id;
        }

        public CreateSalesReturnRequest SalesReturnBody(string? delivery, params (string Item, string? Line, decimal Qty, bool Loss)[] lines) => new()
        {
            DeliveryId = delivery, PartnerId = Partner, ReturnDate = Day,
            Items = lines.Select(l => new CreateSalesReturnItemRequest
            {
                ItemId = l.Item, DeliveryItemId = l.Line, WarehouseId = Main, Qty = l.Qty, UnitPrice = 100m,
                SupplyAmount = l.Qty * 100m, VatAmount = l.Qty * 10m, IsLoss = l.Loss,
            }).ToList(),
        };

        public UpdateSalesReturnRequest SalesReturnUpdateBody(string? delivery, params (string Item, string? Line, decimal Qty, bool Loss)[] lines) => new()
        {
            DeliveryId = delivery, PartnerId = Partner, ReturnDate = Day, Items = SalesReturnBody(delivery, lines).Items,
        };

        public async Task<string> CreateSalesReturnAsync(string? delivery, params (string Item, string? Line, decimal Qty, bool Loss)[] lines)
            => (await Sales.CreateSalesReturnAsync(SalesReturnBody(delivery, lines), T)).ReturnId;

        public Task UpdateSalesReturnAsync(string id, string? delivery, params (string Item, string? Line, decimal Qty, bool Loss)[] lines)
            => Sales.UpdateSalesReturnAsync(id, SalesReturnUpdateBody(delivery, lines), T);

        public Task<string?> SalesReturnStatusAsync(string id)
            => Db.ExecuteScalarAsync<string?>("SELECT status FROM sales_returns WHERE return_id = @Id", new { Id = id });

        public Task<long> SalesReturnCountAsync()
            => Db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM sales_returns WHERE tenant_id = @T AND is_deleted = 0", new { T });

        public Task<(long Count, decimal Qty)> SalesReturnLinesAsync(string id)
            => Db.QuerySingleAsync<(long, decimal)>("SELECT COUNT(*), COALESCE(SUM(qty), 0) FROM sales_return_items WHERE return_id = @Id", new { Id = id });

        public Task<decimal> SalesReturnVatAsync(string id)
            => Db.ExecuteScalarAsync<decimal>("SELECT vat_amount FROM sales_returns WHERE return_id = @Id", new { Id = id });
    }
}
