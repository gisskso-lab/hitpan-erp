using System.Text.Json;
using Dapper;
using Xunit;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 G-14 (20261229 DC-773 · 결함 1) — 권한 확인. 틀은 G-7 과 같다(진짜 파이프라인 · 실물 서비스 · 격리 DB).
/// </summary>
/// <remarks>이 클래스에 둔 까닭 — DB 게이트 잡의 필터 <c>ApprovalRetiredAccessGate</c> 가 그대로 집는다(워크플로 0줄).</remarks>
public sealed partial class ApprovalRetiredAccessGateDbTests
{
    private const string ContractPath = "/api/labor-contracts";

    [Fact(DisplayName = "G-14 🔴 권한 확인 — 결함 1(세부는 비공개)")]
    public async Task G14_Labor_Contract_Scope()
    {
        if (!Ready("G-14")) return;
        await using var db = await OpenAsync();
        await SeedCompanyAsync(db, _tenantA, pcLimit: 5, mobileLimit: 5);
        var owner = await NewPersonAsync(db, "g14_owner", parent: true, withEmployee: false);
        var gap = await NewPersonAsync(db, "g14_gap", parent: false, withEmployee: true);
        var eul = await NewPersonAsync(db, "g14_eul", parent: false, withEmployee: true);
        var hr = await NewPersonAsync(db, "g14_hr", parent: false, withEmployee: false, "RESIGNATION");
        var noEmployee = await NewPersonAsync(db, "g14_noemp", parent: false, withEmployee: false);

        async Task<string> Contract(GatePerson who, string status)
        {
            var id = Guid.NewGuid().ToString();
            await db.ExecuteAsync(@"
                INSERT INTO labor_contracts (contract_id, tenant_id, employee_id, employee_name, start_date, salary_amount, status, created_by)
                VALUES (@Id, @T, @E, @N, '2026-12-01', 3000000, @S, @U)",
                new { Id = id, T = _tenantA, E = who.EmployeeId, N = who.Name, S = status, U = owner.UserId });
            return id;
        }

        async Task<string> Record(GatePerson signer, string contractId)
        {
            var id = Guid.NewGuid().ToString();
            await db.ExecuteAsync(@"
                INSERT INTO esign_records (esign_id, tenant_id, user_id, document_type, document_id, document_hash, provider, signer_name)
                VALUES (@Id, @T, @U, 'labor_contract', @D, 'h', 'handwritten', @N)",
                new { Id = id, T = _tenantA, U = signer.UserId, D = contractId, N = signer.Name });
            return id;
        }

        var gapDraft = await Contract(gap, "draft");
        var gapSent = await Contract(gap, "sent");
        var gapVoided = await Contract(gap, "voided");
        var eulSent = await Contract(eul, "sent");
        var eulSigned = await Contract(eul, "signed");
        var eulRecord = await Record(eul, eulSigned);
        var gapByOwner = await Record(owner, gapVoided);

        Task<PipeOutcome> Call(GatePerson who, string method, string path, object? body = null,
            HitPan.Application.Interfaces.IPermissionService? permission = null) =>
            PipeAsync(db, path, who.UserId, who.AccountType, who.Sid, null, oldDeviceJudge: false, who.EmployeeId, permission,
                method, body is null ? null : JsonSerializer.Serialize(body));

        async Task<string[]> Ids(GatePerson who, string path, string key, HitPan.Application.Interfaces.IPermissionService? permission = null) =>
            (await GetJsonAsync(db, who, path, permission)).EnumerateArray()
                .Select(x => x.GetProperty(key).GetString()!).OrderBy(x => x, StringComparer.Ordinal).ToArray();

        static string[] Sorted(params string[] ids) => ids.OrderBy(x => x, StringComparer.Ordinal).ToArray();

        // ── 목록
        var everything = Sorted(gapDraft, gapSent, gapVoided, eulSent, eulSigned);
        Assert.Equal(everything, await Ids(owner, ContractPath, "contractId"));
        Assert.Equal(everything, await Ids(hr, ContractPath, "contractId"));
        Assert.Equal(Sorted(gapSent, gapVoided), await Ids(gap, ContractPath, "contractId"));
        Assert.Equal(Sorted(gapSent, gapVoided), await Ids(gap, ContractPath + "?employeeId=" + eul.EmployeeId, "contractId"));
        Assert.Empty(await Ids(gap, ContractPath + "?status=draft", "contractId"));
        Assert.Empty(await Ids(noEmployee, ContractPath, "contractId"));
        Assert.Equal(Sorted(gapSent, gapVoided), await Ids(gap, ContractPath, "contractId", BrokenPermission()));
        Assert.Equal(Sorted(eulSent, eulSigned), await Ids(owner, ContractPath + "?employeeId=" + eul.EmployeeId, "contractId"));

        // ── 메신저에 붙일 수 있는 계약서(본인 것 · 목록과 같은 조건)
        const string attachable = "/api/chat/documents?refType=contract";
        Assert.Equal(Sorted(gapSent, gapVoided), await Ids(gap, attachable, "refId"));
        Assert.Equal(Sorted(eulSent, eulSigned), await Ids(eul, attachable, "refId"));

        // ── 한 건
        foreach (var (who, id, want) in new[]
                 {
                     (gap, gapSent, 200), (gap, gapDraft, 403), (gap, eulSent, 403), (noEmployee, eulSent, 403),
                     (hr, eulSent, 200), (hr, gapDraft, 200), (owner, gapDraft, 200),
                 })
        {
            var r = await Call(who, "GET", $"{ContractPath}/{id}");
            Assert.True(r.Status == want, $"{who.Name} 한 건 → {r.Status} (기대 {want}) · {r.Body}");
        }

        // ── 서명 이력
        Assert.Equal(Sorted(eulRecord, gapByOwner), await Ids(owner, "/api/esign", "esignId"));
        Assert.Equal(Sorted(eulRecord, gapByOwner), await Ids(hr, "/api/esign", "esignId"));
        Assert.Equal(new[] { gapByOwner }, await Ids(gap, "/api/esign", "esignId"));
        Assert.Equal(new[] { eulRecord }, await Ids(eul, "/api/esign", "esignId"));
        Assert.Empty(await Ids(noEmployee, "/api/esign", "esignId"));
        Assert.Equal(403, (await Call(gap, "GET", "/api/esign/" + eulRecord)).Status);
        Assert.Equal(200, (await Call(gap, "GET", "/api/esign/" + gapByOwner)).Status);
        Assert.Equal(200, (await Call(hr, "GET", "/api/esign/" + eulRecord)).Status);

        // ── 서명 기록 · 붙이기
        object Sign(string contractId, string provider = "handwritten", string type = "labor_contract") => new
        {
            documentType = type, documentId = contractId, documentTitle = "시험", documentHash = "h",
            provider, signerName = "서명자", signatureBlob = "AQID", manualReason = "시험 사유"
        };
        async Task<long> Records() => await db.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM esign_records WHERE tenant_id=@T", new { T = _tenantA });
        async Task<string> Status(string id) => (await db.ExecuteScalarAsync<string>("SELECT status FROM labor_contracts WHERE contract_id=@Id", new { Id = id }))!;

        var before = await Records();
        foreach (var (who, body, want) in new[]
                 {
                     (gap, Sign(eulSent), 403), (hr, Sign(eulSent), 403), (noEmployee, Sign(eulSent), 403),
                     (gap, Sign(eulSent, type: "LABOR_CONTRACT"), 403), (gap, Sign(gapSent, provider: "admin_verified"), 403),
                     (gap, Sign(gapDraft), 400), (gap, Sign(gapVoided), 400),
                 })
        {
            var r = await Call(who, "POST", "/api/esign/sign", body);
            Assert.True(r.Status == want, $"{who.Name} 서명 → {r.Status} (기대 {want}) · {r.Body}");
        }
        Assert.Equal(before, await Records());

        var signed = await Call(gap, "POST", "/api/esign/sign", Sign(gapSent));
        Assert.True(signed.Status == 200, $"본인 서명 → {signed.Status} · {signed.Body}");
        var esignId = JsonDocument.Parse(signed.Body).RootElement.GetProperty("esignId").GetString()!;

        Assert.Equal(403, (await Call(gap, "POST", $"{ContractPath}/{eulSent}/sign", new { esignId })).Status);
        Assert.Equal(400, (await Call(eul, "POST", $"{ContractPath}/{eulSent}/sign", new { esignId })).Status);
        Assert.Equal(400, (await Call(owner, "POST", $"{ContractPath}/{eulSent}/sign", new { esignId })).Status);
        Assert.Equal("sent", await Status(eulSent));
        var attached = await Call(gap, "POST", $"{ContractPath}/{gapSent}/sign", new { esignId });
        Assert.True(attached.Status == 200, $"본인 서명 붙이기 → {attached.Status} · {attached.Body}");
        Assert.Equal("signed", await Status(gapSent));

        // ── 대표
        var byOwner = await Call(owner, "POST", "/api/esign/sign", Sign(eulSent, provider: "admin_verified"));
        Assert.True(byOwner.Status == 200, $"대표 대신 확인 → {byOwner.Status} · {byOwner.Body}");
        var ownerSign = JsonDocument.Parse(byOwner.Body).RootElement.GetProperty("esignId").GetString();
        Assert.Equal(200, (await Call(owner, "POST", $"{ContractPath}/{eulSent}/sign", new { esignId = ownerSign })).Status);
        Assert.Equal("signed", await Status(eulSent));
    }
}
