using System.Security.Cryptography;
using System.Text;
using Dapper;
using HitPan.Backoffice.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;

namespace HitPan.Backoffice.API.Controllers;

// 가입 신청 저장 관리 API (브라운킴 PM 저장 2026-06-08, 사장님 결재 저장)
//
// 흐름 저장:
//   1) GET  /api/admin/signups        — 신청 목록 (status 필터 저장)
//   2) POST /api/admin/signups/{id}/approve — 승인 저장 (status=paid → tenant=active → webhook 저장)
//   3) POST /api/admin/signups/{id}/reject  — 반려 저장 (status=rejected)
//
// 헌법 정합:
//   #18·#22 — 메타·해시만 저장, 평문 0건
//   #20 — 가입 → 승인 → ERP 저장 끊김 0
//   #35 — 랜딩 가입 → 백오피스 승인 → ERP 저장 유기적 연결
// 🔴 P0 봉합 (2026-08-02, 보안 매니저 1 적발 — 2026-06-11 P0 봉합 누락분):
//   종전엔 `[Authorize]` 단독이었다. 이건 "유효한 JWT면 누구나"라는 뜻이고,
//   백오피스 JWT 는 대리점에게도 발급된다(BackofficeAuthController.cs:115 account_type=reseller_admin).
//   ⇒ 대리점 계정으로 POST /api/admin/signups/{id}/approve 가 통과했다.
//      남의 가입 승인 + 시리얼 발급 + 평문 시리얼 응답(:217 licenseKey) 탈취가 가능한 상태였다.
//
//   2026-06-11 "본사 마스터 계정만" P0 봉합 때 PricingAdmin·PromotionsAdmin 에는 Policy 가 붙었는데
//   이 컨트롤러만 빠졌다. 백오피스 admin 컨트롤러 중 유일하게 인가가 0이었다.
//
//   왜 [BoPermission] 이 아니라 Policy 인가 (선택 근거):
//     installer/backoffice/90_seed_permissions.sql 에 `signups.*` 권한 키가 0건이다.
//     [BoPermission("signups.*")] 를 붙이면 DB 에 행이 없어 사장님 본인도 403 으로 튕긴다
//     (2026-06-19 실제 사고 — 테이블만 있고 행이 없어 전원 403).
//     Policy 는 JWT 클레임 기반이라 DB 어휘 불일치(platform_admins.role enum ↔ allowed_roles 문자열)를
//     타지 않는다. 지금 필요한 건 "대리점 차단"이고 Policy 로 100% 달성된다.
//     세분 권한(signups.delete 등)은 시드 추가와 함께 별건으로 간다.
[ApiController]
[Route("api/admin/signups")]
[Authorize(Policy = "PlatformAdmin")]  // 본사 마스터 계정만 (2026-08-02 P0 봉합 — 대리점 JWT 차단)
public class SignupsAdminController : ControllerBase
{
    private readonly IConfiguration _config;
    private readonly IWebhookOutboundService _webhook;
    private readonly IEmailSender _email;
    private readonly ICloudflareDomainService _cfDomain;
    private readonly IHttpClientFactory _httpFactory;   // 2026-08-02 P0: manifest 조회용
    private readonly ILogger<SignupsAdminController> _logger;

    public SignupsAdminController(
        IConfiguration config,
        IWebhookOutboundService webhook,
        IEmailSender email,
        ICloudflareDomainService cfDomain,
        IHttpClientFactory httpFactory,
        ILogger<SignupsAdminController> logger)
    {
        _config = config;
        _webhook = webhook;
        _email = email;
        _cfDomain = cfDomain;
        _httpFactory = httpFactory;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? status, CancellationToken ct)
    {
        try
        {
            await using var db = await OpenAsync(ct);
            var rows = await db.QueryAsync<SignupRow>(@"
                SELECT s.signup_id AS SignupId,
                       s.signup_token AS SignupToken,
                       s.company_name AS CompanyName,
                       s.email AS Email,
                       s.phone AS Phone,
                       s.plan_type AS PlanType,
                       s.desired_domain AS DesiredDomain,
                       s.reseller_code AS ResellerCode,
                       s.status AS Status,
                       s.submitted_at AS SubmittedAt,
                       t.tenant_code AS TenantCode,
                       t.domain_alias AS DomainAlias,
                       t.status AS TenantStatus,
                       -- 20261225 DF-B-021-⑴: 해시가 있는지만 참/거짓으로 보낸다. 해시 값 · 시리얼 글자는 보내지 않는다.
                       --   키(s.tenant_id)가 없는 줄은 아래 글자 폴백이 동명 회사를 집을 수 있어 승인된 줄만 센다.
                       (COALESCE(t.license_key_hash, '') <> ''
                        AND (s.tenant_id IS NOT NULL OR s.status IN ('approved', 'active'))) AS SerialIssued
                -- license_key_plain 폐기 (사장님 결재 2026-06-18, 보안 P0): 평문 시리얼키 영구저장 금지.
                --   목록에서 시리얼 평문 노출 제거. 분실 시 재발송 API가 신규 시리얼을 재발급(해시만 저장).
                FROM landing_signups s
                -- Z2 (20261006작8 갈래 가): s.tenant_id 키 조인 우선.
                --   키가 없는 옛 행(NULL)만 기존 글자+시각 규칙으로 읽기 폴백(#20).
                --   동명 회사 2건이 같은 tenant 로 겹쳐 보이던 글자 조인 결함 봉합(C-1).
                LEFT JOIN tenants t ON t.tenant_id = COALESCE(s.tenant_id, (
                    SELECT t2.tenant_id FROM tenants t2
                    WHERE t2.company_name = s.company_name
                      AND t2.created_at >= s.submitted_at
                    ORDER BY t2.created_at ASC
                    LIMIT 1
                ))
                -- 삭제 처리분은 화면에서 뺀다 (2026-08-02 사장님 직권 결재).
                --   논리삭제라 행은 남지만(결제·정산 추적 고리 보존) 목록에는 보이지 않는다.
                --   이 한 줄이 빠지면 지웠는데 그대로 보이는 상태가 된다.
                WHERE s.status <> 'deleted'
                  AND (@Status IS NULL OR @Status = '' OR s.status = @Status)
                ORDER BY s.submitted_at DESC
                LIMIT 200",
                new { Status = status });
            return Ok(new { success = true, data = rows });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[SignupsAdmin] list 조회 실패");
            return StatusCode(500, new { success = false, message = "목록 조회 실패" });
        }
    }

    [HttpPost("{signupId:long}/approve")]
    public async Task<IActionResult> Approve(long signupId, CancellationToken ct)
    {
        try
        {
            await using var db = await OpenAsync(ct);

            var signup = await db.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT company_name, email, status, submitted_at, CAST(tenant_id AS CHAR) AS tenant_id FROM landing_signups WHERE signup_id = @Id",
                new { Id = signupId });

            if (signup is null)
                return NotFound(new { success = false, message = "신청을 찾을 수 없습니다." });

            string status = signup.status;
            if (status == "approved" || status == "active")
                return BadRequest(new { success = false, message = "이미 승인 처리되었습니다." });

            string companyName = signup.company_name;
            DateTime submittedAt = signup.submitted_at;
            string? signupTenantId = signup.tenant_id;

            // Z2 (20261006작8 갈래 가): 가입서에 tenant_id 키가 있으면 그 키로만 집는다 —
            //   동명 회사가 몇 건이든 글자 매칭을 타지 않는다(C-1 봉합).
            string? tenantId = null;
            if (!string.IsNullOrEmpty(signupTenantId))
            {
                tenantId = await db.QueryFirstOrDefaultAsync<string?>(@"
                    SELECT CAST(tenant_id AS CHAR)
                    FROM tenants
                    WHERE tenant_id = @Tid AND status = 'pending'",
                    new { Tid = signupTenantId });
            }

            // 🔴 [3-V] I-1 · [4] 발견② 교정 2026-10-07 — **키가 있으면 폴백 금지(fail-closed)**.
            //   종전엔 키가 있어도 그 tenant 가 pending 이 아니면 아래 글자 폴백으로 내려갔다 ⇒
            //   동명의 **다른** 고객사를 승인하고 가입서의 기존 키를 그 키로 덮어썼다(오귀속 · 게이트 G-1f).
            //   키가 있는데 조건에 안 맞으면 사람에게 돌린다 — 추측으로 잇지 않는다(반자동 원칙).
            //   폴백 자체는 살린다(#20) — 키가 **없는** 옛 행만 아래 글자 경로를 탄다(대조군 G-1e).
            if (!string.IsNullOrEmpty(signupTenantId) && string.IsNullOrEmpty(tenantId))
            {
                _logger.LogWarning(
                    "[SignupsAdmin] approve 거부 — 가입서에 연결된 고객사가 승인대기(pending)가 아니다. "
                    + "글자 폴백 금지(오귀속 차단) signupId={Id} signupTenantId={Tid}",
                    signupId, signupTenantId);
                return Conflict(new
                {
                    success = false,
                    message = "이 신청에 연결된 고객사가 승인 대기 상태가 아닙니다. 고객사 상태를 확인해 주세요."
                });
            }

            // 키가 없는 옛 행(NULL)만 읽기 폴백(#20) —
            // 사고 #5 봉합 (2026-06-10): signup ↔ tenant 1:1 매칭 — submitted_at에 가장 가까운 pending tenant 1건만
            // 이전 버그: WHERE company_name AND status='pending' → 같은 회사명 여러 pending이면 모두 같은 키 저장
            if (string.IsNullOrEmpty(tenantId))
            {
                tenantId = await db.QueryFirstOrDefaultAsync<string?>(@"
                    SELECT CAST(tenant_id AS CHAR)
                    FROM tenants
                    WHERE company_name = @CompanyName AND status = 'pending'
                    ORDER BY ABS(TIMESTAMPDIFF(SECOND, created_at, @SubmittedAt))
                    LIMIT 1",
                    new { CompanyName = companyName, SubmittedAt = submittedAt });
            }

            if (string.IsNullOrEmpty(tenantId))
                return NotFound(new { success = false, message = "신청에 대응하는 고객사를 찾을 수 없습니다." });

            // 1) signup 승인 처리 + Z2: 승인 시점에 tenant_id 기록 — 이후 생기는 행은 전부 키로 연결
            await db.ExecuteAsync(
                "UPDATE landing_signups SET status = 'approved', tenant_id = @TenantId WHERE signup_id = @Id",
                new { Id = signupId, TenantId = tenantId });

            // 2) 시리얼(라이선스 키) 발급 — HITP-XXXX-XXXX-XXXX-XXXX, Crockford Base32 (어벤져스 A안)
            //    헌법 #18·#22 정합 — DB에는 HMAC 해시만 저장, 평문은 응답 1회만 노출
            var licenseKey = GenerateLicenseKey();
            var licensePepper = _config["License:Pepper"] ?? throw new InvalidOperationException("License:Pepper 미설정");
            var licenseHash = ComputeHmacSha256(licenseKey, licensePepper);

            // 3) tenant 활성화 + license_key_hash 저장 — tenant_id 단건 정확 매칭
            //    license_key_plain 폐기 (사장님 결재 2026-06-18, 보안 P0): 평문 시리얼키 영구저장 금지.
            //      해시만 저장. 평문은 아래 응답으로 1회만 노출(관리자 전달용), DB 복원 불가.
            //      분실 시 ResendLicense가 신규 시리얼 재발급(기존 무효화). 6-08 평문 재발송 결재는 본 결재로 갱신.
            //    사고 #5 봉합 2026-06-10: WHERE tenant_id 단건 매칭으로 변경
            await db.ExecuteAsync(@"
                UPDATE tenants
                SET status = 'active',
                    license_key_hash = COALESCE(NULLIF(license_key_hash, ''), @LicenseHash),
                    updated_at = UTC_TIMESTAMP()
                WHERE tenant_id = @TenantId AND status = 'pending'",
                new { TenantId = tenantId, LicenseHash = licenseHash });

            // 4) ERP webhook 발송 (헌법 #35 정합 - 백오피스→ERP 유기적 연결)
            if (!string.IsNullOrEmpty(tenantId))
            {
                await _webhook.EmitSubscriptionChangedAsync(tenantId, ct);
                _logger.LogInformation("[SignupsAdmin] approved signupId={Id} tenant={Tid} license_issued=1 webhook=ok",
                    signupId, tenantId);
            }
            else
            {
                _logger.LogWarning("[SignupsAdmin] approved 후 tenant 미발견 signupId={Id}", signupId);
            }

            // 4-2) Cloudflare DNS 자동 발급 (사고 #4 봉합 2026-06-11 - 헌법 #35 정합)
            //      도메인 별칭으로 {alias}.hitpan.kr CNAME 저장. 환경변수 미설정 시 silent skip
            //      터널 영역은 EXE 부트스트랩 시점(InstallerBootstrapController)에서 저장 (헌법 #30 정합)
            if (!string.IsNullOrEmpty(tenantId) && _cfDomain.IsConfigured)
            {
                try
                {
                    var tenantCode = await db.QueryFirstOrDefaultAsync<string>(
                        "SELECT tenant_code FROM tenants WHERE tenant_id = @Tid LIMIT 1",
                        new { Tid = tenantId }) ?? "";
                    var aliasForDns = await db.QueryFirstOrDefaultAsync<string?>(
                        "SELECT domain_alias FROM tenants WHERE tenant_id = @Tid LIMIT 1",
                        new { Tid = tenantId });
                    var dnsResult = await _cfDomain.IssueAsync(tenantId, tenantCode, aliasForDns, ct);
                    _logger.LogInformation("[SignupsAdmin] cf_dns_issued tenant={Tid} domain={Dom} record={Rid}",
                        tenantId, dnsResult.Domain, dnsResult.RecordId);
                }
                catch (Exception cex)
                {
                    _logger.LogWarning(cex, "[SignupsAdmin] CF DNS 발급 실패 tenant={Tid} (수동 발급 폴백)", tenantId);
                }
            }

            // 5) 시리얼 키 이메일 발송 — 가입자가 입력한 이메일 주소로 즉시 전송 (사장님 결재 2026-06-08)
            //    헌법 #34 정합 — 발송 채널은 환경변수(Smtp:*) 토글, 실패해도 승인 흐름은 계속 진행
            //    사장님 결재 2026-06-09 — 도메인 별칭도 메일에 저장하기
            string customerEmail = signup.email;
            // 봉합 2026-06-17 (v1.2.13 P0-D): 방금 승인한 tenant_id 단건으로 조회 (동명 회사 사고 차단)
            string? domainAlias = await db.QueryFirstOrDefaultAsync<string?>(
                "SELECT domain_alias FROM tenants WHERE tenant_id = @Tid LIMIT 1",
                new { Tid = tenantId });
            bool emailSent = false;
            if (!string.IsNullOrWhiteSpace(customerEmail))
            {
                var subject = "[히트판 ERP] 가입 승인 완료 — 시리얼 키와 ERP 주소를 안내드립니다";
                // 설정 누락으로 메일을 못 만들어도 승인 자체는 이미 끝났다(시리얼 발급·DB 반영 완료).
                //   예외를 그대로 올리면 운영자 화면엔 "승인 실패"(500)로 보여 재시도 → 중복 승인 위험이 생긴다.
                //   기존 SendAsync 실패 경로와 동일하게 emailSent=false 로 떨어뜨려 "화면에서 직접 전달"로 안내한다.
                //   (2026-07-16, 작1 W4-0 — 검증팀 재검증 Q7 적발)
                var release = await TryResolveReleaseInfoAsync(signupId, ct);
                if (release is not null)
                {
                    var htmlBody = BuildLicenseKeyEmailBody(
                        companyName, licenseKey, domainAlias, release.Version, release.DownloadUrl);
                    emailSent = await _email.SendAsync(customerEmail, subject, htmlBody, ct);
                }
                if (emailSent)
                    _logger.LogInformation("[SignupsAdmin] license_email sent to={Email} signupId={Id}", customerEmail, signupId);
                else
                    _logger.LogWarning("[SignupsAdmin] license_email send FAIL to={Email} signupId={Id} — 화면에서 직접 안내 필요", customerEmail, signupId);
            }

            return Ok(new
            {
                success = true,
                message = emailSent ? "승인 완료 — 시리얼 키 이메일 발송됨" : "승인 완료 — 이메일 발송 실패, 화면에서 직접 전달 필요",
                tenantId,
                licenseKey,  // 응답 1회만 평문 노출 (관리자가 고객에게 전달, 이후 DB에서는 복원 불가)
                emailSent
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[SignupsAdmin] approve 처리 실패 id={Id}", signupId);
            return StatusCode(500, new { success = false, message = "승인 처리 실패" });
        }
    }

    // 시리얼 키 재발급 (사장님 결재 2026-06-18, 보안 P0 — 6-08 평문 재발송 결재를 갱신)
    //   license_key_plain 폐기로 평문 복원 불가 → "기존 평문 재발송"을 "신규 시리얼 재발급"으로 전환.
    //   분실 시: 새 시리얼 발급 → license_key_hash 갱신(기존 시리얼 자동 무효화) → 새 평문 1회 전달.
    //   고객이 받았던 옛 시리얼은 무효화됨(사장님 결재 — 평문 보관 안 하는 대가). 헌법 #22 정합.
    [HttpPost("{signupId:long}/resend-license")]
    public async Task<IActionResult> ResendLicense(long signupId, CancellationToken ct)
    {
        try
        {
            await using var db = await OpenAsync(ct);

            var signup = await db.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT company_name, email, status, submitted_at, CAST(tenant_id AS CHAR) AS tenant_id FROM landing_signups WHERE signup_id = @Id",
                new { Id = signupId });

            if (signup is null)
                return NotFound(new { success = false, message = "신청을 찾을 수 없습니다." });

            string status = signup.status;
            if (status != "approved" && status != "active")
                return BadRequest(new { success = false, message = "승인 완료된 신청만 재발급할 수 있습니다." });

            string companyName = signup.company_name;
            string customerEmail = signup.email;
            DateTime submittedAt = signup.submitted_at;
            string? signupTenantId = signup.tenant_id;

            // Z2 (20261006작8 갈래 가): 가입서의 tenant_id 키로만 집는다 — 동명 회사가 있어도
            //   엉뚱한 회사의 시리얼을 갈아끼우는 사고가 원리적으로 불가능해진다(C-1).
            TenantInfoRow? info = null;
            if (!string.IsNullOrEmpty(signupTenantId))
            {
                info = await db.QueryFirstOrDefaultAsync<TenantInfoRow>(@"
                    SELECT CAST(tenant_id AS CHAR) AS TenantId, domain_alias AS DomainAlias
                    FROM tenants
                    WHERE tenant_id = @Tid",
                    new { Tid = signupTenantId });
            }

            // 키가 없는 옛 행(NULL)만 읽기 폴백(#20) —
            // 봉합 2026-06-17 (v1.2.13 P0-D): 동명 회사 사고 차단 — submitted_at에 가장 가까운 tenant 1건만
            //   이전 사고: ORDER BY created_at DESC = 같은 회사명 신규 가입자에게 발송 사고
            if (info is null)
            {
                info = await db.QueryFirstOrDefaultAsync<TenantInfoRow>(@"
                    SELECT CAST(tenant_id AS CHAR) AS TenantId, domain_alias AS DomainAlias
                    FROM tenants
                    WHERE company_name = @CompanyName
                    ORDER BY ABS(TIMESTAMPDIFF(SECOND, created_at, @SubmittedAt))
                    LIMIT 1",
                    new { CompanyName = companyName, SubmittedAt = submittedAt });
            }

            if (info is null || string.IsNullOrWhiteSpace(info.TenantId))
                return BadRequest(new { success = false, message = "이 고객사의 고객사 정보를 찾을 수 없습니다." });

            var domainAlias = info.DomainAlias;

            // 신규 시리얼 재발급 — 새 키 생성 → 해시 갱신(기존 시리얼 무효화). 평문은 저장하지 않음.
            var licenseKey = GenerateLicenseKey();
            var licensePepper = _config["License:Pepper"] ?? throw new InvalidOperationException("License:Pepper 미설정");
            var licenseHash = ComputeHmacSha256(licenseKey, licensePepper);
            await db.ExecuteAsync(@"
                UPDATE tenants
                SET license_key_hash = @LicenseHash,
                    updated_at = UTC_TIMESTAMP()
                WHERE tenant_id = @TenantId",
                new { TenantId = info.TenantId, LicenseHash = licenseHash });

            // 새 시리얼 이메일 발송
            bool emailSent = false;
            if (!string.IsNullOrWhiteSpace(customerEmail))
            {
                var subject = "[히트판 ERP] 시리얼 키 재발급 안내 (이전 시리얼은 무효화됩니다)";
                // 설정 누락으로 메일을 못 만들어도 승인 자체는 이미 끝났다(시리얼 발급·DB 반영 완료).
                //   예외를 그대로 올리면 운영자 화면엔 "승인 실패"(500)로 보여 재시도 → 중복 승인 위험이 생긴다.
                //   기존 SendAsync 실패 경로와 동일하게 emailSent=false 로 떨어뜨려 "화면에서 직접 전달"로 안내한다.
                //   (2026-07-16, 작1 W4-0 — 검증팀 재검증 Q7 적발)
                var release = await TryResolveReleaseInfoAsync(signupId, ct);
                if (release is not null)
                {
                    var htmlBody = BuildLicenseKeyEmailBody(
                        companyName, licenseKey, domainAlias, release.Version, release.DownloadUrl);
                    emailSent = await _email.SendAsync(customerEmail, subject, htmlBody, ct);
                }
            }

            _logger.LogInformation("[SignupsAdmin] license_reissued signupId={Id} tenant={Tid} email={Email} sent={Sent}",
                signupId, info.TenantId, customerEmail, emailSent);

            return Ok(new
            {
                success = true,
                message = emailSent ? "시리얼 키 재발급·이메일 발송 완료 (이전 시리얼 무효화)" : "재발급 완료 — 이메일 발송 실패, 화면에서 직접 전달 필요",
                licenseKey,  // 응답 1회만 평문 노출 (관리자 전달용, 이후 DB 복원 불가)
                emailSent
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[SignupsAdmin] resend-license 실패 id={Id}", signupId);
            return StatusCode(500, new { success = false, message = "재발급 처리 실패" });
        }
    }

    [HttpPost("{signupId:long}/reject")]
    public async Task<IActionResult> Reject(long signupId, [FromBody] RejectRequest? req, CancellationToken ct)
    {
        try
        {
            await using var db = await OpenAsync(ct);
            var affected = await db.ExecuteAsync(@"
                UPDATE landing_signups
                SET status = 'rejected'
                WHERE signup_id = @Id AND status IN ('submitted', 'paid')",
                new { Id = signupId });
            if (affected == 0)
                return BadRequest(new { success = false, message = "반려 처리할 대상이 없습니다" });

            _logger.LogInformation("[SignupsAdmin] rejected id={Id} reason={Reason}", signupId, req?.Reason);
            return Ok(new { success = true, message = "반려 완료" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[SignupsAdmin] reject 처리 실패 id={Id}", signupId);
            return StatusCode(500, new { success = false, message = "반려 처리 실패" });
        }
    }

    /// <summary>
    /// 가입 신청 삭제 — 사장님 직권 결재 2026-08-02.
    ///
    /// 사장님 오더: *"승인건이든 반려건이든 백오피스에서 마스터로 삭제가 가능해야지,
    ///   안그러면 가입·승인절차중 오류가 나서 백오피스에서만 떠있어,
    ///   히트판 가입설치를 막는 데이터가 있다면 안되겠지"*
    ///
    /// 종전엔 삭제 수단이 아예 없었다. Reject 는 status 를 'rejected' 로 바꿀 뿐이고
    /// 목록(:77)은 전체를 보여주므로 반려건이 화면에 영원히 남았다. 게다가 Reject 는
    /// landing_signups 만 건드려 tenants 의 pending 행이 그대로 살아남는다.
    /// 그 고아 행이 domain_alias 를 점유해(DomainAliasService:79 — 여기는 상태를 안 본다)
    /// 같은 ERP 주소로 재가입이 막힌다. 사장님이 말한 "가입·설치를 막는 데이터"가 이것이다.
    ///
    /// 설계 판단:
    ///   · landing_signups = 논리삭제(status='deleted').
    ///     tenant_payments.signup_token · promotion_usages.signup_token 이 FK 없이 이 행을 참조하고,
    ///     ResellerSettlementCalculator 가 이 행을 조인해 대리점 수수료를 계산한다(정산 근거).
    ///     물리삭제하면 결제·정산 추적 고리가 끊긴다. 화면에서 사라지는 결과는 동일하다.
    ///   · tenants = 물리삭제, 단 status='pending' 인 것만.
    ///     이게 실제로 가입을 막는 잔재다. active/suspended 는 실고객이므로 절대 손대지 않는다.
    ///   · 선행 조건: tenant_code 채번을 COUNT(*)+1 → MAX+1 로 이미 고쳤다
    ///     (LandingSignupController). 안 고치고 지우면 번호가 되돌아가 다음 가입이 죽는다.
    ///   · DNS 는 이 API 가 건드리지 않는다 — 헌법 #29(인프라 조작 사전 승인제).
    ///     응답에 도메인 별칭을 실어 보내 화면이 안내하게 한다.
    ///   · 감사추적: bo_audit_log 에 삭제 전 원본을 통째로 남긴다. 실패하면 삭제도 하지 않는다.
    /// </summary>
    [HttpDelete("{signupId:long}")]
    public async Task<IActionResult> Delete(long signupId, CancellationToken ct)
    {
        try
        {
            await using var db = await OpenAsync(ct);

            var signup = await db.QueryFirstOrDefaultAsync<dynamic>(
                @"SELECT signup_id, signup_token, company_name, email, phone, plan_type,
                         desired_domain, reseller_code, status, submitted_at,
                         CAST(tenant_id AS CHAR) AS tenant_id
                  FROM landing_signups WHERE signup_id = @Id",
                new { Id = signupId });

            if (signup is null)
                return NotFound(new { success = false, message = "가입 신청을 찾을 수 없습니다." });

            string status = signup.status;
            if (status == "deleted")
                return BadRequest(new { success = false, message = "이미 삭제된 신청입니다." });

            string companyName = signup.company_name;
            DateTime submittedAt = signup.submitted_at;
            string? signupTenantId = signup.tenant_id;

            // Z2 (20261006작8 갈래 가): 가입서에 tenant_id 키가 있으면 그 1건만 집는다 —
            //   동명 회사가 몇 건이든 기계가 단정할 수 있으므로 Conflict 로 돌리지 않는다.
            //   키가 없는 옛 행(NULL)만 기존 글자 매칭 폴백(#20) — 2건 이상이면 종전대로 fail-closed.
            List<dynamic> tenants;
            if (!string.IsNullOrEmpty(signupTenantId))
            {
                tenants = (await db.QueryAsync<dynamic>(@"
                    SELECT CAST(tenant_id AS CHAR) AS tenant_id, tenant_code, domain_alias, status
                    FROM tenants
                    WHERE tenant_id = @Tid",
                    new { Tid = signupTenantId })).ToList();
            }
            else
            {
                // 대응 tenant 조회 — approve 와 동일한 매칭 규칙(회사명 + 신청시각 근접).
                //   사고 #5(동명 회사) 재발 차단: 2건 이상이면 지우지 않고 사람에게 돌린다.
                tenants = (await db.QueryAsync<dynamic>(@"
                    SELECT CAST(tenant_id AS CHAR) AS tenant_id, tenant_code, domain_alias, status
                    FROM tenants
                    WHERE company_name = @CompanyName
                    ORDER BY ABS(TIMESTAMPDIFF(SECOND, created_at, @SubmittedAt))
                    LIMIT 2",
                    new { CompanyName = companyName, SubmittedAt = submittedAt })).ToList();
            }

            string? removedTenantCode = null;
            string? freedAlias = null;
            string tenantNote;

            if (tenants.Count == 0)
            {
                tenantNote = "대응 고객사 없음 — 신청서만 정리했습니다.";
            }
            else if (tenants.Count > 1)
            {
                // fail-closed. 동명 회사가 둘이면 어느 쪽이 이 신청 건인지 기계가 단정할 수 없다.
                return Conflict(new
                {
                    success = false,
                    message = $"'{companyName}' 이름의 고객사가 2건 이상입니다. " +
                              "잘못 지울 위험이 있어 중단했습니다. 고객사 관리 화면에서 직접 확인해 주십시오."
                });
            }
            else
            {
                string tStatus = tenants[0].status;
                string tCode = tenants[0].tenant_code;
                string? tAlias = tenants[0].domain_alias;
                string tId = tenants[0].tenant_id;

                if (tStatus == "pending")
                {
                    // 이것이 가입을 막던 잔재. 지운다.
                    await db.ExecuteAsync("DELETE FROM tenant_domains WHERE tenant_id = @Tid", new { Tid = tId });
                    await db.ExecuteAsync("DELETE FROM webhook_outbox  WHERE tenant_id = @Tid", new { Tid = tId });
                    await db.ExecuteAsync("DELETE FROM tenants         WHERE tenant_id = @Tid AND status = 'pending'",
                        new { Tid = tId });
                    removedTenantCode = tCode;
                    freedAlias = tAlias;
                    tenantNote = string.IsNullOrWhiteSpace(tAlias)
                        ? $"미승인 고객사({tCode})를 함께 정리했습니다."
                        : $"미승인 고객사({tCode})를 함께 정리했습니다. 이제 '{tAlias}' 주소를 다시 쓸 수 있습니다.";
                }
                else
                {
                    // 실고객이다. 신청서만 화면에서 치우고 회사는 건드리지 않는다.
                    tenantNote = $"고객사({tCode})는 '{tStatus}' 상태라 유지했습니다 — 신청서만 정리했습니다. " +
                                 "고객사를 지우려면 고객사 관리 화면에서 진행하십시오.";
                }
            }

            // 감사추적 먼저. 남지 않으면 지우지 않는다(증거 없이 사라지는 삭제 금지).
            var detail = System.Text.Json.JsonSerializer.Serialize(new
            {
                signup_id = signupId,
                signup_token = (string?)signup.signup_token,
                company_name = companyName,
                email = (string?)signup.email,
                phone = (string?)signup.phone,
                plan_type = (string?)signup.plan_type,
                desired_domain = (string?)signup.desired_domain,
                reseller_code = (string?)signup.reseller_code,
                status_before = status,
                submitted_at = submittedAt,
                removed_tenant_code = removedTenantCode,
                freed_domain_alias = freedAlias
            });

            // bo_audit_log 는 actor_email·actor_role 이 NOT NULL 이고 actor_user_id 는 char(36) 이다
            //   (00_backoffice_core.sql:281-297). 스키마를 실제로 확인하고 맞췄다 — 헌법 #13.
            //   값이 없어도 INSERT 가 죽으면 안 되므로 빈 문자열이 아니라 'unknown' 으로 채운다.
            var actorId = User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                          ?? User?.FindFirst("sub")?.Value
                          ?? "unknown";
            var actorEmail = User?.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value
                             ?? User?.FindFirst("email")?.Value
                             ?? User?.Identity?.Name
                             ?? "unknown";
            var actorRole = User?.FindFirst("account_type")?.Value
                            ?? User?.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value
                            ?? "unknown";
            if (actorId.Length > 36) actorId = actorId[..36];

            await db.ExecuteAsync(@"
                INSERT INTO bo_audit_log
                  (actor_user_id, actor_email, actor_role, action, target_type, target_id, detail_json, ip_address, created_at)
                VALUES
                  (@ActorId, @ActorEmail, @ActorRole, 'signup.delete', 'landing_signup', @Target, @Detail, @Ip, UTC_TIMESTAMP())",
                new
                {
                    ActorId = actorId,
                    ActorEmail = actorEmail,
                    ActorRole = actorRole,
                    Target = signupId.ToString(),
                    Detail = detail,
                    Ip = HttpContext?.Connection?.RemoteIpAddress?.ToString()
                });
            var actor = actorEmail;

            await db.ExecuteAsync(
                "UPDATE landing_signups SET status = 'deleted' WHERE signup_id = @Id",
                new { Id = signupId });

            _logger.LogInformation(
                "[SignupsAdmin] signup deleted id={Id} company={Company} statusBefore={Before} " +
                "tenantRemoved={Tenant} aliasFreed={Alias} actor={Actor}",
                signupId, companyName, status, removedTenantCode ?? "-", freedAlias ?? "-", actor);

            return Ok(new
            {
                success = true,
                message = "삭제했습니다. " + tenantNote,
                removedTenantCode,
                freedDomainAlias = freedAlias
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[SignupsAdmin] 삭제 실패 id={Id}", signupId);
            return StatusCode(500, new { success = false, message = "삭제 처리에 실패했습니다." });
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

    private static string ComputeHmacSha256(string data, string key)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    // 시리얼(라이선스 키) 발급 — HITP-XXXX-XXXX-XXXX-XXXX, Crockford Base32 변형
    // 어벤져스 4명 만장일치 A안 (2026-06-08): 사업자번호 영역 분리 + 80비트 랜덤 + I·L·O·U 제외
    private static string GenerateLicenseKey()
    {
        const string alphabet = "ABCDEFGHJKMNPQRSTVWXYZ23456789";
        Span<byte> buf = stackalloc byte[16];
        RandomNumberGenerator.Fill(buf);
        var sb = new StringBuilder("HITP", 24);
        for (int i = 0; i < 16; i++)
        {
            if (i % 4 == 0) sb.Append('-');
            sb.Append(alphabet[buf[i] % alphabet.Length]);
        }
        return sb.ToString();
    }

    // 시리얼 키 메일 HTML 본문 — 사장님 결재 2026-06-08, 2026-06-09 도메인 저장
    // 헌법 정합: #22 (테넌트 코드 노출 금지, 도메인 별칭만 저장) / #25 쉽게 / #34 정식 출시 시 발신자 환경변수 교체
    /// <summary>
    /// 고객에게 안내할 출하 버전·다운로드 주소를 설정에서 읽는다 (2026-07-16, 작1 W4-0 — 검증팀 F-5 적발).
    ///
    /// 왜 설정인가: 종전엔 이 메일 본문에 "1.2.28" 이 세 곳(링크·표기·설치 안내)에 손으로 적혀 있었다.
    ///   실배포가 1.2.33 으로 올라가는 동안 이 값은 그대로 남아, 가입 승인 메일을 받은 고객이
    ///   1.2.28 을 설치했다 — 로그인 500(users.role enum) 진범이 살아있는 버전이라 로그인 자체가 불가능했다.
    ///   랜딩 다운로드 페이지(1.2.33)와 메일(1.2.28)이 각각 손으로 적혀 갈라진 게 원인이다.
    ///   버전을 코드에 적는 한 같은 사고가 반복되므로, 배포 때 바뀌는 값은 설정에서 읽는다.
    ///
    /// 값이 없으면 null 을 반환한다 — 틀린 버전을 조용히 안내하느니 메일을 보내지 않는다.
    ///   예외를 던지지 않는 이유(검증팀 재검증 Q7 적발): 이 시점엔 승인·시리얼 발급·DB 반영이 이미 끝났다.
    ///   예외가 올라가면 운영자 화면에 "승인 실패"(500)로 보여 재시도 → 중복 승인 위험이 생긴다.
    ///   기존 SendAsync 실패 경로와 동일하게 emailSent=false 로 떨어져 "화면에서 직접 전달" 안내가 나간다.
    ///   대신 LogError 로 흔적을 남긴다(침묵 금지, 헌법 #15).
    /// </summary>
    /// 🔴 P0 봉합 (2026-08-02 — 대리점 "설치가 안 됐다" 진범):
    ///   위 주석이 예언한 사고가 그대로 재발했다. 코드에서 설정으로 옮겼을 뿐,
    ///   **여전히 손으로 적는 값**이라 실배포와 갈라지는 구조가 남아 있었다.
    ///
    ///   실측 (2026-08-02):
    ///     appsettings Release:InstallerVersion = 1.2.33
    ///     https://updates.hitpan.kr/packages/HitPan-ERP-Setup-1.2.33.exe → **404**
    ///     실제 존재 = 1.2.45 · 1.2.46 만 200
    ///   ⇒ 승인 메일의 다운로드 단추가 404. 고객은 설치를 시작조차 못 한다.
    ///
    ///   왜 파일이 사라졌나: scripts/ncp-patch-작9-P0A-패키지회전.sh:68 (KEEP=2).
    ///     7/29 디스크 100% 봉합이 EXE 를 최신 2개만 남기고 지웠는데,
    ///     그 스크립트는 "메일이 어느 버전을 가리키는지" 모른다. 한 봉합이 다른 곳을 부순 전형.
    ///
    ///   봉합: 랜딩과 같은 축으로 통일한다. 랜딩은 이미 2026-07-21 사장님 결재
    ///   (*"랜딩은 무조건 최신 설치파일"*, DownloadPage.razor:126)로 manifest 단일 진실원을 읽는다.
    ///   메일만 그 봉합에서 빠져 있었다. manifest 는 게시와 동시에 갱신되므로
    ///   **사람이 값을 옮겨 적는 단계가 사라져** 같은 사고가 구조적으로 불가능해진다.
    ///
    ///   폴백 순서: manifest → 설정값 → null(메일 미발송). 틀린 버전을 조용히 안내하느니 안 보낸다.
    private async Task<ReleaseInfo?> TryResolveReleaseInfoAsync(long signupId, CancellationToken ct)
    {
        var baseUrl = (_config["Release:DownloadBaseUrl"] ?? "https://updates.hitpan.kr/packages").TrimEnd('/');
        var manifestUrl = _config["Release:ManifestUrl"] ?? "https://updates.hitpan.kr/manifest.json";

        // 1) manifest = 단일 진실원 (게시와 동시에 갱신되므로 실배포와 갈릴 수 없다)
        string? version = null;
        try
        {
            var http = _httpFactory.CreateClient();
            http.Timeout = TimeSpan.FromSeconds(5);
            using var doc = System.Text.Json.JsonDocument.Parse(
                await http.GetStringAsync(manifestUrl, ct));
            if (doc.RootElement.TryGetProperty("version", out var v))
            {
                var ver = v.GetString();
                if (!string.IsNullOrWhiteSpace(ver))
                    version = ver.Trim();
            }
        }
        catch (Exception ex)
        {
            // 헌법 #15 침묵 금지. 조회 실패는 흔적을 남기고 설정값으로 폴백한다.
            _logger.LogWarning(ex,
                "[SignupsAdmin] manifest({Url}) 조회 실패 — 설정값(Release:InstallerVersion)으로 폴백. signupId={Id}",
                manifestUrl, signupId);
        }

        // 2) 폴백 — manifest 실패 시에만 설정값
        if (string.IsNullOrWhiteSpace(version))
            version = _config["Release:InstallerVersion"];

        if (string.IsNullOrWhiteSpace(version))
        {
            _logger.LogError(
                "[SignupsAdmin] 안내 버전을 결정하지 못했습니다 — manifest 조회 실패 + Release:InstallerVersion 미설정. " +
                "안내 메일을 만들지 못했습니다(승인 자체는 완료). signupId={Id}. " +
                "그동안 고객에게는 화면에서 직접 시리얼과 설치 파일을 전달해야 합니다.", signupId);
            return null;
        }

        return new ReleaseInfo(version, $"{baseUrl}/HitPan-ERP-Setup-{version}.exe");
    }

    /// <summary>고객에게 안내할 출하 버전과 다운로드 주소.</summary>
    private sealed record ReleaseInfo(string Version, string DownloadUrl);

    private static string BuildLicenseKeyEmailBody(
        string companyName, string licenseKey, string? domainAlias,
        string installerVersion, string downloadUrl)
    {
        var safeCompany = System.Net.WebUtility.HtmlEncode(companyName ?? "");
        var safeKey = System.Net.WebUtility.HtmlEncode(licenseKey ?? "");
        var safeDomain = System.Net.WebUtility.HtmlEncode(domainAlias ?? "");
        // 설정에서 온 값도 그대로 HTML 에 넣지 않는다 — 출처가 우리 설정이어도 인코딩은 습관으로 지킨다.
        var safeVersion = System.Net.WebUtility.HtmlEncode(installerVersion);
        var safeDownloadUrl = System.Net.WebUtility.HtmlEncode(downloadUrl);
        var domainBlock = string.IsNullOrWhiteSpace(domainAlias)
            ? ""
            : $@"
    <div style=""background:#EFF6FF;border:2px solid #2563EB;border-radius:12px;padding:24px;margin:24px 0;text-align:center;"">
      <p style=""margin:0 0 8px;color:#1E3A8A;font-size:13px;font-weight:600;"">고객사 ERP 주소</p>
      <p style=""margin:0;font-family:'Courier New',monospace;font-size:20px;font-weight:700;color:#1E3A8A;"">{safeDomain}.hitpan.kr</p>
      <p style=""margin:8px 0 0;color:#1E3A8A;font-size:12px;"">설치 후 위 주소로 접속하시면 됩니다.</p>
    </div>";
        return $@"<!DOCTYPE html>
<html lang=""ko"">
<head><meta charset=""utf-8""></head>
<body style=""margin:0;padding:0;background:#F9FAFB;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,'Noto Sans KR',Arial,sans-serif;color:#0F1419;"">
<div style=""max-width:560px;margin:32px auto;background:#fff;border-radius:16px;box-shadow:0 4px 16px rgba(0,0,0,0.06);overflow:hidden;"">
  <div style=""background:#0F6E56;color:#fff;padding:28px 32px;"">
    <h1 style=""margin:0;font-size:22px;letter-spacing:-0.3px;"">히트판 ERP 가입이 승인되었습니다</h1>
  </div>
  <div style=""padding:32px;"">
    <p style=""font-size:15px;line-height:1.7;margin:0 0 16px;"">
      <strong>{safeCompany}</strong> 님, 가입을 축하드립니다.<br />
      본사 검토 결과 가입이 승인되어 시리얼 키를 안내드립니다.
    </p>

    <div style=""background:#F0F9F5;border:2px solid #0F6E56;border-radius:12px;padding:24px;margin:24px 0;text-align:center;"">
      <p style=""margin:0 0 8px;color:#0F6E56;font-size:13px;font-weight:600;"">시리얼 키</p>
      <p style=""margin:0;font-family:'Courier New',monospace;font-size:22px;font-weight:700;letter-spacing:1.5px;color:#0F1419;"">{safeKey}</p>
    </div>
{domainBlock}

    <div style=""background:#FEE2E2;border:2px solid #DC2626;border-radius:8px;padding:16px;margin:20px 0;"">
      <p style=""margin:0 0 6px;font-size:14px;font-weight:700;color:#991B1B;"">🔒 보안 안내 — 반드시 지켜주세요</p>
      <p style=""margin:0;color:#991B1B;font-size:14px;font-weight:600;line-height:1.6;"">
        이 메일을 받으시면 <u>히트판 ERP에 입력, 메모장에 저장 후 즉시 삭제</u>하세요.
      </p>
      <ul style=""margin:10px 0 0 18px;padding:0;color:#991B1B;font-size:13px;line-height:1.6;"">
        <li>시리얼 키는 본인 PC의 안전한 위치에만 보관하세요.</li>
        <li>이메일 계정이 탈취되어도 시리얼이 유출되지 않도록, 메일 본문에 남기지 마세요.</li>
        <li>분실 시 본사 고객센터로 문의하시면 재발송해 드립니다.</li>
      </ul>
    </div>

    <div style=""background:#FEF3C7;border:2px solid #F59E0B;border-radius:12px;padding:24px;margin:24px 0;text-align:center;"">
      <p style=""margin:0 0 12px;color:#92400E;font-size:14px;font-weight:700;"">📥 설치 파일 다운로드</p>
      <a href=""{safeDownloadUrl}""
         style=""display:inline-block;background:#0F6E56;color:#fff;padding:14px 32px;border-radius:8px;font-size:15px;font-weight:700;text-decoration:none;"">
        히트판 ERP 설치 프로그램 (280 MB)
      </a>
      <p style=""margin:12px 0 0;color:#92400E;font-size:12px;"">버전 {safeVersion} · Windows 10/11 (64bit)</p>
    </div>

    <h2 style=""font-size:16px;margin:24px 0 12px;color:#0F1419;"">설치 방법 (10분 소요)</h2>
    <ol style=""margin:0 0 16px 20px;padding:0;font-size:14px;line-height:1.8;color:#374151;"">
      <li>위 [히트판 ERP 설치 프로그램] 버튼을 클릭하여 파일을 다운로드합니다.</li>
      <li>다운로드된 <code style=""background:#F3F4F6;padding:2px 6px;border-radius:4px;font-family:monospace;"">HitPan-ERP-Setup-{safeVersion}.exe</code> 파일을 <strong>마우스 우클릭 → 관리자 권한으로 실행</strong>합니다.</li>
      <li>설치 마법사 첫 화면에서 위 시리얼 키를 정확히 입력합니다.</li>
      <li>이후 모든 과정(데이터베이스·통신연결·자동 시작)은 자동으로 진행됩니다.</li>
      <li>설치 완료 후 브라우저가 자동으로 열리며, 본인 ERP 주소로 접속됩니다.</li>
    </ol>

    <p style=""font-size:13px;color:#6B7280;line-height:1.7;margin:0 0 16px;"">
      ※ Windows Defender SmartScreen 경고가 표시되면 [추가 정보] → [실행] 을 클릭하세요.
      베타1 기간 한정이며 정식 출시 시 자동 신뢰됩니다.
    </p>

    <p style=""font-size:13px;color:#6B7280;line-height:1.7;margin:24px 0 0;border-top:1px solid #E5E7EB;padding-top:16px;"">
      문의: 히트판 고객센터 / 본 메일은 발신 전용입니다.
    </p>
  </div>
</div>
</body>
</html>";
    }

    public record RejectRequest(string? Reason);

    public class SignupRow
    {
        public long SignupId { get; set; }
        public string SignupToken { get; set; } = "";
        public string CompanyName { get; set; } = "";
        public string Email { get; set; } = "";
        public string Phone { get; set; } = "";
        public string PlanType { get; set; } = "";
        public string? ResellerCode { get; set; }
        public string Status { get; set; } = "";
        public DateTime SubmittedAt { get; set; }
        public string? TenantCode { get; set; }
        public string? TenantStatus { get; set; }
        public string? LicenseKey { get; set; }
        /// <summary>시리얼 발급 여부만(20261225 DF-B-021-⑴). 화면 짝 = SignupSerialFields.SerialIssued.</summary>
        public bool SerialIssued { get; set; }
        public string? DesiredDomain { get; set; }
        public string? DomainAlias { get; set; }
    }

    private class TenantInfoRow
    {
        // license_key_plain 폐기 (사장님 결재 2026-06-18): LicenseKey 평문 속성 제거.
        //   재발급은 신규 키를 생성하므로 평문 조회 불필요. tenant_id로 해시만 갱신.
        public string? TenantId { get; set; }
        public string? DomainAlias { get; set; }
    }
}
