using HitPan.Web.Helpers;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 — 취소한 반품을 열면 취소로 보이고, 될 수 없는 단추([반품확정] · [삭제] · [저장])가 없는지. DB 를 쓰지 않는다.</summary>
public sealed class ReturnCanceledScreenGateTests
{
    [Theory(DisplayName = "반품 화면의 상태 — 취소한 반품(canceled)은 임시저장이 아니라 취소")]
    [InlineData("canceled", "Canceled")]
    [InlineData("Cancelled", "Canceled")]
    [InlineData("confirmed", "Confirmed")]
    [InlineData("draft", "Draft")]
    [InlineData(null, "Draft")]
    public void PageStatus(string? server, string page) => Assert.Equal(page, StatusLabel.ReturnPageStatus(server));

    [Fact(DisplayName = "반품 목록 · 반품현황의 상태 글도 취소 — 영어 canceled 가 보이지 않음")]
    public void ListLabel() => Assert.Equal("취소", StatusLabel.Document("canceled"));

    [Theory(DisplayName = "반품 화면 둘 — 서버 상태를 그 함수로 읽고, 취소한 반품이면 안내를 보이고 [저장] · [삭제]를 안 그림. [반품확정]은 임시저장일 때만")]
    [InlineData("Purchase", "ReturnPage", "@if (_status != \"Canceled\" && CanSaveReturn)", "@if (_status != \"Canceled\" && CanDeleteReturn)")]
    [InlineData("Sales", "SalesReturnPage", "@if (_delivery.CanSave(_isNew) && _status != \"Canceled\")", "@if (_delivery.CanDelete(_isNew) && _status != \"Canceled\")")]
    public void Screen(string folder, string page, string save, string delete)
    {
        Assert.Contains("_status = HitPan.Web.Helpers.StatusLabel.ReturnPageStatus(detail.Status);",
            TestSource.Read("src", "HitPan.Web", "Pages", folder, page + ".razor.cs"));
        var razor = TestSource.Read("src", "HitPan.Web", "Pages", folder, page + ".razor").Replace("\r\n", "\n");
        Assert.Matches(@"@if \(_status == ""Canceled""\)\s*\{\s*<MudAlert[^>]*>취소한 반품입니다\.", razor);
        Before(razor, save, "OnClick=\"SaveAsync\"");
        Before(razor, delete, "OnClick=\"DeleteConfirmAsync\"");
        Before(razor, "@if (_status == \"Draft\" && !_isNew", "OnClick=\"ConfirmReturnAsync\"");
    }

    /// <summary>그 단추 바로 앞의 조건이 그것인지.</summary>
    private static void Before(string razor, string condition, string click)
    {
        var at = razor.IndexOf(click, System.StringComparison.Ordinal);
        Assert.True(at > 0, $"{click} 단추가 없다.");
        var ifAt = razor.LastIndexOf("@if (", at, System.StringComparison.Ordinal);
        Assert.StartsWith(condition, razor[ifAt..]);
    }
}
