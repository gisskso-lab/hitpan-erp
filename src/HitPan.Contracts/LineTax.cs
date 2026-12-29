namespace HitPan.Contracts;

/// <summary>
/// 전표 한 줄의 부가세 셈. 화면과 서버가 이 하나를 같이 쓴다(20261229 결함 49).
/// </summary>
/// <remarks>세율 10%는 여기 한 곳에만 적는다. 다른 곳에 <c>0.1m</c> 을 적으면 면세 · 영세 품목에 세금이 붙는다.</remarks>
public static class LineTax
{
    private const decimal VatRate = 0.1m;

    /// <summary>부가세가 붙는 품목인가. 면세 · 영세가 아니면 과세이고, 빈 값도 과세로 본다.</summary>
    public static bool IsTaxable(string? taxType)
        => (taxType ?? string.Empty).Trim().ToLowerInvariant() is not ("exempt" or "zero" or "zero_rate" or "tax_free");

    /// <summary>공급가의 부가세. 소수 둘째 자리까지, 5는 올림(지금 전표 화면과 같은 반올림).</summary>
    public static decimal VatOf(decimal supply, string? taxType)
        => IsTaxable(taxType) ? decimal.Round(supply * VatRate, 2, MidpointRounding.AwayFromZero) : 0m;
}
