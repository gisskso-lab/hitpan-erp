using System;
using System.Data;
using System.Linq;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Bom;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.DTOs.Stock;
using HitPan.Application.Interfaces;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20270101 — 외부 검증 3차: 키 기록을 못 남기거나 못 읽거나, 됐는지 모르게 끝난 뒤 같은 키가 또 와도 재고는 한 번만 움직인다.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    private const string Assemble = "assemble", Disassemble = "disassemble", Transfer = "transfer", Adjust = "adjust";

    /// <summary>재고를 바꾸는 네 가지 일 하나. 재고는 자재(또는 그 상품) · 완제품(또는 둘째 창고)의 수량이다.</summary>
    private sealed record StockJob(string Url, object Body, string Staff, string Item, Func<Task<(decimal, decimal)>> Stock, (decimal, decimal) Before, (decimal, decimal) Once, (decimal, decimal) Twice);

    private static async Task<StockJob> JobAsync(World w, string kind)
    {
        var item = await w.ItemAsync(stock: 100m);
        if (kind is Transfer or Adjust)
        {
            var staff = await w.StaffAsync("STOCK:create");
            return kind == Transfer
                ? new("/api/stock/transfer", new StockTransferRequest { ItemId = item, FromWarehouseId = w.Main, ToWarehouseId = w.Second, Qty = 30m }, staff, item,
                    async () => (await w.StockOfAsync(item, w.Main), await w.StockOfAsync(item, w.Second)), (100m, 0m), (70m, 30m), (40m, 60m))
                : new("/api/stock/adjust", new StockAdjustRequest { ItemId = item, WarehouseId = w.Main, ActualQty = 60m, Reason = "시험" }, staff, item,
                    async () => (await w.StockOfAsync(item, w.Main), await w.Db.ExecuteScalarAsync<decimal>("SELECT COUNT(*) FROM stock_adjust_logs WHERE tenant_id = @T AND source_type = 'stock_adjustment'", new { w.T })),
                    (100m, 0m), (60m, 1m), (60m, 2m));
        }

        var (product, bom) = (await w.ItemAsync(stock: 20m), Guid.NewGuid().ToString());
        await w.Db.ExecuteAsync("""
            INSERT INTO bom_headers (bom_id, tenant_id, product_item_id, bom_name, is_active) VALUES (@bom, @T, @product, '시험 BOM', 1);
            INSERT INTO bom_items (bom_item_id, bom_id, tenant_id, material_item_id, qty) VALUES (UUID(), @bom, @T, @item, 2);
            """, new { bom, w.T, product, item });
        var make = kind == Assemble;
        return new($"/api/bom/{kind}", new BomAssembleDto { BomId = bom, ProduceQty = 5m }, await w.StaffAsync("BOM:create"), item,
            async () => (await w.StockOfAsync(item, w.Main), await w.StockOfAsync(product, w.Main)),
            (100m, 20m), make ? (90m, 25m) : (110m, 15m), make ? (80m, 30m) : (120m, 10m));
    }

    [Theory(DisplayName = "끝난 일의 키 기록이 안 남음 — 같은 키가 또 오면 「이미 한 일」로 답하고 재고 · 원장은 그대로. 키가 다르면 새 일로 한다")]
    [InlineData(Assemble)]
    [InlineData(Disassemble)]
    [InlineData(Transfer)]
    [InlineData(Adjust)]
    public async Task KeyNotRecorded_SameKey_DoneOnce(string kind)
    {
        await using var w = await World.OpenAsync(_fx, nameof(KeyNotRecorded_SameKey_DoneOnce));
        if (w is null) return;
        var job = await JobAsync(w, kind);
        using var host = await w.DoorHostAsync(sameKey: true);
        var key = Guid.NewGuid().ToString("N");
        Task<long> Ledger() => w.Db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM stock_ledger WHERE tenant_id = @T", new { w.T });

        await w.Db.ExecuteAsync($"CREATE TRIGGER no_key_record BEFORE INSERT ON idempotency_keys FOR EACH ROW BEGIN IF NEW.tenant_id = '{w.T}' THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = '시험'; END IF; END");
        try
        {
            Assert.Equal((200, false), await SendKeyAsync(host, job.Staff, job.Url, key, job.Body));
            Assert.Equal(0L, await w.Db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM idempotency_keys WHERE tenant_id = @T", new { w.T }));
            var rows = await Ledger();

            Assert.Equal((200, true), await SendKeyAsync(host, job.Staff, job.Url, key.ToUpperInvariant(), job.Body));
            Assert.Equal(job.Once, await job.Stock());
            Assert.Equal(rows, await Ledger());
        }
        finally
        {
            await w.Db.ExecuteAsync("DROP TRIGGER no_key_record");
        }

        Assert.Equal((200, false), await SendKeyAsync(host, job.Staff, job.Url, Guid.NewGuid().ToString("N"), job.Body));
        Assert.Equal(job.Twice, await job.Stock());
    }

    [Theory(DisplayName = "키 기록을 읽지 못함 — 처리하지 않고 503. 읽히면 같은 키로 한 번 된다")]
    [InlineData(Assemble)]
    [InlineData(Disassemble)]
    [InlineData(Transfer)]
    [InlineData(Adjust)]
    public async Task KeyNotReadable_NotDone(string kind)
    {
        await using var w = await World.OpenAsync(_fx, nameof(KeyNotReadable_NotDone));
        if (w is null) return;
        var job = await JobAsync(w, kind);
        using var host = await w.DoorHostAsync(sameKey: true);
        var key = Guid.NewGuid().ToString("N");

        await w.Db.ExecuteAsync("RENAME TABLE idempotency_keys TO idempotency_keys_away");
        try
        {
            Assert.Equal((503, false), await SendKeyAsync(host, job.Staff, job.Url, key, job.Body));
            Assert.Equal(job.Before, await job.Stock());
        }
        finally
        {
            await w.Db.ExecuteAsync("RENAME TABLE idempotency_keys_away TO idempotency_keys");
        }

        Assert.Equal((200, false), await SendKeyAsync(host, job.Staff, job.Url, key, job.Body));
        Assert.Equal(job.Once, await job.Stock());
    }

    [Theory(DisplayName = "처리하는 도중 또는 확정한 직후에 DB 연결이 끊김 — 안 됐다고도 됐다고도 하지 않고 409. 같은 키로 다시 누르면 한 번만 반영돼 있다")]
    [InlineData(Assemble, false)]
    [InlineData(Disassemble, false)]
    [InlineData(Transfer, false)]
    [InlineData(Adjust, false)]
    [InlineData(Assemble, true)]
    [InlineData(Disassemble, true)]
    [InlineData(Transfer, true)]
    [InlineData(Adjust, true)]
    public async Task ConnectionLost_ThenSameKey_DoneOnce(string kind, bool afterCommit)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ConnectionLost_ThenSameKey_DoneOnce));
        if (w is null) return;
        var job = await JobAsync(w, kind);
        var cut = new CutAfterCommit(() => CutOthersAsync(w)) { On = afterCommit };
        using var host = await w.DoorHostAsync(sameKey: true, audit: cut);
        var key = Guid.NewGuid().ToString("N");

        if (afterCommit)
        {
            Assert.Equal((409, false), await SendKeyAsync(host, job.Staff, job.Url, key, job.Body));
            Assert.Equal(job.Once, await job.Stock());
        }
        else
        {
            Task<(int, bool)> first;
            using (var hold = w.Db.BeginTransaction())
            {
                await w.Db.ExecuteAsync("SELECT 1 FROM item_stock WHERE tenant_id = @T AND item_id = @Item FOR UPDATE", new { w.T, job.Item }, hold);
                first = SendKeyAsync(host, job.Staff, job.Url, key, job.Body);
                await WaitOtherLockedAsync(w, hold, first);
                await CutOthersAsync(w, hold);
                hold.Rollback();
            }

            Assert.Equal((409, false), await first);
            Assert.Equal(job.Before, await job.Stock());
        }

        cut.On = false;
        Assert.Equal((200, afterCommit), await SendKeyAsync(host, job.Staff, job.Url, key, job.Body));
        Assert.Equal(job.Once, await job.Stock());
    }

    [Theory(DisplayName = "확정한 뒤의 기록 일에서 오류 — 된 것으로 답한다. 실패라고 하면 화면이 키를 버리고 다시 눌러 두 번 된다")]
    [InlineData(Assemble)]
    [InlineData(Disassemble)]
    [InlineData(Transfer)]
    [InlineData(Adjust)]
    public async Task ErrorAfterCommit_SaysDone(string kind)
    {
        await using var w = await World.OpenAsync(_fx, nameof(ErrorAfterCommit_SaysDone));
        if (w is null) return;
        var job = await JobAsync(w, kind);
        using var host = await w.DoorHostAsync(sameKey: true, audit: new CutAfterCommit(() => Task.CompletedTask) { On = true });
        var key = Guid.NewGuid().ToString("N");

        Assert.Equal((200, false), await SendKeyAsync(host, job.Staff, job.Url, key, job.Body));
        Assert.Equal((200, true), await SendKeyAsync(host, job.Staff, job.Url, key, job.Body));
        Assert.Equal(job.Once, await job.Stock());
    }

    [Theory(DisplayName = "일을 보고 거절한 뒤 까닭을 풀고 같은 키로 다시 누름 — 한 번 된다")]
    [InlineData(Assemble)]
    [InlineData(Transfer)]
    public async Task StockRefused_ThenSameKey_Done(string kind)
    {
        await using var w = await World.OpenAsync(_fx, nameof(StockRefused_ThenSameKey_Done));
        if (w is null) return;
        var job = await JobAsync(w, kind);
        using var host = await w.DoorHostAsync(sameKey: true);
        var key = Guid.NewGuid().ToString("N");
        Task Set(decimal qty) => w.Db.ExecuteAsync("UPDATE item_stock SET current_qty = @qty WHERE tenant_id = @T AND item_id = @Item AND warehouse_id = @Main", new { qty, w.T, job.Item, w.Main });

        await Set(1m);
        if (kind == Transfer) await Rejects(() => SendKeyAsync(host, job.Staff, job.Url, key, job.Body));
        else Assert.Equal((400, false), await SendKeyAsync(host, job.Staff, job.Url, key, job.Body));
        Assert.Equal((1m, job.Before.Item2), await job.Stock());

        await Set(100m);
        Assert.Equal((200, false), await SendKeyAsync(host, job.Staff, job.Url, key, job.Body));
        Assert.Equal(job.Once, await job.Stock());
    }

    [Theory(DisplayName = "견적 · 수주 · 발주 · 묶음 저장의 키 기록이 사라진 뒤 같은 저장이 또 옴 — 한 장")]
    [InlineData("/api/quotations", "quotations")]
    [InlineData("/api/sales/orders", "sales_orders")]
    [InlineData("/api/purchase/orders", "purchase_orders")]
    [InlineData("/api/delivery/batch", "sales_deliveries")]
    public async Task OtherSaves_KeyRecordLost_StillOne(string url, string table)
    {
        await using var w = await World.OpenAsync(_fx, nameof(OtherSaves_KeyRecordLost_StillOne));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 10m);
        object body = url switch
        {
            "/api/quotations" => new CreateQuotationRequest { PartnerId = w.Partner, QuoteDate = Day, Items = { new QuotationItemDto { ItemId = item, Qty = 3m, UnitPrice = 100m, Amount = 300m, VatAmount = 30m } } },
            "/api/sales/orders" => new CreateSalesOrderRequest { PartnerId = w.Partner, OrderDate = Day, Items = { new CreateSalesOrderItemRequest { ItemId = item, OrderedQty = 3m, UnitPrice = 100m, SupplyAmount = 300m, VatAmount = 30m } } },
            "/api/purchase/orders" => new CreatePurchaseOrderRequest { PartnerId = w.Partner, PoDate = Day, Items = { new CreatePurchaseOrderItemRequest { ItemId = item, OrderedQty = 3m, UnitPrice = 100m, SupplyAmount = 300m, VatAmount = 30m } } },
            _ => Enumerable.Range(0, 2).Select(_ => new CreateDeliveryRequest { PartnerId = w.Partner, DeliveryDate = Day, Items = { new CreateDeliveryItemRequest { ItemId = item, WarehouseId = w.Main, Qty = 3m, UnitPrice = 100m, SupplyAmount = 300m, VatAmount = 30m } } }).ToArray(),
        };
        var papers = url.EndsWith("batch") ? 2L : 1L;
        Task<long> Papers() => w.Db.ExecuteScalarAsync<long>($"SELECT COUNT(*) FROM {table} WHERE tenant_id = @T", new { w.T });
        var staff = await w.StaffAsync("QUOTATION:create", "SALES_ORDER:create", "PURCHASE_ORDER:create", "DELIVERY:create");
        using var host = await w.DoorHostAsync(sameKey: true);
        var key = Guid.NewGuid().ToString();

        Assert.InRange((await SendKeyAsync(host, staff, url, key, body)).Status, 200, 201);
        Assert.Equal(papers, await Papers());
        await w.Db.ExecuteAsync("DELETE FROM idempotency_keys WHERE tenant_id = @T", new { w.T });

        if (papers == 1) Assert.Equal(AlreadySaved, (await Rejects(() => SendKeyAsync(host, staff, url, key, body))).Message);
        else await SendKeyAsync(host, staff, url, key, body);   // 묶음은 안 된 것도 200 이고 건마다 까닭을 준다
        Assert.Equal(papers, await Papers());

        Assert.InRange((await SendKeyAsync(host, staff, url, Guid.NewGuid().ToString(), body)).Status, 200, 201);
        Assert.Equal(papers * 2, await Papers());
    }

    /// <summary>이 시험 DB의 다른 연결이 잠금에서 기다릴 때까지 본다. 기다리지 않고 끝나면 실패로 알린다.</summary>
    /// <remarks>
    /// <c>innodb_trx</c>의 기다림만 세면 함께 도는 다른 시험(다른 DB)의 기다림이나 앞 시험의 낡은 값에 속아, 요청이 잠금에 닿기 전에 연결을 끊는다.
    /// 그러면 끊긴 것이 없어 200이 온다(01-01 깃허브 실행 53146171248).
    /// </remarks>
    private static async Task WaitOtherLockedAsync(World w, IDbTransaction hold, Task running)
    {
        for (var i = 0; i < 100 && !running.IsCompleted; i++)
        {
            var ids = (await w.Db.QueryAsync<long>("SELECT id FROM information_schema.processlist WHERE db = DATABASE() AND id <> CONNECTION_ID()", transaction: hold)).ToList();
            var status = (await w.Db.QueryFirstAsync<(string Type, string Name, string Status)>("SHOW ENGINE INNODB STATUS", transaction: hold)).Status;
            var waiting = status.Split("---TRANSACTION ").Skip(1).Where(b => b.Contains("\nLOCK WAIT ", StringComparison.Ordinal)).ToList();
            if (ids.Any(id => waiting.Any(b => b.Contains($"MariaDB thread id {id},", StringComparison.Ordinal)))) return;
            await Task.Delay(100);
        }
        Assert.Fail(running.IsCompleted ? "잠금에서 기다리지 않고 먼저 끝났습니다." : "10초 안에 잠금을 기다리는 상태가 되지 않았습니다.");
    }

    /// <summary>이 시험의 연결만 남기고 시험 DB의 다른 연결을 모두 끊는다.</summary>
    private static async Task CutOthersAsync(World w, IDbTransaction? tx = null)
    {
        var ids = await w.Db.QueryAsync<long>("SELECT id FROM information_schema.processlist WHERE db = DATABASE() AND id <> CONNECTION_ID()", transaction: tx);
        foreach (var id in ids.ToList())
        {
            try { await w.Db.ExecuteAsync($"KILL CONNECTION {id}", transaction: tx); }
            catch (MySqlConnector.MySqlException ex) when (ex.Number == 1094) { _ = ex; /* 그사이 스스로 닫힌 연결 */ }
        }
    }

    /// <summary>확정한 뒤 남기는 감사 기록에서 <paramref name="cut"/> 을 하고 오류를 낸다.</summary>
    private sealed class CutAfterCommit(Func<Task> cut) : IAuditService
    {
        public bool On { get; set; }

        public async Task LogAsync(string actionType, string entityType, string? entityId = null, string? beforeJson = null,
            string? afterJson = null, string? reason = null, IDbTransaction? tx = null, CancellationToken ct = default)
        {
            if (!On) return;
            await cut();
            throw new InvalidOperationException("기록 오류");
        }
    }
}
