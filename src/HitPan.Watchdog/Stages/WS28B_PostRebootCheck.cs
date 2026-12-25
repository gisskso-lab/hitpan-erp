namespace HitPan.Watchdog.Stages;

public class WS28B_PostRebootCheck
{
    private readonly ILogger<WS28B_PostRebootCheck> _logger;
    private readonly string _flagPath;

    public WS28B_PostRebootCheck(ILogger<WS28B_PostRebootCheck> logger)
    {
        _logger = logger;
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "HitPan", "Watchdog");
        Directory.CreateDirectory(dir);
        _flagPath = Path.Combine(dir, "post_reboot_check.flag");
    }

    // 작3 L5 DF-E-383 (U7 시험 자리): 표지 파일 경로를 바꿔 끼운다 — 운영은 위 생성자만 쓴다.
    internal WS28B_PostRebootCheck(ILogger<WS28B_PostRebootCheck> logger, string flagPath)
    {
        _logger = logger;
        _flagPath = flagPath;
    }

    // 작3 L5 DF-E-383 ②: ShouldRunPostRebootCheck :40 ~ :41 셈을 그대로 꺼냄(그 본문은 그대로 둠 · #1).
    public DateTime BootTimeUtc => DateTime.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64);

    public bool IsWithinPostBootWindow => TimeSpan.FromMilliseconds(Environment.TickCount64).TotalMinutes < 30;

    // 작3 L5 DF-E-383 ② (C1): 기동 때 재부팅 후 점검을 돌지 — 표지 참이면 돎 · 아니면 부팅 30분 창 안에서 되돌아보기.
    //   lookBack 을 함수로 받아 표지 참 · 창 밖이면 로그를 읽지 않는다(종전 시작 길 읽기 0 과 같음).
    internal static bool ShouldRecoverAtStart(bool flagSaysRun, bool withinPostBootWindow, Func<bool> lookBack)
        => flagSaysRun || (withinPostBootWindow && lookBack());

    public void MarkPostRebootCheck()
    {
        try
        {
            File.WriteAllText(_flagPath, DateTime.UtcNow.ToString("O"));
            _logger.LogInformation("WS-28-B: post-reboot check flag set");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "WS-28-B: flag write failure");
        }
    }

    public bool ShouldRunPostRebootCheck()
    {
        if (!File.Exists(_flagPath)) return false;
        try
        {
            // 봉합 (2026-06-23, 6차 전수조사 D-P2-03): 종전엔 uptime<5분 일 때만 true 라, 워치독이 지연 시작
            //   (Defender 스캔·디스크 부하로 부팅 후 5분 넘어 첫 틱)되면 재부팅 복구를 영구 스킵했다(헌법 #28).
            //   또 false 분기에서 ClearFlag 를 안 해 만료 플래그가 잔존했다.
            //   해법: ① 창을 30분으로 넓혀 지연 시작 흡수 ② '이번 부팅 세션에서 찍힌 플래그인지'를 부팅 시각과
            //   비교해 판정(uptime 으로 부팅 시각 역산, 플래그 기록 시각이 그 이후면 이번 부팅 건) ③ 24시간 넘은
            //   오래된 플래그는 만료로 보고 정리해 잔존 차단.
            var uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);
            var bootTimeUtc = DateTime.UtcNow - uptime;

            if (DateTime.TryParse(File.ReadAllText(_flagPath).Trim(), null,
                    System.Globalization.DateTimeStyles.RoundtripKind, out var flagUtc))
            {
                // 24시간 넘은 플래그 = 만료(처리 못 한 채 방치). 정리하고 스킵 — 정기 루프가 점검을 이어간다.
                if (DateTime.UtcNow - flagUtc > TimeSpan.FromHours(24))
                {
                    ClearFlag();
                    return false;
                }
                // 부팅 시각 이후 ~ 부팅 30분 이내에 찍힌 플래그면 이번 부팅의 미처리 건.
                return flagUtc >= bootTimeUtc.AddMinutes(-5) && uptime.TotalMinutes < 30;
            }

            // 플래그 시각 파싱 실패(구버전 형식 등) — uptime 창만으로 보수적 판정(30분).
            return uptime.TotalMinutes < 30;
        }
        catch (Exception ex)
        {
            // 작3 L5 DF-E-383 ③ (#15): 판정 실패를 말없이 「안 돈다」로 두지 않는다.
            _logger.LogWarning(ex, "WS-28-B: post-reboot 판정 실패 — 정기 루프가 이어 점검");
            return false;
        }
    }

    public void ClearFlag()
    {
        try { if (File.Exists(_flagPath)) File.Delete(_flagPath); }
        catch (Exception ex) { _logger.LogWarning(ex, "WS-28-B: flag delete failure"); }
    }
}
