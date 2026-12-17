using System.Runtime.InteropServices;

namespace Swivurl.App.Interop;

/// <summary>
/// Fixes the black 1px line WinUI leaves along the top of windows that extend content into the title
/// bar (microsoft-ui-xaml: "ExtendsContentIntoTitleBar and wrong window top border color").
/// WinUI never paints the topmost client row (it keeps it for the resize border), so it shows black.
/// Extending the DWM frame over that row makes Windows paint it with the same backdrop as the window:
/// Mica/Acrylic from DWM, or the caption color for the solid background.
/// </summary>
internal static partial class WindowFrame
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD_BUILDS = 19;
    private const int DWMWA_CAPTION_COLOR = 35;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
    private const uint DWMWA_COLOR_DEFAULT = 0xFFFFFFFF;

    public enum Backdrop { Solid = 1, Mica = 2, Acrylic = 3, MicaAlt = 4 }

    public static void Apply(nint hwnd, bool dark, Backdrop backdrop)
    {
        var margins = new Margins { Top = 1 };
        _ = DwmExtendFrameIntoClientArea(hwnd, ref margins);

        int darkValue = dark ? 1 : 0;
        // Windows 10 before 20H1 knew the dark title bar as attribute 19.
        int darkAttribute = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041) ? DWMWA_USE_IMMERSIVE_DARK_MODE : DWMWA_USE_IMMERSIVE_DARK_MODE_OLD_BUILDS;
        _ = DwmSetWindowAttribute(hwnd, darkAttribute, ref darkValue, sizeof(int));

        // The backdrop and caption colour attributes exist from Windows 11 (build 22000); Windows 10 keeps its plain frame.
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            return;

        int type = (int)backdrop;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref type, sizeof(int));

        // SolidBackgroundFillColorBase: #202020 dark, #F3F3F3 light (COLORREF is 0x00BBGGRR).
        uint caption = backdrop == Backdrop.Solid ? (dark ? 0x00202020u : 0x00F3F3F3u) : DWMWA_COLOR_DEFAULT;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref caption, sizeof(uint));
    }

    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_LAYOUTRTL = 0x00400000;

    /// <summary>
    /// Mirrors the window frame for right-to-left languages, so the minimize, maximize and close buttons
    /// sit on the left as in every other Arabic window.
    /// </summary>
    public static void SetRightToLeft(nint hwnd, bool rtl)
    {
        long style = GetWindowLongPtrW(hwnd, GWL_EXSTYLE);
        long wanted = rtl ? style | WS_EX_LAYOUTRTL : style & ~WS_EX_LAYOUTRTL;
        if (wanted == style)
            return;
        _ = SetWindowLongPtrW(hwnd, GWL_EXSTYLE, (nint)wanted);
        // Redraw the frame now; otherwise the caption buttons stay where they were until the window resizes.
        const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_FRAMECHANGED = 0x20;
        _ = SetWindowPos(hwnd, 0, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindowLongPtrW(nint hwnd, int index);

    [LibraryImport("user32.dll")]
    private static partial nint SetWindowLongPtrW(nint hwnd, int index, nint value);

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins { public int Left, Right, Top, Bottom; }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmExtendFrameIntoClientArea(nint hwnd, ref Margins margins);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint hwnd, int attribute, ref uint value, int size);
}
