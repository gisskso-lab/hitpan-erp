using System.Data;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dapper;
using HitPan.Backoffice.API.Controllers;
using HitPan.Backoffice.Components.Pages.Platform.Components;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 20261225 첫 바퀴 백오피스 작은 고침 — DF-B-026-⑷ 상태 단추 · DF-B-021-⑶ 한국 시각 · DF-B-021-⑴ 「시리얼」 칸.
/// <para>이 파일의 화면 시험은 <b>글자</b>를 본다(화면을 그려 보는 도구가 시험 프로젝트에 없다).
/// 동작은 따로 잰다: 변환 = <c>BackofficeInstallStateGateTests</c> G-7 · 시리얼 칸 = <c>BoSignupTenantKeyGateTests</c> G1g(DB).</para>
/// </summary>
public sealed class BackofficeSmallFixGateTests
{
    private static string WebRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "HitPan.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "HitPan.Backoffice");
    }

    /// <summary>주석을 뺀 화면 글자 — ⬛ 로 남긴 옛 줄이 시험을 통과시키거나 떨어뜨리지 않게 한다.</summary>
    private static string Code(string path)
    {
        var s = Regex.Replace(File.ReadAllText(path), @"@\*.*?\*@", "", RegexOptions.Singleline);
        return Regex.Replace(s, @"(?m)^\s*//.*$", "");
    }

    [Fact(DisplayName = "DF-B-026-⑷ 자료 부르기를 버리는 화면은 스스로 다시 그린다")]
    public void Discarded_Load_Must_Redraw()
    {
        var files = Directory.GetFiles(WebRoot(), "*.razor", SearchOption.AllDirectories);
        Assert.True(files.Length > 30, $"백오피스 화면을 {files.Length}장만 찾았다 — 폴더를 잘못 봤다.");

        var bad = files
            .Where(f =>
            {
                var code = Code(f);
                return Regex.IsMatch(code, @"_\s*=\s*\w+Async\(") && !code.Contains("StateHasChanged");
            })
            .Select(Path.GetFileName).ToList();
        Assert.True(bad.Count == 0, "자료가 온 뒤 다시 그리지 않는 화면: " + string.Join(", ", bad));
    }

    // 설계 ⓪ §4-2 의 13자리. 세계시로 저장한 칸만 넣는다 — 서버 시각으로 저장한 칸에 +9 를 더하면 거꾸로 늦어진다.
    [Theory(DisplayName = "DF-B-021-⑶ 세계시로 저장한 칸 13자리는 한국 시각으로 바꿔 보인다")]
    [InlineData("Platform/AdminSignups.razor", "SubmittedAt", 1)]
    [InlineData("Platform/AdminTenantDetailV2.razor", "CreatedAt", 3)]
    [InlineData("Platform/AdminTenantDetailV2.razor", "submittedAt", 1)]
    [InlineData("Platform/AdminTenantsV2.razor", "CreatedAt", 1)]
    [InlineData("Platform/AdminResellerDetailV2.razor", "CreatedAt", 1)]
    [InlineData("Reseller/ResellerCustomers.razor", "CreatedAt", 1)]
    [InlineData("Platform/AdminResellerApplications.razor", "SubmittedAt", 1)]
    [InlineData("Platform/ResellerApplicationDetailDialog.razor", "SubmittedAt", 1)]
    [InlineData("Platform/ResellerApplicationDetailDialog.razor", "ReviewedAt", 1)]
    [InlineData("Platform/AdminCsListPage.razor", "ReceivedAt", 1)]
    [InlineData("Platform/AdminCsNoticePage.razor", "CreatedAt", 1)]
    public void Utc_Columns_Are_Shown_In_Kst(string page, string column, int places)
    {
        var code = Code(Path.Combine(WebRoot(), "Components", "Pages", page));

        var converted = Regex.Matches(code, $@"TenantInstallText\.FormatKst\((?:[\w.]+\.)?{column}(?:\.Value)?[,)]").Count;
        Assert.True(converted == places, $"{page} {column}: 한국 시각으로 바꾸는 자리 {converted} (기대 {places})");

        var raw = Regex.Matches(code,
            $@"{column}(?:\.Value)?\??\.ToString\(|Property=""x => x\.{column}""[^>]*Format=", RegexOptions.IgnoreCase);
        Assert.True(raw.Count == 0, $"{page} {column}: 바꾸지 않고 보이는 자리 {string.Join(" / ", raw.Select(m => m.Value))}");
    }

    [Fact(DisplayName = "DF-B-021-⑶ 변환 함수는 서버 시간대를 타지 않는다")]
    public void Kst_Function_Does_Not_Use_Server_Zone()
    {
        var code = Code(Path.Combine(WebRoot(), "Components", "Pages", "Platform", "Components", "TenantInstallText.cs"));
        Assert.Equal(2, Regex.Matches(code, @"static string FormatKst\(").Count);
        Assert.DoesNotContain("ToLocalTime", code);
        Assert.DoesNotContain("TimeZoneInfo", code);
    }

    [Theory(DisplayName = "DF-B-021-⑴ 서버의 참/거짓이 화면이 읽는 형까지 간다 (MySQL 의 0/1 정수 → 서버 형 → JSON → 화면 형)")]
    [InlineData(1L, true)]
    [InlineData(0L, false)]
    public void Serial_Flag_Reaches_The_Screen_Model(long fromDb, bool expected)
    {
        using var table = new DataTable();
        table.Columns.Add("SignupId", typeof(long));
        table.Columns.Add("SerialIssued", typeof(long));
        table.Rows.Add(7L, fromDb);
        using var reader = table.CreateDataReader();
        var row = reader.Parse<SignupsAdminController.SignupRow>().Single();

        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var screen = JsonSerializer.Deserialize<SignupSerialFields>(JsonSerializer.Serialize(row, web), web)!;
        Assert.Equal(expected, screen.SerialIssued);
    }

    [Fact(DisplayName = "DF-B-021-⑴ 가입 신청 목록은 참/거짓으로 「발급됨 / 미발급」을 보이고 시리얼 글자를 읽지 않는다")]
    public void Signup_List_Uses_The_Flag()
    {
        var code = Code(Path.Combine(WebRoot(), "Components", "Pages", "Platform", "AdminSignups.razor"));
        Assert.Contains("class SignupRow : SignupSerialFields", code);
        Assert.Contains("@if (context.SerialIssued)", code);
        Assert.Contains("발급됨", code);
        Assert.Contains("미발급", code);
        Assert.DoesNotContain("context.LicenseKey", code);
        Assert.DoesNotContain("포링키", code);
    }
}
