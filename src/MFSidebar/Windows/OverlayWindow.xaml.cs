using System.Collections.Generic;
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
    private bool _hasPresenterBounds;
    private double _physicalToDip = 1.0; // 物理像素 → DIP
    private double _dipToPhysical = 1.0; // DIP → 物理像素

    /// <summary>工具栏中无外部录屏程序时，请求宿主打开录屏程序配置。</summary>
    public event Action? RecorderConfigRequested;

    // 工具栏拖动（空白处左键按住移动，仅改 Toolbar 的 RenderTransform）
    private bool _toolbarDragging;
    private Point _toolbarDownPos;
    private double _toolbarDownX;
    private double _toolbarDownY;

    // 文字输入框拖动（按住标题条/容器空白处移动，仅改 TextInputContainer 的 RenderTransform）
    private bool _textDragging;
    private Point _textDragDownPos;
    private double _textDragDownX;
    private double _textDragDownY;

    // 输入框容器顶部装饰高度（2px 边框 + 22px 标题条）：提交文字时折算，保证视觉位置一致。
    private const double TextInputChromeHeight = 24;

    public OverlayWindow()
    {
        InitializeComponent();

        SizeSlider.ValueChanged += (_, _) =>
        {
            if (AnnoCanvas != null)
                AnnoCanvas.StrokeSize = SizeSlider.Value;
        };

        // 文字工具点击屏幕 → 显示输入框
        // 若上一次文字尚未提交，先提交，避免点击别处时丢失输入。
        AnnoCanvas.TextPointRequested += pos =>
        {
            if (TextInputContainer.Visibility == Visibility.Visible)
                CommitText();
            _textPos = pos;
            TextInputBox.Text = "";
            TextInputTranslate.X = 0;
            TextInputTranslate.Y = 0;
            TextInputContainer.Visibility = Visibility.Visible;
            // Grid 内用 Margin 定位（Left=LeftMargin, Top=TopMargin）；减去标题条高度让文字与提交位置对齐。
            TextInputContainer.Margin = new Thickness(pos.X, pos.Y - TextInputChromeHeight, 0, 0);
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
        var newBounds = MonitorRouter.GetBoundsPhysical(_presenterIndex);
        if (_hasPresenterBounds && newBounds != _presenterBounds)
        {
            // 主讲显示器变化后，工具栏/输入框相对位置归零，避免留在屏外。
            ToolbarTranslate.X = 0;
            ToolbarTranslate.Y = 0;
            TextInputTranslate.X = 0;
            TextInputTranslate.Y = 0;
        }
        _presenterBounds = newBounds;
        _hasPresenterBounds = true;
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
        // Phase 4：聚光灯/激光笔跟随鼠标；未开启时不重绘，保持原有行为零回归。
        if (AnnoCanvas.SpotlightEnabled || AnnoCanvas.LaserEnabled)
        {
            AnnoCanvas.SpotlightCenter = e.GetPosition(AnnoCanvas);
            AnnoCanvas.InvalidateVisual();
        }
        Log($"WINDOW MouseMove at {e.GetPosition(this)}");
    }

    // ---------- 工具栏主题与拖动 ----------

    /// <summary>
    /// 采样主讲屏工具栏附近的屏幕底色，切换深色/浅色玻璃面板与文字颜色。
    /// 采样失败时回退为深色面板 + 浅色文字，保证任何背景下可读。
    /// </summary>
    private void ApplyToolbarTheme()
    {
        bool lightBackground = false;
        try
        {
            var b = _presenterBounds;
            int x = Math.Max(b.Left, b.Left + b.Width - 120);
            int y = Math.Max(b.Top, b.Top + 20);
            using var bmp = new System.Drawing.Bitmap(32, 32);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(x, y, 0, 0, bmp.Size, System.Drawing.CopyPixelOperation.SourceCopy);
            }
            double sum = 0;
            int count = 0;
            for (int yy = 0; yy < bmp.Height; yy += 4)
            {
                for (int xx = 0; xx < bmp.Width; xx += 4)
                {
                    var c = bmp.GetPixel(xx, yy);
                    sum += (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
                    count++;
                }
            }
            lightBackground = count > 0 && (sum / count) >= 0.55;
        }
        catch (Exception ex)
        {
            Log($"ApplyToolbarTheme sample failed: {ex.Message}");
        }

        var res = Application.Current.Resources;
        if (lightBackground)
        {
            res["ToolTextBrush"] = new SolidColorBrush(Color.FromRgb(0x1F, 0x24, 0x2B));
            res["ToolSubtleTextBrush"] = new SolidColorBrush(Color.FromArgb(0xAA, 0x1F, 0x24, 0x2B));
            res["ToolPanelBrush"] = new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF));
            res["ToolBorderBrush"] = new SolidColorBrush(Color.FromArgb(0x66, 0x00, 0x00, 0x00));
            res["ToolSeparatorBrush"] = new SolidColorBrush(Color.FromArgb(0x55, 0x00, 0x00, 0x00));
        }
        else
        {
            res["ToolTextBrush"] = new SolidColorBrush(Color.FromRgb(0xF5, 0xF7, 0xFA));
            res["ToolSubtleTextBrush"] = new SolidColorBrush(Color.FromArgb(0xAA, 0xF5, 0xF7, 0xFA));
            res["ToolPanelBrush"] = new SolidColorBrush(Color.FromArgb(0x99, 0x18, 0x1C, 0x24));
            res["ToolBorderBrush"] = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF));
            res["ToolSeparatorBrush"] = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF));
        }
        Log($"ApplyToolbarTheme lightBackground={lightBackground}");
    }

    private bool IsToolbarBlank(DependencyObject source)
    {
        DependencyObject? d = source;
        while (d != null)
        {
            if (d is Button || d is Slider || d is TextBox)
                return false;
            if (ReferenceEquals(d, Toolbar))
                return true;
            d = VisualTreeHelper.GetParent(d);
        }
        return false;
    }

    private void Toolbar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!IsToolbarBlank(e.OriginalSource as DependencyObject ?? Toolbar)) return;
        _toolbarDragging = true;
        _toolbarDownPos = e.GetPosition(this);
        _toolbarDownX = ToolbarTranslate.X;
        _toolbarDownY = ToolbarTranslate.Y;
        Toolbar.CaptureMouse();
        e.Handled = true;
        Log("Toolbar drag start");
    }

    private void Toolbar_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_toolbarDragging) return;
        var pos = e.GetPosition(this);
        ToolbarTranslate.X = _toolbarDownX + (pos.X - _toolbarDownPos.X);
        ToolbarTranslate.Y = _toolbarDownY + (pos.Y - _toolbarDownPos.Y);
        e.Handled = true;
    }

    private void Toolbar_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_toolbarDragging) return;
        _toolbarDragging = false;
        Toolbar.ReleaseMouseCapture();
        e.Handled = true;
        Log($"Toolbar drag end X={ToolbarTranslate.X:F0} Y={ToolbarTranslate.Y:F0}");
    }

    // ---------- 文字输入框拖动 ----------

    /// <summary>点在文本区时不拖动（保留插入符/选区）；点在标题条或容器空白处才拖动。</summary>
    private bool IsTextDragSource(DependencyObject? source)
    {
        DependencyObject? d = source;
        while (d != null)
        {
            if (d is TextBox) return false;
            if (ReferenceEquals(d, TextInputContainer)) return true;
            d = VisualTreeHelper.GetParent(d);
        }
        return false;
    }

    private void TextInputContainer_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!IsTextDragSource(e.OriginalSource as DependencyObject)) return;
        _textDragging = true;
        _textDragDownPos = e.GetPosition(this);
        _textDragDownX = TextInputTranslate.X;
        _textDragDownY = TextInputTranslate.Y;
        TextInputContainer.CaptureMouse();
        e.Handled = true;
        Log("TextInput drag start");
    }

    private void TextInputContainer_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_textDragging) return;
        var pos = e.GetPosition(this);
        TextInputTranslate.X = _textDragDownX + (pos.X - _textDragDownPos.X);
        TextInputTranslate.Y = _textDragDownY + (pos.Y - _textDragDownPos.Y);
        e.Handled = true;
    }

    private void TextInputContainer_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_textDragging) return;
        _textDragging = false;
        TextInputContainer.ReleaseMouseCapture();
        // 把位移折进 Margin 并同步 _textPos，保证提交文字落在拖动后的位置，随后 Transform 归零。
        double dx = TextInputTranslate.X, dy = TextInputTranslate.Y;
        _textPos = new Point(_textPos.X + dx, _textPos.Y + dy);
        TextInputContainer.Margin = new Thickness(_textPos.X, _textPos.Y - TextInputChromeHeight, 0, 0);
        TextInputTranslate.X = 0;
        TextInputTranslate.Y = 0;
        TextInputBox.Focus(); // 拖动后恢复输入焦点，便于继续打字
        e.Handled = true;
        Log($"TextInput drag end -> {_textPos}");
    }

    public IntPtr Handle => _handle;

    // ---------- 文档会话（Phase 2）宿主访问器：供 SessionController 屏摄/绑定/还原 ----------

    /// <summary>主讲显示器物理边界（L/T/W/H），供屏摄与叠加图渲染。</summary>
    public (int Left, int Top, int Width, int Height) PresenterBounds => _presenterBounds;

    /// <summary>画布当前 DPI（RenderToBitmap 需要）。</summary>
    public double PresenterDpi => VisualTreeHelper.GetDpi(this).PixelsPerInchX;

    /// <summary>标注画布（供绑定、还原、渲染叠加图）。</summary>
    public AnnotationCanvas Canvas => AnnoCanvas;

    /// <summary>用给定标注替换画布内容（切页 / 恢复会话时调用），不触碰绘制逻辑本身。</summary>
    public void LoadAnnotations(IEnumerable<Annotation> items)
    {
        AnnoCanvas.Annotations.Clear();
        foreach (var a in items) AnnoCanvas.Annotations.Add(a);
        AnnoCanvas.InvalidateVisual();
    }

    private static readonly string DiagLog = System.IO.Path.Combine(AppContext.BaseDirectory, "mfs_log.txt");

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
        ApplyToolbarTheme();
        // 保留已有标注：穿透/收起后再次展开不清空，只有 BtnClear 才显式清空。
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

        if (!MFSidebar.Core.Ocr.OcrInstaller.IsInstalled())
        {
            var answer = MessageBox.Show(this,
                "OCR 识别模型尚未安装（约 12 MB，首次使用需联网下载）。\n是否现在下载并安装？",
                "MF-sidebar OCR", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;
            try
            {
                MFSidebar.Core.Ocr.OcrInstaller.EnsureInstalled();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"OCR 模型安装失败：{ex.Message}\n\n可手动下载 sniplite_ocr.zip，将其中 ocr 目录放到 MF-Sidebar.exe 所在目录。",
                    "MF-sidebar OCR", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }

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
        TextInputContainer.Visibility = Visibility.Collapsed;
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
            TextInputContainer.Visibility = Visibility.Collapsed;
            TextInputBox.Clear();
            e.Handled = true;
        }
    }

    private void TextInputBox_LostFocus(object sender, RoutedEventArgs e)
    {
        // 拖动起步时 Preview 已置 _textDragging；此时焦点变化不应误提交文字。
        if (_textDragging) return;
        if (TextInputContainer.Visibility == Visibility.Visible)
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
                // 无配置：明确提示并让用户选择外部录屏程序或 Windows Game Bar。
                var answer = MessageBox.Show(this,
                    "未配置外部录屏程序。\n\n" +
                    "推荐：选择 OBS 等录屏程序（点击“是”设置）。\n" +
                    "也可使用 Windows Game Bar：按 Win+G 打开录屏面板（需在“设置 → 游戏 → Xbox Game Bar”启用）。\n\n" +
                    "现在设置外部录屏程序？",
                    "MF-sidebar 录屏", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (answer == MessageBoxResult.Yes)
                {
                    RecorderConfigRequested?.Invoke();
                    return;
                }
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "ms-gamebar:",
                        UseShellExecute = true
                    });
                    Log("Record: launched Game Bar (ms-gamebar:)");
                }
                catch (Exception ex)
                {
                    Log($"Game Bar launch failed: {ex.Message}");
                    MessageBox.Show(this,
                        $"无法启动 Windows Game Bar：{ex.Message}\n请在“设置 → 游戏 → Xbox Game Bar”中启用，或右键悬浮球选择“设置录屏程序”。",
                        "MF-sidebar 录屏", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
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
        if (tool != AnnoTool.Text && TextInputContainer.Visibility == Visibility.Visible)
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
        // Phase 4：导出前临时关闭聚光灯/激光笔，避免暗罩/红点被 rtb.Render(this) 烤进 PNG；
        // finally 中恢复，屏幕上的讲课辅助视觉不受影响。
        bool savedSpotlight = AnnoCanvas.SpotlightEnabled;
        bool savedLaser = AnnoCanvas.LaserEnabled;
        AnnoCanvas.SpotlightEnabled = false;
        AnnoCanvas.LaserEnabled = false;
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
        finally
        {
            AnnoCanvas.SpotlightEnabled = savedSpotlight;
            AnnoCanvas.LaserEnabled = savedLaser;
            AnnoCanvas.InvalidateVisual();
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