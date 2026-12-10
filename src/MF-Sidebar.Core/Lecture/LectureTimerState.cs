namespace MFSidebar.Core.Lecture;

/// <summary>
/// 讲课计时器状态（Core 纯状态，不持久化、不启真实线程）。
/// 由宿主 DispatcherTimer 每秒 Tick 推进；Elapsed 夹在 [0, Total]，保证进度与剩余不为负。
/// </summary>
public sealed class LectureTimerState
{
    /// <summary>总时长（分钟）；至少 1 分钟，避免除零。</summary>
    public int TotalMinutes { get; set; } = 45;

    public TimeSpan Total => TimeSpan.FromMinutes(Math.Max(1, TotalMinutes));

    public TimeSpan Elapsed { get; private set; } = TimeSpan.Zero;

    public bool Running { get; private set; }

    public TimeSpan Remaining => Total - Elapsed > TimeSpan.Zero ? Total - Elapsed : TimeSpan.Zero;

    /// <summary>0..1 夹取进度。</summary>
    public double Progress
    {
        get
        {
            double t = Total.TotalSeconds;
            if (t <= 0) return 0;
            double p = Elapsed.TotalSeconds / t;
            return p < 0 ? 0 : (p > 1 ? 1 : p);
        }
    }

    /// <summary>剩余时间进入该阈值后进入警示（还剩不到 5 分钟）。</summary>
    public TimeSpan WarningAt { get; set; } = TimeSpan.FromMinutes(5);

    public bool IsWarning => !Expired && Remaining <= WarningAt;

    public bool Expired => Remaining <= TimeSpan.Zero;

    public void Start() => Running = true;

    public void Pause() => Running = false;

    public void Reset()
    {
        Elapsed = TimeSpan.Zero;
        Running = false;
    }

    /// <summary>推进计时；仅在 Running 且 delta>0 时累加，并夹到 Total。</summary>
    public void Tick(TimeSpan delta)
    {
        if (!Running || delta <= TimeSpan.Zero) return;
        var next = Elapsed + delta;
        Elapsed = next >= Total ? Total : next;
    }

    /// <summary>剩余时间的可读文本（mm:ss）。</summary>
    public string RemainingText()
    {
        var r = Remaining;
        return $"{(int)r.TotalMinutes:00}:{r.Seconds:00}";
    }
}
