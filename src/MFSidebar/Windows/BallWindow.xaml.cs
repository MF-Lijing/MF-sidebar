using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using MFSidebar.Core.Display;
using MFSidebar.Core.Documents;
using MFSidebar.Core.Input;
using MFSidebar.Core.Settings;
using MFSidebar.Native;

namespace MFSidebar.Windows;

/// <summary>
/// 蓝色悬浮球：置顶小圆钮，单击切换注释覆盖层，按住可拖动，右键菜单退出。
/// 同时承担全局热键 Alt+Z 的宿主窗口。
/// </summary>
public partial class BallWindow : Window
{
    /// <summary>单击悬浮球时触发（由 App 决定显示/隐藏覆盖层）。</summary>
    public event Action? ToggleRequested;

    /// <summary>请求退出整个应用。</summary>
    public event Action? ExitRequested;

    /// <summary>请求配置外部录屏程序路径（右键菜单项触发）。</summary>
    public event Action? RecorderConfigRequested;

    // ---------- 文档会话（Phase 2）事件：具体逻辑由 App + SessionController 承担 ----------
    public event Action? SessionStartFileRequested;
    public event Action? SessionStartTempRequested;
    public event Action? SessionRegisterPageRequested;
    public event Action? SessionForceNewPageRequested;
    public event Action? SessionInfoRequested;
    public event Action? SessionExportRequested;
    public event Action<string>? SessionResumeRequested;
    public event Action? SessionEndRequested;

    // ---------- AI 批注（Phase 3）事件 ----------
    public event Action? LlmPanelRequested;
    public event Action? LlmSemanticRequested;
    public event Action? LlmClearRequested;
    public event Action? LlmSettingsRequested;

    // ---------- 讲课增强（Phase 4）事件：bool 参数携带聚光灯/激光笔开关态 ----------
    public event Action? LecturePanelRequested;
    public event Action? LectureStartRequested;
    public event Action? LecturePauseRequested;
    public event Action? LectureResetRequested;
    public event Action<bool>? LectureSpotlightRequested;
    public event Action<bool>? LectureLaserRequested;
    public event Action? LectureKeyPointsRequested;
    public event Action? LectureConfigDirRequested;
    /// <summary>请求把聚光灯/激光笔同步指示到投影屏（第二屏）。</summary>
    public event Action<bool>? LectureProjectionRequested;

    private const int HOTKEY_ID = 1;
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "MF-Sidebar";

    private Point _downPos;
    private Point _downScreen;
    private double _downLeft;
    private double _downTop;
    private bool _mouseDown;
    private bool _isDragging;
    private HwndSource? _source;
    private IntPtr _handle;
    private HotkeyService? _hotkeys;

    public BallWindow()
    {
        InitializeComponent();

        // 初始位置：工作区右下角（任务栏上方）。
        Left = SystemParameters.WorkArea.Right - Width - 20;
        Top = SystemParameters.WorkArea.Bottom - Height - 20;

        // 加载时同步右键菜单"开机自启"勾选状态。
        Loaded += (_, _) => AutoStartMenuItem.IsChecked = IsAutoStartEnabled();
    }

    /// <summary>注册全局热键 Alt+Z（WM_HOTKEY 消息走 WndProc）。</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        _source = HwndSource.FromHwnd(_handle);
        _source?.AddHook(WndProc);

        _hotkeys = new HotkeyService(_handle, HOTKEY_ID);
        bool ok = _hotkeys.RegisterAltZ();
        Log($"Hotkey Alt+Z registered: {ok} (handle={_handle})");
        if (!ok) MessageBox.Show(this, "Alt+Z 已被其他程序占用。标注层仍可点击悬浮球展开。", "MF-sidebar",
            MessageBoxButton.OK, MessageBoxImage.Warning);

        BuildPresenterMenu();
    }

    protected override void OnClosed(EventArgs e)
    {
        _hotkeys?.Dispose();
        _hotkeys = null;
        _source?.RemoveHook(WndProc);
        base.OnClosed(e);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32.WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID)
        {
            Log("Hotkey Alt+Z pressed");
            ToggleRequested?.Invoke();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private static bool IsAutoStartEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(RunValueName) != null;
    }

    private void AutoStartMenuItem_Checked(object sender, RoutedEventArgs e)
    {
        var exe = Process.GetCurrentProcess().MainModule?.FileName ?? "";
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        key.SetValue(RunValueName, exe);
        Log($"AutoStart enabled: {exe}");
    }

    private void AutoStartMenuItem_Unchecked(object sender, RoutedEventArgs e)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, true);
        key?.DeleteValue(RunValueName, false);
        Log("AutoStart disabled");
    }

    private static void Log(string msg)
    {
        try { System.IO.File.AppendAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "mfs_log.txt"), $"{DateTime.Now:HH:mm:ss.fff} {msg}\n"); } catch { }
    }

    private void Ball_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _downPos = e.GetPosition(this);
        _downScreen = PointToScreen(_downPos);
        _downLeft = Left;
        _downTop = Top;
        _mouseDown = true;
        _isDragging = false;
        Ball.CaptureMouse();
        Log($"Ball DOWN at {_downPos}");
    }

    private void Ball_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_mouseDown) return;

        var pos = e.GetPosition(this);
        if (!_isDragging)
        {
            // 移动超过阈值才视为拖动，区分"点击"与"拖动"。
            if (Math.Abs(pos.X - _downPos.X) < 4 && Math.Abs(pos.Y - _downPos.Y) < 4)
                return;
            _isDragging = true;
        }

        // 快照差值法：基于按下时的窗口位置 + 鼠标位移，避免 PointToScreen 换算的累积误差。
        var cur = PointToScreen(pos);
        Left = _downLeft + (cur.X - _downScreen.X);
        Top = _downTop + (cur.Y - _downScreen.Y);
        Log($"Ball DRAG to Left={Left} Top={Top}");
    }

    private void Ball_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        Ball.ReleaseMouseCapture();
        if (!_mouseDown) return;
        _mouseDown = false;

        Log($"Ball UP, isDragging={_isDragging}");
        if (!_isDragging)
            ToggleRequested?.Invoke();
        _isDragging = false;
    }

    /// <summary>覆盖层显示后调用，确保悬浮球仍位于最上层可点击。</summary>
    public void BringToFront()
    {
        Win32.BringToTop(new System.Windows.Interop.WindowInteropHelper(this).Handle);
    }

    private void ToggleMenuItem_Click(object sender, RoutedEventArgs e)
        => ToggleRequested?.Invoke();

    private void ExitMenuItem_Click(object sender, RoutedEventArgs e)
        => ExitRequested?.Invoke();

    private void RecorderConfigMenuItem_Click(object sender, RoutedEventArgs e)
        => RecorderConfigRequested?.Invoke();

    private void SessionStartFile_Click(object sender, RoutedEventArgs e)
        => SessionStartFileRequested?.Invoke();

    private void SessionStartTemp_Click(object sender, RoutedEventArgs e)
        => SessionStartTempRequested?.Invoke();

    private void SessionRegisterPage_Click(object sender, RoutedEventArgs e)
        => SessionRegisterPageRequested?.Invoke();

    private void SessionForceNewPage_Click(object sender, RoutedEventArgs e)
        => SessionForceNewPageRequested?.Invoke();

    private void SessionInfo_Click(object sender, RoutedEventArgs e)
        => SessionInfoRequested?.Invoke();

    private void SessionExport_Click(object sender, RoutedEventArgs e)
        => SessionExportRequested?.Invoke();

    private void SessionEnd_Click(object sender, RoutedEventArgs e)
        => SessionEndRequested?.Invoke();

    private void LlmPanel_Click(object sender, RoutedEventArgs e)
        => LlmPanelRequested?.Invoke();

    private void LlmSemantic_Click(object sender, RoutedEventArgs e)
        => LlmSemanticRequested?.Invoke();

    private void LlmClear_Click(object sender, RoutedEventArgs e)
        => LlmClearRequested?.Invoke();

    private void LlmSettings_Click(object sender, RoutedEventArgs e)
        => LlmSettingsRequested?.Invoke();

    // ---------- 讲课增强（Phase 4）菜单处理器 ----------
    private void LecturePanel_Click(object sender, RoutedEventArgs e)
        => LecturePanelRequested?.Invoke();

    private void LectureStart_Click(object sender, RoutedEventArgs e)
        => LectureStartRequested?.Invoke();

    private void LecturePause_Click(object sender, RoutedEventArgs e)
        => LecturePauseRequested?.Invoke();

    private void LectureReset_Click(object sender, RoutedEventArgs e)
        => LectureResetRequested?.Invoke();

    private void LectureSpotlight_Click(object sender, RoutedEventArgs e)
        => LectureSpotlightRequested?.Invoke(LectureSpotlightItem.IsChecked);

    private void LectureLaser_Click(object sender, RoutedEventArgs e)
        => LectureLaserRequested?.Invoke(LectureLaserItem.IsChecked);

    private void LectureKeyPoints_Click(object sender, RoutedEventArgs e)
        => LectureKeyPointsRequested?.Invoke();

    private void LectureConfigDir_Click(object sender, RoutedEventArgs e)
        => LectureConfigDirRequested?.Invoke();

    private void LectureProjection_Click(object sender, RoutedEventArgs e)
        => LectureProjectionRequested?.Invoke(LectureProjectionItem.IsChecked);

    /// <summary>把投影屏同步指示的持久化状态回填到菜单勾选（App.OnStartup 调用）。</summary>
    public void SetProjectionChecked(bool on) => LectureProjectionItem.IsChecked = on;

    /// <summary>用最近会话列表填充「最近会话」子菜单（App 在开始/结束/切页后调用）。</summary>
    public void SetRecentSessions(IReadOnlyList<SessionSummary> items)
    {
        RecentSessionsMenu.Items.Clear();
        if (items.Count == 0)
        {
            RecentSessionsMenu.Items.Add(new MenuItem
            {
                Header = "（暂无会话）",
                IsEnabled = false,
                Foreground = Brushes.Gray
            });
            return;
        }
        foreach (var s in items)
        {
            string docId = s.DocId;
            var item = new MenuItem { Header = s.Label, ToolTip = docId };
            item.Click += (_, _) => SessionResumeRequested?.Invoke(docId);
            RecentSessionsMenu.Items.Add(item);
        }
    }

    private void BuildPresenterMenu()
    {
        var monitors = MonitorRouter.Enumerate();
        int current = SettingsStore.GetInt("PresenterMonitorIndex") ?? MonitorRouter.PrimaryIndex();
        PresenterMenu.Items.Clear();
        for (int i = 0; i < monitors.Count; i++)
        {
            int index = i;
            var item = new MenuItem
            {
                Header = $"{i}: {monitors[i].DeviceName}  ({monitors[i].Left},{monitors[i].Top}) {(monitors[i].IsPrimary ? "主屏" : "")}",
                IsCheckable = true,
                IsChecked = i == current
            };
            item.Click += (_, _) =>
            {
                SettingsStore.SetInt("PresenterMonitorIndex", index);
                foreach (var sibling in PresenterMenu.Items.OfType<MenuItem>())
                    sibling.IsChecked = ReferenceEquals(sibling, item);
                MessageBox.Show(this, "主讲显示器已切换。下次展开标注层时生效。", "MF-sidebar");
            };
            PresenterMenu.Items.Add(item);
        }

        if (monitors.Count <= 1)
        {
            PresenterMenu.Items.Add(new MenuItem
            {
                Header = "仅检测到一块屏幕：标注层将同屏显示（投影内容会同步显示标注）",
                IsEnabled = false,
                Foreground = Brushes.Gray
            });
        }
    }
}
