using HitPan.Application.DTOs.Employee;

namespace HitPan.Application.Interfaces;

/// <summary>20261230 결함 69 — 근태 월마감. 회계 월마감과 다르고, 급여로 넘기지 않는다.</summary>
public interface IAttendanceClosingService
{
    Task<AttendanceClosingDto> GetAsync(string tenantId, string month, string? viewerEmployeeId, CancellationToken ct = default, string? viewerUserId = null);

    /// <summary>마감을 올린다. 돌려주는 글 = 다음에 누가 무엇을 하면 마감되는지.</summary>
    Task<string> SubmitAsync(string tenantId, string month, string requesterEmployeeId, CancellationToken ct = default);

    /// <summary>그 달에 올린 마감의 번호. 없으면 null. 결과 메시지를 누구에게 보낼지 찾을 때 쓴다.</summary>
    Task<string?> FindIdAsync(string tenantId, string month, CancellationToken ct = default);

    /// <summary>근태 화면에서 승인 · 반려. 대표만 된다.</summary>
    Task<string> DecideAsync(string tenantId, DecideAttendanceClosingRequest req, string? actorEmployeeId, string? actorName, CancellationToken ct = default,
        string? actorUserId = null);
}
