using Swivurl.Core.Migration;
using Swivurl.Core.Models;
using Swivurl.Core.Routing;

namespace Swivurl.Core.Tests;

public class LegacyImporterTests
{
    // Shape of a real BrowserPicker config.json (PascalCase, many unrelated fields).
    private const string OldConfig = """
    {
      "Browsers": [
        { "Id": "old-edge", "Name": "Edge (work)", "ExecutablePath": "C:\\x\\msedge.exe", "CustomArguments": "--new-window", "IsHidden": false, "SortOrder": 1, "ProfileName": null },
        { "Id": "old-chrome", "Name": "Chrome", "ExecutablePath": "C:\\x\\chrome.exe", "IsHidden": true, "SortOrder": 0 },
        { "Id": "old-custom", "Name": "Portable", "ExecutablePath": "C:\\nope\\portable.exe", "IsCustom": true, "SortOrder": 2 },
        { "Id": "old-junk", "Name": "Firefox", "ExecutablePath": "C:\\x\\msedge.exe", "IsHidden": true, "SortOrder": 3 },
        { "Id": "old-ie", "Name": "Internet Explorer", "ExecutablePath": "C:\\x\\iexplore.exe", "SortOrder": 4 }
      ],
      "Rules": [ { "Name": "gh", "Pattern": "github.com", "IsRegex": false, "TargetBrowserId": "old-edge", "OpenInPrivate": true, "Enabled": true } ],
      "AppRules": [ { "Name": "slack", "ProcessName": "slack", "TargetBrowserId": "old-chrome", "Enabled": true } ],
      "AdvancedRules": [ { "Name": "jira at work", "UrlPattern": "*jira*", "ProcessName": "teams", "DaysOfWeek": "Workdays",
                            "StartTime": "09:00", "EndTime": "17:00", "TargetBrowserId": "old-edge", "Enabled": true },
                         { "Name": "orphan", "UrlPattern": "x.com", "TargetBrowserId": "deleted-browser" } ],
      "RewriteRules": [ { "Name": "old reddit", "MatchPattern": "www.reddit.com", "RewritePattern": "old.reddit.com", "IsRegex": false, "Enabled": true } ],
      "FileRules": [ { "Name": "pdf", "Extensions": ".pdf", "TargetAppPath": "C:\\reader.exe", "CustomArguments": "", "Enabled": true } ],
      "AutoCleanTracking": false, "DirectLaunchOnRuleMatch": true, "DefaultBrowserId": "old-edge",
      "Theme": "Dark", "Language": "ar", "BackdropType": "MicaAlt", "EnableTrayIcon": true, "LaunchAtStartup": true,
      "CustomTrackingParameters": ["ref"], "DisabledTrackingParameters": ["si"],
      "History": [ { "Url": "https://b.com", "LaunchedBrowserName": "Edge", "SourceApp": "Slack", "Timestamp": "2026-09-20T10:00:00" },
                   { "Url": "https://a.com", "LaunchedBrowserName": "Chrome", "Timestamp": "2026-09-19T10:00:00" } ],
      "AiSafety": { "Enabled": true, "ApiKey": "sk-secret" },
      "Scripting": { "Enabled": true, "ScriptCode": "..." },
      "CloudSync": { "Enabled": false }
    }
    """;

    private static Settings Detected() => new()
    {
        Browsers = [new BrowserEntry { Id = "b-chrome", Name = "Google Chrome", ExecutablePath = @"C:\x\chrome.exe" },
                    new BrowserEntry { Id = "b-edge", Name = "Microsoft Edge", ExecutablePath = @"c:\X\MSEDGE.EXE" },
                    new BrowserEntry { Id = "b-brave", Name = "Brave", ExecutablePath = @"C:\x\brave.exe" }],
    };

    [Fact]
    public void Browsers_are_matched_not_duplicated_and_keep_user_choices_and_order()
    {
        var s = Detected();
        var report = LegacyImporter.Import(OldConfig, s, out _);

        Assert.Equal(2, report.BrowsersMatched);
        Assert.Equal(1, report.BrowsersAdded);
        Assert.Equal(["b-chrome", "b-edge", "old-custom", "b-brave"], s.Browsers.Select(b => b.Id)); // old SortOrder, new ones last
        var edge = s.Browsers.Single(b => b.Id == "b-edge");
        Assert.Equal("Edge (work)", edge.Name);
        Assert.Equal("--new-window", edge.ExtraArguments);
        Assert.True(s.Browsers.Single(b => b.Id == "b-chrome").Hidden);
        Assert.False(edge.Hidden); // a later junk entry for the same exe must not rename or hide it
        Assert.DoesNotContain(s.Browsers, b => b.ExecutablePath.EndsWith("iexplore.exe"));
        Assert.Contains(report.Skipped, m => m.ToString().Contains("Internet Explorer"));
        Assert.DoesNotContain(s.Browsers, b => b.ExecutablePath.EndsWith("iexplore.exe"));
        Assert.False(s.Browsers.Single(b => b.Id == "old-custom").IsInstalled);
    }

    [Fact]
    public void Rules_keep_old_precedence_and_point_at_matched_browsers()
    {
        var s = Detected();
        var report = LegacyImporter.Import(OldConfig, s, out _);

        Assert.Equal(3, report.RulesImported);
        Assert.Equal(["jira at work", "slack", "gh"], s.Rules.Select(r => r.Name));
        Assert.All(s.Rules, r => Assert.Contains(r.TargetBrowserId, new[] { "b-edge", "b-chrome" }));
        Assert.Contains(report.Skipped, m => m.ToString().Contains("orphan"));

        var jira = s.Rules[0];
        Assert.Equal(["teams"], jira.SourceApps);
        Assert.Equal(DayFilter.Workdays, jira.Days);
        Assert.Equal("09:00", jira.StartTime);
        Assert.True(s.Rules[2].OpenPrivate);
        Assert.Equal("b-edge", s.FallbackBrowserId);
    }

    [Fact]
    public void Substring_rewrite_becomes_an_equivalent_regex()
    {
        var s = Detected();
        LegacyImporter.Import(OldConfig, s, out _);
        Assert.Equal("https://old.reddit.com/r/x", UrlRewriter.Rewrite("https://www.reddit.com/r/x", s.RewriteRules).Url);
    }

    [Fact]
    public void Plain_settings_and_history_come_across_but_dropped_features_do_not()
    {
        var s = Detected();
        var report = LegacyImporter.Import(OldConfig, s, out var history);

        Assert.False(s.Cleaner.Enabled);
        Assert.Equal(["ref"], s.Cleaner.ExtraParameters);
        Assert.Equal("ar", s.Appearance.Language);
        Assert.Equal(ThemeMode.Dark, s.Appearance.Theme);
        Assert.Equal(BackdropKind.MicaAlt, s.Appearance.Backdrop);
        Assert.True(s.General.LaunchAtStartup);
        Assert.Equal(["https://a.com", "https://b.com"], history.Select(h => h.Url)); // oldest first
        Assert.Contains(report.Skipped, m => m.ToString().Contains("Scripting"));
        Assert.DoesNotContain("sk-secret", Storage.SettingsStore.Serialize(s));
    }

    [Fact]
    public void Garbage_fields_do_not_throw()
    {
        var s = new Settings();
        LegacyImporter.Import("""{ "Browsers": [1, null, {"Id": 5}], "Rules": "nope", "History": [{}], "Theme": 3 }""", s, out var h);
        Assert.Empty(s.Browsers);
        Assert.Empty(h);
    }

    [Fact]
    public void Importing_the_same_file_twice_adds_nothing_the_second_time()
    {
        var s = Detected();
        LegacyImporter.Import(OldConfig, s, out _);
        int browsers = s.Browsers.Count, rules = s.Rules.Count, rewrites = s.RewriteRules.Count, files = s.FileRules.Count;

        var again = LegacyImporter.Import(OldConfig, s, out _);
        Assert.Equal(0, again.RulesImported);
        Assert.Equal(0, again.RewriteRulesImported);
        Assert.Equal(0, again.FileRulesImported);
        Assert.Equal((browsers, rules, rewrites, files), (s.Browsers.Count, s.Rules.Count, s.RewriteRules.Count, s.FileRules.Count));
    }

    [Fact]
    public void History_imported_twice_is_written_once()
    {
        string dir = Path.Combine(Path.GetTempPath(), "swivurl-import-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new Swivurl.Core.Storage.HistoryStore(Path.Combine(dir, "h.jsonl"));
            LegacyImporter.Import(OldConfig, Detected(), out var history);
            Assert.Equal(2, store.AppendNew(history, 100));
            Assert.Equal(0, store.AppendNew(history, 100));
            Assert.Equal(["https://b.com", "https://a.com"], store.Read().Select(e => e.Url));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("\"abc\"")]
    [InlineData("42")]
    public void A_file_that_is_not_a_settings_object_is_refused(string json) =>
        Assert.Throws<System.Text.Json.JsonException>(() => LegacyImporter.Import(json, Detected(), out _));

    [Fact]
    public void Odd_values_in_old_files_do_not_break_the_import()
    {
        var report = LegacyImporter.Import("""{ "Scripting": "on", "CloudSync": [1], "Rules": [5, "x"], "Browsers": {} }""", Detected(), out _);
        Assert.Equal(0, report.RulesImported);
    }

    [Fact]
    public void A_rewrite_of_only_stars_is_skipped_instead_of_rewriting_every_link()
    {
        var s = Detected();
        var report = LegacyImporter.Import("""{ "RewriteRules": [ { "Name": "all", "MatchPattern": "***", "RewritePattern": "x", "IsRegex": false } ] }""", s, out _);
        Assert.Empty(s.RewriteRules);
        Assert.Contains(report.Skipped, m => m.ToString().Contains("every link"));
    }
}
