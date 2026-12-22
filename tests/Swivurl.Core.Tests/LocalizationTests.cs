using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Swivurl.Core.Localization;
using Swivurl.Core.Platform;

namespace Swivurl.Core.Tests;

public partial class LocalizationTests
{
    private static readonly UiLanguage[] Translated = [.. UiLanguages.All.Where(l => l != UiLanguages.English && l != UiLanguages.Arabic)];

    public static TheoryData<string> TranslatedCodes => [.. Translated.Select(l => l.Code)];

    private static string FolderOfFiles => Path.Combine(SourceTexts.Root, "src", "Swivurl.App", "Languages");

    internal static TranslationTable Table(string code) =>
        TranslationTable.Parse(File.ReadAllBytes(Path.Combine(FolderOfFiles, code + ".json")), Language(code));

    private static UiLanguage Language(string code) => UiLanguages.All.Single(l => l.Code == code);

    private static TranslationTable Parse(string json, string code = "de") => TranslationTable.Parse(Encoding.UTF8.GetBytes(json), Language(code));

    // ---------------- the translations themselves ----------------

    [Fact]
    public void Every_language_has_a_file_and_every_file_a_language() =>
        Assert.Equal(Translated.Select(l => l.Code).Order(StringComparer.Ordinal),
            Directory.EnumerateFiles(FolderOfFiles, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.Ordinal));

    [Theory, MemberData(nameof(TranslatedCodes))]
    public void Every_text_of_the_app_is_translated(string code)
    {
        var table = Table(code);
        Assert.Empty(SourceTexts.App.Where(t => table.Find(t.English) is null).Select(t => $"{t.Where}: \"{t.English}\""));
    }

    [Theory, MemberData(nameof(TranslatedCodes))]
    public void No_translation_is_left_over_from_a_text_that_changed(string code) =>
        Assert.Empty(Table(code).Keys.Except(SourceTexts.App.Select(t => t.English)));

    [Theory, MemberData(nameof(TranslatedCodes))]
    public void Every_message_box_text_is_translated(string code) =>
        Assert.Empty(SourceTexts.Dialogs.Where(t => DialogTexts.Find(code, t.English) is null).Select(t => $"{t.Where}: \"{t.English}\""));

    [Fact]
    public void The_source_reader_finds_the_texts()
    {
        // Guards the checks above: if the reader found nothing, they would all pass.
        Assert.True(SourceTexts.App.Count > 300, $"only {SourceTexts.App.Count} texts found");
        Assert.True(SourceTexts.Dialogs.Count >= 10, $"only {SourceTexts.Dialogs.Count} message-box texts found");
        Assert.Contains(SourceTexts.App, t => t is { English: "{0} links", Counted: true });
    }

    [Theory, MemberData(nameof(TranslatedCodes))]
    public void Translations_keep_the_values_line_breaks_and_outer_spaces(string code)
    {
        var problems = new List<string>();
        var table = Table(code);
        foreach (string english in table.Keys)
            foreach (var (_, text) in table.Forms(english))
                Check(english, text);
        foreach (var t in SourceTexts.Dialogs)
            Check(t.English, DialogTexts.Find(code, t.English)!);
        Assert.Empty(problems);

        void Check(string english, string text)
        {
            if (!Values(english).SequenceEqual(Values(text))) problems.Add($"values differ: \"{english}\" / \"{text}\"");
            if (english.Count(c => c == '\n') != text.Count(c => c == '\n')) problems.Add($"line breaks differ: \"{english}\"");
            // Texts such as "from " are joined to a name. Chinese joins without a space.
            if (code != "zh-Hans" && (english.StartsWith(' ') != text.StartsWith(' ') || english.EndsWith(' ') != text.EndsWith(' ')))
                problems.Add($"outer spaces differ: \"{english}\" / \"{text}\"");
        }
    }

    private static IEnumerable<string> Values(string text) => ValuePattern().Matches(text).Select(m => m.Value).Order(StringComparer.Ordinal);

    [GeneratedRegex(@"\{\d+\}|\$\d")]
    private static partial Regex ValuePattern();

    [Theory, MemberData(nameof(TranslatedCodes))]
    public void Counts_have_exactly_the_forms_their_language_uses(string code)
    {
        var table = Table(code);
        var used = Enumerable.Range(0, 1000).Select(Language(code).Plural).ToHashSet();
        var counted = SourceTexts.App.Where(t => t.Counted).Select(t => t.English).ToHashSet();
        foreach (string english in table.Keys)
        {
            var forms = table.Forms(english).Select(f => f.Form).ToHashSet();
            if (forms.SetEquals([PluralForm.Other]))
                continue; // one text for every number, as in Turkish
            Assert.True(counted.Contains(english), $"\"{english}\" has forms, but the code gives no count for it");
            Assert.True(forms.SetEquals(used), $"\"{english}\" has {string.Join(", ", forms)}; {code} needs {string.Join(", ", used)}");
        }
    }

    // ---------------- which language ----------------

    [Theory]
    [InlineData("en-US", "en")]
    [InlineData("en-GB", "en")]
    [InlineData("ar-EG", "ar")]
    [InlineData("ar", "ar")]
    [InlineData("de-DE", "de")]
    [InlineData("de-AT", "de")]
    [InlineData("es-ES", "es")]
    [InlineData("es-MX", "es")]
    [InlineData("fr-CA", "fr")]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData("pt-PT", "pt-BR")]
    [InlineData("ru-RU", "ru")]
    [InlineData("tr-TR", "tr")]
    [InlineData("zh-CN", "zh-Hans")]
    [InlineData("zh-SG", "zh-Hans")]
    [InlineData("zh-Hans-CN", "zh-Hans")]
    [InlineData("zh-TW", "en")]
    [InlineData("zh-Hant-HK", "en")]
    [InlineData("ja-JP", "en")]
    [InlineData("", "en")]
    [InlineData(null, "en")]
    public void System_follows_the_display_language_of_Windows(string? windows, string expected)
    {
        Assert.Equal(expected, UiLanguages.Resolve("system", windows).Code);
        Assert.Equal(expected, UiLanguages.Resolve(null, windows).Code);
    }

    [Fact]
    public void A_chosen_language_wins_over_Windows()
    {
        foreach (var language in UiLanguages.All)
            Assert.Same(language, UiLanguages.Resolve(language.Code, "ar-EG"));
    }

    [Fact]
    public void A_language_this_version_does_not_know_is_shown_in_English() =>
        Assert.Equal("en", UiLanguages.Resolve("xx", "de-DE").Code);

    [Fact]
    public void Languages_agree_with_their_culture()
    {
        foreach (var language in UiLanguages.All)
        {
            var culture = CultureInfo.GetCultureInfo(language.Culture, predefinedOnly: true);
            Assert.Equal(culture.TextInfo.IsRightToLeft, language.RightToLeft);
            Assert.Same(language, UiLanguages.FromName(language.Culture));
        }
    }

    [Theory]
    [InlineData(1, PluralForm.One)]
    [InlineData(21, PluralForm.One)]
    [InlineData(101, PluralForm.One)]
    [InlineData(2, PluralForm.Few)]
    [InlineData(34, PluralForm.Few)]
    [InlineData(0, PluralForm.Many)]
    [InlineData(5, PluralForm.Many)]
    [InlineData(11, PluralForm.Many)]
    [InlineData(12, PluralForm.Many)]
    [InlineData(114, PluralForm.Many)]
    public void Russian_counts_follow_the_last_digits(int n, PluralForm form) => Assert.Equal(form, Language("ru").Plural(n));

    // ---------------- looking a text up ----------------

    [Fact]
    public void A_text_without_a_translation_is_reported_missing_so_English_is_shown()
    {
        var table = Parse("""{ "Save": "Speichern", "Close": "" }""");
        Assert.Equal("Speichern", table.Find("Save"));
        Assert.Null(table.Find("Close"));
        Assert.Null(table.Find("Cancel"));
        Assert.Null(DialogTexts.Find("de", "No such text"));
        Assert.Null(DialogTexts.Find("xx", "Details: "));
    }

    [Fact]
    public void A_count_picks_its_form()
    {
        var table = Parse("""{ "{0} links": { "one": "{0} ссылка", "few": "{0} ссылки", "many": "{0} ссылок" } }""", "ru");
        Assert.Equal("{0} ссылка", table.Find("{0} links", 1));
        Assert.Equal("{0} ссылки", table.Find("{0} links", 3));
        Assert.Equal("{0} ссылок", table.Find("{0} links", 11));
    }

    [Theory]
    [InlineData("""{ "a": "1", "a": "2" }""")]
    [InlineData("""{ "a": { "two": "x" } }""")]
    [InlineData("""{ "a": """)]
    [InlineData("[]")]
    public void A_damaged_file_is_refused(string json) => Assert.ThrowsAny<JsonException>(() => Parse(json));

    [Fact]
    public void An_interpolated_text_reads_as_before_and_can_be_put_in_another_order()
    {
        string app = "Outlook {1}", none = null!;
        int left = 1234;
        TextFormat text = $"from {app} ({left:N0} left){none}";
        Assert.Equal("from {0} ({1} left){2}", text.Shape);
        Assert.Equal($"from {app} ({left:N0} left){none}", text.ToString());
        Assert.Equal("1.234 {x} { aus Outlook {1}", text.Fill("{1} {x} { aus {0}", CultureInfo.GetCultureInfo("de-DE")));
    }

    [Theory]
    [InlineData("Uninstall?\n\nLinks will open elsewhere.\n\nSettings stay.", "Uninstall?", "Links will open elsewhere.\n\nSettings stay.")]
    [InlineData("No browser was found.", "No browser was found.", null)]
    public void A_dialog_text_starts_with_its_heading(string text, string title, string? details) =>
        Assert.Equal((title, details), NativeDialog.Split(text));

    [Fact]
    public void Every_question_and_result_has_a_heading_of_its_own_in_every_language()
    {
        foreach (var text in SourceTexts.Dialogs.Where(t => t.English.Contains("\n\n")))
            foreach (var language in UiLanguages.All.Where(l => DialogTexts.Find(l.Code, text.English) is not null))
            {
                var translated = NativeDialog.Split(DialogTexts.Find(language.Code, text.English)!);
                Assert.True(translated.Details is not null && translated.Title.Length < 60, $"{language.Code}: {translated.Title}");
            }
    }
}
