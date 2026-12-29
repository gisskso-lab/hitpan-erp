using System;
using System.Collections.Generic;
using System.Linq;
using HitPan.Web.Models;
using HitPan.Web.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261229 결함 41 · 42 · 34 — 판매를 확정하거나 반품을 연 뒤 화면이 묻고 알리는 것. DB 를 쓰지 않는다.</summary>
public sealed partial class SaleConfirmFollowUpTests
{
    [Fact(DisplayName = "결함 41 확정된 건과 재고가 모자라 실패한 건의 후보를 묻고, 다른 까닭으로 실패한 건은 안 물음")]
    public void AutoOrder_AsksForConfirmedAndShortage()
    {
        var response = new BulkConfirmApiResponse
        {
            Success = new List<string> { "A", "B" },
            Failed = new List<BulkConfirmFailedItem>
            {
                new() { Id = "C", Reason = "재고가 부족합니다." },
                new() { Id = "D", Reason = "마감된 기간입니다." },
                new() { Id = null, Reason = "재고가 부족합니다." },
            },
        };
        Assert.Equal(new[] { "A", "B", "C" }, AutoOrderPrompt.TargetIds(response));
        Assert.Equal(new[] { "C" }, AutoOrderPrompt.StockShortageIds(response));
    }

    [Fact(DisplayName = "결함 41 두 전표에 같은 품목이 있어도 한 번만 묻고 한 번만 발주함")]
    public void AutoOrder_MergesSameItem()
    {
        static AutoOrderCandidateModel C(string id, string reason) => new() { ItemId = id, ItemName = "상품" + id, Reason = reason };
        var merged = AutoOrderPrompt.Merge(new[]
        {
            new[] { C("1", "below_safety"), C("2", "out_of_stock") },
            new[] { C("2", "out_of_stock"), C("3", "below_safety") },
        });

        Assert.Equal(new[] { "1", "2", "3" }, merged.Select(x => x.ItemId));
        var text = AutoOrderPrompt.BuildText(merged);
        Assert.Contains("재고가 없는 품목: 1건", text);
        Assert.Contains("안전재고 이하 품목: 2건", text);
        Assert.DoesNotContain("확정 실패", text);
        Assert.Contains("확정 실패한 거래명세서 1건", AutoOrderPrompt.BuildText(merged, 1));
    }
}
