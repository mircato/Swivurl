using System.Runtime.InteropServices;
using Swivurl.Core.Diagnostics;

namespace Swivurl.Core.Platform;

/// <summary>
/// Finds the app a link was clicked in. Must run in the process Windows started for the link
/// (the launcher), because only that process has the clicking app as its parent.
/// Uses limited-query process handles only: no scan of every process on the system (which is what
/// Process.GetProcessById does), and it works when the clicking app runs as administrator.
/// </summary>
public static partial class SourceAppDetector
{
    // Parts of Windows that only relay the click; the real source is then the window in front.
    private static readonly HashSet<string> ShellRelays = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "svchost", "openwith", "sihost", "runtimebroker", "shellexperiencehost",
        "applicationframehost", "dllhost", "swivurl", "swivurl.app", "browserpicker",
    };

    // Shells an app may start a link through ("cmd /c start ..."): the app is further up the chain.
    private static readonly HashSet<string> CommandRelays = new(StringComparer.OrdinalIgnoreCase)
    {
        "cmd", "powershell", "pwsh", "conhost", "rundll32",
    };

    private const int MaxDepth = 4;

    /// <summary>True for processes that only pass a click along and are never a link's real source.</summary>
    public static bool IsRelay(string processName) => ShellRelays.Contains(processName) || CommandRelays.Contains(processName);

    /// <summary>Lower-case process name without ".exe", or null when unknown.</summary>
    public static string? Detect()
    {
        try
        {
            int pid = Environment.ProcessId;
            long childStart = CreationTime(pid) ?? long.MaxValue;
            for (int depth = 0; depth < MaxDepth; depth++)
            {
                if (ParentOf(pid) is not { } parent)
                    break;
                // Process IDs are reused: a "parent" that started after its child is an unrelated process.
                if (CreationTime(parent) is not { } started || started > childStart || NameOf(parent) is not { } name)
                    break;
                if (ShellRelays.Contains(name))
                    break;
                if (!CommandRelays.Contains(name))
                    return name;
                pid = parent;
                childStart = started;
            }
            return ForegroundProcessName();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException)
        {
            Log.Warn($"Source app detection failed: {ex.Message}");
            return null;
        }
    }

    private static int? ParentOf(int pid)
    {
        nint handle = pid == Environment.ProcessId ? CurrentProcess : OpenProcess(ProcessQueryLimitedInformation, false, (uint)pid);
        if (handle == 0)
            return null;
        try
        {
            int status = NativeMethods.NtQueryInformationProcess(handle, 0, out var info,
                Marshal.SizeOf<NativeMethods.PROCESS_BASIC_INFORMATION>(), out _);
            return status == 0 && info.InheritedFromUniqueProcessId != 0 ? (int)info.InheritedFromUniqueProcessId : null;
        }
        finally
        {
            if (handle != CurrentProcess) CloseHandle(handle);
        }
    }

    private static long? CreationTime(int pid)
    {
        nint handle = OpenProcess(ProcessQueryLimitedInformation, false, (uint)pid);
        if (handle == 0)
            return null;
        try { return GetProcessTimes(handle, out long created, out _, out _, out _) ? created : null; }
        finally { CloseHandle(handle); }
    }

    /// <summary>Lower-case file name without ".exe", like Process.ProcessName.</summary>
    internal static string? NameOf(int pid) =>
        ImagePathOf(pid) is { } path ? Path.GetFileNameWithoutExtension(path).ToLowerInvariant() : null;

    /// <summary>The full path of a process's executable, or null when Windows will not say.</summary>
    internal static string? ImagePathOf(int pid)
    {
        nint handle = OpenProcess(ProcessQueryLimitedInformation, false, (uint)pid);
        if (handle == 0)
            return null;
        try
        {
            Span<char> buffer = stackalloc char[1024];
            int size = buffer.Length;
            unsafe
            {
                fixed (char* p = buffer)
                    if (!QueryFullProcessImageNameW(handle, 0, p, ref size))
                        return null;
            }
            return new string(buffer[..size]);
        }
        finally { CloseHandle(handle); }
    }

    private static string? ForegroundProcessName()
    {
        nint hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == 0)
            return null;
        NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0 || pid == Environment.ProcessId)
            return null;
        string? name = NameOf((int)pid);

        // Store apps (Mail, WhatsApp from the Store) live inside a frame window owned by ApplicationFrameHost.
        // The app's own window is a child of it, in the app's process.
        if (name == "applicationframehost")
            name = StoreAppPid(hwnd) is var appPid and not 0 ? NameOf((int)appPid) : null;
        return name is null || IsRelay(name) ? null : name;
    }

    /// <summary>The process of the Store app shown in an ApplicationFrameHost frame window, or 0.</summary>
    internal static uint StoreAppPid(nint frame)
    {
        nint core = FindWindowExW(frame, 0, "Windows.UI.Core.CoreWindow", null);
        if (core == 0)
            return 0;
        NativeMethods.GetWindowThreadProcessId(core, out uint pid);
        return pid;
    }

    private const uint ProcessQueryLimitedInformation = 0x1000;
    private static readonly nint CurrentProcess = -1;

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint pid);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetProcessTimes(nint process, out long creation, out long exit, out long kernel, out long user);

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool QueryFullProcessImageNameW(nint process, int flags, char* name, ref int size);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowExW(nint parent, nint after, string? className, string? title);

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
