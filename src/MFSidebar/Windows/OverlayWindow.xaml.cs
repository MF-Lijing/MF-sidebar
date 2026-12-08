using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using MFSidebar.Core.Capture;
using MFSidebar.Core.Display;
using MFSidebar.Core.Native;
using MFSidebar.Core.Settings;
using MFSidebar.Drawing;
using MFSidebar.Native;

namespace MFSidebar.Windows;

/// <summary>
/// 全屏透明注释覆盖层。
/// 两种模式：
///  - 绘图模式：拦截鼠标，显示右侧工具栏，可绘制/擦除；
///  - 穿透模式：WS_EX_TRANSPARENT，鼠标事件穿过到下层应用，工具栏隐藏。
/// </summary>
public partial class OverlayWindow : Window
{
    /// <summary>用户点击"收起"时触发。</summary>
    public event Action? ExitRequested;

    private IntPtr _handle;
    private bool _inDrawMode;
    private Point _textPos; // 文字工具点击位置（画布坐标）

    public CaptureService? Capture { get; set; }
    public OcrService? Ocr { get; set; }
    public ColorPickerService? ColorPicker { get; set; }

    public event Action<OcrResult, NativeBitmap?, int, int>? OcrCompleted;

    private NativeBitmap? _lastBitmap;
    private int _presenterIndex;
    private (int Left, int Top, int Width, int Height) _presenterBounds;
    private double _physicalToDip = 1.0; // 物理像素 → DIP
    private double _dipToPhysical = 1.0; // DIP → 物理像素

    public OverlayWindow()
    {
        InitializeComponent();

        SizeSlider.ValueChanged += (_, _) =>
        {
            if (AnnoCanvas != null)
                AnnoCanvas.StrokeSize = SizeSlider.Value;
        };

        // 文字工具点击屏幕 → 显示输入框
        AnnoCanvas.TextPointRequested += pos =>
        {
            _textPos = pos;
            TextInputBox.Text = "";
            TextInputBox.Visibility = Visibility.Visible;
            // Grid 内用 Margin 定位（Left=LeftMargin, Top=TopMargin）
            TextInputBox.Margin = new Thickness(pos.X, pos.Y, 0, 0);
            TextInputBox.Focus();
            Log($"TextInput shown at {pos}");
        };

        // Ctrl+Z 撤销（窗口有键盘焦点时生效；按钮撤销兜底）
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                AnnoCanvas.Undo();
                e.Handled = true;
            }
        };

        AnnoCanvas.RegionRequested += rect => RunOcr(rect);
        AnnoCanvas.ColorPointRequested += pos => RunPickColor(pos);

        SetTool(AnnoTool.Pen);
        AnnoCanvas.StrokeColor = Color.FromRgb(0xEF, 0x44, 0x44); // 默认红色
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;

        ApplyPresenterMonitor();
        Win32.SetClickThrough(_handle, true);
        Toolbar.Visibility = Visibility.Collapsed;
    }

    /// <summary>按当前主讲显示器重新定位覆盖层，并刷新 DIP↔物理坐标换算缓存。</summary>
    public void ApplyPresenterMonitor()
    {
        _presenterIndex = SettingsStore.GetInt("PresenterMonitorIndex") ?? MonitorRouter.PrimaryIndex();
        _presenterBounds = MonitorRouter.GetBoundsPhysical(_presenterIndex);
        _physicalToDip = DpiHelper.Scale(DpiHelper.GetDpi(_handle));
        _dipToPhysical = 1.0 / _physicalToDip;

        Left = _presenterBounds.Left * _physicalToDip;
        Top = _presenterBounds.Top * _physicalToDip;
        Width = _presenterBounds.Width * _physicalToDip;
        Height = _presenterBounds.Height * _physicalToDip;
        Log($"ApplyPresenterMonitor presenter={_presenterIndex} L={Left:F0} T={Top:F0} W={Width:F0} H={Height:F0} handle={_handle:X}");
    }

    /// <summary>画布 DIP 坐标 → 主讲显示器物理屏幕坐标（含显示器原点偏移）。</summary>
    private (int X, int Y) ToPhysical(Point dip)
    {
        return (
            (int)Math.Round(_presenterBounds.Left + dip.X * _dipToPhysical),
            (int)Math.Round(_presenterBounds.Top + dip.Y * _dipToPhysical));
    }

    private void Window_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        Log($"WINDOW MouseDown at {e.GetPosition(this)}");
    }

    private void Window_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        Log($"WINDOW MouseMove at {e.GetPosition(this)}");
    }

    public IntPtr Handle => _handle;

    private static readonly string DiagLog = @"C:\Users\Administrator\AppData\Local\Temp\opencode\mfs_log.txt";

    private static void Log(string msg)
    {
        try { System.IO.File.AppendAllText(DiagLog, $"{DateTime.Now:HH:mm:ss.fff} {msg}\n"); } catch { }
    }

    /// <summary>进入绘图模式：拦截鼠标、显示工具栏。</summary>
    public void EnterDrawMode()
    {
        if (_inDrawMode) return;
        _inDrawMode = true;
        Win32.SetClickThrough(_handle, false);
        Toolbar.Visibility = Visibility.Visible;
        AnnoCanvas.Annotations.Clear();
        AnnoCanvas.InvalidateVisual();
        Log($"EnterDrawMode handle={_handle:X} exstyle_after={Win32.GetWindowLong(_handle, Win32.GWL_EXSTYLE):X}");

        // 诊断：工具栏实际渲染尺寸与屏幕位置（定位底部按钮真实坐标）
        try
        {
            Toolbar.UpdateLayout();
            var origin = Toolbar.PointToScreen(new Point(0, 0));
            Log($"Toolbar RenderSize={Toolbar.ActualWidth:F0}x{Toolbar.ActualHeight:F0} " +
                $"screen=({origin.X:F0},{origin.Y:F0})");
            // 各操作按钮相对工具栏左上角的位置
            foreach (var (name, btn) in new (string, Button)[]
                     { ("Undo", BtnUndo), ("Clear", BtnClear), ("Export", BtnExport),
                       ("Penetrate", BtnPenetrate), ("Exit", BtnExit) })
            {
                var rel = btn.TranslatePoint(new Point(0, 0), Toolbar);
                var screen = btn.PointToScreen(new Point(0, 0));
                Log($"  BTN {name} rel=({rel.X:F0},{rel.Y:F0}) screen=({screen.X:F0},{screen.Y:F0}) size={btn.ActualWidth:F0}x{btn.ActualHeight:F0}");
            }
        }
        catch (Exception ex) { Log($"Toolbar diag failed: {ex.Message}"); }
    }

    /// <summary>进入穿透模式：鼠标穿过、隐藏工具栏。</summary>
    public void EnterPenetrateMode()
    {
        _inDrawMode = false;
        SetTool(AnnoTool.Pen);
        Toolbar.Visibility = Visibility.Collapsed;
        Win32.SetClickThrough(_handle, true);
        Log($"EnterPenetrateMode handle={_handle:X}");
    }

    public bool InDrawMode => _inDrawMode;

    // ---------- 工具栏事件 ----------

    private void BtnPen_Click(object sender, RoutedEventArgs e)
        => SetTool(AnnoTool.Pen);

    private void BtnArrow_Click(object sender, RoutedEventArgs e)
        => SetTool(AnnoTool.Arrow);

    private void BtnLine_Click(object sender, RoutedEventArgs e)
        => SetTool(AnnoTool.Line);

    private void BtnCheck_Click(object sender, RoutedEventArgs e)
        => SetTool(AnnoTool.Check);

    private void BtnCross_Click(object sender, RoutedEventArgs e)
        => SetTool(AnnoTool.Cross);

    private void BtnWave_Click(object sender, RoutedEventArgs e)
        => SetTool(AnnoTool.Wave);

    private void BtnRect_Click(object sender, RoutedEventArgs e)
        => SetTool(AnnoTool.Rect);

    private void BtnCircle_Click(object sender, RoutedEventArgs e)
        => SetTool(AnnoTool.Circle);

    private void BtnEraser_Click(object sender, RoutedEventArgs e)
        => SetTool(AnnoTool.Eraser);

    private void BtnText_Click(object sender, RoutedEventArgs e)
        => SetTool(AnnoTool.Text);

    private void BtnOcr_Click(object sender, RoutedEventArgs e) => SetTool(AnnoTool.OcrRegion);

    private void BtnPick_Click(object sender, RoutedEventArgs e) => SetTool(AnnoTool.PickColor);

    private void RunOcr(Rect dipRect)
    {
        SetTool(AnnoTool.Pen);
        if (Capture == null || Ocr == null) return;

        try
        {
            var (left, top) = ToPhysical(dipRect.TopLeft);
            var (right, bottom) = ToPhysical(dipRect.BottomRight);
            var screen = new SnpRect(left, top, right, bottom);

            _lastBitmap?.Dispose();
            _lastBitmap = Capture.Capture(screen);
            var result = Ocr.Recognize(_lastBitmap);
            Log($"OCR done: {result.Lines.Count} lines, {result.Text.Length} chars");
            var (pinX, pinY) = ToPhysical(new Point(dipRect.Right, dipRect.Top));
            OcrCompleted?.Invoke(result, _lastBitmap, pinX, pinY);
        }
        catch (Exception ex)
        {
            Log($"OCR failed: {ex.Message}");
            MessageBox.Show(this, ex.Message, "MF-sidebar OCR", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void RunPickColor(Point dipPoint)
    {
        SetTool(AnnoTool.Pen);
        if (ColorPicker == null) return;
        try
        {
            var (x, y) = ToPhysical(dipPoint);
            int color = ColorPicker.Pick(x, y);
            int r = color & 0xFF, g = (color >> 8) & 0xFF, b = (color >> 16) & 0xFF;
            AnnoCanvas.StrokeColor = Color.FromRgb((byte)r, (byte)g, (byte)b);
            MessageBox.Show(this, $"#{r:X2}{g:X2}{b:X2}\n已设为当前画笔颜色", "MF-sidebar 取色");
        }
        catch (Exception ex)
        {
            Log($"Pick color failed: {ex.Message}");
            MessageBox.Show(this, ex.Message, "MF-sidebar 取色", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ---------- 文字输入 ----------

    private void CommitText()
    {
        var txt = TextInputBox.Text;
        TextInputBox.Visibility = Visibility.Collapsed;
        TextInputBox.Clear();
        if (!string.IsNullOrWhiteSpace(txt))
        {
            AnnoCanvas.Annotations.Add(new TextAnnotation
            {
                Pos = _textPos,
                Text = txt,
                Color = AnnoCanvas.StrokeColor,
                FontSize = 48
            });
            AnnoCanvas.InvalidateVisual();
            Log($"Text committed: \"{txt.Replace("\n", "\\n")}\" at {_textPos}");
        }
    }

    private void TextInputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
        {
            // 回车（非 Shift）提交；Shift+Enter 换行
            CommitText();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            TextInputBox.Visibility = Visibility.Collapsed;
            TextInputBox.Clear();
            e.Handled = true;
        }
    }

    private void TextInputBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (TextInputBox.Visibility == Visibility.Visible)
            CommitText();
    }

    // ---------- 录屏 ----------

    private static readonly string RecorderKey = @"Software\MF-Sidebar";
    private static readonly string RecorderValueName = "RecorderPath";

    private void BtnRecord_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var recorder = GetRecorderPath();
            if (!string.IsNullOrEmpty(recorder) && System.IO.File.Exists(recorder))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = recorder,
                    UseShellExecute = true
                });
                Log($"Record: started external recorder {recorder}");
            }
            else
            {
                // 无配置 → 调起 Windows 内置 Game Bar
                System.Diagnostics.Process.Start("explorer.exe", "ms-gamebar:");
                Log("Record: launched Game Bar (explorer ms-gamebar:)");
            }
        }
        catch (Exception ex)
        {
            Log($"Record failed: {ex.Message}");
            MessageBox.Show(this, $"录屏启动失败：{ex.Message}", "MF-sidebar",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static string? GetRecorderPath()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RecorderKey);
            return key?.GetValue(RecorderValueName) as string;
        }
        catch { return null; }
    }

    /// <summary>设置外部录屏程序路径（右键菜单调用），返回是否成功。</summary>
    public bool SetRecorderPath(string path)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RecorderKey);
            key?.SetValue(RecorderValueName, path);
            Log($"Recorder path set: {path}");
            return true;
        }
        catch (Exception ex) { Log($"SetRecorderPath failed: {ex.Message}"); return false; }
    }

    private void SetTool(AnnoTool tool)
    {
        // 切换到其他工具时，若有未提交文本先提交
        if (tool != AnnoTool.Text && TextInputBox.Visibility == Visibility.Visible)
            CommitText();

        AnnoCanvas.Tool = tool;
        Log($"SetTool {tool}");

        var hi = new SolidColorBrush(Color.FromArgb(0x33, 0x2E, 0x7C, 0xF6));
        BtnPen.Background = tool == AnnoTool.Pen ? hi : Brushes.Transparent;
        BtnArrow.Background = tool == AnnoTool.Arrow ? hi : Brushes.Transparent;
        BtnLine.Background = tool == AnnoTool.Line ? hi : Brushes.Transparent;
        BtnCheck.Background = tool == AnnoTool.Check ? hi : Brushes.Transparent;
        BtnCross.Background = tool == AnnoTool.Cross ? hi : Brushes.Transparent;
        BtnWave.Background = tool == AnnoTool.Wave ? hi : Brushes.Transparent;
        BtnRect.Background = tool == AnnoTool.Rect ? hi : Brushes.Transparent;
        BtnCircle.Background = tool == AnnoTool.Circle ? hi : Brushes.Transparent;
        BtnEraser.Background = tool == AnnoTool.Eraser ? hi : Brushes.Transparent;
        BtnText.Background = tool == AnnoTool.Text ? hi : Brushes.Transparent;
        BtnOcr.Background = tool == AnnoTool.OcrRegion ? hi : Brushes.Transparent;
        BtnPick.Background = tool == AnnoTool.PickColor ? hi : Brushes.Transparent;
    }

    private void Color_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Tag is string hex)
            AnnoCanvas.StrokeColor = (Color)ColorConverter.ConvertFromString(hex);
    }

    private void BtnUndo_Click(object sender, RoutedEventArgs e)
    {
        Log("BTN Undo clicked");
        AnnoCanvas.Undo();
    }

    private void BtnClear_Click(object sender, RoutedEventArgs e)
    {
        Log("BTN Clear clicked");
        AnnoCanvas.Clear();
    }

    // ---------- 快照导出 ----------

    private void BtnExport_Click(object sender, RoutedEventArgs e)
        => ExportSnapshot();

    /// <summary>
    /// 导出主讲显示器快照 + 全部标注叠加 → PNG（SaveFileDialog 选择路径）。
    /// 截屏区域按 MonitorRouter 的物理边界定位，支持副屏负坐标的多显示器布局。
    /// </summary>
    public void ExportSnapshot()
    {
        try
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            var bounds = _presenterBounds;

            using var snapshot = new System.Drawing.Bitmap(bounds.Width, bounds.Height);
            using (var g = System.Drawing.Graphics.FromImage(snapshot))
            {
                g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0,
                    new System.Drawing.Size(bounds.Width, bounds.Height),
                    System.Drawing.CopyPixelOperation.SourceCopy);
                using var overlay = AnnoCanvas.RenderToBitmap(bounds.Width, bounds.Height, dpi.PixelsPerInchX);
                g.DrawImage(overlay, 0, 0);
            }

            var forced = Environment.GetEnvironmentVariable("MF_EXPORT_PATH");
            if (!string.IsNullOrEmpty(forced))
            {
                snapshot.Save(forced, System.Drawing.Imaging.ImageFormat.Png);
                Log($"Exported snapshot (forced) -> {forced}");
                return;
            }

            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "PNG 图片 (*.png)|*.png",
                FileName = $"MF-annotation_{DateTime.Now:yyyyMMdd_HHmmss}.png",
                Title = "导出主讲屏标注快照"
            };
            if (dlg.ShowDialog(this) == true)
            {
                snapshot.Save(dlg.FileName, System.Drawing.Imaging.ImageFormat.Png);
                Log($"Exported snapshot -> {dlg.FileName}");
            }
        }
        catch (Exception ex)
        {
            Log($"Export failed: {ex.Message}");
            MessageBox.Show(this, $"导出失败：{ex.Message}", "MF-sidebar",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BtnPenetrate_Click(object sender, RoutedEventArgs e)
    {
        Log("BTN Penetrate clicked");
        EnterPenetrateMode();
    }

    private void BtnExit_Click(object sender, RoutedEventArgs e)
    {
        Log("BTN Exit clicked");
        ExitRequested?.Invoke();
    }
}