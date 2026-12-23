using System.Runtime.InteropServices;
using Swivurl.App.Services;
using Swivurl.Core.Diagnostics;
using static Swivurl.App.Interop.Win32;

namespace Swivurl.App.Interop;

/// <summary>
/// Notification-area icon using Shell_NotifyIcon directly. It owns a hidden window (created on the UI
/// thread, so its messages are pumped by WinUI's loop) and re-adds itself when Explorer restarts.
/// </summary>
internal sealed unsafe class TrayIcon : IDisposable
{
    private const uint CallbackMessage = WM_APP + 1;
    private const uint IdOpen = 1, IdExit = 2, IdSettings = 3, IdUpdate = 4;
    private const string WindowClass = "Swivurl.TrayWindow";

    private static TrayIcon? s_current;
    private static bool s_classRegistered;

    private readonly string _tooltip;
    private readonly nint _hwnd;
    private readonly nint _icon;
    private readonly nint _largeIcon; // for notifications, which show the icon large
    private readonly uint _taskbarCreated;
    private readonly Microsoft.UI.Dispatching.DispatcherQueue _dispatcher;
    private bool _disposed;

    public event Action? OpenRequested;
    public event Action? SettingsRequested;
    public event Action? ExitRequested;
    public event Action? UpdateRequested;

    /// <summary>Menu text for an available update; null hides the item.</summary>
    public string? UpdateLabel { get; set; }

    /// <summary>Whether the menu is drawn dark: the theme chosen in Swivurl, read when the menu opens.</summary>
    public Func<bool>? IsDark { get; set; }

    /// <param name="prepare">Called with the hidden window before its icon is added.</param>
    public TrayIcon(string iconPath, string tooltip, Action<nint>? prepare = null)
    {
        _tooltip = tooltip;
        _dispatcher = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread()
            ?? throw new InvalidOperationException("The tray icon must be created on the UI thread.");
        nint instance = GetModuleHandleW(null);

        if (!s_classRegistered)
        {
            fixed (char* cls = WindowClass)
            {
                var wc = new WNDCLASSEXW
                {
                    cbSize = (uint)sizeof(WNDCLASSEXW),
                    lpfnWndProc = &WndProc,
                    hInstance = instance,
                    lpszClassName = cls,
                };
                if (RegisterClassExW(&wc) == 0)
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError(), "RegisterClassEx failed");
            }
            s_classRegistered = true;
        }

        // A real (never shown) top-level window: message-only windows do not get "TaskbarCreated".
        _hwnd = CreateWindowExW(0, WindowClass, "Swivurl tray", 0, 0, 0, 0, 0, 0, 0, instance, 0);
        if (_hwnd == 0)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError(), "CreateWindowEx failed");

        _icon = LoadImageW(0, iconPath, 1 /* IMAGE_ICON */, GetSystemMetrics(49), GetSystemMetrics(50), 0x10 /* LR_LOADFROMFILE */);
        _largeIcon = LoadImageW(0, iconPath, 1 /* IMAGE_ICON */, GetSystemMetrics(11), GetSystemMetrics(12), 0x10 /* LR_LOADFROMFILE */);
        _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
        s_current = this;
        prepare?.Invoke(_hwnd);
        Add();
    }

    private void Add()
    {
        var data = NewData();
        data.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP;
        data.uCallbackMessage = CallbackMessage;
        data.hIcon = _icon;
        var tip = _tooltip.AsSpan(0, Math.Min(_tooltip.Length, 127));
        tip.CopyTo(new Span<char>(data.szTip, 128));
        if (!Shell_NotifyIcon(NIM_ADD, &data))
            Log.Warn("Shell_NotifyIcon(NIM_ADD) failed");
    }

    /// <summary>A Windows notification from the tray icon; clicking it raises <see cref="UpdateRequested"/>.</summary>
    public void ShowBalloon(string title, string text)
    {
        var data = NewData();
        data.uFlags = NIF_INFO;
        // The small tray icon, stretched in the notification, looks blurred: give it the large one.
        data.dwInfoFlags = _largeIcon != 0 ? NIIF_USER | NIIF_LARGE_ICON : NIIF_USER;
        data.hBalloonIcon = _largeIcon != 0 ? _largeIcon : _icon;
        title.AsSpan(0, Math.Min(title.Length, 63)).CopyTo(new Span<char>(data.szInfoTitle, 64));
        text.AsSpan(0, Math.Min(text.Length, 255)).CopyTo(new Span<char>(data.szInfo, 256));
        if (!Shell_NotifyIcon(NIM_MODIFY, &data))
            Log.Warn("Shell_NotifyIcon(NIM_MODIFY) for a notification failed");
    }

    private NOTIFYICONDATAW NewData() => new() { cbSize = (uint)sizeof(NOTIFYICONDATAW), hWnd = _hwnd, uID = 1 };

    private void ShowMenu()
    {
        nint menu = CreatePopupMenu();
        try
        {
            if (UpdateLabel is not null)
            {
                AppendMenuW(menu, MF_STRING, IdUpdate, UpdateLabel);
                AppendMenuW(menu, MF_SEPARATOR, 0, null);
            }
            AppendMenuW(menu, MF_STRING, IdOpen, Strings.TrayOpen);
            AppendMenuW(menu, MF_STRING, IdSettings, Strings.TraySettings);
            AppendMenuW(menu, MF_SEPARATOR, 0, null);
            AppendMenuW(menu, MF_STRING, IdExit, Strings.TrayExit);

            ApplyMenuTheme();
            GetCursorPos(out var pt);
            SetForegroundWindow(_hwnd); // required, or the menu will not close when clicking elsewhere
            uint flags = TPM_RETURNCMD | TPM_RIGHTBUTTON | (Strings.IsRightToLeft ? TPM_LAYOUTRTL : 0);
            int command = TrackPopupMenu(menu, flags, pt.X, pt.Y, 0, _hwnd, 0);
            PostMessageW(_hwnd, WM_NULL, 0, 0);

            if (command == IdOpen) Raise(OpenRequested);
            else if (command == IdSettings) Raise(SettingsRequested);
            else if (command == IdExit) Raise(ExitRequested);
            else if (command == IdUpdate) Raise(UpdateRequested);
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    /// <summary>
    /// A plain Win32 menu is always light unless the process asks for dark menus; without this it showed
    /// bright white in dark mode. Undocumented entry points, so any failure just leaves the light menu.
    /// </summary>
    private void ApplyMenuTheme()
    {
        try
        {
            SetPreferredAppMode(IsDark?.Invoke() == true ? 2 : 3);
            FlushMenuThemes();
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        {
        }
    }

    /// <summary>
    /// Runs a handler after the window procedure has returned. Exit destroys this very window, which must
    /// not happen while Windows is still inside a message sent to it.
    /// </summary>
    private void Raise(Action? handler)
    {
        if (handler is not null)
            _dispatcher.TryEnqueue(() => handler());
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        try
        {
            var tray = s_current;
            if (tray is not null && hwnd == tray._hwnd)
            {
                if (msg == CallbackMessage)
                {
                    switch ((uint)lParam)
                    {
                        case WM_LBUTTONUP: tray.Raise(tray.OpenRequested); return 0;
                        case WM_RBUTTONUP: tray.ShowMenu(); return 0;
                        case NIN_BALLOONUSERCLICK: tray.Raise(tray.UpdateRequested); return 0;
                    }
                }
                else if (msg == tray._taskbarCreated)
                {
                    tray.Add(); // Explorer restarted
                    return 0;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("Tray message failed", ex); // exceptions must not cross into native code
        }
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        var data = NewData();
        Shell_NotifyIcon(NIM_DELETE, &data);
        DestroyWindow(_hwnd);
        if (_icon != 0) DestroyIcon(_icon);
        if (_largeIcon != 0) DestroyIcon(_largeIcon);
        if (s_current == this) s_current = null;
    }
}
