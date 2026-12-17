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

    /// <summary>"1 browser", "3 browsers".</summary>
    public static string En(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n} {many}";

    /// <summary>
    /// A count in Arabic, which has more forms than English: "رابط واحد", "رابطان", "3 روابط", "11 رابطًا",
    /// "100 رابط". The form follows the last two digits.
    /// </summary>
    /// <param name="one">The whole phrase for one ("رابط واحد").</param>
    /// <param name="two">The whole phrase for two ("رابطان").</param>
    /// <param name="few">After 3 to 10 ("روابط").</param>
    /// <param name="many">After 11 to 99 ("رابطًا").</param>
    /// <param name="single">After 0, 100, 101, 102 ... ("رابط").</param>
    public static string Ar(int n, string one, string two, string few, string many, string single)
    {
        if (n == 1) return one;
        if (n == 2) return two;
        int rest = n % 100;
        string word = rest is >= 3 and <= 10 ? few : rest >= 11 ? many : single;
        return $"{n} {word}";
    }

    public static string Links(int n) => T(En(n, "link", "links"), Ar(n, "رابط واحد", "رابطان", "روابط", "رابطًا", "رابط"));
    // genitive: after a word like "استيراد", where two is "قاعدتين", not "قاعدتان".
    public static string Rules(int n, bool genitive = false) =>
        T(En(n, "rule", "rules"), Ar(n, "قاعدة واحدة", genitive ? "قاعدتين" : "قاعدتان", "قواعد", "قاعدةً", "قاعدة"));
    public static string Browsers(int n, bool genitive = false) =>
        T(En(n, "browser", "browsers"), Ar(n, "متصفح واحد", genitive ? "متصفحين" : "متصفحان", "متصفحات", "متصفحًا", "متصفح"));
    public static FlowDirection Flow => _arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    /// <param name="language">"system", "en" or "ar".</param>
    public static void Apply(string? language)
    {
        string code = language is null or "system" ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : language;
        _arabic = code.Equals("ar", StringComparison.OrdinalIgnoreCase);
    }

    internal static string T(string en, string ar) => _arabic ? ar : en;

    /// <summary>
    /// Why something failed, in the user's language. Swivurl's own messages and the common system
    /// errors are translated; anything else keeps the system's text (which Windows writes in its own
    /// language, and which the log keeps for bug reports).
    /// </summary>
    public static string Reason(Exception ex)
    {
        if (!_arabic)
            return ex.Message;
        string m = ex.Message;
        if (m.StartsWith("This file comes from a newer Swivurl", StringComparison.Ordinal))
            return "هذا الملف من إصدار أحدث من Swivurl. حدّث Swivurl أولًا.";
        if (m.StartsWith("The download is incomplete", StringComparison.Ordinal))
            return "التنزيل غير مكتمل.";
        string? known = m switch
        {
            "This is not a BrowserPicker settings file." => "هذا ليس ملف إعدادات BrowserPicker.",
            "The file is empty." => "الملف فارغ.",
            "The download took too long." => "استغرق التنزيل وقتًا طويلًا.",
            "The download stopped responding." => "توقف التنزيل عن الاستجابة.",
            "The download is larger than the published file." => "التنزيل أكبر من الملف المنشور.",
            "The download does not match the published checksum." => "الملف الذي تم تنزيله لا يطابق الملف المنشور.",
            "The release has no checksum to verify the download against." => "لا يحتوي الإصدار على بصمة للتحقق من التنزيل.",
            "The installer is damaged: the program files are missing from it." => "ملف التثبيت تالف: ملفات البرنامج غير موجودة فيه.",
            _ => null,
        };
        return known ?? ex switch
        {
            UnauthorizedAccessException or System.Security.SecurityException => "تم رفض الوصول.",
            System.Net.Http.HttpRequestException => "تعذّر الاتصال بالإنترنت أو بـ GitHub.",
            OperationCanceledException => "انتهت المهلة.",
            System.Text.Json.JsonException => "الملف ليس بصيغة صحيحة.",
            _ => m,
        };
    }

    public static string FromApp(string app) => T($"from {app}", $"من {app}");
    public static string SavedAfterAll => T("Your changes are saved now.", "تم حفظ التغييرات الآن.");
    public static string SaveFailed => T("Your changes could not be saved yet; Swivurl keeps trying. Is the settings file open in another program?", "لم تُحفظ التغييرات بعد، وسيواصل Swivurl المحاولة. هل ملف الإعدادات مفتوح في برنامج آخر؟");
    public static string LinksWaiting(int n) => T(
        n == 1 ? "1 more link waiting" : $"{n} more links waiting",
        Ar(n, "رابط آخر في الانتظار", "رابطان آخران في الانتظار", "روابط أخرى في الانتظار", "رابطًا آخر في الانتظار", "رابط آخر في الانتظار"));
    public static string PrivateWindow => T("Private window", "نافذة خاصة");
    public static string OpenPrivateTooltip => T("Open in a private window (Shift)", "فتح في نافذة خاصة (Shift)");
    public static string RememberFor(string host) => T($"Always open {host} in the chosen browser", $"افتح {Ltr(host)} دائمًا في المتصفح الذي تختاره");
    // A left-to-right mark (U+200E) before each key makes it a left-to-right run; without it "1–9" shows as
    // "9–1" in Arabic. (Unicode isolates U+2066/U+2069 are ignored by the WinUI text renderer.)
    public static string Hint => T("1–9 open  ·  Shift = private  ·  Esc close",
                                   $"{Ltr("1–9")} للفتح  ·  {Ltr("Shift")} لنافذة خاصة  ·  {Ltr("Esc")} للإغلاق");

    internal static string Ltr(string s) => "\u200E" + s + "\u200E";
    public static string CopyLinkLabel => T("Copy link", "نسخ الرابط");

    /// <summary>The picker's line under the link, e.g. "Redirect skipped · Tracking removed"; empty when nothing changed.</summary>
    public static string LinkChangesText(Swivurl.Core.Routing.LinkChanges changes)
    {
        var parts = new List<string>();
        if (changes.HasFlag(Swivurl.Core.Routing.LinkChanges.Expanded)) parts.Add(T("Short link expanded", "فُكّ الرابط المختصر"));
        if (changes.HasFlag(Swivurl.Core.Routing.LinkChanges.Unwrapped)) parts.Add(T("Redirect skipped", "تم تخطي التحويل"));
        if (changes.HasFlag(Swivurl.Core.Routing.LinkChanges.Scanned)) parts.Add(T("Opens through Safe Links", "يُفتح عبر Safe Links"));
        if (changes.HasFlag(Swivurl.Core.Routing.LinkChanges.TrackingRemoved)) parts.Add(T("Tracking removed", "أُزيل التتبع"));
        if (changes.HasFlag(Swivurl.Core.Routing.LinkChanges.Rewritten)) parts.Add(T("Rewritten by a rule", "غيّرته قاعدة"));
        return string.Join("  ·  ", parts);
    }

    // The strip shown after a link is copied.
    public static string MoreChoices => T("More choices…", "خيارات أخرى…");
    public static string OpenInBrowserTip(string browser) =>
        T($"Open in {browser} (Shift: private window)", $"فتح في {browser} ({Ltr("Shift")}: نافذة خاصة)");

    public static string ArrivedAs => T("The link as it arrived:", "الرابط كما وصل:");
    public static string CopyLink => T("Copy link (Ctrl+C)", $"نسخ الرابط ({Ltr("Ctrl+C")})");
    public static string PrivateUnknown(string browser) => T(
        $"Swivurl does not know how {browser} opens a private window. Add its switch in Settings → Browsers → {browser}.",
        $"لا يعرف Swivurl كيف يفتح {browser} نافذة خاصة. أضف المعامل من الإعدادات ← المتصفحات ← {browser}.");
    public static string CopyFailed => T("The link could not be copied: another app is using the clipboard. Try again.", "تعذّر نسخ الرابط: تطبيق آخر يستخدم الحافظة. حاول مرة أخرى.");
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
