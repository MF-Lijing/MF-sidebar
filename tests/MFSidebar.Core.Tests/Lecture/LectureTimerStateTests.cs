using Xunit;
using MFSidebar.Core.Lecture;

namespace MFSidebar.Core.Tests;

public class LectureTimerStateTests
{
    [Fact]
    public void Defaults_are_45_minutes_and_not_running()
    {
        var t = new LectureTimerState();
        Assert.Equal(45, t.TotalMinutes);
        Assert.Equal(TimeSpan.FromMinutes(45), t.Total);
        Assert.False(t.Running);
        Assert.Equal(TimeSpan.Zero, t.Elapsed);
        Assert.Equal(TimeSpan.FromMinutes(45), t.Remaining);
        Assert.Equal(0, t.Progress);
    }

    [Fact]
    public void Tick_only_advances_while_running_and_clamps_to_total()
    {
        var t = new LectureTimerState { TotalMinutes = 1 };
        t.Tick(TimeSpan.FromSeconds(5)); // 未 Start：不动
        Assert.Equal(TimeSpan.Zero, t.Elapsed);

        t.Start();
        t.Tick(TimeSpan.FromSeconds(30));
        Assert.Equal(TimeSpan.FromSeconds(30), t.Elapsed);
        Assert.InRange(t.Progress, 0.49, 0.51);

        t.Tick(TimeSpan.FromMinutes(10)); // 超过总时长，夹到 Total
        Assert.Equal(TimeSpan.FromMinutes(1), t.Elapsed);
        Assert.Equal(1, t.Progress);
        Assert.Equal(TimeSpan.Zero, t.Remaining);
        Assert.True(t.Expired);
    }

    [Fact]
    public void Pause_freezes_and_Reset_clears()
    {
        var t = new LectureTimerState();
        t.Start();
        t.Tick(TimeSpan.FromSeconds(10));
        t.Pause();
        t.Tick(TimeSpan.FromSeconds(10)); // 暂停后不动
        Assert.Equal(TimeSpan.FromSeconds(10), t.Elapsed);
        Assert.False(t.Running);

        t.Reset();
        Assert.Equal(TimeSpan.Zero, t.Elapsed);
        Assert.False(t.Running);
        Assert.False(t.Expired);
    }

    [Fact]
    public void Warning_appears_near_end_but_not_when_expired()
    {
        var t = new LectureTimerState { TotalMinutes = 10 };
        t.WarningAt = TimeSpan.FromMinutes(5);
        t.Start();
        t.Tick(TimeSpan.FromMinutes(6)); // 剩 4 分钟
        Assert.True(t.IsWarning);
        Assert.False(t.Expired);

        t.Tick(TimeSpan.FromMinutes(10)); // 到点
        Assert.True(t.Expired);
        Assert.False(t.IsWarning);
    }

    [Fact]
    public void TotalMinutes_never_below_one_and_RemainingText_is_mmss()
    {
        var t = new LectureTimerState { TotalMinutes = 0 };
        Assert.Equal(TimeSpan.FromMinutes(1), t.Total);
        Assert.Equal("01:00", t.RemainingText());
        t.Start();
        t.Tick(TimeSpan.FromSeconds(5));
        Assert.Equal("00:55", t.RemainingText());
    }

    [Fact]
    public void Negative_or_zero_tick_is_ignored()
    {
        var t = new LectureTimerState();
        t.Start();
        t.Tick(TimeSpan.Zero);
        t.Tick(TimeSpan.FromSeconds(-3));
        Assert.Equal(TimeSpan.Zero, t.Elapsed);
    }
}
