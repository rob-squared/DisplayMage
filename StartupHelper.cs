using Microsoft.Win32;

namespace DisplayMage;

internal static class StartupHelper
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "DisplayMage";

    private static string Command => $"\"{Environment.ProcessPath ?? Application.ExecutablePath}\"";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string s && s.Length > 0;
        }
    }

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(ValueName, Command);
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    /// <summary>If the exe moved since startup was enabled, point the Run entry at the new location.</summary>
    public static void RefreshPathIfEnabled()
    {
        if (IsEnabled) Set(true);
    }
}
