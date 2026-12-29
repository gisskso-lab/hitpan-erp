using System.Data;
using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using HitPan.API.Authorization;
using HitPan.API.Controllers;
using HitPan.API.Middleware;
using HitPan.Application.Common;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.DTOs.Item;
using HitPan.Application.DTOs.Partner;
using HitPan.Application.Interfaces;
using HitPan.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>컨트롤러 함수 하나와 거기 붙은 문 · 표식(반사). G-1 과 G-10 이 같은 눈으로 본다.</summary>
/// <param name="Key"><c>컨트롤러.함수</c></param>
/// <param name="Verb">HTTP 동사. 동사 속성이 없는 공개 함수는 <c>ANY</c>.</param>
/// <param name="ClassDoor">클래스 문. 정책 이름 · 로그인만 = <c>Login</c> · 익명 = <c>Anonymous</c> · 없음 = 빈 글.</param>
/// <param name="MethodDoor">함수 문(꼴은 위와 같음).</param>
/// <param name="Marks">권한 표식. <c>메뉴:동작</c> 또는 <c>LEVEL:n</c>.</param>
internal sealed record ApiDoor(string Key, string Verb, string ClassDoor, string MethodDoor, string Marks)
{
    /// <summary>권한 표식이 있거나 대표만 지나는 함수. 익명 허용이 붙으면 다른 문이 있어도 열린 것이다.</summary>
    public bool Closed =>
        !Has("Anonymous") && (Marks.Length > 0 || Has("TenantAdminOnly"));

    private bool Has(string door) =>
        (ClassDoor + "," + MethodDoor).Split(',').Contains(door, StringComparer.Ordinal);

    /// <summary>ERP API 의 모든 컨트롤러 함수(반사). <c>[NonAction]</c> 은 주소가 없어 뺀다.</summary>
    public static IReadOnlyList<ApiDoor> ReadAll() =>
        typeof(CollectionController).Assembly.GetTypes()
            .Where(t => t.IsPublic && !t.IsAbstract && typeof(ControllerBase).IsAssignableFrom(t))
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public)
                .Where(m => !m.IsSpecialName && m.DeclaringType!.Assembly == typeof(CollectionController).Assembly
                            && m.GetCustomAttribute<NonActionAttribute>(true) is null)
                .Select(m => new ApiDoor(
                    $"{t.Name}.{m.Name}",
                    string.Join("+", m.GetCustomAttributes(true).OfType<IActionHttpMethodProvider>()
                        .SelectMany(h => h.HttpMethods).Distinct().OrderBy(x => x, StringComparer.Ordinal).DefaultIfEmpty("ANY")),
                    DoorOf(t), DoorOf(m), MarksOf(t, m))))
            .OrderBy(d => d.Key, StringComparer.Ordinal).ThenBy(d => d.Verb, StringComparer.Ordinal)
            .ToList();

    private static string DoorOf(MemberInfo member) => string.Join(",", member.GetCustomAttributes(true)
        .Select(a => a switch
        {
            IAllowAnonymous => "Anonymous",
            AuthorizeAttribute z => z.Policy ?? (z.Roles is null ? "Login" : "Roles=" + z.Roles),
            _ => null
        })
        .Where(x => x is not null).OrderBy(x => x, StringComparer.Ordinal));

    private static string MarksOf(params MemberInfo[] members) => string.Join(",", members
        .SelectMany(x => x.GetCustomAttributes(true))
        .Select(a => a switch
        {
            RequirePermissionAttribute p => string.Join(":", p.Arguments!),
            RequireUsersLevelAttribute l => "LEVEL:" + l.Level,
            _ => null
        })
        .Where(x => x is not null).OrderBy(x => x, StringComparer.Ordinal));
}

/// <summary>
/// 🔴 20261225 DC-753 · DF-E-009-④ · 009-⑤ · 253-⑴ · 260-⑴ · 241-⑶ · 291-⑵ — 직원 권한 문 게이트(설계 §8 G-1 ~ G-3 · DB 불필요).
/// </summary>
/// <remarks>
/// <para><b>G-1</b> 이번에 고친 컨트롤러 11개(업체는 연체 조회 하나만)와 상품 · 규격 · BOM 컨트롤러 셋(20261227)의 함수마다 「클래스 문 + 함수 문 + 표식」이 손으로 적은 기대표와
/// 정확히 같다. 표에 없는 새 함수도 빨강. 클래스 문을 내렸으므로 <b>표식을 빠뜨린 함수는 전 직원에게 열린다</b> — 그것을 막는 자리다.</para>
/// <para><b>G-2 · G-3</b> 같은 함수를 TestHost 위에서 실제 요청으로 부른다. 라우팅 · 정책 · <see cref="TenantMiddleware"/> ·
/// <see cref="PermissionFilter"/> · <see cref="UsersLevelFilter"/> 는 실물이고, 권한 표(<see cref="IPermissionService"/>)만 가짜다.
/// 문을 다 지나면 <see cref="DoorPassed"/> 가 본문을 돌리지 않고 <c>299</c> 로 끝낸다 — 「403 이 아님」이 다른 오류 덕분인 거짓 초록을 막는다.</para>
/// <para>한계: 함수 본문 안의 거절 · 세션 · 약관 미들웨어 · 실제 권한 표 읽기는 여기 없다(G-4 · G-7 · G-9 와 화면 실측 몫).</para>
/// </remarks>
public sealed partial class StaffPermissionDoorGateTests
{
    /// <summary>기대표 한 줄. <c>Who</c> = 대표 · 전체허용 · 일부허용(「수금」 보기 · 등록만) · 전체해제 순서로 O 열림 / X 막힘.</summary>
    internal sealed record Row(string Key, string Verb, string Url, string ClassDoor, string MethodDoor, string Marks, string Who);

    /// <summary>🔴 손으로 적은 기대표(설계 §2 · §4). 코드에서 뽑아 만들지 않는다 — 뽑으면 코드가 틀려도 초록이다.</summary>
    internal static readonly Row[] Table =
    {
        new("CollectionController.GetCollections", "GET", "/api/collections", "TenantOnly", "", "COLLECTION:view", "OOOX"),
        new("CollectionController.GetCollectionsPaged", "GET", "/api/collections/paged", "TenantOnly", "", "COLLECTION:view", "OOOX"),
        new("CollectionController.CreateCollection", "POST", "/api/collections", "TenantOnly", "", "COLLECTION:create", "OOOX"),
        new("CollectionController.DeleteCollection", "DELETE", "/api/collections/x1", "TenantOnly", "", "COLLECTION:delete", "OOXX"),
        new("CollectionController.GetPayments", "GET", "/api/payments", "TenantOnly", "", "PAYMENT:view", "OOXX"),
        new("CollectionController.CreatePayment", "POST", "/api/payments", "TenantOnly", "", "PAYMENT:create", "OOXX"),
        new("CollectionController.DeletePayment", "DELETE", "/api/payments/x1", "TenantOnly", "", "PAYMENT:delete", "OOXX"),
        new("CollectionController.GetReceivables", "GET", "/api/finance/receivables", "TenantOnly", "", "COLLECTION:view", "OOOX"),
        new("CollectionController.GetPayables", "GET", "/api/finance/payables", "TenantOnly", "", "PAYMENT:view", "OOXX"),
        new("FinanceController.GetCashbook", "GET", "/api/finance/cashbook", "TenantOnly", "", "ACCOUNTING:view", "OOXX"),
        new("FinanceController.CreateCashbook", "POST", "/api/finance/cashbook", "TenantOnly", "", "ACCOUNTING:create", "OOXX"),
        new("FinanceController.DeleteCashbook", "DELETE", "/api/finance/cashbook/x1", "TenantOnly", "", "ACCOUNTING:delete", "OOXX"),
        new("FinanceController.GetPurchaseSalesLedger", "GET", "/api/finance/purchase-sales-ledger", "TenantOnly", "", "ACCOUNTING:view", "OOXX"),
        new("FinanceController.GetVat", "GET", "/api/finance/vat", "TenantOnly", "", "ACCOUNTING:view", "OOXX"),
        new("FinanceController.GetExpenses", "GET", "/api/finance/expenses", "TenantOnly", "", "ACCOUNTING:view", "OOXX"),
        new("FinanceController.CreateExpense", "POST", "/api/finance/expenses", "TenantOnly", "", "ACCOUNTING:create", "OOXX"),
        new("FinanceController.ProcessExpense", "POST", "/api/finance/expenses/x1/process", "TenantOnly", "", "ACCOUNTING:update", "OOXX"),
        new("FinanceController.CheckIntegrity", "GET", "/api/finance/integrity-check", "TenantOnly", "", "ACCOUNTING:view", "OOXX"),
        // 20261229 결함 17 — 결재와 업무가 안 이어진 옛 자료 보기 · 장부에 반영
        new("FinanceController.GetApprovalGaps", "GET", "/api/finance/approval-gaps", "TenantOnly", "", "ACCOUNTING:view", "OOXX"),
        new("FinanceController.PostExpenseJournal", "POST", "/api/finance/expenses/x1/post-journal", "TenantOnly", "", "ACCOUNTING:update", "OOXX"),
        new("FinanceController.GetProfit", "GET", "/api/finance/profit", "TenantOnly", "", "ACCOUNTING:view", "OOXX"),
        new("FinanceController.GetDashboard", "GET", "/api/finance/dashboard", "TenantOnly", "", "ACCOUNTING:view", "OOXX"),
        new("FinanceController.GetTrialBalance", "GET", "/api/finance/trial-balance", "TenantOnly", "", "ACCOUNTING:view", "OOXX"),
        new("FinanceController.GetAccounts", "GET", "/api/finance/accounts", "TenantOnly", "", "ACCOUNTING:view", "OOXX"),
        new("FinanceController.CreateAccount", "POST", "/api/finance/accounts", "TenantOnly", "", "ACCOUNTING:create", "OOXX"),
        new("FinanceController.UpdateAccount", "PUT", "/api/finance/accounts/x1", "TenantOnly", "", "ACCOUNTING:update", "OOXX"),
        new("FinanceController.DeleteAccount", "DELETE", "/api/finance/accounts/x1", "TenantOnly", "", "ACCOUNTING:delete", "OOXX"),
        new("BillsCardsBankController.ListBills", "GET", "/api/finance/bills", "TenantOnly", "", "ACCOUNTING:view", "OOXX"),
        new("BillsCardsBankController.CreateBill", "POST", "/api/finance/bills", "TenantOnly", "", "ACCOUNTING:create", "OOXX"),
        new("BillsCardsBankController.UpdateBillStatus", "PUT", "/api/finance/bills/x1/status", "TenantOnly", "", "ACCOUNTING:update", "OOXX"),
        new("BillsCardsBankController.ListCardPayments", "GET", "/api/finance/card-payments", "TenantOnly", "", "ACCOUNTING:view", "OOXX"),
        new("BillsCardsBankController.GetCardPayment", "GET", "/api/finance/card-payments/x1", "TenantOnly", "", "ACCOUNTING:view", "OOXX"),
        new("BillsCardsBankController.CreateCardPayment", "POST", "/api/finance/card-payments", "TenantOnly", "", "ACCOUNTING:create", "OOXX"),
        new("BillsCardsBankController.ListBankTx", "GET", "/api/finance/bank-transactions", "TenantOnly", "", "ACCOUNTING:view", "OOXX"),
        new("BillsCardsBankController.CreateBankTx", "POST", "/api/finance/bank-transactions", "TenantOnly", "", "ACCOUNTING:create", "OOXX"),
        new("PartnerController.GetAging", "GET", "/api/partners/aging", "Login", "TenantOnly", "COLLECTION:view", "OOOX"),
        new("WarehouseController.GetList", "GET", "/api/warehouses", "TenantOnly", "TenantOnly", "", "OOOO"),
        new("WarehouseController.Create", "POST", "/api/warehouses", "TenantOnly", "TenantAdminOnly", "", "OXXX"),
        new("WarehouseController.Update", "PUT", "/api/warehouses/x1", "TenantOnly", "TenantAdminOnly", "", "OXXX"),
        new("WarehouseController.Delete", "DELETE", "/api/warehouses/x1", "TenantOnly", "TenantAdminOnly", "", "OXXX"),
        new("DepartmentController.GetList", "GET", "/api/departments", "TenantOnly", "TenantOnly", "", "OOOO"),
        new("DepartmentController.Create", "POST", "/api/departments", "TenantOnly", "TenantAdminOnly", "", "OXXX"),
        new("DepartmentController.Update", "PUT", "/api/departments/x1", "TenantOnly", "TenantAdminOnly", "", "OXXX"),
        new("DepartmentController.Delete", "DELETE", "/api/departments/x1", "TenantOnly", "TenantAdminOnly", "", "OXXX"),
        new("PositionController.GetList", "GET", "/api/positions", "TenantOnly", "TenantOnly", "", "OOOO"),
        new("PositionController.Create", "POST", "/api/positions", "TenantOnly", "TenantAdminOnly", "", "OXXX"),
        new("PositionController.Update", "PUT", "/api/positions/x1", "TenantOnly", "TenantAdminOnly", "", "OXXX"),
        new("PositionController.Delete", "DELETE", "/api/positions/x1", "TenantOnly", "TenantAdminOnly", "", "OXXX"),
        new("EmployeeController.GetList", "GET", "/api/employees", "TenantOnly", "TenantOnly", "HR:view", "OOXX"),
        new("EmployeeController.GetDepartments", "GET", "/api/employees/departments", "TenantOnly", "TenantOnly", "", "OOOO"),
        new("EmployeeController.GetApproverCandidates", "GET", "/api/employees/approver-candidates", "TenantOnly", "TenantAdminOnly", "", "OXXX"),
        new("EmployeeController.GetMe", "GET", "/api/employees/me", "TenantOnly", "TenantOnly", "", "OOOO"), // 20261229 결함 5
        new("EmployeeController.Get", "GET", "/api/employees/x1", "TenantOnly", "TenantAdminOnly", "", "OXXX"),
        new("EmployeeController.Create", "POST", "/api/employees", "TenantOnly", "TenantAdminOnly", "", "OXXX"),
        new("EmployeeController.Update", "PUT", "/api/employees/x1", "TenantOnly", "TenantAdminOnly", "", "OXXX"),
        new("EmployeeController.Delete", "DELETE", "/api/employees/x1", "TenantOnly", "TenantAdminOnly", "", "OXXX"),
        new("EmployeeController.ResignPrecheck", "GET", "/api/employees/x1/resign-precheck", "TenantOnly", "TenantAdminOnly", "", "OXXX"),
        new("EmployeeController.Resign", "POST", "/api/employees/x1/resign", "TenantOnly", "TenantAdminOnly", "", "OXXX"),
        new("EmployeeController.UpdateAnnualLeave", "PUT", "/api/employees/x1/annual-leave", "TenantOnly", "TenantAdminOnly", "", "OXXX"),
        new("MonthlyClosingController.GetStatus", "GET", "/api/monthly-closing", "TenantOnly", "TenantOnly", "MONTHLY_CLOSING:view", "OOXX"),
        new("MonthlyClosingController.Check", "GET", "/api/monthly-closing/check", "TenantOnly", "TenantOnly", "MONTHLY_CLOSING:view", "OOXX"),
        new("MonthlyClosingController.Close", "POST", "/api/monthly-closing/close", "TenantOnly", "TenantAdminOnly", "", "OXXX"),
        new("MonthlyClosingController.Reopen", "POST", "/api/monthly-closing/reopen", "TenantOnly", "TenantAdminOnly", "", "OXXX"),
        new("CertificateController.GetAll", "GET", "/api/certificates", "TenantOnly", "", "CERTIFICATE:view", "OOXX"),
        new("CertificateController.Get", "GET", "/api/certificates/x1", "TenantOnly", "", "CERTIFICATE:view", "OOXX"),
        new("CertificateController.Upload", "POST", "/api/certificates/upload", "TenantOnly", "", "CERTIFICATE:create", "OOXX"),
        new("CertificateController.UpdateStatus", "PUT", "/api/certificates/x1/status", "TenantOnly", "", "CERTIFICATE:update", "OOXX"),
        new("CertificateController.SetPrimary", "PUT", "/api/certificates/x1/primary", "TenantOnly", "", "CERTIFICATE:update", "OOXX"),
        new("CertificateController.Delete", "DELETE", "/api/certificates/x1", "TenantOnly", "", "CERTIFICATE:delete", "OOXX"),
        new("LeaveRequestController.GetList", "GET", "/api/leave-requests", "Login", "", "", "OOOO"),
        new("LeaveRequestController.GetCalendar", "GET", "/api/leave-requests/calendar", "Login", "", "HR:view", "OOXX"),
        new("LeaveRequestController.Create", "POST", "/api/leave-requests", "Login", "", "", "OOOO"),
        new("LeaveRequestController.Approve", "POST", "/api/leave-requests/x1/approve", "Login", "TenantAdminOnly", "", "OXXX"),
        new("LeaveRequestController.Reject", "POST", "/api/leave-requests/x1/reject", "Login", "TenantAdminOnly", "", "OXXX"),
        // 20261227 DC-753 · DF-E-048-⑵ · DF-E-044-— — BOM 14 · 상품 9 · 규격 4. {id:guid} 자리는 GUID 꼴이어야 문까지 간다.
        new("BomController.GetList", "GET", "/api/bom", "TenantOnly", "", "BOM:view", "OOXX"),
        new("BomController.Get", "GET", "/api/bom/11111111-1111-1111-1111-111111111111", "TenantOnly", "", "BOM:view", "OOXX"),
        new("BomController.GetByItem", "GET", "/api/bom/by-item/x1", "TenantOnly", "", "BOM:view", "OOXX"),
        new("BomController.GetAssembleAutoOrderCandidates", "GET", "/api/bom/11111111-1111-1111-1111-111111111111/auto-order-candidates", "TenantOnly", "", "BOM:view", "OOXX"),
        new("BomController.CheckAssemble", "POST", "/api/bom/11111111-1111-1111-1111-111111111111/check-assemble", "TenantOnly", "", "BOM:view", "OOXX"),
        new("BomController.GetAlerts", "GET", "/api/bom/alerts", "TenantOnly", "", "BOM:view", "OOXX"),
        new("BomController.Create", "POST", "/api/bom", "TenantOnly", "", "BOM:create", "OOXX"),
        new("BomController.RegisterBomAsItem", "POST", "/api/bom/11111111-1111-1111-1111-111111111111/register-item", "TenantOnly", "", "BOM:create", "OOXX"),
        new("BomController.Assemble", "POST", "/api/bom/assemble", "TenantOnly", "", "BOM:create", "OOXX"),
        new("BomController.Disassemble", "POST", "/api/bom/disassemble", "TenantOnly", "", "BOM:create", "OOXX"),
        new("BomController.Order", "POST", "/api/bom/alerts/x1/order", "TenantOnly", "", "BOM:create", "OOXX"),
        new("BomController.Update", "PUT", "/api/bom/11111111-1111-1111-1111-111111111111", "TenantOnly", "", "BOM:update", "OOXX"),
        new("BomController.Dismiss", "POST", "/api/bom/alerts/x1/dismiss", "TenantOnly", "", "BOM:update", "OOXX"),
        new("BomController.Delete", "DELETE", "/api/bom/11111111-1111-1111-1111-111111111111", "TenantOnly", "", "BOM:delete", "OOXX"),
        new("ItemController.Get", "GET", "/api/items/x1", "TenantOnly", "TenantOnly", "ITEM:view", "OOXX"),
        new("ItemController.GetSpecialPrices", "GET", "/api/items/x1/special-prices", "TenantOnly", "TenantOnly", "ITEM:view", "OOXX"),
        new("ItemController.Create", "POST", "/api/items", "TenantOnly", "", "ITEM:create", "OOXX"),
        new("ItemController.Update", "PUT", "/api/items/x1", "TenantOnly", "", "ITEM:update", "OOXX"),
        new("ItemController.UpsertSpecialPrice", "PUT", "/api/items/x1/special-prices", "TenantOnly", "", "ITEM:update", "OOXX"),
        new("ItemController.Delete", "DELETE", "/api/items/x1", "TenantOnly", "", "ITEM:delete", "OOXX"),
        new("ItemController.DeleteSpecialPrice", "DELETE", "/api/items/x1/special-prices/p1", "TenantOnly", "", "ITEM:delete", "OOXX"),
        new("ItemSpecController.Create", "POST", "/api/items/x1/specs", "TenantOnly", "", "ITEM:create", "OOXX"),
        new("ItemSpecController.Update", "PUT", "/api/items/x1/specs/s1", "TenantOnly", "", "ITEM:update", "OOXX"),
        new("ItemSpecController.Deactivate", "DELETE", "/api/items/x1/specs/s1", "TenantOnly", "", "ITEM:delete", "OOXX"),
        new("ItemController.GetList", "GET", "/api/items", "TenantOnly", "TenantOnly", "", "OOOO"),
        new("ItemController.GetGroups", "GET", "/api/items/groups", "TenantOnly", "TenantOnly", "", "OOOO"),
        new("ItemSpecController.Get", "GET", "/api/items/x1/specs", "TenantOnly", "", "", "OOOO"),
        // 20261229 결함 3 — 매입 · 발주 · 매입반품 21 · 매입 쪽 현황 5
        new("PurchaseController.GetOrders", "GET", "/api/purchase/orders", "TenantOnly", "", "PURCHASE_ORDER:view", "OOXX"),
        new("PurchaseController.CreateOrder", "POST", "/api/purchase/orders", "TenantOnly", "", "PURCHASE_ORDER:create", "OOXX"),
        new("PurchaseController.GetOrder", "GET", "/api/purchase/orders/x1", "TenantOnly", "", "PURCHASE_ORDER:view", "OOXX"),
        new("PurchaseController.UpdateOrder", "PUT", "/api/purchase/orders/x1", "TenantOnly", "", "PURCHASE_ORDER:update", "OOXX"),
        new("PurchaseController.DeleteOrder", "DELETE", "/api/purchase/orders/x1", "TenantOnly", "", "PURCHASE_ORDER:delete", "OOXX"),
        new("PurchaseController.GetPurchaseReturnReasons", "GET", "/api/purchase/returns/reasons", "TenantOnly", "", "PURCHASE:view", "OOXX"),
        new("PurchaseController.GetReturn", "GET", "/api/purchase/returns/x1", "TenantOnly", "", "PURCHASE:view", "OOXX"),
        new("PurchaseController.ConvertOrderToReceipt", "POST", "/api/purchase/orders/x1/convert-to-receipt", "TenantOnly", "", "PURCHASE:create", "OOXX"),
        new("PurchaseController.GetReceipts", "GET", "/api/purchase/receipts", "TenantOnly", "", "PURCHASE:view", "OOXX"),
        new("PurchaseController.GetReturns", "GET", "/api/purchase/returns", "TenantOnly", "", "PURCHASE:view", "OOXX"),
        new("PurchaseController.ConfirmReturn", "POST", "/api/purchase/returns/x1/confirm", "TenantOnly", "", "PURCHASE:update", "OOXX"),
        new("PurchaseController.CancelReturn", "POST", "/api/purchase/returns/x1/cancel", "TenantOnly", "", "PURCHASE:delete", "OOXX"),
        new("PurchaseController.DeleteReturn", "DELETE", "/api/purchase/returns/x1", "TenantOnly", "", "PURCHASE:delete", "OOXX"),
        new("PurchaseController.CreateReturn", "POST", "/api/purchase/returns", "TenantOnly", "", "PURCHASE:create", "OOXX"),
        new("PurchaseController.UpdateReturn", "PUT", "/api/purchase/returns/x1", "TenantOnly", "", "PURCHASE:update", "OOXX"),
        new("PurchaseController.ConvertReceiptToReturn", "POST", "/api/purchase/receipts/x1/convert-to-return", "TenantOnly", "", "PURCHASE:create", "OOXX"),
        new("PurchaseController.CreateReceipt", "POST", "/api/purchase/receipts", "TenantOnly", "", "PURCHASE:create", "OOXX"),
        new("PurchaseController.GetReceipt", "GET", "/api/purchase/receipts/x1", "TenantOnly", "", "PURCHASE:view", "OOXX"),
        new("PurchaseController.UpdateReceipt", "PUT", "/api/purchase/receipts/x1", "TenantOnly", "", "PURCHASE:update", "OOXX"),
        new("PurchaseController.DeleteReceipt", "DELETE", "/api/purchase/receipts/x1", "TenantOnly", "", "PURCHASE:delete", "OOXX"),
        new("PurchaseController.ConfirmReceipt", "POST", "/api/purchase/receipts/x1/confirm", "TenantOnly", "", "PURCHASE:update", "OOXX"),
        new("ReportController.GetPurchaseOrderReport", "GET", "/api/reports/purchase-orders", "Login", "TenantOnly", "PURCHASE_ORDER:view", "OOXX"),
        new("ReportController.GetPurchaseReport", "GET", "/api/reports/purchases", "Login", "TenantOnly", "PURCHASE:view", "OOXX"),
        new("ReportController.GetReturnReport", "GET", "/api/reports/returns", "Login", "TenantOnly", "PURCHASE:view", "OOXX"),
        new("ReportController.GetPurchaseRanking", "GET", "/api/reports/purchase-ranking", "Login", "TenantOnly", "PURCHASE:view", "OOXX"),
        new("ReportController.GetPurchaseStatistics", "GET", "/api/reports/purchase-statistics", "Login", "TenantOnly", "PURCHASE:view", "OOXX"),
    };

    private static readonly string[] FixedControllers =
    {
        nameof(CollectionController), nameof(FinanceController), nameof(BillsCardsBankController), nameof(WarehouseController),
        nameof(DepartmentController), nameof(PositionController), nameof(EmployeeController), nameof(MonthlyClosingController),
        nameof(CertificateController), nameof(LeaveRequestController),
        nameof(BomController), nameof(ItemController), nameof(ItemSpecController), // 20261227
        nameof(PurchaseController) // 20261229 결함 3
    };

    /// <summary>현황 컨트롤러에서는 매입 쪽 다섯만 이 표가 본다(판매 · 재고 쪽은 G-10 목록).</summary>
    private static readonly string[] PurchaseReports =
    {
        "ReportController.GetPurchaseOrderReport", "ReportController.GetPurchaseReport", "ReportController.GetReturnReport",
        "ReportController.GetPurchaseRanking", "ReportController.GetPurchaseStatistics"
    };

    [Fact(DisplayName = "G-1 🔴 이번에 고친 컨트롤러의 함수마다 클래스 문 · 함수 문 · 권한 표식이 기대표와 정확히 같다(표에 없는 새 함수도 빨강)")]
    public void G1_문_전수표()
    {
        var aging = nameof(PartnerController) + "." + nameof(PartnerController.GetAging);
        var actual = ApiDoor.ReadAll()
            .Where(d => d.Key == aging || PurchaseReports.Contains(d.Key, StringComparer.Ordinal) || FixedControllers.Contains(d.Key.Split('.')[0], StringComparer.Ordinal))
            .Select(d => $"{d.Key} {d.Verb} [{d.ClassDoor}] [{d.MethodDoor}] [{d.Marks}]").ToList();
        var expected = Table.Select(r => $"{r.Key} {r.Verb} [{r.ClassDoor}] [{r.MethodDoor}] [{r.Marks}]").ToList();

        // ⬛ [낡은 수 · 20261227] Assert.Equal(71, Table.Length);
        // ⬛ [낡은 수 · 20261229 결함 5 내 연차 +1] Assert.Equal(98, Table.Length);
        // ⬛ [낡은 수 · 20261229 결함 17 회계 입구 +2] Assert.Equal(99, Table.Length);
        // ⬛ [낡은 수 · 20261229 결함 3 매입 21 · 현황 5] Assert.Equal(101, Table.Length);
        Assert.Equal(127, Table.Length);
        var missing = expected.Except(actual, StringComparer.Ordinal).ToList();
        var extra = actual.Except(expected, StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0 && extra.Count == 0 && actual.Count == expected.Count,
            "문이 기대표와 다르다.\n기대표에만: " + string.Join("\n  ", missing) + "\n코드에만: " + string.Join("\n  ", extra));
    }

    // ══ G-2 · G-3 — 실제 요청 ══

    private const string Tenant = "t-door";
    private const string UserHeader = "X-Gate-User";
    private const string RoleHeader = "X-Gate-Role";
    private const string GateScheme = "gate";
    private const int DoorPassedStatus = 299;

    private static readonly string[] Who = { "owner", "full", "some", "none" };

    /// <summary>권한 한 칸만 켠 직원(G-13) — 이름이 곧 켠 칸이다. <c>only:메뉴:동작</c> · 여러 칸은 <c>+</c> 로 잇는다.</summary>
    private const string OnlyPrefix = "only:";

    /// <summary>
    /// 🔴 손으로 적은 G-13 기대표(20261227 설계 §2 · §3) — 한 칸을 켜면 열려야 하는 함수 전부. 여기 없는 것은 그 칸으로 열리면 안 된다.
    /// 문 전수표(<see cref="Table"/>)에서 뽑지 않는다.
    /// </summary>
    private static readonly Dictionary<string, string[]> OneSlot = new(StringComparer.Ordinal)
    {
        ["BOM:view"] = new[] { "BomController.GetList", "BomController.Get", "BomController.GetByItem", "BomController.GetAssembleAutoOrderCandidates", "BomController.CheckAssemble", "BomController.GetAlerts" },
        ["BOM:create"] = new[] { "BomController.Create", "BomController.RegisterBomAsItem", "BomController.Assemble", "BomController.Disassemble", "BomController.Order" },
        ["BOM:update"] = new[] { "BomController.Update", "BomController.Dismiss" },
        ["BOM:delete"] = new[] { "BomController.Delete" },
        ["ITEM:view"] = new[] { "ItemController.Get", "ItemController.GetSpecialPrices" },
        ["ITEM:create"] = new[] { "ItemController.Create", "ItemSpecController.Create" },
        ["ITEM:update"] = new[] { "ItemController.Update", "ItemController.UpsertSpecialPrice", "ItemSpecController.Update" },
        ["ITEM:delete"] = new[] { "ItemController.Delete", "ItemController.DeleteSpecialPrice", "ItemSpecController.Deactivate" },
        // 20261229 결함 3 — 확정 = 수정, 매입반품 취소 = 삭제
        ["PURCHASE_ORDER:view"] = new[] { "PurchaseController.GetOrders", "PurchaseController.GetOrder", "ReportController.GetPurchaseOrderReport" },
        ["PURCHASE_ORDER:create"] = new[] { "PurchaseController.CreateOrder" },
        ["PURCHASE_ORDER:update"] = new[] { "PurchaseController.UpdateOrder" },
        ["PURCHASE_ORDER:delete"] = new[] { "PurchaseController.DeleteOrder" },
        ["PURCHASE:view"] = new[] { "PurchaseController.GetReceipts", "PurchaseController.GetReceipt", "PurchaseController.GetReturns", "PurchaseController.GetReturn", "PurchaseController.GetPurchaseReturnReasons", "ReportController.GetPurchaseReport", "ReportController.GetReturnReport", "ReportController.GetPurchaseRanking", "ReportController.GetPurchaseStatistics" },
        ["PURCHASE:create"] = new[] { "PurchaseController.CreateReceipt", "PurchaseController.CreateReturn", "PurchaseController.ConvertOrderToReceipt", "PurchaseController.ConvertReceiptToReturn" },
        ["PURCHASE:update"] = new[] { "PurchaseController.UpdateReceipt", "PurchaseController.UpdateReturn", "PurchaseController.ConfirmReceipt", "PurchaseController.ConfirmReturn" },
        ["PURCHASE:delete"] = new[] { "PurchaseController.DeleteReceipt", "PurchaseController.DeleteReturn", "PurchaseController.CancelReturn" },
    };

    /// <summary>문(정책 · 권한 표식)을 다 지난 요청을 컨트롤러 본문 앞에서 끝낸다. 자원 거르개는 권한 거르개 다음에 돈다.</summary>
    private sealed class DoorPassed : IAsyncResourceFilter
    {
        public Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
        {
            context.Result = new StatusCodeResult(DoorPassedStatus);
            return Task.CompletedTask;
        }
    }

    private sealed class GateAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
    {
        public GateAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
            : base(options, logger, encoder)
        {
        }

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var user = Request.Headers[UserHeader].ToString();
            if (user.Length == 0) return Task.FromResult(AuthenticateResult.NoResult());
            var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim("account_type", user == "owner" ? "tenant_admin" : "tenant_user"),
                new Claim("tenant_id", Tenant),
                new Claim("user_id", user),
                new Claim(ClaimTypes.NameIdentifier, user),
                new Claim(ClaimTypes.Role, Request.Headers[RoleHeader].ToString()),   // AuthService.BuildClaims 와 같은 칸
            }, GateScheme));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, GateScheme)));
        }
    }

    /// <summary>가짜 권한 표 — 대표는 늘 참 · 전체허용은 모든 칸 · 일부허용은 「수금」 보기 · 등록 · 전체해제는 없음.</summary>
    private static Mock<IPermissionService> PermissionTable()
    {
        var p = new Mock<IPermissionService>();
        p.Setup(s => s.HasPermissionAsync(It.IsAny<string>(), Tenant, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string user, string _, string menu, string action, CancellationToken _) => user switch
            {
                "owner" or "full" => true,
                "some" => menu == "COLLECTION" && (action is "view" or "create"),
                _ when user.StartsWith(OnlyPrefix, StringComparison.Ordinal) => user[OnlyPrefix.Length..].Split('+').Contains($"{menu}:{action}", StringComparer.Ordinal),
                _ => false
            });
        // 전체허용 직원의 「직원 계정 관리」 단계 = 0 — 그 판정 자체는 PermissionService 몫(G-4). 여기서는 0 이면 문이 막는지만 본다.
        p.Setup(s => s.GetUsersLevelAsync(It.IsAny<string>(), Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync((string user, string _, CancellationToken _) => user == "owner" ? 3 : 0);
        return p;
    }

    /// <summary>Program.cs 의 역할 정책을 손으로 베낀 것. <see cref="정책_베낀_글이_원본과_같다"/> 가 원본과 견준다.</summary>
    private static readonly Dictionary<string, string[]> RolePolicies = new(StringComparer.Ordinal)
    {
        ["SalesOnly"] = new[] { "system_admin", "sales_manager", "sales_user", "TenantAdmin", "tenant_admin" },
        ["SalesManager"] = new[] { "system_admin", "sales_manager", "TenantAdmin", "tenant_admin" },
        ["PurchaseOnly"] = new[] { "system_admin", "purchase_manager", "TenantAdmin", "tenant_admin" },
    };

    private static async Task<IHost> StartHostAsync() => await new HostBuilder()
        .ConfigureWebHost(web =>
        {
            web.UseTestServer();
            web.ConfigureServices(services =>
            {
                services.AddLogging();
                services.AddRouting();
                services.AddAuthentication(GateScheme).AddScheme<AuthenticationSchemeOptions, GateAuthHandler>(GateScheme, _ => { });
                services.AddAuthorization(o =>
                {
                    foreach (var (name, roles) in RolePolicies) o.AddPolicy(name, p => p.RequireRole(roles));
                    o.AddPolicy("TenantOnly", p => p.RequireAssertion(ctx =>
                        ctx.User.HasClaim("account_type", "tenant_admin") || ctx.User.HasClaim("account_type", "tenant_user")));
                    o.AddPolicy("TenantAdminOnly", p => p.RequireAssertion(ctx => ctx.User.HasClaim("account_type", "tenant_admin")));
                });
                services.AddControllers(o => o.Filters.Add(new DoorPassed()))
                    .AddApplicationPart(typeof(CollectionController).Assembly);
                services.AddScoped<CurrentTenant>();
                services.AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<CurrentTenant>());
                services.AddSingleton(PermissionTable().Object);
            });
            web.Configure(app =>
            {
                app.UseRouting();
                app.UseAuthentication();
                app.UseAuthorization();
                app.UseMiddleware<TenantMiddleware>();
                app.UseEndpoints(e => e.MapControllers());
            });
        })
        .StartAsync();

    private static async Task<int> CallAsync(HttpClient client, string verb, string url, string user, string role)
    {
        using var req = new HttpRequestMessage(new HttpMethod(verb), url);
        req.Headers.Add(UserHeader, user);
        req.Headers.Add(RoleHeader, role);
        using var res = await client.SendAsync(req);
        return (int)res.StatusCode;
    }

    /// <summary>한 줄씩 부르고 틀린 것을 모아 한 번에 보인다. 열림 = 299(문을 다 지남) · 막힘 = 403.</summary>
    private static async Task AssertDoorsAsync(IEnumerable<(string Verb, string Url, string Who)> rows, params string[] staffRoles)
    {
        using var host = await StartHostAsync();
        using var client = host.GetTestClient();
        var wrong = new List<string>();
        foreach (var (verb, url, who) in rows)
        {
            for (var i = 0; i < Who.Length; i++)
            {
                foreach (var role in Who[i] == "owner" ? new[] { "TenantAdmin" } : staffRoles)
                {
                    var want = who[i] == 'O' ? DoorPassedStatus : 403;
                    var got = await CallAsync(client, verb, url, Who[i], role);
                    if (got != want) wrong.Add($"{verb} {url} · {Who[i]}/{role} → {got} (기대 {want})");
                }
            }
        }

        Assert.True(wrong.Count == 0, $"틀린 문 {wrong.Count}:\n" + string.Join("\n", wrong));
    }

    [Fact(DisplayName = "G-2 🔴 실제 요청 — 고친 함수 전부를 네 사람 × 역할 User · Manager · sales_user 로 부르면 권한 표대로만 열린다(어느 화면에서 만든 직원이든 같다)")]
    public Task G2_권한만_보는_문() =>
        AssertDoorsAsync(Table.Select(r => (r.Verb, r.Url, r.Who)), "User", "Manager", "sales_user");

    [Fact(DisplayName = "G-13 🔴 실제 요청 — 권한 한 칸만 켠 직원(열여섯 칸) · 켠 칸의 함수만 열린다(세부는 비공개)")]
    public async Task G13_한_칸만_켠_직원()
    {
        var doors = Table.Where(r => r.Marks.StartsWith("BOM:", StringComparison.Ordinal) || r.Marks.StartsWith("ITEM:", StringComparison.Ordinal)
                                     || r.Marks.StartsWith("PURCHASE", StringComparison.Ordinal)).ToList();
        // ⬛ [낡은 수 · 20261229 결함 3 매입 26] 24 · 24
        Assert.Equal(50, doors.Count);
        Assert.Equal(50, OneSlot.Values.Sum(v => v.Length));

        using var host = await StartHostAsync();
        using var client = host.GetTestClient();
        var wrong = new List<string>();
        foreach (var (slot, keys) in OneSlot)
        {
            foreach (var d in doors)
            {
                var want = keys.Contains(d.Key, StringComparer.Ordinal) ? DoorPassedStatus : 403;
                var got = await CallAsync(client, d.Verb, d.Url, OnlyPrefix + slot, "User");
                if (got != want) wrong.Add($"{slot} · {d.Key} → {got} (기대 {want})");
            }
        }

        Assert.True(wrong.Count == 0, $"틀린 문 {wrong.Count}:\n" + string.Join("\n", wrong));
    }

    [Fact(DisplayName = "G-2 🔴 실제 요청 — 직원 계정 관리 8곳 · 권한 설정 · 계정 만들기는 단계 0 직원에게 막힌다")]
    public Task G2_계정_권한_관리() => AssertDoorsAsync(new[]
    {
        ("GET", "/api/users", "OXXX"), ("GET", "/api/users/x1", "OXXX"), ("GET", "/api/users/seats", "OXXX"),
        ("POST", "/api/users/x1/suspend", "OXXX"), ("POST", "/api/users/x1/resume", "OXXX"),
        ("GET", "/api/users/linkable-employees", "OXXX"), ("POST", "/api/users/for-employee", "OXXX"),
        ("GET", "/api/users/seat-subscription", "OXXX"),
        ("GET", "/api/permissions", "OXXX"), ("GET", "/api/permissions/x1", "OXXX"), ("POST", "/api/permissions", "OXXX"),
        ("POST", "/api/users", "OXXX"), ("PUT", "/api/users/x1", "OXXX"), ("DELETE", "/api/users/x1", "OXXX"),
        ("POST", "/api/users/x1/reset-password", "OXXX"),
    }, "User", "sales_user");

    [Fact(DisplayName = "실제 요청 — 부가세 끝전 설정은 직원 누구나 읽고 대표만 바꾼다")]
    public Task 부가세_끝전_설정() => AssertDoorsAsync(new[]
    {
        ("GET", "/api/settings/vat-rounding", "OOOO"),
        ("PUT", "/api/settings/vat-rounding", "OXXX"),
    }, "User", "sales_user");

    [Fact(DisplayName = "G-3 🔴 실제 요청 — 역할 User 직원은 전체허용이어도 견적 등록이 403 그대로(역할 값 · 정책 명단을 넓히지 않았다)")]
    public Task G3_역할_문은_그대로() => AssertDoorsAsync(new[]
    {
        // ⬛ [낡은 기대값 · 20261229 결함 3] 매입 · 발주 등록 "OXXX" — 이제 권한표로 연다(G-2 가 본다).
        ("POST", "/api/quotations", "OXXX"),
    }, "User", "Manager");

    [Fact(DisplayName = "G-2 바닥 · 시험이 베낀 정책이 Program.cs 원본과 같다")]
    public void 정책_베낀_글이_원본과_같다()
    {
        var src = Regex.Replace(File.ReadAllText(Path.Combine(RepoRoot(), "src", "HitPan.API", "Program.cs")), @"\s+", " ");
        foreach (var (name, roles) in RolePolicies)
        {
            Assert.Contains($"options.AddPolicy(\"{name}\", policy => policy.RequireRole({string.Join(", ", roles.Select(r => $"\"{r}\""))}));", src);
        }

        Assert.Contains("options.AddPolicy(\"TenantOnly\", policy => policy.RequireAssertion(ctx => ctx.User.HasClaim(\"account_type\", \"tenant_admin\") || ctx.User.HasClaim(\"account_type\", \"tenant_user\")));", src);
        Assert.Contains("options.AddPolicy(\"TenantAdminOnly\", policy => policy.RequireAssertion(ctx => ctx.User.HasClaim(\"account_type\", \"tenant_admin\")));", src);
    }

    // ══ 달력 · 연차의 판정(DB 없이) — 값이 실제로 빠지는지는 G-7 · G-9(DB 게이트)가 본다 ══

    private static ControllerContext Ctx(string user, string? employeeId = null)
    {
        var http = new DefaultHttpContext();
        http.Items["TenantId"] = Tenant;
        http.Items["UserId"] = user;
        if (employeeId is not null)
            http.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("employee_id", employeeId) }, GateScheme));
        return new ControllerContext { HttpContext = http };
    }

    private static Mock<IPermissionService> ThrowingPermission()
    {
        var p = new Mock<IPermissionService>();
        p.Setup(s => s.HasPermissionAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("권한 표를 못 읽음(시험)"));
        return p;
    }

    [Theory(DisplayName = "G-7 앞단 🔴 달력 두 주소 — 수금 축 = 「수금」 보기 · 입금 축 = 「회계」 보기 · 판정이 던지면 둘 다 닫고 200")]
    [InlineData("owner", true, true)]
    [InlineData("some", true, false)]
    [InlineData("none", false, false)]
    [InlineData("throw", false, false)]
    public async Task 달력_축_판정(string user, bool collection, bool payment)
    {
        var db = new Mock<IDbConnection>();
        db.SetupGet(x => x.State).Returns(ConnectionState.Open);   // 조회는 실패하고 컨트롤러가 빈 값으로 이어 간다 — 여기서는 판정 칸만 본다
        var permission = user == "throw" ? ThrowingPermission() : PermissionTable();
        var sut = new UnifiedCalendarController(db.Object, NullLogger<UnifiedCalendarController>.Instance, permission.Object)
        {
            ControllerContext = Ctx(user)
        };

        foreach (var result in new[]
                 {
                     await sut.GetMonthly(2026, 12, CancellationToken.None),
                     await sut.GetDayDetail(new DateTime(2026, 12, 25), CancellationToken.None)
                 })
        {
            var ok = Assert.IsType<OkObjectResult>(result);
            var json = JsonSerializer.SerializeToElement(ok.Value);
            Assert.Equal(collection, json.GetProperty("collectionVisible").GetBoolean());
            Assert.Equal(payment, json.GetProperty("paymentVisible").GetBoolean());
        }
    }

    [Theory(DisplayName = "G-9 앞단 🔴 연차 목록 — 「인사」 보기와 토큰의 사원 번호를 서비스에 넘긴다 · 판정이 던지면 남의 것은 안 보임으로 200")]
    [InlineData("owner", null, true)]
    [InlineData("full", "e-1", true)]
    [InlineData("none", "e-1", false)]
    [InlineData("throw", "e-1", false)]
    public async Task 연차_목록_판정(string user, string? employeeId, bool canSeeAll)
    {
        var leave = new Mock<ILeaveRequestService>(MockBehavior.Strict);
        leave.Setup(s => s.GetListAsync(Tenant, null, canSeeAll, employeeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<LeaveRequestListDto>());
        var permission = user == "throw" ? ThrowingPermission() : PermissionTable();
        var sut = new LeaveRequestController(leave.Object, permission.Object, NullLogger<LeaveRequestController>.Instance)
        {
            ControllerContext = Ctx(user, employeeId)
        };

        Assert.IsType<OkObjectResult>(await sut.GetList(null, CancellationToken.None));
        leave.Verify(s => s.GetListAsync(Tenant, null, canSeeAll, employeeId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory(DisplayName = "G-11 앞단 🔴 업체 목록 둘 · 한 건 조회 — 「수금」 보기 판정을 서비스에 넘기고 200 · 판정이 던지면 잔액을 빼고 경고 기록을 남긴다")]
    [InlineData("owner", true)]
    [InlineData("some", true)]
    [InlineData("none", false)]
    [InlineData("throw", false)]
    public async Task 업체_잔액_판정(string user, bool canSeeBalance)
    {
        var svc = new Mock<IPartnerService>(MockBehavior.Strict);
        svc.Setup(s => s.GetPartnerListAsync(Tenant, canSeeBalance, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PartnerListDto> { new() });
        svc.Setup(s => s.GetPartnerListPagedAsync(Tenant, canSeeBalance, It.IsAny<PagedRequest>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PagedResult<PartnerListDto> { TotalCount = 1, Items = new List<PartnerListDto> { new() } });
        svc.Setup(s => s.GetPartnerDetailAsync("p-1", Tenant, canSeeBalance, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PartnerDetailDto());
        var permission = user == "throw" ? ThrowingPermission() : PermissionTable();
        var log = new Mock<ILogger<PartnerController>>();
        var sut = new PartnerController(svc.Object, permission.Object, log.Object) { ControllerContext = Ctx(user) };

        Assert.IsType<OkObjectResult>(await sut.GetList(null, null, CancellationToken.None));
        Assert.IsType<OkObjectResult>(await sut.GetListPaged(ct: CancellationToken.None));
        Assert.IsType<OkObjectResult>(await sut.GetDetail("p-1", CancellationToken.None));
        svc.VerifyAll();
        permission.Verify(p => p.HasPermissionAsync(user, Tenant, "COLLECTION", "view", It.IsAny<CancellationToken>()), Times.Exactly(3));
        Assert.Equal(user == "throw" ? 3 : 0, log.Invocations.Count(i =>
            i.Method.Name == nameof(ILogger.Log) && i.Arguments[0] is LogLevel.Warning));
    }

    [Fact(DisplayName = "G-11 앞단 🔴 못 보는 잔액은 응답에 칸이 없고 화면 모델에서 빈 값 · 진짜 0원은 0으로 간다 · 업데이트 전에 열어 둔 화면도 목록을 읽는다")]
    public void 못_보는_잔액과_0원은_다르다()
    {
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var hidden = JsonSerializer.Serialize(new PartnerDetailDto { PartnerId = "p", Balance = null }, web);
        var zero = JsonSerializer.Serialize(new PartnerDetailDto { PartnerId = "p", Balance = 0m }, web);

        Assert.DoesNotContain("\"balance\"", hidden, StringComparison.OrdinalIgnoreCase);
        Assert.Null(JsonSerializer.Deserialize<HitPan.Web.Models.PartnerListRow>(hidden, web)!.Balance);
        Assert.Equal(0m, JsonSerializer.Deserialize<HitPan.Web.Models.PartnerListRow>(zero, web)!.Balance);
        Assert.Equal("p", JsonSerializer.Deserialize<OldScreenRow>(hidden, web)!.PartnerId);
    }

    /// <summary>업데이트 전 화면의 모델 꼴(잔액이 빈 값을 못 받음).</summary>
    private sealed record OldScreenRow { public string PartnerId { get; init; } = ""; public decimal Balance { get; init; } }

    // ══ 규격 수정 입구(DB 없이) — 본문은 화면이 보내는 글(JSON) 그대로 넣는다. 가짜 서비스는 어떤 값이 와도 성공을 돌려준다 ══

    [Theory(DisplayName = "G-13 앞단 🔴 규격 수정 입구는 끄기를 받지 않는다 · 화면이 보내는 네 칸과 사용 칸을 뺀 글은 그대로 된다")]
    [InlineData("① 끄기", "{\"specValue\":\"10kg\",\"displayOrder\":1,\"isDefault\":true,\"isActive\":false}", false)]
    [InlineData("② 화면 네 칸", "{\"specValue\":\"10kg\",\"displayOrder\":1,\"isDefault\":true,\"isActive\":true}", true)]
    [InlineData("③ 사용 칸 없음", "{\"specValue\":\"10kg\",\"displayOrder\":1,\"isDefault\":true}", true)]
    public async Task 규격_수정_입구(string what, string body, bool accepted)
    {
        var svc = new Mock<IItemSpecService>();
        svc.Setup(s => s.UpdateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<UpdateItemSpecRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ItemSpecDto());
        svc.Setup(s => s.DeactivateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        var sut = new ItemSpecController(svc.Object, NullLogger<ItemSpecController>.Instance) { ControllerContext = Ctx("owner") };
        var request = JsonSerializer.Deserialize<UpdateItemSpecRequest>(body, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        var result = await sut.Update("i-1", "s-1", request, CancellationToken.None);

        var status = Assert.IsAssignableFrom<ObjectResult>(result).StatusCode;
        Assert.True(status == (accepted ? 200 : 400), $"{what} — 답 {status}");
        svc.Verify(s => s.UpdateAsync(Tenant, "i-1", "s-1", request, It.IsAny<CancellationToken>()), accepted ? Times.Once() : Times.Never());
        Assert.Equal(accepted ? 1 : 0, svc.Invocations.Count); // 끄기를 포함해 다른 부름이 없다
    }

    /// <remarks>「기본으로」 단추가 없는 판에서는 부르는 곳이 0이어야 하고, 단추가 있으면 하나여야 한다.</remarks>
    [Fact(DisplayName = "G-13 앞단 🔴 화면의 규격 수정은 「기본으로」 단추 하나뿐이고 늘 켜진 값을 보낸다")] // ④
    public void 규격_수정을_부르는_화면()
    {
        var src = File.ReadAllText(Path.Combine(RepoRoot(), "src", "HitPan.Web", "Components", "Common", "ItemSpecManager.razor"));
        var calls = Regex.Matches(src, @"\bPut\w*Async\s*\((?<body>.*?)\);", RegexOptions.Singleline);

        Assert.Equal(src.Contains(">기본으로<", StringComparison.Ordinal) ? 1 : 0, calls.Count);
        Assert.All(calls, c =>
        {
            Assert.Contains("/specs/{spec.SpecId}", c.Groups["body"].Value, StringComparison.Ordinal);
            Assert.Matches(@"\bisActive\s*=\s*true\b", c.Groups["body"].Value);
        });
    }

    internal static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "HitPan.API", "Program.cs"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("레포 루트를 못 찾았다");
    }
}
