using System;
using System.Collections.Generic;
using System.Windows.Threading;
using MFSidebar.Core.Display;
using MFSidebar.Core.Lecture;
using MFSidebar.Core.Settings;
using MFSidebar.Native;
using MFSidebar.Windows;

namespace MFSidebar.Lecture;

/// <summary>
/// 聚光灯 / 激光笔的独立指示层编排：
/// - 用 Win32.GetCursorPos 轮询全局光标物理坐标（DispatcherTimer ~30ms），
///   不依赖覆盖层的 Show/Hide、穿透态或绘图模式，浏览器交互完全不受影响。
/// - 开关打开即自动 Show 一个永远点击穿透的置顶窗口（选项 1：本屏立即可见）。
/// - projection 打开时，为除主讲屏外的每块屏各建一个窗口（选项 2：投影屏同步指示）。
/// - 光标位置按「所在显示器的相对比例」镜像到每一块被覆盖的屏幕。
/// </summary>
public sealed class LectureIndicatorService
{
    private sealed record Surface((int Left, int Top, int Width, int Height) Bounds, double Dip, IndicatorWindow Window);

    private readonly Func<double> _dipProvider;
    private readonly DispatcherTimer _cursor;
    private readonly List<Surface> _surfaces = new();

    private bool _spotlight;
    private bool _laser;
    private bool _projection;
    private double _radius = 160;
    private double _dim = 0.55;
    private double _laserSize = 6;

    public LectureIndicatorService(Func<double> dipProvider)
    {
        _dipProvider = dipProvider ?? (() => 1.0);
        _cursor = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        _cursor.Tick += Tick;
    }

    public bool SpotlightOn => _spotlight;
    public bool LaserOn => _laser;
    public bool ProjectionOn => _projection;
    public bool Active => _spotlight || _laser;

    /// <summary>把当前配置（半径/暗度/红点大小/投影开关）应用到已有窗口。</summary>
    public void ApplyConfig(LectureConfig cfg)
    {
        _radius = cfg.SpotlightRadius > 0 ? cfg.SpotlightRadius : 160;
        _dim = Math.Max(0, Math.Min(1, cfg.DimOpacity));
        _laserSize = cfg.LaserPointSize > 0 ? cfg.LaserPointSize : 6;
        _projection = cfg.ProjectionEnabled;

        foreach (var s in _surfaces)
            s.Window.Apply(s.Bounds, s.Dip, _spotlight, _laser, _radius, _dim, _laserSize);
    }

    public void SetSpotlight(bool on)
    {
        _spotlight = on;
        EnsureWindows();
    }

    public void SetLaser(bool on)
    {
        _laser = on;
        EnsureWindows();
    }

    /// <summary>选项 2：投影屏同步指示开关（运行时切换，立即重建窗口集合）。</summary>
    public void ForceProjection(bool on)
    {
        _projection = on;
        EnsureWindows();
    }

    /// <summary>返回中文状态供面板显示。</summary>
    public string Status()
    {
        if (!Active) return "指示层：关闭（勾选聚光灯或激光笔即自动开启，无需展开标注层）";
        return _projection
            ? $"指示层：已开启，覆盖 {_surfaces.Count} 块屏（含投影屏），跟随鼠标"
            : "指示层：已开启，覆盖主讲屏，跟随鼠标";
    }

    /// <summary>关机：停轮询并关闭所有指示窗口。</summary>
    public void Shutdown()
    {
        _cursor.Stop();
        CloseAll();
    }

    private void EnsureWindows()
    {
        CloseAll();
        if (!Active)
        {
            _cursor.Stop();
            return;
        }

        double dip;
        try { dip = _dipProvider(); }
        catch { dip = 1.0; }
        if (dip <= 0) dip = 1.0;

        foreach (var bounds in TargetMonitors())
        {
            var w = new IndicatorWindow();
            w.Apply(bounds, dip, _spotlight, _laser, _radius, _dim, _laserSize);
            w.Show(); // Show 触发 OnSourceInitialized → 永远点击穿透
            _surfaces.Add(new Surface(bounds, dip, w));
        }
        _cursor.Start();
    }

    private void CloseAll()
    {
        foreach (var s in _surfaces)
        {
            try { s.Window.Close(); } catch { /* 关闭失败不阻断 */ }
        }
        _surfaces.Clear();
    }

    /// <summary>需要覆盖的显示器物理边界列表：始终含主讲屏；projection 时含其余屏。</summary>
    private IEnumerable<(int Left, int Top, int Width, int Height)> TargetMonitors()
    {
        int presenter = SettingsStore.GetInt("PresenterMonitorIndex") ?? MonitorRouter.PrimaryIndex();
        var list = new List<(int Left, int Top, int Width, int Height)>
        {
            MonitorRouter.GetBoundsPhysical(presenter)
        };
        if (_projection)
        {
            foreach (var m in MonitorRouter.Enumerate())
            {
                if (m.Index == presenter) continue;
                list.Add(MonitorRouter.GetBoundsPhysical(m.Index));
            }
        }
        return list;
    }

    private void Tick(object? sender, EventArgs e)
    {
        if (_surfaces.Count == 0) return;
        if (!Win32.GetCursorPos(out var pt)) return;

        // 以「光标所在的那块屏」为源，取相对比例；光标不在任何被覆盖屏上时退回第一块（主讲屏）。
        var src = _surfaces[0].Bounds;
        foreach (var s in _surfaces)
        {
            if (LectureIndicatorMap.IsInside(pt.X, pt.Y, s.Bounds)) { src = s.Bounds; break; }
        }
        var (fx, fy) = LectureIndicatorMap.Fraction(pt.X, pt.Y, src);

        foreach (var s in _surfaces)
        {
            var (x, y) = LectureIndicatorMap.FromFraction(fx, fy, s.Bounds, s.Dip);
            s.Window.SetCenter(x, y);
        }
    }
}
