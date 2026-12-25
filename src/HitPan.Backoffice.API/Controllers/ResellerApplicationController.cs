using System.ComponentModel.DataAnnotations;
using Dapper;
using HitPan.Backoffice.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;

namespace HitPan.Backoffice.API.Controllers;

// 협력업체 가입 신청 API (사장님 결재 2026-06-04, 헌법 #35 정합)
//
// 흐름:
//   1) 신청 접수 → reseller_applications INSERT (status='pending')
//   2) 임시 표준 PDF 계약서 자동 생성 (QuestPDF)
//   3) 신청자 이메일로 PDF 첨부 송부
//   4) 응답: applicationId
//
// 헌법 정합:
//   #15 — 빈 catch 금지
//   #18·#22 — 본사 백오피스 DB(reseller_applications), 평문 사업자번호 저장 (해시 아님 — 본사 운영 데이터)
//   #20 — 신청 → PDF → 메일 끊김 0
//   #29 — SMTP 자격증명 환경변수 (EmailSender에서 처리)
//   #35 — 신청 입구·코드·DB 모두 본사 백오피스 영역
[ApiController]
[Route("api/backoffice/reseller-applications")]
[AllowAnonymous]
public class ResellerApplicationController : ControllerBase
{
    private readonly IConfiguration _config;
    private readonly IEmailSender _email;
    private readonly IContractPdfGenerator _pdf;
    private readonly ILogger<ResellerApplicationController> _logger;

    public ResellerApplicationController(
        IConfiguration config,
        IEmailSender email,
        IContractPdfGenerator pdf,
        ILogger<ResellerApplicationController> logger)
    {
        _config = config;
        _email = email;
        _pdf = pdf;
        _logger = logger;
    }

    // 20261225작6 — 정식 이후로 결재된 대리점 신청 입구를 서버에서 닫음(DC-345).
    //   정식 때 여는 자리는 여기 한 곳이다(true → false). 아래 접수 코드는 그대로 남긴다(#1).
    //   const 가 아니라 속성인 까닭: 시험이 「다시 연 상태」로 남긴 코드를 계속 잰다. 요청 값으로는 못 바꾼다.
    internal bool IsClosed { get; init; } = true;

    // 신청 화면(ResellerApplyPage)이 이 글을 그대로 보여 준다.
    internal const string MsgClosed = "대리점 신청은 정식 출시 뒤에 받습니다";

    [HttpPost]
    public async Task<IActionResult> Submit([FromBody] ApplyRequest req, CancellationToken ct)
    {
        if (IsClosed) return StatusCode(StatusCodes.Status410Gone, new { success = false, message = MsgClosed });

        if (req is null)
            return BadRequest(new { success = false, message = "요청 비어 있음" });

        if (!req.AgreeTerms || !req.AgreePrivacy)
            return BadRequest(new { success = false, message = "필수 약관 2건에 모두 동의해주세요." });

        if (string.IsNullOrWhiteSpace(req.CompanyName)
            || string.IsNullOrWhiteSpace(req.CeoName)
            || string.IsNullOrWhiteSpace(req.ContactName)
            || string.IsNullOrWhiteSpace(req.Email)
            || string.IsNullOrWhiteSpace(req.Phone)
            || string.IsNullOrWhiteSpace(req.BizNo))
            return BadRequest(new { success = false, message = "필수 항목을 모두 입력해주세요." });

        var bizNoNormalized = req.BizNo.Replace("-", "").Replace(" ", "").Trim();
        if (bizNoNormalized.Length != 10 || !bizNoNormalized.All(char.IsDigit) || !IsValidBizNoChecksum(bizNoNormalized))
            return BadRequest(new { success = false, message = "올바르지 않은 사업자번호입니다." });

        var applicationId = Guid.NewGuid().ToString();
        var issuedAt = DateTime.Now;

        try
        {
            await using var db = await OpenAsync(ct);
            await db.ExecuteAsync(@"
                INSERT INTO reseller_applications
                  (application_id, company_name, representative_name, contact_name,
                   contact_email, contact_phone, business_no, region, sales_channel,
                   expected_customers, motivation, status, submitted_at)
                VALUES
                  (@ApplicationId, @CompanyName, @CeoName, @ContactName,
                   @Email, @Phone, @BizNo, @Region, @SalesChannel,
                   @ExpectedCustomers, @Motivation, 'pending', UTC_TIMESTAMP())",
                new
                {
                    ApplicationId = applicationId,
                    req.CompanyName,
                    req.CeoName,
                    req.ContactName,
                    req.Email,
                    req.Phone,
                    BizNo = bizNoNormalized,
                    Region = req.SalesRegion,
                    SalesChannel = req.ContactTitle, // 담당자 직책을 sales_channel에 저장
                    ExpectedCustomers = req.SalesYears,
                    Motivation = req.Reason
                });

            _logger.LogInformation("[ResellerApply] submitted id={Id} company={Company} email={Email}",
                applicationId, req.CompanyName, req.Email);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[ResellerApply] DB insert 실패 company={Company} email={Email}",
                req.CompanyName, req.Email);
            return StatusCode(500, new { success = false, message = "신청 접수 중 오류가 발생했습니다. 잠시 후 다시 시도해주세요." });
        }

        // PDF 생성 + 메일 송부 — 실패해도 신청은 접수됨
        byte[]? pdfBytes = null;
        try
        {
            var input = new ResellerContractInput(
                ApplicationId: applicationId,
                CompanyName: req.CompanyName,
                BizNo: FormatBizNo(bizNoNormalized),
                CeoName: req.CeoName,
                CompanyAddress: req.CompanyAddress ?? "",
                ContactName: req.ContactName,
                ContactTitle: req.ContactTitle ?? "",
                Phone: req.Phone,
                Email: req.Email,
                SalesRegion: req.SalesRegion,
                SalesYears: req.SalesYears,
                Reason: req.Reason,
                IssuedAt: issuedAt);
            pdfBytes = _pdf.CreateResellerContract(input);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[ResellerApply] PDF 생성 실패 id={Id}", applicationId);
        }

        // 🔴 20261015작B1 갈래 E — 발송기는 자격증명 미저장 시 **예외를 던지지 않고 false 를 돌려준다**
        //    (EmailSender 의 미저장 분기). 그래서 아래 catch 만으로는 「안 갔다」를 알 수 없었다.
        //    반환값을 받아 신청자에게 **사실만** 말한다. 접수 자체는 그대로 성공이다(#20).
        var mailSent = false;

        // 🔴 20261015작B1 갈래 G(G-3 · P1-3) — 첨부 유무를 **try 밖으로 끌어올린다.**
        //    종전엔 try 안에만 있어 아래 return 이 못 봤고, 그래서 응답 문구가 mailSent 만 보고
        //    **(발송 O · 첨부 X)** 에서 「초안이 발송되었습니다」를 말했다 —
        //    같은 건의 메일 본문은 「초안은 본사 확인 후 별도로 보내드립니다」였다(서로 반대).
        //    🔴 판정의 출처는 계속 한 곳이다(여기 한 변수). pdfBytes 를 return 에서 다시 보면 출처가 둘이 된다.
        var hasAttachment = false;

        try
        {
            // 🔴 PM 합류 2026-10-15 — 이 자리에서 갈래 E(반환값을 받는다)와 갈래 F(본문을 첨부 유무로
            //    갈라 만든다)가 겹쳤다. 둘 다 살렸다. 한쪽만 살리면 거짓 하나가 남는다.
            hasAttachment = pdfBytes is not null;
            var html = BuildEmailHtml(req.CompanyName, applicationId, hasAttachment);
            // 뒤 `pdfBytes is not null` 은 컴파일러 널 흐름 분석용이다(#19 경고 0). 판정은 hasAttachment 가 한다.
            if (hasAttachment && pdfBytes is not null)
            {
                mailSent = await _email.SendWithAttachmentAsync(
                    req.Email,
                    "[히트판] 협력업체 가입계약서 (초안)",
                    html,
                    pdfBytes,
                    $"히트판_협력업체_가입계약서_{applicationId[..8]}.pdf",
                    "application/pdf",
                    ct);
            }
            else
            {
                mailSent = await _email.SendAsync(
                    req.Email,
                    "[히트판] 협력업체 가입 신청 접수",
                    html,
                    ct);
            }

            if (mailSent)
            {
                _logger.LogInformation("[ResellerApply] 메일 송부 완료 id={Id} email={Email} attached={Att}",
                    applicationId, req.Email, pdfBytes is not null);
            }
            else
            {
                // #15 — 발송기가 false 를 돌려준 경로(예외 아님). 이 줄이 없으면 아무도 모른다.
                _logger.LogWarning("[ResellerApply] 메일 미송부(발송기 false) id={Id} email={Email} attached={Att}",
                    applicationId, req.Email, pdfBytes is not null);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[ResellerApply] 메일 송부 실패 id={Id} email={Email}", applicationId, req.Email);
        }

        return Ok(new
        {
            success = true,
            // 🔴 갈래 E — 종전 문구는 지우지 않고(#1) 보냈을 때만 쓴다. 안 갔으면 안 갔다고 말한다(#23 개발 용어 0).
            // 🔴 갈래 G(G-3 · 작지서 §18-3) — 2종 → **3종**. 종전 두 문구는 한 글자도 안 바꿨고(#1)
            //    가운데 한 경우를 **더했다**: 메일은 갔지만 **초안이 안 붙은** 경우.
            //    그 경우 종전엔 MsgMailSent 가 나가 화면이 「초안이 발송되었습니다」라고 거짓을 말했다.
            message = mailSent
                ? (hasAttachment ? MsgMailSent : MsgMailSentNoAttachment)
                : MsgMailPending,
            applicationId
        });
    }

    // 🔴 20261015작B1 갈래 E — 신청자가 읽는 문장. 사실이면서 평범해야 한다(#23).
    //    MsgMailSent 는 종전 문구 그대로다(#1 덮어쓰기 금지).
    internal const string MsgMailSent =
        "신청이 접수되었습니다. 가입계약서 초안이 이메일로 발송되었습니다. 본사 검토 후 정식 계약서가 별도로 발송됩니다.";

    // 🔴 20261015작B1 갈래 G(G-3 · P1-3) — **메일은 갔고 초안은 안 붙은** 경로. 작지서 §18-3 표 그대로다.
    //    종전엔 이 경우도 MsgMailSent 였다 ⇒ 화면은 「초안이 발송되었습니다」, 같은 건의 메일 본문은
    //    「초안은 본사 확인 후 별도로 보내드립니다」 — 서로 반대고 거짓인 쪽이 화면이었다.
    //    도달 경로는 실재한다: 위 PDF 생성 실패(catch) → pdfBytes 널 → 첨부 없는 발송이 성공.
    //    🔴 이 문장은 같은 건의 **메일 본문과 일치한다**(BuildEmailHtml 의 첨부 없는 가지).
    internal const string MsgMailSentNoAttachment =
        "신청이 접수되었습니다. 접수 안내 메일을 보내드렸습니다. 가입계약서 초안은 담당자 확인 후 입력하신 이메일로 보내드립니다. 본사 검토 후 정식 계약서가 별도로 발송됩니다.";

    //    메일이 아직 안 간 경로 — 「발송되었다」고 말하지 않는다. 접수는 성공이므로 신청번호는 그대로 안내한다.
    internal const string MsgMailPending =
        "신청이 접수되었습니다. 가입계약서 초안은 담당자 확인 후 입력하신 이메일로 보내드립니다. 본사 검토 후 정식 계약서가 별도로 발송됩니다.";

    private async Task<MySqlConnection> OpenAsync(CancellationToken ct)
    {
        var cs = _config.GetConnectionString("BackofficeDb")
                 ?? _config.GetConnectionString("Default")
                 ?? throw new InvalidOperationException("ConnectionStrings:BackofficeDb 미설정");
        var c = new MySqlConnection(cs);
        await c.OpenAsync(ct);
        return c;
    }

    private static bool IsValidBizNoChecksum(string bn)
    {
        if (bn.Length != 10) return false;
        ReadOnlySpan<int> w = stackalloc int[] { 1, 3, 7, 1, 3, 7, 1, 3, 5 };
        int sum = 0;
        for (int i = 0; i < 9; i++) sum += (bn[i] - '0') * w[i];
        sum += ((bn[8] - '0') * 5) / 10;
        int expected = (10 - (sum % 10)) % 10;
        return expected == (bn[9] - '0');
    }

    private static string FormatBizNo(string bn) =>
        bn.Length == 10 ? $"{bn[..3]}-{bn.Substring(3, 2)}-{bn.Substring(5)}" : bn;

    // ══════════════════════════════════════════════════════════════════════════
    // 🔴 20261015작B1 갈래F(F-3) — 메일 본문. 첨부가 **실제로 붙는지**에 따라 한 문장이 갈린다.
    //
    //   [고친 거짓] 이 함수는 본문을 한 번만 만들었고 그 안에 「첨부된 가입계약서 초안 PDF를
    //   확인해주십시오」가 고정으로 있었다. PDF 생성이 실패하면(:129 LogWarning 후 null 유지)
    //   첨부 없이 메일이 나가는데 본문은 그대로 「첨부된 PDF」를 말했다 — 손님은 없는 첨부를 찾는다.
    //
    //   [#1 덮어쓰기 금지] 첨부가 붙는 경로의 문장은 **한 글자도 안 바꿨다.** 분기를 더했을 뿐이다.
    //   [#23] 손님 메일이므로 개발 용어 금지 — 왜 첨부가 없는지(생성 실패)는 말하지 않는다.
    //
    //   [public static 인 이유] 게이트 BackofficeResellerScreenTruthGateTests(G-B1-F-4·F-5)가
    //   **실물 본문**을 직접 읽어 「첨부된」 유무를 잰다. 베낀 모양으로 재면 여기가 바뀌어도 초록이다.
    //   MVC 는 static 메서드를 액션으로 보지 않는다([NonAction] 은 의도 표시).
    // ══════════════════════════════════════════════════════════════════════════
    [NonAction]
    public static string BuildEmailHtml(string companyName, string applicationId, bool hasAttachment)
    {
        var contractLine = hasAttachment
            ? "첨부된 <b>가입계약서 초안 PDF</b>를 확인해주십시오. 본사 검토·승인 후 정식 계약서가 별도로 발송됩니다."
            : "<b>가입계약서 초안</b>은 본사 확인 후 별도로 보내드립니다. 본사 검토·승인 후 정식 계약서가 함께 전달됩니다.";

        return $@"
<div style='font-family:-apple-system,BlinkMacSystemFont,Pretendard,Segoe UI,Roboto,sans-serif;max-width:560px;margin:0 auto;padding:32px;color:#1A2B4A;'>
  <h2 style='color:#0F6E56;margin:0 0 16px;'>협력업체 가입 신청이 접수되었습니다</h2>
  <p>안녕하세요, <b>{System.Net.WebUtility.HtmlEncode(companyName)}</b> 담당자님.</p>
  <p>히트판 협력업체 가입 신청이 정상 접수되었습니다.</p>
  <div style='background:#F0FAF6;border:1px solid #C7E9D9;border-radius:12px;padding:16px;margin:20px 0;'>
    <div style='font-size:13px;color:#6B7280;margin-bottom:4px;'>신청 번호</div>
    <div style='font-size:16px;font-weight:700;color:#0F6E56;font-family:Consolas,Monaco,monospace;'>{applicationId}</div>
  </div>
  <p>{contractLine}</p>
  <p style='margin-top:24px;color:#6B7280;font-size:13px;'>이 메일은 발신 전용입니다. 문의는 partners@hitpan.kr 로 부탁드립니다.</p>
</div>";
    }

    public class ApplyRequest
    {
        [Required] public string CompanyName { get; set; } = "";
        [Required] public string BizNo { get; set; } = "";
        [Required] public string CeoName { get; set; } = "";
        public string? CompanyAddress { get; set; }
        [Required] public string ContactName { get; set; } = "";
        public string? ContactTitle { get; set; }
        [Required] public string Phone { get; set; } = "";
        [Required, EmailAddress] public string Email { get; set; } = "";
        public string? SalesRegion { get; set; }
        public int? SalesYears { get; set; }
        public string? Reason { get; set; }
        [Required] public bool AgreeTerms { get; set; }
        [Required] public bool AgreePrivacy { get; set; }
    }
}
