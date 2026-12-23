using System.IO.Compression;
using Microsoft.Win32;
using Swivurl.Core.Platform;

namespace Swivurl.Core.Tests;

/// <summary>Everything happens in a temp folder and a throwaway registry key; the real install is never touched.</summary>
public sealed class InstallerTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("swivurl-install-").FullName;
    private readonly string _registryPath = @"Software\SwivurlTests-" + Guid.NewGuid().ToString("N");
    private readonly RegistryKey _registry;

    public InstallerTests() => _registry = Registry.CurrentUser.CreateSubKey(_registryPath);

    public void Dispose()
    {
        _registry.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_registryPath, throwOnMissingSubKey: false);
        Directory.Delete(_root, recursive: true);
    }

    private Installer NewInstaller() => new(Path.Combine(_root, "Programs", "Swivurl"), Path.Combine(_root, "StartMenu"), _registry, Path.Combine(_root, "Desktop"));

    [Fact]
    public async Task Folder_removal_waits_for_locked_files_and_survives_odd_folder_names()
    {
        string dir = Path.Combine(_root, "R&D %PATH% ^x", "Swivurl");
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "Swivurl.exe");
        File.WriteAllText(file, "x");
        var installer = new Installer(dir, Path.Combine(_root, "StartMenu"), _registry, Path.Combine(_root, "Desktop"));

        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) // the uninstaller still running
        {
            installer.ScheduleFolderRemoval();
            await Task.Delay(2500, TestContext.Current.CancellationToken);
            Assert.True(Directory.Exists(dir));
        }

        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (Directory.Exists(dir) && sw.Elapsed < TimeSpan.FromSeconds(10))
            await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.False(Directory.Exists(dir));
        Assert.True(Directory.Exists(Path.GetDirectoryName(dir)), "only the install folder is removed");
    }

    private static MemoryStream Payload(params string[] files)
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var f in files)
            {
                using var w = new StreamWriter(zip.CreateEntry(f).Open());
                w.Write(f);
            }
        ms.Position = 0;
        return ms;
    }

    [Fact]
    public void Installs_upgrades_and_removes_stale_files()
    {
        var installer = NewInstaller();
        installer.InstallFiles(Payload("Swivurl.App.exe", "Swivurl.exe", "old.dll"));
        Assert.True(File.Exists(Path.Combine(installer.InstallDir, "old.dll")));

        installer.InstallFiles(Payload("Swivurl.App.exe", "Swivurl.exe", @"Assets/Swivurl.ico"));
        Assert.False(File.Exists(Path.Combine(installer.InstallDir, "old.dll")));
        Assert.True(File.Exists(Path.Combine(installer.InstallDir, "Assets", "Swivurl.ico")));
        Assert.False(Directory.Exists(installer.InstallDir + ".new"));
    }

    [Fact]
    public void Damaged_payload_leaves_the_current_install_alone()
    {
        var installer = NewInstaller();
        installer.InstallFiles(Payload("Swivurl.App.exe", "Swivurl.exe"));
        Assert.Throws<InvalidDataException>(() => installer.InstallFiles(Payload("readme.txt")));
        Assert.True(File.Exists(installer.AppPath));
    }

    [Fact]
    public void Uninstall_entry_and_shortcut_are_written_and_removed()
    {
        var installer = NewInstaller();
        installer.InstallFiles(Payload("Swivurl.App.exe", "Swivurl.exe"));
        installer.CreateShortcut();
        installer.WriteUninstallEntry("2.0.0");

        Assert.True(File.Exists(installer.ShortcutPath));
        Assert.True(installer.IsInstalled);
        using (var key = _registry.OpenSubKey(Installer.UninstallKeyPath)!)
        {
            Assert.Equal("Swivurl", key.GetValue("DisplayName"));
            Assert.Equal($"\"{installer.LauncherPath}\" --uninstall", key.GetValue("UninstallString"));
        }

        installer.RemoveEntries();
        Assert.False(File.Exists(installer.ShortcutPath));
        Assert.False(installer.IsInstalled);
    }

    [Fact]
    public void Notifications_carry_the_name_and_logo_until_uninstall()
    {
        NotificationIdentity.Register(_registry, @"C:\old\Logo.png");
        NotificationIdentity.Register(_registry, @"C:\new\Logo.png"); // the next start, after an update
        using (var key = _registry.OpenSubKey(NotificationIdentity.KeyPath)!)
        {
            Assert.Equal("Swivurl", key.GetValue("DisplayName"));
            Assert.Equal(@"C:\new\Logo.png", key.GetValue("IconUri"));
        }

        NewInstaller().RemoveEntries();
        Assert.Null(_registry.OpenSubKey(NotificationIdentity.KeyPath));
        NewInstaller().RemoveEntries(); // nothing left to remove is fine
    }

    [Fact]
    public void Installing_from_a_folder_copies_everything_and_reports_progress_to_the_end()
    {
        string source = Path.Combine(_root, "unpacked");
        Directory.CreateDirectory(Path.Combine(source, "Assets"));
        File.WriteAllText(Path.Combine(source, "Swivurl.App.exe"), "app");
        File.WriteAllText(Path.Combine(source, "Swivurl.exe"), "launcher");
        File.WriteAllText(Path.Combine(source, "Assets", "Swivurl.ico"), "icon");
        var installer = NewInstaller();
        installer.InstallFiles(Payload("Swivurl.App.exe", "Swivurl.exe", "stale.dll"));

        var reported = new List<double>();
        installer.InstallFiles(source, new SyncProgress(reported.Add));

        Assert.Equal("app", File.ReadAllText(installer.AppPath));
        Assert.True(File.Exists(Path.Combine(installer.InstallDir, "Assets", "Swivurl.ico")));
        Assert.False(File.Exists(Path.Combine(installer.InstallDir, "stale.dll")));
        Assert.Equal(1.0, reported[^1], 3);
        Assert.Equal(reported.OrderBy(v => v), reported);
        Assert.False(Directory.Exists(installer.InstallDir + ".new"));
    }

    [Fact]
    public void The_desktop_shortcut_is_made_on_request_and_removed_on_uninstall()
    {
        var installer = NewInstaller();
        installer.InstallFiles(Payload("Swivurl.App.exe", "Swivurl.exe"));
        installer.CreateDesktopShortcut();
        Assert.True(File.Exists(installer.DesktopShortcutPath));
        installer.RemoveEntries();
        Assert.False(File.Exists(installer.DesktopShortcutPath));
    }

    [Fact]
    public void A_locked_install_fails_without_touching_the_installed_copy()
    {
        var installer = NewInstaller();
        installer.InstallFiles(Payload("Swivurl.App.exe", "Swivurl.exe", "a.dll", "b.dll"));

        // Like a copy of Swivurl that could not be stopped: one of its files is in use.
        using (File.Open(Path.Combine(installer.InstallDir, "b.dll"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.ThrowsAny<IOException>(() => installer.InstallFiles(Payload("Swivurl.App.exe", "Swivurl.exe")));

        foreach (var file in new[] { "Swivurl.App.exe", "Swivurl.exe", "a.dll", "b.dll" })
            Assert.True(File.Exists(Path.Combine(installer.InstallDir, file)), file);
        Assert.False(Directory.Exists(installer.InstallDir + ".new"));
        Assert.False(Directory.Exists(installer.InstallDir + ".old"));
    }

    /// <summary>Progress&lt;T&gt; reports on the thread pool; tests need the values in order, at once.</summary>
    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
