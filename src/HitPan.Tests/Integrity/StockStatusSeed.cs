using Dapper;
using HitPan.Application.Common;
using MySqlConnector;

namespace HitPan.Tests.Integrity;

/// <summary>재고현황 · 창고분리 시험이 함께 쓰는 씨앗(결함 88 · 90 · 92). 사례마다 회사 번호가 새것이라 서로 안 섞인다.</summary>
internal sealed class StockStatusSeed(MySqlConnection db) : IAsyncDisposable
{
    public MySqlConnection Db { get; } = db;
    public string T { get; } = Guid.NewGuid().ToString();
    public static DateTime Today => BusinessDate.Today;

    public static async Task<StockStatusSeed> OpenAsync(LegacyBalanceMatchDbFixture fx)
    {
        var db = new MySqlConnection(fx.DbConnString());
        await db.OpenAsync();
        return new StockStatusSeed(db);
    }

    public ValueTask DisposeAsync() => Db.DisposeAsync();

    public async Task<string> ItemAsync(string name, decimal safety = 0, decimal price = 0, bool active = true, bool deleted = false)
    {
        var id = Guid.NewGuid().ToString();
        await Db.ExecuteAsync("""
            INSERT INTO items (item_id, tenant_id, item_code, item_name, item_type, unit, sale_price, safety_stock, safe_stock,
                               is_active, is_deleted, created_at, updated_at)
            VALUES (@Id, @T, LEFT(@Id, 30), @Name, 'product', 'EA', @Price, @Safety, @Safety, @Active, @Deleted, NOW(6), NOW(6))
            """, new { Id = id, T, Name = name, Price = price, Safety = safety, Active = active, Deleted = deleted });
        return id;
    }

    public async Task<string> WarehouseAsync(string name, string type = "자사창고", bool active = true)
    {
        var id = Guid.NewGuid().ToString();
        await Db.ExecuteAsync("""
            INSERT INTO warehouses (warehouse_id, tenant_id, wh_code, wh_name, wh_type, is_active, created_at, updated_at)
            VALUES (@Id, @T, LEFT(@Id, 20), @Name, @Type, @Active, NOW(6), NOW(6))
            """, new { Id = id, T, Name = name, Type = type, Active = active });
        return id;
    }

    /// <summary>원장 한 줄과 재고 줄을 함께 적는다 — 제품이 하는 것과 같은 짝.</summary>
    public async Task MoveAsync(string item, string wh, decimal qty, string source, DateTime date, string? sourceId = null)
    {
        await Db.ExecuteAsync("""
            INSERT INTO stock_ledger (tenant_id, item_id, warehouse_id, ledger_date, ym, move_type, source_type, source_id, qty_in, qty_out)
            VALUES (@T, @I, @W, @D, DATE_FORMAT(@D, '%Y-%m'), @M, @S, @Sid, GREATEST(@Q, 0), GREATEST(-@Q, 0));
            INSERT INTO item_stock (stock_id, tenant_id, item_id, warehouse_id, current_qty) VALUES (UUID(), @T, @I, @W, @Q)
            ON DUPLICATE KEY UPDATE current_qty = current_qty + @Q;
            """, new
        {
            T, I = item, W = wh, Q = qty, D = date, M = qty > 0 ? "in" : "out", S = source,
            Sid = sourceId ?? Guid.NewGuid().ToString()
        });
    }

    /// <summary>실사 — 기록 표 한 줄의 번호가 원장 줄의 source_id 와 같다(결함 51 이 주는 약속).</summary>
    public async Task AdjustAsync(string item, string wh, decimal before, decimal after)
    {
        var id = Guid.NewGuid().ToString();
        await Db.ExecuteAsync("""
            INSERT INTO stock_adjust_logs (adjust_id, tenant_id, item_id, warehouse_id, before_qty, after_qty, adjust_qty, before_cost, after_cost, user_id)
            VALUES (@Id, @T, @I, @W, @B, @A, @A - @B, 0, 0, 'gate')
            """, new { Id = id, T, I = item, W = wh, B = before, A = after });
        await MoveAsync(item, wh, after - before, "adjustment", Today, id);
    }
}
