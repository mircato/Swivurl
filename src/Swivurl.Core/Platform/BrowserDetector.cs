using Microsoft.Win32;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Models;

namespace Swivurl.Core.Platform;

public static class BrowserDetector
{
    /// <summary>
    /// Reads the registry keys Windows itself uses for Settings › Default apps, in both registry views
    /// (32-bit browsers register under WOW6432Node) and for both machine-wide and per-user installs.
    /// </summary>
    public static List<BrowserEntry> Detect()
    {
        var found = new List<BrowserEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        RegistryView[] views = Environment.Is64BitOperatingSystem ? [RegistryView.Registry64, RegistryView.Registry32] : [RegistryView.Default];
        foreach (var view in views)
            foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
                Scan(hive, view, found, seen);

        return found;
    }

    private static void Scan(RegistryHive hive, RegistryView view, List<BrowserEntry> found, HashSet<string> seen)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var clients = root.OpenSubKey(@"SOFTWARE\Clients\StartMenuInternet");
            if (clients is null)
                return;

            foreach (var keyName in clients.GetSubKeyNames())
            {
                if (keyName.Equals(BrowserRegistration.ClientKeyName, StringComparison.OrdinalIgnoreCase) ||
                    keyName.Equals("BrowserPicker", StringComparison.OrdinalIgnoreCase))
                    continue;

                using var key = clients.OpenSubKey(keyName);
                using var command = key?.OpenSubKey(@"shell\open\command");
                if (command?.GetValue(null) is not string cmd)
                    continue;

                string? exe = ExecutableFromCommand(cmd);
                if (exe is null || !File.Exists(exe) || IsIgnored(exe) || !seen.Add(exe))
                    continue;

                string name = key?.GetValue(null) as string is { Length: > 0 } n ? n : keyName;
                found.Add(new BrowserEntry { Id = StableId(exe), Name = name, ExecutablePath = exe });
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            Log.Warn($"Could not scan {hive}/{view}: {ex.Message}");
        }
    }

    // Internet Explorer is still registered on Windows 10/11 but only redirects to Edge.
    internal static bool IsIgnored(string exe) =>
        Path.GetFileName(exe).Equals("iexplore.exe", StringComparison.OrdinalIgnoreCase) ||
        Path.GetFileName(exe).Equals("Swivurl.exe", StringComparison.OrdinalIgnoreCase);

    internal static string? ExecutableFromCommand(string command)
    {
        command = Environment.ExpandEnvironmentVariables(command.Trim());
        string path;
        if (command.StartsWith('"'))
        {
            int end = command.IndexOf('"', 1);
            path = end > 0 ? command[1..end] : command.Trim('"');
        }
        else
        {
            // Malformed unquoted path with spaces: take the longest prefix that exists on disk.
            path = command;
            for (int i = command.Length; i > 0; i--)
            {
                if (i < command.Length && !char.IsWhiteSpace(command[i]))
                    continue;
                if (File.Exists(command[..i].Trim()))
                {
                    path = command[..i].Trim();
                    break;
                }
            }
        }

        try { return Path.GetFullPath(path); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
    }

    /// <summary>The same browser gets the same id on every machine, so synced or imported rules keep working.</summary>
    internal static string StableId(string exePath)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFileName(exePath).ToLowerInvariant()));
        return "b-" + Convert.ToHexStringLower(bytes, 0, 6);
    }

    /// <summary>
    /// Folds freshly detected browsers into the saved list: new ones are appended, missing ones are
    /// marked not installed (not deleted, so their rules survive a reinstall), and the user's order,
    /// names and settings are kept. Returns true when something changed.
    /// </summary>
    public static bool Merge(List<BrowserEntry> saved, IReadOnlyList<BrowserEntry> detected)
    {
        bool changed = false;
        var detectedByPath = detected.ToDictionary(b => b.ExecutablePath, StringComparer.OrdinalIgnoreCase);

        foreach (var entry in saved)
        {
            bool installed = entry.IsCustom ? File.Exists(entry.ExecutablePath) : detectedByPath.ContainsKey(entry.ExecutablePath) || File.Exists(entry.ExecutablePath);
            if (entry.IsInstalled != installed)
            {
                entry.IsInstalled = installed;
                changed = true;
            }
        }

        var savedPaths = new HashSet<string>(saved.Where(b => b.Profile is null).Select(b => b.ExecutablePath), StringComparer.OrdinalIgnoreCase);
        foreach (var d in detected)
        {
            if (savedPaths.Contains(d.ExecutablePath))
                continue;
            if (saved.Any(s => s.Id == d.Id))
                d.Id = Guid.NewGuid().ToString("N");
            saved.Add(d);
            changed = true;
        }
        return changed;
    }
}
