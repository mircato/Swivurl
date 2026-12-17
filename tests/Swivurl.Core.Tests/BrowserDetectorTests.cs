using Swivurl.Core.Models;
using Swivurl.Core.Platform;

namespace Swivurl.Core.Tests;

public class BrowserDetectorTests
{
    [Fact]
    public void Detection_runs_and_finds_existing_executables()
    {
        var found = BrowserDetector.Detect();
        Assert.All(found, b => Assert.True(File.Exists(b.ExecutablePath)));
        Assert.Equal(found.Count, found.Select(b => b.ExecutablePath).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Theory]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" --x \"%1\"", @"C:\Program Files\App\app.exe")]
    [InlineData("C:\\app.exe", @"C:\app.exe")]
    public void Parses_registry_commands(string command, string expected) =>
        Assert.Equal(expected, BrowserDetector.ExecutableFromCommand(command));

    [Fact]
    public void Stable_ids_ignore_install_folder()
    {
        Assert.Equal(BrowserDetector.StableId(@"C:\a\chrome.exe"), BrowserDetector.StableId(@"D:\b\CHROME.EXE"));
        Assert.NotEqual(BrowserDetector.StableId(@"C:\a\chrome.exe"), BrowserDetector.StableId(@"C:\a\msedge.exe"));
    }

    [Fact]
    public void Channels_of_one_browser_get_their_own_ids_and_stable_keeps_the_old_one()
    {
        string stable = BrowserDetector.StableId(@"C:\Program Files\Google\Chrome\Application\chrome.exe");
        string beta = BrowserDetector.StableId(@"C:\Program Files\Google\Chrome Beta\Application\chrome.exe");
        string canary = BrowserDetector.StableId(@"C:\Users\me\AppData\Local\Google\Chrome SxS\Application\chrome.exe");
        string nightly = BrowserDetector.StableId(@"C:\Program Files\Firefox Nightly\firefox.exe");
        Assert.Equal(BrowserDetector.StableId(@"D:\x\chrome.exe"), stable);
        Assert.Equal(4, new[] { stable, beta, canary, nightly == stable ? "" : nightly }.Distinct().Count());
        Assert.NotEqual(BrowserDetector.StableId(@"C:\Program Files\Mozilla Firefox\firefox.exe"), nightly);
    }

    [Fact]
    public void A_browser_found_at_a_new_path_keeps_its_entry_and_profiles()
    {
        string oldPath = @"C:\gone\Google\Chrome\Application\chrome.exe";
        string newPath = Path.Combine(AppContext.BaseDirectory, "chrome.exe"); // exists? not needed: detected says so
        string id = BrowserDetector.StableId(oldPath);
        var saved = new List<Models.BrowserEntry>
        {
            new() { Id = id, Name = "Chrome", ExecutablePath = oldPath },
            new() { Id = "p1", Name = "Chrome — Work", ExecutablePath = oldPath, Profile = "Profile 1" },
        };
        var detected = new List<Models.BrowserEntry> { new() { Id = BrowserDetector.StableId(newPath), Name = "Google Chrome", ExecutablePath = newPath } };

        Assert.True(BrowserDetector.Merge(saved, detected));
        Assert.Equal(2, saved.Count);
        Assert.All(saved, b => Assert.Equal(newPath, b.ExecutablePath));
        Assert.All(saved, b => Assert.True(b.IsInstalled));
        Assert.Equal(id, saved[0].Id); // rules pointing at it still work
    }

    [Theory]
    [InlineData(@"C:\Program Files\Opera\launcher.exe", "--private")]
    [InlineData(@"C:\Games\SomeGame\launcher.exe", null)]
    [InlineData(@"C:\Users\me\AppData\Local\Yandex\YandexBrowser\Application\browser.exe", "--incognito")]
    public void Generic_file_names_are_recognized_by_folder(string exe, string? privateArg)
    {
        Assert.Equal(privateArg, Launching.BrowserKind.DefaultPrivateArgument(exe));
        Assert.Equal(exe.Contains("Games") ? Launching.BrowserFamily.Unknown : Launching.BrowserFamily.Chromium, Launching.BrowserKind.FamilyOf(exe));
    }

    [Fact]
    public void Merge_keeps_user_order_adds_new_and_marks_missing()
    {
        string exe = Environment.ProcessPath!; // an executable that certainly exists
        var saved = new List<BrowserEntry>
        {
            new() { Id = "gone", Name = "Gone", ExecutablePath = @"C:\nope\gone.exe" },
            new() { Id = "mine", Name = "Renamed by user", ExecutablePath = exe, Hidden = true },
        };
        var detected = new List<BrowserEntry>
        {
            new() { Id = "x", Name = "Original name", ExecutablePath = exe },
            new() { Id = "new", Name = "New", ExecutablePath = @"C:\new\new.exe" },
        };

        Assert.True(BrowserDetector.Merge(saved, detected));
        Assert.Equal(["gone", "mine", "new"], saved.Select(b => b.Id));
        Assert.False(saved[0].IsInstalled);
        Assert.Equal("Renamed by user", saved[1].Name);
        Assert.True(saved[1].Hidden);
        Assert.False(BrowserDetector.Merge(saved, detected));
    }

    [Fact]
    public void Opera_and_Opera_GX_get_different_ids_and_Opera_keeps_its_old_one()
    {
        string opera = BrowserDetector.StableId(@"C:\Users\u\AppData\Local\Programs\Opera\opera.exe");
        string gx = BrowserDetector.StableId(@"C:\Users\u\AppData\Local\Programs\Opera GX\opera.exe");
        Assert.NotEqual(opera, gx);
        Assert.Equal(BrowserDetector.StableId(@"D:\opera.exe"), opera);
        Assert.Equal("gx", BrowserDetector.Channel(@"C:\Programs\Opera GX\opera.exe"));
        Assert.Equal("esr", BrowserDetector.Channel(@"C:\Program Files\Mozilla Firefox ESR\firefox.exe"));
    }
}
