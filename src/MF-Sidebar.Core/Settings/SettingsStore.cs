using Microsoft.Win32;

namespace MFSidebar.Core.Settings;

public static class SettingsStore
{
    private const string KeyPath = @"Software\MF-Sidebar";

    public static int? GetInt(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
        return key?.GetValue(name) as int?;
    }

    public static void SetInt(string name, int value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
        key.SetValue(name, value, RegistryValueKind.DWord);
    }
}
