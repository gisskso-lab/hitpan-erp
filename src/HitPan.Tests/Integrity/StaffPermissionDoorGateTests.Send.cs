using HitPan.API.Controllers;
using HitPan.Application.DTOs.Email;
using HitPan.Application.DTOs.Fax;
using HitPan.Application.DTOs.Payroll;
using HitPan.Application.Interfaces;
using HitPan.Infrastructure.Security;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261229 DC-773 — 권한 확인(결함 98-가 · DB 불필요).</summary>
public sealed partial class StaffPermissionDoorGateTests
{
    [Theory(DisplayName = "결함 98-가 🔴 권한 확인(메일 · 팩스)")]
    [InlineData("none", "payslip")]
    [InlineData("none", "PAYSLIP")]
    [InlineData("full", " Payslip ")]
    [InlineData("owner", "payslip")]
    [InlineData("owner", "PAYSLIP")]
    public async Task 메일_팩스_보내기_거절(string user, string type)
    {
        // 서비스를 부르지 않으면 그리는 일도 이력 줄도 없다(둘 다 서비스 안에서 난다).
        var email = new Mock<IEmailService>(MockBehavior.Strict);
        var fax = new Mock<IFaxService>(MockBehavior.Strict);
        var pdf = new Mock<IPdfRenderService>(MockBehavior.Strict);

        foreach (var result in new[]
                 {
                     await new EmailController(email.Object, pdf.Object) { ControllerContext = ScopeCtx(user, "e-1") }
                         .Send(new SendDocumentEmailRequest { DocumentType = type, DocumentId = "d-1", RecipientEmail = "a@b.c" }, default),
                     await new FaxController(fax.Object) { ControllerContext = ScopeCtx(user, "e-1") }
                         .Send(new SendFaxRequest { DocumentType = type, DocumentId = "d-1", RecipientFaxNo = "02-000-0000" }, default)
                 })
        {
            var bad = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Contains("급여관리", bad.Value!.ToString(), StringComparison.Ordinal);
        }

        Assert.Empty(email.Invocations);
        Assert.Empty(fax.Invocations);
        Assert.Empty(pdf.Invocations);
    }

    [Theory(DisplayName = "결함 98-가 대조 · 거래 문서와 업체 안내는 그대로 서비스로 간다")]
    [InlineData("quotation")]
    [InlineData("delivery")]
    [InlineData("partner_notice")]
    public async Task 메일_팩스_보내기_대조(string type)
    {
        var mail = new SendDocumentEmailRequest { DocumentType = type };
        var paper = new SendFaxRequest { DocumentType = type };
        var email = new Mock<IEmailService>(MockBehavior.Strict);
        email.Setup(s => s.SendDocumentAsync(Tenant, "none", mail, default)).ReturnsAsync(new SendEmailResponse { Success = true });
        var fax = new Mock<IFaxService>(MockBehavior.Strict);
        fax.Setup(s => s.SendDocumentAsync(Tenant, "none", paper, default)).ReturnsAsync(new SendFaxResponse { Success = true });

        Assert.IsType<OkObjectResult>(await new EmailController(email.Object, Mock.Of<IPdfRenderService>()) { ControllerContext = ScopeCtx("none", "e-1") }.Send(mail, default));
        Assert.IsType<OkObjectResult>(await new FaxController(fax.Object) { ControllerContext = ScopeCtx("none", "e-1") }.Send(paper, default));
        email.VerifyAll();
        fax.VerifyAll();
    }

    [Fact(DisplayName = "결함 98-가 대조 · 권한 확인(급여관리의 메일발송은 그대로)")]
    public async Task 급여명세서_전용_발송은_그대로()
    {
        var request = new SendPayslipMailRequest { Year = 2026, Month = 12, SlipIds = new List<string> { "s-1" } };
        var mail = new Mock<IPayslipMailService>();
        mail.Setup(s => s.SendAsync(Tenant, It.IsAny<string>(), request, It.IsAny<CancellationToken>())).ReturnsAsync(new SendPayslipMailResponse());
        var sut = new PayrollController(Mock.Of<IPayrollService>(), PermissionTable().Object, new CurrentTenant(), mail.Object)
        {
            ControllerContext = ScopeCtx("full", "e-1")
        };

        Assert.IsType<OkObjectResult>(await sut.SendMail(request, default));
        mail.VerifyAll();
        // 전용 발송도 공용 메일 서비스를 지나므로 확인은 컨트롤러에만 둔다.
        var service = File.ReadAllText(Path.Combine(RepoRoot(), "src", "HitPan.Application", "Services", "EmailService.cs"));
        Assert.DoesNotContain("RejectPayslip", service, StringComparison.Ordinal);
        Assert.DoesNotContain("PayslipDocType", service, StringComparison.Ordinal);
    }
}
