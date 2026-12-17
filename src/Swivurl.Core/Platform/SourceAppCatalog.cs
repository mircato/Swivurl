using Swivurl.Core.Models;

namespace Swivurl.Core.Platform;

/// <summary>An app a link can come from, as offered when choosing apps for a rule.</summary>
/// <param name="Name">Lower-case process name without ".exe": what rules store and match.</param>
/// <param name="ExePath">Full path when the app is running, for its icon; null otherwise.</param>
/// <param name="Links">Links that came from it, according to the history.</param>
public sealed record SourceAppInfo(string Name, string DisplayName, string? ExePath, bool Running, int Links);

/// <summary>Suggestions for the "from apps" field: apps that sent links before, and apps open now.</summary>
public static partial class SourceAppCatalog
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

    /// <summary>
    /// Apps with a visible, titled top-level window, with their executable path. One pass over the windows
    /// instead of asking every process for its main window, which enumerated all windows once per process.
    /// </summary>
    public static unsafe List<(string Name, string? ExePath)> RunningWindowApps()
    {
        var pids = new HashSet<uint>();
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(pids);
        try
        {
            EnumWindows(&CollectWindow, System.Runtime.InteropServices.GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }

        var result = new List<(string, string?)>();
        foreach (uint pid in pids)
        {
            if (pid == Environment.ProcessId || SourceAppDetector.ImagePathOf((int)pid) is not { } path)
                continue;
            result.Add((Path.GetFileNameWithoutExtension(path), path));
        }
        return result;
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static int CollectWindow(nint hwnd, nint state)
    {
        // Called by Windows: an exception escaping here would end the process on the spot, unlogged.
        try
        {
            if (IsWindowVisible(hwnd) != 0 && GetWindow(hwnd, GwOwner) == 0 && GetWindowTextLengthW(hwnd) > 0)
            {
                GetWindowThreadProcessId(hwnd, out uint pid);
                // A Store app's window is a frame owned by ApplicationFrameHost; the app is the process inside it.
                if (SourceAppDetector.StoreAppPid(hwnd) is var app and not 0)
                    pid = app;
                if (pid != 0 && System.Runtime.InteropServices.GCHandle.FromIntPtr(state).Target is HashSet<uint> pids)
                    pids.Add(pid);
            }
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Warn($"Could not look at a window: {ex.Message}");
        }
        return 1; // keep going
    }

    private const uint GwOwner = 4;

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    private static unsafe partial int EnumWindows(delegate* unmanaged[Stdcall]<nint, nint, int> callback, nint state);

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    private static partial int IsWindowVisible(nint hwnd);

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint hwnd, uint cmd);

    [System.Runtime.InteropServices.LibraryImport("user32.dll", EntryPoint = "GetWindowTextLengthW")]
    private static partial int GetWindowTextLengthW(nint hwnd);

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint hwnd, out uint pid);

    /// <summary>"Slack.exe", " slack " → "slack".</summary>
    public static string Normalize(string name)
    {
        string n = name.Trim().ToLowerInvariant();
        return n.EndsWith(".exe", StringComparison.Ordinal) ? n[..^4] : n;
    }

    // Links rarely start in a browser, and a rule "from Chrome" is almost never what is meant. The list
    // is the one Swivurl launches browsers by, plus names that only appear as running processes.
    private static readonly HashSet<string> OtherBrowserProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "opera_gx", "iexplore",
    };

    private static bool IsBrowser(string name) => Launching.BrowserKind.IsKnownName(name) || OtherBrowserProcesses.Contains(name);
}
