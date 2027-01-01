namespace HitPan.Application.DTOs.Approval;

/// <summary>업무 화면 목록의 한 줄 가운데 결재가 걸릴 수 있는 것(연차 · 휴직 · 초과근무 · 경비).</summary>
public interface IApprovalRow
{
    /// <summary>대기 중인 결재 문서가 걸려 있는가.</summary>
    bool InApproval { get; set; }

    /// <summary>결재 중이어도 보는 사람이 이 화면에서 처리할 수 있는가. 결재 중이 아닌 줄에는 뜻이 없다. 막는 것은 서버다.</summary>
    bool CanProcess { get; set; }
}
