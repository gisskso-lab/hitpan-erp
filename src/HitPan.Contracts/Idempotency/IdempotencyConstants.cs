namespace HitPan.Contracts.Idempotency;

// 멱등 처리 표준 상수 (DESIGN_PRINCIPLES §5.3)
public static class IdempotencyConstants
{
    // 표준 헤더명
    public const string HeaderName = "Idempotency-Key";

    // 20270101 — 앞서 끝난 일의 답을 다시 준 것이라는 표시(답에 붙는다)
    public const string ReplayedHeaderName = "Idempotency-Replayed";

    // 20270101 — 재고를 바꾸는 문이 원장에 적을 번호(HttpContext.Items). 키에서 지은 것이라 같은 키는 늘 같다.
    public const string StockWorkIdItem = "StockWorkId";

    // TTL — 24시간 (사장님 결재 사항 §5.3)
    public static readonly TimeSpan DefaultTtl = TimeSpan.FromHours(24);

    // 정리 주기
    public static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);

    // 키 길이 제약 (UUID v4 권장이지만 클라이언트 자유)
    public const int MinKeyLength = 8;
    public const int MaxKeyLength = 64;
}
