using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

/// <summary>
/// 히트판 API 컨트롤러 공통 베이스.
/// HttpContext.Items["TenantId"] · ["UserId"] 반복 호출(169곳) 제거를 위한 단일 접근점.
///
/// 사용 예:
///   public class FooController : HitPanControllerBase {
///     public async Task&lt;IActionResult&gt; Get() {
///         var tenantId = TenantId;  // 이전: HttpContext.Items["TenantId"]?.ToString()
///         ...
///     }
///   }
///
/// 마이그레이션 가이드:
///   - 신규 컨트롤러는 HitPanControllerBase 상속
///   - 기존 ControllerBase 상속 컨트롤러는 점진 전환 (v1.1)
/// </summary>
public abstract class HitPanControllerBase : ControllerBase
{
    /// <summary>
    /// JWT 클레임에서 추출된 현재 테넌트 ID.
    /// TenantMiddleware가 HttpContext.Items["TenantId"]에 세팅한 값.
    /// 인증 미들웨어 통과 후에는 반드시 값이 존재해야 하므로 null 반환 시 호출자가 401 처리.
    /// </summary>
    protected string? TenantId => HttpContext.Items["TenantId"]?.ToString();

    /// <summary>현재 로그인 사용자 ID (JWT user_id 클레임)</summary>
    protected string? UserId => HttpContext.Items["UserId"]?.ToString();

    /// <summary>계정 유형 — ERP는 부모/자식 둘뿐: tenant_admin(부모) / tenant_user(자식).
    /// 본사(platform)·대리점(reseller) 계층은 백오피스 전용 (보안 격벽 2026-06-18).</summary>
    protected string? AccountType => HttpContext.Items["AccountType"]?.ToString();

    /// <summary>테넌트 ID가 없으면 401 Unauthorized 반환하는 보조 헬퍼.</summary>
    protected IActionResult? EnsureTenant()
    {
        if (string.IsNullOrEmpty(TenantId))
            return Unauthorized(new { error = "테넌트 정보가 없습니다. 다시 로그인해주세요." });
        return null;
    }

    /// <summary>98-가 권한 확인. 해당하지 않으면 null.</summary>
    protected IActionResult? RejectPayslip(string? documentType) =>
        string.Equals(documentType?.Trim(), HitPan.Application.Services.PdfRenderService.PayslipDocType,
            StringComparison.OrdinalIgnoreCase)
            ? BadRequest(new { message = "급여명세서는 여기서 보낼 수 없습니다. 급여관리 화면의 [명세서 메일발송]을 이용해 주세요." })
            : null;

    // IsPlatformAdmin 제거 (보안 격벽 2026-06-18): 본사 계층은 백오피스 전용 — ERP에 본사 관리자 개념 없음.

    /// <summary>부모계정 여부 (고객사 어드민 = 부모). 자식계정은 tenant_user.</summary>
    protected bool IsTenantAdmin => AccountType == "tenant_admin";
}
