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

        // Some browsers (portable builds, some Store installs) only list themselves for Default apps.
        foreach (var view in views)
            foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
                ScanRegisteredApplications(hive, view, found, seen);

        return found;
    }

    /// <summary>
    /// RegisteredApplications → Capabilities → URLAssociations\https → its ProgId's open command. A Store
    /// (MSIX) app whose ProgId has no command can only be started by Windows, not with a link and
    /// switches, so it is left for the user to add by hand.
    /// </summary>
    private static void ScanRegisteredApplications(RegistryHive hive, RegistryView view, List<BrowserEntry> found, HashSet<string> seen)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var registered = root.OpenSubKey(@"SOFTWARE\RegisteredApplications");
            if (registered is null)
                return;
            using var classes = RegistryKey.OpenBaseKey(RegistryHive.ClassesRoot, view);

            foreach (var appName in registered.GetValueNames())
            {
                if (registered.GetValue(appName) is not string capabilitiesPath || capabilitiesPath.Length == 0)
                    continue;
                using var capabilities = root.OpenSubKey(capabilitiesPath);
                using var urls = capabilities?.OpenSubKey("URLAssociations");
                if (urls?.GetValue("https") is not string progId || progId.Length == 0 ||
                    progId.Equals("SwivurlURL", StringComparison.OrdinalIgnoreCase))
                    continue;

                using var command = classes.OpenSubKey($@"{progId}\shell\open\command");
                if (command?.GetValue(null) is not string cmd)
                    continue;
                string? exe = ExecutableFromCommand(cmd);
                if (exe is null || !File.Exists(exe) || IsIgnored(exe) || !seen.Add(exe))
                    continue;

                string name = capabilities?.GetValue("ApplicationName") is string n && n.Length > 0 && !n.StartsWith('@') ? n : appName;
                found.Add(new BrowserEntry { Id = StableId(exe), Name = name, ExecutablePath = exe });
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            Log.Warn($"Could not scan registered applications in {hive}/{view}: {ex.Message}");
        }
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

    // Internet Explorer is still registered on Windows 10/11 but only redirects to Edge; Swivurl itself
    // and the BrowserPicker it replaces pass links on rather than showing them.
    internal static bool IsIgnored(string exe) =>
        Path.GetFileName(exe) is var file &&
        (file.Equals("iexplore.exe", StringComparison.OrdinalIgnoreCase) ||
         file.Equals("Swivurl.exe", StringComparison.OrdinalIgnoreCase) ||
         file.Equals("Swivurl.App.exe", StringComparison.OrdinalIgnoreCase) ||
         file.Equals("BrowserPicker.exe", StringComparison.OrdinalIgnoreCase));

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

    /// <summary>
    /// The same browser gets the same id on every machine, so synced or imported rules keep working.
    /// Beta, Dev, Canary and Nightly share the stable channel's file name (chrome.exe, firefox.exe), so
    /// their install folder adds the channel. The stable channel keeps the id earlier versions gave it.
    /// </summary>
    internal static string StableId(string exePath)
    {
        string key = Path.GetFileName(exePath).ToLowerInvariant();
        if (Channel(exePath) is { } channel)
            key += "|" + channel;
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key));
        return "b-" + Convert.ToHexStringLower(bytes, 0, 6);
    }

    // "gx": Opera GX is opera.exe too, in "Opera GX" next to "Opera". "esr": Firefox ESR installed beside Firefox.
    private static readonly string[] Channels = ["beta", "dev", "canary", "sxs", "nightly", "developer", "gx", "esr"];

    /// <summary>"beta" for ...\Google\Chrome Beta\Application\chrome.exe, null for the stable channel.</summary>
    internal static string? Channel(string exePath)
    {
        string? dir = Path.GetDirectoryName(exePath);
        if (dir is not null && Path.GetFileName(dir).Equals("Application", StringComparison.OrdinalIgnoreCase))
            dir = Path.GetDirectoryName(dir);
        string folder = dir is null ? "" : Path.GetFileName(dir);
        foreach (var word in folder.Split([' ', '-', '_', '.'], StringSplitOptions.RemoveEmptyEntries))
            if (Channels.Contains(word, StringComparer.OrdinalIgnoreCase))
                return word.ToLowerInvariant() == "sxs" ? "canary" : word.ToLowerInvariant();
        return null;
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

            // Same browser, new place (another machine, or installed per-user instead of for everyone): move
            // the saved entry and its profiles there, so rules that point at it keep working.
            if (saved.FirstOrDefault(s => s.Id == d.Id && !s.IsCustom && !s.IsInstalled && s.Profile is null) is { } moved)
            {
                string oldPath = moved.ExecutablePath;
                foreach (var entry in saved.Where(s => s.ExecutablePath.Equals(oldPath, StringComparison.OrdinalIgnoreCase)))
                {
                    entry.ExecutablePath = d.ExecutablePath;
                    entry.IsInstalled = true;
                }
                savedPaths.Add(d.ExecutablePath);
                changed = true;
                continue;
            }

            if (saved.Any(s => s.Id == d.Id))
                d.Id = Guid.NewGuid().ToString("N");
            saved.Add(d);
            changed = true;
        }
        return changed;
    }
}
