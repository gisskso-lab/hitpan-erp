using HitPan.Contracts.Idempotency;
using System.Data;
using Dapper;
using HitPan.Application.Common;
using HitPan.Application.DTOs.Purchase;
using HitPan.Application.Events;
using HitPan.Application.Interfaces;
using HitPan.Contracts;
using HitPan.Domain.Entities;
using HitPan.Domain.Enums;

namespace HitPan.Application.Services;

public class PurchaseService : IPurchaseService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentTenant _currentTenant;
    private readonly IDbConnection _db;
    private readonly IAuditService _audit;
    private readonly IEventPublisher? _events;

    // 작(2026-08-13) 단계2: 발주·매입 결재도 같은 결재함에 뜬다. 알림을 빼면 반쪽이 된다.
    private readonly INotificationService? _notifier;

    public PurchaseService(IUnitOfWork unitOfWork, ICurrentTenant currentTenant, IDbConnection db, IAuditService audit, IEventPublisher? events = null, INotificationService? notifier = null)
    {
        _unitOfWork = unitOfWork;
        _currentTenant = currentTenant;
        _db = db;
        _audit = audit;
        _events = events;
        _notifier = notifier;
    }

    public async Task<string> CreateOrderAsync(CreatePurchaseOrderRequest request, CancellationToken ct = default)
    {
        // 🔴 W-G1-51 후1 E8 — 번호 따기 · 첫 쓰기 전에 품목이 이 회사 것인지 본다(회사 값 = JWT).
        await ItemTenantGuard.EnsureItemsNotDeletedAsync(
            _db, _currentTenant.TenantId, request.Items.Select(x => x.ItemId), null, ct);
        await PartnerTenantGuard.EnsurePartnersNotDeletedAsync(_db, _currentTenant.TenantId, [request.PartnerId], null, ct);   // 20261231

        // 20261229 결함 49 — 화면이 보낸 세금을 품목의 세금 구분에 맞춘다. 전표 합은 아래에서 이 줄들로 셈한다.
        foreach (var x in request.Items) x.SupplyAmount = LineTax.WonSupply(x.SupplyAmount);   // 20261230 D9 2번 — 공급가도 줄마다 원 단위
        var lineVats = await LineTaxNormalizer.NormalizeVatAsync(
            _db, null, _currentTenant.TenantId!, request.Items.Select(x => new LineTaxInput(x.ItemId, x.SupplyAmount, x.VatAmount)).ToList(), ct);
        for (var i = 0; i < request.Items.Count; i++) request.Items[i].VatAmount = lineVats[i];

        var poRepo = _unitOfWork.Repository<PurchaseOrder>();
        var poItemRepo = _unitOfWork.Repository<PurchaseOrderItem>();

        var now = BusinessDate.Now;
        var date = request.PoDate == default ? now.Date : request.PoDate.Date;
        // WO-11: 한글 prefix 통일 (발주서 = 발-)
        var prefix = $"발-{date:yyyyMMdd}-";
        // 작20260428이7 P0-A: EF FindAsync.Count 패턴은 미저장 엔티티 누락 → UNIQUE 충돌. DB MAX 직조회.
        var poNo = await DocumentNumberHelper.NextNumberAsync(
            _db, _currentTenant.TenantId, "purchase_orders", "po_no", prefix, ct);

        var poId = KeyedId.Of("purchase_order", _currentTenant.TenantId!, request.SaveKey);
        var po = new PurchaseOrder
        {
            Id = poId,
            PoId = poId,
            TenantId = _currentTenant.TenantId,
            PoNo = poNo,
            PartnerId = request.PartnerId,
            EmployeeId = request.EmployeeId,
            PoDate = date,
            ExpectedDate = request.ExpectedDate,
            Status = PurchaseOrderStatus.Draft,
            TotalAmount = request.Items.Sum(x => x.SupplyAmount),
            VatAmount = request.Items.Sum(x => x.VatAmount),
            Memo = request.Memo,
            // 🔴 20260825작16 — 작성자. 사장님 지시: "목록 그리드도 판매관리와 마찬가지로 담당자 행 추가".
            //   판매 전표와 같은 축이다 — user_id 를 담고 employees.user_id 로 조인해 이름을 낸다.
            //   ⚠️ EmployeeId(담당사원)와 다른 값이다. 담당자는 지정하는 사람, 작성자는 실제로 친 사람.
            CreatedBy = _currentTenant.UserId
        };
        await poRepo.AddAsync(po);

        foreach (var item in request.Items)
        {
            var poItem = new PurchaseOrderItem
            {
                Id = Guid.NewGuid().ToString(),
                PoItemId = Guid.NewGuid().ToString(),
                PoId = poId,
                TenantId = _currentTenant.TenantId,
                ItemId = item.ItemId,
                OrderedQty = item.OrderedQty,
                ReceivedQty = 0m,
                UnitPrice = item.UnitPrice,
                SupplyAmount = item.SupplyAmount,
                VatAmount = item.VatAmount,
                WarehouseId = item.WarehouseId,
                ItemStatus = "pending"
            };
            await poItemRepo.AddAsync(poItem);
        }

        try
        {
            await _unitOfWork.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (!string.IsNullOrWhiteSpace(request.SaveKey) && AutoSourceDoc.IsSameId(ex))
        {
            throw new InvalidOperationException(AutoSourceDoc.AlreadySavedText, ex);   // 20270101 — 같은 저장이 이미 끝나 있다
        }

        // 감사로그 — 발주서 생성
        var poAfterJson = $"{{\"po_no\":\"{poNo}\",\"partner_id\":\"{request.PartnerId}\",\"item_count\":{request.Items.Count}}}";
        await _audit.LogAsync("create", "purchase_order", poId, afterJson: poAfterJson, ct: ct);

        return poId;
    }

    public async Task<string> CreateReceiptAsync(CreateReceiptRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.PartnerId)) throw new InvalidOperationException("공급처는 필수입니다.");   // DC-786 — 발주서를 함께 만들므로 비면 안 된다
        var orderKey = AutoSourceDoc.KeyOf(request.SaveKey);

        // 🔴 W-G1-51 후1 E9 — 번호 따기 · 첫 쓰기 전에 본다(회사 값 = JWT). 발주 → 매입 전환도 이 입구를 지난다.
        await ItemTenantGuard.EnsureItemsNotDeletedAsync(
            _db, _currentTenant.TenantId, request.Items.Select(x => x.ItemId), null, ct);
        await PartnerTenantGuard.EnsurePartnersNotDeletedAsync(_db, _currentTenant.TenantId, [request.PartnerId], null, ct);   // 20261231
        await WarehouseTenantGuard.EnsureOpenForSaveAsync(_db, _currentTenant.TenantId!, request.Items.Select(x => x.WarehouseId), ct);   // 20261231
        await SourceLineGuard.Purchase.EnsureForSaveAsync(   // 20270101 — 줄에 적힌 발주 줄 번호가 이 전표의 발주 것인지
            _db, null, _currentTenant.TenantId, request.PartnerId, request.PoId, request.Items.Select(x => (x.PoItemId, (string?)x.ItemId)), ct);
        var links = await SourceLineGuard.Purchase.LinksForSaveAsync(_db, null, _currentTenant.TenantId, request.PoId, request.Items.Select(x => (x.PoItemId, (string?)x.ItemId)).ToList(), ct);
        for (var i = 0; i < links.Count; i++) request.Items[i].PoItemId = links[i];

        // 20261229 결함 49 — 화면이 보낸 세금을 품목의 세금 구분에 맞춘다. 전표 합은 아래에서 이 줄들로 셈한다.
        foreach (var x in request.Items) x.SupplyAmount = LineTax.WonSupply(x.SupplyAmount);   // 20261230 D9 2번 — 공급가도 줄마다 원 단위
        var lineVats = await LineTaxNormalizer.NormalizeVatAsync(
            _db, null, _currentTenant.TenantId!, request.Items.Select(x => new LineTaxInput(x.ItemId, x.SupplyAmount, x.VatAmount)).ToList(), ct);
        for (var i = 0; i < request.Items.Count; i++) request.Items[i].VatAmount = lineVats[i];

        var receiptRepo = _unitOfWork.Repository<PurchaseReceipt>();
        var receiptItemRepo = _unitOfWork.Repository<PurchaseReceiptItem>();

        var now = BusinessDate.Now;
        var date = request.ReceiptDate == default ? now.Date : request.ReceiptDate.Date;
        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, _currentTenant.TenantId!, date, ct);   // 20261229 결함 60

        // WO-11: 한글 prefix 통일 (매입처리 = 매-)
        var prefix = $"매-{date:yyyyMMdd}-";
        // 작20260428이7 P0-A: 174건 자동 사슬 채번 충돌 진범. DB MAX 직조회로 EF 캐시 우회.
        var receiptNo = await DocumentNumberHelper.NextNumberAsync(
            _db, _currentTenant.TenantId, "purchase_receipts", "receipt_no", prefix, ct);

        var receiptId = Guid.NewGuid().ToString();
        var receipt = new PurchaseReceipt
        {
            Id = receiptId,
            ReceiptId = receiptId,
            TenantId = _currentTenant.TenantId,
            ReceiptNo = receiptNo,
            PoId = request.PoId,
            PartnerId = request.PartnerId,
            ReceiptDate = date,
            SourceType = string.IsNullOrWhiteSpace(request.PoId) ? "direct" : "from_po",
            Status = PurchaseReceiptStatus.Draft,
            TotalAmount = request.Items.Sum(x => x.SupplyAmount),
            VatAmount = request.Items.Sum(x => x.VatAmount),
            Memo = request.Memo,
            // 🔴 20260825작16 — 작성자. 사장님 지시: "목록 그리드도 판매관리와 마찬가지로 담당자 행 추가".
            //   판매 전표와 같은 축이다 — user_id 를 담고 employees.user_id 로 조인해 이름을 낸다.
            //   ⚠️ EmployeeId(담당사원)와 다른 값이다. 담당자는 지정하는 사람, 작성자는 실제로 친 사람.
            CreatedBy = _currentTenant.UserId
        };
        await receiptRepo.AddAsync(receipt);

        // 봉합 (2026-06-22, 10차 P0-4-REGRESS, 교차검증 발견): P0-4 의 빈 창고 폴백이 PO전환 경로
        //   (ConvertOrderToReceiptAsync)에만 있어, 직접매입(무PO) 경로는 빈 WarehouseId 가 그대로 영속되어
        //   ConfirmReceipt 의 item_stock UPSERT 가 빈 warehouse_id 로 기록 → 유령 창고 재고(P0-4 가 막으려던
        //   증상)가 직접매입에 잔존했다. 동일 폴백을 직접매입 경로에도 적용한다(판매·BOM·PO전환과 동일 전략).
        await FillEmptyWarehousesAsync(_currentTenant.TenantId!, request.Items, ct).ConfigureAwait(false);

        foreach (var item in request.Items)
        {
            var receiptItem = new PurchaseReceiptItem
            {
                Id = Guid.NewGuid().ToString(),
                ReceiptItemId = Guid.NewGuid().ToString(),
                ReceiptId = receiptId,
                TenantId = _currentTenant.TenantId,
                PoItemId = item.PoItemId,
                ItemId = item.ItemId,
                WarehouseId = item.WarehouseId,
                Qty = item.Qty,
                UnitPrice = item.UnitPrice,
                SupplyAmount = item.SupplyAmount,
                VatAmount = item.VatAmount
            };
            await receiptItemRepo.AddAsync(receiptItem);
        }

        if (!string.IsNullOrWhiteSpace(request.PoId))
        {
            await _unitOfWork.SaveChangesAsync(ct);
        }
        else
        {
            // DC-786 — 발주 없이 저장한 매입이면 발주서를 함께 만들어 잇는다. 한 거래라 어느 쪽이 안 되면 둘 다 안 남는다.
            using var tx = await _unitOfWork.BeginTransactionAsync(ct);
            var conn = _unitOfWork.GetDbConnection();
            receipt.PoId = orderKey;
            await AutoSourceDoc.CreateOrderAsync(
                conn, tx.DbTransaction, orderKey, _currentTenant.TenantId!, request.PartnerId, date, _currentTenant.UserId, ct);
            await _unitOfWork.SaveChangesAsync(ct);
            await AutoSourceDoc.SyncAsync(conn, tx.DbTransaction, _currentTenant.TenantId!, purchase: true, receiptId, receipt.PoId, confirmed: false, ct);
            await tx.CommitAsync(ct);
        }

        // 감사로그 — 매입명세서 생성 (초안)
        var recAfterJson = $"{{\"receipt_no\":\"{receiptNo}\",\"partner_id\":\"{request.PartnerId}\",\"item_count\":{request.Items.Count}}}";
        await _audit.LogAsync("create", "purchase_receipt", receiptId, afterJson: recAfterJson, ct: ct);

        return receiptId;
    }

    // ─────────────────────────────────────────────────────────────────────
    // 20261229 결함 30 — 임시저장 발주서 · 매입명세서를 고쳐 저장한다.
    //   차례: 거절할 것 전부 → 머리 UPDATE(초안일 때만 · 1행 확인) → 줄을 지우고 다시 넣기. 한 거래다.
    //   줄 번호는 DocumentLineLink 로 이어받아 그대로 쓴다.
    // ─────────────────────────────────────────────────────────────────────
    public async Task UpdatePurchaseOrderAsync(
        string poId, UpdatePurchaseOrderRequest request, string tenantId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.PartnerId)) throw new InvalidOperationException("공급처는 필수입니다.");
        if (request.Items.Count == 0) throw new InvalidOperationException("발주 품목은 1건 이상이어야 합니다.");

        // 20261230 — 전환(ConvertOrderToReceiptAsync)과 같은 차례다. 발주 머리를 먼저 잠근 뒤 붙은 매입을 본다. 거절되면 커밋 없이 닫혀 되돌아간다.
        using var tx = await _unitOfWork.BeginTransactionAsync(ct);
        var conn = _unitOfWork.GetDbConnection();
        var dbTx = tx.DbTransaction;

        var (status, oldDate) = await conn.QueryFirstOrDefaultAsync<(string? Status, DateTime PoDate)>(new CommandDefinition(
            "SELECT status AS Status, po_date AS PoDate FROM purchase_orders WHERE po_id=@Id AND tenant_id=@Tid AND is_deleted=0 FOR UPDATE",
            new { Id = poId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));
        if (status is null) throw new InvalidOperationException("발주서를 찾을 수 없습니다.");
        if (!string.Equals(status, "draft", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"「{PurchaseStatusLabels.Order(status)}」 상태의 발주서는 고칠 수 없습니다. 임시저장 상태에서만 고칠 수 있습니다.");
        }

        // DC-215 — 매입이 붙은 발주는 어느 매입명세서 때문인지 번호를 알려 준다.
        var receiptNos = (await conn.QueryAsync<string>(new CommandDefinition(
            """
            SELECT receipt_no FROM purchase_receipts
             WHERE po_id=@Id AND tenant_id=@Tid AND status <> 'cancelled'
             ORDER BY receipt_no
            """,
            new { Id = poId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct))).ToList();
        if (receiptNos.Count > 0)
        {
            throw new InvalidOperationException(
                $"매입명세서({string.Join(", ", receiptNos)})로 이어진 발주서라 고칠 수 없습니다. 매입명세서를 먼저 정리하세요.");
        }

        await ItemTenantGuard.EnsureItemsNotDeletedAsync(conn, tenantId, request.Items.Select(x => x.ItemId), dbTx, ct);
        await PartnerTenantGuard.EnsurePartnersNotDeletedAsync(conn, tenantId, [request.PartnerId], dbTx, ct);   // 20261231

        foreach (var x in request.Items) x.SupplyAmount = LineTax.WonSupply(x.SupplyAmount);   // 20261230 D9 2번 — 공급가도 줄마다 원 단위
        var vats = await LineTaxNormalizer.NormalizeVatAsync(
            conn, dbTx, tenantId, request.Items.Select(x => new LineTaxInput(x.ItemId, x.SupplyAmount, x.VatAmount)).ToList(), ct);

        try
        {
            var headers = await conn.ExecuteAsync(new CommandDefinition(
                """
                UPDATE purchase_orders
                   SET partner_id=@PartnerId, po_date=@PoDate, expected_date=@ExpectedDate, memo=@Memo,
                       total_amount=@Total, vat_amount=@Vat, updated_by=@UserId, updated_at=NOW(6)
                 WHERE po_id=@Id AND tenant_id=@Tid AND status='draft' AND is_deleted=0
                """,
                new
                {
                    Id = poId, Tid = tenantId, request.PartnerId, request.ExpectedDate, request.Memo,
                    PoDate = request.PoDate == default ? oldDate : request.PoDate.Date,
                    Total = request.Items.Sum(x => x.SupplyAmount), Vat = vats.Sum(), _currentTenant.UserId
                }, transaction: dbTx, cancellationToken: ct));
            if (headers != 1) throw new InvalidOperationException(DraftTakenMessage);

            var oldLines = (await conn.QueryAsync<(string LineId, string ItemId)>(new CommandDefinition(
                "SELECT po_item_id AS LineId, item_id AS ItemId FROM purchase_order_items WHERE po_id=@Id AND tenant_id=@Tid",
                new { Id = poId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct)))
                .Select(x => new DocumentLineLink.OldLine(x.LineId, x.ItemId, null)).ToList();
            var links = DocumentLineLink.Resolve(
                oldLines, request.Items.Select(x => new DocumentLineLink.NewLine(x.PoItemId, x.ItemId)).ToList());

            await conn.ExecuteAsync(new CommandDefinition(
                "DELETE FROM purchase_order_items WHERE po_id=@Id AND tenant_id=@Tid",
                new { Id = poId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));

            for (var i = 0; i < request.Items.Count; i++)
            {
                var item = request.Items[i];
                await conn.ExecuteAsync(new CommandDefinition(
                    """
                    INSERT INTO purchase_order_items (po_item_id, po_id, tenant_id, item_id, ordered_qty, received_qty,
                      unit_price, supply_amount, vat_amount, warehouse_id, item_status)
                    VALUES (@LineId, @Id, @Tid, @ItemId, @OrderedQty, 0, @UnitPrice, @SupplyAmount, @Vat, @WarehouseId, 'pending')
                    """,
                    new
                    {
                        LineId = links[i].LineId ?? Guid.NewGuid().ToString(), Id = poId, Tid = tenantId,
                        item.ItemId, item.OrderedQty, item.UnitPrice, item.SupplyAmount, Vat = vats[i],
                        WarehouseId = string.IsNullOrWhiteSpace(item.WarehouseId) ? null : item.WarehouseId
                    }, transaction: dbTx, cancellationToken: ct));
            }

            await tx.CommitAsync(ct);
        }
        catch (Exception)
        {
            try { await tx.RollbackAsync(ct); } catch (Exception rbex) { Console.Error.WriteLine($"[PurchaseService] rollback failed: {rbex.Message}"); }
            throw;
        }

        await _audit.LogAsync("update", "purchase_order", poId,
            afterJson: System.Text.Json.JsonSerializer.Serialize(new { partner_id = request.PartnerId, item_count = request.Items.Count }), ct: ct);
    }

    public async Task UpdatePurchaseReceiptAsync(
        string receiptId, UpdateReceiptRequest request, string tenantId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.PartnerId)) throw new InvalidOperationException("공급처는 필수입니다.");
        if (request.Items.Count == 0) throw new InvalidOperationException("매입 품목은 1건 이상이어야 합니다.");

        var (status, oldDate, poId, sourceType) = await _db.QueryFirstOrDefaultAsync<(string? Status, DateTime ReceiptDate, string? PoId, string? SourceType)>(new CommandDefinition(
            "SELECT status AS Status, receipt_date AS ReceiptDate, po_id AS PoId, source_type AS SourceType FROM purchase_receipts WHERE receipt_id=@Id AND tenant_id=@Tid",
            new { Id = receiptId, Tid = tenantId }, cancellationToken: ct));
        if (status is null) throw new InvalidOperationException("매입명세서를 찾을 수 없습니다.");
        await MigratedDocumentLock.EnsureReceiptEditableAsync(_db, receiptId, tenantId, ct);
        if (!string.Equals(status, "draft", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"「{PurchaseStatusLabels.Receipt(status)}」 상태의 매입명세서는 고칠 수 없습니다. 임시저장 상태에서만 고칠 수 있습니다.");
        }

        await ItemTenantGuard.EnsureItemsNotDeletedAsync(_db, tenantId, request.Items.Select(x => x.ItemId), null, ct);
        await PartnerTenantGuard.EnsurePartnersNotDeletedAsync(_db, tenantId, [request.PartnerId], null, ct);   // 20261231
        await WarehouseTenantGuard.EnsureOpenForSaveAsync(_db, tenantId, request.Items.Select(x => x.WarehouseId), ct);   // 20261231

        // 결함 60 — 마감한 달의 전표는 고칠 수 없고, 마감한 달로 옮길 수도 없다.
        var newDate = request.ReceiptDate == default ? oldDate : request.ReceiptDate.Date;
        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tenantId, oldDate, ct);
        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tenantId, newDate, ct);

        await FillEmptyWarehousesAsync(tenantId, request.Items, ct);

        // 결함 49 — 화면이 보낸 세금을 품목의 세금 구분에 맞춘다.
        foreach (var x in request.Items) x.SupplyAmount = LineTax.WonSupply(x.SupplyAmount);   // 20261230 D9 2번 — 공급가도 줄마다 원 단위
        var vats = await LineTaxNormalizer.NormalizeVatAsync(
            _db, null, tenantId, request.Items.Select(x => new LineTaxInput(x.ItemId, x.SupplyAmount, x.VatAmount)).ToList(), ct);

        using var tx = await _unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var conn = _unitOfWork.GetDbConnection();
            var dbTx = tx.DbTransaction;

            // DC-786 — 발주에서 넘어온 전표는 공급처를 못 바꾼다. 발주 머리를 먼저 잠근다(확정과 같은 차례).
            var direct = sourceType == AutoSourceDoc.Direct;
            var source = await SourceLineGuard.Purchase.LockHeadAsync(conn, dbTx, tenantId, poId, ct);
            if (source is not null && !direct) SourceLineGuard.Purchase.EnsurePartnerKept(source, request.PartnerId);

            // purchase_receipts 에는 updated_at · updated_by 칸이 없다(출하 DDL).
            var headers = await conn.ExecuteAsync(new CommandDefinition(
                """
                UPDATE purchase_receipts
                   SET partner_id=@PartnerId, receipt_date=@NewDate, memo=@Memo, total_amount=@Total, vat_amount=@Vat
                 WHERE receipt_id=@Id AND tenant_id=@Tid AND status='draft'
                """,
                new
                {
                    Id = receiptId, Tid = tenantId, request.PartnerId, NewDate = newDate, request.Memo,
                    Total = request.Items.Sum(x => x.SupplyAmount), Vat = vats.Sum()
                }, transaction: dbTx, cancellationToken: ct));
            if (headers != 1) throw new InvalidOperationException(DraftTakenMessage);
            await EnsureSameOrderAsync(conn, dbTx, tenantId, receiptId, poId, ct);

            // DC-786 — 발주서 없이 저장된 옛 초안이면 여기서 만들어 잇는다.
            if (direct && source is null)
            {
                poId = AutoSourceDoc.KeyOf(null);
                await AutoSourceDoc.CreateOrderAsync(conn, dbTx, poId, tenantId, request.PartnerId, newDate, _currentTenant.UserId, ct);
                await conn.ExecuteAsync(new CommandDefinition(
                    "UPDATE purchase_receipts SET po_id=@PoId WHERE receipt_id=@Id AND tenant_id=@Tid",
                    new { PoId = poId, Id = receiptId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));
            }

            // 20270101 — 이 전표의 발주 것이 아니거나 상품이 다른 이음은 비어 있는 것으로 읽는다. 그런 초안은 열어서 저장하면 풀린다.
            var oldLines = (await conn.QueryAsync<(string LineId, string ItemId, string? PoItemId)>(new CommandDefinition(
                $"""
                SELECT d.receipt_item_id AS LineId, COALESCE(d.item_id, '') AS ItemId, {SourceLineGuard.Purchase.KeptLink} AS PoItemId
                  FROM purchase_receipt_items d WHERE d.receipt_id=@Id AND d.tenant_id=@Tid
                """,
                new { Id = receiptId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct)))
                .Select(x => new DocumentLineLink.OldLine(x.LineId, x.ItemId, x.PoItemId)).ToList();
            var links = DocumentLineLink.Resolve(
                oldLines, request.Items.Select(x => new DocumentLineLink.NewLine(x.ReceiptItemId, x.ItemId)).ToList());

            await EnsureWithinOrderRemainingAsync(conn, dbTx, tenantId,
                links.Zip(request.Items, (link, item) => (link.SourceLineId, item.Qty)), ct);

            await conn.ExecuteAsync(new CommandDefinition(
                "DELETE FROM purchase_receipt_items WHERE receipt_id=@Id AND tenant_id=@Tid",
                new { Id = receiptId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));

            for (var i = 0; i < request.Items.Count; i++)
            {
                var item = request.Items[i];
                await conn.ExecuteAsync(new CommandDefinition(
                    """
                    INSERT INTO purchase_receipt_items (receipt_item_id, receipt_id, tenant_id, po_item_id, item_id, warehouse_id,
                      qty, unit_price, supply_amount, vat_amount)
                    VALUES (@LineId, @Id, @Tid, @PoItemId, @ItemId, @WarehouseId, @Qty, @UnitPrice, @SupplyAmount, @Vat)
                    """,
                    new
                    {
                        LineId = links[i].LineId ?? Guid.NewGuid().ToString(), Id = receiptId, Tid = tenantId,
                        PoItemId = links[i].SourceLineId, item.ItemId, item.WarehouseId, item.Qty, item.UnitPrice,
                        item.SupplyAmount, Vat = vats[i]
                    }, transaction: dbTx, cancellationToken: ct));
            }

            if (direct) await AutoSourceDoc.SyncAsync(conn, dbTx, tenantId, purchase: true, receiptId, poId!, confirmed: false, ct);

            await tx.CommitAsync(ct);
        }
        catch (Exception)
        {
            try { await tx.RollbackAsync(ct); } catch (Exception rbex) { Console.Error.WriteLine($"[PurchaseService] rollback failed: {rbex.Message}"); }
            throw;
        }

        await _audit.LogAsync("update", "purchase_receipt", receiptId,
            afterJson: System.Text.Json.JsonSerializer.Serialize(new { partner_id = request.PartnerId, item_count = request.Items.Count }), ct: ct);
    }

    /// <summary>초안을 처리하려는데 그 사이 다른 사람이 먼저 처리했을 때의 글. 매입 · 판매의 고쳐 저장 · 확정 · 삭제가 같이 쓴다.</summary>
    internal const string DraftTakenMessage = "그 사이 다른 사람이 처리한 전표입니다. 목록에서 다시 열어 주세요.";

    /// <summary>상품 번호가 빈 줄이 든 전표를 확정하려 할 때의 글(20270101). 매입 · 판매가 같이 쓴다.</summary>
    internal const string BlankItemMessage = "상품을 고르지 않은 줄이 있습니다. 상품을 골라 저장한 뒤 확정해 주세요.";

    /// <summary>확정한 매입을 지우려 할 때의 글(20261230 결함 45). 매입에는 확정을 되돌리는 단추가 없다.</summary>
    private const string ReceiptBookedMessage = "이미 확정된 매입입니다. 지우지 말고 [반품전환]으로 되돌리세요.";

    /// <summary>확정한 매입반품을 지우려 할 때 뒤에 붙는 안내. 단추 이름은 반품 처리 화면의 것과 같아야 한다.</summary>
    private const string ReturnBookedHint = "지우지 말고 [반품취소]로 되돌리세요.";

    /// <summary>매입 머리를 잠근 뒤, 거래 앞에서 읽은 발주 번호와 같은지 본다. 그 사이 발주가 이어졌으면 멈춘다 — 늘 「발주 → 매입」 차례로만 잠가 서로 기다리지 않게 한다(DC-786).</summary>
    private static async Task EnsureSameOrderAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, string receiptId, string? poId, CancellationToken ct)
    {
        var now = await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT po_id FROM purchase_receipts WHERE receipt_id=@Id AND tenant_id=@Tid FOR UPDATE",
            new { Id = receiptId, Tid = tenantId }, transaction: tx, cancellationToken: ct));
        if (!SourceLineGuard.SameId(now, poId)) throw new InvalidOperationException(DraftTakenMessage);
    }

    /// <summary>발주에서 넘어온 줄이 발주에 남은 수량을 넘으면 거절한다. 확정이 「넘게 받기」를 허용하면 여기서도 허용한다.</summary>
    private static async Task EnsureWithinOrderRemainingAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, IEnumerable<(string? PoItemId, decimal Qty)> lines, CancellationToken ct)
    {
        var wanted = lines.Where(x => !string.IsNullOrWhiteSpace(x.PoItemId))
            .GroupBy(x => x.PoItemId!).ToDictionary(g => g.Key, g => g.Sum(x => x.Qty));
        if (wanted.Count == 0) return;

        var allow = await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
            """
            SELECT setting_value FROM workflow_settings
             WHERE tenant_id=@Tid AND setting_key='purchase.over_receipt_allow' AND is_active=1 LIMIT 1
            """,
            new { Tid = tenantId }, transaction: tx, cancellationToken: ct));
        if (allow == "true") return;

        var orderLines = (await conn.QueryAsync<(string PoItemId, string ItemName, string PoId)>(new CommandDefinition(
            """
            SELECT poi.po_item_id AS PoItemId, COALESCE(i.item_name, '품목') AS ItemName, poi.po_id AS PoId
              FROM purchase_order_items poi
              LEFT JOIN items i ON i.item_id = poi.item_id AND i.tenant_id = poi.tenant_id
             WHERE poi.tenant_id=@Tid AND poi.po_item_id IN @Ids
            """,
            new { Tid = tenantId, Ids = wanted.Keys.ToArray() }, transaction: tx, cancellationToken: ct))).ToList();
        var remainings = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var poId in orderLines.Select(x => x.PoId).Distinct())
        {
            foreach (var (id, qty) in await OrderRemaining.OfAsync(OrderRemaining.Purchase, conn, tx, tenantId, poId, ct)) remainings[id] = qty;
        }

        foreach (var line in orderLines)
        {
            var remaining = remainings.GetValueOrDefault(line.PoItemId);
            if (wanted[line.PoItemId] > remaining)
            {
                throw new InvalidOperationException(
                    $"「{line.ItemName}」은(는) 발주에 남은 수량이 {remaining:#,0.###}개입니다. {wanted[line.PoItemId]:#,0.###}개로 고칠 수 없습니다.");
            }
        }
    }

    /// <summary>창고가 빈 매입 줄을 채운다 — 품목 기본창고, 없으면 회사 기본창고. 저장과 고쳐 저장이 함께 쓴다.</summary>
    private async Task FillEmptyWarehousesAsync(string tenantId, IEnumerable<CreateReceiptItemRequest> lines, CancellationToken ct)
    {
        var emptyWhLines = lines.Where(x => string.IsNullOrWhiteSpace(x.WarehouseId)).ToList();
        if (emptyWhLines.Count > 0)
        {
            // 봉합 (2026-08-21, 20260821작1 W6, 사장님 결재 A안): 품목 기본창고를 먼저 본다.
            //   종전엔 곧바로 테넌트 폴백으로 갔고, 상품마스터의 '기본 창고' 는 저장조차 되지 않아
            //   설정해도 발주·매입이 그대로였다("설정하면 발주,매입이 안되는거 같은데" — 사장님).
            //   테넌트 폴백은 지우지 않고 그 앞에 한 단계만 얹는다 (§#1).
            var itemDefaults = await LoadItemDefaultWarehousesAsync(
                tenantId, emptyWhLines.Select(x => x.ItemId), ct).ConfigureAwait(false);

            string? tenantDefaultWh = null;
            foreach (var line in emptyWhLines)
            {
                if (itemDefaults.TryGetValue(line.ItemId, out var itemWh) && !string.IsNullOrEmpty(itemWh))
                {
                    line.WarehouseId = itemWh;
                    continue;
                }
                // 품목 기본창고가 없을 때만 테넌트 폴백 — 조회는 1회만 (§#16 정신)
                tenantDefaultWh ??= await ResolveTenantDefaultWarehouseAsync(tenantId, ct)
                    .ConfigureAwait(false);
                if (string.IsNullOrEmpty(tenantDefaultWh))
                {
                    throw new InvalidOperationException("등록된 창고가 없습니다.");
                }
                line.WarehouseId = tenantDefaultWh;
            }
        }
    }

    public async Task ConfirmReceiptAsync(string receiptId, ConfirmReceiptRequest request, CancellationToken ct = default)
    {
        var receiptRepo = _unitOfWork.Repository<PurchaseReceipt>();
        var receiptItemRepo = _unitOfWork.Repository<PurchaseReceiptItem>();
        var workflowRepo = _unitOfWork.Repository<WorkflowSetting>();
        var ledgerRepo = _unitOfWork.Repository<StockLedger>();

        // FindAsync 는 추적하지 않는다 — EF 가 들고 있던 옛 값이 아니라 지금 DB 값이 온다.
        var draft = (await receiptRepo.FindAsync(x => x.Id == receiptId)).FirstOrDefault()
            ?? throw new InvalidOperationException("입고 전표를 찾을 수 없습니다.");

        if (draft.Status != PurchaseReceiptStatus.Draft)
        {
            throw new InvalidOperationException("확정 전인 전표만 확정할 수 있습니다.");
        }

        // ── 단일 트랜잭션 (EF + Dapper 공유 · ISharedTransaction) ──
        // SalesService.ConfirmDelivery와 동일 패턴. 중간 실패 시 전체 롤백.
        // 20261229 검증 권고 — 검사와 셈도 모두 이 거래 안에서 한다. 아래 검사에서 걸리면 커밋 없이 닫혀 전부 되돌아가고 초안으로 남는다.
        using var tx = await _unitOfWork.BeginTransactionAsync(ct);
        var conn = _unitOfWork.GetDbConnection();
        var dbTx = tx.DbTransaction;

        // 0) 잠그는 차례는 「발주 머리 → 매입 머리 → 발주 줄 → 창고 재고」다(판매 확정과 같은 꼴).
        //    같은 발주의 확정은 한 번에 하나씩만 돈다. 잠그는 읽기만 하므로 거래의 「읽은 때」를 앞당기지 않는다.
        if (!string.IsNullOrWhiteSpace(draft.PoId))
        {
            await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
                "SELECT po_id FROM purchase_orders WHERE po_id=@PoId AND tenant_id=@Tid FOR UPDATE",
                new { draft.PoId, Tid = _currentTenant.TenantId }, transaction: dbTx, cancellationToken: ct));
        }

        //    상태를 먼저 「임시저장 → 확정」으로 바꿔 이 확정을 차지한다. 거의 동시에 온 확정 · 고쳐 저장 · 삭제는 여기서 한 줄로 선다.
        //    purchase_receipts 에는 updated_at 칸이 없다(출하 DDL).
        var claimed = await conn.ExecuteAsync(new CommandDefinition(
            "UPDATE purchase_receipts SET status='confirmed' WHERE receipt_id=@Id AND tenant_id=@Tid AND status='draft'",
            new { Id = receiptId, Tid = _currentTenant.TenantId }, transaction: dbTx, cancellationToken: ct));
        if (claimed == 0) throw new InvalidOperationException(DraftTakenMessage);
        await EnsureSameOrderAsync(conn, dbTx, _currentTenant.TenantId!, receiptId, draft.PoId, ct);

        //    머리와 줄은 차지한 뒤에 다시 읽는다. 그 사이 고쳐 저장됐으면 새 값이 온다.
        var receipt = (await receiptRepo.FindAsync(x => x.Id == receiptId)).First();
        // 20270101 — 상품 번호가 빈 줄은 임자 없는 재고가 되므로 멈춘다. 줄을 읽어 오는 틀은 빈 값(NULL)을 못 읽어 여기서 먼저 센다.
        if (await conn.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM purchase_receipt_items WHERE receipt_id=@Id AND tenant_id=@Tid AND TRIM(COALESCE(item_id, '')) = ''",
                new { Id = receiptId, Tid = receipt.TenantId }, transaction: dbTx, cancellationToken: ct)) > 0)
            throw new InvalidOperationException(BlankItemMessage);

        // 20261229 결함 49 — 고치기 전에 저장된 초안의 세금을 0원 검사와 분개 앞에서 바로잡는다.
        receipt.VatAmount = await DraftLineTax.FixAsync(conn, dbTx, receipt.TenantId, DraftLineTax.Receipt, receiptId, ct) ?? receipt.VatAmount;

        // 합계 0원 매입은 확정 금지 — journal_lines 의 CHECK 제약
        // (debit>0 AND credit=0) OR (debit=0 AND credit>0) 위반 및 워크플로우 오염 방지(§20).
        if (receipt.TotalAmount + receipt.VatAmount <= 0m)
        {
            throw new InvalidOperationException("합계가 0원인 매입은 확정할 수 없습니다. 품목·수량·단가를 확인해주세요.");
        }

        // 월마감 체크 — 마감된 월의 전표 확정 차단
        await ApprovalTriggerHelper.EnsureNotClosedAsync(conn, dbTx, receipt.TenantId, receipt.ReceiptDate, ct);

        var receiptItems = await receiptItemRepo.FindAsync(x => x.ReceiptId == receiptId);
        // 20270101 — 저장과 겹쳐 지워진 상품 · 업체면 여기서 멈춘다. 「중지」는 막지 않는다. 되돌리는 문(반품)에는 넣지 않는다.
        await ItemTenantGuard.EnsureItemsNotDeletedAsync(conn, receipt.TenantId, receiptItems.Select(x => x.ItemId), dbTx, ct);
        await PartnerTenantGuard.EnsurePartnersNotDeletedAsync(conn, receipt.TenantId, [receipt.PartnerId], dbTx, ct);
        await SourceLineGuard.Purchase.EnsureForConfirmAsync(conn, dbTx, receipt.TenantId, receiptId, ct);   // 20270101 — 발주 번호가 비어 있어도 본다
        // 20261231 — 그 사이 지워진 창고면 멈춘다. 지우는 중이면 끝나기를 기다렸다가 본다. 잠그는 차례는 「전표 머리 → 창고 → 재고」다.
        await WarehouseTenantGuard.EnsureOpenForConfirmAsync(conn, dbTx, receipt.TenantId, receiptItems.Select(x => x.WarehouseId), ct);

        // DC-786 — 발주서 없이 저장된 옛 초안은 발주 번호가 비어 있다. 전과 같이 확정한다.
        var direct = string.IsNullOrWhiteSpace(receipt.PoId) || receipt.SourceType == AutoSourceDoc.Direct;
        if (direct && !string.IsNullOrWhiteSpace(receipt.PoId))
        {
            await AutoSourceDoc.SyncAsync(conn, dbTx, receipt.TenantId, purchase: true, receiptId, receipt.PoId, confirmed: true, ct);
        }
        else if (!direct)
        {
            var overReceiptSetting = await workflowRepo.FindAsync(x =>
                x.SettingKey == "purchase.over_receipt_allow" && x.IsActive);
            var overReceiptAllow = overReceiptSetting.FirstOrDefault()?.SettingValue == "true";

            await AddOrderReceivedQtyAsync(conn, dbTx, receipt.TenantId, receiptItems, overReceiptAllow, ct);
        }

        // stock_ledger UNIQUE 키 (tenant, source_type, source_id, item_id, move_type, warehouse_id — 창고는 DB-117 에서 더해짐).
        //   같은 품목이 여러 줄이면 라인별로 적을 수 없으므로 「상품 + 창고」로 합산해 창고마다 한 줄 적는다(판매와 같다).
        //   20261231 — 종전엔 상품별 한 줄을 첫 줄의 창고로 몰아 적어, 창고마다 늘리는 item_stock 과 창고별 숫자가 어긋났다.
        var receiptSourceType = direct ? "direct_purchase" : "purchase_receipt";
        var ledgers = new List<StockLedger>();
        foreach (var grp in receiptItems.GroupBy(x => (x.ItemId, x.WarehouseId)))
        {
            var first = grp.First();
            var qtySum = grp.Sum(x => x.Qty);
            var supplySum = grp.Sum(x => x.SupplyAmount);
            var ledger = new StockLedger
            {
                LedgerId = 0,
                TenantId = receipt.TenantId,
                ItemId = grp.Key.ItemId,
                WarehouseId = grp.Key.WarehouseId,
                PartnerId = receipt.PartnerId,
                LedgerDate = receipt.ReceiptDate,
                Ym = receipt.ReceiptDate.ToString("yyyy-MM"),
                MoveType = StockMoveType.In,
                SourceType = receiptSourceType,
                SourceId = receipt.ReceiptId,
                DocNo = receipt.ReceiptNo,
                QtyIn = qtySum,
                QtyOut = 0m,
                UnitCost = qtySum != 0m ? supplySum / qtySum : first.UnitPrice,
                SupplyAmount = supplySum
            };

            ledgers.Add(ledger);
        }

        try
        {
            // 1) EF 변경 저장 (stock_ledger INSERT). 전표 상태와 발주 줄은 위에서 이미 같은 거래로 적었다.
            foreach (var ledger in ledgers) await ledgerRepo.AddAsync(ledger);
            await _unitOfWork.SaveChangesAsync(ct);

            // 2) item_stock 증가 (Dapper · 동일 tx)
            // 봉합 (2026-06-22, 10차 avg_cost P2-A): 종전엔 라인별로 avg_cost = @UnitCost(=line.UnitPrice)로
            //   덮어써, 같은 품목 다단가 입고 시 마지막 라인 단가가 평균원가를 덮어씀(가중평균 아님). ledger(위)는
            //   item_id 그룹 가중평균(supplySum/qtySum)이라 불일치. 정확한 이동평균(기존재고 가중)은 과도한
            //   재설계라 범위 밖 — ledger 와 동일한 "그룹 가중평균 단가"를 써 둘의 일관성만 확보(근사).
            //   item_stock 은 (item,warehouse) 단위 행이므로 창고까지 묶어 그룹화.
            //   20261229 — 늘 같은 차례(품목 · 창고)로 잠가 두 확정이 서로를 기다리지 않게 한다.
            foreach (var grp in receiptItems.GroupBy(x => new { x.ItemId, x.WarehouseId })
                         .OrderBy(g => g.Key.ItemId, StringComparer.Ordinal).ThenBy(g => g.Key.WarehouseId, StringComparer.Ordinal))
            {
                var qtySum = grp.Sum(x => x.Qty);
                var supplySum = grp.Sum(x => x.SupplyAmount);
                var groupUnitCost = qtySum != 0m ? supplySum / qtySum : grp.First().UnitPrice;

                const string upsertStockSql = """
                    INSERT INTO item_stock (stock_id, tenant_id, item_id, warehouse_id, current_qty, avg_cost, last_updated_at)
                    VALUES (UUID(), @TenantId, @ItemId, @WarehouseId, @Qty, @UnitCost, NOW(6))
                    ON DUPLICATE KEY UPDATE
                      current_qty = current_qty + @Qty,
                      avg_cost = @UnitCost,
                      last_updated_at = NOW(6)
                    """;

                await conn.ExecuteAsync(new CommandDefinition(
                    upsertStockSql,
                    new
                    {
                        TenantId = receipt.TenantId,
                        ItemId = grp.Key.ItemId,
                        WarehouseId = grp.Key.WarehouseId,
                        Qty = qtySum,
                        UnitCost = groupUnitCost
                    },
                    transaction: dbTx,
                    cancellationToken: ct));
            }

            // 3) monthly_summary 매입 갱신 — 멱등 가드 (작4 P0-4, 동일 tx)
            await MonthlySummaryGuard.TryApplyAsync(
                conn, dbTx,
                tenantId: receipt.TenantId,
                date: receipt.ReceiptDate,
                sourceType: "purchase_receipt_confirmed",
                sourceId: receipt.ReceiptId,
                field: MonthlySummaryGuard.SummaryField.TotalPurchase,
                amount: receipt.TotalAmount,
                ct: ct);

            // 4-A) PO 헤더 status 동기화 — receipt.PoId 가 있을 때만.
            // 모든 라인 closed → 'received' / 일부만 closed → 'partial' / 그 외 'ordered'.
            // §절대원칙 #20 (워크플로우 끊김 금지): item_status 만 갱신하고 헤더가 'draft' 로 남으면
            // 발주서 목록에서 매입전환 버튼 재노출 → 미입고 0 → 400. 헤더까지 함께 옮긴다.
            // EF enum 매핑은 'closed'/'confirmed' 를 쓰지만 DB enum 은 'received'/'ordered' 라 직 SQL 사용.
            if (!string.IsNullOrWhiteSpace(receipt.PoId))
            {
                // 20261230 — 남은 수량은 전환과 같은 셈(OrderRemaining)을 쓴다. 발주 줄과 안 이어진 같은 품목까지 다 받았으면 입고완료다.
                var orderStatus = await conn.ExecuteScalarAsync<string>(new CommandDefinition(
                    $"""
                    SELECT CASE WHEN SUM(poi.item_status = 'closed' OR r.po_item_id IS NULL) = COUNT(*) THEN 'received'
                                WHEN SUM(poi.item_status IN ('closed', 'partial') OR r.po_item_id IS NULL OR r.left_qty < poi.ordered_qty) > 0 THEN 'partial'
                                ELSE 'ordered' END
                      FROM purchase_order_items poi
                      LEFT JOIN ({OrderRemaining.Purchase}) r ON r.po_item_id = poi.po_item_id
                     WHERE poi.po_id = @OrderId AND poi.tenant_id = @TenantId
                    """,
                    new { OrderId = receipt.PoId, receipt.TenantId }, transaction: dbTx, cancellationToken: ct));
                await conn.ExecuteAsync(new CommandDefinition(
                    "UPDATE purchase_orders SET status = @Status, updated_at = NOW(6) WHERE po_id = @OrderId AND tenant_id = @TenantId",
                    new { Status = orderStatus, OrderId = receipt.PoId, receipt.TenantId }, transaction: dbTx, cancellationToken: ct));
            }

            // 4-B) stock_alerts 닫기 — 이번 매입에 포함된 품목의 ordered 알림을 received로 전환
            //   결함 96 — 그냥 부족 알림(pending)은 dismissed 로 닫는다. received 는 화면이 「자동발주 → 매입까지 끝났다」로 읽는다.
            //   아직 모자라면 다음 조회 때 새 알림이 생긴다.
            // 자동사슬로 생성된 발주가 매입 확정되면 알림이 사라져야 반복 발주를 막는다(§20 워크플로우 끊김 금지).
            var confirmedItemIds = receiptItems.Select(x => x.ItemId).Distinct().ToList();
            if (confirmedItemIds.Count > 0)
            {
                var inClause = string.Join(",", confirmedItemIds.Select((_, i) => $"@ItemId{i}"));
                var alertParams = new DynamicParameters();
                alertParams.Add("TenantId", receipt.TenantId);
                for (var i = 0; i < confirmedItemIds.Count; i++)
                    alertParams.Add($"ItemId{i}", confirmedItemIds[i]);

                await conn.ExecuteAsync(new CommandDefinition(
                    $"""
                    UPDATE stock_alerts
                    SET status = CASE status WHEN 'ordered' THEN 'received' ELSE 'dismissed' END, updated_at = NOW(6)
                    WHERE tenant_id = @TenantId
                      AND item_id IN ({inClause})
                      AND status IN ('pending', 'ordered')
                    """,
                    alertParams,
                    transaction: dbTx,
                    cancellationToken: ct));
            }

            // 5) 회계 자동 기표 (차변 매입+부가세대급금 / 대변 외상매입금)
            // PurchaseReceipt 엔티티에는 EmployeeId가 없으므로 null로 전달 (추후 도메인 확장 시 실제 사원 ID 연결).
            await AutoJournalHelper.RecordPurchaseConfirmAsync(
                conn, dbTx,
                receipt.TenantId,
                receipt.ReceiptId,
                receipt.ReceiptNo,
                receipt.ReceiptDate,
                receipt.PartnerId,
                receipt.TotalAmount,
                receipt.VatAmount,
                null,
                ct);

            // 6) partner_balance 매입 가산 — 트랜잭션 내부에서 처리 (RED-1 보강)
            //    20261230 결함 56 — 저장값을 바꾸는 곳은 여기 한 곳이고 금액은 공급가 + 부가세다.
            await conn.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO partner_balance
                  (balance_id, tenant_id, partner_id,
                   total_sales, total_receipt, total_purchase, total_payment,
                   last_updated_at)
                VALUES
                  (UUID(), @TenantId, @PartnerId, 0, 0, @Amount, 0, NOW(6))
                ON DUPLICATE KEY UPDATE
                  total_purchase  = total_purchase + @Amount,
                  last_updated_at = NOW(6)
                """,
                new { TenantId = receipt.TenantId, PartnerId = receipt.PartnerId,
                      Amount = receipt.TotalAmount + receipt.VatAmount },
                transaction: dbTx, cancellationToken: ct));

            // 7) 전체 커밋
            await tx.CommitAsync(ct);

            // 감사로그
            await _audit.LogAsync("confirm", "purchase_receipt", receiptId, ct: ct);

            // 8) 이벤트 발행 (트랜잭션 밖) — 안전재고 알림 전용
            //    partner_balance.total_purchase 는 트랜잭션 내부(6단계)에서 이미 처리됨 (RED-1 보강).
            //    item_stock·monthly_summary 는 위 트랜잭션에서 이미 처리. 이벤트는 안전재고 알림만 책임.
            if (_events is not null)
            {
                try
                {
                    var evt = new PurchaseConfirmedEvent(
                        TenantId: receipt.TenantId,
                        PoId: receipt.ReceiptId,
                        PartnerId: receipt.PartnerId,
                        TotalAmount: receipt.TotalAmount + receipt.VatAmount,
                        Items: receiptItems.Select(it => new DeliveryItemEvent(
                            ItemId: it.ItemId,
                            Qty: it.Qty,
                            UnitPrice: it.UnitPrice,
                            Amount: it.Qty * it.UnitPrice)).ToList());
                    await _events.PublishAsync("purchase.confirmed", evt, ct);
                }
                catch (Exception evtEx)
                {
                    // 본 거래는 이미 커밋 완료. 이벤트 실패해도 거래는 살린다.
                    await _audit.LogAsync("event_failed", "purchase_receipt", receiptId,
                        reason: $"purchase.confirmed: {evtEx.Message}", ct: ct);
                }
            }
        }
        catch (Exception)
        {
            // 되돌린 확정의 원장이 이 작업 단위에 남아 다음 저장에 섞이지 않게 떼어 낸다.
            foreach (var ledger in ledgers) ledgerRepo.Detach(ledger);
            try { await tx.RollbackAsync(ct); } catch (Exception rbex) { Console.Error.WriteLine($"[PurchaseService] rollback failed: {rbex.Message}"); }
            throw;
        }

        // 결재 트리거 (커밋 이후 실행) — 실패해도 매입 확정 원장은 유효
        try
        {
            await ApprovalTriggerHelper.TryCreateApprovalAsync(_db,
                "receipt", receipt.ReceiptId, receipt.ReceiptNo,
                $"매입명세서 확정: {receipt.ReceiptNo}",
                receipt.TotalAmount + receipt.VatAmount,
                receipt.TenantId, "system", "확정자", ct, _notifier);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning($"[ApprovalTrigger] 매입명세서 {receipt.ReceiptNo} 결재 트리거 실패: {ex.Message}");
        }
    }

    /// <summary>확정한 매입의 수량을 발주 들어온 수량에 더하고 줄 상태를 정한다(20261229 검증 권고).</summary>
    /// <remarks>읽은 값에 더해 통째로 적지 않고 「지금 값 + 이번 수량」으로 더한다. 넘게 받기를 막는 검사도 같은 문장이 한다.</remarks>
    private static async Task AddOrderReceivedQtyAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, IEnumerable<PurchaseReceiptItem> lines, bool overAllow, CancellationToken ct)
    {
        var groups = lines.Where(x => !string.IsNullOrWhiteSpace(x.PoItemId))
            .GroupBy(x => x.PoItemId!).OrderBy(g => g.Key, StringComparer.Ordinal);
        foreach (var group in groups)
        {
            var arg = new { PoItemId = group.Key, Tid = tenantId, Qty = group.Sum(x => x.Qty), OverAllow = overAllow };
            // 한 표짜리 UPDATE 는 SET 을 왼쪽부터 셈한다 — item_status 는 이미 늘어난 received_qty 로 정해진다.
            var added = await conn.ExecuteAsync(new CommandDefinition(
                """
                UPDATE purchase_order_items
                   SET received_qty = received_qty + @Qty,
                       item_status = CASE WHEN received_qty <= 0 THEN 'pending'
                                          WHEN received_qty < ordered_qty THEN 'partial'
                                          ELSE 'closed' END
                 WHERE po_item_id=@PoItemId AND tenant_id=@Tid
                   AND (@OverAllow = 1 OR received_qty + @Qty <= ordered_qty)
                """,
                arg, transaction: tx, cancellationToken: ct));
            if (added > 0 || overAllow) continue;   // 넘게 받기를 켜면 이어진 발주 줄이 없어도 지나간다(전과 같음).

            var exists = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM purchase_order_items WHERE po_item_id=@PoItemId AND tenant_id=@Tid",
                arg, transaction: tx, cancellationToken: ct)) > 0;
            throw new InvalidOperationException(exists
                ? "발주 잔량을 초과하여 입고할 수 없습니다."
                : "매칭된 발주 라인을 찾을 수 없습니다.");
        }
    }

    public async Task<List<PurchaseOrderListDto>> GetOrdersAsync(
        string tenantId,
        DateTime? from = null,
        DateTime? to = null,
        string? status = null,
        CancellationToken ct = default)
    {
        const string sql = """
                           SELECT
                               po.po_id AS PoId,
                               po.po_no AS PoNo,
                               po.po_date AS PoDate,
                               po.partner_id AS PartnerId,
                               p.partner_name AS PartnerName,
                               (po.total_amount + po.vat_amount) AS TotalAmount,
                               po.vat_amount AS VatAmount,
                               po.total_amount AS SupplyAmount,
                               po.status AS Status,
                               po.memo AS Memo,
                               ec.emp_name AS CreatedByName
                           FROM purchase_orders po
                           LEFT JOIN employees ec
                               ON ec.user_id = po.created_by
                                  AND ec.tenant_id = po.tenant_id
                           LEFT JOIN partners p
                               ON p.partner_id = po.partner_id
                                  AND p.tenant_id = po.tenant_id
                           -- 변경 (2026-08-25, 20260825작1 W2-0-B, 사장님 결재):
                           --   종전 `AND po.is_auto = 0` 을 제거했다.
                           --   사장님 원문: "발주서가 자동생성되도록 하는건, 발주서 자동생성이
                           --   워크플로우 흐름의 정합성에 가장 잘 맞을것 같은데?"
                           --
                           --   🔴 그 줄은 5/4 커밋 e09ff8bb 에서 개발팀이 자체 판단으로 넣었고
                           --      ("자동발주 목록 노출 차단") 사장님 결재 문서가 없다(전수 검색).
                           --      결과: 판매 자동발주서가 아무도 모르게 쌓였다. 매입전환을 안 하니
                           --      재고가 안 늘고, 그래서 또 자동발주가 나갔다.
                           --   🟢 목록에 뜨면 발주(3단계) → 매입전환 → 매입확정 → 재고 라는
                           --      6단계 흐름(#8)을 그대로 탄다. 매입전환 버튼은 이미 있다.
                           --   🟢 자동/수동 구분은 비고 앞머리의 「자동발주서」 로 한다.
                           WHERE po.tenant_id = @TenantId
                             AND po.is_deleted = 0
                             AND (@From IS NULL OR po.po_date >= @From)
                             AND (@To IS NULL OR po.po_date <= @To)
                             AND (@Status IS NULL OR po.status = @Status)
                           ORDER BY po.po_date DESC,
                                    po.po_no DESC
                           LIMIT 200
                           """;

        var rows = await _db.QueryAsync<PurchaseOrderListDto>(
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

    public async Task<List<PurchaseReceiptListDto>> GetReceiptsAsync(
        string tenantId,
        DateTime? from = null,
        DateTime? to = null,
        string? status = null,
        CancellationToken ct = default,
        bool includeReturns = false,
        string? partnerId = null)
    {
        const string sql = """
                           SELECT
                               pr.receipt_id AS ReceiptId,
                               pr.receipt_no AS ReceiptNo,
                               pr.receipt_date AS ReceiptDate,
                               pr.partner_id AS PartnerId,
                               p.partner_name AS PartnerName,
                               (pr.total_amount + pr.vat_amount) AS TotalAmount,
                               pr.vat_amount AS VatAmount,
                               pr.total_amount AS SupplyAmount,
                               pr.status AS Status,
                               pr.memo AS Memo,
                               -- 🔴 20260826작5 — 사장님 지시: "매입명세서 목록에 반품처리된 전표는
                               --   상태처리를 「반품」이라고 표기할것. 전표에 전부 매입확정이라고만 나옴"
                               --
                               --   반품확정은 purchase_receipts 를 **한 줄도 UPDATE 하지 않는다**
                               --   (반품 전후가 바이트 동일 — 20260825작16 에서 예고된 자리).
                               --   그래서 저장된 값이 없다. purchase_returns 를 **되짚어** 채운다.
                               --
                               -- ⚠️ JOIN 이 아니라 상관 서브쿼리다. JOIN 하면 반품서가 둘 이상일 때
                               --   매입명세서 행이 **늘어난다**(목록에 같은 전표가 두 번 뜬다).
                               --   지금은 중복가드(작18 W5-2)가 살아있는 반품을 하나로 막지만,
                               --   그 가드가 바뀌어도 목록이 깨지지 않게 여기서부터 막는다.
                               --
                               -- ⚠️ 취소·삭제분은 뺀다 — 되돌린 반품을 「반품」으로 계속 보이면
                               --   담당자가 이미 취소한 건을 살아있는 것으로 오인한다.
                               --   confirmed 가 있으면 confirmed 를 우선한다(MIN: 'confirmed' < 'draft').
                               (SELECT MIN(r.status)
                                  FROM purchase_returns r
                                 WHERE r.receipt_id = pr.receipt_id
                                   AND r.tenant_id  = pr.tenant_id
                                   AND r.is_deleted = 0
                                   AND r.status <> 'canceled') AS ReturnStatus,
                               -- 🔴 20260827작3 (사장님 실측 반려) — 「어느 반품전표로 나갔는가」.
                               --   종전엔 「반품」 글자만 보여줘서, 담당자가 반품목록에서 눈으로
                               --   찾아 맞춰야 했다. 그게 정합성이 안 맞아 보이던 자리다.
                               --   ⚠️ 부분반품을 나눠서 하면 반품전표가 둘 이상이다 ⇒ 전부 보여준다.
                               --     하나만 보여주면 나머지가 숨는다(상관 서브쿼리라 행은 안 늘어난다).
                               --
                               -- 🔴🔴 20260827작6 (사장님 지시) — **취소분도 보여준다.**
                               --   사장님: *"매입과 반품, 반품과 매입, 매입과 발주 전표번호를
                               --   대조해 볼 수 있도록 한거고"*
                               --   ⇒ 이 칸은 표기가 아니라 **대조 도구**다.
                               --
                               --   종전엔 `status <> 'canceled'` 로 취소분을 **숨겼다.**
                               --   "되돌린 반품을 살아있는 것처럼 보이면 안 된다" 는 이유였는데,
                               --   **대조 도구에서 데이터를 빼면 도구가 죽는다.**
                               --   반품서를 만들었다 취소하면 매입목록에서 흔적이 통째로 사라져
                               --   *"반품했는데 왜 안 뜨지"* 가 된다 — 그게 반려 원인이었다.
                               --
                               --   ⇒ 전부 보여주되 **취소분은 「(취소)」 를 붙여** 구분한다.
                               --     숨기지 않으면서 오인도 막는다.
                               (SELECT GROUP_CONCAT(
                                          CASE WHEN r2.status = 'canceled'
                                               THEN CONCAT(r2.return_no, '(취소)')
                                               ELSE r2.return_no END
                                          ORDER BY r2.return_date, r2.return_no
                                          SEPARATOR ', ')
                                  FROM purchase_returns r2
                                 WHERE r2.receipt_id = pr.receipt_id
                                   AND r2.tenant_id  = pr.tenant_id
                                   AND r2.is_deleted = 0) AS ReturnNos,
                               ec.emp_name AS CreatedByName
                           FROM purchase_receipts pr
                           LEFT JOIN employees ec
                               ON ec.user_id = pr.created_by
                                  AND ec.tenant_id = pr.tenant_id
                           LEFT JOIN partners p
                               ON p.partner_id = pr.partner_id
                                  AND p.tenant_id = pr.tenant_id
                           WHERE pr.tenant_id = @TenantId
                             AND pr.status <> 'cancelled'
                             -- 🔴 20260827작1 §8-B (사장님 결재) — 「반품포함」 조회.
                             --   @IncludeReturns = 0 이면 종전과 **완전히 같다**(매입일로만 자른다).
                             --   1 이면 매입일이 창 밖이어도 **그 기간에 반품이 일어난 매입**을 함께 준다.
                             --
                             --   왜 필요한가: 매입목록은 매입일, 반품목록은 반품일로 창을 자른다.
                             --   7월 매입을 8월에 반품하면 매입 행이 창 밖이라 「반품」 표기가
                             --   나타날 자리가 없다 — 두 화면 숫자가 어긋나 보이는 원인이다.
                             --
                             --   ⚠️ 문자열로 SQL 을 조립하지 않는다. 파라미터 하나로 분기해
                             --     20260826작2 의 `0AND` 재발 여지를 아예 만들지 않는다.
                             AND (
                                   (
                                     (@From IS NULL OR pr.receipt_date >= @From)
                                     AND (@To IS NULL OR pr.receipt_date <= @To)
                                   )
                                   OR (
                                     @IncludeReturns = 1
                                     AND EXISTS (
                                       SELECT 1 FROM purchase_returns r2
                                        WHERE r2.receipt_id = pr.receipt_id
                                          AND r2.tenant_id  = pr.tenant_id
                                          AND r2.is_deleted = 0
                                          AND r2.status <> 'canceled'
                                          AND (@From IS NULL OR r2.return_date >= @From)
                                          AND (@To IS NULL OR r2.return_date <= @To)
                                     )
                                   )
                                 )
                             AND (@Status IS NULL OR pr.status = @Status)
                             -- 20270101 — 업체 거르기. 위 「반품포함」의 OR 괄호 밖이라, 켜도 다른 업체는 안 섞인다.
                             AND (@PartnerId IS NULL OR pr.partner_id = @PartnerId)
                           ORDER BY pr.receipt_date DESC,
                                    pr.receipt_no DESC
                           LIMIT 200
                           """;

        var rows = await _db.QueryAsync<PurchaseReceiptListDto>(
            new CommandDefinition(
                sql,
                new
                {
                    TenantId = tenantId,
                    From = from?.Date,
                    To = to?.Date,
                    Status = string.IsNullOrWhiteSpace(status) ? null : status,
                    IncludeReturns = includeReturns ? 1 : 0,
                    PartnerId = string.IsNullOrWhiteSpace(partnerId) ? null : partnerId
                },
                cancellationToken: ct));

        return rows.ToList();
    }

    public async Task<(string ReceiptId, string ReceiptNo)> ConvertOrderToReceiptAsync(
        string poId,
        string tenantId,
        CancellationToken ct = default)
    {
        var poRepo = _unitOfWork.Repository<PurchaseOrder>();
        var poItemRepo = _unitOfWork.Repository<PurchaseOrderItem>();

        // 20261230 결함 35 — 발주 머리를 먼저 잠근다. 같은 발주의 전환 · 확정(ConfirmReceiptAsync)이 한 번에 하나씩만 돌아,
        //   두 사람이 함께 눌러도 뒤에 온 쪽은 앞에서 만든 매입과 늘어난 받은 수량을 본다. 거절되면 커밋 없이 닫혀 되돌아간다.
        using var tx = await _unitOfWork.BeginTransactionAsync(ct);
        var conn = _unitOfWork.GetDbConnection();
        var dbTx = tx.DbTransaction;
        var locked = await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT po_id FROM purchase_orders WHERE po_id=@PoId AND tenant_id=@Tid AND is_deleted=0 FOR UPDATE",
            new { PoId = poId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));
        if (locked is null) throw new InvalidOperationException("발주서를 찾을 수 없습니다.");   // 앞에서 지운 발주도 여기서 멈춘다

        var po = await poRepo.GetByIdAsync(poId)
            ?? throw new InvalidOperationException("발주서를 찾을 수 없습니다.");

        if (po.TenantId != tenantId)
        {
            throw new InvalidOperationException("발주서를 찾을 수 없습니다.");
        }

        // 🔴🔴 20260827작7 W2-2 (사장님 지시 "당장 봉합") — 중복 전환 가드 정정.
        //
        //   종전: `WHERE po_id=@PoId AND status != 'Confirmed'`  ← 두 가지가 틀렸다.
        //
        //   ① **대문자 'Confirmed'** — 저장값은 소문자 `'confirmed'` 다
        //      (PurchaseReceiptConfiguration 이 ToLowerInvariant 로 쓴다).
        //      지금은 collation 이 대소문자를 무시해 우연히 동작하지만,
        //      `_bin`/`_cs` 로 바뀌는 순간 **가드가 조용히 무력화**된다.
        //
        //   ② 🔴 **방향이 틀렸다** — `!= 'confirmed'` 인 것만 세므로
        //      **이미 확정된 매입명세서가 있어도 다시 전환됐다.**
        //      즉 발주 1건으로 매입 2장을 만들 수 있었다(재고 2배 입고).
        //      남은 방어는 `receiptItems.Count == 0` 뿐인데 그건 received_qty 가
        //      제대로 올라갔을 때만 듣는다.
        //
        //   ⇒ (그때는) 취소분만 빼고 전부 세어, 살아있는 매입명세서가 하나라도 있으면 막았다.
        //
        // 20261230 결함 35 — 그 막이는 나눠 받기까지 막았다(매3 「100개 발주에 60개 먼저, 40개 나중」).
        //   확정한 매입은 received_qty 에 이미 들어 있어 아래 남은 수량 셈이 두 번 들어오는 것을 막는다.
        //   셈에 안 들어간 것은 저장만 한 매입뿐이므로 그것만 막는다(판매 ConvertOrderToDeliveryAsync 와 같은 꼴 · 중복 생성 금지 DC-215).
        var draftReceiptNo = await conn.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
            """
            SELECT receipt_no FROM purchase_receipts
             WHERE po_id = @PoId AND tenant_id = @TenantId
               AND status = 'draft'
             ORDER BY receipt_no
             LIMIT 1
            """,
            new { PoId = poId, TenantId = tenantId },
            transaction: dbTx, cancellationToken: ct));
        if (draftReceiptNo is not null)
        {
            throw new InvalidOperationException($"저장만 한 매입({draftReceiptNo})이 있습니다. 먼저 확정하거나 지우세요.");
        }

        var items = await poItemRepo.FindAsync(x => x.PoId == poId);
        // 20261230 — 고칠 때 새로 더해 발주 줄과 안 이어진 같은 품목도 받은 것으로 센다. 안 세면 그만큼 다시 전환돼 재고가 더 들어간다.
        var remaining = await OrderRemaining.OfAsync(OrderRemaining.Purchase, conn, dbTx, tenantId, poId, ct);
        var receiptItems = items
            .Where(x => remaining.GetValueOrDefault(x.PoItemId) > 0)
            .Select(x => new CreateReceiptItemRequest
            {
                PoItemId = x.PoItemId,
                ItemId = x.ItemId,
                WarehouseId = x.WarehouseId ?? string.Empty,
                Qty = remaining[x.PoItemId],
                UnitPrice = x.UnitPrice,
                SupplyAmount = LineTax.SupplyOf(remaining[x.PoItemId], x.UnitPrice),
                // 결함 49 — 과세로 셈해 넘기면 CreateReceiptAsync 가 면세 · 영세 품목을 0으로, 1원 미만을 회사의 끝전 설정대로 바로잡는다.
                VatAmount = LineTax.VatOf(LineTax.SupplyOf(remaining[x.PoItemId], x.UnitPrice), null, LineTax.Round)
            }).ToList();

        if (receiptItems.Count == 0)
        {
            // 모든 라인이 이미 입고 완료(received_qty >= ordered_qty)면, 보통은 dd89274 의
            // 자동 매입처리(autoReceive) 로 이미 끝난 PO. 사용자가 발주서 목록에서 또 누른 경우.
            var allClosed = items.Any();   // 여기 왔으면 남은 줄이 하나도 없다
            var msg = allClosed
                ? "다 받은 발주입니다. 매입명세서 목록에서 확인해 주세요."
                : "전환 가능한 미입고 품목이 없습니다.";
            throw new InvalidOperationException(msg);
        }

        // 20261231 — 발주 때 고른 창고가 그 뒤 지워졌으면 빈 것으로 보고 아래에서 채운다. 발주서는 임시저장일 때만 고칠 수 있어 막으면 풀 방법이 없다.
        //   바꾼 것은 전표 메모에 적는다. 초안이라 사람이 보고 다시 고를 수 있다.
        var closedNames = (await conn.QueryAsync<(string Id, string Name)>(new CommandDefinition(
            """
            SELECT DISTINCT w.warehouse_id, w.wh_name
              FROM purchase_order_items i
              JOIN warehouses w ON w.warehouse_id = i.warehouse_id AND w.tenant_id = i.tenant_id
             WHERE i.po_id = @PoId AND i.tenant_id = @Tid AND w.is_active = 0
            """,
            new { PoId = poId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct)))
            .ToDictionary(x => x.Id, x => x.Name, StringComparer.OrdinalIgnoreCase);
        var movedLines = receiptItems.Where(x => closedNames.ContainsKey(x.WarehouseId)).Select(x => (Line: x, OldName: closedNames[x.WarehouseId])).ToList();
        foreach (var (line, _) in movedLines) line.WarehouseId = string.Empty;

        // 창고 Id가 비어 있는 라인은 기본 창고로 채운다.
        var emptyWhItems = receiptItems.Where(x => string.IsNullOrWhiteSpace(x.WarehouseId)).ToList();
        if (emptyWhItems.Count > 0)
        {
            // 봉합 (2026-06-22, 10차 P0-4):
            //   종전 폴백 `defaultWh ?? "MAIN"` 은 실재하지 않는 문자열 "MAIN" 을 warehouse_id 로 기록해
            //   재고(item_stock)·원장(stock_ledger)이 유령 창고에 쌓이며 정합이 깨졌다.
            //   판매(SalesService)·BOM(BomService) 의 기본창고 선택 전략과 통일한다:
            //   wh_code='MAIN'(또는 'WH-MAIN') 을 우선, 그 다음 wh_code 순으로 실제 활성 창고 1행을 고른다.
            //   프로비저닝(CompanyBootstrapController)이 가입 시 'MAIN' 창고를 항상 1개 만들므로 정상 경로에선 반드시 잡힌다.
            //   그래도 정말 없으면 판매처럼 명확한 에러를 던져 유령 id 기록을 원천 차단한다(헌법 #20 정합 차단이 유령 기록보다 안전).
            // 추가 (2026-08-21, 20260821작1 W6, 사장님 결재 A안): 품목 기본창고를 먼저 본다.
            //   위 P0-4 폴백은 그대로 둔다 — 품목 기본창고가 없거나 무효일 때 받는 자리다 (§#1).
            var itemDefaults = await LoadItemDefaultWarehousesAsync(
                tenantId, emptyWhItems.Select(x => x.ItemId), ct).ConfigureAwait(false);

            string? defaultWh = null;
            foreach (var item in emptyWhItems)
            {
                if (itemDefaults.TryGetValue(item.ItemId, out var itemWh) && !string.IsNullOrEmpty(itemWh))
                {
                    item.WarehouseId = itemWh;
                    continue;
                }

                defaultWh ??= await ResolveTenantDefaultWarehouseAsync(tenantId, ct).ConfigureAwait(false);
                if (string.IsNullOrEmpty(defaultWh))
                {
                    throw new InvalidOperationException("등록된 창고가 없습니다.");
                }
                item.WarehouseId = defaultWh;
            }
        }

        var memo = $"발주 {po.PoNo} 에서 전환";
        if (movedLines.Count > 0)
        {
            var newNames = (await conn.QueryAsync<(string Id, string Name)>(new CommandDefinition(
                "SELECT warehouse_id, wh_name FROM warehouses WHERE tenant_id = @Tid AND warehouse_id IN @Ids",
                new { Tid = tenantId, Ids = movedLines.Select(x => x.Line.WarehouseId).Distinct().ToList() }, transaction: dbTx, cancellationToken: ct)))
                .ToDictionary(x => x.Id, x => x.Name, StringComparer.OrdinalIgnoreCase);
            memo += string.Concat(movedLines
                .Select(x => $" · 지워진 창고 「{x.OldName}」 대신 「{newNames.GetValueOrDefault(x.Line.WarehouseId, "기본 창고")}」로 넣음").Distinct());
            const int memoMax = 500;   // purchase_receipts.memo
            if (memo.Length > memoMax) memo = memo[..memoMax];
        }

        var request = new CreateReceiptRequest
        {
            PoId = poId,
            PartnerId = po.PartnerId,
            ReceiptDate = BusinessDate.Today,   // 20260825작18 W4 — UTC 는 한국 09시 이전에 어제가 된다
            Memo = memo,
            Items = receiptItems
        };

        var receiptId = await CreateReceiptAsync(request, ct);
        await tx.CommitAsync(ct);

        // 생성된 입고 전표의 번호를 조회한다.
        var receiptRepo = _unitOfWork.Repository<PurchaseReceipt>();
        var receipt = await receiptRepo.GetByIdAsync(receiptId);
        var receiptNo = receipt?.ReceiptNo ?? string.Empty;

        return (receiptId, receiptNo);
    }

    /// <inheritdoc />
    public async Task<List<string>> GetPurchaseReturnReasonsAsync(
        string tenantId, CancellationToken ct = default)
    {
        // 20260825작16 — 사장님 지시: 매입 반품사유도 판매쪽과 마찬가지로 자유입력이다.
        //   우리가 사유 코드를 미리 정하지 않는다. 한 번 쓴 말이 다음부터 선택지가 된다
        //   (헌법 #11 "권한은 어드민이 직접" 과 같은 축 — 기준은 고객사가 정한다).
        //   삭제분(is_deleted=1)은 뺀다. 지운 문서의 말이 목록에 남으면 안 된다.
        //
        //   ⚠️ 종전 5종 코드(defect/wrong_item/over_qty/customer_cancel/etc)로 저장된
        //     기존 전표가 있으면 그 코드값이 그대로 목록에 뜬다. 지우지 않는다 —
        //     남아 있는 전표의 값이라 없애면 그 전표의 사유가 설명 불가가 된다.
        var rows = await _db.QueryAsync<string>(new CommandDefinition(
            """
            SELECT DISTINCT return_reason
              FROM purchase_returns
             WHERE tenant_id = @Tid
               AND is_deleted = 0
               AND return_reason IS NOT NULL
               AND TRIM(return_reason) <> ''
             ORDER BY return_reason
            """,
            new { Tid = tenantId }, cancellationToken: ct));

        return rows.ToList();
    }

    public async Task<List<PurchaseReturnListDto>> GetReturnsAsync(
        string tenantId, DateTime? from = null, DateTime? to = null, CancellationToken ct = default)
    {
        if (_db.State != System.Data.ConnectionState.Open)
        {
            if (_db is System.Data.Common.DbConnection dbConn) await dbConn.OpenAsync(ct);
            else _db.Open();
        }

        var sql = """
            SELECT r.return_id AS ReturnId, r.return_no AS ReturnNo, r.return_date AS ReturnDate,
                   r.partner_id AS PartnerId, COALESCE(p.partner_name,'') AS PartnerName,
                   r.total_amount AS TotalAmount, r.vat_amount AS VatAmount,
                   r.status AS Status, r.memo AS Memo,
                   ec.emp_name AS CreatedByName,
                   -- 🔴 20260827작3 (사장님 실측 반려) — 「이 반품이 어느 매입에서 왔는가」.
                   --   receipt_id 는 진작 DB 에 있었는데 SELECT 를 안 해서 화면에 표기할 값이
                   --   아예 안 내려왔다. 담당자는 반품목록만 보고 어느 매입 건인지 알 수 없었다.
                   --   ⚠️ NULL 가능 — 매입명세서 없이 직접 작성한 반품. 화면이 「직접작성」으로 표기한다.
                   r.receipt_id AS ReceiptId,
                   pr.receipt_no AS ReceiptNo
            FROM purchase_returns r
            -- ⚠️ LEFT JOIN 이어야 한다. INNER 로 하면 직접작성 반품이 목록에서 통째로 사라진다.
            LEFT JOIN purchase_receipts pr
                   ON pr.receipt_id = r.receipt_id AND pr.tenant_id = r.tenant_id
            -- 20260825작18 (헌법 #2): partners 조인에 tenant_id 가 빠져 있었다. LEFT JOIN 이라
            --   행이 늘진 않지만, 다른 테넌트에 같은 partner_id 가 있으면 거래처명이 교차 노출된다.
            --   ReportService 4종은 진작 막고 있었는데 이 목록만 뚫려 있었다.
            LEFT JOIN partners p ON p.partner_id = r.partner_id AND p.tenant_id = r.tenant_id
            LEFT JOIN employees ec ON ec.user_id = r.created_by AND ec.tenant_id = r.tenant_id
            WHERE r.tenant_id = @Tid AND r.is_deleted = 0
              -- 🔴 20260827작1 W1 — 취소분을 뺀다.
              --   종전엔 상태 필터가 **아예 없어서** canceled 반품이 살아있는 반품과
              --   똑같은 모양으로 목록에 떴다. 이 화면은 status 를 아예 렌더하지 않아
              --   담당자가 눈으로도 구분할 수 없었다(이미 되돌린 건을 또 처리할 위험).
              --
              --   실측(hitpan_e2e, confirmed2·canceled1·draft1 · 동일 30일):
              --     반품현황(집계) status='confirmed'  → 2건 120,000
              --     반품목록(여기) 필터없음            → 4건 260,000   ← 이 자리
              --     매입목록 「반품」 status<>'canceled' → 3건 200,000
              --   같은 데이터인데 화면마다 2/4/3 건이었다. 이 줄로 목록을 매입목록과 맞춘다.
              --
              --   ⚠️ draft 는 **남긴다** — 작성중 반품은 담당자가 이어서 고쳐야 하므로
              --     목록에서 사라지면 안 된다. 현황집계(confirmed only)와는 여전히 다르며
              --     그 통일은 20260827작1 §8 사장님 결재사항이다.
              --
              --   ⚠️ 이 조건은 반드시 **raw string 안**에 둔다. 아래 conditions 처럼
              --     `sql +=` 로 이어붙이면 raw string 이 닫는 따옴표 앞 줄바꿈을 버려
              --     `0AND ...` 가 된다 — 20260826작2 의 500 이 정확히 그 자리였다.
              AND r.status <> 'canceled'
            """;
        var conditions = new List<string>();
        if (from.HasValue) conditions.Add("AND r.return_date >= @From");
        if (to.HasValue) conditions.Add("AND r.return_date <= @To");
        // 🔴 20260826작2 — 여기서 500 이 났다. 종전엔 `sql +=` 로 **바로 이어붙였다.**
        //   위 raw string 은 `... r.is_deleted = 0` 에서 끝난다(C# raw string 은 닫는 따옴표
        //   앞 줄바꿈을 버린다). 그 뒤에 "AND r.return_date >= @From" 이 공백 없이 붙어
        //     `... r.is_deleted = 0AND r.return_date >= @From`
        //   이 되어 MariaDB 가 `0AND` 를 파싱하다 죽었다.
        //   ⚠️ 날짜가 **하나라도 있을 때만** 터진다 — 날짜 0개면 conditions 가 비어
        //     이어붙일 것이 없으므로 정상적으로 200 이 나온다. 화면은 항상 최근 30일을
        //     기본으로 보내므로 **고객은 100% 500**, 그런데 날짜 없이 부르는 시험은 통과한다.
        //     그래서 빌드·단위시험·빈 DB 실측이 전부 이걸 못 봤다.
        sql += " " + string.Join(" ", conditions) + " ORDER BY r.return_date DESC, r.return_no DESC";

        var rows = await _db.QueryAsync<PurchaseReturnListDto>(new CommandDefinition(
            sql, new { Tid = tenantId, From = from, To = to }, cancellationToken: ct));
        return rows.ToList();
    }

    public async Task<(string ReturnId, string ReturnNo)> ConvertReceiptToReturnAsync(
        string receiptId, string tenantId, CancellationToken ct = default)
    {
        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tenantId, BusinessDate.Today, ct);   // 20261229 결함 60 — 반품일은 늘 오늘

        // 🔴 20260825작18 — 조회·검사·기록을 **한 커넥션 · 한 트랜잭션**에서 한다.
        //   ⚠️ 이 자리에서 한 번 틀렸다: 처음엔 조회를 _db 로, 기록을 _unitOfWork 커넥션으로 했다.
        //   그런데 IDbConnection 은 InfrastructureExtensions.cs:65 에서 `new MySqlConnection(connStr)`
        //   으로 **EF DbContext 와 별개 커넥션**으로 등록된다. 커넥션이 다르면
        //   ① 트랜잭션이 기록만 감싸고 검사는 밖에 남아 중복가드가 경합에 뚫리고
        //   ② 롤백해도 검사 시점 스냅샷과 어긋난다.
        //   같은 파일 ConfirmPurchaseReturnAsync 는 진작 conn 하나로만 일하고 있었다 — 그 패턴을 따른다.
        using var tx = await _unitOfWork.BeginTransactionAsync(ct);
        var conn = _unitOfWork.GetDbConnection();
        var dbTx = tx.DbTransaction;

        try
        {
        // 매입 정보 조회 — status 도 함께 읽는다 (20260825작18 W5).
        var receipt = await conn.QueryFirstOrDefaultAsync<dynamic>(new CommandDefinition(
            "SELECT receipt_id, receipt_no, partner_id, status FROM purchase_receipts WHERE receipt_id=@Id AND tenant_id=@Tid",
            new { Id = receiptId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct))
            ?? throw new InvalidOperationException("매입명세서를 찾을 수 없습니다.");

        // 🔴 W5-1 — 확정된 매입만 반품할 수 있다 (헌법 #6).
        //   종전엔 status 를 아예 안 읽어, 저장만 하고 확정 안 한 매입(=창고에 안 들어온 물건)도
        //   반품 전환됐다. 판매쪽은 이걸 막고 있다(SalesReturnPage.razor.cs:559 "판매확정 전 거래는
        //   반품할 수 없습니다") — 매입만 무방비였다. 받지도 않은 물건을 거래처에 반품할 수는 없다.
        var receiptStatus = ((string?)receipt.status ?? string.Empty).Trim();
        if (!string.Equals(receiptStatus, "confirmed", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("매입확정 전 명세서는 반품할 수 없습니다. 먼저 매입확정 해주세요.");
        }

        // 🔴 W5-2 — 같은 매입명세서를 두 번 반품 전환하지 않는다.
        //   종전엔 중복 가드가 전혀 없어 누를 때마다 반품서가 새로 생겼다. 전환 후 화면에
        //   아무 변화가 없었으므로(작18 본안) 담당자는 "안 됐나?" 하고 한 번 더 눌렀다 —
        //   그렇게 쌓인 반품서가 둘 다 확정되면 재고가 두 배로 빠진다.
        //   취소분(canceled)은 다시 전환할 수 있어야 하므로 살아있는 것만 센다.
        var existing = await conn.QueryFirstOrDefaultAsync<string>(new CommandDefinition(
            """
            SELECT return_no FROM purchase_returns
            WHERE receipt_id=@Id AND tenant_id=@Tid AND is_deleted=0 AND status <> 'canceled'
            LIMIT 1
            FOR UPDATE
            """,
            new { Id = receiptId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));
        if (!string.IsNullOrWhiteSpace(existing))
        {
            throw new InvalidOperationException($"이미 반품 전환된 매입명세서입니다. (반품번호 {existing})");
        }

        // 매입 품목 조회
        var items = (await conn.QueryAsync<dynamic>(new CommandDefinition(
            "SELECT item_id, qty, unit_price, supply_amount, vat_amount, warehouse_id FROM purchase_receipt_items WHERE receipt_id=@Id AND tenant_id=@Tid",
            new { Id = receiptId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct))).ToList();

        // 🔴 W-G1-51 후1 K3 (가) — 매입명세서 → 반품 전환(W3). 고치기 전 들어간 원본 매입 줄이 남아 있을 수 있어
        //   원본 줄 id 로 한 번 본다. 같은 연결 · 같은 tx · 번호 따기 · 반품 머리 INSERT 전(거절되면 아래 catch 가 롤백).
        await ItemTenantGuard.EnsureItemsBelongToTenantAsync(
            conn, tenantId, items.Select(x => (string?)x.item_id), dbTx, ct);

        // 반품 문서번호 채번 — WO-11 한글 prefix
        var today = BusinessDate.Today;   // 20260825작18 W4 — 반품일자·채번 prefix 가 하루 어긋나던 자리
        // 🔴 20260827작9 W2 — COUNT+1 → MAX+1(DocumentNumberHelper).
        //   COUNT 는 소프트삭제·취소분만큼 줄어서 이미 쓴 번호를 재발급한다.
        //   purchase_returns.return_no 에는 UNIQUE 도 없어(W3 에서 신설) 조용히 중복된다.
        //   ⚠️ 이 경로는 트랜잭션 안이라 transaction 을 넘긴다 — 직전 INSERT 가 같은 tx
        //      가시성으로 보여야 MAX 가 정확하다.
        var prefix = $"매반-{today:yyyyMMdd}-";
        var returnNo = await DocumentNumberHelper.NextNumberAsync(
            conn, tenantId, "purchase_returns", "return_no", prefix, ct, dbTx);
        var returnId = Guid.NewGuid().ToString();

        decimal totalAmount = 0, totalVat = 0;
        foreach (var item in items)
        {
            totalAmount += (decimal)item.supply_amount;
            totalVat += (decimal)item.vat_amount;
        }

            // 🔴 W5-3 — 헤더와 품목이 한 트랜잭션이어야 한다 (20260825작18).
            //   종전엔 각각 독립 커밋이라, 루프 중간에 실패하면 금액은 있는데 품목이 0건인
            //   "유령 반품 헤더" 가 남았다. 그게 확정되면 기간별 집계와 품목별 집계가 영영 어긋난다.

            // 반품 헤더 생성
            await conn.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO purchase_returns (return_id, tenant_id, return_no, receipt_id, partner_id,
                  return_date, return_type, status, total_amount, vat_amount, memo, created_by, created_at, updated_at)
                VALUES (@ReturnId, @Tid, @ReturnNo, @ReceiptId, @PartnerId,
                  @ReturnDate, 'purchase_return', 'draft', @Total, @Vat, @Memo, @CreatedBy, NOW(6), NOW(6))
                """,
                new
                {
                    ReturnId = returnId, Tid = tenantId, ReturnNo = returnNo,
                    ReceiptId = receiptId, PartnerId = (string)receipt.partner_id,
                    ReturnDate = today, Total = totalAmount, Vat = totalVat,
                    Memo = $"매입 {(string)receipt.receipt_no} 에서 반품 전환",
                    CreatedBy = _currentTenant.UserId
                }, transaction: dbTx, cancellationToken: ct));

            // 반품 품목 생성
            foreach (var item in items)
            {
                await conn.ExecuteAsync(new CommandDefinition(
                    """
                    INSERT INTO purchase_return_items (return_item_id, return_id, tenant_id,
                      item_id, qty, unit_price, supply_amount, vat_amount, warehouse_id)
                    VALUES (UUID(), @ReturnId, @Tid, @ItemId, @Qty, @Price, @Supply, @Vat, @Wh)
                    """,
                    new
                    {
                        ReturnId = returnId, Tid = tenantId,
                        ItemId = (string)item.item_id, Qty = (decimal)item.qty,
                        Price = (decimal)item.unit_price, Supply = (decimal)item.supply_amount,
                        Vat = (decimal)item.vat_amount, Wh = (string?)item.warehouse_id
                    }, transaction: dbTx, cancellationToken: ct));
            }

            await tx.CommitAsync(ct);
            return (returnId, returnNo);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    // ─────────────────────────────────────────────────────────────────────
    // P0 #1 — 매입반품 신규 작성 (헌법 #20 흐름 끊김 봉합)
    // receipt_id 없이도 발행 가능. status='draft' 로 INSERT (헌법 #6 정합).
    // ─────────────────────────────────────────────────────────────────────
    public async Task<(string ReturnId, string ReturnNo)> CreatePurchaseReturnAsync(
        CreatePurchaseReturnRequest request, string tenantId, CancellationToken ct = default)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        if (string.IsNullOrEmpty(request.PartnerId)) throw new InvalidOperationException("거래처는 필수입니다.");
        if (request.Items is null || request.Items.Count == 0) throw new InvalidOperationException("반품 품목은 1건 이상이어야 합니다.");

        if (_db.State != System.Data.ConnectionState.Open)
        {
            if (_db is System.Data.Common.DbConnection dbConn)
                await dbConn.OpenAsync(ct);
            else
                _db.Open();
        }

        // 🔴 W-G1-51 후1 E10 — 원 매입 조회 · 트랜잭션 · 첫 쓰기 전에 본다(회사 값 = JWT 에서 온 인자).
        await ItemTenantGuard.EnsureItemsBelongToTenantAsync(
            _db, tenantId, request.Items.Select(x => x.ItemId), null, ct);

        await WarehouseTenantGuard.EnsureBelongsAsync(_db, null, tenantId, request.Items.Select(x => x.WarehouseId), ct);   // 20261231 — 지운 창고는 된다
        await PartnerTenantGuard.EnsurePartnerBelongsToTenantAsync(_db, tenantId, request.PartnerId, null, ct);   // 20270101 — 지운 업체는 된다

        // 🔴🔴 20260827작7 W2-1 (사장님 지시 "당장 봉합") — **중복 발행 차단 + 상태 가드.**
        //
        //   [무엇을 겪고서] 전환 경로(ConvertReceiptToReturnAsync)에는 `FOR UPDATE` 중복가드와
        //     매입 confirmed 검사가 제대로 있는데, **이 직접작성 경로에는 셋 다 없었다.**
        //     ⇒ `POST /api/purchases/returns` 로는 같은 매입에 반품을 **무한히** 만들 수 있었고,
        //       draft 매입에도 반품이 붙었다(그 상태로 매입을 지우면 **부모 없는 반품**이 남는다).
        //     즉 전환 경로의 가드를 이 경로가 통째로 **우회**하고 있었다.
        //
        //   사장님: *"사슬로 이어진 건이 중복으로 발행되거나 사슬에 영향을 주는,
        //            즉 정합성에 영향을 주는 것들을 모두 차단하자는거야."*
        //
        //   ⚠️ `receipt_id` 없는 반품(전표 없이 직접 반품)은 종전대로 허용한다 —
        //     사슬이 없으므로 중복 판정 대상이 아니다(#20 흐름을 끊지 않는다).
        if (!string.IsNullOrWhiteSpace(request.ReceiptId))
        {
            var receiptStatus = await _db.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
                "SELECT status FROM purchase_receipts WHERE receipt_id=@Rid AND tenant_id=@Tid",
                new { Rid = request.ReceiptId, Tid = tenantId }, cancellationToken: ct))
                ?? throw new InvalidOperationException("원 매입명세서를 찾을 수 없습니다.");

            // 확정된 매입만 반품할 수 있다 — 입고되지 않은 물건은 되돌릴 수 없다.
            if (!string.Equals(receiptStatus, "confirmed", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"「{PurchaseStatusLabels.Receipt(receiptStatus)}」 상태의 매입명세서는 반품할 수 없습니다. " +
                    "매입확정 후 반품하세요.");
            }

            // 같은 매입에 아직 확정하지 않은 반품이 이미 있나 — 취소분은 다시 만들 수 있어야 하므로 제외.
            // 20261229 결함 37 — 확정된 반품은 더 고칠 수 없으므로 여기서 막지 않고, 아래 남은 반품 가능 수량으로 막는다.
            var dupNo = await _db.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
                """
                SELECT return_no FROM purchase_returns
                 WHERE receipt_id=@Rid AND tenant_id=@Tid
                   AND is_deleted=0 AND status <> 'canceled' AND status <> 'confirmed'
                 LIMIT 1
                """,
                new { Rid = request.ReceiptId, Tid = tenantId }, cancellationToken: ct));

            if (dupNo is not null)
            {
                throw new InvalidOperationException(
                    $"이미 반품전표({dupNo})가 발행된 매입명세서입니다. 기존 반품전표를 수정하세요.");
            }
        }

        var returnDate = request.ReturnDate == default ? BusinessDate.Today : request.ReturnDate.Date;   // 20260825작18 W4
        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tenantId, returnDate, ct);   // 결함 60
        var returnId = Guid.NewGuid().ToString();
        string returnNo;

        // 봉합 (2026-06-22, 11차전 반품사유 거짓봉합 교차검증): 종전 INSERT 가 memo 만 저장하고
        //   return_reason·return_reason_memo 컬럼을 빠뜨려, 프론트가 사유를 보내도 DB 에 영구 유실됐다
        //   (clean DDL 2566-2567 에 컬럼·인덱스 존재하나 SQL 미반영). 화면 입력 사유를 정확히 저장한다.
        // 🔴 20260827작7 W2-1 — **헤더·라인을 한 트랜잭션으로 묶는다.**
        //   종전엔 헤더 INSERT 와 라인 루프가 **각각 독립 커밋**이라, 라인 저장 중 실패하면
        //   **품목 없는 유령 반품 헤더**가 남았다. 전환 경로 주석이 이미 경고한 구조인데
        //   이 경로만 그대로였다. 유령 헤더는 목록에 뜨고 금액은 0 이라 정합성이 깨져 보인다.
        using var tx = _db.BeginTransaction();
        try
        {
            // 20261230 D9 2번 — 원 매입을 먼저 잠그고, 다른 반품이 가져간 금액을 보며 셈한다. 번호도 잠근 뒤에 딴다.
            EnsureSamePartner(await LockReturnReceiptAsync(_db, tx, tenantId, request.ReceiptId, ct), request.PartnerId);
            await NormalizeReturnAmountsAsync(tx, tenantId, request.ReceiptId, request.Items, selfReturnId: null, ct);   // 결함 49
            decimal totalAmount = 0, totalVat = 0;
            foreach (var it in request.Items)
            {
                totalAmount += it.SupplyAmount;
                totalVat += it.VatAmount;
            }

            await EnsureWithinReceiptQtyAsync(_db, tx, tenantId, request.ReceiptId,
                request.Items.Select(x => (x.ItemId, x.Qty)), selfReturnId: null, ct);

            // 🔴 20260827작9 W2 — COUNT+1 → MAX+1 (위 전환 경로와 같은 이유).
            var prefix = $"매반-{returnDate:yyyyMMdd}-";
            returnNo = await DocumentNumberHelper.NextNumberAsync(
                _db, tenantId, "purchase_returns", "return_no", prefix, ct, tx);

            await _db.ExecuteAsync(new CommandDefinition(
                @"INSERT INTO purchase_returns (return_id, tenant_id, return_no, receipt_id, partner_id,
                    return_date, return_type, status, total_amount, vat_amount, memo,
                    return_reason, return_reason_memo, created_by, created_at, updated_at)
                  VALUES (@ReturnId, @Tid, @ReturnNo, @ReceiptId, @PartnerId,
                    @ReturnDate, 'purchase_return', 'draft', @Total, @Vat, @Memo,
                    @ReturnReason, @ReturnReasonMemo, @CreatedBy, NOW(6), NOW(6))",
                new
                {
                    ReturnId = returnId, Tid = tenantId, ReturnNo = returnNo,
                    ReceiptId = request.ReceiptId,
                    PartnerId = request.PartnerId,
                    ReturnDate = returnDate, Total = totalAmount, Vat = totalVat,
                    Memo = request.Memo,
                    ReturnReason = request.ReturnReason,
                    ReturnReasonMemo = request.ReturnReasonMemo,
                    CreatedBy = _currentTenant.UserId
                }, transaction: tx, cancellationToken: ct));

            foreach (var it in request.Items)
            {
                await _db.ExecuteAsync(new CommandDefinition(
                    @"INSERT INTO purchase_return_items (return_item_id, return_id, tenant_id,
                        item_id, qty, unit_price, supply_amount, vat_amount, warehouse_id)
                      VALUES (UUID(), @ReturnId, @Tid, @ItemId, @Qty, @Price, @Supply, @Vat, @Wh)",
                    new
                    {
                        ReturnId = returnId, Tid = tenantId,
                        ItemId = it.ItemId, Qty = it.Qty,
                        Price = it.UnitPrice, Supply = it.SupplyAmount,
                        Vat = it.VatAmount, Wh = string.IsNullOrWhiteSpace(it.WarehouseId) ? null : it.WarehouseId
                    }, transaction: tx, cancellationToken: ct));
            }

            tx.Commit();
        }
        catch (Exception)
        {
            try { tx.Rollback(); }
            catch (Exception rbex)
            {
                System.Diagnostics.Trace.TraceWarning($"[PurchaseService] 반품 생성 롤백 실패: {rbex.Message}");
            }
            throw;
        }

        return (returnId, returnNo);
    }

    // ─────────────────────────────────────────────────────────────────────
    // P0 #1 — draft 상태 매입반품 수정 (confirmed/deleted 수정 절대 금지, 헌법 #6 정합)
    // ─────────────────────────────────────────────────────────────────────
    public async Task UpdatePurchaseReturnAsync(
        string returnId, UpdatePurchaseReturnRequest request, string tenantId, CancellationToken ct = default)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        if (string.IsNullOrEmpty(request.PartnerId)) throw new InvalidOperationException("거래처는 필수입니다.");
        if (request.Items is null || request.Items.Count == 0) throw new InvalidOperationException("반품 품목은 1건 이상이어야 합니다.");

        if (_db.State != System.Data.ConnectionState.Open)
        {
            if (_db is System.Data.Common.DbConnection dbConn)
                await dbConn.OpenAsync(ct);
            else
                _db.Open();
        }

        var current = await _db.QueryFirstOrDefaultAsync<dynamic>(new CommandDefinition(
            "SELECT return_id, status, receipt_id, return_date FROM purchase_returns WHERE return_id=@Id AND tenant_id=@Tid",
            new { Id = returnId, Tid = tenantId }, cancellationToken: ct))
            ?? throw new InvalidOperationException("반품 문서를 찾을 수 없습니다.");

        var status = (string)current.status;
        if (!string.Equals(status, "draft", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"확정 전인 반품만 고칠 수 있습니다. (지금 상태: {PurchaseStatusLabels.Return(status)})");

        // 🔴 W-G1-51 후1 E11 — 머리 UPDATE 앞에서 본다(거절되면 머리 · 기존 줄 그대로).
        //   20261229 결함 37 부터 머리 UPDATE → 줄 DELETE → INSERT 는 한 거래다.
        await ItemTenantGuard.EnsureItemsBelongToTenantAsync(
            _db, tenantId, request.Items.Select(x => x.ItemId), null, ct);
        await WarehouseTenantGuard.EnsureBelongsAsync(_db, null, tenantId, request.Items.Select(x => x.WarehouseId), ct);   // 20261231
        await PartnerTenantGuard.EnsurePartnerBelongsToTenantAsync(_db, tenantId, request.PartnerId, null, ct);   // 20270101 — 지운 업체는 된다

        var returnDate = request.ReturnDate == default ? BusinessDate.Today : request.ReturnDate.Date;   // 20260825작18 W4
        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tenantId, (DateTime)current.return_date, ct);   // 결함 60 — 옛 날짜
        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tenantId, returnDate, ct);                      // 새 날짜
        // 원 매입은 화면이 보낸 값이 아니라 전표에 적힌 것을 본다.
        var receiptId = (string?)current.receipt_id;

        // 봉합 (2026-06-22, 11차전 반품사유 거짓봉합 교차검증): INSERT 와 동일하게 UPDATE 도 사유 컬럼이
        //   빠져 있어 draft 반품 수정 시 사유가 유실됐다. return_reason·return_reason_memo 를 함께 갱신한다.
        using var tx = _db.BeginTransaction();
        try
        {
            // 20261230 D9 2번 — 잠그는 차례는 확정과 같게 「반품 머리 → 원 매입」이다. 잠근 뒤에 셈하고 머리를 바꾼다.
            var locked = await _db.ExecuteScalarAsync<string?>(new CommandDefinition(
                "SELECT return_id FROM purchase_returns WHERE return_id=@Id AND tenant_id=@Tid AND status='draft' FOR UPDATE",
                new { Id = returnId, Tid = tenantId }, transaction: tx, cancellationToken: ct));
            if (locked is null) throw new InvalidOperationException(DraftTakenMessage);
            EnsureSamePartner(await LockReturnReceiptAsync(_db, tx, tenantId, receiptId, ct), request.PartnerId);
            await NormalizeReturnAmountsAsync(tx, tenantId, receiptId, request.Items, returnId, ct);   // 결함 49
            decimal totalAmount = 0, totalVat = 0;
            foreach (var it in request.Items)
            {
                totalAmount += it.SupplyAmount;
                totalVat += it.VatAmount;
            }

            var headers = await _db.ExecuteAsync(new CommandDefinition(
                @"UPDATE purchase_returns
                  SET partner_id=@PartnerId, return_date=@ReturnDate,
                      total_amount=@Total, vat_amount=@Vat, memo=@Memo,
                      return_reason=@ReturnReason, return_reason_memo=@ReturnReasonMemo, updated_at=NOW(6)
                  WHERE return_id=@Id AND tenant_id=@Tid AND status='draft'",
                new
                {
                    Id = returnId, Tid = tenantId,
                    PartnerId = request.PartnerId, ReturnDate = returnDate,
                    Total = totalAmount, Vat = totalVat, Memo = request.Memo,
                    ReturnReason = request.ReturnReason,
                    ReturnReasonMemo = request.ReturnReasonMemo
                }, transaction: tx, cancellationToken: ct));
            if (headers != 1) throw new InvalidOperationException(DraftTakenMessage);

            await EnsureWithinReceiptQtyAsync(_db, tx, tenantId, receiptId, request.Items.Select(x => (x.ItemId, x.Qty)), returnId, ct);

            // 기존 라인 삭제 후 신규 라인 INSERT (헌법 #3 INSERT ONLY 원장과는 별개 — purchase_return_items는 헤더 종속 테이블).
            await _db.ExecuteAsync(new CommandDefinition(
                "DELETE FROM purchase_return_items WHERE return_id=@Id AND tenant_id=@Tid",
                new { Id = returnId, Tid = tenantId }, transaction: tx, cancellationToken: ct));

            foreach (var it in request.Items)
            {
                await _db.ExecuteAsync(new CommandDefinition(
                    @"INSERT INTO purchase_return_items (return_item_id, return_id, tenant_id,
                        item_id, qty, unit_price, supply_amount, vat_amount, warehouse_id)
                      VALUES (UUID(), @ReturnId, @Tid, @ItemId, @Qty, @Price, @Supply, @Vat, @Wh)",
                    new
                    {
                        ReturnId = returnId, Tid = tenantId,
                        ItemId = it.ItemId, Qty = it.Qty,
                        Price = it.UnitPrice, Supply = it.SupplyAmount,
                        Vat = it.VatAmount, Wh = string.IsNullOrWhiteSpace(it.WarehouseId) ? null : it.WarehouseId
                    }, transaction: tx, cancellationToken: ct));
            }

            tx.Commit();
        }
        catch (Exception)
        {
            try { tx.Rollback(); }
            catch (Exception rbex)
            {
                System.Diagnostics.Trace.TraceWarning($"[PurchaseService] 반품 수정 롤백 실패: {rbex.Message}");
            }
            throw;
        }
    }

    /// <summary>
    /// 이 매입에서 더 반품할 수 있는 수량을 넘는지 본다(20261229 결함 37). 품목마다 「산 수량 − 취소 안 된 다른 반품 수량」이다.
    /// </summary>
    /// <remarks>매입반품 줄에는 원 매입 줄 번호가 없어 품목으로 센다. 원 매입 없이 낸 반품은 확정 때 창고 재고만 본다.</remarks>
    private static async Task EnsureWithinReceiptQtyAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, string? receiptId,
        IEnumerable<(string ItemId, decimal Qty)> lines, string? selfReturnId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(receiptId)) return;

        await LockReturnReceiptAsync(conn, tx, tenantId, receiptId, ct);

        var wanted = lines.GroupBy(x => x.ItemId.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => (ItemId: g.Key, Qty: g.Sum(x => x.Qty))).ToList();
        var known = (await conn.QueryAsync<(string ItemId, string ItemName, decimal Bought, decimal Returned)>(new CommandDefinition(
            """
            SELECT i.item_id AS ItemId, i.item_name AS ItemName,
                   COALESCE((SELECT SUM(pri.qty) FROM purchase_receipt_items pri
                              WHERE pri.receipt_id=@Rid AND pri.tenant_id=@Tid AND pri.item_id=i.item_id), 0) AS Bought,
                   COALESCE((SELECT SUM(rti.qty) FROM purchase_return_items rti
                               JOIN purchase_returns r ON r.return_id=rti.return_id AND r.tenant_id=rti.tenant_id
                              WHERE r.receipt_id=@Rid AND r.tenant_id=@Tid AND rti.item_id=i.item_id
                                AND r.is_deleted=0 AND r.status <> 'canceled' AND r.return_id <> @Self), 0) AS Returned
              FROM items i
             WHERE i.tenant_id=@Tid AND i.item_id IN @Ids
            """,
            new { Rid = receiptId, Tid = tenantId, Self = selfReturnId ?? string.Empty, Ids = wanted.Select(x => x.ItemId).ToArray() },
            transaction: tx, cancellationToken: ct))).ToDictionary(x => x.ItemId, StringComparer.OrdinalIgnoreCase);

        foreach (var line in wanted)
        {
            known.TryGetValue(line.ItemId, out var item);
            var remaining = item.Bought - item.Returned;
            if (line.Qty > remaining)
            {
                throw new InvalidOperationException(
                    $"「{item.ItemName ?? "품목"}」은(는) {item.Bought:#,0.###}개를 샀고 남은 반품 가능 수량은 {Math.Max(0m, remaining):#,0.###}개입니다.");
            }
        }
    }

    /// <summary>반품의 원 매입을 잠그고 그 업체를 돌려준다 — 두 사람이 같은 매입을 동시에 반품해도 한 사람씩 센다. 원 매입이 없는 반품은 지나간다(null).</summary>
    /// <remarks>
    /// 거래에서 다른 읽기보다 먼저 부른다. 보통 읽기가 앞서면 그때 모습이 굳어, 잠금을 얻은 뒤에도 옛 값을 본다(20261230 D9 2번).
    /// 반품 머리도 함께 잠그는 자리(고쳐 저장 · 확정)는 늘 「반품 머리 → 원 매입」 차례다.
    /// </remarks>
    private static async Task<string?> LockReturnReceiptAsync(
        IDbConnection conn, IDbTransaction tx, string tenantId, string? receiptId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(receiptId)) return null;
        return await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT partner_id FROM purchase_receipts WHERE receipt_id=@Rid AND tenant_id=@Tid FOR UPDATE",
            new { Rid = receiptId, Tid = tenantId }, transaction: tx, cancellationToken: ct));
    }

    /// <summary>20270101 — 반품의 업체가 원 매입과 같은지 본다. 다르면 반품이 엉뚱한 업체의 줄 돈을 줄인다. 원 매입이 없으면(null) 지나간다.</summary>
    private static void EnsureSamePartner(string? receiptPartnerId, string? returnPartnerId)
    {
        if (receiptPartnerId is not null && !string.Equals(receiptPartnerId, returnPartnerId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("원 매입명세서의 거래처와 다릅니다. 거래처를 확인하세요.");
    }

    /// <summary>
    /// 반품 줄의 세금을 바로잡는다(20261229 결함 49). 원 매입이 있으면 그때 낸 비율, 없으면 품목의 세금 구분을 따른다.
    /// </summary>
    /// <remarks>원 매입을 잠근 거래 안에서 부른다.</remarks>
    private async Task NormalizeReturnAmountsAsync(
        IDbTransaction tx, string tenantId, string? receiptId, List<CreatePurchaseReturnItemRequest> items, string? selfReturnId, CancellationToken ct)
    {
        foreach (var x in items) x.SupplyAmount = LineTax.WonSupply(x.SupplyAmount);   // 20261230 D9 2번 — 공급가도 줄마다 원 단위
        var inputs = await ReturnTaxInputsAsync(_db, tx, tenantId, receiptId, selfReturnId,
            items.Select(x => new ReturnShare.Line { ItemId = x.ItemId, Qty = x.Qty, UnitPrice = x.UnitPrice, Supply = x.SupplyAmount, Vat = x.VatAmount }).ToList(), ct);
        var vats = await LineTaxNormalizer.NormalizeVatAsync(_db, tx, tenantId, inputs, ct);
        for (var i = 0; i < items.Count; i++) (items[i].SupplyAmount, items[i].VatAmount) = (inputs[i].Supply, vats[i]);
    }

    /// <summary>매입반품 줄마다 원 매입의 같은 품목 공급가 · 세금과 남은 몫을 붙인다. 저장 · 고쳐 저장과 확정이 같이 쓴다.</summary>
    /// <remarks>매입반품 줄에는 원 매입 줄 번호가 없어 같은 품목을 한 덩어리로 본다.</remarks>
    private static async Task<List<LineTaxInput>> ReturnTaxInputsAsync(
        IDbConnection conn, IDbTransaction? tx, string tenantId, string? receiptId, string? selfReturnId,
        IReadOnlyList<ReturnShare.Line> items, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(receiptId)) return ReturnShare.Build(Array.Empty<ReturnShare.Line>(), Array.Empty<ReturnShare.Line>(), items);

        var arg = new { Rid = receiptId, Tid = tenantId, Self = selfReturnId ?? string.Empty };
        var bought = (await conn.QueryAsync<ReturnShare.Line>(new CommandDefinition(
            """
            SELECT receipt_item_id AS LineId, item_id AS ItemId, qty AS Qty, unit_price AS UnitPrice, supply_amount AS Supply, vat_amount AS Vat
              FROM purchase_receipt_items
             WHERE receipt_id=@Rid AND tenant_id=@Tid AND item_id IS NOT NULL
            """, arg, transaction: tx, cancellationToken: ct))).ToList();
        var others = (await conn.QueryAsync<ReturnShare.Line>(new CommandDefinition(
            """
            SELECT rti.item_id AS ItemId, rti.qty AS Qty, rti.supply_amount AS Supply, rti.vat_amount AS Vat
              FROM purchase_return_items rti
              JOIN purchase_returns r ON r.return_id = rti.return_id AND r.tenant_id = rti.tenant_id
             WHERE r.receipt_id=@Rid AND r.tenant_id=@Tid
               AND r.is_deleted=0 AND r.status <> 'canceled' AND r.return_id <> @Self
            """, arg, transaction: tx, cancellationToken: ct))).ToList();
        return ReturnShare.Build(bought, others, items);
    }

    // 결재 트리거는 ApprovalTriggerHelper.TryCreateApprovalAsync로 통합됨

    // ─────────────────────────────────────────────────────────────────────
    // 매입반품 확정 — status 'draft' → 'confirmed' + 재고원장 REVERSE OUT
    // 원매입(IN)의 역방향으로 OUT 원장을 기록해 재고를 차감하고,
    // item_stock.current_qty 감소 + monthly_summary.total_purchase 차감을
    // 단일 트랜잭션으로 처리한다. (이전 구현은 stock_ledger만 기록하고 실재고를 갱신하지 않았음.)
    // ─────────────────────────────────────────────────────────────────────
    public async Task ConfirmPurchaseReturnAsync(string returnId, string tenantId, string? employeeId, CancellationToken ct = default)
    {
        const string headerSql =
            "SELECT return_id, receipt_id, partner_id, return_date, status, return_no, total_amount, vat_amount FROM purchase_returns WHERE return_id=@Id AND tenant_id=@Tid";
        var header = await _db.QueryFirstOrDefaultAsync<dynamic>(new CommandDefinition(
            headerSql, new { Id = returnId, Tid = tenantId }, cancellationToken: ct))
            ?? throw new InvalidOperationException("반품 문서를 찾을 수 없습니다.");

        if ((string)header.status != "draft")
        {
            throw new InvalidOperationException("확정 전인 반품만 확정할 수 있습니다.");
        }

        string returnNo;
        decimal totalAmount, vatAmount;

        // EF + Dapper 공유 트랜잭션 (매입 확정 패턴과 동일)
        using var tx = await _unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var conn = _unitOfWork.GetDbConnection();
            var dbTx = tx.DbTransaction;

            // 0) 20261229 결함 37 — 상태를 먼저 「임시저장 → 확정」으로 바꿔 이 확정을 차지한다. 거래의 첫 문장이어야 한다.
            //    거의 동시에 온 확정 · 수정은 여기서 기다린다. 전표는 차지한 뒤에 다시 읽는다(그 사이 고쳐졌을 수 있다).
            var claimed = await conn.ExecuteAsync(new CommandDefinition(
                "UPDATE purchase_returns SET status='confirmed', updated_at=NOW(6) WHERE return_id=@Id AND tenant_id=@Tid AND status='draft'",
                new { Id = returnId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));
            if (claimed == 0) throw new InvalidOperationException("확정 전인 반품만 확정할 수 있습니다.");

            //    20261230 D9 2번 — 원 매입도 다른 읽기보다 먼저 잠근다. 반품의 원 매입은 저장한 뒤 바뀌지 않으므로 앞에서 읽은 것을 쓴다.
            var receiptPartnerId = await LockReturnReceiptAsync(conn, dbTx, tenantId, (string?)header.receipt_id, ct);

            header = await conn.QueryFirstAsync<dynamic>(new CommandDefinition(
                headerSql, new { Id = returnId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));
            var items = (await conn.QueryAsync<dynamic>(new CommandDefinition(
                "SELECT item_id, qty, unit_price, supply_amount, warehouse_id FROM purchase_return_items WHERE return_id=@Id AND tenant_id=@Tid",
                new { Id = returnId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct))).ToList();
            // 20270101 — 업체는 차지한 뒤 다시 읽은 머리로 견준다. 앞에서 읽은 것은 그 사이 고쳐졌을 수 있다.
            await PartnerTenantGuard.EnsurePartnerBelongsToTenantAsync(conn, tenantId, (string?)header.partner_id, dbTx, ct);
            EnsureSamePartner(receiptPartnerId, (string?)header.partner_id);
            // 20261231 — 재고를 쓰기 앞에서 줄의 창고를 본다. 음수 재고를 허용한 회사는 아래 재고 확인이 없다.
            await WarehouseTenantGuard.EnsureBelongsAsync(conn, dbTx, tenantId, items.Select(x => (string?)x.warehouse_id), ct);
            var rd = (DateTime)header.return_date;
            var partnerId = (string)header.partner_id;
            returnNo = (string)header.return_no;
            totalAmount = (decimal)header.total_amount;

            // 월마감 체크
            await ApprovalTriggerHelper.EnsureNotClosedAsync(conn, dbTx, tenantId, rd, ct);

            // 20261229 결함 49 — 고치기 전에 저장된 초안의 세금을 분개 앞에서 바로잡는다. 원 매입이 있으면 그 비율이다.
            var sourceReceiptId = (string?)header.receipt_id;
            vatAmount = await DraftLineTax.FixAsync(conn, dbTx, tenantId, DraftLineTax.PurchaseReturn, returnId, ct,
                    lines => ReturnTaxInputsAsync(conn, dbTx, tenantId, sourceReceiptId, returnId,
                        lines.Select(x => new ReturnShare.Line { ItemId = x.ItemId, Qty = x.Qty, Supply = x.Supply, Vat = x.Vat }).ToList(), ct))
                ?? (decimal)header.vat_amount;

            // 결함 37 — 산 수량보다 많이 반품하지 않는다. 저장 때도 보지만 확정에서 한 번 더 본다.
            await EnsureWithinReceiptQtyAsync(conn, dbTx, tenantId, (string?)header.receipt_id,
                items.Select(x => ((string)x.item_id, (decimal)x.qty)), returnId, ct);

            // 봉합 (2026-06-23, 6차 전수조사 PUR-RETURN-OVER P2): 종전엔 매입반품 확정 시 수량·음수재고 검사가
            //   전혀 없어, 입고 10개에 반품 100개도 통과해 item_stock 이 음수가 됐다(매출 확정은 SALES-04 음수검사가
            //   있는데 매입반품만 무방비, 헌법 #20 무결성). negative_stock_allow=false 면 음수 검사를 한다.
            //   20261229 결함 37 — 회사 합산이 아니라 나가는 창고의 재고(item_stock)를 잠그고 본다.
            var negSetting = await conn.ExecuteScalarAsync<string>(new CommandDefinition(
                "SELECT setting_value FROM workflow_settings WHERE tenant_id=@Tid AND setting_key='stock.negative_stock_allow' AND is_active=1",
                new { Tid = tenantId }, transaction: dbTx, cancellationToken: ct));
            var negativeStockAllow = string.Equals(negSetting, "true", StringComparison.OrdinalIgnoreCase);

            // 봉합 (2026-06-21, 7차 전수조사 B-1 P0): 반품 OUT 원장도 stock_ledger UNIQUE 키 단위로 합산해 1행만 적는다.
            //   종전엔 반품 라인별로 그대로 INSERT 해 같은 품목 2라인이면 키가 2번 찍혀 반품 확정이 차단됐다(헌법 #20).
            //   20261229 결함 37 — 유일 조건에는 창고가 들어 있다(DB-117 · 출하 DDL uq_stock_ledger_source).
            //   그래서 「품목 + 창고」로 묶는다. 품목으로만 묶으면 두 창고에서 나간 것이 첫 창고 하나로 몰린다.
            // 봉합 (2026-06-22, 13차 축4 P2 유령창고): 종전 폴백 `?? "wh-main"` 은 실재하지 않는 문자열을
            //   warehouse_id 로 기록해(stock_ledger NOT NULL이라 INSERT는 성공) 반품 OUT·item_stock 차감이
            //   유령 창고로 빠지고 실제 창고 재고가 안 줄었다(헌법 #20). 매입 입고(ConfirmReceipt:650)·판매·BOM
            //   과 동일하게 실제 기본창고(wh_code MAIN 우선)를 조회해 폴백으로 쓴다. 라인 창고가 있으면 그대로.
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

            // 늘 같은 차례(품목 · 창고)로 잠가 두 사람이 서로를 기다리지 않게 한다.
            var returnGroups = items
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
                .OrderBy(g => g.ItemId, StringComparer.Ordinal).ThenBy(g => g.Wh, StringComparer.Ordinal)
                .ToList();

            if (!negativeStockAllow)
            {
                // 20270101 — 창고만 보면, 다른 창고가 이미 0 아래일 때 이 반품으로 회사 합산까지 0 아래로 간다. 판매 확정과 같은 잣대(회사 합산)도 본다.
                var companyStock = await StockRowLock.LockAndSumAsync(_db, conn, dbTx, tenantId, returnGroups.Select(g => g.ItemId).ToList(), ct);
                foreach (var g in returnGroups)
                {
                    var arg = new { Tid = tenantId, g.ItemId, g.Wh };
                    var current = await conn.ExecuteScalarAsync<decimal?>(new CommandDefinition(
                        "SELECT current_qty FROM item_stock WHERE tenant_id=@Tid AND item_id=@ItemId AND warehouse_id=@Wh FOR UPDATE",
                        arg, transaction: dbTx, cancellationToken: ct)) ?? 0m;
                    if (current < g.Qty)
                    {
                        var (whName, itemName) = await conn.QueryFirstOrDefaultAsync<(string? WhName, string? ItemName)>(new CommandDefinition(
                            """
                            SELECT (SELECT wh_name FROM warehouses WHERE tenant_id=@Tid AND warehouse_id=@Wh) AS WhName,
                                   (SELECT item_name FROM items WHERE tenant_id=@Tid AND item_id=@ItemId) AS ItemName
                            """, arg, transaction: dbTx, cancellationToken: ct));
                        throw new InvalidOperationException(
                            $"「{whName ?? "창고"}」의 「{itemName ?? "품목"}」은(는) {current:#,0.###}개뿐이라 {g.Qty:#,0.###}개를 반품할 수 없습니다.");
                    }
                }
                foreach (var g in returnGroups.GroupBy(g => g.ItemId, StringComparer.OrdinalIgnoreCase))
                {
                    var (have, want) = (companyStock.GetValueOrDefault(g.Key), g.Sum(x => x.Qty));
                    if (have >= want) continue;
                    var name = await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
                        "SELECT item_name FROM items WHERE tenant_id=@Tid AND item_id=@ItemId",
                        new { Tid = tenantId, ItemId = g.Key }, transaction: dbTx, cancellationToken: ct));
                    throw new InvalidOperationException(
                        $"모든 창고를 더한 재고가 부족해 반품할 수 없습니다. 「{name ?? "품목"}」 있는 수량 {have:#,0.###}, 필요한 수량 {want:#,0.###}");
                }
            }

            // 1) 재고원장 Reverse OUT INSERT
            foreach (var g in returnGroups)
            {
                await conn.ExecuteAsync(new CommandDefinition(
                    """
                    INSERT INTO stock_ledger
                      (tenant_id, item_id, warehouse_id, partner_id, employee_id, ledger_date, ym,
                       move_type, source_type, source_id, doc_no, qty_in, qty_out, unit_cost, supply_amount, memo)
                    VALUES
                      (@Tid, @ItemId, @Wh, @PartnerId, @EmpId, @Date, @Ym,
                       'out', 'purchase_return', @Rid, @DocNo, 0, @Qty, @UnitPrice, @Supply, '매입반품 (Reverse IN)')
                    """,
                    new
                    {
                        Tid = tenantId,
                        ItemId = g.ItemId,
                        Wh = g.Wh,
                        PartnerId = partnerId,
                        EmpId = employeeId,
                        Date = rd,
                        Ym = rd.ToString("yyyy-MM"),
                        Rid = returnId,
                        DocNo = returnNo,
                        Qty = g.Qty,
                        UnitPrice = g.UnitPrice,
                        Supply = g.Supply
                    },
                    transaction: dbTx,
                    cancellationToken: ct));

                // 2) item_stock 감소 — 없는 레코드도 방어적으로 UPSERT
                await conn.ExecuteAsync(new CommandDefinition(
                    """
                    INSERT INTO item_stock (stock_id, tenant_id, item_id, warehouse_id, current_qty, avg_cost, last_updated_at)
                    VALUES (UUID(), @TenantId, @ItemId, @WarehouseId, -@Qty, @UnitCost, NOW(6))
                    ON DUPLICATE KEY UPDATE
                      current_qty = current_qty - @Qty,
                      last_updated_at = NOW(6)
                    """,
                    new
                    {
                        TenantId = tenantId,
                        ItemId = g.ItemId,
                        WarehouseId = g.Wh,
                        Qty = g.Qty,
                        UnitCost = g.UnitPrice
                    },
                    transaction: dbTx,
                    cancellationToken: ct));
            }

            // 3) monthly_summary 매입 역산 — MonthlySummaryGuard 멱등 가드 (ConfirmReceiptAsync 대칭)
            await MonthlySummaryGuard.TryApplyAsync(
                conn, dbTx,
                tenantId: tenantId,
                date: rd,
                sourceType: "purchase_return_confirmed",
                sourceId: returnId,
                field: MonthlySummaryGuard.SummaryField.TotalPurchase,
                amount: -totalAmount,
                ct: ct);

            // 4) partner_balance 매입 역산 (반품 확정 시 total_purchase 차감)
            await conn.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO partner_balance
                  (balance_id, tenant_id, partner_id,
                   total_sales, total_receipt, total_purchase, total_payment,
                   last_updated_at)
                VALUES
                  (UUID(), @TenantId, @PartnerId, 0, 0, -@Amount, 0, NOW(6))
                ON DUPLICATE KEY UPDATE
                  total_purchase  = total_purchase - @Amount,
                  last_updated_at = NOW(6)
                """,
                new { TenantId = tenantId, PartnerId = partnerId, Amount = totalAmount + vatAmount },
                transaction: dbTx,
                cancellationToken: ct));

            // 5) 회계 역분개 — RecordPurchaseConfirmAsync 대칭 (차변 외상매입금 / 대변 매입+부가세대급금)
            if (totalAmount != 0m || vatAmount != 0m)
            {
                await AutoJournalHelper.RecordPurchaseReturnAsync(
                    conn, dbTx!,
                    tenantId,
                    returnId,
                    returnNo,
                    rd,
                    partnerId,
                    totalAmount,
                    vatAmount,
                    employeeId,
                    ct);
            }

            await tx.CommitAsync(ct);

            await _audit.LogAsync("confirm", "purchase_return", returnId, ct: ct);
        }
        catch (Exception)
        {
            try { await tx.RollbackAsync(ct); } catch (Exception rbex) { Console.Error.WriteLine($"[PurchaseService] rollback failed: {rbex.Message}"); }
            throw;
        }

        // 결재 트리거 (커밋 이후) — 실패해도 반품 확정 원장은 유효
        try
        {
            await ApprovalTriggerHelper.TryCreateApprovalAsync(_db,
                "purchase_return", returnId, returnNo,
                $"매입반품 확정: {returnNo}",
                totalAmount + vatAmount,
                tenantId, "system", "확정자", ct, _notifier);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning($"[ApprovalTrigger] 매입반품 {returnNo} 결재 트리거 실패: {ex.Message}");
        }
    }

    // ─────────────────────────────────────────────────────────────────────
    // 매입반품 취소 — confirmed → canceled. 확정(ConfirmPurchaseReturnAsync)의 정확한 역행 (매출반품 취소 대칭).
    //   봉합 (2026-06-23, 15차 적대검증 15-P1): 확정 6단계를 단일 트랜잭션으로 역행:
    //   ① stock_ledger Reverse IN(확정 OUT 되돌림) ② item_stock 가산 ③ monthly_summary +복원
    //   ④ partner_balance total_purchase +복원 ⑤ 회계 매입복원 기표 ⑥ status=canceled.
    //   멱등: confirmed 상태만 취소 가능 → canceled 라 두 번 눌러도 차단.
    // ─────────────────────────────────────────────────────────────────────
    public async Task CancelPurchaseReturnAsync(string returnId, string tenantId, string? employeeId, CancellationToken ct = default)
    {
        var header = await _db.QueryFirstOrDefaultAsync<dynamic>(new CommandDefinition(
            "SELECT return_no, partner_id, return_date, status, total_amount, vat_amount FROM purchase_returns WHERE return_id=@Id AND tenant_id=@Tid",
            new { Id = returnId, Tid = tenantId }, cancellationToken: ct))
            ?? throw new InvalidOperationException("반품 문서를 찾을 수 없습니다.");

        if ((string)header.status != "confirmed")
            throw new InvalidOperationException("확정한 반품만 취소할 수 있습니다.");

        DateTime rd = (DateTime)header.return_date;
        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tenantId, rd, ct);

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
                "UPDATE purchase_returns SET status='canceled', updated_at=NOW(6) WHERE return_id=@Id AND tenant_id=@Tid AND status='confirmed'",
                new { Id = returnId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));
            if (claimed == 0)
                throw new InvalidOperationException("확정한 반품만 취소할 수 있습니다.");

            // 결함 60 — 마감 처리와 겹치지 않게 거래 안에서 한 번 더 본다.
            await ApprovalTriggerHelper.EnsureNotClosedAsync(conn, dbTx, tenantId, rd, ct);

            // 20261229 결함 37 — 전표 줄이 아니라 확정 때 적힌 원장 줄을 뒤집는다. 첫 창고로 몰아 적힌 옛 반품도
            //   실제로 나간 창고로 돌아온다.
            var returnGroups = (await conn.QueryAsync<ReturnedStockRow>(new CommandDefinition(
                """
                SELECT item_id AS ItemId, warehouse_id AS Wh, qty_out AS Qty, unit_cost AS UnitPrice, supply_amount AS Supply
                  FROM stock_ledger
                 WHERE tenant_id=@Tid AND source_type='purchase_return' AND source_id=@Id AND move_type='out'
                 ORDER BY item_id, warehouse_id
                """,
                new { Id = returnId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct))).ToList();
            if (returnGroups.Count == 0)
            {
                var lineCount = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
                    "SELECT COUNT(*) FROM purchase_return_items WHERE return_id=@Id AND tenant_id=@Tid",
                    new { Id = returnId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));
                if (lineCount > 0) throw new InvalidOperationException("재고 기록이 없는 반품이라 취소할 수 없습니다.");
            }

            // 1) 재고원장 Reverse IN INSERT (확정 OUT 되돌림 — 반품 취소로 재고 다시 증가)
            foreach (var g in returnGroups)
            {
                await conn.ExecuteAsync(new CommandDefinition(
                    """
                    INSERT INTO stock_ledger
                      (tenant_id, item_id, warehouse_id, partner_id, employee_id, ledger_date, ym,
                       move_type, source_type, source_id, doc_no, qty_in, qty_out, unit_cost, supply_amount, memo)
                    VALUES
                      (@Tid, @ItemId, @Wh, @PartnerId, @EmpId, @Date, @Ym,
                       'in', 'purchase_return_cancel', @Rid, @DocNo, @Qty, 0, @UnitPrice, @Supply, '매입반품 취소 (Reverse IN)')
                    """,
                    new
                    {
                        Tid = tenantId, ItemId = g.ItemId, Wh = g.Wh, PartnerId = partnerId, EmpId = employeeId,
                        Date = rd, Ym = rd.ToString("yyyy-MM"), Rid = returnId, DocNo = returnNo,
                        Qty = g.Qty, UnitPrice = g.UnitPrice, Supply = g.Supply
                    },
                    transaction: dbTx, cancellationToken: ct));

                // 2) item_stock 가산 — 확정 시 -Qty 의 역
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

            // 3) monthly_summary 매입 복원 — 확정 시 -totalAmount 의 역(+totalAmount)
            await MonthlySummaryGuard.TryApplyAsync(
                conn, dbTx, tenantId: tenantId, date: rd,
                sourceType: "purchase_return_cancel", sourceId: returnId,
                field: MonthlySummaryGuard.SummaryField.TotalPurchase, amount: totalAmount, ct: ct);

            // 4) partner_balance 매입 복원 (확정 시 차감한 total_purchase 를 다시 가산)
            await conn.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO partner_balance
                  (balance_id, tenant_id, partner_id,
                   total_sales, total_receipt, total_purchase, total_payment, last_updated_at)
                VALUES
                  (UUID(), @TenantId, @PartnerId, 0, 0, @Amount, 0, NOW(6))
                ON DUPLICATE KEY UPDATE
                  total_purchase  = total_purchase + @Amount,
                  last_updated_at = NOW(6)
                """,
                new { TenantId = tenantId, PartnerId = partnerId, Amount = totalAmount + vatAmount },
                transaction: dbTx, cancellationToken: ct));

            // 5) 회계 매입복원 기표 — 확정 역분개의 역(정상 매입분개 방향), 전용 source_type
            var noOriginalJournal = false;
            if (totalAmount != 0m || vatAmount != 0m)
            {
                var reversed = await AutoJournalHelper.RecordPurchaseReturnCancelAsync(
                    conn, dbTx!, tenantId, returnId, returnNo, rd, partnerId, totalAmount, vatAmount, employeeId, ct);
                // 20261229 — 먼저 온 취소가 이미 끝났다. 위에서 바꾼 잔액 · 재고를 함께 되돌리려고 멈춘다.
                if (reversed == ReverseResult.AlreadyReversed)
                    throw new InvalidOperationException("확정한 반품만 취소할 수 있습니다.");
                // 결함 46 — 되돌릴 분개가 없어도 취소는 한다. 흔적만 남긴다.
                noOriginalJournal = reversed == ReverseResult.NoOriginal;
                if (noOriginalJournal)
                    System.Diagnostics.Trace.TraceWarning($"[PurchaseService] 매입반품 취소 — 되돌릴 분개가 없습니다. return={returnId}");
            }

            await tx.CommitAsync(ct);
            await _audit.LogAsync("cancel", "purchase_return", returnId,
                afterJson: noOriginalJournal ? "{\"status\":\"canceled\",\"journal\":\"no_original\"}" : null, ct: ct);
        }
        catch (Exception)
        {
            try { await tx.RollbackAsync(ct); } catch (Exception rbex) { Console.Error.WriteLine($"[PurchaseService] rollback failed: {rbex.Message}"); }
            throw;
        }
    }

    private sealed class ReturnedStockRow
    {
        public string ItemId { get; init; } = string.Empty;
        public string Wh { get; init; } = string.Empty;
        public decimal Qty { get; init; }
        public decimal? UnitPrice { get; init; }
        public decimal? Supply { get; init; }
    }

    // ─────────────────────────────────────────────────────────────────────
    // 매입반품 draft 삭제 — confirmed 상태는 매출취소와 같은 별도 취소 경로가 필요.
    // ─────────────────────────────────────────────────────────────────────
    public async Task DeletePurchaseReturnAsync(string returnId, string tenantId, CancellationToken ct = default)
    {
        // 🔴 20260827작7 W1-4 — `is_deleted=0` 조건 보강.
        //   매출쪽 대칭 메서드(DeleteSalesReturnAsync)엔 이 조건이 있는데 **매입쪽만 빠져 있었다.**
        //   이미 지운 반품을 또 지우면 "찾을 수 없습니다" 대신 조용히 재삭제된다.
        var (status, returnDate) = await _db.QueryFirstOrDefaultAsync<(string? Status, DateTime ReturnDate)>(new CommandDefinition(
            "SELECT status AS Status, return_date AS ReturnDate FROM purchase_returns WHERE return_id=@Id AND tenant_id=@Tid AND is_deleted=0",
            new { Id = returnId, Tid = tenantId }, cancellationToken: ct));
        if (status is null) throw new InvalidOperationException("반품 문서를 찾을 수 없습니다.");

        // 🔴 사장님이 정한 기준: *"반품이 임시확정된 건을 삭제하면?? 그건 반품전표만 삭제지"*
        //   ⇒ 임시저장(draft)만 지울 수 있다. 확정분은 원장이 움직였으므로 [반품취소]가 정답이다.
        if (!string.Equals(status, "draft", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"「{PurchaseStatusLabels.Return(status)}」 상태의 반품전표는 삭제할 수 없습니다."
                // 20261230 — [반품취소] 단추는 확정한 반품에만 있다. 이미 취소한 반품에는 안내하지 않는다.
                + (string.Equals(status, "confirmed", StringComparison.OrdinalIgnoreCase) ? " " + ReturnBookedHint : string.Empty));
        }

        // 🔴 W1-4 — 원장 가드. 판정 기준은 **원장이 움직였느냐**(사장님).
        //   draft 인데 원장이 있으면 그 자체가 이상 상태다 — 지우면 재고·회계가 장부와 갈린다.
        var ledgerRows = await _db.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            SELECT
              (SELECT COUNT(*) FROM stock_ledger
                WHERE tenant_id=@Tid AND source_id=@Id
                  AND source_type IN ('purchase_return','purchase_return_cancel'))
            + (SELECT COUNT(*) FROM journal_entries
                WHERE tenant_id=@Tid AND source_id=@Id
                  AND source_type IN ('purchase_return','purchase_return_cancel'))
            """,
            new { Id = returnId, Tid = tenantId }, cancellationToken: ct));

        if (ledgerRows > 0)
        {
            throw new InvalidOperationException(
                "재고·회계에 이미 반영된 반품전표라 삭제할 수 없습니다. " + ReturnBookedHint);
        }

        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tenantId, returnDate, ct);   // 결함 60

        using var tx = await _unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var conn = _unitOfWork.GetDbConnection();
            var dbTx = tx.DbTransaction;

            // 20270101 — 읽은 뒤에 확정됐으면 지우지 않는다. 판매반품 삭제와 같다.
            var now = await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
                "SELECT status FROM purchase_returns WHERE return_id=@Id AND tenant_id=@Tid FOR UPDATE",
                new { Id = returnId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));
            if (now != "draft") throw new InvalidOperationException(DraftTakenMessage);

            await conn.ExecuteAsync(new CommandDefinition(
                "DELETE FROM purchase_return_items WHERE return_id=@Id AND tenant_id=@Tid",
                new { Id = returnId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));

            await conn.ExecuteAsync(new CommandDefinition(
                "DELETE FROM purchase_returns WHERE return_id=@Id AND tenant_id=@Tid",
                new { Id = returnId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));

            await tx.CommitAsync(ct);
            await _audit.LogAsync("delete", "purchase_return", returnId, ct: ct);
        }
        catch (Exception)
        {
            try { await tx.RollbackAsync(ct); } catch (Exception rbex) { Console.Error.WriteLine($"[PurchaseService] rollback failed: {rbex.Message}"); }
            throw;
        }
    }

    // ─────────────────────────────────────────────────────────────────────
    // 매입명세서 단건 조회 — 목록 클릭 → 편집 화면 로드용.
    // ─────────────────────────────────────────────────────────────────────
    public async Task<PurchaseReceiptDetailDto?> GetReceiptDetailAsync(
        string receiptId, string tenantId, CancellationToken ct = default)
    {
        const string headerSql = """
            SELECT pr.receipt_id  AS ReceiptId,
                   pr.receipt_no  AS ReceiptNo,
                   pr.receipt_date AS ReceiptDate,
                   pr.po_id       AS PoId,
                   pr.partner_id  AS PartnerId,
                   COALESCE(p.partner_name, '') AS PartnerName,
                   pr.total_amount AS TotalAmount,
                   pr.vat_amount   AS VatAmount,
                   pr.status       AS Status,
                   pr.memo         AS Memo,
                   -- DC-786 — 바로 매입에 저절로 생긴 발주가 아니라 발주에서 넘어온 전표면 공급처를 잠근다.
                   (po.po_id IS NOT NULL AND pr.source_type <> 'direct') AS PartnerLocked,
                   po.po_no        AS SourceDocNo,
                   po.partner_id   AS SourcePartnerId,
                   sp.partner_name AS SourcePartnerName
              FROM purchase_receipts pr
              LEFT JOIN partners p
                ON p.partner_id = pr.partner_id
               AND p.tenant_id  = pr.tenant_id
              LEFT JOIN purchase_orders po
                ON po.po_id     = pr.po_id
               AND po.tenant_id = pr.tenant_id
              LEFT JOIN partners sp
                ON sp.partner_id = po.partner_id
               AND sp.tenant_id  = po.tenant_id
             WHERE pr.receipt_id = @Id
               AND pr.tenant_id  = @Tid
            """;

        var header = await _db.QueryFirstOrDefaultAsync<PurchaseReceiptDetailDto>(
            new CommandDefinition(headerSql, new { Id = receiptId, Tid = tenantId }, cancellationToken: ct));
        if (header is null)
        {
            return null;
        }

        const string linesSql = """
            SELECT pri.receipt_item_id AS ReceiptItemId,
                   pri.po_item_id      AS PoItemId,
                   pri.item_id         AS ItemId,
                   COALESCE(i.item_name, '') AS ItemName,
                   COALESCE(i.spec, '')      AS Spec,
                   IFNULL(i.unit, 'EA')      AS Unit,
                   pri.warehouse_id    AS WarehouseId,
                   pri.qty             AS Qty,
                   pri.unit_price      AS UnitPrice,
                   pri.supply_amount   AS SupplyAmount,
                   pri.vat_amount      AS VatAmount
              FROM purchase_receipt_items pri
              LEFT JOIN items i
                ON i.item_id  = pri.item_id
               AND i.tenant_id = pri.tenant_id
             WHERE pri.receipt_id = @Id
               AND pri.tenant_id  = @Tid
             ORDER BY pri.receipt_item_id
            """;

        var lines = await _db.QueryAsync<PurchaseReceiptDetailItemDto>(
            new CommandDefinition(linesSql, new { Id = receiptId, Tid = tenantId }, cancellationToken: ct));
        header.Items = lines.ToList();
        return header;
    }

    // ─────────────────────────────────────────────────────────────────────
    // 매입명세서 draft 삭제 — confirmed는 별도 취소(Reverse) 경로 필요.
    // INSERT ONLY 원장(§3) 원칙상 confirmed는 여기서 삭제 금지.
    // ─────────────────────────────────────────────────────────────────────
    // ─────────────────────────────────────────────────────────────────────
    // 발주서 단건 조회 — 목록 클릭 → 편집 화면 로드용.
    // ─────────────────────────────────────────────────────────────────────
    public async Task<PurchaseOrderDetailDto?> GetOrderDetailAsync(
        string poId, string tenantId, CancellationToken ct = default)
    {
        const string headerSql = """
            SELECT po.po_id        AS PoId,
                   po.po_no        AS PoNo,
                   po.po_date      AS PoDate,
                   po.expected_date AS ExpectedDate,
                   po.partner_id   AS PartnerId,
                   COALESCE(p.partner_name, '') AS PartnerName,
                   po.total_amount AS TotalAmount,
                   po.vat_amount   AS VatAmount,
                   po.status       AS Status,
                   po.memo         AS Memo
              FROM purchase_orders po
              LEFT JOIN partners p
                ON p.partner_id = po.partner_id
               AND p.tenant_id  = po.tenant_id
             WHERE po.po_id     = @Id
               AND po.tenant_id = @Tid
               AND po.is_deleted = 0
            """;

        var header = await _db.QueryFirstOrDefaultAsync<PurchaseOrderDetailDto>(
            new CommandDefinition(headerSql, new { Id = poId, Tid = tenantId }, cancellationToken: ct));
        if (header is null) return null;

        const string linesSql = """
            SELECT poi.po_item_id    AS PoItemId,
                   poi.item_id       AS ItemId,
                   COALESCE(i.item_name, '') AS ItemName,
                   COALESCE(i.spec, '')      AS Spec,
                   IFNULL(i.unit, 'EA')      AS Unit,
                   poi.warehouse_id  AS WarehouseId,
                   poi.ordered_qty   AS OrderedQty,
                   poi.received_qty  AS ReceivedQty,
                   poi.unit_price    AS UnitPrice,
                   poi.supply_amount AS SupplyAmount,
                   poi.vat_amount    AS VatAmount
              FROM purchase_order_items poi
              LEFT JOIN items i
                ON i.item_id   = poi.item_id
               AND i.tenant_id = poi.tenant_id
             WHERE poi.po_id     = @Id
               AND poi.tenant_id = @Tid
             ORDER BY poi.po_item_id
            """;

        var lines = await _db.QueryAsync<PurchaseOrderDetailItemDto>(
            new CommandDefinition(linesSql, new { Id = poId, Tid = tenantId }, cancellationToken: ct));
        header.Items = lines.ToList();
        return header;
    }

    // ─────────────────────────────────────────────────────────────────────
    // 발주서 draft 삭제 — soft delete (is_deleted=1). 매입전환 후에는 삭제 불가.
    // ─────────────────────────────────────────────────────────────────────
    public async Task DeletePurchaseOrderAsync(string poId, string tenantId, CancellationToken ct = default)
    {
        // dynamic 캐스팅(long·byte 변환) 시 InvalidCastException 으로 500 회귀가 발생해
        // 강타입 record 로 교체. is_deleted 는 TINYINT(1) → byte 매핑.
        // 20261230 — 전환 · 고치기와 같은 차례다. 발주 머리를 먼저 잠근 뒤 붙은 매입을 본다. 거절되면 커밋 없이 닫혀 되돌아간다.
        using var tx = await _unitOfWork.BeginTransactionAsync(ct);
        var conn = _unitOfWork.GetDbConnection();
        var dbTx = tx.DbTransaction;
        var row = await conn.QueryFirstOrDefaultAsync<(string Status, byte IsDeleted)?>(new CommandDefinition(
            "SELECT status AS Status, is_deleted AS IsDeleted FROM purchase_orders WHERE po_id=@Id AND tenant_id=@Tid FOR UPDATE",
            new { Id = poId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct))
            ?? throw new InvalidOperationException("발주서를 찾을 수 없습니다.");

        if (row.IsDeleted == 1)
        {
            throw new InvalidOperationException("이미 삭제된 발주서입니다.");
        }

        // 🔴 20260827작7 W1-3 (사장님 지시) — **상태 가드.**
        //   종전엔 `is_deleted` 만 보고 **status 를 안 봤다.** 바로 위 메서드 주석은
        //   *"발주서 draft 삭제"* 라고 쓰여 있는데 **코드가 draft 를 강제하지 않아**,
        //   `received`(입고완료)·`partial`(부분입고) 상태여도 아래 자식검사만 통과하면 지워졌다.
        //   ⚠️ DB enum 은 draft/ordered/partial/received/cancelled 다
        //     (C# enum 의 Confirmed·Closed 는 DB 에 없는 값 — 별건, 작지서 §6-7).
        // 🔴 20260827작8 — **상태 가드를 자식(매입) 검사 뒤로 옮겼다.**
        //   입고된 발주는 status 가 received·partial 이라 여기서 먼저 걸려
        //   *"「입고완료」 상태의 발주서는 삭제할 수 없습니다"* 만 나가고,
        //   **어느 매입명세서 때문인지 번호를 못 알려줬다**(1.3.28 반려 1-2).
        //   ⇒ 매입명세서 자체가 원인이므로 **그 번호를 먼저** 말해준다.
        //   (아래 blockingReceipts 검사 → 그 다음 상태 검사)

        // 매입전환된 라인 차단 — 단, 그 매입명세서가 cancelled 상태면 살아있는 입고가
        // 아니므로 차단 대상에서 제외 (사장님 보고 2026-04-26: 매입 삭제 후에도 발주 못 지움).
        // active(=non-cancelled) 매입명세서에 연결된 라인이 received_qty>0 일 때만 차단.
        //
        // 🔴 W1-3 — **어느 전표 때문인지 번호를 알려준다**(사장님 지시).
        //   종전엔 "매입전환된 라인이 있어" 라고만 해서 담당자가 무엇을 정리해야 할지 몰랐다.
        // 20261230 — 이은 줄뿐 아니라 매입 머리의 발주 번호도 본다. 이은 줄을 지우고 새 줄로 바꾼 매입을 놓치지 않게(발주 고치기와 같은 눈).
        var blockingReceipts = (await conn.QueryAsync<string>(new CommandDefinition(
            """
            SELECT pr.receipt_no
              FROM purchase_receipts pr
             WHERE pr.po_id=@Id AND pr.tenant_id=@Tid AND pr.status <> 'cancelled'
            UNION
            SELECT pr.receipt_no
              FROM purchase_receipt_items pri
              JOIN purchase_receipts pr ON pr.receipt_id = pri.receipt_id AND pr.tenant_id = pri.tenant_id
             WHERE pri.po_item_id IN (
                     SELECT po_item_id FROM purchase_order_items
                      WHERE po_id=@Id AND tenant_id=@Tid
                   )
               AND pri.tenant_id = @Tid
               AND pr.status <> 'cancelled'
             ORDER BY receipt_no
            """,
            new { Id = poId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct))).ToList();
        if (blockingReceipts.Count > 0)
        {
            throw new InvalidOperationException(
                $"매입명세서({string.Join(", ", blockingReceipts)})로 이어진 발주서라 삭제할 수 없습니다. " +
                "확정 전 매입이면 그 매입을 먼저 [삭제]하고, 확정한 매입이면 [반품전환]으로 되돌리세요. 확정한 매입의 발주서는 기록으로 남습니다.");
        }

        // 사슬이 깨끗할 때에만 상태를 따진다 (위 주석 — 순서가 뒤바뀌면 전표번호가 가려진다).
        // ⚠️ DB enum 은 draft/ordered/partial/received/cancelled 다
        //   (C# enum 의 Confirmed·Closed 는 DB 에 없는 값 — 별건, 작지서 §6-7).
        if (!string.Equals(row.Status, "draft", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(row.Status, "cancelled", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"「{PurchaseStatusLabels.Order(row.Status)}」 상태의 발주서는 삭제할 수 없습니다. " +
                "임시저장 상태에서만 삭제할 수 있습니다.");
        }

        await conn.ExecuteAsync(new CommandDefinition(
            "UPDATE purchase_orders SET is_deleted=1, updated_at=NOW(6) WHERE po_id=@Id AND tenant_id=@Tid",
            new { Id = poId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));
        await tx.CommitAsync(ct);

        await _audit.LogAsync("delete", "purchase_order", poId, ct: ct);
    }

    // ─────────────────────────────────────────────────────────────────────
    // 매입반품 단건 조회 — 목록 → 편집 로드용.
    // ─────────────────────────────────────────────────────────────────────
    public async Task<PurchaseReturnDetailDto?> GetReturnDetailAsync(
        string returnId, string tenantId, CancellationToken ct = default)
    {
        const string headerSql = """
            SELECT r.return_id    AS ReturnId,
                   r.return_no    AS ReturnNo,
                   r.return_date  AS ReturnDate,
                   r.receipt_id   AS ReceiptId,
                   r.partner_id   AS PartnerId,
                   COALESCE(p.partner_name, '') AS PartnerName,
                   r.total_amount AS TotalAmount,
                   r.vat_amount   AS VatAmount,
                   r.status       AS Status,
                   r.memo         AS Memo,
                   r.return_reason      AS ReturnReason,
                   r.return_reason_memo AS ReturnReasonMemo
              FROM purchase_returns r
              LEFT JOIN partners p
                ON p.partner_id = r.partner_id
               AND p.tenant_id  = r.tenant_id
             WHERE r.return_id  = @Id
               AND r.tenant_id  = @Tid
               AND r.is_deleted = 0
            """;

        var header = await _db.QueryFirstOrDefaultAsync<PurchaseReturnDetailDto>(
            new CommandDefinition(headerSql, new { Id = returnId, Tid = tenantId }, cancellationToken: ct));
        if (header is null) return null;

        const string linesSql = """
            SELECT rti.return_item_id AS ReturnItemId,
                   rti.item_id        AS ItemId,
                   COALESCE(i.item_name, '') AS ItemName,
                   COALESCE(i.spec, '')      AS Spec,
                   IFNULL(i.unit, 'EA')      AS Unit,
                   rti.warehouse_id   AS WarehouseId,
                   rti.qty            AS Qty,
                   rti.unit_price     AS UnitPrice,
                   rti.supply_amount  AS SupplyAmount,
                   rti.vat_amount     AS VatAmount
              FROM purchase_return_items rti
              LEFT JOIN items i
                ON i.item_id   = rti.item_id
               AND i.tenant_id = rti.tenant_id
             WHERE rti.return_id = @Id
               AND rti.tenant_id = @Tid
             ORDER BY rti.return_item_id
            """;

        var lines = await _db.QueryAsync<PurchaseReturnDetailItemDto>(
            new CommandDefinition(linesSql, new { Id = returnId, Tid = tenantId }, cancellationToken: ct));
        header.Items = lines.ToList();
        return header;
    }

    public async Task DeletePurchaseReceiptAsync(string receiptId, string tenantId, CancellationToken ct = default)
    {
        var (status, receiptDate, poId, sourceType) = await _db.QueryFirstOrDefaultAsync<(string? Status, DateTime ReceiptDate, string? PoId, string? SourceType)>(new CommandDefinition(
            "SELECT status AS Status, receipt_date AS ReceiptDate, po_id AS PoId, source_type AS SourceType FROM purchase_receipts WHERE receipt_id=@Id AND tenant_id=@Tid",
            new { Id = receiptId, Tid = tenantId }, cancellationToken: ct));
        if (status is null) throw new InvalidOperationException("매입명세서를 찾을 수 없습니다.");

        // 🔴 20260915작1 갈래 G (R-B2 · 매입 대응 경로) — 이관 매입명세서는 삭제하지 않는다.
        //   사슬 검사보다도 먼저 본다 — 이관분은 반품을 정리해도 지울 수 없으므로
        //   아래 안내(「반품을 먼저 정리」)가 막다른 길이 된다. 정정은 새 전표로.
        //   ⚠️ 매입명세서 수정·확정취소는 서버 경로가 없다(grep 전수 — 개발명세서 §2). 판매만 잠그면 한쪽만 고친 것이다.
        await MigratedDocumentLock.EnsureReceiptEditableAsync(_db, receiptId, tenantId, ct);

        // 🔴 20260827작8 — **사슬 검사를 상태 검사보다 먼저** 한다.
        //
        //   종전엔 여기서 곧바로 "확정된 매입명세서는 삭제할 수 없습니다" 를 던져
        //   **아래 반품 사슬 검사까지 가지 못했다.** 사장님이 실측하신 건이 정확히
        //   *확정 매입 + 확정 반품 연결* 이라 **반품번호를 못 받으셨다**(1.3.28 반려 1-1).
        //
        //   사장님 요구: *"해당 사슬로 인해 삭제가 불가하다고 **메시지를 띄우면** 되"*
        //   ⇒ 둘 다 삭제를 막지만, **알려줘야 할 정보량이 다르다.**
        //     · "확정이라 안 된다"      → 지우지 않고 [반품전환]으로 되돌린다(결함 45)
        //     · "반품 매반-…가 걸렸다" → 그 반품을 먼저 정리해야 한다 (더 무거운 사실)
        //   담당자가 무엇을 해야 하는지 알려면 **사슬 쪽이 먼저** 나와야 한다.

        // 🔴 20260827작7 W1-1 (사장님 지시) — **사슬 가드.**
        //   사장님: *"삭제된 건은 해당 사슬에서 같이 삭제되던가, 아니면 **해당 사슬로 인해
        //   삭제가 불가하다고 메시지를 띄우면 되**."*
        //
        //   🔴 종전엔 draft 만 보고 **자식 반품을 안 봤다.**
        //     반품은 매입이 draft 여도 붙을 수 있다(직접작성 경로가 매입 상태를 안 본다, W2-1 자리).
        //     ⇒ draft 매입에 반품을 붙인 뒤 매입을 hard DELETE 하면 **부모 없는 반품**이 남는다.
        //     사장님 표현으로 *"몇십만 건에서 AI도 못 찾는"* 상태다.
        //
        //   ⚠️ **어느 전표 때문인지 번호를 알려준다** — "삭제할 수 없습니다" 만으로는
        //     담당자가 무엇을 정리해야 하는지 모른다.
        var blockingReturns = (await _db.QueryAsync<string>(new CommandDefinition(
            """
            SELECT return_no FROM purchase_returns
             WHERE receipt_id = @Id AND tenant_id = @Tid
               AND is_deleted = 0 AND status <> 'canceled'
             ORDER BY return_date, return_no
            """,
            new { Id = receiptId, Tid = tenantId }, cancellationToken: ct))).ToList();

        if (blockingReturns.Count > 0)
        {
            throw new InvalidOperationException(
                $"반품전표({string.Join(", ", blockingReturns)})가 연결되어 있어 삭제할 수 없습니다. " +
                "반품전표를 먼저 정리하세요.");
        }

        // 사슬이 깨끗할 때에만 상태를 따진다 (위 주석 참조 — 순서가 뒤바뀌면 사유가 가려진다).
        if (!string.Equals(status, "draft", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(ReceiptBookedMessage);
        }

        // 🔴 W1-2 — 원장 가드. draft 인데 원장이 있으면 **그 자체가 이상 상태**다.
        //   판정 기준은 사장님이 정하셨다: **원장이 움직였느냐.**
        //   움직였으면 지우는 순간 재고·회계가 장부와 갈린다.
        var ledgerRows = await _db.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            SELECT
              (SELECT COUNT(*) FROM stock_ledger
                WHERE tenant_id=@Tid AND source_id=@Id
                  AND source_type IN ('purchase_receipt','direct_purchase'))
            + (SELECT COUNT(*) FROM journal_entries
                WHERE tenant_id=@Tid AND source_id=@Id AND source_type='purchase')
            """,
            new { Id = receiptId, Tid = tenantId }, cancellationToken: ct));

        if (ledgerRows > 0)
        {
            throw new InvalidOperationException(ReceiptBookedMessage);
        }

        await ApprovalTriggerHelper.EnsureNotClosedAsync(_db, tenantId, receiptDate, ct);   // 20261229 결함 60

        using var tx = await _unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var conn = _unitOfWork.GetDbConnection();
            var dbTx = tx.DbTransaction;

            // 발주 → 매입 차례로 잠근다(확정 · 고쳐 저장과 같다).
            var source = await SourceLineGuard.Purchase.LockHeadAsync(conn, dbTx, tenantId, poId, ct);

            // 20261229 검증 권고 — 줄보다 머리를 먼저 잠근다(확정 · 고쳐 저장과 같은 차례). 그 사이 확정됐으면 지우지 않는다.
            var stillDraft = await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
                "SELECT receipt_id FROM purchase_receipts WHERE receipt_id=@Id AND tenant_id=@Tid AND status='draft' FOR UPDATE",
                new { Id = receiptId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));
            if (stillDraft is null) throw new InvalidOperationException(DraftTakenMessage);
            await EnsureSameOrderAsync(conn, dbTx, tenantId, receiptId, poId, ct);

            // DC-786 — 바로 매입에 저절로 생긴 발주서는 그 매입과 함께 지운다. 남으면 받을 것이 있는 발주로 보인다.
            if (source is not null && sourceType == AutoSourceDoc.Direct)
            {
                await conn.ExecuteAsync(new CommandDefinition(
                    "UPDATE purchase_orders SET is_deleted=1, updated_at=NOW(6) WHERE po_id=@PoId AND tenant_id=@Tid",
                    new { PoId = poId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));
            }

            await conn.ExecuteAsync(new CommandDefinition(
                "DELETE FROM purchase_receipt_items WHERE receipt_id=@Id AND tenant_id=@Tid",
                new { Id = receiptId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));

            await conn.ExecuteAsync(new CommandDefinition(
                "DELETE FROM purchase_receipts WHERE receipt_id=@Id AND tenant_id=@Tid",
                new { Id = receiptId, Tid = tenantId }, transaction: dbTx, cancellationToken: ct));

            await tx.CommitAsync(ct);
            await _audit.LogAsync("delete", "purchase_receipt", receiptId, ct: ct);
        }
        catch (Exception)
        {
            try { await tx.RollbackAsync(ct); } catch (Exception rbex) { Console.Error.WriteLine($"[PurchaseService] rollback failed: {rbex.Message}"); }
            throw;
        }
    }

    // ─────────────────────────────────────────────────────────────────────
    // 창고 결정 헬퍼 (20260821작1 W6, 사장님 결재 A안)
    //
    // 사장님 지적: "기본창고 설정하면 발주,매입이 안되는거 같은데"
    //   원인은 두 겹이었다. ① 상품마스터 드롭다운이 저장을 안 했고(컬럼 자체가 없었다)
    //   ② 발주·매입은 품목별 기본창고를 조회조차 하지 않고 테넌트 폴백만 썼다.
    //   DB-105 로 ①을, 이 헬퍼로 ②를 푼다.
    //
    // 창고 결정 순서 (§#20 — 어느 단계에서도 안 끊긴다):
    //   1. 라인에 직접 지정한 창고   2. items.default_warehouse_id
    //   3. 테넌트 기본창고(MAIN 우선) 4. 없으면 명확한 오류
    // ─────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 품목별 기본창고를 한 번에 조회한다 (N+1 방지).
    /// 🔴 warehouses 와 조인해 **실재하고 활성인 창고만** 돌려준다.
    ///    창고가 지워지거나 비활성화된 뒤 items 에 남은 낡은 id 를 그대로 쓰면
    ///    item_stock·stock_ledger 가 유령 창고에 쌓인다 — 10차 P0-4 가 막았던 사고다.
    ///    유효하지 않으면 이 사전에서 빠지고 테넌트 폴백이 받는다.
    /// </summary>
    private async Task<Dictionary<string, string>> LoadItemDefaultWarehousesAsync(
        string tenantId, IEnumerable<string> itemIds, CancellationToken ct)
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
                cancellationToken: ct)).ConfigureAwait(false);

        return rows.ToDictionary(r => r.ItemId, r => r.WarehouseId);
    }

    /// <summary>
    /// 테넌트 기본창고 — 기존 폴백을 그대로 옮긴 것이다 (동작 변경 없음).
    /// wh_code 'MAIN'/'WH-MAIN' 우선, 그다음 wh_code 순. 판매·BOM 과 동일 전략.
    /// </summary>
    private async Task<string?> ResolveTenantDefaultWarehouseAsync(string tenantId, CancellationToken ct)
        => await _db.QueryFirstOrDefaultAsync<string>(
            new CommandDefinition(
                """
                SELECT warehouse_id FROM warehouses
                 WHERE tenant_id = @TenantId AND is_active = 1
                 ORDER BY (CASE WHEN wh_code IN ('MAIN','WH-MAIN') THEN 0 ELSE 1 END), wh_code
                 LIMIT 1
                """,
                new { TenantId = tenantId },
                cancellationToken: ct)).ConfigureAwait(false);
}
