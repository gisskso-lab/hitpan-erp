using HitPan.Contracts;

namespace HitPan.Web.Models;

/// <summary>서버에 저장된 줄 금액. 품목 · 수량 · 단가 · 할인율을 고치지 않은 동안에는 화면이 이 값을 그대로 보인다(20261230 D9 2번).</summary>
/// <remarks>
/// 옛 전표의 소수 세금, 앞선 설정으로 저장한 세금, 마지막 반품이 가져간 남은 세금은 화면에서 다시 셈하면 달라진다.
/// </remarks>
public sealed record SavedLineAmount(string ItemId, decimal Qty, decimal UnitPrice, decimal DiscountRate, decimal Supply, decimal Vat)
{
    /// <summary>저장된 금액이 지금 줄의 것인가. 공급가가 0원이면 다시 셈해도 같으므로 쓰지 않는다.</summary>
    public bool Fits(string itemId, decimal qty, decimal unitPrice, decimal discountRate = 0m) =>
        Supply != 0m && Qty == qty && UnitPrice == unitPrice && DiscountRate == discountRate
        && string.Equals(ItemId, itemId, StringComparison.OrdinalIgnoreCase);

    /// <summary>보일 세금. 면세 · 영세로 바뀐 품목은 0이고, 0으로 저장됐는데 과세인 품목은 다시 셈한다.</summary>
    public decimal VatFor(string? taxType, string mode) =>
        taxType is null ? Vat
        : !LineTax.IsTaxable(taxType) ? 0m
        : Vat != 0m ? Vat
        : LineTax.VatOf(Supply, taxType, mode);
}
