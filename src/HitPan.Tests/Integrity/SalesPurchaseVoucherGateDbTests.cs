using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Infrastructure.Persistence;
using HitPan.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261229 결함 30 · 31 · 32 · 33 · 37 — 판매 · 매입 전표의 고쳐 저장 · 확정 · 취소를 출하 DDL 로 만든 격리 DB 에서 제품 함수로 잰다.
/// </summary>
/// <remarks>확정은 EF 로 적으므로 작업 단위도 가짜가 아니라 진짜(<see cref="UnitOfWork"/>)를 쓴다. 이 PC 의 3306 은 실물이라 CI 가 돌린다.</remarks>
[Collection("DeviceAndKeyGate")]
public sealed partial class SalesPurchaseVoucherGateDbTests : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private static readonly DateTime Day = new(2026, 11, 10);
    private readonly LegacyBalanceMatchDbFixture _fx;
    public SalesPurchaseVoucherGateDbTests(LegacyBalanceMatchDbFixture fx) => _fx = fx;

    // ── 결함 33 고쳐 저장해도 수주와 이어짐 ─────────────────────────

    [Theory(DisplayName = "결함 33 거래명세서를 고쳐 저장 — 줄 번호를 보내든 안 보내든(품목이 하나뿐) 수주 줄과의 이음이 남음")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateDelivery_KeepsOrderLink(bool sendLineId)
    {
        await using var w = await World.OpenAsync(_fx, nameof(UpdateDelivery_KeepsOrderLink));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (order, orderLine) = await w.OrderAsync(item, 10m);
        var (delivery, line) = await w.DeliveryAsync(order, orderLine, item, 10m, w.Second);

        await w.Sales.UpdateDeliveryAsync(delivery, w.UpdateBody((sendLineId ? line : null, item, 4m, sendLineId ? w.Second : null)), w.T, "u");

        var row = await w.Db.QuerySingleAsync<(string LineId, string? Link, decimal Qty, string Wh)>(
            "SELECT delivery_item_id, order_item_id, qty, warehouse_id FROM sales_delivery_items WHERE delivery_id = @D", new { D = delivery });
        Assert.Equal(orderLine, row.Link);
        Assert.Equal(line, row.LineId);   // 줄 번호도 그대로라야 화면을 안 닫고 또 저장해도 이어진다
        Assert.Equal(4m, row.Qty);
        Assert.Equal(sendLineId ? w.Second : w.Main, row.Wh);
    }

    [Fact(DisplayName = "결함 33 고쳐 저장하며 품목을 바꾼 줄 — 수주 이음을 버림")]
    public async Task UpdateDelivery_ItemChanged_DropsLink()
    {
        await using var w = await World.OpenAsync(_fx, nameof(UpdateDelivery_ItemChanged_DropsLink));
        if (w is null) return;
        var (item, other) = (await w.ItemAsync(), await w.ItemAsync());
        var (order, orderLine) = await w.OrderAsync(item, 10m);
        var (delivery, line) = await w.DeliveryAsync(order, orderLine, item, 10m, w.Main);

        await w.Sales.UpdateDeliveryAsync(delivery, w.UpdateBody((line, other, 10m, null)), w.T, "u");
        Assert.Null(await w.Db.ExecuteScalarAsync<string?>("SELECT order_item_id FROM sales_delivery_items WHERE delivery_id = @D", new { D = delivery }));
    }

    [Fact(DisplayName = "결함 33 흐름 — 수주 10, 명세서를 4로 고쳐 확정하면 6이 남고, 6을 더 확정한 뒤에는 막힘")]
    public async Task UpdateDelivery_ThenConfirm_KeepsRemaining()
    {
        await using var w = await World.OpenAsync(_fx, nameof(UpdateDelivery_ThenConfirm_KeepsRemaining));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var (order, orderLine) = await w.OrderAsync(item, 10m);
        var (first, line) = await w.DeliveryAsync(order, orderLine, item, 10m, w.Main);
        await w.Sales.UpdateDeliveryAsync(first, w.UpdateBody((line, item, 4m, w.Main)), w.T, "u");
        await w.ConfirmDeliveryAsync(first);
        Assert.Equal((4m, "partial"), await w.OrderLineAsync(orderLine));

        var (second, _) = await w.DeliveryAsync(order, orderLine, item, 6m, w.Main);
        await w.ConfirmDeliveryAsync(second);
        Assert.Equal((10m, "closed"), await w.OrderLineAsync(orderLine));

        var (third, _) = await w.DeliveryAsync(order, orderLine, item, 1m, w.Main);
        await Assert.ThrowsAsync<InvalidOperationException>(() => w.ConfirmDeliveryAsync(third));
    }

    [Theory(DisplayName = "결함 60 거래명세서를 고쳐 저장 — 옛 날짜나 새 날짜의 달이 마감됐으면 거절하고 그대로 둠")]
    [InlineData("202611")]
    [InlineData("202612")]
    public async Task UpdateDelivery_ClosedMonth_Rejected(string closed)
    {
        await using var w = await World.OpenAsync(_fx, nameof(UpdateDelivery_ClosedMonth_Rejected));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (delivery, line) = await w.DeliveryAsync(null, null, item, 10m, w.Main);
        await w.CloseMonthAsync(closed);

        var body = w.UpdateBody((line, item, 4m, w.Main));
        body.OrderDate = new DateTime(2026, 12, 3);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => w.Sales.UpdateDeliveryAsync(delivery, body, w.T, "u"));
        Assert.Contains("마감된 기간", ex.Message);
        Assert.Equal(10m, await w.Db.ExecuteScalarAsync<decimal>("SELECT qty FROM sales_delivery_items WHERE delivery_id = @D", new { D = delivery }));
    }

    [Fact(DisplayName = "결함 49 거래명세서를 고쳐 저장 — 면세 품목이면 화면이 세금을 보내도 줄과 전표 합의 세금이 0")]
    public async Task UpdateDelivery_ExemptItem_VatZero()
    {
        await using var w = await World.OpenAsync(_fx, nameof(UpdateDelivery_ExemptItem_VatZero));
        if (w is null) return;
        var item = await w.ItemAsync(taxType: "exempt");
        var (delivery, line) = await w.DeliveryAsync(null, null, item, 10m, w.Main);
        await w.Sales.UpdateDeliveryAsync(delivery, w.UpdateBody((line, item, 4m, w.Main)), w.T, "u");
        Assert.Equal((400m, 0m), await w.Db.QuerySingleAsync<(decimal, decimal)>("SELECT total_amount, vat_amount FROM sales_deliveries WHERE delivery_id = @D", new { D = delivery }));
        Assert.Equal(0m, await w.Db.ExecuteScalarAsync<decimal>("SELECT vat_amount FROM sales_delivery_items WHERE delivery_id = @D", new { D = delivery }));
    }

    // ── 받침대 ──────────────────────────────────────────────────────

    /// <summary>회사 하나 · 업체 하나 · 창고 둘(기본 · 둘째)과 제품 서비스. 단가는 늘 100원, 세금은 10원.</summary>
    private sealed partial class World : IAsyncDisposable
    {
        public required MySqlConnection Db { get; init; }
        public string T { get; } = Guid.NewGuid().ToString();
        public string Partner { get; } = Guid.NewGuid().ToString();
        public string Main { get; } = Guid.NewGuid().ToString();
        public string Second { get; } = Guid.NewGuid().ToString();
        public Mock<IAuditService> Audit { get; } = new();
        private string _connString = "";
        private int _no;

        public static async Task<World?> OpenAsync(LegacyBalanceMatchDbFixture fx, string gate)
        {
            if (!fx.Available) { DbGateEnvironment.SkipOrFail(gate); return null; }
            var db = new MySqlConnection(fx.DbConnString());
            await db.OpenAsync();
            var w = new World { Db = db, _connString = fx.DbConnString() };
            foreach (var code in AutoJournalHelper.AutoPostedAccountCodes)
                await db.ExecuteAsync("INSERT INTO accounts (account_code, tenant_id, account_name, account_type) VALUES (@C, @T, @C, 'asset')", new { C = code, w.T });
            await db.ExecuteAsync("""
                INSERT INTO partners (partner_id, tenant_id, partner_code, partner_name, partner_type, is_active, created_at, updated_at)
                VALUES (@Partner, @T, 'D3', '시험 거래처', 'both', 1, NOW(6), NOW(6));
                INSERT INTO warehouses (warehouse_id, tenant_id, wh_code, wh_name, wh_type, is_active, created_at, updated_at)
                VALUES (@Main, @T, 'MAIN', '본사 창고', 'main', 1, NOW(6), NOW(6)), (@Second, @T, 'W2', '둘째 창고', 'main', 1, NOW(6), NOW(6));
                """, new { w.Partner, w.T, w.Main, w.Second });
            return w;
        }

        private ICurrentTenant Tenant()
        {
            var tenant = new Mock<ICurrentTenant>();
            tenant.SetupGet(x => x.TenantId).Returns(T);
            tenant.SetupGet(x => x.UserId).Returns("gate-user");
            return tenant.Object;
        }

        private UnitOfWork NewUnitOfWork() => new(new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseMySql(_connString, new MariaDbServerVersion(new Version(11, 4, 0))).Options,
            Tenant(), Mock.Of<IEncryptionService>()));

        // 요청 하나에 작업 단위 하나 — 앞에서 읽은 값을 EF 가 들고 있지 않게 부를 때마다 새로 만든다.
        public SalesService Sales => new(NewUnitOfWork(), Tenant(), Db, null!, Audit.Object, Mock.Of<IServiceProvider>());
        public PurchaseService Purchase => new(NewUnitOfWork(), Tenant(), Db, Audit.Object);

        public async Task<string> ItemAsync(decimal stock = 0m, string taxType = "taxable")
        {
            var id = await CommonJournalGateTests.InsertItemAsync(Db, T, "product", taxType);
            if (stock != 0m) await StockAsync(id, Main, stock);
            return id;
        }

        /// <summary>시작 재고 — 원장과 창고 재고를 같이 넣는다.</summary>
        public Task StockAsync(string item, string warehouse, decimal qty)
            => Db.ExecuteAsync("""
                INSERT INTO stock_ledger (tenant_id, item_id, warehouse_id, ledger_date, ym, move_type, source_type, source_id, qty_in, qty_out, unit_cost, supply_amount)
                VALUES (@T, @Item, @Wh, @Day, '2026-11', 'in', 'opening', UUID(), @Qty, 0, 100, 0);
                INSERT INTO item_stock (stock_id, tenant_id, item_id, warehouse_id, current_qty) VALUES (UUID(), @T, @Item, @Wh, @Qty)
                ON DUPLICATE KEY UPDATE current_qty = current_qty + @Qty;
                """, new { T, Item = item, Wh = warehouse, Day, Qty = qty });

        public async Task<(string OrderId, string LineId)> OrderAsync(string item, decimal qty, bool auto = false)
        {
            var (order, line) = (Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
            await Db.ExecuteAsync("""
                INSERT INTO sales_orders (order_id, tenant_id, order_no, partner_id, order_date, status, total_amount, vat_amount, is_auto, created_at, updated_at)
                VALUES (@Order, @T, @No, @Partner, @Day, @Status, @Qty * 100, @Qty * 10, @Auto, NOW(6), NOW(6));
                INSERT INTO sales_order_items (order_item_id, order_id, tenant_id, item_id, ordered_qty, delivered_qty, unit_price, supply_amount, vat_amount, item_status)
                VALUES (@Line, @Order, @T, @Item, @Qty, @Done, 100, @Qty * 100, @Qty * 10, @LineStatus);
                """, new
            {
                Order = order, Line = line, T, No = $"수-{++_no}", Partner, Day, Qty = qty, Item = item, Auto = auto,
                Status = auto ? "closed" : "confirmed", Done = auto ? qty : 0m, LineStatus = auto ? "closed" : "pending",
            });
            return (order, line);
        }

        public async Task<(string DeliveryId, string LineId)> DeliveryAsync(string? order, string? orderLine, string item, decimal qty, string warehouse)
        {
            var (delivery, line) = (Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
            await Db.ExecuteAsync("""
                INSERT INTO sales_deliveries (delivery_id, tenant_id, delivery_no, order_id, partner_id, delivery_date, source_type, status, total_amount, vat_amount, created_at, updated_at)
                VALUES (@D, @T, @No, @Order, @Partner, @Day, 'direct', 'draft', @Qty * 100, @Qty * 10, NOW(6), NOW(6));
                INSERT INTO sales_delivery_items (delivery_item_id, delivery_id, tenant_id, order_item_id, item_id, warehouse_id, qty, unit_price, supply_amount, vat_amount)
                VALUES (@Line, @D, @T, @OrderLine, @Item, @Wh, @Qty, 100, @Qty * 100, @Qty * 10);
                """, new { D = delivery, T, No = $"명-{++_no}", Order = order, Partner, Day, Qty = qty, Line = line, OrderLine = orderLine, Item = item, Wh = warehouse });
            return (delivery, line);
        }

        public Task ConfirmDeliveryAsync(string delivery) => Sales.ConfirmDeliveryAsync(delivery, new ConfirmDeliveryRequest());

        public Task<(decimal Delivered, string Status)> OrderLineAsync(string orderLine)
            => Db.QuerySingleAsync<(decimal, string)>("SELECT delivered_qty, item_status FROM sales_order_items WHERE order_item_id = @Id", new { Id = orderLine });

        public UpdateDeliveryDto UpdateBody(params (string? LineId, string Item, decimal Qty, string? Wh)[] lines) => new()
        {
            OrderDate = Day, PartnerId = Partner,
            Items = lines.Select(l => new DeliveryItemDto
            {
                DeliveryItemId = l.LineId, ItemId = l.Item, Qty = l.Qty, UnitPrice = 100m, Amount = l.Qty * 100m, VatAmount = l.Qty * 10m, WarehouseId = l.Wh,
            }).ToList(),
        };

        public Task CloseMonthAsync(string ym)
            => Db.ExecuteAsync("INSERT INTO monthly_closing (closing_id, tenant_id, `year_month`, status) VALUES (UUID(), @T, @Ym, 'closed')", new { T, Ym = ym });

        public async ValueTask DisposeAsync()
        {
            foreach (var side in _sides) await side.DisposeAsync();
            await Db.DisposeAsync();
        }
    }
}
