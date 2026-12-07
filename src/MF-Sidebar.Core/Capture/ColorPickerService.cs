using MFSidebar.Core.Native;

namespace MFSidebar.Core.Capture;

public sealed class ColorPickerService
{
    /// <summary>返回 COLORREF（0x00BBGGRR）。</summary>
    public int Pick(int screenX, int screenY)
    {
        int rc = SnpApi.snp_pick_color(screenX, screenY, out int colorRef);
        NativeErrorMapper.ThrowIfFailed(rc, "取色");
        return colorRef;
    }
}
