using HitPan.Application.Interfaces;

namespace HitPan.API.Services;

/// <summary>
/// 결재 결과를 <b>신청자</b>에게 메신저로 알린다. 결재관리와 업무 화면(연차 · 휴직 · 초과근무 · 경비)이 함께 쓴다(20261230 결함 22).
/// </summary>
/// <remarks>
/// <para>
/// 사장님(2026-08-13): <i>"그룹웨어 문서 승인 혹은 반려시, 최초 발신인(신청자)에게 메시지 보내야됨"</i> /
/// <i>"반려되었습니다. 혹은 승인되었습니다."</i>
/// </para>
/// <para>
/// 알림(종)이 아니라 메시지다. 대화방에 남고 읽음이 찍힌다. 둘 다 보내면 같은 소식이 두 번 온다.
/// 보내는 이는 결재한 사람이다. 반려되면 그 방에서 바로 되물을 수 있어야 한다.
/// </para>
/// <para>
/// 🔴 <b>결과가 정해지고 저장까지 끝난 뒤에만</b> 부른다. 중간 단계 승인에는 부르지 않는다.
/// 발송이 실패해도 결재는 그대로다. 까닭은 기록으로 남긴다(헌법 #15).
/// 요청의 취소 표를 받지 않는다. 저장 직후 누른 사람의 연결이 끊겨도 메시지는 간다(20261231).
/// </para>
/// </remarks>
public sealed class ApprovalResultNotifier
{
    private readonly IApprovalService _approvalService;
    private readonly IChatService _chatService;
    private readonly ILogger<ApprovalResultNotifier> _logger;

    public ApprovalResultNotifier(IApprovalService approvalService, IChatService chatService, ILogger<ApprovalResultNotifier> logger)
    {
        _approvalService = approvalService;
        _chatService = chatService;
        _logger = logger;
    }

    /// <param name="docType">결재 문서 종류. <c>leave</c> · <c>absence</c> · <c>overtime</c> · <c>expense</c> …</param>
    /// <param name="refId">업무 문서 번호</param>
    /// <param name="actorEmployeeId">승인 · 반려한 사원 번호</param>
    public async Task NotifyAsync(string tenantId, string docType, string refId, string? actorEmployeeId, bool approved)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(actorEmployeeId)) return;   // 보낼 사람이 사원과 이어져 있지 않다
            var target = await _approvalService.GetResultTargetAsync(tenantId, docType, refId, CancellationToken.None);
            if (target is null)
            {
                _logger.LogWarning("결재 결과를 알릴 신청자를 찾지 못했습니다 — {DocType} {RefId}", docType, refId);
                return;
            }

            // 사장님이 직접 쓰신 문구 그대로. 결재 문서가 없으면 누를 곳도 없으므로 둘째 줄을 뺀다.
            var body = $"\"{target.DocName}\" 가 {(approved ? "승인되었습니다." : "반려되었습니다.")}";
            if (target.ApprovalId is null)
                await _chatService.SendApprovalMessageAsync(tenantId, actorEmployeeId, target.EmployeeId, body, "", "", "", CancellationToken.None);
            else
                await _chatService.SendApprovalMessageAsync(tenantId, actorEmployeeId, target.EmployeeId,
                    $"{body}\n클릭하시면 {target.DocName} 결재와 연결됩니다.", "approval_sent", target.ApprovalId, target.DocName, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "결재 결과 메시지 발송 실패 — {DocType} {RefId} 는 정상 처리됨", docType, refId);
        }
    }
}
