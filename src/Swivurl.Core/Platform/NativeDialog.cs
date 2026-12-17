using System.Runtime.InteropServices;

namespace Swivurl.Core.Platform;

/// <summary>Message boxes for the small executables (launcher, setup) that have no UI framework.</summary>
public static partial class NativeDialog
{
    private const uint MB_OKCANCEL = 0x1, MB_ICONERROR = 0x10, MB_ICONQUESTION = 0x20, MB_ICONINFORMATION = 0x40;
    private const uint MB_RTLREADING = 0x2000, MB_RIGHT = 0x80000, MB_SETFOREGROUND = 0x10000;

    /// <summary>
    /// Arabic when Windows' display language is Arabic. Uses the Win32 language id because the launcher
    /// runs with invariant globalization (CultureInfo reports nothing there).
    /// </summary>
    public static bool IsArabic => Language switch
    {
        "ar" => true,
        "en" => false,
        _ => (GetUserDefaultUILanguage() & 0x3FF) == 0x01,
    };

    /// <summary>The language chosen in Swivurl's settings ("ar", "en"), once they are loaded; else Windows' language.</summary>
    public static string? Language { get; set; }

    public static string T(string en, string ar) => IsArabic ? ar : en;

    public static bool Confirm(string text) => Show(text, MB_OKCANCEL | MB_ICONQUESTION) == 1;
    public static void Info(string text) => Show(text, MB_ICONINFORMATION);
    public static void Error(string text) => Show(text, MB_ICONERROR);

    private static int Show(string text, uint type)
    {
        if (Environment.GetEnvironmentVariable("SWIVURL_NO_DIALOGS") == "1")
            return 1;
        if (IsArabic)
            type |= MB_RTLREADING | MB_RIGHT;
        return MessageBoxW(0, text, "Swivurl", type | MB_SETFOREGROUND);
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBoxW(nint hWnd, string text, string caption, uint type);

    [LibraryImport("kernel32.dll")]
    private static partial ushort GetUserDefaultUILanguage();
}
