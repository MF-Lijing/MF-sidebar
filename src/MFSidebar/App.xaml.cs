using System.Windows;
using Microsoft.Win32;
using MFSidebar.Windows;

namespace MFSidebar;

/// <summary>
/// MF-sidebar 全局注释工具入口。
/// 启动时只显示蓝色悬浮球；单击悬浮球显示/隐藏全屏注释覆盖层。
/// </summary>
public partial class App : Application
{
    private BallWindow? _ball;
    private OverlayWindow? _overlay;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        _overlay = new OverlayWindow();
        _overlay.ExitRequested += ToggleOverlay;

        _ball = new BallWindow();
        _ball.ToggleRequested += ToggleOverlay;
        _ball.ExitRequested += () => Shutdown();
        _ball.RecorderConfigRequested += ConfigureRecorder;

        _ball.Show();
    }

    private static void Log(string msg)
    {
        try { System.IO.File.AppendAllText(@"C:\Users\Administrator\AppData\Local\Temp\opencode\mfs_log.txt", $"{DateTime.Now:HH:mm:ss.fff} {msg}\n"); } catch { }
    }

    /// <summary>配置外部录屏程序路径（右键菜单触发），持久化到注册表。</summary>
    private void ConfigureRecorder()
    {
        if (_overlay == null) return;
        var dlg = new OpenFileDialog
        {
            Title = "选择录屏程序（如 OBS）",
            Filter = "程序 (*.exe)|*.exe|所有文件 (*.*)|*.*"
        };
        if (dlg.ShowDialog() == true)
        {
            _overlay.SetRecorderPath(dlg.FileName);
        }
    }

    /// <summary>切换注释覆盖层的显示/隐藏。</summary>
    private void ToggleOverlay()
    {
        if (_overlay == null || _ball == null) return;
        Log($"ToggleOverlay called, overlay.IsVisible={_overlay.IsVisible}, ball.Left={_ball.Left}, ball.Top={_ball.Top}");

        if (_overlay.IsVisible)
        {
            _overlay.EnterPenetrateMode();
            _overlay.Hide();
            Log("ToggleOverlay: hid overlay");
        }
        else
        {
            _overlay.Show();
            _overlay.EnterDrawMode();
            _ball.BringToFront(); // 确保悬浮球仍在最上层可再次点击收起
            Log("ToggleOverlay: showed overlay + drew mode, ball.Left=" + _ball.Left + " ball.Top=" + _ball.Top);
        }
    }
}