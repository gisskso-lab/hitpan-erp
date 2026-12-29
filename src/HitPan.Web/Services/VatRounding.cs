using HitPan.Contracts;

namespace HitPan.Web.Services;

/// <summary>이 브라우저에 로그인한 회사의 부가세 끝전 설정(20261230 D9 2번).</summary>
/// <remarks>
/// 브라우저 하나에는 한 회사만 로그인하므로 한 자리에 담아도 섞이지 않는다. 서버와 함께 쓰는 <c>HitPan.Contracts</c> 에는 두지 않는다.
/// 못 읽었으면 「반올림」으로 보이고, 저장할 때 서버가 회사 설정대로 바로잡는다.
/// </remarks>
public static class VatRounding
{
    /// <summary>전표 화면의 세금 셈이 쓰는 값.</summary>
    public static string Current { get; private set; } = LineTax.Round;

    /// <summary>서버에서 읽은 값을 담는다. 빈 값은 「반올림」이다. 로그아웃할 때도 빈 값으로 부른다.</summary>
    public static void Set(string? mode) => Current = string.IsNullOrWhiteSpace(mode) ? LineTax.Round : mode.Trim();
}
