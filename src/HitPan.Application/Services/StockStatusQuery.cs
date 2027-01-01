using System.Data;
using Dapper;
using HitPan.Application.Common;
using HitPan.Application.DTOs.Report;
using HitPan.Application.Interfaces;

namespace HitPan.Application.Services;

/// <summary>
/// 재고현황 7종 조회다(결함 88 · 92).
/// 「지금 몇 개」는 <see cref="StockQty"/> 한 식, 「그 기간에 몇 개」는 수불 원장 한 식으로만 센다.
/// </summary>
public sealed class StockStatusQuery : IStockStatusQuery
{
    private readonly IDbConnection _db;

    public StockStatusQuery(IDbConnection db)
    {
        _db = db;
    }

    /// <inheritdoc />
    public async Task<List<StockStatusRow>> GetAsync(
        string viewType, string tenantId, string? keyword = null,
        DateTime? from = null, DateTime? to = null, int? year = null,
        CancellationToken ct = default)
    {
        var today = BusinessDate.Today;
        var y = year is >= 1900 and <= 9998 ? year.Value : today.Year;
        var args = new
        {
            TenantId = tenantId,
            Keyword = string.IsNullOrWhiteSpace(keyword) ? null : keyword.Trim(),
            From = (from ?? new DateTime(today.Year, today.Month, 1)).Date,
            To = (to ?? today).Date,
            YearFrom = new DateTime(y, 1, 1),
            YearTo = new DateTime(y, 12, 31),
            Today = today,
            Since = today.AddMonths(-6)
        };

        if (viewType == "monthly-io")
        {
            var flows = await _db.QueryAsync<MonthFlow>(
                new CommandDefinition(MonthlySql, args, cancellationToken: ct)).ConfigureAwait(false);
            return ToYearRows(flows);
        }

        var sql = viewType switch
        {
            "warehouse" => WarehouseSql,
            "optimal" => OptimalSql,
            "safety" => SafetySql,
            "dead-stock" => DeadSql,
            "loss-rate" => LossSql,
            _ => PeriodSql
        };
        var rows = await _db.QueryAsync<StockStatusRow>(
            new CommandDefinition(sql, args, cancellationToken: ct)).ConfigureAwait(false);
        return rows.ToList();
    }

    // ── 모든 유형이 함께 쓰는 조각 ──

    private const string Head = $"""
        i.item_id AS ItemId, i.item_name AS ItemName,
               CASE WHEN i.is_active = 0 THEN 1 ELSE 0 END AS IsStopped,
               COALESCE(i.is_deleted, 0) AS IsDeleted,
               CASE WHEN {StockQty.IsShort} THEN 1 ELSE 0 END AS IsShort,
               {StockQty.SafetyValue} AS SafetyQty
        """;

    private const string FromItems = $"""
        FROM items i
        LEFT JOIN ({StockQty.NowByItem}) q ON q.tenant_id = i.tenant_id AND q.item_id = i.item_id
        """;

    private const string Where = $"""
        WHERE i.tenant_id = @TenantId
          AND {StockQty.Visible}
          AND (@Keyword IS NULL OR i.item_name LIKE CONCAT('%', @Keyword, '%'))
        """;

    // ── 유형별 ──

    // 기간별: 기초 + 들어옴 − 나감 = 기말. 창고 사이 이송은 양쪽이 같아 들어옴 · 나감에서 빼도 기말은 그대로다.
    private const string PeriodSql = $"""
        SELECT {Head},
               COALESCE(q.qty, 0) AS NowQty,
               COALESCE(l.open_qty, 0) AS OpenQty,
               COALESCE(l.in_qty, 0) AS InQty,
               COALESCE(l.out_qty, 0) AS OutQty,
               COALESCE(l.close_qty, 0) AS CloseQty,
               COALESCE(l.close_qty, 0) * COALESCE(i.sale_price, 0) AS Amount
        {FromItems}
        LEFT JOIN (
            SELECT tenant_id, item_id,
                   SUM(CASE WHEN ledger_date < @From THEN qty_in - qty_out ELSE 0 END) AS open_qty,
                   SUM(CASE WHEN ledger_date >= @From AND source_type <> 'transfer' THEN qty_in ELSE 0 END) AS in_qty,
                   SUM(CASE WHEN ledger_date >= @From AND source_type <> 'transfer' THEN qty_out ELSE 0 END) AS out_qty,
                   SUM(qty_in - qty_out) AS close_qty
            FROM stock_ledger
            WHERE tenant_id = @TenantId AND ledger_date <= @To
            GROUP BY tenant_id, item_id
        ) l ON l.tenant_id = i.tenant_id AND l.item_id = i.item_id
        {Where}
        ORDER BY i.item_name, i.item_id
        """;

    private const string WarehouseSql = $"""
        SELECT {Head},
               {StockQty.WarehouseLabel} AS WarehouseName,
               s.qty AS NowQty,
               s.qty * COALESCE(i.sale_price, 0) AS Amount
        {FromItems}
        JOIN ({StockQty.NowByItemWarehouse}) s ON s.tenant_id = i.tenant_id AND s.item_id = i.item_id
        LEFT JOIN warehouses w ON w.tenant_id = s.tenant_id AND w.warehouse_id = s.warehouse_id
        {Where}
        ORDER BY WarehouseName, s.warehouse_id, i.item_name, i.item_id
        """;

    private const string OptimalSql = $"""
        SELECT {Head},
               COALESCE(q.qty, 0) AS NowQty,
               COALESCE(q.qty, 0) - {StockQty.SafetyValue} AS GapQty
        {FromItems}
        {Where}
        ORDER BY GapQty, i.item_name, i.item_id
        """;

    // 안전재고: 모자란 것과, 안전재고를 안 정했어도 수량이 없는 것.
    private const string SafetySql = $"""
        SELECT {Head},
               COALESCE(q.qty, 0) AS NowQty,
               GREATEST({StockQty.SafetyValue} - COALESCE(q.qty, 0), 0) AS ShortQty
        {FromItems}
        {Where}
          AND ({StockQty.IsShort} OR COALESCE(q.qty, 0) <= 0)
        ORDER BY ShortQty DESC, i.item_name, i.item_id
        """;

    // 사장재고: 6개월 전에도 있었고, 그 뒤 판매로도 조립 자재로도 나가지 않은 것.
    //   취소 · 반품은 나간 수량에서 뺀다. 이송과 실사는 나간 것으로 치지 않는다.
    private const string DeadSql = $"""
        SELECT {Head},
               q.qty AS NowQty,
               o.last_out AS LastOutDate,
               DATEDIFF(@Today, o.last_out) AS IdleDays,
               q.qty * COALESCE(i.sale_price, 0) AS Amount
        {FromItems}
        JOIN (
            SELECT tenant_id, item_id
            FROM stock_ledger
            WHERE tenant_id = @TenantId
            GROUP BY tenant_id, item_id
            HAVING SUM(CASE WHEN ledger_date <= @Since THEN qty_in - qty_out ELSE 0 END) > 0
               AND SUM(CASE WHEN ledger_date > @Since AND source_type IN
                              ('sales_delivery', 'sales_cancel', 'sales_return', 'sales_return_cancel')
                            THEN qty_out - qty_in ELSE 0 END) <= 0
               AND SUM(CASE WHEN ledger_date > @Since AND
                              (source_type IN ('bom_explosion', 'bom_explosion_cancel')
                               OR (source_type = 'bom_production' AND qty_out > 0)
                               OR (source_type = 'bom_disassemble' AND qty_in > 0))
                            THEN qty_out - qty_in ELSE 0 END) <= 0
        ) d ON d.tenant_id = i.tenant_id AND d.item_id = i.item_id
        LEFT JOIN (
            SELECT x.tenant_id, x.item_id, MAX(x.ledger_date) AS last_out
            FROM stock_ledger x
            WHERE x.tenant_id = @TenantId AND x.qty_out > 0
              AND x.source_type IN ('sales_delivery', 'bom_explosion', 'bom_production')
              AND NOT EXISTS (SELECT 1 FROM stock_ledger c
                               WHERE c.tenant_id = x.tenant_id AND c.source_id = x.source_id AND c.item_id = x.item_id
                                 AND c.source_type IN ('sales_cancel', 'bom_explosion_cancel'))
            GROUP BY x.tenant_id, x.item_id
        ) o ON o.tenant_id = i.tenant_id AND o.item_id = i.item_id
        {Where}
          AND q.qty > 0
        ORDER BY (o.last_out IS NULL) DESC, o.last_out, i.item_name, i.item_id
        """;

    // 로스율 = 실사에서 모자란 수량 ÷ 실사할 때 적힌 앞 수량(CTO 조건).
    //   원장 줄에서 출발해 기록 표로 잇는다. 기록 표는 초기화 때도 남으므로 거기서 출발하면 옛 기록이 섞인다.
    //   앞 수량이 안 적힌 옛 실사는 나눌 수가 없어 세지 않는다(화면에 그렇게 적는다).
    private const string LossSql = $"""
        SELECT {Head},
               COALESCE(q.qty, 0) AS NowQty,
               x.book_qty AS BookQty,
               x.loss_qty AS LossQty,
               CASE WHEN x.book_qty > 0 THEN ROUND(x.loss_qty / x.book_qty * 100, 1) ELSE 0 END AS LossRate
        {FromItems}
        JOIN (
            SELECT l.tenant_id, l.item_id, SUM(a.before_qty) AS book_qty, SUM(l.qty_out) AS loss_qty
            FROM stock_ledger l
            JOIN stock_adjust_logs a ON a.tenant_id = l.tenant_id AND a.adjust_id = l.source_id AND a.item_id = l.item_id
            WHERE l.tenant_id = @TenantId AND l.source_type = 'adjustment' AND l.qty_out > 0
            GROUP BY l.tenant_id, l.item_id
        ) x ON x.tenant_id = i.tenant_id AND x.item_id = i.item_id
        {Where}
        ORDER BY LossRate DESC, i.item_name, i.item_id
        """;

    private const string MonthlySql = $"""
        SELECT {Head},
               COALESCE(q.qty, 0) AS NowQty,
               l.mon AS Mon, l.in_qty AS MonIn, l.out_qty AS MonOut
        {FromItems}
        JOIN (
            SELECT tenant_id, item_id, MONTH(ledger_date) AS mon, SUM(qty_in) AS in_qty, SUM(qty_out) AS out_qty
            FROM stock_ledger
            WHERE tenant_id = @TenantId AND source_type <> 'transfer'
              AND ledger_date BETWEEN @YearFrom AND @YearTo
            GROUP BY tenant_id, item_id, MONTH(ledger_date)
        ) l ON l.tenant_id = i.tenant_id AND l.item_id = i.item_id
        {Where}
        ORDER BY i.item_name, i.item_id, l.mon
        """;

    private sealed class MonthFlow : StockStatusRow
    {
        public int Mon { get; set; }
        public decimal MonIn { get; set; }
        public decimal MonOut { get; set; }
    }

    /// <summary>품목 · 달 줄을 품목 한 줄(12칸)로 모은다.</summary>
    private static List<StockStatusRow> ToYearRows(IEnumerable<MonthFlow> flows)
    {
        var rows = new List<StockStatusRow>();
        foreach (var item in flows.GroupBy(f => f.ItemId))
        {
            var first = item.First();
            var row = new StockStatusRow
            {
                ItemId = first.ItemId,
                ItemName = first.ItemName,
                IsStopped = first.IsStopped,
                IsDeleted = first.IsDeleted,
                IsShort = first.IsShort,
                SafetyQty = first.SafetyQty,
                NowQty = first.NowQty,
                MonthIn = new decimal[12],
                MonthOut = new decimal[12]
            };
            foreach (var f in item)
            {
                row.MonthIn[f.Mon - 1] = f.MonIn;
                row.MonthOut[f.Mon - 1] = f.MonOut;
            }
            row.InQty = row.MonthIn.Sum();
            row.OutQty = row.MonthOut.Sum();
            rows.Add(row);
        }
        return rows;
    }
}
