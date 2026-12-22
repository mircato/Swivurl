using System.Runtime.InteropServices;
using Swivurl.Core.Localization;

namespace Swivurl.Core.Platform;

/// <summary>
/// Windows' own dialogs for the small executables (launcher, setup) that have no UI framework: what is left
/// when the app itself cannot show the message (see <see cref="AppDialog"/>).
/// </summary>
public static partial class NativeDialog
{
    private const uint MB_OKCANCEL = 0x1, MB_ICONERROR = 0x10, MB_ICONQUESTION = 0x20, MB_ICONINFORMATION = 0x40;
    private const uint MB_RTLREADING = 0x100000, MB_RIGHT = 0x80000, MB_SETFOREGROUND = 0x10000;

    private const int TDCBF_OK = 0x1, TDCBF_CANCEL = 0x8;
    private const uint TDF_USE_HICON_MAIN = 0x2, TDF_ALLOW_DIALOG_CANCELLATION = 0x8, TDF_RTL_LAYOUT = 0x2000;
    private const int TD_ERROR_ICON = 0xFFFE, TD_INFORMATION_ICON = 0xFFFD;
    private const int IDI_APPLICATION = 32512; // also the number .NET gives the program's own icon

    /// <summary>Tests and scripts: no dialogs at all, every question answered with OK.</summary>
    public static bool IsSilent => Environment.GetEnvironmentVariable("SWIVURL_NO_DIALOGS") == "1";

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
        if (IsSilent)
            return 1;
        if (ShowTaskDialog(text, type) is { } answer)
            return answer;
        if (Current.RightToLeft)
            type |= MB_RTLREADING | MB_RIGHT;
        return MessageBoxW(0, text, "Swivurl", type | MB_SETFOREGROUND);
    }

    /// <summary>The first paragraph is the heading, the rest (null when there is none) the text under it.</summary>
    public static (string Title, string? Details) Split(string text)
    {
        int gap = text.IndexOf("\n\n", StringComparison.Ordinal);
        return gap < 0 ? (text, null) : (text[..gap], text[(gap + 2)..]);
    }

    /// <summary>
    /// The dialog Windows itself uses since Vista, with a heading. Null when it is not available: it needs
    /// version 6 of the common controls, which the executable's manifest asks for.
    /// </summary>
    private static unsafe int? ShowTaskDialog(string text, uint type)
    {
        var (title, details) = Split(text);
        bool question = (type & MB_ICONQUESTION) != 0;
        nint ownIcon = question ? LoadIconW(GetModuleHandleW(0), IDI_APPLICATION) : 0;
        fixed (char* caption = "Swivurl", heading = title, content = details)
        {
            var config = new TASKDIALOGCONFIG
            {
                cbSize = (uint)sizeof(TASKDIALOGCONFIG),
                dwFlags = TDF_ALLOW_DIALOG_CANCELLATION | (Current.RightToLeft ? TDF_RTL_LAYOUT : 0) | (ownIcon != 0 ? TDF_USE_HICON_MAIN : 0),
                dwCommonButtons = question ? TDCBF_OK | TDCBF_CANCEL : TDCBF_OK,
                pszWindowTitle = caption,
                hMainIcon = question ? ownIcon : (type & MB_ICONERROR) != 0 ? TD_ERROR_ICON : TD_INFORMATION_ICON,
                pszMainInstruction = heading,
                pszContent = content,
            };
            try
            {
                return TaskDialogIndirect(&config, out int button, 0, 0) == 0 ? button : null;
            }
            catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
            {
                return null;
            }
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private unsafe struct TASKDIALOGCONFIG
    {
        public uint cbSize;
        public nint hwndParent, hInstance;
        public uint dwFlags;
        public int dwCommonButtons;
        public char* pszWindowTitle;
        public nint hMainIcon;
        public char* pszMainInstruction, pszContent;
        public uint cButtons;
        public nint pButtons;
        public int nDefaultButton;
        public uint cRadioButtons;
        public nint pRadioButtons;
        public int nDefaultRadioButton;
        public char* pszVerificationText, pszExpandedInformation, pszExpandedControlText, pszCollapsedControlText;
        public nint hFooterIcon;
        public char* pszFooter;
        public nint pfCallback, lpCallbackData;
        public uint cxWidth;
    }

    [LibraryImport("comctl32.dll")]
    private static unsafe partial int TaskDialogIndirect(TASKDIALOGCONFIG* config, out int button, nint radioButton, nint verification);

    [LibraryImport("user32.dll")]
    private static partial nint LoadIconW(nint instance, nint name);

    [LibraryImport("kernel32.dll")]
    private static partial nint GetModuleHandleW(nint name);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBoxW(nint hWnd, string text, string caption, uint type);

    [LibraryImport("kernel32.dll")]
    private static partial ushort GetUserDefaultUILanguage();

    [LibraryImport("kernel32.dll")]
    private static unsafe partial int LCIDToLocaleName(uint locale, char* name, int nameLength, uint flags);
}
