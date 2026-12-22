using System.Runtime.InteropServices;
using Swivurl.Core.Localization;

namespace Swivurl.Core.Platform;

/// <summary>Message boxes for the small executables (launcher, setup) that have no UI framework.</summary>
public static partial class NativeDialog
{
    private const uint MB_OKCANCEL = 0x1, MB_ICONERROR = 0x10, MB_ICONQUESTION = 0x20, MB_ICONINFORMATION = 0x40;
    private const uint MB_RTLREADING = 0x2000, MB_RIGHT = 0x80000, MB_SETFOREGROUND = 0x10000;

    /// <summary>The language chosen in Swivurl's settings, once they are loaded; else Windows' language.</summary>
    public static string? Language { get; set; }

    private static UiLanguage Current => UiLanguages.Resolve(Language, WindowsLanguage());

    public static string T(string en, string ar)
    {
        var language = Current;
        return language == UiLanguages.Arabic ? ar : DialogTexts.Find(language.Code, en) ?? en;
    }

    /// <summary>For texts with values in them; translations are looked up by the shape, such as "Install Swivurl {0}?".</summary>
    public static string T(TextFormat en, TextFormat ar)
    {
        var language = Current;
        if (language == UiLanguages.Arabic) return ar.ToString();
        return DialogTexts.Find(language.Code, en.Shape) is { } text ? en.Fill(text, null) : en.ToString();
    }

    /// <summary>
    /// The name of Windows' display language ("de-DE"). Asks Windows because the launcher runs with
    /// invariant globalization (CultureInfo reports nothing there).
    /// </summary>
    private static unsafe string WindowsLanguage()
    {
        const int max = 85; // LOCALE_NAME_MAX_LENGTH
        char* name = stackalloc char[max];
        int length = LCIDToLocaleName(GetUserDefaultUILanguage(), name, max, 0);
        return length > 1 ? new string(name, 0, length - 1) : "en";
    }

    public static bool Confirm(string text) => Show(text, MB_OKCANCEL | MB_ICONQUESTION) == 1;
    public static void Info(string text) => Show(text, MB_ICONINFORMATION);
    public static void Error(string text) => Show(text, MB_ICONERROR);

    private static int Show(string text, uint type)
    {
        if (Environment.GetEnvironmentVariable("SWIVURL_NO_DIALOGS") == "1")
            return 1;
        if (Current.RightToLeft)
            type |= MB_RTLREADING | MB_RIGHT;
        return MessageBoxW(0, text, "Swivurl", type | MB_SETFOREGROUND);
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBoxW(nint hWnd, string text, string caption, uint type);

    [LibraryImport("kernel32.dll")]
    private static partial ushort GetUserDefaultUILanguage();

    [LibraryImport("kernel32.dll")]
    private static unsafe partial int LCIDToLocaleName(uint locale, char* name, int nameLength, uint flags);
}
