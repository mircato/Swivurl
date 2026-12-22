using System.Globalization;

namespace Swivurl.App.Services;

// Shared settings-window text. Page-specific text is written inline with T(en, ar) next to where it is used.
public static partial class Strings
{
    /// <summary>"→" reads backwards in a right-to-left line.</summary>
    public static string Arrow => IsRightToLeft ? "←" : "→";

    /// <summary>The arrow for left-to-right text (links, paths), which reads left to right in Arabic too.</summary>
    public const string LtrArrow = "→";

    /// <summary>Dates and times in the interface language (not the Windows region).</summary>
    public static CultureInfo Culture => CultureInfo.GetCultureInfo(_language.Culture);

    /// <summary>"14:05" today, else "5 Dec"; with <paramref name="time"/> "5 Dec, 14:05".</summary>
    public static string ShortDate(DateTime at, bool time = false)
    {
        string clock = at.ToString("t", Culture);
        if (at.Date == DateTime.Today)
            return clock;
        string day = at.ToString(_language.DayMonth, Culture);
        return time ? $"{day}, {clock}" : day;
    }

    public static string DayName(DayOfWeek day) => Culture.DateTimeFormat.GetDayName(day);

    public static string SettingsTitle => T("Swivurl Settings", "إعدادات Swivurl");
    public static string TraySettings => T("Settings", "الإعدادات");
    public static string On => T("On", "تشغيل");
    public static string Off => T("Off", "إيقاف");
    public static string Save => T("Save", "حفظ");
    public static string Cancel => T("Cancel", "إلغاء");
    public static string Add => T("Add", "إضافة");
    public static string Edit => T("Edit", "تعديل");
    public static string Delete => T("Delete", "حذف");
    public static string MoveUp => T("Move up", "نقل لأعلى");
    public static string MoveDown => T("Move down", "نقل لأسفل");
    public static string Browse => T("Browse…", "استعراض…");
    public static string Optional => T("Optional", "اختياري");
    public static string Hidden => T("hidden", "مخفي");

    public static string TrayUpdate(Version v) => T($"Update to {v}…", $"تحديث إلى {v}…");
    public static string UpdateBalloonTitle(Version v) => T($"Swivurl {v} is available", $"الإصدار {v} من Swivurl متاح");
    public static string UpdateBalloonText => T("Click to see what's new and update.", "اضغط لمعرفة الجديد والتحديث.");
}
