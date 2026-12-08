using MFSidebar.Core.Documents;
using Xunit;

namespace MFSidebar.Core.Tests;

public class PageFingerprintTests
{
    private static byte[] Solid(int w, int h, byte v)
    {
        var b = new byte[w * h * 4];
        for (int i = 0; i < b.Length; i += 4)
        {
            b[i] = b[i + 1] = b[i + 2] = v;
            b[i + 3] = 255;
        }
        return b;
    }

    private static byte[] Gradient(int w, int h)
    {
        var b = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                byte v = (byte)(x * 255 / Math.Max(1, w - 1));
                b[i] = b[i + 1] = b[i + 2] = v;
                b[i + 3] = 255;
            }
        return b;
    }

    [Fact]
    public void Solid_color_is_invalid_fingerprint()
    {
        var fp = PageFingerprint.Compute(Solid(64, 64, 128), 64, 64, out bool valid);
        Assert.False(valid);
        Assert.Equal(0UL, fp);
    }

    [Fact]
    public void Same_image_produces_same_fingerprint()
    {
        var a = PageFingerprint.Compute(Gradient(120, 90), 120, 90, out _);
        var b = PageFingerprint.Compute(Gradient(120, 90), 120, 90, out bool valid);
        Assert.True(valid);
        Assert.Equal(a, b);
    }

    [Fact]
    public void Hamming_distance_is_symmetric_and_bounded()
    {
        Assert.Equal(0, PageFingerprint.Hamming(0x1234UL, 0x1234UL));
        Assert.Equal(64, PageFingerprint.Hamming(0UL, ulong.MaxValue));
        Assert.Equal(PageFingerprint.Hamming(0xF0UL, 0x0FUL),
                     PageFingerprint.Hamming(0x0FUL, 0xF0UL));
    }

    [Fact]
    public void Hex_is_16_chars_and_roundtrips()
    {
        ulong v = 0x0123456789abcdefUL;
        string hex = PageFingerprint.Hex(v);
        Assert.Equal(16, hex.Length);
        Assert.True(PageFingerprint.TryParse(hex, out ulong back));
        Assert.Equal(v, back);
    }

    [Fact]
    public void Too_small_buffer_is_rejected()
    {
        var fp = PageFingerprint.Compute(new byte[10], 64, 64, out bool valid);
        Assert.False(valid);
        Assert.Equal(0UL, fp);
    }
}
