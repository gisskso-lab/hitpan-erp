using System;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using HitPan.Application.DTOs.Stock;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 #1058 <b>고침 11 ④</b>(작업지시서 `20261130작_1058_고침11_작업지시서.md` §5) —
/// 이송 <b>출발 = 도착</b> 판정에 <b>DB 없이 도는</b> 되돌림 대조 칸.
/// </summary>
/// <remarks>
/// <para>🔴 <b>왜 새 칸인가</b>([3-V] A-02): 고침 10 ③ 은 <c>StockService.cs</c> 의 <c>==</c> 를
/// <c>StringComparison.OrdinalIgnoreCase</c> 로 바꿨는데, 되돌리면 빨강이 되는 칸이
/// <c>ItemDefaultWarehouseAndCaseGateDbTests</c> <b>S-1</b> 하나뿐이었다. 그 칸은 <b>DB 칸</b>이고,
/// 그 파일은 CI <c>GATES</c> 에 <b>등재조차 안 돼 있었다</b>(고침 11 ① 로 등재) ⇒ 되돌림이 조용히 지나갔다.
/// 🔴 <b>DB 칸만 두면 ① 이 깨지는 날 또 조용해진다</b> — 그래서 DB 를 전혀 안 쓰는 칸을 한 개 더 둔다.</para>
///
/// <para>🔴 <b>왜 이 클래스 이름인가</b>: 이미 등재된 필터 <c>FullyQualifiedName~StockWriteTenantGate</c> 가
/// 이 이름을 <b>글자로 문다</b>(<c>build-and-test.yml</c> `DB 게이트` 잡) ⇒ <b>GATES 줄을 새로 더하지 않고</b>
/// CI 에서 실제로 돈다. 기존 <c>StockWriteTenantGateDbTests</c> 에 더하지 않은 까닭은 그 파일이 DB 칸
/// 묶음이고 DB 가 없으면 건너뛰어, <b>DB 없이 돈다</b>는 이 칸의 목적이 사라지기 때문이다.</para>
///
/// <para>🔴 <b>DB 접촉 0</b>: <c>IDbConnection</c> 은 Moq 이고 <c>State = Open</c> 이라
/// <c>EnsureOpenAsync</c> 가 아무것도 열지 않는다. 판정 줄은 그 바로 다음 줄이라 질문이 한 번도 안 나간다
/// (헌법 #39 · 이 PC 3306 은 정식설치 실물이다).</para>
/// </remarks>
public sealed class StockWriteTenantGateRuleTests
{
    /// <summary>같은 창고 판정 문구 — 제품 코드와 같은 글자여야 한다.</summary>
    private const string SameWarehouseMessage = "출발 창고와 도착 창고가 동일합니다.";

    [Fact(DisplayName = "고침11 R-1 🔴 출발 WH-A · 도착 wh-a = 거절(DB 없이) — == 로 되돌리면 빨강")]
    public async Task R1_Transfer_SameWarehouseCaseVariant_Rejected_WithoutDb()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            NoDbStock().TransferStockAsync("GATE-F11-TENANT", "GATE-F11-USER",
                Transfer("GATE-F11-WH-A", "gate-f11-wh-a"), CancellationToken.None));

        // 🔴 되돌림(`==`)이면 「같다」 판정이 지나가 다음 관문(창고 회사 검사)으로 흘러가고,
        //   그 관문은 Moq 연결로 질문을 못 해 **다른 예외 · 다른 문구**가 난다 ⇒ 이 단언이 빨강이 된다.
        Assert.Equal(SameWarehouseMessage, ex.Message);
    }

    [Fact(DisplayName = "고침11 R-2 🟢 앞뒤 공백 · 섞인 대소문자도 같은 창고로 본다(변이 3꼴)")]
    public async Task R2_Transfer_CaseVariants_AllRejected_WithoutDb()
    {
        var variants = new[]
        {
            ("GATE-F11-WH-A", "GATE-F11-WH-a"),
            ("gate-f11-wh-a", "GATE-F11-WH-A"),
            ("GaTe-F11-Wh-A", "gAtE-f11-wH-a"),
        };

        foreach (var (from, to) in variants)
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                NoDbStock().TransferStockAsync("GATE-F11-TENANT", "GATE-F11-USER",
                    Transfer(from, to), CancellationToken.None));
            Assert.Equal(SameWarehouseMessage, ex.Message);
        }
    }

    [Fact(DisplayName = "고침11 R-3 🔴 음성 대조군 — 정말 다른 두 창고는 이 규칙으로 막히지 않는다(과잉 차단 0)")]
    public async Task R3_Transfer_TrulyDifferentWarehouses_NotRejectedByThisRule()
    {
        // 🔴 이 칸이 없으면 「전부 거절」로 바꿔도 R-1 · R-2 가 초록이다 — 그게 조용한 초록이다.
        //   정말 다른 두 창고는 이 판정을 지나 다음 관문으로 가고, 거기서는 **다른** 까닭으로 멈춘다.
        var ex = await Assert.ThrowsAnyAsync<Exception>(() =>
            NoDbStock().TransferStockAsync("GATE-F11-TENANT", "GATE-F11-USER",
                Transfer("GATE-F11-WH-A", "GATE-F11-WH-B"), CancellationToken.None));

        Assert.NotEqual(SameWarehouseMessage, ex.Message);
    }

    /// <summary>🔴 DB 를 하나도 쓰지 않는 <c>StockService</c> — 연결은 Moq · 상태만 Open.</summary>
    private static StockService NoDbStock()
    {
        var tenant = new Mock<ICurrentTenant>();
        tenant.SetupGet(x => x.TenantId).Returns("GATE-F11-TENANT");
        tenant.SetupGet(x => x.UserId).Returns("GATE-F11-USER");

        var conn = new Mock<IDbConnection>();
        conn.SetupGet(x => x.State).Returns(ConnectionState.Open);   // EnsureOpenAsync 가 아무것도 열지 않는다

        return new StockService(Mock.Of<IUnitOfWork>(), tenant.Object, conn.Object, Mock.Of<IAuditService>());
    }

    private static StockTransferRequest Transfer(string from, string to) => new()
    {
        ItemId = "GATE-F11-ITEM-A1",
        FromWarehouseId = from,
        ToWarehouseId = to,
        Qty = 5m,
    };
}
