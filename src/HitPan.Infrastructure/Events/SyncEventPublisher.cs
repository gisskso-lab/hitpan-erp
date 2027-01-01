using System.Data;
using System.Data.Common;
using Dapper;
using HitPan.Application.Events;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;

namespace HitPan.Infrastructure.Events;

public sealed class SyncEventPublisher : IEventPublisher
{
    private readonly IDbConnection _db;

    public SyncEventPublisher(IDbConnection db)
    {
        _db = db;
    }

    public async Task PublishAsync<T>(
        string eventType,
        T payload,
        CancellationToken ct = default)
        where T : class
    {
        await EnsureOpenAsync(ct).ConfigureAwait(false);

        switch (eventType)
        {
            case "delivery.confirmed" when payload is DeliveryConfirmedEvent e:
                await OnDeliveryConfirmed(e, ct).ConfigureAwait(false);
                break;
            case "delivery.cancelled" when payload is DeliveryCancelledEvent:
                // 20261230 결함 56 — 재고 · 월 집계 · 업체 잔액은 취소 트랜잭션(SalesService.CancelConfirmedDeliveryAsync)이 이미 되돌렸다. 여기서 할 일이 없다.
                break;
            case "purchase.confirmed" when payload is PurchaseConfirmedEvent p:
                await OnPurchaseConfirmed(p, ct).ConfigureAwait(false);
                break;
            case "bom.assembled" when payload is BomAssembledEvent b:
                await OnBomAssembled(b, ct).ConfigureAwait(false);
                break;
        }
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

    private async Task OnDeliveryConfirmed(DeliveryConfirmedEvent e, CancellationToken ct)
    {
        // ※ item_stock·monthly_summary 갱신은 SalesService.ConfirmDeliveryAsync 동일 트랜잭션 내에서 이미 처리됨
        //   (WO-20260503-10 갈래1: 이중 차감 방지 — OnBomAssembled 와 동일 패턴)
        //   여기서는 안전재고 알림만 담당한다. 업체 잔액도 확정 트랜잭션이 이미 적었다(20261230 결함 56 — 여기서 한 번 더 더해 두 배가 됐다).

        // 사장님 헌법 (2026-04-27): 판매 확정으로 재고가 빠졌으니 안전재고 미달 자재가 새로 생겼을 수 있음.
        // BOM 트리거 외에서도 평소 안전망이 작동하도록 모든 트리거 끝에 CheckSafetyStockAsync 호출.
        // 상품마스터 화면이 stock_alerts 'pending' 을 읽어 배너로 노출.
        await CheckSafetyStockAsync(e.TenantId, e.Items.Select(x => x.ItemId).ToList(), ct).ConfigureAwait(false);
    }

    private async Task OnPurchaseConfirmed(PurchaseConfirmedEvent p, CancellationToken ct)
    {
        // ※ item_stock·monthly_summary 갱신은 PurchaseService.ConfirmReceiptAsync 동일 트랜잭션 내에서 이미 처리됨
        //   (WO-20260503-10 갈래1: 이중 가산 방지)
        //   여기서는 안전재고 알림만 담당한다. 업체 잔액도 확정 트랜잭션이 이미 적었다(20261230 결함 56).

        // 사장님 헌법 (2026-04-27): 매입 확정 후에도 안전재고 체크.
        // 입고된 자재가 안전재고 회복했는지(=pending alert 자동 정리는 별도 P1) +
        // 동일 거래에 들어가지 않은 다른 자재가 그 사이 안전재고 미달이 됐을 수 있어 일괄 점검.
        await CheckSafetyStockAsync(p.TenantId, p.Items.Select(x => x.ItemId).ToList(), ct).ConfigureAwait(false);
    }

    private async Task OnBomAssembled(BomAssembledEvent b, CancellationToken ct)
    {
        // ※ item_stock 업데이트는 BomService.AssembleAsync에서 이미 처리됨
        // ※ BOM 제조원가는 내부 제조비용이므로 total_purchase(외부 매입)에 가산하지 않음 (20260506작3 봉합)

        await CheckSafetyStockAsync(b.TenantId, b.Materials.Select(x => x.ItemId).ToList(), ct).ConfigureAwait(false);
    }

    private async Task CheckSafetyStockAsync(string tenantId, List<string> itemIds, CancellationToken ct)
    {
        foreach (var itemId in itemIds.Distinct(StringComparer.Ordinal))
        {
            // 20261230 결함 94 — 알림 목록(BomService.GetAlertsAsync)과 같은 식 · 같은 상품 범위(중지 · 지운 상품 빼기).
            var info = await _db.QueryFirstOrDefaultAsync<SafetyStockInfo>(new CommandDefinition(
                $"""
                SELECT
                  COALESCE(q.qty, 0) AS CurrentQty,
                  {StockQty.SafetyValue} AS SafetyStock,
                  COALESCE(i.auto_order_enabled, 0) AS AutoOrderEnabled,
                  i.auto_order_partner_id AS PartnerId,
                  COALESCE(i.auto_order_qty, 0) AS OrderQty
                FROM items i
                LEFT JOIN ({StockQty.NowByItem}) q
                  ON q.tenant_id = i.tenant_id
                 AND q.item_id = i.item_id
                WHERE i.item_id = @ItemId
                  AND i.tenant_id = @TenantId
                  AND i.is_deleted = 0
                  AND i.is_active = 1
                  AND {StockQty.IsShort}
                """,
                new { ItemId = itemId, TenantId = tenantId },
                cancellationToken: ct)).ConfigureAwait(false);

            if (info is null)
            {
                continue;
            }

            // 봉합 (2026-08-25, 20260825작1 W1): BomService.GetAlertsAsync 와 동일 결함.
            //   'pending' 만 보면 이미 발주된('ordered') 품목에 알림이 다시 생긴다.
            //   두 경로의 가드를 일치시킨다 — 한쪽만 고치면 이벤트 경로로 유령 알림이 되살아난다.
            var exists = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
                """
                SELECT COUNT(*) FROM stock_alerts
                WHERE tenant_id = @TenantId
                  AND item_id = @ItemId
                  AND status IN ('pending', 'ordered')
                """,
                new { TenantId = tenantId, ItemId = itemId },
                cancellationToken: ct)).ConfigureAwait(false);
            if (exists > 0)
            {
                continue;
            }

            await _db.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO stock_alerts (
                  alert_id, tenant_id, item_id,
                  alert_type, current_qty, safety_qty, shortage_qty,
                  partner_id, order_qty, status, created_at, updated_at)
                VALUES (
                  UUID(), @TenantId, @ItemId,
                  'safety_stock', @CurrentQty, @SafetyQty, @ShortageQty,
                  @PartnerId, @OrderQty, 'pending', NOW(6), NOW(6))
                """,
                new
                {
                    TenantId = tenantId,
                    ItemId = itemId,
                    CurrentQty = info.CurrentQty,
                    SafetyQty = info.SafetyStock,
                    ShortageQty = info.SafetyStock - info.CurrentQty,
                    PartnerId = info.PartnerId,
                    OrderQty = info.OrderQty
                },
                cancellationToken: ct)).ConfigureAwait(false);
        }
    }

    private sealed class SafetyStockInfo
    {
        public decimal CurrentQty { get; set; }
        public decimal SafetyStock { get; set; }
        public bool AutoOrderEnabled { get; set; }
        public string? PartnerId { get; set; }
        public decimal OrderQty { get; set; }
    }
}
