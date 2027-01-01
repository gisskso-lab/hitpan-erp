using System;
using System.Linq;
using System.Threading.Tasks;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261229 결함 53 — 자동 분개가 쓰는 계정은 지우거나 켜짐 → 꺼짐으로 바꿀 수 없다. 이미 꺼 둔 것은 그대로 둔다.
/// </summary>
public sealed class AutoPostedAccountProtectGateTests
{
    private static ScriptedConnection Db(string code, bool active, int used = 0) => new((sql, _) =>
        sql.Contains("SELECT account_code, is_active FROM accounts") ? new("Code,IsActive", new object?[] { code, active })
        : sql.Contains("FROM journal_lines") ? ScriptedRows.One(used)
        : null);

    private static FinanceService Service(ScriptedConnection db) => new(db, Mock.Of<IAuditService>(), Mock.Of<INotificationService>());
    private static UpdateAccountRequest Body(bool active) => new() { AccountName = "새 이름", IsActive = active, SortOrder = 1 };

    [Fact(DisplayName = "결함 53 자동 분개가 쓰는 계정 전부 — 켜진 것을 끄거나 지우면 거절하고 아무것도 안 바꿈")]
    public async Task EveryAutoPostedAccount_CannotBeTurnedOffOrDeleted()
    {
        // 결함에 적힌 넷(현금 · 보통예금 · 미지급금 · 통신비)이 목록에서 빠지면 아래 고리가 조용히 줄어든다.
        Assert.Superset(new[] { "10100", "10300", "25300", "81400" }.ToHashSet(), AutoJournalHelper.AutoPostedAccountCodes.ToHashSet());
        foreach (var code in AutoJournalHelper.AutoPostedAccountCodes)
        {
            var db = Db(code, active: true);
            var off = await Assert.ThrowsAsync<InvalidOperationException>(() => Service(db).UpdateAccountAsync("T", code, Body(active: false)));
            var delete = await Assert.ThrowsAsync<InvalidOperationException>(() => Service(db).DeleteAccountAsync("T", code));
            Assert.Contains("자동으로 장부를 적을 때 쓰는 계정", off.Message);
            Assert.Equal(off.Message, delete.Message);
            Assert.Empty(db.Writes);
        }
    }

    [Theory(DisplayName = "결함 53 되는 일 — 켜진 채 이름 바꾸기 · 이미 꺼 둔 계정을 꺼진 채 이름 바꾸기 · 다시 켜기 · 다른 계정 끄기")]
    [InlineData("84100", true, true)]
    [InlineData("84100", false, false)]
    [InlineData("84100", false, true)]
    [InlineData("99999", true, false)]
    public async Task Allowed(string code, bool now, bool next)
    {
        var db = Db(code, now);
        await Service(db).UpdateAccountAsync("T", code, Body(next));
        Assert.Equal(next, Convert.ToBoolean(Assert.Single(db.WritesTo("UPDATE accounts"))["IsActive"]));
    }

    [Fact(DisplayName = "결함 53 화면이 보낸 번호의 글자가 달라도(전각 등) 저장된 번호로 견줌")]
    public async Task ComparesStoredCode()
    {
        var db = Db("10100", active: true);   // DB 는 전각 「１０１００」과 10100 을 같은 값으로 찾는다
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service(db).UpdateAccountAsync("T", "１０１００", Body(active: false)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service(db).DeleteAccountAsync("T", "１０１００"));
        Assert.Empty(db.Writes);
    }

    [Theory(DisplayName = "결함 53 고객이 만든 계정 — 장부에 적혔으면 까닭을 알리고, 안 적혔으면 지워짐")]
    [InlineData(1)]
    [InlineData(0)]
    public async Task CustomAccount_DeleteOnlyWhenUnused(int used)
    {
        var db = Db("99999", active: true, used);
        if (used > 0)
            Assert.Contains("장부에 적힌 계정", (await Assert.ThrowsAsync<InvalidOperationException>(() => Service(db).DeleteAccountAsync("T", "99999"))).Message);
        else await Service(db).DeleteAccountAsync("T", "99999");
        Assert.Equal(used > 0 ? 0 : 1, db.WritesTo("DELETE FROM accounts").Count);
    }
}
