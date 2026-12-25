using System.Diagnostics;

namespace HitPan.Watchdog.Stages;

public class WS28A_WindowsUpdate
{
    private readonly ILogger<WS28A_WindowsUpdate> _logger;

    public WS28A_WindowsUpdate(ILogger<WS28A_WindowsUpdate> logger)
    {
        _logger = logger;
    }

    public bool DetectImminentReboot()
    {
        if (!OperatingSystem.IsWindows()) return false;

        try
        {
            // 봉합 (2026-06-23, 6차 전수조사 D-P2-04): 종전엔 Message.Contains("TrustedInstaller") 로 걸렀는데,
            //   한국어 Windows 의 1074 이벤트 메시지는 영문 리터럴 "TrustedInstaller" 를 포함하지 않을 수 있어
            //   (메시지 현지화) 재부팅 임박을 놓쳤다(헌법 #28 자가복구 미작동). 이벤트 ID 1074(예정된 재시작/종료)는
            //   그 자체로 재부팅 신호이므로, Message 영문 의존을 제거하고 Source(TrustedInstaller/Winlogon=업데이트·
            //   시스템 재부팅)로 좁힌다. Source 도 못 읽으면 1074 만으로 보수적 감지(post-reboot 점검은 재부팅이면
            //   도는 게 안전 — 헌법 #28).
            // 고침 (2026-12-23, 작3 L5 DF-E-383 ①): 종전 호출 자리의 「번호 == 1074」 비교는 User32 1074 의 실제
            //   번호 2147484722(0x80000432 · Qualifiers 32768 · R1 실측 R15)를 못 걸러 감지가 늘 거짓이었다(#28 ① 0회).
            //   비교를 순수 판정 IsRebootEvent(아래 16비트 == 1074 · 출처 거름 글자 그대로)로 옮기고,
            //   감지 꼴 = 로그 읽기 ReadSystemRows → 순수 판정 HasImminentReboot(C2). 시간 창은 UTC(PM 결재 §11-1 · F3).
            //   감지 창 10분 · 줄 수 200 · 출처 거름 뜻 그대로.
            var nowUtc = DateTime.UtcNow;
            var rows = ReadSystemRows(nowUtc.AddMinutes(-10), 200);
            if (HasImminentReboot(rows, nowUtc, out var hit))
            {
                var src = hit.Src ?? string.Empty;
                _logger.LogWarning("WS-28-A: 재시작 이벤트 1074 감지 (Source={Source}) at {Time}", src, hit.Utc.ToLocalTime());
                return true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "WS-28-A: EventLog read failure");
        }
        return false;
    }

    // 작3 L5 DF-E-383 ② (C3): 부팅 뒤 되돌아보기 — 서비스 시작 길(Worker 기동 · while 앞)에서 불린다.
    //   표지 길(끄기 전 고리 한 번)을 놓쳐도, 이번 부팅 직전 30분 안의 1074 가 System 로그에 있으면 참.
    //   예외는 함수 안에서 잡아 경고 + 거짓(#15) — 시작 길에서 예외가 새어 워치독이 죽는 길을 막는다.
    public bool DetectRebootBeforeBoot(DateTime bootTimeUtc)
    {
        if (!OperatingSystem.IsWindows()) return false;
        return DetectRebootBeforeBootCore(bootTimeUtc, ReadSystemRows);
    }

    // 시험 자리(U10): 읽기를 바꿔 끼울 수 있게 몸통을 뗐다. 운영은 ReadSystemRows 를 넣어 부른다.
    internal bool DetectRebootBeforeBootCore(
        DateTime bootTimeUtc,
        Func<DateTime, int, IEnumerable<(long Id, string? Src, DateTime Utc)>> read)
    {
        try
        {
            var rows = read(bootTimeUtc.Add(-LookBackWindow), LookBackMaxRows);
            if (HasRebootBeforeBoot(rows, bootTimeUtc))
            {
                _logger.LogWarning("WS-28-A: 부팅 뒤 되돌아보기 — 이번 부팅({Boot:o}) 직전 재시작 이벤트 1074 감지", bootTimeUtc);
                return true;
            }
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "WS-28-A: 부팅 뒤 되돌아보기 실패 — 정기 루프가 이어 점검");
            return false;
        }
    }

    // 되돌아보기 창 30분 · 줄 상한 5000 = 설계 선택(설계 §5 C5 표기 · 업데이트 재부팅 판 실측 0 · R2 메모).
    internal static readonly TimeSpan LookBackWindow = TimeSpan.FromMinutes(30);
    internal const int LookBackMaxRows = 5000;
    // 부팅 시각 추정 오차 흡수(위 끝 + 1분 · 선행검증 §11-4 · §12 ⓒ).
    internal static readonly TimeSpan LookBackUpperSlack = TimeSpan.FromMinutes(1);

    // 순수 판정 — 출처 거름은 종전 :35 ~ :38 글자 그대로. 번호는 아래 16비트(이벤트 뷰어 「이벤트 ID」 칸 · P1).
    internal static bool IsRebootEvent(long instanceId, string? source)
    {
        if ((instanceId & 0xFFFF) != 1074) return false;
        var src = source ?? string.Empty;
        return src.Length == 0
            || src.Contains("TrustedInstaller", StringComparison.OrdinalIgnoreCase)
            || src.Contains("Winlogon", StringComparison.OrdinalIgnoreCase)
            || src.Contains("USER32", StringComparison.OrdinalIgnoreCase);
    }

    // 순수 판정(C2) — 지금 기준 10분 안의 재부팅 이벤트 첫 줄.
    internal static bool HasImminentReboot(
        IEnumerable<(long Id, string? Src, DateTime Utc)> rows,
        DateTime nowUtc,
        out (long Id, string? Src, DateTime Utc) hit)
    {
        var cutoff = nowUtc.AddMinutes(-10);
        foreach (var row in rows)
        {
            if (IsRebootEvent(row.Id, row.Src) && row.Utc >= cutoff)
            {
                hit = row;
                return true;
            }
        }
        hit = default;
        return false;
    }

    // 순수 판정(②) — 부팅 − 30분 ≤ t ≤ 부팅 + 1분 안의 재부팅 이벤트가 있나. 부팅마다 바로 앞 1074 로 따로 걸린다.
    internal static bool HasRebootBeforeBoot(
        IEnumerable<(long Id, string? Src, DateTime Utc)> rows,
        DateTime bootTimeUtc)
    {
        var lower = bootTimeUtc - LookBackWindow;
        var upper = bootTimeUtc + LookBackUpperSlack;
        foreach (var row in rows)
        {
            if (IsRebootEvent(row.Id, row.Src) && row.Utc >= lower && row.Utc <= upper)
                return true;
        }
        return false;
    }

    // 로그 한 줄 → (번호 · 출처 · UTC 시각). TimeGenerated 는 지역 시각(Kind=Local)이라 UTC 로 바꾼다(F3).
    internal static (long Id, string? Src, DateTime Utc) ToRow(long instanceId, string? source, DateTime timeGenerated)
        => (instanceId, source, timeGenerated.ToUniversalTime());

    // 로그 읽기(C2) — 최신 → 옛 순 · stopBeforeUtc 보다 옛 줄이면 멈춤 · maxRows 줄에서 멈춤 · 번호 · 출처 비교 0.
    internal static List<(long Id, string? Src, DateTime Utc)> ReadSystemRows(DateTime stopBeforeUtc, int maxRows)
    {
        var rows = new List<(long Id, string? Src, DateTime Utc)>();
        if (!OperatingSystem.IsWindows()) return rows;

        using var log = new EventLog("System");
        var count = log.Entries.Count;
        for (int i = count - 1; i >= 0 && i >= count - maxRows; i--)
        {
            var entry = log.Entries[i];
            var row = ToRow(entry.InstanceId, entry.Source, entry.TimeGenerated);
            if (row.Utc < stopBeforeUtc) break;
            rows.Add(row);
        }
        return rows;
    }
}
