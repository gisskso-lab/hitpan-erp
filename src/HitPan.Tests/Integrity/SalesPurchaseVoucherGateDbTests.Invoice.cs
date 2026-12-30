using System;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.Common;
using HitPan.Application.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261229 계산서 보완 — 국세청에 보낸 것은 취소 못 함 · 발행 검사는 거래명세서를 잠근 뒤 · 발행 · 마이너스 발행 · 취소와 월마감 · 작성일(D9 1번).</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Theory(DisplayName = "계산서 보완 국세청에 보낸 계산서는 발행이력에서도 취소 거절 — 보낸 흔적 넷 가운데 하나라도, 일반과 마이너스는 글이 다름")]
    [InlineData("etax_status = 'issued'")]
    [InlineData("etax_issued_at = NOW(6)")]
    [InlineData("etax_confirmed_at = NOW(6)")]
    [InlineData("hometax_approval_no = '2026120212345678'")]
    public async Task CancelInvoice_Sent_IsRejected(string sent)
    {
        await using var w = await World.OpenAsync(_fx, nameof(CancelInvoice_Sent_IsRejected));
        if (w is null) return;
        var (_, plainDelivery, _) = await w.SoldAsync(5m);
        var plain = (await w.IssueInvoiceAsync(plainDelivery)).InvoiceId;
        var (_, ret) = await w.ReturnedAsync(20m, 18m);
        var note = (await w.IssueCreditNoteAsync(ret)).InvoiceId;
        await w.Db.ExecuteAsync($"UPDATE tax_invoices SET {sent} WHERE tenant_id = @T", new { w.T });
        var before = await w.FootprintAsync();

        var ofPlain = await Assert.ThrowsAsync<TaxInvoiceException>(() => w.CancelInvoiceAsync(plain));
        Assert.Equal("already_sent", ofPlain.ErrorCode);
        Assert.Contains("마이너스 계산서를 내세요", ofPlain.Message);

        var ofNote = await Assert.ThrowsAsync<TaxInvoiceException>(() => w.CancelInvoiceAsync(note));
        Assert.Equal("already_sent", ofNote.ErrorCode);
        Assert.DoesNotContain("내세요", ofNote.Message);
        Assert.Equal(before, await w.FootprintAsync());
    }

    [Fact(DisplayName = "계산서 보완 취소를 누른 사이 국세청에 나감 — 기다렸다가 보낸 것을 보고 거절")]
    public async Task CancelInvoice_SentMeanwhile_IsRejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CancelInvoice_SentMeanwhile_IsRejected));
        if (w is null) return;
        var (_, delivery, _) = await w.SoldAsync(5m);
        var invoice = (await w.IssueInvoiceAsync(delivery)).InvoiceId;
        var cancel = await w.WithTaxAsync(t => t.CancelAsync(invoice, new("시험"), w.T, "u"));

        var ex = await w.WhileUncommittedAsync("UPDATE tax_invoices SET etax_status = 'issued' WHERE invoice_id = @Id", new { Id = invoice }, cancel);
        Assert.Equal("already_sent", Assert.IsType<TaxInvoiceException>(ex).ErrorCode);
        Assert.Equal(1L, await w.LiveInvoicesAsync());
    }

    [Fact(DisplayName = "계산서 보완 같은 거래명세서에 두 사람이 동시에 발행 — 한 장만 나가고 늦은 쪽은 이미 발행됐다는 글")]
    public async Task IssueInvoice_Twice_Overlap_OnlyOne()
    {
        await using var w = await World.OpenAsync(_fx, nameof(IssueInvoice_Twice_Overlap_OnlyOne));
        if (w is null) return;
        var (_, delivery, _) = await w.SoldAsync(5m);
        Task<Func<Task>> Issue() => w.WithTaxAsync(t => t.IssueAsync(new(delivery, null), w.T, "u", null));

        var (first, second) = await w.OverlapAsync(World.HoldDelivery(delivery), await Issue(), await Issue());

        Assert.Null(first);
        Assert.Equal("already_issued", Assert.IsType<TaxInvoiceException>(second).ErrorCode);
        Assert.Equal(1L, await w.LiveInvoicesAsync());
    }

    [Theory(DisplayName = "계산서 보완 발행과 매출취소가 겹침 — 어느 쪽이 먼저든 취소된 거래명세서에 산 계산서가 남지 않음")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IssueAndCancelDelivery_Overlap(bool issueFirst)
    {
        await using var w = await World.OpenAsync(_fx, nameof(IssueAndCancelDelivery_Overlap));
        if (w is null) return;
        var (_, delivery, _) = await w.SoldAsync(5m);
        var issue = await w.WithTaxAsync(t => t.IssueAsync(new(delivery, null), w.T, "u", null));
        var cancel = await w.WithSalesAsync(s => s.CancelConfirmedDeliveryAsync(delivery, w.T, "u"));

        var (first, second) = await w.OverlapAsync(World.HoldDelivery(delivery), issueFirst ? issue : cancel, issueFirst ? cancel : issue);

        Assert.Null(first);
        if (issueFirst) Assert.Null(second);   // 매출취소가 막 나간 계산서를 함께 끈다
        else Assert.Equal("delivery_not_confirmed", Assert.IsType<TaxInvoiceException>(second).ErrorCode);
        Assert.Equal(("cancelled", 0L), (await w.DeliveryStatusAsync(delivery), await w.LiveInvoicesAsync()));
    }

    [Fact(DisplayName = "D9 1번 거래명세서 달과 이번 달이 모두 마감돼도 발행 · 마이너스 발행이 되고 새 분개는 없음")]
    public async Task Issue_WorksWhenMonthsClosed()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Issue_WorksWhenMonthsClosed));
        if (w is null) return;
        var (delivery, ret) = await w.ReturnedAsync(20m, 18m);
        await w.CloseMonthAsync($"{Day:yyyyMM}");
        await w.CloseMonthAsync($"{BusinessDate.Today:yyyyMM}");
        var entries = await w.EntriesAsync();

        await w.IssueInvoiceAsync(delivery);
        await w.IssueCreditNoteAsync(ret);

        Assert.Equal(2L, await w.LiveInvoicesAsync());
        Assert.Equal(entries, await w.EntriesAsync());
    }

    [Fact(DisplayName = "D9 1번 월마감 뒤 — 보내기 전 계산서와 마이너스 계산서를 취소하고 다시 낼 수 있고, 분개는 안 바뀜")]
    public async Task CancelAndReissue_AfterClose()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CancelAndReissue_AfterClose));
        if (w is null) return;
        var (delivery, ret) = await w.ReturnedAsync(20m, 18m);
        var invoice = (await w.IssueInvoiceAsync(delivery)).InvoiceId;
        var note = (await w.IssueCreditNoteAsync(ret)).InvoiceId;
        await w.CloseMonthAsync($"{Day:yyyyMM}");
        await w.CloseMonthAsync($"{BusinessDate.Today:yyyyMM}");
        var entries = await w.EntriesAsync();

        await w.CancelInvoiceAsync(note);
        await w.CancelInvoiceAsync(invoice);
        Assert.Equal(0L, await w.LiveInvoicesAsync());
        await w.IssueInvoiceAsync(delivery);
        await w.IssueCreditNoteAsync(ret);

        Assert.Equal(2L, await w.LiveInvoicesAsync());
        Assert.Equal(entries, await w.EntriesAsync());
    }

    [Fact(DisplayName = "D9 1번 자기 분개가 있는 옛 계산서 — 그 달이 마감됐으면 취소가 거절되고 아무것도 안 바뀜, 마감을 풀면 됨")]
    public async Task Cancel_OldInvoiceWithOwnJournal_StopsWhenClosed()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Cancel_OldInvoiceWithOwnJournal_StopsWhenClosed));
        if (w is null) return;
        var (_, delivery, _) = await w.SoldAsync(5m);
        var invoice = await w.InvoiceAsync(delivery);   // 발행일 2026-12-02, 거래명세서는 11월
        await w.Db.ExecuteAsync("""
            INSERT INTO journal_entries (entry_id, tenant_id, entry_no, entry_date, ym, description, source_type, source_id, is_confirmed)
            VALUES (@Id, @T, LEFT(@Id, 8), '2026-12-02', '2026-12', '계산서 분개', 'tax_invoice', @Id, 1);
            INSERT INTO journal_lines (entry_id, tenant_id, account_code, debit_amount, credit_amount, partner_id)
            VALUES (@Id, @T, '10800', 1100, 0, @Partner), (@Id, @T, '40100', 0, 1000, @Partner), (@Id, @T, '25500', 0, 100, @Partner);
            """, new { Id = invoice, w.T, w.Partner });
        await w.CloseMonthAsync("202612");
        var before = await w.FootprintAsync();

        var ex = await Assert.ThrowsAsync<TaxInvoiceException>(() => w.CancelInvoiceAsync(invoice));
        Assert.Equal("month_closed", ex.ErrorCode);
        Assert.Contains("2026년 12월은 마감된 기간", ex.Message);
        Assert.Equal(before, await w.FootprintAsync());

        await w.Db.ExecuteAsync("UPDATE monthly_closing SET status = 'open' WHERE tenant_id = @T AND `year_month` = '202612'", new { w.T });
        await w.CancelInvoiceAsync(invoice);
        Assert.Equal(0L, await w.LiveInvoicesAsync());
    }

    [Fact(DisplayName = "D9 1번 작성일 = 거래명세서 날짜 — 발행이력 · 인쇄 · 엑셀이 같고, 발행일은 따로 보임")]
    public async Task TaxInvoice_WrittenDate_IsDeliveryDate()
    {
        await using var w = await World.OpenAsync(_fx, nameof(TaxInvoice_WrittenDate_IsDeliveryDate));
        if (w is null) return;
        var (_, delivery, _) = await w.SoldAsync(5m);
        var invoice = await w.IssueInvoiceAsync(delivery);
        await w.DateAsync(delivery, new(2026, 12, 28), invoice.InvoiceId, new(2027, 1, 5, 10, 0, 0));

        var row = Assert.Single(await w.Tax.ListAsync(w.T, null, null, null));
        Assert.Equal((new DateTime(2026, 12, 28), new DateTime(2027, 1, 5, 10, 0, 0), ""), (row.WrittenDate, row.IssuedAt, row.SourceType));
        Assert.Equal((invoice.InvoiceNo, new DateTime(2026, 12, 28)), await TaxInvoiceLockGateTests.PrintedAsync(w.Db, delivery, w.T));
        Assert.Equal((invoice.InvoiceNo, new DateTime(2026, 12, 28)), await TaxInvoiceLockGateTests.ExcelAsync(w.Db, delivery, w.T));
    }

    [Fact(DisplayName = "D9 1번 마이너스 계산서의 작성일 = 반품 날짜, 발행이력의 차례는 발행일(나중에 낸 것이 위)")]
    public async Task CreditNote_WrittenDate_IsReturnDate()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CreditNote_WrittenDate_IsReturnDate));
        if (w is null) return;
        var (delivery, ret) = await w.ReturnedAsync(20m, 18m);
        var note = await w.IssueCreditNoteAsync(ret);
        var invoice = await w.IssueInvoiceAsync(delivery);
        await w.DateAsync(delivery, new(2026, 12, 10), invoice.InvoiceId, new(2027, 1, 6, 9, 0, 0));
        await w.Db.ExecuteAsync("""
            UPDATE sales_returns SET return_date = '2026-12-30' WHERE return_id = @R;
            UPDATE tax_invoices SET issued_at = '2027-01-05 09:00:00' WHERE invoice_id = @N;
            """, new { R = ret, N = note.InvoiceId });

        var rows = await w.Tax.ListAsync(w.T, null, null, null);
        // 작성일은 마이너스 계산서가 뒤지만, 먼저 낸 것이라 아래에 있다.
        Assert.Equal(new[] { (invoice.InvoiceId, new DateTime(2026, 12, 10), ""), (note.InvoiceId, new DateTime(2026, 12, 30), "sales_return") },
            rows.Select(r => (r.InvoiceId, r.WrittenDate, r.SourceType)));

        await w.CancelInvoiceAsync(note.InvoiceId);   // 취소해도 반품 날짜로 보인다
        Assert.Equal(new DateTime(2026, 12, 30), (await w.Tax.ListAsync(w.T, null, null, null)).Single(r => r.InvoiceId == note.InvoiceId).WrittenDate);
    }

    [Theory(DisplayName = "결함 44 발행이력 — 비고와 원 계산서 번호가 오고, 국세청에 보낸 계산서만 「보냄」으로 와서 서버의 취소 거절과 같음")]
    [InlineData("etax_status = 'issued'")]
    [InlineData("etax_issued_at = NOW(6)")]
    [InlineData("etax_confirmed_at = NOW(6)")]
    [InlineData("hometax_approval_no = 'A1'")]
    public async Task InvoiceList_RemarkOriginalAndSent(string sent)
    {
        await using var w = await World.OpenAsync(_fx, nameof(InvoiceList_RemarkOriginalAndSent));
        if (w is null) return;
        var (delivery, ret) = await w.ReturnedAsync(20m, 18m);
        var original = await w.IssueInvoiceAsync(delivery);
        var note = await w.IssueCreditNoteAsync(ret);
        await w.Db.ExecuteAsync($"UPDATE tax_invoices SET {sent} WHERE invoice_id = @Id", new { Id = original.InvoiceId });

        var rows = await w.Tax.ListAsync(w.T, null, null, null);
        var first = rows.Single(r => r.InvoiceId == original.InvoiceId);
        Assert.Equal((2000m, 200m, null, null, 1), (first.AmountTotal, first.VatTotal, first.Remark, first.OriginalInvoiceNo, first.Sent));
        var minus = rows.Single(r => r.InvoiceId == note.InvoiceId);
        Assert.Equal((-1800m, -180m, $"반품전표 : {note.ReturnNo}", original.InvoiceNo, 0), (minus.AmountTotal, minus.VatTotal, minus.Remark, minus.OriginalInvoiceNo, minus.Sent));

        await w.RefusedAsync(() => w.CancelInvoiceAsync(original.InvoiceId));
        await w.CancelInvoiceAsync(note.InvoiceId);
    }

    private sealed partial class World
    {
        public static (string Sql, object Arg) HoldDelivery(string delivery)
            => ("SELECT delivery_id FROM sales_deliveries WHERE delivery_id = @Id FOR UPDATE", new { Id = delivery });

        public Task<long> EntriesAsync()
            => Db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM journal_entries WHERE tenant_id = @T", new { T });

        /// <summary>거래명세서 날짜와 계산서를 낸 때를 정해 둔다.</summary>
        public Task DateAsync(string delivery, DateTime deliveryDate, string invoice, DateTime issuedAt)
            => Db.ExecuteAsync("""
                UPDATE sales_deliveries SET delivery_date = @Date WHERE delivery_id = @D;
                UPDATE tax_invoices SET issued_at = @At WHERE invoice_id = @I;
                """, new { D = delivery, Date = deliveryDate, I = invoice, At = issuedAt });

        public Task<long> LiveInvoicesAsync()
            => Db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM tax_invoices WHERE tenant_id = @T AND status = 'issued'", new { T });

        /// <summary>다른 연결이 적고 아직 안 끝낸 사이에 일을 시작해, 멈춘 것을 본 뒤 끝낸다.</summary>
        public async Task<Exception?> WhileUncommittedAsync(string sql, object arg, Func<Task> act)
        {
            var side = await SideAsync();
            await using var tx = await side.BeginTransactionAsync();
            Assert.Equal(1, await side.ExecuteAsync(sql, arg, tx));
            var work = Record.ExceptionAsync(act);
            await WaitBlockedAsync(1, work);
            await tx.CommitAsync();
            return await work;
        }
    }
}
