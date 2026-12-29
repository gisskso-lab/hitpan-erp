using HitPan.Web.Models;

namespace HitPan.Web.Services;

/// <summary>마이너스 계산서를 내기 전에 보여 주는 글(20261229 결함 34).</summary>
public static class CreditNoteText
{
    /// <summary>금액은 저장된 반품의 것이다 — 계산서도 저장된 금액으로 나간다.</summary>
    public static string Confirm(SalesReturnDetailModel detail)
    {
        var supply = -Math.Abs(detail.TotalAmount);
        var vat = -Math.Abs(detail.VatAmount);
        return $"반품 전표 {detail.ReturnNo} 의 마이너스 계산서를 냅니다.\n\n"
            + $"공급가액 {supply:#,0}원 · 부가세 {vat:#,0}원 · 합계 {supply + vat:#,0}원\n"
            + (string.IsNullOrWhiteSpace(detail.SourceInvoiceNo)
                ? "원 계산서가 없습니다. 그래도 내시겠습니까?"
                : $"원 계산서: {detail.SourceInvoiceNo}");
    }
}
