using MFSidebar.Core.Native;

namespace MFSidebar.Core.Capture;

public sealed class PinService
{
    /// <summary>钉住截图。成功后位图所有权转移给原生钉图窗口，调用方不得再释放。</summary>
    public void Pin(NativeBitmap bitmap, int x, int y, bool atCursor)
    {
        var bmp = bitmap.Relinquish();
        int rc = SnpApi.snp_pin(ref bmp, x, y, atCursor ? 1 : 0);
        NativeErrorMapper.ThrowIfFailed(rc, "钉图");
    }
}
