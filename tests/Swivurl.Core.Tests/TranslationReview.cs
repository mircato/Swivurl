using System.Text;
using Swivurl.Core.Localization;
using Swivurl.Core.Platform;

namespace Swivurl.Core.Tests;

/// <summary>
/// Writes every text in every language into one file, for reviewers. Runs only when asked:
/// dotnet test --project tests/Swivurl.Core.Tests -- --explicit only --filter-class "*TranslationReview"
/// </summary>
public class TranslationReview
{
    [Fact(Explicit = true)]
    public void Write_the_review_file()
    {
        var tables = UiLanguages.All.Where(l => l != UiLanguages.English && l != UiLanguages.Arabic)
            .ToDictionary(l => l, l => LocalizationTests.Table(l.Code));
        var file = new StringBuilder();
        file.Append(File.ReadAllText(Path.Combine(SourceTexts.Root, "tests", "Swivurl.Core.Tests", "TranslationReview.intro.md")).ReplaceLineEndings("\n"));
        int number = 0;
        string area = "";
        foreach (var text in SourceTexts.App.Concat(SourceTexts.Dialogs).DistinctBy(t => (t.English, t.Where.StartsWith("src/Swivurl.App", StringComparison.Ordinal))))
        {
            string source = text.Where[..text.Where.LastIndexOf(':')];
            if (source != area)
                file.Append($"\n## {Area(area = source)}\n");
            bool dialog = !source.StartsWith("src/Swivurl.App", StringComparison.Ordinal);
            file.Append($"\n### {++number}\n- en: {Show(text.English)}\n- ar: {Show(text.Arabic ?? "")}\n");
            foreach (var (language, table) in tables)
            {
                string shown = dialog ? Show(DialogTexts.Find(language.Code, text.English)!)
                    : string.Join(" / ", table.Forms(text.English).Select(f => table.Forms(text.English).Count() > 1 ? $"[{f.Form.ToString().ToLowerInvariant()}] {Show(f.Text)}" : Show(f.Text)));
                file.Append($"- {language.Code}: {shown}\n");
            }
        }
        string path = Path.Combine(SourceTexts.Root, "artifacts", "swivurl-translations-review.md");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, file.ToString());
    }

    /// <summary>Line breaks as \n, and quotes around a text whose first or last space matters.</summary>
    private static string Show(string text)
    {
        text = text.Replace("\n", "\\n");
        return text.StartsWith(' ') || text.EndsWith(' ') ? $"`{text}`" : text;
    }

    private static string Area(string source) => Path.GetFileNameWithoutExtension(source) switch
    {
        "Strings.Settings" => "Shared buttons and labels, tray icon menu, update notification",
        "Strings" => "The picker window, the copied-link bar, counts and error reasons",
        "AboutPage" => "Settings: About page",
        "AppPicker" => "Settings: choosing the apps a rule applies to",
        "AppearancePage" => "Settings: Appearance page",
        "BrowsersPage" => "Settings: Browsers page",
        "GeneralPage" => "Settings: General page",
        "HistoryPage" => "Settings: History page",
        "LinksPage" => "Settings: Link handling page",
        "RulesPage" => "Settings: Rules page",
        "SettingsWindow" => "Settings: names of the pages",
        "Ui" => "Settings: warnings about a chosen program",
        "SetupWindow" => "The setup (installer) window",
        _ => source.Contains("Setup") ? "Setup message boxes" : "Launcher message boxes",
    };
}
