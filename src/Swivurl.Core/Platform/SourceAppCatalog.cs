using System.Diagnostics;
using Swivurl.Core.Models;

namespace Swivurl.Core.Platform;

/// <summary>An app a link can come from, as offered when choosing apps for a rule.</summary>
/// <param name="Name">Lower-case process name without ".exe": what rules store and match.</param>
/// <param name="ExePath">Full path when the app is running, for its icon; null otherwise.</param>
/// <param name="Links">Links that came from it, according to the history.</param>
public sealed record SourceAppInfo(string Name, string DisplayName, string? ExePath, bool Running, int Links);

/// <summary>Suggestions for the "from apps" field: apps that sent links before, and apps open now.</summary>
public static class SourceAppCatalog
{
    /// <summary>
    /// Apps links came from come first, most links first; then apps that are open, by name.
    /// Relay processes (Explorer, shells, Swivurl itself) and browsers are left out.
    /// </summary>
    public static List<SourceAppInfo> Suggest(
        IEnumerable<HistoryEntry> history,
        IEnumerable<(string Name, string? ExePath)> running,
        IEnumerable<string>? exclude = null)
    {
        var skip = new HashSet<string>(exclude?.Select(Normalize) ?? [], StringComparer.OrdinalIgnoreCase);

        var links = history
            .Where(h => !string.IsNullOrWhiteSpace(h.SourceApp))
            .GroupBy(h => Normalize(h.SourceApp!))
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        var paths = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, path) in running)
        {
            string key = Normalize(name);
            if (key.Length > 0 && (!paths.TryGetValue(key, out var known) || known is null))
                paths[key] = path;
        }

        return links.Keys.Union(paths.Keys, StringComparer.OrdinalIgnoreCase)
            .Where(n => n.Length > 0 && !skip.Contains(n) && !SourceAppDetector.IsRelay(n) && !IsBrowser(n))
            .Select(n => new SourceAppInfo(
                n,
                SourceAppDetector.FriendlyName(n),
                paths.GetValueOrDefault(n),
                paths.ContainsKey(n),
                links.GetValueOrDefault(n)))
            .OrderByDescending(a => a.Links)
            .ThenBy(a => a.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Processes with a visible main window, with their executable path where Windows gives it.</summary>
    public static List<(string Name, string? ExePath)> RunningWindowApps()
    {
        var result = new List<(string, string?)>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (p.Id == Environment.ProcessId || p.MainWindowHandle == 0 || string.IsNullOrEmpty(p.MainWindowTitle))
                        continue;
                    string? path = null;
                    try { path = p.MainModule?.FileName; }
                    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
                    result.Add((p.ProcessName, path));
                }
                catch (InvalidOperationException) { } // exited while we looked
            }
        }
        return result;
    }

    /// <summary>"Slack.exe", " slack " → "slack".</summary>
    public static string Normalize(string name)
    {
        string n = name.Trim().ToLowerInvariant();
        return n.EndsWith(".exe", StringComparison.Ordinal) ? n[..^4] : n;
    }

    // Links rarely start in a browser, and a rule "from Chrome" is almost never what is meant.
    private static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "msedge", "firefox", "brave", "opera", "opera_gx", "vivaldi", "arc", "zen", "librewolf",
        "waterfox", "thorium", "chromium", "iexplore",
    };

    private static bool IsBrowser(string name) => Browsers.Contains(name);
}
