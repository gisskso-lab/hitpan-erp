using System;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.Services;
using HitPan.Contracts.Sales;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261229 결함 34 — 판매반품의 마이너스 계산서: 금액 · 이음 · 한 장 · 다시 내기, 그리고 원 계산서나 반품만 취소돼 홀로 남지 않는가.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Fact(DisplayName = "결함 34 반품 1,800 — 계산서 −1,800 · −180, 비고에 반품 번호, 원 계산서와 이어지고 그 계산서와 장부는 그대로, 두 번째는 거절")]
    public async Task CreditNote_AmountsAndLinks()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CreditNote_AmountsAndLinks));
        if (w is null) return;
        var (delivery, ret) = await w.ReturnedAsync(20m, 18m);
        var original = await w.IssueInvoiceAsync(delivery);
        var books = await w.Db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM journal_entries WHERE tenant_id = @T", new { w.T });

        var note = await w.IssueCreditNoteAsync(ret);
        Assert.Equal((-1800m, -180m, original.InvoiceNo), (note.AmountTotal, note.VatTotal, note.OriginalInvoiceNo));
        Assert.Equal((original.InvoiceId, $"반품전표 : {note.ReturnNo}", "판매반품", delivery), await w.Db.QuerySingleAsync<(string, string, string, string)>(
            "SELECT amendment_of, remark1, amendment_reason, delivery_id FROM tax_invoices WHERE invoice_id = @Id", new { Id = note.InvoiceId }));
        Assert.Equal((2000m, 200m, "issued"), await w.Db.QuerySingleAsync<(decimal, decimal, string)>(
            "SELECT amount_total, vat_total, status FROM tax_invoices WHERE invoice_id = @Id", new { Id = original.InvoiceId }));
        Assert.Equal(books, await w.Db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM journal_entries WHERE tenant_id = @T", new { w.T }));

        var detail = await w.Sales.GetSalesReturnDetailAsync(ret, w.T);
        Assert.Equal((note.InvoiceNo, original.InvoiceNo), (detail!.CreditNoteNo, detail.SourceInvoiceNo));
        Assert.Equal("already_issued", await w.RefusedAsync(() => w.IssueCreditNoteAsync(ret)));
        Assert.Equal(1L, await w.LiveCreditNotesAsync());
    }

    [Fact(DisplayName = "결함 34 마이너스 계산서를 취소하면 같은 반품에 다시 낼 수 있음 — 두 번 되풀이해도 됨")]
    public async Task CreditNote_CancelThenReissue()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CreditNote_CancelThenReissue));
        if (w is null) return;
        var (delivery, ret) = await w.ReturnedAsync(20m, 18m);
        await w.IssueInvoiceAsync(delivery);
        for (var i = 0; i < 2; i++) await w.CancelInvoiceAsync((await w.IssueCreditNoteAsync(ret)).InvoiceId);
        Assert.Null((await w.Sales.GetSalesReturnDetailAsync(ret, w.T))!.CreditNoteNo);
        await w.IssueCreditNoteAsync(ret);
        Assert.Equal(1L, await w.LiveCreditNotesAsync());
    }

    [Fact(DisplayName = "결함 34 원 계산서보다 마이너스 계산서를 먼저 내도 원 거래명세서의 계산서를 낼 수 있음 · 두 번째 일반 계산서는 전처럼 거절")]
    public async Task CreditNote_DoesNotBlockOriginalInvoice()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CreditNote_DoesNotBlockOriginalInvoice));
        if (w is null) return;
        var (delivery, ret) = await w.ReturnedAsync(20m, 18m);
        Assert.Null((await w.IssueCreditNoteAsync(ret)).OriginalInvoiceNo);
        await w.IssueInvoiceAsync(delivery);
        Assert.Equal("already_issued", await w.RefusedAsync(() => w.IssueInvoiceAsync(delivery)));
    }

    [Fact(DisplayName = "결함 34 취소된 계산서는 원 계산서로 잇지 않고, 다시 낸 계산서와 이음")]
    public async Task CreditNote_SkipsCanceledOriginal()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CreditNote_SkipsCanceledOriginal));
        if (w is null) return;
        var (delivery, ret) = await w.ReturnedAsync(20m, 18m);
        await w.CancelInvoiceAsync((await w.IssueInvoiceAsync(delivery)).InvoiceId);
        var again = await w.IssueInvoiceAsync(delivery);
        Assert.Equal(again.InvoiceNo, (await w.IssueCreditNoteAsync(ret)).OriginalInvoiceNo);
    }

    [Fact(DisplayName = "결함 34 마이너스 계산서가 살아 있으면 반품취소 거절(장부 그대로) — 그것을 취소하면 반품 · 계산서 · 매출이 차례로 취소됨")]
    public async Task CancelSalesReturn_WithLiveCreditNote_IsRejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CancelSalesReturn_WithLiveCreditNote_IsRejected));
        if (w is null) return;
        var (delivery, ret) = await w.ReturnedAsync(20m, 18m);
        var original = await w.IssueInvoiceAsync(delivery);
        var note = await w.IssueCreditNoteAsync(ret);
        var before = await w.FootprintAsync();

        var ex = await Rejects(() => w.Sales.CancelSalesReturnAsync(ret, w.T, "u"));
        Assert.Contains(note.InvoiceNo, ex.Message);
        Assert.Equal(before, await w.FootprintAsync());
        Assert.Equal("confirmed", await w.SalesReturnStatusAsync(ret));

        await w.CancelInvoiceAsync(note.InvoiceId);
        await w.Sales.CancelSalesReturnAsync(ret, w.T, "u");
        await w.CancelInvoiceAsync(original.InvoiceId);
        await w.Sales.CancelConfirmedDeliveryAsync(delivery, w.T, "u");
        Assert.Equal("cancelled", await w.DeliveryStatusAsync(delivery));
    }

    [Theory(DisplayName = "결함 34 마이너스 계산서가 살아 있으면 원 계산서 취소 거절(이음 칸이 빈 옛것도) — 마이너스 계산서 자신은 취소되고, 그 뒤에는 원 계산서도 취소됨")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancelInvoice_WithLiveCreditNote_IsRejected(bool old)
    {
        await using var w = await World.OpenAsync(_fx, nameof(CancelInvoice_WithLiveCreditNote_IsRejected));
        if (w is null) return;
        var (delivery, ret) = await w.ReturnedAsync(20m, 18m);
        var original = await w.IssueInvoiceAsync(delivery);
        var note = old ? await w.InvoiceAsync(delivery, no: "세-마-1", sourceType: "sales_return") : (await w.IssueCreditNoteAsync(ret)).InvoiceId;
        var before = await w.FootprintAsync();

        Assert.Equal("credit_note_alive", await w.RefusedAsync(() => w.CancelInvoiceAsync(original.InvoiceId)));
        Assert.Equal(before, await w.FootprintAsync());

        await w.CancelInvoiceAsync(note);
        await w.CancelInvoiceAsync(original.InvoiceId);
        Assert.Equal(0L, await w.Db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM tax_invoices WHERE tenant_id = @T AND status = 'issued'", new { w.T }));
    }

    [Fact(DisplayName = "결함 34 원 거래명세서 없는 반품의 마이너스 계산서 — 나가고, 취소한 뒤에도 발행이력에 거래처와 함께 보임")]
    public async Task CreditNote_WithoutDelivery_IsListed()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CreditNote_WithoutDelivery_IsListed));
        if (w is null) return;
        var item = await w.ItemAsync(stock: 100m);
        var ret = await w.CreateSalesReturnAsync(null, (item, null, 3m, false));
        await w.Sales.ConfirmSalesReturnAsync(ret, w.T, "u");
        var note = await w.IssueCreditNoteAsync(ret);
        await w.CancelInvoiceAsync(note.InvoiceId);

        var row = Assert.Single(await w.Tax.ListAsync(w.T, null, null, w.Partner));
        Assert.Equal((note.InvoiceNo, "시험 거래처", -300m, "canceled"), (row.InvoiceNo, row.PartnerName, row.AmountTotal, row.Status));
    }

    [Theory(DisplayName = "결함 34 마이너스 발행과 반품취소가 겹침 — 먼저 온 것만 되고, 취소된 반품에 계산서가 남지 않음")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CreditNoteAndReturnCancel_Overlap(bool issueFirst)
    {
        await using var w = await World.OpenAsync(_fx, nameof(CreditNoteAndReturnCancel_Overlap));
        if (w is null) return;
        var (_, ret) = await w.ReturnedAsync(20m, 18m);
        var issue = await w.WithTaxAsync(t => t.IssueCreditNoteAsync(new(ret, null), w.T, "u", null));
        var cancel = await w.WithSalesAsync(s => s.CancelSalesReturnAsync(ret, w.T, "u"));

        // 둘 다 반품 머리를 기다리게 세운다.
        var hold = ("SELECT return_id FROM sales_returns WHERE return_id = @Id FOR UPDATE", (object)new { Id = ret });
        var (first, second) = await w.OverlapAsync(hold, issueFirst ? issue : cancel, issueFirst ? cancel : issue);

        Assert.Null(first);
        if (issueFirst) Assert.Contains("마이너스 계산서를 먼저 취소하세요", second?.Message ?? "(취소됨)");
        else Assert.Equal("return_not_confirmed", Assert.IsType<TaxInvoiceException>(second).ErrorCode);
        Assert.Equal(issueFirst ? ("confirmed", 1L) : ("canceled", 0L), (await w.SalesReturnStatusAsync(ret), await w.LiveCreditNotesAsync()));
    }

    [Theory(DisplayName = "결함 34 마이너스 발행과 원 계산서 취소가 겹침 — 발행이 먼저면 취소는 거절, 취소가 먼저면 원 계산서 없는 계산서로 나감")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CreditNoteAndInvoiceCancel_Overlap(bool issueFirst)
    {
        await using var w = await World.OpenAsync(_fx, nameof(CreditNoteAndInvoiceCancel_Overlap));
        if (w is null) return;
        var (delivery, ret) = await w.ReturnedAsync(20m, 18m);
        var original = await w.IssueInvoiceAsync(delivery);
        var issue = await w.WithTaxAsync(t => t.IssueCreditNoteAsync(new(ret, null), w.T, "u", null));
        var cancel = await w.WithTaxAsync(t => t.CancelAsync(original.InvoiceId, new("시험"), w.T, "u"));

        var hold = ("SELECT delivery_id FROM sales_deliveries WHERE delivery_id = @Id FOR UPDATE", (object)new { Id = delivery });
        var (first, second) = await w.OverlapAsync(hold, issueFirst ? issue : cancel, issueFirst ? cancel : issue);

        Assert.Null(first);
        if (issueFirst) Assert.Equal("credit_note_alive", Assert.IsType<TaxInvoiceException>(second).ErrorCode);
        else Assert.Null(second);
        Assert.Equal(issueFirst ? original.InvoiceId : null, await w.Db.ExecuteScalarAsync<string?>(
            "SELECT amendment_of FROM tax_invoices WHERE tenant_id = @T AND source_type = 'sales_return'", new { w.T }));
        Assert.Equal(issueFirst ? "issued" : "canceled", await w.Db.ExecuteScalarAsync<string>(
            "SELECT status FROM tax_invoices WHERE invoice_id = @Id", new { Id = original.InvoiceId }));
    }

    private sealed partial class World
    {
        public TaxInvoiceService Tax => new(Db, NewUnitOfWork());

        public async Task<Func<Task>> WithTaxAsync(Func<TaxInvoiceService, Task> act)
        {
            var service = new TaxInvoiceService(await SideAsync(), NewUnitOfWork());
            return () => act(service);
        }

        /// <summary>팔아서 확정한 뒤 일부를 반품해 확정한 것.</summary>
        public async Task<(string Delivery, string Return)> ReturnedAsync(decimal sold, decimal returned)
        {
            var (item, delivery, line) = await SoldAsync(sold);
            var ret = await CreateSalesReturnAsync(delivery, (item, line, returned, false));
            await Sales.ConfirmSalesReturnAsync(ret, T, "u");
            return (delivery, ret);
        }

        public Task<TaxInvoiceResponse> IssueInvoiceAsync(string delivery) => Tax.IssueAsync(new(delivery, null), T, "u", null);
        public Task<CreditNoteResponse> IssueCreditNoteAsync(string ret) => Tax.IssueCreditNoteAsync(new(ret, null), T, "u", null);
        public Task<CancelTaxInvoiceResponse> CancelInvoiceAsync(string invoice) => Tax.CancelAsync(invoice, new("시험"), T, "u");

        public async Task<string> RefusedAsync(Func<Task> act) => (await Assert.ThrowsAsync<TaxInvoiceException>(act)).ErrorCode;

        public Task<long> LiveCreditNotesAsync()
            => Db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM tax_invoices WHERE tenant_id = @T AND source_type = 'sales_return' AND status = 'issued'", new { T });
    }
}
