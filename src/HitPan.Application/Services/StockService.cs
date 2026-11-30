using System.Data;
using Dapper;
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

        var currentYm = DateTime.UtcNow.ToString("yyyy-MM");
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

    /// <summary>재고 실사 조정 처리</summary>
    public async Task<StockAdjustResultDto> AdjustStockAsync(string tenantId, string userId, StockAdjustRequest req, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        // 🔴 후7 · 후9 W1(작업지시서 20261129작 · 설계 §3 · §4-1) — 첫 읽기 · 쓰기 · 접속기록 전에 막는다.
        //   ① 모양(빈 · 공백 · 앞뒤 공백) ② 품목 = 이 회사 품목(ItemTenantGuard 재사용) ③ 창고 = 이 회사 · 활성 창고.
        //   트랜잭션 열기 전이라 tx = null · 테넌트 값 = 인자(JWT · 헌법 #2).
        RejectBlankOrPadded(req.ItemId, ItemTenantGuard.NotThisTenantItemMessage);
        RejectBlankOrPadded(req.WarehouseId, WarehouseTenantGuard.NotUsableWarehouseMessage);
        await ItemTenantGuard.EnsureItemsBelongToTenantAsync(
            _dbConnection, tenantId, new[] { req.ItemId }, null, ct).ConfigureAwait(false);
        await WarehouseTenantGuard.EnsureWarehousesUsableAsync(
            _dbConnection, tenantId, new[] { req.WarehouseId }, null, ct).ConfigureAwait(false);

        // 1. 현재 장부 수량 조회
        const string qtySQL = """
            SELECT COALESCE(current_qty, 0)
            FROM item_stock
            WHERE tenant_id = @TenantId AND item_id = @ItemId AND warehouse_id = @WarehouseId
            """;
        var currentQty = await _dbConnection.ExecuteScalarAsync<decimal>(
            new CommandDefinition(qtySQL, new { TenantId = tenantId, req.ItemId, req.WarehouseId }, cancellationToken: ct)).ConfigureAwait(false);

        // 2. 차이 계산
        var diff = req.ActualQty - currentQty;
        var adjustType = diff > 0 ? "increase" : diff < 0 ? "decrease" : "match";
        var now = DateTime.UtcNow;

        // 3. 차이가 있으면 stock_ledger INSERT (INSERT ONLY 원칙)
        if (diff != 0)
        {
            // ── 트랜잭션 감싸기 (재고 정합성 보장 — 중간 실패 시 전체 롤백) ──
            // stock_ledger INSERT + item_stock UPDATE를 원자적으로 묶어 부분 실패로 인한 불일치 방지
            using var tx = _dbConnection.BeginTransaction();
            try
            {
                // stock_ledger 실 스키마: source_id NOT NULL. 실사조정은 원본 전표가 없으므로
                // 조정 이벤트 자체에 GUID를 부여해 추적성 확보(INSERT ONLY 원칙 §3과 일관).
                var adjustSourceId = Guid.NewGuid().ToString();
                const string ledgerInsert = """
                    INSERT INTO stock_ledger
                        (tenant_id, item_id, warehouse_id, ledger_date, ym,
                         move_type, source_type, source_id, qty_in, qty_out, memo, created_by, created_at)
                    VALUES
                        (@TenantId, @ItemId, @WarehouseId, @LedgerDate, @Ym,
                         @MoveType, 'adjustment', @SourceId, @QtyIn, @QtyOut, @Memo, @CreatedBy, @CreatedAt)
                    """;
                await _dbConnection.ExecuteAsync(new CommandDefinition(ledgerInsert, new
                {
                    TenantId = tenantId,
                    req.ItemId,
                    req.WarehouseId,
                    LedgerDate = now,
                    Ym = now.ToString("yyyy-MM"),
                    MoveType = diff > 0 ? "in" : "out",
                    SourceId = adjustSourceId,
                    QtyIn = diff > 0 ? Math.Abs(diff) : 0m,
                    QtyOut = diff < 0 ? Math.Abs(diff) : 0m,
                    Memo = req.Reason ?? "재고 실사 조정",
                    CreatedBy = userId,
                    CreatedAt = now
                }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

                // 4. item_stock 갱신 — 실 스키마는 current_qty / last_updated_at (available_qty, updated_at 없음).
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
        await _audit.LogAsync("adjust", "stock", req.ItemId, afterJson: afterJson, reason: req.Reason, ct: ct);

        return new StockAdjustResultDto
        {
            ItemId = req.ItemId,
            ItemName = names.ItemName ?? string.Empty,
            WarehouseName = names.WarehouseName ?? string.Empty,
            BeforeQty = currentQty,
            ActualQty = req.ActualQty,
            DiffQty = diff,
            AdjustType = adjustType,
            AdjustedAt = now
        };
    }

    /// <summary>재고 조정 이력 조회</summary>
    public async Task<List<StockAdjustResultDto>> GetAdjustHistoryAsync(string tenantId, DateTime? from, DateTime? to, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        const string sql = """
            SELECT l.item_id AS ItemId, i.item_name AS ItemName,
                   COALESCE(w.wh_name, '') AS WarehouseName,
                   0 AS BeforeQty,
                   CASE WHEN l.move_type = 'in' THEN l.qty_in ELSE -l.qty_out END AS DiffQty,
                   CASE WHEN l.move_type = 'in' THEN l.qty_in ELSE l.qty_out END AS ActualQty,
                   CASE WHEN l.move_type = 'in' THEN 'increase' ELSE 'decrease' END AS AdjustType,
                   l.ledger_date AS AdjustedAt
            FROM stock_ledger l
            JOIN items i ON i.item_id = l.item_id AND i.tenant_id = l.tenant_id
            LEFT JOIN warehouses w ON w.warehouse_id = l.warehouse_id AND w.tenant_id = l.tenant_id
            WHERE l.tenant_id = @TenantId
              AND l.source_type = 'adjustment'
              AND (@From IS NULL OR l.ledger_date >= @From)
              AND (@To IS NULL OR l.ledger_date <= @To)
            ORDER BY l.ledger_date DESC
            """;
        var rows = await _dbConnection.QueryAsync<StockAdjustResultDto>(
            new CommandDefinition(sql, new { TenantId = tenantId, From = from, To = to }, cancellationToken: ct)).ConfigureAwait(false);
        return rows.ToList();
    }

    // ── 재고 이송 ──

    /// <summary>재고 이송 처리 (출고 + 입고 두 건 INSERT)</summary>
    public async Task TransferStockAsync(string tenantId, string userId, StockTransferRequest req, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        // 유효성 검사: 출발 창고와 도착 창고가 동일하면 안 됨
        // ⬛ 덧 (2026-11-30 고침 10 ③, 외부 회신 1회차 ⒝): C# 문자열 `==` 는 대소문자를 가려 WH-A / wh-a 가 지나갔다.
        //   아래 창고 관문도 같은 창고를 대소문자 무시로 하나로 뭉개(콜레이션과 셈 맞추기) 셈이 맞아 통과한다
        //   ⇒ 「막는 장치가 둘」이 아니라 둘이 같은 눈을 감은 자리였다. 여기서 콜레이션과 같은 셈으로 본다.
        //   🔴 뿌리 고침(관문을 SELECT warehouse_id 로 바꿔 마스터 표기로 치환해 저장)은 **범위 밖**이다 —
        //     관문 반환 꼴이 바뀌어 호출처 12곳과 게이트 시험 11줄이 걸린다(지시서 §4 · 별건 행).
        if (string.Equals(req.FromWarehouseId, req.ToWarehouseId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("출발 창고와 도착 창고가 동일합니다.");

        // 🔴 후7 · 후9 W2 · W3(작업지시서 20261129작 · 설계 §3 · §4-1) — 출발 가용 조회 · 쓰기 · 접속기록 전에 막는다.
        //   ① 모양(빈 · 공백 · 앞뒤 공백) ② 품목 = 이 회사 품목(간접 차단에 기대지 않음 · 후7 X2)
        //   ③ 출발 · 도착 창고를 한 호출로 = 이 회사 · 활성 창고. tx = null(트랜잭션 열기 전) · 테넌트 값 = 인자(헌법 #2).
        RejectBlankOrPadded(req.ItemId, ItemTenantGuard.NotThisTenantItemMessage);
        RejectBlankOrPadded(req.FromWarehouseId, WarehouseTenantGuard.NotUsableWarehouseMessage);
        RejectBlankOrPadded(req.ToWarehouseId, WarehouseTenantGuard.NotUsableWarehouseMessage);
        await ItemTenantGuard.EnsureItemsBelongToTenantAsync(
            _dbConnection, tenantId, new[] { req.ItemId }, null, ct).ConfigureAwait(false);
        await WarehouseTenantGuard.EnsureWarehousesUsableAsync(
            _dbConnection, tenantId, new[] { req.FromWarehouseId, req.ToWarehouseId }, null, ct).ConfigureAwait(false);

        // 출발 창고 가용 수량 확인 — 실 스키마에 available_qty 없음 → current_qty 사용.
        const string checkSql = """
            SELECT COALESCE(current_qty, 0)
            FROM item_stock
            WHERE tenant_id = @TenantId AND item_id = @ItemId AND warehouse_id = @WarehouseId
            """;
        var availableQty = await _dbConnection.ExecuteScalarAsync<decimal>(
            new CommandDefinition(checkSql, new { TenantId = tenantId, req.ItemId, WarehouseId = req.FromWarehouseId }, cancellationToken: ct)).ConfigureAwait(false);

        if (availableQty < req.Qty)
            throw new InvalidOperationException($"출발 창고 가용 수량 부족 (가용: {availableQty}, 요청: {req.Qty})");

        var now = DateTime.UtcNow;
        var ym = now.ToString("yyyy-MM");

        // ── 트랜잭션 감싸기 (재고 정합성 보장 — 중간 실패 시 전체 롤백) ──
        // 출고+입고 stock_ledger 2건 + item_stock 2건 UPDATE를 원자적으로 묶는다.
        // 중간 실패 시 출발 창고만 차감되고 도착 창고에 안 들어가는 유령 재고 방지.
        using var tx = _dbConnection.BeginTransaction();
        try
        {
            // 이송 이벤트 하나의 sourceId 를 쓰고, ledger 2건(out+in)을 같은 id로 묶어 추적성 확보.
            var transferSourceId = Guid.NewGuid().ToString();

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

            // item_stock: 출발 창고 차감 (실 스키마: available_qty/updated_at 없음)
            const string updateFrom = """
                UPDATE item_stock
                SET current_qty = current_qty - @Qty, last_updated_at = @Now
                WHERE tenant_id = @TenantId AND item_id = @ItemId AND warehouse_id = @WarehouseId
                """;
            await _dbConnection.ExecuteAsync(new CommandDefinition(updateFrom, new
            {
                req.Qty, Now = now, TenantId = tenantId, req.ItemId, WarehouseId = req.FromWarehouseId
            }, transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

            // item_stock: 도착 창고 증가 (없으면 INSERT) — stock_id PK 필요, last_updated_at 사용
            const string upsertTo = """
                INSERT INTO item_stock (stock_id, tenant_id, item_id, warehouse_id, current_qty, avg_cost, last_updated_at)
                VALUES (UUID(), @TenantId, @ItemId, @WarehouseId, @Qty, 0, @Now)
                ON DUPLICATE KEY UPDATE
                    current_qty = current_qty + @Qty,
                    last_updated_at = @Now
                """;
            await _dbConnection.ExecuteAsync(new CommandDefinition(upsertTo, new
            {
                TenantId = tenantId, req.ItemId, WarehouseId = req.ToWarehouseId, req.Qty, Now = now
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
        //    출하DDL에 추가됨. 이 쿼리는 이력 표시에 작성자를 안 쓰므로 '' AS CreatedBy 유지 — 동작 불변.)
        const string sql = """
            SELECT l.ledger_id AS LedgerId, l.ledger_date AS TransferDate,
                   i.item_name AS ItemName, COALESCE(i.spec, '') AS Spec,
                   COALESCE(wf.wh_name, '') AS FromWarehouse,
                   COALESCE(wt.wh_name, '') AS ToWarehouse,
                   l.qty_out AS Qty, l.memo AS Memo, '' AS CreatedBy
            FROM stock_ledger l
            JOIN items i ON i.item_id = l.item_id AND i.tenant_id = l.tenant_id
            LEFT JOIN warehouses wf ON wf.warehouse_id = l.warehouse_id AND wf.tenant_id = l.tenant_id
            LEFT JOIN stock_ledger l2 ON l2.tenant_id = l.tenant_id
                AND l2.source_type = 'transfer' AND l2.move_type = 'in'
                AND l2.source_id = l.source_id
            LEFT JOIN warehouses wt ON wt.warehouse_id = l2.warehouse_id AND wt.tenant_id = l2.tenant_id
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

        const string sql = """
            SELECT w.warehouse_id AS WarehouseId, w.wh_code AS WhCode, w.wh_name AS WhName,
                   COALESCE(w.wh_type, 'normal') AS WhType, COALESCE(w.location, '') AS Location,
                   COUNT(DISTINCT s.item_id) AS ItemCount,
                   COALESCE(SUM(s.current_qty), 0) AS TotalQty,
                   COALESCE(SUM(s.current_qty * s.avg_cost), 0) AS TotalValue
            FROM warehouses w
            LEFT JOIN item_stock s ON s.warehouse_id = w.warehouse_id AND s.tenant_id = w.tenant_id
            WHERE w.tenant_id = @TenantId AND w.is_active = 1
            GROUP BY w.warehouse_id, w.wh_code, w.wh_name, w.wh_type, w.location
            ORDER BY w.wh_type, w.wh_code
            """;
        var rows = await _dbConnection.QueryAsync<WarehouseSplitDto>(
            new CommandDefinition(sql, new { TenantId = tenantId }, cancellationToken: ct)).ConfigureAwait(false);
        return rows.ToList();
    }

    /// <summary>DB 연결 열기 헬퍼</summary>
    /// <summary>
    /// 🔴 후7 · 후9 모양 검사(설계 §3-1) — 빈 · 공백만 · 앞뒤 공백이 붙은 id 는 거절한다(자르지 않음 · K3 (가)).
    /// 서비스 직접 호출은 모델 바인딩을 지나지 않으므로 암묵 <c>[Required]</c> 에 기대지 않는다(F-7).
    /// 공용 함수는 빈 칸을 「서버 기본창고 길」 로 빼므로, 빈 칸 길이 없는 재고 조정 · 이관은 여기서 먼저 거절한다.
    /// </summary>
    private static void RejectBlankOrPadded(string? id, string message)
    {
        if (string.IsNullOrWhiteSpace(id) || id != id.Trim())
        {
            throw new InvalidOperationException(message);
        }
    }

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
