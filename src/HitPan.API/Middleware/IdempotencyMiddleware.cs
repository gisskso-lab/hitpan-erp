using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Dapper;
using HitPan.Contracts.Idempotency;

namespace HitPan.API.Middleware;

// Idempotency-Key 헤더 처리 미들웨어 (DESIGN_PRINCIPLES §5.3, 작업지시서 20260425작4)
//
// 동작:
//   1. [IdempotencyKey] 데코레이터가 붙은 액션에만 적용 (옵트인)
//   2. 헤더 없으면 400 BadRequest
//   3. 헤더 + 캐시 적중 + request_hash 일치 → 캐시된 응답 반환 (실제 핸들러 미호출)
//   4. 헤더 + 캐시 적중 + request_hash 불일치 → 409 Conflict (같은 키 다른 본문)
//   5. 헤더 + 캐시 미스 → 정상 처리 → 응답 캐싱 (TTL 24h)
//   6. 20270101 — 같은 키는 한 번에 하나만 처리한다. 먼저 온 것이 끝나기 전에 또 오면 기다렸다가 3 · 4번으로 답한다.
//   7. 20270101 — 키 기록을 읽지 못하면 처리하지 않는다(503). 앞서 한 일을 새 일로 보고 또 하면 재고가 두 번 움직인다.
//   8. 20270101 — 재고를 바꾸는 문(StockSource)은 키로 지은 번호를 원장에 적는다. 키 기록이 없어도 원장을 보고 다시 하지 않는다.
//      수금 · 지급 등록(DF-E-228-⑷)도 같다. 그때의 장부는 collections · payments 다.
//
// 데코레이터 미부착 액션은 본 미들웨어가 그대로 통과시킨다 (성능 영향 0).
public sealed class IdempotencyMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<IdempotencyMiddleware> _logger;

    public IdempotencyMiddleware(RequestDelegate next, ILogger<IdempotencyMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, IDbConnection db)
    {
        var endpoint = context.GetEndpoint();
        var attr = endpoint?.Metadata.GetMetadata<IdempotencyKeyAttribute>();

        // 데코레이터 미부착 → 통과
        if (attr is null)
        {
            await _next(context);
            return;
        }

        var key = context.Request.Headers[IdempotencyConstants.HeaderName].ToString();

        // 헤더 누락
        if (string.IsNullOrWhiteSpace(key))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new
            {
                error = "idempotency_key_required",
                message = "화면이 예전 것입니다. 새로 고침(F5)한 뒤 다시 해 주세요."   // 지금 화면은 늘 번호를 보낸다
            });
            return;
        }

        if (key.Length is < IdempotencyConstants.MinKeyLength or > IdempotencyConstants.MaxKeyLength)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new
            {
                error = "idempotency_key_invalid_length",
                message = $"멱등키 길이는 {IdempotencyConstants.MinKeyLength}~{IdempotencyConstants.MaxKeyLength} 사이여야 합니다."
            });
            return;
        }

        // 테넌트 식별 (TenantMiddleware가 먼저 실행되어 Items["TenantId"] 채움)
        var tenantId = context.Items["TenantId"] as string ?? string.Empty;
        if (string.IsNullOrEmpty(tenantId))
        {
            // 인증 통과한 액션에서 tenantId가 비면 자체 모순 — TenantMiddleware가 잡았어야 함
            _logger.LogWarning("Idempotency: tenantId 비어있음. 라우트={Route}", context.Request.Path);
            await _next(context);
            return;
        }

        // 요청 본문 해시 (같은 키 + 다른 본문 차단용)
        context.Request.EnableBuffering();
        var requestHash = await ComputeBodyHashAsync(context.Request.Body);
        context.Request.Body.Position = 0;

        // 20270101 — 「찾아보고, 없으면 처리하고, 끝나면 적는다」 사이에 같은 키가 또 들어오면 둘 다 처리된다. 찾기 전에 키를 차지한다.
        //   잠금은 연결이 쥐므로 따로 연 연결을 쓴다. 업무 코드가 제 연결을 닫아도 풀리지 않는다.
        await using var gateScope = context.RequestServices.CreateAsyncScope();
        var gate = (DbConnection)gateScope.ServiceProvider.GetRequiredService<IDbConnection>();
        if (gate.State != ConnectionState.Open) await gate.OpenAsync(context.RequestAborted);
        var gateName = await TakeKeyAsync(gate, tenantId, key, context.RequestAborted);
        if (gateName is null)
        {
            _logger.LogWarning("Idempotency: 같은 키의 앞 요청이 끝나지 않음. tenant={Tenant} 라우트={Route}", tenantId, context.Request.Path);
            context.Response.StatusCode = StatusCodes.Status409Conflict;
            await context.Response.WriteAsJsonAsync(IdempotencyConflictResponse.StillWorking());
            return;
        }

        try
        {
            // 누른 사람의 연결이 끊겨도 시작한 일은 끝까지 하고 답을 적어 둔다. 도중에 멈추면 저장은 됐는데 기록이 없어 다시 누를 때 또 처리된다.
            context.RequestAborted = CancellationToken.None;
            await HandleAsync(context, db, attr, tenantId, key, requestHash);
        }
        finally
        {
            await ReleaseKeyAsync(gate, gateName);
        }
    }

    private async Task HandleAsync(
        HttpContext context, IDbConnection db, IdempotencyKeyAttribute attr, string tenantId, string key, string requestHash)
    {
        // 기존 캐시 조회. 읽지 못하면 앞서 한 일인지 모르므로 시작하지 않는다(20270101 — 전에는 새 요청처럼 처리했다).
        CachedRow? cached;
        string? workId = null;
        var alreadyDone = false;
        try
        {
            if (db is DbConnection { State: not ConnectionState.Open } closed) await closed.OpenAsync();
            cached = await db.QueryFirstOrDefaultAsync<CachedRow>(
                """
                SELECT request_hash AS RequestHash,
                       status_code  AS StatusCode,
                       response_body AS ResponseBody,
                       expires_at   AS ExpiresAt
                  FROM idempotency_keys
                 WHERE tenant_id = @TenantId AND idempotency_key = @Key AND expires_at > NOW(6)
                 LIMIT 1
                """,
                new { TenantId = tenantId, Key = key });
            if (attr.StockSource is not null)
            {
                workId = KeyedId.Of(attr.StockSource, tenantId, key);
                context.Items[IdempotencyConstants.StockWorkIdItem] = workId;
                alreadyDone = cached is null && await IsInBooksAsync(db, attr.StockSource, tenantId, workId);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Idempotency 기록을 읽지 못해 처리하지 않음: tenant={Tenant} key={Key} 라우트={Route}",
                tenantId, key, context.Request.Path);
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsJsonAsync(IdempotencyConflictResponse.NotReadable());
            return;
        }

        if (cached is not null)
        {
            // 같은 키 + 다른 본문 → 충돌
            if (!string.Equals(cached.RequestHash, requestHash, StringComparison.Ordinal))
            {
                context.Response.StatusCode = StatusCodes.Status409Conflict;
                await context.Response.WriteAsJsonAsync(IdempotencyConflictResponse.SameKeyDifferentBody());
                _logger.LogInformation(
                    "Idempotency 충돌: tenant={Tenant} key={Key} 라우트={Route}",
                    tenantId, key, context.Request.Path);
                return;
            }

            // 같은 키 + 같은 본문 → 캐시된 응답 반환
            context.Response.StatusCode = cached.StatusCode;
            context.Response.Headers[IdempotencyConstants.ReplayedHeaderName] = "true";
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsync(cached.ResponseBody);
            _logger.LogInformation(
                "Idempotency 캐시 적중: tenant={Tenant} key={Key} 라우트={Route} status={Status}",
                tenantId, key, context.Request.Path, cached.StatusCode);
            return;
        }

        // 키 기록은 없는데 장부에 이 번호가 있다 — 앞서 끝난 일이다.
        if (alreadyDone)
        {
            _logger.LogWarning("Idempotency: 키 기록 없이 장부에 이미 있는 일. tenant={Tenant} key={Key} 라우트={Route}", tenantId, key, context.Request.Path);
            context.Response.Headers[IdempotencyConstants.ReplayedHeaderName] = "true";
            await context.Response.WriteAsJsonAsync(new { message = DoneText });
            return;
        }

        // 캐시 미스 → 응답을 가로채 캐싱
        var originalBody = context.Response.Body;
        await using var capture = new MemoryStream();
        context.Response.Body = capture;

        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            context.Response.Body = originalBody;
            if (workId is null || !await AnswerByBooksAsync(context, db, attr.StockSource!, tenantId, workId, ex)) throw;
            return;
        }

        if (workId is not null && context.Response.StatusCode >= 400)
        {
            context.Response.Body = originalBody;
            if (await AnswerByBooksAsync(context, db, attr.StockSource!, tenantId, workId, null)) return;
        }

        // 캐싱 대상 상태 (2xx만 캐시)
        var shouldCache = context.Response.StatusCode is >= 200 and < 300;
        capture.Position = 0;
        var responseBody = await new StreamReader(capture, Encoding.UTF8).ReadToEndAsync();

        // 답을 보내기 전에 적는다 — 보내다 끊겨도 기록은 남는다.
        if (shouldCache) await StoreAsync(context, db, attr, tenantId, key, requestHash, responseBody);

        // 원본 응답 스트림에 그대로 복사
        capture.Position = 0;
        context.Response.Body = originalBody;
        await capture.CopyToAsync(originalBody);
    }

    private const string DoneText = "반영됐습니다.";

    /// <summary>재고 일이 실패로 끝났을 때 장부를 보고 답을 정한다. 실제로는 반영됐으면 됐다고, 연결이 끊겨 모르면 모른다고 답한다.</summary>
    /// <returns>정말 안 된 것이면 거짓. 그때는 서비스가 낸 실패를 그대로 보낸다.</returns>
    /// <remarks>실패라고 답하면 화면이 키를 버리고 새 키로 다시 눌러 두 번 된다.</remarks>
    private async Task<bool> AnswerByBooksAsync(HttpContext context, IDbConnection db, string source, string tenantId, string workId, Exception? error)
    {
        bool done, known;
        try
        {
            // 일한 연결이 살아 있어야 거래가 되돌려졌다고 말할 수 있다. 새로 연 연결로는 아직 확정 중인지 가리지 못한다.
            known = db.State == ConnectionState.Open;
            done = known && await IsInBooksAsync(db, source, tenantId, workId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "재고 일이 반영됐는지 읽지 못함: tenant={Tenant} 일={WorkId}", tenantId, workId);
            (known, done) = (false, false);
        }

        if (known && !done) return false;
        _logger.LogWarning(error, "재고 일이 실패로 끝났으나 {Outcome}: tenant={Tenant} 라우트={Route} 일={WorkId}",
            done ? "장부에는 반영됨" : "연결이 끊겨 됐는지 모름", tenantId, context.Request.Path, workId);
        context.Response.ContentLength = null;
        context.Response.StatusCode = done ? StatusCodes.Status200OK : StatusCodes.Status409Conflict;
        await context.Response.WriteAsJsonAsync<object>(done ? new { message = DoneText } : IdempotencyConflictResponse.Unknown());
        return true;
    }

    /// <summary>이 번호의 일이 장부에 있는가. 실사는 차이가 없으면 원장에 줄이 없으므로 실사 기록으로 본다. 수금 · 지급은 지운 줄도 「한 번 된 일」이라 is_active 를 안 가린다.</summary>
    private static async Task<bool> IsInBooksAsync(IDbConnection db, string source, string tenantId, string workId)
        => await db.ExecuteScalarAsync<int?>(source switch
            {
                StockSources.Adjust => "SELECT 1 FROM stock_adjust_logs WHERE adjust_id = @WorkId AND tenant_id = @TenantId LIMIT 1",
                StockSources.Collection => "SELECT 1 FROM collections WHERE collection_id = @WorkId AND tenant_id = @TenantId LIMIT 1",
                StockSources.Payment => "SELECT 1 FROM payments WHERE payment_id = @WorkId AND tenant_id = @TenantId LIMIT 1",
                _ => "SELECT 1 FROM stock_ledger WHERE tenant_id = @TenantId AND source_type = @Source AND source_id = @WorkId LIMIT 1",
            },
            new { TenantId = tenantId, Source = source, WorkId = workId }) is not null;

    private async Task StoreAsync(
        HttpContext context, IDbConnection db, IdempotencyKeyAttribute attr, string tenantId, string key, string requestHash, string responseBody)
    {
        var ttlSeconds = attr.OverrideTtlSeconds ?? (int)IdempotencyConstants.DefaultTtl.TotalSeconds;
        var expiresAt = DateTime.UtcNow.AddSeconds(ttlSeconds);

        // SkipCacheBody면 응답 본문은 비우고 메타만 저장 (재요청 시 본문 재생성 필요)
        var bodyToStore = attr.SkipCacheBody ? string.Empty : responseBody;

        try
        {
            await db.ExecuteAsync(
                """
                INSERT INTO idempotency_keys
                  (tenant_id, idempotency_key, endpoint, request_hash, status_code, response_body, expires_at)
                VALUES
                  (@TenantId, @Key, @Endpoint, @Hash, @Status, @Body, @ExpiresAt)
                ON DUPLICATE KEY UPDATE
                  expires_at = VALUES(expires_at)
                """,
                new
                {
                    TenantId = tenantId,
                    Key = key,
                    Endpoint = $"{context.Request.Method} {context.Request.Path}",
                    Hash = requestHash,
                    Status = context.Response.StatusCode,
                    Body = bodyToStore,
                    ExpiresAt = expiresAt
                });
        }
        catch (Exception ex)
        {
            // 일은 끝났으므로 답은 보낸다. 같은 키가 또 오면 전표 · 원장의 번호(KeyedId)나 전표의 상태가 막는다.
            _logger.LogWarning(ex,
                "Idempotency 기록 저장 실패: tenant={Tenant} key={Key}",
                tenantId, key);
        }
    }

    private const int WaitSeconds = 30;

    /// <summary>키를 차지하고 잠금 이름을 돌려준다. 앞 요청이 기다리는 동안 안 끝나면 null.</summary>
    private static async Task<string?> TakeKeyAsync(IDbConnection gate, string tenantId, string key, CancellationToken ct)
    {
        // 키 표의 유일 키는 대소문자를 가리지 않는다. 잠금 이름은 64자까지라 해시로 줄인다.
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{tenantId}|{key.Trim()}".ToLowerInvariant()));
        var name = "hp_idem_" + Convert.ToHexString(hash)[..48];
        var got = await gate.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT GET_LOCK(@Name, @Wait)", new { Name = name, Wait = WaitSeconds }, commandTimeout: WaitSeconds + 15, cancellationToken: ct));
        return got == 1 ? name : null;
    }

    private async Task ReleaseKeyAsync(IDbConnection gate, string name)
    {
        try
        {
            await gate.ExecuteScalarAsync<int?>("SELECT RELEASE_LOCK(@Name)", new { Name = name });
        }
        catch (Exception ex)
        {
            // 연결이 끊긴 것이면 DB 가 이미 풀었다. 업무는 끝났으므로 답은 그대로 보낸다.
            _logger.LogWarning(ex, "Idempotency 키 잠금을 풀지 못했습니다");
        }
    }

    private static async Task<string> ComputeBodyHashAsync(Stream body)
    {
        using var sha = SHA256.Create();
        var bytes = await sha.ComputeHashAsync(body);
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private sealed record CachedRow(string RequestHash, int StatusCode, string ResponseBody, DateTime ExpiresAt);
}
