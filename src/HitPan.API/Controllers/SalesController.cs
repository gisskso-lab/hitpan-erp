using HitPan.Application.DTOs.Sales;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;   // 고침 11 ② — 확정 길 고객 안내 문구 상수(SalesService)
using HitPan.Contracts.Idempotency;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HitPan.API.Controllers;

[ApiController]
[Route("api/sales")]
[Authorize(Policy = "SalesOnly")]
public class SalesController : ControllerBase
{
    private readonly ISalesService _salesService;
    private readonly ILogger<SalesController> _logger;

    public SalesController(ISalesService salesService, ILogger<SalesController> logger)
    {
        _salesService = salesService;
        _logger = logger;
    }

    /// <summary>
    /// 🔴 고침 10 ④ D6(작업지시서 20261130작_1058_고침10 §5) — 묶음 확정 실패 사유로 고객에게 보이는 고정 문구.
    /// 종전에는 예외 원문(<c>ex.Message</c>)을 200 OK 본문에 실어 전역 미들웨어(500 + 번호) 보호선 밖으로 샜다.
    /// 🔴 상태 코드 · 건별 성공 · 실패 가름은 그대로다(헌법 #20) — 바뀌는 것은 실린 글자뿐이다.
    /// </summary>
    public const string BulkConfirmFailedMessage =
        "이 건은 확정하지 못했습니다. 목록을 새로 고친 뒤 상태를 확인해 주세요.";

    /// <summary>
    /// 🔴 고침 11 ② (작업지시서 20261130작_1058_고침11 §3) — 건별 실패 사유로 <b>그대로 내보내도 되는</b> 문구 목록.
    /// <para>🔴 <b>고침 10 이 사장님 지시 기능을 죽인 자리다.</b> 화면
    /// (<c>src/HitPan.Web/Components/Sales/SalesListDialog.razor:397-401</c>)은 <c>Reason</c> 에서
    /// 「재고」∧「부족」을 찾아 <b>자동발주 묻기</b>를 띄운다(사장님 지시 2026-04-26). 고침 10 의 전면 고정 문구는
    /// 그 글자를 영구히 못 가게 만들었다 — 묶음 저장(<c>DeliveryBatchService</c>)엔 통과목록이 있고
    /// 이 컨트롤러엔 없던 <b>비대칭</b>이 원인이다. 그 꼴을 여기에도 그대로 둔다.</para>
    /// <para>🔴 <b>정확일치</b>다(머리 글자 일치 · 부분 일치 아님) — 느슨하게 만들면 DB 예외 원문이 지나가 D6 이 다시 열린다.
    /// 목록 밖 예외는 <see cref="BulkConfirmFailedMessage"/> 그대로다. 글자는 <see cref="SalesService"/> 한 자리에만 있다.</para>
    /// <para>🔴 <b>일부러 뺀 것</b>: `draft` 상태 낱말 · 「매칭된 수주 라인」(개발 말 · #23) ·
    /// 마감월 · 필수값 안내(보간 글자 · 칸 이름). 까닭은 <see cref="SalesService"/> 상수 묶음 주석에 적었다.</para>
    /// </summary>
    private static readonly string[] BulkConfirmCustomerSafeMessagesInner =
    {
        SalesService.DeliveryNotFoundMessage,
        SalesService.ZeroTotalCannotConfirmMessage,
        SalesService.OverDeliveryNotAllowedMessage,
        SalesService.StockShortageMessage,
        SalesService.AssemblyMaterialShortageMessage,
    };

    /// <summary>🔴 바깥에서는 읽기만 — 목록 값이 런타임에 바뀔 수 없다(통과목록은 배선이다).</summary>
    public static IReadOnlyList<string> BulkConfirmCustomerSafeMessages => BulkConfirmCustomerSafeMessagesInner;

    /// <summary>예외 원문을 싣지 않는다 — 우리가 쓴 안내면 그대로, 아니면 고정 문구(고침 11 ②).</summary>
    public static string BulkConfirmCustomerSafeMessage(Exception ex) =>
        Array.IndexOf(BulkConfirmCustomerSafeMessagesInner, ex.Message) >= 0 ? ex.Message : BulkConfirmFailedMessage;

    [HttpPost("orders")]
    public async Task<IActionResult> CreateOrder([FromBody] CreateSalesOrderRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var id = await _salesService.CreateOrderAsync(request, ct);
        return Created($"/api/sales/orders/{id}", new { id });
    }

    [HttpGet("orders")]
    public async Task<IActionResult> GetOrders(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] string? status,
        CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var result = await _salesService.GetOrdersAsync(tenantId, from, to, status, ct);
        return Ok(result);
    }

    [HttpGet("deliveries/{id}/auto-order-candidates")]
    public async Task<IActionResult> GetAutoOrderCandidates(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var list = await _salesService.GetAutoOrderCandidatesAsync(id, tenantId, ct);
        return Ok(list);
    }

    [HttpPost("auto-orders")]
    public async Task<IActionResult> CreateAutoOrders(
        [FromBody] List<AutoOrderCandidateDto> candidates,
        [FromQuery] bool autoReceive,
        CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var results = await _salesService.CreateAutoOrdersAsync(candidates ?? new(), tenantId, autoReceive, ct);
        return Ok(results);
    }

    [HttpGet("orders/{id}")]
    public async Task<IActionResult> GetOrder(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var detail = await _salesService.GetOrderDetailAsync(id, tenantId, ct);
        if (detail is null) return NotFound();
        return Ok(detail);
    }

    // 봉합 (2026-06-22, 11차전 수주재편집): 수주(draft) 재편집 엔드포인트.
    //   부재 시 프론트가 PUT api/sales/deliveries로 잘못 흘러 거래명세서 조회 실패
    //   → "거래명세서를 찾을 수 없습니다" 발생. CreateOrder/GetOrder 패턴 동일.
    [HttpPut("orders/{id}")]
    public async Task<IActionResult> UpdateOrder(string id, [FromBody] UpdateSalesOrderRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        try
        {
            await _salesService.UpdateOrderAsync(id, request, tenantId, ct);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            // "찾을 수 없습니다"는 404, 그 외(draft 아님·품목 0)는 400.
            if (ex.Message.Contains("찾을 수 없습니다"))
            {
                return NotFound(new { message = ex.Message });
            }
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpDelete("orders/{id}")]
    public async Task<IActionResult> DeleteOrder(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        try
        {
            await _salesService.DeleteSalesOrderAsync(id, tenantId, ct);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("orders/{id}/convert-to-delivery")]
    public async Task<IActionResult> ConvertOrderToDelivery(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var (deliveryId, documentNumber) = await _salesService.ConvertOrderToDeliveryAsync(id, tenantId, ct);
        return Ok(new { deliveryId, documentNumber });
    }

    // 🔴 20260827작9 W4 — 확정(confirm)에는 있고 생성에는 없던 멱등 키를 대칭으로 붙인다.
    //   생성이 두 번 타면 거래명세서만 두 장 나는 게 아니라, 수주 없이 들어온 경우
    //   **수주서까지 두 장** 생긴다. 사장님: "사슬동작중 중복생성 절대금지".
    //   서비스 계층 가드(SalesService W4)와 2중이다 — 헤더가 없는 호출도 있기 때문에
    //   미들웨어 하나만으로는 막히지 않는다.
    [HttpPost("deliveries")]
    [IdempotencyKey]
    public async Task<IActionResult> CreateDelivery([FromBody] CreateDeliveryRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        // 20260825작5: autoCreatedOrderNo 는 수주 없이 들어와 수주서를 자동 생성했을 때만 채워진다.
        // 화면이 진짜 수주번호를 알아야 브레드크럼에 지어낸 번호 대신 실물을 띄울 수 있다.
        var (id, documentNumber, autoCreatedOrderNo) = await _salesService.CreateDeliveryAsync(request, ct);
        return Created($"/api/sales/deliveries/{id}", new { id, documentNumber, autoCreatedOrderNo });
    }

    // ⚠️ 20260828작14 W7 실측 기록 — 이 엔드포인트에는 개별 권한 검사가 없다.
    //   클래스 정책 SalesOnly 는 *판매 모듈에 들어올 수 있나* 를 가르는 부서 칸막이지
    //   *확정할 수 있나* 를 가르지 않는다(8/21 실측 결론 그대로 살아 있음).
    //   삭제·취소에는 [Authorize(Policy="SalesManager")] 가 있는데 확정에는 없다 — 비대칭이다.
    //
    //   🔴 이번 작업 범위(작14)는 「확정된 건을 되돌릴 때의 2단 통제」이지 「확정 권한」이 아니다.
    //      사장님 오더에 없는 것을 여기서 조용히 바꾸면 월권이다(#33).
    //      ⇒ 고치지 않고 **적어 둔다**. 착수하려면 별도 결재가 필요하다.
    [HttpPost("deliveries/{id}/confirm")]
    [IdempotencyKey]
    public async Task<IActionResult> ConfirmDelivery(string id, [FromBody] ConfirmDeliveryRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        await _salesService.ConfirmDeliveryAsync(id, request, ct);
        return Ok(new { id, status = "confirmed" });
    }

    /// <summary>거래명세서 일괄 확정 — 프론트 SalesListDialog "계산서 발행" 버튼의 백엔드 엔드포인트.</summary>
    /// 성공/실패를 건별로 분리 반환해 UI가 정직하게 집계한다 (헌법 #20).
    [HttpPost("deliveries/bulk-confirm")]
    public async Task<IActionResult> BulkConfirmDeliveries([FromBody] BulkConfirmDeliveriesRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var success = new List<string>();
        var failed = new List<BulkConfirmFailureItem>();
        var ids = request?.DeliveryIds ?? new List<string>();

        foreach (var id in ids)
        {
            try
            {
                await _salesService.ConfirmDeliveryAsync(id, new ConfirmDeliveryRequest(), ct);
                success.Add(id);
            }
            catch (Exception ex)
            {
                // 🔴 고침 10 ④ D6 — 예외 원문은 응답에 싣지 않고 로그로만 남긴다(헌법 #15 · 빈 catch 0).
                //   🔴 창고 id · 회사 id 는 로그에 싣지 않는다 · 건별 실패 목록 꼴 · 200 OK 는 그대로(헌법 #20).
                _logger.LogWarning(ex, "[SalesController.BulkConfirmDeliveries] 건별 확정 실패 · 명세서 {DeliveryId}", id);
                // 🔴 고침 11 ② — 우리가 쓴 안내는 그대로 가고(사장님 지시 2026-04-26 자동발주 묻기),
                //   그 밖의 예외만 고정 문구로 바뀐다. D6(예외 원문 유출)은 닫힌 채다.
                failed.Add(new BulkConfirmFailureItem { Id = id, Reason = BulkConfirmCustomerSafeMessage(ex) });
            }
        }

        return Ok(new { success, failed });
    }

    [HttpGet("deliveries")]
    public async Task<IActionResult> GetDeliveries(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] string? partner,
        [FromQuery] string? status,
        CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var result = await _salesService.GetDeliveriesAsync(tenantId, from, to, partner, status, ct);
        return Ok(result);
    }

    [HttpGet("deliveries/{id}")]
    public async Task<IActionResult> GetDelivery(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        var result = await _salesService.GetDeliveryAsync(id, tenantId, ct);
        if (result is null)
        {
            return NotFound();
        }

        return Ok(result);
    }

    [HttpPut("deliveries/{id}")]
    [Authorize(Policy = "SalesManager")]
    public async Task<IActionResult> UpdateDelivery(string id, [FromBody] UpdateDeliveryDto dto, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        var userId = User.FindFirst("employee_id")?.Value;
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        await _salesService.UpdateDeliveryAsync(id, dto, tenantId, userId ?? string.Empty, ct);
        return Ok();
    }

    [HttpDelete("deliveries/{id}")]
    [Authorize(Policy = "SalesManager")]
    public async Task<IActionResult> DeleteDelivery(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }

        await _salesService.DeleteDeliveryAsync(id, tenantId, ct);
        return Ok();
    }

    /// <summary>
    /// 확정된 거래명세서 취소 — Reverse 원장 발행으로 재고·잔액·수금 전체 복귀.
    /// draft는 DELETE 엔드포인트 사용.
    /// </summary>
    [HttpPost("deliveries/{id}/cancel")]
    [Authorize(Policy = "SalesManager")]
    public async Task<IActionResult> CancelConfirmedDelivery(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId))
        {
            return Forbid();
        }
        var employeeId = HttpContext.Items["EmployeeId"]?.ToString();
        try
        {
            await _salesService.CancelConfirmedDeliveryAsync(id, tenantId, employeeId, ct);
            return Ok();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // ─────────────────────────────────────────────────────────────────────
    // 매출반품 — 13차 후순위 봉합(2026-06-22, A 매입반품 대칭 풀스택).
    // 매입반품(PurchaseController returns/*) 엔드포인트의 거울. status 필터 GET 포함.
    // ─────────────────────────────────────────────────────────────────────

    [HttpGet("returns")]
    public async Task<IActionResult> GetSalesReturns(
        [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? status, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        var list = await _salesService.GetSalesReturnsAsync(tenantId, from, to, status, ct);
        return Ok(list);
    }


    /// <summary>
    /// 지금까지 쓰인 매출반품 사유 목록을 조회한다 — 자율 입력값의 재사용 (20260825작6).
    /// </summary>
    [HttpGet("returns/reasons")]
    public async Task<IActionResult> GetSalesReturnReasons(CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();

        var reasons = await _salesService.GetSalesReturnReasonsAsync(tenantId, ct);
        return Ok(reasons);
    }
    [HttpGet("returns/{id}")]
    public async Task<IActionResult> GetSalesReturnDetail(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        try
        {
            var detail = await _salesService.GetSalesReturnDetailAsync(id, tenantId, ct);
            return detail is null ? NotFound() : Ok(detail);
        }
        // 🔴 20260825작12 — 여기엔 try/catch 자체가 없었다.
        //   작10 이 confirm·cancel 두 액션에만 이 catch 를 달았는데,
        //   사용자는 확정을 누르기 **전에** 이 상세조회를 먼저 지나간다.
        //   마이그 안 들어간 DB 에서 문서를 **여는 순간** 1054 → 미들웨어 마지막
        //   catch(Exception) → **500**. 사장님이 받으신 그 모양이다.
        catch (MySqlConnector.MySqlException ex) when (ex.Number is 1054 or 1146)
        {
            return BadRequest(new
            {
                message = "업데이트가 아직 다 적용되지 않아 반품 내용을 불러올 수 없습니다. "
                        + "히트판을 껐다 켜 주시고, 그래도 같으면 관리자에게 알려주세요."
            });
        }
    }

    [HttpPost("returns")]
    [Authorize(Policy = "SalesManager")]
    public async Task<IActionResult> CreateSalesReturn([FromBody] CreateSalesReturnRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        try
        {
            var (returnId, returnNo) = await _salesService.CreateSalesReturnAsync(request, tenantId, ct);
            return Ok(new { returnId, returnNo });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        // 20260825작12 — 저장 경로도 확정·취소와 같은 안내를 준다(작10 이 여기까지 안 왔다).
        catch (MySqlConnector.MySqlException ex) when (ex.Number is 1054 or 1146)
        {
            return BadRequest(new
            {
                message = "업데이트가 아직 다 적용되지 않아 반품을 저장할 수 없습니다. "
                        + "히트판을 껐다 켜 주시고, 그래도 같으면 관리자에게 알려주세요."
            });
        }
    }

    [HttpPut("returns/{id}")]
    [Authorize(Policy = "SalesManager")]
    public async Task<IActionResult> UpdateSalesReturn(string id, [FromBody] UpdateSalesReturnRequest request, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        try
        {
            await _salesService.UpdateSalesReturnAsync(id, request, tenantId, ct);
            return Ok();
        }
        // 20260825작12 — 생성과 대칭. 한쪽만 달면 "새로 만들면 되는데 고치면 500" 이 된다.
        catch (MySqlConnector.MySqlException ex) when (ex.Number is 1054 or 1146)
        {
            return BadRequest(new
            {
                message = "업데이트가 아직 다 적용되지 않아 반품을 저장할 수 없습니다. "
                        + "히트판을 껐다 켜 주시고, 그래도 같으면 관리자에게 알려주세요."
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("returns/{id}/confirm")]
    [Authorize(Policy = "SalesManager")]
    public async Task<IActionResult> ConfirmSalesReturn(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        var employeeId = HttpContext.Items["EmployeeId"]?.ToString();
        try
        {
            await _salesService.ConfirmSalesReturnAsync(id, tenantId, employeeId, ct);
            return Ok();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        // 20260825작10 — 사장님 실측: 확정이 {"error":"서버 오류가 발생했습니다"} 500 으로 죽었다.
        //   실제 원인은 "Unknown column 'is_loss'"(마이그 미적용)였는데, 화면에는 아무 단서도 없었다.
        //   🔴 원인을 알 수 없는 것이 진짜 결함이다 — 오늘 하루를 여기에 썼다.
        //   스키마 부재(1054/1146)만 골라 "무엇이 문제인지" 를 돌려준다.
        //   ⚠️ 고객 화면이라 개발용어는 쓰지 않는다(컬럼명·SQL 노출 금지).
        catch (MySqlConnector.MySqlException ex) when (ex.Number is 1054 or 1146)
        {
            return BadRequest(new
            {
                message = "업데이트가 아직 다 적용되지 않아 반품확정을 할 수 없습니다. "
                        + "히트판을 껐다 켜 주시고, 그래도 같으면 관리자에게 알려주세요."
            });
        }
        // 🔴 20260825작13 — 사장님 실측 반려(1.3.15): 확정이 여전히 500 이었다.
        //   원장(stock_ledger·journal_entries)의 UNIQUE 제약 위반 = MySQL 1062.
        //   레포 전체에서 1062 를 잡는 곳이 **한 군데도 없어**(grep 0건) 500 으로 샜다.
        //   서비스 진입 가드가 1차로 막지만, 동시 클릭 등 경쟁 상황에서 여기까지 올 수 있다.
        //   ⇒ 안전망을 둔다. 이미 반영된 것이므로 사용자에겐 실패가 아니라 **상태 안내**다.
        catch (MySqlConnector.MySqlException ex) when (ex.Number == 1062)
        {
            return BadRequest(new
            {
                message = "이 반품은 이미 재고에 반영되어 있습니다. "
                        + "목록을 새로고침해 상태를 확인해주세요."
            });
        }
    }

    // 매출반품 취소 — confirmed → canceled (15차 적대검증 15-P1 봉합). confirm 대칭.
    [HttpPost("returns/{id}/cancel")]
    [Authorize(Policy = "SalesManager")]
    public async Task<IActionResult> CancelSalesReturn(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        var employeeId = HttpContext.Items["EmployeeId"]?.ToString();
        try
        {
            await _salesService.CancelSalesReturnAsync(id, tenantId, employeeId, ct);
            return Ok();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        // 20260825작10: 확정과 대칭 — 한쪽만 고치면 되돌릴 때 또 "서버 오류"만 뜬다.
        catch (MySqlConnector.MySqlException ex) when (ex.Number is 1054 or 1146)
        {
            return BadRequest(new
            {
                message = "업데이트가 아직 다 적용되지 않아 반품취소를 할 수 없습니다. "
                        + "히트판을 껐다 켜 주시고, 그래도 같으면 관리자에게 알려주세요."
            });
        }
        // 20260825작13: 확정과 대칭 — 취소도 원장을 쓰므로 1062 가 날 수 있다.
        catch (MySqlConnector.MySqlException ex) when (ex.Number == 1062)
        {
            return BadRequest(new
            {
                message = "이 반품은 이미 처리되어 있습니다. 목록을 새로고침해 상태를 확인해주세요."
            });
        }
    }

    [HttpDelete("returns/{id}")]
    [Authorize(Policy = "SalesManager")]
    public async Task<IActionResult> DeleteSalesReturn(string id, CancellationToken ct)
    {
        var tenantId = HttpContext.Items["TenantId"]?.ToString();
        if (string.IsNullOrEmpty(tenantId)) return Forbid();
        try
        {
            await _salesService.DeleteSalesReturnAsync(id, tenantId, ct);
            return Ok();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}

public sealed class BulkConfirmDeliveriesRequest
{
    public List<string> DeliveryIds { get; set; } = new();
}

public sealed class BulkConfirmFailureItem
{
    public string Id { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
}
