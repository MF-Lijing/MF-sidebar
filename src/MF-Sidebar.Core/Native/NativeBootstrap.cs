namespace MFSidebar.Core.Native;

public static class NativeBootstrap
{
    public static void Init(IntPtr hwnd)
    {
        int rc = SnpApi.snp_init(hwnd, null);
        NativeErrorMapper.ThrowIfFailed(rc, "原生截图/OCR 模块初始化");
    }

    public static void Shutdown() => SnpApi.snp_shutdown();
}
