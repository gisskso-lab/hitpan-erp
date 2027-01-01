using HitPan.API.Authorization;
using HitPan.Application.DTOs.Email;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

/// <summary>
/// 이메일 발송 API (사장님 결재 2026-04-29).
/// SMTP 설정은 어드민만, 발송/PDF 다운로드는 그 문서의 「조회」와 「출력」, 이력은 「조회」(결함 98).
/// </summary>
[ApiController]
[Route("api/email")]
[Authorize(Policy = "TenantOnly")]
public sealed class EmailController : HitPanControllerBase
{
    private readonly IEmailService _email;
    private readonly IPdfRenderService _pdf;

    public EmailController(IEmailService email, IPdfRenderService pdf)
    {
        _email = email; _pdf = pdf;
    }

    [HttpGet("settings")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> GetSettings(CancellationToken ct)
    {
        if (EnsureTenant() is { } err) return err;
        var dto = await _email.GetSettingsAsync(TenantId!, ct).ConfigureAwait(false);
        return Ok(dto);
    }

    [HttpPut("settings")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> UpdateSettings([FromBody] UpdateEmailSettingsRequest req, CancellationToken ct)
    {
        if (EnsureTenant() is { } err) return err;
        await _email.UpdateSettingsAsync(TenantId!, req, ct).ConfigureAwait(false);
        return Ok();
    }

    [HttpPost("settings/test")]
    [Authorize(Policy = "TenantAdminOnly")]
    public async Task<IActionResult> TestSmtp(CancellationToken ct)
    {
        if (EnsureTenant() is { } err) return err;
        var resp = await _email.TestSmtpAsync(TenantId!, ct).ConfigureAwait(false);
        return Ok(resp);
    }

    [HttpPost("send")]
    [RequireDocumentPermission("req")] // 결함 98
    public async Task<IActionResult> Send([FromBody] SendDocumentEmailRequest req, CancellationToken ct)
    {
        if (EnsureTenant() is { } err) return err;
        if (RejectPayslip(req.DocumentType) is { } rejected) return rejected; // 98-가 권한 확인
        var resp = await _email.SendDocumentAsync(TenantId!, UserId, req, ct).ConfigureAwait(false);
        return Ok(resp);
    }

    [HttpGet("history")]
    [RequireDocumentPermission("documentType", History = true)] // 결함 98
    public async Task<IActionResult> GetHistory([FromServices] IPermissionService permission, [FromQuery] string? documentType, [FromQuery] int limit = 100, CancellationToken ct = default)
    {
        if (EnsureTenant() is { } err) return err;
        // 결함 98 — 대표는 전부, 직원은 볼 수 있는 종류만. 거르는 목록은 서버가 만든다.
        var rows = IsTenantAdmin
            ? await _email.GetHistoryAsync(TenantId!, documentType, limit, ct).ConfigureAwait(false)
            : await _email.GetHistoryAsync(TenantId!, string.IsNullOrEmpty(documentType)
                ? await DocumentPermission.ViewableHistoryTypesAsync(permission, UserId ?? "", TenantId!, ct).ConfigureAwait(false)
                : new List<string> { documentType }, limit, ct).ConfigureAwait(false);
        return Ok(rows);
    }

    /// <summary>
    /// 문서 PDF 미리보기. <b>거래문서 전용</b>이다.
    /// </summary>
    /// <remarks>
    /// <para>
    /// 🔴 <b>20260826작6 W5 봉합 — 급여명세서를 여기서 막는다.</b>
    /// </para>
    /// <para>
    /// 이 API 는 <c>[Authorize(TenantOnly)]</c> 뿐이라 <b>같은 회사 직원이면 누구나</b> 부를 수 있고,
    /// <c>documentType</c>·<c>documentId</c> 를 <b>그대로 받아</b> 렌더로 넘긴다.
    /// <c>RenderDocumentAsync</c> 는 <c>tenant_id</c> 만 보고 <b>사원 확인을 하지 않는다</b>.
    /// </para>
    /// <para>
    /// ⇒ W1 에서 <c>payslip</c> 을 문서타입으로 등록하는 순간 <b>이 길로 남의 급여명세서가 나갔다.</b>
    /// 실측으로 확인했다 — 평직원이 사장님 명세서 id 로 불러 <b>PDF 27KB 가 그대로 나왔다</b>
    /// (<i>급여명세서_사장님_2026-08.pdf</i>).
    /// </para>
    /// <para>
    /// 🔴 급여명세서는 <c>GET /api/payroll/slips/{{slipId}}/pdf</c> 로만 받는다 —
    /// 거기서 <b>본인 것인지</b> 를 확인한다. 거래문서 흐름은 <b>한 줄도 건드리지 않았다</b>(헌법 #1).
    /// </para>
    /// </remarks>
    [HttpGet("preview-pdf")]
    [RequireDocumentPermission("documentType")] // 결함 98
    public async Task<IActionResult> PreviewPdf([FromQuery] string documentType, [FromQuery] string documentId, CancellationToken ct)
    {
        if (EnsureTenant() is { } err) return err;

        // 🔴 급여명세서는 이 문으로 못 나간다. 여기엔 사원 확인이 없다.
        if (string.Equals(documentType, HitPan.Application.Services.PdfRenderService.PayslipDocType,
                StringComparison.OrdinalIgnoreCase))
        {
            return Forbid();
        }

        var (bytes, fname) = await _pdf.RenderDocumentAsync(TenantId!, documentType, documentId, ct).ConfigureAwait(false);
        return File(bytes, "application/pdf", fname);
    }

    /// <summary>거래처 이메일/대표명 lookup (Dialog 자동채움용).</summary>
    [HttpGet("partner-email")]
    public async Task<IActionResult> GetPartnerEmail([FromQuery] string partnerId, [FromServices] System.Data.IDbConnection db, CancellationToken ct)
    {
        if (EnsureTenant() is { } err) return err;
        if (string.IsNullOrWhiteSpace(partnerId)) return Ok(new { email = "", partnerName = "" });
        const string sql = "SELECT email, partner_name FROM partners WHERE tenant_id = @T AND partner_id = @P";
        var row = await Dapper.SqlMapper.QuerySingleOrDefaultAsync<(string email, string partner_name)>(
            db, sql, new { T = TenantId, P = partnerId }).ConfigureAwait(false);
        return Ok(new { email = row.email ?? "", partnerName = row.partner_name ?? "" });
    }
}
