using System.Diagnostics;
using System.Runtime.InteropServices;
using Swivurl.Core.Diagnostics;

namespace Swivurl.Core.Platform;

/// <summary>
/// Finds the app a link was clicked in. Must run in the process Windows started for the link
/// (the launcher), because only that process has the clicking app as its parent.
/// </summary>
public static class SourceAppDetector
{
    // Processes that only relay the click; the real source is then the foreground window.
    private static readonly HashSet<string> Relays = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "svchost", "openwith", "sihost", "runtimebroker", "shellexperiencehost",
        "applicationframehost", "dllhost", "cmd", "powershell", "pwsh", "conhost", "windowsterminal",
        "swivurl", "swivurl.app", "browserpicker",
    };

    /// <summary>True for processes that only pass a click along and are never a link's real source.</summary>
    public static bool IsRelay(string processName) => Relays.Contains(processName);

    /// <summary>Lower-case process name without ".exe", or null when unknown.</summary>
    public static string? Detect()
    {
        try
        {
            using var self = Process.GetCurrentProcess();
            if (TryGetParent(self) is { } parent)
            {
                using (parent)
                {
                    if (!Relays.Contains(parent.ProcessName))
                        return parent.ProcessName.ToLowerInvariant();
                }
            }
            return ForegroundProcessName();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException)
        {
            Log.Warn($"Source app detection failed: {ex.Message}");
            return null;
        }
    }

    private static Process? TryGetParent(Process self)
    {
        int status = NativeMethods.NtQueryInformationProcess(self.Handle, 0, out var info,
            Marshal.SizeOf<NativeMethods.PROCESS_BASIC_INFORMATION>(), out _);
        if (status != 0)
            return null;

        int parentId = (int)info.InheritedFromUniqueProcessId;
        try
        {
            var parent = Process.GetProcessById(parentId);
            // Process IDs are reused: a "parent" that started after us is an unrelated process.
            if (parent.StartTime > self.StartTime)
            {
                parent.Dispose();
                return null;
            }
            return parent;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null; // the parent already exited
        }
    }

    private static string? ForegroundProcessName()
    {
        nint hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == 0)
            return null;
        NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0 || pid == Environment.ProcessId)
            return null;
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return Relays.Contains(p.ProcessName) ? null : p.ProcessName.ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    public static string FriendlyName(string processName) => processName.ToLowerInvariant() switch
    {
        "slack" => "Slack",
        "teams" or "ms-teams" or "msteams" => "Microsoft Teams",
        "discord" => "Discord",
        "outlook" or "olk" => "Outlook",
        "code" => "VS Code",
        "devenv" => "Visual Studio",
        "telegram" => "Telegram",
        "whatsapp" or "whatsapp.root" => "WhatsApp",
        "notion" => "Notion",
        "thunderbird" => "Thunderbird",
        "spotify" => "Spotify",
        "steam" => "Steam",
        _ => processName.Length > 0 ? char.ToUpperInvariant(processName[0]) + processName[1..] : processName,
    };
}
