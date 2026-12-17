using Swivurl.Core.Models;
using Swivurl.Core.Platform;

namespace Swivurl.Core.Tests;

public sealed class ProfileDetectorTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("swivurl-profiles-").FullName;
    private string Local => Path.Combine(_root, "Local");
    private string Roaming => Path.Combine(_root, "Roaming");
    private string ProgramFiles => Path.Combine(_root, "Program Files");
    private ProfileDetector Detector => new(Local, Roaming, [ProgramFiles, Local]);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string InstallChromium(string product, string exe, string localStateJson, bool perUser = false)
    {
        string appDir = Path.Combine(perUser ? Local : ProgramFiles, product, "Application");
        Directory.CreateDirectory(appDir);
        string exePath = Path.Combine(appDir, exe);
        File.WriteAllText(exePath, "");
        string data = Path.Combine(Local, product, "User Data");
        Directory.CreateDirectory(data);
        File.WriteAllText(Path.Combine(data, "Local State"), localStateJson);
        foreach (var profile in new[] { "Default", "Profile 1", "Profile 2" })
            Directory.CreateDirectory(Path.Combine(data, profile)); // the browser keeps a folder per profile
        return exePath;
    }

    private const string TwoProfiles = """
        { "profile": { "info_cache": {
            "Profile 1": { "name": "Work", "user_name": "me@work.com" },
            "Default":   { "name": "", "gaia_name": "Ahmed" } } } }
        """;

    [Fact]
    public void Reads_chromium_profiles_from_the_user_data_matching_the_install_folder()
    {
        string exe = InstallChromium(@"Google\Chrome Beta", "chrome.exe", TwoProfiles);
        var profiles = Detector.Detect(exe);
        Assert.Equal(["Default", "Profile 1"], profiles.Select(p => p.Directory));
        Assert.Equal("Ahmed", profiles[0].DisplayName);         // falls back to the account's name
        Assert.Equal("me@work.com", profiles[1].Account);
    }

    [Fact]
    public void Per_user_installs_work_too()
    {
        string exe = InstallChromium("Vivaldi", "vivaldi.exe", TwoProfiles, perUser: true);
        Assert.Equal(2, Detector.Detect(exe).Count);
    }

    [Fact]
    public void Reads_firefox_profiles_ini()
    {
        Directory.CreateDirectory(Path.Combine(Roaming, @"Mozilla\Firefox\Profiles\x.work"));
        Directory.CreateDirectory(Path.Combine(Roaming, @"Mozilla\Firefox\Profiles\y"));
        File.WriteAllText(Path.Combine(Roaming, @"Mozilla\Firefox\profiles.ini"),
            "[Profile1]\nName=work\nPath=Profiles/x.work\n\n[Profile0]\nName=default-release\nPath=Profiles/y\n[General]\nVersion=2\n");
        Assert.Equal(["work", "default-release"], Detector.Detect(@"C:\Program Files\Mozilla Firefox\firefox.exe").Select(p => p.Directory));
    }

    [Fact]
    public void Guest_system_and_deleted_chromium_profiles_are_left_out()
    {
        string exe = InstallChromium("Brave", "brave.exe", """
            { "profile": { "info_cache": {
                "Default": { "name": "Me" }, "Guest Profile": { "name": "Guest" },
                "System Profile": { "name": "System" }, "Profile 9": { "name": "Deleted" } } } }
            """);
        Assert.Equal(["Default"], Detector.Detect(exe).Select(p => p.Directory));
    }

    [Fact]
    public void Firefox_leftover_default_profile_and_missing_folders_are_left_out()
    {
        string dir = Path.Combine(Roaming, @"Mozilla\Firefox");
        Directory.CreateDirectory(Path.Combine(dir, @"Profiles\a.default"));
        Directory.CreateDirectory(Path.Combine(dir, @"Profiles\b.default-release"));
        File.WriteAllText(Path.Combine(dir, "profiles.ini"),
            "[Profile0]\nName=default\nIsRelative=1\nPath=Profiles/a.default\nDefault=1\n\n" +
            "[Profile1]\nName=default-release\nIsRelative=1\nPath=Profiles/b.default-release\n\n" +
            "[Profile2]\nName=gone\nIsRelative=1\nPath=Profiles/c.gone\n\n" +
            "[Install308046B0AF4A39CB]\nDefault=Profiles/b.default-release\n");
        Assert.Equal(["default-release"], Detector.Detect(@"C:\Program Files\Mozilla Firefox\firefox.exe").Select(p => p.Directory));
    }

    [Fact]
    public void Profile_entries_copy_the_browsers_extra_arguments()
    {
        string exe = InstallChromium(@"Google\Chrome", "chrome.exe", TwoProfiles);
        var browsers = new List<BrowserEntry> { new() { Id = "c", Name = "Chrome", ExecutablePath = exe, ExtraArguments = "--disable-gpu" } };
        Detector.AddProfileEntries(browsers);
        Assert.All(browsers, b => Assert.Equal("--disable-gpu", b.ExtraArguments));
    }

    [Fact]
    public void Broken_or_missing_data_gives_no_profiles()
    {
        string exe = InstallChromium("Broken", "chrome.exe", "{ not json");
        Assert.Empty(Detector.Detect(exe));
        Assert.Empty(Detector.Detect(@"C:\nowhere\chrome.exe"));
        Assert.Empty(Detector.Detect(@"C:\x\unknownbrowser.exe"));
    }

    [Fact]
    public void Adds_entries_only_for_multi_profile_browsers_and_only_once()
    {
        string multi = InstallChromium(@"Google\Chrome", "chrome.exe", TwoProfiles);
        string single = InstallChromium(@"Microsoft\Edge", "msedge.exe", """{ "profile": { "info_cache": { "Default": { "name": "Me" } } } }""");
        var browsers = new List<BrowserEntry>
        {
            new() { Id = "c", Name = "Chrome", ExecutablePath = multi },
            new() { Id = "e", Name = "Edge", ExecutablePath = single },
        };

        Assert.Equal(2, Detector.AddProfileEntries(browsers));
        Assert.Equal(["Chrome", "Chrome — Ahmed", "Chrome — Work", "Edge"], browsers.Select(b => b.Name));
        Assert.Equal(0, Detector.AddProfileEntries(browsers));
    }
}
