namespace HitPan.Web.Services;

/// <summary>
/// 🔴 2026-11-29 CTO 전결 3 ⓐ (PR #1058 고침 2) —
/// <b>전표 줄의 창고 id 를 「지금 쓰는 창고」 로 맞춘다.</b> 화면이 저장 요청을 만들기 직전에 한 번 부른다.
/// </summary>
/// <remarks>
/// 🔴 <b>왜 생겼나</b> — 후9(전결 1 · K4)가 매입 W5 · 발주 W4 저장 입구를 「그 회사 + 활성 창고만」 으로 좁혔다.
///   그런데 매입명세서 · 발주 화면에는 <b>[복사]</b> 가 있고(불러온 전표를 그대로 복사해 새로 저장),
///   매입명세서는 <b>수정 API 가 없어</b> 불러온 전표를 고쳐 [저장] 해도 같은 신규 입구로 간다.
///   줄 창고는 복사 때 손대지 않으므로 예전에 쓰다 <b>쉬게 한 창고</b> 가 그대로 나가 400 이 되고,
///   화면에는 줄 창고 칸도 줄 지우는 손도 없어 <b>그 문서 안에서 풀 길이 0</b> 이었다(전결 3 §0 · §2).
///
/// 🔴 <b>왜 화면에서 푸나</b> — 서버 W4 · W5 를 「회사만」 으로 되돌리면 쉬게 한 창고로 <b>새 입고</b> 가 들어가고,
///   재고 조정 · 이관은 활성 창고만 다루므로 그 재고를 어디로도 뺄 수 없다(숨은 재고 · 전결 3 §2 (나) 반려).
///   그래서 서버 가드는 한 글자도 건드리지 않고, 요청을 <b>만드는 자리</b> 에서 창고를 맞춘다.
///
/// 🔴 <b>반자동</b>(사장님 원칙 — 제안 → 사람 확정) — 이 규칙은 <b>값만</b> 정한다. 바꿀 줄이 있을 때
///   사람에게 묻는 일은 화면이 한다(<see cref="CountInactive"/> 로 센 뒤 확인창). 조용히 바꾸지 않는다.
///
/// 🔴 <b>목록을 못 읽었으면 아무것도 바꾸지 않는다</b> — <c>api/warehouses</c> 가 실패해 빈 목록이 오면
///   「전부 쉬는 창고」 로 보여 멀쩡한 줄까지 옮긴다. 그 경우는 줄 값을 <b>그대로</b> 두고 서버 판정에 맡긴다.
///
/// 🔴 <b>Blazor 의존 0 · BCL 만</b> — 시험 프로젝트가 소스만 링크해 <b>실제로 불러</b> 잰다
///   (<c>HitPan.Tests.csproj</c> · <c>DocumentLineWarehouseRuleTests</c> · <see cref="ApiErrorText"/> 와 같은 방식).
///
/// 🔴 <b>견주기는 <c>OrdinalIgnoreCase</c></b> — 출하 DDL <c>warehouses</c> 콜레이션이 <c>utf8mb4_unicode_ci</c> 라
///   서버 셈이 대소문자를 가리지 않는다. 화면이 더 깐깐하면 멀쩡한 줄을 쉬는 줄로 잘못 센다.
/// </remarks>
public static class DocumentLineWarehouseRule
{
    /// <summary>
    /// 줄 하나가 저장 요청에 실어 보낼 창고 id 를 정한다.
    /// </summary>
    /// <param name="lineId">줄에 적힌 창고 id(비어 있을 수 있다).</param>
    /// <param name="fallbackId">
    /// 대신 쓸 창고 id — 매입명세서는 머리 입고창고, 발주는 <c>null</c>(창고 칸이 없고 입고 때 서버가 채운다).
    /// </param>
    /// <param name="activeIds">지금 쓰는(활성) 창고 id 목록. <b>비어 있으면 목록을 못 읽은 것</b>으로 본다.</param>
    /// <returns>저장에 쓸 창고 id. 빈 글자는 <c>null</c> 로 돌려준다.</returns>
    public static string? Resolve(string? lineId, string? fallbackId, IReadOnlyCollection<string>? activeIds)
    {
        // 줄이 비었으면 늘 대신 쓸 값 — 활성 목록을 못 읽었어도 같다(화면 새 줄과 같은 길).
        if (string.IsNullOrWhiteSpace(lineId))
        {
            return Blank(fallbackId);
        }

        // 목록을 못 읽었다 → 아무것도 바꾸지 않는다.
        if (activeIds is null || activeIds.Count == 0)
        {
            return lineId;
        }

        // MUT-C1: 「활성 목록에 없으면 fallback」 을 뺀다 — 늘 줄 값을 그대로 내놓는다.
        return lineId;
    }

    /// <summary>
    /// 줄 가운데 <b>쉬는 창고가 든 줄</b> 이 몇 개인지 센다(확인창에 보일 수).
    /// </summary>
    /// <param name="lineIds">줄 창고 id 들.</param>
    /// <param name="activeIds">지금 쓰는(활성) 창고 id 목록. 비어 있으면 <b>0</b>(목록을 못 읽었으므로 판정하지 않는다).</param>
    /// <returns>쉬는 창고가 든 줄 수. 빈 칸인 줄은 세지 않는다(그 줄은 머리 창고를 받는 정상 길).</returns>
    public static int CountInactive(IEnumerable<string?>? lineIds, IReadOnlyCollection<string>? activeIds)
    {
        if (lineIds is null || activeIds is null || activeIds.Count == 0)
        {
            return 0;
        }

        var count = 0;
        foreach (var id in lineIds)
        {
            if (string.IsNullOrWhiteSpace(id)) continue;
            if (!Contains(activeIds, id)) count++;
        }

        return count;
    }

    /// <summary>활성 목록에 그 id 가 있는가(대소문자 무시).</summary>
    private static bool Contains(IReadOnlyCollection<string> activeIds, string id)
    {
        foreach (var active in activeIds)
        {
            // MUT-C3: OrdinalIgnoreCase → Ordinal (대소문자를 가린다).
            if (string.Equals(active, id, StringComparison.Ordinal)) return true;
        }

        return false;
    }

    /// <summary>빈 글자 · 공백만은 <c>null</c> 로 — 서버 「빈 칸 = 기본창고 채움」 길을 그대로 쓴다.</summary>
    private static string? Blank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value;
}
