using System.Data;
using Dapper;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Microsoft.Extensions.Logging;

namespace HitPan.API.Services;

public interface IDeliveryBatchService
{
    Task<List<BatchSaveResult>> SaveBatchAsync(List<CreateDeliveryRequest> requests, CancellationToken ct = default);
}

public sealed class DeliveryBatchService : IDeliveryBatchService
{
    private readonly IDbConnection _db;
    private readonly ICurrentTenant _currentTenant;
    private readonly ILogger<DeliveryBatchService> _logger;

    public DeliveryBatchService(IDbConnection db, ICurrentTenant currentTenant, ILogger<DeliveryBatchService> logger)
    {
        _db = db;
        _currentTenant = currentTenant;
        _logger = logger;
    }

    // 🔴 고침 10 ④ D6(작업지시서 20261130작_1058_고침10 §5 · 외부 회신 1회차 ⒞) —
    //   이 길은 실패를 200 OK + 건별 실패 목록으로 돌려주는 설계다(헌법 #20). 전역 미들웨어는 예외 경로
    //   (500 + 번호)만 보므로, 여기에 예외 원문을 실으면 보호선 밖으로 샌다(표 · 칸 이름이 고객 화면까지 간다).
    //   ⇒ 아래 「우리가 쓴 안내 문구」만 그대로 내보내고, 그 밖의 예외는 고정 문구로 바꾼다. 원문은 로그로만.

    /// <summary>우리가 쓴 안내 문구가 아닌 예외일 때 고객에게 보이는 고정 문구(쉬운 말 · 안쪽 사정 단서 0).</summary>
    public const string BatchSaveFailedMessage =
        "저장하지 못했습니다. 입력한 내용을 확인한 뒤 다시 시도해 주세요.";

    /// <summary>거래처를 고르지 않았을 때의 안내.</summary>
    public const string PartnerRequiredMessage = "거래처를 선택해주세요.";

    /// <summary>품목 줄이 없을 때의 안내.</summary>
    public const string ItemLineRequiredMessage = "품목이 한 줄 이상 필요합니다.";

    /// <summary>창고가 아직 없을 때의 안내.</summary>
    public const string NoWarehouseMessage = "등록된 창고가 없습니다.";

    /// <summary>품목을 가리킬 수 없을 때의 안내.</summary>
    public const string ItemIdOrNameRequiredMessage = "품목 ID 또는 품명이 필요합니다.";

    /// <summary>
    /// 🔴 고침 11 ⑥ (작업지시서 §7) — 품명으로 품목을 못 찾았을 때의 안내.
    /// <para>⬛ 종전 <c>$"등록된 품목을 찾을 수 없습니다: {itemName}"</c> 은 <b>보간 글자</b>라
    /// 정확일치 통과목록에 넣을 수 없었다. 🔴 목록을 느슨하게(머리 글자 일치) 만들면 DB 예외 원문이 지나가
    /// <b>D6 이 다시 열린다</b> — 그래서 <b>문구 쪽</b>을 고정으로 바꿨다.</para>
    /// <para>어느 품명이었는지는 <b>로그</b>로 남는다(#15). 어차피 이 길의 실패 응답은 묶음 전체에
    /// <b>한 문구</b>를 싣기 때문에(아래 catch), 보간된 품명은 이미 줄별로 짝이 맞지 않았다.</para>
    /// </summary>
    public const string ItemNameNotFoundMessage =
        "입력한 품명으로 등록된 품목을 찾을 수 없습니다. 품명을 확인하거나 품목을 먼저 등록해 주세요.";

    /// <summary>
    /// 🔴 건별 실패 문구로 **그대로 내보내도 되는** 문구 목록 — 모두 우리가 쓴 고정 안내다(개발 용어 0 · 헌법 #23).
    /// 창고 · 품목 가드 문구가 여기 있는 까닭: 저장 입구 가드의 안내가 고객에게 닿는 것이 후7 · 후9 의 설계이고
    /// 게이트 시험(<c>VoucherSaveWarehouseTenantGateDbTests</c> W10 R · <c>VoucherSaveItemTenantGateDbTests</c>)이 그것을 잰다.
    /// </summary>
    private static readonly string[] CustomerSafeMessages =
    {
        ItemTenantGuard.NotThisTenantItemMessage,
        WarehouseTenantGuard.NotUsableWarehouseMessage,
        PartnerRequiredMessage,
        ItemLineRequiredMessage,
        NoWarehouseMessage,
        ItemIdOrNameRequiredMessage,
        ItemNameNotFoundMessage,   // 고침 11 ⑥ — 7번째 고객 문구(보간 걷어낸 뒤 정확일치로 들어왔다)
    };

    /// <summary>예외 원문을 싣지 않는다 — 우리가 쓴 안내면 그대로, 아니면 고정 문구.</summary>
    private static string CustomerSafeMessage(Exception ex) =>
        Array.IndexOf(CustomerSafeMessages, ex.Message) >= 0 ? ex.Message : BatchSaveFailedMessage;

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
            await ItemTenantGuard.EnsureItemsBelongToTenantAsync(
                _db, tenantId, requests.SelectMany(r => r.Items).Select(x => x.ItemId?.Trim()), tx, ct);
            // 🔴 후9 W10(작업지시서 20261129작 · 설계 §2-4 · §4-2) — 같은 자리에서 모든 요청 줄의 창고도 한 번에 본다:
            //   이 회사 · 활성 창고만(요청 원값 · 빈 칸 = 기본창고 길이라 건너뜀). 트랜잭션이 열린 연결이라 반드시 tx 를 넘긴다(후4 교훈).
            //   거절되면 아래 catch 가 롤백하고 건별 실패 문구(= 가드 문구)로 돌려준다.
            await WarehouseTenantGuard.EnsureWarehousesUsableAsync(
                _db, tenantId, requests.SelectMany(r => r.Items).Select(x => x.WarehouseId), tx, ct);

            var now = DateTime.Now;
            var dateToken = now.ToString("yyyyMMdd");
            var deliveryDate = now.Date;

            var nextSeq = await GetNextSequenceAsync(tenantId, dateToken, tx, ct);
            var defaultWarehouseId = await GetDefaultWarehouseIdAsync(tenantId, tx, ct);

            foreach (var request in requests)
            {
                if (string.IsNullOrWhiteSpace(request.PartnerId))
                {
                    throw new InvalidOperationException(PartnerRequiredMessage);
                }

                if (request.Items.Count == 0)
                {
                    throw new InvalidOperationException(ItemLineRequiredMessage);
                }

                var actualDate = request.DeliveryDate == default ? deliveryDate : request.DeliveryDate.Date;
                var no = $"DN-{dateToken}-{nextSeq:000}";
                nextSeq++;

                var deliveryId = Guid.NewGuid().ToString();
                var supply = request.Items.Sum(x => x.SupplyAmount);
                var vat = request.Items.Sum(x => x.VatAmount);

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

                foreach (var item in request.Items)
                {
                    var itemId = item.ItemId?.Trim() ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(itemId))
                    {
                        itemId = await ResolveItemIdAsync(tenantId, item.ItemName, tx, ct);
                    }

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
                            item.OrderItemId,
                            ItemId = itemId,
                            WarehouseId = warehouseId,
                            item.Qty,
                            item.UnitPrice,
                            item.SupplyAmount,
                            item.VatAmount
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

            // 🔴 고침 10 ④ D6 — 예외 원문은 응답에 싣지 않고 로그로만 남긴다(헌법 #15 · 빈 catch 0).
            //   🔴 창고 id · 회사 id 는 로그에도 싣지 않는다(지금 0건을 그대로 둔다).
            //   🔴 상태 코드 · 건별 실패 목록 꼴은 바꾸지 않는다(200 OK 유지 · 헌법 #20) — 바뀌는 것은 실린 글자뿐.
            _logger.LogWarning(ex, "[DeliveryBatchService.SaveBatchAsync] 묶음 저장 실패 · 롤백 · 요청 {RequestCount}건", requests.Count);

            var safeMessage = CustomerSafeMessage(ex);

            if (results.Count == 0)
            {
                return requests.Select(_ => new BatchSaveResult
                {
                    Success = false,
                    ErrorMessage = safeMessage
                }).ToList();
            }

            return results.Select(_ => new BatchSaveResult
            {
                Success = false,
                ErrorMessage = safeMessage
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
            throw new InvalidOperationException(NoWarehouseMessage);
        }

        return warehouseId;
    }

    private async Task<string> ResolveItemIdAsync(string tenantId, string? itemName, IDbTransaction tx, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(itemName))
        {
            throw new InvalidOperationException(ItemIdOrNameRequiredMessage);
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
            // 🔴 고침 11 ⑥ — 품명은 응답이 아니라 로그로(#15). 고객 문구는 보간 없는 고정이라야 통과목록에 든다.
            _logger.LogWarning("[DeliveryBatchService] 품명으로 품목을 찾지 못했다 · 품명 {ItemName}", itemName);
            throw new InvalidOperationException(ItemNameNotFoundMessage);
        }

        return itemId;
    }
}
