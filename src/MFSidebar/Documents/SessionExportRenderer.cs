using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using MFSidebar.Core.Documents;
using MFSidebar.Drawing;

namespace MFSidebar.Documents;

/// <summary>
/// 叠加图渲染 + 页指纹计算（宿主层，依赖 WPF 画布与 GDI+ 屏摄）。
/// 底图 = 整张主讲屏截图；标注层 = AnnotationCanvas.RenderToBitmap，两者物理坐标天然对齐。
/// 独立出 ExtractBgra / ComputeFingerprint 纯字节 helper，便于无 STA 环境复用与排查。
/// </summary>
public static class SessionExportRenderer
{
    /// <summary>把一帧主讲屏截图与全屏标注层合成为叠加 PNG。</summary>
    public static void RenderOverlay(string path, (int Left, int Top, int Width, int Height) bounds,
                                      double dpi, AnnotationCanvas canvas)
    {
        using var snapshot = CaptureScreen(bounds);
        using (var g = Graphics.FromImage(snapshot))
        {
            using var overlay = canvas.RenderToBitmap(bounds.Width, bounds.Height, dpi);
            g.DrawImage(overlay, 0, 0);
        }
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        snapshot.Save(path, ImageFormat.Png);
    }

    /// <summary>抓取主讲显示器整屏底图（不含标注层；layered 透明覆盖层不进入屏幕合成）。</summary>
    public static Bitmap CaptureScreen((int Left, int Top, int Width, int Height) bounds)
    {
        var bmp = new Bitmap(bounds.Width, bounds.Height);
        using (var g = Graphics.FromImage(bmp))
            g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0,
                new Size(bounds.Width, bounds.Height), CopyPixelOperation.SourceCopy);
        return bmp;
    }

    /// <summary>从 32bpp 位图取出紧凑 BGRA 字节（去掉行填充、处理负 stride）。</summary>
    public static byte[] ExtractBgra(Bitmap bmp)
    {
        var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
        var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int stride = Math.Abs(data.Stride);
            byte[] raw = new byte[stride * bmp.Height];
            Marshal.Copy(data.Scan0, raw, 0, raw.Length);

            int w = bmp.Width, h = bmp.Height;
            byte[] compact = new byte[w * h * 4];
            bool flip = data.Stride < 0;
            for (int y = 0; y < h; y++)
            {
                int srcRow = flip ? (h - 1 - y) * stride : y * stride;
                Buffer.BlockCopy(raw, srcRow, compact, y * w * 4, w * 4);
            }
            return compact;
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }

    /// <summary>从页区位图算 dHash 指纹（valid=false 表示纯色页、对比度不足）。</summary>
    public static (ulong Fingerprint, bool Valid) ComputeFingerprint(Bitmap region)
    {
        byte[] bgra = ExtractBgra(region);
        ulong fp = PageFingerprint.Compute(bgra, region.Width, region.Height, out bool valid);
        return (fp, valid);
    }

    /// <summary>把整屏截图裁出页区（region 为相对主讲屏原点的 DIP 框，按 scale 转物理像素）。</summary>
    public static Bitmap CropRegion(Bitmap screenShot, RectDto region, double dipToPhysical)
    {
        int x = (int)Math.Round(region.X * dipToPhysical);
        int y = (int)Math.Round(region.Y * dipToPhysical);
        int w = (int)Math.Round(region.Width * dipToPhysical);
        int h = (int)Math.Round(region.Height * dipToPhysical);
        x = Math.Clamp(x, 0, screenShot.Width - 1);
        y = Math.Clamp(y, 0, screenShot.Height - 1);
        w = Math.Clamp(w, 1, screenShot.Width - x);
        h = Math.Clamp(h, 1, screenShot.Height - y);
        return screenShot.Clone(new Rectangle(x, y, w, h), PixelFormat.Format32bppArgb);
    }
}
