using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Purchase;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>DC-786 — 바로 매입은 화면이 보낸 저장 번호로 같은 저장을 알아본다. 두 번 와도 매입 한 장, 발주서 한 장이다.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    // 화면이 이 글을 알아보고 「저장되지 않았습니다」를 붙이지 않는다. 서버의 글과 한 글자도 다르면 안 된다.
    private const string AlreadySaved = HitPan.Web.Services.ApiErrorText.AlreadySavedText;

    [Theory(DisplayName = "DC-786 저장 번호 — 같은 번호로 다시 저장하면 「이미 저장한 전표」. 대문자 · 중괄호 · 하이픈 없는 꼴도 같은 번호. 매입 한 장, 발주서 한 장")]
    [InlineData("그대로")]
    [InlineData("대문자")]
    [InlineData("중괄호")]
    [InlineData("하이픈 없음")]
    public async Task SaveKey_Twice_OneDocument(string form)
    {
        await using var w = await World.OpenAsync(_fx, nameof(SaveKey_Twice_OneDocument));
        if (w is null) return;
        var (item, key) = (await w.ItemAsync(), Guid.NewGuid());
        await w.BuyWithKeyAsync(key.ToString(), item);

        var again = form switch { "대문자" => key.ToString().ToUpperInvariant(), "중괄호" => key.ToString("B"), "하이픈 없음" => key.ToString("N"), _ => key.ToString() };
        Assert.Equal(AlreadySaved, (await Rejects(() => w.BuyWithKeyAsync(again, item))).Message);

        Assert.Equal((1, 1, 0m), await w.OrderedAsync(w.Partner));
        Assert.Equal(1, await w.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM purchase_receipt_items WHERE tenant_id = @T", new { w.T }));
        Assert.Equal(1, await w.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM purchase_order_items WHERE tenant_id = @T", new { w.T }));
    }

    [Fact(DisplayName = "DC-786 저장 번호 — 같은 저장이 동시에 넷 와도 하나만 저장되고 나머지는 거절. 매입 한 장, 발주서 한 장")]
    public async Task SaveKey_AtOnce_OneDocument()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SaveKey_AtOnce_OneDocument));
        if (w is null) return;
        var (item, key) = (await w.ItemAsync(), Guid.NewGuid().ToString());

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => Record.ExceptionAsync(() => w.BuyApartAsync(r => r.SaveKey = key, item)))));   // 연결은 저마다 하나씩이라 헌법 #16 과 무관

        Assert.Single(results, e => e is null);
        Assert.All(results.Where(e => e is not null), e => Assert.Equal(AlreadySaved, Assert.IsType<InvalidOperationException>(e).Message));
        Assert.Equal((1, 1, 0m), await w.OrderedAsync(w.Partner));
    }

    [Fact(DisplayName = "DC-786 저장 번호 — 번호 꼴이 아니면 거절하고 0장. 비어 있으면 서버가 지어 저장. 지운 뒤 새 번호로 다시 저장하면 됨")]
    public async Task SaveKey_BadBlankAndAfterDelete()
    {
        await using var w = await World.OpenAsync(_fx, nameof(SaveKey_BadBlankAndAfterDelete));
        if (w is null) return;
        var item = await w.ItemAsync();

        Assert.Contains("다시 저장해 주세요", (await Rejects(() => w.BuyWithKeyAsync("1 OR 1", item))).Message);
        Assert.Equal(0, await w.Db.ExecuteScalarAsync<int>("SELECT (SELECT COUNT(*) FROM purchase_receipts WHERE tenant_id = @T) + (SELECT COUNT(*) FROM purchase_orders WHERE tenant_id = @T)", new { w.T }));

        await w.BuyWithKeyAsync(" ", item);
        var receipt = await w.BuyWithKeyAsync(Guid.NewGuid().ToString(), item);
        await w.Purchase.DeletePurchaseReceiptAsync(receipt, w.T);
        await w.BuyWithKeyAsync(Guid.NewGuid().ToString(), item);
        Assert.Equal((3, 2, 0m), await w.OrderedAsync(w.Partner));   // 지운 매입의 발주서는 지운 표시로 남는다
        Assert.Equal(1, await w.Db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM purchase_orders WHERE tenant_id = @T AND is_deleted = 1", new { w.T }));
    }

    [Fact(DisplayName = "DC-786 저장 번호 — 화면의 새 전표와 복사본은 번호가 저마다 다르다")]
    public void SaveKey_NewForEachDraft()
    {
        var draft = new HitPan.Web.Models.DeliveryDraftModel();
        var first = draft.SaveKey;
        draft.ResetForCopy();
        Assert.Equal(3, new HashSet<string> { first, draft.SaveKey, new HitPan.Web.Models.DeliveryDraftModel().SaveKey }.Count);
        Assert.True(Guid.TryParse(first, out _));
    }

    private sealed partial class World
    {
        public Task<string> BuyWithKeyAsync(string? key, string item) => Purchase.CreateReceiptAsync(KeyedReceipt(key, item));

        private CreateReceiptRequest KeyedReceipt(string? key, string item) => new()
        {
            SaveKey = key, PartnerId = Partner, ReceiptDate = Day, Items = BuyLines([(item, 1m, null)]),
        };
    }
}
