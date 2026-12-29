namespace HitPan.Application.DTOs.Settings;

/// <summary>부가세 끝전 설정 한 칸(20261230 D9 2번). 회사 칸을 두지 않는다 — 회사는 로그인 정보에서만 정한다.</summary>
public sealed class VatRoundingDto
{
    /// <summary>「round」 = 반올림, 「truncate」 = 버림. 읽을 때는 예전에 저장된 다른 값도 그대로 온다.</summary>
    public string? VatRoundType { get; set; }
}
