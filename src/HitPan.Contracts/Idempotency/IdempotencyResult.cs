namespace HitPan.Contracts.Idempotency;

// 멱등 처리 결과 (미들웨어 → 액션 흐름 추적용)
public sealed record IdempotencyResult(
    int StatusCode,
    string ResponseBody,
    bool FromCache,
    DateTime ExpiresAt);

// 멱등 키 충돌 시 사용자 응답 표준 본문
//   같은 키 + 다른 본문 → 409 Conflict
public sealed record IdempotencyConflictResponse(
    string Error,
    string Message)
{
    public static IdempotencyConflictResponse SameKeyDifferentBody() =>
        new(
            Error: "idempotency_key_conflict",
            Message: "이 내용은 앞서 다른 값으로 이미 저장됐습니다. 목록에서 먼저 확인해 주세요.");

    // 20270101 — 같은 키의 앞 요청이 아직 끝나지 않음
    public static IdempotencyConflictResponse StillWorking() =>
        new(
            Error: "idempotency_key_in_progress",
            Message: "같은 내용을 아직 처리하고 있습니다. 잠시 뒤 목록에서 먼저 확인해 주세요.");

    // 20270101 — 처리하던 중에 DB 연결이 끊겨 됐는지 모름
    public static IdempotencyConflictResponse Unknown() =>
        new(
            Error: "idempotency_outcome_unknown",
            Message: "처리됐는지 확인하지 못했습니다. 목록에서 먼저 확인해 주세요.");

    // 20270101 — 앞서 한 일인지 볼 수 없어 시작하지 않음
    public static IdempotencyConflictResponse NotReadable() =>
        new(
            Error: "idempotency_not_readable",
            Message: "지금 처리할 수 없어 시작하지 않았습니다. 잠시 뒤 다시 눌러 주세요.");
}
