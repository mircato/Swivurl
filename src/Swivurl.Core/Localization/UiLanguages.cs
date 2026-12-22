namespace Swivurl.Core.Localization;

/// <summary>Which word a number needs. The names are the ones translators know from CLDR.</summary>
public enum PluralForm { One, Few, Many, Other }

/// <summary>A language of the interface.</summary>
/// <param name="Code">As saved in the settings and used for the file in src/Swivurl.App/Languages.</param>
/// <param name="NativeName">The language's name in itself, for the language list.</param>
/// <param name="Culture">Dates, times and numbers in the interface.</param>
/// <param name="DayMonth">A short date without the year, as that language writes it.</param>
/// <param name="Plural">The form a count takes.</param>
/// <param name="RightToLeft">Mirrors the windows.</param>
public sealed record UiLanguage(string Code, string NativeName, string Culture, string DayMonth, Func<int, PluralForm> Plural, bool RightToLeft = false);

/// <summary>
/// The languages Swivurl speaks. A new one needs a line here, its file in src/Swivurl.App/Languages and its
/// message-box texts in <see cref="Platform.DialogTexts"/>; the tests list whatever is missing.
/// Names only, no CultureInfo: the launcher and the setup run with invariant globalization.
/// </summary>
public static class UiLanguages
{
    public static readonly UiLanguage English = new("en", "English", "en-US", "d MMM", OneOther);
    /// <summary>Its texts sit next to the English ones in the code, with their own count forms (Strings.Ar).</summary>
    public static readonly UiLanguage Arabic = new("ar", "العربية", "ar-EG", "d MMM", OneOther, RightToLeft: true);

    /// <summary>In the order of the language list.</summary>
    public static readonly UiLanguage[] All =
    [
        English,
        Arabic,
        new("de", "Deutsch", "de-DE", "d. MMM", OneOther),
        new("es", "Español", "es-ES", "d MMM", OneOther),
        new("fr", "Français", "fr-FR", "d MMM", ZeroOneOther),
        new("pt-BR", "Português (Brasil)", "pt-BR", "d MMM", ZeroOneOther),
        new("ru", "Русский", "ru-RU", "d MMM", Russian),
        new("tr", "Türkçe", "tr-TR", "d MMM", OneOther),
        new("zh-Hans", "简体中文", "zh-CN", "M月d日", _ => PluralForm.Other),
    ];

    /// <summary>The language for a saved setting; "system" (or nothing) follows Windows.</summary>
    /// <param name="setting">"system" or a language code.</param>
    /// <param name="windows">The name of Windows' display language, such as "de-AT".</param>
    public static UiLanguage Resolve(string? setting, string? windows) =>
        FromName(string.IsNullOrEmpty(setting) || setting == "system" ? windows : setting);

    /// <summary>The closest language to a Windows language name, or English.</summary>
    public static UiLanguage FromName(string? name)
    {
        if (string.IsNullOrEmpty(name))
            return English;
        string[] parts = name.Split('-', '_');
        string language = parts[0].ToLowerInvariant();
        if (language == "zh")
        {
            // Traditional Chinese is written differently: those readers get English unless they choose otherwise.
            bool traditional = parts.Skip(1).Any(p => p.ToUpperInvariant() is "HANT" or "TW" or "HK" or "MO" or "CHT");
            return traditional ? English : All.First(l => l.Code == "zh-Hans");
        }
        // One variant per language: Portuguese from Portugal gets the Brazilian text, Austrian German the German one.
        return All.FirstOrDefault(l => l.Code.Split('-')[0] == language) ?? English;
    }

    private static PluralForm OneOther(int n) => n == 1 ? PluralForm.One : PluralForm.Other;

    private static PluralForm ZeroOneOther(int n) => n is 0 or 1 ? PluralForm.One : PluralForm.Other;

    /// <summary>1, 21, 31 … / 2 to 4, 22 to 24 … / the rest, 11 to 14 among them.</summary>
    private static PluralForm Russian(int n)
    {
        int last = n % 10, lastTwo = n % 100;
        if (last == 1 && lastTwo != 11) return PluralForm.One;
        if (last is >= 2 and <= 4 && lastTwo is not (>= 12 and <= 14)) return PluralForm.Few;
        return PluralForm.Many;
    }
}
