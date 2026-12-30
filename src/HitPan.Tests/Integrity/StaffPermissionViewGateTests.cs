using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using HitPan.API.Controllers;
using HitPan.Application.DTOs.Permission;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using Xunit;
using FakeProxyOf = HitPan.Tests.Integrity.DataResetParentOnlyGateTests;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 <b>StaffPermissionViewGate</b> — 20261225 첫 바퀴 직원 권한 갈래 B (DC-753 · G-4 · G-5).
/// </summary>
/// <remarks>
/// <para>G-4 = 「전체허용」에 딸려 켜진 「직원 계정 관리」가 <b>저장 · 판정 · 화면에 내려 주는 값</b> 세 자리에서 모두 「없음」인가,
/// 그리고 대표님이 <b>따로 골라 준 단계는 그대로인가</b>.</para>
/// <para>G-5 = <c>GET api/users/my-level</c> 의 <c>viewMenus</c> 가 직원은 켠 메뉴만 · 대표는 전부 · 판정이 던지면 <c>null</c> 이고 200 인가.</para>
/// <para>실물 DB 를 쓰지 않는다 — 진짜 <see cref="PermissionService"/> 에 메모리 권한표(<see cref="MemoryDb"/>)를 물린다.
/// 메모리 표는 이 서비스가 쓰는 질의 다섯 꼴만 알고, 모르는 질의는 던진다(조용히 빈 값을 주지 않는다).</para>
/// </remarks>
public sealed class StaffPermissionViewGateTests
{
    private const string Tenant = "g4-tenant";
    private const string Staff = "g4-staff";
    private const string Owner = "g4-owner";

    private static PermissionService Service(MemoryDb db, string userId = Staff, string accountType = "tenant_user") =>
        new(db, new Who(Tenant, userId, accountType));

    private static MenuPermissionDto Row(string code, bool view = false, bool create = false, bool update = false, bool del = false, bool export = false) =>
        new() { MenuCode = code, CanView = view, CanCreate = create, CanUpdate = update, CanDelete = del, CanExport = export };

    private static MenuPermissionDto AllOn(string code) => Row(code, true, true, true, true, true);

    private static bool AnyOn(MenuPermissionDto r) => r.CanView || r.CanCreate || r.CanUpdate || r.CanDelete || r.CanExport;

    // ══ G-4 ⓐ — 다섯 칸을 다 켜서 보낸 저장 → 세 줄은 꺼져 저장 · 다른 메뉴는 켠 그대로 ══

    [Theory(DisplayName = "G-4 ⓐ 🔴 전체허용 저장 — 「직원 계정 관리」 세 줄은 모두 꺼져 저장되고 단계 0 · 함께 켠 「수금」은 그대로")]
    [InlineData(true)]  // 권한설정 화면 꼴: 세 줄을 다 보냄
    [InlineData(false)] // 옛 권한 화면 꼴: USERS 한 줄만 보냄
    public async Task G4a_전체허용_저장은_계정관리를_켜지_않는다(bool sendAllThree)
    {
        var db = new MemoryDb();
        var dto = new SavePermissionsDto { UserId = Staff, Permissions = { AllOn("COLLECTION"), AllOn("USERS") } };
        if (sendAllThree)
        {
            dto.Permissions.Add(AllOn("USERS_ACCOUNT"));
            dto.Permissions.Add(AllOn("USERS_SEAT"));
        }

        var svc = Service(db);
        await svc.SaveAsync(dto, Tenant);

        foreach (var code in PermissionService.UsersLevelCodes)
        {
            var saved = db.Find(Tenant, Staff, code);
            Assert.True(saved is not null, $"🔴 {code} 줄이 저장되지 않았다 — 세 줄은 늘 함께 저장한다.");
            Assert.False(AnyOn(saved!), $"🔴 전체허용으로 보낸 저장이 {code} 를 켰다 — 직원이 계정 관리 권한을 얻는다.");
        }
        Assert.Equal(0, await svc.GetUsersLevelAsync(Staff, Tenant));
        var collection = db.Find(Tenant, Staff, "COLLECTION");
        Assert.True(collection is { CanView: true, CanCreate: true, CanUpdate: true, CanDelete: true, CanExport: true },
            "🔴 전체허용이 다른 메뉴까지 껐다.");
    }

    [Fact(DisplayName = "결함 11 (지킴) 급여 담당 — 「급여」 다섯 칸을 켜서 저장하고 다시 읽으면 다섯 칸 그대로")]
    public async Task 급여_다섯칸_저장은_그대로()
    {
        var svc = Service(new MemoryDb());
        await svc.SaveAsync(new SavePermissionsDto { UserId = Staff, Permissions = { AllOn("PAYROLL") } }, Tenant);
        var shown = await svc.GetAsync(Staff, Tenant);
        Assert.True(shown!.Permissions.Single(p => p.MenuCode == "PAYROLL")
            is { CanView: true, CanCreate: true, CanUpdate: true, CanDelete: true, CanExport: true });
    }

    // ══ G-4 ⓑ — 이미 저장된 다섯 칸(업데이트 전에 전체허용 받은 직원 · 백업에서 되살아난 줄) ══

    [Theory(DisplayName = "G-4 ⓑ 🔴 이미 전체허용으로 저장된 직원 — 다시 저장하지 않아도 단계 0 · 권한 화면에는 「없음」으로 내려 감")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task G4b_이미_저장된_전체허용도_0단계(bool threeRowsStored)
    {
        var db = new MemoryDb();
        db.Put(Tenant, Staff, AllOn("ACCOUNTING"));
        db.Put(Tenant, Staff, AllOn("USERS"));
        if (threeRowsStored)
        {
            // 옛 저장은 뒤 두 줄의 보기 칸만 남겼다
            db.Put(Tenant, Staff, Row("USERS_ACCOUNT", view: true));
            db.Put(Tenant, Staff, Row("USERS_SEAT", view: true));
        }

        var svc = Service(db);
        Assert.Equal(0, await svc.GetUsersLevelAsync(Staff, Tenant));

        var shown = await svc.GetAsync(Staff, Tenant);
        Assert.NotNull(shown);
        foreach (var code in PermissionService.UsersLevelCodes)
        {
            Assert.False(AnyOn(shown.Permissions.Single(p => p.MenuCode == code)),
                $"🔴 판정은 0단계인데 화면에는 {code} 가 켜진 것으로 내려 간다 — 화면과 서버가 어긋난다.");
        }
        Assert.True(AnyOn(shown.Permissions.Single(p => p.MenuCode == "ACCOUNTING")), "🔴 다른 메뉴까지 꺼진 것으로 내려 갔다.");
    }

    // ══ G-4 ⓒ — 대표님이 따로 골라 준 단계는 그대로(DC-753 「막지 않음」) ══

    [Theory(DisplayName = "G-4 ⓒ 🔴 대표가 「직원 계정 관리」에서 따로 고른 단계 — 저장 · 판정 · 화면 셋 다 그 단계 그대로")]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task G4c_따로_고른_단계는_그대로(int level)
    {
        var db = new MemoryDb();
        var dto = new SavePermissionsDto { UserId = Staff };
        for (var i = 0; i < 3; i++) dto.Permissions.Add(Row(PermissionService.UsersLevelCodes[i], view: level >= i + 1));

        var svc = Service(db);
        await svc.SaveAsync(dto, Tenant);

        Assert.Equal(level, await svc.GetUsersLevelAsync(Staff, Tenant));
        var shown = await svc.GetAsync(Staff, Tenant);
        Assert.NotNull(shown);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(level >= i + 1, shown.Permissions.Single(p => p.MenuCode == PermissionService.UsersLevelCodes[i]).CanView);
        }
    }

    [Fact(DisplayName = "G-4 ⓒ2 🔴 네 칸 가운데 하나라도 꺼져 있으면 전체허용이 아님 — 단계 그대로 · 저장하면 남은 칸은 지워짐(다음에 잘못 읽히지 않게)")]
    public async Task G4c2_세칸만_켜진_것은_전체허용이_아니다()
    {
        Assert.False(PermissionService.IsUsersRowFromSelectAll(null));
        Assert.True(PermissionService.IsUsersRowFromSelectAll(AllOn("USERS")));
        MenuPermissionDto[] threeOfFour =
        [
            Row("USERS", true, false, true, true, true), Row("USERS", true, true, false, true, true),
            Row("USERS", true, true, true, false, true), Row("USERS", true, true, true, true, false),
        ];
        foreach (var r in threeOfFour) Assert.False(PermissionService.IsUsersRowFromSelectAll(r));

        var db = new MemoryDb();
        var svc = Service(db);
        await svc.SaveAsync(new SavePermissionsDto
        {
            UserId = Staff,
            Permissions = { Row("USERS", true, true, true, true), Row("USERS_ACCOUNT", view: true) }
        }, Tenant);

        Assert.Equal(2, await svc.GetUsersLevelAsync(Staff, Tenant));
        var users = db.Find(Tenant, Staff, "USERS");
        Assert.True(users is { CanView: true, CanCreate: false, CanUpdate: false, CanDelete: false, CanExport: false },
            "🔴 USERS 줄의 네 칸이 남았다 — 다음에 「전체허용에 딸려 켜진 것」으로 잘못 읽힐 수 있다.");
    }

    // ══ G-4 ⓔ — 옛 판에서 전체허용을 누른 뒤 단계를 따로 고른 직원 ══

    /// <summary>
    /// 옛 판이 남긴 자료 꼴: 전체허용은 세 줄 다섯 칸을 모두 켰고, 그 뒤 단계를 고르면 보기 칸만 바뀌었다.
    /// 옛 저장은 뒤 두 줄의 네 칸만 껐다. 그래서 <c>USERS</c> 줄의 네 칸이 남는다.
    /// </summary>
    private static MenuPermissionDto[] OldSelectAllThenLevel(int level) =>
    [
        Row("USERS", level >= 1, true, true, true, true),
        Row("USERS_ACCOUNT", view: level >= 2),
        Row("USERS_SEAT", view: level >= 3),
    ];

    [Theory(DisplayName = "G-4 ⓔ 🔴 옛 판에서 전체허용 뒤 단계를 따로 고른 직원 — 2단계는 그대로 · 1 · 3단계는 전체허용만 누른 것과 자료가 같아 0 · 판정 = 화면 = 그대로 다시 저장한 뒤")]
    [InlineData(0, 0)]
    [InlineData(1, 0)] // 단계가 생기기 전의 전체허용을 다시 저장한 직원 · 옛 권한 화면의 전체 허용과 같은 꼴 → 막는 쪽
    [InlineData(2, 2)] // 전체허용은 두 줄을 함께 켠다 → 2 켜짐 · 3 꺼짐은 따로 골라야만 생긴다(DC-753 「막지 않음」)
    [InlineData(3, 0)] // 전체허용만 누른 것과 세 줄이 똑같다 → 막는 쪽
    public async Task G4e_전체허용_뒤에_고른_단계(int picked, int expected)
    {
        var db = new MemoryDb();
        foreach (var r in OldSelectAllThenLevel(picked)) db.Put(Tenant, Staff, r);
        db.Put(Tenant, Staff, AllOn("COLLECTION"));

        var svc = Service(db);
        Assert.Equal(expected, await svc.GetUsersLevelAsync(Staff, Tenant));
        Assert.Equal(PermissionService.UsersLevelCodes.Take(expected).Append("COLLECTION").Order(StringComparer.Ordinal),
            (await svc.GetViewableMenusAsync(Staff, Tenant)).Order(StringComparer.Ordinal));

        var shown = await svc.GetAsync(Staff, Tenant);
        Assert.NotNull(shown);
        AssertClean(expected, code => shown.Permissions.Single(p => p.MenuCode == code), "화면에 내려 주는 값");

        // 대표님이 다른 권한만 고치려고 받은 값을 그대로 저장해도 단계가 안 바뀐다 · 저장 뒤에는 네 칸이 안 남는다
        await svc.SaveAsync(new SavePermissionsDto { UserId = Staff, Permissions = shown.Permissions }, Tenant);
        Assert.Equal(expected, await svc.GetUsersLevelAsync(Staff, Tenant));
        AssertClean(expected, code => db.Find(Tenant, Staff, code)!, "저장된 값");
    }

    [Fact(DisplayName = "G-4 ⓔ2 🔴 네 칸이 켜진 채 보낸 저장(업데이트 전에 열어 둔 화면) — 2단계는 2로 저장 · 네 칸은 지워짐 / 0으로 보이던 직원에게 1 · 3을 다시 고르면 그 단계")]
    public async Task G4e2_다시_고르면_모호하지_않다()
    {
        var db = new MemoryDb();
        var svc = Service(db);
        await svc.SaveAsync(new SavePermissionsDto
        {
            UserId = Staff,
            Permissions =
            {
                AllOn("USERS"), AllOn("USERS_ACCOUNT"), Row("USERS_SEAT", false, true, true, true, true)
            }
        }, Tenant);
        Assert.Equal(2, await svc.GetUsersLevelAsync(Staff, Tenant));
        AssertClean(2, code => db.Find(Tenant, Staff, code)!, "저장된 값");

        foreach (var level in new[] { 1, 3 })
        {
            foreach (var r in OldSelectAllThenLevel(level)) db.Put(Tenant, Staff, r);
            var shown = (await svc.GetAsync(Staff, Tenant))!.Permissions;
            for (var i = 0; i < 3; i++) shown.Single(p => p.MenuCode == PermissionService.UsersLevelCodes[i]).CanView = level >= i + 1;
            await svc.SaveAsync(new SavePermissionsDto { UserId = Staff, Permissions = shown }, Tenant);
            Assert.Equal(level, await svc.GetUsersLevelAsync(Staff, Tenant));
        }
    }

    /// <summary>세 줄이 단계와 같고(보기 칸) 나머지 네 칸은 꺼져 있나.</summary>
    private static void AssertClean(int level, Func<string, MenuPermissionDto> row, string where)
    {
        for (var i = 0; i < 3; i++)
        {
            var code = PermissionService.UsersLevelCodes[i];
            var r = row(code);
            Assert.True(r.CanView == level >= i + 1, $"🔴 {where} — {code} 보기 칸이 판정({level}단계)과 다르다.");
            Assert.False(r.CanCreate || r.CanUpdate || r.CanDelete || r.CanExport,
                $"🔴 {where} — {code} 의 네 칸이 남았다. 다음에 읽을 때 단계가 모호해진다.");
        }
    }

    // ══ G-4 ⓕ — 한 번의 저장은 한 거래(20261227 DF-E-009-②) ══

    [Theory(DisplayName = "G-4 ⓕ 🔴 권한 저장이 도중에 멈추면(실패 · 취소) 모든 줄이 저장 전 그대로 · 단계 그대로 — 다시 저장하면 모두 바뀜")]
    [InlineData("USERS_ACCOUNT", false)]
    [InlineData("USERS_ACCOUNT", true)]
    [InlineData("USERS_SEAT", false)]
    [InlineData("USERS_SEAT", true)]
    public async Task G4f_저장은_모두_바뀌거나_그대로(string stopAt, bool cancel)
    {
        var db = new MemoryDb();
        foreach (var code in PermissionService.UsersLevelCodes) db.Put(Tenant, Staff, AllOn(code));
        db.Put(Tenant, Staff, Row("COLLECTION", view: true));
        var svc = Service(db);
        SavePermissionsDto Dto() => new()
        {
            UserId = Staff,
            Permissions = { AllOn("COLLECTION"), AllOn("USERS"), AllOn("USERS_ACCOUNT"), AllOn("USERS_SEAT") }
        };
        Assert.Equal(0, await svc.GetUsersLevelAsync(Staff, Tenant));

        using var cts = new CancellationTokenSource();
        var stopped = 0;
        db.BeforeWrite = menu =>
        {
            if (menu != stopAt) return;
            stopped++;
            if (cancel) { cts.Cancel(); cts.Token.ThrowIfCancellationRequested(); }
            throw new InvalidOperationException("시험 — 저장 도중 멈춤");
        };
        if (cancel) await Assert.ThrowsAnyAsync<OperationCanceledException>(() => svc.SaveAsync(Dto(), Tenant, cts.Token));
        else await Assert.ThrowsAsync<InvalidOperationException>(() => svc.SaveAsync(Dto(), Tenant));

        Assert.Equal(1, stopped); // 대조군 — 도중에 멈춘 것이 맞다
        Assert.False(db.InTransaction, "🔴 멈춘 저장이 거래를 열어 둔 채 끝났다.");
        foreach (var code in PermissionService.UsersLevelCodes)
        {
            var row = db.Find(Tenant, Staff, code)!;
            Assert.True(row.CanView && row.CanCreate && row.CanUpdate && row.CanDelete && row.CanExport, $"🔴 멈춘 저장이 {code} 줄을 바꿨다.");
        }
        var other = db.Find(Tenant, Staff, "COLLECTION")!;
        Assert.True(other.CanView && !other.CanCreate, "🔴 멈춘 저장이 「수금」 줄을 바꿨다.");
        Assert.Equal(0, await svc.GetUsersLevelAsync(Staff, Tenant));

        db.BeforeWrite = null;
        await svc.SaveAsync(Dto(), Tenant);
        Assert.False(db.InTransaction);
        Assert.True(db.Find(Tenant, Staff, "COLLECTION")!.CanCreate, "🔴 끝까지 간 저장이 남지 않았다(확정 빠짐).");
        foreach (var code in PermissionService.UsersLevelCodes)
            Assert.False(AnyOn(db.Find(Tenant, Staff, code)!), $"🔴 끝까지 간 저장이 {code} 줄에 남지 않았다.");
        Assert.Equal(0, await svc.GetUsersLevelAsync(Staff, Tenant));
    }

    // ══ G-4 ⓓ — 대표계정은 늘 3단계 ══

    [Fact(DisplayName = "G-4 ⓓ 🔴 대표계정 — 저장된 줄과 상관없이 단계 3(권한표를 읽지 않음)")]
    public async Task G4d_대표는_3단계()
    {
        var db = new MemoryDb();
        db.Put(Tenant, Owner, AllOn("USERS"));
        Assert.Equal(3, await Service(db, Owner, "tenant_admin").GetUsersLevelAsync(Owner, Tenant));
        Assert.Equal(0, db.Reads);
    }

    // ══ G-5 — 볼 수 있는 메뉴 ══

    [Fact(DisplayName = "G-5 ⓐ 🔴 viewMenus — 직원은 「조회」 를 켠 메뉴만(등록만 켠 것 · 남의 회사 · 남의 줄은 빠짐) · 권한 0 이면 빈 목록")]
    public async Task G5a_직원은_켠_메뉴만()
    {
        var db = new MemoryDb();
        db.Put(Tenant, Staff, Row("COLLECTION", view: true));
        db.Put(Tenant, Staff, Row("HR", view: true));
        db.Put(Tenant, Staff, Row("PAYMENT", create: true));
        db.Put(Tenant, "g4-other", Row("ACCOUNTING", view: true));
        db.Put("g4-other-tenant", Staff, Row("CERTIFICATE", view: true));

        Assert.Equal(new[] { "COLLECTION", "HR" }, await Service(db).GetViewableMenusAsync(Staff, Tenant));
        Assert.Empty(await Service(new MemoryDb()).GetViewableMenusAsync(Staff, Tenant));
    }

    [Fact(DisplayName = "G-5 ⓑ 🔴 viewMenus 의 「직원 계정 관리」 세 코드 — 단계 판정 그대로(전체허용에 딸린 것은 빠짐 · 2단계로 고른 직원은 앞 두 코드)")]
    public async Task G5b_계정관리_코드는_단계를_따른다()
    {
        var all = new MemoryDb();
        all.Put(Tenant, Staff, AllOn("COLLECTION"));
        all.Put(Tenant, Staff, AllOn("USERS"));
        all.Put(Tenant, Staff, Row("USERS_ACCOUNT", view: true));
        all.Put(Tenant, Staff, Row("USERS_SEAT", view: true));
        Assert.Equal(new[] { "COLLECTION" }, await Service(all).GetViewableMenusAsync(Staff, Tenant));

        var chosen = new MemoryDb();
        chosen.Put(Tenant, Staff, Row("USERS_ACCOUNT", view: true)); // 아래 단계 줄이 없어도 위가 품는다
        Assert.Equal(new[] { "USERS", "USERS_ACCOUNT" }, await Service(chosen).GetViewableMenusAsync(Staff, Tenant));
    }

    [Fact(DisplayName = "G-5 ⓒ 🔴 viewMenus — 대표는 메뉴 전부(권한 화면이 받는 목록과 같은 코드 · 같은 차례)")]
    public async Task G5c_대표는_전부()
    {
        var db = new MemoryDb();
        var svc = Service(db, Owner, "tenant_admin");
        var menus = await svc.GetViewableMenusAsync(Owner, Tenant);
        Assert.Equal(0, db.Reads);
        var shown = await svc.GetAsync(Owner, Tenant);
        Assert.NotNull(shown);
        Assert.Equal(shown.Permissions.Select(p => p.MenuCode), menus);
        Assert.Contains("ACCOUNTING", menus);
    }

    [Fact(DisplayName = "G-5 ⓓ 🔴 my-level — viewMenus 칸이 (내 userId · 내 tenantId) 로 부른 판정 그대로 실림 · 기존 네 칸 그대로")]
    public async Task G5d_my_level_칸()
    {
        var db = new MemoryDb();
        db.Put(Tenant, Staff, Row("COLLECTION", view: true));
        db.Put(Tenant, Staff, Row("APPROVAL", view: true));

        var result = await Controller().GetMyLevel(Service(db), NoGate(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<UserController>.Instance, default);

        Assert.Equal(new[] { "COLLECTION", "APPROVAL" }, Assert.IsType<List<string>>(Prop(result, "viewMenus")));
        Assert.Equal(0, Prop(result, "level"));
        Assert.Equal(false, Prop(result, "isAdmin"));
        Assert.Equal(true, Prop(result, "approvalView"));
        Assert.NotNull(Prop(result, "dataResetGate"));
    }

    [Fact(DisplayName = "G-5 ⓔ 🔴 my-level — 볼 수 있는 메뉴 판정이 예외를 던져도 200 · 기존 칸 그대로 · viewMenus = null(화면은 옛 동작 = 부르고 서버가 판정)")]
    public async Task G5e_판정_실패해도_200_null()
    {
        var asked = 0;
        var permission = FakeProxyOf.FakeProxy<IPermissionService>.Create(m => m.Name switch
        {
            "GetUsersLevelAsync" => Task.FromResult(2),
            "HasPermissionAsync" => Task.FromResult(true),
            "GetViewableMenusAsync" => Fail(),
            _ => throw new NotSupportedException(m.Name)
        });

        var result = await Controller().GetMyLevel(permission, NoGate(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<UserController>.Instance, default);

        Assert.Equal(1, asked);
        Assert.Null(Prop(result, "viewMenus"));
        Assert.Equal(2, Prop(result, "level"));
        Assert.Equal(true, Prop(result, "approvalView"));

        Task<List<string>> Fail()
        {
            asked++;
            return Task.FromException<List<string>>(new InvalidOperationException("g5 판정 실패"));
        }
    }

    [Theory(DisplayName = "G-5 ⓕ 🔴 첫 화면이 읽는 판정 — 옛 서버(칸 없음) = 옛 동작 · 칸이 null(서버 판정 실패) = 「못 받음」 · 목록 = 켠 메뉴만")]
    [InlineData("{\"level\":0}", true)]
    [InlineData("{\"level\":0,\"viewMenus\":null}", null)]
    [InlineData("{\"level\":0,\"viewMenus\":[]}", false)]
    [InlineData("{\"level\":0,\"viewMenus\":[\"HR\"]}", false)]
    [InlineData("{\"level\":0,\"viewMenus\":[\"accounting\"]}", true)]
    public void G5f_못_받음과_권한없음은_다르다(string json, bool? expected)
    {
        var web = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        var me = System.Text.Json.JsonSerializer.Deserialize<HitPan.Web.Services.UsersLevelModel>(json, web);
        Assert.Equal(expected, HitPan.Web.Services.UsersLevelModel.CanViewOrUnknown(me, "ACCOUNTING"));
        Assert.Null(HitPan.Web.Services.UsersLevelModel.CanViewOrUnknown(null, "ACCOUNTING")); // my-level 자체를 못 받음
        // 돈을 안 그리는 자리(업체 화면)의 옛 동작은 그대로 — 못 받으면 부르고 서버가 판정
        Assert.Equal(expected ?? true, HitPan.Web.Services.UsersLevelModel.CanView(me, "ACCOUNTING"));
    }

    // ══ 결함 13 · 15 — 단추를 그릴 재료(menuActions) ══

    [Fact(DisplayName = "결함 13 · 15 🔴 menuActions — 직원은 저장된 칸 그대로(출력 포함) · 조회만 켠 메뉴 · 남의 줄 · 「직원 계정 관리」는 없음")]
    public async Task 동작표_직원은_저장된_칸_그대로()
    {
        var db = new MemoryDb();
        db.Put(Tenant, Staff, Row("HR_PROXY", create: true));
        db.Put(Tenant, Staff, Row("ACCOUNTING", view: true, update: true, export: true));
        db.Put(Tenant, Staff, Row("COLLECTION", view: true));
        db.Put(Tenant, Staff, AllOn("USERS"));
        db.Put(Tenant, "g4-other", AllOn("ITEM"));
        db.Put("g4-other-tenant", Staff, AllOn("BOM"));

        var result = await Controller().GetMyLevel(Service(db), NoGate(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<UserController>.Instance, default);

        var actions = Assert.IsType<Dictionary<string, MenuActionsDto>>(Prop(result, "menuActions"));
        Assert.Equal(new[] { "ACCOUNTING", "HR_PROXY" }, actions.Keys.OrderBy(x => x, StringComparer.Ordinal));
        Assert.Equal(new MenuActionsDto(true, false, false, false), actions["HR_PROXY"]);
        Assert.Equal(new MenuActionsDto(false, true, false, true), actions["ACCOUNTING"]);
    }

    [Fact(DisplayName = "결함 13 · 15 🔴 menuActions — 대표는 권한표를 읽지 않고 모든 메뉴의 네 동작이 참")]
    public async Task 동작표_대표는_전부()
    {
        var db = new MemoryDb();
        var actions = await Service(db, Owner, "tenant_admin").GetMenuActionsAsync(Owner, Tenant);
        Assert.Equal(0, db.Reads);
        Assert.Contains("HR_PROXY", actions.Keys);
        Assert.Contains("ACCOUNTING", actions.Keys);
        Assert.All(actions.Values, a => Assert.Equal(new MenuActionsDto(true, true, true, true), a));
    }

    [Fact(DisplayName = "결함 13 · 15 🔴 menuActions — 판정이 실패하면 200 · null · 다른 칸은 그대로")]
    public async Task 동작표_실패는_null()
    {
        var asked = 0;
        var permission = FakeProxyOf.FakeProxy<IPermissionService>.Create(m =>
        {
            switch (m.Name)
            {
                case "GetUsersLevelAsync": return Task.FromResult(0);
                case "HasPermissionAsync": return Task.FromResult(true);
                case "GetViewableMenusAsync": return Task.FromResult(new List<string> { "HR" });
                case "GetMenuActionsAsync":
                    asked++;
                    return Task.FromException<Dictionary<string, MenuActionsDto>>(new InvalidOperationException("시험"));
                default: throw new NotSupportedException(m.Name);
            }
        });

        var result = await Controller().GetMyLevel(permission, NoGate(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<UserController>.Instance, default);

        Assert.Equal(1, asked);
        Assert.Null(Prop(result, "menuActions"));
        Assert.Equal(new[] { "HR" }, Assert.IsType<List<string>>(Prop(result, "viewMenus")));
    }

    [Theory(DisplayName = "결함 13 · 15 🔴 화면 판정 — 서버가 준 글을 그대로 읽어 켠 동작만 참 · 못 받으면 모두 거짓 · 대표는 모두 참")]
    [InlineData("{\"level\":0}", false, false, false)]
    [InlineData("{\"level\":0,\"menuActions\":null}", false, false, false)]
    [InlineData("{\"level\":0,\"menuActions\":{}}", false, false, false)]
    [InlineData("{\"level\":0,\"menuActions\":{\"HR_PROXY\":{\"create\":true,\"update\":false,\"delete\":false,\"export\":true}}}", true, false, true)]
    [InlineData("{\"level\":0,\"menuActions\":{\"HR\":{\"create\":true,\"update\":true,\"delete\":true,\"export\":true}}}", false, false, false)]
    public void 동작표_화면_판정(string json, bool create, bool update, bool export)
    {
        var web = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        var me = System.Text.Json.JsonSerializer.Deserialize<HitPan.Web.Services.UsersLevelModel>(json, web);
        var staff = HitPan.Web.Services.UsersLevelModel.ActionsOf(me, isOwner: false, "HR_PROXY");
        Assert.Equal((create, update, export), (staff.Create, staff.Update, staff.Export));
        var owner = HitPan.Web.Services.UsersLevelModel.ActionsOf(null, isOwner: true, "HR_PROXY");
        Assert.True(owner is { Create: true, Update: true, Delete: true, Export: true });
        Assert.False(HitPan.Web.Services.UsersLevelModel.ActionsOf(null, isOwner: false, "HR_PROXY").Create);
    }

    [Fact(DisplayName = "결함 13 · 15 🔴 서버가 준 menuActions 를 화면 모형이 그대로 읽는다(칸 이름 · 메뉴 코드 짝)")]
    public void 동작표_서버와_화면_짝()
    {
        var web = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        var json = System.Text.Json.JsonSerializer.Serialize(
            new { level = 0, menuActions = new Dictionary<string, MenuActionsDto> { ["HR_PROXY"] = new(true, false, true, false) } }, web);
        var me = System.Text.Json.JsonSerializer.Deserialize<HitPan.Web.Services.UsersLevelModel>(json, web);
        var a = HitPan.Web.Services.UsersLevelModel.ActionsOf(me, isOwner: false, "HR_PROXY");
        Assert.Equal((true, false, true, false), (a.Create, a.Update, a.Delete, a.Export));
    }

    // ══ 받침 ══

    private static UserController Controller()
    {
        var c = new UserController(userService: null!);
        var http = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        http.Items["TenantId"] = Tenant;
        http.Items["UserId"] = Staff;
        http.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
            new[] { new System.Security.Claims.Claim("account_type", "tenant_user") }, "g5"));
        c.ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext { HttpContext = http };
        return c;
    }

    private static IDataResetService NoGate() =>
        FakeProxyOf.FakeProxy<IDataResetService>.Create(m => throw new NotSupportedException(m.Name));

    /// <summary>응답이 200 인지 먼저 보고 칸을 읽는다. 칸 자체가 없으면 빨강(null 값과 구별).</summary>
    private static object? Prop(Microsoft.AspNetCore.Mvc.IActionResult result, string name)
    {
        var value = Assert.IsType<Microsoft.AspNetCore.Mvc.OkObjectResult>(result).Value;
        var prop = value?.GetType().GetProperty(name);
        Assert.True(prop is not null, $"🔴 my-level 응답에 {name} 칸이 없다.");
        return prop!.GetValue(value);
    }

    private sealed record Who(string TenantId, string UserId, string AccountType) : ICurrentTenant;

    /// <summary>메모리 권한표 — <see cref="PermissionService"/> 가 쓰는 질의만 안다.</summary>
    private sealed class MemoryDb : DbConnection
    {
        private readonly Dictionary<(string Tenant, string User, string Menu), MenuPermissionDto> _rows = new();
        private ConnectionState _state = ConnectionState.Closed;

        public int Reads { get; private set; }

        // 20261227 DF-E-009-② — 거래 흉내: 열 때 사본을 뜨고, 확정 없이 끝나면 되돌린다.
        private Tx? _tx;
        public bool InTransaction => _tx is not null;
        /// <summary>한 줄을 쓰기 직전에 불린다(메뉴 코드) — 저장이 도중에 멈추는 것을 만드는 자리.</summary>
        public Action<string>? BeforeWrite { get; set; }

        public void Put(string tenant, string user, MenuPermissionDto row) => _rows[(tenant, user, row.MenuCode)] = row;

        public MenuPermissionDto? Find(string tenant, string user, string menu) => _rows.GetValueOrDefault((tenant, user, menu));

        public DbDataReader Read(string sql, Func<string, object?> arg)
        {
            Reads++;
            if (sql.Contains("FROM employees e", StringComparison.Ordinal))
            {
                var key = (string)arg("Key")!;
                return Table(["EmployeeId", "UserId", "EmpName", "EmpNo", "Position", "Role"], typeof(string),
                    [[key, key, "시험 직원", "E-1", DBNull.Value, "User"]]);
            }
            if (sql.Contains("FROM users", StringComparison.Ordinal)) return Table(["n"], typeof(int), []);   // 없어진 계정이 아니다
            if (!sql.Contains("FROM user_permissions", StringComparison.Ordinal)) throw new NotSupportedException(sql);

            var mine = _rows.Where(r => r.Key.Tenant == (string)arg("TenantId")! && r.Key.User == (string)arg("UserId")!).Select(r => r.Value);
            if (sql.Contains("menu_code = @MenuCode", StringComparison.Ordinal))
            {
                Assert.Contains("can_view", sql, StringComparison.Ordinal);
                return Table(["v"], typeof(int), mine.Where(r => r.MenuCode == (string)arg("MenuCode")!).Select(r => new object[] { r.CanView ? 1 : 0 }));
            }
            if (sql.Contains("menu_code IN ('USERS'", StringComparison.Ordinal))
                mine = mine.Where(r => PermissionService.UsersLevelCodes.Contains(r.MenuCode));
            if (sql.Contains("can_view = 1", StringComparison.Ordinal))
                mine = mine.Where(r => r.CanView);
            if (sql.Contains("can_create", StringComparison.Ordinal))
            {
                var t = new DataTable();
                t.Columns.Add("MenuCode", typeof(string));
                foreach (var c in new[] { "CanView", "CanCreate", "CanUpdate", "CanDelete", "CanExport" }) t.Columns.Add(c, typeof(bool));
                foreach (var r in mine) t.Rows.Add(r.MenuCode, r.CanView, r.CanCreate, r.CanUpdate, r.CanDelete, r.CanExport);
                return t.CreateDataReader();
            }
            if (sql.TrimStart().StartsWith("SELECT menu_code", StringComparison.Ordinal))
                return Table(["menu_code"], typeof(string), mine.Select(r => new object[] { r.MenuCode }));
            throw new NotSupportedException(sql);
        }

        public int Write(string sql, Func<string, object?> arg)
        {
            if (!sql.Contains("INSERT INTO user_permissions", StringComparison.Ordinal)) throw new NotSupportedException(sql);
            bool On(string name) => Convert.ToInt32(arg(name), System.Globalization.CultureInfo.InvariantCulture) == 1;
            BeforeWrite?.Invoke((string)arg("MenuCode")!);
            Put((string)arg("TenantId")!, (string)arg("UserId")!,
                Row((string)arg("MenuCode")!, On("CanView"), On("CanCreate"), On("CanUpdate"), On("CanDelete"), On("CanExport")));
            return 1;
        }

        private static DataTableReader Table(string[] columns, Type type, IEnumerable<object[]> rows)
        {
            var t = new DataTable();
            foreach (var c in columns) t.Columns.Add(c, type);
            foreach (var r in rows) t.Rows.Add(r);
            return t.CreateDataReader();
        }

        [AllowNull] public override string ConnectionString { get; set; } = "";
        public override string Database => "memory";
        public override string DataSource => "memory";
        public override string ServerVersion => "0";
        public override ConnectionState State => _state;
        public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();
        public override void Open() => _state = ConnectionState.Open;
        public override void Close() => _state = ConnectionState.Closed;
        // ⬛ [낡은 줄 · 20261227] protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => throw new NotSupportedException();
        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) =>
            _tx is null ? _tx = new Tx(this, isolationLevel) : throw new InvalidOperationException("거래가 이미 열려 있다.");

        private sealed class Tx(MemoryDb db, IsolationLevel level) : DbTransaction
        {
            private readonly Dictionary<(string, string, string), MenuPermissionDto> _before = new(db._rows);

            public override IsolationLevel IsolationLevel => level;
            protected override DbConnection? DbConnection => db;

            public override void Commit()
            {
                if (db._tx != this) throw new InvalidOperationException("이미 끝난 거래다.");
                db._tx = null;
            }

            public override void Rollback()
            {
                if (db._tx != this) throw new InvalidOperationException("이미 끝난 거래다.");
                db._rows.Clear();
                foreach (var (key, row) in _before) db._rows[key] = row;
                db._tx = null;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && db._tx == this) Rollback();
                base.Dispose(disposing);
            }
        }

        /// <summary>실물 드라이버처럼 — 거래가 열려 있으면 그 거래를 단 명령만 받는다.</summary>
        private void CheckTransaction(DbTransaction? used)
        {
            if (used != _tx) throw new InvalidOperationException("열린 거래와 명령의 거래가 다르다.");
        }
        protected override DbCommand CreateDbCommand() => new Command(this);

        private sealed class Command(MemoryDb db) : DbCommand
        {
            // 매개변수 담는 그릇만 빌린다(연결 · 실행 0)
            private readonly MySqlConnector.MySqlCommand _bag = new();

            private object? Arg(string name)
            {
                foreach (DbParameter p in _bag.Parameters)
                    if (string.Equals(p.ParameterName.TrimStart('@'), name, StringComparison.OrdinalIgnoreCase)) return p.Value;
                throw new NotSupportedException($"매개변수 {name} 없음");
            }

            [AllowNull] public override string CommandText { get; set; } = "";
            public override int CommandTimeout { get; set; }
            public override CommandType CommandType { get; set; } = CommandType.Text;
            public override bool DesignTimeVisible { get; set; }
            public override UpdateRowSource UpdatedRowSource { get; set; }
            protected override DbConnection? DbConnection { get; set; } = db;
            protected override DbParameterCollection DbParameterCollection => _bag.Parameters;
            protected override DbTransaction? DbTransaction { get; set; }
            public override void Cancel() { }
            public override void Prepare() { }
            protected override DbParameter CreateDbParameter() => new MySqlConnector.MySqlParameter();
            protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
            {
                db.CheckTransaction(DbTransaction);
                return db.Read(CommandText, Arg);
            }

            public override int ExecuteNonQuery()
            {
                db.CheckTransaction(DbTransaction);
                return db.Write(CommandText, Arg);
            }
            public override object? ExecuteScalar() => throw new NotSupportedException(CommandText);

            protected override void Dispose(bool disposing)
            {
                if (disposing) _bag.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
