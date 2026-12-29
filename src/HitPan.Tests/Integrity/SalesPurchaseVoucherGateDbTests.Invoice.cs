using System;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.Common;
using HitPan.Application.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261229 계산서 보완 — 국세청에 보낸 것은 취소 못 함 · 발행 검사는 거래명세서를 잠근 뒤 · 발행 · 마이너스 발행 · 취소의 월마감.</summary>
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

    [Fact(DisplayName = "계산서 보완 · 결함 60 이번 달이 마감됐으면 발행 · 마이너스 발행 거절, 거래명세서 달만 마감됐으면 됨")]
    public async Task IssueInvoice_ClosedMonth()
    {
        await using var w = await World.OpenAsync(_fx, nameof(IssueInvoice_ClosedMonth));
        if (w is null) return;
        var (delivery, ret) = await w.ReturnedAsync(20m, 18m);
        var lastMonth = BusinessDate.Today.AddMonths(-1);
        await w.Db.ExecuteAsync("""
            UPDATE sales_deliveries SET delivery_date = @Past WHERE delivery_id = @D;
            UPDATE sales_returns SET return_date = @Past WHERE return_id = @R;
            """, new { Past = lastMonth, D = delivery, R = ret });
        await w.CloseMonthAsync($"{lastMonth:yyyyMM}");
        await w.CloseMonthAsync($"{BusinessDate.Today:yyyyMM}");
        var before = await w.FootprintAsync();

        foreach (var act in new Func<Task>[] { () => w.IssueInvoiceAsync(delivery), () => w.IssueCreditNoteAsync(ret) })
        {
            var ex = await Assert.ThrowsAsync<TaxInvoiceException>(act);
            Assert.Equal("month_closed", ex.ErrorCode);
            Assert.Contains("마감된 기간", ex.Message);
        }

        Assert.Equal(before, await w.FootprintAsync());
        await w.Db.ExecuteAsync("UPDATE monthly_closing SET status = 'open' WHERE tenant_id = @T AND `year_month` = @Ym", new { w.T, Ym = $"{BusinessDate.Today:yyyyMM}" });
        await w.IssueInvoiceAsync(delivery);
        await w.IssueCreditNoteAsync(ret);
    }

    [Fact(DisplayName = "계산서 보완 · 결함 60 계산서 작성일의 달이 마감됐으면 취소 거절 — 거래명세서 달만 마감됐으면 됨")]
    public async Task CancelInvoice_ClosedMonth()
    {
        await using var w = await World.OpenAsync(_fx, nameof(CancelInvoice_ClosedMonth));
        if (w is null) return;
        var (_, delivery, _) = await w.SoldAsync(5m);
        var invoice = await w.InvoiceAsync(delivery);   // 작성일 2026-12-02, 거래명세서는 11월
        await w.CloseMonthAsync("202611");
        await w.CloseMonthAsync("202612");
        Assert.Equal("month_closed", await w.RefusedAsync(() => w.CancelInvoiceAsync(invoice)));
        Assert.Equal(1L, await w.LiveInvoicesAsync());

        await w.Db.ExecuteAsync("UPDATE monthly_closing SET status = 'open' WHERE tenant_id = @T AND `year_month` = '202612'", new { w.T });
        await w.CancelInvoiceAsync(invoice);
        Assert.Equal(0L, await w.LiveInvoicesAsync());
    }

    private sealed partial class World
    {
        public static (string Sql, object Arg) HoldDelivery(string delivery)
            => ("SELECT delivery_id FROM sales_deliveries WHERE delivery_id = @Id FOR UPDATE", new { Id = delivery });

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
