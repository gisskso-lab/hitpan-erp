using System.Reflection;
using System.Security.Cryptography;
using Dapper;
using HitPan.Application.Common;
using HitPan.Application.DTOs.Employee;
using HitPan.Application.Services;
using Microsoft.Extensions.Logging.Abstractions;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>20261230 결함 71 — 백업해서 복원한 영수증이 글자 하나까지 같은가. 진짜 DB · 제품의 백업 명령 · 제품의 복원 명령으로 잰다.</summary>
/// <remarks>프로세스 환경변수(DB_*)를 바꾸므로 백업 게이트와 같은 묶음에서 차례로 돈다. 시험이 띄운 빈 DB 가 아니면 백업을 부르지 않는다.</remarks>
[Collection(BackupCredentialGateCollection.Name)]
public sealed class ExpenseReceiptBackupGateDbTests : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private readonly LegacyBalanceMatchDbFixture _fx;
    public ExpenseReceiptBackupGateDbTests(LegacyBalanceMatchDbFixture fx) => _fx = fx;

    [Fact(DisplayName = "백업복원뒤_파일이_같다 — 3MB 꽉 찬 것 · 모든 바이트 · 줄바꿈과 끝 표시가 든 것까지")]
    public async Task 백업복원뒤_파일이_같다()
    {
        if (!_fx.Available) { DbGateEnvironment.SkipOrFail(nameof(백업복원뒤_파일이_같다)); return; }
        var settings = new MySqlConnectionStringBuilder(_fx.DbConnString());
        var restored = _fx.DbName + "_back";
        var folder = Directory.CreateTempSubdirectory("hitpan_receipt_").FullName;
        var saved = new Dictionary<string, string?>();
        var savedPath = Environment.GetEnvironmentVariable("PATH");
        await using var db = new MySqlConnection(_fx.DbConnString());
        await db.OpenAsync();
        try
        {
            if (!OperatingSystem.IsWindows()) PutWindowsClientNamesOnPath(folder + "/bin", savedPath);
            foreach (var (key, value) in new[]
                     {
                         ("DB_HOST", settings.Server), ("DB_PORT", settings.Port.ToString()), ("DB_NAME", _fx.DbName),
                         ("DB_USER", settings.UserID), ("DB_PASSWORD", settings.Password),
                     })
            {
                saved[key] = Environment.GetEnvironmentVariable(key);
                Environment.SetEnvironmentVariable(key, value);
                Assert.Equal(value, TenantConfigReader.Get(key));   // 다른 설정이 가리면 여기서 멈춘다
            }

            var t = Guid.NewGuid().ToString();
            var emp = Guid.NewGuid().ToString();
            await db.ExecuteAsync("INSERT INTO backup_settings (tenant_id, primary_path, mirror_path, schedule_mode, retention_count) VALUES (@T, @P, NULL, 'manual', 30)", new { T = t, P = folder });
            var svc = new ExpenseReceiptService(db);
            var actor = new ExpenseReceiptActor(emp, false, false);
            var files = Files();
            var ids = new List<string>();
            foreach (var (name, content) in files)
            {
                var id = Guid.NewGuid().ToString();
                await db.ExecuteAsync("INSERT INTO hr_expense_requests (request_id, tenant_id, employee_id, request_date, category, description, amount, status) VALUES (@Id, @T, @E, '2026-12-01', '식대', '점심', 1000, 'pending')",
                    new { Id = id, T = t, E = emp });
                await svc.SaveAsync(t, ExpenseReceiptService.Hr, id, actor, name, content);
                ids.Add(id);
            }

            var backup = await new BackupService(db, NullLogger<BackupService>.Instance).RunBackupAsync(t);
            Assert.True(backup.Success, backup.Error);
            var file = Assert.Single(Directory.GetFiles(folder, "*.sql"));

            await db.ExecuteAsync($"CREATE DATABASE `{restored}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci");
            var target = new MySqlConnectionStringBuilder(_fx.DbConnString()) { Database = restored };
            await using var back = new MySqlConnection(target.ConnectionString);
            var import = typeof(BackupService).GetMethod("RunMysqlImportAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
            await (Task)import.Invoke(new BackupService(back, NullLogger<BackupService>.Instance), [file, CancellationToken.None])!;

            await back.OpenAsync();
            var read = new ExpenseReceiptService(back);
            for (var i = 0; i < files.Count; i++)
            {
                var got = await read.GetAsync(t, ExpenseReceiptService.Hr, ids[i], actor);
                Assert.Equal(files[i].Name, got.OriginalName);
                Assert.Equal(files[i].Content.Length, got.Content.Length);
                Assert.Equal(Convert.ToHexString(SHA256.HashData(files[i].Content)), Convert.ToHexString(SHA256.HashData(got.Content)));
            }

            // 이 표가 없던 때의 백업 파일도 그대로 복원된다 — 영수증 표를 빼고 뜬 것과 같은 모양이다.
            await db.ExecuteAsync("DROP TABLE expense_receipts");
            File.Delete(file);
            var old = await new BackupService(db, NullLogger<BackupService>.Instance).RunBackupAsync(t);
            Assert.True(old.Success, old.Error);
            await using var again = new MySqlConnection(target.ConnectionString);
            await (Task)import.Invoke(new BackupService(again, NullLogger<BackupService>.Instance), [Assert.Single(Directory.GetFiles(folder, "*.sql")), CancellationToken.None])!;
            Assert.Equal(files.Count, await back.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr_expense_requests WHERE tenant_id = @T", new { T = t }));
        }
        finally
        {
            foreach (var (key, value) in saved) Environment.SetEnvironmentVariable(key, value);
            Environment.SetEnvironmentVariable("PATH", savedPath);
            await db.ExecuteAsync($"DROP DATABASE IF EXISTS `{restored}`");
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>제품의 복원은 Windows 의 이름(where · mysql.exe)으로만 실행 파일을 찾는다. 리눅스에서 도는 DB 게이트에서도 제품의 복원 명령줄을 그대로 돌리려고, 같은 이름이 진짜 클라이언트를 가리키게 한다.</summary>
    private static void PutWindowsClientNamesOnPath(string bin, string? path)
    {
        if (OperatingSystem.IsWindows()) return;
        var client = (path ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .SelectMany(d => new[] { Path.Combine(d, "mariadb"), Path.Combine(d, "mysql") })
            .FirstOrDefault(File.Exists);
        Assert.True(client is not null, "PATH 에 MariaDB 클라이언트가 없어 복원을 잴 수 없다.");
        Directory.CreateDirectory(bin);
        var where = Path.Combine(bin, "where");
        File.WriteAllText(where, "#!/bin/sh\ncommand -v \"$1\"\n");
        File.SetUnixFileMode(where, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.CreateSymbolicLink(Path.Combine(bin, "mysql.exe"), client!);
        Environment.SetEnvironmentVariable("PATH", bin + Path.PathSeparator + path);
    }

    /// <summary>담기 까다로운 것부터. 첫 파일은 모든 글자를 두 배로 늘려 적어야 하는 3MB 라 한 번에 보내는 크기가 가장 크다.</summary>
    private static List<(string Name, byte[] Content)> Files()
    {
        var worst = new byte[ExpenseReceiptService.MaxBytes];
        byte[] hard = [0x00, 0x27, 0x5C, 0x22, 0x1A, 0x0A, 0x0D];
        for (var i = 0; i < worst.Length; i++) worst[i] = hard[i % hard.Length];
        new byte[] { 0xFF, 0xD8, 0xFF }.CopyTo(worst, 0);

        var random = new byte[ExpenseReceiptService.MaxBytes];
        new Random(71).NextBytes(random);
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(random, 0);

        var every = "%PDF-1.7\r\n"u8.ToArray()
            .Concat(Enumerable.Range(0, 65536).SelectMany(i => new[] { (byte)(i >> 8), (byte)i }))   // 두 바이트의 모든 짝
            .Concat("\r\n\u001A\\'\";-- \n"u8.ToArray()).ToArray();
        return [("영수증 '한장'.jpg", worst), ("scan.png", random), ("계산서.pdf", every)];
    }
}
