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
        var (ok, _, same, _) = await new FinanceClientService(Http(HttpStatusCode.Conflict, body)).CreateCashbookDetailedAsync(new CreateCashbookModel());
        Assert.False(ok);
        Assert.Equal(new[] { "9/3 가나상사 수금 100,000", "9/3 택시 경비 9,000", "9/3 급여 3,000,000" }, same.Select(s => s.Label));

        var refused = await new FinanceClientService(Http(HttpStatusCode.BadRequest, """{"error":"2026년 9월은 마감된 기간입니다."}""")).CreateCashbookDetailedAsync(new CreateCashbookModel());
        Assert.Empty(refused.Same);
        Assert.Contains("마감된 기간", refused.Message);
        Assert.Contains("마감된 기간", (await new FinanceClientService(Http(HttpStatusCode.BadRequest, """{"error":"2026년 9월은 마감된 기간입니다."}""")).DeleteCashbookDetailedAsync("K")).Message);
        Assert.Empty(CashbookSameMoney.Read("<html>꺼짐</html>"));
    }

    [Fact(DisplayName = "결함 48-나 화면 — 승인 대기 경비와 옮긴 돈의 한 줄, 「무슨 돈」 칸의 글")]
    public void Screen_MoneyText()
    {
        var day = new DateTime(2026, 9, 3);
        Assert.Equal("9/3 택시 경비 9,000 (승인 대기)", new CashbookSameMoneyModel { DocType = "expense", TxDate = day, Amount = 9_000m, Description = "승인 대기: 택시", Pending = true }.Label);
        Assert.Equal("9/3 통장에서 찾음 현금 · 통장 옮긴 돈 300,000", new CashbookSameMoneyModel { DocType = "cashbook", TxDate = day, Amount = 300_000m, Description = "현금출납장: 통장에서 찾음" }.Label);
        Assert.Equal(("이미 적힌 돈", "지급임차료", ""), (new CashbookModel { Linked = true }.MoneyText, new CashbookModel { MoneyName = "지급임차료" }.MoneyText, new CashbookModel().MoneyText));
    }

    [Fact(DisplayName = "결함 48-나 화면 — 「무슨 돈」 목록을 읽고, 못 읽으면 빈 목록이 아니라 못 읽음으로 돌려준다")]
    public async Task Screen_ReadsAccounts()
    {
        const string body = """[{"accountCode":"25500","label":"부가세 내거나 돌려받은 돈","guide":"안내"}]""";
        var one = Assert.Single((await new FinanceClientService(Http(HttpStatusCode.OK, body)).GetCashbookAccountsAsync("expense", "cash"))!);
        Assert.Equal(("25500", "부가세 내거나 돌려받은 돈", "안내"), (one.AccountCode, one.Label, one.Guide));
        Assert.Null(await new FinanceClientService(Http(HttpStatusCode.BadGateway, "x")).GetCashbookAccountsAsync("expense", "cash"));
    }

    [Fact(DisplayName = "직원 경비 화면 — 안 갚은 경비와 카드 대금 물음을 읽고, 이름이 없으면 날짜 · 내용 · 금액만 보인다")]
    public async Task Screen_ReadsQuestions()
    {
        async Task<CashbookQuestionModel> AskAsync(string body)
            => (await new FinanceClientService(Http(HttpStatusCode.Conflict, body)).CreateCashbookDetailedAsync(new CreateCashbookModel())).Ask;
        var ask = await AskAsync("""
            {"error":"x","unpaidExpenses":[
              {"expenseId":"E1","expenseDate":"2026-11-05T00:00:00","employeeName":"홍길동","description":"택시","amount":50000},
              {"expenseId":"E2","expenseDate":"2026-11-06T00:00:00","description":"식대","amount":7000,"pending":true}]}
            """);
        Assert.Equal(new[] { "11/5 홍길동 · 택시 50,000원", "11/6 식대 7,000원 (승인 대기)" }, ask.UnpaidExpenses.Select(u => u.Label));
        Assert.True((await AskAsync("""{"error":"x","askCardBill":true}""")).AskCardBill);
        Assert.False((await AskAsync("""{"error":"마감된 기간입니다."}""")).Any);
        Assert.False((await AskAsync("<html>꺼짐</html>")).Any);

        Assert.Equal(("25300:card_bill", "83100"), (new CashbookAccountModel { AccountCode = "25300", Kind = CashbookMoneyKinds.CardBill }.Key, new CashbookAccountModel { AccountCode = "83100" }.Key));
        Assert.Equal((CashbookMoneyKind.CardBill, CashbookMoneyKind.ExpenseRepaid), (CashbookMoneyKinds.CardBill, CashbookMoneyKinds.ExpenseRepaid));
        var answered = new CreateCashbookModel { DifferentMoney = true, NewMoney = true, WithoutPicking = true, NotCardBill = true, SameDocId = "a", SameDocType = "b", RepaidExpenseIds = new() { "c" } };
        answered.ClearAnswers();
        Assert.Equal((false, false, false, false), (answered.DifferentMoney, answered.NewMoney, answered.WithoutPicking, answered.NotCardBill));
        Assert.True(answered.SameDocId is null && answered.SameDocType is null && answered.RepaidExpenseIds is null);
    }

    [Theory(DisplayName = "직원 경비 화면 — 하나를 골라 적게 갚으면 「일부를 갚은 돈」으로 남을 금액을 보이고, 여러 건의 일부면 나눠 적으라고 한다")]
    [InlineData("", 50_000, false, "고른 경비를 갚은 돈", null)]
    [InlineData("A", 50_000, true, "고른 경비를 갚은 돈", null)]
    [InlineData("A", 30_000, true, "이 경비의 일부를 갚은 돈", "갚은 뒤 이 경비에 남는 금액 20,000원")]
    [InlineData("A", 50_001, false, "고른 경비를 갚은 돈", "고른 경비의 합이 적은 금액보다 작습니다. 갚은 경비를 모두 골랐는지, 금액이 맞는지 확인해 주세요.")]
    [InlineData("A,B", 57_000, true, "고른 경비를 갚은 돈", null)]
    [InlineData("A,B", 55_000, false, "고른 경비를 갚은 돈", "여러 경비의 일부만 갚았으면 경비마다 나눠 적어 주세요.")]
    public void Screen_RepaidChoice(string picked, int amount, bool can, string button, string? note)
    {
        var ask = new CashbookQuestionModel { UnpaidExpenses = { new() { ExpenseId = "A", Amount = 50_000m }, new() { ExpenseId = "B", Amount = 7_000m } } };
        Assert.Equal((can, button, note), ask.RepaidChoice(picked.Split(',', StringSplitOptions.RemoveEmptyEntries), amount));
    }

    [Theory(DisplayName = "직원 경비 — 권한 확인: 직원 이름은 「회계」 조회가 있을 때만 보내고, 판정이 실패하면 뺀다")]
    [InlineData("yes", true)]
    [InlineData("no", false)]
    [InlineData("broken", false)]
    public async Task Create_NamesNeedPermission(string can, bool named)
    {
        var svc = new Mock<IFinanceService>();
        svc.Setup(s => s.CreateCashbookAsync(It.IsAny<CreateCashbookRequest>(), "t", "u", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CashbookCreateResult { UnpaidExpenses = { new() { ExpenseId = "E1", EmployeeName = "홍길동", Description = "택시", Amount = 1m } } });
        var permission = new Mock<IPermissionService>();
        var asked = permission.Setup(p => p.HasPermissionAsync("u", "t", "ACCOUNTING", "view", It.IsAny<CancellationToken>()));
        if (can == "broken") asked.ThrowsAsync(new TimeoutException()); else asked.ReturnsAsync(can == "yes");
        var http = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        (http.Items["TenantId"], http.Items["UserId"]) = ("t", "u");
        var sut = new HitPan.API.Controllers.FinanceController(svc.Object) { ControllerContext = new() { HttpContext = http } };

        var refused = Assert.IsType<Microsoft.AspNetCore.Mvc.ConflictObjectResult>(await sut.CreateCashbook(Request("expense", "cash"), permission.Object,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<HitPan.API.Controllers.FinanceController>.Instance, default));
        var sent = System.Text.Json.JsonSerializer.Serialize(refused.Value, new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        Assert.Contains("택시", sent);
        Assert.Equal(named, sent.Contains("홍길동", StringComparison.Ordinal));
    }

    [Theory(DisplayName = "직원 경비 이름 — 미지급금은 나갈 때 두 줄로 맨 위에 보이고 들어올 때는 한 줄이다")]
    [InlineData(false, "직원에게 갚은 경비(내 이름)|카드 대금(내 이름)")]
    [InlineData(true, "카드 대금 · 직원에게 갚은 경비(내 이름)")]
    public async Task Money_PayableKinds(bool isIncome, string labels)
    {
        var db = new ScriptedConnection((sql, _) => sql.Contains("FROM accounts a") ? new("Code,Name,Type,IsActive,CountsAsExpense",
            new object?[] { "10300", "보통예금", "asset", true, false }, new object?[] { "25300", "내 이름", "liability", true, false }, new object?[] { "81100", "복리후생비", "expense", true, true }) : null);
        var list = await Service(db).GetCashbookAccountsAsync("t", isIncome ? "income" : "expense", "cash");
        var parts = labels.Split('|');
        Assert.Equal(parts, list.Take(parts.Length).Select(a => a.Label));
        Assert.All(list.Take(parts.Length), a => Assert.Equal("25300", a.AccountCode));
        Assert.Equal(parts.Length, list.Count(a => a.AccountCode == "25300"));
    }

    [Theory(DisplayName = "결함 48-나 이름 — 쉬운 말 뒤에 고객이 쓰는 계정 이름, 부가세를 고르면 안내")]
    [InlineData("25300", true, "카드 대금 · 직원에게 갚은 경비(내 이름)")]
    [InlineData("25400", true, "급여에서 뗀 세금 · 보험료(내 이름)")]
    [InlineData("25500", true, "부가세 내거나 돌려받은 돈")]
    [InlineData("13400", false, "먼저 내준 돈(내 이름)")]
    [InlineData("25700", true, "먼저 받은 돈(내 이름)")]
    [InlineData("83100", false, "월세(내 이름)")]
    [InlineData("10300", true, "통장에서 찾은 돈(내 이름)")]
    [InlineData("10300", false, "통장에 넣은 돈(내 이름)")]
    [InlineData("10100", true, "통장에 넣은 현금(내 이름)")]
    [InlineData("10100", false, "통장에서 찾은 현금(내 이름)")]
    [InlineData("82600", false, "내 이름")]
    public void Money_Label(string code, bool isIncome, string label)
    {
        Assert.Equal(label, CashbookMoneyAccounts.LabelOf(new() { Code = code, Name = "내 이름" }, isIncome));
        Assert.Equal(code == "25500" ? "부가세 신고로 내거나 돌려받은 금액을 적어 주세요. 가산세는 줄을 나눠 「세금과공과」로 적어 주세요." : null, CashbookMoneyAccounts.GuideOf(code));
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

    // MudBlazor 9 의 창에는 IsVisible 이 없어 말없이 안 뜬다. 남아 있던 연차 화면 둘은 20261230 D6d 에서 고쳤다.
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
            .Select(Path.GetFileName).ToList();
        Assert.True(wrong.Count == 0, string.Join(" · ", wrong));

        var page = TestSource.Read("src", "HitPan.Web", "Pages", "Finance", "AccountsPage.razor");
        Assert.Contains("<MudDialog @bind-Visible=\"_dialogOpen\">", page);
        Assert.Equal(2, page.Split("Snackbar.Add(message ?? ").Length - 1);
    }

    [Fact(DisplayName = "결함 48 출납장 화면 — 미지급금 안내 · 삭제 단추와 확인 글 · 묻는 창이 있다(글자)")]
    public void CashbookPage_HasNoticeAndDelete()
    {
        var page = TestSource.Read("src", "HitPan.Web", "Pages", "Finance", "CashbookPage.razor");
        // 48-나 — 이제 「무슨 돈」에서 고르면 빠진다(CTO 판정 2)
        // 20261231 — 미지급금이라는 계정 이름을 몰라도 고르게 두 줄로 나눴다(CTO 판정 13)
        Assert.Contains("경비 화면에 이미 올린 경비를 갚는 돈은 「직원에게 갚은 경비」, 카드 값은 「카드 대금」을 고르세요. 비용을 다시 고르면 비용이 두 번 적힙니다. 부가세를 돌려받을 지출은 경비 화면에 적어 주세요.", page);
        Assert.Contains("Label=\"무슨 돈\" @bind-Value=\"_moneyKey\"", page);
        Assert.Contains("(_edit.AccountCode, _edit.MoneyKind) = (Picked?.AccountCode ?? \"\", Picked?.Kind);", page);
        Assert.Contains("_edit.ClearAnswers();", page);
        Assert.Contains("@bind-Visible=\"_repaidOpen\"", page);
        Assert.Contains("@bind-Visible=\"_cardOpen\"", page);
        // 누를 수 있는지와 단추의 글은 RepaidChoice 가 정한다(나눠 갚기 · DC-781)
        Assert.Contains("Disabled=\"@(_busy || !Choice.CanSave)\" OnClick=\"SaveRepaidAsync\">@Choice.Button</MudButton>", page);
        Assert.Contains(">고르지 않고 적기 — 목록에 없는 경비</MudButton>", page);
        Assert.Contains(">나중에 정함</MudSelectItem>", page);
        Assert.Equal(2, page.Split("@bind-Value:after=\"LoadAccountsAsync\"").Length - 1);   // 구분과 결제수단
        Assert.DoesNotContain("차변", page);
        Assert.DoesNotContain("대변", page);
        Assert.Contains("DeleteAsync(context)", page);
        Assert.Contains("이 줄을 지우면 잔액과 회계장부에서도 빠집니다", page);
        Assert.Contains("@bind-Visible=\"_askOpen\"", page);
        Assert.Contains("SaveSameAsync(s)", page);
        Assert.Contains("SaveDifferentAsync", page);
    }

    [Fact(DisplayName = "카드 지급 6 — 지급 화면 세 자리와 출납장의 결제수단은 「계좌이체 · 체크카드」 · 「신용카드」이고 저장값은 그대로다. 받는 돈은 「카드」 그대로다(글자)")]
    public void Card_Words()
    {
        var pay = TestSource.Read("src", "HitPan.Web", "Pages", "Finance", "PaymentPage.razor");
        Assert.Equal(3, pay.Split("<MudSelectItem Value=\"@(\"bank_transfer\")\">계좌이체 · 체크카드</MudSelectItem>").Length - 1);
        Assert.Equal(3, pay.Split("<MudSelectItem Value=\"@(\"card\")\">신용카드</MudSelectItem>").Length - 1);
        Assert.DoesNotContain(">카드</MudSelectItem>", pay);
        Assert.Contains(">카드</MudSelectItem>", TestSource.Read("src", "HitPan.Web", "Pages", "Finance", "CollectionPage.razor"));

        var page = TestSource.Read("src", "HitPan.Web", "Pages", "Finance", "CashbookPage.razor");
        Assert.Contains("<MudSelectItem Value=\"@(\"bank_transfer\")\">@(_edit.TxType == \"expense\" ? \"계좌이체 · 체크카드\" : \"계좌이체\")</MudSelectItem>", page);
        Assert.Contains("<MudSelectItem Value=\"@(\"card\")\">@(_edit.TxType == \"expense\" ? \"신용카드\" : \"카드\")</MudSelectItem>", page);
        Assert.Contains("카드로 받은 수금과 어음 · 수표로 주고받은 돈은 수금 · 지급에 적은 날 이미 통장에 적혔습니다. 여기에 또 적지 마세요.", page);
        Assert.Equal(2, page.Split(".MoneyText").Length - 1);   // 표(인쇄)와 엑셀이 같은 글을 쓴다
        Assert.Equal("가지급금 (카드 · 결제일에 빠짐)", new CashbookModel { MoneyName = "가지급금", CardLater = true }.MoneyText);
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
