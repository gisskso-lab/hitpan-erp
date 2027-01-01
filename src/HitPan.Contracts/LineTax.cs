namespace HitPan.Contracts;

/// <summary>
/// 전표 한 줄의 공급가와 부가세 셈. 화면과 서버가 이 하나를 같이 쓴다(20261229 결함 49).
/// </summary>
/// <remarks>
/// 세율 10%는 여기 한 곳에만 적는다. 다른 곳에 <c>0.1m</c> 을 적으면 면세 · 영세 품목에 세금이 붙는다.
/// 20261230 D9 2번 — 1원 미만은 남기지 않는다. 세금은 회사가 고른 끝전 설정(<c>tenant_settings.vat_round_type</c>)대로, 공급가는 늘 반올림.
/// 설정은 부르는 쪽이 넘긴다. 이 파일은 서버도 함께 쓰므로 회사 설정을 여기 담아 두면 회사끼리 섞인다.
/// </remarks>
public static class LineTax
{
    /// <summary>끝전 설정 「반올림」. 설정이 없거나 모르는 값이면 이것으로 셈한다.</summary>
    public const string Round = "round";

    /// <summary>끝전 설정 「버림」.</summary>
    public const string Truncate = "truncate";

    private const decimal VatRate = 0.1m;

    /// <summary>부가세가 붙는 품목인가. 면세 · 영세가 아니면 과세이고, 빈 값도 과세로 본다.</summary>
    public static bool IsTaxable(string? taxType)
        => (taxType ?? string.Empty).Trim().ToLowerInvariant() is not ("exempt" or "zero" or "zero_rate" or "tax_free");

    /// <summary>원 단위로 만든다. 크기로 셈한 뒤 부호를 붙이므로, 같은 금액의 판매와 반품은 늘 0원으로 지워진다.</summary>
    /// <param name="mode">끝전 설정. <c>truncate</c> · <c>floor</c> 는 버림, <c>ceil</c> 은 올림, 그 밖은 반올림(5는 올림).</param>
    public static decimal ToWon(decimal amount, string? mode)
    {
        var size = Math.Abs(amount);
        var won = (mode ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            Truncate or "floor" => decimal.Floor(size),
            "ceil" => decimal.Ceiling(size),
            _ => decimal.Round(size, 0, MidpointRounding.AwayFromZero)
        };
        return amount < 0m && won != 0m ? -won : won;
    }

    /// <summary>줄 공급가를 원 단위로. 끝전 설정은 부가세만 정하므로 공급가는 늘 반올림이다.</summary>
    public static decimal WonSupply(decimal supply) => ToWon(supply, Round);

    /// <summary>수량 × 단가의 공급가. 원 단위.</summary>
    public static decimal SupplyOf(decimal qty, decimal unitPrice) => WonSupply(qty * unitPrice);

    /// <summary>할인을 담은 단가. 수량 × 단가가 공급가와 다르면(할인한 줄) 공급가 ÷ 수량이다. 단가 칸이 소수 둘째 자리까지라 거기서 반올림한다.</summary>
    /// <remarks>수주와 명세서에는 할인율 칸이 없다. 할인 앞 단가를 그대로 넘기면 뒤에서 수량 × 단가로 다시 셈할 때 할인이 사라진다.</remarks>
    public static decimal UnitOf(decimal supply, decimal qty, decimal unitPrice)
        => qty <= 0m || SupplyOf(qty, unitPrice) == supply ? unitPrice : decimal.Round(supply / qty, 2, MidpointRounding.AwayFromZero);

    /// <summary>공급가의 부가세. 원 단위.</summary>
    /// <param name="mode">이 회사의 끝전 설정.</param>
    public static decimal VatOf(decimal supply, string? taxType, string? mode)
        => IsTaxable(taxType) ? ToWon(supply * VatRate, mode) : 0m;
}
