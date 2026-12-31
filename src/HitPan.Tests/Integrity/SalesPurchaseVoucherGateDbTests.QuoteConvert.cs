using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Dapper;
using HitPan.Application.DTOs.Sales;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>판정 21 ㉮ — 견적의 새 저장 · 고쳐 저장 · 전환은 저마다 한 거래다. 겹쳐도 수주는 한 장이고, 도중에 막히면 아무것도 남지 않는다.</summary>
public sealed partial class SalesPurchaseVoucherGateDbTests
{
    [Fact(DisplayName = "견적 전환이 겹침 — 수주는 한 장, 늦은 쪽은 이미 전환됐다고 거절")]
    public async Task QuoteConvert_Twice_OneOrder()
    {
        await using var w = await World.OpenAsync(_fx, nameof(QuoteConvert_Twice_OneOrder));
        if (w is null) return;
        var quote = await w.QuoteAsync(w.Partner, await w.ItemAsync(), 5m, null);
        var (one, two) = (await w.WithQuotesAsync(q => q.ConvertToSalesOrderAsync(w.T, quote)), await w.WithQuotesAsync(q => q.ConvertToSalesOrderAsync(w.T, quote)));

        var (first, second) = await w.OverlapAsync(("SELECT quote_id FROM quotations WHERE quote_id = @quote FOR UPDATE", new { quote }), one, two);

        Assert.Equal((1L, 1L, 500m, 500m), await w.QuoteOrdersAsync(quote));
        Assert.Null(first);
        Assert.Contains("이미 수주로 전환된", Assert.IsType<InvalidOperationException>(second).Message);
    }

    [Fact(DisplayName = "견적 전환이 둘째 줄에서 막힘 — 수주 0장, 견적은 전환 전 그대로. 막은 것이 풀리면 다시 넘어감")]
    public async Task QuoteConvert_FailsMidway_NothingLeft()
    {
        await using var w = await World.OpenAsync(_fx, nameof(QuoteConvert_FailsMidway_NothingLeft));
        if (w is null) return;
        var (item, bad) = (await w.ItemAsync(), await w.ItemAsync());
        var body = World.QuoteBody(w.Partner, item, 5m, "draft");
        body.Items.Add(new() { ItemId = bad, Qty = 2m, UnitPrice = 100m, Amount = 200m, VatAmount = 20m });
        var quote = await w.QuoteAsync(w.Partner, item, 5m, null);
        await w.Quotes.UpdateAsync(w.T, quote, body);
        var before = await w.QuoteRowAsync(quote);

        await w.WithTriggerAsync($"BEFORE INSERT ON sales_order_items FOR EACH ROW IF NEW.item_id = '{bad}' THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'stop'; END IF", async () =>
        {
            var error = await Record.ExceptionAsync(() => w.Quotes.ConvertToSalesOrderAsync(w.T, quote));
            Assert.Contains("stop", Assert.IsType<MySqlConnector.MySqlException>(error).Message);
            Assert.Equal((0L, 0L, 0m, 0m), await w.QuoteOrdersAsync(quote));
            Assert.Equal(before, await w.QuoteRowAsync(quote));
        });

        await w.Quotes.ConvertToSalesOrderAsync(w.T, quote);
        Assert.Equal((1L, 2L, 700m, 700m), await w.QuoteOrdersAsync(quote));
    }

    [Fact(DisplayName = "견적을 고쳐 저장하는 도중에 전환 — 수주 합계와 줄 합이 같음(고친 뒤의 견적)")]
    public async Task QuoteConvert_DuringSave_HeaderMatchesLines()
    {
        await using var w = await World.OpenAsync(_fx, nameof(QuoteConvert_DuringSave_HeaderMatchesLines));
        if (w is null) return;
        var item = await w.ItemAsync();
        var quote = await w.QuoteAsync(w.Partner, item, 5m, null);
        var save = await w.WithQuotesAsync(q => q.UpdateAsync(w.T, quote, World.QuoteBody(w.Partner, item, 8m, "draft")));
        var convert = await w.WithQuotesAsync(q => q.ConvertToSalesOrderAsync(w.T, quote));

        var (first, second) = await w.OverlapLooseAsync(("SELECT id FROM quotation_items WHERE quote_id = @quote FOR UPDATE", new { quote }), save, convert);

        Assert.Equal((1L, 1L, 800m, 800m), await w.QuoteOrdersAsync(quote));
        Assert.Null(first);
        Assert.Null(second);
    }

    [Fact(DisplayName = "견적 전환의 수주번호가 다른 전표와 겹침 — 다시 누르라는 글, 수주 0장")]
    public async Task QuoteConvert_SameNumber_AsksAgain()
    {
        await using var w = await World.OpenAsync(_fx, nameof(QuoteConvert_SameNumber_AsksAgain));
        if (w is null) return;
        var quote = await w.QuoteAsync(w.Partner, await w.ItemAsync(), 5m, null);

        await w.WithTriggerAsync($"BEFORE INSERT ON sales_orders FOR EACH ROW IF NEW.tenant_id = '{w.T}' THEN SIGNAL SQLSTATE '23000' SET MYSQL_ERRNO = 1062, MESSAGE_TEXT = 'Duplicate entry'; END IF", async () =>
        {
            var error = await Record.ExceptionAsync(() => w.Quotes.ConvertToSalesOrderAsync(w.T, quote));
            Assert.Equal("같은 순간에 다른 전표가 저장됐습니다. 다시 눌러 주세요.", Assert.IsType<InvalidOperationException>(error).Message);
        });
        Assert.Equal((0L, 0L, 0m, 0m), await w.QuoteOrdersAsync(quote));
    }

    [Fact(DisplayName = "견적 새 저장이 둘째 줄에서 막힘 — 견적 0장, 줄 0개")]
    public async Task QuoteCreate_FailsMidway_NothingLeft()
    {
        await using var w = await World.OpenAsync(_fx, nameof(QuoteCreate_FailsMidway_NothingLeft));
        if (w is null) return;
        var (item, bad) = (await w.ItemAsync(), await w.ItemAsync());

        await w.WithTriggerAsync($"BEFORE INSERT ON quotation_items FOR EACH ROW IF NEW.item_id = '{bad}' THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'stop'; END IF", async () =>
        {
            var error = await Record.ExceptionAsync(() => w.Quotes.CreateAsync(w.T, new CreateQuotationRequest { PartnerId = w.Partner, QuoteDate = Day, Items = [Line(item), Line(bad)] }));
            Assert.Contains("stop", Assert.IsType<MySqlConnector.MySqlException>(error).Message);
        });

        Assert.Equal((0L, 0L), await w.Db.QuerySingleAsync<(long, long)>(
            "SELECT (SELECT COUNT(*) FROM quotations WHERE tenant_id = @T), (SELECT COUNT(*) FROM quotation_items WHERE item_id IN (@item, @bad))", new { w.T, item, bad }));

        static QuotationItemDto Line(string id) => new() { ItemId = id, Qty = 1m, UnitPrice = 100m, Amount = 100m, VatAmount = 10m };
    }

    [Fact(DisplayName = "견적을 넘기는 도중에 삭제 — 수주 한 장과 견적이 남고 삭제는 거절")]
    public async Task QuoteDelete_DuringConvert_Rejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(QuoteDelete_DuringConvert_Rejected));
        if (w is null) return;
        var quote = await w.QuoteAsync(w.Partner, await w.ItemAsync(), 5m, null);
        var (convert, delete) = (await w.WithQuotesAsync(q => q.ConvertToSalesOrderAsync(w.T, quote)), await w.WithQuotesAsync(q => q.DeleteAsync(w.T, quote)));

        // 수주 머리는 업체 줄을 확인하고 들어간다. 업체를 쥐면 전환이 견적을 읽은 뒤에 멈춘다.
        var (first, second) = await w.OverlapLooseAsync(("SELECT partner_id FROM partners WHERE partner_id = @Partner FOR UPDATE", new { w.Partner }), convert, delete);

        Assert.Equal((1L, 1L, 500m, 500m), await w.QuoteOrdersAsync(quote));
        Assert.Equal(("converted", false), await w.Db.QuerySingleAsync<(string, bool)>("SELECT status, is_deleted FROM quotations WHERE quote_id = @quote", new { quote }));
        Assert.Null(first);
        Assert.Equal("수주로 전환된 견적서는 삭제할 수 없습니다.", Assert.IsType<InvalidOperationException>(second).Message);
    }

    [Fact(DisplayName = "견적을 넘기는 도중에 업체를 바꿔 저장 — 저장은 거절되고 견적과 수주의 업체가 같음")]
    public async Task QuotePartnerChange_DuringConvert_Rejected()
    {
        await using var w = await World.OpenAsync(_fx, nameof(QuotePartnerChange_DuringConvert_Rejected));
        if (w is null) return;
        var (item, b) = (await w.ItemAsync(), await w.NamedPartnerAsync("나업체"));
        var quote = await w.QuoteAsync(w.Partner, item, 5m, null);
        var convert = await w.WithQuotesAsync(q => q.ConvertToSalesOrderAsync(w.T, quote));
        var save = await w.WithQuotesAsync(q => q.UpdateAsync(w.T, quote, World.QuoteBody(b, item, 8m, "draft")));

        var (first, second) = await w.OverlapLooseAsync(("SELECT partner_id FROM partners WHERE partner_id = @Partner FOR UPDATE", new { w.Partner }), convert, save);

        Assert.Equal((w.Partner, w.Partner, 500m, 500m), await w.Db.QuerySingleAsync<(string, string, decimal, decimal)>("""
            SELECT q.partner_id, o.partner_id, q.total_amount, (SELECT SUM(amount) FROM quotation_items i WHERE i.quote_id = q.quote_id)
              FROM quotations q JOIN sales_orders o ON o.quotation_id = q.quote_id AND o.tenant_id = q.tenant_id WHERE q.quote_id = @quote
            """, new { quote }));
        Assert.Null(first);
        Assert.Contains("이미 수주로 넘긴 견적서라 업체를 바꿀 수 없습니다", Assert.IsType<InvalidOperationException>(second).Message);
    }

    [Theory(DisplayName = "견적의 네 문이 서로 기다리다 풀려남 — 500이 아니라 잠시 뒤 다시 누르라는 글")]
    [InlineData("POST", "", "BEFORE INSERT ON quotations")]
    [InlineData("PUT", "/{0}", "BEFORE UPDATE ON quotations")]
    [InlineData("DELETE", "/{0}", "BEFORE UPDATE ON quotations")]
    [InlineData("POST", "/{0}/convert", "BEFORE INSERT ON sales_orders")]
    public async Task QuoteDoors_Deadlock_SaysRetry(string method, string path, string when)
    {
        await using var w = await World.OpenAsync(_fx, nameof(QuoteDoors_Deadlock_SaysRetry));
        if (w is null) return;
        var item = await w.ItemAsync();
        var quote = await w.QuoteAsync(w.Partner, item, 5m, null);
        var staff = await w.StaffAsync("QUOTATION:view+create+update+delete", "SALES_ORDER:create");
        using var host = await w.DoorHostAsync();

        await w.WithTriggerAsync($"{when} FOR EACH ROW IF NEW.tenant_id = '{w.T}' THEN SIGNAL SQLSTATE '40001' SET MYSQL_ERRNO = 1213, MESSAGE_TEXT = 'Deadlock found'; END IF", async () =>
        {
            using var client = host.GetTestClient();
            using var request = new HttpRequestMessage(new HttpMethod(method), "/api/quotations" + string.Format(path, quote));
            request.Headers.Add("X-Staff", staff);
            if (method != "DELETE") request.Content = JsonContent.Create(World.QuoteBody(w.Partner, item, 5m, "draft"));
            using var res = await client.SendAsync(request);
            Assert.Equal(400, (int)res.StatusCode);
            Assert.Equal("다른 전표를 처리하는 중입니다. 잠시 뒤 다시 눌러 주세요.", (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("message").GetString());
        });
    }

    private sealed partial class World
    {
        /// <summary>그 견적에서 나온 수주의 장수 · 줄 수 · 머리 합 · 줄 합.</summary>
        public Task<(long Orders, long Lines, decimal Header, decimal LineSum)> QuoteOrdersAsync(string quote) => Db.QuerySingleAsync<(long, long, decimal, decimal)>("""
            SELECT COUNT(*), COALESCE(SUM(l.n), 0), COALESCE(SUM(o.total_amount), 0), COALESCE(SUM(l.s), 0) FROM sales_orders o
              LEFT JOIN (SELECT order_id, COUNT(*) n, SUM(supply_amount) s FROM sales_order_items WHERE tenant_id = @T GROUP BY order_id) l ON l.order_id = o.order_id
             WHERE o.tenant_id = @T AND o.quotation_id = @quote
            """, new { T, quote });

        public async Task WithTriggerAsync(string body, Func<Task> act)
        {
            await Db.ExecuteAsync($"CREATE TRIGGER trg_w17_stop {body}");
            try { await act(); }
            finally { await Db.ExecuteAsync("DROP TRIGGER IF EXISTS trg_w17_stop"); }
        }

        /// <summary><see cref="OverlapAsync"/>와 같으나 둘째가 기다리지 않고 끝나도 멈추지 않는다. 그때 무엇이 남는지는 부른 쪽이 본다.</summary>
        public async Task<(Exception? First, Exception? Second)> OverlapLooseAsync((string Sql, object Arg) hold, Func<Task> first, Func<Task> second)
        {
            var gate = await SideAsync();
            await using var tx = await gate.BeginTransactionAsync();
            Assert.NotNull(await gate.ExecuteScalarAsync<string?>(hold.Sql, hold.Arg, tx));
            var one = Record.ExceptionAsync(first);
            await WaitBlockedAsync(1, one);
            var two = Record.ExceptionAsync(second);
            var waited = await Record.ExceptionAsync(() => WaitBlockedAsync(2, two));
            if (!two.IsCompleted) Assert.Null(waited);
            await tx.CommitAsync();
            return (await one, await two);
        }
    }
}
