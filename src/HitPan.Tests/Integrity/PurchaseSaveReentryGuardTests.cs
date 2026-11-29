using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 2026-11-29 §16 고침 3 (PR #1058) — <b>저장 단추 재진입 막음</b>.
///
/// <para>
/// 매입명세서 · 발주 저장 단추에 재진입 막음이 0 이라 두 번 누르면 POST 2건 = 중복 전표였다. 매입은 확정 때
/// 재고에 반영되고(헌법 #20) 수정 API 가 없어 되돌리기 어렵다. 고침 2 가 넣은 확인창의 <c>await</c> 로 두 클릭
/// 사이 창이 더 커졌다 — 그래서 이 PR 에서 닫는다(지시서 §16 ①).
/// </para>
///
/// <para>
/// 🔴 <b>글자 세기가 아니라 짜임으로 잰다</b>(DB 0 · <see cref="DocumentLineWarehouseRuleTests"/> 의 P1 · P2 배선
/// 시험과 같은 <c>CodeOnly</c> 꼴). 두 가지를 <b>함께</b> 본다 —
/// ① 저장 단추 <c>Disabled</c> 식이 <c>_isSaving</c> 을 본다,
/// ② <c>_isSaving = true</c> → <c>try</c> → (확인창 · 저장 호출) → <c>finally</c> → <c>_isSaving = false</c>
/// 순서가 지켜져 <b>실패 · 취소 · 예외 어느 길로 나가도</b> 막음이 풀린다.
/// 확인창 취소도 <c>try</c> 안이라 <c>finally</c> 를 지난다는 것을 ②의 <b>자리 대조</b>로 잰다
/// (⬛ 낡음 주석은 <c>CodeOnly</c> · <c>StripRazorComments</c> 로 걷어낸 뒤 판정 — 거짓 초록 금지).
/// </para>
///
/// <para>
/// 변이 D — <c>Disabled</c> 식에서 <c>_isSaving</c> 을 빼면 ①이 빨강, <c>finally</c> 를 없애면 ②가 빨강.
/// 단추가 눈으로 실제 회색이 되는지는 글자 짜임으로 닫지 못한다 → 시험 PC 2클릭 장면 1회로 닫는다.
/// </para>
/// </summary>
public sealed class PurchaseSaveReentryGuardTests
{
    /// <summary>
    /// 🔴 S1 — <b>매입명세서</b> 저장 단추는 저장 중에 막히고, <b>고침 2 확인창에서 취소해도</b> 풀린다.
    /// </summary>
    /// <remarks>
    /// 확인창(<c>ShowMessageBoxAsync</c>)과 그 취소 안내 문구가 <c>try</c> 와 <c>finally</c> <b>사이</b>에 있으므로
    /// 「취소 → return」 길도 <c>finally</c> 를 지난다 = 막힌 채 굳지 않는다(지시서 §16 ②).
    /// </remarks>
    [Fact]
    public void S1_매입명세서_저장단추는_저장중막히고_확인창취소에도_풀린다()
    {
        AssertSaveReentryGuard(
            "PurchaseReceiptPage",
            new[]
            {
                "ShowMessageBoxAsync",                  // 고침 2 확인창
                "저장하지 않았습니다",                   // 확인창 취소 길
                "api/purchase/receipts",                // 저장 호출
                "ApiErrorText.Extract",                 // 문닫은 상황(비-2xx) 길
                "catch (Exception ex)"                  // 예외 길
            });
    }

    /// <summary>
    /// 🔴 S2 — <b>발주</b> 저장 단추는 저장 중에 막히고, 창고 목록 실패 · 비-2xx · 예외에도 풀린다.
    /// </summary>
    /// <remarks>발주 저장에는 확인창이 없다(쉬는 줄을 <c>null</c> 로 두어 재고에 아무 일이 없으므로 · 고침 2 ⓓ).</remarks>
    [Fact]
    public void S2_발주_저장단추는_저장중막히고_실패에도_풀린다()
    {
        AssertSaveReentryGuard(
            "PurchaseOrderPage",
            new[]
            {
                "api/warehouses",                       // 창고 목록 1회 읽기
                "api/purchase/orders",                  // 저장 호출
                "ApiErrorText.Extract",
                "catch (Exception ex)"
            });
    }

    // ──────────────────────────── 재는 자리 ────────────────────────────

    /// <summary>①단추 배선 + ②try/finally 짜임을 한 꼴로 잰다.</summary>
    private static void AssertSaveReentryGuard(string page, string[] insideTry)
    {
        // ① 저장 단추 — Disabled 식이 _isSaving 을 보는가 (⬛ 낡음 razor 주석은 먼저 걷어낸다)
        var markup = StripRazorComments(
            TestSource.Read("src", "HitPan.Web", "Pages", "Purchase", page + ".razor"));

        var button = Regex.Matches(markup, "<MudButton[^>]*OnClick=\"SaveAsync\"[^>]*>")
            .Cast<Match>().Select(m => m.Value).ToList();
        Assert.Single(button);

        var disabled = Regex.Match(button[0], "Disabled=\"(?<e>[^\"]*)\"");
        Assert.True(disabled.Success, $"{page}: 저장 단추에 Disabled 가 없다 — 2클릭 = POST 2건.");
        Assert.Contains("_isSaving", disabled.Groups["e"].Value, StringComparison.Ordinal);

        // ② SaveAsync 짜임 — 막고 · 돌고 · 어느 길로 나가도 finally 에서 푼다
        var lines = CodeOnly(Section(
            TestSource.Read("src", "HitPan.Web", "Pages", "Purchase", page + ".razor.cs"),
            "SaveAsync"));

        var guard = First(lines, l => l == "if (_isSaving) return;", page, "재진입 막음(if (_isSaving) return;)");
        var setTrue = First(lines, l => l == "_isSaving = true;", page, "_isSaving = true;");
        var tryAt = lines.FindIndex(setTrue, l => l == "try");
        Assert.True(tryAt > 0, $"{page}: _isSaving = true 뒤에 try 가 없다 — 예외·취소에 막음이 굳는다.");
        var finallyAt = lines.FindLastIndex(l => l == "finally");
        Assert.True(finallyAt > tryAt, $"{page}: SaveAsync 를 감싼 finally 가 없다 — 막음이 풀리지 않는다.");

        var releases = lines.Select((l, i) => (l, i)).Where(x => x.l == "_isSaving = false;").ToList();
        Assert.Single(releases);
        Assert.True(releases[0].i > finallyAt,
            $"{page}: _isSaving = false 가 finally 밖에 있다 — 그 앞에서 return 하면 막음이 굳는다.");

        Assert.True(guard < setTrue && setTrue < tryAt,
            $"{page}: 막음 검사 → _isSaving = true → try 순서가 아니다.");

        // 저장의 모든 길(확인창 취소 · 비-2xx · 예외 포함)이 try 와 finally 사이에 있어야 finally 를 지난다.
        foreach (var marker in insideTry)
        {
            var at = lines.FindIndex(l => l.Contains(marker, StringComparison.Ordinal));
            Assert.True(at > tryAt && at < finallyAt,
                $"{page}: 「{marker}」 길이 try~finally 밖에 있다 — 그 길로 나가면 막음이 굳는다.");
        }
    }

    private static int First(List<string> lines, Func<string, bool> match, string page, string what)
    {
        var at = lines.FindIndex(l => match(l));
        Assert.True(at >= 0, $"{page}: {what} 가 없다.");
        return at;
    }

    /// <summary>razor 주석(@* … *@)을 걷어낸다 — ⬛ 낡음 주석의 옛 단추가 거짓 판정이 된다.</summary>
    private static string StripRazorComments(string src)
        => Regex.Replace(src, @"@\*.*?\*@", string.Empty, RegexOptions.Singleline);

    /// <summary>메서드 한 덩이만 떼어 본다(DocumentLineWarehouseRuleTests 와 같은 도우미).</summary>
    private static string Section(string src, string methodName)
    {
        var idx = src.IndexOf(methodName + "(", StringComparison.Ordinal);
        Assert.True(idx >= 0, $"{methodName} 을 찾지 못했다.");
        var rest = src[idx..];
        var next = rest.IndexOf("\n    private ", StringComparison.Ordinal);
        var next2 = rest.IndexOf("\n    public ", StringComparison.Ordinal);
        var end = next < 0 ? next2 : (next2 < 0 ? next : Math.Min(next, next2));
        return end > 0 ? rest[..end] : rest;
    }

    /// <summary>주석 줄을 걷어내고 줄마다 앞뒤 공백을 떤다 — ⬛ 낡음 주석에 옛 글자가 살아 있어 거짓 판정이 된다.</summary>
    private static List<string> CodeOnly(string src)
        => src.Split('\n')
            .Select(l => l.Trim())
            .Where(l => !l.StartsWith("//", StringComparison.Ordinal)
                     && !l.StartsWith("///", StringComparison.Ordinal)
                     && !l.StartsWith("@*", StringComparison.Ordinal)
                     && !l.StartsWith("*", StringComparison.Ordinal))
            .ToList();
}
