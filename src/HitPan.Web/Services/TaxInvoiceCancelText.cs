namespace HitPan.Web.Services;

/// <summary>계산서를 취소하기 전에 보여 주는 글(D9 1번). 고객이 홈택스에서 직접 발행한 것은 히트판이 모르므로 사람에게 알린다.</summary>
public static class TaxInvoiceCancelText
{
    /// <param name="isCreditNote">취소할 것이 마이너스 계산서인가. 그때는 마이너스 계산서를 또 내라고 하지 않는다.</param>
    public static string Confirm(string invoiceNo, bool isCreditNote)
        => $"{invoiceNo} 계산서를 취소하시겠습니까? 취소 후에는 되돌릴 수 없습니다. "
           + (isCreditNote
               ? "홈택스에서 이미 발행했다면 취소하지 마세요."
               : "홈택스에서 이미 발행했다면 취소하지 말고 마이너스 계산서를 내세요.");
}
