using System.Text.Json;
using Dapper;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Infrastructure.Security;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261230 결함 70 · 72 · 74 · 75 — 근태 표시 · 연차 신청 · 계약서 무효를 출하 DDL 로 만든 격리 DB 에서 실물 서비스로 잰다.
/// </summary>
[Collection("DeviceAndKeyGate")]
public sealed partial class LeaveAttendanceContractDbGateTests : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private readonly LegacyBalanceMatchDbFixture _fx;
    public LeaveAttendanceContractDbGateTests(LegacyBalanceMatchDbFixture fx) => _fx = fx;

    // ── 결함 75 계약서 무효 · 회사명 ─────────────────────────────────

    [Fact(DisplayName = "결함 75 서명을 무효로 하면 이어진 계약서도 무효 · 서명 이력은 남고 · 다른 계약과 다른 회사 계약은 그대로")]
    public async Task 서명무효하면_계약서도_무효()
    {
        await using var db = await OpenAsync(nameof(서명무효하면_계약서도_무효));
        if (db is null) return;
        var a = await NewCompanyAsync(db, "가나상사");
        var b = await NewCompanyAsync(db, "다라상사");
        var (contract, sign) = await SignedContractAsync(db, a);
        var (another, _) = await SignedContractAsync(db, a);
        var (foreign, foreignSign) = await SignedContractAsync(db, b);

        await ESign(db).VoidAsync(sign, a.T, a.User, "조건을 잘못 적음");

        Assert.Equal("voided", await ContractStatusAsync(db, contract));
        Assert.Equal("signed", await ContractStatusAsync(db, another));
        Assert.Equal("signed", await ContractStatusAsync(db, foreign));
        Assert.Equal((1, "조건을 잘못 적음", a.User), await db.QuerySingleAsync<(int, string, string)>(
            "SELECT is_void, void_reason, voided_by FROM esign_records WHERE esign_id = @Id", new { Id = sign }));
        Assert.True((await ESign(db).GetListAsync(a.T, null, null, true, null, null)).Single(r => r.EsignId == sign).IsVoid);

        // 다른 회사의 서명 번호로는 아무것도 안 바뀐다. 두 번 무효로 하면 이미 처리됐다고 알린다.
        await Assert.ThrowsAsync<InvalidOperationException>(() => ESign(db).VoidAsync(foreignSign, a.T, a.User, "남의 것"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ESign(db).VoidAsync(sign, a.T, a.User, "또"));
        Assert.Equal("signed", await ContractStatusAsync(db, foreign));
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT is_void FROM esign_records WHERE esign_id = @Id", new { Id = foreignSign }));
    }

    [Fact(DisplayName = "결함 75 근로계약이 아닌 서명을 무효로 하면 계약서는 안 바뀐다")]
    public async Task 근로계약이_아닌_서명은_계약서를_안바꾼다()
    {
        await using var db = await OpenAsync(nameof(근로계약이_아닌_서명은_계약서를_안바꾼다));
        if (db is null) return;
        var a = await NewCompanyAsync(db, "가나상사");
        var (contract, sign) = await SignedContractAsync(db, a);
        await db.ExecuteAsync("UPDATE esign_records SET document_type = 'nda' WHERE esign_id = @Id", new { Id = sign });

        await ESign(db).VoidAsync(sign, a.T, a.User, "서약서 다시 받음");
        Assert.Equal("signed", await ContractStatusAsync(db, contract));
        Assert.Equal("signed", await StatusSeenAsync(db, a, contract));
    }

    [Fact(DisplayName = "결함 75 옛 자료(서명만 무효) — 목록 · 상세 · 메신저에서 「무효」로 보이고 상태로 골라도 맞으며, 표는 안 바뀐다")]
    public async Task 옛_무효서명의_계약서도_무효로_보인다()
    {
        await using var db = await OpenAsync(nameof(옛_무효서명의_계약서도_무효로_보인다));
        if (db is null) return;
        var a = await NewCompanyAsync(db, "가나상사");
        var (old, oldSign) = await SignedContractAsync(db, a);
        var (live, _) = await SignedContractAsync(db, a);
        await db.ExecuteAsync("UPDATE esign_records SET is_void = 1 WHERE esign_id = @Id", new { Id = oldSign });

        Assert.Equal("voided", await StatusSeenAsync(db, a, old));
        Assert.Equal("signed", await StatusSeenAsync(db, a, live));
        Assert.Equal(new[] { old }, (await Labor(db).GetListAsync(a.T, null, "voided", true, null)).Select(c => c.ContractId));
        Assert.Equal(new[] { live }, (await Labor(db).GetListAsync(a.T, null, "signed", true, null)).Select(c => c.ContractId));
        Assert.Equal(2, (await Labor(db).GetListAsync(a.T, null, null, false, a.Emp)).Count);

        var docs = await new ChatService(db, Mock.Of<IChatFileStore>()).GetAttachableDocsAsync(a.T, a.Emp, "contract");
        Assert.Equal("voided", docs.Single(d => d.RefId == old).Status);
        Assert.Equal("signed", docs.Single(d => d.RefId == live).Status);
        Assert.Equal("signed", await ContractStatusAsync(db, old));
    }

    [Fact(DisplayName = "결함 75 계약서 목록과 상세에 회사 이름이 실린다(회사정보의 이름 · 비어 있으면 빈 값)")]
    public async Task 계약서에_회사명()
    {
        await using var db = await OpenAsync(nameof(계약서에_회사명));
        if (db is null) return;
        var a = await NewCompanyAsync(db, "가나상사");
        var b = await NewCompanyAsync(db, " ");
        var (contract, _) = await SignedContractAsync(db, a);
        var (noName, _) = await SignedContractAsync(db, b);

        static string? Name(object? dto) => JsonSerializer.SerializeToElement(dto).TryGetProperty("CompanyName", out var v) ? v.GetString() : "칸 없음";
        Assert.Equal("가나상사", Name(await Labor(db).GetAsync(contract, a.T)));
        Assert.Equal("가나상사", Name((await Labor(db).GetListAsync(a.T, null, null, true, null)).Single()));
        Assert.Null(Name(await Labor(db).GetAsync(noName, b.T)));
    }

    // ── 결함 74 반차 ────────────────────────────────────────────────

    [Theory(DisplayName = "결함 74 서버가 반차와 소수 일수를 거절하고 신청을 안 남긴다")]
    [InlineData("half", 1.0)]
    [InlineData("half", 0.5)]
    [InlineData(" HALF ", 1.0)]
    [InlineData("annual", 0.5)]
    [InlineData("annual", 1.5)]
    [InlineData("sick", 2.5)]
    public async Task 서버가_반일을_거절(string type, double days)
    {
        await using var db = await OpenAsync(nameof(서버가_반일을_거절));
        if (db is null) return;
        var a = await NewCompanyAsync(db, "가나상사");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Leave(db).CreateAsync(a.T, Request(a, (decimal)days, type)));
        Assert.Contains("1일 단위", ex.Message);
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM leave_requests WHERE tenant_id = @T", new { a.T }));
    }

    [Theory(DisplayName = "연차 신청 — 한 번에 99일까지 되고, 100일과 거꾸로 된 날짜는 화면과 같은 글로 거절하며 신청을 안 남긴다")]
    [InlineData(99.0, "2026-12-01", "2027-06-01", true)]
    [InlineData(100.0, "2026-12-01", "2027-06-01", false)]
    [InlineData(1.0, "2026-12-01", "2026-12-01", true)]
    [InlineData(1.0, "2026-12-02", "2026-12-01", false)]
    public async Task 서버가_일수와_날짜를_확인(double days, string start, string end, bool ok)
    {
        await using var db = await OpenAsync(nameof(서버가_일수와_날짜를_확인));
        if (db is null) return;
        var a = await NewCompanyAsync(db, "가나상사");
        var request = Request(a, (decimal)days);
        (request.StartDate, request.EndDate) = (DateTime.Parse(start), DateTime.Parse(end));

        var ex = await Record.ExceptionAsync(() => Leave(db).CreateAsync(a.T, request));
        Assert.Equal(HitPan.Web.Helpers.LeaveRule.Problem(request.StartDate, request.EndDate, request.LeaveDays), ex?.Message);
        Assert.Equal(ok, ex is null);
        Assert.Equal(ok ? (decimal?)days : null,
            await db.ExecuteScalarAsync<decimal?>("SELECT leave_days FROM leave_requests WHERE tenant_id = @T", new { a.T }));
    }

    [Fact(DisplayName = "결함 74 옛 반차 기록은 그대로 읽힌다")]
    public async Task 옛_반차기록은_그대로_읽힌다()
    {
        await using var db = await OpenAsync(nameof(옛_반차기록은_그대로_읽힌다));
        if (db is null) return;
        var a = await NewCompanyAsync(db, "가나상사");
        await db.ExecuteAsync("""
            INSERT INTO leave_requests (request_id, tenant_id, employee_id, leave_type, leave_days, start_date, end_date, status)
            VALUES (UUID(), @T, @Emp, 'half', 0.5, '2026-05-04', '2026-05-04', 'approved')
            """, new { a.T, a.Emp });
        var row = Assert.Single(await Leave(db).GetListAsync(a.T, null, true, null));
        Assert.Equal(("half", 0.5m), (row.LeaveType, row.LeaveDays));
    }

    // ── 결함 72 연차 일수 ───────────────────────────────────────────

    [Fact(DisplayName = "결함 72 사람이 고친 일수가 그대로 저장되고, 승인하면 그만큼 · 반려하면 0일이 줄어든다")]
    public async Task 고친_일수가_저장되고_반려하면_남은일수_그대로()
    {
        await using var db = await OpenAsync(nameof(고친_일수가_저장되고_반려하면_남은일수_그대로));
        if (db is null) return;
        var a = await NewCompanyAsync(db, "가나상사");
        Task<decimal> Used() => db.ExecuteScalarAsync<decimal>("SELECT annual_leave_used FROM employees WHERE employee_id = @Emp", new { a.Emp });

        var id = await Leave(db).CreateAsync(a.T, Request(a, 13m));   // 12-01 ~ 12-18 은 평일 14일, 공휴일이 있어 13일로 고침
        Assert.Equal(13m, await db.ExecuteScalarAsync<decimal>("SELECT leave_days FROM leave_requests WHERE request_id = @Id", new { Id = id }));
        Assert.True(await Leave(db).RejectAsync(a.T, a.User, new ApproveLeaveRequest { RequestId = id, RejectReason = "일정" }));
        Assert.Equal(0m, await Used());

        var again = await Leave(db).CreateAsync(a.T, Request(a, 13m));
        Assert.True(await Leave(db).ApproveAsync(a.T, a.User, new ApproveLeaveRequest { RequestId = again }));
        Assert.Equal(13m, await Used());
    }

    // ── 결함 70 지각 · 결근 ─────────────────────────────────────────

    [Fact(DisplayName = "결함 70 결근으로 적힌 날(출근 시각 빈칸) — 본인이 출근하면 그 줄이 채워지고 줄은 하나, 두 번째 출근은 막힌다")]
    public async Task 결근표시뒤_출근하면_채워진다()
    {
        await using var db = await OpenAsync(nameof(결근표시뒤_출근하면_채워진다));
        if (db is null) return;
        var a = await NewCompanyAsync(db, "가나상사");
        var id = await EmptyRowAsync(db, a);

        // 출근 전 퇴근은 없는 기록과 같다(빈 출근 시각을 읽다 멈추지 않는다).
        Assert.Contains("출근 기록이 없", (await Assert.ThrowsAsync<InvalidOperationException>(() => Hr(db).CheckOutAsync(a.T, a.Emp))).Message);

        Assert.Equal(id, await Hr(db).CheckInAsync(a.T, a.Emp, new CheckInOutRequest { Memo = "늦게 옴" }));
        var row = Assert.Single(await Hr(db).GetAttendanceAsync(a.T, null, null, null, true, null));
        Assert.NotNull(row.CheckIn);
        Assert.Equal(("absent", "늦게 옴"), (row.Status, row.Memo));   // 표시는 사람이 바꾼다
        Assert.Contains("이미 출근", (await Assert.ThrowsAsync<InvalidOperationException>(() => Hr(db).CheckInAsync(a.T, a.Emp, new CheckInOutRequest()))).Message);

        await Hr(db).CheckOutAsync(a.T, a.Emp);
        Assert.NotNull((await Hr(db).GetAttendanceAsync(a.T, null, null, null, true, null)).Single().CheckOut);
    }

    // ── 도우미 ──────────────────────────────────────────────────────

    private sealed record Company(string T, string User, string Emp);

    private async Task<MySqlConnection?> OpenAsync(string gate)
    {
        if (!_fx.Available) { DbGateEnvironment.SkipOrFail(gate); return null; }
        var db = new MySqlConnection(_fx.DbConnString());
        await db.OpenAsync();
        return db;
    }

    private static async Task<Company> NewCompanyAsync(MySqlConnection db, string name)
    {
        var c = new Company(Guid.NewGuid().ToString(), Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
        await db.ExecuteAsync("INSERT INTO local_company (tenant_id, tenant_code, company_name) VALUES (@T, @Code, @Name)",
            new { c.T, Code = c.T[..18], Name = name });
        await db.ExecuteAsync("""
            INSERT INTO users (user_id, tenant_id, email, password_hash, user_name, role, is_parent, is_active, created_at, updated_at)
            VALUES (@User, @T, @User, 'x', '대표', 'tenant_user', 1, 1, NOW(6), NOW(6))
            """, c);
        await db.ExecuteAsync("""
            INSERT INTO employees (employee_id, tenant_id, emp_no, emp_name, emp_type, join_date, is_active, created_at, updated_at, annual_leave_total)
            VALUES (@Emp, @T, @No, '직원', 'regular', '2024-01-01', 1, NOW(6), NOW(6), 12)
            """, new { c.Emp, c.T, No = c.Emp[..12] });
        return c;
    }

    private static async Task<(string Contract, string Sign)> SignedContractAsync(MySqlConnection db, Company c)
    {
        var (contract, sign) = (Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
        await db.ExecuteAsync("""
            INSERT INTO esign_records (esign_id, tenant_id, user_id, document_type, document_id, document_hash, provider, signer_name)
            VALUES (@Sign, @T, @User, 'labor_contract', @Contract, 'h', 'handwritten', '직원');
            INSERT INTO labor_contracts (contract_id, tenant_id, employee_id, employee_name, start_date, salary_amount, status, signed_at, esign_id, created_by)
            VALUES (@Contract, @T, @Emp, '직원', '2026-12-01', 3000000, 'signed', NOW(6), @Sign, @User);
            """, new { Sign = sign, Contract = contract, c.T, c.User, c.Emp });
        return (contract, sign);
    }

    private static async Task<string> EmptyRowAsync(MySqlConnection db, Company c, string status = "absent")
    {
        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync("INSERT INTO attendance (attendance_id, tenant_id, employee_id, work_date, status) VALUES (@Id, @T, @Emp, @Day, @S)",
            new { Id = id, c.T, c.Emp, Day = DateTime.Today, S = status });
        return id;
    }

    private static CreateLeaveRequest Request(Company c, decimal days, string type = "annual") => new()
    {
        EmployeeId = c.Emp, LeaveType = type, LeaveDays = days,
        StartDate = new DateTime(2026, 12, 1), EndDate = new DateTime(2026, 12, 18), Reason = "여행"
    };

    private static HrService Hr(MySqlConnection db) => new(db);
    private static LeaveRequestService Leave(MySqlConnection db) => new(db, Mock.Of<INotificationService>());
    private static LaborContractService Labor(MySqlConnection db) => new(db, Mock.Of<IAuditService>());
    private static ESignatureService ESign(MySqlConnection db) => new(db, Mock.Of<IAuditService>(), Mock.Of<IEncryptionService>());

    private static Task<string?> ContractStatusAsync(MySqlConnection db, string id) =>
        db.ExecuteScalarAsync<string?>("SELECT status FROM labor_contracts WHERE contract_id = @Id", new { Id = id });

    /// <summary>화면이 받는 상태 — 목록과 상세가 같아야 한다.</summary>
    private static async Task<string> StatusSeenAsync(MySqlConnection db, Company c, string id)
    {
        var one = (await Labor(db).GetAsync(id, c.T))!.Status;
        Assert.Equal(one, (await Labor(db).GetListAsync(c.T, null, null, true, null)).Single(x => x.ContractId == id).Status);
        return one;
    }
}
