using System.Globalization;
using Microsoft.UI.Xaml;
using Swivurl.Core.Localization;

namespace Swivurl.App.Services;

/// <summary>
/// UI text. English and Arabic sit side by side in the code; the other languages are looked up by the English
/// text in Languages/*.json, built into the program. Not .resw, so it works the same packaged or unpackaged and
/// under Native AOT. A text without a translation is shown in English.
/// </summary>
public static partial class Strings
{
    private static UiLanguage _language = UiLanguages.English;
    private static TranslationTable? _table; // null for English and Arabic, which are in the code

    private static bool Arabic => _language == UiLanguages.Arabic;

    public static bool IsRightToLeft => _language.RightToLeft;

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

    /// <summary>
    /// A number with its word, such as "3 links". Translations are looked up as "{0} links" and have a form for
    /// each kind of number their language has.
    /// </summary>
    public static string Counted(int n, string one, string many, string ar)
    {
        if (Arabic) return ar;
        return _table?.Find("{0} " + many, n) is { } text ? text.Replace("{0}", n.ToString(Culture)) : En(n, one, many);
    }

    public static string Links(int n) => Counted(n, "link", "links", Ar(n, "رابط واحد", "رابطان", "روابط", "رابطًا", "رابط"));
    // genitive: after a word like "استيراد", where two is "قاعدتين", not "قاعدتان".
    public static string Rules(int n, bool genitive = false) =>
        Counted(n, "rule", "rules", Ar(n, "قاعدة واحدة", genitive ? "قاعدتين" : "قاعدتان", "قواعد", "قاعدةً", "قاعدة"));
    public static string Browsers(int n, bool genitive = false) =>
        Counted(n, "browser", "browsers", Ar(n, "متصفح واحد", genitive ? "متصفحين" : "متصفحان", "متصفحات", "متصفحًا", "متصفح"));
    public static FlowDirection Flow => IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    /// <summary>
    /// Sets a window's or dialog's direction and, for Chinese, its language: without it Windows may draw
    /// some characters the Japanese way.
    /// </summary>
    public static void ApplyTo(FrameworkElement root)
    {
        root.FlowDirection = Flow;
        if (_language.Code.StartsWith("zh", StringComparison.Ordinal))
            root.Language = _language.Code;
        else
            root.ClearValue(FrameworkElement.LanguageProperty);
    }

    /// <param name="language">"system" or a code from <see cref="UiLanguages"/>.</param>
    public static void Apply(string? language)
    {
        _language = UiLanguages.Resolve(language, CultureInfo.CurrentUICulture.Name);
        _table = Load(_language);
    }

    private static TranslationTable? Load(UiLanguage language)
    {
        using var file = typeof(Strings).Assembly.GetManifestResourceStream($"Languages/{language.Code}.json");
        if (file is null)
            return null;
        try
        {
            using var bytes = new MemoryStream();
            file.CopyTo(bytes);
            return TranslationTable.Parse(bytes.GetBuffer().AsSpan(0, (int)bytes.Length), language);
        }
        catch (System.Text.Json.JsonException ex)
        {
            Core.Diagnostics.Log.Error($"The {language.Code} texts could not be read; showing English", ex);
            return null;
        }
    }

    internal static string T(string en, string ar) => Arabic ? ar : _table?.Find(en) ?? en;

    /// <summary>For texts with values in them. Translations are looked up by the shape, such as "from {0}".</summary>
    /// <param name="count">The number the whole sentence depends on, if its translations need forms for it.</param>
    internal static string T(TextFormat en, TextFormat ar, int? count = null)
    {
        if (Arabic) return ar.ToString();
        return _table?.Find(en.Shape, count) is { } text ? en.Fill(text, Culture) : en.ToString();
    }

    /// <summary>
    /// Why something failed, in the user's language. Swivurl's own messages and the common system
    /// errors are translated; anything else keeps the system's text (which Windows writes in its own
    /// language, and which the log keeps for bug reports).
    /// </summary>
    public static string Reason(Exception ex)
    {
        if (_language == UiLanguages.English)
            return ex.Message;
        string m = ex.Message;
        if (m.StartsWith("This file comes from a newer Swivurl", StringComparison.Ordinal))
            return T("This file comes from a newer Swivurl. Update Swivurl first.", "هذا الملف من إصدار أحدث من Swivurl. حدّث Swivurl أولًا.");
        if (m.StartsWith("The download is incomplete", StringComparison.Ordinal))
            return T("The download is incomplete.", "التنزيل غير مكتمل.");
        string? known = m switch
        {
            "This is not a BrowserPicker settings file." => T("This is not a BrowserPicker settings file.", "هذا ليس ملف إعدادات BrowserPicker."),
            "The file is empty." => T("The file is empty.", "الملف فارغ."),
            "The download took too long." => T("The download took too long.", "استغرق التنزيل وقتًا طويلًا."),
            "The download stopped responding." => T("The download stopped responding.", "توقف التنزيل عن الاستجابة."),
            "The download is larger than the published file." => T("The download is larger than the published file.", "التنزيل أكبر من الملف المنشور."),
            "The download does not match the published checksum." => T("The download does not match the published checksum.", "الملف الذي تم تنزيله لا يطابق بصمة التحقق المنشورة."),
            "The release has no checksum to verify the download against." => T("The release has no checksum to verify the download against.", "لا يحتوي الإصدار على بصمة للتحقق من التنزيل."),
            "The installer is damaged: the program files are missing from it." => T("The installer is damaged: the program files are missing from it.", "ملف التثبيت تالف: ملفات البرنامج غير موجودة فيه."),
            _ => null,
        };
        return known ?? ex switch
        {
            UnauthorizedAccessException or System.Security.SecurityException => T("Access was denied.", "تم رفض الوصول."),
            System.Net.Http.HttpRequestException => T("Could not connect to the internet or to GitHub.", "تعذّر الاتصال بالإنترنت أو بـ GitHub."),
            OperationCanceledException => T("It took too long.", "انتهت المهلة."),
            System.Text.Json.JsonException => T("The file is not in the right format.", "الملف ليس بصيغة صحيحة."),
            _ => m,
        };
    }

    public static string FromApp(string app) => T($"from {app}", $"من {app}");
    public static string SavedAfterAll => T("Your changes are saved now.", "تم حفظ التغييرات الآن.");
    public static string SaveFailed => T("Your changes could not be saved yet; Swivurl keeps trying. Is the settings file open in another program?", "لم تُحفظ التغييرات بعد، وسيواصل Swivurl المحاولة. هل ملف الإعدادات مفتوح في برنامج آخر؟");
    public static string LinksWaiting(int n) => Counted(n, "more link waiting", "more links waiting",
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
        if (changes.HasFlag(Swivurl.Core.Routing.LinkChanges.Rewritten)) parts.Add(T("Rewritten by a rule", "أعادت كتابته قاعدة"));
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
                                        "اجعل Swivurl متصفحك الافتراضي ليمر عليه أولًا كل رابط تضغط عليه.");
    public static string IsDefaultBody => T("Swivurl is your default browser. Click any link to choose where it opens.",
                                            "Swivurl هو متصفحك الافتراضي. اضغط على أي رابط لتختار أين يُفتح.");
    public static string SetDefault => T("Set as default browser", "تعيينه كمتصفح افتراضي");
    public static string SetDefaultNext => T("Now pick Swivurl in Windows Settings.", "اختر Swivurl الآن من إعدادات Windows.");
    public static string LauncherMissing => T("Swivurl.exe was not found next to the app.", "لم يتم العثور على Swivurl.exe في مجلد التطبيق.");
    public static string OpenFailed(string name) => T($"Couldn't open {name}. Details are in the log.", $"تعذر فتح {name}. التفاصيل موجودة في السجل التقني.");
    public static string OpenSettings => T("Open settings", "فتح الإعدادات");
    public static string TrayOpen => T("Open Swivurl", "فتح Swivurl");
    public static string TrayExit => T("Exit", "خروج");
    public static string NotInstalled => T("not found", "غير موجود");
}
