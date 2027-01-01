using System.Data;
using Dapper;

namespace HitPan.Application.Services;

/// <summary>
/// 계산서 한 장을 <b>부른 쪽 거래 안에서</b> 취소한다(20261229 결함 32). 계산서 취소와 매출취소가 같이 부른다.
/// </summary>
/// <remarks>취소해도 되는 계산서인지(이미 취소됨 · 국세청에 보냄 · 가져온 자료)는 부르는 쪽이 먼저 본다.</remarks>
public static class TaxInvoiceCancelStep
{
    /// <summary>국세청에 보낸 계산서인가(tax_invoices 한 줄의 조건). 매출취소와 계산서 취소가 같은 조건을 쓴다(20261229).</summary>
    internal const string SentCondition =
        "(etax_status = 'issued' OR etax_issued_at IS NOT NULL OR etax_confirmed_at IS NOT NULL OR COALESCE(hometax_approval_no, '') <> '')";

    public static async Task CancelInTxAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, string invoiceId, string? userId, CancellationToken ct)
    {
        // partner_id 는 tax_invoices 에 없어 명세서에서 읽는다. 아래에서 명세서와의 이음을 지우므로 먼저 읽는다.
        var invoice = await conn.QueryFirstOrDefaultAsync<InvoiceRow>(
            new CommandDefinition(
                """
                SELECT ti.invoice_no AS InvoiceNo, sd.partner_id AS PartnerId, ti.issued_at AS IssuedAt,
                       ti.amount_total AS AmountTotal, ti.vat_total AS VatTotal
                  FROM tax_invoices ti
                  LEFT JOIN sales_deliveries sd
                    ON sd.delivery_id = ti.delivery_id AND sd.tenant_id = ti.tenant_id
                 WHERE ti.invoice_id = @InvoiceId AND ti.tenant_id = @TenantId
                """,
                new { InvoiceId = invoiceId, TenantId = tenantId },
                transaction: tx,
                cancellationToken: ct)).ConfigureAwait(false)
            ?? throw new InvalidOperationException("계산서를 찾을 수 없습니다.");

        await conn.ExecuteAsync(
            new CommandDefinition(
                // 결함 34 — 마이너스 계산서는 반품 번호를 놓아 준다. 놓지 않으면 같은 반품에 다시 낼 때 겹침 조건(uq_tax_invoices_source)에 걸린다.
                """
                UPDATE tax_invoices
                   SET status = 'canceled', updated_at = NOW(6),
                       source_id = CASE WHEN source_type = 'sales_return' THEN CONCAT(source_id, ':취소:', LEFT(invoice_id, 8)) ELSE source_id END
                 WHERE invoice_id = @InvoiceId AND tenant_id = @TenantId
                """,
                new { InvoiceId = invoiceId, TenantId = tenantId },
                transaction: tx,
                cancellationToken: ct));

        // sales_deliveries 역참조 환원 (DB-20)
        await conn.ExecuteAsync(
            new CommandDefinition(
                "UPDATE sales_deliveries SET tax_invoice_id = NULL, updated_at = NOW(6) WHERE tax_invoice_id = @InvoiceId AND tenant_id = @TenantId",
                new { InvoiceId = invoiceId, TenantId = tenantId },
                transaction: tx,
                cancellationToken: ct));

        // 🔴 P0 봉합 (20260828작13) — 종전 주석이 틀렸다.
        //   종전: "역분개 — IssueAsync 기표의 차/대변 반전"
        //   그런데 IssueAsync(43~188)에는 AutoJournalHelper 호출이 한 건도 없다.
        //   매출 기표는 「계산서 발행」이 아니라 「거래명세서 확정」에서 일어난다
        //   (SalesService.cs:581 RecordSalesConfirmAsync). 헌법 #6 — 원장 반영은 confirmed 시점에만.
        //   ⇒ 발행이 기표를 안 하는 것은 정상이다. 계산서가 또 기표하면 이중계상이다.
        //
        //   🔴 문제는 취소였다. 발행이 안 만든 분개를 취소가 «되돌렸다».
        //   실측(2026-08-28): 명세서 확정 1건 + 계산서 취소 1건을 넣으면
        //     외상매출금 0 / 매출 0 / 부가세예수금 0 ← 매출이 장부에서 통째로 사라진다.
        //   거래명세서는 여전히 confirmed 이고 재고도 나갔는데 회계만 0 이 된다.
        //   ⇒ 재고↔회계 분리(헌법 #20 위반) + 부가세 매출세액 «과소»신고.
        //   FinanceService 에 sales_cancel 낱말 0건이라 정합성 검사도 못 잡는다
        //   (그 검사는 "확정인데 기표 없음"을 보지, "있다가 사라진 것"은 안 본다).
        //
        //   [봉합] 이 계산서 자신이 만든 분개가 «실재할 때만» 되돌린다.
        //   흐름은 안 끊는다 — 분개가 없으면 취소는 그대로 진행된다(헌법 #20: 좁게 막는다).
        var hasOwnEntry = await conn.ExecuteScalarAsync<int>(
            new CommandDefinition(
                """
                SELECT COUNT(*) FROM journal_entries
                 WHERE tenant_id = @TenantId AND source_id = @InvoiceId
                   AND source_type IN ('tax_invoice', 'sales_cancel')
                """,
                new { InvoiceId = invoiceId, TenantId = tenantId },
                transaction: tx,
                cancellationToken: ct)).ConfigureAwait(false);

        // 역분개 (INSERT ONLY 원칙) — 위 hasOwnEntry 가 참일 때만 도달한다
        // 원분개: 차변 외상매출금(total) / 대변 매출(supply) + 부가세예수금(vat)
        // 역분개: 차변 매출(supply) + 부가세예수금(vat) / 대변 외상매출금(total)
        if (hasOwnEntry > 0 && (invoice.AmountTotal != 0m || invoice.VatTotal != 0m))
        {
            await AutoJournalHelper.RecordSalesCancelAsync(
                conn, tx,
                tenantId,
                invoiceId,
                invoice.InvoiceNo ?? invoiceId,
                invoice.IssuedAt,
                invoice.PartnerId,
                invoice.AmountTotal,
                invoice.VatTotal,
                userId,
                ct);
        }
    }

    /// <summary>
    /// 거래명세서 머리를 잠근다(20261229 결함 34). 계산서 발행 · 마이너스 발행 · 계산서 취소가 거래의 첫 문장으로 부른다.
    /// 매출취소는 같은 줄을 「확정 → 취소」로 바꾸며 잠근다. 거래명세서가 없으면 잠글 것이 없다.
    /// </summary>
    public static async Task LockDeliveryAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, string? deliveryId, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(deliveryId)) return;
        await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT delivery_id FROM sales_deliveries WHERE delivery_id = @DeliveryId AND tenant_id = @TenantId FOR UPDATE",
            new { DeliveryId = deliveryId, TenantId = tenantId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
    }

    /// <summary>이 반품에 살아 있는 마이너스 계산서 번호. 없으면 null.</summary>
    public static Task<string?> FindLiveCreditNoteNoOfReturnAsync(
        IDbConnection conn, IDbTransaction? tx, string tenantId, string returnId, CancellationToken ct)
        => conn.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
            """
            SELECT invoice_no FROM tax_invoices
             WHERE tenant_id = @TenantId AND source_type = 'sales_return' AND source_id = @ReturnId AND status = 'issued'
             LIMIT 1
            """,
            new { TenantId = tenantId, ReturnId = returnId }, transaction: tx, cancellationToken: ct));

    /// <summary>이 명세서에 살아 있는 마이너스 계산서 번호. 없으면 null.</summary>
    public static Task<string?> FindLiveCreditNoteNoAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, string deliveryId, CancellationToken ct)
        => conn.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
            """
            SELECT invoice_no FROM tax_invoices
             WHERE tenant_id = @TenantId AND delivery_id = @DeliveryId AND source_type = 'sales_return' AND status = 'issued'
             ORDER BY issued_at, invoice_no LIMIT 1
            """,
            new { TenantId = tenantId, DeliveryId = deliveryId }, transaction: tx, cancellationToken: ct));

    private sealed class InvoiceRow
    {
        public string? InvoiceNo { get; init; }
        public string? PartnerId { get; init; }
        public DateTime IssuedAt { get; init; }
        public decimal AmountTotal { get; init; }
        public decimal VatTotal { get; init; }
    }
}
