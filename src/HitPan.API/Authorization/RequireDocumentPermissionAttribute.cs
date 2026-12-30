using HitPan.Application.DTOs.Email;
using HitPan.Application.DTOs.Fax;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace HitPan.API.Authorization;

/// <summary>
/// 20261230 결함 98 — 문서 종류 → 권한 줄. 문서를 내보내는 문과 보낸 기록이 <b>이 표 하나</b>로 판정한다.
/// </summary>
/// <remarks>글자가 정확히 같아야 한다(대소문자 · 빈칸 포함). 표에 없는 종류는 내보내지 않는다. 문서 종류를 늘리면 여기에도 적는다.</remarks>
public static class DocumentPermission
{
    /// <summary>업체 화면의 [메일 보내기] · [팩스] — 붙는 문서가 없는 글이다.</summary>
    public const string PartnerNotice = "partner_notice";

    private static readonly Dictionary<string, string> Menus = new(StringComparer.Ordinal)
    {
        ["quotation"] = "QUOTATION",
        ["sales-order"] = "SALES_ORDER",
        ["sales_order"] = "SALES_ORDER",
        ["delivery"] = "DELIVERY",
        ["sales-return"] = "DELIVERY",
        ["sales_return"] = "DELIVERY",
        ["tax-invoice"] = "TAX_INVOICE",
        ["tax_invoice"] = "TAX_INVOICE",
        ["invoice-exempt"] = "TAX_INVOICE",
        ["invoice_exempt"] = "TAX_INVOICE",
        ["purchase-order"] = "PURCHASE_ORDER",
        ["purchase_order"] = "PURCHASE_ORDER",
        ["purchase-receipt"] = "PURCHASE",
        ["purchase_receipt"] = "PURCHASE",
        ["purchase-return"] = "PURCHASE",
        ["purchase_return"] = "PURCHASE",
        ["return"] = "PURCHASE",
        ["payment-receipt"] = "COLLECTION",
        ["payment_receipt"] = "COLLECTION",
    };

    /// <summary>표에 적힌 종류와 줄 전부.</summary>
    public static IReadOnlyDictionary<string, string> Lines => Menus;

    /// <summary>이 문서를 내보낼 때 보는 권한 줄. 모르는 종류면 <c>null</c>.</summary>
    public static string? MenuOf(string? documentType) =>
        documentType is not null && Menus.TryGetValue(documentType, out var menu) ? menu : null;

    /// <summary>보낸 기록에서 보는 권한 줄 — 급여명세서 발송 기록은 「급여」 조회.</summary>
    public static string? HistoryMenuOf(string? documentType) =>
        documentType == PdfRenderService.PayslipDocType ? "PAYROLL" : MenuOf(documentType);

    /// <summary>
    /// 이 직원이 볼 수 있는 보낸 기록의 종류. 업체 안내는 직원 누구나. 목록에 없는 옛 종류는 대표만 본다(대표는 이 목록을 쓰지 않는다).
    /// </summary>
    public static async Task<List<string>> ViewableHistoryTypesAsync(IPermissionService permission, string userId, string tenantId, CancellationToken ct)
    {
        var types = new List<string> { PartnerNotice };
        // 연결 하나를 나눠 쓰므로 차례로 읽는다(#16).
        foreach (var line in Menus.Append(new(PdfRenderService.PayslipDocType, "PAYROLL")).GroupBy(l => l.Value, l => l.Key, StringComparer.Ordinal))
        {
            if (await permission.HasPermissionAsync(userId, tenantId, line.Key, "view", ct).ConfigureAwait(false)) types.AddRange(line);
        }

        return types;
    }

    /// <summary>내보내기 거절 글. 줄 이름은 「권한 설정」 화면에 보이는 그대로.</summary>
    public static string DeniedText(string menu) =>
        $"이 문서를 내보낼 권한이 없습니다. 대표님께 「권한 설정」에서 「{PermissionService.MenuNameOf(menu)}」의 조회와 출력을 켜 달라고 말씀해 주세요.";
}

/// <summary>
/// 20261230 결함 98 — 문서를 내보내는 문. 그 문서의 줄에서 「조회」와 「출력」이 <b>둘 다</b> 있어야 지난다.
/// <see cref="History"/> 를 켜면 보낸 기록의 문이고 「조회」만 본다.
/// </summary>
/// <remarks>종류는 <paramref name="argument"/> 로 적은, 함수가 <b>실제로 받은 값</b>에서만 읽는다. 주소를 직접 읽지 않는다.</remarks>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RequireDocumentPermissionAttribute : TypeFilterAttribute
{
    private bool _history;

    public RequireDocumentPermissionAttribute(string argument)
        : base(typeof(DocumentPermissionFilter))
    {
        Argument = argument;
        Arguments = new object[] { argument, false };
    }

    /// <summary>종류가 든 함수 인자의 이름.</summary>
    public string Argument { get; }

    /// <summary>보낸 기록의 문인가.</summary>
    public bool History
    {
        get => _history;
        set
        {
            _history = value;
            Arguments = new object[] { Argument, value };
        }
    }
}

/// <summary><see cref="RequireDocumentPermissionAttribute"/> 가 주입하는 필터. 대표 계정은 권한 서비스가 늘 참으로 답한다.</summary>
public sealed class DocumentPermissionFilter : IAsyncActionFilter
{
    private readonly IPermissionService _permission;
    private readonly ICurrentTenant _currentTenant;
    private readonly ILogger<DocumentPermissionFilter> _logger;
    private readonly string _argument;
    private readonly bool _history;

    public DocumentPermissionFilter(
        IPermissionService permission,
        ICurrentTenant currentTenant,
        ILogger<DocumentPermissionFilter> logger,
        string argument,
        bool history)
    {
        _permission = permission;
        _currentTenant = currentTenant;
        _logger = logger;
        _argument = argument;
        _history = history;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (string.IsNullOrEmpty(_currentTenant.UserId) || string.IsNullOrEmpty(_currentTenant.TenantId))
        {
            context.Result = new ForbidResult();
            return;
        }

        context.ActionArguments.TryGetValue(_argument, out var received);
        var ct = context.HttpContext.RequestAborted;
        IActionResult? refused;
        try
        {
            refused = _history ? await CheckHistoryAsync(received as string, ct).ConfigureAwait(false) : await CheckExportAsync(received, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "문서 권한 판정 실패 — 열지 않습니다. {Action}", context.ActionDescriptor.DisplayName);
            refused = Refuse(StatusCodes.Status403Forbidden, "권한을 확인하지 못했습니다. 잠시 뒤 다시 시도해 주세요.");
        }

        if (refused is not null)
        {
            context.Result = refused;
            return;
        }

        await next().ConfigureAwait(false);
    }

    private async Task<IActionResult?> CheckExportAsync(object? received, CancellationToken ct)
    {
        var (type, noDocument) = received switch
        {
            string text => (text, false),
            // 붙는 문서가 없다는 판정은 두 서비스와 같다(빈칸만 있어도 빈 것).
            SendDocumentEmailRequest mail => (mail.DocumentType, string.IsNullOrWhiteSpace(mail.DocumentId)),
            SendFaxRequest fax => (fax.DocumentType, string.IsNullOrWhiteSpace(fax.DocumentId)),
            _ => ((string?)null, false)
        };
        if (type == DocumentPermission.PartnerNotice && noDocument) return null;

        if (string.Equals(type?.Trim(), PdfRenderService.PayslipDocType, StringComparison.OrdinalIgnoreCase))
            return Refuse(StatusCodes.Status400BadRequest, "급여명세서는 여기서 내보낼 수 없습니다. 급여관리 화면을 이용해 주세요.");
        if (DocumentPermission.MenuOf(type) is not { } menu)
            return Refuse(StatusCodes.Status400BadRequest, "지원하지 않는 문서입니다.");

        return await HasAsync(menu, "view", ct).ConfigureAwait(false) && await HasAsync(menu, "export", ct).ConfigureAwait(false)
            ? null
            : Refuse(StatusCodes.Status403Forbidden, DocumentPermission.DeniedText(menu));
    }

    private async Task<IActionResult?> CheckHistoryAsync(string? type, CancellationToken ct)
    {
        // 종류를 안 주면 지나고, 함수가 볼 수 있는 종류만 돌려준다.
        if (string.IsNullOrEmpty(type) || type == DocumentPermission.PartnerNotice || _currentTenant.AccountType == "tenant_admin") return null;
        if (DocumentPermission.HistoryMenuOf(type) is not { } menu)
            return Refuse(StatusCodes.Status403Forbidden, "이 기록은 대표 계정만 볼 수 있습니다.");
        return await HasAsync(menu, "view", ct).ConfigureAwait(false) ? null : PermissionDenied.Result((menu, "view"));
    }

    private Task<bool> HasAsync(string menu, string action, CancellationToken ct) =>
        _permission.HasPermissionAsync(_currentTenant.UserId, _currentTenant.TenantId, menu, action, ct);

    private static ObjectResult Refuse(int status, string message) => new(new { message }) { StatusCode = status };
}
