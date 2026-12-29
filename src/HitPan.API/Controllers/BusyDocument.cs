namespace HitPan.API.Controllers;

/// <summary>두 사람이 얽힌 전표를 함께 처리해 데이터베이스가 한쪽을 물렸을 때(교착) 쓰는 번호와 글(20261229).</summary>
internal static class BusyDocument
{
    public const int DeadlockNumber = 1213;
    public const string Message = "다른 전표를 처리하는 중입니다. 잠시 뒤 다시 눌러 주세요.";
}
