using System.Globalization;
using Microsoft.UI.Xaml;

namespace Swivurl.App.Services;

/// <summary>
/// UI text in English and Arabic. Kept in code rather than .resw so it works the same packaged or
/// unpackaged and under Native AOT, and so both languages sit side by side for review.
/// </summary>
public static partial class Strings
{
    private static bool _arabic;

    public static bool IsRightToLeft => _arabic;
    public static FlowDirection Flow => _arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    /// <param name="language">"system", "en" or "ar".</param>
    public static void Apply(string? language)
    {
        string code = language is null or "system" ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : language;
        _arabic = code.Equals("ar", StringComparison.OrdinalIgnoreCase);
    }

    internal static string T(string en, string ar) => _arabic ? ar : en;

    public static string FromApp(string app) => T($"from {app}", $"من {app}");
    public static string SavedAfterAll => T("Your changes are saved now.", "تم حفظ التغييرات الآن.");
    public static string SaveFailed => T("Your changes could not be saved yet; Swivurl keeps trying. Is the settings file open in another program?", "لم تُحفظ التغييرات بعد، وسيواصل Swivurl المحاولة. هل ملف الإعدادات مفتوح في برنامج آخر؟");
    public static string LinksWaiting(int n) => n == 1 ? T("1 more link waiting", "رابط آخر في الانتظار") : T($"{n} more links waiting", $"{n} روابط أخرى في الانتظار");
    public static string PrivateWindow => T("Private window", "نافذة خاصة");
    public static string OpenPrivateTooltip => T("Open in a private window (Shift)", "فتح في نافذة خاصة (Shift)");
    public static string RememberFor(string host) => T($"Always open {host} in the chosen browser", $"افتح {host} دائمًا في المتصفح الذي تختاره");
    // A left-to-right mark (U+200E) before each key makes it a left-to-right run; without it "1–9" shows as
    // "9–1" in Arabic. (Unicode isolates U+2066/U+2069 are ignored by the WinUI text renderer.)
    public static string Hint => T("1–9 open  ·  Shift = private  ·  Esc close",
                                   $"{Ltr("1–9")} للفتح  ·  {Ltr("Shift")} لنافذة خاصة  ·  {Ltr("Esc")} للإغلاق");

    private static string Ltr(string s) => "\u200E" + s + "\u200E";
    public static string CopyLink => T("Copy link (Ctrl+C)", "نسخ الرابط (Ctrl+C)");
    public static string Close => T("Close", "إغلاق");
    public static string Suggested => T("Suggested", "مقترح");
    public static string NoBrowsers => T("No browsers found. Install a browser, then open Swivurl again.", "لم يتم العثور على متصفحات. ثبّت متصفحًا ثم افتح Swivurl مرة أخرى.");
    public static string ReadyTitle => T("Swivurl is running", "Swivurl يعمل الآن");
    public static string ReadyBody => T("Make Swivurl your default browser and every link you click will come here first.",
                                        "اجعل Swivurl متصفحك الافتراضي، وسيمر عليه كل رابط تضغط عليه أولًا.");
    public static string IsDefaultBody => T("Swivurl is your default browser. Click any link to choose where it opens.",
                                            "Swivurl هو متصفحك الافتراضي. اضغط على أي رابط لتختار أين يُفتح.");
    public static string SetDefault => T("Set as default browser", "تعيينه كمتصفح افتراضي");
    public static string SetDefaultNext => T("Now pick Swivurl in Windows Settings.", "اختر Swivurl الآن من إعدادات Windows.");
    public static string LauncherMissing => T("Swivurl.exe was not found next to the app.", "لم يتم العثور على Swivurl.exe بجوار التطبيق.");
    public static string OpenFailed(string name) => T($"Couldn't open {name}. Details are in the log.", $"تعذر فتح {name}. التفاصيل موجودة في السجل.");
    public static string OpenSettings => T("Open settings", "فتح الإعدادات");
    public static string TrayOpen => T("Open Swivurl", "فتح Swivurl");
    public static string TrayExit => T("Exit", "خروج");
    public static string NotInstalled => T("not found", "غير موجود");
}
