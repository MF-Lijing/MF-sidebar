namespace MFSidebar.Core.Lecture;

/// <summary>
/// 讲课指示层坐标映射（纯函数、可单测，不依赖 WPF）。
///
/// 背景：指示层为「永远点击穿透」的置顶透明窗口，不接收鼠标事件，
/// 因此聚光灯/激光笔位置由 Win32.GetCursorPos 的全局物理坐标轮询换算而来。
/// 虚拟桌面物理坐标可含负值（副屏位于主屏左侧/上方）；窗口尺寸/位置用 DIP。
/// physicalToDip = 96/dpi（与 DpiHelper.Scale 一致）：物理 → DIP 的换算系数。
///
/// 多屏策略：以「光标所在的显示器」为源，算出光标在其中的相对比例 (fx,fy)，
/// 再把同一比例投影到每一块指示窗口 —— 这样扩展模式下观众屏与克隆模式下都能
/// 在各自屏幕的相同相对位置看到指示，且挖洞始终落在窗口内，不会整屏变暗。
/// </summary>
public static class LectureIndicatorMap
{
    /// <summary>把显示器物理边界换算成 WPF 窗口的 DIP 位置/尺寸。</summary>
    public static (double Left, double Top, double Width, double Height) WindowBounds(
        (int Left, int Top, int Width, int Height) bounds, double physicalToDip)
        => (bounds.Left * physicalToDip,
            bounds.Top * physicalToDip,
            bounds.Width * physicalToDip,
            bounds.Height * physicalToDip);

    /// <summary>半开区间判定光标物理坐标是否落在某显示器内（支持负坐标）。</summary>
    public static bool IsInside(int x, int y, (int Left, int Top, int Width, int Height) bounds)
        => x >= bounds.Left && x < bounds.Left + bounds.Width
        && y >= bounds.Top && y < bounds.Top + bounds.Height;

    /// <summary>光标在源显示器内的相对比例（0..1，越界夹取），用于跨屏镜像。</summary>
    public static (double Fx, double Fy) Fraction(
        int cursorX, int cursorY, (int Left, int Top, int Width, int Height) source)
    {
        double fx = source.Width > 0 ? (cursorX - source.Left) / (double)source.Width : 0.0;
        double fy = source.Height > 0 ? (cursorY - source.Top) / (double)source.Height : 0.0;
        return (Math.Clamp(fx, 0.0, 1.0), Math.Clamp(fy, 0.0, 1.0));
    }

    /// <summary>把相对比例投影到某窗口的画布 DIP 坐标（挖洞/红点位置）。</summary>
    public static (double X, double Y) FromFraction(
        double fx, double fy, (int Left, int Top, int Width, int Height) bounds, double physicalToDip)
        => (fx * bounds.Width * physicalToDip, fy * bounds.Height * physicalToDip);
}
