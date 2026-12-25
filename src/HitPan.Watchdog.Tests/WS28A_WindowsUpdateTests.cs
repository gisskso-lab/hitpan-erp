using HitPan.Watchdog.Stages;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;

namespace HitPan.Watchdog.Tests;

public class WS28A_WindowsUpdateTests
{
    [Fact]
    public void DetectImminentReboot_DoesNotThrow()
    {
        var a = new WS28A_WindowsUpdate(NullLogger<WS28A_WindowsUpdate>.Instance);
        var ex = Record.Exception(() => a.DetectImminentReboot());
        Assert.Null(ex);
    }

    // U1 (L5 DF-E-383): User32 1074 real InstanceId = 2147484722 (0x80000432) - R1 measured (R15 net_instanceid).
    [Fact]
    public void U1_IsRebootEvent_User32_RealInstanceId_IsTrue()
    {
        Assert.True(WS28A_WindowsUpdate.IsRebootEvent(2147484722L, "User32"));
    }

    // U2: plain 1074 still true.
    [Fact]
    public void U2_IsRebootEvent_Plain1074_IsTrue()
    {
        Assert.True(WS28A_WindowsUpdate.IsRebootEvent(1074L, "User32"));
    }

    // U3: other event numbers false - incl. same high bits with different low 16 bits (0x80000434 = 1076).
    [Theory]
    [InlineData(1076L)]
    [InlineData(2147484724L)]
    [InlineData(6006L)]
    [InlineData(0x10000000L + 1075L)]
    public void U3_IsRebootEvent_OtherNumber_IsFalse(long id)
    {
        Assert.False(WS28A_WindowsUpdate.IsRebootEvent(id, "User32"));
    }

    // U4: source filter kept as before (empty / TrustedInstaller / Winlogon / USER32 only).
    [Fact]
    public void U4_IsRebootEvent_OtherSource_IsFalse_FilterKept()
    {
        Assert.False(WS28A_WindowsUpdate.IsRebootEvent(2147484722L, "Microsoft-Windows-Kernel-Power"));
        Assert.True(WS28A_WindowsUpdate.IsRebootEvent(2147484722L, null));
        Assert.True(WS28A_WindowsUpdate.IsRebootEvent(2147484722L, ""));
        Assert.True(WS28A_WindowsUpdate.IsRebootEvent(2147484722L, "TrustedInstaller"));
        Assert.True(WS28A_WindowsUpdate.IsRebootEvent(2147484722L, "Winlogon"));
    }

    private static readonly DateTime Boot = new(2026, 12, 23, 3, 0, 0, DateTimeKind.Utc);

    // U5: look-back - reboot event 29 s before boot (R15 gap) = true.
    [Fact]
    public void U5_HasRebootBeforeBoot_29sBeforeBoot_IsTrue()
    {
        var rows = new[] { (2147484722L, (string?)"User32", Boot.AddSeconds(-29)) };
        Assert.True(WS28A_WindowsUpdate.HasRebootBeforeBoot(rows, Boot));
    }

    // U6: same row 31 min before boot = false (window 30 min).
    [Fact]
    public void U6_HasRebootBeforeBoot_31minBeforeBoot_IsFalse()
    {
        var rows = new[] { (2147484722L, (string?)"User32", Boot.AddMinutes(-31)) };
        Assert.False(WS28A_WindowsUpdate.HasRebootBeforeBoot(rows, Boot));
    }

    // U5-local / U6-local (F3): input given as LOCAL time (EventLogEntry.TimeGenerated Kind=Local) goes through ToRow -> UTC.
    [Fact]
    public void U5_Local_TimeGeneratedLocal_ConvertedToUtc_IsTrue()
    {
        var local = Boot.AddSeconds(-29).ToLocalTime();
        Assert.Equal(DateTimeKind.Local, local.Kind);
        var row = WS28A_WindowsUpdate.ToRow(2147484722L, "User32", local);
        Assert.Equal(DateTimeKind.Utc, row.Utc.Kind);
        Assert.Equal(Boot.AddSeconds(-29), row.Utc);
        Assert.True(WS28A_WindowsUpdate.HasRebootBeforeBoot(new[] { row }, Boot));
    }

    [Fact]
    public void U6_Local_TimeGeneratedLocal_31minBefore_IsFalse()
    {
        var local = Boot.AddMinutes(-31).ToLocalTime();
        var row = WS28A_WindowsUpdate.ToRow(2147484722L, "User32", local);
        Assert.Equal(DateTimeKind.Utc, row.Utc.Kind);
        Assert.False(WS28A_WindowsUpdate.HasRebootBeforeBoot(new[] { row }, Boot));
    }

    // U5-delta (selection check 11-4 / CTO 12 c): bootTimeUtc estimated delta seconds EARLY;
    //   reboot event at real boot - 0 s. Upper edge +1 min: delta 60 = true, delta 61 = false. Also design point delta 10 / real boot - 29 s.
    [Theory]
    [InlineData(60, 0, true)]
    [InlineData(61, 0, false)]
    [InlineData(10, -29, true)]
    public void U5_Delta_UpperEdge(int deltaSec, int eventOffsetFromRealBootSec, bool expected)
    {
        var realBoot = Boot;
        var estimatedBoot = realBoot.AddSeconds(-deltaSec);
        var rows = new[] { (2147484722L, (string?)"User32", realBoot.AddSeconds(eventOffsetFromRealBootSec)) };
        Assert.Equal(expected, WS28A_WindowsUpdate.HasRebootBeforeBoot(rows, estimatedBoot));
    }

    // U5 extra: chained boots - each boot uses its own preceding 1074; a 1074 outside the window does not count.
    [Fact]
    public void U5_HasRebootBeforeBoot_NonRebootRowsIgnored()
    {
        var rows = new[]
        {
            (6005L, (string?)"EventLog", Boot.AddSeconds(5)),
            (2147484724L, (string?)"User32", Boot.AddSeconds(-20)),
            (2147484722L, (string?)"Kernel-Power", Boot.AddSeconds(-10)),
        };
        Assert.False(WS28A_WindowsUpdate.HasRebootBeforeBoot(rows, Boot));
    }

    // U9 (C2): pure judgment used by DetectImminentReboot catches real InstanceId.
    [Fact]
    public void U9_HasImminentReboot_RealInstanceId_IsTrue_AndOutOfWindowFalse()
    {
        var now = Boot;
        var rows = new[] { (2147484722L, (string?)"User32", now.AddMinutes(-1)) };
        Assert.True(WS28A_WindowsUpdate.HasImminentReboot(rows, now, out var hit));
        Assert.Equal(2147484722L, hit.Id);

        var old = new[] { (2147484722L, (string?)"User32", now.AddMinutes(-11)) };
        Assert.False(WS28A_WindowsUpdate.HasImminentReboot(old, now, out _));
    }

    // U10 (C3): read throws inside DetectRebootBeforeBootCore -> false, no throw, one warning log.
    [Fact]
    public void U10_DetectRebootBeforeBootCore_ReadThrows_ReturnsFalse_AndWarns()
    {
        var log = new WS28RecordingLogger<WS28A_WindowsUpdate>();
        var a = new WS28A_WindowsUpdate(log);
        bool result = true;
        var ex = Record.Exception(() =>
        {
            result = a.DetectRebootBeforeBootCore(Boot, (_, _) => throw new InvalidOperationException("log corrupted"));
        });
        Assert.Null(ex);
        Assert.False(result);
        Assert.Single(log.Entries, e => e.Level == LogLevel.Warning && e.Exception is InvalidOperationException);
    }

    // U10 extra: read gets window start = boot - 30 min and cap 5000.
    [Fact]
    public void U10_DetectRebootBeforeBootCore_ReadArgs_WindowAndCap()
    {
        var a = new WS28A_WindowsUpdate(NullLogger<WS28A_WindowsUpdate>.Instance);
        DateTime gotStop = default;
        int gotMax = 0;
        var result = a.DetectRebootBeforeBootCore(Boot, (stop, max) =>
        {
            gotStop = stop;
            gotMax = max;
            return new[] { (2147484722L, (string?)"User32", Boot.AddSeconds(-29)) };
        });
        Assert.True(result);
        Assert.Equal(Boot.AddMinutes(-30), gotStop);
        Assert.Equal(5000, gotMax);
    }
}

internal sealed class WS28RecordingLogger<T> : ILogger<T>
{
    public List<(LogLevel Level, Exception? Exception, string Message)> Entries { get; } = new();

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        => Entries.Add((logLevel, exception, formatter(state, exception)));
}
