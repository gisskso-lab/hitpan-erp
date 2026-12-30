using HitPan.Web.Helpers;
using HitPan.Web.Models;

namespace HitPan.Web.Services;

/// <summary>
/// 20261230 결함 77 · 79 · 87 — 전표 목록을 엑셀과 카드 숫자로 옮기는 셈을 한 곳에 둔다.
/// 화면 표와 엑셀이 같은 자료 · 같은 열 · 같은 글자를 쓰게 하려고 화면에서 떼어 냈다.
/// </summary>
public static class VoucherSheets
{
    // ── 결함 77 — 「전표별」 엑셀. 열 차례는 화면 표와 같다 ──

    public static readonly IReadOnlyList<string> PurchaseReceiptHeaders =
        new[] { "일자", "매입전표", "업체", "작성자", "상태", "반품전표", "공급가액", "부가세", "합계" };

    public static List<IReadOnlyList<object?>> PurchaseReceiptRows(IEnumerable<PurchaseReceiptListItem> docs)
        => docs.Select(r => (IReadOnlyList<object?>)new object?[]
        {
            r.ReceiptDate.ToString("yyyy-MM-dd"), r.ReceiptNo, r.PartnerName, r.CreatedByName ?? "",
            r.ReturnStatus == "confirmed" ? "반품" : StatusLabel.PurchaseReceipt(r.Status),
            string.IsNullOrWhiteSpace(r.ReturnNos) ? "-" : r.ReturnNos,
            r.SupplyAmount, r.VatAmount, r.TotalAmount,
        }).ToList();

    public static readonly IReadOnlyList<string> PurchaseReturnHeaders =
        new[] { "일자", "반품전표", "원 매입전표", "업체", "작성자", "상태", "공급가액", "부가세", "합계" };

    public static List<IReadOnlyList<object?>> PurchaseReturnRows(IEnumerable<PurchaseReturnListItem> docs)
        => docs.Select(r => (IReadOnlyList<object?>)new object?[]
        {
            r.ReturnDate.ToString("yyyy-MM-dd"), r.ReturnNo,
            string.IsNullOrWhiteSpace(r.ReceiptNo) ? "직접작성" : r.ReceiptNo,
            r.PartnerName, r.CreatedByName ?? "", StatusLabel.Document(r.Status),
            r.TotalAmount, r.VatAmount, r.TotalAmount + r.VatAmount,
        }).ToList();

    // ── 결함 79 — 매입매출장 카드. 반품 줄은 이미 음수로 오므로 더하면 뺀 값이 된다 ──

    public static decimal LedgerSales(IEnumerable<PurchaseSalesLedgerModel> rows)
        => rows.Where(x => x.DocType is "매출" or "매출반품").Sum(x => x.TotalAmount);

    public static decimal LedgerPurchase(IEnumerable<PurchaseSalesLedgerModel> rows)
        => rows.Where(x => x.DocType is "매입" or "매입반품").Sum(x => x.TotalAmount);

    // ── 결함 87 — 판매 목록의 반품 줄. 서버가 주는 반품 금액은 공급가라서 판매 줄처럼 부가세를 더해 음수로 보인다 ──

    public static decimal ReturnRowTotal(decimal supply, decimal vat) => -(Math.Abs(supply) + Math.Abs(vat));
}
