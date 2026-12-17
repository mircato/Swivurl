using Swivurl.Core.Models;
using Swivurl.Core.Platform;

namespace Swivurl.Core.Tests;

public class SourceAppCatalogTests
{
    private static HistoryEntry From(string? app) => new() { Url = "https://a.com/", SourceApp = app };

    [Fact]
    public void Apps_that_sent_links_come_first_most_links_first_then_open_apps_by_name()
    {
        var history = new[] { From("slack"), From("ms-teams"), From("slack"), From(null), From("Slack.exe") };
        var running = new (string, string?)[] { ("Spotify", @"C:\s\Spotify.exe"), ("Discord", null), ("ms-teams", @"C:\t\ms-teams.exe") };

        var list = SourceAppCatalog.Suggest(history, running);

        Assert.Equal(["slack", "ms-teams", "discord", "spotify"], list.Select(a => a.Name));
        Assert.Equal(3, list[0].Links);
        Assert.False(list[0].Running);
        Assert.Equal("Microsoft Teams", list[1].DisplayName);
        Assert.True(list[1].Running);
        Assert.Equal(@"C:\t\ms-teams.exe", list[1].ExePath);
    }

    [Fact]
    public void Relays_browsers_and_already_chosen_apps_are_left_out()
    {
        var running = new (string, string?)[] { ("explorer", null), ("chrome", null), ("msedge", null), ("Swivurl.App", null), ("slack", null), ("code", null) };

        var list = SourceAppCatalog.Suggest([], running, exclude: ["Slack.exe"]);

        Assert.Equal(["code"], list.Select(a => a.Name));
    }

    [Fact]
    public void A_known_path_wins_over_a_missing_one_for_the_same_app()
    {
        var running = new (string, string?)[] { ("slack", null), ("Slack", @"C:\s\slack.exe") };
        Assert.Equal(@"C:\s\slack.exe", Assert.Single(SourceAppCatalog.Suggest([], running)).ExePath);
    }

    [Theory]
    [InlineData("Slack.exe", "slack")]
    [InlineData("  ms-teams ", "ms-teams")]
    [InlineData("OUTLOOK.EXE", "outlook")]
    public void Normalize_lowercases_and_drops_exe(string input, string expected) =>
        Assert.Equal(expected, SourceAppCatalog.Normalize(input));

    [Fact]
    public void Running_window_apps_does_not_throw_and_skips_this_process()
    {
        var apps = SourceAppCatalog.RunningWindowApps();
        Assert.DoesNotContain(apps, a => a.Name.Equals(System.Diagnostics.Process.GetCurrentProcess().ProcessName, StringComparison.OrdinalIgnoreCase)
            && a.ExePath == Environment.ProcessPath);
    }

    [Fact]
    public void Open_window_apps_have_names_and_paths_and_never_include_this_process()
    {
        var apps = SourceAppCatalog.RunningWindowApps();
        Assert.All(apps, a =>
        {
            Assert.False(string.IsNullOrEmpty(a.Name));
            Assert.True(a.ExePath is null || Path.IsPathRooted(a.ExePath));
        });
        Assert.DoesNotContain(apps, a => a.ExePath == Environment.ProcessPath);
    }
}
