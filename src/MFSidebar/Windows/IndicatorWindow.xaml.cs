using System.Windows;
using System.Windows.Interop;
using MFSidebar.Core.Lecture;
using MFSidebar.Native;

namespace MFSidebar.Windows;

/// <summary>
/// 独立「指示层」窗口：永远置顶 + 点击穿透（WS_EX_TRANSPARENT），
/// 不承载任何标注、不进入 OverlayWindow 的 Show/Hide 与绘图/穿透状态机，
/// 因此不会拦截浏览器/讲义的鼠标交互。内嵌一个空 AnnotationCanvas，
/// 只复用其 additive 聚光灯（挖洞暗罩）与激光笔（红点）绘制。
/// 位置由 LectureIndicatorService 用全局光标物理坐标轮询驱动。
/// </summary>
public partial class IndicatorWindow : Window
{
    public IndicatorWindow()
    {
        InitializeComponent();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        // 永远点击穿透：鼠标事件直达下层（浏览器 / 讲义），工具不接管交互。
        Win32.SetClickThrough(hwnd, true);
    }

    /// <summary>按显示器物理边界 + DPI 摆放窗口，并套用聚光灯/激光笔配置。</summary>
    public void Apply((int Left, int Top, int Width, int Height) bounds, double physicalToDip,
                      bool spotlight, bool laser, double radius, double dim, double laserSize)
    {
        var (left, top, width, height) = LectureIndicatorMap.WindowBounds(bounds, physicalToDip);
        Left = left;
        Top = top;
        Width = width;
        Height = height;

        Indicator.SpotlightRadius = radius > 0 ? radius : 160;
        Indicator.DimOpacity = dim;
        Indicator.LaserPointSize = laserSize > 0 ? laserSize : 6;
        Indicator.SpotlightEnabled = spotlight;
        Indicator.LaserEnabled = laser;
        // 初始中心：屏幕正中（Tick 到达前也保持可见，不会整屏变黑）
        Indicator.SpotlightCenter = new Point(width / 2.0, height / 2.0);
        Indicator.InvalidateVisual();
    }

    /// <summary>把已换算好的窗口内 DIP 坐标设为聚光灯/红点中心。</summary>
    public void SetCenter(double x, double y)
    {
        Indicator.SpotlightCenter = new Point(x, y);
        Indicator.InvalidateVisual();
    }

    /// <summary>开关切换时更新画布启用标志（不改变窗口位置/大小）。</summary>
    public void SetEnabled(bool spotlight, bool laser)
    {
        Indicator.SpotlightEnabled = spotlight;
        Indicator.LaserEnabled = laser;
        Indicator.InvalidateVisual();
    }
}
