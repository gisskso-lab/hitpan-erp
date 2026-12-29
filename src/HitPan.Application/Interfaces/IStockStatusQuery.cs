using HitPan.Application.DTOs.Report;

namespace HitPan.Application.Interfaces;

/// <summary>재고현황 7종 조회다(결함 88). 읽기만 한다.</summary>
public interface IStockStatusQuery
{
    /// <summary>
    /// 재고현황을 조회한다. <paramref name="from"/> · <paramref name="to"/> 는 기간별에서만,
    /// <paramref name="year"/> 는 년간월별에서만 쓴다. 비우면 이번 달 1일 ~ 오늘 · 올해다.
    /// </summary>
    Task<List<StockStatusRow>> GetAsync(
        string viewType, string tenantId, string? keyword = null,
        DateTime? from = null, DateTime? to = null, int? year = null,
        CancellationToken ct = default);
}
