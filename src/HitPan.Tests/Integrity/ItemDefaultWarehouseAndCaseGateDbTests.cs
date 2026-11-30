using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using HitPan.API.Controllers;
using HitPan.API.Services;
using HitPan.Application.DTOs.Item;
using HitPan.Application.DTOs.Sales;
using HitPan.Application.DTOs.Stock;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 #1058 <b>고침 10</b> 되돌림 대조 칸(작업지시서 `20261130작_1058_고침10_작업지시서.md` §6) —
/// <b>고침을 되돌리면 빨강이 되는 칸</b>만 모았다. 칸 없는 가드는 다음 판에 조용히 사라진다.
/// </summary>
/// <remarks>
/// 🔴 칸 6개 —
///   <b>I-1</b> 남의 회사 창고를 품목 <b>기본창고</b>로 <b>등록</b> = 거절 · <b>I-2</b> 같은 것을 <b>수정</b>으로 = 거절
///   · <b>I-3</b> 기본창고 <b>빈 값 · null</b> = 🟢 통과(과잉 차단 잡는 칸) · <b>P-1</b> 입고 묶기 열쇠가 대소문자를 뭉개나
///   · <b>S-1</b> 이송 출발 <c>WH-A</c> · 도착 <c>wh-a</c> = 거절 · <b>E-1</b> 두 자리 실패 응답에 예외 원문 0.
/// 🔴 <b>동작으로 보는 칸</b> = I-1 · I-2 · I-3 · S-1 · E-1(두 자리 모두). 실제 MariaDB 의 <b>TEMPORARY</b> 표로
///   실표를 <b>가리기만</b> 한다(<c>LIKE</c> = 칸 · 형 · 기본값 그대로 · 헌법 #39 · 실표 접촉 0).
/// 🔴 <b>글자로 보는 칸</b> = P-1 · E-1 뒷가지. 까닭 = <c>PurchaseService.ConfirmReceiptAsync</c> 는 EF
///   <c>IUnitOfWork</c> · 전체 스키마가 필요해 이 PC · 이 PR 범위에서 돌릴 하네스 선례가 <b>0</b> 이다
///   (개발명세서 「내가 안 센 것」 절에 ⚠️ 미측정으로 적었다). 글자 칸도 <b>되돌리면 빨강</b>은 된다.
/// 🔴 이 PC 개발 DB(3306)는 실물이다 — 로컬에서는 DB 칸을 돌리지 않는다(CI DB 게이트 잡이 문다).
/// </remarks>
public sealed class ItemDefaultWarehouseAndCaseGateDbTests
{
    private const string TenantA = "GATE-F10-TENANT-A";
    private const string TenantB = "GATE-F10-TENANT-B";
    private const string WhA = "GATE-F10-WH-A";
    private const string WhA2 = "GATE-F10-WH-A2";
    private const string WhB = "GATE-F10-WH-B";
    private const string MissingWh = "GATE-F10-WH-NONE";
    private const string ItemA1 = "GATE-F10-ITEM-A1";
    private const string SeedItem = "GATE-F10-ITEM-SEED";
    private const string User = "GATE-F10-USER";

    /// <summary>가드 문구 — 다른 회사 창고 · 없는 창고 · 쉬게 한 창고를 가르지 않는 한 문구.</summary>
    private static string WhMsg => WarehouseTenantGuard.NotUsableWarehouseMessage;

    private static string TestDb =>
        Environment.GetEnvironmentVariable("HITPAN_TEST_DB") ?? "hitpan_e2e";

    // ════════════════════════════════════════════════════════════════════════
    //  I-1 · I-2 · I-3 — 품목 기본창고(ItemService) · 고침 ①
    // ════════════════════════════════════════════════════════════════════════

    [Fact(DisplayName = "고침10 I-1 🔴 남의 회사 창고를 기본창고로 품목 등록 = 거절 · 쓴 행 0")]
    public async Task I1_CreateItem_OtherTenantDefaultWarehouse_Rejected()
    {
        if (Skip("I-1")) return;
        using var db = FreshDb();

        // ⬛ 덧 (고침 11 ③ · [4] V-02): 종전 이 칸은 `COUNT(*) FROM items == 1` · 주석 「씨앗 1줄만」이었다.
        //   씨앗(:353-356)은 **값 두 묶음**(ItemA1 · SeedItem)이라 돌리면 빨강이었다 — 이 칸이 DB 에서
        //   한 번도 안 돌았다는 증거다(고침 11 ① 로 CI 에 등재했다).
        //   🔴 숫자를 2 로 고치지 않는다. 재려 한 것은 「씨앗이 몇이냐」가 아니라 **「새로 쓴 행이 0」**이다
        //     ⇒ 씨앗 수에 안 매달리는 꼴로 다시 썼다(부른 앞뒤 대조 + 그 품목코드로 들어간 행 0).
        var before = Count(db, "SELECT COUNT(*) FROM items");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Items(db).CreateAsync(NewItem("F10NAMEBAD", WhB), TenantA, CancellationToken.None));

        Assert.Equal(WhMsg, ex.Message);
        Assert.Equal(before, Count(db, "SELECT COUNT(*) FROM items"));                               // 새로 쓴 행 0
        Assert.Equal(0, Count(db, "SELECT COUNT(*) FROM items WHERE item_code='F10-F10NAMEBAD'"));   // 그 품목코드로 들어간 행 0

        // 대조군 — 내 회사 활성 창고면 등록된다(거절이 표 · 씨앗 결함 탓이 아님)
        var id = await Items(db).CreateAsync(NewItem("F10NAMEOK", WhA), TenantA, CancellationToken.None);
        Assert.Equal(1, Count(db, $"SELECT COUNT(*) FROM items WHERE item_id='{id}' AND default_warehouse_id='{WhA}'"));
    }

    [Fact(DisplayName = "고침10 I-2 🔴 남의 회사 창고를 기본창고로 품목 수정 = 거절 · 값 그대로")]
    public async Task I2_UpdateItem_OtherTenantDefaultWarehouse_Rejected()
    {
        if (Skip("I-2")) return;
        using var db = FreshDb();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Items(db).UpdateAsync(SeedItem, EditItem("F10NAMESEED", WhB), TenantA, CancellationToken.None));

        Assert.Equal(WhMsg, ex.Message);
        Assert.Equal(1, Count(db, $"SELECT COUNT(*) FROM items WHERE item_id='{SeedItem}' AND default_warehouse_id IS NULL AND row_version=0"));

        // 대조군 — 내 회사 활성 창고면 수정된다
        await Items(db).UpdateAsync(SeedItem, EditItem("F10NAMESEED", WhA2), TenantA, CancellationToken.None);
        Assert.Equal(1, Count(db, $"SELECT COUNT(*) FROM items WHERE item_id='{SeedItem}' AND default_warehouse_id='{WhA2}'"));
    }

    [Fact(DisplayName = "고침10 I-3 🟢 기본창고 빈 값 · 공백 · null = 통과(과잉 차단 잡는 칸)")]
    public async Task I3_CreateItem_BlankDefaultWarehouse_Passes()
    {
        if (Skip("I-3")) return;
        using var db = FreshDb();

        var cases = new (string Name, string? Value)[]
        {
            ("F10NAMEBLANKONE", null),
            ("F10NAMEBLANKTWO", ""),
            ("F10NAMEBLANKTHREE", "   "),
        };

        foreach (var (name, value) in cases)
        {
            var id = await Items(db).CreateAsync(NewItem(name, value), TenantA, CancellationToken.None);
            Assert.Equal(1, Count(db, $"SELECT COUNT(*) FROM items WHERE item_id='{id}' AND default_warehouse_id IS NULL"));
        }

        // 수정 길도 같다 — 기본창고를 비우는 수정이 막히면 안 된다
        await Items(db).UpdateAsync(SeedItem, EditItem("F10NAMESEED", ""), TenantA, CancellationToken.None);
        Assert.Equal(1, Count(db, $"SELECT COUNT(*) FROM items WHERE item_id='{SeedItem}' AND default_warehouse_id IS NULL"));
    }

    // ════════════════════════════════════════════════════════════════════════
    //  S-1 — 이송 출발 = 도착(StockService) · 고침 ③
    // ════════════════════════════════════════════════════════════════════════

    [Fact(DisplayName = "고침10 S-1 🔴 이송 출발 WH-A · 도착 wh-a = 거절(대소문자 변이로 지나가지 않는다)")]
    public async Task S1_Transfer_SameWarehouseCaseVariant_Rejected()
    {
        if (Skip("S-1")) return;
        using var db = FreshDb();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Stock(db).TransferStockAsync(TenantA, User, Transfer(WhA, WhA.ToLowerInvariant()), CancellationToken.None));
        Assert.Equal("출발 창고와 도착 창고가 동일합니다.", ex.Message);
        Assert.Equal(0, Count(db, "SELECT COUNT(*) FROM stock_ledger"));

        // 대조군 — 정말 다른 두 창고면 이 문구가 아니다(여기서 막힌 것이 「같다」 판정임을 증명).
        //   씨앗 재고가 0 이라 그다음 관문(가용 수량)에서 다른 문구로 막힌다.
        var other = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Stock(db).TransferStockAsync(TenantA, User, Transfer(WhA, WhA2), CancellationToken.None));
        Assert.NotEqual("출발 창고와 도착 창고가 동일합니다.", other.Message);
        Assert.Equal(0, Count(db, "SELECT COUNT(*) FROM stock_ledger"));
    }

    // ════════════════════════════════════════════════════════════════════════
    //  E-1 — 200 OK 본문에 예외 원문 0 · 고침 ④
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>원문이 샜다면 응답에 반드시 보일 글자 — 표 · 칸 이름(고객에게 가서는 안 되는 말).</summary>
    private const string RawLeakToken = "delivery_no";

    [Fact(DisplayName = "고침10 E-1 ⒜ 🔴 거래명세 묶음 저장 실패 = 고정 문구 · 예외 원문 글자 0")]
    public async Task E1a_DeliveryBatch_FailureMessage_HasNoRawException()
    {
        if (Skip("E-1 ⒜")) return;
        using var db = FreshDb();

        // 저장 길 첫 질문(채번)이 깨지게 sales_deliveries 를 임시 표로 가린다 — 실표는 그대로(헌법 #39).
        //   깨진 질문의 예외 원문에는 칸 이름(delivery_no)이 실린다.
        Exec(db, "CREATE TEMPORARY TABLE sales_deliveries (dummy_col int NOT NULL) ENGINE=InnoDB");

        var results = await Batch(db).SaveBatchAsync(new List<CreateDeliveryRequest> { DeliveryReq(string.Empty) });

        Assert.Single(results);
        Assert.All(results, r =>
        {
            Assert.False(r.Success);
            Assert.Equal(DeliveryBatchService.BatchSaveFailedMessage, r.ErrorMessage);
            Assert.DoesNotContain(RawLeakToken, r.ErrorMessage ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact(DisplayName = "고침10 E-1 ⒝ 🟢 우리가 쓴 가드 안내는 그대로 간다(고정 문구가 전부를 덮지 않는다)")]
    public async Task E1b_DeliveryBatch_GuardMessageStillDelivered()
    {
        if (Skip("E-1 ⒝")) return;
        using var db = FreshDb();

        var results = await Batch(db).SaveBatchAsync(new List<CreateDeliveryRequest> { DeliveryReq(MissingWh) });

        Assert.Single(results);
        Assert.False(results[0].Success);
        Assert.Equal(WhMsg, results[0].ErrorMessage);
    }

    [Fact(DisplayName = "고침10 E-1 ⒞ 🔴 거래명세 묶음 확정 실패 사유 = 고정 문구 · 예외 원문 글자 0")]
    public async Task E1c_BulkConfirm_ReasonHasNoRawException()
    {
        const string raw = "Unknown column 'delivery_no' in 'field list'";

        var sales = new Mock<ISalesService>();
        sales.Setup(s => s.ConfirmDeliveryAsync(It.IsAny<string>(), It.IsAny<ConfirmDeliveryRequest>(), It.IsAny<CancellationToken>()))
             .ThrowsAsync(new InvalidOperationException(raw));

        var controller = new SalesController(sales.Object, NullLogger<SalesController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };
        controller.HttpContext.Items["TenantId"] = TenantA;

        var result = await controller.BulkConfirmDeliveries(
            new BulkConfirmDeliveriesRequest { DeliveryIds = new List<string> { "GATE-F10-DN-1" } },
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result);
        var body = Assert.IsAssignableFrom<object>(ok.Value);
        var failedValue = body.GetType().GetProperty("failed")?.GetValue(body);
        var failed = Assert.IsType<List<BulkConfirmFailureItem>>(failedValue);

        Assert.Single(failed);
        Assert.Equal(SalesController.BulkConfirmFailedMessage, failed[0].Reason);
        Assert.DoesNotContain(RawLeakToken, failed[0].Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact(DisplayName = "고침10 E-1 ⒟ 두 자리 소스에 ex.Message 를 응답에 싣는 줄 0(둘째 분기까지)")]
    public void E1d_NoRawExceptionMessageInResponses()
    {
        var batch = Flat(SourceText.ExecutableCode(
            TestSource.Read("src", "HitPan.API", "Services", "DeliveryBatchService.cs")));
        var sales = Flat(SourceText.ExecutableCode(
            TestSource.Read("src", "HitPan.API", "Controllers", "SalesController.cs")));

        Assert.DoesNotContain("ErrorMessage = ex.Message", batch, StringComparison.Ordinal);
        Assert.DoesNotContain("Reason = ex.Message", sales, StringComparison.Ordinal);

        // 원문을 버리지도 않는다 — 로그로 남긴다(헌법 #15).
        Assert.Contains("_logger.LogWarning(ex,", batch, StringComparison.Ordinal);
        Assert.Contains("_logger.LogWarning(ex,", sales, StringComparison.Ordinal);
    }

    // ════════════════════════════════════════════════════════════════════════
    //  P-1 — 입고 묶기 열쇠(PurchaseService) · 고침 ② · ⚠️ 글자 칸
    // ════════════════════════════════════════════════════════════════════════

    [Fact(DisplayName = "고침10 P-1 입고 묶기 열쇠가 DB 콜레이션과 같은 셈 · 저장은 원본값 · 범위는 그대로")]
    public void P1_ReceiptGroupingKeyIsCaseInsensitive()
    {
        var src = TestSource.Read("src", "HitPan.Application", "Services", "PurchaseService.cs");
        var code = Flat(SourceText.ExecutableCode(src));
        var withLiterals = SourceText.StripComments(src);

        // ⓐ 묶기 열쇠가 대소문자를 뭉갠다 — 되돌리면(비교자 없는 GroupBy) 빨강
        Assert.Contains("ItemKey = x.ItemId?.ToUpperInvariant()", code, StringComparison.Ordinal);
        Assert.Contains("WarehouseKey = x.WarehouseId?.ToUpperInvariant()", code, StringComparison.Ordinal);
        Assert.DoesNotContain("GroupBy(x => new { x.ItemId, x.WarehouseId })", code, StringComparison.Ordinal);

        // ⓑ 저장은 정규화한 글자가 아니라 묶음의 대표 원본값(저장 값 = 요청 값 보존)
        Assert.Contains("ItemId = grp.First().ItemId", code, StringComparison.Ordinal);
        Assert.Contains("WarehouseId = grp.First().WarehouseId", code, StringComparison.Ordinal);
        Assert.DoesNotContain("grp.Key.WarehouseId", code, StringComparison.Ordinal);

        // ⓒ 🔴 범위 지킴 — 가중평균 재설계는 이 고침이 손대지 않는다(덮기 그대로 · 더하기로 바꾸지 않았다)
        Assert.Contains("avg_cost = @UnitCost", withLiterals, StringComparison.Ordinal);
        Assert.DoesNotContain("avg_cost = avg_cost +", withLiterals, StringComparison.Ordinal);
    }

    // ════════════════════════════════════════════════════════════════════════
    //  E-2 · E-3 — 고침 11 ② 되돌림 대조(DB 없음 · Moq) · 사장님 지시 2026-04-26
    // ════════════════════════════════════════════════════════════════════════

    [Fact(DisplayName = "고침11 E-2 🔴 재고 부족 사유는 화면까지 간다 — 되돌리면(전면 고정 문구) 빨강")]
    public async Task E2_BulkConfirm_StockShortageReason_ReachesScreen()
    {
        // 🔴 이 칸이 고침 10 의 사고를 막는 칸이다. 화면
        //   src/HitPan.Web/Components/Sales/SalesListDialog.razor:397-401 이 Reason 에서
        //   「재고」∧「부족」을 찾아 자동발주를 묻는다(사장님 지시 2026-04-26).
        //   컨트롤러가 다시 전면 고정 문구로 돌아가면 이 칸이 빨강이 된다.
        foreach (var msg in new[] { SalesService.StockShortageMessage, SalesService.AssemblyMaterialShortageMessage })
        {
            var reason = await BulkConfirmReason(new InvalidOperationException(msg));

            Assert.Equal(msg, reason);
            Assert.NotEqual(SalesController.BulkConfirmFailedMessage, reason);
            // 화면이 찾는 두 낱말 — 하나라도 빠지면 자동발주 묻기가 안 뜬다
            Assert.Contains("재고", reason, StringComparison.Ordinal);
            Assert.Contains("부족", reason, StringComparison.Ordinal);
        }
    }

    [Fact(DisplayName = "고침11 E-3 🔴 통과목록 밖은 고정 문구 그대로 — D6(예외 원문 유출)은 닫힌 채다")]
    public async Task E3_BulkConfirm_OutsideAllowlist_StaysFixedMessage()
    {
        // 🔴 음성 대조군. 목록을 느슨하게(머리 글자 일치 따위) 만든 날 이 칸이 빨강이 된다.
        var outside = new[]
        {
            "Unknown column 'delivery_no' in 'field list'",   // DB 예외 원문(표 · 칸 이름)
            "draft 상태 전표만 확정할 수 있습니다.",             // 일부러 뺐다 — DB enum 낱말(사장님 결재 7)
            "매칭된 수주 라인을 찾을 수 없습니다.",              // 일부러 뺐다 — 개발 말(#23)
            "tenantId, sourceType, sourceId 모두 필수입니다.",  // 칸 이름 섞임
            "재고가 부족합니다",                                // 🔴 끝 점 하나 다르다 = 정확일치라 통과 안 된다
        };

        foreach (var raw in outside)
        {
            var reason = await BulkConfirmReason(new InvalidOperationException(raw));

            Assert.Equal(SalesController.BulkConfirmFailedMessage, reason);
            Assert.DoesNotContain(RawLeakToken, reason, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact(DisplayName = "고침11 E-4 🔴 통과목록은 정확일치다 · 글자 진실원은 한 자리 · 목록 수 5")]
    public void E4_AllowlistIsExactMatch_AndSingleSourceOfTruth()
    {
        // ⓐ 목록 내용 — 늘거나 줄면 이 칸이 빨강이다(모르는 글자가 조용히 들어오지 못한다)
        Assert.Equal(
            new[]
            {
                SalesService.DeliveryNotFoundMessage,
                SalesService.ZeroTotalCannotConfirmMessage,
                SalesService.OverDeliveryNotAllowedMessage,
                SalesService.StockShortageMessage,
                SalesService.AssemblyMaterialShortageMessage,
            },
            SalesController.BulkConfirmCustomerSafeMessages);

        // ⓑ 정확일치 — 머리 글자 · 부분 일치로 느슨해지면 빨강
        Assert.Equal(
            SalesController.BulkConfirmFailedMessage,
            SalesController.BulkConfirmCustomerSafeMessage(
                new InvalidOperationException(SalesService.StockShortageMessage + " 창고를 확인하세요.")));

        // ⓒ 글자가 베껴져 있지 않다 — 컨트롤러 소스엔 그 문구 리터럴이 없다(어긋날 길 0)
        // 🔴 ExecutableCode 는 문자열 **안**을 지운다 ⇒ 리터럴 단언에 쓰면 조용히 초록이다(11/30 실측).
        //   리터럴을 볼 때는 StripComments(원문 유지) · 식별자를 볼 때는 ExecutableCode 를 쓴다.
        var salesSrc = TestSource.Read("src", "HitPan.API", "Controllers", "SalesController.cs");
        var salesLit = SourceText.StripComments(salesSrc);
        var sales = SourceText.ExecutableCode(salesSrc);
        Assert.DoesNotContain("\"재고가 부족합니다.\"", salesLit, StringComparison.Ordinal);
        Assert.Contains("SalesService.StockShortageMessage", Flat(sales), StringComparison.Ordinal);
    }

    [Fact(DisplayName = "고침11 E-5 🔴 ⑥ 품명 못 찾음 안내 = 보간 없는 고정 · 통과목록에 들었다")]
    public void E5_ItemNameNotFound_IsNonInterpolated_AndAllowlisted()
    {
        // 🔴 목록 꼴을 느슨하게 만들지 않고 문구 쪽을 바꿨다는 증거(지시서 §7).
        // 🔴 리터럴은 StripComments · 식별자는 ExecutableCode(위 E-4 와 같은 까닭).
        var src = TestSource.Read("src", "HitPan.API", "Services", "DeliveryBatchService.cs");
        var lit = Flat(SourceText.StripComments(src));
        var code = Flat(SourceText.ExecutableCode(src));

        // ⓐ 보간 글자가 사라졌다 — 되돌리면 빨강
        Assert.DoesNotContain("등록된 품목을 찾을 수 없습니다: {itemName}", lit, StringComparison.Ordinal);
        Assert.Contains("throw new InvalidOperationException(ItemNameNotFoundMessage)", code, StringComparison.Ordinal);

        // ⓑ 품명을 버리지 않았다 — 로그로 남는다(#15)
        Assert.Contains("품명 {ItemName}", lit, StringComparison.Ordinal);

        // ⓒ 그 문구가 통과목록에 들어 고객에게 그대로 간다
        Assert.Contains("ItemNameNotFoundMessage,", code, StringComparison.Ordinal);
        Assert.DoesNotContain("StartsWith", code, StringComparison.Ordinal);   // 머리 글자 일치로 느슨해지면 빨강
    }

    // ════════════════════════════════════════════════════════════════════════
    //  P-2 — 🔴 알려진 구멍 · W-X-63 (고침 아님 · 재는 칸만 · 지시서 §8 ⒝)
    // ════════════════════════════════════════════════════════════════════════

    [Fact(DisplayName = "고침11 P-2 ⚠️ 알려진 구멍 W-X-63 — 매입 입고 묶기가 품목 id 대소문자를 가린다(통과 ≠ 옳다)")]
    public void P2_PurchaseReceiptGrouping_ItemIdCaseSensitive_KnownHole_WX63()
    {
        // 🔴 이 칸은 「옳다」를 재는 칸이 아니다. 🔴 구멍이 아직 열려 있다는 사실을 못박는 칸이다.
        //   [4] V-06: PurchaseService.cs `receiptItems.GroupBy(x => x.ItemId)` 는 기본 비교자(대소문자 가림)다.
        //   한 입고에 'A1' · 'a1' 두 줄이면 묶음이 2개 → stock_ledger 2행 INSERT.
        //   stock_ledger UNIQUE 열쇠 = (tenant_id, source_type, source_id, item_id, move_type) 이고
        //   item_id 콜레이션이 대소문자를 뭉개면 두 행의 열쇠가 같다 → UNIQUE 위반 → 매입 전체 롤백
        //   (#20 · 6/21 봉합 증상 재개). 등급 P1.
        //   🔴 고침은 이 작업 범위 밖이다 — PM 판정 = 별건(공정표 W-X-63). 여기서 `기대=PASS` 로 봉인하지 않는다.
        //   🔴 이 칸이 빨강이 되는 날 = 누가 구멍을 메운 날이다. 그때 W-X-63 을 닫고 이 칸을 뒤집어라.

        // ⓐ 셈 — 지금 열쇠로는 대소문자 변이 두 줄이 2 묶음이다(뭉개는 비교자면 1 이어야 한다)
        var lines = new[] { "GATE-F11-ITEM-A1", "gate-f11-item-a1" };
        Assert.Equal(2, lines.GroupBy(x => x).Count());
        Assert.Single(lines.GroupBy(x => x, StringComparer.OrdinalIgnoreCase));

        // ⓑ 자리 — 그 줄이 아직 기본 비교자다(누가 비교자를 넣으면 빨강 ⇒ W-X-63 닫기)
        var code = Flat(SourceText.ExecutableCode(
            TestSource.Read("src", "HitPan.Application", "Services", "PurchaseService.cs")));
        Assert.Contains("receiptItems.GroupBy(x => x.ItemId)", code, StringComparison.Ordinal);
    }

    /// <summary>
    /// 묶음 확정 한 건을 돌려 건별 실패 사유 글자만 꺼낸다 — 🔴 DB 없음(Moq) 이라 ① 이 깨져도 돈다.
    /// E-1 ⒞ 는 손대지 않았다(#1) — 같은 뼈대를 쓰는 새 칸만 이 거리를 쓴다.
    /// </summary>
    private static async Task<string> BulkConfirmReason(Exception thrown)
    {
        var sales = new Mock<ISalesService>();
        sales.Setup(s => s.ConfirmDeliveryAsync(It.IsAny<string>(), It.IsAny<ConfirmDeliveryRequest>(), It.IsAny<CancellationToken>()))
             .ThrowsAsync(thrown);

        var controller = new SalesController(sales.Object, NullLogger<SalesController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };
        controller.HttpContext.Items["TenantId"] = TenantA;

        var result = await controller.BulkConfirmDeliveries(
            new BulkConfirmDeliveriesRequest { DeliveryIds = new List<string> { "GATE-F11-DN-1" } },
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result);
        var body = Assert.IsAssignableFrom<object>(ok.Value);
        var failedValue = body.GetType().GetProperty("failed")?.GetValue(body);
        var failed = Assert.IsType<List<BulkConfirmFailureItem>>(failedValue);

        Assert.Single(failed);
        return failed[0].Reason;
    }

    // ════════════════════════════════════════════════════════════════════════
    //  거리 · 표 · 씨앗
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>여러 줄 소스를 한 줄로 — 줄바꿈 · 들여쓰기가 글자 대조를 깨지 않게.</summary>
    private static string Flat(string src) => Regex.Replace(src, @"\s+", " ");

    private static ItemService Items(MySqlConnection db) =>
        new(db, Mock.Of<IAuditService>(), Mock.Of<IServiceProvider>());

    private static StockService Stock(MySqlConnection db)
    {
        var tenant = new Mock<ICurrentTenant>();
        tenant.SetupGet(x => x.TenantId).Returns(TenantA);
        tenant.SetupGet(x => x.UserId).Returns(User);
        return new StockService(Mock.Of<IUnitOfWork>(), tenant.Object, db, Mock.Of<IAuditService>());
    }

    private static DeliveryBatchService Batch(MySqlConnection db)
    {
        var tenant = new Mock<ICurrentTenant>();
        tenant.SetupGet(x => x.TenantId).Returns(TenantA);
        tenant.SetupGet(x => x.UserId).Returns(User);
        return new DeliveryBatchService(db, tenant.Object, NullLogger<DeliveryBatchService>.Instance);
    }

    private static CreateItemDto NewItem(string name, string? defaultWarehouseId) => new()
    {
        ItemName = name,
        ItemCode = "F10-" + name,
        DefaultWarehouseId = defaultWarehouseId,
    };

    private static UpdateItemDto EditItem(string name, string? defaultWarehouseId) => new()
    {
        ItemName = name,
        DefaultWarehouseId = defaultWarehouseId,
        IsActive = true,
        RowVersion = 0,
    };

    private static StockTransferRequest Transfer(string from, string to) => new()
    {
        ItemId = ItemA1,
        FromWarehouseId = from,
        ToWarehouseId = to,
        Qty = 5m,
    };

    /// <summary>묶음 요청 한 건 — 품목 id 는 빈 칸(이름 찾기 길)이라 품목 가드는 건너뛴다.</summary>
    private static CreateDeliveryRequest DeliveryReq(string warehouseId) => new()
    {
        PartnerId = "GATE-F10-PARTNER",
        Items = new List<CreateDeliveryItemRequest>
        {
            new()
            {
                ItemId = string.Empty,
                ItemName = "F10LINE",
                WarehouseId = warehouseId,
                Qty = 1m,
                UnitPrice = 1000m,
                SupplyAmount = 1000m,
                VatAmount = 100m,
            },
        },
    };

    private static bool Skip(string fact)
    {
        if (ServerAvailable()) return false;
        // ⬛ 덧 (고침 11 ⑤ · [3-V] A-03): 느슨판은 선언 없는 건너뛰기를 초록으로 흘린다 ⇒ 엄격판으로.
        DbGateEnvironment.SkipOrFailStrict($"ItemDefaultWarehouseAndCaseGate {fact}");
        return true;
    }

    /// <summary>
    /// 시험 DB 의 <c>items</c> · <c>warehouses</c> · <c>item_stock</c> · <c>stock_ledger</c> 를 같은 이름
    /// <c>TEMPORARY</c> 표로 가린다(<c>LIKE</c> = 칸 · 형 · 기본값 그대로 · 실표는 가리기만 · 헌법 #39 · #13).
    /// 씨앗 = 품목 A1 · SEED(회사 A · 기본창고 비움) · 창고 WA · WA2(회사 A 활성) · WB(회사 B 활성).
    /// </summary>
    private static MySqlConnection FreshDb()
    {
        var db = new MySqlConnection(ConnString());
        db.Open();

        foreach (var t in new[] { "items", "warehouses", "item_stock", "stock_ledger" })
        {
            Assert.Equal(1, Count(db, $"SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA='{TestDb}' AND TABLE_NAME='{t}' AND TABLE_TYPE='BASE TABLE'"));
            Assert.Equal(0, Count(db, $"SELECT COUNT(*) FROM information_schema.STATISTICS WHERE TABLE_SCHEMA='{TestDb}' AND TABLE_NAME='{t}' AND INDEX_TYPE='FULLTEXT'"));
            // 같은 이름으로 바로 LIKE 하면 "Not unique table/alias" — 다른 이름으로 만든 뒤 이름을 바꾼다.
            Exec(db, $"DROP TEMPORARY TABLE IF EXISTS f10tmp_{t}");
            Exec(db, $"CREATE TEMPORARY TABLE f10tmp_{t} LIKE `{TestDb}`.`{t}`");
            Exec(db, $"ALTER TABLE f10tmp_{t} RENAME TO `{t}`");
        }

        // 가려졌는지 확인 — 임시 표는 비어 있어야 한다.
        Assert.Equal(0, Count(db, "SELECT COUNT(*) FROM stock_ledger"));
        Assert.Equal(0, Count(db, "SELECT COUNT(*) FROM item_stock"));

        Exec(db, $"""
            INSERT INTO items (item_id, tenant_id, item_code, item_name, item_type, unit, purchase_price, default_warehouse_id, row_version, is_active, is_deleted, created_at, updated_at) VALUES
              ('{ItemA1}', '{TenantA}', 'F10-A1', 'F10NAMEAONE', 'product', 'EA', 0, NULL, 0, 1, 0, NOW(6), NOW(6)),
              ('{SeedItem}', '{TenantA}', 'F10-SEED', 'F10NAMESEED', 'product', 'EA', 0, NULL, 0, 1, 0, NOW(6), NOW(6))
            """);
        Exec(db, $"""
            INSERT INTO warehouses (warehouse_id, tenant_id, wh_code, wh_name, wh_type, is_active, created_at, updated_at) VALUES
              ('{WhA}', '{TenantA}', 'F10-A', 'F10WHA', 'normal', 1, NOW(6), NOW(6)),
              ('{WhA2}', '{TenantA}', 'F10-A2', 'F10WHATWO', 'normal', 1, NOW(6), NOW(6)),
              ('{WhB}', '{TenantB}', 'F10-B', 'F10WHSECRETB', 'normal', 1, NOW(6), NOW(6))
            """);
        return db;
    }

    private static int Count(MySqlConnection db, string sql)
    {
        using var cmd = new MySqlCommand(sql, db);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private static void Exec(MySqlConnection db, string sql)
    {
        using var cmd = new MySqlCommand(sql, db);
        cmd.ExecuteNonQuery();
    }

    private static bool ServerAvailable()
    {
        if (DbGateEnvironment.IsCi) return true;   // CI 는 DB 필수 — 못 붙으면 아래에서 실패로 드러난다
        try { using var c = new MySqlConnection(ConnString()); c.Open(); return true; }
        catch (MySqlException) { return false; }
    }

    private static string ConnString()
    {
        var host = Environment.GetEnvironmentVariable("HITPAN_DB_HOST") ?? "localhost";
        var port = Environment.GetEnvironmentVariable("HITPAN_DB_PORT") ?? "3306";
        var user = Environment.GetEnvironmentVariable("HITPAN_DB_USER") ?? "hitpan";
        // 🔴 비밀번호를 코드에 적지 않는다 (기존 게이트 관례).
        var pass = Environment.GetEnvironmentVariable("HITPAN_DB_PASS") ?? "";
        // ⚠️ Pooling=false — 임시 표가 풀에 남은 연결로 새어 다른 게이트에 보이지 않게 한다.
        return new MySqlConnectionStringBuilder
        {
            Server = host, Port = uint.Parse(port), Database = TestDb, UserID = user, Password = pass,
            AllowUserVariables = true, GuidFormat = MySqlGuidFormat.None, Pooling = false, ConnectionTimeout = 5,
        }.ConnectionString;
    }
}
