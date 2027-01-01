using System.Security.Claims;
using Dapper;
using HitPan.API.Controllers;
using HitPan.Application.DTOs.Approval;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결함 71 — 경비 영수증. 백업 → 복원은 ExpenseReceiptBackupGateDbTests.</summary>
public sealed partial class ApprovalLinkDbTests
{
    private static readonly byte[] Jpg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 9];

    [Fact(DisplayName = "영수증_올리면_결재자가_본다 — 본인 · 결재자 · 위임자 · 대표 · 「회계」 조회만 되고 남은 403, 처리된 뒤에도 같다")]
    public async Task Receipt_WhoCanView()
    {
        await using var db = await OpenAsync(nameof(Receipt_WhoCanView));
        if (db is null) return;
        var w = await NewWorldAsync(db, "expense");
        var delegated = await InsertEmployeeAsync(db, w.T, "위임자", account: true);
        var (id, approvalId) = await SubmitExpenseAsync(db, w, 11_000m);
        Assert.Null((await Approval(db).GetDetailForViewerAsync(approvalId, w.T, w.Boss))!.ReceiptSource);

        Assert.Equal(200, await UploadAsync(db, w, w.Emp, "hr", id, "점심.jpg", Jpg));
        for (var step = 0; step < 2; step++)
        {
            foreach (var who in new[] { w.Emp, w.Boss, w.Owner }) Assert.Equal(200, await ViewAsync(db, w, who, "hr", id));
            foreach (var who in new[] { w.Other, delegated, "unknown", null }) Assert.Equal(403, await ViewAsync(db, w, who, "hr", id));
            Assert.Equal(200, await ViewAsync(db, w, w.Other, "hr", id, "view"));
            if (step == 0)
            {
                Assert.Equal("hr", (await Approval(db).GetDetailForViewerAsync(approvalId, w.T, w.Boss))!.ReceiptSource);
                await ProcessAsync(db, w, approvalId, w.Boss, "approved");
                await ProcessAsync(db, w, approvalId, w.Owner, "approved");
            }
        }

        // 위임은 기간 안에서만
        const string delegateSql = "UPDATE approval_doc_lines SET delegate_id = @D, delegate_start = CURDATE() + INTERVAL @From DAY, delegate_end = CURDATE() + INTERVAL @To DAY WHERE tenant_id = @T AND seq_no = 1";
        await db.ExecuteAsync(delegateSql, new { D = delegated, w.T, From = -1, To = 1 });
        Assert.Equal(200, await ViewAsync(db, w, delegated, "hr", id));
        await db.ExecuteAsync(delegateSql, new { D = delegated, w.T, From = -3, To = -1 });
        Assert.Equal(403, await ViewAsync(db, w, delegated, "hr", id));

        // 결재선에서 빠져도 이미 결재한 사람은 본다
        await db.ExecuteAsync("DELETE FROM approval_doc_lines WHERE tenant_id = @T", new { w.T });
        Assert.Equal(200, await ViewAsync(db, w, w.Boss, "hr", id));
    }

    [Fact(DisplayName = "다른회사_영수증은_404 — 대표가 불러도 같고, 올리기 · 지우기도 404. 없는 종류와 없는 영수증도 404")]
    public async Task Receipt_OtherCompany_NotFound()
    {
        await using var db = await OpenAsync(nameof(Receipt_OtherCompany_NotFound));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        var x = await NewWorldAsync(db);
        var id = await InsertExpenseRequestAsync(db, w, 1_000m);
        Assert.Equal(404, await ViewAsync(db, w, w.Emp, "hr", id));   // 아직 안 올림
        await UploadAsync(db, w, w.Emp, "hr", id, "a.jpg", Jpg);

        Assert.Equal(404, await ViewAsync(db, x, x.Owner, "hr", id, "update"));
        Assert.Equal(404, await UploadAsync(db, x, x.Owner, "hr", id, "b.jpg", Jpg, "update"));
        Assert.Equal(404, await DeleteReceiptAsync(db, x, x.Owner, "hr", id, "update"));
        foreach (var source in new[] { "acc", "etc" }) Assert.Equal(404, await ViewAsync(db, w, w.Emp, source, id));
        Assert.Equal("a.jpg", await db.ExecuteScalarAsync<string>("SELECT original_name FROM expense_receipts WHERE expense_id = @Id", new { Id = id }));
    }

    [Fact(DisplayName = "직원 경비는 본인만, 회계 경비는 「회계」 수정 권한만 올리고 바꾸고 지운다. 한 건에 한 장이다")]
    public async Task Receipt_WhoCanChange()
    {
        await using var db = await OpenAsync(nameof(Receipt_WhoCanChange));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        var hr = await InsertExpenseRequestAsync(db, w, 1_000m);
        var acc = await InsertAccountingExpenseAsync(db, w);
        foreach (var who in new[] { w.Other, w.Boss, w.Owner }) Assert.Equal(403, await UploadAsync(db, w, who, "hr", hr, "a.jpg", Jpg, "update"));
        Assert.Equal(403, await UploadAsync(db, w, w.Emp, "acc", acc, "a.jpg", Jpg));
        Assert.Equal(403, await UploadAsync(db, w, w.Emp, "acc", acc, "a.jpg", Jpg, "view"));
        Assert.Equal(0, await ReceiptCountAsync(db, w));

        Assert.Equal(200, await UploadAsync(db, w, w.Emp, "hr", hr, "a.jpg", Jpg));
        Assert.Equal(200, await UploadAsync(db, w, w.Emp, "hr", hr, @"C:\사진\b.png", Png));
        Assert.Equal(200, await UploadAsync(db, w, w.Other, "acc", acc, "c.pdf", "%PDF-1.4"u8.ToArray(), "update"));
        Assert.Equal(2, await ReceiptCountAsync(db, w));

        var controller = Receipts(db, w, w.Emp, null);
        var file = Assert.IsType<FileContentResult>(await controller.Get("hr", hr, default));
        Assert.Equal(("b.png", "image/png"), (file.FileDownloadName, file.ContentType));
        Assert.Equal(Png, file.FileContents);
        Assert.Equal(("nosniff", "no-store"), (controller.Response.Headers["X-Content-Type-Options"].ToString(), controller.Response.Headers["Cache-Control"].ToString()));

        Assert.Equal(403, await DeleteReceiptAsync(db, w, w.Other, "hr", hr, "update"));
        Assert.Equal(200, await DeleteReceiptAsync(db, w, w.Emp, "hr", hr));
        Assert.Equal(404, await DeleteReceiptAsync(db, w, w.Emp, "hr", hr));
        Assert.Equal(1, await ReceiptCountAsync(db, w));
    }

    [Theory(DisplayName = "승인뒤_못바꾼다 — 반려된 뒤도 같다. 있던 파일은 그대로 볼 수 있다")]
    [InlineData("approved")]
    [InlineData("rejected")]
    public async Task Receipt_LockedAfterDecision(string status)
    {
        await using var db = await OpenAsync(nameof(Receipt_LockedAfterDecision));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        var hr = await InsertExpenseRequestAsync(db, w, 1_000m);
        var acc = await InsertAccountingExpenseAsync(db, w);
        await UploadAsync(db, w, w.Emp, "hr", hr, "a.jpg", Jpg);
        await UploadAsync(db, w, w.Other, "acc", acc, "a.jpg", Jpg, "update");
        await db.ExecuteAsync("UPDATE hr_expense_requests SET status = @S WHERE request_id = @Hr; UPDATE expenses SET approval_status = @S WHERE expense_id = @Acc", new { S = status, Hr = hr, Acc = acc });

        foreach (var (who, source, id, grant) in new[] { (w.Emp, "hr", hr, (string?)null), (w.Other, "acc", acc, "update") })
        {
            Assert.Equal(400, await UploadAsync(db, w, who, source, id, "b.png", Png, grant));
            Assert.Equal(400, await DeleteReceiptAsync(db, w, who, source, id, grant));
            Assert.Equal(200, await ViewAsync(db, w, who, source, id, grant));
        }
        Assert.Equal(2, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM expense_receipts WHERE tenant_id = @T AND original_name = 'a.jpg'", new { w.T }));
    }

    [Fact(DisplayName = "영수증없으면_X — 목록은 파일이 실제로 있을 때만 있다고 하고, 새 경비에 「영수증 있음」을 저절로 적지 않는다")]
    public async Task Receipt_ListShowsRealFileOnly()
    {
        await using var db = await OpenAsync(nameof(Receipt_ListShowsRealFileOnly));
        if (db is null) return;
        var w = await NewWorldAsync(db);
        var hr = await InsertExpenseRequestAsync(db, w, 1_000m);
        var old = await InsertAccountingExpenseAsync(db, w);   // 옛 자료 — 표시만 「있음」
        var fresh = await Finance(db).CreateExpenseAsync(new CreateExpenseRequest { ExpenseDate = Day, Category = "식대", Description = "새 경비", Amount = 1_000m }, w.T, w.Other);

        Assert.Equal((false, false, "hr"), await RowAsync(hr));
        Assert.Equal((false, true, "acc"), await RowAsync(old));
        Assert.Equal((false, false, "acc"), await RowAsync(fresh));
        Assert.False((await new HrService(db).GetHrExpensesAsync(w.T, w.Emp)).Single().HasReceipt);

        await UploadAsync(db, w, w.Emp, "hr", hr, "a.jpg", Jpg);
        await UploadAsync(db, w, w.Other, "acc", fresh, "a.jpg", Jpg, "update");
        Assert.True((await RowAsync(hr)).Has);
        Assert.True((await RowAsync(fresh)).Has);
        Assert.False((await RowAsync(old)).Has);
        Assert.True((await new HrService(db).GetHrExpensesAsync(w.T, w.Emp)).Single().HasReceipt);

        async Task<(bool Has, bool OldMark, string Source)> RowAsync(string id)
        {
            var row = (await Finance(db).GetExpensesAsync(w.T, null, null)).Single(e => e.ExpenseId == id);
            return (row.HasReceipt, row.ReceiptYn, row.Source);
        }
    }

    [Fact(DisplayName = "DB-157 새 설치에 이미 적혀 있고, 표가 없던 회사에서 두 번 돌려도 출하 DDL 과 같은 모양 · 있던 경비는 그대로")]
    public async Task Migration157_SameShape_Twice()
    {
        await using var db = await OpenAsync(nameof(Migration157_SameShape_Twice));
        if (db is null) return;
        await AssertNewTableMigrationAsync(db, "expense_receipts", "DB-157", "DB-157_expense_receipts.sql", "expenses");
    }

    // ── 도우미 ──

    private static Task<int> ReceiptCountAsync(MySqlConnection db, World w)
        => db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM expense_receipts WHERE tenant_id = @T", new { w.T });

    private static async Task<string> InsertAccountingExpenseAsync(MySqlConnection db, World w)
    {
        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO expenses (expense_id, tenant_id, expense_date, employee_id, category, description, amount, approval_status)
            VALUES (@Id, @T, @Day, @E, '식대', '점심', 1000, 'pending')
            """, new { Id = id, w.T, E = w.Boss, Day });
        return id;
    }

    private static async Task<int> UploadAsync(MySqlConnection db, World w, string who, string source, string id, string name, byte[] content, string? accounting = null)
        => Code(await Receipts(db, w, who, accounting).Upload(source, id, new FormFile(new MemoryStream(content), 0, content.Length, "file", name), default));

    private static async Task<int> ViewAsync(MySqlConnection db, World w, string? who, string source, string id, string? accounting = null)
        => Code(await Receipts(db, w, who, accounting).Get(source, id, default));

    private static async Task<int> DeleteReceiptAsync(MySqlConnection db, World w, string who, string source, string id, string? accounting = null)
        => Code(await Receipts(db, w, who, accounting).Delete(source, id, default));

    private static int Code(IActionResult result) => result is FileContentResult ? 200 : ((ObjectResult)result).StatusCode!.Value;

    /// <summary>로그인한 사람으로 부르는 입구. <paramref name="accounting"/> = 「회계」에서 가진 권한(view · update).</summary>
    private static ExpenseReceiptController Receipts(MySqlConnection db, World w, string? who, string? accounting)
    {
        var permission = new Mock<IPermissionService>();
        permission.Setup(p => p.HasPermissionAsync(It.IsAny<string>(), w.T, "ACCOUNTING", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string _, string _, string action, CancellationToken _) => accounting == "update" || accounting == action);
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(who is null ? [] : new[] { new Claim("employee_id", who) }, "t")),
        };
        http.Items["TenantId"] = w.T;
        http.Items["UserId"] = who ?? "no-employee";
        return new ExpenseReceiptController(new ExpenseReceiptService(db, Mock.Of<IAuditService>()), permission.Object, NullLogger<ExpenseReceiptController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = http },
        };
    }
}

/// <summary>20261230 결함 71 — DB 없이 보는 것: 형식 · 크기와, 영수증이 회사 밖으로 나가지 않는지.</summary>
public sealed class ExpenseReceiptGateTests
{
    private static byte[] With(byte[] head, int size) { var b = new byte[size]; head.CopyTo(b, 0); return b; }
    private static readonly byte[] JpgHead = [0xFF, 0xD8, 0xFF];

    [Theory(DisplayName = "이름만_jpg인_파일은_거절 — 이름의 확장자와 첫 바이트가 같은 형식이어야 한다")]
    [InlineData("a.jpg", "MZ90")]
    [InlineData("a.jpg", "%PDF-1.7")]
    [InlineData("a.pdf", "<html>")]
    [InlineData("a.png", "")]
    [InlineData("a.html", "%PDF-1.7")]
    [InlineData("a.pdf.exe", "%PDF-1.7")]
    [InlineData("", "%PDF-1.7")]
    public void Refuses_WrongKind(string name, string content)
        => Assert.Throws<InvalidOperationException>(() => ExpenseReceiptService.Check(name, System.Text.Encoding.ASCII.GetBytes(content)));

    [Fact(DisplayName = "3MB넘으면_거절 — 꼭 3MB 는 된다. 이름은 길을 떼고 255자까지 확장자를 남겨 자른다")]
    public void Size_And_Name()
    {
        Assert.Equal(("한 장.JPG", "image/jpeg"), ExpenseReceiptService.Check(@"C:\사진\한 장.JPG", With(JpgHead, ExpenseReceiptService.MaxBytes)));
        Assert.Contains("3MB", Assert.Throws<InvalidOperationException>(() => ExpenseReceiptService.Check("a.jpg", With(JpgHead, ExpenseReceiptService.MaxBytes + 1))).Message);
        var (name, _) = ExpenseReceiptService.Check(new string('가', 300) + ".pdf", "%PDF-"u8.ToArray());
        Assert.Equal((255, ".pdf"), (name.Length, Path.GetExtension(name)));
        Assert.Contains("MaxBytes = 3 * 1024 * 1024;", File.ReadAllText(Path.Combine(Src(), "HitPan.Web", "Services", "ExpenseReceiptClient.cs")));   // 화면의 한도도 같다
    }

    [Fact(DisplayName = "본사보내기에_영수증표가_없다 — 이 표를 읽는 코드는 경비 목록과 영수증 서비스뿐이다")]
    public void OnlyKnownReaders()
    {
        var readers = Directory.EnumerateFiles(Src(), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(p => p is "obj" or "bin" or "HitPan.Tests"))
            .Where(f => File.ReadAllText(f).Contains("expense_receipts", StringComparison.OrdinalIgnoreCase))
            .Select(Path.GetFileName).Order(StringComparer.Ordinal);
        Assert.Equal(new[] { "ExpenseReceiptService.cs", "FinanceService.cs", "HrService.cs" }, readers);
    }

    private static string Src()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "src", "HitPan.sln"))) dir = dir.Parent;
        return Path.Combine(dir.FullName, "src");
    }
}
