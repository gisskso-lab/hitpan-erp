using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using HitPan.Application.Services;
using HitPan.Web.Models;
using HitPan.Web.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결함 77 · 79 · 86 · 87 — 「전표별」 엑셀, 매입매출장 카드, 엑셀 합계 줄, 판매 목록의 반품 줄.</summary>
public class ReportSheetRuleGateTests
{
    private static string Root()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "src"))) dir = Directory.GetParent(dir)?.FullName;
        return dir ?? throw new DirectoryNotFoundException("src");
    }

    private static string Page(string path) => File.ReadAllText(Path.Combine(Root(), "src", "HitPan.Web", path.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>그 열에 10 과 20 을 넣어 만든 엑셀의 합계 줄에 합계가 붙는가.</summary>
    private static bool Totals(string header)
    {
        var bytes = new ExcelExportService().GenerateGridExcel("자료", new[] { "이름", header },
            new List<IReadOnlyList<object?>> { new object?[] { "가", 10m }, new object?[] { "나", 20m } }, null);
        using var wb = new XLWorkbook(new MemoryStream(bytes));
        var ws = wb.Worksheet(1);
        var last = ws.LastRowUsed()!.RowNumber();
        return ws.Cell(last, 2).HasFormula;
    }

    [Fact(DisplayName = "결함 76 판매 · 매입 현황 식에 「취소가 아닌 것」이 0곳 — 재고 쪽 셋은 다른 묶음")]
    public void SalesPurchaseReports_HaveNoNotCancelled()
    {
        var names = typeof(ReportService).GetFields(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            .Where(f => f.IsLiteral && Regex.IsMatch(f.Name, "^(SALES_|RANKING_|STATS_|PROFIT_|PR_|PRR_|PRSTATS_)")).Select(f => f.Name).ToList();
        Assert.Equal(11 + 5 + 8 + 5 + 7 + 5 + 8, names.Count);
        Assert.All(names, n => Assert.DoesNotContain("status <>", ReportSql.Of(n), StringComparison.Ordinal));
        Assert.All(names.Where(n => Regex.IsMatch(n, "^(RANKING_|STATS_)")), n => Assert.Contains("UNION ALL", ReportSql.Of(n), StringComparison.Ordinal));
        Assert.All(names.Where(n => n.StartsWith("SALES_", StringComparison.Ordinal) && n is not ("SALES_RETURN" or "SALES_TOTAL_INCLUDING_RETURN")),
            n => Assert.DoesNotContain("sales_returns", ReportSql.Of(n), StringComparison.Ordinal));
    }

    // ── 결함 86 ─────────────────────────────────────────────────────

    [Theory(DisplayName = "결함 86 합계줄 — 이익률 · 전환률 · 단가 · 순위는 비움")]
    [InlineData("이익률")]
    [InlineData("이익률(%)")]
    [InlineData("전환률(%)")]
    [InlineData("할인율")]
    [InlineData("비중 (%)")]
    [InlineData("최저단가")]
    [InlineData("판매단가")]
    [InlineData("단가(원)")]
    [InlineData("순위")]
    public void Totals_AreBlank(string header) => Assert.False(Totals(header), header);

    [Theory(DisplayName = "결함 86 합계줄_금액수량건수_더함 · 비율 아닌 낱말(효율등급 · 율무 수량 · 단가차액)은 안 걸림")]
    [InlineData("공급가액")]
    [InlineData("수량")]
    [InlineData("건수")]
    [InlineData("당기 건수")]
    [InlineData("합계")]
    [InlineData("효율등급")]
    [InlineData("율무 수량")]
    [InlineData("단가차액")]
    [InlineData("순위변동 건수")]
    public void Totals_AreAdded(string header) => Assert.True(Totals(header), header);

    /// <summary>표를 내보내는 화면이 쓰는 열 이름 전부. 새 열이 생기면 여기서 빨강이 되니, 더할 열인지 비울 열인지 정해서 넣는다.</summary>
    private static readonly string[] Added =
    {
        "건수", "견적건수", "판매건수", "당기 건수", "전년 건수", "수량", "미납품수량", "수주수량", "납품수량", "미입고수량", "발주수량", "입고수량", "부족수량",
        "안전재고", "진행중미입고",
        "공급가액", "공급가", "부가세", "합계", "견적금액", "판매금액", "미납품금액", "미입고금액", "당기 매출", "전년 매출", "당기 매입", "전년 매입", "증감액",
        "입금", "출금", "수금액", "지급액", "미수금", "미지급금", "0~30일", "31~60일", "61~90일", "90일+", "전표에 안 붙은 수금 · 반품", "전표에 안 붙은 지급 · 반품",
        "매출", "매입", "매출총이익", "경비", "급여", "순이익", "원가", "이익", "여신한도", "연체일수",
    };

    private static readonly string[] Blank =
    {
        "이익률", "이익률(%)", "전환률(%)", "최저단가", "최고단가", "평균단가", "판매단가", "순위",   // 결함 86
        "잔액", "현재고", "누적수량",                                                              // 앞부터 비우던 것
    };

    private static readonly string[] Text =
    {
        "일자", "수금일", "지급일", "납기일", "월", "기간", "구분", "적요", "거래처", "업체", "업체명", "품명", "품목", "품목 / 업체", "사원명", "사원", "지역", "품목 (월)", "업체 (월)", "사원 (월)", "지역 (월)", "수금수단", "지급수단",
        "참조 전표", "비고", "메모", "연체", "전표번호", "매입전표", "반품전표", "원 매입전표", "작성자", "담당자", "상태", "코드", "상품명", "유형", "규격", "단위", "등급", "사용",
        "출고창고", "입고창고", "무슨 돈",
    };

    [Fact(DisplayName = "결함 86 엑셀을 내보내는 모든 화면의 열 — 더할 열 · 비울 열 · 글자 열이 표와 같다")]
    public void EveryExportedColumn_IsClassified()
    {
        var web = Path.Combine(Root(), "src", "HitPan.Web");
        var found = new SortedSet<string>(StringComparer.Ordinal);
        var pages = 0;
        foreach (var file in Directory.EnumerateFiles(web, "*.razor*", SearchOption.AllDirectories).Where(f => !Regex.IsMatch(f, @"[\\/](bin|obj)[\\/]")))
        {
            var s = File.ReadAllText(file);
            if (!s.Contains("GridExport.ExportExcelAsync(", StringComparison.Ordinal)) continue;
            pages++;
            foreach (Match m in Regex.Matches(s, @"(?:var \w*[hH]eaders =|[hH]eaders\.Add(?:Range)?\(|string Get\w+Header\(\) =>)(.*?);", RegexOptions.Singleline))
                foreach (Match q in Regex.Matches(m.Groups[1].Value, "\"([^\"]*)\""))
                    if (Regex.IsMatch(q.Groups[1].Value, @"[가-힣]|^\d")) found.Add(q.Groups[1].Value);
        }
        found.UnionWith(VoucherSheets.PurchaseReceiptHeaders);
        found.UnionWith(VoucherSheets.PurchaseReturnHeaders);

        Assert.True(pages >= 17, $"내보내는 화면을 {pages}곳만 찾았다");
        var known = Added.Concat(Blank).Concat(Text).ToHashSet(StringComparer.Ordinal);
        Assert.True(found.All(known.Contains), "표에 없는 열: " + string.Join(", ", found.Where(f => !known.Contains(f))));
        Assert.True(known.All(found.Contains), "이제 안 쓰는 열: " + string.Join(", ", known.Where(k => !found.Contains(k))));
        var wrong = Added.Where(h => !Totals(h)).Select(h => h + " 비었음").Concat(Blank.Where(Totals).Select(h => h + " 더해짐")).ToList();
        Assert.True(wrong.Count == 0, string.Join(", ", wrong));
    }

    // ── 결함 77 ─────────────────────────────────────────────────────

    [Fact(DisplayName = "결함 77 전표별_엑셀은_전표줄 — 매입 전표 3장이면 3줄, 화면과 같은 글자")]
    public void PurchaseDocRows_MatchScreen()
    {
        var rows = VoucherSheets.PurchaseReceiptRows(new[]
        {
            new PurchaseReceiptListItem { ReceiptDate = new(2026, 11, 1), ReceiptNo = "매-1", PartnerName = "가", Status = "confirmed", SupplyAmount = 100m, VatAmount = 10m, TotalAmount = 110m },
            new PurchaseReceiptListItem { ReceiptDate = new(2026, 11, 2), ReceiptNo = "매-2", PartnerName = "가", Status = "confirmed", ReturnStatus = "confirmed", ReturnNos = "반-1", CreatedByName = "김사원", SupplyAmount = 200m, VatAmount = 20m, TotalAmount = 220m },
            new PurchaseReceiptListItem { ReceiptDate = new(2026, 11, 3), ReceiptNo = "매-3", PartnerName = "나", Status = "draft", SupplyAmount = 300m, VatAmount = 30m, TotalAmount = 330m },
        });
        Assert.Equal(3, rows.Count);
        Assert.Equal(new object?[] { "2026-11-02", "매-2", "가", "김사원", "반품", "반-1", 200m, 20m, 220m }, rows[1]);
        Assert.Equal(new object?[] { "2026-11-03", "매-3", "나", "", "임시저장", "-", 300m, 30m, 330m }, rows[2]);
        Assert.All(rows, r => Assert.Equal(VoucherSheets.PurchaseReceiptHeaders.Count, r.Count));
    }

    [Fact(DisplayName = "결함 77 전표별_엑셀은_전표줄 — 반품 전표, 합계 = 공급가액 + 부가세")]
    public void ReturnDocRows_MatchScreen()
    {
        var rows = VoucherSheets.PurchaseReturnRows(new[]
        {
            new PurchaseReturnListItem { ReturnDate = new(2026, 11, 4), ReturnNo = "반-1", ReceiptNo = "매-2", PartnerName = "가", Status = "confirmed", TotalAmount = 1_800m, VatAmount = 180m },
            new PurchaseReturnListItem { ReturnDate = new(2026, 11, 5), ReturnNo = "반-2", PartnerName = "나", Status = "draft", TotalAmount = 100m, VatAmount = 10m },
        });
        Assert.Equal(new object?[] { "2026-11-04", "반-1", "매-2", "가", "", "확정", 1_800m, 180m, 1_980m }, rows[0]);
        Assert.Equal("직접작성", rows[1][2]);
        Assert.All(rows, r => Assert.Equal(VoucherSheets.PurchaseReturnHeaders.Count, r.Count));
    }

    [Theory(DisplayName = "결함 77 화면 — 「전표별」이면 엑셀과 건수가 전표 줄에서 나오고, 열 이름이 화면 표와 같은 차례")]
    [InlineData("Pages/Purchase/PurchaseStatusPage.razor", "PurchaseReceiptHeaders", "PurchaseReceiptRows")]
    [InlineData("Pages/Purchase/ReturnStatusPage.razor", "PurchaseReturnHeaders", "PurchaseReturnRows")]
    public void DocView_ExportsDocRows(string path, string headers, string rows)
    {
        var s = Page(path);
        var export = s[s.IndexOf("private async Task ExportExcelAsync()", StringComparison.Ordinal)..];
        var branch = export.IndexOf("if (_viewType == \"doc\")", StringComparison.Ordinal);
        Assert.True(branch > 0 && branch < export.IndexOf("_reportData", StringComparison.Ordinal), "전표별 갈래가 먼저여야 한다");
        Assert.Contains($"VoucherSheets.{headers}, VoucherSheets.{rows}(_docRows)", export, StringComparison.Ordinal);
        Assert.Contains("_viewType == \"doc\" ? _docRows.Count : _reportData.Count", s, StringComparison.Ordinal);

        var table = s[s.IndexOf("Items=\"_docRows\"", StringComparison.Ordinal)..];
        table = table[..table.IndexOf("</HeaderContent>", StringComparison.Ordinal)];
        var expected = headers == "PurchaseReceiptHeaders" ? VoucherSheets.PurchaseReceiptHeaders : VoucherSheets.PurchaseReturnHeaders;
        Assert.Equal(expected, Regex.Matches(table, "<MudTh[^>]*>([^<]+)</MudTh>").Select(m => m.Groups[1].Value));
    }

    // ── 결함 79 · 87 ────────────────────────────────────────────────

    [Fact(DisplayName = "결함 79 매입매출장_카드_반품뺌 — 110,000 과 반품 −22,000 이면 88,000")]
    public void LedgerCards_NetOfReturns()
    {
        var rows = new[]
        {
            new PurchaseSalesLedgerModel { DocType = "매출", TotalAmount = 110_000m }, new PurchaseSalesLedgerModel { DocType = "매출반품", TotalAmount = -22_000m },
            new PurchaseSalesLedgerModel { DocType = "매입", TotalAmount = 55_000m }, new PurchaseSalesLedgerModel { DocType = "매입반품", TotalAmount = -5_500m },
        };
        Assert.Equal((88_000m, 49_500m), (VoucherSheets.LedgerSales(rows), VoucherSheets.LedgerPurchase(rows)));
        var page = Page("Pages/Finance/PurchaseSalesLedgerPage.razor");
        Assert.Contains("VoucherSheets.LedgerSales(_items)", page, StringComparison.Ordinal);
        Assert.Contains("VoucherSheets.LedgerPurchase(_items)", page, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "결함 87 판매목록_반품금액_부가세포함 — 1,800 + 180 이면 −1,980")]
    public void SalesList_ReturnRow_IncludesVat()
    {
        Assert.Equal(-1_980m, VoucherSheets.ReturnRowTotal(1_800m, 180m));
        Assert.Equal(-1_980m, VoucherSheets.ReturnRowTotal(-1_800m, -180m));
        Assert.Contains("TotalAmount = VoucherSheets.ReturnRowTotal(r.TotalAmount, r.VatAmount)", Page("Components/Sales/SalesListDialog.razor"), StringComparison.Ordinal);
    }

    // ── 결함 83 · 84 · 85 화면 ──────────────────────────────────────

    [Fact(DisplayName = "결함 84 부가세 엑셀 — 과세 · 면세 · 경비 · 합계 줄이 화면 표와 같은 자료에서 나온다")]
    public void VatSheet_SameRowsAsScreen()
    {
        var csv = VatSheet.Csv(new VatSummaryModel
        {
            Period = "2026년 하반기", SalesCount = 3, SalesTaxableSupply = 80_000m, SalesExemptSupply = 5_000m, SalesSupply = 85_000m, SalesVat = 8_000m,
            PurchaseCount = 4, PurchaseTaxableSupply = 90_000m, PurchaseExemptSupply = 4_000m, PurchaseSupply = 94_000m, PurchaseSlipVat = 9_000m,
            ExpenseVat = 9_000m, ExpenseVatCount = 2, PurchaseVat = 18_000m, NetVat = -10_000m,
        }, new DateTime(2026, 12, 30, 9, 0, 0)).ReplaceLineEndings("\n");
        Assert.Contains("""
            구분,건수,공급가액,세액
            매출 과세,,80000,8000
            매출 면세,,5000,0
            매출 합계,3,85000,8000
            매입 과세,,90000,9000
            매입 면세,,4000,0
            매입 경비 부가세(접대비 제외),2,,9000
            매입 합계,4,94000,18000

            환급세액,10000
            """.ReplaceLineEndings("\n"), csv, StringComparison.Ordinal);

        var page = Page("Pages/Finance/VatReportPage.razor");
        foreach (var call in new[] { "VatSheet.Sales(_vat)", "VatSheet.Purchase(_vat)", "VatSheet.Csv(_vat, " }) Assert.Contains(call, page, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"부가가치세법|제\s*\d+\s*조", page + csv);
    }

    [Fact(DisplayName = "결함 83 손익 화면 — 급여가 카드 · 표 · 엑셀에 있고, 장부에 없는 건수와 「확인하지 못함」을 가른다 · 결함 85 회계장부의 「준비 중」 글이 없다")]
    public void ProfitAndLedgerPages_TellTheTruth()
    {
        var profit = Page("Pages/Finance/ProfitPage.razor");
        Assert.Equal(3, Regex.Matches(profit, @"\.PayrollAmount").Count);
        Assert.Contains("\"경비\", \"급여\", \"순이익\"", profit, StringComparison.Ordinal);
        Assert.Contains("_unposted is null", profit, StringComparison.Ordinal);
        Assert.Contains("_unposted is { Count: > 0 }", profit, StringComparison.Ordinal);
        foreach (var page in new[] { profit, Page("Pages/Finance/TrialBalancePage.razor") })
            Assert.Contains("승인하거나 지급했는데 장부에 적히지 않은 것이", page, StringComparison.Ordinal);
        Assert.DoesNotContain("준비 중", Page("Pages/Finance/TrialBalancePage.razor"), StringComparison.Ordinal);
    }

    [Fact(DisplayName = "결함 83 · 85 서버가 준 「옮겨 온 경비」 · 「못 읽음」을 화면 모델이 받고 화면이 건수와 따로 보인다")]
    public void ProfitAndLedgerPages_ShowMigratedAndFailed()
    {
        var web = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        T Through<T>(object dto) => System.Text.Json.JsonSerializer.Deserialize<T>(System.Text.Json.JsonSerializer.Serialize(dto, web), web)!;
        Assert.True(Through<UnpostedSummaryModel>(new HitPan.Application.DTOs.Approval.UnpostedSummaryDto { HasMigratedExpense = true }).HasMigratedExpense);
        Assert.True(Through<TrialBalanceModel>(new HitPan.Application.DTOs.Approval.TrialBalanceDto { UnpostedCheckFailed = true }).UnpostedCheckFailed);

        // 앞의 건수 안내(else if)에 묶이지 않은 별도의 @if 여야 둘 다 보인다.
        Assert.Matches(@"\n@if \(_unposted is \{ HasMigratedExpense: true \}\)\s*\{\s*<MudAlert[^>]*>\s*이전 프로그램에서 옮겨 온 경비는 손익에 들어 있지 않습니다\. 이 해의 순이익이 실제보다 커 보일 수 있습니다\.\s*</MudAlert>", Page("Pages/Finance/ProfitPage.razor"));
        Assert.Matches(@"@if \(_data\.UnpostedCheckFailed\)\s*\{\s*<MudAlert[^>]*>\s*장부에 적히지 않은 것이 있는지 확인하지 못했습니다\.", Page("Pages/Finance/TrialBalancePage.razor"));
    }

    [Fact(DisplayName = "결함 83 손익 화면 — 손익을 읽은 바로 뒤에 한 번 그리고, 앞 해의 안내를 남기지 않은 채 건수를 읽는다")]
    public void ProfitPage_DrawsBeforeNotice()
    {
        var page = Page("Pages/Finance/ProfitPage.razor");
        var load = page[page.IndexOf("private async Task LoadAsync()", StringComparison.Ordinal)..page.IndexOf("private async Task ExportExcelAsync()", StringComparison.Ordinal)];
        Assert.Matches(@"(?s)FinSvc\.GetProfitAsync\(.*_unposted = null;.*_loaded = false;.*StateHasChanged\(\);.*FinSvc\.GetProfitUnpostedAsync\(.*_loaded = true;.*StateHasChanged\(\);", load);
    }
}
