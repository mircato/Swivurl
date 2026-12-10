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
    private const int DWMWA_CAPTION_COLOR = 35;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
    private const uint DWMWA_COLOR_DEFAULT = 0xFFFFFFFF;

    public enum Backdrop { Solid = 1, Mica = 2, Acrylic = 3, MicaAlt = 4 }

    public static void Apply(nint hwnd, bool dark, Backdrop backdrop)
    {
        var margins = new Margins { Top = 1 };
        _ = DwmExtendFrameIntoClientArea(hwnd, ref margins);

        int darkValue = dark ? 1 : 0;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkValue, sizeof(int));

        int type = (int)backdrop;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref type, sizeof(int));

        // SolidBackgroundFillColorBase: #202020 dark, #F3F3F3 light (COLORREF is 0x00BBGGRR).
        uint caption = backdrop == Backdrop.Solid ? (dark ? 0x00202020u : 0x00F3F3F3u) : DWMWA_COLOR_DEFAULT;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref caption, sizeof(uint));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins { public int Left, Right, Top, Bottom; }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmExtendFrameIntoClientArea(nint hwnd, ref Margins margins);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint hwnd, int attribute, ref uint value, int size);
}
