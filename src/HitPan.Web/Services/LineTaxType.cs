using HitPan.Web.Models;

namespace HitPan.Web.Services;

/// <summary>
/// 전표 줄의 세금 구분을 채우는 규칙(20261229 결함 49). 세금 셈은 <c>LineTax</c> 한 곳에만 있다. 화면 의존이 없어 시험이 직접 부른다.
/// </summary>
public static class LineTaxType
{
    /// <summary>세금 구분이 빈 줄을 화면이 가진 상품 목록에서 번호로 찾아 채운다. 이미 정해진 줄은 안 건드린다.</summary>
    public static void Fill(IEnumerable<DeliveryLineModel> lines, IEnumerable<ItemListModel>? items)
    {
        foreach (var line in lines.Where(l => l.TaxType is null && !string.IsNullOrEmpty(l.ItemId)))
            line.TaxType = Find(items, line.ItemId);
    }

    /// <summary>견적 줄은 세금을 저장해 두는 꼴이라, 채운 뒤 금액을 다시 셈한다.</summary>
    public static void Fill(IEnumerable<QuotationLineModel> lines, IEnumerable<ItemListModel>? items)
    {
        foreach (var line in lines.Where(l => l.TaxType is null && !string.IsNullOrEmpty(l.ItemId)))
        {
            line.TaxType = Find(items, line.ItemId);
            if (line.TaxType is not null) line.RecalculateAmount();
        }
    }

    /// <summary>
    /// 불러온 전표 줄의 세금 구분. 임시저장은 비워 두어 품목을 따르게 하고(저장 · 확정할 때 서버도 그렇게 고친다),
    /// 이미 처리된 전표는 저장된 세금대로 보인다 — 옛 전표가 면세 품목에 세금을 붙였으면 장부에도 그렇게 적혀 있다.
    /// </summary>
    public static string? OfVoucher(string? status, decimal savedVat)
        => string.IsNullOrEmpty(status) || string.Equals(status, "draft", StringComparison.OrdinalIgnoreCase) ? null : FromSaved(savedVat);

    /// <summary>
    /// 불러온 반품 줄의 세금 구분. 원 거래가 있으면 그때의 세금을 따른다. 원 거래 없이 임시저장한 반품은 다른 임시저장처럼 품목을 따른다
    /// (저장 · 확정할 때 서버도 그렇게 고친다).
    /// </summary>
    public static string? OfReturn(string? status, decimal supply, decimal savedVat, bool hasSource)
        => hasSource ? OfSource(supply, savedVat) : supply == 0m ? null : OfVoucher(status, savedVat);

    /// <summary>원 거래에서 가져온 줄의 세금 구분. 공급가가 0원이면 세금도 늘 0이라 면세인지 알 수 없으므로 비워 둔다.</summary>
    public static string? OfSource(decimal supply, decimal savedVat) => supply == 0m ? null : FromSaved(savedVat);

    /// <summary>저장된 세금에서 거꾸로 정한 구분. 공급가가 0원이 아닌 줄에만 뜻이 있다.</summary>
    private static string FromSaved(decimal savedVat) => savedVat == 0m ? "exempt" : "taxable";

    private static string? Find(IEnumerable<ItemListModel>? items, string itemId)
        => items?.FirstOrDefault(i => string.Equals(i.ItemId, itemId, StringComparison.OrdinalIgnoreCase))?.TaxType;
}
