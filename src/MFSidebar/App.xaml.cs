using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using MFSidebar.Core.Capture;
using MFSidebar.Core.Display;
using MFSidebar.Core.Documents;
using MFSidebar.Core.Lecture;
using MFSidebar.Core.Llm;
using MFSidebar.Core.Native;
using MFSidebar.Core.Settings;
using MFSidebar.Documents;
using MFSidebar.Lecture;
using MFSidebar.Llm;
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
    private LlmController? _llmController;
    private LlmPanel? _llmPanel;
    private LectureController? _lectureController;
    private LecturePanel? _lecturePanel;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        _overlay = new OverlayWindow();
        _overlay.ExitRequested += ToggleOverlay;
        _overlay.OcrCompleted += ShowOcrPanel;
        _overlay.RecorderConfigRequested += ConfigureRecorder;

        _sessionController = new SessionController(_overlay);
        _llmController = new LlmController(_sessionController, _overlay);
        _lectureController = new LectureController(_sessionController, _llmController, _overlay);

        _ball = new BallWindow();
        _ball.ToggleRequested += ToggleOverlay;
        _ball.ExitRequested += () => Shutdown();
        _ball.RecorderConfigRequested += ConfigureRecorder;
        _ball.SessionStartFileRequested += StartSessionWithFile;
        _ball.SessionStartTempRequested += StartSessionTemp;
        _ball.SessionRegisterPageRequested += () => RegisterPageFromMenu(false);
        _ball.SessionForceNewPageRequested += () => RegisterPageFromMenu(true);
        _ball.SessionInfoRequested += () => ShowSessionPanel();
        _ball.SessionExportRequested += ExportSession;
        _ball.SessionResumeRequested += ResumeSession;
        _ball.SessionEndRequested += EndSession;
        _ball.LlmPanelRequested += () => ShowLlmPanel();
        _ball.LlmSemanticRequested += () =>
        {
            ShowLlmPanel();
            _llmPanel?.RunSemantic();
        };
        _ball.LlmClearRequested += () => ShowLlmPanel(_llmController?.ClearGenerated());
        _ball.LlmSettingsRequested += () =>
            ShowLlmPanel("请在上方填写 LLM 配置（服务地址 / 模型 / 密钥），点「保存配置」。密钥也可用环境变量 MF_LLM_API_KEY，绝不写回文件。");
        _ball.LecturePanelRequested += () => ShowLecturePanel();
        _ball.LectureStartRequested += () => _lectureController?.StartTimer();
        _ball.LecturePauseRequested += () => _lectureController?.PauseTimer();
        _ball.LectureResetRequested += () => _lectureController?.ResetTimer();
        _ball.LectureSpotlightRequested += on =>
        {
            _lectureController?.SetSpotlight(on);
            _lecturePanel?.SyncToggles();
        };
        _ball.LectureLaserRequested += on =>
        {
            _lectureController?.SetLaser(on);
            _lecturePanel?.SyncToggles();
        };
        _ball.LectureKeyPointsRequested += () =>
            ShowLecturePanel("点「生成讲解要点」即可基于本页标注/备注生成口述要点（需先在 AI 面板配置 LLM）。");
        _ball.LectureConfigDirRequested += () =>
            ShowLecturePanel("点「配置讲义目录…」选择存放 HTML/PPT/PDF 的文件夹；工具只列清单、交系统程序打开，不解析内容。");
        _ball.LectureProjectionRequested += on =>
        {
            _lectureController?.ForceProjection(on);
            _lecturePanel?.SyncToggles();
        };

        InitNative();

        RefreshRecentSessions();
        // 回填投影屏同步指示的持久化勾选状态（不触发 Click，仅同步显示）。
        _ball.SetProjectionChecked(_lectureController?.ProjectionOn ?? false);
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
        // 关闭独立指示窗口 + 停计时/光标轮询（不依赖覆盖层状态）
        try { _lectureController?.Shutdown(); } catch { }
        try { _sessionController?.Shutdown(); } catch { }
        NativeBootstrap.Shutdown();
        base.OnExit(e);
    }

    private static void Log(string msg)
    {
        // 便携：日志也写在 exe 同目录，不在 C 盘留下任何状态。
        try { System.IO.File.AppendAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "mfs_log.txt"), $"{DateTime.Now:HH:mm:ss.fff} {msg}\n"); } catch { }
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

    /// <summary>悬浮球菜单触发登记：必须给出可见反馈并刷新会话面板，避免「点了没反应」。</summary>
    private void RegisterPageFromMenu(bool forceNew)
    {
        if (_sessionController == null) return;
        string result = _sessionController.RegisterPage(forceNew);
        ShowSessionPanel(result);
        RefreshRecentSessions();
    }

    private void StartSession(string? path)
    {
        if (_sessionController == null) return;
        try
        {
            _sessionController.Start(path);

            // 本工具不解析 PDF：直接用系统默认阅读器打开它，让屏幕上真的出现文档内容。
            // 之后用户在自己的阅读器里翻页，工具只在上方盖透明标注层。
            if (!string.IsNullOrEmpty(path) && System.IO.File.Exists(path))
            {
                try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
                catch (Exception ex) { Log($"Open document failed: {ex.Message}"); }
            }

            if (!string.IsNullOrEmpty(_sessionController.StorageError))
                MessageBox.Show(
                    $"会话目录不可写，标注无法保存到 U 盘：\n{_sessionController.StorageError}\n\n" +
                    "请换用可写 U 盘，或设置 MF_SESSION_DIR 环境变量指向可写目录。",
                    "MF-sidebar 文档会话", MessageBoxButton.OK, MessageBoxImage.Warning);
            if (!string.IsNullOrEmpty(_sessionController.LoadWarning))
                MessageBox.Show(_sessionController.LoadWarning, "MF-sidebar 文档会话",
                    MessageBoxButton.OK, MessageBoxImage.Warning);

            ShowSessionPanel("会话已开始。在下方可直接编写本页备注；按 Alt+Z 或点悬浮球展开标注层后可用 T 工具书写。");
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
            ShowSessionPanel("已恢复会话。在下方可继续编写本页备注；按 Alt+Z / 点悬浮球展开标注层可继续标注。");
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

    private void ShowSessionPanel(string? message = null)
    {
        if (_sessionController == null) return;
        if (_sessionPanel is { IsVisible: true })
        {
            _sessionPanel.Refresh();
            if (message != null) _sessionPanel.SetStatus(message);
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
        if (message != null) panel.SetStatus(message);
        panel.Activate();
    }

    private void RefreshRecentSessions()
    {
        try { _ball?.SetRecentSessions(_sessionController?.Recent() ?? new List<SessionSummary>()); }
        catch { }
    }

    // ---------- AI 批注（Phase 3）----------

    /// <summary>AI 面板仿 ShowSessionPanel：同一主讲屏定位，已存在则复用并刷新状态。</summary>
    private void ShowLlmPanel(string? message = null)
    {
        if (_llmController == null) return;
        if (_llmPanel is { IsVisible: true })
        {
            _llmPanel.RefreshStatus();
            if (message != null) _llmPanel.SetStatus(message);
            _llmPanel.Activate();
            return;
        }
        var panel = new LlmPanel(_llmController);
        panel.Closed += (_, _) => _llmPanel = null;
        int index = SettingsStore.GetInt("PresenterMonitorIndex") ?? MonitorRouter.PrimaryIndex();
        var bounds = MonitorRouter.GetBoundsPhysical(index);
        double scale = DpiHelper.Scale(DpiHelper.GetDpi(new WindowInteropHelper(_overlay).EnsureHandle()));
        panel.Left = (bounds.Left + 60) * scale;
        panel.Top = (bounds.Top + 60) * scale;
        _llmPanel = panel;
        panel.Show();
        if (message != null) panel.SetStatus(message);
        panel.Activate();
    }

    // ---------- 讲课增强（Phase 4）----------

    /// <summary>讲课面板仿 ShowLlmPanel：同一主讲屏定位，已存在则复用并刷新。</summary>
    private void ShowLecturePanel(string? message = null)
    {
        if (_lectureController == null) return;
        if (_lecturePanel is { IsVisible: true })
        {
            _lecturePanel.Refresh(message);
            _lecturePanel.Activate();
            return;
        }
        var panel = new LecturePanel(_lectureController);
        panel.Closed += (_, _) => _lecturePanel = null;
        int index = SettingsStore.GetInt("PresenterMonitorIndex") ?? MonitorRouter.PrimaryIndex();
        var bounds = MonitorRouter.GetBoundsPhysical(index);
        double scale = DpiHelper.Scale(DpiHelper.GetDpi(new WindowInteropHelper(_overlay).EnsureHandle()));
        panel.Left = (bounds.Left + 80) * scale;
        panel.Top = (bounds.Top + 80) * scale;
        _lecturePanel = panel;
        panel.Show();
        if (message != null) panel.SetStatus(message);
        panel.Activate();
    }
}
