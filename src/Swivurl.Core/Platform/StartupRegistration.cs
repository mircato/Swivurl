using Microsoft.Win32;

namespace Swivurl.Core.Platform;

/// <summary>"Start with Windows": a per-user Run entry that starts the app quietly in the tray.</summary>
public sealed class StartupRegistration(RegistryKey root, string runKeyPath = StartupRegistration.RunKeyPath)
{
    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = "Swivurl";
    public const string TrayArgument = "--tray";

    public static StartupRegistration ForCurrentUser() => new(Registry.CurrentUser);

    public bool IsEnabled(string appPath)
    {
        using var key = root.OpenSubKey(runKeyPath);
        return key?.GetValue(ValueName) is string cmd && cmd.Contains(appPath, StringComparison.OrdinalIgnoreCase);
    }

    public void Set(bool enabled, string appPath)
    {
        using var key = root.CreateSubKey(runKeyPath);
        if (enabled)
            key.SetValue(ValueName, $"\"{appPath}\" {TrayArgument}");
        else
            key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
