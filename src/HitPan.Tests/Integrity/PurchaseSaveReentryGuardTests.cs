using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using HitPan.API.Controllers;
using HitPan.Application.DTOs.Purchase;
using Microsoft.AspNetCore.Mvc;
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

    /// <summary>
    /// 🔴 S3 — <b>저장 입구도 서버에서 막혀 있고, 두 화면이 키를 보낸다</b>(고침 4 ① · [4] 재확인 P1-A).
    /// </summary>
    /// <remarks>
    /// 화면 표시(<c>_isSaving</c>)는 <b>한 호출 안의 둘째 클릭</b>만 막는다. 서버가 전표를 만들고 <b>응답만 잃으면</b>
    /// 화면엔 「저장하지 못했습니다」 가 뜨고 표시는 이미 풀려 있어, 사용자가 다시 누르면 전표 2장이 된다.
    /// 그래서 확정 입구와 같이 서버에서 막는다. 🔴 <b>한쪽만 있으면 저장이 전부 400 이 된다</b>(키 없으면 400) —
    /// 그래서 서버 데코레이터와 화면의 키 전송을 <b>한 시험에서 함께</b> 잰다.
    /// </remarks>
    [Fact]
    public void S3_저장입구는_서버멱등으로_막히고_두화면이_키를_보낸다()
    {
        var controller = CodeOnly(
            TestSource.Read("src", "HitPan.API", "Controllers", "PurchaseController.cs"));
        AssertIdempotentPost(controller, "orders");
        AssertIdempotentPost(controller, "receipts");

        // 확정이 쓰는 생 _draft.Id 와 겹치면 안 된다 — 멱등 캐시 열쇠는 (회사, 키) 뿐이고 길은 들어가지 않는다
        //   (uk_tenant_key). 그래서 저장은 머리말을 붙인 키를 쓴다. 머리말 8자 = 서버 최소 길이(8) 충족.
        AssertSendsSaveKey("PurchaseReceiptPage", "rc-save-");
        AssertSendsSaveKey("PurchaseOrderPage", "po-save-");
    }

    /// <summary>
    /// 🔴 S4 — <b>저장 두 입구를 POST 하는 자리 가운데 멱등키를 안 보내는 곳이 레포 전체에 0</b>(고침 5 ②).
    /// </summary>
    /// <remarks>
    /// 🔴 <b>왜 레포 전수인가</b> — 고침 4 는 데코레이터 2 + 화면 2 만 재면서 「두 입구를 POST 하는 <b>모든</b>
    /// 호출자를 먼저 세고 함께 고쳤다」 고 적었는데, 조사 그물에 <c>.mjs</c> 가 없어 <c>tools/smoke-test/</c>
    /// 5파일이 통째로 빠졌다. 거기 <b>키 없이 POST 하는 자리 11곳</b>이 남았고 그중 8곳은 <c>400</c> 을
    /// <b>합격으로 읽어</b>, 서버 본문 검증이 전부 사라져도 초록이 되는 <b>거짓 초록</b>이 됐다
    /// ([4] 재확인 P1-NEW). EVF 6대 영역은 <b>베타 출시 절대 게이트</b>다(사장님 품질 헌법).
    /// <para>
    /// S3 는 데코레이터와 두 화면만 보므로 <b>세 번째 호출자가 새로 들어오면 또 아무도 안 잡는다</b>.
    /// ⇒ 폴더·확장자를 사람이 고르지 않고 레포를 훑어 <b>0</b> 을 센다. 이 게이트 자신이 헛돌지 않는다는 것은
    /// 대조군 <see cref="S5_전수게이트_대조군_키없는_호출자를_실제로_잡는다"/> 가 잰다(「게이트는 글자가 아니라 동작」).
    /// </para>
    /// </remarks>
    /// <remarks>
    /// 🔴 2026-11-29 §19 고침 6 ⑦ⓑ ([3-V] 고침 5 재확인 V-2 · 「그게 더 정직하다」) — <b>이름과 글을 낮춘다</b>.
    /// <para>⬛ 낡은 이름: <c>S4_저장두입구를_POST하는_모든자리가_키를_보낸다</c>(= 「모든 자리」·「전수」).</para>
    /// 🔴 <b>글자 훑기로는 전수를 보증할 수 없다</b> — [3-V] 가 실측으로 통과시킨 우회만 5꼴이었다:
    /// 길 글자 쪼갬 · 길 <c>const</c> 가 31줄 위 · <c>.sh</c> 의 <c>curl -X POST</c> · <c>.bat</c> · <c>.yml</c>.
    /// 고침 6 은 그 가운데 <b>값싼 것만</b> 넓혔다(쪼갠 글자 이어 붙이기 · <c>-X POST</c> · <c>.yml</c>·<c>.bat</c> ·
    /// 소문자 <c>.post(</c> · 변수로 짠 길 뒤토막). <b>멀리 떨어진 <c>const</c> 와 아직 없는 새 꼴은 여전히 못 본다.</b>
    /// ⇒ 이 게이트가 재는 것은 「전수 0」 이 아니라 <b>흔한 꼴의 재발이 없다</b> 다.
    /// </remarks>
    [Fact]
    public void S4_저장두입구_키없는POST_흔한꼴이_레포에_없다()
    {
        var root = RepoRoot();
        var offenders = new List<string>();

        foreach (var file in RepoCodeFiles(root))
        {
            string[] lines;
            try { lines = File.ReadAllLines(file); }
            catch (IOException) { continue; }

            foreach (var at in FindKeylessSavePosts(lines))
            {
                offenders.Add($"{Path.GetRelativePath(root, file).Replace('\\', '/')}:{at + 1}  {lines[at].Trim()}");
            }
        }

        // 🔴 고침 6 ⑦ⓑ — 문구도 낮춘다. ⬛ 낡음: "저장 두 입구를 POST 하면서 … 안 보내는 자리 {n}곳"(전수 뜻)
        Assert.True(offenders.Count == 0,
            $"저장 두 입구를 POST 하면서 Idempotency-Key 를 안 보내는 자리(글자로 읽히는 흔한 꼴) {offenders.Count}곳 — 서버가 키 없으면 " +
            $"400 이므로 ① 실동작 흐름은 여기서 끊기고 ② 400 을 합격으로 읽는 시험이면 거짓 초록이 된다:\n  " +
            string.Join("\n  ", offenders));
    }

    /// <summary>
    /// 🔴 S5 — <b>대조군</b>. 위 전수 게이트가 <b>실제로</b> 키 없는 호출자를 잡고, 키를 보내는 자리·다른 길·
    /// 조회는 <b>잡지 않는다</b>.
    /// </summary>
    /// <remarks>
    /// 이 시험이 없으면 <c>FindKeylessSavePosts</c> 가 늘 빈 목록을 돌려주는 엉터리여도 S4 는 초록이다
    /// (가짜 게이트 누적 31회+의 바로 그 자리). 그래서 <b>잡아야 하는 꼴</b>과 <b>잡으면 안 되는 꼴</b>을 둘 다 먹인다.
    /// <para>
    /// 🔴 길 글자를 <c>RcRoute</c>·<c>PoRoute</c> 로 쪼개 두는 까닭 — 이 파일에 길을 통째로 적으면 S4 가
    /// <b>이 대조군 글자를</b> 키 없는 호출자로 잡는다. 이 파일을 전수에서 빼면 게이트에 구멍이 생기므로
    /// <b>빼지 않고 글자를 쪼갰다</b>.
    /// </para>
    /// </remarks>
    [Fact]
    public void S5_전수게이트_대조군_키없는_호출자를_실제로_잡는다()
    {
        // ⓐ 키 없는 꼴 — 반드시 잡아야 한다(이번에 적발된 tools/smoke-test 꼴 그대로)
        Assert.Single(FindKeylessSavePosts(new[] { $"const create = await api('POST', '{RcRoute}', createBody);" }));
        Assert.Single(FindKeylessSavePosts(new[] { $"const po = await POST('{PoRoute}', {{ partnerId: p.id }});" }));

        // ⓑ 키를 보내는 꼴 — 잡으면 거짓 빨강이다
        Assert.Empty(FindKeylessSavePosts(
            new[] { $"const create = await api('POST', '{RcRoute}', body, {{ 'Idempotency-Key': idem() }});" }));

        // ⓒ C# 꼴 — 헤더를 **다음 문장**에서 싣는다. 그 줄까지 보고 판정해야 한다
        Assert.Empty(FindKeylessSavePosts(new[]
        {
            $"using var req = new HttpRequestMessage(HttpMethod.Post, \"{PoRoute}\") {{ Content = content }};",
            "if (!req.Headers.TryAddWithoutValidation(\"Idempotency-Key\", \"po-save-\" + _draft.Id))"
        }));

        // ⓓ 하위 길(확정·전환·상세)은 저장 입구가 아니다 — 세면 거짓 빨강
        Assert.Empty(FindKeylessSavePosts(new[] { $"await api('POST', `{RcRoute}/${{rid}}/confirm`, {{}});" }));

        // ⓔ 조회(GET)는 세지 않는다
        Assert.Empty(FindKeylessSavePosts(new[] { $"const rec = await api('GET', '{RcRoute}');" }));

        // ⓕ 주석에 적힌 ⬛ 낡음 호출은 세지 않는다 — 세면 고친 자리마다 거짓 빨강이 된다
        Assert.Empty(FindKeylessSavePosts(
            new[] { $"//   ⬛ 낡음: using var resp = await Http.PostAsJsonAsync(\"{RcRoute}\", request);" }));

        // ⓖ 옆 호출의 키가 이 자리를 가려서는 안 된다 — 뒤 줄은 헤더 짓는 줄만 받아들인다
        Assert.Single(FindKeylessSavePosts(new[]
        {
            $"const create = await api('POST', '{RcRoute}', createBody);",
            "if (!create.ok) { continue; }",
            $"const conf = await api('POST', `{RcRoute}/${{rid}}/confirm`, {{}}, {{ 'Idempotency-Key': idem() }});"
        }));

        // ───── 고침 6 ①·④·⑦ 에서 더한 칸 — 거짓 초록·거짓 빨강을 양쪽으로 잰다 ─────

        // ⓗ 🔴 ⬛ 낡음 주석이 **초록을 공급**해서는 안 된다(고침 6 ① · [4] 실측 M-2·M-3b)
        Assert.Single(FindKeylessSavePosts(new[]
        {
            $"const create = await api('POST', '{RcRoute}', createBody);",
            "//   ⬛ old: req.Headers.Add('Idempotency-Key', idem());"
        }));

        // ⓘ 🔴 주석이 창 4줄을 **먹어** 진짜 키 줄을 밀어내서도 안 된다(고침 6 ① · [4] 실측 M-1 의 거짓 빨강)
        Assert.Empty(FindKeylessSavePosts(new[]
        {
            $"using var req = new HttpRequestMessage(HttpMethod.Post, \"{RcRoute}\") {{ Content = content }};",
            "// 주석 1", "// 주석 2", "// 주석 3", "// 주석 4", "// 주석 5",
            "if (!req.Headers.TryAddWithoutValidation(\"Idempotency-Key\", \"rc-save-\" + _draft.Id))"
        }));

        // ⓙ 상수로 싣는 꼴은 키 전송이다 — 잡으면 거짓 빨강(고침 6 ④ · 레포 다수 관례)
        Assert.Empty(FindKeylessSavePosts(new[]
        {
            $"using var req = new HttpRequestMessage(HttpMethod.Post, \"{RcRoute}\") {{ Content = content }};",
            "req.Headers.TryAddWithoutValidation(IdempotencyConstants.HeaderName, \"rc-save-\" + _draft.Id);"
        }));

        // ⓚ 소문자 POST 표시 — 잡아야 한다(고침 6 ④ · [4] 실측 M-4)
        Assert.Single(FindKeylessSavePosts(new[] { $"await axios.post('{RcRoute}', body);" }));
        Assert.Single(FindKeylessSavePosts(new[] { $"await fetch('{RcRoute}', {{ method: 'post', body: b }});" }));

        // ⓛ curl -X POST(.sh·.bat) — 잡아야 한다(고침 6 ⑦ⓐ · [3-V] 우회 3꼴)
        Assert.Single(FindKeylessSavePosts(new[] { $"curl -s -X POST \"$BASE{RcRoute}\" -d '{{}}'" }));
        Assert.Empty(FindKeylessSavePosts(
            new[] { $"curl -s -X POST \"$BASE{RcRoute}\" -H \"Idempotency-Key: $KEY\" -d '{{}}'" }));

        // 🔴 쪼갠 글자·변수로 짠 길은 **여기서 조립한다** — 이 파일에 통째로 적으면 S4 가 이 대조군 줄을 잡는다
        //   (S5 머리 주석의 RcRoute 쪼갬과 같은 까닭 · 고침 6 에서 그물을 넓혔으니 조립도 한 겹 더 필요해졌다).
        var rcTail = RcRoute[RcRoute.LastIndexOf('/')..];            // "/receipts"
        var poTail = PoRoute[PoRoute.LastIndexOf('/')..];            // "/orders"
        var rcHead = RcRoute[..(RcRoute.LastIndexOf('/') + 1)];      // "/api/purchase/"

        // ⓜ 글자 쪼갬 — 잡아야 한다(고침 6 ④ⓐ · 이 게이트 자신이 대조군에서 쓰던 수를 [3-V] 가 우회로 썼다)
        Assert.Single(FindKeylessSavePosts(new[] { $"const r = await api('POST', '{rcHead}' + '{rcTail[1..]}', b);" }));

        // ⓝ 길을 변수로 짠 꼴 — 완전히 가를 수 없으니 **못 읽으면 막는 쪽**이다(고침 6 ④ⓒ)
        Assert.Single(FindKeylessSavePosts(new[] { $"const r = await api('POST', `${{EP}}{rcTail}`, b);" }));
        Assert.Single(FindKeylessSavePosts(new[] { $"const r = await api('POST', EP + '{poTail}', b);" }));

        // ⓞ 🔴 그 넓힌 그물이 **거짓 빨강을 만들지 않는지** — 키가 있거나 하위 길·조회면 잡으면 안 된다
        Assert.Empty(FindKeylessSavePosts(
            new[] { $"const r = await api('POST', `${{EP}}{rcTail}`, b, {{ 'Idempotency-Key': idem() }});" }));
        Assert.Empty(FindKeylessSavePosts(new[] { $"const r = await api('POST', `${{EP}}{rcTail}/${{rid}}/confirm`, {{}});" }));
        Assert.Empty(FindKeylessSavePosts(new[] { $"const r = await api('GET', `${{EP}}{rcTail}`);" }));
    }

    /// <summary>
    /// 🔴 S6 — EVF 혼돈 두 칸(<b>음수 수량 · 단가 0</b>)이 겨누는 <b>서버 검증이 실제로 있다</b>(고침 6 ②).
    /// </summary>
    /// <remarks>
    /// 왜 필요한가 — 그 두 칸은 「서버가 400 으로 막는다」 를 겨누는데, 없는 품목·창고 Id 로 보내면 400 의
    /// 까닭이 테넌트 가드일 수 있어 <b>겨눈 검증이 사라져도 초록</b>이었다([4] 고침 5 재확인 P1-B).
    /// 고침 6 ② 가 칸을 실재 Id + 까닭 되짚기로 바꿨으니, 그 닻이 가리키는 검증이 <b>진짜 있는지</b>를 여기서 잰다.
    /// <para>
    /// 글자 훑기가 아니라 <b>동작</b>이다 — ASP.NET 이 쓰는 그 <c>DataAnnotations</c> 를 직접 돌려 본다.
    /// 그리고 <c>[ApiController]</c> 가 붙어 있어야 그 거절이 <b>핸들러 몸통(테넌트 가드)보다 먼저</b> 400 으로
    /// 나간다 — 붙어 있지 않으면 EVF 칸이 가드의 400 을 보고 초록이 될 길이 되살아난다.
    /// </para>
    /// 🔴 [4] 고침 5 재확인 ③-2 는 「<c>src/HitPan.Contracts/Purchase/</c> 에 <c>Required</c>·<c>Range</c> 0건」
    /// 이라 적었다. 그 폴더는 <b>없다</b> — 이 DTO 는 <c>src/HitPan.Application/DTOs/Purchase/</c> 에 있고
    /// <c>[Range]</c> 가 <b>붙어 있다</b>(아래 실측). 「못 찾았다」 는 폴더를 잘못 본 결과였다.
    /// </remarks>
    [Fact]
    public void S6_EVF혼돈칸이_겨눈_서버검증이_실제로_있다()
    {
        static List<ValidationResult> Validate(CreateReceiptItemRequest line)
        {
            var found = new List<ValidationResult>();
            Validator.TryValidateObject(line, new ValidationContext(line), found, validateAllProperties: true);
            return found;
        }

        // ⓐ 멀쩡한 줄은 통과해야 한다 — 막으면 저장이 전부 막힌다(거짓 빨강의 가장 비싼 꼴)
        Assert.Empty(Validate(new CreateReceiptItemRequest
        {
            ItemId = "item-1", WarehouseId = "wh-1",
            Qty = 10, UnitPrice = 1000, SupplyAmount = 10000, VatAmount = 1000
        }));

        // ⓑ 음수 수량 — 「수량」 을 가리키는 안내가 나와야 한다(EVF 혼돈 칸의 닻)
        var negative = Validate(new CreateReceiptItemRequest
        {
            ItemId = "item-1", WarehouseId = "wh-1",
            Qty = -5, UnitPrice = 1000, SupplyAmount = -5000, VatAmount = -500
        });
        Assert.Contains(negative, r => (r.ErrorMessage ?? string.Empty).Contains("수량", StringComparison.Ordinal));

        // ⓒ 단가 0 — 「단가」 를 가리키는 안내가 나와야 한다
        var zeroPrice = Validate(new CreateReceiptItemRequest
        {
            ItemId = "item-1", WarehouseId = "wh-1",
            Qty = 10, UnitPrice = 0, SupplyAmount = 0, VatAmount = 0
        });
        Assert.Contains(zeroPrice, r => (r.ErrorMessage ?? string.Empty).Contains("단가", StringComparison.Ordinal));

        // ⓓ 그 거절이 **핸들러보다 먼저** 나가는 근거 — [ApiController] 의 자동 400
        Assert.NotEmpty(typeof(PurchaseController).GetCustomAttributes(typeof(ApiControllerAttribute), inherit: true));
    }

    /// <summary>
    /// 🔴 S7 — 스모크 <b>쓰기 관문</b>과 EVF 혼돈 칸의 <b>실재 Id·까닭 되짚기</b>가 자리에 있다(고침 6 ②·⑥).
    /// </summary>
    /// <remarks>
    /// 🔴 이것은 <b>글자 닻</b>이다(스크립트를 여기서 돌릴 수는 없다 — 돌리면 그게 바로 막으려는 쓰기다).
    /// 재는 것은 「관문이 있다」 까지이고, 관문이 <b>실제로 멈추는지</b>는 사람이 손으로 한 번 돌려 확인한다
    /// (고침 6 실측표 W-1·W-2). 관문이 조용히 사라지는 길(되돌림·되붙이기)을 막는 값싼 닻이다.
    /// </remarks>
    [Fact]
    public void S7_스모크_쓰기관문과_EVF혼돈칸_닻이_있다()
    {
        var smoke = Path.Combine(RepoRoot(), "tools", "smoke-test");

        // 🔴 2026-11-29 §20 고침 7 ③ ([3-V] 고침 6 W-5) — 닻을 **이름 나열 → 폴더 훑기**로 바꾼다.
        // ⬛ 고침 6 의 꼴(보존): `foreach (var file in new[] { "e2e-run.mjs", "evf-load.mjs", "evf-no-load.mjs",
        //   "pipeline.mjs", "test.mjs" })` — 파일 이름 다섯을 손으로 적어 두었다. 그래서 변이 2건이 **둘 다 초록**이었다:
        //   M-1 `if (false) requireWriteConsent(…)`(글자는 남고 동작 0) · M-2 관문 import 0 인 **새 쓰기 스모크 파일**.
        // 고침 7 의 꼴: 폴더의 `*.mjs` 를 전부 훑어 「쓰는 호출이 있는데 관문을 안 지나는 파일 = 0」 을 센다.
        var files = Directory.GetFiles(smoke, "*.mjs")
            .Where(f => !string.Equals(Path.GetFileName(f), "write-gate.mjs", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        Assert.True(files.Length >= 7, $"스모크 파일이 너무 적다({files.Length}) — 폴더 훑기가 빈 채로 초록이 되는 길");

        var writers = 0;
        foreach (var file in files)
        {
            var fileName = Path.GetFileName(file);
            var text = File.ReadAllText(file);
            // 주석 줄(⬛ 보존 기록)은 세지 않는다 — 실제 호출만 본다.
            var code = string.Join("\n", text.Split('\n').Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));

            var writesByApi = Regex.IsMatch(code, @"(?:api|apiCall|probeCall)\(\s*(['""])(?:POST|PUT|PATCH|DELETE)\1");
            var writesByFetch = Regex.IsMatch(code, @"method:\s*(['""])(?:POST|PUT|PATCH|DELETE)\1");
            var writesByClick = Regex.IsMatch(code, @"getByRole\(\s*(['""])button\1[^)]*(?:저장|확정|삭제)");
            if (!writesByApi && !writesByFetch && !writesByClick) continue;   // 읽기만 하는 파일 — 관문 필요 없음
            writers++;

            Assert.Contains("write-gate.mjs", text, StringComparison.Ordinal);
            Assert.Matches(@"(?:guardWriteCall|requireWriteConsent)\(", code);
            // 글자만 남기고 동작을 죽이는 길(M-1 꼴)을 막는다.
            Assert.DoesNotMatch(@"if\s*\(\s*(?:false|0)\s*\)\s*(?:guardWriteCall|requireWriteConsent)", code);
            // 「거절 기대」 밝힘은 **EVF 측정 파일에서만** — 다른 파일이 쓰기를 밝혀 지나가는 길을 막는다.
            if (!fileName.StartsWith("evf-", StringComparison.OrdinalIgnoreCase))
            {
                Assert.DoesNotContain("REJECT_EXPECTED", code, StringComparison.Ordinal);
            }
        }
        Assert.True(writers >= 6, $"쓰는 스모크가 {writers}개로 세어졌다 — 훑기 자체가 헛도는 꼴");

        var gate = File.ReadAllText(Path.Combine(smoke, "write-gate.mjs"));
        Assert.Contains("HITPAN_SMOKE_ALLOW_WRITE", gate, StringComparison.Ordinal);
        Assert.Contains("process.exit(1)", gate, StringComparison.Ordinal);
        // 고침 7 ② — 주소를 **소문자로 내려** 견주고, 목록이 히트판 도메인 전체·설치 꼴·터널·사설 IP 를 덮는다.
        Assert.Contains("toLowerCase()", gate, StringComparison.Ordinal);
        Assert.Contains(".hitpan.kr", gate, StringComparison.Ordinal);
        Assert.Contains("trycloudflare.com", gate, StringComparison.Ordinal);
        Assert.Contains("192.168", gate, StringComparison.Ordinal);
        // 🔴 2026-11-29 §21 고침 8 ① ([3-V] 고침 7 N-1 — 좁은 되돌림) — 호스트 **끝의 점**을 떼고 견준다.
        //   `http://demo.hitpan.kr./api` 는 같은 서버로 가는데 `endsWith('.hitpan.kr')` 가 거짓이 되어 지났다.
        Assert.Contains("stripTrailingDot", gate, StringComparison.Ordinal);
        Assert.Matches(@"replace\(/\\\.\+\$/", gate);
        // 🔴 §21 고침 8 덧 — 내 변이 Y-2 실측에서 **이 닻이 초록이었다**: 정의만 남기고 `hostOf` 안에서 쓰지 않는
        //   되돌림을 못 잡았다(글자가 있다 ≠ 불린다 · 「게이트는 글자가 아니라 동작」). ⇒ 호스트를 뽑는 **두 갈래**
        //   (주소 꼴 · 주소 꼴이 아닐 때) 모두에서 실제로 불리는지 센다.
        var hostOfBody = Regex.Match(gate, @"function hostOf\(target\) \{(.*?)\n\}", RegexOptions.Singleline);
        Assert.True(hostOfBody.Success, "관문에 hostOf 가 없다 — 호스트를 뽑는 자리가 사라졌다");
        Assert.Equal(2, Regex.Matches(hostOfBody.Groups[1].Value, @"stripTrailingDot\(").Count);
        // 🔴 §21 고침 8 ② (N-2) — 호스트를 **못 읽으면 멈춘다**(「못 읽으면 막는 쪽」).
        Assert.Matches(@"test:\s*\(h\)\s*=>\s*h\s*===\s*''", gate);
        // 고침 7 ① — 쓰는 호출 앞에서 부르는 들목이 관문 쪽에 실재한다.
        Assert.Contains("export function guardWriteCall(", gate, StringComparison.Ordinal);

        // 🔴 2026-11-29 §21 고침 8 ③ ([3-V] 고침 7 N-3) — **원장 길에서는 「거절 기대」 밝힘을 받지 않는다.**
        //   [3-V] 변이 Y-1: evf 안에 `probeCall('POST','/api/stock/adjust',…)` 한 줄 → 닻 9/9 초록이고 동작으로도
        //   요청이 서버까지 갔다(동의 없음). 「밝힘은 evf 파일에서만」 은 **파일**을 재던 것이고 **길**을 안 봤다.
        //   ⇒ ⓐ 관문이 길 목록을 들고 ⓑ 밝힘보다 길을 먼저 보고 ⓒ 「부르지 말라」 를 돌려주고
        //     ⓓ 스모크가 그 판정을 **지키는지** 까지 센다.
        Assert.Contains("LEDGER_WRITE_PATHS", gate, StringComparison.Ordinal);
        Assert.Contains("function ledgerRuleOf(", gate, StringComparison.Ordinal);
        Assert.Contains("return false;", gate, StringComparison.Ordinal);
        var ledgerBlock = Regex.Match(gate, @"const LEDGER_WRITE_PATHS = \[(.*?)\n\];", RegexOptions.Singleline);
        Assert.True(ledgerBlock.Success, "관문에 원장 길 목록(LEDGER_WRITE_PATHS)이 배열 꼴로 없다");
        var ledgerRules = Regex.Matches(ledgerBlock.Groups[1].Value, @"test:\s*\(p\)").Count;
        Assert.True(ledgerRules >= 10,
            $"원장 길 칸이 {ledgerRules}개뿐이다 — 레포 실측 입구 24개를 덮는 묶음이 지워졌다(명세서 §21-3)");
        // 길 목록이 **실제로 겨누는** 자리 — 이름만 남고 속이 빠지는 길을 막는다.
        foreach (var mustCover in new[] { "stock", "adjust|transfer", "assemble|disassemble", "confirm", "collections|payments", "legacy-mdb" })
        {
            Assert.Contains(mustCover, ledgerBlock.Groups[1].Value, StringComparison.Ordinal);
        }
        // 밝힘(rejectExpected)을 보기 **전에** 길을 본다 — 순서가 뒤집히면 밝힘 한 글자로 다시 지난다.
        var guardBody = gate[gate.IndexOf("export function guardWriteCall(", StringComparison.Ordinal)..];
        var atLedger = guardBody.IndexOf("ledgerRuleOf(path)", StringComparison.Ordinal);
        var atReject = guardBody.IndexOf("opts.rejectExpected", StringComparison.Ordinal);
        Assert.True(atLedger >= 0 && atReject >= 0 && atLedger < atReject,
            "관문이 밝힘을 길보다 먼저 본다 — 원장 길이 밝힘으로 지나간다(N-3 되돌림)");

        // ⓓ 밝힘을 쓰는 스모크는 관문의 **판정을 지켜야** 한다(돌려주는 값을 버리면 요청이 그대로 나간다).
        foreach (var file in files.Where(f => File.ReadAllText(f).Contains("REJECT_EXPECTED", StringComparison.Ordinal)))
        {
            var code = string.Join("\n", File.ReadAllLines(file).Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));
            Assert.Matches(@"if\s*\(\s*!\s*guardWriteCall\(", code);
        }

        // ⓔ 🔴 **원장 길에 plain `probeCall` 이 붙은 자리 = 0.** 원장 길 두드림은 ledgerProbeCall 로만 적어,
        //   새 원장 길이 밝힘 한 글자로 조용히 들어오는 것을 사람이 눈으로 보게 한다.
        //   (이것은 **한 줄 안**을 보는 글자 닻이다 — 여러 줄로 쪼갠 호출은 못 본다. 그 구멍은 관문이 길로 막는다.)
        var ledgerMarks = new[] { "/confirm", "/cancel", "/stock/adjust", "/stock/transfer", "/bom/assemble",
                                  "/bom/disassemble", "/collections", "/payments", "/convert-to-", "/auto-orders",
                                  "/legacy-mdb", "/alerts/" };
        foreach (var file in files)
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                if (line.TrimStart().StartsWith("//", StringComparison.Ordinal)) continue;
                if (!Regex.IsMatch(line, @"(?<![A-Za-z])probeCall\(")) continue;
                var hit = ledgerMarks.FirstOrDefault(m => line.Contains(m, StringComparison.Ordinal));
                Assert.True(hit is null,
                    $"{Path.GetFileName(file)}:{i + 1} — 원장 길({hit}) 을 plain probeCall 로 두드린다. "
                    + "원장에 쌓이는 길은 ledgerProbeCall 로 적어라(관문은 동의 없으면 부르지 않는다).");
            }
        }

        // ⓕ 🔴 2026-11-29 §22 고침 9 ([3-V] 조-1) — **판매 전표 삭제**는 길 글자가 `/confirm`·`/cancel` 로
        //   끝나지 않아 위 마크가 못 본다. 쓰기 동사와 **함께** 볼 때만 센다(읽기 두드림이 거짓 빨강이 되면 안 된다).
        foreach (var file in files)
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                if (line.TrimStart().StartsWith("//", StringComparison.Ordinal)) continue;
                if (!Regex.IsMatch(line, @"(?<![A-Za-z])probeCall\(")) continue;
                if (!line.Contains("/sales/deliveries/", StringComparison.Ordinal)) continue;
                if (!Regex.IsMatch(line, @"['""](DELETE|PUT|PATCH)['""]")) continue;
                Assert.Fail(
                    $"{Path.GetFileName(file)}:{i + 1} — 판매 전표 삭제·수정(확정분이면 확정취소 사슬로 역 원장) 을 "
                    + "plain probeCall 로 두드린다. ledgerProbeCall 로 적어라(관문은 동의 없으면 부르지 않는다).");
            }
        }

        // ⓖ 🔴 관문 목록에 그 길이 **살아 있나** — 규칙을 지우면 이 닻이 빨강이 된다([3-V] 조-1 되돌림 막음).
        Assert.Contains(@"\/api\/sales\/deliveries\/[^/]+$", gate, StringComparison.Ordinal);

        foreach (var file in new[] { "evf-load.mjs", "evf-no-load.mjs" })
        {
            var text = File.ReadAllText(Path.Combine(smoke, file));
            Assert.Contains("itemId: refs.itemId", text, StringComparison.Ordinal);
            Assert.Contains("warehouseId: refs.warehouseId", text, StringComparison.Ordinal);
            Assert.Contains("aimsAt(r3, '수량')", text, StringComparison.Ordinal);
            Assert.Contains("aimsAt(r4, '단가')", text, StringComparison.Ordinal);
        }
    }

    // ──────────── 전수 게이트(S4 · S5)가 쓰는 자리 — 고침 5 ② ────────────

    // 🔴 길 글자를 쪼개 둔다 — 통째로 적으면 S4 가 이 파일의 대조군 글자를 호출자로 잡는다(S5 주석 참조).
    private const string RcRoute = "/api/purchase/" + "receipts";
    private const string PoRoute = "/api/purchase/" + "orders";

    /// <summary>레포 뿌리 — 시험 산출물 폴더를 잘못 집지 않게 <c>src</c> + <c>scripts</c> 둘로 가린다.</summary>
    /// <remarks>선례: <c>P0DeliveryPathGateTests.RepoRoot</c> · <c>AbsenceGuardTests.RepoRoot</c> 와 같은 꼴.</remarks>
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !(Directory.Exists(Path.Combine(dir.FullName, "src"))
                                 && Directory.Exists(Path.Combine(dir.FullName, "scripts"))))
            dir = dir.Parent;
        Assert.True(dir is not null, "레포 뿌리를 못 찾았다(src + scripts 폴더 기준).");
        return dir!.FullName;
    }

    /// <summary>레포의 <b>코드</b> 파일 전부 — 폴더·확장자를 사람이 골라 빠뜨리지 않게 훑는다(고침 5 ②).</summary>
    /// <remarks>
    /// 🔴 고침 4 의 전수가 틀린 까닭이 바로 <b>확장자 그물</b>이었다(<c>.mjs</c> 가 없었다) ⇒ 호출자가 살 수 있는
    /// 확장자를 넓게 받는다. 문서(<c>.md</c>)는 호출자가 아니라 설명이므로 세지 않는다(표 안의
    /// 「POST /api/purchase/orders」 가 거짓 빨강이 된다). 산출물·외부 묶음 폴더는 레포 코드가 아니다.
    /// </remarks>
    private static IEnumerable<string> RepoCodeFiles(string root)
    {
        // 🔴 2026-11-29 §19 고침 6 ⑦ⓐ ([3-V] 고침 5 재확인 V-2) — .yml·.bat 로 POST 하는 꼴이 그물 밖이었다.
        //   ⬛ 낡음: ".cs", ".js", ".mjs", ".cjs", ".ts", ".jsx", ".tsx", ".razor", ".sh", ".ps1", ".psm1", ".py", ".http"
        var exts = new[] { ".cs", ".js", ".mjs", ".cjs", ".ts", ".jsx", ".tsx", ".razor", ".sh", ".ps1", ".psm1", ".py", ".http",
                           ".yml", ".yaml", ".bat", ".cmd" };
        var skipDirs = new[] { ".git", "node_modules", "bin", "obj", ".vs", "packages", "dist", "TestResults", "artifacts" };

        foreach (var file in Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories))
        {
            if (!exts.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)) continue;

            var rel = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (rel.Split('/').Any(seg => skipDirs.Contains(seg, StringComparer.OrdinalIgnoreCase))) continue;

            yield return file;
        }
    }

    /// <summary>
    /// 저장 두 입구를 POST 하면서 멱등키를 싣지 않는 줄의 <b>번호(0 기준)</b>를 돌려준다(고침 5 ②).
    /// </summary>
    /// <remarks>
    /// ① 길이 <b>그 입구에서 끝나야</b> 센다 — <c>/confirm</c> · <c>/{id}</c> · <c>?from=</c> 는 다른 길이다.<br/>
    /// ② 주석 줄은 세지 않는다 — ⬛ 낡음 주석에 옛 호출이 살아 있어 고친 자리마다 거짓 빨강이 된다.<br/>
    /// ③ POST 표시는 <b>호출 덩이</b> 안에서 찾는다 — 생 <c>fetch</c> 는 <c>method: 'POST'</c> 가 다음 줄에 있다.<br/>
    /// ④ 키는 그 덩이 + <b>뒤쪽의 헤더 짓는 줄</b>에서 찾는다. 뒤 줄을 무조건 보면 <b>옆 호출의 키가 이 자리를
    ///    가려</b> 거짓 초록이 되므로(e2e 꼴: 키 없는 생성 다음 줄에 키 있는 확정), <c>Headers.Add</c>·
    ///    <c>Headers.TryAddWithoutValidation</c> 줄만 받아들인다.
    /// </remarks>
    private static List<int> FindKeylessSavePosts(IReadOnlyList<string> lines)
    {
        var hits = new List<int>();
        for (var i = 0; i < lines.Count; i++)
        {
            if (IsCommentLine(lines[i])) continue;
            if (!MentionsSaveEntrance(lines[i])) continue;

            var chunk = CallChunk(lines, i);
            if (!LooksLikePost(chunk)) continue;
            if (CarriesIdempotencyKey(chunk)) continue;

            hits.Add(i);
        }

        return hits;
    }

    private static bool IsCommentLine(string line)
    {
        var l = line.TrimStart();
        return l.StartsWith("//", StringComparison.Ordinal)
            || l.StartsWith("*", StringComparison.Ordinal)
            || l.StartsWith("#", StringComparison.Ordinal)
            || l.StartsWith("--", StringComparison.Ordinal)
            || l.StartsWith("@*", StringComparison.Ordinal)
            || l.StartsWith("<!--", StringComparison.Ordinal);
    }

    /// <summary>그 줄이 <b>저장 입구 자체</b>를 가리키는가 — 하위 길·질의문자열은 다른 길이라 세지 않는다.</summary>
    /// <remarks>
    /// 🔴 2026-11-29 §19 고침 6 ④·⑦ — ⓐ 쪼갠 글자(<c>'/api/purchase/' + 'receipts'</c>)를 이어 붙여 본다
    /// ([3-V] 가 실측으로 통과시킨 우회 1꼴 · <b>이 게이트 자신이 대조군에서 쓰는 수</b>라 가장 급했다),
    /// ⓑ 길을 <b>변수로 짠 꼴</b>(<c>`${{EP}}/receipts`</c> · <c>EP + '/receipts'</c>)도 저장 입구로 **센다**.
    /// ⓑ 는 완전히 가를 수 없는 꼴이라 <b>못 읽으면 막는 쪽</b>(빨강)으로 둔다 — 대신 그 때문에 거짓 빨강이 생기지
    /// 않는지는 S5 대조군 ⓗ·ⓘ·ⓙ 가 잰다(거짓 빨강은 게이트를 끄게 만든다).
    /// </remarks>
    private static bool MentionsSaveEntrance(string line)
    {
        // ⓐ 쪼갠 글자 이어 붙이기 — 글자 그대로만 보면 `'/api/purchase/' + 'receipts'` 가 그물을 빠져나간다.
        var joined = JoinSplitLiterals(line);

        foreach (var route in new[] { "api/purchase/orders", "api/purchase/receipts" })
        {
            var from = 0;
            while (from <= joined.Length - route.Length)
            {
                var at = joined.IndexOf(route, from, StringComparison.Ordinal);
                if (at < 0) break;

                var after = at + route.Length;

                // 길이 여기서 끝나야 저장 입구다. 뒤에 '/'·'?'·글자가 붙으면 확정·상세·조회 등 다른 길이다.
                if (EndsHere(joined, after)) return true;
                from = after;
            }
        }

        // ⓑ 길을 변수로 짠 꼴 — 앞 토막이 변수라 전체 길은 글자에 없다.
        foreach (var tail in new[] { "/orders", "/receipts" })
        {
            if (ComposedSaveEntranceTail(joined, tail)) return true;
        }

        return false;
    }

    /// <summary>길 글자가 그 자리에서 <b>끝나는가</b> — 뒤에 글자·'/'·'?' 가 붙으면 다른 길이다.</summary>
    private static bool EndsHere(string line, int after)
    {
        var c = after < line.Length ? line[after] : '\0';
        return c is '\0' or '\'' or '"' or '`' or ')' or ',' or ' ' or ';';
    }

    /// <summary>따옴표를 이어 붙인 글자 쪼갬을 되돌린다(<c>"/api/" + "x"</c> → <c>"/api/x"</c>).</summary>
    private static string JoinSplitLiterals(string line)
        => line.Replace("' + '", string.Empty, StringComparison.Ordinal)
               .Replace("\" + \"", string.Empty, StringComparison.Ordinal)
               .Replace("'+'", string.Empty, StringComparison.Ordinal)
               .Replace("\"+\"", string.Empty, StringComparison.Ordinal);

    /// <summary>길 뒤토막만 글자로 남은 꼴 — <c>`${EP}/receipts`</c> · <c>EP + '/receipts'</c>.</summary>
    private static bool ComposedSaveEntranceTail(string line, string tail)
    {
        foreach (var lead in new[] { "}" + tail, "+ '" + tail, "+ \"" + tail, "+'" + tail, "+\"" + tail })
        {
            var at = line.IndexOf(lead, StringComparison.Ordinal);
            while (at >= 0)
            {
                if (EndsHere(line, at + lead.Length)) return true;
                at = line.IndexOf(lead, at + 1, StringComparison.Ordinal);
            }
        }

        return false;
    }

    /// <summary>그 덩이가 멱등키를 <b>싣는가</b> — 글자든 상수든 같은 뜻이다.</summary>
    /// <remarks>
    /// 🔴 2026-11-29 §19 고침 6 ④ ([4] 고침 5 재확인 P2-B · 실측 D-E3) — 글자 <c>"Idempotency-Key"</c> 만 보면
    /// <c>IdempotencyConstants.HeaderName</c> 상수로 싣는 꼴이 <b>거짓 빨강</b>이 된다. 그 상수 꼴은
    /// <c>BomService</c>·<c>TaxInvoiceApiService</c>·<c>DeliveryService</c> 가 쓰는 <b>지금 레포의 다수 관례</b>다.
    /// </remarks>
    private static bool CarriesIdempotencyKey(string chunk)
        => chunk.Contains("Idempotency-Key", StringComparison.OrdinalIgnoreCase)
        || chunk.Contains("IdempotencyConstants.HeaderName", StringComparison.Ordinal);

    /// <remarks>
    /// 🔴 2026-11-29 §19 고침 6 ④·⑦ⓐ — 값싸게 넓힌 꼴: 소문자 <c>axios.post(</c>·<c>method: 'post'</c>
    /// ([4] 실측 M-4 의 거짓 초록) · <c>curl -X POST</c>([3-V] 가 통과시킨 우회 · <c>.sh</c> 는 그물에 있는데
    /// <c>-X POST</c> 를 못 읽어 안 걸렸다).
    /// </remarks>
    private static bool LooksLikePost(string chunk)
        => chunk.Contains("'POST'", StringComparison.Ordinal)
        || chunk.Contains("\"POST\"", StringComparison.Ordinal)
        || chunk.Contains("POST(", StringComparison.Ordinal)
        || chunk.Contains("HttpMethod.Post", StringComparison.Ordinal)
        || chunk.Contains("PostAsJsonAsync", StringComparison.Ordinal)
        || chunk.Contains("PostAsync", StringComparison.Ordinal)
        || chunk.Contains("'post'", StringComparison.OrdinalIgnoreCase)
        || chunk.Contains("\"post\"", StringComparison.OrdinalIgnoreCase)
        || chunk.Contains(".post(", StringComparison.OrdinalIgnoreCase)
        || chunk.Contains("-X POST", StringComparison.OrdinalIgnoreCase)
        || chunk.Contains("-XPOST", StringComparison.OrdinalIgnoreCase)
        || chunk.Contains("--request POST", StringComparison.OrdinalIgnoreCase);

    /// <summary>그 줄에서 시작하는 <b>호출 한 덩이</b>(괄호가 닫힐 때까지 · 최대 20줄) + 뒤쪽 헤더 짓는 줄.</summary>
    private static string CallChunk(IReadOnlyList<string> lines, int at)
    {
        var depth = 0;
        var opened = false;
        var end = Math.Min(lines.Count - 1, at + 20);

        for (var i = at; i <= end; i++)
        {
            foreach (var c in lines[i])
            {
                if (c is '(' or '{' or '[') { depth++; opened = true; }
                else if (c is ')' or '}' or ']') depth--;
            }

            if (opened && depth <= 0) { end = i; break; }
        }

        var body = lines.Skip(at).Take(end - at + 1).Where(l => !IsCommentLine(l));
        var chunk = string.Join("\n", body);

        // C# 은 헤더를 다음 문장에서 싣는다 — 그 꼴의 줄만 덧붙인다(옆 호출의 키에 가려지지 않게).
        // 🔴 2026-11-29 §19 고침 6 ① (PR #1058 · [4] 고침 5 재확인 P1-A) — 되돌아보기 창도 **주석을 세지 않는다**.
        //   ⬛ 낡음: for (var j = end + 1; j < Math.Min(lines.Count, end + 5); j++) { if (lines[j].Contains(…)) … }
        //   까닭 — 덩이 본문은 IsCommentLine 으로 걸렀는데 이 고리는 안 걸렀다. 그래서 ⬛ 낡음 주석 안에 글자로
        //   남은 옛 키 줄이 **초록을 공급**했다([4] 실측 M-2: 진짜 키 블록을 통째로 지우고 주석만 남기면 S4 초록 ·
        //   M-3b: 다른 호출자도 키를 지우고 「⬛ old: Headers.Add("Idempotency-Key"…)」 주석을 남기면 초록).
        //   레포 관례(#1 덮어쓰기 금지 · 「지우지 않고 상태만 바꾼다」)가 바로 그 주석을 남기라고 요구하므로,
        //   관례를 지킨 호출자가 게이트에 안 보였다 = 게이트가 존재하는 까닭이 그대로 남아 있었다.
        //   거꾸로 주석 한 줄만 지우면 진짜 키 줄이 창 밖으로 밀려 **거짓 빨강**이 났다([4] 실측 M-1).
        //   ⇒ 주석은 **건너뛰고 창 4줄에도 세지 않는다**. 이 한 줄로 거짓 초록 3꼴 + 거짓 빨강 1꼴이 함께 닫힌다.
        var looked = 0;
        for (var j = end + 1; j < lines.Count && looked < 4; j++)
        {
            if (IsCommentLine(lines[j])) continue;
            looked++;

            if (lines[j].Contains("Headers.TryAddWithoutValidation", StringComparison.Ordinal)
                || lines[j].Contains("Headers.Add", StringComparison.Ordinal))
            {
                chunk += "\n" + lines[j];
            }
        }

        return chunk;
    }

    // ──────────────────────────── 재는 자리 ────────────────────────────

    /// <summary>저장 입구와 <b>같은 메서드</b>에 <c>[IdempotencyKey]</c> 가 붙어 있는가(고침 4 ① · 고침 5 ④㉠).</summary>
    /// <remarks>
    /// 🔴 2026-11-29 §18 고침 5 ④㉠ ([3-V] V-2 ⒜) — <b>줄 인접</b>으로 재면 거짓 빨강이 난다.
    /// 변이: <c>[IdempotencyKey]</c> 를 <c>[HttpPost("orders")]</c> <b>위로</b> 올리면 C# 의미는 똑같은데
    /// (속성 순서는 의미에 영향이 없고 둘 다 <c>endpoint.Metadata</c> 로 들어가 미들웨어가 똑같이 찾는다)
    /// 시험만 빨개졌다. <b>거짓 빨강은 시험을 끄게 만든다.</b>
    /// <para>⬛ 낡음: <c>Assert.Equal("[IdempotencyKey]", controllerLines[at + 1]);</c></para>
    /// ⇒ 그 입구가 속한 <b>속성 묶음 전체</b>에서 찾는다(빈 줄은 건너뛰고, 속성이 아닌 줄 = 메서드 머리에서 멈춘다).
    /// 순서·줄 인접과 무관하게 같은 메서드에 붙어 있으면 합격이고, 다른 메서드로 새면 묶음이 끊겨 빨강이다.
    /// </remarks>
    private static void AssertIdempotentPost(List<string> controllerLines, string route)
    {
        var at = controllerLines.FindIndex(l => l == $"[HttpPost(\"{route}\")]");
        Assert.True(at >= 0, $"PurchaseController: [HttpPost(\"{route}\")] 를 찾지 못했다.");

        static bool IsAttr(string l) => l.StartsWith("[", StringComparison.Ordinal);
        static bool InCluster(string l) => IsAttr(l) || string.IsNullOrWhiteSpace(l);

        var from = at;
        while (from - 1 >= 0 && InCluster(controllerLines[from - 1])) from--;
        var to = at;
        while (to + 1 < controllerLines.Count && InCluster(controllerLines[to + 1])) to++;

        var cluster = controllerLines.GetRange(from, to - from + 1).Where(IsAttr).ToList();
        Assert.True(cluster.Contains("[IdempotencyKey]"),
            $"PurchaseController: [HttpPost(\"{route}\")] 메서드에 [IdempotencyKey] 가 없다 — 응답만 잃은 뒤의 " +
            $"재시도가 전표를 2장 만든다. 그 메서드의 속성 묶음 = 「{string.Join(" ", cluster)}」");
    }

    /// <summary>화면이 저장 호출에 멱등키 헤더를 실어 보내는가(고침 4 ①).</summary>
    private static void AssertSendsSaveKey(string page, string keyPrefix)
    {
        var code = CodeOnly(Section(
            TestSource.Read("src", "HitPan.Web", "Pages", "Purchase", page + ".razor.cs"),
            "Task SaveAsync"));
        // 🔴 2026-11-29 §19 고침 6 ④ ([4] 고침 5 재확인 P2-B · 실측 D-E3) — 상수 꼴도 키 전송으로 받는다.
        //   ⬛ 낡음: var line = code.Find(l => l.Contains("\"Idempotency-Key\"", StringComparison.Ordinal));
        //   까닭 — 화면 키를 IdempotencyConstants.HeaderName(= "Idempotency-Key") 으로 바꾸면 C# 의미는 똑같은데
        //   S3 만 빨개졌다(레포 다수 관례가 그 상수다). 거짓 빨강은 시험을 끄게 만든다.
        var line = code.Find(l => l.Contains("\"Idempotency-Key\"", StringComparison.Ordinal)
                               || l.Contains("IdempotencyConstants.HeaderName", StringComparison.Ordinal));
        Assert.False(string.IsNullOrEmpty(line),
            $"{page}.SaveAsync: 멱등키 헤더를 보내지 않는다 — 서버가 400 으로 저장을 전부 막는다.");
        Assert.Contains($"\"{keyPrefix}\"", line, StringComparison.Ordinal);
        Assert.Contains("_draft.Id", line, StringComparison.Ordinal);
    }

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

        // 🔴 2026-11-29 §17 고침 4 ② ([4] 재확인 P1-B) — 표시 이름이 「들어 있는지」 만 보면 거짓 초록이 된다.
        //   변이 V-B: Disabled="@(_isNew && _isSaving)" — 저장된 전표(_isNew == false)에서는 저장 중에도
        //   단추가 절대 회색이 되지 않는데 종전 글자 검사는 통과했다.
        //   그래서 식을 떼어 내 맨 바깥 || 항으로 가르고, 그 표시가 「단독 항」 인지를 잰다.
        //   ⬛ 낡음: Assert.Contains(flag, button[0][at..], StringComparison.Ordinal);
        var expr = DisabledExpression(page, onClick, button[0][at..]);
        var terms = SplitTopLevelOr(expr);

        // 🔴 2026-11-29 §18 고침 5 ④㉢ ([3-V] V-2 · [4] V-C) — 문구가 원인을 틀리게 알려 주면 고치는 사람이
        //   엉뚱한 자리를 본다. 종전 문구는 「&& 로 묶이면…」 뿐이라, 겉괄호(((x)))로 빨개졌을 때 거짓 안내였다.
        //   겉괄호는 이제 비교 전에 벗기므로(④㉡) 괄호 때문에 빨개지는 길은 없다 — 그 사실도 함께 알린다.
        Assert.True(terms.Any(t => string.Equals(t, flag, StringComparison.Ordinal)),
            $"{page}: {onClick} 단추의 Disabled 식에 「{flag}」 가 단독 항(또는 || 로만 이어진 항)으로 없다 — " +
            $"&& · ! · 비교식 안에 묶이면 그 표시 혼자서는 단추가 회색이 되지 않는다. " +
            $"(군더더기 겉괄호는 비교 전에 벗기므로 괄호 탓은 아니다.) " +
            $"지금 식 = 「{expr}」 · 가른 항 = 「{string.Join(" | ", terms)}」");
    }

    /// <summary><c>Disabled=</c> 뒤의 식 글자만 떼어 낸다. <c>@(…)</c> 는 식 안에 따옴표가 있어 괄호 짝으로 자른다.</summary>
    private static string DisabledExpression(string page, string onClick, string tailFromDisabled)
    {
        var q = tailFromDisabled.IndexOf('"');
        Assert.True(q >= 0, $"{page}: {onClick} 단추 Disabled 값의 따옴표를 찾지 못했다.");
        var body = tailFromDisabled[(q + 1)..].TrimStart();

        // Disabled="@_isSaving" 꼴 — 괄호가 없으면 닫는 따옴표까지가 식이다.
        if (!body.StartsWith("@(", StringComparison.Ordinal))
        {
            var end = body.IndexOf('"');
            Assert.True(end > 0, $"{page}: {onClick} 단추 Disabled 값이 닫히지 않았다.");
            return body[..end].Trim().TrimStart('@').Trim();
        }

        var depth = 0;
        for (var i = 1; i < body.Length; i++)
        {
            if (body[i] == '(') depth++;
            else if (body[i] == ')' && --depth == 0) return body[2..i].Trim();
        }

        Assert.Fail($"{page}: {onClick} 단추 Disabled=\"@(…)\" 의 괄호가 닫히지 않았다.");
        return string.Empty;
    }

    /// <summary>
    /// 군더더기 <b>겉괄호</b>를 벗긴다 — <c>((x))</c> → <c>x</c>(고침 5 ④㉡).
    /// </summary>
    /// <remarks>
    /// 🔴 2026-11-29 §18 고침 5 ④㉡ ([3-V] V-2 ⒝ · [4] V-C) — 항을 <b>글자로</b> 견주므로 무해한 괄호 하나에
    /// 거짓 빨강이 났다. 변이 <c>Disabled="@((_isSaving))"</c> 는 Razor 동작이 똑같은데 S1 이 빨개졌다.
    /// <para>
    /// 🔴 <c>(a) || (b)</c> 처럼 맨 앞 <c>(</c> 와 맨 끝 <c>)</c> 가 <b>짝이 아닌</b> 경우는 벗기지 않는다 —
    /// 괄호 깊이가 가운데서 0 이 되는지로 가린다. 따옴표 안의 괄호는 세지 않는다(<c>_status == "f(x)"</c>).
    /// </para>
    /// </remarks>
    private static string Unwrap(string expr)
    {
        var s = expr.Trim().TrimStart('@').Trim();
        while (s.Length >= 2 && s[0] == '(' && s[^1] == ')')
        {
            var depth = 0;
            var inString = false;
            var wraps = true;
            for (var i = 0; i < s.Length; i++)
            {
                var c = s[i];
                if (c == '"') { inString = !inString; continue; }
                if (inString) continue;

                if (c == '(') depth++;
                else if (c == ')') depth--;

                // 맨 끝보다 앞에서 깊이가 0 이 되면 맨 앞 괄호는 맨 끝 괄호의 짝이 아니다.
                if (depth == 0 && i < s.Length - 1) { wraps = false; break; }
            }

            if (!wraps) break;
            s = s[1..^1].Trim();
        }

        return s;
    }

    /// <summary>식을 <b>맨 바깥</b> <c>||</c> 로만 가른다 — 괄호 안 · 따옴표 안의 <c>||</c> 는 가르지 않는다.</summary>
    private static List<string> SplitTopLevelOr(string expr)
    {
        // 🔴 고침 5 ④㉡ — 가르기 전에 겉괄호를 벗긴다. @((a || b)) 같은 꼴도 두 항으로 제대로 갈라진다.
        expr = Unwrap(expr);

        var terms = new List<string>();
        var depth = 0;
        var inString = false;
        var start = 0;
        for (var i = 0; i < expr.Length; i++)
        {
            var c = expr[i];
            if (c == '"')
            {
                inString = !inString;
                continue;
            }

            if (inString) continue;

            if (c == '(') depth++;
            else if (c == ')') depth--;
            else if (c == '|' && depth == 0 && i + 1 < expr.Length && expr[i + 1] == '|')
            {
                terms.Add(expr[start..i]);
                i++;
                start = i + 1;
            }
        }

        terms.Add(expr[start..]);

        // 🔴 고침 5 ④㉡ — 항마다 겉괄호를 벗겨 견준다: 「(_isSaving)」 과 「_isSaving」 은 같은 항이다.
        return terms.Select(Unwrap).ToList();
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

        // 🔴 2026-11-29 §17 고침 4 ② ([4] 재확인 P1-B) — 순서만 보면 거짓 초록이 된다.
        //   변이 V-A: _isConfirming = true; 바로 아래 if (_draft.Lines.Count == 0) return; 한 줄.
        //   순서(켬 < try)는 그대로라 종전 검사는 통과했지만, 그 줄로 나가면 finally 를 못 지나
        //   확정이 영구히 굳는다 = 이번에 고친 결함 3 과 똑같은 증상이다.
        //   그래서 켠 자리와 try 사이에 실행되는 줄이 0 인지를 함께 잰다(빈 줄은 센 것이 아니다).
        var between = lines.Skip(setTrue + 1).Take(tryAt - setTrue - 1)
            .Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        Assert.True(between.Count == 0,
            $"{page}.{method}: {flag} = true 와 try 사이에 실행되는 줄이 {between.Count}개 있다 — " +
            $"그 줄로 나가면 막음이 굳는다: {string.Join(" / ", between)}");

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
