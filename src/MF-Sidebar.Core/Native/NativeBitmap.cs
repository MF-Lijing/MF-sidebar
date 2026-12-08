using System.Runtime.InteropServices;

namespace MFSidebar.Core.Native;

/// <summary>持有 snp_capture 返回的原生 BGRA 位图；跨模块释放只能走 snp_free_bitmap。</summary>
public sealed class NativeBitmap : IDisposable
{
    private bool _owns;
    private SnpBitmap _bmp;
    private bool _disposed;

    internal NativeBitmap(SnpBitmap bmp, bool owns = true)
    {
        _bmp = bmp;
        _owns = owns;
    }

    /// <summary>测试用：借用一段已分配的 BGRA 内存，不拥有原生句柄。</summary>
    internal static NativeBitmap Borrow(SnpBitmap bmp) => new(bmp, owns: false);

    public int Width => _bmp.W;
    public int Height => _bmp.H;
    public int Stride => _bmp.Stride;

    internal ref SnpBitmap NativeRef => ref _bmp;

    public byte[] ToBgra32Bytes()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(NativeBitmap));
        int size = checked(_bmp.Stride * _bmp.H);
        var bytes = new byte[size];
        Marshal.Copy(_bmp.Px, bytes, 0, size);
        return bytes;
    }

    /// <summary>交出所有权给原生侧（如钉图）。调用后本对象不再释放该位图。</summary>
    internal SnpBitmap Relinquish()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(NativeBitmap));
        var result = _bmp;
        _bmp = default;
        _owns = false;
        _disposed = true;
        return result;
    }

    public void Dispose()
    {
        if (_disposed) return;
        if (_owns) SnpApi.snp_free_bitmap(ref _bmp);
        _disposed = true;
    }
}
