using HitPan.Watchdog.Stages;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace HitPan.Watchdog.Tests;

public class WS28B_PostRebootCheckTests
{
    [Fact]
    public void MarkFlag_ThenClearFlag_NoCrash()
    {
        var b = new WS28B_PostRebootCheck(NullLogger<WS28B_PostRebootCheck>.Instance);
        b.MarkPostRebootCheck();
        b.ClearFlag();
        Assert.False(b.ShouldRunPostRebootCheck());
    }

    [Fact]
    public void NoFlag_ShouldRun_ReturnsFalse()
    {
        var b = new WS28B_PostRebootCheck(NullLogger<WS28B_PostRebootCheck>.Instance);
        b.ClearFlag();
        Assert.False(b.ShouldRunPostRebootCheck());
    }

    // U7 (L5 DF-E-383 3, #15): judgment throws (flag file locked) -> one warning log + false.
    //   Uses a temp flag path (internal ctor) - the installed watchdog flag under ProgramData is not touched.
    [Fact]
    public void U7_ShouldRun_Throws_LogsWarning_ReturnsFalse()
    {
        var dir = Path.Combine(Path.GetTempPath(), "hitpan-l5-u7-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var flag = Path.Combine(dir, "post_reboot_check.flag");
        File.WriteAllText(flag, DateTime.UtcNow.ToString("O"));
        try
        {
            var log = new WS28RecordingLogger<WS28B_PostRebootCheck>();
            var b = new WS28B_PostRebootCheck(log, flag);
            bool result;
            using (new FileStream(flag, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                result = b.ShouldRunPostRebootCheck();
            }
            Assert.False(result);
            Assert.Single(log.Entries, e => e.Level == LogLevel.Warning && e.Exception is IOException);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    // U8 (C1): ShouldRecoverAtStart truth table + lookBack not called when flag true or outside window.
    [Theory]
    [InlineData(true, true, true, true, false)]
    [InlineData(true, false, false, true, false)]
    [InlineData(false, true, true, true, true)]
    [InlineData(false, true, false, false, true)]
    [InlineData(false, false, true, false, false)]
    public void U8_ShouldRecoverAtStart_Table(bool flag, bool inWindow, bool lookBackResult, bool expected, bool lookBackCalledExpected)
    {
        var called = false;
        var got = WS28B_PostRebootCheck.ShouldRecoverAtStart(flag, inWindow, () => { called = true; return lookBackResult; });
        Assert.Equal(expected, got);
        Assert.Equal(lookBackCalledExpected, called);
    }

    // U8 extra: properties added for Worker start line are consistent (boot time in the past, window = uptime < 30 min).
    [Fact]
    public void U8_BootTimeUtc_And_Window_Consistent()
    {
        var b = new WS28B_PostRebootCheck(NullLogger<WS28B_PostRebootCheck>.Instance, Path.Combine(Path.GetTempPath(), "hitpan-l5-none.flag"));
        var uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);
        Assert.True(b.BootTimeUtc <= DateTime.UtcNow);
        Assert.True(Math.Abs((DateTime.UtcNow - uptime - b.BootTimeUtc).TotalSeconds) < 5);
        Assert.Equal(uptime.TotalMinutes < 30, b.IsWithinPostBootWindow);
    }
}
