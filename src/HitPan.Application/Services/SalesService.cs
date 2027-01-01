using HitPan.Contracts.Idempotency;
using System.Data;
using Dapper;
using HitPan.Application.Common;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.Events;
using HitPan.Application.Interfaces;
using HitPan.Contracts;
using HitPan.Domain.Entities;
using HitPan.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;

namespace HitPan.Application.Services;

public class SalesService : ISalesService
{
    // W-G1-51 후1 §15-9 (K13) — 거래명세서 수정 저장 때 머리 UPDATE 가 1행이 아니면(이미 확정 · 다른 곳에서 바뀜) 저장하지 않는다.
    public const string DeliveryChangedElsewhereMessage =
        "이미 확정되었거나 다른 곳에서 바뀐 거래명세서라 저장하지 않았습니다. 화면을 새로 열어 확인해 주세요.";

    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentTenant _currentTenant;
    private readonly IDbConnection _db;
    private readonly IPartnerService _partnerService;
    private readonly IAuditService _audit;
    private readonly IServiceProvider _services;

    public SalesService(
        IUnitOfWork unitOfWork,
        ICurrentTenant currentTenant,
        IDbConnection db,
        IPartnerService partnerService,
        IAuditService audit,
        IServiceProvider services,
        // 작(2026-08-13) 단계2: 견적·수주·거래명세서 결재도 같은 결재함에 뜬다.
        INotificationService? notifier = null)
    {
        _unitOfWork = unitOfWork;
        _currentTenant = currentTenant;
        _db = db;
        _partnerService = partnerService;
        _audit = audit;
        _services = services;
        _notifier = notifier;
    }

    private readonly INotificationService? _notifier;

    public async Task<string> CreateOrderAsync(CreateSalesOrderRequest request, CancellationToken ct = default)
    {
        // 🔴 W-G1-51 후1 E3 — 번호 따기 · 첫 쓰기 전에 품목이 이 회사 것인지 본다(회사 값 = JWT).
        await ItemTenantGuard.EnsureItemsNotDeletedAsync(
            _db, _currentTenant.TenantId, request.Items.Select(x => x.ItemId), null, ct);
        await PartnerTenantGuard.EnsurePartnersNotDeletedAsync(_db, _currentTenant.TenantId, [request.PartnerId], null, ct);   // 20261231

        // 20261229 결함 49 — 화면이 보낸 세금을 품목의 세금 구분에 맞춘다. 전표 합은 아래에서 이 줄들로 셈한다.
        foreach (var x in request.Items) x.SupplyAmount = LineTax.WonSupply(x.SupplyAmount);   // 20261230 D9 2번 — 공급가도 줄마다 원 단위
        var lineVats = await LineTaxNormalizer.NormalizeVatAsync(
            _db, null, _currentTenant.TenantId!, request.Items.Select(x => new LineTaxInput(x.ItemId, x.SupplyAmount, x.VatAmount)).ToList(), ct);
        for (var i = 0; i < request.Items.Count; i++) request.Items[i].VatAmount = lineVats[i];

        var orderRepo = _unitOfWork.Repository<SalesOrder>();
        var itemRepo = _unitOfWork.Repository<SalesOrderItem>();

        var date = request.OrderDate == default ? BusinessDate.Today : request.OrderDate.Date;
        // WO-11: 한글 prefix 통일 (수주서 = 수-)
        var prefix = $"수-{date:yyyyMMdd}-";
        // 작20260428이7 P0-A: EF 캐시 우회 + UNIQUE 충돌 방지 (DB MAX 직조회).
        var orderNo = await DocumentNumberHelper.NextNumberAsync(
            _db, _currentTenant.TenantId, "sales_orders", "order_no", prefix, ct);

        var orderId = KeyedId.Of("sales_order", _currentTenant.TenantId!, request.SaveKey);
        var order = new SalesOrder
        {
            Id = orderId,
            OrderId = orderId,
            TenantId = _currentTenant.TenantId,
            OrderNo = orderNo,
            PartnerId = request.PartnerId,
            EmployeeId = request.EmployeeId,
            OrderDate = date,
            DeliveryDate = request.DeliveryDate,
            Status = SalesOrderStatus.Draft,
            TotalAmount = request.Items.Sum(x => x.SupplyAmount),
            VatAmount = request.Items.Sum(x => x.VatAmount),
            Memo = request.Memo,

            // 20260825작5: 전표 작성자 기록 (created_by = user_id 체계, 사장님 결재).
            CreatedBy = _currentTenant.UserId
        };
        await orderRepo.AddAsync(order);

        foreach (var line in request.Items)
        {
            await itemRepo.AddAsync(new SalesOrderItem
            {
                Id = Guid.NewGuid().ToString(),
                OrderItemId = Guid.NewGuid().ToString(),
                OrderId = orderId,
                TenantId = _currentTenant.TenantId,
                ItemId = line.ItemId,
                OrderedQty = line.OrderedQty,
                DeliveredQty = 0m,
                UnitPrice = line.UnitPrice,
                SupplyAmount = line.SupplyAmount,
                VatAmount = line.VatAmount,
                ItemStatus = "pending"
            });
        }

        try
        {
            await _unitOfWork.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (!string.IsNullOrWhiteSpace(request.SaveKey) && AutoSourceDoc.IsSameId(ex))
        {
            throw new InvalidOperationException(AutoSourceDoc.AlreadySavedText, ex);   // 20270101 — 같은 저장이 이미 끝나 있다
        }

        // 감사로그 — 수주서 생성
        var soAfterJson = $"{{\"order_no\":\"{orderNo}\",\"partner_id\":\"{request.PartnerId}\",\"item_count\":{request.Items.Count}}}";
        await _audit.LogAsync("create", "sales_order", orderId, afterJson: soAfterJson, ct: ct);

        return orderId;
    }

    public async Task<(string Id, string DocumentNumber, string? AutoCreatedOrderNo)> CreateDeliveryAsync(CreateDeliveryRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.PartnerId))
        {
            throw new InvalidOperationException("거래처를 선택해주세요.");
        }

        if (request.Items.Count == 0)
        {
            throw new InvalidOperationException("품목이 한 줄 이상 필요합니다.");
        }

        // 🔴 W-G1-51 후1 E5 — 잔량 검사 · 자동 수주 · 첫 쓰기 전. 저장할 값과 같은 꼴(Trim)로 넘기고
        //   id 가 빈 줄(이름으로 찾기 · 이미 이 회사 안에서만 찾음)은 함수가 뺀다.
        await ItemTenantGuard.EnsureItemsNotDeletedAsync(
            _db, _currentTenant.TenantId, request.Items.Select(x => x.ItemId?.Trim()), null, ct);
        await PartnerTenantGuard.EnsurePartnersNotDeletedAsync(_db, _currentTenant.TenantId, [request.PartnerId], null, ct);   // 20261231
        await WarehouseTenantGuard.EnsureOpenForSaveAsync(_db, _currentTenant.TenantId!, request.Items.Select(x => x.WarehouseId), ct);   // 20261231
        // 20270101 — 줄에 적힌 수주 줄 번호가 이 전표의 수주 것인지. 자동 수주를 만들기 앞이라야 거절된 저장이 수주를 남기지 않는다.
        await SourceLineGuard.Sales.EnsureForSaveAsync(
            _db, null, _currentTenant.TenantId, request.PartnerId, request.OrderId, request.Items.Select(x => (x.OrderItemId, x.ItemId?.Trim())), ct);

        // 🔴 20260828작14 W5 — P0-1 봉합: **화면이 지나가는 경로에 잔량 검사를 둔다.**
        //
        //   사고: 중복 가드는 ConvertOrderToDeliveryAsync 한 곳에만 있었고,
        //        화면은 POST /api/sales/deliveries → 이 메서드를 부른다. 가드가 없는 길이었다.
        //        ⇒ 수주 1건으로 거래명세서 3장이 나왔고 **재고가 실제로 출고**됐다.
        //        2차 방어선(초과출고 검사 :367)은 OrderItemId 있는 줄만 보므로 빼고 보내면 우회되고,
        //        3차(정합성 검사 「초과 납품」)는 delivered_qty 가 안 올라 OK 로 통과했다 — 3겹이 다 뚫렸다.
        //
        //   🔴 교훈: 가드를 **넣었나** 가 아니라 **그 경로에 넣었나** 를 물어야 한다.
        //      1차 가드는 실재했는데 고객이 지나가는 길에는 없었다.
        //
        //   사장님 결재 4 — 잔량 기준. 주문수량 − 기출고수량 을 넘으면 막는다.
        //   분할출고는 정상이므로 **넘는 만큼만** 막는다(헌법 #20 — 흐름을 끊지 않는다).
        if (!string.IsNullOrWhiteSpace(request.OrderId))
        {
            // 20261230 — 남은 수량은 전환과 같은 셈(OrderRemaining)을 쓴다. 수주 줄과 안 이어진 채 나간 같은 품목도 나간 것이다.
            var orderedRows = await _db.QueryAsync<(string ItemId, decimal OrderedQty, decimal DeliveredQty, decimal Remain)>(
                new CommandDefinition(
                    $"""
                    SELECT soi.item_id AS ItemId,
                           COALESCE(SUM(soi.ordered_qty),0)    AS OrderedQty,
                           COALESCE(SUM(soi.delivered_qty),0)  AS DeliveredQty,
                           COALESCE(SUM(r.left_qty),0)         AS Remain
                      FROM sales_order_items soi
                      LEFT JOIN ({OrderRemaining.Sales}) r ON r.order_item_id = soi.order_item_id
                     WHERE soi.order_id=@OrderId AND soi.tenant_id=@TenantId
                     GROUP BY soi.item_id
                    """,
                    new { request.OrderId, _currentTenant.TenantId },
                    cancellationToken: ct));
            var ordered = orderedRows.ToDictionary(
                r => r.ItemId, r => (r.OrderedQty, DeliveredQty: Math.Max(r.DeliveredQty, r.OrderedQty - r.Remain), r.Remain));

            foreach (var line in request.Items)
            {
                if (string.IsNullOrWhiteSpace(line.ItemId)) continue;
                if (!ordered.TryGetValue(line.ItemId, out var o)) continue;   // 수주에 없던 품목은 이 검사 대상이 아니다

                var remain = o.Remain;
                if (line.Qty > remain)
                {
                    var itemName = await _db.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
                        "SELECT item_name FROM items WHERE item_id=@Iid AND tenant_id=@Tid",
                        new { Iid = line.ItemId, Tid = _currentTenant.TenantId },
                        cancellationToken: ct)) ?? line.ItemId;

                    throw new InvalidOperationException(
                        remain <= 0
                            ? $"[{itemName}] 은(는) 이미 전량 출고되었습니다(주문 {o.OrderedQty:0.##} · 출고 {o.DeliveredQty:0.##})."
                            : $"[{itemName}] 출고 가능 수량을 넘었습니다. 주문 {o.OrderedQty:0.##} · 기출고 {o.DeliveredQty:0.##} · 잔량 {remain:0.##} (요청 {line.Qty:0.##})");
                }
            }
        }

        // 폐기 (2026-08-25, 20260825작1, 사장님 결재): 1+1 기획상품(promo) 자동 2배 처리 제거.
        //   사장님 원문: "1+1기획은 할인프로모션인데, 두배가격으로 자동조정된다면
        //   고객사의고객사 입장에서 두개주문하지. 1+1을 구매할 이유가 없고,
        //   히트판 이용고객도 바보가 아닌이상 가격을 그렇게 할 리가 없음."
        //   종전 로직은 Qty 와 함께 SupplyAmount·VatAmount 까지 2배로 만들어(구 :1256-1259)
        //   1+1 인데 값을 두 배 받는 정반대 동작이었다. 할인이 아니라 인상이다.
        //   1+1 은 BOM 으로 구현한다(사장님: "이건 BOM으로 구현 가능해").
        //   배포 전이라 promo 로 등록된 고객 데이터 0건 — 회귀 위험 없음.
        //   ⚠️ item_type='promo' 데이터는 지우지 않는다(#1·#37). 화면 선택지만 없앤다.

        var deliveryRepo = _unitOfWork.Repository<SalesDelivery>();
        var itemRepo = _unitOfWork.Repository<SalesDeliveryItem>();

        // 다창고 정합 봉합(13차 후순위→봉합): 매입·BOM·매입반품과 동일하게 기본창고(MAIN) 우선 선택.
        // 기존 ORDER BY warehouse_id 는 알파벳순이라 다창고 환경에서 MAIN 아닌 창고가 선택되어
        // 판매 재고가 엉뚱한 창고에서 차감되는 비대칭(헌법 #20 워크플로우 정합). 단창고 환경은 동작 불변.
        const string whSql = """
                             SELECT warehouse_id
                             FROM warehouses
                             WHERE tenant_id = @TenantId
                               AND is_active = 1
                             ORDER BY (CASE WHEN wh_code IN ('MAIN','WH-MAIN') THEN 0 ELSE 1 END), wh_code
                             LIMIT 1
                             """;

        var defaultWarehouseId = await _db.QueryFirstOrDefaultAsync<string>(
            new CommandDefinition(whSql, new { TenantId = _currentTenant.TenantId }, cancellationToken: ct));

        if (string.IsNullOrEmpty(defaultWarehouseId))
        {
            throw new InvalidOperationException("등록된 창고가 없습니다.");
        }

        var date = request.DeliveryDate == default ? BusinessDate.Today : request.DeliveryDate.Date;
        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, _currentTenant.TenantId!, date, ct);   // 20261229 결함 60


        // 품명만 온 줄의 품목을 첫 쓰기 앞에서 찾는다. 아래 세금 바로잡기와 자동 수주가 품목 번호를 쓴다.
        foreach (var line in request.Items)
        {
            line.ItemId = line.ItemId?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(line.ItemId))
            {
                var name = line.ItemName?.Trim();
                if (string.IsNullOrEmpty(name))
                {
                    throw new InvalidOperationException("품목 ID 또는 품명이 필요합니다.");
                }

                const string itemResolveSql = """
                                              SELECT item_id
                                              FROM items
                                              WHERE tenant_id = @TenantId
                                                AND item_name = @ItemName
                                                AND is_active = 1
                                              ORDER BY item_id
                                              LIMIT 1
                                              """;

                line.ItemId = await _db.QueryFirstOrDefaultAsync<string>(
                             new CommandDefinition(
                                 itemResolveSql,
                                 new { TenantId = _currentTenant.TenantId, ItemName = name },
                                 cancellationToken: ct))
                         ?? throw new InvalidOperationException($"등록된 품목을 찾을 수 없습니다: {name}");
            }
        }

        var links = await SourceLineGuard.Sales.LinksForSaveAsync(_db, null, _currentTenant.TenantId, request.OrderId, request.Items.Select(x => (x.OrderItemId, (string?)x.ItemId)).ToList(), ct);
        for (var i = 0; i < links.Count; i++) request.Items[i].OrderItemId = links[i];

        // 20261229 결함 49 — 화면이 보낸 세금을 품목의 세금 구분에 맞춘다. 전표 합은 아래에서 이 줄들로 셈한다.
        foreach (var x in request.Items) x.SupplyAmount = LineTax.WonSupply(x.SupplyAmount);   // 20261230 D9 2번 — 공급가도 줄마다 원 단위
        var lineVats = await LineTaxNormalizer.NormalizeVatAsync(
            _db, null, _currentTenant.TenantId!, request.Items.Select(x => new LineTaxInput(x.ItemId, x.SupplyAmount, x.VatAmount)).ToList(), ct);
        for (var i = 0; i < request.Items.Count; i++) request.Items[i].VatAmount = lineVats[i];

        // WO-11: 한글 prefix 통일 (거래명세서 = 명-)
        var prefix = $"명-{date:yyyyMMdd}-";
        // 작20260428이7 P0-A: EF 캐시 우회 + UNIQUE 충돌 방지 (DB MAX 직조회).
        var deliveryNo = await DocumentNumberHelper.NextNumberAsync(
            _db, _currentTenant.TenantId, "sales_deliveries", "delivery_no", prefix, ct);

        // 🔴 20260827작9 W4 — 자동생성 멱등 가드. 사장님: "사슬동작중 중복생성 절대금지".
        //   종전에는 OrderId 가 비었는지"만" 보고 곧바로 수주서를 만들었다.
        //   같은 거래명세서 저장이 두 번 타면(재시도·더블클릭·네트워크 반복) 수주서가 두 장 생겼다.
        //
        //   🔴 이건 자동발주에서 이미 한 번 난 사고와 같은 모양이다 —
        //      "is_auto=1 은 쓰기만 하고 읽지 않았다"(20260825작1 W2-0-B).
        //      표식을 남기기만 하고 되읽지 않으면 멱등이 성립하지 않는다.
        //      그래서 여기서는 is_auto=1 을 **읽어서** 재사용한다.
        //
        //   ⚠️ 재사용 조건을 좁게 잡는다 — 같은 테넌트·거래처·일자의 "자동생성분이면서
        //      아직 거래명세서가 붙지 않은" 수주서만. 이미 다른 명세서가 물린 수주서를
        //      재사용하면 서로 다른 거래가 한 수주서에 얽힌다(그게 더 큰 사고다).
        var reusableOrderId = !string.IsNullOrWhiteSpace(request.OrderId) ? null : await _db.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
            """
            SELECT o.order_id
              FROM sales_orders o
             WHERE o.tenant_id  = @Tid
               AND o.partner_id = @Pid
               AND o.order_date = @Date
               AND o.is_auto    = 1
               AND o.is_deleted = 0
               AND NOT EXISTS (SELECT 1 FROM sales_deliveries d
                                WHERE d.order_id  = o.order_id
                                  AND d.tenant_id = o.tenant_id)
             LIMIT 1
            """,
            new { Tid = _currentTenant.TenantId, Pid = request.PartnerId, Date = date },
            cancellationToken: ct));

        // DC-786 — 다시 쓸 때는 수주 머리를 잠근 뒤 아직 비어 있는지 한 번 더 본다. 그 사이 명세서가 붙었으면 새로 만든다.
        using var reuseTx = reusableOrderId is null ? null : await _unitOfWork.BeginTransactionAsync(ct);
        var reused = reuseTx is null ? null : await LockEmptyAutoOrderAsync(reuseTx, reusableOrderId!, ct);

        // 다이렉트 판매(수주 없이 바로 거래명세서) → 정합성을 위해 수주 자동생성(closed 상태)
        // 20260825작5: 자동 생성했을 때만 수주번호를 담아 호출자에게 돌려준다.
        // 종전에는 (deliveryId, deliveryNo) 만 반환해 화면이 진짜 수주번호를 알 길이 없었고,
        // 그래서 브레드크럼이 "수-yyyyMMdd-001" 을 문자열로 지어내 항상 -001 로 보였다.
        string? autoCreatedOrderNo = null;
        var linkedOrderId = request.OrderId;
        if (string.IsNullOrWhiteSpace(linkedOrderId))
        {
            if (reused is not null)
            {
                // 이미 만들어 둔 고아 자동수주서가 있다 — 새로 만들지 않고 그것에 붙인다. 내용은 저장한 뒤 이 전표에 맞춘다.
                linkedOrderId = reusableOrderId;
                autoCreatedOrderNo = reused.No;
            }
            else
            {

            var orderRepo2 = _unitOfWork.Repository<SalesOrder>();
            var orderItemRepo2 = _unitOfWork.Repository<SalesOrderItem>();

            var orderPrefix = $"수-{date:yyyyMMdd}-";
            var autoOrderNo = await DocumentNumberHelper.NextNumberAsync(
                _db, _currentTenant.TenantId, "sales_orders", "order_no", orderPrefix, ct);

            autoCreatedOrderNo = autoOrderNo;

            linkedOrderId = Guid.NewGuid().ToString();
            await orderRepo2.AddAsync(new SalesOrder
            {
                Id = linkedOrderId,
                OrderId = linkedOrderId,
                TenantId = _currentTenant.TenantId,
                OrderNo = autoOrderNo,
                PartnerId = request.PartnerId,
                EmployeeId = request.EmployeeId,
                OrderDate = date,
                DeliveryDate = date,
                Status = SalesOrderStatus.Closed,
                TotalAmount = request.Items.Sum(x => x.SupplyAmount),
                VatAmount = request.Items.Sum(x => x.VatAmount),
                Memo = request.Memo,
                IsAuto = true,

                // 20260825작5: 자동 생성 수주서도 작성자를 남긴다 — 거래명세서를 친 사람이 곧 작성자다.
                CreatedBy = _currentTenant.UserId
            });

            foreach (var line in request.Items)
            {
                await orderItemRepo2.AddAsync(new SalesOrderItem
                {
                    Id = Guid.NewGuid().ToString(),
                    OrderItemId = Guid.NewGuid().ToString(),
                    OrderId = linkedOrderId,
                    TenantId = _currentTenant.TenantId,
                    ItemId = line.ItemId?.Trim() ?? string.Empty,
                    OrderedQty = line.Qty,
                    DeliveredQty = line.Qty,
                    UnitPrice = line.UnitPrice,
                    SupplyAmount = line.SupplyAmount,
                    VatAmount = line.VatAmount,
                    ItemStatus = "closed"
                });
            }
            } // else — 재사용할 자동수주서가 없어 새로 만든 경우 (W4)
        }

        var deliveryId = AutoSourceDoc.DeliveryIdOf(_currentTenant.TenantId!, request.SaveKey);
        var delivery = new SalesDelivery
        {
            Id = deliveryId,
            DeliveryId = deliveryId,
            TenantId = _currentTenant.TenantId,
            DeliveryNo = deliveryNo,
            OrderId = linkedOrderId,
            PartnerId = request.PartnerId,
            EmployeeId = request.EmployeeId,
            DeliveryDate = date,
            SourceType = string.IsNullOrWhiteSpace(request.OrderId) ? "direct" : "from_order",
            Status = SalesDeliveryStatus.Draft,
            TotalAmount = request.Items.Sum(x => x.SupplyAmount),
            VatAmount = request.Items.Sum(x => x.VatAmount),
            Memo = request.Memo,

            // 20260825작5: 전표 작성자 기록. 사장님 결재 — created_by 는 user_id 체계로 통일한다.
            // 현황·순위표·분석의 사원별 집계가 이미 e.user_id = created_by 로 조인하고 있어 그 전제를 따른다.
            // employee_id(담당 영업사원)와는 의미가 다르다 — 이 값은 "누가 이 전표를 쳤나"다.
            CreatedBy = _currentTenant.UserId
        };
        await deliveryRepo.AddAsync(delivery);

        // 🔴 20260903작19 W4 — 사장님 오더: "매출도 매입과 동일하게 디폴트값(창고)에서 재고를 빼야지"
        //   종전엔 라인이 비면 **곧바로 테넌트 기본창고(MAIN)** 로 갔다. 상품마스터에 A창고를
        //   지정해 놔도 매출은 MAIN 으로 나가, A창고에 재고가 있어도 MAIN 이 음수가 됐다.
        //   매입(PurchaseService:2036)은 이미 상품마스터 단계를 보고 있었다 — 매출만 빠져 있었다.
        var itemDefaultWarehouses = await LoadItemDefaultWarehousesAsync(
            _currentTenant.TenantId!, request.Items.Select(x => x.ItemId ?? string.Empty), ct);

        foreach (var line in request.Items)
        {
            var warehouseId = ResolveLineWarehouse(
                line.WarehouseId, line.ItemId, itemDefaultWarehouses, defaultWarehouseId);

            await itemRepo.AddAsync(new SalesDeliveryItem
            {
                Id = Guid.NewGuid().ToString(),
                DeliveryItemId = Guid.NewGuid().ToString(),
                DeliveryId = deliveryId,
                TenantId = _currentTenant.TenantId,
                OrderItemId = line.OrderItemId,
                ItemId = line.ItemId,
                WarehouseId = warehouseId,
                Qty = line.Qty,
                UnitPrice = line.UnitPrice,
                SupplyAmount = line.SupplyAmount,
                VatAmount = line.VatAmount
            });
        }

        try
        {
            await _unitOfWork.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (!string.IsNullOrWhiteSpace(request.SaveKey) && AutoSourceDoc.IsSameId(ex))
        {
            // 20270101 — 같은 저장이 이미 끝나 있다. 명세서와 자동 수주를 한 번에 적으므로 둘 다 남지 않는다.
            throw new InvalidOperationException(AutoSourceDoc.AlreadySavedText, ex);
        }
        if (reuseTx is not null)
        {
            if (reused is not null)
                await AutoSourceDoc.SyncAsync(_unitOfWork.GetDbConnection(), reuseTx.DbTransaction, _currentTenant.TenantId!, purchase: false, deliveryId, reusableOrderId!, confirmed: false, ct);
            await reuseTx.CommitAsync(ct);
        }

        // 감사로그 — 거래명세서 생성 (초안)
        var delAfterJson = $"{{\"delivery_no\":\"{deliveryNo}\",\"partner_id\":\"{request.PartnerId}\",\"item_count\":{request.Items.Count}}}";
        await _audit.LogAsync("create", "sales_delivery", deliveryId, afterJson: delAfterJson, ct: ct);

        return (deliveryId, deliveryNo, autoCreatedOrderNo);
    }

    public async Task ConfirmDeliveryAsync(string deliveryId, ConfirmDeliveryRequest request, CancellationToken ct = default)
    {
        var deliveryRepo = _unitOfWork.Repository<SalesDelivery>();
        var deliveryItemRepo = _unitOfWork.Repository<SalesDeliveryItem>();
        var workflowRepo = _unitOfWork.Repository<WorkflowSetting>();
        var ledgerRepo = _unitOfWork.Repository<StockLedger>();

        // FindAsync 는 추적하지 않는다 — EF 가 들고 있던 옛 값이 아니라 지금 DB 값이 온다.
        var draft = (await deliveryRepo.FindAsync(x => x.Id == deliveryId)).FirstOrDefault()
            ?? throw new InvalidOperationException("거래명세서를 찾을 수 없습니다.");
        if (draft.Status != SalesDeliveryStatus.Draft)
        {
            throw new InvalidOperationException("확정 전인 전표만 확정할 수 있습니다.");
        }

        // 20261231 — 이 설정은 거래 앞에서 읽는다. 거래 안에서 재고를 잠그기 전에 보통 읽기를 하면 그때의 옛 재고를 보게 된다.
        var negativeStockSetting = await workflowRepo.FindAsync(x => x.SettingKey == "stock.negative_stock_allow" && x.IsActive);
        var negativeStockAllow = negativeStockSetting.FirstOrDefault()?.SettingValue == "true";

        // ── 단일 트랜잭션 (EF + Dapper 공유) ──
        // 브라운킴 지적 듀얼 트랜잭션 해소: EF의 DbContext 트랜잭션을 시작하고
        // Dapper는 DbContext의 실연결·트랜잭션으로 실행 → 중간 실패 시 전체 롤백.
        // 20261229 검증 권고 — 검사와 셈도 모두 이 거래 안에서 한다. 아래 검사에서 걸리면 커밋 없이 닫혀 전부 되돌아가고 초안으로 남는다.
        using var tx = await _unitOfWork.BeginTransactionAsync(ct);
        var conn = _unitOfWork.GetDbConnection();
        var dbTx = tx.DbTransaction;

        // 0) 잠그는 차례는 「수주 머리 → 명세서 머리 → 월마감 → 창고 → 창고 재고 → 수주 줄」이다. 확정과 매출취소가 같은 차례를 쓴다.
        //    매출취소는 잔액을 다시 셀 때 같은 업체의 명세서를 모두 읽는다. 명세서를 먼저 잡고 수주를 기다리면 둘이 서로를 기다린다.
        await LockOrderAsync(conn, dbTx, _currentTenant.TenantId, draft.OrderId, ct);

        //    상태를 먼저 「임시저장 → 확정」으로 바꿔 이 확정을 차지한다. 거의 동시에 온 확정 · 고쳐 저장 · 삭제는 여기서 한 줄로 선다.
        var claimed = await conn.ExecuteAsync(new CommandDefinition(
            """
            UPDATE sales_deliveries SET status='confirmed', updated_at=NOW(6)
             WHERE delivery_id=@Id AND tenant_id=@Tid AND status='draft'
            """,
            new { Id = deliveryId, Tid = _currentTenant.TenantId },
            transaction: dbTx, cancellationToken: ct));
        if (claimed == 0) throw new InvalidOperationException(PurchaseService.DraftTakenMessage);

        // 0-1) 20261231 — 이 전표에서 나갈 상품(조립 자재 포함)의 창고 재고를 잠근다. 두 사람이 같은 상품을 동시에 확정하면 한 사람씩 서서,
        //      뒤에 온 쪽이 앞에서 팔린 수량을 보고 검사한다.
        //      🔴 여기까지는 잠그는 읽기만 한다. 거래 안의 보통 읽기는 처음 읽은 때의 값을 계속 돌려주므로, 잠그기 전에 하나라도 하면
        //         잠근 뒤의 원장 합이 옛 값이 된다. 월마감 검사도 취소 · 이송과 같은 차례가 되게 재고 앞에서 한다.
        var deliveryDate = await conn.ExecuteScalarAsync<DateTime>(new CommandDefinition(
            "SELECT delivery_date FROM sales_deliveries WHERE delivery_id=@Id AND tenant_id=@Tid FOR UPDATE",
            new { Id = deliveryId, Tid = _currentTenant.TenantId }, transaction: dbTx, cancellationToken: ct));
        await ApprovalTriggerHelper.EnsureNotClosedAsync(conn, dbTx, _currentTenant.TenantId!, deliveryDate, ct);
        var lockedLines = (await conn.QueryAsync<(string? ItemId, string? WarehouseId)>(new CommandDefinition(
            "SELECT item_id, warehouse_id FROM sales_delivery_items WHERE delivery_id=@Id AND tenant_id=@Tid FOR UPDATE",
            new { Id = deliveryId, Tid = _currentTenant.TenantId }, transaction: dbTx, cancellationToken: ct))).ToList();
        //      그 사이 지워진 창고면 여기서 멈춘다. 지우는 중이면 끝나기를 기다렸다가 본다.
        await WarehouseTenantGuard.EnsureOpenForConfirmAsync(conn, dbTx, _currentTenant.TenantId!, lockedLines.Select(x => x.WarehouseId), ct);
        //      자재 명세와 재고 줄 목록은 이 거래 밖(다른 연결)에서 읽는다.
        var lockedItems = lockedLines.Select(x => x.ItemId).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        lockedItems.UnionWith((await LoadAssemblyMaterialsAsync(_db, null, _currentTenant.TenantId!, lockedItems, ct)).Select(x => x.MaterialItemId));
        var lockedRows = await StockRowLock.LockAsync(_db, null, conn, dbTx, _currentTenant.TenantId!, lockedItems, ct);

        //    머리와 줄은 차지한 뒤에 다시 읽는다. 그 사이 고쳐 저장됐으면 새 값이 온다.
        var delivery = (await deliveryRepo.FindAsync(x => x.Id == deliveryId)).First();
        if (lockedLines.Any(x => string.IsNullOrWhiteSpace(x.ItemId))) throw new InvalidOperationException(PurchaseService.BlankItemMessage);   // 20270101

        // 20261229 결함 49 — 고치기 전에 저장된 초안의 세금을 0원 검사와 분개 앞에서 바로잡는다.
        delivery.VatAmount = await DraftLineTax.FixAsync(conn, dbTx, delivery.TenantId, DraftLineTax.Delivery, deliveryId, ct) ?? delivery.VatAmount;

        // 합계 0원 판매는 확정 금지 — journal_lines CHECK 제약 위반 방지(§20 워크플로우 오염 차단).
        if (delivery.TotalAmount + delivery.VatAmount <= 0m)
        {
            throw new InvalidOperationException("합계가 0원인 거래명세서는 확정할 수 없습니다. 품목·수량·단가를 확인해주세요.");
        }

        var lines = await deliveryItemRepo.FindAsync(x => x.DeliveryId == deliveryId);
        // 20270101 — 0 이하 수량은 반품 기록 없이 재고를 늘리고, 뒤의 매출취소가 그만큼 다시 뺀다. 고치기 전에 저장된 초안이 있을 수 있어 확정에서도 본다.
        if (lines.Any(x => x.Qty <= 0m)) throw new InvalidOperationException("수량이 0 이하인 줄이 있어 확정할 수 없습니다. 수량을 고쳐 주세요. 돌려받은 물건은 판매반품으로 적어 주세요.");
        // 20270101 — 저장과 겹쳐 지워진 상품 · 업체면 여기서 멈춘다. 「중지」는 막지 않는다. 되돌리는 문(취소 · 반품)에는 넣지 않는다.
        await ItemTenantGuard.EnsureItemsNotDeletedAsync(conn, delivery.TenantId, lines.Select(x => x.ItemId), dbTx, ct);
        await PartnerTenantGuard.EnsurePartnersNotDeletedAsync(conn, delivery.TenantId, [delivery.PartnerId], dbTx, ct);
        await SourceLineGuard.Sales.EnsureForConfirmAsync(conn, dbTx, delivery.TenantId, deliveryId, ct);   // 20270101 — 수주 번호가 비어 있어도 본다

        // 조립상품(assembly) 자재 소비 — 「자재 + 그 조립 줄의 창고」로 모은다. 잠그는 사이 자재 명세가 바뀌었으면 안 잠근 상품이 섞이므로 멈춘다.
        var materials = await ExplodeAssemblyBomAsync(conn, dbTx, delivery.TenantId, lines, ct);
        if (materials.Any(m => !lockedItems.Contains(m.ItemId))) throw new InvalidOperationException(PurchaseService.DraftTakenMessage);

        if (!string.IsNullOrWhiteSpace(delivery.OrderId))
        {
            var allowSetting = await workflowRepo.FindAsync(x => x.SettingKey == "sales.over_delivery_allow" && x.IsActive);
            var overDeliveryAllow = allowSetting.FirstOrDefault()?.SettingValue == "true";
            await AddOrderDeliveredQtyAsync(conn, dbTx, delivery.TenantId, lines, overDeliveryAllow, ct);
        }

        if (!negativeStockAllow)
        {
            // 사장님 헌법 (2026-04-26): "재고로 판매 흐름이 막히면 안 된다"
            //   - 히트판 타겟 소기업 95%는 창고 1개. 창고 단위 필터로 막으면 판매 못 침.
            //   - 회사 합산(전 창고)으로 가용재고 판단. ledger 'out' 기표는 거래명세서 라인의
            //     warehouse_id 그대로 저장되어 DB 추적 유지(창고담당자·이송 데이터는 베타 이후 정리).
            //   - 다창고 고객용 Picking Strategy / 재고관리 모듈은 정식 버전 작지서로.
            // 20261231 — 줄마다 따로 보면 10개에서 6 + 6이 둘 다 지나간다. 전표 안의 같은 상품(낱개 줄 + 조립 자재)을 모두 더해 한 번 본다.
            // 20270101 — 잠글 때 재고 줄이 하나도 없던 상품에 그 사이 첫 입고로 줄이 생겼으면 멈춘다. 그 줄은 안 잠갔으므로 다른 사람이 지금 빼고 있어도
            //   기다리지 않았고, 아래 검사가 그 수량을 못 본다. 다시 누르면 그 줄에서 한 줄로 선다.
            var hadRow = lockedRows.Select(x => x.ItemId).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var rowsNow = await StockRowLock.ReadRowsAsync(conn, dbTx, delivery.TenantId, lockedItems, ct);
            if (rowsNow.Any(x => !hadRow.Contains(x.ItemId))) throw new InvalidOperationException("조금 전에 이 상품의 재고가 바뀌었습니다. 다시 확정해 주세요.");
            await EnsureStockForConfirmAsync(conn, dbTx, delivery, lines, materials, ct);
        }

        // stock_ledger UNIQUE 키 = (tenant_id, source_type, source_id, item_id, move_type, warehouse_id — 창고는 DB-117 에서 더해짐).
        //   같은 품목이 여러 줄이면 라인별로 적을 수 없으므로 「상품 + 창고」로 합산해 창고마다 한 줄 적는다.
        //   20261231 — 종전엔 상품별 한 줄을 첫 줄의 창고로 몰아 적어, 창고마다 빼는 item_stock 과 창고별 숫자가 어긋났다.
        //   단가는 라인별로 다를 수 있어 금액(SupplyAmount) 합을 그대로 보존하고, UnitCost 는 합산 단가(금액/수량)로 보정.
        //   20261229 — 검사가 모두 끝날 때까지는 목록에만 모은다. EF 에 먼저 얹어 두면, 자재가 모자라 멈춘 확정의 원장이
        //   같은 요청의 다음 확정(일괄 확정)에 섞여 저장된다.
        var ledgers = new List<StockLedger>();
        foreach (var grp in lines.GroupBy(x => (x.ItemId, x.WarehouseId)))
        {
            var first = grp.First();
            var qtySum = grp.Sum(x => x.Qty);
            var supplySum = grp.Sum(x => x.SupplyAmount);
            ledgers.Add(new StockLedger
            {
                TenantId = delivery.TenantId,
                ItemId = grp.Key.ItemId,
                WarehouseId = grp.Key.WarehouseId,
                PartnerId = delivery.PartnerId,
                EmployeeId = delivery.EmployeeId,
                LedgerDate = delivery.DeliveryDate,
                Ym = delivery.DeliveryDate.ToString("yyyy-MM"),
                MoveType = StockMoveType.Out,
                SourceType = "sales_delivery",
                SourceId = delivery.DeliveryId,
                DocNo = delivery.DeliveryNo,
                QtyIn = 0m,
                QtyOut = qtySum,
                UnitCost = qtySum != 0m ? supplySum / qtySum : first.UnitPrice,
                SupplyAmount = supplySum
            });
        }

        // 조립상품(assembly) BOM 폭파 — 자재별 추가 OUT 원장 생성. 음수재고 검사는 위에서 낱개 줄과 함께 끝냈다.
        ledgers.AddRange(materials.Select(m => new StockLedger
        {
            TenantId = delivery.TenantId,
            ItemId = m.ItemId,
            WarehouseId = m.WarehouseId,
            PartnerId = delivery.PartnerId,
            EmployeeId = delivery.EmployeeId,
            LedgerDate = delivery.DeliveryDate,
            Ym = delivery.DeliveryDate.ToString("yyyy-MM"),
            MoveType = StockMoveType.Out,
            SourceType = "bom_explosion",
            SourceId = delivery.DeliveryId,
            DocNo = delivery.DeliveryNo,
            QtyIn = 0m,
            QtyOut = m.Qty,
            UnitCost = 0m,
            SupplyAmount = 0m,
            Memo = "조립 자재소비"
        }));

        try
        {
            // 1) EF 변경 저장 (stock_ledger INSERT). 전표 상태와 수주 줄은 위에서 이미 같은 거래로 적었다.
            foreach (var ledger in ledgers) await ledgerRepo.AddAsync(ledger);
            await _unitOfWork.SaveChangesAsync(ct);

            // 2) item_stock 차감 (Dapper · 동일 tx) — 늘 같은 차례(품목 · 창고)로 잠가 두 확정이 서로를 기다리지 않게 한다.
            foreach (var line in lines.OrderBy(x => x.ItemId, StringComparer.Ordinal).ThenBy(x => x.WarehouseId, StringComparer.Ordinal))
            {
                const string updateStockSql = """
                    INSERT INTO item_stock (stock_id, tenant_id, item_id, warehouse_id, current_qty, avg_cost, last_updated_at)
                    VALUES (UUID(), @TenantId, @ItemId, @WarehouseId, -@Qty, @UnitCost, NOW(6))
                    ON DUPLICATE KEY UPDATE
                      current_qty = current_qty - @Qty,
                      last_updated_at = NOW(6)
                    """;

                await conn.ExecuteAsync(new CommandDefinition(
                    updateStockSql,
                    new
                    {
                        TenantId = delivery.TenantId,
                        ItemId = line.ItemId,
                        WarehouseId = line.WarehouseId,
                        Qty = line.Qty,
                        UnitCost = line.UnitPrice
                    },
                    transaction: dbTx,
                    cancellationToken: ct));
            }

            // 2-BOM) 조립 자재 item_stock 차감 — 봉합 (2026-06-23, 6차 전수조사 BOM-STOCK-ASYM P1):
            //   종전엔 ExplodeAssemblyBomAsync 가 자재 OUT 을 stock_ledger 에만 기록하고 item_stock 은
            //   차감하지 않아, 조립상품 판매 시 재고현황(item_stock 읽음)에 자재가 안 빠진 채 영구 부풀려졌다
            //   (헌법 #20). 방금 SaveChangesAsync(line 401)로 커밋된 이 delivery 의 bom_explosion OUT 원장을
            //   ★같은 EF 연결·같은 트랜잭션(conn=GetDbConnection, dbTx)으로★ 읽어 자재 item_stock 을 동일
            //   UPSERT 패턴으로 차감한다. _db(별개 연결)로 읽으면 미커밋 EF 원장이 안 보여 차감 0건(거짓 봉합)이
            //   되므로 반드시 conn+dbTx 로 읽는다(설계팀장 P0 지적). 비조립 상품은 원장 0건 → 차감 0회(회귀 없음).
            await conn.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO item_stock (stock_id, tenant_id, item_id, warehouse_id, current_qty, avg_cost, last_updated_at)
                SELECT UUID(), tenant_id, item_id, warehouse_id, -SUM(qty_out), 0, NOW(6)
                FROM stock_ledger
                WHERE tenant_id = @TenantId AND source_id = @DeliveryId AND source_type = 'bom_explosion'
                GROUP BY tenant_id, item_id, warehouse_id
                ON DUPLICATE KEY UPDATE
                  current_qty = current_qty + VALUES(current_qty),
                  last_updated_at = NOW(6)
                """,
                new { TenantId = delivery.TenantId, DeliveryId = delivery.DeliveryId },
                transaction: dbTx,
                cancellationToken: ct));

            // 2-A) 수주서 헤더 status 동기화 — delivery.OrderId 가 있을 때만.
            // §절대원칙 #20 (워크플로우 끊김 금지): item_status 만 갱신하고 헤더가 'draft' 로 남으면
            // 수주 목록에 "임시저장"으로 보임 → 사용자 혼란 + 거래명세서 변환 재시도 시 잔량 0 차단.
            // 4/29 SO-20260428-001 사고 진범. PurchaseService PO 헤더 동기화와 동일 패턴.
            if (!string.IsNullOrWhiteSpace(delivery.OrderId))
            {
                await SyncOrderStatusAsync(conn, dbTx, delivery.TenantId, delivery.OrderId, ct);
            }

            // 3) monthly_summary 매출 갱신 — 멱등 가드 (작4 P0-4, 동일 tx)
            await MonthlySummaryGuard.TryApplyAsync(
                conn, dbTx,
                tenantId: delivery.TenantId,
                date: delivery.DeliveryDate,
                sourceType: "delivery_confirmed",
                sourceId: delivery.DeliveryId,
                field: MonthlySummaryGuard.SummaryField.TotalSales,
                amount: delivery.TotalAmount,
                ct: ct);

            // 4) 회계 자동 기표 (차변 외상매출금 / 대변 매출+부가세예수금)
            await AutoJournalHelper.RecordSalesConfirmAsync(
                conn, dbTx,
                delivery.TenantId,
                delivery.DeliveryId,
                delivery.DeliveryNo,
                delivery.DeliveryDate,
                delivery.PartnerId,
                delivery.TotalAmount,
                delivery.VatAmount,
                delivery.EmployeeId,
                ct);

            // 5) partner_balance 매출 가산 — 트랜잭션 내부에서 처리 (RED-1 보강)
            //    이벤트 외부 발행 실패 시에도 partner_balance 정합성 보장.
            //    20261230 결함 56 — 저장값을 바꾸는 곳은 여기 한 곳이고 금액은 공급가 + 부가세다. 종전에는 커밋 뒤 알림이 한 번 더 더했다.
            await conn.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO partner_balance
                  (balance_id, tenant_id, partner_id,
                   total_sales, total_receipt, total_purchase, total_payment,
                   last_updated_at)
                VALUES
                  (UUID(), @TenantId, @PartnerId, @Amount, 0, 0, 0, NOW(6))
                ON DUPLICATE KEY UPDATE
                  total_sales     = total_sales + @Amount,
                  last_updated_at = NOW(6)
                """,
                new { TenantId = delivery.TenantId, PartnerId = delivery.PartnerId,
                      Amount = delivery.TotalAmount + delivery.VatAmount },
                transaction: dbTx, cancellationToken: ct));

            // 6) 전체 커밋 — EF + Dapper 쓰기가 원자적으로 확정
            await tx.CommitAsync(ct);

            // 감사로그 (트랜잭션 밖)
            await _audit.LogAsync("confirm", "sales_delivery", deliveryId, ct: ct);

            // 7) 이벤트 발행 (트랜잭션 밖) — 안전재고 알림 전용
            //    partner_balance는 위 트랜잭션에서 이미 처리. 이벤트 실패해도 정합성 영향 없음.
            try
            {
                var events = _services.GetService<IEventPublisher>();
                if (events is not null)
                {
                    var evt = new DeliveryConfirmedEvent(
                        TenantId: delivery.TenantId,
                        DeliveryId: delivery.DeliveryId,
                        PartnerId: delivery.PartnerId,
                        SupplyAmount: delivery.TotalAmount,
                        VatAmount: delivery.VatAmount,
                        TotalAmount: delivery.TotalAmount + delivery.VatAmount,
                        Items: lines.Select(l => new DeliveryItemEvent(
                            ItemId: l.ItemId,
                            Qty: l.Qty,
                            UnitPrice: l.UnitPrice,
                            Amount: l.Qty * l.UnitPrice)).ToList());
                    await events.PublishAsync("delivery.confirmed", evt, ct);
                }
            }
            catch (Exception evtEx)
            {
                await _audit.LogAsync("event_failed", "sales_delivery", deliveryId,
                    reason: $"delivery.confirmed: {evtEx.Message}", ct: ct);
            }
        }
        catch (Exception)
        {
            // 되돌린 확정의 원장이 이 작업 단위에 남아 다음 저장에 섞이지 않게 떼어 낸다.
            foreach (var ledger in ledgers) ledgerRepo.Detach(ledger);
            try { await tx.RollbackAsync(ct); } catch (Exception rbex) { Console.Error.WriteLine($"[SalesService] rollback failed: {rbex.Message}"); }
            throw;
        }

        // 결재 트리거: 결재 설정이 ON이면 결재 문서 자동 생성 (커밋 이후 실행)
        // 결재 트리거 실패는 거래 확정에 영향 없음 — 이미 커밋된 원장은 유효
        try
        {
            await ApprovalTriggerHelper.TryCreateApprovalAsync(_db,
                "delivery", delivery.DeliveryId, delivery.DeliveryNo,
                $"거래명세서 확정: {delivery.DeliveryNo}",
                delivery.TotalAmount + delivery.VatAmount,
                delivery.TenantId, delivery.EmployeeId ?? "system", "확정자", ct, _notifier);
        }
        catch (Exception ex)
        {
            // 결재 트리거 실패는 원장 무결성과 무관 — 로그만 남기고 무시
            System.Diagnostics.Trace.TraceWarning($"[ApprovalTrigger] 거래명세서 {delivery.DeliveryNo} 결재 트리거 실패: {ex.Message}");
        }
    }

    public async Task<DeliveryDetailDto?> GetDeliveryAsync(string deliveryId, string tenantId, bool canSeeReceivable, CancellationToken ct = default)
    {
        const string sql = """
                           SELECT
                               d.delivery_id AS DeliveryId,
                               d.delivery_no AS DeliveryNo,
                               d.delivery_date AS OrderDate,
                               d.partner_id AS PartnerId,
                               p.partner_name AS PartnerName,
                               (d.total_amount + d.vat_amount) AS TotalAmount,
                               d.vat_amount AS VatAmount,
                               d.total_amount AS SupplyAmount,
                               d.status AS Status,
                               d.memo AS Memo,
                               CAST(0 AS DECIMAL(15,2)) AS CashAmount,
                               CAST(0 AS DECIMAL(15,2)) AS CardAmount,
                               CAST(0 AS DECIMAL(15,2)) AS DiscountAmount,
                               d.employee_id AS EmployeeId,
                               e.emp_name AS EmployeeName,
                               o.order_no AS LinkedOrderNo,
                               -- DC-786 — 저절로 생긴 수주(is_auto)가 아니라 수주에서 넘어온 전표면 업체를 잠근다.
                               COALESCE(o.is_auto = 0, 0) AS PartnerLocked,
                               o.order_no AS SourceDocNo,
                               o.partner_id AS SourcePartnerId,
                               sp.partner_name AS SourcePartnerName,
                               ec.emp_name AS CreatedByName
                           FROM sales_deliveries d
                           LEFT JOIN partners p
                               ON p.partner_id = d.partner_id
                                  AND p.tenant_id = d.tenant_id
                           LEFT JOIN employees e
                               ON e.employee_id = d.employee_id
                                  AND e.tenant_id = d.tenant_id
                           LEFT JOIN sales_orders o
                               ON o.order_id = d.order_id
                                  AND o.tenant_id = d.tenant_id
                           LEFT JOIN partners sp
                               ON sp.partner_id = o.partner_id
                                  AND sp.tenant_id = o.tenant_id
                           LEFT JOIN employees ec
                               ON ec.user_id = d.created_by
                                  AND ec.tenant_id = d.tenant_id
                           WHERE d.delivery_id = @DeliveryId
                             AND d.tenant_id = @TenantId
                           """;

        var delivery = await _db.QueryFirstOrDefaultAsync<DeliveryDetailDto>(
            new CommandDefinition(sql, new { DeliveryId = deliveryId, TenantId = tenantId }, cancellationToken: ct));

        if (delivery is null)
        {
            return null;
        }

        const string itemSql = """
                               SELECT
                                   di.delivery_item_id AS DeliveryItemId,
                                   di.item_id AS ItemId,
                                   it.item_name AS ItemName,
                                   CAST(NULL AS CHAR(100)) AS Spec,
                                   it.unit AS Unit,
                                   di.qty AS Qty,
                                   di.unit_price AS UnitPrice,
                                   di.supply_amount AS Amount,
                                   di.vat_amount AS VatAmount,
                                   di.warehouse_id AS WarehouseId,
                                   CAST(NULL AS CHAR(500)) AS Memo,
                                   0 AS RowNo
                               FROM sales_delivery_items di
                               LEFT JOIN items it
                                   ON it.item_id = di.item_id
                                      AND it.tenant_id = di.tenant_id
                               WHERE di.delivery_id = @DeliveryId
                                 AND di.tenant_id = @TenantId
                               ORDER BY di.delivery_item_id
                               """;

        var items = (await _db.QueryAsync<DeliveryItemDto>(
                new CommandDefinition(itemSql, new { DeliveryId = deliveryId, TenantId = tenantId }, cancellationToken: ct)))
            .ToList();
        for (var i = 0; i < items.Count; i++)
        {
            items[i].RowNo = i + 1;
        }

        delivery.Items = items;

        // 20261230 결함 55 — 전미수금은 수금 화면 · 대시보드와 같은 식이다. 종전에는 이월잔액이 없는 회사만 수주 금액을 바닥으로 셈했다.
        if (canSeeReceivable)
        {
            delivery.PrevReceivable = await _db.ExecuteScalarAsync<decimal>(new CommandDefinition(
                $"SELECT t.amount FROM ({PartnerMoneyFormula.ReceivableByPartnerSql(PartnerMoneyFormula.OnePartner)}) t",
                new { delivery.PartnerId, TenantId = tenantId }, cancellationToken: ct));
        }

        const string todaySql = """
                                SELECT COALESCE(SUM(d.total_amount + d.vat_amount), 0)
                                FROM sales_deliveries d
                                WHERE d.tenant_id = @TenantId
                                  AND d.partner_id = @PartnerId
                                  AND d.delivery_date = CURDATE()
                                  AND d.status <> 'cancelled'
                                """;

        delivery.TodaySales = await _db.QueryFirstOrDefaultAsync<decimal>(
            new CommandDefinition(todaySql, new { TenantId = tenantId, delivery.PartnerId }, cancellationToken: ct));

        delivery.TodayReceipt = 0m;
        return delivery;
    }

    public async Task<List<DeliveryListDto>> GetDeliveriesAsync(
        string tenantId,
        DateTime? from = null,
        DateTime? to = null,
        string? partnerName = null,
        string? status = null,
        CancellationToken ct = default)
    {
        const string sql = """
                           SELECT
                               d.delivery_id AS DeliveryId,
                               d.delivery_no AS DeliveryNo,
                               d.delivery_date AS OrderDate,
                               d.partner_id AS PartnerId,
                               p.partner_name AS PartnerName,
                               (d.total_amount + d.vat_amount) AS TotalAmount,
                               d.vat_amount AS VatAmount,
                               d.total_amount AS SupplyAmount,
                               d.status AS Status,
                               d.memo AS Memo,
                               ec.emp_name AS CreatedByName,
                               (d.source_type = 'migration') AS IsMigrated,
                               -- R-B3: MigratedDocumentLock.IsIssueLocked 와 같은 판정(이관 AND 레거시 계산서 번호 0 아님)
                               -- R-B4(20260915작1 갈래 I): 99999999 = 레거시 「발행 안 함」 확정 → 명시 분기로 잠금
                               (d.source_type = 'migration' AND (d.legacy_tax_no = 99999999 OR COALESCE(d.legacy_tax_no, 0) <> 0)) AS IsIssueLocked
                           FROM sales_deliveries d
                           LEFT JOIN partners p
                               ON p.partner_id = d.partner_id
                                  AND p.tenant_id = d.tenant_id
                           LEFT JOIN employees ec
                               ON ec.user_id = d.created_by
                                  AND ec.tenant_id = d.tenant_id
                           WHERE d.tenant_id = @TenantId
                             AND (d.is_deleted = 0 OR d.is_deleted IS NULL)
                             AND d.status <> 'cancelled'
                             AND (@From IS NULL OR d.delivery_date >= @From)
                             AND (@To IS NULL OR d.delivery_date <= @To)
                             AND (@PartnerName IS NULL OR p.partner_name LIKE CONCAT('%', @PartnerName, '%'))
                             AND (@Status IS NULL OR d.status = @Status)
                           ORDER BY d.delivery_date DESC,
                                    d.delivery_no DESC
                           LIMIT 200
                           """;

        var rows = await _db.QueryAsync<DeliveryListDto>(
            new CommandDefinition(
                sql,
                new
                {
                    TenantId = tenantId,
                    From = from?.Date,
                    To = to?.Date,
                    PartnerName = partnerName,
                    Status = status
                },
                cancellationToken: ct));

        return rows.ToList();
    }

    public async Task UpdateDeliveryAsync(
        string deliveryId,
        UpdateDeliveryDto dto,
        string tenantId,
        string userId,
        CancellationToken ct = default)
    {
        const string assertSql = """
                                 SELECT status AS Status, delivery_date AS DeliveryDate, order_id AS OrderId
                                 FROM sales_deliveries
                                 WHERE delivery_id = @DeliveryId
                                   AND tenant_id = @TenantId
                                 """;

        var (status, oldDate, orderId) = await _db.QueryFirstOrDefaultAsync<(string? Status, DateTime DeliveryDate, string? OrderId)>(
            new CommandDefinition(assertSql, new { DeliveryId = deliveryId, TenantId = tenantId }, cancellationToken: ct));

        if (status is null)
        {
            throw new InvalidOperationException("거래명세서를 찾을 수 없습니다.");
        }

        // 🔴 20260915작1 갈래 G (R-B2 결재 「잠금」) — 이전 프로그램에서 가져온 거래명세서는 고치지 않는다.
        //   상태 검사보다 먼저 본다 — "draft 만 수정" 안내는 확정취소하면 고칠 수 있다고 읽히는데
        //   이관분은 확정취소도 막혀 있어 담당자가 막다른 길로 간다. 정정은 새 전표로.
        await MigratedDocumentLock.EnsureDeliveryEditableAsync(_db, deliveryId, tenantId, ct);

        if (!string.Equals(status, "draft", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("확정 전인 전표만 고칠 수 있습니다.");
        }

        if (dto.Items.Count == 0)
        {
            throw new InvalidOperationException("품목이 한 줄 이상 필요합니다.");
        }
        if (dto.Items.Any(x => x.Qty <= 0m)) throw new InvalidOperationException("수량은 0보다 커야 합니다.");   // 20270101 — 새 명세서와 같은 잣대

        // 🔴 W-G1-51 후1 E6 — 트랜잭션 · 머리 UPDATE 전에 본다(회사 값 = JWT 에서 온 인자).
        await ItemTenantGuard.EnsureItemsNotDeletedAsync(
            _db, tenantId, dto.Items.Select(x => x.ItemId), null, ct);
        await PartnerTenantGuard.EnsurePartnersNotDeletedAsync(_db, tenantId, [dto.PartnerId], null, ct);   // 20261231
        await WarehouseTenantGuard.EnsureOpenForSaveAsync(_db, tenantId, dto.Items.Select(x => x.WarehouseId), ct);   // 20261231

        // 20261229 결함 60 — 마감한 달의 전표는 고칠 수 없고, 마감한 달로 옮길 수도 없다.
        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tenantId, oldDate, ct);
        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tenantId, dto.OrderDate, ct);

        // 20261229 결함 49 — 화면이 보낸 세금을 품목의 세금 구분에 맞춘다. 전표 합은 아래에서 이 줄들로 셈한다.
        foreach (var x in dto.Items) x.Amount = LineTax.WonSupply(x.Amount);   // 20261230 D9 2번 — 공급가도 줄마다 원 단위
        var lineVats = await LineTaxNormalizer.NormalizeVatAsync(
            _db, null, tenantId, dto.Items.Select(x => new LineTaxInput(x.ItemId, x.Amount, x.VatAmount)).ToList(), ct);
        for (var i = 0; i < dto.Items.Count; i++) dto.Items[i].VatAmount = lineVats[i];

        // 폐기 (2026-08-25, 20260825작1, 사장님 결재): 1+1 자동 2배 제거 — 생성 경로(:112)와 동일 사유.
        //   두 경로를 함께 뺀다. 한쪽만 빼면 "만들 때와 고칠 때 수량이 달라지는" 더 나쁜 상태가 된다.

        // 다창고 정합 봉합(13차 후순위→봉합): 매입·BOM·매입반품과 동일하게 기본창고(MAIN) 우선 선택.
        // 기존 ORDER BY warehouse_id 는 알파벳순이라 다창고 환경에서 MAIN 아닌 창고가 선택되어
        // 판매 재고가 엉뚱한 창고에서 차감되는 비대칭(헌법 #20 워크플로우 정합). 단창고 환경은 동작 불변.
        const string whSql = """
                             SELECT warehouse_id
                             FROM warehouses
                             WHERE tenant_id = @TenantId
                               AND is_active = 1
                             ORDER BY (CASE WHEN wh_code IN ('MAIN','WH-MAIN') THEN 0 ELSE 1 END), wh_code
                             LIMIT 1
                             """;

        var defaultWarehouseId = await _db.QueryFirstOrDefaultAsync<string>(
            new CommandDefinition(whSql, new { TenantId = tenantId }, cancellationToken: ct));

        if (string.IsNullOrEmpty(defaultWarehouseId))
        {
            throw new InvalidOperationException("등록된 창고가 없습니다.");
        }

        var supplyAmount = dto.Items.Sum(x => x.Amount);
        var vatAmount = dto.Items.Sum(x => x.VatAmount);

        const string updateSql = """
                                 UPDATE sales_deliveries SET
                                     delivery_date = @OrderDate,
                                     partner_id = @PartnerId,
                                     memo = @Memo,
                                     total_amount = @SupplyAmount,
                                     vat_amount = @VatAmount,
                                     updated_at = NOW(6),
                                     updated_by = @UserId
                                 WHERE delivery_id = @DeliveryId
                                   AND tenant_id = @TenantId
                                   AND status = 'draft'
                                 """;

        // 트랜잭션으로 헤더 UPDATE + 품목 DELETE/INSERT를 원자적으로 묶는다.
        if (_db.State != ConnectionState.Open)
        {
            if (_db is System.Data.Common.DbConnection dbConn) await dbConn.OpenAsync(ct);
            else _db.Open();
        }
        using var tx = _db.BeginTransaction();
        try
        {
            // DC-786 — 수주에서 넘어온 전표는 업체를 못 바꾼다. 수주 머리를 먼저 잠근다(확정과 같은 차례).
            var order = await SourceLineGuard.Sales.LockHeadAsync(_db, tx, tenantId, orderId, ct);
            if (order is { IsAuto: false }) SourceLineGuard.Sales.EnsurePartnerKept(order, dto.PartnerId);
            var follows = order is { IsAuto: true } && await AutoOrderFollowsAsync(tx, tenantId, deliveryId, orderId!, order, dto.PartnerId, ct);

            // 종전: 머리 UPDATE 결과 행 수를 버려, 검사 뒤 다른 곳에서 확정되면 0행인데도 줄을 지우고 다시 넣었다 (W-G1-51 후1 §15-9 · K13).
            var headerUpdated = await _db.ExecuteAsync(new CommandDefinition(updateSql,
                new
                {
                    DeliveryId = deliveryId,
                    TenantId = tenantId,
                    OrderDate = dto.OrderDate.Date,
                    PartnerId = dto.PartnerId,
                    Memo = dto.Memo,
                    SupplyAmount = supplyAmount,
                    VatAmount = vatAmount,
                    UserId = string.IsNullOrEmpty(userId) ? null : userId
                },
                transaction: tx, cancellationToken: ct));
            if (headerUpdated != 1)
                throw new InvalidOperationException(DeliveryChangedElsewhereMessage);

            // 🔴 20260827작10 W1 — 지우기 전에 수주라인 링크를 읽어둔다.
            //   종전엔 라인을 전량 DELETE 하고 order_item_id 에 NULL 을 하드코딩해 다시 넣었다.
            //   ⇒ draft 거래명세서를 한 번만 수정 저장하면 수주라인 링크가 영구히 끊겼다.
            //
            //   🔴 이건 단순 데이터 손실이 아니다 — **가드가 뚫린다.**
            //      DeleteSalesOrderAsync 의 "판매전환된 라인 차단" 가드가 order_item_id 로 판정한다.
            //      링크가 NULL 이 되면 그 COUNT 가 0 이라 **이미 출고된 수주서가 삭제 가능해진다.**
            //
            //   🔴 화면이 다시 보내주는 방식으로는 못 고친다 —
            //      UpdateDeliveryAsync 가 받는 DeliveryItemDto 에는 OrderItemId 가 없고,
            //      조회 SQL 도 order_item_id 를 한 번도 읽지 않는다(실측).
            //      **화면은 받은 적 없는 값을 되돌려줄 수 없다.**
            //      작7 이 delivery_item_id 로 똑같이 겪은 사고다 — 한 계층 위에서 반복됐다.
            //      ⇒ 그래서 **서버가 보존한다.** 화면에 의존하지 않는다.
            // 20261229 결함 33 — 이음을 되살리는 셈은 DocumentLineLink 가 한다. 수주 이음이 없는 줄도 읽어야
            //   「그 품목이 옛 전표에 한 줄뿐인가」를 바르게 센다.
            // 20270101 — 이 전표의 수주 것이 아니거나 상품이 다른 이음은 비어 있는 것으로 읽는다. 그런 초안은 열어서 저장하면 풀린다.
            var oldLines = (await _db.QueryAsync<(string DeliveryItemId, string ItemId, string? OrderItemId)>(
                new CommandDefinition(
                    $"""
                    SELECT d.delivery_item_id AS DeliveryItemId, d.item_id AS ItemId, {SourceLineGuard.Sales.KeptLink} AS OrderItemId
                      FROM sales_delivery_items d
                     WHERE d.delivery_id = @DeliveryId AND d.tenant_id = @TenantId
                    """,
                    new { DeliveryId = deliveryId, TenantId = tenantId },
                    transaction: tx, cancellationToken: ct)))
                .Select(r => new DocumentLineLink.OldLine(r.DeliveryItemId, r.ItemId, r.OrderItemId))
                .ToList();
            var lineLinks = DocumentLineLink.Resolve(
                oldLines, dto.Items.Select(x => new DocumentLineLink.NewLine(x.DeliveryItemId, x.ItemId)).ToList());
            // DC-786 — 따라오는 수주의 줄은 아래에서 새로 적히므로 잇지 않는다. 처음부터 다 나간 수주라 남은 수량도 볼 것이 없다.
            if (follows) lineLinks = lineLinks.Select(x => x with { SourceLineId = null }).ToArray();

            await EnsureWithinOrderRemainingAsync(_db, tx, tenantId,
                lineLinks.Zip(dto.Items, (link, item) => (link.SourceLineId, item.Qty)), ct);

            await _db.ExecuteAsync(new CommandDefinition(
                "DELETE FROM sales_delivery_items WHERE delivery_id = @DeliveryId AND tenant_id = @TenantId",
                new { DeliveryId = deliveryId, TenantId = tenantId },
                transaction: tx, cancellationToken: ct));

            // 🔴 20260903작19 W4 — 사장님 오더: 매출도 상품등록 시 지정한 창고에서 뺀다.
            //   이 경로(수정 저장)는 신규 저장보다 더 나빴다 — 라인 창고를 **보지도 않고**
            //   무조건 테넌트 기본창고를 박았다. 화면에서 창고를 골라도 수정 한 번에 날아갔다.
            // 종전: 트랜잭션 없이 조회 → 수정 저장이 MySqlConnector 예외로 롤백(#372 · 대표 §252) — 20261127 후1 §15 로 tx 를 넘김
            var itemDefaultWarehouses = await LoadItemDefaultWarehousesAsync(
                tenantId, dto.Items.Select(x => x.ItemId ?? string.Empty), ct, tx);

            for (var i = 0; i < dto.Items.Count; i++)
            {
                var item = dto.Items[i];
                // 🔴 W1 — 원래 이 줄이 물고 있던 수주라인을 되붙인다.
                //   화면이 보내온 delivery_item_id 로 되짚는다(그 값은 DTO 에 있다 — 작7 이 뚫어놨다).
                //   ⚠️ 새로 추가된 줄은 delivery_item_id 가 없거나 사전에 없던 값이다 ⇒ NULL 이 정상.
                //      여기서 억지로 채우면 없던 사슬을 지어내는 것이라 더 나쁘다.
                // 20261229 결함 33 — 줄 번호가 안 왔어도 그 품목이 옛 줄 · 새 줄에 하나씩이면 같은 줄로 본다.
                //   줄 번호는 그대로 다시 쓴다. 새로 지으면 화면을 다시 열지 않고 한 번 더 저장할 때 또 끊긴다.
                var (keptLineId, keptOrderItemId) = lineLinks[i];

                await _db.ExecuteAsync(new CommandDefinition(
                    """
                    INSERT INTO sales_delivery_items
                        (delivery_item_id, delivery_id, tenant_id, order_item_id, item_id, warehouse_id,
                         qty, unit_price, supply_amount, vat_amount)
                    VALUES
                        (@DeliveryItemId, @DeliveryId, @TenantId, @OrderItemId, @ItemId, @WarehouseId,
                         @Qty, @UnitPrice, @SupplyAmount, @VatAmount)
                    """,
                    new
                    {
                        DeliveryItemId = keptLineId ?? Guid.NewGuid().ToString(),
                        DeliveryId = deliveryId,
                        TenantId = tenantId,
                        OrderItemId = keptOrderItemId,
                        item.ItemId,
                        // 🔴 라인 지정 → 상품마스터 기본창고 → 테넌트 기본창고 (사장님 오더 1·3번)
                        WarehouseId = ResolveLineWarehouse(
                            item.WarehouseId, item.ItemId?.Trim() ?? string.Empty,
                            itemDefaultWarehouses, defaultWarehouseId),
                        item.Qty,
                        item.UnitPrice,
                        SupplyAmount = item.Amount,
                        item.VatAmount
                    },
                    transaction: tx, cancellationToken: ct));
            }

            if (follows) await AutoSourceDoc.SyncAsync(_db, tx, tenantId, purchase: false, deliveryId, orderId!, confirmed: false, ct);

            tx.Commit();
        }
        catch (Exception)
        {
            try { tx.Rollback(); } catch (Exception rbex) { Console.Error.WriteLine($"[SalesService] rollback failed: {rbex.Message}"); }
            throw;
        }
    }

    public async Task DeleteDeliveryAsync(string deliveryId, string tenantId, CancellationToken ct = default)
    {
        // 사장님 지시 (2026-04-26): 거래명세서는 전자계산서 발행 전이면 삭제 가능.
        //   - 권한은 컨트롤러에서 SalesManager 정책으로 이미 강제됨.
        //   - 초안은 살아 있는 계산서가 있으면 거부, 확정분은 국세청에 보낸 계산서가 있으면 거부(20261229 결함 32).
        //   - status='draft'    → cancelled 표시
        //   - status='confirmed' → CancelConfirmedDeliveryAsync 로 Reverse 원장 발행
        //     (재고·원장·회계 모두 복귀, INSERT ONLY 원칙 유지).

        // 🔴 20260915작1 갈래 G (R-B2) — 이관 거래명세서는 삭제하지 않는다(확정분은 아래에서 확정취소로 넘어가므로
        //   거기서도 막히지만, 계산서·상태 안내보다 먼저 「가져온 자료」라고 알려준다).
        await MigratedDocumentLock.EnsureDeliveryEditableAsync(_db, deliveryId, tenantId, ct);

        var (status, deliveryDate) = await _db.QueryFirstOrDefaultAsync<(string? Status, DateTime DeliveryDate)>(new CommandDefinition(
            "SELECT status AS Status, delivery_date AS DeliveryDate FROM sales_deliveries WHERE delivery_id=@Id AND tenant_id=@Tid",
            new { Id = deliveryId, Tid = tenantId }, cancellationToken: ct));
        if (string.IsNullOrEmpty(status)) return; // 이미 없음

        if (string.Equals(status, "confirmed", StringComparison.OrdinalIgnoreCase))
        {
            // 확정된 거래는 Reverse 경로 — 재고·잔액·회계 무결성 유지.
            // 20261229 결함 32 — 계산서 · 수금 · 반품 · 마감 검사와 전송 전 계산서 끄기는 그 함수가 한다.
            await CancelConfirmedDeliveryAsync(deliveryId, tenantId, employeeId: null, ct);
            return;
        }

        // 살아 있는 계산서만 센다. 취소한 계산서까지 세면 그 명세서는 영영 못 지운다.
        var invoiced = await _db.QueryFirstOrDefaultAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM tax_invoices WHERE delivery_id=@Id AND tenant_id=@Tid AND status='issued'",
            new { Id = deliveryId, Tid = tenantId }, cancellationToken: ct));
        if (invoiced > 0)
        {
            throw new InvalidOperationException("전자계산서가 발행된 거래명세서는 삭제할 수 없습니다. 계산서를 먼저 취소해주세요.");
        }

        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tenantId, deliveryDate, ct);   // 결함 60

        var deleted = await _db.ExecuteAsync(
            new CommandDefinition(
                """
                UPDATE sales_deliveries
                SET status = 'cancelled',
                    updated_at = NOW(6)
                WHERE delivery_id = @DeliveryId
                  AND tenant_id = @TenantId
                  AND status = 'draft'
                """,
                new { DeliveryId = deliveryId, TenantId = tenantId },
                cancellationToken: ct));
        // 읽은 뒤에 다른 사람이 확정했으면 0줄이다. 지워진 것처럼 답하지 않는다.
        if (deleted == 0 && string.Equals(status, "draft", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(PurchaseService.DraftTakenMessage);

        await _audit.LogAsync("delete", "sales_delivery", deliveryId, ct: ct);
    }

    /// <summary>
    /// 확정된 거래명세서 취소 — Reverse 원장 발행으로 재고·잔액 복귀.
    /// 원장은 INSERT ONLY 원칙을 유지하고 move_type='in'의 역행 원장을 새로 기록한다.
    /// 조립상품(BOM 폭파)도 자재 역행 IN으로 복귀시킨다.
    /// </summary>
    public async Task CancelConfirmedDeliveryAsync(string deliveryId, string tenantId, string? employeeId, CancellationToken ct = default)
    {
        var header = await _db.QueryFirstOrDefaultAsync<dynamic>(new CommandDefinition(
            "SELECT delivery_id, delivery_no, order_id, partner_id, delivery_date, status, total_amount, vat_amount FROM sales_deliveries WHERE delivery_id=@Id AND tenant_id=@Tid",
            new { Id = deliveryId, Tid = tenantId }, cancellationToken: ct))
            ?? throw new InvalidOperationException("거래명세서를 찾을 수 없습니다.");

        // 🔴 20260915작1 갈래 G (R-B2) — 이관 거래명세서는 확정취소하지 않는다.
        //   확정취소는 재고 역행·매출 역분개를 새로 쓴다 → 레거시 원장·대사표와 어긋난다. 정정은 새 전표로.
        await MigratedDocumentLock.EnsureDeliveryEditableAsync(_db, deliveryId, tenantId, ct);

        if ((string)header.status != "confirmed")
        {
            throw new InvalidOperationException("확정한 전표만 취소할 수 있습니다. 확정 전인 전표는 삭제해 주세요.");
        }

        if (_db.State != ConnectionState.Open)
        {
            if (_db is System.Data.Common.DbConnection dbConn) await dbConn.OpenAsync(ct);
            else _db.Open();
        }
        using var tx = _db.BeginTransaction();
        try
        {
            // 0) 확정과 같은 차례로 잠근다 — 수주 머리 → 명세서 머리(ConfirmDeliveryAsync 0단계).
            await LockOrderAsync(_db, tx, tenantId, (string?)header.order_id, ct);

            //    20261229 — 상태를 먼저 「확정 → 취소」로 바꿔 이 취소를 차지한다. 잠금 말고는 거래의 첫 문장이어야 한다.
            //    거의 동시에 온 다른 취소는 여기서 기다렸다가 0줄을 받고, 잔액 · 재고를 건드리기 전에 멈춘다.
            var claimed = await _db.ExecuteAsync(new CommandDefinition(
                "UPDATE sales_deliveries SET status='cancelled', updated_at=NOW(6) WHERE delivery_id=@Id AND tenant_id=@Tid AND status='confirmed'",
                new { Id = deliveryId, Tid = tenantId }, transaction: tx, cancellationToken: ct));
            if (claimed == 0)
                throw new InvalidOperationException("확정한 전표만 취소할 수 있습니다. 확정 전인 전표는 삭제해 주세요.");

            DateTime dd = (DateTime)header.delivery_date;

            // 0-1) 20261229 결함 32 — 거절은 모두 여기서 끝낸다. 이 아래는 쓰기뿐이라 반쯤 되돌린 장부가 남지 않는다.
            var unsentInvoiceIds = await EnsureDeliveryCancelableAsync(tx, tenantId, deliveryId, dd, ct);

            // 0-2) 국세청에 보내기 전인 계산서는 함께 끈다(계산서 취소와 같은 함수).
            foreach (var invoiceId in unsentInvoiceIds)
            {
                await TaxInvoiceCancelStep.CancelInTxAsync(_db, tx, tenantId, invoiceId, employeeId, ct);
            }

            // 0-3) 20261231 — 되돌릴 상품(조립 자재 포함)의 창고 재고를 확정과 같은 차례로 먼저 잠근다.
            //      조립품을 먼저 되돌리고 자재를 뒤에 되돌리면, 자재부터 잠근 다른 확정과 서로를 기다린다.
            var stockItems = await _db.QueryAsync<string?>(new CommandDefinition(
                """
                SELECT item_id FROM sales_delivery_items WHERE delivery_id=@Id AND tenant_id=@Tid
                UNION
                SELECT item_id FROM stock_ledger WHERE tenant_id=@Tid AND source_type='bom_explosion' AND source_id=@Id
                """,
                new { Id = deliveryId, Tid = tenantId }, transaction: tx, cancellationToken: ct));
            await StockRowLock.LockAsync(_db, tx, _db, tx, tenantId, stockItems.OfType<string>(), ct);

            string ym = dd.ToString("yyyy-MM");

            // 1) 원본 완제품 OUT의 역행 IN 원장
            //   20261231 — 전표 줄이 아니라 확정 때 적힌 원장 줄을 뒤집는다(아래 조립 자재 · 매입반품 취소와 같은 꼴).
            //   첫 창고로 몰아 적힌 옛 전표도 원장이 적힌 창고로 돌아온다. item_stock 은 확정 때 전표 줄대로 뺐으므로 아래 3)에서 전표 줄대로 돌린다.
            var reverseGroups = (await _db.QueryAsync<WrittenStockRow>(new CommandDefinition(
                """
                SELECT item_id AS ItemId, warehouse_id AS Wh, qty_out AS Qty, unit_cost AS UnitPrice, supply_amount AS Supply
                  FROM stock_ledger
                 WHERE tenant_id=@Tid AND source_type='sales_delivery' AND source_id=@Id AND move_type='out'
                 ORDER BY item_id, warehouse_id
                """,
                new { Id = deliveryId, Tid = tenantId }, transaction: tx, cancellationToken: ct))).ToList();
            if (reverseGroups.Count == 0)
            {
                // 적힌 원장이 없는 옛 전표는 막지 않고 전표 줄을 「상품 + 창고」로 묶어 적는다.
                reverseGroups = (await _db.QueryAsync<WrittenStockRow>(new CommandDefinition(
                    """
                    SELECT item_id AS ItemId, warehouse_id AS Wh, SUM(qty) AS Qty, MIN(unit_price) AS UnitPrice, SUM(supply_amount) AS Supply
                      FROM sales_delivery_items WHERE delivery_id=@Id AND tenant_id=@Tid
                     GROUP BY item_id, warehouse_id ORDER BY item_id, warehouse_id
                    """,
                    new { Id = deliveryId, Tid = tenantId }, transaction: tx, cancellationToken: ct))).ToList();
            }
            foreach (var it in reverseGroups)
            {
                await _db.ExecuteAsync(new CommandDefinition(
                    """
                    INSERT INTO stock_ledger
                      (tenant_id, item_id, warehouse_id, partner_id, employee_id, ledger_date, ym,
                       move_type, source_type, source_id, doc_no, qty_in, qty_out, unit_cost, supply_amount, memo)
                    VALUES
                      (@Tid, @ItemId, @Wh, @PartnerId, @EmpId, @Date, @Ym,
                       'in', 'sales_cancel', @Did, @DocNo, @Qty, 0, @UnitPrice, @Supply, '매출취소 Reverse')
                    """,
                    new
                    {
                        Tid = tenantId,
                        ItemId = it.ItemId,
                        Wh = it.Wh,
                        PartnerId = (string)header.partner_id,
                        EmpId = employeeId,
                        Date = dd, Ym = ym,
                        Did = deliveryId,
                        DocNo = (string)header.delivery_no,
                        Qty = it.Qty,
                        UnitPrice = it.UnitPrice,
                        Supply = it.Supply
                    },
                    transaction: tx, cancellationToken: ct));
            }

            // 2) BOM 폭파 자재의 역행 IN 원장 (조립상품 판매였다면)
            const string bomReverseSql = """
                INSERT INTO stock_ledger (tenant_id, item_id, warehouse_id, partner_id, employee_id,
                  ledger_date, ym, move_type, source_type, source_id, doc_no, qty_in, qty_out, unit_cost, supply_amount, memo)
                SELECT @Tid, l.item_id, l.warehouse_id, l.partner_id, @EmpId,
                  @Date, @Ym, 'in', 'bom_explosion_cancel', @Did, @DocNo,
                  l.qty_out, 0, 0, 0, '조립취소 자재복귀'
                FROM stock_ledger l
                WHERE l.source_id=@Did AND l.source_type='bom_explosion' AND l.tenant_id=@Tid
                """;
            await _db.ExecuteAsync(new CommandDefinition(bomReverseSql,
                new
                {
                    Tid = tenantId,
                    EmpId = employeeId,
                    Date = dd, Ym = ym,
                    Did = deliveryId,
                    DocNo = (string)header.delivery_no
                },
                transaction: tx, cancellationToken: ct));

            // 3) item_stock 복귀 — 완제품
            await _db.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO item_stock (stock_id, tenant_id, item_id, warehouse_id, current_qty, avg_cost, last_updated_at)
                SELECT UUID(), @Tid, item_id, warehouse_id, qty, unit_price, NOW(6)
                FROM sales_delivery_items WHERE delivery_id=@Did AND tenant_id=@Tid
                ORDER BY item_id, warehouse_id
                ON DUPLICATE KEY UPDATE current_qty = current_qty + VALUES(current_qty), last_updated_at=NOW(6)
                """,
                new { Tid = tenantId, Did = deliveryId },
                transaction: tx, cancellationToken: ct));

            // 3-BOM) item_stock 복귀 — 조립 자재 (봉합 2026-06-23, 6차 BOM-STOCK-ASYM P1 대칭):
            //   확정 시 자재 item_stock 을 차감(2-BOM)하므로, 취소 시에도 반드시 자재 item_stock 을 복귀해야
            //   짝이 맞는다. 누락하면 취소할 때마다 자재가 영구 손실된다(헌법 #20 재위반). 원본 bom_explosion
            //   OUT 원장 기준으로 +SUM(qty_out) 복귀. 이 원장은 확정 시 이미 커밋된 과거 데이터라 _db+tx 로 조회 가능.
            await _db.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO item_stock (stock_id, tenant_id, item_id, warehouse_id, current_qty, avg_cost, last_updated_at)
                SELECT UUID(), tenant_id, item_id, warehouse_id, SUM(qty_out), 0, NOW(6)
                FROM stock_ledger
                WHERE tenant_id=@Tid AND source_id=@Did AND source_type='bom_explosion'
                GROUP BY tenant_id, item_id, warehouse_id
                ON DUPLICATE KEY UPDATE current_qty = current_qty + VALUES(current_qty), last_updated_at=NOW(6)
                """,
                new { Tid = tenantId, Did = deliveryId },
                transaction: tx, cancellationToken: ct));

            // 3-O) 20261229 결함 31 — 확정 때 올린 수주 나간 수량과 수주 상태를 되돌린다.
            if (!string.IsNullOrWhiteSpace((string?)header.order_id))
            {
                await RevertOrderDeliveredQtyAsync(_db, tx, tenantId, deliveryId, (string)header.order_id, ct);
            }

            // 20261229 결함 32 — 살아 있는 수금이 있으면 위에서 거절하므로 아래 수금 끄기는 이제 0건이다.
            // 🔴 20260917 [3-V] 병렬이슈45 (PM 추가 지시 · R2) — 끄기 전에 꺼질 수금을 읽어 둔다: 수금마다 취소 역분개(원 수금일 · 원 분개 없으면 역분개 없음 = R1 규칙).
            //   종전엔 is_active=0 만 하고 역분개를 안 남겨 외상매출금·현금 분개가 살아 있었다(수금 삭제 경로 R1 봉합과 비대칭).
            var collectionsToVoid = (await _db.QueryAsync<(string CollectionId, string PartnerId, decimal Amount, string? Method, DateTime Date)>(new CommandDefinition(
                """
                SELECT collection_id AS CollectionId, partner_id AS PartnerId, amount AS Amount, collection_method AS Method, collection_date AS Date
                FROM collections
                WHERE tenant_id=@Tid AND ref_doc_type='sales_delivery' AND ref_doc_id=@Did AND is_active=1
                """,
                new { Tid = tenantId, Did = deliveryId },
                transaction: tx, cancellationToken: ct))).ToList();

            // 4) 연결된 수금(collections) 무효화 — ref_doc이 이 명세서인 수금 전부
            var voidedCollections = await _db.ExecuteAsync(new CommandDefinition(
                """
                UPDATE collections
                SET is_active=0, updated_at=NOW(6)
                WHERE tenant_id=@Tid AND ref_doc_type='sales_delivery' AND ref_doc_id=@Did AND is_active=1
                """,
                new { Tid = tenantId, Did = deliveryId },
                transaction: tx, cancellationToken: ct));

            // 4-J) 병렬이슈45 — 꺼진 수금마다 수금 취소 역분개(같은 트랜잭션).
            foreach (var vc in collectionsToVoid)
            {
                await AutoJournalHelper.RecordCollectionCancelAsync(
                    _db, tx, tenantId, vc.CollectionId, vc.Date,
                    vc.PartnerId, vc.Amount, vc.Method, employeeId, ct);
            }

            // 5) partner_balance 재계산 (매출 차감 + 수금 역산)
            //
            // 🔴 20260828작14 W7 — P0-3 봉합: 반품을 반드시 뺀다.
            //   사고: 종전엔 total_sales 를 sales_deliveries 합계로만 통째로 다시 썼다.
            //        확정 시엔 `+ @Amount`, 반품 시엔 `- @Amount` 로 증감해 쌓아온 값인데,
            //        명세서 하나를 취소하는 순간 그 누적이 통째로 덮여 **과거 반품이 증발**했다.
            //   증상: 4월에 200만원 반품 처리 → 5월에 전혀 무관한 오타 명세서 1장 취소
            //        → 4월 반품이 사라지고 미수가 부활한다. 오류도 경고도 없이 조용하다.
            //   ⚠️ 매입에는 이 코드가 없다 — 복붙할 원본이 없어 신규 설계다.
            //      (매입채무 ≠ 외상매출금 이므로 매입 코드를 그대로 가져오면 안 된다)
            // 🔴 20260915작1 3판 R2 (설계 §20 #11 · P5) — 재집계를 증분 규칙과 같게:
            //   (20261230 결함 56 부터 공급가는 모두 공급가 + 부가세다.)
            //   증분 = 확정 시 +공급가(`:677-692` · 이관은 partner_balance 무기록 `MdbMigrationService`) · 반품 확정 −공급가(ref 무관) · 수금 +금액(ref 무관 `CollectionService`).
            //   종전 재집계는 ① 이관 명세서까지 total_sales 에 넣고(이관 이중) ② 수금을 sales_delivery 로만 좁혀 이월 수금(legacy_balance)을 지웠다(이월 수금 소실).
            //   → total_sales = 확정·invoiced 명세서(이관 제외 · 항상) − 확정 반품(DESCRIBE: sales_returns 에 source_type 없음 · 이관은 반품을 안 만든다)
            //     total_receipt = 활성 수금 ref 무관(이관 제외). R1 P2 와 같이 invoiced 포함(전이 경로 0건이라도 값이 생기면 빠지지 않게).
            await _db.ExecuteAsync(new CommandDefinition(
                """
                UPDATE partner_balance pb
                SET total_sales = COALESCE((SELECT SUM(total_amount + vat_amount) FROM sales_deliveries
                                            WHERE tenant_id=@Tid AND partner_id=@Pid AND status IN ('confirmed','invoiced')
                                              AND COALESCE(source_type,'') <> 'migration' AND is_deleted = 0
                                              AND delivery_id <> @Did), 0)
                                - COALESCE((SELECT SUM(total_amount + vat_amount) FROM sales_returns
                                            WHERE tenant_id=@Tid AND partner_id=@Pid AND status='confirmed' AND is_deleted = 0), 0),
                    total_receipt = COALESCE((SELECT SUM(amount) FROM collections
                                              WHERE tenant_id=@Tid AND partner_id=@Pid AND is_active=1
                                                AND COALESCE(source_type,'') <> 'migration'), 0),
                    last_updated_at = NOW(6)
                WHERE tenant_id=@Tid AND partner_id=@Pid
                """,
                // 🔴 3판 R2 — 지금 취소 중인 명세서를 @Did 로 뺀다. 20261229 부터 상태는 거래 첫 문장에서 이미 'cancelled' 라 두 번 빠져도 값은 같다(G9-d 실측: 안 빼면 total_sales 가 그대로 남음 · 종전 코드도 같은 결함).
                new { Tid = tenantId, Pid = (string)header.partner_id, Did = deliveryId },
                transaction: tx, cancellationToken: ct));

            // 6) 회계 역분개 — RecordSalesConfirmAsync 대칭 (차변 매출+부가세예수금 / 대변 외상매출금)
            var noOriginalJournal = false;
            if ((decimal)header.total_amount != 0m || (decimal)header.vat_amount != 0m)
            {
                var reversed = await AutoJournalHelper.RecordSalesDeliveryCancelAsync(
                    _db, tx,
                    tenantId,
                    deliveryId,
                    (string)header.delivery_no,
                    dd,
                    (string)header.partner_id,
                    (decimal)header.total_amount,
                    (decimal)header.vat_amount,
                    employeeId,
                    ct);
                // 20261229 — 먼저 온 취소가 이미 끝났다. 위에서 바꾼 잔액 · 재고를 함께 되돌리려고 멈춘다.
                if (reversed == ReverseResult.AlreadyReversed)
                    throw new InvalidOperationException("확정한 전표만 취소할 수 있습니다. 확정 전인 전표는 삭제해 주세요.");
                // 결함 46 — 되돌릴 분개가 없어도 취소는 한다. 흔적만 남긴다.
                noOriginalJournal = reversed == ReverseResult.NoOriginal;
                if (noOriginalJournal)
                    System.Diagnostics.Trace.TraceWarning($"[SalesService] 매출취소 — 되돌릴 매출 분개가 없습니다. delivery={deliveryId}");
            }

            // 7) monthly_summary 매출 역산 — ConfirmDeliveryAsync TryApplyAsync 대칭 차감
            // 봉합 (2026-06-23, 5차 전수조사 SALES-01 P1):
            //   종전엔 sourceId 를 확정과 동일한 deliveryId 로 호출했다. MonthlySummaryGuard 의 멱등 키는
            //   (tenant_id, source_type, source_id, field_name) UNIQUE 이므로, 확정 때 이미 그 키로
            //   monthly_summary_sources 행이 들어가 있어 취소 호출은 INSERT IGNORE 충돌(inserted==0) →
            //   return false 로 차감 SQL 자체가 실행되지 않았다. 결과: 확정 매출을 취소해도
            //   monthly_summary.total_sales 가 영영 안 줄어 월매출이 부풀려진 채 고정(헌법 #20 무결성 위반).
            //   해법: 취소 역산은 확정과 다른 sourceId("{deliveryId}:cancel")를 써 키를 분리한다.
            //   → -total 차감이 1회 정상 적용되고, 멱등도 유지(이중 취소 시 두번째는 같은 :cancel 키로 충돌·스킵).
            //   확정 측(457행)은 순수 deliveryId 유지 — 양측 키 분리가 봉합의 핵심이므로 동시 변경 금지.
            //   금액 출처: 확정=delivery.TotalAmount, 취소=header.total_amount. confirmed 상태에서
            //   total_amount 를 갱신하는 코드는 없어 두 값은 항상 일치(절대값 대칭 보장).
            await MonthlySummaryGuard.TryApplyAsync(
                _db, tx,
                tenantId: tenantId,
                date: dd,
                sourceType: "delivery_confirmed",
                sourceId: $"{deliveryId}:cancel",
                field: MonthlySummaryGuard.SummaryField.TotalSales,
                amount: -(decimal)header.total_amount,
                ct: ct);

            tx.Commit();

            await _audit.LogAsync("cancel", "sales_delivery", deliveryId,
                beforeJson: $"{{\"status\":\"confirmed\"}}",
                afterJson: "{\"status\":\"cancelled\",\"reverse_ledger\":true" + (noOriginalJournal ? ",\"journal\":\"no_original\"" : "") + "}", ct: ct);
        }
        catch (Exception)
        {
            try { tx.Rollback(); } catch (Exception rbex) { Console.Error.WriteLine($"[SalesService] rollback failed: {rbex.Message}"); }
            throw;
        }
    }

    /// <summary>수주 머리를 잠근다(20261229). 같은 수주의 확정과 매출취소가 한 번에 하나씩만 돌게 한다. 수주가 없으면 하지 않는다.</summary>
    /// <remarks>잠그는 읽기만 하므로 거래의 「읽은 때」를 앞당기지 않는다 — 기다린 뒤의 조회가 옛 값을 보지 않는다.</remarks>
    private static async Task LockOrderAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, string? orderId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(orderId)) return;
        await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT order_id FROM sales_orders WHERE order_id=@Oid AND tenant_id=@Tid FOR UPDATE",
            new { Oid = orderId, Tid = tenantId }, transaction: tx, cancellationToken: ct));
    }

    /// <summary>
    /// 수주에서 넘어온 줄이 수주에 남은 수량을 넘으면 거절한다(20261230 · 매입 고쳐 저장과 같다). 확정이 「넘게 내보내기」를 허용하면 여기서도 허용한다.
    /// </summary>
    private static async Task EnsureWithinOrderRemainingAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, IEnumerable<(string? OrderItemId, decimal Qty)> lines, CancellationToken ct)
    {
        var wanted = lines.Where(x => !string.IsNullOrWhiteSpace(x.OrderItemId))
            .GroupBy(x => x.OrderItemId!).ToDictionary(g => g.Key, g => g.Sum(x => x.Qty));
        if (wanted.Count == 0) return;

        var allow = await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
            """
            SELECT setting_value FROM workflow_settings
             WHERE tenant_id=@Tid AND setting_key='sales.over_delivery_allow' AND is_active=1 LIMIT 1
            """,
            new { Tid = tenantId }, transaction: tx, cancellationToken: ct));
        if (allow == "true") return;

        var orderLines = (await conn.QueryAsync<(string OrderItemId, string ItemName, string OrderId)>(new CommandDefinition(
            """
            SELECT soi.order_item_id AS OrderItemId, COALESCE(i.item_name, '품목') AS ItemName, soi.order_id AS OrderId
              FROM sales_order_items soi
              LEFT JOIN items i ON i.item_id = soi.item_id AND i.tenant_id = soi.tenant_id
             WHERE soi.tenant_id=@Tid AND soi.order_item_id IN @Ids
            """,
            new { Tid = tenantId, Ids = wanted.Keys.ToArray() }, transaction: tx, cancellationToken: ct))).ToList();
        foreach (var order in orderLines.GroupBy(x => x.OrderId))
        {
            var left = await OrderRemaining.OfAsync(OrderRemaining.Sales, conn, tx, tenantId, order.Key, ct);
            foreach (var line in order)
            {
                var remaining = left.GetValueOrDefault(line.OrderItemId);
                if (wanted[line.OrderItemId] > remaining)
                {
                    throw new InvalidOperationException(
                        $"「{line.ItemName}」은(는) 수주에 남은 수량이 {remaining:#,0.###}개입니다. {wanted[line.OrderItemId]:#,0.###}개로 고칠 수 없습니다.");
                }
            }
        }
    }

    /// <summary>
    /// 확정한 명세서의 수량을 수주 나간 수량에 더하고 줄 상태를 정한다(20261229 검증 권고). 되돌리는 짝은 <see cref="RevertOrderDeliveredQtyAsync"/>.
    /// </summary>
    /// <remarks>읽은 값에 더해 통째로 적지 않고 「지금 값 + 이번 수량」으로 더한다. 넘게 내보내기를 막는 검사도 같은 문장이 한다.</remarks>
    private static async Task AddOrderDeliveredQtyAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, IEnumerable<SalesDeliveryItem> lines, bool overAllow, CancellationToken ct)
    {
        var groups = lines.Where(x => !string.IsNullOrWhiteSpace(x.OrderItemId))
            .GroupBy(x => x.OrderItemId!).OrderBy(g => g.Key, StringComparer.Ordinal);
        foreach (var group in groups)
        {
            var arg = new { OrderItemId = group.Key, Tid = tenantId, Qty = group.Sum(x => x.Qty), OverAllow = overAllow };
            // 한 표짜리 UPDATE 는 SET 을 왼쪽부터 셈한다 — item_status 는 이미 늘어난 delivered_qty 로 정해진다.
            var added = await conn.ExecuteAsync(new CommandDefinition(
                """
                UPDATE sales_order_items
                   SET delivered_qty = delivered_qty + @Qty,
                       item_status = CASE WHEN delivered_qty <= 0 THEN 'pending'
                                          WHEN delivered_qty < ordered_qty THEN 'partial'
                                          ELSE 'closed' END
                 WHERE order_item_id=@OrderItemId AND tenant_id=@Tid
                   AND (@OverAllow = 1 OR delivered_qty + @Qty <= ordered_qty)
                """,
                arg, transaction: tx, cancellationToken: ct));
            if (added > 0 || overAllow) continue;   // 넘게 내보내기를 켜면 이어진 수주 줄이 없어도 지나간다(전과 같음).

            var exists = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM sales_order_items WHERE order_item_id=@OrderItemId AND tenant_id=@Tid",
                arg, transaction: tx, cancellationToken: ct)) > 0;
            throw new InvalidOperationException(exists
                ? "수주 잔량을 초과하여 출고할 수 없습니다."
                : "매칭된 수주 라인을 찾을 수 없습니다.");
        }
    }

    /// <summary>
    /// 취소한 명세서가 올려 둔 수주 나간 수량을 뺀다(20261229 결함 31). 확정이 올린 줄(<c>order_item_id</c>)만 뺀다.
    /// </summary>
    /// <remarks>
    /// 수주 없이 바로 낸 명세서의 자동 수주는 그 명세서 하나만을 위한 것이라 「취소」로 둔다. 안 그러면 미납품으로 뜬다.
    /// 이미 틀어져 있던 옛 나간 수량은 짐작으로 고치지 않는다.
    /// </remarks>
    private static async Task RevertOrderDeliveredQtyAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, string deliveryId, string orderId, CancellationToken ct)
    {
        var isAuto = await conn.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT is_auto FROM sales_orders WHERE order_id=@Oid AND tenant_id=@Tid",
            new { Oid = orderId, Tid = tenantId }, transaction: tx, cancellationToken: ct));
        if (isAuto)
        {
            await conn.ExecuteAsync(new CommandDefinition(
                """
                UPDATE sales_order_items SET delivered_qty=0, item_status='pending' WHERE order_id=@Oid AND tenant_id=@Tid;
                UPDATE sales_orders SET status='cancelled', updated_at=NOW(6) WHERE order_id=@Oid AND tenant_id=@Tid;
                """,
                new { Oid = orderId, Tid = tenantId }, transaction: tx, cancellationToken: ct));
            return;
        }

        var lines = (await conn.QueryAsync<DeliveredLineRow>(new CommandDefinition(
            """
            SELECT order_item_id AS OrderItemId, SUM(qty) AS Qty FROM sales_delivery_items
             WHERE delivery_id=@Did AND tenant_id=@Tid AND COALESCE(order_item_id, '') <> ''
             GROUP BY order_item_id ORDER BY order_item_id
            """,
            new { Did = deliveryId, Tid = tenantId }, transaction: tx, cancellationToken: ct))).ToList();
        foreach (var line in lines)
        {
            // 한 표짜리 UPDATE 는 SET 을 왼쪽부터 셈한다 — item_status 는 이미 줄어든 delivered_qty 로 정해진다.
            await conn.ExecuteAsync(new CommandDefinition(
                """
                UPDATE sales_order_items
                   SET delivered_qty = GREATEST(0, delivered_qty - @Qty),
                       item_status = CASE WHEN delivered_qty <= 0 THEN 'pending'
                                          WHEN delivered_qty < ordered_qty THEN 'partial'
                                          ELSE 'closed' END
                 WHERE order_item_id=@OrderItemId AND tenant_id=@Tid
                """,
                new { line.Qty, line.OrderItemId, Tid = tenantId }, transaction: tx, cancellationToken: ct));
        }

        await SyncOrderStatusAsync(conn, tx, tenantId, orderId, ct);
    }

    /// <summary>수주 머리 상태를 다시 셈한다. 확정과 취소가 같이 부른다.</summary>
    /// <remarks>20261230 — 남은 수량은 전환과 같은 셈(<see cref="OrderRemaining"/>)을 쓴다. 수주 줄과 안 이어진 같은 품목까지 다 나갔으면 출고완료다.</remarks>
    private static async Task SyncOrderStatusAsync(
        IDbConnection conn, IDbTransaction? tx, string tenantId, string orderId, CancellationToken ct)
    {
        var status = await conn.ExecuteScalarAsync<string>(new CommandDefinition(
            $"""
            SELECT CASE WHEN SUM(soi.item_status = 'closed' OR r.order_item_id IS NULL) = COUNT(*) THEN 'closed'
                        WHEN SUM(soi.item_status IN ('closed', 'partial') OR r.order_item_id IS NULL OR r.left_qty < soi.ordered_qty) > 0 THEN 'partial'
                        ELSE 'confirmed' END
              FROM sales_order_items soi
              LEFT JOIN ({OrderRemaining.Sales}) r ON r.order_item_id = soi.order_item_id
             WHERE soi.order_id = @OrderId AND soi.tenant_id = @TenantId
            """,
            new { OrderId = orderId, TenantId = tenantId }, transaction: tx, cancellationToken: ct));
        await conn.ExecuteAsync(new CommandDefinition(
            "UPDATE sales_orders SET status = @Status, updated_at = NOW(6) WHERE order_id = @OrderId AND tenant_id = @TenantId",
            new { Status = status, OrderId = orderId, TenantId = tenantId }, transaction: tx, cancellationToken: ct));
    }

    private sealed class DeliveredLineRow
    {
        public string OrderItemId { get; init; } = string.Empty;
        public decimal Qty { get; init; }
    }

    /// <summary>
    /// 확정된 명세서를 취소해도 되는지 본다(20261229 결함 32 · DC-723 · DC-215). 하나라도 걸리면 예외, 쓰기는 하지 않는다.
    /// </summary>
    /// <returns>함께 꺼야 할, 국세청에 보내기 전인 계산서 번호들.</returns>
    private async Task<List<string>> EnsureDeliveryCancelableAsync(
        IDbTransaction tx, string tenantId, string deliveryId, DateTime deliveryDate, CancellationToken ct)
    {
        var arg = new { Tid = tenantId, Did = deliveryId };
        CommandDefinition Cmd(string sql) => new(sql, arg, transaction: tx, cancellationToken: ct);

        // 계산서 줄을 잠그고 읽는다 — 보는 사이에 국세청으로 나가지 않게.
        var invoices = (await _db.QueryAsync<LiveInvoiceRow>(Cmd(
            $"""
            SELECT invoice_id AS InvoiceId, issued_at AS IssuedAt, source_type AS SourceType,
                   {TaxInvoiceCancelStep.SentCondition} AS Sent
              FROM tax_invoices
             WHERE tenant_id=@Tid AND delivery_id=@Did AND status='issued' AND COALESCE(source_type, '') <> 'sales_return'
               FOR UPDATE
            """))).ToList();

        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tx, tenantId, deliveryDate, ct);
        foreach (var month in invoices.Where(x => !x.Sent).Select(x => x.IssuedAt.Date).Distinct())
        {
            await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tx, tenantId, month, ct);
        }

        var collections = (await _db.QueryAsync<LiveCollectionRow>(Cmd(
            """
            SELECT collection_date AS CollectedOn, amount AS Amount FROM collections
             WHERE tenant_id=@Tid AND ref_doc_type='sales_delivery' AND ref_doc_id=@Did AND is_active=1
             ORDER BY collection_date, collection_id
            """))).ToList();
        if (collections.Count > 0)
        {
            var list = string.Join(", ", collections.Take(3).Select(x => $"{x.CollectedOn:yyyy-MM-dd} · {x.Amount:#,0.##}원"));
            throw new InvalidOperationException(
                $"이 명세서에 수금 {collections.Count}건({list}{(collections.Count > 3 ? " 등" : "")})이 있어 취소할 수 없습니다. 수금을 먼저 지우세요.");
        }

        var returnNo = await _db.QueryFirstOrDefaultAsync<string?>(Cmd(
            """
            SELECT return_no FROM sales_returns
             WHERE tenant_id=@Tid AND delivery_id=@Did AND is_deleted=0 AND status NOT IN ('canceled','cancelled')
             ORDER BY return_date, return_no LIMIT 1
            """));
        if (returnNo is not null)
        {
            throw new InvalidOperationException($"이 명세서에 판매반품 {returnNo}이(가) 있어 취소할 수 없습니다. 반품을 먼저 취소하세요.");
        }

        // 반품은 취소됐는데 마이너스 계산서만 남은 옛 자료가 있을 수 있어 반품과 따로 본다.
        var creditNoteNo = await TaxInvoiceCancelStep.FindLiveCreditNoteNoAsync(_db, tx, tenantId, deliveryId, ct);
        if (creditNoteNo is not null)
        {
            throw new InvalidOperationException($"마이너스 계산서 {creditNoteNo}이(가) 살아 있습니다. 먼저 취소하세요.");
        }

        if (invoices.Any(x => x.Sent))
        {
            throw new InvalidOperationException("국세청에 보낸 계산서입니다. 판매반품을 확정하고 마이너스 계산서를 내세요.");
        }

        if (invoices.Any(x => MigratedDocumentLock.IsMigrated(x.SourceType)))
        {
            throw new InvalidOperationException(MigratedDocumentLock.CancelInvoiceBlockedMessage);
        }

        return invoices.Select(x => x.InvoiceId).ToList();
    }

    private sealed class LiveInvoiceRow
    {
        public string InvoiceId { get; init; } = string.Empty;
        public DateTime IssuedAt { get; init; }
        public string? SourceType { get; init; }
        public bool Sent { get; init; }
    }

    private sealed class LiveCollectionRow
    {
        public DateTime CollectedOn { get; init; }
        public decimal Amount { get; init; }
    }

    public async Task<List<SalesOrderListDto>> GetOrdersAsync(
        string tenantId,
        DateTime? from = null,
        DateTime? to = null,
        string? status = null,
        CancellationToken ct = default)
    {
        const string sql = """
                           SELECT
                               o.order_id AS OrderId,
                               o.order_no AS OrderNo,
                               o.order_date AS OrderDate,
                               o.partner_id AS PartnerId,
                               p.partner_name AS PartnerName,
                               (o.total_amount + o.vat_amount) AS TotalAmount,
                               o.vat_amount AS VatAmount,
                               o.total_amount AS SupplyAmount,
                               o.status AS Status,
                               o.memo AS Memo,
                               ec.emp_name AS CreatedByName
                           FROM sales_orders o
                           LEFT JOIN partners p
                               ON p.partner_id = o.partner_id
                                  AND p.tenant_id = o.tenant_id
                           LEFT JOIN employees ec
                               ON ec.user_id = o.created_by
                                  AND ec.tenant_id = o.tenant_id
                           WHERE o.tenant_id = @TenantId
                             AND o.is_auto = 0
                             AND o.is_deleted = 0
                             AND (@From IS NULL OR o.order_date >= @From)
                             AND (@To IS NULL OR o.order_date <= @To)
                             AND (@Status IS NULL OR o.status = @Status)
                           ORDER BY o.order_date DESC,
                                    o.order_no DESC
                           LIMIT 200
                           """;

        var rows = await _db.QueryAsync<SalesOrderListDto>(
            new CommandDefinition(
                sql,
                new
                {
                    TenantId = tenantId,
                    From = from?.Date,
                    To = to?.Date,
                    Status = string.IsNullOrWhiteSpace(status) ? null : status
                },
                cancellationToken: ct));

        return rows.ToList();
    }

    /// <summary>
    /// 수주서를 거래명세서로 전환한다. 미출고 품목이 없으면 차단한다.
    /// </summary>
    public async Task<(string DeliveryId, string DocumentNumber)> ConvertOrderToDeliveryAsync(
        string orderId,
        string tenantId,
        CancellationToken ct = default)
    {
        var orderRepo = _unitOfWork.Repository<SalesOrder>();
        var orderItemRepo = _unitOfWork.Repository<SalesOrderItem>();

        // 20261230 — 수주 머리를 먼저 잠근다(매입 전환과 같다). 같은 수주의 전환 · 확정 · 매출취소 · 고치기 · 지우기가 한 번에 하나씩만 돌아,
        //   두 사람이 함께 눌러도 뒤에 온 쪽은 앞에서 만든 명세서와 늘어난 나간 수량을 본다. 거절되면 커밋 없이 닫혀 되돌아간다.
        using var tx = await _unitOfWork.BeginTransactionAsync(ct);
        var conn = _unitOfWork.GetDbConnection();
        var dbTx = tx.DbTransaction;
        var locked = await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT order_id FROM sales_orders WHERE order_id=@OrderId AND tenant_id=@TenantId AND is_deleted=0 FOR UPDATE",
            new { OrderId = orderId, TenantId = tenantId }, transaction: dbTx, cancellationToken: ct));
        if (locked is null) throw new InvalidOperationException("수주서를 찾을 수 없습니다.");   // 지운 수주도 여기서 멈춘다

        var order = await orderRepo.GetByIdAsync(orderId)
            ?? throw new InvalidOperationException("수주서를 찾을 수 없습니다.");

        if (order.TenantId != tenantId)
        {
            throw new InvalidOperationException("수주서를 찾을 수 없습니다.");
        }

        // 🔴 20260827작11 W1 — 같은 수주로 거래명세서를 두 번 뽑는 것을 막는다.
        //   사장님: "사슬동작중 중복생성 절대금지".
        //
        //   🔴 왜 아래 `deliveryItems.Count == 0` 만으로는 안 되나 —
        //      그 방어는 delivered_qty 가 올라간 뒤에만 듣는다.
        //      그런데 delivered_qty 는 **확정(ConfirmDeliveryAsync :459)** 에서만 증가한다.
        //      ⇒ 명세서를 만들고 **확정하기 전(draft)** 에 다시 전환하면
        //         delivered_qty 가 아직 0 이라 가드를 그대로 통과한다.
        //         수주 1건으로 명세서 2장이 나오고, 둘 다 확정하면 **재고가 2배 출고**된다.
        //
        //   🔴 매입은 이 사고를 이미 겪고 봉합했다(PurchaseService.cs:726-747):
        //      *"발주 1건으로 매입 2장을 만들 수 있었다(재고 2배 입고)"*.
        //      매출만 그 봉합을 안 받았다 — 같은 구멍이 그대로 남아 있었다.
        //
        //   🔴 20260828작14 W5 — 「살아있는 명세서가 하나라도 있으면 차단」 을 **잔량 기준으로 교체**한다.
        //      작11 가드는 중복생성은 막았지만 **정상 분할출고까지 막았다**(헌법 #20 — 흐름을 끊었다).
        //      사장님 결재 4: 「출고 잔량 = 주문수량 − 기출고수량, 잔량 0 이면 차단」.
        //      ⇒ 가드를 지우는 게 아니라 **원래 있던 잔량 로직으로 되돌린다**(아래 Where 절).
        //        잔량이 0 이면 만들 수 있는 줄이 0 이라 **넘을 경로 자체가 사라진다.**
        //
        //   🔴 단 draft 구멍은 잔량만으로 못 막는다 — delivered_qty 는 확정에서만 오르기 때문이다.
        //      그래서 **미확정(draft) 명세서가 이미 있으면 그것만 막는다.**
        //      확정된 것은 delivered_qty 에 이미 반영되어 잔량이 알아서 줄어든다.
        //   ⚠️ 철자 — sales_deliveries 는 'cancelled'(l 둘)다. sales_returns('canceled')와 다르다.
        var pendingDeliveryNo = await conn.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
            """
            SELECT delivery_no FROM sales_deliveries
             WHERE order_id = @OrderId AND tenant_id = @TenantId
               AND status = 'draft'
               AND is_deleted = 0
             ORDER BY delivery_no
             LIMIT 1
            """,
            new { OrderId = orderId, TenantId = tenantId },
            transaction: dbTx, cancellationToken: ct));
        if (pendingDeliveryNo is not null)
        {
            // 작8 교훈: 막는 것 ≠ 알려주는 것. 무엇을 정리해야 하는지 번호로 알려준다.
            throw new InvalidOperationException(
                $"확정하지 않은 거래명세서({pendingDeliveryNo})가 있습니다. " +
                "먼저 확정하거나 삭제한 뒤 다시 전환하세요.");
        }

        var items = await orderItemRepo.FindAsync(x => x.OrderId == orderId);
        // 20261230 — 고칠 때 새로 더해 수주 줄과 안 이어진 같은 품목도 나간 것으로 센다. 안 세면 그만큼 다시 전환돼 더 나간다.
        var remaining = await OrderRemaining.OfAsync(OrderRemaining.Sales, conn, dbTx, tenantId, orderId, ct);
        var deliveryItems = items
            .Where(x => remaining.GetValueOrDefault(x.OrderItemId) > 0)
            .Select(x => (Line: x, Qty: remaining[x.OrderItemId], Supply: SupplyLeft(x.OrderedQty, x.UnitPrice, SupplyOf(x), remaining[x.OrderItemId])))
            .Select(x => new CreateDeliveryItemRequest
            {
                OrderItemId = x.Line.OrderItemId,
                ItemId = x.Line.ItemId,
                Qty = x.Qty,
                UnitPrice = LineTax.UnitOf(SupplyOf(x.Line), x.Line.OrderedQty, x.Line.UnitPrice),
                SupplyAmount = x.Supply,
                // 결함 49 — 과세로 셈해 넘기면 CreateDeliveryAsync 가 면세 · 영세 품목을 0으로, 1원 미만을 회사의 끝전 설정대로 바로잡는다.
                VatAmount = LineTax.VatOf(x.Supply, null, LineTax.Round)
            }).ToList();

        // 줄 공급가. 견적에서 오지 않은 수주의 0은 「안 적힘」이라 화면이 보이는 대로 수량 × 단가로 읽는다. 견적에서 온 0은 100% 할인이라 0원이다.
        decimal SupplyOf(SalesOrderItem x) => string.IsNullOrEmpty(order.QuotationId) && x.SupplyAmount == 0m
            ? LineTax.SupplyOf(x.OrderedQty, x.UnitPrice)
            : LineTax.WonSupply(x.SupplyAmount);

        // 할인한 줄(수량 × 단가 ≠ 공급가)은 줄 공급가에서 이미 나간 몫을 뺀 나머지다. 할인이 없으면 전과 같이 수량 × 단가다.
        static decimal SupplyLeft(decimal ordered, decimal unitPrice, decimal supply, decimal left)
            => ordered <= 0m || LineTax.SupplyOf(ordered, unitPrice) == supply
                ? LineTax.SupplyOf(left, unitPrice)
                : supply - LineTax.WonSupply(supply * (ordered - left) / ordered);

        if (deliveryItems.Count == 0)
        {
            // 20260827작11 W1 — 매입(PurchaseService.cs:764-771)과 대칭.
            //   전 라인이 이미 출고 완료면 "품목이 없다" 보다 "이미 끝났다" 가 정확하다.
            //   담당자가 뭘 해야 하는지 알려준다.
            var allClosed = items.Any();   // 여기 왔으면 남은 줄이 하나도 없다
            throw new InvalidOperationException(allClosed
                ? "이미 출고가 완료된 수주서입니다. 거래명세서 목록에서 확인해 주세요."
                : "전환 가능한 미출고 품목이 없습니다.");
        }

        var request = new CreateDeliveryRequest
        {
            OrderId = orderId,
            PartnerId = order.PartnerId,
            EmployeeId = order.EmployeeId,
            DeliveryDate = BusinessDate.Today,
            Memo = $"수주 {order.OrderNo} 에서 전환",
            Items = deliveryItems
        };

        // 20260825작5: 이 경로는 OrderId 를 넘기므로 수주 자동생성이 일어나지 않는다.
        // 세 번째 값(AutoCreatedOrderNo)은 항상 null 이라 기존 계약 그대로 두 값만 돌려준다.
        var (deliveryId, documentNumber, _) = await CreateDeliveryAsync(request, ct);
        await tx.CommitAsync(ct);
        return (deliveryId, documentNumber);
    }

    public Task<List<PartnerSearchDto>> SearchPartnersAsync(string tenantId, string keyword, CancellationToken ct = default)
    {
        return _partnerService.SearchPartnersAsync(tenantId, keyword, ct);
    }

    // 결재 트리거는 ApprovalTriggerHelper.TryCreateApprovalAsync로 통합됨

    // ─────────────────────────────────────────────────────────────────────
    // 폐기 (2026-08-25, 20260825작1, 사장님 결재): 1+1 기획상품(promo) 자동 2배 메서드 2개 제거.
    //   ApplyPromoDoubleAsync / ApplyPromoDoubleToUpdateAsync — 호출부(:112·:781)와 함께 뺐다.
    //   사유: qty 뿐 아니라 금액까지 2배로 만들어 "1+1 인데 값이 두 배"가 되는 정반대 동작이었다.
    //   1+1 은 BOM 으로 구현한다. 남겨두면 경고(미사용)가 나므로 함께 제거한다(#19 warnings 0).
    //   ⚠️ DB 의 item_type='promo' 값과 GetTypeLabel 의 라벨은 지우지 않는다(#1·#37) —
    //      과거 데이터가 있으면 화면에서 이름은 읽혀야 한다.

    // ─────────────────────────────────────────────────────────────────────
    // 조립상품 BOM 폭파: assembly 품목 출고 시 BOM 자재별 추가 OUT 원장 생성
    // 완제품 OUT 원장은 유지(추적용), 자재 OUT은 이곳에서 셈해 확정이 함께 적는다.
    // ─────────────────────────────────────────────────────────────────────
    /// <summary>조립 줄이 쓰는 자재를 「자재 + 그 조립 줄의 창고」로 모은다. 공통 자재를 쓰는 조립품이 여러 줄이어도 원장 키당 한 줄이다.</summary>
    private static async Task<List<(string ItemId, string WarehouseId, decimal Qty)>> ExplodeAssemblyBomAsync(
        IDbConnection conn, IDbTransaction dbTx, string tenantId, IReadOnlyList<SalesDeliveryItem> lines, CancellationToken ct)
    {
        var bom = (await LoadAssemblyMaterialsAsync(conn, dbTx, tenantId, lines.Select(x => x.ItemId), ct))
            .ToLookup(x => x.ProductItemId, StringComparer.OrdinalIgnoreCase);
        return lines
            .SelectMany(l => bom[l.ItemId ?? string.Empty], (l, m) => (ItemId: m.MaterialItemId, l.WarehouseId, Qty: l.Qty * m.BomQty))
            .GroupBy(x => (x.ItemId, x.WarehouseId))
            .Select(g => (g.Key.ItemId, g.Key.WarehouseId, g.Sum(x => x.Qty)))
            .ToList();
    }

    /// <summary>조립상품의 기본 자재 명세 — 조립상품이 아니면 줄이 없다.</summary>
    private static async Task<List<(string ProductItemId, string MaterialItemId, decimal BomQty)>> LoadAssemblyMaterialsAsync(
        IDbConnection conn, IDbTransaction? tx, string tenantId, IEnumerable<string?> itemIds, CancellationToken ct)
    {
        var ids = itemIds.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (ids.Count == 0) return new();
        return (await conn.QueryAsync<(string, string, decimal)>(new CommandDefinition(
            """
            SELECT bh.product_item_id, bi.material_item_id, bi.qty
              FROM items i
              JOIN bom_headers bh ON bh.tenant_id = i.tenant_id AND bh.product_item_id = i.item_id AND bh.is_default = 1 AND bh.is_active = 1
              JOIN bom_items bi ON bi.bom_id = bh.bom_id
             WHERE i.tenant_id = @TenantId AND i.item_type = 'assembly' AND i.item_id IN @Ids
            """,
            new { TenantId = tenantId, Ids = ids }, transaction: tx, cancellationToken: ct))).ToList();
    }

    /// <summary>
    /// 전표에서 나갈 수량을 상품마다 모두 더해(낱개 줄 + 조립 자재) 회사 합산 재고와 견준다. 모자라면 상품 이름과 수량을 대며 거절한다.
    /// </summary>
    /// <remarks>
    /// 그 창고에만 모자란 것은 막지 않고 알리기만 한다(20260903작19 · 사장님 오더: 창고 간 이동은 재고이송으로 사람이 한다).
    /// 재고는 원장을 DB 에서 더해 읽는다 — 줄을 모두 가져와 더하면 오래 쓴 회사에서 느리다(2026-06-23).
    /// </remarks>
    private static async Task EnsureStockForConfirmAsync(
        IDbConnection conn, IDbTransaction tx, SalesDelivery delivery, IReadOnlyList<SalesDeliveryItem> lines,
        IReadOnlyList<(string ItemId, string WarehouseId, decimal Qty)> materials, CancellationToken ct)
    {
        var needs = lines.Select(l => (l.ItemId, l.WarehouseId, l.Qty)).Concat(materials)
            .GroupBy(x => x.ItemId, StringComparer.OrdinalIgnoreCase).ToList();
        if (needs.Count == 0) return;
        var balances = (await conn.QueryAsync<(string ItemId, string WarehouseId, decimal Qty)>(new CommandDefinition(
            """
            SELECT item_id, warehouse_id, SUM(qty_in) - SUM(qty_out) FROM stock_ledger
             WHERE tenant_id = @TenantId AND item_id IN @Ids
             GROUP BY item_id, warehouse_id
            """,
            new { delivery.TenantId, Ids = needs.Select(x => x.Key).ToList() }, transaction: tx, cancellationToken: ct)))
            .ToLookup(x => x.ItemId, StringComparer.OrdinalIgnoreCase);
        var looseItems = lines.Select(l => l.ItemId).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var need in needs)
        {
            var have = balances[need.Key].Sum(x => x.Qty);
            var want = need.Sum(x => x.Qty);
            if (have < want)
            {
                var name = await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
                    "SELECT item_name FROM items WHERE tenant_id = @TenantId AND item_id = @ItemId",
                    new { delivery.TenantId, ItemId = need.Key }, transaction: tx, cancellationToken: ct));
                throw new InvalidOperationException(
                    $"{(looseItems.Contains(need.Key) ? "" : "조립 자재 ")}재고가 부족합니다. 「{name ?? "품목"}」 있는 수량 {have:#,0.###}, 필요한 수량 {want:#,0.###}");
            }

            foreach (var wh in need.GroupBy(x => x.WarehouseId, StringComparer.OrdinalIgnoreCase))
            {
                var inWarehouse = balances[need.Key].Where(x => string.Equals(x.WarehouseId, wh.Key, StringComparison.OrdinalIgnoreCase)).Sum(x => x.Qty);
                if (inWarehouse >= wh.Sum(x => x.Qty)) continue;
                // 헌법 #15 — 조용히 넘기지 않는다. 운영자가 뒤늦게라도 추적할 수 있어야 한다.
                Console.Error.WriteLine(
                    $"[SalesService] 창고 재고 부족(경고·차단 아님): 전표={delivery.DeliveryNo} "
                  + $"품목={need.Key} 창고={wh.Key} 창고잔량={inWarehouse} 출고={wh.Sum(x => x.Qty)} "
                  + $"회사잔량={have} ⇒ 재고이송이 필요한 상태다.");
            }
        }
    }

    /// <summary>확정 때 원장에 적힌 줄 — 취소가 그대로 뒤집는다.</summary>
    private sealed class WrittenStockRow
    {
        public string ItemId { get; init; } = string.Empty;
        public string Wh { get; init; } = string.Empty;
        public decimal Qty { get; init; }
        public decimal? UnitPrice { get; init; }
        public decimal? Supply { get; init; }
    }

    // ─────────────────────────────────────────────────────────────────────
    // 수주서 단건 조회 — 목록 클릭 → 편집 화면 로드용.
    // ─────────────────────────────────────────────────────────────────────
    public async Task<SalesOrderDetailDto?> GetOrderDetailAsync(
        string orderId, string tenantId, CancellationToken ct = default)
    {
        const string headerSql = """
            SELECT o.order_id     AS OrderId,
                   o.order_no     AS OrderNo,
                   o.order_date   AS OrderDate,
                   o.delivery_date AS DeliveryDate,
                   o.partner_id   AS PartnerId,
                   COALESCE(p.partner_name, '') AS PartnerName,
                   o.total_amount AS TotalAmount,
                   o.vat_amount   AS VatAmount,
                   o.status       AS Status,
                   o.memo         AS Memo,
                   q.quote_id IS NOT NULL AS PartnerLocked,   -- DC-786 — 견적에서 넘어온 수주
                   q.quote_no     AS SourceDocNo,
                   q.partner_id   AS SourcePartnerId,
                   qp.partner_name AS SourcePartnerName
              FROM sales_orders o
              LEFT JOIN partners p
                ON p.partner_id = o.partner_id
               AND p.tenant_id  = o.tenant_id
              LEFT JOIN quotations q
                ON q.quote_id  = o.quotation_id
               AND q.tenant_id = o.tenant_id
              LEFT JOIN partners qp
                ON qp.partner_id = q.partner_id
               AND qp.tenant_id  = q.tenant_id
             WHERE o.order_id  = @Id
               AND o.tenant_id = @Tid
               AND o.is_deleted = 0
            """;

        var header = await _db.QueryFirstOrDefaultAsync<SalesOrderDetailDto>(
            new CommandDefinition(headerSql, new { Id = orderId, Tid = tenantId }, cancellationToken: ct));
        if (header is null) return null;

        const string linesSql = """
            SELECT soi.order_item_id AS OrderItemId,
                   soi.item_id       AS ItemId,
                   COALESCE(i.item_name, '') AS ItemName,
                   COALESCE(i.spec, '')      AS Spec,
                   IFNULL(i.unit, 'EA')      AS Unit,
                   soi.ordered_qty   AS Qty,
                   soi.unit_price    AS UnitPrice,
                   soi.supply_amount AS SupplyAmount,
                   soi.vat_amount    AS VatAmount
              FROM sales_order_items soi
              LEFT JOIN items i
                ON i.item_id   = soi.item_id
               AND i.tenant_id = soi.tenant_id
             WHERE soi.order_id  = @Id
               AND soi.tenant_id = @Tid
             ORDER BY soi.order_item_id
            """;

        var lines = await _db.QueryAsync<SalesOrderDetailItemDto>(
            new CommandDefinition(linesSql, new { Id = orderId, Tid = tenantId }, cancellationToken: ct));
        header.Items = lines.ToList();
        return header;
    }

    // ─────────────────────────────────────────────────────────────────────
    // 봉합 (2026-06-22, 11차전 수주재편집): 수주(draft) 헤더/라인 재편집.
    //   10차 P0-1은 신규저장만 api/sales/orders로 봉합했고 수정 경로(PUT)가 부재했다.
    //   그래서 프론트가 PUT api/sales/deliveries로 잘못 흘러 거래명세서 조회 실패
    //   → "거래명세서를 찾을 수 없습니다" 발생. 본 메서드로 수주 수정 경로를 신설.
    //   §절대원칙 #6: draft 상태만 수정 허용. confirmed/partial/closed/cancelled 차단.
    //   UpdateDeliveryAsync와 동일한 트랜잭션·검증 구조(헤더 UPDATE + 라인 DELETE/INSERT).
    // ─────────────────────────────────────────────────────────────────────
    public async Task UpdateOrderAsync(
        string orderId,
        UpdateSalesOrderRequest request,
        string tenantId,
        CancellationToken ct = default)
    {
        // 1) 존재 + draft 검증 (tenant 격리). soft delete된 것도 제외.
        const string assertSql = """
                                 SELECT status
                                 FROM sales_orders
                                 WHERE order_id = @OrderId
                                   AND tenant_id = @TenantId
                                   AND is_deleted = 0
                                 """;

        var status = await _db.QueryFirstOrDefaultAsync<string>(
            new CommandDefinition(assertSql, new { OrderId = orderId, TenantId = tenantId }, cancellationToken: ct));

        if (status is null)
        {
            throw new InvalidOperationException("수주서를 찾을 수 없습니다.");
        }

        // §절대원칙 #6: 확정·전환된 수주는 수정 차단.
        if (!string.Equals(status, "draft", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("임시저장 상태 수주서만 수정할 수 있습니다.");
        }

        if (request.Items.Count == 0)
        {
            throw new InvalidOperationException("품목이 한 줄 이상 필요합니다.");
        }

        // 🔴 W-G1-51 후1 E4 — 트랜잭션 · 머리 UPDATE 전에 본다(회사 값 = JWT 에서 온 인자).
        await ItemTenantGuard.EnsureItemsNotDeletedAsync(
            _db, tenantId, request.Items.Select(x => x.ItemId), null, ct);
        await PartnerTenantGuard.EnsurePartnersNotDeletedAsync(_db, tenantId, [request.PartnerId], null, ct);   // 20261231

        // 20261229 결함 49 — 화면이 보낸 세금을 품목의 세금 구분에 맞춘다. 전표 합은 아래에서 이 줄들로 셈한다.
        foreach (var x in request.Items) x.SupplyAmount = LineTax.WonSupply(x.SupplyAmount);   // 20261230 D9 2번 — 공급가도 줄마다 원 단위
        var lineVats = await LineTaxNormalizer.NormalizeVatAsync(
            _db, null, tenantId, request.Items.Select(x => new LineTaxInput(x.ItemId, x.SupplyAmount, x.VatAmount)).ToList(), ct);
        for (var i = 0; i < request.Items.Count; i++) request.Items[i].VatAmount = lineVats[i];

        var supplyAmount = request.Items.Sum(x => x.SupplyAmount);
        var vatAmount = request.Items.Sum(x => x.VatAmount);
        var orderDate = request.OrderDate == default ? BusinessDate.Today : request.OrderDate.Date;

        const string updateSql = """
                                 UPDATE sales_orders SET
                                     partner_id   = @PartnerId,
                                     order_date   = @OrderDate,
                                     memo         = @Memo,
                                     total_amount = @SupplyAmount,
                                     vat_amount   = @VatAmount,
                                     updated_at   = NOW(6)
                                 WHERE order_id  = @OrderId
                                   AND tenant_id = @TenantId
                                   AND status    = 'draft'
                                   AND is_deleted = 0
                                 """;

        // 트랜잭션으로 헤더 UPDATE + 품목 DELETE/INSERT를 원자적으로 묶는다
        // (UpdateDeliveryAsync 패턴 동일).
        if (_db.State != ConnectionState.Open)
        {
            if (_db is System.Data.Common.DbConnection dbConn) await dbConn.OpenAsync(ct);
            else _db.Open();
        }
        using var tx = _db.BeginTransaction();
        try
        {
            var partnerChanged = await EnsureOrderPartnerFreeAsync(tx, tenantId, orderId, request.PartnerId, ct);   // DC-786

            // 20261229 — 머리가 안 바뀌었으면(그 사이 명세서가 확정돼 수주가 움직였으면) 줄도 건드리지 않는다.
            //   전에는 줄을 지우고 나간 수량 0으로 다시 넣었다. 이 UPDATE 는 확정과 같은 자리(수주 머리)에서 한 줄로 선다.
            var headerUpdated = await _db.ExecuteAsync(new CommandDefinition(updateSql,
                new
                {
                    OrderId = orderId,
                    TenantId = tenantId,
                    PartnerId = request.PartnerId,
                    OrderDate = orderDate,
                    Memo = request.Memo,
                    SupplyAmount = supplyAmount,
                    VatAmount = vatAmount
                },
                transaction: tx, cancellationToken: ct));
            if (headerUpdated != 1) throw new InvalidOperationException(PurchaseService.DraftTakenMessage);

            // DC-786 — 이미 낸 명세서와 업체가 갈라지게 바꾸는 것만 막는다. 업체를 그대로 두고 고치는 것은 늘 된다.
            if (partnerChanged)
            {
                var deliveryNos = (await _db.QueryAsync<string>(new CommandDefinition(
                    """
                    SELECT delivery_no FROM sales_deliveries
                     WHERE order_id = @OrderId AND tenant_id = @TenantId AND status <> 'cancelled' AND partner_id <> @PartnerId
                     ORDER BY delivery_no
                    """,
                    new { OrderId = orderId, TenantId = tenantId, request.PartnerId }, transaction: tx, cancellationToken: ct))).ToList();
                if (deliveryNos.Count > 0)
                    throw new InvalidOperationException($"거래명세서({string.Join(", ", deliveryNos)})로 이어진 수주서라 업체를 바꿀 수 없습니다. 다른 업체로 내려면 그 거래명세서를 [복사]해 주세요.");
            }

            // 20261229 — 줄 번호를 물려준다. 새로 지으면 이미 만든 명세서가 가리키던 수주 줄이 사라져, 나간 수량이 오르지 않는다.
            var oldLines = (await _db.QueryAsync<(string LineId, string ItemId)>(new CommandDefinition(
                    "SELECT order_item_id AS LineId, item_id AS ItemId FROM sales_order_items WHERE order_id = @OrderId AND tenant_id = @TenantId",
                    new { OrderId = orderId, TenantId = tenantId },
                    transaction: tx, cancellationToken: ct)))
                .Select(r => new DocumentLineLink.OldLine(r.LineId, r.ItemId, null))
                .ToList();
            var lineLinks = DocumentLineLink.Resolve(
                oldLines, request.Items.Select(x => new DocumentLineLink.NewLine(null, x.ItemId)).ToList());

            // 기존 라인 전체 삭제 후 재INSERT (UpdateDeliveryAsync 라인 처리 패턴).
            await _db.ExecuteAsync(new CommandDefinition(
                "DELETE FROM sales_order_items WHERE order_id = @OrderId AND tenant_id = @TenantId",
                new { OrderId = orderId, TenantId = tenantId },
                transaction: tx, cancellationToken: ct));

            for (var i = 0; i < request.Items.Count; i++)
            {
                var item = request.Items[i];
                await _db.ExecuteAsync(new CommandDefinition(
                    """
                    INSERT INTO sales_order_items
                        (order_item_id, order_id, tenant_id, item_id,
                         ordered_qty, delivered_qty, unit_price, supply_amount, vat_amount, item_status)
                    VALUES
                        (@OrderItemId, @OrderId, @TenantId, @ItemId,
                         @OrderedQty, 0, @UnitPrice, @SupplyAmount, @VatAmount, 'pending')
                    """,
                    new
                    {
                        OrderItemId = lineLinks[i].LineId ?? Guid.NewGuid().ToString(),
                        OrderId = orderId,
                        TenantId = tenantId,
                        ItemId = item.ItemId,
                        item.OrderedQty,
                        item.UnitPrice,
                        item.SupplyAmount,
                        item.VatAmount
                    },
                    transaction: tx, cancellationToken: ct));
            }

            tx.Commit();
        }
        catch (Exception)
        {
            try { tx.Rollback(); } catch (Exception rbex) { Console.Error.WriteLine($"[SalesService] order update rollback failed: {rbex.Message}"); }
            throw;
        }

        // 감사로그 — 수주서 수정
        var soAfterJson = $"{{\"partner_id\":\"{request.PartnerId}\",\"item_count\":{request.Items.Count}}}";
        await _audit.LogAsync("update", "sales_order", orderId, afterJson: soAfterJson, ct: ct);
    }

    /// <summary>다시 쓸 자동 수주의 머리를 잠그고, 아직 살아 있고 붙은 명세서가 없으면 돌려준다. 아니면 null. 거래의 첫 문장이어야 한다.</summary>
    private async Task<SourceLineGuard.Head?> LockEmptyAutoOrderAsync(ISharedTransaction tx, string orderId, CancellationToken ct)
    {
        var conn = _unitOfWork.GetDbConnection();
        var head = await SourceLineGuard.Sales.LockHeadAsync(conn, tx.DbTransaction, _currentTenant.TenantId!, orderId, ct);
        if (head is not { IsAuto: true, IsDeleted: false }) return null;
        return await conn.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM sales_deliveries WHERE order_id=@Oid AND tenant_id=@Tid",
            new { Oid = orderId, Tid = _currentTenant.TenantId }, transaction: tx.DbTransaction, cancellationToken: ct)) == 0 ? head : null;
    }

    /// <summary>
    /// 바로 판매에 저절로 생긴 수주를 이 명세서에 맞춰도 되는지(DC-786). 이 명세서가 바로 낸 것이고 취소하지 않은 다른 명세서가 없을 때만 맞춘다.
    /// 맞출 수 없으면 수주는 그대로 두고 저장하되, 수주와 어긋나게 업체를 바꾸는 것은 거절한다. 수주 머리를 잠근 뒤에 부른다.
    /// </summary>
    private async Task<bool> AutoOrderFollowsAsync(
        IDbTransaction tx, string tenantId, string deliveryId, string orderId, SourceLineGuard.Head order, string? partnerId, CancellationToken ct)
    {
        var (savedPartner, sourceType) = await _db.QueryFirstOrDefaultAsync<(string? PartnerId, string? SourceType)>(new CommandDefinition(
            "SELECT partner_id, source_type FROM sales_deliveries WHERE delivery_id = @Id AND tenant_id = @Tid FOR UPDATE",
            new { Id = deliveryId, Tid = tenantId }, transaction: tx, cancellationToken: ct));
        // 다른 명세서는 잠그지 않고 읽는다. 수주 번호에 색인이 없어 잠그면 회사의 명세서가 모두 잠긴다. 붙이는 길이 모두 수주 머리를 먼저 잠그므로 이것으로 된다.
        if (sourceType == AutoSourceDoc.Direct && await _db.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM sales_deliveries WHERE order_id = @OrderId AND tenant_id = @Tid AND delivery_id <> @Id AND status <> 'cancelled'",
                new { OrderId = orderId, Id = deliveryId, Tid = tenantId }, transaction: tx, cancellationToken: ct)) == 0)
            return true;
        if (!SourceLineGuard.SameId(savedPartner, partnerId) && !SourceLineGuard.SameId(order.PartnerId, partnerId))
            throw new InvalidOperationException($"업체를 바꾸면 이 전표의 수주서({order.No})와 달라지므로 바꿀 수 없습니다. 다른 업체로 내려면 [복사]한 뒤 업체를 바꿔 저장해 주세요.");
        return false;
    }

    /// <summary>수주 머리를 잠그고 업체가 바뀌는지 돌려준다. 견적에서 온 수주면 지금 업체나 견적의 업체가 아닌 것은 거절한다(DC-786). 거래의 첫 문장이어야 한다.</summary>
    private async Task<bool> EnsureOrderPartnerFreeAsync(IDbTransaction tx, string tenantId, string orderId, string partnerId, CancellationToken ct)
    {
        var (current, quoteId) = await _db.QueryFirstOrDefaultAsync<(string? PartnerId, string? QuotationId)>(new CommandDefinition(
            "SELECT partner_id, quotation_id FROM sales_orders WHERE order_id = @Id AND tenant_id = @Tid FOR UPDATE",
            new { Id = orderId, Tid = tenantId }, transaction: tx, cancellationToken: ct));
        if (SourceLineGuard.SameId(current, partnerId)) return false;
        if (string.IsNullOrWhiteSpace(quoteId)) return true;

        var (quoteNo, quotePartner) = await _db.QueryFirstOrDefaultAsync<(string? No, string? PartnerId)>(new CommandDefinition(
            "SELECT quote_no, partner_id FROM quotations WHERE quote_id = @Id AND tenant_id = @Tid",
            new { Id = quoteId, Tid = tenantId }, transaction: tx, cancellationToken: ct));
        if (quoteNo is not null && !SourceLineGuard.SameId(quotePartner, partnerId))
            throw new InvalidOperationException($"이 수주서는 견적서({quoteNo})에서 넘어와 업체를 바꿀 수 없습니다. 다른 업체에 주려면 견적서를 [복사]한 뒤 업체를 바꿔 저장해 주세요.");
        return true;
    }

    // ─────────────────────────────────────────────────────────────────────
    // 수주서 draft 삭제 — soft delete. 판매전환된 라인 있으면 차단.
    // ─────────────────────────────────────────────────────────────────────
    public async Task DeleteSalesOrderAsync(string orderId, string tenantId, CancellationToken ct = default)
    {
        // 20261230 — 전환과 같은 차례다. 수주 머리를 먼저 잠근 뒤 붙은 명세서를 본다. 거절되면 커밋 없이 닫혀 되돌아간다.
        using var tx = await _unitOfWork.BeginTransactionAsync(ct);
        var conn = _unitOfWork.GetDbConnection();
        var dbTx = tx.DbTransaction;
        var row = await conn.QueryFirstOrDefaultAsync<(string Status, byte IsDeleted)?>(new CommandDefinition(
            "SELECT status AS Status, is_deleted AS IsDeleted FROM sales_orders WHERE order_id=@Id AND tenant_id=@Tid FOR UPDATE",
            new { Id = orderId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct))
            ?? throw new InvalidOperationException("수주서를 찾을 수 없습니다.");

        if (row.IsDeleted == 1)
        {
            throw new InvalidOperationException("이미 삭제된 수주서입니다.");
        }

        // 판매전환된 라인 차단 — 단, 거래명세서가 cancelled 면 무시(사장님 정책: 삭제=취소).
        // 20261230 — 이은 줄뿐 아니라 거래명세서 머리의 수주 번호도 본다(발주 지우기와 같은 눈).
        var activeDelivered = await conn.QueryFirstOrDefaultAsync<long>(new CommandDefinition(
            """
            SELECT (SELECT COUNT(*) FROM sales_deliveries
                     WHERE order_id=@Id AND tenant_id=@Tid AND status <> 'cancelled')
                 + (SELECT COUNT(*)
                      FROM sales_delivery_items di
                      JOIN sales_deliveries sd ON sd.delivery_id = di.delivery_id AND sd.tenant_id = di.tenant_id
                     WHERE di.order_item_id IN (
                             SELECT order_item_id FROM sales_order_items
                              WHERE order_id=@Id AND tenant_id=@Tid
                           )
                       AND di.tenant_id = @Tid
                       AND sd.status <> 'cancelled')
            """,
            new { Id = orderId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));
        if (activeDelivered > 0)
        {
            throw new InvalidOperationException("이미 판매전환(출고)된 라인이 있어 삭제할 수 없습니다. 거래명세서를 먼저 취소해주세요.");
        }

        await conn.ExecuteAsync(new CommandDefinition(
            "UPDATE sales_orders SET is_deleted=1, updated_at=NOW(6) WHERE order_id=@Id AND tenant_id=@Tid",
            new { Id = orderId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));
        await tx.CommitAsync(ct);

        await _audit.LogAsync("delete", "sales_order", orderId, ct: ct);
    }

    /// <summary>
    /// 이 거래명세서를 확정하면 창고에서 모자라게 되는 품목(20261229 결함 42). 확정하기 전에 부른다.
    /// </summary>
    /// <remarks>같은 품목이라도 창고마다 따로 센다. 지금 수량은 창고 재고에서 읽는다 — 원장은 같은 품목 두 창고를 한 창고로 모아 적기 때문이다.</remarks>
    public async Task<List<WarehouseShortageDto>> GetWarehouseShortagesAsync(
        string deliveryId, string tenantId, CancellationToken ct = default)
    {
        const string sql = $"""
            SELECT i.item_name AS ItemName,
                   {StockQty.WarehouseLabel} AS WarehouseName,
                   need.qty - COALESCE(q.qty, 0) AS ShortQty,
                   COALESCE(total.qty, 0) - COALESCE(q.qty, 0) AS OtherQty
              FROM (SELECT item_id, warehouse_id, SUM(qty) AS qty
                      FROM sales_delivery_items
                     WHERE delivery_id = @DeliveryId AND tenant_id = @TenantId
                     GROUP BY item_id, warehouse_id) need
              JOIN items i ON i.item_id = need.item_id AND i.tenant_id = @TenantId
              LEFT JOIN ({StockQty.NowByItemWarehouse}) q ON q.item_id = need.item_id AND q.warehouse_id = need.warehouse_id
              LEFT JOIN ({StockQty.NowByItem}) total ON total.item_id = need.item_id
              LEFT JOIN warehouses w ON w.warehouse_id = need.warehouse_id AND w.tenant_id = @TenantId
             WHERE need.qty > COALESCE(q.qty, 0)
             ORDER BY i.item_name, WarehouseName
            """;
        return (await _db.QueryAsync<WarehouseShortageDto>(new CommandDefinition(
            sql, new { DeliveryId = deliveryId, TenantId = tenantId }, cancellationToken: ct))).ToList();
    }

    // ─────────────────────────────────────────────────────────────────────
    // 자동발주 후보 조회 — 거래명세서 확정 직후 안전재고 위반 품목 추출.
    // 사장님 지시 (2026-04-26): 판매 반영 시 재고가 안전재고 이하/0 이면
    //   "자동발주 하시겠습니까?" 다이얼로그를 띄울 후보를 내려준다.
    // 조건: 라인 품목 중 auto_order_enabled=1 AND
    //       (item_stock 합계 <= items.safety_stock OR <= 0)
    // ─────────────────────────────────────────────────────────────────────
    public async Task<List<AutoOrderCandidateDto>> GetAutoOrderCandidatesAsync(
        string deliveryId, string tenantId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT DISTINCT
                   i.item_id        AS ItemId,
                   IFNULL(i.item_code,'') AS ItemCode,
                   i.item_name      AS ItemName,
                   COALESCE(s.qty, 0) AS CurrentQty,
                   COALESCE(i.safety_stock, i.safe_stock, 0) AS SafetyQty,
                   COALESCE(i.auto_order_qty, 0) AS SuggestedOrderQty,
                   -- 20261231 — 지운 업체는 「공급처 없음」으로 보인다(아래 업체 이음에서 빠진다).
                   p.partner_id     AS PartnerId,
                   p.partner_name   AS PartnerName,
                   COALESCE(i.purchase_price, i.cost_price, 0) AS UnitPrice,
                   CASE
                     WHEN COALESCE(s.qty, 0) <= 0 THEN 'out_of_stock'
                     ELSE 'below_safety'
                   END AS Reason,
                   -- 신규 (2026-08-25, 20260825작1 W2): 사슬 판정용.
                   --   후보에서 빼지 않는다 — 반제품도 발주는 나가야 한다(외주 매입 경로).
                   --   막는 것은 매입확정뿐이다.
                   COALESCE(i.item_type, 'material') AS ItemType
              FROM sales_delivery_items di
              JOIN items i
                ON i.item_id = di.item_id AND i.tenant_id = di.tenant_id
              LEFT JOIN (
                   SELECT tenant_id, item_id, SUM(current_qty) AS qty
                     FROM item_stock GROUP BY tenant_id, item_id
              ) s ON s.tenant_id = i.tenant_id AND s.item_id = i.item_id
              LEFT JOIN partners p
                ON p.partner_id = i.auto_order_partner_id AND p.tenant_id = i.tenant_id AND p.is_deleted = 0
             WHERE di.delivery_id = @DeliveryId
               AND di.tenant_id   = @Tid
               AND IFNULL(i.auto_order_enabled, 0) = 1
               AND (
                     COALESCE(s.qty, 0) <= COALESCE(i.safety_stock, i.safe_stock, 0)
                  OR COALESCE(s.qty, 0) <= 0
                   )
               -- 봉합 (2026-08-21, 20260821작1 W4, 사장님 실측 지적): 멱등 필터.
               --   종전엔 실시간 재고만 봐서 "이미 자동발주한 사실"이 조회에 반영되지 않았다.
               --   발주해도 물건이 입고되기 전까지 재고는 그대로이므로, 다음 거래명세서 확정 때
               --   같은 품목이 또 후보로 떠 중복 발주가 났다. is_auto=1 은 쓰기만 하고 읽지 않았다.
               --   BOM 경로(BomService.OrderAlertAsync)는 stock_alerts.status 로 이미 정상 동작 —
               --   판매 경로만 비어 있었다. 두 경로 동작을 일치시킨다.
               --   status enum 실측(§#13): draft/ordered/partial/received/cancelled.
               --   · draft·ordered·partial = 입고 미완 → 재고 미반영 → 중복 위험 구간이므로 제외
               --   · partial(부분입고)은 잔량이 미결이라 반드시 포함. 빠지면 부분입고에서 중복 재발.
               --   · received 는 재고가 올라가 자연 탈락하므로 별도 제외 불필요
               --   · cancelled·is_deleted 는 제외하지 않는다 — 재발주가 가능해야 한다 (§#20)
               AND NOT EXISTS (
                     SELECT 1
                       FROM purchase_order_items poi
                       JOIN purchase_orders po
                         ON po.po_id = poi.po_id AND po.tenant_id = poi.tenant_id
                      WHERE poi.tenant_id = i.tenant_id
                        AND poi.item_id   = i.item_id
                        AND po.is_auto    = 1
                        AND po.is_deleted = 0
                        AND po.status IN ('draft','ordered','partial')
                   )
            """;

        var rows = await _db.QueryAsync<AutoOrderCandidateDto>(new CommandDefinition(
            sql, new { DeliveryId = deliveryId, Tid = tenantId }, cancellationToken: ct));
        return rows.ToList();
    }

    // ─────────────────────────────────────────────────────────────────────
    // 자동발주 즉시 생성 — 사장님 지시 (2026-04-26): 다이얼로그 OK 시
    //   "바로 자동발주가 되어야 정상이지". 공급처별로 묶어 발주서(draft) 1건씩 생성.
    // 공급처 미설정 품목은 스킵 + 사유 반환(워크플로우 §20 끊김 금지).
    // ─────────────────────────────────────────────────────────────────────
    public async Task<List<AutoOrderResultDto>> CreateAutoOrdersAsync(
        IReadOnlyList<AutoOrderCandidateDto> candidates, string tenantId, bool autoReceive = false, CancellationToken ct = default)
    {
        var results = new List<AutoOrderResultDto>();
        if (candidates.Count == 0) return results;
        candidates = await OneLinePerItemAsync(candidates, tenantId, ct);

        // 🔴 W-G1-51 후1 §16(외부 판정 P1) — 후보는 요청 본문 값이라 번호 따기 · 첫 쓰기 전에 저장될 줄(공급처 있는 줄)의 품목이 이 회사 것인지 본다(회사 값 = JWT · 하나라도 밖이면 전체 거절).
        await ItemTenantGuard.EnsureItemsBelongToTenantAsync(
            _db, tenantId, candidates.Where(c => !string.IsNullOrWhiteSpace(c.PartnerId)).Select(c => c.ItemId), null, ct);
        // 20261231 — 후보를 받아 둔 사이 공급처를 지웠을 수 있다. 발주서를 하나도 만들지 않고 멈춘다.
        await PartnerTenantGuard.EnsurePartnersNotDeletedAsync(
            _db, tenantId, candidates.Select(c => c.PartnerId), null, ct, PartnerTenantGuard.DeletedAutoOrderSupplierMessage);

        var filled = new List<AutoOrderResultDto>();   // 20270101 — 그 사이 재고가 차서 사지 않은 줄

        // 공급처별 그룹핑. 미지정 품목은 별도 실패 결과.
        var noPartner = candidates.Where(c => string.IsNullOrWhiteSpace(c.PartnerId)).ToList();
        if (noPartner.Count > 0)
        {
            results.Add(new AutoOrderResultDto
            {
                Success = false,
                Reason = $"{noPartner.Count}개 품목에 자동발주 공급처 미설정 — 상품마스터에서 지정 필요.",
                ItemIds = noPartner.Select(x => x.ItemId).ToList()
            });
        }

        // 20270101 — 종류는 상품 표에서 읽는다. 화면이 돌려보낸 값으로 보면 화면에 그 칸이 없어 늘 매입까지 못 가고,
        //   거꾸로 만들어 채우는 품목을 「자재」로 적어 보내면 사지 않은 물건에 줄 돈이 생긴다.
        var types = (await _db.QueryAsync<(string ItemId, string ItemType)>(new CommandDefinition(
            "SELECT item_id, item_type FROM items WHERE tenant_id = @Tid AND item_id IN @Ids",
            new { Tid = tenantId, Ids = candidates.Select(x => x.ItemId.Trim()).Distinct().ToList() }, cancellationToken: ct)))
            .ToDictionary(x => x.ItemId, x => x.ItemType, StringComparer.OrdinalIgnoreCase);

        // 20270101 — 매입까지 부탁받았으면 매입까지 갈 품목과 발주서만 낼 품목을 나눠 묶는다. 한 장에 섞이면 만드는 품목 하나 때문에 자재의 매입까지 멈춘다.
        var groups = candidates
            .Where(c => !string.IsNullOrWhiteSpace(c.PartnerId))
            .GroupBy(c => (PartnerId: c.PartnerId!, Receive: autoReceive && AutoChainPolicy.CanAutoReceive(types.GetValueOrDefault(c.ItemId.Trim()))));

        var today = DateTime.Today;
        // WO-11: 한글 prefix 통일 (자동발주 = 발-)
        var prefix = $"발-{today:yyyyMMdd}-";

        foreach (var grp in groups)
        {
            var (partnerId, receive) = grp.Key;
            var lines = grp.ToList();
            using var tx = _db.BeginTransaction();
            try
            {
                // 20270101 — 이미 자동발주해 아직 안 받은 상품은 뺀다(중복 생성 금지 DC-215). BOM 생산 창의 후보에는 이 막이가 없어 같은 자재의 발주서가 또 생겼다.
                //   상품을 잠근 뒤에 보므로 두 사람이 함께 눌러도 늦은 쪽은 앞에서 만든 발주서를 본다.
                var known = await LockForAutoOrderAsync(_db, tx, tenantId, lines.Select(x => x.ItemId), ct);
                foreach (var (itemId, item) in known.Where(x => x.Value.OpenPoNo is not null))
                {
                    // 발주 번호 칸은 비워 둔다. 채우면 화면이 「발주서를 만들었습니다」로 읽는다.
                    results.Add(new AutoOrderResultDto
                    {
                        Success = false, PartnerId = partnerId, PartnerName = lines[0].PartnerName, ItemIds = { itemId },
                        Reason = $"「{item.Name}」은(는) 이미 자동발주한 발주서({item.OpenPoNo})가 있습니다. 물건이 들어오면 발주 목록에서 [매입으로 전환]한 뒤 매입을 확정해 주세요. 더 들어올 것이 없으면 「매입 처리」에서 바로 매입해 주세요."
                    });
                }
                var fresh = lines.Where(x => known[x.ItemId.Trim()].OpenPoNo is null).ToList();
                // 20270101 — 묻는 창을 띄워 둔 사이 앞사람이 이미 채웠으면 사지 않는다. 재고는 화면이 보낸 값이 아니라 방금 읽은 값으로 본다.
                //   BOM 은 이번 생산에 쓸 수량과 견준다. 안전재고와 견주면 안전재고보다 많지만 생산에는 모자란 자재를 못 산다.
                foreach (var line in fresh.Where(x => !StillShort(x, known[x.ItemId.Trim()])).ToList())
                {
                    var item = known[line.ItemId.Trim()];
                    var enough = new AutoOrderResultDto
                    {
                        Success = false, PartnerId = partnerId, PartnerName = line.PartnerName, ItemIds = { line.ItemId },
                        Reason = $"「{item.Name}」은(는) 이제 재고가 충분합니다. 지금 {item.NowQty:#,0.##}개, "
                               + (line.NeedQty is { } need ? $"이번 생산에 쓸 {need:#,0.##}개." : $"안전재고 {item.SafetyQty:#,0.##}개.")
                    };
                    results.Add(enough);
                    filled.Add(enough);
                    fresh.Remove(line);
                }
                if (fresh.Count == 0) { tx.Rollback(); continue; }
                lines = fresh;

                // 20261229 결함 49 — 줄을 먼저 셈하고 머리는 줄의 합으로 한다. 전에는 머리와 줄의 수량 셈이 달랐다.
                var qtys = lines.Select(x => QtyToBuy(x, known[x.ItemId.Trim()])).ToArray();
                var supplies = lines.Select((x, i) => LineTax.SupplyOf(qtys[i], x.UnitPrice)).ToArray();
                var vats = await LineTaxNormalizer.NormalizeVatAsync(_db, tx, tenantId,
                    lines.Select((x, i) => new LineTaxInput(x.ItemId, supplies[i], LineTax.VatOf(supplies[i], null, LineTax.Round))).ToList(), ct);
                var supply = supplies.Sum();
                var vat = vats.Sum();

                // 봉합 (2026-06-23, 5차 전수조사 SALES-02): COUNT(*)+1 채번은 소프트삭제(is_deleted) 행을
                //   세서 갭 충돌이 나고, 코드 표준 채번 헬퍼(MAX+1)와 이탈해 있었다. DocumentNumberHelper 로
                //   일원화한다(tx 안에서 채번해 직전 그룹 INSERT 가시성 보장). 동시 HTTP 충돌은 UNIQUE 가 차단.
                var poNo = await DocumentNumberHelper.NextNumberAsync(
                    _db, tenantId, "purchase_orders", "po_no", prefix, ct, transaction: tx);
                var poId = Guid.NewGuid().ToString();

                await _db.ExecuteAsync(new CommandDefinition(
                    """
                    INSERT INTO purchase_orders
                      (po_id, tenant_id, po_no, partner_id, po_date, status, total_amount, vat_amount, memo, is_auto, created_at, updated_at)
                    VALUES
                      (@PoId, @Tid, @PoNo, @PartnerId, @PoDate, 'draft', @Supply, @Vat, @Memo, 1, NOW(6), NOW(6))
                    """,
                    new
                    {
                        PoId = poId, Tid = tenantId, PoNo = poNo,
                        PartnerId = partnerId, PoDate = today,
                        Supply = supply, Vat = vat,
                        // 변경 (2026-08-25, 20260825작1 W2-0-B, 사장님 결재): 비고 앞머리에 「자동발주서」.
                        //   종전 "안전재고 자동발주 (판매확정 트리거)" — 「트리거」는 개발용어다.
                        //   목록에서 비고는 잘려 보이므로 앞부분이 살아야 한다.
                        Memo = "자동발주서 — 재고 부족"   // 20270101 — BOM 생산에서도 이 길로 만든다
                    }, transaction: tx, cancellationToken: ct));

                for (var i = 0; i < lines.Count; i++)
                {
                    var line = lines[i];
                    await _db.ExecuteAsync(new CommandDefinition(
                        """
                        INSERT INTO purchase_order_items
                          (po_item_id, po_id, tenant_id, item_id, ordered_qty, received_qty, unit_price, supply_amount, vat_amount, item_status)
                        VALUES
                          (UUID(), @PoId, @Tid, @ItemId, @Qty, 0, @UnitPrice, @Supply, @Vat, 'pending')
                        """,
                        new
                        {
                            PoId = poId, Tid = tenantId, ItemId = line.ItemId,
                            Qty = qtys[i], UnitPrice = line.UnitPrice,
                            Supply = supplies[i], Vat = vats[i]
                        }, transaction: tx, cancellationToken: ct));
                }

                // 발주한 상품의 부족 알림을 「발주함」으로 — 상품 화면에서 발주할 때(BomService.OrderAlertAsync)와 같은 규칙.
                //   그래야 매입을 확정할 때 「매입까지 끝남」으로 닫힌다. 발주가 안 되면 같이 되돌아간다.
                await _db.ExecuteAsync(new CommandDefinition(
                    "UPDATE stock_alerts SET status = 'ordered', updated_at = NOW(6) WHERE tenant_id = @Tid AND item_id IN @Items AND status = 'pending'",
                    new { Tid = tenantId, Items = lines.Select(x => x.ItemId).Distinct().ToList() }, transaction: tx, cancellationToken: ct));

                tx.Commit();
                await _audit.LogAsync("create", "purchase_order", poId,
                    afterJson: $"{{\"source\":\"auto_order\",\"po_no\":\"{poNo}\",\"item_count\":{lines.Count}}}",
                    ct: ct);

                var resultRow = new AutoOrderResultDto
                {
                    Success = true,
                    PoId = poId,
                    PoNo = poNo,
                    PartnerId = partnerId,
                    PartnerName = lines[0].PartnerName,
                    ItemIds = lines.Select(x => x.ItemId).ToList()
                };

                // 사장님 지시 (2026-04-26): 자동발주 → 매입처리까지 원클릭.
                // autoReceive=true 면 발주 직후 매입전환 + 매입 확정까지 진행 → 자재 재고 즉시 +반영.
                //
                // 봉합 (2026-08-25, 20260825작1 W2, 사장님 결재 "데이터 정합성이 중요하지 막아!!"):
                //   🔴 반제품·완제품은 사슬을 안 태운다. 만들어 채우는 물건이라 매입확정을 태우면
                //      재고뿐 아니라 매입 분개와 외상매입금(partner_balance)까지 잡힌다 —
                //      사지 않은 물건에 갚을 돈이 생긴다.
                //   🔴 BOM 경로와 같은 규칙을 쓴다(AutoChainPolicy 한 곳) — 두 곳이 각자 판정하면
                //      한쪽만 고쳐지는 일이 또 난다. 8/21 이 정확히 그랬다.
                //   ⚠️ 발주서는 그대로 만든다. 막는 것은 매입확정뿐이다(#20 흐름 안 끊김).
                if (autoReceive && !receive)   // 20270101 — 위에서 종류로 나눠 묶었으므로 이 묶음은 모두 만들어 채우는 품목이다
                {
                    resultRow.Reason =
                        $"발주서만 만들었습니다 — {string.Join(", ", lines.Take(3).Select(x => x.ItemName))}은(는) "
                      + "만들어서 채우는 품목이라 매입확정까지 자동으로 하지 않습니다.";
                }
                else if (receive)
                {
                    try
                    {
                        var purSvc = _services.GetService<IPurchaseService>()
                            ?? throw new InvalidOperationException("매입 서비스를 찾을 수 없습니다.");
                        var (receiptId, _) = await purSvc.ConvertOrderToReceiptAsync(poId, tenantId, ct);
                        await purSvc.ConfirmReceiptAsync(receiptId, new ConfirmReceiptRequest(), ct);
                        // 20261230 결함 97 — 다 됐으면 까닭을 비운다. 화면은 「성공 + 까닭」을 발주서까지만 된 것으로 읽는다(AutoOrderPrompt.OnlyOrdered).
                    }
                    catch (Exception ex)
                    {
                        // 작20260428이7 (P0-A): §절대원칙 #15 "빈 catch 금지" + §#20 "워크플로우 끊김 금지".
                        // 자동 사슬에서 매입확정 실패하면 Success=false로 명확히 알리고 로그 남김.
                        // 이전 버그: Success=true 유지 → 사용자는 성공이라 알지만 stock_ledger INSERT 안 됨 → "재고부족 안 사라짐".
                        Console.Error.WriteLine($"[WARN] 자동 사슬 매입확정 실패 — PoNo={poNo} TenantId={tenantId} ex={ex.GetType().Name} msg={ex.Message}");
                        resultRow.Success = false;
                        resultRow.Reason = $"매입까지 하지 못했습니다. {ex.Message}";
                    }
                }

                results.Add(resultRow);
            }
            catch (Exception ex)
            {
                try { tx.Rollback(); } catch (Exception rbex) { Console.Error.WriteLine($"[SalesService] rollback failed: {rbex.Message}"); }
                results.Add(new AutoOrderResultDto
                {
                    Success = false,
                    PartnerId = partnerId,
                    PartnerName = lines[0].PartnerName,
                    ItemIds = lines.Select(x => x.ItemId).ToList(),
                    Reason = ex.Message
                });
            }
        }

        // 부탁한 자재가 모두 이미 찼을 때만 생산을 다시 누르라고 한다. 하나라도 샀으면 화면이 생산까지 이어 가므로, 이 글대로 누르면 두 번 생산된다.
        if (filled.Count == candidates.Count && candidates.All(x => x.NeedQty is not null))
            foreach (var row in filled) row.Reason += " 생산을 다시 눌러 주세요.";

        return results;
    }

    /// <summary>
    /// 같은 상품의 줄을 하나로 줄인다(20270101). 쓸 수량은 이미 상품마다 합친 값이라 더하지 않는다. 두 줄로 두면 줄마다 모자란 만큼을 다 사서 두 배가 된다.
    /// 공급처 · 단가 · 쓸 수량이 서로 다르면 어느 쪽이 맞는지 알 수 없으므로, 아무것도 만들기 전에 거절한다.
    /// </summary>
    private async Task<IReadOnlyList<AutoOrderCandidateDto>> OneLinePerItemAsync(
        IReadOnlyList<AutoOrderCandidateDto> candidates, string tenantId, CancellationToken ct)
    {
        var byItem = candidates.GroupBy(x => x.ItemId.TrimEnd(' '), StringComparer.OrdinalIgnoreCase).ToList();
        var odd = byItem.FirstOrDefault(g => g.Select(x => (Partner: x.PartnerId?.Trim().ToUpperInvariant() ?? string.Empty, x.UnitPrice, x.NeedQty)).Distinct().Count() > 1);
        if (odd is null) return byItem.Select(g => g.First()).ToList();

        var name = await _db.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT item_name FROM items WHERE tenant_id = @Tid AND item_id = @Id", new { Tid = tenantId, Id = odd.Key }, cancellationToken: ct));
        throw new InvalidOperationException(name is null
            ? ItemTenantGuard.NotThisTenantItemMessage
            : $"「{name}」이(가) 서로 다른 내용으로 두 번 들어 있어 발주하지 않았습니다. 화면을 새로 고친 뒤 다시 발주해 주세요.");
    }

    /// <summary>지금도 모자란가 — BOM 생산은 이번에 쓸 수량, 판매는 후보를 고를 때와 같은 기준(20270101).</summary>
    private static bool StillShort(AutoOrderCandidateDto line, AutoOrderItem item)
        => line.NeedQty is { } need ? item.NowQty < need : item.Short;

    /// <summary>살 수량 — 생산은 모자란 만큼(적어도 기본 발주수량), 판매는 기본 발주수량(없으면 안전재고까지 · 적어도 1개).</summary>
    private static decimal QtyToBuy(AutoOrderCandidateDto line, AutoOrderItem item)
        => line.NeedQty is { } need ? Math.Max(need - item.NowQty, item.OrderQty)
            : item.OrderQty > 0 ? item.OrderQty : Math.Max(item.SafetyQty - item.NowQty, 1m);

    /// <summary>자동발주할 상품의 지금 값.</summary>
    private sealed class AutoOrderItem
    {
        public string ItemId { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string? OpenPoNo { get; init; }
        public decimal NowQty { get; init; }
        public decimal SafetyQty { get; init; }
        public decimal OrderQty { get; init; }
        public bool Short { get; init; }
    }

    /// <summary>
    /// 자동발주할 상품을 하나씩 같은 차례로 잠근 뒤, 이름 · 아직 다 안 받은 자동발주의 번호 · 지금 재고를 읽는다(20270101).
    /// </summary>
    private static async Task<Dictionary<string, AutoOrderItem>> LockForAutoOrderAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, IEnumerable<string> itemIds, CancellationToken ct)
    {
        var ids = itemIds.Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToList();
        foreach (var id in ids)
            await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
                "SELECT item_id FROM items WHERE item_id = @Id AND tenant_id = @Tid FOR UPDATE", new { Id = id, Tid = tenantId }, transaction: tx, cancellationToken: ct));

        // 🔴 이 거래의 첫 보통 SELECT 여야 한다. 앞에 하나라도 넣으면 잠그기 전의 옛 값을 읽어 막이가 깨진다.
        //   발주와 재고를 한 문장으로 읽는다. 매입 확정이 둘을 한 거래에서 바꾸므로, 나눠 읽지 않으면 둘 가운데 하나는 반드시 보인다.
        return (await conn.QueryAsync<AutoOrderItem>(new CommandDefinition(
            $"""
            SELECT i.item_id AS ItemId, i.item_name AS Name, COALESCE(q.qty, 0) AS NowQty, {StockQty.SafetyValue} AS SafetyQty, COALESCE(i.auto_order_qty, 0) AS OrderQty,
                   CASE WHEN {StockQty.IsShort} OR COALESCE(q.qty, 0) <= 0 THEN 1 ELSE 0 END AS Short,
                   (SELECT MIN(po.po_no) FROM purchase_order_items poi JOIN purchase_orders po ON po.po_id = poi.po_id AND po.tenant_id = poi.tenant_id
                     WHERE poi.tenant_id = i.tenant_id AND poi.item_id = i.item_id
                       AND po.is_auto = 1 AND po.is_deleted = 0 AND po.status IN ('draft','ordered','partial')) AS OpenPoNo
              FROM items i LEFT JOIN ({StockQty.NowByItem}) q ON q.tenant_id = i.tenant_id AND q.item_id = i.item_id
             WHERE i.tenant_id = @Tid AND i.item_id IN @Ids
            """,
            new { Tid = tenantId, TenantId = tenantId, Ids = ids }, transaction: tx, cancellationToken: ct)))
            .ToDictionary(x => x.ItemId, StringComparer.OrdinalIgnoreCase);
    }

    // ═════════════════════════════════════════════════════════════════════
    // 매출반품 — 13차 후순위 봉합(2026-06-22, A 매입반품 대칭 풀스택).
    // 고객이 판매분을 돌려보냄. 확정 시 재고 IN(증가, 매출 OUT의 역) + 매출 역분개.
    // 매입반품(PurchaseService 5메서드)의 거울: OUT→IN, total_purchase→total_sales,
    // RecordPurchaseReturn→RecordSalesDeliveryCancel, receipt_id→delivery_id.
    // BOM 폭파 역행은 불필요(반품은 완제품 그대로 입고).
    // ═════════════════════════════════════════════════════════════════════


    /// <inheritdoc />
    public async Task<List<string>> GetSalesReturnReasonsAsync(string tenantId, CancellationToken ct = default)
    {
        // 20260825작6 — 사장님 지시: 사유는 콤보가 아니라 자율 입력이고,
        //   한 번 쓴 말이 다음부터 선택지가 된다. 우리가 코드를 미리 정하지 않는다(헌법 #11 과 같은 축).
        //   삭제분(is_deleted=1)은 뺀다 — 지운 문서의 말이 목록에 남으면 안 된다.
        var rows = await _db.QueryAsync<string>(new CommandDefinition(
            """
            SELECT DISTINCT return_reason
              FROM sales_returns
             WHERE tenant_id = @Tid
               AND is_deleted = 0
               AND return_reason IS NOT NULL
               AND TRIM(return_reason) <> ''
             ORDER BY return_reason
            """,
            new { Tid = tenantId }, cancellationToken: ct));

        return rows.ToList();
    }
    public async Task<List<SalesReturnListDto>> GetSalesReturnsAsync(
        string tenantId, DateTime? from = null, DateTime? to = null, string? status = null, CancellationToken ct = default)
    {
        var sql = """
            SELECT sr.return_id AS ReturnId, sr.return_no AS ReturnNo, sr.return_date AS ReturnDate,
                   sr.partner_id AS PartnerId, COALESCE(p.partner_name,'') AS PartnerName,
                   COALESCE(sr.total_amount,0) AS TotalAmount, COALESCE(sr.vat_amount,0) AS VatAmount,
                   sr.status AS Status, sr.memo AS Memo,
                   -- 🔴 20260903작16 — 목록에서 원전표 아래에 붙이려면 이 링크가 필요하다(결재 3-4).
                   --   상세(:2092)는 진작 이걸 주고 있었는데 **목록만 빠져 있었다.**
                   sr.delivery_id AS DeliveryId,
                   ec.emp_name AS CreatedByName
            FROM sales_returns sr
            LEFT JOIN partners p ON p.partner_id = sr.partner_id AND p.tenant_id = sr.tenant_id
            LEFT JOIN employees ec ON ec.user_id = sr.created_by AND ec.tenant_id = sr.tenant_id
            WHERE sr.tenant_id = @Tid AND sr.is_deleted = 0
              AND (@From IS NULL OR sr.return_date >= @From)
              AND (@To IS NULL OR sr.return_date <= @To)
              AND (@Status IS NULL OR sr.status = @Status)
            ORDER BY sr.return_date DESC, sr.return_no DESC
            """;
        var rows = await _db.QueryAsync<SalesReturnListDto>(new CommandDefinition(
            sql, new { Tid = tenantId, From = from, To = to, Status = status }, cancellationToken: ct));
        return rows.ToList();
    }

    public async Task<SalesReturnDetailDto?> GetSalesReturnDetailAsync(
        string returnId, string tenantId, CancellationToken ct = default)
    {
        var head = await _db.QueryFirstOrDefaultAsync<SalesReturnDetailDto>(new CommandDefinition(
            """
            SELECT sr.return_id AS ReturnId, sr.return_no AS ReturnNo, sr.return_date AS ReturnDate,
                   sr.delivery_id AS DeliveryId, sr.partner_id AS PartnerId, COALESCE(p.partner_name,'') AS PartnerName,
                   COALESCE(sr.total_amount,0) AS TotalAmount, COALESCE(sr.vat_amount,0) AS VatAmount,
                   sr.status AS Status, sr.memo AS Memo, sr.return_reason AS ReturnReason, sr.return_reason_memo AS ReturnReasonMemo
            FROM sales_returns sr
            LEFT JOIN partners p ON p.partner_id = sr.partner_id AND p.tenant_id = sr.tenant_id
            WHERE sr.return_id = @Id AND sr.tenant_id = @Tid AND sr.is_deleted = 0
            """,
            new { Id = returnId, Tid = tenantId }, cancellationToken: ct));
        if (head is null) return null;

        // 🔴 20260825작12 — 작10 이 여기를 안 막아서 500 이 계속 났다.
        //   작10 은 "확정 시 500" 을 ConfirmSalesReturnAsync 안으로만 좁혀 읽고
        //   확정·취소의 **읽는 자리 2곳**만 폴백을 걸었다.
        //   그런데 사용자는 확정 버튼을 누르기 **전에** 이 상세조회를 먼저 지나간다
        //   ⇒ 마이그(DB-108) 안 들어간 DB 에서는 문서를 **여는 순간** 1054 로 죽었다.
        //   1054 는 미들웨어에서 FK(1451/1452) 필터도 InvalidOperationException 필터도
        //   못 통과하고 마지막 catch(Exception) 으로 떨어져 **정확히 500** 이 된다.
        var lossSelect = await HasSalesReturnLossColumnAsync(ct).ConfigureAwait(false)
            ? "sri.is_loss"
            : "0";
        // 🔴 2026-11-27 W-G1-51-후1 갈래 1(작업지시서 §3 S1) — 품목 조인에 상세행 회사 조건 한 조각 더함(LEFT JOIN 유지 · 다른 회사 품목 줄은 행 · 금액 남고 품명 · 규격만 빈 칸).
        // 종전: LEFT JOIN items i ON i.item_id = sri.item_id
        var items = await _db.QueryAsync<SalesReturnDetailItemDto>(new CommandDefinition(
            $"""
            SELECT sri.return_item_id AS ReturnItemId, sri.item_id AS ItemId,
                   COALESCE(i.item_name,'') AS ItemName, i.spec AS Spec, i.unit AS Unit,
                   sri.warehouse_id AS WarehouseId, sri.qty AS Qty, sri.unit_price AS UnitPrice,
                   sri.supply_amount AS SupplyAmount, sri.vat_amount AS VatAmount,
                   -- 20260825작7: 원 판매 줄 연결을 함께 돌려준다.
                   --   이게 없으면 저장된 반품확인서를 다시 열어 고치는 순간
                   --   화면이 링크를 모른 채 저장해 줄 단위 연결이 끊긴다.
                   sri.delivery_item_id AS DeliveryItemId,
                   {lossSelect} AS IsLoss
            FROM sales_return_items sri
            LEFT JOIN items i ON i.item_id = sri.item_id AND i.tenant_id = sri.tenant_id
            WHERE sri.return_id = @Id AND sri.tenant_id = @Tid
            ORDER BY sri.return_item_id
            """,
            new { Id = returnId, Tid = tenantId }, cancellationToken: ct));
        head.Items = items.ToList();

        // 20261229 결함 34 — 확정된 반품이면 마이너스 계산서와 원 계산서의 번호를 함께 알려 준다.
        if (string.Equals(head.Status, "confirmed", StringComparison.OrdinalIgnoreCase))
        {
            head.CreditNoteNo = await TaxInvoiceCancelStep.FindLiveCreditNoteNoOfReturnAsync(_db, null, tenantId, returnId, ct);
            head.SourceInvoiceNo = await _db.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
                """
                SELECT invoice_no FROM tax_invoices
                 WHERE tenant_id = @Tid AND delivery_id = @Did AND status = 'issued' AND COALESCE(source_type, '') <> 'sales_return'
                 ORDER BY invoice_no LIMIT 1
                """,
                new { Tid = tenantId, Did = head.DeliveryId }, cancellationToken: ct));
        }
        return head;
    }

    public async Task<(string ReturnId, string ReturnNo)> CreateSalesReturnAsync(
        CreateSalesReturnRequest request, string tenantId, CancellationToken ct = default)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        if (string.IsNullOrEmpty(request.PartnerId)) throw new InvalidOperationException("거래처는 필수입니다.");
        if (request.Items is null || request.Items.Count == 0) throw new InvalidOperationException("반품 품목은 1건 이상이어야 합니다.");

        if (_db.State != ConnectionState.Open)
        {
            if (_db is System.Data.Common.DbConnection dbConn) await dbConn.OpenAsync(ct);
            else _db.Open();
        }

        // 🔴 W-G1-51 후1 E12 — 원 거래명세 잔량 검사 · 첫 쓰기 전 · DeliveryId 유무와 상관없이 본다.
        //   원 거래명세 잔량으로 걸리는 간접 차단은 그대로 둔다(원본이 옛 무검사 자료일 수 있어 그것만 믿지 않는다).
        await ItemTenantGuard.EnsureItemsBelongToTenantAsync(
            _db, tenantId, request.Items.Select(x => x.ItemId), null, ct);

        await WarehouseTenantGuard.EnsureBelongsAsync(_db, null, tenantId, request.Items.Select(x => x.WarehouseId), ct);   // 20261231 — 지운 창고는 된다
        await PartnerTenantGuard.EnsurePartnerBelongsToTenantAsync(_db, tenantId, request.PartnerId, null, ct);   // 20270101 — 지운 업체는 된다

        // 🔴 20260828작14 W5 — 잔량 기준 (사장님 결재 4·6).
        //
        //   종전(20260827작9 W5)은 "같은 명세서에 살아있는 반품이 하나라도 있으면 차단" 이었다.
        //   그 가드는 중복생성은 막았지만 **정상 분할반품까지 막았다**(헌법 #20 — 흐름을 끊었다).
        //   반대로 첫 반품에는 상한이 없어 **납품 1개에 99개 반품이 통과**했다(P0-2).
        //   ⇒ 사장님 결재: 「반품 잔량 = 판매수량 − 기반품수량, 잔량 0 이면 차단」.
        //     막는 것이 아니라 **넘을 수 있는 범위 자체를 없앤다.**
        //
        //   결재 6 — 누적은 **품목 단위**다. A 가 소진돼도 B 는 무관하다.
        //   ⚠️ 철자 주의 — sales_returns 는 'canceled'(l 하나)로 저장한다(:2508).
        //      같은 파일의 sales_deliveries 는 'cancelled'(l 둘)라 옆줄을 보고 복사하면
        //      이 검사가 영원히 안 걸린다. 막는 척하면서 아무것도 안 막는다.
        //   20261229 결함 39 — 이 검사는 EnsureWithinDeliveryQtyAsync 로 옮겨 저장 · 수정 · 확정이 같이 쓴다.

        // 20260827작9 W2-b — 채번 일자는 업무일(KST). 종전 DateTime.UtcNow 는 KST 09시 이전에
        //   전날 날짜로 채번해 전표 일자와 번호의 날짜가 하루 어긋났다. 매입은 이미 BusinessDate(작18 W4).
        var returnDate = request.ReturnDate == default ? BusinessDate.Today : request.ReturnDate.Date;
        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tenantId, returnDate, ct);        // 결함 60
        var hasLoss = await HasSalesReturnLossColumnAsync(ct).ConfigureAwait(false);

        // 20261229 결함 39 — 머리와 줄을 한 거래로 묶는다. 원 거래명세서를 먼저 잠그고 상태와 남은 수량을 본다.
        using var tx = _db.BeginTransaction();
        try
        {
            await LockReturnSourceAsync(_db, tx, tenantId, request.DeliveryId, request.PartnerId, "FOR UPDATE", ct);
            // 결함 49 — 세금을 바로잡는다. 다른 반품이 가져간 금액을 함께 보므로 잠근 뒤에 셈한다(20261230 D9 2번).
            await NormalizeSalesReturnAmountsAsync(tx, tenantId, request.DeliveryId, request.Items, selfReturnId: null, ct);
            await EnsureWithinDeliveryQtyAsync(_db, tx, tenantId, request.DeliveryId,
                request.Items.Select(x => (x.ItemId, x.DeliveryItemId, x.Qty)), selfReturnId: null, ct);

            // 🔴 20260827작9 W1 — prefix 를 '반-' 으로 바꾼다(사장님 지시: "반품전표 : 반-(전표번호)").
            //   종전 '매출반품-20260827-001' 은 25자인데 sales_returns.return_no 는 varchar(20) 이고
            //   이 배포는 STRICT_TRANS_TABLES 라(ApprovalService.cs:118) ERROR 1406 으로 저장이 터졌다.
            //   '반-20260827-001' = 18자. 매입 '매반-'(19자)과 나란하다.
            // 🔴 W2 — COUNT+1 → MAX+1. DocumentNumberHelper 주석이 COUNT+1 을 "진범"으로 지목했다
            //   (4/28 자동사슬 174건 중 71건 원장누락). 소프트삭제 시 COUNT 가 줄어 이미 쓴 번호를
            //   재발급하는 것이 더 큰 위험이다 — 사장님: "사슬동작중 중복생성 절대금지".
            var prefix = $"반-{returnDate:yyyyMMdd}-";
            var returnNo = await DocumentNumberHelper.NextNumberAsync(
                _db, tenantId, "sales_returns", "return_no", prefix, ct, tx);
            var returnId = Guid.NewGuid().ToString();

            decimal totalAmount = 0, totalVat = 0;
            foreach (var it in request.Items) { totalAmount += it.SupplyAmount; totalVat += it.VatAmount; }

            await _db.ExecuteAsync(new CommandDefinition(
                @"INSERT INTO sales_returns (return_id, tenant_id, return_no, delivery_id, partner_id,
                    return_date, status, total_amount, vat_amount, memo,
                    return_reason, return_reason_memo, created_at, created_by, updated_at, is_deleted)
                  VALUES (@ReturnId, @Tid, @ReturnNo, @DeliveryId, @PartnerId,
                    @ReturnDate, 'draft', @Total, @Vat, @Memo,
                    @ReturnReason, @ReturnReasonMemo, NOW(6), @CreatedBy, NOW(6), 0)",
                new
                {
                    ReturnId = returnId, Tid = tenantId, ReturnNo = returnNo,
                    DeliveryId = request.DeliveryId, PartnerId = request.PartnerId,
                    ReturnDate = returnDate, Total = totalAmount, Vat = totalVat, Memo = request.Memo,
                    // sales_returns.return_reason 는 NOT NULL DEFAULT 'customer_return'(매입반품과 달리 NOT NULL).
                    // 화면이 사유를 안 보내면 NULL→1048(500)이 나므로 DDL DEFAULT 와 동일 값으로 폴백(14차 P1 봉합).
                    ReturnReason = request.ReturnReason ?? "customer_return", ReturnReasonMemo = request.ReturnReasonMemo
                    ,
                    // 20260825작5: 전표 작성자 기록 (created_by = user_id 체계, 사장님 결재).
                    CreatedBy = _currentTenant.UserId
                }, transaction: tx, cancellationToken: ct));

            // 🔴 20260825작12 — 쓰는 자리도 막는다. 작10 은 읽는 자리만 막았다.
            //   컬럼이 없는 DB 에서는 is_loss 를 빼고 넣는다(기본 0 = 정상품과 같다).
            //   로스 기능을 끄는 게 아니다 — 컬럼이 생기면 그대로 저장된다(헌법 #20).
            var lossCol = hasLoss ? ", is_loss" : "";
            var lossVal = hasLoss ? ", @IsLoss" : "";
            foreach (var it in request.Items)
            {
                await _db.ExecuteAsync(new CommandDefinition(
                    $@"INSERT INTO sales_return_items (return_item_id, return_id, tenant_id, delivery_item_id,
                        item_id, qty, unit_price, original_unit_price, supply_amount, vat_amount, warehouse_id{lossCol})
                      VALUES (UUID(), @ReturnId, @Tid, @DeliveryItemId, @ItemId, @Qty, @Price, @OrigPrice, @Supply, @Vat, @Wh{lossVal})",
                    new
                    {
                        ReturnId = returnId, Tid = tenantId, DeliveryItemId = it.DeliveryItemId,
                        ItemId = it.ItemId, Qty = it.Qty, Price = it.UnitPrice,
                        OrigPrice = it.OriginalUnitPrice ?? it.UnitPrice,
                        Supply = it.SupplyAmount, Vat = it.VatAmount, Wh = string.IsNullOrWhiteSpace(it.WarehouseId) ? null : it.WarehouseId,
                        // 20260825작6: 파손 로스 여부 — 확정 시 재고 반영을 가른다.
                        IsLoss = it.IsLoss
                    }, transaction: tx, cancellationToken: ct));
            }

            tx.Commit();
            return (returnId, returnNo);
        }
        catch (Exception)
        {
            try { tx.Rollback(); } catch (Exception rbex) { Console.Error.WriteLine($"[SalesService] rollback failed: {rbex.Message}"); }
            throw;
        }
    }

    public async Task UpdateSalesReturnAsync(
        string returnId, UpdateSalesReturnRequest request, string tenantId, CancellationToken ct = default)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        if (string.IsNullOrEmpty(request.PartnerId)) throw new InvalidOperationException("거래처는 필수입니다.");
        if (request.Items is null || request.Items.Count == 0) throw new InvalidOperationException("반품 품목은 1건 이상이어야 합니다.");

        if (_db.State != ConnectionState.Open)
        {
            if (_db is System.Data.Common.DbConnection dbConn) await dbConn.OpenAsync(ct);
            else _db.Open();
        }

        var current = await _db.QueryFirstOrDefaultAsync<dynamic>(new CommandDefinition(
            "SELECT return_id, status, delivery_id, return_date FROM sales_returns WHERE return_id=@Id AND tenant_id=@Tid AND is_deleted=0",
            new { Id = returnId, Tid = tenantId }, cancellationToken: ct))
            ?? throw new InvalidOperationException("반품 문서를 찾을 수 없습니다.");

        var status = (string)current.status;
        if (!string.Equals(status, "draft", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"확정 전인 반품만 고칠 수 있습니다. (지금 상태: {PurchaseStatusLabels.Return(status)})");

        // 🔴 W-G1-51 후1 E13 — 머리 UPDATE 앞에서 본다(거절되면 머리 · 기존 줄 그대로).
        //   20261229 결함 39 부터 머리 UPDATE → 줄 DELETE → INSERT 는 한 거래다.
        await ItemTenantGuard.EnsureItemsBelongToTenantAsync(
            _db, tenantId, request.Items.Select(x => x.ItemId), null, ct);
        await WarehouseTenantGuard.EnsureBelongsAsync(_db, null, tenantId, request.Items.Select(x => x.WarehouseId), ct);   // 20261231
        await PartnerTenantGuard.EnsurePartnerBelongsToTenantAsync(_db, tenantId, request.PartnerId, null, ct);   // 20270101 — 지운 업체는 된다

        var returnDate = request.ReturnDate == default ? BusinessDate.Today : request.ReturnDate.Date;
        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tenantId, (DateTime)current.return_date, ct);   // 결함 60 — 옛 날짜
        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tenantId, returnDate, ct);                      // 새 날짜
        // 화면이 원 거래명세서를 안 보내면 전표에 적힌 것을 본다.
        var deliveryId = string.IsNullOrWhiteSpace(request.DeliveryId) ? (string?)current.delivery_id : request.DeliveryId;
        var hasLossU = await HasSalesReturnLossColumnAsync(ct).ConfigureAwait(false);

        using var tx = _db.BeginTransaction();
        try
        {
            // 결함 39 — 잠그는 차례는 저장 · 확정과 같게 「원 거래명세서 → 반품 머리」다.
            await LockReturnSourceAsync(_db, tx, tenantId, deliveryId, request.PartnerId, "FOR UPDATE", ct);
            await NormalizeSalesReturnAmountsAsync(tx, tenantId, deliveryId, request.Items, returnId, ct);   // 결함 49 — 저장과 같이 잠근 뒤에 셈한다
            decimal totalAmount = 0, totalVat = 0;
            foreach (var it in request.Items) { totalAmount += it.SupplyAmount; totalVat += it.VatAmount; }
            var headerUpdated = await _db.ExecuteAsync(new CommandDefinition(
                // 20260825작7: delivery_id 를 함께 갱신한다.
                //   종전엔 이 SET 에 delivery_id 가 없어서, 불러온 반품확인서를 한 번만 더 고쳐 저장하면
                //   원 거래명세서 연결이 조용히 끊겼다(생성은 넣는데 수정이 안 넣던 비대칭).
                //   COALESCE 로 감싼 이유 — 화면이 값을 안 보내는 옛 경로에서 기존 링크를 지워버리면 안 된다.
                //   화면이 링크를 지우려면 빈 문자열이 아니라 별도 해제 동작을 두는 게 맞다(헌법 #1).
                @"UPDATE sales_returns
                  SET partner_id=@PartnerId, return_date=@ReturnDate,
                      delivery_id=COALESCE(@DeliveryId, delivery_id),
                      total_amount=@Total, vat_amount=@Vat, memo=@Memo,
                      return_reason=@ReturnReason, return_reason_memo=@ReturnReasonMemo, updated_at=NOW(6)
                  WHERE return_id=@Id AND tenant_id=@Tid AND status='draft'",
                new
                {
                    Id = returnId, Tid = tenantId, PartnerId = request.PartnerId, ReturnDate = returnDate,
                    DeliveryId = string.IsNullOrWhiteSpace(deliveryId) ? null : deliveryId,
                    Total = totalAmount, Vat = totalVat, Memo = request.Memo,
                    // sales_returns.return_reason 는 NOT NULL DEFAULT 'customer_return'(매입반품과 달리 NOT NULL).
                    // 화면이 사유를 안 보내면 NULL→1048(500)이 나므로 DDL DEFAULT 와 동일 값으로 폴백(14차 P1 봉합).
                    ReturnReason = request.ReturnReason ?? "customer_return", ReturnReasonMemo = request.ReturnReasonMemo
                }, transaction: tx, cancellationToken: ct));
            if (headerUpdated != 1) throw new InvalidOperationException(PurchaseService.DraftTakenMessage);

            await EnsureWithinDeliveryQtyAsync(_db, tx, tenantId, deliveryId,
                request.Items.Select(x => (x.ItemId, x.DeliveryItemId, x.Qty)), returnId, ct);

            await _db.ExecuteAsync(new CommandDefinition(
                "DELETE FROM sales_return_items WHERE return_id=@Id AND tenant_id=@Tid",
                new { Id = returnId, Tid = tenantId }, transaction: tx, cancellationToken: ct));

            // 🔴 20260825작12 — 생성과 **대칭**으로 막는다.
            //   작7 의 교훈: 생성은 넣고 수정은 안 넣으면 두 번째 저장에서 조용히 어긋난다.
            //   여기서도 한쪽만 막으면 "새로 만들면 되는데 고치면 500" 이 된다.
            var lossColU = hasLossU ? ", is_loss" : "";
            var lossValU = hasLossU ? ", @IsLoss" : "";
            foreach (var it in request.Items)
            {
                await _db.ExecuteAsync(new CommandDefinition(
                    $@"INSERT INTO sales_return_items (return_item_id, return_id, tenant_id, delivery_item_id,
                        item_id, qty, unit_price, original_unit_price, supply_amount, vat_amount, warehouse_id{lossColU})
                      VALUES (UUID(), @ReturnId, @Tid, @DeliveryItemId, @ItemId, @Qty, @Price, @OrigPrice, @Supply, @Vat, @Wh{lossValU})",
                    new
                    {
                        ReturnId = returnId, Tid = tenantId, DeliveryItemId = it.DeliveryItemId,
                        ItemId = it.ItemId, Qty = it.Qty, Price = it.UnitPrice,
                        OrigPrice = it.OriginalUnitPrice ?? it.UnitPrice,
                        Supply = it.SupplyAmount, Vat = it.VatAmount, Wh = string.IsNullOrWhiteSpace(it.WarehouseId) ? null : it.WarehouseId,
                        // 20260825작6: 파손 로스 여부 — 확정 시 재고 반영을 가른다.
                        IsLoss = it.IsLoss
                    }, transaction: tx, cancellationToken: ct));
            }

            tx.Commit();
        }
        catch (Exception)
        {
            try { tx.Rollback(); } catch (Exception rbex) { Console.Error.WriteLine($"[SalesService] rollback failed: {rbex.Message}"); }
            throw;
        }
    }

    /// <summary>반품의 원 거래명세서를 잠그고 「확정」인지, 거래처가 반품과 같은지 본다(20261229 결함 39). 취소됐거나 확정 전이거나 거래처가 다르면 거절한다. 원 거래명세서가 없는 반품은 지나간다.</summary>
    /// <remarks>
    /// 거래의 첫 문장으로 부른다. 매출취소도 거래명세서 머리를 먼저 쥐므로 둘 가운데 늦은 쪽이 바뀐 상태를 보고 멈춘다.
    /// 저장 · 수정은 <c>FOR UPDATE</c> 로 한 사람씩 남은 수량을 센다. 확정은 <c>LOCK IN SHARE MODE</c> 면 된다 —
    /// 매출취소가 잔액을 다시 셀 때 같은 업체의 명세서를 함께 잠가 읽으므로, 확정이 혼자 쥐면 창고 재고를 두고 서로를 기다릴 수 있다.
    /// </remarks>
    private static async Task LockReturnSourceAsync(
        IDbConnection conn, IDbTransaction? tx, string tenantId, string? deliveryId, string? returnPartnerId, string lockClause, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(deliveryId)) return;
        var (status, partnerId) = await conn.QueryFirstOrDefaultAsync<(string? Status, string? PartnerId)>(new CommandDefinition(
            $"SELECT status AS Status, partner_id AS PartnerId FROM sales_deliveries WHERE delivery_id=@Did AND tenant_id=@Tid AND is_deleted=0 {lockClause}",
            new { Did = deliveryId, Tid = tenantId }, transaction: tx, cancellationToken: ct));
        if (!string.Equals(status, "confirmed", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("원 거래명세서가 확정 상태가 아니어서 반품할 수 없습니다. 거래명세서가 취소되었거나 아직 확정 전인지 확인해 주세요.");
        if (!string.Equals(partnerId, returnPartnerId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("원 거래명세서의 거래처와 다릅니다. 거래처를 확인하세요.");
    }

    /// <summary>
    /// 이 거래명세서에서 더 반품할 수 있는 수량을 넘는지 본다(20261229 결함 39). 저장 · 수정 · 확정이 같이 쓴다.
    /// </summary>
    /// <remarks>
    /// 품목마다 「판 수량 − 취소 안 된 다른 반품 수량」을 합쳐서 보고(대표 결재 6), 판매 줄과 이어진 반품 줄은 그 줄의 수량으로 한 번 더 본다.
    /// 같은 품목 두 줄을 한 줄씩 따로 보면 6 + 5 가 10 을 지나간다.
    /// </remarks>
    private static async Task EnsureWithinDeliveryQtyAsync(
        IDbConnection conn, IDbTransaction? tx, string tenantId, string? deliveryId,
        IEnumerable<(string ItemId, string? DeliveryItemId, decimal Qty)> lines, string? selfReturnId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(deliveryId)) return;

        var arg = new { Did = deliveryId, Tid = tenantId, Self = selfReturnId ?? string.Empty };
        var sold = (await conn.QueryAsync<ReturnQtyRow>(new CommandDefinition(
            """
            SELECT delivery_item_id AS LineId, COALESCE(item_id, '') AS ItemId, qty AS Qty
              FROM sales_delivery_items
             WHERE delivery_id=@Did AND tenant_id=@Tid
            """, arg, transaction: tx, cancellationToken: ct))).ToList();
        // ⚠️ 철자 — sales_returns 는 'canceled'(l 하나)다. sales_deliveries 의 'cancelled' 와 다르다.
        var returned = (await conn.QueryAsync<ReturnQtyRow>(new CommandDefinition(
            """
            SELECT sri.delivery_item_id AS LineId, sri.item_id AS ItemId, sri.qty AS Qty
              FROM sales_return_items sri
              JOIN sales_returns sr ON sr.return_id = sri.return_id AND sr.tenant_id = sri.tenant_id
             WHERE sr.delivery_id=@Did AND sr.tenant_id=@Tid
               AND sr.is_deleted=0 AND sr.status <> 'canceled' AND sr.return_id <> @Self
            """, arg, transaction: tx, cancellationToken: ct))).ToList();
        var wanted = lines.Where(x => !string.IsNullOrWhiteSpace(x.ItemId))
            .Select(x => new ReturnQtyRow { ItemId = x.ItemId.Trim(), LineId = x.DeliveryItemId, Qty = x.Qty }).ToList();

        static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        foreach (var group in wanted.GroupBy(x => x.ItemId, StringComparer.OrdinalIgnoreCase))
        {
            await ThrowIfOverAsync(group.Key, x => Same(x.ItemId, group.Key));
        }

        foreach (var line in sold.Where(s => wanted.Any(x => Same(x.LineId, s.LineId) && Same(x.ItemId, s.ItemId))))
        {
            await ThrowIfOverAsync(line.ItemId, x => Same(x.LineId, line.LineId) && Same(x.ItemId, line.ItemId));
        }

        async Task ThrowIfOverAsync(string itemId, Func<ReturnQtyRow, bool> match)
        {
            var soldQty = sold.Where(match).Sum(x => x.Qty);
            var doneQty = returned.Where(match).Sum(x => x.Qty);
            var askQty = wanted.Where(match).Sum(x => x.Qty);
            var remain = soldQty - doneQty;
            if (askQty <= remain) return;

            // 🔴 작8 교훈: 막는 것 ≠ 알려주는 것. 얼마가 남았는지 말해 준다.
            var itemName = await conn.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
                "SELECT item_name FROM items WHERE item_id=@Iid AND tenant_id=@Tid",
                new { Iid = itemId, Tid = tenantId }, transaction: tx, cancellationToken: ct)) ?? itemId;
            throw new InvalidOperationException(
                remain <= 0
                    ? $"[{itemName}] 은(는) 이미 전량 반품되었습니다(판매 {soldQty:0.##} · 반품 {doneQty:0.##})."
                    : $"[{itemName}] 반품 가능 수량을 넘었습니다. 판매 {soldQty:0.##} · 기반품 {doneQty:0.##} · 잔량 {remain:0.##} (요청 {askQty:0.##})");
        }
    }

    private sealed class ReturnQtyRow
    {
        public string? LineId { get; init; }
        public string ItemId { get; init; } = string.Empty;
        public decimal Qty { get; init; }
    }

    /// <summary>판매반품 줄의 세금을 바로잡는다(20261229 결함 49). 원 거래명세서의 그 줄(없으면 같은 품목 합)이 낸 비율, 원 거래가 없으면 품목의 세금 구분을 따른다.</summary>
    /// <remarks>원 거래명세서를 잠근 거래 안에서 부른다.</remarks>
    private async Task NormalizeSalesReturnAmountsAsync(
        IDbTransaction tx, string tenantId, string? deliveryId, List<CreateSalesReturnItemRequest> items, string? selfReturnId, CancellationToken ct)
    {
        foreach (var x in items) x.SupplyAmount = LineTax.WonSupply(x.SupplyAmount);   // 20261230 D9 2번 — 공급가도 줄마다 원 단위
        var inputs = await SalesReturnTaxInputsAsync(_db, tx, tenantId, deliveryId, selfReturnId,
            items.Select(x => new ReturnShare.Line { ItemId = x.ItemId, LineId = x.DeliveryItemId, Qty = x.Qty, UnitPrice = x.UnitPrice, Supply = x.SupplyAmount, Vat = x.VatAmount }).ToList(), ct);
        var vats = await LineTaxNormalizer.NormalizeVatAsync(_db, tx, tenantId, inputs, ct);
        for (var i = 0; i < items.Count; i++) (items[i].SupplyAmount, items[i].VatAmount) = (inputs[i].Supply, vats[i]);
    }

    /// <summary>판매반품 줄마다 원 거래명세서의 공급가 · 세금과 남은 몫을 붙인다. 저장 · 고쳐 저장과 확정이 같이 쓴다.</summary>
    private static async Task<List<LineTaxInput>> SalesReturnTaxInputsAsync(
        IDbConnection conn, IDbTransaction? tx, string tenantId, string? deliveryId, string? selfReturnId,
        IReadOnlyList<ReturnShare.Line> items, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(deliveryId)) return ReturnShare.Build(Array.Empty<ReturnShare.Line>(), Array.Empty<ReturnShare.Line>(), items);

        var arg = new { Did = deliveryId, Tid = tenantId, Self = selfReturnId ?? string.Empty };
        var sold = (await conn.QueryAsync<ReturnShare.Line>(new CommandDefinition(
            """
            SELECT delivery_item_id AS LineId, item_id AS ItemId, qty AS Qty, unit_price AS UnitPrice, supply_amount AS Supply, vat_amount AS Vat
              FROM sales_delivery_items
             WHERE delivery_id=@Did AND tenant_id=@Tid AND item_id IS NOT NULL
            """, arg, transaction: tx, cancellationToken: ct))).ToList();
        // ⚠️ 철자 — sales_returns 는 'canceled'(l 하나)다.
        var others = (await conn.QueryAsync<ReturnShare.Line>(new CommandDefinition(
            """
            SELECT sri.delivery_item_id AS LineId, sri.item_id AS ItemId, sri.qty AS Qty, sri.supply_amount AS Supply, sri.vat_amount AS Vat
              FROM sales_return_items sri
              JOIN sales_returns sr ON sr.return_id = sri.return_id AND sr.tenant_id = sri.tenant_id
             WHERE sr.delivery_id=@Did AND sr.tenant_id=@Tid
               AND sr.is_deleted=0 AND sr.status <> 'canceled' AND sr.return_id <> @Self
            """, arg, transaction: tx, cancellationToken: ct))).ToList();
        return ReturnShare.Build(sold, others, items);
    }

    /// <summary>
    /// <c>sales_return_items.is_loss</c> 가 이 DB 에 있는지 본다 (20260825작10).
    /// </summary>
    /// <remarks>
    /// <para>
    /// 사장님 1.3.13 실측에서 반품확정이 <b>500</b> 으로 죽었다. 재현해 보니 원인은
    /// <c>Unknown column 'is_loss' in 'SELECT'</c> — DB-108(작6)이 아직 안 들어간 DB 였다.
    /// </para>
    /// <para>
    /// 🔴 <b>헌법 #13</b> — 새 SQL 을 던지기 전에 실제 스키마를 확인한다.
    /// 컬럼이 있을 거라 믿고 쓰면, 마이그가 하루라도 늦게 도착한 고객은 그날 업무를 못 한다.
    /// </para>
    /// <para>
    /// ⚠️ 이 검사는 <b>기능을 끄지 않는다.</b> 컬럼이 생기는 순간 로스 판정은 그대로 살아난다.
    /// </para>
    /// </remarks>
    /// <summary>
    /// 🔴 <b>20260825작15 — 반품확정 500 의 진짜 원인.</b>
    /// <c>is_loss</c> 값을 <b>어떤 CLR 타입으로 와도</b> 안전하게 판정한다.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>[무엇이 문제였나]</b> 종전 코드는 <c>(int)(it.is_loss ?? 0) == 0</c> 이었다.
    /// 그런데 MySqlConnector 는 <c>TINYINT(1)</c> 을 <b><c>Boolean</c></b> 으로 돌려준다
    /// (연결문자열에 <c>TreatTinyAsBoolean=false</c> 가 없어 기본값 <c>true</c> 적용).
    /// <c>dynamic</c> 캐스팅은 런타임 실제 타입이 정확히 맞아야 하므로
    /// <c>bool → int</c> 는 <c>RuntimeBinderException</c> 이다.
    /// </para>
    /// <para>
    /// 🔴 <b>세 번의 봉합이 전부 거꾸로였다.</b> 작10·작12 는 *"마이그(DB-108)가 안 들어간 DB"* 를 고쳤는데,
    /// 폴백(<c>0 AS is_loss</c>)은 <c>Int32</c> 라 <b>정상 동작</b>했고
    /// 정작 죽는 것은 <b>마이그가 들어간 DB</b>(실컬럼 → <c>Boolean</c>)였다.
    /// 사장님 PC 는 DB-108 이 적용돼 있어 계속 500 이 났다.
    /// </para>
    /// <para>
    /// <b>[증상 모양 대조]</b> <c>RuntimeBinderException</c> 은
    /// <c>InvalidOperationException</c>(→400)도 <c>MySqlException</c>(1054/1146/1062→400, 1451/1452→409)도 아니라
    /// 미들웨어 마지막 <c>catch(Exception)</c> 으로 떨어져 <b>정확히 500</b> 이다.
    /// 실측으로 재현했다 — <c>Cannot convert type 'bool' to 'int'</c>.
    /// </para>
    /// <para>
    /// ⚠️ 이 예외는 트랜잭션 <b>안</b>에서 터져 롤백된다 ⇒ <b>원장이 안 남는다</b> ⇒
    /// 작13 이 넣은 "이미 재고에 반영됨" 진입 가드에도 안 걸린다.
    /// 그래서 <b>몇 번을 눌러도 똑같이 500</b> 이었다.
    /// </para>
    /// <para>
    /// 🔴 <b>타입을 하나로 못박지 않는다.</b> 연결문자열 설정·DB 버전·컬럼 정의에 따라
    /// <c>bool</c>·<c>sbyte</c>·<c>int</c>·<c>long</c> 중 무엇이든 올 수 있다.
    /// <c>Convert.ToInt32</c> 는 이 전부를 받는다 — 한 타입만 가정하면 같은 사고가 또 난다.
    /// </para>
    /// </summary>
    /// <returns>파손 로스면 <c>true</c>. 값이 없으면 <c>false</c>(정상품 — 안전측).</returns>
    private static bool IsLossValue(object? raw)
    {
        if (raw is null || raw is DBNull) return false;
        try
        {
            return Convert.ToInt32(raw) != 0;
        }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
        {
            // 헌법 #15 — 침묵하지 않는다. 못 읽으면 정상품(재고 반영)으로 본다.
            //   로스로 오판하면 재고가 안 늘어 현장 숫자와 어긋난다. 안전측은 false 다.
            System.Diagnostics.Trace.TraceWarning(
                $"[SalesService] is_loss 값을 읽지 못했다 — 정상품으로 본다. 실제타입={raw.GetType().Name} 값={raw}");
            return false;
        }
    }

    private async Task<bool> HasSalesReturnLossColumnAsync(CancellationToken ct)
    {
        try
        {
            var n = await _db.ExecuteScalarAsync<int>(new CommandDefinition(
                """
                SELECT COUNT(*) FROM information_schema.COLUMNS
                 WHERE TABLE_SCHEMA = DATABASE()
                   AND TABLE_NAME   = 'sales_return_items'
                   AND COLUMN_NAME  = 'is_loss'
                """,
                cancellationToken: ct)).ConfigureAwait(false);
            return n > 0;
        }
        catch (Exception ex)
        {
            // 헌법 #15 — 침묵하지 않는다. 못 읽으면 없는 쪽(안전측)으로 본다.
            System.Diagnostics.Trace.TraceWarning($"[SalesService] is_loss 컬럼 확인 실패: {ex.Message}");
            return false;
        }
    }

    // 매출반품 확정 — draft → confirmed + 재고 IN + 매출 역분개 (단일 트랜잭션).
    // 매입반품 ConfirmPurchaseReturnAsync의 거울 — move_type out→in, RecordPurchaseReturn→RecordSalesDeliveryCancel.
    public async Task ConfirmSalesReturnAsync(string returnId, string tenantId, string? employeeId, CancellationToken ct = default)
    {
        const string headerSql =
            "SELECT return_id, delivery_id, partner_id, return_date, status, return_no, total_amount, vat_amount FROM sales_returns WHERE return_id=@Id AND tenant_id=@Tid AND is_deleted=0";
        var header = await _db.QueryFirstOrDefaultAsync<dynamic>(new CommandDefinition(
            headerSql,
            new { Id = returnId, Tid = tenantId }, cancellationToken: ct))
            ?? throw new InvalidOperationException("반품 문서를 찾을 수 없습니다.");

        if ((string)header.status != "draft")
            throw new InvalidOperationException("확정 전인 반품만 확정할 수 있습니다.");

        // 🔴 20260825작13 — 사장님 실측 반려(1.3.15): 반품확정이 여전히 500.
        //   [무엇이었나] `stock_ledger` 에 UNIQUE(uq_stock_ledger_source: source_type·source_id·item_id·move_type),
        //     `journal_entries` 에 UNIQUE(uq_je_source: tenant_id·source_type·source_id) 가 걸려 있다.
        //     원장이 이미 남아 있는 반품을 다시 확정하면 INSERT 가 **MySQL 1062(Duplicate entry)** 로 죽는다.
        //   🔴 [왜 500 이었나] 1062 는 미들웨어의 어느 필터에도 안 걸린다 —
        //     1054/1146(스키마) 도 아니고 1451/1452(FK→409) 도 아니라
        //     마지막 catch(Exception) 으로 떨어져 **{"error":"서버 오류가 발생했습니다"} 500**.
        //     레포 전체에서 1062 를 잡는 곳이 **한 군데도 없었다**(grep 0건).
        //   [어떻게 생기나] 상태 전환(6단계)은 트랜잭션 마지막이다. 그 앞 단계가 커밋된 뒤
        //     뒤에서 실패하면 상태는 draft 로 남고 원장만 남는 창이 생긴다.
        //     그 뒤로는 몇 번을 눌러도 1062 → 500 이 반복된다. **누르는 사람은 이유를 알 수 없다.**
        //   [고침] 원장이 이미 있으면 **중복 기록 대신 사람 말로 안내**한다(InvalidOperationException → 400).
        //     헌법 #3(원장 INSERT ONLY)이라 지우지 않는다 — 지우는 게 아니라 **막는다.**
        var ledgerExists = await _db.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            SELECT COUNT(*) FROM stock_ledger
             WHERE tenant_id = @Tid AND source_type = 'sales_return' AND source_id = @Id
            """,
            new { Id = returnId, Tid = tenantId }, cancellationToken: ct)).ConfigureAwait(false);

        if (ledgerExists > 0)
        {
            throw new InvalidOperationException(
                "이 반품은 이미 재고에 반영되어 있습니다. 목록을 새로고침해 상태를 확인해주세요. "
                + "계속 같은 문제가 보이면 관리자에게 알려주세요.");
        }

        DateTime rd = (DateTime)header.return_date;
        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tenantId, rd, ct);

        // 20260825작10: is_loss 컬럼이 아직 없는 DB 에서도 확정은 되어야 한다.
        //   사장님 1.3.13 실측 500 의 실제 원인이 여기였다 — "Unknown column 'is_loss' in 'SELECT'".
        //   DB-108(작6) 이 아직 안 들어간 고객 DB 에서 이 SELECT 가 통째로 죽었다.
        //   🔴 로스 기능을 끄는 게 아니다. 컬럼이 생기면 그대로 동작한다.
        //      마이그가 늦게 도착한 DB 에서도 반품확정 자체는 되게 한다(헌법 #20 — 흐름은 안 끊는다).
        var hasLossColumn = await HasSalesReturnLossColumnAsync(ct).ConfigureAwait(false);
        var lossSelect = hasLossColumn ? "is_loss" : "0 AS is_loss";
        string returnNo;
        decimal totalAmount, vatAmount;

        using var tx = await _unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var conn = _unitOfWork.GetDbConnection();
            var dbTx = tx.DbTransaction;

            // 0) 20261229 결함 39 — 원 거래명세서를 먼저 잠가 「확정」인지 보고, 이어서 이 반품을 「임시저장 → 확정」으로 바꿔 차지한다.
            //    매출취소가 끼어들면 둘 가운데 늦은 쪽이 멈춘다. 고쳐 저장 · 삭제 · 두 번째 확정도 여기서 한 줄로 선다.
            var sourceId = (string?)header.delivery_id;
            var checkedPartnerId = (string?)header.partner_id;
            await LockReturnSourceAsync(conn, dbTx, tenantId, sourceId, checkedPartnerId, "LOCK IN SHARE MODE", ct);
            //    20261230 D9 2번 — 이어서 원 거래명세서의 줄을 쥔다. 같은 명세서의 반품 둘을 함께 확정하면 한 사람씩 선다.
            //    머리는 함께 쥐기만 하므로(위 설명) 이것이 없으면 둘이 같은 「남은 세금」을 가져간다. 매출취소는 머리에서 기다리므로 줄을 두고 물리지 않는다.
            if (!string.IsNullOrWhiteSpace(sourceId))
            {
                await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
                    "SELECT delivery_item_id FROM sales_delivery_items WHERE delivery_id=@Did AND tenant_id=@Tid FOR UPDATE",
                    new { Did = sourceId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));
            }
            var claimed = await conn.ExecuteAsync(new CommandDefinition(
                "UPDATE sales_returns SET status='confirmed', updated_at=NOW(6) WHERE return_id=@Id AND tenant_id=@Tid AND status='draft' AND is_deleted=0",
                new { Id = returnId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));
            if (claimed == 0) throw new InvalidOperationException(PurchaseService.DraftTakenMessage);

            //    머리와 줄은 차지한 뒤에 다시 읽는다. 그 사이 원 거래명세서나 거래처가 바뀌었으면 위에서 본 것과 다르므로 멈춘다.
            header = await conn.QueryFirstAsync<dynamic>(new CommandDefinition(
                headerSql, new { Id = returnId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));
            if (!string.Equals(sourceId ?? "", (string?)header.delivery_id ?? "", StringComparison.OrdinalIgnoreCase)
                || !string.Equals(checkedPartnerId ?? "", (string?)header.partner_id ?? "", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(PurchaseService.DraftTakenMessage);
            var items = (await conn.QueryAsync<dynamic>(new CommandDefinition(
                // 20260825작6: is_loss 를 함께 읽는다 — 파손품은 재고에 넣지 않는다.
                $"SELECT item_id, delivery_item_id, qty, unit_price, supply_amount, warehouse_id, {lossSelect} FROM sales_return_items WHERE return_id=@Id AND tenant_id=@Tid",
                new { Id = returnId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct))).ToList();
            await PartnerTenantGuard.EnsurePartnerBelongsToTenantAsync(conn, tenantId, (string?)header.partner_id, dbTx, ct);   // 20270101
            // 20261231 — 재고를 쓰기 앞에서 줄의 창고를 본다. 재고에 안 적히는 파손 줄도 같이 본다.
            await WarehouseTenantGuard.EnsureBelongsAsync(conn, dbTx, tenantId, items.Select(x => (string?)x.warehouse_id), ct);
            rd = (DateTime)header.return_date;
            var partnerId = (string)header.partner_id;
            returnNo = (string)header.return_no;
            totalAmount = (decimal)header.total_amount;

            await ApprovalTriggerHelper.EnsureNotClosedAsync(conn, dbTx!, tenantId, rd, ct);

            // 20261229 결함 49 — 고치기 전에 저장된 초안의 세금을 분개 앞에서 바로잡는다. 원 판매가 있으면 그 비율이다.
            vatAmount = await DraftLineTax.FixAsync(conn, dbTx!, tenantId, DraftLineTax.SalesReturn, returnId, ct,
                    lines => SalesReturnTaxInputsAsync(conn, dbTx, tenantId, sourceId, returnId,
                        lines.Select(x => new ReturnShare.Line { ItemId = x.ItemId, LineId = x.SourceLineId, Qty = x.Qty, Supply = x.Supply, Vat = x.Vat }).ToList(), ct))
                ?? (decimal)header.vat_amount;
            await EnsureWithinDeliveryQtyAsync(conn, dbTx, tenantId, sourceId,
                items.Select(x => ((string)x.item_id, (string?)x.delivery_item_id, (decimal)x.qty)), returnId, ct);

            // 기본창고 폴백 — 매입반품·판매·BOM과 동일(wh_code MAIN 우선, 헌법 #12 대칭).
            var returnDefaultWh = await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
                """
                SELECT warehouse_id FROM warehouses
                 WHERE tenant_id = @TenantId AND is_active = 1
                 ORDER BY (CASE WHEN wh_code IN ('MAIN','WH-MAIN') THEN 0 ELSE 1 END), wh_code
                 LIMIT 1
                """,
                new { TenantId = tenantId }, transaction: dbTx, cancellationToken: ct));
            if (string.IsNullOrEmpty(returnDefaultWh))
                throw new InvalidOperationException("활성 창고가 없습니다. 창고를 먼저 등록해주세요.");

            // stock_ledger UNIQUE 키(tenant, source_type=sales_return, source_id=returnId, item_id, move_type=in, warehouse_id)
            // 단위 유일 — 「상품 + 창고」로 합산해 창고마다 1행만 기록한다(20261231 · 종전엔 첫 줄의 창고로 몰렸다).
            // 🔴 20260825작6 — 파손 로스는 재고에 넣지 않는다.
            //   사장님 정의: "파손이면 로스로 정의, 파손이 아니면 재입고(재고반영)".
            //   팔 수 없는 물건을 재고로 잡으면 현장에서 세는 숫자와 어긋난다.
            //   ⚠️ 걸러내는 것은 재고뿐이다 — 매출·미수 차감(③④)은 로스도 그대로 간다.
            //      물건은 못 쓰지만 고객에게 돈은 돌려주기 때문이다.
            var returnGroups = items
                .Where(it => !IsLossValue((object?)it.is_loss))
                .GroupBy(it => (ItemId: (string)it.item_id,
                    Wh: string.IsNullOrWhiteSpace((string?)it.warehouse_id) ? returnDefaultWh : (string)it.warehouse_id))
                .Select(g => new
                {
                    g.Key.ItemId,
                    g.Key.Wh,
                    Qty = g.Sum(x => (decimal)x.qty),
                    Supply = g.Sum(x => (decimal)x.supply_amount),
                    UnitPrice = (decimal)g.First().unit_price
                })
                .OrderBy(g => g.ItemId, StringComparer.Ordinal).ThenBy(g => g.Wh, StringComparer.Ordinal)   // 창고 재고는 늘 같은 차례로 잠근다
                .ToList();

            // 1) 재고원장 Reverse IN INSERT (매출 OUT의 역행 — 반품 입고로 재고 증가)
            foreach (var g in returnGroups)
            {
                await conn.ExecuteAsync(new CommandDefinition(
                    """
                    INSERT INTO stock_ledger
                      (tenant_id, item_id, warehouse_id, partner_id, employee_id, ledger_date, ym,
                       move_type, source_type, source_id, doc_no, qty_in, qty_out, unit_cost, supply_amount, memo)
                    VALUES
                      (@Tid, @ItemId, @Wh, @PartnerId, @EmpId, @Date, @Ym,
                       'in', 'sales_return', @Rid, @DocNo, @Qty, 0, @UnitPrice, @Supply, '매출반품 (Reverse IN)')
                    """,
                    new
                    {
                        Tid = tenantId, ItemId = g.ItemId, Wh = g.Wh, PartnerId = partnerId, EmpId = employeeId,
                        Date = rd, Ym = rd.ToString("yyyy-MM"), Rid = returnId, DocNo = returnNo,
                        Qty = g.Qty, UnitPrice = g.UnitPrice, Supply = g.Supply
                    },
                    transaction: dbTx, cancellationToken: ct));

                // 2) item_stock 증가 — 없는 레코드도 방어적 UPSERT
                await conn.ExecuteAsync(new CommandDefinition(
                    """
                    INSERT INTO item_stock (stock_id, tenant_id, item_id, warehouse_id, current_qty, avg_cost, last_updated_at)
                    VALUES (UUID(), @TenantId, @ItemId, @WarehouseId, @Qty, @UnitCost, NOW(6))
                    ON DUPLICATE KEY UPDATE
                      current_qty = current_qty + @Qty,
                      last_updated_at = NOW(6)
                    """,
                    new { TenantId = tenantId, ItemId = g.ItemId, WarehouseId = g.Wh, Qty = g.Qty, UnitCost = g.UnitPrice },
                    transaction: dbTx, cancellationToken: ct));
            }

            // 3) monthly_summary 매출 역산 — MonthlySummaryGuard 멱등 가드 (ConfirmDelivery 대칭)
            await MonthlySummaryGuard.TryApplyAsync(
                conn, dbTx, tenantId: tenantId, date: rd,
                sourceType: "sales_return_confirmed", sourceId: returnId,
                field: MonthlySummaryGuard.SummaryField.TotalSales, amount: -totalAmount, ct: ct);

            // 4) partner_balance 매출 역산 (반품 확정 시 total_sales 차감)
            await conn.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO partner_balance
                  (balance_id, tenant_id, partner_id, total_sales, total_receipt, total_purchase, total_payment, last_updated_at)
                VALUES
                  (UUID(), @TenantId, @PartnerId, -@Amount, 0, 0, 0, NOW(6))
                ON DUPLICATE KEY UPDATE
                  total_sales     = total_sales - @Amount,
                  last_updated_at = NOW(6)
                """,
                new { TenantId = tenantId, PartnerId = partnerId, Amount = totalAmount + vatAmount },
                transaction: dbTx, cancellationToken: ct));

            // 5) 회계 역분개 — 매출반품 전용 키(sales_return). 2026-08-28 작12: 종전 sales_delivery_cancel 차용 해소
            if (totalAmount != 0m || vatAmount != 0m)
            {
                await AutoJournalHelper.RecordSalesReturnAsync(
                    conn, dbTx!, tenantId, returnId, returnNo, rd, partnerId, totalAmount, vatAmount, employeeId, ct);
            }

            // 6) 상태 전환은 0단계에서 이미 했다.
            await tx.CommitAsync(ct);
            await _audit.LogAsync("confirm", "sales_return", returnId, ct: ct);
        }
        catch (Exception ex)
        {
            // 🔴 20260825작14 — 무엇이 터졌는지 남긴다.
            //   종전엔 조용히 롤백하고 다시 던지기만 해서, 로그엔 미들웨어의 마지막 줄만 남았다.
            //   반품확정 500 을 세 차례(작10·작12·작13) 쫓는 동안 **어느 단계에서 죽었는지**
            //   알 수 없어 매번 추측으로 다음 후보를 골랐다. 예외 종류와 MySQL 번호만 있어도
            //   다음 사람은 첫 줄에서 시작할 수 있다(헌법 #15 — 침묵하지 않는다).
            var mysqlNo = (ex as MySqlConnector.MySqlException)?.Number;
            System.Diagnostics.Trace.TraceError(
                $"[SalesService] 매출반품 확정 실패 return_id={returnId} "
                + $"예외={ex.GetType().Name} MySQL번호={(mysqlNo?.ToString() ?? "없음")} 메시지={ex.Message}");
            try { await tx.RollbackAsync(ct); } catch (Exception rbex) { Console.Error.WriteLine($"[SalesService] rollback failed: {rbex.Message}"); }
            throw;
        }

        // 결재 트리거 (커밋 이후) — 실패해도 반품 확정 원장은 유효
        try
        {
            await ApprovalTriggerHelper.TryCreateApprovalAsync(_db,
                "sales_return", returnId, returnNo,
                $"매출반품 확정: {returnNo}", totalAmount + vatAmount,
                tenantId, "system", "확정자", ct, _notifier);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning($"[ApprovalTrigger] 매출반품 {returnNo} 결재 트리거 실패: {ex.Message}");
        }
    }

    // ─────────────────────────────────────────────────────────────────────
    // 매출반품 취소 — confirmed → canceled. 확정(ConfirmSalesReturnAsync)의 정확한 역행.
    //   봉합 (2026-06-23, 15차 적대검증 15-P1): 종전엔 확정 반품을 되돌릴 경로가 없어, 잘못 확정 시
    //   운영자가 원장을 직접 손대야 했다(헌법 #3 INSERT ONLY 위반 유발). 확정 6단계를 단일 트랜잭션으로 역행:
    //   ① stock_ledger Reverse OUT(확정 IN 되돌림) ② item_stock 차감 ③ monthly_summary +복원
    //   ④ partner_balance total_sales +복원 ⑤ 회계 매출복원 기표 ⑥ status=canceled.
    //   멱등: confirmed 상태만 취소 가능 → 취소 후 canceled 라 두 번 눌러도 차단(stock_ledger/journal UNIQUE 보호).
    // ─────────────────────────────────────────────────────────────────────
    public async Task CancelSalesReturnAsync(string returnId, string tenantId, string? employeeId, CancellationToken ct = default)
    {
        var header = await _db.QueryFirstOrDefaultAsync<dynamic>(new CommandDefinition(
            "SELECT return_no, partner_id, return_date, status, total_amount, vat_amount FROM sales_returns WHERE return_id=@Id AND tenant_id=@Tid AND is_deleted=0",
            new { Id = returnId, Tid = tenantId }, cancellationToken: ct))
            ?? throw new InvalidOperationException("반품 문서를 찾을 수 없습니다.");

        if ((string)header.status != "confirmed")
            throw new InvalidOperationException("확정한 반품만 취소할 수 있습니다.");

        DateTime rd = (DateTime)header.return_date;
        // 마감월 보호 — 확정과 동일(닫힌 월의 원장은 건드리지 않는다).
        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tenantId, rd, ct);

        // 20260825작10: 확정과 대칭 — 여기도 컬럼 없는 DB 를 견딘다.
        //   확정만 고치고 취소를 두면 "확정은 되는데 되돌리진 못하는" 반쪽이 된다(작9 교훈).
        var hasLossColumnForCancel = await HasSalesReturnLossColumnAsync(ct).ConfigureAwait(false);
        var lossSelectForCancel = hasLossColumnForCancel ? "is_loss" : "0 AS is_loss";
        var items = (await _db.QueryAsync<dynamic>(new CommandDefinition(
            // 20260825작6: 확정과 대칭 — is_loss 를 함께 읽어 로스는 역행에서도 뺀다.
            $"SELECT item_id, qty, unit_price, supply_amount, warehouse_id, {lossSelectForCancel} FROM sales_return_items WHERE return_id=@Id AND tenant_id=@Tid",
            new { Id = returnId, Tid = tenantId }, cancellationToken: ct))).ToList();

        var returnNo = (string)header.return_no;
        var partnerId = (string)header.partner_id;
        var totalAmount = (decimal)header.total_amount;
        var vatAmount = (decimal)header.vat_amount;

        using var tx = await _unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var conn = _unitOfWork.GetDbConnection();
            var dbTx = tx.DbTransaction;

            // 0) 20261229 — 상태를 먼저 「확정 → 취소」로 바꿔 이 취소를 차지한다. 거래의 첫 문장이어야 한다.
            //    거의 동시에 온 다른 취소는 여기서 기다렸다가 0줄을 받고, 잔액 · 재고를 건드리기 전에 멈춘다.
            var claimed = await conn.ExecuteAsync(new CommandDefinition(
                "UPDATE sales_returns SET status='canceled', updated_at=NOW(6) WHERE return_id=@Id AND tenant_id=@Tid AND status='confirmed'",
                new { Id = returnId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));
            if (claimed == 0)
                throw new InvalidOperationException("확정한 반품만 취소할 수 있습니다.");
            await ApprovalTriggerHelper.EnsureNotClosedAsync(conn, dbTx!, tenantId, rd, ct);   // 결함 60 — 그 사이 마감됐을 수 있다

            // 20261229 결함 34 — 마이너스 계산서만 남지 않게 한다. 발행도 이 반품 줄을 잠그므로 위에서 차지한 뒤에 보면 겹쳐도 놓치지 않는다.
            var creditNoteNo = await TaxInvoiceCancelStep.FindLiveCreditNoteNoOfReturnAsync(conn, dbTx, tenantId, returnId, ct);
            if (creditNoteNo is not null)
                throw new InvalidOperationException($"마이너스 계산서 {creditNoteNo}이(가) 살아 있습니다. 마이너스 계산서를 먼저 취소하세요.");

            // 기본창고 폴백 — 확정과 동일(wh_code MAIN 우선, 헌법 #12 대칭).
            var returnDefaultWh = await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
                """
                SELECT warehouse_id FROM warehouses
                 WHERE tenant_id = @TenantId AND is_active = 1
                 ORDER BY (CASE WHEN wh_code IN ('MAIN','WH-MAIN') THEN 0 ELSE 1 END), wh_code
                 LIMIT 1
                """,
                new { TenantId = tenantId }, transaction: dbTx, cancellationToken: ct));
            if (string.IsNullOrEmpty(returnDefaultWh))
                throw new InvalidOperationException("활성 창고가 없습니다. 창고를 먼저 등록해주세요.");

            // 20261231 — 확정 때 적힌 원장 줄을 그대로 뒤집어 원장과 item_stock 을 둘 다 되돌린다(매입반품 취소와 같은 방법).
            //   옛 확정은 둘 다 첫 창고로 몰아 적었으므로, 전표 줄로 되돌리면 둘이 함께 틀려 정합성 검사도 모른다.
            var returnGroups = (await conn.QueryAsync<WrittenStockRow>(new CommandDefinition(
                """
                SELECT item_id AS ItemId, warehouse_id AS Wh, qty_in AS Qty, unit_cost AS UnitPrice, supply_amount AS Supply
                  FROM stock_ledger
                 WHERE tenant_id=@Tid AND source_type='sales_return' AND source_id=@Id AND move_type='in'
                 ORDER BY item_id, warehouse_id
                """,
                new { Id = returnId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct))).ToList();

            // 적힌 원장이 없는 옛 반품은 막지 않고 전표 줄을 「상품 + 창고」로 묶어 되돌린다. 모두 파손이면 원장도 되돌릴 것도 없다.
            // 🔴 20260825작6 — 확정에서 재고에 안 넣은 로스는 취소에서도 빼지 않는다.
            //   안 넣은 것을 빼면 재고가 그만큼 마이너스로 어긋난다. 확정과 반드시 같은 잣대여야 한다.
            if (returnGroups.Count == 0) returnGroups = items
                .Where(it => !IsLossValue((object?)it.is_loss))
                .GroupBy(it => (ItemId: (string)it.item_id,
                    Wh: string.IsNullOrEmpty((string?)it.warehouse_id) ? returnDefaultWh : (string)it.warehouse_id))
                .Select(g => new WrittenStockRow
                {
                    ItemId = g.Key.ItemId,
                    Wh = g.Key.Wh,
                    Qty = g.Sum(x => (decimal)x.qty),
                    Supply = g.Sum(x => (decimal)x.supply_amount),
                    UnitPrice = (decimal)g.First().unit_price
                })
                .OrderBy(g => g.ItemId, StringComparer.Ordinal).ThenBy(g => g.Wh, StringComparer.Ordinal)   // 창고 재고는 늘 같은 차례로 잠근다
                .ToList();

            // 20270101 — 돌려받은 물건을 이미 다시 팔았으면 이 취소로 재고가 0 아래로 간다. 음수를 안 쓰는 회사면 판매 확정과 같은 잣대(회사 합산)로 거절한다.
            //   그 창고에만 모자란 것은 판매 확정처럼 막지 않는다. 재고 줄을 잠그고 읽어 겹친 판매가 끝난 뒤의 수량을 본다.
            var negativeStock = await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
                "SELECT setting_value FROM workflow_settings WHERE tenant_id=@Tid AND setting_key='stock.negative_stock_allow' AND is_active=1",
                new { Tid = tenantId }, transaction: dbTx, cancellationToken: ct));
            if (returnGroups.Count > 0 && negativeStock != "true")
            {
                var have = await StockRowLock.LockAndSumAsync(_db, conn, dbTx, tenantId, returnGroups.Select(g => g.ItemId).ToList(), ct);
                foreach (var g in returnGroups.GroupBy(g => g.ItemId, StringComparer.OrdinalIgnoreCase))
                {
                    var (current, back) = (have.GetValueOrDefault(g.Key), g.Sum(x => x.Qty));
                    if (current >= back) continue;
                    var name = await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
                        "SELECT item_name FROM items WHERE tenant_id=@Tid AND item_id=@ItemId",
                        new { Tid = tenantId, ItemId = g.Key }, transaction: dbTx, cancellationToken: ct));
                    throw new InvalidOperationException(
                        $"재고가 부족해 반품을 취소할 수 없습니다. 「{name ?? "품목"}」 있는 수량 {current:#,0.###}, 필요한 수량 {back:#,0.###}");
                }
            }

            // 1) 재고원장 Reverse OUT INSERT (확정 IN 되돌림 — 반품 취소로 재고 다시 감소)
            foreach (var g in returnGroups)
            {
                await conn.ExecuteAsync(new CommandDefinition(
                    """
                    INSERT INTO stock_ledger
                      (tenant_id, item_id, warehouse_id, partner_id, employee_id, ledger_date, ym,
                       move_type, source_type, source_id, doc_no, qty_in, qty_out, unit_cost, supply_amount, memo)
                    VALUES
                      (@Tid, @ItemId, @Wh, @PartnerId, @EmpId, @Date, @Ym,
                       'out', 'sales_return_cancel', @Rid, @DocNo, 0, @Qty, @UnitPrice, @Supply, '매출반품 취소 (Reverse OUT)')
                    """,
                    new
                    {
                        Tid = tenantId, ItemId = g.ItemId, Wh = g.Wh, PartnerId = partnerId, EmpId = employeeId,
                        Date = rd, Ym = rd.ToString("yyyy-MM"), Rid = returnId, DocNo = returnNo,
                        Qty = g.Qty, UnitPrice = g.UnitPrice, Supply = g.Supply
                    },
                    transaction: dbTx, cancellationToken: ct));

                // 2) item_stock 차감 — 확정 시 +Qty 의 역
                await conn.ExecuteAsync(new CommandDefinition(
                    """
                    INSERT INTO item_stock (stock_id, tenant_id, item_id, warehouse_id, current_qty, avg_cost, last_updated_at)
                    VALUES (UUID(), @TenantId, @ItemId, @WarehouseId, -@Qty, @UnitCost, NOW(6))
                    ON DUPLICATE KEY UPDATE
                      current_qty = current_qty - @Qty,
                      last_updated_at = NOW(6)
                    """,
                    new { TenantId = tenantId, ItemId = g.ItemId, WarehouseId = g.Wh, Qty = g.Qty, UnitCost = g.UnitPrice },
                    transaction: dbTx, cancellationToken: ct));
            }

            // 3) monthly_summary 매출 복원 — 확정 시 -totalAmount 의 역(+totalAmount). 전용 source_type 으로 멱등.
            await MonthlySummaryGuard.TryApplyAsync(
                conn, dbTx, tenantId: tenantId, date: rd,
                sourceType: "sales_return_cancel", sourceId: returnId,
                field: MonthlySummaryGuard.SummaryField.TotalSales, amount: totalAmount, ct: ct);

            // 4) partner_balance 매출 복원 (확정 시 차감한 total_sales 를 다시 가산)
            await conn.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO partner_balance
                  (balance_id, tenant_id, partner_id, total_sales, total_receipt, total_purchase, total_payment, last_updated_at)
                VALUES
                  (UUID(), @TenantId, @PartnerId, @Amount, 0, 0, 0, NOW(6))
                ON DUPLICATE KEY UPDATE
                  total_sales     = total_sales + @Amount,
                  last_updated_at = NOW(6)
                """,
                new { TenantId = tenantId, PartnerId = partnerId, Amount = totalAmount + vatAmount },
                transaction: dbTx, cancellationToken: ct));

            // 5) 회계 매출복원 기표 — 확정 역분개의 역(정상 매출분개 방향), 전용 source_type
            var noOriginalJournal = false;
            if (totalAmount != 0m || vatAmount != 0m)
            {
                var reversed = await AutoJournalHelper.RecordSalesReturnCancelAsync(
                    conn, dbTx!, tenantId, returnId, returnNo, rd, partnerId, totalAmount, vatAmount, employeeId, ct);
                // 20261229 — 먼저 온 취소가 이미 끝났다. 위에서 바꾼 잔액 · 재고를 함께 되돌리려고 멈춘다.
                if (reversed == ReverseResult.AlreadyReversed)
                    throw new InvalidOperationException("확정한 반품만 취소할 수 있습니다.");
                // 결함 46 — 되돌릴 분개가 없어도 취소는 한다. 흔적만 남긴다.
                noOriginalJournal = reversed == ReverseResult.NoOriginal;
                if (noOriginalJournal)
                    System.Diagnostics.Trace.TraceWarning($"[SalesService] 판매반품 취소 — 되돌릴 분개가 없습니다. return={returnId}");
            }

            await tx.CommitAsync(ct);
            await _audit.LogAsync("cancel", "sales_return", returnId,
                afterJson: noOriginalJournal ? "{\"status\":\"canceled\",\"journal\":\"no_original\"}" : null, ct: ct);
        }
        catch (Exception)
        {
            try { await tx.RollbackAsync(ct); } catch (Exception rbex) { Console.Error.WriteLine($"[SalesService] rollback failed: {rbex.Message}"); }
            throw;
        }
    }

    // 매출반품 draft 삭제 — confirmed 상태는 별도 취소 경로 필요(매입반품 대칭).
    public async Task DeleteSalesReturnAsync(string returnId, string tenantId, CancellationToken ct = default)
    {
        var row = await _db.QueryFirstOrDefaultAsync<(string? Status, DateTime ReturnDate)>(new CommandDefinition(
            "SELECT status, return_date FROM sales_returns WHERE return_id=@Id AND tenant_id=@Tid AND is_deleted=0",
            new { Id = returnId, Tid = tenantId }, cancellationToken: ct));
        var status = row.Status
            ?? throw new InvalidOperationException("반품 문서를 찾을 수 없습니다.");

        if (status != "draft")
            throw new InvalidOperationException("확정 전인 반품만 삭제할 수 있습니다. 확정한 반품은 먼저 취소해 주세요.");
        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tenantId, row.ReturnDate, ct);   // 결함 60

        using var tx = await _unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var conn = _unitOfWork.GetDbConnection();
            var dbTx = tx.DbTransaction;

            // 20261229 — 읽은 뒤에 확정됐으면 지우지 않는다. 머리를 먼저 잠근다.
            var now = await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
                "SELECT status FROM sales_returns WHERE return_id=@Id AND tenant_id=@Tid AND is_deleted=0 FOR UPDATE",
                new { Id = returnId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));
            if (now != "draft") throw new InvalidOperationException(PurchaseService.DraftTakenMessage);

            await conn.ExecuteAsync(new CommandDefinition(
                "DELETE FROM sales_return_items WHERE return_id=@Id AND tenant_id=@Tid",
                new { Id = returnId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));

            await conn.ExecuteAsync(new CommandDefinition(
                "DELETE FROM sales_returns WHERE return_id=@Id AND tenant_id=@Tid",
                new { Id = returnId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));

            await tx.CommitAsync(ct);
            await _audit.LogAsync("delete", "sales_return", returnId, ct: ct);
        }
        catch (Exception)
        {
            try { await tx.RollbackAsync(ct); } catch (Exception rbex) { Console.Error.WriteLine($"[SalesService] rollback failed: {rbex.Message}"); }
            throw;
        }
    }

    // ─────────────────────────────────────────────────────────────────────
    // 🔴 창고 결정 — 20260903작19 W4 (사장님 오더 2026-09-03)
    //
    //   사장님 지시 3줄:
    //     1. 디폴트 값으로, 상품등록시 지정한 A창고
    //     2. 고객사가 a품목을 a->b창고로 분산하고 싶을때는 재고이송으로 수동변경
    //     3. 매출매입이 이뤄지는 디폴트 값은 상품등록시 지정한 A창고
    //
    //   ⇒ 여러 창고에서 자동으로 긁어모으지 않는다. **상품마스터 창고 하나로 나간다.**
    //     창고 간 이동은 사람이 재고이송으로 한다(2번). 자동 분산은 사장님이 원하는 바가 아니다.
    //
    // 🔴 왜 이 봉합이 필요했나 — 매출만 이 단계가 없었다
    //   매입(PurchaseService:2036)은 이미 「라인 → 상품마스터 → 테넌트 기본창고」 3단이었는데,
    //   매출은 **상품마스터 단계를 통째로 건너뛰고** 테넌트 기본창고(MAIN)로 바로 갔다.
    //   그래서 상품마스터에 A창고를 지정해도 매출은 MAIN 으로 나갔고, A창고에 재고가 있어도
    //   MAIN 이 음수가 됐다(실측: 테스트1창고 -15). 3번 지시가 매출에서만 안 지켜지던 것이다.
    //
    // ⚠️ 매입 코드를 복붙한 게 아니라 **같은 결정 순서를 매출에 세운 것**이다.
    //    매입은 입고, 매출은 출고라 이후 처리가 다르다.
    // ─────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 품목별 기본창고를 한 번에 조회한다 (N+1 방지).
    /// 🔴 warehouses 와 조인해 <b>실재하고 활성인 창고만</b> 돌려준다.
    ///    창고가 지워지거나 비활성화된 뒤 items 에 남은 낡은 id 를 그대로 쓰면
    ///    item_stock·stock_ledger 가 유령 창고에 쌓인다(10차 P0-4 가 막았던 사고).
    ///    유효하지 않으면 이 사전에서 빠지고 테넌트 폴백이 받는다.
    /// </summary>
    // 종전: (tenantId, itemIds, ct) 세 인자 · 트랜잭션 없이 조회 → 수정 저장이 MySqlConnector 예외로 롤백(#372 · 대표 §252) — 20261127 후1 §15 로 선택 인자 tx 를 끝에 더함
    private async Task<Dictionary<string, string>> LoadItemDefaultWarehousesAsync(
        string tenantId, IEnumerable<string> itemIds, CancellationToken ct, IDbTransaction? tx = null)
    {
        var ids = itemIds.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<string, string>();

        var rows = await _db.QueryAsync<(string ItemId, string WarehouseId)>(
            new CommandDefinition(
                """
                SELECT i.item_id, i.default_warehouse_id
                  FROM items i
                  JOIN warehouses w
                    ON w.warehouse_id = i.default_warehouse_id
                   AND w.tenant_id    = i.tenant_id
                   AND w.is_active    = 1
                 WHERE i.tenant_id = @TenantId
                   AND i.item_id IN @Ids
                   AND i.default_warehouse_id IS NOT NULL
                   AND i.default_warehouse_id <> ''
                """,
                new { TenantId = tenantId, Ids = ids },
                // 종전: transaction 인자 없음 — 20261127 후1 §15 로 tx 를 넘김(공용 WarehouseLookup 꼴)
                transaction: tx,
                cancellationToken: ct)).ConfigureAwait(false);

        return rows.ToDictionary(r => r.ItemId, r => r.WarehouseId);
    }

    /// <summary>
    /// 창고 결정 — <b>공용 <see cref="WarehouseResolver"/> 에 위임한다.</b>
    /// 🔴 매입과 <b>같은 규칙</b>을 써야 해서 한 곳에 두었다. 각자 갖고 있으면 또 한쪽만 고쳐진다.
    /// </summary>
    private static string ResolveLineWarehouse(
        string? lineWarehouseId,
        string itemId,
        IReadOnlyDictionary<string, string> itemDefaults,
        string tenantDefaultWarehouseId)
        => WarehouseResolver.Resolve(lineWarehouseId, itemId, itemDefaults, tenantDefaultWarehouseId);
}
