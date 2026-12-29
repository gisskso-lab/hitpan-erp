using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Web.Models;
using HitPan.Web.Services;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261229 결함 48 · 52 · 54 — DB 없이 제품 함수를 돌려 본다. 실제 DB 로 보는 것은 <c>CommonJournalGateTests.Cashbook.cs</c>.
/// 화면(razor)은 글자만 본다. 창이 정말 뜨는지는 화면을 띄워야 안다.
/// </summary>
public sealed class CashbookScreenGateTests
{
    private static readonly DateTime Day = new(2026, 11, 10);

    // ── 48 서버 ──────────────────────────────────────────────────────

    [Theory(DisplayName = "결함 48 등록 분개 — 입금은 가수금, 출금은 가지급금, 카드 출금은 미지급금에서")]
    [InlineData("income", "cash", "10100:900:0|25700:0:900")]
    [InlineData("income", "bank_transfer", "10300:900:0|25700:0:900")]
    [InlineData("income", "card", "10300:900:0|25700:0:900")]
    [InlineData("expense", "cash", "13400:900:0|10100:0:900")]
    [InlineData("expense", "bank_transfer", "13400:900:0|10300:0:900")]
    [InlineData("expense", "card", "13400:900:0|25300:0:900")]
    public async Task Create_Posts(string type, string method, string expected)
    {
        var db = Db();
        var result = await Service(db).CreateCashbookAsync(Request(type, method), "t", "u");
        Assert.NotNull(result.Id);
        Assert.Equal(expected, Lines(db));
        Assert.Equal(("cashbook", result.Id), db.WritesTo("INSERT INTO journal_entries").Select(e => ((string)e["SourceType"]!, (string)e["SourceId"]!)).Single());
        Assert.Equal((1, 0), (db.Commits, db.Rollbacks));
    }

    [Fact(DisplayName = "결함 48 이미 적힌 돈이 있으면 저장하지 않고 후보를 돌려준다")]
    public async Task Create_SameMoney_Asks()
    {
        var db = Db(same: true);
        var result = await Service(db).CreateCashbookAsync(Request("income", "cash"), "t", "u");
        Assert.Null(result.Id);
        Assert.Equal(("collection", "C1", "가나상사"), result.Candidates.Select(c => (c.DocType, c.DocId, c.PartnerName!)).Single());
        Assert.Empty(db.WritesTo("INSERT INTO"));
        Assert.Equal(0, db.Commits);
    }

    [Theory(DisplayName = "결함 48 물음의 답 — [같은 돈]은 잇기만 하고 분개 0, [다른 돈]은 분개 1, 목록에 없는 것을 고르면 거절")]
    [InlineData("same", "collection", "C1", 0)]
    [InlineData("different", "checked_different", null, 1)]
    [InlineData("stranger", null, null, 0)]
    public async Task Create_Answered(string answer, string? refType, string? refId, int entries)
    {
        var db = Db(same: true);
        var req = Request("income", "cash");
        if (answer == "different") req.DifferentMoney = true;
        else (req.SameDocType, req.SameDocId) = ("collection", answer == "same" ? "C1" : "남의 것");

        if (answer == "stranger")
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => Service(db).CreateCashbookAsync(req, "t", "u"));
            Assert.Empty(db.WritesTo("INSERT INTO"));
            return;
        }
        await Service(db).CreateCashbookAsync(req, "t", "u");
        var row = Assert.Single(db.WritesTo("INSERT INTO cashbook"));
        Assert.Equal((refType, refId), ((string?)row["RefType"], (string?)row["RefId"]));
        Assert.Equal(entries, db.WritesTo("INSERT INTO journal_entries").Count);
    }

    [Theory(DisplayName = "결함 48 같은 돈 찾기 — 출납장 카드 출금일 때만 카드로 낸 지급도 본다")]
    [InlineData("expense", "card", 1, "25300")]
    [InlineData("income", "card", 0, "10300")]
    [InlineData("expense", "cash", 0, "10100")]
    [InlineData("expense", "bank_transfer", 0, "10300")]
    public async Task SameMoney_LooksAtCardPayments_OnlyForCardExpense(string type, string method, int cardOut, string account)
    {
        var asked = new List<IReadOnlyDictionary<string, object?>>();
        var db = new ScriptedConnection((sql, args) =>
        {
            if (!sql.Contains("AS DocType")) return null;
            Assert.Contains("pm.payment_method = 'card'", sql);
            asked.Add(args);
            return new("DocType,DocId,TxDate,PartnerName,Description,Amount", new object?[] { "payment", "P1", Day, "가나상사", null, 900m });
        });

        Assert.Equal("P1", Assert.Single((await Service(db).CreateCashbookAsync(Request(type, method), "t", "u")).Candidates).DocId);
        var values = Assert.Single(asked);
        Assert.Equal((cardOut, account), (Convert.ToInt32(values["CardOut"]), (string)values["Account"]!));
    }

    [Theory(DisplayName = "결함 48 마감한 달 — [같은 돈]도 등록 못 하고, 삭제도 통째로 되돌아간다")]
    [InlineData("create")]
    [InlineData("delete")]
    public async Task ClosedMonth(string what)
    {
        // 거래 앞 검사 때는 열려 있다가 거래 안에서 보니 닫힌 경우
        var db = Db(same: true, closedInTx: true);
        var req = Request("income", "cash");
        (req.SameDocType, req.SameDocId) = ("collection", "C1");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => what == "create"
            ? Service(db).CreateCashbookAsync(req, "t", "u") : Service(db).DeleteCashbookAsync("K", "t"));
        Assert.StartsWith("2026년 11월은 마감된 기간입니다", ex.Message);
        Assert.Equal((0, 1), (db.Commits, db.Rollbacks));
        Assert.Empty(db.WritesTo("INSERT INTO"));
    }

    [Fact(DisplayName = "결함 48 삭제 — 줄을 끄고 원래 분개를 뒤집는다. 두 번째는 아무것도 안 적는다")]
    public async Task Delete_Reverses_Once()
    {
        var db = Db();
        await Service(db).DeleteCashbookAsync("K", "t");
        Assert.Equal("10100:0:900|25700:900:0", Lines(db));
        Assert.Equal("cashbook_cancel", db.WritesTo("INSERT INTO journal_entries").Single()["SourceType"]);
        Assert.Contains("is_active = 1", db.Writes[0].Sql);   // 첫 문장이 살아 있는 줄만 차지한다
        Assert.Equal(1, db.Commits);

        var second = Db(rowsOff: 0);
        await Service(second).DeleteCashbookAsync("K", "t");
        Assert.Empty(second.WritesTo("INSERT INTO"));
        Assert.Equal(0, second.Commits);
    }

    [Fact(DisplayName = "결함 48 입금도 출금도 아닌 구분은 거절한다")]
    public async Task Create_UnknownDirection()
    {
        var db = Db();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service(db).CreateCashbookAsync(Request("both", "cash"), "t", "u"));
        Assert.Empty(db.Writes);
    }

    // ── 54 ──────────────────────────────────────────────────────────

    [Fact(DisplayName = "결함 54 기간 조건은 잔액을 다 쌓은 뒤 바깥에서 건다(글자)")]
    public async Task Balance_FiltersOutside()
    {
        var seen = "";
        var db = new ScriptedConnection((sql, _) => { seen = sql; return null; });
        await Service(db).GetCashbookAsync("t", Day, Day);
        var inner = seen[..seen.IndexOf(") t WHERE", StringComparison.Ordinal)];
        Assert.Contains("OVER (", inner);
        Assert.DoesNotContain("@From", inner);
        Assert.DoesNotContain("@To", inner);
        Assert.Contains("t.TxDate >= @From", seen);
        Assert.Contains("t.TxDate <= @To", seen);
    }

    // ── 48 · 52 화면이 부르는 함수 ────────────────────────────────────

    [Fact(DisplayName = "결함 48 화면 — 서버의 후보를 읽어 한 줄로 보이고, 다른 거절은 까닭만 보인다")]
    public async Task Screen_ReadsCandidates()
    {
        const string body = """
            {"error":"확인해 주세요.","candidates":[
              {"docType":"collection","docId":"C1","txDate":"2026-09-03T00:00:00","partnerName":"가나상사","amount":100000},
              {"docType":"expense","docId":"E1","txDate":"2026-09-03T00:00:00","description":"경비 자동기표: 택시","amount":9000},
              {"docType":"payroll","docId":"P1","txDate":"2026-09-03T00:00:00","amount":3000000}]}
            """;
        var (ok, _, same) = await new FinanceClientService(Http(HttpStatusCode.Conflict, body)).CreateCashbookDetailedAsync(new CreateCashbookModel());
        Assert.False(ok);
        Assert.Equal(new[] { "9/3 가나상사 수금 100,000", "9/3 택시 경비 9,000", "9/3 급여 3,000,000" }, same.Select(s => s.Label));

        var refused = await new FinanceClientService(Http(HttpStatusCode.BadRequest, """{"error":"2026년 9월은 마감된 기간입니다."}""")).CreateCashbookDetailedAsync(new CreateCashbookModel());
        Assert.Empty(refused.Same);
        Assert.Contains("마감된 기간", refused.Message);
        Assert.Contains("마감된 기간", (await new FinanceClientService(Http(HttpStatusCode.BadRequest, """{"error":"2026년 9월은 마감된 기간입니다."}""")).DeleteCashbookDetailedAsync("K")).Message);
        Assert.Empty(CashbookSameMoney.Read("<html>꺼짐</html>"));
    }

    [Fact(DisplayName = "결함 52 계정과목 등록 · 수정 · 삭제가 서버의 까닭을 그대로 돌려준다")]
    public async Task Accounts_ShowReason()
    {
        const string reason = "자동으로 장부를 적을 때 쓰는 계정이라 끄거나 지울 수 없습니다. 이름은 바꿀 수 있습니다.";
        var svc = new AccountService(Http(HttpStatusCode.BadRequest, $$"""{"error":"{{reason}}"}"""));
        Assert.Equal((false, reason), await svc.CreateDetailedAsync(new CreateAccountModel()));
        Assert.Equal((false, reason), await svc.UpdateDetailedAsync("10100", new UpdateAccountModel()));
        Assert.Equal((false, reason), await svc.DeleteDetailedAsync("10100"));
        Assert.Equal((true, null), await new AccountService(Http(HttpStatusCode.OK, "{}")).DeleteDetailedAsync("1"));
    }

    [Fact(DisplayName = "결함 52 이미 있는 계정코드 — DB 가 겹친다고 답하면 까닭을 알리고, 다른 DB 오류는 그대로 낸다")]
    public async Task CreateAccount_Duplicate_ShowsReason()
    {
        static MySqlException Error(MySqlErrorCode code) => (MySqlException)typeof(MySqlException)
            .GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(MySqlErrorCode), typeof(string) }, null)!
            .Invoke(new object[] { code, "x" });
        static Task<string> Create(Func<string, int> write) => Service(new ScriptedConnection((_, _) => null, write))
            .CreateAccountAsync("t", new CreateAccountRequest { AccountCode = "81100", AccountName = "식대" });

        Assert.Equal("이미 있는 계정코드입니다.", (await Assert.ThrowsAsync<InvalidOperationException>(
            () => Create(_ => throw Error(MySqlErrorCode.DuplicateKeyEntry)))).Message);
        await Assert.ThrowsAsync<MySqlException>(() => Create(_ => throw Error(MySqlErrorCode.LockWaitTimeout)));
        Assert.Equal("81100", await Create(_ => 1));
    }

    // ── 화면 글자 ────────────────────────────────────────────────────

    /// <summary>MudBlazor 9 의 창에는 IsVisible 이 없어 말없이 안 뜬다. 아래 두 화면은 결함 묶음 D6 이 고친다 — 고쳐지면 여기서 뺀다.</summary>
    private static readonly string[] WaitingForD6 = { "HrLeavePage.razor", "HrLeaveRequestPage.razor" };

    [Fact(DisplayName = "결함 52 창을 여는 이름이 틀린 화면이 없다(글자)")]
    public void Dialogs_UseVisible()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "src", "HitPan.sln"))) root = root.Parent;
        Assert.True(root is not null, "레포 자리를 못 찾았다");
        var web = Path.Combine(root!.FullName, "src", "HitPan.Web");
        var wrong = Directory.EnumerateFiles(web, "*.razor", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => File.ReadAllText(f).Contains("bind-IsVisible", StringComparison.Ordinal))
            .Select(Path.GetFileName).Except(WaitingForD6).ToList();
        Assert.True(wrong.Count == 0, string.Join(" · ", wrong));

        var page = TestSource.Read("src", "HitPan.Web", "Pages", "Finance", "AccountsPage.razor");
        Assert.Contains("<MudDialog @bind-Visible=\"_dialogOpen\">", page);
        Assert.Equal(2, page.Split("Snackbar.Add(message ?? ").Length - 1);
    }

    [Fact(DisplayName = "결함 48 출납장 화면 — 미지급금 안내 · 삭제 단추와 확인 글 · 묻는 창이 있다(글자)")]
    public void CashbookPage_HasNoticeAndDelete()
    {
        var page = TestSource.Read("src", "HitPan.Web", "Pages", "Finance", "CashbookPage.razor");
        Assert.Contains("직원에게 갚은 경비 · 카드 대금은 여기에 적어도 회계장부의 미지급금에서 빠지지 않습니다.", page);
        Assert.Contains("DeleteAsync(context)", page);
        Assert.Contains("이 줄을 지우면 잔액과 회계장부에서도 빠집니다", page);
        Assert.Contains("@bind-Visible=\"_askOpen\"", page);
        Assert.Contains("SaveSameAsync(s)", page);
        Assert.Contains("SaveDifferentAsync", page);
    }

    // ── 받침대 ──────────────────────────────────────────────────────

    private static FinanceService Service(ScriptedConnection db) => new(db, Mock.Of<IAuditService>(), Mock.Of<INotificationService>());

    private static CreateCashbookRequest Request(string type, string method)
        => new() { TxDate = Day, TxType = type, Amount = 900m, PaymentMethod = method, Description = "시험" };

    /// <param name="same">같은 날 같은 금액의 수금이 있다.</param>
    /// <param name="closedInTx">거래 안의 마감 검사에서만 닫혀 있다.</param>
    /// <param name="rowsOff">지우기가 끈 줄 수.</param>
    private static ScriptedConnection Db(bool same = false, bool closedInTx = false, int rowsOff = 1)
    {
        ScriptedConnection? db = null;
        db = new ScriptedConnection((sql, args) =>
            sql.Contains("FROM monthly_closing") ? (closedInTx && sql.Contains("LOCK IN SHARE MODE") ? ScriptedRows.One("closed") : null)
            : sql.Contains("AS DocType") ? (same ? new("DocType,DocId,TxDate,PartnerName,Description,Amount", new object?[] { "collection", "C1", Day, "가나상사", null, 900m }) : null)
            : sql.Contains("SELECT tx_date, description FROM cashbook") ? new("TxDate,Description", new object?[] { Day, "시험" })
            : sql.Contains("SELECT entry_id FROM journal_entries") ? ((string?)args["SourceType"] == "cashbook" ? ScriptedRows.One("E") : null)
            : sql.Contains("account_code AS AccountCode") ? new("AccountCode,Debit,Credit,PartnerId,Memo",
                new object?[] { "10100", 900m, 0m, null, "x" }, new object?[] { "25700", 0m, 900m, null, "x" })
            : sql.Contains("SUM(debit_amount)") ? new("d,c", new object?[] { Sum(db!, "Debit"), Sum(db!, "Credit") })
            : null,
            sql => sql.Contains("UPDATE cashbook SET is_active = 0") ? rowsOff : 1);
        return db;
    }

    private static decimal Sum(ScriptedConnection db, string side) => db.WritesTo("INSERT INTO journal_lines").Sum(l => (decimal)l[side]!);

    private static string Lines(ScriptedConnection db)
        => string.Join('|', db.WritesTo("INSERT INTO journal_lines").Select(l => $"{l["AccountCode"]}:{l["Debit"]:0}:{l["Credit"]:0}"));

    private static HttpClient Http(HttpStatusCode status, string body) => new(new Reply(status, body)) { BaseAddress = new Uri("http://test/") };

    private sealed class Reply(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }
}
