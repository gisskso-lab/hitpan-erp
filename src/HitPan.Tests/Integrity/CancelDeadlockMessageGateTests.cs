using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using HitPan.API.Controllers;
using HitPan.Application.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261229 결함 32 — 취소가 다른 처리와 부딪혀 데이터베이스가 물렸을 때(교착 1213) 서버 오류가 아니라 쉬운 글이 나가는가. DB 를 쓰지 않는다.
/// </summary>
public sealed class CancelDeadlockMessageGateTests
{
    [Theory(DisplayName = "결함 32 취소 · 확정분 삭제 · 확정이 교착을 만나면 「잠시 뒤 다시 눌러 주세요」")]
    [InlineData("delivery")]
    [InlineData("delivery_delete")]
    [InlineData("sales_return")]
    [InlineData("purchase_return")]
    [InlineData("delivery_confirm")]
    [InlineData("receipt_confirm")]
    [InlineData("delivery_confirm_deep")]
    [InlineData("sales_return_create")]
    [InlineData("sales_return_update")]
    [InlineData("sales_return_confirm")]
    [InlineData("order_update")]
    public async Task Deadlock_ReturnsPlainMessage(string kind)
    {
        var deadlock = Deadlock();
        var sales = new Mock<ISalesService>();
        sales.Setup(x => x.CancelConfirmedDeliveryAsync("D", "T", null, It.IsAny<CancellationToken>())).ThrowsAsync(deadlock);
        sales.Setup(x => x.DeleteDeliveryAsync("D", "T", It.IsAny<CancellationToken>())).ThrowsAsync(deadlock);
        sales.Setup(x => x.CancelSalesReturnAsync("D", "T", null, It.IsAny<CancellationToken>())).ThrowsAsync(deadlock);
        sales.Setup(x => x.CreateSalesReturnAsync(It.IsAny<HitPan.Application.DTOs.Sales.CreateSalesReturnRequest>(), "T", It.IsAny<CancellationToken>())).ThrowsAsync(deadlock);
        sales.Setup(x => x.UpdateSalesReturnAsync("D", It.IsAny<HitPan.Application.DTOs.Sales.UpdateSalesReturnRequest>(), "T", It.IsAny<CancellationToken>())).ThrowsAsync(deadlock);
        sales.Setup(x => x.ConfirmSalesReturnAsync("D", "T", null, It.IsAny<CancellationToken>())).ThrowsAsync(deadlock);
        sales.Setup(x => x.UpdateOrderAsync("D", It.IsAny<HitPan.Application.DTOs.Sales.UpdateSalesOrderRequest>(), "T", It.IsAny<CancellationToken>())).ThrowsAsync(deadlock);
        var purchase = new Mock<IPurchaseService>();
        purchase.Setup(x => x.CancelPurchaseReturnAsync("D", "T", null, It.IsAny<CancellationToken>())).ThrowsAsync(deadlock);
        // 확정은 원장을 EF 로 적어 같은 오류가 한 겹 싸여 온다. 그 바깥에 한 겹이 더 붙기도 한다.
        Exception wrapped = new Microsoft.EntityFrameworkCore.DbUpdateException("save", deadlock);
        if (kind == "delivery_confirm_deep") wrapped = new InvalidOperationException("transient", wrapped);
        sales.Setup(x => x.ConfirmDeliveryAsync("D", It.IsAny<HitPan.Application.DTOs.Sales.ConfirmDeliveryRequest>(), It.IsAny<CancellationToken>())).ThrowsAsync(wrapped);
        purchase.Setup(x => x.ConfirmReceiptAsync("D", It.IsAny<HitPan.Application.DTOs.Purchase.ConfirmReceiptRequest>(), It.IsAny<CancellationToken>())).ThrowsAsync(wrapped);
        var context = new ControllerContext { HttpContext = new DefaultHttpContext() };
        context.HttpContext.Items["TenantId"] = "T";
        var salesApi = new SalesController(sales.Object) { ControllerContext = context };
        var purchaseApi = new PurchaseController(purchase.Object) { ControllerContext = context };

        var result = kind switch
        {
            "delivery" => await salesApi.CancelConfirmedDelivery("D", default),
            "delivery_delete" => await salesApi.DeleteDelivery("D", default),
            "sales_return" => await salesApi.CancelSalesReturn("D", default),
            "sales_return_create" => await salesApi.CreateSalesReturn(new(), default),
            "sales_return_update" => await salesApi.UpdateSalesReturn("D", new(), default),
            "sales_return_confirm" => await salesApi.ConfirmSalesReturn("D", default),
            "order_update" => await salesApi.UpdateOrder("D", new(), default),
            "delivery_confirm" or "delivery_confirm_deep" => await salesApi.ConfirmDelivery("D", new(), default),
            "receipt_confirm" => await purchaseApi.ConfirmReceipt("D", new(), default),
            _ => await purchaseApi.CancelReturn("D", default),
        };

        var body = Assert.IsType<BadRequestObjectResult>(result).Value!;
        Assert.Equal("다른 전표를 처리하는 중입니다. 잠시 뒤 다시 눌러 주세요.", body.GetType().GetProperty("message")!.GetValue(body));
    }

    private static MySqlException Deadlock()
    {
        var ctor = typeof(MySqlException).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(MySqlErrorCode), typeof(string) }, null);
        Assert.NotNull(ctor);
        var ex = (MySqlException)ctor!.Invoke(new object[] { MySqlErrorCode.LockDeadlock, "Deadlock found" });
        Assert.Equal(1213, ex.Number);
        return ex;
    }
}
