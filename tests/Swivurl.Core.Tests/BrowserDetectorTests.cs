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
}
