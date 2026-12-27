using System.Diagnostics;
using System.Text.RegularExpressions;
using Dapper;
using HitPan.Application.DTOs.Item;
using HitPan.Application.DTOs.Partner;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Infrastructure.Persistence;
using HitPan.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 상품 규격 · 업체 특별단가 (<c>DF-E-044-⑵</c> · <c>DF-E-035-—</c>) — 출하 DDL 로 만든 격리 DB 에서 실제 서비스를 부른다.
/// </summary>
/// <remarks>
/// 규격은 운영과 같은 <see cref="UnitOfWork"/>(EF 연결 · 트랜잭션)로 부른다. 이 파일의 SQL 은 자료를 만들고 결과를 읽는 데만 쓴다.
/// DB 가 없는 PC 에서는 SKIP — 재는 곳은 CI <c>db-gate</c> 다.
/// </remarks>
[Collection("DeviceAndKeyGate")]
public sealed class ItemSpecAndSpecialPriceGateTests : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private readonly LegacyBalanceMatchDbFixture _fx;
    private readonly string _tenant = Guid.NewGuid().ToString();
    private readonly string _item = Guid.NewGuid().ToString();
    private readonly string _partner = Guid.NewGuid().ToString();

    public ItemSpecAndSpecialPriceGateTests(LegacyBalanceMatchDbFixture fx) => _fx = fx;

    // ── 준비 ──
    private bool Skip(string name) =>
        !_fx.Available && DbGateEnvironment.SkipOrFail("ItemSpecAndSpecialPriceGate " + name);

    private async Task<MySqlConnection> SeedAsync(string? itemsSpec = null)
    {
        var db = new MySqlConnection(_fx.DbConnString());
        await db.OpenAsync();
        await db.ExecuteAsync(
            """
            INSERT INTO items (item_id, tenant_id, item_code, item_name, item_type, unit, std_price, spec, is_active, created_at, updated_at)
            VALUES (@I, @T, 'A2S3', '시험상품', 'product', 'EA', 1000, @Spec, 1, NOW(6), NOW(6));
            INSERT INTO partners (partner_id, tenant_id, partner_code, partner_name, partner_type, is_active, is_deleted, created_at, updated_at)
            VALUES (@P, @T, 'A2S3', '시험거래처', 'both', 1, 0, NOW(6), NOW(6));
            """, new { I = _item, T = _tenant, P = _partner, Spec = itemsSpec });
        return db;
    }

    /// <summary>규격 서비스 한 벌 = 요청 하나(연결도 따로).</summary>
    private async Task<T> SpecAsync<T>(Func<ItemSpecService, Task<T>> act)
    {
        var opts = new DbContextOptionsBuilder<AppDbContext>()
            .UseMySql(_fx.DbConnString(), new MariaDbServerVersion(new Version(11, 4, 0))).Options;
        using var uow = new UnitOfWork(new AppDbContext(opts, Mock.Of<ICurrentTenant>(), Mock.Of<IEncryptionService>()));
        return await act(new ItemSpecService(uow, NullLogger<ItemSpecService>.Instance));
    }

    private Task<ItemSpecDto> AddAsync(string value, bool isDefault = false) =>
        SpecAsync(s => s.CreateAsync(_tenant, _item, new CreateItemSpecRequest { SpecValue = value, IsDefault = isDefault }));

    private Task<ItemSpecDto> PutAsync(ItemSpecDto spec, bool isDefault, bool isActive = true) =>
        SpecAsync(s => s.UpdateAsync(_tenant, _item, spec.SpecId,
            new UpdateItemSpecRequest { SpecValue = spec.SpecValue, DisplayOrder = spec.DisplayOrder, IsDefault = isDefault, IsActive = isActive }));

    private Task<bool> TurnOffAsync(ItemSpecDto spec) =>
        SpecAsync(async s => { await s.DeactivateAsync(_tenant, _item, spec.SpecId); return true; });

    private async Task<string> StateAsync(MySqlConnection db)
    {
        // 「값:기본:켜짐」 을 값 차례로 + 상품의 규격 칸
        var rows = await db.QueryAsync<string>(
            "SELECT CONCAT(spec_value, ':', is_default, ':', is_active) FROM item_specs WHERE tenant_id = @T AND item_id = @I ORDER BY spec_value",
            new { T = _tenant, I = _item });
        return string.Join(' ', rows) + " | " + (await ItemsSpecAsync(db) ?? "(빈칸)");
    }

    private Task<string?> ItemsSpecAsync(MySqlConnection db) =>
        db.ExecuteScalarAsync<string?>("SELECT spec FROM items WHERE tenant_id = @T AND item_id = @I", new { T = _tenant, I = _item });

    /// <summary>이 시험 DB 에서 지금 상품 줄 잠금 문장을 돌리고 있는 다른 연결 수.</summary>
    private static Task<int> WaitingAtItemLockAsync(MySqlConnection db) =>
        db.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(*) FROM information_schema.PROCESSLIST
            WHERE DB = DATABASE() AND ID <> CONNECTION_ID() AND COMMAND = 'Query' AND INFO LIKE '%FROM items%FOR UPDATE%'
            """);

    private static async Task<string> RejectedAsync(Func<Task> act) =>
        (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message;

    private static PartnerService Partners(MySqlConnection db) =>
        new(Mock.Of<ICurrentTenant>(), Mock.Of<IPartnerBalanceRepository>(), db, Mock.Of<IGeocodingService>());

    private Task UpsertPriceAsync(MySqlConnection db, decimal price) =>
        Partners(db).UpsertSpecialPriceAsync(_partner,
            new SpecialPriceUpsertDto { PartnerId = _partner, ItemId = _item, SpecialPrice = price, StdPrice = 1000m }, _tenant, "gate");

    private Task SetPeriodAsync(MySqlConnection db) =>
        db.ExecuteAsync("UPDATE partner_special_prices SET start_date = '2026-01-01', end_date = '2026-01-31' WHERE tenant_id = @T", new { T = _tenant });

    private Task<(DateTime? Start, DateTime? End)> PeriodAsync(MySqlConnection db) =>
        db.QuerySingleAsync<(DateTime?, DateTime?)>("SELECT start_date, end_date FROM partner_special_prices WHERE tenant_id = @T", new { T = _tenant });

    // ── 특별단가 ──
    [Fact(DisplayName = "A2S3-1 특별단가 넣기 → 끄기 → 다시 넣기 = 목록과 단가 안내에 새 값 · 기간은 새로 넣은 것처럼 빔")]
    public async Task S1_지운_특별단가_다시_넣기()
    {
        if (Skip(nameof(S1_지운_특별단가_다시_넣기))) return;
        await using var db = await SeedAsync();
        await UpsertPriceAsync(db, 800m);
        await SetPeriodAsync(db);
        await Partners(db).DeleteSpecialPriceAsync(_partner, _item, _tenant);
        Assert.Empty(await Partners(db).GetSpecialPricesAsync(_partner, _tenant));

        await UpsertPriceAsync(db, 700m);

        var row = Assert.Single(await Partners(db).GetSpecialPricesAsync(_partner, _tenant));
        Assert.Equal(700m, row.SpecialPrice);
        Assert.Equal(700m, (await Partners(db).GetPriceHintAsync(_partner, _item, _tenant, isPurchase: false))!.PartnerSpecialPrice);
        Assert.Equal(((DateTime?)null, (DateTime?)null), await PeriodAsync(db));
    }

    [Fact(DisplayName = "A2S3-2 켜진 특별단가를 고치면 기간은 그대로")]
    public async Task S2_켜진_특별단가의_기간()
    {
        if (Skip(nameof(S2_켜진_특별단가의_기간))) return;
        await using var db = await SeedAsync();
        await UpsertPriceAsync(db, 800m);
        await SetPeriodAsync(db);

        await UpsertPriceAsync(db, 750m);

        Assert.Equal(750m, Assert.Single(await Partners(db).GetSpecialPricesAsync(_partner, _tenant)).SpecialPrice);
        Assert.Equal(((DateTime?)new DateTime(2026, 1, 1), (DateTime?)new DateTime(2026, 1, 31)), await PeriodAsync(db));
    }

    // ── 규격 ──
    [Fact(DisplayName = "A2S3-3 켜진 것과 같은 규격을 기본으로 또 넣기 = 안내 글 · 원래 기본 그대로")]
    public async Task S3_같은_규격_또_넣기()
    {
        if (Skip(nameof(S3_같은_규격_또_넣기))) return;
        await using var db = await SeedAsync();
        await AddAsync("10kg", isDefault: true);
        var b = await AddAsync("20kg");
        var before = await StateAsync(db);

        Assert.Equal(ItemSpecService.DuplicateSpecMessage, await RejectedAsync(() => AddAsync("20KG", isDefault: true)));
        // 고치기도 같은 안내
        b.SpecValue = "10kg";
        Assert.Equal(ItemSpecService.DuplicateSpecMessage, await RejectedAsync(() => PutAsync(b, isDefault: true)));

        Assert.Equal(before, await StateAsync(db));
        Assert.Equal("10kg:1:1 20kg:0:1 | 10kg", before);
    }

    [Fact(DisplayName = "A2S3-4 끈 규격 다시 넣기 = 같은 줄이 켜짐 · 고르기에 보임")]
    public async Task S4_끈_규격_다시_넣기()
    {
        if (Skip(nameof(S4_끈_규격_다시_넣기))) return;
        await using var db = await SeedAsync();
        await AddAsync("10kg", isDefault: true);
        var b = await AddAsync("20kg");
        await TurnOffAsync(b);
        Assert.DoesNotContain(await SpecAsync(s => s.GetByItemAsync(_tenant, _item)), x => x.SpecValue == "20kg");

        var again = await AddAsync("20kg", isDefault: true);

        Assert.Equal(b.SpecId, again.SpecId);
        Assert.Contains(await SpecAsync(s => s.GetByItemAsync(_tenant, _item)), x => x.SpecId == b.SpecId && x.IsDefault);
        Assert.Equal("10kg:0:1 20kg:1:1 | 20kg", await StateAsync(db));
    }

    [Fact(DisplayName = "A2S3-4b 옛 방식으로 꺼진 기본(is_default = 1)을 「기본」 표시 없이 다시 넣어도 기본은 하나")]
    public async Task S4b_옛_방식으로_꺼진_기본()
    {
        if (Skip(nameof(S4b_옛_방식으로_꺼진_기본))) return;
        await using var db = await SeedAsync();
        var a = await AddAsync("10kg", isDefault: true);
        await db.ExecuteAsync("UPDATE item_specs SET is_active = 0 WHERE spec_id = @S", new { S = a.SpecId });   // 옛 끄기
        var b = await AddAsync("20kg");
        await db.ExecuteAsync("UPDATE item_specs SET is_default = 1 WHERE spec_id = @S", new { S = b.SpecId });
        Assert.Equal("10kg:1:0 20kg:1:1 | 10kg", await StateAsync(db));

        await AddAsync("10kg");

        Assert.Equal("10kg:0:1 20kg:1:1 | 10kg", await StateAsync(db));
    }

    [Fact(DisplayName = "A2S3-5 기본 바꾸기 = 기본 하나 · 상품의 규격 칸도 새 기본")]
    public async Task S5_기본_바꾸기()
    {
        if (Skip(nameof(S5_기본_바꾸기))) return;
        await using var db = await SeedAsync();
        await AddAsync("10kg", isDefault: true);
        var b = await AddAsync("20kg");

        await PutAsync(b, isDefault: true);

        Assert.Equal("10kg:0:1 20kg:1:1 | 20kg", await StateAsync(db));
    }

    [Fact(DisplayName = "A2S3-6 다른 규격이 있으면 기본을 끄거나 풀 수 없음 · 마지막은 꺼지고 상품의 규격 칸도 빔")]
    public async Task S6_기본_끄기()
    {
        if (Skip(nameof(S6_기본_끄기))) return;
        await using var db = await SeedAsync();
        var a = await AddAsync("10kg", isDefault: true);
        var b = await AddAsync("20kg");
        var before = await StateAsync(db);

        Assert.Equal(ItemSpecService.DefaultSpecRequiredMessage, await RejectedAsync(() => TurnOffAsync(a)));
        Assert.Equal(ItemSpecService.DefaultSpecRequiredMessage, await RejectedAsync(() => PutAsync(a, isDefault: false)));
        Assert.Equal(ItemSpecService.DefaultSpecRequiredMessage, await RejectedAsync(() => PutAsync(a, isDefault: true, isActive: false)));
        Assert.Equal(before, await StateAsync(db));

        await TurnOffAsync(b);
        Assert.Equal("10kg:1:1 20kg:0:0 | 10kg", await StateAsync(db));
        await TurnOffAsync(a);
        Assert.Equal("10kg:0:0 20kg:0:0 | (빈칸)", await StateAsync(db));
    }

    [Fact(DisplayName = "A2S3-6b 규격을 꺼도 상품 칸에 손으로 적은 다른 값은 남음")]
    public async Task S6b_손으로_적은_값()
    {
        if (Skip(nameof(S6b_손으로_적은_값))) return;
        await using var db = await SeedAsync();
        var a = await AddAsync("10kg", isDefault: true);
        await db.ExecuteAsync("UPDATE items SET spec = '손으로 적음' WHERE item_id = @I", new { I = _item });

        await TurnOffAsync(a);

        Assert.Equal("10kg:0:0 | 손으로 적음", await StateAsync(db));
    }

    [Fact(DisplayName = "A2S3-7 상품의 규격 칸을 맞추다 실패하면 모두 처음 값")]
    public async Task S7_맞추기_실패()
    {
        if (Skip(nameof(S7_맞추기_실패))) return;
        await using var db = await SeedAsync();
        await AddAsync("10kg", isDefault: true);
        var fail = await AddAsync("A2S3-FAIL");
        var before = await StateAsync(db);
        await db.ExecuteAsync(
            """
            CREATE TRIGGER trg_a2s3_fail BEFORE UPDATE ON items FOR EACH ROW
            IF NEW.spec LIKE 'A2S3-FAIL%' THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'a2s3'; END IF
            """);
        try
        {
            await Assert.ThrowsAsync<MySqlException>(() => PutAsync(fail, isDefault: true));
            Assert.Equal(before, await StateAsync(db));

            await Assert.ThrowsAsync<MySqlException>(() => AddAsync("A2S3-FAIL2", isDefault: true));
            Assert.Equal(before, await StateAsync(db));
        }
        finally
        {
            await db.ExecuteAsync("DROP TRIGGER trg_a2s3_fail");
        }
    }

    [Fact(DisplayName = "A2S3-8 두 연결이 동시에 서로 다른 규격을 기본으로 = 상품 줄에서 차례를 기다림 · 끝에 기본 하나 = 상품의 규격 칸")]
    public async Task S8_동시에_기본_바꾸기()
    {
        if (Skip(nameof(S8_동시에_기본_바꾸기))) return;
        await using var db = await SeedAsync();
        var a = await AddAsync("10kg", isDefault: true);
        var b = await AddAsync("20kg");
        var c = await AddAsync("30kg");

        for (var round = 0; round < 10; round++)
        {
            await using var holder = new MySqlConnection(_fx.DbConnString());
            await holder.OpenAsync();
            var hold = await holder.BeginTransactionAsync();
            await holder.ExecuteAsync("SELECT item_id FROM items WHERE item_id = @I FOR UPDATE", new { I = _item }, hold);

            var first = Task.Run(() => PutAsync(b, isDefault: true));
            var second = Task.Run(() => PutAsync(c, isDefault: true));
            if (round == 0)
            {
                // 둘 다 상품 줄 앞에서 기다린다 — 그동안 규격은 하나도 안 바뀐다.
                // 커밋 전 값까지 보이는 연결(READ UNCOMMITTED)로 읽는다. 서비스의 상품 줄 잠금(FOR UPDATE)을 빼면
                // 먼저 온 쪽이 규격의 기본을 이미 바꿔 놓고 뒤의 UPDATE items 에서야 멈춘다. 그 값은 커밋 전이라
                // 보통 연결로 읽으면 처음 값 그대로여서 초록이 되고, 이 연결로 읽으면 바뀐 값이 보여 빨강이 된다.
                // 정한 시간을 자지 않고 셋 중 하나가 보일 때까지 본다: 둘 다 잠금 문장에서 기다림(정상) · 값이 바뀜 · 하나가 끝남.
                // 잠금은 holder 가 쥐고 있으므로 둘 다 그 문장에 있으면 더 나아갈 수 없다. 30초는 멈춤 방지 상한일 뿐이다.
                const string untouched = "10kg:1:1 20kg:0:1 30kg:0:1 | 10kg";
                await using var peek = new MySqlConnection(_fx.DbConnString());
                await peek.OpenAsync();
                await peek.ExecuteAsync("SET SESSION TRANSACTION ISOLATION LEVEL READ UNCOMMITTED");
                var clock = Stopwatch.StartNew();
                int waiting;
                string during;
                while (true)
                {
                    waiting = await WaitingAtItemLockAsync(peek);
                    during = await StateAsync(peek); // 기다림을 센 다음에 읽어야 「둘 다 멈춘 뒤의 값」이다
                    if (waiting == 2 || during != untouched || first.IsCompleted || second.IsCompleted
                        || clock.Elapsed > TimeSpan.FromSeconds(30)) break;
                    await Task.Delay(50);
                }
                Assert.Equal(untouched, during);
                Assert.False(first.IsCompleted || second.IsCompleted, "상품 줄을 잠그지 않고 규격을 고쳤다");
                Assert.Equal(2, waiting);
            }
            await hold.CommitAsync();
            await first;
            await second;

            var defaults = (await db.QueryAsync<string>(
                "SELECT spec_value FROM item_specs WHERE tenant_id = @T AND item_id = @I AND is_active = 1 AND is_default = 1",
                new { T = _tenant, I = _item })).ToList();
            Assert.Equal(await ItemsSpecAsync(db), Assert.Single(defaults));
            await PutAsync(a, isDefault: true);
        }
    }

    [Fact(DisplayName = "A2S3-8b 같은 값을 동시에 넣기 = 한 줄만 생기고 나중 사람은 안내 글")]
    public async Task S8b_같은_값_동시_입력()
    {
        if (Skip(nameof(S8b_같은_값_동시_입력))) return;
        await using var db = await SeedAsync();

        // 다른 길이 먼저 넣고 아직 안 끝낸 때 — 겹침 확인은 지나가고 넣는 순간 유일 규칙(1062)에 걸린다.
        await using var other = new MySqlConnection(_fx.DbConnString());
        await other.OpenAsync();
        var tx = await other.BeginTransactionAsync();
        await other.ExecuteAsync(
            "INSERT INTO item_specs (spec_id, tenant_id, item_id, spec_value) VALUES (UUID(), @T, @I, '10kg')",
            new { T = _tenant, I = _item }, tx);
        var late = Task.Run(() => AddAsync("10kg", isDefault: true));
        await Task.Delay(700);
        Assert.False(late.IsCompleted);
        await tx.CommitAsync();

        Assert.Equal(ItemSpecService.DuplicateSpecMessage, await RejectedAsync(() => late));
        Assert.Equal("10kg:0:1 | (빈칸)", await StateAsync(db));
    }
}

/// <summary>
/// 화면 이음 — 소스 글자만 본다(단추를 눌러 본 것이 아니다. 누르는 것은 사람이 본다).
/// </summary>
public sealed class ItemSpecScreenWiringTests
{
    private static string Code(string path)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "src"))) dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        var src = Regex.Replace(File.ReadAllText(Path.Combine(dir!, path)), @"@\*.*?\*@", "", RegexOptions.Singleline);
        return string.Join('\n', src.Split('\n').Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));
    }

    [Fact(DisplayName = "A2S3-W1 상품 화면이 규격 바뀜 · 꺼짐을 받아 「기본 규격」 칸을 새로 채운다")]
    public void W1_상품_화면이_기본_규격_칸을_채운다()
    {
        var code = Code("src/HitPan.Web/Pages/ItemDetail.razor");
        Assert.Matches(@"<ItemSpecManager[^>]*DefaultSpecChanged=""OnDefaultSpecChanged""[^>]*SpecTurnedOff=""OnSpecTurnedOff""", code);
        Assert.Matches(@"OnDefaultSpecChanged\(string specValue\)\s*=>\s*_model\.Spec = specValue;", code);
        Assert.Matches(@"OnSpecTurnedOff\(string specValue\)[\s\S]{0,200}?_model\.Spec = null;", code);
    }

    [Fact(DisplayName = "A2S3-W2 「기본으로」 단추가 이미 있는 수정 입구를 부르고, 바뀐 뒤 부모에게 알린다")]
    public void W2_기본으로_단추()
    {
        var code = Code("src/HitPan.Web/Components/Common/ItemSpecManager.razor");
        Assert.Matches(@"MakeDefaultAsync\(context\)\)"">기본으로</MudButton>", code);
        Assert.Matches(@"PutAsJsonAsync\(\$""api/items/\{ItemId\}/specs/\{spec\.SpecId\}""[\s\S]{0,300}?isDefault = true", code);
        Assert.Equal(2, Regex.Matches(code, @"DefaultSpecChanged\.InvokeAsync\(").Count);   // 기본으로 넣기 · 기본으로 바꾸기
        Assert.Single(Regex.Matches(code, @"SpecTurnedOff\.InvokeAsync\("));
        Assert.Equal(3, Regex.Matches(code, @"ApiErrorText\.Extract\(").Count);             // 넣기 · 기본으로 · 끄기
    }

    [Fact(DisplayName = "A2S3-W3 특별단가를 다시 켜는 칸은 기간 두 칸보다 뒤에 있다")]
    public void W3_다시_켜기는_맨_뒤()
    {
        var code = Code("src/HitPan.Application/Services/PartnerService.cs");
        var start = code.IndexOf("public async Task UpsertSpecialPriceAsync", StringComparison.Ordinal);
        var end = code.IndexOf("public async Task DeleteSpecialPriceAsync", start, StringComparison.Ordinal);
        Assert.Matches(
            @"start_date\s*= IF\(is_active = 0, NULL, start_date\),\s*end_date\s*= IF\(is_active = 0, NULL, end_date\),\s*is_active\s*= 1\s*"""""";",
            code[start..end]);
    }
}
