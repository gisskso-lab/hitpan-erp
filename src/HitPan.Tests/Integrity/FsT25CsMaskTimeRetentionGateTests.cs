using System.Security.Claims;
using System.Text.RegularExpressions;
using Dapper;
using HitPan.Backoffice.API.Controllers;
using HitPan.Backoffice.API.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using MySqlConnector;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 20261223 F-S 묶음 PR ①(시험 ID <b>T-25</b>) — 순 5 · 12 · 14 를 <b>동작으로</b> 문다.
///
/// <list type="bullet">
/// <item><b>순 5</b> <c>DF-B-131-⑷</c> (T-25 예-2 · 예-3 · 예-4) — 손 접수 글 · 지식 문서 본문의 개인 식별번호 꼴은
/// <b>거절하지 않고 가려 저장</b> · 저장된 글에 원문 0 · 카드 · 사업자 · 계좌 꼴은 여전히 거절(양성 대조군).</item>
/// <item><b>순 12</b> <c>DF-B-076-⑺ · ⑻</c> (T-25 걸음 3) — 처리 과정 줄 · 답 줄의 시각을 서버가 <b>UTC 로 명시</b>해
/// 세션 시간대(DDL 기본값)에 맡기지 않는다.</item>
/// <item><b>순 14</b> <c>DF-B-080-⑹</c> (T-25 예-7) — 보관 기한 범위 밖(0 · 3651)은 말없이 고쳐 저장하지 않고 알린다.</item>
/// </list>
///
/// <para>DB 시험(<c>_Db</c> 로 끝나는 이름)은 CI <c>db-gate</c> 잡이 격리 DB 를 만들어 돈다. 로컬은
/// <see cref="DbGateEnvironment.SkipOrFailStrict"/> 가 <c>[SKIP]</c> 을 찍는다 — 그 초록은 증거가 아니다.
/// DB 없는 시험(글자 · 함수 · 접속 전 단계)은 어디서나 돈다.</para>
///
/// <para>🔴 시험 값은 모두 0 으로 채운 모양뿐이다(실제 식별번호 · 카드 · 계좌 · 사업자번호 0).</para>
/// </summary>
[Collection(BoSignupTenantKeyGateCollection.Name)]
public sealed class FsT25CsMaskTimeRetentionGateTests : IDisposable
{
    // 모양만 맞춘 더미(전부 0) — 실제 값 0.
    private const string ResidentHyphen = "000000-0000000";   // 여섯 · 붙임표 · 일곱
    private const string ResidentPlain13 = "0000000000000";   // 붙임표 없는 열세 자리(열세 자리 카드 꼴과 같은 모양)
    private const string BizShape = "000-00-00000";           // 사업자 꼴
    private const string Card16 = "0000000000000000";         // 붙임표 없는 열여섯 자리 — Luhn 합 0 = 카드 꼴
    private const string AccountShape = "000-000-000000";     // 계좌 꼴

    private readonly BackofficeRoleGateHarness _h = new($"hitpan_gate_fst25_{Guid.NewGuid():N}");

    public void Dispose() => _h.Dispose();

    // ══════════════════════════════════════════════════════════════
    // 순 5 — DB 없는 시험
    // ══════════════════════════════════════════════════════════════

    [Fact(DisplayName = "T25-5-1 식별번호 꼴(붙임표 · 열세 자리)은 숫자 아닌 글자로 가려지고 가린 글은 Scan 을 지난다")]
    public void T25_5_1_식별번호_꼴은_가려진다()
    {
        Assert.False(char.IsDigit(BoForbiddenFieldScanner.MaskChar), "가림 글자가 숫자면 가린 결과가 규칙에 다시 걸린다(CTO 조건).");

        foreach (var raw in new[] { ResidentHyphen, ResidentPlain13 })
        {
            var body = $"고객이 불러 준 번호 {raw} 로 조회 요청";
            var masked = BoForbiddenFieldScanner.MaskResidentNo(body);

            Assert.DoesNotContain(raw, masked);
            Assert.Contains(BoForbiddenFieldScanner.MaskChar.ToString(), masked);
            Assert.StartsWith("고객이 불러 준 번호 ", masked);   // 나머지 글은 그대로
            Assert.EndsWith(" 로 조회 요청", masked);
            Assert.Equal(body.Length, masked.Length);          // 길이 그대로 — 1~2000자 검사가 흔들리지 않는다
            Assert.Null(BoForbiddenFieldScanner.Scan(masked)); // 가린 뒤엔 거절 사유 0
        }

        // 🔴 기준 :116 「식별번호 아닌 열세 자리는 거절 없이 저장 · 가림 여부는 판정 밖」 — 이 함수는
        //   열세 자리를 모두 가린다(열세 자리 카드 꼴도 가려 저장 · 원문 0 쪽). 거절은 하지 않는다.
        Assert.Null(BoForbiddenFieldScanner.Scan(BoForbiddenFieldScanner.MaskResidentNo($"번호 {ResidentPlain13}")));

        // 빈 값 · 깨끗한 글은 그대로
        Assert.Equal("", BoForbiddenFieldScanner.MaskResidentNo(null));
        Assert.Equal("재고 숫자가 다릅니다", BoForbiddenFieldScanner.MaskResidentNo("재고 숫자가 다릅니다"));
    }

    [Fact(DisplayName = "T25-5-2 🔴 양성 대조군 — 가린 뒤에도 사업자 · 카드(열여섯 자리) · 계좌 꼴은 그대로 거절")]
    public void T25_5_2_사업자_카드_계좌는_여전히_거절()
    {
        Assert.Equal("biz_no", BoForbiddenFieldScanner.Scan(BoForbiddenFieldScanner.MaskResidentNo($"사업자 {BizShape} 조회")));
        // 열여섯 자리는 식별번호 규칙(낱말 경계 열세 자리)에 안 걸려 가려지지 않고 카드 규칙이 거절해야 한다.
        Assert.Equal($"카드 {Card16} 결제", BoForbiddenFieldScanner.MaskResidentNo($"카드 {Card16} 결제"));
        Assert.Equal("card_no", BoForbiddenFieldScanner.Scan(BoForbiddenFieldScanner.MaskResidentNo($"카드 {Card16} 결제")));
        Assert.Equal("account_no", BoForbiddenFieldScanner.Scan(BoForbiddenFieldScanner.MaskResidentNo($"계좌 {AccountShape} 입금")));
        // 식별번호와 사업자 꼴이 한 글에 같이 있으면 — 식별번호는 가려지고 사업자 꼴 때문에 거절
        Assert.Equal("biz_no", BoForbiddenFieldScanner.Scan(
            BoForbiddenFieldScanner.MaskResidentNo($"{ResidentHyphen} 그리고 {BizShape}")));
    }

    /// <summary>
    /// 🔴 실제 손 접수 입구(<see cref="CsAdminController.PhoneIntake"/>)를 부른다. 식별번호 검사는 DB 를 열기 <b>전</b>
    /// 자리라, 닿을 수 없는 DB(127.0.0.1:1)를 주면 — 고치기 전 = 400 거절(DB 까지 못 감) · 고친 뒤 = 검사를 지나
    /// DB 를 열려다 접속 오류. 실물 DB 에 닿지 않는다(#39).
    /// </summary>
    [Fact(DisplayName = "T25-5-3 손 접수 입구가 식별번호 꼴 글을 거절하지 않고 저장 단계로 넘긴다 · 사업자 꼴은 DB 전 400")]
    public async Task T25_5_3_손접수_입구_거절하지_않음()
    {
        var cs = new CsAdminController(UnreachableDbConfig(), NullLogger<CsAdminController>.Instance, NullLoggerFactory.Instance)
        {
            ControllerContext = Ctx("t25-5-3"),
        };

        foreach (var raw in new[] { ResidentHyphen, ResidentPlain13 })
        {
            var req = new CsAdminController.PhoneRequest
            {
                TenantCode = "T25G", Category = "use", SubTag = "etc", Channel = "phone",
                Body = $"번호 {raw} 를 불러 주셨습니다",
            };
            await Assert.ThrowsAnyAsync<MySqlException>(() => cs.PhoneIntake(req, default));
        }

        // 양성 대조군 — 사업자 꼴은 DB 를 열기 전에 400
        var biz = await cs.PhoneIntake(new CsAdminController.PhoneRequest
        {
            TenantCode = "T25G", Category = "use", SubTag = "etc", Channel = "phone",
            Body = $"사업자 {BizShape} 로 조회",
        }, default);
        Assert.IsType<BadRequestObjectResult>(biz);
    }

    // ══════════════════════════════════════════════════════════════
    // 순 5 — DB 시험(CI)
    // ══════════════════════════════════════════════════════════════

    [Fact(DisplayName = "T25-5-4 [DB] 손 접수 · 지식 문서 등재 · 개정 — 식별번호 꼴은 가려 저장(원문 0) · 사업자 꼴은 거절")]
    public async Task T25_5_4_가려_저장_Db()
    {
        if (!await _h.TrySetUpAsync("T25-5-4")) return;
        var code = await SeedTenantAsync();
        var cs = Cs("t25-5-4");
        var kb = Kb("t25-5-4");

        // 예-2 · 예-4 — 손 접수
        foreach (var raw in new[] { ResidentHyphen, ResidentPlain13 })
        {
            var body = $"T25-5-4 손 접수 {raw} 끝";
            var res = await cs.PhoneIntake(new CsAdminController.PhoneRequest
            {
                TenantCode = code, Category = "use", SubTag = "etc", Channel = "phone", Body = body,
            }, default);
            Assert.IsType<OkObjectResult>(res);
            await using var db = await _h.OpenAsync();
            var saved = await db.ExecuteScalarAsync<string>(
                "SELECT body FROM bo_cs_tickets WHERE body LIKE 'T25-5-4 손 접수 %' ORDER BY id DESC LIMIT 1");
            Assert.DoesNotContain(raw, saved);
            Assert.Equal(BoForbiddenFieldScanner.MaskResidentNo(body), saved);
        }

        // 예-3 — 지식 문서 새로 등재 · 개정
        var created = await kb.Create(new KbController.DocRequest
        {
            Category = "dat", Title = "T25 가림", BodyMd = $"본문 {ResidentHyphen} 끝", Status = "승인",
        }, default);
        Assert.IsType<OkObjectResult>(created);
        var revised = await kb.Revise("DAT-1", new KbController.DocRequest
        {
            Title = "T25 가림(개정)", BodyMd = $"개정 본문 {ResidentPlain13} 끝", Status = "승인",
        }, default);
        Assert.IsType<OkObjectResult>(revised);

        await using (var db = await _h.OpenAsync())
        {
            var bodies = (await db.QueryAsync<string>(
                "SELECT body_md FROM bo_kb_docs WHERE issue_code = 'DAT-1' ORDER BY version")).ToList();
            Assert.Equal(2, bodies.Count);
            Assert.DoesNotContain(ResidentHyphen, bodies[0]);
            Assert.DoesNotContain(ResidentPlain13, bodies[1]);
            Assert.Contains(BoForbiddenFieldScanner.MaskChar.ToString(), bodies[0]);
            Assert.Contains(BoForbiddenFieldScanner.MaskChar.ToString(), bodies[1]);
        }

        // 양성 대조군 — 사업자 꼴은 여전히 거절 · 저장 0
        var bad = await kb.Create(new KbController.DocRequest
        {
            Category = "net", Title = "T25 거절", BodyMd = $"사업자 {BizShape}", Status = "승인",
        }, default);
        Assert.IsType<BadRequestObjectResult>(bad);
        await using (var db = await _h.OpenAsync())
        {
            Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM bo_kb_docs WHERE category = 'net'"));
        }
    }

    // ══════════════════════════════════════════════════════════════
    // 순 12 — 글자 시험(어디서나) + DB 시험(CI)
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// 🔴 등급 0 의 글자 대조다(동작 시험은 T25-12-2). <c>CsAdminController.cs</c> 에서 주석 줄(<c>--</c> · <c>//</c>)을 뺀
    /// 살아 있는 SQL 의 <c>INSERT INTO bo_cs_ticket_logs</c> 6 곳 · <c>INSERT INTO bo_cs_replies</c> 1 곳이 시각 칸을
    /// <c>UTC_TIMESTAMP(6)</c> 로 <b>명시</b>하는지 센다. 수가 바뀌면(새 INSERT 가 생기면) 여기서 빨강 — 같은 뿌리 전수.
    /// </summary>
    [Fact(DisplayName = "T25-12-1 처리 과정 INSERT 6 · 답 INSERT 1 이 시각을 UTC 로 명시한다(세션 시간대 기본값에 맡기지 않음)")]
    public void T25_12_1_INSERT_시각_명시()
    {
        var live = LiveSqlText(Path.Combine(RepoRoot(), "src", "HitPan.Backoffice.API", "Controllers", "CsAdminController.cs"));

        var logs = Regex.Matches(live, @"INSERT\s+INTO\s+bo_cs_ticket_logs\s*\(([^)]*)\)\s*VALUES\s*\((.*?)\)\s*[;""]",
            RegexOptions.Singleline);
        Assert.Equal(6, logs.Count);
        foreach (Match m in logs)
        {
            Assert.True(m.Groups[1].Value.Contains("acted_at", StringComparison.Ordinal),
                $"처리 과정 INSERT 가 acted_at 을 안 넣는다 — DDL 기본값(세션 시간대)으로 저장된다: {m.Value}");
            Assert.True(m.Groups[2].Value.Contains("UTC_TIMESTAMP(6)", StringComparison.Ordinal),
                $"처리 과정 INSERT 의 시각 값이 UTC_TIMESTAMP(6) 가 아니다: {m.Value}");
        }

        var replies = Regex.Matches(live, @"INSERT\s+INTO\s+bo_cs_replies\s*\(([^)]*)\)\s*VALUES\s*\((.*?)\)\s*[;""]",
            RegexOptions.Singleline);
        Assert.Single(replies);
        Assert.Contains("created_at", replies[0].Groups[1].Value, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Matches(replies[0].Groups[2].Value, @"UTC_TIMESTAMP\(6\)").Count);   // approved_at · created_at
    }

    /// <summary>
    /// 🔴 동작 시험. 격리 시험 DB 의 두 시각 칸 기본값을 <b>그 시험 DB 안에서만</b> 「지금 + 9 시간」으로 바꿔
    /// 세션 시간대가 KST 인 서버를 흉내 낸다(CI MariaDB 는 UTC 라 그대로 두면 고치기 전에도 초록 = 반증력 0).
    /// 출하 DDL(<c>installer/**</c>) 은 손 0 — 이 ALTER 는 시험이 끝나면 DB 째 지워진다.
    /// 그 위에서 상태 완료 · 배정 · 약속 · 분류 · 답을 부르고, 서버가 남긴 시각이 UTC 지금과 1 분 안인지 본다.
    /// </summary>
    [Fact(DisplayName = "T25-12-2 [DB] 세션 시간대가 9 시간 다른 서버에서도 처리 기록 · 답 시각이 UTC 지금과 1 분 안")]
    public async Task T25_12_2_처리기록_시각_Db()
    {
        if (!await _h.TrySetUpAsync("T25-12-2")) return;

        await using (var db = await _h.OpenAsync())
        {
            // #13 — 시험 DB 에서 두 표의 칸을 먼저 확인한다(DESCRIBE 와 같은 SHOW COLUMNS).
            var logCols = (await db.QueryAsync("SHOW COLUMNS FROM bo_cs_ticket_logs"))
                .ToDictionary(r => (string)r.Field, r => (string)r.Type);
            var replyCols = (await db.QueryAsync("SHOW COLUMNS FROM bo_cs_replies"))
                .ToDictionary(r => (string)r.Field, r => (string)r.Type);
            Assert.Equal("datetime(6)", logCols["acted_at"]);
            Assert.Equal("datetime(6)", replyCols["created_at"]);
            Assert.Equal("datetime(6)", replyCols["approved_at"]);

            await db.ExecuteAsync(@"
                ALTER TABLE bo_cs_ticket_logs
                    MODIFY acted_at datetime(6) NOT NULL DEFAULT (CURRENT_TIMESTAMP(6) + INTERVAL 9 HOUR);
                ALTER TABLE bo_cs_replies
                    MODIFY created_at datetime(6) NOT NULL DEFAULT (CURRENT_TIMESTAMP(6) + INTERVAL 9 HOUR);");
        }

        var (ticketId, _) = await SeedErpTicketAsync();
        var cs = Cs("t25-12-2");

        Assert.IsType<OkObjectResult>(await cs.Assign(ticketId, new CsAdminController.AssignRequest(), default));
        Assert.IsType<OkObjectResult>(await cs.SetPromise(ticketId, new CsAdminController.PromiseRequest(), default));
        Assert.IsType<OkObjectResult>(await cs.Recategorize(ticketId, new CsAdminController.CategoryRequest { To = "bug" }, default));
        Assert.IsType<OkObjectResult>(await cs.Reply(ticketId, new CsAdminController.ReplyRequest { Body = "T25 답" }, default));
        Assert.IsType<OkObjectResult>(await cs.ChangeStatus(ticketId, new CsAdminController.StatusRequest { To = "완료" }, default));

        await using (var db = await _h.OpenAsync())
        {
            var drifts = (await db.QueryAsync<long>(@"
                SELECT ABS(TIMESTAMPDIFF(SECOND, acted_at, UTC_TIMESTAMP(6)))
                  FROM bo_cs_ticket_logs WHERE ticket_id = @Id", new { Id = ticketId })).ToList();
            Assert.True(drifts.Count >= 4, $"처리 과정 줄이 {drifts.Count} 줄뿐이다(배정 · 약속 · 분류 · 완료 = 4 줄 이상).");
            Assert.All(drifts, d => Assert.True(d < 60, $"처리 과정 시각이 UTC 지금과 {d} 초 어긋났다 — 세션 시간대에 맡겨졌다."));

            // 기대값 :104 — 완료 처리 시각 = 그 건의 완료 시각(같은 UTC 축)
            var gap = await db.ExecuteScalarAsync<long>(@"
                SELECT ABS(TIMESTAMPDIFF(SECOND, l.acted_at, k.completed_at))
                  FROM bo_cs_ticket_logs l JOIN bo_cs_tickets k ON k.id = l.ticket_id
                 WHERE l.ticket_id = @Id AND l.to_status = '완료'", new { Id = ticketId });
            Assert.True(gap < 60, $"완료 기록 시각과 완료 시각이 {gap} 초 어긋났다.");

            // ⑻ — 답 시각(14 일 창의 축)
            var replyGap = await db.ExecuteScalarAsync<long>(@"
                SELECT ABS(TIMESTAMPDIFF(SECOND, created_at, approved_at)) FROM bo_cs_replies WHERE ticket_id = @Id",
                new { Id = ticketId });
            Assert.True(replyGap < 60, $"답 created_at 과 approved_at 이 {replyGap} 초 어긋났다.");
        }
    }

    // ══════════════════════════════════════════════════════════════
    // 순 14 — 화면 입력 검사(어디서나)
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// 🔴 등급 0 글자 대조 — 숫자 칸에 <c>Min</c> · <c>Max</c> 가 살아 있으면 입력이 말없이 잘려 붙어
    /// (0 → 1 · 3651 → 3650) 저장 앞 검사 · 서버 거절까지 가지 않는다. 주석(<c>@* *@</c>) 밖에서 그 두 속성이 0 이어야 한다.
    /// <para>⚠️ HitPan.Tests 는 HitPan.Backoffice 를 참조하지 않아(csproj 주석 :78) 화면 함수를 부를 수 없다 — 그래서
    /// 검사 식이 서버(<c>CsAdminController.SetRetention</c> 의 <c>days is &lt;= 0 or &gt; 3650</c>)와 <b>같은 식</b>인지를 글자로 본다.
    /// 화면 동작(0 · 3651 입력 → 알림 · 저장 0)은 ⑤ 재시험(T-25 예-7 · 실측팀) 몫이다.</para>
    /// </summary>
    [Fact(DisplayName = "T25-14-2 보관 일수 칸이 입력을 말없이 잘라 붙이지 않는다(Min · Max 0) · 저장 앞에서 서버와 같은 범위 검사")]
    public void T25_14_2_숫자칸_자름_없음()
    {
        var path = Path.Combine(RepoRoot(), "src", "HitPan.Backoffice", "Components", "Pages", "Platform",
            "CsNoticeRetentionDialog.razor");
        var live = Regex.Replace(File.ReadAllText(path), @"@\*.*?\*@", "", RegexOptions.Singleline);

        var field = Regex.Match(live, @"<MudNumericField\b.*?/>", RegexOptions.Singleline);
        Assert.True(field.Success, "보관 일수 숫자 칸을 못 찾았다.");
        Assert.DoesNotContain("Min=", field.Value, StringComparison.Ordinal);
        Assert.DoesNotContain("Max=", field.Value, StringComparison.Ordinal);

        var save = Regex.Match(live, @"private async Task SaveAsync\(\)\s*\{(.*?)PostAsJsonAsync", RegexOptions.Singleline);
        Assert.True(save.Success, "SaveAsync 를 못 찾았다.");
        Assert.Contains("RetentionDaysError(", save.Groups[1].Value, StringComparison.Ordinal);

        // 검사 식 = 서버와 같은 범위(0 이하 · 3650 초과 = 알림 · 빈 칸 = 무기한 통과)
        var check = Regex.Match(live, @"RetentionDaysError\(int\?\s+days\)\s*=>([^;]*);", RegexOptions.Singleline);
        Assert.True(check.Success, "RetentionDaysError 검사 함수를 못 찾았다.");
        Assert.Contains("days is <= 0 or > 3650", check.Groups[1].Value, StringComparison.Ordinal);
    }

    // ══════════════════════════════════════════════════════════════
    // 도우미
    // ══════════════════════════════════════════════════════════════

    private static IConfiguration UnreachableDbConfig() => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            // 닿을 수 없는 자리 — 실물 3306 에 붙지 않는다(#39). 비밀번호 칸 없음(자격증명 꼴 0 · CI 비밀 탐지).
            ["ConnectionStrings:BackofficeDb"] = "Server=127.0.0.1;Port=1;Database=t25_none;User=none;Connect Timeout=5;",
        }).Build();

    private IConfiguration Config() => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:BackofficeDb"] = _h.DbConnString() })
        .Build();

    private CsAdminController Cs(string actor) =>
        new(Config(), NullLogger<CsAdminController>.Instance, NullLoggerFactory.Instance) { ControllerContext = Ctx(actor) };

    private KbController Kb(string actor) =>
        new(Config(), NullLogger<KbController>.Instance) { ControllerContext = Ctx(actor) };

    private static ControllerContext Ctx(string actor) => new()
    {
        HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", actor) }, "gate")),
        },
    };

    private async Task<string> SeedTenantAsync()
    {
        var code = $"T{Guid.NewGuid():N}"[..12];
        await using var db = await _h.OpenAsync();
        await db.ExecuteAsync(@"
            INSERT INTO tenants (tenant_id, tenant_code, company_name, license_key_hash)
            VALUES (@Id, @Code, 'T25 게이트상사', 'x')",
            new { Id = Guid.NewGuid().ToString(), Code = code });
        return code;
    }

    private async Task<(long TicketId, string TenantId)> SeedErpTicketAsync()
    {
        var tenantId = Guid.NewGuid().ToString();
        var code = $"T{Guid.NewGuid():N}"[..12];
        await using var db = await _h.OpenAsync();
        await db.ExecuteAsync(@"
            INSERT INTO tenants (tenant_id, tenant_code, company_name, license_key_hash)
            VALUES (@Id, @Code, 'T25 게이트상사', 'x');
            INSERT INTO bo_cs_tickets
                (tenant_id, client_ticket_uid, received_channel, category, sub_tag, body, status, received_at)
            VALUES (@Id, @Uid, 'erp_message', 'use', 'etc', 'T25-12 쪽지', '접수', UTC_TIMESTAMP(6));",
            new { Id = tenantId, Code = code, Uid = Guid.NewGuid().ToString() });
        var id = await db.ExecuteScalarAsync<long>(
            "SELECT id FROM bo_cs_tickets WHERE tenant_id = @Id", new { Id = tenantId });
        return (id, tenantId);
    }

    /// <summary>주석 줄(<c>--</c> SQL 주석 · <c>//</c> C# 주석 · <c>///</c>)을 뺀 글 — 살아 있는 SQL 만 센다.</summary>
    private static string LiveSqlText(string path) => string.Join("\n",
        File.ReadAllLines(path).Where(l =>
        {
            var t = l.TrimStart();
            return !t.StartsWith("--", StringComparison.Ordinal) && !t.StartsWith("//", StringComparison.Ordinal);
        }));

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "HitPan.sln"))) return dir.Parent!.FullName;
            dir = dir.Parent;
        }
        throw new Xunit.Sdk.XunitException("HitPan.sln 을 못 찾았다 — 레포 뿌리를 모른다.");
    }
}
