using System.Data;
using Dapper;
using HitPan.Application.Common;
using HitPan.Application.Interfaces;
using HitPan.Contracts.Sales;

namespace HitPan.Application.Services;

/// <summary>
/// 세금계산서 1계층 (내부 마킹) 구현 — DESIGN_PRINCIPLES §7 / 작업지시서 20260425작2
///
/// 본 라운드 범위:
///   - 발행 (Issue): 거래명세서(confirmed) → tax_invoices INSERT
///   - 단건/목록 조회
///   - 취소 (Cancel): status=canceled UPDATE만 (역분개·summary 차감은 별도 작업)
///
/// 비범위 (작2 §3):
///   - 2/3계층 (전자세금계산서 즉시/예약 발행)
///   - 취소 시 자동 분개 / monthly_summary 차감
///   - PDF 양식 변경 (기존 PdfExportService 활용)
///
/// 멱등성:
///   1) HTTP 미들웨어 (작4 IdempotencyMiddleware) — Idempotency-Key 헤더 캐싱
///   2) IssueAsync 의 SELECT 체크 — 같은 delivery_id 에 두 번 발행 차단
///
/// 🔴 정정 (20260827작11): 종전 주석은 "DB UNIQUE (uk_tax_invoices_delivery)" 가
///   2층을 맡는다고 적었으나 **DDL 에 그런 UNIQUE 는 없다.** 16차에 넣으려다
///   MariaDB 가 FK 컬럼 참조 STORED generated 표현식을 금지해 ERROR 1901 로 회수됐다
///   (installer/hitpan_db_clean.sql 의 tax_invoices 주석에 사고 이력 기록).
///   ⇒ **실제 방어는 SELECT 체크 하나뿐이다.** 없는 UNIQUE 를 믿고 약하게 두면 안 된다.
/// </summary>
public sealed class TaxInvoiceService : ITaxInvoiceService
{
    private readonly IDbConnection _db;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>마이너스 계산서 사슬 축 값 — sales_returns 를 가리킨다 (20260828작13).</summary>
    private const string CreditNoteSourceType = "sales_return";

    public TaxInvoiceService(IDbConnection db, IUnitOfWork unitOfWork)
    {
        _db = db;
        _unitOfWork = unitOfWork;
    }

    public async Task<TaxInvoiceResponse> IssueAsync(
        IssueTaxInvoiceRequest request,
        string tenantId,
        string userId,
        string? idempotencyKey,
        CancellationToken ct = default)
    {
        // UoW 트랜잭션 (작5 — INSERT tax_invoices + UPDATE sales_deliveries.tax_invoice_id 동일 tx)
        //   검증팀 BK #1: 역참조가 없으면 거래명세서 화면에서 발행 여부 표시 불가.
        // 20261229 — 상태와 겹침 검사도 거래명세서 머리를 잠근 뒤에 한다. 전에는 거래 밖에서 봐서, 거의 동시에 누르면
        //   두 장이 되거나 막 취소된 거래명세서에 계산서가 남을 수 있었다. 매출취소 · 계산서 취소 · 마이너스 발행과 같은 줄에서 선다.
        var invoiceId = Guid.NewGuid().ToString();
        using var tx = await _unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var conn = _unitOfWork.GetDbConnection();
            var dbTx = tx.DbTransaction;
            await TaxInvoiceCancelStep.LockDeliveryAsync(conn, dbTx!, tenantId, request.DeliveryId, ct);

            // 1) 거래명세서 검증 (존재 + 동일 테넌트 + confirmed 상태)
            var delivery = await conn.QueryFirstOrDefaultAsync<DeliveryRow>(
                new CommandDefinition(
                    """
                    SELECT delivery_id    AS DeliveryId,
                           tenant_id      AS TenantId,
                           delivery_no    AS DeliveryNo,
                           partner_id     AS PartnerId,
                           delivery_date  AS DeliveryDate,
                           status         AS Status,
                           total_amount   AS TotalAmount,
                           vat_amount     AS VatAmount,
                           source_type    AS SourceType,
                           legacy_tax_no  AS LegacyTaxNo
                      FROM sales_deliveries
                     WHERE delivery_id = @DeliveryId AND tenant_id = @TenantId
                    """,
                    new { DeliveryId = request.DeliveryId, TenantId = tenantId },
                    transaction: dbTx, cancellationToken: ct));

            if (delivery is null)
            {
                throw new TaxInvoiceException("delivery_not_found", "거래명세서를 찾을 수 없습니다.");
            }

            if (!string.Equals(delivery.Status, "confirmed", StringComparison.OrdinalIgnoreCase))
            {
                throw new TaxInvoiceException("delivery_not_confirmed", "확정된 거래명세서만 계산서 발행이 가능합니다.");
            }

            // 🔴 20260915작1 갈래 G (설계 §17 R-B) — 이관 거래명세서는 계산서를 새로 발행하지 않는다.
            //   선행검증 ④: 이관 판매 명세서 115,150건이 전부 confirmed 라 발행 대상에 잡혔다(차단 코드 0).
            //   레거시에서 이미 계산서가 끊긴 거래라 여기서 또 끊으면 국세청 이중 발행이다.
            //   ⚠️ 화면 목록에서 빼는 것만으로는 차단이 아니다 — 일괄 발행도 이 메서드를 건별로 부른다.
            if (MigratedDocumentLock.IsIssueLocked(delivery.SourceType, delivery.LegacyTaxNo))
            {
                // 20260915작1 갈래 I · R-B4: 99999999(레거시 「발행 안 함」 확정)는 사장님 결재 문구로 알린다.
                throw new TaxInvoiceException(MigratedDocumentLock.LockedErrorCode, MigratedDocumentLock.IssueBlockedMessageFor(delivery.LegacyTaxNo));
            }

            // 2) 중복 발행 차단 (사장님: "사슬동작중 중복생성 절대금지")
            //
            // 🔴 20260827작11 W2 — 이 가드에 결함이 세 개 있었다.
            //
            //   ① tenant_id 조건이 없었다. 남의 회사 계산서가 걸려 우리 발행이 막히거나,
            //      반대로 우리 것이 안 걸릴 수 있었다(헌법 #2 테넌트 격리).
            //   ② 번호를 안 알려줬다 — "이미 발행됨" 만 말하니 담당자가 계산서 목록에서
            //      눈으로 찾아야 했다(작8 교훈: 막는 것 ≠ 알려주는 것).
            //   ③ 위 주석이 DB UNIQUE(uk_tax_invoices_delivery)가 있다고 적어놨는데
            //      **DDL 에 그런 UNIQUE 는 없다.** 16차에 넣으려다 MariaDB 가 FK 컬럼 참조
            //      STORED generated 를 금지해 ERROR 1901 로 회수됐다(clean DDL 주석에 기록).
            //      ⇒ 실제 방어는 이 SELECT 하나뿐이다. 주석을 믿고 약하게 두면 안 된다.
            var existing = await conn.QueryFirstOrDefaultAsync<string?>(
                new CommandDefinition(
                    """
                    SELECT invoice_no FROM tax_invoices
                     WHERE delivery_id = @DeliveryId AND tenant_id = @TenantId
                       AND status = 'issued'
                       AND COALESCE(source_type, '') <> 'sales_return'   -- 결함 34: 반품의 마이너스 계산서는 이 명세서의 계산서가 아니다
                     ORDER BY invoice_no
                     LIMIT 1
                    """,
                    new { DeliveryId = request.DeliveryId, TenantId = tenantId },
                    transaction: dbTx, cancellationToken: ct));

            if (existing is not null)
            {
                throw new TaxInvoiceException("already_issued",
                    $"이미 계산서({existing})가 발행된 거래명세서입니다.");
            }

            // 20261229 결함 60 — 분개가 없는 일이라 이 계산서의 작성일(issued_at = 오늘)로 본다. 거래명세서 달이 마감됐어도 이번 달 계산서는 낼 수 있다.
            await EnsureMonthOpenAsync(conn, dbTx!, tenantId, BusinessDate.Today, ct);

            // 3) 계산서 번호 생성 (세-yyyyMMdd-NNN 패턴, 테넌트 일자별 순번) — WO-11
            // 🔴 20260827작9 W2 — COUNT+1 → MAX+1(DocumentNumberHelper).
            //   COUNT+1 은 동시 발행 시 같은 번호를 내고(uk_tax_invoices_invoice_no 충돌),
            //   취소·삭제분이 생기면 이미 쓴 번호를 재발급한다.
            //   세금계산서는 국세청에 나가는 번호라 중복이 특히 위험하다.
            // 🔴 W2-b — 채번 날짜만 업무일(KST). KST 09시 이전 발행이 전날 번호를 받았다.
            //   ⚠️ 저장 시각(issued_at)은 UTC 그대로 둔다 — 시각은 UTC 로 쌓는 것이 맞고,
            //      여기서 같이 바꾸면 DB 에 +9h 틀어진 시각이 들어간다. 날짜와 시각은 다른 축이다.
            var now = DateTime.UtcNow;
            var prefix = $"세-{BusinessDate.Today:yyyyMMdd}-";
            var invoiceNo = await DocumentNumberHelper.NextNumberAsync(
                conn, tenantId, "tax_invoices", "invoice_no", prefix, ct, dbTx);

            // 4-a) tax_invoices INSERT
            await conn.ExecuteAsync(
                new CommandDefinition(
                    """
                    INSERT INTO tax_invoices
                      (invoice_id, tenant_id, delivery_id, invoice_no,
                       issued_at, issued_by, amount_total, vat_total,
                       status, etax_status, idempotency_key)
                    VALUES
                      (@InvoiceId, @TenantId, @DeliveryId, @InvoiceNo,
                       NOW(6), @IssuedBy, @Amount, @Vat,
                       'issued', 'pending', @IdempotencyKey)
                    """,
                    new
                    {
                        InvoiceId = invoiceId,
                        TenantId = tenantId,
                        DeliveryId = delivery.DeliveryId,
                        InvoiceNo = invoiceNo,
                        IssuedBy = userId,
                        Amount = delivery.TotalAmount,
                        Vat = delivery.VatAmount,
                        IdempotencyKey = idempotencyKey
                    },
                    transaction: dbTx,
                    cancellationToken: ct));

            // 4-b) sales_deliveries.tax_invoice_id 역참조 갱신 (DB-20)
            //   거래명세서 화면에서 "이미 발행됨" 칩 표시용. 둘 중 하나 실패 시 전체 롤백.
            await conn.ExecuteAsync(
                new CommandDefinition(
                    "UPDATE sales_deliveries SET tax_invoice_id = @InvoiceId, updated_at = NOW(6) WHERE delivery_id = @DeliveryId AND tenant_id = @TenantId",
                    new { InvoiceId = invoiceId, DeliveryId = delivery.DeliveryId, TenantId = tenantId },
                    transaction: dbTx,
                    cancellationToken: ct));

            await tx.CommitAsync(ct);

            return new TaxInvoiceResponse(
                InvoiceId: invoiceId,
                TenantId: tenantId,
                DeliveryId: delivery.DeliveryId,
                InvoiceNo: invoiceNo,
                IssuedAt: now,
                IssuedBy: userId,
                AmountTotal: delivery.TotalAmount,
                VatTotal: delivery.VatAmount,
                GrandTotal: delivery.TotalAmount + delivery.VatAmount,
                Status: "issued",
                EtaxStatus: "pending",
                EtaxIssuedAt: null);
        }
        catch (Exception)
        {
            try { await tx.RollbackAsync(ct); } catch (Exception rbex) { Console.Error.WriteLine($"[TaxInvoiceService] rollback failed: {rbex.Message}"); }
            throw;
        }
    }

    public async Task<TaxInvoiceResponse?> GetAsync(string invoiceId, string tenantId, CancellationToken ct = default)
    {
        var row = await _db.QueryFirstOrDefaultAsync<TaxInvoiceRow>(
            new CommandDefinition(
                """
                SELECT invoice_id    AS InvoiceId,
                       tenant_id     AS TenantId,
                       delivery_id   AS DeliveryId,
                       invoice_no    AS InvoiceNo,
                       issued_at     AS IssuedAt,
                       issued_by     AS IssuedBy,
                       amount_total  AS AmountTotal,
                       vat_total     AS VatTotal,
                       status        AS Status,
                       etax_status   AS EtaxStatus,
                       etax_issued_at AS EtaxIssuedAt
                  FROM tax_invoices
                 WHERE invoice_id = @InvoiceId AND tenant_id = @TenantId
                """,
                new { InvoiceId = invoiceId, TenantId = tenantId },
                cancellationToken: ct));

        if (row is null) return null;
        return ToResponse(row);
    }

    public async Task<List<TaxInvoiceListItem>> ListAsync(
        string tenantId,
        DateTime? from,
        DateTime? to,
        string? partnerId,
        CancellationToken ct = default)
    {
        // 20261229 결함 34 — 원 거래명세서 없이 받은 반품의 마이너스 계산서도 보인다(안 보이면 취소할 자리가 없다).
        //   거래명세서가 없는 옛 가져온 계산서는 전처럼 안 보인다.
        var sql = """
            SELECT ti.invoice_id  AS InvoiceId,
                   COALESCE(ti.delivery_id, '') AS DeliveryId,
                   COALESCE(sd.delivery_no, '') AS DeliveryNo,
                   ti.invoice_no  AS InvoiceNo,
                   ti.issued_at   AS IssuedAt,
                   COALESCE(sd.partner_id, sr.partner_id, '') AS PartnerId,
                   COALESCE(p.partner_name, '') AS PartnerName,
                   ti.amount_total AS AmountTotal,
                   ti.vat_total    AS VatTotal,
                   ti.status       AS Status,
                   ti.etax_status  AS EtaxStatus
              FROM tax_invoices ti
              LEFT JOIN sales_deliveries sd ON sd.delivery_id = ti.delivery_id
              LEFT JOIN sales_returns sr
                ON ti.source_type = 'sales_return' AND sr.return_id = SUBSTRING_INDEX(ti.source_id, ':취소:', 1) AND sr.tenant_id = ti.tenant_id
              LEFT JOIN partners p ON p.partner_id = COALESCE(sd.partner_id, sr.partner_id)
             WHERE ti.tenant_id = @TenantId
               AND (sd.delivery_id IS NOT NULL OR sr.return_id IS NOT NULL)
               AND (@From IS NULL OR ti.issued_at >= @From)
               AND (@To   IS NULL OR ti.issued_at <  @ToEnd)
               AND (@PartnerId IS NULL OR COALESCE(sd.partner_id, sr.partner_id) = @PartnerId)
             ORDER BY ti.issued_at DESC
             LIMIT 1000
            """;

        var result = await _db.QueryAsync<TaxInvoiceListItem>(
            new CommandDefinition(
                sql,
                new
                {
                    TenantId = tenantId,
                    From = from,
                    To = to,
                    ToEnd = to?.AddDays(1),  // 일자 포함 검색
                    PartnerId = partnerId
                },
                cancellationToken: ct));

        return result.AsList();
    }

    /// <summary>
    /// 마이너스 계산서(매출반품) 발행 — 20260828작13.
    /// </summary>
    /// <remarks>
    /// 🔴 사장님 오더: <i>"매출반품은 마이너스 전표 끊으면 해결되잖아. 전자세금계산서 국세청
    /// 전송건도 마이너스 계산서. 단, 마이너스 계산서 끊을시 <b>반드시 해당 반품의 연결사슬을
    /// 표기할것!!(사슬연결도)</b>"</i> · 비고 형식 「반품전표 : 반-(전표번호)」
    /// <para>
    /// 🟢 결재 2026-08-28 — ②«음수 금액 새 행»(원본 보존·국세청 이력 유지) ·
    /// ③사슬은 <c>source_type</c>/<c>source_id</c> 축(이미 있는 컬럼. <c>return_id</c> 신설 안 함).
    /// </para>
    /// <para>
    /// ⚠️ <b>중복발행 가드를 우회하지 않는다</b> — 그 가드는 issued 상태의 «양수» 계산서를 막는 것이고,
    /// 여기서는 <b>같은 반품에 대한 마이너스 계산서</b>가 이미 있는지를 사슬 축으로 따로 본다.
    /// </para>
    /// <para>
    /// ⚠️ <b>회계는 여기서 기표하지 않는다.</b> 매출반품 분개는 반품 «확정» 시점에 이미
    /// <c>sales_return</c> 키로 들어간다(20260828작12). 계산서가 또 기표하면 이중계상이다
    /// (헌법 #6 — 원장 반영은 confirmed 시점에만).
    /// </para>
    /// <para>
    /// 20261229 결함 34 — 검사는 모두 거래 안에서 한다. 잠그는 차례는 거래명세서 머리 → 반품 머리다.
    /// 원 계산서 취소 · 매출취소는 거래명세서 머리에서, 반품취소는 반품 머리에서 이 발행과 한 줄로 선다.
    /// </para>
    /// </remarks>
    public async Task<CreditNoteResponse> IssueCreditNoteAsync(
        IssueCreditNoteRequest request,
        string tenantId,
        string userId,
        string? idempotencyKey,
        CancellationToken ct = default)
    {
        // 0) 잠글 거래명세서를 먼저 알아 둔다. 확정된 반품의 원 거래명세서는 바뀌지 않는다.
        var source = await _db.QueryFirstOrDefaultAsync<(string? ReturnId, string? DeliveryId)>(
            new CommandDefinition(
                "SELECT return_id AS ReturnId, delivery_id AS DeliveryId FROM sales_returns WHERE return_id = @ReturnId AND tenant_id = @TenantId AND is_deleted = 0",
                new { ReturnId = request.ReturnId, TenantId = tenantId },
                cancellationToken: ct));
        if (source.ReturnId is null)
        {
            throw new TaxInvoiceException("return_not_found", "반품을 찾을 수 없습니다.");
        }

        using var tx = await _unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var conn = _unitOfWork.GetDbConnection();
            var dbTx = tx.DbTransaction;
            await TaxInvoiceCancelStep.LockDeliveryAsync(conn, dbTx!, tenantId, source.DeliveryId, ct);

            // 1) 반품 검증 — 존재 + 동일 테넌트 + confirmed
            //    🔴 confirmed 가 아닌 반품에 계산서를 끊으면 국세청에 나간 뒤 반품이 바뀔 수 있다.
            var ret = await conn.QueryFirstOrDefaultAsync<CreditNoteReturnRow>(
                new CommandDefinition(
                    """
                    SELECT return_id AS ReturnId, return_no AS ReturnNo, status AS Status,
                           partner_id AS PartnerId, total_amount AS TotalAmount,
                           vat_amount AS VatAmount, delivery_id AS DeliveryId
                      FROM sales_returns
                     WHERE return_id = @ReturnId AND tenant_id = @TenantId AND is_deleted = 0
                       FOR UPDATE
                    """,
                    new { ReturnId = request.ReturnId, TenantId = tenantId },
                    transaction: dbTx,
                    cancellationToken: ct));

            if (ret is null)
            {
                throw new TaxInvoiceException("return_not_found", "반품을 찾을 수 없습니다.");
            }
            if (!string.Equals(ret.Status, "confirmed", StringComparison.OrdinalIgnoreCase))
            {
                throw new TaxInvoiceException("return_not_confirmed",
                    "확정된 반품만 마이너스 계산서를 발행할 수 있습니다. 반품을 먼저 확정해주세요.");
            }

            // 2) 같은 반품에 이미 마이너스 계산서가 있나 (중복발행 차단)
            //    🔴 국세청에 두 번 나가면 되돌릴 수 없다. 사슬 축으로 본다.
            var dup = await conn.QueryFirstOrDefaultAsync<string?>(
                new CommandDefinition(
                    """
                    SELECT invoice_no FROM tax_invoices
                     WHERE tenant_id = @TenantId AND source_type = @SourceType
                       AND source_id = @ReturnId AND status = @Issued
                     ORDER BY invoice_no LIMIT 1
                    """,
                    new
                    {
                        ReturnId = request.ReturnId,
                        TenantId = tenantId,
                        SourceType = CreditNoteSourceType,
                        Issued = "issued"
                    },
                    transaction: dbTx,
                    cancellationToken: ct));

            if (dup is not null)
            {
                throw new TaxInvoiceException("already_issued",
                    $"이미 마이너스 계산서({dup})가 발행된 반품입니다.");
            }

            // 20261229 결함 60 — 일반 발행과 같은 까닭으로 작성일(오늘)의 달을 본다. 반품의 분개는 반품 확정 때 이미 적혔다.
            await EnsureMonthOpenAsync(conn, dbTx!, tenantId, BusinessDate.Today, ct);

            // 3) 원 계산서 번호 — 사슬연결도 표기용. 없어도 발행은 진행한다(흐름 안 끊는다).
            (string? InvoiceId, string? InvoiceNo) original = default;
            if (!string.IsNullOrEmpty(ret.DeliveryId))
            {
                original = await conn.QueryFirstOrDefaultAsync<(string? InvoiceId, string? InvoiceNo)>(
                    new CommandDefinition(
                        """
                        SELECT invoice_id AS InvoiceId, invoice_no AS InvoiceNo FROM tax_invoices
                         WHERE tenant_id = @TenantId AND delivery_id = @DeliveryId
                           AND status = 'issued'   -- 결함 34: 취소된 계산서를 원 계산서로 잇지 않는다
                           AND (source_type IS NULL OR source_type <> @SourceType)
                         ORDER BY invoice_no LIMIT 1
                        """,
                        new { DeliveryId = ret.DeliveryId, TenantId = tenantId, SourceType = CreditNoteSourceType },
                        transaction: dbTx,
                        cancellationToken: ct));
            }

            // 4) 번호 채번 — 양수 계산서와 같은 통. 국세청 번호 체계는 하나다.
            var now = DateTime.UtcNow;
            var prefix = $"세-{BusinessDate.Today:yyyyMMdd}-";
            var invoiceNo = await DocumentNumberHelper.NextNumberAsync(
                conn, tenantId, "tax_invoices", "invoice_no", prefix, ct, dbTx);

            // 5) 🔴 음수로 뒤집는다. sales_returns 금액은 양수로 저장돼 있다.
            var negAmount = -Math.Abs(ret.TotalAmount);
            var negVat = -Math.Abs(ret.VatAmount);

            var invoiceId = Guid.NewGuid().ToString();

            // 🔴 사슬연결도 — source_type/source_id 에 반품을 건다.
            //    delivery_id 도 함께 넣어 원 명세서까지 사슬이 이어진다.
            await conn.ExecuteAsync(
                new CommandDefinition(
                    """
                    INSERT INTO tax_invoices
                      (invoice_id, tenant_id, delivery_id, invoice_no,
                       issued_at, issued_by, amount_total, vat_total,
                       status, etax_status, idempotency_key,
                       source_type, source_id, amendment_of, amendment_reason, remark1)
                    VALUES
                      (@InvoiceId, @TenantId, @DeliveryId, @InvoiceNo,
                       NOW(6), @IssuedBy, @Amount, @Vat,
                       @Issued, @Pending, @IdempotencyKey,
                       @SourceType, @ReturnId, @OriginalId, @Reason, @Remark)
                    """,
                    new
                    {
                        InvoiceId = invoiceId,
                        TenantId = tenantId,
                        DeliveryId = ret.DeliveryId,
                        InvoiceNo = invoiceNo,
                        IssuedBy = userId,
                        Amount = negAmount,
                        Vat = negVat,
                        Issued = "issued",
                        Pending = "pending",
                        IdempotencyKey = idempotencyKey,
                        SourceType = CreditNoteSourceType,
                        ReturnId = request.ReturnId,
                        // 결함 34 — 원 계산서 이음과 비고(DC-582 「반품전표 : 반-…」)
                        OriginalId = original.InvoiceId,
                        Reason = "판매반품",
                        Remark = $"반품전표 : {ret.ReturnNo}"
                    },
                    transaction: dbTx,
                    cancellationToken: ct));

            await tx.CommitAsync(ct);

            return new CreditNoteResponse(
                invoiceId, invoiceNo, request.ReturnId, ret.ReturnNo ?? string.Empty,
                original.InvoiceNo, negAmount, negVat, negAmount + negVat, now, "issued");
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<CancelTaxInvoiceResponse> CancelAsync(
        string invoiceId,
        CancelTaxInvoiceRequest request,
        string tenantId,
        string userId,
        CancellationToken ct = default)
    {
        var invoiceRow = await _db.QueryFirstOrDefaultAsync<(string? Status, string? SourceType, string? DeliveryId)>(
            new CommandDefinition(
                "SELECT status AS Status, source_type AS SourceType, delivery_id AS DeliveryId FROM tax_invoices WHERE invoice_id = @InvoiceId AND tenant_id = @TenantId",
                new { InvoiceId = invoiceId, TenantId = tenantId },
                cancellationToken: ct));

        if (invoiceRow.Status is null)
        {
            throw new TaxInvoiceException("not_found", "계산서를 찾을 수 없습니다.");
        }
        if (string.Equals(invoiceRow.Status, "canceled", StringComparison.OrdinalIgnoreCase))
        {
            throw new TaxInvoiceException("already_canceled", "이미 취소된 계산서입니다.");
        }

        // 🔴 20260915작1 갈래 G (설계 §17 R-B) — 이전 프로그램에서 가져온 계산서(tax_invoices.source_type='migration')는
        //   취소하지 않는다. 레거시에서 국세청에 나간 계산서라 여기서 status 만 바꾸고 역분개하면 대사표와 어긋난다.
        //   ⚠️ 판정은 계산서 자신의 source_type 이다 — 이관 명세서에 사람이 새로 끊은 계산서는 대상이 아니다.
        if (MigratedDocumentLock.IsMigrated(invoiceRow.SourceType))
        {
            throw new TaxInvoiceException(MigratedDocumentLock.LockedErrorCode, MigratedDocumentLock.CancelInvoiceBlockedMessage);
        }

        var now = DateTime.UtcNow;
        using var tx = await _unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var conn = _unitOfWork.GetDbConnection();
            var dbTx = tx.DbTransaction;

            // 20261229 결함 34 — 거래명세서 머리를 먼저 잠그고(마이너스 발행 · 매출취소와 같은 줄) 그 뒤에 다시 본다.
            await TaxInvoiceCancelStep.LockDeliveryAsync(conn, dbTx!, tenantId, invoiceRow.DeliveryId, ct);
            var locked = await conn.QueryFirstAsync<LockedInvoiceRow>(
                new CommandDefinition(
                    $"SELECT status AS Status, issued_at AS IssuedAt, {TaxInvoiceCancelStep.SentCondition} AS Sent FROM tax_invoices WHERE invoice_id = @InvoiceId AND tenant_id = @TenantId FOR UPDATE",
                    new { InvoiceId = invoiceId, TenantId = tenantId },
                    transaction: dbTx,
                    cancellationToken: ct));
            if (string.Equals(locked.Status, "canceled", StringComparison.OrdinalIgnoreCase))
            {
                throw new TaxInvoiceException("already_canceled", "이미 취소된 계산서입니다.");
            }

            var isCreditNote = string.Equals(invoiceRow.SourceType, CreditNoteSourceType, StringComparison.OrdinalIgnoreCase);

            //    20261229 — 국세청에 보낸 계산서는 여기서 끄지 않는다(매출취소와 같은 조건). 마이너스 계산서에 또 마이너스 계산서를 내라고 하지 않게 글을 나눈다.
            if (locked.Sent)
            {
                throw new TaxInvoiceException("already_sent", isCreditNote
                    ? "국세청에 보낸 마이너스 계산서라 여기서 취소할 수 없습니다."
                    : "국세청에 보낸 계산서라 여기서 취소할 수 없습니다. 판매반품을 확정하고 마이너스 계산서를 내세요.");
            }

            //    20261229 결함 60 — 취소가 되돌리는 분개를 계산서 작성일로 적으므로(CancelInTxAsync) 그 달을 본다.
            await EnsureMonthOpenAsync(conn, dbTx!, tenantId, locked.IssuedAt, ct);

            //    원 계산서만 취소되면 마이너스 계산서가 홀로 남아 매출세액이 줄어 신고된다. 마이너스 계산서 자신의 취소는 막지 않는다.
            if (invoiceRow.DeliveryId is not null && !isCreditNote)
            {
                var creditNoteNo = await TaxInvoiceCancelStep.FindLiveCreditNoteNoAsync(conn, dbTx!, tenantId, invoiceRow.DeliveryId, ct);
                if (creditNoteNo is not null)
                {
                    throw new TaxInvoiceException("credit_note_alive",
                        $"마이너스 계산서 {creditNoteNo}이(가) 살아 있습니다. 먼저 취소하세요.");
                }
            }

            // 20261229 결함 32 — 매출취소와 같은 함수를 부른다.
            await TaxInvoiceCancelStep.CancelInTxAsync(conn, dbTx!, tenantId, invoiceId, userId, ct);

            await tx.CommitAsync(ct);
        }
        catch (Exception)
        {
            try { await tx.RollbackAsync(ct); } catch (Exception rbex) { Console.Error.WriteLine($"[TaxInvoiceService] rollback failed: {rbex.Message}"); }
            throw;
        }

        return new CancelTaxInvoiceResponse(invoiceId, now, "canceled");
    }

    /// <summary>그 달이 마감됐으면 멈춘다(20261229 결함 60). 계산서 화면은 이 서비스의 오류 꼴만 읽으므로 까닭이 보이게 바꿔 던진다.</summary>
    private static async Task EnsureMonthOpenAsync(IDbConnection conn, IDbTransaction tx, string tenantId, DateTime date, CancellationToken ct)
    {
        try
        {
            await ApprovalTriggerHelper.EnsureNotClosedAsync(conn, tx, tenantId, date, ct);
        }
        catch (InvalidOperationException ex)
        {
            throw new TaxInvoiceException("month_closed", ex.Message);
        }
    }

    private sealed class LockedInvoiceRow
    {
        public string Status { get; init; } = string.Empty;
        public DateTime IssuedAt { get; init; }
        public bool Sent { get; init; }
    }

    private static TaxInvoiceResponse ToResponse(TaxInvoiceRow r) =>
        new(
            InvoiceId: r.InvoiceId,
            TenantId: r.TenantId,
            DeliveryId: r.DeliveryId,
            InvoiceNo: r.InvoiceNo,
            IssuedAt: r.IssuedAt,
            IssuedBy: r.IssuedBy,
            AmountTotal: r.AmountTotal,
            VatTotal: r.VatTotal,
            GrandTotal: r.AmountTotal + r.VatTotal,
            Status: r.Status,
            EtaxStatus: r.EtaxStatus,
            EtaxIssuedAt: r.EtaxIssuedAt);

    // === 내부 row 모델 ==========================================
    /// <summary>마이너스 계산서 발행용 반품 행 (20260828작13).</summary>
    private sealed record CreditNoteReturnRow(
        string ReturnId,
        string? ReturnNo,
        string? Status,
        string? PartnerId,
        decimal TotalAmount,
        decimal VatAmount,
        string? DeliveryId);

    private sealed record DeliveryRow(
        string DeliveryId,
        string TenantId,
        string DeliveryNo,
        string PartnerId,
        DateTime DeliveryDate,
        string Status,
        decimal TotalAmount,
        decimal VatAmount,
        string? SourceType,
        int? LegacyTaxNo);

    private sealed record TaxInvoiceRow(
        string InvoiceId,
        string TenantId,
        string DeliveryId,
        string InvoiceNo,
        DateTime IssuedAt,
        string IssuedBy,
        decimal AmountTotal,
        decimal VatTotal,
        string Status,
        string EtaxStatus,
        DateTime? EtaxIssuedAt);
}

/// <summary>
/// 계산서 발행/취소 시 비즈니스 규칙 위반을 알리는 예외.
/// 컨트롤러가 ErrorCode → HTTP 상태 매핑 (400/404/409).
/// </summary>
public sealed class TaxInvoiceException : Exception
{
    public string ErrorCode { get; }

    public TaxInvoiceException(string errorCode, string message) : base(message)
    {
        ErrorCode = errorCode;
    }
}
