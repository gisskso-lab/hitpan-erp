using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.Common;
using HitPan.Application.DTOs.Bom;
using HitPan.Application.DTOs.Finance;
using HitPan.Application.DTOs.Stock;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Web.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261230 결함 60 — 분개를 안 만들거나 안 만들 수 있는 입구(재고 이송 · 생산 · 해체 · 어음 · 카드결제 · 은행거래)도 마감한 달을 막는지.
/// 출하 DDL 로 만든 격리 DB 에서 진짜 함수를 부른다. 자재 단가를 0 으로 두어 생산 · 해체도 분개가 없는 길로 잰다.
/// </summary>
[Collection("DeviceAndKeyGate")]
public sealed class MonthClosedGuardGateTests : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private readonly LegacyBalanceMatchDbFixture _fx;
    public MonthClosedGuardGateTests(LegacyBalanceMatchDbFixture fx) => _fx = fx;

    private readonly string T = Guid.NewGuid().ToString();

    [Fact(DisplayName = "결함 60 마감한 달 — 이송 · 생산 · 해체 · 어음 등록 · 어음 상태 · 카드결제 · 은행거래가 거절되고 줄 · 재고 · 상태 그대로, 다시 열면 모두 됨")]
    public async Task ClosedMonth_EveryEntry_Refused()
    {
        if (!_fx.Available) { DbGateEnvironment.SkipOrFail("MonthClosedGuardGate"); return; }
        await using var db = new MySqlConnection(_fx.DbConnString());
        await db.OpenAsync();
        var (from, to, bomId) = (Guid.NewGuid().ToString(), Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
        await db.ExecuteAsync("""
            INSERT INTO warehouses (warehouse_id, tenant_id, wh_code, wh_name, wh_type, is_active, created_at, updated_at) VALUES
              (@from, @T, 'MAIN', '기본창고', 'main', 1, NOW(6), NOW(6)), (@to, @T, 'SUB', '둘째창고', 'main', 1, NOW(6), NOW(6))
            """, new { from, to, T });
        var material = await CommonJournalGateTests.InsertItemAsync(db, T, "material");
        var product = await CommonJournalGateTests.InsertItemAsync(db, T, "product");
        await db.ExecuteAsync("""
            INSERT INTO item_stock (stock_id, tenant_id, item_id, warehouse_id, current_qty) VALUES (UUID(), @T, @material, @from, 100), (UUID(), @T, @product, @from, 10);
            INSERT INTO bom_headers (bom_id, tenant_id, product_item_id, bom_name) VALUES (@bomId, @T, @product, '시험 BOM');
            INSERT INTO bom_items (bom_item_id, bom_id, tenant_id, material_item_id, qty) VALUES (UUID(), @bomId, @T, @material, 2);
            """, new { T, material, product, from, bomId });
        var today = BusinessDate.Today;
        var bank = new BillsCardsBankService(db, NullLogger<BillsCardsBankService>.Instance);
        var bom = new BomService(db, Mock.Of<IEventPublisher>(), Mock.Of<IAuditService>());
        var stock = new StockService(Mock.Of<IUnitOfWork>(), Mock.Of<ICurrentTenant>(), db, Mock.Of<IAuditService>());
        var bill = await bank.CreateBillAsync(T, new CreateBillRequest { BillNo = "B-0", IssueDate = today, Amount = 1_000m });
        var acts = new (string Name, Func<Task> Act)[]
        {
            ("이송", () => stock.TransferStockAsync(T, "u", new StockTransferRequest { ItemId = material, FromWarehouseId = from, ToWarehouseId = to, Qty = 1m })),
            ("생산", () => bom.AssembleAsync(new BomAssembleDto { BomId = bomId, ProduceQty = 1m }, T, "u")),
            ("해체", () => bom.DisassembleAsync(new BomAssembleDto { BomId = bomId, ProduceQty = 1m }, T, "u")),
            ("어음 등록", () => bank.CreateBillAsync(T, new CreateBillRequest { BillNo = "B-1", IssueDate = today, Amount = 1_000m })),
            ("어음 상태", () => bank.UpdateBillStatusAsync(T, bill, new UpdateBillStatusRequest { Status = "paid", SettledDate = today })),
            ("카드결제", () => bank.CreateCardPaymentAsync(T, new CreateCardPaymentRequest { CardNo = "1", PaymentDate = today, TotalAmount = 1_000m })),
            ("은행거래", () => bank.CreateBankTxAsync(T, new CreateBankTxRequest { AccountNo = "1", TxDate = today, Amount = 1_000m })),
        };

        await SetClosingAsync(db, today, "closed");
        var before = await SnapshotAsync(db);
        foreach (var (name, act) in acts)
        {
            var ex = await Record.ExceptionAsync(act);
            Assert.True(ex is InvalidOperationException && ex.Message.StartsWith($"{today.Year}년 {today.Month}월은 마감된 기간입니다", StringComparison.Ordinal),
                $"{name} 이 마감한 달을 안 막았다: {ex?.Message ?? "그대로 적힘"}");
            Assert.True(before == await SnapshotAsync(db), $"{name} 이 막히고도 자료를 남겼다");
        }

        await SetClosingAsync(db, today, "reopened");
        foreach (var (name, act) in acts)
        {
            before = await SnapshotAsync(db);
            await act();
            Assert.True(before != await SnapshotAsync(db), $"{name} 이 다시 연 달에 안 적혔다");
        }
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM journal_entries WHERE tenant_id=@T", new { T }));   // 분개 쪽 검사가 대신 막아 준 것이 아니다
    }

    private Task SetClosingAsync(MySqlConnection db, DateTime day, string status) => db.ExecuteAsync("""
        INSERT INTO monthly_closing (closing_id, tenant_id, `year_month`, status) VALUES (UUID(), @T, @Ym, @S)
        ON DUPLICATE KEY UPDATE status = @S
        """, new { T, Ym = day.ToString("yyyyMM"), S = status });

    private Task<string> SnapshotAsync(MySqlConnection db) => db.QuerySingleAsync<string>("""
        SELECT CONCAT_WS('/', (SELECT COUNT(*) FROM stock_ledger WHERE tenant_id=@T), (SELECT COUNT(*) FROM stock_adjust_logs WHERE tenant_id=@T),
          (SELECT GROUP_CONCAT(CONCAT(item_id, warehouse_id, ':', current_qty) ORDER BY item_id, warehouse_id) FROM item_stock WHERE tenant_id=@T),
          (SELECT GROUP_CONCAT(CONCAT(bill_no, status, COALESCE(settled_date, '-')) ORDER BY bill_no) FROM bills WHERE tenant_id=@T),
          (SELECT COUNT(*) FROM card_payments WHERE tenant_id=@T), (SELECT COUNT(*) FROM bank_transactions WHERE tenant_id=@T))
        """, new { T })!;
}

/// <summary>결함 60 — DB 없이 재는 것: 어느 날짜를 보는지, 쓰기 전에 막는지, 화면이 까닭을 받는지.</summary>
public sealed class MonthClosedGuardTests
{
    private static readonly DateTime Sep = new(2026, 9, 10), Oct = new(2026, 10, 10), Nov = new(2026, 11, 10);

    [Theory(DisplayName = "결함 60 이번 달을 닫았으면 이송 · 생산 · 해체는 자재 단가가 0(분개 없음)이어도 한 줄도 쓰기 전에 거절")]
    [InlineData("transfer")]
    [InlineData("assemble")]
    [InlineData("disassemble")]
    public async Task Stock_RefusedBeforeAnyWrite(string kind)
    {
        foreach (var closed in new[] { true, false })
        {
            var db = StockBook(closed ? BusinessDate.Today.ToString("yyyyMM") : "-");
            var bom = new BomService(db, Mock.Of<IEventPublisher>(), Mock.Of<IAuditService>());
            var dto = new BomAssembleDto { BomId = "B", ProduceQty = 1m };
            Func<Task> act = kind switch
            {
                "transfer" => () => new StockService(Mock.Of<IUnitOfWork>(), Mock.Of<ICurrentTenant>(), db, Mock.Of<IAuditService>())
                    .TransferStockAsync("t", "u", new StockTransferRequest { ItemId = "A", FromWarehouseId = "W1", ToWarehouseId = "W2", Qty = 1m }),
                "assemble" => () => bom.AssembleAsync(dto, "t", "u"),
                _ => () => bom.DisassembleAsync(dto, "t", "u"),
            };
            await ExpectAsync(act, db, closed);
        }
    }

    [Theory(DisplayName = "결함 60 어음 · 카드결제 · 은행거래 — 발행일 · 결제일 · 거래일의 달을 닫았으면 거절, 다른 달이면 적힘")]
    [InlineData("bill")]
    [InlineData("card")]
    [InlineData("bank")]
    public async Task Money_RefusedByItsOwnDate(string kind)
    {
        foreach (var closed in new[] { true, false })
        {
            var db = Months(closed ? "202609" : "202610");
            Func<Task> act = kind switch
            {
                "bill" => () => Bank(db).CreateBillAsync("t", new CreateBillRequest { BillNo = "1", IssueDate = Sep, MaturityDate = Oct, Amount = 1m }),
                "card" => () => Bank(db).CreateCardPaymentAsync("t", new CreateCardPaymentRequest { CardNo = "1", PaymentDate = Sep, TotalAmount = 1m }),
                _ => () => Bank(db).CreateBankTxAsync("t", new CreateBankTxRequest { AccountNo = "1", TxDate = Sep, Amount = 1m }),
            };
            await ExpectAsync(act, db, closed);
        }
    }

    [Theory(DisplayName = "결함 60 어음 상태 — 새 할인일 · 결제일과 덮이는 옛 날짜를 보고, 안 덮는 날짜는 안 본다")]
    [InlineData("202611", null, "settle", true)]            // 11월에 결제하는데 11월을 닫음
    [InlineData("202611", null, "discount", true)]          // 11월에 할인하는데 11월을 닫음
    [InlineData("202609", "settled", "settle", true)]       // 9월에 적힌 결제일을 11월로 덮음, 9월을 닫음
    [InlineData("202609", "discounted", "settle", false)]   // 9월에 할인한 어음을 11월에 결제, 9월을 닫음
    [InlineData("202609", null, "settle", false)]
    public async Task BillStatus_LooksAtNewAndOverwrittenDates(string closedYm, string? old, string change, bool refused)
    {
        var db = Months(closedYm, new object?[] { old == "discounted" ? Sep : null, old == "settled" ? Sep : null });
        var req = change == "settle"
            ? new UpdateBillStatusRequest { Status = "paid", SettledDate = Nov }
            : new UpdateBillStatusRequest { Status = "discounted", DiscountDate = Nov };
        await ExpectAsync(() => Bank(db).UpdateBillStatusAsync("t", "B", req), db, refused);
    }

    [Fact(DisplayName = "결함 60 어음 · 카드결제 · 은행거래 화면이 서버의 까닭을 그대로 받는다")]
    public async Task Web_ShowsReason()
    {
        const string reason = "2026년 9월은 마감된 기간입니다. 월마감에서 그 달을 다시 연 뒤 고쳐 주세요.";
        var web = new HitPan.Web.Services.BillsCardsBankService(new HttpClient(new Reply(reason)) { BaseAddress = new Uri("http://test/") });
        Assert.Equal((false, reason), await web.CreateBillAsync(new CreateBillModel()));
        Assert.Equal((false, reason), await web.UpdateBillStatusAsync("B", new UpdateBillStatusModel()));
        Assert.Equal((false, reason), await web.CreateCardPaymentAsync(new CreateCardPaymentModel()));
        Assert.Equal((false, reason), await web.CreateBankTxAsync(new CreateBankTxModel()));
    }

    // ── 받침 ──────────────────────────────────────────────────────────────

    private static async Task ExpectAsync(Func<Task> act, ScriptedConnection db, bool refused)
    {
        if (refused)
        {
            Assert.Contains("마감된 기간", (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message);
            Assert.Empty(db.Writes);
            Assert.Equal(0, db.Commits);
            return;
        }
        await act();
        Assert.NotEmpty(db.Writes);
        Assert.Empty(db.WritesTo("INSERT INTO journal_"));   // 분개가 없는 길이다
        Assert.Equal(1, db.Commits);
    }

    private static BillsCardsBankService Bank(ScriptedConnection db) => new(db, NullLogger<BillsCardsBankService>.Instance);

    /// <summary>거래 안의 검사(나눠 잠금)에서만 닫혔다고 답한다 — 거래 밖에서 보는 것으로는 초록이 안 된다.</summary>
    private static ScriptedRows? Closing(string sql, IReadOnlyDictionary<string, object?> args, string closedYm)
        => sql.Contains("LOCK IN SHARE MODE") && (string?)args["Ym"] == closedYm ? ScriptedRows.One("closed") : null;

    private static ScriptedConnection Months(string closedYm, object?[]? oldDates = null) => new((sql, args) =>
        sql.Contains("FROM monthly_closing") ? Closing(sql, args, closedYm)
        : sql.Contains("discount_date AS Discount") ? new("Discount,Settled", oldDates ?? new object?[] { null, null })
        : null);

    private static ScriptedConnection StockBook(string closedYm) => new((sql, args) =>
        sql.Contains("FROM monthly_closing") ? Closing(sql, args, closedYm)
        : sql.Contains("bh.bom_id AS BomId") ? new("BomId,ProductItemId,BomName", new object?[] { "B", "P", "시험 BOM" })
        : sql.Contains("bi.bom_item_id AS BomItemId") ? new("MaterialItemId,MaterialItemName,Unit,Qty,LossRate,CurrentStock", new object?[] { "A", "자재", "EA", 2m, 0m, 1_000m })
        : sql.Contains("SELECT COUNT(*) FROM warehouses") ? ScriptedRows.One(1L)   // 결함 91 — 이송이 받는 창고를 먼저 본다
        : sql.Contains("SELECT warehouse_id FROM warehouses") ? ScriptedRows.One("W")
        : sql.Contains("FROM bom_headers h JOIN items i") ? new("Bom,Active,Product,Deleted", new object?[] { "시험 BOM", true, "제품", false })   // 지우지 않은 BOM · 완제품
        : sql.Contains("SELECT item_id, warehouse_id FROM item_stock") ? new("ItemId,WarehouseId", new object?[] { "P", "W" }, new object?[] { "A", "W" })   // 잠글 재고 줄
        : sql.Contains("SELECT warehouse_id, current_qty FROM item_stock") ? new("WarehouseId,Qty", new object?[] { "W", 1_000m })   // 완제품이 창고마다 몇 개
        : sql.Contains("FROM item_stock") ? ScriptedRows.One(1_000m)
        : null);

    private sealed class Reply(string reason) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent($$"""{"error":"{{reason}}"}""", Encoding.UTF8, "application/json") });
    }
}
