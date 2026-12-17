using Microsoft.Win32;

namespace Swivurl.Core.Platform;

/// <summary>"Start with Windows": a per-user Run entry that starts the app quietly in the tray.</summary>
public sealed class StartupRegistration(RegistryKey root, string runKeyPath = StartupRegistration.RunKeyPath, string approvedKeyPath = StartupRegistration.ApprovedKeyPath)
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
        using (var key = root.CreateSubKey(runKeyPath))
        {
            if (enabled)
                key.SetValue(ValueName, $"\"{appPath}\" {TrayArgument}");
            else
                key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        // Turned on here after being turned off in Task Manager: drop that "off", or Windows would
        // still skip the entry while Swivurl shows it as on.
        if (enabled && IsDisabledByUser())
        {
            using var approved = root.OpenSubKey(approvedKeyPath, writable: true);
            approved?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }

    /// <summary>Where Task Manager's Startup apps page records entries the user turned off.</summary>
    public const string ApprovedKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    /// <summary>
    /// True when the user turned Swivurl off in Task Manager (or Settings → Apps → Startup). The entry
    /// stays in the Run key then, but Windows skips it.
    /// </summary>
    public bool IsDisabledByUser()
    {
        using var key = root.OpenSubKey(approvedKeyPath);
        // The first byte is 2 (or another even value) when allowed, odd when turned off.
        return key?.GetValue(ValueName) is byte[] { Length: > 0 } state && (state[0] & 1) == 1;
    }
}
