using HitPan.Application.DTOs.Employee;

namespace HitPan.Application.Interfaces;

/// <summary>인사·근태 통합 서비스</summary>
public interface IHrService
{
    // 출퇴근
    // 20261229 결함 4 — 목록 둘은 「전부 여부」와 「내 번호」를 따로 받는다. 기본값이 없어 빠뜨리면 빌드가 걸린다. 구현 1 = HrService(#12).
    Task<List<AttendanceDto>> GetAttendanceAsync(string tenantId, DateTime? from, DateTime? to, string? employeeId,
        bool seesAll, string? viewerEmployeeId, CancellationToken ct = default);
    Task<string> CheckInAsync(string tenantId, string employeeId, CheckInOutRequest req, CancellationToken ct = default);
    Task CheckOutAsync(string tenantId, string employeeId, CancellationToken ct = default);

    // 🔴 대리 근태 — 계정 없는 직원분. 작(2026-08-21) 작10 A.
    //    권한 HR_PROXY(5축 밖 별도 항목·기본 OFF)로만 통제된다.
    //    🚨 구현체는 대상 사원의 테넌트 소속을 반드시 검증한다(헌법 #2).
    /// <param name="actorEmployeeId">누른 사원 번호. 비면 대표 계정이어야 한다. 아니면 <see cref="UnauthorizedAccessException"/>.</param>
    /// <param name="actorUserId">누른 계정 번호. 감사 기록에 남는다.</param>
    Task<string> CheckInProxyAsync(string tenantId, string targetEmployeeId, string? actorEmployeeId, CheckInOutRequest req, CancellationToken ct = default, string? actorUserId = null);
    Task CheckOutProxyAsync(string tenantId, string targetEmployeeId, string? actorEmployeeId, CancellationToken ct = default, string? actorUserId = null);
    /// <summary>20261229 결함 13 — 대신 넣을 수 있는 재직자 명단(이름과 부서만). 구현 1 = HrService(#12).</summary>
    Task<List<AttendanceProxyCandidateDto>> GetProxyCandidatesAsync(string tenantId, CancellationToken ct = default);

    // 🆕 20260928작4 쿨타임 §6 · C-5 — 자동 로그아웃으로 적힌 퇴근 고치기 · 고치기 이력 (추가 · #1 · #12 구현 1 = HrService).
    //    tenantId = JWT · editorUserId = JWT(고친 사람). attendanceId 는 반드시 WHERE tenant_id 로 가둔다(#2 · G-C12).
    Task<EditCheckOutResult> EditCheckOutAsync(string tenantId, string attendanceId, string editorUserId, EditCheckOutRequest req, CancellationToken ct = default);
    /// <summary>20261230 결함 70 — 사람이 하루의 표시(정상 · 지각 · 결근)를 바꾼다. 기록이 없는 날이면 출근 시각이 빈 줄을 만든다. 사유와 이력이 남는다.</summary>
    Task<EditCheckOutResult> MarkAttendanceAsync(string tenantId, string editorUserId, MarkAttendanceRequest req, CancellationToken ct = default);
    /// <summary>이력. <c>null</c> = 우리 회사에 그런 근태 행이 없다(404).</summary>
    Task<List<AttendanceEditHistoryDto>?> GetCheckOutHistoryAsync(string tenantId, string attendanceId, CancellationToken ct = default);

    // 초과근무
    Task<List<OvertimeDto>> GetOvertimeAsync(string tenantId, DateTime? from, DateTime? to,
        bool seesAll, string? viewerEmployeeId, CancellationToken ct = default, string? viewerUserId = null);
    Task<string> CreateOvertimeAsync(CreateOvertimeRequest req, string tenantId, string employeeId, CancellationToken ct = default);
    Task<bool> ApproveOvertimeAsync(string overtimeId, string tenantId, string action, CancellationToken ct = default,
        string? actorEmployeeId = null, string? actorName = null, string? actorUserId = null);

    // HR 경비신청
    Task<List<HrExpenseRequestDto>> GetHrExpensesAsync(string tenantId, string? employeeId, CancellationToken ct = default);
    Task<string> CreateHrExpenseAsync(CreateHrExpenseRequest req, string tenantId, string employeeId, CancellationToken ct = default);

    /// <summary>
    /// 이 경비 신청이 <b>실제로 결재에 올라갔는지</b> 본다. 작(2026-08-13) 단계7.
    /// </summary>
    /// <remarks>
    /// 🔴 단계3 P0-1 교훈 — 결재 설정이 꺼져 있으면 결재 생성이 <b>조용히 건너뛴다</b>.
    /// 화면이 "신청했습니다" 만 띄우면 직원은 올라간 줄 알고 문서는 갇힌다.
    /// </remarks>
    Task<(bool Created, string? SkipReason)> CheckHrExpenseApprovalAsync(
        string tenantId, string requestId, CancellationToken ct = default);
}
