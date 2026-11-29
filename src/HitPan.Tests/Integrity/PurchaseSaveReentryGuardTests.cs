using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 2026-11-29 §16 고침 3 (PR #1058) — <b>매입 두 화면의 재진입 막음</b>(저장 단추 + 매입명세서 확정 단추).
///
/// <para>
/// 저장 단추에 <c>Disabled</c> 가 0 이라 두 번 누르면 POST 2건 = 중복 전표였다. 매입은 확정 때 재고에 반영되고
/// (헌법 #20) 수정 API 가 없어 되돌리기 어렵다. 고침 2 가 넣은 확인창의 <c>await</c> 로 두 클릭 사이 창이 더
/// 커졌다 — 그래서 이 PR 에서 닫는다(지시서 §16 ①).
/// </para>
///
/// <para>
/// 🔴 <b>덧(PM 결재)</b> — 같은 파일의 <b>확정 단추</b>는 표시를 켠 뒤 <c>if (confirm != true) return;</c> 가
/// <c>try</c> <b>밖</b>이어서 확인창에서 「취소」 하면 <c>_isConfirming</c> 이 참으로 굳어 <b>그 화면에서 확정을
/// 다시 못 눌렀다</b>(확정이 막히면 재고 반영 0 = 헌법 #20 자리). 같은 파일 · 같은 꼴 · 사용자에게 같은 증상이라
/// 「다른 단추 손 0」 을 <b>이 범위만</b> 풀어 함께 닫았다. 🔴 <b>다른 화면(판매 · 거래명세 · 반품 등) 확정 단추
/// 전수는 이 PR 밖 — 대장 W-X-16.</b>
/// </para>
///
/// <para>
/// 🔴 <b>글자 세기가 아니라 짜임으로 잰다</b>(DB 0 · <see cref="DocumentLineWarehouseRuleTests"/> 의 P1 · P2 배선
/// 시험과 같은 <c>CodeOnly</c> 꼴). 두 가지를 <b>함께</b> 본다 —
/// ① 단추 <c>Disabled</c> 식이 그 표시를 본다,
/// ② <c>표시 = true</c> → <c>try</c> → (확인창 · 취소 길 · 서버 호출 · 예외) → <c>finally</c> → <c>표시 = false</c>
/// 순서가 지켜져 <b>실패 · 취소 · 예외 어느 길로 나가도</b> 막음이 풀린다. 취소도 <c>try</c> 안이라는 것을 ②의
/// <b>자리 대조</b>로 잰다(⬛ 낡음 주석은 <c>CodeOnly</c> · <c>StripRazorComments</c> 로 걷어낸 뒤 판정 —
/// 거짓 초록 금지).
/// </para>
///
/// <para>
/// 변이 D — <c>Disabled</c> 식에서 표시를 빼면 ①이 빨강, <c>finally</c> 를 없애거나 취소 길을 <c>try</c> 밖으로
/// 되돌리면 ②가 빨강. 단추가 눈으로 실제 회색이 되는지는 글자 짜임으로 닫지 못한다 → 시험 PC 2클릭 장면으로 닫는다.
/// </para>
/// </summary>
public sealed class PurchaseSaveReentryGuardTests
{
    /// <summary>
    /// 🔴 S1 — <b>매입명세서 저장</b> 단추는 저장 중에 막히고, <b>고침 2 확인창에서 취소해도</b> 풀린다.
    /// </summary>
    /// <remarks>
    /// 확인창(<c>ShowMessageBoxAsync</c>)과 그 취소 안내 문구가 <c>try</c> 와 <c>finally</c> <b>사이</b>에 있으므로
    /// 「취소 → return」 길도 <c>finally</c> 를 지난다 = 막힌 채 굳지 않는다(지시서 §16 ②).
    /// </remarks>
    [Fact]
    public void S1_매입명세서_저장단추는_저장중막히고_확인창취소에도_풀린다()
    {
        AssertButtonDisabledBy("PurchaseReceiptPage", "SaveAsync", "_isSaving");
        AssertFlagShape(
            "PurchaseReceiptPage", "SaveAsync", "_isSaving",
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
    /// 🔴 S2 — <b>발주 저장</b> 단추는 저장 중에 막히고, 창고 목록 실패 · 비-2xx · 예외에도 풀린다.
    /// </summary>
    /// <remarks>발주 저장에는 확인창이 없다(쉬는 줄을 <c>null</c> 로 두어 재고에 아무 일이 없으므로 · 고침 2 ⓓ).</remarks>
    [Fact]
    public void S2_발주_저장단추는_저장중막히고_실패에도_풀린다()
    {
        AssertButtonDisabledBy("PurchaseOrderPage", "SaveAsync", "_isSaving");
        AssertFlagShape(
            "PurchaseOrderPage", "SaveAsync", "_isSaving",
            new[]
            {
                "api/warehouses",                       // 창고 목록 1회 읽기
                "api/purchase/orders",                  // 저장 호출
                "ApiErrorText.Extract",
                "catch (Exception ex)"
            });
    }

    /// <summary>
    /// 🔴 C1 — <b>매입명세서 확정</b> 단추도 같은 꼴. <c>if (confirm != true) return;</c>(확인창 「취소」)가
    /// <c>try</c> <b>안</b>이라 취소해도 <c>_isConfirming</c> 이 풀려 <b>확정을 다시 누를 수 있다</b>.
    /// </summary>
    /// <remarks>
    /// 이 자리가 깨지면 확정이 막히고 재고 반영이 0 이 된다 = 워크플로우가 끊긴다(헌법 #20).
    /// 표시를 <b>켜기 전</b> 길(「먼저 매입명세서를 저장해주세요」)은 <c>try</c> 밖이어도 된다 — 켜지 않았으니
    /// 풀 것이 없다. 그래서 자리 대조의 기준점은 <c>표시 = true</c> 다.
    /// </remarks>
    [Fact]
    public void C1_매입명세서_확정단추는_확인창취소에도_풀린다()
    {
        AssertButtonDisabledBy("PurchaseReceiptPage", "ConfirmAsync", "_isConfirming");
        AssertFlagShape(
            "PurchaseReceiptPage", "ConfirmAsync", "_isConfirming",
            new[]
            {
                "ShowMessageBoxAsync",                  // 확정 확인창
                "if (confirm != true) return;",         // 🔴 취소 길 — 이 줄이 try 밖이면 굳는다
                "Idempotency-Key",                      // 확정 호출
                "catch (Exception ex)"                  // 예외 길
            });
    }

    /// <summary>
    /// 🔴 C2 — <b>발주 화면에는 같은 꼴 확정 단추가 없다</b>(재고를 만들지 않으므로). 누군가 나중에 확정 단추를
    /// 들이면 이 시험이 빨개져 <b>막음 없이 들어오지 못한다</b>.
    /// </summary>
    /// <remarks>발주의 [매입전환]은 다른 단추라 이 PR 에서 손대지 않았다(지시서 §16 「다른 단추 손 0」).</remarks>
    [Fact]
    public void C2_발주화면엔_같은꼴_확정단추가_없다()
    {
        var markup = StripRazorComments(
            TestSource.Read("src", "HitPan.Web", "Pages", "Purchase", "PurchaseOrderPage.razor"));
        Assert.DoesNotContain("OnClick=\"ConfirmAsync\"", markup, StringComparison.Ordinal);

        var code = string.Join("\n", CodeOnly(
            TestSource.Read("src", "HitPan.Web", "Pages", "Purchase", "PurchaseOrderPage.razor.cs")));
        Assert.DoesNotContain("_isConfirming", code, StringComparison.Ordinal);
    }

    // ──────────────────────────── 재는 자리 ────────────────────────────

    /// <summary>① 단추 배선 — 그 단추의 <c>Disabled</c> 식이 재진입 표시를 보는가.</summary>
    private static void AssertButtonDisabledBy(string page, string onClick, string flag)
    {
        // ⬛ 낡음 razor 주석(옛 단추 줄)은 먼저 걷어낸다 — 안 걷으면 거짓 초록이 된다.
        var markup = StripRazorComments(
            TestSource.Read("src", "HitPan.Web", "Pages", "Purchase", page + ".razor"));

        var button = Regex.Matches(markup, "<MudButton[^>]*OnClick=\"" + onClick + "\"[^>]*>")
            .Cast<Match>().Select(m => m.Value).ToList();
        Assert.Single(button);

        // Disabled 식에는 razor 식 안에 또 따옴표가 들어갈 수 있다(확정 단추의 _status == "Confirmed").
        //   그래서 따옴표로 자르지 않고 Disabled= 뒤쪽 전체에서 표시를 찾는다.
        var at = button[0].IndexOf("Disabled=", StringComparison.Ordinal);
        Assert.True(at > 0, $"{page}: {onClick} 단추에 Disabled 가 없다 — 2클릭 = 요청 2건.");
        Assert.Contains(flag, button[0][at..], StringComparison.Ordinal);
    }

    /// <summary>② 짜임 — 막고 · 켜고 · <c>try</c> 안에서 모든 길을 돌고 · <c>finally</c> 한 자리에서 푼다.</summary>
    private static void AssertFlagShape(string page, string method, string flag, string[] insideTry)
    {
        var lines = CodeOnly(Section(
            TestSource.Read("src", "HitPan.Web", "Pages", "Purchase", page + ".razor.cs"),
            "Task " + method));

        var guard = Find(lines, l => l == $"if ({flag}) return;", page, $"재진입 막음(if ({flag}) return;)");
        var setTrue = Find(lines, l => l == $"{flag} = true;", page, $"{flag} = true;");
        var tryAt = lines.FindIndex(setTrue, l => l == "try");
        Assert.True(tryAt > 0, $"{page}.{method}: {flag} = true 뒤에 try 가 없다 — 예외·취소에 막음이 굳는다.");
        var finallyAt = lines.FindLastIndex(l => l == "finally");
        Assert.True(finallyAt > tryAt, $"{page}.{method}: 감싼 finally 가 없다 — 막음이 풀리지 않는다.");

        var releases = lines.Select((l, i) => (l, i)).Where(x => x.l == $"{flag} = false;").ToList();
        Assert.Single(releases);
        Assert.True(releases[0].i > finallyAt,
            $"{page}.{method}: {flag} = false 가 finally 밖에 있다 — 그 앞에서 return 하면 막음이 굳는다.");

        Assert.True(guard < setTrue && setTrue < tryAt,
            $"{page}.{method}: 막음 검사 → {flag} = true → try 순서가 아니다.");

        // 🔴 표시를 켠 뒤의 모든 길이 try 와 finally 사이에 있어야 finally 를 지난다(확인창 취소 길 포함).
        foreach (var marker in insideTry)
        {
            var at = lines.FindIndex(l => l.Contains(marker, StringComparison.Ordinal));
            Assert.True(at > tryAt && at < finallyAt,
                $"{page}.{method}: 「{marker}」 길이 try~finally 밖에 있다 — 그 길로 나가면 막음이 굳는다.");
        }
    }

    private static int Find(List<string> lines, Func<string, bool> match, string page, string what)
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
