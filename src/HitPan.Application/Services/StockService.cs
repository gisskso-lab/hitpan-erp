using System.Data;
using Dapper;
using HitPan.Application.Common;
using HitPan.Application.DTOs.Stock;
using HitPan.Application.Interfaces;
using HitPan.Domain.Entities;

namespace HitPan.Application.Services;

public class StockService : IStockService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentTenant _currentTenant;
    private readonly IDbConnection _dbConnection;
    private readonly IAuditService _audit;

    public StockService(IUnitOfWork unitOfWork, ICurrentTenant currentTenant, IDbConnection dbConnection, IAuditService audit)
    {
        _unitOfWork = unitOfWork;
        _currentTenant = currentTenant;
        _dbConnection = dbConnection;
        _audit = audit;
    }

    public async Task<IReadOnlyList<StockBalanceDto>> GetBalanceAsync(CancellationToken ct = default)
    {
        // item_stock + items + warehouses 조인으로 전체 재고현황 반환
        if (_dbConnection.State != System.Data.ConnectionState.Open)
        {
            if (_dbConnection is System.Data.Common.DbConnection c) await c.OpenAsync(ct);
            else _dbConnection.Open();
        }
        var tenantId = _currentTenant.TenantId;
        const string sql = """
            SELECT s.item_id AS ItemId, i.item_code AS ItemCode, i.item_name AS ItemName,
                   i.spec AS Spec, i.unit AS Unit, i.item_group AS ItemGroup,
                   s.warehouse_id AS WarehouseId, w.wh_name AS WarehouseName,
                   s.current_qty AS CurrentQty, s.current_qty AS BalanceQty,
                   s.avg_cost AS AvgCost,
                   COALESCE(i.safety_stock, i.safe_stock, 0) AS SafetyStock
            FROM item_stock s
            -- 🔴🔴 20260827작7 W5-1 — **테넌트 조인 누락 봉합 (헌법 #2).**
            --   종전: `JOIN items i ON i.item_id = s.item_id AND i.is_deleted = 0`
            --   ⇒ `tenant_id` 가 없어 **다른 회사의 같은 item_id 행과 교차 조인**됐다.
            --     남의 품명·규격이 노출되거나, 여러 테넌트에 같은 id 가 있으면 **행이 곱해져
            --     재고 건수 자체가 틀어진다.** 매입쪽 partners 조인에서 같은 결함을 봉합한
            --     전례가 있는데(20260827작1) 여기는 남아 있었다.
            JOIN items i ON i.item_id = s.item_id AND i.tenant_id = s.tenant_id AND i.is_deleted = 0
            LEFT JOIN warehouses w ON w.warehouse_id = s.warehouse_id AND w.tenant_id = s.tenant_id
            WHERE s.tenant_id = @TenantId
            ORDER BY i.item_group, i.item_code
            """;
        var rows = await _dbConnection.QueryAsync<StockBalanceDto>(
            new CommandDefinition(sql, new { TenantId = tenantId }, cancellationToken: ct));
        return rows.ToList();
    }

    public async Task<IReadOnlyList<StockLedgerRow>> GetLedgerAsync(StockLedgerQueryRequest request, CancellationToken ct = default)
    {
        var fromDate = request.FromDate.Date;
        var toDate = request.ToDate.Date;
        if (toDate < fromDate)
        {
            throw new InvalidOperationException("조회 기간이 올바르지 않습니다.");
        }

        var currentYm = BusinessDate.Today.ToString("yyyy-MM");
        var fromYm = fromDate.ToString("yyyy-MM");
        var toYm = toDate.ToString("yyyy-MM");
        var ledgerType = request.LedgerType.ToLowerInvariant();

        // ── 보안: SQL Injection 방지 — 화이트리스트 검증 필수 ──
        // GROUP BY / ORDER BY 컬럼명은 Dapper 파라미터 불가 → 동적 문자열 조합됨
        // 허용 값이 아닌 ledgerType은 즉시 차단
        var allowedTypes = new HashSet<string> { "item", "partner", "warehouse", "employee", "cross", "period", "adjust" };
        if (!allowedTypes.Contains(ledgerType))
        {
            throw new InvalidOperationException($"허용되지 않는 원장 유형입니다: {ledgerType}");
        }

        var parameters = new DynamicParameters();
        parameters.Add("tenantId", _currentTenant.TenantId);
        parameters.Add("fromDate", fromDate);
        parameters.Add("toDate", toDate);
        parameters.Add("fromYm", fromYm);
        parameters.Add("toYm", toYm);
        parameters.Add("currentYm", currentYm);
        parameters.Add("itemId", request.ItemId);
        parameters.Add("partnerId", request.PartnerId);
        parameters.Add("warehouseId", request.WarehouseId);
        parameters.Add("employeeId", request.EmployeeId);

        var ledgerFilter = """
            l.tenant_id = @tenantId
            AND l.ledger_date BETWEEN @fromDate AND @toDate
            AND (@itemId IS NULL OR l.item_id = @itemId)
            AND (@partnerId IS NULL OR l.partner_id = @partnerId)
            AND (@warehouseId IS NULL OR l.warehouse_id = @warehouseId)
            AND (@employeeId IS NULL OR l.employee_id = @employeeId)
            """;

        // 봉합 (2026-06-22, DB-P0-01 A안): stock_monthly_snapshot 단일원천 제거 → ledger 단일 집계.
        var dataSourceSql = BuildDataSourceSql(ledgerType, ledgerFilter);
        var groupByColumns = GetGroupByColumns(ledgerType);
        var selectKeys = string.Join(", ", groupByColumns.Select(x => $"x.{x}"));
        var selectKeysWithAlias = string.Join(", ", groupByColumns.Select(x => $"x.{x} AS {x}"));

        var sql = $"""
            SELECT
                {selectKeysWithAlias},
                SUM(x.qty_in) AS QtyIn,
                SUM(x.qty_out) AS QtyOut,
                SUM(x.qty_in) - SUM(x.qty_out) AS BalanceQty
            FROM (
                {dataSourceSql}
            ) x
            GROUP BY {selectKeys}
            ORDER BY {selectKeys}
            """;

        var result = await _dbConnection.QueryAsync<StockLedgerRow>(new CommandDefinition(sql, parameters, cancellationToken: ct));
        return result.ToList();
    }

    // 봉합 (2026-06-22, 8차 전수조사 DB-P0-01, 사장님 결재 A안 "스냅샷 제거·ledger 단일원천"):
    //   종전엔 과거월(pastOnly)·과거+당월 혼합 조회 시 stock_monthly_snapshot 테이블을 읽었으나, 이 테이블은
    //   출하 DDL(hitpan_db_clean.sql)·활성 마이그 어디에도 없고(헌법 #36 위반) 채우는 로직조차 전무했다
    //   → 신규 고객 PC에서 재고원장 '지난달 포함' 조회 시 100% 런타임 500(5차 BYOK P0와 동일 패턴) +
    //   설령 테이블을 만들어도 과거월 잔액이 항상 빈 결과(무결성 2차 결함).
    //   stock_ledger 는 INSERT ONLY 원장(헌법 #3)이라 과거 데이터가 그대로 누적돼 단일원천으로 충분하고,
    //   ledger_date BETWEEN @fromDate AND @toDate 필터가 과거월·당월을 동일하게 정확히 집계한다.
    //   따라서 기간·유형 무관하게 stock_ledger 단일 집계로 통일한다(스냅샷 분기·UNION ALL 제거).
    private static string BuildDataSourceSql(
        string ledgerType,
        string ledgerFilter)
    {
        return BuildLedgerSql(ledgerType, ledgerFilter);
    }

    private static string BuildLedgerSql(string ledgerType, string whereClause)
    {
        // 봉합 (2026-06-23, 18차 P1): 재고조정은 AdjustStockAsync 가 source_type='adjustment' 로 기록(:211)
        //   하는데 종전 원장조회 필터는 'adjust' 로 비교해, 조정 이력이 원장 화면에서 0건으로 누락됐다
        //   (조정이력 조회 GetAdjustHistory:303 은 'adjustment' 라 정상 — 같은 데이터가 경로별로 보이고 안 보임).
        //   필터를 INSERT 값과 동일한 'adjustment' 로 통일(ledgerType 파라미터 키 'adjust' 는 UI 필터명이라 유지).
        var sourceWhere = ledgerType == "adjust" ? "AND l.source_type = 'adjustment'" : string.Empty;

        return $"""
            SELECT
                l.item_id AS ItemId,
                l.partner_id AS PartnerId,
                l.warehouse_id AS WarehouseId,
                l.employee_id AS EmployeeId,
                l.ledger_date AS LedgerDate,
                l.ym AS Ym,
                l.source_type AS SourceType,
                l.created_by AS CreatedBy,
                l.qty_in AS QtyIn,
                l.qty_out AS QtyOut
            FROM stock_ledger l
            WHERE {whereClause}
            {sourceWhere}
            """;
    }

    // (제거 2026-06-22, DB-P0-01 A안) BuildSnapshotSql — stock_monthly_snapshot 단일원천 폐지로 호출 0건.
    //   과거월·당월 모두 BuildLedgerSql(stock_ledger) 로 집계한다.

    private static string[] GetGroupByColumns(string ledgerType)
    {
        return ledgerType switch
        {
            "item" => ["ItemId", "WarehouseId", "LedgerDate"],
            "partner" => ["PartnerId", "ItemId", "LedgerDate"],
            "warehouse" => ["WarehouseId", "ItemId"],
            "employee" => ["EmployeeId", "ItemId", "LedgerDate"],
            "cross" => ["ItemId", "PartnerId"],
            "period" => ["ItemId", "Ym"],
            "adjust" => ["SourceType", "CreatedBy"],
            _ => ["ItemId", "WarehouseId", "LedgerDate"]
        };
    }

    // ── 재고 실사·조정 ──

    /// <summary>실사 한 번을 적는 이름. 기록 표의 <c>source_type</c> 과 분개의 <c>source_type</c> 이 같다. 원장은 전부터 쓰던 <c>adjustment</c> 그대로다.</summary>
    internal const string StockAdjustmentSource = "stock_adjustment";

    /// <summary>조정 사유의 글자 수 — 기록 표와 원장의 칸이 200자다.</summary>
    private const int AdjustReasonMaxLength = 200;

    /// <summary>재고 실사 조정 처리</summary>
    /// <remarks>
    /// 20261229 결함 51 — 실사 한 번 = 기록 표 한 줄(차이가 없어도). 차이가 있으면 원장 · 재고 · 분개를 같은 거래에서 적는다.
    /// 세 곳이 같은 번호를 쓴다: 기록 표 <c>adjust_id</c> = 원장 <c>source_id</c> = 분개 <c>source_id</c>.
    /// </remarks>
    public async Task<StockAdjustResultDto> AdjustStockAsync(string tenantId, string userId, StockAdjustRequest req, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        // 장부 날짜 · 달 · 적은 시각이 모두 한국 날짜다. 세계 표준시로 적으면 새벽 실사가 전날(월초면 전달)로 들어간다.
        var now = BusinessDate.Now;
        var reason = string.IsNullOrWhiteSpace(req.Reason) ? "재고 실사 조정" : req.Reason.Trim();
        if (reason.Length > AdjustReasonMaxLength)
            throw new InvalidOperationException($"조정 사유는 {AdjustReasonMaxLength}자까지 적을 수 있습니다. 줄여서 다시 시도해 주세요.");
        decimal currentQty;
        decimal diff;
        string adjustType;

        // ── 트랜잭션 감싸기 (재고 정합성 보장 — 중간 실패 시 전체 롤백) ──
        using (var tx = _dbConnection.BeginTransaction())
        {
            try
            {
                await ApprovalTriggerHelper.EnsureNotClosedAsync(_dbConnection, tx, tenantId, now, ct).ConfigureAwait(false);

                // 20261231 — 창고와 상품 줄을 나눠 잠그고 읽는다. 지우는 중이면 끝나기를 기다린다. 잠그는 차례는 「창고 → 상품 → 재고」다(이송 · 확정 · 창고 지우기와 같다).
                var warehouse = (await _dbConnection.QueryAsync<(string Name, bool Open)>(new CommandDefinition(
                    "SELECT wh_name, is_active FROM warehouses WHERE tenant_id = @TenantId AND warehouse_id = @WarehouseId LOCK IN SHARE MODE",
                    new { TenantId = tenantId, req.WarehouseId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false)).ToList();
                if (warehouse.Count == 0) throw new InvalidOperationException(WarehouseTenantGuard.NotThisTenantMessage);
                var item = (await _dbConnection.QueryAsync<(string Name, bool Deleted)>(new CommandDefinition(
                    "SELECT item_name, is_deleted FROM items WHERE tenant_id = @TenantId AND item_id = @ItemId LOCK IN SHARE MODE",
                    new { TenantId = tenantId, req.ItemId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false)).ToList();
                if (item.Count == 0) throw new InvalidOperationException(ItemTenantGuard.NotThisTenantItemMessage);

                // 1. 장부 수량 — 줄을 잠그고 읽는다. 읽은 뒤 판매 · 매입이 끼면 차이를 잘못 센다.
                const string stockSql = """
                    SELECT current_qty AS Qty, avg_cost AS Cost
                    FROM item_stock
                    WHERE tenant_id = @TenantId AND item_id = @ItemId AND warehouse_id = @WarehouseId
                    FOR UPDATE
                    """;
                var stock = await _dbConnection.QueryFirstOrDefaultAsync<(decimal Qty, decimal Cost)>(
                    new CommandDefinition(stockSql, new { TenantId = tenantId, req.ItemId, req.WarehouseId },
                        transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
                currentQty = stock.Qty;

                // 20261231 — 지운 상품 · 지운 창고의 재고는 늘리지 못한다. 줄이거나 0으로 맞추는 것은 막지 않는다.
                //   화면에서 지운 상품에 남은 재고를 정리하는 길이다(결함 91). 「중지」한 상품도 막지 않는다.
                if (req.ActualQty > 0m && req.ActualQty > currentQty)
                {
                    if (item[0].Deleted)
                        throw new InvalidOperationException($"「{item[0].Name}」은(는) 지운 상품이라 재고를 늘릴 수 없습니다. " + (currentQty == 0m
                            ? "상품을 다시 골라 주세요."
                            : $"지금 장부 수량은 {currentQty:#,0.##}개입니다. 남은 재고를 정리하려면 실사수량을 0으로 적어 주세요."));
                    if (!warehouse[0].Open)
                        throw new InvalidOperationException($"「{warehouse[0].Name}」은(는) 지워진 창고라 재고를 늘릴 수 없습니다. 창고를 다시 골라 주세요.");
                }

                // 2. 차이 계산
                diff = req.ActualQty - currentQty;
                adjustType = diff > 0 ? "increase" : diff < 0 ? "decrease" : "match";

                // 단가 — 평균 단가, 아직 없으면(0) 상품에 적힌 매입단가
                var unitCost = stock.Cost;
                if (unitCost == 0m)
                {
                    unitCost = await _dbConnection.ExecuteScalarAsync<decimal?>(new CommandDefinition(
                        "SELECT purchase_price FROM items WHERE tenant_id = @TenantId AND item_id = @ItemId",
                        new { TenantId = tenantId, req.ItemId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false) ?? 0m;
                }

                // 3. 기록 표 — 차이가 없어도 「세어 봤다」를 남긴다.
                var adjustId = req.WorkId ?? Guid.NewGuid().ToString();
                const string logInsert = """
                    INSERT INTO stock_adjust_logs
                        (adjust_id, tenant_id, item_id, warehouse_id, before_qty, after_qty, adjust_qty,
                         before_cost, after_cost, reason, user_id, source_type, created_at)
                    VALUES
                        (@AdjustId, @TenantId, @ItemId, @WarehouseId, @BeforeQty, @AfterQty, @AdjustQty,
                         @UnitCost, @UnitCost, @Reason, @UserId, @SourceType, @CreatedAt)
                    """;
                await _dbConnection.ExecuteAsync(new CommandDefinition(logInsert, new
                {
                    AdjustId = adjustId,
                    TenantId = tenantId,
                    req.ItemId,
                    req.WarehouseId,
                    BeforeQty = currentQty,
                    AfterQty = req.ActualQty,
                    AdjustQty = diff,
                    UnitCost = unitCost,
                    Reason = reason,
                    UserId = userId,
                    SourceType = StockAdjustmentSource,
                    CreatedAt = now
                }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

                // 4. 차이가 있으면 stock_ledger INSERT (INSERT ONLY 원칙) + 재고 갱신 + 분개
                if (diff != 0)
                {
                    var amount = Math.Round(Math.Abs(diff) * unitCost, 2, MidpointRounding.AwayFromZero);
                    const string ledgerInsert = """
                        INSERT INTO stock_ledger
                            (tenant_id, item_id, warehouse_id, ledger_date, ym,
                             move_type, source_type, source_id, qty_in, qty_out, unit_cost, supply_amount, memo, created_by, created_at)
                        VALUES
                            (@TenantId, @ItemId, @WarehouseId, @LedgerDate, @Ym,
                             @MoveType, 'adjustment', @SourceId, @QtyIn, @QtyOut, @UnitCost, @SupplyAmount, @Memo, @CreatedBy, @CreatedAt)
                        """;
                    await _dbConnection.ExecuteAsync(new CommandDefinition(ledgerInsert, new
                    {
                        TenantId = tenantId,
                        req.ItemId,
                        req.WarehouseId,
                        LedgerDate = now,
                        Ym = now.ToString("yyyy-MM"),
                        MoveType = diff > 0 ? "in" : "out",
                        SourceId = adjustId,
                        QtyIn = diff > 0 ? Math.Abs(diff) : 0m,
                        QtyOut = diff < 0 ? Math.Abs(diff) : 0m,
                        UnitCost = unitCost,
                        SupplyAmount = amount,
                        Memo = reason,
                        CreatedBy = userId,
                        CreatedAt = now
                    }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

                    // item_stock 갱신 — 실 스키마는 current_qty / last_updated_at (available_qty, updated_at 없음).
                    // 봉합 (2026-06-22, 10차 ADJ-01 P2): 종전 plain UPDATE 는 (item,warehouse) 행이 없으면 0행 →
                    //   신규품 첫 실사조정 시 재고현황 미반영. TransferStock 도착측·매입·BOM 과 동일하게
                    //   INSERT ... ON DUPLICATE KEY UPDATE UPSERT 로 변경(UNIQUE: tenant_id,item_id,warehouse_id).
                    //   신규행이면 INSERT, 있으면 current_qty 를 실사수량으로 갱신.
                    const string updateStock = """
                        INSERT INTO item_stock (stock_id, tenant_id, item_id, warehouse_id, current_qty, avg_cost, last_updated_at)
                        VALUES (UUID(), @TenantId, @ItemId, @WarehouseId, @ActualQty, 0, @Now)
                        ON DUPLICATE KEY UPDATE
                            current_qty = @ActualQty,
                            last_updated_at = @Now
                        """;
                    await _dbConnection.ExecuteAsync(new CommandDefinition(updateStock, new
                    {
                        req.ActualQty,
                        Now = now,
                        TenantId = tenantId,
                        req.ItemId,
                        req.WarehouseId
                    }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

                    await AutoJournalHelper.RecordStockAdjustmentAsync(_dbConnection, tx, tenantId, adjustId, now,
                        req.ItemId, diff > 0, amount, userId, reason, ct).ConfigureAwait(false);
                }

                tx.Commit();
            }
            catch (Exception)
            {
                try { tx.Rollback(); } catch (Exception rbex) { Console.Error.WriteLine($"[StockService] rollback failed: {rbex.Message}"); }
                throw;
            }
        }

        // 5. 품목명·창고명 조회 후 결과 반환
        const string nameSql = """
            SELECT i.item_name AS ItemName, COALESCE(w.wh_name, '') AS WarehouseName
            FROM items i
            LEFT JOIN warehouses w ON w.warehouse_id = @WarehouseId AND w.tenant_id = @TenantId
            WHERE i.item_id = @ItemId AND i.tenant_id = @TenantId
            """;
        var names = await _dbConnection.QuerySingleOrDefaultAsync<(string ItemName, string WarehouseName)>(
            new CommandDefinition(nameSql, new { TenantId = tenantId, req.ItemId, req.WarehouseId }, cancellationToken: ct)).ConfigureAwait(false);

        // 감사로그 — 재고 실사 조정 (before_qty, actual_qty, diff 기록)
        var afterJson = $"{{\"item_id\":\"{req.ItemId}\",\"warehouse_id\":\"{req.WarehouseId}\",\"before_qty\":{currentQty},\"actual_qty\":{req.ActualQty},\"diff\":{diff},\"adjust_type\":\"{adjustType}\"}}";
        await _audit.LogAsync("adjust", "stock", req.ItemId, afterJson: afterJson,
            reason: string.IsNullOrWhiteSpace(req.Reason) ? null : reason, ct: ct);

        return new StockAdjustResultDto
        {
            ItemId = req.ItemId,
            ItemName = names.ItemName ?? string.Empty,
            WarehouseName = names.WarehouseName ?? string.Empty,
            BeforeQty = currentQty,
            ActualQty = req.ActualQty,
            DiffQty = diff,
            AdjustType = adjustType,
            AdjustedAt = now,
            Reason = reason
        };
    }

    /// <summary>재고 조정 이력 조회</summary>
    /// <remarks>
    /// 20261229 결함 51 — 새 실사는 기록 표에서, 그 전의 실사는 원장에서 읽는다(기록 표에 짝이 없는 줄만 — 두 번 안 보이게).
    /// 옛 실사는 그때 장부에 몇 개였는지 남아 있지 않아 장부 · 실사 수량이 빈 값이다.
    /// 상품과 안쪽으로 잇는 것은 지킨다 — 풀면 지운 상품의 옛 이력이 다시 보인다.
    /// </remarks>
    public async Task<List<StockAdjustResultDto>> GetAdjustHistoryAsync(string tenantId, DateTime? from, DateTime? to, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        const string sql = """
            SELECT h.ItemId, h.ItemName, h.WarehouseName, h.BeforeQty, h.ActualQty, h.DiffQty, h.AdjustType, h.AdjustedAt, h.Reason
            FROM (
                SELECT a.item_id AS ItemId, i.item_name AS ItemName,
                       COALESCE(w.wh_name, '') AS WarehouseName,
                       a.before_qty AS BeforeQty,
                       a.after_qty AS ActualQty,
                       a.adjust_qty AS DiffQty,
                       CASE WHEN a.adjust_qty > 0 THEN 'increase' WHEN a.adjust_qty < 0 THEN 'decrease' ELSE 'match' END AS AdjustType,
                       a.created_at AS AdjustedAt,
                       COALESCE(a.reason, '') AS Reason
                FROM stock_adjust_logs a
                JOIN items i ON i.item_id = a.item_id AND i.tenant_id = a.tenant_id
                LEFT JOIN warehouses w ON w.warehouse_id = a.warehouse_id AND w.tenant_id = a.tenant_id
                WHERE a.tenant_id = @TenantId
                  AND a.source_type = 'stock_adjustment'
                  AND (@From IS NULL OR a.created_at >= @From)
                  AND (@ToNext IS NULL OR a.created_at < @ToNext)
                UNION ALL
                SELECT l.item_id, i.item_name, COALESCE(w.wh_name, ''),
                       CAST(NULL AS DECIMAL(10,2)),
                       CAST(NULL AS DECIMAL(10,2)),
                       l.qty_in - l.qty_out,
                       CASE WHEN l.move_type = 'in' THEN 'increase' ELSE 'decrease' END,
                       CAST(l.ledger_date AS DATETIME(6)),
                       COALESCE(l.memo, '')
                FROM stock_ledger l
                JOIN items i ON i.item_id = l.item_id AND i.tenant_id = l.tenant_id
                LEFT JOIN warehouses w ON w.warehouse_id = l.warehouse_id AND w.tenant_id = l.tenant_id
                WHERE l.tenant_id = @TenantId
                  AND l.source_type = 'adjustment'
                  AND NOT EXISTS (SELECT 1 FROM stock_adjust_logs a WHERE a.adjust_id = l.source_id AND a.tenant_id = l.tenant_id)
                  AND (@From IS NULL OR l.ledger_date >= @From)
                  AND (@ToNext IS NULL OR l.ledger_date < @ToNext)
            ) h
            ORDER BY h.AdjustedAt DESC
            """;
        var rows = await _dbConnection.QueryAsync<StockAdjustResultDto>(
            new CommandDefinition(sql, new { TenantId = tenantId, From = from?.Date, ToNext = to?.Date.AddDays(1) }, cancellationToken: ct)).ConfigureAwait(false);
        return rows.ToList();
    }

    // ── 재고 이송 ──

    /// <summary>재고 이송 처리 (출고 + 입고 두 건 INSERT)</summary>
    public async Task TransferStockAsync(string tenantId, string userId, StockTransferRequest req, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        // 유효성 검사: 출발 창고와 도착 창고가 동일하면 안 됨
        if (req.FromWarehouseId == req.ToWarehouseId)
            throw new InvalidOperationException("출발 창고와 도착 창고가 동일합니다.");

        // 20261230 결함 91 — 받는 창고는 우리 회사가 지금 쓰는 창고여야 한다. 지운 창고로 보내면 재고가 다시 묶인다.
        //   보내는 창고는 지운 창고여도 된다(거기 남은 재고를 꺼내는 길이다).
        //   여기와 아래 수량 확인은 빠른 안내일 뿐이다. 그 사이 바뀔 수 있어 거래 안에서 잠그고 다시 본다(20261231).
        const string toOpenSql = "SELECT warehouse_id FROM warehouses WHERE tenant_id = @TenantId AND warehouse_id = @WarehouseId AND is_active = 1";
        const string toClosedMessage = "받는 창고가 삭제되었거나 없습니다. 창고를 다시 골라 주세요.";
        if (await _dbConnection.ExecuteScalarAsync<string?>(
                new CommandDefinition(toOpenSql, new { TenantId = tenantId, WarehouseId = req.ToWarehouseId }, cancellationToken: ct)).ConfigureAwait(false) is null)
            throw new InvalidOperationException(toClosedMessage);

        // 출발 창고 가용 수량 확인 — 실 스키마에 available_qty 없음 → current_qty 사용.
        const string checkSql = """
            SELECT COALESCE(current_qty, 0)
            FROM item_stock
            WHERE tenant_id = @TenantId AND item_id = @ItemId AND warehouse_id = @WarehouseId
            """;
        var availableQty = await _dbConnection.ExecuteScalarAsync<decimal>(
            new CommandDefinition(checkSql, new { TenantId = tenantId, req.ItemId, WarehouseId = req.FromWarehouseId }, cancellationToken: ct)).ConfigureAwait(false);

        if (availableQty < req.Qty) throw NotEnough(availableQty);

        InvalidOperationException NotEnough(decimal current)
            => new($"보내는 창고에 재고가 모자랍니다. 지금 {current:#,0.##}개, 옮기려는 수량 {req.Qty:#,0.##}개.");

        var now = BusinessDate.Now;
        var ym = now.ToString("yyyy-MM");

        // ── 트랜잭션 감싸기 (재고 정합성 보장 — 중간 실패 시 전체 롤백) ──
        // 출고+입고 stock_ledger 2건 + item_stock 2건 UPDATE를 원자적으로 묶는다.
        // 중간 실패 시 출발 창고만 차감되고 도착 창고에 안 들어가는 유령 재고 방지.
        using var tx = _dbConnection.BeginTransaction();
        try
        {
            // 20261230 결함 60 — 이송은 분개가 없어 분개 쪽 검사에 안 걸린다. 적기 전에 여기서 막는다.
            await ApprovalTriggerHelper.EnsureNotClosedAsync(_dbConnection, tx, tenantId, now, ct).ConfigureAwait(false);

            // 20261231 — 받는 창고를 나눠 잠그고 다시 본다. 지우는 중이면 끝나기를 기다린다. 잠그는 차례는 「창고 → 재고」로 확정 · 창고 지우기와 같다.
            if (await _dbConnection.ExecuteScalarAsync<string?>(new CommandDefinition(toOpenSql + " LOCK IN SHARE MODE",
                    new { TenantId = tenantId, WarehouseId = req.ToWarehouseId }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false) is null)
                throw new InvalidOperationException(toClosedMessage);

            // item_stock 두 줄 — 창고 번호순으로 바꾼다. 가→나와 나→가가 함께 와도 같은 줄부터 잡아 서로를 기다리지 않는다.
            if (string.CompareOrdinal(req.FromWarehouseId, req.ToWarehouseId) < 0)
            {
                await TakeFromAsync().ConfigureAwait(false);
                await PutToAsync().ConfigureAwait(false);
            }
            else
            {
                await PutToAsync().ConfigureAwait(false);
                await TakeFromAsync().ConfigureAwait(false);
            }

            // 보내는 창고 차감 — 그만큼 남아 있을 때만 뺀다. 함께 온 이송 · 판매 · 생산이 먼저 빼 갔으면 0줄이고, 전부 되돌아간다.
            async Task TakeFromAsync()
            {
                var arg = new { req.Qty, Now = now, TenantId = tenantId, req.ItemId, WarehouseId = req.FromWarehouseId };
                var taken = await _dbConnection.ExecuteAsync(new CommandDefinition(
                    """
                    UPDATE item_stock
                    SET current_qty = current_qty - @Qty, last_updated_at = @Now
                    WHERE tenant_id = @TenantId AND item_id = @ItemId AND warehouse_id = @WarehouseId
                      AND current_qty >= @Qty
                    """, arg, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
                if (taken == 0)
                    throw NotEnough(await _dbConnection.ExecuteScalarAsync<decimal?>(new CommandDefinition(
                        "SELECT current_qty FROM item_stock WHERE tenant_id = @TenantId AND item_id = @ItemId AND warehouse_id = @WarehouseId FOR UPDATE",
                        arg, transaction: tx, cancellationToken: ct)).ConfigureAwait(false) ?? 0m);
            }

            // 받는 창고 증가 (없으면 INSERT) — stock_id PK 필요, last_updated_at 사용
            Task<int> PutToAsync() => _dbConnection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO item_stock (stock_id, tenant_id, item_id, warehouse_id, current_qty, avg_cost, last_updated_at)
                VALUES (UUID(), @TenantId, @ItemId, @WarehouseId, @Qty, 0, @Now)
                ON DUPLICATE KEY UPDATE
                    current_qty = current_qty + @Qty,
                    last_updated_at = @Now
                """,
                new { TenantId = tenantId, req.ItemId, WarehouseId = req.ToWarehouseId, req.Qty, Now = now }, transaction: tx, cancellationToken: ct));

            // 이송 이벤트 하나의 sourceId 를 쓰고, ledger 2건(out+in)을 같은 id로 묶어 추적성 확보.
            var transferSourceId = req.WorkId ?? Guid.NewGuid().ToString();

            // stock_ledger: 출고 INSERT (실 스키마: source_id NOT NULL)
            const string outInsert = """
                INSERT INTO stock_ledger
                    (tenant_id, item_id, warehouse_id, ledger_date, ym,
                     move_type, source_type, source_id, qty_in, qty_out, memo, created_by, created_at)
                VALUES
                    (@TenantId, @ItemId, @WarehouseId, @LedgerDate, @Ym,
                     'out', 'transfer', @SourceId, 0, @Qty, @Memo, @CreatedBy, @CreatedAt)
                """;
            await _dbConnection.ExecuteAsync(new CommandDefinition(outInsert, new
            {
                TenantId = tenantId,
                req.ItemId,
                WarehouseId = req.FromWarehouseId,
                LedgerDate = now,
                Ym = ym,
                SourceId = transferSourceId,
                req.Qty,
                Memo = req.Memo ?? "재고 이송",
                CreatedBy = userId,
                CreatedAt = now
            }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

            // stock_ledger: 입고 INSERT
            const string inInsert = """
                INSERT INTO stock_ledger
                    (tenant_id, item_id, warehouse_id, ledger_date, ym,
                     move_type, source_type, source_id, qty_in, qty_out, memo, created_by, created_at)
                VALUES
                    (@TenantId, @ItemId, @WarehouseId, @LedgerDate, @Ym,
                     'in', 'transfer', @SourceId, @Qty, 0, @Memo, @CreatedBy, @CreatedAt)
                """;
            await _dbConnection.ExecuteAsync(new CommandDefinition(inInsert, new
            {
                TenantId = tenantId,
                req.ItemId,
                WarehouseId = req.ToWarehouseId,
                LedgerDate = now,
                Ym = ym,
                SourceId = transferSourceId,
                req.Qty,
                Memo = req.Memo ?? "재고 이송",
                CreatedBy = userId,
                CreatedAt = now
            }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

            tx.Commit();
        }
        catch (Exception)
        {
            try { tx.Rollback(); } catch (Exception rbex) { Console.Error.WriteLine($"[StockService] rollback failed: {rbex.Message}"); }
            throw;
        }

        // 감사로그 — 재고 이송 (from_warehouse → to_warehouse, qty 기록)
        var afterJson = $"{{\"item_id\":\"{req.ItemId}\",\"from_warehouse\":\"{req.FromWarehouseId}\",\"to_warehouse\":\"{req.ToWarehouseId}\",\"qty\":{req.Qty}}}";
        await _audit.LogAsync("transfer", "stock", req.ItemId, afterJson: afterJson, reason: req.Memo, ct: ct);
    }

    /// <summary>재고 이송 이력 조회</summary>
    public async Task<List<StockTransferDto>> GetTransferHistoryAsync(string tenantId, DateTime? from, DateTime? to, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        // 이송 IN/OUT 짝은 source_id 로 매칭(이송 1건 = 같은 source_id 의 out+in 2행).
        //   (주석 정정 2026-06-22 8차 DB-P0-01-REGRESS: stock_ledger 에 created_by/created_at 컬럼이
        //    출하DDL에 추가됨.)
        //   20261230 결함 89 — 옮긴 사람 = 그 계정의 사원 이름, 사원이 없으면 사용자 이름. 안 적힌 옛 줄은 빈칸.
        const string sql = """
            SELECT l.ledger_id AS LedgerId, l.ledger_date AS TransferDate,
                   i.item_name AS ItemName, COALESCE(i.spec, '') AS Spec,
                   COALESCE(wf.wh_name, '') AS FromWarehouse,
                   COALESCE(wt.wh_name, '') AS ToWarehouse,
                   l.qty_out AS Qty, l.memo AS Memo,
                   COALESCE(NULLIF(e.emp_name, ''), NULLIF(u.user_name, ''), '') AS CreatedBy
            FROM stock_ledger l
            JOIN items i ON i.item_id = l.item_id AND i.tenant_id = l.tenant_id
            LEFT JOIN warehouses wf ON wf.warehouse_id = l.warehouse_id AND wf.tenant_id = l.tenant_id
            LEFT JOIN stock_ledger l2 ON l2.tenant_id = l.tenant_id
                AND l2.source_type = 'transfer' AND l2.move_type = 'in'
                AND l2.source_id = l.source_id
            LEFT JOIN warehouses wt ON wt.warehouse_id = l2.warehouse_id AND wt.tenant_id = l2.tenant_id
            LEFT JOIN employees e ON e.user_id = l.created_by AND e.tenant_id = l.tenant_id
            LEFT JOIN users u ON u.user_id = l.created_by AND u.tenant_id = l.tenant_id
            WHERE l.tenant_id = @TenantId
              AND l.source_type = 'transfer'
              AND l.move_type = 'out'
              AND (@From IS NULL OR l.ledger_date >= @From)
              AND (@To IS NULL OR l.ledger_date <= @To)
            ORDER BY l.ledger_date DESC, l.ledger_id DESC
            """;
        var rows = await _dbConnection.QueryAsync<StockTransferDto>(
            new CommandDefinition(sql, new { TenantId = tenantId, From = from, To = to }, cancellationToken: ct)).ConfigureAwait(false);
        return rows.ToList();
    }

    // ── 창고 분리 현황 ──

    /// <summary>창고별 재고 현황 (자사/위탁 분리)</summary>
    public async Task<List<WarehouseSplitDto>> GetWarehouseSplitAsync(string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        // 결함 90: 재고현황과 같은 식 · 같은 상품 범위 · 같은 금액(판매단가)으로 센다.
        //   지운 창고도 재고가 남아 있으면 보인다 — 물건은 거기 있으므로 숨기면 합계가 실제와 다르다.
        const string sql = $"""
            SELECT k.warehouse_id AS WarehouseId, COALESCE(w.wh_code, '') AS WhCode,
                   {StockQty.WarehouseLabel} AS WhName,
                   COALESCE(w.wh_type, 'normal') AS WhType, COALESCE(w.location, '') AS Location,
                   CASE WHEN w.is_active = 0 THEN 1 ELSE 0 END AS IsDeleted,
                   COUNT(DISTINCT CASE WHEN v.qty <> 0 THEN v.item_id END) AS ItemCount,
                   COALESCE(SUM(v.qty), 0) AS TotalQty,
                   COALESCE(SUM(v.qty * v.sale_price), 0) AS TotalValue
            FROM (
                SELECT warehouse_id FROM warehouses WHERE tenant_id = @TenantId AND is_active = 1
                UNION
                SELECT warehouse_id FROM item_stock WHERE tenant_id = @TenantId AND current_qty <> 0
            ) k
            LEFT JOIN warehouses w ON w.warehouse_id = k.warehouse_id AND w.tenant_id = @TenantId
            LEFT JOIN (
                SELECT s.warehouse_id, s.item_id, s.qty, COALESCE(i.sale_price, 0) AS sale_price
                FROM ({StockQty.NowByItemWarehouse}) s
                JOIN items i ON i.tenant_id = s.tenant_id AND i.item_id = s.item_id
                LEFT JOIN ({StockQty.NowByItem}) q ON q.tenant_id = i.tenant_id AND q.item_id = i.item_id
                WHERE {StockQty.Visible}
            ) v ON v.warehouse_id = k.warehouse_id
            GROUP BY k.warehouse_id, w.warehouse_id, w.wh_code, w.wh_name, w.wh_type, w.location, w.is_active
            HAVING w.is_active = 1 OR ItemCount > 0
            ORDER BY IsDeleted, w.wh_type, w.wh_code
            """;
        var rows = await _dbConnection.QueryAsync<WarehouseSplitDto>(
            new CommandDefinition(sql, new { TenantId = tenantId }, cancellationToken: ct)).ConfigureAwait(false);
        return rows.ToList();
    }

    /// <summary>DB 연결 열기 헬퍼</summary>
    private async Task EnsureOpenAsync(CancellationToken ct)
    {
        if (_dbConnection.State != ConnectionState.Open)
        {
            if (_dbConnection is System.Data.Common.DbConnection c)
                await c.OpenAsync(ct).ConfigureAwait(false);
            else
                _dbConnection.Open();
        }
    }
}
