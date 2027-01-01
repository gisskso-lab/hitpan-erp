using HitPan.Contracts.Idempotency;
using System.Data;
using Dapper;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Contracts;

namespace HitPan.API.Services;

public interface IDeliveryBatchService
{
    Task<List<BatchSaveResult>> SaveBatchAsync(List<CreateDeliveryRequest> requests, CancellationToken ct = default);
}

public sealed class DeliveryBatchService : IDeliveryBatchService
{
    private readonly IDbConnection _db;
    private readonly ICurrentTenant _currentTenant;

    public DeliveryBatchService(IDbConnection db, ICurrentTenant currentTenant)
    {
        _db = db;
        _currentTenant = currentTenant;
    }

    /// <summary>같은 묶음이 이미 저장돼 있을 때의 글. AutoSourceDoc.AlreadySavedText 와 같다.</summary>
    private const string AlreadySavedText = "이미 저장한 전표입니다. 목록에서 확인해 주세요.";

    public async Task<List<BatchSaveResult>> SaveBatchAsync(List<CreateDeliveryRequest> requests, CancellationToken ct = default)
    {
        if (requests.Count == 0)
        {
            return new List<BatchSaveResult>();
        }

        using var tx = _db.BeginTransaction();
        var results = new List<BatchSaveResult>(requests.Count);

        try
        {
            var tenantId = _currentTenant.TenantId;

            // 🔴 W-G1-51 후1 E7 — 묶음의 모든 요청 품목 id 를 한 번에 본다(첫 쓰기 전 · 같은 tx).
            //   거절되면 아래 catch 가 종전대로 롤백하고 건별 실패 문구로 돌려준다.
            //   id 가 빈 줄(이름으로 찾기 · 이미 이 회사 안에서만 찾음)은 함수가 뺀다.
            await ItemTenantGuard.EnsureItemsNotDeletedAsync(
                _db, tenantId, requests.SelectMany(r => r.Items).Select(x => x.ItemId?.Trim()), tx, ct);
            await PartnerTenantGuard.EnsurePartnersNotDeletedAsync(_db, tenantId, requests.Select(r => r.PartnerId), tx, ct);   // 20261231
            await WarehouseTenantGuard.EnsureOpenForSaveAsync(_db, tx, tenantId, requests.SelectMany(r => r.Items).Select(x => x.WarehouseId), ct);   // 20261231
            foreach (var r in requests)   // 20270101 — 줄에 적힌 수주 줄 번호가 그 전표의 수주 것인지
                await SourceLineGuard.Sales.EnsureForSaveAsync(_db, tx, tenantId, r.PartnerId, r.OrderId, r.Items.Select(x => (x.OrderItemId, x.ItemId?.Trim())), ct);

            var now = DateTime.Now;
            var dateToken = now.ToString("yyyyMMdd");
            var deliveryDate = now.Date;

            // 20261229 결함 60 — 마감한 달의 전표가 한 장이라도 있으면 묶음 전체를 저장하지 않는다. 첫 쓰기 전에 본다.
            foreach (var date in requests.Select(r => r.DeliveryDate == default ? deliveryDate : r.DeliveryDate.Date).Distinct().Order())
            {
                await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tx, tenantId, date, ct);
            }

            var nextSeq = await GetNextSequenceAsync(tenantId, dateToken, tx, ct);
            var defaultWarehouseId = await GetDefaultWarehouseIdAsync(tenantId, tx, ct);

            foreach (var request in requests)
            {
                if (string.IsNullOrWhiteSpace(request.PartnerId))
                {
                    throw new InvalidOperationException("거래처를 선택해주세요.");
                }

                if (request.Items.Count == 0)
                {
                    throw new InvalidOperationException("품목이 한 줄 이상 필요합니다.");
                }

                var actualDate = request.DeliveryDate == default ? deliveryDate : request.DeliveryDate.Date;
                var no = $"DN-{dateToken}-{nextSeq:000}";
                nextSeq++;

                var deliveryId = KeyedId.Of("sales_delivery", tenantId!, request.SaveKey);
                foreach (var x in request.Items) x.SupplyAmount = LineTax.WonSupply(x.SupplyAmount);   // 20261230 D9 2번 — 공급가도 줄마다 원 단위
                var supply = request.Items.Sum(x => x.SupplyAmount);

                // 20261229 결함 49 — 면세 · 영세 품목의 세금을 0으로 바로잡아 줄과 전표 합에 같이 쓴다.
                // 품명만 온 줄은 품목 번호를 먼저 찾아야 면세인지 안다.
                var itemIds = new List<string>(request.Items.Count);
                foreach (var item in request.Items)
                {
                    var itemId = item.ItemId?.Trim() ?? string.Empty;
                    itemIds.Add(string.IsNullOrWhiteSpace(itemId) ? await ResolveItemIdAsync(tenantId, item.ItemName, tx, ct) : itemId);
                }
                var vats = await LineTaxNormalizer.NormalizeVatAsync(_db, tx, tenantId,
                    request.Items.Select((x, i) => new LineTaxInput(itemIds[i], x.SupplyAmount, x.VatAmount)).ToList(), ct);
                var vat = vats.Sum();

                var links = await SourceLineGuard.Sales.LinksForSaveAsync(
                    _db, tx, tenantId, request.OrderId, request.Items.Select((x, i) => (x.OrderItemId, (string?)itemIds[i])).ToList(), ct);

                const string insertDeliverySql = """
                                                 INSERT INTO sales_deliveries
                                                     (delivery_id, tenant_id, delivery_no, order_id, partner_id, employee_id,
                                                      delivery_date, source_type, status, total_amount, vat_amount, memo,
                                                      created_at, updated_at)
                                                 VALUES
                                                     (@DeliveryId, @TenantId, @DeliveryNo, @OrderId, @PartnerId, @EmployeeId,
                                                      @DeliveryDate, @SourceType, @Status, @TotalAmount, @VatAmount, @Memo,
                                                      NOW(6), NOW(6))
                                                 """;

                await _db.ExecuteAsync(new CommandDefinition(
                    insertDeliverySql,
                    new
                    {
                        DeliveryId = deliveryId,
                        TenantId = tenantId,
                        DeliveryNo = no,
                        request.OrderId,
                        request.PartnerId,
                        request.EmployeeId,
                        DeliveryDate = actualDate,
                        SourceType = string.IsNullOrWhiteSpace(request.OrderId) ? "direct" : "from_order",
                        Status = "draft",
                        TotalAmount = supply,
                        VatAmount = vat,
                        request.Memo
                    },
                    tx,
                    cancellationToken: ct));

                for (var i = 0; i < request.Items.Count; i++)
                {
                    var item = request.Items[i];
                    var warehouseId = string.IsNullOrWhiteSpace(item.WarehouseId) ? defaultWarehouseId : item.WarehouseId;

                    const string insertItemSql = """
                                                 INSERT INTO sales_delivery_items
                                                     (delivery_item_id, delivery_id, tenant_id, order_item_id, item_id, warehouse_id,
                                                      qty, unit_price, supply_amount, vat_amount)
                                                 VALUES
                                                     (@DeliveryItemId, @DeliveryId, @TenantId, @OrderItemId, @ItemId, @WarehouseId,
                                                      @Qty, @UnitPrice, @SupplyAmount, @VatAmount)
                                                 """;

                    await _db.ExecuteAsync(new CommandDefinition(
                        insertItemSql,
                        new
                        {
                            DeliveryItemId = Guid.NewGuid().ToString(),
                            DeliveryId = deliveryId,
                            TenantId = tenantId,
                            OrderItemId = links[i],
                            ItemId = itemIds[i],
                            WarehouseId = warehouseId,
                            item.Qty,
                            item.UnitPrice,
                            item.SupplyAmount,
                            VatAmount = vats[i]
                        },
                        tx,
                        cancellationToken: ct));
                }

                results.Add(new BatchSaveResult
                {
                    DeliveryId = deliveryId,
                    DeliveryNo = no,
                    Success = true
                });
            }

            tx.Commit();
            return results;
        }
        catch (Exception ex)
        {
            tx.Rollback();
            var reason = ex is MySqlConnector.MySqlException { Number: 1062 } && ex.Message.Contains("'PRIMARY'") ? AlreadySavedText : ex.Message;

            if (results.Count == 0)
            {
                return requests.Select(_ => new BatchSaveResult
                {
                    Success = false,
                    ErrorMessage = reason
                }).ToList();
            }

            return results.Select(_ => new BatchSaveResult
            {
                Success = false,
                ErrorMessage = reason
            }).ToList();
        }
    }

    private async Task<int> GetNextSequenceAsync(string tenantId, string yyyymmdd, IDbTransaction tx, CancellationToken ct)
    {
        const string sql = """
                           SELECT COALESCE(MAX(CAST(SUBSTRING(delivery_no, 13, 3) AS UNSIGNED)), 0)
                           FROM sales_deliveries
                           WHERE tenant_id = @TenantId
                             AND delivery_no LIKE @Pattern
                           FOR UPDATE
                           """;

        var maxSeq = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
            sql,
            new
            {
                TenantId = tenantId,
                Pattern = $"DN-{yyyymmdd}-%"
            },
            tx,
            cancellationToken: ct));

        return maxSeq + 1;
    }

    private async Task<string> GetDefaultWarehouseIdAsync(string tenantId, IDbTransaction tx, CancellationToken ct)
    {
        const string sql = """
                           SELECT warehouse_id
                           FROM warehouses
                           WHERE tenant_id = @TenantId
                             AND is_active = 1
                           ORDER BY warehouse_id
                           LIMIT 1
                           """;

        var warehouseId = await _db.QueryFirstOrDefaultAsync<string>(new CommandDefinition(
            sql,
            new { TenantId = tenantId },
            tx,
            cancellationToken: ct));

        if (string.IsNullOrWhiteSpace(warehouseId))
        {
            throw new InvalidOperationException("등록된 창고가 없습니다.");
        }

        return warehouseId;
    }

    private async Task<string> ResolveItemIdAsync(string tenantId, string? itemName, IDbTransaction tx, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(itemName))
        {
            throw new InvalidOperationException("품목 ID 또는 품명이 필요합니다.");
        }

        const string sql = """
                           SELECT item_id
                           FROM items
                           WHERE tenant_id = @TenantId
                             AND item_name = @ItemName
                             AND is_active = 1
                           ORDER BY item_id
                           LIMIT 1
                           """;

        var itemId = await _db.QueryFirstOrDefaultAsync<string>(new CommandDefinition(
            sql,
            new { TenantId = tenantId, ItemName = itemName.Trim() },
            tx,
            cancellationToken: ct));

        if (string.IsNullOrWhiteSpace(itemId))
        {
            throw new InvalidOperationException($"등록된 품목을 찾을 수 없습니다: {itemName}");
        }

        return itemId;
    }
}
