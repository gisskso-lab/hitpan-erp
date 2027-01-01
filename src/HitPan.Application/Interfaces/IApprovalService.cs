using HitPan.Application.DTOs.Approval;

namespace HitPan.Application.Interfaces;

/// <summary>결재 서비스 인터페이스</summary>
public interface IApprovalService
{
    // ── 결재 설정 ──
    Task<List<ApprovalSettingDto>> GetSettingsAsync(string tenantId, CancellationToken ct = default);
    Task SaveSettingAsync(SaveApprovalSettingRequest request, string tenantId, string userId, CancellationToken ct = default);

    // ── 결재 라인 ──
    Task<List<ApprovalLineDto>> GetLinesAsync(string tenantId, string docType, CancellationToken ct = default);
    Task SaveLinesAsync(SaveApprovalLinesRequest request, string tenantId, CancellationToken ct = default);

    // ── 결재 문서 ──
    Task<string> CreateApprovalAsync(CreateApprovalRequest request, string tenantId, string userId, string userName, CancellationToken ct = default);
    Task<List<ApprovalDocumentDto>> GetPendingAsync(string tenantId, string employeeId, CancellationToken ct = default);
    Task<List<ApprovalDocumentDto>> GetSentAsync(string tenantId, string employeeId, CancellationToken ct = default);
    Task<List<ApprovalDocumentDto>> GetCompletedAsync(string tenantId, string employeeId, CancellationToken ct = default);
    // ── 결재관리 필터 (작20260824작1 ②) ──
    // 🔴 위 3개(Pending·Sent·Completed)를 대체하지 않는다 — 사이드바 배지·실측 스크립트가 쓴다.
    /// <summary>결재관리 목록 — 필터1(scope) × 필터2(docType).</summary>
    Task<List<ApprovalDocumentDto>> GetDocumentsAsync(
        string tenantId, string employeeId, string scope, string? docType, CancellationToken ct = default);

    /// <summary>필터2 콤보에 넣을 문서종류 목록(그룹웨어 것만).</summary>
    List<ApprovalDocTypeDto> GetFilterDocTypes();

    /// <summary>업무 문서 하나의 결재 결과를 누구에게 알릴지(20261230 결함 22). 신청자를 못 찾으면 null.</summary>
    Task<ApprovalResultTarget?> GetResultTargetAsync(string tenantId, string docType, string refId, CancellationToken ct = default);

    Task<ApprovalDetailDto?> GetDetailAsync(string approvalId, string tenantId, CancellationToken ct = default);

    /// <summary>상세 창용. 볼 수 있는 사람이 아니면 null(없는 문서와 같은 답).</summary>
    Task<ApprovalDetailDto?> GetDetailForViewerAsync(string approvalId, string tenantId, string viewerEmployeeId, CancellationToken ct = default);

    /// <summary>취소된 결재를 다시 올린다. 신청자 본인이나 대표만, 업무 문서가 아직 대기일 때만.</summary>
    Task ResubmitAsync(string approvalId, string tenantId, string actorEmployeeId, CancellationToken ct = default);
    Task<ProcessApprovalResult> ProcessAsync(string approvalId, ProcessApprovalRequest request, string tenantId, string employeeId, string employeeName, CancellationToken ct = default);
}
