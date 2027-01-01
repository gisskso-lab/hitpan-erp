using System;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

// 매입 · 매입반품이 품목의 집 계정에 적히는지 — 결함 46
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Fact(DisplayName = "결함 46 자재 매입 확정 → 반품 → 반품 취소 — 원재료로 들어오고 원재료에서 나가고 다시 돌아옴")]
    public async Task MaterialReceipt_Return_Cancel_StaysInRawMaterials()
    {
        await using var w = await World.OpenAsync(_fx, nameof(MaterialReceipt_Return_Cancel_StaysInRawMaterials));
        if (w is null) return;
        var item = await CommonJournalGateTests.InsertItemAsync(w.Db, w.T, "material");
        var (receipt, _) = await w.ReceiptAsync(item, 10m, w.Main);
        await w.Purchase.ConfirmReceiptAsync(receipt, new HitPan.Application.DTOs.Purchase.ConfirmReceiptRequest());
        Assert.Equal("14600:1000.00:0.00|17600:100.00:0.00|23200:0.00:1100.00", await w.EntryAsync(receipt, "purchase"));

        var ret = await w.CreateReturnAsync(receipt, (item, 4m, w.Main));
        await w.Purchase.ConfirmPurchaseReturnAsync(ret, w.T, null);
        Assert.Equal("14600:0.00:400.00|17600:0.00:40.00|23200:440.00:0.00", await w.EntryAsync(ret, "purchase_return"));

        await w.Purchase.CancelPurchaseReturnAsync(ret, w.T, null);
        Assert.Equal("14600:400.00:0.00|17600:40.00:0.00|23200:0.00:440.00", await w.EntryAsync(ret, "purchase_return_cancel"));
    }

    [Fact(DisplayName = "결함 46 옛 매입(자재가 상품매입에 적힘)의 반품 — 상품매입에서 빠지고 원재료는 그대로")]
    public async Task OldMaterialReceipt_Return_LeavesPurchaseCost()
    {
        await using var w = await World.OpenAsync(_fx, nameof(OldMaterialReceipt_Return_LeavesPurchaseCost));
        if (w is null) return;
        var item = await CommonJournalGateTests.InsertItemAsync(w.Db, w.T, "material");
        await w.StockAsync(item, w.Main, 10m);
        var receipt = await w.ConfirmedReceiptAsync(item, 10m, w.Main);
        var entry = Guid.NewGuid().ToString();
        await w.Db.ExecuteAsync("""
            INSERT INTO journal_entries (entry_id, tenant_id, entry_no, entry_date, ym, description, source_type, source_id, is_confirmed)
            VALUES (@E, @T, 'JE-OLD', @Day, '2026-11', '옛 매입', 'purchase', @R, 1);
            INSERT INTO journal_lines (entry_id, tenant_id, account_code, debit_amount, credit_amount, partner_id, memo)
            VALUES (@E, @T, '50100', 1000, 0, @Partner, ''), (@E, @T, '17600', 100, 0, @Partner, ''), (@E, @T, '23200', 0, 1100, @Partner, '');
            """, new { E = entry, w.T, Day, R = receipt, w.Partner });

        var ret = await w.CreateReturnAsync(receipt, (item, 4m, w.Main));
        await w.Purchase.ConfirmPurchaseReturnAsync(ret, w.T, null);
        Assert.Equal("17600:0.00:40.00|23200:440.00:0.00|50100:0.00:400.00", await w.EntryAsync(ret, "purchase_return"));
    }

    private sealed partial class World
    {
        /// <summary>그 전표 분개의 줄 — 계정 차례로 「계정:차변:대변」.</summary>
        public Task<string?> EntryAsync(string sourceId, string sourceType) => Db.ExecuteScalarAsync<string?>("""
            SELECT GROUP_CONCAT(CONCAT(l.account_code, ':', l.debit_amount, ':', l.credit_amount) ORDER BY l.account_code SEPARATOR '|')
              FROM journal_lines l JOIN journal_entries e ON e.entry_id = l.entry_id AND e.tenant_id = l.tenant_id
             WHERE e.tenant_id = @T AND e.source_id = @Id AND e.source_type = @Type
            """, new { T, Id = sourceId, Type = sourceType });
    }
}
