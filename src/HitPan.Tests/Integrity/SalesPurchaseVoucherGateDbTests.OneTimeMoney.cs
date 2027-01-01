using System;
using System.Data;
using System.Linq;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Services;
using HitPan.Contracts.Idempotency;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20270101 DF-E-228-⑷ — 수금 · 지급 등록이 같은 키로 두 번 와도 돈은 한 번만 적힌다. 받을 돈(줄 돈)은 100,000원이다.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    private const string ByDoc = "doc", ByLegacy = "legacy", ByNone = "none";

    /// <summary>수금 또는 지급 하나. <paramref name="Receipt"/> 이 참이면 수금.</summary>
    private sealed record MoneyJob(World W, bool Receipt, string Url, string Staff, string? Kind, string? Ref)
    {
        public object Body(decimal amount = 30_000m) => Receipt
            ? new CreateCollectionRequest { PartnerId = W.Partner, CollectionDate = Day, Amount = amount, CollectionMethod = "cash", RefDocType = Kind, RefDocId = Ref }
            : new CreatePaymentRequest { PartnerId = W.Partner, PaymentDate = Day, Amount = amount, PaymentMethod = "cash", PaymentType = Kind ?? "purchase", RefOrderId = Ref };

        private string Table => Receipt ? "collections" : "payments";

        /// <summary>등록 줄(지운 줄 포함) · 남은 금액 · 업체 잔액 · 월 집계 · 분개 수.</summary>
        public async Task<(long Rows, decimal Left, decimal Stored, decimal Month, long Journals)> StateAsync()
        {
            var column = Receipt ? "total_receipt" : "total_payment";
            return (await W.Db.ExecuteScalarAsync<long>($"SELECT COUNT(*) FROM {Table} WHERE tenant_id = @T", new { W.T }),
                await W.PartnerSumAsync(Receipt),
                await W.Db.ExecuteScalarAsync<decimal>($"SELECT COALESCE(SUM({column}), 0) FROM partner_balance WHERE tenant_id = @T", new { W.T }),
                await W.Db.ExecuteScalarAsync<decimal>($"SELECT COALESCE(SUM({column}), 0) FROM monthly_summary WHERE tenant_id = @T", new { W.T }),
                await W.Db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM journal_entries WHERE tenant_id = @T", new { W.T }));
        }

        /// <summary><paramref name="times"/> 번 적힌 상태.</summary>
        public static (long, decimal, decimal, decimal, long) Saved(int times, decimal amount = 30_000m)
            => (times, 100_000m - amount * times, amount * times, amount * times, times);

        public Task<string?> FirstIdAsync() => W.Db.ExecuteScalarAsync<string?>($"SELECT {(Receipt ? "collection_id" : "payment_id")} FROM {Table} WHERE tenant_id = @T LIMIT 1", new { W.T });

        public Task<long> LiveAsync() => W.Db.ExecuteScalarAsync<long>($"SELECT COUNT(*) FROM {Table} WHERE tenant_id = @T AND is_active = 1", new { W.T });
    }

    private static async Task<MoneyJob> MoneyAsync(World w, bool receipt, string target = ByDoc)
    {
        if (target == ByLegacy) await w.LegacyAsync(w.Partner, receipt ? 100_000m : -100_000m);
        var doc = target == ByLegacy ? w.Partner : await w.OwedAsync(receipt, 100_000m);
        var (kind, id) = target switch
        {
            ByLegacy => (LegacyBalanceMatching.RefType, doc),
            ByDoc => (receipt ? "sales_delivery" : "purchase", doc),
            _ => ((string?)null, (string?)null),
        };
        var staff = await w.StaffAsync(receipt ? "COLLECTION:view+create+delete" : "PAYMENT:view+create+delete");
        var money = new MoneyJob(w, receipt, receipt ? "/api/collections" : "/api/payments", staff, kind, id);
        Assert.Equal(MoneyJob.Saved(0), await money.StateAsync());
        return money;
    }

    [Theory(DisplayName = "DF-E-228-⑷ 1 · 7 · 8 같은 키로 두 번 — 한 번만 적히고 둘째 답은 「다시 준 답」(전표 · 이월잔액 · 전표 안 고름)")]
    [InlineData(true, ByDoc)]
    [InlineData(false, ByDoc)]
    [InlineData(true, ByLegacy)]
    [InlineData(false, ByLegacy)]
    [InlineData(true, ByNone)]
    [InlineData(false, ByNone)]
    public async Task Money_SameKeyTwice_SavedOnce(bool receipt, string target)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Money_SameKeyTwice_SavedOnce));
        if (w is null) return;
        var money = await MoneyAsync(w, receipt, target);
        using var host = await w.DoorHostAsync(sameKey: true);
        var key = Guid.NewGuid().ToString("N");

        Assert.Equal((201, false), await SendKeyAsync(host, money.Staff, money.Url, key, money.Body()));
        Assert.Equal(MoneyJob.Saved(1), await money.StateAsync());
        var second = await SendKeyAsync(host, money.Staff, money.Url, key, money.Body());
        Assert.Equal(MoneyJob.Saved(1), await money.StateAsync());
        Assert.Equal((201, true), second);
    }

    [Theory(DisplayName = "DF-E-228-⑷ 2 같은 키 둘이 동시에 — 한 번만 적힘")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Money_SameKeyTogether_SavedOnce(bool receipt)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Money_SameKeyTogether_SavedOnce));
        if (w is null) return;
        var money = await MoneyAsync(w, receipt);
        using var host = await w.DoorHostAsync(sameKey: true);
        var key = Guid.NewGuid().ToString("N");

        var both = await Task.WhenAll(SendKeyAsync(host, money.Staff, money.Url, key, money.Body()), SendKeyAsync(host, money.Staff, money.Url, key, money.Body()));
        Assert.Equal(MoneyJob.Saved(1), await money.StateAsync());
        Assert.Equal(new[] { (201, false), (201, true) }, both.OrderBy(x => x.Again));
    }

    [Theory(DisplayName = "DF-E-228-⑷ 3 · 4 끝난 등록의 키 기록이 안 남음 — 같은 키가 또 오면 「반영됐습니다」. 남은 금액보다 커도 거절이 아님")]
    [InlineData(true, 30_000)]
    [InlineData(false, 30_000)]
    [InlineData(true, 60_000)]
    [InlineData(false, 60_000)]
    public async Task Money_KeyNotRecorded_SavedOnce(bool receipt, int won)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Money_KeyNotRecorded_SavedOnce));
        if (w is null) return;
        var (money, amount) = (await MoneyAsync(w, receipt), (decimal)won);
        using var host = await w.DoorHostAsync(sameKey: true);
        var key = Guid.NewGuid().ToString("N");

        await w.Db.ExecuteAsync($"CREATE TRIGGER no_key_record BEFORE INSERT ON idempotency_keys FOR EACH ROW BEGIN IF NEW.tenant_id = '{w.T}' THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = '시험'; END IF; END");
        try
        {
            Assert.Equal((201, false), await SendKeyAsync(host, money.Staff, money.Url, key, money.Body(amount)));
            Assert.Equal(0L, await w.Db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM idempotency_keys WHERE tenant_id = @T", new { w.T }));

            var (status, again, text) = await SendMoneyAsync(host, money, key.ToUpperInvariant(), amount);
            Assert.Equal(MoneyJob.Saved(1, amount), await money.StateAsync());
            Assert.Equal((200, true), (status, again));
            Assert.Contains("반영됐습니다", text);
        }
        finally
        {
            await w.Db.ExecuteAsync("DROP TRIGGER no_key_record");
        }
    }

    [Theory(DisplayName = "DF-E-228-⑷ 5 키 기록을 읽지 못함 — 적지 않고 503. 읽히면 같은 키로 한 번 적힘")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Money_KeyNotReadable_NotSaved(bool receipt)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Money_KeyNotReadable_NotSaved));
        if (w is null) return;
        var money = await MoneyAsync(w, receipt);
        using var host = await w.DoorHostAsync(sameKey: true);
        var key = Guid.NewGuid().ToString("N");

        await w.Db.ExecuteAsync("RENAME TABLE idempotency_keys TO idempotency_keys_away");
        try
        {
            Assert.Equal((503, false), await SendKeyAsync(host, money.Staff, money.Url, key, money.Body()));
            Assert.Equal(MoneyJob.Saved(0), await money.StateAsync());
        }
        finally
        {
            await w.Db.ExecuteAsync("RENAME TABLE idempotency_keys_away TO idempotency_keys");
        }

        Assert.Equal((201, false), await SendKeyAsync(host, money.Staff, money.Url, key, money.Body()));
        Assert.Equal(MoneyJob.Saved(1), await money.StateAsync());
    }

    [Theory(DisplayName = "DF-E-228-⑷ 6 적는 도중 또는 확정한 직후에 DB 연결이 끊김 — 409(됐는지 모름). 같은 키로 다시 누르면 한 번만 적혀 있음")]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task Money_ConnectionLost_ThenSameKey_SavedOnce(bool receipt, bool afterCommit)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Money_ConnectionLost_ThenSameKey_SavedOnce));
        if (w is null) return;
        var money = await MoneyAsync(w, receipt);
        await w.Db.ExecuteAsync("INSERT INTO partner_balance (balance_id, tenant_id, partner_id, total_sales, total_receipt, total_purchase, total_payment, last_updated_at) VALUES (UUID(), @T, @Partner, 0, 0, 0, 0, NOW(6))", new { w.T, w.Partner });
        var cut = new CutAfterCommit(() => CutOthersAsync(w)) { On = afterCommit };
        using var host = await w.DoorHostAsync(sameKey: true, audit: cut);
        var key = Guid.NewGuid().ToString("N");

        if (afterCommit)
        {
            Assert.Equal((409, false), await SendKeyAsync(host, money.Staff, money.Url, key, money.Body()));
        }
        else
        {
            Task<(int, bool)> first;
            using (var hold = w.Db.BeginTransaction())
            {
                // 등록 줄은 이미 넣었고 업체 잔액에서 기다리는 때에 끊는다
                await w.Db.ExecuteAsync("SELECT 1 FROM partner_balance WHERE tenant_id = @T FOR UPDATE", new { w.T }, hold);
                first = SendKeyAsync(host, money.Staff, money.Url, key, money.Body());
                for (var i = 0; i < 100 && await w.Db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM information_schema.innodb_trx WHERE trx_state = 'LOCK WAIT'", transaction: hold) == 0; i++) await Task.Delay(100);
                await CutOthersAsync(w, hold);
                hold.Rollback();
            }
            Assert.Equal((409, false), await first);
        }
        Assert.Equal(MoneyJob.Saved(afterCommit ? 1 : 0), await money.StateAsync());

        cut.On = false;
        Assert.Equal((afterCommit ? 200 : 201, afterCommit), await SendKeyAsync(host, money.Staff, money.Url, key, money.Body()));
        Assert.Equal(MoneyJob.Saved(1), await money.StateAsync());
    }

    [Theory(DisplayName = "DF-E-228-⑷ 6 확정한 뒤의 기록 일에서 오류 — 된 것으로 답함")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Money_ErrorAfterCommit_SaysDone(bool receipt)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Money_ErrorAfterCommit_SaysDone));
        if (w is null) return;
        var money = await MoneyAsync(w, receipt);
        using var host = await w.DoorHostAsync(sameKey: true, audit: new CutAfterCommit(() => Task.CompletedTask) { On = true });
        var key = Guid.NewGuid().ToString("N");

        Assert.Equal((200, false), await SendKeyAsync(host, money.Staff, money.Url, key, money.Body()));
        Assert.Equal((200, true), await SendKeyAsync(host, money.Staff, money.Url, key, money.Body()));
        Assert.Equal(MoneyJob.Saved(1), await money.StateAsync());
    }

    [Theory(DisplayName = "DF-E-228-⑷ 9 등록 → 삭제 → 같은 키 — 새로 적지 않고 지운 줄 그대로(키 기록이 있든 없든)")]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task Money_Deleted_ThenSameKey_NotSaved(bool receipt, bool recordKept)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Money_Deleted_ThenSameKey_NotSaved));
        if (w is null) return;
        var money = await MoneyAsync(w, receipt);
        using var host = await w.DoorHostAsync(sameKey: true);
        var key = Guid.NewGuid().ToString("N");

        Assert.Equal((201, false), await SendKeyAsync(host, money.Staff, money.Url, key, money.Body()));
        using (var client = host.GetTestClient())
        {
            client.DefaultRequestHeaders.Add("X-Staff", money.Staff);
            using var gone = await client.DeleteAsync($"{money.Url}/{await money.FirstIdAsync()}");
            Assert.Equal(200, (int)gone.StatusCode);
        }
        if (!recordKept) await w.Db.ExecuteAsync("DELETE FROM idempotency_keys WHERE tenant_id = @T", new { w.T });
        var after = await money.StateAsync();
        Assert.Equal((1L, 100_000m, 0m, 0m), (after.Rows, after.Left, after.Stored, after.Month));

        var again = await SendKeyAsync(host, money.Staff, money.Url, key, money.Body());
        Assert.Equal(after, await money.StateAsync());
        Assert.Equal(0L, await money.LiveAsync());
        Assert.Equal((recordKept ? 201 : 200, true), again);
    }

    [Theory(DisplayName = "DF-E-228-⑷ 10 키 없이 보냄 — 400, 적지 않음")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Money_NoKey_Refused(bool receipt)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Money_NoKey_Refused));
        if (w is null) return;
        var money = await MoneyAsync(w, receipt);
        using var host = await w.DoorHostAsync(sameKey: true);

        Assert.Equal((400, false), await SendKeyAsync(host, money.Staff, money.Url, null, money.Body()));
        Assert.Equal(MoneyJob.Saved(0), await money.StateAsync());
    }

    [Theory(DisplayName = "DF-E-228-⑷ 11 키가 다르면 같은 내용도 두 번 모두 적힘")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Money_OtherKey_SavedTwice(bool receipt)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Money_OtherKey_SavedTwice));
        if (w is null) return;
        var money = await MoneyAsync(w, receipt);
        using var host = await w.DoorHostAsync(sameKey: true);

        foreach (var _ in new[] { 1, 2 })
            Assert.Equal((201, false), await SendKeyAsync(host, money.Staff, money.Url, Guid.NewGuid().ToString("N"), money.Body()));
        Assert.Equal(MoneyJob.Saved(2), await money.StateAsync());
    }

    [Theory(DisplayName = "DF-E-228-⑷ 12 마감된 달이라 거절 → 마감을 풀고 같은 키 — 한 번 적힘")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Money_Refused_ThenSameKey_Saved(bool receipt)
    {
        await using var w = await World.OpenAsync(_fx, nameof(Money_Refused_ThenSameKey_Saved));
        if (w is null) return;
        var money = await MoneyAsync(w, receipt);
        using var host = await w.DoorHostAsync(sameKey: true);
        var key = Guid.NewGuid().ToString("N");

        await w.CloseMonthAsync("202611");
        Assert.Contains("마감된 기간", (await Rejects(() => SendKeyAsync(host, money.Staff, money.Url, key, money.Body()))).Message);
        Assert.Equal(MoneyJob.Saved(0), await money.StateAsync());

        await w.Db.ExecuteAsync("UPDATE monthly_closing SET status = 'reopened' WHERE tenant_id = @T", new { w.T });
        Assert.Equal((201, false), await SendKeyAsync(host, money.Staff, money.Url, key, money.Body()));
        Assert.Equal(MoneyJob.Saved(1), await money.StateAsync());
    }

    private static async Task<(int Status, bool Again, string Text)> SendMoneyAsync(IHost host, MoneyJob money, string key, decimal amount)
    {
        using var client = host.GetTestClient();
        client.DefaultRequestHeaders.Add("X-Staff", money.Staff);
        client.DefaultRequestHeaders.Add(IdempotencyConstants.HeaderName, key);
        var body = money.Body(amount);
        using var res = await client.PostAsync(money.Url, JsonContent.Create(body, body.GetType()));
        return ((int)res.StatusCode, res.Headers.Contains(IdempotencyConstants.ReplayedHeaderName),
            System.Text.RegularExpressions.Regex.Unescape(await res.Content.ReadAsStringAsync()));
    }

    private sealed partial class World
    {
        /// <summary>확정된 명세서(또는 매입) 한 장 — 세금까지 <paramref name="gross"/> 원.</summary>
        public Task<string> OwedAsync(bool receivable, decimal gross) => RawDocAsync(receivable, Partner, gross, migrated: false);
    }
}
