using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using HitPan.Application.Common;
using HitPan.Application.DTOs.Stock;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 결함 43 — 재고 이송의 원장 두 줄(나감 · 들어옴)은 날짜와 달이 한국 날짜다.
/// </summary>
/// <remarks>
/// 실제 MariaDB 의 TEMPORARY 표에 제품 공개 함수를 그대로 부른다(실표는 가리기만 한다).
/// 날짜 칸만 보면 한국 0 ~ 9시에 돌 때만 옛 코드를 잡는다. 그래서 같은 값으로 적는 <c>created_at</c> 도 본다 —
/// 세계시로 되돌리면 9시간 어긋나 하루 어느 때 돌려도 빨강이다. 견주는 두 시각이 모두 앱 시계이고 칸이
/// datetime 이라(시간대 바꿈 없음) DB 서버의 시간대와 상관없다.
/// 이 PC 의 3306 은 실물이라 로컬에서는 돌리지 않는다(CI 업무 로직 게이트 잡이 돌린다).
/// </remarks>
public sealed class StockTransferBusinessDateGateDbTests
{
    private const string Tenant = "GATE-STBD-TENANT";
    private const string Item = "GATE-STBD-ITEM";
    private const string From = "GATE-STBD-WH-FROM";
    private const string To = "GATE-STBD-WH-TO";

    [Fact(DisplayName = "43 재고 이송 · 원장 두 줄의 날짜와 달 = 한국 날짜")]
    public async Task Transfer_LedgerDate_IsKoreanDate()
    {
        if (!ServerAvailable()) { DbGateEnvironment.SkipOrFail("StockTransferBusinessDateGate"); return; }
        using var db = FreshDb();
        Exec(db, $"INSERT INTO item_stock (stock_id, tenant_id, item_id, warehouse_id, current_qty) VALUES ('GATE-STBD-S1', '{Tenant}', '{Item}', '{From}', 10);");
        var current = new Mock<ICurrentTenant>();
        current.SetupGet(x => x.TenantId).Returns(Tenant);
        var service = new StockService(Mock.Of<IUnitOfWork>(), current.Object, db, Mock.Of<IAuditService>());

        var before = BusinessDate.Now;
        await service.TransferStockAsync(Tenant, "stbd-user",
            new StockTransferRequest { ItemId = Item, FromWarehouseId = From, ToWarehouseId = To, Qty = 4m });
        var after = BusinessDate.Now;   // 자정을 걸쳐 돌아도 지지 않게 앞뒤로 잰다

        var rows = new List<(DateTime Date, string Ym, string Move, DateTime CreatedAt)>();
        using (var cmd = new MySqlCommand("SELECT ledger_date, ym, move_type, created_at FROM stock_ledger ORDER BY ledger_id", db))
        using (var r = cmd.ExecuteReader())
            while (r.Read()) rows.Add((r.GetDateTime(0), r.GetString(1), r.GetString(2), r.GetDateTime(3)));

        Assert.Equal(2, rows.Count);
        Assert.Equal("out", rows[0].Move);
        Assert.Equal("in", rows[1].Move);
        Assert.Equal(rows[0].Date, rows[1].Date);
        foreach (var row in rows)
        {
            Assert.InRange(row.Date, before.Date, after.Date);
            Assert.Equal(row.Date.ToString("yyyy-MM"), row.Ym);
            // DB 는 소수 여섯 자리까지만 담으므로 앞뒤로 1초 여유를 둔다.
            Assert.InRange(row.CreatedAt, before.AddSeconds(-1), after.AddSeconds(1));
        }
    }

    private static string ConnString() => new MySqlConnectionStringBuilder
    {
        Server = Environment.GetEnvironmentVariable("HITPAN_DB_HOST") ?? "localhost",
        Port = uint.Parse(Environment.GetEnvironmentVariable("HITPAN_DB_PORT") ?? "3306"),
        Database = Environment.GetEnvironmentVariable("HITPAN_TEST_DB") ?? "hitpan_e2e",
        UserID = Environment.GetEnvironmentVariable("HITPAN_DB_USER") ?? "hitpan",
        Password = Environment.GetEnvironmentVariable("HITPAN_DB_PASS") ?? "",
        DefaultCommandTimeout = 90, GuidFormat = MySqlGuidFormat.None, AllowUserVariables = true,
    }.ConnectionString;

    private static bool ServerAvailable()
    {
        if (DbGateEnvironment.IsCi) return true;   // CI 는 DB 필수 — 못 붙으면 실패로 드러난다
        try
        {
            using var c = new MySqlConnection(ConnString());
            c.Open();
            return true;
        }
        catch (MySqlException)
        {
            return false;
        }
    }

    /// <summary>칸 = 출하 DDL(installer/hitpan_db_clean.sql)에서 이송이 쓰는 몫. 연결이 닫히면 서버가 지운다.</summary>
    private static MySqlConnection FreshDb()
    {
        var db = new MySqlConnection(ConnString());
        db.Open();
        Exec(db, """
            CREATE TEMPORARY TABLE item_stock (
              stock_id varchar(36) NOT NULL,
              tenant_id varchar(36) NOT NULL,
              item_id varchar(36) NOT NULL,
              warehouse_id varchar(36) NOT NULL DEFAULT 'default',
              current_qty decimal(10,2) NOT NULL DEFAULT 0.00,
              avg_cost decimal(19,6) NOT NULL DEFAULT 0.000000,
              last_updated_at datetime(6) NOT NULL DEFAULT current_timestamp(6),
              PRIMARY KEY (stock_id),
              UNIQUE KEY uk_tenant_item_wh (tenant_id, item_id, warehouse_id)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
            """);
        Exec(db, """
            CREATE TEMPORARY TABLE stock_ledger (
              ledger_id bigint(20) NOT NULL AUTO_INCREMENT,
              tenant_id varchar(36) NOT NULL,
              item_id varchar(36) NOT NULL,
              warehouse_id varchar(36) NOT NULL,
              ledger_date date NOT NULL,
              ym varchar(7) NOT NULL,
              move_type varchar(10) NOT NULL,
              source_type varchar(30) NOT NULL,
              source_id varchar(36) NOT NULL,
              qty_in decimal(15,3) NOT NULL,
              qty_out decimal(15,3) NOT NULL,
              memo varchar(200) DEFAULT NULL,
              created_by varchar(36) DEFAULT NULL,
              created_at datetime(6) NOT NULL DEFAULT current_timestamp(6),
              PRIMARY KEY (ledger_id)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
            """);
        // 결함 91 — 이송이 받는 창고가 쓰는 창고인지 본다
        Exec(db, $"""
            CREATE TEMPORARY TABLE warehouses (
              warehouse_id varchar(36) NOT NULL PRIMARY KEY,
              tenant_id varchar(36) NOT NULL,
              is_active tinyint(1) NOT NULL
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
            INSERT INTO warehouses VALUES ('{To}', '{Tenant}', 1);
            """);
        // 결함 60 — 이송이 월마감을 본다
        Exec(db, """
            CREATE TEMPORARY TABLE monthly_closing (
              tenant_id varchar(36) NOT NULL,
              `year_month` char(6) NOT NULL,
              status varchar(20) NOT NULL DEFAULT 'open',
              PRIMARY KEY (tenant_id, `year_month`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
            """);
        return db;
    }

    private static void Exec(MySqlConnection db, string sql)
    {
        using var cmd = new MySqlCommand(sql, db);
        cmd.ExecuteNonQuery();
    }
}
