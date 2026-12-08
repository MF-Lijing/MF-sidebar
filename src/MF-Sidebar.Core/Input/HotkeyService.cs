using System.Runtime.InteropServices;

namespace MFSidebar.Core.Input;

public sealed class HotkeyService : IDisposable
{
    private const uint MOD_ALT = 0x0001;
    private const uint VK_Z = 0x5A;

    private readonly IntPtr _hwnd;
    private bool _registered;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    public HotkeyService(IntPtr hwnd, int id = 1)
    {
        _hwnd = hwnd;
        Id = id;
    }

    public int Id { get; }

    public bool RegisterAltZ()
    {
        _registered = RegisterHotKey(_hwnd, Id, MOD_ALT, VK_Z);
        return _registered;
    }

    public void Dispose()
    {
        if (_registered) UnregisterHotKey(_hwnd, Id);
        _registered = false;
    }
}
