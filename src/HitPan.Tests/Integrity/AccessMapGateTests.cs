using System.Security.Cryptography;
using System.Text;
using Xunit;
using Xunit.Abstractions;

namespace HitPan.Tests.Integrity;

/// <summary>
/// 🔴 20261225 DC-753 — G-10 문 목록 게이트(반사 · DB 불필요). 권한 표식이 없는 함수가 목록과 정확히 같은지 본다.
/// </summary>
/// <remarks>
/// <para><b>G-1 과 가르는 법</b> — G-1(<see cref="StaffPermissionDoorGateTests"/>)은 「이번에 고친 문이 그대로인가」,
/// G-10 은 「나머지에서 문이 달라졌나」. G-1 의 표에 있는 함수는 여기서 건너뛴다.</para>
/// <para><b>목록</b>(<c>AccessMapGateTests.List.cs</c>)은 이름 대신 지문이다. 목록에 있다 = 「지금 있는 것」일 뿐 「괜찮다」는 판정이 아니다.</para>
/// <para><b>빨강이면</b> — 새 함수를 만들었으면 권한 표식(<c>[RequirePermission]</c>)이나 대표만(<c>TenantAdminOnly</c>)을 붙인다.
/// 누구나 쓰는 것이 맞으면 결재 뒤 지문을 목록에 더한다. 문을 닫았으면 그 지문을 목록에서 뺀다.
/// 문의 종류가 바뀌어도 지문이 달라진다.</para>
/// <para><b>세는 도구</b> — 개발 PC 에서 환경 변수 <c>HITPAN_ACCESS_MAP_DUMP</c> 에 레포 밖 파일 경로를 주고 이 시험을 돌리면
/// 지문과 이름의 짝을 그 파일에 쓴다. CI 에서는 켜도 쓰지 않는다. 그 파일은 레포에 올리지 않는다.</para>
/// </remarks>
public sealed partial class AccessMapGateTests
{
    private readonly ITestOutputHelper _out;

    public AccessMapGateTests(ITestOutputHelper output) => _out = output;

    /// <summary>「컨트롤러.함수 · 동사 · 문」의 SHA-256 앞 16자. 눈에 안 띄게 할 뿐 비밀이 아니다.</summary>
    internal static string Fingerprint(ApiDoor d) => Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes($"{d.Key}·{d.Verb}·{d.ClassDoor}>{d.MethodDoor}")))[..16].ToLowerInvariant();

    [Fact(DisplayName = "G-10 🔴 권한 표식이 없는 함수가 목록과 정확히 같다 · G-1 + 닫힘 + 목록 = 전체 함수(세부는 비공개)")]
    public void G10_문_목록()
    {
        var all = ApiDoor.ReadAll();
        var g1Keys = StaffPermissionDoorGateTests.Table.Select(r => (r.Key, r.Verb)).ToHashSet();
        var g1 = all.Where(d => g1Keys.Contains((d.Key, d.Verb))).ToList();
        var rest = all.Except(g1).ToList();
        var closed = rest.Where(d => d.Closed).ToList();
        var open = rest.Where(d => !d.Closed).ToList();
        DumpNames(open);

        var actual = open.Select(Fingerprint).ToList();
        var listed = Listed;
        _out.WriteLine($"전체 {all.Count} = G-1 {g1.Count} + 닫힘 {closed.Count} + 목록 대상 {open.Count} · 목록 {listed.Length}");

        // 빠진 함수 · 두 번 센 함수가 없다
        Assert.Equal(all.Count, all.Distinct().Count());
        Assert.Equal(StaffPermissionDoorGateTests.Table.Length, g1.Count);
        Assert.Equal(actual.Count, actual.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(listed.Length, listed.Distinct(StringComparer.Ordinal).Count());

        var added = actual.Except(listed, StringComparer.Ordinal).ToList();
        var report = new List<string>();
        if (added.Count > 0) report.Add($"목록에 없는 문 {added.Count}");
        var gone = listed.Except(actual, StringComparer.Ordinal).Count();
        if (gone > 0) report.Add($"목록에서 줄음 {gone}");

        Assert.True(report.Count == 0, string.Join(" · ", report) + " · 세부는 비공개(보는 법 = 이 시험의 remarks 「세는 도구」)");
        Assert.Equal(all.Count, g1.Count + closed.Count + listed.Length);
    }

    private static bool OnCi =>
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CI")) ||
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));

    /// <summary>세는 도구 — 개발 PC 에서 경로를 준 때만 레포 밖 파일에 쓴다. CI 에서는 아무것도 하지 않는다.</summary>
    private static void DumpNames(IEnumerable<ApiDoor> open)
    {
        var path = Environment.GetEnvironmentVariable("HITPAN_ACCESS_MAP_DUMP");
        if (OnCi || string.IsNullOrWhiteSpace(path)) return;
        var full = Path.GetFullPath(path);
        Assert.False(full.StartsWith(StaffPermissionDoorGateTests.RepoRoot(), StringComparison.OrdinalIgnoreCase),
            "지문과 이름의 짝은 레포 밖에만 쓴다");
        File.WriteAllLines(full, open.Select(d => $"{Fingerprint(d)}\t{d.Key}\t{d.Verb}\t{d.ClassDoor}>{d.MethodDoor}"));
    }
}
