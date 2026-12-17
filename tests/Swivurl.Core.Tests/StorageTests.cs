using Swivurl.Core.Models;
using Swivurl.Core.Storage;

namespace Swivurl.Core.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("swivurl-test-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Settings_round_trip()
    {
        var store = new SettingsStore(Path.Combine(_dir, "s.json"));
        var s = new Settings { FallbackBrowserId = "x" };
        s.Rules.Add(new Rule { Name = "r", UrlPattern = "a.com", Days = DayFilter.Workdays, SourceApps = ["slack"] });
        s.General.WeekendDays = [DayOfWeek.Friday, DayOfWeek.Saturday];
        store.Save(s);

        var loaded = store.Load();
        Assert.Equal("x", loaded.FallbackBrowserId);
        Assert.Equal(DayFilter.Workdays, loaded.Rules.Single().Days);
        Assert.Equal([DayOfWeek.Friday, DayOfWeek.Saturday], loaded.General.WeekendDays);
        Assert.Contains("\"workdays\"", File.ReadAllText(store.FilePath), StringComparison.OrdinalIgnoreCase); // enums readable on disk
    }

    [Fact]
    public void Missing_file_gives_defaults() =>
        Assert.Empty(new SettingsStore(Path.Combine(_dir, "none.json")).Load().Rules);

    [Fact]
    public void Corrupt_file_gives_defaults_and_is_kept_aside()
    {
        string path = Path.Combine(_dir, "s.json");
        File.WriteAllText(path, "{ not json");
        Assert.NotNull(new SettingsStore(path).Load());
        string kept = Assert.Single(Directory.GetFiles(_dir, "s.json.corrupt-*"));
        Assert.Equal("{ not json", File.ReadAllText(kept));
        Assert.False(File.Exists(path)); // moved aside, so the next load does not make another copy
        new SettingsStore(path).Load();
        Assert.Single(Directory.GetFiles(_dir, "s.json.corrupt-*"));
    }

    [Fact]
    public void Unreadable_file_is_reported_so_defaults_are_not_saved_over_it()
    {
        string path = Path.Combine(_dir, "s.json");
        var store = new SettingsStore(path);
        store.Save(new Settings { FallbackBrowserId = "mine" });

        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Null(store.Load().FallbackBrowserId);
            Assert.True(store.LastLoadFailed);
        }

        Assert.Equal("mine", store.Load().FallbackBrowserId);
        Assert.False(store.LastLoadFailed);
    }

    [Fact]
    public void Backup_copies_the_file_aside()
    {
        string path = Path.Combine(_dir, "s.json");
        var store = new SettingsStore(path);
        store.Save(new Settings { FallbackBrowserId = "mine" });
        Assert.True(store.TryBackup("unreadable"));
        Assert.Contains("mine", File.ReadAllText(Assert.Single(Directory.GetFiles(_dir, "s.json.unreadable-*"))));
    }

    [Fact]
    public void Null_entries_inside_lists_are_dropped()
    {
        string path = Path.Combine(_dir, "s.json");
        File.WriteAllText(path, """{ "rules": [null, { "name": "ok" }], "browsers": [null], "rewriteRules": [null], "fileRules": [null] }""");
        var s = new SettingsStore(path).Load();
        Assert.Equal("ok", Assert.Single(s.Rules).Name);
        Assert.Empty(s.Browsers);
    }

    [Fact]
    public void Importing_a_file_that_is_just_null_is_refused() =>
        Assert.Throws<System.Text.Json.JsonException>(() => SettingsStore.ParseExported("null"));

    [Fact]
    public void Settings_from_a_newer_version_are_copied_once_before_this_version_saves_over_them()
    {
        string path = Path.Combine(_dir, "s.json");
        File.WriteAllText(path, """{ "schemaVersion": 99, "rules": [], "someNewFeature": { "on": true } }""");
        var store = new SettingsStore(path);
        store.Save(store.Load());
        store.Save(store.Load()); // a second load must not replace the copy with the downgraded file
        string copy = path + ".from-version-99";
        Assert.True(File.Exists(copy));
        Assert.Contains("someNewFeature", File.ReadAllText(copy));
    }

    [Fact]
    public void Old_zoom_template_is_upgraded_on_load()
    {
        string path = Path.Combine(_dir, "s.json");
        var s = new Settings();
        s.RewriteRules.Add(new RewriteRule { Name = "Zoom", Pattern = Swivurl.Core.Routing.UrlRewriter.OldZoomPattern, Replacement = "zoommtg://zoom.us/join?confno=$1&pwd=$2" });
        new SettingsStore(path).Save(s);
        Assert.Equal(Swivurl.Core.Routing.UrlRewriter.ZoomPattern, new SettingsStore(path).Load().RewriteRules.Single().Pattern);
    }

    [Fact]
    public void Null_lists_from_hand_edited_files_are_repaired()
    {
        string path = Path.Combine(_dir, "s.json");
        File.WriteAllText(path, """{ "rules": null, "browsers": null, "cleaner": null, /* comment */ }""");
        var s = new SettingsStore(path).Load();
        Assert.NotNull(s.Rules);
        Assert.NotNull(s.Cleaner.ExtraParameters);
    }

    [Fact]
    public void Save_leaves_no_temp_files()
    {
        var store = new SettingsStore(Path.Combine(_dir, "s.json"));
        for (int i = 0; i < 5; i++) store.Save(new Settings());
        Assert.Equal(["s.json"], Directory.GetFiles(_dir).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Concurrent_reads_during_saves_never_see_a_partial_file()
    {
        var store = new SettingsStore(Path.Combine(_dir, "s.json"));
        var big = new Settings();
        for (int i = 0; i < 300; i++) big.Rules.Add(new Rule { Name = "rule " + i, UrlPattern = $"site{i}.com" });
        store.Save(big);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        var writer = Task.Run(() => { while (!cts.IsCancellationRequested) store.Save(big); }, TestContext.Current.CancellationToken);
        int reads = 0;
        while (!cts.IsCancellationRequested)
        {
            Assert.Equal(300, store.Load().Rules.Count);
            reads++;
        }
        await writer;
        Assert.True(reads > 10);
        Assert.Empty(Directory.GetFiles(_dir, "*.corrupt-*"));
    }

    [Fact]
    public void History_appends_reads_newest_first_and_trims()
    {
        var h = new HistoryStore(Path.Combine(_dir, "h.jsonl"));
        for (int i = 0; i < 50; i++)
            h.Append(new HistoryEntry { Url = "https://a.com/" + i, Time = DateTimeOffset.Now }, maxEntries: 10);

        var all = h.Read();
        Assert.Equal("https://a.com/49", all[0].Url);
        Assert.True(all.Count <= 30, $"history should be compacted, had {all.Count}");
        Assert.Equal(10, h.Read(10).Count);
    }

    [Fact]
    public void History_reads_newest_first_from_the_end_across_blocks()
    {
        var store = new HistoryStore(Path.Combine(_dir, "h.jsonl"));
        string pad = new('x', 300); // ~300 KB in total, several 64 KB blocks
        for (int i = 0; i < 1000; i++)
            store.Append(new HistoryEntry { Url = $"https://e.com/{i}?{pad}", Target = "ä ✓ عربي" }, 0);

        var last3 = store.Read(3);
        Assert.Equal(["https://e.com/999", "https://e.com/998", "https://e.com/997"], last3.Select(e => e.Url.Split('?')[0]));
        Assert.All(last3, e => Assert.Equal("ä ✓ عربي", e.Target)); // multi-byte text survives reading backwards
        var all = store.Read();
        Assert.Equal(1000, all.Count);
        Assert.Equal("https://e.com/0", all[^1].Url.Split('?')[0]);
    }

    [Fact]
    public async Task Writers_in_parallel_never_lose_the_newest_links_while_compacting()
    {
        string path = Path.Combine(_dir, "h.jsonl");
        // Two stores on one file, like the launcher and the app.
        var a = new HistoryStore(path);
        var b = new HistoryStore(path);
        await Task.WhenAll(
            Task.Run(() => { for (int i = 0; i < 400; i++) a.Append(new HistoryEntry { Url = $"https://a.com/{i}" }, 20); }, TestContext.Current.CancellationToken),
            Task.Run(() => { for (int i = 0; i < 400; i++) b.Append(new HistoryEntry { Url = $"https://b.com/{i}" }, 20); }, TestContext.Current.CancellationToken));

        var urls = a.Read().Select(e => e.Url).ToList();
        Assert.Contains("https://a.com/399", urls);
        Assert.Contains("https://b.com/399", urls);
        Assert.InRange(urls.Count, 20, 40);
        Assert.Equal(urls.Count, File.ReadAllLines(path).Count(l => l.Length > 0)); // no torn lines
    }

    [Fact]
    public void Clearing_history_reports_success()
    {
        var store = new HistoryStore(Path.Combine(_dir, "h.jsonl"));
        store.Append(new HistoryEntry { Url = "https://a.com" }, 10);
        Assert.True(store.Clear());
        Assert.Empty(store.Read());
    }

    [Fact]
    public void History_survives_a_torn_last_line()
    {
        var h = new HistoryStore(Path.Combine(_dir, "h.jsonl"));
        h.Append(new HistoryEntry { Url = "https://ok.com" }, 100);
        File.AppendAllText(h.FilePath, "{\"url\":\"https://torn");
        Assert.Equal("https://ok.com", h.Read().Single().Url);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("""{ "Browsers": [], "Rules": [], "DefaultBrowser": "x" }""")] // BrowserPicker's config.json
    [InlineData("""{ "schemaVersion": 1 }""")]
    public void Importing_a_file_that_is_not_Swivurl_settings_is_refused(string json) =>
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => SettingsStore.ParseExported(json));

    [Fact]
    public void An_unknown_name_for_a_setting_does_not_throw_away_the_settings()
    {
        string path = Path.Combine(_dir, "s.json");
        File.WriteAllText(path, """
            { "schemaVersion": 2, "rules": [ { "name": "r", "urlPattern": "a.com", "patternKind": "glob", "days": "holidays" } ],
              "appearance": { "theme": "neon", "backdrop": "mica" } }
            """);
        var s = new SettingsStore(path).Load();

        var rule = Assert.Single(s.Rules);
        Assert.Equal(PatternKind.Auto, rule.PatternKind);
        Assert.Equal(DayFilter.Any, rule.Days);
        Assert.Equal(ThemeMode.System, s.Appearance.Theme);
        Assert.Empty(Directory.GetFiles(_dir, "s.json.corrupt-*"));
        Assert.Single(Directory.GetFiles(_dir, "s.json.from-version-*"));
    }

    [Fact]
    public void Imported_history_goes_in_time_order_and_the_oldest_go_when_it_is_full()
    {
        var store = new HistoryStore(Path.Combine(_dir, "h.jsonl"));
        var now = DateTimeOffset.Now;
        store.Append(new HistoryEntry { Url = "https://new1/", Time = now.AddMinutes(-2) }, 3);
        store.Append(new HistoryEntry { Url = "https://new2/", Time = now.AddMinutes(-1) }, 3);

        int kept = store.AppendNew([
            new HistoryEntry { Url = "https://old1/", Time = now.AddYears(-1) },
            new HistoryEntry { Url = "https://old2/", Time = now.AddMonths(-1) }], 3);

        Assert.Equal(1, kept);
        Assert.Equal(["https://new2/", "https://new1/", "https://old2/"], store.Read().Select(e => e.Url));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(-5, 10)]
    [InlineData(999999, 5000)]
    [InlineData(300, 300)]
    public void A_hand_written_history_size_is_kept_in_the_range_the_settings_allow(int written, int expected)
    {
        string path = Path.Combine(_dir, "s.json");
        File.WriteAllText(path, $$"""{ "schemaVersion": 1, "history": { "maxEntries": {{written}} } }""");
        Assert.Equal(expected, new SettingsStore(path).Load().History.MaxEntries);
    }
}
