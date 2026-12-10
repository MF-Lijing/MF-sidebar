using System.Runtime.InteropServices;
using System.Text;

namespace MFSidebar.Core.Native;

[StructLayout(LayoutKind.Sequential)]
public struct SnpRect
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;

    public SnpRect(int left, int top, int right, int bottom)
    {
        Left = left;
        Top = top;
        Right = right;
        Bottom = bottom;
    }
}

[StructLayout(LayoutKind.Sequential)]
public struct SnpBitmap
{
    public IntPtr Px;
    public int W;
    public int H;
    public int Stride;
    public IntPtr Handle;
}

[StructLayout(LayoutKind.Sequential)]
public struct SnpOcrLine
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;
    public float Score;
    public int Text;
    public int Len;
    public int Row;
}

[StructLayout(LayoutKind.Sequential)]
public struct SnpOcrOut
{
    public IntPtr Lines;
    public int Count;
    public int Reserved1;
    public IntPtr Text;
    public int TextLen;
    public int Reserved2;
    public double MsFind;
    public double MsRead;
}

internal static class SnpApi
{
    private const string Dll = "Sniplite.Native.dll";

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    internal static extern int snp_init(IntPtr hwnd, [MarshalAs(UnmanagedType.LPWStr)] string? modelDir);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    internal static extern void snp_shutdown();

    [DllImport(Dll, CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Winapi)]
    internal static extern int snp_version(StringBuilder buf, int cap);

    [DllImport(Dll, CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Winapi)]
    internal static extern void snp_last_error(StringBuilder buf, int cap);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    internal static extern int snp_capture(ref SnpRect rect, out SnpBitmap bmp);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    internal static extern void snp_free_bitmap(ref SnpBitmap bmp);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    internal static extern int snp_ocr(ref SnpBitmap bmp, out SnpOcrOut outOcr);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    internal static extern void snp_free_ocr(ref SnpOcrOut outOcr);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    internal static extern int snp_pin(ref SnpBitmap bmp, int x, int y, int atCursor);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    internal static extern int snp_pick_color(int x, int y, out int colorRef);
}
