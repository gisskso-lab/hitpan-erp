using System.Net;
using System.Text;
using System.Text.Json;
using Dapper;
using HitPan.Application.Common;
using HitPan.Application.Interfaces;
using HitPan.Application.Services;
using HitPan.Web.Models;
using HitPan.Web.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>DF-E-243-⑵ · DF-E-228-⑶ (2026-12-27 · 세부는 비공개) — 서버 목록을 쪽으로 끝까지 받은 결과를 출하 DDL 격리 DB 에서 잰다. 운영 무접촉(#39).</summary>
[Collection("DeviceAndKeyGate")]
public sealed class PagedExportGateTests : IClassFixture<LegacyBalanceMatchDbFixture>
{
    private const int Rows = 501;

    private readonly LegacyBalanceMatchDbFixture _fx;
    private readonly string _t = Guid.NewGuid().ToString();

    public PagedExportGateTests(LegacyBalanceMatchDbFixture fx) => _fx = fx;

    private bool Skip(string name) => !_fx.Available && DbGateEnvironment.SkipOrFail("PagedExportGate " + name);

    private async Task<MySqlConnection> OpenWithPartnersAsync(int count)
    {
        var db = new MySqlConnection(_fx.DbConnString());
        await db.OpenAsync();
        await using var tx = await db.BeginTransactionAsync();
        await db.ExecuteAsync("""
            INSERT INTO partners (partner_id, tenant_id, partner_code, partner_name, partner_type, is_active, created_at, updated_at)
            VALUES (@Id, @T, @Code, '같은이름', 'both', 1, '2026-12-01', '2026-12-01')
            """, Enumerable.Range(1, count).Select(n => new { Id = Guid.NewGuid().ToString(), T = _t, Code = "P" + n }), tx);
        await tx.CommitAsync();
        return db;
    }

    /// <summary>서버가 준 쪽을 화면이 받는 모양으로 옮겨 화면의 도우미로 끝까지 받는다.</summary>
    private static Task<PagedFetchAll.Result<T>> AllAsync<T>(Func<PagedRequest, Task<PagedResult<T>>> server, Func<T, string?> idOf)
        => PagedFetchAll.GetAsync(async (page, size) =>
        {
            var got = await server(new PagedRequest { Page = page, PageSize = size });
            return new LoadResultModel<PagedResponse<T>>(true, new PagedResponse<T> { TotalCount = got.TotalCount, Items = got.Items.ToList() });
        }, idOf);

    [Fact(DisplayName = "DF-E-243-⑵ 업체 501건 — 서로 다른 501건")]
    public async Task 업체_전체()
    {
        if (Skip(nameof(업체_전체))) return;
        await using var db = await OpenWithPartnersAsync(Rows);
        var svc = new PartnerService(Mock.Of<ICurrentTenant>(), Mock.Of<IPartnerBalanceRepository>(), db, Mock.Of<IGeocodingService>());

        var all = await AllAsync(req => svc.GetPartnerListPagedAsync(_t, true, req), p => p.PartnerId);

        Assert.Null(all.Error);
        Assert.Equal(await IdsAsync(db, "SELECT partner_id FROM partners WHERE tenant_id = @T"), all.Items.Select(p => p.PartnerId).ToHashSet());
        Assert.Equal(Rows, all.Items.Count);
        Assert.Equal(all.Items.Select(p => p.PartnerId).OrderBy(x => x, StringComparer.Ordinal), all.Items.Select(p => p.PartnerId));
    }

    [Fact(DisplayName = "DF-E-228-⑶ 수금 501건 — 서로 다른 501건 · 금액 합 = DB 합")]
    public async Task 수금_전체()
    {
        if (Skip(nameof(수금_전체))) return;
        await using var db = await OpenWithPartnersAsync(1);
        await using (var tx = await db.BeginTransactionAsync())
        {
            var partner = await db.ExecuteScalarAsync<string>("SELECT partner_id FROM partners WHERE tenant_id = @T", new { T = _t }, tx);
            await db.ExecuteAsync("""
                INSERT INTO collections (collection_id, tenant_id, partner_id, collection_date, amount, created_at)
                VALUES (@Id, @T, @P, '2026-12-01', @A, '2026-12-01 09:00:00')
                """, Enumerable.Range(1, Rows).Select(n => new { Id = Guid.NewGuid().ToString(), T = _t, P = partner, A = (decimal)n }), tx);
            await tx.CommitAsync();
        }
        var svc = new CollectionService(db, Mock.Of<IAuditService>());

        var all = await AllAsync(req => svc.GetCollectionsPagedAsync(_t, req), c => c.CollectionId);

        Assert.Null(all.Error);
        Assert.Equal(Rows, all.Items.Count);
        Assert.Equal(await IdsAsync(db, "SELECT collection_id FROM collections WHERE tenant_id = @T"), all.Items.Select(c => c.CollectionId).ToHashSet());
        Assert.Equal(await db.ExecuteScalarAsync<decimal>("SELECT SUM(amount) FROM collections WHERE tenant_id = @T", new { T = _t }), all.Items.Sum(c => c.Amount));
        Assert.Equal(all.Items.Select(c => c.CollectionId).OrderByDescending(x => x, StringComparer.Ordinal), all.Items.Select(c => c.CollectionId));
    }

    private async Task<HashSet<string>> IdsAsync(MySqlConnection db, string sql)
        => (await db.QueryAsync<string>(sql, new { T = _t })).ToHashSet();
}

/// <summary>DF-E-243-⑵ · DF-E-228-⑶ (세부는 비공개) — 화면이 쓰는 서비스와 도우미를 가짜 서버로 부른다(DB 0).</summary>
public sealed class PagedExportGateWebTests
{
    /// <summary>실제 서버와 같은 규칙의 가짜 서버(한 쪽 상한은 <see cref="PagedRequest.Take"/>). <paramref name="change"/> 로 한 쪽만 바꾼다.</summary>
    private sealed class FakeServer(string idName, int total, Action<int, Page>? change = null) : HttpMessageHandler
    {
        public List<string> Asked { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked.Add(Uri.UnescapeDataString(request.RequestUri!.PathAndQuery));
            var q = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
            var req = new PagedRequest { Page = int.Parse(q["page"]!), PageSize = int.Parse(q["pageSize"]!) };
            var page = new Page { Total = total, Ids = Enumerable.Range(1, total).Select(n => "ID-" + n).Skip(req.Skip).Take(req.Take).ToList() };
            change?.Invoke(req.Page, page);
            if (page.Status != HttpStatusCode.OK) return Task.FromResult(new HttpResponseMessage(page.Status));
            var body = JsonSerializer.Serialize(new
            {
                page = req.Page,
                pageSize = req.Take,
                totalCount = page.Total,
                items = page.Ids.Select(id => new Dictionary<string, string> { [idName] = id })
            });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private sealed class Page
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public int Total { get; set; }
        public List<string> Ids { get; set; } = new();
    }

    private static async Task<(string? Error, List<string> Ids, List<string> Asked)> AllAsync(string which, int total, Action<int, Page>? change = null)
    {
        using var server = new FakeServer(which == "업체" ? "partnerId" : "collectionId", total, change);
        using var http = new HttpClient(server) { BaseAddress = new Uri("http://hitpan.test/") };
        if (which == "업체")
        {
            var svc = new PartnerMasterService(http);
            var got = await PagedFetchAll.GetAsync((page, size) => svc.LoadListPagedAsync(page, size, "검색", "customer"), p => p.PartnerId);
            return (got.Error, got.Items.Select(p => p.PartnerId!).ToList(), server.Asked);
        }
        else
        {
            var svc = new CollectionPaymentService(http, NullLogger<CollectionPaymentService>.Instance);
            var got = await PagedFetchAll.GetAsync((page, size) => svc.LoadCollectionsPagedAsync(page, size), c => c.CollectionId);
            return (got.Error, got.Items.Select(c => c.CollectionId).ToList(), server.Asked);
        }
    }

    public static IEnumerable<object[]> 건수() =>
        from which in new[] { "업체", "수금" }
        from n in new[] { (0, 1), (1, 1), (499, 1), (500, 1), (501, 2), (1_000, 2), (1_001, 3) }
        select new object[] { which, n.Item1, n.Item2 };

    [Theory]
    [MemberData(nameof(건수))]
    public async Task 전체받기_건수(string which, int total, int requests)
    {
        var got = await AllAsync(which, total);

        Assert.Null(got.Error);
        Assert.Equal(Enumerable.Range(1, total).Select(n => "ID-" + n), got.Ids);
        Assert.Equal(requests, got.Asked.Count);
        if (which == "업체") Assert.All(got.Asked, url => Assert.Contains("search=검색&type=customer", url));
    }

    [Theory]
    [InlineData("업체")]
    [InlineData("수금")]
    public async Task 전체받기_어긋나면_자료를_주지_않는다(string which)
    {
        var cases = new Dictionary<string, Action<int, Page>>
        {
            ["첫 쪽을 못 받음"] = (n, p) => { if (n == 1) p.Status = HttpStatusCode.InternalServerError; },
            ["둘째 쪽을 못 받음"] = (n, p) => { if (n == 2) p.Status = HttpStatusCode.InternalServerError; },
            ["전체 수가 바뀜"] = (n, p) => { if (n == 2) p.Total++; },
            ["한 줄 모자람"] = (n, p) => { if (n == 2) p.Ids.RemoveAt(0); },
            ["한 줄 남음"] = (n, p) => { if (n == 2) p.Ids.Add("ID-덤"); },
            ["같은 번호 두 번"] = (n, p) => { if (n == 2) p.Ids[0] = "ID-500"; },
            ["번호 없음"] = (n, p) => { if (n == 1) p.Ids[0] = ""; },
        };
        foreach (var (name, change) in cases)
        {
            var got = await AllAsync(which, 600, change);
            Assert.True(got.Error == PagedFetchAll.IncompleteText, $"{name}: {got.Error ?? "성공"}");
            Assert.Empty(got.Ids);
        }
    }

    [Fact]
    public async Task 전체받기_상한()
    {
        var got = await AllAsync("업체", PagedFetchAll.MaxRows + 1);

        Assert.Equal("자료가 100,001건으로 너무 많아 엑셀을 만들 수 없습니다. 한 번에 100,000건까지 만들 수 있습니다.", got.Error);
        Assert.Single(got.Asked);
        Assert.Contains("private const int MaxRows = 100_000;",
            TestSource.Read("src", "HitPan.API", "Controllers", "GridExportController.cs"), StringComparison.Ordinal);
    }

    /// <summary>글자(낮은 등급) — 정렬 끝의 번호와 화면 배선. 정렬의 동작은 DB 게이트, 화면은 재실측이 잰다.</summary>
    [Fact]
    public void 글자_정렬과_화면()
    {
        static string Service(string f) => TestSource.Read("src", "HitPan.Application", "Services", f);
        Assert.Contains("ORDER BY p.partner_name, p.partner_id", Service("PartnerService.cs"), StringComparison.Ordinal);
        Assert.Contains("ORDER BY c.collection_date DESC, c.created_at DESC, c.collection_id DESC", Service("CollectionService.cs"), StringComparison.Ordinal);

        var partners = TestSource.Read("src", "HitPan.Web", "Pages", "Partners.razor");
        var collections = TestSource.Read("src", "HitPan.Web", "Pages", "Finance", "CollectionPage.razor");
        foreach (var page in new[] { partners, collections })
        {
            Assert.Contains("await PagedFetchAll.GetAsync(", page, StringComparison.Ordinal);
            Assert.Contains("Snackbar.Add(all.Error!, Severity.Warning);", page, StringComparison.Ordinal);
        }
        Assert.Contains("<MudTablePager PageSizeOptions=\"new[]{50,100,200,500}\" />", collections, StringComparison.Ordinal);
        Assert.Contains("if (ct.IsCancellationRequested) return _historyData;", collections, StringComparison.Ordinal);
        // 쪽 단추로 고른 크기가 화면 변수에 남는가(고정값이면 다시 그릴 때 처음 값으로 돌아간다).
        Assert.Contains("@bind-RowsPerPage=\"_historyPageSize\"", collections, StringComparison.Ordinal);
        Assert.DoesNotContain(" RowsPerPage=", collections, StringComparison.Ordinal);
    }
}
