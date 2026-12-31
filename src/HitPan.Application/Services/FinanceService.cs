using System.Data;
using System.Data.Common;
using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Interfaces;
using MySqlConnector;

namespace HitPan.Application.Services;

/// <summary>경리·세무 통합 서비스 — 현금출납장, 매입매출장, 부가세, 경비, 손익</summary>
public class FinanceService : IFinanceService
{
    private readonly IDbConnection _db;
    private readonly IAuditService _audit;

    // 작(2026-08-13) 단계2: 경비를 등록하면 결재자에게 바로 알린다.
    private readonly INotificationService _notifier;

    public FinanceService(IDbConnection db, IAuditService audit, INotificationService notifier)
    {
        _db = db;
        _audit = audit;
        _notifier = notifier;
    }

    // ═══════════════════════════════════════
    // 현금출납장
    // ═══════════════════════════════════════

    public async Task<List<CashbookDto>> GetCashbookAsync(string tenantId, DateTime? from, DateTime? to, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        // 누적 잔액은 SQL window function으로 계산 (O(n) 메모리 루프 제거)
        var sql = $"""
            SELECT t.*,
                   CASE WHEN t.RefType = '{ExpenseRepaid}' THEN '직원에게 갚은 경비' ELSE (SELECT a.account_name
                      FROM journal_entries e
                      JOIN journal_lines l ON l.tenant_id = e.tenant_id AND l.entry_id = e.entry_id
                      JOIN accounts a ON a.tenant_id = l.tenant_id AND a.account_code = l.account_code
                     WHERE e.tenant_id = @TenantId AND e.source_type = 'cashbook' AND e.source_id = t.CashbookId
                       AND ((t.TxType = 'income' AND l.credit_amount > 0) OR (t.TxType = 'expense' AND l.debit_amount > 0))
                     LIMIT 1) END AS MoneyName
              FROM (
                SELECT c.cashbook_id AS CashbookId, c.tx_date AS TxDate, c.tx_type AS TxType,
                       c.category AS Category, c.partner_id AS PartnerId, p.partner_name AS PartnerName,
                       c.description AS Description, c.income_amount AS IncomeAmount,
                       c.expense_amount AS ExpenseAmount,
                       SUM(CASE WHEN c.CardLater THEN 0 ELSE c.income_amount - c.expense_amount END) OVER (
                           ORDER BY c.tx_date ASC, c.created_at ASC, c.cashbook_id ASC
                           ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW
                       ) AS Balance,
                       c.payment_method AS PaymentMethod, c.memo AS Memo,
                       (c.ref_doc_id IS NOT NULL AND COALESCE(c.ref_doc_type, '') <> '{ExpenseRepaid}') AS Linked,
                       c.ref_doc_type AS RefType, c.created_at AS CreatedAt, c.CardLater
                FROM (SELECT k.*, {CardLaterSql} AS CardLater FROM cashbook k WHERE k.tenant_id = @TenantId AND k.is_active = 1) c
                LEFT JOIN partners p ON p.partner_id = c.partner_id AND p.tenant_id = c.tenant_id
            ) t WHERE 1 = 1
            """;
        // 20261229 결함 54 — 기간은 잔액을 다 쌓은 뒤 바깥에서 거른다. 안에서 거르면 기간 앞의 돈이 잔액에서 빠진다.
        if (from.HasValue) sql += " AND t.TxDate >= @From";
        if (to.HasValue) sql += " AND t.TxDate <= @To";
        sql += " ORDER BY t.TxDate DESC, t.CreatedAt DESC, t.CashbookId DESC";

        return (await _db.QueryAsync<CashbookDto>(new CommandDefinition(
            sql, new { TenantId = tenantId, From = from, To = to }, cancellationToken: ct))).ToList();
    }

    /// <summary>
    /// 신용카드로 나간 줄 — 화면 잔액은 카드 대금이 빠지는 날 한 번만 준다(20261231 대표 결재). 출납장 표의 별칭은 <c>k</c>.
    /// 분개가 있거나 [같은 돈]으로 이은 줄만이다. 둘 다 이 판부터 생긴다. 앞서 적은 줄은 둘 다 없어 잔액이 1원도 안 바뀐다.
    /// 이은 것의 분개가 이미 현금 · 보통예금을 줄였으면(앞서 카드로 낸 지급) 카드 대금에서 그 금액을 빼고 적으므로 그 줄에서 준다. 취소한 것은 준 것이 아니다.
    /// </summary>
    private const string CardLaterSql = $"""
        (k.tx_type = 'expense' AND k.payment_method = 'card'
          AND ((k.ref_doc_id IS NOT NULL
                AND NOT EXISTS (SELECT 1 FROM journal_entries ke
                                  JOIN journal_lines kl ON kl.tenant_id = ke.tenant_id AND kl.entry_id = ke.entry_id AND kl.credit_amount > 0
                                                       AND kl.account_code IN ('{AutoJournalHelper.Cash}', '{AutoJournalHelper.BankDeposit}')
                                 WHERE ke.tenant_id = k.tenant_id AND ke.source_type = k.ref_doc_type AND ke.source_id = k.ref_doc_id
                                   AND NOT EXISTS (SELECT 1 FROM journal_entries kx
                                                    WHERE kx.tenant_id = ke.tenant_id AND kx.source_id = ke.source_id AND kx.source_type = CONCAT(ke.source_type, '_cancel'))))
               OR EXISTS (SELECT 1 FROM journal_entries ke WHERE ke.tenant_id = k.tenant_id AND ke.source_type = 'cashbook' AND ke.source_id = k.cashbook_id)))
        """;

    /// <summary>앞서 카드로 낸 지급(보통예금으로 적힌 것)이 최근 석 달 안에 있는가. 있으면 카드 대금에서 빼고 적으라고 안내한다.</summary>
    private Task<bool> HasOldCardPaymentAsync(string tenantId, CancellationToken ct)
        => _db.ExecuteScalarAsync<bool>(new CommandDefinition(
            $"""
            SELECT EXISTS (SELECT 1 FROM journal_entries e
                             JOIN journal_lines l ON l.tenant_id = e.tenant_id AND l.entry_id = e.entry_id AND l.credit_amount > 0
                            WHERE e.tenant_id = @TenantId AND e.entry_date >= CURDATE() - INTERVAL 3 MONTH AND {CardPaymentMoneySql}
                              AND NOT EXISTS (SELECT 1 FROM journal_entries x
                                               WHERE x.tenant_id = e.tenant_id AND x.source_id = e.source_id AND x.source_type = 'payment_cancel'))
            """, new { TenantId = tenantId }, cancellationToken: ct));

    /// <summary>「무슨 돈」에서 고를 수 있는 것(20261231 결함 48-나). 저장할 때와 같은 함수로 거른다.</summary>
    public async Task<List<CashbookAccountDto>> GetCashbookAccountsAsync(string tenantId, string txType, string? method, CancellationToken ct = default)
    {
        var isIncome = IsCashbookIncome(txType);
        await EnsureOpenAsync(ct);
        var oldCardPaid = !isIncome && await HasOldCardPaymentAsync(tenantId, ct);
        return (await CashbookMoneyAccounts.ReadAsync(_db, null, tenantId, null, ct))
            .Where(a => CashbookMoneyAccounts.WhyNot(a, isIncome, method) is null)
            .SelectMany(a => CashbookMoneyAccounts.KindsOf(a.Code, isIncome).Select(kind => new CashbookAccountDto
            {
                AccountCode = a.Code,
                Kind = kind,
                Label = CashbookMoneyAccounts.LabelOf(a, isIncome, kind),
                Guide = CashbookMoneyAccounts.GuideOf(a.Code, kind, oldCardPaid)
            })).ToList();
    }

    private static bool IsCashbookIncome(string? txType) => txType switch
    {
        "income" => true,
        "expense" => false,
        _ => throw new InvalidOperationException("입금인지 출금인지 골라 주세요."),
    };

    /// <summary>[다른 돈]이라고 답한 줄의 표시. 이은 전표가 없어도 정합성 검사가 다시 묻지 않는다.</summary>
    private const string CheckedDifferentMoney = "checked_different";

    /// <summary>[새로 쓴 돈]이라고 답한 줄의 표시(20261231). 직원 경비와 다시 견주지 않는다. 수금 · 지급과는 전처럼 견준다.</summary>
    private const string CheckedNewMoney = "checked_new_money";

    /// <summary>[다른 돈]과 [새로 쓴 돈]을 둘 다 답한 줄의 표시.</summary>
    private const string CheckedBoth = "checked_both";

    /// <summary>직원에게 갚은 경비에 이은 줄(20261231). [같은 돈]으로 이은 줄(<c>expense</c>)과 달리 <b>제 분개가 있다</b>.</summary>
    private const string ExpenseRepaid = CashbookMoneyKind.ExpenseRepaid;

    /// <summary>수금 · 지급 · 경비 · 급여 · 퇴직금이 저절로 적은 분개 가운데, 취소되지 않았고 다른 출납장 줄에 안 이어진 것(20261229 결함 48).</summary>
    private const string OpenAutoMoneySql = $"""
        e.source_type IN ('collection', 'payment', 'expense', 'payroll', 'severance')
          AND {NotCancelledNorLinkedSql}
        """;

    /// <summary>
    /// 이어진 것은 [같은 돈]으로 이은 줄뿐이다(20261231). 직원에게 갚은 줄(<see cref="ExpenseRepaid"/>)은 갚은 돈이라 여기서 빼지 않는다.
    /// 빼면 먼저 갚은 경비와 같은 신용카드 줄을 묻지 않아 비용이 두 번 적힌다. 등록할 때의 물음과 정합성 검사가 같이 쓴다.
    /// </summary>
    private const string NotCancelledNorLinkedSql = $"""
        NOT EXISTS (SELECT 1 FROM journal_entries x
                           WHERE x.tenant_id = e.tenant_id AND x.source_id = e.source_id AND x.source_type = CONCAT(e.source_type, '_cancel'))
          AND NOT EXISTS (SELECT 1 FROM cashbook k
                           WHERE k.tenant_id = e.tenant_id AND k.is_active = 1 AND k.ref_doc_id = e.source_id
                             AND k.ref_doc_type = e.source_type)
        """;

    /// <summary>
    /// 카드로 낸 지급이 보통예금으로 적은 줄(20261230 CTO 판정 6). 출납장의 카드 출금은 미지급금이라 계정만 견주면 같은 돈을 못 찾는다.
    /// <b>출납장 줄이 카드 출금일 때만</b> 붙인다. 계좌이체 지급 · 급여는 묻지 않는다.
    /// 20261231 부터 카드 지급도 미지급금으로 적혀 저절로 찾는다. 이 글은 <b>옛 지급 때문에</b> 남긴다.
    /// </summary>
    private const string CardPaymentMoneySql = $"""
        e.source_type = 'payment' AND l.account_code = '{AutoJournalHelper.BankDeposit}'
          AND EXISTS (SELECT 1 FROM payments pm
                       WHERE pm.tenant_id = e.tenant_id AND pm.payment_id = e.source_id AND pm.payment_method = 'card')
        """;

    /// <summary>
    /// 현금 ↔ 통장으로 옮긴 돈의 반대쪽(20261231 결함 48-나). 옮긴 돈은 먼저 적은 줄이 분개 하나로 양쪽을 다 적는다.
    /// 출금 줄이 옮긴 돈의 반대쪽은 입금 줄이고, 입금 줄이면 출금 줄이다. 같은 방향의 줄은 다른 돈이라 묻지 않는다.
    /// </summary>
    private const string TransferOtherSideSql = $"""
        e.source_type = 'cashbook' AND l.account_code IN ('{AutoJournalHelper.Cash}', '{AutoJournalHelper.BankDeposit}')
          AND EXISTS (SELECT 1 FROM cashbook c1
                       WHERE c1.tenant_id = e.tenant_id AND c1.cashbook_id = e.source_id AND c1.is_active = 1 AND c1.tx_type = @OtherType)
          AND {NotCancelledNorLinkedSql}
        """;

    /// <summary>
    /// 아직 승인하지 않은 경비(20261231 결함 48-나). 비용을 골라 적은 뒤 같은 경비가 승인되면 손익에 두 번 잡혀서 먼저 묻는다.
    /// 승인 전이라 결제한 곳은 견주지 않고 날짜와 합계만 본다.
    /// 20261231 — 카드 · 개인 돈으로 쓴 경비는 승인하면 미지급금으로만 적힌다. 출납장 줄도 카드(미지급금)일 때만 [같은 돈]이다.
    /// 현금 · 통장으로 나간 돈을 여기에 이으면 나간 돈이 장부에 안 적힌다. 직원 경비를 갚은 돈은 <see cref="UnpaidExpenseSql"/> 로 묻는다.
    /// 승인 전에 먼저 갚은 경비도 신용카드 줄과는 견준다. 까닭은 <see cref="NotCancelledNorLinkedSql"/> 과 같다.
    /// </summary>
    private const string PendingExpenseSql = $"""
        SELECT 'expense' AS DocType, x.id AS DocId, x.day AS TxDate, NULL AS PartnerName, CONCAT('승인 대기: ', x.description) AS Description,
               x.amount AS Amount, 1 AS Pending, x.created_at AS CreatedAt
          FROM (SELECT expense_id AS id, expense_date AS day, description, amount + vat_amount AS amount, created_at
                  FROM expenses
                 WHERE tenant_id = @TenantId AND expense_date = @Date AND is_active = 1 AND approval_status = 'pending'
                   AND (@CardOut = 1 OR payment_method NOT IN ('card', 'personal'))
                UNION ALL
                SELECT request_id, request_date, description, amount, created_at
                  FROM hr_expense_requests
                 WHERE tenant_id = @TenantId AND request_date = @Date AND status = 'pending' AND @CardOut = 1) x
         WHERE x.amount = @Amount
           AND NOT EXISTS (SELECT 1 FROM cashbook k
                            WHERE k.tenant_id = @TenantId AND k.is_active = 1 AND k.ref_doc_type = 'expense' AND k.ref_doc_id = x.id)
        """;

    /// <summary>
    /// 직원이 제 돈으로 쓰고 아직 돌려받지 못한 경비(20261231). 회계 화면의 개인카드와 직원이 올린 신청이다.
    /// 승인한 것은 장부에 적힌 것만 센다. 금액은 출납장에서 갚은 만큼 뺀 남은 금액이고, 다 갚은 것은 뺀다. 카드로 쓴 회사 경비는 넣지 않는다.
    /// 신용카드 줄에 [같은 돈]으로 이은 것(<c>expense</c>)은 직원에게 돈을 준 것이 아니라서 아직 안 갚은 것이다.
    /// 등록할 때의 물음과 정합성 검사가 같은 글을 쓴다. 파라미터는 <c>@TenantId</c> 하나다.
    /// </summary>
    private const string UnpaidExpenseSql = $"""
        SELECT x.id AS ExpenseId, x.day AS ExpenseDate, x.employee_id AS EmployeeId, x.description AS Description,
               x.amount - COALESCE(r.paid, 0) AS Amount, x.pending AS Pending
          FROM (SELECT expense_id AS id, expense_date AS day, employee_id, description, amount + vat_amount AS amount, approval_status = 'pending' AS pending
                  FROM expenses
                 WHERE tenant_id = @TenantId AND is_active = 1 AND payment_method = 'personal' AND approval_status IN ('approved', 'pending')
                UNION ALL
                SELECT request_id, request_date, employee_id, description, amount, status = 'pending'
                  FROM hr_expense_requests
                 WHERE tenant_id = @TenantId AND status IN ('approved', 'pending')) x
          LEFT JOIN (SELECT ref_doc_id, SUM(expense_amount) AS paid
                       FROM cashbook
                      WHERE tenant_id = @TenantId AND is_active = 1 AND ref_doc_type = '{ExpenseRepaid}'
                      GROUP BY ref_doc_id) r ON r.ref_doc_id = x.id
         WHERE x.amount > COALESCE(r.paid, 0)
           AND (x.pending = 1 OR EXISTS (SELECT 1 FROM journal_entries e
                                          WHERE e.tenant_id = @TenantId AND e.source_type = 'expense' AND e.source_id = x.id))
        """;

    /// <summary>그날부터의 안 갚은 직원 경비. 신청이 늦어 날짜가 출금일보다 뒤일 수 있어 뒤는 막지 않는다.</summary>
    private async Task<List<CashbookUnpaidExpenseDto>> FindUnpaidExpensesAsync(IDbTransaction tx, string tenantId, DateTime since, CancellationToken ct)
        => (await _db.QueryAsync<CashbookUnpaidExpenseDto>(new CommandDefinition(
            $"""
            SELECT u.ExpenseId, u.ExpenseDate, emp.emp_name AS EmployeeName, u.Description, u.Amount, u.Pending
              FROM ({UnpaidExpenseSql}) u
              LEFT JOIN employees emp ON emp.employee_id = u.EmployeeId AND emp.tenant_id = @TenantId
             WHERE u.ExpenseDate >= @Since
             ORDER BY u.ExpenseDate, u.ExpenseId
            """,
            new { TenantId = tenantId, Since = since.Date }, transaction: tx, cancellationToken: ct))).ToList();

    /// <summary>적요에 「카드」가 있고 장부에 갚을 돈(미지급금)이 그만큼 있는가 — 카드 대금을 비용으로 고른 듯하다.</summary>
    private async Task<bool> LooksLikeCardBillAsync(IDbTransaction tx, string tenantId, string? description, decimal amount, CancellationToken ct)
        => description is not null && description.Contains("카드", StringComparison.Ordinal)
            && await _db.ExecuteScalarAsync<decimal>(new CommandDefinition(
                "SELECT COALESCE(SUM(credit_amount - debit_amount), 0) FROM journal_lines WHERE tenant_id = @TenantId AND account_code = @Account",
                new { TenantId = tenantId, Account = AutoJournalHelper.AccountsPayableOther }, transaction: tx, cancellationToken: ct)) >= amount;

    /// <summary>같은 날 · 같은 방향 · 같은 금액 · 같은 현금 계정으로 이미 장부에 적힌 돈. 카드 출금이면 카드로 낸 지급도 본다.</summary>
    private async Task<List<CashbookSameMoneyDto>> FindSameMoneyAsync(
        IDbTransaction tx, string tenantId, DateTime date, bool isIncome, decimal amount, string? method, CancellationToken ct)
        => (await _db.QueryAsync<CashbookSameMoneyDto>(new CommandDefinition(
            $"""
            SELECT e.source_type AS DocType, e.source_id AS DocId, e.entry_date AS TxDate, p.partner_name AS PartnerName,
                   CASE WHEN e.source_type IN ('expense', 'cashbook') THEN e.description END AS Description, l.debit_amount + l.credit_amount AS Amount,
                   0 AS Pending, e.created_at AS CreatedAt
              FROM journal_entries e
              JOIN journal_lines l ON l.entry_id = e.entry_id AND l.tenant_id = e.tenant_id
              LEFT JOIN partners p ON p.partner_id = l.partner_id AND p.tenant_id = l.tenant_id
             WHERE e.tenant_id = @TenantId AND e.entry_date = @Date
               AND (l.account_code = @Account OR (@CardOut = 1 AND {CardPaymentMoneySql}))
               AND {(isIncome ? "l.debit_amount" : "l.credit_amount")} = @Amount
               AND (({OpenAutoMoneySql}) OR ({TransferOtherSideSql}))
            {(isIncome ? "" : $"UNION ALL {PendingExpenseSql}")}
             ORDER BY CreatedAt
            """,
            new { TenantId = tenantId, Date = date.Date, Account = AutoJournalHelper.ResolveCashbookAccount(isIncome, method), Amount = amount,
                  OtherType = isIncome ? "expense" : "income",
                  CardOut = !isIncome && string.Equals(method, "card", StringComparison.OrdinalIgnoreCase) ? 1 : 0 },
            transaction: tx, cancellationToken: ct))).ToList();

    private const string LinkGoneMessage = "고른 돈이 그 사이 지워졌거나 다른 줄에 이어졌습니다. 다시 등록해 주세요.";

    public async Task<CashbookCreateResult> CreateCashbookAsync(CreateCashbookRequest req, string tenantId, string userId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        var isIncome = IsCashbookIncome(req.TxType);
        // 20261231 — 직원 경비를 갚은 돈인지는 현금이나 통장에서 나간 돈일 때만 본다.
        var cashOut = !isIncome && (string.Equals(req.PaymentMethod, "cash", StringComparison.OrdinalIgnoreCase)
                                 || string.Equals(req.PaymentMethod, "bank_transfer", StringComparison.OrdinalIgnoreCase));
        var repaidIds = req.RepaidExpenseIds?.Distinct().ToArray() ?? Array.Empty<string>();
        if (repaidIds.Length > 0 && !cashOut)
            throw new InvalidOperationException("직원에게 갚은 경비는 출금이고 결제수단이 현금이나 계좌이체일 때만 적을 수 있습니다.");
        // 20270101 — 업체는 골라도 되고 비워도 된다. 골랐으면 우리 회사 업체인지 본다(지운 업체는 된다).
        if (!string.IsNullOrWhiteSpace(req.PartnerId))
            await PartnerTenantGuard.EnsurePartnerBelongsToTenantAsync(_db, tenantId, req.PartnerId, null, ct);
        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tenantId, req.TxDate, ct);
        using var tx = _db.BeginTransaction();
        try
        {
            var prevBalance = await _db.QueryFirstOrDefaultAsync<decimal>(new CommandDefinition(
                "SELECT COALESCE(balance, 0) FROM cashbook WHERE tenant_id = @TenantId AND is_active = 1 ORDER BY tx_date DESC, created_at DESC LIMIT 1 FOR UPDATE",
                new { TenantId = tenantId }, transaction: tx, cancellationToken: ct));

            // 20261229 결함 48 — 입구 검사와 저장 사이에 그 달이 마감될 수 있어 거래 안에서 다시 본다(분개를 안 만드는 [같은 돈]도 막는다).
            await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tx, tenantId, req.TxDate, ct);

            // 20261231 — 고른 경비를 먼저 잠근다. 두 사람이 같은 경비를 갚으면 뒤의 것은 앞의 것이 끝난 뒤에 다시 본다.
            //   잠그기 전에 그냥 읽으면 앞의 것이 적은 줄이 안 보이므로 아래 읽기보다 앞에 둔다.
            if (repaidIds.Length > 0)
            {
                var mine = new { TenantId = tenantId, Ids = repaidIds };
                await _db.QueryAsync<string>(new CommandDefinition(
                    "SELECT request_id FROM hr_expense_requests WHERE tenant_id = @TenantId AND request_id IN @Ids ORDER BY request_id FOR UPDATE",
                    mine, transaction: tx, cancellationToken: ct));
                await _db.QueryAsync<string>(new CommandDefinition(
                    "SELECT expense_id FROM expenses WHERE tenant_id = @TenantId AND expense_id IN @Ids ORDER BY expense_id FOR UPDATE",
                    mine, transaction: tx, cancellationToken: ct));
            }

            // 20261231 결함 48-나 — 「무슨 돈」. 화면의 목록과 같은 함수로 다시 본다. 비우면 가수금 · 가지급금이다.
            string? account = null;
            var isCost = false;
            var code = repaidIds.Length > 0 ? AutoJournalHelper.AccountsPayableOther : req.AccountCode;
            if (!string.IsNullOrWhiteSpace(code))
            {
                var picked = (await CashbookMoneyAccounts.ReadAsync(_db, tx, tenantId, code, ct)).FirstOrDefault();
                if (CashbookMoneyAccounts.WhyNot(picked, isIncome, req.PaymentMethod) is { } why)
                    throw new InvalidOperationException(why);
                account = picked!.Code;
                isCost = picked.CountsAsExpense;
            }

            // 같은 돈 두 번 적기 막기. 수금 · 지급 · 경비 · 급여는 현금 · 예금 줄을 이미 저절로 적는다.
            var sameMoney = await FindSameMoneyAsync(tx, tenantId, req.TxDate, isIncome, req.Amount, req.PaymentMethod, ct);
            CashbookSameMoneyDto? linked = null;
            if (!string.IsNullOrWhiteSpace(req.SameDocId))
            {
                linked = sameMoney.FirstOrDefault(c => c.DocType == req.SameDocType && c.DocId == req.SameDocId)
                    ?? throw new InvalidOperationException(LinkGoneMessage);
                // 옮긴 돈의 첫 줄을 잇는 사이 그 줄이 지워지면 장부에 없는 줄이 남는다. 첫 줄을 잡고 살아 있는지 다시 본다.
                if (linked.DocType == "cashbook" && await _db.ExecuteScalarAsync<int?>(new CommandDefinition(
                        "SELECT 1 FROM cashbook WHERE cashbook_id = @Id AND tenant_id = @TenantId AND is_active = 1 FOR UPDATE",
                        new { Id = linked.DocId, TenantId = tenantId }, transaction: tx, cancellationToken: ct)) is null)
                    throw new InvalidOperationException(LinkGoneMessage);
            }
            else if (sameMoney.Count > 0 && !req.DifferentMoney)
            {
                tx.Rollback();
                return new CashbookCreateResult { Candidates = sameMoney };
            }

            // 20261231 — 이미 비용으로 적힌 돈을 갚으면서 또 비용으로 적지 않게 먼저 묻는다.
            var repaid = new List<CashbookUnpaidExpenseDto>();
            var newMoney = false;
            if (cashOut && linked is null)
            {
                if (repaidIds.Length == 0 && isCost && !req.NotCardBill && await LooksLikeCardBillAsync(tx, tenantId, req.Description, req.Amount, ct))
                {
                    tx.Rollback();
                    return new CashbookCreateResult { AskCardBill = true };
                }

                // 「직원에게 갚은 경비」라고 밝혔으면 1년 앞까지 고른다. 비용을 골랐을 때 묻는 것은 석 달이다.
                var toEmployee = account == AutoJournalHelper.AccountsPayableOther && req.MoneyKind == CashbookMoneyKind.ExpenseRepaid;
                var unpaid = await FindUnpaidExpensesAsync(tx, tenantId,
                    toEmployee || repaidIds.Length > 0 ? req.TxDate.AddYears(-1) : req.TxDate.AddMonths(-3), ct);
                if (repaidIds.Length > 0)
                {
                    repaid = unpaid.Where(u => repaidIds.Contains(u.ExpenseId)).ToList();
                    if (repaid.Count != repaidIds.Length)
                        throw new InvalidOperationException("고른 경비 가운데 그 사이 갚았거나 바뀐 것이 있습니다. 다시 등록해 주세요.");
                    // 하나만 골랐으면 일부만 갚은 것도 잇는다. 여러 건은 어느 것을 얼마 갚았는지 알 수 없어 합이 같아야 한다.
                    if (repaid is [var only] && req.Amount < only.Amount)
                        only.Amount = req.Amount;
                    else if (repaid.Sum(u => u.Amount) != req.Amount)
                        throw new InvalidOperationException("고른 경비의 남은 금액과 적은 금액이 다릅니다. 여러 경비의 일부만 갚았으면 경비마다 나눠 적어 주세요.");
                }
                else
                {
                    // 갚는 돈은 안 갚은 경비의 합보다 클 수 없다. 그래서 비용은 합으로 견준다. 한 건 · 모아 갚기 · 일부 갚기가 모두 걸린다.
                    var undecided = account is null or AutoJournalHelper.TemporaryPaymentAsset;
                    var maybeRepaid = (isCost && unpaid.Count > 0 && unpaid.Sum(u => u.Amount) >= req.Amount)
                                   || (undecided && unpaid.Any(u => u.Amount == req.Amount));
                    if ((maybeRepaid && !req.NewMoney) || (toEmployee && unpaid.Count > 0 && !req.WithoutPicking))
                    {
                        tx.Rollback();
                        return new CashbookCreateResult { UnpaidExpenses = unpaid };
                    }
                    newMoney = maybeRepaid;
                }
            }

            // 갚은 경비는 하나마다 한 줄이다. 이음 칸이 하나뿐이고, 하나만 잘못 골랐으면 그 줄만 지우면 된다.
            var mark = (sameMoney.Count > 0, newMoney) switch
            {
                (true, true) => CheckedBoth,
                (true, false) => CheckedDifferentMoney,
                (false, true) => CheckedNewMoney,
                _ => null,
            };
            var rows = repaid.Count > 0
                ? repaid.Select(u => (Amount: u.Amount, Text: repaid.Count == 1 ? req.Description : $"{req.Description} — {u.Description}",
                                      RefType: (string?)ExpenseRepaid, RefId: (string?)u.ExpenseId)).ToList()
                : new() { (req.Amount, req.Description, linked?.DocType ?? mark, linked?.DocId) };

            var ids = new List<string>();
            var balance = prevBalance;
            foreach (var row in rows)
            {
                var id = Guid.NewGuid().ToString();
                var text = row.Text.Length > 200 ? row.Text[..200] : row.Text;   // 적요 칸이 200자까지다
                balance += isIncome ? row.Amount : -row.Amount;

                await _db.ExecuteAsync(new CommandDefinition(
                    """
                    INSERT INTO cashbook (cashbook_id, tenant_id, tx_date, tx_type, category, partner_id,
                           description, income_amount, expense_amount, balance, payment_method, memo, created_by, ref_doc_type, ref_doc_id)
                    VALUES (@Id, @TenantId, @TxDate, @TxType, @Category, @PartnerId,
                           @Description, @Income, @Expense, @Balance, @Method, @Memo, @UserId, @RefType, @RefId)
                    """,
                    new { Id = id, TenantId = tenantId, req.TxDate, req.TxType, req.Category, req.PartnerId,
                          Description = text, Income = isIncome ? row.Amount : 0, Expense = isIncome ? 0 : row.Amount, Balance = balance,
                          Method = req.PaymentMethod, req.Memo, UserId = userId, row.RefType, row.RefId },
                    transaction: tx, cancellationToken: ct));

                // [같은 돈]은 이미 장부에 있으므로 분개를 만들지 않는다. 갚은 경비는 나간 돈이 아직 없으므로 만든다.
                if (linked is null)
                    await AutoJournalHelper.RecordCashbookAsync(_db, tx, tenantId, id, req.TxDate, req.PartnerId,
                        isIncome, row.Amount, req.PaymentMethod, userId, text, account, ct);
                ids.Add(id);
            }
            tx.Commit();

            // 감사로그 — 현금출납장 생성. 고른 계정도 남긴다([같은 돈]은 이미 적힌 분개를 따르므로 남길 것이 없다).
            var accountJson = account is null || linked is not null ? "" : $",\"account_code\":\"{account}\"";
            for (var i = 0; i < ids.Count; i++)
            {
                var afterJson = $"{{\"tx_date\":\"{req.TxDate:yyyy-MM-dd}\",\"tx_type\":\"{req.TxType}\",\"amount\":{rows[i].Amount}{accountJson}}}";
                await _audit.LogAsync("create", "cashbook", ids[i], afterJson: afterJson, ct: ct);
            }

            return new CashbookCreateResult { Id = ids[0] };
        }
        catch (Exception)
        {
            try { tx.Rollback(); } catch (Exception rbex) { Console.Error.WriteLine($"[FinanceService] rollback failed: {rbex.Message}"); }
            throw;
        }
    }

    public async Task DeleteCashbookAsync(string id, string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        // 20261229 결함 48 — 줄 끄기 · 월마감 검사 · 되돌림 분개를 한 거래로 묶는다.
        using var tx = _db.BeginTransaction();
        ReverseResult reversed;
        try
        {
            // 첫 문장이 줄을 차지한다. 두 번 눌러도 뒤의 것은 0줄이라 여기서 끝난다.
            if (await _db.ExecuteAsync(new CommandDefinition(
                    "UPDATE cashbook SET is_active = 0 WHERE cashbook_id = @Id AND tenant_id = @TenantId AND is_active = 1",
                    new { Id = id, TenantId = tenantId }, transaction: tx, cancellationToken: ct)) == 0)
            {
                tx.Rollback();
                return;
            }

            var (txDate, description) = await _db.QuerySingleAsync<(DateTime TxDate, string Description)>(new CommandDefinition(
                "SELECT tx_date, description FROM cashbook WHERE cashbook_id = @Id AND tenant_id = @TenantId",
                new { Id = id, TenantId = tenantId }, transaction: tx, cancellationToken: ct));
            await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tx, tenantId, txDate, ct);

            // 20261231 결함 48-나 — 현금 ↔ 통장으로 옮긴 돈은 첫 줄에만 분개가 있다. 이어진 줄을 두고 첫 줄을 지우면 그 줄이 장부에서 빠진다.
            var follower = await _db.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
                """
                SELECT CONCAT(DATE_FORMAT(tx_date, '%Y-%m-%d'), ' ', description) FROM cashbook
                 WHERE tenant_id = @TenantId AND is_active = 1 AND ref_doc_type = 'cashbook' AND ref_doc_id = @Id LIMIT 1
                """, new { Id = id, TenantId = tenantId }, transaction: tx, cancellationToken: ct));
            if (follower is not null)
                throw new InvalidOperationException($"이 돈과 이어진 줄이 있어 지울 수 없습니다. 이어진 줄({follower})을 먼저 지워 주세요.");

            // 옛 줄 · 이관한 줄 · [같은 돈]으로 이은 줄은 제 분개가 없어 되돌릴 것도 없다(NoOriginal).
            reversed = await AutoJournalHelper.ReverseEntryAsync(_db, tx, tenantId, new[] { "cashbook" }, id,
                "cashbook_cancel", id, txDate, description.Length > 150 ? description[..150] : description, null, ct);
            if (reversed == ReverseResult.AlreadyReversed)
                throw new InvalidOperationException("이미 지운 줄입니다.");
            tx.Commit();
        }
        catch (Exception)
        {
            try { tx.Rollback(); }
            catch (Exception rbex) { System.Diagnostics.Trace.TraceWarning($"[FinanceService] 현금출납장 삭제 롤백 실패: {rbex.Message}"); }
            throw;
        }

        // 감사로그 — 현금출납장 소프트 삭제. 되돌릴 분개가 없던 줄은 그렇게 남긴다.
        await _audit.LogAsync("delete", "cashbook", id,
            afterJson: reversed == ReverseResult.NoOriginal ? "{\"journal\":\"no_original\"}" : null, ct: ct);
    }

    // ═══════════════════════════════════════
    // 매입매출장 (자동 집계 — 확정 전표 기반)
    // ═══════════════════════════════════════

    public async Task<List<PurchaseSalesLedgerDto>> GetPurchaseSalesLedgerAsync(string tenantId, DateTime? from, DateTime? to, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        // 매출 (confirmed/invoiced 거래명세서)
        var salesSql = """
            SELECT d.delivery_date AS TxDate, '매출' AS DocType, d.delivery_no AS DocNo,
                   p.partner_name AS PartnerName, d.total_amount AS SupplyAmount,
                   d.vat_amount AS VatAmount, (d.total_amount + d.vat_amount) AS TotalAmount, d.memo AS Memo
            FROM sales_deliveries d
            LEFT JOIN partners p ON p.partner_id = d.partner_id AND p.tenant_id = d.tenant_id
            WHERE d.tenant_id = @TenantId AND d.status IN ('confirmed','invoiced') AND d.is_deleted = 0
            """;
        if (from.HasValue) salesSql += " AND d.delivery_date >= @From";
        if (to.HasValue) salesSql += " AND d.delivery_date <= @To";

        // 매입 (confirmed 매입명세서)
        var purchaseSql = """
            SELECT r.receipt_date AS TxDate, '매입' AS DocType, r.receipt_no AS DocNo,
                   p.partner_name AS PartnerName, r.total_amount AS SupplyAmount,
                   r.vat_amount AS VatAmount, (r.total_amount + r.vat_amount) AS TotalAmount, r.memo AS Memo
            FROM purchase_receipts r
            LEFT JOIN partners p ON p.partner_id = r.partner_id AND p.tenant_id = r.tenant_id
            WHERE r.tenant_id = @TenantId AND r.status = 'confirmed'
            """;
        if (from.HasValue) purchaseSql += " AND r.receipt_date >= @From";
        if (to.HasValue) purchaseSql += " AND r.receipt_date <= @To";

        // 🔴 20260825작17 — 매입반품도 장부에 뜬다.
        //   여기는 **집계가 아니라 전표 목록**이다. 반품을 빼는 게 아니라 **행으로 보여야** 한다.
        //   안 그러면 세무사·거래처가 장부를 볼 때 "매입은 있는데 돌려준 기록이 없는" 장부가 된다.
        //   금액은 음수로 적는다 — 합계를 내면 실제 매입액이 되도록.
        var returnSql = """
            SELECT rt.return_date AS TxDate, '매입반품' AS DocType, rt.return_no AS DocNo,
                   p.partner_name AS PartnerName,
                   -COALESCE(SUM(rti.supply_amount), 0) AS SupplyAmount,
                   -COALESCE(SUM(rti.vat_amount), 0) AS VatAmount,
                   -COALESCE(SUM(rti.supply_amount + rti.vat_amount), 0) AS TotalAmount,
                   rt.memo AS Memo
            FROM purchase_returns rt
            LEFT JOIN purchase_return_items rti ON rti.return_id = rt.return_id AND rti.tenant_id = rt.tenant_id
            LEFT JOIN partners p ON p.partner_id = rt.partner_id AND p.tenant_id = rt.tenant_id
            WHERE rt.tenant_id = @TenantId AND rt.is_deleted = 0 AND rt.status = 'confirmed'
            """;
        if (from.HasValue) returnSql += " AND rt.return_date >= @From";
        if (to.HasValue) returnSql += " AND rt.return_date <= @To";
        returnSql += " GROUP BY rt.return_id, rt.return_date, rt.return_no, p.partner_name, rt.memo";

        // 🔴 20260831작15 — 매출반품도 장부에 뜬다 (사장님 전결 · PRD FR-10).
        //   매입은 20260825작17 에 이 행이 생겼는데 **매출만 없었다.**
        //   세무사가 "반품 건만 뽑아 주세요" 할 때 매출은 못 뽑던 자리다.
        //
        //   ⚠️ 매입 코드(위 returnSql) 복붙이 아니다 — 표·컬럼·철자가 다르다.
        //     · sales_return_items(sri) ← purchase_return_items(rti)
        //     · sales_returns 는 delivery_id(원 거래명세서) 를 갖는다
        //   🔴 status 는 **양성 비교(= 'confirmed')만** 쓴다.
        //     sales_returns 는 취소를 'canceled'(l 하나)로 쓰고 sales_deliveries 는 'cancelled'(l 둘)이라
        //     `<> 'canceled'` 같은 부정 비교를 쓰면 철자 하나로 조용히 통과한다.
        //   🔴 GROUP BY 필수 — LEFT JOIN 이 헤더를 라인 수만큼 뻥튀기한다.
        //   🔴 금액은 **라인(sri) 기준** — 매입반품이 rti 기준이라 대칭을 맞춘다.
        //     (헤더 sales_returns.total_amount 는 공급가 합계라 VAT 축이 어긋난다)
        var salesReturnSql = """
            SELECT sr.return_date AS TxDate, '매출반품' AS DocType, sr.return_no AS DocNo,
                   p.partner_name AS PartnerName,
                   -COALESCE(SUM(sri.supply_amount), 0) AS SupplyAmount,
                   -COALESCE(SUM(sri.vat_amount), 0) AS VatAmount,
                   -COALESCE(SUM(sri.supply_amount + sri.vat_amount), 0) AS TotalAmount,
                   sr.memo AS Memo
            FROM sales_returns sr
            LEFT JOIN sales_return_items sri ON sri.return_id = sr.return_id AND sri.tenant_id = sr.tenant_id
            LEFT JOIN partners p ON p.partner_id = sr.partner_id AND p.tenant_id = sr.tenant_id
            WHERE sr.tenant_id = @TenantId AND sr.is_deleted = 0 AND sr.status = 'confirmed'
            """;
        if (from.HasValue) salesReturnSql += " AND sr.return_date >= @From";
        if (to.HasValue) salesReturnSql += " AND sr.return_date <= @To";
        salesReturnSql += " GROUP BY sr.return_id, sr.return_date, sr.return_no, p.partner_name, sr.memo";

        var sql = $"({salesSql}) UNION ALL ({purchaseSql}) UNION ALL ({returnSql}) UNION ALL ({salesReturnSql}) ORDER BY TxDate DESC, DocType, DocNo"; // 결함 79 — 같은 날 줄은 구분 · 전표번호 차례로 고정

        return (await _db.QueryAsync<PurchaseSalesLedgerDto>(new CommandDefinition(
            sql, new { TenantId = tenantId, From = from, To = to }, cancellationToken: ct))).ToList();
    }

    // ═══════════════════════════════════════
    // 부가세 신고자료 (반기별 집계)
    // ═══════════════════════════════════════

    public async Task<VatSummaryDto> GetVatSummaryAsync(string tenantId, int year, int half, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        // half=1: 1~6월, half=2: 7~12월
        var fromDate = new DateTime(year, half == 1 ? 1 : 7, 1);
        var toDate = new DateTime(year, half == 1 ? 6 : 12, DateTime.DaysInMonth(year, half == 1 ? 6 : 12));

        // 매출 집계 — 🔴 20260831작15: 매출반품을 뺀다 (사장님 전결 · PRD FR-9).
        //   종전에는 안 뺐다 ⇒ **매출세액 과대계상 = 국세청에 더 냈다.**
        //   매입은 아래에서 purchase_returns 를 이미 빼고 있었다(20260825작17). 매출만 빠져 있었다.
        //   ⚠️ 라인(sri) 기준 · 양성 비교(= 'confirmed') · GROUP BY 없이 전체 SUM — 위 매입반품과 같은 규칙.
        //   20261230 결함 84 — 면세는 줄에서 읽는다(ExemptLine). 과세 = 합계 − 면세라 둘을 더하면 언제나 합계다.
        var sales = await _db.QueryFirstOrDefaultAsync<(decimal Supply, decimal Vat, int Cnt, decimal Exempt)>(new CommandDefinition(
            $"""
            SELECT COALESCE(SUM(Supply),0) AS Supply, COALESCE(SUM(Vat),0) AS Vat, COALESCE(SUM(Cnt),0) AS Cnt, COALESCE(SUM(Exempt),0) AS Exempt
            FROM (
              SELECT COALESCE(SUM(total_amount),0) AS Supply, COALESCE(SUM(vat_amount),0) AS Vat, COUNT(*) AS Cnt, 0 AS Exempt
              FROM sales_deliveries
              WHERE tenant_id = @TenantId AND status IN ('confirmed','invoiced') AND is_deleted = 0
                AND delivery_date BETWEEN @From AND @To
              UNION ALL
              SELECT -COALESCE(SUM(sri.supply_amount),0), -COALESCE(SUM(sri.vat_amount),0), -COUNT(DISTINCT sr.return_id),
                     -COALESCE(SUM(CASE WHEN {ExemptLine("sri")} THEN sri.supply_amount ELSE 0 END),0)
              FROM sales_returns sr
              LEFT JOIN sales_return_items sri ON sri.return_id = sr.return_id AND sri.tenant_id = sr.tenant_id
              LEFT JOIN items i ON i.item_id = sri.item_id AND i.tenant_id = sri.tenant_id
              WHERE sr.tenant_id = @TenantId AND sr.is_deleted = 0 AND sr.status = 'confirmed'
                AND sr.return_date BETWEEN @From AND @To
              UNION ALL
              SELECT 0, 0, 0, COALESCE(SUM(sdi.supply_amount),0)
              FROM sales_deliveries sd
              JOIN sales_delivery_items sdi ON sdi.delivery_id = sd.delivery_id AND sdi.tenant_id = sd.tenant_id
              JOIN items i ON i.item_id = sdi.item_id AND i.tenant_id = sdi.tenant_id
              WHERE sd.tenant_id = @TenantId AND sd.status IN ('confirmed','invoiced') AND sd.is_deleted = 0
                AND sd.delivery_date BETWEEN @From AND @To AND {ExemptLine("sdi")}
            ) t
            """,
            new { TenantId = tenantId, From = fromDate, To = toDate }, cancellationToken: ct));

        // 매입 집계
        var purchase = await _db.QueryFirstOrDefaultAsync<(decimal Supply, decimal Vat, int Cnt, decimal Exempt)>(new CommandDefinition(
            $"""
            SELECT COALESCE(SUM(Supply),0) AS Supply, COALESCE(SUM(Vat),0) AS Vat, COALESCE(SUM(Cnt),0) AS Cnt, COALESCE(SUM(Exempt),0) AS Exempt
            FROM (
              SELECT COALESCE(SUM(total_amount),0) AS Supply, COALESCE(SUM(vat_amount),0) AS Vat, COUNT(*) AS Cnt, 0 AS Exempt
              FROM purchase_receipts
              WHERE tenant_id = @TenantId AND status = 'confirmed'
                AND receipt_date BETWEEN @From AND @To
              UNION ALL
              SELECT -COALESCE(SUM(rti.supply_amount),0), -COALESCE(SUM(rti.vat_amount),0), -COUNT(DISTINCT rt.return_id),
                     -COALESCE(SUM(CASE WHEN {ExemptLine("rti")} THEN rti.supply_amount ELSE 0 END),0)
              FROM purchase_returns rt
              LEFT JOIN purchase_return_items rti ON rti.return_id = rt.return_id AND rti.tenant_id = rt.tenant_id
              LEFT JOIN items i ON i.item_id = rti.item_id AND i.tenant_id = rti.tenant_id
              WHERE rt.tenant_id = @TenantId AND rt.is_deleted = 0 AND rt.status = 'confirmed'
                AND rt.return_date BETWEEN @From AND @To
              UNION ALL
              SELECT 0, 0, 0, COALESCE(SUM(pri.supply_amount),0)
              FROM purchase_receipts pr
              JOIN purchase_receipt_items pri ON pri.receipt_id = pr.receipt_id AND pri.tenant_id = pr.tenant_id
              JOIN items i ON i.item_id = pri.item_id AND i.tenant_id = pri.tenant_id
              WHERE pr.tenant_id = @TenantId AND pr.status = 'confirmed'
                AND pr.receipt_date BETWEEN @From AND @To AND {ExemptLine("pri")}
            ) t
            """,
            new { TenantId = tenantId, From = fromDate, To = toDate }, cancellationToken: ct));

        // 20261230 결함 84 — 승인되고 살아 있는 경비의 부가세도 매입세액이다. 접대비 계정으로 가는 분류는 뺀다.
        //   분류가 어느 계정으로 가는지는 장부에 적을 때 쓰는 짝표 하나로 가린다. 직원이 올린 경비 신청에는 부가세 칸이 없다.
        var expenseVats = (await _db.QueryAsync<(string? Category, decimal Vat)>(new CommandDefinition(
            """
            SELECT category, vat_amount FROM expenses
             WHERE tenant_id = @TenantId AND is_active = 1 AND approval_status = 'approved' AND vat_amount <> 0
               AND expense_date BETWEEN @From AND @To
            """,
            new { TenantId = tenantId, From = fromDate, To = toDate }, cancellationToken: ct)))
            .Where(x => ExpenseJournalPoster.ResolveExpenseAccount(x.Category) != AutoJournalHelper.EntertainmentExpense)
            .ToList();
        var expenseVat = expenseVats.Sum(x => x.Vat);

        return new VatSummaryDto
        {
            Period = $"{year}년 {(half == 1 ? "상반기" : "하반기")} ({fromDate:yyyy-MM-dd} ~ {toDate:yyyy-MM-dd})",
            SalesSupply = sales.Supply, SalesVat = sales.Vat, SalesCount = sales.Cnt,
            SalesTaxableSupply = sales.Supply - sales.Exempt, SalesExemptSupply = sales.Exempt,
            PurchaseSupply = purchase.Supply, PurchaseVat = purchase.Vat + expenseVat, PurchaseCount = purchase.Cnt,
            PurchaseTaxableSupply = purchase.Supply - purchase.Exempt, PurchaseExemptSupply = purchase.Exempt,
            PurchaseSlipVat = purchase.Vat, ExpenseVat = expenseVat, ExpenseVatCount = expenseVats.Count,
            NetVat = sales.Vat - purchase.Vat - expenseVat
        };
    }

    /// <summary>면세 줄 — 부가세가 0이고 상품이 「면세」인 줄. 영세는 과세 쪽에 세액 0으로 남는다. 상품 표의 별칭은 <c>i</c>.</summary>
    private static string ExemptLine(string line) => $"({line}.vat_amount = 0 AND i.tax_type = 'exempt')";

    // ═══════════════════════════════════════
    // 경비 처리
    // ═══════════════════════════════════════

    public async Task<List<ExpenseDto>> GetExpensesAsync(string tenantId, DateTime? from, DateTime? to, CancellationToken ct = default)
        => await GetExpensesAsync(tenantId, from, to, 500, ct);

    // 헌법 #19·#25 정합 — limit 기본 500으로 제한 (5/26 진범 #4·#7: 27,640건 폭탄 봉합)
    public async Task<List<ExpenseDto>> GetExpensesAsync(string tenantId, DateTime? from, DateTime? to, int limit, CancellationToken ct = default,
        string? viewerEmployeeId = null, string? viewerUserId = null)
    {
        await EnsureOpenAsync(ct);

        if (limit <= 0 || limit > 5000) limit = 500;

        // 경리 직접 등록 경비
        var sql1 = $"""
            SELECT e.expense_id AS ExpenseId, e.expense_date AS ExpenseDate,
                   e.employee_id AS EmployeeId, emp.emp_name AS EmployeeName,
                   e.category AS Category, e.description AS Description,
                   e.amount AS Amount, e.vat_amount AS VatAmount,
                   e.payment_method AS PaymentMethod, e.receipt_yn AS ReceiptYn,
                   EXISTS (SELECT 1 FROM expense_receipts f
                      WHERE f.tenant_id = e.tenant_id AND f.source = 'acc' AND f.expense_id = e.expense_id) AS HasReceipt, 'acc' AS Source,
                   {ExpenseReceiptService.LockedSql("e", "expense_id")} AS ReceiptLocked,
                   (@Viewer <> '' AND COALESCE(e.created_by, e.employee_id) = @Viewer) AS IsRegistrant,
                   e.approval_status AS ApprovalStatus, e.memo AS Memo,
                   (e.approval_status = 'pending' AND EXISTS (SELECT 1 FROM approval_documents d
                      WHERE d.tenant_id = e.tenant_id AND d.doc_type = 'expense' AND d.ref_id = e.expense_id AND d.status = 'pending')) AS InApproval
            FROM expenses e
            LEFT JOIN employees emp ON emp.employee_id = e.employee_id
            WHERE e.tenant_id = @TenantId AND e.is_active = 1
            """;
        if (from.HasValue) sql1 += " AND e.expense_date >= @From";
        if (to.HasValue) sql1 += " AND e.expense_date <= @To";

        // HR 경비신청 데이터도 포함
        var sql2 = $"""
            SELECT r.request_id AS ExpenseId, r.request_date AS ExpenseDate,
                   r.employee_id AS EmployeeId, emp.emp_name AS EmployeeName,
                   r.category AS Category, r.description AS Description,
                   r.amount AS Amount, 0 AS VatAmount,
                   'personal' AS PaymentMethod, 0 AS ReceiptYn,
                   EXISTS (SELECT 1 FROM expense_receipts f
                      WHERE f.tenant_id = r.tenant_id AND f.source = 'hr' AND f.expense_id = r.request_id) AS HasReceipt, 'hr' AS Source,
                   {ExpenseReceiptService.LockedSql("r", "request_id")} AS ReceiptLocked,
                   0 AS IsRegistrant,
                   r.status AS ApprovalStatus, '경비신청' AS Memo,
                   (r.status = 'pending' AND EXISTS (SELECT 1 FROM approval_documents d
                      WHERE d.tenant_id = r.tenant_id AND d.doc_type = 'expense' AND d.ref_id = r.request_id AND d.status = 'pending')) AS InApproval
            FROM hr_expense_requests r
            LEFT JOIN employees emp ON emp.employee_id = r.employee_id
            WHERE r.tenant_id = @TenantId
            """;
        if (from.HasValue) sql2 += " AND r.request_date >= @From";
        if (to.HasValue) sql2 += " AND r.request_date <= @To";

        var sql = $"({sql1}) UNION ALL ({sql2}) ORDER BY ExpenseDate DESC LIMIT @Limit";

        var rows = (await _db.QueryAsync<ExpenseDto>(new CommandDefinition(
            sql, new { TenantId = tenantId, From = from, To = to, Limit = limit, Viewer = viewerEmployeeId ?? string.Empty }, cancellationToken: ct))).ToList();
        await ApprovalLinkHelper.MarkCanProcessAsync(_db, tenantId, viewerEmployeeId, rows, ct, viewerUserId);
        return rows;
    }

    public async Task<string> CreateExpenseAsync(CreateExpenseRequest req, string tenantId, string userId, CancellationToken ct = default)
    {
        // 20261229 결함 50 — 0원 이하 경비는 장부에 적을 수 없다. 화면도 막지만 서버가 한 번 더 본다.
        if (ExpenseJournalPoster.InvalidAmountReason(req.Amount, req.VatAmount) is { } invalid)
            throw new InvalidOperationException($"{invalid} 금액을 확인해 주세요.");

        await EnsureOpenAsync(ct);
        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tenantId, req.ExpenseDate, ct);
        var id = Guid.NewGuid().ToString();
        await _db.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO expenses (expense_id, tenant_id, expense_date, employee_id, category, description,
                   amount, vat_amount, payment_method, receipt_yn, approval_status, memo, created_by)
            VALUES (@Id, @TenantId, @Date, @EmpId, @Category, @Description,
                   @Amount, @Vat, @Method, @Receipt, 'pending', @Memo, @UserId)
            """,
            new { Id = id, TenantId = tenantId, Date = req.ExpenseDate, EmpId = userId,
                  req.Category, req.Description, req.Amount, Vat = req.VatAmount,
                  Method = req.PaymentMethod, Receipt = req.ReceiptYn ? 1 : 0, req.Memo, UserId = userId },
            cancellationToken: ct));

        // 감사로그 — 경비 생성
        var afterJson = $"{{\"expense_date\":\"{req.ExpenseDate:yyyy-MM-dd}\",\"category\":\"{req.Category}\",\"amount\":{req.Amount}}}";
        await _audit.LogAsync("create", "expense", id, afterJson: afterJson, ct: ct);

        // 결재 워크플로우 트리거 — 설정 ON 시 결재 문서 자동 생성
        // (현장영업·외근 경비 → 대표 결재 라인 자동 연결)
        var docNo = $"EXP-{req.ExpenseDate:yyyyMMdd}-{id.Substring(0, 6)}";
        var title = $"경비 승인 요청: {req.Category} / {req.Amount:N0}원";
        // 봉합 (2026-06-23, 5차 후속 APPR-TRIGGER P2): 트리거 실패가 호출자로 전파되면 이미 커밋된
        //   경비 레코드는 남는데 화면은 500 으로 보이는 불일치가 났다. 판매·매입과 동일하게 "경비 레코드는
        //   이미 커밋, 결재는 부가" 원칙을 적용해 삼키되, 헌법 #15 에 따라 예외 전체를 로그로 남긴다.
        try
        {
            await ApprovalTriggerHelper.TryCreateApprovalAsync(_db,
                "expense", id, docNo, title,
                req.Amount + req.VatAmount,
                tenantId, userId, await ApprovalTriggerHelper.RequesterNameAsync(_db, tenantId, userId, ct), ct, _notifier);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning($"[ApprovalTrigger] 경비 {docNo} 결재 트리거 실패: {ex}");
        }

        return id;
    }

    /// <summary>
    /// 회계 화면에서 경비를 승인 · 반려한다. 결재관리에서 처리한 것과 결과가 같다(20261229 결함 17 · 21).
    /// </summary>
    /// <remarks>
    /// 한 거래로 묶고 차례는 결재 문서 → 월마감 → 경비 → 회계장부다. 장부 적기가 실패하면 승인도 되돌아간다.
    /// 대기 중인 경비만 처리한다. 반려했던 경비를 바로 승인하거나, 장부에 적힌 경비를 반려로 돌릴 수 없다.
    /// </remarks>
    /// <param name="actorEmployeeId">처리한 사원 번호</param>
    /// <param name="actorName">처리한 사람 이름</param>
    /// <param name="reason">반려 사유</param>
    public async Task ApproveExpenseAsync(string expenseId, string tenantId, string action, CancellationToken ct = default,
        string? actorEmployeeId = null, string? actorName = null, string? reason = null, string? actorUserId = null)
    {
        if (action is not ("approved" or "rejected"))
            throw new InvalidOperationException("승인 또는 반려만 할 수 있습니다.");
        var approve = action == "approved";
        // 20261231 — 화면을 거치지 않아도 까닭 없는 반려는 받지 않는다.
        if (!approve && string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("반려 사유를 입력해 주세요.");

        await EnsureOpenAsync(ct);
        using var tx = _db.BeginTransaction();
        try
        {
            // 경비 결재 순서 — 결재가 진행 중이면 대표만 여기서 처리한다. 다른 분은 결재관리에서 결재선대로 한다.
            //   결재 문서를 잠그고 본 뒤에 닫는다. 승인 · 반려 모두 같다. 결재 문서가 없으면 앞과 같다.
            await ApprovalLinkHelper.EnsureLineOrderAsync(_db, tx, tenantId, "expense", expenseId, actorEmployeeId, ct, actorUserId);

            await ApprovalLinkHelper.CloseLinkedAsync(_db, tx, tenantId, "expense", expenseId, action,
                actorEmployeeId, actorName, reason, includeApproved: false, ct, actorUserId);

            // 20261229 결함 60 — 지출한 달이 마감됐으면 승인을 막는다. 반려는 안 막는다.
            if (approve)
            {
                // D9 3번 — 경비 승인 권한 확인. 경비 표를 바꾸기 전에 본다.
                await ExpenseApproverGuard.EnsureAsync(_db, tx, tenantId, expenseId, actorEmployeeId, ct);

                var spentOn = await _db.QueryFirstOrDefaultAsync<DateTime?>(new CommandDefinition(
                    """
                    SELECT expense_date FROM expenses WHERE tenant_id = @TenantId AND expense_id = @Id AND is_active = 1
                    UNION ALL
                    SELECT request_date FROM hr_expense_requests WHERE tenant_id = @TenantId AND request_id = @Id
                    """,
                    new { Id = expenseId, TenantId = tenantId }, transaction: tx, cancellationToken: ct));
                if (spentOn is { } date)
                    await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tx, tenantId, date, ct);
            }

            // 직원 신청 표를 먼저, 없으면 경리 등록 표. 결재관리와 같은 차례다.
            var source = ExpenseSource.EmployeeRequest;
            var updated = await _db.ExecuteAsync(new CommandDefinition(
                """
                UPDATE hr_expense_requests
                   SET status = @Action, approved_by = @Actor, approved_at = NOW(6), reject_reason = @Reason, updated_at = NOW(6)
                 WHERE request_id = @Id AND tenant_id = @TenantId AND status = 'pending'
                """,
                new
                {
                    Id = expenseId, TenantId = tenantId, Action = action, Actor = actorEmployeeId,
                    Reason = approve ? null : ApprovalService.TruncateRejectReason(reason)
                }, transaction: tx, cancellationToken: ct));
            if (updated == 0)
            {
                source = ExpenseSource.Finance;
                updated = await _db.ExecuteAsync(new CommandDefinition(
                    "UPDATE expenses SET approval_status = @Action, updated_at = NOW(6) WHERE expense_id = @Id AND tenant_id = @TenantId AND is_active = 1 AND approval_status = 'pending'",
                    new { Id = expenseId, TenantId = tenantId, Action = action }, transaction: tx, cancellationToken: ct));
            }
            if (updated == 0)
                throw new InvalidOperationException("이미 처리된 문서입니다.");

            // 🔴 20260827작4 — 승인된 것만 회계로 넘어간다. 대기 · 반려 경비가 비용으로 남으면 안 된다.
            //   이미 적혔으면 함수가 아무 일도 안 한다.
            if (approve)
                await ExpenseJournalPoster.PostExpenseAsync(_db, tx, tenantId, source, expenseId, actorEmployeeId, ct);

            tx.Commit();
        }
        catch (Exception)
        {
            try { tx.Rollback(); }
            catch (Exception rbex) { System.Diagnostics.Trace.TraceWarning($"[FinanceService] 경비 처리 롤백 실패: {rbex.Message}"); }
            throw;
        }

        // 감사로그 — 경비 승인/반려 (action 값: approved/rejected)
        var afterJson = $"{{\"action\":\"{action}\"}}";
        // 결함 26 — 경리가 등록한 경비 표에는 반려 사유 칸이 없다. 사유를 잃지 않게 기록에 함께 남긴다.
        await _audit.LogAsync("approve", "expense", expenseId, afterJson: afterJson, reason: approve ? null : ApprovalService.TruncateRejectReason(reason), ct: ct);
    }

    // ═══════════════════════════════════════
    // 손익현황 (월별)
    // ═══════════════════════════════════════

    /// <summary>손익이 「급여」로 세는 계정.</summary>
    private const string ProfitPayrollAccounts = $"'{AutoJournalHelper.SalaryExpense}', '{AutoJournalHelper.SeveranceExpense}'";

    /// <summary>손익이 「경비」로 세는 계정인가(결함 83). 현금출납장 「무슨 돈」의 비용 목록도 이 식을 쓴다(결함 48-나).</summary>
    internal static string ProfitExpenseSql(string code, string type)
        => $"({code} LIKE '8____' AND {type} = 'expense' AND {code} NOT IN ({ProfitPayrollAccounts}))";

    public async Task<List<ProfitSummaryDto>> GetProfitAsync(string tenantId, int year, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        var fromDate = new DateTime(year, 1, 1);
        var toDate = new DateTime(year, 12, 31);

        // 봉합 (2026-06-23, 6차 전수조사 C3, 사장님 결재 "vat포함·별도·면세 설정 가능"):
        //   종전엔 매출·매입은 부가세 포함(total+vat)인데 경비만 부가세 제외(amount)로 기준이 비대칭이었고,
        //   미승인(pending)·반려 경비까지 손익에 포함됐다. 사장님 의중대로 손익 부가세 기준을 고객사가 3가지 중 고른다.
        //   - finance.profit_basis 설정(workflow_settings, DDL 무변경):
        //       'vat_included' = 부가세 포함 총액(매출·매입·경비 모두 +vat)
        //       'supply'       = 부가세 별도(공급가 기준, 부가세 제외) — 기본·회계 정석(과세사업자)
        //       'tax_free'     = 면세사업자(부가세 개념 없음 → 금액 그대로, supply 와 식은 같으나 의미가 면세)
        //   - 20261230 결함 83: 경비와 급여는 회계장부에서 읽는다. 장부에는 승인 · 지급한 것만 있고 취소하면 반대 줄이 들어온다.
        var profitBasis = await _db.ExecuteScalarAsync<string>(new CommandDefinition(
            "SELECT setting_value FROM workflow_settings WHERE tenant_id=@TenantId AND setting_key='finance.profit_basis' AND is_active=1",
            new { TenantId = tenantId }, cancellationToken: ct));

        // 부가세 포함만 +vat, '별도'·'면세'는 공급가(부가세 미가산). 미설정/알수없음 → 기본 공급가(supply).
        var vatIncluded = string.Equals(profitBasis, "vat_included", StringComparison.OrdinalIgnoreCase);
        var salesAmt = vatIncluded ? "total_amount + vat_amount" : "total_amount";
        var purchaseAmt = vatIncluded ? "total_amount + vat_amount" : "total_amount";
        var salesReturnAmt = vatIncluded ? "sri.supply_amount + sri.vat_amount" : "sri.supply_amount";
        var purchaseReturnAmt = vatIncluded ? "rti.supply_amount + rti.vat_amount" : "rti.supply_amount";

        // 급여 = 급여 + 퇴직급여. 경비 = 그 둘을 뺀 80000번대 비용 계정. 상품매입 · 재고 감모손실은 「매입」과 겹쳐 넣지 않는다.
        //   「부가세 포함」이면 경비 분개가 부가세대급금으로 나눠 적은 세금도 경비에 넣는다(접대비는 장부가 이미 합쳐 적는다).
        const string payrollAccounts = ProfitPayrollAccounts;
        const string expenseVatLine = $"jl.account_code = '{AutoJournalHelper.VatReceivable}' AND je.source_type = 'expense'";
        var ledgerAccounts = vatIncluded
            ? $"(jl.account_code LIKE '8____' OR jl.account_code = '{AutoJournalHelper.VatReceivable}')"
            : "jl.account_code LIKE '8____'";
        var expenseVatInCost = vatIncluded ? $" OR ({expenseVatLine})" : "";

        // 1회 쿼리로 12개월 매출·매입·경비 집계
        var sql = $$"""
            SELECT
              m.mon AS YearMonth,
              CONCAT(CAST(m.mon % 100 AS CHAR), '월') AS YearMonthLabel,
              COALESCE(s.amt, 0) AS SalesAmount,
              COALESCE(p.amt, 0) AS PurchaseAmount,
              COALESCE(e.amt, 0) AS ExpenseAmount,
              COALESCE(e.payroll, 0) AS PayrollAmount,
              COALESCE(s.amt, 0) - COALESCE(p.amt, 0) AS GrossProfit,
              COALESCE(s.amt, 0) - COALESCE(p.amt, 0) - COALESCE(e.amt, 0) - COALESCE(e.payroll, 0) AS NetProfit,
              CASE WHEN COALESCE(s.amt, 0) > 0
                THEN ROUND((COALESCE(s.amt, 0) - COALESCE(p.amt, 0) - COALESCE(e.amt, 0) - COALESCE(e.payroll, 0)) / COALESCE(s.amt, 0) * 100, 1)
                ELSE 0 END AS ProfitRate
            FROM (
              SELECT @y*100+1 AS mon UNION SELECT @y*100+2 UNION SELECT @y*100+3 UNION SELECT @y*100+4
              UNION SELECT @y*100+5 UNION SELECT @y*100+6 UNION SELECT @y*100+7 UNION SELECT @y*100+8
              UNION SELECT @y*100+9 UNION SELECT @y*100+10 UNION SELECT @y*100+11 UNION SELECT @y*100+12
            ) m
            LEFT JOIN (
              SELECT ym, SUM(amt) AS amt FROM (
                SELECT YEAR(delivery_date)*100+MONTH(delivery_date) AS ym, SUM({{salesAmt}}) AS amt
                FROM sales_deliveries WHERE tenant_id=@TenantId AND status IN ('confirmed','invoiced') AND is_deleted=0
                  AND delivery_date BETWEEN @From AND @To GROUP BY ym
                UNION ALL
                SELECT YEAR(sr.return_date)*100+MONTH(sr.return_date) AS ym, -SUM({{salesReturnAmt}}) AS amt
                FROM sales_returns sr
                JOIN sales_return_items sri ON sri.return_id=sr.return_id AND sri.tenant_id=sr.tenant_id
                WHERE sr.tenant_id=@TenantId AND sr.is_deleted=0 AND sr.status='confirmed'
                  AND sr.return_date BETWEEN @From AND @To GROUP BY ym
              ) sa GROUP BY ym
            ) s ON s.ym = m.mon
            LEFT JOIN (
              SELECT ym, SUM(amt) AS amt FROM (
                SELECT YEAR(receipt_date)*100+MONTH(receipt_date) AS ym, SUM({{purchaseAmt}}) AS amt
                FROM purchase_receipts WHERE tenant_id=@TenantId AND status='confirmed'
                  AND receipt_date BETWEEN @From AND @To GROUP BY ym
                UNION ALL
                SELECT YEAR(rt.return_date)*100+MONTH(rt.return_date) AS ym, -SUM({{purchaseReturnAmt}}) AS amt
                FROM purchase_returns rt
                LEFT JOIN purchase_return_items rti ON rti.return_id=rt.return_id AND rti.tenant_id=rt.tenant_id
                WHERE rt.tenant_id=@TenantId AND rt.is_deleted=0 AND rt.status='confirmed'
                  AND rt.return_date BETWEEN @From AND @To GROUP BY ym
              ) pu GROUP BY ym
            ) p ON p.ym = m.mon
            LEFT JOIN (
              SELECT YEAR(je.entry_date)*100+MONTH(je.entry_date) AS ym,
                     SUM(CASE WHEN jl.account_code IN ({{payrollAccounts}}) THEN jl.debit_amount - jl.credit_amount ELSE 0 END) AS payroll,
                     SUM(CASE WHEN jl.account_code IN ({{payrollAccounts}}) THEN 0 ELSE jl.debit_amount - jl.credit_amount END) AS amt
              FROM journal_lines jl
              JOIN journal_entries je ON je.entry_id=jl.entry_id AND je.tenant_id=jl.tenant_id
              LEFT JOIN accounts a ON a.tenant_id=jl.tenant_id AND a.account_code=jl.account_code
              WHERE jl.tenant_id=@TenantId AND je.entry_date BETWEEN @From AND @To AND {{ledgerAccounts}}
                AND (jl.account_code IN ({{payrollAccounts}}) OR {{ProfitExpenseSql("jl.account_code", "a.account_type")}}{{expenseVatInCost}})
              GROUP BY ym
            ) e ON e.ym = m.mon
            ORDER BY m.mon
            """;

        var rows = await _db.QueryAsync<ProfitSummaryDto>(new CommandDefinition(
            sql,
            new { TenantId = tenantId, From = fromDate, To = toDate, y = year },
            cancellationToken: ct));

        return rows.ToList();
    }

    /// <summary>
    /// 그해에 승인하거나 지급했는데 장부에 없어 손익에서 빠진 경비 · 급여 · 초과근무 · 퇴직금의 건수(20261230 결함 83).
    /// 회계장부 화면의 안내와 같은 셈이다(<see cref="CountUnpostedAsync"/>). 손익에 안 쓰는 수금 · 지급은 뺀다.
    /// </summary>
    public async Task<UnpostedSummaryDto> GetProfitUnpostedAsync(string tenantId, int year, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        var n = await CountUnpostedAsync(tenantId, new DateTime(year, 1, 1), new DateTime(year, 12, 31), ct);
        var (count, sources) = Describe(("경비", n.Expense), ("급여", n.Payroll), ("초과근무", n.Overtime), ("퇴직금", n.Severance));
        // 옮겨 온 경비는 장부에 옛 네 자리 계정으로 적혀 80000번대로 읽는 손익에 안 들어간다. 건수에 더하지 않고 있다는 것만 알린다.
        var migrated = await _db.ExecuteScalarAsync<bool>(new CommandDefinition(
            """
            SELECT EXISTS (SELECT 1 FROM expenses
                            WHERE tenant_id = @T AND source_type = 'migration' AND is_active = 1 AND approval_status = 'approved'
                              AND expense_date BETWEEN @From AND @To)
            """, new { T = tenantId, From = new DateTime(year, 1, 1), To = new DateTime(year, 12, 31) }, cancellationToken: ct));
        return new UnpostedSummaryDto { Count = count, Sources = sources, HasMigratedExpense = migrated };
    }

    // ═══════════════════════════════════════
    // 정합성 자동 검증
    // ═══════════════════════════════════════

    // 20261229 결함 17 — 승인됐는데 회계장부에 없는 경비(두 표 모두). 이관해 온 경비와 0원은 뺀다.
    private const string UnpostedExpenseSql = """
        SELECT s.* FROM (
            SELECT e.expense_id AS ExpenseId, e.expense_date AS ExpenseDate, e.employee_id AS EmployeeId,
                   e.category AS Category, e.description AS Description, e.amount + e.vat_amount AS Amount
              FROM expenses e
             WHERE e.tenant_id = @T AND e.is_active = 1 AND e.approval_status = 'approved'
               AND COALESCE(e.source_type, '') = '' AND e.amount + e.vat_amount <> 0
            UNION ALL
            SELECT r.request_id, r.request_date, r.employee_id, r.category, r.description, r.amount
              FROM hr_expense_requests r
             WHERE r.tenant_id = @T AND r.status = 'approved' AND r.amount <> 0
        ) s
        WHERE NOT EXISTS (SELECT 1 FROM journal_entries j
                           WHERE j.tenant_id = @T AND j.source_type = 'expense' AND j.source_id = s.ExpenseId)
        """;

    // 결재가 반려됐는데 이미 지급한 급여. 금액은 싣지 않는다(회계 권한과 급여 권한은 다르다).
    private const string PaidRejectedPayslipSql = """
        SELECT p.pay_year AS PayYear, p.pay_month AS PayMonth, p.employee_id AS EmployeeId
          FROM payroll_slips p
          JOIN approval_documents ad ON ad.tenant_id = p.tenant_id AND ad.doc_type = 'payslip' AND ad.ref_id = p.slip_id
         WHERE p.tenant_id = @T AND p.status = 'paid' AND ad.status = 'rejected'
        """;

    /// <summary>
    /// 결재는 끝났는데 업무에 안 이어진 옛 자료(20261229 결함 17). 읽기만 한다.
    /// </summary>
    public async Task<ApprovalGapReport> GetApprovalGapsAsync(string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        var expenses = await _db.QueryAsync<ApprovalGapExpense>(new CommandDefinition(
            $"""
            SELECT x.ExpenseId, x.ExpenseDate, COALESCE(emp.emp_name, '') AS EmployeeName, x.Category, x.Description, x.Amount
              FROM ({UnpostedExpenseSql}) x
              LEFT JOIN employees emp ON emp.employee_id = x.EmployeeId AND emp.tenant_id = @T
             ORDER BY x.ExpenseDate DESC
            """, new { T = tenantId }, cancellationToken: ct));
        var payslips = await _db.QueryAsync<ApprovalGapPayslip>(new CommandDefinition(
            $"""
            SELECT x.PayYear, x.PayMonth, COALESCE(emp.emp_name, '') AS EmployeeName
              FROM ({PaidRejectedPayslipSql}) x
              LEFT JOIN employees emp ON emp.employee_id = x.EmployeeId AND emp.tenant_id = @T
             ORDER BY x.PayYear DESC, x.PayMonth DESC
            """, new { T = tenantId }, cancellationToken: ct));
        return new ApprovalGapReport { Expenses = expenses.ToList(), Payslips = payslips.ToList() };
    }

    /// <summary>
    /// 이미 승인됐는데 장부에 없는 경비 한 건을 사람이 눌러 회계장부에 적는다(20261229 결함 17).
    /// </summary>
    /// <remarks>승인할 때와 같은 월마감 검사 · 같은 분개 함수를 지난다. 경비 자체는 안 바꾼다.</remarks>
    public async Task PostApprovedExpenseAsync(string expenseId, string tenantId, string? actorEmployeeId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        using var tx = _db.BeginTransaction();
        try
        {
            // 경비 줄을 잠그고 시작한다. 두 번 눌러도 뒤의 것은 앞의 것이 끝난 뒤에 본다.
            var source = ExpenseSource.EmployeeRequest;
            var spentOn = await _db.QueryFirstOrDefaultAsync<DateTime?>(new CommandDefinition(
                "SELECT request_date FROM hr_expense_requests WHERE tenant_id = @TenantId AND request_id = @Id AND status = 'approved' FOR UPDATE",
                new { TenantId = tenantId, Id = expenseId }, transaction: tx, cancellationToken: ct));
            if (spentOn is null)
            {
                source = ExpenseSource.Finance;
                spentOn = await _db.QueryFirstOrDefaultAsync<DateTime?>(new CommandDefinition(
                    """
                    SELECT expense_date FROM expenses
                     WHERE tenant_id = @TenantId AND expense_id = @Id AND is_active = 1
                       AND approval_status = 'approved' AND COALESCE(source_type, '') = '' FOR UPDATE
                    """,
                    new { TenantId = tenantId, Id = expenseId }, transaction: tx, cancellationToken: ct));
            }
            if (spentOn is not { } date)
                throw new InvalidOperationException("승인된 경비만 장부에 반영할 수 있습니다.");

            // 이미 승인된 경비라 반려할 수 없다. 승인할 때의 「반려하고 …」 글이 나가지 않게 여기서 먼저 알린다(20261229 결함 50).
            var paid = await _db.QueryFirstAsync<(decimal Amount, decimal Vat)>(new CommandDefinition(
                source == ExpenseSource.Finance
                    ? "SELECT amount, vat_amount FROM expenses WHERE tenant_id = @TenantId AND expense_id = @Id"
                    : "SELECT amount, 0.00 FROM hr_expense_requests WHERE tenant_id = @TenantId AND request_id = @Id",
                new { TenantId = tenantId, Id = expenseId }, transaction: tx, cancellationToken: ct));
            if (ExpenseJournalPoster.InvalidAmountReason(paid.Amount, paid.Vat) is { } invalid)
                throw new InvalidOperationException($"{invalid} 이 경비는 장부에 반영할 수 없습니다. 바른 금액으로 새 경비를 올려 주세요.");

            await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tx, tenantId, date, ct);
            if (!await ExpenseJournalPoster.PostExpenseAsync(_db, tx, tenantId, source, expenseId, actorEmployeeId, ct))
                throw new InvalidOperationException("이미 장부에 있는 경비입니다.");
            tx.Commit();
        }
        catch (Exception)
        {
            try { tx.Rollback(); }
            catch (Exception rbex) { System.Diagnostics.Trace.TraceWarning($"[FinanceService] 경비 장부 반영 롤백 실패: {rbex.Message}"); }
            throw;
        }

        await _audit.LogAsync("post_journal", "expense", expenseId, ct: ct);
    }

    public async Task<DataIntegrityReport> CheckIntegrityAsync(string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        var items = new List<IntegrityItem>();

        // 1. 음수 재고 체크
        var negStock = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM item_stock WHERE tenant_id=@T AND current_qty < 0",
            new { T = tenantId }, cancellationToken: ct));
        items.Add(new IntegrityItem { Category = "재고", CheckName = "음수 재고", Status = negStock == 0 ? "OK" : "FAIL", Detail = negStock > 0 ? $"{negStock}건 음수" : null });

        // 2. 수불 기록은 남았는데 재고 줄이 없는 상품 · 창고 (결함 95)
        //   등록만 하고 들고 난 적이 없는 상품은 재고 줄이 없는 것이 정상이라 세지 않는다.
        //   3번은 재고 줄에서 출발하므로 이 경우를 못 본다 — 여기서 메운다.
        var noStock = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
            """
            SELECT COUNT(*) FROM (
              SELECT l.item_id, l.warehouse_id
              FROM stock_ledger l
              LEFT JOIN item_stock s ON s.tenant_id = l.tenant_id AND s.item_id = l.item_id
                                    AND s.warehouse_id = l.warehouse_id
              WHERE l.tenant_id = @T AND s.stock_id IS NULL
              GROUP BY l.item_id, l.warehouse_id
              HAVING ABS(SUM(l.qty_in) - SUM(l.qty_out)) > 0.01
            ) t
            """,
            new { T = tenantId }, cancellationToken: ct));
        items.Add(new IntegrityItem { Category = "재고", CheckName = "재고 줄이 빠진 상품", Status = noStock == 0 ? "OK" : "FAIL", Detail = noStock > 0 ? $"{noStock}건 누락" : null });

        // 3. item_stock vs stock_ledger 불일치 (직접 쿼리 — collation 안전)
        //
        // 🔴 20260903작18 — <b>창고축 봉합.</b>
        //   사장님 오더: "마스타에서 창고1 = 재고 몆개, 창고2 = 재고 몆개 이렇게 관리하면 되잖아"
        //             → "그럼 수불부와, 마스터 재고가 안맞을 일이 없을거 같은데???"
        //
        //   사장님 말씀이 맞았다. 구조는 이미 창고별이다
        //   (item_stock UNIQUE (tenant_id,item_id,warehouse_id) · stock_ledger.warehouse_id NOT NULL).
        //   틀린 것은 데이터가 아니라 이 검사식이었다 — JOIN 에 warehouse_id 가 없어
        //   <b>창고 1곳의 재고를 원장 전체합과 비교</b>했다.
        //   예) 볼트너트 본창고 14 vs 원장전체 15 · 부창고 1 vs 원장전체 15 ⇒ 멀쩡한데 2건 불일치.
        //   실측(test1234): 거짓 경보 3건 — 창고를 합산하면 전 품목 차이 0 이었다.
        //
        //   ⚠️ GROUP BY 에도 warehouse_id 를 넣어야 창고별로 갈린다. JOIN 만 고치면
        //      같은 품목의 여러 창고 행이 한 줄로 뭉쳐 여전히 틀린다.
        var mismatch = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
            """
            SELECT COUNT(*) FROM (
              SELECT s.item_id, s.warehouse_id, s.current_qty,
                     COALESCE(SUM(l.qty_in)-SUM(l.qty_out),0) AS lq
              FROM item_stock s
              LEFT JOIN stock_ledger l ON l.item_id = s.item_id AND l.tenant_id = s.tenant_id
                                      AND l.warehouse_id = s.warehouse_id
              WHERE s.tenant_id = @T
              GROUP BY s.item_id, s.warehouse_id, s.current_qty
              HAVING ABS(s.current_qty - COALESCE(SUM(l.qty_in)-SUM(l.qty_out),0)) > 0.01
            ) t
            """,
            new { T = tenantId }, cancellationToken: ct));
        items.Add(new IntegrityItem { Category = "재고", CheckName = "재고와 수불 기록 비교", Status = mismatch == 0 ? "OK" : "WARN", Detail = mismatch > 0 ? $"{mismatch}건 불일치" : null });

        // 4. 초과 입고
        var overRecv = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM purchase_order_items WHERE tenant_id=@T AND received_qty > ordered_qty",
            new { T = tenantId }, cancellationToken: ct));
        items.Add(new IntegrityItem { Category = "매입", CheckName = "초과 입고", Status = overRecv == 0 ? "OK" : "FAIL", Detail = overRecv > 0 ? $"{overRecv}건" : null });

        // 5. 초과 납품
        var overDlv = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM sales_order_items WHERE tenant_id=@T AND delivered_qty > ordered_qty",
            new { T = tenantId }, cancellationToken: ct));
        items.Add(new IntegrityItem { Category = "매출", CheckName = "초과 납품", Status = overDlv == 0 ? "OK" : "FAIL", Detail = overDlv > 0 ? $"{overDlv}건" : null });

        // 6. 금액 필드 음수
        var negAmount = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM items WHERE tenant_id=@T AND is_deleted=0 AND (purchase_price < 0 OR sale_price < 0)",
            new { T = tenantId }, cancellationToken: ct));
        items.Add(new IntegrityItem { Category = "마스터", CheckName = "음수 단가", Status = negAmount == 0 ? "OK" : "FAIL", Detail = negAmount > 0 ? $"{negAmount}건" : null });

        // 7. 고아 BOM 자재 (상품 삭제됨)
        var orphanBom = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM bom_items bi LEFT JOIN items i ON i.item_id=bi.material_item_id WHERE bi.tenant_id=@T AND i.item_id IS NULL",
            new { T = tenantId }, cancellationToken: ct));
        items.Add(new IntegrityItem { Category = "BOM", CheckName = "고아 자재 참조", Status = orphanBom == 0 ? "OK" : "WARN", Detail = orphanBom > 0 ? $"{orphanBom}건" : null });

        // 8. 결재 라인 — 사원 참조 무결성
        // 봉합 (2026-06-22, 13차 축7 P2): 종전엔 approval_lines.approver_id 를 조회했으나, DB-29 재설계로
        //   approval_lines 는 이름만 가진 결재선 템플릿 마스터(approver_id·doc_type 컬럼 없음)가 됐다.
        //   실제 결재자 행은 approval_doc_lines 로 분리됐고 거기에 approver_id·is_active 가 있다. 종전 쿼리는
        //   'Unknown column al.approver_id' 런타임 500 → CheckIntegrity 8항목 전체 실패였다(헌법 #13·#36).
        //   결재자 사원 참조 무결성은 실 결재선(approval_doc_lines)을 봐야 의미가 맞다.
        var orphanApprover = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM approval_doc_lines al LEFT JOIN employees e ON e.employee_id=al.approver_id WHERE al.tenant_id=@T AND al.is_active=1 AND e.employee_id IS NULL",
            new { T = tenantId }, cancellationToken: ct));
        items.Add(new IntegrityItem { Category = "결재", CheckName = "결재자 사원 참조", Status = orphanApprover == 0 ? "OK" : "WARN", Detail = orphanApprover > 0 ? $"{orphanApprover}건" : null });

        // ═══════════════════════════════════════════════════════════════════
        // 🔴 20260827작6 — 사슬 정합성 검사 (사장님 지시)
        //
        //   *"ERP의 핵심인 입력과, 입력이 연결된 각 도구의 사슬과 조회의 사슬들의
        //     정합성에 집중해. 데이터가 맞아야 하고, 혹시나 데이터가 틀릴 경우,
        //     빠르게 틀린 데이터를 발견할 수 있어야 해"*
        //
        //   종전 8항목은 **재고·마스터**만 봤다. 회계 장부와 매입↔반품 사슬은
        //   **한 건도 안 봤다**(실측: journal_entries·purchase_returns 참조 0건).
        //   ⇒ 장부가 틀어져도, 사슬이 끊겨도 이 화면은 계속 초록불이었다.
        //
        //   아래는 **틀린 데이터를 빨리 찾는** 검사다. 고치는 건 사람이 한다.
        // ═══════════════════════════════════════════════════════════════════

        // ① 복식부기 검산 — 차변합 = 대변합. 이게 깨지면 장부 전체를 못 믿는다.
        var jeImbalance = await _db.QueryFirstOrDefaultAsync<decimal?>(new CommandDefinition(
            """
            SELECT COALESCE(SUM(debit_amount) - SUM(credit_amount), 0)
              FROM journal_lines WHERE tenant_id = @T
            """, new { T = tenantId }, cancellationToken: ct));
        var imbal = jeImbalance ?? 0m;
        items.Add(new IntegrityItem
        {
            Category = "회계",
            CheckName = "차변합 = 대변합",
            Status = imbal == 0m ? "OK" : "FAIL",
            Detail = imbal == 0m ? null : $"{imbal:N0}원 차이"
        });

        // ② 전표 단위 불균형 — 총합은 맞아도 개별 전표가 틀어질 수 있다.
        //   ①만 있으면 +100/-100 두 전표가 서로 상쇄해 안 보인다.
        var jeBadEntries = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
            """
            SELECT COUNT(*) FROM (
              SELECT entry_id FROM journal_lines WHERE tenant_id = @T
               GROUP BY entry_id
              HAVING SUM(debit_amount) <> SUM(credit_amount)
            ) x
            """, new { T = tenantId }, cancellationToken: ct));
        items.Add(new IntegrityItem
        {
            Category = "회계",
            CheckName = "전표별 차·대 균형",
            Status = jeBadEntries == 0 ? "OK" : "FAIL",
            Detail = jeBadEntries > 0 ? $"{jeBadEntries}건 불균형" : null
        });

        // ③ 계정과목 없는 분개 — FK 가 막아주지만, 마이그로 들어온 건은 뚫릴 수 있다.
        var jeOrphanAcct = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
            """
            SELECT COUNT(*) FROM journal_lines l
             LEFT JOIN accounts a ON a.tenant_id = l.tenant_id AND a.account_code = l.account_code
             WHERE l.tenant_id = @T AND a.account_code IS NULL
            """, new { T = tenantId }, cancellationToken: ct));
        items.Add(new IntegrityItem
        {
            Category = "회계",
            CheckName = "계정과목 참조",
            Status = jeOrphanAcct == 0 ? "OK" : "FAIL",
            Detail = jeOrphanAcct > 0 ? $"{jeOrphanAcct}건 미등록 계정" : null
        });

        // ③-1 20261230 결함 56 (DC-723 회4) — 업체 잔액 저장값이 전표에서 다시 셈한 값과 다른 업체. 화면의 잔액은 전표에서 바로 읽으므로 틀리지 않는다.
        var staleBalance = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
            PartnerMoneyFormula.StoredBalanceMismatchSql, new { TenantId = tenantId }, cancellationToken: ct));
        items.Add(new IntegrityItem
        {
            Category = "회계",
            CheckName = "업체 잔액이 전표와 다름",
            Status = staleBalance == 0 ? "OK" : "WARN",
            Detail = staleBalance > 0 ? $"업체 {staleBalance}곳" : null
        });

        // ③-2 20261230 결함 55 (판정 9) — 반품의 머리 금액이 줄 합과 다름. 장부는 머리를, 받을 돈 · 줄 돈 화면은 줄을 읽어 둘이 갈린다.
        var returnHeads = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
            PartnerMoneyFormula.ReturnHeadMismatchSql, new { TenantId = tenantId }, cancellationToken: ct));
        items.Add(new IntegrityItem
        {
            Category = "회계",
            CheckName = "반품 금액이 줄 합과 다름",
            Status = returnHeads == 0 ? "OK" : "WARN",
            Detail = returnHeads > 0 ? $"반품 {returnHeads}건" : null
        });

        // ④ 확정인데 기표 안 된 전표 — 재고는 움직였는데 장부에 없는 상태.
        //   🔴 이게 "숫자가 안 맞는" 대표 원인이다. 재고와 회계가 갈린다.
        //   20261230 판정 10 — 공급가 · 세금이 모두 0인 반품은 확정이 분개를 안 적으므로 세지 않는다(확정이 분개를 적는 조건과 같은 글).
        var unpostedConfirmed = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
            """
            SELECT
              (SELECT COUNT(*) FROM purchase_receipts pr
                WHERE pr.tenant_id=@T AND pr.status='confirmed'
                  AND NOT EXISTS (SELECT 1 FROM journal_entries j
                                   WHERE j.tenant_id=pr.tenant_id AND j.source_type='purchase'
                                     AND j.source_id=pr.receipt_id))
            + (SELECT COUNT(*) FROM purchase_returns r
                WHERE r.tenant_id=@T AND r.status='confirmed' AND r.is_deleted=0 AND (r.total_amount <> 0 OR r.vat_amount <> 0)
                  AND NOT EXISTS (SELECT 1 FROM journal_entries j
                                   WHERE j.tenant_id=r.tenant_id AND j.source_type='purchase_return'
                                     AND j.source_id=r.return_id))
            + (SELECT COUNT(*) FROM sales_returns sr
                WHERE sr.tenant_id=@T AND sr.status='confirmed' AND sr.is_deleted=0 AND (sr.total_amount <> 0 OR sr.vat_amount <> 0)
                  AND NOT EXISTS (SELECT 1 FROM journal_entries j
                                   WHERE j.tenant_id=sr.tenant_id AND j.source_type='sales_return'
                                     AND j.source_id=sr.return_id))
            """, new { T = tenantId }, cancellationToken: ct));
        items.Add(new IntegrityItem
        {
            Category = "회계",
            CheckName = "확정전표 기표 누락",
            Status = unpostedConfirmed == 0 ? "OK" : "FAIL",
            Detail = unpostedConfirmed > 0 ? $"{unpostedConfirmed}건 미기표" : null
        });

        // ⑤ 원 매입이 사라진 반품 — 사슬이 끊긴 상태.
        //   반품은 있는데 그 매입전표가 없으면 「반품전표」 대조가 불가능하다.
        var orphanReturn = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
            """
            SELECT COUNT(*) FROM purchase_returns r
             WHERE r.tenant_id=@T AND r.is_deleted=0
               AND r.receipt_id IS NOT NULL AND r.receipt_id <> ''
               AND NOT EXISTS (SELECT 1 FROM purchase_receipts pr
                                WHERE pr.tenant_id=r.tenant_id AND pr.receipt_id=r.receipt_id)
            """, new { T = tenantId }, cancellationToken: ct));
        items.Add(new IntegrityItem
        {
            Category = "매입",
            CheckName = "반품↔매입 사슬",
            Status = orphanReturn == 0 ? "OK" : "FAIL",
            Detail = orphanReturn > 0 ? $"{orphanReturn}건 원전표 없음" : null
        });

        // ⑥ 원 발주가 사라진 매입 — 같은 축(발주↔매입 대조).
        var orphanReceipt = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
            """
            SELECT COUNT(*) FROM purchase_receipts pr
             WHERE pr.tenant_id=@T
               AND pr.po_id IS NOT NULL AND pr.po_id <> ''
               AND NOT EXISTS (SELECT 1 FROM purchase_orders po
                                WHERE po.tenant_id=pr.tenant_id AND po.po_id=pr.po_id)
            """, new { T = tenantId }, cancellationToken: ct));
        items.Add(new IntegrityItem
        {
            Category = "매입",
            CheckName = "매입↔발주 사슬",
            Status = orphanReceipt == 0 ? "OK" : "FAIL",
            Detail = orphanReceipt > 0 ? $"{orphanReceipt}건 원전표 없음" : null
        });

        // ⑦ 반품 수량이 매입 수량을 넘는 건 — 100개 받아 120개 반품은 있을 수 없다.
        //   🔴 넘으면 재고가 음수로 가거나 매입액이 마이너스가 된다.
        var overReturn = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
            """
            SELECT COUNT(*) FROM (
              SELECT r.receipt_id, ri.item_id,
                     SUM(ri.qty) AS ret_qty,
                     (SELECT COALESCE(SUM(pi.qty),0) FROM purchase_receipt_items pi
                       WHERE pi.receipt_id=r.receipt_id AND pi.item_id=ri.item_id) AS buy_qty
                FROM purchase_returns r
                JOIN purchase_return_items ri ON ri.return_id=r.return_id
               WHERE r.tenant_id=@T AND r.is_deleted=0 AND r.status<>'canceled'
                 AND r.receipt_id IS NOT NULL AND r.receipt_id <> ''
               GROUP BY r.receipt_id, ri.item_id
              HAVING ret_qty > buy_qty
            ) x
            """, new { T = tenantId }, cancellationToken: ct));
        items.Add(new IntegrityItem
        {
            Category = "매입",
            CheckName = "반품수량 ≤ 매입수량",
            Status = overReturn == 0 ? "OK" : "FAIL",
            Detail = overReturn > 0 ? $"{overReturn}건 초과반품" : null
        });

        // 20261229 결함 17 — 결재와 업무가 안 이어진 옛 자료. 자동으로 고치지 않고 보이게만 한다(목록은 화면 아래).
        var unposted = await _db.ExecuteScalarAsync<int>(new CommandDefinition(
            $"SELECT COUNT(*) FROM ({UnpostedExpenseSql}) x", new { T = tenantId }, cancellationToken: ct));
        var paidRejected = await _db.ExecuteScalarAsync<int>(new CommandDefinition(
            $"SELECT COUNT(*) FROM ({PaidRejectedPayslipSql}) x", new { T = tenantId }, cancellationToken: ct));
        items.Add(new IntegrityItem
        {
            Category = "결재",
            CheckName = "승인된 경비의 회계장부 기록",
            Status = unposted == 0 ? "OK" : "WARN",
            Detail = unposted > 0 ? $"{unposted}건이 장부에 없음 — 아래에서 반영할 수 있습니다" : null
        });
        items.Add(new IntegrityItem
        {
            Category = "결재",
            CheckName = "반려된 급여명세서의 지급",
            Status = paidRejected == 0 ? "OK" : "WARN",
            Detail = paidRejected > 0 ? $"{paidRejected}건이 반려됐는데 지급완료" : null
        });

        // 20261229 결함 48 — 출납장에 먼저 적고 수금 · 지급을 나중에 넣은 것은 등록할 때 못 잡는다. 여기서 알려만 준다.
        //   [다른 돈]이라고 답했거나 이미 이은 줄(ref_doc_type 이 찬 줄)과 장부에 없는 옛 줄은 세지 않는다.
        var sameMoneyTwice = await _db.ExecuteScalarAsync<int>(new CommandDefinition(
            $"""
            SELECT COUNT(*) FROM (
              SELECT DISTINCT c.cashbook_id
                FROM cashbook c
                JOIN journal_entries ce ON ce.tenant_id = c.tenant_id AND ce.source_type = 'cashbook' AND ce.source_id = c.cashbook_id
                JOIN journal_lines cl ON cl.tenant_id = ce.tenant_id AND cl.entry_id = ce.entry_id
                JOIN journal_entries e ON e.tenant_id = c.tenant_id AND e.entry_date = ce.entry_date
                JOIN journal_lines l ON l.tenant_id = e.tenant_id AND l.entry_id = e.entry_id
                                    AND l.debit_amount = cl.debit_amount AND l.credit_amount = cl.credit_amount
                                    AND (l.account_code = cl.account_code
                                         OR (c.tx_type = 'expense' AND c.payment_method = 'card' AND {CardPaymentMoneySql}))
               WHERE c.tenant_id = @T AND c.is_active = 1 AND COALESCE(c.ref_doc_type, '') IN ('', '{CheckedNewMoney}')
                 AND cl.account_code IN ('{AutoJournalHelper.Cash}', '{AutoJournalHelper.BankDeposit}', '{AutoJournalHelper.AccountsPayableOther}')
                 AND ((c.tx_type = 'income' AND cl.debit_amount > 0) OR (c.tx_type = 'expense' AND cl.credit_amount > 0))
                 AND {OpenAutoMoneySql}
            ) t
            """, new { T = tenantId }, cancellationToken: ct));
        items.Add(new IntegrityItem
        {
            Category = "회계",
            CheckName = "현금출납장에 두 번 적힌 돈",
            Status = sameMoneyTwice == 0 ? "OK" : "WARN",
            Detail = sameMoneyTwice > 0 ? $"{sameMoneyTwice}건이 같은 날 같은 금액으로 수금 · 지급 · 경비 · 급여에도 있음 — 같은 돈이면 출납장 줄을 지워 주세요" : null
        });

        // 20261231 결함 48-나 — 이어 둔 문서가 장부에 없으면(승인 전 · 반려 · 삭제) 이 줄의 돈도 장부에 없다. 알려만 준다.
        //   갚은 직원 경비는 경비의 분개로 견준다.
        var linkedMissing = await _db.ExecuteScalarAsync<int>(new CommandDefinition(
            $"""
            SELECT COUNT(*) FROM (
              SELECT tenant_id, ref_doc_id, CASE WHEN ref_doc_type = '{ExpenseRepaid}' THEN 'expense' ELSE ref_doc_type END AS doc_type
                FROM cashbook WHERE tenant_id = @T AND is_active = 1 AND ref_doc_id IS NOT NULL) c
             WHERE c.doc_type IN ('collection', 'payment', 'expense', 'payroll', 'severance', 'cashbook')
               AND (NOT EXISTS (SELECT 1 FROM journal_entries e
                                 WHERE e.tenant_id = c.tenant_id AND e.source_type = c.doc_type AND e.source_id = c.ref_doc_id)
                    OR EXISTS (SELECT 1 FROM journal_entries x
                                WHERE x.tenant_id = c.tenant_id AND x.source_type = CONCAT(c.doc_type, '_cancel') AND x.source_id = c.ref_doc_id))
            """, new { T = tenantId }, cancellationToken: ct));
        items.Add(new IntegrityItem
        {
            Category = "회계",
            CheckName = "현금출납장에 이어 둔 돈의 회계장부 기록",
            Status = linkedMissing == 0 ? "OK" : "WARN",
            Detail = linkedMissing > 0 ? $"{linkedMissing}건은 이어 둔 경비 · 수금 등이 아직 승인되지 않았거나 지워져 장부에 없음 — 반려했거나 지웠으면 출납장 줄을 지우고 다시 적어 주세요" : null
        });

        // 20261231 — 비용을 먼저 적고 경비를 나중에 승인한 것은 등록할 때 못 묻는다. 여기서 알려만 준다. [새로 쓴 돈]이라고 답한 줄은 뺀다.
        var costTwice = await _db.ExecuteScalarAsync<int>(new CommandDefinition(
            $"""
            SELECT COUNT(DISTINCT u.ExpenseId)
              FROM ({UnpaidExpenseSql}) u
              JOIN cashbook c ON c.tenant_id = @TenantId AND c.is_active = 1 AND c.tx_type = 'expense' AND c.expense_amount = u.Amount
                             AND c.payment_method IN ('cash', 'bank_transfer') AND c.ref_doc_id IS NULL
                             AND COALESCE(c.ref_doc_type, '') NOT IN ('{CheckedNewMoney}', '{CheckedBoth}')
                             AND c.tx_date BETWEEN u.ExpenseDate - INTERVAL 60 DAY AND u.ExpenseDate + INTERVAL 60 DAY
              JOIN journal_entries e ON e.tenant_id = c.tenant_id AND e.source_type = 'cashbook' AND e.source_id = c.cashbook_id
              JOIN journal_lines l ON l.tenant_id = e.tenant_id AND l.entry_id = e.entry_id AND l.debit_amount > 0
              JOIN accounts a ON a.tenant_id = l.tenant_id AND a.account_code = l.account_code AND {ProfitExpenseSql("a.account_code", "a.account_type")}
             WHERE u.Pending = 0
            """, new { TenantId = tenantId }, cancellationToken: ct));
        items.Add(new IntegrityItem
        {
            Category = "회계",
            CheckName = "비용으로 두 번 적힌 듯한 직원 경비",
            Status = costTwice == 0 ? "OK" : "WARN",
            Detail = costTwice > 0 ? $"아직 안 갚은 경비 {costTwice}건과 같은 금액이 현금출납장에 비용으로 적혀 있음 — 같은 돈이면 출납장 줄을 지우고 「직원에게 갚은 경비」로 다시 적어 주세요" : null
        });

        // 비용이 두 번 적히면 그만큼의 미지급금이 반드시 남는다. 어떤 길로 틀렸든 오래 남은 경비로 드러난다.
        //   옛 출납장 줄에는 갚은 표시가 없다. 출납장 분개가 처음 만들어진 날(이 판을 쓰기 시작한 날)까지의 경비는 따로 세어 알려만 준다.
        var (oldCount, oldSum, beforeCount) = await _db.QuerySingleAsync<(int Count, decimal Sum, int Before)>(new CommandDefinition(
            $"""
            SELECT COUNT(CASE WHEN u.ExpenseDate > s.Started THEN 1 END),
                   COALESCE(SUM(CASE WHEN u.ExpenseDate > s.Started THEN u.Amount END), 0),
                   COUNT(CASE WHEN u.ExpenseDate > s.Started THEN NULL ELSE 1 END)
              FROM ({UnpaidExpenseSql}) u
              CROSS JOIN (SELECT DATE(MIN(created_at)) AS Started FROM journal_entries WHERE tenant_id = @TenantId AND source_type = 'cashbook') s
             WHERE u.Pending = 0 AND u.ExpenseDate < CURDATE() - INTERVAL 60 DAY
            """, new { TenantId = tenantId }, cancellationToken: ct));
        var oldNotes = new List<string>();
        if (oldCount > 0) oldNotes.Add($"{oldCount}건 · {oldSum:N0}원 — 이미 갚았으면 현금출납장에 「직원에게 갚은 경비」로 적혀 있는지 확인해 주세요");
        if (beforeCount > 0) oldNotes.Add($"이 판을 쓰기 전의 경비 {beforeCount}건은 갚은 표시가 없어 확인할 수 없습니다. 이미 갚았으면 다시 적지 마세요.");
        items.Add(new IntegrityItem
        {
            Category = "회계",
            CheckName = "60일 넘게 안 갚은 직원 경비",
            Status = oldCount == 0 ? "OK" : "WARN",
            Detail = oldNotes.Count > 0 ? string.Join(" / ", oldNotes) : null
        });

        var pass = items.Count(x => x.Status == "OK");
        var fail = items.Count(x => x.Status == "FAIL");

        return new DataIntegrityReport
        {
            CheckedAt = DateTime.Now,
            Items = items,
            TotalChecks = items.Count,
            PassCount = pass,
            FailCount = fail,
            Score = Math.Round((decimal)pass / items.Count * 100, 1)
        };
    }

    // ═══════════════════════════════════════
    // 대시보드 요약
    // ═══════════════════════════════════════

    /// <summary>
    /// 🔴 20260915작1 개정 3판 갈래 R2 (설계 §20 #1·#10) — 미수 스칼라 식(파라미터 <c>@TenantId</c>).
    /// 20261230 결함 55 — 업체별 합(<see cref="PartnerMoneyFormula.ReceivableByPartnerSql"/>)을 다 더한 값과 같다. 확정 판매반품과 전표를 안 고른 수금도 빠진다.
    /// 대시보드 KPI 와 대사표 ⑥(<see cref="MdbReconPosting.ReadBalanceErpAsync"/>)가 <b>이 문자열 하나</b>를 쓴다(복사 식 금지).
    /// </summary>
    public static readonly string ReceivableBalanceSql = PartnerMoneyFormula.ReceivableTotalSql;

    /// <summary>
    /// 🔴 20260915작1 개정 3판 갈래 R2 (설계 §20 #2·#10) — 미지급 스칼라 식(파라미터 <c>@TenantId</c>).
    /// 업체별 합(<see cref="PartnerMoneyFormula.PayableByPartnerSql"/>)을 다 더한 값과 같다(20261230 결함 55).
    /// </summary>
    public static readonly string PayableBalanceSql = PartnerMoneyFormula.PayableTotalSql;

    // ── 대시보드 캐시 (30초 TTL) — DB 부하 90% 감소 ──
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DashboardSummaryDto Data, DateTime ExpiresAt)> _dashCache = new();

    public async Task<DashboardSummaryDto> GetDashboardAsync(string tenantId, CancellationToken ct = default)
    {
        // 캐시 확인 (30초 이내면 DB 조회 생략)
        if (_dashCache.TryGetValue(tenantId, out var cached) && cached.ExpiresAt > DateTime.UtcNow)
            return cached.Data;

        await EnsureOpenAsync(ct);
        var today = DateTime.Today;
        var monthStart = new DateTime(today.Year, today.Month, 1);
        var yearStart = new DateTime(today.Year, 1, 1);
        var p = new { TenantId = tenantId, Today = today, MonthStart = monthStart, YearStart = yearStart };

        // ── 7개 KPI를 UNION ALL 단일 쿼리로 통합 (네트워크 왕복 1회) ──
        // 주의: MySqlConnection은 thread-safe 아니므로 Task.WhenAll 병렬 금지 ("conn in use" 에러)
        // 대신 모든 KPI를 한 번의 쿼리에 합쳐서 성능 확보
        // 🔴 20260915작1 갈래 E (설계 §17 · R-A2 (나)) — 미수·미지급에 「이전 프로그램 최종잔액」(partner_legacy_balances)을 한 번 더한다.
        //   F3 는 이관한 명세서·수금·지급 이력을 이미 품은 최종값 → 이월잔액 행이 있는 회사는 source_type='migration' 행을 뺀다(두 번 세지 않음).
        //   부호: + 는 미수 칸 · − 는 미지급 칸(병렬이슈40 PM 결정). 사람이 입력한 명세서·수금·지급·반품은 그대로 쌓인다.
        //   이월잔액 행이 없는 회사(이관 안 함 · DOCF5 없음)는 종전 식과 결과가 같다.
        var kpiSql = $$"""
            -- 결함 76 — 판매도 매입과 같이 확정 반품을 뺀다. 조건은 판매 순위 · 통계와 같은 상수다.
            SELECT 'today_sales' AS k,
              COALESCE((SELECT SUM(sd.total_amount + sd.vat_amount) FROM sales_deliveries sd
                WHERE sd.tenant_id=@TenantId AND {{ReportService.SalesConfirmed}} AND sd.delivery_date=@Today), 0)
              - COALESCE((SELECT SUM(sri.supply_amount + sri.vat_amount) FROM sales_returns sr
                LEFT JOIN sales_return_items sri ON sri.return_id=sr.return_id AND sri.tenant_id=sr.tenant_id
                WHERE sr.tenant_id=@TenantId AND {{ReportService.SalesReturnConfirmed}} AND sr.return_date=@Today), 0) AS v
            UNION ALL
            SELECT 'month_sales',
              COALESCE((SELECT SUM(sd.total_amount + sd.vat_amount) FROM sales_deliveries sd
                WHERE sd.tenant_id=@TenantId AND {{ReportService.SalesConfirmed}}
                  AND sd.delivery_date>=@MonthStart AND sd.delivery_date<=@Today), 0)
              - COALESCE((SELECT SUM(sri.supply_amount + sri.vat_amount) FROM sales_returns sr
                LEFT JOIN sales_return_items sri ON sri.return_id=sr.return_id AND sri.tenant_id=sr.tenant_id
                WHERE sr.tenant_id=@TenantId AND {{ReportService.SalesReturnConfirmed}}
                  AND sr.return_date>=@MonthStart AND sr.return_date<=@Today), 0)
            UNION ALL
            SELECT 'month_purchase',
              COALESCE((SELECT SUM(total_amount + vat_amount) FROM purchase_receipts WHERE tenant_id=@TenantId AND status='confirmed'
                AND receipt_date>=@MonthStart AND receipt_date<=@Today), 0)
              - COALESCE((SELECT SUM(rti.supply_amount + rti.vat_amount) FROM purchase_returns rt
                LEFT JOIN purchase_return_items rti ON rti.return_id=rt.return_id AND rti.tenant_id=rt.tenant_id
                WHERE rt.tenant_id=@TenantId AND rt.is_deleted=0 AND rt.status='confirmed'
                  AND rt.return_date>=@MonthStart AND rt.return_date<=@Today), 0)
            UNION ALL
            -- 봉합 (2026-06-23, 6차 전수조사 C2): 미수금 수금 차감을 'sales_delivery' 단일로 좁힘.
            --   종전 IN('sales_delivery','sales_order')은 다른 집계(CollectionService:382·SALES-01)와 불일치이고,
            --   collections 에 sales_order 는 들어가지 않아(UI·마이그 전수 0건) 미래 잠복 결함이었다.
            -- 🔴 20260915작1 3판 R2 (설계 §20 #1) — 식은 ReceivableBalanceSql 한 곳(대사표 ⑥ #10 과 같은 문자열).
            SELECT 'receivable',
              {{ReceivableBalanceSql}}
            UNION ALL
            -- 봉합 (2026-06-23, 6차 전수조사 C2 P1): 미지급 지급 차감을 collections → payments 로 정정.
            --   매입 지급은 collections 가 아니라 payments(payment_type='purchase')에 기록된다(GetPayablesAsync:439 정식 기준).
            --   종전엔 collections 의 'purchase_receipt'/'purchase_order' 를 봤는데 거기엔 0건이라 차감이 항상 0 →
            --   미지급이 지급해도 안 줄어 영구 과대 계상됐다(헌법 #20). payments 기준으로 GetPayablesAsync 와 일관화.
            -- 🔴 20260915작1 3판 R2 (설계 §20 #2) — 식은 PayableBalanceSql 한 곳. 이월 지급(payment_type='legacy_balance')은 명세서 쪽에 안 걸리고 R 에서만 1번.
            SELECT 'payable',
              {{PayableBalanceSql}}
            UNION ALL
            SELECT 'low_stock',
              -- 20261230 결함 94 — 창고 줄이 아니라 상품을 센다. 알림과 같은 식(StockQty) · 같은 상품 범위.
              (SELECT COUNT(*) FROM items i LEFT JOIN ({{StockQty.NowByItem}}) q ON q.tenant_id=i.tenant_id AND q.item_id=i.item_id
               WHERE i.tenant_id=@TenantId AND i.is_deleted=0 AND i.is_active=1 AND {{StockQty.IsShort}})
            UNION ALL
            SELECT 'pending_approval',
              (SELECT COUNT(*) FROM approval_documents WHERE tenant_id=@TenantId AND status='pending')
            """;

        var kpiRows = (await _db.QueryAsync<(string k, decimal v)>(
            new CommandDefinition(kpiSql, p, cancellationToken: ct)).ConfigureAwait(false)).ToDictionary(r => r.k, r => r.v);

        var dto = new DashboardSummaryDto
        {
            TodaySales = kpiRows.GetValueOrDefault("today_sales"),
            MonthSales = kpiRows.GetValueOrDefault("month_sales"),
            MonthPurchase = kpiRows.GetValueOrDefault("month_purchase"),
            UnpaidReceivable = kpiRows.GetValueOrDefault("receivable"),
            UnpaidPayable = kpiRows.GetValueOrDefault("payable"),
            LowStockCount = (int)kpiRows.GetValueOrDefault("low_stock"),
            PendingApprovalCount = (int)kpiRows.GetValueOrDefault("pending_approval")
        };

        // ── 월별 매출·매입 추이 (최근 6개월) ──
        var sixMonthsAgo = monthStart.AddMonths(-5);
        dto.MonthlyTrend = (await _db.QueryAsync<MonthlyTrendItem>(new CommandDefinition(
            $"""
            SELECT
              DATE_FORMAT(m.mon_date, '%Y-%m') AS YearMonth,
              CONCAT(MONTH(m.mon_date), '월') AS Label,
              COALESCE(s.amt, 0) AS SalesAmount,
              COALESCE(p.amt, 0) AS PurchaseAmount
            FROM (
              SELECT DATE_ADD(@Start, INTERVAL n MONTH) AS mon_date
              FROM (SELECT 0 AS n UNION SELECT 1 UNION SELECT 2 UNION SELECT 3 UNION SELECT 4 UNION SELECT 5) nums
            ) m
            LEFT JOIN (
              SELECT ym, SUM(amt) AS amt FROM (
                SELECT DATE_FORMAT(sd.delivery_date, '%Y-%m-01') AS ym,
                       SUM(sd.total_amount + sd.vat_amount) AS amt
                FROM sales_deliveries sd
                WHERE sd.tenant_id = @TenantId AND {ReportService.SalesConfirmed}
                  AND sd.delivery_date >= @Start
                GROUP BY ym
                UNION ALL
                SELECT DATE_FORMAT(sr.return_date, '%Y-%m-01') AS ym,
                       -SUM(sri.supply_amount + sri.vat_amount) AS amt
                FROM sales_returns sr
                LEFT JOIN sales_return_items sri ON sri.return_id=sr.return_id AND sri.tenant_id=sr.tenant_id
                WHERE sr.tenant_id = @TenantId AND {ReportService.SalesReturnConfirmed}
                  AND sr.return_date >= @Start
                GROUP BY ym
              ) sa GROUP BY ym
            ) s ON s.ym = DATE_FORMAT(m.mon_date, '%Y-%m-01')
            LEFT JOIN (
              SELECT ym, SUM(amt) AS amt FROM (
                SELECT DATE_FORMAT(receipt_date, '%Y-%m-01') AS ym,
                       SUM(total_amount + vat_amount) AS amt
                FROM purchase_receipts
                WHERE tenant_id = @TenantId AND status = 'confirmed'
                  AND receipt_date >= @Start
                GROUP BY ym
                UNION ALL
                SELECT DATE_FORMAT(rt.return_date, '%Y-%m-01') AS ym,
                       -SUM(rti.supply_amount + rti.vat_amount) AS amt
                FROM purchase_returns rt
                LEFT JOIN purchase_return_items rti ON rti.return_id=rt.return_id AND rti.tenant_id=rt.tenant_id
                WHERE rt.tenant_id = @TenantId AND rt.is_deleted = 0 AND rt.status = 'confirmed'
                  AND rt.return_date >= @Start
                GROUP BY ym
              ) pu GROUP BY ym
            ) p ON p.ym = DATE_FORMAT(m.mon_date, '%Y-%m-01')
            ORDER BY m.mon_date
            """,
            new { TenantId = tenantId, Start = sixMonthsAgo }, cancellationToken: ct)).ConfigureAwait(false)).ToList();

        // ── 거래처 매출 TOP 5 (올해) ──
        dto.TopPartners = (await _db.QueryAsync<PartnerRankItem>(new CommandDefinition(
            $"""
            SELECT p.partner_name AS PartnerName,
                   SUM(t.amt) AS TotalAmount,
                   SUM(t.cnt) AS OrderCount
            FROM (
              SELECT sd.partner_id, SUM(sd.total_amount + sd.vat_amount) AS amt, COUNT(*) AS cnt
              FROM sales_deliveries sd
              WHERE sd.tenant_id = @TenantId AND {ReportService.SalesConfirmed}
                AND sd.delivery_date >= @YearStart
              GROUP BY sd.partner_id
              UNION ALL
              SELECT sr.partner_id, -SUM(sri.supply_amount + sri.vat_amount) AS amt, -COUNT(DISTINCT sr.return_id) AS cnt
              FROM sales_returns sr
              LEFT JOIN sales_return_items sri ON sri.return_id = sr.return_id AND sri.tenant_id = sr.tenant_id
              WHERE sr.tenant_id = @TenantId AND {ReportService.SalesReturnConfirmed}
                AND sr.return_date >= @YearStart
              GROUP BY sr.partner_id
            ) t
            INNER JOIN partners p ON p.partner_id = t.partner_id AND p.tenant_id = @TenantId
            GROUP BY t.partner_id, p.partner_name
            ORDER BY TotalAmount DESC
            LIMIT 5
            """,
            new { TenantId = tenantId, YearStart = yearStart }, cancellationToken: ct)).ConfigureAwait(false)).ToList();

        // ── 최근 거래 5건 (매출 + 매입 통합) ──
        dto.RecentTransactions = (await _db.QueryAsync<RecentTransactionItem>(new CommandDefinition(
            """
            (
              SELECT delivery_date AS TxDate, '판매' AS DocType, delivery_no AS DocNo,
                     (SELECT partner_name FROM partners WHERE partner_id = d.partner_id AND tenant_id = d.tenant_id) AS PartnerName,
                     (total_amount + vat_amount) AS Amount, status AS Status
              FROM sales_deliveries d
              WHERE d.tenant_id = @TenantId AND d.is_deleted = 0
              ORDER BY delivery_date DESC LIMIT 5
            )
            UNION ALL
            (
              SELECT receipt_date AS TxDate, '매입' AS DocType, receipt_no AS DocNo,
                     (SELECT partner_name FROM partners WHERE partner_id = r.partner_id AND tenant_id = r.tenant_id) AS PartnerName,
                     (total_amount + vat_amount) AS Amount, status AS Status
              FROM purchase_receipts r
              WHERE r.tenant_id = @TenantId
              ORDER BY receipt_date DESC LIMIT 5
            )
            ORDER BY TxDate DESC
            LIMIT 5
            """,
            new { TenantId = tenantId }, cancellationToken: ct)).ConfigureAwait(false)).ToList();

        // ── 안전재고 미달 품목 (최대 10건) ──
        dto.LowStockItems = (await _db.QueryAsync<LowStockItem>(new CommandDefinition(
            $"""
            SELECT i.item_name AS ItemName, i.spec AS Spec,
                   COALESCE(q.qty, 0) AS CurrentQty, {StockQty.SafetyValue} AS SafetyStock
            FROM items i
            LEFT JOIN ({StockQty.NowByItem}) q ON q.tenant_id = i.tenant_id AND q.item_id = i.item_id
            WHERE i.tenant_id = @TenantId AND i.is_deleted = 0 AND i.is_active = 1
              AND {StockQty.IsShort}
            ORDER BY (COALESCE(q.qty, 0) - {StockQty.SafetyValue}) ASC, i.item_id
            LIMIT 10
            """,
            new { TenantId = tenantId }, cancellationToken: ct)).ConfigureAwait(false)).ToList();

        // 캐시 저장 (30초 TTL)
        _dashCache[tenantId] = (dto, DateTime.UtcNow.AddSeconds(30));
        return dto;
    }

    // ═══════════════════════════════════════
    // 회계장부 — 합계잔액시산표 (20260827작4)
    // ═══════════════════════════════════════

    /// <summary>
    /// 🔴 20260827작4 — <b>합계잔액시산표.</b> 사장님 오더의 본안이다.
    /// </summary>
    /// <remarks>
    /// <para>
    /// 사장님: <i>"매입매출, 그밖에 모든 돈의 흐름을 한번에, <b>전체 돈 숫자가 모이는 곳</b>"</i>
    /// · <i>"13개의 모든 돈 흐름이 모이는 회계장부가 필요한데, 회계에선 이게 핵심인데, 이 기능이 빠졌네"</i>
    /// </para>
    ///
    /// <para>
    /// 🔴 <b>왜 이게 없었나</b> — 실측 결과 <c>journal_entries</c>/<c>journal_lines</c> 를
    /// <b>읽는 조회 화면이 이 시스템에 0건</b>이었다. 13개 회계 화면이 전부 원본 테이블
    /// (<c>sales_deliveries</c>·<c>purchase_receipts</c>·<c>expenses</c>)을 각자 직독한다.
    /// <b>분개를 쌓기만 하고 여는 문이 없었다.</b> 이 메서드가 그 첫 문이다.
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>읽기 전용이다</b> — 분개 생성은 각 업무(매입확정·판매확정 등)가 한다.
    /// 여기서 <c>journal_lines</c> 를 쓰지 않는다(헌법 #3 INSERT ONLY 원장).
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>기간 필수</b> — 무기한 조회를 허용하면 전표 수만 건에서 화면이 죽는다.
    /// 화면이 기본 당월을 보낸다. 인덱스 <c>idx_je_tenant_date</c> 적중.
    /// </para>
    /// </remarks>
    public async Task<TrialBalanceDto> GetTrialBalanceAsync(
        string tenantId, DateTime? from = null, DateTime? to = null, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);

        // 🔴 문자열 조립을 하지 않는다 — 20260826작2 의 `0AND` 500 사고 자리.
        //   조건은 전부 (@X IS NULL OR ...) 로 고정 SQL 안에 둔다.
        //
        // 🔴 잔액 방향은 계정 성격이 정한다:
        //     자산(asset)·비용(expense)   → 차변 − 대변
        //     부채(liability)·자본(equity)·수익(revenue) → 대변 − 차변
        //   화면이 회계 규칙을 다시 알 필요 없게 **서버가 계산해서** 내려보낸다.
        //
        // ⚠️ INNER JOIN accounts 가 아니라 LEFT JOIN 이다. 계정과목이 지워졌거나
        //   시드에 없는 코드로 기표된 분개가 있어도 **시산표에서 사라지면 안 된다**
        //   (사라지면 차변합≠대변합 이 되어 검산이 거짓으로 깨진다).
        const string sql = """
            SELECT jl.account_code                                   AS AccountCode,
                   COALESCE(a.account_name, CONCAT('(미등록 ', jl.account_code, ')')) AS AccountName,
                   COALESCE(a.account_type, 'unknown')               AS AccountType,
                   COALESCE(SUM(jl.debit_amount), 0)                 AS DebitTotal,
                   COALESCE(SUM(jl.credit_amount), 0)                AS CreditTotal,
                   CASE
                     WHEN COALESCE(a.account_type,'') IN ('asset','expense')
                       THEN COALESCE(SUM(jl.debit_amount),0) - COALESCE(SUM(jl.credit_amount),0)
                     ELSE COALESCE(SUM(jl.credit_amount),0) - COALESCE(SUM(jl.debit_amount),0)
                   END                                               AS Balance
              FROM journal_lines jl
              JOIN journal_entries je
                ON je.entry_id = jl.entry_id AND je.tenant_id = jl.tenant_id
              LEFT JOIN accounts a
                ON a.account_code = jl.account_code AND a.tenant_id = jl.tenant_id
             WHERE jl.tenant_id = @TenantId
               AND (@From IS NULL OR je.entry_date >= @From)
               AND (@To   IS NULL OR je.entry_date <= @To)
             GROUP BY jl.account_code, a.account_name, a.account_type, a.sort_order
             ORDER BY COALESCE(a.sort_order, 999999), jl.account_code
            """;

        var rows = (await _db.QueryAsync<TrialBalanceRowDto>(new CommandDefinition(
            sql,
            new { TenantId = tenantId, From = from?.Date, To = to?.Date },
            cancellationToken: ct))).ToList();

        var dto = new TrialBalanceDto
        {
            Rows = rows,
            TotalDebit = rows.Sum(r => r.DebitTotal),
            TotalCredit = rows.Sum(r => r.CreditTotal)
        };

        // 🔴 검산 — 복식부기는 차변합 = 대변합 이 항상 성립해야 한다.
        //   decimal 이라 == 비교가 안전하다(헌법 #4 — float 였으면 이 비교가 못 미더웠을 자리).
        dto.IsBalanced = dto.TotalDebit == dto.TotalCredit;

        // 장부에 적혔어야 하는데 없는 업무를 화면에 알려준다(20260827 설계 결재서 §4 · 20261230 결함 85).
        await AppendUnpostedNoticeAsync(dto, tenantId, from, to, ct);

        return dto;
    }

    /// <summary>승인하거나 지급했는데 장부에 없는 업무의 건수를 세어 안내문 재료를 채운다.</summary>
    private async Task AppendUnpostedNoticeAsync(
        TrialBalanceDto dto, string tenantId, DateTime? from, DateTime? to, CancellationToken ct)
    {
        // ⚠️ 표가 없는 고객 DB 도 있을 수 있다(마이그 시점 차이) — 실패해도 시산표 본안은 살린다.
        try
        {
            var n = await CountUnpostedAsync(tenantId, from, to, ct);
            (dto.UnpostedCount, dto.UnpostedSources) = Describe(("수금", n.Collection), ("지급", n.Payment),
                ("경비", n.Expense), ("급여", n.Payroll), ("초과근무", n.Overtime), ("퇴직금", n.Severance));
        }
        catch (Exception ex)
        {
            dto.UnpostedCheckFailed = true;   // 화면이 0건과 가려 보인다(20261230 결함 85)
            // 헌법 #15 — 빈 catch 금지. 이 클래스엔 ILogger 주입이 없어(생성자 실측)
            //   같은 파일의 기존 관례대로 stderr 에 남긴다. 안내문은 부가 기능이므로
            //   실패해도 본안(시산표)은 그대로 반환한다.
            Console.Error.WriteLine(
                "[작4] 미기표 안내 집계 실패 — 시산표 본안은 정상 반환한다: "
                + ex.GetType().Name + ": " + ex.Message);
        }
    }

    /// <summary>
    /// 장부에 적었어야 하는데 분개가 없는 업무의 건수. 회계장부 화면과 손익 현황이 이 셈 하나를 쓴다(20261230 결함 83 · 85).
    /// </summary>
    /// <remarks>
    /// 판정은 「행이 있느냐」가 아니라 「분개가 있느냐」다. 대기 · 반려한 것, 지운 것, 이관해 온 것, 0원인 것은 적을 것이 없어 세지 않는다.
    /// 경비는 <see cref="UnpostedExpenseSql"/>(회계 경비 + 직원이 올린 경비)을 그대로 쓴다. 날짜는 장부에 적히는 날이다.
    /// </remarks>
    private Task<UnpostedCounts> CountUnpostedAsync(string tenantId, DateTime? from, DateTime? to, CancellationToken ct)
    {
        static string Missing(string sourceType, string id) =>
            $"NOT EXISTS (SELECT 1 FROM journal_entries j WHERE j.tenant_id = @T AND j.source_type = '{sourceType}' AND j.source_id = {id})";
        static string Within(string date) => $"(@From IS NULL OR {date} >= @From) AND (@To IS NULL OR {date} <= @To)";

        var sql = $"""
            SELECT
              (SELECT COUNT(*) FROM collections c
                WHERE c.tenant_id = @T AND c.is_active = 1 AND COALESCE(c.source_type, '') = '' AND c.amount <> 0
                  AND {Within("c.collection_date")} AND {Missing("collection", "c.collection_id")}) AS Collection,
              (SELECT COUNT(*) FROM payments p
                WHERE p.tenant_id = @T AND p.is_active = 1 AND COALESCE(p.source_type, '') = '' AND p.amount <> 0
                  AND {Within("p.payment_date")} AND {Missing("payment", "p.payment_id")}) AS Payment,
              (SELECT COUNT(*) FROM ({UnpostedExpenseSql}) x WHERE {Within("x.ExpenseDate")}) AS Expense,
              -- 급여는 지급할 때 장부에 적힌다. 작성 · 확정한 명세는 아직 적을 것이 아니다.
              (SELECT COUNT(*) FROM payroll_slips s
                WHERE s.tenant_id = @T AND s.status = 'paid' AND s.total_payment <> 0
                  AND {Within("s.pay_date")} AND {Missing("payroll", "s.slip_id")}) AS Payroll,
              -- 20261230 결함 66 — 금액이 있는 승인 초과근무도 장부에 적는 업무다.
              (SELECT COUNT(*) FROM overtime o
                WHERE o.tenant_id = @T AND o.status = 'approved' AND o.amount > 0
                  AND {Within("o.work_date")} AND {Missing("overtime", "o.overtime_id")}) AS Overtime,
              -- 20261230 결함 65 — 확정한 퇴직금(0원은 적을 것이 없다). 운용기관관리는 장부에 안 적는 것이 맞아 뺀다.
              (SELECT COUNT(*) FROM severance_payments v
                WHERE v.tenant_id = @T AND v.status = 'confirmed' AND v.severance_amount > 0
                  AND v.pay_type NOT IN ({DTOs.Payroll.SeverancePayTypeLabels.FundValuesSql})
                  AND {Within("v.pay_date")} AND {Missing("severance", "v.severance_id")}) AS Severance
            """;
        return _db.QuerySingleAsync<UnpostedCounts>(new CommandDefinition(
            sql, new { T = tenantId, From = from?.Date, To = to?.Date }, cancellationToken: ct));
    }

    private static (int Count, List<string> Sources) Describe(params (string Name, int Count)[] kinds)
        => (kinds.Sum(k => k.Count), kinds.Where(k => k.Count > 0).Select(k => $"{k.Name} {k.Count:N0}건").ToList());

    private sealed class UnpostedCounts
    {
        public int Collection { get; set; }
        public int Payment { get; set; }
        public int Expense { get; set; }
        public int Payroll { get; set; }
        public int Overtime { get; set; }
        public int Severance { get; set; }
    }

    // ═══════════════════════════════════════
    // 계정과목
    // ═══════════════════════════════════════

    public async Task<List<AccountDto>> GetAccountsAsync(string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        return (await _db.QueryAsync<AccountDto>(new CommandDefinition(
            """
            SELECT account_code AS AccountCode, account_name AS AccountName,
                   account_type AS AccountType, parent_code AS ParentCode,
                   is_active AS IsActive, sort_order AS SortOrder
            FROM accounts
            WHERE tenant_id = @TenantId
            ORDER BY sort_order, account_code
            """,
            new { TenantId = tenantId }, cancellationToken: ct))).ToList();
    }

    // 봉합 (2026-06-22, 12차 2단 교차검증 ACCOUNTS-SEED 동반 P1): AutoJournalHelper 가 매출·매입·BOM
    //   회계기표에 직접 참조하는 표준계정. journal_lines.fk_jl_account FK 때문에 이 코드가 삭제/비활성되면
    //   다음 확정이 FK 1452 → 확정 전체 롤백("확정했는데 회계 안 잡힘"=헌법 #20 흐름 끊김). 가입시점 시드
    //   (CompanyBootstrapController)만으론 사후 삭제를 못 막으므로 삭제·비활성 경로에서 차단한다.
    //   20261229 결함 53: 번호 여덟 개를 여기 따로 적어 두어 현금 · 미지급금 · 경비 계정이 빠졌었다.
    //   이제 자동 분개가 쓰는 계정 목록(AutoJournalHelper.AutoPostedAccountCodes · 옛 여덟 개 포함)을 그대로 본다.
    private const string AutoPostedAccountMessage =
        "자동으로 장부를 적을 때 쓰는 계정이라 끄거나 지울 수 없습니다. 이름은 바꿀 수 있습니다.";

    /// <summary>저장된 계정의 번호와 켜짐. 화면이 보낸 번호는 DB 가 같은 것으로 보는 다른 글자일 수 있어 저장된 번호로 견준다.</summary>
    private Task<(string? Code, bool IsActive)> ReadAccountAsync(string tenantId, string accountCode, CancellationToken ct)
        => _db.QueryFirstOrDefaultAsync<(string? Code, bool IsActive)>(new CommandDefinition(
            "SELECT account_code, is_active FROM accounts WHERE tenant_id = @TenantId AND account_code = @AccountCode",
            new { TenantId = tenantId, AccountCode = accountCode }, cancellationToken: ct));

    public async Task<string> CreateAccountAsync(string tenantId, CreateAccountRequest req, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        try
        {
            await _db.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO accounts (account_code, tenant_id, account_name, account_type, parent_code, is_active, sort_order)
                VALUES (@AccountCode, @TenantId, @AccountName, @AccountType, @ParentCode, 1, @SortOrder)
                """,
                new { req.AccountCode, TenantId = tenantId, req.AccountName, req.AccountType, req.ParentCode, req.SortOrder },
                cancellationToken: ct));
        }
        // 20261230 결함 52 — 유일한 칸이 회사 · 계정코드 하나뿐이라 겹침은 늘 계정코드다. 먼저 찾아보지 않고 DB 의 답을 읽어, 동시에 두 번 눌러도 같은 글이 나온다.
        catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
        {
            throw new InvalidOperationException("이미 있는 계정코드입니다.", ex);
        }
        return req.AccountCode;
    }

    public async Task UpdateAccountAsync(string tenantId, string accountCode, UpdateAccountRequest req, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        // 시스템 필수계정 비활성 차단 (12차 봉합) — 비활성 시 회계 화면에서 사라져 운영 혼란(이름·정렬 변경은 허용).
        // 20261229 결함 53 — 막는 것은 켜짐 → 꺼짐뿐이다. 이미 꺼 둔 계정은 꺼진 채로 이름을 바꿀 수 있다.
        if (!req.IsActive)
        {
            var (code, isActive) = await ReadAccountAsync(tenantId, accountCode, ct);
            if (isActive && code is not null && AutoJournalHelper.AutoPostedAccountCodes.Contains(code))
                throw new InvalidOperationException(AutoPostedAccountMessage);
        }

        await _db.ExecuteAsync(new CommandDefinition(
            """
            UPDATE accounts SET account_name = @AccountName, is_active = @IsActive, sort_order = @SortOrder
            WHERE tenant_id = @TenantId AND account_code = @AccountCode
            """,
            new { req.AccountName, req.IsActive, req.SortOrder, TenantId = tenantId, AccountCode = accountCode },
            cancellationToken: ct));
    }

    public async Task DeleteAccountAsync(string tenantId, string accountCode, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        // 시스템 필수계정 삭제 차단 (12차 봉합) — 삭제 시 매출·매입·BOM 확정이 FK 1452 로 끊김(헌법 #20).
        var (code, _) = await ReadAccountAsync(tenantId, accountCode, ct);
        if (code is not null && AutoJournalHelper.AutoPostedAccountCodes.Contains(code))
            throw new InvalidOperationException(AutoPostedAccountMessage);

        // 이미 쓴 계정은 외래키가 막는다. 그 전에 까닭을 알린다.
        if (await _db.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM (SELECT 1 FROM journal_lines WHERE tenant_id = @TenantId AND account_code = @AccountCode LIMIT 1) x",
                new { TenantId = tenantId, AccountCode = accountCode }, cancellationToken: ct)) > 0)
            throw new InvalidOperationException("장부에 적힌 계정이라 지울 수 없습니다. 사용 여부를 꺼 주세요.");

        await _db.ExecuteAsync(new CommandDefinition(
            "DELETE FROM accounts WHERE tenant_id = @TenantId AND account_code = @AccountCode",
            new { TenantId = tenantId, AccountCode = accountCode }, cancellationToken: ct));
    }

    private async Task EnsureOpenAsync(CancellationToken ct)
    {
        if (_db.State == ConnectionState.Open) return;
        if (_db is DbConnection c) { await c.OpenAsync(ct); return; }
        _db.Open();
    }
}
