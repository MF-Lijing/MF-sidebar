using System.Numerics;

namespace MFSidebar.Core.Documents;

/// <summary>
/// 页面指纹：把一帧屏幕像素降为 9×8 灰度 dHash（64bit）。
/// 纯 BCL 实现，不依赖 System.Drawing / WPF，便于在无 STA 的测试项目里验证。
/// </summary>
public static class PageFingerprint
{
    /// <summary>判定两页为同一页允许的最大汉明距离。</summary>
    public const int Threshold = 8;

    private const int Cols = 9;
    private const int Rows = 8;

    /// <summary>
    /// 从 BGRA32 字节计算指纹。bgra 长度必须 >= w*h*4，像素顺序 top-down、通道 B,G,R,A。
    /// valid=false 表示该帧几乎是纯色（对比度不足），不足以作为可靠指纹。
    /// </summary>
    public static ulong Compute(byte[] bgra, int w, int h, out bool valid)
    {
        if (bgra is null || w <= 0 || h <= 0 || bgra.Length < checked(w * h * 4))
        {
            valid = false;
            return 0;
        }

        double min = double.MaxValue, max = double.MinValue;
        var lum = new double[Rows, Cols];
        for (int r = 0; r < Rows; r++)
        {
            int py = Math.Min(h - 1, (int)((r + 0.5) * h / Rows));
            for (int c = 0; c < Cols; c++)
            {
                int px = Math.Min(w - 1, (int)((c + 0.5) * w / Cols));
                int i = (py * w + px) * 4;
                double b = bgra[i], g = bgra[i + 1], red = bgra[i + 2];
                double l = 0.299 * red + 0.587 * g + 0.114 * b;
                lum[r, c] = l;
                if (l < min) min = l;
                if (l > max) max = l;
            }
        }

        valid = (max - min) > 12;

        ulong v = 0;
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols - 1; c++)
                if (lum[r, c] < lum[r, c + 1])
                    v |= 1UL << (r * (Cols - 1) + c);
        return v;
    }

    /// <summary>两个指纹的汉明距离（0 表示完全一致）。</summary>
    public static int Hamming(ulong a, ulong b) => BitOperations.PopCount(a ^ b);

    /// <summary>16 位小写十六进制字符串，供持久化与人工核对。</summary>
    public static string Hex(ulong v) => v.ToString("x16");

    /// <summary>把十六进制字符串还原为指纹；非法输入返回 false。</summary>
    public static bool TryParse(string? hex, out ulong value)
        => ulong.TryParse(hex, System.Globalization.NumberStyles.HexNumber,
            System.Globalization.CultureInfo.InvariantCulture, out value);
}
