using HitPan.Application.DTOs.Bom;

namespace HitPan.Application.Interfaces;

public interface IBomService
{
    Task<List<BomListDto>> GetListAsync(string tenantId, CancellationToken ct = default);
    Task<BomDetailDto?> GetAsync(string bomId, string tenantId, CancellationToken ct = default);
    Task<string> CreateAsync(CreateBomDto dto, string tenantId, CancellationToken ct = default);
    Task UpdateAsync(string bomId, CreateBomDto dto, string tenantId, CancellationToken ct = default);
    Task DeleteAsync(string bomId, string tenantId, CancellationToken ct = default);
    Task<string> RegisterBomAsItemAsync(string bomId, string itemType, string tenantId, CancellationToken ct = default);
    Task<BomAssembleCheckDto> CheckAssembleAsync(string bomId, decimal produceQty, string tenantId, CancellationToken ct = default);
    Task AssembleAsync(BomAssembleDto dto, string tenantId, string userId, CancellationToken ct = default);

    /// <summary>
    /// 조립 해체 — 사장님 지시 (2026-04-26): 조립 후 해체 시 가격·재고가
    /// 원래대로 회귀. 완제품 OUT + 자재 IN 으로 Reverse 원장 INSERT,
    /// item_stock 양쪽 복귀, stock_adjust_logs 기록.
    /// </summary>
    Task DisassembleAsync(BomAssembleDto dto, string tenantId, string userId, CancellationToken ct = default);
    Task<List<StockAlertDto>> GetAlertsAsync(string tenantId, CancellationToken ct = default);
    Task DismissAlertAsync(string alertId, string tenantId, CancellationToken ct = default);
    /// <summary>
    /// 안전재고 알림 한 건을 발주한다. 결과로 <b>사슬까지 갔는지</b>를 돌려준다 (20260825작1 W2).
    /// </summary>
    /// <param name="autoReceive">
    /// 사용자가 「자동 사슬」을 골랐나. 🔴 이것만으로 사슬을 태우지 않는다 —
    /// 품목의 「자동 매입확정」 스위치가 켜져 있고, 그 품목이 <b>사 오는 물건</b>이어야 한다
    /// (<see cref="Common.AutoChainPolicy"/>).
    /// </param>
    Task<OrderAlertResultDto> OrderAlertAsync(string alertId, string tenantId,
                                              bool autoReceive = false, CancellationToken ct = default);

    /// <summary>
    /// 상품마스터의 item_id 로 매핑된 BOM 헤더의 bom_id 를 찾는다.
    /// 해당 item_id 가 BOM 등록된 완제품/반제품일 때만 결과 반환.
    /// </summary>
    Task<string?> GetBomIdByItemAsync(string itemId, string tenantId, CancellationToken ct = default);

    /// <summary>
    /// 특정 자재(item_id)가 들어간 모든 BOM 의 원가를 재계산하고
    /// 해당 완제품·반제품의 items.purchase_price 등을 자동 동기화한다.
    /// 사장님 지시 (2026-04-26): 자재 단가가 바뀌면 조립 완제품 매입단가 자동 반영.
    /// </summary>
    Task RecalculateBomsUsingMaterialAsync(string materialItemId, string tenantId, CancellationToken ct = default);

    /// <summary>
    /// 이번 생산에 모자란 자재 가운데 자동발주를 쓰는 것을 후보로 반환. 안전재고 이하인 자재는 부족 알림이 따로 알린다.
    /// 사장님 지시 (2026-04-26): 모자란 자재를 다이얼로그로 묻고
    /// OK 시 발주서를 즉시 생성. 판매 자동발주(SalesService)와 동일 DTO 사용.
    /// </summary>
    Task<List<DTOs.Sales.AutoOrderCandidateDto>> GetAssembleAutoOrderCandidatesAsync(
        string bomId,
        string tenantId,
        decimal produceQty = 1,
        CancellationToken ct = default);
}
