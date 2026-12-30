using System.Data;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using MySqlConnector;

namespace HitPan.API.Controllers;

/// <summary>
/// 창고 관리 CRUD 컨트롤러 — Dapper 직접 사용
/// </summary>
[ApiController]
[Route("api/warehouses")]
// 20261225 DC-753 · DF-E-009-⑤ — 클래스 「대표만」 + 함수 「직원도」는 둘 다 지나야 해서 조회까지 막혔다. 클래스는 회사 직원, 쓰기는 함수마다 대표만
// ⬛ 이전 클래스 문: [Authorize(Policy = "TenantAdminOnly")]
[Authorize(Policy = "TenantOnly")]
public class WarehouseController : ControllerBase
{
    private readonly IDbConnection _db;

    private readonly ILogger _logger;

    public WarehouseController(IDbConnection db, ILogger<WarehouseController>? logger = null)
    {
        _db = db;
        _logger = logger ?? NullLogger<WarehouseController>.Instance;
    }

    /// <summary>창고를 품목 줄에 적는 전표 넷 — 확정하면 그 창고의 재고가 바뀐다. 매입명세서는 지우면 줄이 없어져 삭제 표시가 없다.</summary>
    private static readonly (string Kind, string Head, string Line, string Key, string No, string Alive)[] StockVouchers =
    {
        ("매입명세서", "purchase_receipts", "purchase_receipt_items", "receipt_id", "receipt_no", ""),
        ("거래명세서", "sales_deliveries", "sales_delivery_items", "delivery_id", "delivery_no", " AND d.is_deleted = 0"),
        ("매입반품", "purchase_returns", "purchase_return_items", "return_id", "return_no", " AND d.is_deleted = 0"),
        ("판매반품", "sales_returns", "sales_return_items", "return_id", "return_no", " AND d.is_deleted = 0"),
    };

    /// <summary>그 창고를 쓰는 저장만 한 전표. 전표 머리부터 읽는다(저장도 머리 → 줄 차례라 서로 물리지 않는다).</summary>
    private static string DraftFrom((string Kind, string Head, string Line, string Key, string No, string Alive) v, string tenant, string warehouse) =>
        $"FROM {v.Head} d STRAIGHT_JOIN {v.Line} l ON l.{v.Key} = d.{v.Key} AND l.tenant_id = d.tenant_id "
        + $"WHERE d.tenant_id = {tenant} AND d.status = 'draft'{v.Alive} AND l.warehouse_id = {warehouse}";

    /// <summary>
    /// 테넌트의 활성 창고 목록 조회
    /// </summary>
    /// <remarks>
    /// 20261230 결함 91 — 두 표시를 안 붙이면 예전과 똑같이 쓰는 창고만 준다.
    /// <c>includeStocked</c> = 지웠지만 재고가 남은 창고도(이송의 보내는 창고) · <c>includeDeleted</c> = 지운 창고 모두(창고 관리의 [다시 쓰기]).
    /// </remarks>
    [HttpGet]
    [Authorize(Policy = "TenantOnly")]
    public async Task<IActionResult> GetList(CancellationToken ct, [FromQuery] bool includeStocked = false, [FromQuery] bool includeDeleted = false)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        const string sql = """
            SELECT warehouse_id AS WarehouseId,
                   wh_code     AS WhCode,
                   wh_name     AS WhName,
                   wh_type     AS WhType,
                   location    AS Location,
                   zip_code    AS ZipCode,
                   address     AS Address,
                   address_detail AS AddressDetail,
                   is_active   AS IsActive,
                   created_at  AS CreatedAt,
                   updated_at  AS UpdatedAt
              FROM warehouses
             WHERE tenant_id = @tenantId
               AND (is_active = 1
                    OR @includeDeleted
                    OR (@includeStocked AND EXISTS (
                          SELECT 1 FROM item_stock s
                           WHERE s.tenant_id = warehouses.tenant_id
                             AND s.warehouse_id = warehouses.warehouse_id
                             AND s.current_qty <> 0)))
             ORDER BY is_active DESC, wh_code
            """;

        var list = await _db.QueryAsync<WarehouseDto>(
            new CommandDefinition(sql, new { tenantId, includeStocked, includeDeleted }, cancellationToken: ct));
        return Ok(list);
    }

    /// <summary>
    /// 창고 신규 등록
    /// </summary>
    [HttpPost]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Create([FromBody] WarehouseCreateDto dto, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var id = Guid.NewGuid().ToString("N");

        // 20260825작19 — 우편번호·주소도 함께 저장한다 (DB-110).
        const string sql = """
            INSERT INTO warehouses (warehouse_id, tenant_id, wh_code, wh_name, wh_type, location,
                                    zip_code, address, address_detail, is_active, created_at, updated_at)
            VALUES (@id, @tenantId, @WhCode, @WhName, @WhType, @Location,
                    @ZipCode, @Address, @AddressDetail, 1, NOW(), NOW())
            """;

        await _db.ExecuteAsync(
            new CommandDefinition(sql, new { id, tenantId, dto.WhCode, dto.WhName, dto.WhType, dto.Location,
                                             dto.ZipCode, dto.Address, dto.AddressDetail }, cancellationToken: ct));

        return Ok(new { warehouseId = id });
    }

    /// <summary>
    /// 창고 정보 수정
    /// </summary>
    [HttpPut("{id}")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Update(string id, [FromBody] WarehouseCreateDto dto, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        // 🔴 20260825작19 — 수정에도 주소를 넣는다.
        //   작7 에서 겪은 사고다: 생성에는 넣고 수정에는 안 넣으면 **두 번째 저장에서 값이 조용히 사라진다.**
        //   같은 비대칭을 여기서 되풀이하지 않는다.
        const string sql = """
            UPDATE warehouses
               SET wh_code   = @WhCode,
                   wh_name   = @WhName,
                   wh_type   = @WhType,
                   location  = @Location,
                   zip_code  = @ZipCode,
                   address   = @Address,
                   address_detail = @AddressDetail,
                   updated_at = NOW()
             WHERE warehouse_id = @id
               AND tenant_id   = @tenantId
            """;

        var affected = await _db.ExecuteAsync(
            new CommandDefinition(sql, new { id, tenantId, dto.WhCode, dto.WhName, dto.WhType, dto.Location,
                                             dto.ZipCode, dto.Address, dto.AddressDetail }, cancellationToken: ct));

        return affected > 0 ? Ok() : NotFound();
    }

    /// <summary>
    /// 창고 소프트 삭제 (is_active = 0)
    /// </summary>
    /// <remarks>20261230 결함 91 — 재고(마이너스 포함)가 남은 창고는 지우지 않는다. 지우면 화면 목록에서 빠져 꺼낼 길이 없다.
    /// 20261231 — 저장만 한 전표가 쓰는 창고도 지우지 않는다. 지운 뒤 그 전표를 확정하면 지운 창고의 재고가 바뀐다.</remarks>
    [HttpDelete("{id}")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var sql = """
            UPDATE warehouses
               SET is_active  = 0,
                   updated_at = NOW()
             WHERE warehouse_id = @id
               AND tenant_id   = @tenantId
               AND NOT EXISTS (
                     SELECT 1 FROM item_stock s
                      WHERE s.tenant_id = warehouses.tenant_id
                        AND s.warehouse_id = warehouses.warehouse_id
                        AND s.current_qty <> 0)
            """ + string.Concat(StockVouchers.Select(v => $"\n   AND NOT EXISTS (SELECT 1 {DraftFrom(v, "warehouses.tenant_id", "warehouses.warehouse_id")})"));

        // 저장 중인 전표를 먼저 기다린 뒤 창고를 잡는다. 창고부터 잡으면 품목 줄을 적으려는 저장과 서로 기다리다 저장이 밀려난다.
        var waitSql = string.Concat(StockVouchers.Select(v => $"SELECT 1 {DraftFrom(v, "@tenantId", "@id")} LOCK IN SHARE MODE;\n"));
        int affected;
        try
        {
            if (_db.State != ConnectionState.Open) _db.Open();
            using var tx = _db.BeginTransaction();
            await _db.ExecuteAsync(new CommandDefinition(waitSql, new { id, tenantId }, tx, cancellationToken: ct));
            affected = await _db.ExecuteAsync(new CommandDefinition(sql, new { id, tenantId }, tx, cancellationToken: ct));
            tx.Commit();
        }
        catch (MySqlException ex) when (ex.ErrorCode is MySqlErrorCode.LockDeadlock or MySqlErrorCode.LockWaitTimeout or MySqlErrorCode.CommandTimeoutExpired)
        {
            // 전표를 저장하는 중이라 서로 기다렸다. 지우는 쪽이 물러난다(아무것도 안 바뀌었다).
            _logger.LogWarning(ex, "창고 삭제: 전표 저장과 겹쳐 물러났습니다.");
            return Conflict(new { message = "지금 이 창고를 쓰는 전표를 저장하는 중이라 지우지 않았습니다. 잠시 뒤 다시 지워 주세요." });
        }
        if (affected > 0) return Ok();

        // 0줄 — 없는 창고인지, 재고가 남은 것인지 가른다.
        const string leftSql = """
            SELECT COUNT(DISTINCT CASE WHEN s.current_qty > 0 THEN s.item_id END)     AS PlusItems,
                   COALESCE(SUM(CASE WHEN s.current_qty > 0 THEN s.current_qty END), 0) AS PlusQty,
                   COUNT(DISTINCT CASE WHEN s.current_qty < 0 THEN s.item_id END)     AS MinusItems,
                   COUNT(DISTINCT CASE WHEN s.current_qty <> 0 AND i.is_deleted = 1 THEN s.item_id END) AS DeletedItems
              FROM warehouses w
              LEFT JOIN item_stock s ON s.tenant_id = w.tenant_id AND s.warehouse_id = w.warehouse_id
              LEFT JOIN items i ON i.tenant_id = s.tenant_id AND i.item_id = s.item_id
             WHERE w.warehouse_id = @id
               AND w.tenant_id   = @tenantId
             GROUP BY w.warehouse_id
            """;
        var left = await _db.QuerySingleOrDefaultAsync<WarehouseLeftStock>(
            new CommandDefinition(leftSql, new { id, tenantId }, cancellationToken: ct));
        if (left is null) return NotFound();

        var draftSql = string.Join("\nUNION ALL\n", StockVouchers.Select((v, n) =>
            $"SELECT DISTINCT {n} AS Seq, '{v.Kind}' AS Kind, d.{v.No} AS No {DraftFrom(v, "@tenantId", "@id")}")) + "\nORDER BY Seq, No";
        var drafts = (await _db.QueryAsync<(int Seq, string Kind, string No)>(
            new CommandDefinition(draftSql, new { id, tenantId }, cancellationToken: ct))).Select(d => $"{d.Kind} {d.No}").ToList();
        return Conflict(new { message = left.ToText(drafts) });
    }

    /// <summary>
    /// 지운 창고 다시 쓰기 (is_active = 1) — 20261230 결함 91. 같은 코드로 새로 만들 수 없고,
    /// 마이너스로 묶인 재고는 이송으로 꺼낼 수 없어 이 길이 있어야 한다. 권한은 지우기와 같다.
    /// </summary>
    [HttpPut("{id}/restore")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> Restore(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        const string sql = """
            UPDATE warehouses
               SET is_active  = 1,
                   updated_at = NOW()
             WHERE warehouse_id = @id
               AND tenant_id   = @tenantId
            """;

        var affected = await _db.ExecuteAsync(
            new CommandDefinition(sql, new { id, tenantId }, cancellationToken: ct));

        return affected > 0 ? Ok() : NotFound();
    }
}

// --- DTO 클래스 ---

/// <summary>지우지 못한 창고에 남은 재고(결함 91) — 사람에게 보일 글을 만든다.</summary>
public class WarehouseLeftStock
{
    public int PlusItems { get; set; }
    public decimal PlusQty { get; set; }
    public int MinusItems { get; set; }
    public int DeletedItems { get; set; }

    /// <param name="drafts">이 창고를 쓰는 저장만 한 전표(「매입명세서 번호」).</param>
    public string ToText(IReadOnlyCollection<string> drafts)
    {
        const int Shown = 5;   // 많으면 알림이 화면을 덮는다
        var draft = drafts.Count == 0 ? "" : "저장만 한 전표가 이 창고를 쓰고 있어 지울 수 없습니다. "
            + string.Join(" / ", drafts.Take(Shown)) + (drafts.Count > Shown ? $" 외 {drafts.Count - Shown}건" : "")
            + ". 먼저 확정하거나 지운 뒤 다시 지워 주세요.";
        if (draft.Length > 0 && PlusItems == 0 && MinusItems == 0) return draft;
        return draft.Length > 0 ? $"{StockText()} {draft}" : StockText();
    }

    private string StockText()
    {
        // 삭제된 상품은 이송 화면에 안 나온다. 비울 길은 재고 실사다(결함 91).
        var deleted = DeletedItems > 0 ? $" 이 가운데 {DeletedItems}품목은 삭제된 상품입니다. 삭제된 상품은 재고 실사에서 실사수량을 0으로 맞춰 주세요." : "";
        return (PlusItems > 0, MinusItems > 0) switch
        {
            (true, false) => $"재고가 {PlusItems}품목 {PlusQty:#,0.##}개 남아 있어 지울 수 없습니다.{deleted} 재고 이송으로 옮긴 뒤 다시 지워 주세요.",
            (true, true) => $"재고가 {PlusItems}품목 {PlusQty:#,0.##}개 남아 있고, 수량이 마이너스인 상품도 {MinusItems}품목 있어 지울 수 없습니다.{deleted} 재고 이송으로 옮기고 재고 실사로 마이너스를 맞춘 뒤 다시 지워 주세요.",
            (false, true) => $"수량이 마이너스인 상품이 {MinusItems}품목 있어 지울 수 없습니다.{deleted} 재고 실사로 수량을 맞춘 뒤 다시 지워 주세요.",
            _ => "창고를 지우지 못했습니다. 다시 시도해 주세요."   // 그 사이 재고가 모두 빠진 것
        };
    }
}

/// <summary>창고 조회 DTO</summary>
public class WarehouseDto
{
    public string WarehouseId { get; set; } = "";
    public string WhCode { get; set; } = "";
    public string WhName { get; set; } = "";
    public string WhType { get; set; } = "";
    public string? Location { get; set; }

    // 20260825작19 (DB-110) — 우편번호로 찾은 주소. 업체마스터(partners)와 같은 축이다.
    public string? ZipCode { get; set; }
    public string? Address { get; set; }
    public string? AddressDetail { get; set; }

    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

/// <summary>창고 생성/수정 DTO</summary>
public class WarehouseCreateDto
{
    public string WhCode { get; set; } = "";
    public string WhName { get; set; } = "";
    public string WhType { get; set; } = "자사창고";
    public string? Location { get; set; }

    // 20260825작19 (DB-110)
    public string? ZipCode { get; set; }
    public string? Address { get; set; }
    public string? AddressDetail { get; set; }
}
