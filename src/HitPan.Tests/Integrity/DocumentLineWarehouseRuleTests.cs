using System;
using System.Collections.Generic;
using System.Linq;
using HitPan.Web.Services;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 2026-11-29 CTO 전결 3 (PR #1058 고침 2) — <b>[복사] · 불러온 전표 다시 저장이 쉬는 창고로 막히던 것을 닫는다.</b>
///
/// <para>
/// 후9 가 서버 매입 W5 · 발주 W4 를 「그 회사 + 활성 창고만」 으로 좁힌 뒤, 복사한 매입명세서는 줄 창고를 그대로
/// 물고 가 400 이 됐다. 화면에는 줄 창고 칸도 줄 지우는 손도 없어 <b>그 문서 안에서 풀 길이 0</b> 이었다(전결 3 §0).
/// </para>
///
/// <para>
/// 🔴 <b>동작 7 은 규칙을 진짜 불러 잰다</b>(글자검사 아님 · DB 0). <b>배선 2</b> 는 화면 코드가 그 규칙 · 확인창 ·
/// 문구 도우미를 실제로 부르는지만 본다 — 「고쳤다 ≠ 갔다」 를 막는 자리(<see cref="ErrorMessageDeliveryGateTests"/> 와 같은 꼴).
/// 확인창이 눈에 실제로 뜨는지는 글자 배선으로 닫지 못한다 → 시험 PC 복사 장면 1회로 닫는다(전결 3 §6).
/// </para>
/// </summary>
public sealed class DocumentLineWarehouseRuleTests
{
    /// <summary>지금 쓰는 창고 둘.</summary>
    private static readonly string[] Active = { "WH-A", "WH-B" };

    // ──────────────────────────── 동작 7 (규칙을 불러 잰다) ────────────────────────────

    /// <summary>
    /// 🔴 R1 — 줄 창고가 <b>활성</b>이면 머리 창고와 달라도 <b>그대로</b> 둔다.
    /// </summary>
    /// <remarks>
    /// 전환 초안은 줄마다 창고가 다를 수 있다(품목 기본창고). 머리 창고로 싹 덮으면 멀쩡한 줄까지 조용히 옮긴다
    /// → 전결 3 §2 (가)-1 반려 근거가 바로 이것이다.
    /// </remarks>
    [Fact]
    public void R1_활성줄창고는_머리와달라도_그대로()
    {
        Assert.Equal("WH-B", DocumentLineWarehouseRule.Resolve("WH-B", "WH-A", Active));
    }

    /// <summary>🔴 R2 — 줄 창고가 <b>쉬는 창고</b>(활성 목록에 없음)면 머리 창고로 바꾼다.</summary>
    [Fact]
    public void R2_쉬는창고줄은_머리창고()
    {
        Assert.Equal("WH-A", DocumentLineWarehouseRule.Resolve("WH-OLD", "WH-A", Active));
    }

    /// <summary>🔴 R3 — 줄 창고가 <b>빈 칸</b>(null · "" · 공백만)이면 머리 창고로 — 종전 동작을 그대로 지킨다.</summary>
    [Fact]
    public void R3_빈칸은_머리창고()
    {
        Assert.Equal("WH-A", DocumentLineWarehouseRule.Resolve(null, "WH-A", Active));
        Assert.Equal("WH-A", DocumentLineWarehouseRule.Resolve(string.Empty, "WH-A", Active));
        Assert.Equal("WH-A", DocumentLineWarehouseRule.Resolve("   ", "WH-A", Active));
        Assert.Equal("WH-A", DocumentLineWarehouseRule.Resolve("\t", "WH-A", Active));
    }

    /// <summary>
    /// 🔴 R4 — 활성 목록을 <b>못 읽었으면</b>(빈 목록) 줄 값을 <b>그대로</b> 둔다.
    /// </summary>
    /// <remarks>
    /// <c>api/warehouses</c> 가 실패해 빈 목록이 오면 「전부 쉬는 창고」 로 읽혀 멀쩡한 줄까지 옮긴다.
    /// 그 경우는 손대지 않고 서버 판정에 맡긴다(이제 문구는 보인다 · 전결 3 ⓐ).
    /// </remarks>
    [Fact]
    public void R4_목록못읽음이면_줄값그대로()
    {
        var none = Array.Empty<string>();
        Assert.Equal("WH-OLD", DocumentLineWarehouseRule.Resolve("WH-OLD", "WH-A", none));
        Assert.Equal("WH-OLD", DocumentLineWarehouseRule.Resolve("WH-OLD", "WH-A", null));
        // 빈 칸은 목록과 무관하게 머리 창고 — 화면에서 새로 만든 줄과 같은 길이다.
        Assert.Equal("WH-A", DocumentLineWarehouseRule.Resolve("", "WH-A", none));
    }

    /// <summary>
    /// 🔴 R5 — 대소문자만 다르면 <b>활성으로 본다</b>(<c>OrdinalIgnoreCase</c>).
    /// </summary>
    /// <remarks>
    /// 출하 DDL <c>warehouses</c> 콜레이션이 <c>utf8mb4_unicode_ci</c> 라 서버 셈은 대소문자를 가리지 않는다.
    /// 화면이 더 깐깐하면 서버가 받아 줄 줄을 화면이 먼저 옮겨 버린다.
    /// </remarks>
    [Fact]
    public void R5_대소문자만다르면_활성()
    {
        Assert.Equal("wh-a", DocumentLineWarehouseRule.Resolve("wh-a", "WH-B", Active));
        Assert.Equal(0, DocumentLineWarehouseRule.CountInactive(new[] { "wh-a", "WH-b" }, Active));
    }

    /// <summary>
    /// 🔴 R6 — <b>발주</b>는 쉬는 창고면 <c>null</c>(머리 창고 칸이 없다 · fallback 도 없다).
    /// </summary>
    /// <remarks>
    /// 발주는 재고를 만들지 않고 입고 때 서버가 품목 기본창고로 채운다 → 화면에서 새로 만든 발주와 같은 꼴로 둔다.
    /// </remarks>
    [Fact]
    public void R6_발주는_쉬는창고면_null()
    {
        Assert.Null(DocumentLineWarehouseRule.Resolve("WH-OLD", null, Active));
        Assert.Null(DocumentLineWarehouseRule.Resolve(null, null, Active));
        Assert.Null(DocumentLineWarehouseRule.Resolve("   ", "  ", Active));
        // 활성 줄은 발주에서도 그대로 간다.
        Assert.Equal("WH-B", DocumentLineWarehouseRule.Resolve("WH-B", null, Active));
    }

    /// <summary>
    /// 🔴 R7 — 확인창에 보일 수는 <b>쉬는 줄만</b> 센다(빈 칸 · 활성 줄은 세지 않는다 · 목록이 비면 0).
    /// </summary>
    [Fact]
    public void R7_쉬는줄만_센다()
    {
        var lines = new string?[] { "WH-A", "WH-OLD", "", null, "   ", "wh-b", "WH-GONE" };
        Assert.Equal(2, DocumentLineWarehouseRule.CountInactive(lines, Active));
        Assert.Equal(0, DocumentLineWarehouseRule.CountInactive(lines, Array.Empty<string>()));
        Assert.Equal(0, DocumentLineWarehouseRule.CountInactive(new string?[] { "", null, "  " }, Active));
        Assert.Equal(0, DocumentLineWarehouseRule.CountInactive(null, Active));
    }

    // ──────────────────────────── 배선 2 (화면이 진짜 부르는가) ────────────────────────────

    /// <summary>
    /// 🔴 P1 — <b>매입명세서 저장</b>이 규칙 · 확인창 · 문구 도우미를 부르고, 옛 세 줄 길이 남아 있지 않다.
    /// </summary>
    /// <remarks>
    /// 규칙만 두고 화면이 안 부르면 하나도 달라지지 않는다 — 이게 1.3.28 반려의 꼴이다(고쳤다 ≠ 갔다).
    /// </remarks>
    [Fact]
    public void P1_매입명세서저장이_규칙과_확인창과_문구도우미를_부른다()
    {
        var body = CodeOnly(Section(
            TestSource.Read("src", "HitPan.Web", "Pages", "Purchase", "PurchaseReceiptPage.razor.cs"),
            "SaveAsync"));

        Assert.Contains("DocumentLineWarehouseRule.Resolve", body, StringComparison.Ordinal);
        Assert.Contains("DocumentLineWarehouseRule.CountInactive", body, StringComparison.Ordinal);
        Assert.Contains("ShowMessageBoxAsync", body, StringComparison.Ordinal);
        // 🔴 2026-11-29 §20 고침 7 ④·⑤ⓔ (PR #1058 · [3-V] 고침 6 W-6) — 확인창 문구가 바뀌었다.
        //   ⬛ 낡음: Assert.Contains("지금 쓰지 않는 창고가 든 줄이", …)
        //   「**위에서 고른**」 은 화면이 말없이 맞춰 둔 창고일 때도 그렇게 말했다 ⇒ 그 말을 빼고 장면을 갈랐다.
        Assert.Contains("지금 쓰지 않는 창고가 적힌 줄이", body, StringComparison.Ordinal);
        Assert.DoesNotContain("위에서 고른 입고창고", body, StringComparison.Ordinal);

        // 🔴 §20 고침 7 ④ — 쉬는 줄이 0 이어도 **맞춰 둔 창고**면 확인창이 뜬다(줄 창고가 전부 빈 꼴).
        //   이 배선이 빠지면 사람이 고르지 않은 창고로 재고 원장(IN)이 쌓인다 = 되돌릴 수 없다(#3).
        Assert.Contains("_headerWarehouseAutoSet", body, StringComparison.Ordinal);
        Assert.Contains("직접 고르신 창고가 아닙니다", body, StringComparison.Ordinal);

        Assert.Contains("ApiErrorText.Extract", body, StringComparison.Ordinal);

        // 🔴 옛 길이 한 줄이라도 남으면 두 자리가 어긋나 복사 저장이 다시 막힌다.
        Assert.DoesNotContain("? _headerWarehouseId :", body, StringComparison.Ordinal);
        Assert.DoesNotContain("저장 실패 (응답", body, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 P1-B — 확인창이 뜨는 자리가 <b>갈아끼운 길</b>로 좁혀져 있다(§21 고침 8 ⑤ · [3-V] 고침 7 N-6).
    /// </summary>
    /// <remarks>
    /// 두 방향을 함께 잰다 — ⓐ <b>평상 길</b>(새 전표 첫 읽기)에서 표시가 서면 전표마다 확인창이 떠 사람이 읽지
    /// 않고 누른다(「쉬움으로 이겼다」 · 위험 장면에서 무감각해진다) ⓑ 반대로 <b>갈아끼운 길</b>에서 표시가
    /// 사라지면 사람이 고르지 않은 창고로 재고 원장(IN)이 쌓인다 — <c>stock_ledger</c> 는 INSERT ONLY(#3)다.
    /// </remarks>
    [Fact]
    public void P1B_확인창은_갈아끼운길에서만_뜬다()
    {
        var src = TestSource.Read("src", "HitPan.Web", "Pages", "Purchase", "PurchaseReceiptPage.razor.cs");

        // ⓐ 첫 기본값을 세우는 자리 — 먼저 있던 값과 **달라졌을 때만** 표시를 세운다.
        var ensure = CodeOnly(Section(src, "EnsureDefaultWarehouseAsync"));
        Assert.Contains("previousHeader", ensure, StringComparison.Ordinal);
        Assert.Contains("IsNullOrWhiteSpace(previousHeader)", ensure, StringComparison.Ordinal);
        // ⬛ 고침 7 의 꼴: `_headerWarehouseAutoSet = mainWh is not null;` (조건 없이) — 되붙으면 빨강.
        Assert.DoesNotMatch(@"_headerWarehouseAutoSet\s*=\s*mainWh is not null;", ensure);

        // ⓑ 갈아끼우는 자리 — 여기서는 **늘** 묻는다(사람이 고른 값을 바꾼 자리다).
        var reload = CodeOnly(Section(src, "ReloadWarehousesAsync"));
        Assert.Matches(@"_headerWarehouseAutoSet\s*=\s*mainWh is not null;", reload);
        Assert.Contains("_headerWarehouseAutoSet = false;", reload, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 P2 — <b>발주 저장</b>이 규칙 · 창고 목록 1회 읽기 · 문구 도우미를 부르고, 옛 두 줄 길이 남아 있지 않다.
    /// </summary>
    [Fact]
    public void P2_발주저장이_규칙과_문구도우미를_부른다()
    {
        var body = CodeOnly(Section(
            TestSource.Read("src", "HitPan.Web", "Pages", "Purchase", "PurchaseOrderPage.razor.cs"),
            "SaveAsync"));

        Assert.Contains("DocumentLineWarehouseRule.Resolve", body, StringComparison.Ordinal);
        Assert.Contains("api/warehouses", body, StringComparison.Ordinal);
        Assert.Contains("ApiErrorText.Extract", body, StringComparison.Ordinal);

        Assert.DoesNotContain("IsNullOrWhiteSpace(x.Warehouse) ? null", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Select(static x =>", body, StringComparison.Ordinal);
        Assert.DoesNotContain("저장 실패 (응답", body, StringComparison.Ordinal);
    }

    /// <summary>메서드 한 덩이만 떼어 본다(ErrorMessageDeliveryGateTests 와 같은 도우미).</summary>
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

    /// <summary>주석 줄을 걷어낸다 — ⬛ 낡음 주석에 옛 글자가 그대로 살아 있어 거짓 판정이 된다.</summary>
    private static string CodeOnly(string src)
    {
        var lines = src.Split('\n')
            .Select(l => l.TrimStart())
            .Where(l => !l.StartsWith("//", StringComparison.Ordinal)
                     && !l.StartsWith("///", StringComparison.Ordinal)
                     && !l.StartsWith("@*", StringComparison.Ordinal)
                     && !l.StartsWith("*", StringComparison.Ordinal));
        return string.Join("\n", lines);
    }
}
