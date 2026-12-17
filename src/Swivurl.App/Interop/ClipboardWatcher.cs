using System.Runtime.InteropServices;
using Swivurl.Core.Diagnostics;

namespace Swivurl.App.Interop;

/// <summary>
/// Tells the app when text is copied, with the name of the app that copied it. Uses a message-only
/// window registered with AddClipboardFormatListener (created on the UI thread, so WinUI's loop pumps
/// it). Copies that ask not to be watched (password managers mark theirs) and copies made by Swivurl
/// itself are not reported, and nothing is read while <see cref="IsEnabled"/> says no.
/// </summary>
internal sealed unsafe partial class ClipboardWatcher : IDisposable
{
    private const string WindowClass = "Swivurl.ClipboardWindow";
    private const uint WM_CLIPBOARDUPDATE = 0x031D;
    private const uint CF_UNICODETEXT = 13;
    private static readonly nint HWND_MESSAGE = -3;

    private static ClipboardWatcher? s_current;
    private static bool s_classRegistered;

    private readonly nint _hwnd;
    private readonly Microsoft.UI.Dispatching.DispatcherQueue _dispatcher;
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _settle;
    private readonly uint _excludeFormat, _historyFormat, _ignoreFormat;
    private uint _lastSequence;
    private int _attempts;
    private bool _disposed;

    /// <summary>Text that was copied, and the process name of the app that copied it (may be null).</summary>
    public event Action<string, string?>? TextCopied;

    /// <summary>Read on every copy: while false the clipboard is not read at all.</summary>
    public Func<bool> IsEnabled { get; set; } = () => false;

    public ClipboardWatcher()
    {
        _dispatcher = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread()
            ?? throw new InvalidOperationException("The clipboard watcher must be created on the UI thread.");
        nint instance = Win32.GetModuleHandleW(null);
        if (!s_classRegistered)
        {
            fixed (char* cls = WindowClass)
            {
                var wc = new Win32.WNDCLASSEXW
                {
                    cbSize = (uint)sizeof(Win32.WNDCLASSEXW),
                    lpfnWndProc = &WndProc,
                    hInstance = instance,
                    lpszClassName = cls,
                };
                if (Win32.RegisterClassExW(&wc) == 0)
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError(), "RegisterClassEx failed");
            }
            s_classRegistered = true;
        }

        _hwnd = Win32.CreateWindowExW(0, WindowClass, "Swivurl clipboard", 0, 0, 0, 0, 0, HWND_MESSAGE, 0, instance, 0);
        if (_hwnd == 0)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError(), "CreateWindowEx failed");
        s_current = this;
        if (!AddClipboardFormatListener(_hwnd))
            Log.Warn($"Clipboard listener unavailable ({Marshal.GetLastPInvokeError()})");

        // Formats other apps put next to their text: password managers and Windows' own conventions.
        _excludeFormat = RegisterClipboardFormatW("ExcludeClipboardContentFromMonitorProcessing");
        _historyFormat = RegisterClipboardFormatW("CanIncludeInClipboardHistory");
        _ignoreFormat = RegisterClipboardFormatW("Clipboard Viewer Ignore");

        // Apps often write the clipboard several times for one copy, and keep it open while they do:
        // read once things settle.
        _settle = _dispatcher.CreateTimer();
        _settle.Interval = TimeSpan.FromMilliseconds(80);
        _settle.IsRepeating = false;
        _settle.Tick += (_, _) => Read();
    }

    private void OnUpdate()
    {
        if (_disposed || !IsEnabled())
            return;
        _attempts = 0;
        _settle.Stop();
        _settle.Start();
    }

    private void Read()
    {
        if (_disposed || !IsEnabled())
            return;

        uint sequence = GetClipboardSequenceNumber();
        if (sequence == _lastSequence)
            return;

        if (IsFormatAvailable(_excludeFormat) || IsFormatAvailable(_ignoreFormat) || !IsFormatAvailable(CF_UNICODETEXT))
        {
            _lastSequence = sequence;
            return;
        }

        string? owner = OwnerProcess(out bool ours);
        if (ours)
        {
            _lastSequence = sequence; // Swivurl's own "Copy link"
            return;
        }

        if (!OpenClipboard(_hwnd))
        {
            // Another app still has it open: try again shortly, a few times.
            if (++_attempts <= 5)
                _settle.Start();
            return;
        }

        string? text = null;
        try
        {
            if (IsFormatAvailable(_historyFormat) && ReadDword(_historyFormat) == 0)
            {
                _lastSequence = sequence; // "keep out of clipboard history": a secret
                return;
            }
            text = ReadText();
        }
        finally
        {
            CloseClipboard();
        }

        _lastSequence = sequence;
        if (text is not null)
            TextCopied?.Invoke(text, owner);
    }

    private static bool IsFormatAvailable(uint format) => format != 0 && IsClipboardFormatAvailable(format);

    private static uint? ReadDword(uint format)
    {
        nint data = GetClipboardData(format);
        if (data == 0 || GlobalSize(data) < 4)
            return null;
        nint p = GlobalLock(data);
        if (p == 0)
            return null;
        try { return *(uint*)p; }
        finally { GlobalUnlock(data); }
    }

    private static string? ReadText()
    {
        nint data = GetClipboardData(CF_UNICODETEXT);
        if (data == 0)
            return null;
        nint p = GlobalLock(data);
        if (p == 0)
            return null;
        try
        {
            // Bounded by the block's size: the text is not trusted to be terminated.
            int chars = (int)Math.Min((long)GlobalSize(data) / 2, 1 << 16);
            var span = new ReadOnlySpan<char>((void*)p, chars);
            int end = span.IndexOf('\0');
            return new string(end < 0 ? span : span[..end]);
        }
        finally
        {
            GlobalUnlock(data);
        }
    }

    private static string? OwnerProcess(out bool ours)
    {
        ours = false;
        nint owner = GetClipboardOwner();
        if (owner == 0 || GetWindowThreadProcessId(owner, out uint pid) == 0)
            return null;
        if (pid == (uint)Environment.ProcessId)
        {
            ours = true;
            return null;
        }
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById((int)pid);
            return process.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        if (msg == WM_CLIPBOARDUPDATE && s_current is { } watcher && watcher._hwnd == hwnd)
        {
            try { watcher.OnUpdate(); }
            catch (Exception ex) { Log.Error("Clipboard update failed", ex); }
            return 0;
        }
        return Win32.DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _settle.Stop();
        RemoveClipboardFormatListener(_hwnd);
        Win32.DestroyWindow(_hwnd);
        if (s_current == this)
            s_current = null;
    }

    [LibraryImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AddClipboardFormatListener(nint hwnd);

    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RemoveClipboardFormatListener(nint hwnd);

    [LibraryImport("user32.dll")]
    private static partial uint GetClipboardSequenceNumber();

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterClipboardFormatW(string name);

    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsClipboardFormatAvailable(uint format);

    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(nint owner);

    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("user32.dll")]
    private static partial nint GetClipboardData(uint format);

    [LibraryImport("user32.dll")]
    private static partial nint GetClipboardOwner();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint hwnd, out uint processId);

    [LibraryImport("kernel32.dll")]
    private static partial nint GlobalLock(nint mem);

    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(nint mem);

    [LibraryImport("kernel32.dll")]
    private static partial nuint GlobalSize(nint mem);
}
