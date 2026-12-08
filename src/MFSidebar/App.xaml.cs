using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using MFSidebar.Core.Capture;
using MFSidebar.Core.Display;
using MFSidebar.Core.Native;
using MFSidebar.Core.Settings;
using MFSidebar.Windows;

namespace MFSidebar;

/// <summary>
/// MF-sidebar 全局注释工具入口。
/// 启动时只显示蓝色悬浮球；单击悬浮球或 Alt+Z 切换主讲屏注释覆盖层。
/// </summary>
public partial class App : Application
{
    private BallWindow? _ball;
    private OverlayWindow? _overlay;
    private PinService? _pinService;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        _overlay = new OverlayWindow();
        _overlay.ExitRequested += ToggleOverlay;
        _overlay.OcrCompleted += ShowOcrPanel;
        _overlay.RecorderConfigRequested += ConfigureRecorder;

        _ball = new BallWindow();
        _ball.ToggleRequested += ToggleOverlay;
        _ball.ExitRequested += () => Shutdown();
        _ball.RecorderConfigRequested += ConfigureRecorder;

        InitNative();

        _ball.Show();
    }

    private void InitNative()
    {
        if (_overlay == null) return;
        try
        {
            var hwnd = new WindowInteropHelper(_overlay).EnsureHandle();
            NativeBootstrap.Init(hwnd);

            var capture = new CaptureService();
            var ocr = new OcrService();
            _pinService = new PinService();
            var picker = new ColorPickerService();

            _overlay.Capture = capture;
            _overlay.Ocr = ocr;
            _overlay.ColorPicker = picker;
        }
        catch (Exception ex)
        {
            Log($"Native init failed: {ex.Message}");
            MessageBox.Show($"截图/OCR 原生模块初始化失败，标注功能仍可使用：\n{ex.Message}",
                "MF-sidebar", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ShowOcrPanel(OcrResult result, NativeBitmap? bitmap, int x, int y)
    {
        if (_pinService == null) return;
        var panel = new OcrPanel(result, bitmap, x, y, _pinService);
        int index = SettingsStore.GetInt("PresenterMonitorIndex") ?? MonitorRouter.PrimaryIndex();
        var bounds = MonitorRouter.GetBoundsPhysical(index);
        // 主讲屏覆盖层已按该显示器 DPI 定位；OCR 面板的 Left/Top 是 DIP，需把物理坐标换算回 DIP。
        double scale = DpiHelper.Scale(DpiHelper.GetDpi(new WindowInteropHelper(_overlay).EnsureHandle()));
        panel.Left = (bounds.Left + 40) * scale;
        panel.Top = (bounds.Top + 40) * scale;
        panel.Show();
        panel.Activate();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        NativeBootstrap.Shutdown();
        base.OnExit(e);
    }

    private static void Log(string msg)
    {
        try { System.IO.File.AppendAllText(@"C:\Users\Administrator\AppData\Local\Temp\opencode\mfs_log.txt", $"{DateTime.Now:HH:mm:ss.fff} {msg}\n"); } catch { }
    }

    private void ConfigureRecorder()
    {
        if (_overlay == null) return;
        var dlg = new OpenFileDialog
        {
            Title = "选择录屏程序（如 OBS）",
            Filter = "程序 (*.exe)|*.exe|所有文件 (*.*)|*.*"
        };
        if (dlg.ShowDialog() == true) _overlay.SetRecorderPath(dlg.FileName);
    }

    private void ToggleOverlay()
    {
        if (_overlay == null || _ball == null) return;
        Log($"ToggleOverlay called, overlay.IsVisible={_overlay.IsVisible}");

        if (_overlay.IsVisible)
        {
            _overlay.EnterPenetrateMode();
            _overlay.Hide();
        }
        else
        {
            _overlay.ApplyPresenterMonitor(); // 右键菜单切换主讲屏后，下次展开生效
            _overlay.Show();
            _overlay.EnterDrawMode();
            _ball.BringToFront();
        }
    }
}
