using System.Text.RegularExpressions;

namespace HitPan.Backoffice.API.Security;

/// <summary>
/// 🔴 백오피스 금지필드 본문 검사 — <b>수신 최종 판정자</b>의 규칙 한 벌 (작14 B-4 문③ · C-4 승인 재스캔).
///
/// <para>ERP <c>ForbiddenFieldScanner</c> 와 <b>같은 규칙·같은 어휘</b>지만 <b>독립 복제</b>다
/// (백오피스는 ERP 프로젝트를 참조하지 않는다 — 경계 분리가 설계값이고, 구버전 ERP 가
/// 문①②를 뚫고 와도 이 문이 혼자 판정해야 한다).</para>
///
/// <para>🔴 <b>검사 순서가 규칙의 일부다</b>: 주민 → 카드(Luhn) → <b>사업자(3-2-5)</b> → 계좌.
/// 사업자번호가 계좌 모양보다 특정적이어서 먼저 와야 한다 — 뒤집으면 사업자번호가
/// <c>account_no</c> 로 잘못 잡힌다(2026-10-08 CI G-CS-5 실측 교훈).</para>
///
/// <para>걸린 <b>값은 어디에도 저장하지 않는다</b>(#22·#40) — 사유코드만 남긴다.</para>
/// </summary>
internal static class BoForbiddenFieldScanner
{
    private static readonly Regex BizNo = new(@"\b\d{3}-?\d{2}-?\d{5}\b", RegexOptions.Compiled);
    private static readonly Regex ResidentNo = new(@"\b\d{6}-\d{7}\b|\b\d{13}\b", RegexOptions.Compiled);
    private static readonly Regex CardShape = new(@"\b\d{4}([ -]?\d{4}){2,3}([ -]?\d{1,3})?\b", RegexOptions.Compiled);
    private static readonly Regex AccountShape = new(@"\b\d{2,6}-\d{2,6}-\d{2,8}\b", RegexOptions.Compiled);

    /// <summary>걸리면 사유코드, 깨끗하면 <c>null</c>.</summary>
    internal static string? Scan(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return null;
        if (ResidentNo.IsMatch(body)) return "resident_no";
        foreach (Match m in CardShape.Matches(body))
        {
            var digits = new string(m.Value.Where(char.IsDigit).ToArray());
            if (digits.Length is >= 13 and <= 19 && Luhn(digits)) return "card_no";
        }
        if (BizNo.IsMatch(body)) return "biz_no";          // 3-2-5 가 더 특정적 — 계좌보다 먼저
        if (AccountShape.IsMatch(body)) return "account_no";
        return null;
    }

    /// <summary>가림 글자 — 🔴 <b>숫자가 아닌 글자</b>여야 한다. 숫자로 가리면 가린 결과가 위
    /// <see cref="ResidentNo"/> 규칙에 다시 걸려 <see cref="Scan"/> 이 거절한다(CTO 전결 순 5 조건).</summary>
    internal const char MaskChar = '*';

    /// <summary>
    /// 🔴 20261223 F-S 순 5(<c>DF-B-131-⑷</c> · T-25 예-2 · 예-3 · 예-4) — 개인 식별번호 꼴만 가림 글자로 바꿔 돌려준다.
    ///
    /// <para>기대값(판정기준 :114 ~ :116 · DC-602 · DC-724 · 등급 A): 손 접수 글 · 지식 문서 본문에 식별번호 꼴이
    /// 있으면 <b>거절하지 않고 그 부분을 가려 저장</b> · 저장된 글에 원문 0 · 식별번호가 아닌 열세 자리 숫자도
    /// 거절 없이 저장(가림 여부는 판정 밖 — 이 함수는 낱말 경계 안 열세 자리를 모두 가린다 · 열세 자리 카드 꼴도 가려진다).</para>
    ///
    /// <para>🔴 <see cref="Scan"/> 과 기존 규칙 줄은 손대지 않는다 — ERP → 백오피스 수신 길이 같은 <see cref="Scan"/> 을
    /// 쓰고 거기는 계속 거절이다(3시스템 경계 · 수신 길 손 0). 이 함수는 본사 사람이 직접 적는 세 자리
    /// (전화 · 손 접수 · 지식 문서 새로 등재 · 개정)에서만 <see cref="Scan"/> <b>앞에</b> 불린다 → 가린 뒤
    /// 카드 · 사업자 · 계좌 꼴은 <see cref="Scan"/> 이 그대로 거절한다.</para>
    ///
    /// <para>🔴 가리기 전 값은 어디에도 남기지 않는다(로그 · 예외 글 0 · #22 · #40) — 이 함수는 기록을 하지 않는다.</para>
    /// </summary>
    internal static string MaskResidentNo(string? body)
    {
        if (string.IsNullOrEmpty(body)) return body ?? "";
        return ResidentNo.Replace(body, m => new string(m.Value.Select(c => char.IsDigit(c) ? MaskChar : c).ToArray()));
    }

    private static bool Luhn(string digits)
    {
        int sum = 0; bool alt = false;
        for (int i = digits.Length - 1; i >= 0; i--)
        {
            int d = digits[i] - '0';
            if (alt) { d *= 2; if (d > 9) d -= 9; }
            sum += d; alt = !alt;
        }
        return sum % 10 == 0;
    }
}
