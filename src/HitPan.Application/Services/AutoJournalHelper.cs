using System.Data;
using Dapper;

namespace HitPan.Application.Services;

/// <summary>
/// 매출·매입 확정 시 회계 전표(journal_entries + journal_lines)를 자동 기표하는 헬퍼.
///
/// 설계 메모:
/// - 현재 DDL에는 chart_of_accounts 마스터가 없으므로 표준 계정 식별자(상수)를 account_id에 직접 삽입한다.
/// - 추후 chart_of_accounts 도입 시 이 상수들을 UUID로 매핑하는 마이그레이션만 수행하면 된다.
/// - 모든 기표는 status='confirmed'로 즉시 반영. 원장(journal_lines)은 INSERT ONLY 원칙 유지.
/// - 차변 합계 = 대변 합계 균형 강제.
/// - VAT가 0인 거래는 부가세 라인 스킵.
/// </summary>
internal static class AutoJournalHelper
{
    // 표준 계정 식별자 (chart_of_accounts 도입 전까지 account_id 자리에 직접 사용)
    // accounts 테이블의 실 account_code는 표준 5자리 한국 계정과목 코드.
    // 과거 "acc-sales-revenue" 같은 긴 심볼릭 문자열은 VARCHAR(10) 컬럼 초과로 INSERT 실패했다.
    public const string SalesRevenue = "40100";         // 상품매출 (대변)
    public const string VatPayable = "25500";           // 부가세예수금 (대변)
    public const string AccountsReceivable = "10800";   // 외상매출금 (차변)

    public const string PurchaseCost = "50100";         // 상품매입 (차변)
    public const string VatReceivable = "17600";        // 부가세대급금 (차변)
    public const string AccountsPayable = "23200";      // 외상매입금 (대변)

    // 🔴 20260827작4 (사장님 오더) — 수금·지급·경비·급여 기표용 계정.
    //   DB-111_chart_of_accounts_expand.sql 로 심는다. 없으면 FK 1452(fk_jl_account).
    //
    //   ⚠️ 현금은 사장님 지시로 **수기 입력**이다("현금은 수기로").
    //     시스템이 시재를 자동으로 굴리지 않는다. 아래 Cash 는 복식부기 차·대 짝을
    //     맞추기 위한 **상대계정 그릇**일 뿐이다.
    public const string Cash = "10100";                 // 현금
    public const string BankDeposit = "10300";          // 보통예금
    public const string AccountsPayableOther = "25300"; // 미지급금
    public const string WithholdingPayable = "25400";   // 예수금 (급여 원천징수)
    public const string SalaryExpense = "80100";        // 급여 (비용)
    public const string MiscExpense = "84100";          // 잡비 — 경비 계정 미지정 시 기본값

    // 경비 분류별 계정 (FinanceService.ResolveExpenseAccount 가 화면 분류를 여기에 매핑한다)
    public const string WelfareExpense = "81100";       // 복리후생비 (식대 등)
    public const string TravelExpense = "81200";        // 여비교통비
    public const string EntertainmentExpense = "81300"; // 접대비
    public const string CommunicationExpense = "81400"; // 통신비
    public const string SuppliesExpense = "82500";      // 소모품비

    // 20261229 D4 공통(결함 47 · 48 · 51) — DB-151_auto_post_accounts.sql 과 CompanyBootstrapProvisioner 가 심는다.
    public const string FinishedGoods = "15000";        // 제품 (완제품 · 반제품의 집 계정)
    public const string TemporaryPaymentAsset = "13400";      // 가지급금 (현금출납장 출금의 상대 계정)
    public const string TemporaryReceiptLiability = "25700";  // 가수금 (현금출납장 입금의 상대 계정)
    public const string InventoryShortageLoss = "95900";      // 재고자산감모손실 (실사에서 모자란 재고)

    // 20261230 결함 65 — DB-153_severance_account.sql 과 CompanyBootstrapProvisioner 가 심는다.
    public const string SeveranceExpense = "80600";     // 퇴직급여 (비용)

    /// <summary>
    /// 자동 분개가 쓰는 계정 전부. 지우거나 끄면 확정이 통째로 실패하므로 계정과목 화면이 이 목록으로 보호한다(결함 53).
    /// 위의 계정 상수를 더하면 여기에도 더한다 — <c>AutoPostAccountSeedGateTests</c> 가 둘을 견준다.
    /// </summary>
    internal static IReadOnlySet<string> AutoPostedAccountCodes { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        SalesRevenue, VatPayable, AccountsReceivable,
        PurchaseCost, VatReceivable, AccountsPayable,
        Cash, BankDeposit, AccountsPayableOther, WithholdingPayable, SalaryExpense, MiscExpense,
        WelfareExpense, TravelExpense, EntertainmentExpense, CommunicationExpense, SuppliesExpense,
        RawMaterials, WorkInProcess,
        FinishedGoods, TemporaryPaymentAsset, TemporaryReceiptLiability, InventoryShortageLoss,
        SeveranceExpense,
    };

    /// <summary>
    /// 매출(거래명세서) 확정 기표.
    /// 차변: 외상매출금 (supply + vat)
    /// 대변: 매출 (supply) + 부가세예수금 (vat)
    /// </summary>
    public static async Task RecordSalesConfirmAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        string documentNo,
        DateTime entryDate,
        string partnerId,
        decimal supplyAmount,
        decimal vatAmount,
        string? employeeId,
        CancellationToken ct)
    {
        // WS-D-2 (2026-05-18) 마이그 분개 중복 방지 가드.
        // 마이그된 거래(source_type='migration')는 DOCF7 분개로 이미 기표됨.
        // 사용자가 재확정 누르면 운영 자동 분개가 중복 INSERT — 차단.
        // 헌법 #3 INSERT ONLY + 사장님 격언 "끝 숫자" 정합.
        if (await IsAlreadyJournaledFromMigrationAsync(conn, tx, tenantId, sourceId, ct).ConfigureAwait(false))
        {
            return;
        }

        var entryId = Guid.NewGuid().ToString();
        var entryNo = $"JE-{entryDate:yyyyMMdd}-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";
        var total = supplyAmount + vatAmount;

        await InsertEntryAsync(conn, tx, entryId, tenantId, entryNo, entryDate,
            "sales", sourceId, employeeId, $"매출 자동기표: {documentNo}", ct);

        // 차변 외상매출금 — total=0이면 스킵 (CHECK chk_jl_debit_or_credit: 0/0 라인 금지).
        if (total != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, AccountsReceivable, "debit",
                total, partnerId, $"매출채권 {documentNo}", ct);
        }

        // 대변 매출
        if (supplyAmount != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, SalesRevenue, "credit",
                supplyAmount, partnerId, $"매출 {documentNo}", ct);
        }

        // 대변 부가세예수금 (VAT 0이면 스킵)
        if (vatAmount != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, VatPayable, "credit",
                vatAmount, partnerId, $"부가세예수금 {documentNo}", ct);
        }
    }

    /// <summary>
    /// 매출(세금계산서) 취소 역분개.
    /// 원분개 반전: 차변 매출+부가세예수금 / 대변 외상매출금
    /// </summary>
    public static async Task RecordSalesCancelAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        string documentNo,
        DateTime entryDate,
        string? partnerId,
        decimal supplyAmount,
        decimal vatAmount,
        string? employeeId,
        CancellationToken ct)
    {
        var entryId = Guid.NewGuid().ToString();
        var entryNo = $"JE-{entryDate:yyyyMMdd}-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";
        var total = supplyAmount + vatAmount;

        await InsertEntryAsync(conn, tx, entryId, tenantId, entryNo, entryDate,
            "sales_cancel", sourceId, employeeId, $"매출취소 역분개: {documentNo}", ct);

        // 차변 매출 역산
        if (supplyAmount != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, SalesRevenue, "debit",
                supplyAmount, partnerId, $"매출취소 {documentNo}", ct);
        }

        // 차변 부가세예수금 역산
        if (vatAmount != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, VatPayable, "debit",
                vatAmount, partnerId, $"부가세예수금취소 {documentNo}", ct);
        }

        // 대변 외상매출금 역산
        if (total != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, AccountsReceivable, "credit",
                total, partnerId, $"매출채권취소 {documentNo}", ct);
        }
    }

    /// <summary>
    /// 매입반품 확정 역분개.
    /// 원분개(매입확정) 반전: 차변 외상매입금(total) / 대변 품목별 집 계정(supply) + 부가세대급금(vat)
    /// 20261229 결함 46: 매입에서 온 반품은 그 매입이 실제로 적은 계정에서만 뺀다(옛 매입은 모두 상품매입에 있다).
    /// </summary>
    public static async Task RecordPurchaseReturnAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        string documentNo,
        DateTime entryDate,
        string? partnerId,
        decimal supplyAmount,
        decimal vatAmount,
        string? employeeId,
        CancellationToken ct)
    {
        var entryId = Guid.NewGuid().ToString();
        var entryNo = $"JE-{entryDate:yyyyMMdd}-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";
        var total = supplyAmount + vatAmount;

        await InsertEntryAsync(conn, tx, entryId, tenantId, entryNo, entryDate,
            "purchase_return", sourceId, employeeId, $"매입반품 역분개: {documentNo}", ct);

        // 차변 외상매입금 역산
        if (total != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, AccountsPayable, "debit",
                total, partnerId, $"매입채무취소 {documentNo}", ct);
        }

        // 대변 매입 역산 — 품목별 집 계정으로 나눠 적는다
        var stockLines = await SplitSupplyByStockAccountAsync(conn, tx, tenantId, PurchaseReturnLinesSql, sourceId, supplyAmount, ct);
        var postedAccounts = await PurchaseDebitAccountsOfReturnAsync(conn, tx, tenantId, sourceId, ct);
        await InsertStockLinesAsync(conn, tx, entryId, tenantId, "credit",
            MoveMissingToPurchaseCost(stockLines, postedAccounts), partnerId, $"매입반품 {documentNo}", ct);

        // 대변 부가세대급금 역산
        if (vatAmount != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, VatReceivable, "credit",
                vatAmount, partnerId, $"부가세대급금취소 {documentNo}", ct);
        }

        await EnsureEntryBalanceAsync(conn, tx, tenantId, entryId, ct);
    }

    /// <summary>
    /// 매출취소(거래명세서) 역분개 — 그 명세서의 <c>sales</c> 분개를 읽어 뒤집는다(20261229 결함 46).
    /// 원분개(매출확정) 반전: 차변 매출(supply) + 부가세예수금(vat) / 대변 외상매출금(total)
    /// 거래처 · 금액 인자는 부르는 모양을 지키려고 남긴 것이고, 적히는 값은 원래 분개의 줄이다(아래 취소 함수 넷도 같다).
    /// </summary>
    public static Task<ReverseResult> RecordSalesDeliveryCancelAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        string documentNo,
        DateTime entryDate,
        string? partnerId,
        decimal supplyAmount,
        decimal vatAmount,
        string? employeeId,
        CancellationToken ct)
        => ReverseEntryAsync(conn, tx, tenantId, new[] { "sales" }, sourceId,
            "sales_delivery_cancel", sourceId, entryDate, documentNo, employeeId, ct);

    /// <summary>
    /// 매입(매입명세서) 확정 기표.
    /// 차변: 품목별 집 계정 (supply) + 부가세대급금 (vat) — 자재는 원재료, 완제품은 제품, 그 밖은 상품매입(20261229 결함 46)
    /// 대변: 외상매입금 (supply + vat)
    /// </summary>
    public static async Task RecordPurchaseConfirmAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        string documentNo,
        DateTime entryDate,
        string partnerId,
        decimal supplyAmount,
        decimal vatAmount,
        string? employeeId,
        CancellationToken ct)
    {
        // WS-D-2 (2026-05-18) 마이그 분개 중복 방지 가드.
        if (await IsAlreadyJournaledFromMigrationAsync(conn, tx, tenantId, sourceId, ct).ConfigureAwait(false))
        {
            return;
        }

        var entryId = Guid.NewGuid().ToString();
        var entryNo = $"JE-{entryDate:yyyyMMdd}-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";
        var total = supplyAmount + vatAmount;

        await InsertEntryAsync(conn, tx, entryId, tenantId, entryNo, entryDate,
            "purchase", sourceId, employeeId, $"매입 자동기표: {documentNo}", ct);

        // 차변 매입 — 품목별 집 계정으로 나눠 적는다
        await InsertStockLinesAsync(conn, tx, entryId, tenantId, "debit",
            await SplitSupplyByStockAccountAsync(conn, tx, tenantId, PurchaseReceiptLinesSql, sourceId, supplyAmount, ct),
            partnerId, $"매입 {documentNo}", ct);

        // 차변 부가세대급금
        if (vatAmount != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, VatReceivable, "debit",
                vatAmount, partnerId, $"부가세대급금 {documentNo}", ct);
        }

        // 대변 외상매입금 — total=0이면 스킵 (CHECK chk_jl_debit_or_credit: 0/0 라인 금지).
        if (total != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, AccountsPayable, "credit",
                total, partnerId, $"매입채무 {documentNo}", ct);
        }

        await EnsureEntryBalanceAsync(conn, tx, tenantId, entryId, ct);
    }

    private const string PurchaseReceiptLinesSql =
        "SELECT item_id AS ItemId, supply_amount AS Supply FROM purchase_receipt_items WHERE tenant_id = @TenantId AND receipt_id = @Id";

    private const string PurchaseReturnLinesSql =
        "SELECT item_id AS ItemId, supply_amount AS Supply FROM purchase_return_items WHERE tenant_id = @TenantId AND return_id = @Id";

    /// <summary>전표 줄의 공급가를 품목의 집 계정별로 모은다(20261229 결함 46). 합은 늘 전표 공급가와 같다.</summary>
    /// <remarks>
    /// 품목 번호가 빈 줄은 상품매입이다. 줄의 합이 전표 공급가와 다르면(줄 없는 옛 전표 · 반올림) 그 차이를 상품매입에 붙인다.
    /// </remarks>
    private static async Task<SortedDictionary<string, decimal>> SplitSupplyByStockAccountAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, string linesSql, string documentId, decimal supplyAmount, CancellationToken ct)
    {
        var lines = (await conn.QueryAsync<(string? ItemId, decimal Supply)>(new CommandDefinition(
            linesSql, new { TenantId = tenantId, Id = documentId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false)).ToList();
        var accountOf = await ResolveStockAccountsAsync(conn, tx, tenantId, lines.Select(l => l.ItemId ?? string.Empty), ct).ConfigureAwait(false);

        var amounts = new SortedDictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            var account = accountOf.GetValueOrDefault(line.ItemId ?? string.Empty, PurchaseCost);
            amounts[account] = amounts.GetValueOrDefault(account) + line.Supply;
        }

        var rest = supplyAmount - lines.Sum(l => l.Supply);
        if (rest != 0m) amounts[PurchaseCost] = amounts.GetValueOrDefault(PurchaseCost) + rest;
        return amounts;
    }

    /// <summary>
    /// 반품이 온 매입의 분개가 차변에 적은 계정들. 매입 없이 적은 반품이면 null, 그 매입에 자동 분개가 없으면 빈 목록이다.
    /// </summary>
    private static async Task<IReadOnlySet<string>?> PurchaseDebitAccountsOfReturnAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, string returnId, CancellationToken ct)
    {
        var receiptId = await conn.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
            "SELECT receipt_id FROM purchase_returns WHERE tenant_id = @TenantId AND return_id = @Id",
            new { TenantId = tenantId, Id = returnId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(receiptId)) return null;

        return (await conn.QueryAsync<string>(new CommandDefinition(
            """
            SELECT DISTINCT l.account_code
              FROM journal_entries e
              JOIN journal_lines l ON l.entry_id = e.entry_id AND l.tenant_id = e.tenant_id
             WHERE e.tenant_id = @TenantId AND e.source_type = 'purchase' AND e.source_id = @Id AND l.debit_amount > 0
            """,
            new { TenantId = tenantId, Id = receiptId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false))
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>원 매입이 적지 않은 계정의 몫은 상품매입에서 뺀다. 옛 매입은 자재도 상품매입에 적혀 있다.</summary>
    private static SortedDictionary<string, decimal> MoveMissingToPurchaseCost(
        SortedDictionary<string, decimal> amounts, IReadOnlySet<string>? postedAccounts)
    {
        if (postedAccounts is null) return amounts;
        var moved = new SortedDictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var (account, amount) in amounts)
        {
            var to = postedAccounts.Contains(account) ? account : PurchaseCost;
            moved[to] = moved.GetValueOrDefault(to) + amount;
        }
        return moved;
    }

    /// <summary>계정별 금액을 한 줄씩 적는다. 표의 CHECK 때문에 0원은 건너뛰고, 음수(할인 줄 등)는 반대쪽에 양수로 적는다.</summary>
    private static async Task InsertStockLinesAsync(
        IDbConnection conn, IDbTransaction tx, string entryId, string tenantId, string side,
        SortedDictionary<string, decimal> amounts, string? partnerId, string memo, CancellationToken ct)
    {
        var otherSide = side == "debit" ? "credit" : "debit";
        foreach (var (account, amount) in amounts)
        {
            if (amount == 0m) continue;
            await InsertLineAsync(conn, tx, entryId, tenantId, account, amount > 0m ? side : otherSide,
                Math.Abs(amount), partnerId, memo, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 매출반품 확정 기표 — 자기 이름표(source_type='sales_return') 로 기록한다. (2026-08-28 작12)
    /// 🔴 종전엔 RecordSalesDeliveryCancelAsync('sales_delivery_cancel') 를 빌려 썼다. 분개 금액은
    /// 맞았으나 장부에서 «반품»과 «명세서 취소»가 같은 키로 섞여 식별이 불가능했고, 그 결과
    /// FinanceService 기표누락 검사가 매출반품을 세지 못했다 (매입은 purchase_return 키로 세고 있었다).
    /// 분개 방향은 종전과 동일: 차변 매출(supply) + 부가세예수금(vat) / 대변 외상매출금(total).
    /// ⚠️ 매입반품(대변 매입채무)과 대칭이지만 계정이 다르다 — 복사하지 말 것.
    /// </summary>
    public static async Task RecordSalesReturnAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        string documentNo,
        DateTime entryDate,
        string? partnerId,
        decimal supplyAmount,
        decimal vatAmount,
        string? employeeId,
        CancellationToken ct)
    {
        var entryId = Guid.NewGuid().ToString();
        var entryNo = $"JE-{entryDate:yyyyMMdd}-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";
        var total = supplyAmount + vatAmount;

        await InsertEntryAsync(conn, tx, entryId, tenantId, entryNo, entryDate,
            "sales_return", sourceId, employeeId, $"매출반품 역분개: {documentNo}", ct);

        // 차변 매출 역산
        if (supplyAmount != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, SalesRevenue, "debit",
                supplyAmount, partnerId, $"매출반품 {documentNo}", ct);
        }

        // 차변 부가세예수금 역산
        if (vatAmount != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, VatPayable, "debit",
                vatAmount, partnerId, $"부가세예수금반품 {documentNo}", ct);
        }

        // 대변 외상매출금 역산
        if (total != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, AccountsReceivable, "credit",
                total, partnerId, $"매출채권반품 {documentNo}", ct);
        }
    }

    /// <summary>
    /// 매출반품 취소(확정 되돌리기) 기표 — 봉합 (2026-06-23, 15차 적대검증 15-P1).
    /// 매출반품 확정은 RecordSalesDeliveryCancelAsync(역분개: 차변 매출+부가세예수금 / 대변 외상매출금)로
    /// 기표된다. 그 반품을 취소하면 역분개를 되돌려 원래 매출 상태로 복원해야 하므로, 정상 매출확정 분개
    /// (차변 외상매출금 / 대변 매출+부가세예수금)를 다시 기록한다.
    /// source_type='sales_return_cancel'(19자≤30) — 확정 분개('sales_delivery_cancel')와 다른 키라
    /// journal UNIQUE (tenant, source_type, source_id) 충돌 없음(12차 회귀 차단). 멱등은 호출측 status 가드.
    /// 20261229 결함 46: 확정 분개의 줄을 읽어 뒤집는다. 옛 반품은 이름표가 'sales_delivery_cancel' 이라 그것도 찾는다.
    /// </summary>
    public static Task<ReverseResult> RecordSalesReturnCancelAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        string documentNo,
        DateTime entryDate,
        string? partnerId,
        decimal supplyAmount,
        decimal vatAmount,
        string? employeeId,
        CancellationToken ct)
        => ReverseEntryAsync(conn, tx, tenantId, new[] { "sales_return", "sales_delivery_cancel" }, sourceId,
            "sales_return_cancel", sourceId, entryDate, documentNo, employeeId, ct);

    /// <summary>
    /// 매입반품 취소(확정 되돌리기) 기표 — 봉합 (2026-06-23, 15차 적대검증 15-P1).
    /// 매입반품 확정은 RecordPurchaseReturnAsync(역분개: 차변 외상매입금 / 대변 매입+부가세대급금)로 기표된다.
    /// 그 반품을 취소하면 정상 매입확정 분개(차변 매입+부가세대급금 / 대변 외상매입금)를 다시 기록해 복원한다.
    /// source_type='purchase_return_cancel'(22자≤30) — 확정 분개('purchase_return')와 다른 키.
    /// 20261229 결함 46: 확정 분개의 줄을 읽어 뒤집으므로, 확정 때 어느 계정에서 뺐든 그 계정으로 돌아간다.
    /// </summary>
    public static Task<ReverseResult> RecordPurchaseReturnCancelAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        string documentNo,
        DateTime entryDate,
        string? partnerId,
        decimal supplyAmount,
        decimal vatAmount,
        string? employeeId,
        CancellationToken ct)
        => ReverseEntryAsync(conn, tx, tenantId, new[] { "purchase_return" }, sourceId,
            "purchase_return_cancel", sourceId, entryDate, documentNo, employeeId, ct);

    public const string RawMaterials = "14600";          // 원재료 (차변/대변)
    public const string WorkInProcess = "16900";          // 재공품 (차변/대변)

    /// <summary>
    /// BOM 생산 기표.
    /// 차변: 재공품(완성품 원가 전입)
    /// 대변: 원재료(자재 원가 출고)
    /// </summary>
    public static async Task RecordBomProductionAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        string documentNo,
        DateTime entryDate,
        decimal totalCost,
        string? employeeId,
        CancellationToken ct)
    {
        var entryId = Guid.NewGuid().ToString();
        var entryNo = $"JE-{entryDate:yyyyMMdd}-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";

        await InsertEntryAsync(conn, tx, entryId, tenantId, entryNo, entryDate,
            "bom_production", sourceId, employeeId, $"BOM생산 원가기표: {documentNo}", ct);

        if (totalCost != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, WorkInProcess, "debit",
                totalCost, null, $"재공품 전입 {documentNo}", ct);
            await InsertLineAsync(conn, tx, entryId, tenantId, RawMaterials, "credit",
                totalCost, null, $"원재료 출고 {documentNo}", ct);
        }
    }

    /// <summary>
    /// BOM 해체 역분개 — RecordBomProductionAsync 의 정확한 Reverse.
    /// 차변: 원재료(자재 원가 복귀)
    /// 대변: 재공품(완성품 원가 역산)
    /// </summary>
    public static async Task RecordBomDisassembleAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        string documentNo,
        DateTime entryDate,
        decimal totalCost,
        string? employeeId,
        CancellationToken ct)
    {
        var entryId = Guid.NewGuid().ToString();
        var entryNo = $"JE-{entryDate:yyyyMMdd}-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";

        await InsertEntryAsync(conn, tx, entryId, tenantId, entryNo, entryDate,
            "bom_disassemble", sourceId, employeeId, $"BOM해체 역분개: {documentNo}", ct);

        if (totalCost != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, RawMaterials, "debit",
                totalCost, null, $"원재료 복귀 {documentNo}", ct);
            await InsertLineAsync(conn, tx, entryId, tenantId, WorkInProcess, "credit",
                totalCost, null, $"재공품 역산 {documentNo}", ct);
        }
    }

    /// <summary>
    /// BOM 생산 기표 — 자재별 금액을 받아 품목의 집 계정으로 적는다(20261229 결함 47).
    /// 차변: 완제품의 집 계정(제품) = 자재 금액 합 / 대변: 자재별 집 계정(자재면 원재료).
    /// </summary>
    public static async Task RecordBomProductionAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        string documentNo,
        DateTime entryDate,
        string productItemId,
        IReadOnlyList<(string ItemId, decimal Amount)> materials,
        string? employeeId,
        CancellationToken ct)
    {
        if (materials.All(m => m.Amount == 0m)) return;   // CHECK chk_jl_debit_or_credit: 0/0 라인 금지

        var entryId = Guid.NewGuid().ToString();
        var entryNo = $"JE-{entryDate:yyyyMMdd}-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";
        var (productAccount, amounts) = await SplitMaterialsByStockAccountAsync(conn, tx, tenantId, productItemId, materials, ct);

        await InsertEntryAsync(conn, tx, entryId, tenantId, entryNo, entryDate,
            "bom_production", sourceId, employeeId, $"BOM생산 원가기표: {documentNo}", ct);

        await InsertStockLinesAsync(conn, tx, entryId, tenantId, "debit",
            new(StringComparer.Ordinal) { [productAccount] = amounts.Values.Sum() }, null, $"제품 입고 {documentNo}", ct);
        await InsertStockLinesAsync(conn, tx, entryId, tenantId, "credit", amounts, null, $"자재 출고 {documentNo}", ct);

        await EnsureEntryBalanceAsync(conn, tx, tenantId, entryId, ct);
    }

    /// <summary>
    /// BOM 해체 기표 — 생산의 반대. 금액은 돌아온 자재 금액의 합이다(20261229 결함 47 · DC-727 짝표 #15).
    /// 차변: 자재별 집 계정 / 대변: 완제품의 집 계정(제품).
    /// </summary>
    /// <remarks>
    /// 옛 생산은 제품이 아니라 재공품에 적혀 있다. 그 BOM 이 재공품에 남긴 돈을 먼저 빼고, 넘는 몫만 제품에서 뺀다.
    /// 어느 생산을 푸는지는 자료로 이어져 있지 않아 분개 설명의 <c>(BOM:번호)</c> 로 찾는다.
    /// 20261231 — 조립 기록이 있는 것을 풀 때는 <paramref name="bomId"/> 를 비워 부른다. 그 조립은 제품에 적혔으므로 옛 재공품을 읽지도 빼지도 않는다.
    /// </remarks>
    public static async Task RecordBomDisassembleAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        string documentNo,
        DateTime entryDate,
        string? bomId,
        string productItemId,
        IReadOnlyList<(string ItemId, decimal Amount)> materials,
        string? employeeId,
        CancellationToken ct)
    {
        if (materials.All(m => m.Amount == 0m)) return;

        var entryId = Guid.NewGuid().ToString();
        var entryNo = $"JE-{entryDate:yyyyMMdd}-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";
        var (productAccount, amounts) = await SplitMaterialsByStockAccountAsync(conn, tx, tenantId, productItemId, materials, ct);
        var total = amounts.Values.Sum();
        var fromOld = bomId is null ? 0m : Math.Min(Math.Max(total, 0m), await OldWorkInProcessAsync(conn, tx, tenantId, bomId, ct));

        await InsertEntryAsync(conn, tx, entryId, tenantId, entryNo, entryDate,
            "bom_disassemble", sourceId, employeeId, $"BOM해체 역분개: {documentNo}", ct);

        await InsertStockLinesAsync(conn, tx, entryId, tenantId, "debit", amounts, null, $"자재 복귀 {documentNo}", ct);
        await InsertStockLinesAsync(conn, tx, entryId, tenantId, "credit",
            new(StringComparer.Ordinal) { [productAccount] = total - fromOld, [WorkInProcess] = fromOld },
            null, $"제품 출고 {documentNo}", ct);

        await EnsureEntryBalanceAsync(conn, tx, tenantId, entryId, ct);
    }

    /// <summary>자재 금액을 집 계정별로 모으고, 완제품의 집 계정을 함께 돌려준다.</summary>
    private static async Task<(string ProductAccount, SortedDictionary<string, decimal> Amounts)> SplitMaterialsByStockAccountAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, string productItemId,
        IReadOnlyList<(string ItemId, decimal Amount)> materials, CancellationToken ct)
    {
        var accountOf = await ResolveStockAccountsAsync(conn, tx, tenantId,
            materials.Select(m => m.ItemId).Append(productItemId), ct).ConfigureAwait(false);

        var amounts = new SortedDictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var (itemId, amount) in materials)
        {
            var account = accountOf.GetValueOrDefault(itemId, PurchaseCost);
            amounts[account] = amounts.GetValueOrDefault(account) + amount;
        }
        return (accountOf.GetValueOrDefault(productItemId, FinishedGoods), amounts);
    }

    /// <summary>옛 생산 분개가 재공품에 남긴 그 BOM 의 돈(차변 − 대변). 없거나 이미 다 빠졌으면 0.</summary>
    /// <remarks>
    /// 이제 재공품에 새로 적는 길이 없어 이 값은 줄기만 한다. 그래서 먼저 그냥 읽고, 남은 것이 있을 때만 잠그고 다시 읽는다 —
    /// 해체 둘이 겹치면 뒤의 것은 거래를 열 때의 옛 값을 볼 수 있어, 그대로 쓰면 같은 돈을 두 번 뺀다.
    /// </remarks>
    private static async Task<decimal> OldWorkInProcessAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, string bomId, CancellationToken ct)
    {
        const string sql = """
            SELECT COALESCE(SUM(l.debit_amount - l.credit_amount), 0)
              FROM journal_entries e
              JOIN journal_lines l ON l.entry_id = e.entry_id AND l.tenant_id = e.tenant_id
             WHERE e.tenant_id = @TenantId AND e.source_type IN ('bom_production', 'bom_disassemble')
               AND LOCATE(@Mark, e.description) > 0 AND l.account_code = @Account
            """;
        Task<decimal> Read(string query) => conn.ExecuteScalarAsync<decimal>(new CommandDefinition(
            query, new { TenantId = tenantId, Mark = $"(BOM:{bomId})", Account = WorkInProcess }, transaction: tx, cancellationToken: ct));

        if (await Read(sql).ConfigureAwait(false) <= 0m) return 0m;
        return Math.Max(0m, await Read(sql + " LOCK IN SHARE MODE").ConfigureAwait(false));
    }

    /// <summary>
    /// WS-D-2 (2026-05-18) 마이그 분개 중복 방지 가드.
    /// 사장님 결재 Q2: 마이그 분개(source_type='migration')는 DOCF7 이관 시 이미 기표됨.
    /// 사용자가 마이그된 거래에 대해 재확정 누를 때 운영 자동 분개 중복 INSERT 차단.
    ///
    /// 검사 기준: 동일 tenant_id에서 sourceId(=delivery_id/po_id 등)가
    /// source_type='migration' journal_entries에 이미 존재하면 true.
    /// </summary>
    private static async Task<bool> IsAlreadyJournaledFromMigrationAsync(
        IDbConnection conn, IDbTransaction tx,
        string tenantId, string sourceId, CancellationToken ct)
    {
        // sourceId가 마이그 entry의 sourceId 패턴(mig-docf7-*)일 가능성과,
        // 마이그된 거래명세서 ID(GUID)일 가능성 둘 다 검사.
        // 1) sales_deliveries / purchase_receipts에서 source_type='migration' 확인.
        var checkSql = """
            SELECT 1 FROM (
              SELECT delivery_id AS id, source_type FROM sales_deliveries
                WHERE tenant_id = @TenantId AND delivery_id = @SourceId
              UNION ALL
              SELECT receipt_id AS id, source_type FROM purchase_receipts
                WHERE tenant_id = @TenantId AND receipt_id = @SourceId
            ) t
            WHERE t.source_type = 'migration'
            LIMIT 1
            """;
        var exists = await conn.ExecuteScalarAsync<int?>(new CommandDefinition(
            checkSql, new { TenantId = tenantId, SourceId = sourceId },
            transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        return exists.HasValue;
    }

    // ══════════════════════════════════════════════════════════════════════
    // 🔴 20260827작4 — 수금·지급·경비·급여 기표 (사장님 오더)
    //   "수금, 지급, 경비, 급여등 모든 돈의 흐름을 회계장부 하나로 모두 모여서 정합하도록"
    //
    //   종전엔 이 넷이 **분개를 한 줄도 안 만들었다.** 화면·저장은 되는데 회계로
    //   넘기는 문이 없었다(전수조사 §1-2). 그래서 시산표에 "수금 N건 미기표" 같은
    //   한시 안내문(FinanceService.AppendUnpostedNoticeAsync)이 붙어 있었다.
    //   이 넷이 붙으면 그 안내문은 건수 0 이 되어 저절로 사라진다.
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// 결제수단 → 상대계정 매핑. 현금성은 현금, 그 외는 보통예금으로 본다.
    /// </summary>
    /// <remarks>
    /// 🔴 사장님 지시 "현금은 수기로" — 시스템이 시재를 자동으로 굴리지 않는다.
    ///   여기서 정하는 건 **분개의 상대계정 한 칸**일 뿐이고, 실제 현금 잔액 관리는
    ///   사람이 한다. 카드·어음·수표를 보통예금으로 묶는 것도 같은 이유다 —
    ///   미수금/받을어음까지 쪼개면 수기 관리가 오히려 복잡해진다.
    ///   더 세분이 필요하면 그때 사장님 결재를 받아 나눈다.
    ///   20261231 대표 결재 — <b>신용카드로 나간 돈</b>은 결제일까지 미지급금이다(<see cref="ResolveCashbookAccount"/>).
    ///   지급 · 현금출납장 · 경비가 같다. 카드로 <b>받은</b> 수금과 어음 · 수표는 아직 여기서 정한 대로다.
    /// </remarks>
    private static string ResolveCashAccount(string? method)
        => string.Equals(method, "cash", StringComparison.OrdinalIgnoreCase)
            ? Cash
            : BankDeposit;

    /// <summary>
    /// 수금 기표. 차변: 현금·보통예금 / 대변: 외상매출금.
    /// 받을 돈(외상매출금)이 줄고 현금이 늘어난다.
    /// </summary>
    public static async Task RecordCollectionAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        DateTime entryDate,
        string? partnerId,
        decimal amount,
        string? method,
        string? employeeId,
        CancellationToken ct)
    {
        if (amount == 0m) return;   // CHECK chk_jl_debit_or_credit: 0/0 라인 금지

        var entryId = Guid.NewGuid().ToString();
        var entryNo = $"JE-{entryDate:yyyyMMdd}-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";

        await InsertEntryAsync(conn, tx, entryId, tenantId, entryNo, entryDate,
            "collection", sourceId, employeeId, "수금 자동기표", ct);

        await InsertLineAsync(conn, tx, entryId, tenantId, ResolveCashAccount(method), "debit",
            amount, partnerId, "수금", ct);

        await InsertLineAsync(conn, tx, entryId, tenantId, AccountsReceivable, "credit",
            amount, partnerId, "외상매출금 회수", ct);
    }

    /// <summary>
    /// 현금출납장에 적은 돈과 지급한 돈이 드나드는 계정(20261229 결함 48 · 20261231 지급도 같이 씀).
    /// 신용카드로 나간 돈은 결제일까지 미지급금이고, 나머지는 현금 · 보통예금이다.
    /// </summary>
    internal static string ResolveCashbookAccount(bool isIncome, string? method)
        => !isIncome && string.Equals(method, "card", StringComparison.OrdinalIgnoreCase)
            ? AccountsPayableOther
            : ResolveCashAccount(method);

    /// <summary>
    /// 현금출납장 기표(20261229 결함 48).
    /// 입금 = 차변: 현금 · 보통예금 / 대변: 가수금. 출금 = 차변: 가지급금 / 대변: 현금 · 보통예금 · 미지급금(카드).
    /// 「무슨 돈」을 골랐으면 가수금 · 가지급금 자리에 그 계정을 적는다(20261231 결함 48-나).
    /// </summary>
    /// <remarks>안 고른 줄은 아직 내용이 안 정해진 돈으로 적는다. 비용으로 적으면 손익이 저절로 바뀐다.</remarks>
    /// <param name="moneyAccount">고른 계정. 고를 수 있는지는 부르는 쪽이 <see cref="CashbookMoneyAccounts.WhyNot"/> 으로 본 뒤다. 안 골랐으면 null.</param>
    public static async Task RecordCashbookAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        DateTime entryDate,
        string? partnerId,
        bool isIncome,
        decimal amount,
        string? method,
        string? employeeId,
        string? memo,
        string? moneyAccount,
        CancellationToken ct)
    {
        if (amount == 0m) return;   // CHECK chk_jl_debit_or_credit: 0/0 라인 금지

        var entryId = Guid.NewGuid().ToString();
        var entryNo = $"JE-{entryDate:yyyyMMdd}-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";
        var cashAccount = ResolveCashbookAccount(isIncome, method);
        var other = moneyAccount ?? (isIncome ? TemporaryReceiptLiability : TemporaryPaymentAsset);
        var desc = $"현금출납장: {memo}";
        if (desc.Length > 200) desc = desc[..200];   // 적요가 200자까지라 앞말을 붙이면 장부 칸(200자)을 넘을 수 있다

        await InsertEntryAsync(conn, tx, entryId, tenantId, entryNo, entryDate,
            "cashbook", sourceId, employeeId, desc, ct);

        await InsertLineAsync(conn, tx, entryId, tenantId, isIncome ? cashAccount : other, "debit",
            amount, partnerId, isIncome ? "출납장 입금" : moneyAccount is null ? "출납장 출금(가지급금)" : "출납장 출금", ct);

        await InsertLineAsync(conn, tx, entryId, tenantId, isIncome ? other : cashAccount, "credit",
            amount, partnerId, isIncome && moneyAccount is null ? "출납장 입금(가수금)" : isIncome ? "출납장 입금" : "출납장 출금", ct);

        await EnsureEntryBalanceAsync(conn, tx, tenantId, entryId, ct);
    }

    /// <summary>
    /// 재고 실사 기표(20261229 결함 51).
    /// 줄었으면 차변: 재고자산감모손실 / 대변: 그 품목의 집 계정. 늘었으면 그 반대.
    /// </summary>
    /// <param name="sourceId">실사 기록 표의 번호. 재고 원장의 근거 번호와도 같다.</param>
    public static async Task RecordStockAdjustmentAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        DateTime entryDate,
        string itemId,
        bool isIncrease,
        decimal amount,
        string? employeeId,
        string? memo,
        CancellationToken ct)
    {
        if (amount == 0m) return;   // 단가를 모르는 품목 — 기록과 재고만 남는다

        var accounts = await ResolveStockAccountsAsync(conn, tx, tenantId, new[] { itemId }, ct).ConfigureAwait(false);
        var home = accounts.GetValueOrDefault(itemId, PurchaseCost);

        var entryId = Guid.NewGuid().ToString();
        var entryNo = $"JE-{entryDate:yyyyMMdd}-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";
        var desc = $"재고 실사: {memo}";
        if (desc.Length > 200) desc = desc[..200];   // 사유가 200자까지라 앞말을 붙이면 장부 칸(200자)을 넘을 수 있다

        await InsertEntryAsync(conn, tx, entryId, tenantId, entryNo, entryDate,
            "stock_adjustment", sourceId, employeeId, desc, ct).ConfigureAwait(false);

        await InsertLineAsync(conn, tx, entryId, tenantId, isIncrease ? home : InventoryShortageLoss, "debit",
            amount, null, isIncrease ? "실사로 늘어난 재고" : "실사로 줄어든 재고", ct).ConfigureAwait(false);

        await InsertLineAsync(conn, tx, entryId, tenantId, isIncrease ? InventoryShortageLoss : home, "credit",
            amount, null, isIncrease ? "실사로 늘어난 재고" : "실사로 줄어든 재고", ct).ConfigureAwait(false);

        await EnsureEntryBalanceAsync(conn, tx, tenantId, entryId, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// 지급 기표. 차변: 외상매입금 / 대변: 현금·보통예금, 신용카드면 미지급금(20261231 대표 결재).
    /// 갚을 돈(외상매입금)이 줄고 현금이 나간다. 신용카드면 카드사에 갚을 돈이 생기고, 통장은 카드 대금이 빠지는 날 준다.
    /// </summary>
    /// <remarks>앞서 카드로 낸 지급은 보통예금으로 적혀 있고 고치지 않는다. 취소는 적힌 줄을 읽어 뒤집으므로 옛것도 새것도 맞다.</remarks>
    public static async Task RecordPaymentAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        DateTime entryDate,
        string? partnerId,
        decimal amount,
        string? method,
        string? employeeId,
        CancellationToken ct)
    {
        if (amount == 0m) return;

        var entryId = Guid.NewGuid().ToString();
        var entryNo = $"JE-{entryDate:yyyyMMdd}-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";

        await InsertEntryAsync(conn, tx, entryId, tenantId, entryNo, entryDate,
            "payment", sourceId, employeeId, "지급 자동기표", ct);

        await InsertLineAsync(conn, tx, entryId, tenantId, AccountsPayable, "debit",
            amount, partnerId, "외상매입금 상환", ct);

        await InsertLineAsync(conn, tx, entryId, tenantId, ResolveCashbookAccount(false, method), "credit",
            amount, partnerId, "지급", ct);
    }

    /// <summary>
    /// 🔴 20260915작1 3판 R1 (R-A5①) — 수금 취소 역분개. 차변: 외상매출금 / 대변: 현금·보통예금.
    /// <see cref="RecordCollectionAsync"/> 의 정확한 반대. <c>source_type='collection_cancel'</c> · <c>source_id</c> = 원 수금 id.
    /// </summary>
    /// <remarks>
    /// 원 수금 분개(<c>source_type='collection'</c>)가 <b>있을 때만</b> 뒤집는다 — 없는 분개를 뒤집으면 한쪽만 남는다
    /// (이관 수금 · 20260827작4 이전 수금은 이 경로의 분개가 없다). 날짜 = 원 수금일(매출 확정취소와 같은 규칙).
    /// 같은 수금의 두 번째 취소는 <c>uq_je_source</c> 에 걸리기 전에 여기서 0건 처리한다.
    /// 20261229 결함 46: 계정 · 금액 · 거래처를 원 분개의 줄에서 읽어 뒤집는다(<see cref="ReverseEntryAsync"/>).
    /// </remarks>
    public static Task<ReverseResult> RecordCollectionCancelAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        DateTime entryDate,
        string? partnerId,
        decimal amount,
        string? method,
        string? employeeId,
        CancellationToken ct)
        => ReverseEntryAsync(conn, tx, tenantId, new[] { "collection" }, sourceId,
            "collection_cancel", sourceId, entryDate, string.Empty, employeeId, ct);

    /// <summary>
    /// 🔴 20260915작1 3판 R1 (R-A5①) — 지급 취소 역분개. 차변: 현금·보통예금 / 대변: 외상매입금.
    /// <see cref="RecordPaymentAsync"/> 의 정확한 반대. <c>source_type='payment_cancel'</c>. 규칙은 <see cref="RecordCollectionCancelAsync"/> 와 같다.
    /// </summary>
    public static Task<ReverseResult> RecordPaymentCancelAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        DateTime entryDate,
        string? partnerId,
        decimal amount,
        string? method,
        string? employeeId,
        CancellationToken ct)
        => ReverseEntryAsync(conn, tx, tenantId, new[] { "payment" }, sourceId,
            "payment_cancel", sourceId, entryDate, string.Empty, employeeId, ct);

    /// <summary>
    /// 20261229 결함 64 — 지급한 급여의 취소. <c>source_type='payroll_cancel'</c> · <c>source_id</c> = 명세 번호.
    /// 급여 · 예수금 · 예금 줄을 적힌 그대로 뒤집는다(<see cref="ReverseEntryAsync"/>).
    /// </summary>
    public static Task<ReverseResult> RecordPayrollCancelAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        DateTime entryDate,
        string? employeeId,
        CancellationToken ct)
        => ReverseEntryAsync(conn, tx, tenantId, new[] { "payroll" }, sourceId,
            "payroll_cancel", sourceId, entryDate, string.Empty, employeeId, ct);

    /// <summary>
    /// 20261230 결함 65 — 확정한 퇴직금의 취소. <c>source_type='severance_cancel'</c> · <c>source_id</c> = 퇴직금 번호.
    /// 적힌 줄을 그대로 뒤집는다(<see cref="ReverseEntryAsync"/>).
    /// </summary>
    public static Task<ReverseResult> RecordSeveranceCancelAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        DateTime entryDate,
        string? employeeId,
        CancellationToken ct)
        => ReverseEntryAsync(conn, tx, tenantId, new[] { "severance" }, sourceId,
            "severance_cancel", sourceId, entryDate, string.Empty, employeeId, ct);

    /// <summary>
    /// 이미 적힌 분개를 읽어 차변 · 대변만 바꾼 새 분개를 적는다(원장은 INSERT 만). 20261229 결함 46.
    /// </summary>
    /// <param name="originalTypes">찾을 이름표. 앞에서부터 찾아 <b>처음 나온 하나</b>만 뒤집는다.</param>
    /// <returns>
    /// <see cref="ReverseResult.NoOriginal"/> 이면 <b>부르는 쪽</b>이 경고를 남긴다(이 클래스에는 기록기가 없다).
    /// <see cref="ReverseResult.AlreadyReversed"/> 는 두 번 누른 것이라 경고하지 않는다.
    /// </returns>
    /// <remarks>
    /// 상수 계정으로 새로 적지 않는다 — 계정이 바뀐 뒤에 옛 전표를 취소하면 적힌 적 없는 계정이 움직이기 때문이다.
    /// 줄마다 계정 · 금액 · 거래처 번호 · 적요를 베낀다. 거래처 번호가 빠지면 업체별 장부에서 되돌림이 안 보인다.
    /// </remarks>
    internal static async Task<ReverseResult> ReverseEntryAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string[] originalTypes,
        string originalSourceId,
        string cancelType,
        string cancelSourceId,
        DateTime entryDate,
        string docNo,
        string? employeeId,
        CancellationToken ct)
    {
        var already = await FindEntryIdAsync(conn, tx, tenantId, cancelType, cancelSourceId, ct).ConfigureAwait(false);
        if (already is not null) return ReverseResult.AlreadyReversed;

        string? originalEntryId = null;
        foreach (var originalType in originalTypes)
        {
            originalEntryId = await FindEntryIdAsync(conn, tx, tenantId, originalType, originalSourceId, ct).ConfigureAwait(false);
            if (originalEntryId is not null) break;
        }
        if (originalEntryId is null) return ReverseResult.NoOriginal;

        var lines = (await conn.QueryAsync<EntryLine>(new CommandDefinition(
            """
            SELECT account_code AS AccountCode, debit_amount AS Debit, credit_amount AS Credit,
                   partner_id AS PartnerId, memo AS Memo
              FROM journal_lines
             WHERE tenant_id = @TenantId AND entry_id = @EntryId
             ORDER BY line_id
            """,
            new { TenantId = tenantId, EntryId = originalEntryId },
            transaction: tx, cancellationToken: ct)).ConfigureAwait(false)).ToList();

        var entryId = Guid.NewGuid().ToString();
        var entryNo = $"JE-{entryDate:yyyyMMdd}-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";
        var label = CancelLabel(cancelType);

        await InsertEntryAsync(conn, tx, entryId, tenantId, entryNo, entryDate, cancelType, cancelSourceId, employeeId,
            string.IsNullOrWhiteSpace(docNo) ? $"{label} 되돌림" : $"{label} 되돌림: {docNo}", ct).ConfigureAwait(false);

        foreach (var line in lines)
        {
            // 원래 차변이면 대변으로, 원래 대변이면 차변으로. 한 줄은 차 · 대 가운데 하나만 찬다(표의 CHECK).
            var wasDebit = line.Debit != 0m;
            await InsertLineAsync(conn, tx, entryId, tenantId, line.AccountCode,
                wasDebit ? "credit" : "debit", wasDebit ? line.Debit : line.Credit,
                line.PartnerId, line.Memo, ct).ConfigureAwait(false);
        }

        return ReverseResult.Written;
    }

    private sealed class EntryLine
    {
        public string AccountCode { get; set; } = string.Empty;
        public decimal Debit { get; set; }
        public decimal Credit { get; set; }
        public string? PartnerId { get; set; }
        public string? Memo { get; set; }
    }

    private static Task<string?> FindEntryIdAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, string sourceType, string sourceId, CancellationToken ct)
        => conn.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
            "SELECT entry_id FROM journal_entries WHERE tenant_id = @TenantId AND source_type = @SourceType AND source_id = @SourceId LIMIT 1",
            new { TenantId = tenantId, SourceType = sourceType, SourceId = sourceId },
            transaction: tx, cancellationToken: ct));

    /// <summary>회계장부에 보이는 되돌림 분개의 이름. 모르는 이름표는 「취소」.</summary>
    private static string CancelLabel(string cancelType) => cancelType switch
    {
        "sales_delivery_cancel" => "매출취소",
        "sales_return_cancel" => "매출반품 취소",
        "purchase_return_cancel" => "매입반품 취소",
        "collection_cancel" => "수금 취소",
        "payment_cancel" => "지급 취소",
        "payroll_cancel" => "급여 지급 취소",
        "severance_cancel" => "퇴직금 확정 취소",
        "cashbook_cancel" => "현금출납장 삭제",
        _ => "취소",
    };

    /// <summary>
    /// 품목마다 드나드는 회계 계정(집 계정)을 고른다. 매입 · 매입반품 · 생산 · 해체 · 실사가 모두 이것만 쓴다(20261229 결함 47).
    /// </summary>
    /// <returns>
    /// 품목 번호 → 계정. 넘긴 번호는 모두 들어 있다(빈 번호만 빠진다). 이 회사 품목이 아니거나 없으면 상품매입.
    /// </returns>
    /// <remarks>
    /// 상품으로 등록됐어도 그 품목을 완제품으로 하는 BOM 이 있으면 제품이다. <b>꺼진 BOM 도 있는 것으로 본다</b> —
    /// BOM 을 끄는 순간 집이 바뀌면 제품에 쌓인 돈이 빠져나갈 곳이 없다(BOM 지우기도 줄을 남긴다).
    /// </remarks>
    internal static async Task<IReadOnlyDictionary<string, string>> ResolveStockAccountsAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, IEnumerable<string> itemIds, CancellationToken ct)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var ids = itemIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (ids.Length == 0) return result;

        var types = await conn.QueryAsync<(string ItemId, string? ItemType)>(new CommandDefinition(
            "SELECT item_id, item_type FROM items WHERE tenant_id = @TenantId AND item_id IN @Ids",
            new { TenantId = tenantId, Ids = ids }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        var typeOf = types.ToDictionary(t => t.ItemId, t => t.ItemType, StringComparer.OrdinalIgnoreCase);

        var bomProducts = (await conn.QueryAsync<string>(new CommandDefinition(
            "SELECT DISTINCT product_item_id FROM bom_headers WHERE tenant_id = @TenantId AND product_item_id IN @Ids",
            new { TenantId = tenantId, Ids = ids }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var id in ids)
            result[id] = ResolveStockAccount(typeOf.GetValueOrDefault(id), bomProducts.Contains(id));
        return result;
    }

    /// <summary>집 계정 고르기의 셈. 차례: 자재 → 원재료 / 완제품 · 반제품 → 제품 / BOM 완제품 → 제품 / 그 밖 → 상품매입.</summary>
    internal static string ResolveStockAccount(string? itemType, bool isBomProduct)
        => (itemType ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "material" or "raw" => RawMaterials,
            "finished" or "semi_finished" or "semi" or "assembly" => FinishedGoods,
            _ => isBomProduct ? FinishedGoods : PurchaseCost,
        };

    /// <summary>
    /// 방금 적은 분개의 줄을 다시 읽어 차변 합과 대변 합이 다르면 멈춘다. 부르는 쪽 거래가 통째로 되돌아간다.
    /// 여러 줄로 나눠 적는 분개 함수는 끝에서 이것을 부른다.
    /// </summary>
    internal static async Task EnsureEntryBalanceAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, string entryId, CancellationToken ct)
    {
        var (debit, credit) = await conn.QuerySingleAsync<(decimal Debit, decimal Credit)>(new CommandDefinition(
            """
            SELECT COALESCE(SUM(debit_amount), 0), COALESCE(SUM(credit_amount), 0)
              FROM journal_lines
             WHERE tenant_id = @TenantId AND entry_id = @EntryId
            """,
            new { TenantId = tenantId, EntryId = entryId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
        if (debit != credit)
            throw new InvalidOperationException(
                $"회계장부의 차변({debit:N2})과 대변({credit:N2})이 맞지 않아 저장하지 않았습니다.");
    }

    /// <summary>
    /// 경비 기표. 차변: 경비계정 / 대변: 현금·보통예금·미지급금.
    /// </summary>
    /// <remarks>
    /// ⚠️ 계정과목을 지정하지 않은 경비는 **잡비(84100)** 로 떨어진다.
    ///   틀린 계정에 넣는 것보다 잡비로 모아두고 사람이 재분류하는 편이 낫다 —
    ///   추측으로 판단해 접대비를 복리후생비에 넣으면 세무상 문제가 된다.
    /// ⚠️ 카드 결제는 **미지급금** 대변이다. 카드는 그 자리에서 현금이 안 나가고
    ///   나중에 결제일에 빠진다 — 그 시차를 미지급금이 잡는다.
    /// </remarks>
    public static async Task RecordExpenseAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        DateTime entryDate,
        decimal amount,
        string? accountCode,
        string? method,
        string? employeeId,
        string? memo,
        CancellationToken ct)
    {
        if (amount == 0m) return;

        var entryId = Guid.NewGuid().ToString();
        var entryNo = $"JE-{entryDate:yyyyMMdd}-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";
        var debitAccount = string.IsNullOrWhiteSpace(accountCode) ? MiscExpense : accountCode;

        // 카드는 즉시 현금이 안 나간다 → 미지급금. 현금/이체는 그 자리에서 빠진다.
        var creditAccount = string.Equals(method, "card", StringComparison.OrdinalIgnoreCase)
            ? AccountsPayableOther
            : ResolveCashAccount(method);

        var desc = string.IsNullOrWhiteSpace(memo) ? "경비 자동기표" : $"경비 자동기표: {memo}";

        await InsertEntryAsync(conn, tx, entryId, tenantId, entryNo, entryDate,
            "expense", sourceId, employeeId, desc, ct);

        await InsertLineAsync(conn, tx, entryId, tenantId, debitAccount, "debit",
            amount, null, "경비", ct);

        await InsertLineAsync(conn, tx, entryId, tenantId, creditAccount, "credit",
            amount, null, "경비 지급", ct);
    }

    /// <summary>
    /// 경비 기표 — 공급가와 부가세를 나눠 받는다(20261229 결함 50 · DC-771). 부르는 곳은 <see cref="ExpenseJournalPoster"/>.
    /// 차변: 경비 계정(공급가) + 부가세대급금(세금) / 대변: 법인카드 · 개인카드는 미지급금, 그 밖은 현금 · 보통예금.
    /// </summary>
    /// <remarks>접대비는 매입세액을 돌려받지 못하므로 세금까지 접대비에 합친다.</remarks>
    public static async Task RecordExpenseAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        DateTime entryDate,
        decimal supplyAmount,
        decimal vatAmount,
        string? accountCode,
        string? method,
        string? employeeId,
        string? memo,
        CancellationToken ct)
    {
        var total = supplyAmount + vatAmount;
        if (total == 0m) return;   // CHECK chk_jl_debit_or_credit: 0/0 라인 금지

        var debitAccount = string.IsNullOrWhiteSpace(accountCode) ? MiscExpense : accountCode;
        var splitVat = vatAmount > 0m && debitAccount != EntertainmentExpense;
        var expenseAmount = splitVat ? supplyAmount : total;

        var isCard = string.Equals(method, "card", StringComparison.OrdinalIgnoreCase)
                  || string.Equals(method, "personal", StringComparison.OrdinalIgnoreCase);
        var creditAccount = isCard ? AccountsPayableOther : ResolveCashAccount(method);

        var entryId = Guid.NewGuid().ToString();
        var entryNo = $"JE-{entryDate:yyyyMMdd}-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";
        var desc = string.IsNullOrWhiteSpace(memo) ? "경비 자동기표" : $"경비 자동기표: {memo}";
        if (desc.Length > 200) desc = desc[..200];   // 경비 내용이 200자까지라 앞말을 붙이면 장부 칸(200자)을 넘을 수 있다

        await InsertEntryAsync(conn, tx, entryId, tenantId, entryNo, entryDate,
            "expense", sourceId, employeeId, desc, ct);

        if (expenseAmount != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, debitAccount, "debit",
                expenseAmount, null, "경비", ct);
        }

        if (splitVat)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, VatReceivable, "debit",
                vatAmount, null, "경비 부가세대급금", ct);
        }

        await InsertLineAsync(conn, tx, entryId, tenantId, creditAccount, "credit",
            total, null, "경비 지급", ct);

        await EnsureEntryBalanceAsync(conn, tx, tenantId, entryId, ct);
    }

    /// <summary>
    /// 급여 기표. 차변: 급여(총지급액) / 대변: 예수금(공제액) + 현금·보통예금(실지급액).
    /// </summary>
    /// <remarks>
    /// 🔴 급여는 **3줄 분개**다 — 회사가 부담한 총액과 직원이 받는 실수령액이 다르다.
    ///   차액(소득세·4대보험 등 원천징수분)은 회사가 **대신 보관했다가 나라에 내는 돈**이라
    ///   예수금(부채)으로 잡는다. 이걸 안 나누고 실수령액만 비용으로 잡으면
    ///   인건비가 과소계상되고 원천세 신고와 장부가 안 맞는다.
    ///
    /// ⚠️ 사장님 헌법 "급여는 수동입력 원칙" — 금액을 시스템이 계산하지 않는다.
    ///   여기서는 **이미 사람이 확정한 급여명세서 숫자를 그대로 회계로 옮길 뿐**이다.
    /// </remarks>
    public static async Task RecordPayrollAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        DateTime entryDate,
        decimal grossPay,
        decimal deduction,
        string? method,
        string? employeeId,
        string? memo,
        CancellationToken ct)
    {
        if (grossPay == 0m) return;

        var entryId = Guid.NewGuid().ToString();
        var entryNo = $"JE-{entryDate:yyyyMMdd}-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";
        var netPay = grossPay - deduction;
        var desc = string.IsNullOrWhiteSpace(memo) ? "급여 자동기표" : $"급여 자동기표: {memo}";

        await InsertEntryAsync(conn, tx, entryId, tenantId, entryNo, entryDate,
            "payroll", sourceId, employeeId, desc, ct);

        // 차변 급여 — 회사가 부담한 총액
        await InsertLineAsync(conn, tx, entryId, tenantId, SalaryExpense, "debit",
            grossPay, null, "급여", ct);

        // 대변 예수금 — 원천징수해 보관 중인 돈 (공제가 0이면 라인 생략)
        if (deduction != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, WithholdingPayable, "credit",
                deduction, null, "원천징수 예수금", ct);
        }

        // 대변 현금·예금 — 직원 통장에 실제로 나간 돈
        if (netPay != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, ResolveCashAccount(method), "credit",
                netPay, null, "급여 지급", ct);
        }
    }

    /// <summary>
    /// 20261230 결함 66 — 승인된 초과근무 기표. 차변: 급여 / 대변: 미지급금. <c>source_type='overtime'</c> · <c>source_id</c> = 초과근무 번호.
    /// 금액은 사람이 적은 값 그대로다. 부르는 곳은 <see cref="OvertimeJournalHelper"/> 하나.
    /// </summary>
    public static async Task RecordOvertimeAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        DateTime entryDate,
        decimal amount,
        string? employeeId,
        string? memo,
        CancellationToken ct)
    {
        if (amount == 0m) return;   // CHECK chk_jl_debit_or_credit: 0/0 라인 금지

        var entryId = Guid.NewGuid().ToString();
        var entryNo = $"JE-{entryDate:yyyyMMdd}-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";
        var desc = string.IsNullOrWhiteSpace(memo) ? "초과근무 자동기표" : $"초과근무 자동기표: {memo}";
        if (desc.Length > 200) desc = desc[..200];

        await InsertEntryAsync(conn, tx, entryId, tenantId, entryNo, entryDate,
            "overtime", sourceId, employeeId, desc, ct).ConfigureAwait(false);
        await InsertLineAsync(conn, tx, entryId, tenantId, SalaryExpense, "debit",
            amount, null, "초과근무수당", ct).ConfigureAwait(false);
        await InsertLineAsync(conn, tx, entryId, tenantId, AccountsPayableOther, "credit",
            amount, null, "초과근무수당 미지급", ct).ConfigureAwait(false);
        await EnsureEntryBalanceAsync(conn, tx, tenantId, entryId, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// 20261230 결함 66 — 초과근무를 옮겨 넣은 급여의 기표. 승인할 때 이미 잡은 만큼은 급여 대신 미지급금을 갚는다.
    /// 그 밖은 <see cref="RecordPayrollAsync"/> 와 같고, 이름표도 같은 <c>payroll</c> 이라 급여 취소가 이 줄들을 그대로 되돌린다.
    /// </summary>
    /// <param name="accrued">옮겨 넣은 초과근무가 장부에 적어 둔 미지급금의 합. 급여 줄의 금액이 아니다.</param>
    /// <remarks>
    /// 급여 차변 = 총지급액 − <paramref name="accrued"/>. 급여에서 수당을 줄여 적어 모자라면 그만큼 급여를 대변으로 줄인다.
    /// 그래서 줄 금액을 고쳐도 미지급금은 0이 되고, 비용의 합은 실제 총지급액과 같다.
    /// </remarks>
    public static async Task RecordPayrollWithAccrualAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        DateTime entryDate,
        decimal grossPay,
        decimal deduction,
        decimal accrued,
        string? method,
        string? employeeId,
        string? memo,
        CancellationToken ct)
    {
        if (grossPay == 0m && accrued == 0m) return;

        var entryId = Guid.NewGuid().ToString();
        var entryNo = $"JE-{entryDate:yyyyMMdd}-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";
        var netPay = grossPay - deduction;
        var salary = grossPay - accrued;
        var desc = string.IsNullOrWhiteSpace(memo) ? "급여 자동기표" : $"급여 자동기표: {memo}";

        await InsertEntryAsync(conn, tx, entryId, tenantId, entryNo, entryDate,
            "payroll", sourceId, employeeId, desc, ct).ConfigureAwait(false);

        if (salary != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, SalaryExpense, salary > 0m ? "debit" : "credit",
                Math.Abs(salary), null, salary > 0m ? "급여" : "급여(초과근무수당 줄임)", ct).ConfigureAwait(false);
        }

        if (accrued != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, AccountsPayableOther, "debit",
                accrued, null, "초과근무수당 지급", ct).ConfigureAwait(false);
        }

        if (deduction != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, WithholdingPayable, "credit",
                deduction, null, "원천징수 예수금", ct).ConfigureAwait(false);
        }

        if (netPay != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, ResolveCashAccount(method), "credit",
                netPay, null, "급여 지급", ct).ConfigureAwait(false);
        }

        await EnsureEntryBalanceAsync(conn, tx, tenantId, entryId, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// 20261230 결함 65 — 확정한 퇴직금의 기표. 차변: 퇴직급여 / 대변: 예수금(공제액) + 보통예금(실지급액).
    /// <c>source_type='severance'</c> · <c>source_id</c> = 퇴직금 번호.
    /// </summary>
    /// <remarks>금액은 사람이 적은 값 그대로다. 여기서는 빼기 하나만 한다. 0원이면 적지 않는다.</remarks>
    public static async Task RecordSeveranceAsync(
        IDbConnection conn,
        IDbTransaction tx,
        string tenantId,
        string sourceId,
        DateTime entryDate,
        decimal amount,
        decimal tax,
        string? employeeId,
        string? memo,
        CancellationToken ct)
    {
        if (amount == 0m) return;   // CHECK chk_jl_debit_or_credit: 0/0 라인 금지

        var entryId = Guid.NewGuid().ToString();
        var entryNo = $"JE-{entryDate:yyyyMMdd}-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";
        var netPay = amount - tax;
        var desc = string.IsNullOrWhiteSpace(memo) ? "퇴직금 자동기표" : $"퇴직금 자동기표: {memo}";

        await InsertEntryAsync(conn, tx, entryId, tenantId, entryNo, entryDate,
            "severance", sourceId, employeeId, desc, ct).ConfigureAwait(false);
        await InsertLineAsync(conn, tx, entryId, tenantId, SeveranceExpense, "debit",
            amount, null, "퇴직금", ct).ConfigureAwait(false);

        if (tax != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, WithholdingPayable, "credit",
                tax, null, "퇴직금 원천징수 예수금", ct).ConfigureAwait(false);
        }

        if (netPay != 0m)
        {
            await InsertLineAsync(conn, tx, entryId, tenantId, BankDeposit, "credit",
                netPay, null, "퇴직금 지급", ct).ConfigureAwait(false);
        }

        await EnsureEntryBalanceAsync(conn, tx, tenantId, entryId, ct).ConfigureAwait(false);
    }

    /// <remarks>
    /// 🔴 20261229 결함 60 — 분개를 만드는 모든 길이 여기를 지난다. 새 분개 함수도 꼭 이것을 거친다.
    /// 마감한 달이면 여기서 멈추고 부르는 쪽 거래가 통째로 되돌아간다. 입구의 검사는 까닭을 일찍 보여 주려는 것이다.
    /// </remarks>
    private static async Task InsertEntryAsync(
        IDbConnection conn, IDbTransaction tx,
        string entryId, string tenantId, string entryNo, DateTime entryDate,
        string sourceType, string sourceId, string? employeeId, string memo,
        CancellationToken ct)
    {
        await ApprovalTriggerHelper.EnsureNotClosedAsync(conn, tx, tenantId, entryDate, ct).ConfigureAwait(false);

        // journal_entries 실 스키마: entry_id / tenant_id / entry_no / entry_date / ym /
        //   description / source_type / source_id / is_confirmed / confirmed_at / confirmed_by /
        //   created_at / created_by.  (code가 들고있던 status/employee_id/memo 컬럼은 실제로는 없음 → drift)
        var ym = entryDate.ToString("yyyy-MM");
        await conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO journal_entries
              (entry_id, tenant_id, entry_no, entry_date, ym, description, source_type, source_id,
               is_confirmed, confirmed_at, confirmed_by, created_at, created_by)
            VALUES
              (@EntryId, @TenantId, @EntryNo, @EntryDate, @Ym, @Memo, @SourceType, @SourceId,
               1, NOW(6), @EmployeeId, NOW(6), @EmployeeId)
            """,
            new { EntryId = entryId, TenantId = tenantId, EntryNo = entryNo, EntryDate = entryDate,
                  Ym = ym, SourceType = sourceType, SourceId = sourceId, EmployeeId = employeeId, Memo = memo },
            transaction: tx,
            cancellationToken: ct)).ConfigureAwait(false);
    }

    private static Task InsertLineAsync(
        IDbConnection conn, IDbTransaction tx,
        string entryId, string tenantId, string accountId, string dcType,
        decimal amount, string? partnerId, string? memo,
        CancellationToken ct)
    {
        // journal_lines 실 스키마: account_code / debit_amount / credit_amount / partner_id / memo
        // (code가 들고있던 account_id/dc_type/amount는 drift).
        var debit = dcType == "debit" ? amount : 0m;
        var credit = dcType == "credit" ? amount : 0m;
        return conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO journal_lines
              (entry_id, tenant_id, account_code, debit_amount, credit_amount, partner_id, memo, created_at)
            VALUES
              (@EntryId, @TenantId, @AccountCode, @Debit, @Credit, @PartnerId, @Memo, NOW(6))
            """,
            new { EntryId = entryId, TenantId = tenantId, AccountCode = accountId,
                  Debit = debit, Credit = credit, PartnerId = partnerId, Memo = memo },
            transaction: tx,
            cancellationToken: ct));
    }
}

/// <summary>되돌림 분개의 결과(20261229 결함 46).</summary>
internal enum ReverseResult
{
    /// <summary>뒤집은 분개를 적었다.</summary>
    Written,

    /// <summary>되돌릴 원래 분개가 없어 적지 않았다(이관 전표 · 자동 분개가 생기기 전 전표). 부르는 쪽이 경고를 남긴다.</summary>
    NoOriginal,

    /// <summary>이미 되돌린 전표라 적지 않았다.</summary>
    AlreadyReversed,
}
