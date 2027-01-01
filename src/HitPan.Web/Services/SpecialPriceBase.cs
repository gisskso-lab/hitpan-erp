using HitPan.Web.Models;

namespace HitPan.Web.Services;

/// <summary>업체 특별단가 화면의 표준단가 칸에 넣을 값(D9 4번). 서버 목록(<c>PartnerService.GetSpecialPricesAsync</c>)과 같은 규칙이다.</summary>
public static class SpecialPriceBase
{
    /// <summary>표준단가 칸에 판매단가를 보이는 줄인가 — 완제품이고 할인이며 매입처가 아닐 때.</summary>
    public static bool UsesSalePrice(bool isBomProduct, string? priceType, string? partnerType)
        => isBomProduct && priceType == "discount"
           && !string.Equals(partnerType?.Trim(), "supplier", StringComparison.OrdinalIgnoreCase);

    /// <summary>품목을 고르거나 단가유형을 바꿀 때 넣을 값. 완제품 할인은 판매단가가 0이어도 0 그대로다.</summary>
    public static decimal Of(ItemListModel item, string? priceType, string? partnerType)
        => UsesSalePrice(item.IsBomProduct, priceType, partnerType) || item.StandardPrice <= 0m
            ? item.SalePrice
            : item.StandardPrice;
}
