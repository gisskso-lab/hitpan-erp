using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261229 D2 — DB 없이도 도는 시험. 서비스를 실제로 부르고 가짜 연결이 받은 문장의 차례 · 저장 · 되돌림을 본다(결함 17 · 18 · 20 · 21 · 25).
/// </summary>
/// <remarks>문장이 진짜 DB 에서 도는지는 <see cref="ApprovalLinkDbTests"/> 가 본다.</remarks>
public sealed partial class ApprovalLinkOrderTests
{
    private static readonly DateTime Day = new(2026, 11, 10);
    private static readonly DateTime RequestedAt = new DateTime(2026, 11, 10, 9, 30, 15).AddTicks(1_234_560);

    // ── 결함 17 ─────────────────────────────────────────────────────

    [Fact(DisplayName = "결함 17 경비 최종 승인 — 이력 · 결재 문서 · 경비 · 회계장부 차례로 한 거래에 적고 한 번 저장")]
    public async Task ExpenseFinalApproval_Order()
    {
        var db = new ScriptDb(ExpenseDoc(seq: 2));
        await Approve(db, "BOSS");
        db.AssertOrder("INSERT INTO approval_history", "UPDATE approval_documents", "UPDATE hr_expense_requests", "INSERT INTO journal_entries");
        Assert.All(db.Writes, w => Assert.True(w.InTx));
        Assert.Equal((1, 0), (db.Commits, db.Rollbacks));
    }

    [Fact(DisplayName = "결함 17 경비 중간 승인 — 경비와 장부는 안 건드림")]
    public async Task ExpenseMiddleApproval_TouchesNothingElse()
    {
        var db = new ScriptDb(ExpenseDoc(seq: 1));
        await Approve(db, "BOSS");
        Assert.DoesNotContain(db.Writes, w => w.Sql.Contains("expense", StringComparison.Ordinal) || w.Sql.Contains("journal", StringComparison.Ordinal));
        Assert.Equal(1, db.Commits);
    }

    [Fact(DisplayName = "결함 17 마감한 달의 경비 승인 — 저장하지 않고 되돌림")]
    public async Task ExpenseClosedMonth_RollsBack()
    {
        var db = new ScriptDb(sql => sql.Contains("FROM monthly_closing", StringComparison.Ordinal) ? Row(("status", "closed")) : ExpenseDoc(seq: 2)(sql));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Approve(db, "BOSS"));
        Assert.Equal((0, 1), (db.Commits, db.Rollbacks));
    }

    [Theory(DisplayName = "결함 17 회계 화면에서 이미 승인된 옛 경비 — 그 달이 마감이어도 결재는 닫히고 새 분개는 없음")]
    [InlineData("SELECT status FROM hr_expense_requests")]
    [InlineData("SELECT approval_status FROM expenses")]
    public async Task ExpenseAlreadyApproved_ClosedMonth_Closes(string sourceSql)
    {
        // 지출일은 문장이 「대기」를 묻지 않을 때만 돌려준다. 이미 승인된 경비라 「대기」로 물으면 줄이 없다.
        var db = new ScriptDb(
            sql => sql.Contains("FROM monthly_closing", StringComparison.Ordinal) ? Row(("status", "closed"))
                : sql.Contains(sourceSql, StringComparison.Ordinal) ? Row(("status", "approved"))
                : sql.Contains("SELECT request_date", StringComparison.Ordinal) && sql.Contains("status = 'pending'", StringComparison.Ordinal) ? null
                : ExpenseDoc(seq: 2)(sql),
            sql => sql.Contains("UPDATE hr_expense_requests", StringComparison.Ordinal) || sql.Contains("UPDATE expenses", StringComparison.Ordinal) ? 0 : 1);
        await Approve(db, "BOSS");
        Assert.DoesNotContain(db.Writes, w => w.Sql.Contains("journal", StringComparison.Ordinal));
        Assert.Equal((1, 0), (db.Commits, db.Rollbacks));
    }

    [Theory(DisplayName = "결함 17 업무 문서가 이미 처리돼 있을 때 — 결과가 같으면 저장, 다르면 되돌림")]
    [InlineData("approved", "approved", true)]
    [InlineData("rejected", "approved", false)]
    [InlineData("approved", "rejected", false)]
    [InlineData("rejected", "rejected", true)]
    public async Task SourceAlreadyHandled(string source, string action, bool saved)
    {
        var doc = Doc("overtime", seq: 2);
        var db = new ScriptDb(
            sql => sql.Contains("SELECT status FROM overtime", StringComparison.Ordinal) ? Row(("status", source)) : doc(sql),
            sql => sql.Contains("UPDATE overtime", StringComparison.Ordinal) ? 0 : 1);
        var ex = await Record.ExceptionAsync(() => new ApprovalService(db, Mock.Of<IAuditService>())
            .ProcessAsync("A", new ProcessApprovalRequest { Action = action, Comment = "까닭" }, "T", "BOSS", "부장"));
        Assert.Equal(saved, ex is null);
        Assert.Equal(saved ? (1, 0) : (0, 1), (db.Commits, db.Rollbacks));
    }

    [Fact(DisplayName = "결함 17 회계 화면 승인 — 결재 문서를 먼저 닫고, 이미 처리된 경비면 되돌림")]
    public async Task FinanceScreen_Order()
    {
        FinanceService Svc(ScriptDb d) => new(d, Mock.Of<IAuditService>(), Mock.Of<INotificationService>());
        var db = new ScriptDb(ExpenseDoc(seq: 1));
        await Svc(db).ApproveExpenseAsync("R", "T", "approved");
        db.AssertOrder("UPDATE approval_documents", "UPDATE hr_expense_requests", "INSERT INTO journal_entries");
        Assert.Equal(1, db.Commits);

        var done = new ScriptDb(ExpenseDoc(seq: 1), sql => sql.Contains("approval", StringComparison.Ordinal) && !sql.Contains("expenses", StringComparison.Ordinal) ? 1 : 0);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Svc(done).ApproveExpenseAsync("R", "T", "approved"));
        Assert.Equal((0, 1), (done.Commits, done.Rollbacks));
    }

    // ── 결함 18 ─────────────────────────────────────────────────────

    [Theory(DisplayName = "결함 18 다시 올리기 — 반려 · 취소는 같은 문서를 다시 열고, 대기 · 승인은 그대로, 없으면 새로 만듦")]
    [InlineData("rejected", "UPDATE")]
    [InlineData("cancelled", "UPDATE")]
    [InlineData("pending", "")]
    [InlineData("approved", "")]
    [InlineData(null, "INSERT")]
    public async Task Submit_ByExistingState(string? state, string expected)
    {
        var db = new ScriptDb(sql =>
            sql.Contains("FROM approval_settings", StringComparison.Ordinal) ? Row(("IsEnabled", true), ("Threshold", 0m), ("AutoBelow", false))
            : sql.Contains("COUNT(*) FROM approval_doc_lines", StringComparison.Ordinal) ? Row(("n", 2))
            : sql.Contains("SELECT status FROM approval_documents", StringComparison.Ordinal) && state is not null ? Row(("status", state))
            : null);
        await ApprovalTriggerHelper.TryCreateApprovalAsync(db, "report_daily", "R", "", "t", 0m, "T", "E", "직원", default);
        // 결재 문서를 적은 바로 뒤에 단계 수를 한 번 적는다(20261231). 문서를 만들거나 다시 여는 쓰기와 나눠 본다.
        var steps = db.Writes.Where(w => w.Sql.Contains("SET total_lines", StringComparison.Ordinal)).ToList();
        Assert.Equal(expected, string.Join(',', db.Writes.Except(steps).Select(w => w.Sql.TrimStart()[..6])));
        Assert.Equal(expected.Length == 0 ? 0 : 1, steps.Count);
    }

    [Theory(DisplayName = "결함 18 낡은 화면의 승인 — 그 사이 다시 올라왔으면 거절. 소수 자리와 시간대 표시가 달라도 같은 때면 통과, 안 보내면 확인 안 함")]
    [InlineData("""{"action":"approved","expectedSeq":1}""", true)]
    [InlineData("""{"action":"approved","expectedSeq":1,"expectedRequestedAt":"2026-11-10T09:30:15.123456"}""", true)]
    [InlineData("""{"action":"approved","expectedSeq":1,"expectedRequestedAt":"2026-11-10T09:30:15.123"}""", true)]
    [InlineData("""{"action":"approved","expectedSeq":1,"expectedRequestedAt":"2026-11-10T09:30:15"}""", true)]
    [InlineData("UTC", true)]
    [InlineData("OFFSET", true)]
    [InlineData("""{"action":"approved","expectedSeq":1,"expectedRequestedAt":"2026-11-10T09:25:15.123456"}""", false)]
    public async Task StaleScreen_ByRequestedAt(string body, bool passes)
    {
        // 같은 때를 다른 시간대 표시로 보낸 것. 시험하는 기계의 시간대에 매이지 않게 여기서 만든다.
        var at = new DateTimeOffset(DateTime.SpecifyKind(RequestedAt, DateTimeKind.Local));
        if (body is "UTC" or "OFFSET")
            body = $$"""{"action":"approved","expectedSeq":1,"expectedRequestedAt":"{{(body == "UTC" ? at.UtcDateTime.ToString("O") : at.ToOffset(TimeSpan.FromHours(-5)).ToString("O"))}}"}""";
        var request = System.Text.Json.JsonSerializer.Deserialize<ProcessApprovalRequest>(body,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;

        var db = new ScriptDb(Doc("overtime", seq: 1));
        var ex = await Record.ExceptionAsync(() => new ApprovalService(db, Mock.Of<IAuditService>()).ProcessAsync("A", request, "T", "BOSS", "부장"));
        if (passes) { Assert.Null(ex); return; }
        Assert.StartsWith("그 사이 다시 올라온 문서입니다.", Assert.IsType<InvalidOperationException>(ex).Message);
        Assert.Empty(db.Writes);
    }

    [Theory(DisplayName = "결함 18 손으로 만드는 결재 — 업무 문서와 이어지는 종류는 거절, 이어지지 않는 종류는 전처럼 만듦")]
    [InlineData("leave", false)]
    [InlineData("absence", false)]
    [InlineData("overtime", false)]
    [InlineData("resignation", false)]
    [InlineData("payslip", false)]
    [InlineData("expense", false)]
    [InlineData("report_daily", false)]
    [InlineData("PaySlip ", false)]
    [InlineData("labor_contract", true)]
    public async Task CreateByHand_LinkedTypes_Refused(string docType, bool passes)
    {
        var db = new ScriptDb(sql => sql.Contains("COUNT(*) FROM approval_doc_lines", StringComparison.Ordinal) ? Row(("n", 1))   // 문서를 적은 뒤 다시 세는 단계 수
            : sql.Contains("FROM approval_doc_lines", StringComparison.Ordinal)
            ? Row(("LineId", "L"), ("DocType", docType), ("SeqNo", 1), ("ApproverId", "BOSS"), ("ApproverName", "부장")) : null);
        var ex = await Record.ExceptionAsync(() => new ApprovalService(db, Mock.Of<IAuditService>())
            .CreateApprovalAsync(new CreateApprovalRequest { DocType = docType, RefId = "R", Title = "t" }, "T", "E", "직원"));
        Assert.Equal(passes, ex is null);
        Assert.Equal(passes ? 1 : 0, db.Writes.Count(w => w.Sql.Contains("INSERT INTO approval_documents", StringComparison.Ordinal)));
        if (!passes) Assert.IsType<InvalidOperationException>(ex);
    }

    // ── 결함 20 ─────────────────────────────────────────────────────

    [Fact(DisplayName = "결함 20 대표 직권 — 자리마다 이력 한 줄씩 적고 결재를 끝까지 마친 뒤 업무 문서에 반영")]
    public async Task OwnerOverride_FinishesAllSeats()
    {
        var db = new ScriptDb(Doc("overtime", seq: 1));
        var result = await Override(db, "OWNER");
        Assert.True(result.IsFinalApproved);
        Assert.Equal(new[] { "1:1:BOSS:부장공석 — 직권결재(퇴사)", "2:0::" },
            db.Writes.Where(w => w.Sql.Contains("approval_history", StringComparison.Ordinal))
                .Select(w => $"{w.Ps["SeqNo"]}:{w.Ps["IsDelegated"]}:{w.Ps["OriginalApproverId"]}:{w.Ps["Comment"]}"));
        db.AssertOrder("INSERT INTO approval_history", "current_seq = total_lines", "UPDATE overtime SET status='approved'");
        Assert.Equal(1, db.Commits);
    }

    [Theory(DisplayName = "결함 20 권한 확인 — 권한 없으면 거절, 권한자는 마지막 자리 거절, 보통 승인으로는 대표도 남의 차례를 못 넘김")]
    [InlineData("OTHER", true, 1)]
    [InlineData("HOLDER", true, 2)]
    [InlineData("OWNER", false, 1)]
    public async Task Override_Refused(string who, bool byOverride, int seq)
    {
        var db = new ScriptDb(Doc("overtime", seq));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new ApprovalService(db, Mock.Of<IAuditService>())
            .ProcessAsync("A", new ProcessApprovalRequest { Action = "approved", Override = byOverride }, "T", who, "x"));
        Assert.Empty(db.Writes);
    }

    [Fact(DisplayName = "결함 20 직권 결재 권한자 — 지금 자리 한 줄만 적고 다음 차례로, 업무 문서는 안 바뀜")]
    public async Task HolderOverride_OneSeat()
    {
        var db = new ScriptDb(Doc("overtime", seq: 1));
        Assert.False((await Override(db, "HOLDER")).IsFinalApproved);
        Assert.Single(db.Writes, w => w.Sql.Contains("approval_history", StringComparison.Ordinal));
        Assert.Contains(db.Writes, w => w.Sql.Contains("current_seq = current_seq + 1", StringComparison.Ordinal));
        Assert.DoesNotContain(db.Writes, w => w.Sql.Contains("UPDATE overtime", StringComparison.Ordinal));
    }

    [Theory(DisplayName = "결함 20 권한 확인 — 급여명세서")]
    [InlineData("HOLDER", 1, false)]
    [InlineData("HOLDER", 2, false)]
    [InlineData("PAYHOLDER", 1, true)]
    public async Task Payslip_Override(string who, int seq, bool passes)
    {
        foreach (var action in new[] { "approved", "rejected" })
        {
            var db = new ScriptDb(Doc("payslip", seq));
            var ex = await Record.ExceptionAsync(() => new ApprovalService(db, Mock.Of<IAuditService>())
                .ProcessAsync("A", new ProcessApprovalRequest { Action = action, Comment = "까닭", Override = true }, "T", who, "x"));
            if (passes) { Assert.Null(ex); Assert.Equal(1, db.Commits); continue; }
            Assert.Equal("급여명세서는 「급여」 조회 권한이 있어야 대신 결재할 수 있습니다. 대표님께 요청해 주세요.", Assert.IsType<InvalidOperationException>(ex).Message);
            Assert.Empty(db.Writes);
        }
    }

    [Theory(DisplayName = "결함 20 자기가 올린 문서 — 직권은 거절, 자기 차례의 보통 승인과 대표의 직권은 됨")]
    [InlineData("HOLDER", true, "approved", false)]
    [InlineData("HOLDER", true, "rejected", false)]
    [InlineData("BOSS", false, "approved", true)]
    [InlineData("OWNER", true, "approved", true)]
    public async Task OwnDocument_Override(string who, bool byOverride, string action, bool passes)
    {
        var db = new ScriptDb(Doc("overtime", seq: 1, requester: who));
        var ex = await Record.ExceptionAsync(() => new ApprovalService(db, Mock.Of<IAuditService>())
            .ProcessAsync("A", new ProcessApprovalRequest { Action = action, Comment = "까닭", Override = byOverride }, "T", who, "x"));
        if (passes) { Assert.Null(ex); return; }
        Assert.Equal("본인이 올린 문서는 직권으로 처리할 수 없습니다. 결재 차례를 기다리거나 대표님께 요청해 주세요.", Assert.IsType<InvalidOperationException>(ex).Message);
        Assert.Empty(db.Writes);
    }

    [Theory(DisplayName = "결함 20 직권 거절 글의 차례 — 급여 → 본인 문서 → 마지막 자리")]
    [InlineData("payslip", "HOLDER", "급여명세서는")]
    [InlineData("payslip", "PAYHOLDER", "본인이 올린 문서는")]
    [InlineData("overtime", "HOLDER", "본인이 올린 문서는")]
    public async Task Override_RefusalOrder(string docType, string who, string starts)
    {
        var db = new ScriptDb(Doc(docType, seq: 2, requester: who));   // 셋에 모두 걸리는 문서
        Assert.StartsWith(starts, (await Assert.ThrowsAsync<InvalidOperationException>(() => Override(db, who))).Message);
    }

    // ── 결함 21 ─────────────────────────────────────────────────────

    [Theory(DisplayName = "결함 21 초근 화면 처리 — 결재 문서를 먼저 닫고, 초근이 이미 처리됐으면 결재도 되돌림")]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public async Task OvertimeScreen_ClosesApprovalFirst(int overtimeRows, bool saved)
    {
        var db = new ScriptDb(_ => null, sql => sql.Contains("UPDATE overtime", StringComparison.Ordinal) ? overtimeRows : 1);
        Assert.Equal(saved, await new HrService(db).ApproveOvertimeAsync("R", "T", "approved", default, "BOSS", "부장"));
        db.AssertOrder("UPDATE approval_documents", "INSERT INTO approval_history", "UPDATE overtime");
        Assert.Equal(saved ? (1, 0) : (0, 1), (db.Commits, db.Rollbacks));
    }

    // ── 결함 25 ─────────────────────────────────────────────────────

    [Theory(DisplayName = "결함 25 수리 — 결재가 끝난 사직서만. 계정 없는 사원도 완료, 이미 퇴사한 사원은 다시 퇴사시키지 않음")]
    [InlineData("pending", false, false, false)]
    [InlineData("draft", false, false, false)]
    [InlineData("rejected", false, false, false)]
    [InlineData("approved", false, true, true)]
    [InlineData("approved", true, true, false)]
    public async Task Accept_ByStatus(string status, bool alreadyResigned, bool completes, bool callsResign)
    {
        var employees = new Mock<IEmployeeService>();   // ResignAsync 는 거짓(닫을 계정 없음)을 돌려준다
        var db = new ScriptDb(sql =>
            sql.Contains("FROM resignation_letters", StringComparison.Ordinal) ? Row(("ResignationId", "R"), ("EmployeeId", "E"), ("Status", status))
            : sql.Contains("is_resigned AS IsResigned", StringComparison.Ordinal) ? Row(("IsResigned", alreadyResigned), ("ResignDate", Day))
            : null);
        var ex = await Record.ExceptionAsync(() => new ResignationService(db, employees.Object)
            .AcceptAsync("R", new AcceptResignationRequest { ActualDate = Day }, "T", "BOSS"));
        Assert.Equal(completes, ex is null);
        Assert.Equal(completes ? 1 : 0, db.Writes.Count(w => w.Sql.Contains("SET status = 'completed'", StringComparison.Ordinal)));
        employees.Verify(e => e.ResignAsync("T", "E", Day, It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Exactly(callsResign ? 1 : 0));
    }

    /// <summary>칸 끝에 걸리는 이모지 셋: 두 조각짜리, 여러 자가 한 글자로 보이는 가족, 피부색이 붙은 손.</summary>
    public static TheoryData<string, string> LongReasons => new()
    {
        { new string('가', 80), new string('가', 80) },
        { new string('가', 81), new string('가', 80) },
        { new string('가', 79) + "\U0001F600끝", new string('가', 79) + "\U0001F600" },
        { new string('가', 78) + "\U0001F468\u200D\U0001F469\u200D\U0001F467끝", new string('가', 78) },
        { new string('가', 79) + "\U0001F44D\U0001F3FD끝", new string('가', 79) },
    };

    [Theory(DisplayName = "결함 25 긴 사직 사유 — 사원 표에는 80자까지만 넘기고, 이모지를 반으로 자르지 않음")]
    [MemberData(nameof(LongReasons))]
    public async Task Accept_LongReason_Truncated(string reason, string expected)
    {
        var employees = new Mock<IEmployeeService>();
        var db = new ScriptDb(sql =>
            sql.Contains("FROM resignation_letters", StringComparison.Ordinal) ? Row(("ResignationId", "R"), ("EmployeeId", "E"), ("Status", "approved"), ("Reason", reason))
            : sql.Contains("is_resigned AS IsResigned", StringComparison.Ordinal) ? Row(("IsResigned", false), ("ResignDate", Day))
            : null);
        await new ResignationService(db, employees.Object).AcceptAsync("R", new AcceptResignationRequest { ActualDate = Day }, "T", "BOSS");
        employees.Verify(e => e.ResignAsync("T", "E", Day, expected, It.IsAny<CancellationToken>()), Times.Once);
    }

    // ── 도우미 ──────────────────────────────────────────────────────

    private static Task<ProcessApprovalResult> Approve(ScriptDb db, string who)
        => new ApprovalService(db, Mock.Of<IAuditService>()).ProcessAsync("A", new ProcessApprovalRequest { Action = "approved" }, "T", who, "부장");

    private static Task<ProcessApprovalResult> Override(ScriptDb db, string who)
        => new ApprovalService(db, Mock.Of<IAuditService>())
            .ProcessAsync("A", new ProcessApprovalRequest { Action = "approved", Override = true }, "T", who, "누른 사람");

    /// <summary>두 단계 결재 문서. 지금 차례의 결재자는 BOSS(퇴사), 마지막은 OWNER(대표). HOLDER 는 직권 권한자, PAYHOLDER 는 「급여」 조회까지 있는 직권 권한자.</summary>
    private static Func<string, DataTable?> Doc(string docType, int seq, string requester = "E") => sql =>
    {
        bool Has(string s) => sql.Contains(s, StringComparison.Ordinal);
        if (Has("total_lines AS TotalLines, doc_type"))
            return Row(("Status", "pending"), ("CurrentSeq", seq), ("TotalLines", 2), ("DocType", docType), ("RefId", "R"), ("Title", "t"), ("RequesterId", requester), ("RequestedAt", RequestedAt));
        if (Has("AS AwayReason"))
        {
            var t = Row(("SeqNo", 1), ("ApproverId", "BOSS"), ("RoleName", "부장"), ("AwayReason", "퇴사"));
            t.Rows.Add(2, "OWNER", "대표이사", DBNull.Value);
            return t;
        }
        if (Has("AS DelegateActive")) return Row(("ApproverId", "BOSS"), ("DelegateId", ""), ("DelegateActive", false));
        if (Has("SELECT u.is_parent")) return ScriptDb.Who switch { "OWNER" => Row(("p", 1)), _ => Row(("p", 0)) };
        if (Has("APPROVAL_OVERRIDE")) return Row(("n", ScriptDb.Who is "HOLDER" or "PAYHOLDER" ? 1 : 0));
        if (Has("'PAYROLL'")) return Row(("n", ScriptDb.Who == "PAYHOLDER" ? 1 : 0));
        return null;
    };

    private static Func<string, DataTable?> ExpenseDoc(int seq) => sql =>
    {
        if (sql.Contains("AS PaymentMethod", StringComparison.Ordinal))
            return Row(("ExpenseDate", Day), ("EmployeeId", "E"), ("Category", "식대"), ("Description", "점심"),
                ("Amount", 11_000m), ("VatAmount", 0m), ("PaymentMethod", "personal"));
        if (sql.Contains("SELECT request_date FROM hr_expense_requests", StringComparison.Ordinal)) return Row(("d", Day));
        if (sql.Contains("SELECT employee_id FROM hr_expense_requests", StringComparison.Ordinal)) return Row(("e", "E"));
        return Doc("expense", seq)(sql);
    };

    private static DataTable Row(params (string Name, object Value)[] row)
    {
        var t = new DataTable();
        foreach (var (name, value) in row) t.Columns.Add(name, value.GetType());
        t.Rows.Add(row.Select(c => c.Value).ToArray());
        return t;
    }

    /// <summary>정해 준 읽기에만 답하고(나머지는 0줄), 쓰기 · 저장 · 되돌림을 적어 두는 가짜 연결.</summary>
    internal sealed class ScriptDb(Func<string, DataTable?> answer, Func<string, int>? rowsOf = null) : DbConnection
    {
        private static readonly AsyncLocal<string?> Asking = new();
        /// <summary>지금 읽기가 묻는 사원 번호(<c>@EmployeeId</c>).</summary>
        public static string? Who => Asking.Value;

        private static readonly AsyncLocal<string?> AskingSource = new();
        /// <summary>지금 읽기가 찾는 분개의 이름표(<c>@SourceType</c>).</summary>
        public static string? Source => AskingSource.Value;

        /// <summary>지금까지 읽기가 물은 거래명세서 번호(<c>@DeliveryId</c>).</summary>
        public List<string?> AskedDeliveries { get; } = new();

        public int Commits { get; private set; }
        public int Rollbacks { get; private set; }
        public List<(string Sql, bool InTx, Dictionary<string, object?> Ps)> Writes { get; } = new();

        /// <summary>적힌 문장 가운데 이 글들이 이 차례로 나오는가.</summary>
        public void AssertOrder(params string[] parts)
        {
            var at = parts.Select(p => Writes.FindIndex(w => w.Sql.Contains(p, StringComparison.Ordinal))).ToArray();
            Assert.True(at.All(i => i >= 0) && at.SequenceEqual(at.Order()),
                $"차례가 다르다: {string.Join(" → ", parts.Zip(at, (p, i) => $"{p}[{i}]"))}");
        }

        private DataTable Answer(DbCommand cmd)
        {
            Asking.Value = cmd.Parameters.Contains("EmployeeId") ? cmd.Parameters["EmployeeId"].Value as string : null;
            AskingSource.Value = cmd.Parameters.Contains("SourceType") ? cmd.Parameters["SourceType"].Value as string : null;
            if (cmd.Parameters.Contains("DeliveryId")) AskedDeliveries.Add(cmd.Parameters["DeliveryId"].Value as string);
            // 분개 줄을 다시 더해 보는 읽기 — 한 줄이 꼭 돌아와야 한다. 합이 맞는지는 DB 시험이 본다.
            if (cmd.CommandText.Contains("SUM(debit_amount)", StringComparison.Ordinal)) return Row(("d", 0m), ("c", 0m));
            return answer(cmd.CommandText) ?? new DataTable { Columns = { "none" } };
        }

        [AllowNull] public override string ConnectionString { get; set; } = "fake";
        public override string Database => "fake";
        public override string DataSource => "fake";
        public override string ServerVersion => "0";
        public override ConnectionState State => ConnectionState.Open;
        public override void ChangeDatabase(string databaseName) { }
        public override void Close() { }
        public override void Open() { }
        protected override DbTransaction BeginDbTransaction(IsolationLevel il) => new Tx(this);
        protected override DbCommand CreateDbCommand() => new Cmd(this);

        private sealed class Tx(ScriptDb db) : DbTransaction
        {
            private bool _done;
            public override IsolationLevel IsolationLevel => IsolationLevel.RepeatableRead;
            protected override DbConnection? DbConnection => _done ? null : db;
            public override void Commit() { _done = true; db.Commits++; }
            public override void Rollback() { _done = true; db.Rollbacks++; }
        }

        private sealed class Cmd(ScriptDb db) : DbCommand
        {
            private readonly MySqlCommand _parameters = new();   // 매개변수 모음은 연결 없이 만들 수 있는 진짜 것을 빌려 쓴다
            [AllowNull] public override string CommandText { get; set; } = string.Empty;
            public override int CommandTimeout { get; set; }
            public override CommandType CommandType { get; set; } = CommandType.Text;
            public override bool DesignTimeVisible { get; set; }
            public override UpdateRowSource UpdatedRowSource { get; set; }
            protected override DbConnection? DbConnection { get; set; } = db;
            protected override DbParameterCollection DbParameterCollection => _parameters.Parameters;
            protected override DbTransaction? DbTransaction { get; set; }
            public override void Cancel() { }
            public override void Prepare() { }
            protected override DbParameter CreateDbParameter() => new MySqlParameter();
            public override int ExecuteNonQuery()
            {
                db.Writes.Add((CommandText, DbTransaction is not null,
                    _parameters.Parameters.Cast<MySqlParameter>().ToDictionary(p => p.ParameterName, p => p.Value is DBNull ? null : p.Value)));
                return db.RowsOf(CommandText);
            }
            public override object? ExecuteScalar()
            {
                var t = db.Answer(this);
                return t.Rows.Count == 0 ? null : t.Rows[0][0];
            }
            protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => db.Answer(this).CreateDataReader();
        }

        private int RowsOf(string sql) => rowsOf?.Invoke(sql) ?? 1;
    }
}
