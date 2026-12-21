using System.Text;
using System.Text.RegularExpressions;
using Xunit;
using Xunit.Sdk;

namespace HitPan.Tests.Installer;

/// <summary>
/// L2 설치기 묶음 SG-1 정적 게이트(작업지시서 docs/설계/20261221_L2_설치기묶음_설계_작업지시서_초안.md §9).
/// 글자로만 본다 — 실행 0. 등급 목표 1(CI). 「막는다」 는 ⑤ 되돌린 EXE 실측 뒤에만 쓴다.
/// 되돌리면 빨강: 바닥 0b2bb861 의 iss 로 바꿔 돌리면 아래 시험이 모두 실패해야 한다(개발명세서 §4 기록).
/// </summary>
public class InstallerL2StaticGateTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "HitPan.sln"))) return dir.Parent!.FullName;
            dir = dir.Parent;
        }
        throw new XunitException("HitPan.sln 을 못 찾았다.");
    }

    private static string Iss() =>
        File.ReadAllText(Path.Combine(RepoRoot(), "installer", "HitPan-Universal.iss"), Encoding.UTF8)
            .Replace("\r", "", StringComparison.Ordinal);

    private static IEnumerable<string> CodeLines(string iss) =>
        iss.Split('\n').Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)
                                && !l.TrimStart().StartsWith(";", StringComparison.Ordinal));

    private static string Body(string iss, string signature)
    {
        int s = iss.IndexOf(signature, StringComparison.Ordinal);
        if (s < 0) throw new XunitException($"iss 에 '{signature}' 가 없다.");
        int e = iss.IndexOf("\nend;", s, StringComparison.Ordinal);
        if (e < 0) throw new XunitException($"'{signature}' 의 끝을 못 찾았다.");
        return iss.Substring(s, e - s);
    }

    // 평 MsgBox 로 남겨도 되는 자리(W-e8 셈 표) — 이 밖의 평 MsgBox 가 생기면 빨강.
    private static readonly string[] AllowedPlainMsgBox =
    {
        "SkipResponse := MsgBox(",                 // 옛 LOCAL · 부모계정 없이 YES/NO 3 — 새 갈래 Exit 뒤(죽은 줄 · #1)
        "MsgBox('설치를 진행할 수 없습니다.'",       // DBPW-ROOT · DBPW-FMT — 빌드 결함일 때만
        "MsgBox('비밀번호가 맞지 않습니다.",          // AskPassword 안 — 무인이면 닿지 않음
        "MsgBox('관리자 권한이 필요합니다.'",         // InitializeSetup
        "MsgBox('일부 항목을 지우지 못했습니다.",      // 제거 — UninstallSilent 거름 안
    };

    [Fact]
    public void SG1_무인도달_평MsgBox는_셈표_밖에_0()
    {
        var bad = CodeLines(Iss())
            .Where(l => l.Contains("MsgBox(", StringComparison.Ordinal) && !l.Contains("SuppressibleMsgBox(", StringComparison.Ordinal))
            .Where(l => !AllowedPlainMsgBox.Any(a => l.Contains(a, StringComparison.Ordinal)))
            .ToList();
        Assert.True(bad.Count == 0, "셈 표 밖 평 MsgBox:\n" + string.Join("\n", bad));
    }

    [Fact]
    public void SG1_시리얼없음_150이_LOCAL갈래보다_먼저_빠진다()
    {
        string body = Body(Iss(), "function NextButtonClick(");
        int gate = body.IndexOf("HpLogPreFail(150)", StringComparison.Ordinal);
        int local = body.IndexOf("G_TenantCode := 'LOCAL'", StringComparison.Ordinal);
        Assert.True(gate > 0, "150 갈래가 없다.");
        Assert.True(local < 0 || gate < local, "LOCAL 대입이 150 갈래보다 앞에 있다.");
        // 두 LOCAL 대입 모두 바로 앞 갈래 머리에 Exit 가 있어야 한다(닿지 않음).
        foreach (Match m in Regex.Matches(body, "G_TenantCode := 'LOCAL'"))
        {
            int head = body.LastIndexOf("SkipResponse := MsgBox(", m.Index, StringComparison.Ordinal);
            Assert.True(head > 0, "LOCAL 대입 앞 YES/NO 머리를 못 찾았다.");
            int exitBefore = body.LastIndexOf("Exit;", head, StringComparison.Ordinal);
            int falseBefore = body.LastIndexOf("Result := False;", head, StringComparison.Ordinal);
            Assert.True(exitBefore > 0 && falseBefore > 0 && head - exitBefore < 400,
                "LOCAL 갈래 YES/NO 바로 앞에 False · Exit 가 없다 — 닿는 길이 열려 있다.");
        }
        Assert.Contains("HpLogPreFail(151)", body, StringComparison.Ordinal);
        Assert.Contains("HpLogPreFail(152)", body, StringComparison.Ordinal);
        Assert.Contains("HpLogPreFail(153)", body, StringComparison.Ordinal);
    }

    /// <summary>
    /// 3V-L2-15: 멈춤 갈래 150 · 151 · 152 · 153 마다 — 번호 로그 뒤 첫 「Exit;」 앞에 「Result := False;」 가 있고,
    /// 그 Exit 가 옛 「계속 설치」 줄(YES/NO 머리 · LOCAL 대입 · 증표 비움)보다 앞이어야 한다. 한 갈래의 Exit 만 지워도 빨강.
    /// </summary>
    [Theory]
    [InlineData(150)]
    [InlineData(151)]
    [InlineData(152)]
    [InlineData(153)]
    public void SG1_멈춤갈래마다_False_Exit가_옛계속설치줄보다_먼저(int code)
    {
        string body = string.Join("\n", CodeLines(Body(Iss(), "function NextButtonClick(")));
        int at = body.IndexOf($"HpLogPreFail({code})", StringComparison.Ordinal);
        Assert.True(at > 0, $"{code} 갈래가 없다.");
        int exit = body.IndexOf("Exit;", at, StringComparison.Ordinal);
        Assert.True(exit > 0, $"{code} 뒤 Exit 가 없다.");
        int fls = body.IndexOf("Result := False;", at, StringComparison.Ordinal);
        Assert.True(fls > 0 && fls < exit, $"{code} 갈래 Exit 앞에 Result := False 가 없다.");
        foreach (var cont in new[] { "SkipResponse := MsgBox(", "G_TenantCode := 'LOCAL'", "G_SignedProof := '';" })
        {
            int c = body.IndexOf(cont, at, StringComparison.Ordinal);
            Assert.True(c < 0 || exit < c, $"{code} 갈래 Exit 보다 옛 계속 설치 줄 '{cont}' 이 먼저 온다 — 닿는 길이 열려 있다.");
        }
    }

    [Fact]
    public void SG1_UninstallRun_워치독줄은_주석이다()
    {
        string iss = Iss();
        int s = iss.IndexOf("[UninstallRun]", StringComparison.Ordinal);
        int e = iss.IndexOf("\n[", s + 1, StringComparison.Ordinal);
        var live = iss.Substring(s, e - s).Split('\n')
            .Where(l => !l.TrimStart().StartsWith(";", StringComparison.Ordinal))
            .Where(l => l.Contains("HitPan.Watchdog.exe", StringComparison.Ordinal));
        Assert.Empty(live);
        Assert.Contains("procedure CurUninstallStepChanged(", iss, StringComparison.Ordinal);
    }

    [Fact]
    public void SG1_ExecLogged_바깥따옴표()
    {
        string body = Body(Iss(), "function ExecLogged(");
        Assert.Contains("'/C \"' + CmdLine + ' > \"' + OutFile + '\" 2>&1\"'", body, StringComparison.Ordinal);
    }

    [Fact]
    public void SG1_새_정지함수에_taskkill_IM_0_그리고_부르는자리는_새함수()
    {
        string iss = Iss();
        foreach (var sig in new[] { "procedure StopRunningComponentsBounded(", "function HpStopServiceBounded(",
                                    "procedure HpKillImageBounded(", "function HpExecBounded(",
                                    "procedure CurUninstallStepChanged(" })
        {
            string body = string.Join("\n", CodeLines(Body(iss, sig)));
            Assert.DoesNotContain("/IM ", body, StringComparison.Ordinal);
        }
        string step = Body(iss, "procedure CurStepChanged(");
        // 3V-L2-09: iss 전체 산 줄에서 기한 없는 taskkill /IM 0 — 예외 둘만(개발명세서 §1-5 전수 셈):
        //   ① 옛 StopRunningComponentsForReinstall 본문(부름 0 · #1 로 남김) ② DeinitializeSetup(377-2 §4 「0 줄」 · 3V-L2-03 남은 것).
        string rest = iss.Replace(Body(iss, "procedure StopRunningComponentsForReinstall("), "", StringComparison.Ordinal)
                         .Replace(Body(iss, "procedure DeinitializeSetup("), "", StringComparison.Ordinal);
        var liveIm = CodeLines(rest).Where(l => l.Contains("taskkill /F /IM", StringComparison.Ordinal)).ToList();
        Assert.True(liveIm.Count == 0, "기한 없는 taskkill /IM 산 줄:\n" + string.Join("\n", liveIm));
        Assert.DoesNotContain(CodeLines(iss), l => l.Contains("StopRunningComponentsForReinstall()", StringComparison.Ordinal)
                                                   && !l.Contains("procedure ", StringComparison.Ordinal));
        var calls = CodeLines(step).Where(l => l.Contains("StopRunningComponents", StringComparison.Ordinal)).ToList();
        Assert.Single(calls);
        Assert.Contains("StopRunningComponentsBounded();", calls[0], StringComparison.Ordinal);
    }
}
