using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Dapper;
using HitPan.API.Controllers;
using HitPan.Application.Common;
using HitPan.Application.DTOs.Document;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Web.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

// 20261230 결함 58 · 59 · 78 — 수금 · 지급 삭제, 30일 알림, 담당 사원이 적힌 전표의 엑셀.
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Theory(DisplayName = "결함 58 수금삭제_반대분개와_미수복귀 · 지급삭제 — 원래 분개는 그대로, 뒤집은 분개 한 벌, 남은 돈이 돌아오고 이력에서 빠짐. 마감한 달이면 거절")]
    [InlineData(false, 1_000, 110_000)]
    [InlineData(true, 1_200, 132_000)]
    public async Task DeleteMoney_ReversesOnce(bool purchase, int qty, int amount)
    {
        await using var w = await World.OpenAsync(_fx, nameof(DeleteMoney_ReversesOnce));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 2_000m);
        var doc = purchase ? (await w.ReceiptAsync(item, qty, w.Main)).ReceiptId : (await w.DeliveryAsync(null, null, item, qty, w.Main)).DeliveryId;
        if (purchase) await w.Purchase.ConfirmReceiptAsync(doc, new ConfirmReceiptRequest());
        else await w.ConfirmDeliveryAsync(doc);

        Task<string> Save() => purchase ? w.Money.CreatePaymentAsync(w.Pay(amount, doc), w.T, "u") : w.Money.CreateCollectionAsync(w.Collect(amount, doc), w.T, "u");
        Task Delete(string id) => purchase ? w.Money.DeletePaymentAsync(id, w.T) : w.Money.DeleteCollectionAsync(id, w.T);
        async Task<decimal> LeftAsync() => purchase
            ? (await w.Money.GetPayablesAsync(w.T)).Documents.Sum(d => d.Outstanding)
            : (await w.Money.GetReceivablesAsync(w.T)).Documents.Sum(d => d.Outstanding);
        async Task<int> HistoryAsync() => purchase
            ? (await w.Money.GetPaymentsAsync(w.T)).Count
            : (await w.Money.GetCollectionsPagedAsync(w.T, new PagedRequest { Page = 1, PageSize = 50 })).Items.Count();
        var kind = purchase ? "payment" : "collection";

        var id = await Save();
        Assert.Equal((0m, 1), (await LeftAsync(), await HistoryAsync()));
        var booked = await w.EntryLinesAsync(kind, id);
        Assert.Equal(2, booked.Count);

        await Delete(id);
        Assert.Equal(((decimal)amount, 0), (await LeftAsync(), await HistoryAsync()));
        Assert.Equal(booked, await w.EntryLinesAsync(kind, id));
        Assert.Equal(booked.Select(l => (l.Account, l.Credit, l.Debit)), await w.EntryLinesAsync($"{kind}_cancel", id));

        var second = await Save();
        await w.CloseMonthAsync($"{Day:yyyyMM}");
        Assert.Contains("마감된 기간", (await Assert.ThrowsAsync<InvalidOperationException>(() => Delete(second))).Message);
        Assert.Equal((0m, 1), (await LeftAsync(), await HistoryAsync()));
        Assert.Empty(await w.EntryLinesAsync($"{kind}_cancel", second));
    }

    [Theory(DisplayName = "결함 59 Aging_30일안이면_0곳 — 어제 · 30일 전 명세서만 있으면 경고 대상이 아니고, 31일 전이면 대상. 화면이 읽는 모양 그대로")]
    [InlineData(1, false)]
    [InlineData(30, false)]
    [InlineData(31, true)]
    public async Task Aging_CountsOver30Days(int days, bool over)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Aging_CountsOver30Days));
        if (w is null) return;
        await w.SoldAsync(100m);
        await w.Db.ExecuteAsync("UPDATE sales_deliveries SET delivery_date = CURDATE() - INTERVAL @Days DAY WHERE tenant_id = @T", new { w.T, Days = days });

        var controller = new PartnerController(null!, null!, null!) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        controller.HttpContext.Items["TenantId"] = w.T;
        var ok = Assert.IsType<OkObjectResult>(await controller.GetAging(w.Db, CancellationToken.None));
        var sent = JsonSerializer.Serialize(((IEnumerable<object>)ok.Value!).Select(r => new Dictionary<string, object?>((IDictionary<string, object?>)r)));
        var row = Assert.Single(JsonSerializer.Deserialize<List<PartnerAgingRow>>(sent, new JsonSerializerOptions(JsonSerializerDefaults.Web))!);
        Assert.Equal((11_000m, over), (row.TotalUnpaid, row.IsOver30Days));
    }

    [Theory(DisplayName = "결함 78 담당 사원이 적힌 전표도 엑셀이 나오고 담당자 이름이 찍힘 — 견적 · 수주 · 거래명세서 · 세금계산서 · 발주")]
    [InlineData("quotation")]
    [InlineData("sales-order")]
    [InlineData("delivery")]
    [InlineData("tax-invoice")]
    [InlineData("purchase-order")]
    public async Task Excel_WithEmployee(string type)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Excel_WithEmployee));
        if (w is null) return;
        var item = await w.ItemAsync();
        var (table, key, id) = type switch
        {
            "quotation" => ("quotations", "quote_id", await w.Quotations.CreateAsync(w.T, new CreateQuotationRequest
            {
                PartnerId = w.Partner, QuoteDate = Day, Items = { new QuotationItemDto { ItemId = item, Qty = 1m, UnitPrice = 100m, Amount = 100m, VatAmount = 10m } },
            })),
            "sales-order" => ("sales_orders", "order_id", (await w.OrderAsync(item, 1m)).OrderId),
            "purchase-order" => ("purchase_orders", "po_id", (await w.PurchaseOrderAsync(item, 1m)).PoId),
            _ => ("sales_deliveries", "delivery_id", (await w.DeliveryAsync(null, null, item, 1m, w.Main)).DeliveryId),
        };
        Assert.Contains("담당자:", await w.ExcelTextsAsync(type, id));   // 담당이 빈 전표

        var employee = Guid.NewGuid().ToString();
        await w.Db.ExecuteAsync($"""
            INSERT INTO employees (employee_id, tenant_id, emp_no, emp_name, emp_type, join_date, is_active, created_at, updated_at)
            VALUES (@E, @T, 'E-1', '홍길동', 'regular', @Day, 1, NOW(6), NOW(6));
            UPDATE {table} SET employee_id = @E WHERE {key} = @Id;
            """, new { E = employee, w.T, Day, Id = id });
        Assert.Contains("담당자: 홍길동", await w.ExcelTextsAsync(type, id));
    }

    private sealed partial class World
    {
        /// <summary>그 전표로 생긴 분개 줄(계정 차례).</summary>
        public async Task<List<(string Account, decimal Debit, decimal Credit)>> EntryLinesAsync(string sourceType, string id)
            => (await Db.QueryAsync<(string, decimal, decimal)>("""
                SELECT l.account_code, l.debit_amount, l.credit_amount FROM journal_entries e JOIN journal_lines l ON l.entry_id = e.entry_id
                 WHERE e.tenant_id = @T AND e.source_type = @S AND e.source_id = @Id ORDER BY l.account_code
                """, new { T, S = sourceType, Id = id })).ToList();

        /// <summary>제품이 전표를 읽어 만든 엑셀 파일의 글자들.</summary>
        public async Task<List<string>> ExcelTextsAsync(string type, string id)
        {
            var api = new DocumentController(null!, null!, null!, null!, Quotations, Mock.Of<ICompanyService>(), Db, null!);
            var data = await (Task<DocumentDto>)typeof(DocumentController).GetMethod("LoadDocumentAsync", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(api, new object[] { type, id, T })!;
            using var book = new XLWorkbook(new MemoryStream(new ExcelExportService().GenerateExcel(data, type)));
            return book.Worksheets.SelectMany(s => s.CellsUsed()).Select(c => c.GetString().Trim()).ToList();
        }
    }
}
