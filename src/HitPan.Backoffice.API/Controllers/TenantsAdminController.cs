using Dapper;
using HitPan.Backoffice.API.Filters;
using HitPan.Backoffice.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;

namespace HitPan.Backoffice.API.Controllers;

// 고객사 관리 API — 본사 어드민 (사장님 결재 2026-06-04, 헌법 #35)
//
// 권한: [BoPermission] DB 저장 정책 검사
//   - tenants.list
//   - tenants.detail
//   - tenants.suspend (owner/platform_owner 기본)
//   - tenants.activate
//
// 헌법 정합:
//   #15 — 빈 catch 금지
//   #18·#22 — 본사 백오피스 DB(tenants 메타만, 평문 사업자번호는 ERP 로컬)
//   #20 — 가입 → 활성 → 정지/복구 끊김 0
//   20261223작4 L4 (DF-B-029-⑸) — 삭제는 정지 · 대기 고객만. 그 밖은 아무것도 안 지우고 409 (DeletableStatuses)
[ApiController]
[Route("api/backoffice/tenants")]
[Authorize]
public class TenantsAdminController : ControllerBase
{
    private readonly IConfiguration _config;
    private readonly ILogger<TenantsAdminController> _logger;
    private readonly IWebhookOutboundService _webhook;
    private readonly ICloudflareDomainService _cfDomain;

    // 20261223작4 L4 — 고객 삭제를 허용하는 상태(허용 목록 · 이 한 곳만 본다).
    //   근거: DC-723 본4 「쓰고 있는 고객사는 정지부터 해야만 지울 수 있게」 · T-22 예-4 · CTO 가름 Q-2 ㉮(정지 · 대기만).
    //   active · trial · 모르는 값 · 새로 생기는 값은 모두 거절된다. DC-739 가 상태 값을 더하면 정지 입구와 같이 대조.
    private static readonly HashSet<string> DeletableStatuses = new(StringComparer.Ordinal) { "suspended", "pending" };

    public TenantsAdminController(
        IConfiguration config,
        ILogger<TenantsAdminController> logger,
        IWebhookOutboundService webhook,
        ICloudflareDomainService cfDomain)
    {
        _config = config;
        _logger = logger;
        _webhook = webhook;
        _cfDomain = cfDomain;
    }

    [HttpGet]
    [BoPermission("tenants.list")]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] string? search, CancellationToken ct)
    {
        try
        {
            await using var db = await OpenAsync(ct);
            var where = new List<string>();
            var param = new DynamicParameters();
            if (!string.IsNullOrWhiteSpace(status) && status != "all")
            {
                where.Add("status = @Status");
                param.Add("Status", status);
            }
            if (!string.IsNullOrWhiteSpace(search))
            {
                where.Add("(company_name LIKE @Q OR tenant_code LIKE @Q)");
                param.Add("Q", $"%{search}%");
            }
            var sql = @"
                SELECT
                    CAST(tenant_id AS CHAR) AS TenantId,
                    tenant_code AS TenantCode,
                    company_name AS CompanyName,
                    tel AS Tel,
                    status AS Status,
                    is_locked_from_landing AS IsLocked,
                    trial_ends_at AS TrialEndsAt,
                    bootstrap_at AS BootstrapAt,
                    created_at AS CreatedAt
                FROM tenants
                " + (where.Count > 0 ? "WHERE " + string.Join(" AND ", where) : "") + @"
                ORDER BY created_at DESC
                LIMIT 500";

            var rows = (await db.QueryAsync<TenantRow>(sql, param)).AsList();
            // 🔴 20261102작 (설계 §3): 「ERP 설치」 판정은 둘째 문장이 맡는다. 실패해도 목록은 산다.
            await TenantInstallStateReader.FillAsync(db, rows, _logger, ct);
            // 🔴 지시서 §8-2: 시각은 고객 1건을 볼 때만 내보낸다. 목록은 칩만 쓰므로 전 고객분을 한 응답에 싣지 않는다.
            foreach (var row in rows) row.LastErpStartAt = null;
            return Ok(new { success = true, items = rows });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[TenantsAdmin] 목록 조회 실패");
            return StatusCode(500, new { success = false, message = "목록 조회 중 오류가 발생했습니다." });
        }
    }

    [HttpGet("{id}")]
    [BoPermission("tenants.detail")]
    public async Task<IActionResult> Get(string id, CancellationToken ct)
    {
        try
        {
            await using var db = await OpenAsync(ct);
            var row = await db.QueryFirstOrDefaultAsync<TenantDetailRow>(@"
                SELECT
                    CAST(t.tenant_id AS CHAR) AS TenantId,
                    t.tenant_code AS TenantCode,
                    t.company_name AS CompanyName,
                    t.tel AS Tel,
                    t.status AS Status,
                    t.is_locked_from_landing AS IsLocked,
                    t.trial_ends_at AS TrialEndsAt,
                    t.bootstrap_at AS BootstrapAt,
                    t.created_at AS CreatedAt,
                    t.updated_at AS UpdatedAt,
                    CAST(t.reseller_id AS CHAR) AS ResellerId,
                    r.reseller_name AS ResellerName,
                    r.reseller_code AS ResellerCode,
                    t.max_users AS MaxUsers,
                    LEFT(t.license_key_hash, 12) AS LicenseHashPrefix,
                    t.subscription_tier AS SubscriptionTier,
                    t.ai_mode AS AiMode,
                    t.ai_token_monthly_limit AS AiTokenMonthlyLimit,
                    -- Z2 (20261006작8 갈래 가 · 작지 §5 확인 실물): 이 고객사가 어느 가입서에
                    --   키(FK)로 묶였나 — 화면 글자 한 줄의 받침. NULL = 옛 데이터(글자 폴백).
                    (SELECT ls.signup_id FROM landing_signups ls
                      WHERE ls.tenant_id = t.tenant_id
                      ORDER BY ls.submitted_at DESC LIMIT 1) AS LinkedSignupId,
                    (SELECT ls.submitted_at FROM landing_signups ls
                      WHERE ls.tenant_id = t.tenant_id
                      ORDER BY ls.submitted_at DESC LIMIT 1) AS LinkedSignupSubmittedAt
                FROM tenants t
                LEFT JOIN resellers r ON r.reseller_id = t.reseller_id
                WHERE t.tenant_id = @Id",
                new { Id = id });
            if (row is null)
                return NotFound(new { success = false, message = "고객사를 찾을 수 없습니다." });

            // 결제 이력 최근 10건 (메타만, 카드정보 0건)
            var payments = await db.QueryAsync<PaymentMetaRow>(@"
                SELECT
                    order_id AS OrderId,
                    amount AS Amount,
                    method AS Method,
                    status AS Status,
                    approved_at AS ApprovedAt,
                    created_at AS CreatedAt
                FROM tenant_payments
                WHERE signup_token IN (
                    SELECT signup_token FROM landing_signups WHERE company_name = @CompanyName
                )
                ORDER BY created_at DESC
                LIMIT 10",
                new { row.CompanyName });

            // 🔴 20261102작 (설계 §3 · 지시서 §8-1): 목록과 같은 판정 한 벌. 실패해도 상세는 산다.
            //    결제 조회 뒤라야 한다 — 판정 중 연결이 끊기면 같은 연결의 다음 문장이 던져 상세가 500 이 된다(G-6ⓔ).
            await TenantInstallStateReader.FillAsync(db, new[] { row }, _logger, ct);

            return Ok(new { success = true, item = row, payments });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[TenantsAdmin] 상세 조회 실패 id={Id}", id);
            return StatusCode(500, new { success = false, message = "상세 조회 중 오류가 발생했습니다." });
        }
    }

    [HttpPost("{id}/suspend")]
    [BoPermission("tenants.suspend")]
    public async Task<IActionResult> Suspend(string id, [FromBody] StatusChangeRequest req, CancellationToken ct)
    {
        if (req is null || string.IsNullOrWhiteSpace(req.Reason))
            return BadRequest(new { success = false, message = "정지 사유를 입력해주세요." });

        try
        {
            await using var db = await OpenAsync(ct);
            var affected = await db.ExecuteAsync(@"
                UPDATE tenants
                SET status = 'suspended', updated_at = UTC_TIMESTAMP()
                WHERE tenant_id = @Id AND status = 'active'",
                new { Id = id });
            if (affected == 0)
                return BadRequest(new { success = false, message = "활성 상태인 고객사만 정지할 수 있습니다." });

            await _webhook.EmitSubscriptionChangedAsync(id, ct);
            _logger.LogInformation("[TenantsAdmin] suspended id={Id} reason={Reason}", id, req.Reason);
            return Ok(new { success = true, message = "고객사가 일시 정지되었습니다." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[TenantsAdmin] 정지 처리 실패 id={Id}", id);
            return StatusCode(500, new { success = false, message = "정지 처리 중 오류가 발생했습니다." });
        }
    }

    [HttpPost("{id}/activate")]
    [BoPermission("tenants.activate")]
    public async Task<IActionResult> Activate(string id, CancellationToken ct)
    {
        try
        {
            await using var db = await OpenAsync(ct);
            var affected = await db.ExecuteAsync(@"
                UPDATE tenants
                SET status = 'active', updated_at = UTC_TIMESTAMP()
                WHERE tenant_id = @Id AND status IN ('suspended', 'pending')",
                new { Id = id });
            if (affected == 0)
                return BadRequest(new { success = false, message = "정지·대기 상태인 고객사만 복구할 수 있습니다." });

            await _webhook.EmitSubscriptionChangedAsync(id, ct);
            _logger.LogInformation("[TenantsAdmin] activated id={Id}", id);
            return Ok(new { success = true, message = "고객사가 활성화 복구되었습니다." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[TenantsAdmin] 활성화 처리 실패 id={Id}", id);
            return StatusCode(500, new { success = false, message = "활성화 처리 중 오류가 발생했습니다." });
        }
    }

    // 봉합 v1.2.5 (2026-06-11): 영역 삭제 + DNS 자동 정리
    //  사장님 의중: "삭제된 테넌트 코드에 서브도매인 주소와 DNS가 정리되지 않으면 안되.
    //               좀비처럼 남아있는거나 마찬가지임"
    //  봉합: tenants 영역 + landing_signups 영역 + Cloudflare DNS 영역 일괄 정리
    [HttpDelete("{id}")]
    [BoPermission("tenants.suspend")]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        try
        {
            await using var db = await OpenAsync(ct);

            // 도메인 별칭 영역 저장된 영역 먼저 확인
            var domainAlias = await db.QueryFirstOrDefaultAsync<string?>(
                "SELECT domain_alias FROM tenants WHERE tenant_id = @Id",
                new { Id = id });

            if (string.IsNullOrEmpty(domainAlias))
                return NotFound(new { success = false, message = "고객사를 찾을 수 없습니다." });

            // 1) 백오피스 DB 영역 정리 (tenants + landing_signups + 백오피스 소속 tenant_*)
            //    데이터 흐름도 정정 (사장님 결재 2026-06-18, 헌법 #22):
            //      tenant_certificates(인증서 PFX 민감)·tenant_settings(ERP 업무설정)는 ERP 로컬 전용 →
            //      백오피스 DB에 존재하지 않으므로 정리 대상 아님. 해당 DELETE 제거.
            // tenant_id 컬럼 보유 자식 테이블 정리 (서버 DB 실측 확인 2026-07-04, 헌법 #13)
            await db.ExecuteAsync("DELETE FROM tenant_devices WHERE tenant_id = @Id", new { Id = id });
            await db.ExecuteAsync("DELETE FROM tenant_etax_settings WHERE tenant_id = @Id", new { Id = id });
            await db.ExecuteAsync("DELETE FROM tenant_rewards WHERE tenant_id = @Id", new { Id = id });
            await db.ExecuteAsync("DELETE FROM serial_verify_attempts WHERE tenant_id = @Id", new { Id = id });

            var companyName = await db.QueryFirstOrDefaultAsync<string>(
                "SELECT company_name FROM tenants WHERE tenant_id = @Id",
                new { Id = id });

            // tenant_payments 봉합 (사장님 결재 2026-07-04, 헌법 #13):
            //   tenant_payments 에는 tenant_id 컬럼이 없다(서버 DB 실측 확인). 결제는 signup_token 으로
            //   landing_signups 와 연결된다. 회사명 → landing_signups.signup_token → tenant_payments 삭제.
            //   기존 'DELETE ... WHERE tenant_id' 는 Unknown column 500(삭제 전면 실패)의 진범이었음.
            if (!string.IsNullOrEmpty(companyName))
            {
                var signupTokens = (await db.QueryAsync<string>(
                    "SELECT signup_token FROM landing_signups WHERE company_name = @Name",
                    new { Name = companyName })).AsList();

                if (signupTokens.Count > 0)
                    await db.ExecuteAsync(
                        "DELETE FROM tenant_payments WHERE signup_token IN @Tokens",
                        new { Tokens = signupTokens });
            }

            // 🧪 변이(빨강 증명 2 · 머지 금지) — 가드를 자식 DELETE 뒤 · 첫 tenants DELETE 바로 앞으로 옮긴 판
            // 20261223작4 L4 — 상태 가드: 지우기 · DNS 치우기 전에 상태부터 본다. 줄 없음 = 아래 404 그대로.
            var tenantStatus = await db.QueryFirstOrDefaultAsync<string?>(
                "SELECT status FROM tenants WHERE tenant_id = @Id",
                new { Id = id });
            if (tenantStatus is null)
                return NotFound(new { success = false, message = "고객사를 찾을 수 없습니다." });
            if (!DeletableStatuses.Contains(tenantStatus))
            {
                _logger.LogWarning("[TenantsAdmin] 삭제 거절 — 정지 · 대기 아님 id={Id} status={Status}", id, tenantStatus);
                return Conflict(new { success = false, message = "사용 중인 고객사는 바로 삭제할 수 없습니다. 먼저 정지한 뒤 삭제해 주세요." });
            }

            await db.ExecuteAsync("DELETE FROM tenants WHERE tenant_id = @Id", new { Id = id });
            if (!string.IsNullOrEmpty(companyName))
                await db.ExecuteAsync("DELETE FROM landing_signups WHERE company_name = @Name", new { Name = companyName });

            // 2) Cloudflare DNS 영역 자동 정리 (좀비 차단)
            bool dnsRevoked = false;
            if (_cfDomain.IsConfigured)
            {
                try
                {
                    dnsRevoked = await _cfDomain.RevokeByDomainAsync(domainAlias, ct);
                }
                catch (Exception cex)
                {
                    _logger.LogWarning(cex, "[TenantsAdmin] DNS 정리 사고 id={Id} sub={Sub}", id, domainAlias);
                }
            }

            _logger.LogInformation("[TenantsAdmin] deleted id={Id} sub={Sub} dnsRevoked={Dns}", id, domainAlias, dnsRevoked);
            return Ok(new { success = true, message = "고객사 영역 + DNS 영역 정리 완료", dnsRevoked });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[TenantsAdmin] 삭제 처리 실패 id={Id}", id);
            return StatusCode(500, new { success = false, message = "삭제 처리 중 오류가 발생했습니다." });
        }
    }

    // 봉합 v1.2.5 — 좀비 DNS 영역 청소 (DB tenants 영역에 0건인데 Cloudflare 영역에 저장된 영역)
    //  사장님 의중: 좀비 영역 있으면 신규 가입 영역 저장할 때 중복 사고
    //  운영: 백오피스 영역에서 사장님이 저장하는 영역
    [HttpPost("cleanup-orphan-dns")]
    [BoPermission("tenants.suspend")]
    public async Task<IActionResult> CleanupOrphanDns(CancellationToken ct)
    {
        if (!_cfDomain.IsConfigured)
            return BadRequest(new { success = false, message = "Cloudflare 환경변수 0건" });

        try
        {
            await using var db = await OpenAsync(ct);
            var activeAliases = await db.QueryAsync<string>(
                "SELECT domain_alias FROM tenants WHERE domain_alias IS NOT NULL AND domain_alias != ''");
            var activeSet = new HashSet<string>(activeAliases, StringComparer.OrdinalIgnoreCase);

            // 운영 영역 영구 보호 (CloudflareDomainService 영역 reserved 영역과 정합)
            var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "demo", "back", "landing", "updates", "www", "api-demo", "api", "api-back"
            };

            // Cloudflare 영역 전체 DNS 영역 저장된 영역 가져옴
            var http = HttpContext.RequestServices.GetRequiredService<IHttpClientFactory>().CreateClient();
            var token = Environment.GetEnvironmentVariable("CLOUDFLARE_API_TOKEN") ?? "";
            var zoneId = Environment.GetEnvironmentVariable("CLOUDFLARE_ZONE_ID") ?? "";
            http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            var listRes = await http.GetAsync($"https://api.cloudflare.com/client/v4/zones/{zoneId}/dns_records?per_page=100", ct);
            if (!listRes.IsSuccessStatusCode)
                return StatusCode(500, new { success = false, message = "Cloudflare 영역 조회 사고" });
            var body = await listRes.Content.ReadAsStringAsync(ct);
            using var doc = System.Text.Json.JsonDocument.Parse(body);

            var orphans = new List<string>();
            var deleted = new List<string>();
            foreach (var r in doc.RootElement.GetProperty("result").EnumerateArray())
            {
                var name = r.GetProperty("name").GetString() ?? "";
                if (!name.EndsWith(".hitpan.kr", StringComparison.OrdinalIgnoreCase)) continue;
                var sub = name.Substring(0, name.Length - ".hitpan.kr".Length).ToLowerInvariant();
                if (reserved.Contains(sub)) continue;
                if (activeSet.Contains(sub)) continue;
                if (sub.StartsWith("api-")) continue; // api-* 영역 보호

                orphans.Add(sub);
                var revoked = await _cfDomain.RevokeByDomainAsync(sub, ct);
                if (revoked) deleted.Add(sub);
            }

            _logger.LogInformation("[TenantsAdmin] orphan DNS cleanup orphans={Orph} deleted={Del}",
                string.Join(",", orphans), string.Join(",", deleted));
            return Ok(new { success = true, orphans, deleted, message = $"좀비 영역 {orphans.Count}건 저장, {deleted.Count}건 정리 정합" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[TenantsAdmin] 좀비 청소 사고");
            return StatusCode(500, new { success = false, message = "좀비 청소 중 오류가 발생했습니다." });
        }
    }

    private async Task<MySqlConnection> OpenAsync(CancellationToken ct)
    {
        var cs = _config.GetConnectionString("BackofficeDb")
                 ?? _config.GetConnectionString("Default")
                 ?? throw new InvalidOperationException("ConnectionStrings:BackofficeDb 미설정");
        var c = new MySqlConnection(cs);
        await c.OpenAsync(ct);
        return c;
    }

    public record StatusChangeRequest(string Reason);

    public class TenantRow
    {
        public string TenantId { get; set; } = "";
        public string TenantCode { get; set; } = "";
        public string CompanyName { get; set; } = "";
        public string? Tel { get; set; }
        public string Status { get; set; } = "";
        public int IsLocked { get; set; }
        public DateTime? TrialEndsAt { get; set; }
        public DateTime? BootstrapAt { get; set; }
        public DateTime CreatedAt { get; set; }
        // 🔴 20261102작 (설계 §4): 첫 SELECT 가 아니라 TenantInstallStateReader 가 채운다.
        //   null = 판정 못 함(화면 「확인 불가」) — 「미설치」(none) 와 다르다.
        public string? InstallState { get; set; }
        // 최근 ERP 기동 보고 시각(UTC). 설치 시각이 아니다.
        public DateTime? LastErpStartAt { get; set; }
    }

    public class TenantDetailRow : TenantRow
    {
        public DateTime UpdatedAt { get; set; }
        public string? ResellerId { get; set; }
        public string? ResellerName { get; set; }
        public string? ResellerCode { get; set; }
        public int MaxUsers { get; set; }
        public string? LicenseHashPrefix { get; set; }
        public string? SubscriptionTier { get; set; }
        public string? AiMode { get; set; }
        public int AiTokenMonthlyLimit { get; set; }
        // Z2 (20261006작8 갈래 가 · 작지 §5): 키(FK)로 묶인 가입서 — NULL = 옛 데이터(글자 폴백)
        public long? LinkedSignupId { get; set; }
        public DateTime? LinkedSignupSubmittedAt { get; set; }
    }

    public class PaymentMetaRow
    {
        public string OrderId { get; set; } = "";
        public long Amount { get; set; }
        public string? Method { get; set; }
        public string Status { get; set; } = "";
        public string? ApprovedAt { get; set; }
        public DateTime CreatedAt { get; set; }
    }
}
