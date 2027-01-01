using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HitPan.API.Controllers;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Interfaces;
using HitPan.Contracts.Sales;
using HitPan.Web.Models;
using HitPan.Web.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261229 결함 41 · 42 · 34 — 판매를 확정하거나 반품을 연 뒤 화면이 묻고 알리는 것. DB 를 쓰지 않는다.</summary>
public sealed partial class SaleConfirmFollowUpTests
{
    [Fact(DisplayName = "결함 41 확정된 건과 재고가 모자라 실패한 건의 후보를 묻고, 다른 까닭으로 실패한 건은 안 물음")]
    public void AutoOrder_AsksForConfirmedAndShortage()
    {
        var response = new BulkConfirmApiResponse
        {
            Success = new List<string> { "A", "B" },
            Failed = new List<BulkConfirmFailedItem>
            {
                new() { Id = "C", Reason = "재고가 부족합니다." },
                new() { Id = "D", Reason = "마감된 기간입니다." },
                new() { Id = null, Reason = "재고가 부족합니다." },
            },
        };
        Assert.Equal(new[] { "A", "B", "C" }, AutoOrderPrompt.TargetIds(response));
        Assert.Equal(new[] { "C" }, AutoOrderPrompt.StockShortageIds(response));
    }

    [Fact(DisplayName = "결함 41 두 전표에 같은 품목이 있어도 한 번만 묻고 한 번만 발주함")]
    public void AutoOrder_MergesSameItem()
    {
        static AutoOrderCandidateModel C(string id, string reason) => new() { ItemId = id, ItemName = "상품" + id, Reason = reason };
        var merged = AutoOrderPrompt.Merge(new[]
        {
            new[] { C("1", "below_safety"), C("2", "out_of_stock") },
            new[] { C("2", "out_of_stock"), C("3", "below_safety") },
        });

        Assert.Equal(new[] { "1", "2", "3" }, merged.Select(x => x.ItemId));
        var text = AutoOrderPrompt.BuildText(merged);
        Assert.Contains("재고가 없는 품목: 1건", text);
        Assert.Contains("안전재고 이하 품목: 2건", text);
        Assert.DoesNotContain("확정 실패", text);
        Assert.Contains("확정 실패한 거래명세서 1건", AutoOrderPrompt.BuildText(merged, 1));
    }

    // ── 결함 42 ────────────────────────────────────────────

    private static SalesController Api(Mock<ISalesService> sales)
    {
        var context = new ControllerContext { HttpContext = new DefaultHttpContext() };
        context.HttpContext.Items["TenantId"] = "T";
        return new SalesController(sales.Object) { ControllerContext = context };
    }

    private static List<string> WarningsOf(IActionResult result)
    {
        var body = Assert.IsType<OkObjectResult>(result).Value!;
        return Assert.IsType<List<string>>(body.GetType().GetProperty("warnings")!.GetValue(body));
    }

    [Fact(DisplayName = "결함 42 한 건 · 일괄 확정 응답 — 확정하기 전에 읽은 창고 모자람이 실리고, 확정하지 못한 건의 것은 안 실림")]
    public async Task Confirm_ReturnsWarehouseShortages()
    {
        var calls = new List<string>();
        var sales = new Mock<ISalesService>();
        sales.Setup(x => x.GetWarehouseShortagesAsync(It.IsAny<string>(), "T", It.IsAny<CancellationToken>()))
            .Callback((string id, string _, CancellationToken _) => calls.Add("읽기" + id))
            .ReturnsAsync((string id, string _, CancellationToken _) => id == "넉넉"
                ? new List<WarehouseShortageDto>()
                : new List<WarehouseShortageDto> { new() { ItemName = id, WarehouseName = "본사 창고", ShortQty = 3m, OtherQty = 7m } });
        sales.Setup(x => x.ConfirmDeliveryAsync(It.IsAny<string>(), It.IsAny<ConfirmDeliveryRequest>(), It.IsAny<CancellationToken>()))
            .Returns((string id, ConfirmDeliveryRequest _, CancellationToken _) =>
            {
                calls.Add("확정" + id);
                return id == "실패" ? Task.FromException(new InvalidOperationException("마감")) : Task.CompletedTask;
            });
        const string expected = "본사 창고에 A 3개가 모자랍니다. 다른 창고에서 옮기세요.";

        Assert.Equal(new[] { expected }, WarningsOf(await Api(sales).ConfirmDelivery("A", new(), default)));
        Assert.Equal(new[] { "읽기A", "확정A" }, calls);
        Assert.Empty(WarningsOf(await Api(sales).ConfirmDelivery("넉넉", new(), default)));
        Assert.Equal(new[] { expected }, WarningsOf(await Api(sales).BulkConfirmDeliveries(new() { DeliveryIds = new() { "A", "넉넉", "실패" } }, default)));
    }

    [Fact(DisplayName = "결함 42 창고 모자람을 읽다가 오류가 나도 확정은 됨")]
    public async Task Confirm_ShortageReadFails_StillConfirms()
    {
        var sales = new Mock<ISalesService>();
        sales.Setup(x => x.GetWarehouseShortagesAsync("A", "T", It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("x"));
        Assert.Empty(WarningsOf(await Api(sales).ConfirmDelivery("A", new(), default)));
        sales.Verify(x => x.ConfirmDeliveryAsync("A", It.IsAny<ConfirmDeliveryRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact(DisplayName = "결함 42 다른 창고에도 없으면 옮기라는 말을 안 함 · 화면 글은 확정했다는 말로 시작")]
    public void ShortageText()
    {
        Assert.Equal("본사 창고에 A 1.5개가 모자랍니다.", new WarehouseShortageDto { ItemName = "A", WarehouseName = "본사 창고", ShortQty = 1.5m }.Message);
        Assert.Equal("확정했습니다. 가 / 나", WarehouseShortageText.Build(new[] { "가", "나" }));
        Assert.EndsWith("외 1건", WarehouseShortageText.Build(new[] { "1", "2", "3", "4", "5", "6" }));
    }

    [Fact(DisplayName = "결함 42 화면 서비스 — 확정 응답의 알림 글을 돌려주고, 본문이 비어도 확정된 것으로 봄")]
    public async Task ConfirmAsync_ReturnsWarnings()
    {
        async Task<List<string>> Run(string body) => await new DeliveryService(
            new HttpClient(new Reply(body)) { BaseAddress = new Uri("http://localhost/") }, NullLogger<DeliveryService>.Instance)
            .ConfirmAsync(new DeliveryDraftModel { Id = "A" });
        Assert.Equal(new[] { "가" }, await Run("""{"id":"A","warnings":["가"]}"""));
        Assert.Empty(await Run("""{"id":"A"}"""));
        Assert.Empty(await Run(""));
    }

    // ── 결함 34 ────────────────────────────────────────────

    [Fact(DisplayName = "결함 34 발행 전 확인 글 — 마이너스 금액과 원 계산서 번호, 원 계산서가 없으면 없다고 적음")]
    public void CreditNoteConfirmText()
    {
        var detail = new SalesReturnDetailModel { ReturnNo = "반-1", TotalAmount = 1800m, VatAmount = 180m, SourceInvoiceNo = "세-1" };
        var text = CreditNoteText.Confirm(detail);
        Assert.Contains("공급가액 -1,800원 · 부가세 -180원 · 합계 -1,980원", text);
        Assert.Contains("원 계산서: 세-1", text);
        detail.SourceInvoiceNo = null;
        Assert.Contains("원 계산서가 없습니다", CreditNoteText.Confirm(detail));
    }

    [Fact(DisplayName = "D9 1번 계산서 취소 확인 글 — 홈택스에서 이미 발행했으면 취소하지 말라고 알리고, 마이너스 계산서에는 또 내라고 하지 않음")]
    public void CancelConfirmText()
    {
        var plain = TaxInvoiceCancelText.Confirm("세-1", isCreditNote: false);
        Assert.StartsWith("세-1 계산서를 취소하시겠습니까?", plain);
        Assert.EndsWith("홈택스에서 이미 발행했다면 취소하지 말고 마이너스 계산서를 내세요.", plain);

        var note = TaxInvoiceCancelText.Confirm("세-2", isCreditNote: true);
        Assert.EndsWith("홈택스에서 이미 발행했다면 취소하지 마세요.", note);
        Assert.DoesNotContain("내세요", note);
    }

    [Fact(DisplayName = "D9 1번 발행이력 화면 이음(글자만 봄) — 작성일이 발행일 앞에 있고, 취소 확인 창이 그 글을 부름")]
    public void HistoryPage_Wiring()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !System.IO.Directory.Exists(System.IO.Path.Combine(dir, "src", "HitPan.Web"))) dir = System.IO.Directory.GetParent(dir)?.FullName;
        var page = System.IO.File.ReadAllText(System.IO.Path.Combine(dir!, "src", "HitPan.Web", "Pages", "Sales", "TaxInvoiceHistoryPage.razor"));
        Assert.Matches(@"<MudTh>작성일</MudTh>\s*<MudTh>발행일</MudTh>", page);
        Assert.Matches(@"@context\.WrittenDate[\s\S]{0,60}?@context\.IssuedAt", page);
        Assert.Contains("TaxInvoiceCancelText.Confirm(item.ApprovalNumber, item.IsCreditNote)", page);
    }

    [Fact(DisplayName = "결함 44 발행이력 화면(글자만 봄) — 공급가 · 부가세 · 합계 · 비고 칸이 있고, 보낸 계산서에는 [취소]가 없고, 개발 글이 없고, 읽는 이름이 서버의 것과 같음")]
    public void HistoryPage_AmountsAndNoDevText()
    {
        var page = SourceText.StripComments(TestSource.Read("src", "HitPan.Web", "Pages", "Sales", "TaxInvoiceHistoryPage.razor"));
        foreach (var head in new[] { "계산서번호", "공급가", "부가세", "합계", "비고" }) Assert.Contains($">{head}</MudTh>", page);
        Assert.Matches(@"@context\.SupplyAmount[\s\S]*?@context\.VatAmount[\s\S]*?@context\.TotalAmount[\s\S]*?@context\.Remark", page);
        Assert.Matches(@"_invoice\.Actions\.Delete[^{]*&& !context\.Sent\)\s*\{\s*<MudButton[^>]*OnCancelClick", page.Replace("@(() => ", ""));
        Assert.Contains("TaxInvoiceDetailDialog>(", page);
        foreach (var bad in new[] { "W3", "방식 A", "승인번호", ">공급자<", "재발행", "ex.Message" }) Assert.DoesNotContain(bad, page);

        // 이름이 하나라도 어긋나면 그 칸이 늘 비어 보인다.
        var server = typeof(HitPan.Contracts.Sales.TaxInvoiceListItem).GetProperties().Select(p => char.ToLowerInvariant(p.Name[0]) + p.Name[1..]).ToHashSet();
        var read = System.Text.RegularExpressions.Regex.Matches(page, @"JsonPropertyName\(""(\w+)""\)").Select(m => m.Groups[1].Value).ToList();
        Assert.Contains("remark", read);
        Assert.Contains("originalInvoiceNo", read);
        Assert.Contains("sent", read);
        Assert.All(read, name => Assert.Contains(name, server));
    }

    [Fact(DisplayName = "결함 34 화면 서비스 — 반품 번호와 받은 열쇠를 그대로 보내고, 거절되면 서버의 글을 보여 줌")]
    public async Task IssueCreditNote_SendsKey()
    {
        var reply = new Reply("""{"invoiceNo":"세-9"}""");
        var ok = await Service(reply).IssueCreditNoteAsync("R", "key");
        Assert.Equal((true, "세-9"), (ok.Success, ok.InvoiceNo));
        var sent = Assert.Single(reply.Seen);
        Assert.EndsWith("api/sales/tax-invoices/credit-notes", sent.RequestUri!.ToString());
        Assert.Equal("key", Assert.Single(sent.Headers.GetValues("Idempotency-Key")));

        var no = await Service(new Reply("""{"error":"already_issued","message":"이미 마이너스 계산서(세-9)가 발행된 반품입니다."}""", HttpStatusCode.Conflict)).IssueCreditNoteAsync("R", "key");
        Assert.Equal((false, "이미 마이너스 계산서(세-9)가 발행된 반품입니다."), (no.Success, no.ErrorMessage));

        static TaxInvoiceApiService Service(Reply reply) => new(new HttpClient(reply) { BaseAddress = new Uri("http://localhost/") });
    }

    [Fact(DisplayName = "결함 34 원 계산서 취소가 거절되면 충돌(409)과 마이너스 계산서 번호가 든 글을 돌려줌")]
    public async Task CancelInvoice_CreditNoteAlive_Conflict()
    {
        const string text = "마이너스 계산서 세-9이(가) 살아 있습니다. 먼저 취소하세요.";
        var tax = new Mock<ITaxInvoiceService>();
        tax.Setup(x => x.CancelAsync("I", It.IsAny<CancelTaxInvoiceRequest>(), "T", "U", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HitPan.Application.Services.TaxInvoiceException("credit_note_alive", text));
        var context = new ControllerContext { HttpContext = new DefaultHttpContext() };
        context.HttpContext.Items["TenantId"] = "T";
        context.HttpContext.Items["UserId"] = "U";

        var result = await new TaxInvoiceController(tax.Object) { ControllerContext = context }.Cancel("I", new("시험"), default);
        Assert.Equal(text, Assert.IsType<TaxInvoiceErrorResponse>(Assert.IsType<ConflictObjectResult>(result).Value).Message);
    }

    private sealed class Reply(string body, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Seen { get; } = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Seen.Add(request);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
