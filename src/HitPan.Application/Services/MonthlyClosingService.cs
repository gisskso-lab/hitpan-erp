using System.Data;
using System.Data.Common;
using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Interfaces;

namespace HitPan.Application.Services;

/// <summary>월마감 서비스 — 마감/재오픈/차단 체크</summary>
public class MonthlyClosingService : IMonthlyClosingService
{
    private readonly IDbConnection _db;
    private readonly IAuditService _audit;

    // 상태 라벨
    private static readonly Dictionary<string, string> StatusLabels = new()
    {
        ["open"] = "미마감",
        ["closed"] = "마감",
        ["reopened"] = "재오픈"
    };

    public MonthlyClosingService(IDbConnection db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<List<MonthlyClosingDto>> GetStatusAsync(string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);

        // 최근 12개월 월 목록 생성
        var months = new List<string>();
        var now = DateTime.Today;
        for (var i = 0; i < 12; i++)
        {
            var m = now.AddMonths(-i);
            months.Add(m.ToString("yyyyMM"));
        }

        // 결함 63 — 먼저 닫아야 할 달이 열두 달보다 앞에 있으면 그 달도 맨 아래에 보인다. 안 보이면 닫을 길이 없다.
        if (await FindFirstUnclosedMonthAsync(tenantId, months[^1], ct) is { } older)
            months.Add(older);

        // DB에 저장된 마감 정보 조회
        var existing = (await _db.QueryAsync<MonthlyClosingDto>(new CommandDefinition(
            """
            SELECT closing_id AS ClosingId, `year_month` AS YearMonth, status AS Status,
                   closed_at AS ClosedAt, closed_by AS ClosedBy,
                   reopened_at AS ReopenedAt, reopened_by AS ReopenedBy,
                   reopen_reason AS ReopenReason,
                   sales_amount AS SalesAmount, purchase_amount AS PurchaseAmount,
                   receipt_amount AS ReceiptAmount, payment_amount AS PaymentAmount,
                   memo AS Memo
            FROM monthly_closing
            WHERE tenant_id = @TenantId
            ORDER BY `year_month` DESC
            """,
            new { TenantId = tenantId }, cancellationToken: ct))).ToDictionary(x => x.YearMonth);

        // 월 집계의 지금 값 — 보일 달을 한 번에 읽는다.
        var summaries = (await _db.QueryAsync<(string Ym, decimal Sales, decimal Purchase, decimal Receipt, decimal Payment)>(new CommandDefinition(
            """
            SELECT `year_month` AS Ym, total_sales AS Sales, total_purchase AS Purchase, total_receipt AS Receipt, total_payment AS Payment
            FROM monthly_summary
            WHERE tenant_id = @TenantId AND `year_month` IN @Months
            """,
            new { TenantId = tenantId, Months = months }, cancellationToken: ct))).ToDictionary(x => x.Ym);

        // 보일 달을 채워서 반환
        var result = new List<MonthlyClosingDto>();
        foreach (var ym in months)
        {
            if (!existing.TryGetValue(ym, out var dto))
                dto = new MonthlyClosingDto { YearMonth = ym, Status = "open" };   // 마감 정보 없음 = 미마감

            // 결함 62 — 마감한 달만 마감 때 저장한 값을 보인다. 다시 연 달은 그 뒤에 고친 전표까지 든 지금 값을 보인다.
            if (dto.Status != "closed")
            {
                var current = summaries.GetValueOrDefault(ym);
                dto.SalesAmount = current.Sales;
                dto.PurchaseAmount = current.Purchase;
                dto.ReceiptAmount = current.Receipt;
                dto.PaymentAmount = current.Payment;
            }

            dto.YearMonthLabel = FormatYm(ym);
            dto.StatusLabel = StatusLabels.GetValueOrDefault(dto.Status, dto.Status);
            result.Add(dto);
        }
        return result;
    }

    public async Task CloseAsync(CloseMonthRequest request, string tenantId, string userId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);

        var ym = (request.YearMonth ?? string.Empty).Trim();
        if (!IsYearMonth(ym))
            throw new InvalidOperationException("마감할 달을 다시 골라 주세요.");

        // 결함 63 — 앞에 안 닫은 달이 있으면 그 가운데 가장 이른 달을 알려 주고 멈춘다.
        // 이 읽기는 거래를 열기 전에 끝낸다. 거래 안에서 먼저 읽으면 아래의 월 집계가 옛 값으로 읽힌다.
        var firstOpen = await FindFirstUnclosedMonthAsync(tenantId, ym, ct);
        if (firstOpen is not null)
            throw new InvalidOperationException($"{int.Parse(firstOpen[..4])}년 {int.Parse(firstOpen[4..])}월을 먼저 마감해 주세요.");

        (decimal Sales, decimal Purchase, decimal Receipt, decimal Payment) summary;
        using (var tx = _db.BeginTransaction())
        {
            try
            {
                // 결함 60 — 거래의 첫 문장이 「마감」 쓰기다. 적는 중인 전표가 있으면 여기서 그 전표가 끝나기를 기다리고,
                // 그 뒤에 읽는 월 집계에 그 전표까지 든다. 이 앞에 읽기를 두거나 이 문장에서 읽으면 마감 금액에서 빠진다.
                await _db.ExecuteAsync(new CommandDefinition(
                    """
                    INSERT INTO monthly_closing
                      (closing_id, tenant_id, `year_month`, status, closed_at, closed_by, memo)
                    VALUES
                      (UUID(), @TenantId, @Ym, 'closed', NOW(6), @UserId, @Memo)
                    ON DUPLICATE KEY UPDATE
                      status = 'closed', closed_at = NOW(6), closed_by = @UserId,
                      memo = @Memo, reopened_at = NULL, reopened_by = NULL, reopen_reason = NULL
                    """,
                    new { TenantId = tenantId, Ym = ym, UserId = userId, request.Memo }, transaction: tx, cancellationToken: ct));

                // monthly_summary에서 금액 스냅샷
                summary = await _db.QueryFirstOrDefaultAsync<(decimal Sales, decimal Purchase, decimal Receipt, decimal Payment)>(
                    new CommandDefinition(
                        "SELECT COALESCE(total_sales,0) AS Sales, COALESCE(total_purchase,0) AS Purchase, COALESCE(total_receipt,0) AS Receipt, COALESCE(total_payment,0) AS Payment FROM monthly_summary WHERE tenant_id = @TenantId AND `year_month` = @Ym",
                        new { TenantId = tenantId, Ym = ym }, transaction: tx, cancellationToken: ct));

                await _db.ExecuteAsync(new CommandDefinition(
                    """
                    UPDATE monthly_closing SET
                      sales_amount = @Sales, purchase_amount = @Purchase,
                      receipt_amount = @Receipt, payment_amount = @Payment
                    WHERE tenant_id = @TenantId AND `year_month` = @Ym
                    """,
                    new { TenantId = tenantId, Ym = ym, summary.Sales, summary.Purchase, summary.Receipt, summary.Payment },
                    transaction: tx, cancellationToken: ct));

                tx.Commit();
            }
            catch (Exception)
            {
                try { tx.Rollback(); } catch (Exception rbex) { Console.Error.WriteLine($"[MonthlyClosingService] rollback failed: {rbex.Message}"); }
                throw;
            }
        }

        // 감사로그 — 마감 확정 (DB-16 미실행 환경에서는 서비스 내부에서 스킵)
        var afterJson = $"{{\"status\":\"closed\",\"sales\":{summary.Sales},\"purchase\":{summary.Purchase},\"receipt\":{summary.Receipt},\"payment\":{summary.Payment}}}";
        await _audit.LogAsync("state_change", "monthly_closing", ym,
            beforeJson: "{\"status\":\"open\"}", afterJson: afterJson, ct: ct);
    }

    /// <summary>
    /// <paramref name="beforeYm"/> 보다 앞이고 아직 안 닫은 달 가운데 자료가 있는 가장 이른 달(yyyyMM). 없으면 null (결함 63).
    /// </summary>
    /// <remarks>
    /// 저장만 한 전표도 자료로 본다. 취소한 전표와 이전 프로그램에서 옮겨 온 자료는 안 본다 — 옮겨 온 고객이 지난 몇 해를 다 닫아야 하는 일을 막는다.
    /// 다시 연 달은 자료가 없어도 먼저 닫아야 한다. 달은 숫자로 견준다(글자로 견주면 표와 셈의 글자 차례가 달라 오류가 날 수 있다).
    /// </remarks>
    private async Task<string?> FindFirstUnclosedMonthAsync(string tenantId, string beforeYm, CancellationToken ct)
    {
        var first = await _db.QueryFirstOrDefaultAsync<int?>(new CommandDefinition(
            """
            SELECT CAST(MIN(x.ym) AS SIGNED) FROM (
                SELECT d.ym FROM (
                    SELECT EXTRACT(YEAR_MONTH FROM receipt_date) AS ym FROM purchase_receipts
                     WHERE tenant_id = @TenantId AND receipt_date < @Before AND status NOT IN ('canceled','cancelled') AND source_type <> 'migration'
                    UNION SELECT EXTRACT(YEAR_MONTH FROM delivery_date) FROM sales_deliveries
                     WHERE tenant_id = @TenantId AND delivery_date < @Before AND status NOT IN ('canceled','cancelled') AND is_deleted = 0 AND source_type <> 'migration'
                    UNION SELECT EXTRACT(YEAR_MONTH FROM return_date) FROM purchase_returns
                     WHERE tenant_id = @TenantId AND return_date < @Before AND status NOT IN ('canceled','cancelled') AND is_deleted = 0
                    UNION SELECT EXTRACT(YEAR_MONTH FROM return_date) FROM sales_returns
                     WHERE tenant_id = @TenantId AND return_date < @Before AND status NOT IN ('canceled','cancelled') AND is_deleted = 0
                    UNION SELECT EXTRACT(YEAR_MONTH FROM collection_date) FROM collections
                     WHERE tenant_id = @TenantId AND collection_date < @Before AND is_active = 1 AND COALESCE(source_type,'') <> 'migration'
                    UNION SELECT EXTRACT(YEAR_MONTH FROM payment_date) FROM payments
                     WHERE tenant_id = @TenantId AND payment_date < @Before AND is_active = 1 AND COALESCE(source_type,'') <> 'migration'
                    UNION SELECT EXTRACT(YEAR_MONTH FROM tx_date) FROM cashbook
                     WHERE tenant_id = @TenantId AND tx_date < @Before AND is_active = 1 AND COALESCE(source_type,'') <> 'migration'
                    UNION SELECT EXTRACT(YEAR_MONTH FROM expense_date) FROM expenses
                     WHERE tenant_id = @TenantId AND expense_date < @Before AND is_active = 1 AND approval_status <> 'rejected' AND COALESCE(source_type,'') <> 'migration'
                    UNION SELECT EXTRACT(YEAR_MONTH FROM entry_date) FROM journal_entries
                     WHERE tenant_id = @TenantId AND entry_date < @Before AND COALESCE(source_type,'') <> 'migration'
                ) d
                WHERE d.ym NOT IN (SELECT CAST(`year_month` AS UNSIGNED) FROM monthly_closing WHERE tenant_id = @TenantId AND status = 'closed')
                UNION
                SELECT CAST(`year_month` AS UNSIGNED) FROM monthly_closing
                 WHERE tenant_id = @TenantId AND `year_month` < @BeforeYm AND status <> 'closed'
            ) x
            """,
            new { TenantId = tenantId, BeforeYm = beforeYm, Before = new DateTime(int.Parse(beforeYm[..4]), int.Parse(beforeYm[4..]), 1) },
            cancellationToken: ct));
        return first?.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public async Task ReopenAsync(ReopenMonthRequest request, string tenantId, string userId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);

        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new InvalidOperationException("재오픈 사유를 입력해주세요.");

        // 이후 월이 마감되어 있으면 재오픈 불가
        var nextYm = GetNextYm(request.YearMonth);
        var nextStatus = await _db.QueryFirstOrDefaultAsync<string>(new CommandDefinition(
            "SELECT status FROM monthly_closing WHERE tenant_id = @TenantId AND `year_month` = @Ym AND status = 'closed'",
            new { TenantId = tenantId, Ym = nextYm }, cancellationToken: ct));
        if (nextStatus == "closed")
            throw new InvalidOperationException($"{FormatYm(nextYm)}이 마감 상태이므로 재오픈할 수 없습니다. 이후 월을 먼저 재오픈해주세요.");

        await _db.ExecuteAsync(new CommandDefinition(
            """
            UPDATE monthly_closing SET
              status = 'reopened', reopened_at = NOW(6), reopened_by = @UserId, reopen_reason = @Reason
            WHERE tenant_id = @TenantId AND `year_month` = @Ym AND status = 'closed'
            """,
            new { TenantId = tenantId, Ym = request.YearMonth, UserId = userId, Reason = request.Reason },
            cancellationToken: ct));

        // 감사로그 — 재오픈 (사유 포함)
        await _audit.LogAsync("state_change", "monthly_closing", request.YearMonth,
            beforeJson: "{\"status\":\"closed\"}",
            afterJson: "{\"status\":\"reopened\"}",
            reason: request.Reason, ct: ct);
    }

    public async Task<bool> IsClosedAsync(string tenantId, DateTime date, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        var ym = date.ToString("yyyyMM");
        var status = await _db.QueryFirstOrDefaultAsync<string>(new CommandDefinition(
            "SELECT status FROM monthly_closing WHERE tenant_id = @TenantId AND `year_month` = @Ym",
            new { TenantId = tenantId, Ym = ym }, cancellationToken: ct));
        return status == "closed";
    }

    // ── 헬퍼 ──

    private static string FormatYm(string ym) =>
        ym.Length == 6 ? $"{ym[..4]}년 {ym[4..]}월" : ym;

    /// <summary>「202611」처럼 여섯 자리 숫자이고 달이 1 ~ 12 인가.</summary>
    private static bool IsYearMonth(string ym) =>
        ym.Length == 6 && ym.All(char.IsAsciiDigit) && ym[0] != '0' && int.Parse(ym[4..]) is >= 1 and <= 12;

    private static string GetNextYm(string ym)
    {
        var y = int.Parse(ym[..4]);
        var m = int.Parse(ym[4..]);
        if (m == 12) { y++; m = 1; } else m++;
        return $"{y}{m:D2}";
    }

    private async Task EnsureOpenAsync(CancellationToken ct)
    {
        if (_db.State == ConnectionState.Open) return;
        if (_db is DbConnection c) { await c.OpenAsync(ct); return; }
        _db.Open();
    }
}
