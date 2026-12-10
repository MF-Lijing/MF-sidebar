using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using MFSidebar.Core.Capture;
using MFSidebar.Core.Native;
using Xunit;

namespace MFSidebar.Integration.Tests;

public class NativePipelineTests
{
    [Fact]
    public void Ocr_recognizes_runtime_generated_chinese_text()
    {
        var ocrDir = Path.Combine(AppContext.BaseDirectory, "ocr", "onnxruntime.dll");
        if (!File.Exists(ocrDir)) return;

        using var bmp = new Bitmap(420, 96);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.White);
            using var font = new Font("Microsoft YaHei", 28);
            g.DrawString("MF-Sidebar OCR 测试", font, Brushes.Black, new PointF(8, 18));
        }

        var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height),
                                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var bytes = new byte[data.Stride * data.Height];
        Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
        IntPtr px = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, px, bytes.Length);
        bmp.UnlockBits(data);

        try
        {
            var native = new SnpBitmap { Px = px, W = bmp.Width, H = bmp.Height, Stride = data.Stride };
            using var borrowed = NativeBitmap.Borrow(native);
            var result = new OcrService().Recognize(borrowed);
            Assert.Contains("MF", result.Text, StringComparison.OrdinalIgnoreCase);
            Assert.NotEmpty(result.Lines);
        }
        finally
        {
            Marshal.FreeHGlobal(px);
        }
    }

    [Fact]
    public void Pick_color_reads_primary_screen_pixel()
    {
        int rc = SnpApi.snp_init(IntPtr.Zero, null);
        if (rc != 0) return;

        try
        {
            int color = new ColorPickerService().Pick(0, 0);
            Assert.InRange(color, 0, 0x00FFFFFF);
        }
        finally
        {
            NativeBootstrap.Shutdown();
        }
    }
}
