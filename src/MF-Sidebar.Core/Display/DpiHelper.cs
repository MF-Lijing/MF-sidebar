using System.Runtime.InteropServices;

namespace MFSidebar.Core.Display;

public static class DpiHelper
{
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    public static uint GetDpi(IntPtr hwnd)
    {
        uint dpi = GetDpiForWindow(hwnd);
        return dpi == 0 ? 96u : dpi;
    }

    public static double Scale(uint dpi) => 96.0 / dpi;
}
