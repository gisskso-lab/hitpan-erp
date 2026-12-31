using System.Data;
using System.Data.Common;
using Dapper;
using HitPan.Application.DTOs.Item;
using HitPan.Application.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace HitPan.Application.Services;

public sealed class ItemService : IItemService
{
    private readonly IDbConnection _db;
    private readonly IAuditService _audit;
    private readonly IServiceProvider _services;

    public ItemService(IDbConnection db, IAuditService audit, IServiceProvider services)
    {
        _db = db;
        _audit = audit;
        _services = services;
    }

    /// <remarks>창고마다 본다 — 한 창고는 3개, 다른 창고는 -3개여도 남은 것이다.</remarks>
    public async Task<List<ItemListDto>> GetDeletedStockedAsync(string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);
        var rows = await _db.QueryAsync<ItemListDto>(new CommandDefinition(
            $"""
            SELECT i.item_id AS ItemId, IFNULL(i.item_code, '') AS ItemCode, i.item_name AS ItemName, i.item_group AS ItemGroup,
                   LOWER(IFNULL(i.item_type, 'product')) AS ItemType, IFNULL(i.unit, 'EA') AS Unit, i.spec AS Spec,
                   COALESCE(q.qty, 0) AS CurrentStock, i.is_active AS IsActive, 1 AS IsDeleted, i.created_at AS CreatedAt
              FROM items i
              LEFT JOIN ({StockQty.NowByItem}) q ON q.tenant_id = i.tenant_id AND q.item_id = i.item_id
             WHERE i.tenant_id = @TenantId
               AND i.is_deleted = 1
               AND EXISTS (SELECT 1 FROM item_stock s
                            WHERE s.tenant_id = i.tenant_id AND s.item_id = i.item_id AND s.current_qty <> 0)
             ORDER BY i.item_name
            """,
            new { TenantId = tenantId }, cancellationToken: ct)).ConfigureAwait(false);
        return rows.ToList();
    }

    public async Task<List<ItemListDto>> GetListAsync(
        string tenantId,
        string? search = null,
        string? group = null,
        string? type = null,
        bool excludeBom = false,
        CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        // excludeBom=true: bom_headers 에 product_item_id 로 매핑된 항목만 제외(타입 무관).
        // (이전엔 item_type IN ('finished','semi_finished') OR item_code LIKE 'BOM-%' 로 숨겼으나,
        //  사용자가 일반 상품의 type을 '완제품'으로 바꾸면 같이 사라지는 회귀 발생 → 폐기.)
        // 상품마스터에는 BOM 헤더만 빠지고, 일반 상품(BOM 미매핑)은 type 무관 그대로 표시.
        const string sql = """
                           SELECT
                             i.item_id AS ItemId,
                             IFNULL(i.item_code, '') AS ItemCode,
                             i.item_name AS ItemName,
                             i.item_group AS ItemGroup,
                             LOWER(IFNULL(i.item_type, 'product')) AS ItemType,
                             IFNULL(i.unit, 'EA') AS Unit,
                             i.spec AS Spec,
                             COALESCE(i.sale_price, i.std_price, 0) AS SalePrice,
                             COALESCE(i.purchase_price, i.cost_price, 0) AS PurchasePrice,
                             COALESCE(i.standard_price, i.std_price, 0) AS StandardPrice,
                             EXISTS (SELECT 1 FROM bom_headers bh
                                      WHERE bh.tenant_id = i.tenant_id AND bh.product_item_id = i.item_id) AS IsBomProduct,
                             COALESCE(s.qty, 0) AS CurrentStock,
                             COALESCE(i.safety_stock, i.safe_stock, 0) AS SafetyStock,
                             LOWER(IFNULL(i.tax_type, 'taxable')) AS TaxType,
                             i.is_active AS IsActive,
                             i.created_at AS CreatedAt
                           FROM items i
                           LEFT JOIN (
                             SELECT tenant_id, item_id, SUM(current_qty) AS qty
                             FROM item_stock
                             GROUP BY tenant_id, item_id
                           ) s ON s.tenant_id = i.tenant_id AND s.item_id = i.item_id
                           WHERE i.tenant_id = @TenantId
                             AND (i.is_deleted = 0 OR i.is_deleted IS NULL)
                             AND (@Search IS NULL OR @Search = '' OR
                                  i.item_name LIKE CONCAT('%', @Search, '%') OR
                                  IFNULL(i.item_code, '') LIKE CONCAT('%', @Search, '%'))
                             AND (@Group IS NULL OR @Group = '' OR i.item_group = @Group)
                             AND (@Type IS NULL OR @Type = '' OR LOWER(i.item_type) = LOWER(@Type))
                             AND (
                                   @ExcludeBom = 0
                                OR NOT EXISTS (
                                     SELECT 1 FROM bom_headers bh
                                      WHERE bh.product_item_id = i.item_id
                                        AND bh.tenant_id       = i.tenant_id
                                   )
                             )
                           ORDER BY i.item_group, i.item_name
                           """;

        var rows = await _db.QueryAsync<ItemListDto>(new CommandDefinition(
            sql,
            new
            {
                TenantId = tenantId,
                Search = search?.Trim(),
                Group = group?.Trim(),
                Type = type?.Trim(),
                ExcludeBom = excludeBom ? 1 : 0
            },
            cancellationToken: ct)).ConfigureAwait(false);

        return rows.ToList();
    }

    public async Task<ItemDetailDto?> GetAsync(string itemId, string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        const string sql = """
                           SELECT
                             i.item_id AS ItemId,
                             IFNULL(i.item_code, '') AS ItemCode,
                             i.item_name AS ItemName,
                             i.item_group AS ItemGroup,
                             LOWER(IFNULL(i.item_type, 'product')) AS ItemType,
                             IFNULL(i.unit, 'EA') AS Unit,
                             i.spec AS Spec,
                             COALESCE(i.sale_price, i.std_price, 0) AS SalePrice,
                             COALESCE(i.purchase_price, i.cost_price, 0) AS PurchasePrice,
                             COALESCE(i.standard_price, i.std_price, 0) AS StandardPrice,
                             EXISTS (SELECT 1 FROM bom_headers bh
                                      WHERE bh.tenant_id = i.tenant_id AND bh.product_item_id = i.item_id) AS IsBomProduct,
                             COALESCE(s.qty, 0) AS CurrentStock,
                             COALESCE(i.safety_stock, i.safe_stock, 0) AS SafetyStock,
                             LOWER(IFNULL(i.tax_type, 'taxable')) AS TaxType,
                             i.is_active AS IsActive,
                             i.created_at AS CreatedAt,
                             IFNULL(i.auto_order_enabled, 0) AS AutoOrderEnabled,
                             i.auto_order_partner_id AS AutoOrderPartnerId,
                             IFNULL(i.auto_order_qty, 0) AS AutoOrderQty,
                             IFNULL(i.auto_receive_on_order, 0) AS AutoReceiveOnOrder,
                             i.default_warehouse_id AS DefaultWarehouseId,
                             i.barcode AS Barcode,
                             i.memo AS Memo,
                             IFNULL(i.row_version, 0) AS RowVersion
                           FROM items i
                           LEFT JOIN (
                             SELECT tenant_id, item_id, SUM(current_qty) AS qty
                             FROM item_stock
                             GROUP BY tenant_id, item_id
                           ) s ON s.tenant_id = i.tenant_id AND s.item_id = i.item_id
                           WHERE i.item_id = @ItemId
                             AND i.tenant_id = @TenantId
                             AND (i.is_deleted = 0 OR i.is_deleted IS NULL)
                           """;

        return await _db.QueryFirstOrDefaultAsync<ItemDetailDto>(new CommandDefinition(
            sql,
            new { ItemId = itemId, TenantId = tenantId },
            cancellationToken: ct)).ConfigureAwait(false);
    }

    public async Task<string> CreateAsync(CreateItemDto dto, string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        var dup = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
            """
            SELECT COUNT(*) FROM items
            WHERE tenant_id = @TenantId
              AND item_name = @Name
              AND (is_deleted = 0 OR is_deleted IS NULL)
            """,
            new { TenantId = tenantId, Name = dto.ItemName.Trim() },
            cancellationToken: ct)).ConfigureAwait(false);

        if (dup > 0)
        {
            throw new InvalidOperationException("이미 등록된 상품명입니다.");
        }

        var id = Guid.NewGuid().ToString();
        var code = string.IsNullOrWhiteSpace(dto.ItemCode)
            ? "I-" + id[..Math.Min(8, id.Length)]
            : dto.ItemCode.Trim();

        var codeDup = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
            """
            SELECT COUNT(*) FROM items
            WHERE tenant_id = @TenantId
              AND item_code = @Code
              AND (is_deleted = 0 OR is_deleted IS NULL)
            """,
            new { TenantId = tenantId, Code = code },
            cancellationToken: ct)).ConfigureAwait(false);

        if (codeDup > 0)
        {
            throw new InvalidOperationException($"이미 사용 중인 상품코드입니다: {code}");
        }

        var itemType = NormalizeItemType(dto.ItemType);
        var taxType = string.IsNullOrWhiteSpace(dto.TaxType) ? "taxable" : dto.TaxType.Trim();
        var unit = string.IsNullOrWhiteSpace(dto.Unit) ? "EA" : dto.Unit.Trim();

        await _db.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO items (
              item_id, tenant_id,
              item_code, item_name,
              item_group, item_type,
              category_id, unit, spec,
              purchase_price, sale_price, standard_price,
              tax_type, safety_stock, barcode, memo,
              auto_order_enabled, auto_order_partner_id, auto_order_qty, auto_receive_on_order,
              default_warehouse_id,
              std_price, cost_price, safe_stock,
              is_active, is_deleted, row_version,
              created_at, updated_at)
            VALUES (
              @Id, @TenantId,
              @ItemCode, @ItemName,
              @ItemGroup, @ItemType,
              NULL, @Unit, @Spec,
              @PurchasePrice, @SalePrice, @StandardPrice,
              @TaxType, @SafetyStock, @Barcode, @Memo,
              @AutoOrderEnabled, @AutoOrderPartnerId, @AutoOrderQty, @AutoReceiveOnOrder,
              @DefaultWarehouseId,
              @StandardPrice, @PurchasePrice, @SafetyStock,
              1, 0, 0,
              NOW(6), NOW(6))
            """,
            new
            {
                Id = id,
                TenantId = tenantId,
                ItemCode = code,
                ItemName = dto.ItemName.Trim(),
                ItemGroup = dto.ItemGroup,
                ItemType = itemType,
                Unit = unit,
                Spec = dto.Spec,
                PurchasePrice = dto.PurchasePrice,
                SalePrice = dto.SalePrice,
                StandardPrice = dto.StandardPrice,
                TaxType = taxType,
                SafetyStock = dto.SafetyStock,
                Barcode = dto.Barcode,
                Memo = dto.Memo,
                AutoOrderEnabled = dto.AutoOrderEnabled ? 1 : 0,
                AutoOrderPartnerId = dto.AutoOrderPartnerId,
                AutoOrderQty = dto.AutoOrderQty,
                AutoReceiveOnOrder = dto.AutoReceiveOnOrder ? 1 : 0,
                // 빈 문자열은 NULL 로 — "미지정" 을 빈 문자열로 저장하면 폴백 판정이 어긋난다
                DefaultWarehouseId = string.IsNullOrWhiteSpace(dto.DefaultWarehouseId) ? null : dto.DefaultWarehouseId
            },
            cancellationToken: ct)).ConfigureAwait(false);

        // 감사로그 — 상품 생성
        var afterJson = $"{{\"item_code\":\"{code}\",\"item_name\":\"{dto.ItemName.Trim()}\",\"item_type\":\"{itemType}\"}}";
        await _audit.LogAsync("create", "item", id, afterJson: afterJson, ct: ct);

        return id;
    }

    public async Task UpdateAsync(string itemId, UpdateItemDto dto, string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        var itemType = NormalizeItemType(dto.ItemType);
        var taxType = string.IsNullOrWhiteSpace(dto.TaxType) ? "taxable" : dto.TaxType.Trim();
        var unit = string.IsNullOrWhiteSpace(dto.Unit) ? "EA" : dto.Unit.Trim();
        var code = string.IsNullOrWhiteSpace(dto.ItemCode) ? null : dto.ItemCode.Trim();

        // 사장님 지시 (2026-04-26): 자재 매입단가가 바뀌면 그 자재를 쓰는 BOM 의
        // 완제품·반제품 매입단가 자동 재계산. UPDATE 전 기존 매입단가 조회해서 비교.
        var oldPurchasePrice = await _db.QueryFirstOrDefaultAsync<decimal>(new CommandDefinition(
            "SELECT COALESCE(purchase_price, cost_price, 0) FROM items WHERE item_id=@ItemId AND tenant_id=@TenantId",
            new { ItemId = itemId, TenantId = tenantId }, cancellationToken: ct)).ConfigureAwait(false);

        var affected = await _db.ExecuteAsync(new CommandDefinition(
            """
            UPDATE items SET
                item_code        = COALESCE(@ItemCode, item_code),
                item_name        = @ItemName,
                item_group       = @ItemGroup,
                item_type        = @ItemType,
                unit             = @Unit,
                spec             = @Spec,
                purchase_price   = @PurchasePrice,
                sale_price       = @SalePrice,
                standard_price   = @StandardPrice,
                tax_type         = @TaxType,
                safety_stock     = @SafetyStock,
                barcode          = @Barcode,
                memo             = @Memo,
                auto_order_enabled   = @AutoOrderEnabled,
                auto_order_partner_id = @AutoOrderPartnerId,
                auto_order_qty   = @AutoOrderQty,
                auto_receive_on_order = @AutoReceiveOnOrder,
                default_warehouse_id = @DefaultWarehouseId,
                std_price        = @StandardPrice,
                cost_price       = @PurchasePrice,
                safe_stock       = @SafetyStock,
                is_active        = @IsActive,
                row_version      = row_version + 1,
                updated_at       = NOW(6)
            WHERE item_id = @ItemId
              AND tenant_id = @TenantId
              AND row_version = @RowVersion
              AND (is_deleted = 0 OR is_deleted IS NULL)
            """,
            new
            {
                ItemId = itemId,
                TenantId = tenantId,
                ItemCode = code,
                ItemName = dto.ItemName.Trim(),
                ItemGroup = dto.ItemGroup,
                ItemType = itemType,
                Unit = unit,
                Spec = dto.Spec,
                PurchasePrice = dto.PurchasePrice,
                SalePrice = dto.SalePrice,
                StandardPrice = dto.StandardPrice,
                TaxType = taxType,
                SafetyStock = dto.SafetyStock,
                Barcode = dto.Barcode,
                Memo = dto.Memo,
                AutoOrderEnabled = dto.AutoOrderEnabled ? 1 : 0,
                AutoOrderPartnerId = dto.AutoOrderPartnerId,
                AutoOrderQty = dto.AutoOrderQty,
                AutoReceiveOnOrder = dto.AutoReceiveOnOrder ? 1 : 0,
                DefaultWarehouseId = string.IsNullOrWhiteSpace(dto.DefaultWarehouseId) ? null : dto.DefaultWarehouseId,
                IsActive = dto.IsActive ? 1 : 0,
                RowVersion = dto.RowVersion
            },
            cancellationToken: ct)).ConfigureAwait(false);

        if (affected == 0)
        {
            throw new InvalidOperationException("다른 사용자가 수정했습니다. 새로고침 후 다시 시도해주세요.");
        }

        // 감사로그 — 상품 수정 (핵심 변경 필드만 기록)
        var afterJson = $"{{\"item_name\":\"{dto.ItemName.Trim()}\",\"sale_price\":{dto.SalePrice},\"purchase_price\":{dto.PurchasePrice},\"is_active\":{(dto.IsActive ? "true" : "false")}}}";
        await _audit.LogAsync("update", "item", itemId, afterJson: afterJson, ct: ct);

        // 매입단가 변경 시 → 이 자재를 쓰는 모든 BOM 의 완제품·반제품 단가 재계산.
        // 체인 전파(반제품 → 완제품)는 BomService 가 재귀 처리.
        if (oldPurchasePrice != dto.PurchasePrice)
        {
            try
            {
                var bomSvc = _services.GetService<IBomService>();
                if (bomSvc is not null)
                {
                    await bomSvc.RecalculateBomsUsingMaterialAsync(itemId, tenantId, ct).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                // BOM 재계산 실패는 상품 수정 자체를 막지 않음 — 경고 로그만 남김 (헌법 #15 정합)
                var logger = _services.GetService<ILogger<ItemService>>() ?? (ILogger)NullLogger.Instance;
                logger.LogWarning(ex, "[ItemService.UpdateAsync] BOM recalc failed for material {ItemId}", itemId);
            }
        }
    }

    public async Task DeleteAsync(string itemId, string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        // 안내 글에 BOM 완제품 이름 · 전표 번호를 적을지. 권한 서비스가 같은 연결을 쓰므로 트랜잭션을 열기 전에 읽는다.
        var viewable = await ViewableNoticeMenusAsync(tenantId, ct).ConfigureAwait(false);

        // DF-E-042-— (20261227 · DC-174 K58) — 재고 · BOM · 진행 중인 전표가 남으면 지우지 않는다. 검사와 지움은 한 트랜잭션.
        // READ COMMITTED: 잠금을 기다리는 사이 들어온 전표를 다음 문장이 보게 한다.
        using (var tx = _db.BeginTransaction(IsolationLevel.ReadCommitted))
        {
            var target = await _db.QueryFirstOrDefaultAsync<DeleteTarget>(new CommandDefinition(
                "SELECT item_name AS Name, COALESCE(is_deleted, 0) AS IsDeleted FROM items WHERE item_id = @ItemId AND tenant_id = @TenantId FOR UPDATE",
                new { ItemId = itemId, TenantId = tenantId },
                transaction: tx, cancellationToken: ct)).ConfigureAwait(false);
            if (target is null || target.IsDeleted) return; // 없거나 다른 사람이 먼저 지웠다 — 바꿀 것이 없다.

            await MasterDeleteGuard.EnsureItemDeletableAsync(_db, tx, tenantId, itemId, target.Name, viewable, ct).ConfigureAwait(false);

            await _db.ExecuteAsync(new CommandDefinition(
                """
                UPDATE items SET
                    is_deleted = 1,
                    is_active = 0,
                    deleted_at = NOW(6),
                    updated_at = NOW(6)
                WHERE item_id = @ItemId
                  AND tenant_id = @TenantId
                """,
                new { ItemId = itemId, TenantId = tenantId },
                transaction: tx, cancellationToken: ct)).ConfigureAwait(false);

            tx.Commit();
        }

        // 감사로그 — 상품 소프트 삭제
        await _audit.LogAsync("delete", "item", itemId, ct: ct);
    }

    /// <summary>삭제 안내에 이름 · 번호를 적어도 되는 권한 줄(「조회」) — 대표는 모두. 모르거나 못 읽으면 비운다(이름을 뺀다).</summary>
    private async Task<IReadOnlySet<string>> ViewableNoticeMenusAsync(string tenantId, CancellationToken ct)
    {
        var viewable = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            var userId = _services.GetService<ICurrentTenant>()?.UserId;
            var permission = _services.GetService<IPermissionService>();
            if (permission is null || string.IsNullOrEmpty(userId)) return viewable;
            foreach (var menu in MasterDeleteGuard.ItemNoticeMenus)
            {
                if (await permission.HasPermissionAsync(userId, tenantId, menu, "view", ct).ConfigureAwait(false)) viewable.Add(menu);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var logger = _services.GetService<ILogger<ItemService>>() ?? (ILogger)NullLogger.Instance;
            logger.LogWarning(ex, "[ItemService.DeleteAsync] 조회 권한을 못 읽음 — 안내 글에서 이름 · 번호를 뺀다 tenant={TenantId}", tenantId);
            viewable.Clear();
        }
        return viewable;
    }

    private sealed class DeleteTarget
    {
        public string Name { get; set; } = string.Empty;
        public bool IsDeleted { get; set; }
    }

    public async Task<List<ItemSpecialPriceDto>> GetSpecialPricesAsync(string itemId, string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        const string sql = """
                           SELECT
                             sp.price_id AS PriceId,
                             sp.partner_id AS PartnerId,
                             p.partner_name AS PartnerName,
                             IFNULL(sp.price_type, 'fixed') AS PriceType,
                             sp.unit_price AS UnitPrice,
                             sp.discount_rate AS DiscountRate,
                             sp.start_date AS StartDate,
                             sp.end_date AS EndDate,
                             sp.is_active AS IsActive
                           FROM item_special_prices sp
                           LEFT JOIN partners p
                             ON p.partner_id = sp.partner_id
                            AND p.tenant_id = sp.tenant_id
                           WHERE sp.item_id = @ItemId
                             AND sp.tenant_id = @TenantId
                           ORDER BY p.partner_name
                           """;

        var rows = await _db.QueryAsync<ItemSpecialPriceDto>(new CommandDefinition(
            sql,
            new { ItemId = itemId, TenantId = tenantId },
            cancellationToken: ct)).ConfigureAwait(false);

        return rows.ToList();
    }

    public async Task UpsertSpecialPriceAsync(string itemId, ItemSpecialPriceDto dto, string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        var priceId = string.IsNullOrWhiteSpace(dto.PriceId)
            ? Guid.NewGuid().ToString()
            : dto.PriceId.Trim();
        var priceType = string.IsNullOrWhiteSpace(dto.PriceType) ? "fixed" : dto.PriceType.Trim();

        // 단가유형별 의미 분기 — 할인 모드는 unit_price=0, 고정 모드는 discount_rate=null.
        // (DDL 자체는 둘 다 nullable 허용하되 서비스에서 정합성 강제.)
        var unitPrice = priceType == "discount" ? 0m : dto.UnitPrice;
        decimal? discountRate = priceType == "discount"
            ? (dto.DiscountRate ?? 0m)
            : (decimal?)null;

        if (priceType == "discount" && (discountRate < 0m || discountRate > 100m))
        {
            throw new InvalidOperationException("할인율은 0~100% 범위여야 합니다.");
        }

        // 20261231 — 첫 쓰기 전에 이 회사의 상품 · 업체인지 본다.
        if (string.IsNullOrWhiteSpace(itemId)) throw new InvalidOperationException(ItemTenantGuard.NotThisTenantItemMessage);
        await ItemTenantGuard.EnsureItemsBelongToTenantAsync(_db, tenantId, [itemId], null, ct).ConfigureAwait(false);
        await PartnerTenantGuard.EnsurePartnerBelongsToTenantAsync(_db, tenantId, dto.PartnerId, null, ct).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(dto.PriceId))
        {
            // 줄 번호를 받아 고칠 때 — 이 회사의 줄인지만 본다. 다른 회사의 줄이면 고치지 않는다. 새 번호면 앞과 같이 새 줄이 된다.
            var others = await _db.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM item_special_prices WHERE price_id = @Id AND tenant_id <> @TenantId",
                new { Id = priceId, TenantId = tenantId }, cancellationToken: ct)).ConfigureAwait(false);
            if (others > 0) throw new InvalidOperationException("특별단가 행을 찾을 수 없습니다.");
        }

        await _db.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO item_special_prices (
              price_id, tenant_id, item_id,
              partner_id, price_type, unit_price, discount_rate,
              start_date, end_date,
              is_active, created_at, updated_at)
            VALUES (
              @PriceId, @TenantId, @ItemId,
              @PartnerId, @PriceType, @UnitPrice, @DiscountRate,
              @StartDate, @EndDate,
              @IsActive, NOW(6), NOW(6))
            ON DUPLICATE KEY UPDATE
              price_type = @PriceType,
              unit_price = @UnitPrice,
              discount_rate = @DiscountRate,
              start_date = @StartDate,
              end_date = @EndDate,
              is_active = @IsActive,
              updated_at = NOW(6)
            """,
            new
            {
                PriceId = priceId,
                TenantId = tenantId,
                ItemId = itemId,
                PartnerId = dto.PartnerId,
                PriceType = priceType,
                UnitPrice = unitPrice,
                DiscountRate = discountRate,
                StartDate = dto.StartDate,
                EndDate = dto.EndDate,
                IsActive = dto.IsActive ? 1 : 0
            },
            cancellationToken: ct)).ConfigureAwait(false);
    }

    public async Task DeleteSpecialPriceAsync(string priceId, string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        await _db.ExecuteAsync(new CommandDefinition(
            """
            DELETE FROM item_special_prices
            WHERE price_id = @PriceId
              AND tenant_id = @TenantId
            """,
            new { PriceId = priceId, TenantId = tenantId },
            cancellationToken: ct)).ConfigureAwait(false);
    }

    public async Task<List<ItemGroupDto>> GetGroupsAsync(string tenantId, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        const string sql = """
                           SELECT
                             group_id AS GroupId,
                             group_name AS GroupName,
                             sort_order AS SortOrder,
                             is_active AS IsActive
                           FROM item_groups
                           WHERE tenant_id = @TenantId
                             AND is_active = 1
                           ORDER BY sort_order, group_name
                           """;

        var rows = await _db.QueryAsync<ItemGroupDto>(new CommandDefinition(
            sql,
            new { TenantId = tenantId },
            cancellationToken: ct)).ConfigureAwait(false);

        return rows.ToList();
    }

    private static string NormalizeItemType(string? t)
    {
        var v = (t ?? "product").Trim().ToLowerInvariant();
        return v switch
        {
            "product" or "material" or "finished" or "semi" or "semi_finished" or "expense" => v,
            _ => "product"
        };
    }

    private async Task EnsureOpenAsync(CancellationToken ct)
    {
        if (_db.State == ConnectionState.Open)
        {
            return;
        }

        if (_db is DbConnection dbConnection)
        {
            await dbConnection.OpenAsync(ct).ConfigureAwait(false);
            return;
        }

        _db.Open();
    }
}
