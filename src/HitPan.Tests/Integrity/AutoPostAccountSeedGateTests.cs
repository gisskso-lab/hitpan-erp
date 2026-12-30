using System.Reflection;
using System.Text.RegularExpressions;
using Dapper;
using HitPan.Application.Services;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 결함 47 · 53 — 자동 분개가 쓰는 계정이 코드 · 마이그 · 새 설치 씨앗 셋에서 같은가, 그리고 DB-151 이 고객이 꺼 둔 것을 안 건드리는가.
/// </summary>
[Collection("DeviceAndKeyGate")]
public sealed class AutoPostAccountSeedGateTests : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private readonly LegacyBalanceMatchDbFixture _fx;
    public AutoPostAccountSeedGateTests(LegacyBalanceMatchDbFixture fx) => _fx = fx;

    [Fact(DisplayName = "결함 53 보호 계정 목록 = 분개 도구의 계정 상수 전부")]
    public void ProtectedCodes_EqualConstants()
    {
        var constants = typeof(AutoJournalHelper)
            .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .Where(v => Regex.IsMatch(v, @"^\d{5}$"))
            .OrderBy(v => v).ToArray();

        Assert.True(constants.Length >= 23, $"계정 상수를 {constants.Length}개만 읽었다");
        Assert.Equal(constants, AutoJournalHelper.AutoPostedAccountCodes.OrderBy(v => v));
        foreach (var category in new[] { "교통비", "식대", "소모품비", "접대비", "통신비", "기타", null })
            Assert.Contains(ExpenseJournalPoster.ResolveExpenseAccount(category), AutoJournalHelper.AutoPostedAccountCodes);
    }

    [Fact(DisplayName = "결함 47 · 65 DB-151 · DB-153 의 계정 = 보호 목록, 이름 · 유형은 새 설치 씨앗과 같음, 고치는 문장 없음")]
    public void Migration151_MatchesCodeAndBootstrapSeed()
    {
        var sql = Sql151() + Sql153();
        var inMigration = Regex.Matches(sql, @"SELECT '(\d{5})'(?: AS account_code)?, '([^']+)'(?: AS account_name)?, '([a-z]+)'")
            .ToDictionary(m => m.Groups[1].Value, m => (Name: m.Groups[2].Value, Type: m.Groups[3].Value));
        Assert.Equal(AutoJournalHelper.AutoPostedAccountCodes.OrderBy(v => v), inMigration.Keys.OrderBy(v => v));

        var seed = Regex.Matches(
                File.ReadAllText(Path.Combine(RepoRoot(), "src", "HitPan.API", "Services", "CompanyBootstrapProvisioner.cs")),
                @"\(""(\d{5})"", ""([^""]+)"", ""([a-z]+)""\)")
            .ToDictionary(m => m.Groups[1].Value, m => (Name: m.Groups[2].Value, Type: m.Groups[3].Value));
        foreach (var (code, account) in inMigration)
        {
            Assert.True(seed.TryGetValue(code, out var seeded), $"새 설치 씨앗에 {code} 가 없다");
            Assert.Equal(seeded, account);
        }

        var statements = Regex.Replace(sql, @"--[^\r\n]*", string.Empty);
        Assert.DoesNotMatch(@"(?i)\b(UPDATE|DELETE|REPLACE)\b", statements);
    }

    [Theory(DisplayName = "결함 47 품목 종류별 집 계정 — 자재 · 제품 · BOM 완제품 · 상품")]
    [InlineData("material", false, "14600")]
    [InlineData("raw", false, "14600")]
    [InlineData("material", true, "14600")]
    [InlineData("finished", false, "15000")]
    [InlineData("semi_finished", false, "15000")]
    [InlineData("semi", false, "15000")]
    [InlineData("assembly", false, "15000")]
    [InlineData("product", true, "15000")]
    [InlineData("product", false, "50100")]
    [InlineData("promo", false, "50100")]
    [InlineData("expense", false, "50100")]
    [InlineData(null, false, "50100")]
    public void HomeAccount_ByType(string? itemType, bool isBomProduct, string expected)
        => Assert.Equal(expected, AutoJournalHelper.ResolveStockAccount(itemType, isBomProduct));

    [Fact(DisplayName = "결함 47 Seed151 — 꺼 둔 계정 · 바꾼 이름은 그대로, 지운 계정은 생김, 두 번 돌려도 같음")]
    public async Task Seed151_KeepsTurnedOffAccount()
    {
        if (!_fx.Available) { DbGateEnvironment.SkipOrFail(nameof(Seed151_KeepsTurnedOffAccount)); return; }
        await using var db = new MySqlConnection(_fx.DbConnString());
        await db.OpenAsync();
        var t = Guid.NewGuid().ToString();
        // 이 회사는 81400 이 없고(지움) 84100 은 꺼 뒀고 10300 은 이름을 바꿨다. 고객이 만든 계정도 하나 있다.
        await db.ExecuteAsync("""
            INSERT INTO accounts (account_code, tenant_id, account_name, account_type, is_active, sort_order) VALUES
              ('84100', @T, '잡비', 'expense', 0, 1), ('10300', @T, '국민은행', 'asset', 1, 2), ('99001', @T, '우리계정', 'expense', 1, 3)
            """, new { T = t });

        await db.ExecuteAsync(Sql151());
        var first = await SnapshotAsync(db, t);
        await db.ExecuteAsync(Sql151());
        Assert.Equal(first, await SnapshotAsync(db, t));

        Assert.Equal(AutoJournalHelper.AutoPostedAccountCodes.Count, first.Count);   // 80600 은 DB-153 몫이라 하나 적고, 고객 계정이 하나 많다
        Assert.Contains("84100|잡비|expense|0", first);
        Assert.Contains("10300|국민은행|asset|1", first);
        Assert.Contains("81400|통신비|expense|1", first);
        Assert.Contains("15000|제품|asset|1", first);
        Assert.Contains("13400|가지급금|asset|1", first);
        Assert.Contains("25700|가수금|liability|1", first);
        Assert.Contains("95900|재고자산감모손실|expense|1", first);
    }

    [Fact(DisplayName = "결함 65 Seed153 — 없는 회사에만 생김. 같은 번호를 다른 이름 · 다른 종류로 쓰거나 꺼 둔 회사는 그대로고 기록만 한 줄, 두 번 돌려도 같음")]
    public async Task Seed153_DoesNotOverwrite()
    {
        if (!_fx.Available) { DbGateEnvironment.SkipOrFail(nameof(Seed153_DoesNotOverwrite)); return; }
        await using var db = new MySqlConnection(_fx.DbConnString());
        await db.OpenAsync();
        string none = Guid.NewGuid().ToString(), renamed = Guid.NewGuid().ToString(), asset = Guid.NewGuid().ToString(), off = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO accounts (account_code, tenant_id, account_name, account_type, is_active) VALUES
              ('80100', @none, '급여', 'expense', 1), ('80600', @renamed, '퇴직금', 'expense', 1), ('80600', @asset, '보증금', 'asset', 1), ('80600', @off, '퇴직급여', 'expense', 0)
            """, new { none, renamed, asset, off });

        for (var pass = 0; pass < 2; pass++)
        {
            await db.ExecuteAsync(Sql153());
            Assert.Equal(new[] { "80100|급여|expense|1", "80600|퇴직급여|expense|1" }, await SnapshotAsync(db, none));
            Assert.Equal(new[] { "80600|퇴직금|expense|1" }, await SnapshotAsync(db, renamed));
            Assert.Equal(new[] { "80600|보증금|asset|1" }, await SnapshotAsync(db, asset));
            Assert.Equal(new[] { "80600|퇴직급여|expense|0" }, await SnapshotAsync(db, off));
            Assert.Equal(new[] { asset, renamed }.Order(), (await db.QueryAsync<string>(
                "SELECT tenant_id FROM audit_trail WHERE action_type = 'db153_account_kept' AND tenant_id IN @Ids", new { Ids = new[] { none, renamed, asset, off } })).Order());
        }
    }

    private static async Task<List<string>> SnapshotAsync(MySqlConnection db, string t)
        => (await db.QueryAsync<string>(
            "SELECT CONCAT_WS('|', account_code, account_name, account_type, is_active + 0) FROM accounts WHERE tenant_id = @T ORDER BY account_code",
            new { T = t })).ToList();

    private static string Sql151()
        => File.ReadAllText(Path.Combine(RepoRoot(), "src", "HitPan.API", "Migrations", "SQL", "DB-151_auto_post_accounts.sql"));

    private static string Sql153()
        => File.ReadAllText(Path.Combine(RepoRoot(), "src", "HitPan.API", "Migrations", "SQL", "DB-153_severance_account.sql"));

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "HitPan.sln"))) dir = dir.Parent;   // 시험 출력 폴더에도 installer 가 있어 그것으로는 못 찾는다
        return dir?.FullName ?? throw new InvalidOperationException("레포 자리를 못 찾았다.");
    }
}
