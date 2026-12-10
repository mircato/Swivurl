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

    private Installer NewInstaller() => new(Path.Combine(_root, "Programs", "Swivurl"), Path.Combine(_root, "StartMenu"), _registry);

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
}
