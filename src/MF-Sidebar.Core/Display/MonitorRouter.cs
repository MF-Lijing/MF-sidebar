using System.Runtime.InteropServices;

namespace MFSidebar.Core.Display;

public sealed record MonitorInfo(
    int Index, string DeviceName,
    int Left, int Top, int Right, int Bottom,
    bool IsPrimary);

public static class MonitorRouter
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public int cbSize;
        public Rect rcMonitor;
        public Rect rcWork;
        public int dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate bool EnumMonitorsProc(IntPtr hMonitor, IntPtr hdcMonitor, ref Rect lprcMonitor, IntPtr dwData);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, EnumMonitorsProc lpfn, IntPtr dwData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfoW(IntPtr hMonitor, ref MonitorInfoEx lpmi);

    public static IReadOnlyList<MonitorInfo> Enumerate()
    {
        var list = new List<MonitorInfo>();
        EnumMonitorsProc callback = (IntPtr hMonitor, IntPtr hdc, ref Rect rect, IntPtr data) =>
        {
            var info = new MonitorInfoEx { cbSize = Marshal.SizeOf<MonitorInfoEx>() };
            GetMonitorInfoW(hMonitor, ref info);
            list.Add(new MonitorInfo(
                list.Count,
                info.szDevice,
                rect.Left, rect.Top, rect.Right, rect.Bottom,
                (info.dwFlags & 1) != 0));
            return true;
        };
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero);
        return list;
    }

    public static int PrimaryIndex()
    {
        var monitors = Enumerate();
        for (int i = 0; i < monitors.Count; i++)
            if (monitors[i].IsPrimary) return i;
        return 0;
    }

    /// <summary>返回显示器在虚拟桌面中的物理像素边界（可含负坐标）。</summary>
    public static (int Left, int Top, int Width, int Height) GetBoundsPhysical(int index)
    {
        var monitors = Enumerate();
        if (monitors.Count == 0) return (0, 0, 1920, 1080);
        int i = Math.Clamp(index, 0, monitors.Count - 1);
        var m = monitors[i];
        return (m.Left, m.Top, m.Right - m.Left, m.Bottom - m.Top);
    }
}
