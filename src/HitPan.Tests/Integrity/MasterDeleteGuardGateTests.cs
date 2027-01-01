using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;
using Dapper;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Web.Services;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 업체 · 상품 삭제 막기(DF-E-032-— · DF-E-042-— · 2026-12-27) — 실제 <see cref="PartnerService"/> · <see cref="ItemService"/> 를
/// 출하 DDL 로 만든 격리 DB 에서 부른다. 운영 무접촉(#39).
/// </summary>
/// <remarks>
/// 막혀야 하는 것과 <b>그대로 지워져야 하는 것</b>을 같이 잰다 — 늘 막기만 해도 앞쪽은 초록이라서다.
/// 사례마다 회사를 새로 만들어 서로 안 섞인다.
/// </remarks>
[Collection("DeviceAndKeyGate")]
public sealed class MasterDeleteGuardGateTests : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private readonly LegacyBalanceMatchDbFixture _fx;
    private readonly string _t = Guid.NewGuid().ToString();

    public MasterDeleteGuardGateTests(LegacyBalanceMatchDbFixture fx) => _fx = fx;

    /// <summary>전표 표 하나. 표마다 번호 · 날짜 칸 이름과 꼭 채워야 하는 칸이 다르다.</summary>
    private sealed record Doc(string Label, string Head, string Id, string No, string Date, string ExtraCols, string ExtraVals,
        string Lines, string LineId, string LineCols, string LineVals);

    private const string Money = ", supply_amount, vat_amount";

    private static readonly Dictionary<string, Doc> Docs = new()
    {
        ["quotation"] = new("견적서", "quotations", "quote_id", "quote_no", "quote_date", "", "",
            "quotation_items", "id", ", qty, unit_price, amount", ", 1, 1, 1"),
        ["sales_order"] = new("수주서", "sales_orders", "order_id", "order_no", "order_date",
            ", total_amount, vat_amount, created_at, updated_at", ", 0, 0, NOW(6), NOW(6)",
            "sales_order_items", "order_item_id", ", tenant_id, ordered_qty, delivered_qty, unit_price, item_status" + Money, ", @T, 1, 0, 1, 'open', 1, 0"),
        ["sales_delivery"] = new("거래명세서", "sales_deliveries", "delivery_id", "delivery_no", "delivery_date",
            ", source_type, total_amount, vat_amount, created_at, updated_at", ", 'direct', 0, 0, NOW(6), NOW(6)",
            "sales_delivery_items", "delivery_item_id", ", tenant_id, qty, unit_price" + Money, ", @T, 1, 1, 1, 0"),
        ["sales_return"] = new("판매반품", "sales_returns", "return_id", "return_no", "return_date", "", "",
            "sales_return_items", "return_item_id", ", tenant_id, qty, unit_price" + Money, ", @T, 1, 1, 1, 0"),
        ["purchase_order"] = new("발주서", "purchase_orders", "po_id", "po_no", "po_date",
            ", total_amount, vat_amount, created_at, updated_at", ", 0, 0, NOW(6), NOW(6)",
            "purchase_order_items", "po_item_id", ", tenant_id, ordered_qty, received_qty, unit_price, item_status" + Money, ", @T, 1, 0, 1, 'open', 1, 0"),
        ["purchase_receipt"] = new("매입명세서", "purchase_receipts", "receipt_id", "receipt_no", "receipt_date",
            ", source_type, total_amount, vat_amount, created_at", ", 'direct', 0, 0, NOW(6)",
            "purchase_receipt_items", "receipt_item_id", ", tenant_id, qty, unit_price" + Money, ", @T, 1, 1, 1, 0"),
        ["purchase_return"] = new("매입반품", "purchase_returns", "return_id", "return_no", "return_date", "", "",
            "purchase_return_items", "return_item_id", ", tenant_id, qty, unit_price" + Money, ", @T, 1, 1, 1, 0"),
    };

    /// <summary>금액 0원 전표라 상태만 잰다(돈은 따로 잰다).</summary>
    public static TheoryData<string, string> 막는_전표() => new()
    {
        { "quotation", "draft" }, { "quotation", "submitted" }, { "quotation", "accepted" },
        { "sales_order", "draft" }, { "sales_order", "quotation" }, { "sales_order", "order" }, { "sales_order", "confirmed" }, { "sales_order", "partial" },
        { "sales_delivery", "draft" },
        { "sales_return", "draft" },
        { "purchase_order", "draft" }, { "purchase_order", "ordered" }, { "purchase_order", "partial" },
        { "purchase_receipt", "draft" },
        { "purchase_return", "draft" },
    };

    public static TheoryData<string, string> 끝난_전표() => new()
    {
        { "quotation", "rejected" }, { "quotation", "expired" }, { "quotation", "converted" },
        { "sales_order", "closed" }, { "sales_order", "invoiced" }, { "sales_order", "cancelled" },
        { "sales_delivery", "confirmed" }, { "sales_delivery", "cancelled" },
        { "sales_return", "confirmed" }, { "sales_return", "canceled" },
        { "purchase_order", "received" }, { "purchase_order", "cancelled" },
        { "purchase_receipt", "confirmed" }, { "purchase_receipt", "cancelled" },
        { "purchase_return", "confirmed" }, { "purchase_return", "canceled" },
    };

    // ── 준비 ──

    private bool Skip(string name) => !_fx.Available && DbGateEnvironment.SkipOrFail("MasterDeleteGuardGate " + name);

    private async Task<MySqlConnection> OpenAsync()
    {
        var db = new MySqlConnection(_fx.DbConnString());
        await db.OpenAsync();
        return db;
    }

    private static PartnerService Partners(MySqlConnection db)
        => new(Mock.Of<ICurrentTenant>(), Mock.Of<IPartnerBalanceRepository>(), db, Mock.Of<IGeocodingService>());

    /// <summary>사람을 안 적으면 대표가 지운다.</summary>
    private static ItemService Items(MySqlConnection db, IAuditService? audit = null, string? staff = null)
        => new(db, audit ?? Mock.Of<IAuditService>(), MasterDeleteGuardGateBomNameTests.Services(db, staff));

    private static async Task<string> NewPartnerAsync(MySqlConnection db, string tenant, string name = "시험업체")
    {
        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO partners (partner_id, tenant_id, partner_code, partner_name, partner_type, is_active, created_at, updated_at)
            VALUES (@Id, @T, LEFT(@Id, 18), @Name, 'both', 1, NOW(6), NOW(6))
            """, new { Id = id, T = tenant, Name = name });
        return id;
    }

    private static async Task<string> NewItemAsync(MySqlConnection db, string tenant, string name = "시험상품")
    {
        var id = Guid.NewGuid().ToString();
        await db.ExecuteAsync("""
            INSERT INTO items (item_id, tenant_id, item_code, item_name, item_type, unit, is_active, created_at, updated_at)
            VALUES (@Id, @T, LEFT(@Id, 18), @Name, 'product', 'EA', 1, NOW(6), NOW(6))
            """, new { Id = id, T = tenant, Name = name });
        return id;
    }

    /// <summary>전표 한 장(머리 + 품목이 있으면 한 줄). 돌려주는 값 = 전표 id · 번호.</summary>
    private static async Task<(string Id, string No)> NewDocAsync(MySqlConnection db, string tenant, string kind, string status,
        string partner, string? item = null, decimal total = 0m, decimal vat = 0m, string? sourceType = null, MySqlTransaction? tx = null)
    {
        var d = Docs[kind];
        var id = Guid.NewGuid().ToString();
        var no = "시험-" + id[..8];
        await db.ExecuteAsync(
            $"INSERT INTO {d.Head} ({d.Id}, tenant_id, {d.No}, partner_id, {d.Date}, status{d.ExtraCols}) " +
            $"VALUES (@Id, @T, @No, @P, '2026-12-01', @S{d.ExtraVals})",
            new { Id = id, T = tenant, No = no, P = partner, S = status }, tx);
        if (total != 0m || vat != 0m || sourceType is not null)
            await db.ExecuteAsync(
                $"UPDATE {d.Head} SET total_amount = @A, vat_amount = @V{(sourceType is null ? "" : ", source_type = @Src")} WHERE {d.Id} = @Id",
                new { Id = id, A = total, V = vat, Src = sourceType }, tx);
        if (item is not null)
            await db.ExecuteAsync(
                $"INSERT INTO {d.Lines} ({d.LineId}, {d.Id}, item_id{d.LineCols}) VALUES (UUID(), @Id, @Item{d.LineVals})",
                new { Id = id, T = tenant, Item = item }, tx);
        return (id, no);
    }

    private static Task CollectAsync(MySqlConnection db, string tenant, string partner, decimal amount, string refType, string refId)
        => db.ExecuteAsync("""
            INSERT INTO collections (collection_id, tenant_id, partner_id, collection_date, amount, ref_doc_type, ref_doc_id)
            VALUES (UUID(), @T, @P, '2026-12-02', @A, @RefType, @RefId)
            """, new { T = tenant, P = partner, A = amount, RefType = refType, RefId = refId });

    private static Task PayAsync(MySqlConnection db, string tenant, string partner, decimal amount, string type, string refId)
        => db.ExecuteAsync("""
            INSERT INTO payments (payment_id, tenant_id, partner_id, payment_type, amount, payment_date, ref_order_id)
            VALUES (UUID(), @T, @P, @Type, @A, '2026-12-02', @RefId)
            """, new { T = tenant, P = partner, A = amount, Type = type, RefId = refId });

    /// <summary>이월 잔액 — + 는 받을 돈, − 는 줄 돈.</summary>
    private static Task LegacyAsync(MySqlConnection db, string tenant, string partner, decimal amount)
        => db.ExecuteAsync("""
            INSERT INTO partner_legacy_balances (balance_id, tenant_id, partner_id, base_date, balance_amount, source_type, source_id)
            VALUES (UUID(), @T, @P, '2026-02-28', @A, 'migration', CONCAT('mig-legacybal-', @P))
            """, new { T = tenant, P = partner, A = amount });

    private static Task StockAsync(MySqlConnection db, string tenant, string item, string warehouse, decimal qty)
        => db.ExecuteAsync("INSERT INTO item_stock (stock_id, tenant_id, item_id, warehouse_id, current_qty) VALUES (UUID(), @T, @I, @W, @Q)",
            new { T = tenant, I = item, W = warehouse, Q = qty });

    private static async Task BomAsync(MySqlConnection db, string tenant, string product, string material, bool active = true)
    {
        var bom = Guid.NewGuid().ToString();
        await db.ExecuteAsync("INSERT INTO bom_headers (bom_id, tenant_id, product_item_id, bom_name, is_active) VALUES (@B, @T, @P, '시험 BOM', @A)",
            new { B = bom, T = tenant, P = product, A = active ? 1 : 0 });
        await db.ExecuteAsync("INSERT INTO bom_items (bom_item_id, bom_id, tenant_id, material_item_id) VALUES (UUID(), @B, @T, @M)",
            new { B = bom, T = tenant, M = material });
    }

    private static Task<bool> PartnerDeletedAsync(MySqlConnection db, string id)
        => db.ExecuteScalarAsync<bool>("SELECT is_deleted FROM partners WHERE partner_id = @Id", new { Id = id });

    private static Task<bool> ItemDeletedAsync(MySqlConnection db, string id)
        => db.ExecuteScalarAsync<bool>("SELECT is_deleted FROM items WHERE item_id = @Id", new { Id = id });

    private async Task<string> PartnerBlockedAsync(MySqlConnection db, string id)
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Partners(db).DeletePartnerAsync(id, _t));
        Assert.Equal("0|1", await db.ExecuteScalarAsync<string>(
            "SELECT CONCAT(is_deleted, '|', is_active) FROM partners WHERE partner_id = @Id AND deleted_at IS NULL", new { Id = id }));
        return ex.Message;
    }

    private async Task<string> ItemBlockedAsync(MySqlConnection db, string id, string? staff = null)
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Items(db, staff: staff).DeleteAsync(id, _t));
        Assert.Equal("0|1", await db.ExecuteScalarAsync<string>(
            "SELECT CONCAT(is_deleted, '|', is_active) FROM items WHERE item_id = @Id AND deleted_at IS NULL", new { Id = id }));
        return ex.Message;
    }

    // ── 1 업체: 막혀야 하는 것 ──

    [Fact(DisplayName = "1 받을 돈이 남은 업체 — 부가세까지 갚아야 풀린다")]
    public async Task 업체_받을돈()
    {
        if (Skip(nameof(업체_받을돈))) return;
        await using var db = await OpenAsync();
        var p = await NewPartnerAsync(db, _t, "시험매출처");
        var (id, _) = await NewDocAsync(db, _t, "sales_delivery", "confirmed", p, total: 100_000m, vat: 10_000m);
        await CollectAsync(db, _t, p, 100_000m, "sales_delivery", id);

        Assert.Equal("'시험매출처'은(는) 지울 수 없습니다. 받을 돈 10,000원이 남아 있습니다.", await PartnerBlockedAsync(db, p));

        await CollectAsync(db, _t, p, 10_000m, "sales_delivery", id);
        await Partners(db).DeletePartnerAsync(p, _t);
        Assert.True(await PartnerDeletedAsync(db, p));
    }

    [Fact(DisplayName = "1 줄 돈이 남은 업체 — 반품과 지급으로 다 털어야 풀린다")]
    public async Task 업체_줄돈()
    {
        if (Skip(nameof(업체_줄돈))) return;
        await using var db = await OpenAsync();
        var p = await NewPartnerAsync(db, _t);
        var item = await NewItemAsync(db, _t);
        var (id, _) = await NewDocAsync(db, _t, "purchase_receipt", "confirmed", p, total: 50_000m, vat: 5_000m);
        var (ret, _) = await NewDocAsync(db, _t, "purchase_return", "confirmed", p, item);
        await db.ExecuteAsync("UPDATE purchase_returns SET receipt_id = @R WHERE return_id = @Id", new { R = id, Id = ret });
        await db.ExecuteAsync("UPDATE purchase_return_items SET supply_amount = 10000, vat_amount = 1000 WHERE return_id = @Id", new { Id = ret });

        Assert.Contains("줄 돈 44,000원이 남아", await PartnerBlockedAsync(db, p));

        await PayAsync(db, _t, p, 44_000m, "purchase", id);
        await Partners(db).DeletePartnerAsync(p, _t);
        Assert.True(await PartnerDeletedAsync(db, p));
    }

    [Theory(DisplayName = "1 이월 잔액이 남은 업체 — 다 맞추면 풀린다")]
    [InlineData(100_000, "받을 돈 70,000원")]
    [InlineData(-100_000, "줄 돈 70,000원")]
    public async Task 업체_이월잔액(int legacy, string expected)
    {
        if (Skip(nameof(업체_이월잔액))) return;
        await using var db = await OpenAsync();
        var p = await NewPartnerAsync(db, _t);
        await LegacyAsync(db, _t, p, legacy);
        Task Match(decimal amount) => legacy > 0
            ? CollectAsync(db, _t, p, amount, LegacyBalanceMatching.RefType, p)
            : PayAsync(db, _t, p, amount, LegacyBalanceMatching.RefType, p);
        await Match(30_000m);

        Assert.Contains(expected, await PartnerBlockedAsync(db, p));

        await Match(70_000m);
        await Partners(db).DeletePartnerAsync(p, _t);
        Assert.True(await PartnerDeletedAsync(db, p));
    }

    [Theory(DisplayName = "1 진행 중인 전표가 있는 업체는 막고 종류 · 건수 · 번호를 알린다")]
    [MemberData(nameof(막는_전표))]
    public async Task 업체_진행전표(string kind, string status)
    {
        if (Skip(nameof(업체_진행전표))) return;
        await using var db = await OpenAsync();
        var p = await NewPartnerAsync(db, _t);
        var (_, no) = await NewDocAsync(db, _t, kind, status, p);

        Assert.Contains($"{Docs[kind].Label} 1건({no})이 남아", await PartnerBlockedAsync(db, p));
    }

    [Theory(DisplayName = "3 끝난 전표만 있는 업체는 지워진다")]
    [MemberData(nameof(끝난_전표))]
    public async Task 업체_끝난전표(string kind, string status)
    {
        if (Skip(nameof(업체_끝난전표))) return;
        await using var db = await OpenAsync();
        var p = await NewPartnerAsync(db, _t);
        await NewDocAsync(db, _t, kind, status, p);

        await Partners(db).DeletePartnerAsync(p, _t);
        Assert.True(await PartnerDeletedAsync(db, p));
    }

    [Fact(DisplayName = "3 거래가 없거나 지운 전표뿐인 업체는 지워진다 · 다시 지워도 오류가 없다")]
    public async Task 업체_깨끗함()
    {
        if (Skip(nameof(업체_깨끗함))) return;
        await using var db = await OpenAsync();
        var clean = await NewPartnerAsync(db, _t);
        var gone = await NewPartnerAsync(db, _t);
        await NewDocAsync(db, _t, "sales_order", "draft", gone);
        await db.ExecuteAsync("UPDATE sales_orders SET is_deleted = 1 WHERE tenant_id = @T", new { T = _t });

        foreach (var p in new[] { clean, gone })
        {
            await Partners(db).DeletePartnerAsync(p, _t);
            Assert.True(await PartnerDeletedAsync(db, p));
        }

        var when = await db.ExecuteScalarAsync<DateTime>("SELECT deleted_at FROM partners WHERE partner_id = @Id", new { Id = clean });
        await Partners(db).DeletePartnerAsync(clean, _t);
        Assert.Equal(when, await db.ExecuteScalarAsync<DateTime>("SELECT deleted_at FROM partners WHERE partner_id = @Id", new { Id = clean }));
    }

    // ── 2 상품 ──

    [Fact(DisplayName = "2 재고 · BOM 이 남은 상품 — 안내 글")]
    public async Task 상품_재고와_BOM()
    {
        if (Skip(nameof(상품_재고와_BOM))) return;
        await using var db = await OpenAsync();
        var y = await NewItemAsync(db, _t, "A2-자재Y");
        var made = await NewItemAsync(db, _t, "A2-반제품P");
        await StockAsync(db, _t, y, "WH-1", 70m);

        Assert.Equal("'A2-자재Y'은(는) 지울 수 없습니다. 재고 70개가 남아 있습니다.", await ItemBlockedAsync(db, y));

        await BomAsync(db, _t, made, y);
        Assert.Equal("'A2-자재Y'은(는) 지울 수 없습니다. 재고 70개, BOM 1건(A2-반제품P)이 남아 있습니다.", await ItemBlockedAsync(db, y));
        Assert.Equal("'A2-반제품P'은(는) 지울 수 없습니다. BOM 1건(A2-반제품P)이 남아 있습니다.", await ItemBlockedAsync(db, made));
    }

    [Fact(DisplayName = "2 BOM 완제품 이름은 BOM 조회가 켜진 사람에게만 보인다 · 막는 것은 같다")]
    public async Task 상품_BOM_이름과_조회권한()
    {
        if (Skip(nameof(상품_BOM_이름과_조회권한))) return;
        await using var db = await OpenAsync();
        var y = await NewItemAsync(db, _t, "A2-자재Y");
        await BomAsync(db, _t, await NewItemAsync(db, _t, "A2-반제품P"), y);
        await BomAsync(db, _t, await NewItemAsync(db, _t, "A2-반제품Q"), y);
        foreach (var (user, view) in new[] { ("직원-켬", 1), ("직원-끔", 0) })
            await db.ExecuteAsync("INSERT INTO user_permissions (perm_id, tenant_id, user_id, menu_code, can_view) VALUES (UUID(), @T, @U, 'BOM', @V)",
                new { T = _t, U = user, V = view });

        const string named = "'A2-자재Y'은(는) 지울 수 없습니다. BOM 2건(A2-반제품P 등)이 남아 있습니다.";
        const string counted = "'A2-자재Y'은(는) 지울 수 없습니다. BOM 2건이 남아 있습니다.";
        Assert.Equal(named, await ItemBlockedAsync(db, y));
        Assert.Equal(named, await ItemBlockedAsync(db, y, "직원-켬"));
        Assert.Equal(counted, await ItemBlockedAsync(db, y, "직원-끔"));
        Assert.Equal(counted, await ItemBlockedAsync(db, y, "직원-줄없음"));
    }

    [Theory(DisplayName = "2 결함 97 전표 번호는 그 전표의 조회가 켜진 사람에게만 보인다 · 막는 것과 건수는 같다")]
    [InlineData("quotation", "QUOTATION")]
    [InlineData("sales_order", "SALES_ORDER")]
    [InlineData("sales_delivery", "DELIVERY")]
    [InlineData("sales_return", "DELIVERY")]
    [InlineData("purchase_order", "PURCHASE_ORDER")]
    [InlineData("purchase_receipt", "PURCHASE")]
    [InlineData("purchase_return", "PURCHASE")]
    public async Task 상품_전표번호와_조회권한(string kind, string menu)
    {
        if (Skip(nameof(상품_전표번호와_조회권한))) return;
        await using var db = await OpenAsync();
        var i = await NewItemAsync(db, _t);
        var (_, no) = await NewDocAsync(db, _t, kind, "draft", await NewPartnerAsync(db, _t), i);
        foreach (var (user, view, on) in new[] { ("전표-켬", menu, 1), ("전표-끔", menu, 0), ("전표-딴칸", "BOM", 1) })
            await db.ExecuteAsync("INSERT INTO user_permissions (perm_id, tenant_id, user_id, menu_code, can_view) VALUES (UUID(), @T, @U, @M, @V)",
                new { T = _t, U = user + kind, M = view, V = on });

        var named = $"{Docs[kind].Label} 1건({no})이 남아";
        var counted = $"{Docs[kind].Label} 1건이 남아";
        Assert.Contains(named, await ItemBlockedAsync(db, i));
        Assert.Contains(named, await ItemBlockedAsync(db, i, "전표-켬" + kind));
        foreach (var user in new[] { "전표-끔" + kind, "전표-딴칸" + kind, "직원-줄없음" })
        {
            var text = await ItemBlockedAsync(db, i, user);
            Assert.Contains(counted, text);
            Assert.DoesNotContain(no, text);
        }
    }

    [Fact(DisplayName = "2 창고 +5 · −5 는 합계가 0 이어도 막는다")]
    public async Task 상품_창고별_재고()
    {
        if (Skip(nameof(상품_창고별_재고))) return;
        await using var db = await OpenAsync();
        var i = await NewItemAsync(db, _t);
        await StockAsync(db, _t, i, "WH-1", 5m);
        await StockAsync(db, _t, i, "WH-2", -5m);

        Assert.Contains("창고 2곳의 재고(합계 0개)가 남아", await ItemBlockedAsync(db, i));
    }

    [Theory(DisplayName = "2 진행 중인 전표가 있는 상품은 막는다")]
    [MemberData(nameof(막는_전표))]
    public async Task 상품_진행전표(string kind, string status)
    {
        if (Skip(nameof(상품_진행전표))) return;
        await using var db = await OpenAsync();
        var i = await NewItemAsync(db, _t);
        var (_, no) = await NewDocAsync(db, _t, kind, status, await NewPartnerAsync(db, _t), i);

        Assert.Contains($"{Docs[kind].Label} 1건({no})이 남아", await ItemBlockedAsync(db, i));
    }

    [Theory(DisplayName = "3 끝난 전표만 있는 상품은 지워진다")]
    [MemberData(nameof(끝난_전표))]
    public async Task 상품_끝난전표(string kind, string status)
    {
        if (Skip(nameof(상품_끝난전표))) return;
        await using var db = await OpenAsync();
        var i = await NewItemAsync(db, _t);
        await NewDocAsync(db, _t, kind, status, await NewPartnerAsync(db, _t), i);

        await Items(db).DeleteAsync(i, _t);
        Assert.True(await ItemDeletedAsync(db, i));
    }

    [Fact(DisplayName = "3 재고 0 · 끈 BOM 뿐인 상품은 지워지고 감사 기록이 한 번 남는다")]
    public async Task 상품_깨끗함()
    {
        if (Skip(nameof(상품_깨끗함))) return;
        await using var db = await OpenAsync();
        var product = await NewItemAsync(db, _t);
        var material = await NewItemAsync(db, _t);
        await StockAsync(db, _t, material, "WH-1", 0m);
        await BomAsync(db, _t, product, material, active: false);

        var audit = new Mock<IAuditService>();
        foreach (var i in new[] { product, material, material })
            await Items(db, audit.Object).DeleteAsync(i, _t);

        Assert.True(await ItemDeletedAsync(db, product));
        Assert.True(await ItemDeletedAsync(db, material));
        Assert.Equal(2, audit.Invocations.Count);
    }

    // ── 4 회사 구분 ──

    [Fact(DisplayName = "4 다른 회사 자료는 세지 않고, 다른 회사 업체 · 상품은 못 지운다")]
    public async Task 회사_구분()
    {
        if (Skip(nameof(회사_구분))) return;
        await using var db = await OpenAsync();
        var other = Guid.NewGuid().ToString();
        var p = await NewPartnerAsync(db, _t);
        var i = await NewItemAsync(db, _t);
        // 다른 회사 표에 같은 업체 · 상품 번호가 적혀 있어도(있을 수 없는 꼴) 이 회사 것을 막지 않는다.
        foreach (var kind in Docs.Keys) await NewDocAsync(db, other, kind, "draft", p, i);
        await NewDocAsync(db, other, "sales_delivery", "confirmed", p, total: 1_000m);
        await NewDocAsync(db, other, "purchase_receipt", "confirmed", p, total: 1_000m);
        await LegacyAsync(db, other, p, 1_000m);
        await StockAsync(db, other, i, "WH-1", 3m);
        await BomAsync(db, other, i, i);

        await Partners(db).DeletePartnerAsync(p, other);
        await Items(db).DeleteAsync(i, other);
        Assert.False(await PartnerDeletedAsync(db, p));
        Assert.False(await ItemDeletedAsync(db, i));

        await Partners(db).DeletePartnerAsync(p, _t);
        await Items(db).DeleteAsync(i, _t);
        Assert.True(await PartnerDeletedAsync(db, p));
        Assert.True(await ItemDeletedAsync(db, i));
    }

    // ── 5 화면과 같은 값 ──

    [Theory(DisplayName = "5 검사 값 = 수금 · 지급 화면의 업체별 남은 금액")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task 화면과_같은_값(bool withLegacy)
    {
        if (Skip(nameof(화면과_같은_값))) return;
        await using var db = await OpenAsync();
        var ps = new List<string>();
        for (var n = 0; n < 4; n++) ps.Add(await NewPartnerAsync(db, _t));

        // 업체 0 = 일부 수금 + 이관 명세서 · 1 = 일부 지급 + 이관 매입 · 2 = 이월만 · 3 = 거래 없음
        var (sale, _) = await NewDocAsync(db, _t, "sales_delivery", "confirmed", ps[0], total: 200_000m, vat: 20_000m);
        await CollectAsync(db, _t, ps[0], 50_000m, "sales_delivery", sale);
        await NewDocAsync(db, _t, "sales_delivery", "confirmed", ps[0], total: 30_000m, vat: 3_000m, sourceType: "migration");
        var (buy, _) = await NewDocAsync(db, _t, "purchase_receipt", "confirmed", ps[1], total: 80_000m, vat: 8_000m);
        await PayAsync(db, _t, ps[1], 8_000m, "purchase", buy);
        await NewDocAsync(db, _t, "purchase_receipt", "confirmed", ps[1], total: 7_000m, vat: 700m, sourceType: "migration");
        if (withLegacy)
        {
            await LegacyAsync(db, _t, ps[0], 11_000m);
            await LegacyAsync(db, _t, ps[1], -12_000m);
            await LegacyAsync(db, _t, ps[2], 13_000m);
        }

        var screen = new CollectionService(db, Mock.Of<IAuditService>());
        var receivables = (await screen.GetReceivablesAsync(_t)).Summary.ToDictionary(s => s.PartnerId, s => s.Outstanding);
        var payables = (await screen.GetPayablesAsync(_t)).Summary.ToDictionary(s => s.PartnerId, s => s.Outstanding);

        // 실제 삭제와 같이 트랜잭션 안에서 부른다.
        await using var tx = await db.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        foreach (var p in ps)
        {
            var got = await PartnerOutstanding.GetAsync(db, tx, _t, p);
            Assert.Equal(receivables.GetValueOrDefault(p), got.Receivable);
            Assert.Equal(payables.GetValueOrDefault(p), got.Payable);
        }

        // 두 쪽이 같이 0 이어서 초록인 것이 아니다. 이월이 있는 회사는 이관 전표를 이월 한 줄이 대신한다.
        Assert.Equal(withLegacy ? 181_000m : 203_000m, receivables[ps[0]]);
        Assert.Equal(withLegacy ? 92_000m : 87_700m, payables[ps[1]]);
        Assert.Equal(withLegacy ? 2 : 1, receivables.Count);
    }

    // ── 6 동시에 ──

    [Theory(DisplayName = "6 새 전표가 저장되는 중이면 삭제가 기다렸다가 그 전표를 보고 막는다")]
    [InlineData("partner")]
    [InlineData("item")]
    public async Task 동시에_새전표(string what)
    {
        if (Skip(nameof(동시에_새전표))) return;
        await using var db = await OpenAsync();
        await using var writer = await OpenAsync();
        var p = await NewPartnerAsync(db, _t);
        var i = await NewItemAsync(db, _t);

        await using var tx = await writer.BeginTransactionAsync();
        await NewDocAsync(writer, _t, "sales_return", "draft", p, i, tx: tx); // 업체 · 상품 둘 다 외래키가 있는 표

        var delete = what == "partner" ? Partners(db).DeletePartnerAsync(p, _t) : Items(db).DeleteAsync(i, _t);
        Assert.NotSame(delete, await Task.WhenAny(delete, Task.Delay(TimeSpan.FromSeconds(2))));
        await tx.CommitAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => delete);
        Assert.Contains("판매반품 1건", ex.Message);
        Assert.False(what == "partner" ? await PartnerDeletedAsync(writer, p) : await ItemDeletedAsync(writer, i));
    }

    [Fact(DisplayName = "6 두 사람이 같은 업체를 동시에 지워도 오류가 없다")]
    public async Task 동시에_두번_삭제()
    {
        if (Skip(nameof(동시에_두번_삭제))) return;
        await using var a = await OpenAsync();
        await using var b = await OpenAsync();
        await using var holder = await OpenAsync();
        var p = await NewPartnerAsync(a, _t);

        await using var tx = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("SELECT partner_id FROM partners WHERE partner_id = @Id FOR UPDATE", new { Id = p }, tx);
        var first = Partners(a).DeletePartnerAsync(p, _t);
        var second = Partners(b).DeletePartnerAsync(p, _t);
        await Task.Delay(500);
        await tx.CommitAsync();

        await first;
        await second;
        Assert.True(await PartnerDeletedAsync(holder, p));
    }
}

/// <summary>
/// 안내 글의 BOM 완제품 이름을 누구에게 보이나 — 실제 <see cref="ItemService"/> · <see cref="PermissionService"/> 를 메모리 연결로 부른다(DB 0).
/// </summary>
public sealed class MasterDeleteGuardGateBomNameTests
{
    private const string Named = "'A2-자재Y'은(는) 지울 수 없습니다. BOM 1건(A2-반제품P)이 남아 있습니다.";
    private const string Counted = "'A2-자재Y'은(는) 지울 수 없습니다. BOM 1건이 남아 있습니다.";

    /// <param name="staff">직원 번호. 없으면 대표.</param>
    internal static IServiceProvider Services(IDbConnection db, string? staff)
    {
        var who = Mock.Of<ICurrentTenant>(w => w.UserId == (staff ?? "대표-1") && w.AccountType == (staff == null ? "tenant_admin" : "tenant_user"));
        var services = new Mock<IServiceProvider>();
        services.Setup(s => s.GetService(typeof(ICurrentTenant))).Returns(who);
        services.Setup(s => s.GetService(typeof(IPermissionService))).Returns(new HitPan.Application.Services.PermissionService(db, who));
        return services.Object;
    }

    [Theory]
    [InlineData("대표", Named)]
    [InlineData("조회 켠 직원", Named)]
    [InlineData("조회 끈 직원", Counted)]
    [InlineData("권한 줄이 없는 직원", Counted)]
    [InlineData("권한을 못 읽음", Counted)]
    [InlineData("누구인지 모름", Counted)]
    public async Task 이름은_조회가_켜진_사람에게만_막는_것은_모두(string who, string expected)
    {
        using var db = new MemoryDb(boms: 1)
        {
            CanView = who switch { "조회 켠 직원" => 1, "조회 끈 직원" => 0, _ => null },
            PermissionBroken = who == "권한을 못 읽음",
        };
        var services = who == "누구인지 모름" ? Mock.Of<IServiceProvider>() : Services(db, who == "대표" ? null : "직원-1");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new ItemService(db, Mock.Of<IAuditService>(), services).DeleteAsync("ITEM-Y", "회사-1"));

        Assert.Equal(expected, ex.Message);
        Assert.Equal(0, db.Deleted);
    }

    /// <summary>대조군 — 남은 것이 없으면 조회 권한이 없어도 · 못 읽어도 지워진다.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task 남은_것이_없으면_조회_권한과_상관없이_지워진다(bool broken)
    {
        using var db = new MemoryDb(boms: 0) { PermissionBroken = broken };
        await new ItemService(db, Mock.Of<IAuditService>(), Services(db, "직원-1")).DeleteAsync("ITEM-Y", "회사-1");
        Assert.Equal(1, db.Deleted);
    }

    /// <summary>삭제가 쓰는 질의만 안다. 실제 연결 도구처럼, 열린 트랜잭션을 안 실은 명령은 거절한다.</summary>
    private sealed class MemoryDb(int boms) : DbConnection
    {
        private ConnectionState _state = ConnectionState.Closed;
        private DbTransaction? _open;

        public int? CanView { get; init; }
        public bool PermissionBroken { get; init; }
        public int Deleted { get; private set; }

        private void CheckTransaction(DbTransaction? used)
        {
            if (!ReferenceEquals(used, _open)) throw new NotSupportedException("열린 트랜잭션과 명령의 트랜잭션이 다르다");
        }

        private DataTableReader Read(string sql, DbTransaction? used)
        {
            CheckTransaction(used);
            var t = new DataTable();
            if (sql.Contains("FROM user_permissions", StringComparison.Ordinal))
            {
                if (PermissionBroken) throw new DataException("권한표를 못 읽음");
                Assert.Contains("can_view", sql, StringComparison.Ordinal);
                t.Columns.Add("v", typeof(int));
                if (CanView is { } v) t.Rows.Add(v);
            }
            else if (sql.Contains("FROM items WHERE", StringComparison.Ordinal))
            {
                t.Columns.Add("Name", typeof(string));
                t.Columns.Add("IsDeleted", typeof(bool));
                t.Rows.Add("A2-자재Y", false);
            }
            else if (sql.Contains("FROM bom_headers", StringComparison.Ordinal))
            {
                t.Columns.Add("Kind", typeof(string));
                t.Columns.Add("Cnt", typeof(long));
                t.Columns.Add("Qty", typeof(decimal));
                t.Columns.Add("Sample", typeof(string));
                t.Rows.Add("bom", (long)boms, 0m, boms > 0 ? "A2-반제품P" : DBNull.Value);
            }
            else throw new NotSupportedException(sql);
            return t.CreateDataReader();
        }

        private int Write(string sql, DbTransaction? used)
        {
            CheckTransaction(used);
            if (!sql.Contains("UPDATE items SET", StringComparison.Ordinal)) throw new NotSupportedException(sql);
            return ++Deleted;
        }

        [AllowNull] public override string ConnectionString { get; set; } = "";
        public override string Database => "memory";
        public override string DataSource => "memory";
        public override string ServerVersion => "0";
        public override ConnectionState State => _state;
        public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();
        public override void Open() => _state = ConnectionState.Open;
        public override void Close() => _state = ConnectionState.Closed;
        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => _open = new Tx(this, isolationLevel);
        protected override DbCommand CreateDbCommand() => new Command(this);

        private sealed class Tx(MemoryDb db, IsolationLevel level) : DbTransaction
        {
            public override IsolationLevel IsolationLevel => level;
            protected override DbConnection DbConnection => db;
            public override void Commit() => db._open = null;
            public override void Rollback() => db._open = null;
            protected override void Dispose(bool disposing) => db._open = null;
        }

        private sealed class Command(MemoryDb db) : DbCommand
        {
            // 매개변수 담는 그릇만 빌린다(연결 · 실행 0)
            private readonly MySqlCommand _bag = new();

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
            protected override DbParameter CreateDbParameter() => new MySqlParameter();
            protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => db.Read(CommandText, DbTransaction);
            public override int ExecuteNonQuery() => db.Write(CommandText, DbTransaction);
            public override object? ExecuteScalar() => throw new NotSupportedException(CommandText);

            protected override void Dispose(bool disposing)
            {
                if (disposing) _bag.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}

/// <summary>막힌 까닭이 화면까지 오는가 — 화면이 쓰는 서비스를 가짜 응답으로 부른다(DB 0).</summary>
public sealed class MasterDeleteGuardGateWebTests
{
    private const string Reason = "'A2-자재Y'은(는) 지울 수 없습니다. 재고 70개가 남아 있습니다.";

    private static async Task<(bool ok, string? errorMessage, string Request)> DeleteAsync(string what, Func<HttpResponseMessage> answer)
    {
        var asked = "";
        using var http = new HttpClient(new FakeHandler(req =>
        {
            asked = $"{req.Method} {req.RequestUri!.AbsolutePath}";
            return answer();
        })) { BaseAddress = new Uri("http://hitpan.test/") };
        var (ok, error) = what == "partner"
            ? await new PartnerMasterService(http).DeleteAsync("ID-1")
            : await new ItemMasterService(http).DeleteAsync("ID-1");
        return (ok, error, asked);
    }

    private static HttpResponseMessage Json(HttpStatusCode code, string body)
        => new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    [Theory]
    [InlineData("partner", "DELETE /api/partners/ID-1")]
    [InlineData("item", "DELETE /api/items/ID-1")]
    public async Task 막히면_서버가_준_까닭을_그대로_돌려준다(string what, string request)
    {
        // GlobalExceptionMiddleware 가 만드는 꼴 그대로(한글은 \uXXXX 로 나간다).
        var body = System.Text.Json.JsonSerializer.Serialize(new { error = Reason });
        var got = await DeleteAsync(what, () => Json(HttpStatusCode.BadRequest, body));

        Assert.False(got.ok);
        Assert.Equal(Reason, got.errorMessage);
        Assert.Equal(request, got.Request);
    }

    [Theory]
    [InlineData("partner")]
    [InlineData("item")]
    public async Task 지워지면_참_끊기면_거짓(string what)
    {
        var done = await DeleteAsync(what, () => new HttpResponseMessage(HttpStatusCode.OK));
        Assert.True(done.ok);
        Assert.Null(done.errorMessage);

        var cut = await DeleteAsync(what, () => throw new HttpRequestException("끊김"));
        Assert.False(cut.ok);
        Assert.Null(cut.errorMessage);
    }

    /// <summary>글자 — 화면 네 곳이 까닭을 보이는가. 화면을 그려 보는 도구가 없어 재실측이 잰다.</summary>
    [Theory]
    [InlineData("Partners.razor")]
    [InlineData("PartnerDetail.razor")]
    [InlineData("Items.razor")]
    [InlineData("ItemDetail.razor")]
    public void 글자_화면은_까닭을_보인다(string file)
        => Assert.Contains("Snackbar.Add(result.errorMessage ?? \"삭제에 실패했습니다.\", Severity.Error);",
            TestSource.Read("src", "HitPan.Web", "Pages", file), StringComparison.Ordinal);

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(answer(request));
    }
}
