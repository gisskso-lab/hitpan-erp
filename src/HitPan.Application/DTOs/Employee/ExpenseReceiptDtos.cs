namespace HitPan.Application.DTOs.Employee;

/// <summary>20261230 결함 71 — 경비 영수증 파일 한 장.</summary>
public sealed class ExpenseReceiptFile
{
    public string OriginalName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public byte[] Content { get; set; } = [];
}

/// <summary>영수증을 다루는 사람. 모두 로그인 정보와 서버의 권한 확인에서만 채운다(#2).</summary>
/// <param name="EmployeeId">이어진 사원. 없으면 빈 값.</param>
/// <param name="CanViewAccounting">「회계」 조회.</param>
/// <param name="CanUpdateAccounting">「회계」 수정.</param>
public sealed record ExpenseReceiptActor(string? EmployeeId, bool CanViewAccounting, bool CanUpdateAccounting);
