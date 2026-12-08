using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using MFSidebar.Core.Capture;
using MFSidebar.Core.Display;
using MFSidebar.Core.Documents;
using MFSidebar.Core.Native;
using MFSidebar.Core.Settings;
using MFSidebar.Documents;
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
    private SessionController? _sessionController;
    private SessionPanel? _sessionPanel;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        _overlay = new OverlayWindow();
        _overlay.ExitRequested += ToggleOverlay;
        _overlay.OcrCompleted += ShowOcrPanel;
        _overlay.RecorderConfigRequested += ConfigureRecorder;

        _sessionController = new SessionController(_overlay);

        _ball = new BallWindow();
        _ball.ToggleRequested += ToggleOverlay;
        _ball.ExitRequested += () => Shutdown();
        _ball.RecorderConfigRequested += ConfigureRecorder;
        _ball.SessionStartFileRequested += StartSessionWithFile;
        _ball.SessionStartTempRequested += StartSessionTemp;
        _ball.SessionRegisterPageRequested += () => _sessionController.RegisterPage(false);
        _ball.SessionForceNewPageRequested += () => _sessionController.RegisterPage(true);
        _ball.SessionInfoRequested += ShowSessionPanel;
        _ball.SessionExportRequested += ExportSession;
        _ball.SessionResumeRequested += ResumeSession;
        _ball.SessionEndRequested += EndSession;

        InitNative();

        RefreshRecentSessions();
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
        try { _sessionController?.Shutdown(); } catch { }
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

    // ---------- 文档会话（Phase 2）----------

    private void StartSessionWithFile()
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择要批注的文档（仅用于计算会话 ID，不会修改原件）",
            Filter = "文档与图片|*.pdf;*.doc;*.docx;*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff|所有文件 (*.*)|*.*"
        };
        if (dlg.ShowDialog() == true) StartSession(dlg.FileName);
    }

    private void StartSessionTemp() => StartSession(null);

    private void StartSession(string? path)
    {
        if (_sessionController == null) return;
        try
        {
            _sessionController.Start(path);
            if (!string.IsNullOrEmpty(_sessionController.LoadWarning))
                MessageBox.Show(_sessionController.LoadWarning, "MF-sidebar 文档会话",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            ShowSessionPanel();
            RefreshRecentSessions();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"开始文档会话失败：{ex.Message}", "MF-sidebar 文档会话",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ResumeSession(string docId)
    {
        if (_sessionController == null) return;
        try
        {
            _sessionController.Resume(docId);
            if (!string.IsNullOrEmpty(_sessionController.LoadWarning))
                MessageBox.Show(_sessionController.LoadWarning, "MF-sidebar 文档会话",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            ShowSessionPanel();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"恢复会话失败：{ex.Message}", "MF-sidebar 文档会话",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void EndSession()
    {
        try
        {
            _sessionController?.End();
            _sessionPanel?.Refresh();
            RefreshRecentSessions();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"结束会话失败：{ex.Message}", "MF-sidebar 文档会话",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ExportSession()
    {
        if (_sessionController == null || !_sessionController.Active)
        {
            MessageBox.Show("请先开始文档会话（右键悬浮球 → 文档会话 → 开始文档会话…）。",
                "MF-sidebar 文档会话", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        // 用 SaveFileDialog 让用户定位目标文件夹：工具按文档名自行生成清单文件名，
        // 这里只取所选路径的目录部分，避免引入未经本工程验证的文件夹选择 API。
        var dlg = new SaveFileDialog
        {
            Title = "在目标文件夹里点“保存”即可（文件名仅用于定位文件夹，工具会按文档名生成清单）",
            Filter = "Markdown 清单 (*.md)|*.md",
            FileName = "批注副本.md"
        };
        if (dlg.ShowDialog() != true) return;
        string? dir = System.IO.Path.GetDirectoryName(dlg.FileName);
        if (string.IsNullOrEmpty(dir)) return;
        try
        {
            var files = _sessionController.Export(dir);
            MessageBox.Show(
                $"已导出 {files.Count} 个文件到：\n{dir}\n\n{string.Join("\n", files)}",
                "MF-sidebar 导出批注副本", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导出失败：{ex.Message}", "MF-sidebar 导出批注副本",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ShowSessionPanel()
    {
        if (_sessionController == null) return;
        if (_sessionPanel is { IsVisible: true })
        {
            _sessionPanel.Refresh();
            _sessionPanel.Activate();
            return;
        }
        var panel = new SessionPanel(_sessionController);
        panel.ExportRequested += ExportSession;
        panel.Closed += (_, _) => _sessionPanel = null;
        int index = SettingsStore.GetInt("PresenterMonitorIndex") ?? MonitorRouter.PrimaryIndex();
        var bounds = MonitorRouter.GetBoundsPhysical(index);
        double scale = DpiHelper.Scale(DpiHelper.GetDpi(new WindowInteropHelper(_overlay).EnsureHandle()));
        panel.Left = (bounds.Left + 40) * scale;
        panel.Top = (bounds.Top + 40) * scale;
        _sessionPanel = panel;
        panel.Show();
        panel.Activate();
    }

    private void RefreshRecentSessions()
    {
        try { _ball?.SetRecentSessions(_sessionController?.Recent() ?? new List<SessionSummary>()); }
        catch { }
    }
}
