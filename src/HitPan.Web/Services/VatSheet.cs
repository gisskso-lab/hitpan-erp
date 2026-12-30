using System.Text;
using HitPan.Web.Models;

namespace HitPan.Web.Services;

/// <summary>
/// 20261230 결함 84 — 부가세 신고자료의 줄. 화면 표(인쇄 · PDF 는 화면을 그대로 찍는다)와 엑셀이 이 줄을 같이 쓴다.
/// </summary>
public static class VatSheet
{
    /// <summary>표 한 줄. 건수 · 공급가액이 없으면 그 칸을 비운다.</summary>
    public sealed record Row(string Label, int? Count, decimal? Supply, decimal Vat, bool IsTotal = false);

    public static List<Row> Sales(VatSummaryModel v) =>
    [
        new("과세", null, v.SalesTaxableSupply, v.SalesVat),
        new("면세", null, v.SalesExemptSupply, 0m),
        new("매출 합계", v.SalesCount, v.SalesSupply, v.SalesVat, IsTotal: true),
    ];

    /// <summary>공급가액 합계는 매입 전표의 것이고, 세액 합계에는 경비 부가세가 들어간다.</summary>
    public static List<Row> Purchase(VatSummaryModel v) =>
    [
        new("과세", null, v.PurchaseTaxableSupply, v.PurchaseSlipVat),
        new("면세", null, v.PurchaseExemptSupply, 0m),
        new("경비 부가세(접대비 제외)", v.ExpenseVatCount, null, v.ExpenseVat),
        new("매입 합계", v.PurchaseCount, v.PurchaseSupply, v.PurchaseVat, IsTotal: true),
    ];

    /// <summary>엑셀에서 여는 글자 파일(CSV)의 내용.</summary>
    public static string Csv(VatSummaryModel v, DateTime printedAt)
    {
        var csv = new StringBuilder();
        csv.AppendLine("부가세 신고자료");
        csv.AppendLine($"기간,{v.Period}");
        csv.AppendLine($"출력일,{printedAt:yyyy-MM-dd HH:mm}");
        csv.AppendLine();
        csv.AppendLine("구분,건수,공급가액,세액");
        foreach (var r in Sales(v)) csv.AppendLine(Line("매출", r));
        foreach (var r in Purchase(v)) csv.AppendLine(Line("매입", r));
        csv.AppendLine();
        csv.AppendLine($"{(v.NetVat >= 0 ? "납부세액" : "환급세액")},{Math.Abs(v.NetVat)}");
        return csv.ToString();
    }

    private static string Line(string side, Row r)
        => $"{(r.IsTotal ? r.Label : $"{side} {r.Label}")},{r.Count},{r.Supply},{r.Vat}";
}
