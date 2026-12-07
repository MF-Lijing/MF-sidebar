using MFSidebar.Core.Native;

namespace MFSidebar.Core.Capture;

public sealed class CaptureService
{
    public NativeBitmap Capture(SnpRect screenRect)
    {
        var rect = screenRect;
        int rc = SnpApi.snp_capture(ref rect, out var bmp);
        NativeErrorMapper.ThrowIfFailed(rc, "截图");
        return new NativeBitmap(bmp);
    }
}
