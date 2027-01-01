using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Approval;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결함 83 · 84 — 손익의 매출 · 매입에서 반품을 빼는지, 부가세 신고자료가 과세와 면세를 나누는지.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Fact(DisplayName = "결함 83 손익_판매반품뺌 85,000 · 손익_매입반품_공급가만 94,000 · 부가세포함설정이면_양쪽다_포함 · 반품은 반품일의 달")]
    public async Task Profit_NetOfReturns()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Profit_NetOfReturns));
        if (w is null) return;
        await w.TaxedAndExemptAsync();
        async Task<ProfitSummaryDto> NovAsync() => (await w.Finance.GetProfitAsync(w.T, 2026)).Single(m => m.YearMonth == "202611");

        var nov = await NovAsync();
        Assert.Equal((85_000m, 94_000m, -9_000m, -9_000m), (nov.SalesAmount, nov.PurchaseAmount, nov.GrossProfit, nov.NetProfit));

        await w.Db.ExecuteAsync("INSERT INTO workflow_settings (setting_id, tenant_id, setting_key, setting_value, value_type, is_active) VALUES (UUID(), @T, 'finance.profit_basis', 'vat_included', 'string', 1)", new { w.T });
        nov = await NovAsync();
        Assert.Equal((93_000m, 103_000m), (nov.SalesAmount, nov.PurchaseAmount));

        // 12월에 돌려받으면 12월에서 빠진다
        await w.Db.ExecuteAsync("""
            UPDATE workflow_settings SET setting_value = 'supply' WHERE tenant_id = @T AND setting_key = 'finance.profit_basis';
            UPDATE sales_returns SET return_date = '2026-12-02' WHERE tenant_id = @T AND status = 'confirmed';
            UPDATE purchase_returns SET return_date = '2026-12-02' WHERE tenant_id = @T AND status = 'confirmed';
            """, new { w.T });
        nov = await NovAsync();
        var dec = (await w.Finance.GetProfitAsync(w.T, 2026)).Single(m => m.YearMonth == "202612");
        Assert.Equal((108_000m, 116_000m, -23_000m, -22_000m), (nov.SalesAmount, nov.PurchaseAmount, dec.SalesAmount, dec.PurchaseAmount));
    }

    [Fact(DisplayName = "결함 84 부가세_과세면세_나눔 — 면세 매출 5,000 · 면세 매입 4,000, 반품도 같은 규칙, 합계는_과세더하기면세")]
    public async Task Vat_SplitsExempt()
    {
        await using var w = await World.OpenAsync(_fx, nameof(Vat_SplitsExempt));
        if (w is null) return;
        await w.TaxedAndExemptAsync();

        var v = await w.Finance.GetVatSummaryAsync(w.T, 2026, 2);
        Assert.Equal((80_000m, 5_000m, 85_000m, 8_000m, 0), (v.SalesTaxableSupply, v.SalesExemptSupply, v.SalesSupply, v.SalesVat, v.SalesCount));
        Assert.Equal((90_000m, 4_000m, 94_000m, 9_000m, 0), (v.PurchaseTaxableSupply, v.PurchaseExemptSupply, v.PurchaseSupply, v.PurchaseVat, v.PurchaseCount));
        Assert.Equal((9_000m, 0m, -1_000m), (v.PurchaseSlipVat, v.ExpenseVat, v.NetVat));

        // 영세는 과세 쪽에 세액 0으로, 면세 상품이라도 세금이 적힌 줄은 과세로 남는다
        var zero = await w.ItemAsync(stock: 100m, taxType: "zero");
        await w.NoVatAsync("sales_deliver", (await w.SaleAtAsync(zero, 10m, Day, confirm: true)).DeliveryId);
        var (taxedLine, _) = await w.SaleAtAsync(await w.ItemAsync(stock: 100m, taxType: "exempt"), 20m, Day, confirm: true);   // 확정이 세금을 0으로 맞추므로 옛 전표처럼 다시 적는다
        await w.Db.ExecuteAsync("UPDATE sales_deliveries SET vat_amount = 200 WHERE delivery_id = @taxedLine; UPDATE sales_delivery_items SET vat_amount = 200 WHERE delivery_id = @taxedLine", new { taxedLine });
        v = await w.Finance.GetVatSummaryAsync(w.T, 2026, 2);
        Assert.Equal((83_000m, 5_000m, 88_000m, 8_200m), (v.SalesTaxableSupply, v.SalesExemptSupply, v.SalesSupply, v.SalesVat));
        Assert.Equal(v.SalesSupply, v.SalesTaxableSupply + v.SalesExemptSupply);
        Assert.Equal((0m, 0m, 0m), await FirstHalfAsync(w));
    }

    private static async Task<(decimal, decimal, decimal)> FirstHalfAsync(World w)
    {
        var v = await w.Finance.GetVatSummaryAsync(w.T, 2026, 1);
        return (v.SalesSupply, v.PurchaseSupply, v.SalesExemptSupply + v.PurchaseExemptSupply);
    }

    private sealed partial class World
    {
        /// <summary>
        /// 11월 자료. 판매 과세 100,000 − 반품 20,000, 면세 8,000 − 반품 3,000. 매입 과세 110,000 − 반품 20,000, 면세 6,000 − 반품 2,000.
        /// 저장만 한 면세 전표도 있다(세지 않는다).
        /// </summary>
        public async Task TaxedAndExemptAsync()
        {
            var taxed = await ItemAsync(stock: 5_000m);
            var exempt = await ItemAsync(stock: 5_000m, taxType: "exempt");

            var (d1, l1) = await SaleAtAsync(taxed, 1_000m, Day, confirm: true);
            await SalesReturnAtAsync(d1, taxed, l1, 200m, Day);
            var (d2, l2) = await SaleAtAsync(exempt, 80m, Day, confirm: true);
            await NoVatAsync("sales_deliver", d2);
            await NoVatAsync("sales_return", await SalesReturnAtAsync(d2, exempt, l2, 30m, Day));
            await NoVatAsync("sales_deliver", (await SaleAtAsync(exempt, 7m, Day, confirm: false)).DeliveryId);

            foreach (var (item, qty, back) in new[] { (taxed, 1_100m, 200m), (exempt, 60m, 20m) })
            {
                var (r, _) = await ReceiptAsync(item, qty, Main);
                await Purchase.ConfirmReceiptAsync(r, new HitPan.Application.DTOs.Purchase.ConfirmReceiptRequest());
                var ret = await CreateReturnAsync(r, (item, back, Main));
                await Purchase.ConfirmPurchaseReturnAsync(ret, T, "u");
                if (item != exempt) continue;
                await NoVatAsync("purchase_receipt", r);
                await NoVatAsync("purchase_return", ret);
            }
            await NoVatAsync("purchase_receipt", (await ReceiptAsync(exempt, 9m, Main)).ReceiptId);
        }

        /// <summary>전표와 그 줄의 부가세를 0으로 — 면세 · 영세 전표의 모양.</summary>
        public Task NoVatAsync(string kind, string id)
        {
            var (head, line, key) = kind switch
            {
                "sales_deliver" => ("sales_deliveries", "sales_delivery_items", "delivery_id"),
                "sales_return" => ("sales_returns", "sales_return_items", "return_id"),
                "purchase_receipt" => ("purchase_receipts", "purchase_receipt_items", "receipt_id"),
                _ => ("purchase_returns", "purchase_return_items", "return_id"),
            };
            return Db.ExecuteAsync($"UPDATE {head} SET vat_amount = 0 WHERE {key} = @id; UPDATE {line} SET vat_amount = 0 WHERE {key} = @id", new { id });
        }
    }
}
