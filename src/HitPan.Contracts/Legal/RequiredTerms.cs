namespace HitPan.Contracts.Legal;

/// <summary>
/// 지금 동의받아야 하는 약관 판. 서버 차단 · 로그인 · 상태 조회 · 동의 저장 · 약관 화면 · 안내 띠가 모두 이 자리를 읽는다.
/// </summary>
/// <remarks>
/// <para>네 장(서비스 · 개인정보 · 구독·환불 · 데이터 주권)을 묶은 번호다. 한 장만 바뀌어도 올리고,
/// 글이 안 바뀐 장은 그 문서의 번호를 그대로 둔다.</para>
/// <para>올리면 이미 쓰는 사람도 다시 동의해야 한다. 옛 동의 기록은 지우거나 고치지 않는다.</para>
/// <para>v2.1.0 = 구독·환불 약관 제1조를 바꿈(DC-755 · 2026-12-28 시행).</para>
/// </remarks>
public static class RequiredTerms
{
    public const string Version = "v2.1.0";
}
